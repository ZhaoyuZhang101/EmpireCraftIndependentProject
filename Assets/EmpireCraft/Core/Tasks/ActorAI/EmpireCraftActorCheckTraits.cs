// Generated from the EmpireCraft mod: Scripts/AI/ActorAI/EmpireCraftActorCheckTraits.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;

namespace EmpireCraft.Core
{

public class EmpireCraftActorCheckTraits: GameAIActorBase
{
    public override Type OriginalBeh => GetType();

    public override BehResult Execute(Person pActor)
    {
        var office = pActor.GetOffice();
        if (office != null)
        {
            // 君位上的幼主也在任：GetActor 只认成年人，以前带着实体即位的幼主到这里就被摘了官身——君位上还挂着他、
            // 人却"不在任"，王位检查当成空位重开议立，最后判成"先帝崩、皇族绝嗣"全国散伙(2026-12-12 核心日志：汉刘保、刘荫)
            bool seated = office.ThroneRealm != null ? office.actor_id == pActor.Key : office.GetActor() == pActor;
            if (!seated)
            {
                pActor.EndOffice();
            }
        }
        if (!pActor.HasRealm()) return BehResult.Continue;
        if (!pActor.IsAdult()) return BehResult.Continue;
        if (pActor.Realm.GetRegime() == null) return BehResult.Continue;
        if (pActor.Realm.GetRegime().type == RegimeType.LvLing|| pActor.Realm.GetRegime().type == RegimeType.ZhouFeudalism) return BehResult.Continue;
        if (!pActor.HasChooseToBecomeCleric())
        {
            Random random = new EmpireCraft.Core.EcSystemRandom();
            random.NextDouble();
            // 宗教等级越高，入神职的人越多(原来一律四成)：政教合一 25%、国教限制 15%、国教自由 8%、无国教 4%
            double clergy = pActor.Realm.GetRegime().GetReligionLevel() switch
            {
                ReligionLevel.High => 0.25,
                ReligionLevel.Medium => 0.15,
                ReligionLevel.Low => 0.08,
                _ => 0.04
            };
            if (random.NextDouble() <= clergy)
            {
                pActor.AddTrait("cleric");
            }
            pActor.FinishChooseToBecomeCleric();
        }
        return BehResult.Continue;
    }
}
}
