using System;
using System.Diagnostics;
using System.Threading;
using Orbis.Flat;

public static class LocalBrushRegression
{
    static void Check(bool ok, string msg)
    {
        if (!ok) throw new Exception("LocalBrushRegression FAIL: " + msg);
    }

    public static void Run()
    {
        var world = FlatGenerator.Generate(256, 128, "LOCAL-BRUSH-QA-2026", TerrainPreset.Continents, CancellationToken.None);
        int initialTerrainRev = world.TerrainRevision;
        int initialLocalRev = world.LocalTerrainRevision;
        world.DirtyChunks.Clear();

        // 1. Find a coastal ocean tile next to dry land and raise a 3x3 island (+400 m) in SetHeight mode.
        int coastalSea = -1, adjacentLand = -1;
        for (int y = 20; y < world.Height - 20 && coastalSea < 0; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                int i = y * world.Width + x;
                if (!FlatTerrainAnalysis.Ocean(world.Water[i])) continue;
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(i, d);
                    if (n >= 0 && world.Water[n] == WaterKind.Land && world.Elevation[n] >= 50)
                    {
                        coastalSea = i;
                        adjacentLand = n;
                        break;
                    }
                }
                if (coastalSea >= 0) break;
            }
        }
        Check(coastalSea >= 0 && adjacentLand >= 0, "Found coastal ocean + adjacent land fixture");

        var sw = Stopwatch.StartNew();
        var raiseIsland = FlatLocalTerrainBrush.Apply(world, coastalSea, brushIndex: 2, FlatBrushMode.SetHeight, targetMeters: 400);
        double elapsedMs = sw.Elapsed.TotalMilliseconds;

        Check(raiseIsland.AnyChanged && raiseIsland.ChangedTiles == 9, $"3x3 SetHeight modified 9 tiles (actual={raiseIsland.ChangedTiles})");
        Check(world.TerrainRevision == initialTerrainRev && world.LocalTerrainRevision == initialLocalRev + 1,
            "Local brush increments LocalTerrainRevision without triggering global TerrainRevision rebuild");
        Check(world.DirtyChunks.Count > 0 && world.DirtyChunks.Count <= 6,
            $"Dirty chunks strictly bounded to local brush halo (dirtyChunks={world.DirtyChunks.Count}, totalChunks={world.ChunkWidth * ((world.Height + 31) / 32)})");
        Check(world.Elevation[coastalSea] == 400 && world.Water[coastalSea] == WaterKind.Land && world.Facts.ShoreDistance[coastalSea] < 0f,
            $"Raised seafloor immediately emerged as dry land (elev={world.Elevation[coastalSea]}, water={world.Water[coastalSea]}, shore={world.Facts.ShoreDistance[coastalSea]:F3})");
        Check(world.Biomes[coastalSea] != Biome.Water && world.Fertility[coastalSea] > 0f,
            $"Emerged island receives valid terrestrial biome ({world.Biomes[coastalSea]}) and fertility ({world.Fertility[coastalSea]:F2})");
        Console.WriteLine($"PASS 3x3 island SetHeight local update: {elapsedMs:F2} ms, {world.DirtyChunks.Count} dirty chunks");

        // 2. Verify exactness of local ShoreDistance against a full-world BuildShore reference!
        var refFacts = world.Facts.Clone();
        FlatSurfaceSampling.BuildShore(world, refFacts, CancellationToken.None);
        float maxShoreDiff = 0f;
        for (int i = 0; i < world.Count; i++)
            maxShoreDiff = Math.Max(maxShoreDiff, Math.Abs(world.Facts.ShoreDistance[i] - refFacts.ShoreDistance[i]));
        Check(maxShoreDiff < 1e-4f, $"Local ShoreDistance matches full-planet Euclidean BuildShore within 1e-4 (maxDiff={maxShoreDiff:E3})");
        Console.WriteLine($"PASS local ShoreDistance parity vs full-planet BuildShore: maxDiff={maxShoreDiff:E3}");

        // 3. Find a current coastal land tile (adjacent to live ocean) and lower it below sea level (-80 m) -> ocean floods in immediately!
        int liveCoastalLand = -1;
        for (int y = 20; y < world.Height - 20 && liveCoastalLand < 0; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                int i = y * world.Width + x;
                if (world.Water[i] != WaterKind.Land || world.Elevation[i] < 40) continue;
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(i, d);
                    if (n >= 0 && FlatTerrainAnalysis.Ocean(world.Water[n])) { liveCoastalLand = i; break; }
                }
            }
        }
        Check(liveCoastalLand >= 0, "Found live coastal land tile adjacent to ocean");
        world.DirtyChunks.Clear();
        var cutBay = FlatLocalTerrainBrush.Apply(world, liveCoastalLand, brushIndex: 0, FlatBrushMode.SetHeight, targetMeters: -80);
        Check(cutBay.AnyChanged && world.Elevation[liveCoastalLand] == -80, "1-tile coastal cut set elevation to -80 m");
        Check(world.Water[liveCoastalLand] == WaterKind.ShallowOcean && world.WaterLevel[liveCoastalLand] == 0 && world.Facts.ShoreDistance[liveCoastalLand] > 0f,
            $"Coastal cut connected to ocean immediately flooded with ShallowOcean (water={world.Water[liveCoastalLand]}, shore={world.Facts.ShoreDistance[liveCoastalLand]:F3}, depth={world.Facts.Depth[liveCoastalLand]:F1})");

        // 4. Inland basin vs coastal channel: dig inland pit -> pools as Lake; raise high mountain -> cools via lapse rate to Alpine/Snow & reverses cleanly!
        int inland = -1;
        for (int y = 28; y < world.Height - 28 && inland < 0; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                int i = y * world.Width + x;
                if (world.Water[i] == WaterKind.Land && world.CoastDistance[i] >= 10 && world.Elevation[i] >= 100 && world.Elevation[i] <= 900)
                {
                    inland = i;
                    break;
                }
            }
        }
        Check(inland >= 0, "Found inland land tile >= 10 tiles from coast");

        float baseMeanTemp = world.Facts.MeanTemperature[inland];
        short origInlandElev = world.Elevation[inland];
        FlatLocalTerrainBrush.Apply(world, inland, brushIndex: 2, FlatBrushMode.SetHeight, targetMeters: 3800);
        Check(world.Facts.MeanTemperature[inland] < baseMeanTemp - 12f,
            $"Raising mountain to 3800 m cools local mean temperature via lapse rate ({baseMeanTemp:F1} C -> {world.Facts.MeanTemperature[inland]:F1} C, biome={world.Biomes[inland]}, mat={world.Facts.Materials[inland]})");

        // Lower back to original elevation -> temperature restores reversibly!
        FlatLocalTerrainBrush.Apply(world, inland, brushIndex: 2, FlatBrushMode.SetHeight, targetMeters: origInlandElev);
        Check(Math.Abs(world.Facts.MeanTemperature[inland] - baseMeanTemp) < 0.05f,
            $"Lowering mountain back to {origInlandElev} m reversibly restores temperature ({world.Facts.MeanTemperature[inland]:F2} C vs {baseMeanTemp:F2} C)");

        // Dig inland crater (-80 m) -> landlocked Lake!
        FlatLocalTerrainBrush.Apply(world, inland, brushIndex: 0, FlatBrushMode.SetHeight, targetMeters: -80);
        Check(world.Water[inland] == WaterKind.Lake && world.Facts.ShoreDistance[inland] > 0f && world.Facts.Depth[inland] >= 79f,
            $"Landlocked -80 m excavation forms Lake (water={world.Water[inland]}, depth={world.Facts.Depth[inland]:F1})");

        // 5. Continuous Raise / Lower / Smooth stroke across the date line (x = width - 2 -> x = 2) in < 5 ms!
        int seamY = world.Height / 2;
        int fromSeam = seamY * world.Width + (world.Width - 2);
        int toSeam = seamY * world.Width + 2;
        short seamBefore = world.Elevation[seamY * world.Width];
        sw.Restart();
        var seamStroke = FlatLocalTerrainBrush.ApplyStroke(world, fromSeam, toSeam, brushIndex: 2, FlatBrushMode.Raise, targetMeters: 0, strengthScale: 0.8f);
        double strokeMs = sw.Elapsed.TotalMilliseconds;
        Check(seamStroke.AnyChanged && world.Elevation[seamY * world.Width] > seamBefore,
            $"Continuous Raise stroke across date line raised seam elevation ({seamBefore} -> {world.Elevation[seamY * world.Width]} m)");
        var smoothStroke = FlatLocalTerrainBrush.ApplyStroke(world, fromSeam, toSeam, brushIndex: 2, FlatBrushMode.Smooth, targetMeters: 0, strengthScale: 0.8f);
        Check(smoothStroke.TouchedTiles > 0, "Smooth stroke across date line completed cleanly");
        Console.WriteLine($"PASS continuous date-line Raise+Smooth stroke: {strokeMs:F2} ms");
    }
}
