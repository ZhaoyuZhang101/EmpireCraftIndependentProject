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
                int middle = Upper(curve.distances, curve.Length * .5f);
                float t = (curve.Length * .5f - curve.distances[middle - 1]) /
                          Math.Max(1e-6f, curve.distances[middle] - curve.distances[middle - 1]);
                centre = cumulative[middle - 1] + t * (cumulative[middle] - cumulative[middle - 1]);
                Length = (float)(2 * Math.Min(centre, cumulative[Segments] - centre));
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
            HashSet<AW3TileCoord> passages = null)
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
                // An isolated one-tile holding is still named when it is the whole realm.
                // Secondary islands need room for an independent inscription at map scale.
                if (i > 0 && components[i].Mask.Count < Math.Max(32, components[0].Mask.Count / 6)) break;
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
            const float MaxProvinceHeight = 1.08f;
            var spline = FitComponent(land, token);
            float splineHeight = Math.Min(spline.Height, MaxProvinceHeight);
            if (splineHeight < spline.Height)
                spline = new ParchmentNameCurve(spline.points, splineHeight, land);
            var core = FitInscribedCore(land, MaxProvinceHeight);
            if (core == null) return spline;
            float splineEm = Math.Min(spline.Height, spline.Length * .45f);
            float coreEm = Math.Min(core.Height, core.Length * .45f);
            return (spline.Height < .65f || coreEm >= splineEm * .92f) ? core : spline;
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
            if (w <= 0 || h <= 0 || w * h > 4096) return null;
            float cx = (float)(sumX / land.Mask.Count), cy = (float)(sumY / land.Mask.Count);
            var grid = new bool[w * h];
            foreach (var p in land.Mask) grid[(p.Y - minY) * w + (p.X - minX)] = true;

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
                        float centerFactor = 1f / (1f + .16f * dist);

                        // Horizontal candidate (strongly preferred whenever width >= 2 tiles).
                        float hEm = Math.Min(Math.Min(minH * .82f, maxHeight), Math.Max(.4f, rw - .24f) * .45f);
                        float hScore = hEm * (rw >= 2 ? 1.32f : 1.0f) * centerFactor + (rw * minH) * .004f;
                        if (hScore > bestScore)
                        {
                            bestScore = hScore;
                            bx0 = minX + x0; by0 = minY + ry0; brw = rw; brh = minH; bHoriz = true;
                        }
                        // Vertical candidate only for narrow north-south river-bank strips.
                        if (minH > rw && rw == 1 && minH >= 2)
                        {
                            float vEm = Math.Min(Math.Min(rw * .82f, maxHeight), Math.Max(.4f, minH - .24f) * .45f);
                            float vScore = vEm * 0.96f * centerFactor + (rw * minH) * .004f;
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
                float pad = Math.Min(.16f, brw * .1f);
                float midY = by0 + brh * .5f;
                var a = new AW3Vec2(bx0 + pad, midY);
                var b = new AW3Vec2(bx0 + brw * .5f, midY);
                var c = new AW3Vec2(bx0 + brw - pad, midY);
                return new ParchmentNameCurve(SampleSpline(a, b, c), Math.Min(brh * .84f, maxHeight), land);
            }
            else
            {
                float pad = Math.Min(.16f, brh * .1f);
                float midX = bx0 + brw * .5f;
                var a = new AW3Vec2(midX, by0 + pad);
                var b = new AW3Vec2(midX, by0 + brh * .5f);
                var c = new AW3Vec2(midX, by0 + brh - pad);
                return new ParchmentNameCurve(SampleSpline(a, b, c), Math.Min(brw * .84f, maxHeight), land);
            }
        }

        static ParchmentNameCurve FitComponent(Land land, CancellationToken token)
        {
            double x = 0, y = 0;
            foreach (var p in land.Mask) { x += p.X + .5; y += p.Y + .5; }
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
            var horizontal = FindRun(land, centre, Unit(1, xx > .0001 ? xy / xx : 0), token);
            var vertical = FindRun(land, centre, Unit(yy > .0001 ? xy / yy : 0, 1), token);
            var best = horizontal.Score * 1.6f >= vertical.Score ? horizontal : vertical;
            if (best.Score <= 0)
                best = new Run { Start = new AW3Vec2(nearest.X - .35f, nearest.Y), End = new AW3Vec2(nearest.X + .35f, nearest.Y) };
            var direction = Unit(best.End.X - best.Start.X, best.End.Y - best.Start.Y);
            var normal = new AW3Vec2(-direction.Y, direction.X);
            var a = Lerp(best.Start, best.End, .08f);
            var b = Lerp(best.Start, best.End, .5f);
            var c = Lerp(best.Start, best.End, .92f);
            var first = CrossCentre(land, a, normal, token);
            var middle = CrossCentre(land, b, normal, token);
            var last = CrossCentre(land, c, normal, token);
            ParchmentNameCurve widest = null;
            foreach (float bend in BendCandidates)
            {
                var samples = SampleSpline(Lerp(a, first, bend), Lerp(b, middle, bend), Lerp(c, last, bend));
                float height = InsideHeight(land, samples, token);
                if (height <= 0) continue;
                // Prefer the measured centreline whenever it leaves comparable space for the glyphs.
                if (widest == null || height > widest.Height * 1.12f)
                    widest = new ParchmentNameCurve(samples, height, land);
            }
            // Any inhabited component can at least carry a short straight line within its central tile.
            return widest ?? new ParchmentNameCurve(SampleSpline(new AW3Vec2(nearest.X - .36f, nearest.Y), nearest,
                new AW3Vec2(nearest.X + .36f, nearest.Y)), .64f, land);
        }

        struct Run { internal AW3Vec2 Start, End; internal float Score; }
        static readonly float[] BendCandidates = { 1, .5f, 0 };

        static Run FindRun(Land land, AW3Vec2 centre, AW3Vec2 axis, CancellationToken token)
        {
            if (axis.X < 0) axis = Mul(axis, -1);
            var normal = new AW3Vec2(-axis.Y, axis.X);
            float lo = float.MaxValue, hi = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            foreach (var tile in land.Mask)
            {
                var d = Sub(new AW3Vec2(tile.X + .5f, tile.Y + .5f), centre);
                float along = Dot(d, axis), across = Dot(d, normal);
                lo = Math.Min(lo, along); hi = Math.Max(hi, along);
                bottom = Math.Min(bottom, across); top = Math.Max(top, across);
            }
            lo -= .7f; hi += .7f;
            int steps = Math.Max(1, (int)Math.Ceiling((hi - lo) / SampleStep));
            float step = (hi - lo) / steps;
            Run best = default;
            for (int offset = -5; offset <= 5; offset++)
            {
                token.ThrowIfCancellationRequested();
                float across = offset * (top - bottom) / 12f;
                var origin = Add(centre, Mul(normal, across));
                int first = -1;
                for (int i = 0; i <= steps + 1; i++)
                {
                    bool inside = i <= steps && land.Contains(Add(origin, Mul(axis, lo + i * step)));
                    if (inside && first < 0) first = i;
                    if (inside || first < 0) continue;
                    float start = lo + first * step, end = lo + (i - 1) * step;
                    float length = end - start;
                    float offCentre = Math.Max(0, Math.Max(start, -end)) + Math.Abs(across);
                    float score = length / (1 + .32f * offCentre / Math.Max(1, length));
                    if (score > best.Score)
                        best = new Run { Start = Add(origin, Mul(axis, start)), End = Add(origin, Mul(axis, end)), Score = score };
                    first = -1;
                }
            }
            return best;
        }

        static AW3Vec2 CrossCentre(Land land, AW3Vec2 p, AW3Vec2 normal, CancellationToken token)
        {
            float upper = 0, lower = 0;
            while (land.Contains(Add(p, Mul(normal, upper + SampleStep)))) { upper += SampleStep; token.ThrowIfCancellationRequested(); }
            while (land.Contains(Add(p, Mul(normal, lower - SampleStep)))) { lower -= SampleStep; token.ThrowIfCancellationRequested(); }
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
            // Check the continuous ribbon, including holes between the three measured sections.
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
                    for (float h = .14f; h <= half; h += .28f)
                        if (!land.Contains(Add(p, Mul(normal, h))) || !land.Contains(Add(p, Mul(normal, -h))))
                        { half = Math.Max(0, h - .28f); break; }
                    if (half <= 0) return 0;
                }
            }
            return half * 1.64f;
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
