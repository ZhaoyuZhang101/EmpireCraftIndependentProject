using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public enum FlatBrushMode : byte
    {
        SetHeight = 0,
        Raise = 1,
        Lower = 2,
        Smooth = 3
    }

    public readonly struct FlatBrushStrokeResult
    {
        public readonly int CenterTile;
        public readonly int ChangedTiles;
        public readonly int TouchedTiles;
        public readonly int MinX;
        public readonly int SpanX;
        public readonly int MinY;
        public readonly int MaxY;
        public bool AnyChanged => ChangedTiles > 0;

        public FlatBrushStrokeResult(int centerTile, int changedTiles, int touchedTiles, int minX, int spanX, int minY, int maxY)
        {
            CenterTile = centerTile;
            ChangedTiles = changedTiles;
            TouchedTiles = touchedTiles;
            MinX = minX;
            SpanX = spanX;
            MinY = minY;
            MaxY = maxY;
        }
    }

    /// <summary>
    /// Real-time bounded local terrain brush &amp; incremental geomorphology/shoreline/biome solver.
    /// Inspired by interactive GPU heightfield + procedural erosion sculpting (runevision sf23W1):
    /// updates only the affected local tile halo so elevation, sub-tile Hermite coastlines,
    /// gully/ridge erosion slopes, bathymetry, snowline, and canopy respond immediately on click/drag
    /// without cloning WorldData or running a full-planet hydrological/climate rebuild.
    /// </summary>
    public static class FlatLocalTerrainBrush
    {
        const float LapseRatePerMeter = 0.0062f; // ~6.2 C / km standard environmental lapse rate above sea level
        const int WaterHalo = 5;
        const int TerrainHalo = 4;
        const int ShoreHalo = 10;
        const int ShoreSeedExtra = 9; // ShoreDistance clamps at 8 tiles; +9 guarantees exact Euclidean distances

        public static short PresetMeters(int heightChoiceIndex)
        {
            if (heightChoiceIndex <= 0) return -2200;
            if (heightChoiceIndex == 1) return -600;
            if (heightChoiceIndex == 2) return -80;
            int band = FMath.Clamp(heightChoiceIndex - 2, 1, 20);
            return HeightBands.Preset(band);
        }

        public static string ModeName(FlatBrushMode mode)
        {
            switch (mode)
            {
                case FlatBrushMode.Raise: return "隆起造山";
                case FlatBrushMode.Lower: return "下切开海";
                case FlatBrushMode.Smooth: return "平滑地貌";
                default: return "定高笔刷";
            }
        }

        public static FlatBrushStrokeResult Apply(
            WorldData world, int centerTile, int brushIndex, FlatBrushMode mode, short targetMeters, float strengthScale = 1f,
            Func<int, bool> preserveSettlement = null)
        {
            return ApplyStroke(world, centerTile, centerTile, brushIndex, mode, targetMeters, strengthScale, preserveSettlement);
        }

        public static FlatBrushStrokeResult ApplyStroke(
            WorldData world, int fromTile, int toTile, int brushIndex, FlatBrushMode mode, short targetMeters, float strengthScale = 1f,
            Func<int, bool> preserveSettlement = null)
        {
            if (world == null || (uint)toTile >= (uint)world.Count)
                return default;
            if ((uint)fromTile >= (uint)world.Count)
                fromTile = toTile;
            strengthScale = FMath.Clamp(strengthScale, 0.05f, 2f);
            targetMeters = (short)FMath.Clamp((int)targetMeters, HeightBands.MinimumBed, HeightBands.MaximumBed);

            int w = world.Width, h = world.Height;
            int x0 = fromTile % w, y0 = fromTile / w;
            int dxTotal = FlatTerrainAnalysis.WrappedDX(toTile % w, x0, w);
            int dyTotal = (toTile / w) - y0;
            int steps = Math.Max(1, Math.Max(Math.Abs(dxTotal), Math.Abs(dyTotal)));

            var originalElevations = new Dictionary<int, short>(64);
            int editMinX = int.MaxValue, editMaxX = int.MinValue;
            int editMinY = int.MaxValue, editMaxY = int.MinValue;

            // Snapshot source elevations for Smooth mode so stroke order within one frame never biases smoothing.
            Dictionary<int, short> smoothSource = mode == FlatBrushMode.Smooth ? new Dictionary<int, short>(128) : null;

            for (int s = 0; s <= steps; s++)
            {
                float t = steps == 0 ? 1f : (float)s / steps;
                int sx = x0 + (int)Math.Round(dxTotal * t);
                int sy = FMath.Clamp(y0 + (int)Math.Round(dyTotal * t), 0, h - 1);
                float stepScale = s == 0 ? strengthScale : strengthScale * 0.72f;
                StampAt(world, sx, sy, brushIndex, mode, targetMeters, stepScale,
                    originalElevations, smoothSource, ref editMinX, ref editMaxX, ref editMinY, ref editMaxY);
            }

            if (preserveSettlement != null) PreserveSettlementHeights(world, originalElevations, preserveSettlement);
            if (originalElevations.Count == 0)
                return new FlatBrushStrokeResult(toTile, 0, 0, toTile % w, 0, toTile / w, toTile / w);

            int editSpanX = Math.Min(w, editMaxX - editMinX + 1);
            int touched = UpdateLocalHalo(world, originalElevations, editMinX, editSpanX, editMinY, editMaxY, preserveSettlement);
            return new FlatBrushStrokeResult(toTile, originalElevations.Count, touched, editMinX, editSpanX, editMinY, editMaxY);
        }

        static void PreserveSettlementHeights(WorldData world, Dictionary<int, short> originals, Func<int, bool> preserveSettlement)
        {
            List<int> restored = null;
            foreach (var pair in originals)
            {
                int tile = pair.Key;
                if (FlatTerrainAnalysis.AreaWater(world.Water[tile])) continue;
                short bed = world.Elevation[tile];
                if (bed > 0 && bed < WorldData.HabitableCeilingMeters && !WouldFreeze(world, tile, pair.Value, bed)) continue;
                if (!preserveSettlement(tile)) continue;
                world.Elevation[tile] = pair.Value;
                (restored ??= new List<int>()).Add(tile);
            }
            if (restored != null) foreach (int tile in restored) originals.Remove(tile);
        }

        static bool WouldFreeze(WorldData world, int tile, short previous, short bed)
        {
            if (bed <= previous || world.Climates[tile] == Koppen.EF) return false;
            float change = -LapseRatePerMeter * (Math.Max(0f, bed) - Math.Max(0f, previous));
            int offset = tile * 12;
            Span<float> temperatures = stackalloc float[12];
            for (int m = 0; m < 12; m++)
            {
                temperatures[m] = FMath.Clamp(world.Temperature[offset + m] + change, -65f, 55f);
                if (temperatures[m] > 0) return false;
            }
            return KoppenClassifier.Classify(temperatures, world.Precipitation.AsSpan(offset, 12)) == Koppen.EF;
        }

        static void StampAt(
            WorldData world, int unwrappedCenterX, int centerY, int brushIndex, FlatBrushMode mode, short targetMeters,
            float strengthScale, Dictionary<int, short> originalElevations, Dictionary<int, short> smoothSource,
            ref int editMinX, ref int editMaxX, ref int editMinY, ref int editMaxY)
        {
            int w = world.Width, h = world.Height;
            brushIndex = FMath.Clamp(brushIndex, 0, 3);

            // Exact 4x4 zone mode for SetHeight when "1 区" (brushIndex == 1) is chosen.
            if (mode == FlatBrushMode.SetHeight && brushIndex == 1)
            {
                int centerTile = world.Index(unwrappedCenterX, centerY);
                int zoneFirst = world.ZoneTile(world.ZoneOf(centerTile), 0);
                int zx0 = zoneFirst % w, zy0 = zoneFirst / w;
                // Align zx0 near unwrappedCenterX so strokes across the date line stay contiguous.
                zx0 = unwrappedCenterX + FlatTerrainAnalysis.WrappedDX(zx0, FMath.Wrap(unwrappedCenterX, w), w);
                for (int oy = 0; oy < 4; oy++)
                {
                    int y = zy0 + oy;
                    if ((uint)y >= (uint)h) continue;
                    for (int ox = 0; ox < 4; ox++)
                    {
                        int ux = zx0 + ox;
                        ApplySingleElevation(world, ux, y, targetMeters, originalElevations, ref editMinX, ref editMaxX, ref editMinY, ref editMaxY);
                    }
                }
                return;
            }

            if (mode == FlatBrushMode.SetHeight)
            {
                int radius = brushIndex == 2 ? 1 : brushIndex == 3 ? 4 : 0;
                for (int dy = -radius; dy <= radius; dy++)
                {
                    int y = centerY + dy;
                    if ((uint)y >= (uint)h) continue;
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        float weight = 1f;
                        if (radius >= 4)
                        {
                            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                            if (dist > 4.45f) continue;
                            if (dist > 2.55f)
                            {
                                float u = FMath.Clamp((dist - 2.55f) / 1.90f, 0f, 1f);
                                weight = 1f - u * u * (3f - 2f * u);
                            }
                        }
                        int ux = unwrappedCenterX + dx;
                        int tile = world.Index(ux, y);
                        short cur = world.Elevation[tile];
                        short next = weight >= 0.999f
                            ? targetMeters
                            : QuantizeBlendedTarget(cur, targetMeters, weight * FMath.Clamp(strengthScale, 0.35f, 1f));
                        ApplySingleElevation(world, ux, y, next, originalElevations, ref editMinX, ref editMaxX, ref editMinY, ref editMaxY);
                    }
                }
                return;
            }

            // Continuous radial falloff for Raise / Lower / Smooth (runevision sf23W1-style C2 bell kernel).
            float outerRadius = brushIndex == 0 ? 1.15f : brushIndex == 1 ? 2.85f : brushIndex == 2 ? 2.35f : 5.15f;
            int ir = (int)Math.Ceiling(outerRadius);
            float peakDelta = (brushIndex == 0 ? 180f : brushIndex == 1 ? 220f : brushIndex == 2 ? 200f : 260f) * strengthScale;

            if (mode == FlatBrushMode.Smooth && smoothSource != null)
            {
                for (int dy = -ir - 1; dy <= ir + 1; dy++)
                {
                    int y = FMath.Clamp(centerY + dy, 0, h - 1);
                    for (int dx = -ir - 1; dx <= ir + 1; dx++)
                    {
                        int t = world.Index(unwrappedCenterX + dx, y);
                        if (!smoothSource.ContainsKey(t))
                            smoothSource[t] = world.Elevation[t];
                    }
                }
            }

            for (int dy = -ir; dy <= ir; dy++)
            {
                int y = centerY + dy;
                if ((uint)y >= (uint)h) continue;
                for (int dx = -ir; dx <= ir; dx++)
                {
                    float r2 = dx * dx + dy * dy;
                    if (r2 >= outerRadius * outerRadius) continue;
                    float u = r2 / (outerRadius * outerRadius);
                    float falloff = (1f - u) * (1f - u); // Smooth C2 quartic radial bell
                    int ux = unwrappedCenterX + dx;
                    int tile = world.Index(ux, y);
                    short cur = world.Elevation[tile];
                    short next = cur;

                    if (mode == FlatBrushMode.Raise)
                    {
                        int delta = Math.Max(12, (int)Math.Round(peakDelta * falloff));
                        int raw = FMath.Clamp(cur + delta, HeightBands.MinimumBed, HeightBands.MaximumBed);
                        if (cur <= 0 && raw > -18 && raw < 24 && falloff > 0.25f) raw = 28; // Clean shoreline emergence
                        next = (short)raw;
                    }
                    else if (mode == FlatBrushMode.Lower)
                    {
                        int delta = Math.Max(12, (int)Math.Round(peakDelta * falloff));
                        int raw = FMath.Clamp(cur - delta, HeightBands.MinimumBed, HeightBands.MaximumBed);
                        if (cur > 0 && raw <= 14 && raw > -28 && falloff > 0.25f) raw = -32; // Clean coastal channel cut
                        next = (short)raw;
                    }
                    else if (mode == FlatBrushMode.Smooth)
                    {
                        float sum = 0f, wSum = 0f;
                        for (int sy = -1; sy <= 1; sy++)
                        {
                            int ny = FMath.Clamp(y + sy, 0, h - 1);
                            float wy = sy == 0 ? 2f : 1f;
                            for (int sx = -1; sx <= 1; sx++)
                            {
                                float wx = (sx == 0 ? 2f : 1f) * wy;
                                int nt = world.Index(ux + sx, ny);
                                short sample = smoothSource != null && smoothSource.TryGetValue(nt, out short sv) ? sv : world.Elevation[nt];
                                sum += sample * wx;
                                wSum += wx;
                            }
                        }
                        float avg = sum / wSum;
                        float blend = FMath.Clamp(0.58f * falloff * strengthScale, 0f, 0.85f);
                        next = (short)FMath.Clamp((int)Math.Round(FMath.Lerp(cur, avg, blend)), HeightBands.MinimumBed, HeightBands.MaximumBed);
                    }

                    ApplySingleElevation(world, ux, y, next, originalElevations, ref editMinX, ref editMaxX, ref editMinY, ref editMaxY);
                }
            }
        }

        static short QuantizeBlendedTarget(short cur, short target, float weight)
        {
            float blended = FMath.Lerp(cur, target, FMath.Clamp(weight, 0f, 1f));
            int rounded = (int)Math.Round(blended);
            if (target > 0 && cur <= 0 && weight >= 0.5f && rounded <= 0) rounded = Math.Min((int)target, 24);
            else if (target <= 0 && cur > 0 && weight >= 0.5f && rounded > 0) rounded = Math.Max((int)target, -24);
            return (short)FMath.Clamp(rounded, HeightBands.MinimumBed, HeightBands.MaximumBed);
        }

        static void ApplySingleElevation(
            WorldData world, int unwrappedX, int y, short nextElevation,
            Dictionary<int, short> originalElevations,
            ref int editMinX, ref int editMaxX, ref int editMinY, ref int editMaxY)
        {
            int tile = world.Index(unwrappedX, y);
            short prev = world.Elevation[tile];
            if (prev == nextElevation) return;
            if (originalElevations.Count == 0)
            {
                // Fail before the first terrain write if the province history cannot
                // support further splits. A matching-height/no-op stroke stays harmless.
                world.NaturalProvinces?.EnsureEditable();
                if (world.Facts == null) FlatTerrainAnalysis.Build(world, CancellationToken.None, true);
            }
            if (!originalElevations.TryGetValue(tile, out short original))
                originalElevations[tile] = prev;
            else if (nextElevation == original)
                originalElevations.Remove(tile);
            world.Elevation[tile] = nextElevation;
            if (unwrappedX < editMinX) editMinX = unwrappedX;
            if (unwrappedX > editMaxX) editMaxX = unwrappedX;
            if (y < editMinY) editMinY = y;
            if (y > editMaxY) editMaxY = y;
        }

        static int UpdateLocalHalo(
            WorldData world, Dictionary<int, short> originalElevations,
            int editMinX, int editSpanX, int editMinY, int editMaxY, Func<int, bool> preserveSettlement)
        {
            int w = world.Width, h = world.Height;
            var f = world.Facts;
            var changedTerrain = new HashSet<int>(originalElevations.Keys);

            // 1. Lapse-rate climatology & Koppen update on tiles whose elevation changed.
            foreach (var kv in originalElevations)
            {
                int i = kv.Key;
                short oldElev = kv.Value;
                short newElev = world.Elevation[i];
                float deltaAboveSea = Math.Max(0f, (float)newElev) - Math.Max(0f, (float)oldElev);
                if (Math.Abs(deltaAboveSea) > 0.5f)
                {
                    float dTemp = -LapseRatePerMeter * deltaAboveSea;
                    int base12 = i * 12;
                    for (int m = 0; m < 12; m++)
                    {
                        float tm = world.Temperature[base12 + m] + dTemp;
                        world.Temperature[base12 + m] = FMath.Clamp(FMath.Finite(tm) ? tm : 12f, -65f, 55f);
                        if (!FMath.Finite(world.Precipitation[base12 + m]) || world.Precipitation[base12 + m] < 0f)
                            world.Precipitation[base12 + m] = 0f;
                    }
                    world.Climates[i] = KoppenClassifier.Classify(world.Temperature, world.Precipitation, base12);
                }
            }

            // 2. Local water classification & ocean/lake connectivity in (editBox + WaterHalo).
            UpdateLocalWater(world, originalElevations, changedTerrain, editMinX, editSpanX, editMinY, editMaxY, preserveSettlement);

            // 3. Exact local Euclidean ShoreDistance + 2-pass SmoothShore + sub-tile crossing in (editBox + ShoreHalo).
            UpdateLocalShoreDistance(world, f, editMinX, editSpanX, editMinY, editMaxY);

            // 4. Local geomorphology (Relief, Gradient, Hand), soil moisture bucket, Biome, Canopy, Trees & Seasons.
            UpdateLocalTerrainFacts(world, f, editMinX, editSpanX, editMinY, editMaxY);
            world.NaturalProvinces?.UpdateLocal(world, changedTerrain, preserveSettlement);

            // 5. Mark dirty chunks across the shore halo & bump LocalTerrainRevision.
            int touchMinX = editMinX - ShoreHalo;
            int touchSpanX = Math.Min(w, editSpanX + ShoreHalo * 2);
            int touchMinY = Math.Max(0, editMinY - ShoreHalo);
            int touchMaxY = Math.Min(h - 1, editMaxY + ShoreHalo);
            int touched = 0;
            for (int y = touchMinY; y <= touchMaxY; y++)
            {
                int row = y * w;
                for (int ox = 0; ox < touchSpanX; ox++)
                {
                    int tile = row + FMath.Wrap(touchMinX + ox, w);
                    world.Touch(tile);
                    touched++;
                }
            }
            world.MarkLocalTerrainEdited();
            return touched;
        }

        static void UpdateLocalWater(
            WorldData world, Dictionary<int, short> originalElevations, HashSet<int> changedTerrain,
            int editMinX, int editSpanX, int editMinY, int editMaxY, Func<int, bool> preserveSettlement)
        {
            int w = world.Width, h = world.Height;
            int wx0 = editMinX - WaterHalo;
            int wSpan = Math.Min(w, editSpanX + WaterHalo * 2);
            int wy0 = Math.Max(0, editMinY - WaterHalo);
            int wy1 = Math.Min(h - 1, editMaxY + WaterHalo);
            int wh = wy1 - wy0 + 1;
            HashSet<int> drySettlements = null;

            void SetWater(int tile, WaterKind water, short level)
            {
                if (world.Water[tile] == water && world.WaterLevel[tile] == level) return;
                world.Water[tile] = water;
                world.WaterLevel[tile] = level;
                changedTerrain.Add(tile);
            }

            // Step 2a: Update emerged land (> 0 m) and preserve existing lake/river heads where valid.
            for (int ly = 0; ly < wh; ly++)
            {
                int y = wy0 + ly;
                for (int lx = 0; lx < wSpan; lx++)
                {
                    int i = y * w + FMath.Wrap(wx0 + lx, w);
                    bool edited = originalElevations.ContainsKey(i);
                    short elev = world.Elevation[i];
                    if (elev > 0)
                    {
                        var wk = world.Water[i];
                        if (FlatTerrainAnalysis.Ocean(wk))
                        {
                            SetWater(i, WaterKind.Land, elev);
                            ClearChannelFacts(world.Facts, i);
                        }
                        else if (wk == WaterKind.Lake)
                        {
                            if (world.WaterReference != null && world.WaterReference.MatchesOriginalBed(i, elev))
                            {
                                short stage = world.WaterReference.At(i);
                                if (stage >= elev) { SetWater(i, wk, stage); continue; }
                            }
                            if (elev >= world.WaterLevel[i])
                            {
                                SetWater(i, WaterKind.Land, elev);
                                ClearChannelFacts(world.Facts, i);
                            }
                        }
                        else if (edited)
                        {
                            SetWater(i, wk, elev);
                        }
                    }
                    else if (preserveSettlement != null && !FlatTerrainAnalysis.AreaWater(world.Water[i]) && preserveSettlement(i))
                    {
                        // A below-sea-level settlement keeps its existing dry surface
                        // and cannot relay a flood from a breached neighbouring sea wall.
                        (drySettlements ??= new HashSet<int>()).Add(i);
                    }
                    else if (edited)
                    {
                        ClearChannelFacts(world.Facts, i);
                    }
                }
            }

            // Step 2b: Local Ocean connectivity BFS across cells with Elevation <= 0.
            var oceanConnected = new bool[wSpan * wh];
            var queue = new Queue<(int lx, int ly)>(wSpan * wh);

            for (int ly = 0; ly < wh; ly++)
            {
                int y = wy0 + ly;
                for (int lx = 0; lx < wSpan; lx++)
                {
                    int ux = wx0 + lx;
                    int i = y * w + FMath.Wrap(ux, w);
                    if (world.Elevation[i] > 0 || drySettlements?.Contains(i) == true) continue;

                    bool border = lx == 0 || lx == wSpan - 1 || ly == 0 || ly == wh - 1;
                    bool seedOcean = (!originalElevations.ContainsKey(i) && FlatTerrainAnalysis.Ocean(world.Water[i])) ||
                                     (border && HasAdjacentGlobalOcean(world, i));
                    if (seedOcean)
                    {
                        oceanConnected[ly * wSpan + lx] = true;
                        queue.Enqueue((lx, ly));
                    }
                }
            }

            while (queue.Count > 0)
            {
                var (cx, cy) = queue.Dequeue();
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cx + (dir == 0 ? -1 : dir == 1 ? 1 : 0);
                    int ny = cy + (dir == 2 ? -1 : dir == 3 ? 1 : 0);
                    if (wSpan == w) nx = FMath.Wrap(nx, wSpan);
                    if ((uint)nx >= (uint)wSpan || (uint)ny >= (uint)wh) continue;
                    int idx = ny * wSpan + nx;
                    if (oceanConnected[idx]) continue;
                    int tile = (wy0 + ny) * w + FMath.Wrap(wx0 + nx, w);
                    if (world.Elevation[tile] <= 0 && drySettlements?.Contains(tile) != true)
                    {
                        oceanConnected[idx] = true;
                        queue.Enqueue((nx, ny));
                    }
                }
            }

            for (int ly = 0; ly < wh; ly++)
            {
                int y = wy0 + ly;
                for (int lx = 0; lx < wSpan; lx++)
                {
                    int i = y * w + FMath.Wrap(wx0 + lx, w);
                    short elev = world.Elevation[i];
                    if (elev > 0 || drySettlements?.Contains(i) == true) continue;

                    if (oceanConnected[ly * wSpan + lx])
                    {
                        SetWater(i, HeightBands.Ocean(elev), 0);
                        world.CoastDistance[i] = 0;
                        ClearChannelFacts(world.Facts, i);
                    }
                    else if (originalElevations.ContainsKey(i) || FlatTerrainAnalysis.Ocean(world.Water[i]))
                    {
                        // Landlocked depression below 0 m: join adjacent lake level if present, otherwise pool to 0 m lake.
                        short lakeLevel = 0;
                        for (int d = 0; d < 4; d++)
                        {
                            int n = world.SphereNeighbor(i, d);
                            if (n >= 0 && world.Water[n] == WaterKind.Lake && world.WaterLevel[n] > elev)
                                lakeLevel = Math.Max(lakeLevel, world.WaterLevel[n]);
                        }
                        SetWater(i, WaterKind.Lake, lakeLevel);
                    }
                }
            }

            // Local cuts cannot keep an uphill receiver. Detaching those edges preserves
            // the global drainage order until the user requests a full basin solve.
            RepairDrainageEdges(world, changedTerrain);

            // Step 2c: Reconcile structures/population on all changed cells, including the flooded halo.
            int distHalo = TerrainHalo + 4;
            int dx0 = editMinX - distHalo;
            int dSpan = Math.Min(w, editSpanX + distHalo * 2);
            int dy0 = Math.Max(0, editMinY - distHalo);
            int dy1 = Math.Min(h - 1, editMaxY + distHalo);
            UpdateLocalDistances(world, dx0, dSpan, dy0, dy1);

            foreach (int i in changedTerrain)
            {
                if (world.Buildings[i] == Structure.Bridge &&
                    ((world.Water[i] != WaterKind.River && world.Water[i] != WaterKind.Lake) || world.WaterLevel[i] - world.Elevation[i] > 100))
                {
                    world.Buildings[i] = Structure.None;
                }
                if (!world.Habitable(i))
                {
                    if (world.Owner[i] >= 0 && world.Owner[i] < world.Nations.Count)
                    {
                        var nation = world.Nations[world.Owner[i]];
                        nation.Refuges += world.Population[i];
                        if (nation.Capital == i) nation.Capital = -1;
                    }
                    world.Population[i] = 0;
                    if (world.Buildings[i] != Structure.Bridge)
                        world.Buildings[i] = Structure.None;
                }
            }
        }

        static void RepairDrainageEdges(WorldData world, HashSet<int> changedTerrain)
        {
            var cut = new List<int>();
            void CheckReceiver(int source)
            {
                int receiver = world.Downstream[source];
                if (receiver < 0) return;
                if (world.WaterLevel[receiver] <= world.WaterLevel[source] && !FlatTerrainAnalysis.Ocean(world.Water[source])) return;
                world.Downstream[source] = -1;
                cut.Add(source);
            }

            foreach (int tile in changedTerrain)
            {
                CheckReceiver(tile);
                int x = tile % world.Width, y = tile / world.Width;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int source = world.Index(x + dx, y + dy);
                    if (source >= 0 && world.Downstream[source] == tile) CheckReceiver(source);
                }
                if (y == 0 || y == world.Height - 1)
                {
                    int source = world.Index(x + world.Width / 2, y);
                    if (world.Downstream[source] == tile) CheckReceiver(source);
                }
            }
            changedTerrain.UnionWith(cut);
        }

        static bool HasAdjacentGlobalOcean(WorldData world, int tile)
        {
            for (int d = 0; d < 4; d++)
            {
                int n = world.SphereNeighbor(tile, d);
                if (n >= 0 && FlatTerrainAnalysis.Ocean(world.Water[n]))
                    return true;
            }
            return false;
        }

        static void ClearChannelFacts(FlatTerrainFacts f, int i)
        {
            if (f == null) return;
            f.HalfWidth[i] = 0f;
            f.FlowX[i] = 0f;
            f.FlowY[i] = 0f;
            f.Meander[i] = 0f;
            f.Connections[i] = 0;
            f.Sediment[i] = 0f;
        }

        static void UpdateLocalDistances(WorldData world, int x0, int spanX, int y0, int y1)
        {
            int w = world.Width, rows = y1 - y0 + 1;
            var f = world.Facts;
            var coastQ = new Queue<(int x, int y)>(spanX * rows);
            var freshQ = new Queue<(int x, int y)>(spanX * rows);
            var coastBuf = new ushort[spanX * rows];
            var freshBuf = new ushort[spanX * rows];

            for (int ly = 0; ly < rows; ly++)
            {
                int y = y0 + ly;
                for (int lx = 0; lx < spanX; lx++)
                {
                    int i = y * w + FMath.Wrap(x0 + lx, w);
                    int idx = ly * spanX + lx;
                    bool border = lx == 0 || lx == spanX - 1 || (ly == 0 && y0 > 0) || (ly == rows - 1 && y1 < world.Height - 1);
                    if (FlatTerrainAnalysis.Ocean(world.Water[i]))
                    {
                        coastBuf[idx] = 0;
                        coastQ.Enqueue((lx, ly));
                    }
                    else if (border && world.CoastDistance[i] < ushort.MaxValue)
                    {
                        coastBuf[idx] = world.CoastDistance[i];
                        coastQ.Enqueue((lx, ly));
                    }
                    else coastBuf[idx] = ushort.MaxValue;

                    if (world.Water[i] == WaterKind.River || world.Water[i] == WaterKind.Lake)
                    {
                        freshBuf[idx] = 0;
                        freshQ.Enqueue((lx, ly));
                    }
                    else if (border && f.FreshDistance[i] < ushort.MaxValue)
                    {
                        freshBuf[idx] = f.FreshDistance[i];
                        freshQ.Enqueue((lx, ly));
                    }
                    else freshBuf[idx] = ushort.MaxValue;
                }
            }

            RelaxGridDistance(coastBuf, coastQ, spanX, rows, spanX == w);
            RelaxGridDistance(freshBuf, freshQ, spanX, rows, spanX == w);

            for (int ly = 1; ly < rows - 1 || (rows <= 2 && ly < rows); ly++)
            {
                int y = y0 + ly;
                for (int lx = 0; lx < spanX; lx++)
                {
                    if (spanX < w && (lx == 0 || lx == spanX - 1)) continue;
                    int i = y * w + FMath.Wrap(x0 + lx, w);
                    int idx = ly * spanX + lx;
                    world.CoastDistance[i] = coastBuf[idx];
                    f.FreshDistance[i] = freshBuf[idx];
                }
            }
        }

        static void RelaxGridDistance(ushort[] dist, Queue<(int x, int y)> q, int spanX, int rows, bool wrapX)
        {
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue();
                int nextVal = Math.Min(65534, dist[y * spanX + x] + 1);
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0);
                    int ny = y + (d == 2 ? -1 : d == 3 ? 1 : 0);
                    if (wrapX) nx = FMath.Wrap(nx, spanX);
                    if ((uint)nx >= (uint)spanX || (uint)ny >= (uint)rows) continue;
                    int nIdx = ny * spanX + nx;
                    if (dist[nIdx] > nextVal)
                    {
                        dist[nIdx] = (ushort)nextVal;
                        q.Enqueue((nx, ny));
                    }
                }
            }
        }

        static void UpdateLocalShoreDistance(WorldData world, FlatTerrainFacts facts, int editMinX, int editSpanX, int editMinY, int editMaxY)
        {
            int w = world.Width, h = world.Height;
            int seedRadiusY = ShoreHalo + ShoreSeedExtra + 2; // 10 + 9 + 2 = 21 rows
            int sy0 = Math.Max(0, editMinY - seedRadiusY);
            int sy1 = Math.Min(h - 1, editMaxY + seedRadiusY);
            int sRows = sy1 - sy0 + 1;
            float minCosLat = Math.Min(
                FlatSurfaceSampling.RowLongitudeScale(sy0, h),
                FlatSurfaceSampling.RowLongitudeScale(sy1, h));
            int seedRadiusX = Math.Min(w / 2, (int)Math.Ceiling((ShoreHalo + ShoreSeedExtra) / minCosLat) + 18);
            int sx0 = editMinX - seedRadiusX;
            int sSpan = Math.Min(w, editSpanX + seedRadiusX * 2);
            bool periodicX = sSpan == w;

            var wet = new bool[sSpan * sRows];
            for (int ly = 0; ly < sRows; ly++)
            {
                int row = (sy0 + ly) * w;
                for (int lx = 0; lx < sSpan; lx++)
                    wet[ly * sSpan + lx] = FlatTerrainAnalysis.AreaWater(world.Water[row + FMath.Wrap(sx0 + lx, w)]);
            }

            float[] toWet = LocalMetricDistanceSquared(wet, true, sSpan, sRows, sy0, h, periodicX);
            float[] toDry = LocalMetricDistanceSquared(wet, false, sSpan, sRows, sy0, h, periodicX);

            var raw = new float[sSpan * sRows];
            for (int ly = 0; ly < sRows; ly++)
            {
                float halfStep = 0.5f * (float)Math.Sqrt(FlatSurfaceSampling.RowLongitudeScale(sy0 + ly, h));
                int row = ly * sSpan;
                for (int lx = 0; lx < sSpan; lx++)
                {
                    int i = row + lx;
                    raw[i] = wet[i]
                        ? Math.Min(8f, (float)Math.Sqrt(toDry[i]) - halfStep)
                        : -Math.Min(8f, (float)Math.Sqrt(toWet[i]) - halfStep);
                }
            }

            var horiz = new float[raw.Length];
            var cur = new float[raw.Length];
            var kernel = new float[33];
            for (int ly = 0; ly < sRows; ly++)
            {
                float cosLat = FlatSurfaceSampling.RowLongitudeScale(sy0 + ly, h);
                FlatSurfaceSampling.HorizontalShoreKernel(cosLat, kernel, out int radius);
                int row = ly * sSpan;
                for (int lx = 0; lx < sSpan; lx++)
                {
                    float acc = 0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int nx = periodicX ? FMath.Wrap(lx + k, sSpan) : FMath.Clamp(lx + k, 0, sSpan - 1);
                        acc += raw[row + nx] * kernel[k + radius];
                    }
                    horiz[row + lx] = acc;
                }
            }
            for (int ly = 0; ly < sRows; ly++)
            {
                float minMag = FlatSurfaceSampling.SmoothShoreFloor(FlatSurfaceSampling.RowLongitudeScale(sy0 + ly, h));
                int y0 = FMath.Clamp(ly - 2, 0, sRows - 1) * sSpan;
                int y1 = FMath.Clamp(ly - 1, 0, sRows - 1) * sSpan;
                int y2 = ly * sSpan;
                int y3 = FMath.Clamp(ly + 1, 0, sRows - 1) * sSpan;
                int y4 = FMath.Clamp(ly + 2, 0, sRows - 1) * sSpan;
                for (int lx = 0; lx < sSpan; lx++)
                {
                    float v = (horiz[y0 + lx] + 4f * horiz[y1 + lx] + 6f * horiz[y2 + lx] + 4f * horiz[y3 + lx] + horiz[y4 + lx]) * (1f / 16f);
                    int i = y2 + lx;
                    cur[i] = wet[i] ? Math.Max(minMag, v) : Math.Min(-minMag, v);
                }
            }

            // Write out the exact inner (editBox + ShoreHalo) region and apply metric sub-tile bank crossing.
            int writeMinY = Math.Max(0, editMinY - ShoreHalo);
            int writeMaxY = Math.Min(h - 1, editMaxY + ShoreHalo);
            float writeMinCos = Math.Min(
                FlatSurfaceSampling.RowLongitudeScale(writeMinY, h),
                FlatSurfaceSampling.RowLongitudeScale(writeMaxY, h));
            int writeHaloX = Math.Min(w / 2, (int)Math.Ceiling(ShoreHalo / writeMinCos) + 16);
            int writeMinX = editMinX - writeHaloX;
            int writeSpanX = Math.Min(w, editSpanX + writeHaloX * 2);

            for (int y = writeMinY; y <= writeMaxY; y++)
            {
                int ly = y - sy0;
                float cosLat = FlatSurfaceSampling.RowLongitudeScale(y, h);
                float polarBlend = FlatSurfaceSampling.PolarBoundaryBlend(cosLat);
                for (int ox = 0; ox < writeSpanX; ox++)
                {
                    int ux = writeMinX + ox;
                    int lx = periodicX ? FMath.Wrap(ux - sx0, sSpan) : (ux - sx0);
                    if ((uint)lx >= (uint)sSpan) continue;
                    int tile = y * w + FMath.Wrap(ux, w);
                    bool tileWet = wet[ly * sSpan + lx];
                    float shore = cur[ly * sSpan + lx];

                    float edge = 1f;
                    bool boundary = false;
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int next = world.Neighbor(tile, dir);
                        if (next < 0) continue;
                        bool nextWet = FlatTerrainAnalysis.AreaWater(world.Water[next]);
                        if (nextWet == tileWet) continue;
                        int water = tileWet ? tile : next, land = tileWet ? next : tile;
                        float depth = Math.Max(0.25f, world.WaterLevel[water] - world.Elevation[water]);
                        float bank = Math.Max(1f, world.Elevation[land] - world.WaterLevel[water]);
                        float crossing = FMath.Clamp(depth / (depth + bank), 0.10f, 0.90f);
                        float stepScale = dir < 2 ? cosLat : 1f;
                        edge = Math.Min(edge, (tileWet ? crossing : 1f - crossing) * stepScale);
                        boundary = true;
                    }
                    if (boundary)
                    {
                        float mag = Math.Max(FlatSurfaceSampling.BoundaryShoreFloor(cosLat), FMath.Lerp(edge, Math.Abs(shore), polarBlend));
                        facts.ShoreDistance[tile] = tileWet ? mag : -mag;
                    }
                    else
                    {
                        facts.ShoreDistance[tile] = shore;
                    }
                }
            }
        }

        static float[] LocalMetricDistanceSquared(bool[] wet, bool targetWet, int width, int height, int globalY0, int worldHeight, bool periodicX)
        {
            var vertical = new float[width * height];
            var result = new float[width * height];
            var colIn = new double[height];
            var colOut = new double[height];
            var colSites = new int[height];
            var colBreaks = new double[height + 1];

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                    colIn[y] = (wet[y * width + x] == targetWet) ? 0.0 : 1e12;
                Transform1D(colIn, colOut, height, colSites, colBreaks);
                for (int y = 0; y < height; y++)
                    vertical[y * width + x] = (float)colOut[y];
            }

            int rowLen = periodicX ? width * 3 : width;
            var rowIn = new double[rowLen];
            var rowOut = new double[rowLen];
            var rowSites = new int[rowLen];
            var rowBreaks = new double[rowLen + 1];

            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                double s = FlatSurfaceSampling.RowLongitudeScale(globalY0 + y, worldHeight);
                for (int x = 0; x < rowLen; x++)
                    rowIn[x] = vertical[row + (periodicX ? x % width : x)];
                FlatSurfaceSampling.Transform1DScaled(rowIn, rowOut, rowLen, rowSites, rowBreaks, s * s);
                int offset = periodicX ? width : 0;
                for (int x = 0; x < width; x++)
                    result[row + x] = (float)rowOut[x + offset];
            }
            return result;
        }

        static void Transform1D(double[] source, double[] target, int count, int[] sites, double[] breaks)
        {
            int k = 0;
            sites[0] = 0;
            breaks[0] = double.NegativeInfinity;
            breaks[1] = double.PositiveInfinity;
            for (int q = 1; q < count; q++)
            {
                double intersection;
                while (true)
                {
                    int p = sites[k];
                    intersection = ((source[q] + (double)q * q) - (source[p] + (double)p * p)) / (2.0 * (q - p));
                    if (intersection > breaks[k] || k == 0) break;
                    k--;
                }
                k++;
                sites[k] = q;
                breaks[k] = intersection;
                breaks[k + 1] = double.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < count; q++)
            {
                while (breaks[k + 1] < q) k++;
                double delta = q - sites[k];
                target[q] = delta * delta + source[sites[k]];
            }
        }

        static void UpdateLocalTerrainFacts(WorldData w, FlatTerrainFacts f, int editMinX, int editSpanX, int editMinY, int editMaxY)
        {
            int width = w.Width, height = w.Height;
            int tx0 = editMinX - TerrainHalo;
            int tSpan = Math.Min(width, editSpanX + TerrainHalo * 2);
            int ty0 = Math.Max(0, editMinY - TerrainHalo);
            int ty1 = Math.Min(height - 1, editMaxY + TerrainHalo);

            double southBed = 0, northBed = 0;
            for (int x = 0; x < width; x++)
            {
                southBed += w.Elevation[x];
                northBed += w.Elevation[w.Count - width + x];
            }
            southBed /= width;
            northBed /= width;

            float cellKm = 40030f / width;
            uint treeSeed = FMath.Seed(w.Seed) ^ 0x5d2a9b71u;

            for (int y = ty0; y <= ty1; y++)
            {
                var footprint = new FlatTerrainFootprint(w, y, southBed, northBed);
                float v = (y + 0.5f) / height;
                for (int ox = 0; ox < tSpan; ox++)
                {
                    int x = FMath.Wrap(tx0 + ox, width);
                    int i = y * width + x;

                    footprint.Measure(w.Elevation, x, w.Elevation[i], out f.Relief[i], out float gradient, out float landRelief, out float uphill);
                    f.Gradient[i] = gradient;

                    // Local HAND estimate: height above own water surface or lowest nearby water surface / receiver.
                    float localHand = FlatTerrainAnalysis.AreaWater(w.Water[i]) ? 0f : Math.Max(0f, f.Hand[i]);
                    int ds = w.Downstream[i];
                    if (!FlatTerrainAnalysis.AreaWater(w.Water[i]))
                    {
                        float minWaterHead = float.PositiveInfinity;
                        if (ds >= 0) minWaterHead = Math.Min(minWaterHead, w.WaterLevel[ds]);
                        for (int oy = -3; oy <= 3; oy++)
                        {
                            for (int rx = -3; rx <= 3; rx++)
                            {
                                int n = w.Index(x + rx, y + oy);
                                if (n >= 0 && w.Water[n] != WaterKind.Land)
                                    minWaterHead = Math.Min(minWaterHead, w.WaterLevel[n]);
                            }
                        }
                        localHand = float.IsInfinity(minWaterHead) ? Math.Max(40f, w.Elevation[i] * 0.35f) : Math.Max(0f, w.Elevation[i] - minWaterHead);
                    }
                    f.Hand[i] = localHand;

                    float rain = 0f, temp = 0f, coldest = 1000f, warmest = -1000f, minRain = float.MaxValue;
                    for (int m = 0; m < 12; m++)
                    {
                        float monthly = w.Temperature[i * 12 + m];
                        float monthlyRain = w.Precipitation[i * 12 + m];
                        rain += monthlyRain;
                        temp += monthly / 12f;
                        coldest = Math.Min(coldest, monthly);
                        warmest = Math.Max(warmest, monthly);
                        minRain = Math.Min(minRain, monthlyRain);
                    }
                    f.AnnualRain[i] = rain;
                    f.MeanTemperature[i] = temp;
                    float biotemp = f.Biotemperature[i] = GlebaEcologySupplement.ComputeBiotemperature(w.Temperature, i * 12, clampAbove30: true);
                    bool area = FlatTerrainAnalysis.AreaWater(w.Water[i]);
                    f.GroundedIceMeters[i] = area
                        ? GlebaEcologySupplement.ComputeSeaIceMeters(true, temp)
                        : GlebaEcologySupplement.ComputeGroundedIceMeters(true, w.Elevation[i], warmest, rain / 12f);
                    var glebaFlora = GlebaEcologySupplement.EvaluateFlora(!area, area ? 0f : f.GroundedIceMeters[i], w.Elevation[i], Math.Abs(w.Latitude(i)), biotemp, rain, minRain, coldest);
                    bool freshwater = !FlatTerrainAnalysis.Ocean(w.Water[i]);

                    float storage = 75f, mean = 0f, growingSoil = 0f, growingWeight = 0f;
                    int saturated = 0;
                    var air = w.Climates[i] == Koppen.Aw && !area ? w.Moisture : null;
                    float u = (x + 0.5f) / width, dryStress = 0f;
                    float riparian = 0f, waterHand = f.Hand[i];

                    float rowCos = Math.Max(0.15f, (float)Math.Cos((v - 0.5) * Math.PI));
                    int rxLimit = Math.Min(10, (int)Math.Ceiling(2f / rowCos));
                    for (int oy = -2; oy <= 2; oy++)
                    {
                        for (int rx = -rxLimit; rx <= rxLimit; rx++)
                        {
                            float mx = rx * rowCos;
                            float d2 = mx * mx + oy * oy;
                            if (d2 > 8.1f) continue;
                            int n = w.Index(x + rx, y + oy);
                            if (n < 0 || (w.Water[n] != WaterKind.River && w.Water[n] != WaterKind.Lake)) continue;
                            float above = Math.Max(0f, w.Elevation[i] - w.WaterLevel[n]);
                            float supply = w.Water[n] == WaterKind.Lake ? 0.85f : 0.4f + 0.6f * w.Runoff[n] / (w.Runoff[n] + 30f);
                            float influence = supply * (float)Math.Exp(-Math.Sqrt(d2) * 0.55 - above / 65f);
                            riparian = Math.Max(riparian, influence);
                            waterHand = Math.Min(waterHand, above);
                        }
                    }

                    for (int m = 0; m < 36; m++)
                    {
                        float pet = Math.Max(0f, w.Temperature[i * 12 + m % 12] + 5f) * 3f;
                        storage = FMath.Clamp(storage + w.Precipitation[i * 12 + m % 12] + riparian * 170f - pet, 0f, 150f);
                        storage = Math.Max(storage, riparian * 150f);
                        if (m >= 24)
                        {
                            mean += storage / 1800f;
                            if (storage >= 120f) saturated++;
                            float monthly = w.Temperature[i * 12 + m % 12];
                            if (air != null && storage < 150f)
                                dryStress += FlatEcology.TropicalDryStress(monthly, storage / 150f, air.Sample(air.Humidity, u, v, m % 12));
                            float warmth = Math.Max(0f, monthly - 5f);
                            growingSoil += storage / 150f * warmth;
                            growingWeight += warmth;
                            if (f.VegetationSeasons != null)
                                f.VegetationSeasons[FlatEcology.SeasonOffset(w, i, m % 12) + 3] = (byte)(storage / 150f * 255f + 0.5f);
                        }
                    }

                    f.Wetness[i] = mean;
                    f.SaturatedMonths[i] = (byte)saturated;
                    bool isWetland = !area && riparian > 0.18f && saturated >= 8 && gradient <= 100f && waterHand <= 100f && temp > -2f;
                    f.GlebaBiomes[i] = GlebaEcologySupplement.ClassifyGlebaBiome(
                        area, w.Water[i] == WaterKind.Lake, freshwater, f.GroundedIceMeters[i], w.Elevation[i],
                        coldest, warmest, temp, w.Climates[i], in glebaFlora, isWetland);
                    f.Forms[i] = FlatTerrainAnalysis.ClassifyForm(
                        w.Elevation[i], f.Relief[i], gradient, f.Hand[i], f.FreshDistance[i] <= 1, area,
                        w.WaterLevel[i] > w.Elevation[i]);

                    bool sheltered = air != null && landRelief >= 20f * cellKm && uphill >= 2.5f * cellKm;
                    Biome biome = FlatTerrainAnalysis.ClassifyBiome(
                        w.Climates[i], w.Elevation[i], temp, rain, (byte)saturated,
                        gradient, waterHand, riparian > 0.18f, area, warmest);
                    if (isWetland) biome = Biome.Wetland;
                    else if (sheltered && w.Climates[i] == Koppen.Aw && FlatEcology.TropicalWoodland(temp, rain, saturated, dryStress, true))
                        biome = Biome.Woodland;

                    w.Biomes[i] = biome;
                    float bonus = f.FreshDistance[i] <= 1 && f.Hand[i] <= 100f ? 0.15f : 0f;
                    w.Fertility[i] = area ? 0f : FMath.Clamp(
                        (1f - Math.Abs(temp - 19f) / 42f) * FMath.Clamp(rain / 1100f, 0f, 1f) *
                        (1f - Math.Max(0f, w.Elevation[i] - 600f) / 4200f) + bonus, 0.01f, 1f);

                    GroundMaterial mat = GroundMaterial.Soil;
                    if (biome == Biome.Snow) mat = GroundMaterial.Snow;
                    else if (gradient >= 500f || biome == Biome.Alpine) mat = GroundMaterial.Rock;
                    else if (f.FreshDistance[i] <= 1 && f.Hand[i] <= 100f) mat = gradient <= 100f && mean > 0.65f ? GroundMaterial.Silt : GroundMaterial.Gravel;
                    else if (w.CoastDistance[i] == 1 && w.Elevation[i] <= 100 && gradient <= 200f) mat = GroundMaterial.Sand;
                    else if (biome == Biome.Desert || biome == Biome.Beach) mat = GroundMaterial.Sand;
                    f.Materials[i] = mat;

                    f.Vegetation[i] = FlatEcology.Classify(biome, w.Climates[i], temp, rain, gradient, warmest);
                    float seasonalSoil = growingWeight > 0f ? growingSoil / growingWeight : 0f;
                    float canopy = FlatEcology.ContinuousCanopy(biome, temp, rain, seasonalSoil, gradient, warmest);
                    float stand = FlatEcology.StandVariation(w, x, y, treeSeed, out float clearing);
                    f.Canopy[i] = FlatEcology.StandCanopy(f.Vegetation[i], canopy, seasonalSoil, warmest, riparian, clearing);
                    if (biome == Biome.Wetland && riparian < 0.65f)
                    {
                        Biome background = FlatTerrainAnalysis.ClassifyBiome(
                            w.Climates[i], w.Elevation[i], temp, rain, (byte)saturated, gradient, waterHand, false, false, warmest);
                        var cover = FlatEcology.Classify(background, w.Climates[i], temp, rain, gradient, warmest);
                        float potential = FlatEcology.ContinuousCanopy(background, temp, rain, seasonalSoil, gradient, warmest);
                        float standCover = cover == VegetationCover.Bare ? 0f : FlatEcology.StandCanopy(cover, potential, seasonalSoil, warmest, 0f, clearing);
                        float wet = FMath.Clamp((riparian - 0.18f) / (0.65f - 0.18f), 0f, 1f);
                        f.Canopy[i] = FMath.Lerp(standCover, f.Canopy[i], wet * wet * (3f - 2f * wet));
                    }
                    bool freshBank = f.FreshDistance[i] <= 2 && waterHand <= 100f;
                    f.Trees[i] = FlatEcology.SelectTree(f.Vegetation[i], w.Climates[i], coldest, warmest, seasonalSoil, freshBank, w.CoastDistance[i] <= 2, stand);

                    if (f.VegetationSeasons != null)
                    {
                        FlatEcology.BuildSeasons(w, f, i, coldest);
                        SyncSeasonAtlasPadding(w, f, x, y);
                    }

                    f.Freshness[i] = w.Water[i] == WaterKind.River || w.Water[i] == WaterKind.Lake ? 1f : 0f;
                    f.Depth[i] = area ? Math.Max(0.25f, w.WaterLevel[i] - w.Elevation[i]) : 0f;
                    if (w.Water[i] == WaterKind.River)
                    {
                        f.HalfWidth[i] = FlatTerrainAnalysis.RiverHalfWidth(w.Runoff[i]);
                        f.Depth[i] = FlatTerrainAnalysis.RiverDepth(w.Runoff[i], gradient);
                    }

                    FlatHarvestResources.SyncEditedTile(w, i);
                }
            }
        }

        static void SyncSeasonAtlasPadding(WorldData world, FlatTerrainFacts facts, int x, int y)
        {
            if (x != 0 && x != world.Width - 1 && y != 0 && y != world.Height - 1) return;
            int aw = world.Width + 2, ah = world.Height + 2, stride = aw * 3 * 4;
            var data = facts.VegetationSeasons;
            for (int m = 0; m < 12; m++)
            {
                int panelStart = (m / 3 * ah * aw * 3 + m % 3 * aw) * 4;
                int src = panelStart + (y + 1) * stride + (x + 1) * 4;
                if (x == 0) Buffer.BlockCopy(data, src, data, panelStart + (y + 1) * stride + (aw - 1) * 4, 4);
                if (x == world.Width - 1) Buffer.BlockCopy(data, src, data, panelStart + (y + 1) * stride, 4);
                if (y == 0) Buffer.BlockCopy(data, src, data, panelStart + (x + 1) * 4, 4);
                if (y == world.Height - 1) Buffer.BlockCopy(data, src, data, panelStart + (ah - 1) * stride + (x + 1) * 4, 4);
            }
        }
    }
}
