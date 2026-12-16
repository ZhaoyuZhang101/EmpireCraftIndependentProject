// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Cities/CityPlacementSystem.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Time = EmpireCraft.Core.FrameClock;
using System.Linq;

namespace EmpireCraft.Core
{

// 建城、营宫殿(用户 2026-10-17 "手动放置村/镇/城/宫殿/城市"，问答"城市=新城，归所点地方的国家"；
// "官府也能手动升级成皇宫，但是这意味着这个地方会成为默认的帝国核心首都(给个提示)""一个帝国只能有一个皇宫")：
//   · 建城：点一处平地，在那里建一座新城，归那块地所属的国家；无主之地归挨着的国家里都城最近的。
//     从本国最近的城落成一位官员做建城人、迁一成人口过去；新城不独立为城邦、不分出新部落(见 CityPatch.CityBuilt)；
//     点在雨林大泽没设县的县址里就是手动设县(用户 2026-11-03 "AI 自动设县，玩家也可以用神力建城手动设")，城名照预定县名(见 WildernessPlotSystem)；
//   · 营宫殿：皇宫就是帝国核心的默认首都(EmpireCore 的核心首都，迁都、还于旧都都以它为准)，一个帝国只有一座。
//     点帝国核心之国的一座城：头一回只提示，五秒内再点同一座城才营建——这座城成为帝国核心的默认首都、当即迁都，
//     平面图上宫城地标随之移过来(见 PureMapPatch.Layout)。
// 手动不设限(用户 2026-10-20 "手动放置建筑时候不要有任何限制")：
//   · 建城不看离别的城多近、离厂区多近、敌军占没占着(占着的那块地建城时占领记录清掉)，丘陵也行；无主之地四周没有国家就归全图都城最近的国家；
//     只留：水、岩浆、山、高峰、城墙上不建(原版城心要人走得到、能放篝火)，别城城心那块地不拆(那是原城本身)，
//     建城要一位本国人物做建城人(原版建城离不开)，全图一个国家都没有就建不了；
//   · 营宫殿不限帝国核心之国：别的国家(王国、帝国成员、城邦)的城营宫殿就成为本国都城(迁都)，宫城一直留着(palace_kept)，
//     不论城大小；帝国核心之国照旧是皇宫(默认首都)。两次点击确认照旧。
public static class CityPlacementSystem
{
    private const float ConfirmSeconds = 5f;
    private static long _armedPalace = -1L;
    private static float _armedAt = -100f;

    // 建城期间：新城不独立为城邦、不分出新部落
    public static bool Placing { get; private set; }

    // 先选国家再建城：纯净地图、无小人模式下点不到小人，原版"点小人建城"用不了。点一国的地先选定它，
    // 再点它的地或无主的平地给它建城，城名、主流文化照它的国家文化；点别国的地改选那一国。
    // 没选过时，点无主之地照旧归挨着的国家里都城最近的
    private static long _chosen = -1L;

    public static string PlaceCity(Cell tile)
    {
        Cell zone = tile?.Zone;
        if (zone == null || !UrbanFabric.ManualGround(tile)) return LM.Get("city_place_no_land");
        City host = zone.City;
        Realm chosen = _chosen > 0 ? EmpireWorld.Current.RealmByKey(_chosen) : null;
        if (chosen != null && (chosen.IsGone() || chosen.IsWild)) chosen = null;
        Realm clicked = host?.Realm;
        if (clicked != null && !clicked.IsWild && !clicked.IsGone() && clicked != chosen)
        {
            _chosen = clicked.Key;
            return string.Format(LM.Get("city_place_chosen"), clicked.GetKingdomName());
        }
        Realm owner = chosen ?? clicked;
        if (host == null && owner == null)
        {
            // 无主之地：挨着的国家里都城最近的；四周没有国家就是全图都城最近的
            owner = NearestKingdom(zone.NeighboursAll?.Select(neighbour => neighbour?.City?.Realm), tile) ??
                    NearestKingdom(EmpireWorld.Current.LiveRealms, tile);
        }
        if (owner == null || owner.IsWild || owner.IsGone()) return LM.Get("city_place_no_kingdom");
        // 别城的城心那块地不拆：那是原城本身(城心、篝火、平面图都在这里)；城区别的地块可以，那块划给新城
        if (host != null && zone == host.SeatCell()?.Zone) return string.Format(LM.Get("settlement_place_urban"), host.GetCityName());
        City source = host ?? owner.Cities?.Where(city => city?.SeatCell() != null && !city.IsGone())
            .OrderBy(city => Land.SquaredDist(city.SeatCell(), tile)).FirstOrDefault();
        if (source == null) return LM.Get("city_place_no_kingdom");
        City city = Found(zone, owner, source, host, out string error);
        if (city == null) return error;
        city.GetOrCreate().placed_by_hand = true;
        string content = string.Format(LM.Get("city_placed"), owner.GetKingdomName(), city.GetCityName());
        TranslateHelper.LogEventOnly(content, owner);
        return content;
    }

    // 在一块地上给一国建城：建城人从 source 落成(城名、主流文化照国家文化)，迁一成人口过去；host 是这块地原来所属的城(划给新城)。
    // 神力建城、无人区开发满了另立新城(见 WildernessDevelopmentSystem.Hand)共用。建不成返回 null，error 写原因
    public static City Found(Cell zone, Realm owner, City source, City host, out string error)
    {
        error = null;
        // Check the whole province before removing its former title or commissioning a founder.
        if (zone?.World.Map.NaturalProvinces != null && !WorldOps.CanFoundAt(zone.World, zone.Index, host))
        {
            error = LM.Get("city_place_no_land");
            return null;
        }
        string culture = CultureService.GetRealmCulture(owner);
        if (!CultureService.IsValidCulture(culture)) culture = CultureService.GetMainCulture(source);
        Person founder = CityPopulationSystem.AbstractPopulationEnabled ? CityPopulationSystem.SpawnOfficial(source, owner) : null;
        // 新落成的建城人随国家文化，原版按他的文化给新城起名
        if (founder != null && !founder.IsGone() && CultureService.GetNativeCultureObject(culture) is Culture native &&
            founder.Culture != native)
            founder.SetCulture(native);
        // 建城人：落成的官员，没有就本城城主(有实体的；纯净地图下城主多是纯数据人，见 CityLeaders)、本国君主、本国随便一位活着的人
        bool Fits(Person actor) => actor != null && !actor.IsGone() && actor.Alive && actor.Realm == owner;
        if (!Fits(founder)) founder = source.LeaderBody();
        if (!Fits(founder)) founder = owner.RulerBody();
        if (!Fits(founder)) founder = owner.People?.FirstOrDefault(Fits);
        if (!Fits(founder))
        {
            error = LM.Get("city_place_no_founder");
            return null;
        }
        if (host != null)
        {
            // 敌军占着的地：占领记在原城名下，建了新城就对不上，先清掉
            if (host.GetTileZoneOccupier(zone) != null) host.RemoveOccupiedTileZoneFromAll(zone);
            using (CityExpansionPatch.Manual()) host.RemoveZone(zone);
            if (zone.City != null)
            {
                error = string.Format(LM.Get("settlement_place_urban"), host.GetCityName());
                return null;
            }
        }
        City city;
        Placing = true;
        try
        {
            city = WorldActions.BuildNewCity(founder, zone);
        }
        finally
        {
            Placing = false;
        }
        if (city == null)
        {
            error = LM.Get("city_place_no_land");
            return null;
        }
        // 主流文化照国家文化(与起名的文化不同时按它改名)
        CultureService.SetCityMainCulture(city, culture);
        CityPopulationSystem.TransferBackground(source, city, 0.1f);
        // 落在没设县的县址里(神力建城点进去、无人区开发设县)：城名照预定县名(见 WildernessPlotSystem.OnFounded)
        WildernessPlotSystem.OnFounded(city);
        return city;
    }

    // 无主之地归哪国：这些国家里都城离 tile 最近的(没有都城的按它的头一座城)
    private static Realm NearestKingdom(global::System.Collections.Generic.IEnumerable<Realm> kingdoms, Cell tile)
    {
        Realm best = null;
        float bestDistance = float.MaxValue;
        foreach (Realm kingdom in kingdoms ?? Enumerable.Empty<Realm>())
        {
            if (kingdom?.Record == null || kingdom.IsWild || kingdom.IsGone()) continue;
            Cell seat = kingdom.Capital?.SeatCell() ?? kingdom.Cities?.FirstOrDefault(city => city?.SeatCell() != null)?.SeatCell();
            if (seat == null) continue;
            float d = Land.SquaredDist(seat, tile);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = kingdom;
        }
        return best;
    }

    // 营宫殿：返回提示文字
    public static string BuildPalace(Cell tile)
    {
        City city = tile?.Zone?.City;
        if (city?.Record == null || city.IsGone()) return LM.Get("palace_no_city");
        Empire empire = city.Realm?.GetEmpire();
        Realm core = empire == null || empire.IsGone() || empire.IsArchived() ? null : empire.CoreKingdom;
        EmpireCore empireCore = core == null ? null : EmpireCoreManager.Get(empire);
        if (core == null || city.Realm != core || empireCore == null) return BuildRoyalPalace(city);
        City current = empireCore.GetCoreCapital();
        if (current == city && core.Capital == city) return string.Format(LM.Get("palace_already"), city.GetCityName());
        bool confirmed = _armedPalace == city.Key && Time.unscaledTime - _armedAt <= ConfirmSeconds;
        if (!confirmed)
        {
            _armedPalace = city.Key;
            _armedAt = Time.unscaledTime;
            return current != null && current != city
                ? string.Format(LM.Get("palace_confirm_move"), city.GetCityName(), empire.GetEmpireName(), current.GetCityName())
                : string.Format(LM.Get("palace_confirm"), city.GetCityName(), empire.GetEmpireName());
        }
        _armedPalace = -1L;
        if (current != null && current != city) empireCore.former_capital = current.Key;
        else if (empireCore.former_capital == city.Key) empireCore.former_capital = -1L;
        empireCore.SetCoreCapital(city);
        core.SetCapital(city);
        GameView.Redraw(city);
        if (current != null) GameView.Redraw(current);
        string content = string.Format(LM.Get("palace_built"), empire.GetEmpireFullName(), city.GetCityName());
        EventRecorder.Record(empire, content);
        return content;
    }

    // 不是帝国核心之国的城营宫殿(王国、帝国成员、城邦)：头一回只提示，五秒内再点同一座城才营建——成为本国都城(迁都)，
    // 宫城一直留着(不论城大小，见 PureMapPatch.HasPalace)；本来就是都城的只营宫城。没有国家的(无主废城)只营宫城
    private static string BuildRoyalPalace(City city)
    {
        Realm kingdom = city.Realm;
        bool usable = kingdom?.Record != null && !kingdom.IsGone() && !kingdom.IsWild;
        var data = city.GetOrCreate();
        if (data.palace_kept && (!usable || kingdom.Capital == city)) return string.Format(LM.Get("palace_royal_already"), city.GetCityName());
        bool confirmed = _armedPalace == city.Key && Time.unscaledTime - _armedAt <= ConfirmSeconds;
        if (!confirmed)
        {
            _armedPalace = city.Key;
            _armedAt = Time.unscaledTime;
            City current = usable ? kingdom.Capital : null;
            return current != null && current != city
                ? string.Format(LM.Get("palace_royal_confirm_move"), city.GetCityName(), kingdom.GetKingdomName(), current.GetCityName())
                : string.Format(LM.Get("palace_royal_confirm"), city.GetCityName());
        }
        _armedPalace = -1L;
        City previous = usable ? kingdom.Capital : null;
        data.palace_kept = true;
        data.palace_owner = usable ? kingdom.Key : -1L;
        if (usable && previous != city) kingdom.SetCapital(city);
        GameView.Redraw(city);
        if (previous != null && previous != city) GameView.Redraw(previous);
        string content = string.Format(LM.Get("palace_royal_built"), usable ? kingdom.GetKingdomName() : "", city.GetCityName());
        if (usable) TranslateHelper.LogEventOnly(content, kingdom);
        return content;
    }
}
}
