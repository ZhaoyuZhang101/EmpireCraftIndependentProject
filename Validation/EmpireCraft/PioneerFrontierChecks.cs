using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    static bool JoinedToMother(EmpireWorld world, City colony, City source)
    {
        var open = new Queue<int>();
        var seen = new HashSet<int> { colony.Tile };
        open.Enqueue(colony.Tile);
        while (open.Count > 0)
        {
            int tile = open.Dequeue();
            if (tile == source.Tile) return true;
            for (int d = 0; d < 4; d++)
            {
                int n = world.Map.Neighbor(tile, d);
                if (n >= 0 && world.RealmAt(n) == colony.Realm && !seen.Contains(n) &&
                    SettlementGround.RoadTile(world.Map, n) && SettlementGround.RoadEdge(world.Map, tile, n))
                {
                    seen.Add(n);
                    open.Enqueue(n);
                }
            }
        }
        return false;
    }

    static EmpireWorld LandPioneer(out City home, out City colony, out int[] journey)
    {
        var world = PioneerFixture(timber: 6);
        home = world.Cities[0];
        colony = LandPioneer(world, out journey);
        return world;
    }

    static City LandPioneer(EmpireWorld world, out int[] journey)
    {
        world.Month = 1;
        PioneerSettlementSystem.Month(world);
        var party = world.Pioneers.Single();
        journey = party.Route;
        world.Month += party.TravelMonths;
        PioneerSettlementSystem.Month(world);
        return world.CityAt(journey[^1]);
    }

    static void AdvanceFrontier(EmpireWorld world, int months)
    {
        for (int i = 0; i < months; i++)
        {
            world.Month++;
            PioneerSettlementSystem.Month(world);
        }
    }

    static void CheckPioneerFrontiers()
    {
        WorldLaws.Reset();
        var world = LandPioneer(out var home, out var colony, out var route);
        Check(colony.Tiles.Count == 1 && home.Tiles.Count == 1 && !JoinedToMother(world, colony, home),
            "arrival establishes just the occupied seat");
        AdvanceFrontier(world, 2);
        Check(colony.Tiles.Count + home.Tiles.Count == 2, "the new households settle before extending their land");
        AdvanceFrontier(world, 1);
        Check(colony.Tiles.Count + home.Tiles.Count == 3 && !JoinedToMother(world, colony, home),
            "after the first season the settlers take one adjacent step toward their mother city");
        PioneerSettlementSystem.Month(world);
        Check(colony.Tiles.Count + home.Tiles.Count == 3, "processing a season twice cannot claim twice");
        byte[] midway = EmpireSave.Encode(world);
        var broken = (byte[])midway.Clone();
        Array.Fill(broken, (byte)0x7f, broken.Length - 4, 4);
        bool rejected = false;
        try { EmpireSave.Decode(broken, world.Map); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "a future frontier survey in the save is rejected");
        AdvanceFrontier(world, 24);
        Check(JoinedToMother(world, colony, home), "a mature colony has a shared-edge overland route through its own country");
        int[] expected = (int[])world.TileCity.Clone();
        int settledCells = expected.Count(id => id >= 0);
        Check(settledCells == route.Length, "a flat founding corridor settles the intervening distance without grabbing distant terrain");
        AdvanceFrontier(world, 12);
        Check(expected.SequenceEqual(world.TileCity), "a completed link stops claiming tiles");
        var loaded = EmpireSave.Decode(midway, world.Map);
        loaded.Activate();
        PioneerSettlementSystem.Month(loaded);
        Check(loaded.TileCity.Count(id => id >= 0) == 3, "loading the worked season does not spend it again");
        AdvanceFrontier(loaded, 24);
        Check(expected.SequenceEqual(loaded.TileCity), "a midway save follows the same seasonal expansion");

        world = LandPioneer(out home, out colony, out route);
        var legacy = EmpireSave.Decode(EmpireSave.Encode(world, 14), world.Map);
        legacy.Activate();
        AdvanceFrontier(legacy, 24);
        Check(JoinedToMother(legacy, legacy.Cities[colony.Id], legacy.Cities[home.Id]),
            "older settled pioneer saves recover a reachable mother-country settlement");

        world = LandPioneer(out home, out colony, out route);
        WorldLaws.FixedCityBorders.Enabled = true;
        AdvanceFrontier(world, 7);
        WorldLaws.FixedCityBorders.Enabled = false;
        WorldLaws.KingdomExpansion.Enabled = false;
        AdvanceFrontier(world, 6);
        WorldLaws.KingdomExpansion.Enabled = true;
        Check(world.TileCity.Count(id => id >= 0) == 2, "both border laws suspend settlement claims");
        int blocked = route[route.Length / 2];
        var other = EmpireBootstrap.FoundHouse(world, blocked).Capital;
        AdvanceFrontier(world, 36);
        Check(world.CityAt(blocked) == other && JoinedToMother(world, colony, home),
            "the settlers find a dry way around a foreign city and leave its seat intact");

        world = LandPioneer(out home, out colony, out route);
        var dry = new HashSet<int>(route);
        for (int i = 0; i < world.Map.Count; i++)
            if (!dry.Contains(i)) world.Map.Water[i] = WaterKind.Lake;
        blocked = route[route.Length / 2];
        world.Map.Water[blocked] = WaterKind.River;
        AdvanceFrontier(world, 24);
        Check(!JoinedToMother(world, colony, home) && world.TileCity[blocked] < 0 &&
            world.TileCity.Count(id => id >= 0) == 2, "an impassable river prevents a dead-end land grab");
        world.Map.Buildings[blocked] = Structure.Bridge;
        AdvanceFrontier(world, 24);
        Check(JoinedToMother(world, colony, home) && world.RealmAt(blocked) == home.Realm,
            "a real bridge reopens the frontier and its route");

        world = LandPioneer(out home, out colony, out route);
        var rival = EmpireBootstrap.FoundHouse(world, world.Map.Index(40, 4));
        WorldOps.TransferCity(world, colony, rival);
        int[] before = (int[])world.TileCity.Clone();
        AdvanceFrontier(world, 24);
        Check(before.SequenceEqual(world.TileCity), "a captured colony cannot keep adding mother-country land");

        PioneerMonthlyCadence();
        PioneerOriginalSource();
        PioneerReliefTown();
        PioneerFrontierRotation();
    }

    static void PioneerMonthlyCadence()
    {
        var world = LandPioneer(out var home, out var colony, out _);
        Check(SettlementGround.SyncSuburbanEvolution(world, colony, 1, false) == 0 && colony.Tiles.Count == 1,
            "viewing an upgraded pioneer town cannot give it suburban corridors before it connects");
        EmpireSimulation.Month(world);
        Check(home.Tiles.Count > 1 && colony.Tiles.Count == 1,
            "normal monthly city growth leaves a new colony at its first house during its first season");
        world = EmpireSave.Decode(EmpireSave.Encode(world), world.Map);
        world.Activate();
        colony = world.Cities[colony.Id];
        EmpireSimulation.Month(world);
        Check(colony.Tiles.Count == 1, "loading the full game mid-season preserves the colony's wait");
        EmpireSimulation.Month(world);
        Check(colony.Tiles.Count == 2, "the first season gives a frontier colony exactly one new tile");
        EmpireSimulation.Month(world);
        Check(colony.Tiles.Count == 2, "ordinary city growth does not spend another frontier step next month");
        for (int month = 0; month < 24 && world.PioneerFrontiers.Count > 0; month++) EmpireSimulation.Month(world);
        Check(JoinedToMother(world, colony, world.Cities[home.Id]) && world.PioneerFrontiers.Count == 0,
            "the normal monthly simulation completes the link to the departure city");
        int connected = colony.Tiles.Count;
        EmpireSimulation.Month(world);
        Check(colony.Tiles.Count > connected, "normal city growth resumes after the frontier joins the mother country");

        world = LandPioneer(out home, out colony, out _);
        world.Month = 11;
        colony.Population = 2400;
        WorldLaws.NoCommoners.Enabled = false;
        try
        {
            EmpireSimulation.Month(world);
            Check(colony.Tiles.Count == 2,
                "the yearly population mode cannot give a frontier town a second tile on its survey month");
        }
        finally { WorldLaws.NoCommoners.Enabled = true; }
    }

    static void PioneerOriginalSource()
    {
        var world = PioneerFixture(timber: 6);
        var source = world.Cities[0];
        var mother = source.Realm;
        var older = WorldOps.FoundCity(world, world.Map.Index(18, 5), mother, "旧城");
        var colony = LandPioneer(world, out _);
        var rival = EmpireBootstrap.FoundHouse(world, world.Map.Index(47, 5));
        WorldOps.TransferCity(world, source, rival);
        AdvanceFrontier(world, 6);
        Check(world.PioneerFrontiers.Count == 1 && world.PioneerFrontiers.Peek().SourceId == source.Id &&
            colony.Tiles.Count == 1 && older.Tiles.Count == 1, "a temporarily foreign departure city keeps its own pending route");
        world = EmpireSave.Decode(EmpireSave.Encode(world), world.Map);
        world.Activate();
        colony = world.Cities[colony.Id];
        source = world.Cities[source.Id];
        WorldOps.TransferCity(world, source, world.Realms[mother.Id]);
        AdvanceFrontier(world, 24);
        Check(JoinedToMother(world, colony, source) && !JoinedToMother(world, colony, world.Cities[older.Id]),
            "after a save and recapture the colony joins the original departure city");
    }

    static void PioneerReliefTown()
    {
        var world = LandPioneer(out var source, out var colony, out _);
        var relief = WorldOps.FoundCity(world, world.Map.Index(23, 13), source.Realm, "接应城");
        int previousLimit = ModClass.CITY_MAX_ZONES;
        try
        {
            ModClass.CITY_MAX_ZONES = 16;
            for (int x = 17; x >= 3; x--)
            {
                // Start adjacent to the actual seat; larger founding
                // clearances can move the colony beyond the fifth row.
                WorldOps.ClaimTile(world, source, world.Map.Index(x, source.Tile / world.Map.Width));
                WorldOps.ClaimTile(world, colony, world.Map.Index(x, colony.Tile / world.Map.Width));
            }
            AdvanceFrontier(world, 48);
            Check(source.Tiles.Count == 16 && colony.Tiles.Count == 16 && relief.Tiles.Count > 1 &&
                relief.Tiles.Count <= 16 && JoinedToMother(world, colony, source) && world.PioneerFrontiers.Count == 0,
                "an uncapped country town can connect two full cities when their direct route cannot claim");
        }
        finally { ModClass.CITY_MAX_ZONES = previousLimit; }
    }

    static void PioneerFrontierRotation()
    {
        var world = PioneerFixture(population: 200, timber: 0);
        var colonies = new List<int>();
        for (int i = 0; i < 10; i++)
        {
            int x = 3 + 12 * (i % 5), y = 4 + 19 * (i / 5);
            var realm = EmpireBootstrap.FoundHouse(world, world.Map.Index(x, y));
            var child = WorldOps.FoundCity(world, world.Map.Index(x + 5, y), realm, "开拓地");
            child.PioneerMotherRealmId = realm.Id;
            colonies.Add(child.Id);
        }
        // A v14 save has the founding realms but no recorded source or survey order.
        world = EmpireSave.Decode(EmpireSave.Encode(world, 14), world.Map);
        world.Activate();
        AdvanceFrontier(world, 3);
        Check(colonies.Count(id => world.Cities[id].Tiles.Count == 2) == 8 &&
            colonies.Count(id => world.Cities[id].Tiles.Count == 1) == 2,
            "eight of ten due pioneer towns take one step in the first budgeted month");
        byte[] pending = EmpireSave.Encode(world);
        AdvanceFrontier(world, 1);
        Check(colonies.All(id => world.Cities[id].Tiles.Count == 2),
            "the two deferred towns get the next month's surveys before any town takes a second step");
        AdvanceFrontier(world, 24);
        int[] expected = (int[])world.TileCity.Clone();
        world = EmpireSave.Decode(pending, world.Map);
        world.Activate();
        AdvanceFrontier(world, 25);
        Check(world.PioneerFrontiers.Count == 0 && expected.SequenceEqual(world.TileCity) &&
            colonies.All(id => JoinedToMother(world, world.Cities[id], world.Cities[id].Realm.Capital)),
            "loading the middle of a busy survey rotation finishes every colony with the same territory");
    }
}
