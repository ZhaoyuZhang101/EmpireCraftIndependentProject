// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Diplomacy/AllianceChronicle.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 同盟的盟事与处置(外交窗口「同盟」页用，见 DiplomacyWindow.Alliance)：
//   · 盟主：盟里国力最强的一国，只是个标记，没有额外的权；
//   · 盟事：立盟、现有各国入盟的年份从原版数据读；退盟、逐出原版不留痕，从改动起记在同盟自己的附加数据里(随存档走，旧档没有就只有立盟与入盟)；
//   · 邀入、逐出、解散：都算神力，帝国与帝国成员照旧不入同盟。
//   独立服务器的替身没有同盟附加数据，那边只留个空的 OnLeft(不记盟事，界面也不在那边)。
public static class AllianceChronicle
{
    private static bool Alive(Realm kingdom) => kingdom?.Record != null && !kingdom.IsGone();
    public static bool Alive(Alliance alliance) => alliance?.Record != null && alliance.Alive;

    public static List<Realm> Members(Alliance alliance) =>
        !Alive(alliance) ? new List<Realm>()
            : alliance.Members.Where(Alive).OrderByDescending(kingdom => kingdom.GetNationalPower()).ToList();

    public static Realm Leader(Alliance alliance) => Members(alliance).FirstOrDefault();

#if EC_SERVER
    public static void OnLeft(Alliance alliance, Realm kingdom) { }
#else
    private const string LogKey = "ec_alliance_log";
    private const int MostEntries = 40;
    // 逐出时由这里自己记，Alliance.leave 的补丁不再记一条退盟
    private static bool _expelling;

    // 原版 Alliance.leave 之后(见 AlliancePatch)
#if EC_PENDING
    public static void OnLeft(Alliance alliance, Realm kingdom)
    {
        if (_expelling || alliance?.Record == null || kingdom?.Record == null) return;
        Append(alliance, "leave", kingdom.GetKingdomName());
    }

    private static void Append(Alliance alliance, string kind, string name)
    {
        if (EmpireWorld.Current == null || string.IsNullOrEmpty(name)) return;
        alliance.Record.get(LogKey, out string log, "");
        List<string> lines = string.IsNullOrEmpty(log) ? new List<string>() : log.Split('\n').ToList();
        lines.Add($"{GameClock.Now:0.##}|{kind}|{name.Replace('|', ' ').Replace('\n', ' ')}");
        if (lines.Count > MostEntries) lines.RemoveRange(0, lines.Count - MostEntries);
        alliance.Record.set(LogKey, string.Join("\n", lines));
    }
#endif

    // 新的在上
#if EC_PENDING
    public static List<(double at, string text)> Events(Alliance alliance)
    {
        var events = new List<(double at, string text)>();
        if (!Alive(alliance)) return events;
        List<Realm> members = Members(alliance);
        string founders = alliance.Record.founder_kingdom_name;
        events.Add((alliance.Record.created_time, string.Format(LM.Get("dip_ally_log_found"),
            string.IsNullOrEmpty(founders) ? alliance.Record.Name : founders)));
        foreach (Realm member in members)
        {
            double joined = member.Record.timestamp_alliance;
            // 立盟当年入盟的就是发起的几国，不另写一条
            if (joined > 0d && GameClock.YearsSince(alliance.Record.created_time) - GameClock.YearsSince(joined) >= 1)
                events.Add((joined, string.Format(LM.Get("dip_ally_log_join"), member.GetKingdomName())));
        }
        alliance.Record.get(LogKey, out string log, "");
        if (!string.IsNullOrEmpty(log))
            foreach (string line in log.Split('\n'))
            {
                string[] parts = line.Split('|');
                if (parts.Length < 3 || !double.TryParse(parts[0], out double at)) continue;
                events.Add((at, string.Format(LM.Get(parts[1] == "expel" ? "dip_ally_log_expel" : "dip_ally_log_leave"), parts[2])));
            }
        return events.OrderByDescending(entry => entry.at).ToList();
    }
#endif

    // ───────── 处置：能做返回 null，不能做返回原因的本地化键 ─────────
#if EC_PENDING
    public static string CanInvite(Alliance alliance, Realm kingdom)
    {
        if (!Alive(alliance) || !Alive(kingdom)) return "dip_ally_reason_pick";
        if (alliance.hasKingdom(kingdom)) return "dip_ally_reason_member";
        if (kingdom.HasAlliance()) return "dip_ally_reason_other_alliance";
        if (kingdom.IsEmpire() || kingdom.IsInEmpire()) return "diplomacy_reason_empire_alliance";
        return alliance.Members.Any(member => Alive(member) && member.IsAtWarWith(kingdom)) ? "diplomacy_reason_at_war" : null;
    }

    public static string CanExpel(Alliance alliance, Realm kingdom)
    {
        if (!Alive(alliance) || !Alive(kingdom)) return "dip_ally_reason_pick";
        return alliance.hasKingdom(kingdom) ? null : "dip_ally_reason_not_member";
    }

    public static bool Invite(Alliance alliance, Realm kingdom)
    {
        if (CanInvite(alliance, kingdom) != null) return false;
        return MembershipCooldown.ByGod(() => alliance.Join(kingdom, true, true));
    }

    public static bool Expel(Alliance alliance, Realm kingdom)
    {
        if (CanExpel(alliance, kingdom) != null) return false;
        string name = kingdom.GetKingdomName();
        _expelling = true;
        try
        {
            alliance.Leave(kingdom);
        }
        finally
        {
            _expelling = false;
        }
        if (Alive(alliance)) Append(alliance, "expel", name);
        // 只剩一国：同盟散了
        if (Alive(alliance) && alliance.Members.Count(Alive) < 2) EmpireWorld.Current.DissolveAlliance(alliance);
        return true;
    }
#endif

    public static bool Dissolve(Alliance alliance)
    {
        if (!Alive(alliance)) return false;
        EmpireWorld.Current.DissolveAlliance(alliance);
        return true;
    }
#endif
}
}
