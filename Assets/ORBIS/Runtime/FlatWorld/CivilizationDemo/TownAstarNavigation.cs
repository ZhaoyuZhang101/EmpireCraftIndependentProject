using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EmpireCraft.Core;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Town metre grids and spherical road tiles owned by this demo on the shared A* engine.</summary>
    internal sealed class TownAstarNavigation : IDisposable
    {
        const float Cell = .75f;
        const int HalfX = 26, HalfZ = 20, GridWidth = 2 * HalfX + 1, GridHeight = 2 * HalfZ + 1;
        const int RoadRadius = 16;
        readonly AstarPath engine;
        static readonly ConditionalWeakTable<TownSettlement, TownAstarNavigation> owners =
            new ConditionalWeakTable<TownSettlement, TownAstarNavigation>();
        readonly Dictionary<TownSettlement, District> districts = new Dictionary<TownSettlement, District>();
        Dictionary<int, RoadNode> roadNodes = new Dictionary<int, RoadNode>();
        PointGraph roadGraph;
        RoadTraversal roadTraversal;
        WorldData roadWorld;
        FlatTerrainFacts roadFacts;
        FlatGeographicSurface roadShore;
        int roadStart = -1, roadTerrainRevision, roadTileRevision;
        bool disposed;
        internal int ResidentPathsFound { get; private set; }
        internal int RoadPathsFound { get; private set; }
        internal int BoundTownCount => districts.Count;
        internal bool HasRoadGraph => roadGraph != null;

        sealed class District
        {
            public TownSettlement Town;
            public PointGraph Graph;
            public readonly PointNode[] Cells = new PointNode[GridWidth * GridHeight];
            public readonly Rect[] Footprints;
            public District(Rect[] footprints) { Footprints = footprints; }
        }

        sealed class RoadNode : PointNode
        {
            public readonly int Tile, Order;
            public RoadNode(AstarPath engine, int tile, int order) : base(engine) { Tile = tile; Order = order; }
        }

        sealed class RoadTraversal : ITraversalProvider
        {
            readonly WorldData world;
            readonly Dictionary<long, bool> edges = new Dictionary<long, bool>();

            public RoadTraversal(WorldData world) { this.world = world; }

            public bool CanTraverse(Path path, GraphNode from, GraphNode to)
            {
                if (!DefaultITraversalProvider.CanTraverse(path, to)) return false;
                var a = (RoadNode)from;
                var b = (RoadNode)to;
                // The original bidirectional connection samples from the later-added tile.
                // Keep that direction for river-bank stepping even when the path approaches from the other end.
                if (a.Order < b.Order) { var swap = a; a = b; b = swap; }
                long key = ((long)a.Tile << 32) | (uint)b.Tile;
                if (!edges.TryGetValue(key, out bool passable))
                {
                    passable = SettlementGround.RoadEdge(world, a.Tile, b.Tile);
                    edges.Add(key, passable);
                }
                return passable;
            }
        }

        public TownAstarNavigation(Transform owner)
        {
            if (!owner) throw new ArgumentNullException(nameof(owner));
            engine = FlatPlanetPathfinder.SharedEngine(owner);
        }

        public void BindTown(TownSettlement town)
        {
            if (disposed) throw new ObjectDisposedException(nameof(TownAstarNavigation));
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (districts.ContainsKey(town)) return;
            var footprints = new Rect[town.Lots.Length + town.Beds.Length + 1];
            for (int i = 0; i < town.Lots.Length; i++) footprints[i] = Footprint(town.Lots[i]);
            for (int i = 0; i < town.Beds.Length; i++)
                footprints[town.Lots.Length + i] = new Rect(town.Beds[i].Position - new Vector2(.54f, 1.02f), new Vector2(1.08f, 2.04f));
            footprints[footprints.Length - 1] = new Rect(town.WarehouseRack - new Vector2(.76f, .52f), new Vector2(1.52f, 1.04f));
            var district = new District(footprints) { Town = town };
            // Future building plots are reserved from the outset, including space for their scaffolding.
            district.Graph = FlatPlanetPathfinder.ReplacePointGraph(engine, null, graph =>
            {
                graph.name = "ORBIS town streets · " + town.Name;
                graph.optimizeForSparseGraph = true;
                graph.nodes = new PointNode[district.Cells.Length];
                var groundAt = new Dictionary<Vector2, int>();
                for (int z = 0; z < GridHeight; z++)
                for (int x = 0; x < GridWidth; x++)
                {
                    Vector2 p = GridPoint(x, z);
                    if (!Clear(district, p, p, groundAt)) continue;
                    var node = graph.AddNode((Int3)Ground(p));
                    district.Cells[z * GridWidth + x] = node;
                    // Only preceding neighbours are connected; each connection is bidirectional.
                    Connect(x - 1, z);
                    Connect(x, z - 1);
                    Connect(x - 1, z - 1);
                    Connect(x + 1, z - 1);
                    void Connect(int nx, int nz)
                    {
                        if (nx < 0 || nx >= GridWidth || nz < 0) return;
                        var other = district.Cells[nz * GridWidth + nx];
                        if (other == null) return;
                        Vector2 q = GridPoint(nx, nz);
                        if (!Clear(district, p, q, groundAt)) return;
                        Vector2 middle = (p + q) * .5f;
                        float streetDistance = Mathf.Min(Mathf.Abs(middle.x), Mathf.Abs(middle.y));
                        float cost = Vector2.Distance(p, q) * Mathf.Lerp(1f, 1.85f,
                            Mathf.InverseLerp(.9f, 2.5f, streetDistance));
                        GraphNode.Connect(node, other, (uint)Mathf.CeilToInt(cost * 1000));
                    }
                }
            });
            if (owners.TryGetValue(town, out var previous)) previous.UnbindTown(town);
            districts.Add(town, district);
            owners.Add(town, this);
            town.BindNavigation(this);
        }

        public void UnbindTown(TownSettlement town)
        {
            if (town == null || !districts.TryGetValue(town, out var district)) return;
            districts.Remove(town);
            owners.Remove(town);
            town.BindNavigation(null);
            FlatPlanetPathfinder.ReleasePointGraph(engine, district.Graph);
        }

        static Rect Footprint(TownSettlement.Lot lot)
        {
            // Ground-level bounds of TownArchitecture, including porch, front steps,
            // props and a 0.36 m resident capsule. Local building fronts face -Z.
            Vector2 half;
            float front;
            switch (lot.Kind)
            {
                case TownBuildingKind.Hall: half = new Vector2(4.02f, 2.65f); front = 3.33f; break;
                case TownBuildingKind.Cottage: half = new Vector2(2.04f, 1.98f); front = 2.09f; break;
                case TownBuildingKind.Granary: half = new Vector2(2.16f, 1.77f); front = 2.37f; break;
                case TownBuildingKind.Watchtower: half = new Vector2(1.76f, 1.67f); front = 2.15f; break;
                default: half = new Vector2(2.27f, 1.94f); front = 2.05f; break;
            }
            return Rect.MinMaxRect(lot.Position.x - half.x, lot.Position.y - front,
                lot.Position.x + half.x, lot.Position.y + half.y);
        }

        static Vector2 GridPoint(int x, int z) => new Vector2((x - HalfX) * Cell, (z - HalfZ) * Cell);
        static Vector3 Ground(Vector2 p) => new Vector3(p.x, 0, p.y);
        static Vector2 Local(PointNode n)
        {
            Vector3 p = (Vector3)n.position;
            return new Vector2(p.x, p.z);
        }

        // Segment/rectangle slab intersection also blocks diagonal cuts through footprint corners.
        static bool Overlap(float lo, float hi, float at, float delta, ref float enter, ref float leave)
        {
            if (Mathf.Abs(delta) < .00001f) return at >= lo && at <= hi;
            float a = (lo - at) / delta, b = (hi - at) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            leave = Mathf.Min(leave, Mathf.Max(a, b));
            return enter <= leave;
        }

        static bool Clear(District district, Vector2 a, Vector2 b, Dictionary<Vector2, int> groundAt = null)
        {
            Vector2 delta = b - a;
            float left = Mathf.Min(a.x, b.x), right = Mathf.Max(a.x, b.x);
            float bottom = Mathf.Min(a.y, b.y), top = Mathf.Max(a.y, b.y);
            foreach (Rect box in district.Footprints)
            {
                if (right < box.xMin || left > box.xMax || top < box.yMin || bottom > box.yMax) continue;
                float enter = 0f, leave = 1f;
                if (Overlap(box.xMin, box.xMax, a.x, delta.x, ref enter, ref leave)
                    && Overlap(box.yMin, box.yMax, a.y, delta.y, ref enter, ref leave)) return false;
            }
            return district.Town == null || district.Town.DryWorkSegment(a, b, groundAt);
        }

        internal bool CanWorkAt(TownSettlement town, Vector2 stance, Vector2 source) =>
            districts.TryGetValue(town, out var district) && Clear(district, stance, source);

        static PointNode AccessNode(District district, Vector2 position)
        {
            int x = Mathf.RoundToInt(position.x / Cell) + HalfX, z = Mathf.RoundToInt(position.y / Cell) + HalfZ;
            PointNode result = null;
            float closest = float.PositiveInfinity;
            for (int iz = Mathf.Max(0, z - 2); iz <= Mathf.Min(GridHeight - 1, z + 2); iz++)
            for (int ix = Mathf.Max(0, x - 2); ix <= Mathf.Min(GridWidth - 1, x + 2); ix++)
            {
                var n = district.Cells[iz * GridWidth + ix];
                if (n == null) continue;
                Vector2 p = GridPoint(ix, iz);
                float distance = (p - position).sqrMagnitude;
                if (distance >= closest || !Clear(district, position, p)) continue;
                closest = distance;
                result = n;
            }
            if (result != null || Mathf.Abs(position.x) <= HalfX * Cell && Mathf.Abs(position.y) <= HalfZ * Cell) return result;
            // An exterior worksite connects only by a dry, unobstructed approach to
            // a perimeter node on the same A* graph. The return uses the same test.
            void Gate(int ix, int iz)
            {
                var node = district.Cells[iz * GridWidth + ix];
                if (node == null) return;
                var point = GridPoint(ix, iz);
                float distance = (point - position).sqrMagnitude;
                if (distance >= closest || !Clear(district, position, point)) return;
                closest = distance;
                result = node;
            }
            for (int ix = 0; ix < GridWidth; ix += 2) { Gate(ix, 0); Gate(ix, GridHeight - 1); }
            for (int iz = 0; iz < GridHeight; iz += 2) { Gate(0, iz); Gate(GridWidth - 1, iz); }
            return result;
        }

        public bool TryFindLocal(TownSettlement town, Vector2 start, Vector2 goal, out Vector2[] points)
        {
            points = Array.Empty<Vector2>();
            if (disposed || !districts.TryGetValue(town, out var district)) return false;
            var a = AccessNode(district, start);
            var b = AccessNode(district, goal);
            if (!TryPath(district.Graph, a, b, out var path)) return false;
            try
            {
                var route = new List<Vector2>(path.path.Count + 1);
                foreach (var node in path.path) Append(Local((PointNode)node));
                Append(goal);
                if (route.Count == 0) route.Add(goal);
                points = route.ToArray();
                ResidentPathsFound++;
                return true;
                void Append(Vector2 p)
                {
                    Vector2 last = route.Count > 0 ? route[route.Count - 1] : start;
                    if ((p - last).sqrMagnitude < .000001f) return;
                    if (route.Count > 0)
                    {
                        Vector2 before = route.Count > 1 ? route[route.Count - 2] : start;
                        // Remove collinear points without changing the route or cutting corners.
                        if (Vector2.Dot((last - before).normalized, (p - last).normalized) > .99999f
                            && Clear(district, before, p)) route.RemoveAt(route.Count - 1);
                    }
                    route.Add(p);
                }
            }
            finally { path.Release(this); }
        }

        public bool TryFindRoad(WorldData world, int start, int goal, out int[] tiles)
        {
            tiles = Array.Empty<int>();
            if (disposed || world == null || !world.Walkable(start) || !world.Walkable(goal)) return false;
            if (roadWorld != world || roadStart != start || roadTerrainRevision != world.EffectiveTerrainRevision
                || roadTileRevision != world.TileRevision || roadFacts != world.Facts || roadShore != world.GeographicSurface)
                BuildRoadGraph(world, start);
            if (!roadNodes.TryGetValue(start, out var a) || !roadNodes.TryGetValue(goal, out var b)
                || !TryPath(roadGraph, a, b, out var path, roadTraversal)) return false;
            try
            {
                tiles = new int[path.path.Count];
                for (int i = 0; i < tiles.Length; i++) tiles[i] = ((RoadNode)path.path[i]).Tile;
                RoadPathsFound++;
                return true;
            }
            finally { path.Release(this); }
        }

        void BuildRoadGraph(WorldData world, int start)
        {
            var nextNodes = new Dictionary<int, RoadNode>();
            // Only the nearby pair of settlements needs a road. SphereNeighbor preserves the
            // antimeridian and polar edges while bounding work on a 4096-wide world.
            var cells = new List<int> { start };
            var seen = new HashSet<int> { start };
            int layerStart = 0;
            for (int distance = 0; distance < RoadRadius; distance++)
            {
                int layerEnd = cells.Count;
                for (int i = layerStart; i < layerEnd; i++)
                for (int edge = 0; edge < 4; edge++)
                {
                    int tile = world.SphereNeighbor(cells[i], edge);
                    if (seen.Add(tile)) cells.Add(tile);
                }
                layerStart = layerEnd;
            }
            var next = FlatPlanetPathfinder.ReplacePointGraph(engine, roadGraph, graph =>
            {
                graph.name = "ORBIS overland town road";
                graph.optimizeForSparseGraph = true;
                graph.nodes = new PointNode[cells.Count];
                foreach (int tile in cells)
                {
                    if (!SettlementGround.RoadTile(world, tile)) continue;
                    var d = FlatPlanetPathfinder.Direction(world, tile);
                    var position = (Int3)new Vector3((float)d.X * 1000, (float)d.Y * 1000, (float)d.Z * 1000);
                    var node = graph.AddNode(new RoadNode(engine, tile, nextNodes.Count), position);
                    nextNodes.Add(tile, node);
                    for (int edge = 0; edge < 4; edge++)
                    {
                        int other = world.SphereNeighbor(tile, edge);
                        if (!nextNodes.TryGetValue(other, out var neighbour)) continue;
                        double arc = FlatPlanetPathfinder.ArcLength(world, tile, other);
                        // A* positions and arc share radius 1000. Grade uses the physical distance in metres.
                        double grade = SettlementGround.RoadGrade(world, tile, other);
                        bool existing = RoadOrBridge(world.Buildings[tile]) && RoadOrBridge(world.Buildings[other]);
                        double cost = arc * (existing ? 1 : 1.25) * (1 + 10 * grade);
                        GraphNode.Connect(node, neighbour, (uint)Math.Max(1, Math.Ceiling(1000 * cost)));
                    }
                }
            });
            roadGraph = next;
            // Each synchronous ABPath checks the surveyed shoreline and river banks only on
            // edges it actually explores. Candidate destinations share the results until the graph is released.
            roadTraversal = new RoadTraversal(world);
            roadNodes = nextNodes;
            roadStart = start; roadWorld = world; roadFacts = world.Facts; roadShore = world.GeographicSurface;
            roadTerrainRevision = world.EffectiveTerrainRevision; roadTileRevision = world.TileRevision;
        }

        static bool RoadOrBridge(Structure structure) => structure == Structure.Road || structure == Structure.Bridge;

        // Call after copying the route when only the observed street graphs should remain resident.
        public void ReleaseRoad()
        {
            FlatPlanetPathfinder.ReleasePointGraph(engine, roadGraph);
            roadGraph = null;
            roadTraversal = null;
            roadNodes.Clear();
            roadStart = -1; roadWorld = null; roadFacts = null; roadShore = null;
        }

        bool TryPath(PointGraph graph, PointNode start, PointNode goal, out ABPath path, ITraversalProvider traversal = null)
        {
            path = null;
            if (!engine || engine != AstarPath.active || graph == null || start == null || goal == null) return false;
            var query = ABPath.Construct((Vector3)start.position, (Vector3)goal.position);
            query.Claim(this);
            try
            {
                query.nnConstraint.graphMask = GraphMask.FromGraph(graph);
                query.traversalProvider = traversal;
                query.heuristic = Heuristic.Euclidean;
                query.heuristicScale = .95f;
                AstarPath.StartPath(query);
                query.BlockUntilCalculated();
                if (query.error || query.path == null || query.path.Count == 0
                    || query.path[0] != start || query.path[query.path.Count - 1] != goal) return false;
                path = query;
                return true;
            }
            finally { if (path == null) query.Release(this); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var town in new List<TownSettlement>(districts.Keys)) UnbindTown(town);
            ReleaseRoad();
        }
    }
}
