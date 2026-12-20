using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // A siege's hunger writes into the meals the mod settles with its city economy, which this game does not run:
    // the city starves while the siege holds and must recover once it is over (PopulationBridge.Meals).
    public static void SiegeHungerEnds()
    {
        checks = 0;
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        var map = FlatGenerator.Generate(128,64,"SIEGE-HUNGER",TerrainPreset.Continents,default);
        var world = new EmpireWorld(map,8192);
        world.Activate();
        int seat = Enumerable.Range(0,map.Count).First(world.Settleable);
        var leader = WorldOps.Birth(world,"城",Sex.Male,WorldOps.NewClan(world,"城"),null,null,null,30);
        var city = WorldOps.FoundRealmAt(world,"城",0x557788,seat,"城",leader).Capital;
        city.Population = SkeletonRules.Capacity(world,city) * 0.5d;
        PopulationBridge.Before(world);
        var data = CityPopulationSystem.Get(city);
        float need = CityPopulationSystem.Households(city);
        Check(need > 10f,"the city has households to feed: " + need);
        data.siege_at = world.Month; data.siege_months = 8; data.siege_famine_months = 1;
        data.last_food_eaten = 0f; data.last_food_shortage = need * 0.5f;
        PopulationBridge.After(world);
        Check(CityPopulationSystem.GetGrowthFactors(city,data).Famine && Math.Abs(PopulationSettlementRules.FoodSatisfaction(data) - 0.5f) < 0.01f,
            "A city starving behind its walls lives on half rations");
        int months = 0;
        world.Month += SiegeRules.Config.lift_months;
        while (data.last_food_shortage > 0f && months < 60) { world.Month++; months++; PopulationBridge.After(world); }
        Check(months >= 2 && months <= 12,"The hunger eases within a year of the siege: " + months + " months");
        Check(!CityPopulationSystem.GetGrowthFactors(city,data).Famine && CityPopulationSystem.GetGrowthFactors(city,data).BirthRate > 0f,
            "A relieved city is no longer in famine and grows again");
        Console.WriteLine("PASS SiegeHungerEnds: " + checks + " checks");
    }
}
