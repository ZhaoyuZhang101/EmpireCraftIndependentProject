using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    /// <summary>
    /// Five-stage growth ladder for subordinate settlements inside a capital's (首府) controlled territory:
    ///   Hamlet (聚落) -> Village (村庄) -> Town (小镇) -> SmallCity (小城/县城) -> LargeCity (大城).
    /// Subordinate settlements always remain administratively attached to their parent capital City,
    /// whereas forward colonization outside owned territory founds a brand-new capital City.
    /// </summary>
    public enum SubordinateSettlementStage : int
    {
        Hamlet = 0,     // 聚落
        Village = 1,    // 村庄
        Town = 2,       // 小镇
        SmallCity = 3,  // 小城（县城）
        LargeCity = 4   // 大城
    }

    public readonly struct ProvinceCaptureStatus
    {
        public readonly int TotalSettlements;
        public readonly int OccupiedByHostiles;
        public readonly int OccupiedBySide;
        public readonly bool CapitalOccupiedByHostiles;
        public readonly bool CapitalOccupiedBySide;

        public bool AllOccupiedByHostiles => TotalSettlements > 0 && OccupiedByHostiles >= TotalSettlements;
        public bool AllOccupiedBySide => TotalSettlements > 0 && OccupiedBySide >= TotalSettlements;
        public bool CapitalOnly => TotalSettlements <= 1;

        public ProvinceCaptureStatus(int total, int hostiles, int side, bool capHostiles, bool capSide)
        {
            TotalSettlements = total;
            OccupiedByHostiles = hostiles;
            OccupiedBySide = side;
            CapitalOccupiedByHostiles = capHostiles;
            CapitalOccupiedBySide = capSide;
        }
    }

    /// <summary>
    /// Coordinates the Grand-Province (首府/主城) -> NaturalProvince (自然省块/县域) -> Subordinate Settlement
    /// (聚落 -> 村庄 -> 小镇 -> 小城 -> 大城) hierarchy and enforces full-settlement wartime occupation:
    ///   - Every natural province annexed by a capital may host a county-level subordinate settlement whose
    ///     ownership ALWAYS stays under the parent capital City.
    ///   - Forward colonization (PioneerSettlementSystem / StateSettlementSystem) founds new capital Cities.
    ///   - In wartime, taking a big province requires occupying EVERY standing settlement inside the capital's
    ///     territory (the capital plus every subordinate settlement, explicitly including hamlets and villages).
    ///   - If a big province contains ONLY the capital (no subordinate villages/towns/cities), taking the
    ///     capital alone immediately secures control of the entire big province.
    /// </summary>
    public static class ProvinceSettlementSystem
    {
        public const int MaxStage = (int)SubordinateSettlementStage.LargeCity;
        const int FoundCooldownMonths = 12;
        const double HamletToVillageYears = 2.0;
        const double VillageToTownYears = 4.0;
        const double TownToSmallCityYears = 8.0;
        const double SmallToLargeCityYears = 14.0;

        static EmpireWorld trackedWorld;
        static readonly Dictionary<long, int> lastFoundMonthByCapital = new Dictionary<long, int>();

        static void EnsureWorld(EmpireWorld world)
        {
            if (ReferenceEquals(trackedWorld, world)) return;
            trackedWorld = world;
            lastFoundMonthByCapital.Clear();
        }

        public static void ResetWorldState()
        {
            trackedWorld = null;
            lastFoundMonthByCapital.Clear();
        }

        public static SubordinateSettlementStage StageOf(RuralSettlement s)
        {
            if (s == null || s.fort) return SubordinateSettlementStage.Village;
            if (s.stage >= 0)
                return (SubordinateSettlementStage)Math.Max(0, Math.Min(MaxStage, s.stage));
            if (!s.town) return SubordinateSettlementStage.Village;
            if (!s.walled) return SubordinateSettlementStage.Town;
            return s.size >= 6 ? SubordinateSettlementStage.LargeCity : SubordinateSettlementStage.SmallCity;
        }

        public static void SetStage(RuralSettlement s, SubordinateSettlementStage stage)
        {
            if (s == null || s.cleared || s.fort) return;
            int clamped = Math.Max(0, Math.Min(MaxStage, (int)stage));
            s.stage = clamped;
            s.town = clamped >= (int)SubordinateSettlementStage.Town;
            s.walled = clamped >= (int)SubordinateSettlementStage.SmallCity;
            s.size = clamped switch
            {
                0 => 0,
                1 => 1,
                2 => 3,
                3 => 4,
                _ => 6
            };
            RuralSettlementSystem.Touch();
            CityDistricts.Reset();
        }

        public static string StageName(SubordinateSettlementStage stage) => stage switch
        {
            SubordinateSettlementStage.Hamlet => LM.Has("settlement_kind_hamlet") ? LM.Get("settlement_kind_hamlet") : "聚落",
            SubordinateSettlementStage.Village => LM.Has("settlement_kind_village_full") ? LM.Get("settlement_kind_village_full") : "村庄",
            SubordinateSettlementStage.Town => LM.Has("settlement_kind_small_town") ? LM.Get("settlement_kind_small_town") : "小镇",
            SubordinateSettlementStage.SmallCity => LM.Has("settlement_kind_small_city") ? LM.Get("settlement_kind_small_city") : "小城",
            _ => LM.Has("settlement_kind_large_city") ? LM.Get("settlement_kind_large_city") : "大城"
        };

        public static string StageName(RuralSettlement s)
        {
            if (s == null) return "聚落";
            if (s.fort) return RuralSettlementSystem.TierName(s);
            if (s.yurt) return RuralSettlementSystem.TierName(s);
            return StageName(StageOf(s));
        }

        public static float PopulationWeight(RuralSettlement s)
        {
            if (s == null || s.fort) return 0f;
            return StageOf(s) switch
            {
                SubordinateSettlementStage.Hamlet => 0.5f,
                SubordinateSettlementStage.Village => 1.0f,
                SubordinateSettlementStage.Town => 2.5f,
                SubordinateSettlementStage.SmallCity => 4.5f,
                _ => 7.0f
            };
        }

        public static float CatalogStrength(RuralSettlement s)
        {
            if (s == null) return 0.24f;
            return StageOf(s) switch
            {
                SubordinateSettlementStage.Hamlet => 0.20f,
                SubordinateSettlementStage.Village => 0.28f,
                SubordinateSettlementStage.Town => 0.42f,
                SubordinateSettlementStage.SmallCity => 0.56f,
                _ => 0.72f
            };
        }

        public static string SuffixFor(RuralSettlement s) => StageOf(s) switch
        {
            SubordinateSettlementStage.Hamlet => "聚落",
            SubordinateSettlementStage.Village => "村",
            SubordinateSettlementStage.Town => "镇",
            SubordinateSettlementStage.SmallCity => "县",
            _ => "城"
        };

        public static int ProvinceIdOf(EmpireWorld world, RuralSettlement s)
        {
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || s == null) return 0;
            if ((uint)s.x >= (uint)world.Width || (uint)s.y >= (uint)world.Height) return 0;
            return provinces.ProvinceAt(world.Map.Index(s.x, s.y));
        }

        /// <summary>
        /// Returns all standing subordinate civic settlements inside a capital's territory
        /// (explicitly including hamlets, villages, towns, small cities and large cities).
        /// </summary>
        public static List<RuralSettlement> StandingSubordinates(City capital)
        {
            var result = new List<RuralSettlement>();
            if (capital == null || capital.IsGone()) return result;
            var list = RuralSettlementSystem.InCity(capital);
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s == null || s.cleared || s.fort || s.ruined_at >= 0d) continue;
                result.Add(s);
            }
            return result;
        }

        public static RuralSettlement SettlementInProvince(EmpireWorld world, City capital, int provinceId)
        {
            if (world?.Map?.NaturalProvinces == null || capital == null || provinceId <= 0) return null;
            var list = StandingSubordinates(capital);
            for (int i = 0; i < list.Count; i++)
            {
                if (ProvinceIdOf(world, list[i]) == provinceId) return list[i];
            }
            return null;
        }

        /// <summary>
        /// Founds a brand-new subordinate settlement (starting as 聚落 / Hamlet by default) inside
        /// the capital's already controlled territory. Ownership ALWAYS stays attached to the capital City.
        /// </summary>
        public static RuralSettlement FoundSubordinateInCapital(
            EmpireWorld world, City capital, int tile, out string reason,
            SubordinateSettlementStage initialStage = SubordinateSettlementStage.Hamlet,
            bool manual = false)
        {
            reason = null;
            if (world?.Map == null || capital == null || !capital.Alive)
            {
                reason = "settlement_place_no_city";
                return null;
            }
            if ((uint)tile >= (uint)world.Map.Count || world.TileCity[tile] != capital.Id)
            {
                reason = "settlement_outside_capital";
                return null;
            }
            if (tile == capital.Tile)
            {
                reason = "settlement_place_urban";
                return null;
            }
            var map = world.Map;
            if (map.Water[tile] != WaterKind.Land || (!manual && !world.Settleable(tile)))
            {
                reason = "settlement_place_no_land";
                return null;
            }
            int tx = tile % map.Width, ty = tile / map.Width;
            if (RuralSettlementSystem.At(tx, ty) != null)
            {
                reason = "settlement_place_taken";
                return null;
            }

            // Enforce at most one county-level civic settlement per natural province (excluding the capital's own province
            // when the capital already spans multiple provinces, unless placed manually on a distinct open tile).
            var provinces = map.NaturalProvinces;
            if (!manual && provinces != null)
            {
                int pid = provinces.ProvinceAt(tile);
                int capPid = provinces.ProvinceAt(capital.Tile);
                if (pid <= 0 || pid == capPid)
                {
                    reason = "settlement_same_province_as_capital";
                    return null;
                }
                if (SettlementInProvince(world, capital, pid) != null)
                {
                    reason = "settlement_province_already_has_seat";
                    return null;
                }
            }

            if (!manual && !SettlementGround.TryFooting(map, tile, true, out _))
            {
                reason = "settlement_place_no_land";
                return null;
            }

            bool isTown = (int)initialStage >= (int)SubordinateSettlementStage.Town;
            bool isWalled = (int)initialStage >= (int)SubordinateSettlementStage.SmallCity;
            int size = (int)initialStage switch { 0 => 0, 1 => 1, 2 => 3, 3 => 4, _ => 6 };
            var rec = RuralSettlementSystem.Add(tx, ty, isTown, size, isWalled);
            rec.stage = (int)initialStage;
            if (RuralSettlementSystem.YurtCity(capital) && (manual || RuralSettlementSystem.YurtGround(tx, ty, isTown, size)))
                RuralSettlementSystem.MarkYurt(rec, true);
            RuralSettlementSystem.Label(rec);
            CityDistricts.Reset();

            var harvest = FlatHarvestResources.Of(map);
            var stock = harvest.CityStock(OverlandEconomyDirector.StockIdForSite(-rec.id, true));
            if (stock != null) { stock.Grain += 10; stock.Wood += 6; }
            return rec;
        }

        /// <summary>
        /// Evaluates whether a subordinate settlement qualifies to grow along the 5-stage hierarchy:
        ///   聚落 (Hamlet) -> 村庄 (Village) -> 小镇 (Town) -> 小城 (SmallCity) -> 大城 (LargeCity).
        /// Ownership NEVER detaches from the parent capital City.
        /// </summary>
        public static bool TryPromoteSubordinate(EmpireWorld world, City capital, RuralSettlement s)
        {
            if (world == null || capital == null || !capital.Alive || s == null || s.cleared || s.fort || s.ruined_at >= 0d)
                return false;
            var current = StageOf(s);
            if (current >= SubordinateSettlementStage.LargeCity) return false;

            int pop = OverlandEconomyDirector.GetSuburbanPopulation(world, s, capital);
            int migrants = OverlandEconomyDirector.GetSuburbanMigrantsOf(world, s.id);
            double ageYears = s.founded >= 0d ? Math.Max(0d, GameClock.YearsSince(s.founded)) : 6d;
            string culture = capital.Realm != null ? TechnologySystem.GetCultureOf(capital.Realm) : "";
            int era = string.IsNullOrEmpty(culture) ? 1 : Math.Max(1, TechnologySystem.GetEraTier(culture));

            bool promote = current switch
            {
                SubordinateSettlementStage.Hamlet =>
                    pop >= 60 || migrants >= 24 || ageYears >= HamletToVillageYears,
                SubordinateSettlementStage.Village =>
                    (pop >= 200 || migrants >= 72) && (ageYears >= VillageToTownYears || migrants >= 72),
                SubordinateSettlementStage.Town =>
                    !s.yurt && pop >= 550 && era >= 2 && ageYears >= TownToSmallCityYears,
                SubordinateSettlementStage.SmallCity =>
                    !s.yurt && pop >= 1600 && era >= 3 && ageYears >= SmallToLargeCityYears,
                _ => false
            };
            if (!promote) return false;

            SetStage(s, (SubordinateSettlementStage)((int)current + 1));
            return true;
        }

        /// <summary>
        /// Monthly simulation pass:
        ///   1) Evolves existing subordinate settlements along 聚落 -> 村庄 -> 小镇 -> 小城 -> 大城.
        ///   2) In capitals that control multiple natural provinces, gradually establishes a county
        ///      settlement (starting as 聚落) in unseated subordinate provinces (still permanently owned by the capital).
        /// Forward colonization outside owned land stays strictly in PioneerSettlementSystem / StateSettlementSystem
        /// and continues founding brand-new capital Cities.
        /// </summary>
        public static void MonthTick(EmpireWorld world)
        {
            if (world?.Map == null || !ReferenceEquals(world, EmpireWorld.Current)) return;
            if (RuralSettlementSystem.Fixed || ModClass.IS_CLEAR) return;
            EnsureWorld(world);

            var map = world.Map;
            var provinces = map.NaturalProvinces;

            for (int i = 0; i < world.Cities.Count; i++)
            {
                var capital = world.Cities[i];
                if (capital == null || !capital.Alive || capital.IsGone() || capital.Realm == null || capital.Realm.IsWild) continue;
                if (capital.HasPioneerFrontier || capital.HasOccupiedZones() || capital.Realm.HasEnemies()) continue;

                // 1) Evolve existing subordinate settlements under this capital
                var subs = StandingSubordinates(capital);
                for (int k = 0; k < subs.Count; k++)
                    TryPromoteSubordinate(world, capital, subs[k]);

                // 2) Establish a new county settlement (聚落) inside one unseated natural province owned by this capital
                if (provinces == null || capital.Population < 450) continue;
                if (lastFoundMonthByCapital.TryGetValue(capital.Key, out int lastMonth) &&
                    world.Month - lastMonth < FoundCooldownMonths)
                    continue;

                int capPid = provinces.ProvinceAt(capital.Tile);
                if (capPid <= 0) continue;

                var seatedProvinces = new HashSet<int> { capPid };
                for (int k = 0; k < subs.Count; k++)
                {
                    int pid = ProvinceIdOf(world, subs[k]);
                    if (pid > 0) seatedProvinces.Add(pid);
                }

                // Collect unseated natural provinces currently controlled by this capital
                var candidateByProvince = new Dictionary<int, (int tile, float score)>();
                for (int tIdx = 0; tIdx < capital.Tiles.Count; tIdx++)
                {
                    int tile = capital.Tiles[tIdx];
                    if (tile == capital.Tile || map.Water[tile] != WaterKind.Land || !world.Settleable(tile)) continue;
                    int pid = provinces.ProvinceAt(tile);
                    if (pid <= 0 || seatedProvinces.Contains(pid)) continue;
                    if (world.Distance(capital.Tile, tile) < 2.0f) continue;
                    if (!SettlementGround.RoadTile(map, tile)) continue;
                    int tx = tile % map.Width, ty = tile / map.Width;
                    if (RuralSettlementSystem.At(tx, ty) != null) continue;

                    bool crowded = false;
                    for (int k = 0; k < subs.Count; k++)
                    {
                        if (world.Distance(tile, map.Index(subs[k].x, subs[k].y)) < 2.0f) { crowded = true; break; }
                    }
                    if (crowded) continue;

                    float score = EmpireBootstrap.SiteScore(world, tile) + map.Fertility[tile] * 1.5f;
                    if (score < 0f) continue;
                    if (!candidateByProvince.TryGetValue(pid, out var cur) || score > cur.score)
                        candidateByProvince[pid] = (tile, score);
                }

                if (candidateByProvince.Count == 0) continue;

                // Pick the best unseated province and verify dry footing
                int bestTile = -1;
                float bestScore = float.NegativeInfinity;
                foreach (var kv in candidateByProvince)
                {
                    if (kv.Value.score <= bestScore) continue;
                    if (!SettlementGround.TryFooting(map, kv.Value.tile, true, out _)) continue;
                    bestScore = kv.Value.score;
                    bestTile = kv.Value.tile;
                }
                if (bestTile < 0) continue;

                var created = FoundSubordinateInCapital(world, capital, bestTile, out _, SubordinateSettlementStage.Hamlet, manual: false);
                if (created != null)
                    lastFoundMonthByCapital[capital.Key] = world.Month;
            }
        }

        // ==================== Wartime Full-Settlement Capture Rules ====================

        /// <summary>
        /// Collects every distinct settlement zone that MUST be occupied to capture a big province (City):
        ///   - Always includes the capital's own seat zone (首府).
        ///   - Includes EVERY standing subordinate settlement zone inside the capital's territory
        ///     (聚落, 村庄, 小镇, 小城, 大城 — explicitly including villages!).
        ///   - When a big province has ONLY the capital, the list has Count == 1 (just the capital).
        /// </summary>
        public static void CollectRequiredSettlementZones(City city, List<Cell> result)
        {
            result.Clear();
            if (city == null || city.IsGone()) return;
            var seen = new HashSet<int>();
            var seat = city.SeatCell()?.Zone;
            if (seat != null && seat.City == city && seen.Add(seat.Index))
                result.Add(seat);

            var world = city.World ?? EmpireWorld.Current;
            if (world == null) return;
            var subs = StandingSubordinates(city);
            for (int i = 0; i < subs.Count; i++)
            {
                var s = subs[i];
                var zone = world.CellAt(s.x, s.y)?.Zone;
                if (zone == null || zone.City != city || TerrainSystem.Impassable(zone)) continue;
                if (seen.Add(zone.Index)) result.Add(zone);
            }
        }

        /// <summary>
        /// Evaluates wartime settlement occupation progress for a big province (capital + all subordinate settlements).
        /// </summary>
        public static ProvinceCaptureStatus EvaluateCaptureStatus(City city, Realm attackerSide = null)
        {
            if (city == null || city.IsGone() || city.Realm == null)
                return default;

            var owner = city.Realm;
            var seat = city.SeatCell()?.Zone;
            var zones = new List<Cell>(8);
            CollectRequiredSettlementZones(city, zones);
            if (zones.Count == 0) return default;

            int occupiedHostile = 0, occupiedSide = 0;
            bool capHostile = false, capSide = false;
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                var occ = city.GetTileZoneOccupier(z);
                bool hostileHeld = occ != null && occ != owner && !occ.IsGone() && !occ.IsNeutral() &&
                                   (!occ.IsOnSameSide(owner) || FrontSystem.Hostile(occ, owner));
                bool sideHeld = hostileHeld && attackerSide != null &&
                                (occ == attackerSide || FrontSystem.Friendly(attackerSide, occ));
                if (hostileHeld) occupiedHostile++;
                if (sideHeld) occupiedSide++;
                if (seat != null && z.Index == seat.Index)
                {
                    capHostile = hostileHeld;
                    capSide = sideHeld;
                }
            }
            return new ProvinceCaptureStatus(zones.Count, occupiedHostile, occupiedSide, capHostile, capSide);
        }

        public static bool AreAllSettlementsOccupiedBySide(City city, Realm side) =>
            EvaluateCaptureStatus(city, side).AllOccupiedBySide;

        public static bool AreAllSettlementsOccupiedByEnemies(City city) =>
            EvaluateCaptureStatus(city).AllOccupiedByHostiles;

        /// <summary>
        /// True when taking/controlling <paramref name="zone"/> occupies an uncaptured settlement
        /// (capital OR subordinate hamlet/village/town/small city/large city).
        /// </summary>
        public static bool IsUnoccupiedSettlementZone(City city, Cell zone, Realm attacker)
        {
            if (city == null || zone == null || attacker == null) return false;
            if (FrontSystem.Friendly(attacker, FrontSystem.Controller(zone))) return false;
            var seat = city.SeatCell()?.Zone;
            if (seat != null && zone.Index == seat.Index) return true;
            var inZone = RuralSettlementSystem.InZone(zone);
            for (int i = 0; i < inZone.Count; i++)
            {
                var s = inZone[i];
                if (s != null && !s.cleared && !s.fort && s.ruined_at < 0d) return true;
            }
            return false;
        }

        /// <summary>
        /// True when any cell inside <paramref name="piece"/> holds the capital seat or a standing subordinate
        /// settlement, preventing free encirclement auto-flips without capturing the settlement itself.
        /// </summary>
        public static bool ContainsStandingSettlement(City city, List<Cell> piece)
        {
            if (city == null || piece == null || piece.Count == 0) return false;
            var seat = city.SeatCell()?.Zone;
            for (int i = 0; i < piece.Count; i++)
            {
                var z = piece[i];
                if (z == null) continue;
                if (seat != null && z.Index == seat.Index) return true;
                var list = RuralSettlementSystem.InZone(z);
                for (int k = 0; k < list.Count; k++)
                {
                    var s = list[k];
                    if (s != null && !s.cleared && !s.fort && s.ruined_at < 0d) return true;
                }
            }
            return false;
        }
    }
}
