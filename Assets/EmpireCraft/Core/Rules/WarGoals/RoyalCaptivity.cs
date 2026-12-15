// Generated from the EmpireCraft mod: Scripts/GeneralSystems/WarGoals/RoyalCaptivity.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Linq;

namespace EmpireCraft.Core
{

// 俘君与赎金(两边都行封建制)：分出胜负的仗，输的一方主战之君有几率被俘，胜方索赎金。
//   · 人不搬家，只记在本国身上；被俘期间王权大跌(RoyalPower)、附庸离心(VassalLoyalty)；
//   · 每年拿国库的四成去赎，付清放归；满 MaxYears 年还付不清，立约放弃对胜方的宣称换人；
//   · 中途身故、换了君主，或胜方亡了，就此了结。
public static class RoyalCaptivity
{
    private const float Chance = 0.3f, YearlyShare = 0.4f;
    private const int MaxYears = 8, NoTreasuryYears = 2;
    private const double IncomeYears = 1.5d;

    private static bool Alive(Realm kingdom) => kingdom?.Record != null && !kingdom.IsGone() && !kingdom.IsWild;
    private static bool Feudal(Realm kingdom) => Alive(kingdom) && kingdom.GetRegime()?.type == RegimeType.Feudalism;

    private static long RulerKey(Realm kingdom)
    {
        PersonView ruler = kingdom.RulerPerson();
        return ruler.Alive && ruler.Identity != null ? ruler.Identity.id : -1L;
    }

    public static Realm Holder(Realm kingdom)
    {
        if (kingdom?.Record == null) return null;
        long id = kingdom.GetOrCreate().captive_holder;
        Realm holder = id < 0L ? null : EmpireWorld.Current?.RealmByKey(id);
        return Alive(holder) ? holder : null;
    }

    public static bool IsCaptive(Realm kingdom) => Holder(kingdom) != null && kingdom.GetOrCreate().captive_ruler == RulerKey(kingdom);

    // WarPatch.end_war
    public static void OnWarEnded(War war, WarOutcome winner)
    {
        if (war?.Record == null || winner != WarOutcome.Attackers && winner != WarOutcome.Defenders || war.GetOrCreate().scripted_war) return;
        Realm victor = winner == WarOutcome.Attackers ? war.GetMainAttacker() : war.GetMainDefender();
        Realm loser = winner == WarOutcome.Attackers ? war.GetMainDefender() : war.GetMainAttacker();
        if (!Feudal(victor) || !Feudal(loser) || victor == loser || loser.Cities.Count == 0 || IsCaptive(loser) ||
            RulerPersonText.SameRuler(victor, loser)) return;
        PersonView ruler = loser.RulerPerson();
        long key = RulerKey(loser);
        if (key < 0L || !ruler.Adult || EcRandom.value >= Chance) return;
        var data = loser.GetOrCreate();
        data.captive_holder = victor.Key;
        data.captive_ruler = key;
        data.captive_since = GameClock.Now;
        data.ransom_due = Math.Max(1L, Math.Max((long)(StateDebtSystem.AnnualStableIncome(loser) * IncomeYears), loser.GetTreasuryBalance() / 3L));
        data.ransom_paid = 0L;
        TranslateHelper.LogEventMessage(string.Format(LM.Get("captive_taken_history"), loser.GetKingdomName(), ruler.Name,
            victor.GetKingdomName(), MoneyDisplay.Format(data.ransom_due)), loser);
        ruler.Note(string.Format(LM.Get("personal_history_captive"), victor.GetKingdomName()));
        LogService.LogInfo($"[EmpireCraft][俘君] {loser.GetKingdomName()} {ruler.Name} 为 {victor.GetKingdomName()} 所俘，赎金 {data.ransom_due}");
    }

    public static void Yearly()
    {
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.ToList())
        {
            if (!Alive(kingdom)) continue;
            var data = kingdom.GetOrCreate();
            if (data.captive_holder < 0L) continue;
            Realm holder = Holder(kingdom);
            if (holder == null || data.captive_ruler != RulerKey(kingdom))
            {
                Clear(data);
                continue;
            }
            long pay = Math.Min(data.ransom_due - data.ransom_paid, (long)(Math.Max(0L, kingdom.GetTreasuryBalance()) * YearlyShare));
            if (pay > 0L)
            {
                int amount = (int)Math.Min(int.MaxValue, pay);
                kingdom.SubMoney(amount, TreasuryCategory.Diplomacy);
                holder.AddMoney(amount, TreasuryCategory.Diplomacy);
                data.ransom_paid += amount;
            }
            int years = GameClock.YearsSince(data.captive_since);
            bool paid = data.ransom_paid >= data.ransom_due || !TreasurySystem.Enabled(kingdom) && years >= NoTreasuryYears;
            if (!paid && years < MaxYears) continue;
            PersonView ruler = kingdom.RulerPerson();
            if (!paid) ClaimRenunciation.Impose(kingdom, holder);
            TranslateHelper.LogEventMessage(string.Format(LM.Get(paid ? "captive_ransomed_history" : "captive_renounced_history"),
                kingdom.GetKingdomName(), ruler.Name, holder.GetKingdomName(),
                paid ? MoneyDisplay.Format(data.ransom_paid) : ClaimRenunciation.Years.ToString()), kingdom);
            ruler.Note(string.Format(LM.Get("personal_history_captive_released"), holder.GetKingdomName()));
            LogService.LogInfo($"[EmpireCraft][俘君] {kingdom.GetKingdomName()} {ruler.Name} 自 {holder.GetKingdomName()} 放归" +
                               $"({(paid ? "付清" : "弃权")}，已付 {data.ransom_paid}/{data.ransom_due})");
            Clear(data);
        }
    }

    private static void Clear(KingdomExtension.KingdomExtraData data)
    {
        data.captive_holder = -1L;
        data.captive_ruler = -1L;
        data.captive_since = -1d;
        data.ransom_due = data.ransom_paid = 0L;
    }

    // 界面用：在谁手里、赎金付了多少
    public static string Text(Realm kingdom) => !IsCaptive(kingdom) ? null : string.Format(LM.Get("captive_status"),
        Holder(kingdom).GetKingdomName(), MoneyDisplay.Format(kingdom.GetOrCreate().ransom_paid),
        MoneyDisplay.Format(kingdom.GetOrCreate().ransom_due));
}
}
