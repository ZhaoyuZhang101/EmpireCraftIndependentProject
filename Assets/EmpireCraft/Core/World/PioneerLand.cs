using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static class PioneerLand
    {
        internal const int MaxTravelSteps = 18;
        const int CitySpacing = 5;
        const float VillageSpacing = 2.25f;
        const int HinterlandSteps = 2, RequiredFreeTiles = 7;

        // The rural store belongs to the active world. Its revision also changes on
        // world switches. Index once per change, including ruins and cleared sites
        // whose positions the rural system reserves against automatic resettlement.
        static readonly HashSet<int> RuralSeats = new HashSet<int>();
        static int ruralRevision = -1;

        internal static HashSet<int> RuralSites(EmpireWorld world)
        {
            if (!ReferenceEquals(EmpireWorld.Current, world)) return null;
            if (ruralRevision != RuralSettlementSystem.Revision)
            {
                RuralSeats.Clear();
                foreach (var rural in RuralSettlementSystem.Save())
                {
                    if (rural == null) continue;
                    int tile = world.Map.Index(rural.x, rural.y);
                    if (tile >= 0) RuralSeats.Add(tile);
                }
                ruralRevision = RuralSettlementSystem.Revision;
            }
            return RuralSeats;
        }

        public static bool CanTraverse(EmpireWorld world, int tile, int realmId)
        {
            return world != null && realmId >= 0 && CanTraverse(world, tile, realmId, RuralSites(world));
        }

        internal static bool CanTraverse(EmpireWorld world, int tile, int realmId, HashSet<int> rural)
        {
            var map = world.Map;
            if (!map.Habitable(tile) || rural?.Contains(tile) == true) return false;
            int owner = world.TileCity[tile];
            if (owner >= 0 && world.Cities[owner].Realm?.Id != realmId) return false;
            if (owner < 0 && (map.Buildings[tile] == Structure.Settlement || ProtectedLand(world, tile))) return false;
            return SettlementGround.RoadTile(map, tile);
        }

        static bool ProtectedLand(EmpireWorld world, int tile) =>
            ReferenceEquals(world, EmpireWorld.Current) && (WildernessPlotSystem.IdAt(tile) >= 0 ||
            WildernessSystem.Regions.Count > 0 && WildernessSystem.IsWild(world.CellAt(tile)));

        // The older state and spontaneous founding systems share a project record.
        // Snapshot selected seats once per survey without creating any realm data.
        internal static HashSet<int> ReservedSites(EmpireWorld world, int excludedSourceCityId)
        {
            HashSet<int> sites = null;
            foreach (var expedition in world.Pioneers)
                if (expedition?.Route?.Length > 0 && expedition.SourceCityId != excludedSourceCityId)
                    (sites ??= new HashSet<int>()).Add(expedition.DestinationTile);
            foreach (var realm in world.LiveRealms)
            {
                int tile = PendingSite(realm);
                if ((uint)tile < (uint)world.Map.Count) (sites ??= new HashSet<int>()).Add(tile);
            }
            return sites;
        }

        static int PendingSite(Realm realm, StateSettlementProject redeem = null)
        {
            if (!ExtensionManager<Realm, KingdomExtension.KingdomExtraData>._table.TryGetValue(realm, out var record)) return -1;
            var project = record.settlement?.project;
            return project != null && project != redeem && project.city < 0 && project.district<=0 ? project.zone : -1;
        }

        // A planner may probe hundreds of cells. Project each reservation only
        // once, using the current province chart (including any brush edits).
        // Empty is distinct from an unsurveyed caller. Never enlarge the list
        // of actual seat positions used for measuring the physical clearances.
        static readonly HashSet<int> Empty = new HashSet<int>();
        internal static HashSet<int> ReservedProvinces(EmpireWorld world, HashSet<int> sites)
        {
            var map = world.Map.NaturalProvinces;
            if (sites == null || map == null) return Empty;
            var blocked = new HashSet<int>();
            foreach (int tile in sites)
            {
                int province = map.ProvinceAt(tile);
                if (province > 0) blocked.Add(province);
            }
            return blocked;
        }

        // Administrative and spontaneous projects can change within a single
        // month. Single actions use their live records so abandoning a plan
        // releases the whole holding immediately. Rechecking the intended seat
        // remains possible until StateSettlementSystem actually registers it.
        internal static bool PendingProvince(EmpireWorld world, int province, int except, StateSettlementProject redeem = null)
        {
            foreach (var realm in world.LiveRealms)
            {
                int tile = PendingSite(realm,redeem);
                if (tile >= 0 && tile != except && world.Map.NaturalProvinces.ProvinceAt(tile) == province)
                    return true;
            }
            return false;
        }

        // Spacing uses tile units across the wrapped grid, as does the route budget.
        // Inspect the local disk through TileCity, independent of the number of cities.
        static bool HasSpacing(EmpireWorld world, int tile, HashSet<int> reserved, HashSet<int> rural)
        {
            var map = world.Map;
            int x = tile % map.Width, y = tile / map.Width;
            for (int dy = 1 - CitySpacing; dy < CitySpacing; dy++)
            for (int dx = 1 - CitySpacing; dx < CitySpacing; dx++)
            {
                int distanceSquared = dx * dx + dy * dy;
                if (distanceSquared >= CitySpacing * CitySpacing) continue;
                int near = map.Index(x + dx, y + dy);
                if (near < 0) continue;
                int owner = world.TileCity[near];
                if (owner >= 0 && world.Cities[owner].Tile == near && world.Cities[owner].Alive) return false;
                if (reserved?.Contains(near) == true) return false;
                if (distanceSquared < VillageSpacing * VillageSpacing && rural?.Contains(near) == true) return false;
            }
            return true;
        }

        // Count only empty, habitable cells reachable from the seat by dry shared
        // edges. Distant land, a disconnected pocket, or a one-tile trail cannot
        // supply the town with its initial hinterland.
        static bool HasHinterland(EmpireWorld world, int seat, HashSet<int> rural)
        {
            var map = world.Map;
            Span<int> cells = stackalloc int[RequiredFreeTiles];
            cells[0] = seat;
            int count = 1, first = 0, end = 1;
            for (int depth = 0; depth < HinterlandSteps; depth++)
            {
                for (int i = first; i < end; i++)
                for (int d = 0; d < 4; d++)
                {
                    int next = map.Neighbor(cells[i], d);
                    if (next < 0 || cells.Slice(0, count).IndexOf(next) >= 0 || world.TileCity[next] >= 0 ||
                        map.Buildings[next] != Structure.None || !EmpireBootstrap.CanSupportSettlement(world, next) || rural?.Contains(next) == true || ProtectedLand(world, next) ||
                        !SettlementGround.RoadTile(map, next) || !SettlementGround.RoadEdge(map, cells[i], next)) continue;
                    cells[count++] = next;
                    if (count == RequiredFreeTiles) return true;
                }
                first = end;
                end = count;
            }
            return false;
        }

        public static bool ValidDestination(EmpireWorld world, int tile, int excludedSourceCityId)
        {
            if (world == null || (uint)tile >= (uint)world.Map.Count || world.TileCity[tile] >= 0 ||
                world.Map.Buildings[tile] != Structure.None || EmpireBootstrap.SiteScore(world, tile) < 0) return false;
            var reserved = ReservedSites(world, excludedSourceCityId);
            return HasSpaceAndFooting(world, tile, reserved, RuralSites(world), ReservedProvinces(world, reserved), out _, out _);
        }

        static bool HasSpaceAndFooting(EmpireWorld world, int tile, HashSet<int> reserved, HashSet<int> rural,
            HashSet<int> held, out bool tight, out double room)
        {
            tight = false;
            room = 0;
            return WorldOps.CanFoundAt(world, tile, held: held) && !ProtectedLand(world, tile) &&
                HasSpacing(world, tile, reserved, rural) && SettlementGround.RoadTile(world.Map, tile) &&
                HasHinterland(world, tile, rural) && SettlementGround.TryFooting(world.Map, tile, false, out var foot) &&
                SettlementSpacing.Town(world, tile, foot, reserved, rural, out tight, out room);
        }

        // Only a crowded riverbank needs a second look. Preserve the first
        // province, its original access route and all preceding settlements.
        // Two more cardinal steps at most, within the total travel budget.
        internal static int InlandSeat(EmpireWorld world, int original, HashSet<int> reserved, HashSet<int> rural,
            HashSet<int> held, int[] route, double startGap, out int via)
        {
            via = -1;
            var map = world.Map;
            var units = map.NaturalProvinces;
            int remaining = route == null ? 2 : MaxTravelSteps - route.Length + 1;
            if (units == null || remaining <= 0) return original;
            int province = units.ProvinceAt(original);
            if (province <= 0 || units.TilesOf(province).Count <= 1) return original;
            int Room(int tile)
            {
                int count = 0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    int next = map.Index(tile % map.Width + x, tile / map.Width + y);
                    if (units.ProvinceAt(next) == province && world.Settleable(next)) count++;
                }
                return count;
            }
            // A single less suitable neighbour at the edge of a bend is
            // acceptable. The seven walkable cells in HasHinterland (including
            // the seat), the province and the travel budget stay mandatory.
            int best = original, required = Room(original) - 1, most = -1;
            int fallback = original, approach = -1;
            double wider = startGap + 10;
            float firstScore = EmpireBootstrap.SiteScore(world, original), bestScore = -1;
            // The local disk of radius two contains only thirteen cells.
            Span<(int Tile, int Via)> nearby = stackalloc (int,int)[13];
            nearby[0] = (original,-1);
            int total = 1;
            for (int i = 0; i < total; i++)
            {
                var (start,parent) = nearby[i];
                if (parent >= 0 || i > 0 && remaining == 1) break;
                for (int d = 0; d < 4; d++)
                {
                    int tile = map.Neighbor(start,d);
                    if (units.ProvinceAt(tile) != province || !world.Settleable(tile) || map.Buildings[tile] == Structure.Settlement ||
                        route != null && Array.IndexOf(route,tile) >= 0 || rural?.Contains(tile) == true || ProtectedLand(world,tile) ||
                        !SettlementGround.RoadTile(map,tile) || !SettlementGround.RoadEdge(map,start,tile)) continue;
                    bool seen = false;
                    for (int k = 0; k < total; k++) if (nearby[k].Tile == tile) { seen = true; break; }
                    if (seen) continue;
                    nearby[total++] = (tile,i == 0 ? -1 : start);
                    if (map.Buildings[tile] != Structure.None) continue;
                    float score = EmpireBootstrap.SiteScore(world,tile);
                    if (score < firstScore * .45f) continue;
                    int room = Room(tile);
                    if (room < required || room < most || room == most && score <= bestScore) continue;
                    if (!HasSpaceAndFooting(world,tile,reserved,rural,held,out bool tight,out double gap)) continue;
                    if (tight)
                    {
                        // Two narrow sites may both fall short of a full belt.
                        // A gain of another street is still worth a short walk.
                        if (gap > wider)
                        {
                            fallback = tile;
                            approach = i == 0 ? -1 : start;
                            wider = gap;
                        }
                        continue;
                    }
                    best = tile;
                    via = i == 0 ? -1 : start;
                    bestScore = score;
                    most = room;
                }
            }
            if (best != original) return best;
            via = approach;
            return fallback;
        }

        public static bool TryPlan(EmpireWorld world, City source, out int[] route)
        {
            route = Array.Empty<int>();
            if (world == null || source == null || source.World != world || !source.Alive || source.Realm?.Alive != true)
                return false;
            var map = world.Map;
            int realmId = source.Realm.Id;
            var rural = RuralSites(world);
            if (!CanTraverse(world, source.Tile, realmId, rural) || world.TileCity[source.Tile] != source.Id) return false;
            var reserved = ReservedSites(world, -1);
            var held = ReservedProvinces(world, reserved);

            // One breadth-first search chooses the closest viable site and records
            // its real walking route. Within each distance prefer better city soil
            // and fresh water. Tile ID settles exact ties regardless of save order.
            var reached = new HashSet<int> { source.Tile };
            var nodes = new List<(int Tile, int Parent)> { (source.Tile, -1) };
            var candidates = new List<(int Node, int Tile, float Score)>();
            int first = 0, end = 1;
            for (int steps = 1; steps <= MaxTravelSteps && first < end; steps++)
            {
                candidates.Clear();
                for (int i = first; i < end; i++)
                for (int d = 0; d < 4; d++)
                {
                    int tile = map.Neighbor(nodes[i].Tile, d);
                    if (tile < 0 || reached.Contains(tile)) continue;
                    if (!CanTraverse(world, tile, realmId, rural) ||
                        world.TileCity[tile] < 0 && WorldOps.ProvinceObstacle(world, tile, null, held: held) != null)
                    {
                        reached.Add(tile);
                        continue;
                    }
                    // An impassable edge can still lead to a tile with another valid approach.
                    if (!SettlementGround.RoadEdge(map, nodes[i].Tile, tile)) continue;
                    reached.Add(tile);
                    int node = nodes.Count;
                    nodes.Add((tile, i));
                    if (steps < CitySpacing || world.TileCity[tile] >= 0 || map.Buildings[tile] != Structure.None) continue;
                    float score = EmpireBootstrap.SiteScore(world, tile);
                    if (score >= 0) candidates.Add((node, tile, score));
                }
                candidates.Sort((a, b) => {
                    int byScore = b.Score.CompareTo(a.Score);
                    return byScore != 0 ? byScore : a.Tile.CompareTo(b.Tile);
                });
                foreach (var candidate in candidates)
                {
                    if (!HasSpaceAndFooting(world, candidate.Tile, reserved, rural, held, out bool tight, out double gap)) continue;
                    route = new int[steps + 1];
                    int node = candidate.Node;
                    for (int s = steps; s >= 0; s--)
                    {
                        route[s] = nodes[node].Tile;
                        node = nodes[node].Parent;
                    }
                    if (tight)
                    {
                        int inland = InlandSeat(world, candidate.Tile, reserved, rural, held, route, gap, out var via);
                        if (inland != candidate.Tile)
                        {
                            Array.Resize(ref route, route.Length + (via < 0 ? 1 : 2));
                            if (via >= 0) route[route.Length - 2] = via;
                            route[route.Length - 1] = inland;
                        }
                    }
                    return true;
                }
                first = end;
                end = nodes.Count;
            }
            return false;
        }
    }
}
