using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // One population book: the mod's. A city's people are the mod's population groups (by class, people, kind and
    // ideology; CityPopulationSystem), which grow, move, fall to plague and are levied month by month. This game's
    // skeleton keeps a head count per city (City.Population) that its own rules read and change (new cities take
    // settlers from the capital, a breakaway takes its cities, the realm's books tax heads); its own growth gives way
    // while the ported systems run (SkeletonRules.PopulationElsewhere).
    //
    // Each month, before the ported systems: what the skeleton changed in a city's head count since the last month is
    // carried into the city's groups (people added as the mod adds them when a city falls short, see
    // CityPopulationSystem.EnsureFloor: peasants of the city's main people, kind and ideology; people taken away from
    // all groups alike). A city the mod has no people for yet is seeded that way with its whole head count.
    // After them: each city's head count is the mod's total again.
    public static class PopulationBridge
    {
        static readonly Dictionary<int, double> Synced = new Dictionary<int, double>();

        public static void ResetWorldState() => Synced.Clear();

        // Before the first monthly census a founded city's people live in the
        // opening head count. Quote that very cohort without modifying the books.
        internal static PopGroup OpeningCohort(City city)
        {
            if (city.Population < 1d || Synced.ContainsKey(city.Id) || CityPopulationSystem.Get(city).groups.Count != 0) return null;
            string species = city.GetSpecies();
            return string.IsNullOrEmpty(species) ? null : new PopGroup { size=(float)city.Population,
                social_class=SocialClass.Peasant, culture=CultureService.GetMainCulture(city,initialize:false) ?? "",
                species=species, ideology=IdeologyPopulationSystem.GetDominant(city) };
        }

        // The transfer already changed the groups. Publish it to the saved head
        // count and census baseline so the next month cannot replay it.
        internal static void PublishTransfer(City city, float civilianChange)
        {
            city.Population = Math.Max(0d,city.Population+civilianChange);
            if (Synced.TryGetValue(city.Id,out double previous)) Synced[city.Id] = Math.Max(0d,previous+civilianChange);
        }

        // A retired capital will no longer participate in Before/After. Move
        // its groups while both cities are live. Named people already belong
        // to these groups and must not also enter the civilian pool.
        internal static void Reunite(City from,City to)
        {
            PopulationParallelSystem.Discard(from);
            PopulationParallelSystem.Discard(to);
            if (CityPopulationSystem.AbstractPopulationEnabled)
            {
                ApplyPending(from);
                ApplyPending(to);
                CityPopulationSystem.TransferBackground(from,to,1f);
                var source=CityPopulationSystem.Get(from);
                var dest=CityPopulationSystem.Get(to);
                foreach(var part in source.groups)
                {
                    if (part.size<=0 && part.named<=0) continue;
                    var group=dest.groups.Find(g=>g.SameKind(part.social_class,part.culture,part.species,part.ideology));
                    if (group==null) dest.groups.Add(part);
                    else {group.size+=part.size;group.named+=part.named;}
                }
                source.groups.Clear();
                CityPopulationSystem.InvalidateHouseholdCaches();
                Synced[to.Id]=to.Population+from.Population;
            }
            to.Population+=from.Population;
            from.Population=0;
            Synced.Remove(from.Id);
        }

        static void ApplyPending(City city)
        {
            double change = Synced.TryGetValue(city.Id, out double last) ? city.Population - last
                : city.Population - CityPopulationSystem.GetTotal(city);
            if (change >= 1d) Add(city, (float)change);
            else if (change <= -1d) Take(city, (float)-change);
        }

        public static void Before(EmpireWorld w)
        {
            if (!CityPopulationSystem.AbstractPopulationEnabled) return;
            foreach (var city in w.Cities)
            {
                if (!city.Alive || city.Realm == null) continue;
                ApplyPending(city);
            }
        }

        public static void After(EmpireWorld w)
        {
            if (!CityPopulationSystem.AbstractPopulationEnabled) return;
            foreach (var city in w.Cities)
            {
                if (!city.Alive) { Synced.Remove(city.Id); continue; }
                city.Population = Math.Max(0d, CityPopulationSystem.GetTotal(city));
                Synced[city.Id] = city.Population;
                Meals(city);
            }
        }

        // What a city ate. The mod settles meals with its city economy (PopulationEconomySystem.Settle), which this game
        // does not run; a siege's hunger (FrontSystem.Siege) writes into the same two figures. So they are kept here: while a
        // city starves behind its walls it lives on the rations the siege leaves it, and once that is over the hunger
        // eases at the mod's own pace (the newest month counts for 30%) until nothing is owed. Without this a city that
        // starved once would be in famine for good.
        const float HungerKept = 0.7f, HungerOver = 0.02f;

        static void Meals(City city)
        {
            CityPopulationData data = CityPopulationSystem.Get(city);
            if (data == null || data.last_food_shortage <= 0f) return;
            float need = CityPopulationSystem.Households(city);
            if (!(FrontSystem.Besieged(data) && data.siege_famine_months > 0)) data.last_food_shortage *= HungerKept;
            data.last_food_shortage = Math.Min(data.last_food_shortage, need);
            if (data.last_food_shortage <= need * HungerOver) data.last_food_eaten = data.last_food_shortage = 0f;
            else data.last_food_eaten = need - data.last_food_shortage;
        }

        static void Add(City city, float people)
        {
            string species = city.GetSpecies();
            if (string.IsNullOrEmpty(species)) return;
            CityPopulationSystem.AddBackground(city, SocialClass.Peasant, CultureService.GetMainCulture(city, initialize: false) ?? "",
                species, IdeologyPopulationSystem.GetDominant(city), people);
        }

        static void Take(City city, float people)
        {
            CityPopulationData data = CityPopulationSystem.Get(city);
            if (data?.groups == null) return;
            float total = 0f;
            foreach (PopGroup group in data.groups) total += Math.Max(0f, group.Background);
            if (total <= 0f) return;
            float share = Math.Min(1f, people / total);
            foreach (PopGroup group in data.groups.ToArray())
                if (group.Background > 0f) CityPopulationSystem.RemoveBackground(group, group.Background * share);
        }
    }
}
