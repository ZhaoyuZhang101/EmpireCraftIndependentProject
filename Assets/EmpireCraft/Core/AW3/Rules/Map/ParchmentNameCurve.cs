using System;
using System.Collections.Generic;
using System.Threading;

namespace EmpireCraft.Core
{
    // Tile-edge coordinates. X stays unwrapped for the entire curve, including its tangents.
    public sealed class ParchmentNameCurve
    {
        const int Segments = 32;
        const float SampleStep = .4f;
        readonly AW3Vec2[] points;
        readonly float[] distances;
        readonly AW3Vec2 origin;
        public int Area { get; }
        public float Height { get; }
        public float Length => distances[Segments];

        ParchmentNameCurve(AW3Vec2[] samples, float height, Land land)
        {
            origin = land.Origin;
            points = samples;
            distances = new float[samples.Length];
            for (int i = 1; i < samples.Length; i++)
            {
                var delta = Sub(samples[i], samples[i - 1]);
                distances[i] = distances[i - 1] + Magnitude(delta);
            }
            Height = height;
            Area = land.Mask.Count;
        }

        ParchmentNameCurve(AW3Vec2 origin, AW3Vec2[] samples, float height, int area)
        {
            this.origin = origin;
            points = samples;
            distances = new float[samples.Length];
            for (int i = 1; i < samples.Length; i++)
            {
                var delta = Sub(samples[i], samples[i - 1]);
                distances[i] = distances[i - 1] + Magnitude(delta);
            }
            Height = height;
            Area = area;
        }

        /// <summary>
        /// Builds a clean straight horizontal baseline in tile coordinates from a pre-baked 8K interior anchor.
        /// </summary>
        public static ParchmentNameCurve FromSegment(float centerX, float centerY, float spanX, float spanY, int area)
        {
            float halfW = Math.Max(0.25f, spanX * 0.45f);
            float h = Math.Max(0.18f, spanY * 0.42f);
            var origin = new AW3Vec2(centerX - halfW, centerY);
            var samples = new AW3Vec2[Segments + 1];
            float totalW = halfW * 2f;
            for (int i = 0; i <= Segments; i++)
                samples[i] = new AW3Vec2(totalW * i / Segments, 0f);
            return new ParchmentNameCurve(origin, samples, h, Math.Max(1, area));
        }

        public AW3Vec2 At(float fraction, out AW3Vec2 along)
        {
            float distance = Clamp(fraction, 0, 1) * Length;
            int upper = Array.BinarySearch(distances, distance);
            if (upper < 0) upper = ~upper;
            upper = Math.Max(1, Math.Min(Segments, upper));
            var a = points[upper - 1];
            var delta = Sub(points[upper], a);
            float length = Math.Max(.00001f, distances[upper] - distances[upper - 1]);
            along = Mul(delta, 1 / length);
            return Add(origin, Add(a, Mul(along, distance - distances[upper - 1])));
        }

        // Surface units are the angular length of one meridional tile. Longitude contracts
        // with latitude; map addresses remain unwrapped until they leave this chart.
        public sealed class SurfaceMetric
        {
            readonly ParchmentNameCurve curve;
            readonly int width, height;
            readonly double radians;
            readonly double[] cumulative = new double[Segments + 1];
            readonly double centre;
            public float Length { get; }
            public float Height { get; }

            public SurfaceMetric(ParchmentNameCurve curve, int width, int height)
            {
                this.curve = curve; this.width = width; this.height = height;
                radians = Math.PI / height;
                double safe = curve.Height;
                for (int i = 1; i <= Segments; i++)
                {
                    var a = Add(curve.origin, curve.points[i - 1]);
                    var b = Add(curve.origin, curve.points[i]);
                    double dx = b.X - a.X, dy = b.Y - a.Y;
                    double s0 = EastScale(a.Y), s1 = EastScale(b.Y), sm = EastScale((a.Y + b.Y) * .5);
                    double Speed(double s) => Math.Sqrt(dx * dx * s * s + dy * dy);
                    cumulative[i] = cumulative[i - 1] + (Speed(s0) + 4 * Speed(sm) + Speed(s1)) / 6;
                    double scale = Math.Min(s0, s1), speed = Speed(scale);
                    if (speed > 1e-10)
                    {
                        // The perpendicular in metres is generally not perpendicular in the tile grid.
                        double east = dx * scale / speed, north = dy / speed;
                        double tileWidth = Math.Sqrt(north * north / (scale * scale) + east * east);
                        safe = Math.Min(safe, curve.Height / tileWidth);
                    }
                }
                double total = cumulative[Segments];
                centre = total * .5;
                Length = (float)total;
                Height = (float)safe;
            }

            double EastScale(double tileY) => Math.Max(1e-9, 2d * height / width * Math.Cos((tileY / height - .5) * Math.PI));
            static int Upper<T>(T[] distances, T value)
            {
                int index = Array.BinarySearch(distances, value);
                return Math.Max(1, Math.Min(Segments, index < 0 ? ~index : index));
            }

            public readonly struct Frame
            {
                internal readonly double CosLat, SinLat, East, North;
                public readonly AW3Vec2 Tile;
                internal Frame(double lat, double east, double north, AW3Vec2 tile)
                {
                    CosLat = Math.Cos(lat); SinLat = Math.Sin(lat);
                    East = east; North = north; Tile = tile;
                }
            }

            public Frame At(double distanceFromCentre)
            {
                double distance = Math.Max(0, Math.Min(cumulative[Segments], centre + distanceFromCentre));
                int i = Upper(cumulative, distance);
                double t = (distance - cumulative[i - 1]) / Math.Max(1e-10, cumulative[i] - cumulative[i - 1]);
                var a = curve.points[i - 1]; var b = curve.points[i];
                double dx = b.X - a.X, dy = b.Y - a.Y, y0 = curve.origin.Y + a.Y;
                double Speed(double u)
                { double e = dx * EastScale(y0 + u * dy); return Math.Sqrt(e * e + dy * dy); }
                // Invert arc length within this tile-space segment as latitude changes.
                for (int k = 0; k < 2; k++)
                {
                    double speed = Math.Max(1e-10, Speed(t));
                    double arc = t * (Speed(0) + 4 * Speed(t * .5) + speed) / 6;
                    t = Math.Max(0, Math.Min(1, t + (distance - cumulative[i - 1] - arc) / speed));
                }
                var p = Add(curve.origin, Lerp(a, b, (float)t));
                double east = (b.X - a.X) * EastScale(p.Y), north = b.Y - a.Y;
                double norm = Math.Max(1e-10, Math.Sqrt(east * east + north * north));
                return new Frame((p.Y / (double)height - .5) * Math.PI,
                    east / norm, north / norm, p);
            }

            // Exponential map of a glyph's tangent plane onto the unit sphere. Both glyph
            // axes share the same unit; a screen-facing letter has the same aspect at every latitude.
            public bool TryOffset(Frame f, double along, double up, out AW3Vec2 point)
            {
                double distance = Math.Sqrt(along * along + up * up);
                if (distance < 1e-10) { point = f.Tile; return true; }
                double east = (along * f.East - up * f.North) / distance;
                double north = (along * f.North + up * f.East) / distance;
                double angle = distance * radians, s = Math.Sin(angle), c = Math.Cos(angle);
                double radial = f.CosLat * c - f.SinLat * north * s, lateral = east * s;
                double lat = Math.Atan2(f.SinLat * c + f.CosLat * north * s, Math.Sqrt(radial * radial + lateral * lateral));
                // Relative longitude preserves the same branch at the antimeridian, including after a polar crossing.
                double dx = Math.Atan2(lateral, radial) * width / (2 * Math.PI);
                point = new AW3Vec2((float)(f.Tile.X + dx), (float)((lat / Math.PI + .5) * height));
                return InsideRibbon(point);
            }

            bool InsideRibbon(AW3Vec2 tile)
            {
                var p = Sub(tile, curve.origin);
                float radiusSquared = curve.Height * curve.Height * .25f;
                for (int i = 1; i <= Segments; i++)
                {
                    var a = curve.points[i - 1]; var delta = Sub(curve.points[i], a);
                    var q = Sub(p, a);
                    float t = Dot(q, delta) / Math.Max(.000001f, Dot(delta, delta));
                    if (i == 1 && t < 0 || i == Segments && t > 1) continue;
                    var residual = Sub(q, Mul(delta, Clamp(t, 0, 1)));
                    if (Dot(residual, residual) <= radiusSquared) return true;
                }
                return false;
            }
        }

        sealed class Land
        {
            internal readonly HashSet<AW3TileCoord> Mask = new();
            internal readonly HashSet<AW3TileCoord> Passages = new();
            internal AW3Vec2 Origin;
            internal int First = int.MaxValue;
            internal bool Contains(AW3Vec2 p)
            {
                var tile = new AW3TileCoord((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
                return Mask.Contains(tile) || Passages.Contains(tile);
            }
        }

        public static List<ParchmentNameCurve> Fit(IReadOnlyList<AW3TileCoord> tiles, int width, CancellationToken token,
            HashSet<AW3TileCoord> passages = null, bool labelAllComponents = false)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            var remaining = new HashSet<AW3TileCoord>(tiles);
            if (passages != null) remaining.UnionWith(passages);
            var stack = new Stack<AW3TileCoord>();
            var components = new List<Land>();
            foreach (var tile in tiles)
            {
                token.ThrowIfCancellationRequested();
                if (!remaining.Remove(tile)) continue;
                var land = new Land { Origin = new AW3Vec2(tile.X, tile.Y) };
                stack.Push(tile);
                while (stack.Count != 0)
                {
                    var p = stack.Pop();
                    if ((land.Mask.Count & 255) == 0) token.ThrowIfCancellationRequested();
                    var local = new AW3TileCoord(p.X - tile.X, p.Y - tile.Y);
                    var canonical = new AW3TileCoord(Wrap(p.X, width), p.Y);
                    if (passages != null && passages.Contains(canonical)) land.Passages.Add(local);
                    else
                    {
                        land.Mask.Add(local);
                        land.First = Math.Min(land.First, canonical.X + width * p.Y);
                    }
                    Visit(p.X - 1, p.Y); Visit(p.X + 1, p.Y); Visit(p.X, p.Y - 1); Visit(p.X, p.Y + 1);
                }
                components.Add(land);
            }
            void Visit(int x, int y)
            {
                if (remaining.Remove(new AW3TileCoord(Wrap(x, width), y))) stack.Push(new AW3TileCoord(x, y));
            }
            components.Sort((a, b) => a.Mask.Count != b.Mask.Count ? b.Mask.Count.CompareTo(a.Mask.Count) : a.First.CompareTo(b.First));
            var names = new List<ParchmentNameCurve>();
            for (int i = 0; i < components.Count; i++)
            {
                // Thematic maps (government, religion, culture, etc.) label every independent territory
                // component; political maps still keep substantial exclaves while filtering tiny specks.
                if (!labelAllComponents && i > 0 && components[i].Mask.Count < Math.Max(16, components[0].Mask.Count / 8)) break;
                names.Add(FitComponent(components[i], token));
            }
            return names;
        }

        // Compact natural-province curve fitting: avoids corner-pinch collapse on small 8–20 tile
        // river-bounded polygons by evaluating the largest inscribed interior core rectangle alongside
        // the general spline, and softly caps province label height for uniform atlas legibility.
        public static List<ParchmentNameCurve> FitProvince(IReadOnlyList<AW3TileCoord> tiles, int width, CancellationToken token)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            var remaining = new HashSet<AW3TileCoord>(tiles);
            var stack = new Stack<AW3TileCoord>();
            var components = new List<Land>();
            foreach (var tile in tiles)
            {
                token.ThrowIfCancellationRequested();
                if (!remaining.Remove(tile)) continue;
                var land = new Land { Origin = new AW3Vec2(tile.X, tile.Y) };
                stack.Push(tile);
                while (stack.Count != 0)
                {
                    var p = stack.Pop();
                    var local = new AW3TileCoord(p.X - tile.X, p.Y - tile.Y);
                    var canonical = new AW3TileCoord(Wrap(p.X, width), p.Y);
                    land.Mask.Add(local);
                    land.First = Math.Min(land.First, canonical.X + width * p.Y);
                    Visit(p.X - 1, p.Y); Visit(p.X + 1, p.Y); Visit(p.X, p.Y - 1); Visit(p.X, p.Y + 1);
                }
                components.Add(land);
            }
            void Visit(int x, int y)
            {
                if (remaining.Remove(new AW3TileCoord(Wrap(x, width), y))) stack.Push(new AW3TileCoord(x, y));
            }
            components.Sort((a, b) => a.Mask.Count != b.Mask.Count ? b.Mask.Count.CompareTo(a.Mask.Count) : a.First.CompareTo(b.First));
            var names = new List<ParchmentNameCurve>();
            if (components.Count > 0) names.Add(FitCompactComponent(components[0], token));
            return names;
        }

        static ParchmentNameCurve FitCompactComponent(Land land, CancellationToken token)
        {
            const float MaxProvinceHeight = 1.28f;
            var spline = FitComponent(land, token);
            float splineHeight = Math.Min(spline.Height, MaxProvinceHeight);
            if (splineHeight < spline.Height)
                spline = new ParchmentNameCurve(spline.points, splineHeight, land);
            var core = FitInscribedCore(land, MaxProvinceHeight);
            if (core == null) return spline;
            float splineEm = Math.Min(spline.Height, spline.Length * .45f);
            float coreEm = Math.Min(core.Height, core.Length * .45f);
            return (spline.Height < .65f || coreEm >= splineEm * .94f) ? core : spline;
        }

        static ParchmentNameCurve FitInscribedCore(Land land, float maxHeight)
        {
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            double sumX = 0, sumY = 0;
            foreach (var p in land.Mask)
            {
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
                sumX += p.X + .5;
                sumY += p.Y + .5;
            }
            int w = maxX - minX + 1, h = maxY - minY + 1;
            if (w <= 0 || h <= 0 || w * h > 16384) return null;
            float cx = (float)(sumX / land.Mask.Count), cy = (float)(sumY / land.Mask.Count);
            float sqrtArea = Math.Max(1f, (float)Math.Sqrt(land.Mask.Count));
            var grid = new bool[w * h];
            foreach (var p in land.Mask) grid[(p.Y - minY) * w + (p.X - minX)] = true;
            foreach (var p in land.Passages)
                if (p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY)
                    grid[(p.Y - minY) * w + (p.X - minX)] = true;

            var heights = new int[w];
            float bestScore = -1f;
            int bx0 = 0, by0 = 0, brw = 1, brh = 1;
            bool bHoriz = true;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) heights[x] = grid[y * w + x] ? heights[x] + 1 : 0;
                for (int x0 = 0; x0 < w; x0++)
                {
                    int minH = heights[x0];
                    if (minH == 0) continue;
                    for (int x1 = x0; x1 < w && heights[x1] > 0; x1++)
                    {
                        if (heights[x1] < minH) minH = heights[x1];
                        int rw = x1 - x0 + 1;
                        int ry0 = y - minH + 1;
                        float rcx = minX + x0 + rw * .5f, rcy = minY + ry0 + minH * .5f;
                        float dist = (float)Math.Sqrt((rcx - cx) * (rcx - cx) + (rcy - cy) * (rcy - cy));
                        float centerFactor = 1f / (1f + .08f * dist / Math.Max(2f, sqrtArea));

                        // CK3 horizontal bias: strongly prefer horizontal lettering; only flip vertical for
                        // genuinely tall narrow corridors (height >= 2x width).
                        float hLen = Math.Max(.4f, rw - Math.Min(.32f, rw * .12f));
                        float hEm = Math.Min(Math.Min(minH * .88f, maxHeight), hLen * .90f / 2.6f);
                        float hScore = hEm * (rw >= 2 ? 1.75f : 1.0f) * centerFactor * (1f + .12f * Math.Min(1.5f, hLen / sqrtArea)) + (rw * minH) * .002f;
                        if (hScore > bestScore)
                        {
                            bestScore = hScore;
                            bx0 = minX + x0; by0 = minY + ry0; brw = rw; brh = minH; bHoriz = true;
                        }
                        if (minH >= rw * 2 && minH >= 2)
                        {
                            float vLen = Math.Max(.4f, minH - Math.Min(.32f, minH * .12f));
                            float vEm = Math.Min(Math.Min(rw * .88f, maxHeight), vLen * .90f / 2.6f);
                            float vScore = vEm * 1.0f * centerFactor * (1f + .12f * Math.Min(1.5f, vLen / sqrtArea)) + (rw * minH) * .002f;
                            if (vScore > bestScore)
                            {
                                bestScore = vScore;
                                bx0 = minX + x0; by0 = minY + ry0; brw = rw; brh = minH; bHoriz = false;
                            }
                        }
                    }
                }
            }
            if (bestScore <= 0f) return null;
            if (bHoriz)
            {
                float pad = Math.Min(.16f, brw * .08f);
                float midY = by0 + brh * .5f;
                var a = new AW3Vec2(bx0 + pad, midY);
                var b = new AW3Vec2(bx0 + brw * .5f, midY);
                var c = new AW3Vec2(bx0 + brw - pad, midY);
                return new ParchmentNameCurve(SampleSpline(a, b, c), Math.Min(brh * .90f, maxHeight), land);
            }
            else
            {
                float pad = Math.Min(.16f, brh * .08f);
                float midX = bx0 + brw * .5f;
                var a = new AW3Vec2(midX, by0 + pad);
                var b = new AW3Vec2(midX, by0 + brh * .5f);
                var c = new AW3Vec2(midX, by0 + brh - pad);
                return new ParchmentNameCurve(SampleSpline(a, b, c), Math.Min(brw * .90f, maxHeight), land);
            }
        }

        // CK3-inspired country name baseline fitter (see countryname.cpp / 00_graphics.txt):
        // Combines regression & principal axes, parallel sweep tests centered on both the land
        // centroid and the distance-transform pole of inaccessibility, thick-core endpoint trimming
        // (preventing narrow peninsulas or coastal coves from crushing glyph height), and fine
        // binary-refined inside clearance verification.
        static ParchmentNameCurve FitComponent(Land land, CancellationToken token)
        {
            double x = 0, y = 0;
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var p in land.Mask)
            {
                x += p.X + .5; y += p.Y + .5;
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            var centre = new AW3Vec2((float)(x / land.Mask.Count), (float)(y / land.Mask.Count));
            double xx = 0, xy = 0, yy = 0;
            AW3Vec2 nearest = centre;
            float nearestDistance = float.MaxValue;
            foreach (var tile in land.Mask)
            {
                var p = new AW3Vec2(tile.X + .5f, tile.Y + .5f);
                var d = Sub(p, centre);
                xx += d.X * d.X; xy += d.X * d.Y; yy += d.Y * d.Y;
                float sqr = Dot(d, d);
                if (sqr < nearestDistance || (sqr == nearestDistance && (p.Y < nearest.Y || p.Y == nearest.Y && p.X < nearest.X)))
                { nearestDistance = sqr; nearest = p; }
            }

            var pole = ComputePoleOfInaccessibility(land, minX, maxX, minY, maxY, centre, nearest, out int poleDepth, token);
            float sqrtArea = Math.Max(1f, (float)Math.Sqrt(land.Mask.Count));

            // Collect deduplicated candidate axes: CK3 X-regression, Y-regression, pure horizontal, and PCA major axis.
            var axes = new List<AW3Vec2>(4);
            void AddAxis(AW3Vec2 ax)
            {
                if (ax.X < 0 || (Math.Abs(ax.X) < 1e-5f && ax.Y < 0)) ax = Mul(ax, -1);
                for (int i = 0; i < axes.Count; i++)
                    if (Math.Abs(Dot(axes[i], ax)) > .992f) return;
                axes.Add(ax);
            }
            AddAxis(Unit(1, xx > .0001 ? xy / xx : 0));
            AddAxis(Unit(yy > .0001 ? xy / yy : 0, 1));
            AddAxis(new AW3Vec2(1, 0));
            if (Math.Abs(xy) > .0001 || Math.Abs(xx - yy) > .0001)
            {
                double theta = .5 * Math.Atan2(2 * xy, xx - yy);
                AddAxis(Unit(Math.Cos(theta), Math.Sin(theta)));
            }

            var candidates = new List<Run>(8);
            bool sweepPole = Magnitude(Sub(pole, centre)) > 1.2f || !land.Contains(centre);
            for (int i = 0; i < axes.Count; i++)
            {
                CollectRuns(land, centre, axes[i], sqrtArea, centre, 5, 0f, candidates, token);
                if (sweepPole)
                    CollectRuns(land, pole, axes[i], sqrtArea, centre, 2, Math.Max(.8f, poleDepth * .45f), candidates, token);
            }

            ParchmentNameCurve bestCurve = null;
            float bestScore = -1f;
            for (int cIdx = 0; cIdx < candidates.Count; cIdx++)
            {
                var run = candidates[cIdx];
                var direction = Unit(run.End.X - run.Start.X, run.End.Y - run.Start.Y);
                var normal = new AW3Vec2(-direction.Y, direction.X);
                var a = run.Start;
                var b = Lerp(run.Start, run.End, .5f);
                var c = run.End;
                var first = CrossCentre(land, a, normal, token);
                var q1 = CrossCentre(land, Lerp(a, b, .5f), normal, token);
                var middleRaw = CrossCentre(land, b, normal, token);
                var q3 = CrossCentre(land, Lerp(b, c, .5f), normal, token);
                var last = CrossCentre(land, c, normal, token);
                var middle = Mul(Add(Add(q1, q3), Mul(middleRaw, 2f)), .25f);
                foreach (float bend in BendCandidates)
                {
                    var samples = SampleSpline(Lerp(a, first, bend), Lerp(b, middle, bend), Lerp(c, last, bend));
                    float height = InsideHeight(land, samples, token);
                    if (height <= 0) continue;
                    float len = PolylineLength(samples);
                    if (len <= .15f) continue;
                    float score = ScoreCurve(samples, height, len, land.Mask.Count, sqrtArea, centre, bend);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestCurve = new ParchmentNameCurve(samples, height, land);
                    }
                }
            }

            // Evaluate the largest inscribed interior belly as a guaranteed anti-pinch floor.
            if ((maxX - minX + 1) * (maxY - minY + 1) <= 16384)
            {
                var core = FitInscribedCore(land, AW3TerritoryLabelGeometry.MaximumLabelSize);
                if (core != null)
                {
                    float verifiedHeight = InsideHeight(land, core.points, token);
                    if (verifiedHeight > 0)
                    {
                        float coreHeight = Math.Min(core.Height, verifiedHeight);
                        var verifiedCore = Math.Abs(coreHeight - core.Height) > .01f
                            ? new ParchmentNameCurve(core.points, coreHeight, land)
                            : core;
                        float coreScore = ScoreCurve(verifiedCore.points, verifiedCore.Height, verifiedCore.Length,
                            land.Mask.Count, sqrtArea, centre, 0f);
                        if (bestCurve == null || coreScore > bestScore * 1.06f)
                            bestCurve = verifiedCore;
                    }
                }
            }

            // Any inhabited component can at least carry a short straight line within its central tile.
            return bestCurve ?? new ParchmentNameCurve(SampleSpline(new AW3Vec2(nearest.X - .36f, nearest.Y), nearest,
                new AW3Vec2(nearest.X + .36f, nearest.Y)), .76f, land);
        }

        static float PolylineLength(AW3Vec2[] samples)
        {
            float sum = 0;
            for (int i = 1; i < samples.Length; i++) sum += Magnitude(Sub(samples[i], samples[i - 1]));
            return sum;
        }

        static float HorizontalPreference(float absDx, float absDy)
        {
            // Keep CJK and mixed map names horizontal or gently angled whenever practical;
            // only rotate steeply vertical on genuinely tall, skinny corridors.
            if (absDx >= absDy * 1.15f) return 1.75f;
            if (absDx >= absDy * .65f) return 1.38f;
            return 1.0f;
        }

        // CK3 countryname.cpp balanced sizing objective: maximizes usable glyph height (bounded by
        // both horizontal length / typical aspect and safe vertical ribbon clearance), with strong
        // horizontal readability bias and gentle span/centrality preference.
        static float ScoreCurve(AW3Vec2[] samples, float height, float length, int area, float sqrtArea, AW3Vec2 centre, float bend)
        {
            float widthFit = length * .90f / 2.6f;
            float heightFit = height * .92f;
            float usableEm = Math.Min(widthFit, heightFit);
            var chord = Sub(samples[samples.Length - 1], samples[0]);
            float horizBias = HorizontalPreference(Math.Abs(chord.X), Math.Abs(chord.Y));
            float spanBonus = 1f + .18f * Math.Min(1.6f, length / sqrtArea);
            var mid = samples[samples.Length / 2];
            float midDist = Magnitude(Sub(mid, centre));
            float centFactor = 1f / (1f + .05f * midDist / Math.Max(2f, sqrtArea));
            float curvePref = bend >= .5f ? 1.04f : bend > 0f ? 1.02f : 1.0f;
            return usableEm * horizBias * spanBonus * centFactor * curvePref;
        }

        static AW3Vec2 ComputePoleOfInaccessibility(Land land, int minX, int maxX, int minY, int maxY,
            AW3Vec2 centre, AW3Vec2 fallback, out int bestDepth, CancellationToken token)
        {
            bestDepth = 1;
            int w = maxX - minX + 1, h = maxY - minY + 1;
            if (w <= 0 || h <= 0 || (long)w * h > 32768) return fallback;
            var dist = new int[w * h];
            var queue = new Queue<int>();
            foreach (var p in land.Mask) dist[(p.Y - minY) * w + (p.X - minX)] = -1;
            foreach (var p in land.Passages)
                if (p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY)
                    dist[(p.Y - minY) * w + (p.X - minX)] = -1;

            for (int y = 0; y < h; y++)
            {
                if ((y & 31) == 0) token.ThrowIfCancellationRequested();
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int idx = row + x;
                    if (dist[idx] != -1) continue;
                    bool edge = x == 0 || x == w - 1 || y == 0 || y == h - 1 ||
                                dist[idx - 1] == 0 || dist[idx + 1] == 0 || dist[idx - w] == 0 || dist[idx + w] == 0;
                    if (edge) { dist[idx] = 1; queue.Enqueue(idx); }
                }
            }
            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                int x = idx % w, y = idx / w, nextD = dist[idx] + 1;
                if (x > 0 && dist[idx - 1] == -1) { dist[idx - 1] = nextD; queue.Enqueue(idx - 1); }
                if (x + 1 < w && dist[idx + 1] == -1) { dist[idx + 1] = nextD; queue.Enqueue(idx + 1); }
                if (y > 0 && dist[idx - w] == -1) { dist[idx - w] = nextD; queue.Enqueue(idx - w); }
                if (y + 1 < h && dist[idx + w] == -1) { dist[idx + w] = nextD; queue.Enqueue(idx + w); }
            }

            AW3Vec2 best = fallback;
            int maxD = 0;
            float bestCentDistSq = float.MaxValue;
            foreach (var p in land.Mask)
            {
                int d = dist[(p.Y - minY) * w + (p.X - minX)];
                if (d < maxD) continue;
                var pt = new AW3Vec2(p.X + .5f, p.Y + .5f);
                var dc = Sub(pt, centre);
                float cSq = Dot(dc, dc);
                if (d > maxD || cSq < bestCentDistSq ||
                    (cSq == bestCentDistSq && (pt.Y < best.Y || (pt.Y == best.Y && pt.X < best.X))))
                {
                    maxD = d;
                    bestCentDistSq = cSq;
                    best = pt;
                }
            }
            bestDepth = Math.Max(1, maxD);
            return best;
        }

        struct Run { internal AW3Vec2 Start, End; internal float Score; }
        static readonly float[] BendCandidates = { 1, .65f, .30f, 0 };
        static readonly float[] TrimFractions = { .42f, .62f, .78f };

        static void CollectRuns(Land land, AW3Vec2 anchor, AW3Vec2 axis, float sqrtArea, AW3Vec2 centre,
            int halfCount, float explicitSpacing, List<Run> candidates, CancellationToken token)
        {
            if (axis.X < 0 || (Math.Abs(axis.X) < 1e-5f && axis.Y < 0)) axis = Mul(axis, -1);
            var normal = new AW3Vec2(-axis.Y, axis.X);
            float lo = float.MaxValue, hi = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            foreach (var tile in land.Mask)
            {
                var d = Sub(new AW3Vec2(tile.X + .5f, tile.Y + .5f), anchor);
                float along = Dot(d, axis), across = Dot(d, normal);
                lo = Math.Min(lo, along); hi = Math.Max(hi, along);
                bottom = Math.Min(bottom, across); top = Math.Max(top, across);
            }
            lo -= .7f; hi += .7f;
            int steps = Math.Max(1, (int)Math.Ceiling((hi - lo) / SampleStep));
            float step = (hi - lo) / steps;
            float horizBias = HorizontalPreference(Math.Abs(axis.X), Math.Abs(axis.Y));
            float spacing = explicitSpacing > 0 ? explicitSpacing : (top - bottom) / (2f * halfCount + 2f);

            Span<float> thickBuf = stackalloc float[25];
            for (int offset = -halfCount; offset <= halfCount; offset++)
            {
                token.ThrowIfCancellationRequested();
                float across = offset * spacing;
                var origin = Add(anchor, Mul(normal, across));
                int first = -1;
                for (int i = 0; i <= steps + 1; i++)
                {
                    bool inside = i <= steps && land.Contains(Add(origin, Mul(axis, lo + i * step)));
                    if (inside && first < 0) first = i;
                    if (inside || first < 0) continue;
                    float s0 = lo + first * step, s1 = lo + (i - 1) * step;
                    first = -1;
                    float fullLen = s1 - s0;
                    if (fullLen < .45f) continue;

                    var runStart = Add(origin, Mul(axis, s0));
                    var runEnd = Add(origin, Mul(axis, s1));
                    int stations = Math.Max(5, Math.Min(25, (int)Math.Ceiling(fullLen / .6f) + 1));
                    float peakThick = 0f, minFullThick = float.MaxValue;
                    for (int k = 0; k < stations; k++)
                    {
                        float f = .06f + .88f * k / (stations - 1);
                        var pt = Lerp(runStart, runEnd, f);
                        float tk = LocalThickness(land, pt, normal, token);
                        thickBuf[k] = tk;
                        if (tk > peakThick) peakThick = tk;
                        if (tk < minFullThick) minFullThick = tk;
                    }

                    // 1) Full run [0.06..0.94] (best for smooth sweeping ribbons & ovals).
                    ConsiderSubRun(Lerp(runStart, runEnd, .06f), Lerp(runStart, runEnd, .94f), minFullThick);

                    // 2) Thick-core trimmed sub-runs: drop 1-tile peninsulas/necks so concave/L-shaped
                    // territories keep large, readable lettering inside their true body.
                    if (peakThick > minFullThick * 1.22f)
                    {
                        for (int tf = 0; tf < TrimFractions.Length; tf++)
                        {
                            float thresh = peakThick * TrimFractions[tf];
                            int bestA = -1, bestB = -1, curA = -1;
                            for (int k = 0; k <= stations; k++)
                            {
                                bool ok = k < stations && thickBuf[k] >= thresh;
                                if (ok && curA < 0) curA = k;
                                if (!ok && curA >= 0)
                                {
                                    int curB = k - 1;
                                    if (curB - curA > bestB - bestA) { bestA = curA; bestB = curB; }
                                    curA = -1;
                                }
                            }
                            if (bestA < 0 || bestB <= bestA) continue;
                            float subMin = float.MaxValue;
                            for (int k = bestA; k <= bestB; k++) if (thickBuf[k] < subMin) subMin = thickBuf[k];
                            float f0 = .06f + .88f * bestA / (stations - 1);
                            float f1 = .06f + .88f * bestB / (stations - 1);
                            ConsiderSubRun(Lerp(runStart, runEnd, f0), Lerp(runStart, runEnd, f1), subMin);
                        }
                    }

                    void ConsiderSubRun(AW3Vec2 aPt, AW3Vec2 bPt, float minThick)
                    {
                        float subLen = Magnitude(Sub(bPt, aPt));
                        if (subLen < .45f || minThick <= .05f) return;
                        float usableEm = Math.Min(subLen * .90f / 2.6f, minThick * .88f);
                        float spanBonus = 1f + .18f * Math.Min(1.6f, subLen / sqrtArea);
                        var midPt = Lerp(aPt, bPt, .5f);
                        float centFactor = 1f / (1f + .05f * Magnitude(Sub(midPt, centre)) / Math.Max(2f, sqrtArea));
                        float score = usableEm * horizBias * spanBonus * centFactor;
                        AddCandidateRun(candidates, new Run { Start = aPt, End = bPt, Score = score });
                    }
                }
            }
        }

        static void AddCandidateRun(List<Run> list, Run run)
        {
            const int MaxCandidates = 6;
            for (int i = 0; i < list.Count; i++)
            {
                var existing = list[i];
                if (Magnitude(Sub(existing.Start, run.Start)) < .75f && Magnitude(Sub(existing.End, run.End)) < .75f)
                {
                    if (run.Score > existing.Score) list[i] = run;
                    return;
                }
            }
            if (list.Count < MaxCandidates) { list.Add(run); return; }
            int worst = 0;
            for (int i = 1; i < list.Count; i++) if (list[i].Score < list[worst].Score) worst = i;
            if (run.Score > list[worst].Score) list[worst] = run;
        }

        static float LocalThickness(Land land, AW3Vec2 p, AW3Vec2 normal, CancellationToken token)
        {
            if (!land.Contains(p)) return 0f;
            float maxReach = AW3TerritoryLabelGeometry.MaximumLabelSize * .6f;
            float upper = 0f, lower = 0f;
            while (upper < maxReach && land.Contains(Add(p, Mul(normal, upper + .35f)))) { upper += .35f; token.ThrowIfCancellationRequested(); }
            while (lower < maxReach && land.Contains(Add(p, Mul(normal, -(lower + .35f))))) { lower += .35f; token.ThrowIfCancellationRequested(); }
            return upper + lower + .35f;
        }

        static AW3Vec2 CrossCentre(Land land, AW3Vec2 p, AW3Vec2 normal, CancellationToken token)
        {
            if (!land.Contains(p)) return p;
            float upper = 0, lower = 0;
            while (land.Contains(Add(p, Mul(normal, upper + .25f)))) { upper += .25f; token.ThrowIfCancellationRequested(); }
            while (land.Contains(Add(p, Mul(normal, lower - .25f)))) { lower -= .25f; token.ThrowIfCancellationRequested(); }
            return Add(p, Mul(normal, .5f * (lower + upper)));
        }

        static AW3Vec2[] SampleSpline(AW3Vec2 a, AW3Vec2 b, AW3Vec2 c)
        {
            var points = new AW3Vec2[Segments + 1];
            var start = Sub(Mul(a, 2), b);
            var end = Sub(Mul(c, 2), b);
            for (int i = 0; i <= Segments; i++)
            {
                float t = i * 2f / Segments;
                points[i] = t <= 1 ? Catmull(start, a, b, c, t) : Catmull(a, b, c, end, t - 1);
            }
            return points;
        }

        static AW3Vec2 Catmull(AW3Vec2 p, AW3Vec2 a, AW3Vec2 b, AW3Vec2 q, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return Add(Add(Mul(p, (-t3 + 2*t2 - t)*.5f), Mul(a, (3*t3 - 5*t2 + 2)*.5f)),
                Add(Mul(b, (-3*t3 + 4*t2 + t)*.5f), Mul(q, (t3 - t2)*.5f)));
        }

        static float InsideHeight(Land land, AW3Vec2[] points, CancellationToken token)
        {
            // Check the continuous ribbon using binary-refined perpendicular clearance (~0.015 tile precision)
            // so narrow bands are never artificially crushed by coarse stepping.
            float half = AW3TerritoryLabelGeometry.MaximumLabelSize * .5f;
            for (int i = 1; i < points.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var a = points[i - 1];
                var d = Sub(points[i], a);
                float length = Magnitude(d);
                if (length < .00001f) continue;
                var normal = new AW3Vec2(-d.Y / length, d.X / length);
                int steps = Math.Max(1, (int)Math.Ceiling(length / .3f));
                for (int j = 0; j <= steps; j++)
                {
                    var p = Add(a, Mul(d, j / (float)steps));
                    if (!land.Contains(p)) return 0;
                    // Fast probe at current half; only binary-refine if the ribbon narrows here.
                    bool ok = true;
                    float probeStep = Math.Min(.45f, half);
                    for (float h = probeStep; h <= half; h += .45f)
                    {
                        if (!land.Contains(Add(p, Mul(normal, h))) || !land.Contains(Add(p, Mul(normal, -h))))
                        {
                            float lo = Math.Max(0f, h - .45f), hi = h;
                            for (int b = 0; b < 6; b++)
                            {
                                float mid = (lo + hi) * .5f;
                                if (land.Contains(Add(p, Mul(normal, mid))) && land.Contains(Add(p, Mul(normal, -mid)))) lo = mid;
                                else hi = mid;
                            }
                            half = lo;
                            ok = false;
                            break;
                        }
                    }
                    if (ok && (!land.Contains(Add(p, Mul(normal, half))) || !land.Contains(Add(p, Mul(normal, -half)))))
                    {
                        float lo = Math.Max(0f, half - .45f), hi = half;
                        for (int b = 0; b < 6; b++)
                        {
                            float mid = (lo + hi) * .5f;
                            if (land.Contains(Add(p, Mul(normal, mid))) && land.Contains(Add(p, Mul(normal, -mid)))) lo = mid;
                            else hi = mid;
                        }
                        half = lo;
                    }
                    if (half <= .04f) return 0;
                }
            }
            return half * 1.88f;
        }

        static int Wrap(int x, int width) { int v = x % width; return v < 0 ? v + width : v; }
        static float Clamp(float v, float min, float max) => Math.Max(min, Math.Min(max, v));
        static AW3Vec2 Add(AW3Vec2 a, AW3Vec2 b) => new(a.X + b.X, a.Y + b.Y);
        static AW3Vec2 Sub(AW3Vec2 a, AW3Vec2 b) => new(a.X - b.X, a.Y - b.Y);
        static AW3Vec2 Mul(AW3Vec2 p, float k) => new(p.X * k, p.Y * k);
        static AW3Vec2 Lerp(AW3Vec2 a, AW3Vec2 b, float t) => Add(a, Mul(Sub(b, a), t));
        static float Dot(AW3Vec2 a, AW3Vec2 b) => a.X * b.X + a.Y * b.Y;
        static float Magnitude(AW3Vec2 v) => (float)Math.Sqrt(Dot(v, v));
        static AW3Vec2 Unit(double x, double y)
        { double length = Math.Max(.00001, Math.Sqrt(x*x + y*y)); return new AW3Vec2((float)(x/length), (float)(y/length)); }
    }
}
