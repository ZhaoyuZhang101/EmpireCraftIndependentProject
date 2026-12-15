using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Only populated pioneer towns still working toward their mother country have a record.
    internal sealed class PioneerFrontier
    {
        internal readonly int ColonyId;
        internal int SourceId, LastSurveyMonth;

        PioneerFrontier(int colony, int source, int lastSurvey)
        {
            ColonyId = colony;
            SourceId = source;
            LastSurveyMonth = lastSurvey;
        }

        internal static void Start(EmpireWorld world, City colony, int source, int lastSurvey)
        {
            world.PioneerFrontiers.Enqueue(new PioneerFrontier(colony.Id, source, lastSurvey));
            colony.HasPioneerFrontier = true;
        }

        const int Season = 3, MonthlyBudget = 8, Radius = PioneerLand.MaxTravelSteps;
        // At most two search states per cell. Among routes that can actually advance,
        // prefer the fewest unclaimed tiles and then the least difficult terrain.
        const int NewLandCost = 2 * (1 + 2 * Radius * (Radius + 1)) * 22 + 1;

        internal static void AdvanceMonth(EmpireWorld world)
        {
            var frontiers = world.PioneerFrontiers;
            if (frontiers.Count == 0 || world.PioneerFrontierMonth == world.Month) return;
            world.PioneerFrontierMonth = world.Month;
            var rural = PioneerLand.RuralSites(world);
            HashSet<int> reserved = null, held = null;
            int remaining = frontiers.Count, surveys = 0;
            // Rotate serviced links to the back, so even a blocked pass cannot starve another settlement.
            while (remaining-- > 0 && surveys < MonthlyBudget)
            {
                var link = frontiers.Dequeue();
                var colony = world.Cities[link.ColonyId];
                if (!colony.Alive || !colony.IsMotherCountrySettlement)
                {
                    colony.HasPioneerFrontier = false;
                    continue;
                }
                if (world.Month - link.LastSurveyMonth >= Season && colony.Population >= 1 &&
                    (colony.GetOrCreate(true)?.OccupiedStatus?.Count ?? 0) == 0)
                {
                    if (surveys++ == 0)
                    {
                        reserved = PioneerLand.ReservedSites(world, -1);
                        held = PioneerLand.ReservedProvinces(world, reserved);
                    }
                    link.LastSurveyMonth = world.Month;
                    if (link.Survey(world, colony, rural, reserved, held))
                    {
                        colony.HasPioneerFrontier = false;
                        continue;
                    }
                }
                frontiers.Enqueue(link);
            }
        }

        bool Survey(EmpireWorld world, City colony, HashSet<int> rural, HashSet<int> reserved, HashSet<int> held)
        {
            var source = world.CityByKey(SourceId);
            if (SourceId >= 0)
            {
                if (source == null) return true; // the original seat was destroyed
                if (source.Realm != colony.Realm) return false; // wait while the departure city belongs to a foreign realm
            }
            else if (!colony.Realm.Cities.Exists(other => other.Alive && other.Id < colony.Id)) return true;
            var map = world.Map;
            int origin = colony.Tile;
            if (!map.Habitable(origin) || !SettlementGround.RoadTile(map, origin)) return false;
            // Keep separate routes with and without a legal next claim. A short route between
            // two full cities cannot discard a longer route that a third home city can build.
            var paths = new Dictionary<(int Tile, bool CanClaim), (int Cost, int Gaps, City Builder, int Claim)>
                { [(origin, false)] = (0, 0, null, -1) };
            var open = new MinHeap<(int Tile, bool CanClaim)>();
            open.Push(0, (origin, false));
            int x = origin % map.Width, y = origin / map.Width;
            while (open.Count > 0)
            {
                var (cost, state) = open.Pop();
                var current = paths[state];
                if (cost != current.Cost) continue;
                int here = state.Tile;
                var holding = world.CityAt(here);
                // Old saves did not record the exact parent. Only an older, living seat
                // of the mother country can stand in for it, never an isolated claimed cell.
                if (holding != null && here == holding.Tile && holding.Id < colony.Id &&
                    (source == null || holding == source) && (current.Gaps == 0 || state.CanClaim))
                {
                    SourceId = holding.Id;
                    if (current.Gaps == 0) return true;
                    WorldOps.ClaimTile(world, current.Builder, current.Claim);
                    CityExpansionPatch.AfterAddZone(current.Builder, world.CellAt(current.Claim));
                    return current.Gaps == 1;
                }
                for (int d = 0; d < 4; d++)
                {
                    int next = map.Neighbor(here, d);
                    if (!map.Habitable(next)) continue;
                    int dx = Math.Abs(next % map.Width - x);
                    if (Math.Min(dx, map.Width - dx) + Math.Abs(next / map.Width - y) > Radius) continue;
                    var holder = world.CityAt(next);
                    if (holder == null && held.Count > 0 && held.Contains(map.NaturalProvinces.ProvinceAt(next))) continue;
                    if (holder != null && (holder.Realm != colony.Realm || !holder.Alive ||
                        holder.GetOrCreate(true)?.OccupiedStatus?.Count > 0)) continue;
                    City builder = current.Builder;
                    int claim = current.Claim;
                    if (builder == null && (holding == null) != (holder == null))
                    {
                        var bank = holding ?? holder;
                        int land = holding == null ? here : next;
                        if ((bank == colony || !bank.HasPioneerFrontier) && CityExpansionPatch.CanClaimZone(bank, world.CellAt(land)) &&
                            WorldOps.ProvinceObstacle(world, land, bank, held: held) == null)
                        {
                            builder = bank;
                            claim = land;
                        }
                    }
                    var nextState = (next, builder != null);
                    int step = (int)Math.Ceiling(SettlementGround.RoadTerrainCost(map, here, next));
                    int price = current.Cost + step + (holder == null ? NewLandCost : 0);
                    if (paths.TryGetValue(nextState, out var seen) && seen.Cost <= price) continue;
                    if (holder != null)
                    {
                        if (!SettlementGround.RoadTile(map, next)) continue;
                    }
                    else if (reserved?.Contains(next) == true ||
                        !PioneerLand.CanTraverse(world, next, colony.Realm.Id, rural)) continue;
                    if (!SettlementGround.RoadEdge(map, here, next)) continue;
                    paths[nextState] = (price, current.Gaps + (holder == null ? 1 : 0), builder, claim);
                    open.Push(price, nextState);
                }
            }
            return false;
        }

    }
}
