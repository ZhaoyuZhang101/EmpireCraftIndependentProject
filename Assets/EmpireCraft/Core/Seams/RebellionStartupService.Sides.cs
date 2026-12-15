using System.Collections.Generic;

namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
// 起事的一方攻、被叛的一方守(mod RebellionStartupService.PutRebelsOnAttack)：模组对调原版战争数据里两边的名单、主攻主守，
// 再记发起人。本作的战争对象自己记着两边(War.Attackers/Defenders、Past…、MainAttacker/MainDefender)，照样对调；
// 本作不记发起人。
public static partial class RebellionStartupService
{
    public static void PutRebelsOnAttack(War war, Realm rebel)
    {
        if (war?.Record == null || rebel?.Record == null || !war.IsDefender(rebel)) return;
        Swap(war.Attackers, war.Defenders);
        Swap(war.PastAttackers, war.PastDefenders);
        (war.MainAttacker, war.MainDefender) = (war.MainDefender, war.MainAttacker);
    }

    private static void Swap(List<Realm> a, List<Realm> b)
    {
        var held = new List<Realm>(a);
        a.Clear();
        a.AddRange(b);
        b.Clear();
        b.AddRange(held);
    }
}
}
