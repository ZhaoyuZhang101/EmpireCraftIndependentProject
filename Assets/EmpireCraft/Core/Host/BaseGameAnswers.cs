using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Small questions the ported code asks of the base game's objects, answered for this game's entities.
    public static class BaseGameAnswers
    {
        // The people on record who live there; the population itself is a number.
        public static List<Person> getUnits(this City city) => city.People;
        public static List<Person> getUnits(this Realm realm) => realm.People;

        public static List<Person> getUnits(this Clan clan) => clan.People;

        // Soldiers are counted, not persons: nobody on record is drafted one by one.
        public static bool checkCanMakeWarrior(this City city, Person person) => false;
        public static void makeWarrior(this City city, Person person) { }

        public static void setCity(this Person person, City city) => person.JoinCity(city);

        // Windows of the base game were told a city had changed; the panels here read it live.
        public static void setStatusDirty(this City city) { }
        // ... and kept one army object per city with soldiers in it. Troops are corps here.
        public static void checkArmyExistence(this City city) { }

        // A realm takes the ways of the city it is founded at.
        public static void setCityMetas(this Realm realm, City city)
        {
            if (realm == null || city == null) return;
            if (city.HasCulture()) realm.SetCulture(city.Culture);
            if (city.HasReligion()) realm.SetReligion(city.Religion);
        }

        // A realm founded out of another keeps its faith and its culture.
        public static void copyMetasFromOtherKingdom(this Realm realm, Realm other)
        {
            if (other == null) return;
            if (other.HasReligion()) realm.SetReligion(other.Religion);
            if (other.HasCulture()) realm.SetCulture(other.Culture);
        }

        public static int getAge(this City city) =>
            city?.World == null ? 0 : Math.Max(0, (city.World.Month - city.FoundedMonth) / 12);

        // Content: its loyalty is not below zero.
        public static bool isHappy(this City city) => city.GetLoyalty() >= 0;

        // The base game's capture by units standing in a city. Occupation is kept by the ported rules, which the
        // callers ask as well (see City._capturing_units).
        public static bool isGettingCaptured(this City city) => city._capturing_units.Count > 0;

        public static int countTotalFood(this Realm realm)
        {
            double total = 0;
            foreach (City city in realm.Cities) total += city.GetTotalFood();
            return (int)Math.Min(int.MaxValue, total);
        }

        // A realm's own share of its renown is what it won in war (see Realm.GetRenown).
        public static void addRenown(this Realm realm, int amount) => realm.WarRenown += amount;

        // One people: no one is against, or for, another kind.
        public static bool hasXenophobic(this Person person) => false;
        public static bool hasXenophiles(this Person person) => false;

        public static void ForEach<T>(this IEnumerable<T> items, Action<T> action)
        {
            foreach (T item in items) action(item);
        }

        // From the world's own stream, so the same world shuffles the same.
        public static void Shuffle<T>(this IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = EcRandom.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }

    // The mod's on-screen news strip: which house a line is about, for the click. The client reads the annals instead.
    public static class ScreenFeedPatch { public static long PendingClan = -1L, PendingBook = -1L, PendingFallen = -1L; }

    // The outside AI service that writes histories in the mod (its HistoryScribe) is not brought over: never set up.
    public sealed class ScribeSettings
    {
        public static readonly ScribeSettings Current = new ScribeSettings();
        public bool Ready => false;
    }

    // The base game's order of its realm list by troops, most first.
    public static class KingdomListComponent
    {
        public static int sortByArmy(Realm a, Realm b) => b.Warriors().CompareTo(a.Warriors());
    }

    // Another mod's people and realms. That mod is not here, so nobody is of them.
    public static class AncientWarfareRules
    {
        public const string XiaSpecies = "Xia";
        public static bool IsXia(string species) => false;
    }

    // Names a new faith from the words its culture has for one (Data/CultureRule.jsonc).
    public static class ReligionPatch
    {
        public static void InsertReligionNameTemplate(Religion religion, string culture)
        {
            if (religion == null || culture == null || !OnomasticsRule.ALL_CULTURE_RULE.TryGetValue(culture, out var setting)) return;
            if (string.IsNullOrEmpty(setting.Religion)) return;
            string[] names = setting.Religion.Split(' ');
            religion.Name = names[EcRandom.Range(0, names.Length)];
        }
    }

    // The mod's performance log file. Timings here are kept by FrameProfiler.
    public static class PerformanceTraceFile { public static void Record(string line) { } }

    // The mod puts a realm's shown name in place of its raw one. Here they are the same (EmpireCraftNamePlateLibrary).
    public static class WorldLogNamePatch
    {
        public static string UseDisplayNames(string text, params Realm[] realms) => text;
    }
}
