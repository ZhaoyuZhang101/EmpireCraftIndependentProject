using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // Old job reservations only held twelve days per leg. In a full district
    // one path can be much longer, and TileCity is not a proximity ordering.
    public static void DistrictWorkCrews()
    {
        checks=0;
        const int y=16;
        void Survey(bool closeCopse,bool backwards)
        {
            var map=new WorldData(64,32,"two timber stands",TerrainPreset.Continents);
            for(int t=0;t<map.Count;t++)
            {
                map.Water[t]=WaterKind.Land;
                map.Elevation[t]=map.WaterLevel[t]=100;
                map.Biomes[t]=Biome.Grassland;
                map.Climates[t]=Koppen.Cfb;
                map.DrainOrder[t]=t;
                for(int m=0;m<12;m++) map.Temperature[t*12+m]=17;
            }
            FlatTerrainAnalysis.Build(map,default,false);
            map.NaturalProvinces=NaturalProvinceMap.Build(map,default);
            var world=new EmpireWorld(map,84);
            var owner=new Realm{Id=0,Name="林",World=world};
            var city=new City{Id=0,Tile=map.Index(8,y),Population=1100,World=world,Realm=owner};
            world.Cities.Add(city);
            for(int i=0;i<=10;i++)
            {
                int x=8+(backwards?10-i:i), t=map.Index(x,y);
                world.TileCity[t]=city.Id;
                city.Tiles.Add(t);
                map.Facts.Trees[t]=TreeSpecies.Pine;
                map.Facts.Vegetation[t]=VegetationCover.BorealForest;
                map.Facts.Canopy[t]=x>=16 || closeCopse && x<=9 ? 1f : 0f;
            }
            var ledger=FlatHarvestResources.Of(map);
            foreach(int tile in city.Tiles)ledger.SyncTileFromFacts(map,tile,false);
            var workers=new List<GatheringWorkerView>();
            GatheringWorkerView Worker(double day)
            {
                CityGatheringSites.CollectWorkers(city,day,workers);
                return workers.Single(w=>w.Kind==CityWorkKind.Wood);
            }
            CityGatheringSites.AdvanceWorld(world,0);
            var start=Worker(0);
            var trip=ledger.GatheringTrips[start.Id];
            int source=trip.SourceTile%map.Width;
            Console.WriteLine($"TIMBER near={closeCopse} reverse={backwards} x={source} shift={trip.WorkDay:F3} return={trip.ReturnDay:F3}");
            if(closeCopse)
            {
                Check(source<=9,"owned tile enumeration sent a forester past a reachable stand");
                return;
            }
            Check(source>=16 && trip.Road.Length>=9,"a remote forest must own a continuous route");
            double Distance(GatheringWorkerView a,GatheringWorkerView b)
            {
                double east=(a.Longitude-b.Longitude)*Math.Cos(.5*(a.Latitude+b.Latitude));
                double north=a.Latitude-b.Latitude;
                return Math.Sqrt(east*east+north*north)*map.Width/(2*Math.PI*DistrictFootprint.TilesPerMetre);
            }
            double second=1d/FlatSolarClock.SecondsPerDayAtNormalSpeed;
            double walk=Distance(start,Worker(second));
            Check(Math.Abs(walk-CityGatheringSites.WalkingMetresPerSecond)<.02,$"distance cap accelerated outbound worker to {walk:F3} m/s");
            int pickup=(int)Math.Ceiling(trip.FetchDay), delivery=(int)Math.Ceiling(trip.ReturnDay);
            CityGatheringSites.AdvanceWorld(world,pickup);
            int load=trip.Cargo.Wood;
            Check(trip.Fetched && load>0 && ledger.CityStock(0).Wood==0,"far stand was credited at pickup");
            var a=Worker(delivery-2*second);
            var b=Worker(delivery-second);
            double haul=Distance(a,b);
            Check(a.Phase==WorkPhase.Returning && b.Cargo.Wood==load &&
                Math.Abs(haul-CityGatheringSites.HaulingMetresPerSecond)<.02,$"distance cap accelerated haulage to {haul:F3} m/s");
            CityGatheringSites.AdvanceWorld(world,delivery-second);
            Check(ledger.CityStock(0).Wood==0,"cargo arrived before its worker");
            CityGatheringSites.AdvanceWorld(world,delivery);
            CityGatheringSites.AdvanceWorld(world,delivery);
            Check(ledger.CityStock(0).Wood==load && ledger.RealmStock(owner.Id).Wood==load && ledger.Camp.Wood==load,
                "far timber must arrive exactly once at the booked tick");
            Console.WriteLine($"TIMBER walk={walk:F3} haul={haul:F3} delivery={delivery} wood={load}");
        }
        Survey(false,true);
        Survey(true,true);
        Survey(true,false);
        Console.WriteLine($"District work crews PASS | {checks} checks");
    }
}
