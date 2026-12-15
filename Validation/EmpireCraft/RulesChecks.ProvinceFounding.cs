using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // Stretched provinces stress the difference between a reserved holding
    // and the shorter no-build radius round its intended seat.
    static void LongRiverBank(WorldData map)
    {
        var labels = Enumerable.Range(1, map.Count).ToArray();
        for (int x = 19; x <= 32; x++) labels[map.Index(x,16)] = labels[map.Index(19,16)];
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, map.Count + 1);
    }

    public static void ProvinceReservations()
    {
        var world = PioneerFixture(prepareMap: LongRiverBank);
        var source = world.Cities[0];
        var map = world.Map;
        int next = map.Index(19,16), west = map.Index(25,16), east = map.Index(32,16);
        Check(PioneerLand.ValidDestination(world, west, -1) && WorldOps.CanFoundAt(world, west),
            "The opposite end of the long province must initially have space and dry footing.");
        Check(WorldOps.ProvinceObstacle(world, next, source) == null, "A free long bank can be annexed.");
        var state = source.Realm.GetOrCreate().settlement = new StateSettlementData();
        state.project = new StateSettlementProject { source=source.Key, owner=source.Realm.Key, zone=east };
        foreach (bool spontaneous in new[] { false, true })
        {
            state.project.spontaneous = spontaneous;
            Check(!PioneerLand.ValidDestination(world, west, -1), "A second town cannot reserve another tip of a pending province.");
            Check(!world.CellAt(west).CanStartCityHere() && !WorldOps.CanFoundAt(world, west),
                "Administrative and spontaneous surveys must see the same reservation as pioneers.");
            Check(WorldOps.ProvinceObstacle(world, next, source) != null && !GodOps.ClaimTileByGod(world, source, next, out _),
                "Growth at the far end cannot consume the reserved seat or its province.");
            Check(world.TileCity[east] < 0 && world.CellAt(east).CanStartCityHere(),
                "A project revalidating its own site should still see clear ground.");
        }
        state.project = null;
        Check(PioneerLand.ValidDestination(world, west, -1), "Cancelling a project immediately releases its province.");
        var party = new PioneerExpedition { SourceCityId = source.Id, RealmId = source.Realm.Id, Population = 60,
            TravelMonths = 5, Route = Enumerable.Range(18,15).Select(x=>map.Index(x,16)).ToArray() };
        world.AddPioneer(party);
        Check(!PioneerLand.ValidDestination(world, west, -1) && !world.CellAt(west).CanStartCityHere() &&
            PioneerLand.ValidDestination(world, east, source.Id), "A migrating family keeps the same holding through arrival.");
        world.RemovePioneer(0);
        Check(PioneerLand.ValidDestination(world, west, -1), "A returning party releases the other side of its province.");
        Console.WriteLine("Province reservations passed");
    }

    // The near edge of the same bank fits only because there is a stream
    // between the seats. Two steps inland there is a full dry village green.
    public static void ProvinceSeatClearance()
    {
        var world = PioneerFixture(prepareMap: map =>
        {
            var labels = Enumerable.Range(1, map.Count).ToArray();
            Array.Fill(map.Fertility,.01f);
            map.Fertility[map.Index(18,16)] = .7f;
            map.Water[map.Index(20,16)] = WaterKind.River;
            for (int y = 14; y <= 17; y++)
            for (int x = 22; x <= 26; x++)
            {
                int tile = map.Index(x,y);
                map.Fertility[tile] = .7f;
                if (x >= 23 && x <= 25) labels[tile] = labels[map.Index(23,14)];
            }
            map.Fertility[map.Index(23,15)] = .94f;
            map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, map.Count+1);
        });
        var map = world.Map;
        var seat = world.Cities[0];
        int near = map.Index(23,15);
        Check(PioneerLand.ValidDestination(world,near,-1), "The narrow bank remains a legitimate fallback.");
        Check(PioneerLand.TryPlan(world,seat,out var path), "There is an open lowland within the travel budget.");
        int target = path[^1];
        Console.WriteLine($"Bank choice {target%map.Width}/{target/map.Width}, {path.Length-1} steps");
        Check(map.NaturalProvinces.ProvinceAt(target) == map.NaturalProvinces.ProvinceAt(near) &&
            target%map.Width >= 24 && target/map.Width is 15 or 16, "Choose more breathing room inside the same province.");
        Check(path.Length <= PioneerLand.MaxTravelSteps+1 && path.Distinct().Count()==path.Length &&
            path.Zip(path.Skip(1),(a,b) => SettlementGround.RoadEdge(map,a,b) &&
                Enumerable.Range(0,4).Any(k=>map.Neighbor(a,k)==b)).All(step=>step),
            "The extra approach must be a real walk without a diagonal or loop.");
        Check(PioneerLand.TryPlan(world,seat,out var replay) && path.SequenceEqual(replay), "Seat refinement must be deterministic.");
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, Enumerable.Range(1,map.Count).ToArray(), map.Count+1);
        Check(PioneerLand.TryPlan(world,seat,out var limited) && limited[^1]==near, "On a confined bank keep the legal original site.");
    }

    public static void ProvinceCapitalClearance()
    {
        var map = new WorldData(64,32,"RIVER-SEATS",TerrainPreset.Continents);
        Array.Fill(map.Water,WaterKind.DeepOcean);
        Array.Fill(map.Elevation,(short)100);
        Array.Fill(map.Climates,Koppen.Cfb);
        var labels = new int[map.Count];
        for (int y = 14; y <= 17; y++)
        for (int x = 16; x <= 26; x++)
        {
            int tile = map.Index(x,y);
            map.Water[tile] = WaterKind.Land;
            map.Fertility[tile] = .35f;
            labels[tile] = x >= 23 && x <= 25 ? map.Index(23,14) : tile;
        }
        map.Water[map.Index(20,16)] = WaterKind.River;
        int first=map.Index(18,16), crowded=map.Index(23,15), open=map.Index(24,15);
        map.Fertility[first] = 1;
        map.Fertility[crowded] = .94f;
        map.Fertility[open] = .86f;
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, map.Count+1);
        var world = new EmpireWorld(map,123);
        EmpireBootstrap.Seed(world,2,2);
        Console.WriteLine("Capital plots " + string.Join(", ",world.Cities.Select(c=>$"{c.Tile%map.Width}/{c.Tile/map.Width}")));
        Check(world.Cities.Count == 2 && world.Realms.Count == 2 &&
            world.Cities[0].Tile == first && world.Cities[1].Tile == open, "A second opening capital should use the interior of its chosen bank.");
    }

    public static void ProvinceFarmClearance()
    {
        var world = PioneerFixture(prepareMap: map =>
        {
            var labels = Enumerable.Range(1,map.Count).ToArray();
            for (int y = 16; y <= 18; y++)
            for (int x = y == 16 ? 18 : 21; x <= 23; x++)
                labels[map.Index(x,y)] = labels[map.Index(18,16)];
            map.Fertility[map.Index(21,18)] = .93f;
            map.NaturalProvinces = NaturalProvinceMap.Restore(map,labels,map.Count+1);
        });
        var capital = world.Cities[0];
        SettlementGround.FoundOpeningVillages(world);
        var village = RuralSettlementSystem.Save().Single();
        int seat = world.Map.Index(village.x,village.y);
        Console.WriteLine($"Opening village {village.x}/{village.y}");
        Check(world.CityAt(seat)==capital && world.RealmAt(seat)==capital.Realm &&
            world.Distance(capital.Tile,seat)>3.9f, "Place the farm on comparable open land in the original holding when available.");
    }

    public static void ProvinceVillageOwner()
    {
        var first = PioneerFixture(prepareMap: PartitionPlain);
        var world = PioneerFixture(prepareMap: PartitionPlain);
        var home = world.Cities[0];
        int near = world.Map.Index(20,16);
        WorldOps.ClaimTile(world,home,near);
        Check(ProvinceSettlementSystem.FoundSubordinateInCapital(world, first.Cities[0], near, out _) == null,
            "A stale seat from a previous game cannot place a village in a different world with the same numeric IDs.");
        var farm = ProvinceSettlementSystem.FoundSubordinateInCapital(world, home, near, out _);
        Check(farm != null && RuralSettlementSystem.CityOf(farm) == home && world.RealmAt(near) == home.Realm,
            "A new village must be in a province of its actual parent realm.");
        var foreign = EmpireBootstrap.FoundHouse(world,world.Map.Index(40,16)).Capital;
        farm.founded = -1;
        Check(!ProvinceSettlementSystem.TryPromoteSubordinate(world, foreign, farm) && farm.stage == 0,
            "Only the present owner can evolve this village.");
        Check(ProvinceSettlementSystem.TryPromoteSubordinate(world,home,farm), "Legitimate growth remains possible.");
        Console.WriteLine("Province village ownership passed");
    }
}
