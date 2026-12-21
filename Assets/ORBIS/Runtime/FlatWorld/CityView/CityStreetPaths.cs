using System;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    // A small window of the surveyed street graph. Routes are shared by residents. Never
    // creates a Seeker, physical collider or an A* request for each member of a crowd.
    internal sealed partial class CityStreetPaths : IDisposable
    {
        readonly AstarPath engine;
        readonly PointGraph graph;
        readonly Vector2 centre;
        // Only this graph owns its nodes. Expose its registered prefix
        // directly, excluding spare capacity after a cold or small build.
        readonly ArraySegment<PointNode> points;
        IEnumerator<(int start,int end)> pairs;
        internal readonly List<TownCrowdRoute> Routes = new List<TownCrowdRoute>();
        readonly int era;
        // The prepared pavement has a known size and insertion order. A
        // dense local slot keeps lookups independent of the other A* graphs.
        sealed class PavementNode : PointNode
        {
            internal readonly int Slot;
            // AllocateNodes registers every index. The parameterless
            // PointNode base must not register it a second time.
            internal PavementNode(int slot):base(){Slot=slot;}
        }

        // Only the survey needs per-node widths and per-edge demand. Workers
        // continue to share the live point graph after the initial trips finish.
        sealed class TripSurvey
        {
            internal readonly Func<Vector2,bool> onApproach;
            internal HashSet<long> occupied;
            internal TownCrowdRoute lastWalk;
            internal readonly Dictionary<GraphNode,float> clearance;
            internal readonly HashSet<(GraphNode,GraphNode)> marked;
            internal readonly HashSet<GraphNode> interior;
            internal readonly Dictionary<(GraphNode,GraphNode),(float room,float limit)> passing;
            internal readonly Dictionary<long,int> tripsOnEdge = new();
            internal readonly List<(long edge,int route,float metres)> stretches = new();

            // A prepared walking graph has zero centreline clearance at
            // every node. All useful widths live on directed kerb segments.
            // Keep short per-node lists instead of hashing 15k node pairs.
            // The newest width wins on a duplicate, as in the cold dictionary.
            readonly (int head,bool interior)[] stops;
            readonly (int to,int previous,(float room,float limit) width)[] widths;
            int count;

            internal TripSurvey(int nodes,bool modern,Func<Vector2,bool> onApproach,PavementDraft draft)
            {
                if(draft!=null)
                {
                    stops=draft.Stops?.Length>=draft.Local.Count ?
                        draft.Stops : new (int,bool)[draft.Local.Count];
                    int count=draft.Links.Count;
                    widths=draft.Widths?.Length>=count ?
                        draft.Widths : new (int,int,(float,float))[count];
                }
                else
                {
                    clearance=new(nodes);
                    if(modern)
                    {
                        marked=new();
                        interior=new();
                        passing=new(nodes);
                    }
                }
                this.onApproach=onApproach;
            }

            internal void AddWidth(int from,int to,(float room,float limit) width,bool between)
            {
                ref var start=ref stops[from];
                widths[count]=(to,start.head,width);
                start.head=++count;
                start.interior|=between;
            }

            internal bool IsInterior(GraphNode at)=>stops==null ? interior?.Contains(at)==true :
                stops[((PavementNode)at).Slot].interior;

            // Slots are non-negative. Store a zebra once, under the smaller
            // endpoint with a complemented target. It can share its endpoints
            // with a directed kerb without replacing either passing width.
            internal void MarkCrossing(int x,int y)=>
                AddWidth(Math.Min(x,y),~Math.Max(x,y),default,false);

            internal bool IsMarked(GraphNode from,GraphNode to)
            {
                if(stops==null)return marked?.Contains((from,to))==true;
                int x=((PavementNode)from).Slot,y=((PavementNode)to).Slot;
                return Find(Math.Min(x,y),~Math.Max(x,y),out _);
            }

            internal bool TryWidth(GraphNode from,GraphNode to,out (float room,float limit) width)
            {
                if(stops==null)
                {
                    width=default;
                    return passing!=null && passing.TryGetValue((from,to),out width);
                }
                return Find(((PavementNode)from).Slot,((PavementNode)to).Slot,out width);
            }

            bool Find(int from,int target,out (float room,float limit) width)
            {
                for(int i=stops[from].head;i!=0;i=widths[i-1].previous)
                    if(widths[i-1].to==target){width=widths[i-1].width;return true;}
                width=default;
                return false;
            }
        }
        TripSurvey survey;
        bool TryClearance(GraphNode node,out float clearance)
        {
            clearance=0;
            if(node is not PavementNode paved)return survey.clearance!=null && survey.clearance.TryGetValue(node,out clearance);
            return (uint)paved.Slot<(uint)points.Count && points[paved.Slot]==node;
        }
        readonly float[] walkingMetres = new float[MaxRoutes];
        int pending, sent;
        bool disposed;
#if UNITY_EDITOR
        internal int InitialFootpathSlots {get;}
        internal int PreparedSlices {get;}
        internal int ReservedConnections {get;}
        internal int PreparedPairBuffers {get;}
        internal int PreparedReferences {get;}
        internal int PreparedTripTables {get;}
        internal int CandidateCount {get;}
        // Same lifetime as the trip enumerator. The probe compares all
        // destinations, including their unrounded eligibility boundary.
        (int id,Vector2 at,uint area,float radius)[] candidateSnapshot;
        internal bool KeptNodeArray {get;}
        internal double SelectMilliseconds {get;}
        internal double InstallMilliseconds {get;}
#endif
        internal int Nodes => points.Count;
        internal int Searches => sent;
        internal bool Ready => pending == 0 && pairs == null;
        internal bool HasCentre(Vector3 focus) => (centre - new Vector2(focus.x,focus.z)).sqrMagnitude < 210*210;
        internal const int MaxRoutes = 22;
        internal const uint KnownShore=1u<<31;
        internal static int PavementSteps(CityPoint a,CityPoint b) =>
            Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/22));

        static Int3 PavementKey(CityPoint p) => (Int3)new Vector3((float)p.X,0,(float)p.Y);
        static uint PavementCost(CityPoint a,CityPoint b) =>
            (uint)Math.Max(1,Math.Ceiling(CityPoint.Distance(a,b)*1000));

        // Camera-local scratch. Only numeric data crosses visits. Every A*
        // connection array, candidate and trip survey is owned separately.
        internal sealed class PavementScratch
        {
            internal readonly int[] Offset,LocalIds,Degrees;
            internal readonly byte[] Range;
            internal readonly (CityPoint end,int x,int y,uint cost)[] Pieces;
            internal readonly Dictionary<Int3,int> Id;
            internal readonly List<Int3> Keys;
            internal readonly List<(Vector2 source,Int3 key)> Local;
            internal readonly List<(int row,int x,int y,uint cost)> Links;

            internal PavementScratch(int rows)
            {
                Offset=new int[rows+1];
                Range=new byte[rows];
                Pieces=new (CityPoint,int,int,uint)[rows+rows/2];
                int reserve=rows+(rows+7)/8;
                Id=new(reserve);
                Keys=new(reserve);
                Local=new(reserve);
                Links=new(reserve);
                LocalIds=new int[reserve];
                Degrees=new int[reserve];
            }

            // Drop unusually large expansions caused by long or joined
            // streets. A different size always uses the exact new capacity.
            internal bool Fits(int rows)=>rows==Range.Length &&
                Keys.Capacity<=40960 && Local.Capacity<=40960 && Links.Capacity<=40960;

            internal void Clear()
            {
                Id.Clear(); Keys.Clear(); Local.Clear(); Links.Clear();
                Array.Clear(LocalIds,0,LocalIds.Length);
                Array.Clear(Degrees,0,Degrees.Length);
                Array.Clear(Range,0,Range.Length);
                // BeginRow and Append overwrite every admitted piece and
                // offset in the prefix. The suffix is never inspected.
            }
        }

        // Survey the millimetre welds and the split costs
        // alongside the shoreline. At activation it is still the first
        // *admitted* slice, in street order, that creates each A* vertex.
        internal sealed class PavementDraft
        {
            internal readonly int[] Offset;
            internal readonly byte[] Range;
            internal readonly byte[] CrossingShore;
            readonly CityPoint anchor;
            internal int CrossingCount {get;private set;}
            internal readonly (CityPoint end,int x,int y,uint cost)[] Pieces;
            readonly Dictionary<Int3,int> Id;
            // A draft is consumed only once. Reserve the scratch on
            // approach, before the A* engine owns any nodes or path requests.
            readonly List<Int3> keys;
            internal readonly List<(Vector2 source,Int3 key)> Local;
            // Most admitted kerb vertices have two neighbours. Reserve
            // only empty buffers in the time-sliced shore pass. No node
            // registration or graph exists at this point.
            readonly Connection[][] pairs;
            readonly int pairBudget;
            int readyPairs;
#if UNITY_EDITOR
            internal int UsedPairs {get;private set;}
#endif
            internal readonly List<(int row,int x,int y,uint cost)> Links;
            int[] localIds;
            int[] degrees;
            internal int Rows {get;private set;}
            int count;
            internal PavementDraft(int rows,CityPoint anchor,int stripes,PavementScratch storage=null)
            {
                this.anchor=anchor;
                storage??=new PavementScratch(rows);
                Range=storage.Range;
                CrossingShore=new byte[Math.Min(4096,stripes)];
                Offset=storage.Offset;
                Pieces=storage.Pieces;
                Id=storage.Id;
                keys=storage.Keys;
                Local=storage.Local;
                Links=storage.Links;
                localIds=storage.LocalIds;
                degrees=storage.Degrees;
                if(rows>=8192)
                {
                    pairs=new Connection[localIds.Length][];
                    pairBudget=Math.Min(16384,rows*5/8);
                }
            }

            // Empty, unregistered references belong to one stationary street
            // survey only. They have neither a graph nor a position. Their
            // indices refer to future admission order, not survey vertex IDs.
            PointNode[] shells;
            int readyShells;
            internal void ReserveShells(bool regional=false)
            {
                // A vertex with one or three neighbours still needs a
                // node, even when it cannot reuse a two-connection row.
                // Keep the smaller street budget on ordinary approaches.
                int capacity=regional?Math.Min(16384,localIds.Length):pairBudget;
                int target=regional?Math.Min(capacity,keys.Count):readyPairs;
                if(readyShells>=target)return;
                shells??=new PointNode[capacity];
                int end=Math.Min(Math.Min(target,shells.Length),readyShells+640);
                for(;readyShells<end;readyShells++)shells[readyShells]=new PavementNode(readyShells);
            }

            internal PointNode[] Detached =>
                Local.Count>=4096 && Local.Count<=readyShells ? shells : null;

            // On a settled approach, reserve one empty value table per
            // spare frame. The live survey still filters every endpoint.
            // A joined district or a partial approach may require more.
            internal (int id,Vector2 at,uint area,float radius)[] Candidates;
            internal (int head,bool interior)[] Stops;
            internal (int to,int previous,(float room,float limit) width)[] Widths;

            internal int[] WorkNext;

            internal void ReserveTripTable(bool work=false)
            {
                if(keys.Count<512 || keys.Count>40960)return;
                if(Candidates==null)Candidates=new (int,Vector2,uint,float)[keys.Count];
                else if(Stops==null)Stops=new (int,bool)[keys.Count];
                else if(Widths==null)Widths=new (int,int,(float,float))[count+CrossingShore.Length];
                else if(work && WorkNext==null)WorkNext=new int[keys.Count];
            }

            int Vertex(CityPoint p)
            {
                var key=PavementKey(p);
                if(Id.TryGetValue(key,out int index))return index;
                index=Id.Count;
                Id.Add(key,index);
                keys.Add(key);
                return index;
            }

            // Preserve the first admitted coordinates as well as millimetre
            // identity. A seam can be excluded at one end by a live gate.
            int AdmitEnd(CityPoint p,int id)
            {
                if(id<0)id=Vertex(p);
                if(id>=localIds.Length)Array.Resize(ref localIds,Math.Max(id+1,localIds.Length*2));
                if(localIds[id]!=0)return localIds[id]-1;
                Local.Add((XZ(p),keys[id]));
                localIds[id]=Local.Count;
                return Local.Count-1;
            }

            internal void Admit(int row,CityPoint a,CityPoint b,int x,int y,uint cost)
            {
                Add(row,AdmitEnd(a,x),AdmitEnd(b,y),cost);
            }

            // All slices of a clear inner chord are within range. A dry
            // run shares each end with the following slice. A wet interval
            // always breaks the run, even if it ends at the same weld.
            internal void AdmitInner(int row,CityPoint start)
            {
                int previous=-1;
                int end=Offset[row+1];
                for(int i=Offset[row];i<end;i++)
                {
                    ref readonly var part=ref Pieces[i];
                    if(part.x<0)previous=-1;
                    else
                    {
                        int x=previous>=0 ? previous : AdmitEnd(start,part.x);
                        previous=AdmitEnd(part.end,part.y);
                        Add(row,x,previous,part.cost);
                    }
                    start=part.end;
                }
            }

            // Append zebras in the same order as the cold graph. Both
            // endpoints now reserve room for them in their first array.
            internal void AdmitCrossing(int x,int y,uint cost)
            {
                Add(-1,x,y,cost);
                CrossingCount++;
            }

            void Add(int row,int first,int last,uint cost)
            {
                Links.Add((row,first,last,cost));
                if(first==last)return;
                if(Local.Count>degrees.Length)Array.Resize(ref degrees,Math.Max(Local.Count,degrees.Length*2));
                degrees[first]++;
                degrees[last]++;
            }

            // While the graph is private inside the A* work item, allocate
            // one connection array per pavement vertex. Repeated Connects
            // would allocate and copy the same array on every incident edge.
            // AddPartialConnection keeps the first slot and the latest cost
            // for duplicates. Reproduce that order even for a reverse repeat.
            internal int ReserveConnections(out Connection[][] slots)
            {
                int reserved=0;
                // Reuse the outer table too. Dense cities have enough rows
                // to reserve most individual arrays on the approach.
                slots=pairs;
                if(slots==null || slots.Length<Local.Count)Array.Resize(ref slots,Local.Count);
                for(int i=0;i<Local.Count;i++)
                {
                    if(i>=degrees.Length || degrees[i]==0){slots[i]=null;continue;}
                    if(degrees[i]!=2 || slots[i]==null)slots[i]=new Connection[degrees[i]];
#if UNITY_EDITOR
                    else UsedPairs++;
#endif
                    reserved+=degrees[i];
                    degrees[i]=0;
                }
                return reserved;
            }

            internal void ConnectPavements(PointNode[] vertices,Connection[][] slots)
            {
                void Add(int from,int to,uint cost)
                {
                    var end=vertices[to];
                    var links=slots[from];
                    ref int n=ref degrees[from];
                    for(int i=0;i<n;i++)
                        if(ReferenceEquals(links[i].node,end))
                        {
                            links[i].cost=cost;
                            return;
                        }
                    links[n]=new Connection(end,cost,true,true);
                    n++;
                }
                foreach(var e in Links)
                {
                    if(e.x==e.y)continue;
                    Add(e.x,e.y,e.cost);
                    Add(e.y,e.x,e.cost);
                }
                for(int i=0;i<Local.Count;i++)
                {
                    if(slots[i]!=null && degrees[i]<slots[i].Length)Array.Resize(ref slots[i],degrees[i]);
                }
                // ReplacePointGraph calls PointGraph.RebuildNodeLookup
                // (including connection lengths) before publishing the graph.
            }

            internal int LocalIndex(CityPoint p)=>
                Id.TryGetValue(PavementKey(p),out int id) && id<localIds.Length ? localIds[id]-1 : -1;

            // Keep an exact prefix if a large span exceeds the scratch
            // budget or the camera beats the survey to the last block.
            internal bool InRange(CityPoint focus)=>CityPoint.Distance(anchor,focus)<=16;
            internal bool BeginRow(int row,int steps,CityPoint a,CityPoint b)
            {
                if(row!=Rows || count+steps>Pieces.Length)return false;
                // With up to 16 m of drift, leave a further metre around
                // the live 550 m boundary. A disk contains the whole chord.
                if(CityPoint.Distance(anchor,a)<533 && CityPoint.Distance(anchor,b)<533)Range[row]=1;
                else if(CityGeometry.SegmentDistance(anchor,a,b,out _)>567)Range[row]=2;
                Offset[++Rows]=count+steps;
                return true;
            }

            internal void Append(CityPoint a,CityPoint b,bool dry)
            {
                Pieces[count++]=dry ? (b,Vertex(a),Vertex(b),PavementCost(a,b)) : (b,-1,-1,0u);
                if(dry && readyPairs<pairBudget)pairs[readyPairs++]=new Connection[2];
            }
        }

        // Admission, including live gate and water checks, has already
        // finished. An independent job can now fill the detached rows while
        // A* registers the same objects in a separate, exactly-sized array.
        // It reads references only, never a node's index, flags or position.
        sealed class EdgeBatch : IDisposable
        {
            readonly PavementDraft source;
            internal readonly PointNode[] Nodes;
            internal Connection[][] Slots;
            internal int Reserved;
            Unity.Jobs.JobHandle job;
            Exception error;

            readonly Action prepareWidths;
            internal EdgeBatch(PavementDraft draft,Action prepareWidths=null)
            {
                this.prepareWidths=prepareWidths;
                source=draft;
                Nodes=draft.Detached;
                if(Nodes==null)return;
                job=Pathfinding.Jobs.IJobExtensions.ScheduleManaged(Fill,default);
                Unity.Jobs.JobHandle.ScheduleBatchedJobs();
            }

            void Fill()
            {
                try
                {
                    Reserved=source.ReserveConnections(out Slots);
                    source.ConnectPavements(Nodes,Slots);
                    prepareWidths?.Invoke();
                }
                catch(Exception ex){error=ex;}
            }

            internal void Complete(PointNode[] vertices)
            {
                if(Nodes==null)
                {
                    Reserved=source.ReserveConnections(out Slots);
                    source.ConnectPavements(vertices,Slots);
                    prepareWidths?.Invoke();
                    return;
                }
                Dispose();
                if(error!=null)throw new InvalidOperationException("Pavement connections failed",error);
            }

            public void Dispose()
            {
                job.Complete();
                job=default;
            }
        }

        // Pre-sidewalk districts meet along a shared strip of an existing
        // trunk. Use the same bend as the street mesh and include only its
        // first neighbouring block, retaining a single bounded A* graph.
        internal readonly struct TrunkWalk
        {
            internal readonly CityPoint Tip;
            internal readonly CityPoint[] Path;
            internal readonly float Half;
            internal TrunkWalk(CityPoint tip,CityPoint[] path,float half)
            { Tip=tip; Path=path; Half=half; }
        }
        internal int JoinedWalks { get; private set; }

        static Vector2 XZ(Vector3 p) => new Vector2(p.x,p.z);
        static Vector2 XZ(CityPoint p) => new Vector2((float)p.X,(float)p.Y);
        static Vector2 Point(GraphNode n) => XZ((Vector3)n.position);
        // AddNode normally updates a kd-tree at every insertion and at every
        // capacity increase. A street survey is atomic inside the A* work item:
        // ReplacePointGraph rebuilds the final index before any query can see it.
        static readonly Unity.Profiling.ProfilerMarker bakeGraph=new("ORBIS.Footpaths.Graph");
        static readonly Unity.Profiling.ProfilerMarker populateGraph=new("ORBIS.Footpaths.Links");
        static readonly Unity.Profiling.ProfilerMarker registerNodes=new("ORBIS.Footpaths.Register");
        static readonly Unity.Profiling.ProfilerMarker connectNodes=new("ORBIS.Footpaths.Connect");
        static readonly Unity.Profiling.ProfilerMarker buildFootpaths=new("ORBIS.Footpaths.Build");
        static readonly Unity.Profiling.ProfilerMarker sendRequests=new("ORBIS.Footpaths.Requests");
        internal static PointGraph BuildGraph(AstarPath engine,int capacity,Action<PointGraph> populate,
            bool sparse=true)
        {
            using var measure=bakeGraph.Auto();
            return FlatPlanetPathfinder.ReplacePointGraph(engine,null,g =>
            {
                g.optimizeForSparseGraph=false;
                g.nodes=new PointNode[capacity];
                g.RebuildNodeLookup();
                using (populateGraph.Auto())populate(g);
                // The residential window has at most 22 shared trips, issued
                // two at a time, and very few additional worker requests.
                // A lookup tree costs more than all those endpoint lookups.
                // A* still uses every connection and the same graph mask.
                g.optimizeForSparseGraph=sparse;
            });
        }

        internal CityStreetPaths(AstarPath engine, CityGrowth city, Vector3 focus, Func<CityPoint,CityPoint,bool> closed,
            IReadOnlyList<(CityPoint a, CityPoint b, float room)> footways, IReadOnlyList<(CityPoint a, CityPoint b)> crossings,
            Func<Vector2,bool> onApproach=null, (int own,float min,float max) projection=default,
            IReadOnlyList<TownCrowdRoute> occupied=null,bool allVisible=false,IReadOnlyList<TrunkWalk> trunkWalks=null,
            uint[] water=null,Func<CityPoint,CityPoint,bool> barrier=null,PavementDraft draft=null,
            bool crewWaiting=false,IReadOnlyList<CityCommon> commons=null)
        {
            using var measure=buildFootpaths.Auto();
            this.engine = engine;
            era = city.Era;
            centre = XZ(focus);
            var source = city.Graph;
            var origin = new CityPoint(centre.x,centre.y);
            if (!engine || engine != AstarPath.active) return;
            // Headroom for split long pavements and crossing ends. The
            // pre-sidewalk eras visit street nodes directly. Keep allocation
            // bounded for a small window looking into a much larger plan.
            int segments=era>=4 ? (footways?.Count??0) : source.Nodes.Count;
            // Before sidewalks, a garden mouth lies on the surveyed street
            // itself. Split only its pedestrian copy, never the traffic graph.
            var parks=era<4?SharedStreetParks.Index(commons,source,origin,ref segments):null;
            // Keep the original bounded estimate for a direct jump with
            // no prepared welds. A surveyed approach uses its exact count.
            int capacity=Math.Clamp(segments+(segments+7)/8,128,era>=4 ? 8192 : 1024);
            if(era<4 || occupied?.Count>0 || draft==null || water==null || draft.Rows>water.Length || draft.Rows>segments)draft=null;
            int prefix=draft?.Rows??0;
            void Visit(Action<int,CityPoint,CityPoint,int,int,uint> accept)
            {
                if (footways == null) return;
                int covered=draft?.InRange(origin)==true ? prefix : 0;
                int rows=footways.Count;
                for(int row=0;row<rows;row++)
                {
                    byte range=row<covered ? draft.Range[row] : (byte)0;
                    if(range==2)continue;
                    var (a,b,_)=footways[row];
                    bool inside=range==1;
                    if(inside && barrier==null)
                    {
                        draft.AdmitInner(row,a);
                        continue;
                    }
                    if (!inside && CityGeometry.SegmentDistance(origin,a,b,out _) > 550) continue;
                    uint wet=water!=null && row<water.Length ? water[row] : 0;
                    bool cached=row<prefix;
                    int first=cached ? draft.Offset[row] : 0;
                    int steps=cached ? draft.Offset[row+1]-first : PavementSteps(a,b);
                    var last = a;
                    for (int j=1;j<=steps;j++)
                    {
                        var piece=cached ? draft.Pieces[first+j-1] : default;
                        var p = cached ? piece.end : CityPoint.Lerp(a,b,j/(double)steps);
                        if ((inside || (p-origin).Length <= 610 && (last-origin).Length <= 610) &&
                            ((wet&KnownShore)==0 ? closed==null || !closed(last,p)
                                 : (wet&(1u<<(j-1)))==0 && (barrier==null || !barrier(last,p))))
                        {
                            accept(row,last,p,cached?piece.x:-1,cached?piece.y:-1,
                                cached?piece.cost:PavementCost(last,p));
                        }
                        last = p;
                    }
                }
            }

#if UNITY_EDITOR
            long selectedAt=System.Diagnostics.Stopwatch.GetTimestamp();
            PointNode[] initial=null;
            int reservedConnections=0;
#endif
            // Evaluate live barriers exactly once at the usual activation
            // threshold. Counting unique admitted welds before taking the
            // A* write lock avoids resizing its contiguous array on dense
            // corner returns. Never use the unfiltered district-wide count.
            if(draft!=null)
            {
                Visit(draft.Admit);
                // The shore and both endpoints belong to the same immutable
                // sheet. Gate and wall state is always checked at activation.
                if(crossings!=null)
                for(int i=0;i<crossings.Count;i++)
                {
                    var (a,b)=crossings[i];
                    int x=draft.LocalIndex(a),y=draft.LocalIndex(b);
                    if(x<0 || y<0 || x==y)continue;
                    byte shore=i<draft.CrossingShore.Length?draft.CrossingShore[i]:(byte)0;
                    if(shore==0 ? closed!=null && closed(a,b) : shore==2 || barrier!=null && barrier(a,b))continue;
                    draft.AdmitCrossing(x,y,(uint)Math.Ceiling((CityPoint.Distance(a,b)+2.5)*1000));
                }
                capacity=Math.Max(128,draft.Local.Count);
            }
#if UNITY_EDITOR
            long installAt=System.Diagnostics.Stopwatch.GetTimestamp();
            SelectMilliseconds=(installAt-selectedAt)*1000d/System.Diagnostics.Stopwatch.Frequency;
            PreparedSlices=draft?.Offset[prefix]??0;
#endif
            int candidateCount=0;
            var candidates=draft?.Candidates?.Length>=capacity ? draft.Candidates :
                new (int id,Vector2 at,uint area,float radius)[capacity];
            survey=new TripSurvey(capacity,era>=4,onApproach,draft);
            (float room,float limit) Width(int row)
            {
                // Undo the neighbouring scale for the opening angle
                // only, keeping the projected passing cap.
                float room=footways[row].room;
                bool shared=row>=projection.own && projection.max>0;
                return shared ? (room/projection.max,TownCrowdRoute.LaneWidth*projection.min)
                              : (room,TownCrowdRoute.LaneWidth);
            }
            // The caller holds the published pavement immutable until the
            // graph is complete. The detached edge batch can fill this private
            // width table in link order without reading a registered A* node.
            void PrepareWidths()
            {
                int previous=-1,previousRow=-1;
                foreach(var e in draft.Links)
                {
                    if(e.row<0 || e.x==e.y)continue;
                    survey.AddWidth(e.x,e.y,Width(e.row),previousRow==e.row && e.x==previous);
                    previous=e.y;
                    previousRow=e.row;
                }
            }
            using var preparedLinks=draft?.Local.Count>0 ? new EdgeBatch(draft,PrepareWidths) : null;
            var bySurvey=era<4 ? new Dictionary<int,PointNode>(capacity) : null;
            graph=BuildGraph(engine,capacity,g =>
            {
#if UNITY_EDITOR
                initial=g.nodes;
#endif
                g.name = "ORBIS · residential footpaths";
                void Stop(int id,Vector2 source,Int3 key)
                {
                    if((source-centre).sqrMagnitude>420*420)return;
                    var atNode=XZ((Vector3)key);
                    if(candidateCount==candidates.Length)Array.Resize(ref candidates,2*candidateCount);
                    candidates[candidateCount++]=(id,atNode,0,(atNode-centre).sqrMagnitude);
                }
                PointNode At(int key,CityPoint at,float width,bool stop=true)
                {
                    if (key >= 0 && bySurvey.TryGetValue(key, out var old))
                    {
                        survey.clearance[old] = Mathf.Min(survey.clearance[old],width);
                        return old;
                    }
                    var pos = XZ(at);
                    var position=(Int3)new Vector3(pos.x,0,pos.y);
                    var node=g.AddNode(position);
                    if (key >= 0) bySurvey[key] = node;
                    survey.clearance[node]=width;
                    if(stop)Stop(g.nodeCount-1,pos,position);
                    return node;
                }
                if (era >= 4)
                {
                    // A* runs directly on the pavement, never via a median or a
                    // shortcut between different sidewalks at an intersection.
                    // A neighbour can append pavement at the last moment.
                    // Its first corner may be the same weld as a local one.
                    var vertices = draft==null ? new Dictionary<Int3,PointNode>(capacity) : null;
                    PointNode WalkPoint(CityPoint p)
                    {
                        var key=PavementKey(p);
                        if (vertices.TryGetValue(key,out var node)) return node;
                        return vertices[key]=At(-1,p,0);
                    }
                    int previousRow=-1;
                    if(draft==null)
                    {
                        // A cold jump or a retained pedestrian trip still uses the live
                        // dictionary. Consume each slice and weld in street order.
                        PointNode previous=null;
                        Visit((row,a,b,_,_,cost)=>
                        {
                            var x=WalkPoint(a);
                            var y=WalkPoint(b);
                            if(x==y)return;
                            GraphNode.Connect(x,y,cost);
                            survey.passing[(x,y)]=Width(row);
                            if(previousRow==row && x==previous)survey.interior.Add(x);
                            previous=y;
                            previousRow=row;
                        });
                    }
                    else if(draft.Local.Count!=0)
                    {
                        using(registerNodes.Auto())
                        {
                            // This work item owns the graph. A* reserves its path
                            // storage once in weld order, while the main thread
                            // indexes eligible destinations and crew loading bays.
                            int slot=0;
                            var detached=preparedLinks.Nodes;
                            var allocation=engine.AllocateNodes(g.nodes,draft.Local.Count,
                                ()=>detached==null ? new PavementNode(slot++) : detached[slot++],1);
                            try
                            {
                                Unity.Jobs.JobHandle.ScheduleBatchedJobs();
                                bool indexCrew=crewWaiting && draft.Local.Count>=512;
                                if(indexCrew)BeginWorkIndex(draft.Local.Count,draft.WorkNext);
                                // Test eligibility against the unrounded kerb,
                                // then convert the A* key just once. Both the
                                // route ranking and loading-bay grid need the
                                // exact millimetre position relative to focus.
                                for(int i=0;i<draft.Local.Count;i++)
                                {
                                    var at=draft.Local[i];
                                    bool eligible=(at.source-centre).sqrMagnitude<=420*420;
                                    if(!eligible && !indexCrew)continue;
                                    var point=XZ((Vector3)at.key);
                                    var offset=point-centre;
                                    if(indexCrew)LinkWorkPoint(i,offset);
                                    if(eligible)candidates[candidateCount++]=(i,point,0,offset.sqrMagnitude);
                                }
                            }
                            finally
                            {
                                // Even on failure the graph must own every
                                // allocated node so RemoveGraph can free it.
                                allocation.Complete();
                                for(int i=0;i<draft.Local.Count;i++)
                                    g.AddNode(g.nodes[i],draft.Local[i].key);
                            }
                        }
                        using(connectNodes.Auto())
                        {
                            preparedLinks.Complete(g.nodes);
                            // Attach only complete rows, then notify A* of
                            // the hand-written connections before the flush.
                            for(int i=0;i<draft.Local.Count;i++)
                            {
                                var node=g.nodes[i];
                                node.connections=preparedLinks.Slots[i];
                                if(node.connections!=null)node.SetConnectivityDirty();
                            }
                        }
                        for(int i=draft.Links.Count-draft.CrossingCount;i<draft.Links.Count;i++)
                        {
                            var e=draft.Links[i];
                            survey.MarkCrossing(e.x,e.y);
                        }
#if UNITY_EDITOR
                        reservedConnections=preparedLinks.Reserved;
#endif
                    }
                    if (draft==null && crossings!=null)
                    {
                        foreach (var (a,b) in crossings)
                        {
                            if (!vertices.TryGetValue(PavementKey(a),out var x) ||
                                !vertices.TryGetValue(PavementKey(b),out var y) ||
                                x==y || (closed!=null && closed(a,b))) continue;
                            // A small waiting cost favours staying on the same kerb.
                            GraphNode.Connect(x,y,(uint)Math.Ceiling((CityPoint.Distance(a,b)+2.5)*1000));
                            survey.marked.Add((x,y)); survey.marked.Add((y,x));
                        }
                    }
                    if(occupied?.Count>0)
                    {
                        // Keep actual trips on their newly validated pavement.
                        // Offer the last slot to a new departure unless
                        // every single trip still has a walker in view.
                        foreach(var walk in occupied)
                        {
                            if(!StillWalkable(walk,vertices))continue;
                            if(!allVisible && Routes.Count==MaxRoutes-1){survey.lastWalk=walk;break;}
                            KeepWalk(walk,vertices);
                        }
                    }
                    return;
                }
                // Split long roads so the urban traffic can also stop between junctions.
                // Roads leading out of a closed gate are cut on either side of its actual leaves.
                TrunkWalk Tail(CityPoint p)
                {
                    if(trunkWalks!=null)
                        for(int i=0;i<trunkWalks.Count;i++)
                            if(trunkWalks[i].Path?.Length>=2 && CityPoint.Distance(p,trunkWalks[i].Tip)<.0001)
                                return trunkWalks[i];
                    return default;
                }
                void ContinueRoad(TrunkWalk entry,int id)
                {
                    if(entry.Path==null)return;
                    // Two villages may share a public gate. They have the same
                    // first A* vertex but independent routes and opening times.
                    for(int i=0;i<trunkWalks.Count;i++)
                    {
                        var branch=trunkWalks[i];
                        if(branch.Path==null || branch.Path.Length<2 || (branch.Tip-entry.Tip).Length>=.0001 ||
                            (branch.Path[0]-entry.Path[0]).Length>.01)continue;
                        AddBranch(branch,id);
                    }
                }
                void AddBranch(TrunkWalk walk,int id)
                {
                    if(!bySurvey.TryGetValue(id,out var previous))return;
                    for(int j=1;j<walk.Path.Length;j++)
                    {
                        var p=walk.Path[j];var last=walk.Path[j-1];
                        if((p-origin).Length>610 || closed!=null && closed(last,p))return;
                        var next=At(-1,p,walk.Half,j==walk.Path.Length-1);
                        GraphNode.Connect(previous,next,(uint)Math.Max(1,Math.Ceiling(CityPoint.Distance(last,p)*1000)));
                        previous=next;
                    }
                    JoinedWalks++;
                }
                foreach (var i in source.EdgesNear(origin,origin,550))
                {
                    var e = source.Edges[i];
                    if (e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway) continue;
                    var a = source.PA(e);
                    var b = source.PB(e);
                    bool trunk=e.Class==StreetClass.Trunk && !e.Bridge;
                    var start=trunk?Tail(a):default;
                    var end=trunk?Tail(b):default;
                    if(start.Path!=null)a=start.Path[0];
                    if(end.Path!=null)b=end.Path[0];
                    float width = (float)source.RoadHalfWidth(e.Class);
                    double span = CityPoint.Distance(a,b);
                    if (span < .015) continue;
                    int count = Math.Max(1,(int)Math.Ceiling(span/35));
                    PointNode prev = null;
                    CityPoint last = default;
                    var mouths=parks?.OnStreet(i);
                    for (int j=0;j<=count;j++)
                    {
                        var p = CityPoint.Lerp(a,b,j/(double)count);
                        if ((p-origin).Length > 610) { prev=null; continue; }
                        var here = At(j==0 ? e.A : j==count ? e.B : -1,p,width);
                        if (prev != null && (closed == null || !closed(last,p)))
                        {
                            if(mouths!=null)
                            foreach(var foot in mouths)
                            {
                                if(CityGeometry.SegmentDistance(foot,last,p,out _)>.0001)continue;
                                var key=PavementKey(foot);
                                if(prev.position==key)parks.Street[key]=prev;
                                else if(here.position==key)parks.Street[key]=here;
                                else
                                {
                                    var join=parks.Street[key]=At(-1,foot,width,false);
                                    GraphNode.Connect(prev,join,PavementCost(last,foot));
                                    prev=join;last=foot;
                                }
                            }
                            GraphNode.Connect(prev,here,PavementCost(last,p));
                        }
                        last = p;
                        prev = here;
                    }
                    ContinueRoad(start,e.A);
                    ContinueRoad(end,e.B);
                }
                parks?.Connect(At,closed);
            },sparse:false);
            points=new ArraySegment<PointNode>(graph.nodes,0,graph.nodeCount);
#if UNITY_EDITOR
            ReservedConnections=reservedConnections;
            PreparedPairBuffers=draft?.UsedPairs??0;
            PreparedReferences=preparedLinks?.Nodes!=null ? draft.Local.Count : 0;
            if(draft!=null)
                PreparedTripTables=(ReferenceEquals(candidates,draft.Candidates)?1:0)+
                    (draft.Stops?.Length>=draft.Local.Count?1:0)+
                    (draft.Widths?.Length>=draft.Links.Count?1:0);
            InitialFootpathSlots=initial.Length;
            KeptNodeArray=ReferenceEquals(initial,graph.nodes);
            InstallMilliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-installAt)*1000d/System.Diagnostics.Stopwatch.Frequency;
#endif
            if (points.Count < 2 || Routes.Count==MaxRoutes) return;
            // Survey points are very dense around joins and crossings. Distribute
            // trips by metres of street instead of by the order of nearby vertices.
            if (candidateCount < 2) return;
            // Resolve the hierarchy after the work item. Carry this array
            // straight into the trip selector without copying every stop.
            for (int i=0;i<candidateCount;i++) candidates[i].area=points[candidates[i].id].Area;
            // Keep survey id order. Compare radii only for tied distances,
            // so the selected pair is stable without sorting the entire town.
#if UNITY_EDITOR
            candidateSnapshot=candidates;
            CandidateCount=candidateCount;
#endif
            pairs=SelectTrips(candidates,candidateCount);
        }

        bool StillWalkable(TownCrowdRoute route,Dictionary<Int3,PointNode> vertices)
        {
            if(!route.ModernSidewalk || !route.HasPassingRoom || route.StopCount<2)return false;
            PointNode last=null;
            for(int i=0;i<route.StopCount;i++)
            {
                var stop=route.Stop(i);
                if(!vertices.TryGetValue((Int3)new Vector3(stop.at.x,0,stop.at.y),out var at))return false;
                if(i>0)
                {
                    bool marked=survey.IsMarked(last,at);
                    if(marked!=stop.marked)return false;
                    if(!marked)
                    {
                        if(!survey.TryWidth(last,at,out var width) &&
                           !survey.TryWidth(at,last,out width))return false;
                        if(width.room<stop.room || width.limit<stop.limit)return false;
                    }
                    // A new branch at a formerly straight subdivision needs
                    // the shorter turning clearance of a genuine corner.
                    if(stop.interior && (!survey.IsInterior(at) || at.connections.Length!=2))return false;
                }
                last=at;
            }
            return true;
        }

        // A retained route owns local metre samples only. Charge every
        // shared edge to the replacement graph's capacity, exactly as for
        // a fresh search. Never retain any nodes from the previous graph.
        void KeepWalk(TownCrowdRoute route,Dictionary<Int3,PointNode> vertices)
        {
            PointNode Vertex(Vector2 p)=>vertices[(Int3)new Vector3(p.x,0,p.y)];
            var previous=Vertex(route.Stop(0).at);
            var last=Vertex(route.Stop(route.StopCount-1).at);
            survey.occupied??=new HashSet<long>();
            if(!survey.occupied.Add(Endpoints(previous,last)))return;
            for(int i=1;i<route.StopCount;i++)
            {
                var next=Vertex(route.Stop(i).at);
                ChargeWalk(previous,next,Point(previous),Point(next));
                previous=next;
            }
            Routes.Add(route);
        }

        // Only choose trips as the two A* slots become available. A failed
        // request can still use the same fallback sequence as a sparse street.
        IEnumerator<(int start,int end)> SelectTrips((int id,Vector2 at,uint area,float radius)[] stops,int n)
        {
            var used = new HashSet<long>();
            // At the edge of a town many samples fall outside the street grid.
            // Keep the first local trips, then favour nearby unused pavements
            // over repeatedly snapping to the very same stretch of the ring.
            var demand = era>=4 ? new float[n] : null;
            const float spread=32f, costPerTrip=24f;
            for (int i=0;i<MaxRoutes*3;i++)
            {
                float a = i*2.39996323f;
                var direction = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                float radius = i < 10 ? i * 8f : 92f + 155f * TownCrowdResident.Fraction((uint)i+673);
                var start = centre + direction * radius;
                float score = float.MaxValue, tiedRadius=float.MaxValue;
                int pick = 0;
                for (int j=0;j<n;j++)
                {
                    float dx=stops[j].at.x-start.x, dy=stops[j].at.y-start.y;
                    float dist=dx*dx+dy*dy;
                    if (dist > score) continue;
                    if (demand!=null && i>=3 && demand[j]>0)
                    {
                        float cost=Mathf.Sqrt(dist)+demand[j];
                        dist=cost*cost;
                        if (dist>score) continue;
                    }
                    if(dist==score && stops[j].radius>=tiedRadius)continue;
                    pick = j;
                    score = dist;
                    tiedRadius=stops[j].radius;
                }
                int from=stops[pick].id;
                var here=stops[pick].at;
                uint area=stops[pick].area;
                int best = -1;
                score = float.MaxValue;
                tiedRadius=float.MaxValue;
                float turn = i < 10 ? 2.38f : 1.73f;
                float minimum = i >= 3 && i < MaxRoutes*2 ? 41f : 14f;
                var target = here + new Vector2(Mathf.Cos(a+turn),Mathf.Sin(a+turn))*Mathf.Lerp(68,174,TownCrowdResident.Fraction((uint)i+77));
                for (int j=0;j<n;j++)
                {
                    int to=stops[j].id;
                    if (to==from || area!=stops[j].area) continue;
                    var p=stops[j].at;
                    float dx=p.x-here.x, dy=p.y-here.y;
                    if (dx*dx+dy*dy < minimum*minimum) continue;
                    dx=p.x-target.x; dy=p.y-target.y;
                    float d=dx*dx+dy*dy;
                    if (d > score || (d==score && stops[j].radius>=tiedRadius) || used.Contains(Pair(from,to))) continue;
                    tiedRadius=stops[j].radius;
                    best = to; score = d;
                }
                if (best<0) continue;
                used.Add(Pair(from,best));
                if (survey.onApproach!=null && survey.onApproach(here))
                {
                    int door=EarlierDoor(from,best);
                    if(door>=0 && used.Add(Pair(door,best)))from=door;
                }
                // Account for the original candidate in the demand field,
                // without re-querying a trip already seated on this graph.
                if(survey.occupied==null || !survey.occupied.Contains(Endpoints(points[from],points[best])))
                    yield return (from,best);
                if (demand==null || i>=MaxRoutes) continue;
                var there=Point(points[best]);
                for (int j=0;j<n;j++)
                {
                    if (stops[j].area!=area) continue;
                    var at=stops[j].at;
                    float x=at.x-here.x, y=at.y-here.y, u=at.x-there.x, v=at.y-there.y;
                    float d=Mathf.Min(x*x+y*y,u*u+v*v);
                    if (d<spread*spread) demand[j]+=costPerTrip*(1f-d/(spread*spread));
                }
            }
        }

        // A municipal link has no doors. Treat a departure picked on the
        // connector as a point along the walk. Look back one short block
        // on the same kerb and let the regular A* query choose its full path.
        int EarlierDoor(int from,int to)
        {
            var origin=points[from];
            var here=origin;
            var away=Point(origin)-Point(points[to]);
            float reach=Mathf.Min(42f,away.magnitude*.4f), walked=0;
            PointNode last=null;
            for(int k=0;k<32 && walked<reach && here.connections!=null;k++)
            {
                PointNode next=null;
                float best=0;
                foreach(var c in here.connections)
                {
                    if(!c.isOutgoing || c.node==last || c.node is not PointNode node ||
                        !survey.TryWidth(here,node,out _) && !survey.TryWidth(node,here,out _))continue;
                    if(last!=null && next!=null) { next=null; break; }
                    float projection=last==null ? Vector2.Dot((Point(node)-Point(here)).normalized,away) : 1;
                    if(projection<=best)continue;
                    next=node; best=projection;
                }
                if(next==null || next==origin || next==points[to])break;
                walked+=Vector2.Distance(Point(here),Point(next));
                last=here; here=next;
            }
            if(!(walked>8) || survey.onApproach(Point(here)))return -1;
            return here is PavementNode paved && (uint)paved.Slot<(uint)points.Count && points[paved.Slot]==here ?
                paved.Slot : Array.IndexOf(points.Array,here,0,points.Count);
        }

        static long Pair(int a,int b) => ((long)Math.Min(a,b)<<32) | (uint)Math.Max(a,b);
        static long Endpoints(GraphNode a,GraphNode b)=>Pair((int)a.NodeIndex,(int)b.NodeIndex);

        void ChargeWalk(GraphNode a,GraphNode b,Vector2 from,Vector2 to)
        {
            long edge=Endpoints(a,b);
            survey.tripsOnEdge.TryGetValue(edge,out int count);
            survey.tripsOnEdge[edge]=count+1;
            // Keep local foot traffic visible in a close view.
            var mid=(from+to)*.5f;
            float proximity=Mathf.Clamp01(1f-(mid-centre).sqrMagnitude/(44f*44f));
            survey.stretches.Add((edge,Routes.Count,Vector2.Distance(from,to)*(1f+proximity)));
        }

        // Trips that use the same physical pavement in either direction share
        // its capacity. Only a finished A* window reaches the census.
        void FinishSurvey()
        {
            foreach (var s in survey.stretches) walkingMetres[s.route]+=s.metres/survey.tripsOnEdge[s.edge];
            survey=null;
        }

        internal void WalkingCapacity(float[] metres)
        {
            if(Ready && survey!=null)FinishSurvey();
            Array.Copy(walkingMetres,metres,Routes.Count);
        }

        internal void Step()
        {
            if (disposed || survey==null || !engine || engine!=AstarPath.active) return;
            // Non-blocking. At most two requests in flight. Unity may deliver their callbacks
            // after the camera has returned to the map or the town has changed.
            using var measure=sendRequests.Auto();
            int limit = sent+2;
            while (sent < limit && pending < 2 && pending + Routes.Count < MaxRoutes && pairs!=null)
            {
                if (!pairs.MoveNext()) { EndSelection(); break; }
                var pair = pairs.Current;
                sent++;
                var start = points[pair.start]; var goal = points[pair.end];
                var query = ABPath.Construct((Vector3)start.position,(Vector3)goal.position,p =>
                {
                    pending--;
                    if (disposed || p.error || p.path.Count < 2 || p.path[0] != start || p.path[p.path.Count-1] != goal) return;
                    float half = 10;
                    var way = new Vector2[p.path.Count];
                    bool[] cross = null, interior = null;
                    var space = era>=4 ? new (float room,float limit)[way.Length] : null;
                    for (int i=0;i<way.Length;i++)
                    {
                        var at = p.path[i];
                        if (!TryClearance(at,out float width)) return;
                        half = Mathf.Min(half,width);
                        way[i] = Point(at);
                        if(i>0 && i+1<way.Length && survey.IsInterior(at) &&
                            at is PointNode middle && middle.connections.Length==2)
                        {
                            interior ??= new bool[way.Length];
                            interior[i]=true;
                        }
                        if (i>0 && survey.IsMarked(p.path[i-1],at))
                        {
                            cross ??= new bool[way.Length];
                            cross[i] = true;
                            space[i] = (.27f,.27f);
                        }
                        else if (space!=null && i>0)
                        {
                            var prev = p.path[i-1];
                            if (!survey.TryWidth(prev,at,out space[i]))
                                survey.TryWidth(at,prev,out space[i]);
                        }
                    }
                    if (era>=4)
                    {
                        for (int i=1;i<way.Length;i++)
                            ChargeWalk(p.path[i-1],p.path[i],way[i-1],way[i]);
                    }
                    TownDistrict district = (pair.start % 5) switch
                    {
                        0 => TownDistrict.Trade, 1 => TownDistrict.Housing,
                        2 => TownDistrict.Civic, _ => TownDistrict.Production
                    };
                    var route=new TownCrowdRoute(way,district,half,half,null,era>=4,cross,space,interior);
                    // The last free slot can rediscover the very same walk.
                    if(survey.lastWalk?.SameWalk(route)==true)route=survey.lastWalk;
                    Routes.Add(route);
                    if (Routes.Count==MaxRoutes) EndSelection();
                });
                query.nnConstraint.graphMask = GraphMask.FromGraph(graph);
                query.heuristic = Heuristic.Euclidean;
                query.heuristicScale = .95f;
                pending++;
                AstarPath.StartPath(query);
            }
            if(Ready)FinishSurvey();
        }

        void EndSelection()
        {
            pairs?.Dispose();
            pairs=null;
#if UNITY_EDITOR
            candidateSnapshot=null;
#endif
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            EndSelection();
            survey=null;
            FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
            Routes.Clear();
        }
    }
}
