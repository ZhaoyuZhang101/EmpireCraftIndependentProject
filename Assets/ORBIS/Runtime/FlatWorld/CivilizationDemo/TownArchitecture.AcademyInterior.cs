using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        public sealed class InteriorScholarRig
        {
            public Transform Root;
            public Transform Body;
            public Transform Head;
            public Transform RightArm;
            public Transform LeftArm;
            public HanTownVillager Actor;
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot;
        }

        static Material interiorMaterial;
        static readonly Mesh[] interiorHallMeshes = new Mesh[AcademyStyleCount * AcademyTierCount];

        public static Material InteriorSharedMaterial
        {
            get
            {
                if (!interiorMaterial)
                {
                    var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownAcademyInterior");
                    if (!shader) shader = Shader.Find("Standard");
                    interiorMaterial = new Material(shader)
                    {
                        name = "Academy Interior Warm Lit",
                        hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
                    };
                }
                return interiorMaterial;
            }
        }

        static GameObject InteriorInstance(Transform parent, string name, Mesh mesh, int layer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = InteriorSharedMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        public static GameObject AcademyInteriorHall(Transform parent, AcademyStyle style, int level, int layer)
        {
            int tier = Mathf.Clamp(level, 1, AcademyTierCount);
            return InteriorInstance(parent, $"{style} Interior Lv{tier}", AcademyInteriorHallMesh(style, level), layer);
        }

        internal static Mesh AcademyInteriorHallMesh(AcademyStyle style, int level)
        {
            int tier = Mathf.Clamp(level, 1, AcademyTierCount);
            int idx = (int)style * AcademyTierCount + (tier - 1);
            if (!interiorHallMeshes[idx])
            {
                var art = new Form(false);
                BuildInteriorHallGeometry(art, style, tier);
                interiorHallMeshes[idx] = art.Finish($"{style} Interior Lv{tier}");
            }
            return interiorHallMeshes[idx];
        }

        // ---------- Open-Cutaway 3D Civilization Interior Hall (Faces -Z toward camera) ----------

        static void BuildInteriorHallGeometry(Form a, AcademyStyle style, int tier)
        {
            var p = AcademyPaletteFor(style);
            float hallW = tier == 1 ? 8.2f : tier == 2 ? 9.6f : 11.2f;
            float hallD = tier == 1 ? 6.2f : tier == 2 ? 7.2f : 8.2f;
            float wallH = tier == 1 ? 3.55f : tier == 2 ? 4.30f : 5.20f;
            float backZ = hallD * .5f;
            float frontZ = -hallD * .5f;

            // 1. Tiled Floor + Raised Central Debate Dais (地面与论道台)
            uint floorBase = style == AcademyStyle.Japan ? 0xc8bb8e
                : style == AcademyStyle.Huaxia ? 0x6f5a4a
                : style == AcademyStyle.Roma ? 0xd9cbb0
                : style == AcademyStyle.Islamic ? 0xc8b288
                : style == AcademyStyle.Steppe ? 0x9b6447
                : Shade(p.stone, -14);
            uint floorAlt = Shade(floorBase, -12);

            a.Box(0, -.16f, 0, hallW + .6f, .16f, hallD + .6f, Shade(p.stone, -26));
            int tilesX = tier >= 3 ? 8 : 6, tilesZ = 5;
            float tw = hallW / tilesX, td = hallD / tilesZ;
            for (int ix = 0; ix < tilesX; ix++)
                for (int iz = 0; iz < tilesZ; iz++)
                {
                    float tx = -hallW * .5f + (ix + .5f) * tw;
                    float tz = frontZ + (iz + .5f) * td;
                    uint col = ((ix + iz) & 1) == 0 ? floorBase : floorAlt;
                    a.Box(tx, 0f, tz, tw - .03f, .04f, td - .03f, col);
                }

            // Ceremonial Runner Rug / Carpet leading to central debate stage
            uint rugCol = style == AcademyStyle.Islamic ? p.roof
                : style == AcademyStyle.Huaxia || style == AcademyStyle.Xizang || style == AcademyStyle.Steppe ? RedCloth
                : style == AcademyStyle.Roma ? 0x9c483d
                : p.trim;
            a.Box(0, .04f, -.25f, 2.55f, .025f, hallD - 1.3f, rugCol);
            a.Box(0, .062f, -.25f, 2.25f, .01f, hallD - 1.55f, Shade(p.trim, 8));

            // Raised Debate Dais (论道台基) at back-center where both speakers stand (X = -1.65 & +1.65, Z = +0.85)
            float daisH = tier == 1 ? .18f : tier == 2 ? .24f : .30f;
            float daisW = tier == 1 ? 5.20f : tier == 2 ? 5.90f : 6.60f;
            a.Box(0, .04f, 1.05f, daisW, daisH, 2.75f, p.stone);
            a.Box(0, .04f + daisH - .04f, 1.05f, daisW + .12f, .05f, 2.86f, Shade(p.stone, 14));
            Steps(a, 0, -.32f, .04f + daisH, 1.95f, .52f, tier + 1);

            // Central Debate Table / Incense Brazier / Astrolabe (中庭论道案) at (0, daisTop, 0.95)
            float daisTop = .04f + daisH;
            if (style == AcademyStyle.Islamic || style == AcademyStyle.Aztec)
            {
                // Brass Astrolabe / Celestial Armillary Sphere on carved pedestal!
                a.Box(0, daisTop, .98f, .76f, .72f, .76f, p.beam);
                a.Box(0, daisTop + .72f, .98f, .86f, .08f, .86f, p.trim);
                a.Round(0, daisTop + .80f, .98f, .06f, .06f, .34f, .85f, Gold, 8);
                a.Round(0, daisTop + 1.12f, .98f, .30f, .07f, .30f, 1f, Gold, 10);
                a.Round(0, daisTop + 1.12f, .98f, .07f, .30f, .30f, 1f, p.roof, 10);
            }
            else if (style == AcademyStyle.Steppe || style == AcademyStyle.Viking)
            {
                // Ceremonial Bronze Hearth Brazier with glowing embers!
                a.Round(0, daisTop, .98f, .55f, .55f, .14f, .90f, p.stone, 10);
                a.Round(0, daisTop + .14f, .98f, .44f, .44f, .36f, 1.12f, DarkWood, 10);
                a.Round(0, daisTop + .48f, .98f, .32f, .32f, .16f, .30f, 0xe87b35u, 8);
                a.Round(0, daisTop + .58f, .98f, .16f, .16f, .24f, .10f, 0xf6c456u, 6);
            }
            else
            {
                // Scholarly Carved Debate Lectern Table + Stacked Scrolls + Incense Tripod!
                a.Box(0, daisTop, .98f, 1.38f, .74f, .74f, p.beam);
                a.Box(0, daisTop + .74f, .98f, 1.54f, .09f, .86f, Shade(p.beam, 16));
                // Scrolls & bronze censer on table
                for (int k = -1; k <= 1; k++)
                    a.Round(-.36f + k * .11f, daisTop + .84f, .98f, .04f, .24f, .045f, 1f, Linen, 6);
                Vessel(a, .36f, daisTop + .83f, .98f, .12f, .28f, Gold);
            }

            // Two Speaker Lecterns / Podium Mats at Left (-1.65) and Right (+1.65)
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * 1.65f;
                a.Box(sx, daisTop, .95f, 1.05f, .035f, 1.05f, Shade(rugCol, side < 0 ? 10 : -8));
                // Small side scroll-stand slightly behind each speaker
                a.Box(sx + side * .58f, daisTop, 1.35f, .44f, .62f, .44f, p.beam);
                a.Box(sx + side * .58f, daisTop + .62f, 1.35f, .52f, .06f, .52f, p.trim);
            }

            // 2. Back Feature Wall & Left/Right Side Cutaway Walls (主壁与侧厢)
            uint wallTint = Shade(p.wall, -4);
            a.Box(0, 0, backZ, hallW + .3f, wallH, .28f, wallTint);
            a.Box(0, 0, backZ - .14f, hallW, .48f, .08f, p.stone); // Stone dado
            a.Box(0, wallH - .26f, backZ - .16f, hallW + .2f, .28f, .24f, p.beam); // Top cornice beam

            // Left & Right cutaway walls (taper down slightly toward -Z so camera always sees clearly!)
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * hallW * .5f;
                a.Box(wx, 0, .55f, .26f, wallH, hallD - 1.15f, wallTint);
                a.Box(wx - side * .14f, 0, .55f, .08f, .45f, hallD - 1.25f, p.stone);
                a.Box(wx - side * .12f, wallH - .24f, .55f, .22f, .24f, hallD - 1.10f, p.beam);
            }

            // 3. Civilization-Authentic Back Wall Centerpiece & Colonnade!
            BuildInteriorCenterpiece(a, style, p, tier, hallW, wallH, backZ, daisTop);

            // 4. Interior Structural Columns along Left & Right + Overhead Timber Beams & Hanging Lanterns
            int colPairs = tier == 1 ? 2 : tier == 2 ? 3 : 4;
            for (int i = 0; i < colPairs; i++)
            {
                float cz = Mathf.Lerp(frontZ + 1.15f, backZ - .75f, i / (float)Mathf.Max(1, colPairs - 1));
                for (int side = -1; side <= 1; side += 2)
                {
                    float cx = side * (hallW * .5f - .58f);
                    a.Box(cx, 0, cz, .42f, .22f, .42f, p.stone);
                    if (style == AcademyStyle.Roma || style == AcademyStyle.India || style == AcademyStyle.Egypt || style == AcademyStyle.Huaxia)
                        a.Round(cx, .22f, cz, .15f, .15f, wallH - .46f, .92f, style == AcademyStyle.Huaxia ? Lacquer : p.wall, 10);
                    else
                        a.Box(cx, .22f, cz, .28f, wallH - .46f, .28f, p.beam);
                    a.Box(cx, wallH - .32f, cz, .46f, .16f, .46f, p.trim);
                }
                // Cross roof beam spanning overhead
                a.Box(0, wallH - .18f, cz, hallW - .4f, .20f, .24f, p.beam);
            }

            // Warm Glowing Hanging Lanterns (宫灯 / 吊灯) + Twin Standing Scholar Oil-Lamps flanking the Debate Dais!
            float ly = Mathf.Min(wallH - 1.05f, 3.32f);
            for (int side = -1; side <= 1; side += 2)
            {
                float lx = side * (tier >= 3 ? 2.75f : 2.30f);
                float cordH = Mathf.Max(0.40f, wallH - (ly + .34f));
                a.Box(lx, ly + .34f, .35f, .045f, cordH, .045f, Gold);
                a.Box(lx, ly + .30f, .35f, .44f, .07f, .44f, style == AcademyStyle.Huaxia ? Lacquer : p.beam);
                a.Round(lx, ly - .04f, .35f, .22f, .22f, .35f, 1.06f, 0xffd260u, 10); // Glowing warm amber lantern!
                a.Box(lx, ly - .10f, .35f, .32f, .06f, .32f, Gold);
                a.Box(lx, ly - .34f, .35f, .05f, .24f, .05f, RedCloth); // Vermilion silk tassel

                // Twin sculpted standing bronze lampstands framing the front corners of the debate dais
                float fx = side * (daisW * .44f);
                a.Round(fx, daisTop, -.08f, .18f, .18f, .10f, .88f, Gold, 8);
                a.Round(fx, daisTop + .10f, -.08f, .05f, .05f, 1.08f, 1f, DarkWood, 8);
                a.Round(fx, daisTop + 1.14f, -.08f, .15f, .15f, .08f, 1.15f, Gold, 8);
                a.Round(fx, daisTop + 1.20f, -.08f, .10f, .10f, .18f, .25f, 0xf8ce52u, 6);
            }

            // 5. Side Bookshelves / Scroll Racks along Left & Right Back Corners (雕花藏书架与卷轴)
            for (int side = -1; side <= 1; side += 2)
            {
                float bx = side * (hallW * .5f - 1.25f);
                float bz = backZ - .52f;
                a.Box(bx, .04f, bz, 1.42f, 2.02f, .46f, DarkWood);
                a.Box(bx, 2.04f, bz - .04f, 1.54f, .09f, .54f, Gold); // Carved gilded bookcase cornice
                for (int shelf = 0; shelf < 3; shelf++)
                {
                    float sy = .34f + shelf * .52f;
                    a.Box(bx, sy, bz - .08f, 1.28f, .06f, .38f, p.beam);
                    for (int k = 0; k < 5; k++)
                    {
                        uint bookCol = (k + shelf) % 4 == 0 ? Linen
                            : (k + shelf) % 4 == 1 ? Jade
                            : (k + shelf) % 4 == 2 ? RedCloth : 0x3b6c8cu;
                        float bh = .28f + ((k * 3 + shelf) % 3) * .05f;
                        a.Box(bx - .48f + k * .24f, sy + .06f, bz - .10f, .16f, bh, .26f, bookCol);
                        if ((k + shelf) % 2 == 0)
                            a.Box(bx - .48f + k * .24f, sy + .06f + bh * .78f, bz - .235f, .16f, .04f, .02f, Gold);
                    }
                }
            }

            // 6. Seated Audience Benches (听讲诸生坐席 — Left & Right facing the debate dais!)
            int rowsPerSide = tier >= 3 ? 2 : 1;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < rowsPerSide; row++)
                {
                    float bx = side * (2.65f + row * 1.10f);
                    float bz = -1.45f;
                    float bLen = tier >= 3 ? 2.85f : 2.35f;
                    a.Box(bx, .04f, bz, .56f, .34f, bLen, p.beam);
                    a.Box(bx, .36f, bz, .62f, .06f, bLen + .06f, Shade(p.beam, 16));
                }
            }
        }

        static void BuildInteriorCenterpiece(Form a, AcademyStyle style, AcademyPalette p, int tier, float hallW, float wallH, float backZ, float daisTop)
        {
            float z = backZ - .22f;
            switch (style)
            {
                case AcademyStyle.Huaxia:
                    // Grand Folding Screen (朱漆鎏金屏风) + Gold-framed Imperial Plaque (明伦堂匾额) + Crimson Silk Banners!
                    a.Box(0, daisTop, z - .12f, 3.70f, 1.92f, .12f, Lacquer);
                    a.Box(0, daisTop + .08f, z - .17f, 3.46f, 1.74f, .06f, DarkWood);
                    for (int panel = -2; panel <= 2; panel++)
                    {
                        float px = panel * 0.66f;
                        a.Box(px, daisTop + .16f, z - .21f, .56f, 1.56f, .03f, 0xe2d2a8u); // Warm silk scroll panel
                        a.Box(px, daisTop + .16f + (panel == 0 ? .58f : .42f), z - .23f, .44f, .28f, .02f, 0x5c7c6eu); // Distant ink hills
                        a.Box(px, daisTop + 1.48f, z - .23f, .38f, .07f, .02f, RedCloth); // Vermilion seal / header bar
                    }
                    // Overhead Gold-framed Imperial Academy Plaque (明伦堂匾额) cleanly visible in frame!
                    a.Box(0, daisTop + 2.15f, z - .14f, 2.38f, .62f, .14f, Gold);
                    a.Box(0, daisTop + 2.23f, z - .22f, 2.16f, .46f, .05f, 0x26483fu);
                    for (int g = -1; g <= 1; g++)
                        a.Box(g * .52f, daisTop + 2.36f, z - .26f, .28f, .20f, .03f, Gold); // Three gilded calligraphy characters
                    for (int s = -1; s <= 1; s += 2)
                        Banner(a, s * 2.35f, daisTop + 2.75f, z - .16f, .44f, 1.55f, RedCloth);
                    break;

                case AcademyStyle.Islamic:
                    // Monumental Turquoise Pointed Iwan Arch (碧玉高拱门) + Golden Geometric Frieze cleanly framed!
                    a.Box(0, daisTop, z - .10f, 3.95f, 3.05f, .22f, p.roof);
                    a.Box(0, daisTop, z - .22f, 2.75f, 2.45f, .14f, Shade(p.wall, -10));
                    AcadTaper(a, 0, daisTop + 2.35f, z - .18f, 2.85f, .24f, .62f, .30f, .24f, p.roof);
                    a.Box(0, daisTop + 3.02f, z - .24f, 4.15f, .20f, .12f, Gold);
                    for (int k = -3; k <= 3; k++)
                        a.Box(k * .52f, daisTop + 2.86f, z - .25f, .26f, .14f, .06f, Gold);
                    // Turquoise ceramic carpet trim on the dais front
                    a.Box(0, daisTop - .02f, -.32f, 6.60f, .05f, .08f, p.roof);
                    break;

                case AcademyStyle.Roma:
                    // Classical Marble Colonnade + Gilded Pediment Shrine + Crimson Senatorial Drapes!
                    AcadColumns(a, 0, daisTop, z - .22f, 4.10f, 4, 2.35f, p.wall, Gold, p.stone, true);
                    a.Box(0, daisTop + 2.35f, z - .22f, 4.55f, .24f, .36f, p.wall);
                    a.Box(0, daisTop + 2.40f, z - .39f, 4.45f, .08f, .05f, Gold);
                    a.Tri(P(-2.22f, daisTop + 2.59f, z - .38f), P(2.22f, daisTop + 2.59f, z - .38f), P(0, daisTop + 3.28f, z - .38f), Vector3.back, p.roof);
                    a.Round(0, daisTop + 2.78f, z - .40f, .18f, .05f, .18f, 1f, Gold, 10);
                    for (int s = -1; s <= 1; s += 2)
                        Banner(a, s * 2.55f, daisTop + 2.55f, z - .16f, .46f, 1.85f, 0x8d2b2au);
                    break;

                case AcademyStyle.Gothic:
                    // Three Tall Glowing Stained-Glass Lancet Windows (哥特彩绘尖窗)!
                    for (int i = -1; i <= 1; i++)
                    {
                        float wx = i * 1.18f;
                        uint glass = i == 0 ? 0xd99e3cu : (i < 0 ? 0x4b74a8u : 0xa84646u);
                        a.Box(wx, daisTop + .55f, z - .12f, .86f, wallH - daisTop - 1.45f, .12f, p.stone);
                        a.Box(wx, daisTop + .68f, z - .19f, .64f, wallH - daisTop - 1.72f, .05f, glass);
                    }
                    a.Round(0, wallH - .98f, z - .20f, .52f, .06f, .52f, 1f, p.trim, 10); // Rose medallion
                    break;

                case AcademyStyle.India:
                    // Carved Sandstone Arch + Golden Dharma Wheel Lotus Relief (那烂陀法轮坛)!
                    a.Box(0, daisTop, z - .14f, 3.20f, 2.25f, .18f, p.roof);
                    a.Round(0, daisTop + 1.25f, z - .26f, .68f, .08f, .68f, 1f, Gold, 12);
                    a.Round(0, daisTop + 1.25f, z - .29f, .44f, .05f, .44f, 1f, p.roof, 10);
                    AcadColumns(a, 0, daisTop, z - .24f, 3.60f, 4, 2.35f, p.wall, p.trim, p.stone, true);
                    break;

                case AcademyStyle.Aztec:
                    // Monumental Carved Sun Stone Calendar Disc (太阳历石盘)!
                    a.Box(0, daisTop, z - .12f, 3.60f, 2.40f, .16f, p.stone);
                    a.Box(0, daisTop + 2.38f, z - .16f, 3.80f, .24f, .22f, p.trim);
                    a.Round(0, daisTop + 1.25f, z - .24f, .88f, .10f, .88f, 1f, Gold, 14);
                    a.Round(0, daisTop + 1.25f, z - .29f, .45f, .06f, .45f, 1f, p.trim, 10);
                    break;

                case AcademyStyle.Xizang:
                    // Crimson & Gold Monastic Thangka Panels + Gilded Altar!
                    for (int i = -1; i <= 1; i++)
                    {
                        uint tc = i == 0 ? Gold : (i < 0 ? RedCloth : 0x3b6c94u);
                        a.Box(i * 1.15f, daisTop + .55f, z - .16f, .86f, 1.65f, .06f, p.trim);
                        a.Box(i * 1.15f, daisTop + .68f, z - .20f, .68f, 1.38f, .04f, tc);
                    }
                    break;

                case AcademyStyle.Japan:
                    // Shoji Lattice Windows + Tokonoma Hanging Scroll Alcove (障子与挂轴)!
                    for (int i = -1; i <= 1; i++)
                    {
                        float wx = i * 1.35f;
                        a.Box(wx, daisTop + .25f, z - .14f, 1.10f, 1.95f, .08f, p.wall);
                        for (int k = 0; k < 4; k++)
                            a.Box(wx, daisTop + .45f + k * .48f, z - .19f, 1.10f, .045f, .04f, p.beam);
                    }
                    a.Box(0, daisTop + .55f, z - .22f, .62f, 1.35f, .04f, Linen);
                    a.Box(0, daisTop + 1.88f, z - .24f, .72f, .08f, .06f, p.beam);
                    break;

                default:
                    // Universal Ceremonial Academy Arch, Tapestry Banners & Emblem!
                    a.Box(0, daisTop, z - .12f, 3.40f, 2.25f, .16f, Shade(p.beam, 8));
                    a.Box(0, daisTop + .22f, z - .21f, 2.95f, 1.78f, .06f, p.wall);
                    a.Round(0, daisTop + 1.15f, z - .26f, .52f, .08f, .52f, 1f, p.trim, 10);
                    for (int s = -1; s <= 1; s += 2)
                        Banner(a, s * 2.10f, wallH - .65f, z - .18f, .40f, 1.25f, p.roof);
                    break;
            }
        }

        // ---------- Articulated 3D Speaking Scholar & Seated Audience Actors ----------

        public static InteriorScholarRig CreateInteriorScholar(
            Transform parent, string name, uint robeRgb, uint accentRgb, bool isMaster, int layer)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.gameObject.layer = layer;

            // Body (flowing scholar robe + sash + feet)
            var bodyForm = new Form(false);
            bodyForm.Round(0, 0f, 0, .28f, .23f, .62f, .72f, robeRgb, 10);         // Lower robe skirt
            bodyForm.Round(0, .60f, 0, .21f, .17f, .50f, 1.08f, robeRgb, 10);      // Upper torso tunic
            bodyForm.Round(0, .58f, 0, .225f, .185f, .10f, .98f, accentRgb, 10);   // Waist sash
            bodyForm.Box(0, .86f, -.14f, .12f, .24f, .06f, Linen);                 // Inner collar lapel
            bodyForm.Box(-.10f, 0f, -.05f, .12f, .09f, .22f, DarkWood);            // Left shoe
            bodyForm.Box(.10f, 0f, -.05f, .12f, .09f, .22f, DarkWood);             // Right shoe
            var bodyGo = InteriorInstance(root, "Body", bodyForm.Finish(name + "_Body"), layer);

            // Head (pivoted at neck y = 1.10 for expressive speaking/nodding!)
            var headPivot = new GameObject("Head").transform;
            headPivot.SetParent(bodyGo.transform, false);
            headPivot.localPosition = new Vector3(0, 1.10f, 0);
            headPivot.gameObject.layer = layer;
            var headForm = new Form(false);
            headForm.Round(0, 0f, 0, .09f, .09f, .10f, 1f, Skin, 8);               // Neck
            headForm.Round(0, .08f, 0, .165f, .155f, .24f, 1.02f, Skin, 10);       // Head
            headForm.Round(0, .26f, .01f, .175f, .168f, .10f, .78f, Hair, 10);     // Hair
            if (isMaster)
            {
                // Tall scholar crown / ceremonial cap (高冠 / 学士帽) + sage beard
                headForm.Box(0, .33f, 0, .24f, .16f, .24f, accentRgb);
                headForm.Box(0, .47f, 0, .30f, .05f, .30f, Gold);
                headForm.Round(0, .02f, -.13f, .08f, .05f, .12f, .45f, 0xd8d2c6u, 6);
            }
            else
            {
                headForm.Round(0, .31f, 0, .18f, .17f, .11f, .90f, accentRgb, 8);
            }
            InteriorInstance(headPivot, "HeadMesh", headForm.Finish(name + "_Head"), layer);

            // Right Arm (pivoted at shoulder, holding a scroll!)
            var rArmPivot = new GameObject("RightArm").transform;
            rArmPivot.SetParent(bodyGo.transform, false);
            rArmPivot.localPosition = new Vector3(.26f, 1.02f, 0);
            rArmPivot.gameObject.layer = layer;
            var rArmForm = new Form(false);
            rArmForm.Box(0, -.36f, -.04f, .13f, .38f, .14f, robeRgb);
            rArmForm.Box(0, -.40f, -.04f, .14f, .06f, .15f, accentRgb);
            rArmForm.Round(0, -.45f, -.06f, .06f, .06f, .09f, .9f, Skin, 6);
            // Held Scroll (手执书卷)
            rArmForm.Round(0, -.44f, -.16f, .04f, .22f, .04f, 1f, Linen, 6);
            rArmForm.Round(0, -.44f, -.27f, .05f, .03f, .05f, 1f, Gold, 6);
            InteriorInstance(rArmPivot, "RightArmMesh", rArmForm.Finish(name + "_RArm"), layer);

            // Left Arm (pivoted at shoulder)
            var lArmPivot = new GameObject("LeftArm").transform;
            lArmPivot.SetParent(bodyGo.transform, false);
            lArmPivot.localPosition = new Vector3(-.26f, 1.02f, 0);
            lArmPivot.gameObject.layer = layer;
            var lArmForm = new Form(false);
            lArmForm.Box(0, -.36f, -.04f, .13f, .38f, .14f, robeRgb);
            lArmForm.Box(0, -.40f, -.04f, .14f, .06f, .15f, accentRgb);
            lArmForm.Round(0, -.45f, -.06f, .06f, .06f, .09f, .9f, Skin, 6);
            InteriorInstance(lArmPivot, "LeftArmMesh", lArmForm.Finish(name + "_LArm"), layer);

            return new InteriorScholarRig
            {
                Root = root,
                Body = bodyGo.transform,
                Head = headPivot,
                RightArm = rArmPivot,
                LeftArm = lArmPivot
            };
        }

        public static (Transform root, Transform head) CreateSeatedAudienceScholar(
            Transform parent, string name, uint robeRgb, uint accentRgb, int layer)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.gameObject.layer = layer;

            var bodyForm = new Form(false);
            bodyForm.Box(0, .36f, -.12f, .36f, .18f, .44f, robeRgb);               // Seated lap
            bodyForm.Round(0, .48f, .02f, .19f, .16f, .44f, 1.05f, robeRgb, 8);    // Seated torso
            bodyForm.Round(0, .48f, .02f, .20f, .17f, .08f, 1f, accentRgb, 8);
            InteriorInstance(root, "SeatedBody", bodyForm.Finish(name + "_Seated"), layer);

            var headPivot = new GameObject("Head").transform;
            headPivot.SetParent(root, false);
            headPivot.localPosition = new Vector3(0, .92f, .02f);
            headPivot.gameObject.layer = layer;
            var headForm = new Form(false);
            headForm.Round(0, 0f, 0, .145f, .14f, .22f, 1.02f, Skin, 8);
            headForm.Round(0, .18f, 0, .155f, .15f, .10f, .82f, accentRgb, 8);
            InteriorInstance(headPivot, "HeadMesh", headForm.Finish(name + "_SeatHead"), layer);
            return (root, headPivot);
        }
    }
}
