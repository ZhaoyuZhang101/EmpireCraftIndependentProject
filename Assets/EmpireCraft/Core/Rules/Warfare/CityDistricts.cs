// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Warfare/CityDistricts.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 城的辖区按村镇划(用户 2026-10-17 "城市应该按照涵盖几个村几个镇……来算"，选"城的辖区按村镇划")：
//   · 一座城的地分成几片：城区(城心与城市平面图里建成的地块)一片，其余每块地归离它最近的村镇(见 RuralSettlementSystem，
//     废墟也算)；离城区比离哪个村镇都近的归城区；
//   · 打仗按片占、按片收复(见 FrontSystem.Advance、Retake 与平滑国界的 Complete)：拿下一片里的一块地，那一片就一并到手；
//     城区那片就是主城池，一破整城投降；
//   · 没有村镇的城(没开纯净地图、游牧营地等)照旧一块地一片。
// 按城缓存，城的地块数或镇村有变、或过了一个月(FrontSystem.MonthTick 清掉)就重算。
public static class CityDistricts
{
    private const int CoreKey = -1;
    private static readonly Dictionary<long, (int stamp, Dictionary<int, int> keys)> Cache = new();

    public static void Reset() => Cache.Clear();

    private static int Stamp(City city)
    {
        unchecked
        {
            int hash = city.Zones.Count * 7919 + RuralSettlementSystem.Revision * 31 + (PureMapPatch.BuiltZones(city)?.Count ?? 0);
            foreach (Cell zone in city.Zones)
                if (zone != null) hash ^= zone.Index * 92821;
            return hash;
        }
    }

    private static Dictionary<int, int> Keys(City city)
    {
        if (city?.Zones == null || city.Record == null) return null;
        int stamp = Stamp(city);
        if (Cache.TryGetValue(city.Key, out var cached) && cached.stamp == stamp) return cached.keys;
        var keys = new Dictionary<int, int>();
        var seats = new List<(int key, Cell zone)>();
        foreach (RuralSettlement settlement in RuralSettlementSystem.InCity(city))
        {
            Cell zone = EmpireWorld.Current.CellAt(settlement.x, settlement.y)?.Zone;
            if (zone != null && zone.City == city) seats.Add((settlement.id, zone));
        }
        if (seats.Count > 0)
        {
            var seatZones = new Dictionary<int, int>();
            foreach ((int key, Cell seat) in seats)
                if (seat != null && !seatZones.ContainsKey(seat.Index)) seatZones[seat.Index] = key;

            var core = new HashSet<int>(PureMapPatch.BuiltZones(city) ?? new HashSet<int>());
            Cell center = city.SeatCell()?.Zone;
            if (center != null) core.Add(center.Index);
            // Any subordinate settlement anchored on a non-capital zone always retains its own
            // district identity so capturing the capital alone never swallows a village/county seat.
            if (center != null) seatZones.Remove(center.Index);
            foreach (int sz in seatZones.Keys) core.Remove(sz);

            // When NaturalProvinces are active, each province that holds a single settlement
            // (either the capital or one county settlement) binds all of its tiles to that seat.
            var provinces = EmpireWorld.Current?.Map?.NaturalProvinces;
            var provinceKey = new Dictionary<int, int>();
            if (provinces != null)
            {
                void BindProvince(int tileIdx, int key)
                {
                    int pid = provinces.ProvinceAt(tileIdx);
                    if (pid <= 0) return;
                    if (!provinceKey.TryGetValue(pid, out int existing)) provinceKey[pid] = key;
                    else if (existing != key) provinceKey[pid] = int.MinValue; // Multiple seats in one province -> Voronoi
                }
                if (center != null) BindProvince(center.Index, CoreKey);
                foreach ((int key, Cell seat) in seats)
                    if (seat != null && (center == null || seat.Index != center.Index))
                        BindProvince(seat.Index, key);
            }

            List<Cell> coreZones = city.Zones.Where(zone => zone != null && core.Contains(zone.Index)).ToList();
            foreach (Cell zone in city.Zones)
            {
                if (zone == null) continue;
                if (seatZones.TryGetValue(zone.Index, out int directSeat))
                {
                    keys[zone.Index] = directSeat;
                    continue;
                }
                if (core.Contains(zone.Index))
                {
                    keys[zone.Index] = CoreKey;
                    continue;
                }
                if (provinces != null && provinceKey.TryGetValue(provinces.ProvinceAt(zone.Index), out int bound) && bound != int.MinValue)
                {
                    keys[zone.Index] = bound;
                    continue;
                }
                int best = CoreKey;
                float bestDistance = coreZones.Count == 0 ? float.MaxValue : coreZones.Min(other => Distance(zone, other));
                foreach ((int key, Cell seat) in seats)
                {
                    float d = Distance(zone, seat);
                    if (d > bestDistance) continue;
                    bestDistance = d;
                    best = key;
                }
                keys[zone.Index] = best;
            }
        }
        Cache[city.Key] = (stamp, keys);
        return keys;
    }

    private static float Distance(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    // 没有村镇的城：一块地一片(以地块编号区分)
    private static int KeyOf(City city, Cell zone, Dictionary<int, int> keys) =>
        keys != null && keys.TryGetValue(zone.Index, out int key) ? key : int.MinValue + zone.Index;

    // 这块地所在的那一片(本城的地块)
    public static List<Cell> ZonesOf(City city, Cell zone)
    {
        Dictionary<int, int> keys = Keys(city);
        if (zone == null || keys == null || keys.Count == 0) return zone == null ? new List<Cell>() : new List<Cell> { zone };
        int key = KeyOf(city, zone, keys);
        return city.Zones.Where(other => other != null && KeyOf(city, other, keys) == key).ToList();
    }

    public static bool SameDistrict(City city, Cell a, Cell b)
    {
        if (a == null || b == null) return false;
        if (a == b) return true;
        Dictionary<int, int> keys = Keys(city);
        return keys != null && keys.Count > 0 && KeyOf(city, a, keys) == KeyOf(city, b, keys);
    }

    // 还有几片里有 open 的地块(守方"城中最后一片"不丢用)
    public static int Count(City city, Func<Cell, bool> open)
    {
        Dictionary<int, int> keys = Keys(city);
        var seen = new HashSet<int>();
        foreach (Cell zone in city.Zones)
            if (zone != null && open(zone)) seen.Add(KeyOf(city, zone, keys));
        return seen.Count;
    }

    // 这个村镇那一片的地块(划归别的城用，见 SettlementAssignPower)
    public static List<Cell> ZonesOfSettlement(City city, RuralSettlement settlement)
    {
        Dictionary<int, int> keys = Keys(city);
        if (keys == null || settlement == null) return new List<Cell>();
        return city.Zones.Where(zone => zone != null && keys.TryGetValue(zone.Index, out int key) && key == settlement.id).ToList();
    }
}
}
