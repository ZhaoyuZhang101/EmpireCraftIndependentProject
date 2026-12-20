using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    // Plain 2D geometry for the street-growth city generator (metres, x east, y north/south as the caller likes).
    // Everything is double precision and allocation-light; no Unity types so it runs in the dotnet regressions.
    public readonly struct CityPoint : IEquatable<CityPoint>
    {
        public readonly double X, Y;
        public CityPoint(double x, double y) { X = x; Y = y; }
        public static CityPoint operator +(CityPoint a, CityPoint b) => new CityPoint(a.X + b.X, a.Y + b.Y);
        public static CityPoint operator -(CityPoint a, CityPoint b) => new CityPoint(a.X - b.X, a.Y - b.Y);
        public static CityPoint operator *(CityPoint a, double k) => new CityPoint(a.X * k, a.Y * k);
        public double Length => Math.Sqrt(X * X + Y * Y);
        public double Angle => Math.Atan2(Y, X);
        public CityPoint Normalized { get { double l = Length; return l < 1e-12 ? new CityPoint(0, 0) : new CityPoint(X / l, Y / l); } }
        public CityPoint Perp => new CityPoint(-Y, X);
        public static double Dot(CityPoint a, CityPoint b) => a.X * b.X + a.Y * b.Y;
        public static double Cross(CityPoint a, CityPoint b) => a.X * b.Y - a.Y * b.X;
        public static double Distance(CityPoint a, CityPoint b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
        public static CityPoint Lerp(CityPoint a, CityPoint b, double t) => new CityPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        public static CityPoint FromAngle(double a, double length = 1) => new CityPoint(Math.Cos(a) * length, Math.Sin(a) * length);
        public CityPoint Rotate(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new CityPoint(X * c - Y * s, X * s + Y * c); }
        public bool Equals(CityPoint o) => X == o.X && Y == o.Y;
        public override bool Equals(object o) => o is CityPoint p && Equals(p);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => $"({X:0.##},{Y:0.##})";
    }

    public static class CityGeometry
    {
        // Unsigned angle between two lines (0..pi/2) or between two directions (0..pi).
        public static double AngleBetween(CityPoint u, CityPoint v, bool directed)
        {
            double nu = u.Length, nv = v.Length;
            if (nu < 1e-9 || nv < 1e-9) return Math.PI;
            double c = Math.Max(-1, Math.Min(1, CityPoint.Dot(u, v) / (nu * nv)));
            double a = Math.Acos(c);
            return directed ? a : Math.Min(a, Math.PI - a);
        }

        // Proper intersection of p->p2 with q->q2. t along p, u along q.
        public static bool Intersect(CityPoint p, CityPoint p2, CityPoint q, CityPoint q2, out double t, out double u)
        {
            // Keep the cross products scalar in the inner street-growth loop.
            double rx=p2.X-p.X, ry=p2.Y-p.Y, sx=q2.X-q.X, sy=q2.Y-q.Y;
            double den=rx*sy-ry*sx;
            t = u = 0;
            if (Math.Abs(den) < 1e-12) return false;
            double dx=q.X-p.X, dy=q.Y-p.Y;
            t=(dx*sy-dy*sx)/den;
            u=(dx*ry-dy*rx)/den;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }

        public static double SegmentDistance(CityPoint p, CityPoint a, CityPoint b, out double t)
        {
            double x=b.X-a.X, y=b.Y-a.Y;
            double l2=x*x+y*y;
            t=l2<1e-12 ? 0 : Math.Max(0,Math.Min(1,((p.X-a.X)*x+(p.Y-a.Y)*y)/l2));
            double dx=p.X-(a.X+x*t), dy=p.Y-(a.Y+y*t);
            return Math.Sqrt(dx*dx+dy*dy);
        }

        // A paved span is a capsule. The shortest separation may involve a street tip
        // and the middle of a long facade, even when every corner and centreline clear it.
        public static bool TouchesParcel(CityPoint a, CityPoint b, double radius, CityPoint[] footprint)
        {
            if (footprint == null || footprint.Length < 3) return false;
            var p = footprint[footprint.Length - 1];
            foreach (var q in footprint)
            {
                if (SegmentDistance(q,a,b,out _) < radius || SegmentDistance(a,p,q,out _) < radius ||
                    SegmentDistance(b,p,q,out _) < radius || Intersect(a,b,p,q,out _,out _)) return true;
                p=q;
            }
            return Contains(footprint,a);
        }

        public static double SignedArea(IReadOnlyList<CityPoint> poly)
        {
            double s = 0;
            for (int i = 0, n = poly.Count; i < n; i++) { var a = poly[i]; var b = poly[(i + 1) % n]; s += a.X * b.Y - b.X * a.Y; }
            return s * .5;
        }

        public static CityPoint Centroid(IReadOnlyList<CityPoint> poly)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0, n = poly.Count; i < n; i++)
            {
                var p = poly[i]; var q = poly[(i + 1) % n];
                double f = p.X * q.Y - q.X * p.Y; a += f; cx += (p.X + q.X) * f; cy += (p.Y + q.Y) * f;
            }
            if (Math.Abs(a) < 1e-9)
            {
                double sx = 0, sy = 0; foreach (var p in poly) { sx += p.X; sy += p.Y; }
                return new CityPoint(sx / Math.Max(1, poly.Count), sy / Math.Max(1, poly.Count));
            }
            return new CityPoint(cx / (3 * a), cy / (3 * a));
        }

        public static bool Contains(IReadOnlyList<CityPoint> poly, CityPoint p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        // A convex quad lies inside the polygon when its corners are inside and no polygon edge crosses it.
        public static bool ContainsQuad(IReadOnlyList<CityPoint> poly, CityPoint[] quad)
        {
            foreach (var c in quad) if (!Contains(poly, c)) return false;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                for (int k = 0; k < 4; k++)
                    if (Intersect(a, b, quad[k], quad[(k + 1) % 4], out double t, out double u) && t > 1e-9 && t < 1 - 1e-9 && u > 1e-9 && u < 1 - 1e-9)
                        return false;
            }
            return true;
        }

        public static List<CityPoint> ConvexHull(IReadOnlyList<CityPoint> pts)
        {
            var p = new List<CityPoint>(pts);
            p.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            var h = new List<CityPoint>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                foreach (var q in p)
                {
                    while (h.Count >= start + 2 && CityPoint.Cross(h[h.Count - 1] - h[h.Count - 2], q - h[h.Count - 2]) <= 0) h.RemoveAt(h.Count - 1);
                    h.Add(q);
                }
                h.RemoveAt(h.Count - 1);
                p.Reverse();
            }
            return h;
        }

        // Minimum-area bounding rectangle: the box is origin + axis*[0,longSide] + side*[0,shortSide].
        public static void OrientedBox(IReadOnlyList<CityPoint> poly, out CityPoint origin, out CityPoint axis, out CityPoint side, out double longSide, out double shortSide)
        {
            var hull = ConvexHull(poly);
            origin = poly[0]; axis = new CityPoint(1, 0); side = new CityPoint(0, 1); longSide = shortSide = 0;
            double best = double.MaxValue;
            if (hull.Count < 3) return;
            for (int i = 0; i < hull.Count; i++)
            {
                CityPoint u = (hull[(i + 1) % hull.Count] - hull[i]).Normalized;
                // Clipping can leave two almost identical corners on the hull.
                // A zero direction projects every point to the same place and
                // would win the minimum-area search even on a wide parcel.
                if (u.X == 0 && u.Y == 0) continue;
                CityPoint v = u.Perp;
                double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
                foreach (var q in hull)
                {
                    double a = CityPoint.Dot(q, u), b = CityPoint.Dot(q, v);
                    minU = Math.Min(minU, a); maxU = Math.Max(maxU, a); minV = Math.Min(minV, b); maxV = Math.Max(maxV, b);
                }
                double area = (maxU - minU) * (maxV - minV);
                if (area < best)
                {
                    best = area;
                    origin = u * minU + v * minV;
                    if (maxU - minU >= maxV - minV) { axis = u; side = v; longSide = maxU - minU; shortSide = maxV - minV; }
                    else { axis = v; side = u; longSide = maxV - minV; shortSide = maxU - minU; }
                }
            }
        }

        // Keep the part of poly on the side where Dot(p - point, normal) >= offset (Sutherland-Hodgman).
        public static List<CityPoint> ClipHalfPlane(IReadOnlyList<CityPoint> poly, CityPoint point, CityPoint normal, double offset = 0)
        {
            var output = new List<CityPoint>(poly.Count + 2);
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                CityPoint a = poly[i], b = poly[(i + 1) % n];
                double da = CityPoint.Dot(a - point, normal) - offset, db = CityPoint.Dot(b - point, normal) - offset;
                if (da >= 0) output.Add(a);
                if ((da >= 0) != (db >= 0)) output.Add(CityPoint.Lerp(a, b, da / (da - db)));
            }
            return output;
        }

        // Shrink a (mostly convex) polygon: each edge moves inward by its own distance.
        public static List<CityPoint> Inset(IReadOnlyList<CityPoint> poly, Func<int, double> edgeInset)
        {
            List<CityPoint> result = new List<CityPoint>(poly);
            bool ccw = SignedArea(poly) > 0;
            for (int i = 0; i < poly.Count && result.Count >= 3; i++)
            {
                CityPoint a = poly[i], b = poly[(i + 1) % poly.Count];
                CityPoint inward = (b - a).Normalized.Perp;
                if (!ccw) inward = inward * -1;
                result = ClipHalfPlane(result, a, inward, edgeInset(i));
            }
            return result.Count >= 3 && Math.Abs(SignedArea(result)) > 1 ? result : null;
        }

        public static List<CityPoint> Simplify(IReadOnlyList<CityPoint> pts, double tolerance)
        {
            if (pts.Count < 3) return new List<CityPoint>(pts);
            var keep = new bool[pts.Count]; keep[0] = keep[pts.Count - 1] = true;
            var stack = new Stack<(int, int)>(); stack.Push((0, pts.Count - 1));
            while (stack.Count > 0)
            {
                var (s, e) = stack.Pop(); double best = 0; int index = -1;
                for (int i = s + 1; i < e; i++) { double d = SegmentDistance(pts[i], pts[s], pts[e], out _); if (d > best) { best = d; index = i; } }
                if (index >= 0 && best > tolerance) { keep[index] = true; stack.Push((s, index)); stack.Push((index, e)); }
            }
            var o = new List<CityPoint>(); for (int i = 0; i < pts.Count; i++) if (keep[i]) o.Add(pts[i]);
            return o;
        }

        public static List<CityPoint> Chaikin(IReadOnlyList<CityPoint> pts, int passes)
        {
            var p = new List<CityPoint>(pts);
            for (int k = 0; k < passes; k++)
            {
                var q = new List<CityPoint>(p.Count * 2);
                for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; q.Add(CityPoint.Lerp(a, b, .25)); q.Add(CityPoint.Lerp(a, b, .75)); }
                p = q;
            }
            return p;
        }

        // Ear clipping for simple polygons (blocks, lots, footprints). Returns vertex indices, three per triangle.
        public static List<int> Triangulate(IReadOnlyList<CityPoint> poly)
        {
            int n = poly.Count;
            var tris = new List<int>(Math.Max(0, n - 2) * 3);
            if (n < 3) return tris;
            bool ccw = SignedArea(poly) > 0;
            var idx = new List<int>(n);
            for (int i = 0; i < n; i++) idx.Add(ccw ? i : n - 1 - i);
            int guard = n * n + 8;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool clipped = false; int flattest = 0; double flat = double.MaxValue;
                for (int i = 0; i < idx.Count; i++)
                {
                    int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                    double turn = CityPoint.Cross(poly[b] - poly[a], poly[c] - poly[b]);
                    if (Math.Abs(turn) < flat) { flat = Math.Abs(turn); flattest = i; }
                    if (turn <= 1e-9) continue;
                    bool ear = true;
                    for (int k = 0; k < idx.Count && ear; k++)
                    {
                        int q = idx[k];
                        if (q == a || q == b || q == c) continue;
                        double d1 = CityPoint.Cross(poly[b] - poly[a], poly[q] - poly[a]), d2 = CityPoint.Cross(poly[c] - poly[b], poly[q] - poly[b]), d3 = CityPoint.Cross(poly[a] - poly[c], poly[q] - poly[c]);
                        if (d1 > 1e-9 && d2 > 1e-9 && d3 > 1e-9) ear = false;
                    }
                    if (!ear) continue;
                    tris.Add(a); tris.Add(b); tris.Add(c); idx.RemoveAt(i); clipped = true; break;
                }
                if (!clipped) idx.RemoveAt(flattest);   // collinear or degenerate corner
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return tris;
        }

        // Do two convex polygons overlap by more than a hair? (separating axis test)
        public static bool ConvexOverlap(IReadOnlyList<CityPoint> a, IReadOnlyList<CityPoint> b, double slack = .02)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var poly = pass == 0 ? a : b;
                for (int i = 0; i < poly.Count; i++)
                {
                    CityPoint axis = (poly[(i + 1) % poly.Count] - poly[i]).Perp; double len = axis.Length;
                    if (len < 1e-9) continue;
                    axis = axis * (1 / len);
                    Project(a,axis,out double minA,out double maxA);
                    Project(b,axis,out double minB,out double maxB);
                    if (maxA < minB + slack || maxB < minA + slack) return false;
                }
            }
            return true;

            static void Project(IReadOnlyList<CityPoint> poly,CityPoint axis,out double low,out double high)
            {
                low=double.MaxValue;high=double.MinValue;
                // Footprints are arrays. Enumerating them through the
                // interface allocates once per polygon per separating axis.
                if(poly is CityPoint[] points)
                {
                    foreach(var p in points)
                    {
                        double d=CityPoint.Dot(p,axis);
                        low=Math.Min(low,d);high=Math.Max(high,d);
                    }
                    return;
                }
                foreach(var p in poly)
                {
                    double d=CityPoint.Dot(p,axis);
                    low=Math.Min(low,d);high=Math.Max(high,d);
                }
            }
        }

        public static CityPoint[] Quad(CityPoint centre, CityPoint axis, double halfLong, double halfShort)
        {
            CityPoint u = axis * halfLong, v = axis.Perp * halfShort;
            return new[] { centre - u - v, centre + u - v, centre + u + v, centre - u + v };
        }
    }

    // Deterministic SplitMix64 so Mono (Unity) and .NET produce the same city from the same seed.
    public sealed class CityRng
    {
        const ulong Increment = 0x9E3779B97F4A7C15UL;
        ulong state;
        public CityRng(ulong seed) { state = seed ^ Increment; }
        public ulong Next()
        {
            ulong z = state += Increment;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        public double NextDouble() => (Next() >> 11) * (1.0 / (1UL << 53));
        public double Range(double a, double b) => a + (b - a) * NextDouble();
        public double Gauss(double sigma)
        {
            double u1 = Math.Max(1e-12, NextDouble()), u2 = NextDouble();
            return sigma * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        }
        // A Box–Muller sample above always consumes two SplitMix64 draws.
        // Recover a registered road turn without evaluating the discarded ones.
        internal void SkipGaussians(int count) => state = unchecked(state + Increment * (ulong)count * 2UL);

        public static ulong Hash(ulong seed, long a, long b)
        {
            var r = new CityRng(seed ^ (ulong)a * 0x632BE59BD9B4E019UL ^ (ulong)b * 0x85157AF5UL);
            return r.Next();
        }
    }
}
