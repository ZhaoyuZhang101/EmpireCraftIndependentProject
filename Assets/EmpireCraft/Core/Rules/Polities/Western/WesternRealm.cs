// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Polities/Western/WesternRealm.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Time = EmpireCraft.Core.FrameClock;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 西方的版图靠血缘合、靠宣称争(用户 2026-12-10："西方太容易统一""统一尽量按血缘来")。
// 查存档(盛唐世界 482 年)：西方 119 城七成三归两个封建帝国，近五十年易主六十一城，四十四座是天下统一战争打下的，
// 余下多是"实力两倍就开战、三城以内整国吞并"的寻常战争；靠联姻、入继合起来的一起也没有。问答定下：
//   · 西方不打天下统一战争：行封建制的(帝国按核心)不问鼎、不收拾残局，打着的统一中辍(见 UnificationSystem)；
//   · 开战要宣称：血亲宣称(RoyalMarriageSystem.HasClaim)、法理宣称(WarGoalSystem.Claimed)、异教之国三者有一，
//     没有宣称、实力再强也不开战；有血亲宣称的打继承之战(攻下都城兼领王位成共主)，有法理宣称的只收那一块法理里的城，
//     异教之国割接壤的一两座城；不再整国吞并、不再逼为附庸(见 WarGoalSystem.Decide、WarObjective.SetReclaim、WarSettlement.AutoClaim)；
//   · 恶名与反霸同盟：攻占别国的城记恶名，每年衰减；恶名到 CoalitionInfamy，够得着它的西方诸国结成反霸同盟——
//     它打同盟里的一国，其余出兵相援；它要向同盟里的国开战，实力得压过整个同盟；帝国议会对恶名重的皇帝开战多投反对；
//     恶名降到 DissolveInfamy 以下同盟散去；
//   · 共主日久合并：同奉一君满两代(或五十年)、同文化、接壤的几国，不必先行中央集权也能统合成一国
//     (见 EmpireCraftPlotsAddition.CanCombineKingdoms)；
//   · 共主因继承再分：文化不同的小邦，每逢共主更替有三分之一不奉新君、另立本国宗亲(见 EmpireCraftKingdomBehCheckHeir.ForeignRealm)；
//   · 女儿可继承(封建制本来就许)：议婚时西方王室更看重女储君、女王，好让子女兼承两国(见 RoyalMarriageSystem)。
// 2026-12-12 群友"西边大统一"，用户"法理要和血缘强绑定，通过联姻和血缘获得法理宣称去开战，偶尔会有雄主强行打一通
// 但也仅限一代人"，问答定下三条：
//   · 宣称只认血缘：握着法理都城、占了过半、在本帝国法理里都不再算宣称。对一座城有宣称只有两条路——本国君主与那座城的
//     主人(或它的宗主)之君是血亲(联姻生下的后代，见 RoyalMarriageSystem.HasClaim)，或那是失掉不满 ClaimYears 年的旧领地
//     (见 WesternTitles)。WarGoalSystem.Claimed 对西方之国改走 Claimed；
//   · 西方君主国都管：以前只管行封建制的，改了集权就放开、照常打统一战争。现在西方文化(制度线 Roma)的国只要还是
//     君主制都按这套；共和与近代之国不讲血缘，但也不问鼎天下(NoHegemony)；
//   · 雄主：十位君主里出一位(按人定，资质庸弱昏聩荒淫的、幼主不算)，在位时没有宣称也能开战、照常吞并割地；
//     他硬打下来的城记在城上(west_force_*)，他一死，这些城旧主还在的复归旧主，不在的各自复国(YearlyConquests)。
public static class WesternRealm
{
    // 攻占一座城记的恶名；收回本方法理的城减半
    public const float InfamyPerCity = 10f, ClaimedInfamyShare = 0.5f;
    // 恶名每年留下的份额(七年左右减半)
    public const float InfamyKeep = 0.9f;
    // 恶名到多少结成反霸同盟、降到多少散去；至少几国才结得成
    public const float CoalitionInfamy = 30f, DissolveInfamy = 12f;
    public const int CoalitionMinMembers = 2;
    // 开战要实力不弱于对方几成(有宣称时)
    public const float ClaimStrength = 0.8f;
    // 共主满几位君主、或多少年算日久
    public const int MatureReigns = 2, MatureYears = 50;
    // 文化不同的小邦每逢共主更替不奉新君的几率(按 1/RejectOneIn)
    public const int RejectOneIn = 3;

    private static int _months;
    private static readonly HashSet<long> JoinedWars = new();
    private static readonly HashSet<(long kingdom, long ruler)> RejectLogged = new();

    public static void ResetWorldState()
    {
        _months = 0;
        HuaxiaClaims.ClearCache();
        _conquerorEndedAt = -1d;
        _conquerorSeated = false;
        JoinedWars.Clear();
        ClaimOpinionCache.Clear();
        RejectLogged.Clear();
    }

    // 一家之主：附庸往上算到宗主，帝国成员算到帝国核心
    private static Realm Top(Realm kingdom) => EmpireCoreControl.Sovereign(kingdom) ?? kingdom;
    public static Realm TopOf(Realm kingdom) => Top(kingdom);

    // 血亲宣称：本家之君与那国(或它的宗主)之君是血亲
    public static bool BloodClaim(Realm top, Realm owner)
    {
        if (!Alive(top) || !Alive(owner)) return false;
        if (RoyalMarriageSystem.HasClaim(top, owner)) return true;
        Realm lord = Top(owner);
        return lord != null && lord != owner && lord != top && RoyalMarriageSystem.HasClaim(top, lord);
    }

    private static bool Alive(Realm kingdom) => kingdom?.Record != null && !kingdom.IsGone() && !kingdom.IsWild;

    // 雄主：整个西方同时至多一位(用户 2026-12-12 "偶尔出现一个雄主就好了")。上一位身后要隔 ConquerorGapYears 年，
    // 之后每年 1/ConquerorChanceOneIn 的机会从够格的君主(ConquerorOneIn 位里一位，或开国雄主)里出一位，见 YearlyConquerorSeat；
    // 开战要实力不弱于对方
    public const int ConquerorOneIn = 10, ConquerorGapYears = 60, ConquerorChanceOneIn = 8;
    // 上一位雄主何时身后(国亡了记不到国上时用)
    private static double _conquerorEndedAt = -1d;
    // 上回年结时有没有雄主在位(他的国亡了、被并了，城上国上都记不到，靠它知道这一席刚空出来)
    private static bool _conquerorSeated;
    public const float ConquerorStrength = 1f;

    // 适用西方规矩：本国(帝国按核心、附庸按宗主)行封建制，或是西方文化的君主国(集权了也照旧按血缘)
    public static bool Applies(Realm kingdom)
    {
        if (!Alive(kingdom)) return false;
        Realm top = Top(kingdom);
        RegimeType? type = top?.GetRegime()?.type;
        if (type == null) return false;
        if (type == RegimeType.Feudalism) return true;
        return RegimeManager.IsMonarchy(type) && !RepublicSystem.IsRepublic(top.GetEmpire()) && RealmNamingSystem.IsWestern(top);
    }

    // 不问鼎天下、不打统一战争：守西方规矩的，加上西方文化的共和与近代之国
    public static bool NoHegemony(Realm kingdom)
    {
        if (!Alive(kingdom)) return false;
        return Applies(kingdom) || RealmNamingSystem.IsWestern(Top(kingdom));
    }

    // 君主按族谱身份认(落成、并回会换单位编号，族谱身份不变)；没有族谱身份的为 -1
    private static long RulerKey(Realm top)
    {
        PersonView ruler = top.RulerPerson();
        return ruler.Alive && ruler.Identity != null ? ruler.Identity.id : -1L;
    }

    // 雄主在位：守西方规矩的一家之主，眼下的君主就是点中的那位(见 YearlyConquerorSeat)
    public static bool Conqueror(Realm kingdom)
    {
        if (!Alive(kingdom)) return false;
        Realm top = Top(kingdom);
        if (top == null) return false;
        long seated = top.GetOrCreate().west_conqueror_ruler;
        return seated >= 0 && seated == RulerKey(top) && Applies(top);
    }

    // 够格当雄主的：开国雄主(志在一统，见 WarlordEraSystem.FounderDrive)，或十里挑一、资质不坏的那位
    private static bool ConquerorCandidate(Realm top)
    {
        if (!Alive(top) || Top(top) != top || !Applies(top)) return false;
        long key = RulerKey(top);
        if (key < 0) return false;
        if (RulerTraitSystem.FounderReigns(top)) return true;
        if (!IsConquerorKey(key)) return false;
        return RulerQualitySystem.Of(top.RulerPerson()) is RulerQualitySystem.Grade.Average or RulerQualitySystem.Grade.Wise;
    }

    // 守西方规矩、却不是雄主的开国之君不兴"志在一统"之兵(WarlordEraSystem.FounderDrive 用)
    public static bool HoldsFounderBack(Realm kingdom) => Alive(kingdom) && Applies(kingdom) && !Conqueror(kingdom);

    // 每年：雄主一席。在位的那位换了君、身故、不再守西方规矩就空出来；空着且离上一位身后满 ConquerorGapYears 年，
    // 每年 1/ConquerorChanceOneIn 的机会从够格的里出一位(开国雄主在先，其次城多的)
    private static void YearlyConquerorSeat()
    {
        double now = GameClock.Now;
        bool seated = false;
        double ended = _conquerorEndedAt;
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms)
        {
            if (!Alive(kingdom)) continue;
            var data = kingdom.GetOrCreate();
            if (data.west_conqueror_ruler >= 0)
            {
                // 同时只留一位：旧档或并国后多出来的也撤
                if (!seated && Conqueror(kingdom)) seated = true;
                else
                {
                    data.west_conqueror_ruler = -1L;
                    data.west_conqueror_ended = now;
                }
            }
            if (data.west_conqueror_ended > ended) ended = data.west_conqueror_ended;
        }
        // 上回还在位、这回连国都找不到了(亡国、被并)：也从现在起算间隔
        if (!seated && _conquerorSeated) ended = now;
        _conquerorSeated = seated;
        _conquerorEndedAt = ended;
        if (seated) return;
        if (ended >= 0d && GameClock.YearsSince(ended) < ConquerorGapYears) return;
        if (EcRandom.Range(0, ConquerorChanceOneIn) != 0) return;
        Realm chosen = EmpireWorld.Current.LiveRealms.Where(ConquerorCandidate)
            .OrderByDescending(RulerTraitSystem.FounderReigns).ThenByDescending(kingdom => kingdom.CountCities()).FirstOrDefault();
        if (chosen == null) return;
        chosen.GetOrCreate().west_conqueror_ruler = RulerKey(chosen);
        _conquerorSeated = true;
        string text = string.Format(LM.Get("west_conqueror_rises"), chosen.GetKingdomName(), chosen.RulerPerson().Name);
        chosen.GetEmpire()?.RecordHistory(directContent: text, kingdomId: chosen.Key);
        TranslateHelper.LogEventMessage(text, chosen);
        LogService.LogInfo($"[EmpireCraft][西方] {chosen.GetKingdomName()} {chosen.RulerPerson().Name} 成为雄主");
    }

    private static bool IsConquerorKey(long key) =>
        (unchecked((ulong)key * 0x9E3779B97F4A7C15UL) >> 33) % ConquerorOneIn == 0UL;

    // 西方之国的宣称(WarGoalSystem.Claimed 对西方之国走这里)：cities 里不在本方手里、本方有宣称的城——
    // 失掉不满二十年的旧领地，或城的主人(或它的宗主)之君与本国君主是血亲
    internal static List<City> Claimed(Realm claimant, IEnumerable<City> cities)
    {
        var result = new List<City>();
        Realm realm = FrontSystem.ModRealm(claimant);
        if (cities == null || realm == null) return result;
        Realm top = Top(claimant);
        var kin = new Dictionary<Realm, bool>();
        foreach (City city in cities)
        {
            if (city?.Record == null || city.IsGone()) continue;
            Realm owner = city.Realm;
            if (owner != null && FrontSystem.ModRealm(owner) == realm) continue;
            // 立约弃了权的年限内一概不算(见 ClaimRenunciation)
            if (ClaimRenunciation.Binds(claimant, owner)) continue;
            // 宣称账本：手添的算，手否的连血亲、旧领地都不算(见 TitleClaims)
            KingdomTitle title = city.GetTitle();
            if (title != null && !title.IsGone())
            {
                if (TitleClaims.Has(title, realm))
                {
                    result.Add(city);
                    continue;
                }
                if (top != null && TitleClaims.IsDenied(title, top)) continue;
            }
            if (WesternTitles.CountyClaimedBy(city, realm))
            {
                result.Add(city);
                continue;
            }
            if (!Alive(owner) || top == null) continue;
            if (!kin.TryGetValue(owner, out bool blood)) kin[owner] = blood = BloodClaim(top, owner);
            if (blood) result.Add(city);
        }
        return result;
    }

    #region 一代只取一块王国法理

    // 西方之国的君主在位期间只从别家手里取一块王国级法理：打下头一座城就定下是哪一块(KingdomExtraData.west_take_*)，
    // 此后这位君主开战挑目标、定收复之地、战后要价都只认这一块，换了君主重新算。
    // 不在此限：失掉不满二十年的旧领地、手添的宣称(见 TitleClaims)、不属哪块王国法理的城、雄主在位(TakeOnceBindsConqueror)。
    // 血亲继承(扶立兼领、外家入继)不是打下来的，不算。
    public const bool TakeOnceBindsConqueror = false;

    // 这位君主已经取过的那块王国法理(没取过为 -1)
    public static long TakenTitle(Realm kingdom)
    {
        Realm top = Alive(kingdom) ? Top(kingdom) : null;
        if (top == null) return -1L;
        var data = top.GetOrCreate();
        return data.west_take_title >= 0 && data.west_take_ruler == RulerKey(top) ? data.west_take_title : -1L;
    }

    // 这座城眼下还取不取得(只管西方之国；别的国一律放行)
    public static bool MayTake(Realm kingdom, City city)
    {
        if (city?.Record == null || !Alive(kingdom) || !Applies(kingdom)) return true;
        long taken = TakenTitle(kingdom);
        if (taken < 0) return true;
        if (!TakeOnceBindsConqueror && Conqueror(kingdom)) return true;
        KingdomTitle title = city.GetTitle();
        if (title == null || title.IsGone() || title.Key == taken) return true;
        Realm realm = FrontSystem.ModRealm(kingdom);
        return realm != null && (TitleClaims.Has(title, realm) || WesternTitles.CountyClaimedBy(city, realm));
    }

    // 整国收进来(君主兼领附庸、吞并附庸、议和纳土归附)也算取：这位君主已取过别的法理就不许，许了记在对方都城那块法理上。
    // 以前只管打下城：查理曼剧本里法兰克四十来年靠兼领附庸、议和纳土，从 23% 涨到 34%(用户 2026-12-13 截图"太容易大一统")
    public static bool MayTakeRealm(Realm taker, Realm subject)
    {
        if (!Alive(taker) || !Alive(subject) || !Applies(taker)) return true;
        if (!TakeOnceBindsConqueror && Conqueror(taker)) return true;
        long taken = TakenTitle(taker);
        return taken < 0 || subject.Capital != null && subject.Capital.GetTitle()?.Key == taken &&
            subject.Cities.All(city => city.GetTitle() == null || city.GetTitle().Key == taken);
    }

    public static void NoteRealmTaken(Realm taker, Realm subject, City formerCapital)
    {
        if (!Alive(taker) || !Applies(taker) || formerCapital?.Record == null) return;
        NoteTaken(Top(taker), formerCapital);
    }

    // 本方有宣称、眼下也取得的城
    public static List<City> Takeable(Realm claimant, IEnumerable<City> cities)
    {
        List<City> claimed = WarGoalSystem.Claimed(claimant, cities);
        if (TakenTitle(claimant) >= 0) claimed.RemoveAll(city => !MayTake(claimant, city));
        return claimed;
    }

    // 打下一座城时记账(OnConquered)：这位君主头一回取别家王国法理里的城，定下是这一块
    private static void NoteTaken(Realm taker, City city)
    {
        KingdomTitle title = city.GetTitle();
        if (title == null || title.IsGone() || TakenTitle(taker) >= 0) return;
        long ruler = RulerKey(taker);
        if (ruler < 0) return;
        Realm realm = FrontSystem.ModRealm(taker);
        // 收回旧领地不算取
        if (realm != null && WesternTitles.CountyClaimedBy(city, realm)) return;
        var data = taker.GetOrCreate();
        data.west_take_ruler = ruler;
        data.west_take_title = title.Key;
        ClearOpinionCache();
        LogService.LogInfo($"[EmpireCraft][西方] {taker.GetKingdomName()} {taker.RulerPerson().Name} 本代取 {title.data?.name}(自 {city.Realm?.GetKingdomName()})");
    }

    #endregion

    #region 宣称与开战

    // 法理宣称：对方手里有本方宣称、眼下也取得的城(西方的宣称只认血缘与旧领地，见 Claimed；一代只取一块，见 MayTake)
    public static bool HasDeJureClaim(Realm attacker, Realm target) =>
        Alive(attacker) && Alive(target) && Takeable(attacker, target.Cities).Count > 0;

    // 异教之国
    public static bool Infidel(Realm attacker, Realm target) =>
        attacker.HasReligion() && target.HasReligion() && attacker.Religion != target.Religion;

    // 开战的由头：血亲宣称、法理宣称、异教，三者有一
    public static bool HasCasusBelli(Realm attacker, Realm target) =>
        RoyalMarriageSystem.HasClaim(attacker, target) || HasDeJureClaim(attacker, target) || Infidel(attacker, target);

    // 西方之国能不能向对方开战(FeudalVassalService.CanDeclareExternalWar 与原版挑目标都经这里)：
    // 要有由头、实力不弱于对方八成；对方在针对本国的反霸同盟里，实力还得压过整个同盟
    public static bool MayDeclare(Realm attacker, Realm target, double ours, double theirs)
    {
        if (!HasCasusBelli(attacker, target))
        {
            // 雄主在位：没有由头也打，但实力不能弱于对方
            if (!Conqueror(attacker) || ours < theirs * ConquerorStrength) return false;
            // 雄主也受一代一块之限时：对方手里得有那一块里的城
            if (TakeOnceBindsConqueror && TakenTitle(attacker) >= 0 && !target.Cities.Any(city => MayTake(attacker, city))) return false;
        }
        else if (ours < theirs * ClaimStrength) return false;
        if (InCoalitionAgainst(target, attacker) && ours <= CoalitionPower(attacker)) return false;
        return true;
    }

    public static bool MayDeclare(Realm attacker, Realm target) =>
        MayDeclare(attacker, target, FeudalVassalService.GetWarPower(attacker, false), FeudalVassalService.GetWarPower(target, true));

    // 西方攻方的战争目标(统一战争、圣战改宗另算，见 WarGoalSystem.Decide)：
    // 法理宣称 → 收复(只收一块法理，见 WarObjective.SetReclaim)；血亲宣称 → 扶立(能兼领就升为继承之战)；
    // 异教之国、兵力够 → 割接壤的一两座城；别的只求赔款
    public static WarGoal GoalFor(Realm attacker, Realm defender, float strength, bool claimed)
    {
        // 血亲宣称在先(宣称的城里也含血亲之国的城，够格打继承之战的不降成只收一块)
        if (!defender.IsEmpire() && RoyalMarriageSystem.HasClaim(attacker, defender) && strength >= ClaimStrength) return WarGoal.扶立;
        if (claimed) return WarGoal.收复;
        if (Infidel(attacker, defender) && strength >= ClaimStrength) return WarGoal.割地;
        return WarGoal.赔款;
    }

    #endregion

    #region 恶名与反霸同盟

    public static float Infamy(Realm kingdom)
    {
        Realm top = Alive(kingdom) ? Top(kingdom) : null;
        return top == null ? 0f : top.GetOrCreate().west_infamy;
    }

    // 城易主之前调(AdministrativeControlSystem.MarkConquered)：西方之国从别家手里打下一座城，记恶名
    public static void OnConquered(City city, Realm receiver)
    {
        if (city?.Record == null || !Alive(receiver) || !Applies(receiver)) return;
        Realm from = city.Realm;
        if (!Alive(from)) return;
        Realm taker = Top(receiver), loser = Top(from);
        if (taker == null || taker == loser) return;
        // 平叛收回的不算
        if (taker.GetEmpire() is Empire empire && from.HasRebelledAgainst(empire)) return;
        float add = InfamyPerCity;
        bool claimed = WarGoalSystem.Claimed(taker, new[] { city }).Count > 0;
        if (claimed) add *= ClaimedInfamyShare;
        taker.GetOrCreate().west_infamy += add;
        NoteTaken(taker, city);
        // 雄主没有宣称硬打下来的城：记下是哪位君主、从谁手里打的，他身后要还(见 YearlyConquests)
        var mark = city.GetOrCreate();
        if (!claimed && Conqueror(taker))
        {
            mark.west_force_by = taker.Key;
            mark.west_force_ruler = RulerKey(taker);
            mark.west_force_from = from.Key;
        }
        else ClearForce(mark);
    }

    private static void ClearForce(CityExtension.CityExtraData mark)
    {
        mark.west_force_by = mark.west_force_ruler = mark.west_force_from = -1L;
    }

    // 没有宣称、凭雄主硬打的仗(战争目标、战后要价照常算，不限于宣称之地)
    public static bool ByForce(Realm attacker, Realm defender) =>
        Conqueror(attacker) && Alive(defender) && !RoyalMarriageSystem.HasClaim(Top(attacker), defender) &&
        Claimed(attacker, defender.Cities).Count == 0;

    // 每年：雄主身后，他没有宣称硬打下来的城旧主还在的复归旧主，不在的(连成片的一起)各自复国；
    // 城已不在他那一家手里的销记
    private static void YearlyConquests()
    {
        Dictionary<Realm, List<City>> due = null;
        foreach (City city in EmpireWorld.Current.Cities)
        {
            if (city?.Record == null || city.IsGone()) continue;
            var mark = city.GetOrCreate();
            if (mark.west_force_by < 0) continue;
            Realm taker = EmpireWorld.Current.RealmByKey(mark.west_force_by);
            if (!Alive(taker) || !Alive(city.Realm) || Top(city.Realm) != taker)
            {
                ClearForce(mark);
                continue;
            }
            if (RulerKey(taker) == mark.west_force_ruler) continue;
            due ??= new Dictionary<Realm, List<City>>();
            if (!due.TryGetValue(taker, out List<City> list)) due[taker] = list = new List<City>();
            list.Add(city);
        }
        if (due == null) return;
        foreach (var pair in due)
        {
            Realm taker = pair.Key;
            int returned = 0, restored = 0;
            var orphans = new List<City>();
            foreach (City city in pair.Value)
            {
                var mark = city.GetOrCreate();
                Realm former = EmpireWorld.Current.RealmByKey(mark.west_force_from);
                ClearForce(mark);
                if (city.Realm?.Capital == city) continue;
                if (Alive(former) && Top(former) != taker && FrontSystem.ModRealm(former) != FrontSystem.ModRealm(taker))
                {
                    city.JoinRealm(former);
                    if (city.Realm == former) returned++;
                }
                else orphans.Add(city);
            }
            // 旧主不在了的：挨着的连成一片，由当地首领复国
            var seen = new HashSet<City>();
            foreach (City seed in orphans)
            {
                if (!seen.Add(seed) || seed.IsGone() || !Alive(seed.Realm) || Top(seed.Realm) != taker) continue;
                var cluster = new List<City> { seed };
                for (int i = 0; i < cluster.Count; i++)
                    foreach (City next in (IEnumerable<City>)cluster[i].NeighbourCities ?? Array.Empty<City>())
                        if (next != null && orphans.Contains(next) && next.Realm == seed.Realm && seen.Add(next)) cluster.Add(next);
                if (AdministrativeControlSystem.ReleaseToLocal(seed.Realm, cluster, _ => "restore", out _) != null) restored += cluster.Count;
            }
            if (returned + restored == 0) continue;
            string text = string.Format(LM.Get("west_conqueror_died"), taker.GetKingdomName(), returned, restored);
            TranslateHelper.LogEventMessage(text, taker);
            EventRecorder.Record(taker, text);
            LogService.LogInfo($"[EmpireCraft][西方] {taker.GetKingdomName()} 雄主身后，强取之地 {returned} 城复归旧主、{restored} 城复国");
        }
    }

    // target 在针对 aggressor 的反霸同盟里
    public static bool InCoalitionAgainst(Realm target, Realm aggressor)
    {
        if (!Alive(target) || !Alive(aggressor)) return false;
        Realm top = Top(target), foe = Top(aggressor);
        return top != null && foe != null && top.GetOrCreate().west_coalition_against == foe.Key;
    }

    public static List<Realm> CoalitionAgainst(Realm aggressor)
    {
        Realm foe = Alive(aggressor) ? Top(aggressor) : null;
        if (foe == null) return new List<Realm>();
        return EmpireWorld.Current.LiveRealms.Where(kingdom => Alive(kingdom) && kingdom.GetOrCreate().west_coalition_against == foe.Key).ToList();
    }

    public static double CoalitionPower(Realm aggressor) =>
        CoalitionAgainst(aggressor).Sum(member => FeudalVassalService.GetWarPower(member, true));

    // 帝国议会对皇帝发起的仗多几分反对(见 HolyRomanSystem.Stance)：恶名越重越不肯，没有宣称的仗再减
    public static float DietReluctance(Realm core, Realm subject)
    {
        if (!Alive(core) || !Alive(subject) || !Applies(core)) return 0f;
        float score = Math.Min(0.6f, Infamy(core) / 80f);
        if (!HasCasusBelli(core, subject)) score += 0.3f;
        return score;
    }

    private static void YearlyInfamy()
    {
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms)
        {
            if (!Alive(kingdom)) continue;
            var data = kingdom.GetOrCreate();
            if (data.west_infamy > 0f)
            {
                data.west_infamy *= InfamyKeep;
                if (data.west_infamy < 0.5f) data.west_infamy = 0f;
            }
        }
        // 散去：针对的国没了、不再是一家之主，或恶名降下来了
        var targets = new Dictionary<long, List<Realm>>();
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms)
        {
            if (!Alive(kingdom)) continue;
            long against = kingdom.GetOrCreate().west_coalition_against;
            if (against < 0) continue;
            if (!targets.TryGetValue(against, out List<Realm> list)) targets[against] = list = new List<Realm>();
            list.Add(kingdom);
        }
        foreach (var pair in targets)
        {
            Realm foe = EmpireWorld.Current.RealmByKey(pair.Key);
            bool keep = Alive(foe) && Top(foe) == foe && foe.GetOrCreate().west_infamy >= DissolveInfamy;
            if (keep)
            {
                // 自己成了它的附庸、同一帝国的，退出
                foreach (Realm member in pair.Value.Where(member => Top(member) != member || member.IsInSameEmpire(foe)))
                    member.GetOrCreate().west_coalition_against = -1L;
                continue;
            }
            foreach (Realm member in pair.Value) member.GetOrCreate().west_coalition_against = -1L;
            if (Alive(foe))
            {
                string text = string.Format(LM.Get("west_coalition_dissolved"), foe.GetKingdomName());
                TranslateHelper.LogEventMessage(text, foe);
                LogService.LogInfo($"[EmpireCraft][西方] 针对 {foe.GetKingdomName()} 的反霸同盟散去(恶名 {foe.GetOrCreate().west_infamy:0})");
            }
        }
        // 结成：恶名到了的西方一家之主，够得着它、跟它没有姻亲同盟这类关系、还没入别的同盟的西方诸国结盟
        foreach (Realm foe in EmpireWorld.Current.LiveRealms.ToList())
        {
            if (!Alive(foe) || Top(foe) != foe || !Applies(foe) || foe.GetOrCreate().west_infamy < CoalitionInfamy) continue;
            List<Realm> existing = CoalitionAgainst(foe);
            List<Realm> joiners = EmpireWorld.Current.LiveRealms
                .Where(kingdom => Alive(kingdom) && kingdom != foe && Top(kingdom) == kingdom && Applies(kingdom) &&
                                  kingdom.GetOrCreate().west_coalition_against < 0 && !kingdom.IsInSameEmpire(foe) &&
                                  !WarGate.Forbidden(kingdom, foe) && WarReach.Reachable(kingdom, foe))
                .ToList();
            if (existing.Count + joiners.Count < CoalitionMinMembers || joiners.Count == 0) continue;
            foreach (Realm member in joiners)
            {
                member.GetOrCreate().west_coalition_against = foe.Key;
                member.GetOrCreate().west_coalition_since = GameClock.Now;
            }
            if (existing.Count == 0)
            {
                string names = string.Join("、", joiners.Take(3).Select(member => member.GetKingdomName()));
                string text = string.Format(LM.Get("west_coalition_formed"), names, joiners.Count, foe.GetKingdomName());
                TranslateHelper.LogEventMessage(text, foe);
            }
            LogService.LogInfo($"[EmpireCraft][西方] {foe.GetKingdomName()} 恶名 {foe.GetOrCreate().west_infamy:0}，" +
                               $"反霸同盟新加入 {joiners.Count} 国，共 {existing.Count + joiners.Count} 国");
        }
    }

    // 每月：受反霸同盟针对的国攻打同盟里的一国，其余出兵相援(每场仗只拉一回)
    private static void MonthlyCoalitionAid()
    {
        var byFoe = new Dictionary<long, List<Realm>>();
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms)
        {
            if (!Alive(kingdom)) continue;
            long against = kingdom.GetOrCreate().west_coalition_against;
            if (against < 0) continue;
            if (!byFoe.TryGetValue(against, out List<Realm> list)) byFoe[against] = list = new List<Realm>();
            list.Add(kingdom);
        }
        foreach (var pair in byFoe)
        {
            Realm foe = EmpireWorld.Current.RealmByKey(pair.Key);
            if (!Alive(foe)) continue;
            foreach (War war in foe.GetWars().ToList())
            {
                if (war?.Record == null || !war.Alive || war.HasEnded() || JoinedWars.Contains(war.Key)) continue;
                if (!war.IsAttacker(foe) || war.MainDefender == null || !pair.Value.Contains(Top(war.MainDefender))) continue;
                JoinedWars.Add(war.Key);
                int joined = 0;
                foreach (Realm member in pair.Value)
                {
                    if (war.HasRealm(member)) continue;
                    war.JoinDefenders(member);
                    if (war.HasRealm(member)) joined++;
                }
                if (joined == 0) continue;
                string text = string.Format(LM.Get("west_coalition_aid"), joined, war.MainDefender.GetKingdomName(), foe.GetKingdomName());
                TranslateHelper.LogEventMessage(text, war.MainDefender);
                LogService.LogInfo($"[EmpireCraft][西方] 反霸同盟 {joined} 国援助 {war.MainDefender.GetKingdomName()} 抗击 {foe.GetKingdomName()}「{war.Name}」");
            }
        }
    }

    #endregion

    #region 共主

    // 每年：同奉一君的几国记下从何时起、经历了几位共主
    private static void YearlyUnions()
    {
        double now = GameClock.Now;
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms)
        {
            if (!Alive(kingdom)) continue;
            var data = kingdom.GetOrCreate();
            PersonView ruler = kingdom.HasRulerPerson() ? kingdom.RulerPerson() : default;
            bool shared = ruler.Alive && !kingdom.IsEmpire() && PersonalUnionService.IsUnionRegime(kingdom) &&
                          PersonalUnionService.GetRealms(ruler).Count(realm => realm != kingdom && Alive(realm) &&
                                                                           PersonalUnionService.IsUnionRegime(realm) && !realm.IsEmpire()) > 0;
            if (!shared)
            {
                data.union_shared_since = -1d;
                data.union_shared_reigns = 0;
                data.union_shared_ruler = -1L;
                continue;
            }
            if (data.union_shared_since < 0d)
            {
                data.union_shared_since = now;
                data.union_shared_reigns = 1;
                data.union_shared_ruler = ruler.Id;
            }
            else if (data.union_shared_ruler != ruler.Id)
            {
                data.union_shared_reigns++;
                data.union_shared_ruler = ruler.Id;
            }
        }
    }

    // 共主日久：同奉一君满 MatureReigns 位或 MatureYears 年
    public static bool UnionMatured(Realm kingdom)
    {
        if (!Alive(kingdom)) return false;
        var data = kingdom.GetOrCreate();
        return data.union_shared_since >= 0d &&
               (data.union_shared_reigns >= MatureReigns || GameClock.YearsSince(data.union_shared_since) >= MatureYears);
    }

    // 统合封国(见 EmpireCraftPlotsAddition.CanCombineKingdoms)：没行中央集权的西方共主，几国都日久、同文化、彼此接壤才合得成一国
    public static bool UnionMayMerge(List<Realm> realms)
    {
        if (realms == null || realms.Count < 2 || realms.Any(realm => !Alive(realm) || !UnionMatured(realm) ||
                                                              realm.GetRegime()?.type != RegimeType.Feudalism)) return false;
        string culture = CultureService.GetRealmCulture(realms[0]);
        if (realms.Any(realm => CultureService.GetRealmCulture(realm) != culture)) return false;
        return realms.All(realm => realms.Any(other => other != realm && realm.IsNeighbourWith(other)));
    }

    // 共主因继承再分(见 EmpireCraftKingdomBehCheckHeir.ForeignRealm)：kingdom 要不要拒奉 realm 的君主为本国之君。
    // 两国都行封建、文化不同，kingdom 是较小的一国，按 (本国, 那位君主) 定下的三分之一拒奉——同一位君主每回问答案都一样
    public static bool UnionRejects(Realm kingdom, Realm realm)
    {
        if (!Alive(kingdom) || !Alive(realm) || kingdom == realm || kingdom.IsEmpire() || realm.IsEmpire()) return false;
        if (kingdom.GetRegime()?.type != RegimeType.Feudalism || realm.GetRegime()?.type != RegimeType.Feudalism) return false;
        if ((kingdom.Cities?.Count ?? 0) > (realm.Cities?.Count ?? 0)) return false;
        if (CultureService.GetRealmCulture(kingdom) == CultureService.GetRealmCulture(realm)) return false;
        PersonView ruler = realm.RulerPerson();
        if (!ruler.Exists) return false;
        ulong hash = unchecked((ulong)kingdom.Key * 2654435761UL ^ (ulong)ruler.Id * 40503UL);
        if (hash % RejectOneIn != 0UL) return false;
        if (RejectLogged.Count > 2000) RejectLogged.Clear();
        if (RejectLogged.Add((kingdom.Key, ruler.Id)))
            LogService.LogInfo($"[EmpireCraft][西方] {kingdom.GetKingdomName()} 不奉 {realm.GetKingdomName()} 之君 {ruler.Name} 为本国之君(文化不同)，另立本国宗亲");
        return true;
    }

    #endregion

    #region 身后分封

    // 每年：西方之国换了君主、先君是身故的，诸子分为封臣(用户 2026-12-12 "死后也会分封的，罗马系一直都很倾向于分封"，
    // 问答选"诸子分为封臣")。长子(即位的那位)承大位、都城和都城所在的那块法理；先君其余在世的儿子按长幼各得一块
    // 王国法理(本国直辖、不含都城的那几块，城多的在前)，立为世袭封臣留在国内；分出去的不过直辖的一半。
    // 兄弟叔侄之间是血亲，彼此有宣称(见 Claimed)，日后争位、绝嗣入继都从这里来。
    // 只管自成一家的；它底下的诸侯、附庸出缺另有分割继承(见 GraceEdictService、HolyRomanSystem.RollPartible)。
    // 2026-12-12 放宽(核心两局各约 170 次独立王国换君因不是帝国被跳过，够格的十几次里又大半因没有整块法理分不出)：
    //   · 独立王国也分：次子立国后做长兄的附庸(帝国形态的照旧作成员国)；
    //   · 有整块法理先分整块，没有就从都城以外的城里每子分一城(离都城远的在前)；直辖不足 MinPartitionCities 城的不分
    public const int MinPartitionCities = 3;
    private static void YearlySuccessions()
    {
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.ToList())
        {
            if (!Alive(kingdom)) continue;
            long key = RulerKey(kingdom);
            if (key < 0) continue;
            var data = kingdom.GetOrCreate();
            long before = data.west_ruler_key;
            if (before == key) continue;
            data.west_ruler_key = key;
            if (before <= 0 || Top(kingdom) != kingdom || !Applies(kingdom)) continue;
            try
            {
                Partition(kingdom, before, key);
            }
            catch (Exception exception)
            {
                LogService.LogWarning($"[EmpireCraft][西方] {kingdom.GetKingdomName()} 身后分封失败: {exception.Message}");
            }
        }
    }

    private static void Partition(Realm kingdom, long lateKey, long heirKey)
    {
        PersonalClanIdentity late = SpecificClanManager.getPerson(lateKey);
        // 先君还在世(退位、被废)的不分
        if (late == null || late.is_alive) return;
        Empire empire = kingdom.IsEmpire() ? kingdom.GetEmpire() : null;
        if (empire != null && (empire.IsGone() || empire.CoreKingdom != kingdom)) return;
        // 别人的成员国不在这里分
        if (empire == null && kingdom.GetEmpire() != null) return;
        if (kingdom.Capital == null || kingdom.Cities.Count < MinPartitionCities || SecessionGate.Forbids()) return;
        Regime regime = kingdom.GetRegime();
        if (regime == null) return;
        List<PersonalClanIdentity> sons = SpecificClanManager.getChildren(late).Select(item => item.Item2)
            .Where(son => son != null && son.id != heirKey && son.is_alive && son.CanHeir() &&
                          !KingdomRulers.IsRuler(PersonView.Of(son)) &&
                          (empire != null ? KinRoster.KingdomOf(son)?.GetEmpire() == empire : KinRoster.KingdomOf(son) == kingdom))
            .Distinct().OrderBy(son => son.rank).ToList();
        if (sons.Count == 0) return;
        if (Divide(kingdom, empire, late, sons, regime)) return;
        long seatTitle = kingdom.Capital.GetTitle()?.Key ?? -1L;
        // 先君在位时取来的那块王国法理(见 MayTake)先分出去：一代打下一块，身后封给次子
        var extra = kingdom.GetOrCreate();
        long lateTaken = extra.west_take_ruler == lateKey ? extra.west_take_title : -1L;
        List<List<City>> blocks = kingdom.Cities
            .Where(city => city?.Record != null && !city.IsGone() && city != kingdom.Capital && city.GetTitle() is { } title &&
                           !title.IsGone() && title.Key != seatTitle)
            .GroupBy(city => city.GetTitle().Key).Select(group => group.ToList())
            .OrderByDescending(block => block[0].GetTitle().Key == lateTaken)
            .ThenByDescending(block => block.Count).ToList();
        // 整块之外：都城以外的城一城一份，离都城远的在前
        var whole = new HashSet<City>(blocks.SelectMany(block => block));
        EcVector2 center = kingdom.Capital.Center;
        blocks.AddRange(kingdom.Cities
            .Where(city => city?.Record != null && !city.IsGone() && city != kingdom.Capital && !whole.Contains(city))
            .OrderByDescending(city => EcVector2.Distance(center, city.Center)).Select(city => new List<City> { city }));
        if (blocks.Count == 0) return;
        int total = kingdom.Cities.Count, given = 0;
        var granted = new List<string>();
        foreach (PersonalClanIdentity son in sons)
        {
            List<City> block = blocks.FirstOrDefault(item => (given + item.Count) * 2 <= total);
            if (block == null) break;
            blocks.Remove(block);
            City seat = block.FirstOrDefault(city => city.GetTitle()?.title_capital == city) ??
                        block.OrderByDescending(city => city.Zones?.Count ?? 0).First();
            PersonView lord = PersonView.Of(son);
            Realm fief = SecessionGate.Sanctioned(() => KingdomFounding.Found(seat, lord));
            if (fief == null || fief.IsGone() || seat.Realm != fief) continue;
            // 独立王国：次子做长兄的附庸；立不成(世界法则禁附庸等)就把城收回，不凭空多出独立之国
            if (empire == null && !FeudalVassalService.ForceBind(kingdom, fief))
            {
                seat.JoinRealm(kingdom);
                continue;
            }
            CityLeaders.CityOf(lord)?.RemoveLeader();
            foreach (City city in block)
                if (city != seat && city.Realm == kingdom) city.JoinRealm(fief);
            foreach (City city in block)
            {
                var mark = city.GetOrCreate();
                mark.conquered_at = -1d;
                mark.conquered_by = -1L;
                ClearForce(mark);
            }
            fief.SetRegimeType(regime.type);
            fief.LoadRegime();
            fief.GetRegime()?.SetLeaderSelectMethod(LeaderSelectMethod.Succession);
            fief.SetFiedTimestamp(GameClock.Now);
            fief.GetOrCreate().west_ruler_key = son.id;
            empire?.join(fief, true, true);
            given += block.Count;
            granted.Add($"{son.name}({fief.GetKingdomName()})");
        }
        if (granted.Count == 0) return;
        PersonView heir = kingdom.RulerPerson();
        string text = string.Format(LM.Get("west_partition_history"), late.name, heir.Name, string.Join("、", granted));
        empire?.RecordHistory(directContent: text, kingdomId: kingdom.Key);
        TranslateHelper.LogEventMessage(text, kingdom);
        LogService.LogInfo($"[EmpireCraft][西方] {kingdom.GetKingdomName()} {late.name} 身后分封：{string.Join("、", granted)}");
    }

    // 大国诸子分国(用户 2026-12-13 "西方分封的逻辑我完全没看出来"：封臣留在帝国里，图上颜色不变)：
    // 连诸侯在内握着 DivideTitles 块以上王国法理、DivideCities 城以上的，君主身故后按法理分成几份——长子留都城那一份和帝号，
    // 帝国只剩这一份；其余诸子各得一份、各自独立为君，那一份里的诸侯改做他的附庸。至多分 DivideShares 份；
    // 每份以一块有直辖城的法理起头(离都城、离别的份远的在前)，别的法理就近归份。兄弟是血亲，彼此有宣称，日后再争。
    public const int DivideTitles = 3, DivideCities = 6, DivideShares = 4;

    private static bool Divide(Realm kingdom, Empire empire, PersonalClanIdentity late, List<PersonalClanIdentity> sons, Regime regime)
    {
        List<Realm> members = empire?.kingdoms_list.Where(member => Alive(member) && member != kingdom && member.Capital != null).ToList()
                                ?? new List<Realm>();
        List<City> direct = kingdom.Cities.Where(city => city?.Record != null && !city.IsGone()).ToList();
        List<City> all = direct.Concat(members.SelectMany(member => member.Cities.Where(city => city?.Record != null && !city.IsGone()))).ToList();
        long TitleOf(City city) => city.GetTitle() is { } title && !title.IsGone() ? title.Key : -1L;
        long seatTitle = TitleOf(kingdom.Capital);
        Dictionary<long, EcVector2> centers = all.Where(city => TitleOf(city) >= 0).GroupBy(TitleOf).ToDictionary(group => group.Key,
            group => new EcVector2(group.Average(city => city.Center.x), group.Average(city => city.Center.y)));
        if (seatTitle < 0 || centers.Count < DivideTitles || all.Count < DivideCities) return false;
        // 起头的法理：有直辖城、不是都城那块
        List<long> open = direct.Where(city => city != kingdom.Capital).Select(TitleOf).Where(id => id >= 0 && id != seatTitle).Distinct().ToList();
        var seeds = new List<long> { seatTitle };
        int shares = Math.Min(DivideShares, sons.Count + 1);
        while (seeds.Count < shares && open.Count > 0)
        {
            long next = open.OrderByDescending(id => seeds.Min(seed => EcVector2.Distance(centers[id], centers[seed]))).First();
            open.Remove(next);
            seeds.Add(next);
        }
        if (seeds.Count < 2) return false;
        long ShareOf(City city)
        {
            long id = TitleOf(city);
            EcVector2 at = id >= 0 ? centers[id] : city.Center;
            return seeds.Contains(id) ? id : seeds.OrderBy(seed => EcVector2.Distance(at, centers[seed])).First();
        }
        var parts = new List<string>();
        // 直辖城大致均分：每份先拿起头法理一带的城，不够数就近补(别人起头的那块不动)
        int target = Math.Max(1, direct.Count / seeds.Count);
        var dealt = new HashSet<City>();
        for (int index = 1; index < seeds.Count; index++)
        {
            long share = seeds[index];
            PersonalClanIdentity son = sons[index - 1];
            List<City> block = direct.Where(city => city != kingdom.Capital && city.Realm == kingdom && !dealt.Contains(city) &&
                                                    ShareOf(city) == share).ToList();
            if (block.Count == 0) continue;
            if (block.Count < target)
                block.AddRange(direct.Where(city => city != kingdom.Capital && city.Realm == kingdom && !dealt.Contains(city) &&
                                                    !block.Contains(city) && !seeds.Skip(1).Contains(TitleOf(city)))
                    .OrderBy(city => EcVector2.Distance(city.Center, centers[share])).Take(target - block.Count).ToList());
            dealt.UnionWith(block);
            City seat = block.FirstOrDefault(city => city.GetTitle()?.title_capital == city) ??
                        block.OrderByDescending(city => city.Zones?.Count ?? 0).First();
            PersonView lord = PersonView.Of(son);
            Realm realm = SecessionGate.Sanctioned(() => KingdomFounding.Found(seat, lord));
            if (realm == null || realm.IsGone() || seat.Realm != realm) continue;
            CityLeaders.CityOf(lord)?.RemoveLeader();
            foreach (City city in block)
                if (city != seat && city.Realm == kingdom) city.JoinRealm(realm);
            foreach (City city in block)
            {
                var mark = city.GetOrCreate();
                mark.conquered_at = -1d;
                mark.conquered_by = -1L;
                ClearForce(mark);
            }
            realm.SetRegimeType(regime.type);
            realm.LoadRegime();
            realm.GetRegime()?.SetLeaderSelectMethod(LeaderSelectMethod.Succession);
            realm.SetFiedTimestamp(GameClock.Now);
            realm.GetOrCreate().west_ruler_key = son.id;
            // 这一份里的诸侯跟着走，改做他的附庸；绑不上的就此自立
            int followers = 0;
            foreach (Realm member in members.Where(member => Alive(member) && member.GetEmpire() == empire && ShareOf(member.Capital) == share).ToList())
            {
                empire.leave(member, true, false);
                if (member.GetEmpire() == empire) continue;
                SecessionGate.Sanctioned(() => FeudalVassalService.ForceBind(realm, member));
                followers++;
            }
            parts.Add($"{son.name}({realm.GetKingdomName()}，{block.Count}城{(followers > 0 ? $"、诸侯{followers}" : "")})");
        }
        if (parts.Count == 0) return false;
        PersonView heir = kingdom.RulerPerson();
        string text = string.Format(LM.Get("west_division_history"), late.name, parts.Count + 1, heir.Name,
            string.Join("、", parts.Select(part => part.Substring(0, part.IndexOf('(')))));
        empire?.RecordHistory(directContent: text, kingdomId: kingdom.Key);
        TranslateHelper.LogMajor(text, kingdom);
        LogService.LogInfo($"[EmpireCraft][西方] {kingdom.GetKingdomName()} {late.name} 身后分国：{string.Join("；", parts)}");
        return true;
    }

    #endregion

    #region 好感

    // 血亲之国(见 EmpireCraftOpinionAddition)：两国之君是血亲，彼此亲近；一方是另一方之君的宣称对象照样算亲
    public const int KinOpinion = 25, ClaimOpinion = -30;

    public static int KinOpinionOf(Realm main, Realm target)
    {
        if (!Alive(main) || !Alive(target) || main == target || !RoyalMarriageSystem.Applies(main) || !RoyalMarriageSystem.Applies(target)) return 0;
        return RoyalMarriageSystem.HasClaim(main, target) ? KinOpinion : 0;
    }

    // 被宣称：对方(守西方规矩的)对本国手里的地有宣称，本国提防它
    public static int ClaimOpinionOf(Realm main, Realm target)
    {
        if (!Alive(main) || !Alive(target) || main == target || main.IsInSameEmpire(target)) return 0;
        if (!Applies(target)) return 0;
        // 好感逐对国家反复算：同一对半分钟内用上次的结果
        var key = (main.Key, target.Key);
        float now = Time.unscaledTime;
        if (ClaimOpinionCache.TryGetValue(key, out var cached) && now - cached.at < 30f && now >= cached.at) return cached.value;
        if (ClaimOpinionCache.Count > 4000) ClaimOpinionCache.Clear();
        int value = Claimed(target, main.Cities).Count > 0 ? ClaimOpinion : 0;
        ClaimOpinionCache[key] = (value, now);
        return value;
    }

    private static readonly Dictionary<(long, long), (int value, float at)> ClaimOpinionCache = new();
    public static void ClearOpinionCache() => ClaimOpinionCache.Clear();

    #endregion

    // RoyalHouseSystem 每月调
    public static void Monthly()
    {
        if (EmpireWorld.Current?.LiveRealms == null) return;
        using var timing = FrameProfiler.Measure("西方·反霸与共主");
        try
        {
            MonthlyCoalitionAid();
            HuaxiaClaims.ClearCache();
            if (++_months % 12 != 0) return;
            YearlyInfamy();
            YearlyUnions();
            YearlyConquerorSeat();
            YearlyConquests();
            YearlySuccessions();
            TitleClaims.Prune();
            WesternTitles.Yearly();
            HuaxiaClaims.Yearly();
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft][西方] 月结失败: {exception.Message}");
        }
    }
}
}
