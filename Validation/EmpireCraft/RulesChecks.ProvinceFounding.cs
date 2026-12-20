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

        // Neither plot can fit a full town belt in this narrow province.
        // Leave at least another street's width where both choices are legal.
        var bend = PioneerFixture(prepareMap: m =>
        {
            var labels=Enumerable.Range(1,m.Count).ToArray();
            labels[m.Index(23,14)] = labels[m.Index(23,16)] = labels[m.Index(23,15)];
            m.Water[m.Index(20,15)] = m.Water[m.Index(20,16)] = WaterKind.River;
            m.NaturalProvinces=NaturalProvinceMap.Restore(m,labels,m.Count+1);
        });
        int wider = bend.Map.Index(23,14);
        Check(PioneerLand.ValidDestination(bend,near,-1) && PioneerLand.ValidDestination(bend,wider,-1),
            "Both parcels on the far side of the bend must have sufficient space.");
        Check(SettlementGround.TryFooting(bend.Map,near,false,out var original), "The near bank must be dry.");
        Check(SettlementSpacing.Town(bend,near,original,null,null,out var tight,out double gap) && tight,
            "The available berth at the bend is less than three quarters of a full belt.");
        int choice = PioneerLand.InlandSeat(bend,near,null,null,null,null,gap,out _);
        Check(choice == wider, "On a narrow bend take the wider viable parcel, even if neither achieves the full belt.");
        Check(PioneerLand.InlandSeat(bend,near,null,null,null,Enumerable.Repeat(near,19).ToArray(),gap,out _)==near,
            "A better parcel cannot extend a founding walk beyond the travel budget.");
    }

    public static void ProvinceCapitalClearance()
    {
        var map = new WorldData(64,32,"RIVER-SEATS",TerrainPreset.Continents);
        Array.Fill(map.Water,WaterKind.DeepOcean);
        Array.Fill(map.Elevation,(short)100);
        Array.Fill(map.Climates,Koppen.Cfb);
        var labels = new int[map.Count];
        for (int y = 14; y <= 17; y++)
        for (int x = 16; x <= 31; x++)
        {
            int tile = map.Index(x,y);
            map.Water[tile] = WaterKind.Land;
            map.Fertility[tile] = .35f;
            labels[tile] = x >= 26 && x <= 28 ? map.Index(26,14) : tile;
        }
        map.Water[map.Index(20,16)] = WaterKind.River;
        int first=map.Index(18,16), crowded=map.Index(26,15), open=map.Index(27,15);
        map.Fertility[first] = 1;
        map.Fertility[crowded] = .94f;
        map.Fertility[open] = .86f;
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, map.Count+1);
        var world = new EmpireWorld(map,123);
        EmpireBootstrap.Seed(world,2,2);
        Console.WriteLine("Capital plots " + string.Join(", ",world.Cities.Select(c=>$"{c.Tile%map.Width}/{c.Tile/map.Width}")));
        Check(world.Cities.Count == 2 && world.Realms.Count == 2 &&
            world.Cities[0].Tile == first && world.Cities[1].Tile == open, "A second opening capital should use the interior of its chosen bank, beyond the 8.5-tile minimum.");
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
            world.Distance(capital.Tile,seat)>4.4f, "Leave more than two plough strips between the farm and the town when comparable soil exists.");

        // A four-cell province has no dry spot large enough for its own
        // village. The first field across the boundary fits, but there is
        // also a larger open field one step farther inside that province.
        var next = PioneerFixture(prepareMap: map =>
        {
            var labels = Enumerable.Range(1,map.Count).ToArray();
            for (int x = 18; x <= 23; x++)
                labels[map.Index(x,16)] = labels[map.Index(x <= 21 ? 18 : 22,16)];
            map.Fertility[map.Index(22,16)] = .97f;
            map.NaturalProvinces = NaturalProvinceMap.Restore(map,labels,map.Count+1);
        });
        SettlementGround.FoundOpeningVillages(next);
        var edge = RuralSettlementSystem.Save().Single();
        Check(edge.x==23 && edge.y==16 && RuralSettlementSystem.CityOf(edge)==next.Cities[0] &&
            next.Cities[0].Tiles.Count==6 && next.Cities[0].Tiles.All(t=>t/next.Map.Width==16),
            "A newly claimed village can step inland without taking a second province.");
        Check(OpeningWalk(next,next.Cities[0],6).Contains(next.Map.Index(edge.x,edge.y)),
            "That inland village is reachable on its own holding.");

        // Both neighbours are potential frontiers. The richer isolated
        // point is cramped. The other province has room for a field beyond
        // the first legal plot. Found one village in one province, no more.
        void ForkMap(WorldData map)
        {
            var labels=Enumerable.Range(1,map.Count).ToArray();
            for (int x=18;x<=21;x++) labels[map.Index(x,16)]=labels[map.Index(18,16)];
            for (int y=17;y<=20;y++) labels[map.Index(21,y)]=labels[map.Index(21,17)];
            for (int x=22;x<=25;x++) labels[map.Index(x,20)]=labels[map.Index(22,20)];
            map.Fertility[map.Index(22,16)]=.98f;
            map.Fertility[map.Index(21,20)]=.96f;
            map.NaturalProvinces=NaturalProvinceMap.Restore(map,labels,map.Count+1);
        }
        var fork = PioneerFixture(prepareMap: ForkMap);
        SettlementGround.FoundOpeningVillages(fork);
        var plot=RuralSettlementSystem.Save().Single();
        Check(plot.x==21 && plot.y==20 && fork.Cities[0].Tiles.Count==8 &&
            fork.TileCity[fork.Map.Index(22,16)]<0 && OpeningWalk(fork,fork.Cities[0],7).Contains(fork.Map.Index(plot.x,plot.y)),
            "Compare legal neighbouring holdings before claiming one. Never claim the rejected province.");

        var fields = PioneerFixture(prepareMap: map =>
        {
            ForkMap(map);
            for (int y=17;y<=20;y++) map.Elevation[map.Index(21,y)]=2100;
        });
        SettlementGround.FoundOpeningVillages(fields);
        var harvest = RuralSettlementSystem.Save().Single();
        Check(harvest.x==22 && harvest.y==16 && ProvincialEconomy.Describe(fields,harvest).Primary==CountryTrade.Grain &&
            fields.TileCity[fields.Map.Index(21,20)]<0,
            "A wider mining site must not displace a productive grain field.");

        // Another opening city also has access to that far corner of the
        // long province. Its reserved village must survive the first survey.
        var pair = PioneerFixture(prepareMap: ForkMap);
        var family = pair.Cities[0].Realm;
        for (int i=0;i<4;i++) WorldOps.FoundCity(pair,pair.Map.Index(31+i*7,12),family,"Existing"+i);
        var second = WorldOps.FoundCity(pair,pair.Map.Index(25,20),family,"Second",2000);
        SettlementGround.FoundOpeningVillages(pair);
        var both = RuralSettlementSystem.Save();
        Check(both.Count==2 && pair.CityAt(pair.Map.Index(21,20))==second &&
            pair.CityAt(pair.Map.Index(22,16))==pair.Cities[0] &&
            both.Select(RuralSettlementSystem.CityOf).Distinct().Count()==2,
            "An earlier city must never improve its own siting by using a later village's promised holding.");
        foreach (var v in both)
        {
            var town = RuralSettlementSystem.CityOf(v);
            int t = pair.Map.Index(v.x,v.y);
            Check(OpeningWalk(pair,town,8).Contains(t) && pair.CityAt(t)==town && town.Realm==family,
                "Both promised holdings must still connect to the original owner.");
        }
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
