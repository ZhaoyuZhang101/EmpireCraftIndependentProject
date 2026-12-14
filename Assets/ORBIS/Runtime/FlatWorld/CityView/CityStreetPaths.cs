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
        readonly List<PointNode> points = new List<PointNode>();
        readonly Dictionary<GraphNode,float> clearance = new Dictionary<GraphNode,float>();
        readonly List<int> candidates = new List<int>();
        readonly List<(int start,int end)> pairs = new List<(int,int)>();
        readonly Dictionary<int,PointNode> bySurvey = new Dictionary<int,PointNode>();
        internal readonly List<TownCrowdRoute> Routes = new List<TownCrowdRoute>();
        readonly int era;
        readonly HashSet<(GraphNode a,GraphNode b)> marked = new();
        readonly Dictionary<(GraphNode,GraphNode),float> passing = new();
        int pending, sent;
        bool disposed;
        internal int Nodes => points.Count;
        internal int Searches => sent;
        internal bool Ready => pending == 0 && (sent >= pairs.Count || Routes.Count >= MaxRoutes);
        internal bool HasCentre(Vector3 focus) => (centre - new Vector2(focus.x,focus.z)).sqrMagnitude < 210*210;
        internal const int MaxRoutes = 22;

        static Vector2 XZ(Vector3 p) => new Vector2(p.x,p.z);
        static Vector2 XZ(CityPoint p) => new Vector2((float)p.X,(float)p.Y);
        static Vector2 Point(GraphNode n) => XZ((Vector3)n.position);
        internal CityStreetPaths(AstarPath engine, CityGrowth city, Vector3 focus, Func<CityPoint,CityPoint,bool> closed,
            IReadOnlyList<(CityPoint a, CityPoint b, float room)> footways, IReadOnlyList<(CityPoint a, CityPoint b)> crossings)
        {
            this.engine = engine;
            era = city.Era;
            centre = XZ(focus);
            var source = city.Graph;
            var origin = new CityPoint(centre.x,centre.y);
            if (!engine || engine != AstarPath.active) return;
            graph = FlatPlanetPathfinder.ReplacePointGraph(engine,null,g =>
            {
                g.name = "ORBIS · residential footpaths";
                g.optimizeForSparseGraph = true;
                g.nodes = new PointNode[128];
                PointNode At(int key,CityPoint at,float width)
                {
                    if (key >= 0 && bySurvey.TryGetValue(key, out var old))
                    {
                        clearance[old] = Mathf.Min(clearance[old],width);
                        return old;
                    }
                    var pos = XZ(at);
                    var node = g.AddNode((Int3)new Vector3(pos.x,0,pos.y));
                    if (key >= 0) bySurvey[key] = node;
                    clearance[node] = width;
                    if ((pos-centre).sqrMagnitude <= 420*420) candidates.Add(points.Count);
                    points.Add(node);
                    return node;
                }
                if (era >= 4)
                {
                    // A* runs directly on the pavement, never via a median or a
                    // shortcut between different sidewalks at an intersection.
                    var vertices = new Dictionary<Int3,PointNode>();
                    PointNode WalkPoint(CityPoint p)
                    {
                        var key = (Int3)new Vector3((float)p.X,0,(float)p.Y);
                        if (vertices.TryGetValue(key,out var node)) return node;
                        return vertices[key] = At(-1,p,0);
                    }
                    if (footways == null) return;
                    foreach (var (a,b,room) in footways)
                    {
                        if (CityGeometry.SegmentDistance(origin,a,b,out _) > 550) continue;
                        int steps = Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/22));
                        var last = a;
                        for (int j=1;j<=steps;j++)
                        {
                            var p = CityPoint.Lerp(a,b,j/(double)steps);
                            if ((p-origin).Length <= 610 && (last-origin).Length <= 610 &&
                                (closed == null || !closed(last,p)))
                            {
                                var x = WalkPoint(last);
                                var y = WalkPoint(p);
                                if (x != y)
                                {
                                    GraphNode.Connect(x,y,(uint)Math.Max(1,Math.Ceiling(CityPoint.Distance(last,p)*1000)));
                                    passing[(x,y)] = room;
                                }
                            }
                            last = p;
                        }
                    }
                    if (crossings != null)
                    {
                        foreach (var (a,b) in crossings)
                        {
                            if (!vertices.TryGetValue((Int3)new Vector3((float)a.X,0,(float)a.Y),out var x) ||
                                !vertices.TryGetValue((Int3)new Vector3((float)b.X,0,(float)b.Y),out var y) ||
                                x==y || (closed!=null && closed(a,b))) continue;
                            // A small waiting cost favours staying on the same kerb.
                            GraphNode.Connect(x,y,(uint)Math.Ceiling((CityPoint.Distance(a,b)+2.5)*1000));
                            marked.Add((x,y)); marked.Add((y,x));
                        }
                    }
                    return;
                }
                // Split long roads so the urban traffic can also stop between junctions.
                // Roads leading out of a closed gate are cut on either side of its actual leaves.
                foreach (var i in source.EdgesNear(origin,origin,550))
                {
                    var e = source.Edges[i];
                    if (e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway) continue;
                    var a = source.PA(e);
                    var b = source.PB(e);
                    float width = (float)source.RoadHalfWidth(e.Class);
                    double span = CityPoint.Distance(a,b);
                    if (span < .015) continue;
                    int count = Math.Max(1,(int)Math.Ceiling(span/35));
                    PointNode prev = null;
                    CityPoint last = default;
                    for (int j=0;j<=count;j++)
                    {
                        var p = CityPoint.Lerp(a,b,j/(double)count);
                        if ((p-origin).Length > 610) { prev=null; continue; }
                        var here = At(j==0 ? e.A : j==count ? e.B : -1,p,width);
                        if (prev != null && (closed == null || !closed(last,p)))
                            GraphNode.Connect(prev,here,(uint)Math.Max(1,Math.Ceiling(CityPoint.Distance(last,p)*1000)));
                        last = p;
                        prev = here;
                    }
                }
            });
            if (points.Count < 2) return;
            // Survey points are very dense around joins and crossings. Distribute
            // trips by metres of street instead of by the order of nearby vertices.
            candidates.Sort((a,b) =>
            {
                int byDistance = (Point(points[a])-centre).sqrMagnitude.CompareTo((Point(points[b])-centre).sqrMagnitude);
                return byDistance != 0 ? byDistance : a.CompareTo(b);
            });
            int n = candidates.Count;
            if (n < 2) return;
            var used = new HashSet<long>();
            for (int i=0;i<MaxRoutes*3;i++)
            {
                float a = i*2.39996323f;
                var direction = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                float radius = i < 10 ? i * 8f : 92f + 155f * TownCrowdResident.Fraction((uint)i+673);
                var start = centre + direction * radius;
                float score = float.MaxValue;
                int from = candidates[0];
                for (int j=0;j<n;j++)
                {
                    int candidate = candidates[j];
                    float dist = (Point(points[candidate])-start).sqrMagnitude;
                    if (dist >= score) continue;
                    from = candidate;
                    score = dist;
                }
                var here = Point(points[from]);
                int best = -1;
                score = float.MaxValue;
                float turn = i < 10 ? 2.38f : 1.73f;
                float minimum = i >= 3 && i < MaxRoutes*2 ? 41f : 14f;
                var target = here + new Vector2(Mathf.Cos(a+turn),Mathf.Sin(a+turn))*Mathf.Lerp(68,174,TownCrowdResident.Fraction((uint)i+77));
                for (int j=0;j<n;j++)
                {
                    int to = candidates[j];
                    if (to==from || points[from].Area != points[to].Area) continue;
                    var p = Point(points[to]);
                    if ((p-here).sqrMagnitude < minimum*minimum) continue;
                    float d = (p-target).sqrMagnitude;
                    if (d >= score || used.Contains(Pair(from,to))) continue;
                    best = to; score = d;
                }
                if (best >= 0) { used.Add(Pair(from,best)); pairs.Add((from,best)); }
            }
        }

        static long Pair(int a,int b) => ((long)Math.Min(a,b)<<32) | (uint)Math.Max(a,b);
        internal void Step()
        {
            if (disposed || Ready || !engine || engine!=AstarPath.active) return;
            // Non-blocking. At most two requests in flight. Unity may deliver their callbacks
            // after the camera has returned to the map or the town has changed.
            int limit = Math.Min(sent+2, pairs.Count);
            while (sent < limit && pending < 2 && pending + Routes.Count < MaxRoutes)
            {
                var pair = pairs[sent++];
                var start = points[pair.start]; var goal = points[pair.end];
                var query = ABPath.Construct((Vector3)start.position,(Vector3)goal.position,p =>
                {
                    pending--;
                    if (disposed || p.error || p.path.Count < 2 || p.path[0] != start || p.path[p.path.Count-1] != goal) return;
                    float half = 10;
                    var way = new Vector2[p.path.Count];
                    bool[] cross = null;
                    var space = era>=4 ? new float[way.Length] : null;
                    for (int i=0;i<way.Length;i++)
                    {
                        var at = p.path[i];
                        if (!clearance.TryGetValue(at,out float width)) return;
                        half = Mathf.Min(half,width);
                        way[i] = Point(at);
                        if (i>0 && marked.Contains((p.path[i-1],at)))
                        {
                            cross ??= new bool[way.Length];
                            cross[i] = true;
                            space[i] = .27f;
                        }
                        else if (space!=null && i>0)
                        {
                            var prev = p.path[i-1];
                            if (!passing.TryGetValue((prev,at),out space[i]))
                                passing.TryGetValue((at,prev),out space[i]);
                        }
                    }
                    TownDistrict district = (pair.start % 5) switch
                    {
                        0 => TownDistrict.Trade, 1 => TownDistrict.Housing,
                        2 => TownDistrict.Civic, _ => TownDistrict.Production
                    };
                    Routes.Add(new TownCrowdRoute(way,district,half,half,null,era>=4,cross,space));
                });
                query.nnConstraint.graphMask = GraphMask.FromGraph(graph);
                query.heuristic = Heuristic.Euclidean;
                query.heuristicScale = .95f;
                pending++;
                AstarPath.StartPath(query);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
            Routes.Clear();
        }
    }
}
