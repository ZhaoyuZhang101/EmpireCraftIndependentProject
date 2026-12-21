using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    // Each point in the plugin graph represents one direction on one block.
    // The lane and the pavement use the same street survey, in city metres.
    internal sealed partial class CityStreetTransit : IDisposable,ITraversalProvider
    {
        internal readonly struct Stop
        {
            public readonly Vector2 Kerb, Ahead;
            public readonly float At,Width,DoorGap;
            public Vector2 Right => new(Ahead.y,-Ahead.x);
            public Vector2 Door => Kerb+Ahead*2.35f;
            public Vector2 Lane => Kerb-Right*DoorGap;
            public Stop(Vector2 kerb,Vector2 ahead,float at,float width,float doorGap)
            {
                Kerb=kerb; Ahead=ahead; At=at; Width=width; DoorGap=doorGap;
            }
        }
        internal const float BusHalfLength=3.14f,BusHalfWidth=1.04f,SideGap=.13f;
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
                crossings=null;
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
            // Reserved graph nodes alone miss two rounded lanes crossing
            // between nodes. Sweep each new line against itself and the
            // already operating lines once, before assigning any drivers.
            internal readonly struct Crossing
            {
                internal readonly Line A,B;
                internal readonly Vector2 Point;
                internal readonly float First,Second,Setback;
                internal Crossing(Line a,Line b,Vector2 p,float first,float second,float setback)
                { A=a; B=b; Point=p; First=first; Second=second; Setback=setback; }
            }
            List<(float x,int end)> order;
            List<Crossing> crossings;
            internal List<Crossing> Crossings
            {
                get
                {
                    if(crossings!=null)return crossings;
                    order=new List<(float x,int end)>(pts.Count);
                    for(int i=1;i<pts.Count;i++)order.Add((Mathf.Min(pts[i-1].x,pts[i].x),i));
                    // Keep segment order deterministic for vertical runs.
                    order.Sort((a,b)=>
                    {
                        int byX=a.x.CompareTo(b.x);
                        return byX!=0?byX:a.end.CompareTo(b.end);
                    });
                    crossings=new List<Crossing>();
                    Sweep(this,true);
                    return crossings;
                }
            }
            internal void Meet(Line other)
            {
                _=Crossings;
                _=other.Crossings;
                Sweep(other,true);
                other.Sweep(this,false);
            }
            void Sweep(Line other,bool includeTies)
            {
                var target=other.order;
                bool same=other==this;
                int start=0;
                for(int i=0;i<order.Count;i++)
                {
                    if(same)start=i+1;
                    else
                    {
                        while(start<target.Count && (target[start].x<order[i].x ||
                            !includeTies && target[start].x==order[i].x))start++;
                    }
                    int a=order[i].end;
                    var p=pts[a-1];
                    var end=pts[a];
                    float right=Mathf.Max(p.x,end.x),low=Mathf.Min(p.y,end.y),high=Mathf.Max(p.y,end.y);
                    double ux=(double)end.x-p.x,uy=(double)end.y-p.y;
                    for(int j=start;j<target.Count && target[j].x<=right;j++)
                    {
                        int b=target[j].end;
                        if(same && (Math.Abs(a-b)<=1 || Math.Abs(a-b)==pts.Count-2))continue;
                        var q=other.pts[b-1];
                        var next=other.pts[b];
                        if(q.y<low && next.y<low || q.y>high && next.y>high)continue;
                        // Keep segments half-open, including at the loop seam.
                        // A rounded offset can count a shared vertex twice
                        // with opposite priorities, or miss both approaches.
                        double vx=(double)next.x-q.x,vy=(double)next.y-q.y;
                        double det=ux*vy-uy*vx;
                        if(Math.Abs(det)<.00001)continue;
                        double x=(double)q.x-p.x,y=(double)q.y-p.y;
                        double t=(x*vy-y*vx)/det,h=(x*uy-y*ux)/det;
                        if(t<0 || t>=1 || h<0 || h>=1)continue;
                        RecordCrossing(other,a,b,t,h,det);
                    }
                }
            }
            void RecordCrossing(Line other,int a,int b,double t,double h,double det)
            {
                bool same=other==this;
                var p=pts[a-1];
                var u=pts[a]-p;
                var v=other.pts[b]-other.pts[b-1];
                float first=Mathf.Lerp(metres[a-1],metres[a],(float)t);
                float second=Mathf.Lerp(other.metres[b-1],other.metres[b],(float)h);
                // Keep the waiting bus's near corner outside the
                // full width of a passing bus, even at a shallow angle.
                float setback=((BusHalfWidth+SideGap)*u.magnitude*v.magnitude+
                    BusHalfWidth*Mathf.Abs(Vector2.Dot(u,v)))/Mathf.Abs((float)det)+.55f;
                // The stop line is measured along a curved lane.
                // Reserve the corner swing observed one bus half
                // either side, beyond the straight tangent clearance.
                static float Swing(Line track,float s)
                {
                    var centre=track.Point(s);
                    return ((track.Point(s+BusHalfLength)-centre)-(centre-track.Point(s-BusHalfLength))).magnitude;
                }
                setback+=Mathf.Min(BusHalfLength,Mathf.Max(Swing(this,first),Swing(other,second)));
                float gap=Mathf.Abs(first-second);
                if(same && Mathf.Min(gap,Length-gap)<=2*(setback+BusHalfLength))return;
                var crossing=new Crossing(this,other,p+u*(float)t,first,second,setback);
                crossings.Add(crossing);
                if(!same)other.crossings.Add(crossing);
            }

            // The ribbon may already be rounding the corner at the stop bar.
            // Measure the intersection on the final curve, once per pavement.
            readonly List<(int edge,int node,int last)> legs=new();
            CityStreetSignals boundSignals;
            List<(CityStreetSignals.Arm arm,float at)> controls;
            // Exactly one layer owns the car while it rounds a merge.
            // Mark ownership changes at the middle of the rounded turn,
            // not the far end used for stop-bar intersection tests.
            readonly List<(float from,int edge)> changes=new();
            internal void EnterEdge(int edge)=>changes.Add((Length,edge));
            internal int EdgeAt(float s)
            {
                if(changes.Count==0)return -1;
                s=Mathf.Repeat(s,Length);
                int lo=0,hi=changes.Count;
                while(hi-lo>1)
                {
                    int mid=(lo+hi)>>1;
                    if(changes[mid].from<=s)lo=mid;else hi=mid;
                }
                return changes[lo].edge;
            }
            internal void NoteApproach(int edge,int node)=>legs.Add((edge,node,pts.Count-1));
            void BindSignals(CityStreetSignals signals)
            {
                boundSignals=signals;
                controls?.Clear();
                int previous=0;
                foreach(var (edge,node,last) in legs)
                {
                    int first=previous;
                    previous=last;
                    var arm=signals.Incoming(edge,node);
                    if(arm==null)continue;
                    // A short block can begin after the stop bar because
                    // its entrance curve was trimmed back from the corner.
                    // Follow that curve to the bar, wrapping at the loop seam.
                    int end=last;
                    if(Vector2.Dot(pts[first]-arm.StopBar,arm.Inbound)>0)
                    {
                        end=first==0?pts.Count-1:first;
                        first=end;
                        while(first>0 && metres[end]-metres[first]<10 &&
                            Vector2.Dot(pts[first]-arm.StopBar,arm.Inbound)>0)first--;
                    }
                    for(int i=first+1;i<=end;i++)
                    {
                        float a=Vector2.Dot(pts[i-1]-arm.StopBar,arm.Inbound);
                        float b=Vector2.Dot(pts[i]-arm.StopBar,arm.Inbound);
                        if(a>0 || b<=0)continue;
                        float t=-a/(b-a);
                        float side=Vector2.Dot(Vector2.Lerp(pts[i-1],pts[i],t)-arm.StopBar,arm.Right);
                        if(side<=0 || side>arm.Drive+.15f)continue;
                        (controls??=new()).Add((arm,Mathf.Lerp(metres[i-1],metres[i],t)));
                        break;
                    }
                }
            }
            internal float SignalRoom(CityStreetSignals signals,float clock,float nose,float speed)
            {
                if(signals==null)return float.PositiveInfinity;
                if(boundSignals!=signals)BindSignals(signals);
                float room=float.PositiveInfinity;
                if(controls==null)return room;
                foreach(var (arm,at) in controls)
                {
                    // A nose beyond the line is committed to clearing the turn.
                    float d=Mathf.Repeat(at-nose,Length);
                    if(d>30)continue;
                    var phase=arm.Light(clock);
                    if(phase==CityStreetSignals.Aspect.Green)continue;
                    float gap=Mathf.Max(0,d-.38f);
                    if(phase==CityStreetSignals.Aspect.Amber && gap<speed*speed/9.6f+speed*.12f)continue;
                    room=Mathf.Min(room,gap);
                }
                return room;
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
        CityParcelIndex lots;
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
        int noPath,overlap,noStops,unsafeRoad,shortRoad,longPath,missedNode;
        Line patrolLoop;
        string firstFailure;
        internal string Diagnostics=>$"lanes={entries.Count} scc={components} invalid={noPath} used={overlap} no-stop={noStops} unsafe={unsafeRoad} length={shortRoad} "+
            $"long={longPath} missed={missedNode} first={firstFailure}";
        internal readonly List<Line> Lines=new();
        internal int Queries {get;private set;}
        internal bool Ready {get;private set;}
        bool waiting,disposed;
        int attempt,turn,components;

        const int Radius=325, Margin=32;
        struct Candidate
        {
            internal StreetEdge Edge;
            internal double Distance;
            internal Lane Forward,Reverse;
        }

        // A stop tests the door and three boarding positions. Keep the
        // original 0.5 m bounds and survey order, with a conservative column
        // lookup over the published, immutable footways. A very long arm may
        // still leave the index; the exact full scan handles that case.
        sealed class FootwayColumns
        {
            const int Count=128;
            readonly List<int>[] columns=new List<int>[Count];
            readonly int first;
            internal readonly List<(CityPoint a,CityPoint b,float room)> Source;
            static int Cell(double x)=>(int)Math.Floor(x/16);
            internal FootwayColumns(List<(CityPoint a,CityPoint b,float room)> walks,CityPoint centre)
            {
                Source=walks;
                first=Cell(centre.X)-Count/2;
                for(int i=0;i<walks.Count;i++)
                {
                    var w=walks[i];
                    int lo=Math.Max(0,Cell(Math.Min(w.a.X,w.b.X)-.5)-first);
                    int hi=Math.Min(Count-1,Cell(Math.Max(w.a.X,w.b.X)+.5)-first);
                    for(int j=lo;j<=hi;j++)(columns[j]??=new List<int>()).Add(i);
                }
            }
            internal bool Find(double x,out List<int> matches)
            {
                int i=Cell(x)-first;
                matches=(uint)i<Count ? columns[i] : null;
                return (uint)i<Count;
            }
        }
        FootwayColumns boarding;

        // Only the published street plan, roof index and footways are read in the worker.
        // Every lane is handed to at most one service. A missed deadline, changed
        // frontage or a large camera move takes the normal synchronous path.
        internal sealed class LaneSurvey
        {
            readonly CityViewResult plan;
            readonly CityParcelIndex lots;
            readonly CityPoint origin;
            Task<(List<Candidate> roads,FootwayColumns columns)> work;
            internal bool Complete=>work!=null && work.IsCompleted;
            internal LaneSurvey(CityViewResult plan,CityParcelIndex lots,Vector3 centre,
                List<(CityPoint a,CityPoint b,float room)> walks=null)
            {
                this.plan=plan;
                this.lots=lots;
                var here=new CityPoint(centre.x,centre.z);
                origin=here;
                // Leave one metre beyond tangency for floating point roundoff.
                work=Task.Run(()=>
                {
                    var roads=FindRoads(plan,here,Radius+Margin+1,lots);
                    roads?.Sort(RoadOrder);
                    return (roads,walks?.Count>=2048 ? new FootwayColumns(walks,here) : null);
                });
            }
            internal bool Covers(CityViewResult current,CityParcelIndex parcels,CityPoint here)=>
                current==plan && parcels==lots && CityPoint.Distance(origin,here)<=Margin;

            internal bool TryFill(CityStreetTransit service,CityViewResult current,Func<CityPoint,CityPoint,bool> sealedRoad)
            {
                var here=P(service.anchor);
                if(work==null || !work.IsCompletedSuccessfully || !Covers(current,service.lots,here))return false;
                var (roads,columns)=work.Result;
                work=null;
                if(roads==null)return false;
                if(columns?.Source==service.walks)service.boarding=columns;
                // A translation may reorder equally close streets. Recompute every
                // distance and verify order at the live centre before the lane cap.
                var g=service.streets;
                bool ordered=true;
                int count=0;
                for(int i=0;i<roads.Count;i++)
                {
                    var item=roads[i];
                    item.Distance=CityGeometry.SegmentDistance(here,g.PA(item.Edge),g.PB(item.Edge),out _);
                    if(!(item.Distance<=Radius))continue;
                    if(ordered && count>0 && RoadOrder(roads[count-1],item)>0)ordered=false;
                    roads[count++]=item;
                }
                roads.RemoveRange(count,roads.Count-count);
                service.Fill(roads,true,sealedRoad,ordered);
                return true;
            }
        }

        static List<Candidate> FindRoads(CityViewResult plan,CityPoint here,int reach,CityParcelIndex prepare)
        {
            var streets=plan.City.Graph;
            var spans=new HashSet<int>();
            foreach(var span in plan.Layout.Bridges)spans.Add(span.Edge);
            var candidates=new List<Candidate>();
            foreach(int index in streets.EdgesNear(here,here,reach))
            {
                var e=streets.Edges[index];
                if(!e.Alive || e.Class==StreetClass.Lane || e.Class==StreetClass.Rail ||
                    (e.Bridge && !spans.Contains(e.Id)))continue;
                var a=streets.PA(e);var b=streets.PB(e);
                double d=CityGeometry.SegmentDistance(here,a,b,out _);
                if(!(d<=reach && CityPoint.Distance(a,b)>.25))continue;
                var candidate=new Candidate{Edge=e,Distance=d};
                if(prepare!=null)
                {
                    // Bound speculative allocations. Never use a truncated survey.
                    if(candidates.Count>=1024)return null;
                    Shape(streets,prepare,ref candidate);
                }
                candidates.Add(candidate);
            }
            return candidates;
        }

        // Keep wheel paths on the same lane centres as CityStreetPaving.cginc.
        // On a broad avenue the outer strip belongs to cycles. A narrower
        // street keeps the original through lanes and an undivided gutter.
        internal static float CycleWidth(float drive,StreetClass kind) =>
            drive>=8.5f && drive<10 && kind!=StreetClass.Expressway ? 1.55f : 0;
        internal static float OutsideLane(float drive,StreetClass kind)
        {
            float clear=drive-.18f-CycleWidth(drive,kind);
            int lanes=Mathf.Clamp(Mathf.FloorToInt(clear/2.91f),1,4);
            return clear*(1-.5f/lanes);
        }

        static void Shape(CityStreetGraph streets,CityParcelIndex lots,ref Candidate item)
        {
            var edge=item.Edge;
            float half=(float)streets.PavedHalfWidth(edge.Class);
            float drive=half-(.32f+.163f*half);
            if(drive<2.4f)return;
            // Use the outside lane, clear of the median and footway.
            float offset=OutsideLane(drive,edge.Class);
            var va=V(streets.PA(edge));var vb=V(streets.PB(edge));
            float length=(vb-va).magnitude;
            bool ordinary=!edge.Bridge && edge.Class!=StreetClass.Expressway;
            Lane Direction(int start,int end,Vector2 x,Vector2 y)
            {
                var dir=(y-x).normalized;
                var side=new Vector2(dir.y,-dir.x);
                var source=x+side*offset;var target=y+side*offset;
                if(lots.Blocked(P(source),P(target),1.07))return null;
                int degree=ordinary && offset>3.65f && length>=25 ? streets.Degree(end) : 0;
                return new Lane{A=start,B=end,Id=edge.Id,Source=source,End=target,
                    Axis=dir,Side=side,Half=half,Drive=drive,Length=length,Offset=offset,Shelter=ordinary && length>=28,
                    MayTurn=degree==1 || degree>=3};
            }
            item.Forward=Direction(edge.A,edge.B,va,vb);
            item.Reverse=Direction(edge.B,edge.A,vb,va);
        }

        static int RoadOrder(Candidate a,Candidate b)=>
            a.Distance!=b.Distance?a.Distance.CompareTo(b.Distance):a.Edge.Id.CompareTo(b.Edge.Id);

        void Fill(List<Candidate> candidates,bool prepared,Func<CityPoint,CityPoint,bool> sealedRoad,bool ordered=false)
        {
            if(!ordered)candidates.Sort(RoadOrder);
            entries.Capacity=Math.Min(candidates.Count*2,768);
            foreach(var item in candidates)
            {
                if(entries.Count>=768)break;
                var a=streets.PA(item.Edge);var b=streets.PB(item.Edge);
                if(sealedRoad(a,b)) continue;
                var road=item;
                if(!prepared)Shape(streets,lots,ref road);
                var lane=road.Forward??road.Reverse;
                if(lane==null)continue;
                float priority=(float)item.Distance+(lane.Shelter?0:45)+Mathf.Abs(lane.Length-64)*.18f;
                if(road.Forward!=null){road.Forward.Priority=priority;entries.Add(road.Forward);}
                if(road.Reverse!=null){road.Reverse.Priority=priority;entries.Add(road.Reverse);}
            }
        }

        internal CityStreetTransit(AstarPath engine,CityViewResult plan,CityStreetAccess access,
            Vector3 centre,Func<CityPoint,CityPoint,bool> sealedRoad,List<(CityPoint a,CityPoint b,float room)> walks,
            LaneSurvey survey=null)
        {
            this.engine=engine;
            this.walks=walks;
            streets=plan.City.Graph;
            lots=access.Parcels;
            anchor=new Vector2(centre.x,centre.z);
            if(survey==null || !survey.TryFill(this,plan,sealedRoad))
                Fill(FindRoads(plan,P(anchor),Radius,null),false,sealedRoad);
            if(entries.Count<3) { Ready=true;return; }
            var outgoing=new Dictionary<int,Lane>(entries.Capacity/2);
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
                    if(disposed)return;
                    if(p.error)
                    {
                        firstFailure??=p.errorLog;
                        noPath++;
                        return;
                    }
                    if(p.path.Count<2 || p.path[0]!=from.Node || p.path[p.path.Count-1]!=start.Node)
                    {missedNode++;return;}
                    if(p.path.Count>90){longPath++;return;}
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
                    // A bus requires a reachable kerb, a night shift does
                    // not. Keep the first fully surveyed loop in reserve.
                    // A later bus still has priority over its junctions.
                    if(Lines.Count==0 && line.Stops.Count==0)
                    {
                        patrolLoop??=line;
                        noStops++;
                        return;
                    }
                    patrolLoop=null;
                    foreach(var lane in tour)reservedJunctions.Add(lane.A);
                    foreach(var active in Lines)line.Meet(active);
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
            if(Lines.Count==0 && patrolLoop!=null)Lines.Add(patrolLoop);
            patrolLoop=null;
            Ready=true;
        }
        // Recheck the same swept vehicle volume and boarding strip used
        // by Survey. A fresh lot map must not send an existing bus into
        // a building or allow a newly routed one to consult obsolete lots.
        internal bool UpdateParcels(CityParcelIndex next)
        {
            if(next==null)return false;
            if(next==lots)return true;
            foreach(var line in Lines)
                if(!Clear(line))return false;
            if(patrolLoop!=null && !Clear(patrolLoop))return false;
            lots=next;
            return true;

            bool Clear(Line line)
            {
                foreach(var stop in line.Stops)
                    if(next.Blocked(P(stop.Kerb-stop.Ahead*2),P(stop.Kerb+stop.Ahead*3.6f),.6))return false;
                return ClearRoute(line,next,false);
            }
        }

        // Lines follow this plan's lane centres. A new neighbouring pavement
        // does not reroute a bus. Only a door that lost its boarding surface
        // needs a new stop survey. Wall, blockade and road changes still tear
        // down the entire service through their existing invalidation paths.
        internal bool UpdateFootways(List<(CityPoint a,CityPoint b,float room)> next)
        {
            if(next!=walks)boarding=null;
            walks=next;
            foreach(var line in Lines)
            foreach(var stop in line.Stops)
                if(!HasFootway(stop.Door,stop.Ahead))return false;
            return true;
        }

        internal bool BoardingPath(Stop s) =>
            HasFootway(s.Kerb-s.Ahead*1.74f,s.Ahead) && HasFootway(s.Kerb,s.Ahead) &&
            HasFootway(s.Kerb+s.Ahead*1.22f,s.Ahead);

        bool HasFootway(Vector2 door,Vector2 along)
        {
            var p=P(door);
            List<int> rows=null;
            if(boarding!=null && boarding.Find(p.X,out rows) && rows==null)return false;
            int n=rows?.Count??walks.Count;
            for(int i=0;i<n;i++)
            {
                var w=walks[rows!=null?rows[i]:i];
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
            line.EnterEdge(tour[0].Id);
            float Cut(Lane l)=>Mathf.Min(l.Length*.43f,l.Offset+5.5f);
            for(int i=0;i<tour.Count;i++)
            {
                var a=tour[i]; var b=tour[(i+1)%tour.Count];
                float trim=Cut(a);
                line.Add(a.Source+a.Axis*trim);
                if(a.Shelter && (line.Stops.Count==0 || line.Length-line.Stops[line.Stops.Count-1].At>=40))
                {
                    var mid=(a.Source+a.End)*.5f;
                    float walk=a.Half-a.Drive;
                    float gap=a.Drive+.51f*walk-a.Offset;
                    var kerb=mid+a.Side*gap;
                    var stop=new Stop(kerb,a.Axis,line.Length+a.Length*.5f-trim,walk,gap);
                    if(HasFootway(stop.Door,a.Axis) && !lots.Blocked(P(kerb-a.Axis*2),P(kerb+a.Axis*3.6f),.6))
                        line.Stops.Add(stop);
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
                    if(j==steps/2)line.EnterEdge(b.Id);
                }
                line.NoteApproach(a.Id,a.B);
            }
            if(line.Length<76 || line.Length>1950) {shortRoad++;return null;}
            if(!ClearRoute(line,lots,true)){unsafeRoad++;return null;}
            return line;
        }
        bool ClearRoute(Line line,CityParcelIndex parcels,bool inspectRoad)
        {
            for(float s=0;s<line.Length;s+=1.28f)
            {
                line.Sample(s,out var at,out var dir);
                var p=P(at);var d=P(dir)*3.22;
                if(inspectRoad && !streets.InPaving(p,-1.01) || parcels.Blocked(p-d,p+d,1.22))return false;
            }
            return true;
        }
        public void Dispose()
        {
            disposed=true;
            pendingLanes=null;
            FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
        }
    }
}
