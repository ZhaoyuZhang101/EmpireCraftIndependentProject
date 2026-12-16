// Generated from the EmpireCraft mod: Scripts/AI/ActorAI/EmpireCraftActorCheckOffice.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;

namespace EmpireCraft.Core
{

public class EmpireCraftActorCheckOffice:GameAIActorBase
{
    public override Type OriginalBeh => GetType();

    public override BehResult Execute(Person pActor)
    {
        if (pActor.IsGone()) return BehResult.Continue;
        if (!pActor.IsOnOffice()) return BehResult.Continue;
        var office = pActor.GetOffice();
        if (office == null)
        {
            pActor.EndOffice();
            return BehResult.Continue;
        }

        // 妃嫔、在位君主的配偶不担任后宫以外的官职(已在任的卸任，另选他人)
        bool rulerOffice = office.meta_object is Realm ruled && ruled.GetOffice() == office;
        // 君主之位不是任官，整条不复核(同没有实体那一路的 OfficeObject.StillServes：在世就还是君主，被罢官禁锢过的储君即位后照旧在位，
        // 废立走 KingdomRulers.Vacate)。以前君位官职只是原版 king 的影子，这里卸了下一轮又照 king 写回；君主改纯数据后官职就是君位，
        // 卸了就是悄悄废掉——王位检查见空位又立回同一人，再卸，君位时有时无
        if (!rulerOffice && (!pActor.CanServeOffice(pActor.Realm) || !pActor.IsAdult() ||
            office.leader_select_method != EmpireCraft.Core.LeaderSelectMethod.Harem &&
            pActor.IsHaremOrConsort()))
        {
            office.RemoveActor();
            pActor.EndOffice();
            return BehResult.Continue;
        }

        // 君主(纯数据君主落成的实体也算，国取他君临的国，见 KingdomRulers)：主头衔没有主人的补到他名下
        Realm throne = KingdomRulers.RealmOf(pActor);
        if (throne != null)
        {
            if (throne.HasMainTitle())
            {
                var mainTitle = throne.GetMainTitle();
                if (mainTitle.owner.IsGone())
                {
                    pActor.AddOwnedTitle(mainTitle);
                    (throne.GetEmpire() ?? throne.GetTakenAllianceEmpire())?
                        .SynchronizeLandedLegalTitles(throne);
                }
            }
        }
        if (office.actor_id == pActor.Key) return BehResult.Continue;
        pActor.EndOffice();
        return BehResult.Continue;
    }
}
}
