// Generated from the EmpireCraft mod: Scripts/AI/ActorAI/EmpireCraftActorAddLover.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;

namespace EmpireCraft.Core
{

public class EmpireCraftActorAddLover:GameAIActorBase
{
    public override Type OriginalBeh => GetType();

#if EC_PENDING
    public override BehResult Execute(Person pActor)
    {
        // 世界法则关了后宫：不纳妾、不与妾室生子(2026-12-08 用户：世界法则不生效)
        if (!OfficeSelector.HaremAllowed) return BehResult.Continue;
        // 纯净地图(2026-12-03 7.6 收尾)：纳妾生育只走族谱(见 RoyalHouseSystem)，不按落成着的实体纳妾、与实体妃嫔生子
        // 古战接管的国照旧(君主还是原版实体)
        if (PureMapMode.Enabled && !EmpireCraft.Core.AncientWarfareCompatibility.OwnsObject(pActor)) return BehResult.Continue;
        if (!pActor.IsFitToRule()) return BehResult.Continue;
        // 原版几岁就算成年：到了生养的年纪才纳妾、娶妻(见 RealisticAgeSystem.MinParentAge)
        if (!pActor.IsAdult() || !RealisticAgeSystem.OldEnoughToParent(pActor)) return BehResult.Continue;
        if (!pActor.HasRealm()) return BehResult.Continue;
        if (pActor.IsEmperorPerson()) return BehResult.Continue;
        var culture = pActor.Culture;
        if (culture==null) return BehResult.Continue;
        if (!culture.HasTrait("patriarchy")&&!culture.HasTrait("matriarchy")) return BehResult.Continue;
        var loverSex = culture.HasTrait("patriarchy") ? Sex.Female : Sex.Male;
        var identity = pActor.GetPersonalIdentity();
        if ( identity == null) return BehResult.Continue;
        if (pActor.Age()>70) return BehResult.Continue;
        var cus = identity.concubines;
        if (cus.Count > 0)
        {
            cus.ForEach(c =>
            {
                var id = c.identity;
                var cIdentity = SpecificClanManager.getPerson(id);
                var cActor = cIdentity._actor;
                if (cActor != null)
                {
                    if (RealisticAgeSystem.OldEnoughToParent(cActor) &&
                        OverallHelperFunc.HasChangeToGiveBirth(cActor, pActor)&&cActor.IsNeedToGiveBirth()&&
                        EmpireCraft.Core.RoyalHouseSystem.CanBirth(pActor))
                    {
                        BabyMaker.makeBaby(pActor, cActor); 
                        cActor.RecordGiveBirthTime();
                    }
                }
            });
        }
        if (pActor.Money > 25&&pActor.IsNeedToAddLover())
        {
            Random random = new EmpireCraft.Core.EcSystemRandom();
            var possibility = random.NextDouble();
            if (possibility < 0.3f)
            {
                pActor.AddMoney(-25);
                // 原版的恋人与模组家族里的配偶/妾都要空着(只看原版会把别人的妻妾挑走)
                var actor = pActor.Realm.People.Find(a => a.Sex == loverSex
                                                              && a.Age() <= 35 && a.IsAdult()
                                                              && RealisticAgeSystem.OldEnoughToParent(a)
                                                              && !a.HasSpouse()
                                                              && a.GetPersonalIdentity()?.IsFreeToMarry(identity.id) != false
                                                              && !KinshipRules.AreCloseKin(pActor, a));
                if (actor == null) return BehResult.Continue;
                identity.setLover(actor, true);
            }
        }
        return BehResult.Continue;
    }
#endif
}
}
