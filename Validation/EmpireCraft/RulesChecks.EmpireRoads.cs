using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    static WorldData RoadMap(string name, TerrainPreset preset = TerrainPreset.Continents)
    {
        var map = new WorldData(96, 48, name, preset);
        for (int i = 0; i < map.Count; i++)
        {
            map.Water[i] = WaterKind.Land;
            map.Elevation[i] = map.WaterLevel[i] = 100;
            map.Biomes[i] = Biome.Grassland;
            map.Climates[i] = Koppen.Cfb;
            map.Fertility[i] = .7f;
            map.DrainOrder[i] = i;
        }
        return map;
    }

    static Realm RoadRealm(EmpireWorld world, int x, int y, string name)
    {
        var ruler = WorldOps.Birth(world, name, Sex.Male, WorldOps.NewClan(world, name), null, null, null, 32);
        return WorldOps.FoundRealmAt(world, name, 0x336633, world.Map.Index(x, y), name, ruler);
    }

    static void RoadFrames(EmpireRunner runner, double day, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            FrameClock.Advance(.25f);
            runner.Frame(day);
        }
    }

    public static void EmpireRoads()
    {
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map = RoadMap("road join across longitude");
        // An ocean inlet on the direct line. A land road must bend around its end.
        foreach (int y in Enumerable.Range(14, 3)) map.Water[map.Index(0, y)] = WaterKind.ShallowOcean;
        var world = new EmpireWorld(map, 391);
        world.Activate();
        var realm = RoadRealm(world, 91, 15, "西岸");
        var a = realm.Capital;
        var abroad = RoadRealm(world, 5, 15, "东岸");
        var b = abroad.Capital;
        for (int x = 92; x <= 95; x++) WorldOps.ClaimTile(world, a, map.Index(x,15));
        for (int x = 4; x >= 1; x--) WorldOps.ClaimTile(world, b, map.Index(x,15));
        foreach (var p in new[] {(95,16),(95,17),(0,17),(1,17),(1,16)}) WorldOps.ClaimTile(world, a, map.Index(p.Item1,p.Item2));
        realm.AddMoney(50000); abroad.AddMoney(50000);
        var runner = new EmpireRunner(world, 0);
        var key = (a.Key, b.Key);
        RoadFrames(runner, 0, 96);
        var plan = RoadNetwork.PlanOf(key);
        Check(plan != null && plan.tiles.Count >= 2, "A newly opened paused game must plan roads through the normal frame loop.");
        Check(a.NeighbourCities.Contains(b) && plan.straight == 10 && plan.tiles.Count <= 16 &&
            plan.tiles[0] == a.Tile && plan.tiles.Last() == b.Tile &&
            plan.tiles.All(i => !FlatTerrainAnalysis.Ocean(map.Water[i]) && (i % map.Width <= 6 || i % map.Width >= 90)) &&
            plan.tiles.Zip(plan.tiles.Skip(1), (x,y) => Land.SquaredDist(world.CellAt(x),world.CellAt(y))).All(d => d <= 2),
            "Road geometry must follow the short wrapped route around the inlet, without crossing seawater or spanning the map.");
        var paint = world.CellAt(30,12);
        var erase = world.CellAt(31,12);
        int before = RoadNetwork.Version;
        Check(RoadPaintSystem.Paint(paint) && RoadPaintSystem.Paint(erase) && RoadPaintSystem.Erase(erase), "Land brush adds and erases cells.");
        RoadFrames(runner, 0, 12);
        Check(RoadNetwork.Version != before && RoadNetwork.RoadTileGrades.ContainsKey(paint.Index) &&
            !RoadNetwork.RoadTileGrades.ContainsKey(erase.Index), "Paint must update the derived road map with the calendar paused.");
        int money = realm.GetMoney();
        RoadFrames(runner, 0, 36);
        Check(world.Month == 0 && realm.GetMoney() == money && RoadBuildingSystem.Get(key) == null, "Paused calendar cannot buy roadworks or upkeep.");
        // Two independent capitals keep the same owners when the tribal one-city rule runs.
        // Their live treaty authorizes and finances a cross-border construction project.
        RoadTreatySystem.Save().treaties[$"{realm.Key}_{abroad.Key}"] = world.Month;
        RoadFrames(runner, 30, 16);
        var link = RoadBuildingSystem.Get(key);
        Check(link != null && link.building > 0 && link.grade == 0, $"Monthly construction must open a funded project (month={world.Month}, money={realm.GetMoney()}, realm={b.Realm.Id}/{a.Realm.Id}, plans={RoadNetwork.Plans.Count}, grade={RoadBuildingSystem.GradeFor(realm)}, cost={plan.terrain}, building={link?.building}, gradeBuilt={link?.grade}).");
        RoadFrames(runner, 60, 16);
        float progress = link.progress;
        Check(progress > 0 && link.grade == 0 && RoadNetwork.BuildingTileIds.Count > 0, $"Real monthly work must appear from the starting town (month={world.Month}, balance={realm.GetMoney()}, owner={a.Realm.Id}/{b.Realm.Id}, grade={link.grade}, project={link.building}, progress={progress}, mapped={RoadNetwork.BuildingTileIds.Count}).");
        RoadFrames(runner, 60, 36);
        Check(link.progress == progress, "Frame count alone cannot advance the work front.");
        var silk = world.CellAt(34,13);
        RoadPaintSystem.Lay(silk, 3);
        SilkRoadSystem.Load(new List<SilkRouteSave>{new SilkRouteSave{name="商道",cities=new List<long>{a.Key,b.Key}}});
        var saved = EmpireSave.Encode(world);
        var different = new EmpireWorld(RoadMap("another map"), 183);
        different.Activate();
        Check(RoadNetwork.RoadTileGrades.Count == 0 && RoadPaintSystem.Tiles.Count == 0 &&
            RoadBuildingSystem.All.Count == 0 && SilkRoadSystem.Routes.Count == 0, "Switching worlds must clear road state.");
        var loaded = EmpireSave.Decode(saved, map);
        loaded.Activate();
        var restored = new EmpireRunner(loaded, 60);
        RoadFrames(restored, 60, 96);
        Check(RoadBuildingSystem.Get(key)?.progress == progress && RoadNetwork.BuildingTileIds.Count > 0 &&
            RoadTreatySystem.Has(loaded.Realms[realm.Id], loaded.Realms[abroad.Id]) &&
            RoadNetwork.RoadTileGrades[paint.Index] == 1 && !RoadPaintSystem.Tiles.ContainsKey(erase.Index) &&
            RoadPaintSystem.IsSilk(silk.Index) && SilkRoadSystem.Routes.Count == 1,
            "Ordinary save/load must retain the work front, treaty, silk road and erased paint.");
        // Loading late in a year must not restart a twelve-month upkeep countdown.
        restored.World.Month = 11;
        RoadFrames(restored, 330, 16);
        float condition = RoadPaintSystem.Tiles[paint.Index].condition;
        RoadFrames(restored, 360, 16);
        float afterUpkeep = RoadPaintSystem.Tiles[paint.Index].condition;
        RoadFrames(restored, 360, 36);
        Check(Math.Abs(condition - afterUpkeep - .34f) < .001f && RoadPaintSystem.Tiles[paint.Index].condition == afterUpkeep,
            "Unowned paint receives exactly one year of wear at the year boundary after a reload.");
        int legs = RoadBuildingSystem.ConnectByPower(loaded.Cities[a.Id], loaded.Cities[b.Id], out int built);
        Check(legs == 1 && built == 1 && RoadBuildingSystem.Get(key).grade > 0 &&
            RoadNetwork.RoadTileGrades.ContainsKey(b.Tile), "Connecting the selected cities must finish the real link immediately.");
        Console.WriteLine($"Empire roads: paused discovery, {plan.tiles.Count}-cell dateline road, month 2 front {progress}/{plan.terrain}, brush, treaty, silk route, ordinary save/load and two-city connect passed.");
        EmpireSeaLanes();
        SparseRoadBrush();
    }

    static void SparseRoadBrush()
    {
        var world = new EmpireWorld(RoadMap("sparse road brush"), 6);
        world.Activate();
        RoadRealm(world, 12, 12, "小城");
        RoadPaintSystem.Paint(world.CellAt(7,8));
        RoadNetwork.RefreshNow();
        RoadNetwork.Tick();
        var all = typeof(ZoneGrid).GetField("_all", BindingFlags.Instance|BindingFlags.NonPublic);
        Check(all != null && all.GetValue(world.Zones) == null && RoadNetwork.RoadTileGrades.Count == 1,
            "An isolated brush stroke and road tick must not allocate every cell of the planet.");
    }

    public static void HistoricalSilkRoads()
    {
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        var heights = File.ReadAllBytes("Assets/ORBIS/Resources/ORBIS/FlatWorld/Earth256.bytes");
        var earth = FlatGenerator.Generate(256, 128, "silk road openings", TerrainPreset.Earth, default, heights);
        var elevation = (short[])earth.Elevation.Clone();
        EmpireRunner.Open(earth, 7123);
        Check(!RoadPaintSystem.Tiles.Any(t => t.Value.silk) && SilkRoadSystem.Routes.Count == 0,
            "An ordinary Earth opening must not lay historical roads.");
        var selected = new WorldMapEra { id = "high_tang", silk = SilkRoadSystem.ReadBuiltInRoutes("high_tang") };
        Check(selected.silk.Count == 10 && selected.silk.Any(r => r.sea) && selected.silk.Any(r => !r.sea) &&
            SilkRoadSystem.ReadBuiltInRoutes("warring_states").Count == 0 && SilkRoadSystem.ReadBuiltInRoutes("unknown").Count == 0,
            "Only the routes present in each selected historical era are returned.");
        var tang = EmpireRunner.Open(earth, 7123, selected);
        var laid = RoadPaintSystem.Tiles.Where(p => p.Value.silk).Select(p => p.Key).OrderBy(i => i).ToArray();
        Check(laid.Length > 20 && laid.All(t => !FlatTerrainAnalysis.Ocean(earth.Water[t])) && elevation.SequenceEqual(earth.Elevation),
            "The selected Tang scenario must lay its recorded land routes on the Earth DEM without moving the terrain.");
        Check(laid.Any(t => Math.Abs(t % earth.Width - 205) <= 3 && Math.Abs(t / earth.Width - 88) <= 3),
            "The Tang route passes Chang'an at 108.94 E, 34.26 N.");
        var restored = EmpireSave.Decode(EmpireSave.Encode(tang), earth); restored.Activate();
        Check(laid.SequenceEqual(RoadPaintSystem.Tiles.Where(p => p.Value.silk).Select(p => p.Key).OrderBy(i => i)),
            "Save loading restores the precise historical road tiles.");
        EmpireRunner.Open(earth, 7123, new WorldMapEra { id = "high_tang", author = "scenario editor" });
        Check(RoadPaintSystem.Tiles.Count == 0 && SilkRoadSystem.Routes.Count == 0,
            "An explicitly empty custom scenario keeps its own route list even when its ID matches a built-in era.");
        EmpireRunner.Open(RoadMap("random continents"), 7123, selected);
        Check(RoadPaintSystem.Tiles.Count == 0 && SilkRoadSystem.Routes.Count == 0,
            "Terrestrial historical coordinates must never be applied to a generated continent.");
        var local = new EmpireWorld(RoadMap("scenario stations", TerrainPreset.Earth), 1);
        local.Activate();
        var a = RoadRealm(local, 94, 24, "西站").Capital;
        var b = RoadRealm(local, 3, 24, "东站").Capital;
        float[] Stop(int tile) => new[] { (tile % local.Width + .5f) * 360 / local.Width - 180,
            (tile / local.Width + .5f) * 180 / local.Map.Height - 90 };
        var edition = new WorldMapEra { id = "fixture" };
        edition.silk.Add(new WorldMapSilkRoute { name = "两站陆路", pts = new List<float[]> { Stop(a.Tile), Stop(b.Tile) } });
        edition.silk.Add(new WorldMapSilkRoute { name = "内陆海路", sea = true, pts = edition.silk[0].pts });
        SilkRoadSystem.BuildForScenario(local, edition);
        Check(RoadPaintSystem.Tiles.Count == 6 && RoadPaintSystem.Tiles.Keys.All(t => t % local.Width >= 94 || t % local.Width <= 3) &&
            SilkRoadSystem.Routes.Count == 1 && SilkRoadSystem.Links().Any(link => link.a == a.Realm && link.b == b.Realm),
            "A selected land route joins its markets across the date line, and an inland city cannot serve as a sea port.");
        SilkRoadSystem.BuildForScenario(local, edition);
        Check(RoadPaintSystem.Tiles.Count == 6 && SilkRoadSystem.Routes.Count == 1, "Rebuilding the selected scenario cannot duplicate roads or market links.");
        int mid = local.Map.Index(0,24);
        byte across = (byte)(SilkRoadSystem.EdgeBit(-1, 0) | SilkRoadSystem.EdgeBit(1, 0));
        Check(RoadPaintSystem.Tiles[mid].silkEdges == across, "A date-line road records both geographic neighbours.");
        var second = new WorldMapSilkRoute { name = "平行支路", pts = new List<float[]> {
            Stop(local.Map.Index(94,25)), Stop(local.Map.Index(3,25)) } };
        var diagonal = new WorldMapSilkRoute { name = "斜行商道", pts = new List<float[]> {
            Stop(local.Map.Index(20,10)), Stop(local.Map.Index(24,14)) } };
        edition.silk.Add(second); edition.silk.Add(diagonal);
        SilkRoadSystem.BuildForScenario(local, edition);
        int diagonalMid = local.Map.Index(22,12);
        Check(RoadPaintSystem.Tiles.Count == 17 && RoadPaintSystem.Tiles[mid].silkEdges == across &&
            RoadPaintSystem.Tiles[local.Map.Index(0,25)].silkEdges == across &&
            RoadPaintSystem.Tiles[diagonalMid].silkEdges == (SilkRoadSystem.EdgeBit(-1,-1) | SilkRoadSystem.EdgeBit(1,1)),
            "Adjacent parallel routes keep distinct sides and an unobstructed diagonal follows a five-cell track.");
        var directions = RoadPaintSystem.Tiles.ToDictionary(p => p.Key, p => p.Value.silkEdges);
        var same = EmpireSave.Decode(EmpireSave.Encode(local), local.Map); same.Activate();
        Check(directions.All(p => RoadPaintSystem.Tiles[p.Key].silkEdges == p.Value), "Saving retains each actual route edge.");
        HistoricalPorts();
        Console.WriteLine($"Historical Silk Roads: ordinary Earth, empty custom and procedural controls passed, Tang laid {laid.Length} tiles on the real DEM; save/load, date line, markets and ports passed.");
    }

    static void HistoricalPorts()
    {
        var map = RoadMap("historical ports", TerrainPreset.Earth);
        for (int y = 13; y <= 18; y++)
        for (int x = 0; x < map.Width; x++)
        {
            int i = map.Index(x,y);
            map.Water[i] = WaterKind.ShallowOcean; map.Elevation[i] = -50; map.WaterLevel[i] = 0; map.Biomes[i] = Biome.Water;
        }
        FlatTerrainAnalysis.Build(map, default, false);
        var w = new EmpireWorld(map, 33); w.Activate();
        var a = RoadRealm(w, 91, 12, "甲港").Capital;
        var b = RoadRealm(w, 6, 19, "乙港").Capital;
        var ports = new[]{a,b};
        var stops = ports.Select(c => new[]{ (c.Tile % w.Width + .5f) * 360 / w.Width - 180,
            (c.Tile / w.Width + .5f) * 180 / w.Height - 90 }).ToList();
        var era = new WorldMapEra();
        era.silk.Add(new WorldMapSilkRoute { name = "陆路断点", pts = stops });
        era.silk.Add(new WorldMapSilkRoute { name = "两岸通商", pts = stops, sea = true });
        SilkRoadSystem.BuildForScenario(w, era);
        Check(RoadPaintSystem.Tiles.Count == 0 && SilkRoadSystem.Routes.Count == 1 &&
            SilkRoadSystem.Routes[0].sea && !SilkRoadSystem.Links().Any(),
            "The ocean breaks the land market chain, and planned harbours cannot trade before their docks are built.");
        foreach (var port in ports)
        {
            FlatHarvestResources.StoreCargo(map, port.Realm.Id, port.Id, new TownCargo { Wood = 20 });
            CityGatheringSites.AdvanceFishing(port, 1, false);
        }
        Check(SilkRoadSystem.Links().Single() == (a.Realm,b.Realm), "Completing both docks activates the existing sea trade route.");
        var saved = EmpireSave.Decode(EmpireSave.Encode(w), map); saved.Activate();
        Check(SilkRoadSystem.Routes.Count == 1 && SilkRoadSystem.Links().Single() == (saved.Realms[a.Realm.Id],saved.Realms[b.Realm.Id]),
            "The paid ports and their maritime market link survive loading the same map.");
    }

    static void EmpireSeaLanes()
    {
        var map = RoadMap("two actual ocean docks");
        for (int y = 13; y <= 18; y++) for (int x = 0; x < map.Width; x++)
        {
            int i = map.Index(x,y);
            map.Water[i] = WaterKind.ShallowOcean; map.Elevation[i] = -50; map.WaterLevel[i] = 0; map.Biomes[i] = Biome.Water;
        }
        FlatTerrainAnalysis.Build(map, default, false);
        var w = new EmpireWorld(map, 33);
        w.Activate();
        var a = RoadRealm(w, 91, 12, "甲港").Capital;
        var b = RoadRealm(w, 6, 19, "乙港").Capital;
        var runner = new EmpireRunner(w,0);
        RoadFrames(runner, 0, 130);
        Check(RoadNetwork.LaneTileIds.Count == 0, "A coast without completed docks cannot create a shipping lane.");
        foreach (var port in new[]{a,b})
        {
            FlatHarvestResources.StoreCargo(map, port.Realm.Id, port.Id, new TownCargo { Wood = 20 });
            CityGatheringSites.AdvanceFishing(port,1,false);
            Check(CityGatheringSites.HasDock(port), "A working port must exist at each end of this sea route.");
        }
        RoadFrames(runner, 0, 220);
        Check(RoadNetwork.LaneTileIds.Count >= 3 && RoadNetwork.LaneTileIds.All(i =>
            FlatTerrainAnalysis.Ocean(map.Water[i]) && (i % map.Width < 12 || i % map.Width > 85)),
            "Shipping lanes must connect paid docks through water across the short side of the date line.");
        Console.WriteLine($"Empire sea lanes: {RoadNetwork.LaneTileIds.Count} dashed water tiles between two completed ports; empty coast produced zero.");
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
    }
}
