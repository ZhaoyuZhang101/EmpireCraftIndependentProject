using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Modern Metropolis Architecture (现代都市建筑 · 交通工具):
    ///   - Residential: mid-rise apartment slabs with balconies & AC units, shophouse terraces with ground-floor stores,
    ///     slim high-rise residential towers, and low rooftop-garden townhouses.
    ///   - Commercial: glass-front convenience streets with awnings & signboards, multi-storey department malls with
    ///     glazed atriums & rooftop billboards, and corner cafés with parasols.
    ///   - Offices: curtain-wall glass towers with stepped crowns, brick-loft creative parks, and a signature CBD spire.
    ///   - Services: supermarkets / logistics depots / multi-storey car parks.
    ///   - Vehicles: compact sedans, city buses, metro / light-rail cars, and an intercity electric train set.
    /// Every prototype keeps the classical lot footprint (front faces -Z), so the surveyed streets stay clear.
    /// </summary>
    public static partial class TownArchitecture
    {
        internal const int ModernVariants = 4;

        const uint MConcrete = 0xc9c4b8, MTile = 0xe8e4da, MBeige = 0xd9c6a4, MBrick = 0xa65f48, MBrickDark = 0x7d4535;
        const uint MGlassDark = 0x35516a, MGlass = 0x6f98b2, MGlassLight = 0x9cc4d8, MSteel = 0x7d868d, MDarkMetal = 0x3a3f45;
        const uint MRoof = 0x8d908e, MRoofDark = 0x6a6d6c, MAsphalt = 0x3c3e40, MWhite = 0xf2f0ea, MGreen = 0x5f9a4e;
        const uint MAwnRed = 0xc8423a, MAwnGreen = 0x3f8f5a, MAwnBlue = 0x2f6aa8, MAwnOrange = 0xe0832c, MSignYellow = 0xf2c14e;
        const uint MSignRed = 0xd33a32, MSignBlue = 0x2c7fd0, MWood = 0x9b6b43, MParasol = 0xeee2c4;

        static readonly Dictionary<(int, int, bool), Mesh> modernBuildings = new Dictionary<(int, int, bool), Mesh>();
        static readonly Mesh[] modernVehicles = new Mesh[9];
        static Mesh trainStationMeshRight, trainStationMeshLeft;
        static Mesh modernCraneBaseMesh, modernCraneBoomMesh, workerHelmetMesh;

        /// <summary>Kinds that keep their historic form as protected heritage landmarks inside a modern city.</summary>
        internal static bool IsHeritageKind(TownBuildingKind kind) =>
            kind == TownBuildingKind.Hall || kind == TownBuildingKind.Watchtower;

        /// <summary>Approximate roof height (metres) of a modern prototype, used for LOD scaling and shadows.</summary>
        internal static float ModernHeight(TownBuildingKind kind, int variant)
        {
            int v = ((variant % ModernVariants) + ModernVariants) % ModernVariants;
            switch (kind)
            {
                case TownBuildingKind.Cottage: return v == 0 ? 6.5f : v == 1 ? 4.1f : v == 2 ? 11.8f : 3.9f;
                case TownBuildingKind.Market: return v == 0 ? 2.9f : v == 1 ? 4.4f : v == 2 ? 2.9f : 4.2f;
                case TownBuildingKind.Workshop: return v == 0 ? 12.2f : v == 1 ? 5.3f : v == 2 ? 16.4f : 9.7f;
                case TownBuildingKind.Granary: return v == 0 ? 2.4f : v == 1 ? 3.6f : v == 2 ? 2.6f : 2.4f;
                default: return 4f;
            }
        }

        static int EffectiveModernVariant(TownBuildingKind kind, int variant, bool suburban)
        {
            int v = ((variant % ModernVariants) + ModernVariants) % ModernVariants;
            if (!suburban) return v;
            // Satellite villages & suburban farmsteads use tasteful low-rise modern townhouses/shops rather than high-rise towers.
            switch (kind)
            {
                case TownBuildingKind.Cottage: return (v & 1) == 0 ? 3 : 1; // RooftopTownhouse or ShopHouseTerrace
                case TownBuildingKind.Workshop: return 1;                   // BrickLoft
                case TownBuildingKind.Market: return (v & 1) == 0 ? 0 : 2;  // ConvenienceStreet or CornerCafe
                default: return 0;                                          // Supermarket
            }
        }

        /// <summary>
        /// Instantiates the modern-metropolis prototype for a lot kind. Returns null for heritage landmarks
        /// (palace hall, watch tower) so the caller keeps the historic culture building.
        /// </summary>
        internal static GameObject ModernBuilding(Transform parent, TownBuildingKind kind, bool simplified, int variant, bool suburban = false)
        {
            var mesh = ModernMesh(kind,simplified,variant,suburban);
            return mesh ? Instance(parent, "Modern " + kind, mesh) : null;
        }

        internal static Mesh ModernMesh(TownBuildingKind kind, bool simplified, int variant, bool suburban = false)
        {
            if (IsHeritageKind(kind)) return null;
            int v = EffectiveModernVariant(kind, variant, suburban);
            var key = ((int)kind, v, simplified);
            if (!modernBuildings.TryGetValue(key, out var mesh) || !mesh)
            {
                var a = new Form(simplified);
                BuildModernInto(a, kind, v);
                mesh = FinishModern(kind,simplified,v,a);
            }
            return mesh;
        }

        static Mesh FinishModern(TownBuildingKind kind,bool simplified,int v,Form form) =>
            modernBuildings[((int)kind,v,simplified)] =
                form.FinishBuilding($"Modern {kind} {(char)('A' + v)}{(simplified ? " · atlas" : " · local")}");

        static void BuildModernInto(Form a, TownBuildingKind kind, int v)
        {
            switch (kind)
            {
                case TownBuildingKind.Cottage:
                    if (v == 0) ApartmentSlab(a, 5);
                    else if (v == 1) ShopHouseTerrace(a);
                    else if (v == 2) ResidentialTower(a, 8);
                    else RooftopTownhouse(a);
                    break;
                case TownBuildingKind.Market:
                    if (v == 0) ConvenienceStreet(a);
                    else if (v == 1) DepartmentMall(a);
                    else if (v == 2) CornerCafe(a);
                    else ConvenienceStreet(a, twoStorey: true);
                    break;
                case TownBuildingKind.Workshop:
                    if (v == 0) GlassOfficeTower(a, 8, MGlass);
                    else if (v == 1) BrickLoft(a);
                    else if (v == 2) CbdSpire(a);
                    else GlassOfficeTower(a, 6, MGlassDark);
                    break;
                case TownBuildingKind.Granary:
                    if (v == 0) Supermarket(a);
                    else if (v == 1) ParkingGarage(a);
                    else if (v == 2) LogisticsDepot(a);
                    else Supermarket(a, MAwnBlue);
                    break;
                default:
                    ApartmentSlab(a, 4);
                    break;
            }
        }

        // ---------------------------------------------------------------- night window glow

        // Night-window generation replays the same facade routines. A
        // simultaneous daytime draft must never write to the night form.
        [System.ThreadStatic] static Form glowSink;
        [System.ThreadStatic] static int glowSeed;
        static readonly Dictionary<(int, int), Mesh> modernGlows = new Dictionary<(int, int), Mesh>();

        static bool GlowLit(float x, float y, float z, float chance = .62f)
        {
            uint h = unchecked((uint)(Mathf.RoundToInt(x * 37f) * 73856093 ^ Mathf.RoundToInt(y * 41f) * 19349663 ^ Mathf.RoundToInt(z * 43f) * 83492791 ^ glowSeed));
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return (h & 1023u) / 1023f < chance;
        }

        static uint GlowColor(float x, float y)
        {
            uint h = unchecked((uint)(Mathf.RoundToInt(x * 29f) * 2654435761u ^ (uint)Mathf.RoundToInt(y * 31f) * 40503u));
            return (h % 7u) switch { 0 => 0xbfe0ffu, 1 => 0xfff3d2u, 2 => 0xffd27au, _ => 0xffe2a0u };
        }

        // Emissive window pane slightly proud of a glazing box (front/back facing ±Z or sides facing ±X).
        static void GlowPane(float x, float y, float z, float w, float h, float d, bool alongX)
        {
            if (glowSink == null || !GlowLit(x, y, z)) return;
            uint c = GlowColor(x + z, y);
            if (alongX) glowSink.Box(x, y + h * .08f, z, w * .86f, h * .84f, d, c);
            else glowSink.Box(x, y + h * .08f, z, w, h * .84f, d * .86f, c);
        }

        // Horizontal lit strips on curtain-wall shafts (random lit office floors).
        static void GlowBands(float cx, float cz, float w, float d, float y0, int floors, float fh, int segFront, int segSide)
        {
            if (glowSink == null) return;
            for (int f = 0; f < floors; f++)
            {
                float y = y0 + f * fh + fh * .26f, h = fh * .48f;
                for (int i = 0; i < segFront; i++)
                {
                    float x = cx - w * .5f + w * (i + .5f) / segFront, ww = w / segFront * .9f;
                    if (GlowLit(x, y, cz - 1f, .55f)) glowSink.Box(x, y, cz - d * .5f - .035f, ww, h, .02f, GlowColor(x, y));
                    if (GlowLit(x, y, cz + 1f, .55f)) glowSink.Box(x, y, cz + d * .5f + .035f, ww, h, .02f, GlowColor(x + 3, y));
                }
                for (int i = 0; i < segSide; i++)
                {
                    float z = cz - d * .5f + d * (i + .5f) / segSide, dd = d / segSide * .9f;
                    if (GlowLit(cx - 1f, y, z, .55f)) glowSink.Box(cx - w * .5f - .035f, y, z, .02f, h, dd, GlowColor(z, y));
                    if (GlowLit(cx + 1f, y, z, .55f)) glowSink.Box(cx + w * .5f + .035f, y, z, .02f, h, dd, GlowColor(z + 5, y));
                }
            }
        }

        /// <summary>Warm/cool lit windows, shopfronts & signboards shown on modern buildings at night.</summary>
        internal static GameObject ModernGlowObject(Transform parent, TownBuildingKind kind, int variant, bool suburban = false)
        {
            if (IsHeritageKind(kind)) return null;
            int v = EffectiveModernVariant(kind, variant, suburban);
            var key = ((int)kind, v);
            if (!modernGlows.TryGetValue(key, out var mesh) || !mesh)
            {
                var sink = new Form(false);
                glowSink = sink;
                glowSeed = (int)kind * 977 + v * 131;
                try { BuildModernInto(new Form(false), kind, v); }
                finally { glowSink = null; }
                mesh = sink.Finish($"Modern {kind} {(char)('A' + v)} · night windows");
                modernGlows[key] = mesh;
            }
            return NightEmissiveObject(parent, "夜间窗灯", mesh);
        }
        // ---------------------------------------------------------------- facade helpers

        // Glazing grid on all four faces of a box from y0..y0+floors*fh. Front is -Z.
        static void WindowGrid(Form a, float cx, float cz, float w, float d, float y0, int floors, float fh,
            int colsFront, int colsSide, uint glass, uint frame, bool sides = true, float winH = .56f)
        {
            int fStep = a.simple ? Mathf.Max(1, floors / 3) : 1;
            for (int f = 0; f < floors; f += fStep)
            {
                float y = y0 + f * fh + fh * .22f;
                float h = a.simple ? fh * Mathf.Min(fStep, floors - f) * .62f : fh * winH;
                int cf = colsFront <= 0 ? 0 : (a.simple ? Mathf.Max(1, colsFront / 2) : colsFront);
                for (int i = 0; i < cf; i++)
                {
                    float x = cx - w * .5f + w * (i + .5f) / cf;
                    float ww = w / cf * (a.simple ? .82f : .62f);
                    a.Box(x, y, cz - d * .5f - .025f, ww, h, .05f, glass);
                    if (!a.simple) a.Box(x, y - .05f, cz - d * .5f - .05f, ww + .06f, .05f, .07f, frame); // sill
                    a.Box(x, y, cz + d * .5f + .025f, ww, h, .05f, glass);
                    GlowPane(x, y, cz - d * .5f - .062f, ww, h, .02f, true);
                    GlowPane(x, y, cz + d * .5f + .062f, ww, h, .02f, true);
                }
                if (!sides) continue;
                int cs = a.simple ? Mathf.Max(1, colsSide / 2) : colsSide;
                for (int i = 0; i < cs; i++)
                {
                    float z = cz - d * .5f + d * (i + .5f) / cs;
                    float dd = d / cs * (a.simple ? .82f : .62f);
                    a.Box(cx - w * .5f - .025f, y, z, .05f, h, dd, glass);
                    a.Box(cx + w * .5f + .025f, y, z, .05f, h, dd, glass);
                    GlowPane(cx - w * .5f - .062f, y, z, .02f, h, dd, false);
                    GlowPane(cx + w * .5f + .062f, y, z, .02f, h, dd, false);
                }
            }
        }

        static void FloorBands(Form a, float cx, float cz, float w, float d, float y0, int floors, float fh, uint band)
        {
            if (a.simple) return;
            for (int f = 1; f < floors; f++)
                a.Box(cx, y0 + f * fh - .04f, cz, w + .06f, .08f, d + .06f, band);
        }

        static void RooftopPlant(Form a, float x, float y, float z, float w, float d)
        {
            a.Box(x, y, z, w, .08f, d, MRoof);
            if (a.simple) return;
            a.Box(x - w * .22f, y + .08f, z + d * .12f, w * .26f, .32f, d * .30f, MSteel); // AC plant
            a.Box(x + w * .20f, y + .08f, z - d * .10f, w * .18f, .55f, d * .18f, MConcrete); // stair core
            a.Round(x + w * .24f, y + .08f, z + d * .26f, .16f, .16f, .48f, 1f, 0x9aa0a4, 8); // water tank
        }

        static void GroundShopfront(Form a, float cx, float zFront, float w, float h, uint awning, uint sign)
        {
            a.Box(cx, .06f, zFront - .04f, w * .92f, h * .72f, .06f, MGlassLight);
            if (glowSink != null)
            {
                // Brightly lit shop window & glowing signboard after dark
                glowSink.Box(cx, .10f, zFront - .085f, w * .86f, h * .64f, .02f, 0xffe9b8);
                glowSink.Box(cx, h * .85f, zFront - .10f, w * .94f, h * .15f, .02f, sign == MWhite ? 0xffffffu : Shade(sign, 40));
            }
            if (!a.simple)
            {
                int mullions = Mathf.Max(2, Mathf.RoundToInt(w / .55f));
                for (int i = 0; i <= mullions; i++)
                    a.Box(cx - w * .46f + w * .92f * i / mullions, .06f, zFront - .08f, .035f, h * .72f + .012f, .04f, MDarkMetal);
                a.Box(cx - w * .30f, .06f, zFront - .09f, w * .18f, h * .66f, .03f, MDarkMetal); // door frame
            }
            // Sloped canvas awning + glowing signboard band
            Taper(a, cx, h * .80f, zFront - .26f, w * .96f, .52f, -.16f, w * .96f, .52f, awning);
            a.Box(cx, h * .84f, zFront - .05f, w * .98f, h * .17f, .07f, sign);
            if (!a.simple)
                for (int i = 0; i < 3; i++)
                    a.Box(cx - w * .30f + i * w * .30f, h * .88f, zFront - .095f, w * .16f, h * .07f, .02f, MWhite);
        }

        // ---------------------------------------------------------------- residential

        static void ApartmentSlab(Form a, int floors)
        {
            const float w = 2.50f, d = 1.96f, cx = -.10f, cz = .22f, fh = 1.25f;
            float h = floors * fh;
            a.Box(cx, 0, cz, w + .14f, .12f, d + .14f, MConcrete);
            a.Box(cx, .12f, cz, w, h, d, MTile);
            // Vertical accent piers in warm beige
            for (int s = -1; s <= 1; s += 2) a.Box(cx + s * (w * .5f - .09f), .12f, cz - d * .5f - .02f, .18f, h, .06f, MBeige);
            WindowGrid(a, cx, cz, w, d, .12f, floors, fh, 3, 2, MGlass, MDarkMetal);
            FloorBands(a, cx, cz, w, d, .12f, floors, fh, MBeige);
            // Projecting balconies with glass rails & AC condensers on the front facade
            if (!a.simple)
                for (int f = 1; f < floors; f++)
                {
                    float y = .12f + f * fh;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float x = cx + s * w * .24f;
                        a.Box(x, y - .05f, cz - d * .5f - .22f, w * .36f, .07f, .40f, MConcrete);
                        a.Box(x, y + .02f, cz - d * .5f - .41f, w * .36f, .30f, .03f, MGlassLight);
                        a.Box(x + s * w * .13f, y + .05f, cz - d * .5f - .34f, .18f, .16f, .10f, MWhite);
                    }
                }
            // Lobby entrance canopy
            a.Box(cx, .12f, cz - d * .5f - .03f, .66f, .74f, .05f, MGlassLight);
            a.Box(cx, .88f, cz - d * .5f - .26f, .92f, .07f, .52f, MDarkMetal);
            RooftopPlant(a, cx, .12f + h, cz, w, d);
        }

        static void ShopHouseTerrace(Form a)
        {
            const float w = 2.56f, d = 2.00f, cx = -.12f, cz = .22f, fh = 1.20f;
            const int floors = 3;
            float groundH = 1.55f;
            float h = groundH + (floors - 1) * fh;
            a.Box(cx, 0, cz, w, h, d, MBrick);
            a.Box(cx, 0, cz, w + .04f, groundH, d + .04f, MConcrete);
            GroundShopfront(a, cx, cz - d * .5f, w, groundH, MAwnOrange, MSignRed);
            WindowGrid(a, cx, cz, w, d, groundH, floors - 1, fh, 3, 2, MGlassDark, MWhite, sides: true, winH: .60f);
            if (!a.simple)
            {
                // White window sills + brick cornice
                for (int f = 0; f < floors - 1; f++)
                    a.Box(cx, groundH + f * fh + fh * .18f, cz - d * .5f - .06f, w * .86f, .05f, .10f, MWhite);
                a.Box(cx, h - .12f, cz, w + .12f, .14f, d + .12f, MBrickDark);
            }
            // Parapet roof terrace with planter boxes
            a.Box(cx, h, cz, w, .08f, d, MRoof);
            for (int s = -1; s <= 1; s += 2) a.Box(cx + s * (w * .5f - .04f), h, cz, .08f, .26f, d, MBrickDark);
            a.Box(cx, h, cz - d * .5f + .04f, w, .26f, .08f, MBrickDark);
            if (!a.simple) a.Box(cx + w * .2f, h + .08f, cz + d * .2f, w * .3f, .22f, d * .25f, MGreen);
        }

        static void ResidentialTower(Form a, int floors)
        {
            const float w = 2.10f, d = 1.86f, cx = -.10f, cz = .24f, fh = 1.22f;
            float h = floors * fh;
            a.Box(cx, 0, cz, w + .5f, 1.5f, d + .3f, MConcrete); // podium
            a.Box(cx, .06f, cz - d * .5f - .14f, w + .4f, 1.25f, .05f, MGlassLight);
            a.Box(cx, 1.5f, cz, w, h, d, 0xd8d5ce);
            WindowGrid(a, cx, cz, w, d, 1.5f, floors, fh, 3, 3, MGlassDark, MDarkMetal, winH: .64f);
            // Continuous wrap-around balcony slabs give the tower its layered silhouette
            if (!a.simple)
                for (int f = 1; f <= floors; f++)
                    a.Box(cx, 1.5f + f * fh - .06f, cz, w + .30f, .06f, d + .30f, MWhite);
            // Crown: stepped mechanical penthouse + red aircraft beacon mast
            a.Box(cx, 1.5f + h, cz, w * .72f, .52f, d * .66f, MSteel);
            a.Box(cx, 1.5f + h + .52f, cz, w * .78f, .06f, d * .72f, MDarkMetal);
            a.Box(cx + w * .2f, 1.5f + h + .58f, cz, .05f, .70f, .05f, MDarkMetal);
            a.Box(cx + w * .2f, 1.5f + h + 1.26f, cz, .09f, .09f, .09f, MSignRed);
        }

        static void RooftopTownhouse(Form a)
        {
            const float w = 2.50f, d = 1.94f, cx = -.10f, cz = .22f, fh = 1.25f;
            a.Box(cx, 0, cz, w + .2f, .08f, d + .2f, MConcrete);
            a.Box(cx - w * .12f, .08f, cz, w * .76f, fh * 2f, d, MWhite);
            a.Box(cx + w * .30f, .08f, cz + d * .1f, w * .40f, fh * 3f, d * .8f, 0x8c7966);  // timber-clad volume
            WindowGrid(a, cx - w * .12f, cz, w * .76f, d, .08f, 2, fh, 2, 2, MGlassLight, MDarkMetal, winH: .70f);
            WindowGrid(a, cx + w * .30f, cz + d * .1f, w * .40f, d * .8f, .08f, 3, fh, 1, 2, MGlassDark, MDarkMetal);
            // Rooftop garden & pergola on the lower volume
            a.Box(cx - w * .12f, .08f + fh * 2f, cz, w * .76f, .10f, d, MGreen);
            if (!a.simple)
            {
                for (int s = -1; s <= 1; s += 2)
                    a.Box(cx - w * .12f + s * w * .30f, .18f + fh * 2f, cz - d * .3f, .05f, .55f, .05f, MWood);
                a.Box(cx - w * .12f, .73f + fh * 2f, cz - d * .3f, w * .66f, .05f, .40f, MWood);
                a.Round(cx - w * .30f, .18f + fh * 2f, cz + d * .2f, .18f, .18f, .38f, .2f, 0x4e8a3e, 6); // shrub
            }
            a.Box(cx + w * .30f, .08f + fh * 3f, cz + d * .1f, w * .44f, .07f, d * .84f, MDarkMetal);
            // Front garden hedge & door
            a.Box(cx - w * .12f, .08f, cz - d * .5f - .04f, .42f, .78f, .05f, MWood);
        }

        // ---------------------------------------------------------------- commercial

        // All four elevations use the same exterior plane. Thin glazing and
        // painted trim need one face each, leaving solids for projecting eaves.
        readonly struct ShopWall
        {
            readonly Form form;
            readonly Vector3 origin, along, outward;

            internal ShopWall(Form form, float x, float z, int sign, bool side = false)
            {
                this.form = form;
                origin = P(x, 0, z);
                along = side ? Vector3.forward : Vector3.right;
                outward = side ? Vector3.right * sign : Vector3.forward * sign;
            }

            internal void Panel(float centre, float y, float width, float height, float relief, uint paint)
            {
                var a = origin + along * (centre - width * .5f) + Vector3.up * y + outward * relief;
                var dx = along * width;
                var up = Vector3.up * height;
                form.Quad(a, a + dx, a + dx + up, a + up, outward, paint);
            }

            internal void Window(float centre, float y, float width, float height, uint glass = MGlassDark)
            {
                if (form.simple)
                {
                    Panel(centre, y, width, height, .012f, glass);
                    return;
                }
                // Recess, transom, mullion and light stone sill. Keep the
                // offsets inside the roof drip line even on the narrow walls.
                Panel(centre, y - .026f, width + .056f, height + .052f, .009f, 0x263439);
                Panel(centre, y, width, height, .014f, glass);
                Panel(centre, y + height * .73f, width, height * .27f, .017f, MGlass);
                Panel(centre, y + height * .69f, width, .024f, .020f, 0xa3aba4);
                Panel(centre, y, .027f, height, .022f, 0xb8bab0);
                Panel(centre, y - .047f, width + .094f, .048f, .026f, 0xc5b79f);
                var centrePoint = origin + along * centre + outward * .021f;
                GlowPane(centrePoint.x, y, centrePoint.z,
                    along.x != 0 ? width : .012f, height, along.x != 0 ? .012f : width, along.x != 0);
            }

            internal void ServiceDoor(float x, float width, uint paint)
            {
                Panel(x, 0, width, .98f, .011f, MDarkMetal);
                Panel(x, .025f, width - .065f, .92f, .016f, paint);
                if (form.simple) return;
                Panel(x, .59f, width - .15f, .238f, .019f, MGlassDark);
                Panel(x + width * .28f, .377f, .036f, .133f, .022f, 0xdec08c);
                Panel(x, .966f, width + .09f, .057f, .026f, 0xae9779);
                for (int i = 0; i < 3; i++)
                    Panel(x, .129f + .072f * i, width - .145f, .026f, .023f, MDarkMetal);
            }
        }

        static void ConvenienceStreet(Form a, bool twoStorey = false)
        {
            const float w = 3.10f, d = 1.94f, cz = .18f, ground = 1.30f;
            float h = twoStorey ? ground + 1.20f : ground + .30f;
            float front = cz - d * .5f, back = cz + d * .5f;
            uint fabric = twoStorey ? 0x486e50u : 0xb64e38u;
            a.Box(0, 0, cz, w, h, d, twoStorey ? MBeige : MTile);
            GroundShopfront(a, -w * .25f, front, w * .48f, ground, fabric, twoStorey ? MWhite : 0xd3a654u);
            GroundShopfront(a, w * .25f, front, w * .48f, ground, 0x346179, 0x527d89);
            // A delivery door and high windows leave floor space for shelves.
            var rear = new ShopWall(a, 0, back, 1);
            rear.Panel(0, 0, w, .22f, .006f, 0x927b65);
            rear.ServiceDoor(-.975f, .48f, 0x45665a);
            for (int i = 0; i < 3; i++) rear.Window(-.285f + i * .667f, .54f, .462f, .49f);
            if (twoStorey)
            {
                var street = new ShopWall(a, 0, front, -1);
                for (int i = 0; i < 4; i++)
                {
                    float x = (i - 1.5f) * w / 4;
                    street.Window(x, 1.60f, .493f, .715f);
                    rear.Window(x, 1.60f, .493f, .715f);
                }
                if (!a.simple) a.Box(0, 1.291f, cz, w + .064f, .079f, d + .066f, 0x9b7353);
            }
            // Keep the same roof, downpipes and roadside silhouette at both LODs.
            a.Box(0, h, cz, w + .146f, .10f, d + (twoStorey ? .10f : .08f), MRoofDark);
            float board = cz + d * .3f;
            a.Box(0, h + .23f, board, 1.50f, .47f, .065f, 0x395950);
            if (a.simple)
            {
                var facade = new ShopWall(a, 0, front, -1);
                facade.Panel(0, ground * .80f - .16f, 2.962f, .04f, .533f, 0x6d5c48);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                var wall = new ShopWall(a, side * w * .5f, cz, side, true);
                wall.Panel(0, 0, d, .22f, .005f, 0xa9957b);
                for (int i = -1; i <= 1; i++) wall.Window(i * .51f, .60f, .329f, .42f);
                if (twoStorey)
                    for (int i = -1; i <= 1; i += 2) wall.Window(i * .46f, 1.60f, .535f, .715f);
                if (!a.simple)
                {
                    a.Box(side * 1.585f, .18f, back - .11f, .058f, h - .18f, .058f, MSteel);
                    a.Box(side * .57f, h + .10f, board + .055f, .043f, .60f, .045f, MDarkMetal);
                }
                // The produce emblem is readable from either street.
                var sign = new ShopWall(a, 0, board, side);
                sign.Panel(0, h + .285f, 1.39f, .36f, .04f, 0xeaddbb);
                if (a.simple)
                {
                    sign.Panel(0, h + .10f, 1.115f, .13f, .026f, MDarkMetal);
                    continue;
                }
                for (int item = -1; item <= 1; item++)
                {
                    float x = item * .36f;
                    uint fruit = item == 0 ? 0xb44f2bu : item > 0 ? 0xd0902fu : 0x9ea448u;
                    sign.Panel(x, h + .345f, .169f, .138f, .049f, fruit);
                    sign.Panel(x, h + .375f, .214f, .088f, .050f, fruit);
                    sign.Panel(x - .044f, h + .481f, .116f, .057f, .051f, 0x4a7642);
                }
                for (int stripe = -2; stripe <= 2; stripe++)
                {
                    float x = side * w * .25f + stripe * .274f;
                    var p = P(x - .0455f, ground * .80f + .009f, front);
                    var across = Vector3.right * .091f;
                    var tip = p - Vector3.forward * .533f;
                    a.Quad(p, p + across, tip + across, tip, Vector3.up, 0xf0e2c9);
                    a.Quad(tip, tip + across, tip + across - Vector3.up * .169f, tip - Vector3.up * .169f,
                        Vector3.back, 0xf0e2c9);
                }
            }
            if (a.simple) return;
            a.Box(.04f, h + .106f, cz - .13f, 1.68f, .035f, .082f, MSteel);
            for (int i = 0; i < 2; i++)
            {
                float x = -1.06f + i * .49f;
                a.Box(x, h + .1f, cz - .19f, .42f, .217f, .44f, 0xb4b7b2);
                a.Round(x, h + .31f, cz - .19f, .157f, .157f, .037f, 1, MDarkMetal, 8);
                for (int rib = -2; rib <= 2; rib++)
                {
                    var p = P(x + rib * .055f, h + .354f, cz - .307f);
                    var dx = Vector3.right * .019f;
                    var dz = Vector3.forward * .235f;
                    a.Quad(p, p + dx, p + dx + dz, p + dz, Vector3.up, MSteel);
                }
            }
            float machine = w * .445f;
            a.Box(machine, 0, front - .22f, .26f, .59f, .22f, 0x944637);
            var face = new ShopWall(a, machine, front - .33f, -1);
            face.Panel(0, .265f, .208f, .265f, .009f, 0xf3e6bf);
            face.Panel(0, .067f, .178f, .08f, .009f, MDarkMetal);
            for (int i = 0; i < 3; i++)
            {
                face.Panel((i - 1) * .066f, .30f, .042f, .134f, .019f,
                    i == 0 ? 0x598493u : i == 1 ? 0xc55a43u : 0xcdb258u);
                float x = -.9f + i * .3f;
                a.Box(x, 0, front - .22f, .28f, .18f, .228f, MWood);
                a.Box(x, .115f, front - .22f, .285f, .048f, .234f, 0xb88453);
                for (int n = -1; n <= 1; n++)
                    a.Round(x + n * .078f, .18f, front - .22f, .051f, .08f, .067f, .63f,
                        i == 0 ? 0xe4a13du : i == 1 ? 0x70a044u : 0xc74c39u, 5);
            }
        }

        static void DepartmentMall(Form a)
        {
            const float w = 3.20f, d = 2.04f, cz = .18f, fh = 1.30f, h = 3 * fh + .30f;
            const float front = cz - d * .5f, back = cz + d * .5f;
            a.Box(0, 0, cz, w, h, d, 0xe1d6c3);
            var street = new ShopWall(a, 0, front, -1);
            var rear = new ShopWall(a, 0, back, 1);
            rear.Panel(0, 0, w, .244f, .006f, 0x786c5d);
            rear.ServiceDoor(0, .58f, 0x496661);
            for (int side = -1; side <= 1; side += 2)
            {
                // Mount the windows on the exterior wall. Both flanks share
                // the three-storey cornice with the entrance and loading side.
                var wall = new ShopWall(a, side * w * .5f, cz, side, true);
                wall.Panel(0, 0, d, .244f, .006f, 0x786c5d);
                for (int f = 0; f < 3; f++)
                {
                    float y = f * fh + .38f;
                    for (int i = -1; i <= 1; i++) wall.Window(i * .63f, y, .425f, .668f);
                    street.Window(side * 1.03f, y, .786f, .668f);
                    if (f == 0) rear.Window(side * .966f, .53f, .692f, .47f);
                    else
                        for (int i = 0; i < 2; i++) rear.Window(side * (.369f + i * .753f), y, .537f, .668f);
                    if (!a.simple)
                        wall.Panel(0, y + .701f, d, .075f, .007f, 0xbba286);
                }
                if (!a.simple)
                {
                    rear.Panel(side * 1.514f, .244f, .078f, h - .244f, .016f, 0xbba286);
                    street.Panel(side * 1.514f, 0, .078f, h, .016f, 0xbba286);
                }
            }
            a.Box(0, .10f, front - .04f, w * .36f, h - .30f, .08f, MGlassLight);
            for (int f = 1; f <= 3; f++)
            {
                a.Box(0, f * fh - .043f, cz, w + .055f, .085f, d + .058f, 0x596462);
                if (!a.simple) street.Panel(0, f * fh - .043f, 1.18f, .087f, .096f, MDarkMetal);
            }
            if (!a.simple)
            {
                for (int i = -1; i <= 1; i++)
                    street.Panel(i * .52f, .10f, .037f, h - .3f, .101f, MDarkMetal);
                street.Panel(0, 0, .866f, 1.07f, .111f, MDarkMetal);
                for (int side = -1; side <= 1; side += 2)
                    street.Panel(side * .203f, .052f, .363f, .943f, .116f, MGlassDark);
                street.Panel(0, h - .65f, .892f, .202f, .107f, 0xc5a464);
            }
            if (glowSink != null)
                glowSink.Box(0, .14f, front - .124f, w * .32f, h - .40f, .012f, 0xffe3a6);
            a.Box(0, 1.35f, front - .40f, w * .48f, .08f, .80f, 0x345049);
            a.Box(0, h, cz, w + .06f, .10f, d + .06f, MRoofDark);

            // A muted enamel shopping bag, repeated on the service side.
            const float sx = .96f, sy = h + .1f, sz = cz + d * .25f;
            a.Box(sx, sy, sz, .8f, 1.10f, .10f, 0x723e34);
            for (int side = -1; side <= 1; side += 2)
            {
                var panel = new ShopWall(a, sx, sz, side);
                panel.Panel(0, sy + .058f, .68f, .986f, .058f, 0x9e513c);
                panel.Panel(0, sy + .236f, .419f, .438f, .069f, 0xe8cc8b);
                if (a.simple) continue;
                panel.Panel(0, sy + .645f, .256f, .198f, .065f, 0xe8cc8b);
                panel.Panel(0, sy + .669f, .146f, .119f, .077f, 0x9e513c);
                panel.Panel(0, sy + .579f, .418f, .04f, .078f, 0xbf9656);
            }
            if (a.simple) return;
            Taper(a, -.576f, sy, cz, .96f, d * .4f, .28f, .96f, .02f, MGlassLight);
            for (int i = -1; i <= 1; i++)
            {
                var p = P(-.591f + .24f * i, sy + .294f, cz);
                var dx = Vector3.right * .031f;
                for (int side = -1; side <= 1; side += 2)
                {
                    var q = p + P(0, -.28f, side * d * .20f);
                    a.Quad(p, q, q + dx, p + dx, Vector3.up, MDarkMetal);
                }
            }
        }

        static void CornerCafe(Form a)
        {
            const float w = 3f, d = 1.90f, cz = .32f, h = 1.65f;
            const float front = cz - d * .41f, back = cz + d * .41f - .030f;
            a.Box(0, 0, cz - .015f, w * .78f, h - .113f, back - front, 0xe9dcc0);
            var shop = new ShopWall(a, 0, front, -1);
            var rear = new ShopWall(a, 0, back, 1);
            shop.Panel(0, .06f, w * .70f, h * .74f, .071f, MGlass);
            rear.Panel(0, 0, 2.34f, .28f, .006f, 0x94593d);
            rear.ServiceDoor(-.603f, .51f, 0x79533d);
            rear.Window(.399f, .58f, .831f, .625f);
            for (int side = -1; side <= 1; side += 2)
            {
                var wall = new ShopWall(a, side * 1.17f, cz - .015f, side, true);
                wall.Panel(0, 0, back - front, .28f, .006f, 0x94593d);
                for (int i = -1; i <= 1; i += 2)
                    wall.Window(i * .356f, .45f, .452f, .757f);
                if (a.simple) continue;
                wall.Panel(0, 1.31f, back - front, .125f, .013f, 0x44624b);
                rear.Panel(side * 1.086f, 0, .077f, h, .019f, MWood);
                shop.Panel(side * .287f, .04f, .058f, 1.22f, .081f, 0x61432d);
                shop.Panel(side * .78f, .04f, .032f, 1.22f, .081f, 0x61432d);
            }
            // End the sloping canvas before the nearest parasol. The timber
            // cornice is also the floor of the loft, with one exposed top.
            var eave = P(-1.13f, 1.342f, front);
            var lip = eave + P(0, -.134f, -.319f);
            var across = Vector3.right * 2.26f;
            a.Quad(eave, lip, lip + across, eave + across, Vector3.up, 0x385f4d);
            a.Quad(lip, lip + across, lip + across - Vector3.up * .097f, lip - Vector3.up * .097f,
                Vector3.back, 0x284839);
            a.Box(0, 1.364f, front - .025f, w * .60f, .162f, .072f, MWood);
            a.Box(0, h - .113f, cz - .015f, 2.42f, .113f, d * .82f + .03f, 0x674c35);
            float topX = w * .12f, topZ = cz + d * .05f;
            a.Box(topX, h, topZ, w * .48f, 1.15f, d * .62f, MWood);
            for (int side = -1; side <= 1; side += 2)
            {
                var top = new ShopWall(a, topX, topZ + side * d * .31f, side);
                var wall = new ShopWall(a, topX + side * w * .24f, topZ, side, true);
                top.Window(-.343f, h + .26f, .38f, .62f);
                top.Window(.343f, h + .26f, .38f, .62f);
                wall.Window(0, h + .26f, .628f, .62f);
                if (!a.simple)
                    for (int i = -2; i <= 2; i++)
                        top.Panel(i * .048f, h + .087f, .025f, 1.04f, .037f, 0x704830);
            }
            a.Box(topX, h + 1.15f, topZ, w * .52f, .07f, d * .66f, MDarkMetal);
            // Even from the regional street approach the parasols reserve the
            // terrace, keeping the main walls fixed over the same foundation.
            for (int i = -1; i <= 1; i++)
            {
                float x = i * w * .30f, z = cz - d * .5f - .52f;
                a.Box(x, 0, z, .05f, 1.30f, .05f, MDarkMetal);
                var centre = P(x, 1.28f, z);
                var previous = centre + Vector3.right * .34f;
                int count = a.simple ? 4 : 8;
                for (int k = 1; k <= count; k++)
                {
                    float angle = (k % count) * Mathf.PI * 2 / count;
                    var next = centre + P(Mathf.Cos(angle) * .34f, 0, Mathf.Sin(angle) * .34f);
                    uint cloth = (k & 1) == 0 ? MParasol : i == 0 ? 0xbb503eu : 0xdfc590u;
                    a.Tri(centre, previous, next, Vector3.down, MParasol);
                    a.Tri(centre + Vector3.up * .16f, previous, next, Vector3.up, cloth);
                    previous = next;
                }
                if (!a.simple) a.Round(x, 0, z, .17f, .17f, .40f, 1f, MWood, 6);
            }
            if (!a.simple) a.Round(w * .46f, 0, cz - d * .2f, .14f, .14f, .24f, 1f, MConcrete, 6);
            a.Round(w * .46f, a.simple ? 0 : .24f, cz - d * .2f, .24f, .24f, a.simple ? .68f : .44f, .15f, 0x4e8a3e, a.simple ? 4 : 6);
        }

        // ---------------------------------------------------------------- offices

        static void GlassOfficeTower(Form a, int floors, uint glass)
        {
            const float w = 2.30f, d = 1.92f, cx = -.10f, cz = .22f, fh = 1.25f;
            float podiumH = 1.50f, h = floors * fh;
            a.Box(cx, 0, cz, w + .5f, podiumH, d + .2f, MConcrete);
            a.Box(cx, .06f, cz - d * .5f - .12f, w + .4f, podiumH - .16f, .05f, MGlassLight);
            // Curtain-wall shaft: solid glass with steel mullion lines
            a.Box(cx, podiumH, cz, w, h, d, glass);
            GlowBands(cx, cz, w, d, podiumH, floors, fh, 5, 4);
            if (glowSink != null) glowSink.Box(cx, .12f, cz - d * .5f - .17f, w + .3f, podiumH - .3f, .02f, 0xfff0cc);
            if (!a.simple)
            {
                for (int i = 0; i <= 5; i++)
                {
                    float x = cx - w * .5f + w * i / 5f;
                    a.Box(x, podiumH, cz - d * .5f - .02f, .04f, h, .04f, MSteel);
                    a.Box(x, podiumH, cz + d * .5f + .02f, .04f, h, .04f, MSteel);
                }
                for (int i = 0; i <= 4; i++)
                {
                    float z = cz - d * .5f + d * i / 4f;
                    a.Box(cx - w * .5f - .02f, podiumH, z, .04f, h, .04f, MSteel);
                    a.Box(cx + w * .5f + .02f, podiumH, z, .04f, h, .04f, MSteel);
                }
                for (int f = 1; f < floors; f++)
                    a.Box(cx, podiumH + f * fh, cz, w + .05f, .045f, d + .05f, MDarkMetal);
            }
            else FloorBands(a, cx, cz, w, d, podiumH, floors, fh, MDarkMetal);
            // Stepped crown with sky-garden setback & helipad ring
            float top = podiumH + h;
            a.Box(cx, top, cz, w * .80f, .60f, d * .80f, MGlassLight);
            a.Box(cx, top + .60f, cz, w * .86f, .08f, d * .86f, MSteel);
            if (!a.simple)
            {
                a.Round(cx, top + .68f, cz, w * .30f, w * .30f, .03f, 1f, MSignYellow, 12);
                a.Round(cx, top + .70f, cz, w * .25f, w * .25f, .03f, 1f, MDarkMetal, 12);
            }
        }

        // The flue and stair are mirrored as one instance with the facade.
        // Smoke is placed from this socket, in the actual submitted transform.
        internal static readonly Vector3 BrickLoftFlue=new(.826f,5.30f,.812f);

        internal static bool IsBrickLoft(Mesh mesh,bool simplified) =>
            modernBuildings.TryGetValue(((int)TownBuildingKind.Workshop,1,simplified),out var loft) &&
            ReferenceEquals(mesh,loft);

        static void BrickLoft(Form a)
        {
            const float w = 2.70f, d = 1.94f, cx = -.20f, cz = .23f, fh = 1.30f;
            const int floors = 3;
            const float h=floors*fh, front=cz-d*.5f, back=cz+d*.5f;
            const uint brick=0x946453,stone=0xb3aa95,sill=0x71584a,roof=0x626e71;
            a.Box(cx,0,cz,w,h,d,brick);
            // Project each sash on the wall once. Keeping the same openings at
            // both distances avoids the previous two-to-four window jump.
            for(int face=0;face<4;face++)
            {
                bool side=face>=2;
                int sign=(face&1)==0?-1:1;
                float span=side?d:w;
                var wall=side?new ShopWall(a,cx+sign*w*.5f,cz,sign,true):
                    new ShopWall(a,cx,cz+sign*d*.5f,sign);
                int count=side?3:4;
                float bay=span/count;
                wall.Panel(0,0,span,.19f,.032f,0x605952);
                wall.Panel(0,h-.10f,span,.10f,.05f,stone);
                for(int floor=0;floor<floors;floor++)
                {
                    if(floor>0)wall.Panel(0,fh*floor-.057f,span,.089f,.04f,sill);
                    for(int i=0;i<count;i++)
                    {
                        // Entrance and fire stair occupy their own bays.
                        if((face==0 && floor==0 && (i==1 || i==2)) || (face==2 && i==1))continue;
                        float at=(i+.5f)*bay-span*.5f;
                        uint glass=(i+floor+face)%3==0?0x556d71u:0x425861u;
                        wall.Window(at,fh*floor+.29f,bay*.665f,.775f,glass);
                    }
                }
                if(!a.simple)
                    for(int i=0;i<=count;i++)
                        wall.Panel((i/(float)count-.5f)*(span-.076f),.19f,.076f,h-.29f,.031f,0x825846);
            }
            var street=new ShopWall(a,cx,front,-1);
            street.Panel(0,0,1.07f,1.13f,.039f,0x332f2b);
            street.Panel(0,.035f,.95f,1.023f,.045f,0x45615d);
            street.Panel(0,1.115f,1.22f,.09f,.085f,stone);
            street.Panel(0,.74f,.85f,.228f,.055f,0x8da9a8);
            street.Panel(0,.035f,.035f,1.023f,.061f,MDarkMetal);
            var flue=BrickLoftFlue;
            a.Round(flue.x,h,flue.z,.20f,.20f,flue.y-h-.008f,.80f,0x764d40,8);
            var lip=flue+Vector3.right*.122f;
            for(int j=1;j<=8;j++)
            {
                float angle=j*Mathf.PI*.25f;
                var point=flue+P(Mathf.Cos(angle)*.122f,0,Mathf.Sin(angle)*.122f);
                a.Tri(flue,lip,point,Vector3.up,0x292322);
                lip=point;
            }
            if(!a.simple)a.Round(flue.x,flue.y-.148f,flue.z,.188f,.188f,.088f,1,stone,8);
            a.Box(cx-w*.5f-.175f,0,cz,.29f,h,.70f,MDarkMetal);
            var stair=new ShopWall(a,cx-w*.5f-.33f,cz,-1,true);
            for(int f=0;f<floors;f++)stair.Panel(0,f*fh+.24f,.56f,.79f,0,0x637678);
            // Cap both ends of each sawtooth and give its north light a steel
            // transom. The three bays and the stack silhouette stay fixed.
            for (int i = 0; i < 3; i++)
            {
                float l = cx - w * .5f + i * w / 3f, r = l + w / 3f;
                Vector3 lf = P(l, h, cz - d * .5f), rf = P(r, h + .45f, cz - d * .5f), rear = Vector3.forward * d;
                a.Quad(lf,rf,rf+rear,lf+rear,Vector3.up,i==1?0x758082u:roof);
                a.Tri(lf,rf,P(r,h,front),Vector3.back,brick);
                a.Tri(lf+rear,rf+rear,P(r,h,back),Vector3.forward,brick);
                a.Quad(rf,rf+rear,P(r,h,back),P(r,h,front),Vector3.right,0x8ca6a9);
                var light=new ShopWall(a,r,cz,1,true);
                light.Panel(0,h+.391f,d,.059f,.01f,MDarkMetal);
                if(!a.simple)
                {
                    // Standing seams meet the transoms on the sloped panels.
                    for(int rib=1;rib<=5;rib++)
                    {
                        float ratio=rib/6f;
                        light.Panel((ratio-.5f)*d,h,.024f,.391f,.01f,0x526263);
                        var offset=rear*ratio+Vector3.up*.010f;
                        var seam=Vector3.forward*.018f;
                        a.Quad(lf+offset,rf+offset,rf+offset+seam,lf+offset+seam,Vector3.up,0x48545a);
                    }
                    var cap=rf+Vector3.up*.014f;
                    var fold=(lf-rf)*.041f;
                    a.Quad(cap,cap+rear,cap+rear+fold,cap+fold,Vector3.up,0x839394);
                }
            }
        }

        static void CbdSpire(Form a)
        {
            const float w = 2.40f, d = 2.00f, cx = -.10f, cz = .22f, fh = 1.25f;
            float podiumH = 1.60f;
            a.Box(cx, 0, cz, w + .6f, podiumH, d + .3f, MConcrete);
            a.Box(cx, .06f, cz - d * .5f - .16f, w + .5f, podiumH - .16f, .05f, MGlassLight);
            // Three tapering glass tiers
            float y = podiumH;
            int[] floorsPerTier = { 5, 3, 2 };
            float[] scale = { 1f, .80f, .60f };
            for (int t = 0; t < 3; t++)
            {
                float tw = w * scale[t], td = d * scale[t], th = floorsPerTier[t] * fh;
                a.Box(cx, y, cz, tw, th, td, t == 1 ? MGlassDark : MGlass);
                GlowBands(cx, cz, tw, td, y, floorsPerTier[t], fh, 4, 3);
                if (!a.simple)
                {
                    for (int i = 0; i <= 4; i++)
                    {
                        float x = cx - tw * .5f + tw * i / 4f;
                        a.Box(x, y, cz - td * .5f - .02f, .04f, th, .04f, MSteel);
                    }
                    for (int f = 1; f < floorsPerTier[t]; f++)
                        a.Box(cx, y + f * fh, cz, tw + .05f, .045f, td + .05f, MDarkMetal);
                }
                y += th;
                a.Box(cx, y, cz, tw + .10f, .10f, td + .10f, MSteel);
                y += .10f;
            }
            // Iconic antenna spire with beacon
            a.Round(cx, y, cz, .16f, .16f, .40f, .6f, MSteel, 8);
            a.Round(cx, y + .40f, cz, .05f, .05f, 1.70f, .25f, MWhite, 6);
            a.Box(cx, y + 2.05f, cz, .10f, .10f, .10f, MSignRed);
        }

        // ---------------------------------------------------------------- services

        static void Supermarket(Form a, uint brand = MAwnGreen)
        {
            const float w = 3.40f, d = 2.08f, cx = 0f, cz = .16f;
            float h = 2.25f;
            a.Box(cx, 0, cz, w, h, d, 0xd9d6cf);
            a.Box(cx, .06f, cz - d * .5f - .04f, w * .62f, 1.40f, .06f, MGlassLight);
            a.Box(cx, 1.52f, cz - d * .5f - .35f, w * .72f, .07f, .70f, MDarkMetal); // entrance canopy
            a.Box(cx, h - .52f, cz - d * .5f - .05f, w * .82f, .40f, .06f, brand);
            if (!a.simple)
            {
                a.Box(cx, h - .44f, cz - d * .5f - .09f, w * .40f, .22f, .02f, MWhite);
                // Shopping trolley bay
                a.Box(cx + w * .42f, 0, cz - d * .5f - .45f, .40f, .38f, .26f, MSteel);
                a.Box(cx + w * .42f, .38f, cz - d * .5f - .45f, .46f, .05f, .30f, brand);
            }
            a.Box(cx, h, cz, w + .06f, .08f, d + .06f, MRoof);
            if (!a.simple)
                for (int i = -1; i <= 1; i++) a.Box(cx + i * w * .30f, h + .08f, cz + d * .2f, .40f, .26f, .40f, MSteel);
        }

        static void ParkingGarage(Form a)
        {
            const float w = 3.30f, d = 2.06f, cx = 0f, cz = .17f, fh = 1.05f;
            const int decks = 3;
            for (int f = 0; f <= decks; f++)
                a.Box(cx, f * fh, cz, w, .14f, d, MConcrete);
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz += 2)
                    a.Box(cx + ix * w * .45f, 0, cz + iz * d * .42f, .16f, decks * fh, .16f, MConcrete);
            // Spandrel rails & painted ramp core
            for (int f = 1; f <= decks; f++)
            {
                a.Box(cx, f * fh - .50f, cz - d * .5f, w, .36f, .05f, 0xb7b2a6);
                a.Box(cx, f * fh - .50f, cz + d * .5f, w, .36f, .05f, 0xb7b2a6);
            }
            a.Box(cx - w * .5f + .30f, 0, cz, .56f, decks * fh + .5f, d * .38f, MAwnBlue);
            a.Box(cx - w * .5f + .30f, decks * fh + .1f, cz - d * .19f - .03f, .40f, .30f, .02f, MWhite);
            // Parked cars visible on the decks
            if (!a.simple)
                for (int f = 0; f < decks; f++)
                    for (int i = 0; i < 3; i++)
                    {
                        uint c = (uint)((f + i) % 4) switch { 0 => 0xb32f2f, 1 => 0xe7e7e7, 2 => 0x2f4f8f, _ => 0x353535 };
                        a.Box(cx - w * .10f + i * w * .26f, f * fh + .14f, cz - d * .2f, .46f, .24f, .24f, c);
                    }
        }

        static void LogisticsDepot(Form a)
        {
            // The arch, cladding and service door all fit inside the old
            // loading-yard envelope. High lights leave the racks usable.
            const float w = 3.32f, d = 2.04f, cz = .14f, h = 2.05f;
            const float front = cz - d * .5f, back = cz + d * .5f;
            a.Box(0, 0, cz, w, h, d, 0xabb2ae);
            var street = new ShopWall(a, 0, front, -1);
            var rear = new ShopWall(a, 0, back, 1);
            rear.Panel(0, 0, w, .293f, .006f, 0x88614e);
            rear.ServiceDoor(-1.151f, .474f, 0x4d646a);
            for (int side = -1; side <= 1; side += 2)
            {
                var wall = new ShopWall(a, side * w * .5f, cz, side, true);
                wall.Panel(0, 0, d, .293f, .006f, 0x88614e);
                for (int i = -1; i <= 1; i++) wall.Window(i * .638f, 1.347f, .431f, .317f);
                if (a.simple) continue;
                for (int i = 0; i < 4; i++)
                    wall.Panel((i - 1.5f) * .638f, .293f, .06f, h - .293f, .019f, 0x687777);
                wall.Panel(0, 1.805f, d, .104f, .02f, 0x536262);
                rear.Panel(side * 1.604f, 0, .079f, h, .022f, 0x687777);
            }
            for (int i = -2; i <= 2; i++)
            {
                float x = i * .648f;
                rear.Window(x, 1.347f, .445f, .317f);
                street.Panel(x, 0, .569f, 1.492f, .012f, 0x3b454b);
                street.Panel(x, .035f, .497f, 1.405f, .017f, i == 0 ? 0xca913fu : 0x808e93u);
                street.Panel(x, 1.053f, .431f, .175f, .020f, MGlassDark);
                if (a.simple) continue;
                for (int j = 1; j <= 4; j++) street.Panel(x, j * .219f, .494f, .022f, .023f, 0x59696f);
                if (i < 2) rear.Panel(x + .324f, .293f, .046f, h - .293f, .013f, 0x687777);
            }
            street.Panel(0, 1.666f, 1.372f, .23f, .019f, 0x355865);
            if (!a.simple)
            {
                a.Box(0, 1.487f, front - .133f, 3.252f, .068f, .277f, 0x526468);
                for (int i = 0; i < 3; i++)
                    street.Panel(-.344f + i * .344f, 1.724f, .227f, .11f, .026f, 0xd9be79);
                for (int i = 0; i < 2; i++)
                {
                    float x = .935f + i * .296f;
                    rear.Panel(x, .514f, .267f, .312f, .012f, 0x445459);
                    for (int j = 0; j < 3; j++) rear.Panel(x, .551f + j * .088f, .248f, .036f, .019f, MSteel);
                }
            }

            // Close both ends of the barrel vault with fans. Raised standing
            // seams and two translucent strips follow the actual roof facets.
            const float tip = front - .04f, run = d + .08f;
            int ribs = a.simple ? 4 : 8;
            var left = P(-1.70f, h, tip);
            var ridge = P(0, h, tip);
            var length = Vector3.forward * run;
            for (int i = 0; i < ribs; i++)
            {
                float angle = (i + 1) * Mathf.PI / ribs;
                var right = P(-Mathf.Cos(angle) * 1.70f, h + Mathf.Sin(angle) * (a.simple ? .55f : .542f), tip);
                var normal = Vector3.Cross(length, right - left).normalized;
                a.Quad(left, right, right + length, left + length, normal, (i & 1) == 0 ? 0x637574u : 0x6e807fu);
                a.Tri(ridge, left, right, Vector3.back, 0x87928c);
                a.Tri(ridge + length, left + length, right + length, Vector3.forward, 0x87928c);
                if (!a.simple)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        var delta = Vector3.forward * (.052f + j * .65f) + normal * .008f;
                        var across = Vector3.forward * .039f;
                        var p = (i == 0 ? Vector3.Lerp(left, right, .06f) : left) + delta;
                        var q = (i == ribs - 1 ? Vector3.Lerp(right, left, .06f) : right) + delta;
                        a.Quad(p, q, q + across, p + across, normal, 0x435657);
                    }
                    if (i == 2 || i == 5)
                        for (int j = 0; j < 3; j++)
                        {
                            var pane = length * (.071f + .306f * j) + normal * .009f;
                            var u = Vector3.Lerp(left, right, .17f) + pane;
                            var v = Vector3.Lerp(left, right, .84f) + pane;
                            var span = Vector3.forward * .479f;
                            a.Quad(u, v, v + span, u + span, normal, 0x99b6bb);
                        }
                }
                left = right;
            }
            // Same van location at both levels so its parking space doesn't
            // get absorbed into the depot when the camera pulls back.
            float z = front - .55f;
            float baseY = a.simple ? 0 : .056f;
            a.Box(.68f, baseY, z, .90f, .52f - baseY, a.simple ? .42f : .41f, 0xe5dfcd);
            a.Box(.16f, baseY, z, .26f, .40f - baseY, .391f, 0x3e6773);
            if (a.simple) return;
            for (int side = -1; side <= 1; side += 2)
            {
                var van = new ShopWall(a, 0, z + side * .196f, side);
                van.Panel(.137f, .227f, .168f, .122f, .004f, MGlassDark);
                van.Panel(.66f, .199f, .758f, .058f, .013f, 0x3e6773);
                for (int i = 0; i < 2; i++) van.Panel(.158f + i * .766f, 0, .134f, .133f, .014f, MDarkMetal);
            }
        }

        // ---------------------------------------------------------------- vehicles & stations

        internal enum ModernVehicle
        {
            Sedan = 0,
            Bus = 1,
            MetroCar = 2,
            TrainLocomotive = 3,
            TrainCarriage = 4,
            Taxi = 5,
            SedanWhite = 6,
            SedanSilver = 7,
            SedanNavy = 8
        }

        /// <summary>Shared vehicle prototype mesh (front faces +Z, ground at y = 0, length along Z).</summary>
        internal static Mesh ModernVehicleMesh(ModernVehicle kind)
        {
            int i = (int)kind;
            if (modernVehicles[i]) return modernVehicles[i];
            var a = new Form(false);
            switch (kind)
            {
                case ModernVehicle.Sedan: Sedan(a, 0xb5312c); break;
                case ModernVehicle.Taxi: Sedan(a, 0xf0c02c); break;
                case ModernVehicle.SedanWhite: Sedan(a, 0xeaecef); break;
                case ModernVehicle.SedanSilver: Sedan(a, 0x9aa3ad); break;
                case ModernVehicle.SedanNavy: Sedan(a, 0x2c4a78); break;
                case ModernVehicle.Bus: CityBus(a); break;
                case ModernVehicle.MetroCar: MetroCar(a); break;
                case ModernVehicle.TrainLocomotive: Locomotive(a); break;
                case ModernVehicle.TrainCarriage: Carriage(a); break;
            }
            return modernVehicles[i] = a.Finish("Modern vehicle " + kind);
        }

        internal static GameObject ModernVehicleObject(Transform parent, ModernVehicle kind) =>
            Instance(parent, "Vehicle " + kind, ModernVehicleMesh(kind));

        /// <summary>
        /// Shanghai-Station-inspired Grand Terminus Railway Hub (1 unit = 1 real metre):
        ///   - Origin sits on the rail terminus head; +Z faces the city (Forecourt Plaza reaching +23.8m right onto the urban boulevard),
        ///     -Z points down the outgoing intercity double-track mainline.
        ///   - Includes a 4-track crushed-ballast rail yard with buffer stops & catenary gantries, 3 long covered passenger platforms,
        ///     an iconic Shanghai-style Elevated Cross-Track Waiting Hall (跨线高架候车厅), Grand Glazed Headhouse with roof marquee,
        ///     and a full Station Forecourt Plaza (站前广场) with central landscaped green island, asphalt taxi/bus drop-off loop,
        ///     metro/bus transfer shelters & waiting vehicles.
        /// </summary>
        internal static Mesh TrainStationMesh(bool expresswayOnRight = true)
        {
            ref Mesh slot = ref (expresswayOnRight ? ref trainStationMeshRight : ref trainStationMeshLeft);
            if (slot) return slot;
            var a = new Form(false);
            float outDir = expresswayOnRight ? -1f : 1f; // Away from the parallel expressway (+5.8m max toward expressway!)
            const uint MBallast = 0x5d5a55, MGranite = 0xd6d2c7, MGraniteDark = 0xb8b3a6, MPlazaRoad = 0x3b3d40;
            const uint MTreeDark = 0x2f6031, MTreeMid = 0x427a3f, MWater = 0x4c94b8;

            // 1) Multi-track crushed-ballast rail yard apron (z in [-23.0, +1.8], x in [-5.6, +5.6]) + retaining walls
            a.Box(0f, .02f, -10.6f, 11.2f, .08f, 24.8f, MBallast);
            a.Box(-5.72f, .02f, -10.6f, .28f, .52f, 24.8f, MConcrete);
            a.Box(5.72f, .02f, -10.6f, .28f, .52f, 24.8f, MConcrete);

            // 4 parallel steel tracks (inner two match the incoming double-track mainline cleanly) + sleepers + buffer stops
            float[] trackXs = { -3.55f, -1.28f, 1.28f, 3.55f };
            for (int ti = 0; ti < trackXs.Length; ti++)
            {
                float tx = trackXs[ti];
                bool outerTrack = ti == 0 || ti == 3;
                float zBack = outerTrack ? -18.5f : -22.6f;
                float len = 1.4f - zBack;
                float zMid = (1.4f + zBack) * .5f;
                // Rails & dark tie bed
                a.Box(tx, .10f, zMid, .92f, .04f, len, 0x464440);
                a.Box(tx - .34f, .14f, zMid, .08f, .07f, len, MSteel);
                a.Box(tx + .34f, .14f, zMid, .08f, .07f, len, MSteel);
                // Terminal red-and-white buffer stop at z = +1.35m
                a.Box(tx, .12f, 1.35f, 1.05f, .52f, .36f, MDarkMetal);
                a.Box(tx, .46f, 1.15f, 1.12f, .18f, .12f, MSignRed);
                a.Box(tx, .46f, 1.14f, .44f, .16f, .13f, MWhite);
            }
            // Diagonal throat turnout ties blending outer stub tracks smoothly into the double-track mainline (z in [-22.5, -18.2])
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 2.42f, .12f, -19.5f, 2.25f, .05f, .42f, MSteel);
                a.Box(s * 2.05f, .12f, -21.2f, 1.65f, .05f, .42f, MSteel);
            }
            // Overhead steel catenary portal gantries spanning the rail yard throat
            foreach (float gz in new[] { -17.6f, -21.4f })
            {
                a.Box(-5.45f, .10f, gz, .22f, 4.4f, .22f, MSteel);
                a.Box(5.45f, .10f, gz, .22f, 4.4f, .22f, MSteel);
                a.Box(0f, 4.25f, gz, 11.2f, .24f, .22f, MSteel);
                a.Box(0f, 3.85f, gz, 10.8f, .08f, .08f, MDarkMetal);
            }

            // 2) 3 Raised Passenger Platforms (1 central island + 2 side platforms) with bright yellow edges & arched canopies
            void BuildPlatform(float px, float pw, float zStart, float zEnd, bool edgeLeft, bool edgeRight)
            {
                float len = zEnd - zStart;
                float zm = (zStart + zEnd) * .5f;
                a.Box(px, .08f, zm, pw, .44f, len, MConcrete);
                a.Box(px, .52f, zm, pw * .88f, .03f, len * .98f, MTile);
                if (edgeLeft) a.Box(px - pw * .5f + .11f, .52f, zm, .14f, .04f, len * .98f, MSignYellow);
                if (edgeRight) a.Box(px + pw * .5f - .11f, .52f, zm, .14f, .04f, len * .98f, MSignYellow);
                // Steel canopy columns + sweeping translucent glass-and-steel train shed roof
                int cols = 5;
                for (int i = 0; i < cols; i++)
                {
                    float cz = Mathf.Lerp(zStart + 1.4f, zEnd - 1.4f, i / (float)(cols - 1));
                    a.Box(px, .54f, cz, .18f, 2.60f, .18f, MDarkMetal);
                    a.Box(px, 3.06f, cz, pw + .50f, .10f, .16f, MSteel);
                }
                a.Box(px, 3.16f, zm, pw + .58f, .10f, len + .2f, MGlassLight);
                a.Box(px, 3.28f, zm, pw * .42f, .12f, len * .92f, MWhite);
                if (edgeLeft) a.Box(px - pw * .5f - .26f, 3.14f, zm, .08f, .18f, len + .2f, MSignBlue);
                if (edgeRight) a.Box(px + pw * .5f + .26f, 3.14f, zm, .08f, .18f, len + .2f, MSignBlue);
            }
            BuildPlatform(0f, 1.56f, -16.8f, 1.4f, edgeLeft: true, edgeRight: true);
            BuildPlatform(-4.88f, 1.32f, -16.2f, 1.4f, edgeLeft: false, edgeRight: true);
            BuildPlatform(4.88f, 1.32f, -16.2f, 1.4f, edgeLeft: true, edgeRight: false);

            // 3) Iconic Shanghai-Station Elevated Cross-Track Waiting Hall (跨线高架候车厅, z in [-4.8, +1.8], y = 3.2..6.1m)
            a.Box(0f, 3.25f, -1.5f, 12.6f, .36f, 6.4f, MConcrete);
            a.Box(0f, 3.61f, -1.5f, 12.2f, 2.35f, 5.9f, MTile);
            a.Box(0f, 3.85f, -4.48f, 10.6f, 1.75f, .10f, MGlassLight); // South track-facing panoramic glass wall
            a.Box(0f, 5.96f, -1.5f, 12.8f, .24f, 6.6f, MSteel);
            Taper(a, 0f, 6.20f, -1.5f, 9.6f, 4.6f, .62f, 8.2f, 1.8f, MGlassLight); // Vaulted skylight roof
            for (int i = -2; i <= 2; i++)
                a.Box(i * 2.4f, 3.65f, -4.52f, .14f, 2.25f, .12f, MDarkMetal);

            // 4) Grand Shanghai-Station Terminus Headhouse (主站房, z in [+1.6, +8.4], shifted gently toward outer plaza)
            float hx = outDir * 1.15f;
            const float headW = 14.0f, headD = 6.8f, headH = 6.2f, headZ = 5.0f;
            a.Box(hx, .08f, headZ, headW + .6f, .46f, headD + .6f, MConcrete);
            a.Box(hx, .54f, headZ, headW, headH, headD, MTile);
            // Sweeping central glass atrium facade facing the Forecourt Plaza (+Z)
            a.Box(hx, .75f, headZ + headD * .5f + .04f, headW * .62f, headH * .82f, .10f, MGlass);
            for (int i = -3; i <= 3; i++)
                a.Box(hx + i * 1.42f, .54f, headZ + headD * .5f + .08f, .14f, headH * .90f, .12f, MDarkMetal);
            // Twin symmetrical Shanghai-style flank architectural corner towers (钟楼/东西侧楼)
            for (int s = -1; s <= 1; s += 2)
            {
                float tx = hx + s * (headW * .5f - 1.35f);
                a.Box(tx, .54f, headZ + .35f, 2.65f, headH + 1.35f, headD + .45f, MBeige);
                a.Box(tx, 1.80f, headZ + headD * .5f + .60f, 1.65f, 4.4f, .08f, MGlassDark);
                a.Box(tx, headH + 1.89f, headZ + .35f, 2.85f, .24f, headD + .65f, MSteel);
            }
            // Sweeping cantilevered modern roof + vaulted central skylight + iconic glowing blue/white roof marquee!
            a.Box(hx, .54f + headH, headZ + .25f, headW + 1.2f, .28f, headD + 1.2f, MSteel);
            Taper(a, hx, .82f + headH, headZ, headW * .66f, headD * .56f, .78f, headW * .54f, 1.6f, MGlassLight);
            // Glowing Station Marquee facing Forecourt Plaza (+Z)
            a.Box(hx, .86f + headH, headZ + headD * .5f + .38f, 6.4f, 1.15f, .22f, MSignBlue);
            a.Box(hx, 1.16f + headH, headZ + headD * .5f + .51f, 4.6f, .44f, .06f, MWhite);
            // Cantilevered Glass Drop-Off Entrance Portico (落客风雨连廊) projecting onto the plaza loop (z = 8.4 .. 10.8)
            a.Box(hx, 3.10f, headZ + headD * .5f + 1.25f, 7.6f, .18f, 2.55f, MGlassLight);
            a.Box(hx, 3.16f, headZ + headD * .5f + 2.52f, 7.8f, .22f, .14f, MSignBlue);
            for (int s = -1; s <= 1; s++)
                a.Box(hx + s * 3.1f, .54f, headZ + headD * .5f + 2.1f, .20f, 2.56f, .20f, MDarkMetal);

            // 5) Grand Shanghai-Style Station Forecourt Plaza & Transit Interchange (站前广场, z in [+8.2, +20.2])
            // Fits 100% flush south of Station North Boulevard's south curb (z_local = +20.2m = -102.8m world), with ONLY
            // the two asphalt drop-off driveway ramps reaching +22.4m cleanly into the boulevard!
            float xMin = expresswayOnRight ? -10.2f : -5.8f;
            float xMax = expresswayOnRight ? 5.8f : 10.2f;
            float plazaW = xMax - xMin;
            float plazaCx = (xMin + xMax) * .5f;
            // Full pale-granite concourse deck flush with Station North Boulevard south curb (z in [8.2, 20.2])
            a.Box(plazaCx, .03f, 14.2f, plazaW, .08f, 12.2f, MGranite);
            // Decorative dark granite plaza paving bands & central ceremonial axis walk
            a.Box(plazaCx, .11f, 14.2f, plazaW - .5f, .02f, 11.6f, MGraniteDark);
            a.Box(plazaCx, .13f, 14.2f, plazaW - 1.4f, .02f, 10.8f, MGranite);

            // Semicircular Asphalt Taxi & Bus Drop-Off Loop (落客环道) connecting Station North Blvd (+22.4m) -> entrance portico (+10.5m)
            a.Box(hx, .14f, 11.1f, 11.2f, .03f, 2.20f, MPlazaRoad);             // Drop-off drive right in front of portico
            a.Box(hx - 4.7f, .14f, 16.8f, 2.05f, .03f, 11.4f, MPlazaRoad);      // West entry ramp from Station North Blvd
            a.Box(hx + 4.7f, .14f, 16.8f, 2.05f, .03f, 11.4f, MPlazaRoad);      // East exit ramp back to Station North Blvd
            // Direct asphalt slip-road apron connecting drop-off drive smoothly to the parallel Expressway edge!
            float slipX = expresswayOnRight ? (hx + 4.7f + xMax) * .5f : (hx - 4.7f + xMin) * .5f;
            float slipW = Mathf.Max(1.8f, expresswayOnRight ? (xMax - (hx + 3.6f)) : ((hx - 3.6f) - xMin));
            a.Box(slipX, .14f, 11.1f, slipW, .03f, 2.20f, MPlazaRoad);

            // Central Landscaped Green Garden Island & Circular Fountain (上海站南广场风格中心绿岛景观, z = 16.2m)
            a.Box(hx, .14f, 16.2f, 6.8f, .14f, 6.6f, MConcrete);
            a.Box(hx, .28f, 16.2f, 6.2f, .06f, 6.0f, MGreen);
            // Central stone-rimmed circular water fountain / floral centerpiece
            a.Box(hx, .32f, 16.2f, 2.4f, .18f, 2.4f, MTile);
            a.Box(hx, .42f, 16.2f, 1.85f, .10f, 1.85f, MWater);
            a.Box(hx, .50f, 16.2f, .42f, .50f, .42f, MWhite);
            // Ornamental plaza trees framing the central green island & perimeter promenade
            foreach (var tp in new[] {
                new Vector2(hx - 2.3f, 13.9f), new Vector2(hx + 2.3f, 13.9f),
                new Vector2(hx - 2.3f, 18.5f), new Vector2(hx + 2.3f, 18.5f) })
            {
                a.Box(tp.x, .34f, tp.y, .24f, .95f, .24f, MWood);
                a.Box(tp.x, 1.15f, tp.y, 1.25f, .95f, 1.25f, MTreeDark);
                a.Box(tp.x, 1.85f, tp.y, .85f, .58f, .85f, MTreeMid);
            }

            // Outer-side Covered Bus & Metro Interchange Shelters (公交/地铁换乘走廊, strictly clear of Station North Blvd!)
            float hubX = expresswayOnRight ? -8.2f : 8.2f;
            a.Box(hubX, .14f, 14.5f, 2.5f, .18f, 9.6f, MConcrete);
            a.Box(hubX, 2.25f, 14.5f, 2.7f, .12f, 9.0f, MGlassLight);
            a.Box(hubX, 2.30f, 14.5f, 2.8f, .14f, 9.0f, MSignBlue);
            for (int k = -2; k <= 2; k++)
                a.Box(hubX, .32f, 14.5f + k * 2.0f, .14f, 1.95f, .14f, MDarkMetal);
            // Queued city buses & yellow taxis right on the station drop-off bays (bringing the Shanghai hub alive!)
            foreach (float bz in new[] { 13.6f, 18.0f })
            {
                float bx = hx - 4.7f;
                a.Box(bx, .24f, bz, 1.12f, 1.05f, 3.00f, 0x2b7e5c);
                a.Box(bx, .78f, bz, 1.15f, .38f, 2.50f, MGlassLight);
                a.Box(bx, 1.29f, bz, .98f, .12f, 2.70f, MWhite);
            }
            foreach (float tx in new[] { hx - 2.4f, hx + 0.1f, hx + 2.5f })
            {
                a.Box(tx, .22f, 11.1f, 1.75f, .52f, .88f, MSignYellow);
                a.Box(tx, .64f, 11.1f, .98f, .34f, .78f, MGlassLight);
            }

            return slot = a.Finish(expresswayOnRight ? "Shanghai-style train station hub (R)" : "Shanghai-style train station hub (L)");
        }

        internal static GameObject TrainStationObject(Transform parent, string label, bool expresswayOnRight = true) =>
            Instance(parent, string.IsNullOrEmpty(label) ? "火车站" : label, TrainStationMesh(expresswayOnRight));

        /// <summary>
        /// Modern urban construction site base (unit 15.8m x 15.8m footprint): orange-and-white safety perimeter fence,
        /// gravel foundation pad, steel tube scaffolding cage with green dust netting, stacked rebar/timber materials,
        /// and a tall bright-yellow lattice Tower Crane mast (塔吊塔身与脚手架).
        /// </summary>
        internal static GameObject ModernCraneBaseObject(Transform parent)
        {
            if (!modernCraneBaseMesh)
            {
                var a = new Form(false);
                const uint MCraneYellow = 0xf0b822, MCraneDark = 0xc99212, MNetGreen = 0x3b8457, MDirtPad = 0x8f826c;
                // Excavated gravel construction pad
                a.Box(0f, .02f, 0f, 15.2f, .08f, 15.2f, MDirtPad);
                // Perimeter orange-and-white striped safety hoarding fence (施工围挡)
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Box(0f, .10f, s * 7.55f, 15.2f, .72f, .16f, MWhite);
                    a.Box(0f, .46f, s * 7.55f, 15.22f, .20f, .18f, MAwnOrange);
                    a.Box(s * 7.55f, .10f, 0f, .16f, .72f, 15.2f, MWhite);
                    a.Box(s * 7.55f, .46f, 0f, .18f, .20f, 15.22f, MAwnOrange);
                }
                // Steel-frame scaffolding towers & green construction safety netting along 4 corners
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float px = sx * 5.6f, pz = sz * 5.6f;
                    a.Box(px, .10f, pz, .18f, 6.8f, .18f, MSteel);
                    a.Box(px - sx * 1.4f, .10f, pz, .16f, 6.8f, .16f, MSteel);
                    a.Box(px, .10f, pz - sz * 1.4f, .16f, 6.8f, .16f, MSteel);
                    // Green safety mesh panels & horizontal steel ledgers
                    for (int lv = 1; lv <= 3; lv++)
                    {
                        float y = lv * 2.0f;
                        a.Box(px - sx * .7f, y, pz, 1.45f, .12f, .14f, MSteel);
                        a.Box(px, y, pz - sz * .7f, .14f, .12f, 1.45f, MSteel);
                        a.Box(px - sx * .7f, y - 1.5f, pz + sz * .06f, 1.38f, 1.42f, .06f, MNetGreen);
                        a.Box(px + sx * .06f, y - 1.5f, pz - sz * .7f, .06f, 1.42f, 1.38f, MNetGreen);
                    }
                }
                // Material staging area (steel rebar bundles, timber pallets & concrete mixer)
                a.Box(-4.6f, .12f, -5.8f, 3.2f, .48f, 1.3f, MWood);
                a.Box(-1.0f, .12f, -5.9f, 2.8f, .35f, 1.0f, MDarkMetal);
                a.Box(2.4f, .12f, -5.8f, 2.2f, .75f, 1.4f, MConcrete);
                // Bright-yellow Tower Crane foundation & vertical lattice mast (塔吊塔身, height 13.8m at corner (4.4, 4.4))
                const float cx = 4.4f, cz = 4.4f;
                a.Box(cx, .10f, cz, 2.6f, .62f, 2.6f, MConcrete);
                for (int mx = -1; mx <= 1; mx += 2)
                for (int mz = -1; mz <= 1; mz += 2)
                    a.Box(cx + mx * .46f, .72f, cz + mz * .46f, .18f, 13.2f, .18f, MCraneYellow);
                for (int lv = 0; lv < 7; lv++)
                {
                    float y = 1.4f + lv * 1.85f;
                    a.Box(cx, y, cz, 1.08f, .14f, 1.08f, MCraneDark);
                }
                modernCraneBaseMesh = a.Finish("Modern construction scaffold & tower crane mast");
            }
            return Instance(parent, "施工脚手架与塔吊", modernCraneBaseMesh);
        }

        /// <summary>
        /// Rotating yellow Tower Crane upper slewing jib boom, operator cab, concrete counterweight & hanging cable hook
        /// (placed at local (4.4, 13.9, 4.4) inside ModernCraneBaseObject's frame so it smoothly rotates while building!).
        /// </summary>
        internal static GameObject ModernCraneBoomObject(Transform parent)
        {
            if (!modernCraneBoomMesh)
            {
                var a = new Form(false);
                const uint MCraneYellow = 0xf0b822, MCraneDark = 0xc99212;
                // Slewing ring + apex A-frame mast + operator cab
                a.Box(0f, 0f, 0f, 1.25f, .36f, 1.25f, MDarkMetal);
                a.Box(.82f, -.35f, .20f, .86f, 1.15f, 1.05f, MWhite);
                a.Box(.84f, -.12f, .74f, .70f, .64f, .08f, MGlassLight);
                Taper(a, 0f, .36f, 0f, 1.05f, 1.05f, 2.25f, .24f, .24f, MCraneYellow);
                // Main horizontal lattice jib boom (+Z forward 11.2m) & counter-jib (-Z rear 4.4m)
                a.Box(0f, .30f, 3.4f, .68f, .64f, 15.6f, MCraneYellow);
                a.Box(0f, .92f, 3.4f, .26f, .26f, 15.2f, MCraneDark);
                // Rear concrete counterweight blocks
                a.Box(0f, .25f, -3.7f, 1.35f, 1.10f, 1.85f, MConcrete);
                // Stay cables from apex to jib & counter-jib
                a.Beam(P(0f, 2.55f, 0f), P(0f, .95f, 8.8f), .06f, .06f, MDarkMetal);
                a.Beam(P(0f, 2.55f, 0f), P(0f, .95f, -3.8f), .06f, .06f, MDarkMetal);
                // Trolley & vertical steel hoist cable with red-and-yellow crane hook block
                a.Box(0f, -.10f, 6.4f, .76f, .34f, .86f, MSignRed);
                a.Box(0f, -5.2f, 6.4f, .08f, 5.1f, .08f, MDarkMetal);
                a.Box(0f, -5.5f, 6.4f, .44f, .52f, .44f, MSignYellow);
                modernCraneBoomMesh = a.Finish("Modern tower crane slewing boom");
            }
            return Instance(parent, "塔吊吊臂", modernCraneBoomMesh);
        }

        /// <summary>Bright yellow construction safety hard-hat attached to active modern construction workers.</summary>
        internal static GameObject WorkerHardHatObject(Transform parent)
        {
            if (!workerHelmetMesh)
            {
                var a = new Form(false);
                a.Box(0f, 0f, 0f, .30f, .14f, .32f, 0xf5c024);
                a.Box(0f, -.03f, .06f, .34f, .04f, .38f, 0xe0a814);
                workerHelmetMesh = a.Finish("Construction worker hard hat");
            }
            return Instance(parent, "安全帽", workerHelmetMesh);
        }

        static void Wheels(Form a, float halfTrack, float[] zs, float r)
        {
            foreach (float z in zs)
                for (int s = -1; s <= 1; s += 2)
                    a.Box(s * halfTrack, 0, z, .07f, r * 2f, r * 2f, 0x1f1f20);
        }

        static void Sedan(Form a, uint paint)
        {
            a.Box(0, .10f, 0, .46f, .22f, 1.02f, paint);
            Taper(a, 0, .32f, -.02f, .42f, .58f, .18f, .36f, .38f, paint);
            a.Box(0, .34f, -.02f, .43f, .13f, .50f, MGlassDark);
            a.Box(0, .14f, .52f, .40f, .06f, .02f, MWhite);   // headlights
            a.Box(0, .14f, -.52f, .40f, .06f, .02f, MSignRed); // tail lights
            Wheels(a, .21f, new[] { .32f, -.32f }, .10f);
        }

        static void CityBus(Form a)
        {
            a.Box(0, .12f, 0, .56f, .74f, 2.30f, 0x2a8a62);
            a.Box(0, .36f, 0, .58f, .30f, 2.10f, MGlassDark);
            a.Box(0, .80f, 0, .54f, .08f, 2.20f, MWhite);
            a.Box(0, .40f, 1.16f, .50f, .36f, .02f, MGlassLight);
            a.Box(0, .74f, 1.16f, .40f, .08f, .02f, MSignYellow); // route display
            Wheels(a, .25f, new[] { .78f, -.70f }, .12f);
        }

        static void MetroCar(Form a)
        {
            a.Box(0, .16f, 0, .62f, .74f, 2.60f, 0xe9ecef);
            a.Box(0, .42f, 0, .64f, .28f, 2.40f, MGlassDark);
            a.Box(0, .24f, 0, .64f, .08f, 2.56f, 0xd8342c); // livery stripe
            Taper(a, 0, .16f, 1.36f, .62f, .16f, .74f, .62f, .02f, 0xe9ecef);
            a.Box(0, .48f, 1.40f, .54f, .30f, .03f, MGlassDark);
            a.Box(0, .90f, 0, .40f, .04f, 2.20f, MSteel); // roof equipment
            for (int s = -1; s <= 1; s += 2) a.Box(0, 0, s * .9f, .54f, .18f, .50f, MDarkMetal); // bogies
        }

        static void Locomotive(Form a)
        {
            a.Box(0, .20f, -.10f, .70f, .82f, 2.40f, 0xf3f3f1);
            a.Box(0, .30f, -.10f, .72f, .12f, 2.38f, 0x1f5aa6);
            // Aerodynamic high-speed nose
            Taper(a, 0, .20f, 1.40f, .70f, .40f, .82f, .40f, .04f, 0xf3f3f1);
            Taper(a, 0, .68f, 1.32f, .60f, .32f, .30f, .30f, .02f, MGlassDark);
            a.Box(0, .58f, -.10f, .72f, .20f, 2.10f, MGlassDark);
            a.Box(0, 1.02f, -.30f, .06f, .26f, .06f, MDarkMetal); // pantograph
            a.Beam(P(0, 1.28f, -.30f), P(0, 1.28f, .20f), .30f, .03f, MDarkMetal);
            for (int s = -1; s <= 1; s += 2) a.Box(0, 0, s * .85f - .1f, .60f, .22f, .55f, MDarkMetal);
        }

        static void Carriage(Form a)
        {
            a.Box(0, .20f, 0, .70f, .80f, 2.60f, 0xf3f3f1);
            a.Box(0, .30f, 0, .72f, .12f, 2.58f, 0x1f5aa6);
            a.Box(0, .56f, 0, .72f, .22f, 2.40f, MGlassDark);
            a.Box(0, 1.00f, 0, .56f, .04f, 2.40f, MSteel);
            for (int s = -1; s <= 1; s += 2) a.Box(0, 0, s * .95f, .60f, .22f, .55f, MDarkMetal);
        }
    }
}
