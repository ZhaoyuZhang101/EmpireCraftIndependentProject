// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Vassals/SubjectRules.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 从属之国与天下、称帝(用户 2026-12-08"打仗附庸吃地很丑, 还会使国家无法称帝, 同一个天下的国家打仗能不选附庸投降吗"，
// 选了"割城或纳土归并""称帝算从属国的地、称帝后转成员国""附庸占地归宗主")：
//   · 同一天下里的仗不立附庸、傀儡、保护国、租借、托管：议和的"附庸/称臣"一项在天下内改为纳土归附——胜方是帝国的
//     败方整国做成员国，不是帝国的整国并入；西方封建攻下都城也不收附庸，照普通攻城易主；
//   · 称帝看实力时，直属的附庸、傀儡、属地都算宗主一份(见 EmpireFormationService.GetBlocMembers)；
//     称帝那一刻法理在本帝国核心里的附庸、傀儡改为帝国成员国(见 AbsorbSubjects)；
//   · 附庸随宗主打仗占下的城、地块归宗主(见 OccupierFor)。
public static class SubjectRules
{
    // 天下内纳土归附比立附庸贵：整国交出
    public const double AnnexShare = 0.9d;

    private static bool Alive(Realm kingdom) => kingdom?.Record != null && !kingdom.IsGone();

    // 两国都城在同一个天下里
    public static bool SameTianxia(Realm a, Realm b)
    {
        if (!Alive(a) || !Alive(b) || a == b || a.Capital == null || b.Capital == null) return false;
        EmpireCore lead = TianxiaSystem.LeadOf(a.Capital);
        return lead != null && lead == TianxiaSystem.LeadOf(b.Capital);
    }

    // 议和里"附庸/称臣"一项的价钱比例
    public static double VassalShare(Realm giver, Realm receiver) =>
        SameTianxia(giver, receiver) ? AnnexShare : PeaceTermRules.VassalShare;

    // 纳土归附：胜方在帝国里就做帝国成员国，否则整国并入(逐城易主，见 WarGoalSystem.QueueAnnex)
    public static bool Incorporate(Realm lord, Realm subject)
    {
        if (!Alive(lord) || !Alive(subject) || lord == subject || subject.IsEmpire()) return false;
        // 西方一代只取一块王国法理：整国纳土也算(见 WesternRealm.MayTakeRealm)，取不得的由调用方改赔款
        if (!WesternRealm.MayTakeRealm(lord, subject)) return false;
        WesternRealm.NoteRealmTaken(lord, subject, subject.Capital);
        if (FeudalVassalService.GetOverlord(subject) != null) FeudalVassalService.Break(subject);
        if (PuppetStateSystem.IsPuppet(subject)) PuppetStateSystem.Release(subject, null);
        Empire court = lord.GetEmpire();
        if (court != null && !court.IsGone() && !court.IsArchived())
        {
            Empire former = subject.GetEmpire();
            if (former == court) return true;
            if (former != null && former.CoreKingdom != subject) former.leave(subject);
            if (subject.HasAlliance()) subject.GetAlliance().Leave(subject);
            court.join(subject, pForce: true);
            if (subject.GetEmpire() == court) return true;
        }
        return WarGoalSystem.QueueAnnex(subject, lord) > 0;
    }

    // 直属的从属国：封建附庸、傀儡、属地
    public static IEnumerable<Realm> DirectSubjects(Realm lord)
    {
        if (!Alive(lord)) return Enumerable.Empty<Realm>();
        return FeudalVassalService.GetDirectVassals(lord)
            .Concat(PuppetStateSystem.PuppetsOf(lord))
            .Concat(ColonySystem.ColoniesOf(lord))
            .Where(Alive).Distinct();
    }

    // 称帝那一刻：法理在本帝国核心里的附庸、傀儡改为成员国(属地不动，殖民地另有独立与自治的路子)
    public static void AbsorbSubjects(Empire empire, Realm founder)
    {
        if (empire == null || empire.IsGone() || !Alive(founder)) return;
        EmpireCore core = founder.Capital?.GetEmpireCore();
        if (core == null) return;
        var subjects = FeudalVassalService.GetDirectVassals(founder).Concat(PuppetStateSystem.PuppetsOf(founder))
            .Where(Alive).Distinct().ToList();
        foreach (Realm subject in subjects)
        {
            if (subject.IsEmpire() || subject.Capital?.GetEmpireCore() != core) continue;
            if (FeudalVassalService.GetOverlord(subject) != null) FeudalVassalService.Break(subject);
            if (PuppetStateSystem.IsPuppet(subject)) PuppetStateSystem.Release(subject, null);
            Empire former = subject.GetEmpire();
            if (former != null && former != empire && former.CoreKingdom != subject) former.leave(subject);
            if (subject.HasAlliance()) subject.GetAlliance().Leave(subject);
            empire.join(subject, pForce: true);
            if (subject.GetEmpire() != empire) continue;
            empire.RecordHistory(directContent: string.Format(LM.Get(WesternTitles.KingKey("empire_formation_subject_joined",
                    WesternTitles.StyledAsKingdom(empire))),
                subject.GetKingdomName(), empire.GetEmpireName()), kingdomId: subject.Key);
        }
    }

    // 附庸随宗主打仗：占下的城、地块记在宗主名下(宗主也在这场仗的同一边才算)
    public static Realm OccupierFor(Realm occupier, War war)
    {
        if (!Alive(occupier) || war == null) return occupier;
        Realm lord = FeudalVassalService.GetOverlord(occupier) ?? PuppetStateSystem.Master(occupier);
        if (!Alive(lord)) return occupier;
        bool sameSide = war.Attackers.Contains(occupier) && war.Attackers.Contains(lord) ||
                        war.Defenders.Contains(occupier) && war.Defenders.Contains(lord);
        return sameSide ? lord : occupier;
    }
}
}
