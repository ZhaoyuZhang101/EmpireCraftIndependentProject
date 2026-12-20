// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Warfare/WarMuster.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 出师先集结(群友 2026-11-22 "加个可以在宣战之前先让主力军队集结，不然大帝国各地军队抵达前线时间不同，反而给小国偷掉不少地"
// "大军集结于某地，听命行事""集结兵力优先调用临近省份，省的开战后再支援邻省")：
//   帝国对外开战主要走朝堂诉求(对外扩张、扩张地盘、游牧扩张、迫使朝贡、兴兵讨伐)，以前诉求一通过当场宣战，
//   先陈兵边境再宣战的那道门槛(WarReadinessSystem)只拦谋划开战，诉求宣的仗全绕过去了。现在诉求通过只是"定策"：
//   · 朝廷与离目标近的听调遣的成员国一起动员(CityPopulationSystem.IsMobilizing)，各自范围里的军开往边境——
//     就近的省先动，远处的照旧留守，开战后打不动才上来(WarScopeSystem 的逐级扩大照旧)；
//   · 集结的兵不如对方举国之兵(WideEdge)：两个月后范围翻倍、京师的军也上(muster_wide)；
//   · 范围里的军补到 FilledShare、七成五开到边境就宣战；等满 MaxWaitMonths 个月还没好的仓促开战，
//     可集结的兵连对方一半(AbortEdge)都不到就作罢(知难而退——以前比的是全国总兵力，到不了前线的也算)；
//   · 不战而屈人之兵(同一份反馈"某国闻大军压境，惊惧不已，乞求纳土归附")：集结已毕、兵力是对方 DeterEdge 倍以上，
//     对方是三城以内的小国，DeterChance 的机会当场称臣(附庸或朝贡，见 SmallStateSubmissionSystem.Submit)，仗不打了；
//   · 集结的兵过十万的记一笔大事，开战后主将用最高一档的官名(见 WarCommandSystem.TitleKey)。
//   不在军团模式、与目标不接壤(跨海)、以战养战的起义军：照旧当场开战。定下的目标存在王国数据里，读档接着集结。
// 铺到各处主动对外开战(用户 2026-12-08 "铺到全部开战"，照钢铁雄心"开战前军队提前集结在战线")：统一战争与共主平定、
//   谋求统一、逼冕、霸主讨不庭与伐僭越、战国兼并、攘夷、军阀混战里中央与雄主的统一之战、两帝争正统、圣战(十字军、
//   改革运动的圣战、朝堂的圣战决议)、讨伐脱离的朝贡国、讨伐不赴会的部落、澳宋的攻略，都改走 Declare。
//   · 这些入口开战后各有各的善后(战争类型、目标、战名、记事、记账)，不能在开战总入口(WarReachPatch)一刀拦下：
//     多数是每年掷骰起意、现挑目标，拦下后不会原样再来。所以各处把善后交进来(after)，真开战那一刻才做；
//     善后只在内存里，读档后丢了的照存下的类型、目标开战(少了战名、记事)；
//   · 已经在打仗的国不集结(军队已经动员、在别的战线上，陈不了兵)，照旧当场开战；集结途中被别国打上门的不再等，当月出师；
//   · 集结期间每月看还打不打：各处原来过不过宣战闸(WarGate)不一样，照 Gate 分；
//   · 突然动手的不集结，照旧当场开战：游牧劫掠、草场之争与反目、诸镇火并、战国大名混战、僭号称帝与两朝分立、
//     帝国内部执行禁令、各类起兵叛乱、剧本点名的仗、神力与外交面板里开的仗。
public static class WarMuster
{
    // 集结期间每月按哪道闸看还打不打：Full 过宣战闸(WarGate.CanDeclare)；OwnTributary 同上、但自己的朝贡国照打(共主平定)；
    // Law 只看世界法则(发起的那一处原来就不过宣战闸：同一帝国里的诸侯互伐、有自己的停战规矩的)
    public enum Gate
    {
        Full,
        OwnTributary,
        Law
    }

    // 真开战那一刻的善后(见类头)
    private static readonly Dictionary<long, Action<War>> After = new();

    private const float FilledShare = 0.6f, WideEdge = 1f, AbortEdge = 0.5f, DeterEdge = 4f, DeterChance = 0.5f;
    private const int MaxWaitMonths = 10, WideAfterMonths = 2, DeterMaxCities = 3;
    public const float GrandHost = 100000f;

    // 正在集结的国 → 随它一起动员的成员国(每月更新；读档后头一个月结补回来)
    private static readonly Dictionary<long, List<Realm>> Active = new();
    private static readonly HashSet<long> Follower = new();

    public static void ResetWorldState()
    {
        Active.Clear();
        Follower.Clear();
        After.Clear();
    }

    private static bool Alive(Realm kingdom) => kingdom?.Record != null && !kingdom.IsGone();

    public static bool Mustering(Realm kingdom) => kingdom != null && Active.ContainsKey(kingdom.Key);

    // 随中央集结的成员国(自己不是定策的一方)
    public static bool Following(Realm kingdom) => kingdom != null && Follower.Contains(kingdom.Key);

    public static bool Wide(Realm kingdom) => Mustering(kingdom) && kingdom.GetOrCreate().muster_wide;

    // 集结了几个月(随中央集结的成员按中央的算)：征兵从平时的成数往全征爬(见 CorpsSystem.WarLevyShare)
    public static int Months(Realm kingdom)
    {
        if (!Alive(kingdom)) return 0;
        Realm lead = Mustering(kingdom) ? kingdom : Following(kingdom) ? FrontSystem.ModRealm(kingdom) : null;
        double since = lead?.Record == null ? -1d : lead.GetOrCreate().muster_since;
        return since < 0d || GameClock.Now < since ? 0 : GameClock.MonthsSince(since);
    }

    // 定策的国、目标、随同动员的成员(见 CityPopulationSystem.IsMobilizing)
    public static IEnumerable<(Realm author, Realm target, List<Realm> followers)> Entries()
    {
        if (Active.Count == 0 || EmpireWorld.Current?.LiveRealms == null) yield break;
        foreach (KeyValuePair<long, List<Realm>> pair in Active.ToList())
        {
            Realm author = EmpireWorld.Current.RealmByKey(pair.Key);
            Realm target = Alive(author) ? EmpireWorld.Current.RealmByKey(author.GetOrCreate().muster_target_id) : null;
            if (Alive(target)) yield return (author, target, pair.Value);
        }
    }

    // 朝议定下要打：军团模式下先集结，返回 true 表示受理了(当场开战或开始集结)。
    // announce：开战时走带通告的入口(startWar)，否则直接立战(newWar)，同各诉求原先的写法
    // after：真开战那一刻的善后，给了就全归它(战争类型、目标、战名、记事)，type、goal 只在读档丢了它时兜底；
    // gate：集结期间每月按哪道闸看还打不打；deter：许不许对方闻大军压境称臣(圣战、逼冕不许)
    public static bool Declare(Realm attacker, Realm target, EmpireWarType type, WarGoal goal = WarGoal.None,
        bool locked = false, bool announce = true, Action<War> after = null, Gate gate = Gate.Full, bool deter = true)
    {
        if (!Alive(attacker) || !Alive(target) || attacker == target || attacker.IsAtWarWith(target)) return false;
        var data = attacker.GetOrCreate();
        // 已经在为别的仗集结：不换目标
        if (data.muster_target_id >= 0 && Alive(EmpireWorld.Current.RealmByKey(data.muster_target_id))) return false;
        // 已经在打仗的国陈不了兵(军队在别的战线上)：当场开战
        if (!CorpsSystem.Enabled || CorpsSystem.Insurgent(attacker) || attacker.HasEnemies() || !Borders(attacker, target))
            return Start(attacker, target, type, goal, locked, announce, after, after != null) != null;
        data.muster_target_id = target.Key;
        data.muster_since = GameClock.Now;
        data.muster_war_type = (int)type;
        data.muster_goal = (int)goal;
        data.muster_goal_locked = locked;
        data.muster_announce = announce;
        data.muster_wide = false;
        data.muster_custom = after != null;
        data.muster_gate = (int)gate;
        data.muster_no_deter = !deter;
        if (after != null) After[attacker.Key] = after;
        else After.Remove(attacker.Key);
        Active[attacker.Key] = Followers(attacker, target);
        RebuildFollowers();
        City at = Staging(attacker, target);
        FrontSystem.Log(attacker, string.Format(LM.Get("war_muster_begin"), attacker.GetKingdomName(), at?.GetCityName() ?? "", target.GetKingdomName()));
        LogService.LogInfo($"[EmpireCraft][集结] {attacker.GetKingdomName()} 定策伐 {target.GetKingdomName()}，随同动员 {Active[attacker.Key].Count} 国");
        return true;
    }

    // custom：发起的那一处自己做善后(after)；读档丢了 after 的，存下的类型不是"无"才设(那几处原来就不设类型)
    private static War Start(Realm attacker, Realm target, EmpireWarType type, WarGoal goal, bool locked, bool announce,
        Action<War> after = null, bool custom = false)
    {
        War war = announce
            ? EmpireWorld.Current.StartWar(attacker, target, WarKinds.Normal)
            : EmpireWorld.Current.StartWar(attacker, target, WarKinds.Normal);
        if (war?.Record == null) return null;
        if (after != null)
        {
            try
            {
                after(war);
            }
            catch (Exception exception)
            {
                LogService.LogWarning($"[EmpireCraft][集结] {attacker.GetKingdomName()} 向 {target.GetKingdomName()} 开战后的善后失败: {exception.Message}");
            }
            return war;
        }
        if (!custom || type != EmpireWarType.None) war.SetEmpireWarType(type);
        if (goal != WarGoal.None) WarGoalSystem.Preset(war, goal);
        if (locked) war.GetOrCreate().war_goal_locked = true;
        return war;
    }

    // 接壤：本国(或听调遣的成员)有朝向目标的边境。不接壤的(跨海、隔着别国)没有边境可陈兵，照旧当场开战
    private static bool Borders(Realm attacker, Realm target)
    {
        try
        {
            // 中央自己不挨着、挨着的是听调遣的省：由那些省陈兵边境
            foreach (Realm side in new[] { attacker }.Concat(Followers(attacker, target)))
                if (KingdomFrontLineHelper.GetFriendlyFrontSourceZonesFacingEnemy(side, target).Any(KingdomFrontLineHelper.IsValidZone))
                    return true;
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // 随中央一起动员的成员：听调遣、不在叛乱，有城离目标近(同 WarScopeSystem 的就近范围)
    private static List<Realm> Followers(Realm attacker, Realm target)
    {
        var result = new List<Realm>();
        Empire empire = attacker.GetEmpire();
        if (empire?.CoreKingdom != attacker || empire.kingdoms_list == null) return result;
        foreach (Realm member in empire.kingdoms_list)
        {
            if (!Alive(member) || member == attacker || member == target || member.HasEnemies() || member.IsFactionRebelling() ||
                member.IsLocalRebelling() || !EmpirePeacePatch.Obeys(empire, member)) continue;
            if (WarScopeSystem.Near(member, target)) result.Add(member);
        }
        return result;
    }

    private static void RebuildFollowers()
    {
        Follower.Clear();
        foreach (List<Realm> members in Active.Values)
            foreach (Realm member in members)
                if (Alive(member) && !Active.ContainsKey(member.Key)) Follower.Add(member.Key);
    }

    // 集结在哪座城(记事用)：本国离目标最近的军镇，没有就都城
    private static City Staging(Realm attacker, Realm target)
    {
        City best = null;
        float bestDistance = float.MaxValue;
        CityPopulationSystem.ArmyDoctrine doctrine = CityPopulationSystem.DoctrineOf(attacker);
        foreach (Realm side in new[] { attacker }.Concat(Active.TryGetValue(attacker.Key, out List<Realm> members) ? members : new List<Realm>()))
        {
            if (!Alive(side) || side.Cities == null) continue;
            foreach (City city in side.Cities)
            {
                if (city?.Record == null || city.IsGone() || CityPopulationSystem.PostOf(city, doctrine) == CityPopulationSystem.ArmyPost.None) continue;
                float distance = WarScopeSystem.DistanceTo(city, target);
                if (distance >= bestDistance) continue;
                best = city;
                bestDistance = distance;
            }
        }
        return best ?? attacker.Capital;
    }

    private static void Clear(Realm kingdom)
    {
        var data = kingdom.GetOrCreate();
        data.muster_target_id = -1L;
        data.muster_since = -1d;
        data.muster_wide = false;
        Active.Remove(kingdom.Key);
        After.Remove(kingdom.Key);
        RebuildFollowers();
    }

    // 能集结到前线的兵：定策的国与随同成员动员范围里的正规军
    private static float Host(Realm kingdom, List<Realm> followers)
    {
        float total = 0f;
        foreach (Realm side in new[] { kingdom }.Concat(followers))
        {
            if (!Alive(side)) continue;
            foreach (CorpsData corps in CorpsSystem.Of(side))
                if (!corps.militia && corps.order_id < 0 && WarScopeSystem.InScope(CorpsSystem.Home(corps))) total += Mathf.Max(0f, corps.strength);
        }
        return total;
    }

    // 对方举国之兵(连同它的宗主中央)
    private static float Strength(Realm target)
    {
        float total = 0f;
        foreach (Realm side in new[] { target, FrontSystem.ModRealm(target) }.Distinct())
        {
            if (!Alive(side)) continue;
            foreach (CorpsData corps in CorpsSystem.Of(side))
                if (!corps.militia) total += Mathf.Max(0f, corps.strength);
        }
        return total;
    }

    // 每月(各国月结，征兵之前)
    public static void MonthTick(Realm kingdom)
    {
        if (!Alive(kingdom)) return;
        var data = kingdom.GetOrCreate();
        if (data.muster_target_id < 0)
        {
            After.Remove(kingdom.Key);
            if (Active.Remove(kingdom.Key)) RebuildFollowers();
            return;
        }
        After.TryGetValue(kingdom.Key, out Action<War> after);
        bool custom = data.muster_custom;
        Realm target = EmpireWorld.Current.RealmByKey(data.muster_target_id);
        var type = (EmpireWarType)data.muster_war_type;
        var goal = (WarGoal)Math.Max(0, data.muster_goal);
        string name = kingdom.GetKingdomName(), targetName = target?.GetKingdomName() ?? "";
        // 目标没了、已经打起来了、和约或盟约不许打、自己已经顾不上：作罢
        if (!Alive(target) || kingdom.IsAtWarWith(target) || !StillAllowed(kingdom, target, (Gate)data.muster_gate) ||
            WarSituation.Overstretched(kingdom) || CorpsSystem.Unpaid(kingdom))
        {
            if (Alive(target) && !kingdom.IsAtWarWith(target))
                FrontSystem.Log(kingdom, string.Format(LM.Get("war_muster_called_off"), name, targetName));
            Clear(kingdom);
            return;
        }
        if (!CorpsSystem.Enabled)
        {
            Clear(kingdom);
            Start(kingdom, target, type, goal, data.muster_goal_locked, data.muster_announce, after, custom);
            return;
        }
        List<Realm> followers = Active[kingdom.Key] = Followers(kingdom, target);
        RebuildFollowers();
        int months = data.muster_since < 0d || GameClock.Now < data.muster_since ? 0 : GameClock.MonthsSince(data.muster_since);
        float host = Host(kingdom, followers), theirs = Strength(target);
        bool ready = months >= 1 && WarReadinessSystem.Ready(new[] { kingdom }.Concat(followers), FilledShare);
        // 集结途中被别国打上门(已经在打仗，陈不了兵了)：不再等，当月照仓促出师的规矩办
        bool embattled = months >= 1 && kingdom.HasEnemies();
        if (!ready && !embattled && months < MaxWaitMonths)
        {
            // 就近的兵不够看：范围翻倍、京师的军也上
            if (!data.muster_wide && months >= WideAfterMonths && host < theirs * WideEdge)
            {
                data.muster_wide = true;
                FrontSystem.Log(kingdom, string.Format(LM.Get("war_muster_wider"), name, targetName));
            }
            return;
        }
        Clear(kingdom);
        // 知难而退：到得了前线的兵连对方一半都不到
        if (!ready && host < theirs * AbortEdge)
        {
            FrontSystem.Log(kingdom, string.Format(LM.Get("war_muster_abandoned"), name, targetName));
            LogService.LogInfo($"[EmpireCraft][集结] {name} 伐 {targetName} 作罢：可集结 {host:0} 对 {theirs:0}");
            return;
        }
        if (ready && !data.muster_no_deter && Deterred(kingdom, target, host, theirs)) return;
        string text = string.Format(LM.Get(ready ? "war_ready_massed" : "war_ready_rushed"), name, targetName);
        FrontSystem.Log(kingdom, text);
        if (host >= GrandHost)
            TranslateHelper.LogEventMessage(string.Format(LM.Get("war_muster_grand"), name, Mathf.RoundToInt(host / 10000f), targetName), kingdom);
        War war = Start(kingdom, target, type, goal, data.muster_goal_locked, data.muster_announce, after, custom);
        LogService.LogInfo($"[EmpireCraft][集结] {name} 向 {targetName} {(war == null ? "开战被拦下" : "开战")}：集结 {host:0} 对 {theirs:0}，等了 {months} 月{(ready ? "" : "(仓促)")}{(custom && after == null ? "(读档后善后已失)" : "")}");
    }

    private static bool StillAllowed(Realm kingdom, Realm target, Gate gate) => gate switch
    {
        Gate.Law => !DiplomacyLaws.WarBlocked,
        Gate.OwnTributary => WarGate.CanDeclare(kingdom, target, ownTributary: true),
        _ => WarGate.CanDeclare(kingdom, target)
    };

    // 不战而屈人之兵：大军压境，三城以内的小国称臣(附庸或朝贡)
    private static bool Deterred(Realm kingdom, Realm target, float host, float theirs)
    {
        if (DiplomacyLaws.VassalBlocked || host < Mathf.Max(1f, theirs) * DeterEdge || target.IsEmpire() || target.IsInEmpire() ||
            (target.Cities?.Count ?? 0) > DeterMaxCities || FeudalVassalService.GetOverlord(target) != null ||
            RulerTraitSystem.FounderShield(target) || target.HasEnemies() || EcRandom.value >= DeterChance) return false;
        if (!SmallStateSubmissionSystem.Submit(kingdom, target)) return false;
        // 乞和纳质：把储君送到上国都城为质(见 HostageSystem)
        HostageSystem.Send(kingdom, target);
        FrontSystem.Log(kingdom, string.Format(LM.Get("war_muster_deterred"), target.GetKingdomName(), kingdom.GetKingdomName()));
        LogService.LogInfo($"[EmpireCraft][集结] {target.GetKingdomName()} 闻 {kingdom.GetKingdomName()} 大军压境称臣：{host:0} 对 {theirs:0}");
        return true;
    }
}
}
