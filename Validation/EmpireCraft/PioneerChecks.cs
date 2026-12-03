using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    static EmpireWorld PioneerFixture(int population = 2000, int timber = 13, Action<WorldData> prepareMap = null)
    {
        var map = new WorldData(64, 32, "pioneer plain", TerrainPreset.Continents);
        for (int tile = 0; tile < map.Count; tile++)
        {
            map.Water[tile] = WaterKind.Land;
            map.Elevation[tile] = map.WaterLevel[tile] = 100;
            map.Fertility[tile] = .8f;
            map.Climates[tile] = Koppen.Cfb;
            map.Biomes[tile] = Biome.Grassland;
            map.DrainOrder[tile] = tile;
        }
        FlatTerrainAnalysis.Build(map, default, false);
        prepareMap?.Invoke(map);
        var world = new EmpireWorld(map, 457);
        world.Activate();
        var clan = WorldOps.NewClan(world, "陆");
        var ruler = WorldOps.Birth(world, "一", Sex.Female, clan, null, null, null, 30);
        var realm = WorldOps.FoundRealmAt(world, "母国", 0xff887744, map.Index(18, 16), "母城", ruler);
        var source = realm.Capital;
        FlatHarvestResources.StoreCargo(map, realm.Id, source.Id, new TownCargo { Wood = timber });
        source.Population = population;
        PopulationBridge.Before(world);
        PopulationBridge.After(world);
        return world;
    }

    public static void Pioneers()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var scarce = PioneerFixture(timber: 5);
        scarce.Month = 1;
        PioneerSettlementSystem.Month(scarce);
        Check(scarce.Pioneers.Count == 0 && scarce.Cities[0].Population == 2000,
            "the mother city waits until the timber for the first house is actually available");
        var world = PioneerFixture();
        WorldLaws.KingdomExpansion.Enabled = false;
        world.Month = 1;
        PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 0 && world.Cities[0].Population == 2000, "expansion law gates departure");
        WorldLaws.KingdomExpansion.Enabled = true;
        WorldLaws.FixedSettlements.Enabled = true;
        PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 0, "a historical map with fixed settlements stays fixed");
        WorldLaws.FixedSettlements.Enabled = false;
        PioneerSettlementSystem.Month(world);
        var source = world.Cities[0];
        var party = world.Pioneers.Single();
        var materials = FlatHarvestResources.Of(world.Map);
        Check(party.Timber == 6 && materials.CityStock(source.Id).Wood == 7 &&
            materials.RealmStock(source.Realm.Id).Wood == 7 && materials.Camp.Wood == 7,
            "the party takes the same six logs from all three warehouse views");
        Check(party.SourceCityId == source.Id && party.RealmId == source.Realm.Id && party.Population == 180,
            "qualifying city dispatches a bounded cohort from its own realm");
        Check(source.Population == 1820 && CityPopulationSystem.CivilianBackground(source) == 1820 &&
            world.Cities.Count == 1 && world.TileCity[party.DestinationTile] == -1, "departure accounts for people before any territory or city");
        Check(source.Realm.PopulationCount() == 2000 && world.PioneerPopulation == 180,
            "traveling households still belong to the national and global censuses");
        PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 1 && source.Population == 1820, "repeat evaluation cannot charge twice");
        int start = world.Month, target = party.DestinationTile, travel = party.TravelMonths;
        world.Month++;
        PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 1 && world.Cities.Count == 1 && party.RoutePosition(world.Month) > 0 &&
            party.RoutePosition(world.Month) < party.Route.Length - 1, "the journey has a real intermediate month");
        byte[] saved = EmpireSave.Encode(world);
        var corrupt = EmpireSave.Encode(world, 13);
        Array.Fill(corrupt, (byte)0x7f, corrupt.Length - 4, 4);
        bool rejected = false;
        try { EmpireSave.Decode(corrupt, world.Map); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "a malformed household record is rejected");
        var oldParty = EmpireSave.Decode(EmpireSave.Encode(world, 13), world.Map);
        Check(oldParty.Pioneers.Single().Timber == 0, "v13 travelers have no retroactive cargo");
        corrupt = (byte[])saved.Clone();
        Array.Fill(corrupt, (byte)0x7f, corrupt.Length - 4, 4);
        rejected = false;
        try { EmpireSave.Decode(corrupt, world.Map); } catch (InvalidDataException) { rejected = true; }
        Check(rejected, "malformed pioneer cargo is rejected");
        var loaded = EmpireSave.Decode(saved, world.Map);
        loaded.Activate();
        var restored = loaded.Pioneers.Single();
        Check(restored.Timber == 6 && materials.CityStock(source.Id).Wood == 7,
            "loading in transit neither loses cargo nor charges the source a second time");
        Check(restored.Route.SequenceEqual(party.Route) && restored.Population == 180 && restored.RoutePosition(loaded.Month) ==
            party.RoutePosition(world.Month), "save restores the route and month without debiting a second cohort");
        Check(loaded.Realms[0].PopulationCount() == 2000, "restored travelers count once in the national census");
        for (; loaded.Month <= start + travel; loaded.Month++) PioneerSettlementSystem.Month(loaded);
        var colony = loaded.CityAt(target);
        Check(colony?.PioneerSiteTimber == 6 && !EeCityWorks.TrySpend(colony, 1, 0, 0, 0),
            "arriving timber is at the house site and cannot be spent on other construction");
        Check(colony != null && colony.Realm == loaded.Cities[0].Realm && loaded.Pioneers.Count == 0 &&
            loaded.Annals.Entries.Count(e => e.Kind == AnnalKind.CityFounded && e.A == colony.Id) == 1,
            "arrival claims the seat and records exactly one new mother-country city");
        Check(colony.Population == 180 && CityPopulationSystem.GetTotal(colony) == 180 && loaded.Cities[0].Population == 1820,
            "arrival adds only the families removed from home");
        PopulationBridge.Before(loaded); PopulationBridge.After(loaded);
        Check(colony.Population + loaded.Cities[0].Population == 2000 && loaded.PioneerPopulation == 0 &&
            colony.Realm.PopulationCount() == 2000, "the next census agrees with both city ledgers");
        var again = EmpireSave.Decode(EmpireSave.Encode(loaded), loaded.Map); again.Activate();
        Check(again.Pioneers.Count == 0 && again.CityAt(target).IsMotherCountrySettlement, "founding allegiance survives a completed save");
        Check(EmpireSave.Decode(EmpireSave.Encode(again, 12), again.Map).Pioneers.Count == 0, "v12 worlds remain readable");
        var town = again.CityAt(target);
        PioneerSettlementSystem.DiscardFoundingTimberReceipt(town);
        Check(town.PioneerSiteTimber == 6 && PioneerSettlementSystem.TryIssueFoundingTimber(town) &&
            town.PioneerSiteTimber == 0, "an unloaded kit survives save/load and a restart before issue and pays for the house");
        var receipt = EmpireSave.Decode(EmpireSave.Encode(again), again.Map);
        Check(PioneerSettlementSystem.TryIssueFoundingTimber(receipt.CityAt(target)) && materials.Camp.Wood == 7,
            "a restored receipt does not charge or create any more timber");
        var oldTown = EmpireSave.Decode(EmpireSave.Encode(again, 13), again.Map).CityAt(target);
        Check(!PioneerSettlementSystem.TryIssueFoundingTimber(oldTown), "a v13 site waits for real local timber");
        FlatHarvestResources.StoreCargo(again.Map, town.Realm.Id, town.Id, new TownCargo { Wood = 6 });
        Check(PioneerSettlementSystem.TryIssueFoundingTimber(oldTown) && materials.CityStock(town.Id).Wood == 0,
            "the legacy site can build from six locally delivered logs");
        again.Activate();
        town.PioneerTimberReserve = 8;
        FlatHarvestResources.StoreCargo(again.Map, town.Realm.Id, town.Id, new TownCargo { Wood = 10 });
        var withReserve = EmpireSave.Decode(EmpireSave.Encode(again), again.Map).CityAt(target);
        Check(withReserve.PioneerTimberReserve == 8 && !EeCityWorks.TrySpend(withReserve, 3, 0, 0, 0) &&
            EeCityWorks.TrySpend(withReserve, 2, 0, 0, 0), "the next civic building keeps its local timber while the excess is available");
        Check(EeCityWorks.TrySpendPioneerBuilding(withReserve, 8) && materials.CityStock(town.Id).Wood == 0,
            "civilian builders take the eight locally returned logs from the same warehouse");
        again.Activate();
        var local = WorldOps.Birth(again, "新", Sex.Male, again.Clans[0], town, ageYears: 29);
        town.SetLeader(local);
        var mother = town.Realm;
        mother.SetRegimeType(RegimeType.ClassicalRepublic); mother.LoadRegime();
        Check(CityStateService.IsCityState(mother), "test exercises an actual city-state");
        CityStateService.EnforceOneCity();
        mother.SetRegimeType(RegimeType.Origin); mother.LoadRegime();
        Check(TribalFissionService.IsTribal(mother), "test exercises an actual tribal realm");
        TribalFissionService.EnforceOneCity();
        Check(town.Realm == mother && again.Realms.Count == 1, "both automatic one-city policies keep the colony with its mother");

        var small = PioneerFixture(1199);
        small.Month = 1; PioneerSettlementSystem.Month(small);
        Check(small.Pioneers.Count == 0 && small.Cities[0].Population == 1199, "small cities keep their residents");
        var closed = PioneerFixture();
        closed.Month = 1; PioneerSettlementSystem.Month(closed);
        var blocked = closed.Pioneers.Single();
        var other = WorldOps.FoundCity(closed, blocked.DestinationTile, closed.Realms[0], "已有人定居");
        for (int m = 0; m <= blocked.TravelMonths; m++) { closed.Month++; PioneerSettlementSystem.Month(closed); }
        Check(closed.Pioneers.Count == 0 && closed.Cities.Count == 2 && closed.Cities[0].Population == 2000 &&
            closed.CityAt(blocked.DestinationTile) == other, "lost site returns residents without replacing the existing town");
        var refunds = FlatHarvestResources.Of(closed.Map);
        Check(refunds.Camp.Wood == 13 && refunds.CityStock(0).Wood == 13 && refunds.RealmStock(0).Wood == 13 &&
            refunds.Camp.TotalWoodHarvested == 13 && refunds.Camp.LastMonthWood == 13,
            "returning a kit restores the balances without reporting another harvest");

        var cut = PioneerFixture();
        cut.Month = 1; PioneerSettlementSystem.Month(cut);
        var onRoad = cut.Pioneers.Single();
        cut.Map.Water[onRoad.Route[1]] = WaterKind.Lake;
        cut.Month++; PioneerSettlementSystem.Month(cut);
        Check(cut.Pioneers.Count == 0 && cut.Cities.Count == 1 && cut.Cities[0].Population == 2000,
            "a flood cuts the actual road and the city's cohort is returned once");
        CheckPioneerCohorts();
        CheckPioneerTech();
        CheckPioneerFrontiers();
        PioneerLandChecks.Run();
        Console.WriteLine("Early overland pioneers: " + checks + " checks");
    }

    static void CheckPioneerCohorts()
    {
        var world = PioneerFixture(2200);
        var home = world.Cities[0];
        var peasants = CityPopulationSystem.Get(home).groups.Single();
        CityPopulationSystem.RemoveBackground(peasants, 1200);
        CityPopulationSystem.AddBackground(home, SocialClass.Labour, "Huaxia", "human", PartyIdeology.Mohism, 800);
        CityPopulationSystem.AddBackground(home, SocialClass.Army, "", "human", PartyIdeology.Conservatism, 400);
        world.Month = 1; PioneerSettlementSystem.Month(world);
        var party = world.Pioneers.Single();
        Check(party.Families.Count == 2 && peasants.size == 900 && CityPopulationSystem.Get(home).groups
            .Single(g=>g.social_class == SocialClass.Army).size == 400, "apportion real civilians and leave the garrison at home");
        var restored = EmpireSave.Decode(EmpireSave.Encode(world), world.Map); restored.Activate();
        var route = restored.Pioneers.Single();
        restored.Month += route.TravelMonths; PioneerSettlementSystem.Month(restored);
        var families = CityPopulationSystem.Get(restored.CityAt(route.DestinationTile)).groups;
        Check(families.Count == 2 && families.Single(g => g.social_class == SocialClass.Labour && g.culture == "Huaxia" &&
            g.ideology == PartyIdeology.Mohism).size == 80, "arrival after reload restores class, culture and ideology");

        world = PioneerFixture();
        home = world.Cities[0];
        var fallback = WorldOps.FoundCity(world, world.Map.Index(50, 10), home.Realm, "故国行都");
        fallback.Population = 600;
        PopulationBridge.Before(world); PopulationBridge.After(world);
        world.Month = 1; PioneerSettlementSystem.Month(world);
        party = world.Pioneers.Single();
        var rival = WorldOps.FoundRealmAt(world, "邻国", 0xff998800, world.Map.Index(40, 20), "邻都",
            WorldOps.Birth(world, "二", Sex.Male, WorldOps.NewClan(world, "方"), null, ageYears: 30));
        WorldOps.TransferCity(world, home, rival);
        world.Month++; PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 0 && fallback.Population == 780 && home.Population == 1820 &&
            world.TileCity[party.DestinationTile] == -1, "a captured source sends the party back to the surviving mother realm");
        Check(FlatHarvestResources.Of(world.Map).CityStock(fallback.Id).Wood == 6,
            "evacuated families deliver their original kit to the refuge");
    }

    static void CheckPioneerTech()
    {
        void SetEpoch(EmpireWorld w, int tier)
        {
            const string culture = "Huaxia";
            w.Realms[0].GetOrCreate().realm_culture = culture;
            var techs = TechnologySystem.Config.techs.Where(t => t.tier <= tier).Select(t => t.id).ToList();
            TechnologySystem.ImportStates(new Dictionary<string, CultureTechState> {
                { culture, new CultureTechState { researched_techs = techs, bootstrapped = true } } });
            Check(TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(w.Realms[0])) == tier,
                "test uses the campaign technology tree at tier " + tier);
        }
        var world = PioneerFixture(2999);
        SetEpoch(world, 5);
        world.Month = 1; PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 0, "later eras require a larger mother city");
        world = PioneerFixture(3000);
        SetEpoch(world, 6);
        world.Month = 25; PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 0, "a late pre-industrial city skips the early two-year window");
        world.Month = 97; PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 1, "a qualifying late pre-industrial city can still open a frontier");
        world = PioneerFixture(10000);
        SetEpoch(world, 7);
        world.Month = 97; PioneerSettlementSystem.Month(world);
        Check(world.Pioneers.Count == 0, "industrial realms leave expansion to the other settlement systems");
    }
}
