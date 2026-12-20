using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum OverlandDispatchKind : byte
    {
        InterCityCaravan = 0,     // 城际商队跑商（盈余换缺口，真实扣货交割）
        VillageToCitySupply = 1,  // 村庄进城售货与采买置换
        CityProcurement = 2,      // 紧缺物资进城采买
        PopulationMigration = 3,  // 城际人口迁移 / 移居行旅（单程落户，真实人口增减）
        SuburbanMigration = 4,    // 城市人口向郊区村庄外迁（郊区化，真实扣城增村并推动升级卫星镇）
        ReconstructionAid = 5    // 民用重建物资，单向交付，不在灾区回购
    }

    public enum OverlandCargoType : byte
    {
        None = 0,
        Grain = 1,
        Wood = 2,
        Meat = 3,
        Fruit = 4,
        Pelts = 5, Fish = 6, Stone = 7, Gold = 8, Iron = 9
    }

    public enum OverlandPhase : byte
    {
        Outbound = 0,
        Returning = 1,
        Completed = 2
    }

    public struct OverlandCargoBundle
    {
        public int Grain, Fruit, Wood, Meat, Pelts, Fish, Stone, Gold, Iron;

        public bool IsEmpty => Grain <= 0 && Fruit <= 0 && Wood <= 0 && Meat <= 0 && Pelts <= 0 &&
                               Fish <= 0 && Stone <= 0 && Gold <= 0 && Iron <= 0;
        public int TotalUnits => (int)Math.Min(int.MaxValue, (long)Math.Max(0, Grain) + Math.Max(0, Fruit) +
            Math.Max(0, Wood) + Math.Max(0, Meat) + Math.Max(0, Pelts) + Math.Max(0, Fish) +
            Math.Max(0, Stone) + Math.Max(0, Gold) + Math.Max(0, Iron));

        public int Get(OverlandCargoType kind) => kind switch
        {
            OverlandCargoType.Grain => Grain,
            OverlandCargoType.Wood => Wood,
            OverlandCargoType.Meat => Meat,
            OverlandCargoType.Fruit => Fruit,
            OverlandCargoType.Pelts => Pelts,
            OverlandCargoType.Fish => Fish,
            OverlandCargoType.Stone => Stone,
            OverlandCargoType.Gold => Gold,
            OverlandCargoType.Iron => Iron,
            _ => 0
        };

        public void Add(OverlandCargoType kind, int amount)
        {
            if (amount <= 0) return;
            switch (kind)
            {
                case OverlandCargoType.Grain: Grain += amount; break;
                case OverlandCargoType.Wood: Wood += amount; break;
                case OverlandCargoType.Meat: Meat += amount; break;
                case OverlandCargoType.Fruit: Fruit += amount; break;
                case OverlandCargoType.Pelts: Pelts += amount; break;
                case OverlandCargoType.Fish: Fish += amount; break;
                case OverlandCargoType.Stone: Stone += amount; break;
                case OverlandCargoType.Gold: Gold += amount; break;
                case OverlandCargoType.Iron: Iron += amount; break;
            }
        }

        public string Summary()
        {
            var parts = new List<string>(3);
            if (Grain > 0) parts.Add($"谷物 {Grain}");
            if (Wood > 0) parts.Add($"木材 {Wood}");
            if (Meat > 0) parts.Add($"肉食 {Meat}");
            if (Fruit > 0) parts.Add($"果实 {Fruit}");
            if (Pelts > 0) parts.Add($"兽皮 {Pelts}");
            if (Fish > 0) parts.Add($"渔获 {Fish}");
            if (Stone > 0) parts.Add($"石料 {Stone}");
            if (Gold > 0) parts.Add($"金矿 {Gold}");
            if (Iron > 0) parts.Add($"铁矿 {Iron}");
            return parts.Count > 0 ? string.Join("·", parts) : "银钱采买";
        }

        public static string NameOf(OverlandCargoType kind) => kind switch
        {
            OverlandCargoType.Grain => "谷物",
            OverlandCargoType.Wood => "木材",
            OverlandCargoType.Meat => "肉食",
            OverlandCargoType.Fruit => "果实",
            OverlandCargoType.Pelts => "兽皮",
            OverlandCargoType.Fish => "渔获",
            OverlandCargoType.Stone => "石料",
            OverlandCargoType.Gold => "金矿",
            OverlandCargoType.Iron => "铁矿",
            _ => "物资"
        };
    }

    /// <summary>
    /// Genuine demand-driven overland party (Trade Caravan / Village Supply / Procurement / Population Migration).
    /// Never loops as fake ping-pong animation: departs ONLY on real economic or demographic demand, deducts real
    /// stock/population on departure, settles real resource/population transfers on arrival, and retires when finished.
    /// </summary>
    public sealed partial class OverlandDispatch
    {
        internal object Book;
        public long Id;
        public OverlandDispatchKind Kind;
        public OverlandPhase Phase = OverlandPhase.Outbound;
        public bool UsesWagon;
        public bool ForwardOnLink = true; // true = A->B on link, false = B->A

        public int FromSiteKey, ToSiteKey;
        public int FromStockCityId, ToStockCityId;
        public int FromCityId = -1, ToCityId = -1;
        public string FromName = "", ToName = "";
        public string RealmName = "", CultureFamily = "Huaxia";
        public string LeaderName = "";
        public int PartySize = 6;

        public OverlandCargoBundle OutboundCargo;
        public OverlandCargoBundle ReturnCargo;
        public int CargoRealmId = -1;
        public OverlandCargoType DesiredBuyType = OverlandCargoType.None;
        public int DesiredBuyAmount;
        public int MigrantsCount;
        public string DemandReason = "";

        /// <summary>0..1 along the dispatch's own leg (Outbound: 0->1 from origin to dest; Returning: 1->0 back home).</summary>
        public float Progress;
        public float TravelDurationSeconds = 26f;
        public float RoadSpeedMultiplier = 1f;
        public bool DestinationSettled;
        public bool HomeSettled;

        public float LinkProgress => ForwardOnLink ? RoadProgress : (1f - RoadProgress);
        public bool IsFinished => Phase == OverlandPhase.Completed;

        public string KindTitle() => Kind switch
        {
            OverlandDispatchKind.InterCityCaravan => "商队",
            OverlandDispatchKind.VillageToCitySupply => "乡货采买",
            OverlandDispatchKind.CityProcurement => "进城采买",
            OverlandDispatchKind.PopulationMigration => "迁徙行旅",
            OverlandDispatchKind.SuburbanMigration => "郊区外迁",
            OverlandDispatchKind.ReconstructionAid => "重建援运",
            _ => "行旅"
        };


    }

    /// <summary>
    /// Worker-built terrain-aware road construction project:
    ///   - Progressively extends from 0 -> 1 as road workers physically work at the advancing roadhead;
    ///   - Speed depends on local elevation delta (fast on flat plains, slower in hills, arduous across mountain passes);
    ///   - Stamps real Structure.Road tiles onto WorldData behind the workers as segments complete.
    /// </summary>
    public sealed class RoadConstructionProject
    {
        public int ProjectId;
        public int FromSiteKey, ToSiteKey;
        public string FromName = "", ToName = "";
        public string RealmName = "", CultureFamily = "Huaxia";
        public int[] Tiles = Array.Empty<int>();
        public int WorkerCount = 6;
        public float Progress; // 0..1
        public bool Completed;
        public bool UsesMountainPass;
        public int MountainSegmentCount;
        public int StampedTilesCount;
        public string CurrentTerrainWork = "平原铺路";

        public static RoadConstructionProject Create(
            int id, WorldData world, int fromKey, int toKey,
            string fromName, string toName, string realmName, string family, int[] tiles, bool startAlreadyBuilt = false)
        {
            int mtCount = 0;
            int alreadyRoad = 0;
            if (world != null && tiles != null && tiles.Length >= 2)
            {
                for (int i = 0; i < tiles.Length; i++)
                {
                    if ((uint)tiles[i] < (uint)world.Count &&
                        (world.Buildings[tiles[i]] == Structure.Road || world.Buildings[tiles[i]] == Structure.Bridge))
                        alreadyRoad++;
                    if (i > 0 && SettlementGround.IsMountainRoadSegment(world, tiles[i - 1], tiles[i]))
                        mtCount++;
                }
            }
            bool preBuilt = startAlreadyBuilt || (tiles != null && tiles.Length >= 2 && alreadyRoad >= tiles.Length - 1);
            var proj = new RoadConstructionProject
            {
                ProjectId = id,
                FromSiteKey = fromKey,
                ToSiteKey = toKey,
                FromName = fromName ?? "",
                ToName = toName ?? "",
                RealmName = realmName ?? "",
                CultureFamily = string.IsNullOrEmpty(family) ? "Huaxia" : family,
                Tiles = tiles ?? Array.Empty<int>(),
                WorkerCount = mtCount > 0 ? 9 : 6,
                Progress = preBuilt ? 1f : 0.05f,
                Completed = preBuilt,
                UsesMountainPass = mtCount > 0,
                MountainSegmentCount = mtCount,
                StampedTilesCount = alreadyRoad
            };
            proj.UpdateTerrainWorkLabel(world);
            return proj;
        }

        public void Tick(WorldData world, float dt, bool stampWorldRoad = true)
        {
            if (Completed || dt <= 0f || Tiles == null || Tiles.Length < 2) return;
            int segCount = Tiles.Length - 1;
            int curSeg = Math.Max(0, Math.Min(segCount - 1, (int)(Progress * segCount)));
            int a = Tiles[curSeg], b = Tiles[curSeg + 1];

            float terrainSpeed = SettlementGround.RoadBuildSpeedFactor(world, a, b);
            CurrentTerrainWork = SettlementGround.RoadTerrainWorkLabel(world, a, b);

            // Base speed: ~18 seconds for a 6-tile flat road with 6 workers; mountains take ~3.8x longer!
            float tilesPerSec = (0.34f + WorkerCount * 0.028f) * terrainSpeed;
            Progress = Math.Min(1f, Progress + (tilesPerSec / Math.Max(1, segCount)) * dt);

            // Stamp finished tiles behind the workers onto WorldData.Buildings as genuine Structure.Road!
            int finishedTileIdx = Math.Min(Tiles.Length - 1, (int)Math.Floor(Progress * segCount));
            if (stampWorldRoad && world != null)
            {
                int before=StampedTilesCount;
                for (int i = 1; i <= finishedTileIdx; i++)
                {
                    int t = Tiles[i];
                    if ((uint)t < (uint)world.Count && world.Water[t] == WaterKind.Land && world.Buildings[t] == Structure.None)
                    {
                        world.Buildings[t] = Structure.Road;
                        world.TouchAppearance(t);
                        StampedTilesCount++;
                    }
                }
                // A rural road may have been discovered from either end. Stamp
                // its village stop only on completion, also after rounding to 100%.
                if (Progress >= .9995f)
                {
                    int stop=FromSiteKey<0 ? Tiles[0] : ToSiteKey<0 ? Tiles[Tiles.Length-1] : -1;
                    if ((uint)stop<(uint)world.Count && world.Water[stop]==WaterKind.Land && world.Buildings[stop]==Structure.None)
                    {
                        world.Buildings[stop]=Structure.Road;
                        world.TouchAppearance(stop);
                        StampedTilesCount++;
                    }
                }
                if (StampedTilesCount!=before) FlatPhysicalTrees.RoadBuilt(world);
            }

            if (Progress >= 0.9995f)
            {
                Progress = 1f;
                Completed = true;
                CurrentTerrainWork = "驿道贯通";
            }
            else
            {
                UpdateTerrainWorkLabel(world);
            }
        }

        void UpdateTerrainWorkLabel(WorldData world)
        {
            if (Completed) { CurrentTerrainWork = "驿道贯通"; return; }
            if (world == null || Tiles == null || Tiles.Length < 2) { CurrentTerrainWork = "平原铺路"; return; }
            int segCount = Tiles.Length - 1;
            int curSeg = Math.Max(0, Math.Min(segCount - 1, (int)(Progress * segCount)));
            CurrentTerrainWork = SettlementGround.RoadTerrainWorkLabel(world, Tiles[curSeg], Tiles[curSeg + 1]);
        }

        public string WorkerCaption()
        {
            int pct = (int)Math.Round(Progress * 100f);
            return $"筑路工队 · {WorkerCount}人\n{CurrentTerrainWork} {pct}% · {FromName}→{ToName}";
        }
    }

    /// <summary>
    /// Pure C# Terrain-Aware Road A* Planner (mirrors TownAstarNavigation.BuildRoadGraph costs so CPU tests and
    /// Unity world-map road construction follow the exact same flat-first, mountain-bypass-unless-forced math!).
    /// </summary>
    public static class OverlandRoadPlanner
    {
        public static bool TryFindPath(WorldData world, int start, int goal, int maxRadius, out int[] tiles)
        {
            tiles = Array.Empty<int>();
            if (world == null || (uint)start >= (uint)world.Count || (uint)goal >= (uint)world.Count) return false;
            if (!SettlementGround.RoadTile(world, start) || !SettlementGround.RoadTile(world, goal)) return false;
            if (start == goal) { tiles = new[] { start }; return true; }

            var gScore = new Dictionary<int, double> { [start] = 0.0 };
            var cameFrom = new Dictionary<int, int>();
            var closed = new HashSet<int>();
            var open = new List<(int tile, double f)>(128) { (start, Heuristic(world, start, goal)) };
            int maxVisits = Math.Max(1024, maxRadius * maxRadius * 8);
            int visits = 0;

            while (open.Count > 0 && visits++ < maxVisits)
            {
                int bestIdx = 0;
                double bestF = open[0].f;
                for (int i = 1; i < open.Count; i++)
                    if (open[i].f < bestF) { bestF = open[i].f; bestIdx = i; }
                int cur = open[bestIdx].tile;
                open.RemoveAt(bestIdx);
                if (!closed.Add(cur)) continue;

                if (cur == goal)
                {
                    var rev = new List<int>();
                    int step = goal;
                    rev.Add(step);
                    while (cameFrom.TryGetValue(step, out int prev))
                    {
                        rev.Add(prev);
                        step = prev;
                    }
                    rev.Reverse();
                    tiles = SettlementGround.StraightenRoad(world, rev.ToArray());
                    return true;
                }

                double curG = gScore[cur];
                for (int edge = 0; edge < 4; edge++)
                {
                    int nb = world.SphereNeighbor(cur, edge);
                    if (nb < 0 || closed.Contains(nb)) continue;
                    if (Heuristic(world, nb, start) > maxRadius && Heuristic(world, nb, goal) > maxRadius) continue;
                    if (!SettlementGround.RoadTile(world, nb)) continue;
                    if (!SettlementGround.RoadEdge(world, cur, nb)) continue;

                    double terrainMul = SettlementGround.RoadTerrainCost(world, cur, nb);
                    bool existing = (world.Buildings[cur] == Structure.Road || world.Buildings[cur] == Structure.Bridge) &&
                                    (world.Buildings[nb] == Structure.Road || world.Buildings[nb] == Structure.Bridge);
                    double stepCost = (existing ? 0.78 : 1.25) * terrainMul;
                    double tentative = curG + stepCost;

                    if (!gScore.TryGetValue(nb, out double prevG) || tentative < prevG)
                    {
                        gScore[nb] = tentative;
                        cameFrom[nb] = cur;
                        open.Add((nb, tentative + Heuristic(world, nb, goal) * 0.78));
                    }
                }
            }
            return false;
        }

        static double Heuristic(WorldData w, int a, int b)
        {
            int ax = a % w.Width, ay = a / w.Width;
            int bx = b % w.Width, by = b / w.Width;
            int dx = Math.Abs(ax - bx);
            if (dx > w.Width / 2) dx = w.Width - dx;
            int dy = Math.Abs(ay - by);
            return dx + dy;
        }
    }

    /// <summary>
    /// Demand-driven Economy & Migration Dispatch Evaluator:
    /// Evaluates real HarvestStockpile surpluses/deficits and City population/food pressures to decide whether a
    /// caravan, village supplier, procurement party, or migrant group genuinely needs to depart.
    /// Zero demand => zero dispatches (never spawns fake animation loops!).
    /// </summary>
    public static partial class OverlandEconomyDirector
    {
        public static int GetSuburbanPopulation(EmpireWorld world, RuralSettlement rural, City parentCity)
        {
            if(!ProvincialEconomy.Active(world,rural) || parentCity?.World!=world ||
                RuralSettlementSystem.CityOf(rural)!=parentCity)return 0;
            double basePop=RuralSettlementSystem.PeopleOf(rural,parentCity);
            // EmpireRunner seeds head counts before its first monthly census.
            // Until that census, quote the same six-share urban denominator
            // with the existing head count. Never mint an extra population.
            if(basePop<1 && world.Month==0 && parentCity.Population>0 && CityPopulationSystem.Get(parentCity)?.groups?.Count==0)
            {
                var (living,ruined)=RuralSettlementSystem.Weights(parentCity);
                basePop=parentCity.Population*RuralSettlementSystem.Weight(rural)/(6+living+ruined);
            }
            return (int)Math.Clamp(Math.Round(basePop)+Math.Max(0,rural.settled_migrants),0,int.MaxValue);
        }

        public static int GetSuburbanMigrantsOf(EmpireWorld world, int ruralId) =>
            world!=null && ReferenceEquals(world,EmpireWorld.Current) ?
            Math.Max(0,RuralSettlementSystem.ById(ruralId)?.settled_migrants ?? 0) : 0;

        public static int GetCitySuburbanOutMigrants(EmpireWorld world, int cityId)
        {
            if(world==null || !ReferenceEquals(world,EmpireWorld.Current))return 0;
            var city=world.CityByKey(cityId);
            if(city==null)return 0;
            long total=0;
            foreach(var rural in RuralSettlementSystem.InCityShared(city))
                if(!rural.cleared && RuralSettlementSystem.CityOf(rural)==city)total+=Math.Max(0,rural.settled_migrants);
            return (int)Math.Min(total,int.MaxValue);
        }

        static void CreditSuburbanMigrants(EmpireWorld world, int parentCityId, int ruralId, int count)
        {
            if(ruralId<=0 || count<=0)return;
            var source=world.CityByKey(parentCityId);
            var rural=RuralSettlementSystem.ById(ruralId);
            if(source==null || !ProvincialEconomy.Active(world,rural) || RuralSettlementSystem.CityOf(rural)!=source ||
                rural.settled_migrants>int.MaxValue-count)
            {
                if(source!=null)source.Population+=count;
                return;
            }
            rural.settled_migrants=Math.Max(0,rural.settled_migrants)+count;
            // The permanent community, not a process-global dictionary, owns
            // the new households. Reassignment follows the settlement.
            var stage=ProvinceSettlementSystem.StageOf(rural);
            if (rural.founding_families?.Count > 0)
                ProvinceSettlementSystem.TryPromoteSubordinate(world,source,rural);
            else if(stage==SubordinateSettlementStage.Hamlet && rural.settled_migrants>=24)
                ProvinceSettlementSystem.SetStage(rural,SubordinateSettlementStage.Village);
            else if(stage==SubordinateSettlementStage.Village && rural.settled_migrants>=72)
                ProvinceSettlementSystem.SetStage(rural,SubordinateSettlementStage.Town);
            else ProvinceSettlementSystem.TryPromoteSubordinate(world,source,rural);
        }

        /// <summary>
        /// Conserves both tracked suburban migrants and stockpiled goods when a growing metropolis annexes a nearby village.
        /// </summary>
        public static int AbsorbVillageIntoCity(EmpireWorld world, City city, RuralSettlement rural)
        {
            if (world == null || city?.World != world || !city.Alive || rural == null ||
                !ReferenceEquals(world,EmpireWorld.Current) || RuralSettlementSystem.ById(rural.id)!=rural) return 0;
            // Settle outstanding consignments against the original two stores
            // before removing a village. Otherwise a return cart can unload
            // into a retired stock key or create migrants after annexation.
            for(int i=world.OverlandDispatches.Count-1;i>=0;i--)
            {
                var trip=world.OverlandDispatches[i];
                if(trip.FromSiteKey==-rural.id || trip.ToSiteKey==-rural.id)AbortForSiegeBlockade(world,trip);
            }
            int absorbed = Math.Max(0,rural.settled_migrants);
            if (absorbed>0)
            {
                PopulationParallelSystem.Discard(city);
                int rest=absorbed;
                if (rural.founding_families!=null)
                    foreach(var group in rural.founding_families)
                    {
                        int people=Math.Min(rest,(int)group.size);
                        if(people<=0)continue;
                        CityPopulationSystem.AddBackground(city,group.social_class,group.culture,group.species,group.ideology,people);
                        rest-=people;
                    }
                if(rest>0)
                    CityPopulationSystem.AddBackground(city,SocialClass.Peasant,
                        CultureService.GetMainCulture(city,initialize:false),city.GetSpecies(),IdeologyPopulationSystem.GetDominant(city),rest);
                PopulationBridge.PublishTransfer(city,absorbed);
                CityPopulationSystem.InvalidateHouseholdCaches();
            }
            rural.settled_migrants = 0;
            rural.founding_families = null;
            if (world.Map != null)
            {
                var harvest = FlatHarvestResources.Of(world.Map);
                var vStock = harvest.CityStock(StockIdForSite(-rural.id, true));
                var cStock = harvest.CityStock(StockIdForSite(city.Id, false));
                TransferWarehouse(vStock,cStock);
            }
            return absorbed;
        }

        internal static void TransferWarehouse(HarvestStockpile source,HarvestStockpile target)
        {
        if (source != null && target != null && source!=target)
        {
            target.Grain += source.Grain; source.Grain = 0;
            target.Fruit += source.Fruit; source.Fruit = 0;
            target.Wood += source.Wood; source.Wood = 0;
            target.Meat += source.Meat; source.Meat = 0;
            target.Fish += source.Fish; source.Fish = 0;
            target.Stone += source.Stone; source.Stone = 0;
            target.Gold += source.Gold; source.Gold = 0;
            target.Iron += source.Iron; source.Iron = 0;
            target.Pelts += source.Pelts; source.Pelts = 0;
        }
        }

        static readonly OverlandCargoType[] TradeOrder =
        {
            OverlandCargoType.Wood, OverlandCargoType.Grain, OverlandCargoType.Meat,
            OverlandCargoType.Fruit, OverlandCargoType.Pelts, OverlandCargoType.Fish,
            OverlandCargoType.Stone, OverlandCargoType.Gold, OverlandCargoType.Iron
        };

        public static int StockIdForSite(int siteKey, bool isVillage) =>
            isVillage ? (int.MaxValue + siteKey) : siteKey;

        internal static int ReadStock(HarvestStockpile s, OverlandCargoType kind) => s == null ? 0 : kind switch
        {
            OverlandCargoType.Grain => s.Grain,
            OverlandCargoType.Wood => s.Wood,
            OverlandCargoType.Meat => s.Meat,
            OverlandCargoType.Fruit => s.Fruit,
            OverlandCargoType.Pelts => s.Pelts,
            OverlandCargoType.Fish => s.Fish,
            OverlandCargoType.Stone => s.Stone,
            OverlandCargoType.Gold => s.Gold,
            OverlandCargoType.Iron => s.Iron,
            _ => 0
        };

        internal static int TakeStock(HarvestStockpile s, OverlandCargoType kind, int want)
        {
            if (s == null || want <= 0) return 0;
            int have = ReadStock(s, kind);
            int take = Math.Min(have, want);
            switch (kind)
            {
                case OverlandCargoType.Grain: s.Grain -= take; break;
                case OverlandCargoType.Wood: s.Wood -= take; break;
                case OverlandCargoType.Meat: s.Meat -= take; break;
                case OverlandCargoType.Fruit: s.Fruit -= take; break;
                case OverlandCargoType.Pelts: s.Pelts -= take; break;
                case OverlandCargoType.Fish: s.Fish -= take; break;
                case OverlandCargoType.Stone: s.Stone -= take; break;
                case OverlandCargoType.Gold: s.Gold -= take; break;
                case OverlandCargoType.Iron: s.Iron -= take; break;
            }
            return take;
        }

        internal static void DepositBundle(HarvestStockpile s, OverlandCargoBundle b)
        {
            if (s == null || b.IsEmpty) return;
            s.Grain += b.Grain;
            s.Fruit += b.Fruit;
            s.Wood += b.Wood;
            s.Meat += b.Meat;
            s.Pelts += b.Pelts;
            s.Fish += b.Fish;
            s.Stone += b.Stone;
            s.Gold += b.Gold;
            s.Iron += b.Iron;
        }

        // Cargo remains on its exporting realm's books until someone receives it. A capture
        // en route transfers the goods still in the warehouse, leaving the cart with its exporter.
        static void Deliver(EmpireWorld world, int stockId, int cityId, int exporter, OverlandCargoBundle cargo)
        {
            var state = FlatHarvestResources.Of(world.Map);
            DepositBundle(state.CityStock(stockId), cargo);
            var owner = world.CityByKey(cityId)?.Realm;
            if (owner == null || owner.Id == exporter || !state.Realms.TryGetValue(exporter, out var from)) return;
            var to = state.RealmStock(owner.Id);
            OverlandCargoBundle transferred = default;
            foreach (var kind in TradeOrder)
            {
                int space = int.MaxValue - ReadStock(to, kind);
                transferred.Add(kind, TakeStock(from, kind, Math.Min(cargo.Get(kind), space)));
            }
            DepositBundle(to, transferred);
        }

        static OverlandCargoBundle LoadVillageShipment(HarvestStockpile village, HarvestStockpile town,
            RuralEconomyProfile role,RuralSettlement rural,int launchTimber)
        {
            const int capacity=18;
            // Compare specialist stores per household share. A village can
            // supply a six-share capital even if its absolute stock is lower.
            double share=Math.Min(1d,ProvinceSettlementSystem.PopulationWeight(rural)/6d);
            OverlandCargoBundle load=default;
            for(int pass=0;pass<2;pass++)
            foreach(var kind in TradeOrder)
            {
                if(role.SpecializesIn(kind)!=(pass==0))continue;
                int have=ReadStock(village,kind);
                // Markets can combine smaller consignments. A way station can
                // carry back secondary goods collected along its through road.
                int minimum=kind==OverlandCargoType.Pelts ? 2 : role.Market || role.Transit ? 8 : 10;
                if(have<minimum)continue;
                int send=Math.Min(capacity-load.TotalUnits,kind==OverlandCargoType.Pelts ? 4 : 18);
                if(role.Primary==CountryTrade.None)send=Math.Min(send,have/2);
                else
                {
                    int cityBin=ReadStock(town,kind);
                    int excess=have-(pass==0 ? (int)Math.Ceiling(cityBin*share) : cityBin);
                    if(excess<(kind==OverlandCargoType.Pelts?2:4))continue;
                    int reserve=kind switch
                    {
                        OverlandCargoType.Wood=>Math.Max(6,launchTimber),
                        OverlandCargoType.Grain or OverlandCargoType.Meat or OverlandCargoType.Fish or OverlandCargoType.Fruit=>
                            Math.Max(0,12-(TotalFood(village)-have)),
                        _=>1
                    };
                    send=Math.Min(send,Math.Min(have-reserve,excess/2));
                }
                load.Add(kind,TakeStock(village,kind,send));
                if(load.TotalUnits==capacity)return load;
            }
            return load;
        }

        static int TotalFood(HarvestStockpile s) => s == null ? 0 : (int)Math.Min(int.MaxValue,(long)s.Grain + s.Fruit + s.Meat + s.Fish);

        /// <summary>
        /// True whenever a city is under active enemy attack, siege bombardment, or hostile army blockade.
        /// Used uniformly to sever ALL external civilian passages (caravans, village buyers, migrants,
        /// road construction crews, scholar journeys, and outside gatherers) until the siege lifts!
        /// </summary>
        public static bool IsCityUnderAttack(EmpireWorld world, int cityId)
        {
            if (world == null || cityId < 0 || cityId >= world.Cities.Count) return false;
            return IsCityUnderAttack(world, world.Cities[cityId]);
        }

        public static bool IsCityUnderAttack(EmpireWorld world, City city)
        {
            if (world == null || city == null || !city.Alive || city.Realm == null || !city.Realm.Alive) return false;
            if (world.LiveWars == null || world.LiveWars.Count == 0) return false;

            // 1. Direct active wall contact registered in TownWallDefense
            if (TownWallDefense.TryGetContact(city, city.Id, city.Tile, out _)) return true;

            // 2. Hostile land corps occupying, attacking, or camped right outside the city walls (<= 1-2 tiles)
            var cityCell = world.CellAt(city.Tile);
            if (cityCell != null && world.LiveRealms != null)
            {
                for (int ri = 0; ri < world.LiveRealms.Count; ri++)
                {
                    var enemy = world.LiveRealms[ri];
                    if (enemy == null || !enemy.Alive || enemy == city.Realm || !enemy.IsAtWarWith(city.Realm)) continue;
                    var corpsList = CorpsSystem.Of(enemy);
                    if (corpsList == null) continue;
                    for (int ci = 0; ci < corpsList.Count; ci++)
                    {
                        var c = corpsList[ci];
                        if (c == null || c.strength < 1f || c.embarked) continue;
                        if (c.zone_id == city.Tile) return true;
                        var atCell = world.CellAt(c.zone_id);
                        if (atCell == null) continue;
                        float dist = CorpsSystem.ZoneDistance(atCell, cityCell);
                        if (dist <= 1.01f) return true;
                        if (dist <= 2.01f && c.task == "attack" && (c.target_zone_id == city.Tile || c.sector_city_id == city.Id))
                            return true;
                    }
                }
            }

            // 3. Recent enemy siege artillery volley recorded against this city's walls
            if (TownWallDefense.TryGetLastVolley(city, city.Id, city.Tile, out var volley) && volley.Month >= world.Month - 1)
            {
                var attacker = world.RealmByKey(volley.RealmId);
                if (attacker != null && attacker.Alive && attacker != city.Realm && attacker.IsAtWarWith(city.Realm))
                    return true;
            }
            return false;
        }

        // Check membership only when funds, cargo or people change hands.
        // An ordinary movement sample compares just the two book references.
        static bool CanSettle(EmpireWorld world,OverlandDispatch d) =>
            world?.DispatchReady==true && ReferenceEquals(d.Book,world.DispatchBook) &&
            world.OverlandDispatches.Contains(d);

        /// <summary>
        /// Immediately cancels an in-transit overland dispatch whose route touches a besieged city,
        /// safely returning carried cargo or migrants to origin so total resources & population stay conserved.
        /// </summary>
        public static void AbortForSiegeBlockade(EmpireWorld world, OverlandDispatch d)
        {
            if (d == null || d.IsFinished || !CanSettle(world,d)) return;
            if(d.CaptainId>=0 && !world.Lives.CheckCaptain(d))return;
            if (world.Map != null)
            {
                if (!d.OutboundCargo.IsEmpty && !d.DestinationSettled)
                {
                    if(d.Kind==OverlandDispatchKind.ReconstructionAid)RefundAid(world,d);
                    else Deliver(world, d.FromStockCityId, d.FromCityId, d.CargoRealmId, d.OutboundCargo);
                    d.OutboundCargo = default;
                }
                if (!d.ReturnCargo.IsEmpty && !d.HomeSettled)
                {
                    Deliver(world, d.ToStockCityId, d.ToCityId, d.CargoRealmId, d.ReturnCargo);
                    d.ReturnCargo = default;
                }
                if ((d.Kind == OverlandDispatchKind.PopulationMigration || d.Kind == OverlandDispatchKind.SuburbanMigration)
                    && !d.DestinationSettled && d.MigrantsCount > 0)
                {
                    if (d.FromCityId >= 0 && d.FromCityId < world.Cities.Count && world.Cities[d.FromCityId].Alive)
                        world.Cities[d.FromCityId].Population += d.MigrantsCount;
                    d.DestinationSettled = true;
                }
            }
            d.HomeSettled = true;
            d.Phase = OverlandPhase.Completed;
            world.Lives.EndFreight(d);
            world.OverlandDispatches.Remove(d);
        }

        /// <summary>
        /// Evaluates real economic & demographic demand between Site A and Site B.
        /// Returns null when there is NO genuine surplus, deficit, procurement, or migration need,
        /// OR when either endpoint city is under active siege/attack (external passages severed!).
        /// </summary>
        public static OverlandDispatch TryCreateDemandDispatch(
            EmpireWorld world,
            int keyA, bool villageA, string nameA, int cityIdA, string realmA, string familyA,
            int keyB, bool villageB, string nameB, int cityIdB, string realmB, string familyB,
            float travelSeconds, bool freightOnly = false)
        {
            var trip = CreateDemandDispatch(world, keyA, villageA, nameA, cityIdA, realmA, familyA,
                keyB, villageB, nameB, cityIdB, realmB, familyB, travelSeconds, freightOnly);
            return BookDispatch(world,trip);
        }

        static OverlandDispatch BookDispatch(EmpireWorld world,OverlandDispatch trip)
        {
            if (trip != null)
            {
                trip.Id = world.TakeRecordId();
                world.Lives.Staff(trip);
                world.RegisterDispatch(trip);
            }
            return trip;
        }

        static OverlandDispatch CreateDemandDispatch(
            EmpireWorld world,
            int keyA, bool villageA, string nameA, int cityIdA, string realmA, string familyA,
            int keyB, bool villageB, string nameB, int cityIdB, string realmB, string familyB,
            float travelSeconds, bool freightOnly)
        {
            if (world?.DispatchReady!=true || keyA==keyB || keyA==int.MinValue || keyB==int.MinValue ||
                villageA!=(keyA<0) || villageB!=(keyB<0) ||
                villageA && villageB || !FMath.Finite(travelSeconds) || travelSeconds<=0) return null;

            City cA = cityIdA >= 0 && cityIdA < world.Cities.Count && world.Cities[cityIdA].Alive ? world.Cities[cityIdA] : null;
            City cB = cityIdB >= 0 && cityIdB < world.Cities.Count && world.Cities[cityIdB].Alive ? world.Cities[cityIdB] : null;

            if (!villageA && (cA==null || cA.Id!=keyA) || !villageB && (cB==null || cB.Id!=keyB))return null;
            RuralSettlement ruralRec=null;
            if (villageA || villageB)
            {
                int id=villageA ? -keyA : -keyB;
                City parent=villageA ? cB : cA;
                int owner=villageA ? cityIdA : cityIdB;
                if (ReferenceEquals(world,EmpireWorld.Current))ruralRec=RuralSettlementSystem.ById(id);
                // A legacy standalone village can have a stock key and no city
                // record. Real subordinate seats must use their current owner.
                if (owner>=0 && (ruralRec==null || parent.Id!=owner) || ruralRec!=null &&
                    (!ProvincialEconomy.Active(world,ruralRec) || RuralSettlementSystem.CityOf(ruralRec)!=parent))return null;
            }

            // Blockade: when EITHER city (or a satellite village's parent city) is under attack/siege, sever ALL external traffic!
            if (IsCityUnderAttack(world, cA) || IsCityUnderAttack(world, cB))
                return null;

            // Never send peaceful trade/migrants directly across active war enemies!
            if (cA?.Realm != null && cB?.Realm != null && cA.Realm != cB.Realm && cA.Realm.IsAtWarWith(cB.Realm))
                return null;

            var harvest = FlatHarvestResources.Of(world.Map);
            int stockIdA = StockIdForSite(keyA, villageA);
            int stockIdB = StockIdForSite(keyB, villageB);
            if(villageA && stockIdA<world.Cities.Count || villageB && stockIdB<world.Cities.Count)return null;
            var stA = harvest.CityStock(stockIdA);
            var stB = harvest.CityStock(stockIdB);

            // A village and its seat pay for repairs from the same city
            // treasury. Cargo carried down the village lane is still booked
            // out of the village's own warehouse until physical delivery.
            var repairsA=villageA ? default : SurveyRepairs(cA);
            var repairsB=villageB ? default : SurveyRepairs(cB);
            if(repairsA.Active || repairsB.Active)
            {
                foreach(var active in world.OverlandDispatches)
                    if(!active.IsFinished &&
                        (active.FromSiteKey==keyA && active.ToSiteKey==keyB ||
                         active.FromSiteKey==keyB && active.ToSiteKey==keyA ||
                         villageA && (active.FromSiteKey==keyA || active.ToSiteKey==keyA) ||
                         villageB && (active.FromSiteKey==keyB || active.ToSiteKey==keyB)))return null;
                if(cA?.Realm!=null && cA.Realm==cB?.Realm && (repairsA.Short || repairsB.Short))
                {
                    if(!AidRoute(world,cA,cB,ruralRec))return null;
                    var trip=repairsA.Short ? PackAid(world,cB,keyB,nameB,familyB,stB,repairsB,
                        cA,nameA,repairsA,false,travelSeconds) : null;
                    if(trip==null && repairsB.Short)trip=PackAid(world,cA,keyA,nameA,familyA,stA,repairsA,
                        cB,nameB,repairsB,true,travelSeconds);
                    if(trip!=null)return trip;
                }
            }

            // 1. Village <-> City real supply & procurement exchange (乡货进城 / 采买置换)
            if (villageA != villageB)
            {
                bool vIsA = villageA;
                var vStock = vIsA ? stA : stB;
                var cStock = vIsA ? stB : stA;
                string vName = vIsA ? nameA : nameB;
                string cName = vIsA ? nameB : nameA;
                string vRealm = vIsA ? realmA : realmB;
                string vFam = vIsA ? familyA : familyB;
                int vKey = vIsA ? keyA : keyB, cKey = vIsA ? keyB : keyA;
                int vStockId = vIsA ? stockIdA : stockIdB, cStockId = vIsA ? stockIdB : stockIdA;

                // One reservation per rural corridor, even if a camera has
                // rediscovered it or its direction reversed since the last tick.
                foreach (var active in world.OverlandDispatches)
                    if (!active.IsFinished && active.IsFreight &&
                        (active.FromSiteKey == vKey || active.ToSiteKey == vKey)) return null;

                var profile = ProvincialEconomy.Describe(world,ruralRec);
                var held = vIsA ? repairsB : repairsA;
                bool grainAvailable=!held.Active || cStock.Grain>held.Keep(cStock,OverlandCargoType.Grain);
                bool timberAvailable=cStock.Wood>held.Keep(cStock,OverlandCargoType.Wood);
                int launchTimber=profile.Primary==CountryTrade.Fish ?
                    CityGatheringSites.LaunchTimber(vIsA?cB:cA,ruralRec) : 0;
                OverlandCargoBundle haul = LoadVillageShipment(vStock,cStock,profile,ruralRec,launchTimber);
                if (!haul.IsEmpty)
                {
                    var wantBack = TotalFood(vStock) < 12 && cStock.Grain >= 8 && haul.Grain==0 && grainAvailable
                        ? OverlandCargoType.Grain : vStock.Wood < 6 && cStock.Wood >= 8 && haul.Wood==0 && timberAvailable
                        ? OverlandCargoType.Wood : OverlandCargoType.None;
                    string role = profile.Label + (profile.Market ? "·集市" : "") + (profile.Transit ? "·转运" : "");
                    string exchange = wantBack==OverlandCargoType.None ? "" : "，购回"+OverlandCargoBundle.NameOf(wantBack);
                    return new OverlandDispatch
                    {
                        Kind = OverlandDispatchKind.VillageToCitySupply,
                        UsesWagon = haul.TotalUnits >= 12,
                        ForwardOnLink = vIsA,
                        FromSiteKey = vKey, ToSiteKey = cKey,
                        FromStockCityId = vStockId, ToStockCityId = cStockId,
                        FromCityId = vIsA ? cityIdA : cityIdB, ToCityId = vIsA ? cityIdB : cityIdA,
                        FromName = vName, ToName = cName,
                        RealmName = vRealm, CultureFamily = vFam,
                        PartySize = haul.TotalUnits >= 12 ? 7 : 4,
                        OutboundCargo = haul,
                        CargoRealmId = (vIsA ? cA : cB)?.Realm?.Id ?? -1,
                        DesiredBuyType = wantBack,
                        DesiredBuyAmount = wantBack==OverlandCargoType.None ? 0 : 10,
                        DemandReason = $"{vName} {role} · {haul.Summary()} 运往{cName}{exchange}",
                        TravelDurationSeconds = Math.Max(14f, travelSeconds)
                    };
                }

                // Case 1B: Village is short of food or timber while the parent city has surplus -> villagers walk into city to buy!
                bool foodTrip=TotalFood(vStock)<8 && cStock.Grain>=14 && grainAvailable;
                int timber=!foodTrip && !held.Active && cStock.Wood>=8 && timberAvailable ?
                    Math.Max(0,launchTimber-vStock.Wood) : 0;
                if (foodTrip || timber>0 && cStock.Wood-Math.Max(6,held.Keep(cStock,OverlandCargoType.Wood))>=timber)
                {
                    return new OverlandDispatch
                    {
                        Kind = OverlandDispatchKind.CityProcurement,
                        UsesWagon = timber>=10,
                        ForwardOnLink = vIsA,
                        FromSiteKey = vKey, ToSiteKey = cKey,
                        FromStockCityId = vStockId, ToStockCityId = cStockId,
                        FromCityId = vIsA ? cityIdA : cityIdB, ToCityId = vIsA ? cityIdB : cityIdA,
                        FromName = vName, ToName = cName,
                        RealmName = vRealm, CultureFamily = vFam,
                        PartySize = 4,
                        DesiredBuyType = foodTrip?OverlandCargoType.Grain:OverlandCargoType.Wood,
                        DesiredBuyAmount = foodTrip?12:timber,
                        DemandReason = foodTrip?$"{vName}存粮偏紧，赴{cName}集市采买谷物":
                            $"{vName}备办渔船，赴{cName}集市采买木材 {timber}",
                        TravelDurationSeconds = Math.Max(14f, travelSeconds)
                    };
                }

                // Case 1C: Urban-to-suburb out-migration (城市内部人口向郊区村庄外迁 / 郊区化)
                // Only triggers once the parent city reaches genuine urban density (>= 280 residents),
                // preventing tiny starter towns from prematurely spilling population into suburbs.
                City parentCity = vIsA ? cB : cA;
                int ruralId = -vKey;
                if (!freightOnly && parentCity != null && parentCity.Alive && ruralRec != null && !ruralRec.fort && ruralRec.ruined_at < 0d
                    && parentCity.Population >= 280)
                {
                    int currentSubPop = GetSuburbanPopulation(world, ruralRec, parentCity);
                    int cap = Math.Max(220, (int)(parentCity.Population / 4.0));
                    if (currentSubPop < cap)
                    {
                        int migrants = Math.Clamp((int)(parentCity.Population * 0.008f), 12, 48);
                        if (parentCity.Population - migrants >= 200)
                        {
                            parentCity.Population -= migrants;
                            return new OverlandDispatch
                            {
                                Kind = OverlandDispatchKind.SuburbanMigration,
                                UsesWagon = true,
                                ForwardOnLink = !vIsA, // Depart from City -> settle in Suburban Village!
                                FromSiteKey = cKey, ToSiteKey = vKey,
                                FromStockCityId = cStockId, ToStockCityId = vStockId,
                                FromCityId = parentCity.Id, ToCityId = -1,
                                FromName = cName, ToName = vName,
                                RealmName = vIsA ? realmB : realmA,
                                CultureFamily = vIsA ? familyB : familyA,
                                PartySize = migrants,
                                MigrantsCount = migrants,
                                DemandReason = $"{cName}城区人稠外溢，{migrants}名居民迁往郊区{vName}安家落户",
                                TravelDurationSeconds = Math.Max(14f, travelSeconds)
                            };
                        }
                    }
                }
            }

            // A balanced village must not fall through into a second set of
            // inter-city trade and migration rules.
            if (villageA || villageB) return null;

            // 2. Inter-City Trade Caravan (城际跑商：真实盈余换对方缺口)
            if (TryPickBestTradeLeg(stA, stB, repairsA, repairsB, out var sendTypeA, out int sendAmtA, out var buyBackA))
            {
                var bundle = default(OverlandCargoBundle);
                bundle.Add(sendTypeA, TakeStock(stA, sendTypeA, sendAmtA));
                if (!bundle.IsEmpty)
                {
                    return new OverlandDispatch
                    {
                        Kind = OverlandDispatchKind.InterCityCaravan,
                        UsesWagon = true,
                        ForwardOnLink = true,
                        FromSiteKey = keyA, ToSiteKey = keyB,
                        FromStockCityId = stockIdA, ToStockCityId = stockIdB,
                        FromCityId = cityIdA, ToCityId = cityIdB,
                        FromName = nameA, ToName = nameB,
                        RealmName = realmA, CultureFamily = familyA,
                        PartySize = 10,
                        OutboundCargo = bundle,
                        CargoRealmId = cA?.Realm?.Id ?? -1,
                        DesiredBuyType = buyBackA,
                        DesiredBuyAmount = buyBackA==OverlandCargoType.None ? 0 : Math.Max(6, sendAmtA - 2),
                        DemandReason = TradeNote(nameA,nameB,bundle,buyBackA),
                        TravelDurationSeconds = Math.Max(16f, travelSeconds)
                    };
                }
            }
            if (TryPickBestTradeLeg(stB, stA, repairsB, repairsA, out var sendTypeB, out int sendAmtB, out var buyBackB))
            {
                var bundle = default(OverlandCargoBundle);
                bundle.Add(sendTypeB, TakeStock(stB, sendTypeB, sendAmtB));
                if (!bundle.IsEmpty)
                {
                    return new OverlandDispatch
                    {
                        Kind = OverlandDispatchKind.InterCityCaravan,
                        UsesWagon = true,
                        ForwardOnLink = false,
                        FromSiteKey = keyB, ToSiteKey = keyA,
                        FromStockCityId = stockIdB, ToStockCityId = stockIdA,
                        FromCityId = cityIdB, ToCityId = cityIdA,
                        FromName = nameB, ToName = nameA,
                        RealmName = realmB, CultureFamily = familyB,
                        PartySize = 10,
                        OutboundCargo = bundle,
                        CargoRealmId = cB?.Realm?.Id ?? -1,
                        DesiredBuyType = buyBackB,
                        DesiredBuyAmount = buyBackB==OverlandCargoType.None ? 0 : Math.Max(6, sendAmtB - 2),
                        DemandReason = TradeNote(nameB,nameA,bundle,buyBackB),
                        TravelDurationSeconds = Math.Max(16f, travelSeconds)
                    };
                }
            }

            // 3. Real Demographic Population Migration (人口迁移：高密度/缺粮城 -> 富庶低密度友城，真实扣减并落户)
            if (!freightOnly && cA != null && cB != null && !villageA && !villageB)
            {
                bool aToB = ShouldMigrate(world, cA, cB, stA, stB);
                bool bToA = !aToB && ShouldMigrate(world, cB, cA, stB, stA);
                if (aToB || bToA)
                {
                    City fromC = aToB ? cA : cB, toC = aToB ? cB : cA;
                    int migrants = Math.Clamp((int)(fromC.Population * 0.04f), 8, 36);
                    if (fromC.Population - migrants >= 40)
                    {
                        fromC.Population -= migrants;
                        return new OverlandDispatch
                        {
                            Kind = OverlandDispatchKind.PopulationMigration,
                            UsesWagon = migrants >= 20,
                            ForwardOnLink = aToB,
                            FromSiteKey = aToB ? keyA : keyB, ToSiteKey = aToB ? keyB : keyA,
                            FromStockCityId = aToB ? stockIdA : stockIdB, ToStockCityId = aToB ? stockIdB : stockIdA,
                            FromCityId = fromC.Id, ToCityId = toC.Id,
                            FromName = aToB ? nameA : nameB, ToName = aToB ? nameB : nameA,
                            RealmName = aToB ? realmA : realmB, CultureFamily = aToB ? familyA : familyB,
                            PartySize = migrants,
                            MigrantsCount = migrants,
                            DemandReason = $"{fromC.Name}人稠食紧，{migrants}名百姓举家迁往{toC.Name}安家落户",
                            TravelDurationSeconds = Math.Max(18f, travelSeconds * 1.15f)
                        };
                    }
                }
            }

            // 4. Urgent City Procurement (单城紧缺木料/口粮，赴邻城采买)
            if (stA.Wood < 6 && stB.Wood >= 18 && stB.Wood>repairsB.Keep(stB,OverlandCargoType.Wood))
            {
                return new OverlandDispatch
                {
                    Kind = OverlandDispatchKind.CityProcurement,
                    UsesWagon = true,
                    ForwardOnLink = true,
                    FromSiteKey = keyA, ToSiteKey = keyB,
                    FromStockCityId = stockIdA, ToStockCityId = stockIdB,
                    FromCityId = cityIdA, ToCityId = cityIdB,
                    FromName = nameA, ToName = nameB,
                    RealmName = realmA, CultureFamily = familyA,
                    PartySize = 6,
                    DesiredBuyType = OverlandCargoType.Wood,
                    DesiredBuyAmount = 14,
                    DemandReason = $"{nameA}营建缺木，遣车赴{nameB}采买木材",
                    TravelDurationSeconds = Math.Max(16f, travelSeconds)
                };
            }
            if (stB.Wood < 6 && stA.Wood >= 18 && stA.Wood>repairsA.Keep(stA,OverlandCargoType.Wood))
            {
                return new OverlandDispatch
                {
                    Kind = OverlandDispatchKind.CityProcurement,
                    UsesWagon = true,
                    ForwardOnLink = false,
                    FromSiteKey = keyB, ToSiteKey = keyA,
                    FromStockCityId = stockIdB, ToStockCityId = stockIdA,
                    FromCityId = cityIdB, ToCityId = cityIdA,
                    FromName = nameB, ToName = nameA,
                    RealmName = realmB, CultureFamily = familyB,
                    PartySize = 6,
                    DesiredBuyType = OverlandCargoType.Wood,
                    DesiredBuyAmount = 14,
                    DemandReason = $"{nameB}营建缺木，遣车赴{nameA}采买木材",
                    TravelDurationSeconds = Math.Max(16f, travelSeconds)
                };
            }

            // ZERO genuine demand => return null (NEVER spawn fake animation!)
            return null;
        }

        public static void TickDispatch(EmpireWorld world, OverlandDispatch d, float dt, float roadSpeedMultiplier)
        {
            // Unbooked motion previews may interpolate along a road but never
            // cross a settlement point or collect a refund.
            if (world?.DispatchReady!=true || d == null || d.IsFinished ||
                d.Book!=null && !ReferenceEquals(d.Book,world.DispatchBook) || !(dt > 0f) || float.IsInfinity(dt) ||
                float.IsNaN(roadSpeedMultiplier) || float.IsInfinity(roadSpeedMultiplier)) return;
            if(d.CaptainId>=0 && !world.Lives.CheckCaptain(d))return;
            d.RoadSpeedMultiplier = Math.Max(0.25f, roadSpeedMultiplier);
            float speed = d.RoadSpeedMultiplier / Math.Max(4f, d.TravelDurationSeconds);

            bool handingOver=d.Returning ? d.Progress<=speed*dt : d.Progress+speed*dt>=1f;
            if(handingOver && !CanSettle(world,d))return;
            if(handingOver && !d.Returning && d.Kind==OverlandDispatchKind.ReconstructionAid &&
                !ReadyToUnloadAid(world,d))return;

            // Political redistricting can invalidate an in-flight local road
            // even if the two old addresses still exist. Check at settlement,
            // not on every frame. Legacy independent sellers carry no owner.
            if (handingOver && (d.FromSiteKey<0 && d.FromCityId>=0 || d.ToSiteKey<0))
            {
                if(!ReferenceEquals(world,EmpireWorld.Current))return;
                var rural=RuralSettlementSystem.ById(-(d.FromSiteKey<0 ? d.FromSiteKey : d.ToSiteKey));
                int owner=d.FromSiteKey<0 ? d.ToSiteKey : d.FromSiteKey;
                if(!ProvincialEconomy.Active(world,rural) || RuralSettlementSystem.CityOf(rural)?.Id!=owner)
                {
                    AbortForSiegeBlockade(world,d);
                    return;
                }
            }
            if (d.Phase == OverlandPhase.Outbound)
            {
                d.Progress = Math.Min(1f, d.Progress + speed * dt);
                if (d.Progress >= 1f)
                {
                    SettleArrivalAtDestination(world, d);
                    if (d.Kind == OverlandDispatchKind.PopulationMigration || d.Kind == OverlandDispatchKind.SuburbanMigration)
                    {
                        d.Phase = OverlandPhase.Completed;
                    }
                    else
                    {
                        d.Phase = OverlandPhase.Returning;
                        d.Progress = 1f;
                    }
                }
            }
            else if (d.Phase == OverlandPhase.Returning)
            {
                d.Progress = Math.Max(0f, d.Progress - speed * dt);
                if (d.Progress <= 0f)
                {
                    SettleArrivalAtHome(world, d);
                    d.Phase = OverlandPhase.Completed;
                }
            }
            if (d.IsFinished)
            {
                world.Lives.EndFreight(d);
                world.OverlandDispatches.Remove(d);
            }
        }

        static void SettleArrivalAtDestination(EmpireWorld world, OverlandDispatch d)
        {
            if (d.DestinationSettled || world?.Map == null) return;
            d.DestinationSettled = true;

            if (d.Kind == OverlandDispatchKind.PopulationMigration)
            {
                if (d.ToCityId >= 0 && d.ToCityId < world.Cities.Count && world.Cities[d.ToCityId].Alive)
                    world.Cities[d.ToCityId].Population += d.MigrantsCount;
                return;
            }
            if (d.Kind == OverlandDispatchKind.SuburbanMigration)
            {
                CreditSuburbanMigrants(world, d.FromCityId, -d.ToSiteKey, d.MigrantsCount);
                return;
            }

            var harvest = FlatHarvestResources.Of(world.Map);
            var destStock = harvest.CityStock(d.ToStockCityId);

            var outbound=d.OutboundCargo;
            // 1. Deliver outbound trade/supply cargo into destination stockpile!
            if (!d.OutboundCargo.IsEmpty)
            {
                Deliver(world, d.ToStockCityId, d.ToCityId, d.CargoRealmId, d.OutboundCargo);
                d.OutboundCargo = default;
            }

            // 2. Load real return procurement/exchange goods from destination surplus!
            d.CargoRealmId = world.CityByKey(d.ToCityId)?.Realm?.Id ?? -1;
            if(d.Kind==OverlandDispatchKind.ReconstructionAid)return;
            var repairs=d.ToSiteKey<0 ? default : SurveyRepairs(world.CityByKey(d.ToCityId));
            if (d.DesiredBuyType != OverlandCargoType.None && d.DesiredBuyAmount > 0 && outbound.Get(d.DesiredBuyType)==0)
            {
                int have = ReadStock(destStock, d.DesiredBuyType);
                int reserve = d.DesiredBuyType == OverlandCargoType.Pelts ? 1 : 6;
                reserve=Math.Max(reserve,repairs.Keep(destStock,d.DesiredBuyType));
                if (have > reserve)
                {
                    int bought = TakeStock(destStock, d.DesiredBuyType, Math.Min(d.DesiredBuyAmount, have - reserve));
                    d.ReturnCargo.Add(d.DesiredBuyType, bought);
                }
            }
            if (d.ReturnCargo.IsEmpty && d.Kind == OverlandDispatchKind.InterCityCaravan)
            {
                // Only buy an actual surplus, never immediately haul back
                // the very load that has just arrived.
                var home=harvest.CityStock(d.FromStockCityId);
                foreach (var kind in TradeOrder)
                {
                    if(outbound.Get(kind)>0)continue;
                    int reserve = Math.Max(kind == OverlandCargoType.Pelts ? 2 : 12,ReadStock(home,kind));
                    reserve=Math.Max(reserve,repairs.Keep(destStock,kind));
                    int have = ReadStock(destStock, kind);
                    if (have > reserve)
                    {
                        int take = TakeStock(destStock, kind, Math.Min(10, (have - reserve) / 2));
                        d.ReturnCargo.Add(kind, take);
                        break;
                    }
                }
            }
        }

        static void SettleArrivalAtHome(EmpireWorld world, OverlandDispatch d)
        {
            if (d.HomeSettled || world?.Map == null) return;
            d.HomeSettled = true;
            if (!d.ReturnCargo.IsEmpty)
            {
                Deliver(world, d.FromStockCityId, d.FromCityId, d.CargoRealmId, d.ReturnCargo);
                d.ReturnCargo = default;
            }
        }

        static string TradeNote(string from,string to,OverlandCargoBundle load,OverlandCargoType desired) =>
            $"{from}盈余{load.Summary()}，运赴{to}" +
                (desired==OverlandCargoType.None ? "" : "置换"+OverlandCargoBundle.NameOf(desired));

        static bool TryPickBestTradeLeg(HarvestStockpile from, HarvestStockpile to,in RecoverySupply repairs,in RecoverySupply other,
            out OverlandCargoType sendType, out int sendAmt, out OverlandCargoType returnType)
        {
            sendType = OverlandCargoType.None;
            returnType = OverlandCargoType.None;
            sendAmt = 0;
            int bestSpread = 0;
            foreach (var kind in TradeOrder)
            {
                int minHave = kind == OverlandCargoType.Pelts ? 3 : 14;
                int minSpread = kind == OverlandCargoType.Pelts ? 2 : 6;
                int f = ReadStock(from, kind), t = ReadStock(to, kind);
                int spread = f - t;
                if (f >= minHave && spread >= minSpread && spread > bestSpread)
                {
                    int sell=Math.Min(kind == OverlandCargoType.Pelts ? 4 : 20, Math.Max(2, spread / 2));
                    sell=Math.Min(sell,f-repairs.Keep(from,kind));
                    if(sell<=0)continue;
                    bestSpread = spread;
                    sendType = kind;
                    sendAmt = sell;
                }
            }
            if (sendType == OverlandCargoType.None) return false;
            int bestBack = 0;
            foreach (var kind in TradeOrder)
            {
                if (kind == sendType) continue;
                int have=ReadStock(to,kind);
                if(have<=other.Keep(to,kind))continue;
                int diff = have - ReadStock(from, kind);
                if (diff > bestBack) { bestBack = diff; returnType = kind; }
            }
            return true;
        }

        static bool ShouldMigrate(EmpireWorld world, City from, City to, HarvestStockpile stFrom, HarvestStockpile stTo)
        {
            if (from == null || to == null || from == to || !from.Alive || !to.Alive) return false;
            if (from.Population < 90) return false;
            bool foodPressure = TotalFood(stFrom) < 12 && TotalFood(stTo) >= 18;
            bool crowdPressure = from.Population > to.Population * 1.28f + 50;
            bool stabilityPressure = world.Ledger != null &&
                world.Ledger.City(from.Id).Stability < 48f && world.Ledger.City(to.Id).Stability >= 62f;
            return foodPressure || crowdPressure || stabilityPressure;
        }

    }
}
