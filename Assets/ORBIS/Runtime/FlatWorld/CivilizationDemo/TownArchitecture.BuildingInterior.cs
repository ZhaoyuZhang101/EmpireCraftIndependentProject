using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Mesh[] buildingInteriorMeshes = new Mesh[AcademyStyleCount * 6];
        static readonly Mesh[] royalCourtHallMeshes = new Mesh[AcademyStyleCount*2];

        public static GameObject BuildingInteriorHall(Transform parent, BuildingInteriorKind kind, AcademyStyle style, int layer)
        {
            return InteriorInstance(parent, $"{style}_{kind}_Interior", BuildingInteriorHallMesh(kind, style), layer);
        }

        internal static Mesh BuildingInteriorHallMesh(BuildingInteriorKind kind, AcademyStyle style)
        {
            int idx = (int)style * 6 + (int)kind;
            if (!buildingInteriorMeshes[idx])
            {
                var art = new Form(false);
                BuildBuildingInteriorGeometry(art, kind, style);
                buildingInteriorMeshes[idx] = art.Finish($"{style}_{kind}_Interior");
            }
            return buildingInteriorMeshes[idx];
        }

        public static GameObject RoyalCourtHall(Transform parent, AcademyStyle style, int layer)
        {
            return InteriorInstance(parent, $"{style}_RoyalCourtHall", RoyalCourtHallMesh(style), layer);
        }

        internal static Mesh RoyalCourtHallMesh(AcademyStyle style, bool cutaway=false)
        {
            int idx = (int)style+(cutaway?AcademyStyleCount:0);
            if (!royalCourtHallMeshes[idx])
            {
                var art = new Form(false);
                BuildRoyalCourtGeometry(art, style, cutaway);
                royalCourtHallMeshes[idx] = art.Finish($"{style}_RoyalCourtHall");
            }
            return royalCourtHallMeshes[idx];
        }

        // ---------- Station Pose Lookup for Every Cutaway Building Interior ----------

        public static (Vector3 pos, float yawDeg, bool seated) BuildingStationPose(
            BuildingInteriorKind kind, InteriorStationKind station, int slotIndex)
        {
            // Model local front is -Z (yaw 0 faces camera at -Z; yaw 180 faces back wall +Z).
            switch (kind)
            {
                case BuildingInteriorKind.Cottage:
                    return station switch
                    {
                        InteriorStationKind.StudyDesk => (new Vector3(0.05f, 0.04f, 1.45f), 0f, false),
                        InteriorStationKind.DiningTable => slotIndex % 2 == 0
                            ? (new Vector3(-0.92f, 0.04f, -0.78f), -78f, false)
                            : (new Vector3(0.62f, 0.04f, -0.78f), 78f, false),
                        InteriorStationKind.HearthStove => (new Vector3(2.10f, 0.04f, 1.30f), -135f, false),
                        InteriorStationKind.LoomCraft => (new Vector3(-2.15f, 0.04f, -0.45f), 85f, false),
                        InteriorStationKind.BedResting => (new Vector3(-2.15f, 0.04f, 1.35f), -32f, false),
                        _ => (new Vector3(-1.1f + slotIndex * 0.9f, 0.04f, 0.1f), 0f, false)
                    };

                case BuildingInteriorKind.Workshop:
                    return station switch
                    {
                        InteriorStationKind.ForgeAnvil => (new Vector3(1.85f, 0.04f, 0.95f), -110f, false),
                        InteriorStationKind.CarpenterBench => slotIndex % 2 == 0
                            ? (new Vector3(-0.35f, 0.04f, 0.92f), 0f, false)
                            : (new Vector3(-0.35f, 0.04f, -0.35f), 170f, false),
                        InteriorStationKind.LumberInspect => (new Vector3(-2.15f, 0.04f, 1.10f), 125f, false),
                        _ => (new Vector3(-1.3f + slotIndex * 0.9f, 0.04f, -0.2f), 0f, false)
                    };

                case BuildingInteriorKind.Market:
                    return station switch
                    {
                        InteriorStationKind.ShopCounter => (new Vector3(-1.35f, 0.04f, 1.65f), 0f, false),
                        InteriorStationKind.CustomerBarter => (new Vector3(-1.25f, 0.04f, 0.35f), 175f, false),
                        InteriorStationKind.TeaTable => slotIndex % 2 == 0
                            ? (new Vector3(1.25f, 0.04f, 0.15f), -82f, false)
                            : (new Vector3(2.65f, 0.04f, 0.15f), 82f, false),
                        _ => (new Vector3(-0.2f + slotIndex * 0.7f, 0.04f, -0.4f), 0f, false)
                    };

                case BuildingInteriorKind.Granary:
                    return station switch
                    {
                        InteriorStationKind.GrainLedger => (new Vector3(0.0f, 0.06f, 1.55f), 0f, false),
                        InteriorStationKind.GrainSacks => slotIndex % 2 == 0
                            ? (new Vector3(-1.65f, 0.06f, 0.45f), 85f, false)
                            : (new Vector3(1.65f, 0.06f, 0.25f), -85f, false),
                        _ => (new Vector3(-0.65f + slotIndex * 0.6f, 0.06f, -0.65f), 15f, false)
                    };

                case BuildingInteriorKind.Watchtower:
                    return station switch
                    {
                        InteriorStationKind.WatchMap => (new Vector3(0.10f, 0.04f, 1.72f), 0f, false),
                        // The second attendant takes the other end of the
                        // rack. Leave a shield width at the table and stove.
                        InteriorStationKind.WeaponRack => slotIndex<3
                            ? (new Vector3(-1.96f, 0.04f, 1.17f), 155f, false)
                            : (new Vector3(-3.35f, 0.04f, 1.17f), -155f, false),
                        InteriorStationKind.HearthStove => (new Vector3(1.62f, 0.04f, -0.65f), -105f, false),
                        _ => (new Vector3(-1.1f + slotIndex * 0.9f, 0.04f, -0.55f), 10f, false)
                    };

                default: // Hall
                    return station switch
                    {
                        InteriorStationKind.MagistrateDesk => (new Vector3(0.0f, 0.22f, 1.75f), 0f, false),
                        InteriorStationKind.ClerkDesk => (new Vector3(-2.15f, 0.04f, 0.45f), -55f, false),
                        InteriorStationKind.PetitionerMat => (new Vector3(0.0f, 0.04f, -0.65f), 180f, false),
                        _ => (new Vector3(2.15f, 0.04f, 0.45f), 55f, false)
                    };
            }
        }

        // ---------- 6 Furnished Open-Cutaway Building Interiors ----------

        static void BuildBuildingInteriorGeometry(Form a, BuildingInteriorKind kind, AcademyStyle style)
        {
            var p = AcademyPaletteFor(style);
            float w = 8.4f, d = 6.2f, h = 3.55f;
            float backZ = d * .5f, frontZ = -d * .5f;

            // Floor & Base Plinth
            uint floorA = kind == BuildingInteriorKind.Workshop || kind == BuildingInteriorKind.Watchtower
                ? Shade(p.stone, -10)
                : (style == AcademyStyle.Japan ? 0xc8bb8eu : 0x7a5e44u);
            uint floorB = Shade(floorA, -12);
            a.Box(0, -.16f, 0, w + .5f, .16f, d + .5f, Shade(p.stone, -26));
            int txCount = 6, tzCount = 5;
            float tw = w / txCount, td = d / tzCount;
            for (int ix = 0; ix < txCount; ix++)
                for (int iz = 0; iz < tzCount; iz++)
                    a.Box(-w * .5f + (ix + .5f) * tw, 0f, frontZ + (iz + .5f) * td,
                        tw - .03f, .04f, td - .03f, ((ix + iz) & 1) == 0 ? floorA : floorB);

            // Back wall & side cutaway walls
            uint wallCol = Shade(p.wall, -4);
            a.Box(0, 0, backZ, w + .28f, h, .24f, wallCol);
            a.Box(0, 0, backZ - .13f, w, .45f, .06f, p.stone);
            a.Box(0, h - .22f, backZ - .14f, w + .18f, .24f, .20f, p.beam);

            // Timber-framed back wall: wainscot rail, recessed dado panels & exposed dark vertical studs
            uint studCol = Shade(p.beam, -28);
            a.Box(0, 1.02f, backZ - .15f, w, .08f, .07f, studCol);
            a.Box(0, .45f, backZ - .145f, w, .06f, .06f, studCol);
            for (int k = -3; k <= 3; k++)
                a.Box(k * 1.16f, .55f, backZ - .135f, .92f, .40f, .03f, Shade(wallCol, -24));
            foreach (float sx in new[] { -3.72f, -1.18f, 1.18f, 3.72f })
                a.Box(sx, .45f, backZ - .16f, .15f, h - .67f, .08f, studCol);
            // Diagonal knee braces under the top beam for a crafted timber-frame read
            foreach (float sx in new[] { -3.72f, 3.72f })
            {
                float dir = sx < 0 ? 1f : -1f;
                a.Beam(P(sx, h - 1.05f, backZ - .17f), P(sx + dir * .62f, h - .26f, backZ - .17f), .10f, .06f, studCol);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * w * .5f;
                a.Box(wx, 0, .45f, .24f, h, d - 1.1f, wallCol);
                a.Box(wx - side * .12f, 0, .45f, .07f, .42f, d - 1.2f, p.stone);
                a.Box(wx - side * .11f, h - .20f, .45f, .18f, .22f, d - 1.1f, p.beam);
                a.Box(wx - side * .14f, 1.02f, .45f, .06f, .07f, d - 1.2f, p.beam);   // side wainscot rail

                // Timber Wall Columns + Warm Hanging Lanterns
                for (int c = 0; c < 2; c++)
                {
                    float cz = c == 0 ? -1.45f : 2.25f;
                    a.Box(wx - side * .32f, 0, cz, .22f, h - .12f, .22f, p.beam);
                }
            }
            // Overhead coffered tie-beams + twin ornate glowing lanterns with crimson tassels
            a.Box(0, h - .24f, .35f, w - .4f, .20f, .20f, p.beam);
            a.Box(0, h - .22f, 1.95f, w - .4f, .18f, .18f, p.beam);
            for (int side = -1; side <= 1; side += 2)
            {
                float lx = side * 2.25f;
                a.Box(lx, h - .68f, .35f, .045f, .48f, .045f, Gold);
                a.Box(lx, h - .66f, .35f, .30f, .06f, .30f, Gold);
                a.Round(lx, h - 1.05f, .35f, .22f, .22f, .39f, .92f, 0xf8c84eu, 10); // Glowing lantern body
                a.Box(lx, h - 1.07f, .35f, .28f, .06f, .28f, Gold);
                a.Box(lx, h - 1.28f, .35f, .05f, .22f, .05f, RedCloth);             // Silk tassel
            }

            // Back Window Lattice (sunlit warm parchment screen with 3x2 fine timber muntins)
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * 2.15f;
                a.Box(wx, 1.35f, backZ - .14f, 1.36f, 1.18f, .07f, p.beam);
                a.Box(wx, 1.38f, backZ - .16f, 1.24f, 1.08f, .04f, p.trim);
                a.Box(wx, 1.43f, backZ - .18f, 1.14f, .98f, .04f, 0xf5dc8eu);
                a.Box(wx, 1.76f, backZ - .20f, 1.16f, .045f, .03f, p.beam);
                a.Box(wx, 2.08f, backZ - .20f, 1.16f, .045f, .03f, p.beam);
                a.Box(wx - .36f, 1.43f, backZ - .20f, .04f, .98f, .03f, p.beam);
                a.Box(wx + .36f, 1.43f, backZ - .20f, .04f, .98f, .03f, p.beam);
            }

            // Furnishings specific to each Building Kind!
            switch (kind)
            {
                case BuildingInteriorKind.Cottage:
                    BuildCottageFurnishings(a, p, backZ);
                    break;
                case BuildingInteriorKind.Workshop:
                    BuildWorkshopFurnishings(a, p, backZ);
                    break;
                case BuildingInteriorKind.Market:
                    BuildMarketFurnishings(a, p, backZ);
                    break;
                case BuildingInteriorKind.Granary:
                    BuildGranaryFurnishings(a, p, backZ);
                    break;
                case BuildingInteriorKind.Watchtower:
                    BuildWatchtowerFurnishings(a, p, backZ);
                    break;
                default:
                    BuildHallFurnishings(a, p, backZ);
                    break;
            }
        }

        static void BuildCottageFurnishings(Form a, AcademyPalette p, float backZ)
        {
            // Woven Central Carpet
            a.Box(-0.15f, .04f, -.55f, 3.0f, .025f, 2.3f, 0x8f4238u);
            a.Box(-0.15f, .06f, -.55f, 2.65f, .012f, 1.95f, p.trim);

            // 1. Canopy Bed / Kang (卧榻锦被) at back-left (-2.75, 1.95)
            a.Box(-2.75f, .04f, 1.95f, 1.95f, .44f, 1.45f, p.beam);
            a.Box(-2.75f, .48f, 1.95f, 1.80f, .14f, 1.32f, Linen);         // Mattress
            a.Box(-2.95f, .58f, 1.95f, 1.18f, .12f, 1.25f, RedCloth);      // Folded quilt
            a.Box(-2.10f, .60f, 1.95f, .34f, .13f, .68f, 0xeadcb8u);       // Pillow
            // Canopy posts + draped crimson brocade valances & side tie-back curtains
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    a.Box(-2.75f + sx * .90f, .04f, 1.95f + sz * .66f, .09f, 1.95f, .09f, p.beam);
            a.Box(-2.75f, 1.95f, 1.95f, 1.98f, .10f, 1.48f, Gold);
            a.Box(-2.75f, 1.74f, 1.24f, 1.88f, .22f, .05f, RedCloth);
            for (int sx = -1; sx <= 1; sx += 2)
                a.Box(-2.75f + sx * .86f, .52f, 1.26f, .18f, 1.26f, .08f, Shade(RedCloth, -8));

            // 2. Scholar's Writing Desk (书案) at back-center (0.05, 2.15)
            a.Box(0.05f, .04f, 2.15f, 1.65f, .72f, .72f, p.beam);
            a.Box(0.05f, .76f, 2.15f, 1.78f, .08f, .82f, Shade(p.beam, 16));
            a.Round(-0.28f, .86f, 2.15f, .04f, .24f, .045f, 1f, Linen, 6);
            a.Box(0.28f, .85f, 2.15f, .28f, .06f, .20f, 0x2a2828u);        // Inkstone
            Vessel(a, 0.62f, .84f, 2.22f, .09f, .24f, 0x4b747cu);          // Brush-holder celadon vase
            // Hanging ink-wash mountain landscape scroll on back wall behind desk
            a.Box(0.05f, 1.35f, backZ - .15f, .96f, 1.48f, .05f, Gold);
            a.Box(0.05f, 1.45f, backZ - .18f, .78f, 1.24f, .03f, Linen);
            a.Box(-0.10f, 1.68f, backZ - .20f, .44f, .34f, .02f, 0x5c7c6eu); // Distant ink peak
            a.Box(0.18f, 1.58f, backZ - .20f, .34f, .26f, .02f, 0x425e56u);  // Foreground pine ridge
            a.Box(0.26f, 2.42f, backZ - .20f, .10f, .10f, .02f, RedCloth);   // Vermilion artist seal

            // 3. Cooking Hearth / Brick Stove (灶台炊火) at back-right (+2.85, 1.95)
            a.Box(2.85f, .04f, 1.95f, 1.65f, .78f, 1.25f, p.stone);
            a.Box(2.85f, .82f, 1.95f, 1.72f, .08f, 1.32f, Shade(p.stone, 14));
            a.Round(2.65f, .88f, 1.85f, .36f, .36f, .24f, .85f, DarkWood, 10); // Iron pot
            a.Box(2.55f, .20f, 1.32f, .48f, .36f, .08f, 0xf27e24u);            // Glowing stove mouth
            a.Box(2.55f, .26f, 1.30f, .30f, .20f, .05f, 0xfad254u);            // Flame core
            a.Box(3.15f, .86f, 2.35f, .46f, 2.45f, .46f, Shade(p.stone, -8));  // Chimney flue
            // Stacked firewood beside stove
            for (int f = 0; f < 3; f++)
                a.Round(3.45f, .10f + f * .11f, 1.15f, .07f, .07f, .46f, 1f, 0x7c5434u, 6);

            // 4. Family Dining Table & Stools (餐桌与方凳) at center-front (-0.15, -0.78)
            a.Box(-0.15f, .04f, -.78f, 1.15f, .68f, .95f, p.beam);
            a.Box(-0.15f, .72f, -.78f, 1.30f, .08f, 1.08f, Shade(p.beam, 18));
            Vessel(a, -0.15f, .80f, -.78f, .12f, .24f, Gold);                  // Teapot
            a.Round(-0.42f, .80f, -.65f, .11f, .11f, .09f, .85f, Linen, 8);    // Bowl 1
            a.Round(0.18f, .80f, -.92f, .11f, .11f, .09f, .85f, Linen, 8);     // Bowl 2
            a.Box(-1.05f, .04f, -.78f, .42f, .42f, .42f, Shade(p.beam, 8));    // Left stool
            a.Box(0.75f, .04f, -.78f, .42f, .42f, .42f, Shade(p.beam, 8));     // Right stool

            // 5. Open 4-Post Wooden Weaving Loom (木质织布机) at left-mid (-3.15, -0.45)
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    a.Box(-3.15f + sx * .42f, .04f, -.45f + sz * .50f, .08f, 1.25f, .08f, p.beam);
            a.Box(-3.15f, 1.24f, -.45f, .92f, .07f, 1.08f, Shade(p.beam, 12));
            a.Box(-3.15f, .74f, -.45f, .76f, .05f, .96f, Linen);               // Stretched cloth
            a.Box(-3.15f, .44f, -.45f, .86f, .06f, .08f, p.trim);              // Treadle bar
        }

        static void BuildWorkshopFurnishings(Form a, AcademyPalette p, float backZ)
        {
            // 1. Brick Forge & Glowing Coals (铁匠红炉) at right (+2.85, 1.45)
            a.Box(2.85f, .04f, 1.45f, 1.65f, .92f, 1.45f, Shade(p.stone, -10));
            a.Round(2.65f, .96f, 1.45f, .48f, .48f, .18f, .55f, 0xe86b28u, 8);
            a.Round(2.65f, 1.05f, 1.45f, .26f, .26f, .22f, .25f, 0xfad256u, 6);
            a.Box(3.15f, .96f, 1.90f, .62f, 2.35f, .62f, Shade(p.stone, -16)); // Chimney hood
            // Anvil on heavy stump
            a.Round(1.85f, .04f, 1.55f, .28f, .28f, .52f, 1f, DarkWood, 8);
            a.Box(1.85f, .56f, 1.55f, .58f, .26f, .30f, 0x3b3e44u);

            // 2. Long Carpentry Workbench (木工作台) at center (-0.35, 0.30)
            a.Box(-0.35f, .04f, .30f, 2.55f, .78f, .95f, p.beam);
            a.Box(-0.35f, .82f, .30f, 2.75f, .10f, 1.08f, Shade(p.beam, 16));
            // Half-carved pine beam on workbench
            a.Box(-0.35f, .92f, .30f, 2.15f, .18f, .22f, 0xb88b52u);

            // 3. Stacked Timber Logs & Tool Rack at left (-2.95, 1.45)
            for (int r = 0; r < 3; r++)
                for (int k = 0; k < 3 - r; k++)
                    a.Round(-3.15f + k * .32f + r * .16f, .18f + r * .26f, 1.55f, .14f, .14f, 1.85f, 1f, 0x8e6238u, 8);
            // Supply barrels
            a.Round(-2.95f, .04f, -.95f, .36f, .36f, .74f, .95f, 0x7c5434u, 10);
            a.Round(-2.25f, .04f, -1.25f, .34f, .34f, .72f, .95f, 0x6e4a2eu, 10);
        }

        static void BuildMarketFurnishings(Form a, AcademyPalette p, float backZ)
        {
            // 1. Long Shop Counter (商肆柜台) at back-left (-1.45, 1.05)
            a.Box(-1.45f, .04f, 1.05f, 3.15f, .86f, .72f, p.beam);
            a.Box(-1.45f, .90f, 1.05f, 3.30f, .09f, .86f, Shade(p.beam, 16));
            // Silk bolts & ceramic vessels on counter
            a.Round(-2.25f, .99f, 1.05f, .14f, .42f, .14f, 1f, RedCloth, 8);
            a.Round(-1.85f, .99f, 1.05f, .14f, .42f, .14f, 1f, 0x3b6c8cu, 8);
            Vessel(a, -0.75f, .99f, 1.05f, .15f, .34f, Gold);
            // Back merchandise shelves
            a.Box(-1.45f, .04f, 2.55f, 3.20f, 2.15f, .52f, Shade(p.beam, -8));
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 5; col++)
                    Vessel(a, -2.65f + col * .60f, .55f + row * .58f, 2.48f, .14f, .30f,
                        (col + row) % 2 == 0 ? 0x9c6b42u : 0x4b747cu);

            // 2. Spice & Grain Sacks along left wall
            for (int i = 0; i < 3; i++)
                a.Round(-3.35f, .04f, -.20f - i * .68f, .34f, .30f, .62f, .75f, 0xcab486u, 8);

            // 3. Tea House Table & Stools at right (+1.95, 0.15)
            a.Box(1.95f, .04f, .15f, 1.15f, .70f, 1.15f, p.beam);
            a.Box(1.95f, .74f, .15f, 1.28f, .08f, 1.28f, Shade(p.beam, 18));
            Vessel(a, 1.95f, .82f, .15f, .12f, .24f, 0x3c6b5cu);
            a.Box(1.10f, .04f, .15f, .40f, .42f, .40f, p.beam);
            a.Box(2.80f, .04f, .15f, .40f, .42f, .40f, p.beam);

            // Hanging Shop Banners on back wall
            Banner(a, 1.85f, 2.65f, backZ - .18f, .56f, 1.35f, RedCloth);
            Banner(a, 2.75f, 2.65f, backZ - .18f, .56f, 1.35f, p.trim);
        }

        static void BuildGranaryFurnishings(Form a, AcademyPalette p, float backZ)
        {
            // Raised Moisture-Proof Timber Floor Deck (防潮高台)
            a.Box(0, .04f, 0, 7.6f, .06f, 5.4f, 0x8b6a48u);

            // Left & Right Towering Grain Bins + Bulging Grain Sacks (米粮高垛)
            for (int side = -1; side <= 1; side += 2)
            {
                float gx = side * 2.75f;
                a.Box(gx, .10f, .85f, 1.65f, 1.15f, 2.85f, Shade(p.beam, 8));
                a.Box(gx, 1.18f, .85f, 1.48f, .20f, 2.65f, 0xd8b868u); // Golden grain pile inside bin!
                for (int r = 0; r < 2; r++)
                    for (int k = 0; k < 3; k++)
                        a.Round(side * 2.45f, .10f + r * .46f, -1.25f + k * .58f, .38f, .30f, .50f, .82f, 0xcab07cu, 8);
            }

            // Central Granary Tally Desk (司仓核账案) at (0, 0.10, 2.15)
            a.Box(0, .10f, 2.15f, 1.55f, .76f, .76f, p.beam);
            a.Box(0, .86f, 2.15f, 1.68f, .08f, .86f, Shade(p.beam, 16));
            for (int k = -1; k <= 1; k++)
                a.Round(k * .16f, .95f, 2.15f, .045f, .26f, .045f, 1f, Linen, 6);
        }

        static void BuildWatchtowerFurnishings(Form a, AcademyPalette p, float backZ)
        {
            // 1. Tactical Defense Map Table (城防沙盘案) at (0.10, 0.04, 0.60)
            a.Box(0.10f, .04f, .60f, 1.85f, .76f, 1.18f, p.beam);
            a.Box(0.10f, .80f, .60f, 1.98f, .08f, 1.30f, Shade(p.beam, 14));
            a.Box(0.10f, .88f, .60f, 1.65f, .04f, .98f, 0xd8c89cu);        // Rolled military map
            a.Box(-0.25f, .92f, .60f, .14f, .16f, .14f, RedCloth);         // Map markers
            a.Box(0.35f, .92f, .52f, .14f, .16f, .14f, 0x3b6c94u);

            // 2. Weapon Rack (刀枪弓弩兵架) at back-left (-2.65, 2.15)
            a.Box(-2.65f, .04f, 2.15f, 1.85f, .18f, .46f, DarkWood);
            a.Box(-2.65f, 1.35f, 2.15f, 1.85f, .12f, .18f, DarkWood);
            for (int i = 0; i < 6; i++)
            {
                float sx = -3.30f + i * .26f;
                a.Box(sx, .18f, 2.15f, .06f, 1.95f, .06f, 0x7b5636u);      // Spear shafts
                a.Box(sx, 2.12f, 2.15f, .09f, .24f, .04f, 0xc2c8ceu);      // Steel tips
            }

            // 3. Glowing Watch Brazier (值夜火盆) at right (+2.55, -0.35)
            a.Round(2.55f, .04f, -.35f, .48f, .48f, .42f, 1.15f, DarkWood, 10);
            a.Round(2.55f, .44f, -.35f, .34f, .34f, .18f, .35f, 0xe8762cu, 8);
            a.Round(2.55f, .54f, -.35f, .16f, .16f, .22f, .15f, 0xf8cc52u, 6);

            // 4. Timber Ladder to Battlements at back-right (+2.85, 2.45)
            a.Box(2.55f, .04f, 2.45f, .09f, 3.25f, .09f, p.beam);
            a.Box(3.15f, .04f, 2.45f, .09f, 3.25f, .09f, p.beam);
            for (int r = 0; r < 8; r++)
                a.Box(2.85f, .35f + r * .38f, 2.45f, .62f, .07f, .07f, Shade(p.beam, 12));
        }

        static void BuildHallFurnishings(Form a, AcademyPalette p, float backZ)
        {
            // Ceremonial Runner Rug
            a.Box(0, .04f, -.25f, 2.25f, .025f, 4.65f, RedCloth);
            a.Box(0, .062f, -.25f, 1.95f, .01f, 4.40f, p.trim);

            // Raised Magistrate Dais + Lacquer Desk at back-center (0, 0.04, 1.85)
            a.Box(0, .04f, 1.95f, 4.20f, .18f, 1.85f, p.stone);
            a.Box(0, .22f, 1.25f, 1.95f, .76f, .74f, p.beam);
            a.Box(0, .98f, 1.25f, 2.12f, .09f, .86f, Shade(p.beam, 16));
            Vessel(a, .55f, 1.07f, 1.25f, .12f, .26f, Gold);
            // Official Painted Landscape Folding Screen + Overhead Gilded Magistrate Plaque
            for (int i = -2; i <= 2; i++)
            {
                float px = i * .66f;
                a.Box(px, .22f, 2.68f, .62f, 2.05f, .07f, Gold);
                a.Box(px, .36f, 2.64f, .50f, 1.72f, .04f, 0xe4d5aeu);
                a.Box(px, .58f + (i == 0 ? .24f : .10f), 2.61f, .40f, .32f, .02f, 0x5c7c6eu);
                a.Box(px, 1.86f, 2.61f, .34f, .06f, .02f, RedCloth);
            }
            a.Box(0, 2.38f, 2.74f, 2.20f, .56f, .12f, Gold);
            a.Box(0, 2.46f, 2.67f, 1.98f, .40f, .04f, 0x203c36u);
            for (int g = -1; g <= 1; g++)
                a.Box(g * .46f, 2.58f, 2.63f, .24f, .18f, .02f, Gold);
            // Twin standing brass candle lanterns flanking the dais
            for (int s = -1; s <= 1; s += 2)
            {
                float cx = s * 1.88f;
                a.Round(cx, .22f, 1.32f, .16f, .16f, .10f, .85f, Gold, 8);
                a.Round(cx, .32f, 1.32f, .045f, .045f, .96f, 1f, Gold, 6);
                a.Round(cx, 1.26f, 1.32f, .12f, .12f, .20f, .85f, 0xf8ce56u, 8);
            }
            // Side Clerks' Desks
            for (int side = -1; side <= 1; side += 2)
            {
                a.Box(side * 2.75f, .04f, .45f, .86f, .72f, 1.38f, p.beam);
                a.Box(side * 2.75f, .76f, .45f, .96f, .08f, 1.50f, Shade(p.beam, 14));
            }
        }

        // ---------- Grand CK3-Style 3D Royal Court Throne Hall ----------

        static void BuildRoyalCourtGeometry(Form a, AcademyStyle style, bool cutaway,
            ResidentialStyle? region=null,int design=0)
        {
            var p = AcademyPaletteFor(style);
            float hallW = 12.4f, hallD = 10.6f, wallH = 5.65f;
            float backZ = hallD * .5f, frontZ = -hallD * .5f;

            // 1. Grand Checkered Palace Stone Floor
            uint marbleA = style == AcademyStyle.Huaxia || style == AcademyStyle.Japan ? 0x766454u : 0xd4c6acu;
            uint marbleB = Shade(marbleA, -16);
            a.Box(0, -.20f, 0, hallW + .8f, .20f, hallD + .8f, Shade(p.stone, -30));
            int nx = region.HasValue?6+region.Value.Divisions:8, nz = 7;
            float tw = hallW / nx, td = hallD / nz;
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                    a.Box(-hallW * .5f + (ix + .5f) * tw, 0f, frontZ + (iz + .5f) * td,
                        tw - .03f, .05f, td - .03f, ((ix + iz) & 1) == 0 ? marbleA : marbleB);

            // 2. Royal Crimson & Gold Carpet leading from entrance straight up to Throne Dais!
            uint carpet = style == AcademyStyle.Islamic ? p.roof
                : style == AcademyStyle.Roma || style == AcademyStyle.Viking ? 0x8f2428u
                : RedCloth;
            if(region.HasValue)carpet=AudienceCloth(region.Value,design);
            a.Box(0, .05f, -1.05f, 3.05f, .03f, 7.20f, carpet);
            a.Box(0, .078f, -1.05f, 2.65f, .012f, 6.95f, Gold);
            a.Box(0, .088f, -1.05f, 2.38f, .010f, 6.80f, carpet);

            // 3. Elevated Grand Throne Dais (丹陛宝座台) + 3 Broad Steps!
            float daisH = .58f;
            float daisTop = .05f + daisH;
            a.Box(0, .05f, 3.10f, 7.60f, daisH, 3.45f, p.stone);
            a.Box(0, daisTop - .06f, 3.10f, 7.80f, .07f, 3.60f, Shade(p.stone, 18));
            a.Box(0, daisTop, 3.10f, 6.80f, .03f, 2.85f, carpet);
            Steps(a, 0, 1.15f, daisTop, 3.15f, .92f, 4);

            // Side Marble Balustrades + Carved Lotus Newel Posts framing the Throne Dais
            for (int side = -1; side <= 1; side += 2)
            {
                a.Box(side * 2.75f, daisTop, 1.48f, 1.85f, .54f, .16f, Shade(p.stone, 12));
                a.Box(side * 2.75f, daisTop + .54f, 1.48f, 1.94f, .09f, .22f, Shade(p.stone, 22));
                for (int b = 0; b < 3; b++)
                {
                    float bx = side * (1.80f + b * .92f);
                    a.Box(bx, daisTop, 1.48f, .22f, .76f, .22f, Shade(p.stone, 16));
                    a.Round(bx, daisTop + .76f, 1.48f, .14f, .14f, .18f, .78f, Gold, 8);
                }
            }

            // 4. Ornate Carved Royal Throne (金銮宝座 / 黄金王座) at (0, daisTop, 3.36)
            float tz = 3.36f;
            a.Box(0, daisTop, tz - .22f, 2.10f, .12f, 1.95f, Gold);             // Broad royal throne plinth
            a.Box(0, daisTop + .12f, tz - .68f, 1.15f, .10f, .44f, RedCloth);   // Velvet royal footstool
            a.Box(0, daisTop + .12f, tz, 1.32f, .42f, .94f, p.beam);            // Throne seat base
            a.Box(0, daisTop + .54f, tz, 1.24f, .11f, .88f, RedCloth);          // Brocade velvet cushion
            // Tall ornate golden backrest + sculpted sunburst dragon crest rising cleanly behind the Monarch!
            a.Box(0, daisTop + .54f, tz + .44f, 1.64f, 2.10f, .18f, p.beam);
            a.Box(0, daisTop + .68f, tz + .36f, 1.38f, 1.82f, .08f, Gold);
            a.Box(0, daisTop + .82f, tz + .31f, 1.10f, 1.52f, .06f, RedCloth);
            // Sunburst / Imperial Seal Medallion inlaid on backrest
            a.Round(0, daisTop + 1.66f, tz + .27f, .36f, .36f, .05f, 1f, Gold, 12);
            a.Round(0, daisTop + 1.66f, tz + .24f, .24f, .24f, .04f, 1f, Shade(RedCloth, -10), 10);
            a.Round(0, daisTop + 1.66f, tz + .22f, .12f, .12f, .04f, 1f, Gold, 8);
            a.Round(0, daisTop + 2.62f, tz + .42f, .44f, .15f, .44f, 1f, Gold, 12);
            // Carved Armrests + side scroll wings
            for (int side = -1; side <= 1; side += 2)
            {
                a.Box(side * .70f, daisTop + .48f, tz + .02f, .18f, .46f, .92f, Gold);
                a.Box(side * .70f, daisTop + .92f, tz + .02f, .24f, .09f, .98f, Shade(Gold, 16));
                a.Box(side * .92f, daisTop + .95f, tz + .42f, .22f, 1.32f, .10f, Gold);
            }

            // Ceremonial Imperial Canopy (御顶华盖) + Gilded Hanging Valances & Overhead Royal Plaque!
            for (int sx = -1; sx <= 1; sx += 2)
                a.Round(sx * 1.42f, daisTop, tz + .48f, .12f, .12f, 3.18f, 1f, RedCloth, 10);
            a.Box(0, daisTop + 3.12f, tz + .15f, 3.35f, .22f, 2.02f, p.roof);
            a.Box(0, daisTop + 3.32f, tz + .15f, 2.88f, .18f, 1.60f, Gold);
            a.Box(0, daisTop + 2.94f, tz - .82f, 3.24f, .20f, .06f, RedCloth); // Front brocade valance
            for (int t = -3; t <= 3; t++)
                a.Box(t * .46f, daisTop + 2.80f, tz - .84f, .07f, .16f, .04f, Gold); // Gold tassels
            // Gilded Overhead Royal Sovereignty Plaque (正大光明 / 御匾)
            a.Box(0, daisTop + 3.68f, tz - .15f, 2.65f, .64f, .14f, Gold);
            a.Box(0, daisTop + 3.76f, tz - .23f, 2.40f, .48f, .05f, 0x203444u);
            for (int g = -1; g <= 1; g++)
                a.Box(g * .56f, daisTop + 3.90f, tz - .27f, .28f, .22f, .03f, Gold);

            if(region.HasValue)CourtCanopy(a,region.Value,design,carpet);

            // 5. Back Throne Hall Wall + Grand Imperial Screen + Twin Tapestry Banners
            uint wallTint = Shade(p.wall, -6);
            a.Box(0, 0, backZ, hallW + .4f, wallH, .34f, wallTint);
            a.Box(0, 0, backZ - .18f, hallW, .65f, .10f, p.stone);
            a.Box(0, wallH - .34f, backZ - .20f, hallW + .2f, .36f, .28f, p.beam);

            // Gilded Imperial Backdrop Screen behind the Canopy with inlaid landscape relief bands
            for (int i = -2; i <= 2; i++)
            {
                float sx = i * 1.02f;
                a.Box(sx, daisTop, backZ - .26f, .94f, 3.50f, .09f, Gold);
                a.Box(sx, daisTop + .18f, backZ - .31f, .78f, 3.12f, .05f, Shade(carpet, -12));
                a.Box(sx, daisTop + 1.55f, backZ - .34f, .54f, .14f, .03f, Gold);
            }
            // Twin Royal Banners left & right of dais with gilded crossbars
            for (int side = -1; side <= 1; side += 2)
            {
                a.Box(side * 3.85f, wallH - .74f, backZ - .22f, 1.04f, .08f, .08f, Gold);
                Banner(a, side * 3.85f, wallH - .80f, backZ - .24f, .88f, 2.85f, carpet);
                a.Box(side * 5.05f, wallH - .89f, backZ - .22f, .88f, .08f, .08f, Gold);
                Banner(a, side * 5.05f, wallH - .95f, backZ - .24f, .72f, 2.45f, p.trim);
            }

            // 6. Left & Right Cutaway Side Walls + Twin Monumental Colonnades (4 Pillars per Side)
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * hallW * .5f;
                a.Box(wx, 0, .65f, .30f, wallH, hallD - 1.35f, wallTint);
                a.Box(wx - side * .16f, 0, .65f, .10f, .62f, hallD - 1.45f, p.stone);
                a.Box(wx - side * .16f, wallH - .32f, .65f, .26f, .32f, hallD - 1.30f, p.beam);

                int posts=region.HasValue ? 3+design/5:4;
                for (int i = 0; i < posts; i++)
                {
                    float pz = Mathf.Lerp(-3.4f, 3.8f, (float)i/(posts-1));
                    float px = side * (hallW * .5f - 1.15f);
                    a.Box(px, 0, pz, .72f, .28f, .72f, p.stone);
                    a.Box(px, .28f, pz, .56f, .10f, .56f, Gold);
                    a.Round(px, .38f, pz, .26f, .26f, wallH - .84f, .92f,
                        style == AcademyStyle.Huaxia || style == AcademyStyle.Japan ? RedCloth : p.stone, 12);
                    a.Box(px, wallH - .52f, pz, .78f, .14f, .78f, Gold);
                    a.Box(px, wallH - .38f, pz, .92f, .14f, .92f, p.beam);
                    // Side wall banners & draped velvet curtains between columns
                    if (i+1 < posts)
                        Banner(a, wx - side * .22f, wallH - 1.15f, pz + 3.6f/(posts-1), .14f, 2.25f, i % 2 == 0 ? carpet : p.trim);
                    if (region.HasValue)AudienceCapital(a,region.Value,design,px,pz,wallH);
                }
            }

            // Overhead Coffered Palace Ceiling Crossbeams & 6 Ornate Hanging Palace Lanterns
            for (int side = -1; side <= 1; side += 2)
                a.Box(side * 3.15f, wallH - .24f, .45f, .22f, .22f, hallD - 1.6f, p.beam);
            for (int i = 0; i < 3; i++)
            {
                float bz = -2.0f + i * 2.6f;
                if (!cutaway) a.Box(0, wallH - .36f, bz, hallW - .8f, .28f, .26f, p.beam);
                else for (int side=-1;side<=1;side+=2)
                    a.Box(side*4.35f,wallH-.36f,bz,2.90f,.28f,.26f,p.beam);
                for (int side = -1; side <= 1; side += 2)
                {
                    float lx = side * 3.15f;
                    a.Box(lx, wallH - 1.15f, bz, .06f, .82f, .06f, Gold);
                    a.Round(lx, wallH - 1.62f, bz, .28f, .28f, .52f, .90f, 0xf8c650u, 10);
                    a.Box(lx, wallH - 1.14f, bz, .38f, .08f, .38f, Gold);
                    a.Box(lx, wallH - 1.66f, bz, .34f, .08f, .34f, Gold);
                    a.Box(lx, wallH - 1.96f, bz, .06f, .30f, .06f, RedCloth); // Hanging crimson lantern tassel
                }
            }

            // 7. Four Sculpted Tripod Bronze Fire Braziers flanking the Red Carpet (鎏金三足宫廷火盆)
            for (int side = -1; side <= 1; side += 2)
                for (int row = 0; row < 2; row++)
                {
                    float bx = side * 2.25f;
                    float bz = row == 0 ? -2.35f : 0.45f;
                    a.Round(bx, .05f, bz, .42f, .42f, .14f, .92f, p.stone, 10);
                    // Tripod bronze legs supporting the bowl
                    for (int leg = 0; leg < 3; leg++)
                    {
                        float ang = leg * Mathf.PI * 2f / 3f + .3f;
                        a.Box(bx + Mathf.Cos(ang) * .20f, .18f, bz + Mathf.Sin(ang) * .20f, .08f, .36f, .08f, DarkWood);
                    }
                    a.Round(bx, .42f, bz, .32f, .32f, .38f, 1.24f, Gold, 12);
                    a.Round(bx, .78f, bz, .35f, .35f, .18f, .42f, 0xf27a24u, 8);
                    a.Round(bx, .88f, bz, .20f, .20f, .30f, .15f, 0xfcd658u, 6);
                }
        }

        // ---------- Versatile Articulated 3D Character Rig (Monarch / Lady / Child / Guard / Civilian) ----------

        public static InteriorScholarRig CreateInteriorCharacter(
            Transform parent, string name, uint robeRgb, uint accentRgb,
            bool isFemale, bool isChild, bool isMonarch, bool isGuard, int layer)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.gameObject.layer = layer;

            // Body
            var bodyForm = new Form(false);
            float skirtW = isFemale ? .32f : .27f;
            bodyForm.Round(0, 0f, 0, skirtW, .24f, .62f, isFemale ? .64f : .74f, robeRgb, 10);
            bodyForm.Round(0, .60f, 0, isMonarch ? .25f : .21f, .18f, .50f, 1.08f, robeRgb, 10);
            bodyForm.Round(0, .58f, 0, .23f, .19f, .10f, .98f, accentRgb, 10);
            bodyForm.Box(0, .86f, -.14f, .13f, .24f, .06f, isMonarch ? Gold : Linen);
            if (isMonarch)
            {
                // Royal broad golden shoulder mantle (御披锦肩)
                bodyForm.Box(0, .98f, .02f, .62f, .14f, .38f, Gold);
                bodyForm.Box(0, .22f, .16f, .52f, .78f, .08f, Shade(robeRgb, -18)); // Flowing royal cape
            }
            else if (isGuard)
            {
                // Chest breastplate armor
                bodyForm.Box(0, .68f, -.04f, .40f, .38f, .28f, 0x7b828au);
            }
            bodyForm.Box(-.10f, 0f, -.05f, .12f, .09f, .22f, DarkWood);
            bodyForm.Box(.10f, 0f, -.05f, .12f, .09f, .22f, DarkWood);
            var bodyGo = InteriorInstance(root, "Body", bodyForm.Finish(name + "_Body"), layer);

            // Head
            var headPivot = new GameObject("Head").transform;
            headPivot.SetParent(bodyGo.transform, false);
            headPivot.localPosition = new Vector3(0, 1.10f, 0);
            headPivot.gameObject.layer = layer;
            var headForm = new Form(false);
            headForm.Round(0, 0f, 0, .09f, .09f, .10f, 1f, Skin, 8);
            headForm.Round(0, .08f, 0, .165f, .155f, .24f, 1.02f, Skin, 10);
            headForm.Round(0, .26f, .01f, .178f, .170f, .10f, .78f, Hair, 10);
            if (isMonarch)
            {
                // Ornate Imperial / Royal Golden Crown (冕冠 / 王冠)
                headForm.Round(0, .31f, 0, .18f, .18f, .16f, 1.08f, Gold, 10);
                headForm.Box(0, .46f, 0, .34f, .06f, .32f, Gold);
                headForm.Box(0, .43f, -.16f, .26f, .08f, .03f, 0xf2e8c8u); // Tassels
                if (!isFemale) headForm.Round(0, .02f, -.13f, .07f, .05f, .10f, .50f, Hair, 6);
            }
            else if (isGuard)
            {
                // Steel helmet with red crest
                headForm.Round(0, .28f, 0, .19f, .18f, .17f, .72f, 0x7b828au, 10);
                headForm.Box(0, .44f, 0, .07f, .14f, .18f, RedCloth);
            }
            else if (isFemale)
            {
                // High bun + golden hairpin (发髻与步摇)
                headForm.Round(0, .33f, .04f, .12f, .12f, .13f, .82f, Hair, 8);
                headForm.Box(0, .39f, .04f, .28f, .035f, .04f, Gold);
            }
            else if (!isChild)
            {
                headForm.Round(0, .31f, 0, .17f, .16f, .10f, .90f, accentRgb, 8);
            }
            InteriorInstance(headPivot, "HeadMesh", headForm.Finish(name + "_Head"), layer);

            // Right Arm
            var rArmPivot = new GameObject("RightArm").transform;
            rArmPivot.SetParent(bodyGo.transform, false);
            rArmPivot.localPosition = new Vector3(.26f, 1.02f, 0);
            rArmPivot.gameObject.layer = layer;
            var rArmForm = new Form(false);
            rArmForm.Box(0, -.36f, -.04f, .13f, .38f, .14f, robeRgb);
            rArmForm.Box(0, -.40f, -.04f, .14f, .06f, .15f, accentRgb);
            rArmForm.Round(0, -.45f, -.06f, .06f, .06f, .09f, .9f, Skin, 6);
            if (isGuard)
            {
                // Tall Ceremonial Halberd / Spear
                rArmForm.Box(0, -.95f, -.12f, .055f, 2.35f, .055f, DarkWood);
                rArmForm.Box(0, 1.38f, -.12f, .10f, .34f, .04f, 0xd0d6dcu);
                rArmForm.Box(0, 1.24f, -.12f, .14f, .09f, .06f, RedCloth);
            }
            else if (isMonarch)
            {
                // Royal Jade Scepter / Tablet (玉圭 / 权杖)
                rArmForm.Box(0, -.42f, -.18f, .06f, .06f, .32f, Gold);
            }
            InteriorInstance(rArmPivot, "RightArmMesh", rArmForm.Finish(name + "_RArm"), layer);

            // Left Arm
            var lArmPivot = new GameObject("LeftArm").transform;
            lArmPivot.SetParent(bodyGo.transform, false);
            lArmPivot.localPosition = new Vector3(-.26f, 1.02f, 0);
            lArmPivot.gameObject.layer = layer;
            var lArmForm = new Form(false);
            lArmForm.Box(0, -.36f, -.04f, .13f, .38f, .14f, robeRgb);
            lArmForm.Box(0, -.40f, -.04f, .14f, .06f, .15f, accentRgb);
            lArmForm.Round(0, -.45f, -.06f, .06f, .06f, .09f, .9f, Skin, 6);
            InteriorInstance(lArmPivot, "LeftArmMesh", lArmForm.Finish(name + "_LArm"), layer);

            if (isChild) root.localScale = Vector3.one * 0.68f;

            return new InteriorScholarRig
            {
                Root = root,
                Body = bodyGo.transform,
                Head = headPivot,
                RightArm = rArmPivot,
                LeftArm = lArmPivot
            };
        }

        static uint Scale(uint c, float f)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(((c >> 16) & 255) * f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(((c >> 8) & 255) * f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt((c & 255) * f), 0, 255);
            return (uint)((r << 16) | (g << 8) | b);
        }

        public static GameObject BuildPortraitBackdrop(Transform parent, uint teamRgb, uint accentRgb, int layer)
        {
            var a = new Form(false);
            uint darkStone = 0x2c2520u;
            uint warmStone = 0x4a3f36u;
            uint stoneEdge = 0x5e5145u;
            // Deep, desaturated faction cloth so the lit soldier always pops cleanly in front (no same-color merging!)
            uint deepTeam = Scale(teamRgb, 0.30f);
            uint midTeam = Scale(teamRgb, 0.46f);
            uint foldHi = Scale(teamRgb, 0.56f);

            // Recessed vaulted stone war-hall niche with ashlar block courses
            a.Box(0f, 0.0f, 1.40f, 4.60f, 3.70f, 0.16f, darkStone);
            for (int row = 0; row < 7; row++)
            {
                float ry = 0.18f + row * 0.50f;
                a.Box(0f, ry, 1.31f, 4.50f, 0.025f, 0.02f, Scale(darkStone, 0.72f)); // mortar course
            }

            // Twin fluted stone pilasters framing the portrait arch
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 1.22f, 0.0f, 1.18f, 0.36f, 3.25f, 0.32f, warmStone);
                a.Box(s * 1.22f, 0.0f, 1.10f, 0.42f, 0.24f, 0.36f, stoneEdge);
                a.Box(s * 1.22f, 2.55f, 1.10f, 0.46f, 0.18f, 0.38f, Gold);
                for (int f = -1; f <= 1; f++)
                    a.Box(s * 1.22f + f * 0.09f, 0.26f, 1.015f, 0.03f, 2.26f, 0.02f, Scale(warmStone, 0.70f));
                // Glowing wall torch sconce casting warm hero rim light (pushed outward so it never sits behind the head)
                float tx = s * 1.50f;
                a.Box(tx, 1.70f, 1.02f, 0.08f, 0.26f, 0.16f, DarkWood);
                a.Round(tx, 1.96f, 1.00f, 0.075f, 0.075f, 0.16f, 0.35f, 0xf28c2cu, 8);
                a.Round(tx, 2.04f, 1.00f, 0.042f, 0.042f, 0.14f, 0.15f, 0xfce068u, 6);
            }
            // Overhead carved arch lintel + gilded cornice bar (kept high above helmets)
            a.Box(0f, 2.80f, 1.14f, 2.95f, 0.30f, 0.36f, warmStone);
            a.Box(0f, 2.74f, 1.06f, 2.45f, 0.06f, 0.10f, Gold);

            // Pleated heraldic faction war banner hanging deep in the niche
            a.Box(0f, 0.30f, 1.24f, 1.92f, 2.40f, 0.05f, deepTeam);
            for (int k = -3; k <= 3; k++)
                a.Box(k * 0.26f, 0.30f, 1.21f, 0.11f, 2.36f, 0.03f, (k & 1) == 0 ? midTeam : deepTeam);
            // Gilded hem & a single high heraldic crest medallion ABOVE head height
            a.Box(0f, 2.62f, 1.20f, 1.96f, 0.06f, 0.04f, Gold);
            a.Box(0f, 0.30f, 1.20f, 1.96f, 0.05f, 0.04f, Scale(Gold, 0.8f));
            a.Round(0f, 2.36f, 1.17f, 0.20f, 0.20f, 0.03f, 1f, Gold, 12);
            a.Round(0f, 2.36f, 1.15f, 0.14f, 0.14f, 0.03f, 1f, foldHi, 12);

            // Stone plinth floor so camera angles never see empty void
            a.Box(0f, -0.10f, 0.10f, 4.60f, 0.10f, 3.30f, darkStone);

            return InteriorInstance(parent, "PortraitBackdrop", a.Finish("PortraitBackdrop"), layer);
        }

        public static GameObject BuildPortraitArmProp(Transform parent, RtsArmType arm, uint teamRgb, int layer)
        {
            var a = new Form(false);
            switch (arm)
            {
                case RtsArmType.Archer:
                    // Quiver with fletched arrows peeking over left shoulder + wooden bow arc!
                    a.Round(-0.24f, 0.92f, 0.18f, 0.08f, 0.08f, 0.52f, 0.85f, DarkWood, 8);
                    for (int k = -1; k <= 1; k++)
                        a.Box(-0.24f + k * 0.04f, 1.38f, 0.18f, 0.03f, 0.18f, 0.03f, Linen);
                    a.Box(0.36f, 0.86f, -0.06f, 0.045f, 0.82f, 0.055f, 0x8e6238u);
                    break;

                case RtsArmType.Cavalry:
                    // Tall Cavalry Lance + Crimson Pennant beside shoulder
                    a.Box(-0.38f, 0.60f, 0.05f, 0.045f, 1.35f, 0.045f, DarkWood);
                    a.Box(-0.38f, 1.88f, 0.05f, 0.07f, 0.22f, 0.04f, 0xd4dae0u);
                    a.Box(-0.22f, 1.56f, 0.06f, 0.34f, 0.22f, 0.025f, teamRgb);
                    break;

                case RtsArmType.Artillery:
                    // Gleaming Bronze Cannon Barrel + Iron Wheel rim right behind/beside gunner!
                    a.Round(0.34f, 0.96f, -0.10f, 0.11f, 0.11f, 0.58f, 0.82f, 0xb88c42u, 10);
                    a.Round(0.34f, 0.96f, -0.38f, 0.13f, 0.13f, 0.08f, 1f, Gold, 10);
                    a.Round(-0.34f, 0.86f, 0.14f, 0.24f, 0.06f, 0.24f, 1f, DarkWood, 10);
                    break;

                default: // Infantry shield rim peeking on left
                    a.Box(-0.34f, 0.72f, -0.14f, 0.28f, 0.56f, 0.06f, Shade(teamRgb, -8));
                    a.Box(-0.34f, 0.74f, -0.17f, 0.22f, 0.48f, 0.03f, Gold);
                    break;
            }
            return InteriorInstance(parent, $"PortraitProp_{arm}", a.Finish($"PortraitProp_{arm}"), layer);
        }
    }
}
