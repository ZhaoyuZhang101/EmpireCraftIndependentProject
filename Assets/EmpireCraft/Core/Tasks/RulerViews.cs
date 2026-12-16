// Generated from the EmpireCraft mod: Scripts/AI/RulerViews.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.

namespace EmpireCraft.Core
{

// 各处 AI 按人认君主时共用的几个小判断(君主改纯数据后 Realm.king 留空，见 KingdomRulers)
internal static class RulerViews
{
    // 君主的人物编号；没有君主为 -1。两国是不是同一个君主就比这个(以前比 king 实体)
    public static long RulerId(Realm kingdom)
    {
        PersonView ruler = kingdom.RulerPerson();
        return ruler.Exists ? ruler.Id : -1L;
    }

    // 入了派系没有：有实体的照实体记的派系编号(同 Person.HasFaction)，没有实体的看扩展数据里的派系还在不在
    public static bool HasFaction(PersonView person, Empire hint = null)
    {
        if (person.Body != null) return person.Body.HasFaction();
        return person.Alive && FactionPeople.FactionOf(person, hint) != null;
    }

    public static FixedFaction FactionOf(PersonView person, Empire hint = null) =>
        person.Body != null ? person.Body.GetFaction() : person.Alive ? FactionPeople.FactionOf(person, hint) : null;
}
}
