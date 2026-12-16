// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Empires/KingdomFounding.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;

namespace EmpireCraft.Core
{

// 不要实体的建国(2026-12-02 朝堂人物纯数据化第 7 期第 5 步第三段，见 Docs/virtual-people-phase7-2026-12-01.md「7.5 君主改纯数据」)。
// 原版立国(KingdomManager.makeNewCivKingdom / City.makeOwnKingdom)处处要一个实体当立国者：种族、起国名用的文化、位置、
// "谁是君主"都从他身上取。君主改纯数据以后(KingdomRulers.Active)立国者多半没有实体——以前各处为此先落成一个再并回，
// 城里一个实体都没有、又落成不了的就立不成。这里照原版与模组立国补丁的步骤自己拼一遍，立国者只是一个人(PersonView)：
//   Found(城, 人)：某城自成一国(同 City.makeOwnKingdom + CityPatch.makeOwnKingdom)，新君 = 这个人(国官职任上他，不落成)；
//   NewRealm(人, 立国之地)：只立国不带城(同 makeNewCivKingdom + KingdomPatch.NewCivKingdom)，君主由调用方另设。
// 没启用纯数据君主的世界、古战接管的城不走这里(返回空，调用方照旧用实体)；立国者有实体的转回原来的路。
// 各处原来"有实体才立国"的写法不用都改：CityPatch.makeOwnKingdom 在传进来的实体不合用、城里又没人时也转到这里
public static partial class KingdomFounding
{
    // 这座城能不能不要实体就自成一国
    public static bool Available(City seat) =>
        KingdomRulers.Active && seat?.Record != null && !seat.IsGone() && !AncientWarfareCompatibility.OwnsObject(seat);

    // 某城自成一国，founder 为君。founder 有实体的照原来的路(makeOwnKingdom)；没有实体的不落成；
    // 不给人(default)、给的人不在世或没有族谱身份的：本城城主出面，再没有就从本城人口里记一位新人入谱。
    // 不许自立的闸(SecessionGate)照问；受命立国的调用方照旧包 Sanctioned。立不成返回空。
    // 7.6 起各处"落成立国者 → makeOwnKingdom → 没成并回"都改调这里(以前三十来处各写一遍)：
    //   fit：以前落成时的合格条件，只对实体判(有实体的不合格就不立；没有实体的人在纯数据君主的世界里不落成、不判，调用方按人先筛)；
    //   没启用纯数据君主的世界(有小人模式、古战接管的城)给的人没有实体的，照旧这时落成、照 fit 复核，没立成当场并回
    public static Realm Found(City seat, PersonView founder, bool rebellion = false, bool fellApart = false,
        Func<Person, bool> fit = null)
    {
        if (seat?.Record == null || seat.IsGone()) return null;
        Person body = founder.Body;
        if (body != null)
        {
            if (fit != null && !fit(body)) return null;
            // 实体不合立国(非文明种族……)：纯数据君主的世界里按人立；别的照原路，由 CityPatch.makeOwnKingdom 换城里一位文明居民
            if (body.CanFoundCivKingdom() || !Available(seat)) return seat.MakeOwnRealm(body, rebellion, fellApart);
        }
        else if (!Available(seat)) return Embodied(seat, founder, fit, rebellion, fellApart);
        if (!Available(seat)) return null;
        if (SecessionGate.Forbids("立国", $"{seat.Name}(属 {seat.Realm?.Name})")) return null;
        return Raise(seat, founder, rebellion, fellApart);
    }

    // 没启用纯数据君主的世界里，立国者是族谱里没有实体的人：照以前各处的写法落成一下再立，没立成并回人口
    private static Realm Embodied(City seat, PersonView founder, Func<Person, bool> fit, bool rebellion, bool fellApart)
    {
        if (founder.Identity == null) return null;
        Func<Person, bool> able = actor => actor.CanFoundCivKingdom() && (fit == null || fit(actor));
        // 纯净地图(古战接管的城)走 PartyPeople：落成、并回换编号时派系名单跟着
        bool fresh;
        Person body = PureMapMode.Enabled
            ? PartyPeople.Embody(founder, able, out fresh)
            : PersonRef.Take(founder.Identity, able, out fresh);
        if (body == null) return null;
        Realm kingdom = null;
        try
        {
            kingdom = seat.MakeOwnRealm(body, rebellion, fellApart);
        }
        finally
        {
            if (kingdom == null) PartyPeople.Release(body, fresh);
        }
        return kingdom;
    }

    // 城主出面立国(以前各处 CityLeaderSummon.Take → makeOwnKingdom → 没成 Release)：城主这个人，纯数据的不落成。
    // fit 照以前只对实体判；没有实体的城主按人筛：在世、成年、不是哪国之君(当上君主的人不再出来另立一国)
    public static PersonView Leader(City seat)
    {
        PersonView leader = seat?.Record == null ? default : seat.LeaderPerson();
        if (!leader.Exists || !leader.Alive) return default;
        if (leader.Body == null && (!leader.Adult || KingdomRulers.IsRuler(leader))) return default;
        return leader;
    }

    // 另立一国交在位之君兼领(西方封建"一法理一国"，见 PersonalUnionService.InheritTitlesAsUnion)：他本人出面立国、
    // 只在新国君位上挂名(共主兼领，不离旧君位、人不搬家)，本城城主照旧。以前先由城主或新人即位、随即撤下换他兼领，
    // 每块法理多一位即位又退位的过渡之君、一座丢了城主的城。闸照问(受命的调用方包 Sanctioned)
    public static Realm FoundInUnion(City seat, PersonView ruler)
    {
        if (!Available(seat) || !ruler.Exists || !ruler.Alive) return null;
        if (SecessionGate.Forbids("立国", $"{seat.Name}(属 {seat.Realm?.Name})")) return null;
        return Raise(seat, ruler, false, false, union: true);
    }

    // 闸已问过(CityPatch.makeOwnKingdom 转过来的)。union：立国者是别国在位之君，新国由他兼领(见 FoundInUnion)
#if EC_REPLACED // written by hand for this game: see Assets/EmpireCraft/Core/Seams
    internal static Realm Raise(City seat, PersonView founder, bool rebellion, bool fellApart, bool union = false)
    {
        if (!Available(seat)) return null;
        founder = PickFounder(seat, founder);
        if (!founder.Exists) return null;
        PersonKind species = Species(founder, seat, seat.kingdom);
        if (species == null) return null;

        string mood = rebellion ? "just_rebelled" : null;
        if (fellApart) mood = "kingdom_fell_apart";
        Realm origin = seat.kingdom;
        var originValue = rebellion ? seat.GetCityStrategicValue() : default;
        origin?.InvalidateCityValueContext();
        seat.InvalidateCityStrategicValue();
        Empire rebellionOrigin = rebellion ? origin?.GetEmpire() : null;
        seat.removeFromCurrentKingdom();
        // 兼领立国的君主不来这城就任，城主不必让位
        if (!union) seat.removeLeader();

        // 从这里到城挂上新国之间，城已经离了旧国(都城、城主都卸了)：立不成、半路抛错的都把城还回去(见 Restore)，
        // 不留没挂上新国的城。叛乱的统计也等立成了再记
        Realm kingdom = null;
        City pending = CultureService.PendingSeat;
        CultureService.PendingSeat = seat;
        try
        {
            kingdom = NewRealm(founder, seat, species, origin, log: true);
            if (kingdom != null)
            {
                kingdom.copyMetasFromOtherKingdom(origin);
                kingdom.generateColor();
                seat.newForceKingdomEvent(seat.units, seat._boats, kingdom, mood);
                seat.setKingdom(kingdom);
            }
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft] 立国：{seat.data?.name} 自立半路出错，城还给 {origin?.data?.name}：{exception}");
            Restore(seat, origin, kingdom, null);
            return null;
        }
        finally
        {
            CultureService.PendingSeat = pending;
        }
        if (kingdom == null)
        {
            Restore(seat, origin, null, null);
            return null;
        }
        if (rebellion)
        {
            EmpireWorld.Current.game_stats.data.citiesRebelled++;
            EmpireWorld.Current.map_stats.citiesRebelled++;
        }
        seat.switchedKingdom();
        kingdom.setCityMetas(seat);
        // 叛乱自立的取当地之俗(见 CultureService.ApplyLocalCulture)
        if (rebellion) CultureService.ApplyLocalCulture(kingdom, seat);
        kingdom.RememberRebellionOrigin(rebellionOrigin);
        // 立国出身(见 StateModernization)：共和派起事的一立国就是现代政体——立国者没有实体，理念读他的扩展数据
        StateModernization.MarkFounding(kingdom, origin, null, rebellion);
        if (rebellion && Republican(founder)) kingdom.GetOrCreate().modern_origin = 1;
        if (rebellion) kingdom.SetRebellionOriginCityValue(originValue);
        if (rebellion) PettyRebellion.Mark(kingdom, origin);
        if (rebellion) SecessionSpread.Spread(kingdom, seat, origin);
        kingdom.InvalidateCityValueContext();
        seat.InvalidateCityStrategicValue();

        // 新君：人搬到立国之城(没有实体的人，国随所在城走)，国官职任上他。原版这时还没有都城(等都城检查下一轮定)，
        // 这里当场定在立国之城——没有实体的君主要有个落脚处
        if (kingdom.capital == null) kingdom.setCapital(seat);
        if (union) PersonalUnionService.CrownInUnion(kingdom, founder);
        else Crown(kingdom, founder, seat);
        return kingdom;
    }
#endif

    // 立国半路没成(新国没建出来，或建出来了、城还没挂上就抛了错)：城还给原主——立国一开头就 removeFromCurrentKingdom、removeLeader，
    // 旧国的都城若是这座城已被清掉；已被带进新国的人(连立国者)领回旧国；推迟的就任作废(见 KingdomRulers.NewCivRealm)。
    // 没建成的空国没有城、没有人，留给原版照常清掉。带实体立国的(CityPatch.makeOwnKingdom、Empire.SetEnfeoff)也用它
    internal static void Restore(City seat, Realm origin, Realm failed, Person founder)
    {
        KingdomRulers.DropFounding(failed);
        try
        {
            if (origin?.Record == null || origin.IsGone()) return;
            if (seat?.Record != null && !seat.IsGone())
            {
                if (seat.Realm != origin)
                {
                    seat.SetKingdom(origin);
                    seat.SwitchedKingdom();
                }
                if (origin.Capital == null) origin.SetCapital(seat);
            }
            if (failed == null) return;
            if (failed.People != null)
                foreach (Person unit in new global::System.Collections.Generic.List<Person>(failed.People))
                    if (unit?.Record != null && !unit.IsGone() && unit.Realm == failed) unit.SetRealm(origin);
            if (founder?.Record != null && !founder.IsGone() && founder.Realm == failed) founder.SetRealm(origin);
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft] 立国：还城失败 {exception.Message}");
        }
    }

    // 立国者任君(不落成)：任不上的(在押……)留空位，王位检查下一轮照常补
    public static bool Crown(Realm kingdom, PersonView founder, City seat)
    {
        if (kingdom?.Record == null || !founder.Exists || !founder.Alive) return false;
        // 他原是哪座城的城主：城主之位空出来，不兼着当国君
        City led = CityLeaders.CityOf(founder);
        if (led != null) CityLeaders.Vacate(led);
        // 他原是别国在位之君：那边先出缺，立国是改当新国之君(同有实体那条路的 KingdomRulers.CompleteFounding)。
        // 不然 Appoint 当他共主兼领，只在新国挂名、主位还记在旧国；要兼领的走 FoundInUnion
        if (KingdomRulers.IsRuler(founder))
        {
            KingdomRulers.VacateFormer(founder, kingdom);
            // 卸任换了一份视图(官身变了)：按族谱身份重新取
            if (founder.Body == null && founder.Identity != null) founder = PersonView.Of(founder.Identity);
            if (!founder.Exists || !founder.Alive) return false;
        }
        if (seat?.Record != null && !seat.IsGone()) founder.MoveTo(seat);
        bool crowned = KingdomRulers.Appoint(kingdom, founder);
        if (!crowned) LogService.LogInfo($"[EmpireCraft] 立国：{founder.Name} 没能任 {kingdom.Name} 之君，君位暂缺");
        return crowned;
    }

    // 只立国、不带城(穿越、剧本、流亡这类先有国后有城的；城自立走 Found)：新国对象、种族、国名、颜色旗帜、文化政体。
    // 不设君主(调用方 Crown / KingdomRulers.Appoint)、不入帝国。where：立国之地(取文化、定位置；可空)
#if EC_PENDING
    public static Realm NewRealm(PersonView founder, City where, PersonKind species = null, Realm origin = null, bool log = true)
    {
        species ??= Species(founder, where, origin);
        if (species == null || string.IsNullOrEmpty(species.kingdom_id_civilization)) return null;
#if EC_SERVER
        // 独立核心：替身层的立国不传人也成立(种族照给的王国资产)
        Realm kingdom = EmpireWorld.Current.kingdoms.makeNewCivKingdom(null, species.kingdom_id_civilization, false);
        if (kingdom == null) return null;
        kingdom.data.original_actor_asset = species.id;
        string realmName = RealmName(founder, where, origin, species, kingdom.Key);
        if (!string.IsNullOrWhiteSpace(realmName)) kingdom.setName(realmName);
#else
        EmpireWorld.Current.game_stats.data.kingdomsCreated++;
        EmpireWorld.Current.map_stats.kingdomsCreated++;
        Realm kingdom = EmpireWorld.Current.LiveRealms.newObject();
        // 同原版 Realm.newCivKingdom，只是种族、起名的文化不从实体身上取
        kingdom.Asset = AssetManager.kingdoms.get(species.kingdom_id_civilization);
        kingdom.Record.SpeciesId = species.Id;
        kingdom.setName(RealmName(founder, where, origin, species, kingdom.Key));
        kingdom.Record.name_culture_id = kingdom.Culture?.Key ?? -1L;
        kingdom.generateNewMetaObject();
#endif
        AfterNewCiv(kingdom, founder, where, species);
        if (where?.Record != null && !where.IsGone()) kingdom.Location = where.Center;
        if (log) WorldLog.logNewKingdom(kingdom);
        return kingdom;
    }
#endif

    // 模组挂在原版 newCivKingdom 上的后续(KingdomPatch.NewCivKingdom)，立国者按人
#if EC_PENDING
    private static void AfterNewCiv(Realm kingdom, PersonView founder, City seat, PersonKind species)
    {
        KingdomPatch.RepairKingdomAsset(kingdom);
        kingdom.RememberInitialRandomKingdomName();
        kingdom.SetLevel(4);
        kingdom.SetEmpireID(-1L);
        ApplyFounderCulture(kingdom, founder, seat, species);
        // 国号按立国者的原版文化起，文化定下后不合的按本国文化重起(见 NameCultureRepair)
        NameCultureRepair.RepairKingdom(kingdom);
        Regime regime = kingdom.GetRegime();
        if (regime == null)
        {
            kingdom.SetRegimeType(RegimeType.Feudalism);
            kingdom.LoadRegime();
            regime = kingdom.GetRegime();
        }
        if (regime == null) return;
        regime.SetAllowDiplomacy(true);
        regime.SetAllowArmy(true);
        CultureService.RepairDefaultRegime(kingdom);
    }
#endif

    // 同 CultureService.ApplyFounderCulture(kingdom, 实体, preferDeJure: true)：立国之地锁定了文化的取当地，
    // 否则按立国之城的法理文化，没有法理才看立国者本人(他的文化 → 他所在城的主文化 → 种族的默认文化)
    private static void ApplyFounderCulture(Realm kingdom, PersonView founder, City seat, PersonKind species)
    {
        string culture = founder.Exists ? CultureService.GetPersonCulture(founder) : "";
        if (!CultureService.IsValidCulture(culture) && founder.Identity != null) culture = founder.Identity.culture;
        if (!CultureService.IsValidCulture(culture) && founder.Exists && founder.City != null)
            culture = CultureService.GetMainCulture(founder.City, initialize: false);
        if (!CultureService.IsValidCulture(culture)) culture = OverallHelperFunc.GetCultureFromSpecies(species?.Id);
        seat ??= CultureService.PendingSeat ?? kingdom.Capital ?? (founder.Exists ? founder.City : null);
        if (seat?.Record != null && !seat.IsGone() && CultureService.IsCityMainCultureLocked(seat))
        {
            string local = CultureService.GetMainCulture(seat, initialize: false);
            if (CultureService.IsValidCulture(local)) culture = local;
        }
        else if (seat?.Record != null && !seat.IsGone())
        {
            string deJure = CultureService.GetEffectiveTitleCulture(seat.GetTitle());
            if (CultureService.IsValidCulture(deJure)) culture = deJure;
        }
        if (!CultureService.IsValidCulture(culture)) return;
        CultureService.SetRealmCulture(kingdom, culture, updatePoliticalSystem: true);
    }

    // 立国者：给的人在世、有族谱身份就用他；否则本城城主(不是哪国之君的)；再没有，从本城人口里记一位新人入谱(同补官，见 PersonRecruit)
    internal static PersonView PickFounder(City seat, PersonView founder)
    {
        if (founder.Exists && founder.Alive && (founder.Body != null || founder.Identity != null)) return founder;
        PersonView leader = seat.LeaderPerson();
        if (leader.Exists && leader.Alive && leader.Identity != null && !KingdomRulers.IsRuler(leader)) return leader;
        PersonalClanIdentity fresh = PersonRecruit.Record(seat, PersonRecruit.Kind.Scholar);
        return fresh == null ? default : PersonView.Of(fresh);
    }

    // 种族：立国者的(族谱记着)，其次立国之城、旧国的开国种族；都得是能立文明国家的种族
#if EC_PENDING
    private static PersonKind Species(PersonView founder, City seat, Realm origin)
    {
        return Civ(founder.Body?.Asset?.Id) ?? Civ(founder.Identity?.species) ?? Civ(seat?.Record?.original_actor_asset) ??
               Civ(seat?.Realm?.Record?.SpeciesId) ?? Civ(origin?.Record?.SpeciesId) ?? Civ("human");
    }

    private static PersonKind Civ(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        PersonKind asset = AssetManager.actor_library.get(id);
        string realm = asset?.kingdom_id_civilization;
        return !string.IsNullOrEmpty(realm) && AssetManager.kingdoms.dict.TryGetValue(realm, out KingdomAsset kind) && kind.civ
            ? asset
            : null;
    }
#endif

    // 国名：原版照立国者的原版文化起(专名数据或名字模板，没有文化用种族的模板)；这里文化取立国者记着的、立国之城的、旧国的
#if EC_PENDING
    private static string RealmName(PersonView founder, City seat, Realm origin, PersonKind species, long kingdomId)
    {
#if EC_SERVER
        // 独立核心没有原版的起名器：先借立国之城、立国者的名字(同替身层立国用立国者名)，文化定下后 NameCultureRepair 重起
        return seat?.data?.name ?? founder.Name ?? "";
#else
        try
        {
            long seed = kingdomId + EmpireWorld.Current.map_stats.life_dna + EntityKind.Realm.GetHashCode();
            Culture culture = founder.Body?.Culture;
            if (culture == null)
            {
                long id = founder.Record?.culture ?? -1L;
                culture = id > 0 ? EmpireWorld.Current.Cultures?.Get(id) : null;
            }
            if (culture?.data == null || culture.IsGone()) culture = seat?.Culture ?? origin?.Culture;
            string template = null;
            if (culture?.data != null && !culture.IsGone())
            {
                NameParts names = culture.GetOnomasticData(EntityKind.Realm);
                if (names != null) return names.GenerateName(Sex.None, 0, seed);
                template = culture.getNameTemplate(EntityKind.Realm);
            }
            if (string.IsNullOrEmpty(template)) template = species.getNameTemplate(EntityKind.Realm);
            return NameGenerator.getName(template, Sex.None, false, null, seed);
        }
        catch (Exception e)
        {
            // 起名只是门面：起不出来先借立国之城的名字，文化定下后 NameCultureRepair 会重起
            LogService.LogWarning($"[EmpireCraft] 立国起名失败：{e.Message}");
            return seat?.Name ?? founder.Name ?? "";
        }
#endif
    }
#endif

    // 立国者是不是共和派(起事立国的出身，见 StateModernization.MarkFounding)：没有实体的读扩展数据里的理念
    private static bool Republican(PersonView founder)
    {
        if (founder.Body != null) return ModernizationRules.Republican(IdeologyPopulationSystem.Get(founder.Body));
        string saved = founder.Id > 0 ? PersonExtras.Get(founder.Id)?.personal_ideology : null;
        return !string.IsNullOrEmpty(saved) && Enum.TryParse(saved, out PartyIdeology ideology) &&
               ModernizationRules.Republican(ideology);
    }
}
}
