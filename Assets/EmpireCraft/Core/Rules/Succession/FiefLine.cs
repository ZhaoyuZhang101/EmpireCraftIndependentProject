// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Succession/FiefLine.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{

// 封国与食邑找嗣：只传子孙(子亡孙继)，已是一国之君、已有食邑的不兼
public sealed class FiefLine : EmpirePeerageLine
{
    public FiefLine(Empire empire, PersonalClanIdentity predecessor)
        : base(empire, predecessor, actor => Fit(empire, actor), new HashSet<long>(), 0)
    {
    }

    // 地图上的人合不合格(落成以后也照这条复核)
    public static bool Fit(Empire empire, Person actor) =>
        actor != null && !actor.IsGone() && actor.Alive && !actor.IsRulerPerson() && actor.Realm?.GetEmpire() == empire;

    protected override bool CanInherit(PersonalClanIdentity person) =>
        base.CanInherit(person) && !KingdomRulers.IsRuler(PersonView.Of(person)) && !CityPeerageSystem.Holds(person);
}
}
