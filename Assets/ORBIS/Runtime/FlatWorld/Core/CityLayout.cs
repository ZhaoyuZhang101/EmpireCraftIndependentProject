using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    public enum CityZone : byte { Old, Palace, Grid, Mid, Industry, Slab, Cbd, Suburb, Park }

    public sealed class CityBuilding { public CityPoint[] Footprint; public int Storeys; }

    public sealed class CityLot
    {
        public List<CityPoint> Outline; public CityZone Zone; public bool Frontage;
        public readonly List<CityBuilding> Buildings = new List<CityBuilding>();
    }

    // Derived data: blocks are the faces of the street graph, lots are cut from blocks, houses depend on the zone and era.
    // Rebuilt from the graph at any time; the streets themselves never move, only what stands between them.
    public sealed class CityLayout
    {
        public readonly List<List<CityPoint>> Blocks = new List<List<CityPoint>>();
        public readonly List<CityLot> Lots = new List<CityLot>();
        const double MaxBlockArea = 250000;

        public static double TargetLotArea(CityZone z) => z switch
        {
            CityZone.Old => 520, CityZone.Palace => 1e9, CityZone.Grid => 1700, CityZone.Mid => 1100, CityZone.Industry => 7000,
            CityZone.Slab => 16000, CityZone.Cbd => 2600, CityZone.Suburb => 800, _ => 1e9
        };

        public static CityLayout Build(CityGrowth city)
        {
            var layout = new CityLayout();
            var g = city.Graph;
            var occupied = new Dictionary<long, List<CityPoint>>();
            foreach (var (raw, face) in Faces(g))
            {
                var poly = new List<CityPoint>(face.Count);
                foreach (var (node, _) in face) poly.Add(g.P(node));
                double area = poly.Count >= 3 ? CityGeometry.SignedArea(poly) : 0;
                var centre = poly.Count >= 3 ? CityGeometry.Centroid(poly) : default;
                bool urban = area > 0 && city.Field.Has(centre, CityField.Urban | CityField.Core | CityField.Outer | CityField.Grid | CityField.Super);
                if (area >= 150 && area <= MaxBlockArea && urban && CityGeometry.Contains(poly, centre))
                {
                    var block = CityGeometry.Inset(poly, i => CityStreetGraph.HalfWidth(g.Edges[face[i].edge].Class) + .5);
                    if (block == null) continue;
                    layout.Blocks.Add(block);
                    ulong h = CityRng.Hash(city.Site.Seed, (long)Math.Round(centre.X), (long)Math.Round(centre.Y));
                    var zone = ZoneAt(city, CityGeometry.Centroid(block), (h >> 11) * (1.0 / (1UL << 53)));
                    var rng = new CityRng(h ^ (ulong)city.Era);
                    if (zone == CityZone.Park || zone == CityZone.Palace)
                    {
                        var lot = new CityLot { Outline = block, Zone = zone };
                        if (zone == CityZone.Palace) Houses(lot, rng);
                        layout.Lots.Add(lot); continue;
                    }
                    foreach (var piece in Split(block, TargetLotArea(zone), rng, 0))
                    {
                        var lot = new CityLot { Outline = piece, Zone = zone };
                        Houses(lot, rng); layout.Lots.Add(lot);
                    }
                }
                else Frontage(city, layout, raw, poly, area > 0, occupied);
            }
            // dead-end lanes reach into blocks without bounding them: keep their line clear of houses
            foreach (var lot in layout.Lots) lot.Buildings.RemoveAll(b => OnRoad(g, b.Footprint));
            return layout;
        }

        public static bool OnRoad(CityStreetGraph g, CityPoint[] fp)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in fp) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
            foreach (int id in g.EdgesNear(new CityPoint(minX, minY), new CityPoint(maxX, maxY), 20))
            {
                var e = g.Edges[id];
                if (e.Class == StreetClass.Rail) continue;
                CityPoint a = g.PA(e), b = g.PB(e);
                double hw = CityStreetGraph.HalfWidth(e.Class) - .3;
                foreach (var p in fp) if (CityGeometry.SegmentDistance(p, a, b, out _) < hw) return true;
                if (CityGeometry.Contains(fp, a) || CityGeometry.Contains(fp, b)) return true;
                for (int i = 0; i < fp.Length; i++)
                    if (CityGeometry.Intersect(a, b, fp[i], fp[(i + 1) % fp.Length], out _, out _)) return true;
            }
            return false;
        }

        // Faces of the planar graph with their boundary edges, counter-clockwise, stubs removed.
        public static List<(List<(int node, int edge)> raw, List<(int node, int edge)> clean)> Faces(CityStreetGraph g)
        {
            var outgoing = new Dictionary<int, List<(double angle, int edge, int to)>>();
            foreach (var e in g.Edges)
            {
                if (!e.Alive) continue;
                Add(e.A, e.B, e.Id); Add(e.B, e.A, e.Id);
            }
            void Add(int from, int to, int edge)
            {
                if (!outgoing.TryGetValue(from, out var list)) outgoing[from] = list = new List<(double, int, int)>();
                list.Add(((g.P(to) - g.P(from)).Angle, edge, to));
            }
            foreach (var list in outgoing.Values) list.Sort((a, b) => a.angle != b.angle ? a.angle.CompareTo(b.angle) : a.edge.CompareTo(b.edge));
            var visited = new HashSet<long>();
            var faces = new List<(List<(int node, int edge)>, List<(int node, int edge)>)>();
            var nodes = new List<int>(outgoing.Keys); nodes.Sort();
            foreach (int start in nodes)
                foreach (var first in outgoing[start])
                {
                    long key0 = (long)first.edge * 2 + (g.Edges[first.edge].A == start ? 0 : 1);
                    if (visited.Contains(key0)) continue;
                    var cycle = new List<(int node, int edge)>();
                    int u = start; var h = first; int guard = 0;
                    while (guard++ < 20000)
                    {
                        long key = (long)h.edge * 2 + (g.Edges[h.edge].A == u ? 0 : 1);
                        if (!visited.Add(key)) break;
                        cycle.Add((u, h.edge));
                        int v = h.to; var list = outgoing[v];
                        int back = list.FindIndex(x => x.edge == h.edge && x.to == u);
                        var next = list[(back - 1 + list.Count) % list.Count];
                        u = v; h = next;
                    }
                    // drop dead-end stubs (an edge walked out and straight back)
                    var stack = new List<(int node, int edge)>();
                    foreach (var step in cycle)
                    {
                        if (stack.Count > 0 && stack[stack.Count - 1].edge == step.edge) { stack.RemoveAt(stack.Count - 1); continue; }
                        stack.Add(step);
                    }
                    while (stack.Count > 1 && stack[0].edge == stack[stack.Count - 1].edge) { stack.RemoveAt(stack.Count - 1); stack.RemoveAt(0); }
                    if (stack.Count < 3) stack.Clear();
                    faces.Add((cycle, stack));
                }
            return faces;
        }

        public static CityZone ZoneAt(CityGrowth c, CityPoint p, double redevelop)
        {
            int era = c.Era; var f = c.Field;
            bool core = f.Has(p, CityField.Core), outer = f.Has(p, CityField.Outer);
            if (c.Palace != null && era >= 2 && CityGeometry.Contains(c.Palace, p)) return era >= 5 ? CityZone.Park : CityZone.Palace;
            if (era >= 5 && f.Has(p, CityField.Park)) return CityZone.Park;
            if (era >= 4 && f.Has(p, CityField.Industry) && !core && !outer) return CityZone.Industry;
            if (era >= 5 && !core && CityPoint.Distance(p, c.CbdCentre) < c.CbdRadius) return CityZone.Cbd;
            if (era >= 4 && f.Has(p, CityField.Grid)) return era >= 5 && redevelop < .45 ? CityZone.Mid : CityZone.Grid;
            if (era >= 5 && f.Has(p, CityField.Super)) return CityZone.Slab;
            if (era >= 5 && !f.Has(p, CityField.Ring)) return CityZone.Suburb;
            if (era >= 5 && outer && !core && redevelop < .45) return CityZone.Mid;
            if (era >= 4 && !core && !outer) return CityZone.Mid;
            return CityZone.Old;
        }

        static IEnumerable<List<CityPoint>> Split(List<CityPoint> poly, double target, CityRng rng, int depth)
        {
            double area = Math.Abs(CityGeometry.SignedArea(poly));
            if (area < target * 1.7 || depth > 14) { yield return poly; yield break; }
            CityGeometry.OrientedBox(poly, out var origin, out var axis, out _, out double longSide, out _);
            var m = origin + axis * (longSide * rng.Range(.4, .6));
            foreach (var half in new[] { CityGeometry.ClipHalfPlane(poly, m, axis), CityGeometry.ClipHalfPlane(poly, m, axis * -1) })
                if (half.Count >= 3 && Math.Abs(CityGeometry.SignedArea(half)) > 30)
                    foreach (var piece in Split(half, target, rng, depth + 1)) yield return piece;
        }

        // Houses along the streets of open land and of big blocks. The face of a half-edge is on its left,
        // so this works for holes and for the open land outside the city as well (bounded == false).
        static void Frontage(CityGrowth city, CityLayout layout, List<(int node, int edge)> face, List<CityPoint> poly, bool bounded, Dictionary<long, List<CityPoint>> occupied)
        {
            var g = city.Graph;
            for (int i = 0; i < face.Count; i++)
            {
                var e = g.Edges[face[i].edge];
                if (e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway) continue;
                CityPoint a = g.P(face[i].node), b = g.P(face[(i + 1) % face.Count].node);
                double len = CityPoint.Distance(a, b);
                if (len < 30 || !city.Field.Has(CityPoint.Lerp(a, b, .5), CityField.Urban)) continue;
                CityPoint t = (b - a).Normalized, n = t.Perp;
                var zone = ZoneAt(city, CityPoint.Lerp(a, b, .5) + n * 25, 1);
                if (zone == CityZone.Park || zone == CityZone.Palace) continue;
                double width = zone == CityZone.Industry ? 40 : zone == CityZone.Suburb ? 20 : zone == CityZone.Old ? 12 : 18;
                double depth = zone == CityZone.Industry ? 60 : zone == CityZone.Suburb ? 30 : 24;
                double hw = CityStreetGraph.HalfWidth(e.Class) + .5;
                var rng = new CityRng(CityRng.Hash(city.Site.Seed, face[i].edge, city.Era));
                for (double s = 8; s + width + 8 <= len; s += width + .6)
                {
                    var centre = a + t * (s + width / 2) + n * (hw + depth / 2);
                    if (city.Field.IsBlocked(centre)) continue;
                    var quad = CityGeometry.Quad(centre, t, width / 2, depth / 2);
                    if (poly.Count >= 3 && (bounded ? !CityGeometry.ContainsQuad(poly, quad) : Outside(poly, quad))) continue;
                    if (Crowded(occupied, centre, Math.Min(width, depth) * .9)) continue;
                    var lot = new CityLot { Outline = new List<CityPoint>(quad), Zone = zone, Frontage = true };
                    Houses(lot, rng); layout.Lots.Add(lot);
                }
            }
        }

        static bool Outside(List<CityPoint> poly, CityPoint[] quad)
        {
            foreach (var c in quad) if (CityGeometry.Contains(poly, c)) return true;
            for (int i = 0; i < poly.Count; i++)
                for (int k = 0; k < 4; k++)
                    if (CityGeometry.Intersect(poly[i], poly[(i + 1) % poly.Count], quad[k], quad[(k + 1) % 4], out _, out _)) return true;
            return false;
        }

        // Frontage lots from neighbouring streets must not overlap.
        static bool Crowded(Dictionary<long, List<CityPoint>> occupied, CityPoint c, double spacing)
        {
            int ci = (int)Math.Floor(c.X / 40), cj = (int)Math.Floor(c.Y / 40);
            for (int i = ci - 1; i <= ci + 1; i++)
                for (int j = cj - 1; j <= cj + 1; j++)
                    if (occupied.TryGetValue(((long)i << 32) ^ (uint)j, out var list))
                        foreach (var p in list) if (CityPoint.Distance(p, c) < spacing) return true;
            long key = ((long)ci << 32) ^ (uint)cj;
            if (!occupied.TryGetValue(key, out var mine)) occupied[key] = mine = new List<CityPoint>();
            mine.Add(c);
            return false;
        }

        static void Houses(CityLot lot, CityRng rng)
        {
            var o = lot.Outline;
            void Add(IReadOnlyList<CityPoint> fp, int storeys) { if (fp != null && fp.Count >= 3) lot.Buildings.Add(new CityBuilding { Footprint = new List<CityPoint>(fp).ToArray(), Storeys = storeys }); }
            switch (lot.Zone)
            {
                case CityZone.Old: Add(CityGeometry.Inset(o, _ => .8), 1); break;
                case CityZone.Grid: Add(CityGeometry.Inset(o, _ => 2.5), 3 + (int)(rng.NextDouble() * 2)); break;
                case CityZone.Mid: Add(CityGeometry.Inset(o, _ => 3), 5 + (int)(rng.NextDouble() * 3)); break;
                case CityZone.Palace:
                {
                    var c = CityGeometry.Centroid(o);
                    CityGeometry.OrientedBox(o, out _, out var axis, out _, out double l, out double s);
                    double k = Math.Min(l, s);
                    Add(CityGeometry.Quad(c, axis, k * .32, k * .17), 2);
                    Add(CityGeometry.Quad(c + axis.Perp * (k * .3), axis, k * .2, k * .08), 2);
                    Add(CityGeometry.Quad(c - axis.Perp * (k * .3), axis, k * .2, k * .08), 2);
                    break;
                }
                case CityZone.Industry:
                {
                    CityGeometry.OrientedBox(o, out var origin, out var axis, out var side, out double l, out double s);
                    var c = origin + axis * (l / 2) + side * (s / 2);
                    var q = CityGeometry.Quad(c, axis, l * .36, s * .36);
                    if (CityGeometry.ContainsQuad(o, q)) Add(q, 1 + (int)(rng.NextDouble() * 2)); else Add(CityGeometry.Inset(o, _ => 6), 1);
                    break;
                }
                case CityZone.Cbd:
                {
                    var c = CityGeometry.Centroid(o); double half = rng.Range(16, 26);
                    var q = CityGeometry.Quad(c, new CityPoint(1, 0), half, half);
                    var inner = CityGeometry.Inset(o, _ => 6);
                    if (inner != null && CityGeometry.ContainsQuad(inner, q)) Add(q, 25 + (int)(rng.NextDouble() * 35));
                    else Add(CityGeometry.Inset(o, _ => 4), 12 + (int)(rng.NextDouble() * 10));
                    break;
                }
                case CityZone.Suburb:
                {
                    var c = CityGeometry.Centroid(o);
                    CityGeometry.OrientedBox(o, out _, out var axis, out _, out _, out _);
                    var q = CityGeometry.Quad(c, axis, 6, 7);
                    if (CityGeometry.ContainsQuad(o, q)) Add(q, 2);
                    break;
                }
                case CityZone.Slab: Slabs(lot, rng); break;
            }
        }

        // Residential compounds: parallel slab blocks facing (close to) south, point towers where slabs do not fit.
        static void Slabs(CityLot lot, CityRng rng)
        {
            var inner = CityGeometry.Inset(lot.Outline, _ => 5);
            if (inner == null) return;
            CityGeometry.OrientedBox(inner, out _, out var axis, out _, out _, out _);
            double angle = Math.IEEERemainder(axis.Angle, Math.PI);
            if (Math.Abs(angle) > Math.PI / 2) angle -= Math.Sign(angle) * Math.PI;
            if (Math.Abs(angle) > 35 * Math.PI / 180) angle = Math.Abs(angle) > Math.PI / 4 ? angle - Math.Sign(angle) * Math.PI / 2 : angle;
            if (Math.Abs(angle) > 35 * Math.PI / 180) angle = 0;
            CityPoint u = CityPoint.FromAngle(angle), v = u.Perp;
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var p in inner) { double a = CityPoint.Dot(p, u), b = CityPoint.Dot(p, v); minU = Math.Min(minU, a); maxU = Math.Max(maxU, a); minV = Math.Min(minV, b); maxV = Math.Max(maxV, b); }
            int storeys = 11 + (int)(rng.NextDouble() * 8);
            foreach (var (w, d, gu, gv) in new[] { (40.0, 12.0, 47.0, 29.0), (16.0, 16.0, 26.0, 26.0) })
            {
                for (double b = minV + 4; b + d < maxV; b += gv)
                    for (double a = minU + 4; a + w < maxU; a += gu)
                    {
                        var c = u * (a + w / 2) + v * (b + d / 2);
                        var q = CityGeometry.Quad(c, u, w / 2, d / 2);
                        if (CityGeometry.ContainsQuad(inner, q)) lot.Buildings.Add(new CityBuilding { Footprint = q, Storeys = storeys });
                    }
                if (lot.Buildings.Count >= 3) break;
            }
        }
    }

    public struct CityMetricsReport
    {
        public int Junctions, DeadEnds; public double DeadEndShare, MeanDegree, OrientationEntropy, StreetLength;
        public override string ToString() => $"junctions {Junctions}, dead ends {DeadEndShare:P0}, mean degree {MeanDegree:0.00}, orientation entropy {OrientationEntropy:0.00}, street km {StreetLength / 1000:0.0}";
    }

    // Street-network statistics used to check the growth against real cities (Boeing 2019 orientation entropy etc.).
    public static class CityMetrics
    {
        public static CityMetricsReport Measure(CityStreetGraph g, Func<CityPoint, bool> region = null)
        {
            var r = new CityMetricsReport();
            var bins = new double[36];
            var degree = new Dictionary<int, int>();
            foreach (var e in g.Edges)
            {
                if (!e.Alive || e.Class > StreetClass.Arterial) continue;
                CityPoint a = g.PA(e), b = g.PB(e);
                if (region != null && !region(CityPoint.Lerp(a, b, .5))) continue;
                double len = CityPoint.Distance(a, b); r.StreetLength += len;
                double ang = (b - a).Angle;
                foreach (double x in new[] { ang, ang + Math.PI })
                {
                    double deg = (x * 180 / Math.PI % 360 + 360) % 360;
                    bins[(int)(deg / 10) % 36] += len;
                }
                degree[e.A] = degree.TryGetValue(e.A, out int da) ? da + 1 : 1;
                degree[e.B] = degree.TryGetValue(e.B, out int db) ? db + 1 : 1;
            }
            double total = 0; foreach (double v in bins) total += v;
            foreach (double v in bins) if (v > 0) { double p = v / total; r.OrientationEntropy -= p * Math.Log(p); }
            int sum = 0;
            foreach (var kv in degree)
            {
                int d = g.Degree(kv.Key); if (d == 2) continue;
                r.Junctions++; sum += d; if (d == 1) r.DeadEnds++;
            }
            r.DeadEndShare = r.Junctions == 0 ? 0 : (double)r.DeadEnds / r.Junctions;
            r.MeanDegree = r.Junctions == 0 ? 0 : (double)sum / r.Junctions;
            return r;
        }
    }
}
