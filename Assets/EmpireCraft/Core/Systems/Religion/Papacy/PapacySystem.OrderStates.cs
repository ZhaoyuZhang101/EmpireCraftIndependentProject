// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Religion/Papacy/PapacySystem.OrderStates.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 骑士团国(用户 2026-12-13 "十字军剧本里面我好像没看到圣战的骑士领")：
//   · 类别自成一类(Feudalism_order_state)，君主称大团长，国名就是骑士团的名号；
//   · 大团长就是国君。君位出缺由团中兄弟推举，不传子孙、不立储；
//   · 同教圣战必定响应；
//   · 剧本可以开局就摆(polity 的 knights、orders)：前者本身是骑士团国，后者驻在该国；
//   · 亡国后照没有国的骑士团处置：迁去教廷，没有教廷就解散。
// 剧本里握有圣地的罗马一线小国开局就立成教宗国：本文化还是共和、元首制时，圣地之主一直是城邦，永远成不了教宗国。
public static partial class PapacySystem
{
    private const float OrderPeopleShare = 0.004f, OrderPeopleMin = 500f;

    public static Realm OrderState(KnightOrderData order)
    {
        Realm state = order?.state_kingdom_id >= 0 ? EmpireWorld.Current.RealmByKey(order.state_kingdom_id) : null;
        return state?.Record != null && !state.IsGone() && !state.IsWild ? state : null;
    }

    // 这一国是哪个骑士团立的(不是骑士团国为空)
    public static KnightOrderData OrderOf(Realm kingdom)
    {
        if (kingdom?.Record == null || kingdom.IsGone() || !kingdom.HasReligion()) return null;
        List<KnightOrderData> orders = kingdom.Religion?.GetOrCreate().Orders;
        if (orders == null || orders.Count == 0) return null;
        foreach (KnightOrderData order in orders)
            if (!order.dissolved && order.state_kingdom_id == kingdom.Key) return order;
        return null;
    }

    public static bool IsOrderState(Realm kingdom) => OrderOf(kingdom) != null;

    // 君位靠推举、不立储的教会之国：骑士团国、教宗国
    public static bool ElectsRuler(Realm kingdom) => IsOrderState(kingdom) ||
        kingdom?.Record != null && !kingdom.IsGone() && kingdom.GetKingdomType() == KingdomType.Feudalism_papal_state && !kingdom.IsEmpire() &&
        kingdom.HasReligion() && ReligionFaith.IsPapal(kingdom.Religion) && Papacy(kingdom.Religion) == kingdom;

    // 一支骑士团军的兵额：本教人口的千分之四。真实地图人口按比例缩过，定死两万人会比一国的兵还多
    private static float OrderPeople(Religion religion) =>
        Mathf.Clamp(EmpireWorld.Current.Cities.Where(city => city?.Record != null && !city.IsGone() && city.Religion == religion)
            .Sum(CityPopulationSystem.GetTotal) * OrderPeopleShare, OrderPeopleMin, OrderCorpsPeople);

    // 大团长出缺：团中推举兵略最好的一位；城里没有合用的，从本教各城来投的骑士里出一位
    public static bool TryElectGrandMaster(Realm kingdom)
    {
        try
        {
            KnightOrderData order = OrderOf(kingdom);
            if (order == null || kingdom.HasRulerPerson() || kingdom.Capital == null || kingdom.IsEmpire()) return false;
            bool fresh = false;
            Person pick = kingdom.People.ToList().Where(actor => actor?.Record != null && !actor.IsGone() && actor.Alive && actor.IsAdult() &&
                    actor.IsMale() && !actor.IsRulerPerson() && CityLeaders.CityOf(actor) == null && actor.IsFitToRule() &&
                    !CityPopulationSystem.IsVehicle(actor))
                .OrderByDescending(actor => actor.Warfare).FirstOrDefault() ??
                         (RoleRecruit.Active ? RoleRecruit.Embody(RecruitBrother(kingdom), out fresh) : RoleRecruit.Body(kingdom.Capital, kingdom, out fresh));
            if (pick == null) return false;
            if (pick.City != kingdom.Capital) pick.JoinCity(kingdom.Capital);
            GraceEdictService.Crown(kingdom, pick);
            PersonView seated = PersonView.Of(pick);
            if (!KingdomRulers.IsRulerOf(seated, kingdom))
            {
                PersonRef.Release(pick, fresh);
                return false;
            }
            if (pick.Religion != kingdom.Religion) pick.SetReligion(kingdom.Religion);
            SeatGrandMaster(order, seated);
            string text = string.Format(LM.Get("knight_order_elected_history"), order.name, pick.FullName());
            ReligionChronicle.Record(kingdom.Religion, ReligionChronicle.KindHolyWar, text);
            TranslateHelper.LogEventMessage(text, kingdom);
            pick.RecordPersonalHistory(string.Format(LM.Get("knight_order_master_history"), order.name));
            LogService.LogInfo($"[EmpireCraft][骑士团] {text}");
            return true;
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft][骑士团] 推举大团长失败: {exception.Message}");
            return false;
        }
    }

    // 来投的骑士：骑士团从本教各国招人，不是驻地的土著(圣地的城里多是异文化的百姓)。记进族谱，住到驻在国都城
    private static PersonView RecruitBrother(Realm host)
    {
        string culture = CultureService.GetRealmCulture(host);
        bool Kin(PopGroup group) => group.culture == culture && group.Background >= 1f && !string.IsNullOrEmpty(group.species);
        List<City> homes = EmpireWorld.Current.Cities.Where(city => city?.Record != null && !city.IsGone() && city.Religion == host.Religion &&
                                                            CultureService.GetMainCulture(city) == culture).ToList();
        for (int attempt = 0; attempt < 6 && homes.Count > 0; attempt++)
        {
            City home = homes[EcRandom.Range(0, homes.Count)];
            PopGroup group = CityPopulationSystem.DrawBackground(home, Kin);
            PersonView brother = group == null ? default : RoleRecruit.Record(home, PersonRecruit.Kind.Soldier, group);
            if (brother.Identity == null) continue;
            if (home != host.Capital) brother.MoveTo(host.Capital);
            return brother;
        }
        return RoleRecruit.Record(host.Capital, PersonRecruit.Kind.Soldier);
    }

    // 兵也从本教各城来投：按人口分摊，一城至多出百分之一，先住到驻地再编进军里。以前只从驻在国抽，一座城的骑士团国开局就被抽空
    private const float VolunteerShare = 0.01f;

    private static void Volunteers(Religion religion, City seat, float amount)
    {
        if (seat?.Record == null || amount <= 0f || !CityPopulationSystem.AbstractPopulationEnabled) return;
        List<(City city, float people)> homes = EmpireWorld.Current.Cities.Where(city => city?.Record != null && !city.IsGone() && city != seat &&
            city.Religion == religion).Select(city => (city, CityPopulationSystem.GetTotal(city))).ToList();
        float total = homes.Sum(home => home.Item2);
        if (total <= 0f) return;
        float share = Mathf.Min(VolunteerShare, amount / total);
        foreach ((City city, float people) in homes)
        {
            PopGroup group = CityPopulationSystem.DrawBackground(city, candidate => candidate.social_class != SocialClass.Slave &&
                                                                                    candidate.social_class != SocialClass.Noble);
            if (group == null || string.IsNullOrEmpty(group.species)) continue;
            float moved = CityPopulationSystem.RemoveBackground(group, people * share);
            if (moved > 0f) CityPopulationSystem.AddBackground(seat, group.social_class, group.culture, group.species, group.ideology, moved);
        }
    }

    private static void SeatGrandMaster(KnightOrderData order, PersonView person)
    {
        order.grand_master_id = person.Id;
        order.grand_master_identity = person.Identity?.id ?? -1L;
    }

    // 立成骑士团国：国名就用团名，国君即大团长
    private static void Proclaim(KnightOrderData order, Realm state)
    {
        order.state_kingdom_id = order.host_kingdom_id = state.Key;
        state.Name = order.name;
        state.SetCustomCountryName(order.name);
        state.SetCustomCountrySuffix("");
        ForceFeudal(state);
        SeatGrandMaster(order, state.RulerPerson());
    }

    // 国没了、改奉别教了：不再是骑士团国
    private static void CheckOrderState(Religion religion, KnightOrderData order)
    {
        if (order.state_kingdom_id < 0) return;
        Realm state = OrderState(order);
        if (state != null && state.Religion == religion) return;
        state?.SetCustomCountryName("");
        order.state_kingdom_id = -1L;
    }

    // 教会之国一律封建制、政教合一；本文化的政体不是封建制的(共和、元首制)按手选记下，免得又被文化政体带回去
    private static void ForceFeudal(Realm kingdom)
    {
        if (kingdom.GetRegime()?.type != RegimeType.Feudalism)
        {
            kingdom.SetRegimeType(RegimeType.Feudalism);
            kingdom.GetOrCreate().regime_manually_selected = true;
            kingdom.LoadRegime();
            kingdom.SystemChange();
        }
        Regime regime = kingdom.GetRegime();
        if (regime?.options != null && regime.options.ContainsKey("option_religion_type")) regime.SetReligionLevel(ReligionLevel.High);
        EmpireCraftKingdomBehCheckKingdomType.SyncKingdomStatus(kingdom);
    }

    #region 剧本

    // 开局就在的骑士团：own 为真时这一国本身就是骑士团国，否则只是驻在这一国
    public static void SeatScenarioOrder(Realm kingdom, string name, bool own)
    {
        Religion religion = kingdom?.Religion;
        if (kingdom?.Record == null || kingdom.IsGone() || string.IsNullOrWhiteSpace(name) || religion?.data == null ||
            !ReligionFaith.FoundsOrders(religion))
        {
            LogService.LogInfo($"[EmpireCraft][骑士团] {name} 没摆成：{kingdom?.GetKingdomName() ?? "无国"} 所奉 {religion?.Name ?? "无"} 不立骑士团");
            return;
        }
        ReligionExtension.ReligionExtraData data = religion.GetOrCreate();
        data.Orders ??= new List<KnightOrderData>();
        var order = new KnightOrderData
        {
            id = RecordIds.Next(),
            name = name,
            host_kingdom_id = kingdom.Key,
            founded_at = GameClock.Now,
            // 够养一两支军
            treasury = (long)(CityStabilityRules.CorpsAnnual(OrderPeople(religion), false) * 5d)
        };
        data.Orders.Add(order);
        if (own) Proclaim(order, kingdom);
        else PickGrandMaster(order, kingdom);
        LogService.LogInfo($"[EmpireCraft][骑士团] 开局 {name}：{(own ? "自有其国" : "驻" + kingdom.GetKingdomName())}，大团长 {GrandMasterName(order)}");
    }

    public static void SeatPapalStates()
    {
        foreach (Religion religion in EmpireWorld.Current.Religions.ToList())
        {
            if (religion?.data == null || religion.IsGone() || !ReligionFaith.IsPapal(religion) || !HasSee(religion)) continue;
            Realm holder = Papacy(religion);
            if (holder == null || holder.IsEmpire() || holder.IsInEmpire() || holder.Capital != HolyCity(religion) ||
                holder.GetRegime()?.type is not (RegimeType.ClassicalRepublic or RegimeType.Feudalism) ||
                InstitutionSystem.GetCultureLine(CultureService.GetRealmCulture(holder)) != Line) continue;
            ForceFeudal(holder);
            LogService.LogInfo($"[EmpireCraft][教廷] 开局 {holder.GetKingdomName()} 立为 {holder.GetKingdomType()}");
        }
    }

    #endregion

    #region 圣战由谁领兵

    // 教廷号召、够得着敌国的同教之国领兵：教廷自己与敌国接壤或隔海相望就自己领；够不着的，由同教里够得着的最强一国领。
    // 以前教廷够不着就作罢，罗马离圣地几千里，收复圣地的圣战一次也发不出来
    private static Realm CrusadeLeader(Religion religion, Realm caller, Realm target, out War standing)
    {
        standing = null;
        if (caller == null || target == null || caller == target) return null;
        if (StraitReach.Within(caller, target) && !caller.IsAtWarWith(target)) return caller;
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.Where(kingdom => kingdom?.Record != null && !kingdom.IsGone() && !kingdom.IsWild &&
                     kingdom.Religion == religion && ModRealm(kingdom) == kingdom && kingdom != target && !FollowsAntipope(kingdom) &&
                     !(kingdom.GetEmpire() is Empire empire && IsExcommunicated(empire)) && StraitReach.Within(kingdom, target))
                     .OrderByDescending(kingdom => kingdom.GetEmpire()?.countCities() ?? kingdom.Cities.Count).ToList())
        {
            if (!kingdom.IsAtWarWith(target)) return kingdom;
            // 已经在打这一国的：由教廷把这场仗认作圣战，不另开一场
            standing = EmpireWorld.Current.LiveWars.FirstOrDefault(war => war != null && !war.HasEnded() && war.MainAttacker == kingdom &&
                                                              war.MainDefender == target && war.GetOrCreate().crusade_religion_id < 0);
            if (standing != null) return kingdom;
        }
        return null;
    }

    #endregion
}
}
