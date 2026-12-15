using System;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum FarmAnimal : byte { Cattle, Sheep, Goat, Horse, Hen }

    // Each city's population record already owns a fractional herd. The farmer's
    // clock is the same persisted month as the field crews. No camera, per-head
    // entities or extra slot in the terrain or empire binary is needed.
    public static class CityLivestock
    {
        const int HouseholdReserve=12;
        static CityPopulationData Existing(City c) =>
            ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(c,out var entry) ? entry.population : null;
        public static int Head(City c)
        {
            if (c?.Record==null || !PortedSystems.Enabled || c.World!=EmpireWorld.Current) return 0;
            float herd=Existing(c)?.herd ?? 0;
            return herd>0 && herd<10001 ? (int)herd : 0;
        }

        public static FarmAnimal MainStock(City c)
        {
            var map=c.World.Map;
            var biome=map.Biomes[c.Tile];
            if (biome==Biome.Desert || biome==Biome.Alpine || map.Facts?.AnnualRain[c.Tile]<280)
                return FarmAnimal.Goat;
            if (biome is Biome.Steppe or Biome.Taiga or Biome.Tundra) return FarmAnimal.Sheep;
            return FarmAnimal.Cattle;
        }

        // This composition is a visual sample of an aggregate, not independent
        // horses or poultry that could also be sold from the same stock.
        public static FarmAnimal Kind(City c,int index) => (index%9) switch
        {
            1 => MainStock(c)==FarmAnimal.Sheep ? FarmAnimal.Goat : FarmAnimal.Sheep,
            2 or 3 => FarmAnimal.Hen,
            4 => FarmAnimal.Horse,
            6 => FarmAnimal.Goat,
            _ => MainStock(c)
        };

        static float Unit(float v) => v>0 ? Math.Min(1,v) : 0;

        internal static void Settle(EmpireWorld w, FlatHarvestState stores)
        {
            if (!PortedSystems.Enabled || w!=EmpireWorld.Current || w.Month<1) return;
            var map=w.Map;
            int season=(w.Month-1)%12;
            foreach (var c in w.Cities)
            {
                if (!c.Alive || c.Realm?.Alive!=true || c.Record==null || c.Tiles.Count==0 ||
                    (uint)c.Tile>=map.Count || c.Population<1) continue;
                var data=Existing(c);
                float herd=data?.herd ?? 0;
                if (!(herd>=0 && herd<=10000)) { data.herd=0; continue; }
                int t=c.Tile;
                if (map.Water[t]!=WaterKind.Land || map.Biomes[t] is Biome.Water or Biome.Snow)
                {
                    if (data!=null) data.herd=0;
                    continue;
                }

                // A planted holding or pastoral village is needed for the first
                // breeding stock. A fallow rotation doesn't evict an existing herd.
                bool farm=stores.GatheringFarms.TryGetValue(c.Id,out var field) &&
                    (!double.IsNaN(field.Sown[0]) || !double.IsNaN(field.Sown[1]) || !double.IsNaN(field.Sown[2]));
                bool bin=stores.Cities.TryGetValue(c.Id,out var stock);
                int spare=bin ? Math.Max(0,stock.Grain-HouseholdReserve) : 0;
                if (herd==0 && spare<6) continue;
                float pastures=AnimalHusbandrySystem.Pastures(c);
                if (herd==0 && !farm && !(pastures>0)) continue;
                float rain=Unit(map.Facts.AnnualRain[t]/550);
                float soil=Unit(map.Fertility[t]);
                float grass=map.Biomes[t] switch
                {
                    Biome.Grassland=>1, Biome.Steppe=>.88f, Biome.Wetland=>.60f,
                    Biome.Desert=>.18f, Biome.Alpine or Biome.Tundra=>.32f,
                    _ => .66f
                };
                float paddocks=Math.Min(36,6+(float)c.Population*.013f);
                float capacity=Math.Clamp((paddocks+pastures*AnimalHusbandrySystem.HerdPerPasture)
                    *(.25f+.36f*grass+.32f*soil+.24f*rain),3f,10000f);
                float air=map.Temperature[t*12+season];
                float growing=Unit((air+1)/12)*Unit((44-air)/12);
                float forage=growing*Unit(.38f+.3f*grass+.38f*rain+.18f*soil);
                bool isolated=OverlandEconomyDirector.IsCityUnderAttack(w,c);
                if (isolated) forage=0;

                if (herd<2 && !isolated && spare>=6 && (farm || pastures>0))
                {
                    int heads=Math.Min(spare/3,Math.Clamp((int)(capacity*.36f),2,10));
                    Spend(stock,stores,c,heads*3);
                    herd+=heads;
                    data??=CityPopulationSystem.Get(c);
                }
                if (data==null) continue;
                // A winter in the barn consumes grain; the last household ration
                // is not for sale. A shortfall causes attrition, never free meat.
                int feed=(int)Math.Ceiling((1-forage)*herd/6);
                int supplied=bin?Math.Min(feed,Math.Max(0,stock.Grain-HouseholdReserve)):0;
                if (supplied>0) Spend(stock,stores,c,supplied);
                float shortage=feed>0?(1-forage)*(feed-supplied)/feed:0;
                if (shortage>0) herd*=1-.17f*shortage;
                else if (herd>=2 && !isolated) herd*=1+.068f*forage;
                herd=Math.Min(herd,capacity);
                if (!isolated && shortage==0 && herd>=capacity*.92f && herd>=5)
                {
                    int mature=Math.Max(1,(int)(herd-capacity*.78f));
                    herd-=mature;
                    // A herd uses the capital's combined pastures. Its sale
                    // goes to the nearest actual holding where one exists.
                    var ranch=ProvincialEconomy.PreferredHolding(c,LivelihoodSystem.Pasture);
                    int source=ranch!=null ? map.Index(ranch.x,ranch.y) : t;
                    ProvincialEconomy.Receive(c,source,new TownCargo{Meat=mature*3,Pelts=mature},herd:true);
                }
                data.herd=herd>=1 ? herd : 0;
            }
        }

        static void Spend(HarvestStockpile stock, FlatHarvestState stores, City c, int grain)
        {
            stock.Grain-=grain;
            // The upper-level figures can also contain independent village
            // deliveries. Old saves and transfers may not have a realm total.
            if (stores.Realms.TryGetValue(c.Realm.Id,out var realm))
                realm.Grain=Math.Max(0,realm.Grain-grain);
            stores.Camp.Grain=Math.Max(0,stores.Camp.Grain-grain);
        }
    }
}
