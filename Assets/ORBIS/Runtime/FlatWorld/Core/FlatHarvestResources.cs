using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Orbis.Flat
{
    public sealed class HarvestStockpile
    {
        public int Grain;
        public int Fruit;
        public int Wood;
        public int Meat;
        public int Pelts;
        public int Fish, Stone, Gold, Iron;
        public int LastMonthWood;
        public int LastMonthMeat;
        public long TotalWoodHarvested;
        public long TotalMeatHunted;
    }

    public sealed class FlatHarvestState
    {
        public readonly float[] BaseCanopy;
        public readonly ushort[] MaxWood;
        public readonly ushort[] StandingWood;
        public readonly HarvestStockpile Camp = new HarvestStockpile();
        public readonly Dictionary<int, HarvestStockpile> Realms = new Dictionary<int, HarvestStockpile>();
        public readonly Dictionary<int, HarvestStockpile> Cities = new Dictionary<int, HarvestStockpile>();
        public readonly Dictionary<int, GatheringShift> GatheringShifts = new Dictionary<int, GatheringShift>();
        public readonly Dictionary<int, FishingFleet> FishingFleets = new Dictionary<int, FishingFleet>();
        public readonly Dictionary<int, GatheringTrip> GatheringTrips = new Dictionary<int, GatheringTrip>();
        public readonly Dictionary<int, GatheringFarm> GatheringFarms = new Dictionary<int, GatheringFarm>();
        public int LastSettledCoreMonth = -1;
        public double LastGatherDay = -1;
        public int NextSpawnedActorId = 10000;

        public FlatHarvestState(WorldData world)
        {
            int n = world.Count;
            BaseCanopy = new float[n];
            MaxWood = new ushort[n];
            StandingWood = new ushort[n];
            if (world.Wildlife != null)
            {
                for (int i = 0; i < world.Wildlife.Count; i++)
                    if (world.Wildlife[i].Id >= NextSpawnedActorId)
                        NextSpawnedActorId = world.Wildlife[i].Id + 1;
            }
            RebuildFromFacts(world);
        }

        public void RebuildFromFacts(WorldData world)
        {
            if (world?.Facts == null) return;
            var facts = world.Facts;
            for (int i = 0; i < world.Count; i++)
                SyncTileFromFacts(world, i, preserveDepletion: false);
        }

        public void SyncTileFromFacts(WorldData world, int i, bool preserveDepletion = true)
        {
            if (world?.Facts == null || (uint)i >= (uint)world.Count) return;
            var facts = world.Facts;
            float c = facts.Canopy[i];
            BaseCanopy[i] = c;
            if (FlatTerrainAnalysis.AreaWater(world.Water[i]) || c < 0.18f || facts.Vegetation[i] == VegetationCover.Bare || facts.Vegetation[i] == VegetationCover.Ice)
            {
                MaxWood[i] = 0;
                StandingWood[i] = 0;
                return;
            }
            float speciesFactor = SpeciesTimberFactor(facts.Trees[i]);
            // Reference Age of Empires: straggler/sparse woodland ~100-150 wood, dense forest ~250-550 wood per tile.
            int maxW = Math.Clamp((int)Math.Round((90f + 460f * FMath.Clamp((c - 0.18f) / 0.78f, 0f, 1f)) * speciesFactor), 60, 650);
            ushort prevMax = MaxWood[i];
            MaxWood[i] = (ushort)maxW;
            if (!preserveDepletion || prevMax == 0)
                StandingWood[i] = (ushort)maxW;
            else
                StandingWood[i] = (ushort)Math.Clamp((int)Math.Round((double)StandingWood[i] * maxW / prevMax), 0, maxW);
        }

        static float SpeciesTimberFactor(TreeSpecies tree)
        {
            switch (tree)
            {
                case TreeSpecies.Tropical: return 1.18f;
                case TreeSpecies.Pine: return 1.12f;
                case TreeSpecies.Broadleaf: return 1.06f;
                case TreeSpecies.Birch: return 1.00f;
                case TreeSpecies.Willow: return 0.92f;
                case TreeSpecies.Palm: return 0.88f;
                case TreeSpecies.Acacia: return 0.85f;
                default: return 0.68f;
            }
        }

        public HarvestStockpile RealmStock(int realmId)
        {
            if (realmId < 0) return Camp;
            if (!Realms.TryGetValue(realmId, out var s))
            {
                s = new HarvestStockpile();
                Realms[realmId] = s;
            }
            return s;
        }

        public HarvestStockpile CityStock(int cityId)
        {
            if (cityId < 0) return Camp;
            if (!Cities.TryGetValue(cityId, out var s))
            {
                s = new HarvestStockpile();
                Cities[cityId] = s;
            }
            return s;
        }
    }

    /// <summary>
    /// Age of Empires-inspired natural resource harvesting for ORBIS &amp; EmpireCraft:
    ///   - Wild animals (Deer, Rabbit, Bird) carry huntable meat &amp; pelt yields and can be hunted directly or by nearby settlements;
    ///   - Forested tiles hold standing timber (Wood) coupled directly to rendered canopy density (_VisualTex.a),
    ///     so chopping wood visibly thins and clears pixel trees on the map while forests slowly regenerate over seasons.
    /// </summary>
    public static partial class FlatHarvestResources
    {
        static readonly ConditionalWeakTable<WorldData, FlatHarvestState> States = new ConditionalWeakTable<WorldData, FlatHarvestState>();

        public static FlatHarvestState Of(WorldData world)
        {
            if (world == null) return null;
            return States.GetValue(world, w => new FlatHarvestState(w));
        }

        public static bool TryGetExisting(WorldData world, out FlatHarvestState state)
        {
            state = null;
            return world != null && States.TryGetValue(world, out state);
        }

        public static void StoreCargo(WorldData world, int realmId, int cityId, TownCargo cargo)
            => StoreCargo(world,realmId,cityId,cargo,true);

        public static void StoreHerdYield(WorldData world,int realmId,int cityId,int meat,int pelts)
            => StoreCargo(world,realmId,cityId,new TownCargo { Meat=meat, Pelts=pelts },false);

        static void StoreCargo(WorldData world, int realmId, int cityId, TownCargo cargo, bool hunted)
        {
            if (world == null || cargo.IsEmpty) return;
            if (cargo.Wood < 0 || cargo.Meat < 0 || cargo.Pelts < 0 || cargo.Grain < 0 || cargo.Fruit < 0 ||
                cargo.Fish < 0 || cargo.Stone < 0 || cargo.Gold < 0 || cargo.Iron < 0)
                throw new ArgumentOutOfRangeException(nameof(cargo));
            var state = Of(world);
            var realm = realmId >= 0 ? state.RealmStock(realmId) : state.Camp;
            var city = cityId >= 0 ? state.CityStock(cityId) : state.Camp;
            int Fit(int amount, int camp, int country, int town) => Math.Min(amount, int.MaxValue - Math.Max(camp, Math.Max(country, town)));
            cargo.Wood = Fit(cargo.Wood, state.Camp.Wood, realm.Wood, city.Wood);
            cargo.Grain = Fit(cargo.Grain, state.Camp.Grain, realm.Grain, city.Grain);
            cargo.Fruit = Fit(cargo.Fruit, state.Camp.Fruit, realm.Fruit, city.Fruit);
            cargo.Meat = Fit(cargo.Meat, state.Camp.Meat, realm.Meat, city.Meat);
            cargo.Pelts = Fit(cargo.Pelts, state.Camp.Pelts, realm.Pelts, city.Pelts);
            cargo.Fish = Fit(cargo.Fish, state.Camp.Fish, realm.Fish, city.Fish);
            cargo.Stone = Fit(cargo.Stone, state.Camp.Stone, realm.Stone, city.Stone);
            cargo.Gold = Fit(cargo.Gold, state.Camp.Gold, realm.Gold, city.Gold);
            cargo.Iron = Fit(cargo.Iron, state.Camp.Iron, realm.Iron, city.Iron);
            Add(state.Camp);
            if (realmId >= 0) Add(state.RealmStock(realmId));
            if (cityId >= 0) Add(state.CityStock(cityId));

            void Add(HarvestStockpile stock)
            {
                RecordWood(stock, cargo.Wood);
                if (hunted) RecordMeat(stock, cargo.Meat, cargo.Pelts);
                else { stock.Meat+=cargo.Meat; stock.Pelts+=cargo.Pelts; }
                stock.Grain += cargo.Grain;
                stock.Fruit += cargo.Fruit;
                stock.Fish += cargo.Fish;
                stock.Stone += cargo.Stone;
                stock.Gold += cargo.Gold;
                stock.Iron += cargo.Iron;
            }
        }

        public static void SyncEditedTile(WorldData world, int tile)
        {
            if (world == null || !States.TryGetValue(world, out var state)) return;
            state.SyncTileFromFacts(world, tile, preserveDepletion: true);
        }

        public static bool IsHuntable(WildlifeSpecies species) =>
            species == WildlifeSpecies.Deer || species == WildlifeSpecies.Rabbit || species == WildlifeSpecies.Bird;

        public static string SpeciesLabel(WildlifeSpecies species)
        {
            switch (species)
            {
                case WildlifeSpecies.Deer: return "野鹿";
                case WildlifeSpecies.Rabbit: return "野兔";
                case WildlifeSpecies.Bird: return "野禽";
                case WildlifeSpecies.Butterfly: return "彩蝶";
                default: return "野兽";
            }
        }

        // Reference Age of Empires: Deer = 140 Food, Hare/Rabbit = 55 Food, Wildfowl = 35 Food.
        public static void YieldOf(WildlifeSpecies species, out int meat, out int pelts)
        {
            switch (species)
            {
                case WildlifeSpecies.Deer: meat = 140; pelts = 2; break;
                case WildlifeSpecies.Rabbit: meat = 55; pelts = 1; break;
                case WildlifeSpecies.Bird: meat = 35; pelts = 0; break;
                default: meat = 0; pelts = 0; break;
            }
        }

        public static int CountHuntableNearTile(WorldData world, int tile, int radiusTiles, out int totalMeat, out int deerCount, out int smallGameCount)
        {
            totalMeat = 0; deerCount = 0; smallGameCount = 0;
            if (world?.Wildlife == null || tile < 0 || tile >= world.Count) return 0;
            int tx = tile % world.Width, ty = tile / world.Width;
            int found = 0;
            for (int i = 0; i < world.Wildlife.Count; i++)
            {
                var a = world.Wildlife[i];
                if (!IsHuntable(a.Species)) continue;
                int ax = FlatWildlifeSimulation.Tile(world, a);
                if (ax < 0) continue;
                int dx = Math.Abs(ax % world.Width - tx);
                dx = Math.Min(dx, world.Width - dx);
                int dy = Math.Abs(ax / world.Width - ty);
                if (dx > radiusTiles || dy > radiusTiles) continue;
                YieldOf(a.Species, out int m, out _);
                totalMeat += m;
                if (a.Species == WildlifeSpecies.Deer) deerCount++;
                else smallGameCount++;
                found++;
            }
            return found;
        }

        public static WildlifeActor FindNearestHuntable(WorldData world, double mapX, double mapY, double maxRadiusTiles, out double bestDistance)
        {
            bestDistance = double.PositiveInfinity;
            if (world?.Wildlife == null || world.Wildlife.Count == 0) return null;
            WildlifeActor best = null;
            double latRad = (mapY / world.Height - 0.5) * Math.PI;
            double cosLat = Math.Max(0.12, Math.Cos(latRad));
            for (int i = 0; i < world.Wildlife.Count; i++)
            {
                var a = world.Wildlife[i];
                if (!IsHuntable(a.Species)) continue;
                double dx = FlatScrollMath.Shortest(a.X - mapX, world.Width) * cosLat;
                double dy = a.Y - mapY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                // Prefer high-value Deer slightly when two animals sit under the same cursor radius.
                double score = a.Species == WildlifeSpecies.Deer ? d * 0.85 : d;
                if (d <= maxRadiusTiles && score < bestDistance)
                {
                    bestDistance = d;
                    best = a;
                }
            }
            return best;
        }

        public static bool HuntActor(WorldData world, WildlifeActor actor, int realmId, int cityId, out int meat, out int pelts)
        {
            meat = 0; pelts = 0;
            if (!TryTakeGame(world, actor, out var cargo)) return false;
            meat = cargo.Meat; pelts = cargo.Pelts;
            StoreCargo(world, realmId, cityId, cargo);
            return true;
        }

        public static bool TryTakeGame(WorldData world, WildlifeActor actor, out TownCargo cargo)
        {
            cargo = default;
            if (world?.Wildlife == null || actor == null || !IsHuntable(actor.Species)) return false;
            int idx = world.Wildlife.IndexOf(actor);
            if (idx < 0) return false;
            YieldOf(actor.Species, out cargo.Meat, out cargo.Pelts);
            actor.RequestToken++;
            actor.PathPending = false;
            actor.Path = null;
            actor.SegmentActive = false;
            world.Wildlife.RemoveAt(idx);

            return true;
        }

        static void RecordMeat(HarvestStockpile s, int meat, int pelts)
        {
            s.Meat += meat;
            s.Pelts += pelts;
            s.LastMonthMeat += meat;
            s.TotalMeatHunted += meat;
        }

        static void RecordWood(HarvestStockpile s, int wood)
        {
            s.Wood += wood;
            s.LastMonthWood += wood;
            s.TotalWoodHarvested += wood;
        }

        /// <summary>
        /// Harvests timber from a tile and updates World.Facts.Canopy[tile] + Touch(tile) so pixel trees
        /// visually thin out and disappear on the map as standing wood is depleted.
        /// </summary>
        public static int HarvestWood(WorldData world, int tile, int requestedAmount, int realmId, int cityId, out int remainingWood, out int maxWood)
        {
            int harvested = TakeStandingWood(world, tile, requestedAmount, out remainingWood, out maxWood);
            if (harvested > 0) StoreCargo(world, realmId, cityId, new TownCargo { Wood = harvested });
            return harvested;
        }

        public static int TakeStandingWood(WorldData world, int tile, int amount)
            => TakeStandingWood(world, tile, amount, out _, out _);

        static int TakeStandingWood(WorldData world, int tile, int requestedAmount, out int remainingWood, out int maxWood)
        {
            remainingWood = 0; maxWood = 0;
            if (world?.Facts == null || tile < 0 || tile >= world.Count || requestedAmount <= 0) return 0;
            var state = Of(world);
            maxWood = state.MaxWood[tile];
            int current = state.StandingWood[tile];
            if (maxWood <= 0 || current <= 0) return 0;

            int harvested = Math.Min(current, requestedAmount);
            current -= harvested;
            state.StandingWood[tile] = (ushort)current;
            remainingWood = current;

            SyncTileCanopyVisual(world, state, tile);

            return harvested;
        }

        internal static void SyncTileCanopyVisual(WorldData world, FlatHarvestState state, int tile)
        {
            int maxW = state.MaxWood[tile];
            if (maxW <= 0) return;
            float ratio = (float)state.StandingWood[tile] / maxW;
            // Below 12% standing wood, drop canopy below PDTreeSizeAt's 0.20 threshold so felled woods visibly clear!
            float visualCanopy = ratio <= 0.04f ? 0.05f : state.BaseCanopy[tile] * (0.14f + 0.86f * ratio);
            if (Math.Abs(world.Facts.Canopy[tile] - visualCanopy) > 0.002f)
            {
                world.Facts.Canopy[tile] = visualCanopy;
                world.TouchAppearance(tile);
            }
        }

        public static void StepMonthlyEcology(WorldData world, int monthIndex, Func<int, bool> isDenseCityTile)
        {
            if (world?.Facts == null) return;
            var state = Of(world);
            int calMonth = ((monthIndex % 12) + 12) % 12;

            // Reset monthly rate counters on active stockpiles.
            state.Camp.LastMonthWood = 0;
            state.Camp.LastMonthMeat = 0;
            foreach (var kv in state.Realms) { kv.Value.LastMonthWood = 0; kv.Value.LastMonthMeat = 0; }
            foreach (var kv in state.Cities) { kv.Value.LastMonthWood = 0; kv.Value.LastMonthMeat = 0; }

            // 1. Seasonal sapling regrowth on partially harvested woodland (staggered 1/4 of map per month for O(N/4) cost).
            int stride = 4, phase = monthIndex & 3;
            for (int tile = phase; tile < world.Count; tile += stride)
            {
                ushort maxW = state.MaxWood[tile];
                if (maxW == 0) continue;
                ushort curW = state.StandingWood[tile];
                if (curW >= maxW) continue;
                if (isDenseCityTile != null && isDenseCityTile(tile) && curW == 0) continue;
                float temp = world.Temperature[tile * 12 + calMonth];
                float rain = world.Precipitation[tile * 12 + calMonth];
                if (temp < 4f || rain < 18f) continue;
                int regrow = Math.Max(2, maxW / 45);
                ushort nextW = (ushort)Math.Min(maxW, curW + regrow);
                if (nextW != curW)
                {
                    state.StandingWood[tile] = nextW;
                    // Only trigger chunk re-upload when crossing perceptible 8% canopy steps to keep GPU uploads minimal.
                    if (nextW == maxW || (nextW * 12 / maxW) != (curW * 12 / maxW))
                        SyncTileCanopyVisual(world, state, tile);
                }
            }

            // 2. Natural wild game herd replenishment in unsettled forests & grasslands.
            if (world.Wildlife == null || !world.WildlifeInitialized) return;
            int targetActors = Math.Min(FlatWildlifeSimulation.MaxActors, Math.Max(16, world.Count / 512));
            int deficit = targetActors - world.Wildlife.Count;
            if (deficit <= 0) return;
            int spawnBudget = Math.Min(deficit, 3);
            uint seed = FMath.Seed(world.Seed) ^ (uint)(monthIndex * 2654435761u);
            for (int attempt = 0; attempt < 28 && spawnBudget > 0; attempt++)
            {
                int candidate = (int)(FMath.Hash(seed ^ (uint)(attempt * 131)) % (uint)world.Count);
                if (isDenseCityTile != null && isDenseCityTile(candidate)) continue;
                if (!FlatWildlifeSimulation.IsGroundTile(world, candidate)) continue;
                float deerSuit = FlatWildlifeSimulation.HabitatSuitability(world, candidate, WildlifeSpecies.Deer);
                float rabbitSuit = FlatWildlifeSimulation.HabitatSuitability(world, candidate, WildlifeSpecies.Rabbit);
                if (deerSuit <= 0f && rabbitSuit <= 0f) continue;
                var species = deerSuit >= rabbitSuit ? WildlifeSpecies.Deer : WildlifeSpecies.Rabbit;
                var spawned = FlatWildlifeSimulation.SpawnWildActor(world, state.NextSpawnedActorId++, candidate, species, FMath.Hash(seed ^ (uint)candidate));
                if (spawned != null) spawnBudget--;
            }
        }
    }
}
