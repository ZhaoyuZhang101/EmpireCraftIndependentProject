using System;
using System.Runtime.CompilerServices;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static class PersonalVitals
    {
        sealed class FoodReport { public int Month = -1, Percent; }
        static readonly ConditionalWeakTable<City, FoodReport> reports = new ConditionalWeakTable<City, FoodReport>();

        // A recorded ration, including relief, takes precedence. The ORBIS port otherwise
        // models subsistence from its city's cultivated territory and delivered local food.
        public static int FoodPercent(City city)
        {
            if (city?.World == null || !city.Alive) return -1;
            var report = reports.GetOrCreateValue(city);
            var world = city.World;
            if (report.Month == world.Month) return report.Percent;
            float settled = PopulationSettlementRules.FoodSatisfaction(city.GetOrCreate(true)?.population);
            double ratio = settled;
            if (settled < 0)
            {
                double provisions = SkeletonRules.Capacity(world, city);
                if (FlatHarvestResources.TryGetExisting(world.Map, out var harvest) && harvest.Cities.TryGetValue(city.Id, out var stock))
                    provisions += (double)stock.Grain + stock.Fruit + stock.Meat + stock.Fish;
                ratio = provisions / Math.Max(1, city.Population);
            }
            report.Month = world.Month;
            return report.Percent = (int)Math.Round(100 * Math.Min(1, Math.Max(0, ratio)));
        }

        // Monthly rations change satiety gradually. Sustained short rations weaken the
        // individual; sufficient food supports recovery from wounds or illness.
        public static void Advance(ref int health, ref int satiety, int food, int months)
        {
            if (food < 0 || months <= 0 || satiety == food && (health == 100 && food >= 65 || health == 1 && food < 35)) return;
            // At the slowest rate the state reaches equilibrium within 110 months.
            for (int i = 0; i < Math.Min(months, 110); i++)
            {
                satiety += Math.Sign(food - satiety) * Math.Min(Math.Abs(food - satiety), 18);
                if (satiety < 35) health = Math.Max(1, health - 4);
                else if (satiety >= 65) health = Math.Min(100, health + 3);
            }
        }

        internal static void Month(EmpireWorld world)
        {
            foreach (var p in world.Living)
            {
                City city = p.Throne?.Capital ?? p.City;
                if (city == null) continue;
                int health = p.Health, nutrition = p.Nutrition;
                Advance(ref health, ref nutrition, FoodPercent(city), 1);
                p.Health = health;
                p.Nutrition = nutrition;
            }
        }
    }
}
