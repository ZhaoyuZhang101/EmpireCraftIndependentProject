using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Save integers 0..4 are stable. A prefectural city is still a dependency
    // until the transfer of its province, people and stock has succeeded.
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

    /// <summary>One administrative seat and up to five civil dependencies. Occupation still
    /// requires every standing community, including the smallest colony.</summary>
    public static partial class ProvinceSettlementSystem
    {
        public const int MaxStage = (int)SubordinateSettlementStage.LargeCity;
        const int FoundCooldownMonths = 12;
        const double HamletToVillageYears = 2.0;
        const double VillageToTownYears = 4.0;
        const double TownToSmallCityYears = 8.0;
        const double SmallToLargeCityYears = 14.0;

        public static SubordinateSettlementStage StageOf(RuralSettlement s)
        {
            if (s == null || s.fort) return SubordinateSettlementStage.Village;
            if (s.stage >= 0)
                return (SubordinateSettlementStage)Math.Max(0, Math.Min(MaxStage, s.stage));
            if (!s.town) return SubordinateSettlementStage.Village;
            if (!s.walled) return SubordinateSettlementStage.Town;
            return s.size >= 6 ? SubordinateSettlementStage.LargeCity : SubordinateSettlementStage.SmallCity;
        }

        public static int BuildingPeriod(int tier)=>tier<=2?0:tier>=8?5:tier>=6?4:tier-2;

        public static int RuralPeriod(City capital)=>capital==null?1:
            BuildingPeriod(TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(capital)));

        // Never write the record from a camera-dependent survey. An existing
        // village without history came from the original two sets of models.
        // Keep those first facades when migrating, then admit contemporary
        // ones at the ordinary population thresholds.
        public static long Periods(RuralSettlement s,int population,int period)
        {
            int age=s.building_periods==0?Math.Min(period,1):period;
            return VillageHistory.Register(s.building_periods,(int)StageOf(s),population,age);
        }

        public static void SetStage(RuralSettlement s, SubordinateSettlementStage stage)
        {
            if (s == null || s.cleared || s.fort) return;
            int clamped = Math.Max(0, Math.Min(MaxStage, (int)stage));
            // Draw the next streets and grants around the occupied village.
            // Capture counts before new households receive this period's slots.
            int prior=(int)StageOf(s);
            if(prior<clamped && prior<=1 && s.market_road is RuralSettlement.MarketRoad road && road.Matches(s.seed))
            {
                if(road.origin<0)road.origin=prior;
                if(prior==0)road.hamlet_sites=VillageHistory.Admitted(s.building_periods,0);
                if(clamped>=2)road.village_sites=VillageHistory.Admitted(s.building_periods,1);
            }
            if (clamped > prior && (clamped == (int)SubordinateSettlementStage.Town ||
                clamped == (int)SubordinateSettlementStage.LargeCity) && !s.named_by_hand)
            {
                var owner = RuralSettlementSystem.CityOf(s);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (owner != null)
                    foreach (var other in RuralSettlementSystem.InCityShared(owner))
                        if (other != s && !string.IsNullOrEmpty(other.name)) used.Add(other.name);
                s.name=SettlementNaming.PromoteNameForStage(s,owner,(SubordinateSettlementStage)clamped,false,used);
            }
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
            SubordinateSettlementStage.Hamlet => LM.Has("settlement_kind_hamlet") ? LM.Get("settlement_kind_hamlet") : "殖民地",
            SubordinateSettlementStage.Village => LM.Has("settlement_kind_village_full") ? LM.Get("settlement_kind_village_full") : "村庄",
            SubordinateSettlementStage.Town => LM.Has("settlement_kind_small_town") ? LM.Get("settlement_kind_small_town") : "小镇",
            SubordinateSettlementStage.SmallCity => LM.Has("settlement_kind_small_city") ? LM.Get("settlement_kind_small_city") : "县城",
            _ => LM.Has("settlement_kind_large_city") ? LM.Get("settlement_kind_large_city") : "地级市"
        };

        public static string StageName(RuralSettlement s)
        {
            if (s == null) return "殖民地";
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
            bool manual = false, bool supplyFromCapital = true)
        {
            reason = null;
            if (world?.Map == null || !ReferenceEquals(world, EmpireWorld.Current) || capital == null ||
                capital.World != world || !capital.Alive || capital.Realm?.Alive != true)
            {
                reason = "settlement_place_no_city";
                return null;
            }
            if ((uint)tile >= (uint)world.Map.Count || world.CityAt(tile) != capital)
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

            if (!CanPlaceDependency(world, capital, tile, out reason)) return null;

            if (!manual && (!SettlementGround.RoadTile(map, tile) || !SettlementGround.TryFooting(map, tile, true, out _)))
            {
                reason = "settlement_place_no_land";
                return null;
            }

            return RegisterSeat(world,capital,tx,ty,initialStage,manual,supplyFromCapital);
        }

        // Only called after validating the complete transaction. A swap must not
        // re-evaluate availability in the middle of changing the two site keys.
        static RuralSettlement RegisterSeat(EmpireWorld world,City capital,int tx,int ty,
            SubordinateSettlementStage initialStage,bool manual,bool supplyFromCapital)
        {
            bool isTown = (int)initialStage >= (int)SubordinateSettlementStage.Town;
            bool isWalled = (int)initialStage >= (int)SubordinateSettlementStage.SmallCity;
            int size = (int)initialStage switch { 0 => 0, 1 => 1, 2 => 3, 3 => 4, _ => 6 };
            var rec = RuralSettlementSystem.Add(tx, ty, isTown, size, isWalled);
            rec.stage = (int)initialStage;
            if (RuralSettlementSystem.YurtCity(capital) && (manual || RuralSettlementSystem.YurtGround(tx, ty, isTown, size)))
                RuralSettlementSystem.MarkYurt(rec, true);
            ProvincialEconomy.Assign(world,rec);
            RuralSettlementSystem.Label(rec);
            CityDistricts.Reset();

            rec.building_periods=VillageHistory.Register(0,(int)initialStage,
                OverlandEconomyDirector.GetSuburbanPopulation(world,rec,capital),RuralPeriod(capital));
            if (supplyFromCapital) ProvincialEconomy.Endow(capital,rec,10,6);
            return rec;
        }

        /// <summary>
        /// Evaluates whether a subordinate settlement qualifies to grow along the 5-stage hierarchy:
        ///   殖民地 → 村 → 镇 → 小城 → 地级市. Only the subsequent administrative
        ///   review can promote a qualifying seat to a separate capital.
        /// </summary>
        public static bool TryPromoteSubordinate(EmpireWorld world, City capital, RuralSettlement s)
        {
            if (world == null || !ReferenceEquals(world, EmpireWorld.Current) || capital == null || capital.World != world ||
                !capital.Alive || capital.Realm?.Alive != true || s == null || s.cleared || s.fort || s.ruined_at >= 0d ||
                RuralSettlementSystem.At(s.x, s.y) != s || RuralSettlementSystem.CityOf(s) != capital) return false;
            var current = StageOf(s);
            if (current >= SubordinateSettlementStage.LargeCity) return false;

            int pop = OverlandEconomyDirector.GetSuburbanPopulation(world, s, capital);
            int migrants = OverlandEconomyDirector.GetSuburbanMigrantsOf(world, s.id);
            double ageYears = s.founded >= 0d ? Math.Max(0d, GameClock.MonthsSince(s.founded)/12d) : 6d;
            string culture = capital.Realm != null ? TechnologySystem.GetCultureOf(capital.Realm) : "";
            int era = string.IsNullOrEmpty(culture) ? 1 : Math.Max(1, TechnologySystem.GetEraTier(culture));

            // A large arriving cohort still needs its first roofs and harvest.
            // Keep the camp visible for a season and the village for a year.
            if (s.founding_families?.Count > 0 &&
                (current == SubordinateSettlementStage.Hamlet && ageYears < .5d ||
                 current == SubordinateSettlementStage.Village && ageYears < 1.5d)) return false;
            if(current<=SubordinateSettlementStage.Town)
                s.building_periods=Periods(s,pop,BuildingPeriod(era));
            bool promote = current switch
            {
                SubordinateSettlementStage.Hamlet =>
                    pop >= 60 || migrants >= 24 || ageYears >= HamletToVillageYears,
                SubordinateSettlementStage.Village =>
                    (pop >= 200 || migrants >= 72) && (ageYears >= VillageToTownYears || migrants >= 72),
                SubordinateSettlementStage.Town =>
                    pop >= Math.Min(550,RequiredPopulation(capital)*2/3) && ageYears >= TownToSmallCityYears,
                SubordinateSettlementStage.SmallCity =>
                    pop >= RequiredPopulation(capital) && ageYears >= SmallToLargeCityYears,
                _ => false
            };
            if (!promote) return false;

            SetStage(s, (SubordinateSettlementStage)((int)current + 1));
            if(current<SubordinateSettlementStage.Town)
                s.building_periods=Periods(s,OverlandEconomyDirector.GetSuburbanPopulation(world,s,capital),BuildingPeriod(era));
            return true;
        }

        internal static void RecordFounding(City source) =>
            source.GetOrCreate().settle_again_month=source.World.Month+FoundCooldownMonths;

        // Only cities present at the start of this month can act. A newly
        // elevated seat starts developing its own hinterland next month.
        public static void MonthTick(EmpireWorld world)
        {
            if (world?.Map == null || !ReferenceEquals(world, EmpireWorld.Current)) return;
            if (RuralSettlementSystem.Fixed || ModClass.IS_CLEAR) return;

            var map = world.Map;
            var provinces = map.NaturalProvinces;
            ProvincialEconomy.CountySurvey survey = null;

            int originalCount=world.Cities.Count;
            for (int i = 0; i < originalCount; i++)
            {
                var capital = world.Cities[i];
                if (capital == null || !capital.Alive || capital.IsGone() || capital.Realm == null || capital.Realm.IsWild) continue;
                if (capital.HasPioneerFrontier || capital.HasOccupiedZones() || capital.Realm.HasEnemies()) continue;

                // 1) Evolve existing subordinate settlements under this capital
                var subs = StandingSubordinates(capital);
                bool released=false;
                for (int k = 0; k < subs.Count; k++)
                {
                    var sub=subs[k];
                    if (StageOf(sub)>=SubordinateSettlementStage.Town && RuralPeriod(capital)>=4 &&
                        world.Distance(capital.Tile,map.Index(sub.x,sub.y))<IndependentDistance(world) &&
                        (StageOf(sub)>=SubordinateSettlementStage.SmallCity ||
                            world.Distance(capital.Tile,map.Index(sub.x,sub.y))<=3.25f) && Incorporate(capital,sub))
                    {
                        released=true;
                        continue;
                    }
                    if (!released && StageOf(sub)==SubordinateSettlementStage.LargeCity &&
                        TryPromoteToIndependentCity(world,capital,sub)!=null)
                    {
                        released=true;
                        continue;
                    }
                    TryPromoteSubordinate(world,capital,sub);
                }
                if (released) continue;

                // Complete the monthly expansion pass without waiting for
                // a camera visit, including a delayed population batch.
                if(provinces!=null && world.Month>0 && ReservedSlots(capital)==0)
                    CityExpansionPatch.SurveyMonthlyGrowth(capital);

                // 2) Establish a new county settlement (聚落) inside one unseated natural province owned by this capital
                if (provinces == null || capital.Population < 450 || SlotsUsed(capital) >= DependencyLimit) continue;
                if (!PioneerSettlementSystem.CanSendCounty(capital) ||
                    world.Month < (capital.GetOrCreate(true)?.settle_again_month ?? 0))
                    continue;

                int capPid = provinces.ProvinceAt(capital.Tile);
                if (capPid <= 0) continue;

                var seatedProvinces = new HashSet<int> { capPid };
                for (int k = 0; k < subs.Count; k++)
                {
                    int pid = ProvinceIdOf(world, subs[k]);
                    if (pid > 0) seatedProvinces.Add(pid);
                }

                // Every admissible holding already belongs to this capital.
                // Compare across them in one pass without claiming new land.
                int bestTile = -1;
                float bestScore = float.NegativeInfinity;
                for (int tIdx = 0; tIdx < capital.Tiles.Count; tIdx++)
                {
                    int tile = capital.Tiles[tIdx];
                    if (tile == capital.Tile || map.Water[tile] != WaterKind.Land || !world.Settleable(tile)) continue;
                    int pid = provinces.ProvinceAt(tile);
                    if (pid <= 0 || seatedProvinces.Contains(pid) || IsIncorporated(capital,pid)) continue;
                    if (world.Distance(capital.Tile, tile) < 2.0f) continue;
                    int tx = tile % map.Width, ty = tile / map.Width;
                    if (RuralSettlementSystem.At(tx, ty) != null) continue;

                    bool crowded = false;
                    for (int k = 0; k < subs.Count; k++)
                    {
                        if (world.Distance(tile, map.Index(subs[k].x, subs[k].y)) < 2.0f) { crowded = true; break; }
                    }
                    if (crowded) continue;

                    survey ??= new ProvincialEconomy.CountySurvey(world);
                    float score = survey.Score(capital, subs, tile, pid, bestScore);
                    if (score < 0 || score <= bestScore || !survey.Hamlet(tile)) continue;
                    bestScore = score;
                    bestTile = tile;
                }
                if (bestTile < 0) continue;

                PioneerSettlementSystem.SendCounty(capital,survey.RouteTo(bestTile));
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

        // ==================== Decoupled State Administrative Planning ====================
        // Every NaturalProvince carries a potential settlement site; physical settlements
        // (聚落/村庄/小镇/小城/大城) are independent of administrative hierarchy. A realm's
        // administrative division simply assigns NaturalProvinces to administrative provinces (City)
        // and designates which settlement serves as each administrative province's capital (首府),
        // allowing different realms ruling the same region to impose completely different layouts.

        /// <summary>
        /// Returns the natural potential settlement tile for any land NaturalProvince:
        /// existing capital seat if present, else existing standing subordinate settlement,
        /// else the highest-scoring dry settleable site inside the province.
        /// </summary>
        public static int PotentialSeatOfProvince(EmpireWorld world, int provinceId)
        {
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || provinceId <= 0) return -1;
            var tiles = provinces.TilesOf(provinceId);
            if (tiles == null || tiles.Count == 0) return -1;

            var map = world.Map;
            // 1) Existing capital seat in this province
            for (int i = 0; i < world.Cities.Count; i++)
            {
                var c = world.Cities[i];
                if (c != null && c.Alive && (uint)c.Tile < (uint)map.Count && provinces.ProvinceAt(c.Tile) == provinceId)
                    return c.Tile;
            }
            // 2) Existing standing settlement in this province
            for (int i = 0; i < tiles.Count; i++)
            {
                int t = tiles[i];
                var r = RuralSettlementSystem.At(t % map.Width, t / map.Width);
                if (r != null && !r.cleared && !r.fort && r.ruined_at < 0d)
                    return t;
            }
            // 3) Best potential dry settleable site inside this province
            int bestTile = -1;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < tiles.Count; i++)
            {
                int t = tiles[i];
                if (map.Water[t] != WaterKind.Land || !world.Settleable(t)) continue;
                float score = EmpireBootstrap.SiteScore(world, t) + map.Fertility[t] * 1.5f;
                if (SettlementGround.RoadTile(map, t)) score += 1.5f;
                if (SettlementGround.TryFooting(map, t, true, out _)) score += 2.0f;
                if (score > bestScore || (score == bestScore && (bestTile < 0 || t < bestTile)))
                {
                    bestScore = score;
                    bestTile = t;
                }
            }
            return bestTile;
        }

        /// <summary>Returns the administrative province (City) currently assigned to <paramref name="provinceId"/>, or null if unowned/mixed.</summary>
        public static City OwningAdminProvince(EmpireWorld world, int provinceId)
        {
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || provinceId <= 0) return null;
            var tiles = provinces.TilesOf(provinceId);
            if (tiles == null || tiles.Count == 0) return null;
            int owner = -1;
            for (int i = 0; i < tiles.Count; i++)
            {
                int cid = world.TileCity[tiles[i]];
                if (cid < 0) return null;
                if (owner < 0) owner = cid;
                else if (owner != cid) return null;
            }
            return owner >= 0 && owner < world.Cities.Count && world.Cities[owner].Alive ? world.Cities[owner] : null;
        }

        /// <summary>Returns the sorted distinct NaturalProvince IDs currently governed by <paramref name="adminProvince"/>.</summary>
        public static List<int> OwnedNaturalProvinces(EmpireWorld world, City adminProvince)
        {
            var result = new List<int>();
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || adminProvince == null || !adminProvince.Alive) return result;
            var seen = new HashSet<int>();
            for (int i = 0; i < adminProvince.Tiles.Count; i++)
            {
                int pid = provinces.ProvinceAt(adminProvince.Tiles[i]);
                if (pid > 0 && seen.Add(pid)) result.Add(pid);
            }
            result.Sort();
            return result;
        }

        static SubordinateSettlementStage DemotedStageForPopulation(double population)
        {
            if (population >= 6000d) return SubordinateSettlementStage.LargeCity;
            if (population >= 2000d) return SubordinateSettlementStage.SmallCity;
            if (population >= 600d) return SubordinateSettlementStage.Town;
            if (population >= 150d) return SubordinateSettlementStage.Village;
            return SubordinateSettlementStage.Hamlet;
        }

        /// <summary>
        /// Administrative re-zoning: reassigns a whole NaturalProvince from one administrative province
        /// to another within the SAME realm. Any physical settlement sitting on that NaturalProvince
        /// automatically follows the tile ownership to <paramref name="targetAdmin"/> without modifying
        /// the settlement entity itself.
        /// </summary>
        public static bool ReassignProvince(EmpireWorld world, int provinceId, City targetAdmin, out string reason)
        {
            reason = null;
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || world!=EmpireWorld.Current || targetAdmin?.World!=world ||
                !targetAdmin.Alive || targetAdmin.Realm?.Alive!=true)
            {
                reason = "admin_invalid_target";
                return false;
            }
            var sourceAdmin = OwningAdminProvince(world, provinceId);
            if (sourceAdmin == null || !sourceAdmin.Alive)
            {
                reason = "admin_province_unowned";
                return false;
            }
            if (sourceAdmin == targetAdmin)
            {
                reason = "admin_same_province";
                return false;
            }
            if (sourceAdmin.Realm != targetAdmin.Realm)
            {
                reason = "admin_different_realm";
                return false;
            }
            if (provinces.ProvinceAt(sourceAdmin.Tile) == provinceId)
            {
                reason = "admin_cannot_reassign_seat_province";
                return false;
            }
            if (sourceAdmin.HasOccupiedZones() || targetAdmin.HasOccupiedZones())
            {
                reason = "admin_under_occupation";
                return false;
            }

            if (ReservedSlots(sourceAdmin)>0 || ReservedSlots(targetAdmin)>0 ||
                PioneerLand.PendingProvince(world,provinceId,-1))
            {
                reason="admin_seat_protected";
                return false;
            }
            if (CivilSeatInProvince(world, sourceAdmin, provinceId) != null && SlotsUsed(targetAdmin) >= DependencyLimit)
            {
                reason = "settlement_capital_full";
                return false;
            }
            var tiles = provinces.TilesOf(provinceId);
            int sourceTotalBefore = Math.Max(1, sourceAdmin.Tiles.Count);
            double movePop = Math.Min(Math.Max(0d, sourceAdmin.Population - 50d),
                sourceAdmin.Population * ((double)tiles.Count / sourceTotalBefore) * 0.65);

            var movingSet = new HashSet<int>(tiles);
            sourceAdmin.Tiles.RemoveAll(t => movingSet.Contains(t));
            int insertAt = targetAdmin.Tiles.Count;
            for (int i = 0; i < tiles.Count; i++)
            {
                int t = tiles[i];
                world.TileCity[t] = targetAdmin.Id;
                targetAdmin.Tiles.Add(t);
            }
            targetAdmin.Tiles.Sort(insertAt, targetAdmin.Tiles.Count - insertAt, Comparer<int>.Default);

            TransferPopulation(sourceAdmin,targetAdmin,(int)Math.Round(movePop));
            MoveNeighborhoods(sourceAdmin,targetAdmin);
            DistrictTitles.ProvinceJoined(targetAdmin,provinceId);

            world.TerritoryRevision++;
            world.Map.MarkProvinceOwnershipEdited();
            RuralSettlementSystem.Touch();
            CityDistricts.Reset();
            return true;
        }

        /// <summary>
        /// Designates any dry settleable site/settlement inside an administrative province as its new
        /// capital seat (首府). The old capital remains standing on the map as a physical subordinate
        /// settlement (with its name and stage preserved), and any existing settlement at the new seat
        /// is seamlessly elevated into the capital seat.
        /// </summary>
        public static bool DesignateProvinceCapital(EmpireWorld world, City adminProvince, int newSeatTile, out string reason)
        {
            reason = null;
            if (world?.Map == null || world!=EmpireWorld.Current || adminProvince?.World!=world ||
                !adminProvince.Alive || adminProvince.Realm?.Alive!=true)
            {
                reason = "admin_invalid_city";
                return false;
            }
            if (adminProvince.HasOccupiedZones())
            {
                reason = "admin_under_occupation";
                return false;
            }
            if(ProtectionMonths(adminProvince)>0 || ReservedSlots(adminProvince)>0)
            {
                reason="admin_seat_protected";
                return false;
            }
            if ((uint)newSeatTile >= (uint)world.Map.Count || world.TileCity[newSeatTile] != adminProvince.Id ||
                world.Map.Water[newSeatTile] != WaterKind.Land || !world.Settleable(newSeatTile))
            {
                reason = "admin_invalid_seat_tile";
                return false;
            }
            if (newSeatTile == adminProvince.Tile)
            {
                reason = "admin_already_capital";
                return false;
            }

            var map = world.Map;
            int oldTile = adminProvince.Tile;
            string oldName = adminProvince.Name;
            int newX = newSeatTile % map.Width, newY = newSeatTile / map.Width;
            int oldX = oldTile % map.Width, oldY = oldTile / map.Width;

            // If a standing settlement already exists at the chosen site, inherit its name & elevate it.
            var existingAtNew = RuralSettlementSystem.At(newX, newY);
            bool leaveTown=true;
            int idx=adminProvince.Tiles.IndexOf(newSeatTile);
            if(idx<0 || (uint)oldTile>=(uint)map.Count || world.CityAt(oldTile)!=adminProvince ||
                map.Water[oldTile]!=WaterKind.Land || RuralSettlementSystem.At(oldX,oldY)!=null ||
                existingAtNew!=null && (!CivilSeat(existingAtNew) || existingAtNew.ruined_at>=0 ||
                RuralSettlementSystem.CityOf(existingAtNew)!=adminProvince))
            {
                reason="admin_invalid_seat_tile";
                return false;
            }
            if (map.NaturalProvinces != null)
            {
                int pid = map.NaturalProvinces.ProvinceAt(newSeatTile);
                int oldPid=map.NaturalProvinces.ProvinceAt(oldTile);
                leaveTown=oldPid!=pid;
                var occupant = CivilSeatInProvince(world, adminProvince, pid);
                if (pid<=0 || oldPid<=0 || occupant!=existingAtNew ||
                    OwningAdminProvince(world,pid)!=adminProvince || OwningAdminProvince(world,oldPid)!=adminProvince ||
                    PioneerLand.PendingProvince(world,pid,-1) || PioneerLand.PendingProvince(world,oldPid,-1) ||
                    CivilSeatInProvince(world,adminProvince,oldPid)!=null || IsIncorporated(adminProvince,pid) ||
                    IsIncorporated(adminProvince,oldPid))
                {
                    reason = "admin_invalid_seat_tile";
                    return false;
                }
                if (occupant == null && leaveTown &&
                    SlotsUsed(adminProvince) >= DependencyLimit)
                {
                    reason = "settlement_capital_full";
                    return false;
                }
            }
            string promotedName = existingAtNew!=null
                ? SettlementNaming.PromoteNameForStage(existingAtNew,adminProvince,SubordinateSettlementStage.LargeCity,true,ExistingNames(world))
                : leaveTown ? Names.Place(world,newSeatTile+world.Month,Names.PeopleOf(adminProvince.Realm)) : oldName;
            var priorStage=DemotedStageForPopulation(adminProvince.Population);
            // Return paid consignments to their original keys before the city
            // id moves. Keep the old store separate from the incoming depot.
            for(int i=world.OverlandDispatches.Count-1;i>=0;i--)
            {
                var trip=world.OverlandDispatches[i];
                if(trip.FromSiteKey==adminProvince.Id || trip.ToSiteKey==adminProvince.Id ||
                    existingAtNew!=null && (trip.FromSiteKey==-existingAtNew.id || trip.ToSiteKey==-existingAtNew.id))
                    OverlandEconomyDirector.AbortForSiegeBlockade(world,trip);
            }
            var priorDepot=leaveTown ? new HarvestStockpile() : null;
            if(leaveTown)
                OverlandEconomyDirector.TransferWarehouse(FlatHarvestResources.Of(map).CityStock(adminProvince.Id),priorDepot);
            if(existingAtNew!=null) RuralSettlementSystem.Absorb(world.CellAt(newX,newY).Zone);

            // Move the administrative capital seat pointer and place newSeatTile at Tiles[0].
            adminProvince.Tile = newSeatTile;
            if (idx > 0)
            {
                adminProvince.Tiles.RemoveAt(idx);
                adminProvince.Tiles.Insert(0, newSeatTile);
            }
            if (!string.IsNullOrWhiteSpace(promotedName))
                adminProvince.Name = promotedName;

            var extra = adminProvince.GetOrCreate();
            extra.center_tile_x = newX;
            extra.center_tile_y = newY;

            if (leaveTown)
            {
                var demoted=RegisterSeat(world,adminProvince,oldX,oldY,priorStage,manual:true,supplyFromCapital:false);
                if(!string.IsNullOrWhiteSpace(oldName))RuralSettlementSystem.Rename(demoted,oldName);
                ReturnSeat(adminProvince,demoted,priorDepot);
                extra.inherit_village_port=false;
                extra.former_settlement=null;
                if(existingAtNew!=null)InheritSeat(adminProvince,adminProvince,existingAtNew);
                else { extra.plan_walls=0; extra.map_style_by_hand=false; }
            }

            RoadNetwork.ReplanCity(adminProvince);
            AdministrativeControlSystem.Refresh(adminProvince.Realm);
            world.TerritoryRevision++;
            world.Map.MarkProvinceOwnershipEdited();
            RuralSettlementSystem.Touch();
            CityDistricts.Reset();
            return true;
        }

        /// <summary>
        /// Splits a chosen set of NaturalProvinces (owned by the same realm, none currently holding
        /// another administrative province's capital seat) into a brand-new administrative province (City).
        /// Any existing settlements on those NaturalProvinces automatically belong to the new province.
        /// </summary>
        public static City SplitAdministrativeProvince(
            EmpireWorld world, IReadOnlyList<int> provinceIds, int seatTile, string newName, out string reason)
        {
            reason = null;
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || world!=EmpireWorld.Current || provinceIds == null || provinceIds.Count == 0)
            {
                reason = "admin_empty_selection";
                return null;
            }

            var uniquePids = new List<int>();
            var pidSet = new HashSet<int>();
            Realm realm = null;
            var sourceByPid = new Dictionary<int, City>();

            for (int i = 0; i < provinceIds.Count; i++)
            {
                int pid = provinceIds[i];
                if (pid <= 0 || !pidSet.Add(pid)) continue;
                var owner = OwningAdminProvince(world, pid);
                if (owner == null || !owner.Alive || owner.Realm == null || !owner.Realm.Alive)
                {
                    reason = "admin_province_unowned";
                    return null;
                }
                if (realm == null) realm = owner.Realm;
                else if (realm != owner.Realm)
                {
                    reason = "admin_different_realm";
                    return null;
                }
                if (provinces.ProvinceAt(owner.Tile) == pid)
                {
                    reason = "admin_cannot_steal_seat_province";
                    return null;
                }
                if (owner.HasOccupiedZones())
                {
                    reason = "admin_under_occupation";
                    return null;
                }
                if(ReservedSlots(owner)>0 || PioneerLand.PendingProvince(world,pid,-1))
                {
                    reason="admin_seat_protected";
                    return null;
                }
                uniquePids.Add(pid);
                sourceByPid[pid] = owner;
            }
            if (uniquePids.Count == 0 || realm == null)
            {
                reason = "admin_empty_selection";
                return null;
            }

            if (seatTile < 0) seatTile = PotentialSeatOfProvince(world, uniquePids[0]);
            if ((uint)seatTile >= (uint)world.Map.Count || !world.Settleable(seatTile) ||
                !pidSet.Contains(provinces.ProvinceAt(seatTile)))
            {
                reason = "admin_invalid_seat_tile";
                return null;
            }

            var map = world.Map;
            int sx = seatTile % map.Width, sy = seatTile / map.Width;
            var promoted = RuralSettlementSystem.At(sx, sy);
            int incoming = 0;
            foreach (int pid in uniquePids)
            {
                var resident = CivilSeatInProvince(world, sourceByPid[pid], pid);
                if (resident == null) continue;
                if (pid != provinces.ProvinceAt(seatTile)) incoming++;
                else if (resident != promoted || resident.ruined_at >= 0)
                {
                    reason = "settlement_province_already_has_seat";
                    return null;
                }
            }
            if (incoming > DependencyLimit || promoted?.fort == true)
            {
                reason = incoming > DependencyLimit ? "settlement_capital_full" : "admin_invalid_seat_tile";
                return null;
            }
            int seatPid = provinces.ProvinceAt(seatTile);
            City parent = sourceByPid[seatPid];
            // Check the founding rules before releasing a single tile. A
            // reservation, occupation or late terrain edit leaves both books intact.
            if (!WorldOps.CanFoundAt(world,seatTile,parent))
            {
                reason="admin_invalid_seat_tile";
                return null;
            }
            string resolvedName = !string.IsNullOrWhiteSpace(newName) ? newName : null;
            if (promoted!=null && string.IsNullOrWhiteSpace(resolvedName))
                resolvedName=SettlementNaming.PromoteNameForStage(promoted,parent,SubordinateSettlementStage.LargeCity,true,
                    ExistingNames(world));
            if (string.IsNullOrWhiteSpace(resolvedName))
                resolvedName=Names.Place(world,seatTile+world.Month,Names.PeopleOf(realm));
            // Measure all shares while the old districts and population weights
            // still exist. Migrants have already left the parent's census.
            var shares=new Dictionary<City,int>();
            foreach(int pid in uniquePids)
            {
                var owner=sourceByPid[pid];
                shares.TryGetValue(owner,out int current);
                var resident=CivilSeatInProvince(world,owner,pid);
                int count=resident!=null ? Math.Max(0,
                    OverlandEconomyDirector.GetSuburbanPopulation(world,resident,owner)-resident.settled_migrants) :
                    (int)Math.Round(owner.Population*provinces.TilesOf(pid).Count/Math.Max(1,owner.Tiles.Count)*.65);
                shares[owner]=Math.Min(Math.Max(0,(int)owner.Population-50),current+count);
            }
            foreach(int pid in uniquePids)
            {
                var src=sourceByPid[pid];
                var tiles=provinces.TilesOf(pid);
                var set=new HashSet<int>(tiles);
                src.Tiles.RemoveAll(t=>set.Contains(t));
                for(int k=0;k<tiles.Count;k++)world.TileCity[tiles[k]]=-1;
            }
            var created=WorldOps.FoundCity(world,seatTile,realm,resolvedName,0,promotedFrom:promoted!=null?parent.Id:-1);
            created.SetCulture(parent.Culture ?? realm.Culture);
            created.SetReligion(parent.Religion ?? realm.Religion);
            // A district split is not a cultural conquest. Register its local
            // name before culture initialization can roll a new one. Future
            // changes of culture may still translate and restore it normally.
            string localCulture=CultureService.GetMainCulture(parent,initialize:false);
            CultureService.RecordCityCulturalName(created,localCulture,resolvedName);
            CultureService.SetCityMainCulture(created,localCulture);
            foreach(var share in shares) TransferPopulation(share.Key,created,share.Value);
            if(promoted!=null)
            {
                InheritSeat(parent,created,promoted);
                // Now that the destination owns the zone, migrations and
                // the nine stockpiles settle into the new capital only.
                RuralSettlementSystem.Absorb(world.CellAt(sx,sy).Zone);
            }
            foreach (int pid in uniquePids)
            {
                if (pid == seatPid) continue;
                var tiles = provinces.TilesOf(pid);
                int insertAt = created.Tiles.Count;
                for (int k = 0; k < tiles.Count; k++)
                {
                    int t = tiles[k];
                    if (world.TileCity[t] >= 0) continue;
                    world.TileCity[t] = created.Id;
                    created.Tiles.Add(t);
                }
                created.Tiles.Sort(insertAt, created.Tiles.Count - insertAt, Comparer<int>.Default);
            }
            foreach(var source in shares.Keys) MoveNeighborhoods(source,created);

            world.TerritoryRevision++;
            world.Map.MarkProvinceOwnershipEdited();
            RuralSettlementSystem.Touch();
            CityDistricts.Reset();
            return created;
        }

        /// <summary>
        /// Merges an administrative province (<paramref name="absorbed"/>) into another administrative
        /// province (<paramref name="target"/>) of the same realm. The absorbed capital stays standing
        /// physically as a subordinate settlement, and all of its NaturalProvinces & settlements transfer
        /// seamlessly into <paramref name="target"/>.
        /// </summary>
        public static bool MergeAdministrativeProvinces(EmpireWorld world, City absorbed, City target, out string reason)
        {
            reason = null;
            if (world?.Map == null || world!=EmpireWorld.Current || absorbed?.World!=world || target?.World!=world || absorbed == target ||
                !absorbed.Alive || !target.Alive || absorbed.Realm == null || absorbed.Realm != target.Realm)
            {
                reason = "admin_invalid_merge";
                return false;
            }
            if (absorbed.HasOccupiedZones() || target.HasOccupiedZones())
            {
                reason = "admin_under_occupation";
                return false;
            }

            if (ProtectionMonths(absorbed)>0 || ReservedSlots(absorbed)>0 || ReservedSlots(target)>0)
            {
                reason="admin_seat_protected";
                return false;
            }
            if (world.Map.NaturalProvinces != null && SlotsUsed(absorbed) + SlotsUsed(target) + 1 > DependencyLimit)
            {
                reason = "settlement_capital_full";
                return false;
            }
            var realm = target.Realm;
            var map = world.Map;
            int oldSeatTile = absorbed.Tile;
            string oldSeatName = absorbed.Name;
            int oldPid=(uint)oldSeatTile<(uint)map.Count ? map.NaturalProvinces?.ProvinceAt(oldSeatTile)??0 : 0;
            if ((uint)oldSeatTile>=(uint)map.Count || map.Water[oldSeatTile]!=WaterKind.Land ||
                RuralSettlementSystem.At(oldSeatTile%map.Width,oldSeatTile/map.Width)!=null ||
                map.NaturalProvinces!=null && (oldPid<=0 || oldPid==map.NaturalProvinces.ProvinceAt(target.Tile) ||
                CivilSeatInProvince(world,absorbed,oldPid)!=null || IsIncorporated(absorbed,oldPid) ||
                OwningAdminProvince(world,oldPid)!=absorbed || world.Pioneers.Any(p=>map.NaturalProvinces.ProvinceAt(p.DestinationTile)==oldPid)))
            {
                reason="admin_invalid_seat_tile";
                return false;
            }
            // Outstanding carts belong to the old warehouse IDs. Settle
            // them before transferring the former seat and its inhabitants.
            for(int i=world.OverlandDispatches.Count-1;i>=0;i--)
            {
                var trip=world.OverlandDispatches[i];
                if(trip.FromCityId==absorbed.Id || trip.ToCityId==absorbed.Id)
                    OverlandEconomyDirector.AbortForSiegeBlockade(world,trip);
            }
            double oldPop = absorbed.Population;

            // Transfer every tile (all NaturalProvinces + any subordinate settlements) into target.
            int insertAt = target.Tiles.Count;
            for (int i = 0; i < absorbed.Tiles.Count; i++)
            {
                int t = absorbed.Tiles[i];
                world.TileCity[t] = target.Id;
                target.Tiles.Add(t);
            }
            target.Tiles.Sort(insertAt, target.Tiles.Count - insertAt, Comparer<int>.Default);
            absorbed.Tiles.Clear();

            // Merge population, residents, and realm capital pointer if needed.
            PopulationBridge.Reunite(absorbed,target);
            MoveNeighborhoods(absorbed,target);
            for (int i = 0; i < world.People.Count; i++)
                if (world.People[i].City == absorbed) world.People[i].City = target;
            if (realm.Capital == absorbed)
            {
                target.PreserveFoundations();
                realm.Capital = target;
            }

            // Retire the old administrative container without erasing its physical settlement.
            absorbed.EndedMonth = world.Month;
            realm.Cities.Remove(absorbed);
            absorbed.Realm = null;
            absorbed.Leader = null;

            // Preserve the absorbed capital physically on the map as a standing settlement under target!
            int ox = oldSeatTile % map.Width, oy = oldSeatTile / map.Width;
            if (RuralSettlementSystem.At(ox, oy) == null && world.TileCity[oldSeatTile] == target.Id)
            {
                var demotedStage = DemotedStageForPopulation(oldPop);
                var demoted = FoundSubordinateInCapital(world, target, oldSeatTile, out _, demotedStage,
                    manual:true,supplyFromCapital:false);
                if(demoted!=null)
                {
                    if(!string.IsNullOrWhiteSpace(oldSeatName))RuralSettlementSystem.Rename(demoted,oldSeatName);
                    ReturnSeat(absorbed,demoted);
                }
            }

            world.TerritoryRevision++;
            world.Map.MarkProvinceOwnershipEdited();
            RuralSettlementSystem.Touch();
            CityDistricts.Reset();
            return true;
        }
    }
}
