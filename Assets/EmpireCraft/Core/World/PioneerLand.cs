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
                if (!ExtensionManager<Realm, KingdomExtension.KingdomExtraData>._table.TryGetValue(realm, out var record)) continue;
                var project = record.settlement?.project;
                if (project != null && project.city < 0 && (uint)project.zone < (uint)world.Map.Count)
                    (sites ??= new HashSet<int>()).Add(project.zone);
            }
            return sites;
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
            return HasSpaceAndFooting(world, tile, ReservedSites(world, excludedSourceCityId), RuralSites(world));
        }

        static bool HasSpaceAndFooting(EmpireWorld world, int tile, HashSet<int> reserved, HashSet<int> rural)
        {
            return WorldOps.CanFoundAt(world, tile) && !ProtectedLand(world, tile) && HasSpacing(world, tile, reserved, rural) && SettlementGround.RoadTile(world.Map, tile) &&
                HasHinterland(world, tile, rural) && SettlementGround.TryFooting(world.Map, tile, false, out var foot) &&
                SettlementSpacing.Town(world, tile, foot, reserved, rural);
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
                        world.TileCity[tile] < 0 && WorldOps.ProvinceObstacle(world, tile, null) != null)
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
                    if (!HasSpaceAndFooting(world, candidate.Tile, reserved, rural)) continue;
                    route = new int[steps + 1];
                    int node = candidate.Node;
                    for (int s = steps; s >= 0; s--)
                    {
                        route[s] = nodes[node].Tile;
                        node = nodes[node].Parent;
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
