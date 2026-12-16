// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Warfare/FrontSystem.Parallel.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Time = EmpireCraft.Core.FrameClock;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace EmpireCraft.Core
{

// 陆上战线段多核算(用户 2026-11-14 "服务终端请一定要用多核优化，因为是纯数据"，选"先拆军团战线")：
// 大地图上每月逐国算陆上战线段(见 LandSectors：够不够得着、陆路搜索、可下手地块)占了军团战线的大半(实测第 2 档东亚每步 18 毫秒)。
// 现在分派到一国、这一帧还没算过它那份时，把队里接下来几国一起拿出来，各签名一份，几个工作线程同时算：
//   · 地形层(主线程滚动重建，每帧花一点)：每块地过不过得去、是不是海、与各邻块之间隔不隔山脊；
//   · 归属层(主线程每批取一次)：每块地眼下归谁控制，本方与各国的敌友、借道；本方的城、要看的敌城与它们的位置；
//   · 工作线程只读这两层与世界里不会变的结构(地块的邻块、城的地块表)，不碰懒加载的缓存、不调 Unity 的接口；
//   · 主线程落地：陆路缓存、借道记录照顺序写回；只靠水师辐射才够得着的城(见 StraitReach)与它的可下手地块仍在主线程照原样算。
// 结果与逐国算一样(同一帧里的世界；城心每批现取、路线现查)；地形层只看地形，一年重建一轮(第 2 档大图一轮三四十毫秒)，地形变了至多慢这么久。
// 核对：VerifyParallelSectors 打开时每份再照原样算一遍，逐城逐块比，对不上的记下(独立服务器 --verify-fronts)
//
// 游戏里改在后台算(用户 2026-12-15 "能不能换个更加流畅的算法""掉帧最多的就是这个军团")：上面那套主线程要停下来等，又因为各国分几帧分派，
// 每隔一帧快照、敌友表、战线段就全部作废重来，同一个帝国的几十个成员国跨几帧就重算几遍。现在每月战线分派：
//   · 快照一个月取一次，拷成只读的一份交给后台；打起来、议和、进出帝国(见 DiplomacyStamp)才整份作废重取；
//   · 后台总有 PipelineJobs 份提前在算，主线程从不等：轮到的这国还没算好，这一帧就先不分派(见 SectorsReady、CorpsSystem.AdvanceMonth)；
//   · 同一份整月共用；取用时把这期间已经易手、不再是敌方控制的地块剔掉(见 Refresh)。
// 独立核心照旧当场算(没有画面要顾)；--front-background 让核心也走后台，配 --verify-fronts 在交给后台的当场照原样算一份来比
public static partial class FrontSystem
{
    public static bool ParallelSectors = true;
    public static bool ForceBackground;
    private static bool InBackground => ForceBackground || !SimulationFrameBudget.ServerMilliseconds.HasValue;
    public static bool VerifyParallelSectors;
    // 核对与统计(诊断用)
    public static int ParallelBatches, ParallelSides, VerifiedSides, VerifyMismatches;

    // 已算好的陆上战线段(按敌国签名，见 CachedSectors)：只在算出来的那一帧用
    private static readonly Dictionary<string, List<Sector>> PrefetchedLand = new();
    // 本月在打仗的国(见 _atWar)，查起来快些
    private static readonly HashSet<Realm> AtWarSet = new();

    private const byte FlagImpassable = 1, FlagSea = 2;
    private const byte RelFriendly = 1, RelHostile = 2, RelGrants = 4, RelWild = 8;

    #region 地形层

    // 当前可用的一份(重建完整才换上)与正在建的一份
    private static byte[] _terrainFlags, _cross4, _cross8, _terrainKind;
    private static byte[] _nextFlags, _nextCross4, _nextCross8, _nextKind;
    private static int _layerCursor, _layerSize;
    private static object _layerWorld;
    private static int _layerZoneCount = -1;
    private static double _layerTouchedAt = -1d, _layerDoneAt = -1d;
    // 停了一个多月(太平时不建)：旧的那份作废，从头建；建完一轮隔一年再建下一轮(山、路、城心变得慢；第 2 档大图一轮一百来毫秒)
    private const double LayerIdleSeconds = 5d, LayerRefreshSeconds = 60d;
    // 诊断：上一轮建了多少块、花了几帧几毫秒
    public static int LayerZones, LayerFrames;
    public static double LayerMilliseconds;
    private static int _cycleFrames;
    private static double _cycleMilliseconds;

    private static void ResetParallel()
    {
        _terrainFlags = _cross4 = _cross8 = _terrainKind = null;
        _nextFlags = _nextCross4 = _nextCross8 = _nextKind = null;
        _snap = new Snapshot();
        ResetMarch();
        _layerCursor = 0;
        _layerWorld = null;
        _layerZoneCount = -1;
        _layerTouchedAt = _layerDoneAt = -1d;
        DropSectors();
        AtWarSet.Clear();
    }

    // 现成的战线段、快照、后台在算的全部作废(后台那几份各拿着自己的快照，算完没人取)
    private static void DropSectors()
    {
        SectorCache.Clear();
        SectorSignatures.Clear();
        PrefetchedLand.Clear();
        Pending.Clear();
        CityZones.Clear();
        _snapshotFrame = -1;
        _snapshotTaken = false;
    }

    // 每帧(CorpsSystem.Update)：在打仗时滚动重建地形层，每帧至多花这么多毫秒
    public static void ParallelTick()
    {
        if (!ParallelSectors || EmpireWorld.Current?.Zones?.All == null) return;
        if (_atWar.Count == 0) return;
        List<Cell> zones = EmpireWorld.Current.Zones.All;
        double now = GameClock.Now;
        if (!ReferenceEquals(_layerWorld, EmpireWorld.Current) || _layerZoneCount != zones.Count ||
            _layerTouchedAt >= 0d && (now < _layerTouchedAt || now - _layerTouchedAt > LayerIdleSeconds))
        {
            _terrainFlags = _cross4 = _cross8 = _terrainKind = null;
            _nextFlags = null;
            _layerWorld = EmpireWorld.Current;
            _layerZoneCount = zones.Count;
            _layerDoneAt = -1d;
        }
        _layerTouchedAt = now;
        // 现成的一份还新，不建
        if (_nextFlags == null && _terrainFlags != null && _layerDoneAt >= 0d && now >= _layerDoneAt && now - _layerDoneAt < LayerRefreshSeconds) return;
        using (FrameProfiler.Measure("战线段·地形层")) StepTerrainLayer(zones, SimulationFrameBudget.ServerMilliseconds.HasValue ? 6d : 1.5d);
    }

    private static void StepTerrainLayer(List<Cell> zones, double budget)
    {
        if (_nextFlags == null)
        {
            int size = 0;
            foreach (Cell zone in zones)
                if (zone != null && zone.Index >= size) size = zone.Index + 1;
            _layerSize = size;
            _nextFlags = new byte[size];
            _nextCross4 = new byte[size];
            _nextCross8 = new byte[size];
            _nextKind = new byte[size];
            _layerCursor = 0;
        }
        var watch = SimWatch.StartNew();
        _cycleFrames++;
        while (_layerCursor < zones.Count)
        {
            Cell zone = zones[_layerCursor++];
            if (zone != null && zone.Index >= 0 && zone.Index < _layerSize)
            {
                int id = zone.Index;
                byte flags = 0;
                if (TerrainSystem.ImpassableTerrain(zone)) flags |= FlagImpassable;
                if (SeaRegionSystem.IsSea(zone)) flags |= FlagSea;
                _nextFlags[id] = flags;
                _nextKind[id] = (byte)TerrainSystem.Of(zone);
                _nextCross4[id] = CrossMask(zone, zone.Neighbours);
                _nextCross8[id] = CrossMask(zone, zone.NeighboursAll);
            }
            if ((_layerCursor & 63) == 0 && watch.Elapsed.TotalMilliseconds >= budget)
            {
                _cycleMilliseconds += watch.Elapsed.TotalMilliseconds;
                return;
            }
        }
        LayerZones = zones.Count;
        LayerFrames = _cycleFrames;
        LayerMilliseconds = _cycleMilliseconds + watch.Elapsed.TotalMilliseconds;
        _cycleFrames = 0;
        _cycleMilliseconds = 0d;
        _layerDoneAt = GameClock.Now;
        // 建完一轮：换上，下一帧起再建下一轮
        _terrainFlags = _nextFlags;
        _cross4 = _nextCross4;
        _cross8 = _nextCross8;
        _terrainKind = _nextKind;
        _nextFlags = _nextCross4 = _nextCross8 = _nextKind = null;
    }

    // 第 i 位：只看地形，邻块 i 走得过来(TerrainSystem.CrossableTerrain(邻块, 本块)，同 TargetZones、LandRoute 的问法)；城心每批另取(见 _seat)，路线现查；
    // 邻块多于 8 的不会有
    private static byte CrossMask(Cell zone, Cell[] around)
    {
        if (around == null) return 0;
        byte mask = 0;
        for (int i = 0; i < around.Length && i < 8; i++)
            if (around[i] != null && TerrainSystem.CrossableTerrain(around[i], zone)) mask |= (byte)(1 << i);
        return mask;
    }

    #endregion

    #region 一批

    private sealed class Candidate
    {
        public City City;
        public long CityId;
        public Cell[] Zones;
        public bool InHome, AdjacentHome, WildAdjacent, HasTile;
        public object Island;
        public int X, Y;
        // 城主(Slots 的下标)
        public int Owner = -1;
        // 结果：0 不算、1 算一段、2 要看水师辐射(主线程补)
        public byte State;
        public List<Cell> Targets;
        // 现成的陆路(见 LandRoutes)：-1 没有、0 走不通、1 走得通；走不通的记没记过借道(见 NoteBlocked)
        public sbyte Known = -1;
        public bool KnownNoted;
        public double KnownAt;
    }

    private sealed class SideJob
    {
        public Realm Side;
        public string Signature;
        public Snapshot Snap;
        // 交给后台的：提前替登陆算陆路(见 AheadRoutes)
        public Task Task;
        public bool Ahead;
        // 本国都城(挑登陆的城按离它远近)
        public bool HasSeat;
        public int SeatX, SeatY;
        // 核对用：交给后台的当场照原样算的一份
        public List<Sector> Expected;
        public long RealmId, RouteSignature;
        public int Way;
        public byte[] Relation;
        public readonly List<Candidate> Candidates = new();
        public (object island, int x, int y)[] Home;
        // 算出来的陆路(城, 走得通)与走不通的城：主线程照顺序写回
        // noted 为假：提前替登陆算的，走不通先不记借道，真问到时再记(见 LandRoute)
        public readonly List<(Candidate city, bool found, double at, bool noted)> Routes = new();
        public Exception Error;
    }

    // 交给工作线程的一份只读快照：建好以后不再改
    private sealed class Snapshot
    {
        // 每块地眼下归谁控制(Slots 的下标，无主 -1)、是不是城心那块
        public int[] Owner;
        public bool[] Seat;
        public byte[] Wild, Terrain, Cross4, Cross8, Kind;
        public HashSet<int> Trails;
        public HashSet<long> Spans;
        public double Now;
    }

    // 工作线程各自的搜索用表
    [ThreadStatic] private static int[] _kernelSeen;
    [ThreadStatic] private static int _kernelStamp;
    [ThreadStatic] private static Queue<Cell> _kernelQueue;

    // 同一帧分派只调整军团命令，多批搜索可以共用地块归属快照。
    private static int _snapshotFrame = -1;
    private static bool _snapshotTaken;
    private static Snapshot _snap = new();
    // 各城的地块表(拷一份：后台读着的时候城在得失地块)
    private static readonly Dictionary<City, Cell[]> CityZones = new();
    private static int[] _owner = Array.Empty<int>();
    // 各城的城心那块(同 TerrainSystem 的 Seat：城心总能进、与邻块总走得通)
    private static bool[] _seat = Array.Empty<bool>();
    private static readonly List<Realm> Slots = new();
    private static readonly Dictionary<Realm, int> SlotOf = new();
    // 各国所在帝国的核心(同 ModRealm)、是否已亡(同 isRekt)：一批里每国只问一次
    private static readonly List<Realm> SlotRealm = new();
    private static readonly List<bool> SlotGone = new();

    #region 后台流水线

    // 后台同时在算的份数；往队里看多远；等一份至多等几帧，再不来就当场逐国算
    private const int PipelineJobs = 4, PipelineLook = 48, PipelinePatience = 180;
    // 一个月里外交变了至多重来几回：天下大乱时天天有人开战、议和，不能老是重来，一份也用不上
    private const int MaxDrops = 3;
    private static readonly Dictionary<string, SideJob> Pending = new();
    // 交出去的都记着：全算完了，归属表才能就地重写
    private static readonly List<Task> Running = new();
    private static int _waited, _drops, _stampFrame = -1;
    private static long _stamp;
    // 诊断用：后台算的份数、没等到而当场算的次数、外交变了重来的次数、取用时剔掉的地块数
    public static int BackgroundSides, BackgroundMissed, BackgroundDrops, RefreshedZones;

    private static void BeginPipeline()
    {
        DropSectors();
        _waited = _drops = 0;
        _stampFrame = -1;
    }

    // kingdom 的陆上战线段备好没有(不在打仗、没有军的不用备)；没好就别等，下一帧再来问。顺带把队里后面几国的交给后台
    public static bool SectorsReady(Realm kingdom, IEnumerable<Realm> upcoming)
    {
        if (!InBackground || !ParallelSectors || !NeedsSectors(kingdom)) return true;
        // 地形层还在建(刚开打的头几十帧)
        if (_terrainFlags == null) return Overdue();
        CheckDiplomacy();
        string signature = SectorSignature(kingdom);
        bool ready = SectorCache.ContainsKey(signature) || PrefetchedLand.ContainsKey(signature);
        if (!ready)
        {
            if (!Pending.TryGetValue(signature, out SideJob job)) Submit(kingdom, signature);
            else if (job.Task.IsCompleted)
            {
                Pending.Remove(signature);
                using (FrameProfiler.Measure("战线段·落地")) Settle(job);
                ready = true;
            }
        }
        TopUp(upcoming);
        if (!ready) return Overdue();
        _waited = 0;
        return true;
    }

    private static bool Overdue()
    {
        if (++_waited <= PipelinePatience) return false;
        _waited = 0;
        BackgroundMissed++;
        return true;
    }

    private static bool NeedsSectors(Realm kingdom)
    {
        if (kingdom?.Record == null || kingdom.IsGone() || !AtWarSet.Contains(kingdom)) return false;
        var corps = kingdom.GetOrCreate().corps;
        return corps != null && corps.Count > 0;
    }

    // 每问一次至多多交一份：取敌友、列敌城在主线程，摊开来做
    private static void TopUp(IEnumerable<Realm> upcoming)
    {
        if (upcoming == null || Pending.Count >= PipelineJobs) return;
        int looked = 0;
        foreach (Realm next in upcoming)
        {
            if (looked++ >= PipelineLook) return;
            if (!NeedsSectors(next)) continue;
            string signature = SectorSignature(next);
            if (SectorCache.ContainsKey(signature) || PrefetchedLand.ContainsKey(signature) || Pending.ContainsKey(signature)) continue;
            Submit(next, signature);
            return;
        }
    }

    private static void Submit(Realm side, string signature)
    {
        SideJob job;
        using (FrameProfiler.Measure("战线段·取快照"))
        {
            // 核对时每份都现取快照，好同当场照原样算的比(平时一月一取，后台那份比当场的旧几帧)
            if (!_snapshotTaken || VerifyParallelSectors) TakeSnapshot();
            job = PrepareJob(side, signature);
        }
        job.Ahead = true;
        if (VerifyParallelSectors) job.Expected = LandSectors(side);
        job.Task = Task.Run(() => Guarded(job));
        Running.Add(job.Task);
        Pending[signature] = job;
        BackgroundSides++;
    }

    private static void Guarded(SideJob job)
    {
        try
        {
            RunJob(job);
        }
        catch (Exception exception)
        {
            job.Error = exception;
        }
    }

    // 谁跟谁打、谁在哪个帝国、谁许谁借道变了：敌友表与敌城名单都不作数了，重来
    private static void CheckDiplomacy()
    {
        int frame = Time.frameCount;
        if (_stampFrame == frame) return;
        _stampFrame = frame;
        long stamp = DiplomacyStamp();
        if (_snapshotTaken && stamp != _stamp && _drops < MaxDrops)
        {
            _drops++;
            BackgroundDrops++;
            DropSectors();
        }
        if (!_snapshotTaken) _stamp = stamp;
    }

    private static long DiplomacyStamp()
    {
        unchecked
        {
            long stamp = MilitaryAccessSystem.Version;
            foreach (War war in EmpireWorld.Current.LiveWars)
            {
                if (war?.Record == null || war.HasEnded()) continue;
                stamp = stamp * 31 + war.Key;
                foreach (Realm side in war.GetAttackers()) if (side?.Record != null) stamp += side.Key * 7919;
                foreach (Realm side in war.GetDefenders()) if (side?.Record != null) stamp += side.Key * 104729;
            }
            // 名单是月初列的，月中亡了的国已没有数据，读编号会报错；记 -1，照样算作外交变了
            foreach (Realm kingdom in _atWar) stamp = stamp * 31 + (kingdom?.Record == null || kingdom.IsGone() ? -1L : ModRealm(kingdom).Key);
            return stamp;
        }
    }

    // 现成的战线段是前些帧算的：把已经不在敌方手里的地块剔掉，一块不剩的整段不要。都还作数就原样返回
    private static List<Sector> Refresh(Realm side, List<Sector> sectors)
    {
        if (!InBackground || !_snapshotTaken) return sectors;
        List<Sector> fresh = null;
        for (int i = 0; i < sectors.Count; i++)
        {
            Sector sector = sectors[i], kept = sector;
            for (int j = 0; !sector.Landing && j < sector.Targets.Count; j++)
            {
                Cell zone = sector.Targets[j];
                Realm now = Controller(zone);
                int slot = zone.Index >= 0 && zone.Index < _owner.Length ? _owner[zone.Index] : -1;
                if (slot >= 0 && slot < Slots.Count && ReferenceEquals(Slots[slot], now) || Hostile(side, now))
                {
                    if (!ReferenceEquals(kept, sector)) kept.Targets.Add(zone);
                    continue;
                }
                RefreshedZones++;
                if (!ReferenceEquals(kept, sector)) continue;
                kept = new Sector { City = sector.City, Overland = sector.Overland };
                for (int k = 0; k < j; k++) kept.Targets.Add(sector.Targets[k]);
            }
            bool gone = sector.City?.Record == null || sector.City.IsGone() || !sector.Landing && kept.Targets.Count == 0;
            if (fresh == null && (gone || !ReferenceEquals(kept, sector))) fresh = sectors.GetRange(0, i);
            if (fresh != null && !gone) fresh.Add(kept);
        }
        return fresh ?? sectors;
    }

    #endregion

    // 分派前：kingdom 这一帧还没有现成的陆上战线段，就连同队里接下来几国一起多核算好
    private static void PrefetchSectors(Realm kingdom, IEnumerable<Realm> upcoming, int maxBatch)
    {
        // 只有一个核也照快照算(比逐国问各处缓存快得多)，只是不分线程
        if (!ParallelSectors || _terrainFlags == null || upcoming == null) return;
        if (!AtWarSet.Contains(kingdom)) return;
        string first = SectorSignature(kingdom);
        if (SectorCache.ContainsKey(first) || PrefetchedLand.ContainsKey(first)) return;
        var batch = new List<(Realm side, string signature)> { (kingdom, first) };
        var seen = new HashSet<string> { first };
        int limit = Math.Min(maxBatch, Math.Max(2, ParallelWork.MaxWorkers + 1));
        foreach (Realm next in upcoming)
        {
            if (batch.Count >= limit) break;
            if (next?.Record == null || next.IsGone() || !AtWarSet.Contains(next)) continue;
            var corps = next.GetOrCreate().corps;
            if (corps == null || corps.Count == 0) continue;
            string signature = SectorSignature(next);
            if (!seen.Add(signature) || SectorCache.ContainsKey(signature) || PrefetchedLand.ContainsKey(signature)) continue;
            batch.Add((next, signature));
        }
        try
        {
            using (FrameProfiler.Measure("战线段·多核")) RunBatch(batch);
        }
        catch (Exception exception)
        {
            // 出了岔子：这一批照原样逐国算
            LogService.LogWarning($"[EmpireCraft][军团] 战线段多核算失败，改回逐国算: {exception}");
            foreach (var (_, signature) in batch)
                PrefetchedLand.Remove(signature);
        }
    }

    private static void RunBatch(List<(Realm side, string signature)> batch)
    {
        var jobs = new List<SideJob>(batch.Count);
        using (FrameProfiler.Measure("战线段·取快照"))
        {
            if (_snapshotFrame != _assignFrame || !_snapshotTaken)
            {
                TakeSnapshot();
                _snapshotFrame = _assignFrame;
            }
            foreach (var (side, signature) in batch) jobs.Add(PrepareJob(side, signature));
        }
        ParallelWork.For(jobs.Count, index => Guarded(jobs[index]));
        ParallelBatches++;
        using (FrameProfiler.Measure("战线段·落地"))
            foreach (SideJob job in jobs)
                Settle(job);
    }

    // 算好的一份落地；出了错的不留，轮到时照原样逐国算
    private static void Settle(SideJob job)
    {
        if (job.Error != null)
        {
            LogService.LogWarning($"[EmpireCraft][军团] {job.Side.GetKingdomName()} 战线段多核算出错，改回逐国算: {job.Error}");
            return;
        }
        List<Sector> land = Assemble(job);
        if (VerifyParallelSectors) Verify(job, land);
        // 陆路缓存、借道记录照算出来的顺序写回(同逐国算时 LandRoute 里写的)
        foreach (var (candidate, found, at, noted) in job.Routes)
        {
            if (LandRoutes.Count > 20000) LandRoutes.Clear();
            LandRoutes[(job.RealmId, candidate.CityId)] = (found, at, job.RouteSignature, noted);
            if (!found && noted) MilitaryAccessSystem.NoteBlocked(job.Side, candidate.City);
        }
        PrefetchedLand[job.Signature] = land;
        ParallelSides++;
    }

    // 后台还在读上一份时归属表另起一份；会在别处就地改的表拷下来
    private static void TakeSnapshot()
    {
        Running.RemoveAll(task => task.IsCompleted);
        if (Running.Count > 0)
        {
            _owner = Array.Empty<int>();
            _seat = Array.Empty<bool>();
        }
        // 无人区过不去的表拷一份，城里的地块(总能走)清零：后台读的时候主线程还在改地块归哪座城
        byte[] wild = WildernessPassage.BlockSnapshot();
        if (wild != null)
        {
            wild = (byte[])wild.Clone();
            foreach (Cell zone in EmpireWorld.Current.Zones.All)
                if (zone != null && zone.City != null && zone.Index >= 0 && zone.Index < wild.Length) wild[zone.Index] = 0;
        }
        CityZones.Clear();
        using (FrameProfiler.Measure("快照·归属")) BuildOwners();
        BuildWarring();
        _snap = new Snapshot
        {
            Owner = _owner, Seat = _seat, Terrain = _terrainFlags, Cross4 = _cross4, Cross8 = _cross8, Kind = _terrainKind,
            Wild = wild,
            Trails = RoadNetwork.TrailZones, Spans = RoadNetwork.TrailEdges, Now = GameClock.Now
        };
        _snapshotTaken = true;
    }

    private static Cell[] ZonesOf(City city)
    {
        if (city.Zones == null) return null;
        if (!CityZones.TryGetValue(city, out Cell[] zones)) CityZones[city] = zones = city.Zones.ToArray();
        return zones;
    }

    // 每块地眼下归谁控制(同 Controller)：没被占的城整城归城主，有占领区的城逐块问
    private static void BuildOwners()
    {
        if (_owner.Length != _layerSize) _owner = new int[_layerSize];
        for (int i = 0; i < _owner.Length; i++) _owner[i] = -1;
        if (_seat.Length != _layerSize) _seat = new bool[_layerSize];
        else Array.Clear(_seat, 0, _seat.Length);
        foreach (City city in EmpireWorld.Current.Cities)
            if (city?.SeatCell()?.Zone is Cell center && center.City == city && center.Index >= 0 && center.Index < _seat.Length)
                _seat[center.Index] = true;
        Slots.Clear();
        SlotOf.Clear();
        SlotRealm.Clear();
        SlotGone.Clear();
        foreach (Realm kingdom in EmpireWorld.Current.LiveRealms) Slot(kingdom);
        foreach (City city in EmpireWorld.Current.Cities)
        {
            if (city?.Record == null || city.IsGone() || city.Zones == null) continue;
            var data = city.GetOrCreate();
            bool occupied = data.OccupiedZoneOwners?.Count > 0 || data.OccupiedStatus?.Count > 0;
            int owner = Slot(city.Realm);
            foreach (Cell zone in city.Zones)
            {
                if (zone == null || zone.City != city || zone.Index < 0 || zone.Index >= _owner.Length) continue;
                _owner[zone.Index] = occupied ? Slot(Controller(zone)) : owner;
            }
        }
    }

    private static int Slot(Realm kingdom)
    {
        if (kingdom == null) return -1;
        if (SlotOf.TryGetValue(kingdom, out int slot)) return slot;
        slot = Slots.Count;
        Slots.Add(kingdom);
        SlotOf[kingdom] = slot;
        SlotRealm.Add(ModRealm(kingdom));
        SlotGone.Add(kingdom.Record == null || kingdom.IsGone());
        return slot;
    }

    // 敌友表的捷径(用户 2026-11-28 选"敌友表与候选敌城"：核心实测本方快照里九成花在给每国把全图两百多国的交战、同侧、借道各问一遍)：
    //   · 一国连同它的帝国核心都不在任何仗里(SlotWarring)，谁也不会跟它交战、同侧——交战、同侧的问法都要对方在某场仗里；
    //   · 主国连同它的帝国核心都没许本方(连同本方帝国核心)借道(GrantHosts)，就不会许本方借道。
    // 其余照旧逐个问(同 Hostile、Friendly、MilitaryAccessSystem.Grants)。shortcut 为假时一律逐个问(核对用，见 VerifyParallelSectors)
    public static int RelationChecks, RelationMismatches;
    private static readonly HashSet<long> GrantHosts = new();
    // 各槽的国(连同它的帝国核心)眼下有没有在打的仗：每批取快照时算一次(见 BuildWarring)
    private static bool[] _slotWarring = Array.Empty<bool>();

    private static void BuildWarring()
    {
        int count = Slots.Count;
        var own = new bool[count];
        for (int i = 0; i < count; i++)
            own[i] = !SlotGone[i] && Slots[i].Record != null && EmpireWorld.Current.HasWars(Slots[i]);
        _slotWarring = new bool[count];
        for (int i = 0; i < count; i++)
        {
            Realm otherRealm = SlotRealm[i];
            bool realmWarring = otherRealm == null || otherRealm == Slots[i] ? false
                : SlotOf.TryGetValue(otherRealm, out int slot) ? own[slot]
                : otherRealm.Record == null || EmpireWorld.Current.HasWars(otherRealm);
            _slotWarring[i] = own[i] || realmWarring;
        }
    }

    private static byte RelationOf(Realm side, Realm realm, bool sideGone, int i, bool shortcut)
    {
        Realm other = Slots[i];
        // 取快照之后帝国核心亡了的，只看本国
        Realm otherRealm = SlotRealm[i]?.Record == null ? other : SlotRealm[i];
        bool warring = !shortcut || i >= _slotWarring.Length || _slotWarring[i];
        byte relation = 0;
        // 同 Hostile、Friendly(各国的帝国核心先取好)
        bool hostile = false;
        if (warring && side.Record != null && other.Record != null && side != other && !sideGone && !SlotGone[i])
        {
            hostile = side.IsAtWarWith(other) || realm != otherRealm &&
                (realm.IsAtWarWith(otherRealm) || realm.IsAtWarWith(other) || side.IsAtWarWith(otherRealm));
        }
        if (hostile) relation |= RelHostile;
        if (side.Record != null && other.Record != null &&
            (side == other || !hostile && (realm == otherRealm || warring && side.IsOnSameSide(other))))
            relation |= RelFriendly;
        bool mayGrant = !shortcut || other.Record == null || otherRealm?.Record == null ||
                        GrantHosts.Count > 0 && (GrantHosts.Contains(other.Key) || GrantHosts.Contains(otherRealm.Key));
        if (mayGrant && MilitaryAccessSystem.Grants(other, side)) relation |= RelGrants;
        if (other.IsWild) relation |= RelWild;
        return relation;
    }

    // 许本方(连同本方帝国核心)借道的主国：不在里头、帝国核心也不在里头的国不会许本方借道，不必逐个问(见 MilitaryAccessSystem.HostsOf)
    private static void CollectGrantHosts(Realm side, Realm realm)
    {
        GrantHosts.Clear();
        MilitaryAccessSystem.HostsOf(side, GrantHosts);
        MilitaryAccessSystem.HostsOf(realm, GrantHosts);
    }

    // 主线程：本方的敌友、本方的城、要看的敌城(顺序同 LandSectors 的 Collect)
    private static SideJob PrepareJob(Realm side, string signature)
    {
        var job = new SideJob { Side = side, Signature = signature, Snap = _snap, RealmId = ModRealm(side).Key, Way = WildernessPassage.Way(side) };
        using var measure = FrameProfiler.Measure("快照·本方");
        job.Relation = new byte[Slots.Count];
        Realm realm = ModRealm(side);
        bool sideGone = side.Record == null || side.IsGone();
        CollectGrantHosts(side, realm);
        for (int i = 0; i < Slots.Count; i++)
        {
            job.Relation[i] = RelationOf(side, realm, sideGone, i, true);
            if (!VerifyParallelSectors) continue;
            RelationChecks++;
            if (RelationOf(side, realm, sideGone, i, false) != job.Relation[i] && RelationMismatches++ < 10)
                LogService.LogWarning($"[EmpireCraft][战线段核对] {side.GetKingdomName()} 对 {Slots[i].GetKingdomName()} 的敌友按捷径算与逐个问不同");
        }
        HashSet<City> home = HomeCities(side);
        var homeTiles = new List<(object, int, int)>(home.Count);
        foreach (City own in home)
            if (own.SeatCell() is Cell at) homeTiles.Add((IslandOf(at), at.X, at.Y));
        job.Home = homeTiles.ToArray();
        // 在打仗的国里谁与本方为敌、谁与本方友好：上面的敌友表就是同一个判法(同 Hostile、Friendly)，查表；表里没有的国照旧现问
        bool Known(Realm other, byte bit, Func<bool> ask)
        {
            if (!SlotOf.TryGetValue(other, out int slot) || slot >= job.Relation.Length) return ask();
            bool found = (job.Relation[slot] & bit) != 0;
            if (VerifyParallelSectors)
            {
                RelationChecks++;
                if (found != ask() && RelationMismatches++ < 10)
                    LogService.LogWarning($"[EmpireCraft][战线段核对] {side.GetKingdomName()} 对 {other.GetKingdomName()} 的敌友查表与现问不同");
            }
            return found;
        }
        var hostiles = new List<Realm>();
        foreach (Realm other in _atWar)
            if (Known(other, RelHostile, () => Hostile(side, other))) hostiles.Add(other);
        long route = ModRealm(side).Key;
        foreach (Realm hostile in hostiles) route = unchecked(route * 31 + hostile.Key);
        job.RouteSignature = unchecked(route * 31 + MilitaryAccessSystem.Version);
        if (side.Capital?.SeatCell() is Cell seat)
        {
            job.HasSeat = true;
            job.SeatX = seat.X;
            job.SeatY = seat.Y;
        }
        var seen = new HashSet<City>();
        void Add(City city)
        {
            if (city?.Record == null || city.IsGone() || !seen.Add(city)) return;
            var candidate = new Candidate { City = city, CityId = city.Key, Zones = ZonesOf(city), InHome = home.Contains(city) };
            if (city.Realm != null && SlotOf.TryGetValue(city.Realm, out int master)) candidate.Owner = master;
            if (!candidate.InHome && city.NeighbourCities != null)
                foreach (City next in city.NeighbourCities)
                    if (next != null && home.Contains(next))
                    {
                        candidate.AdjacentHome = true;
                        break;
                    }
            if (!candidate.InHome && !candidate.AdjacentHome)
            {
                IReadOnlyList<City> wild = WildernessNeighbours.Of(city);
                for (int i = 0; i < wild.Count; i++)
                    if (wild[i] != null && home.Contains(wild[i]))
                    {
                        candidate.WildAdjacent = true;
                        break;
                    }
                if (city.SeatCell() is Cell tile)
                {
                    candidate.HasTile = true;
                    candidate.Island = IslandOf(tile);
                    candidate.X = tile.X;
                    candidate.Y = tile.Y;
                }
                if (LandRoutes.TryGetValue((job.RealmId, candidate.CityId), out var known) && known.signature == job.RouteSignature &&
                    _snap.Now >= known.at && (int)((_snap.Now - known.at) / 5.0) < LandRouteMonths)
                {
                    candidate.Known = (sbyte)(known.found ? 1 : 0);
                    candidate.KnownAt = known.at;
                    candidate.KnownNoted = known.noted;
                }
            }
            job.Candidates.Add(candidate);
        }
        foreach (Realm hostile in hostiles)
            if (hostile.Cities != null)
                foreach (City city in hostile.Cities)
                    Add(city);
        foreach (Realm friend in _atWar)
        {
            if (!Known(friend, RelFriendly, () => Friendly(side, friend)) || friend.Cities == null) continue;
            foreach (City city in friend.Cities)
                if (city?.Record != null && city.GetOrCreate().OccupiedStatus?.Count > 0) Add(city);
        }
        return job;
    }

    // 同 Cell.isSameIsland 的比法(独立服务器上先让它把岛屿算好)
    private static object IslandOf(Cell tile)
    {
        tile.IsSameIsland(tile);
        return tile.Region?.island;
    }

    #endregion

    #region 工作线程

    private static void RunJob(SideJob job)
    {
        var routes = new Dictionary<Candidate, bool>();
        float limit = LandReachTiles * LandReachTiles;
        foreach (Candidate candidate in job.Candidates)
        {
            bool reach;
            if (candidate.InHome || candidate.AdjacentHome) reach = true;
            else
            {
                // 同 InReach：隔无人区相邻且走得通；同一片陆地离本方某城不远且走得通；都不是就看水师辐射(主线程补)
                reach = candidate.WildAdjacent && Route(job, candidate, routes);
                if (!reach)
                {
                    if (!candidate.HasTile)
                    {
                        candidate.State = 0;
                        continue;
                    }
                    bool near = false;
                    foreach (var (island, x, y) in job.Home)
                    {
                        int dx = x - candidate.X, dy = y - candidate.Y;
                        if (island != null && island == candidate.Island && dx * dx + dy * dy <= limit)
                        {
                            near = true;
                            break;
                        }
                    }
                    if (near && Route(job, candidate, routes)) reach = true;
                    else
                    {
                        candidate.State = 2;
                        continue;
                    }
                }
            }
            List<Cell> targets = Targets(job, candidate.Zones);
            candidate.State = targets.Count > 0 ? (byte)1 : (byte)0;
            candidate.Targets = targets;
        }
        if (job.Ahead && job.HasSeat) AheadRoutes(job, routes);
    }

    // 没有陆上接触的敌国，落地后要挑登陆的城(见 LandingSector)：由离都城近的起逐座问陆路走不走得通，走不通的一座要搜满几千块。
    // 先替它们算好，写进陆路缓存
    private const int AheadCities = 12;

    private static void AheadRoutes(SideJob job, Dictionary<Candidate, bool> routes)
    {
        var contact = new HashSet<int>();
        var rest = new Dictionary<int, List<Candidate>>();
        foreach (Candidate candidate in job.Candidates)
        {
            if (!Has(job, candidate.Owner, RelHostile)) continue;
            if (candidate.State == 1) contact.Add(candidate.Owner);
            else if (candidate.State == 2)
            {
                if (!rest.TryGetValue(candidate.Owner, out List<Candidate> list)) rest[candidate.Owner] = list = new List<Candidate>();
                list.Add(candidate);
            }
        }
        foreach (KeyValuePair<int, List<Candidate>> pair in rest)
        {
            if (contact.Contains(pair.Key)) continue;
            foreach (Candidate candidate in pair.Value.OrderBy(city => Distance(job, city)).Take(AheadCities))
                if (candidate.Known < 0 && !routes.ContainsKey(candidate)) Route(job, candidate, routes, true);
        }
    }

    private static long Distance(SideJob job, Candidate city)
    {
        long dx = city.X - job.SeatX, dy = city.Y - job.SeatY;
        return dx * dx + dy * dy;
    }

    private static int OwnerOf(SideJob job, Cell zone)
    {
        int[] owner = job.Snap.Owner;
        return zone.Index >= 0 && zone.Index < owner.Length ? owner[zone.Index] : -1;
    }

    private static bool Has(SideJob job, int slot, byte relation) => slot >= 0 && (job.Relation[slot] & relation) != 0;

    private static bool Seat(Snapshot snap, Cell zone) => zone.Index >= 0 && zone.Index < snap.Seat.Length && snap.Seat[zone.Index];

    // 同 TerrainSystem.Impassable
    private static bool Blocked(Snapshot snap, Cell zone) =>
        zone.Index >= 0 && zone.Index < snap.Terrain.Length && (snap.Terrain[zone.Index] & FlagImpassable) != 0 && !Seat(snap, zone) &&
        !snap.Trails.Contains(zone.Index);

    private static bool Sea(Snapshot snap, Cell zone) =>
        zone.Index >= 0 && zone.Index < snap.Terrain.Length && (snap.Terrain[zone.Index] & FlagSea) != 0;

    // 同 WildernessPassage.Passable
    private static bool WildOpen(SideJob job, Cell zone)
    {
        byte[] block = job.Snap.Wild;
        return block == null || zone.Index < 0 || zone.Index >= block.Length || (block[zone.Index] & job.Way) == 0;
    }

    // 同 TerrainSystem.Crossable(邻块, 本块)
    private static bool CrossesInto(Snapshot snap, byte[] masks, Cell zone, Cell neighbour, int index) =>
        zone.Index < 0 || zone.Index >= masks.Length || index >= 8 || (masks[zone.Index] & (1 << index)) != 0 ||
        Seat(snap, zone) || Seat(snap, neighbour) || snap.Spans.Contains(RoadNetwork.EdgeKey(neighbour.Index, zone.Index));

    // 同 Passable
    private static bool Walk(SideJob job, Cell zone)
    {
        if (Blocked(job.Snap, zone) || Sea(job.Snap, zone) || !WildOpen(job, zone)) return false;
        int owner = OwnerOf(job, zone);
        return owner < 0 || Has(job, owner, RelWild | RelFriendly | RelHostile | RelGrants);
    }

    // 同 TargetZones
    private static List<Cell> Targets(SideJob job, Cell[] zones)
    {
        var result = new List<Cell>();
        if (zones == null) return result;
        Snapshot snap = job.Snap;
        foreach (Cell zone in zones)
        {
            if (zone == null || !Has(job, OwnerOf(job, zone), RelHostile) || Blocked(snap, zone) || !WildOpen(job, zone)) continue;
            Cell[] around = zone.Neighbours;
            if (around == null) continue;
            for (int i = 0; i < around.Length; i++)
            {
                Cell neighbour = around[i];
                if (neighbour == null || neighbour.OnEdge || !Has(job, OwnerOf(job, neighbour), RelFriendly) ||
                    Blocked(snap, neighbour) || !CrossesInto(snap, snap.Cross4, zone, neighbour, i) || !WildOpen(job, neighbour)) continue;
                result.Add(zone);
                break;
            }
        }
        return result;
    }

    // 同 LandRoute：先看现成的陆路(主线程备好的)，没有就广度搜索；算出来的记下，主线程写回。ahead：提前替登陆算的，先不记借道
    private static bool Route(SideJob job, Candidate target, Dictionary<Candidate, bool> computed, bool ahead = false)
    {
        if (computed.TryGetValue(target, out bool done)) return done;
        if (target.Zones == null)
        {
            computed[target] = false;
            return false;
        }
        if (target.Known >= 0)
        {
            bool known = target.Known == 1;
            computed[target] = known;
            if (!target.KnownNoted) job.Routes.Add((target, known, target.KnownAt, true));
            return known;
        }
        Snapshot snap = job.Snap;
        int size = snap.Owner.Length;
        if (_kernelSeen == null || _kernelSeen.Length < size)
        {
            _kernelSeen = new int[size];
            _kernelStamp = 0;
        }
        if (++_kernelStamp == int.MaxValue)
        {
            Array.Clear(_kernelSeen, 0, _kernelSeen.Length);
            _kernelStamp = 1;
        }
        int[] seen = _kernelSeen;
        int stamp = _kernelStamp, count = 0;
        Queue<Cell> queue = _kernelQueue ??= new Queue<Cell>();
        queue.Clear();
        bool Visit(int id)
        {
            if (id < 0) return false;
            if (id >= seen.Length)
            {
                Array.Resize(ref _kernelSeen, Math.Max(id + 1, seen.Length * 2));
                seen = _kernelSeen;
            }
            if (seen[id] == stamp) return false;
            seen[id] = stamp;
            count++;
            return true;
        }
        foreach (Cell zone in target.Zones)
            if (zone != null && Visit(zone.Index)) queue.Enqueue(zone);
        bool found = false;
        while (queue.Count > 0 && count < LandRouteSearch && !found)
        {
            Cell zone = queue.Dequeue();
            Cell[] around = zone.NeighboursAll;
            if (around == null) continue;
            for (int i = 0; i < around.Length; i++)
            {
                Cell next = around[i];
                if (next == null || !Visit(next.Index)) continue;
                if (Has(job, OwnerOf(job, next), RelFriendly) && !Blocked(snap, next) && CrossesInto(snap, snap.Cross8, zone, next, i) &&
                    WildOpen(job, next))
                {
                    found = true;
                    break;
                }
                if (Walk(job, next)) queue.Enqueue(next);
            }
        }
        queue.Clear();
        computed[target] = found;
        job.Routes.Add((target, found, snap.Now, !ahead));
        return found;
    }

    #endregion

    #region 落地与核对

    // 照 Collect 的顺序拼成战线段；只靠水师辐射够得着的城在这里照原样补
    private static List<Sector> Assemble(SideJob job)
    {
        var sectors = new List<Sector>();
        foreach (Candidate candidate in job.Candidates)
        {
            List<Cell> targets = candidate.State switch
            {
                1 => candidate.Targets,
                2 when StraitReach.Reaches(job.Side, candidate.City) => TargetZones(job.Side, candidate.City),
                _ => null
            };
            if (targets == null || targets.Count == 0) continue;
            var sector = new Sector { City = candidate.City };
            sector.Targets.AddRange(targets);
            sectors.Add(sector);
        }
        return sectors;
    }

    private static int _mismatchLogged;

    private static void Verify(SideJob job, List<Sector> parallel)
    {
        List<Sector> serial = job.Expected ?? LandSectors(job.Side);
        if (job.Expected != null)
        {
            var late = new HashSet<City>();
            foreach (Candidate candidate in job.Candidates)
                if (candidate.State == 2) late.Add(candidate.City);
            serial = serial.FindAll(sector => !late.Contains(sector.City));
            parallel = parallel.FindAll(sector => !late.Contains(sector.City));
        }
        VerifiedSides++;
        bool same = serial.Count == parallel.Count;
        for (int i = 0; same && i < serial.Count; i++)
        {
            Sector a = serial[i], b = parallel[i];
            if (a.City != b.City || a.Targets.Count != b.Targets.Count) same = false;
            else
                for (int j = 0; j < a.Targets.Count; j++)
                    if (a.Targets[j] != b.Targets[j])
                    {
                        same = false;
                        break;
                    }
        }
        if (same) return;
        VerifyMismatches++;
        if (_mismatchLogged++ >= 10) return;
        string Describe(List<Sector> list) => string.Join("、", list.ConvertAll(sector => sector.City.Name + "×" + sector.Targets.Count));
        LogService.LogWarning($"[EmpireCraft][战线段核对] {job.Side.GetKingdomName()} 逐国算 {serial.Count} 段：{Describe(serial)}；多核算 {parallel.Count} 段：{Describe(parallel)}");
    }

    #endregion
}
}
