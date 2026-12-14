using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void CityGatheringSources()
    {
        checks=0;
        var map=FlatGenerator.Generate(128,64,"ee fields forest herds",TerrainPreset.Continents,default);
        map.Day=212;
        int seat=-1;
        for(int tile=0;tile<map.Count && seat<0;tile++)
        {
            if(!Land.KindOf(map,tile).CanBeFarm || !SettlementGround.RoadTile(map,tile))continue;
            int ripe=0,trees=0;
            for(int slot=0;slot<FlatPhysicalTrees.SlotsPerTile;slot++)
                if(FlatPhysicalTrees.TryGet(map,tile,slot,out var tree) && !tree.IsStump)
                { trees++; if(tree.FruitReady)ripe++; }
            if(ripe>0 && trees>=2 && SettlementGround.TryFooting(map,tile,false,out _))seat=tile;
        }
        Check(seat>=0,"A real ripe forest next to arable ground");
        var world=new EmpireWorld(map,250);
        var owner=new Realm{Id=0,Name="林",World=world};
        var city=new City{Id=0,Tile=seat,Name="林场",Population=1700,World=world,Realm=owner};
        world.Cities.Add(city);world.TileCity[seat]=0;city.Tiles.Add(seat);
        map.Wildlife.Clear();
        map.Wildlife.Add(new WildlifeActor {Id=600,Species=WildlifeSpecies.Deer,HomeTile=seat,GoalTile=seat,X=seat%map.Width+.5,Y=seat/map.Width+.5,Facing=1,RandomState=12});
        var mining=new City {Id=1,Name="矿镇",Population=2100,World=world,Realm=owner};
        bool foundOre=false;
        for(int t=0;t<map.Count && !foundOre;t++)
        {
            if(world.TileCity[t]>=0 || !Land.KindOf(map,t).Rocks || !SettlementGround.RoadTile(map,t))continue;
            mining.Tile=t; mining.Tiles.Clear(); mining.Tiles.Add(t);
            if(!CityAnswers.LandYields(mining,"gold") || !CityAnswers.LandYields(mining,"common_metals"))continue;
            world.TileCity[t]=mining.Id; world.TerritoryRevision++;
            foundOre=CityGatheringSites.TryFind(mining,GatheringKind.Gold,out _) && CityGatheringSites.TryFind(mining,GatheringKind.Iron,out _);
            if(!foundOre)world.TileCity[t]=-1;
        }
        Check(foundOre,"Owned gold and iron deposits with accessible approaches");
        world.Cities.Add(mining);
        var state=FlatHarvestResources.Of(map);
        var stock=state.CityStock(0);
        CityGatheringSites.AdvanceWorld(world,0);
        var workers=new List<GatheringWorkerView>();
        CityGatheringSites.CollectWorkers(city,0,workers);
        foreach (var expected in new[]{CityWorkKind.Grain,CityWorkKind.Fruit,CityWorkKind.Wood,CityWorkKind.Hunt})
            Check(workers.Count(w=>w.Kind==expected && w.Phase==WorkPhase.Outbound)==1,"Dispatched real "+expected+" crew");
        var mineWorkers=new List<GatheringWorkerView>();
        CityGatheringSites.CollectWorkers(mining,0,mineWorkers);
        Check(mineWorkers.Any(w=>w.Kind==CityWorkKind.Gold) && mineWorkers.Any(w=>w.Kind==CityWorkKind.Iron),"Separate workers depart for real gold and iron sites");
        Check(stock.Grain==0 && stock.Wood==0 && stock.Fruit==0 && stock.Meat==0,"Dispatch cannot credit food or timber");
        var row=workers.Single(w=>w.Kind==CityWorkKind.Grain);
        Check(CityGatheringSites.FieldLocation(city,row.Target,out var xBed,out var yBed) &&
            xBed==row.SourceLongitude && yBed==row.SourceLatitude &&
            !CityGatheringSites.FieldLocation(city,-1,out _,out _) && !CityGatheringSites.FieldLocation(city,3,out _,out _),
            "Only the three working field sites are visible to presentation");
        var treeTrip=state.GatheringTrips[workers.Single(w=>w.Kind==CityWorkKind.Wood).Id];
        var fruitTrip=state.GatheringTrips[workers.Single(w=>w.Kind==CityWorkKind.Fruit).Id];
        int treeSlot=treeTrip.Target,berries=fruitTrip.Target;
        Check(treeSlot!=berries,"A logger leaves the reserved fruit tree to its picker");
        Check(workers.Single(w=>w.Kind==CityWorkKind.Wood).Target==treeSlot &&
            workers.Single(w=>w.Kind==CityWorkKind.Fruit).Target==berries &&
            workers.All(w=>w.SourceTile==seat && w.JourneyFraction==0),"View retains actual targets, starts at the depot");
        bool sow=false,reap=false,working=false;
        void Inspect(double day)
        {
            CityGatheringSites.CollectWorkers(city,day,workers);
            foreach(var w in workers)
            {
                if(w.JourneyFraction<0 || w.JourneyFraction>1 || double.IsNaN(w.JourneyFraction))
                    throw new Exception("Walking fraction outside route");
                if(w.Phase!=WorkPhase.Working)continue;
                working=true;
                if(w.Kind!=CityWorkKind.Grain)continue;
                if(w.Harvesting)reap=true;else sow=true;
            }
        }
        Inspect(.98);
        for(int day=1;day<=17;day++)
        {
            map.Day=212+day; Inspect(day-.02);
            CityGatheringSites.AdvanceWorld(world,day);
        }
        Check(stock.Fruit>0 && stock.Wood>0 && stock.Meat==140 && stock.Pelts==2, "Food, logs and game delivered after round trips");
        Check(!map.Wildlife.Any(a=>a.Id==600) && FlatPhysicalTrees.TryGet(map,seat,treeSlot,out var stump) && stump.IsStump &&
            !FlatPhysicalTrees.TryGatherFruit(map,seat,berries,out _),"Actual tree, fruit and prey are consumed once");
        var oreStock=state.CityStock(mining.Id);
        Check(oreStock.Gold>0 && oreStock.Iron>0 && state.RealmStock(owner.Id).Gold==oreStock.Gold,"Ore types enter local and national reserves separately");
        Check(stock.Grain==0 && CityGatheringSites.Farm(city).Sown.Any(d=>!double.IsNaN(d)),"Farm must first sow and grow before harvesting");
        for(int day=18;day<=54;day++)
        {
            map.Day=212+day; Inspect(day-.02);world.Month=day/30;CityGatheringSites.AdvanceWorld(world,day);
        }
        Check(sow && reap && working,"Field crews use the saved sowing calendar to distinguish sowing from harvest");
        Check(stock.Grain>0 && state.Camp.Grain==stock.Grain+oreStock.Grain,"Mature grain is carried to the granary");
        CheckRoadsideTrees(map);
        Console.WriteLine($"Farm/forage/forest/herd PASS | {checks} checks | actual fruit and stump, consumed animal, sown field and granary");
    }

    static void CheckRoadsideTrees(WorldData map)
    {
        for (int tile=0;tile<map.Count;tile++)
        {
            int west=map.Neighbor(tile,0),east=map.Neighbor(tile,1);
            if (map.Water[tile]!=WaterKind.Land || map.Water[east]!=WaterKind.Land || map.Water[west]!=WaterKind.Land ||
                map.Buildings[tile]!=Structure.None || map.Buildings[east]!=Structure.None) continue;
            int verge=-1, lane=-1;
            for (int slot=0;slot<FlatPhysicalTrees.SlotsPerTile;slot++)
            {
                if (!FlatPhysicalTrees.TryGet(map,tile,slot,out var tree) || tree.IsStump) continue;
                double x=(tree.Longitude/(2*Math.PI)+.5)*map.Width - (tile%map.Width+.5);
                double y=(tree.Latitude/Math.PI+.5)*map.Height - (tile/map.Width+.5);
                if (x>.04 && Math.Abs(y)<.016) lane=slot;
                if (Math.Abs(y)>.17 && Math.Abs(x*Math.Cos(tree.Latitude))>.08) verge=slot;
            }
            if (lane<0 || verge<0) continue;
            var road=RoadConstructionProject.Create(1,map,0,1,"西","东","林","Huaxia",new[]{west,tile,east});
            road.Tick(map,180);
            Check(road.Completed && map.Buildings[tile]==Structure.Road && !FlatPhysicalTrees.TryGet(map,tile,lane,out _),
                "A finished road clears a trunk growing on its carriageway");
            Check(FlatPhysicalTrees.TryGet(map,tile,verge,out var standing) && !standing.IsStump &&
                FlatPhysicalTrees.TryCut(map,tile,verge,out int logs) && logs>0 && FlatPhysicalTrees.TryGet(map,tile,verge,out var stump) && stump.IsStump,
                "A roadside tree survives road construction and yields logs from its original slot");
            return;
        }
        throw new InvalidOperationException("No forest with trunks on both a road and its verge");
    }
}
