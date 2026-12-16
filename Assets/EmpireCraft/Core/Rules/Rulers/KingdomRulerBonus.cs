// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Rulers/KingdomRulerBonus.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Runtime.CompilerServices;
#if !EC_SERVER
#endif

namespace EmpireCraft.Core
{

// 按君主这个人算的东西(2026-12-02 朝堂人物纯数据化第 7 期第 5 步，见 Docs/virtual-people-phase7-2026-12-01.md「7.5」)：
// 君主改纯数据的国(KingdomRulers.DataMode)里原版 Realm.king 留空，君主是国官职上的纯数据人，原版按君主实体算的几样就都落了空。
// 这里按君主这个人(kingdom.RulerPerson)照原样补上(用户 2026-12-02 定"照原样按人补，各国忠诚和外交大体不变")：
//   · 城数上限里君主的那份(Realm.getMaxCities)；
//   · 城市忠诚里按君主算的几项：才干、在位年数、幼主、父权母权(WrapVanillaLoyalty；城主与君主相性、排外、同族在 CityLeaderBonus)；
//   · 外交好感里按君主算的七项(WrapVanillaOpinion)；
//   · 国的物种随君主(Realm.getActorAsset；不补的话异族入主的国会变回建国时的物种)；
//   · 国的文化、宗教与君主本人的(YearlyRealm，每年)。
// 君主私囊的进出(税里漏的、内帑定额、皇庄收租)各处直接按人记：kingdom.RulerPerson() 的 Money / AddMoney。
// 有小人的模式、古战接管的国照旧是原版君主实体，原版自己算，这里一概不插手；
// 纯数据君主为办事落成了实体的(这时 kingdom.king 仍是空)，按那个实体算，与原版一模一样
public static class KingdomRulerBonus
{
    #region 君主(各项共用，带缓存)

    // 一国各城的忠诚、各国之间的好感、物种，一轮里要取很多回君主：每国记住上一回取的。
    // 认"还是不是那一回"看：原版 king 没换、国官职还是那一条、上面记的人没换(暂停时神力换君也认得出)、
    // 记着的实体还在(同一时刻里落成的实体办完事就并回，暂停时终端下谕令也是)、世界时刻。
    // 官职要拿眼下的那一条比：建槽时国还没有官职(读档途中、建国途中)、改制换了官职对象的，旧槽不能再用
    // 人只在同一时刻内沿用(实体随时可能并回，隔了时刻的 Body 不能再用)；物种资产不怕旧，沿用一秒(世界时间)
    private sealed class Slot
    {
        public OfficeObject Office;
        public long Holder;
        public Person King;
        public double At;
        public bool Data;
        public PersonView Ruler;
        public PersonKind Species;
    }

    private sealed class Box
    {
        public volatile Slot Value;
    }

    // 按国对象挂(国没了随它回收，换档不用清)
    private static readonly ConditionalWeakTable<Realm, Box> Slots = new();

    // 正在取君主：取的路上(判古战接管等)会回头问国的物种，那一问照原版答，不再进来
    [ThreadStatic] private static bool _busy;

#if EC_PENDING
    private static Slot Fresh(Realm kingdom, bool samePerson)
    {
        Box box = Slots.GetOrCreateValue(kingdom);
        Slot slot = box.Value;
        double now = EmpireWorld.Current?.Now() ?? -1d;
        Person king = kingdom.Ruler;
        if (slot != null && ReferenceEquals(slot.King, king) &&
            (samePerson ? now == slot.At : now >= slot.At && now - slot.At < 1d))
        {
            OfficeObject seat = kingdom.GetOffice();
            if (ReferenceEquals(slot.Office, seat) && slot.Holder == (seat?.actor_id ?? -1L) &&
                (slot.Ruler.Body == null || PersonRef.Alive(slot.Ruler.Body)))
                return slot;
        }
        if (_busy) return null;
        _busy = true;
        try
        {
            OfficeObject office = kingdom.GetOffice();
            bool data = KingdomRulers.DataMode(kingdom);
            PersonView ruler = kingdom.RulerPerson();
            slot = new Slot
            {
                Office = office,
                Holder = office?.actor_id ?? -1L,
                King = king,
                At = now,
                Data = data,
                Ruler = ruler,
                Species = data && ruler.Alive ? RealmSpecies(AssetOf(CityLeaderBonus.SpeciesOf(ruler))) : null
            };
            box.Value = slot;
            return slot;
        }
        finally
        {
            _busy = false;
        }
    }

    private static PersonKind AssetOf(string species) =>
        !string.IsNullOrEmpty(species) && AssetManager.actor_library?.dict != null &&
        AssetManager.actor_library.dict.TryGetValue(species, out PersonKind asset) ? asset : null;
#endif

    // 古战的物种不拿来当国的物种：古战按"国的物种"认它接管的国，纯数据的夏人坐上别国君位就把国的物种改过去的话，
    // 古战那边会把这国当成它的，这国却是按纯数据君主在跑——照建国时的物种留着
    private static PersonKind RealmSpecies(PersonKind asset) =>
        asset != null && (AncientWarfareRules.IsXia(asset.Id) || AncientWarfareRules.IsXia(asset.banner_id)) ? null : asset;

    // 正在问"不按纯数据君主改过的国的物种"(见 UnpatchedSpecies)：物种补丁这一问不插手
    [ThreadStatic] private static bool _plain;

    // 国的物种、不经这里的物种补丁(原版答法：有原版 king 照他的物种，没有照建国时的物种)。
    // 判"这国归不归古战接管"用这个(AncientWarfareCompatibility.Owns)：那个判定又决定君主是不是纯数据(KingdomRulers.DataMode)，
    // 拿补过的物种去判就成了自己改自己的前提——同一国一会儿算纯数据、一会儿算古战接管，君位来回补
#if EC_PENDING
    public static PersonKind UnpatchedSpecies(Realm kingdom)
    {
        if (kingdom == null) return null;
        bool before = _plain;
        _plain = true;
        try
        {
            return kingdom.getActorAsset();
        }
        finally
        {
            _plain = before;
        }
    }
#endif

    // 君主这个人(同 kingdom.RulerPerson，只是一轮里反复取时不重查)
#if EC_PENDING
    internal static PersonView Ruler(Realm kingdom)
    {
        if (kingdom?.Record == null) return default;
        if (!KingdomRulers.Active) return kingdom.RulerPerson();
        return Fresh(kingdom, true)?.Ruler ?? default;
    }
#endif

    // 这国眼下该由这里按人补：君主改纯数据的国、原版 king 空着(king 还在的旧档没转换完，原版自己算)
    private static bool Covers(Realm kingdom) =>
        KingdomRulers.Active && kingdom?.Record != null && kingdom.Ruler == null && KingdomRulers.DataMode(kingdom);

    #endregion

    #region 城数上限

    // 君主给的城数(原版 Person 的 stats["cities"]：特质给的，加 治事 ÷ 6 + 1)：有实体的照实体；纯数据的按物种底数、特质、治事合出来
#if EC_PENDING
    public static int Cities(PersonView ruler)
    {
        if (!ruler.Alive) return 0;
        if (ruler.Body?.Stats != null) return (int)ruler.Body.Stats["cities"];
        PersonKind asset = AssetOf(CityLeaderBonus.SpeciesOf(ruler));
        float value = (asset?.base_stats != null ? asset.base_stats["cities"] : 0f) + CityLeaderBonus.TraitStat(ruler, "cities");
        return (int)(value + ruler.Stat("stewardship") / 6 + 1);
    }
#endif

    // 城数上限里君主的那份：只在原版 king 空着的纯数据君主之国给数(原版 king 在的，KingdomPatch.GetMaxCities 已照实体加过)
#if EC_PENDING
    public static int RulerCities(Realm kingdom)
    {
        if (!Covers(kingdom)) return 0;
        PersonView ruler = Ruler(kingdom);
        int cities = Cities(ruler);
        // 皇帝另加内阁人事、军事两项(原版 king 的皇帝记在实体属性上，见 ActorPatch.UpdateStats；
        // 纯数据的皇帝、他落成的实体都不经那里——那里按原版 isKing 认皇帝)
        if (ruler.Alive && kingdom.IsEmpire() && kingdom.GetEmpire() is EmpireCraft.Core.Empire empire &&
            empire.CoreKingdom == kingdom && empire.Additions?.addition != null &&
            empire.Additions.addition.TryGetValue(OfficerPowerType.人事, out int personnel) &&
            empire.Additions.addition.TryGetValue(OfficerPowerType.军事, out int military))
            cities += personnel + military;
        return cities;
    }
#endif

    #endregion

    #region 物种、亚种

    // 国的物种随君主(原版 Realm.getActorAsset：有王用王的物种，无王退回建国时的物种)：纯数据君主之国照君主这个人的物种；
    // 空位、认不出物种的为空(调用处照原版退回建国物种)
#if EC_PENDING
    public static PersonKind SpeciesAsset(Realm kingdom)
    {
        if (!KingdomRulers.Active || kingdom?.Record == null || kingdom.Ruler != null) return null;
        Slot slot = Fresh(kingdom, false);
        return slot != null && slot.Data ? slot.Species : null;
    }
#endif

    #endregion

    #region 原版方法的补丁(城数上限、物种、主亚种)

    // 库建好后装一次(由 EmpireCraftLoyaltyLibrary.init 调)。三处都是后缀、只在纯数据君主之国改结果，不是纯数据君主之国一进来就返回
#if EC_PENDING
    public static void Install()
    {
#if !EC_SERVER
        try
        {
            var harmony = new Harmony(nameof(KingdomRulerBonus));
            // 排在 KingdomPatch.GetMaxCities(前缀，整个接管原版算法)之后：把君主的那份补进去
            harmony.Patch(AccessTools.Method(typeof(Realm), nameof(Realm.MaxCities)),
                postfix: new HarmonyMethod(typeof(KingdomRulerBonus), nameof(AfterMaxCities)));
            harmony.Patch(AccessTools.Method(typeof(Realm), nameof(Realm.getActorAsset)),
                postfix: new HarmonyMethod(typeof(KingdomRulerBonus), nameof(AfterActorAsset)));
            harmony.Patch(AccessTools.Method(typeof(Realm), nameof(Realm.getMainSubspecies)),
                postfix: new HarmonyMethod(typeof(KingdomRulerBonus), nameof(AfterMainSubspecies)));
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft] 按君主这个人补原版数值的补丁未生效: {exception.Message}");
        }
#endif
    }
#endif

#if !EC_SERVER
    // 原版(与 KingdomPatch.GetMaxCities)的算法：物种基数 + 君主的城数，下限 1，再加法理内不占名额的城。
    // 无王时前两步只剩基数：这里把君主的城数补进"下限 1"之前
#if EC_PENDING
    public static void AfterMaxCities(Realm __instance, ref int __result)
    {
        // 带皇帝的内阁人事、军事两项(RulerCities 里已判过 Covers)
        int bonus = RulerCities(__instance);
        if (bonus == 0) return;
        int baseline = __instance.getActorAsset()?.civ_base_cities ?? 0;
        __result += Math.Max(1, baseline + bonus) - Math.Max(1, baseline);
    }

    public static void AfterActorAsset(Realm __instance, ref PersonKind __result)
    {
        if (_plain || !KingdomRulers.Active) return;
        PersonKind species = SpeciesAsset(__instance);
        if (species != null) __result = species;
    }
#endif

    // 主亚种(原版：有王看王的，无王看国里头一个单位，一个单位都没有为空)：纯数据君主有实体的看实体，没有实体的看人物表记的
    // (见 People.FillOrigin)；都不知道的国里有单位照原版，纯净地图下多半没有，退到都城的
#if EC_PENDING
    public static void AfterMainSubspecies(Realm __instance, ref Subspecies __result)
    {
        if (!Covers(__instance)) return;
        Subspecies own = CityLeaderBonus.VanillaSubspecies(Ruler(__instance));
        if (own != null)
        {
            __result = own;
            return;
        }
        if (__result != null) return;
        City capital = __instance.Capital;
        if (capital?.Record != null && !capital.IsGone()) __result = capital.getMainSubspecies();
    }
#endif
#endif

    #endregion

    #region 城市忠诚

    // 原版城市忠诚(LoyaltyLibrary)里只按君主算的几项：纯数据君主之国按这个人照原版算法补，其余照原版。
    // 城主与君主的特质相性、君主排外、城主与君主同族三项连着城主，在 CityLeaderBonus 里(那边君主一侧也按人取)。
    // 城数过多一项读 getMaxCities，上面的补丁已把君主的那份补回。
    // 核心(独立服务器)里原版这几项都没有，替身层自己的"君主在位久暂"一条见 .server/Shim/World/Loyalty.cs
#if EC_PENDING
    public static void WrapVanillaLoyalty()
    {
#if !EC_SERVER
        WrapLoyalty("king_diplomacy", KingDiplomacy);
        WrapLoyalty("king_rule", KingRule);
        WrapLoyalty("loyalty_baby_king", BabyKingLoyalty);
        WrapLoyalty("opinion_patriarchy", city => SexLoyalty(city, "patriarchy", true));
        WrapLoyalty("opinion_matriarchy", city => SexLoyalty(city, "matriarchy", false));
#endif
    }
#endif

#if !EC_SERVER
#if EC_PENDING
    private static void WrapLoyalty(string id, Func<City, int> byPerson)
    {
        if (AssetManager.loyalty_library?.dict == null ||
            !AssetManager.loyalty_library.dict.TryGetValue(id, out LoyaltyAsset asset) || asset?.calc == null) return;
        LoyaltyDelegateCalc original = asset.calc;
        asset.calc = city => Covers(city.kingdom) ? byPerson(city) : original(city);
    }
#endif

    // 君主才干(原版 king_diplomacy)：外交 + 治事 × 2
#if EC_PENDING
    private static int KingDiplomacy(City city)
    {
        PersonView ruler = Ruler(city.Realm);
        if (!ruler.Alive) return 0;
        if (ruler.Body?.Stats != null) return (int)(ruler.Body.Stats["diplomacy"] + ruler.Body.Stats["stewardship"] * 2f);
        return ruler.Stat("diplomacy") + ruler.Stat("stewardship") * 2;
    }
#endif

    // 在位年数(原版 king_rule)：满 5 年起每年 +1，至多 +40。在位起始 timestamp_king_rule 由即位入口照原样记(KingdomRulers.NoteAccession)
#if EC_PENDING
    private static int KingRule(City city)
    {
        Realm kingdom = city.Realm;
        if (!Ruler(kingdom).Alive) return 0;
        int years = GameClock.YearsSince(kingdom.Record.timestamp_king_rule);
        return years < 5 ? 0 : Math.Min(years, 40);
    }
#endif

    // 幼主(原版 loyalty_baby_king)：君主不满 18 岁 −50(年纪不详的不扣)
#if EC_PENDING
    private static int BabyKingLoyalty(City city)
    {
        PersonView ruler = Ruler(city.Realm);
        if (!ruler.Alive) return 0;
        int age = ruler.Age;
        return age >= 0 && age < 18 ? -50 : 0;
    }
#endif

    // 父权 / 母权(原版 opinion_patriarchy / opinion_matriarchy)：城与国同文化、文化有这条特质，君主性别不合 −50
#if EC_PENDING
    private static int SexLoyalty(City city, string trait, bool wantsMale)
    {
        Culture culture = city.Culture;
        Realm kingdom = city.Realm;
        if (!city.HasCulture() || culture != kingdom.Culture || !culture.HasTrait(trait)) return 0;
        PersonView ruler = Ruler(kingdom);
        if (!ruler.Alive) return 0;
        return ruler.Male == wantsMale ? 0 : -50;
    }
#endif
#endif

    // 君主排外(原版 Person.hasXenophobic 看本人的文化有没有 xenophobic)：纯数据君主看人物表记的原版文化，没记过的按本国的文化
#if EC_PENDING
    internal static bool Xenophobic(Realm kingdom)
    {
        PersonView ruler = Ruler(kingdom);
        if (!ruler.Alive) return false;
        if (ruler.Body != null) return ruler.Body.hasXenophobic();
        Culture culture = CityLeaderBonus.VanillaCulture(ruler) ?? kingdom.Culture;
        return culture?.data != null && culture.HasTrait("xenophobic");
    }
#endif

    #endregion

    #region 外交好感

    // 原版外交好感(OpinionLibrary)里按君主算的七项：两国里有一国是纯数据君主(原版 king 空着)就按人照原版算法算，否则照原版。
    // 按人的算法对原版君主实体(另一国没翻、古战的国)与原版一模一样。
    // 包在模组自己加好感条目之前(EmpireCraftOpinionAddition.init 开头)，只动原版这七条
#if EC_PENDING
    public static void WrapVanillaOpinion()
    {
#if !EC_SERVER
        WrapOpinion("opinion_king", OpinionKing);
        WrapOpinion("opinion_kings_mood", OpinionMood);
        WrapOpinion("opinion_species", OpinionSpecies);
        WrapOpinion("opinion_loyalty_traits", OpinionTraits);
        WrapOpinion("opinion_subspecies", OpinionSubspecies);
        WrapOpinion("opinion_clan", OpinionClan);
        WrapOpinion("opinion_baby_king", OpinionBabyKing);
#endif
    }
#endif

#if !EC_SERVER
#if EC_PENDING
    private static void WrapOpinion(string id, Func<Realm, Realm, int> byPerson)
    {
        if (AssetManager.opinion_library?.dict == null ||
            !AssetManager.opinion_library.dict.TryGetValue(id, out OpinionKind asset) || asset?.calc == null) return;
        OpinionDelegateCalc original = asset.calc;
        asset.calc = (main, target) => Covers(main) || Covers(target) ? byPerson(main, target) : original(main, target);
    }
#endif

    // 有没有成见(原版 Person.canHavePrejudice = 亚种会不会动感情)：纯数据人不记亚种，文明物种都会，按有
#if EC_PENDING
    private static bool Prejudiced(PersonView person) => person.Body == null || person.Body.canHavePrejudice();
#endif

    // 幼儿(原版 Person.isBaby：不到亚种的成年年纪)
#if EC_PENDING
    private static bool Baby(PersonView person) => person.Body != null ? person.Body.isBaby() : !person.Adult;
#endif

    // 对方君主的外交(原版 opinion_king)
#if EC_PENDING
    private static int OpinionKing(Realm main, Realm target)
    {
        PersonView theirs = Ruler(target);
        return theirs.Alive ? theirs.Stat("diplomacy") : 0;
    }
#endif

    // 我方君主的脾性(原版 opinion_kings_mood，读 stats["opinion"]：特质给的；原版的心情库没有注册，心情那份恒为 0)
#if EC_PENDING
    private static int OpinionMood(Realm main, Realm target)
    {
        PersonView mine = Ruler(main);
        if (!mine.Alive) return 0;
        if (mine.Body?.Stats != null) return (int)mine.Body.Stats["opinion"];
        return (int)CityLeaderBonus.TraitStat(mine, "opinion");
    }
#endif

    // 同种 / 异种(原版 opinion_species)：两边都有君主、我方君主有成见，同种 +15、异种 −10。国的物种随君主(见 SpeciesAsset)
#if EC_PENDING
    private static int OpinionSpecies(Realm main, Realm target)
    {
        PersonView mine = Ruler(main);
        if (!mine.Alive || !Ruler(target).Alive || !Prejudiced(mine)) return 0;
        return main.GetSpecies() == target.GetSpecies() ? 15 : -10;
    }
#endif

    // 两君主的特质相性(原版 opinion_loyalty_traits)：对方国有文化、两边都有君主
#if EC_PENDING
    private static int OpinionTraits(Realm main, Realm target)
    {
        if (!target.HasCulture()) return 0;
        PersonView mine = Ruler(main), theirs = Ruler(target);
        return mine.Alive && theirs.Alive ? CityLeaderBonus.TraitsMod(theirs, mine) : 0;
    }
#endif

    // 亚种(原版 opinion_subspecies)：只在两国异种时比主亚种，同 +10、异 −10——异种的两国主亚种不会相同，实际就是 −10；
    // 纯数据君主不记亚种，两边都认得出亚种对象的才比，否则按异
#if EC_PENDING
    private static int OpinionSubspecies(Realm main, Realm target)
    {
        PersonView mine = Ruler(main);
        if (!mine.Alive || main.GetSpecies() == target.GetSpecies() || !Prejudiced(mine)) return 0;
        Subspecies ours = main.getMainSubspecies(), theirs = target.getMainSubspecies();
        return ours != null && ours == theirs ? 10 : -10;
    }
#endif

    // 同族 / 异族(原版 opinion_clan)：两君主同亚种、都有氏族、我方有成见，同族 +40、异族 −40。
    // 两边都有实体的照原版；有一边是纯数据的：亚种改按同种，氏族按族谱的宗族(原版氏族与模组宗族一一对应)
#if EC_PENDING
    private static int OpinionClan(Realm main, Realm target)
    {
        PersonView mine = Ruler(main), theirs = Ruler(target);
        if (!mine.Alive || !theirs.Alive) return 0;
        if (mine.Body != null && theirs.Body != null)
        {
            Person a = mine.Body, b = theirs.Body;
            if (a.Subspecies != b.Subspecies || !a.HasClan() || !b.HasClan() || !a.canHavePrejudice()) return 0;
            return a.Clan == b.Clan ? 40 : -40;
        }
        if (CityLeaderBonus.SpeciesOf(mine) != CityLeaderBonus.SpeciesOf(theirs)) return 0;
        SpecificClan ours = FactionPeople.ClanOf(mine), others = FactionPeople.ClanOf(theirs);
        if (ours == null || others == null || !Prejudiced(mine)) return 0;
        return ours.id == others.id ? 40 : -40;
    }
#endif

    // 对方是幼主(原版 opinion_baby_king)：两边都有君主、我方君主不是幼儿、对方君主是幼儿 −50
#if EC_PENDING
    private static int OpinionBabyKing(Realm main, Realm target)
    {
        PersonView mine = Ruler(main), theirs = Ruler(target);
        if (!mine.Alive || !theirs.Alive || Baby(mine)) return 0;
        return Baby(theirs) ? -50 : 0;
    }
#endif
#endif

    #endregion

    #region 文化、宗教

    // 君主本人奉的教(国教与君主互相跟随用)：有实体的看实体；纯数据的看人物表记的(有过实体的人才记着)
    public static Religion ReligionOf(PersonView ruler) =>
        ruler.Body != null ? ruler.Body.HasReligion() ? ruler.Body.Religion : null : CityLeaderBonus.VanillaReligion(ruler);

    // 君主改奉某教：有实体的照原版；纯数据的记进人物表(CityLeaderBonus.SetReligion 特意不改君主实体，那是给城主用的)
    public static void SetReligion(PersonView ruler, Religion religion)
    {
        if (religion?.data == null || !ruler.Alive) return;
        if (ruler.Body != null)
        {
            if (ruler.Body.Religion != religion) ruler.Body.SetReligion(religion);
            return;
        }
        if (ruler.Record != null) ruler.Record.religion = religion.Key;
    }

    // 国教与君主(每年)——原版靠君主职业的决策 king_change_kingdom_religion，模组早把它改成(见 ReligionPatch.GuardVanillaReligionDecisions)：
    // 有国教的，君主改奉国教；没有国教的，照原版把君主的教立为国教。后一半 BackgroundReligionSystem.SyncRulers 已按人做
    // (没有国教的国，君主或都城有教即立)；前一半纯数据君主没有决策，这里每年补
    private static void FollowFaith(Realm kingdom, PersonView ruler)
    {
        if (kingdom.HasReligion() && ReligionOf(ruler) != kingdom.Religion) SetReligion(ruler, kingdom.Religion);
    }

    // 国的文化与君主(每年)——原版决策 king_change_kingdom_culture 把国的文化改成君主本人的，模组早把它拦成
    // (见 CulturePatch.GuardVanillaCultureDecisions)：国有文化的不随君主改，只把原版文化对象拉回模组记的国家文化；
    // 国还没有文化的照原版随君主。纯数据君主没有决策，这里照同样的条件每年补。
    // 语言补不了：人物表、族谱都不记语言，国的语言不再随君主变(同原版无王；新立语言另有按国的年结，见 KingdomIdentityEvents)
    private static void FollowCulture(Realm kingdom, PersonView ruler)
    {
        if (kingdom.Culture != null)
        {
            CultureService.SyncVanillaKingdomCulture(kingdom);
            return;
        }
        Culture culture = CityLeaderBonus.VanillaCulture(ruler);
        if (culture != null) kingdom.SetCulture(culture);
    }

    #endregion

    #region 每年

    // 每年一次、逐国(挂在 BackgroundReligionSystem.SyncRulers 的逐国循环里)：纯数据君主之国补原版靠君主实体每年、每轮做的事
#if EC_PENDING
    public static void YearlyRealm(Realm kingdom)
    {
        if (!Covers(kingdom)) return;
        PersonView ruler = kingdom.RulerPerson();
        if (!ruler.Alive) return;
        FollowCulture(kingdom, ruler);
        FollowFaith(kingdom, ruler);
        // 王族名望(原版 Realm.updateAge：每年给君主的氏族 +1)：纯数据君主没有原版氏族对象，只在他眼下有实体、带着氏族时补；
        // 模组自己的名望按人的身份年入算(RenownSystem)，不靠这一条
        Clan clan = ruler.Body?.Clan;
        if (clan?.Record != null && !clan.IsGone()) clan.addRenown(1);
    }
#endif

    #endregion
}
}
