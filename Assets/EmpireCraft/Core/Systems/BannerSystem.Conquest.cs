// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Polities/Banners/BannerSystem.Conquest.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;
using Vector2 = EmpireCraft.Core.EcVector2;
using Random = EmpireCraft.Core.EcRandom;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 入关三政(用户 2026-11-06 选"入关三政自动化")：八旗多元制的王朝入关(都城移进属地文化之城)以后，按时间表自己颁行，
// 不再只靠剧本事件(剧本事件做过的算数，不重复)。时间表见 BannerRules：
//   · 跑马圈地：入关后第 1、3、5 年各圈一次，圈京畿(都城与近旁属地之城)；二十五年后永停圈地，退还一半旗地；
//   · 剃发易服：入关次年颁行——属地之民大怨，属地之城十五年里渐渐服帖；面上归顺，融合 +5，属地正统 -10，本族正统 +5；
//   · 逃人法：入关第二年颁行，四十年后天下无事放宽(撤法，百姓又能迁徙)。
public static partial class BannerSystem
{
    private const float QueuePeasantGrievance = 10f, QueueLandlordGrievance = 6f, QueueOfficerGrievance = 4f;
    private const int QueueIntegration = 5, QueueCentralLegitimacy = 10, QueueRulingLegitimacy = 5;
    private const float StopPeasantRelief = 10f, StopLandlordRelief = 5f, StopAnnexationRelief = 10f, RelaxPeasantRelief = 5f;

    // 入关：都城是属地文化一系的城，又不是旗下旧地。辽东的城多是汉民，以前清开局坐盛京就算入关了，
    // 头几年在辽东跑马圈地、剃发易服、颁逃人法，自家几座城怨声载道
    private static bool Entered(Empire empire)
    {
        City capital = empire.CoreKingdom?.Capital;
        if (capital?.Record == null || capital.IsGone() || capital.GetOrCreate().banner_home) return false;
        return CultureService.SameKin(CultureService.GetMainCulture(capital, initialize: false),
            CompositeEmpireService.GetInstitutionalCulture(empire));
    }

    // 入关前的禁旅八旗自备鞍马器械、以旗地为生，出征只领行粮，军饷按 BannerRules.PreEntryUpkeep 折算(见 FormationSystem.UpkeepFactor、
    // CorpsSystem 量入为出)；入关以后照禁旅八旗的饷。以前清在关外也按禁旅八旗的饷(一般军的 1.4 倍)养兵，辽东几城的税养不起，
    // 战时军费系数只有两三成，兵额一路缩编
    // 外藩(编旗王朝治下别的游牧文化的成员国，见 LeagueBound)随八旗出征，自备鞍马、不领饷：兵额不看国库，也不记欠饷
    // (用户 2026-11-09 "清军还是应该人数再多点"；以前漠南诸部收入为零，军费系数 0，一兵都征不起)
    public static bool SelfSupplied(Realm kingdom) => LeagueBound(kingdom);

    public static float PayFactor(Realm kingdom)
    {
        Realm core = CoreOf(kingdom);
        if (core?.Record == null || core.IsGone() || !Organized(core)) return 1f;
        double entered = core.GetOrCreate().banner_entered_at;
        return BannerRules.EntryPay(entered < 0d ? -1f : YearsSince(entered));
    }

    private static float YearsSince(double at) => at < 0d ? -1f : (float)GameClock.YearsSince(at);

    private static void ConquestYearly(Empire empire, Realm core, KingdomExtension.KingdomExtraData extra)
    {
        if (extra.banner_entered_at < 0d)
        {
            if (!Entered(empire)) return;
            extra.banner_entered_at = GameClock.Now;
            LogService.LogInfo($"[EmpireCraft][八旗] {empire.GetEmpireName()} 入关，都城 {core.Capital?.GetCityName()}");
        }
        float years = YearsSince(extra.banner_entered_at);
        if (BannerRules.EncloseDue(extra.banner_enclosures, years, extra.banner_enclosure_stopped))
        {
            int done = Enclose(core, EnclosureTargets(empire, core));
            if (done > 0)
                Announce(empire, core, string.Format(LM.Get("banner_enclosure_history"), empire.GetEmpireName(), done));
            else extra.banner_enclosures++;    // 京畿已圈到头，这一次算过了
        }
        if (BannerRules.QueueDue(years, extra.banner_queue_at >= 0d)) IssueQueue(empire, core, extra);
        if (BannerRules.LawDue(years, extra.banner_fugitive_law, extra.banner_law_relaxed))
        {
            EnactFugitiveLaw(core);
            Announce(empire, core, string.Format(LM.Get("banner_law_history"), empire.GetEmpireName()));
        }
        if (BannerRules.StopDue(years, extra.banner_enclosure_stopped)) StopEnclosure(empire, core, extra);
        if (BannerRules.RelaxDue(years, extra.banner_fugitive_law, extra.banner_law_relaxed, core.HasEnemies()))
            RelaxFugitiveLaw(empire, core, extra);
        Defections(empire, core);
    }

    // 望风降附(见 BannerRules.DefectChance)：带着城和兵整个归进本帝国，像吴三桂那样当藩
    private static void Defections(Empire empire, Realm core)
    {
        if (EmpireWorld.Current?.LiveRealms == null || empire == null || empire.IsGone()) return;
        int done = 0;
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.ToList().OrderBy(_ => Random.value))
        {
            if (done >= BannerRules.DefectMaxPerYear) break;
            if (!DefectCandidate(empire, core, kingdom)) continue;
            float pressure = ScenarioEventSystem.ConquestPressure(core, CultureService.GetRealmCulture(kingdom));
            if (Random.value >= BannerRules.DefectChance(pressure)) continue;
            foreach (Realm member in empire.kingdoms_list.ToList())
                if (member?.Record != null && !member.IsGone()) DiplomacyActions.EndWars(member, kingdom);
            empire.join(kingdom, true, pForce: true, pLegitimacyTransfer: true);
            if (kingdom.GetEmpire() != empire) continue;
            done++;
            EmpireCraft.Core.EmpireCraftKingdomBehCheckKingdomType.SyncKingdomStatus(kingdom);
            string text = string.Format(LM.Get("scenario_rally_history"), kingdom.GetKingdomName(), core.GetKingdomName(), empire.GetEmpireName());
            Announce(empire, core, text);
            LogService.LogInfo($"[EmpireCraft][绿营] 望风降附：压力 {pressure:P0}，{kingdom.GetKingdomName()} 带 {kingdom.Cities.Count} 城、" +
                               $"{CorpsSystem.Of(kingdom).Sum(corps => corps.strength):0} 兵归 {empire.GetEmpireName()}");
        }
    }

    private static bool DefectCandidate(Empire empire, Realm core, Realm kingdom)
    {
        if (kingdom?.Record == null || kingdom.IsGone() || !kingdom.IsCivilized() || !kingdom.HasRulerPerson() || (kingdom.Cities?.Count ?? 0) == 0) return false;
        Empire own = kingdom.GetEmpire();
        // 本帝国的、编旗的、称了帝的(明廷、大顺)不降；起兵领头人还在的流寇、殖民地、穿越者不降
        if (own == empire || own != null && own.CoreKingdom == kingdom || Organized(CoreOf(kingdom))) return false;
        if (ScenarioEventSystem.LedByRebelFounder(kingdom) || ColonySystem.IsColony(kingdom) ||
            TransmigrantSystem.IsTransmigrant(kingdom)) return false;
        // 比的是这一家自己的国力(WarSituation.Power 给帝国成员算的是整个帝国，明的一省就成了全明，永远不降)和本帝国全体
        if (!FrontSystem.Hostile(kingdom, core) || kingdom.GetNationalPower() >= WarSituation.Power(empire)) return false;
        // 挨着本帝国的地盘
        return kingdom.Cities.Any(city => city?.NeighbourCities != null &&
                                          city.NeighbourCities.Any(next => next?.Realm != null && next.Realm.GetEmpire() == empire));
    }

    private static void Announce(Empire empire, Realm core, string text)
    {
        empire.RecordHistory(directContent: text, kingdomId: core.Key);
        TranslateHelper.LogEventMessage(text, core);
    }

    // 京畿：都城与近旁的属地文化之城(只挑核心直辖的)
    private static List<City> EnclosureTargets(Empire empire, Realm core)
    {
        City capital = core.Capital;
        if (capital?.Record == null) return new List<City>();
        string institutional = CompositeEmpireService.GetInstitutionalCulture(empire);
        Vector2 at = capital.Center;
        return (core.Cities ?? new List<City>())
            .Where(city => city?.Record != null && !city.IsGone() && !city.GetOrCreate().banner_home &&
                           city.GetOrCreate().banner_land < BannerRules.EnclosureCap &&
                           CultureService.SameKin(CultureService.GetMainCulture(city, initialize: false), institutional))
            .OrderBy(city => (city.Center - at).sqrMagnitude)
            .Take(BannerRules.EnclosureCities)
            .ToList();
    }

    // 剃发易服
    private static void IssueQueue(Empire empire, Realm core, KingdomExtension.KingdomExtraData extra)
    {
        extra.banner_queue_at = GameClock.Now;
        ClaimPolicySystem.AddGrievance(empire, SocialClass.Peasant, QueuePeasantGrievance);
        ClaimPolicySystem.AddGrievance(empire, SocialClass.Landlord, QueueLandlordGrievance);
        ClaimPolicySystem.AddGrievance(empire, SocialClass.Officer, QueueOfficerGrievance);
        empire.data.composite_integration = Mathf.Clamp(empire.data.composite_integration + QueueIntegration, 1, 100);
        empire.data.central_plains_legitimacy = Mathf.Clamp(empire.data.central_plains_legitimacy - QueueCentralLegitimacy, 0, 100);
        empire.data.ruling_tradition_legitimacy = Mathf.Clamp(empire.data.ruling_tradition_legitimacy + QueueRulingLegitimacy, 0, 100);
        Announce(empire, core, string.Format(LM.Get("banner_queue_history"), empire.GetEmpireName()));
    }

    // 剃发易服以后属地之城不服(见 CityStabilitySystem)
    public static float QueueStabilityLoss(City city)
    {
        Empire empire = city?.Realm?.GetEmpire();
        if (empire == null || !Practices(empire)) return 0f;
        double at = empire.CoreKingdom.GetOrCreate().banner_queue_at;
        if (at < 0d) return 0f;
        if (!CultureService.SameKin(CultureService.GetMainCulture(city, initialize: false), CompositeEmpireService.GetInstitutionalCulture(empire)))
            return 0f;
        return BannerRules.QueueStability(YearsSince(at));
    }

    // 永停圈地，退还一半旗地
    private static void StopEnclosure(Empire empire, Realm core, KingdomExtension.KingdomExtraData extra)
    {
        extra.banner_enclosure_stopped = true;
        int returned = 0;
        foreach (City city in CitiesOf(empire).ToList())
        {
            var cityExtra = city.GetOrCreate();
            if (cityExtra.banner_land <= 0f) continue;
            cityExtra.banner_land *= BannerRules.StopReturnShare;
            returned++;
        }
        ClaimPolicySystem.AddGrievance(empire, SocialClass.Peasant, -StopPeasantRelief);
        ClaimPolicySystem.AddGrievance(empire, SocialClass.Landlord, -StopLandlordRelief);
        empire.data.maladies ??= new Dictionary<string, float>();
        empire.data.maladies.TryGetValue("annexation", out float annexation);
        empire.data.maladies["annexation"] = Mathf.Clamp(annexation - StopAnnexationRelief, 0f, 100f);
        Announce(empire, core, string.Format(LM.Get("banner_enclosure_stopped_history"), empire.GetEmpireName(), returned));
    }

    // 放宽逃人法：撤法，百姓又能迁徙
    private static void RelaxFugitiveLaw(Empire empire, Realm core, KingdomExtension.KingdomExtraData extra)
    {
        extra.banner_fugitive_law = false;
        extra.banner_law_relaxed = true;
        foreach (Realm kingdom in empire.kingdoms_list?.ToList() ?? new List<Realm>())
        {
            if (kingdom?.Record == null || kingdom.IsGone()) continue;
            kingdom.GetOrCreate().fugitive_household_law_enacted = false;
            kingdom.GetRegime()?.laws?.Remove(LawType.逃人法);
        }
        ClaimPolicySystem.AddGrievance(empire, SocialClass.Peasant, -RelaxPeasantRelief);
        Announce(empire, core, string.Format(LM.Get("banner_law_relaxed_history"), empire.GetEmpireName()));
    }
}
}
