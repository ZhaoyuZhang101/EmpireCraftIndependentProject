// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Polities/Western/WesternMarch.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.

namespace EmpireCraft.Core
{

// 边疆伯爵领是替主君守边的：得有主君(在帝国里，或是别国的附庸)，又挨着主君一系之外、文化或信仰不同的国。
// 以前只要挨着任何外国就算，独立小国个个成了边疆伯爵领；不合的照寻常伯爵领(Feudalism 配置的 march_border 条件)。
public static class WesternMarch
{
    public static bool Is(Realm kingdom)
    {
        if (kingdom?.Cities == null || kingdom.IsEmpire()) return false;
        if (!kingdom.IsInEmpire() && FeudalVassalService.GetOverlord(kingdom) == null) return false;
        Realm top = EmpireCoreControl.Sovereign(kingdom);
        string culture = CultureService.GetRealmCulture(kingdom);
        foreach (City city in kingdom.Cities)
            foreach (Realm next in city.NeighbourRealms)
            {
                if (next?.Record == null || next == kingdom || next.IsGone() || next.IsWild || next.IsInSameEmpire(kingdom) ||
                    EmpireCoreControl.Sovereign(next) == top) continue;
                if (next.HasReligion() && kingdom.HasReligion() && next.Religion != kingdom.Religion) return true;
                string other = CultureService.GetRealmCulture(next);
                if (CultureService.IsValidCulture(culture) && CultureService.IsValidCulture(other) && culture != other) return true;
            }
        return false;
    }
}
}
