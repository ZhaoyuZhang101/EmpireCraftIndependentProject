using System;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    // Each point in the plugin graph represents one direction on one block.
    // The lane and the pavement use the same street survey, in city metres.
    internal sealed class CityStreetTransit : IDisposable,ITraversalProvider
    {
        internal readonly struct Stop
        {
            public readonly Vector2 Kerb, Ahead;
            public readonly float At;
            public Stop(Vector2 kerb,Vector2 ahead,float at) { Kerb=kerb; Ahead=ahead; At=at; }
        }
        internal sealed class Line
        {
            readonly List<Vector2> pts=new();
            readonly List<float> metres=new();
            internal readonly List<Stop> Stops=new();
            internal float Length=>metres.Count==0?0:metres[metres.Count-1];
            internal void Add(Vector2 p)
            {
                float d=pts.Count==0?0:Vector2.Distance(pts[pts.Count-1],p);
                if(pts.Count>0 && d<.001f) return;
                metres.Add(Length+d);
                pts.Add(p);
            }
            internal Vector2 Point(float s)
            {
                s=Mathf.Repeat(s,Length);
                int left=0,right=pts.Count-1;
                while(right-left>1)
                {
                    int i=(left+right)>>1;
                    if(metres[i]<=s) left=i; else right=i;
                }
                return Vector2.Lerp(pts[left],pts[right],(s-metres[left])/(metres[right]-metres[left]));
            }
            internal void Sample(float s,out Vector2 at,out Vector2 dir)
            {
                at=Point(s);
                dir=(Point(s+1.28f)-Point(s-1.28f)).normalized;
            }
        }
        sealed class Lane
        {
            internal int A,B,Id,Index,Low,Group;
            internal float Priority, Half, Drive, Length, Offset;
            internal Vector2 Source,End,Axis,Side;
            internal bool Shelter,MayTurn;
            internal PointNode Node;
            internal Lane Sibling;
            internal int FirstTurn,TurnCount;
        }
        static Vector2 V(CityPoint p)=>new((float)p.X,(float)p.Y);
        static CityPoint P(Vector2 p)=>new(p.x,p.y);
        readonly AstarPath engine;
        readonly CityStreetGraph streets;
        readonly CityParcelIndex lots;
        PointGraph graph;
        readonly List<Lane> entries=new();
        sealed class LaneNode : PointNode
        {
            internal readonly int Slot;
            internal LaneNode(AstarPath engine,int slot) : base(engine) { Slot=slot; }
        }
        // The shared engine also holds footpaths and neighbouring services.
        // Slots are stable after sorting. Check node identity even for a valid slot.
        bool TryDirection(GraphNode node,out Lane lane)
        {
            if(node is LaneNode point && (uint)point.Slot<(uint)entries.Count)
            {
                lane=entries[point.Slot];
                if(ReferenceEquals(lane.Node,node))return true;
            }
            lane=null;
            return false;
        }
        Dictionary<int,Lane> pendingLanes;
        readonly List<Lane> turns=new();
        readonly int surveyFrame;
        readonly HashSet<int> reservedJunctions=new();
        // One outstanding ABPath at a time. Only its completion callback writes
        // reservations, so worker reads have a stable set for the whole job.
        bool Open(Lane lane)=>!reservedJunctions.Contains(lane.A) && !reservedJunctions.Contains(lane.B);
        public bool CanTraverse(Pathfinding.Path request,GraphNode node)=>
            DefaultITraversalProvider.CanTraverse(request,node) && TryDirection(node,out var lane) && Open(lane);
        bool[] tried;
        readonly Vector2 anchor;
        List<(CityPoint a,CityPoint b,float room)> walks;
        int noPath,overlap,noStops,unsafeRoad,shortRoad;
        internal string Diagnostics=>$"lanes={entries.Count} scc={components} invalid={noPath} used={overlap} no-stop={noStops} unsafe={unsafeRoad} length={shortRoad}";
        internal readonly List<Line> Lines=new();
        internal int Queries {get;private set;}
        internal bool Ready {get;private set;}
        bool waiting,disposed;
        int attempt,turn,components;

        internal CityStreetTransit(AstarPath engine,CityViewResult plan,CityStreetAccess access,
            Vector3 centre,Func<CityPoint,CityPoint,bool> sealedRoad,List<(CityPoint a,CityPoint b,float room)> walks)
        {
            this.engine=engine;
            this.walks=walks;
            streets=plan.City.Graph;
            lots=access.Parcels;
            anchor=new Vector2(centre.x,centre.z);
            var spans=new HashSet<int>();
            foreach(var span in plan.Layout.Bridges) spans.Add(span.Edge);
            var candidates=new List<(double distance,StreetEdge edge)>();
            var here=P(anchor);
            foreach(int index in streets.EdgesNear(here,here,325))
            {
                var e=streets.Edges[index];
                if(!e.Alive || e.Class==StreetClass.Lane || e.Class==StreetClass.Rail ||
                    (e.Bridge && !spans.Contains(e.Id))) continue;
                var a=streets.PA(e); var b=streets.PB(e);
                double d=CityGeometry.SegmentDistance(here,a,b,out _);
                if(d<=325 && CityPoint.Distance(a,b)>.25)
                    candidates.Add((d,e));
            }
            candidates.Sort((a,b)=>a.distance!=b.distance?a.distance.CompareTo(b.distance):a.edge.Id.CompareTo(b.edge.Id));
            entries.Capacity=Math.Min(candidates.Count*2,768);
            var outgoing=new Dictionary<int,Lane>(Math.Min(candidates.Count,768));
            foreach(var item in candidates)
            {
                if(entries.Count>=768)break;
                var edge=item.edge;
                var a=streets.PA(edge);var b=streets.PB(edge);
                if(sealedRoad(a,b)) continue;
                float half=(float)streets.PavedHalfWidth(edge.Class);
                float drive=half-(.32f+.163f*half);
                if(drive<2.4f)continue;
                // Use the outside lane, clear of the median and footway.
                // Both directions share the same cross-section and stop priority.
                int lanes=Mathf.Clamp(Mathf.FloorToInt((drive-.18f)/2.91f),1,4);
                float offset=(drive-.18f)*(1-.5f/lanes);
                var va=V(a);var vb=V(b);
                float length=(vb-va).magnitude;
                bool ordinary=!edge.Bridge && edge.Class!=StreetClass.Expressway;
                bool shelter=ordinary && length>=28;
                float priority=(float)item.distance+(shelter?0:45)+Mathf.Abs(length-64)*.18f;
                void AddLane(int start,int end,Vector2 x,Vector2 y)
                {
                    var dir=(y-x).normalized;
                    var side=new Vector2(dir.y,-dir.x);
                    var source=x+side*offset;var target=y+side*offset;
                    if(lots.Blocked(P(source),P(target),1.07))return;
                    int degree=ordinary && offset>3.65f && length>=25 ? streets.Degree(end) : 0;
                    var lane=new Lane{A=start,B=end,Id=edge.Id,Source=source,End=target,
                        Axis=dir,Side=side,Half=half,Drive=drive,Length=length,Offset=offset,Priority=priority,Shelter=shelter,
                        MayTurn=degree==1 || degree>=3};
                    entries.Add(lane);
                }
                AddLane(edge.A,edge.B,va,vb); AddLane(edge.B,edge.A,vb,va);
            }
            if(entries.Count<3) { Ready=true;return; }
            // Preserve survey order at each junction even after sorting the
            // route candidates. Avoid a list and backing array for every node.
            for(int i=entries.Count-1;i>=0;i--)
            {
                var lane=entries[i];
                outgoing.TryGetValue(lane.A,out lane.Sibling);
                outgoing[lane.A]=lane;
            }
            entries.Sort((a,b)=>a.Priority!=b.Priority?a.Priority.CompareTo(b.Priority):a.Id!=b.Id?a.Id.CompareTo(b.Id):a.A.CompareTo(b.A));
            // Do the parcel and gate survey before taking the shared A* write lock.
            // A cancelled view can now discard the lanes without installing a graph.
            pendingLanes=outgoing;
            surveyFrame=Time.frameCount;
        }

        void InstallGraph(Dictionary<int,Lane> outgoing)
        {
            turns.Capacity=entries.Count*3;
            graph=CityStreetPaths.BuildGraph(engine,entries.Count,g=>
            {
                g.name="ORBIS · streets / right-hand traffic";
                for(int i=0;i<entries.Count;i++)
                {
                    var lane=entries[i];
                    var mid=(lane.Source+lane.End)*.5f;
                    lane.Node=g.AddNode(new LaneNode(engine,i),(Int3)new Vector3(mid.x,0,mid.y));
                }
                foreach(var lane in entries)
                {
                    if(!outgoing.TryGetValue(lane.B,out var next))continue;
                    // Keep the original traversal order. Ordinary exits precede
                    // turnarounds, newest ordinary exit first.
                    lane.FirstTurn=turns.Count;
                    for(var other=next;other!=null;other=other.Sibling)
                    {
                        if(lane.A==other.B)
                        {
                            // A rounded turnaround is only possible on a broad
                            // avenue. Cost it well above following the block.
                            if(!lane.MayTurn)continue;
                            if(!other.MayTurn || lane.A<lane.B)
                                GraphNode.Connect(lane.Node,other.Node,(uint)Mathf.CeilToInt((lane.Length+155)*1000),
                                    other.MayTurn?OffMeshLinks.Directionality.TwoWay:OffMeshLinks.Directionality.OneWay);
                            turns.Add(other);
                            continue;
                        }
                        if(Vector2.Dot(lane.Axis,other.Axis)<-.74f)continue;
                        float cost=(lane.Length+other.Length)*.5f+Vector2.Distance(lane.End,other.Source);
                        GraphNode.Connect(lane.Node,other.Node,(uint)Mathf.CeilToInt(cost*1000),OffMeshLinks.Directionality.OneWay);
                        turns.Insert(lane.FirstTurn,other);
                    }
                    lane.TurnCount=turns.Count-lane.FirstTurn;
                }
            });
            tried=new bool[turns.Count];
            Partition();
        }
        Lane[] partitionStack;
        void Partition()
        {
            // A clipped coastal road may have no way back. Reserving a junction
            // can split a once-connected corridor into new dead ends.
            int visit=0;
            components=0;
            foreach(var lane in entries)lane.Index=lane.Low=lane.Group=0;
            var stack=partitionStack??=new Lane[entries.Count];
            int top=0;
            void Index(Lane lane)
            {
                lane.Index=lane.Low=++visit;
                stack[top++]=lane;
                for(int i=lane.FirstTurn;i<lane.FirstTurn+lane.TurnCount;i++)
                {
                    var other=turns[i];
                    if(!Open(other))continue;
                    if(other.Index==0) { Index(other);lane.Low=Math.Min(lane.Low,other.Low); }
                    else if(other.Group==0)lane.Low=Math.Min(lane.Low,other.Index);
                }
                if(lane.Low!=lane.Index)return;
                ++components;
                Lane tail;
                do { tail=stack[--top];tail.Group=components; } while(tail!=lane);
            }
            foreach(var lane in entries)if(lane.Index==0 && Open(lane))Index(lane);
        }
        internal bool Near(Vector3 pos)=>(anchor-new Vector2(pos.x,pos.z)).sqrMagnitude<=172*172;
        internal void Step()
        {
            if(Ready || waiting || disposed)return;
            if(pendingLanes!=null)
            {
                if(Time.frameCount==surveyFrame)return;
                InstallGraph(pendingLanes);
                pendingLanes=null;
                return;
            }
            while(attempt<entries.Count && Queries<40 && Lines.Count<5)
            {
                var start=entries[attempt];
                if(turn>=start.TurnCount || !Open(start))
                { attempt++;turn=0; continue; }
                int exit=start.FirstTurn+turn++;
                var from=turns[exit];
                if(from.Group!=start.Group || !Open(from) || tried[exit])continue;
                tried[exit]=true;
                var request=ABPath.Construct((Vector3)from.Node.position,(Vector3)start.Node.position,p=>
                {
                    waiting=false;
                    if(disposed || p.error || p.path.Count<2 || p.path.Count>90 ||
                        p.path[0]!=from.Node || p.path[p.path.Count-1]!=start.Node){noPath++;return;}
                    var tour=new List<Lane>(p.path.Count);
                    int used=0;
                    foreach(var n in p.path)
                    {
                        if(!TryDirection(n,out var lane))return;
                        if(!Open(lane))used++;
                        tour.Add(lane);
                    }
                    // Rotating the same cheapest cycle by one block cannot
                    // fix an overlap or a missing platform. Skip those turns.
                    for(int i=1;i<tour.Count;i++)
                    {
                        var previous=tour[i-1];
                        for(int j=previous.FirstTurn;j<previous.FirstTurn+previous.TurnCount;j++)
                            if(turns[j]==tour[i])tried[j]=true;
                    }
                    if(used>0){overlap++;return;}
                    var line=Survey(tour);
                    if(line==null)return;
                    foreach(var lane in tour)reservedJunctions.Add(lane.A);
                    Lines.Add(line);
                    Partition();
                });
                request.nnConstraint.graphMask=GraphMask.FromGraph(graph);
                request.traversalProvider=this;
                request.heuristic=Heuristic.Euclidean;
                request.heuristicScale=.95f;
                Queries++; waiting=true;
                AstarPath.StartPath(request);
                return;
            }
            Ready=true;
        }
        // Lines follow this plan's lane centres. A new neighbouring pavement
        // does not reroute a bus. Only a door that lost its boarding surface
        // needs a new stop survey. Wall, blockade and plan changes still tear
        // down the entire service through their existing invalidation paths.
        internal bool UpdateFootways(List<(CityPoint a,CityPoint b,float room)> next)
        {
            walks=next;
            foreach(var line in Lines)
            foreach(var stop in line.Stops)
                if(!HasFootway(stop.Kerb+stop.Ahead*2.35f,stop.Ahead))return false;
            return true;
        }

        bool HasFootway(Vector2 door,Vector2 along)
        {
            var p=P(door);
            foreach(var w in walks)
            {
                if(p.X<Math.Min(w.a.X,w.b.X)-.5 || p.X>Math.Max(w.a.X,w.b.X)+.5 ||
                    p.Y<Math.Min(w.a.Y,w.b.Y)-.5 || p.Y>Math.Max(w.a.Y,w.b.Y)+.5)continue;
                if(CityGeometry.SegmentDistance(p,w.a,w.b,out _)>.47)continue;
                if(Math.Abs(CityPoint.Dot((w.b-w.a).Normalized,P(along)))>.97)return true;
            }
            return false;
        }
        // Round each intersection with equal tangent headings at entry/exit.
        // Reject tight geometry before any traveller is assigned to the tour.
        Line Survey(List<Lane> tour)
        {
            var line=new Line();
            float Cut(Lane l)=>Mathf.Min(l.Length*.43f,l.Offset+5.5f);
            for(int i=0;i<tour.Count;i++)
            {
                var a=tour[i]; var b=tour[(i+1)%tour.Count];
                float trim=Cut(a);
                line.Add(a.Source+a.Axis*trim);
                if(a.Shelter && (line.Stops.Count==0 || line.Length-line.Stops[line.Stops.Count-1].At>=40))
                {
                    var mid=(a.Source+a.End)*.5f;
                    var kerb=mid+a.Side*((a.Drive+a.Half)*.5f-a.Offset);
                    if(HasFootway(kerb+a.Axis*2.35f,a.Axis) && !lots.Blocked(P(kerb-a.Axis*2),P(kerb+a.Axis*3.6f),.6))
                        line.Stops.Add(new Stop(kerb,a.Axis,line.Length+a.Length*.5f-trim));
                }
                var start=a.End-a.Axis*trim; var end=b.Source+b.Axis*Cut(b);
                line.Add(start);
                float tangent=a.A==b.B?a.Offset*4f/3f:Vector2.Distance(start,end)*.39f;
                var c1=start+a.Axis*tangent; var c2=end-b.Axis*tangent;
                int steps=Mathf.Clamp((int)(tangent*3.5f),6,24);
                for(int j=1;j<=steps;j++)
                {
                    float t=j/(float)steps, u=1-t;
                    line.Add(u*u*u*start+3*u*u*t*c1+3*u*t*t*c2+t*t*t*end);
                }
            }
            if(line.Length<76 || line.Length>1950) {shortRoad++;return null;}
            if(Lines.Count==0 && line.Stops.Count==0) {noStops++;return null;}
            for(float s=0;s<line.Length;s+=1.28f)
            {
                line.Sample(s,out var at,out var dir);
                var p=P(at);var d=P(dir)*3.22;
                if(!streets.InPaving(p,-1.01) || lots.Blocked(p-d,p+d,1.22)) {unsafeRoad++;return null;}
            }
            return line;
        }
        public void Dispose()
        {
            disposed=true;
            pendingLanes=null;
            FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
        }
    }
}
