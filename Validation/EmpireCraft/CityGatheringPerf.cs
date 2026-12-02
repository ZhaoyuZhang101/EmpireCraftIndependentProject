using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void CityGatheringPerf()
    {
        var map=FlatGenerator.Generate(256,128,"gathering-300",TerrainPreset.Continents,default);
        var world=new EmpireWorld(map,4321);
        var rim=new List<int>();
        var realm=new Realm{Id=0,World=world,Name="海陆"}; world.Realms.Add(realm); world.LiveRealms.Add(realm);
        foreach(int tile in Enumerable.Range(0,map.Count).Where(world.Settleable).OrderBy(i=>FMath.Hash((uint)i)))
        {
            if(world.Cities.Count>=300)break;
            if(world.TileCity[tile]>=0)continue;
            var city=new City{Id=world.Cities.Count,Name="邑"+world.Cities.Count,Tile=tile,Population=1200,Realm=realm,World=world};
            world.Cities.Add(city); realm.Cities.Add(city); world.TileCity[tile]=city.Id; city.Tiles.Add(tile);
            rim.Clear(); rim.Add(tile);
            for(int i=0;i<rim.Count && rim.Count<12;i++)for(int dir=0;dir<4 && rim.Count<12;dir++)
            {
                int near=map.SphereNeighbor(rim[i],dir);
                if(world.TileCity[near]>=0 || !world.Settleable(near))continue;
                rim.Add(near);world.TileCity[near]=city.Id;city.Tiles.Add(near);
            }
            FlatHarvestResources.StoreCargo(map,realm.Id,city.Id,new TownCargo{Wood=24});
        }
        if(world.Cities.Count!=300)throw new Exception("300-city fixture");
        world.TerritoryRevision++;
        var watch=Stopwatch.StartNew();
        CityGatheringSites.AdvanceWorld(world,0); double first=watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        for(int day=1;day<30;day++){map.Day=day;CityGatheringSites.AdvanceWorld(world,day);}
        double days=watch.Elapsed.TotalMilliseconds;
        watch.Restart();world.Month=1;map.Day=30;CityGatheringSites.AdvanceWorld(world,30);double month=watch.Elapsed.TotalMilliseconds;
        watch.Restart();world.Month=2;map.Day=60;CityGatheringSites.AdvanceWorld(world,60);double catchUp=watch.Elapsed.TotalMilliseconds;
        watch.Restart();for(int i=0;i<1000;i++)CityGatheringSites.AdvanceWorld(world,60);double idle=watch.Elapsed.TotalMilliseconds;
        var state=FlatHarvestResources.Of(map);
        Console.WriteLine($"Gathering 300 cities, {world.Cities.Sum(c=>c.Tiles.Count)} tiles: cold {first:F1} ms, 29 daily {days:F1} ms, month edge {month:F1} ms, 30-day catchup {catchUp:F1} ms, 1000 idle {idle:F1} ms. Active {state.GatheringTrips.Values.Count(t=>t.SourceTile>=0)}, docks {state.FishingFleets.Count}.");
    }
}
