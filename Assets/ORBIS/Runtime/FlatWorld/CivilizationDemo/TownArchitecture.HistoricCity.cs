using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Historically authentic Ancient &amp; Medieval Great City 3D District Blocks, Monumental Landmarks,
    /// Urban Canals, Arch Bridges, Harbor Quays &amp; Outer Ramparts (14m x 14m unified block footprint).
    /// All geometry shares ORBIS's lit TownArchitecture shader, build-progress cut, shadows &amp; warm night lantern glow.
    /// </summary>
    public static partial class TownArchitecture
    {
        internal const float HistoricUnitSize = 14.0f;

        static readonly Dictionary<(int, int, bool), Mesh> historicBlockMeshes = new Dictionary<(int, int, bool), Mesh>();
        static readonly Dictionary<(int, int), Mesh> historicBlockGlows = new Dictionary<(int, int), Mesh>();
        static readonly Dictionary<(int, int, bool), Mesh> historicOuterWalls = new Dictionary<(int, int, bool), Mesh>();
        static readonly Dictionary<(int, int, bool), Mesh> historicOuterGates = new Dictionary<(int, int, bool), Mesh>();
        static Mesh historicCanalUnitMesh;

        // Historic architectural palette accents
        const uint HRammedEarth = 0xb89d74;
        const uint HGrayBrick   = 0x7a7e82;
        const uint HTileDark    = 0x454e59;
        const uint HTileBlue    = 0x3b586e;
        const uint HVermilion   = 0xa8382e;
        const uint HGold        = 0xd6ae4e;
        const uint HTurquoise   = 0x2f8e93;
        const uint HPorphyry    = 0x6f2d3e;
        const uint HMarble      = 0xe6dfd0;
        const uint HTerracotta  = 0xb85e3e;
        const uint HSandstone   = 0xd8bd8c;
        const uint HLimestone   = 0xc7bfb0;
        const uint HSlate       = 0x4c5866;
        const uint HTimberDark  = 0x543c2c;
        const uint HTimberWarm  = 0x7b5638;
        const uint HPavingWarm  = 0xb6a990;
        const uint HCobble      = 0x8f8a80;
        const uint HGrass       = 0x5d8242;
        const uint HTreeDark    = 0x3d6634;
        const uint HWillow      = 0x588c44;
        const uint HPalm        = 0x4e7c38;
        const uint HCanvasRed   = 0xb93c32;
        const uint HCanvasBlue  = 0x2e6494;
        const uint HCanvasCream = 0xe8ddc2;
        // Attack on Titan Paradis palette accents (Bavarian Nördlingen orange-red roofs, 50m pale cyclopean stone, Survey Corps green)
        const uint HParadisWall     = 0xc9c2b2;
        const uint HParadisWallDark = 0x9b9587;
        const uint HParadisRoofA    = 0xc45633;
        const uint HParadisRoofB    = 0xa94228;
        const uint HParadisRoofC    = 0xd46d3b;
        const uint HParadisPlaster  = 0xefe7d6;
        const uint HIronDark        = 0x35393e;
        const uint HSurveyGreen     = 0x2a6a44;

        internal static GameObject HistoricBlockObject(Transform parent, HistoricBlockKind kind, string family, bool simplified)
        {
            var style = StyleOf(family);
            var key = ((int)kind, (int)style, simplified);
            if (!historicBlockMeshes.TryGetValue(key, out var mesh) || !mesh)
            {
                var a = new Form(simplified);
                BuildHistoricBlock(a, kind, style);
                mesh = a.Finish($"HistoricBlock_{kind}_{style}_{(simplified ? "s" : "d")}");
                historicBlockMeshes[key] = mesh;
            }
            return Instance(parent, $"历史街坊_{kind}", mesh);
        }

        internal static GameObject HistoricBlockGlowObject(Transform parent, HistoricBlockKind kind, string family)
        {
            var style = StyleOf(family);
            var key = ((int)kind, (int)style);
            if (!historicBlockGlows.TryGetValue(key, out var mesh) || !mesh)
            {
                var g = new Form(false);
                BuildHistoricLanternGlow(g, kind);
                mesh = g.Finish($"HistoricGlow_{kind}_{style}");
                historicBlockGlows[key] = mesh;
            }
            return NightEmissiveObject(parent, "历史街坊灯火", mesh);
        }

        internal static GameObject HistoricOuterWallSectionObject(Transform parent, HistoricCityArchetype arch, string family, bool simplified)
        {
            var style = StyleOf(family);
            var key = ((int)arch, (int)style, simplified);
            if (!historicOuterWalls.TryGetValue(key, out var mesh) || !mesh)
            {
                var a = new Form(simplified);
                BuildHistoricOuterWall(a, arch, Palette(style), isGate: false);
                mesh = a.Finish($"HistoricOuterWall_{arch}_{style}_{(simplified ? "s" : "d")}");
                historicOuterWalls[key] = mesh;
            }
            return Instance(parent, $"外郭城墙_{arch}", mesh);
        }

        internal static GameObject HistoricOuterGateObject(Transform parent, HistoricCityArchetype arch, string family, bool simplified)
        {
            var style = StyleOf(family);
            var key = ((int)arch, (int)style, simplified);
            if (!historicOuterGates.TryGetValue(key, out var mesh) || !mesh)
            {
                var a = new Form(simplified);
                BuildHistoricOuterWall(a, arch, Palette(style), isGate: true);
                mesh = a.Finish($"HistoricOuterGate_{arch}_{style}_{(simplified ? "s" : "d")}");
                historicOuterGates[key] = mesh;
            }
            return Instance(parent, $"外郭城门_{arch}", mesh);
        }

        internal static GameObject HistoricCanalUnitObject(Transform parent)
        {
            if (!historicCanalUnitMesh)
            {
                var a = new Form(false);
                // Unit canal strip: X in [-0.5..+0.5] (scaled by width 6.4m), Z in [-0.5..+0.5] (scaled by length)
                a.Box(0f, .02f, 0f, 1.00f, .06f, 1.00f, CanalWater);
                a.Box(0f, .04f, 0f, .60f, .04f, 1.00f, MoatWaterBright);
                for (int s = -1; s <= 1; s += 2)
                {
                    // Raised limestone canal embankments flush with SongRainbowArchBridge (0.42m / 6.4m = 0.0656)
                    a.Box(s * .467f, .05f, 0f, .066f, .22f, 1.00f, HLimestone);
                    a.Box(s * .420f, .04f, 0f, .028f, .07f, 1.00f, MoatFoam);
                }
                historicCanalUnitMesh = a.Finish("HistoricUrbanCanalUnit");
            }
            return Instance(parent, "城内漕河", historicCanalUnitMesh);
        }

        // ---------------------------------------------------------------- shared micro-props

        static void HistoricTree(Form a, float x, float z, float scale = 1f, uint foliage = HTreeDark, bool cypress = false)
        {
            a.Round(x, .06f, z, .11f * scale, .11f * scale, .72f * scale, .85f, HTimberDark, 5);
            if (cypress)
            {
                a.Round(x, .62f * scale, z, .42f * scale, .42f * scale, 1.85f * scale, .12f, foliage, 6);
            }
            else
            {
                a.Round(x, .65f * scale, z, .72f * scale, .72f * scale, .95f * scale, .45f, foliage, a.simple ? 5 : 7);
                if (!a.simple)
                    a.Round(x + .12f * scale, 1.15f * scale, z - .10f * scale, .52f * scale, .52f * scale, .65f * scale, .25f, Shade(foliage, 12), 6);
            }
        }

        static void HistoricPalm(Form a, float x, float z, float scale = 1f)
        {
            a.Round(x, .06f, z, .11f * scale, .11f * scale, 1.75f * scale, .78f, HTimberWarm, 5);
            for (int k = 0; k < (a.simple ? 4 : 6); k++)
            {
                float ang = k * Mathf.PI * 2f / (a.simple ? 4 : 6);
                Vector3 top = P(x, 1.75f * scale, z);
                Vector3 tip = P(x + Mathf.Cos(ang) * .95f * scale, 1.48f * scale, z + Mathf.Sin(ang) * .95f * scale);
                a.Beam(top, tip, .20f * scale, .07f * scale, HPalm);
            }
        }

        static void CourtyardHouse(Form a, float x, float z, float w, float d, float h, uint wall, uint roof, uint trim, bool pitchedTransverse = false)
        {
            a.Box(x, .06f, z, w, h, d, wall);
            AcadPitched(a, x, .06f + h, z, w + .32f, d + .32f, Mathf.Max(.55f, Mathf.Min(w, d) * .28f), .56f, roof, trim, pitchedTransverse);
            if (!a.simple)
                a.Box(x, .06f, z - d * .5f - .03f, Mathf.Min(.70f, w * .28f), h * .65f, .06f, trim);
        }

        static void MarketStall(Form a, float x, float z, float w, float d, uint awning)
        {
            a.Box(x, .06f, z, w * .92f, .52f, d * .78f, HTimberWarm);
            if (!a.simple)
                for (int s = -1; s <= 1; s += 2)
                    a.Box(x + s * w * .44f, .06f, z, .08f, 1.25f, .08f, HTimberDark);
            Taper(a, x, 1.20f, z, w + .18f, d + .18f, .34f, w * .65f, d * .55f, awning);
        }

        static void BuildHistoricBlock(Form a, HistoricBlockKind kind, CultureStyle style)
        {
            var p = Palette(style);
            switch (kind)
            {
                case HistoricBlockKind.TangWalledWard:             BuildTangWalledWard(a, p); break;
                case HistoricBlockKind.TangGrandMarket:            BuildTangGrandMarket(a, p); break;
                case HistoricBlockKind.TangBuddhistPagodaWard:     BuildTangPagodaWard(a, p); break;
                case HistoricBlockKind.TangImperialGardenPond:     BuildTangGardenPond(a, p); break;
                case HistoricBlockKind.SongImperialShophouses:     BuildSongImperialShophouses(a, p); break;
                case HistoricBlockKind.SongWaziTheaterQuarter:     BuildSongWaziQuarter(a, p); break;
                case HistoricBlockKind.SongCanalWatersideWard:     BuildSongWatersideWard(a, p); break;
                case HistoricBlockKind.SongRainbowArchBridge:      BuildSongRainbowBridge(a, p); break;
                case HistoricBlockKind.ByzantineDomedBasilica:     BuildByzantineBasilica(a, p); break;
                case HistoricBlockKind.ByzantineHippodrome:        BuildByzantineHippodrome(a, p); break;
                case HistoricBlockKind.ByzantineImperialForum:     BuildByzantineForum(a, p); break;
                case HistoricBlockKind.ByzantineColonnadedQuarter: BuildByzantineQuarter(a, p); break;
                case HistoricBlockKind.AbbasidGreatMosque:         BuildAbbasidGreatMosque(a, p); break;
                case HistoricBlockKind.AbbasidVaultedBazaar:       BuildAbbasidBazaar(a, p); break;
                case HistoricBlockKind.AbbasidCourtyardQuarter:    BuildAbbasidQuarter(a, p); break;
                case HistoricBlockKind.EuroGothicCathedral:        BuildEuroCathedral(a, p); break;
                case HistoricBlockKind.EuroMarketSquare:           BuildEuroMarketSquare(a, p); break;
                case HistoricBlockKind.EuroTimberTownQuarter:      BuildEuroTimberQuarter(a, p); break;
                case HistoricBlockKind.EuroStoneKeepCitadel:       BuildEuroStoneKeep(a, p); break;
                case HistoricBlockKind.HistoricHarborQuay:         BuildHistoricHarborQuay(a, p); break;
                case HistoricBlockKind.ParadisMitrasPalacePlaza:   BuildParadisMitrasPalace(a, p); break;
                case HistoricBlockKind.ParadisBavarianTownQuarter: BuildParadisBavarianQuarter(a, p); break;
                case HistoricBlockKind.ParadisGarrisonBarracks:    BuildParadisGarrisonBarracks(a, p); break;
                case HistoricBlockKind.ParadisWindmillPasture:     BuildParadisWindmillPasture(a, p); break;
                case HistoricBlockKind.ParadisCanalDistrict:       BuildParadisCanalDistrict(a, p); break;
                default:                                           BuildHistoricSuburbanHamlet(a, p); break;
            }
        }

        // ================================================================ 1) TANG CHANG'AN (唐代长安里坊制)

        static void BuildTangWalledWard(Form a, Pigments p)
        {
            const float half = 6.7f;
            // Flagstone & packed-earth ward base + internal cross-street (坊内十字街)
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HPavingWarm);
            a.Box(0f, .04f, 0f, 1.55f, .06f, half * 1.94f, Shade(HPavingWarm, -14));
            a.Box(0f, .04f, 0f, half * 1.94f, .06f, 1.55f, Shade(HPavingWarm, -14));

            // Rammed-earth perimeter Fang Wall (夯土坊墙) with 4 cardinal Fang Gates (坊门)!
            float wh = 1.45f, wt = .42f;
            float segLen = half - 1.15f;
            for (int s = -1; s <= 1; s += 2)
            {
                for (int k = -1; k <= 1; k += 2)
                {
                    float off = k * (1.15f + segLen * .5f);
                    a.Box(off, .06f, s * (half - wt * .5f), segLen, wh, wt, HRammedEarth);
                    a.Box(s * (half - wt * .5f), .06f, off, wt, wh, segLen, HRammedEarth);
                    if (!a.simple)
                    {
                        a.Box(off, .06f + wh, s * (half - wt * .5f), segLen + .08f, .14f, wt + .16f, HTileDark);
                        a.Box(s * (half - wt * .5f), .06f + wh, off, wt + .16f, .14f, segLen + .08f, HTileDark);
                    }
                }
                // Timber-roofed Fang Gatehouse (坊门楼) on N/S & E/W
                a.Box(0f, 1.55f, s * (half - .22f), 2.55f, .36f, .86f, HVermilion);
                AcadPitched(a, 0f, 1.90f, s * (half - .22f), 2.95f, 1.25f, .62f, .62f, HTileDark, HVermilion);
                a.Box(s * (half - .22f), 1.55f, 0f, .86f, .36f, 2.55f, HVermilion);
                AcadPitched(a, s * (half - .22f), 1.90f, 0f, 1.25f, 2.95f, .62f, .62f, HTileDark, HVermilion, transverse: true);
            }

            // 4 Courtyard Siheyuan Compounds (四合院) neatly occupying the 4 ward quadrants!
            uint roofA = HTileDark, roofB = HTileBlue;
            for (int qx = -1; qx <= 1; qx += 2)
            for (int qz = -1; qz <= 1; qz += 2)
            {
                float cx = qx * 3.55f, cz = qz * 3.55f;
                uint rf = ((qx + qz) == 0) ? roofB : roofA;
                // Main north hall + flanking east/west wings enclosing an inner garden court
                CourtyardHouse(a, cx, cz + 1.15f, 3.85f, 1.48f, 1.35f, p.wall, rf, HVermilion);
                CourtyardHouse(a, cx - 1.38f, cz - .78f, 1.22f, 2.15f, 1.05f, Shade(p.wall, -8), rf, HTimberDark, pitchedTransverse: true);
                CourtyardHouse(a, cx + 1.38f, cz - .78f, 1.22f, 2.15f, 1.05f, Shade(p.wall, -8), rf, HTimberDark, pitchedTransverse: true);
                HistoricTree(a, cx, cz - .65f, .85f, HTreeDark);
            }
        }

        static void BuildTangGrandMarket(Form a, Pigments p)
        {
            const float half = 6.8f;
            a.Box(0f, 0f, 0f, half * 2f, .09f, half * 2f, HPavingWarm);
            // Symmetrical 9-grid market avenues (#井字形市道) — authentic Tang East/West Market plan!
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 2.35f, .05f, 0f, 1.25f, .05f, half * 1.92f, HCobble);
                a.Box(0f, .05f, s * 2.35f, half * 1.92f, .05f, 1.25f, HCobble);
            }
            // Low market enclosure wall with wide open gates
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(0f, .08f, s * (half - .18f), half * 1.96f, .95f, .34f, HRammedEarth);
                a.Box(s * (half - .18f), .08f, 0f, .34f, .95f, half * 1.96f, HRammedEarth);
            }
            // Central soaring Tang Market Drum/Administration Tower (市署·市楼)
            a.Box(0f, .08f, 0f, 3.30f, .52f, 3.30f, HGrayBrick);
            a.Box(0f, .60f, 0f, 2.55f, 1.85f, 2.55f, HVermilion);
            AcadPitched(a, 0f, 2.45f, 0f, 3.35f, 3.35f, .78f, .40f, HTileBlue, HGold);
            a.Box(0f, 3.20f, 0f, 1.75f, 1.50f, 1.75f, p.wall);
            AcadPitched(a, 0f, 4.70f, 0f, 2.55f, 2.55f, .95f, .28f, HTileBlue, HGold);

            // 8 surrounding merchant bazaar arcades & colorful Silk Road canopies (220行商肆)
            uint[] awnings = { HCanvasRed, HCanvasBlue, HGold, HCanvasCream };
            int idx = 0;
            for (int gx = -1; gx <= 1; gx++)
            for (int gz = -1; gz <= 1; gz++)
            {
                if (gx == 0 && gz == 0) continue;
                float cx = gx * 4.55f, cz = gz * 4.55f;
                if (gx == 0 || gz == 0)
                {
                    CourtyardHouse(a, cx, cz, 2.90f, 2.05f, 1.35f, p.wall, HTileDark, HVermilion, gx != 0);
                }
                else
                {
                    MarketStall(a, cx - .85f, cz - .75f, 1.45f, 1.15f, awnings[idx++ % awnings.Length]);
                    MarketStall(a, cx + .85f, cz - .75f, 1.45f, 1.15f, awnings[idx++ % awnings.Length]);
                    MarketStall(a, cx - .85f, cz + .85f, 1.45f, 1.15f, awnings[idx++ % awnings.Length]);
                    MarketStall(a, cx + .85f, cz + .85f, 1.45f, 1.15f, awnings[idx++ % awnings.Length]);
                }
            }
        }

        static void BuildTangPagodaWard(Form a, Pigments p)
        {
            const float half = 6.7f;
            a.Box(0f, 0f, 0f, half * 2f, .09f, half * 2f, HPavingWarm);
            // Monastery perimeter red-ochre courtyard wall
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(0f, .08f, s * (half - .18f), half * 1.94f, 1.20f, .32f, Shade(HVermilion, -16));
                a.Box(s * (half - .18f), .08f, 0f, .32f, 1.20f, half * 1.94f, Shade(HVermilion, -16));
            }
            // Iconic 7-Tier Giant Wild Goose Pagoda (大雁塔式唐代砖塔) rising > 10.5m!
            a.Box(0f, .08f, 1.2f, 5.40f, .62f, 5.40f, HGrayBrick);
            float y = .70f;
            for (int tier = 0; tier < 7; tier++)
            {
                float w = Mathf.Lerp(4.20f, 1.55f, tier / 6f);
                float th = Mathf.Lerp(1.55f, .92f, tier / 6f);
                a.Box(0f, y, 1.2f, w, th, w, BlendHex(HRammedEarth, HTerracotta, .22f));
                Taper(a, 0f, y + th - .05f, 1.2f, w + .72f, w + .72f, .32f, w + .08f, w + .08f, HTileDark);
                y += th + .24f;
            }
            AcadCupola(a, 0f, y, 1.2f, .62f, .62f, 1.35f, HGold, HGold);
            // South Main Temple Gate Hall (山门大殿) + flanking pine groves
            CourtyardHouse(a, 0f, -4.35f, 5.60f, 2.35f, 2.05f, HVermilion, HTileBlue, HGold);
            for (int s = -1; s <= 1; s += 2)
            {
                HistoricTree(a, s * 4.55f, 3.85f, 1.25f, HTreeDark, cypress: true);
                HistoricTree(a, s * 4.75f, -.65f, 1.10f, HTreeDark, cypress: true);
                HistoricTree(a, s * 4.45f, -4.25f, 1.00f, HWillow);
            }
        }

        static void BuildTangGardenPond(Form a, Pigments p)
        {
            const float half = 6.7f;
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HGrass);
            // Qujiang Imperial Lake (曲江池) with curved stone banks
            a.Round(0f, .05f, 0f, 5.35f, 4.75f, .10f, 1f, HLimestone, 12);
            a.Round(0f, .09f, 0f, 4.95f, 4.35f, .08f, 1f, CanalWater, 12);
            a.Round(.2f, .12f, -.2f, 3.45f, 2.95f, .05f, 1f, MoatWaterBright, 10);
            // Central Island + Octagonal Waterside Pavilion (湖心八角亭) + Vermilion Zigzag Bridge (九曲红桥)
            a.Round(0f, .12f, 0f, 2.15f, 2.05f, .30f, .92f, HLimestone, 8);
            a.Round(0f, .42f, 0f, 1.40f, 1.40f, 1.65f, .96f, HVermilion, 8);
            a.Round(0f, 2.05f, 0f, 2.10f, 2.10f, 1.05f, .08f, HTileBlue, 8);
            a.Box(-2.9f, .24f, -1.6f, 3.2f, .14f, .88f, HVermilion);
            a.Box(2.9f, .24f, 1.6f, 3.2f, .14f, .88f, HVermilion);
            // Lush weeping willows around the shore
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.PI * 2f / 8f + .35f;
                HistoricTree(a, Mathf.Cos(ang) * 5.65f, Mathf.Sin(ang) * 5.45f, 1.05f + (k & 1) * .2f, HWillow);
            }
        }

        // ================================================================ 2) SONG LIN'AN / BIANJING (宋代临安/汴京水巷御街)

        static void BuildSongImperialShophouses(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Open stone-flagged commercial street-front plaza (打破坊墙 · 临街商肆!)
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HCobble);
            a.Box(0f, .05f, 0f, half * 1.96f, .04f, 1.75f, HPavingWarm);

            // Multi-story Song timber Wine-Houses & Shophouses (酒楼·茶肆·骑楼) facing outward directly onto both streets!
            uint[] signs = { HVermilion, HCanvasBlue, HGold, HCanvasRed };
            for (int row = -1; row <= 1; row += 2)
            {
                float rz = row * 3.85f;
                for (int col = -1; col <= 1; col++)
                {
                    float rx = col * 4.25f;
                    bool tall = col == 0;
                    float h1 = 1.65f, h2 = tall ? 1.55f : 1.15f;
                    // Open shopfront ground floor + cantilevered upper balcony & upturned Song eaves!
                    a.Box(rx, .08f, rz, 3.65f, h1, 2.95f, Shade(p.wall, 8));
                    a.Box(rx, .08f + h1, rz, 3.85f, h2, 3.15f, p.wall);
                    // Hanging eaves + bright merchant shop awning & flag signboards (酒幌/招牌)
                    AcadPitched(a, rx, .08f + h1 + h2, rz, 4.25f, 3.55f, .92f, .62f, tall ? HTileBlue : HTileDark, HVermilion);
                    if (!a.simple)
                    {
                        float frontZ = rz + row * 1.62f;
                        a.Box(rx, 1.55f, frontZ, 3.50f, .18f, .52f, signs[(col + 2 + (row > 0 ? 1 : 0)) & 3]);
                        a.Box(rx - 1.45f, .08f, frontZ + row * .28f, .10f, 2.55f, .10f, HTimberDark);
                        a.Box(rx - 1.45f, 2.05f, frontZ + row * .52f, .10f, .75f, .42f, HCanvasRed);
                    }
                }
            }
            // Bustling inner pedestrian food-stall lane
            for (int k = -2; k <= 2; k++)
                MarketStall(a, k * 2.45f, 0f, 1.35f, 1.05f, (k & 1) == 0 ? HCanvasRed : HCanvasCream);
        }

        static void BuildSongWaziQuarter(Form a, Pigments p)
        {
            const float half = 6.8f;
            a.Box(0f, 0f, 0f, half * 2f, .09f, half * 2f, HPavingWarm);
            // Grand Central Song Wazi-Goulan Timber Theater Pavilion (瓦子勾栏大戏楼)
            a.Box(0f, .09f, 0f, 6.20f, .42f, 5.20f, HGrayBrick);
            a.Box(0f, .51f, 0f, 5.20f, 2.25f, 4.20f, HVermilion);
            AcadPitched(a, 0f, 2.75f, 0f, 6.10f, 5.10f, 1.05f, .55f, HTileBlue, HGold);
            a.Box(0f, 3.70f, 0f, 3.40f, 1.55f, 2.70f, p.wall);
            AcadPitched(a, 0f, 5.25f, 0f, 4.35f, 3.60f, 1.15f, .42f, HTileBlue, HGold);

            // Surrounding festive striped entertainment tents, teahouses & lantern banners
            for (int s = -1; s <= 1; s += 2)
            {
                CourtyardHouse(a, s * 4.85f, 3.95f, 2.85f, 2.40f, 1.75f, p.wall, HTileDark, HVermilion);
                CourtyardHouse(a, s * 4.85f, -3.95f, 2.85f, 2.40f, 1.75f, p.wall, HTileDark, HVermilion);
                MarketStall(a, -1.8f, s * 4.85f, 2.05f, 1.45f, HCanvasRed);
                MarketStall(a, 1.8f, s * 4.85f, 2.05f, 1.45f, HCanvasBlue);
            }
        }

        static void BuildSongWatersideWard(Form a, Pigments p)
        {
            const float half = 6.7f;
            // Jiangnan / Lin'an white-plaster & black-tile canal neighborhood (白墙黛瓦水巷民居)
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HCobble);
            // Small side water-alley branch running across the block with stone landing steps & sampan boat!
            a.Box(0f, .04f, -4.45f, half * 1.98f, .05f, 2.25f, CanalWater);
            a.Box(0f, .06f, -4.45f, half * 1.98f, .03f, 1.25f, MoatWaterBright);
            a.Box(0f, .06f, -3.22f, half * 1.98f, .16f, .32f, HLimestone);
            // Moored wooden canal sampan
            a.Box(-2.2f, .10f, -4.45f, 2.10f, .24f, .68f, HTimberWarm);
            a.Round(-2.2f, .32f, -4.45f, .52f, .34f, .48f, .85f, HCanvasCream, 6);
            // Compact stepping stone footbridge
            Taper(a, 2.2f, .10f, -4.45f, 1.45f, 2.75f, .48f, 1.35f, 1.25f, HLimestone);

            // Rows of white-walled grey-tile Jiangnan houses with stepped horse-head gables (马头墙)
            for (int gx = -1; gx <= 1; gx++)
            {
                float x = gx * 4.15f;
                CourtyardHouse(a, x, 3.65f, 3.40f, 2.55f, 1.75f, 0xeee9dd, HTileDark, HTimberDark);
                CourtyardHouse(a, x, -.45f, 3.40f, 2.35f, 1.55f, 0xeae5d9, HTileDark, HTimberDark);
            }
            HistoricTree(a, -5.2f, -2.5f, 1.05f, HWillow);
            HistoricTree(a, 5.2f, -2.5f, 1.05f, HWillow);
        }

        static void BuildSongRainbowBridge(Form a, Pigments p)
        {
            // Iconic arched Song Rainbow Stone/Timber Bridge (清明上河图式虹桥 · 桥市!)
            // Spans across the canal along local Z (length ~12m, width ~5.4m) with high graceful arch & bridgehead stalls!
            a.Box(0f, .02f, 0f, 13.4f, .06f, 6.4f, CanalWater);
            a.Box(0f, .04f, 0f, 13.4f, .04f, 3.8f, MoatWaterBright);
            for (int s = -1; s <= 1; s += 2)
                a.Box(0f, .05f, s * 3.10f, 13.4f, .22f, .42f, HLimestone);

            // Paved stone bridgehead approaches extending seamlessly onto the Imperial Street roadbed
            a.Box(0f, .05f, -5.55f, 4.95f, .16f, 1.85f, HPavingWarm);
            a.Box(0f, .05f,  5.55f, 4.95f, .16f, 1.85f, HPavingWarm);

            // Humped 5-segment wooden/stone arch deck spanning Z in [-5.8..+5.8]
            float[] zs = { -4.4f, -2.2f, 0f, 2.2f, 4.4f };
            float[] ys = { .36f, 1.15f, 1.62f, 1.15f, .36f };
            for (int i = 0; i < zs.Length; i++)
            {
                a.Box(0f, ys[i], zs[i], 4.80f, .28f, 2.45f, HPavingWarm);
                for (int s = -1; s <= 1; s += 2)
                {
                    // Carved vermilion railings (红漆护栏)
                    a.Box(s * 2.28f, ys[i] + .28f, zs[i], .18f, .55f, 2.40f, HVermilion);
                    // Timber arch struts underneath
                    if (i == 1 || i == 3)
                        a.Beam(P(s * 2.0f, .10f, zs[i] * 1.55f), P(s * 2.0f, ys[i], zs[i]), .22f, .22f, HTimberDark);
                }
            }
            // Bustling Song bridge-market canopies flanking the bridge approaches!
            for (int s = -1; s <= 1; s += 2)
            {
                MarketStall(a, -4.15f, s * 4.75f, 1.85f, 1.35f, HCanvasRed);
                MarketStall(a, 4.15f, s * 4.75f, 1.85f, 1.35f, HCanvasBlue);
                HistoricTree(a, -5.85f, s * 4.65f, 1.0f, HWillow);
                HistoricTree(a, 5.85f, s * 4.65f, 1.0f, HWillow);
            }
        }

        // ================================================================ 3) BYZANTINE CONSTANTINOPLE (拜占庭君士坦丁堡)

        static void BuildByzantineBasilica(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Hagia Sophia-inspired Imperial Domed Basilica (圣索菲亚式穹顶大教堂) on marble Augustaion terrace!
            a.Box(0f, 0f, 0f, half * 2f, .12f, half * 2f, HMarble);
            // Main terraced brick-and-stone basilica body with alternating terracotta bands
            a.Box(0f, .12f, .4f, 9.60f, 3.65f, 8.80f, BlendHex(HMarble, HTerracotta, .38f));
            a.Box(0f, 1.85f, .4f, 9.72f, .32f, 8.92f, HTerracotta);
            // Massive pendentive drum + colossal central Byzantine Dome + twin cascading semi-domes!
            a.Box(0f, 3.75f, .4f, 5.80f, 1.25f, 5.80f, HMarble);
            AcadCupola(a, 0f, 4.95f, .4f, 3.05f, 3.05f, 3.25f, HTerracotta, HGold);
            for (int s = -1; s <= 1; s += 2)
            {
                AcadCupola(a, 0f, 3.45f, .4f + s * 3.10f, 2.05f, 1.65f, 1.85f, Shade(HTerracotta, -10), HGold);
                // Massive corner buttress piers
                a.Box(s * 4.55f, .12f, .4f - 3.6f, 1.35f, 4.45f, 1.55f, HLimestone);
                a.Box(s * 4.55f, .12f, .4f + 3.6f, 1.35f, 4.45f, 1.55f, HLimestone);
            }
            // Colonnaded marble Narthex entrance portico on south face
            AcadColumns(a, 0f, .12f, -4.65f, 7.20f, 6, 2.45f, HMarble, HGold, HLimestone);
            a.Box(0f, 2.55f, -4.65f, 7.60f, .28f, 1.15f, HTerracotta);
            HistoricTree(a, -5.4f, -4.8f, 1.15f, HTreeDark, cypress: true);
            HistoricTree(a, 5.4f, -4.8f, 1.15f, HTreeDark, cypress: true);
        }

        static void BuildByzantineHippodrome(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Hippodrome of Constantinople (君士坦丁堡大竞技场) — U-shaped marble arena + Spina Obelisk!
            a.Box(0f, 0f, 0f, half * 2f, .10f, half * 2f, HMarble);
            // Sandy race track oval floor
            a.Box(0f, .10f, 0f, 7.40f, .06f, 11.40f, HSandstone);
            // Tiered stone spectator stands flanking both long sides + curved Sphendone southern end
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 5.05f, .10f, .2f, 2.75f, 1.55f, 10.80f, HLimestone);
                a.Box(s * 5.45f, 1.65f, .2f, 1.95f, 1.10f, 10.80f, HMarble);
                if (!a.simple)
                    a.Box(s * 5.65f, 2.75f, .2f, 1.35f, .18f, 10.80f, HTerracotta);
            }
            // Curved Sphendone colonnade at north end + Imperial Kathisma box on east flank
            a.Round(0f, .10f, 5.20f, 6.20f, 1.55f, 2.45f, .92f, HLimestone, 10);
            a.Box(4.45f, 2.45f, 0f, 1.95f, 1.55f, 2.80f, HPorphyry);
            AcadPitched(a, 4.45f, 4.00f, 0f, 2.30f, 3.10f, .72f, .50f, HGold, HMarble, transverse: true);

            // Central racing Spina barrier with Obelisk of Theodosius & Serpent Column!
            a.Box(0f, .16f, 0f, .95f, .48f, 7.40f, HMarble);
            Taper(a, 0f, .64f, .8f, .72f, .72f, 3.85f, .22f, .22f, BlendHex(HSandstone, HPorphyry, .35f));
            a.Round(0f, .64f, -2.1f, .24f, .24f, 1.95f, .82f, HTurquoise, 6); // Bronze Serpent Column
        }

        static void BuildByzantineForum(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Forum of Constantine (君士坦丁圆形列柱广场) + towering Porphyry Column (斑岩纪念柱)!
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HCobble);
            a.Round(0f, .08f, 0f, 6.20f, 6.20f, .12f, 1f, HMarble, 16);
            a.Round(0f, .16f, 0f, 4.10f, 4.10f, .06f, 1f, Shade(HMarble, -10), 16);

            // Circular two-story arched marble portico ring enclosing the forum (leaving cardinal Mese openings!)
            int cols = a.simple ? 12 : 20;
            for (int k = 0; k < cols; k++)
            {
                float ang = k * Mathf.PI * 2f / cols;
                // Keep East/West & North/South Mese ceremonial gates open!
                if (Mathf.Abs(Mathf.Sin(ang)) < .26f || Mathf.Abs(Mathf.Cos(ang)) < .26f) continue;
                float cx = Mathf.Cos(ang) * 5.25f, cz = Mathf.Sin(ang) * 5.25f;
                a.Round(cx, .18f, cz, .22f, .22f, 2.25f, .90f, HMarble, 6);
                a.Box(cx, 2.42f, cz, 1.35f, .34f, 1.35f, HTerracotta);
            }
            // Central Stepped Pedestal + Towering Porphyry Column of Constantine + Golden Statue Capital!
            a.Box(0f, .18f, 0f, 2.55f, .55f, 2.55f, HMarble);
            a.Box(0f, .73f, 0f, 1.80f, 1.05f, 1.80f, HLimestone);
            a.Round(0f, 1.78f, 0f, .58f, .58f, 6.80f, .86f, HPorphyry, 10);
            for (int band = 1; band <= 5; band++)
                a.Round(0f, 1.78f + band * 1.15f, 0f, .64f, .64f, .14f, 1f, HGold, 10);
            a.Box(0f, 8.55f, 0f, 1.25f, .34f, 1.25f, HMarble);
            a.Round(0f, 8.89f, 0f, .32f, .32f, 1.25f, .65f, HGold, 6);
        }

        static void BuildByzantineQuarter(Form a, Pigments p)
        {
            const float half = 6.7f;
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HPavingWarm);
            // Colonnaded street-front portico (emboloi) along the southern frontage
            AcadColumns(a, 0f, .08f, -5.65f, 11.40f, 8, 1.85f, HMarble, HLimestone, HLimestone);
            a.Box(0f, 1.92f, -5.45f, 12.20f, .28f, 1.25f, HTerracotta);

            // Warm Mediterranean/Byzantine limestone insulae with terracotta hipped roofs & cypress court
            CourtyardHouse(a, -3.45f, 3.25f, 4.90f, 3.40f, 2.55f, HMarble, HTerracotta, HLimestone);
            CourtyardHouse(a, 3.45f, 3.25f, 4.90f, 3.40f, 2.25f, Shade(HMarble, -8), HTerracotta, HLimestone);
            CourtyardHouse(a, -3.55f, -2.35f, 4.50f, 3.10f, 2.05f, HSandstone, Shade(HTerracotta, -8), HMarble);
            CourtyardHouse(a, 3.55f, -2.35f, 4.50f, 3.10f, 2.35f, HMarble, HTerracotta, HLimestone);
            HistoricTree(a, 0f, .55f, 1.15f, HTreeDark, cypress: true);
            HistoricTree(a, -5.4f, .45f, 1.0f, HTreeDark, cypress: true);
        }

        // ================================================================ 4) ABBASID ROUND CITY OF BAGHDAD (巴格达圆城)

        static void BuildAbbasidGreatMosque(Form a, Pigments p)
        {
            const float half = 6.8f;
            a.Box(0f, 0f, 0f, half * 2f, .10f, half * 2f, HSandstone);
            // Hypostyle Courtyard Wall + Turquoise Iwan Arch
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(0f, .10f, s * 6.05f, 12.40f, 1.85f, .55f, HSandstone);
                a.Box(s * 6.05f, .10f, 0f, .55f, 1.85f, 12.40f, HSandstone);
            }
            // Grand Sanctuary Prayer Hall crowned with Golden/Turquoise Abbasid Dome!
            a.Box(0f, .10f, 3.10f, 11.40f, 3.15f, 4.80f, BlendHex(HSandstone, HMarble, .35f));
            AcadCupola(a, 0f, 3.25f, 3.10f, 2.55f, 2.55f, 3.25f, HTurquoise, HGold, onion: true);
            for (int s = -1; s <= 1; s += 2)
                AcadCupola(a, s * 3.65f, 3.25f, 3.10f, 1.25f, 1.25f, 1.65f, HGold, HGold, onion: true);

            // Central Sahn Courtyard Ablution Fountain (净手池) + Twin Slender Fluted Minarets!
            a.Round(0f, .12f, -1.95f, 1.65f, 1.65f, .38f, 1f, HTurquoise, 8);
            a.Round(0f, .34f, -1.95f, 1.28f, 1.28f, .12f, 1f, MoatWaterBright, 8);
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 5.20f, .10f, -5.05f, 1.45f, 1.85f, 1.45f, HSandstone);
                a.Round(s * 5.20f, 1.95f, -5.05f, .56f, .56f, 6.20f, .62f, Shade(HSandstone, -8), 10);
                a.Round(s * 5.20f, 8.15f, -5.05f, .46f, .46f, .95f, .10f, HGold, 8);
            }
            HistoricPalm(a, -3.4f, -2.0f, 1.0f);
            HistoricPalm(a, 3.4f, -2.0f, 1.0f);
        }

        static void BuildAbbasidBazaar(Form a, Pigments p)
        {
            const float half = 6.7f;
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HSandstone);
            // Vaulted Domed Bazaar Arcade (穹顶巴扎长廊) flanking a central Caravanserai courtyard
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 4.35f, .08f, 0f, 3.60f, 2.25f, 11.40f, BlendHex(HSandstone, p.wall, .45f));
                for (int k = -2; k <= 2; k++)
                    AcadCupola(a, s * 4.35f, 2.32f, k * 2.20f, 1.05f, .95f, .95f, k == 0 ? HTurquoise : Shade(HSandstone, -14), HGold);
            }
            // Central Caravan Fountain Courtyard + colorful silk merchant awnings + palms
            a.Round(0f, .08f, 0f, 1.25f, 1.25f, .30f, 1f, HTurquoise, 8);
            a.Round(0f, .24f, 0f, .95f, .95f, .10f, 1f, MoatWaterBright, 8);
            MarketStall(a, 0f, -3.85f, 2.60f, 1.55f, HCanvasRed);
            MarketStall(a, 0f, 3.85f, 2.60f, 1.55f, HTurquoise);
            HistoricPalm(a, 0f, -1.85f, .90f);
            HistoricPalm(a, 0f, 1.85f, .90f);
        }

        static void BuildAbbasidQuarter(Form a, Pigments p)
        {
            const float half = 6.7f;
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, Shade(HSandstone, -12));
            // 4 Flat-Roofed Mud-Brick & Sandstone Courtyard Houses with windcatchers (风塔) & shaded oasis garden!
            for (int qx = -1; qx <= 1; qx += 2)
            for (int qz = -1; qz <= 1; qz += 2)
            {
                float cx = qx * 3.35f, cz = qz * 3.35f;
                float h = ((qx + qz) == 0) ? 2.45f : 1.95f;
                a.Box(cx, .08f, cz, 4.95f, h, 4.95f, ((qx & 1) == 0) ? HSandstone : Shade(HSandstone, 10));
                // Sunken courtyard dark cutout illusion + parapet walls
                a.Box(cx, .08f + h, cz, 2.35f, .08f, 2.35f, Shade(HSandstone, -35));
                AcadParapet(a, cx, .08f + h, cz, 4.85f, 4.85f, Shade(HSandstone, -14), HSandstone, .28f);
                // Rooftop Badgir windcatcher / dome accent
                if (qx == qz) AcadCupola(a, cx + 1.1f, .08f + h, cz + 1.1f, .78f, .78f, .88f, HTurquoise, HGold);
                else a.Box(cx - 1.1f, .08f + h, cz + 1.1f, .95f, 1.15f, .75f, Shade(HSandstone, -10));
            }
            HistoricPalm(a, 0f, 0f, 1.10f);
        }

        // ================================================================ 5) MEDIEVAL EUROPEAN WALLED BURG (中世纪欧陆城邦)

        static void BuildEuroCathedral(Form a, Pigments p)
        {
            const float half = 6.8f;
            a.Box(0f, 0f, 0f, half * 2f, .10f, half * 2f, HCobble);
            // Cruciform Gothic Stone Nave + Transept (哥特十字大教堂)
            a.Box(0f, .10f, .6f, 4.80f, 4.60f, 9.80f, HLimestone);
            AcadPitched(a, 0f, 4.70f, .6f, 5.10f, 10.10f, 1.95f, .80f, HSlate, HLimestone, transverse: true);
            a.Box(0f, .10f, 1.2f, 9.40f, 4.20f, 3.60f, HLimestone);
            AcadPitched(a, 0f, 4.30f, 1.2f, 9.70f, 3.90f, 1.65f, .76f, HSlate, HLimestone);
            // Twin Soaring Gothic Bell Towers & Spires flanking the West/South Portal + Rose Window!
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 2.15f, .10f, -4.35f, 2.05f, 6.80f, 2.05f, Shade(HLimestone, 8));
                Taper(a, s * 2.15f, 6.90f, -4.35f, 2.15f, 2.15f, 3.85f, .12f, .12f, HSlate);
            }
            // Gothic Rose Window
            a.Round(0f, 3.25f, -4.45f, .92f, .92f, .18f, 1f, HCanvasBlue, 10);
            // Cloister trees
            HistoricTree(a, -5.2f, -3.5f, 1.05f, HTreeDark);
            HistoricTree(a, 5.2f, -3.5f, 1.05f, HTreeDark);
        }

        static void BuildEuroMarketSquare(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Cobblestone Grand' Place Market Square (欧陆石板集市广场)
            a.Box(0f, 0f, 0f, half * 2f, .09f, half * 2f, HCobble);
            a.Box(0f, .06f, 0f, 9.80f, .05f, 9.80f, Shade(HCobble, 14));
            // Stepped-Gable Medieval Guildhall (市政行会大厅) & Belfry on north side
            a.Box(0f, .10f, 4.25f, 9.40f, 3.20f, 3.40f, HLimestone);
            AcadPitched(a, 0f, 3.30f, 4.25f, 9.70f, 3.70f, 1.65f, .72f, HTerracotta, HLimestone);
            a.Box(0f, 3.30f, 4.25f, 1.85f, 3.80f, 1.85f, Shade(HLimestone, 8));
            Taper(a, 0f, 7.10f, 4.25f, 2.05f, 2.05f, 2.25f, .12f, .12f, HSlate);
            // Central Stone Market Cross / Fountain + Striped Guild Tents
            a.Round(0f, .10f, -1.2f, 1.55f, 1.55f, .45f, .92f, HLimestone, 8);
            a.Box(0f, .55f, -1.2f, .36f, 2.40f, .36f, HMarble);
            a.Box(0f, 2.35f, -1.2f, 1.15f, .28f, .30f, HGold);
            for (int s = -1; s <= 1; s += 2)
            {
                MarketStall(a, s * 4.25f, -1.2f, 2.15f, 1.65f, s < 0 ? HCanvasRed : HCanvasBlue);
                MarketStall(a, s * 3.85f, -4.35f, 2.15f, 1.65f, HCanvasCream);
            }
        }

        static void BuildEuroTimberQuarter(Form a, Pigments p)
        {
            const float half = 6.7f;
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HCobble);
            // Dense Medieval Half-Timbered Townhouses (半木构陡坡街屋) clustered around a cozy cobble lane!
            uint[] roofs = { HTerracotta, HSlate, Shade(HTerracotta, -16), Shade(HSlate, 14) };
            int rIdx = 0;
            for (int row = -1; row <= 1; row += 2)
            for (int col = -1; col <= 1; col++)
            {
                float x = col * 4.15f, z = row * 3.45f;
                float h1 = 1.45f, h2 = 1.65f + ((col + row) & 1) * .55f;
                a.Box(x, .08f, z, 3.25f, h1, 3.55f, HLimestone);
                a.Box(x, .08f + h1, z, 3.50f, h2, 3.80f, 0xe8dec8); // jettied upper timber-framed storey
                AcadPitched(a, x, .08f + h1 + h2, z, 3.75f, 4.05f, 1.85f, .78f, roofs[rIdx++ % roofs.Length], HTimberDark, (col & 1) != 0);
            }
            HistoricTree(a, -4.8f, 0f, .95f, HTreeDark);
            HistoricTree(a, 4.8f, 0f, .95f, HTreeDark);
        }

        static void BuildEuroStoneKeep(Form a, Pigments p)
        {
            const float half = 6.8f;
            a.Box(0f, 0f, 0f, half * 2f, .12f, half * 2f, HCobble);
            // Outer Bailey Curtain Wall + 4 Corner Drum Turrets
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(0f, .12f, s * 5.65f, 11.4f, 2.35f, .72f, HLimestone);
                a.Box(s * 5.65f, .12f, 0f, .72f, 2.35f, 11.4f, HLimestone);
                for (int k = -1; k <= 1; k += 2)
                {
                    a.Round(s * 5.65f, .12f, k * 5.65f, 1.05f, 1.05f, 3.45f, .94f, Shade(HLimestone, -10), 8);
                    a.Round(s * 5.65f, 3.55f, k * 5.65f, 1.18f, 1.18f, 1.55f, .06f, HSlate, 8);
                }
            }
            // Towering Central Square Norman/Medieval Donjon Keep (领主石砌主堡)
            a.Box(0f, .12f, 0f, 5.40f, 6.40f, 5.40f, HLimestone);
            AcadParapet(a, 0f, 6.52f, 0f, 5.55f, 5.55f, Shade(HLimestone, -12), HLimestone, .55f);
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                a.Box(sx * 2.55f, 6.45f, sz * 2.55f, .92f, 1.45f, .92f, Shade(HLimestone, 8));
            // Banner mast on keep summit
            a.Box(0f, 6.55f, 0f, .14f, 2.65f, .14f, HTimberDark);
            a.Box(.55f, 8.35f, 0f, 1.05f, .58f, .08f, HCanvasRed);
        }

        // ================================================================ 6) UNIVERSAL HARBOR QUAY & SUBURBAN HAMLET

        static void BuildHistoricHarborQuay(Form a, Pigments p)
        {
            const float half = 6.7f;
            // Stone harbor seawall terrace + protruding wooden/stone pier + crane + moored medieval merchant ship!
            a.Box(0f, 0f, -2.1f, half * 2f, .24f, 8.8f, HLimestone);
            a.Box(0f, .02f, 4.1f, half * 2f, .08f, 5.2f, CanalWater);
            // Harbor pier jutting into water (+Z)
            a.Box(-1.8f, .12f, 3.6f, 2.85f, .34f, 5.8f, HTimberWarm);
            // Harbor Customs Warehouse + Lighthouse Beacon Tower
            CourtyardHouse(a, -3.5f, -3.4f, 4.8f, 3.0f, 2.15f, p.wall, p.roof, p.trim);
            a.Round(4.4f, .24f, -2.8f, 1.15f, 1.15f, 5.40f, .78f, HLimestone, 8);
            a.Round(4.4f, 5.64f, -2.8f, 1.25f, 1.25f, .95f, .08f, HTerracotta, 8);
            // Moored Medieval Merchant Ship / Junk beside the pier!
            a.Box(2.4f, .12f, 4.2f, 4.80f, .72f, 1.65f, HTimberDark);
            a.Box(2.4f, .84f, 4.2f, .14f, 3.60f, .14f, HTimberWarm);
            a.Box(2.4f, 2.45f, 4.2f, .16f, 1.95f, 2.45f, HCanvasCream);
        }

        static void BuildHistoricSuburbanHamlet(Form a, Pigments p)
        {
            const float half = 6.6f;
            a.Box(0f, 0f, 0f, half * 2f, .05f, half * 2f, HGrass);
            // Soft rustic roadside cottages & orchard gardens outside the city gates (城外关厢)
            CourtyardHouse(a, -3.1f, 2.6f, 3.4f, 2.4f, 1.45f, p.wall, p.roof, p.trim);
            CourtyardHouse(a, 3.2f, -2.4f, 3.2f, 2.3f, 1.35f, Shade(p.wall, -8), p.roof, p.trim, pitchedTransverse: true);
            MarketStall(a, -2.8f, -2.8f, 1.85f, 1.35f, HCanvasCream);
            HistoricTree(a, 3.2f, 3.0f, 1.15f, HTreeDark);
            HistoricTree(a, .4f, .2f, 1.05f, HWillow);
            HistoricTree(a, -4.5f, -.4f, .95f, HTreeDark);
        }

        // ================================================================ 6B) ATTACK ON TITAN: PARADIS TRIPLE-WALL CITY (帕拉迪城)

        static void BuildParadisMitrasPalace(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Opulent Mitras Royal Plaza & Baroque Limestone Palace inside Wall Sina (米特拉斯王都广场与王宫)
            a.Box(0f, 0f, 0f, half * 2f, .10f, half * 2f, HMarble);
            a.Box(0f, .06f, 0f, 10.6f, .05f, 10.6f, Shade(HMarble, -10));
            // Grand Baroque Royal Palace with twin noble wings & dark-slate mansard domes
            a.Box(0f, .12f, 2.85f, 10.40f, 3.65f, 4.10f, HParadisPlaster);
            AcadPitched(a, 0f, 3.77f, 2.85f, 10.70f, 4.35f, 1.55f, .68f, HSlate, HMarble);
            AcadCupola(a, 0f, 4.35f, 2.85f, 1.75f, 1.65f, 2.55f, HSlate, HGold);
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 4.35f, .12f, -.35f, 2.55f, 2.85f, 4.60f, HParadisPlaster);
                AcadPitched(a, s * 4.35f, 2.97f, -.35f, 2.85f, 4.85f, 1.25f, .65f, HSlate, HMarble, transverse: true);
                AcadCupola(a, s * 4.35f, 3.45f, 2.85f, .95f, .95f, 1.45f, HSlate, HGold);
            }
            // Central Royal Fountain Basin + Memorial Statue Column + Symmetrical Manicured Hedges
            a.Round(0f, .12f, -2.15f, 1.85f, 1.85f, .38f, 1f, HLimestone, 10);
            a.Round(0f, .36f, -2.15f, 1.48f, 1.48f, .12f, 1f, MoatWaterBright, 10);
            a.Round(0f, .48f, -2.15f, .35f, .35f, 2.10f, .72f, HGold, 8);
            HistoricTree(a, -4.4f, -4.6f, .95f, HTreeDark, cypress: true);
            HistoricTree(a,  4.4f, -4.6f, .95f, HTreeDark, cypress: true);
        }

        static void BuildParadisBavarianQuarter(Form a, Pigments p)
        {
            const float half = 6.85f;
            // Iconic Nördlingen / Shiganshina dense orange-red tiled half-timbered Bavarian street block!
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HCobble);
            uint[] roofs = { HParadisRoofA, HParadisRoofB, HParadisRoofC, HParadisRoofA, HTerracotta, HParadisRoofB };
            int idx = 0;
            for (int row = -1; row <= 1; row++)
            for (int col = -1; col <= 1; col++)
            {
                if (row == 0 && col == 0) continue; // Cozy central cobblestone courtyard & well
                float x = col * 4.25f, z = row * 4.25f;
                float h1 = 1.45f, h2 = 1.55f + ((idx & 1) * .55f);
                float w = (col == 0) ? 3.55f : 3.45f;
                float d = (row == 0) ? 3.55f : 3.45f;
                bool trans = ((col + row) & 1) != 0;
                uint roof = roofs[idx++ % roofs.Length];
                a.Box(x, .08f, z, w * .94f, h1, d * .94f, HLimestone);
                a.Box(x, .08f + h1, z, w, h2, d, HParadisPlaster);
                AcadPitched(a, x, .08f + h1 + h2, z, w + .28f, d + .28f, 1.95f, .78f, roof, HTimberDark, transverse: trans);
                if (!a.simple)
                    a.Box(x + w * .26f, .08f + h1 + h2 + .95f, z - d * .18f, .36f, 1.35f, .36f, Shade(HParadisRoofB, -18));
            }
            // Central town well + leafy linden tree
            a.Round(0f, .08f, 0f, .75f, .75f, .62f, .92f, HLimestone, 8);
            a.Round(0f, .68f, 0f, .52f, .52f, .08f, 1f, CanalWater, 8);
            HistoricTree(a, 1.25f, 1.15f, .88f, HTreeDark);
        }

        static void BuildParadisGarrisonBarracks(Form a, Pigments p)
        {
            const float half = 6.85f;
            // Survey Corps / Garrison HQ Courtyard + Towering Medieval Clocktower Spire (调查兵团总部与钟楼)
            a.Box(0f, 0f, 0f, half * 2f, .09f, half * 2f, HCobble);
            a.Box(0f, .06f, 0f, 8.8f, .04f, 8.8f, HPavingWarm);

            // Soaring Central Stone Clocktower Spire (height ~10.8m — iconic ODM launch landmark!)
            a.Box(0f, .10f, 2.85f, 3.25f, 7.10f, 3.25f, HParadisWall);
            a.Box(0f, 5.45f, 1.18f, 1.45f, 1.45f, .14f, HMarble); // Clock face
            a.Box(0f, 5.45f, 1.09f, .18f, .58f, .08f, HIronDark);
            Taper(a, 0f, 7.20f, 2.85f, 3.45f, 3.45f, 3.65f, .16f, .16f, HSlate);

            // Flanking Garrison & Survey Corps Stone Barracks Wings + Orange-Red Roofs
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(s * 4.55f, .10f, .85f, 3.15f, 2.95f, 7.80f, HParadisPlaster);
                AcadPitched(a, s * 4.55f, 3.05f, .85f, 3.45f, 8.10f, 1.65f, .76f, HParadisRoofA, HTimberDark, transverse: true);
                // Survey Corps Emerald-Green Banner Poles (自由之翼军旗)
                a.Box(s * 2.45f, .10f, -3.85f, .12f, 3.40f, .12f, HTimberDark);
                a.Box(s * 2.45f, 2.75f, -4.35f, .10f, .95f, .95f, HSurveyGreen);
            }
            // Supply carriage & wooden horse stable along south edge
            a.Box(0f, .10f, -4.65f, 4.40f, 1.35f, 2.15f, HTimberWarm);
            AcadPitched(a, 0f, 1.45f, -4.65f, 4.70f, 2.45f, .85f, .65f, HParadisRoofB, HTimberDark);
        }

        static void BuildParadisWindmillPasture(Form a, Pigments p)
        {
            const float half = 6.75f;
            // Lush Pastoral Green Belt between Wall Sina / Rose / Maria with tall European Windmill & Golden Wheat!
            a.Box(0f, 0f, 0f, half * 2f, .06f, half * 2f, HGrass);
            // Golden wheat field + rustic wooden fence
            a.Box(-2.95f, .06f, -2.25f, 5.40f, .16f, 5.20f, 0xc9a84c);
            // Tall Whitewashed European Stone Windmill Tower (风车磨坊)
            a.Round(2.65f, .06f, 1.65f, 1.85f, 1.85f, 5.20f, .66f, HParadisPlaster, 10);
            a.Round(2.65f, 5.26f, 1.65f, 1.45f, 1.45f, 1.45f, .10f, HParadisRoofA, 10);
            // 4 Iconic Crossed Wooden Windmill Sails facing -Z!
            a.Box(2.65f, 4.65f, .15f, .35f, .35f, 1.15f, HTimberDark);
            a.Box(2.65f, 4.65f, -.38f, 6.20f, .34f, .12f, HTimberWarm);
            a.Box(2.65f, 4.65f, -.38f, .34f, 6.20f, .12f, HTimberWarm);
            if (!a.simple)
            {
                a.Box(4.35f, 4.35f, -.44f, 2.55f, .78f, .06f, HCanvasCream);
                a.Box(.95f, 4.95f, -.44f, 2.55f, .78f, .06f, HCanvasCream);
                a.Box(2.95f, 6.35f, -.44f, .78f, 2.55f, .06f, HCanvasCream);
                a.Box(2.35f, 2.95f, -.44f, .78f, 2.55f, .06f, HCanvasCream);
            }
            // Timber farmhouse barn + European oak grove
            CourtyardHouse(a, -3.15f, 3.25f, 4.20f, 2.75f, 1.75f, HParadisPlaster, HParadisRoofB, HTimberDark);
            HistoricTree(a, 4.65f, -3.85f, 1.25f, HTreeDark);
            HistoricTree(a, 2.15f, -4.65f, 1.05f, HWillow);
            HistoricTree(a, -5.25f, 4.45f, 1.15f, HTreeDark);
        }

        static void BuildParadisCanalDistrict(Form a, Pigments p)
        {
            const float half = 6.8f;
            // Trost / Shiganshina internal canal street with Bavarian half-timbered houses, arched stone bridge & evacuation barge!
            a.Box(0f, 0f, 0f, half * 2f, .08f, half * 2f, HCobble);
            // Stone-embanked turquoise canal running along local Z (width 3.6m)
            a.Box(0f, .03f, 0f, 3.65f, .06f, half * 1.98f, CanalWater);
            a.Box(0f, .05f, 0f, 2.20f, .04f, half * 1.98f, MoatWaterBright);
            for (int s = -1; s <= 1; s += 2)
                a.Box(s * 1.88f, .06f, 0f, .34f, .24f, half * 1.98f, HLimestone);
            // Arched stone footbridge + moored evacuation river barge
            Taper(a, 0f, .18f, 1.85f, 4.65f, 2.15f, .62f, 2.45f, 1.95f, HLimestone);
            a.Box(0f, .12f, -2.85f, 1.25f, .34f, 3.15f, HTimberWarm);
            a.Box(0f, .46f, -2.85f, .92f, .42f, 1.55f, HCanvasCream);
            // Steep-roofed orange Bavarian houses hugging BOTH canal quays!
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 4.55f;
                CourtyardHouse(a, x,  3.55f, 3.60f, 4.10f, 2.65f, HParadisPlaster, s < 0 ? HParadisRoofA : HParadisRoofC, HTimberDark, pitchedTransverse: true);
                CourtyardHouse(a, x, -3.55f, 3.60f, 4.10f, 2.45f, HParadisPlaster, s < 0 ? HParadisRoofB : HParadisRoofA, HTimberDark, pitchedTransverse: true);
            }
        }

        // ================================================================ 7) GRAND OUTER HISTORIC RAMPART & GATES

        static void BuildHistoricOuterWall(Form a, HistoricCityArchetype arch, Pigments p, bool isGate)
        {
            // Unit 12m outer wall curtain spanning X in [-6..+6], facing outward toward -Z!
            const float len = 12.0f;

            // Dedicated Attack on Titan 50m-class Cyclopean Titan Wall (帕拉迪巨墙 — 高耸光滑石墙 + 墙顶轨道加农炮 + 吊车 + 铁栅巨门)!
            if (arch == HistoricCityArchetype.ParadisTripleWall)
            {
                BuildParadisTitanWall(a, len, isGate);
                return;
            }

            uint stone = arch == HistoricCityArchetype.ConstantinopleMese ? BlendHex(HMarble, HTerracotta, .28f)
                : arch == HistoricCityArchetype.BaghdadRoundCity ? HSandstone
                : arch == HistoricCityArchetype.MedievalEuroBurg ? HLimestone
                : BlendHex(HRammedEarth, HGrayBrick, .45f);
            uint trim = arch == HistoricCityArchetype.ConstantinopleMese ? HTerracotta
                : arch == HistoricCityArchetype.BaghdadRoundCity ? HTurquoise
                : arch == HistoricCityArchetype.MedievalEuroBurg ? HSlate
                : HTileDark;

            if (isGate)
            {
                // Flanking wall wings leaving central 4.4m portal clear for the avenue!
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Box(s * 4.35f, 0f, 0f, 3.35f, 3.60f, 1.75f, stone);
                    if (arch == HistoricCityArchetype.MedievalEuroBurg || arch == HistoricCityArchetype.BaghdadRoundCity)
                    {
                        a.Round(s * 2.55f, 0f, -.35f, 1.25f, 1.25f, 5.20f, .92f, Shade(stone, 8), 10);
                        if (arch == HistoricCityArchetype.BaghdadRoundCity)
                            AcadCupola(a, s * 2.55f, 5.20f, -.35f, 1.18f, 1.18f, 1.45f, HGold, HGold, onion: true);
                        else
                            a.Round(s * 2.55f, 5.20f, -.35f, 1.38f, 1.38f, 1.85f, .06f, trim, 10);
                    }
                    else
                    {
                        a.Box(s * 2.65f, 0f, -.25f, 1.85f, 4.95f, 2.25f, Shade(stone, 6));
                    }
                }
                // Overhead gate bridge + monumental culture gatehouse crown!
                a.Box(0f, 3.05f, 0f, 5.40f, 1.10f, 2.05f, stone);
                if (arch == HistoricCityArchetype.TangChanganFangShi || arch == HistoricCityArchetype.SongLinanCanalMarket)
                {
                    a.Box(0f, 4.15f, 0f, 6.20f, 1.85f, 2.35f, HVermilion);
                    AcadPitched(a, 0f, 6.00f, 0f, 7.20f, 3.15f, 1.35f, .60f, HTileBlue, HGold);
                }
                else if (arch == HistoricCityArchetype.ConstantinopleMese)
                {
                    // Byzantine Golden Gate triumphal arch!
                    a.Box(0f, 4.15f, 0f, 5.80f, 1.25f, 2.15f, HMarble);
                    a.Box(0f, 5.40f, -.25f, 2.25f, .85f, .95f, HGold);
                }
                else if (arch == HistoricCityArchetype.BaghdadRoundCity)
                {
                    AcadCupola(a, 0f, 4.15f, 0f, 1.95f, 1.95f, 2.35f, HGold, HGold, onion: true);
                }
                else
                {
                    AcadParapet(a, 0f, 4.15f, 0f, 5.40f, 2.15f, Shade(stone, -12), stone, .65f);
                }
                return;
            }

            // Standard curtain wall + defensive tower
            a.Box(0f, 0f, 0f, len, 3.55f, 1.65f, stone);
            a.Box(0f, 3.55f, -.62f, len, .52f, .36f, Shade(stone, -10));
            if (arch == HistoricCityArchetype.ConstantinopleMese)
            {
                // Iconic DOUBLE THEODOSIAN WALL: lower outer curtain wall + dry moat ditch in front (-Z)!
                a.Box(0f, 0f, -2.55f, len, 2.15f, 1.10f, Shade(stone, -8));
                a.Box(0f, 1.45f, -.05f, len + .04f, .28f, 1.72f, HTerracotta);
                a.Box(0f, .02f, -4.65f, len, .08f, 2.20f, DitchEarth);
                // Tall projecting octagonal/square Theodosian tower
                a.Box(0f, 0f, -.65f, 2.35f, 5.40f, 2.35f, Shade(stone, 6));
                a.Box(0f, 5.40f, -.65f, 2.48f, .38f, 2.48f, HTerracotta);
            }
            else if (arch == HistoricCityArchetype.BaghdadRoundCity)
            {
                // Double concentric sandstone wall + round bastion tower
                a.Box(0f, 0f, -2.40f, len, 2.00f, 1.00f, Shade(stone, -12));
                a.Round(0f, 0f, -.75f, 1.25f, 1.25f, 4.85f, .92f, Shade(stone, 6), 10);
                AcadCupola(a, 0f, 4.85f, -.75f, 1.15f, 1.15f, 1.05f, HTurquoise, HGold);
            }
            else if (arch == HistoricCityArchetype.MedievalEuroBurg)
            {
                // Stone wall + projecting round drum turret with slate cone + water moat
                a.Round(0f, 0f, -.85f, 1.15f, 1.15f, 4.90f, .92f, Shade(stone, 6), 10);
                a.Round(0f, 4.90f, -.85f, 1.28f, 1.28f, 1.75f, .06f, HSlate, 10);
                BuildWaterMoatChannel(a, 0f, len, -3.25f, 1.95f, HLimestone, MoatWaterDeep, MoatWaterBright, MoatFoam);
            }
            else
            {
                // Tang/Song grand outer rampart + Mamian bastion + timber watch-pavilion + wide water moat!
                a.Box(0f, 0f, -.75f, 2.45f, 3.85f, 2.05f, Shade(stone, -6));
                a.Box(0f, 3.85f, -.75f, 2.10f, 1.25f, 1.65f, HVermilion);
                AcadPitched(a, 0f, 5.10f, -.75f, 2.75f, 2.25f, .75f, .55f, trim, HVermilion);
                BuildWaterMoatChannel(a, 0f, len, -3.45f, 2.15f, HGrayBrick, MoatWaterDeep, MoatWaterBright, MoatFoam);
            }
        }

        static void BuildParadisTitanWall(Form a, float len, bool isGate)
        {
            // Towering smooth pale-stone cyclopean wall (8.6m tall — over 2.4x regular castle walls!) with wall-top cannon rails!
            const float wh = 8.60f;
            if (isGate)
            {
                // Massive twin gate monoliths framing a 4.5m tall recessed Iron-Portcullis Titan Gate!
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Box(s * 4.15f, 0f, 0f, 3.75f, wh, 2.60f, HParadisWall);
                    a.Box(s * 2.55f, 0f, -.45f, 1.55f, wh + 1.15f, 3.10f, Shade(HParadisWall, 6));
                    // Rail-mounted flanking cannon atop each gate tower
                    a.Box(s * 3.85f, wh + .05f, -.55f, .92f, .46f, .92f, HTimberDark);
                    a.Round(s * 3.85f, wh + .52f, -1.15f, .24f, .24f, 1.85f, .72f, HIronDark, 6);
                }
                // Towering cyclopean overhead gate lintel bridge (y = 5.4..9.4m) + raised crosshatched dark-iron portcullis!
                a.Box(0f, 5.45f, 0f, 5.20f, 3.95f, 2.85f, HParadisWall);
                a.Box(0f, 9.40f, -.95f, 6.20f, .65f, .45f, HParadisWallDark);
                // Iron portcullis grate bars visible across upper portal
                a.Box(0f, 3.85f, -1.15f, 4.45f, 1.65f, .26f, HIronDark);
                if (!a.simple)
                {
                    for (int gx = -2; gx <= 2; gx++)
                        a.Box(gx * .85f, 3.05f, -1.18f, .16f, 2.45f, .18f, Shade(HIronDark, -10));
                    // Survey Corps & Garrison banners flanking the portal
                    a.Box(-2.85f, 4.45f, -1.98f, .75f, 2.15f, .10f, HSurveyGreen);
                    a.Box( 2.85f, 4.45f, -1.98f, .75f, 2.15f, .10f, HCanvasRed);
                }
                return;
            }

            // Smooth battered 50m-class cyclopean wall body (no water moat — rises straight from grass & cobblestones!)
            Taper(a, 0f, 0f, 0f, len + .25f, 2.75f, wh, len + .25f, 2.10f, HParadisWall);
            // Cyclopean vertical joint ribs + heavy crown parapet cornice
            a.Box(0f, wh, -.92f, len + .25f, .62f, .36f, HParadisWallDark);
            a.Box(0f, wh,  .88f, len + .25f, .46f, .30f, HParadisWallDark);
            if (!a.simple)
            {
                for (int r = -1; r <= 1; r++)
                    a.Box(r * 3.85f, 0f, -1.24f, .24f, wh, .24f, HParadisWallDark);
                // Twin iron railway tracks running along the top walkway for sliding garrison cannons!
                a.Box(0f, wh + .04f, -.36f, len + .20f, .10f, .14f, HIronDark);
                a.Box(0f, wh + .04f,  .36f, len + .20f, .10f, .14f, HIronDark);
                // Rail-Mounted Garrison Cannon pointing outward (-Z) + Timber Lift Crane Hoist!
                a.Box(-1.8f, wh + .14f, -.15f, 1.05f, .48f, 1.15f, HTimberDark);
                a.Box(-1.8f, wh + .60f, -1.05f, .36f, .36f, 1.95f, HIronDark);
                // Wooden wall-top hoist winch crane for raising horses & supplies
                a.Box(3.4f, wh + .04f, .10f, .26f, 1.95f, .26f, HTimberWarm);
                a.Box(3.4f, wh + 1.85f, -.65f, .24f, .24f, 1.95f, HTimberWarm);
            }
        }

        // ================================================================ 8) WARM NIGHT LANTERN GLOW

        static void BuildHistoricLanternGlow(Form g, HistoricBlockKind kind)
        {
            const uint warmLantern = 0xffcf70;
            const uint marketGlow = 0xffb858;
            switch (kind)
            {
                case HistoricBlockKind.TangGrandMarket:
                case HistoricBlockKind.SongImperialShophouses:
                case HistoricBlockKind.SongWaziTheaterQuarter:
                case HistoricBlockKind.EuroMarketSquare:
                case HistoricBlockKind.AbbasidVaultedBazaar:
                    for (int gx = -1; gx <= 1; gx++)
                    for (int gz = -1; gz <= 1; gz++)
                        g.Box(gx * 3.4f, 1.35f, gz * 3.4f, .38f, .38f, .38f, marketGlow);
                    break;
                case HistoricBlockKind.TangBuddhistPagodaWard:
                case HistoricBlockKind.ByzantineDomedBasilica:
                case HistoricBlockKind.AbbasidGreatMosque:
                case HistoricBlockKind.EuroGothicCathedral:
                case HistoricBlockKind.ParadisMitrasPalacePlaza:
                case HistoricBlockKind.ParadisGarrisonBarracks:
                    for (int s = -1; s <= 1; s += 2)
                        g.Box(s * 2.2f, 2.15f, -3.4f, .42f, .52f, .18f, warmLantern);
                    g.Box(0f, 3.85f, .4f, .52f, .52f, .52f, warmLantern);
                    break;
                default:
                    for (int qx = -1; qx <= 1; qx += 2)
                    for (int qz = -1; qz <= 1; qz += 2)
                        g.Box(qx * 3.2f, 1.05f, qz * 3.2f, .32f, .34f, .32f, warmLantern);
                    break;
            }
        }
    }
}
