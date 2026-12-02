using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    // The city as a flat street map (the look of an online map): built-up ground, streets by class, building
    // outlines, walls, rail. Painted into RGBA with alpha 0 where nothing is built, so it can be laid over the
    // terrain. Two levels: the far one shows the built-up area and main roads, the near one every street and house.
    public static class CityMapRaster
    {
        static readonly (byte r, byte g, byte b) Urban = (233, 229, 220), Earth = (226, 211, 182), FieldA = (196, 201, 128), FieldB = (178, 189, 118),
            Park = (197, 231, 201), Track = (203, 184, 146), Path = (214, 198, 165), Wall = (150, 118, 98), Stockade = (110, 84, 60), Rail = (150, 150, 150);

        public static (byte r, byte g, byte b) BuildingColour(CityBuildingKind kind) => kind switch
        {
            CityBuildingKind.Hut or CityBuildingKind.Longhouse or CityBuildingKind.Store => (188, 152, 84),
            CityBuildingKind.Kiln => (190, 120, 84), CityBuildingKind.Pen => (214, 196, 160), CityBuildingKind.Hearth or CityBuildingKind.Totem => (150, 110, 80),
            CityBuildingKind.House or CityBuildingKind.Market or CityBuildingKind.Workshop or CityBuildingKind.Granary => (208, 190, 166),
            CityBuildingKind.Hall or CityBuildingKind.Palace => (198, 164, 122),
            CityBuildingKind.Highrise => (172, 170, 196), CityBuildingKind.Slab => (190, 190, 208),
            CityBuildingKind.Factory or CityBuildingKind.Warehouse => (204, 192, 214),
            _ => (206, 198, 186)
        };

        // The square of ground worth painting: the built-up area with a margin, not the whole growth domain.
        public static double Extent(CityGrowth city)
        {
            double reach = 120; var c = city.Site.Centre;
            foreach (var e in city.Graph.Edges)
            {
                if (!e.Alive || e.Class == StreetClass.Trunk || e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway && e.Era < 5) continue;
                reach = Math.Max(reach, Math.Max(Math.Abs(city.Graph.PA(e).X - c.X), Math.Abs(city.Graph.PA(e).Y - c.Y)));
            }
            foreach (var h in city.Hamlets) reach = Math.Max(reach, Math.Max(Math.Abs(h.Centre.X - c.X), Math.Abs(h.Centre.Y - c.Y)) + h.Radius);
            return Math.Min(city.Site.HalfExtent, reach * 1.12 + 60);
        }

        // RGBA32, row 0 at the south edge (y = centre.y - halfExtent), size x size.
        public static byte[] Render(CityGrowth city, CityLayout layout, int size, double halfExtent, bool detail)
        {
            var img = new byte[size * size * 4];
            var c = city.Site.Centre; double mpp = halfExtent * 2 / size, ox = c.X - halfExtent, oy = c.Y - halfExtent;
            var g = city.Graph;
            void Px(int x, int y, (byte r, byte g, byte b) col, int alpha)
            {
                if (x < 0 || y < 0 || x >= size || y >= size) return;
                int k = (y * size + x) * 4;
                if (alpha >= 255 || img[k + 3] == 0) { img[k] = col.r; img[k + 1] = col.g; img[k + 2] = col.b; img[k + 3] = (byte)Math.Max(alpha, img[k + 3]); return; }
                int a = alpha, ia = 255 - a;
                img[k] = (byte)((col.r * a + img[k] * ia) / 255); img[k + 1] = (byte)((col.g * a + img[k + 1] * ia) / 255); img[k + 2] = (byte)((col.b * a + img[k + 2] * ia) / 255);
                img[k + 3] = (byte)Math.Max(alpha, img[k + 3]);
            }
            var xs = new List<double>();
            void Fill(IReadOnlyList<CityPoint> poly, (byte, byte, byte) col, int alpha = 255)
            {
                double y0 = double.MaxValue, y1 = double.MinValue; foreach (var p in poly) { y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y); }
                int j0 = Math.Max(0, (int)((y0 - oy) / mpp)), j1 = Math.Min(size - 1, (int)((y1 - oy) / mpp) + 1);
                for (int j = j0; j <= j1; j++)
                {
                    double y = oy + (j + .5) * mpp; xs.Clear();
                    for (int a = 0, b = poly.Count - 1; a < poly.Count; b = a++)
                    { var p = poly[a]; var q = poly[b]; if ((p.Y > y) != (q.Y > y)) xs.Add(p.X + (y - p.Y) * (q.X - p.X) / (q.Y - p.Y)); }
                    xs.Sort();
                    for (int n = 0; n + 1 < xs.Count; n += 2)
                        for (int i = Math.Max(0, (int)Math.Ceiling((xs[n] - ox) / mpp - .5)); i <= Math.Min(size - 1, (int)Math.Floor((xs[n + 1] - ox) / mpp - .5)); i++) Px(i, j, col, alpha);
                }
            }
            void Line(CityPoint a, CityPoint b, double halfMetres, (byte, byte, byte) col, double minPx, int alpha = 255)
            {
                double r = Math.Max(minPx, halfMetres / mpp);
                double ax = (a.X - ox) / mpp, ay = (a.Y - oy) / mpp, bx = (b.X - ox) / mpp, by = (b.Y - oy) / mpp;
                int i0 = (int)Math.Floor(Math.Min(ax, bx) - r), i1 = (int)Math.Ceiling(Math.Max(ax, bx) + r), j0 = (int)Math.Floor(Math.Min(ay, by) - r), j1 = (int)Math.Ceiling(Math.Max(ay, by) + r);
                if (i1 < 0 || j1 < 0 || i0 >= size || j0 >= size) return;
                var pa = new CityPoint(ax, ay); var pb = new CityPoint(bx, by);
                for (int j = Math.Max(0, j0); j <= Math.Min(size - 1, j1); j++)
                    for (int i = Math.Max(0, i0); i <= Math.Min(size - 1, i1); i++)
                        if (CityGeometry.SegmentDistance(new CityPoint(i + .5, j + .5), pa, pb, out _) <= r) Px(i, j, col, alpha);
            }
            void Outline(IReadOnlyList<CityPoint> poly, double halfMetres, (byte, byte, byte) col, double minPx)
            {
                for (int i = 0; i < poly.Count; i++) Line(poly[i], poly[(i + 1) % poly.Count], halfMetres, col, minPx);
            }

            // ground: the built-up faces street to street, so no gaps show between streets and lots
            foreach (var face in layout.Ground) Fill(face, Urban, 240);
            foreach (var block in layout.Blocks) Fill(block, Urban, 240);
            int fieldIndex = 0;
            foreach (var lot in layout.Lots)
            {
                if (lot.Zone == CityZone.Park) Fill(lot.Outline, Park);
                else if (lot.Zone == CityZone.Tribe) Fill(lot.Outline, Earth, 245);
                else if (lot.Zone == CityZone.Field) Fill(lot.Outline, fieldIndex++ % 2 == 0 ? FieldA : FieldB, 235);
                else if (lot.Frontage) Fill(lot.Outline, Urban, 240);
            }
            // buildings (near): a flat outline each, a shade darker round the edge
            if (detail)
                foreach (var lot in layout.Lots)
                    foreach (var b in lot.Buildings)
                    {
                        if (b.Kind == CityBuildingKind.Pen || b.Kind == CityBuildingKind.Hearth) { Outline(b.Footprint, .3, BuildingColour(b.Kind), .5); continue; }
                        var col = BuildingColour(b.Kind);
                        Fill(b.Footprint, col);
                        if (mpp < 3.2) Outline(b.Footprint, .35, ((byte)(col.r * .8), (byte)(col.g * .8), (byte)(col.b * .8)), .5);
                    }
            // streets
            bool tracks = city.Era <= 1;
            var order = new[] { StreetClass.Lane, StreetClass.Street, StreetClass.Trunk, StreetClass.Arterial, StreetClass.Expressway };
            (byte, byte, byte) Casing(StreetClass s) => s == StreetClass.Expressway ? ((byte)226, (byte)150, (byte)74) : s >= StreetClass.Arterial ? ((byte)236, (byte)198, (byte)110) : ((byte)214, (byte)214, (byte)214);
            (byte, byte, byte) Body(StreetClass s) => s == StreetClass.Expressway ? ((byte)251, (byte)191, (byte)119) : s >= StreetClass.Arterial ? ((byte)255, (byte)236, (byte)168) : ((byte)255, (byte)255, (byte)255);
            if (tracks)
            {
                foreach (var e in g.Edges)
                    if (e.Alive && (detail || e.Class == StreetClass.Trunk))
                        Line(g.PA(e), g.PB(e), e.Class == StreetClass.Trunk ? 3.2 : 1.5, e.Class == StreetClass.Trunk ? Track : Path, e.Class == StreetClass.Trunk ? 1.0 : .6);
            }
            else
            {
                foreach (var cls in order)
                    foreach (var e in g.Edges)
                        if (e.Alive && e.Class == cls && cls != StreetClass.Lane && (detail || cls >= StreetClass.Trunk))
                            Line(g.PA(e), g.PB(e), CityStreetGraph.HalfWidth(cls) + 2.2, Casing(cls), detail ? 1.1 : 1.5);
                foreach (var cls in order)
                    foreach (var e in g.Edges)
                        if (e.Alive && e.Class == cls && (detail || cls >= StreetClass.Street))
                            Line(g.PA(e), g.PB(e), CityStreetGraph.HalfWidth(cls), Body(cls), cls == StreetClass.Lane ? .55 : cls == StreetClass.Street ? .7 : detail ? .8 : 1.1);
            }
            foreach (var e in g.Edges)
                if (e.Alive && e.Class == StreetClass.Rail) Line(g.PA(e), g.PB(e), 2, Rail, .8);
            // walls and stockades with gaps at the gates
            foreach (var wall in city.Walls)
            {
                if (wall.Demolished || wall.Outline == null) continue;
                bool fence = wall.Era == 0; double gap = fence ? 4.5 : 9;
                for (int i = 0; i < wall.Outline.Count; i++)
                {
                    CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                    double len = CityPoint.Distance(a, b); int n = Math.Max(1, (int)(len / 6));
                    for (int k = 0; k < n; k++)
                    {
                        CityPoint p = CityPoint.Lerp(a, b, (double)k / n), q = CityPoint.Lerp(a, b, (double)(k + 1) / n), mid = CityPoint.Lerp(p, q, .5);
                        bool gate = false; foreach (var gatePoint in wall.Gates) gate |= CityPoint.Distance(mid, gatePoint) < gap;
                        if (!gate) Line(p, q, fence ? 1 : 3.5, fence ? Stockade : Wall, fence ? .8 : 1.3);
                    }
                }
            }
            if (city.Station.HasValue && detail)
            {
                double bearing = double.IsNaN(city.RailBearing) ? 0 : city.RailBearing;
                Fill(CityGeometry.Quad(city.Station.Value + CityPoint.FromAngle(bearing + Math.PI, 22), CityPoint.FromAngle(bearing + Math.PI / 2), 60, 13), (214, 216, 222));
            }
            return img;
        }
    }
}
