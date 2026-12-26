using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// Buildings the town art never needed before the modern stages: terraced houses, walk-up blocks,
    /// slab apartments, towers, factories, warehouses, suburban houses, the railway station and park trees.
    /// Same conventions as TownArchitecture so they share its shader: metres here (the game's models are
    /// scaled up to match), ground at y = 0, centred, front towards -Z, sRGB vertex colours, UV0.x = height.
    /// Meshes are cached by size and storeys so thousands of instances share a few hundred meshes.
    /// </summary>
    internal static partial class CityModernModels
    {
        // UV0.y is a per-face token in CityStreet. Keep UV0.x free for
        // construction reveal. Unmarked meshes include trees and livestock.
        internal const float RoofSurface = -72, ReedSurface = -73;

        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Color32> c = new List<Color32>(); readonly List<int> t = new List<int>();
            readonly List<Vector2> uv = new List<Vector2>();
            public float RoofLine = float.PositiveInfinity;

            // A quad seen from outside; the winding is fixed up from the outward direction.
            public void Face(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 outward, Color32 col, bool reed = false)
            {
                Vector3 normal = Vector3.Cross(b - a, cc - a).normalized;
                if (Vector3.Dot(normal, outward) < 0) { var s = b; b = d; d = s; normal = -normal; }
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(cc); v.Add(d);
                float tag = reed ? ReedSurface : normal.y > .3f && a.y >= RoofLine && b.y >= RoofLine &&
                    cc.y >= RoofLine && d.y >= RoofLine ? RoofSurface : 0;
                for (int k = 0; k < 4; k++) { n.Add(normal); c.Add(col); uv.Add(new Vector2(0,tag)); }
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 cc, Vector3 outward, Color32 col, bool reed = false)
            {
                Vector3 normal = Vector3.Cross(b - a, cc - a).normalized;
                if (Vector3.Dot(normal, outward) < 0) { var s = b; b = cc; cc = s; normal = -normal; }
                int i = v.Count; v.Add(a); v.Add(b); v.Add(cc);
                float tag = reed ? ReedSurface : normal.y > .3f && a.y >= RoofLine && b.y >= RoofLine &&
                    cc.y >= RoofLine ? RoofSurface : 0;
                for (int k = 0; k < 3; k++) { n.Add(normal); c.Add(col); uv.Add(new Vector2(0,tag)); }
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }

            // Box centred on (x, z), from y0 up by h.
            public void Box(float x, float y0, float z, float w, float h, float d, Color32 side, Color32 top)
            {
                float x0 = x - w / 2, x1 = x + w / 2, z0 = z - d / 2, z1 = z + d / 2, y1 = y0 + h;
                Face(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), Vector3.back, side);
                Face(new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.forward, side);
                Face(new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), Vector3.left, side);
                Face(new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), Vector3.right, side);
                Face(new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.up, top);
            }

            // Pitched roof over a w x d rectangle, ridge along X (alongX) or along Z.
            public void Gable(float x, float y0, float z, float w, float d, float rise, bool alongX, Color32 roof, Color32 wall, float eave = .5f)
            {
                float x0 = x - w / 2 - eave, x1 = x + w / 2 + eave, z0 = z - d / 2 - eave, z1 = z + d / 2 + eave, y1 = y0 + rise;
                if (alongX)
                {
                    Face(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y1, z), new Vector3(x0, y1, z), new Vector3(0, .6f, -1), roof);
                    Face(new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z), new Vector3(x0, y1, z), new Vector3(0, .6f, 1), roof);
                    Tri(new Vector3(x0 + eave, y0, z0 + eave), new Vector3(x0 + eave, y0, z1 - eave), new Vector3(x0 + eave, y1, z), Vector3.left, wall);
                    Tri(new Vector3(x1 - eave, y0, z0 + eave), new Vector3(x1 - eave, y0, z1 - eave), new Vector3(x1 - eave, y1, z), Vector3.right, wall);
                }
                else
                {
                    Face(new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x, y1, z1), new Vector3(x, y1, z0), new Vector3(-1, .6f, 0), roof);
                    Face(new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x, y1, z1), new Vector3(x, y1, z0), new Vector3(1, .6f, 0), roof);
                    Tri(new Vector3(x0 + eave, y0, z0 + eave), new Vector3(x1 - eave, y0, z0 + eave), new Vector3(x, y1, z0 + eave), Vector3.back, wall);
                    Tri(new Vector3(x0 + eave, y0, z1 - eave), new Vector3(x1 - eave, y0, z1 - eave), new Vector3(x, y1, z1 - eave), Vector3.forward, wall);
                }
            }

            // A flat panel just proud of a wall facing -Z (front) or +Z (back): windows, doors, bands.
            public void Panel(float x, float y, float zFace, float w, float h, bool front, Color32 col)
            {
                float z = zFace + (front ? -.06f : .06f), x0 = x - w / 2, x1 = x + w / 2;
                Face(new Vector3(x0, y, z), new Vector3(x1, y, z), new Vector3(x1, y + h, z), new Vector3(x0, y + h, z), front ? Vector3.back : Vector3.forward, col);
            }
            public void SidePanel(float xFace, float y, float z, float d, float h, bool left, Color32 col)
            {
                float x = xFace + (left ? -.06f : .06f), z0 = z - d / 2, z1 = z + d / 2;
                Face(new Vector3(x, y, z0), new Vector3(x, y, z1), new Vector3(x, y + h, z1), new Vector3(x, y + h, z0), left ? Vector3.left : Vector3.right, col);
            }

            // Rows of windows on the front and back of a block.
            public void Windows(float w, float d, float y0, int storeys, float storey, float bay, Color32 glass, float margin = 1.2f)
            {
                int bays = Mathf.Max(1, Mathf.FloorToInt((w - margin * 2) / bay));
                float start = -(bays - 1) * bay / 2;
                for (int s = 0; s < storeys; s++)
                    for (int b = 0; b < bays; b++)
                    {
                        float x = start + b * bay, y = y0 + s * storey + storey * .32f;
                        Panel(x, y, -d / 2, bay * .52f, storey * .48f, true, glass);
                        Panel(x, y, d / 2, bay * .52f, storey * .48f, false, glass);
                    }
            }

            public void Prism(float x, float y0, float z, float radius, float h, int sides, Color32 col, Color32 top)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                    Vector3 p0 = new Vector3(x + Mathf.Cos(a0) * radius, y0, z + Mathf.Sin(a0) * radius), p1 = new Vector3(x + Mathf.Cos(a1) * radius, y0, z + Mathf.Sin(a1) * radius);
                    Vector3 mid = new Vector3(Mathf.Cos((a0 + a1) / 2), 0, Mathf.Sin((a0 + a1) / 2));
                    Face(p0, p1, p1 + Vector3.up * h, p0 + Vector3.up * h, mid, col);
                    Tri(new Vector3(x, y0 + h, z), p0 + Vector3.up * h, p1 + Vector3.up * h, Vector3.up, top);
                }
            }

            public void Cone(float x, float y0, float z, float radius, float h, int sides, Color32 col)
            {
                var apex = new Vector3(x, y0 + h, z);
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                    Vector3 p0 = new Vector3(x + Mathf.Cos(a0) * radius, y0, z + Mathf.Sin(a0) * radius), p1 = new Vector3(x + Mathf.Cos(a1) * radius, y0, z + Mathf.Sin(a1) * radius);
                    Tri(p0, p1, apex, new Vector3(Mathf.Cos((a0 + a1) / 2), .5f, Mathf.Sin((a0 + a1) / 2)), col);
                }
            }

            public Mesh Build(string name)
            {
                float top = .01f; foreach (var p in v) top = Mathf.Max(top, p.y);
                for (int i=0;i<v.Count;i++) uv[i]=new Vector2(Mathf.Clamp01(v[i].y / top),uv[i].y);
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0, true);
                return mesh;
            }
        }

        static Color32 C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        static Color32 Dim(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), 255);

        static readonly Color32 Glass = C(0x51677a), GlassBright = C(0x8fb4cf), Concrete = C(0xc9c6bd), RoofGrey = C(0x8b8c8f), RoofFlat = C(0xa6a39b),
            Tile = C(0x9a4f3a), Slate = C(0x5f6670), Door = C(0x5a3d2b), Stone = C(0xb9b2a4), Steel = C(0x8d98a3);
        static readonly Color32[] Curtain = { C(0x6f93b0), C(0x5c7f94), C(0x7fa3a0), C(0x8e9bb3), C(0x4f6f8a) };

        // The modern town keeps something of its culture: materials, roofs and the crowns of its towers.
        public enum ModernStyle { West, East, South, Earth }

        sealed class Look
        {
            public Color32[] Brick, Plaster; public Color32 RoofA, RoofB, Accent; public bool FlatRoofs; public float Eave;
        }

        static readonly Look[] Looks =
        {
            // West: red and brown brick, slate and clay tile, mansards and spires
            new Look { Brick = new[] { C(0xa5573f), C(0xb86a4b), C(0x96624d), C(0xc7a27a), C(0xd9cdb6) }, Plaster = new[] { C(0xe2dccb), C(0xd8c9a8), C(0xcfd3cf), C(0xe6d3bd), C(0xc8bfb0), C(0xdbe0e3) },
                RoofA = C(0x9a4f3a), RoofB = C(0x5f6670), Accent = C(0x2f5d50), Eave = .3f },
            // East: grey brick and white plaster under dark tile with deep eaves, red signboards, tiered tower tops
            new Look { Brick = new[] { C(0x8f9391), C(0x7d8482), C(0xa3a7a2), C(0xb4b0a6), C(0xc9c5b8) }, Plaster = new[] { C(0xe9e6dd), C(0xdcd9cf), C(0xd4d8d6), C(0xe3ddd0), C(0xcfd2cc), C(0xe6e2d6) },
                RoofA = C(0x40454a), RoofB = C(0x565b5e), Accent = C(0xa33a2c), Eave = .9f },
            // South: sand stone and lime wash, flat roofs with parapets, turquoise domes
            new Look { Brick = new[] { C(0xd9c39a), C(0xcdb489), C(0xe6d7b5), C(0xc9a878), C(0xe9dcc0) }, Plaster = new[] { C(0xf0e9d8), C(0xe9dcc0), C(0xf4f0e6), C(0xe2d2b0), C(0xead9b8), C(0xf2ead2) },
                RoofA = C(0xd8c8a4), RoofB = C(0xc9b78f), Accent = C(0x3f8f8f), FlatRoofs = true, Eave = .2f },
            // Earth: ochre and terracotta render, low roofs, painted bands
            new Look { Brick = new[] { C(0xb9793f), C(0xc98f55), C(0xa9683a), C(0xd6a56b), C(0xdcb98a) }, Plaster = new[] { C(0xe0c39a), C(0xd7b07c), C(0xe8d4ae), C(0xcfa06a), C(0xe3c9a0), C(0xd9b88a) },
                RoofA = C(0x8a5a3a), RoofB = C(0x9c7a4e), Accent = C(0xb8452f), FlatRoofs = true, Eave = .4f },
        };

        static readonly HashSet<string> East = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "Huaxia", "Japan", "Manzhou", "Xizang", "Shanhai", "China", "Aosong" };
        static readonly HashSet<string> South = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "India", "Arab", "Kosher", "Persepolis", "Egypt" };
        static readonly HashSet<string> Earth = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "Youmu", "WinterCamp", "Swahili", "Bantu", "Zulu", "Ojibwe", "Aztec" };

        public static ModernStyle StyleOf(string family)
        {
            if (string.IsNullOrWhiteSpace(family)) return ModernStyle.West;
            family = family.Trim();
            if (family.StartsWith("Culture_", System.StringComparison.OrdinalIgnoreCase)) family = family.Substring(8);
            return East.Contains(family) ? ModernStyle.East : South.Contains(family) ? ModernStyle.South : Earth.Contains(family) ? ModernStyle.Earth : ModernStyle.West;
        }

        static readonly Dictionary<long, Mesh> cache = new Dictionary<long, Mesh>();

        public const float RowhouseStorey = 3.1f, MidriseStorey = 3.2f, SlabStorey = 3.0f, TowerStorey = 3.8f;

        public static float HeightOf(CityBuildingKind kind, int storeys) => kind switch
        {
            CityBuildingKind.Rowhouse => storeys * RowhouseStorey + 3,
            CityBuildingKind.Midrise => storeys * MidriseStorey + 1,
            CityBuildingKind.Slab => storeys * SlabStorey + 2.5f,
            CityBuildingKind.Highrise => storeys * TowerStorey + 6,
            CityBuildingKind.Factory => 9 + storeys * 2,
            CityBuildingKind.Warehouse => 8,
            CityBuildingKind.Villa => 8,
            _ => 6
        };

        // A mesh for exactly this size; sizes come from the layout already rounded to a few values.
        public static Mesh Get(CityBuildingKind kind, float width, float depth, int storeys, int variant, string family = null,
            bool detailedDock = false)
        {
            var style = StyleOf(family);
            int w = Mathf.RoundToInt(width * 2), d = Mathf.RoundToInt(depth * 2);
            long key = ((long)kind << 58) | ((long)style << 56) | ((long)(w & 0xfff) << 40) | ((long)(d & 0xfff) << 24) | ((long)(storeys & 0xff) << 8) | (uint)(variant & 0xff);
            if (kind == CityBuildingKind.Warehouse && detailedDock) key |= 1L << 55;
            if (cache.TryGetValue(key, out var mesh) && mesh) return mesh;
            var b = new Builder { RoofLine=2.4f }; var look = Looks[(int)style];
            width = w / 2f; depth = d / 2f;
            switch (kind)
            {
                case CityBuildingKind.Rowhouse: Rowhouse(b, look, style, width, depth, storeys, variant); break;
                case CityBuildingKind.Midrise: Midrise(b, look, style, width, depth, storeys, variant); break;
                case CityBuildingKind.Slab: if (width > depth * 1.6f) Slab(b, look, width, depth, storeys, variant); else PointBlock(b, look, width, depth, storeys, variant); break;
                case CityBuildingKind.Highrise: Tower(b, look, style, width, storeys, variant); break;
                case CityBuildingKind.Factory: Factory(b, look, width, depth, storeys, variant); break;
                case CityBuildingKind.Warehouse: Warehouse(b, look, width, depth, variant,detailedDock); break;
                default: Villa(b, look, style, width, depth, variant); break;
            }
            return cache[key] = b.Build($"City {style} {kind} {width}x{depth} {storeys}f v{variant}");
        }

        // A flat roof with a parapet, or a pitched one, as the culture builds.
        static void Roof(Builder b, Look look, float w, float d, float y, float rise, bool alongX, int v, Color32 wall)
        {
            if (look.FlatRoofs) { b.Box(0, y, 0, w + .3f, .8f, d + .3f, Dim(wall, .93f), look.RoofA); return; }
            b.Gable(0, y, 0, w, d, rise, alongX, v % 2 == 0 ? look.RoofA : look.RoofB, wall, look.Eave);
        }

        // A dome on a drum (octagonal), for the South's skylines.
        static void Dome(Builder b, float y, float radius, Color32 drum, Color32 dome)
        {
            b.Prism(0, y, 0, radius, radius * .5f, 8, drum, dome);
            b.Prism(0, y + radius * .5f, 0, radius * .92f, radius * .35f, 8, dome, dome);
            b.Cone(0, y + radius * .85f, 0, radius * .78f, radius * .75f, 8, dome);
        }

        // Terraced house. West: brick under a pitched roof with a chimney. East: a shophouse with an open
        // shopfront and a signboard under deep eaves. South and Earth: flat-roofed, a tall arched door.
        static void Rowhouse(Builder b, Look look, ModernStyle style, float w, float d, int storeys, int v)
        {
            Color32 wall = style == ModernStyle.West ? look.Brick[v % look.Brick.Length] : v % 2 == 0 ? look.Plaster[v % look.Plaster.Length] : look.Brick[v % look.Brick.Length];
            float h = storeys * RowhouseStorey;
            b.Box(0, 0, 0, w, h, d, wall, RoofGrey);
            Roof(b, look, w, d, h, style == ModernStyle.East ? 2.4f : 3f, true, v, wall);
            if (style == ModernStyle.East)
            {
                b.Panel(0, .2f, -d / 2, w - 1.2f, RowhouseStorey - .9f, true, Dim(Door, .8f));            // open shopfront
                b.Panel(0, RowhouseStorey - .6f, -d / 2 - .1f, w - .8f, .7f, true, look.Accent);            // signboard
                b.Windows(w, d, RowhouseStorey, storeys - 1, RowhouseStorey, 2.6f, Glass, .6f);
                b.Panel(0, .9f, d / 2, w * .5f, 1.4f, false, Glass);
            }
            else
            {
                b.Windows(w, d, 0, storeys, RowhouseStorey, 2.6f, Glass, .6f);
                b.Panel(-w * .28f, 0, -d / 2, 1.1f, look.FlatRoofs ? 2.9f : 2.3f, true, Door);
            }
            if (style == ModernStyle.West) b.Box(w * .3f, h + .8f, d * .12f, .8f, 3f, .8f, Dim(wall, .85f), Dim(wall, .7f));
            if (style == ModernStyle.Earth) b.Panel(0, h - .9f, -d / 2, w, .5f, true, look.Accent);                // painted band
        }

        // Walk-up block of four to nine floors over shops, with balconies and awnings. West: a slate mansard
        // on top. East: signboards along the shop floor. South: a dome on some. Earth: painted bands.
        static void Midrise(Builder b, Look look, ModernStyle style, float w, float d, int storeys, int v)
        {
            Color32 wall = v % 3 == 0 ? look.Brick[(v / 3) % look.Brick.Length] : look.Plaster[v % look.Plaster.Length]; float h = storeys * MidriseStorey;
            bool mansard = style == ModernStyle.West && v % 2 == 0 && storeys >= 5;
            float body = mansard ? h - MidriseStorey : h;
            b.Box(0, 0, 0, w, MidriseStorey, d, Dim(wall, .82f), RoofFlat);
            b.Box(0, MidriseStorey, 0, w, body - MidriseStorey, d, wall, RoofFlat);
            if (mansard) b.Box(0, body, 0, w - 1.2f, MidriseStorey, d - 1.2f, look.RoofB, Dim(look.RoofB, .9f));
            else b.Box(0, h, 0, w + .3f, .9f, d + .3f, Dim(wall, .9f), RoofFlat);                          // parapet
            b.Box(w * .22f, h + (mansard ? 0 : .9f), 0, 4f, 2.6f, 3.5f, Dim(wall, .8f), RoofGrey);          // stair head
            b.Windows(w, d, 0, storeys, MidriseStorey, 3.2f, Glass);
            int bays = Mathf.Max(1, Mathf.FloorToInt((w - 2.4f) / 3.2f)); float start = -(bays - 1) * 3.2f / 2;
            for (int s = 1; s < storeys - (mansard ? 1 : 0); s++)
                for (int i = v % 2; i < bays; i += 2)
                    b.Panel(start + i * 3.2f, s * MidriseStorey + .1f, -d / 2 - .5f, 2.6f, .9f, true, Dim(wall, .74f));   // balconies on alternate bays
            Color32 awning = style == ModernStyle.East ? look.Accent : v % 2 == 0 ? look.Accent : C(0x8a6d3b);
            b.Panel(0, MidriseStorey - .75f, -d / 2 - .7f, w - 1f, .55f, true, awning);                    // awning or signboards over the shops
            int doors = Mathf.Max(1, Mathf.RoundToInt(w / 16));
            for (int i = 0; i < doors; i++) b.Panel(-w / 2 + (i + .5f) * w / doors, 0, -d / 2, 1.6f, 2.4f, true, Door);
            if (style == ModernStyle.South && v % 4 == 0) Dome(b, h + .9f, Mathf.Min(w, d) * .22f, Dim(wall, .95f), look.Accent);
            if (style == ModernStyle.Earth) { b.Panel(0, h - 1.2f, -d / 2, w, .6f, true, look.Accent); b.Panel(0, h - 1.2f, d / 2, w, .6f, false, look.Accent); }
        }

        // Slab apartment block: long, a dozen floors or more, balcony bands on the sunny side, stair cores, tanks on the roof.
        static void Slab(Builder b, Look look, float w, float d, int storeys, int v)
        {
            Color32 wall = look.Plaster[v % look.Plaster.Length]; float h = storeys * SlabStorey;
            b.Box(0, 0, 0, w, h, d, wall, RoofFlat);
            Color32 band = Dim(wall, .78f);
            for (int s = 0; s < storeys; s++)
            {
                float y = s * SlabStorey;
                b.Panel(0, y + 1.0f, -d / 2, w - 2f, 1.5f, true, Glass);                     // balcony glazing
                b.Panel(0, y + .15f, -d / 2 - .25f, w - 1.4f, .75f, true, band);            // balcony front
                b.Panel(0, y + 1.1f, d / 2, w - 3f, 1.2f, false, Glass);
            }
            int cores = Mathf.Max(2, Mathf.RoundToInt(w / 14));
            for (int i = 0; i < cores; i++)
            {
                float x = -w / 2 + (i + .5f) * w / cores;
                b.Box(x, 0, d / 2 + .6f, 2.6f, h + 2.2f, 1.2f, Dim(wall, .9f), RoofGrey);    // stair core on the back
                b.Panel(x, 0, -d / 2 - .3f, .5f, h, true, wall);                            // party wall between flats
            }
            b.Box(-w * .25f, h, 0, 3f, 1.8f, 3f, Concrete, RoofGrey);
            b.Box(w * .25f, h, 0, 3f, 1.8f, 3f, Concrete, RoofGrey);
            b.Box(0, h, 0, w + .3f, .7f, d + .3f, Dim(wall, .9f), RoofFlat);                                // parapet
            b.Panel(0, h - 1.1f, -d / 2 - .3f, w * .3f, .7f, true, look.Accent);                            // the estate's name band
            for (int i = 0; i < cores; i++) b.Box(-w / 2 + (i + .5f) * w / cores, 0, -d / 2 - 1.4f, 3.2f, .25f, 2.2f, Concrete, Concrete);   // entrance canopies' footing
        }

        // Point block: a squarer apartment tower with windows all round.
        static void PointBlock(Builder b, Look look, float w, float d, int storeys, int v)
        {
            Color32 wall = look.Plaster[(v + 2) % look.Plaster.Length]; float h = storeys * SlabStorey;
            b.Box(0, 0, 0, w, h, d, wall, RoofFlat);
            for (int s = 0; s < storeys; s++)
            {
                float y = s * SlabStorey + .9f;
                b.Panel(0, y, -d / 2, w - 2.4f, 1.5f, true, Glass); b.Panel(0, y, d / 2, w - 2.4f, 1.5f, false, Glass);
                b.SidePanel(-w / 2, y, 0, d - 2.4f, 1.5f, true, Glass); b.SidePanel(w / 2, y, 0, d - 2.4f, 1.5f, false, Glass);
            }
            b.Box(0, h, 0, w * .45f, 2.5f, d * .45f, Concrete, RoofGrey);
            foreach (int sx in new[] { -1, 1 }) b.Box(sx * w / 2, 0, 0, .9f, h, d * .3f, Dim(wall, .86f), RoofGrey);   // side ribs
            b.Panel(0, h - 1.4f, -d / 2, w * .6f, .8f, true, look.Accent);
        }

        // Office tower: a podium, a glass shaft with floor bands, and a crown that differs by variant.
        static void Tower(Builder b, Look look, ModernStyle style, float side, int storeys, int v)
        {
            Color32 glass = Curtain[v % Curtain.Length], spandrel = Dim(glass, .72f), frame = v % 2 == 0 ? Concrete : Steel;
            float podium = 4 * TowerStorey, shaft = side * .78f, h = storeys * TowerStorey;
            b.Box(0, 0, 0, side, podium, side, Stone, RoofFlat);
            b.Panel(0, .4f, -side / 2, side - 3f, podium - 1.4f, true, Glass); b.Panel(0, .4f, side / 2, side - 3f, podium - 1.4f, false, Glass);
            int kind = v % 3; float setbackAt = kind == 1 ? h * .72f : h;
            b.Box(0, podium, 0, shaft, setbackAt - podium, shaft, glass, RoofFlat);
            if (kind == 1) b.Box(0, setbackAt, 0, shaft * .7f, h - setbackAt, shaft * .7f, glass, RoofFlat);
            // floor bands every third storey read as storeys from afar without thousands of quads
            for (float y = podium + TowerStorey * 3; y < setbackAt - 1; y += TowerStorey * 3)
            {
                b.Panel(0, y, -shaft / 2, shaft, .9f, true, spandrel); b.Panel(0, y, shaft / 2, shaft, .9f, false, spandrel);
                b.SidePanel(-shaft / 2, y, 0, shaft, .9f, true, spandrel); b.SidePanel(shaft / 2, y, 0, shaft, .9f, false, spandrel);
            }
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    b.Box(sx * shaft / 2, podium, sz * shaft / 2, 1.2f, setbackAt - podium, 1.2f, frame, frame);   // corner piers
            float top = h, crown = kind == 1 ? shaft * .7f : shaft;
            b.Box(0, podium, -side / 2 - 1.5f, side * .5f, .4f, 3f, frame, frame);                                    // entrance canopy
            if (style == ModernStyle.East)
            {
                // a tiered pavilion top: two shrinking storeys under dark hipped caps
                for (int tier = 0; tier < 2; tier++)
                {
                    float sz = crown * (.82f - tier * .26f);
                    b.Box(0, top, 0, sz, 3.4f, sz, tier == 0 ? spandrel : look.Accent, look.RoofA); top += 3.4f;
                    b.Box(0, top, 0, sz + 2.4f, .5f, sz + 2.4f, look.RoofA, look.RoofA); top += .5f;
                }
                b.Cone(0, top, 0, crown * .2f, 4f, 4, look.RoofA); top += 4;
            }
            else if (style == ModernStyle.South) { Dome(b, top, crown * .36f, frame, look.Accent); top += crown * .58f; }
            else if (style == ModernStyle.Earth) { b.Box(0, top, 0, crown + .6f, 1.6f, crown + .6f, look.Accent, RoofFlat); top += 1.6f; }
            else if (kind == 0) { b.Box(0, h, 0, shaft * .5f, 5f, shaft * .5f, frame, RoofGrey); top = h + 5; }
            else if (kind == 2) { b.Box(0, h, 0, shaft * .8f, 3f, shaft * .8f, spandrel, RoofFlat); b.Box(0, h + 3, 0, shaft * .55f, 3f, shaft * .55f, glass, RoofFlat); top = h + 6; }
            if (storeys >= 40) b.Prism(0, top, 0, .5f, storeys * .5f, 4, Steel, Steel);                              // mast
        }

        // Factory: brick shed under a saw-tooth roof with north lights, a loading door and a tall chimney.
        static void Factory(Builder b, Look look, float w, float d, int storeys, int v)
        {
            Color32 wall = look.Brick[v % 3]; float h = 6 + storeys * 2;
            b.Box(0, 0, 0, w, h, d, wall, RoofGrey);
            float pitch=v<6?9f:6.15f+((v-6)%5)*1.317f;
            float crown=v<6?2.6f:1.85f+((v-6)/5)*.402f+(v-6)%5*.074f;
            int teeth = Mathf.Max(2, Mathf.RoundToInt(w / pitch)); float tw = w / teeth;
            for (int i = 0; i < teeth; i++)
            {
                float x0 = -w / 2 + i * tw, x1 = x0 + tw;
                b.Face(new Vector3(x0, h, -d / 2), new Vector3(x0, h, d / 2), new Vector3(x1, h + crown, d / 2), new Vector3(x1, h + crown, -d / 2), new Vector3(-.4f, 1, 0), RoofGrey);
                b.Face(new Vector3(x1, h, -d / 2), new Vector3(x1, h, d / 2), new Vector3(x1, h + crown, d / 2), new Vector3(x1, h + crown, -d / 2), Vector3.right, GlassBright);
                b.Tri(new Vector3(x0, h, -d / 2), new Vector3(x1, h, -d / 2), new Vector3(x1, h + crown, -d / 2), Vector3.back, wall);
                b.Tri(new Vector3(x0, h, d / 2), new Vector3(x1, h, d / 2), new Vector3(x1, h + crown, d / 2), Vector3.forward, wall);
                if(v>=6)
                {
                    int frames=Mathf.Clamp(Mathf.RoundToInt(d/4),2,7);
                    for(int j=1;j<frames;j++)
                        b.Box(x1,h,d*(j/(float)frames-.5f),.117f,crown,.118f,Slate,Steel);
                    b.Box(x1,h+crown-.09f,0,.162f,.155f,d,Slate,Steel);
                }
            }
            // The loading entrance used to be coplanar with a window. Split
            // the run at the opening and retain the upper clerestory there.
            float doorX=-w*.286f,doorWidth=Mathf.Min(4.5f,w*.35f);
            int windows=Mathf.Max(2,Mathf.FloorToInt(w/4.9f));
            for(int i=0;i<windows;i++)
            {
                float x=w*((i+.5f)/windows-.5f),span=w/windows*.66f;
                float sill=Mathf.Abs(x-doorX)<(span+doorWidth)*.5f+.21f?4.96f:1.21f;
                b.Panel(x,sill,-d*.5f,span,h-sill-.62f,true,Glass);
                b.Panel(x,1.21f,d*.5f,span,h-1.83f,false,Glass);
                for(int j=-1;j<=1;j+=2)
                    b.Box(x,sill,j*(d*.5f+.087f),.083f,h-sill-.62f,.069f,Steel,Steel);
            }
            b.Panel(doorX,0,-d*.5f,doorWidth,4.5f,true,Door);
            b.Box(doorX,4.48f,-d*.5f-.171f,doorWidth+.173f,.173f,.377f,Slate,Steel);
            b.Prism(w / 2 - 3f, 0, d / 2 - 3f, 1.5f, h + 16 + (v % 3) * 4, 8, look.Brick[(v + 1) % 3], Dim(look.Brick[0], .5f));
            b.Box(-w / 2 + 4f, h, -d / 2 + 4f, 4f, 3.5f, 4f, Steel, RoofGrey);                               // water tank
        }

        // Warehouse or goods shed: long, low, corrugated roof, big doors.
        static void Warehouse(Builder b, Look look, float w, float d, int v,bool close)
        {
            Color32 wall = v % 2 == 0 ? Concrete : look.Brick[3];
            b.Box(0, 0, 0, w, 5.5f, d, wall, RoofGrey);
            float rise=v<6?2.5f:1.67f+(v-6)%5*.461f;
            b.Gable(0, 5.5f, 0, w, d, rise, true, v % 2 == 0 ? Steel : RoofGrey, wall, .4f);
            int doors = Mathf.Max(1, Mathf.RoundToInt(w / 12));
            for (int i=0;i<doors;i++)
            {
                float x=-w/2+(i+.5f)*w/doors;
                b.Panel(x,0,-d/2,4,4,true,Door);
                if (!close) continue;
                float front=-d*.5f;
                var strip=C(0xd4a553);
                b.Panel(x,.45f,front-.02f,3.64f,3.46f,true,Dim(Steel,.72f));
                for(int row=0;row<6;row++)
                    b.Panel(x,.56f+row*.57f,front-.042f,3.63f,.47f,true,row==4?Glass:Steel);
                b.Box(x,0,front-.18f,5.54f,.37f,.36f,Stone,Concrete);
                b.Box(x,4.17f,front-.19f,4.7f,.19f,.38f,Slate,Steel);
                for(int k=-1;k<=1;k+=2)
                {
                    b.Box(x+k*2,.37f,front-.11f,.26f,3.8f,.22f,Slate,RoofGrey);
                    b.Prism(x+k*2.36f,.37f,front-.177f,.112f,.95f,6,strip,strip);
                    for(int j=0;j<2;j++)
                        b.Prism(x+k*2.36f,.5f+j*.41f,front-.177f,.118f,.175f,6,Slate,Slate);
                }
                for(int row=0;row<4;row++)
                    b.Panel(x+(row-1.5f)*1.04f,4.55f,front,.85f,.53f,true,Glass);
            }
            if (!close) return;
            // Leave the eaves and the surveyed loading line untouched. On both
            // slopes, narrow skylights follow the exact pitch of the shed.
            float extent=d*.5f+.4f;
            int bays=Mathf.Clamp(Mathf.FloorToInt(w/5),1,12);
            float daylight=v<6?.21f:.14f+(v-6)/5*.047f;
            for(int i=0;i<bays;i++)
            {
                float cx=-w*.5f+(i+.5f)*w/bays;
                float cut=w/bays*daylight;
                for(int k=-1;k<=1;k+=2)
                {
                    var u=new Vector3(cx-cut,5.53f+rise*.82f,k*extent*.18f);
                    var v1=new Vector3(cx-cut,5.53f+rise*.356f,k*extent*.644f);
                    var across=new Vector3(cut*2,0,0);
                    b.Face(u,u+across,v1+across,v1,new Vector3(0,1,k*.25f),Glass);
                    for(int rib=0;rib<4;rib++)
                    {
                        var p=Vector3.Lerp(u,v1,rib*.25f)+Vector3.up*.014f;
                        var q=Vector3.Lerp(u,v1,(rib+.86f)*.25f)+Vector3.up*.014f;
                        b.Face(p,p+across,q+across,q,new Vector3(0,1,k*.25f),GlassBright);
                    }
                }
                b.Panel(cx,1.3f,d*.5f,cut*2,1.8f,false,Glass);
            }
            int frames=Mathf.Clamp(Mathf.FloorToInt(d/4),2,15);
            for (int j=0;j<frames;j++)
            for (int k=-1;k<=1;k+=2)
            {
                float z=-d*.5f+(j+.5f)*d/frames;
                b.Box(k*(w*.5f+.07f),0,z-d/frames*.42f,.155f,5.5f,.215f,Dim(wall,.78f),wall);
                b.SidePanel(k*w*.5f,2.73f,z,d/frames*.6f,1.28f,k<0,Glass);
                b.SidePanel(k*(w*.5f+.02f),3.28f,z,d/frames*.6f,.1f,k<0,Steel);
            }
        }

        // Detached suburban house with a garage wing. West: pitched tile or slate. East: white walls, dark
        // tile with deep eaves, a courtyard wall at the front. South: a flat-roofed cube with a wind tower.
        static void Villa(Builder b, Look look, ModernStyle style, float w, float d, int v)
        {
            Color32 wall = look.Plaster[v % look.Plaster.Length], roof = v % 2 == 0 ? look.RoofA : look.RoofB;
            float mw = w * .68f;
            b.Box(-w * .14f, 0, 0, mw, 5.8f, d, wall, roof);
            if (look.FlatRoofs) b.Box(-w * .14f, 5.8f, 0, mw + .3f, .7f, d + .3f, Dim(wall, .93f), roof);
            else b.Gable(-w * .14f, 5.8f, 0, mw, d, style == ModernStyle.East ? 2.1f : 2.6f, v % 3 != 0, roof, wall, look.Eave + .2f);
            b.Box(w * .34f, 0, d * .12f, w * .3f, 2.9f, d * .7f, Dim(wall, .92f), roof);
            b.Panel(w * .34f, 0, d * .12f - d * .35f, w * .22f, 2.2f, true, Door);
            b.Panel(-w * .3f, 0, -d / 2, 1.1f, 2.2f, true, Door);
            b.Panel(-w * .02f, 1f, -d / 2, 1.8f, 1.4f, true, Glass); b.Panel(-w * .3f, 3.6f, -d / 2, 1.5f, 1.3f, true, Glass); b.Panel(-w * .02f, 3.6f, -d / 2, 1.5f, 1.3f, true, Glass);
            b.Panel(-w * .14f, 1f, d / 2, mw * .6f, 1.4f, false, Glass);
            if (style == ModernStyle.East) b.Box(0, 0, -d / 2 - 2.2f, w, 1.9f, .35f, look.Plaster[0], look.RoofA);   // courtyard wall
            if (style == ModernStyle.South) b.Box(-w * .36f, 6.5f, d * .25f, 1.6f, 3.2f, 1.6f, wall, look.RoofA);     // wind tower
            if (style == ModernStyle.West) b.Box(-w * .4f, 6.2f, 0, .7f, 3f, .7f, look.Brick[0], Dim(look.Brick[0], .7f));
        }

        static Mesh station;
        public const float StationWidth = 120, StationDepth = 26;

        // Railway station: a long hall under a curved roof, a clock tower over the entrance, canopies on the track side (+Z).
        public static Mesh Station()
        {
            if (station) return station;
            var b = new Builder { RoofLine=2.4f }; Color32 wall = Looks[0].Brick[4], roof = Slate;
            b.Box(0, 0, 0, StationWidth, 9, StationDepth * .6f, wall, RoofGrey);
            const int ribs = 6; float half = StationDepth * .3f;
            for (int i = 0; i < ribs; i++)
            {
                float a0 = Mathf.PI * i / ribs, a1 = Mathf.PI * (i + 1) / ribs;
                var p0 = new Vector3(0, 9 + Mathf.Sin(a0) * 5.5f, -Mathf.Cos(a0) * half); var p1 = new Vector3(0, 9 + Mathf.Sin(a1) * 5.5f, -Mathf.Cos(a1) * half);
                Vector3 l = Vector3.left * StationWidth / 2, r = Vector3.right * StationWidth / 2;
                b.Face(p0 + l, p0 + r, p1 + r, p1 + l, new Vector3(0, Mathf.Sin((a0 + a1) / 2), -Mathf.Cos((a0 + a1) / 2)), i == 2 || i == 3 ? GlassBright : roof);
            }
            b.Windows(StationWidth, StationDepth * .6f, 1, 1, 7, 6f, Glass, 6f);
            b.Box(0, 0, -StationDepth * .3f - 2f, 16, 13, 6, Dim(wall, .95f), roof);
            b.Panel(0, 0, -StationDepth * .3f - 5f, 6, 6, true, Door);
            b.Box(0, 13, -StationDepth * .3f - 2f, 6, 14, 6, wall, roof);
            b.Gable(0, 27, -StationDepth * .3f - 2f, 6, 6, 4, true, roof, wall, .4f);
            b.Panel(0, 21, -StationDepth * .3f - 5f, 3, 3, true, C(0xf2efe2));
            for (int k = 0; k < 2; k++)
            {
                float z = StationDepth * .3f + 4 + k * 7;
                b.Box(0, 4.2f, z, StationWidth * 1.3f, .35f, 5, Steel, RoofGrey);
                for (float x = -StationWidth * .6f; x <= StationWidth * .6f; x += 12) b.Box(x, 0, z, .4f, 4.2f, .4f, Steel, Steel);
                b.Box(0, 0, z, StationWidth * 1.3f, .9f, 4.2f, Concrete, Stone);
            }
            return station = b.Build("City railway station");
        }

        static readonly Mesh[] trees = new Mesh[3];

        // Park trees: a broadleaf, a tall poplar and a conifer.
        public static Mesh Tree(int variant)
        {
            variant = Mathf.Abs(variant) % trees.Length;
            if (trees[variant]) return trees[variant];
            var b = new Builder(); Color32 trunk = C(0x6b5038);
            Color32 leaf = variant == 0 ? C(0x5f8f4a) : variant == 1 ? C(0x7da358) : C(0x3f6f4b);
            if (variant == 0)
            {
                b.Prism(0, 0, 0, .35f, 3f, 5, trunk, trunk);
                b.Cone(0, 6.2f, 0, 3.6f, 3.4f, 7, leaf); b.Prism(0, 2.6f, 0, 3.6f, 3.6f, 7, Dim(leaf, .86f), leaf);
            }
            else if (variant == 1)
            {
                b.Prism(0, 0, 0, .3f, 2.5f, 5, trunk, trunk);
                b.Prism(0, 2.2f, 0, 1.7f, 6f, 6, Dim(leaf, .88f), leaf); b.Cone(0, 8.2f, 0, 1.7f, 3.2f, 6, leaf);
            }
            else
            {
                b.Prism(0, 0, 0, .3f, 2f, 5, trunk, trunk);
                b.Cone(0, 1.6f, 0, 3f, 4.5f, 7, Dim(leaf, .9f)); b.Cone(0, 4.2f, 0, 2.2f, 4f, 7, leaf); b.Cone(0, 6.6f, 0, 1.3f, 3.2f, 7, leaf);
            }
            return trees[variant] = b.Build("City park tree " + variant);
        }
    }
}
