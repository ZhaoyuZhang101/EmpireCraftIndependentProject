using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Hand-written half of CityExpansionPatch: ZoneLimit and whole-province city growth.
    // On worlds partitioned into NaturalProvinces, provinces replace raw tiles as the atomic
    // unit of city expansion: a growing city evaluates every adjacent free province as a whole
    // unit (respecting natural geography barriers, riverbanks, fertility and compact borders)
    // and annexes one complete province at a time.
    public partial class CityExpansionPatch
    {
        public static int ZoneLimit => ModClass.CITY_MAX_ZONES;

        // A large Earth holding can exceed the entire old cell allowance on its own.
        // Keep cell lists for navigation, but spend one expansion slot per distinct province.
        sealed class HoldingCount
        {
            public int Territory = -1, Geography = -1, Cells;
            public readonly HashSet<int> Ids = new HashSet<int>();
        }

        static readonly ConditionalWeakTable<City, HoldingCount> Holdings = new();

        public static bool AtLimit(City city)
        {
            int limit = ZoneLimit;
            return city != null && limit > 0 && city.Tiles.Count >= limit && ProvinceCount(city) >= limit;
        }

        public static int ProvinceCount(City city)
        {
            var provinces = city?.World?.Map?.NaturalProvinces;
            if (provinces == null) return city?.Tiles.Count ?? 0;
            var count = Holdings.GetOrCreateValue(city);
            if (count.Territory != city.World.TerritoryRevision || count.Geography != provinces.Revision ||
                count.Cells != city.Tiles.Count)
            {
                count.Ids.Clear();
                foreach (int tile in city.Tiles)
                {
                    int id = provinces.ProvinceAt(tile);
                    if (id > 0) count.Ids.Add(id);
                }
                count.Territory = city.World.TerritoryRevision;
                count.Geography = provinces.Revision;
                count.Cells = city.Tiles.Count;
            }
            return count.Ids.Count;
        }

        // Count full doublings, including exactly 700, 1400, ... . A zero
        // scenario limit removes only the hard cap, never population demand.
        public static int ProvinceTarget(double people, int era)
        {
            int target = 1 + Math.Max(0,era-2);
            for(double threshold=700;people>=threshold && target<31;threshold*=2) target++;
            return ZoneLimit>0 ? Math.Min(target,ZoneLimit) : target;
        }

        public static int ProvinceTarget(City city) => ProvinceTarget(city.Population,
            TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(city)));

        public static bool CanExtendProvince(City city) => CanExtendProvince(city, null);

        internal static bool CanExtendProvince(City city, StateSettlementProject booked)
        {
            if (city?.World?.Map?.NaturalProvinces == null || !city.Alive || city.Realm?.Alive != true ||
                city.HasPioneerFrontier || RuralSettlementSystem.Fixed || !WorldLaws.KingdomExpansion.IsEnabled() ||
                CityTerritoryProtection.BordersLocked || city.HasOccupiedZones() || city.Realm.HasEnemies()) return false;
            int reserved = ProvinceSettlementSystem.ReservedSlots(city);
            // Pioneers walking to an already owned county take a seat slot
            // but never reserve a second copy of its province.
            foreach(var party in city.World.Pioneers)
                if(party.SourceCityId==city.Id && city.World.TileCity[party.DestinationTile]==city.Id)reserved--;
            if (booked != null && booked.source == city.Key && booked.zone >= 0 && booked.district <= 0 &&
                StateSettlementSystem.FundingRealm(city.Realm)?.GetOrCreate(true)?.settlement?.project == booked)
                reserved--;
            return ProvinceCount(city) + Math.Max(0,reserved) < ProvinceTarget(city);
        }

        sealed class CandidateProvince
        {
            public int ProvinceId;
            public int Faces;
            public int SameBankFaces;
            public int BestEntryTile = -1;
            public float BestEntryCost = float.PositiveInfinity;
        }

        // Selects the best neighboring free natural province for a growing city and returns
        // its shared-edge entry tile, or null when no eligible neighboring province exists.
        public static Cell PickNeighborProvinceEntry(City city)
        {
            var world = city?.World;
            var map = world?.Map;
            var provinces = map?.NaturalProvinces;
            if (world == null || map == null || provinces == null || !city.Alive || city.Tiles.Count == 0)
                return null;
            if (!CanExtendProvince(city)) return null;

            bool active = ReferenceEquals(EmpireWorld.Current, world);
            var candidates = new Dictionary<int, CandidateProvince>();
            for (int i = 0; i < city.Tiles.Count; i++)
            {
                int own = city.Tiles[i];
                if (!SettlementGround.RoadTile(map, own)) continue;
                bool ownRiver = map.Water[own] == WaterKind.River;
                int ownElev = map.Elevation[own];

                for (int d = 0; d < 4; d++)
                {
                    int n = map.Neighbor(own, d);
                    if (n < 0 || world.TileCity[n] >= 0 || !world.Claimable(n)) continue;
                    int pid = provinces.ProvinceAt(n);
                    if (pid <= 0) continue;
                    if (!SettlementGround.RoadTile(map, n) || !SettlementGround.RoadEdge(map, own, n)) continue;

                    bool nextRiver = map.Water[n] == WaterKind.River;
                    bool crossesRiver = ownRiver != nextRiver || NaturalProvinceMap.HasSurveyedRiverCrossing(map, own, n);
                    bool hasBridge = active && RoadNetwork.IsRoad(world.CellAt(n));
                    float climb = Math.Abs(map.Elevation[n] - ownElev) / 220f;
                    float entryCost = 1f + climb + (crossesRiver && !hasBridge ? 2.4f : 0f);

                    if (!candidates.TryGetValue(pid, out var cand))
                        candidates[pid] = cand = new CandidateProvince { ProvinceId = pid };
                    cand.Faces++;
                    if (!crossesRiver || hasBridge) cand.SameBankFaces++;
                    if (entryCost < cand.BestEntryCost || (entryCost == cand.BestEntryCost && n < cand.BestEntryTile))
                    {
                        cand.BestEntryCost = entryCost;
                        cand.BestEntryTile = n;
                    }
                }
            }
            if (candidates.Count == 0) return null;

            int width = map.Width;
            int seatX = city.Tile % width, seatY = city.Tile / width;
            int urbanTier = EcMath.Clamp(city.GetOrCreate(true)?.urban_tier ?? 0, 0, 4);
            float maxDistance = 16f + 6f * urbanTier;
            bool checkModRules = active && !ModClass.IS_CLEAR;

            int bestEntry = -1;
            float bestScore = float.PositiveInfinity;
            foreach (var cand in candidates.Values)
            {
                int entry = cand.BestEntryTile;
                if (entry < 0) continue;
                if (WorldOps.ProvinceObstacle(world, entry, city) != null) continue;
                if (WorldOps.ClaimEntryObstacle(world, city, entry) != null) continue;

                var entryCell = world.CellAt(entry);
                if (entryCell == null) continue;
                if (checkModRules && (!CanClaimZone(city, entryCell) || !Reachable(entryCell, city))) continue;

                var members = provinces.TilesOf(cand.ProvinceId);
                if (members.Count == 0) continue;

                float fertSum = 0f, mtnCount = 0f, sumDx = 0f, sumDy = 0f;
                int settleableCount = 0;
                for (int k = 0; k < members.Count; k++)
                {
                    int m = members[k];
                    fertSum += map.Fertility[m];
                    if (world.Settleable(m)) settleableCount++;
                    if (map.Elevation[m] >= 1800) mtnCount += 1f;
                    int dx = (m % width) - seatX;
                    if (dx > width / 2) dx -= width;
                    else if (dx < -width / 2) dx += width;
                    sumDx += dx;
                    sumDy += (m / width) - seatY;
                }
                if (settleableCount == 0) continue;

                float inv = 1f / members.Count;
                float avgFert = fertSum * inv;
                float mtnShare = mtnCount * inv;
                float cx = sumDx * inv, cy = sumDy * inv;
                float dist = (float)Math.Sqrt(cx * cx + cy * cy);
                if (dist > maxDistance && cand.Faces < 3) continue;

                // Strongly prefer provinces on the same riverbank before crossing a river into the opposite bank.
                float bankPenalty = cand.SameBankFaces > 0 ? 0f : 3.2f;
                float compactness = 0.75f / Math.Max(1, cand.Faces);
                float quality = (1.15f - avgFert) * 1.65f + mtnShare * 2.2f;
                float jitter = 0.35f * ProvinceJitter(city.Key, cand.ProvinceId);
                float score = cand.BestEntryCost + bankPenalty + compactness + quality + dist * 0.14f + jitter;
                if (score < bestScore || (score == bestScore && entry < bestEntry))
                {
                    bestScore = score;
                    bestEntry = entry;
                }
            }
            return bestEntry >= 0 ? world.CellAt(bestEntry) : null;
        }

        // The population fold is sliced across frames and can be suspended.
        // A survey at month end must neither double-claim nor depend on which
        // town is currently on screen. A newly obtained seat can act next month.
        internal static void SurveyMonthlyGrowth(City city)
        {
            if(city.World.Map.NaturalProvinces==null){ GrowVirtualCity(city); return; }
            if(!CanExtendProvince(city))return;
            var data=city.GetOrCreate();
            int stamp=city.World.Month+1;
            if(data.provincial_survey_month==stamp)return;
            data.provincial_survey_month=stamp;
            GrowVirtualCityByProvince(city);
        }

        // Virtual monthly city expansion: annexes one whole neighboring natural province at a time.
        public static void GrowVirtualCityByProvince(City city)
        {
            var world = city?.World;
            if (world?.Map?.NaturalProvinces == null)
            {
                GrowVirtualCity(city);
                return;
            }
            if (!CityPopulationSystem.AbstractPopulationEnabled || ModClass.IS_CLEAR ||
                city.Record == null || city.IsGone() || AncientWarfareCompatibility.OwnsObject(city) ||
                !WorldLaws.KingdomExpansion.IsEnabled() || !city.CanGrowZones() || AtLimit(city) ||
                CityTerritoryProtection.BordersLocked)
                return;

            Cell target = PickNeighborProvinceEntry(city);
            if (target == null) return;
            WorldOps.ClaimTile(world, city, target.Index);
            AfterAddZone(city, target);
        }

        static float ProvinceJitter(long cityKey, int provinceId)
        {
            unchecked
            {
                ulong h = (ulong)cityKey * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)provinceId * 0xC2B2AE3D27D4EB4FUL;
                h ^= h >> 29;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 32;
                return (h & 0xFFFFFFUL) / 16777216f;
            }
        }
    }

    public static partial class RuralSettlementSystem
    {
        static void ClaimAround(City city, RuralSettlement settlement, int gateX, int gateY, float far)
        {
            Cell seat = EmpireWorld.Current.CellAt(settlement.x, settlement.y)?.Zone;
            if (seat == null) return;
            if (seat.City == null && CanClaim(city, seat)) city.AddZone(seat);
            if (seat.City != city) return;
            // The village already has its hinterland on a partitioned map. The old ring of
            // neighboring cells would take several additional provinces in a single call.
            if (city.World.Map.NaturalProvinces == null && seat.NeighboursAll != null)
                foreach (Cell zone in seat.NeighboursAll)
                {
                    if (zone?.Center == null || !CanClaim(city, zone)) continue;
                    bool corner = zone.X != seat.X && zone.Y != seat.Y;
                    if (CityExpansionPatch.Jitter(city, zone, 4) < (corner ? 0.6f : 0.2f)) continue;
                    float dx = zone.Center.X - gateX, dy = zone.Center.Y - gateY;
                    if (dx * dx + dy * dy <= far * far) city.AddZone(zone);
                }
            Revision++;
        }
    }
}
