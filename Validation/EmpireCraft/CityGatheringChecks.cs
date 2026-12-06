using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void CityGathering()
    {
        checks = 0;
        var map = new WorldData(64, 32, "gathering shore", TerrainPreset.Continents);
        for (int i = 0; i < map.Count; i++)
        {
            bool sea = i % map.Width >= 34;
            map.Water[i] = sea ? WaterKind.ShallowOcean : WaterKind.Land;
            map.Elevation[i] = sea ? (short)-50 : (short)1100;
            map.WaterLevel[i] = sea ? (short)0 : map.Elevation[i];
            map.Biomes[i] = sea ? Biome.Water : Biome.Grassland;
            map.Climates[i] = Koppen.Cfb;
            map.DrainOrder[i] = i;
            for (int month = 0; month < 12; month++) map.Temperature[i * 12 + month] = 16;
        }
        FlatTerrainAnalysis.Build(map, default, false);
        var core = new EmpireWorld(map, 123);
        var realm = new Realm { Id = 0, World = core };
        var port = new City { Id = 0, Tile = map.Index(33, 16), Population = 2700, World = core, Realm = realm };
        var inland = new City { Id = 1, Tile = map.Index(12, 12), Population = 600, World = core, Realm = realm };
        foreach (var c in new[] {port, inland}) { core.Cities.Add(c); core.TileCity[c.Tile] = c.Id; c.Tiles.Add(c.Tile); }
        Check(CityGatheringSites.TryFind(port, GatheringKind.Stone, out var quarry) && quarry.Tile == port.Tile, "Quarry on owned rock");
        Check(CityGatheringSites.TryFind(port, GatheringKind.Fish, out var coast) && coast.WaterTile >= 0, "Surveyed dock and fishing ground");
        Check(!CityGatheringSites.TryFind(inland, GatheringKind.Fish, out _), "An inland city cannot build a fishing fleet");
        Check(CityGatheringSites.TryFind(port, GatheringKind.Gold, out _) == CityAnswers.LandYields(port, "gold") &&
              CityGatheringSites.TryFind(port, GatheringKind.Iron, out _) == CityAnswers.LandYields(port, "common_metals"), "Actual ore geology");
        var ledger = FlatHarvestResources.Of(map);
        var local = ledger.CityStock(port.Id);
        var nearLoad = CityGatheringSites.TakeMinerals(port, GatheringKind.Stone, quarry, 3);
        Check(nearLoad.Stone == 3 && local.Stone == 0, "A foreground miner owns its load until delivery");
        CityGatheringSites.AdvanceFishing(port,0,false);
        Check(!CityGatheringSites.HasDock(port) && !CityGatheringSites.TryGetFishingBoat(port,out _), "A shoreline without supplies does not create a boat");
        FlatHarvestResources.StoreCargo(map,realm.Id,port.Id,new TownCargo {Wood=40});
        CityGatheringSites.AdvanceWorld(core,0);
        var workers=new System.Collections.Generic.List<GatheringWorkerView>();
        GatheringWorkerView Miner(City c,double day)
        {
            CityGatheringSites.CollectWorkers(c,day,workers);
            return workers.Single(v=>v.Kind==CityWorkKind.Stone);
        }
        var start=Miner(port,0);
        Check(start.Phase==WorkPhase.Outbound && start.Count>=1 && start.Longitude==start.HomeLongitude && start.Cargo.IsEmpty, "A new map dispatches visible miners on the first day");
        Check(CityGatheringSites.HasDock(port) && !CityGatheringSites.TryGetFishingBoat(port,out _), "A paid dock precedes the boat");
        CityGatheringSites.AdvanceWorld(core,1);
        var moving=Miner(port,1);
        Check(moving.Longitude!=start.Longitude && moving.Longitude!=start.SourceLongitude && moving.Cargo.IsEmpty,"Miner walks between warehouse and worksite");
        var trip=ledger.GatheringTrips[start.Id];
        int working=(int)Math.Ceiling(trip.WorkDay);
        CityGatheringSites.AdvanceWorld(core,working);
        Check(Miner(port,working).Phase==WorkPhase.Working && local.Stone==0,"At the rock, work precedes pickup");
        int returning=(int)Math.Ceiling(trip.FetchDay);
        CityGatheringSites.AdvanceWorld(core,returning);
        var loadedMiner=Miner(port,returning);
        Check(loadedMiner.Phase==WorkPhase.Returning && loadedMiner.Cargo.Stone>0 && local.Stone==0,"Visible returning miner carries actual uncredited ore");
        Check(CityGatheringSites.TryGetFishingBoat(port,out var boat) && boat.Phase==BoatPhase.Returning && boat.Cargo>0 && local.Fish==0,"Fishing boat carries its first catch at sea");
        Check(FlatTerrainAnalysis.AreaWater(FlatGeographicSurface.WaterAt(map,new FlatSeaPoint(boat.Longitude*180/Math.PI,boat.Latitude*180/Math.PI))),"Boat is over rendered water");
        map.Day=returning;
        var file=FlatSave.Encode(map);
        var copy=FlatSave.Decode(file);
        if(copy.Facts==null)FlatTerrainAnalysis.Build(copy,default,false);
        Check(FlatSave.Encode(copy).SequenceEqual(file),"Warehouse, boat and moving crew round trip byte-exactly");
        var other=new EmpireWorld(copy,123);
        var otherRealm=new Realm {Id=0,World=other};
        var restored=new City{Id=port.Id,Tile=port.Tile,Realm=otherRealm,World=other,Population=port.Population};
        restored.Tiles.Add(port.Tile); other.Cities.Add(restored); other.TileCity[port.Tile]=restored.Id;
        var loadedStock=FlatHarvestResources.Of(copy);
        Check(CityGatheringSites.TryGetFishingBoat(restored,out var savedBoat) && savedBoat.Cargo==boat.Cargo &&
              Miner(restored,returning).Cargo.Stone==loadedMiner.Cargo.Stone && loadedStock.Camp.Fish==0 && loadedStock.Camp.Stone==0,
              "Restoring a trip keeps its cargo in transit");
        var runner=new EmpireRunner(other,1000.25);
        Check(Math.Abs(runner.MapMonth(1000.25)*EmpireRunner.DaysPerMonth-returning)<.00001,"Normal load restores the sub-month trip clock");
        CityGatheringSites.SetLocalCrew(restored,true);
        int arrive=(int)Math.Ceiling(trip.ReturnDay);
        runner.Frame(1000.25+arrive-returning);
        runner.Frame(1000.25+arrive-returning);
        local=loadedStock.CityStock(restored.Id);
        Check(local.Stone==loadedMiner.Cargo.Stone && loadedStock.RealmStock(0).Stone==local.Stone && loadedStock.Camp.Stone==local.Stone,
              "A return arriving through a zoom handoff deposits once in all warehouse views");
        Check(local.Fish==boat.Cargo && loadedStock.Camp.Fish==local.Fish,"Boat returned to dock and credited its catch just once");
        var remainder=CityGatheringSites.TakeMinerals(restored,GatheringKind.Stone,quarry,100);
        Check(remainder.Stone+nearLoad.Stone+loadedMiner.Cargo.Stone==30 && CityGatheringSites.TakeMinerals(restored,GatheringKind.Stone,quarry,1).IsEmpty,
            "Foreground and background miners share the saved six-crew shift limit");
        CityGatheringSites.SetLocalCrew(restored,false);
        Console.WriteLine($"City gathering PASS | {checks} checks | real shore, geology, map worker/boat, charge on pickup, deposit on return, save and zoom handoff");
    }
}
