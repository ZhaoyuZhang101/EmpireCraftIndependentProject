namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
// 历任城主(mod CityLeaders "历任城主"一节)：模组在纯净地图下替原版记城的 past_rulers、total_leaders。
// 本作的城没有这份账(城主是城官职，任免记在官职与人物上)，所以就任、离任、改号都不记。
public static partial class CityLeaders
{
    public static void NoteAccession(City city, long id, string name) { }

    public static void RemapTenure(long previousId, Person actor) { }

    public static void NoteDeparture(City city) { }
}
}
