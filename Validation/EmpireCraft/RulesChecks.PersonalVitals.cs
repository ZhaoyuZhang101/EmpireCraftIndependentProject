using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // The local office may be vacant even when an entity governs the city.
    // Exercise live links that differ from the last census, including person zero.
    public static void CityLeaderReload()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        bool enabled = PortedSystems.Enabled;
        try
        {
            foreach (bool ported in new[] { false, true })
            {
                WorldLaws.Reset();
                PortedSystems.Reset();
                PortedSystems.Enabled = ported;
                var w = new EmpireWorld(RoadMap("local governors"), 905);
                w.Activate();
                var realm = RoadRealm(w, 31, 15, "南城");
                var city = realm.Capital;
                var other = WorldOps.FoundCity(w, w.Map.Index(41, 15), realm, "东城");
                var first = realm.Ruler;
                var local = WorldOps.Birth(w, "本地", Sex.Female, first.Clan, city, ageYears: 31);
                var visitor = WorldOps.Birth(w, "远客", Sex.Male, first.Clan, other, ageYears: 25);
                Check(first.Id == 0 && first.City == city && city.Id == 0, "exercise both zero keys");
                int localId = local.Id, visitorId = visitor.Id;

                void RoundTrip(int id, string reason)
                {
                    int people = w.People.Count;
                    var bytes = EmpireSave.Encode(w);
                    var next = EmpireSave.Decode(bytes, w.Map.Clone());
                    Check(EmpireSave.Encode(next).SequenceEqual(bytes), "inactive governor save changed");
                    PortedSystems.Enabled = !ported;
                    next.Activate();
                    PortedSystems.Enabled = ported;
                    next.Activate();
                    w = next;
                    city = w.Cities[0];
                    other = w.Cities[1];
                    Check(city.Leader == w.PersonByKey(id) && other.Leader == null && w.People.Count == people,
                        $"city leader {reason}, ported={ported}, expected {id}, got {city.Leader?.Id}");
                }

                city.SetLeader(first);
                RoundTrip(0, "zero");
                RoundTrip(0, "second load");
                w.Lives.Refresh();
                Check(w.Lives.For(w.People[0]).Has(LifeRole.Governor), "census has governor");
                city.RemoveLeader();
                RoundTrip(-1, "dismissal after census");
                city.SetLeader(w.People[localId]);
                RoundTrip(localId, "appointment after census");
                WorldOps.Death(w, w.People[localId]);
                RoundTrip(-1, "death");
                city.SetLeader(w.People[visitorId]);
                RoundTrip(-1, "resident of another city");
                Check(PortedSystems.TotalFaults == 0, "governor round trips must not fault");
            }

            PortedSystems.Enabled = true;
            var map = FlatGenerator.Generate(256, 128, "EMPIRE-FINGERPRINT", TerrainPreset.Continents, default);
            WorldLaws.Reset();
            var start = EmpireRunner.Open(map, FMath.Seed(map.Seed));
            EmpireSimulation.Month(start);
            var saved = start.Cities.Select(c => c.Leader?.Id).ToArray();
            Check(saved.Any(id => id.HasValue), "real opening appointed governors");
            var clone = EmpireSave.Decode(EmpireSave.Encode(start), map.Clone());
            clone.Activate();
            Check(saved.SequenceEqual(clone.Cities.Select(c => c.Leader?.Id)), "active city governors restored");
            EmpireSimulation.Month(clone);
            Check(saved.SequenceEqual(clone.Cities.Select(c => c.Leader?.Id)), "do not replace each governor next month");
            Check(PortedSystems.TotalFaults == 0 && EmpireInvariants.Check(clone).Count == 0, "real governor world");
            Console.WriteLine($"PASS city leader reload ({saved.Length} cities, {checks} checks)");
        }
        finally
        {
            PortedSystems.Enabled = enabled;
            EmpireWorld.Current = null;
        }
    }

    public static void PersonalVitals()
    {
        var map = FlatGenerator.Generate(128, 64, "PERSONAL-VITALS", TerrainPreset.Continents, default);
        var world = new EmpireWorld(map, 14);
        var person = WorldOps.Birth(world, "明", Sex.Female, WorldOps.NewClan(world, "林"), null, ageYears: 24);
        byte[] pristine = EmpireSave.Encode(world);
        var legacy = Enumerable.Range(1, 10).Select(v => EmpireSave.Encode(world, v)).ToArray();
        person.SetHealth(71);
        person.Nutrition = 43;
        Check(person.GetHealth() == 71 && person.Health == 71 && person.Nutrition == 43, "a real person's health and satiety must accept injury and ration changes");
        var current = EmpireSave.Encode(world);
        Check(BitConverter.ToInt32(current, 4) == 11, "non-default vitals choose empire v11");
        var copy = EmpireSave.Decode(current, map);
        Check(copy.People[person.Id].Health == 71 && copy.People[person.Id].Nutrition == 43, "save round trip keeps both underlying values");
        foreach (int version in Enumerable.Range(1, 10))
        {
            Check(legacy[version - 1].SequenceEqual(EmpireSave.Encode(world, version)), "old layout changed for v" + version);
            var old = EmpireSave.Decode(legacy[version - 1], map).People[person.Id];
            Check(old.Health == 100 && old.Nutrition == 100, "old saves load default vitals");
        }
        person.Health = 110; person.Nutrition = 109;
        Check(EmpireSave.Encode(world).SequenceEqual(pristine), "full vitals keep the previous version selector");
        var city = new City { World = world, Id = 0, Tile = 0, Population = 1200 };
        city.Tiles.Add(0);
        var accounts = CityPopulationSystem.Get(city);
        accounts.last_food_eaten = 0; accounts.last_food_shortage = 120;
        person.City = city; person.Nutrition = 15;
        EmpireCraft.Core.PersonalVitals.Month(world);
        Check(person.Nutrition == 0 && person.Health < 100, "a recorded city ration deficit causes hunger and loss of health");
        world.Month++;
        accounts.last_food_eaten = 120; accounts.last_food_shortage = 0;
        for (int i=0;i<8;i++) { world.Month++; EmpireCraft.Core.PersonalVitals.Month(world); }
        Check(person.Nutrition == 100 && person.Health == 100, "resumed meals restore satiety and health");
        var child = WorldOps.Birth(world,"禾",Sex.Male,person.Clan,null,mother:person);
        Check(PersonHousehold.Immediate(world,person).Contains(child.Name) && PersonHousehold.Genealogy(world,person)==null,
            "a commoner's own children are visible with no genealogy permission");
        world.AW3.Court.Careers[person.Id] = new AW3OfficialCareerRecord { PersonId=person.Id, Active=true, CurrentOfficeId="prefect" };
        Check(PersonHousehold.Genealogy(world,person)?.Contains(child.Name)==true, "an appointed civil officer can follow real child links");
        world.AW3.Court.Careers[person.Id].Track=AW3CareerTrack.Military;
        Check(PersonHousehold.Genealogy(world,person)==null, "military appointment alone gives no genealogy access");
        world.AW3.Court.Careers[person.Id].NobleRank=2;
        child.Children.Add(person);
        Check(PersonHousehold.Genealogy(world,person)?.Contains(child.Name)==true, "titled noble has cycle-safe registry access");
        Console.WriteLine("Personal vitals and empire save layouts v1-v11 passed.");
    }
}
