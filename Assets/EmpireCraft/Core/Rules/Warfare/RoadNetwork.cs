// Ported from the EmpireCraft mod: Scripts/GeneralSystems/Warfare/RoadNetwork.cs @ 36032e26. Body kept line-for-line for three-way sync;
// Host adaptations are tracked for three-way sync in Port/manifest.json.
using Mathf = EmpireCraft.Core.EcMath;
using Time = EmpireCraft.Core.FrameClock;
using Vector2 = EmpireCraft.Core.EcVector2;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 路网与航线(模拟的，不实际铺在地上)。
//   · 陆路规划：同一片陆地上相邻的城之间规划干道(游牧营地不修路，见 CityStyleSystem.Roadless；林地只修最低一档，
//     见 GradeCap)，但不是两两都通——
//       - 两城之间另有一座城比它们彼此都近(A 到 C、C 到 B 都比 A 到 B 近)，就经那座城走，不另规划直路；
//       - 先按地块寻路定走廊：绕开高山(六成以上是山的地块不走)与海面，山地、沼泽、丛林代价高，过河代价更高(架桥)，
//         已有的路代价低——所以路沿平地、谷地走，彼此并成干线网；地形代价是直线距离几倍(RoadPlan.terrain / straight)
//         决定要什么等级才修得通；
//       - 再在走廊(路线经过的地块及其一圈)里按格子寻路：山、高峰、原版城墙的格子一律不走，丘陵可以走(代价加倍)，
//         过河过湖算架桥(代价高，画成桥)，已有的路便宜；城墙是一格宽的线，横在走廊里绕不过去时把走廊放宽到三圈再找，
//         还绕不过(山挡住、城被墙围死)的不修；城墙上筑了关城的，路从关门过墙(见 WallGateSystem)；斜接的城墙缝钻不过去；
//         城池全图筑了城墙的城从城门进出，城门离走廊远的把两头城的地全算进走廊再找(见 CityPlanWorks)；
//     规划好的路要各国出钱修、每年出钱养(见 RoadBuildingSystem)，修通的路才画出来、才能走；
//   · 小径(用户 2026-11-04 转群友"保证雨林未开发完时，军团能够从 A 城走到 B 城，不至于打了整整 10 年的静坐战"，
//     问答定"规划路线算小径，只放军队")：以前只规划地块相接的邻城，隔着无人区的两城没有路线，主干道其实穿不过去
//     (三国剧本 90 年存档：法理相邻却不接壤的 429 对城，只有 1 对修通)。现在只隔着无人区的两城(见 WildernessNeighbours)也规划，
//     游牧营地连着的路线也规划，只是修不了(GradeCap 为 0)；规划出来的路线不修也能走，见 IsTrail、Spans，修通了才走得快
//     (路外行军打折照旧，见 CorpsSystem.FindPath)；修不出路的高山绝路没有路线，照旧挡着。
//     村镇的土路(UrbanFabric.PlaceTrails)不算：那是平面图的画法，按镜头缓存、每城各画各的，不能当通行规则。
//     行军(见 CorpsSystem)：寻路时路上的地块代价低、路外按兵种加价，路外行军按兵种打折(见 CorpsArmSystem.OffRoad)；城心也算有路。
//   · 海路：港口城之间的航线——每座港口连最近的两座港口，另连一座别的陆地上最近的港口。按地块在海面上寻路，
//     绕开陆地，近岸与海峡代价高，已有的航线代价低，彼此并成航线网；
//     运兵船与舰队出海都按同样的代价寻路(见 SeaPath)，所以尽量沿航线走。
//   · 画出来：陆路把格子路线拉直成几段(拉直的线不能压到山、不能比原路贵)，再削角平滑两遍，平滑后压到山格就不平滑；
//     海路是航线经过的地块中心各偏开一两格(按地块散列，路线稳定)再削角平滑；
//     陆路是实线(过水处是桥)，海路隔几格断开成虚线(纯净地图见 RoadOverlay；运兵的航线见 CorpsMapRenderer)。
// 每条路线算一次就缓存，过期才重算；要算的排队，每帧只花一两毫秒(见 StepJobs)，不会卡顿。
public static class RoadNetwork
{
    // 没修的路线过 StaleSeconds 才重新找路(已有的路变了，路线可能更顺)；以前三分钟，大图上后台一直在重算，
    // 一条路两回格子寻路就几十上百毫秒(性能日志"路网·结算"每帧近 6 毫秒)
    private const float TickSeconds = 1f, ScanSeconds = 5f, StaleSeconds = 1200f, PortSeconds = 30f;
    // 每帧补算路线最多花几毫秒(至少算一条)；寻路最多展开几块
    private const double JobMs = 2d;
    private const int MaxSearch = 5000;
    private const float RoadCost = 0.6f, RoughCost = 3f, RiverCost = 4f, CoastCost = 3f, HarbourCost = 2f;
    // 格子寻路：丘陵、过水(桥)每格的代价；最多展开几格；拉直时一段最长几格；地块里山格占几成以上整块不走
    private const float HillTileCost = 2f, BridgeTileCost = 6f;
    private const int MaxTileSearch = 40000, MaxPull = 16;
    private const float MountainZoneShare = 0.6f;
    // 走廊绕不过去(城墙横在中间)时放宽到几圈地块
    private const int WideCorridor = 3;
    // 港口连几座最近的港口；航线最长几个地块；绕得比直线远太多(隔着整片大陆)的不连
    private const int LaneNeighbours = 2, LaneMaxZones = 72;
    private const float LaneDetour = 2.5f;
    // 海路虚线：每段几格画、几格空
    private const int DashOn = 3, DashOff = 2;
    // 小径变了至多几秒收一回
    private const float TrailSeconds = 5f;

    // 一条路线(陆路或海路)：经过的地块、落到的格子；陆路另记地形代价与直线距离(地块)、两头的城(id 小的在前；航线不记)
    public sealed class RoadPlan
    {
        public float at;
        public float terrain, straight;
        public (long, long) cities = (-1L, -1L);
        public readonly List<int> zones = new();
        public readonly List<int> tiles = new();
        // 按格找路时跨过的相邻两块地(见 EdgeKey、Spans)
        public readonly List<long> edges = new();

        // 这个等级的路修得通吗(地形代价不超过直线距离的几倍，见 RoadBuildingSystem.DetourLimit)；
        // 超过两头城市风格允许的等级(林地只修土路，见 GradeCap)的也修不了
        public bool Buildable(int grade) => zones.Count > 0 && grade <= GradeCap(cities) &&
                                            terrain <= Mathf.Max(1f, straight) * RoadBuildingSystem.DetourLimit(grade);
    }

    // 一条路最高修到几等：两头城市风格的上限取小(用户 2026-10-21 选林地"只修最低一档的路"，见 CityStyleSystem.RoadGradeCap)。
    // 按眼下的风格现算，城改建了风格、已修的路不重新规划也认得出；没记两头的(航线)不限
    public static int GradeCap((long, long) key)
    {
        if (key.Item1 < 0 || key.Item2 < 0 || EmpireWorld.Current?.Cities == null) return RoadBuildingSystem.MaxGrade;
        City first = EmpireWorld.Current.CityByKey(key.Item1), second = EmpireWorld.Current.CityByKey(key.Item2);
        // 游牧营地不修路：连着它的路线只当小径(见类头)
        if (CityStyleSystem.Roadless(first) || CityStyleSystem.Roadless(second)) return 0;
        return Math.Min(CityStyleSystem.RoadGradeCap(first), CityStyleSystem.RoadGradeCap(second));
    }

    private static readonly Dictionary<(long, long), RoadPlan> Roads = new(), Lanes = new();
    private static readonly HashSet<int> LaneZones = new(), LaneTiles = new();
    // 收好的路格(见 CollectRoads)：两套轮换——新的在备用那套里分帧收，收完整套换上，中途别处读到的一直是完整的旧表
    private static RoadSet _set = new(), _spare = new();
    private static HashSet<int> RoadZones => _set.Zones;
    private static HashSet<int> RoadTiles => _set.Tiles;
    private static HashSet<int> BuildingTiles => _set.Building;
    private static Dictionary<int, int> TileGrades => _set.TileGrades;
    private static Dictionary<int, int> ZoneGrades => _set.ZoneGrades;
    private static readonly Dictionary<int, float> MountainShares = new();
    private static readonly Dictionary<City, Cell> PortBerths = new();
    private static readonly HashSet<(long, long)> WantedLanes = new();
    // 小径：规划路线经过的地块、跨过的交界、虚线落到的格(见类头、CollectTrails)
    internal static HashSet<int> RoadZonesCopy() => new(RoadZones);   // 后台寻路拷一份用(见 FrontSystem.March)
    // 地块、交界两张表只换不改(重收时另建一份换上)：战线的后台线程正拿着旧的那份读(见 FrontSystem.Parallel)
    internal static HashSet<int> TrailZones { get; private set; } = new();
    internal static HashSet<long> TrailEdges { get; private set; } = new(EmpireCraft.Core.PackedKeyComparer.Instance);
    private static readonly HashSet<int> TrailTiles = new();
    private static float _nextTick, _nextPorts, _nextScan, _nextTrails, _nextCollect;
    // 分帧：这一帧做过一段了；这一秒还没看过修路月结到期没有；备用那套正在收
    private static int _stepFrame = -1;
    private static bool _checkMonth, _collecting;
    // 每帧至多做几毫秒
    internal const double StepMs = 3d;
    private static bool _dirty, _trailsDirty;
    private static object _world;

    // 路网每变一次加一(RoadOverlay 据此重画)
    public static int Version { get; private set; }

    // 修通的路(格 → 等级)、在修的路段、航线
    public static IReadOnlyDictionary<int, int> RoadTileGrades => TileGrades;
    public static IReadOnlyCollection<int> BuildingTileIds => BuildingTiles;
    public static IReadOnlyCollection<int> LaneTileIds => LaneTiles;
    public static IReadOnlyCollection<int> TrailTileIds => TrailTiles;

    // 陆路规划(两城 id，小的在前)；规划还有没算完的
    public static IReadOnlyDictionary<(long, long), RoadPlan> Plans => Roads;
    public static IReadOnlyDictionary<(long, long), RoadPlan> SeaLanes => Lanes;
    public static bool PlansComplete { get; private set; }
    // 修得了的路线都算完了(开局铺路等这个，不等小径，见 RoadBuildingSystem.SeedIfOldWorld)
    public static bool RoadPlansComplete { get; private set; }

    public static RoadPlan PlanOf((long, long) key) => Roads.TryGetValue(key, out RoadPlan plan) ? plan : null;

    public static void MarkDirty() => _dirty = true;

    // 神力修了、画了路(见 RoadBuildingSystem.ConnectByPower、RoadPaintSystem)：当场重收路格、换版本号，不等下一秒的结算
    public static void RefreshNow()
    {
        if (EmpireWorld.Current == null) return;
        _dirty = _collecting = false;
        CollectRoads();
        Version++;
    }

    // 地形变了(图层城墙转换、还原)：路线全部重算(修了的路照旧保留，只是重新找路)
    public static void Replan()
    {
        Roads.Clear();
        ClearJobs();
        PlansComplete = RoadPlansComplete = false;
        _nextScan = 0f;
        _dirty = _trailsDirty = true;
    }

    // Resurvey both overland and coastal paths, leaving construction progress on its ledger.
    internal static void OnTerrainRebuilt()
    {
        Replan();
        MountainShares.Clear();
        Lanes.Clear();
        PortBerths.Clear();
        WantedLanes.Clear();
        _nextPorts = _nextTick = 0f;
    }

    // 一座城的城心挪了(迁城，见 CityRelocationSystem)：连着它的陆路、航线丢掉，照新城心重新找路——修了的路也重找，
    // 修路的等级、进度记在 RoadBuildingSystem 里不动；马上接着算(不等五秒一次的全量扫描)
    public static void ReplanCity(City city)
    {
        if (city?.Record == null) return;
        long id = city.Key;
        foreach (var key in Roads.Keys.Where(key => key.Item1 == id || key.Item2 == id).ToList()) Roads.Remove(key);
        foreach (var key in Lanes.Keys.Where(key => key.Item1 == id || key.Item2 == id).ToList()) Lanes.Remove(key);
        ClearJobs();
        PlansComplete = RoadPlansComplete = false;
        _nextTick = _nextScan = 0f;
        _dirty = _trailsDirty = true;
    }

    // 有路的地块：干道经过的，以及城心
    public static bool IsRoad(Cell zone) =>
        zone != null && (RoadZones.Contains(zone.Index) || zone.City?.Record != null && zone.City.SeatCell()?.Zone == zone);

    // 小径(见类头)：规划路线经过的地块，修没修都算。无人区里军队走得过去(见 WildernessPassage.Blocking)，地形上也进得去(见 TerrainSystem.Impassable)
    public static bool IsTrail(Cell zone) => zone != null && TrailZones.Contains(zone.Index);

    // 规划路线跨过这两块地的交界：按格走得过去，山脊上一格宽的缺口也算(见 TerrainSystem.Crossable)
    public static bool Spans(Cell a, Cell b) => a != null && b != null && TrailEdges.Contains(EdgeKey(a.Index, b.Index));

    internal static long EdgeKey(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;

    // 地块上最好的路的等级(没有路为 0；城心按驿道算)
    public static int RoadGrade(Cell zone)
    {
        if (zone == null) return 0;
        if (ZoneGrades.TryGetValue(zone.Index, out int grade)) return grade;
        return zone.City?.Record != null && zone.City.SeatCell()?.Zone == zone ? 2 : 0;
    }

    public static void ResetWorldState()
    {
        Roads.Clear();
        Lanes.Clear();
        ClearJobs();
        _set.Clear();
        _spare.Clear();
        _collecting = _checkMonth = false;
        _nextCollect = 0f;
        _stepFrame = -1;
        ResetSearch();
        LaneZones.Clear();
        LaneTiles.Clear();
        MountainShares.Clear();
        PortBerths.Clear();
        WantedLanes.Clear();
        TrailZones = new HashSet<int>();
        TrailTiles.Clear();
        TrailEdges = new HashSet<long>(EmpireCraft.Core.PackedKeyComparer.Instance);
        _trailsDirty = false;
        _nextTrails = 0f;
        PlansComplete = RoadPlansComplete = false;
        RoadBuildingSystem.ResetWorldState();
        _nextTick = _nextPorts = _nextScan = 0f;
        _world = null;
        Version++;
    }

    public static void Tick()
    {
        if (EmpireWorld.Current?.Cities == null || EmpireWorld.Current.Zones == null) return;
        if (!ReferenceEquals(_world, EmpireWorld.Current))
        {
            ResetWorldState();
            _world = EmpireWorld.Current;
        }
        float now = Time.unscaledTime;
        RoadPaintSystem.TakeRedraw(now);
        // 一帧只做一段(以前扫描、月结、收路格挤在每秒那一帧里一口气做完)
        if (_stepFrame == Time.frameCount) return;
        _stepFrame = Time.frameCount;
        bool due = now >= _nextTick || _nextTick - now > TickSeconds;
        if (due)
        {
            _nextTick = now + TickSeconds;
            _checkMonth = true;
        }
        // 全量扫描(各城的路、规划、航线)每五秒一次，只列出要算的，找路排队分帧算(见 StepJobs)；排的算完了还缺的下一秒就再扫
        bool scan = due && (!PlansComplete && Jobs.Count == 0 || now >= _nextScan || _nextScan - now > ScanSeconds);
        // 小径变了：路线还没算完时隔几秒收一回(每回都要重算通行)
        bool trails = _trailsDirty && (PlansComplete || now >= _nextTrails || _nextTrails - now > TrailSeconds);
        // 路格至多每秒收一回
        bool collect = _collecting || _dirty && (now >= _nextCollect || _nextCollect - now > TickSeconds);
        if (!scan && !RoadBuildingSystem.Working && !_checkMonth && !trails && !collect && Jobs.Count == 0) return;
        using var timing = FrameProfiler.Measure("路网·结算");
        try
        {
            if (scan)
            {
                _nextScan = now + ScanSeconds;
                using (FrameProfiler.Measure("路网·修路名单")) RoadBuildingSystem.Refresh();
                ClearJobs();
                using (FrameProfiler.Measure("路网·陆路扫描")) TickRoads(now);
                using (FrameProfiler.Measure("路网·航线扫描")) TickLanes(now);
                // 推演里时钟停着，一步就隔好几秒，回回都赶上扫描：当场把排的算完，免得总轮不到
                if (SimWatch.Frozen) StepJobs(now);
                RoadBuildingSystem.SeedIfOldWorld();
                return;
            }
            if (_checkMonth || RoadBuildingSystem.Working)
            {
                _checkMonth = false;
                bool worked;
                using (FrameProfiler.Measure("路网·修路推进")) worked = RoadBuildingSystem.Tick();
                if (worked) return;
            }
            if (trails)
            {
                _trailsDirty = false;
                _nextTrails = now + TrailSeconds;
                using (FrameProfiler.Measure("路网·收小径")) CollectTrails();
                Version++;
                return;
            }
            if (!collect)
            {
                StepJobs(now);
                return;
            }
            using (FrameProfiler.Measure("路网·收路格"))
            {
                if (!_collecting)
                {
                    // 收的中途又变了的，_dirty 再记上，收完这回接着再收
                    _dirty = false;
                    _collecting = true;
                    _nextCollect = now + TickSeconds;
                    _spare.Begin();
                }
                if (!_spare.Step(StepMs)) return;
                _collecting = false;
                (_set, _spare) = (_spare, _set);
                Collect(Lanes, LaneZones, LaneTiles);
                Version++;
            }
        }
        catch (Exception exception)
        {
            _collecting = false;
            LogService.LogWarning($"[EmpireCraft][路网] 结算失败: {exception.Message}");
        }
    }

    private static void Collect(Dictionary<(long, long), RoadPlan> routes, HashSet<int> zones, HashSet<int> tiles)
    {
        zones.Clear();
        tiles.Clear();
        foreach (RoadPlan route in routes.Values)
        {
            zones.UnionWith(route.zones);
            tiles.UnionWith(route.tiles);
        }
    }

    // 小径：所有规划得出来的路线(修没修都算)
    private static void CollectTrails()
    {
        TrailZones = new HashSet<int>();
        TrailEdges = new HashSet<long>(EmpireCraft.Core.PackedKeyComparer.Instance);
        TrailTiles.Clear();
        foreach (RoadPlan plan in Roads.Values)
        {
            if (plan.zones.Count == 0) continue;
            TrailZones.UnionWith(plan.zones);
            TrailEdges.UnionWith(plan.edges);
            for (int i = 0; i < plan.tiles.Count; i++)
                if (i % (DashOn + DashOff) < DashOn) TrailTiles.Add(plan.tiles[i]);
        }
    }

    // 当场整套收完(神力修路，见 RefreshNow)
    private static void CollectRoads()
    {
        _spare.Begin();
        _spare.Step(double.MaxValue);
        (_set, _spare) = (_spare, _set);
    }

    // 一套收好的路格：只收修通的路(按等级)；在修的路从起点画到修到的地方。分段收(见 Step)：一条条路、神力画的路、补斜角
    private sealed class RoadSet
    {
        public readonly HashSet<int> Zones = new(), Tiles = new(), Building = new();
        public readonly Dictionary<int, int> TileGrades = new(), ZoneGrades = new();
        private readonly List<(long, long)> _keys = new();
        private readonly List<int> _painted = new(), _corners = new();
        private readonly Dictionary<int, int> _joints = new();
        private int _stage, _cursor;

        public void Clear()
        {
            Zones.Clear();
            Tiles.Clear();
            Building.Clear();
            TileGrades.Clear();
            ZoneGrades.Clear();
            _keys.Clear();
            _painted.Clear();
            _corners.Clear();
            _joints.Clear();
            _stage = _cursor = 0;
        }

        public void Begin()
        {
            Clear();
            _keys.AddRange(Roads.Keys);
            _painted.AddRange(RoadPaintSystem.Tiles.Keys);
        }

        // 做到用满 limit 毫秒；全收完返回 true
        public bool Step(double limit)
        {
            var watch = SimWatch.StartNew();
            if (_stage == 0)
            {
                while (_cursor < _keys.Count)
                {
                    AddRoad(_keys[_cursor++]);
                    if (watch.Elapsed.TotalMilliseconds >= limit) return false;
                }
                Next();
            }
            if (_stage == 1)
            {
                while (_cursor < _painted.Count)
                {
                    AddPainted(_painted[_cursor++]);
                    if ((_cursor & 63) == 0 && watch.Elapsed.TotalMilliseconds >= limit) return false;
                }
                _corners.AddRange(TileGrades.Keys);
                Next();
            }
            if (EmpireWorld.Current == null) return true;
            while (_cursor < _corners.Count)
            {
                Connect(_corners[_cursor++]);
                if ((_cursor & 63) == 0 && watch.Elapsed.TotalMilliseconds >= limit) return false;
            }
            foreach (var pair in _joints)
            {
                Tiles.Add(pair.Key);
                Building.Remove(pair.Key);
                TileGrades[pair.Key] = pair.Value;
            }
            return true;
        }

        private void Next()
        {
            _stage++;
            _cursor = 0;
        }

        private void AddRoad((long, long) key)
        {
            RoadLink link = RoadBuildingSystem.Get(key);
            if (link == null || !Roads.TryGetValue(key, out RoadPlan plan)) return;
            if (link.grade > 0)
            {
                Zones.UnionWith(plan.zones);
                Tiles.UnionWith(plan.tiles);
                foreach (int tile in plan.tiles)
                    TileGrades[tile] = TileGrades.TryGetValue(tile, out int grade) ? Math.Max(grade, link.grade) : link.grade;
                foreach (int zone in plan.zones)
                    ZoneGrades[zone] = ZoneGrades.TryGetValue(zone, out int grade) ? Math.Max(grade, link.grade) : link.grade;
            }
            if (link.building > 0 && plan.terrain > 0f)
            {
                int built = Mathf.FloorToInt(plan.tiles.Count * Mathf.Clamp01(link.progress / plan.terrain));
                for (int i = 0; i < built; i++)
                    if (!TileGrades.ContainsKey(plan.tiles[i])) Building.Add(plan.tiles[i]);
            }
        }

        // 神力画的路(见 RoadPaintSystem)：按格并进来
        private void AddPainted(int id)
        {
            Cell tile = RoadPaintSystem.TileOf(id);
            if (tile?.Zone == null || !RoadPaintSystem.Tiles.TryGetValue(id, out PaintedRoad road) || road.grade <= 0) return;
            int grade = road.grade, zone = tile.Zone.Index;
            Tiles.Add(id);
            Zones.Add(zone);
            Building.Remove(id);
            TileGrades[id] = TileGrades.TryGetValue(id, out int had) ? Math.Max(had, grade) : grade;
            ZoneGrades[zone] = ZoneGrades.TryGetValue(zone, out int zoneHad) ? Math.Max(zoneHad, grade) : grade;
        }

        // 只有一个角相接的两格路(格子寻路八方向、直线落格，斜着走的地方就是这样)：画出来是断的，路两侧还描着深色的边，
        // 一格一格像虚线(用户 2026-10-22 "无论是大路还是小路总是保证他们是连接的""不要有断开")。
        // 在两格共有的两个正邻格里补一格把它们接成边挨边的：先挑陆地，河湖要能架桥的等级(官道起)才补，海面、山、城墙不补；
        // 等级取两格较低的。大路、小路、神力画的路一视同仁。接头只管画(路格)，不算进有路的地块(不改行军、教化、后勤)
        private void Connect(int id)
        {
            Cell tile = EmpireWorld.Current.CellAt(id);
            if (tile == null) return;
            int own = TileGrades[id];
            // 每对斜邻只看一次(右上、右下)
            for (int dy = -1; dy <= 1; dy += 2)
            {
                Cell corner = EmpireWorld.Current.CellAt(tile.X + 1, tile.Y + dy);
                if (corner?.Record == null || !TileGrades.TryGetValue(corner.Index, out int other)) continue;
                Cell side = EmpireWorld.Current.CellAt(tile.X + 1, tile.Y), across = EmpireWorld.Current.CellAt(tile.X, tile.Y + dy);
                if (Has(side) || Has(across)) continue;
                int grade = Math.Min(own, other);
                Cell joint = JointTile(side, grade) ?? JointTile(across, grade) ??
                             JointTile(side, grade, water: true) ?? JointTile(across, grade, water: true);
                if (joint != null) _joints[joint.Index] = grade;
            }
        }

        // 已经有路，或已经补过接头
        private bool Has(Cell tile) => tile?.Record != null && (TileGrades.ContainsKey(tile.Index) || _joints.ContainsKey(tile.Index));
    }

    private const int BridgeGrade = 3;

    // 这一格上有没有修通的路(各国修的干道、神力画的路)；军牌沿路走也用(见 CorpsSystem.MarchLine、TerrainSystem.StepCost)
    internal static bool IsRoadTile(Cell tile) => tile?.Record != null && TileGrades.ContainsKey(tile.Index);

    // 能补成接头的格：走得了(不是山、城墙、岩浆)；water 为假时只要陆地，为真时水面要能架桥的等级
    private static Cell JointTile(Cell tile, int grade, bool water = false)
    {
        if (tile?.Record == null || tile.Zone == null || tile.Type.Ocean || TileStep(tile) < 0f) return null;
        bool wet = RequiresBridge(tile);
        if (!water) return wet ? null : tile;
        return wet && grade >= BridgeGrade ? tile : null;
    }

    private static bool Fresh(Dictionary<(long, long), RoadPlan> routes, (long, long) key, float now) =>
        routes.TryGetValue(key, out RoadPlan route) && now - route.at < StaleSeconds && now >= route.at;

    private static void Prune(Dictionary<(long, long), RoadPlan> routes, HashSet<(long, long)> wanted)
    {
        foreach (var key in routes.Keys.Where(key => !wanted.Contains(key)).ToList())
        {
            routes.Remove(key);
            _dirty = true;
        }
    }

    #region 陆路

    // 排队找路的：修得了的陆路、小径、航线，按这个先后算
    private enum JobKind { Road, Trail, Lane }

    private static readonly Queue<((long, long) key, JobKind kind)> Jobs = new();
    private static readonly int[] JobsLeft = new int[3];

    private static void ClearJobs()
    {
        Jobs.Clear();
        Array.Clear(JobsLeft, 0, JobsLeft.Length);
    }

    private static void Enqueue((long, long) key, JobKind kind)
    {
        Jobs.Enqueue((key, kind));
        JobsLeft[(int)kind]++;
    }

    // 每帧算几条(以前每秒那一帧里连着算好几条，一下二十来毫秒；陆路没算完时航线一条都轮不到)
    private static void StepJobs(float now)
    {
        var watch = SimWatch.StartNew();
        while (Jobs.Count > 0)
        {
            var (key, kind) = Jobs.Dequeue();
            JobsLeft[(int)kind]--;
            City first = EmpireWorld.Current.CityByKey(key.Item1), second = EmpireWorld.Current.CityByKey(key.Item2);
            // 排队途中没了的城，下回扫描自会去掉
            if (first != null && second != null && !first.IsGone() && !second.IsGone() &&
                first.SeatCell() is { } from && second.SeatCell() is { } to)
            {
                if (kind == JobKind.Lane)
                {
                    using (FrameProfiler.Measure("路网·航线找路")) Lanes[key] = BuildLane(first, second, now);
                    _dirty = true;
                }
                else Build(key, from, to, now);
            }
            if (JobsLeft[(int)JobKind.Road] == 0) RoadPlansComplete = true;
            if (Jobs.Count == 0) PlansComplete = true;
            if (watch.Elapsed.TotalMilliseconds >= JobMs) return;
        }
    }

    private static void TickRoads(float now)
    {
        var wanted = new HashSet<(long, long)>();
        foreach (City city in EmpireWorld.Current.Cities)
        {
            Cell from = city?.SeatCell();
            if (from == null || city.IsGone() || CityStyleSystem.Roadless(city)) continue;
            foreach (City other in city.NeighbourCities)
            {
                Cell to = other?.SeatCell();
                if (to == null || other.IsGone() || other.Key <= city.Key || !from.IsSameIsland(to) ||
                    CityStyleSystem.Roadless(other)) continue;
                if (Bypassed(city, other, from, to)) continue;
                Plan((city.Key, other.Key), now, wanted, JobKind.Road);
            }
        }
        // 已经修了(或在修)的路照旧保留，即使后来两城之间又建了新城
        foreach (var key in RoadBuildingSystem.All.Keys.ToList())
        {
            if (wanted.Contains(key)) continue;
            City first = EmpireWorld.Current.CityByKey(key.Item1), second = EmpireWorld.Current.CityByKey(key.Item2);
            if (CityStyleSystem.Roadless(first) || CityStyleSystem.Roadless(second)) continue;
            Cell from = first?.SeatCell(), to = second?.SeatCell();
            if (from != null && to != null) Plan(key, now, wanted, JobKind.Road);
        }
        RoadPlansComplete = JobsLeft[(int)JobKind.Road] == 0;
        // 小径：游牧营地连着的路线、只隔着无人区的两城(修路的算完了才轮到它们)
        foreach (City city in EmpireWorld.Current.Cities)
        {
            Cell from = city?.SeatCell();
            if (from == null || city.IsGone()) continue;
            bool roadless = CityStyleSystem.Roadless(city);
            foreach (City other in city.NeighbourCities)
            {
                Cell to = other?.SeatCell();
                if (to == null || other.IsGone() || other.Key <= city.Key || !from.IsSameIsland(to) ||
                    !roadless && !CityStyleSystem.Roadless(other)) continue;
                if (Bypassed(city, other, from, to)) continue;
                Plan((city.Key, other.Key), now, wanted, JobKind.Trail);
            }
            foreach (City other in WildernessNeighbours.Of(city))
            {
                Cell to = other?.SeatCell();
                if (to == null || other.IsGone() || other.Key <= city.Key || !from.IsSameIsland(to) ||
                    city.NeighbourCities.Contains(other)) continue;
                if (BypassedAcross(city, other, from, to)) continue;
                Plan((city.Key, other.Key), now, wanted, JobKind.Trail);
            }
        }
        int planned = Roads.Count;
        Prune(Roads, wanted);
        if (Roads.Count != planned) _trailsDirty = true;
        PlansComplete = Jobs.Count == 0;
    }

    // 这条路要不要(重新)找路：要就排上队(已修的路线不再重算，免得路自己挪地方)
    private static void Plan((long, long) key, float now, HashSet<(long, long)> wanted, JobKind kind)
    {
        // 几处都要的只排一回
        if (!wanted.Add(key)) return;
        if (!Roads.ContainsKey(key) || !Built(key) && !Fresh(Roads, key, now)) Enqueue(key, kind);
    }

    private static bool Built((long, long) key) =>
        RoadBuildingSystem.Get(key) is { } link && (link.grade > 0 || link.building > 0);

    private static void Build((long, long) key, Cell from, Cell to, float now)
    {
        // 排队途中修了的，照旧留着原来的路线
        bool built = Built(key), known = Roads.TryGetValue(key, out RoadPlan old);
        if (known && built) return;
        RoadPlan plan;
        using (FrameProfiler.Measure("路网·陆路找路")) plan = BuildRoad(from, to, now);
        plan.cities = key;
        // 过期重算多半还是原路：真换了路才重算通行
        if (!known || !old.zones.SequenceEqual(plan.zones) || !old.tiles.SequenceEqual(plan.tiles)) _trailsDirty = true;
        Roads[key] = plan;
        // 只有修了(在修)的路要重收路格；没修的路线不画，不必重收
        if (built) _dirty = true;
    }

    // 两城之间另有一座城比它们彼此都近：经那座城走，不另修直路
    private static bool Bypassed(City a, City b, Cell ta, Cell tb)
    {
        float ab = Squared(ta, tb);
        // 两城的邻城各看一遍(不拼成一串，每对邻城每五秒一回，省得分配)；有一座合乎就是，先后不影响结果
        foreach (City c in a.NeighbourCities)
            if (Between(c, a, b, ta, tb, ab)) return true;
        foreach (City c in b.NeighbourCities)
            if (Between(c, a, b, ta, tb, ab)) return true;
        return false;
    }

    private static bool Between(City c, City a, City b, Cell ta, Cell tb, float ab)
    {
        Cell tc = c?.SeatCell();
        if (tc == null || c == a || c == b || c.IsGone() || !tc.IsSameIsland(ta)) return false;
        return Squared(ta, tc) < ab && Squared(tc, tb) < ab;
    }

    // 隔着无人区的两城：另有一座城(地块相接的或也隔着无人区的)比它们彼此都近，就经那座城走，走廊不至于铺满一片无人区
    private static bool BypassedAcross(City a, City b, Cell ta, Cell tb)
    {
        if (Bypassed(a, b, ta, tb)) return true;
        float ab = Squared(ta, tb);
        foreach (City c in WildernessNeighbours.Of(a).Concat(WildernessNeighbours.Of(b)))
        {
            Cell tc = c?.SeatCell();
            if (tc == null || c == a || c == b || c.IsGone() || !tc.IsSameIsland(ta)) continue;
            if (Squared(ta, tc) < ab && Squared(tc, tb) < ab) return true;
        }
        return false;
    }

    private static int DeltaX(Cell from, Cell to) =>
        Orbis.Flat.FlatTerrainAnalysis.WrappedDX(to.X, from.X, from.World.Width);

    private static float Squared(Cell a, Cell b) => Land.SquaredDist(a, b);

    private static RoadPlan BuildRoad(Cell from, Cell to, float now)
    {
        var route = new RoadPlan { at = now };
        Cell goal = to.Zone;
        List<Cell> path = FindZones(from.Zone, goal, zone => RoadStep(zone, goal), RoadCost);
        if (path == null) return route;
        // 地形代价(翻山、穿沼泽丛林、大河、大绕路都高)：最高等级的路也修不通的不规划
        float terrain = 0f;
        for (int i = 1; i < path.Count; i++)
            terrain += Terrain(path[i]) * (path[i].X != path[i - 1].X && path[i].Y != path[i - 1].Y ? 1.41f : 1f);
        route.terrain = Mathf.Max(1f, terrain);
        route.straight = Mathf.Max(1f, Distance(from.Zone, goal));
        if (route.terrain > route.straight * RoadBuildingSystem.DetourLimit(RoadBuildingSystem.MaxGrade)) return route;
        // 格子一级：走廊里绕不过山的不修。城池全图筑了城墙的城只从城门进出(见 CityPlanWorks)，大城的城门可能在走廊三圈以外，
        // 再把两头城的地全算进走廊找一回
        List<Cell> tiles = FindTiles(from, to, Corridor(path, 1)) ?? FindTiles(from, to, Corridor(path, WideCorridor));
        if (tiles == null && (CityPlanWorks.Walled(from.Zone?.City) || CityPlanWorks.Walled(to.Zone?.City)))
            tiles = FindTiles(from, to, WithCities(Corridor(path, WideCorridor), from, to));
        if (tiles == null) return new RoadPlan { at = now };
        for (int i = 1; i < tiles.Count; i++)
        {
            Cell a = tiles[i - 1].Zone, b = tiles[i].Zone;
            if (a != null && b != null && a != b) route.edges.Add(EdgeKey(a.Index, b.Index));
        }
        foreach (Cell tile in tiles)
            if (tile.Zone != null && (route.zones.Count == 0 || route.zones[route.zones.Count - 1] != tile.Zone.Index) &&
                !route.zones.Contains(tile.Zone.Index))
                route.zones.Add(tile.Zone.Index);
        DrawRoad(tiles, route.tiles);
        return route;
    }

    private static float RoadStep(Cell zone, Cell goal)
    {
        if (zone != goal && (TerrainSystem.ImpassableGround(zone) || SeaRegionSystem.IsSea(zone) ||
                             MountainShare(zone) >= MountainZoneShare)) return -1f;
        return (RoadZones.Contains(zone.Index) ? RoadCost : 1f) * Terrain(zone);
    }

    // 地块里山、高峰格子占几成(地形少变，算一次记下)
    private static float MountainShare(Cell zone)
    {
        if (MountainShares.TryGetValue(zone.Index, out float share)) return share;
        int mountains = 0, total = 0;
        foreach (Cell tile in zone.Tiles ?? Array.Empty<Cell>())
        {
            if (tile?.Type == null) continue;
            total++;
            if (Mountain(tile) && !tile.Type.Wall && !MapWallSystem.Contains(tile)) mountains++;
        }
        share = total == 0 ? 0f : mountains / (float)total;
        MountainShares[zone.Index] = share;
        return share;
    }

    // 山、高峰、原版城墙与图层城墙(见 MapWallSystem)：路不走；丘陵可以。城墙不算进地块的山地占比(一格宽的线，绕过去就行)。
    // 关城压着的关门(见 WallGateSystem)照走：以前城墙格一律当山，关挨着墙筑也过不去
    private static bool Mountain(Cell tile) => tile.Type != null &&
        (tile.Type.Mountains || tile.Type.Block && !tile.Type.Wall || MapWallSystem.Blocks(tile));

    // 走进这一格的代价：山不走，丘陵加倍，水面是桥，已有的路便宜
    internal static bool RequiresBridge(Cell tile) => tile.Type.Liquid ||
        tile.World.Map.Water[tile.Index] == Orbis.Flat.WaterKind.River;

    private static float TileStep(Cell tile)
    {
        if (tile?.Type == null || Mountain(tile) || tile.Type.Ocean || tile.Type.Lava) return -1f;
        float cost = RequiresBridge(tile) ? BridgeTileCost : tile.Type.Rocks ? HillTileCost : 1f;
        return RoadTiles.Contains(tile.Index) ? cost * RoadCost : cost;
    }

    // 走廊：地块路线经过的地块及其周围 ring 圈
    private static HashSet<int> Corridor(List<Cell> path, int ring)
    {
        var corridor = new HashSet<int>();
        ZoneGrid zones = EmpireWorld.Current.Zones;
        foreach (Cell zone in path)
            for (int dx = -ring; dx <= ring; dx++)
                for (int dy = -ring; dy <= ring; dy++)
                    if (zones.Get(zone.X + dx, zone.Y + dy) is Cell next) corridor.Add(next.Index);
        return corridor;
    }

    // 走廊加上两头城的全部地块(城门落在本城的地上)
    private static HashSet<int> WithCities(HashSet<int> corridor, Cell from, Cell to)
    {
        foreach (Cell end in new[] { from, to })
        {
            City city = end?.Zone?.City;
            if (city?.Zones == null) continue;
            foreach (Cell zone in city.Zones)
                if (zone != null) corridor.Add(zone.Index);
        }
        return corridor;
    }

    private static readonly List<(float key, Cell tile)> TileHeap = new();
    private static float[] _tileCost = Array.Empty<float>();
    private static Cell[] _tilePrevious = Array.Empty<Cell>();
    private static int[] _tileSeen = Array.Empty<int>(), _tileClosed = Array.Empty<int>();
    private static int _tileRound;

    // 格子一级的 A*(八方向，斜走乘 1.41)，只走走廊里的格子；两端是城心
    private static List<Cell> FindTiles(Cell from, Cell to, HashSet<int> corridor)
    {
        if (from == null || to == null) return null;
        int start = from.Index, goal = to.Index;
        // 三张表按格编号开成数组反复用(以前每条路新建三张哈希表，上万格的账全落进内存回收)：标记等于这一回的才算数
        int size = from.World.Map.Count;
        if (_tileSeen.Length != size || _tileRound >= int.MaxValue - 2)
        {
            _tileCost = new float[size];
            _tilePrevious = new Cell[size];
            _tileSeen = new int[size];
            _tileClosed = new int[size];
            _tileRound = 0;
        }
        int round = ++_tileRound, closed = 0;
        float[] cost = _tileCost;
        Cell[] previous = _tilePrevious;
        int[] seen = _tileSeen, done = _tileClosed;
        cost[start] = 0f;
        previous[start] = null;
        seen[start] = round;
        var open = TileHeap;
        open.Clear();
        open.Add((0f, from));
        while (open.Count > 0 && closed < MaxTileSearch)
        {
            Cell tile = PopTile(open);
            int id = tile.Index;
            if (id == goal) break;
            if (done[id] == round) continue;
            done[id] = round;
            closed++;
            float here = cost[id];
            foreach (Cell next in tile.NeighboursAll ?? Array.Empty<Cell>())
            {
                if (next?.Zone == null || done[next.Index] == round || !corridor.Contains(next.Zone.Index)) continue;
                float enter = next.Index == goal ? 1f : TileStep(next);
                if (enter < 0f || MapWallSystem.CutsCorner(tile.X, tile.Y, next.X, next.Y)) continue;
                if (next.X != tile.X && next.Y != tile.Y) enter *= 1.41f;
                float total = here + enter;
                int at = next.Index;
                if (seen[at] == round && cost[at] <= total) continue;
                seen[at] = round;
                cost[at] = total;
                previous[at] = tile;
                PushTile(open, (total + Land.Dist(next, to) * RoadCost, next));
            }
        }
        if (seen[goal] != round || previous[goal] == null) return null;
        var path = new List<Cell>();
        for (Cell tile = to; tile != null; tile = previous[tile.Index])
        {
            path.Add(tile);
            if (tile.Index == start) break;
        }
        path.Reverse();
        return path;
    }

    private static void PushTile(List<(float key, Cell tile)> heap, (float key, Cell tile) item)
    {
        heap.Add(item);
        int i = heap.Count - 1;
        while (i > 0)
        {
            int parent = (i - 1) / 2;
            if (heap[parent].key <= heap[i].key) break;
            (heap[parent], heap[i]) = (heap[i], heap[parent]);
            i = parent;
        }
    }

    private static Cell PopTile(List<(float key, Cell tile)> heap)
    {
        Cell top = heap[0].tile;
        int last = heap.Count - 1;
        heap[0] = heap[last];
        heap.RemoveAt(last);
        int i = 0;
        while (true)
        {
            int left = 2 * i + 1, right = left + 1, smallest = i;
            if (left < heap.Count && heap[left].key < heap[smallest].key) smallest = left;
            if (right < heap.Count && heap[right].key < heap[smallest].key) smallest = right;
            if (smallest == i) break;
            (heap[smallest], heap[i]) = (heap[i], heap[smallest]);
            i = smallest;
        }
        return top;
    }

    // 格子路线落成路：拉直成几段(拉直的线不压山、不比原路贵)，削角平滑两遍；平滑后压到山就用拉直的线，
    // 再不行用原路。过水处照画(桥)
    private static void DrawRoad(List<Cell> path, List<int> tiles)
    {
        var prefix = new float[path.Count];
        for (int i = 1; i < path.Count; i++)
        {
            float step = Mathf.Max(0f, TileStep(path[i]));
            if (path[i].X != path[i - 1].X && path[i].Y != path[i - 1].Y) step *= 1.41f;
            prefix[i] = prefix[i - 1] + step;
        }
        var pulled = new List<Vector2> { new(path[0].X, path[0].Y) };
        int anchor = 0;
        while (anchor < path.Count - 1)
        {
            int best = anchor + 1;
            for (int j = anchor + 2; j < path.Count && j - anchor <= MaxPull; j++)
            {
                float line = LineCost(path[anchor], path[j]);
                if (line >= 0f && line <= (prefix[j] - prefix[anchor]) * 1.1f + 0.5f) best = j;
            }
            pulled.Add(new Vector2(pulled[pulled.Count - 1].x + DeltaX(path[anchor], path[best]), path[best].Y));
            anchor = best;
        }
        List<Cell> drawn = Raster(Chaikin(Chaikin(pulled))) ?? Raster(pulled) ?? path;
        int last = -1;
        foreach (Cell tile in drawn)
        {
            int id = tile.Index;
            if (id == last) continue;
            tiles.Add(id);
            last = id;
        }
    }

    // 两格之间的直线(不含起点)的代价；压到山返回 -1
    private static float LineCost(Cell a, Cell b)
    {
        float total = 0f;
        int x0 = a.X, y0 = a.Y, x1 = a.X + DeltaX(a, b), y1 = b.Y;
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
        int px = x0, py = y0;
        for (int guard = 0; guard < 512 && (x0 != x1 || y0 != y1); guard++)
        {
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
            Cell tile = EmpireWorld.Current.CellAt(x0, y0);
            float step = tile == b ? 1f : TileStep(tile);
            if (step < 0f || MapWallSystem.CutsCorner(px, py, x0, y0)) return -1f;
            total += x0 != px && y0 != py ? step * 1.41f : step;
            px = x0;
            py = y0;
        }
        return total;
    }

    // 折线落到格子上(不分水陆)；压到山返回 null
    private static List<Cell> Raster(List<Vector2> points)
    {
        var result = new List<Cell>();
        if (points.Count == 0) return result;
        Cell first = EmpireWorld.Current.CellAt(Mathf.RoundToInt(points[0].x), Mathf.RoundToInt(points[0].y));
        Cell end = EmpireWorld.Current.CellAt(Mathf.RoundToInt(points[points.Count - 1].x), Mathf.RoundToInt(points[points.Count - 1].y));
        for (int i = 0; i + 1 < points.Count; i++)
        {
            int x0 = Mathf.RoundToInt(points[i].x), y0 = Mathf.RoundToInt(points[i].y);
            int x1 = Mathf.RoundToInt(points[i + 1].x), y1 = Mathf.RoundToInt(points[i + 1].y);
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            for (int guard = 0; guard < 4096; guard++)
            {
                Cell tile = EmpireWorld.Current.CellAt(x0, y0);
                if (tile == null) return null;
                if (result.Count == 0 || result[result.Count - 1] != tile)
                {
                    if (tile != first && tile != end && TileStep(tile) < 0f) return null;
                    Cell previous = result.Count == 0 ? null : result[result.Count - 1];
                    if (previous != null && MapWallSystem.CutsCorner(previous.X, previous.Y, tile.X, tile.Y)) return null;
                    result.Add(tile);
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }
        return result;
    }

    // 地形代价：平地 1，山地沼泽丛林乘 RoughCost，多水的地块(大河、湖)乘 RiverCost
    private static float Terrain(Cell zone)
    {
        float cost = 1f;
        if (TerrainSystem.SlowsMarch(zone)) cost *= RoughCost;
        if (zone.LiquidCount * 4 > zone.GroundCount + zone.LiquidCount) cost *= RiverCost;
        return cost;
    }

    #endregion

    #region 海路

    private static void TickLanes(float now)
    {
        if (now >= _nextPorts || _nextPorts - now > PortSeconds)
        {
            _nextPorts = now + PortSeconds;
            PortBerths.Clear();
            WantedLanes.Clear();
            foreach (City city in EmpireWorld.Current.Cities)
                if (CityGatheringSites.TryGetOceanBerth(city, out Cell berth)) PortBerths.Add(city, berth);

            foreach (var entry in PortBerths)
            {
                City port = entry.Key;
                var nearest = PortBerths.Where(p => p.Key != port)
                    .Select(p => (city: p.Key, distance: LaneDistance(entry.Value, p.Value)))
                    .Where(p => p.distance <= LaneMaxZones).OrderBy(p => p.distance).ThenBy(p => p.city.Key).ToList();
                void Want(City other)
                {
                    WantedLanes.Add(port.Key < other.Key ? (port.Key, other.Key) : (other.Key, port.Key));
                }
                for (int i = 0; i < Math.Min(LaneNeighbours, nearest.Count); i++) Want(nearest[i].city);
                var overseas = nearest.FirstOrDefault(p => !p.city.SeatCell().IsSameIsland(port.SeatCell()));
                if (overseas.city != null) Want(overseas.city);
            }
            Prune(Lanes, WantedLanes);
        }

        foreach (var key in WantedLanes)
        {
            var from = EmpireWorld.Current.CityByKey(key.Item1);
            var to = EmpireWorld.Current.CityByKey(key.Item2);
            if (from == null || to == null || from.IsGone() || to.IsGone())
            {
                if (Lanes.Remove(key)) _dirty = true;
                continue;
            }
            if (Fresh(Lanes, key, now))
            {
                var path = Lanes[key].zones;
                if (path.Count == 0 || path[0] == PortBerths[from].Index && path[path.Count - 1] == PortBerths[to].Index) continue;
            }
            Enqueue(key, JobKind.Lane);
        }
        PlansComplete = Jobs.Count == 0;
    }

    private static int LaneDistance(Cell a, Cell b) =>
        Math.Max(Math.Abs(DeltaX(a, b)), Math.Abs(a.Y - b.Y));

    private static RoadPlan BuildLane(City from, City to, float now)
    {
        var route = new RoadPlan { at = now };
        Cell a = PortBerths[from], b = PortBerths[to];
        var map = a.World.Map;
        float Step(Cell cell) => Orbis.Flat.FlatSeaNavigation.IsMarineCell(map, cell.Index)
            ? (LaneZones.Contains(cell.Index) ? RoadCost : 1f) : -1f;
        bool Passage(Cell x, Cell y) => Orbis.Flat.FlatSeaNavigation.IsWaterPassage(map, x.Index, y.Index);
        var path = FindZones(a, b, Step, RoadCost);
        if (path == null) return route;
        // Most deep-water routes are valid immediately. Only check all expanded edges
        // when a chosen leg crosses a shoreline or an island inside the model cell.
        for (int i = 1; i < path.Count; i++)
            if (!Passage(path[i - 1], path[i]))
            {
                path = FindZones(a, b, Step, RoadCost, Passage);
                break;
            }
        if (path == null || path.Count > LaneDistance(a, b) * LaneDetour + 6) return route;
        for (int i = 0; i < path.Count; i++)
        {
            int id = path[i].Index;
            route.zones.Add(id);
            if (i % (DashOn + DashOff) < DashOn) route.tiles.Add(id);
        }
        return route;
    }

    // 海上寻路(航线、运兵船、舰队共用)：海面代价 1，航线上 0.6，近岸与海峡 3，两端港口城(登陆城)的地块 2，陆地不走。
    // allowed：额外限制能走的海面(运兵只走航线上的海区)；ports：两端可以穿过的城
    public static List<Cell> SeaPath(Cell from, Cell to, City fromCity = null, City toCity = null,
        Func<Cell, bool> allowed = null)
    {
        if (from == null || to == null) return null;
        return FindZones(from, to, zone =>
        {
            if (zone == to || zone == from) return HarbourCost;
            City owner = zone.City;
            bool harbour = owner != null && (owner == fromCity || owner == toCity);
            if (SeaRegionSystem.IsSea(zone))
                return allowed != null && !allowed(zone) ? -1f : LaneZones.Contains(zone.Index) ? RoadCost : 1f;
            if (zone.OnEdge) return -1f;
            if (zone.LiquidCount >= 16) return CoastCost;
            return harbour ? HarbourCost : -1f;
        }, RoadCost);
    }

    #endregion

    #region 平滑与落格

    // A host zone is a single ORBIS cell. Unwrap before smoothing so dateline neighbours stay adjacent.
    public static List<Vector2> Smooth(IReadOnlyList<Cell> path, Cell start = null, Cell end = null)
    {
        var points = new List<Vector2>();
        if (path == null || path.Count == 0) return points;
        Cell previous = start ?? path[0];
        float x = previous.X;
        points.Add(new Vector2(x, previous.Y));
        for (int i = 1; i < path.Count; i++)
        {
            Cell cell = i == path.Count - 1 ? end ?? path[i] : path[i];
            x += DeltaX(previous, cell);
            points.Add(new Vector2(x, cell.Y));
            previous = cell;
        }
        return Chaikin(Chaikin(points));
    }

    public static Vector2 Jittered(Cell zone) => zone.PosV;

    private static List<Vector2> Chaikin(List<Vector2> points)
    {
        if (points.Count < 3) return points;
        var result = new List<Vector2>(points.Count * 2) { points[0] };
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vector2 a = points[i], b = points[i + 1];
            result.Add(Vector2.Lerp(a, b, 0.25f));
            result.Add(Vector2.Lerp(a, b, 0.75f));
        }
        result.Add(points[points.Count - 1]);
        return result;
    }

    #endregion

    #region 寻路

    // 地块一级的 A*(八方向，斜走乘 1.41)；step 返回进入这块的代价，负数为不可走；minStep 是最低的单步代价(估价用)
    // 寻路用的表按地块编号记在数组里反复用，印记不等于这一趟的就算没走过：以前每趟新建两张字典一个集合。
    // 只在主线程寻(后台那份见 FrontSystem.March)，代价函数里不能再寻路
    private static float[] _searchCost = Array.Empty<float>();
    private static int[] _searchBack = Array.Empty<int>(), _searchSeen = Array.Empty<int>(), _searchClosed = Array.Empty<int>();
    private static int _searchStamp;
    private static readonly List<(float key, Cell zone)> SearchOpen = new();

    private static void ResetSearch()
    {
        _searchCost = Array.Empty<float>();
        _searchBack = _searchSeen = _searchClosed = Array.Empty<int>();
        _searchStamp = 0;
        SearchOpen.Clear();
    }

    internal static List<Cell> FindZones(Cell from, Cell to, Func<Cell, float> step, float minStep,
        Func<Cell, Cell, bool> passage = null, int searchLimit = MaxSearch)
    {
        if (from == null || to == null) return null;
        if (from == to) return new List<Cell> { from };
        int count = from.World.Map.Count;
        if (_searchCost.Length != count)
        {
            ResetSearch();
            _searchCost = new float[count];
            _searchBack = new int[count];
            _searchSeen = new int[count];
            _searchClosed = new int[count];
        }
        int stamp = ++_searchStamp, closed = 0;
        _searchCost[from.Index] = 0f;
        _searchBack[from.Index] = -1;
        _searchSeen[from.Index] = stamp;
        List<(float key, Cell zone)> open = SearchOpen;
        open.Clear();
        open.Add((0f, from));
        while (open.Count > 0 && closed < searchLimit)
        {
            Cell zone = CorpsSystem.PopMin(open);
            if (zone == to) break;
            if (_searchClosed[zone.Index] == stamp) continue;
            _searchClosed[zone.Index] = stamp;
            closed++;
            float here = _searchCost[zone.Index];
            foreach (Cell next in zone.NeighboursAll)
            {
                if (next == null || _searchClosed[next.Index] == stamp) continue;
                float enter = step(next);
                if (enter < 0f) continue;
                if (next.X != zone.X && next.Y != zone.Y) enter *= 1.41f;
                float total = here + enter;
                if (_searchSeen[next.Index] == stamp && _searchCost[next.Index] <= total) continue;
                if (passage != null && !passage(zone, next)) continue;
                _searchCost[next.Index] = total;
                _searchBack[next.Index] = zone.Index;
                _searchSeen[next.Index] = stamp;
                CorpsSystem.PushHeap(open, (total + Distance(next, to) * minStep, next));
            }
        }
        open.Clear();
        if (_searchSeen[to.Index] != stamp) return null;
        var path = new List<Cell>();
        for (int id = to.Index; id >= 0; id = _searchBack[id])
        {
            path.Add(from.World.CellAt(id));
            if (id == from.Index) break;
        }
        path.Reverse();
        return path;
    }

    private static float Distance(Cell a, Cell b) => Land.Dist(a, b);

    #endregion
}
}
