#if UNITY_EDITOR
using System;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownGatheringWorkValidation
    {
        // Runs on an isolated bare map; no wall/gate state, saves or selection in the
        // open game are changed. Uses the same bounded street paths and worker ticks as play.
        public static void Run()
        {
            var map=new WorldData(64,32,"stone workers",TerrainPreset.Continents);
            for(int i=0;i<map.Count;i++)
            {
                map.Elevation[i]=map.WaterLevel[i]=1100; map.Biomes[i]=Biome.Grassland;
                map.DrainOrder[i]=i; map.Climates[i]=Koppen.Cfb;
            }
            int tile=map.Index(32,16);
            var core=new EmpireWorld(map,130);
            var city=new City {Id=0,Tile=tile,World=core,Population=80,Name="石场"};
            core.Cities.Add(city); core.TileCity[tile]=city.Id; city.Tiles.Add(tile);
            TownDevelopmentRegression.Check(SettlementGround.TryFooting(map,tile,false,out var ground),"Dry quarry town");
            var site=new TownSite(0,tile,city.Name,"",false,1,ground,city);
            var root=new GameObject("near mining validation");
            try
            {
                using var nav=new TownAstarNavigation(root.transform);
                TownSettlement Open()
                {
                    var t=new TownSettlement(site.Name,Vector2.zero,true,false,site.Key);
                    t.BindWorksite(map,site,-1,city.Id); return t;
                }
                var town=Open();
                nav.BindTown(town);
                var stock=FlatHarvestResources.Of(map).CityStock(city.Id);
                bool outbound=false,working=false;
                TownSettlement.Resident carrier=null;
                for(int i=0;i<4200 && carrier==null;i++)
                {
                    nav.BeginResidentFrame(3); town.Tick(.08f,.5,1);
                    foreach(var person in town.People)
                    {
                        if(person.Task==TownSettlement.Activity.Quarry)
                        {
                            outbound|=person.Walking;
                            working|=person.WorkingAtSource;
                        }
                        if(person.Carrying.Stone>0)carrier=person;
                    }
                }
                TownDevelopmentRegression.Check(outbound && working && carrier!=null && stock.Stone==0 && nav.ResidentPathsFound>0,
                    "A real resident must walk to the surveyed quarry and work before acquiring its load");
                string identity=carrier.Name; int index=carrier.Index, amount=carrier.Carrying.Stone;
                var bytes=town.CaptureWork();
                TownDevelopmentRegression.Check(BitConverter.ToInt32(bytes,0)==0x39574E54,"Versioned local mineral carrier save");
                nav.UnbindTown(town);
                var restored=Open(); restored.RestoreWork(bytes); nav.BindTown(restored);
                carrier=restored.People[index];
                TownDevelopmentRegression.Check(carrier.Name==identity && carrier.Carrying.Stone==amount && carrier.Task==TownSettlement.Activity.Unload && stock.Stone==0,
                    "Reloaded A* carrier keeps its undelivered stone");
                int delivered=0;
                for(int i=0;i<2400 && carrier.Carrying.Stone>0;i++)
                {
                    var loads=restored.People.Select(p=>p.Carrying.Stone).ToArray();
                    nav.BeginResidentFrame(3); restored.Tick(.08f,.5,1);
                    for(int n=0;n<loads.Length;n++)if(loads[n]>0 && restored.People[n].Carrying.IsEmpty)delivered+=loads[n];
                    TownDevelopmentRegression.Check(stock.Stone==delivered,"Warehouse changes only when a returning miner reaches the hall");
                }
                TownDevelopmentRegression.Check(carrier.Carrying.IsEmpty && delivered>=amount,"A* miner could not return to the civic receiving door");
                nav.UnbindTown(restored);
                Debug.Log($"EE NEAR GATHERING PASS | routed quarry work, {identity}, carried {amount}, saved/reloaded, delivered {delivered} at town centre");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
#endif
