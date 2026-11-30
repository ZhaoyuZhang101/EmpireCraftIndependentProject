using System;
using System.Collections.Generic;
using System.Linq;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;
using Mathf = EmpireCraft.Core.EcMath;

namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
public static partial class CorpsArmSystem
{
    internal static Arm PlannedArm(CorpsData corps)
    {
        if (corps == null) return Arm.Infantry;
        if (corps.militia) return Arm.Militia;
        if (corps.arm >= 0 && Enum.IsDefined(typeof(Arm), corps.arm)) return (Arm)corps.arm;
        // 新成军(或旧存档第一次读到)：按本文化眼下的编成定下，之后不再自动变；建制列不了的换成编成里能列装的头一种
        if (corps.parent_id >= 0 && EmpireWorld.Current?.RealmByKey(corps.kingdom_id) is Realm realm &&
            CorpsSystem.Find(realm,corps.parent_id) is CorpsData parent && parent.parent_id < 0)
            return PlannedArm(parent);
        Arm picked = Pick(corps);
        if (!FormationSystem.AllowsArm(corps, picked))
            foreach ((Arm arm, int _) in Mix(Culture(corps)).Item2)
                if (FormationSystem.AllowsArm(corps, arm))
                {
                    picked = arm;
                    break;
                }
        return picked;
    }

    public static Arm Of(CorpsData corps)
    {
        Arm arm = PlannedArm(corps);
        if (corps != null && !corps.militia && corps.arm != (int)arm) corps.arm = (int)arm;
        return arm;
    }

    internal static Arm UnfundedArm(CorpsData corps)
    {
        foreach ((Arm arm,int _) in Mix(Culture(corps)).Item2)
            if (!CorpsSystem.NeedsEquipment(arm) && FormationSystem.AllowsArm(corps,arm)) return arm;
        return Arm.Infantry;
    }

    public static bool CanRefit(CorpsData corps)
    {
        if (corps == null || corps.militia) return false;
        Arm target = UpgradeOf(corps);
        if (target == Of(corps)) return false;
        if (!CorpsSystem.NeedsEquipment(target)) return true;
        City home = CorpsSystem.Home(corps);
        return home?.Realm?.Key == corps.kingdom_id && corps.strength > 0 && corps.parent_id < 0 &&
            Math.Ceiling(corps.strength) <= CorpsSystem.EquipmentQuote(home,target).Capacity &&
            !CorpsSystem.Of(home.Realm).Any(part => part.parent_id == corps.id);
    }

    public static int RefitCost(CorpsData corps)
    {
        if (!CanRefit(corps)) return 0;
        Arm target = UpgradeOf(corps);
        double annual = CityStabilityRules.CorpsAnnual(Mathf.Max(0f, corps.strength) * Upkeep(target), false);
        double bill = Math.Ceiling(annual * RefitYears);
        if (CorpsSystem.NeedsEquipment(target))
            bill = Math.Max(bill, Math.Ceiling(corps.strength) * CorpsSystem.EquipmentQuote(CorpsSystem.Home(corps),target).Gold);
        return (int)Math.Min(int.MaxValue,bill);
    }

    public static bool Refit(Realm kingdom, CorpsData corps)
    {
        if (kingdom?.Record == null || kingdom.IsGone() || corps?.kingdom_id != kingdom.Key || !CanRefit(corps)) return false;
        int cost = RefitCost(corps);
        if (kingdom.GetMoney() < cost) return false;
        Arm target = UpgradeOf(corps);
        if (CorpsSystem.NeedsEquipment(target))
        {
            City home = CorpsSystem.Home(corps);
            if (home?.Realm != kingdom || corps.parent_id >= 0 || CorpsSystem.Of(kingdom).Any(part => part.parent_id == corps.id)) return false;
            var kit = CorpsSystem.EquipmentQuote(home,target);
            double count = Math.Ceiling(corps.strength);
            if (count <= 0 || count > kit.Capacity) return false;
            CorpsSystem.IssueEquipment(home,kit,(int)count,cost);
        }
        else if (cost > 0) kingdom.SubMoney(cost, TreasuryCategory.Military);
        corps.arm = (int)target;
        corps.org = Mathf.Max(0f, corps.org - RefitOrgLoss);
        FrontSystem.Log(kingdom, string.Format(LM.Get("corps_log_refit"), CorpsSystem.Name(corps), Name(target),
            MoneyDisplay.Format(cost)));
        return true;
    }
}
}
