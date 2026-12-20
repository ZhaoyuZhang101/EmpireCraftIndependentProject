// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Succession/HeldPeerages.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.

namespace EmpireCraft.Core
{

// 一个人身上代代相传的爵：世家的世爵，或以城为食邑的侯、王。显示爵位的地方都经这里
public static class HeldPeerages
{
    public static string NameOf(PersonalClanIdentity person) =>
        GentrySystem.PeerageOf(person) is { Length: > 0 } house ? house : CityPeerageSystem.PeerageOf(person);

    // 世爵、食邑两样里高的那一等；都没有为无爵
    public static PeeragesLevel LevelOf(PersonalClanIdentity person)
    {
        PeeragesLevel house = GentrySystem.PeerageLevelOf(person);
        PeeragesLevel seat = CityPeerageSystem.Of(CityPeerageSystem.SeatOf(person))?.level ?? PeeragesLevel.peerages_6;
        return house > seat ? house : seat;
    }
}
}
