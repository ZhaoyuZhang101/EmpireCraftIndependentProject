using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Orbis.Flat;

internal static class NaturalProvinceRegression
{
    public static void Run()
    {
        IslandsAndBarriers();
        SurveyedRiver();
        LatitudeAndScale();
        LocalChanges();
        LocalLandforms();
        ContinuousEditing();
        PersistenceAndCancellation();
        Console.WriteLine("PASS natural provinces: topology, physical scale, rivers/ridges, stable local edits and restore.");
    }

    static WorldData Sea(int width = 128)
    {
        var world = new WorldData(width, width / 2, "natural province regression", TerrainPreset.Continents);
        Array.Fill(world.Water, WaterKind.DeepOcean);
        Array.Fill(world.Elevation, (short)-100);
        return world;
    }

    static List<int> Land(WorldData world, int left, int bottom, int columns, int rows)
    {
        var tiles = new List<int>();
        for (int y = bottom; y < bottom + rows; y++)
            for (int x = left; x < left + columns; x++)
            {
                int t = world.Index(x, y);
                world.Water[t] = WaterKind.Land;
                world.Elevation[t] = 100;
                tiles.Add(t);
            }
        return tiles;
    }

    static void Check(bool value, string why)
    {
        if (!value) throw new Exception("Natural provinces: " + why);
    }

    static void CheckMap(WorldData w, NaturalProvinceMap map)
    {
        var byId = new Dictionary<int, HashSet<int>>();
        for (int t = 0; t < w.Count; t++)
        {
            int id = map.ProvinceAt(t);
            Check(id >= 0 && id < map.NextId, "invalid ID");
            if (FlatTerrainAnalysis.AreaWater(w.Water[t])) { Check(id == 0, "water claimed"); continue; }
            Check(id != 0, "unclaimed terrain");
            if (!byId.TryGetValue(id, out var cells)) byId.Add(id, cells = new HashSet<int>());
            cells.Add(t);
        }
        foreach (var pair in byId)
        {
            var direct = map.TilesOf(pair.Key);
            Check(direct.Count == pair.Value.Count && pair.Value.SetEquals(direct), "member index disagrees");
            var remaining = new HashSet<int>(pair.Value);
            var queue = new Queue<int>();
            queue.Enqueue(direct[0]);
            remaining.Remove(direct[0]);
            while (queue.Count > 0)
            {
                int tile = queue.Dequeue();
                for (int dir = 0; dir < 4; dir++)
                {
                    int n = w.Neighbor(tile, dir);
                    if (remaining.Remove(n)) queue.Enqueue(n);
                }
            }
            Check(remaining.Count == 0, "disconnected ID " + pair.Key);
            Check(map.AreaKm2(pair.Key) > 0, "non-positive mapped land area");
        }
        Check(map.TilesOf(0).Count == 0 && map.AreaKm2(0) == 0, "water returned as one province");
    }

    static int[] Labels(WorldData w, NaturalProvinceMap map) =>
        Enumerable.Range(0, w.Count).Select(map.ProvinceAt).ToArray();

    static void IslandsAndBarriers()
    {
        var w = Sea();
        Land(w, -2, 16, 4, 1);
        Land(w, 4, 17, 1, 1);
        Land(w, 45, 10, 42, 42);
        int lake = w.Index(54, 30);
        w.Water[lake] = WaterKind.Lake;
        var plain = NaturalProvinceMap.Build(w, CancellationToken.None);
        var again = NaturalProvinceMap.Build(w, CancellationToken.None);
        Check(Labels(w, plain).SequenceEqual(Labels(w, again)), "same inputs changed boundaries");
        CheckMap(w, plain);
        Check(plain.ProvinceAt(w.Index(-2, 16)) == plain.ProvinceAt(w.Index(1, 16)), "small island cut at the dateline");
        Check(plain.ProvinceAt(w.Index(1, 16)) != plain.ProvinceAt(w.Index(4, 17)), "province crosses sea");
        int Crossings(NaturalProvinceMap map, int left, int right) =>
            Enumerable.Range(12, 38).Count(y => map.ProvinceAt(w.Index(left, y)) == map.ProvinceAt(w.Index(right, y)));
        int plainCrossings = Crossings(plain, 65, 67);
        Check(plainCrossings >= 5, "flat control needs interior transects");
        for (int y = 10; y < 52; y++) { int t = w.Index(66, y); w.Water[t] = WaterKind.River; w.Runoff[t] = 1000; }
        var river = NaturalProvinceMap.Build(w, CancellationToken.None);
        CheckMap(w, river);
        Check(Crossings(river, 65, 67) == 0, "major river must strictly separate its two banks (zero cross-river provinces)");
        // Also verify a partial river starting mid-continent cannot be wrapped around at its headwaters.
        for (int y = 10; y < 22; y++) { int t = w.Index(66, y); w.Water[t] = WaterKind.Land; w.Runoff[t] = 0; }
        var headwaters = NaturalProvinceMap.Build(w, CancellationToken.None);
        CheckMap(w, headwaters);
        int headCrossings = Enumerable.Range(22, 30).Count(y => headwaters.ProvinceAt(w.Index(65, y)) == headwaters.ProvinceAt(w.Index(67, y)));
        Check(headCrossings == 0, "province wrapped around river headwaters onto the opposite bank");
        // Verify a river running along/through a steep mountain canyon (Crest >= 5 adjacent to river) never bridges banks.
        for (int y = 22; y < 52; y++) { w.Elevation[w.Index(67, y)] = 1600; }
        var canyon = NaturalProvinceMap.Build(w, CancellationToken.None);
        CheckMap(w, canyon);
        int canyonCrossings = Enumerable.Range(22, 30).Count(y => canyon.ProvinceAt(w.Index(65, y)) == canyon.ProvinceAt(w.Index(67, y)));
        Check(canyonCrossings == 0, "river canyon with ridge bank must strictly separate its two banks");
        for (int y = 22; y < 52; y++) { w.Elevation[w.Index(67, y)] = 100; }
        // Verify full realistic generated world (ORBIS-2D-2026 512x256) has ZERO provinces crossing any visual river curve
        // and ZERO mid-river headwater wrap-arounds across river channels!
        var live = FlatGenerator.Generate(512, 256, "ORBIS-2D-2026", TerrainPreset.Continents, CancellationToken.None);
        var liveProv = live.NaturalProvinces;
        int liveVisualCross = 0, liveMidRiverWrap = 0;
        for (int t = 0; t < live.Count; t++)
        {
            if (FlatTerrainAnalysis.AreaWater(live.Water[t])) continue;
            int eT = live.Neighbor(t, 1), nT = live.Neighbor(t, 3);
            if (eT >= 0 && !FlatTerrainAnalysis.AreaWater(live.Water[eT]) &&
                NaturalProvinceMap.HasRiverCurveCrossing(live, t, eT) && liveProv.ProvinceAt(t) == liveProv.ProvinceAt(eT))
                liveVisualCross++;
            if (nT >= 0 && !FlatTerrainAnalysis.AreaWater(live.Water[nT]) &&
                NaturalProvinceMap.HasRiverCurveCrossing(live, t, nT) && liveProv.ProvinceAt(t) == liveProv.ProvinceAt(nT))
                liveVisualCross++;
            if (live.Water[t] != WaterKind.River) continue;
            int wT = live.Neighbor(t, 0), sT = live.Neighbor(t, 2);
            if (wT >= 0 && eT >= 0 && live.Water[wT] == WaterKind.Land && live.Water[eT] == WaterKind.Land &&
                liveProv.ProvinceAt(wT) == liveProv.ProvinceAt(eT) &&
                (NaturalProvinceMap.HasRiverCurveCrossing(live, wT, t) || NaturalProvinceMap.HasRiverCurveCrossing(live, t, eT)))
                liveMidRiverWrap++;
            if (sT >= 0 && nT >= 0 && live.Water[sT] == WaterKind.Land && live.Water[nT] == WaterKind.Land &&
                liveProv.ProvinceAt(sT) == liveProv.ProvinceAt(nT) &&
                (NaturalProvinceMap.HasRiverCurveCrossing(live, sT, t) || NaturalProvinceMap.HasRiverCurveCrossing(live, t, nT)))
                liveMidRiverWrap++;
        }
        Check(liveVisualCross == 0, $"ORBIS-2D-2026 generated world has {liveVisualCross} provinces crossing visual river curves");
        Check(liveMidRiverWrap == 0, $"ORBIS-2D-2026 generated world has {liveMidRiverWrap} mid-river headwater wrap-arounds");
        for (int y = 10; y < 52; y++) { int t = w.Index(66, y); w.Water[t] = WaterKind.Land; w.Elevation[t] = 2600; }
        var ridge = NaturalProvinceMap.Build(w, CancellationToken.None);
        CheckMap(w, ridge);
        Check(Crossings(ridge, 65, 67) == 0, "continuous mountain crest must strictly separate its flanks");
        for (int y = 10; y < 52; y++)
            for (int x = 66; x < 87; x++) w.Elevation[w.Index(x, y)] = 2000;
        var escarpment = NaturalProvinceMap.Build(w, CancellationToken.None);
        Check(Crossings(escarpment, 65, 66) == 0, "steep elevation escarpment must strictly separate upland and lowland");
        // Verify a broad multi-tile mountain range with flanking shoulders (where 1-tile Crest used to be 0)
        // AND a hydrological watershed divide align province boundaries naturally along the ridgeline.
        var broad = Sea();
        Land(broad, 45, 10, 42, 42);
        for (int y = 10; y < 52; y++)
        {
            broad.Elevation[broad.Index(65, y)] = 950;
            broad.Elevation[broad.Index(66, y)] = 1100;
            broad.Elevation[broad.Index(67, y)] = 950;
            for (int x = 45; x < 87; x++)
            {
                int t = broad.Index(x, y);
                if (x <= 65) broad.Downstream[t] = x > 45 ? broad.Index(x - 1, y) : broad.Index(44, y);
                else if (x >= 67) broad.Downstream[t] = x < 86 ? broad.Index(x + 1, y) : broad.Index(87, y);
                else broad.Downstream[t] = broad.Index(67, y);
            }
        }
        var broadMap = NaturalProvinceMap.Build(broad, CancellationToken.None);
        CheckMap(broad, broadMap);
        int broadCrossings = Enumerable.Range(12, 38).Count(y => broadMap.ProvinceAt(broad.Index(64, y)) == broadMap.ProvinceAt(broad.Index(68, y)));
        Check(broadCrossings == 0, $"broad mountain range + watershed divide must separate opposing valleys (crossings={broadCrossings})");

        // Verify a gradual foothill slope (every step < CliffMeters and Crest == 0) separates lowland plains
        // from an elevated plateau/mountain shelf along the natural foothill break.
        var piedmont = Sea();
        Land(piedmont, 45, 10, 42, 42);
        for (int y = 10; y < 52; y++)
        {
            for (int x = 45; x < 87; x++)
            {
                int t = piedmont.Index(x, y);
                short elev = x <= 62 ? (short)100
                    : x == 63 ? (short)320
                    : x == 64 ? (short)620
                    : x == 65 ? (short)960
                    : (short)1350;
                piedmont.Elevation[t] = elev;
                piedmont.Downstream[t] = x > 45 ? piedmont.Index(x - 1, y) : piedmont.Index(44, y);
            }
        }
        var piedmontMap = NaturalProvinceMap.Build(piedmont, CancellationToken.None);
        CheckMap(piedmont, piedmontMap);
        int piedmontCross = Enumerable.Range(12, 38).Count(y => piedmontMap.ProvinceAt(piedmont.Index(61, y)) == piedmontMap.ProvinceAt(piedmont.Index(67, y)));
        Check(piedmontCross <= 3, $"gradual foothill escarpment should separate lowland plains from high upland (crossings={piedmontCross})");

        // Verify two parallel tributary valleys draining to the SAME river mouth (sinkA == sinkB!) separated
        // by a moderate interfluve ridge (Crest < 5) are cleanly separated along the tributary divide.
        var interfluve = Sea();
        Land(interfluve, 45, 10, 42, 42);
        for (int y = 10; y < 52; y++)
        {
            int westRiver = interfluve.Index(60, y), eastRiver = interfluve.Index(72, y);
            interfluve.Water[westRiver] = interfluve.Water[eastRiver] = WaterKind.River;
            interfluve.Runoff[westRiver] = interfluve.Runoff[eastRiver] = 500;
            interfluve.Downstream[westRiver] = y > 10 ? interfluve.Index(60, y - 1) : interfluve.Index(66, 9);
            interfluve.Downstream[eastRiver] = y > 10 ? interfluve.Index(72, y - 1) : interfluve.Index(66, 9);
            for (int x = 61; x <= 71; x++)
            {
                int t = interfluve.Index(x, y);
                int dist = Math.Abs(x - 66);
                interfluve.Elevation[t] = (short)(820 - dist * 130);
                interfluve.Downstream[t] = x < 66 ? interfluve.Index(x - 1, y) : interfluve.Index(x + 1, y);
            }
        }
        // Join both tributaries at the bottom row (y=10) into one shared sea sink so sinkA == sinkB!
        for (int x = 60; x <= 72; x++)
        {
            int t = interfluve.Index(x, 10);
            interfluve.Water[t] = WaterKind.River;
            interfluve.Downstream[t] = x < 66 ? interfluve.Index(x + 1, 10) : x > 66 ? interfluve.Index(x - 1, 10) : interfluve.Index(66, 9);
        }
        var interfluveMap = NaturalProvinceMap.Build(interfluve, CancellationToken.None);
        CheckMap(interfluve, interfluveMap);
        int interfluveCross = Enumerable.Range(14, 34).Count(y => interfluveMap.ProvinceAt(interfluve.Index(62, y)) == interfluveMap.ProvinceAt(interfluve.Index(70, y)));
        Check(interfluveCross == 0, $"interfluve ridge between two tributary valleys of the same river must separate them (crossings={interfluveCross})");

        Console.WriteLine($"Paired crossings in the synthetic transect, same ID on both banks: plain {plainCrossings}, river {Crossings(river, 65, 67)}, headwaters {headCrossings}, ridge {Crossings(ridge, 65, 67)}, broad-divide {broadCrossings}, piedmont {piedmontCross}, interfluve {interfluveCross} of 38.");
    }

    static void LatitudeAndScale()
    {
        var w = Sea(256);
        Array.Fill(w.Water, WaterKind.Land);
        Array.Fill(w.Elevation, (short)100);
        var map = NaturalProvinceMap.Build(w, CancellationToken.None);
        CheckMap(w, map);
        var unique = Labels(w, map).Distinct().ToList();
        int MedianAt(int y)
        {
            var counts = Enumerable.Range(0, w.Width).Select(x => map.TilesOf(map.ProvinceAt(w.Index(x, y))).Count).OrderBy(n => n).ToList();
            return counts[counts.Count / 2];
        }
        int equator = MedianAt(w.Height / 2), polar = MedianAt(w.Height / 10);
        Check(equator >= 4 && equator <= 18 && polar >= equator * 1.35, "unreadable resolution or uncorrected high latitudes");
        Check(unique.Max(id => map.TilesOf(id).Count) <= 64, "unbounded coarse-map province");
        double sphere = 4 * Math.PI * 6371.0088 * 6371.0088;
        Check(Math.Abs(unique.Sum(map.AreaKm2) / sphere - 1) < 1e-8, "sum of spherical tile areas differs from Earth");
        int highWidth = 4096, latitudeRow = highWidth / 4;
        double fullSize = NaturalProvinceMap.NominalTilesAt(highWidth, highWidth / 2, latitudeRow) *
                          NaturalProvinceMap.TileAreaKm2(highWidth, highWidth / 2, latitudeRow);
        Check(fullSize >= 1000 && fullSize <= 2500, "fine-map target outside measured holding scale");
        Check(NaturalProvinceMap.NominalTilesAt(512, 256, 128) >= 4, "coarse-map target below readable footprint");
        Console.WriteLine($"Natural province scale: 256-wide all-land medians {equator} equatorial and {polar} high-latitude tiles, fine target {fullSize:F0} km2.");
    }

    static void SurveyedRiver()
    {
        var w = Sea();
        w.Preset = TerrainPreset.Earth;
        Array.Fill(w.Elevation, (short)100);
        Array.Fill(w.Water, WaterKind.Land);
        w.Elevation[w.Index(67, 30)] = 325;
        var plain = NaturalProvinceMap.Build(w, CancellationToken.None);
        var bed = new byte[w.Count * 2];
        for (int tile = 0; tile < w.Count; tile++)
        {
            int p = ((w.Height - 1 - tile / w.Width) * w.Width + tile % w.Width) * 2;
            bed[p] = unchecked((byte)w.Elevation[tile]);
            bed[p + 1] = (byte)(w.Elevation[tile] >> 8);
        }
        using var mask = new MemoryStream();
        using var maskWriter = new BinaryWriter(mask);
        maskWriter.Write(0x3152574f);
        maskWriter.Write(w.Width);
        maskWriter.Write(1);
        maskWriter.Write(FlatWaterReference.Dry);
        maskWriter.Write(w.Count);
        w.WaterReference = FlatWaterReference.Read(w.Width, bed, mask.ToArray());
        using var vector = new MemoryStream();
        using var writer = new BinaryWriter(vector);
        writer.Write(0x3156524f);
        writer.Write(1);
        writer.Write((byte)1);
        writer.Write((ushort)2);
        ushort x = (ushort)Math.Round(66d * 65535 / w.Width);
        writer.Write(x); writer.Write((ushort)0);
        writer.Write(x); writer.Write(ushort.MaxValue);
        w.RiverReference = FlatEarthRiverReference.Read(vector.ToArray());
        w.Facts = new FlatTerrainFacts(w.Count);
        w.Facts.RiverCurves = FlatRiverCurves.Build(w, w.Facts, CancellationToken.None);
        var river = NaturalProvinceMap.Build(w, CancellationToken.None);
        int CountSameBank(NaturalProvinceMap map) => Enumerable.Range(8, 48)
            .Count(y => map.ProvinceAt(w.Index(65, y)) == map.ProvinceAt(w.Index(66, y)));
        Console.WriteLine($"WGS84 survey-only transect, same ID across the measured river: plain {CountSameBank(plain)}, river {CountSameBank(river)} of 48.");
        Check(Enumerable.Range(8, 48).All(y => NaturalProvinceMap.HasRiverCurveCrossing(w, w.Index(65, y), w.Index(66, y))),
            "the survey fixture must cross all measured tile faces");
        Check(CountSameBank(river) == 0, "surveyed river crossing tile faces must strictly separate its banks");
        CheckMap(w, river);
        var rebuilt = plain.Clone();
        rebuilt.ReconcileAfterRebuild(w, default);
        Check(CountSameBank(rebuilt) == 0, "an updated survey must split banks even when the bed heights are unchanged");
        CheckMap(w, rebuilt);

        // The saved labels restore before Earth resources are attached. A one-cell
        // extension on the east bank must subsequently respect the measured river
        // in the restored world and a clone, even though no simulated river is present.
        Array.Fill(w.Water, WaterKind.DeepOcean);
        int west = w.Index(65, 30), fresh = w.Index(66, 30), east = w.Index(67, 30);
        w.Water[west] = w.Water[east] = WaterKind.Land;
        var ids = new int[w.Count]; ids[west] = 2; ids[east] = 8;
        var cloneWorld = w.Clone();
        var cloneMap = NaturalProvinceMap.Restore(w, ids, 10).Clone();
        var restoredWorld = w.Clone(); restoredWorld.Facts = null;
        var restoredMap = NaturalProvinceMap.Restore(restoredWorld, ids, 10);
        Check(Labels(w, restoredMap).SequenceEqual(ids), "absent derived river geometry changed saved labels");
        var noSurvey = restoredWorld.Clone();
        var noSurveyMap = NaturalProvinceMap.Restore(noSurvey, ids, 10);
        restoredWorld.Facts = new FlatTerrainFacts(w.Count);
        FlatEarthRiverReference.Restore(restoredWorld, bed, mask.ToArray(), vector.ToArray(), CancellationToken.None);
        foreach (var pair in new[] { (cloneWorld, cloneMap), (restoredWorld, restoredMap), (noSurvey, noSurveyMap) })
        {
            pair.Item1.Water[fresh] = WaterKind.Land;
            pair.Item2.UpdateLocal(pair.Item1, new[] { fresh });
        }
        Check(noSurveyMap.ProvinceAt(fresh) == 2 && cloneMap.ProvinceAt(fresh) == 8 && restoredMap.ProvinceAt(fresh) == 8,
            "restored or cloned bank lost its local survey-crossing cost");
    }

    static void LocalChanges()
    {
        var w = Sea(256);
        var home = Land(w, 80, 60, 3, 2);
        var remote = Land(w, 155, 60, 35, 15);
        var map = NaturalProvinceMap.Build(w, CancellationToken.None);
        var before = Labels(w, map);
        int homeId = map.ProvinceAt(home[0]);
        var speck = Land(w, 83, 60, 1, 1);
        map.UpdateLocal(w, new[] { speck[0], speck[0] });
        Check(map.ProvinceAt(speck[0]) == homeId, "a small coastal extension needs its adjacent ID");
        Check(map.LastChangedTiles.SequenceEqual(speck), "small edit delta missing/overstated");
        Check(map.LastVisitedTiles < w.Count / 30, "world-sized work on a one-tile edit");
        var arm = Land(w, 84, 59, 14, 3);
        var b = Labels(w, map);
        int priorNext = map.NextId;
        map.UpdateLocal(w, arm.AsEnumerable().Reverse());
        Check(arm.Any(t => map.ProvinceAt(t) >= priorNext), "large reclamation requires new provinces");
        Check(new HashSet<int>(map.LastChangedTiles).SetEquals(Enumerable.Range(0, w.Count).Where(t => b[t] != map.ProvinceAt(t))),
            "reclamation change list disagrees with raster");
        Check(remote.All(t => before[t] == map.ProvinceAt(t)), "distant territorial IDs moved");
        CheckMap(w, map);
        int revision = map.Revision;
        map.UpdateLocal(w, arm);
        Check(map.Revision == revision && map.LastChangedTiles.Count == 0, "repeat edit churned IDs");
        map.ReconcileAfterRebuild(w, CancellationToken.None);
        Check(map.Revision == revision && map.LastChangedTiles.Count == 0, "no-op terrain rebuild churned IDs");

        var narrow = Sea();
        var bridge = Land(narrow, -5, 31, 9, 1);
        var labels = new int[narrow.Count];
        foreach (int cell in bridge) labels[cell] = 7;
        var split = NaturalProvinceMap.Restore(narrow, labels, 12);
        int cut = bridge[5];
        narrow.Water[cut] = WaterKind.ShallowOcean;
        split.UpdateLocal(narrow, new[] { cut });
        Check(split.ProvinceAt(bridge[0]) == 7 && split.ProvinceAt(bridge[8]) >= 12, "severed ID or larger surviving fragment unstable");
        CheckMap(narrow, split);
        var fill = Land(narrow, 30, 25, 1, 1);
        split.ReconcileAfterRebuild(narrow, CancellationToken.None);
        Check(split.ProvinceAt(fill[0]) > 0, "global terrain reconciliation missed new land");
    }

    static void PersistenceAndCancellation()
    {
        var w = Sea();
        Land(w, 5, 20, 14, 4);
        var map = NaturalProvinceMap.Build(w, CancellationToken.None);
        var labels = Labels(w, map);
        var restored = NaturalProvinceMap.Restore(w, labels, map.NextId + 4);
        var clone = map.Clone();
        Check(Labels(w, clone).SequenceEqual(labels) && Labels(w, restored).SequenceEqual(labels), "copy or restore changed labels");
        Check(restored.NextId == map.NextId + 4, "retired IDs lost");
        Array.Fill(labels, 1);
        Check(restored.ProvinceAt(0) == 0, "restore aliases writable input");
        int tile = w.Index(9, 21);
        int old = map.ProvinceAt(tile);
        w.Water[tile] = WaterKind.Lake;
        clone.UpdateLocal(w, new[] { tile });
        Check(clone.ProvinceAt(tile) == 0 && map.ProvinceAt(tile) == old && map.TilesOf(old).Contains(tile), "clone mutated original membership");

        var cut = Sea();
        int a = Land(cut, 1, 1, 1, 1)[0], b = Land(cut, 8, 9, 1, 1)[0];
        var invalid = new int[cut.Count];
        invalid[a] = invalid[b] = 1;
        try { NaturalProvinceMap.Restore(cut, invalid, 2); throw new Exception("Disconnected save province was accepted."); }
        catch (InvalidDataException) { }
        invalid[b] = 0;
        try { NaturalProvinceMap.Restore(cut, invalid, 2); throw new Exception("Missing land label was accepted."); }
        catch (InvalidDataException) { }
        try { NaturalProvinceMap.Build(cut, new CancellationToken(true)); throw new Exception("Canceled partition was published."); }
        catch (OperationCanceledException) { }

        var corrupt = Sea();
        var oversized = Land(corrupt, 4, 30, 30, 1);
        var corruptIds = new int[corrupt.Count];
        foreach (int t in oversized) corruptIds[t] = 1;
        corruptIds[oversized[oversized.Count - 1] + 1] = -1;
        try { NaturalProvinceMap.Restore(corrupt, corruptIds, 2); throw new Exception("Oversized province was accepted."); }
        catch (InvalidDataException e) { Check(e.Message.Contains("maximum area"), "oversized input was accumulated until a later unrelated bad tile"); }
        var exhausted = Sea();
        int oldTile = Land(exhausted, 1, 20, 1, 1)[0];
        var sparse = new int[exhausted.Count]; sparse[oldTile] = 1;
        var immutable = NaturalProvinceMap.Restore(exhausted, sparse, int.MaxValue - 1);
        exhausted.Water[oldTile] = WaterKind.DeepOcean;
        int newTile = Land(exhausted, 8, 20, 1, 1)[0];
        try { immutable.UpdateLocal(exhausted, new[] { oldTile, newTile }); throw new Exception("Near-exhausted ID allocator was advanced."); }
        catch (InvalidOperationException) { }
        Check(immutable.ProvinceAt(oldTile) == 1 && immutable.ProvinceAt(newTile) == 0 && immutable.NextId == int.MaxValue - 1,
            "allocator failure left a partial edit");
    }

    static void LocalLandforms()
    {
        var bend = Sea();
        var valley = Land(bend, 10, 30, 4, 3);
        var oldValley = new int[bend.Count];
        foreach (int tile in valley) oldValley[tile] = 1;
        var banks = NaturalProvinceMap.Restore(bend, oldValley, 2);
        int spring = bend.Index(11, 31);
        bend.Water[spring] = WaterKind.River;
        banks.UpdateLocal(bend, new[] { spring });
        Check(banks.ProvinceAt(spring - 1) != banks.ProvinceAt(spring + 1) &&
            banks.ProvinceAt(spring - bend.Width) != banks.ProvinceAt(spring + bend.Width),
            "a short locally drawn river cannot leave both banks connected around its source");
        CheckMap(bend, banks);

        var w = Sea();
        var ridgeSite = Land(w, 20, 30, 7, 2);
        var shelf = Land(w, 40, 30, 6, 4);
        int distant = Land(w, 92, 30, 1, 1)[0];
        var saved = new int[w.Count];
        foreach (int t in ridgeSite) saved[t] = 1;
        foreach (int t in shelf) saved[t] = t % w.Width < 43 ? 2 : 3;
        saved[distant] = 4;
        var map = NaturalProvinceMap.Restore(w, saved, 5);
        int r0 = w.Index(23, 30), r1 = w.Index(23, 31);
        w.Elevation[r0] = 1500;
        map.UpdateLocal(w, new[] { r0 });
        Check(ridgeSite.All(t => map.ProvinceAt(t) == 1), "incomplete one-tile crest churned established territory");
        w.Elevation[r1] = 1500;
        map.UpdateLocal(w, new[] { r1 });
        Check(map.ProvinceAt(w.Index(21, 31)) != map.ProvinceAt(w.Index(25, 31)), "ridge drawn over multiple calls failed to separate its flanks");
        foreach (int t in new[] { r0, r1 }) w.Elevation[t] = 100;
        map.UpdateLocal(w, new[] { r0, r1 });
        Check(map.ProvinceAt(w.Index(21, 31)) == map.ProvinceAt(w.Index(25, 31)), "leveling the former local barrier left detached subscale units");
        var terrace = new List<int>();
        for (int y = 32; y <= 33; y++)
            for (int x = 40; x <= 45; x++)
            {
                int t = w.Index(x, y);
                terrace.Add(t);
                w.Elevation[t] = 1300;
            }
        var before = Labels(w, map);
        int next = map.NextId;
        map.UpdateLocal(w, terrace);
        Check(terrace.Any(t => map.ProvinceAt(t) >= next), "broad grading on existing land never produced a new province");
        Check(map.ProvinceAt(w.Index(40, 30)) == 2 && map.ProvinceAt(w.Index(45, 30)) == 3, "unmodified old lowlands lost their IDs");
        Check(terrace.All(t => map.ProvinceAt(t) != 2 && map.ProvinceAt(t) != 3), "new terrace was left spanning the escarpment");
        Check(map.ProvinceAt(distant) == 4 && map.LastVisitedTiles < w.Count / 8, "local grading spread to remote units");
        Check(new HashSet<int>(map.LastChangedTiles).SetEquals(Enumerable.Range(0, w.Count).Where(t => before[t] != map.ProvinceAt(t))),
            "large terrain-only stroke reported inaccurate territory delta");
        CheckMap(w, map);

        var shoulder = Sea();
        var hillside = Land(shoulder, 54, 26, 13, 9);
        var oldHill = new int[shoulder.Count];
        foreach (int t in hillside)
            oldHill[t] = 1 + ((t % shoulder.Width - 54) / 3) + 5 * ((t / shoulder.Width - 26) / 3);
        var slow = NaturalProvinceMap.Restore(shoulder, oldHill, 20);
        for (int stroke = 1; stroke <= 8; stroke++)
        {
            var touched = new List<int>();
            for (int y = 27; y <= 33; y++)
                for (int x = 55; x <= 65; x++)
                {
                    int depth = Math.Min(Math.Min(x - 54, 66 - x), Math.Min(y - 26, 34 - y));
                    int t = shoulder.Index(x, y);
                    shoulder.Elevation[t] = (short)(100 + stroke * 60 * depth);
                    touched.Add(t);
                }
            slow.UpdateLocal(shoulder, touched);
        }
        Check(hillside.Any(t => oldHill[t] != slow.ProvinceAt(t)), "gradual wide uplift remained fixed despite substantial relief");
        Check(!slow.LastLandMaskChanged, "uplift misreported a coastline change");
        CheckMap(shoulder, slow);
    }

    static void ContinuousEditing()
    {
        var w = Sea();
        var full = Land(w, 37, 31, 7, 2);
        var labels = new int[w.Count];
        foreach (int t in full) labels[t] = 3;
        var saturated = NaturalProvinceMap.Restore(w, labels, 10);
        int added = Land(w, 44, 31, 1, 1)[0];
        saturated.UpdateLocal(w, new[] { added });
        Check(saturated.ProvinceAt(added) == 3 && saturated.ProvinceAt(w.Index(43, 31)) == 3,
            "small reclamation rejected by a full coast instead of making bounded local room");
        CheckMap(w, saturated);

        Land(w, -18, 20, 85, 18);
        saturated = NaturalProvinceMap.Build(w, CancellationToken.None);
        var restored = NaturalProvinceMap.Restore(w, Labels(w, saturated), saturated.NextId);
        var random = new Random(4107);
        for (int step = 0; step < 65; step++)
        {
            int cx = random.Next(-22, 72), cy = random.Next(17, 41);
            int width = random.Next(1, 9), height = random.Next(1, 5);
            int mode = random.Next(4);
            var tiles = new List<int>();
            for (int y = cy; y < cy + height; y++)
                for (int x = cx; x < cx + width; x++)
                {
                    int tile = w.Index(x, y);
                    w.Water[tile] = mode == 0 ? WaterKind.Lake : mode == 1 ? WaterKind.River : WaterKind.Land;
                    w.Elevation[tile] = (short)(mode == 3 ? 1800 : mode == 0 ? -150 : 110);
                    tiles.Add(tile);
                }
            var before = Labels(w, saturated);
            saturated.UpdateLocal(w, tiles);
            restored.UpdateLocal(w, tiles.AsEnumerable().Reverse());
            var after = Labels(w, saturated);
            Check(after.SequenceEqual(Labels(w, restored)) && saturated.NextId == restored.NextId, "resumed edit changed future IDs");
            Check(saturated.LastChangedTiles.SequenceEqual(Enumerable.Range(0, w.Count).Where(t => before[t] != after[t])),
                "incremental edit delta differs from changed terrain raster");
            if (step % 8 == 0)
            {
                CheckMap(w, saturated);
                restored = NaturalProvinceMap.Restore(w, after, saturated.NextId);
            }
        }
        CheckMap(w, saturated);
    }

    // Explicit diagnostic for real map sizes. Each invocation measures one map.
    public static void MeasureEarth(int width, bool surfaceOnly)
    {
        if (!WorldData.SupportsDimensions(width, width / 2)) throw new ArgumentOutOfRangeException(nameof(width));
        const string assets = "Assets/ORBIS/Resources/ORBIS/FlatWorld";
        var bed = File.ReadAllBytes(Path.Combine(assets, $"Earth{width}.bytes"));
        var water = File.ReadAllBytes(Path.Combine(assets, $"EarthWater{width}.bytes"));
        var rivers = File.ReadAllBytes(Path.Combine(assets, "EarthRivers.bytes"));
        const string seed = "natural Earth benchmark";
        var token = CancellationToken.None;
        WorldData world;
        if (surfaceOnly)
        {
            world = new WorldData(width, width / 2, seed, TerrainPreset.Earth);
            var source = world.WaterReference = FlatWaterReference.Read(width, bed, water);
            world.RiverReference = FlatEarthRiverReference.Read(rivers);
            for (int tile = 0; tile < world.Count; tile++)
            {
                world.Elevation[tile] = source.OriginalBed(tile);
                short stage = source.At(tile);
                world.Water[tile] = stage == FlatWaterReference.Dry ? WaterKind.Land :
                    stage == FlatWaterReference.Marine || stage == FlatWaterReference.Passage ? WaterKind.DeepOcean : WaterKind.Lake;
            }
            world.Facts = new FlatTerrainFacts(world.Count);
            world.Facts.RiverCurves = FlatRiverCurves.Build(world, world.Facts, token);
        }
        else world = FlatGenerator.Generate(width, width / 2, seed, TerrainPreset.Earth, token, bed, water, rivers);
        var timer = Stopwatch.StartNew();
        var map = NaturalProvinceMap.Build(world, token);
        timer.Stop();
        int sameBank = 0, crossedFaces = 0;
        for (int t = 0; t < world.Count; t++)
        {
            if (map.ProvinceAt(t) <= 0) continue;
            for (int d = 1; d < 4; d += 2)
            {
                int n = world.Neighbor(t, d);
                if (n < 0 || map.ProvinceAt(n) <= 0 || !NaturalProvinceMap.HasRiverCurveCrossing(world, t, n)) continue;
                crossedFaces++;
                if (map.ProvinceAt(t) == map.ProvinceAt(n)) sameBank++;
            }
        }
        Console.WriteLine($"Earth{width}: {sameBank} unsplit province faces out of {crossedFaces} river crossings.");
        Check(crossedFaces > 0 && sameBank == 0, "every measured river crossing must separate Earth provinces");
        var france = new HashSet<int>();
        var polar = new HashSet<int>();
        for (int row = 0; row < world.Height; row++)
        {
            double latitude = (row + .5) * 180 / world.Height - 90;
            bool nearPole = Math.Abs(latitude) >= 75, inFrance = latitude >= 43 && latitude <= 50;
            if (!nearPole && !inFrance) continue;
            for (int x = 0; x < width; x++)
            {
                int id = map.ProvinceAt(row * width + x);
                if (id == 0) continue;
                if (nearPole) polar.Add(id);
                double longitude = (x + .5) * 360 / width - 180;
                if (inFrance && longitude >= 0 && longitude <= 6) france.Add(id);
            }
        }
        var areas = france.Select(map.AreaKm2).OrderBy(v => v).ToArray();
        var sizes = france.Select(id => map.TilesOf(id).Count).OrderBy(v => v).ToArray();
        string mode = surfaceOnly ? "surveyed topography, lakes/coast/river lines" : "full generated Earth including simulated hydrology";
        Console.WriteLine($"Earth {width}x{world.Height}, {mode}, {map.Count} provinces, province build {timer.ElapsedMilliseconds} ms.");
        Console.WriteLine($"France 0..6 E / 43..50 N, {areas.Length} intersecting provinces, area Q1/median/Q3 {areas[areas.Length / 4]:F0}/{areas[areas.Length / 2]:F0}/{areas[areas.Length * 3 / 4]:F0} km2, median {sizes[sizes.Length / 2]} cells.");
        Console.WriteLine($"Polar >=75 deg, {polar.Count} intersecting provinces, largest tile count {polar.Max(id => map.TilesOf(id).Count)}, largest surface area {polar.Max(map.AreaKm2):F0} km2.");
    }
}
