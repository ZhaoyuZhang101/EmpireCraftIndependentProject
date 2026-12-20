// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Empires/KingdomIdentityEvents.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;
using Random = EmpireCraft.Core.EcRandom;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
#if EC_PENDING
using Random = UnityEngine.Random;
#endif

namespace EmpireCraft.Core
{

// 国家文教年结(第 7 期 7.2，用户 2026-12-02 "改成模组按国家年结自己触发，所有模式都这样，不再走原版谋划")：
// 原版写书、新文化、文化分裂、宗教分裂、新语言、新宗教、宗教仪式这几项谋划全靠君主、城主实体的 AI 推进，
// 君主城主改纯数据后就停了。原版这几项谋划一律关掉(见 VanillaIdentitySystem.BlocksPlot)，改由这里每年按国家掷骰，不要发起人：
//   · 新语言：国家没有语言、主种族会言语——先沿用君主的、都城的、本种族已有的语言(模组不反复派生语言，见 VanillaIdentitySystem)，
//     没有可沿用的每年 GapChance 由创立者创制一门；国中没有语言的城一并用上；
//   · 新文化：国家没有文化、主种族有记忆——有模组文化的先接回它的原版文化对象、再看君主的、都城的，都没有的每年 GapChance 形成一支；
//   · 文化分化(原版的文化分裂)：国家文化立了 SplitMinYears 年以上、人口 SplitMinPeople 以上、没有"守旧"特质、不是本国立的、
//     SplitCooldownYears 年内没分出过；国中有奉这文化的离心之城(政令控制力不到 SplitControl，或主种族与国家不同；不是都城)、
//     城的主流文化没锁定(固定法理文化、法理锁定)，每年 SplitChance。新文化照母文化改造名库、抄特质，城与城中人改奉；
//     模组文化不变(同一模组文化下的原版分支，见 CulturePatch.clone_culture_name)；
//   · 宗教分立(原版的宗教分裂)：同上看国教的教龄、信众；教会、伊斯兰另有大分裂、改革、什叶派(见 ReligionSchismSystem 等)，这里不分，
//     圣地不分。分出的宗教记母宗教(不算地方教会，不被并入正教)、天下与类型随母宗教，以本城为中心，名"某城某教"；
//   · 新宗教：只在有小人时(无小人时按背景人口立教，见 BackgroundReligionSystem、NativeFaithSystem)——国家与都城都无宗教、
//     有文化与语言、主种族有记忆、文化人口 ReligionMinPeople 以上、本天下还没有本土大教、到了立教的时代(同原版谋划的拦法，见 PlotAssetPatch)，
//     每年 ReligionChance 在都城立教；
//   · 写书：每年 BookChance，君主(不在藏书之城就换城主、无小人时请一位读书人)写一本(书种、书名照原版与模组的写书补丁)；
//     士人著述另见 LandmarkBookSystem；
//   · 宗教仪式：世界法则"宗教仪式"开着、国教有带仪式的教义，每年 RiteChance 举行一项(按原版权重挑眼下办得成的)：
//     敌城的天灾、召唤、疯狂、迟缓、煽动叛乱(照模组的举教起事，城的稳定要低于起事线、叛乱法则开着)，本城的咖啡、本国的护盾；
//     盖亚之约没开时照原版按国教的变形教义在全图随机一块陆地上改一片地貌。纯净地图下不召唤(召来的都是地图上的实体)。
// 古战模组的国家不进年结，照原版走那几项谋划(见 VanillaIdentitySystem)。
// 新文化、文化分化、宗教分立、新宗教、宗教仪式进世界日志与史书(LogEventMessage)，新语言、写书只进世界日志(LogEventOnly)；
// 原版谋划办成时只记世界统计(创立数、写书数)，那些在原版建文化、语言、宗教、书的函数里照记。
// 原版建这几样都要一个实体当创立者(取名、记创立者、按他脚下的地貌给特质)，见 Founder；为这件事请来落成的读书人没用上当场并回人口。
public static class KingdomIdentityEvents
{
    public const float GapChance = 0.5f;
    public const int SplitMinYears = 300, SplitMinPeople = 1000, SplitCooldownYears = 100;
    public const float SplitControl = 0.4f, SplitChance = 0.005f;
    public const int ReligionMinPeople = 50;
    public const float ReligionChance = 0.05f;
    public const float BookChance = 0.04f;
    public const float RiteChance = 0.02f;

    // 原版的宗教仪式(PlotsLibrary.addMagicRites；氏族飞升另由 VanillaIdentitySystem 关掉不补)
    public static readonly string[] Rites =
    {
        "summon_meteor_rain", "summon_earthquake", "summon_thunderstorm", "summon_stormfront", "summon_hellstorm",
        "summon_demons", "summon_angles", "summon_skeletons", "summon_living_plants",
        "big_cast_coffee", "big_cast_bubble_shield", "big_cast_madness", "big_cast_slowness", "cause_rebellion"
    };

    private static readonly HashSet<string> RiteSet = new(Rites, StringComparer.Ordinal);

    // 召唤：召来的都是地图上的实体，纯净地图下不办
    private static readonly HashSet<string> Summons = new(StringComparer.Ordinal)
        { "summon_demons", "summon_angles", "summon_skeletons", "summon_living_plants" };

    // 到期后把国家排成队，每次至多用 ScanBudgetMs 毫秒，没算完的下一轮接着算(同 HarshRuleSystem)
    private const long ScanBudgetMs = 3;
    private static readonly Queue<Realm> ScanQueue = new();
    private static double _lastScan = -1d;
    private static int _languages, _cultures, _splits, _schisms, _religions, _books, _rites;

    #region 年结

    // 换世界、读档时清(见 SaveManagerPatch.ClearRuntimeState)：进了世界满一年才结第一次
    public static void ResetWorldState()
    {
        ScanQueue.Clear();
        _lastScan = -1d;
        _languages = _cultures = _splits = _schisms = _religions = _books = _rites = 0;
    }

#if EC_PENDING
    public static void TryYearlyScan()
    {
        if (EmpireWorld.Current?.LiveRealms == null || ModClass.IS_CLEAR) return;
        double now = GameClock.Now;
        if (_lastScan < 0d || now < _lastScan)
        {
            _lastScan = now;
            ScanQueue.Clear();
            return;
        }
        if (ScanQueue.Count == 0)
        {
            if (GameClock.YearsSince(_lastScan) < 1) return;
            _lastScan = now;
            Flush();
            foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.ToList()) ScanQueue.Enqueue(kingdom);
        }
        var budget = SimWatch.StartNew();
        while (ScanQueue.Count > 0 && budget.ElapsedMilliseconds < ScanBudgetMs)
        {
            Realm kingdom = ScanQueue.Dequeue();
            if (!Valid(kingdom)) continue;
            try
            {
                Update(kingdom);
            }
            catch (Exception exception)
            {
                LogService.LogWarning($"[EmpireCraft] 国家文教年结失败({kingdom.Name}): {exception.Message}");
            }
        }
    }
#endif

    // 古战模组的国家照原版(那几项原版谋划对它的人照开，见 VanillaIdentitySystem)
    private static bool Valid(Realm kingdom) =>
        kingdom?.Record != null && !kingdom.IsGone() && !kingdom.IsWild && kingdom.IsCivilized() && kingdom.HasCities() &&
        !AncientWarfareCompatibility.Owns(kingdom);

#if EC_PENDING
    private static void Update(Realm kingdom)
    {
        FillLanguage(kingdom);
        FillCulture(kingdom);
        if (!BackgroundReligionSystem.Active) TryFoundReligion(kingdom);
        if (!TrySplitCulture(kingdom)) TrySplitReligion(kingdom);
        TryRite(kingdom);
        TryBook(kingdom);
    }
#endif

    private static void Flush()
    {
        if (_languages + _cultures + _splits + _schisms + _religions + _books + _rites > 0)
            LogService.LogInfo($"[EmpireCraft][文教] 上年：新语言 {_languages}、新文化 {_cultures}、文化分化 {_splits}、宗教分立 {_schisms}、" +
                               $"新宗教 {_religions}、写书 {_books}、宗教仪式 {_rites}");
        _languages = _cultures = _splits = _schisms = _religions = _books = _rites = 0;
    }

    #endregion

    #region 创立者

    // 原版建文化、语言、宗教、书的函数都要一个实体：本城城主、君主(人在本城)、城里别的成年实体(都要合 accept)，
    // 无小人时从本城人口里请一位读书人落成(用上了照常是普通人，下次并入时回到人口数据里，见 CityPopulationSystem.SpawnScholar)。
    // 请人前先看 mayCall(调用方按本城查好的前提：读书人的文化、语言随本城)；请来的不合 accept 当场并回。
    // spawned：这人是为这件事刚请来的(或刚落成的城主)——后面没办成要交 Discard 并回。
    // 城主(第 4 步已按人认)：纯净地图下多是纯数据人(见 CityLeaders)，仍以城主之名创立——这时落成，合不上 accept 的当场并回。
    // 【第 5 步要处理】君主改纯数据后第二条拿不到实体，要同样落成(用完并回)，或改写创立者字段(Culture/Language/Religion.data.creator_*、书的作者)
    private static Person Founder(Realm kingdom, City city, Func<Person, bool> accept, out bool spawned, bool mayCall = true)
    {
        spawned = false;
        _summonedLeader = null;
        city ??= kingdom?.Capital;
        if (city?.Record == null || city.IsGone()) return null;
        Person leader = CityLeaderSummon.Take(city, actor => Fits(actor, city, accept), out bool fresh);
        if (leader != null)
        {
            spawned = fresh;
            if (fresh) _summonedLeader = leader;
            return leader;
        }
        // 君主(第 5 步按人认，见 KingdomRulers)：有实体照旧；纯数据君主这时落成(落在都城)，合不上的 Take 当场并回，
        // 用上了没办成的同城主一样交 Discard 并回
        Person ruler = KingdomRulerSummon.Take(kingdom, actor => Fits(actor, city, accept), out bool freshRuler);
        if (ruler != null)
        {
            spawned = freshRuler;
            if (freshRuler) _summonedLeader = ruler;
            return ruler;
        }
        if (city.People != null)
            foreach (Person actor in city.People)
                if (actor != null && actor.IsAdult() && Fits(actor, city, accept)) return actor;
        if (!mayCall || !CityPopulationSystem.AbstractPopulationEnabled) return null;
        Person scholar = CityPopulationSystem.SpawnScholar(city);
        if (scholar == null) return null;
        if (Fits(scholar, city, accept))
        {
            spawned = true;
            return scholar;
        }
        PersonRef.Release(scholar, true);
        return null;
    }

    private static bool Fits(Person actor, City city, Func<Person, bool> accept) => Usable(actor, city) && (accept == null || accept(actor));

    // 为这件事请来的读书人没用上：当场并回人口
    private static void Discard(Person founder, bool spawned)
    {
        if (founder != null && founder == _summonedLeader) _summonedLeader = null;
        if (spawned && founder?.Record != null && !founder.IsGone()) PersonRef.Release(founder, true);
    }

    // 上一次 Founder 为这件事刚落成的城主(不是请来的读书人，也不是地图上本来就有的)
    private static Person _summonedLeader;

    // 事办成了：刚落成的城主并回人口(城官职照旧留着，见 CityLeaderSummon.Release)。他只是给原版建文化、语言、宗教、书的函数当底子，
    // 不并回的话人在城官职上、月度并入不收他(见 CityPopulationSystem.PureNotable)，从此一直是实体——写书每国每年都有机会，
    // 时间一长各国都城的城主陆续都成了实体，和城主改纯数据的本意相反。创立者的名字原版当场抄进了文化/语言/宗教/书的数据里，不靠实体。
    // 请来的读书人办成后照旧留着(普通人，下次并入时回到人口数据里)；地图上本来就有的人不动
    private static void Settle(Person founder)
    {
        if (founder == null || founder != _summonedLeader) return;
        _summonedLeader = null;
        if (founder.Record != null && !founder.IsGone()) CityLeaderSummon.Release(founder, true);
    }

    private static bool Usable(Person actor, City city) =>
        actor?.Record != null && !actor.IsGone() && actor.Alive && actor.Asset?.Civ == true && actor.Subspecies != null &&
        actor.Realm != null && actor.City == city && !CityPopulationSystem.IsVehicle(actor);

#if EC_PENDING
    private static Subspecies MainSubspecies(Realm kingdom) =>
        kingdom.getMainSubspecies() ?? kingdom.Capital?.getMainSubspecies();
#endif

    #endregion

    #region 新语言、新文化

#if EC_PENDING
    private static void FillLanguage(Realm kingdom)
    {
        if (kingdom.hasLanguage()) return;
        Subspecies subspecies = MainSubspecies(kingdom);
        if (subspecies == null || !subspecies.has_advanced_communication) return;
        // 先沿用：君主的、都城的、本种族已有的
        // (纯数据君主没有实体，不记语言：直接看都城的)
        Person king = kingdom.RulerBody();
        Language language = king?.Record != null && king.Alive && king.HasLanguage() ? king.Language : null;
        if (language == null && kingdom.Capital != null && kingdom.Capital.hasLanguage()) language = kingdom.Capital.Language;
        language ??= VanillaIdentitySystem.ReusableLanguage(kingdom.GetSpecies() ?? subspecies.getActorAsset()?.id);
        bool created = false;
        if (language == null)
        {
            if (Random.value >= GapChance) return;
            Person founder = Founder(kingdom, null, actor => actor.Subspecies.has_advanced_communication, out bool spawned);
            if (founder == null) return;
            // 创立者自己有语言的就用他的(同原版新语言谋划：只有没语言的人才创制)
            if (founder.HasLanguage())
            {
                language = founder.Language;
                Discard(founder, spawned);
            }
            else
            {
                language = EmpireWorld.Current.languages.newLanguage(founder, withDefaults: true);
                if (language?.Record == null)
                {
                    Discard(founder, spawned);
                    return;
                }
                founder.joinLanguage(language);
                language.forceConvertSameSpeciesAroundUnit(founder);
                created = true;
                Settle(founder);
            }
        }
        kingdom.setLanguage(language);
        foreach (City city in kingdom.Cities.ToList())
            if (city?.Record != null && !city.IsGone() && !city.hasLanguage()) city.setLanguage(language);
        if (!created) return;
        _languages++;
        TranslateHelper.LogEventOnly(string.Format(LM.Get("identity_new_language"), kingdom.GetKingdomName(), language.Name), kingdom);
    }

    private static void FillCulture(Realm kingdom)
    {
        if (kingdom.HasCulture()) return;
        Subspecies subspecies = MainSubspecies(kingdom);
        if (subspecies == null || !subspecies.has_advanced_memory) return;
        // 先沿用：有模组文化的接回它的原版文化对象，再看君主的、都城的
        CultureService.SyncVanillaKingdomCulture(kingdom);
        // 君主的文化：有实体看实体，纯数据君主看人物表记的原版文化
        PersonView king = kingdom.RulerPerson();
        Culture kingCulture = king.Body != null ? (king.Body.HasCulture() ? king.Body.Culture : null)
            : king.Alive ? CityLeaderBonus.VanillaCulture(king) : null;
        if (!kingdom.HasCulture() && kingCulture != null) kingdom.SetCulture(kingCulture);
        if (!kingdom.HasCulture() && kingdom.Capital != null && kingdom.Capital.HasCulture()) kingdom.SetCulture(kingdom.Capital.Culture);
        bool created = false;
        if (!kingdom.HasCulture())
        {
            if (Random.value >= GapChance) return;
            Person founder = Founder(kingdom, null, actor => actor.Subspecies.has_advanced_memory, out bool spawned);
            if (founder == null) return;
            // 创立者自己有文化的就用他的(同原版新文化谋划：只有没文化的人才创立)
            if (founder.HasCulture())
            {
                kingdom.SetCulture(founder.Culture);
                Discard(founder, spawned);
            }
            else
            {
                Culture culture = EmpireWorld.Current.Cultures.NewCulture(founder, withDefaults: true);
                if (culture?.data == null)
                {
                    Discard(founder, spawned);
                    return;
                }
                founder.SetCulture(culture);
                culture.forceConvertSameSpeciesAroundUnit(founder);
                kingdom.SetCulture(culture);
                created = true;
                Settle(founder);
            }
        }
        // 国中没有文化的城：先照城的主流文化接回原版文化对象，再用国家的
        bool dirty = false;
        foreach (City city in kingdom.Cities.ToList())
        {
            if (city?.Record == null || city.IsGone() || city.HasCulture()) continue;
            CultureService.SyncVanillaCityCulture(city);
            if (city.HasCulture()) continue;
            city.Culture = kingdom.Culture;
            dirty = true;
        }
        if (dirty) EmpireWorld.Current.Cultures.SetDirtyCities();
        if (!created) return;
        _cultures++;
        TranslateHelper.LogEventMessage(string.Format(LM.Get("identity_new_culture"), kingdom.GetKingdomName(), kingdom.Culture.Name), kingdom);
    }
#endif

    #endregion

    #region 新宗教(只在有小人时)

#if EC_PENDING
    private static void TryFoundReligion(Realm kingdom)
    {
        City capital = kingdom.Capital;
        if (kingdom.HasReligion() || capital?.Record == null || capital.IsGone() || capital.HasReligion()) return;
        // 君主有宗教的，国教随君主(原版决策"国王把国教改成自己的")，不另立
        PersonView king = kingdom.RulerPerson();
        if (king.Body != null ? king.Body.HasReligion() : king.Alive && CityLeaderBonus.VanillaReligion(king) != null) return;
        if (!kingdom.HasCulture() || !kingdom.hasLanguage()) return;
        Subspecies subspecies = MainSubspecies(kingdom);
        if (subspecies == null || !subspecies.has_advanced_memory) return;
        // 先掷骰再数人(文化人口要汇总全图背景人口)
        if (Random.value >= ReligionChance || kingdom.Culture.getPopulationPeople() < ReligionMinPeople) return;
        // 同原版创教谋划：创立者自己还没有宗教；本天下已有本土大教、还没到立教的时代都不立(同原版创教谋划的拦法，见 PlotAssetPatch)
        Person founder = Founder(kingdom, capital, actor => !actor.HasReligion() && actor.Subspecies.has_advanced_memory &&
                                                           !ReligionSphere.BlocksFounding(actor) &&
                                                           NativeFaithSystem.AllowsVanillaFounding(actor), out bool spawned);
        if (founder == null) return;
        Religion religion = EmpireWorld.Current.Religions.NewReligion(founder, withDefaults: true);
        if (religion?.data == null)
        {
            Discard(founder, spawned);
            return;
        }
        founder.SetReligion(religion);
        religion.forceConvertSameSpeciesAroundUnit(founder);
        religion.SetCity(capital);
        BackgroundReligionSystem.Convert(capital, religion, null);
        if (!kingdom.HasReligion()) kingdom.SetReligion(religion);
        _religions++;
        TranslateHelper.LogEventMessage(string.Format(LM.Get("religion_founded_log"), founder.FullName(), capital.GetCityName(),
            religion.Name), kingdom);
        Settle(founder);
    }
#endif

    #endregion

    #region 文化分化、宗教分立

    // 离心之城：不是都城；主种族与国家不同，或政令控制力不到 SplitControl(还没算过控制力的不算)
    private static bool Estranged(City city, Realm kingdom, Subspecies main)
    {
        if (city?.Record == null || city.IsGone() || city == kingdom.Capital) return false;
        Subspecies local = city.getMainSubspecies();
        if (local != null && main != null && local != main) return true;
        return AdministrativeControlSystem.Known(city) && AdministrativeControlSystem.Get(city) < SplitControl;
    }

    private static City PickCity(Realm kingdom, Func<City, bool> accept)
    {
        List<City> candidates = kingdom.Cities.Where(city => city?.Record != null && !city.IsGone() && accept(city)).ToList();
        return candidates.Count == 0 ? null : candidates[Random.Range(0, candidates.Count)];
    }

    // 先掷骰再查条件(人口要汇总全图背景人口、找母文化分出过的要扫全部文化)，几率与先查后掷相同
#if EC_PENDING
    private static bool TrySplitCulture(Realm kingdom)
    {
        if (Random.value >= SplitChance || !kingdom.HasCulture() || kingdom.Cities.Count < 2) return false;
        Culture culture = kingdom.Culture;
        if (culture.HasTrait("legacy_keepers") || culture.Age() < SplitMinYears ||
            culture.data.creator_kingdom_id == kingdom.Key || culture.getPopulationPeople() < SplitMinPeople) return false;
        Subspecies main = MainSubspecies(kingdom);
        if (main == null || !main.has_advanced_memory) return false;
        City city = PickCity(kingdom, candidate => candidate.Culture == culture && Estranged(candidate, kingdom, main) &&
                                                   !CultureService.IsCityMainCultureLocked(candidate));
        if (city == null || RecentlySplit(culture)) return false;
        Person founder = Founder(kingdom, city, null, out bool spawned);
        if (founder == null) return false;
        Culture split = EmpireWorld.Current.Cultures.NewCulture(founder, withDefaults: false);
        if (split?.data == null)
        {
            Discard(founder, spawned);
            return false;
        }
        // 名字：clone 之后取"某国-某城派生文化"，不再改成模组文化的显示名(见 Cultures.SyncName)
        split.cloneAndEvolveOnomastics(culture);
        // 照母文化抄特质(按编号抄：同原版，与已有特质相抵的不抄)
        foreach (string trait in culture.getTraitsAsStrings()) split.AddTrait(trait);
        // 君主恰在这座城时不跟着改(国家文化不随这城分化)
        if (!KingdomRulers.IsRulerOf(PersonView.Of(founder), kingdom))
        {
            founder.SetCulture(split);
            split.forceConvertSameSpeciesAroundUnit(founder);
        }
        city.Culture = split;
        EmpireWorld.Current.Cultures.SetDirtyCities();
        Settle(founder);
        _splits++;
        TranslateHelper.LogEventMessage(string.Format(LM.Get("identity_culture_divide"), kingdom.GetKingdomName(), city.GetCityName(),
            culture.Name, split.Name), kingdom);
        return true;
    }

    private static bool RecentlySplit(Culture culture)
    {
        foreach (Culture other in EmpireWorld.Current.Cultures)
            if (other?.data != null && other != culture && other.data.parent_culture_id == culture.data.id &&
                other.Age() < SplitCooldownYears) return true;
        return false;
    }

    private static bool TrySplitReligion(Realm kingdom)
    {
        if (Random.value >= SplitChance || !kingdom.HasReligion() || kingdom.Cities.Count < 2) return false;
        Religion religion = kingdom.Religion;
        FaithType faith = ReligionFaith.Of(religion);
        if (faith is FaithType.Church or FaithType.Islam || PapacySystem.Papacy(religion) != null) return false;
        if (kingdom.HasCulture() && kingdom.Culture.HasTrait("legacy_keepers")) return false;
        if (religion.Age() < SplitMinYears || religion.data.creator_kingdom_id == kingdom.Key ||
            religion.CountUnits() < SplitMinPeople) return false;
        Subspecies main = MainSubspecies(kingdom);
        if (main == null || !main.has_advanced_memory) return false;
        City holy = religion.GetCity();
        City city = PickCity(kingdom, candidate => candidate.Religion == religion && candidate != holy &&
                                                   Estranged(candidate, kingdom, main));
        if (city == null || RecentlySplit(religion)) return false;
        Person founder = Founder(kingdom, city, null, out bool spawned);
        if (founder == null) return false;
        Religion split = EmpireWorld.Current.Religions.NewReligion(founder, withDefaults: false);
        if (split?.data == null)
        {
            Discard(founder, spawned);
            return false;
        }
        // 照母宗教抄特质(按编号抄：同原版，与已有特质相抵的不抄)
        foreach (string trait in religion.getTraitsAsStrings()) split.addTrait(trait);
        split.data.name = string.Format(LM.Get("national_branch_name"), city.GetCityName(), religion.Name);
        ReligionExtension.ReligionExtraData data = split.GetOrCreate();
        data.ParentReligionId = religion.data.id;
        data.SplitAt = GameClock.Now;
        data.Faith = faith.ToString();
        data.Sphere = ReligionSphere.SphereOf(religion);
        split.SetCity(city);
        if (!KingdomRulers.IsRulerOf(PersonView.Of(founder), kingdom))
        {
            founder.SetReligion(split);
            split.forceConvertSameSpeciesAroundUnit(founder);
        }
        BackgroundReligionSystem.Convert(city, split, religion);
        Settle(founder);
        string text = string.Format(LM.Get("identity_religion_schism"), kingdom.GetKingdomName(), city.GetCityName(), religion.Name, split.Name);
        // 创教时(ReligionPatch)记下的"某某创立"用的是改名前的名字，清掉，由分立那条起头
        ReligionChronicle.Clear(split);
        ReligionChronicle.Record(religion, split, ReligionChronicle.KindSchism, text);
        _schisms++;
        TranslateHelper.LogEventMessage(text, kingdom);
        return true;
    }
#endif

    private static bool RecentlySplit(Religion religion)
    {
        double now = GameClock.Now;
        foreach (Religion other in EmpireWorld.Current.Religions)
        {
            if (other?.data == null || other == religion) continue;
            ReligionExtension.ReligionExtraData data = other.GetOrCreate();
            if (data.ParentReligionId == religion.data.id && data.SplitAt >= 0d && data.SplitAt <= now &&
                GameClock.YearsSince(data.SplitAt) < SplitCooldownYears) return true;
        }
        return false;
    }

    #endregion

    #region 写书

#if EC_PENDING
    private static void TryBook(Realm kingdom)
    {
        if (Random.value >= BookChance) return;
        Person author = BookAuthor(kingdom, out bool spawned);
        if (author == null) return;
        Book book = EmpireWorld.Current.Books.GenerateNewBook(author);
        if (book == null)
        {
            Discard(author, spawned);
            return;
        }
        _books++;
        TranslateHelper.LogEventOnly(string.Format(LM.Get("identity_new_book"), kingdom.GetKingdomName(), author.FullName(), book.Name), kingdom);
        Settle(author);
    }
#endif

    // 执笔人：君主所在的城能藏书就是君主，否则挑一座能藏书的城(都城优先)找创立者(城主、城里的实体，无小人时请一位读书人)；
    // 执笔人要有文化与语言(同原版写书谋划)。【第 5 步要处理】君主改纯数据后第一条拿不到实体，见 Founder
#if EC_PENDING
    private static Person BookAuthor(Realm kingdom, out bool spawned)
    {
        spawned = false;
        // (纯数据君主没有实体：走下面的 Founder，那里会按城落成君主)
        Person king = kingdom.RulerBody();
        if (king?.Record != null && !king.IsGone() && king.Alive && king.City != null && king.City.HasBookSlots() &&
            king.HasCulture() && king.HasLanguage()) return king;
        City city = kingdom.Capital != null && kingdom.Capital.HasBookSlots() ? kingdom.Capital
            : PickCity(kingdom, candidate => candidate.HasBookSlots());
        // 请来的读书人文化、语言随本城：本城没有就不请
        return city == null ? null : Founder(kingdom, city, actor => actor.HasCulture() && actor.HasLanguage(), out spawned,
            mayCall: city.HasCulture() && city.hasLanguage());
    }
#endif

    #endregion

    #region 宗教仪式

#if EC_PENDING
    private static void TryRite(Realm kingdom)
    {
        // 独立核心没有地图(天灾、云、召唤、地貌都落在地图上)，不办
        if (EmpireWorld.instance == null) return;
        if (WorldLaws.Rites?.isEnabled() != true || !kingdom.HasReligion()) return;
        Religion religion = kingdom.Religion;
        if (religion.possible_rites == null || religion.possible_rites.Count == 0 || Random.value >= RiteChance) return;
        // 按原版的权重(pot_rate)挑一项眼下办得成的
        var pool = new List<(PlotKind rite, City target)>();
        int total = 0;
        foreach (PlotKind rite in religion.possible_rites.Distinct())
        {
            if (rite == null || !RiteSet.Contains(rite.Id)) continue;
            City target = Target(kingdom, rite.Id);
            if (target == null) continue;
            pool.Add((rite, target));
            total += Mathf.Max(1, rite.pot_rate);
        }
        if (total == 0) return;
        int roll = Random.Range(0, total);
        foreach ((PlotKind rite, City target) in pool)
        {
            roll -= Mathf.Max(1, rite.pot_rate);
            if (roll >= 0) continue;
            City place = target;
            if (Perform(kingdom, rite.Id, ref place)) Finish(kingdom, religion, rite, place);
            return;
        }
    }
#endif

    // 仪式所指的城：咖啡在本国都城，护盾为全国(地貌变形落在都城)，其余都是随机一个敌国的随机一城(有地块的)；
    // 煽动叛乱挑敌国里眼下起得了事的非都城(见 ReligiousTension.CanRevolt)
#if EC_PENDING
    private static City Target(Realm kingdom, string id)
    {
        City capital = kingdom.Capital?.Record != null && !kingdom.Capital.IsGone() ? kingdom.Capital : null;
        switch (id)
        {
            case "big_cast_coffee":
            case "big_cast_bubble_shield":
                return capital;
        }
        if (Summons.Contains(id) && PureMapMode.Enabled) return null;
        if (id == "summon_living_plants" && (AssetManager.actor_library.get("living_plants")?.units?.Count ?? 0) > 100) return null;
        using ListPool<Realm> enemies = kingdom.GetEnemies();
        if (enemies.Count == 0) return null;
        if (id == "cause_rebellion")
        {
            if (!WorldLaws.Rebellions.IsEnabled() || SecessionGate.Forbids()) return null;
            var cities = new List<City>();
            foreach (Realm enemy in enemies)
                if (enemy?.Record != null && !enemy.IsGone())
                    foreach (City city in enemy.Cities)
                        if (city?.Record != null && !city.IsGone() && !city.IsCapital() && city.hasZones() &&
                            !AncientWarfareCompatibility.OwnsObject(city) && ReligiousTension.CanRevolt(city))
                            cities.Add(city);
            return cities.Count == 0 ? null : cities[Random.Range(0, cities.Count)];
        }
        List<Realm> armed = enemies.Where(enemy => enemy?.Record != null && !enemy.IsGone() && enemy.HasCities()).ToList();
        if (armed.Count == 0) return null;
        Realm target = armed[Random.Range(0, armed.Count)];
        List<City> zoned = target.Cities.Where(city => city?.Record != null && !city.IsGone() && city.hasZones()).ToList();
        return zoned.Count == 0 ? null : zoned[Random.Range(0, zoned.Count)];
    }

    private static Cell RandomTile(City city) => city.Zones.GetRandom()?.getRandomTile();
#endif

    // 效果照原版各仪式(PlotsLibrary.addMagicRites)；原版效果函数要施法者的地方(陨石、雷击记功)不记施法者。
    // target 交回实际落点(魔鬼反噬落到本国都城)
#if EC_PENDING
    private static bool Perform(Realm kingdom, string id, ref City target)
    {
        if (!target.hasZones()) return false;
        switch (id)
        {
            case "summon_meteor_rain":
                for (int i = Random.Range(3, 8); i > 0; i--)
                {
                    Cell tile = RandomTile(target);
                    if (tile != null) Meteorite.spawnMeteoriteDisaster(tile);
                }
                return true;
            case "summon_earthquake":
            {
                Cell tile = RandomTile(target);
                if (tile == null) return false;
                Earthquake.startQuake(tile, EarthquakeType.SmallDisaster);
                return true;
            }
            case "summon_thunderstorm":
            {
                Cell tile = RandomTile(target);
                if (tile == null) return false;
                EmpireWorld.spawnLightningMedium(tile, 0.15f);
                int strikes = Random.Range(5, 13);
                for (int i = 0; i < strikes; i++)
                {
                    Cell strike = Toolbox.getRandomTileWithinDistance(tile, 10);
                    if (strike == null) continue;
                    DelayedActionsManager.addAction(() => EmpireWorld.spawnLightningMedium(strike, 0.15f), Random.Range(0.1f, 0.75f) * i);
                }
                return true;
            }
            case "summon_stormfront":
                return Clouds(target, "cloud_lightning", 5, 15);
            case "summon_hellstorm":
                return Clouds(target, "cloud_fire", 3, 5);
            case "summon_demons":
                // 原版：魔鬼有时反噬，落到施法者自己的城里
                if (Random.value < 0.0666f && kingdom.Capital?.Record != null && kingdom.Capital.hasZones()) target = kingdom.Capital;
                return Summon(kingdom, target, "demon", 5, 10, joinCasters: false);
            case "summon_angles":
                return Summon(kingdom, target, "angle", 3, 7, joinCasters: true);
            case "summon_skeletons":
                // 骷髅法则关着不召(2026-12-08 用户：世界法则不生效)
                if (!EmpireCraft.Core.WorldLaws.AllowSkeleton.IsEnabled()) return false;
                return Summon(kingdom, target, "skeleton", 6, 13, joinCasters: true);
            case "summon_living_plants":
                foreach (Cell field in target.calculated_farm_fields)
                    if (field.hasBuilding()) ActionLibrary.tryToMakeFloraAlive(field.Building, pFullyGrownOnly: false);
                return true;
            case "big_cast_coffee":
                foreach (Person unit in target.getUnits().ToList())
                    if (unit?.Record != null && unit.Alive) unit.addStatusEffect("caffeinated");
                return true;
            case "big_cast_bubble_shield":
                foreach (Person unit in kingdom.getUnits().ToList())
                    if (unit?.Record != null && unit.Alive && unit.isProfession(UnitProfession.Warrior)) unit.addStatusEffect("shield");
                return true;
            case "big_cast_madness":
                foreach (Person unit in target.getUnits().ToList())
                    if (unit?.Record != null && unit.Alive && Random.value < 0.05f) unit.AddTrait("madness");
                return true;
            case "big_cast_slowness":
                foreach (Person unit in target.getUnits().ToList())
                    if (unit?.Record != null && unit.Alive && unit.isProfession(UnitProfession.Warrior)) unit.addStatusEffect("slowness");
                return true;
            case "cause_rebellion":
                return Incite(kingdom, target);
        }
        return false;
    }
#endif

    // 原版：一列云从城的西缘由南往北排开，随风飘过全城
#if EC_PENDING
    private static bool Clouds(City city, string cloud, int min, int max)
    {
        int left = EmpireWorld.Current.Width, bottom = EmpireWorld.Current.Height, top = 0;
        foreach (Cell zone in city.Zones)
        {
            Cell center = zone?.Center;
            if (center == null) continue;
            left = Mathf.Min(left, center.X);
            bottom = Mathf.Min(bottom, center.Y);
            top = Mathf.Max(top, center.Y);
        }
        if (top < bottom) return false;
        int count = Random.Range(min, max + 1);
        int step = (top - bottom) / count;
        for (int i = 0; i < count; i++)
        {
            int x = Mathf.Clamp(left + Random.Range(-7, 8), 0, EmpireWorld.Current.Width - 1);
            Cell tile = EmpireWorld.instance.GetTileSimple(x, bottom + step * i);
            if (tile == null) continue;
            (EffectsLibrary.spawn("fx_cloud", tile, cloud) as Cloud)?.setLifespan(Random.Range(20f, 60f));
        }
        return true;
    }

    private static bool Summon(Realm kingdom, City city, string assetId, int min, int max, bool joinCasters)
    {
        int count = Random.Range(min, max + 1);
        int spawned = 0;
        for (int i = 0; i < count; i++)
        {
            Cell tile = RandomTile(city);
            if (tile == null) continue;
            Person unit = EmpireWorld.Current.Living.createNewUnit(assetId, tile, false, 0f, null, null, true, true, false, joinCasters);
            EffectsLibrary.spawn("fx_spawn", tile);
            if (unit == null) continue;
            spawned++;
            if (!joinCasters || !kingdom.IsCivilized()) continue;
            if (unit.Subspecies != null && unit.Subspecies.isJustCreated()) unit.Subspecies.addTrait("prefrontal_cortex");
            unit.SetRealm(kingdom);
        }
        return spawned > 0;
    }
#endif

    // 煽动叛乱：照模组的举教起事(本城分出来立国、新国奉本城之教，见 ReligiousTension.StartRevolt)
#if EC_PENDING
    private static bool Incite(Realm kingdom, City city)
    {
        if (!ReligiousTension.CanRevolt(city)) return false;
        string cityName = city.GetCityName();
        string history = string.Format(LM.Get("rite_revolt_history"), cityName, kingdom.GetKingdomName(), RiteName("cause_rebellion"));
        return ReligiousTension.StartRevolt(city, "rebellion_reason_rite", history,
            string.Format(LM.Get("rite_revolt_kingdom_name"), cityName),
            string.Format(LM.Get("rite_revolt_war_name"), cityName), history);
    }

    private static string RiteName(string id) => ("plot_" + id).Localize();

    private static void Finish(Realm kingdom, Religion religion, PlotKind rite, City target)
    {
        Transform(religion);
        _rites++;
        bool self = rite.Id is "big_cast_coffee" or "big_cast_bubble_shield";
        string text = self
            ? string.Format(LM.Get("identity_rite_self"), kingdom.GetKingdomName(), religion.Name, RiteName(rite.Id))
            : string.Format(LM.Get("identity_rite"), kingdom.GetKingdomName(), religion.Name, RiteName(rite.Id), target.GetCityName());
        TranslateHelper.LogEventMessage(text, kingdom);
    }
#endif

    // 仪式之后的地貌变形(原版 afterRiteWorldTransform)：盖亚之约没开时，按国教的一条变形教义在全图随机一块陆地上改出一片地貌
#if EC_PENDING
    private static void Transform(Religion religion)
    {
        if (WorldLaws.GaiasCovenant.isEnabled() || religion?.data == null) return;
        List<ReligionTrait> transforms = religion.getTraits().Where(trait => trait != null && trait.group_id == "transformation" &&
                                                                             !string.IsNullOrEmpty(trait.transformation_biome_id)).ToList();
        if (transforms.Count == 0) return;
        ReligionTrait chosen = transforms[Random.Range(0, transforms.Count)];
        TerrainKind high = AssetManager.biome_library.get(chosen.transformation_biome_id)?.getTileHigh();
        TileIsland island = EmpireWorld.Current.islands_calculator?.getRandomIslandGround();
        Cell center = island?.regions != null && island.regions.Count > 0 ? island.getRandomTile() : null;
        if (high == null || center == null) return;
        WorldBehaviourActionBiomes.trySpreadBiomeAround(center, high);
        BrushData brush = Brush.get(2, "special_");
        if (brush?.pos == null || brush.pos.Length == 0) return;
        List<BrushPixelData> pixels = brush.pos.ToList();
        int count = Random.Range((int)(pixels.Count * 0.25f), (int)(pixels.Count * 0.5f));
        for (int i = 0; i < count && pixels.Count > 0; i++)
        {
            int index = Random.Range(0, pixels.Count);
            BrushPixelData pixel = pixels[index];
            pixels.RemoveAt(index);
            Cell tile = EmpireWorld.instance.GetTile(center.X + pixel.x, center.Y + pixel.y);
            if (tile != null) WorldBehaviourActionBiomes.trySpreadBiomeAround(tile, high, pCheckRoad: false, pCheckBonuses: false, pForce: true);
        }
    }
#endif

    #endregion
}
}
