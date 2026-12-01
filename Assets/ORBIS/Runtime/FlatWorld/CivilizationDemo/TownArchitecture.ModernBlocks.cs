using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Google-Earth-inspired Modern Metropolis Superblocks (现代都市超级街区 · 15.6m x 15.6m 标块):
    /// Modeled directly from satellite imagery of Xi'an (Ming Wall + surrounding orthogonal metropolis) and Beijing CBD:
    ///   - Continuous impervious urban ground slabs (weathered concrete, plaza pavers, parking bays) so no raw rural
    ///     green grass leaks between buildings.
    ///   - High-density urban fabric: parallel rows of Chinese residential high-rise slabs (行列式板楼小区),
    ///     podium + twin/supertall CBD glass towers (裙楼+摩天楼), grand commercial malls (大型商业综合体),
    ///     dense mid-rise mixed-use perimeter blocks, an iconic orange-track City Stadium (城市体育场), and
    ///     formal tree-and-pond City Parks (城市公园).
    ///   - Subdued satellite-accurate color palette (concrete grays, warm off-whites, deep steel-glass, dark tree canopies)
    ///     with rooftop HVAC/penthouses and matching night illuminated window meshes.
    /// </summary>
    public static partial class TownArchitecture
    {
        internal enum ModernBlockKind
        {
            CbdTwinTowers = 0,
            CbdSpireComplex = 1,
            ResidentialSlabs = 2,
            ResidentialTowers = 3,
            CommercialMall = 4,
            MidRiseUrbanGrid = 5,
            CityStadium = 6,
            CityPark = 7,
            EuropeanCourtyard = 8,
            CivicCampus = 9,
            IndustrialLogistics = 10,
            SuburbanTownhouses = 11,
            SuburbanGreenEdge = 12
        }

        // Subdued Google-Earth satellite palette (calibrated across 100 global metropolises)
        const uint BPadLight = 0xb5b3ac, BPadMid = 0x999b9e, BPadDark = 0x7b7f84, BPadWarm = 0xc1bbb0;
        const uint BWallWhite = 0xdad7cf, BWallWarm = 0xc9c1b2, BWallGray = 0xb4b6b8, BWallSlate = 0x899096;
        const uint BRoofGray = 0x8d9092, BRoofLight = 0xa8aaac, BRoofDark = 0x62676c, BRoofBlue = 0x4b6a84;
        const uint BRoofZinc = 0x7a838c, BRoofTerra = 0x9c624a, BRoofTile = 0x865645, BRoofWarehouse = 0xd7dad9;
        const uint BGlassDeep = 0x2a4054, BGlassSteel = 0x43627a, BGlassBright = 0x6b8fa8;
        const uint BTreeDark = 0x2e5833, BTreeMid = 0x3e6f40, BParkGrass = 0x4b7843, BSuburbLawn = 0x567f48, BParkWater = 0x3b6f8c;
        const uint BTrackOrange = 0xc4633e, BPitchGreen = 0x3f843e, BPenthouse = 0xc8cacb;

        static readonly Dictionary<(int, bool), Mesh> modernBlockMeshes = new Dictionary<(int, bool), Mesh>();
        static readonly Dictionary<int, Mesh> modernBlockGlows = new Dictionary<int, Mesh>();
        static readonly Dictionary<(int, bool, bool, bool), Mesh> modernIntersectionMeshes = new Dictionary<(int, bool, bool, bool), Mesh>();
        static Mesh modernOldTownApronMesh;

        /// <summary>
        /// Clean weathered-asphalt Intersection Deck + 4 corner concrete sidewalk aprons + crisp white zebra crosswalks
        /// (placed at every road crossing at y=0.175m so perpendicular sidewalks & yellow lines NEVER slice across intersections!).
        /// Unit footprint is 2m x 2m (x,z in [-1, 1]); scale X by vertical-road halfWidth and Z by horizontal-road halfWidth.
        /// </summary>
        internal static GameObject ModernIntersectionObject(Transform parent, byte armMask, bool railNS, bool railEW, bool simplified)
        {
            var key = ((int)armMask, railNS, railEW, simplified);
            if (!modernIntersectionMeshes.TryGetValue(key, out var mesh) || !mesh)
            {
                var a = new Form(simplified);
                const float y = .165f;
                const float thick = .024f;
                const uint Asphalt = 0x595c61; // Matches TownMapRoad CityAsphalt weathered charcoal (.35,.36,.38)
                const uint Sidewalk = 0xb7b5ad; // Matches TownMapRoad pale concrete sidewalk (.72,.71,.68)
                const uint Kerb = 0xd2d0c9;
                const uint Paint = 0xe8e8e4;

                // Full weathered asphalt deck spanning the carriageway core (completely covers overlapping road ribbons!)
                a.Box(0f, y, 0f, 1.48f, thick, 1.48f, Asphalt);
                // Smooth extensions under active road arms to join seamlessly with entering asphalt carriageways
                if ((armMask & 1) != 0) a.Box(0f, y, .86f, 1.44f, thick, .28f, Asphalt);
                if ((armMask & 2) != 0) a.Box(0f, y, -.86f, 1.44f, thick, .28f, Asphalt);
                if ((armMask & 4) != 0) a.Box(.86f, y, 0f, .28f, thick, 1.44f, Asphalt);
                if ((armMask & 8) != 0) a.Box(-.86f, y, 0f, .28f, thick, 1.44f, Asphalt);

                // Clean corner concrete sidewalk aprons + raised granite corner kerbs (never blocking car lanes!)
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    a.Box(sx * .865f, y + .006f, sz * .865f, .27f, thick, .27f, Sidewalk);
                    a.Box(sx * .735f, y + .010f, sz * .865f, .032f, thick, .27f, Kerb);
                    a.Box(sx * .865f, y + .010f, sz * .735f, .27f, thick, .032f, Kerb);
                }

                // Close any non-existent arm of a T-junction cleanly with continuous pale concrete sidewalk + kerb
                if ((armMask & 1) == 0)
                {
                    a.Box(0f, y + .006f, .865f, 1.46f, thick, .27f, Sidewalk);
                    a.Box(0f, y + .010f, .735f, 1.46f, thick, .032f, Kerb);
                }
                if ((armMask & 2) == 0)
                {
                    a.Box(0f, y + .006f, -.865f, 1.46f, thick, .27f, Sidewalk);
                    a.Box(0f, y + .010f, -.735f, 1.46f, thick, .032f, Kerb);
                }
                if ((armMask & 4) == 0)
                {
                    a.Box(.865f, y + .006f, 0f, .27f, thick, 1.46f, Sidewalk);
                    a.Box(.735f, y + .010f, 0f, .032f, thick, 1.46f, Kerb);
                }
                if ((armMask & 8) == 0)
                {
                    a.Box(-.865f, y + .006f, 0f, .27f, thick, 1.46f, Sidewalk);
                    a.Box(-.735f, y + .010f, 0f, .032f, thick, 1.46f, Kerb);
                }

                // Crisp white zebra crosswalks & stop bars ONLY at close-up street zoom (!simplified)
                if (!simplified)
                {
                    const int bars = 6;
                    if ((armMask & 1) != 0)
                    {
                        for (int b = 0; b < bars; b++)
                            a.Box(Mathf.Lerp(-.56f, .56f, b / (float)(bars - 1)), y + .026f, .84f, .10f, .006f, .24f, Paint);
                    }
                    if ((armMask & 2) != 0)
                    {
                        for (int b = 0; b < bars; b++)
                            a.Box(Mathf.Lerp(-.56f, .56f, b / (float)(bars - 1)), y + .026f, -.84f, .10f, .006f, .24f, Paint);
                    }
                    if ((armMask & 4) != 0)
                    {
                        for (int b = 0; b < bars; b++)
                            a.Box(.84f, y + .026f, Mathf.Lerp(-.56f, .56f, b / (float)(bars - 1)), .24f, .006f, .10f, Paint);
                    }
                    if ((armMask & 8) != 0)
                    {
                        for (int b = 0; b < bars; b++)
                            a.Box(-.84f, y + .026f, Mathf.Lerp(-.56f, .56f, b / (float)(bars - 1)), .24f, .006f, .10f, Paint);
                    }
                }

                // Embedded steel light-rail grade crossing right across the intersection deck
                if (railNS)
                {
                    a.Box(0f, y + .016f, 0f, .38f, .014f, 1.98f, BPadLight);
                    a.Box(-.11f, y + .030f, 0f, .035f, .008f, 1.98f, 0xcad0d8);
                    a.Box(.11f, y + .030f, 0f, .035f, .008f, 1.98f, 0xcad0d8);
                }
                if (railEW)
                {
                    a.Box(0f, y + .016f, 0f, 1.98f, .014f, .38f, BPadLight);
                    a.Box(0f, y + .030f, -.11f, 1.98f, .008f, .035f, 0xcad0d8);
                    a.Box(0f, y + .030f, .11f, 1.98f, .008f, .035f, 0xcad0d8);
                }

                mesh = a.Finish($"ModernIntersection m{armMask}{(simplified ? " · reg" : " · loc")}");
                modernIntersectionMeshes[key] = mesh;
            }
            return Instance(parent, "现代路口", mesh);
        }

        /// <summary>
        /// Octagonal impervious old-town urban ground plane (y=0.02m, shown ONLY at regional/satellite zoom!) so the
        /// historic core inside preserved octagonal ancient city walls reads as dense urban fabric with zero corners poking out.
        /// Unit radius 1m; scale X by wallE and Z by wallN.
        /// </summary>
        internal static GameObject ModernOldTownGroundObject(Transform parent)
        {
            if (!modernOldTownApronMesh)
            {
                var a = new Form(false);
                // 12-sided rounded octagonal apron matching the ancient rampart silhouette cleanly
                a.Round(0f, 0f, 0f, 1.00f, 1.00f, .018f, 1f, BParkGrass, 12);
                a.Round(0f, .018f, 0f, .91f, .91f, .016f, 1f, BPadWarm, 12);
                a.Round(0f, .034f, 0f, .76f, .76f, .012f, 1f, BPadLight, 12);
                modernOldTownApronMesh = a.Finish("ModernOldTownApron");
            }
            return Instance(parent, "老城硬化地基", modernOldTownApronMesh);
        }

        /// <summary>Number of distinct buildings represented inside a superblock archetype (for city HUD telemetry).</summary>
        internal static int ModernBlockBuildingCount(ModernBlockKind kind) => kind switch
        {
            ModernBlockKind.CbdTwinTowers => 4,
            ModernBlockKind.CbdSpireComplex => 4,
            ModernBlockKind.ResidentialSlabs => 6,
            ModernBlockKind.ResidentialTowers => 5,
            ModernBlockKind.CommercialMall => 4,
            ModernBlockKind.MidRiseUrbanGrid => 6,
            ModernBlockKind.CityStadium => 1,
            ModernBlockKind.EuropeanCourtyard => 6,
            ModernBlockKind.CivicCampus => 4,
            ModernBlockKind.IndustrialLogistics => 3,
            ModernBlockKind.SuburbanTownhouses => 8,
            ModernBlockKind.SuburbanGreenEdge => 3,
            _ => 0
        };

        internal static GameObject ModernBlockObject(Transform parent, ModernBlockKind kind, bool simplified)
        {
            var key = ((int)kind, simplified);
            if (!modernBlockMeshes.TryGetValue(key, out var mesh) || !mesh)
            {
                var a = new Form(simplified);
                BuildModernBlockInto(a, kind);
                mesh = a.Finish($"ModernBlock {kind}{(simplified ? " · regional" : " · local")}");
                modernBlockMeshes[key] = mesh;
            }
            return Instance(parent, "现代街区_" + kind, mesh);
        }

        internal static GameObject ModernBlockGlowObject(Transform parent, ModernBlockKind kind)
        {
            if (kind == ModernBlockKind.CityPark) return null;
            int key = (int)kind;
            if (!modernBlockGlows.TryGetValue(key, out var mesh) || !mesh)
            {
                var sink = new Form(false);
                glowSink = sink;
                glowSeed = 4099 + key * 313;
                try { BuildModernBlockInto(new Form(false), kind); }
                finally { glowSink = null; }
                mesh = sink.Finish($"ModernBlock {kind} · night windows");
                modernBlockGlows[key] = mesh;
            }
            return NightEmissiveObject(parent, "街区夜景窗灯", mesh);
        }

        static void BuildModernBlockInto(Form a, ModernBlockKind kind)
        {
            switch (kind)
            {
                case ModernBlockKind.CbdTwinTowers: BlockCbdTwinTowers(a); break;
                case ModernBlockKind.CbdSpireComplex: BlockCbdSpireComplex(a); break;
                case ModernBlockKind.ResidentialSlabs: BlockResidentialSlabs(a); break;
                case ModernBlockKind.ResidentialTowers: BlockResidentialTowers(a); break;
                case ModernBlockKind.CommercialMall: BlockCommercialMall(a); break;
                case ModernBlockKind.MidRiseUrbanGrid: BlockMidRiseUrbanGrid(a); break;
                case ModernBlockKind.CityStadium: BlockCityStadium(a); break;
                case ModernBlockKind.CityPark: BlockCityPark(a); break;
                case ModernBlockKind.EuropeanCourtyard: BlockEuropeanCourtyard(a); break;
                case ModernBlockKind.CivicCampus: BlockCivicCampus(a); break;
                case ModernBlockKind.IndustrialLogistics: BlockIndustrialLogistics(a); break;
                case ModernBlockKind.SuburbanTownhouses: BlockSuburbanTownhouses(a); break;
                case ModernBlockKind.SuburbanGreenEdge: BlockSuburbanGreenEdge(a); break;
            }
        }

        // ---- Shared superblock primitives (block footprint = 15.8m x 15.8m, centred at 0,0) ----

        static void UrbanGroundSlab(Form a, uint baseColor, uint innerPlazaColor, float w = 15.8f, float d = 15.8f)
        {
            // Full impervious concrete/paver ground pad so zero green meadow leaks inside the block
            a.Box(0f, 0f, 0f, w, .10f, d, baseColor);
            a.Box(0f, .10f, 0f, w - 1.2f, .04f, d - 1.2f, innerPlazaColor);
        }

        static void UrbanTree(Form a, float x, float z, float r = .72f, float h = 1.6f)
        {
            if (a.simple)
            {
                a.Box(x, .14f, z, r * 1.6f, h * .65f, r * 1.6f, BTreeDark);
                return;
            }
            a.Box(x, .12f, z, .22f, h * .45f, .22f, 0x5c4636);
            a.Round(x, .12f + h * .42f, z, r, r, h * .75f, .35f, (Mathf.RoundToInt(x + z) & 1) == 0 ? BTreeDark : BTreeMid, 7);
        }

        static void TreeRow(Form a, float x0, float z0, float x1, float z1, int count, float r = .68f)
        {
            if (count <= 0) return;
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? .5f : i / (float)(count - 1);
                UrbanTree(a, Mathf.Lerp(x0, x1, t), Mathf.Lerp(z0, z1, t), r);
            }
        }

        static void RoofHvac(Form a, float cx, float topY, float cz, float w, float d, uint roofCol = BRoofGray)
        {
            a.Box(cx, topY, cz, w, .14f, d, roofCol);
            // Parapet rim
            a.Box(cx, topY, cz - d * .5f + .10f, w, .32f, .20f, BWallGray);
            a.Box(cx, topY, cz + d * .5f - .10f, w, .32f, .20f, BWallGray);
            a.Box(cx - w * .5f + .10f, topY, cz, .20f, .32f, d, BWallGray);
            a.Box(cx + w * .5f - .10f, topY, cz, .20f, .32f, d, BWallGray);
            if (a.simple) return;
            // Mechanical penthouse + HVAC boxes (classic Google Earth rooftop signature!)
            a.Box(cx - w * .18f, topY + .14f, cz + d * .10f, Mathf.Min(1.6f, w * .28f), .75f, Mathf.Min(1.4f, d * .28f), BPenthouse);
            a.Box(cx + w * .22f, topY + .14f, cz - d * .12f, Mathf.Min(1.1f, w * .20f), .45f, Mathf.Min(.9f, d * .20f), MSteel);
        }

        // Glass curtain-wall tower shaft with mullions, spandrels, crown & night glow bands
        static void GlassTower(Form a, float cx, float cz, float w, float d, float baseY, int floors, float fh, uint glass, bool helipad = false)
        {
            float h = floors * fh;
            a.Box(cx, baseY, cz, w, h, d, glass);
            GlowBands(cx, cz, w, d, baseY, floors, fh, Mathf.Clamp(Mathf.RoundToInt(w * 1.1f), 3, 6), Mathf.Clamp(Mathf.RoundToInt(d * 1.1f), 3, 6));
            if (!a.simple)
            {
                int mx = Mathf.Clamp(Mathf.RoundToInt(w / 1.15f), 2, 5);
                int mz = Mathf.Clamp(Mathf.RoundToInt(d / 1.15f), 2, 5);
                for (int i = 0; i <= mx; i++)
                {
                    float x = cx - w * .5f + w * i / mx;
                    a.Box(x, baseY, cz - d * .5f - .04f, .08f, h, .08f, MSteel);
                    a.Box(x, baseY, cz + d * .5f + .04f, .08f, h, .08f, MSteel);
                }
                for (int i = 0; i <= mz; i++)
                {
                    float z = cz - d * .5f + d * i / mz;
                    a.Box(cx - w * .5f - .04f, baseY, z, .08f, h, .08f, MSteel);
                    a.Box(cx + w * .5f + .04f, baseY, z, .08f, h, .08f, MSteel);
                }
                for (int f = 1; f < floors; f++)
                    a.Box(cx, baseY + f * fh, cz, w + .10f, .10f, d + .10f, MDarkMetal);
            }
            float top = baseY + h;
            a.Box(cx, top, cz, w * .84f, 1.1f, d * .84f, BGlassBright);
            a.Box(cx, top + 1.1f, cz, w * .90f, .16f, d * .90f, BRoofDark);
            if (helipad && !a.simple)
            {
                a.Round(cx, top + 1.26f, cz, Mathf.Min(w, d) * .28f, Mathf.Min(w, d) * .28f, .06f, 1f, MSignYellow, 12);
                a.Round(cx, top + 1.30f, cz, Mathf.Min(w, d) * .22f, Mathf.Min(w, d) * .22f, .06f, 1f, BRoofDark, 12);
            }
        }

        // Residential/commercial slab block with punched window grid & realistic Google-Earth roof
        static void SlabBuilding(Form a, float cx, float cz, float w, float d, float baseY, int floors, float fh, uint wall, uint roof, uint glass = BGlassDeep)
        {
            float h = floors * fh;
            a.Box(cx, baseY, cz, w, h, d, wall);
            int colsF = Mathf.Clamp(Mathf.RoundToInt(w / 1.35f), 2, 7);
            int colsS = Mathf.Clamp(Mathf.RoundToInt(d / 1.45f), 1, 4);
            WindowGrid(a, cx, cz, w, d, baseY, floors, fh, colsF, colsS, glass, BWallGray, sides: true, winH: .54f);
            if (!a.simple) FloorBands(a, cx, cz, w, d, baseY, floors, fh, BPadLight);
            RoofHvac(a, cx, baseY + h, cz, w, d, roof);
        }

        // ---- 8 Superblock Archetypes ----

        static void BlockCbdTwinTowers(Form a)
        {
            UrbanGroundSlab(a, BPadMid, BPadLight);
            // Broad 3-storey commercial podium covering ~68% of the block (Beijing Guomao / China World style)
            a.Box(0f, .14f, 0f, 12.6f, 3.6f, 12.0f, BWallGray);
            a.Box(0f, .30f, -6.05f, 11.4f, 2.8f, .12f, BGlassBright);
            a.Box(0f, .30f, 6.05f, 11.4f, 2.8f, .12f, BGlassSteel);
            if (glowSink != null)
            {
                glowSink.Box(0f, .40f, -6.14f, 11.0f, 2.4f, .04f, 0xffe8b6);
                glowSink.Box(0f, .40f, 6.14f, 11.0f, 2.4f, .04f, 0xffe0a8);
            }
            a.Box(0f, 3.74f, 0f, 12.8f, .18f, 12.2f, BRoofLight); // podium roof deck
            // Twin stepped glass supertalls rising out of the podium
            GlassTower(a, -3.1f, -.6f, 5.0f, 4.8f, 3.92f, 14, 1.85f, BGlassDeep, helipad: true);
            GlassTower(a, 3.2f, 1.0f, 4.6f, 4.6f, 3.92f, 11, 1.80f, BGlassSteel, helipad: false);
            // Low glass annex pavilion at corner
            a.Box(3.4f, 3.92f, -3.8f, 3.8f, 2.2f, 3.0f, BGlassBright);
            // Perimeter dark-green street trees along sidewalks
            TreeRow(a, -6.6f, -7.1f, 6.6f, -7.1f, 5, .58f);
            TreeRow(a, -6.6f, 7.1f, 6.6f, 7.1f, 5, .58f);
        }

        static void BlockCbdSpireComplex(Form a)
        {
            UrbanGroundSlab(a, BPadMid, BPadWarm);
            // Stepped civic/CBD podium
            a.Box(0f, .14f, .4f, 12.2f, 3.4f, 11.4f, BWallWarm);
            a.Box(0f, .30f, -5.35f, 10.6f, 2.6f, .12f, BGlassBright);
            if (glowSink != null) glowSink.Box(0f, .45f, -5.44f, 10.2f, 2.2f, .04f, 0xfff0c6);
            a.Box(0f, 3.54f, .4f, 12.4f, .18f, 11.6f, BRoofGray);
            // Iconic tapering CBD landmark tower (China Zun / Jin Mao inspired)
            float y = 3.72f;
            float[] widths = { 5.8f, 4.9f, 4.0f };
            int[] fl = { 7, 5, 4 };
            for (int t = 0; t < 3; t++)
            {
                float tw = widths[t], th = fl[t] * 1.85f;
                a.Box(-1.6f, y, .4f, tw, th, tw * .92f, t == 1 ? BGlassDeep : BGlassSteel);
                GlowBands(-1.6f, .4f, tw, tw * .92f, y, fl[t], 1.85f, 5, 5);
                y += th;
                a.Box(-1.6f, y, .4f, tw + .22f, .20f, tw * .92f + .22f, MSteel);
                y += .20f;
            }
            // Spire mast & red aviation beacon
            a.Round(-1.6f, y, .4f, .36f, .36f, 1.0f, .5f, MSteel, 8);
            a.Round(-1.6f, y + 1.0f, .4f, .12f, .12f, 3.6f, .25f, MWhite, 6);
            a.Box(-1.6f, y + 4.5f, .4f, .26f, .26f, .26f, MSignRed);
            // Flanking modern office slab
            SlabBuilding(a, 3.9f, .6f, 3.6f, 9.2f, 3.72f, 7, 1.65f, BWallWhite, BRoofLight, BGlassDeep);
            TreeRow(a, -6.6f, -7.1f, 6.6f, -7.1f, 5, .58f);
            TreeRow(a, -7.1f, -5.0f, -7.1f, 5.5f, 4, .58f);
        }

        // Iconic Chinese residential high-rise slab compound (行列式高层小区 — 3 parallel rows of east-west slab blocks!)
        static void BlockResidentialSlabs(Form a)
        {
            UrbanGroundSlab(a, BPadMid, BPadLight);
            // Central landscaped green courtyard pockets between the parallel rows
            a.Box(0f, .14f, -2.5f, 12.2f, .05f, 2.2f, BParkGrass);
            a.Box(0f, .14f, 2.5f, 12.2f, .05f, 2.2f, BParkGrass);
            // 3 parallel rows x 2 wide slab buildings (6 distinct slab wings!)
            float[] zs = { -5.0f, 0f, 5.0f };
            int[] fl = { 9, 11, 10 };
            for (int r = 0; r < 3; r++)
            {
                SlabBuilding(a, -3.5f, zs[r], 5.6f, 2.35f, .14f, fl[r], 1.48f, r == 1 ? BWallWhite : BWallWarm, BRoofLight);
                SlabBuilding(a, 3.5f, zs[r], 5.6f, 2.35f, .14f, fl[r] + (r == 0 ? 1 : -1), 1.48f, r == 2 ? BWallWhite : BWallWarm, BRoofGray);
            }
            // Courtyard garden trees between the rows
            TreeRow(a, -5.4f, -2.5f, 5.4f, -2.5f, 5, .56f);
            TreeRow(a, -5.4f, 2.5f, 5.4f, 2.5f, 5, .56f);
        }

        // High-rise residential point-tower cluster around a landscaped podium plaza
        static void BlockResidentialTowers(Form a)
        {
            UrbanGroundSlab(a, BPadDark, BPadLight);
            // Perimeter 1-storey retail strip along south & west streets
            a.Box(0f, .14f, -6.2f, 13.6f, 2.2f, 1.8f, BWallWarm);
            if (glowSink != null) glowSink.Box(0f, .35f, -7.14f, 12.8f, 1.5f, .04f, 0xffe6b0);
            // Central green pocket garden
            a.Box(0f, .14f, .8f, 5.2f, .06f, 5.2f, BParkGrass);
            UrbanTree(a, -1.2f, -.4f, .72f); UrbanTree(a, 1.3f, 1.8f, .78f); UrbanTree(a, -1.1f, 2.1f, .64f);
            // 4 tall residential point towers at the four quadrants
            SlabBuilding(a, -4.2f, -3.2f, 4.4f, 3.6f, .14f, 12, 1.50f, BWallWhite, BRoofLight);
            SlabBuilding(a, 4.2f, -3.2f, 4.4f, 3.6f, .14f, 14, 1.50f, BWallWarm, BRoofGray);
            SlabBuilding(a, -4.2f, 4.2f, 4.4f, 3.8f, .14f, 13, 1.50f, BWallGray, BRoofLight);
            SlabBuilding(a, 4.2f, 4.2f, 4.4f, 3.8f, .14f, 11, 1.50f, BWallWhite, BRoofGray);
        }

        // Grand Commercial Shopping Mall & Plaza (万达广场 / 开元商城 style)
        static void BlockCommercialMall(Form a)
        {
            UrbanGroundSlab(a, BPadMid, BPadWarm);
            // Massive wide commercial podium filling most of the block with stepped roof skylights
            a.Box(-.4f, .14f, .8f, 12.6f, 5.4f, 10.6f, BWallWhite);
            // Full-width glass retail storefronts facing -Z (main boulevard plaza)
            a.Box(-.4f, .30f, -4.55f, 11.4f, 4.4f, .14f, BGlassBright);
            a.Box(-.4f, 4.5f, -4.64f, 6.2f, .75f, .10f, MSignBlue);
            a.Box(-.4f, 4.65f, -4.70f, 4.4f, .35f, .04f, MWhite);
            if (glowSink != null)
            {
                glowSink.Box(-.4f, .45f, -4.66f, 11.0f, 3.8f, .04f, 0xffebb8);
                glowSink.Box(-.4f, 4.55f, -4.74f, 5.8f, .65f, .04f, 0x8fd0ff);
            }
            RoofHvac(a, -.4f, 5.54f, .8f, 12.6f, 10.6f, BRoofLight);
            // Glazed mall atrium skylights across the roof
            for (int i = -1; i <= 1; i++)
                Taper(a, -.4f + i * 3.4f, 5.68f, .8f, 2.2f, 6.8f, .75f, 1.4f, 5.6f, BGlassBright);
            // Attached hotel/office tower at NE corner
            GlassTower(a, 3.9f, 3.2f, 4.4f, 4.2f, 5.68f, 9, 1.72f, BGlassSteel);
            // Surface parking bay markings & street trees on the front plaza
            a.Box(-3.6f, .15f, -6.1f, 5.6f, .04f, 2.0f, BPadDark);
            TreeRow(a, -6.5f, -7.2f, 6.5f, -7.2f, 5, .56f);
        }

        // Dense Xi'an-style mid-rise perimeter urban block (6 tightly packed mixed-use 4-7 storey buildings)
        static void BlockMidRiseUrbanGrid(Form a)
        {
            UrbanGroundSlab(a, BPadDark, BPadMid);
            // Tightly packed perimeter buildings around a paved service courtyard (high roof coverage!)
            SlabBuilding(a, -3.7f, -4.7f, 6.2f, 3.8f, .14f, 5, 1.48f, BWallWarm, BRoofGray);
            SlabBuilding(a, 3.7f, -4.7f, 6.2f, 3.8f, .14f, 6, 1.48f, BWallWhite, BRoofDark);
            SlabBuilding(a, -4.8f, .4f, 4.0f, 5.0f, .14f, 5, 1.48f, BWallGray, BRoofLight);
            SlabBuilding(a, 4.8f, .4f, 4.0f, 5.0f, .14f, 7, 1.48f, BWallWarm, BRoofBlue);
            SlabBuilding(a, -3.7f, 5.1f, 6.2f, 3.4f, .14f, 6, 1.48f, BWallWhite, BRoofGray);
            SlabBuilding(a, 3.7f, 5.1f, 6.2f, 3.4f, .14f, 4, 1.48f, MBrick, BRoofDark);
            // Small inner courtyard trees
            UrbanTree(a, -1.0f, .4f, .62f);
            UrbanTree(a, 1.1f, .4f, .62f);
        }

        // Iconic Urban Sports Stadium (Xi'an People's Stadium — immediately recognizable from satellite view!)
        static void BlockCityStadium(Form a)
        {
            UrbanGroundSlab(a, BPadMid, BPadLight);
            // Terracotta-orange oval athletics track
            a.Round(0f, .15f, 0f, 5.6f, 6.8f, .08f, 1f, BTrackOrange, 16);
            // Emerald-green football pitch inside the track + crisp white centre line
            a.Box(0f, .23f, 0f, 6.2f, .06f, 8.6f, BPitchGreen);
            a.Box(0f, .29f, 0f, 6.0f, .03f, .14f, MWhite);
            // Sweeping white steel grandstands on East & West flanks
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 6.0f, .14f, 0f, 2.2f, 2.6f, 10.6f, BWallGray);
                a.Box(s * 5.7f, 2.74f, 0f, 2.8f, .22f, 11.2f, MWhite);
                if (glowSink != null) glowSink.Box(s * 4.9f, 2.55f, 0f, .14f, .24f, 9.6f, 0xfff3d4); // stadium floodlight strip
            }
            TreeRow(a, -5.8f, -7.2f, 5.8f, -7.2f, 5, .58f);
            TreeRow(a, -5.8f, 7.2f, 5.8f, 7.2f, 5, .58f);
        }

        // Formal Urban Central Park (Xi'an Geming Park / Lianhu Park)
        static void BlockCityPark(Form a)
        {
            UrbanGroundSlab(a, BPadLight, BParkGrass);
            // Crisp cross-park paved walkways & central plaza circle
            a.Box(0f, .15f, 0f, 14.6f, .04f, 1.4f, BPadLight);
            a.Box(0f, .15f, 0f, 1.4f, .04f, 14.6f, BPadLight);
            a.Round(0f, .16f, 0f, 2.4f, 2.4f, .05f, 1f, BPadWarm, 12);
            // Tranquil urban park lake in NW quadrant
            a.Round(-3.6f, .15f, 3.4f, 3.0f, 2.5f, .06f, 1f, BParkWater, 12);
            // Dense dark-green tree groves across the park
            float[,] trees = {
                { 3.5f, 3.5f }, { 5.2f, 2.2f }, { 2.4f, 5.3f }, { 5.4f, 5.1f },
                { 3.8f, -3.6f }, { 5.5f, -5.0f }, { 2.2f, -5.4f }, { 5.6f, -2.2f },
                { -3.8f, -3.5f }, { -5.4f, -5.2f }, { -2.2f, -5.0f }, { -5.5f, -2.0f },
                { -5.8f, 5.6f }, { -1.6f, 5.8f }
            };
            for (int i = 0; i < trees.GetLength(0); i++)
                UrbanTree(a, trees[i, 0], trees[i, 1], .92f + (i % 3) * .16f, 2.0f + (i % 2) * .4f);
        }

        // ---- 5 Global-Metropolis Archetypes from 100-City Google Earth Survey ----

        // Pitched-roof building wing (Paris Haussmann zinc-slate / Barcelona Eixample terracotta / suburban gables)
        static void PitchedWing(Form a, float cx, float cz, float w, float d, float baseY, int floors, float fh, uint wall, uint roof, bool alongX = true)
        {
            float h = floors * fh;
            a.Box(cx, baseY, cz, w, h, d, wall);
            int colsF = Mathf.Clamp(Mathf.RoundToInt(w / 1.45f), 2, 6);
            int colsS = Mathf.Clamp(Mathf.RoundToInt(d / 1.45f), 1, 4);
            WindowGrid(a, cx, cz, w, d, baseY, floors, fh, colsF, colsS, BGlassDeep, BWallGray, sides: true, winH: .52f);
            float rh = Mathf.Clamp(Mathf.Min(w, d) * .28f, .55f, 1.45f);
            float topW = alongX ? w * .84f : w * .22f;
            float topD = alongX ? d * .22f : d * .84f;
            Taper(a, cx, baseY + h, cz, w + .18f, d + .18f, rh, topW, topD, roof);
        }

        // European / Mediterranean Perimeter Courtyard Superblock (Paris Haussmann / Barcelona Eixample / Vienna / Puxi)
        static void BlockEuropeanCourtyard(Form a)
        {
            UrbanGroundSlab(a, BPadWarm, BPadLight);
            // Lush interior courtyard garden (hidden oasis inside the perimeter block)
            a.Box(0f, .14f, 0f, 7.6f, .05f, 7.6f, BParkGrass);
            a.Box(0f, .15f, 0f, 7.2f, .04f, 1.1f, BPadWarm);
            a.Box(0f, .15f, 0f, 1.1f, .04f, 7.2f, BPadWarm);
            UrbanTree(a, -2.0f, -2.0f, .78f); UrbanTree(a, 2.0f, -2.0f, .72f);
            UrbanTree(a, -2.0f, 2.0f, .74f); UrbanTree(a, 2.0f, 2.0f, .80f);
            // Continuous 6-7 storey perimeter wings with alternating zinc-gray and warm terracotta pitched roofs
            PitchedWing(a, 0f, -5.2f, 13.6f, 3.0f, .14f, 6, 1.42f, BWallWarm, BRoofZinc, alongX: true);
            PitchedWing(a, 0f, 5.2f, 13.6f, 3.0f, .14f, 6, 1.42f, BWallWhite, BRoofTerra, alongX: true);
            PitchedWing(a, -5.3f, 0f, 3.0f, 7.4f, .14f, 6, 1.42f, BWallWarm, BRoofTerra, alongX: false);
            PitchedWing(a, 5.3f, 0f, 3.0f, 7.4f, .14f, 6, 1.42f, BWallWhite, BRoofZinc, alongX: false);
            TreeRow(a, -6.4f, -7.2f, 6.4f, -7.2f, 5, .56f);
            TreeRow(a, -6.4f, 7.2f, 6.4f, 7.2f, 5, .56f);
        }

        // Civic University / General Hospital / Cultural Campus (formal quad + green lawn + domed hall)
        static void BlockCivicCampus(Form a)
        {
            UrbanGroundSlab(a, BPadLight, BParkGrass);
            // Formal paved cross-promenade & central academic quad plaza
            a.Box(0f, .15f, 0f, 14.4f, .04f, 1.6f, BPadWarm);
            a.Box(0f, .15f, 0f, 1.6f, .04f, 14.4f, BPadWarm);
            a.Box(0f, .16f, 0f, 5.0f, .05f, 5.0f, BPadLight);
            // Main 5-storey white civic/hospital hall on north edge + twin flanking lab/academic wings
            SlabBuilding(a, 0f, 4.7f, 12.2f, 3.4f, .14f, 5, 1.56f, BWallWhite, BRoofLight, BGlassBright);
            SlabBuilding(a, -4.6f, -1.2f, 3.4f, 7.4f, .14f, 4, 1.52f, BWallWarm, BRoofGray, BGlassSteel);
            SlabBuilding(a, 4.6f, -1.2f, 3.4f, 7.4f, .14f, 4, 1.52f, BWallWhite, BRoofBlue, BGlassSteel);
            // Campus sports court in southern forecourt + shaded promenade trees
            a.Box(0f, .16f, -4.6f, 4.4f, .05f, 2.8f, BTrackOrange);
            a.Box(0f, .19f, -4.6f, 3.8f, .03f, 2.2f, BPitchGreen);
            TreeRow(a, -6.4f, -6.8f, 6.4f, -6.8f, 5, .64f);
            UrbanTree(a, -1.8f, 1.8f, .72f); UrbanTree(a, 1.8f, 1.8f, .72f);
        }

        // Industrial, Tech & Logistics Park (Chicago Franklin Park / Mexico City 150D / Tokyo & Shanghai rail belts)
        // Signature bright-white & steel-blue wide flat warehouse roofs + concrete truck apron!
        static void BlockIndustrialLogistics(Form a)
        {
            UrbanGroundSlab(a, BPadMid, BPadDark);
            // Wide concrete loading apron along south & central truck yard
            a.Box(0f, .14f, -1.2f, 14.4f, .04f, 3.8f, BPadLight);
            // Primary oversized bright-white corrugated logistics warehouse (north half)
            a.Box(0f, .14f, 3.7f, 13.4f, 3.3f, 6.2f, BWallGray);
            a.Box(0f, 3.44f, 3.7f, 13.6f, .18f, 6.4f, BRoofWarehouse);
            // Skylight strips across the massive white roof (unmistakable Google Earth industrial texture)
            for (int i = -2; i <= 2; i++)
                a.Box(i * 2.4f, 3.62f, 3.7f, .55f, .12f, 5.4f, BGlassBright);
            // Secondary steel-blue modern factory hall (SW quadrant)
            a.Box(-3.3f, .14f, -4.8f, 6.8f, 2.9f, 4.2f, BWallWhite);
            a.Box(-3.3f, 3.04f, -4.8f, 7.0f, .18f, 4.4f, BRoofBlue);
            if (glowSink != null)
            {
                glowSink.Box(0f, .55f, .56f, 12.0f, .85f, .04f, 0xe8f3ff);
                glowSink.Box(-3.3f, .55f, -2.66f, 5.8f, .80f, .04f, 0xffeec4);
            }
            // Office/dispatch annex (SE) + stacked shipping containers on the yard
            SlabBuilding(a, 4.4f, -4.8f, 4.2f, 3.8f, .14f, 3, 1.45f, BWallWhite, BRoofGray, BGlassSteel);
            if (!a.simple)
            {
                a.Box(-4.6f, .18f, -1.2f, 2.2f, .85f, .95f, MSignBlue);
                a.Box(-2.1f, .18f, -1.2f, 2.2f, .85f, .95f, BTrackOrange);
                a.Box(1.8f, .18f, -1.2f, 2.4f, .85f, .95f, BRoofBlue);
            }
            TreeRow(a, -6.5f, 7.2f, 6.5f, 7.2f, 4, .58f);
        }

        // Low-Rise Green-Lawn Suburban Townhouses / Detached Homes (outside Ring Expressway — Chicago/London/Tokyo suburbs)
        static void BlockSuburbanTownhouses(Form a)
        {
            // Soft green lawn pad with narrow internal residential lane (NO giant stark concrete slab!)
            a.Box(0f, 0f, 0f, 15.6f, .08f, 15.6f, BSuburbLawn);
            a.Box(0f, .09f, 0f, 15.4f, .04f, 2.2f, BPadMid); // quiet internal neighborhood street
            a.Box(0f, .09f, 0f, 2.0f, .04f, 15.4f, BPadMid);
            // 8 cozy 2-3 storey pitched-roof suburban homes on lawn lots (varied roof colors like real suburbs)
            uint[] roofs = { BRoofTerra, BRoofDark, BRoofZinc, BRoofTile, BRoofDark, BRoofTerra, BRoofTile, BRoofZinc };
            float[,] homes = {
                { -5.0f, -4.6f }, { -2.2f, -4.6f }, { 2.4f, -4.6f }, { 5.2f, -4.6f },
                { -5.0f,  4.6f }, { -2.2f,  4.6f }, { 2.4f,  4.6f }, { 5.2f,  4.6f }
            };
            for (int i = 0; i < 8; i++)
            {
                float hx = homes[i, 0], hz = homes[i, 1];
                PitchedWing(a, hx, hz, 2.15f, 2.65f, .08f, 2 + (i & 1), 1.32f,
                    (i & 1) == 0 ? BWallWarm : BWallWhite, roofs[i], alongX: (i % 3) != 0);
            }
            // Lush backyard & street shade trees softening the satellite silhouette
            float[,] trees = {
                { -6.5f, -2.0f }, { -3.6f, -6.6f }, { 0.2f, -6.2f }, { 6.6f, -2.1f },
                { -6.4f,  2.2f }, { -3.5f,  6.7f }, { 3.8f,  6.5f }, { 6.5f,  2.0f }
            };
            for (int i = 0; i < trees.GetLength(0); i++)
                UrbanTree(a, trees[i, 0], trees[i, 1], .76f + (i % 2) * .16f, 1.75f);
        }

        // Organic Urban-Rural Transition Fringe (connected low-rise carpet dissolving smoothly into rural green!)
        static void BlockSuburbanGreenEdge(Form a)
        {
            // Soft blended olive-lawn base + internal neighborhood cul-de-sac connecting to the urban road
            a.Box(0f, 0f, 0f, 15.2f, .06f, 15.2f, BSuburbLawn);
            a.Box(0f, .07f, -2.0f, 14.8f, .03f, 1.8f, BPadMid);
            a.Box(-2.2f, .07f, 1.5f, 1.7f, .03f, 9.0f, BPadMid);
            // 6 varied low 1-2 storey edge homes, workshops & pale market greenhouses (fine-grained Google Earth carpet)
            PitchedWing(a, -4.8f, -5.0f, 2.5f, 2.2f, .07f, 2, 1.28f, BWallWarm, BRoofTerra, alongX: true);
            PitchedWing(a, -0.6f, -5.0f, 2.4f, 2.2f, .07f, 2, 1.28f, BWallWhite, BRoofZinc, alongX: true);
            PitchedWing(a,  3.8f, -4.8f, 2.4f, 2.3f, .07f, 2, 1.28f, BWallWarm, BRoofDark, alongX: false);
            PitchedWing(a, -5.0f,  2.2f, 2.6f, 2.4f, .07f, 2, 1.28f, BWallWhite, BRoofTile, alongX: true);
            PitchedWing(a,  3.6f,  2.8f, 2.6f, 2.5f, .07f, 2, 1.28f, BWallWarm, BRoofZinc, alongX: false);
            // Pale suburban greenhouse / light workshop shed
            a.Box(0.8f, .08f, 4.4f, 4.0f, 1.45f, 2.3f, BWallWhite);
            a.Box(0.8f, 1.53f, 4.4f, 4.2f, .14f, 2.5f, BRoofWarehouse);
            // Lush tree groves softening the city edge into surrounding countryside
            float[,] trees = {
                { -6.5f, -2.0f }, { 6.2f, -1.6f }, { 1.6f, -6.4f }, { -5.8f, 5.4f },
                { 0.2f, 0.8f }, { -2.4f, 6.2f }, { 5.8f, 5.6f }, { -6.4f, -6.2f }, { 6.2f, 1.4f }
            };
            for (int i = 0; i < trees.GetLength(0); i++)
                UrbanTree(a, trees[i, 0], trees[i, 1], .82f + (i % 3) * .14f, 1.85f);
        }
    }
}
