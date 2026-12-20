using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EmpireCraft.Core;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Town metre grids and spherical road tiles owned by this demo on the shared A* engine.</summary>
    internal sealed partial class TownAstarNavigation : IDisposable
    {
        const float Cell = .75f;
        const int HalfX = 26, HalfZ = 20, GridWidth = 2 * HalfX + 1, GridHeight = 2 * HalfZ + 1;
        const int RoadRadius = 20;
        // Fortifications use 32 solid/gate bits and one ruin bit per section. The
        // remaining bits track eight town lots, the granary's beds/rack and three academies.
        const int FirstParcelBit = 32 + TownFortifications.SectionCount;
        const ulong ParcelMask = ulong.MaxValue << FirstParcelBit;
        const ulong FarmAndStoreBit = 1UL << (FirstParcelBit + 8);
        const int FirstAcademyBit = FirstParcelBit + 9;
        readonly AstarPath engine;
        internal AstarPath Engine => engine;
        static readonly ConditionalWeakTable<TownSettlement, TownAstarNavigation> owners =
            new ConditionalWeakTable<TownSettlement, TownAstarNavigation>();
        readonly Dictionary<TownSettlement, District> districts = new Dictionary<TownSettlement, District>();
        Dictionary<int, RoadNode> roadNodes = new Dictionary<int, RoadNode>();
        PointGraph roadGraph;
        RoadTraversal roadTraversal;
        WorldData roadWorld;
        FlatTerrainFacts roadFacts;
        FlatGeographicSurface roadShore;
        int roadStart = -1, roadTerrainRevision, roadTileRevision, roadRadius;
        bool disposed;
        int residentSearchLimit = int.MaxValue;
        internal int ResidentSearchesThisFrame { get; private set; }
        internal int ResidentRequestsThisFrame { get; private set; }
        internal bool CanRequestResidentPath => ResidentRequestsThisFrame < residentSearchLimit;
        internal int FortificationUpdates { get; private set; }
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
            public readonly ulong[] ParcelBits;
            // Only edges and nodes touching a possible obstruction need to be retained for updates.
            public readonly List<(PointNode node, ulong blockers)> ObstructedNodes = new List<(PointNode, ulong)>();
            public readonly List<int> ObstructedEdges = new List<int>();
            public readonly List<(PointNode a, PointNode b, uint historicCost, uint modernCost, ulong blockers)> AllEdges =
                new List<(PointNode, PointNode, uint, uint, ulong)>();
            public ulong ActiveObstructions, AcademyMask;
            public int AcademyMonth = -1, AcademyRecords = -1;
            public bool ModernSidewalks;
            public District(TownSettlement town, int footprintCount)
            {
                Town = town;
                Footprints = new Rect[footprintCount];
                if (town.PioneerFounded) ParcelBits = new ulong[footprintCount];
            }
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

            readonly int firstOuter;
            internal volatile bool VisitedRim;

            public RoadTraversal(WorldData world,int firstOuter)
            {
                this.world=world;
                this.firstOuter=firstOuter;
            }

            public bool CanTraverse(Path path, GraphNode from, GraphNode to)
            {
                if (!DefaultITraversalProvider.CanTraverse(path, to)) return false;
                var a = (RoadNode)from;
                var b = (RoadNode)to;
                // Even an examined candidate outside the interior triggers
                // a retry. A route ending inside may have tested a detour.
                if(a.Order>=firstOuter || b.Order>=firstOuter)VisitedRim=true;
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

        internal void BeginResidentFrame(int maxSearches)
        {
            residentSearchLimit = Math.Max(0, maxSearches);
            ResidentSearchesThisFrame = 0;
            ResidentRequestsThisFrame = 0;
        }

        public void BindTown(TownSettlement town)
        {
            if (disposed) throw new ObjectDisposedException(nameof(TownAstarNavigation));
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (districts.ContainsKey(town)) return;
            var campuses = town.AcademyParcels;
            int rack = town.Lots.Length + town.Beds.Length;
            var district = new District(town, rack + 1 + campuses.Length);
            var footprints = district.Footprints;
            for (int i = 0; i < town.Lots.Length; i++) footprints[i] = Footprint(town.Lots[i]);
            for (int i = 0; i < town.Beds.Length; i++)
                footprints[town.Lots.Length + i] = new Rect(town.Beds[i].Position - new Vector2(.54f, 1.02f), new Vector2(1.08f, 2.04f));
            footprints[rack] = new Rect(town.GranaryRack - new Vector2(.76f, .52f), new Vector2(1.52f, 1.04f));
            for (int i = 0; i < campuses.Length; i++) footprints[rack+1+i] = campuses[i].Footprint;
            if (district.ParcelBits != null)
            {
                for (int i = 0; i < town.Lots.Length; i++) district.ParcelBits[i] = 1UL << (FirstParcelBit + i);
                for (int i = town.Lots.Length; i <= rack; i++) district.ParcelBits[i] = FarmAndStoreBit;
                for (int i = 0; i < campuses.Length; i++) district.ParcelBits[rack + 1 + i] = 1UL << (FirstAcademyBit + i);
            }
            district.ActiveObstructions = ActiveWalls(town) | ActivePioneerParcels(district);
            var walls = town.FortificationLayout;
            // Established towns reserve their surveyed plots. Pioneers keep dry nodes and
            // edges through empty land so starting a real project only toggles its footprint.
            district.Graph = FlatPlanetPathfinder.ReplacePointGraph(engine, null, graph =>
            {
                graph.name = "ORBIS town streets · " + town.Name;
                graph.optimizeForSparseGraph = true;
                graph.nodes = new PointNode[district.Cells.Length];
                var groundAt = new Dictionary<Vector2, int>();
                var streetDistances = town.LayoutPlan == 0 ? null : new float[district.Cells.Length];
                for (int z = 0; z < GridHeight; z++)
                for (int x = 0; x < GridWidth; x++)
                {
                    Vector2 p = GridPoint(district, x, z);
                    ulong nodePlots = ParcelIntersections(district, p, p, ParcelMask);
                    if (nodePlots == ulong.MaxValue || !town.DryWorkSegment(p, p, groundAt)) continue;
                    var node = graph.AddNode((Int3)Ground(p));
                    district.Cells[z * GridWidth + x] = node;
                    if (streetDistances != null) streetDistances[z * GridWidth + x] = town.StreetDistance(p);
                    ulong nodeBlockers = walls.Intersections(p, p, ulong.MaxValue) | nodePlots;
                    if (nodeBlockers != 0)
                    {
                        district.ObstructedNodes.Add((node, nodeBlockers));
                        if ((nodeBlockers & district.ActiveObstructions) != 0) node.Walkable = false;
                    }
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
                        Vector2 q = GridPoint(district, nx, nz);
                        ulong edgePlots = ParcelIntersections(district, p, q, ParcelMask);
                        if (edgePlots == ulong.MaxValue || !town.DryWorkSegment(p, q, groundAt)) return;
                        Vector2 middle = (p + q) * .5f;
                        float streetDistance = streetDistances == null ? Mathf.Min(Mathf.Abs(middle.x), Mathf.Abs(middle.y)) :
                            (streetDistances[z * GridWidth + x] + streetDistances[nz * GridWidth + nx]) * .5f;
                        float cost = Vector2.Distance(p, q) * Mathf.Lerp(1f, 1.85f,
                            Mathf.InverseLerp(.9f, 2.5f, streetDistance));
                        uint edgeCost = (uint)Mathf.CeilToInt(cost * 1000);
                        float segLen = Vector2.Distance(p, q);
                        float midRatio = town.NearestModernStreetRatio(middle);
                        // In a modern metropolis, heavily penalize walking down the asphalt vehicle lanes (< 0.70)
                        // and strongly prefer the paved concrete sidewalks ([0.72, 1.15]), so residents hug sidewalks
                        // and only step across asphalt perpendicularly when crossing the street!
                        float modernMul = midRatio < .68f ? 4.2f
                            : midRatio <= 1.18f ? .82f
                            : Mathf.Lerp(1.1f, 1.8f, Mathf.InverseLerp(1.18f, 2.8f, midRatio));
                        uint modernEdgeCost = (uint)Mathf.CeilToInt(segLen * modernMul * 1000);
                        ulong edgeBlockers = walls.Intersections(p, q, ulong.MaxValue) | edgePlots;
                        if (edgeBlockers != 0) district.ObstructedEdges.Add(district.AllEdges.Count);
                        district.AllEdges.Add((node, other, edgeCost, modernEdgeCost, edgeBlockers));
                        uint activeCost = town.IsModernMetropolis ? modernEdgeCost : edgeCost;
                        if ((edgeBlockers & district.ActiveObstructions) == 0) GraphNode.Connect(node, other, activeCost);
                    }
                }
                district.ModernSidewalks = town.IsModernMetropolis;
            });
            if (owners.TryGetValue(town, out var previous)) previous.UnbindTown(town);
            districts.Add(town, district);
            owners.Add(town, this);
            town.BindNavigation(this);
        }

        static ulong ActiveWalls(TownSettlement town) =>
            TownFortifications.TraversalMask(town.FortificationBlockMask, town.WallBreachMask, town.FortificationWork);

        static ulong ActivePioneerParcels(District district)
        {
            if (district.ParcelBits == null) return 0;
            var town = district.Town;
            var city = town.Site?.City;
            var world = city?.World;
            var academies = AW3Systems.Enabled && city?.Alive == true ? world?.AW3?.Schools?.Academies : null;
            int month = world?.Month ?? -1, records = academies?.Count ?? 0;
            if (district.AcademyMonth != month || district.AcademyRecords != records)
            {
                district.AcademyMonth = month;
                district.AcademyRecords = records;
                int campuses = 0;
                if (academies != null)
                    foreach (var academy in academies)
                        if (academy != null && academy.CityId == town.Site.Key && academy.FoundedMonth <= month) campuses++;
                campuses = Math.Min(campuses, town.AcademyParcels.Length);
                district.AcademyMask = ((1UL << campuses) - 1) << FirstAcademyBit;
            }
            ulong lots = ((1UL << town.MaterializedLotCount) - 1) << FirstParcelBit;
            if (town.HasTentCamp) lots |= district.ParcelBits[town.HallLotIndex];
            return lots | (town.ShowsPioneerFarmAndStore ? FarmAndStoreBit : 0) | district.AcademyMask;
        }

        internal void UpdateModernSidewalkCosts(TownSettlement town)
        {
            if (town == null || !districts.TryGetValue(town, out var district) || !engine || engine != AstarPath.active) return;
            bool modernNow = town.IsModernMetropolis;
            if (district.ModernSidewalks == modernNow) return;
            engine.AddWorkItem(() =>
            {
                for (int i = 0; i < district.AllEdges.Count; i++)
                {
                    var e = district.AllEdges[i];
                    if ((e.blockers & district.ActiveObstructions) != 0) continue;
                    GraphNode.Connect(e.a, e.b, modernNow ? e.modernCost : e.historicCost);
                }
                district.ModernSidewalks = modernNow;
            });
            engine.FlushWorkItems();
        }

        internal void UpdateFortifications(TownSettlement town)
        {
            if (!districts.TryGetValue(town, out var district) || !engine || engine != AstarPath.active) return;
            ulong next = (district.ActiveObstructions & ParcelMask) | ActiveWalls(town);
            if (district.ActiveObstructions == next) return;
            UpdateObstructions(district, next);
            FortificationUpdates++;
        }

        internal void UpdatePioneerParcels(TownSettlement town)
        {
            if (!town.PioneerFounded || !districts.TryGetValue(town, out var district)) return;
            ulong next = (district.ActiveObstructions & ~ParcelMask) | ActivePioneerParcels(district);
            if (next != district.ActiveObstructions && engine && engine == AstarPath.active) UpdateObstructions(district, next);
        }

        void UpdateObstructions(District district, ulong next)
        {
            ulong previous = district.ActiveObstructions;
            if (previous == next) return;
            engine.AddWorkItem(() =>
            {
                foreach (var entry in district.ObstructedNodes)
                    if (((entry.blockers & previous) == 0) != ((entry.blockers & next) == 0))
                        entry.node.Walkable = (entry.blockers & next) == 0;
                foreach (int index in district.ObstructedEdges)
                {
                    var edge = district.AllEdges[index];
                    bool passable = (edge.blockers & next) == 0;
                    if (passable == ((edge.blockers & previous) == 0)) continue;
                    if (passable) GraphNode.Connect(edge.a, edge.b, district.ModernSidewalks ? edge.modernCost : edge.historicCost);
                    else GraphNode.Disconnect(edge.a, edge.b);
                }
                district.ActiveObstructions = next;
            });
            engine.FlushWorkItems();
            ClearOccupiedSites(district.Town, previous);
        }

        internal void ClearOccupiedSites(TownSettlement town, ulong previous, int firstResident = 0)
        {
            var district = districts[town];
            ulong added = district.ActiveObstructions & ~previous;
            if (added == 0) return;
            for (int i = firstResident; i < town.People.Length; i++)
            {
                var person = town.People[i];
                if (person.OnWallWalk) continue;
                var p = person.Position;
                ulong newParcels = added & ParcelMask;
                if (newParcels != 0 && person.Route != null)
                {
                    var from = p;
                    for (int n = person.Waypoint; n < person.Route.Length; n++)
                    {
                        var to = person.Route[n];
                        if (ParcelIntersections(district, from, to, newParcels) != 0)
                        {
                            town.InvalidateObstructedRoute(person);
                            break;
                        }
                        from = to;
                    }
                }
                ulong occupiedWalls = town.FortificationLayout.Intersections(p, p, district.ActiveObstructions & ~ParcelMask);
                bool insideParcel = newParcels != 0 && ParcelIntersections(district, p, p, newParcels) != 0;
                if ((occupiedWalls & added) == 0 && !insideParcel) continue;
                // A new scaffold or wall may surround a walker between steps or while offscreen.
                // Leave only the shapes containing their feet, along continuously dry ground.
                int x = Mathf.RoundToInt(p.x / Cell) + HalfX, z = Mathf.RoundToInt(p.y / Cell) + HalfZ;
                int radius = insideParcel ? 8 : 3;
                float nearest = float.PositiveInfinity;
                Vector2 footing = p;
                for (int iz = Mathf.Max(0, z - radius); iz <= Mathf.Min(GridHeight - 1, z + radius); iz++)
                for (int ix = Mathf.Max(0, x - radius); ix <= Mathf.Min(GridWidth - 1, x + radius); ix++)
                {
                    var node = district.Cells[iz * GridWidth + ix];
                    if (node == null || !node.Walkable) continue;
                    var q = GridPoint(district, ix, iz);
                    float distance = (q - p).sqrMagnitude;
                    if (distance >= nearest || town.FortificationLayout.Intersections(p, q, district.ActiveObstructions & ~occupiedWalls) != 0 ||
                        ParcelIntersections(district, p, q, district.ActiveObstructions, leavingOccupied: true) != 0 ||
                        !town.DryWorkSegment(p, q)) continue;
                    footing = q;
                    nearest = distance;
                }
                if (float.IsPositiveInfinity(nearest)) continue;
                person.Position = footing;
                if (insideParcel) town.InvalidateObstructedRoute(person, relocated: true);
            }
        }

        public void UnbindTown(TownSettlement town)
        {
            if (town == null || !districts.TryGetValue(town, out var district)) return;
            districts.Remove(town);
            owners.Remove(town);
            town.BindNavigation(null);
            FlatPlanetPathfinder.ReleasePointGraph(engine, district.Graph);
        }

        internal static Rect Footprint(TownSettlement.Lot lot)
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

        static Vector2 GridPoint(District district, int x, int z)
        {
            float north = (z - HalfZ) * Cell;
            // Southern cottage porches and academy parcels leave a narrow lane inside the city wall.
            // Keep a row in that lane so both stair entrances remain connected after construction.
            if (!district.Town.Village && z == HalfZ - 15)
                north = district.Town.FortificationLayout.SouthLane;
            // In the original village the granary's back (5.57 m) and the north gate
            // sweep (5.84 m) leave a narrow centreline to the northeast alley.
            if (district.Town.LayoutPlan == 0 && district.Town.Village && z == HalfZ + 8 &&
                x >= HalfX + 5 && x <= HalfX + 6) north = 5.70f;
            float east = (x - HalfX) * Cell;
            // The second village plan has a north-south footpath between its first two beds.
            if (district.Town.LayoutPlan == 2 && district.Town.Village && x == HalfX - 2 &&
                z >= HalfZ + 7 && z <= HalfZ + 9)
                east = (district.Town.Beds[0].Position.x + district.Town.Beds[1].Position.x) * .5f;
            return new Vector2(east, north);
        }
        static Vector3 Ground(Vector2 p) => new Vector3(p.x, 0, p.y);
        static Vector2 Local(PointNode n)
        {
            Vector3 p = (Vector3)n.position;
            return new Vector2(p.x, p.z);
        }

        // A legacy footprint is permanently impassable. Pioneer shapes contribute
        // only their own bits, including when the final waypoint lies between grid cells.
        static ulong ParcelIntersections(District district, Vector2 a, Vector2 b, ulong active, bool leavingOccupied = false)
        {
            var bits = district.ParcelBits;
            if (bits != null && (active & ParcelMask) == 0) return 0;
            Vector2 delta = b - a;
            var lo = Vector2.Min(a, b); var hi = Vector2.Max(a, b);
            ulong hits = 0;
            for (int i = 0; i < district.Footprints.Length; i++)
            {
                if (bits != null && (bits[i] & active) == 0) continue;
                var box = district.Footprints[i];
                if (!TownFortifications.Intersects(box, a, delta, lo, hi)) continue;
                if (bits == null) return ulong.MaxValue;
                // The beds share a construction milestone, but each has its own physical bounds.
                if (leavingOccupied && TownFortifications.Intersects(box, a, Vector2.zero, a, a)) continue;
                hits |= bits[i];
            }
            return hits;
        }

        static bool Clear(District district, Vector2 a, Vector2 b) =>
            district.Town.FortificationLayout.Intersections(a, b, district.ActiveObstructions & ~ParcelMask) == 0 &&
            ParcelIntersections(district, a, b, district.ActiveObstructions) == 0 && district.Town.DryWorkSegment(a, b);

        internal bool CanWorkAt(TownSettlement town, Vector2 stance, Vector2 source) =>
            districts.TryGetValue(town, out var district) && Clear(district, stance, source);

        internal bool CanFormUp(TownSettlement town,Rect footing)
        {
            if (!districts.TryGetValue(town,out var district)) return false;
            for (int i = 0; i < district.Footprints.Length; i++)
                if ((district.ParcelBits == null || (district.ParcelBits[i] & district.ActiveObstructions) != 0) &&
                    footing.Overlaps(district.Footprints[i])) return false;
            return town.FortificationLayout.ClearOfPerimeter(footing) && town.DryWorkSegment(footing.min,footing.max);
        }

        static PointNode AccessNode(District district, Vector2 position, uint? area = null)
        {
            int x = Mathf.RoundToInt(position.x / Cell) + HalfX, z = Mathf.RoundToInt(position.y / Cell) + HalfZ;
            PointNode result = null;
            float closest = float.PositiveInfinity;
            for (int iz = Mathf.Max(0, z - 2); iz <= Mathf.Min(GridHeight - 1, z + 2); iz++)
            for (int ix = Mathf.Max(0, x - 2); ix <= Mathf.Min(GridWidth - 1, x + 2); ix++)
            {
                var n = district.Cells[iz * GridWidth + ix];
                if (n == null || !n.Walkable || area.HasValue && n.Area != area.Value) continue;
                Vector2 p = GridPoint(district, ix, iz);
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
                if (node == null || !node.Walkable || area.HasValue && node.Area != area.Value) return;
                var point = GridPoint(district, ix, iz);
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
            if (disposed || !CanRequestResidentPath || !districts.TryGetValue(town, out var district)) return false;
            // Failed access-node probes can be more expensive than the path itself
            // when gates are shut. They draw from the same per-frame budget.
            ResidentRequestsThisFrame++;
            var a = AccessNode(district, start);
            var b = AccessNode(district, goal);
            if (a == null || b == null) return false;
            if (a.Area != b.Area)
            {
                // A job across the grid boundary may have multiple dry approaches on different banks.
                var alternate = AccessNode(district, goal, a.Area);
                if (alternate != null) b = alternate;
                else if ((a = AccessNode(district, start, b.Area)) == null) return false;
            }
            if (!TryPath(district.Graph, a, b, out var path, resident: true)) return false;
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

        static readonly Unity.Profiling.ProfilerMarker chooseRoute=new("ORBIS.Visibility.Route");
        static readonly Unity.Profiling.ProfilerMarker roadLattice=new("ORBIS.Visibility.RoadGraph");
        static readonly Unity.Profiling.ProfilerMarker populateTiles=new("ORBIS.Visibility.RoadNodes");
        static readonly Unity.Profiling.ProfilerMarker roadSearch=new("ORBIS.Visibility.Search");
        static readonly Unity.Profiling.ProfilerMarker surveyRoad=new("ORBIS.Visibility.Straighten");
        static readonly Unity.Profiling.ProfilerMarker dropRoute=new("ORBIS.Visibility.ReleaseGraph");

        static int SurveyRadius(WorldData world,int start,int goal)
        {
            int width=world.Width,y=start/width;
            // Very large maps can quantise neighbouring polar points
            // to the same Int3. Keep the original nearest-node lookup.
            if(width>2048 && Math.Min(y,world.Height-1-y)<=RoadRadius)return RoadRadius;
            int dx=Math.Abs(start%width-goal%width);
            int steps=Math.Min(dx,width-dx)+Math.Abs(y-goal/width);
            return steps<=RoadRadius/2 ? steps+3 : RoadRadius;
        }

        partial void ProfileRoadQuery(string stage,int destination);
        public bool TryFindRoad(WorldData world, int start, int goal, out int[] tiles)
        {
            using var route=chooseRoute.Auto();
            tiles = Array.Empty<int>();
            if (disposed || world == null || !world.Walkable(start) || !world.Walkable(goal)) return false;
            int radius=SurveyRadius(world,start,goal);
            if (roadWorld != world || roadStart != start || roadTerrainRevision != world.EffectiveTerrainRevision
                || roadTileRevision != world.TileRevision || roadFacts != world.Facts || roadShore != world.GeographicSurface)
                BuildRoadGraph(world,start,radius);
            else if(radius>roadRadius)BuildRoadGraph(world,start);

            ABPath path;
            for(;;)
            {
                if (!roadNodes.TryGetValue(start, out var a) || !roadNodes.TryGetValue(goal, out var b)) return false;
                bool found;
                ProfileRoadQuery("survey",goal);
                using(roadSearch.Auto())found=TryPath(roadGraph,a,b,out path,roadTraversal);
                ProfileRoadQuery("result",goal);
                // The smaller BFS is an exact prefix of the full survey.
                // Until the search reaches the rim every neighbour, its
                // insertion order, cost and traversal rule are unchanged.
                if(roadRadius==RoadRadius || found && !roadTraversal.VisitedRim)
                {
                    if(!found)return false;
                    break;
                }
                if(found)path.Release(this);
                BuildRoadGraph(world,start);
            }
            try
            {
                tiles = new int[path.path.Count];
                for (int i = 0; i < tiles.Length; i++) tiles[i] = ((RoadNode)path.path[i]).Tile;
                using(surveyRoad.Auto())tiles = SettlementGround.StraightenRoad(world, tiles);
                RoadPathsFound++;
                return true;
            }
            finally { path.Release(this); }
        }

        void BuildRoadGraph(WorldData world, int start, int radius=RoadRadius)
        {
            using var measure=roadLattice.Auto();
            int capacity=1+2*radius*(radius+1);
            var nextNodes = new Dictionary<int, RoadNode>(capacity);
            // Only the nearby pair of settlements needs a road. SphereNeighbor preserves the
            // antimeridian and polar edges while bounding work on a 4096-wide world.
            var cells = new List<int>(capacity) { start };
            var seen = new HashSet<int>(capacity) { start };
            int layerStart = 0;
            for (int distance = 0; distance < radius; distance++)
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
            int firstOuter=int.MaxValue;
            var next = FlatPlanetPathfinder.ReplacePointGraph(engine, roadGraph, graph =>
            {
                using var populate=populateTiles.Auto();
                graph.name = "ORBIS overland town road";
                // A small graph only services the two known endpoint
                // lookups. A linear scan avoids constructing a KD tree.
                graph.optimizeForSparseGraph = radius==RoadRadius;
                graph.nodes = new PointNode[cells.Count];
                for(int i=0;i<cells.Count;i++)
                {
                    if(i==layerStart && radius<RoadRadius)firstOuter=nextNodes.Count;
                    int tile=cells[i];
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
                        // Strongly prefer flat lowlands & valleys so roads curve around mountains unless crossing is mandatory.
                        double terrainMul = SettlementGround.RoadTerrainCost(world, tile, other);
                        bool existing = RoadOrBridge(world.Buildings[tile]) && RoadOrBridge(world.Buildings[other]);
                        double cost = arc * (existing ? 0.78 : 1.25) * terrainMul;
                        GraphNode.Connect(node, neighbour, (uint)Math.Max(1, Math.Ceiling(1000 * cost)));
                    }
                }
            });
            roadGraph = next;
            // Each synchronous ABPath checks the surveyed shoreline and river banks only on
            // edges it actually explores. Candidate destinations share the results until the graph is released.
            roadRadius=radius;
            roadTraversal = new RoadTraversal(world,firstOuter);
            roadNodes = nextNodes;
            roadStart = start; roadWorld = world; roadFacts = world.Facts; roadShore = world.GeographicSurface;
            roadTerrainRevision = world.EffectiveTerrainRevision; roadTileRevision = world.TileRevision;
        }

        static bool RoadOrBridge(Structure structure) => structure == Structure.Road || structure == Structure.Bridge;

        // Call after copying the route when only the observed street graphs should remain resident.
        public void ReleaseRoad()
        {
            using var measure=dropRoute.Auto();
            FlatPlanetPathfinder.ReleasePointGraph(engine, roadGraph);
            roadGraph = null;
            roadTraversal = null;
            roadNodes.Clear();
            roadStart = -1; roadWorld = null; roadFacts = null; roadShore = null;
        }

        bool TryPath(PointGraph graph, PointNode start, PointNode goal, out ABPath path, ITraversalProvider traversal = null,
            bool resident = false)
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
                if (resident) ResidentSearchesThisFrame++;
                ProfileRoadQuery("enqueue",0);
                AstarPath.StartPath(query);
                ProfileRoadQuery("await",0);
                query.BlockUntilCalculated();
                ProfileRoadQuery("returned",0);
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
