using System;
using System.Collections.Generic;
using System.IO;
namespace Orbis.Flat
{
    public enum StreetClass : byte { Lane, Street, Arterial, Trunk, Expressway, Rail }

    public sealed class StreetNode
    {
        public int Id; public CityPoint P; public readonly List<int> Edges = new List<int>();
    }

    public sealed class StreetEdge
    {
        public int Id, A, B; public StreetClass Class; public byte Era; public bool Alive = true; public bool Bridge;
        internal int FirstColumn,FirstRow;
        public int Born;   // growth call that laid it; halves of a split edge keep it
    }

    // Planar street graph. Every crossing is a node, so faces (blocks) can be walked directly.
    // Edges are never moved: growth only adds, splits (same geometry, same era) or kills them.
    public sealed partial class CityStreetGraph
    {
        public const double Cell = 64, NodeEps = .05;
        public readonly List<StreetNode> Nodes = new List<StreetNode>();
        public readonly List<StreetEdge> Edges = new List<StreetEdge>();
        readonly Dictionary<long, List<int>> edgeCells = new Dictionary<long, List<int>>();
        readonly Dictionary<long, List<int>> nodeCells = new Dictionary<long, List<int>>();
        public Func<double, double, bool> Blocked = (x, y) => false;   // water or steep ground
        public Func<double, double, bool> Water = (x, y) => false;
        // The 10 m planning field cannot distinguish every inlet or parcel
        // boundary. Verify the actual snapped segment before changing the graph.
        internal ICityGroundLimits Survey;
        // Reserved once when the old hall and park are surveyed. Do not let
        // either a generated segment or a snapped approach erase a monument.
        internal CityParcelIndex Reserves;
        internal CityRailTerminal PassengerTerminal;
        bool HitsReserve(CityPoint a,CityPoint b,StreetClass kind)
        {
            if(Reserves==null)return false;
            double width=PavedHalfWidth(kind);
            // Reserve the eventual carriageway even when the first street
            // is still a narrow earth lane.
            if(PlanEra<4 && kind!=StreetClass.Rail)
                width=Math.Max(width,HalfWidth(kind)+.18);
            return Reserves.Blocked(a,b,width+.18);
        }
        bool Allowed(CityPoint a,CityPoint b,StreetClass kind)
        {
            if (HitsReserve(a,b,kind)) return false;
            if (Survey==null) return true;
            int n=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/1.5));
            for(int i=0;i<=n;i++)
            {
                var p=CityPoint.Lerp(a,b,(double)i/n);
                if(Survey.StopRoad(p.X,p.Y))return false;
            }
            return true;
        }
        public int Generation;   // current growth call; only streets laid in it may still be tidied away

        public static double HalfWidth(StreetClass c) => c switch
        {
            StreetClass.Lane => 2.5, StreetClass.Street => 5, StreetClass.Arterial => 11, StreetClass.Trunk => 8,
            StreetClass.Expressway => 16, _ => 5
        };

        // The street centreline is permanent. Its developed width is derived from
        // the current stage, so the version-1 graph payload stays unchanged.
        internal int PlanEra=5;
        internal bool LimitedFrontage;
        public const double RailHalfWidth=2.2;
        public double RoadHalfWidth(StreetClass c)
        {
            if (c==StreetClass.Rail) return RailHalfWidth;
            if (PlanEra<=1) return c==StreetClass.Trunk ? 3.2 : 1.5;
            if (PlanEra<=3) return c switch
            {
                StreetClass.Lane=>1.52, StreetClass.Street=>2.72,
                StreetClass.Arterial=>4.35, StreetClass.Trunk=>3.55, _=>HalfWidth(c)
            };
            if (LimitedFrontage) return c switch
            {
                StreetClass.Lane=>1.9, StreetClass.Street=>3.2,
                StreetClass.Arterial=>5.18, StreetClass.Trunk=>4.6, _=>HalfWidth(c)
            };
            return HalfWidth(c);
        }

        public double PavedHalfWidth(StreetClass c) =>
            RoadHalfWidth(c) + (PlanEra <= 1 || c == StreetClass.Rail ? 0 : .18);

        // Test the trunk footprint against the same widths used by the mesh.
        // The canopy may overhang. Query the existing cells without allocating
        // an iterator and a HashSet for each visible tree on each camera pan.
        public bool InPaving(CityPoint p, double radius)
        {
            double pad = HalfWidth(StreetClass.Expressway) + .18 + radius;
            for (int j=C(p.Y-pad);j<=C(p.Y+pad);j++)
            for (int i=C(p.X-pad);i<=C(p.X+pad);i++)
            {
                if (!edgeCells.TryGetValue(Key(i,j),out var edges)) continue;
                foreach (var id in edges)
                {
                    var edge = Edges[id];
                    if (edge.Alive && CityGeometry.SegmentDistance(p,PA(edge),PB(edge),out _) <
                        PavedHalfWidth(edge.Class) + radius) return true;
                }
            }
            return false;
        }

        // Int64 hashes XOR the halves. Mix the column by an odd factor
        // so nearby signed cells spread over different dictionary buckets
        // while the full 64-bit key still identifies a unique (i,j).
        static long Key(int i, int j) => unchecked((long)((uint)i*0x9E3779B1u) << 32) | (uint)j;
        static int C(double v) => (int)Math.Floor(v / Cell);

        public CityPoint P(int node) => Nodes[node].P;
        public CityPoint PA(StreetEdge e) => Nodes[e.A].P;
        public CityPoint PB(StreetEdge e) => Nodes[e.B].P;

        public int Degree(int node)
        {
            int d = 0; foreach (int e in Nodes[node].Edges) if (Edges[e].Alive) d++; return d;
        }

        public int FindNode(CityPoint p, double radius)
        {
            int best = -1; double bd = radius;
            int ci = C(p.X), cj = C(p.Y), reach = (int)Math.Ceiling(radius / Cell);
            for (int i = ci - reach; i <= ci + reach; i++)
                for (int j = cj - reach; j <= cj + reach; j++)
                    if (nodeCells.TryGetValue(Key(i, j), out var list))
                        foreach (int n in list)
                        {
                            double d = CityPoint.Distance(Nodes[n].P, p);
                            if (d < bd && Degree(n) != 0) { bd = d; best = n; }
                        }
            return best;
        }

        public int NodeAt(CityPoint p)
        {
            // Positions on opposite sides of a spatial index boundary still
            // refer to the same abutment. Almost every query visits one cell.
            int right=C(p.X+NodeEps),top=C(p.Y+NodeEps);
            int best=-1;
            double limit=NodeEps*NodeEps;
            for(int x=C(p.X-NodeEps);x<=right;x++)
            for(int y=C(p.Y-NodeEps);y<=top;y++)
            {
                if(!nodeCells.TryGetValue(Key(x,y),out var list))continue;
                foreach(int id in list)
                {
                    var d=Nodes[id].P-p;
                    double square=CityPoint.Dot(d,d);
                    if(square==0)return id;
                    if(square<limit){best=id;limit=square;}
                }
            }
            if(best>=0)return best;
            NodeAtExact(p);
            return Nodes.Count-1;
        }

        int AddEdge(int a, int b, StreetClass cls, byte era, bool bridge = false)
        {
            var e = new StreetEdge { Id = Edges.Count, A = a, B = b, Class = cls, Era = era, Bridge = bridge, Born = Generation };
            Edges.Add(e); Nodes[a].Edges.Add(e.Id); Nodes[b].Edges.Add(e.Id);
            CityPoint p = Nodes[a].P, q = Nodes[b].P;
            e.FirstColumn=C(Math.Min(p.X,q.X));
            e.FirstRow=C(Math.Min(p.Y,q.Y));
            int right=C(Math.Max(p.X,q.X)),top=C(Math.Max(p.Y,q.Y));
            for (int i=e.FirstColumn;i<=right;i++)
                for (int j=e.FirstRow;j<=top;j++)
                {
                    if (!edgeCells.TryGetValue(Key(i, j), out var list)) edgeCells[Key(i, j)] = list = new List<int>();
                    list.Add(e.Id);
                }
            return e.Id;
        }

        public IEnumerable<int> EdgesNear(CityPoint p, CityPoint q, double pad)
        {
            foreach(int id in Nearby(p,q,pad))yield return id;
        }

        // Growth runs hundreds of thousands of short queries. The value
        // enumerator keeps a separate cursor per caller, including nested
        // queries, while EdgesNear retains the public lazy sequence.
        internal EdgeCursor Nearby(CityPoint p,CityPoint q,double pad)=>new EdgeCursor(this,p,q,pad);

        internal struct EdgeCursor
        {
            readonly CityStreetGraph graph;
            readonly int left,right,bottom,top;
            int x,y;
            bool active;
            List<int>.Enumerator cell;

            internal EdgeCursor(CityStreetGraph graph,CityPoint p,CityPoint q,double pad)
            {
                this.graph=graph;
                left=C(Math.Min(p.X,q.X)-pad);right=C(Math.Max(p.X,q.X)+pad);
                bottom=C(Math.Min(p.Y,q.Y)-pad);top=C(Math.Max(p.Y,q.Y)+pad);
                x=left;y=bottom;cell=default;active=false;
            }

            public EdgeCursor GetEnumerator()=>this;
            public int Current=>cell.Current;
            public bool MoveNext()
            {
                while(x<=right && y<=top)
                {
                    if(!active && graph.edgeCells.TryGetValue(Key(x,y),out var ids))
                    {
                        cell=ids.GetEnumerator();
                        active=true;
                    }
                    if(active)
                    {
                        while(cell.MoveNext())
                        {
                            // AddEdge registers every cell of the bounding
                            // rectangle. Only its first cell shared with the
                            // query yields this ID, in insertion order.
                            var edge=graph.Edges[cell.Current];
                            if(edge.Alive && (x==left || x==edge.FirstColumn) && (y==bottom || y==edge.FirstRow))return true;
                        }
                        active=false;
                    }
                    if(++y>top){y=bottom;x++;}
                }
                return false;
            }
        }

        public bool Connected(int a, int b)
        {
            foreach (int e in Nodes[a].Edges) { var x = Edges[e]; if (x.Alive && (x.A == b || x.B == b)) return true; }
            return false;
        }

        // Mark just the pieces that touch a surveyed channel. Keeping a
        // parent's flag on dry approaches removes them from the gate search.
        bool OverWater(CityPoint a,CityPoint b,bool fallback)
        {
            if (Survey==null) return fallback;
            int n=Math.Max(1,(int)Math.Ceiling((a-b).Length/1.25));
            for (int i=0;i<=n;i++)
            {
                var p=CityPoint.Lerp(a,b,(double)i/n);
                if (Survey.IsWater(p.X,p.Y)) return true;
            }
            return false;
        }

        // Split edge at a point lying on it; preserve its class, age and ownership.
        public int Split(int edge, CityPoint at)
        {
            var e = Edges[edge];
            int n = NodeAt(at);
            if (n == e.A || n == e.B) return n;
            e.Alive = false;
            Half(e.A,n);
            Half(n,e.B);
            return n;

            void Half(int a,int b)
            {
                bool bridge=OverWater(P(a),P(b),e.Bridge);
                if(PlanEra>=4 && !bridge && !e.Bridge && e.Class!=StreetClass.Rail)
                {
                    // Adjacent cuts can snap to the same vertex. The common
                    // chord belongs to the earlier street in either direction.
                    int far=a==n?b:a;
                    foreach(int id in Nodes[n].Edges)
                    {
                        var old=Edges[id];
                        if(!old.Alive || old.Bridge || old.Class==StreetClass.Rail ||
                            old.A!=far && old.B!=far)continue;
                        if(old.Era>e.Era || old.Era==e.Era && old.Born>e.Born)
                        {old.Class=e.Class;old.Era=e.Era;old.Born=e.Born;}
                        return;
                    }
                }
                Edges[AddEdge(a,b,e.Class,e.Era,bridge)].Born=e.Born;
            }
        }

        public void Kill(Predicate<StreetEdge> which)
        {
            foreach (var e in Edges) if (e.Alive && which(e)) e.Alive = false;
        }

        // Planned insertion (grids, walls-as-roads, rail, expressways): nodes every crossing, no constraints.
        public List<int> Insert(CityPoint a, CityPoint b, StreetClass cls, byte era)
        {
            if (CityPoint.Distance(a,b)<NodeEps*4 || !Allowed(a,b,cls)) return new List<int>();
            return InsertSurveyed(a,b,cls,era);
        }

        public List<int> InsertBridge(CityPoint a,CityPoint b,StreetClass cls,byte era)
        {
            if(HitsReserve(a,b,cls) || !CityBridgeSurvey.CanCross(this,a,b,cls,era))return new List<int>();
            return InsertSurveyed(a,b,cls,era);
        }

        // Bridges and shared thresholds have already been checked against the physical
        // shoreline on both sides of a municipal limit. Keep all graph splitting here.
        internal List<int> InsertSurveyed(CityPoint a, CityPoint b, StreetClass cls, byte era)
        {
            var made = new List<int>();
            var cuts = new List<(double t, int edge, CityPoint p)>();
            foreach (int id in Nearby(a, b, 1))
            {
                var e = Edges[id]; CityPoint p = PA(e), q = PB(e);
                if(e.Bridge && e.Class==StreetClass.Expressway && CityBridgeSurvey.IsFlyover(this,e))
                {
                    if(CityGeometry.Intersect(a,b,p,q,out _,out var uDeck) &&
                        uDeck>1e-6 && uDeck<1-1e-6)return made;
                    continue;
                }
                if (CityGeometry.Intersect(a, b, p, q, out double t, out double u))
                {
                    var x = CityPoint.Lerp(a, b, t);
                    cuts.Add((t, id, x));
                }
                else
                {
                    // endpoints of the new segment landing on an existing edge (T junction)
                    if (CityGeometry.SegmentDistance(a, p, q, out _) < NodeEps) cuts.Add((0, id, a));
                    if (CityGeometry.SegmentDistance(b, p, q, out _) < NodeEps) cuts.Add((1, id, b));
                    // The old bridge or gate approach is often laid first.
                    // Preserve its node when a later boulevard just touches
                    // it, including the ends of a shared collinear section.
                    if (CityGeometry.SegmentDistance(p, a, b, out double start) < NodeEps && start>0 && start<1)
                        cuts.Add((start, id, p));
                    if (CityGeometry.SegmentDistance(q, a, b, out double end) < NodeEps && end>0 && end<1)
                        cuts.Add((end, id, q));
                }
            }
            cuts.Sort((x, y) => x.t.CompareTo(y.t));
            var stops = new List<int> { NodeAt(a) };
            foreach (var c in cuts)
            {
                if (!Edges[c.edge].Alive)
                {
                    // the edge was split already by an earlier cut at the same spot; find the live half
                    int n0 = FindNode(c.p, NodeEps * 2);
                    if (n0 >= 0) { if (stops[stops.Count - 1] != n0) stops.Add(n0); continue; }
                    foreach (int id in Nearby(c.p, c.p, 1))
                        if (CityGeometry.SegmentDistance(c.p, PA(Edges[id]), PB(Edges[id]), out _) < NodeEps) { int n1 = Split(id, c.p); if (stops[stops.Count - 1] != n1) stops.Add(n1); break; }
                    continue;
                }
                int n = Split(c.edge, c.p);
                if (stops[stops.Count - 1] != n) stops.Add(n);
            }
            int last = NodeAt(b);
            if (stops[stops.Count - 1] != last) stops.Add(last);
            for (int i = 0; i + 1 < stops.Count; i++)
            {
                if (stops[i] == stops[i + 1] || Connected(stops[i], stops[i + 1])) continue;
                var x=P(stops[i]); var y=P(stops[i+1]);
                var mid=CityPoint.Lerp(x,y,.5);
                bool water=OverWater(x,y,Water(mid.X,mid.Y));
                made.Add(AddEdge(stops[i], stops[i + 1], cls, era, water));
            }
            return made;
        }

        // The caller surveyed both shoulders and excluded other streets.
        // Check every chord against the graph as well before publishing
        // the first vertex. A refused final chord must not leave an elbow.
        internal bool JoinAvenues(CityPoint[] path,StreetClass kind,byte era)
        {
            for(int i=1;i<path.Length;i++)
            {
                var a=path[i-1];var b=path[i];
                if((b-a).Length<1 || i+1<path.Length && FindNode(b,NodeEps)>=0 ||
                   !Allowed(a,b,kind) || OverWater(a,b,false))return false;
            }
            for(int i=1;i<path.Length;i++)
                InsertSurveyed(path[i-1],path[i],kind,era);
            return true;
        }

        public List<int> InsertPolyline(IReadOnlyList<CityPoint> pts, StreetClass cls, byte era, bool closed = false)
        {
            var made = new List<int>();
            int n = pts.Count;
            for (int i = 0; i < (closed ? n : n - 1); i++) made.AddRange(Insert(pts[i], pts[(i + 1) % n], cls, era));
            return made;
        }

        // Local constraints for organic growth (Parish & Mueller style):
        // stop at the first road it meets (T junction), snap to a nearby junction, refuse shallow angles,
        // near-parallel roads closer than a house row, water and steep ground.
        // Returns the end node, or -1 when the proposal is rejected; stopped means the branch closed on the network.
        public int Grow(int startNode, CityPoint dir, double length, StreetClass cls, byte era, out bool stopped)
            => Grow(P(startNode), startNode, -1, dir, length, cls, era, out stopped);

        internal bool NearHostEnd(CityPoint p,StreetEdge edge)=>
            CityPoint.Distance(p,PA(edge))<12 || CityPoint.Distance(p,PB(edge))<12;

        // startEdge >= 0: start in the middle of that edge at point a (the edge is split only on success).
        public int Grow(CityPoint a, int startNode, int startEdge, CityPoint dir, double length, StreetClass cls, byte era, out bool stopped)
        {
            stopped = false;
            if (Blocked(a.X, a.Y)) return -1;
            if (startEdge >= 0 && !Edges[startEdge].Alive)
            {
                // the seed's edge was split by an earlier branch: continue on the live piece under the point
                int live = -1;
                foreach (int id in Nearby(a, a, 1))
                    if (CityGeometry.SegmentDistance(a, PA(Edges[id]), PB(Edges[id]), out _) < 1e-6) { live = id; break; }
                if (live < 0) return -1;
                startEdge = live;
            }
            // The controlled belt and its flyovers admit only surveyed
            // ramps. An older rural trunk can still feed a suburb, with
            // its new junction downgraded to an arterial during finishing.
            if (era>=5 && (startEdge>=0 && Controlled(Edges[startEdge]) ||
                startNode>=0 && MotorwayJunction(startNode)))return -1;
            bool lane=era>=4 && cls==StreetClass.Lane;
            if(lane && !LaneAccess(a,startNode,startEdge))return -1;
            var forward=dir.Normalized;
            CityPoint b = a + forward * length;
            // pull back from water / steep ground
            for (double s = 4; s <= length; s += 4)
            {
                var q = a + forward * s;
                if (Blocked(q.X, q.Y)) { b = a + forward * Math.Max(0, s - 8); break; }
            }
            if (CityPoint.Distance(a, b) < 16) return -1;
            CityPoint probe = CityPoint.Lerp(a, b, 1.35);
            double bestT = double.MaxValue; int hitEdge = -1;
            foreach (int id in Nearby(a, probe, 1))
            {
                var e = Edges[id];
                if (e.A == startNode || e.B == startNode || id == startEdge) continue;
                if (CityGeometry.Intersect(a, probe, PA(e), PB(e), out double t, out _) && t > 1e-6 && t < bestT) { bestT = t; hitEdge = id; }
            }
            CityPoint end = b; int snapNode = -1;
            if (hitEdge >= 0)
            {
                var e = Edges[hitEdge];
                if (e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway) return -1;
                if (CityGeometry.AngleBetween(b - a, PB(e) - PA(e), false) < 28 * Math.PI / 180) return -1;
                end = CityPoint.Lerp(a, probe, bestT); stopped = true;
                // Resolve a near-end T before splitting either road. A snap
                // can move the opening across the 52 m exclusion boundary.
                if(era>=4)
                {
                    if(CityPoint.Distance(end,PA(e))<8)snapNode=e.A;
                    else if(CityPoint.Distance(end,PB(e))<8)snapNode=e.B;
                    if(snapNode>=0)
                    {
                        if(MotorwayJunction(snapNode))return -1;
                        end=P(snapNode);
                    }
                    else if(CityGeometry.AngleBetween(end-a,PB(e)-PA(e),false)<30*Math.PI/180)return -1;
                }
            }
            else
            {
                snapNode = FindNode(b, .45 * length);
                if (snapNode == startNode || startEdge >= 0 && snapNode >= 0 && (snapNode == Edges[startEdge].A || snapNode == Edges[startEdge].B)) snapNode = -1;
                if (era>=5 && snapNode>=0 && MotorwayJunction(snapNode))return -1;
                if (snapNode >= 0) { end = P(snapNode); stopped = true; }
            }
            if (lane && !LaneAccess(end,snapNode,hitEdge))return -1;
            if (CityPoint.Distance(a, end) < 10) return -1;
            if (Water((a.X + end.X) * .5, (a.Y + end.Y) * .5)) return -1;
            // a block must be at least a house row deep
            if (cls <= StreetClass.Street)
            {
                CityPoint m = CityPoint.Lerp(a, end, .5);
                double clear = cls == StreetClass.Lane ? 26 : 34;
                foreach (int id in Nearby(m, m, clear))
                {
                    var e = Edges[id];
                    if (e.A == startNode || e.B == startNode || e.A == snapNode || e.B == snapNode || id == hitEdge || id == startEdge) continue;
                    if (CityGeometry.SegmentDistance(m, PA(e), PB(e), out _) < clear &&
                        CityGeometry.AngleBetween(end - a, PB(e) - PA(e), false) < 40 * Math.PI / 180) return -1;
                }
            }
            if (startEdge >= 0)
            {
                var host = Edges[startEdge];
                if (!host.Alive || CityGeometry.AngleBetween(end - a, PB(host) - PA(host), false) < 34 * Math.PI / 180) return -1;
                if (NearHostEnd(a,host)) return -1;
            }
            else if (!AnglesClear(startNode, end - a, 34)) return -1;
            if (snapNode >= 0)
            {
                if (startNode >= 0 && Connected(startNode, snapNode) || !AnglesClear(snapNode, a - end, 30)) return -1;
            }
            // the final segment (after snapping) must not cut through any other road
            {
                CityPoint finalEnd = end;
                if (hitEdge >= 0 && era < 4)
                {
                    var he = Edges[hitEdge];
                    if (CityPoint.Distance(end, PA(he)) < 8) finalEnd = PA(he); else if (CityPoint.Distance(end, PB(he)) < 8) finalEnd = PB(he);
                }
                if (!Allowed(a,finalEnd,cls)) return -1;
                // A side street has no bridge budget. Snapping its last
                // metre to a node on the opposite bank still needs a survey.
                if(Survey!=null &&
                   (!CityAvenueConnections.DryShoulders(this,a,finalEnd,cls) ||
                    !stopped && cls<=StreetClass.Street &&
                        !CityAvenueConnections.DryHead(this,a,finalEnd,cls)))return -1;
                double fl = CityPoint.Distance(a, finalEnd);
                for (double sdist = 2; sdist < fl - 1; sdist += 4)
                {
                    var q = CityPoint.Lerp(a, finalEnd, sdist / fl);
                    if (Water(q.X, q.Y)) return -1;
                }
                foreach (int id in Nearby(a, finalEnd, 1))
                {
                    var e = Edges[id];
                    if (id == startEdge || id == hitEdge || e.A == startNode || e.B == startNode || e.A == snapNode || e.B == snapNode) continue;
                    if (CityPoint.Distance(PA(e), finalEnd) < NodeEps || CityPoint.Distance(PB(e), finalEnd) < NodeEps) continue;
                    if (CityGeometry.Intersect(a, finalEnd, PA(e), PB(e), out double t, out _) && t > 1e-6 && t < 1 - 1e-6) return -1;
                }
            }
            if (startEdge >= 0) startNode = Split(startEdge, a);
            int endNode;
            if (hitEdge >= 0 && era>=4)
                endNode=snapNode>=0?snapNode:Split(hitEdge,end);
            else if (hitEdge >= 0)
            {
                // Preserve the split order of the pre-industrial survey.
                var e = Edges[hitEdge];
                if (CityPoint.Distance(end, PA(e)) < 8) endNode = e.A;
                else if (CityPoint.Distance(end, PB(e)) < 8) endNode = e.B;
                else endNode = Split(hitEdge, end);
                if (endNode == startNode || Connected(startNode, endNode) || !AnglesClear(endNode, a - P(endNode), 30)) return -1;
            }
            else endNode = snapNode >= 0 ? snapNode : NodeAt(end);
            AddEdge(startNode, endNode, cls, era);
            return endNode;
        }

        static bool Controlled(StreetEdge e)=>e.Class==StreetClass.Expressway && (e.Era==5 || e.Bridge);

        bool MotorwayJunction(int node)
        {
            foreach(int id in Nodes[node].Edges)
                if(Edges[id].Alive && Controlled(Edges[id]))return true;
            return false;
        }

        bool AnglesClear(int node, CityPoint dir, double degrees)
        {
            foreach (int id in Nodes[node].Edges)
            {
                var e = Edges[id]; if (!e.Alive) continue;
                int other = e.A == node ? e.B : e.A;
                if (CityGeometry.AngleBetween(dir, P(other) - P(node), true) < degrees * Math.PI / 180) return false;
            }
            return true;
        }

        // Join a dead end to the road ahead when one is close, otherwise drop short stubs.
        public void TidyDeadEnds(byte era, double reach = 48, double minLength = 40)
        {
            if (era == 5) CityAvenueConnections.FinishBelt(this);
            int count = Edges.Count;
            for (int id = 0; id < count; id++)
            {
                var e = Edges[id];
                if (!e.Alive || e.Era != era || e.Class > StreetClass.Street) continue;
                foreach (bool atB in new[] { true, false })
                {
                    int end = atB ? e.B : e.A, other = atB ? e.A : e.B;
                    if (Degree(end) != 1) continue;
                    CityPoint dir = P(end) - P(other);
                    double len = dir.Length;
                    int before = Edges.Count;
                    int reached = Grow(end, dir, reach, e.Class, era, out bool stopped);
                    if (reached >= 0 && stopped) break;
                    if (reached >= 0) { Edges[before].Alive = false; }
                    // only this call's own stubs are dropped: a street that stood at the end of an earlier call stays
                    if (len < minLength && Degree(end) == 1 && e.Born == Generation) e.Alive = false;
                    break;
                }
            }
        }

        public byte[] Encode()
        {
            using var m = new MemoryStream(); using var w = new BinaryWriter(m);
            w.Write(1); w.Write(Nodes.Count);
            foreach (var n in Nodes) { w.Write(n.P.X); w.Write(n.P.Y); }
            w.Write(Edges.Count);
            foreach (var e in Edges) { w.Write(e.A); w.Write(e.B); w.Write((byte)e.Class); w.Write(e.Era); w.Write(e.Alive); w.Write(e.Bridge); }
            return m.ToArray();
        }

        public static CityStreetGraph Decode(byte[] data)
        {
            var g = new CityStreetGraph();
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadInt32() != 1) throw new InvalidDataException("city street graph version");
            int nodes = r.ReadInt32();
            for (int i = 0; i < nodes; i++) g.NodeAtExact(new CityPoint(r.ReadDouble(), r.ReadDouble()));
            int edges = r.ReadInt32();
            for (int i = 0; i < edges; i++)
            {
                int a = r.ReadInt32(), b = r.ReadInt32(); var cls = (StreetClass)r.ReadByte(); byte era = r.ReadByte(); bool alive = r.ReadBoolean(); bool bridge = r.ReadBoolean();
                int id = g.AddEdge(a, b, cls, era, bridge); g.Edges[id].Alive = alive;
            }
            return g;
        }

        void NodeAtExact(CityPoint p)
        {
            var node = new StreetNode { Id = Nodes.Count, P = p }; Nodes.Add(node);
            long k = Key(C(p.X), C(p.Y));
            if (!nodeCells.TryGetValue(k, out var list)) nodeCells[k] = list = new List<int>();
            list.Add(node.Id);
        }
    }
}
