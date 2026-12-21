using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    public interface ICityTerrain
    {
        bool IsWater(double x, double y);
        bool IsSteep(double x, double y);
    }

    // Coarse raster (10 m) over the city's whole growth domain: terrain, distance fields and zoning masks.
    public sealed class CityField
    {
        public const byte Urban = 1, Core = 2, Outer = 4, Grid = 8, Super = 16, Industry = 32, Park = 64, Ring = 128;
        public readonly double Cell, MinX, MinY;
        public readonly int W, H;
        public readonly bool[] Water, Steep;
        public readonly byte[] Flags;
        public readonly float[] WaterDistance, TrunkDistance, LandDistance;
        public const float BridgeableHalfWidth = 160;   // rivers up to ~320 m wide are bridged; wider water is sea or lake

        public CityField(CityPoint centre, double halfExtent, double cell, ICityTerrain terrain)
        {
            Cell = cell; MinX = centre.X - halfExtent; MinY = centre.Y - halfExtent;
            W = H = (int)Math.Ceiling(halfExtent * 2 / cell);
            Water = new bool[W * H]; Steep = new bool[W * H]; Flags = new byte[W * H];
            WaterDistance = new float[W * H]; TrunkDistance = new float[W * H]; LandDistance = new float[W * H];
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    double x = MinX + (i + .5) * cell, y = MinY + (j + .5) * cell;
                    int k = j * W + i;
                    Water[k] = terrain.IsWater(x, y);
                    Steep[k] = !Water[k] && terrain.IsSteep(x, y);
                }
            Chamfer(WaterDistance, k => Water[k]);
            Chamfer(LandDistance, k => !Water[k]);
        }

        public int Index(CityPoint p)
        {
            // Test the half-open bounds before truncating. Coordinates in
            // the field are nonnegative, so truncation equals floor.
            double x = (p.X - MinX) / Cell, y = (p.Y - MinY) / Cell;
            return x >= 0 && y >= 0 && x < W && y < H ? (int)y * W + (int)x : -1;
        }
        public CityPoint CentreOf(int k) => new CityPoint(MinX + (k % W + .5) * Cell, MinY + (k / W + .5) * Cell);
        public bool Inside(CityPoint p) => Index(p) >= 0;
        public bool IsWater(CityPoint p) { int k = Index(p); return k < 0 || Water[k]; }
        public bool IsOpenWater(CityPoint p) { int k = Index(p); return k >= 0 && Water[k] && LandDistance[k] > BridgeableHalfWidth; }
        public bool IsBlocked(CityPoint p) { int k = Index(p); return k < 0 || Water[k] || Steep[k]; }
        public bool Has(CityPoint p, byte flag) { int k = Index(p); return k >= 0 && (Flags[k] & flag) != 0; }
        public float WaterDistanceAt(CityPoint p) { int k = Index(p); return k < 0 ? 0 : WaterDistance[k]; }
        public float TrunkDistanceAt(CityPoint p) { int k = Index(p); return k < 0 ? 1e6f : TrunkDistance[k]; }

        public int Count(byte flag) { int n = 0; foreach (byte f in Flags) if ((f & flag) != 0) n++; return n; }
        public double Area(byte flag) => Count(flag) * Cell * Cell;

        public void StampSegment(byte flag, CityPoint a, CityPoint b, double radius, bool onLand = true)
            => StampAndCount(flag, a, b, radius, onLand);

        internal int StampAndCount(byte flag, CityPoint a, CityPoint b, double radius, bool onLand = true)
        {
            int added = 0;
            int i0 = Math.Max(0, (int)((Math.Min(a.X, b.X) - radius - MinX) / Cell)), i1 = Math.Min(W - 1, (int)((Math.Max(a.X, b.X) + radius - MinX) / Cell));
            int j0 = Math.Max(0, (int)((Math.Min(a.Y, b.Y) - radius - MinY) / Cell)), j1 = Math.Min(H - 1, (int)((Math.Max(a.Y, b.Y) + radius - MinY) / Cell));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int k = j * W + i;
                    // A later census stamps every standing street again. A
                    // cell carrying all requested bits cannot change here.
                    if ((Flags[k] & flag) == flag || onLand && (Water[k] || Steep[k])) continue;
                    if (CityGeometry.SegmentDistance(CentreOf(k), a, b, out _) <= radius)
                    {
                        Flags[k] |= flag;
                        added++;
                    }
                }
            return added;
        }

        public void FillPolygon(byte flag, IReadOnlyList<CityPoint> poly, bool onLand = true)
        {
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (var p in poly) { minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
            int j0 = Math.Max(0, (int)((minY - MinY) / Cell)), j1 = Math.Min(H - 1, (int)((maxY - MinY) / Cell));
            var xs = new List<double>();
            for (int j = j0; j <= j1; j++)
            {
                double y = MinY + (j + .5) * Cell; xs.Clear();
                for (int a = 0, b = poly.Count - 1; a < poly.Count; b = a++)
                {
                    var p = poly[a]; var q = poly[b];
                    if ((p.Y > y) != (q.Y > y)) xs.Add(p.X + (y - p.Y) * (q.X - p.X) / (q.Y - p.Y));
                }
                xs.Sort();
                for (int n = 0; n + 1 < xs.Count; n += 2)
                {
                    int i0 = Math.Max(0, (int)Math.Ceiling((xs[n] - MinX) / Cell - .5)), i1 = Math.Min(W - 1, (int)Math.Floor((xs[n + 1] - MinX) / Cell - .5));
                    for (int i = i0; i <= i1; i++) { int k = j * W + i; if (!onLand || !(Water[k] || Steep[k])) Flags[k] |= flag; }
                }
            }
        }

        public void Set(int k, byte flag) => Flags[k] |= flag;
        public void Clear(byte flag) { for (int k = 0; k < Flags.Length; k++) Flags[k] &= (byte)~flag; }

        // Two-pass chamfer distance (metres) to cells where source(k) holds.
        public void Chamfer(float[] dist, Func<int, bool> source)
        {
            const float big = 1e7f; float d1 = (float)Cell, d2 = (float)(Cell * 1.41421356);
            for (int k = 0; k < dist.Length; k++) dist[k] = source(k) ? 0 : big;
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    int k = j * W + i; float v = dist[k];
                    if (i > 0) v = Math.Min(v, dist[k - 1] + d1);
                    if (j > 0) { v = Math.Min(v, dist[k - W] + d1); if (i > 0) v = Math.Min(v, dist[k - W - 1] + d2); if (i < W - 1) v = Math.Min(v, dist[k - W + 1] + d2); }
                    dist[k] = v;
                }
            for (int j = H - 1; j >= 0; j--)
                for (int i = W - 1; i >= 0; i--)
                {
                    int k = j * W + i; float v = dist[k];
                    if (i < W - 1) v = Math.Min(v, dist[k + 1] + d1);
                    if (j < H - 1) { v = Math.Min(v, dist[k + W] + d1); if (i < W - 1) v = Math.Min(v, dist[k + W + 1] + d2); if (i > 0) v = Math.Min(v, dist[k + W - 1] + d2); }
                    dist[k] = v;
                }
        }

        // Grow (+) or shrink (-) a mask by whole cells (square structuring element).
        public bool[] Morph(bool[] mask, int cells)
        {
            bool grow = cells > 0; int r = Math.Abs(cells);
            var tmp = new bool[mask.Length]; var res = new bool[mask.Length];
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    bool v = !grow;
                    for (int d = -r; d <= r; d++) { int x = i + d; bool m = x >= 0 && x < W && mask[j * W + x]; if (grow ? m : !m) { v = grow; break; } }
                    tmp[j * W + i] = v;
                }
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    bool v = !grow;
                    for (int d = -r; d <= r; d++) { int y = j + d; bool m = y >= 0 && y < H && tmp[y * W + i]; if (grow ? m : !m) { v = grow; break; } }
                    res[j * W + i] = v;
                }
            return res;
        }

        // Star-shaped outline of a mask around a centre: along each bearing the farthest masked cell,
        // stopping at gaps wider than maxGap (detached hamlets stay outside) or at water.
        public List<CityPoint> RadialOutline(CityPoint centre, bool[] mask, double maxRadius, double maxGap, double minRadius, int bearings = 180)
        {
            var radius = new double[bearings];
            for (int b = 0; b < bearings; b++)
            {
                CityPoint dir = CityPoint.FromAngle(2 * Math.PI * b / bearings);
                double last = 0, gap = 0;
                for (double r = 0; r <= maxRadius; r += Cell * .5)
                {
                    var p = centre + dir * r; int k = Index(p);
                    if (k < 0 || Water[k]) break;
                    if (mask[k]) { last = r; gap = 0; } else if ((gap += Cell * .5) > maxGap) break;
                }
                radius[b] = Math.Max(minRadius, last);
            }
            // smooth: circular median then mean, so single streets poking out do not make spikes
            var med = new double[bearings]; var tmp = new double[7];
            for (int b = 0; b < bearings; b++)
            {
                for (int d = -3; d <= 3; d++) tmp[d + 3] = radius[(b + d + bearings) % bearings];
                Array.Sort(tmp); med[b] = tmp[3];
            }
            var pts = new List<CityPoint>(bearings);
            for (int b = 0; b < bearings; b++)
            {
                double s = 0; for (int d = -2; d <= 2; d++) s += med[(b + d + bearings) % bearings];
                double r = Math.Max(minRadius, s / 5);
                CityPoint dir = CityPoint.FromAngle(2 * Math.PI * b / bearings);
                // never run the outline into water: step back to dry land
                while (r > minRadius * .5 && IsWater(centre + dir * r)) r -= Cell * .5;
                pts.Add(centre + dir * r);
            }
            return pts;
        }

        public bool[] Mask(Func<int, bool> pick)
        {
            var m = new bool[W * H]; for (int k = 0; k < m.Length; k++) m[k] = pick(k); return m;
        }
    }
}
