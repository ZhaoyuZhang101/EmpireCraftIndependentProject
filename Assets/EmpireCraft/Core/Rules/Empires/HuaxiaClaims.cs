// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Empires/HuaxiaClaims.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 华夏之国的宣称(用户 2026-12-13 "法理宣称界面华夏也要有，但逻辑和西方的不大一样，至少血缘的影响力没那么大")。
// 握着法理都城、占着过半之外(WarGoalSystem.HoldsTitle)，再认四样来由：
//   · 故土 homeland：这一方握过的王国法理，失掉不满 HomelandYears 年；
//   · 前朝旧疆 former：承同一块帝国法理的前朝握过、本朝没握过的王国法理，前朝失掉不满 FormerYears 年；
//   · 宗藩 clan：朝廷对帝国之外、与皇族同出一系的非帝之国——宗室之国叛离、自立，朝廷可据此收回；
//     独立之国彼此的血亲、姻亲一概不给宣称；
//   · 一统 unity：称了帝的一方，对本帝国法理之内的各块王国法理都有宣称。
// 握过哪些法理每年记一次账(KingdomExtraData.held_titles 记这一方的，EmpireCore.held_titles 记历朝的)。
public static class HuaxiaClaims
{
    public const int HomelandYears = 50, FormerYears = 150;

    public static bool Applies(Realm kingdom)
    {
        if (kingdom?.Record == null || kingdom.IsGone() || WesternRealm.Applies(kingdom)) return false;
        try
        {
            return InstitutionSystem.GetCultureLine(CultureService.GetRealmCulture(kingdom)) == "Huaxia";
        }
        catch
        {
            return false;
        }
    }

    // 查过的记一个月(挑开战目标、定收复之地逐城问同一块法理，见 WarGoalSystem.Claimed)；每月、换世界清掉
    private static readonly Dictionary<(long realm, long title), (string source, float years)> Cache = new();
    public static void ClearCache() => Cache.Clear();

    // 这一方对这块王国法理的来由(没有为 null)；years：故土、前朝旧疆还剩几年(别的为 -1)
    public static string Source(Realm realm, KingdomTitle title, out float years)
    {
        years = -1f;
        if (title == null || title.IsGone() || realm?.Record == null) return null;
        if (Cache.TryGetValue((realm.Key, title.Key), out var cached))
        {
            years = cached.years;
            return cached.source;
        }
        string source = Compute(realm, title, out years);
        Cache[(realm.Key, title.Key)] = (source, years);
        return source;
    }

    private static string Compute(Realm realm, KingdomTitle title, out float years)
    {
        years = -1f;
        if (!Applies(realm)) return null;
        Dictionary<long, double> own = realm.GetOrCreate().held_titles;
        if (own != null && own.TryGetValue(title.Key, out double lost))
        {
            float since = GameClock.YearsSince(lost);
            if (since < HomelandYears)
            {
                years = HomelandYears - since;
                return "homeland";
            }
        }
        Empire empire = realm.IsEmpire() ? realm.GetEmpire() : null;
        if (empire == null || empire.IsGone() || empire.CoreKingdom != realm) return null;
        EmpireCore core = EmpireCoreManager.Get(empire);
        if (core?.held_titles != null && core.held_titles.TryGetValue(title.Key, out double past) &&
            (own == null || !own.ContainsKey(title.Key)))
        {
            float since = GameClock.YearsSince(past);
            if (since < FormerYears)
            {
                years = FormerYears - since;
                return "former";
            }
        }
        SpecificClan royal = empire.EmpireSpecificClan;
        bool unity = false;
        foreach (City city in title.GetCities())
        {
            if (city?.Record == null || city.IsGone()) continue;
            Realm owner = city.Realm;
            if (royal != null && owner?.Record != null && !owner.IsGone() && !owner.IsEmpire() && FrontSystem.ModRealm(owner) != realm &&
                KingdomRulers.HouseOf(owner) is { } house && SpecificClanManager.SameLineage(house, royal)) return "clan";
            if (!unity && core != null && DeJureShareSystem.CoresOf(city).Contains(core)) unity = true;
        }
        return unity ? "unity" : null;
    }

    public static bool Claims(Realm realm, KingdomTitle title) => Source(realm, title, out _) != null;

    // 每年记账(WesternRealm.Monthly 调)：各块王国法理眼下握在谁手里(握都城或占过半)，记到那一方与它的帝国法理名下
    public static void Yearly()
    {
        if (ModClass.KINGDOM_TITLE_MANAGER == null || EmpireWorld.Current?.LiveRealms == null) return;
        try
        {
            double now = GameClock.Now;
            var counts = new Dictionary<Realm, int>();
            foreach (KingdomTitle title in ModClass.KINGDOM_TITLE_MANAGER)
            {
                if (title == null || title.IsGone()) continue;
                counts.Clear();
                int total = 0;
                Realm seat = null;
                foreach (City city in title.GetCities())
                {
                    if (city?.Record == null || city.IsGone()) continue;
                    total++;
                    Realm realm = city.Realm == null ? null : FrontSystem.ModRealm(city.Realm);
                    if (realm?.Record == null || realm.IsGone()) continue;
                    counts[realm] = counts.TryGetValue(realm, out int count) ? count + 1 : 1;
                    if (city == title.title_capital) seat = realm;
                }
                foreach (KeyValuePair<Realm, int> pair in counts)
                {
                    Realm realm = pair.Key;
                    if (realm != seat && pair.Value * 2 <= total || !Applies(realm)) continue;
                    var data = realm.GetOrCreate();
                    (data.held_titles ??= new Dictionary<long, double>())[title.Key] = now;
                    if (realm.IsEmpire() && realm.GetEmpire() is { } empire && !empire.IsGone() && empire.CoreKingdom == realm &&
                        EmpireCoreManager.Get(empire) is { } core)
                        (core.held_titles ??= new Dictionary<long, double>())[title.Key] = now;
                }
            }
            // 过期的划掉
            foreach (Realm kingdom in EmpireWorld.Current.LiveRealms)
            {
                Dictionary<long, double> held = kingdom?.Record == null ? null : kingdom.GetOrCreate().held_titles;
                if (held == null) continue;
                foreach (long id in held.Where(pair => GameClock.YearsSince(pair.Value) >= HomelandYears).Select(pair => pair.Key).ToList())
                    held.Remove(id);
            }
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft][宣称] 华夏法理记账失败: {exception.Message}");
        }
    }
}
}
