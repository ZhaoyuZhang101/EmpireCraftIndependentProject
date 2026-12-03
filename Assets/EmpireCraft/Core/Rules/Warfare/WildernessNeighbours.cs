// Ported from the EmpireCraft mod: Scripts/GeneralSystems/Warfare/WildernessNeighbours.cs at eccc31be0ed5.
// Host adaptations are tracked for three-way sync in Port/manifest.json.
using Time = EmpireCraft.Core.FrameClock;
using System.Collections.Generic;

namespace EmpireCraft.Core
{

// 隔着无人区相邻的城(用户 2026-11-04 转群友"虽然无人区法理界面上两座城市的领土是连着的，但是实际上在村庄视图中，
// 中间是隔了一大片雨林、沼泽、沙漠无人区的……邻国宣战机制把无人区法理算上")：
//   原版的邻城(City.neighbours_cities)只看地块真正相接；无人区不归城，隔着它的两座城不算邻城，路网不规划、AI 不挑。
//   这里把每块无人区算进它跟着的城(WildernessSystem.OriginOf)，两座城的这份地盘挨着就算一对：
//     · 一边是城的地、一边是另一座城名下的无人区；
//     · 两边都是无人区，跟着不同的城。
//   永久中立区不归任何城，不算；归了城的地块不是无人区(同 WildernessSystem)。
// 用的地方：路网规划小径(RoadNetwork)、开战够不够得着与 AI 挑目标(WarReach)、战线够不够得着(FrontSystem.InReach)。
// 不存档，用到时现算；划区或挂接变了隔几秒重算，平时半分钟核一回(城没了、法理易主)。
public static class WildernessNeighbours
{
    private const float ChangedSeconds = 5f, RefreshSeconds = 30f;
    private static readonly Dictionary<long, List<City>> Links = new();
    private static readonly HashSet<(long, long)> Seen = new();
    private static readonly List<City> None = new();
    private static readonly Dictionary<int, City> Origins = new();
    private static object _world;
    private static int _version = int.MinValue;
    private static float _builtAt = float.NegativeInfinity;

    public static void ResetWorldState()
    {
        Links.Clear();
        Seen.Clear();
        Origins.Clear();
        _world = null;
        _version = int.MinValue;
        _builtAt = float.NegativeInfinity;
    }

    public static IReadOnlyList<City> Of(City city)
    {
        if (city?.Record == null) return None;
        Ensure();
        return Links.TryGetValue(city.Key, out List<City> list) ? list : None;
    }

    private static void Ensure()
    {
        EmpireWorld world = EmpireWorld.Current;
        if (world == null) return;
        float age = Time.unscaledTime - _builtAt;
        bool fresh = ReferenceEquals(_world, world) && age >= 0f &&
                     age < (_version == WildernessSystem.Version ? RefreshSeconds : ChangedSeconds);
        if (fresh) return;
        _world = world;
        _version = WildernessSystem.Version;
        _builtAt = Time.unscaledTime;
        Rebuild(world);
    }

    private static void Rebuild(EmpireWorld world)
    {
        Links.Clear();
        Seen.Clear();
        Origins.Clear();
        // The wilderness system already indexes its members. Visiting every planet cell
        // here would allocate a Cell for each one just to discover an empty region list.
        foreach (WildRegion region in WildernessSystem.Regions)
            foreach (int id in region.Zones)
            {
                Cell zone = world.CellAt(id);
                if (zone == null || zone.City != null || !WildernessSystem.IsWild(zone) || WildernessSystem.IsNeutral(zone)) continue;
                City origin = WildernessSystem.OriginOf(zone);
                if (origin != null && !origin.IsGone()) Origins[id] = origin;
            }
        foreach (var entry in Origins)
        {
            City own = entry.Value;
            foreach (Cell next in world.CellAt(entry.Key).NeighboursAll)
            {
                City other = next.City;
                if (other == null) Origins.TryGetValue(next.Index, out other);
                if (other == null || other == own || other.IsGone()) continue;
                long a = own.Key, b = other.Key;
                if (!Seen.Add(a < b ? (a, b) : (b, a))) continue;
                Add(a, other);
                Add(b, own);
            }
        }
    }

    private static void Add(long id, City city)
    {
        if (!Links.TryGetValue(id, out List<City> list)) Links[id] = list = new List<City>();
        list.Add(city);
    }
}
}
