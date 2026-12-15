// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Polities/Western/FiefFeud.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 伯爵领自己打仗，两种：
//   · 王国里的伯爵领：王权低时，邻近的两家领主拿私兵打私战(不是国与国的战争，按私兵多寡结算)。打满两年见分晓，
//     赢家抢走输家城库的一部分，输家折兵；兵力悬殊的夺邑——那座城从此听赢家的。国王缓过来就勒令罢兵；
//   · 同奉一主的附庸国：宗主王权低时互相开战(EmpireWarType.私战，不拉别人下场)，打下的城归自己，满三年罢兵。
// 神圣罗马那样开帝国议会的，成员之间的私战另有一套(见 HolyRomanSystem.Feuds)，这里不管。
public static class FiefFeud
{
    private const int FeudYears = 2, VassalWarYears = 3, MinTroops = 20, VassalWarOpinion = 30;
    private const float StartChance = 0.2f, VassalWarChance = 0.12f, Plunder = 0.3f;
    private const double StartEdge = 1.1d, TakeRatio = 1.6d, WallBonus = 1.15d, VassalWarEdge = 1.2d;

    // 正在开附庸之间的私战(HolyRomanSystem.ContainedWar：不扩附庸、不升级)
    public static bool Declaring { get; private set; }

    private static bool Alive(Realm kingdom) => kingdom?.Record != null && !kingdom.IsGone() && !kingdom.IsWild;

    // 正跟哪家私战
    public static City Opponent(City city)
    {
        long id = city?.Record == null ? -1L : city.GetOrCreate().fief_feud;
        City other = id < 0L ? null : EmpireWorld.Current.CityByKey(id);
        return other?.Record != null && !other.IsGone() && other.Realm == city.Realm ? other : null;
    }

    public static void Yearly(Realm kingdom, float power)
    {
        List<City> seats = kingdom.Cities.Where(city => city?.Record != null && !city.IsGone() && city != kingdom.Capital &&
                                                       RoyalPower.SeatOf(city) == city).ToList();
        foreach (City city in seats)
        {
            var data = city.GetOrCreate();
            if (data.fief_feud < 0L) continue;
            City foe = Opponent(city);
            if (foe == null || foe == kingdom.Capital)
            {
                data.fief_feud = -1L;
                data.fief_feud_lead = false;
                continue;
            }
            // 只由挑起的那一家结算
            if (!data.fief_feud_lead) continue;
            if (power >= RoyalPowerRules.OrderAt)
            {
                End(city, foe);
                Tell("fief_feud_stopped", kingdom, kingdom.GetKingdomName(), city.GetCityName(), foe.GetCityName());
            }
            else if (GameClock.YearsSince(data.fief_feud_at) >= FeudYears) Resolve(kingdom, city, foe);
        }
        if (power < RoyalPowerRules.FeudBelow)
        {
            TryStart(kingdom, seats);
            TryVassalWar(kingdom);
        }
        StopVassalWars(kingdom);
    }

    private static void End(City a, City b)
    {
        foreach (City city in new[] { a, b })
        {
            var data = city.GetOrCreate();
            data.fief_feud = -1L;
            data.fief_feud_lead = false;
        }
    }

    private static void TryStart(Realm kingdom, List<City> seats)
    {
        if (DiplomacyLaws.WarBlocked || EcRandom.value >= StartChance) return;
        City best = null, target = null;
        double bestEdge = StartEdge;
        foreach (City city in seats)
        {
            if (Opponent(city) != null || !city.LeaderPerson().Alive) continue;
            int ours = RoyalPower.HoldingTroops(city);
            if (ours < MinTroops) continue;
            foreach (City held in RoyalPower.Holdings(city))
                foreach (City next in (IEnumerable<City>)held.NeighbourCities ?? Array.Empty<City>())
                {
                    if (next?.Record == null || next.Realm != kingdom || next == kingdom.Capital) continue;
                    City seat = RoyalPower.SeatOf(next);
                    if (seat == city || Opponent(seat) != null || !seat.LeaderPerson().Alive) continue;
                    double edge = ours / (double)Math.Max(1, RoyalPower.HoldingTroops(seat));
                    if (edge <= bestEdge) continue;
                    bestEdge = edge;
                    best = city;
                    target = seat;
                }
        }
        if (best == null) return;
        var a = best.GetOrCreate();
        var b = target.GetOrCreate();
        a.fief_feud = target.Key;
        b.fief_feud = best.Key;
        a.fief_feud_lead = true;
        b.fief_feud_lead = false;
        a.fief_feud_at = b.fief_feud_at = GameClock.Now;
        Tell("fief_feud_started", kingdom, best.GetCityName(), target.GetCityName());
        LogService.LogInfo($"[EmpireCraft][私战] {kingdom.GetKingdomName()}：{best.GetCityName()}(私兵 {RoyalPower.HoldingTroops(best)}) " +
                           $"攻 {target.GetCityName()}(私兵 {RoyalPower.HoldingTroops(target)})");
    }

    private static void Resolve(Realm kingdom, City attacker, City defender)
    {
        double a = RoyalPower.HoldingTroops(attacker) * EcRandom.Range(0.75f, 1.25f);
        double d = RoyalPower.HoldingTroops(defender) * EcRandom.Range(0.75f, 1.25f) * WallBonus;
        bool won = a >= d, takes = won && a >= d * TakeRatio;
        City winner = won ? attacker : defender, loser = won ? defender : attacker;
        End(attacker, defender);
        loser.GetOrCreate().fief_private *= 0.5f;
        int loot = (int)(Math.Max(0, loser.GetMoney()) * Plunder);
        if (loot > 0)
        {
            loser.SubMoney(loot);
            winner.AddMoney(loot);
        }
        // 输家手里夺来的邑一并归赢家
        if (takes)
            foreach (City city in RoyalPower.Holdings(loser)) city.GetOrCreate().fief_over = winner.Key;
        Tell(takes ? "fief_feud_taken" : "fief_feud_won", kingdom, winner.GetCityName(), loser.GetCityName());
        LogService.LogInfo($"[EmpireCraft][私战] {kingdom.GetKingdomName()}：{winner.GetCityName()} 胜 {loser.GetCityName()}" +
                           $"({Math.Max(a, d):0} 对 {Math.Min(a, d):0}){(takes ? "，夺邑" : "")}");
    }

    #region 同主附庸之间

    public static bool BetweenVassals(War war, Realm lord)
    {
        Realm a = war?.GetMainAttacker(), d = war?.GetMainDefender();
        return Alive(a) && Alive(d) && Alive(lord) && a != lord && d != lord &&
               FeudalVassalService.GetOverlord(a) == lord && FeudalVassalService.GetOverlord(d) == lord;
    }

    private static bool AtWar(Realm kingdom) => kingdom.GetWars().Any(war => war != null && !war.HasEnded());

    private static void TryVassalWar(Realm lord)
    {
        if (DiplomacyLaws.WarBlocked || EcRandom.value >= VassalWarChance) return;
        List<Realm> vassals = FeudalVassalService.GetDirectVassals(lord)
            .Where(vassal => vassal.HasRulerPerson() && vassal.GetOrCreate().feudal_vassal_level < 3 && !AtWar(vassal) &&
                             !MembershipCooldown.ManualJoinActive(vassal)).OrderByDescending(vassal => vassal.GetNationalPower()).ToList();
        foreach (Realm attacker in vassals)
            foreach (Realm defender in vassals)
            {
                if (attacker == defender || !attacker.IsNeighbourWith(defender) || WarGate.Forbidden(attacker, defender) ||
                    (EmpireWorld.Current.Diplomacy?.GetOpinion(attacker, defender)?.Total ?? 0) >= VassalWarOpinion ||
                    attacker.GetNationalPower() < defender.GetNationalPower() * VassalWarEdge) continue;
                War war;
                Declaring = true;
                try
                {
                    war = EmpireWorld.Current.StartWar(attacker, defender, WarKinds.Normal);
                    war?.SetEmpireWarType(EmpireWarType.私战);
                }
                finally
                {
                    Declaring = false;
                }
                if (war?.Record == null) return;
                Tell("vassal_feud_started", lord, attacker.GetKingdomName(), defender.GetKingdomName(), lord.GetKingdomName());
                LogService.LogInfo($"[EmpireCraft][私战] {lord.GetKingdomName()} 的附庸 {attacker.GetKingdomName()} 攻 {defender.GetKingdomName()}");
                return;
            }
    }

    // 满年限罢兵
    private static void StopVassalWars(Realm lord)
    {
        foreach (Realm vassal in FeudalVassalService.GetDirectVassals(lord).ToList())
            foreach (War war in vassal.GetWars().ToList())
                if (war?.Record != null && !war.HasEnded() && war.GetEmpireWarType() == EmpireWarType.私战 &&
                    war.GetMainAttacker() == vassal && BetweenVassals(war, lord) && WarSituation.WarYears(war) >= VassalWarYears)
                    EmpireWorld.Current.EndWar(war, WarOutcome.Peace);
    }

    #endregion

    private static void Tell(string key, Realm realm, params string[] args) =>
        TranslateHelper.LogEventMessage(string.Format(LM.Get(key), args), realm);
}
}
