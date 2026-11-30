using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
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
