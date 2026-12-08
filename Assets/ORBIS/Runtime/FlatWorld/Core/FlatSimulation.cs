using System;
using System.Collections;
using System.Collections.Generic;
namespace Orbis.Flat
{
    // Only this class advances civilization time. Presentation caches never call Step.
    public sealed class FlatSimulation
    {
        public readonly WorldData World;
        readonly List<int> farms=new List<int>();
        readonly double[] production=new double[WorldData.MaxNations],need=new double[WorldData.MaxNations];
        readonly List<int> populated=new List<int>();
        readonly List<HashSet<int>> frontiers=new List<HashSet<int>>();
        static readonly uint[] Colors={0xe9aa58,0x52bba6,0xad86da,0xdf7885,0x70a7e0,0xc6cf71,0xe994c4,0x85bd7b,0xcd8760,0x69c6d1,0xbdad8e,0xb07ad0};
        public FlatSimulation(WorldData world)
        {
            World=world;
            if(world.Cyclones==null)world.Cyclones=FlatCycloneWeather.SpinUp(world);
            Reindex();
        }
        readonly int[] ownedTiles = new int[WorldData.MaxNations];
        BitArray ownedWater;
        readonly HashSet<int> testedProvinces = new HashSet<int>();
        readonly HashSet<int> editedProvinces = new HashSet<int>();
        readonly HashSet<int> changedZones = new HashSet<int>();
        public int OwnedTileCount(int nation) => ownedTiles[nation];

        public void Reindex()
        {
            World.NaturalProvinces ??= NaturalProvinceMap.Build(World, default);
            populated.Clear();
            farms.Clear();
            frontiers.Clear();
            Array.Clear(ownedTiles, 0, ownedTiles.Length);
            ownedWater?.SetAll(false);
            for (int c = 0; c < World.Nations.Count; c++) frontiers.Add(new HashSet<int>());
            for (int i = 0; i < World.Count; i++)
            {
                int owner = World.Owner[i];
                if (World.Population[i] > 0) populated.Add(i);
                if (owner < 0) continue;
                if (World.Buildings[i] == Structure.Farm) farms.Add(i);
                if (World.NaturalProvinces.ProvinceAt(i) == 0)
                {
                    // Historical coastal holdings can include water outside the land count.
                    ownedWater ??= new BitArray(World.Count);
                    ownedWater[i] = true;
                    continue;
                }
                ownedTiles[owner]++;
                AddFrontier(i, owner);
            }
        }

        public int Found(int tile)
        {
            var w = World;
            if ((uint)tile >= w.Count || w.Nations.Count >= WorldData.MaxNations || !w.Habitable(tile)) return -1;
            int province = w.NaturalProvinces.ProvinceAt(tile);
            if (province == 0 || !CanAcquire(province, -1)) return -1;
            int id = w.Nations.Count;
            w.Nations.Add(new Nation { Name = "文明 " + (id + 1), Capital = tile, Color = Colors[id] });
            frontiers.Add(new HashSet<int>());
            Claim(province, id);
            w.Population[tile] = 500;
            w.Buildings[tile] = Structure.Settlement;
            w.Touch(tile);
            if (!populated.Contains(tile)) populated.Add(tile);
            return id;
        }

        public int SeedNations(int count)
        {
            int founded = 0;
            uint seed = FMath.Seed(World.Seed);
            for (int attempt = 0; attempt < World.ZoneCount * 3 && founded < count; attempt++)
            {
                int tile = (int)(FMath.Hash(seed + (uint)attempt * 97u) % (uint)World.Count);
                if (!World.Habitable(tile) || World.Fertility[tile] < .25f) continue;
                bool close = false;
                foreach (var nation in World.Nations)
                {
                    if (nation.Capital < 0) continue;
                    int dx = Math.Abs(nation.Capital % World.Width - tile % World.Width);
                    dx = Math.Min(dx, World.Width - dx);
                    if (dx + Math.Abs(nation.Capital / World.Width - tile / World.Width) < World.Width / 7)
                    { close = true; break; }
                }
                if (!close && Found(tile) >= 0) founded++;
            }
            return founded;
        }

        int BestLand(int province)
        {
            int best = -1;
            var tiles = World.NaturalProvinces.TilesOf(province);
            for (int k = 0; k < tiles.Count; k++)
            {
                int tile = tiles[k];
                if (World.Habitable(tile) && (best < 0 || World.Fertility[tile] > World.Fertility[best] ||
                    (World.Fertility[tile] == World.Fertility[best] && tile < best))) best = tile;
            }
            return best;
        }

        bool BordersOwner(int tile, int owner)
        {
            for (int d = 0; d < 4; d++)
            {
                int next = World.Neighbor(tile, d);
                if (next >= 0 && World.Owner[next] == owner && World.NaturalProvinces.ProvinceAt(next) > 0) return true;
            }
            return false;
        }

        // A historical partial holding can be completed by its sole owner. Never displace
        // a saved settlement or cross a sea channel to acquire the rest of a province.
        bool CanAcquire(int province, int owner)
        {
            var tiles = World.NaturalProvinces.TilesOf(province);
            bool adjacent = owner < 0, free = false;
            for (int k = 0; k < tiles.Count; k++)
            {
                int tile = tiles[k], held = World.Owner[tile];
                if (held >= 0 && held != owner) return false;
                if (held >= 0) continue;
                free = true;
                if (!adjacent) adjacent = BordersOwner(tile, owner);
            }
            return free && adjacent;
        }

        void AddFrontier(int tile, int owner)
        {
            for (int d = 0; d < 4; d++)
            {
                int n = World.Neighbor(tile, d);
                if (n >= 0 && World.Owner[n] < 0 && World.NaturalProvinces.ProvinceAt(n) > 0) frontiers[owner].Add(n);
            }
        }

        void Claim(int province, int owner)
        {
            Claim(World, province, owner, changedZones, this);
            SyncZoneSummaries(World, changedZones);
        }

        // A detached terrain-rebuild snapshot has no live simulation indexes.
        static void Claim(WorldData world, int province, int owner, HashSet<int> zones, FlatSimulation live)
        {
            var tiles = world.NaturalProvinces.TilesOf(province);
            for (int k = 0; k < tiles.Count; k++)
            {
                int tile = tiles[k];
                if (world.Owner[tile] >= 0) continue;
                world.Owner[tile] = owner;
                zones.Add(world.ZoneOf(tile));
                if (live != null)
                {
                    live.ownedTiles[owner]++;
                    foreach (var frontier in live.frontiers) frontier.Remove(tile);
                }
                world.Touch(tile);
            }
            if (live != null)
                for (int k = 0; k < tiles.Count; k++) live.AddFrontier(tiles[k], owner);
            world.MarkProvinceOwnershipEdited();
        }

        static void SyncZoneSummaries(WorldData world, HashSet<int> zones)
        {
            foreach (int zone in zones) world.ZoneOwner[zone] = world.CommonZoneOwner(zone);
            zones.Clear();
        }

        public void ReconcileProvinceEdit(IReadOnlyList<int> changed)
            => ReconcileProvinceOwnership(World, changed, this);

        internal static void ReconcileProvinceOwnership(WorldData world, IReadOnlyList<int> changed, FlatSimulation live = null)
        {
            if (world.Nations.Count == 0 || changed.Count == 0) return;
            var affected = live?.editedProvinces ?? new HashSet<int>();
            var zones = live?.changedZones ?? new HashSet<int>();
            affected.Clear();
            for (int i = 0; i < changed.Count; i++)
            {
                int tile = changed[i], id = world.NaturalProvinces.ProvinceAt(tile), owner = world.Owner[tile];
                if (id > 0)
                {
                    affected.Add(id);
                    if (live?.ownedWater?[tile] == true)
                    {
                        live.ownedWater[tile] = false;
                        if (owner >= 0)
                        {
                            live.ownedTiles[owner]++;
                            live.AddFrontier(tile, owner);
                        }
                    }
                }
                else if (owner >= 0)
                {
                    world.Nations[owner].Refuges += world.Population[tile];
                    world.Population[tile] = 0;
                    world.Owner[tile] = -1;
                    if (live != null)
                    {
                        if (live.ownedWater?[tile] == true) live.ownedWater[tile] = false;
                        else live.ownedTiles[owner] = Math.Max(0, live.ownedTiles[owner] - 1);
                    }
                    zones.Add(world.ZoneOf(tile));
                    world.Touch(tile);
                }
                if (live == null) continue;
                foreach (var frontier in live.frontiers) frontier.Remove(tile);
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n >= 0 && world.Owner[n] >= 0 && world.NaturalProvinces.ProvinceAt(n) > 0) live.AddFrontier(n, world.Owner[n]);
                }
            }
            foreach (int id in affected)
            {
                int owner = -1;
                bool free = false;
                var members = world.NaturalProvinces.TilesOf(id);
                for (int k = 0; k < members.Count; k++)
                {
                    int held = world.Owner[members[k]];
                    if (held < 0) { free = true; continue; }
                    if (owner >= 0 && held != owner) { owner = -1; break; }
                    owner = held;
                }
                // A connected province containing both held and free land has a shared edge.
                // An empty province or one with competing historical owners stays as it is.
                if (owner >= 0 && free) Claim(world, id, owner, zones, live);
            }
            SyncZoneSummaries(world, zones);
        }

        public bool Annex(int tile, int owner)
        {
            if ((uint)tile >= World.Count || (uint)owner >= World.Nations.Count || World.Nations[owner].Food < 60) return false;
            int id = World.NaturalProvinces.ProvinceAt(tile);
            if (id == 0 || BestLand(id) < 0 || !CanAcquire(id, owner)) return false;
            Claim(id, owner);
            World.Nations[owner].Food -= 60;
            Settle(id, owner);
            return true;
        }

        void Settle(int province,int owner)
        {
            int target=BestLand(province),source=-1;
            foreach(int i in populated)if(World.Owner[i]==owner&&World.Population[i]>110&&(source<0||World.Population[i]>World.Population[source]))source=i;
            if(source<0||target<0)return;
            float settlers=Math.Min(60,World.Population[source]*.15f);World.Population[source]-=settlers;World.Population[target]+=settlers;
            World.Buildings[target]=Structure.Settlement;if(!populated.Contains(target))populated.Add(target);World.Touch(source);World.Touch(target);
        }
        public bool Build(int tile,Structure structure)
        {
            if(tile<0||tile>=World.Count||World.Owner[tile]<0||structure==Structure.None||structure==Structure.Settlement)return false;
            if(World.Buildings[tile]==Structure.Settlement)return false;
            if(structure==Structure.Bridge)
            {if(World.Water[tile]!=WaterKind.River&&World.Water[tile]!=WaterKind.Lake)return false;if(World.WaterLevel[tile]-World.Elevation[tile]>100)return false;}
            else if(!World.Habitable(tile))return false;
            if(World.Buildings[tile]==structure)return false;
            var nation=World.Nations[World.Owner[tile]];double cost=structure==Structure.Bridge?40:15;
            if(nation.Food<cost)return false;nation.Food-=cost;if(World.Buildings[tile]==Structure.Farm)farms.Remove(tile);if(structure==Structure.Farm)farms.Add(tile);World.Buildings[tile]=structure;World.Touch(tile);return true;
        }
        public void Step(float days)
        {
            if(!FMath.Finite(days)||days<=0||days>30)throw new ArgumentOutOfRangeException(nameof(days));
            var w=World;w.Day+=days;
            w.Cyclones.AdvanceTo(w,w.Day);
            Array.Clear(production,0,w.Nations.Count);Array.Clear(need,0,w.Nations.Count);
            foreach(int i in populated)
            {
                int owner=w.Owner[i];if(owner<0||w.Population[i]<=0)continue;
                float temp=w.Temperature[i*12+w.Month];float season=FMath.Clamp((temp+2)/22,0,1);
                float capacity=150+850*w.Fertility[i];
                float growth=w.Population[i]*(1-w.Population[i]/capacity)*.0009f*days;
                if(w.Nations[owner].Food<=0)growth-=w.Population[i]*.003f*days;
                w.Population[i]=Math.Max(0,w.Population[i]+growth);
                production[owner]+=w.Population[i]*(.010+.020*w.Fertility[i]*season)*days;
                need[owner]+=w.Population[i]*.016*days;
            }
            // Farm effects evaluated on owned zones, not per-frame GameObjects.
            foreach(int i in farms)
            {
                int owner=w.Owner[i];if(owner>=0&&w.Buildings[i]==Structure.Farm)
                    production[owner]+=w.Fertility[i]*3*FMath.Clamp((w.Temperature[i*12+w.Month]+3)/24,0,1)*days;
            }
            for(int c=0;c<w.Nations.Count;c++)
            {
                var n=w.Nations[c];n.Food=Math.Max(0,Math.Min(1000000,n.Food+production[c]-need[c]));n.ExpansionClock+=days;
                if(n.ExpansionClock<15)continue;n.ExpansionClock%=15;
                if(n.Food<90)continue;
                int best=-1;float score=-1;
                testedProvinces.Clear();
                foreach(int tile in frontiers[c])
                {
                    int province = w.NaturalProvinces.ProvinceAt(tile);
                    if (province == 0 || !testedProvinces.Add(province) || !CanAcquire(province, c)) continue;
                    int land = BestLand(province);
                    if (land < 0) continue;
                    float quality = w.Fertility[land] + FMath.Unit((uint)province ^ FMath.Seed(w.Seed)) * .15f;
                    if (quality > score || (quality == score && land < best)) { score = quality; best = land; }
                }
                if(best>=0)Annex(best,c);
            }
            w.Revision++;
        }
        public double TotalPopulation()
        { double p=0;foreach(int i in populated)p+=World.Population[i];foreach(var n in World.Nations)p+=n.Refuges;return p; }
    }
}
