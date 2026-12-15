namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
// 一城自立成国(mod KingdomFounding.Raise)：模组照原版新建王国对象、起国名、配色、抄元对象，再把城挂上去。
// 本作立国走 City.MakeOwnRealm(WorldOps.FoundRealm：新国、国名、颜色、城与君主一起定)；
// 立国者没有实体的由本城城主出面。兼领立国(在位之君另立一国、只挂名，见 FoundInUnion)本作没有：立不成。
public static partial class KingdomFounding
{
    internal static Realm Raise(City seat, PersonView founder, bool rebellion, bool fellApart, bool union = false)
    {
        if (union || seat?.Record == null || seat.IsGone()) return null;
        Person body = founder.Body ?? seat.Leader;
        if (body == null || !body.Alive) return null;
        return seat.MakeOwnRealm(body, rebellion, fellApart);
    }
}
}
