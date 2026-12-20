// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Empires/CapitalRetreat.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 都城失陷后迁都再战(用户 2026-12-14：都城破了还握着过半的城就不举国投降，见 CityPatch.HoldsMajority)：
// 城易主之前当场另选新都，挑离敌境远的大城，中央自己的、没有外交自主的州里的都算，在州里的划归中央。
// 中央只剩都城这一座时也就不至于一座城都没有、帝国当场解散。只管外敌攻破的：叛军、本帝国内争位的照各自的规矩；周制王室另有一套(见 ZhouAllegiance)
public static class CapitalRetreat
{
    public static void Move(Empire empire, City lost, Realm winner)
    {
        try
        {
            Realm core = empire?.CoreKingdom;
            if (empire?.data == null || empire.IsGone() || core?.Record == null || core.IsGone() || core.Capital != lost || winner == null ||
                winner.GetEmpire() == empire || winner.HasRebelledAgainst(empire) || winner.IsFactionRebelling() || winner.IsLocalRebelling() ||
                ZhouEraSystem.Applies(empire)) return;
            City seat = Choose(empire, core, lost);
            if (seat == null) return;
            if (seat.Realm != core) seat.JoinRealm(core);
            if (seat.Realm != core) return;
            core.SetCapital(seat);
            if (core.Capital != seat) return;
            string text = string.Format(LM.Get("empire_capital_retreat_history"), lost.GetCityName(), winner.GetKingdomName(),
                empire.GetEmpireFullName(), seat.GetCityName());
            TranslateHelper.LogEventMessage(text, core);
            LogService.LogInfo($"[EmpireCraft][迁都再战] {text} 余城 {empire.countCities() - 1}");
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft][迁都再战] 失败: {exception}");
        }
    }

    // 离敌境三座城开外就算后方，再远不加分
    private const int Rear = 3;

    private static City Choose(Empire empire, Realm core, City lost)
    {
        bool Alive(City city) => city?.Record != null && !city.IsGone() && city != lost;
        bool Safe(City city) => Alive(city) && !(city.GetOrCreate().OccupiedStatus?.Count > 0) && !WartimeCustodySystem.InCustody(city);
        // 州只剩一座城的不拿，拿了那个州就没了
        List<City> pool = empire.kingdoms_list.Where(member => member != null && !member.IsGone() && member.Cities != null && (member == core ||
                member.Cities.Count > 1 && member.GetRegime()?.IsAllowDiplomacy() == false && !member.IsFactionRebelling() &&
                !member.IsLocalRebelling() && !member.IsAtWarWith(core)))
            .SelectMany(member => member.Cities.Where(Safe)).ToList();
        if (pool.Count == 0) pool = core.Cities.Where(Alive).ToList();
        Dictionary<City, int> depth = Depths(core, lost);
        HashSet<City> seats = MultiCapitalSystem.AuxiliaryCities(core).ToHashSet();
        // 先求安稳(离敌境远)，再看是不是陪京、人口多少。够不着的(隔海)排在前线那一档
        return pool.OrderByDescending(city => depth.TryGetValue(city, out int steps) ? steps : 1).ThenByDescending(seats.Contains)
            .ThenByDescending(city => CityPopulationSystem.GetTotal(city)).ThenBy(city => city.Key).FirstOrDefault();
    }

    // 各城离敌境(交战各国的城，连同刚丢的都城)隔几座城，数到 Rear 为止
    private static Dictionary<City, int> Depths(Realm core, City lost)
    {
        var depth = new Dictionary<City, int> { [lost] = 0 };
        foreach (City city in EmpireWorld.Current.Cities)
            if (city?.Record != null && !city.IsGone() && city.Realm != null && city.Realm != core && city.Realm.IsAtWarWith(core)) depth[city] = 0;
        var queue = new Queue<City>(depth.Keys);
        while (queue.Count > 0)
        {
            City city = queue.Dequeue();
            int next = Math.Min(Rear, depth[city] + 1);
            foreach (City other in city.NeighbourCities)
            {
                if (other?.Record == null || other.IsGone() || depth.ContainsKey(other)) continue;
                depth[other] = next;
                queue.Enqueue(other);
            }
        }
        return depth;
    }
}
}
