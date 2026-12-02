using System;
using Orbis.Flat;
using EmpireCraft.Core;

public static partial class RulesChecks
{
    public static void EeBattleShore()
    {
        checks = 0;
        var world = FlatGenerator.Generate(256, 128, "EE-SHORE-PLACEMENT", TerrainPreset.Continents, default);
        FlatBattleShore sampled = null;
        long surveyTicks = 0;
        for (int direction = 0; direction < 4; direction++)
        {
            int sea = -1, land = -1;
            for (int tile = world.Count / 3; tile < 2 * world.Count / 3 && sea < 0; tile++)
            {
                int neighbor = world.Neighbor(tile, direction);
                if (!EeCityMilitarySystem.IsSeaTile(world, tile) || !EeCityMilitarySystem.IsLandTile(world, neighbor)) continue;
                sea = tile; land = neighbor;
            }
            Check(sea >= 0, $"The seeded terrain contains the requested coastline {direction}");
            foreach (bool seaOnLeft in new[] { true, false })
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                bool fit = FlatBattleShore.TryFit(world, sea, land, seaOnLeft, 2 * Math.PI / world.Width / 62, out var shore);
                surveyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
                Check(fit,
                    $"Fit a tactical shoreline to a real coast, direction {direction}");
                sampled = shore;
                for (int z = -28; z <= 28; z += 4)
                foreach (float x in new[] { -40f, -12f, -2.6f, -.5f, .5f, 2.6f, 12f, 40f })
                {
                    var p = shore.PointAt(x, z);
                    bool wet = !FlatGeographicSurface.IsGroundAt(world, p);
                    Check(wet == (seaOnLeft ? x < 0 : x > 0), $"Real terrain under battlefield ({x},{z}), direction {direction}");
                    shore.FieldAt(p, out double sx, out double sz);
                    Check(Math.Abs(x - sx) < .0001 && Math.Abs(z - sz) < .0001, "Picking inverts the same coastal projection as formations and water");
                }
            }
        }
        long baseline = GC.GetAllocatedBytesForCurrentThread();
        double checksum = 0;
        for (int i = 0; i < 10000; i++)
        {
            var p = sampled.PointAt(i % 32, i % 30);
            sampled.FieldAt(p, out double x, out double z);
            checksum += x + z;
        }
        long queryBytes = GC.GetAllocatedBytesForCurrentThread() - baseline;
        Check(queryBytes == 0 && checksum > 0, "Repeated formation placement and picking allocate zero managed bytes");
        int deep = Array.FindIndex(world.Facts.ShoreDistance, d => d > 4);
        Check(deep >= 0 && !FlatBattleShore.TryFit(world, deep, deep, true, 2*Math.PI/world.Width/62, out _),
            "A wholly wet area cannot invent a shoreline");
        // Both cell centres are navigable. The same continuous shoreline reconstruction used by the renderer
        // passes through dry ground between them, as it can on a thin peninsula.
        bool found = false;
        long passageBytes = -1;
        for (int a = world.Count / 3; a < 2 * world.Count / 3 && !found; a++)
        {
            int b = world.Index(a % world.Width + 1, a / world.Width);
            if (!EeCityMilitarySystem.IsSeaTile(world,a) || !EeCityMilitarySystem.IsSeaTile(world,b)) continue;
            float x = a % world.Width + 1f, y = a / world.Width + .5f;
            if (FlatSurfaceSampling.ShoreDetail(x,y,world.Width,world.Height) > -.008f) continue;
            world.Facts.ShoreDistance[a] = world.Facts.ShoreDistance[b] = .002f;
            var middle = new FlatSeaPoint(x*360/world.Width-180,y*180/world.Height-90);
            Check(FlatGeographicSurface.IsGroundAt(world,middle), "Fixture contains real rendered dry ground between two sea cells");
            Check(!EeCityMilitarySystem.SharesApproach(world,a,b), "Two adjacent marine cells separated by a subcell isthmus cannot blockade across it");
            baseline = GC.GetAllocatedBytesForCurrentThread();
            bool crossesLand = false;
            for (int i = 0; i < 10000; i++) crossesLand |= EeCityMilitarySystem.SharesApproach(world,a,b);
            passageBytes = GC.GetAllocatedBytesForCurrentThread() - baseline;
            Check(!crossesLand && passageBytes == 0, "Repeated blockade lookups reuse the surveyed passage without allocation");
            world.Facts.ShoreDistance[a] = world.Facts.ShoreDistance[b] = .5f;
            world.TerrainRevision++;
            Check(EeCityMilitarySystem.SharesApproach(world,a,b), "A changed coastline invalidates the recorded passage");
            found = true;
        }
        Check(found, "Test seed includes sea terrain for the subcell isthmus");
        Console.WriteLine($"EE terrain-aligned littoral battlefield: {checks} checks passed; 8 surveys {surveyTicks * 1000d / System.Diagnostics.Stopwatch.Frequency:F2} ms; 10,000 forward/inverse pairs {queryBytes} B; 10,000 cached passage queries {passageBytes} B");
    }
}
