// Generated from the EmpireCraft mod: Scripts/GeneralSystems/WarGoals/ClaimRenunciation.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 弃权：立约放弃对某国的宣称若干年(议和台的 Renounce 条款、俘君赎归)。期内血亲、旧领地、手添的宣称对它都不作数
// (RoyalMarriageSystem.HasClaim、WesternRealm.Claimed)。对方先来打，约就作废。记在弃权之国上：对方国 id → 到期时间。
public static class ClaimRenunciation
{
    public const int Years = 30;
    private const double UnitsPerYear = 60d;

    public static bool Binds(Realm claimant, Realm target)
    {
        if (claimant?.Record == null || target?.Record == null || EmpireWorld.Current == null) return false;
        if (On(claimant, target)) return true;
        // 向宗主弃的权也管着它名下的附庸
        return FeudalVassalService.GetOverlord(target) is Realm lord && lord != claimant && On(claimant, lord);
    }

    private static bool On(Realm claimant, Realm target)
    {
        Dictionary<long, double> renounced = claimant.GetOrCreate().renounced_claims;
        return renounced != null && renounced.TryGetValue(target.Key, out double until) && GameClock.Now < until;
    }

    public static void Impose(Realm claimant, Realm target)
    {
        if (claimant?.Record == null || target?.Record == null || claimant == target) return;
        var data = claimant.GetOrCreate();
        data.renounced_claims ??= new Dictionary<long, double>();
        double now = GameClock.Now;
        foreach (long expired in data.renounced_claims.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToList())
            data.renounced_claims.Remove(expired);
        data.renounced_claims[target.Key] = now + Years * UnitsPerYear;
        WesternRealm.ClearOpinionCache();
        LogService.LogInfo($"[EmpireCraft][弃权] {claimant.GetKingdomName()} 放弃对 {target.GetKingdomName()} 的宣称 {Years} 年");
    }

    // 有没有可弃的宣称
    public static bool HasAny(Realm claimant, Realm target) => WesternRealm.Applies(claimant) && !Binds(claimant, target) &&
        (RoyalMarriageSystem.HasClaim(claimant, target) || WesternRealm.HasDeJureClaim(claimant, target));

    // 值多少：王位宣称按对方全境一成半，城的宣称按那些城的三成(至多全境两成半)，取大的
    public static int Value(Realm claimant, Realm target)
    {
        int realm = PeaceTermRules.RealmValue(target);
        double blood = RoyalMarriageSystem.HasClaim(claimant, target) ? realm * 0.15d : 0d;
        double cities = WarGoalSystem.Claimed(claimant, target.Cities).Sum(PeaceTermRules.CityValue) * 0.3d;
        return (int)Math.Round(Math.Max(blood, Math.Min(cities, realm * 0.25d)));
    }

    // 收了对方弃权之约又去打它的，约作废(WarPatch.end_war，结算前)
    public static void OnWarEnded(War war)
    {
        Realm attacker = war?.GetMainAttacker(), defender = war?.GetMainDefender();
        if (attacker?.Record == null || defender?.Record == null) return;
        defender.GetOrCreate().renounced_claims?.Remove(attacker.Key);
    }
}
}
