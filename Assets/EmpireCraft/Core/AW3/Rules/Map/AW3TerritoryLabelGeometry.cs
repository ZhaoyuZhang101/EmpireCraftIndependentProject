// Ported from monpai-lover/AncientWarfare3.0:
//   - Code/core/policy/HierarchicalVassalMapModeGeometry.cs @ 7084d80d
//   - Code/core/policy/HierarchicalVassalMapModeRules.cs @ 7084d80d
// Pure-C# adaptation for EmpireCraft.Core with ORBIS spherical date-line unwrapping
// (see Port/aw3-manifest.json).
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace EmpireCraft.Core
{
    public readonly struct AW3TileCoord : IEquatable<AW3TileCoord>
    {
        public readonly int X;
        public readonly int Y;
        public AW3TileCoord(int x, int y) { X = x; Y = y; }
        public bool Equals(AW3TileCoord other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is AW3TileCoord other && Equals(other);
        public override int GetHashCode() => unchecked((X * 397) ^ Y);
    }

    public readonly struct AW3Vec2
    {
        public readonly float X;
        public readonly float Y;
        public AW3Vec2(float x, float y) { X = x; Y = y; }
    }

    public struct AW3TerritoryGeometryMetrics
    {
        public int Area;
        public AW3Vec2 Centroid;
        public float Angle;
        public int SpanX;
        public int SpanY;
    }

    public struct AW3LabelPlacement
    {
        public AW3Vec2 Centroid; // Tile-space center (x wrapped to [0, worldW) when built on planet)
        public float Angle;      // Text baseline in degrees, readable range [-90, +90]
        public float Size;       // Glyph height in map-tile units (the fitted box's height)
        public float Width;      // Fitted box width in map-tile units
        public float Curvature;  // Baseline bend: centre lifts by Curvature * Width / 2 (the territory's own bend)
        public int Area;
        public int SpanX;
        public int SpanY;
        public int GapLevel;     // 0..4 spacing level for 2-char Chinese state names
    }

    public sealed class AW3MapLabelEntry
    {
        public long EntityKey;
        public string DisplayName = "";
        public string FormattedName = "";
        public float TileX;
        public float TileY;
        public float AngleDeg;
        public float TileSize;
        public int AreaTiles;
        public int GapLevel;
        public float Curvature;
        public ParchmentNameCurve Baseline;
        public uint ColorRgb;
        public bool IsCountry;
        public bool IsFocusMember;
        public bool IsEnemy;
        public bool HasDirectVassals;
        public int MemberCount;
    }

    public sealed class AW3MapLabelPlan
    {
        public AW3PoliticalMapMode Mode;
        public long FocusRealmKey = -1L;
        public AW3VassalHierarchyIndex Hierarchy;
        public readonly List<AW3MapLabelEntry> CountryLabels = new List<AW3MapLabelEntry>();
        public readonly List<AW3MapLabelEntry> CityLabels = new List<AW3MapLabelEntry>();
    }

    public static class AW3TerritoryLabelGeometry
    {
        public const float MinimumLabelSize = 0.35f;
        public const float SmallTerritoryMinimumLabelSize = 0.08f;
        public const float CityLabelMinimumSize = 0.35f;
        public const float CityLabelMaximumSize = 10.0f;
        public const float MaximumLabelSize = 40.0f;
        public const float LabelSizeBase = 0.22f;
        public const float LabelSizeScale = 0.105f;

        const double GlyphWidthFactor = 1.0d;
        const double GlyphHeightFactor = 1.16d;
        const double EnvelopeSampleSpacing = 0.45d;
        const double MinimumEnvelopeLandCoverage = 0.76d;
        const int ReadableCountryLabelArea = 96;
        const float ReadableCountryLabelSize = 1.25f;
        const int MaximumAnchorCandidates = 24;
        const int FitSearchIterations = 9;
        const int CountryLabelGapSpanStep = 24;
        const int MaximumCountryLabelGap = 4;

        public static int CalculateCountryLabelGapLevel(string displayName, int horizontalSpan)
        {
            string value = displayName?.Trim() ?? string.Empty;
            if (value.Length != 2) return 0;
            return Math.Max(1, Math.Min(MaximumCountryLabelGap,
                (Math.Max(1, horizontalSpan) + CountryLabelGapSpanStep - 1) / CountryLabelGapSpanStep));
        }

        public static string FormatNameWithGap(string displayName, int gapLevel)
        {
            string value = displayName?.Trim() ?? string.Empty;
            if (value.Length != 2 || gapLevel <= 0) return value;
            int spaces = Math.Max(1, Math.Min(3, (gapLevel + 1) / 2));
            var sb = new StringBuilder(2 + spaces);
            sb.Append(value[0]);
            for (int i = 0; i < spaces; i++) sb.Append(' ');
            sb.Append(value[1]);
            return sb.ToString();
        }

        public static float DarkenChannel(float value) => Math.Max(0f, Math.Min(1f, value)) * 0.8f;

        // Country-name placement as in the EmpireCraft mod (TerritoryLabelRenderer.BuildZonePlacement, user 2026-12-02
        // "国名的位置有问题, 参考模组的算法"): on the largest connected piece, try the principal axis and 10-degree steps up
        // to 30 degrees either side, plus level and upright; for each angle and each of up to 48 centres spread over the
        // territory, binary-search the largest box of the name's aspect that lies wholly on the territory; keep the
        // biggest, pad it, and bend the baseline as far as the territory itself bends. No spaced-out letters: the box
        // already fills the land.
        const int SearchIterations = 7;
        const int MaxCandidateCenters = 48;
        const float SampleSpacing = .4f;
        const float TerritoryPadding = .95f;
        const float ArcCurvature = .1f;

        public static AW3LabelPlacement CalculateLabelPlacement(
            IReadOnlyList<AW3TileCoord> landTiles,
            string displayName,
            int worldWidth = 0,
            CancellationToken ct = default)
        {
            List<AW3TileCoord> allTiles = UniqueTiles(landTiles, ct);
            if (allTiles.Count == 0)
                return new AW3LabelPlacement { Centroid = new AW3Vec2(0f, 0f), Size = SmallTerritoryMinimumLabelSize };
            int wrapShift = 0;
            if (worldWidth > 0) allTiles = UnwrapHorizontally(allTiles, worldWidth, out wrapShift);
            List<AW3TileCoord> component = LargestConnectedComponent(allTiles, ct);
            AW3TerritoryGeometryMetrics metrics = CalculateMetrics(component, ct);
            var mask = new HashSet<AW3TileCoord>(component);

            float aspect = TextAspect(displayName);
            double cx = 0, cy = 0;
            foreach (var t in component) { cx += t.X + .5; cy += t.Y + .5; }
            var centroid = new AW3Vec2((float)(cx / component.Count), (float)(cy / component.Count));
            float principal = PrincipalAngle(component, centroid);
            var angles = new List<float>(9);
            for (int offset = -30; offset <= 30; offset += 10) AddAngle(angles, principal + offset);
            AddAngle(angles, 0f); AddAngle(angles, 90f);
            List<AW3Vec2> centers = CandidateCenters(component, centroid);

            float bestHalf = 0f, bestAngle = 0f;
            AW3Vec2 bestCenter = centroid;
            foreach (float angle in angles)
            {
                ct.ThrowIfCancellationRequested();
                double rad = angle * Math.PI / 180d;
                float ax = (float)Math.Cos(rad), ay = (float)Math.Sin(rad), nx = -ay, ny = ax;
                float radAlong = .5f * (Math.Abs(ax) + Math.Abs(ay)), radAcross = .5f * (Math.Abs(nx) + Math.Abs(ny));
                float minA = float.MaxValue, maxA = float.MinValue, minN = float.MaxValue, maxN = float.MinValue;
                foreach (var t in component)
                {
                    float px = t.X + .5f, py = t.Y + .5f, along = px * ax + py * ay, across = px * nx + py * ny;
                    minA = Math.Min(minA, along - radAlong); maxA = Math.Max(maxA, along + radAlong);
                    minN = Math.Min(minN, across - radAcross); maxN = Math.Max(maxN, across + radAcross);
                }
                foreach (var c in centers)
                {
                    float ca = c.X * ax + c.Y * ay, cn = c.X * nx + c.Y * ny;
                    float high = Math.Min(Math.Min(ca - minA, maxA - ca) / aspect, Math.Min(cn - minN, maxN - cn));
                    if (high <= bestHalf) continue;
                    float low = 0f;
                    for (int i = 0; i < SearchIterations; i++)
                    {
                        float mid = (low + high) * .5f;
                        if (Fits(mask, c, ax, ay, mid * aspect, mid, false)) low = mid; else high = mid;
                    }
                    if (low <= bestHalf) continue;
                    bestHalf = low; bestCenter = c; bestAngle = angle;
                }
            }

            float halfHeight, halfWidth, curvature = 0f;
            if (bestHalf > .2f)
            {
                double rad = bestAngle * Math.PI / 180d;
                float ax = (float)Math.Cos(rad), ay = (float)Math.Sin(rad);
                halfHeight = bestHalf * TerritoryPadding; halfWidth = halfHeight * aspect;
                for (int attempt = 0; attempt < 12 && !Fits(mask, bestCenter, ax, ay, halfWidth, halfHeight, true); attempt++)
                { halfWidth *= .9f; halfHeight *= .9f; }
                curvature = Curvature(component, bestCenter, ax, ay, halfWidth, halfHeight);
            }
            else
            {
                // Too thin for any box (a line of single tiles): a small name on the tile nearest the middle.
                bestCenter = centers[0]; bestAngle = 0f;
                halfHeight = Math.Max(SmallTerritoryMinimumLabelSize, .45f); halfWidth = halfHeight * aspect;
            }

            float finalX = bestCenter.X - .5f;
            if (worldWidth > 0) { finalX = (finalX + wrapShift) % worldWidth; if (finalX < 0f) finalX += worldWidth; }
            return new AW3LabelPlacement
            {
                Centroid = new AW3Vec2(finalX, bestCenter.Y - .5f),
                Angle = bestAngle,
                Size = Math.Min(MaximumLabelSize, halfHeight * 2f),
                Width = halfWidth * 2f,
                Curvature = curvature,
                Area = metrics.Area,
                SpanX = metrics.SpanX,
                SpanY = metrics.SpanY,
                GapLevel = 0
            };
        }

        // Is the box (centre c, baseline along (ax, ay)) wholly on the territory? Sparse: five rows; dense: a grid.
        static bool Fits(HashSet<AW3TileCoord> mask, AW3Vec2 c, float ax, float ay, float halfWidth, float halfHeight, bool dense)
        {
            if (halfWidth <= 0f || halfHeight <= 0f) return false;
            float nx = -ay, ny = ax;
            int xSteps = Math.Max(dense ? 2 : 4, (int)Math.Ceiling(halfWidth * 2f / SampleSpacing));
            int ySteps = dense ? Math.Max(2, (int)Math.Ceiling(halfHeight * 2f / SampleSpacing)) : 4;
            for (int y = 0; y <= ySteps; y++)
            {
                float across = -halfHeight + 2f * halfHeight * y / ySteps;
                for (int x = 0; x <= xSteps; x++)
                {
                    float along = -halfWidth + 2f * halfWidth * x / xSteps;
                    float px = c.X + ax * along + nx * across, py = c.Y + ay * along + ny * across;
                    if (!mask.Contains(new AW3TileCoord((int)Math.Floor(px), (int)Math.Floor(py)))) return false;
                }
            }
            return true;
        }

        // The territory's middle path in seven slices along the baseline: straight lands keep a straight name, and a
        // name bends only where the land itself bends (at most ArcCurvature, and never out of its own box).
        static float Curvature(List<AW3TileCoord> tiles, AW3Vec2 c, float ax, float ay, float halfWidth, float halfHeight)
        {
            const int slices = 7;
            if (tiles.Count < 3 || halfWidth <= .01f || halfHeight <= .01f) return 0f;
            float nx = -ay, ny = ax, minA = float.MaxValue, maxA = float.MinValue;
            foreach (var t in tiles)
            {
                float along = (t.X + .5f - c.X) * ax + (t.Y + .5f - c.Y) * ay;
                minA = Math.Min(minA, along); maxA = Math.Max(maxA, along);
            }
            float span = maxA - minA;
            if (span <= .1f) return 0f;
            var offsets = new float[slices]; var counts = new int[slices];
            foreach (var t in tiles)
            {
                float dx = t.X + .5f - c.X, dy = t.Y + .5f - c.Y, along = dx * ax + dy * ay;
                int s = Math.Max(0, Math.Min(slices - 1, (int)Math.Floor((along - minA) / span * slices)));
                offsets[s] += dx * nx + dy * ny; counts[s]++;
            }
            int first = -1, last = -1;
            for (int i = 0; i < slices; i++)
            {
                if (counts[i] == 0) continue;
                offsets[i] /= counts[i];
                if (first < 0) first = i;
                last = i;
            }
            if (first < 0 || last - first < 2) return 0f;
            float residual = 0f, weight = 0f;
            for (int i = first + 1; i < last; i++)
            {
                if (counts[i] == 0) continue;
                float progress = (i - first) / (float)(last - first);
                float baseline = offsets[first] + (offsets[last] - offsets[first]) * progress;
                float profile = 4f * progress * (1f - progress);
                residual += (offsets[i] - baseline) * profile; weight += profile * profile;
            }
            if (weight <= .01f) return 0f;
            float usable = Math.Min(ArcCurvature, halfHeight * .45f / halfWidth);
            return Math.Max(-usable, Math.Min(usable, residual / weight / halfWidth));
        }

        static float PrincipalAngle(List<AW3TileCoord> tiles, AW3Vec2 c)
        {
            double xx = 0, xy = 0, yy = 0;
            foreach (var t in tiles)
            {
                double dx = t.X + .5 - c.X, dy = t.Y + .5 - c.Y;
                xx += dx * dx; xy += dx * dy; yy += dy * dy;
            }
            return Readable((float)(.5 * Math.Atan2(2 * xy, xx - yy) * 180 / Math.PI));
        }

        static float Readable(float angle)
        {
            while (angle > 90f) angle -= 180f;
            while (angle < -90f) angle += 180f;
            return angle;
        }

        static void AddAngle(List<float> angles, float angle)
        {
            angle = Readable(angle);
            foreach (float a in angles)
            {
                float d = Math.Abs(a - angle) % 180f;
                if (Math.Min(d, 180f - d) < 1f) return;
            }
            angles.Add(angle);
        }

        // The tile nearest the centroid first, then up to MaxCandidateCenters tiles spread evenly over the list.
        static List<AW3Vec2> CandidateCenters(List<AW3TileCoord> tiles, AW3Vec2 centroid)
        {
            var result = new List<AW3Vec2>(Math.Min(tiles.Count, MaxCandidateCenters) + 1);
            AW3TileCoord nearest = tiles[0];
            double best = double.MaxValue;
            foreach (var t in tiles)
            {
                double dx = t.X + .5 - centroid.X, dy = t.Y + .5 - centroid.Y, d = dx * dx + dy * dy;
                if (d < best) { best = d; nearest = t; }
            }
            result.Add(new AW3Vec2(nearest.X + .5f, nearest.Y + .5f));
            int count = Math.Min(tiles.Count, MaxCandidateCenters);
            for (int i = 0; i < count; i++)
            {
                int index = count == 1 ? 0 : (int)Math.Round(i * (tiles.Count - 1d) / (count - 1d));
                var t = tiles[index];
                if (t.X != nearest.X || t.Y != nearest.Y) result.Add(new AW3Vec2(t.X + .5f, t.Y + .5f));
            }
            return result;
        }

        // Width of the name over its height, as the mod estimates it: a Chinese character is square, letters narrower.
        static float TextAspect(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 1.5f;
            float width = 0f;
            foreach (char ch in value.Trim())
            {
                if (char.IsWhiteSpace(ch)) width += .35f;
                else if (ch >= '\u3400' && ch <= '\u9fff') width += 1f;
                else if (char.IsUpper(ch)) width += .72f;
                else width += .58f;
            }
            return Math.Max(1.4f, Math.Min(24f, width * 1.08f));
        }

        // The former AncientWarfare placement (fixed principal angle, envelope sizing, spaced-out two-character names).
        internal static AW3LabelPlacement EnvelopePlacement(
            IReadOnlyList<AW3TileCoord> landTiles,
            string displayName,
            int worldWidth = 0,
            CancellationToken ct = default)
        {
            List<AW3TileCoord> allTiles = UniqueTiles(landTiles, ct);
            if (allTiles.Count == 0)
            {
                return new AW3LabelPlacement
                {
                    Centroid = new AW3Vec2(0f, 0f),
                    Angle = 0f,
                    Size = SmallTerritoryMinimumLabelSize,
                    Area = 0
                };
            }

            int wrapShift = 0;
            if (worldWidth > 0)
                allTiles = UnwrapHorizontally(allTiles, worldWidth, out wrapShift);

            List<AW3TileCoord> component = LargestConnectedComponent(allTiles, ct);
            AW3TerritoryGeometryMetrics metrics = CalculateMetrics(component, ct);
            int gapLevel = CalculateCountryLabelGapLevel(displayName, metrics.SpanX);

            var mask = new HashSet<AW3TileCoord>(component);
            AW3Vec2 bestAnchor = metrics.Centroid;
            float bestCapacity = 0f;
            var roundedCentroid = new AW3TileCoord(RoundToTile(metrics.Centroid.X), RoundToTile(metrics.Centroid.Y));
            if (mask.Contains(roundedCentroid))
                bestCapacity = FindMaximumFittedSize(mask, displayName, gapLevel, bestAnchor, metrics.Angle, metrics, ct);

            List<AW3TileCoord> anchorCandidates = BuildAnchorCandidates(component, metrics.Centroid, ct);
            for (int i = 0; i < anchorCandidates.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                AW3TileCoord candidateTile = anchorCandidates[i];
                var candidateAnchor = new AW3Vec2(candidateTile.X, candidateTile.Y);
                float candidateCapacity = FindMaximumFittedSize(mask, displayName, gapLevel, candidateAnchor, metrics.Angle, metrics, ct);
                if (!IsBetterAnchor(candidateCapacity, candidateTile, bestCapacity, bestAnchor, metrics.Centroid))
                    continue;
                bestCapacity = candidateCapacity;
                bestAnchor = candidateAnchor;
            }

            float areaScaled = CalculateLabelSize(metrics, displayName, gapLevel);
            double fillProgress = Math.Max(0d, Math.Min(1d, (component.Count - 24d) / 500d));
            float fillRatio = (float)(0.62d + 0.28d * fillProgress);
            float fittedTarget = bestCapacity * fillRatio;
            float readabilityFloor = metrics.Area >= ReadableCountryLabelArea
                ? Math.Min(ReadableCountryLabelSize, bestCapacity)
                : SmallTerritoryMinimumLabelSize;
            float size = Math.Min(MaximumLabelSize,
                Math.Min(bestCapacity, Math.Max(readabilityFloor, Math.Max(areaScaled, fittedTarget))));
            if (size <= 0f) size = SmallTerritoryMinimumLabelSize;

            float finalX = bestAnchor.X;
            if (worldWidth > 0)
            {
                finalX = (finalX + wrapShift) % worldWidth;
                if (finalX < 0f) finalX += worldWidth;
            }

            return new AW3LabelPlacement
            {
                Centroid = new AW3Vec2(finalX, bestAnchor.Y),
                Angle = metrics.Angle,
                Size = size,
                Area = metrics.Area,
                SpanX = metrics.SpanX,
                SpanY = metrics.SpanY,
                GapLevel = gapLevel
            };
        }

        public static AW3TerritoryGeometryMetrics CalculateMetrics(IReadOnlyList<AW3TileCoord> landTiles, CancellationToken ct = default)
        {
            List<AW3TileCoord> tiles = UniqueTiles(landTiles, ct);
            if (tiles.Count == 0)
                return new AW3TerritoryGeometryMetrics { Area = 0, Centroid = new AW3Vec2(0f, 0f), Angle = 0f, SpanX = 0, SpanY = 0 };

            long sumX = 0L, sumY = 0L;
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            for (int i = 0; i < tiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                AW3TileCoord tile = tiles[i];
                sumX += tile.X; sumY += tile.Y;
                if (tile.X < minX) minX = tile.X;
                if (tile.X > maxX) maxX = tile.X;
                if (tile.Y < minY) minY = tile.Y;
                if (tile.Y > maxY) maxY = tile.Y;
            }

            var centroid = new AW3Vec2((float)sumX / tiles.Count, (float)sumY / tiles.Count);
            var rounded = new AW3TileCoord(RoundToTile(centroid.X), RoundToTile(centroid.Y));
            bool roundedVisible = false;
            AW3TileCoord nearest = tiles[0];
            double nearestDistance = DistanceSquared(nearest, centroid);
            double xx = 0d, yy = 0d, xy = 0d;

            for (int i = 0; i < tiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                AW3TileCoord candidate = tiles[i];
                if (candidate.X == rounded.X && candidate.Y == rounded.Y) roundedVisible = true;
                double dist = DistanceSquared(candidate, centroid);
                if (dist < nearestDistance || (Math.Abs(dist - nearestDistance) < 0.000001d && ComesBefore(candidate, nearest)))
                {
                    nearest = candidate;
                    nearestDistance = dist;
                }
                double dx = candidate.X - centroid.X;
                double dy = candidate.Y - centroid.Y;
                xx += dx * dx; yy += dy * dy; xy += dx * dy;
            }

            AW3Vec2 visibleCentroid = roundedVisible ? centroid : new AW3Vec2(nearest.X, nearest.Y);
            float angle = 0f;
            if (tiles.Count >= 3)
            {
                double rawAngle = 0.5d * Math.Atan2(2d * xy, xx - yy) * 180d / Math.PI;
                if (rawAngle > 90d) rawAngle -= 180d;
                if (rawAngle < -90d) rawAngle += 180d;
                angle = (float)Math.Max(-35d, Math.Min(35d, rawAngle));
            }

            return new AW3TerritoryGeometryMetrics
            {
                Area = tiles.Count,
                Centroid = visibleCentroid,
                Angle = angle,
                SpanX = maxX - minX + 1,
                SpanY = maxY - minY + 1
            };
        }

        public static float CalculateLabelSize(AW3TerritoryGeometryMetrics metrics, string displayName, int gapLevel = 0)
        {
            if (metrics.Area <= 0) return MinimumLabelSize;
            double spanArea = Math.Max(1d, (double)Math.Max(1, metrics.SpanX) * Math.Max(1, metrics.SpanY));
            double compactness = Math.Max(0.2d, Math.Min(1d, metrics.Area / spanArea));
            double shortSpan = Math.Max(1d, Math.Min(Math.Max(1, metrics.SpanX), Math.Max(1, metrics.SpanY)));
            double areaDiameter = Math.Sqrt(Math.Max(1, metrics.Area));
            double spanFactor = Math.Max(0.25d, Math.Min(1d, shortSpan / areaDiameter));
            double shapeFactor = 0.72d + 0.28d * Math.Sqrt(compactness) * (0.75d + 0.25d * spanFactor);
            double scaled = LabelSizeBase + areaDiameter * LabelSizeScale * shapeFactor;
            double labelWidth = CalculateLabelWidthInGlyphs(displayName, gapLevel);
            if (labelWidth > 4d) scaled *= Math.Sqrt(4d / labelWidth);
            double longSpan = Math.Max(1d, Math.Max(metrics.SpanX, metrics.SpanY));
            double widthLimit = longSpan * 0.78d / Math.Max(1d, labelWidth * GlyphWidthFactor);
            double heightLimit = shortSpan * 0.5d / GlyphHeightFactor;
            double territoryLimit = Math.Max(SmallTerritoryMinimumLabelSize, Math.Min(widthLimit, heightLimit));
            double dynamicFloor = Math.Min(MinimumLabelSize, territoryLimit);
            return (float)Math.Max(dynamicFloor, Math.Min(MaximumLabelSize, Math.Min(scaled, territoryLimit)));
        }

        public static float CalculateCityLabelSize(int area)
        {
            double scaled = Math.Sqrt(Math.Max(1, area)) * 0.325d;
            return (float)Math.Max(CityLabelMinimumSize, Math.Min(CityLabelMaximumSize, scaled));
        }

        // Unwraps east-west coordinates across ORBIS's spherical date line by finding the
        // widest empty longitude gap and re-basing coordinates from the eastern edge of that gap.
        static List<AW3TileCoord> UnwrapHorizontally(List<AW3TileCoord> tiles, int worldWidth, out int shift)
        {
            shift = 0;
            if (tiles.Count <= 1 || worldWidth <= 2) return tiles;
            var xs = new List<int>(tiles.Count);
            for (int i = 0; i < tiles.Count; i++)
            {
                int x = ((tiles[i].X % worldWidth) + worldWidth) % worldWidth;
                xs.Add(x);
            }
            xs.Sort();
            int bestGap = -1, bestStart = 0;
            for (int i = 0; i < xs.Count; i++)
            {
                int a = xs[i];
                int b = i + 1 < xs.Count ? xs[i + 1] : xs[0] + worldWidth;
                int gap = b - a;
                if (gap > bestGap) { bestGap = gap; bestStart = b % worldWidth; }
            }
            shift = bestStart;
            if (shift == 0) return tiles;
            var shifted = new List<AW3TileCoord>(tiles.Count);
            for (int i = 0; i < tiles.Count; i++)
            {
                int ux = ((tiles[i].X - shift) % worldWidth + worldWidth) % worldWidth;
                shifted.Add(new AW3TileCoord(ux, tiles[i].Y));
            }
            return shifted;
        }

        static List<AW3TileCoord> UniqueTiles(IReadOnlyList<AW3TileCoord> landTiles, CancellationToken ct)
        {
            var result = new List<AW3TileCoord>();
            if (landTiles == null) return result;
            var seen = new HashSet<AW3TileCoord>();
            for (int i = 0; i < landTiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                AW3TileCoord t = landTiles[i];
                if (seen.Add(t)) result.Add(t);
            }
            return result;
        }

        static List<AW3TileCoord> LargestConnectedComponent(IReadOnlyList<AW3TileCoord> tiles, CancellationToken ct)
        {
            var remaining = new HashSet<AW3TileCoord>(tiles);
            var largest = new List<AW3TileCoord>();
            var queue = new Queue<AW3TileCoord>();
            while (remaining.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                AW3TileCoord seed = default;
                foreach (AW3TileCoord t in remaining) { seed = t; break; }
                remaining.Remove(seed);
                queue.Enqueue(seed);
                var current = new List<AW3TileCoord>();
                while (queue.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    AW3TileCoord t = queue.Dequeue();
                    current.Add(t);
                    Enqueue(t.X - 1, t.Y, remaining, queue);
                    Enqueue(t.X + 1, t.Y, remaining, queue);
                    Enqueue(t.X, t.Y - 1, remaining, queue);
                    Enqueue(t.X, t.Y + 1, remaining, queue);
                }
                if (current.Count > largest.Count) largest = current;
            }
            return largest;
        }

        static void Enqueue(int x, int y, HashSet<AW3TileCoord> remaining, Queue<AW3TileCoord> queue)
        {
            var c = new AW3TileCoord(x, y);
            if (remaining.Remove(c)) queue.Enqueue(c);
        }

        static List<AW3TileCoord> BuildAnchorCandidates(IReadOnlyList<AW3TileCoord> tiles, AW3Vec2 centroid, CancellationToken ct)
        {
            var candidates = new List<AW3TileCoord>();
            if (tiles == null || tiles.Count == 0) return candidates;
            var nearest = new List<AW3TileCoord>();
            for (int i = 0; i < tiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                AW3TileCoord t = tiles[i];
                int insert = nearest.Count;
                double dist = DistanceSquared(t, centroid);
                while (insert > 0 && DistanceSquared(nearest[insert - 1], centroid) > dist) insert--;
                if (insert >= MaximumAnchorCandidates / 2) continue;
                nearest.Insert(insert, t);
                if (nearest.Count > MaximumAnchorCandidates / 2) nearest.RemoveAt(nearest.Count - 1);
            }
            for (int i = 0; i < nearest.Count; i++) AddUniqueCandidate(candidates, nearest[i]);

            int remainingSlots = MaximumAnchorCandidates - candidates.Count;
            int stride = Math.Max(1, tiles.Count / Math.Max(1, remainingSlots));
            for (int i = 0; i < tiles.Count && candidates.Count < MaximumAnchorCandidates; i += stride)
                AddUniqueCandidate(candidates, tiles[i]);
            return candidates;
        }

        static void AddUniqueCandidate(List<AW3TileCoord> list, AW3TileCoord c)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].Equals(c)) return;
            list.Add(c);
        }

        static float FindMaximumFittedSize(
            HashSet<AW3TileCoord> mask, string displayName, int gapLevel,
            AW3Vec2 anchor, float angle, AW3TerritoryGeometryMetrics metrics, CancellationToken ct)
        {
            float low = 0f;
            float high = Math.Min(MaximumLabelSize / 0.75f, Math.Max(metrics.SpanX, metrics.SpanY));
            for (int iter = 0; iter < FitSearchIterations; iter++)
            {
                ct.ThrowIfCancellationRequested();
                float mid = (low + high) * 0.5f;
                if (EnvelopeFits(mask, displayName, gapLevel, anchor, angle, mid, ct)) low = mid;
                else high = mid;
            }
            return low;
        }

        static bool IsBetterAnchor(float candCap, AW3TileCoord cand, float bestCap, AW3Vec2 bestAnchor, AW3Vec2 centroid)
        {
            const float eps = 0.0001f;
            if (candCap > bestCap + eps) return true;
            if (Math.Abs(candCap - bestCap) > eps) return false;
            double candDist = DistanceSquared(cand, centroid);
            var bestTile = new AW3TileCoord(RoundToTile(bestAnchor.X), RoundToTile(bestAnchor.Y));
            double bestDist = DistanceSquared(bestTile, centroid);
            return candDist < bestDist - 0.000001d || (Math.Abs(candDist - bestDist) < 0.000001d && ComesBefore(cand, bestTile));
        }

        static bool EnvelopeFits(
            HashSet<AW3TileCoord> mask, string displayName, int gapLevel,
            AW3Vec2 anchor, float angle, float size, CancellationToken ct)
        {
            if (mask == null || mask.Count == 0 || size <= 0f) return false;
            var anchorTile = new AW3TileCoord(RoundToTile(anchor.X), RoundToTile(anchor.Y));
            if (!mask.Contains(anchorTile)) return false;

            double labelWidth = CalculateLabelWidthInGlyphs(displayName, gapLevel);
            double outlineMargin = Math.Max(0.08d, size * 0.1d);
            double halfW = labelWidth * GlyphWidthFactor * size * 0.5d + outlineMargin;
            double halfH = GlyphHeightFactor * size * 0.5d + outlineMargin;
            double rad = angle * Math.PI / 180d;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            int xSteps = Math.Max(1, (int)Math.Ceiling(halfW * 2d / EnvelopeSampleSpacing));
            int ySteps = Math.Max(1, (int)Math.Ceiling(halfH * 2d / EnvelopeSampleSpacing));
            int covered = 0, total = (xSteps + 1) * (ySteps + 1);
            for (int yi = 0; yi <= ySteps; yi++)
            {
                ct.ThrowIfCancellationRequested();
                double ly = -halfH + halfH * 2d * yi / ySteps;
                for (int xi = 0; xi <= xSteps; xi++)
                {
                    double lx = -halfW + halfW * 2d * xi / xSteps;
                    double wx = anchor.X + lx * cos - ly * sin;
                    double wy = anchor.Y + lx * sin + ly * cos;
                    if (mask.Contains(new AW3TileCoord(RoundToTile((float)wx), RoundToTile((float)wy))))
                        covered++;
                }
            }
            double req = mask.Count >= ReadableCountryLabelArea ? MinimumEnvelopeLandCoverage : 1d;
            return total > 0 && (double)covered / total >= req;
        }

        static double CalculateLabelWidthInGlyphs(string displayName, int gapLevel)
        {
            string value = displayName?.Trim() ?? string.Empty;
            int length = Math.Max(1, value.Length);
            if (length != 2 || gapLevel <= 0) return length;
            int gap = Math.Max(1, Math.Min(4, gapLevel));
            return 2d + gap * 0.25d;
        }

        static int RoundToTile(float v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
        static double DistanceSquared(AW3TileCoord t, AW3Vec2 p) { double dx = t.X - p.X, dy = t.Y - p.Y; return dx * dx + dy * dy; }
        static bool ComesBefore(AW3TileCoord a, AW3TileCoord b) => a.X < b.X || (a.X == b.X && a.Y < b.Y);
    }

    // Builds complete country/suzerain and city label placement plans for ORBIS political layers.
    public static class AW3TerritoryLabelBuilder
    {
        public static AW3MapLabelPlan Build(
            EmpireWorld w,
            AW3PoliticalMapMode mode,
            long focusRealmKey = -1L,
            Realm activeRealm = null)
        {
            var plan = new AW3MapLabelPlan { Mode = mode, FocusRealmKey = focusRealmKey };
            if (w == null) return plan;

            int worldW = w.Width;
            var hierarchy = AW3VassalMapResolver.BuildHierarchy(w, mode == AW3PoliticalMapMode.VassalHierarchical ? focusRealmKey : -1L);
            plan.Hierarchy = hierarchy;
            var enemyKeys = AW3VassalMapResolver.GetWarEnemyKeys(w, activeRealm);

            // Group tiles per living realm once.
            var tilesByRealm = new Dictionary<long, List<AW3TileCoord>>(w.LiveRealms.Count);
            for (int i = 0; i < w.Cities.Count; i++)
            {
                var city = w.Cities[i];
                if (city == null || !city.Alive || city.Realm == null || !city.Realm.Alive || city.Tiles.Count == 0) continue;

                var cityCoords = new List<AW3TileCoord>(city.Tiles.Count);
                if (!tilesByRealm.TryGetValue(city.Realm.Key, out var rList))
                {
                    rList = new List<AW3TileCoord>(city.Tiles.Count * 2);
                    tilesByRealm[city.Realm.Key] = rList;
                }
                for (int t = 0; t < city.Tiles.Count; t++)
                {
                    int idx = city.Tiles[t];
                    var coord = new AW3TileCoord(idx % worldW, idx / worldW);
                    cityCoords.Add(coord);
                    rList.Add(coord);
                }

                // City label centered on its largest connected territory (or capital tile for 1-tile cities).
                var cPlace = AW3TerritoryLabelGeometry.EnvelopePlacement(cityCoords, city.Name, worldW);
                bool cityInFocus = focusRealmKey < 0L || hierarchy.ResolveRepresentative(city.Realm.Key) >= 0L;
                plan.CityLabels.Add(new AW3MapLabelEntry
                {
                    EntityKey = city.Key,
                    DisplayName = city.Name ?? "",
                    FormattedName = city.Name ?? "",
                    TileX = cPlace.Centroid.X + 0.5f,
                    TileY = cPlace.Centroid.Y + 0.5f,
                    AngleDeg = cPlace.Angle * 0.5f,
                    TileSize = AW3TerritoryLabelGeometry.CalculateCityLabelSize(cityCoords.Count),
                    AreaTiles = cityCoords.Count,
                    ColorRgb = city.Realm.Color,
                    IsCountry = false,
                    IsFocusMember = cityInFocus,
                    IsEnemy = enemyKeys.Contains(city.Realm.Key)
                });
            }

            if (mode == AW3PoliticalMapMode.VassalHierarchical)
            {
                var repKeys = new List<long>(hierarchy.Representatives);
                repKeys.Sort();
                for (int i = 0; i < repKeys.Count; i++)
                {
                    long repKey = repKeys[i];
                    var repRealm = w.RealmByKey(repKey);
                    if (repRealm == null || !repRealm.Alive) continue;

                    var members = hierarchy.GetRepresentativeMembers(repKey);
                    var combined = new List<AW3TileCoord>();
                    bool anyEnemy = enemyKeys.Contains(repKey);
                    for (int m = 0; m < members.Count; m++)
                    {
                        long mk = members[m];
                        if (enemyKeys.Contains(mk)) anyEnemy = true;
                        if (tilesByRealm.TryGetValue(mk, out var mTiles)) combined.AddRange(mTiles);
                    }
                    if (combined.Count == 0) continue;

                    var placement = AW3TerritoryLabelGeometry.CalculateLabelPlacement(combined, repRealm.Name, worldW);
                    plan.CountryLabels.Add(new AW3MapLabelEntry
                    {
                        EntityKey = repKey,
                        DisplayName = repRealm.Name ?? "",
                        FormattedName = AW3TerritoryLabelGeometry.FormatNameWithGap(repRealm.Name, placement.GapLevel),
                        TileX = placement.Centroid.X + 0.5f,
                        TileY = placement.Centroid.Y + 0.5f,
                        AngleDeg = placement.Angle,
                        TileSize = placement.Size,
                        Curvature = placement.Curvature,
                        AreaTiles = combined.Count,
                        GapLevel = placement.GapLevel,
                        ColorRgb = repRealm.Color,
                        IsCountry = true,
                        IsFocusMember = true,
                        IsEnemy = anyEnemy,
                        HasDirectVassals = hierarchy.CanDrill(repKey),
                        MemberCount = members.Count
                    });
                }
            }
            else
            {
                for (int i = 0; i < w.LiveRealms.Count; i++)
                {
                    var realm = w.LiveRealms[i];
                    if (realm == null || !realm.Alive) continue;
                    if (!tilesByRealm.TryGetValue(realm.Key, out var rTiles) || rTiles.Count == 0) continue;

                    var placement = AW3TerritoryLabelGeometry.CalculateLabelPlacement(rTiles, realm.Name, worldW);
                    plan.CountryLabels.Add(new AW3MapLabelEntry
                    {
                        EntityKey = realm.Key,
                        DisplayName = realm.Name ?? "",
                        FormattedName = AW3TerritoryLabelGeometry.FormatNameWithGap(realm.Name, placement.GapLevel),
                        TileX = placement.Centroid.X + 0.5f,
                        TileY = placement.Centroid.Y + 0.5f,
                        AngleDeg = placement.Angle,
                        TileSize = placement.Size,
                        Curvature = placement.Curvature,
                        AreaTiles = rTiles.Count,
                        GapLevel = placement.GapLevel,
                        ColorRgb = realm.Color,
                        IsCountry = true,
                        IsFocusMember = true,
                        IsEnemy = enemyKeys.Contains(realm.Key),
                        HasDirectVassals = hierarchy.CanDrill(realm.Key),
                        MemberCount = 1
                    });
                }
            }

            plan.CountryLabels.Sort((a, b) => b.AreaTiles.CompareTo(a.AreaTiles));
            plan.CityLabels.Sort((a, b) => b.AreaTiles.CompareTo(a.AreaTiles));
            return plan;
        }
    }
}
