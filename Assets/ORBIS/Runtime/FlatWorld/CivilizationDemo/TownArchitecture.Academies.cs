using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        public enum AcademyStyle
        {
            Huaxia = 0,
            Japan = 1,
            Xizang = 2,
            Roma = 3,
            Gothic = 4,
            Slavonic = 5,
            Viking = 6,
            Islamic = 7,
            Egypt = 8,
            India = 9,
            Steppe = 10,
            Aztec = 11,
            African = 12,
            Woodland = 13
        }

        public const int AcademyStyleCount = (int)AcademyStyle.Woodland + 1;
        public const int AcademyTierCount = 3;

        static readonly Mesh[] academyMeshes = new Mesh[AcademyStyleCount * AcademyTierCount * 2];
        static readonly Mesh[] scholarParties = new Mesh[6];

        readonly struct AcademyPalette
        {
            public readonly uint wall, beam, roof, trim, stone;
            public AcademyPalette(uint wall, uint beam, uint roof, uint trim, uint stone)
            {
                this.wall = wall; this.beam = beam; this.roof = roof; this.trim = trim; this.stone = stone;
            }
        }

        public static AcademyStyle ResolveAcademyStyle(string family, AW3CivCircle fallback = AW3CivCircle.Huaxia)
        {
            if (!string.IsNullOrWhiteSpace(family))
            {
                string s = family.Trim();
                if (s.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase))
                    s = s.Substring("Culture_".Length);
                switch (s.ToLowerInvariant())
                {
                    case "huaxia": case "china": case "shanhai": case "aosong": case "manzhou":
                    case "nvzhen": case "jurchen": case "华夏": case "華夏": case "现代中国": case "山海经": case "女真":
                        return AcademyStyle.Huaxia;
                    case "japan": case "日本":
                        return AcademyStyle.Japan;
                    case "xizang": case "tibet": case "青藏":
                        return AcademyStyle.Xizang;
                    case "roma": case "罗马": case "羅馬":
                        return AcademyStyle.Roma;
                    case "frankish": case "germanic": case "western": case "emperor": case "elffancy": case "corporate":
                    case "法兰克": case "日耳曼": case "剑与魔法": case "帝皇": case "精灵幻想": case "企业":
                        return AcademyStyle.Gothic;
                    case "slavonic": case "斯拉夫":
                        return AcademyStyle.Slavonic;
                    case "viking": case "维京":
                        return AcademyStyle.Viking;
                    case "arab": case "arabic": case "persepolis": case "persia": case "kosher":
                    case "阿拉伯": case "波斯": case "犹太":
                        return AcademyStyle.Islamic;
                    case "egypt": case "埃及":
                        return AcademyStyle.Egypt;
                    case "india": case "印度":
                        return AcademyStyle.India;
                    case "youmu": case "wintercamp": case "nomad": case "nomad_winter": case "yurt": case "游牧":
                        return AcademyStyle.Steppe;
                    case "aztec": case "阿兹特克":
                        return AcademyStyle.Aztec;
                    case "swahili": case "bantu": case "zulu": case "斯瓦希里": case "班图": case "祖鲁":
                        return AcademyStyle.African;
                    case "ojibwe": case "woodland": case "奥吉布瓦":
                        return AcademyStyle.Woodland;
                }
            }
            switch (fallback)
            {
                case AW3CivCircle.Western: return AcademyStyle.Roma;
                case AW3CivCircle.Islamic: return AcademyStyle.Islamic;
                case AW3CivCircle.Dharmic: return AcademyStyle.India;
                case AW3CivCircle.EastAsiaRim: return AcademyStyle.Japan;
                case AW3CivCircle.Steppe: return AcademyStyle.Steppe;
                case AW3CivCircle.AmericasAfrica: return AcademyStyle.Aztec;
                default: return AcademyStyle.Huaxia;
            }
        }

        public static string AcademyStyleLabel(AcademyStyle style)
        {
            switch (style)
            {
                case AcademyStyle.Huaxia: return "HUAXIA";
                case AcademyStyle.Japan: return "JAPAN";
                case AcademyStyle.Xizang: return "XIZANG";
                case AcademyStyle.Roma: return "ROMA";
                case AcademyStyle.Gothic: return "WESTERN";
                case AcademyStyle.Slavonic: return "SLAVONIC";
                case AcademyStyle.Viking: return "VIKING";
                case AcademyStyle.Islamic: return "ISLAMIC";
                case AcademyStyle.Egypt: return "EGYPT";
                case AcademyStyle.India: return "INDIA";
                case AcademyStyle.Steppe: return "STEPPE";
                case AcademyStyle.Aztec: return "AZTEC";
                case AcademyStyle.African: return "AFRICAN";
                case AcademyStyle.Woodland: return "WOODLAND";
                default: return "HUAXIA";
            }
        }

        static AcademyPalette AcademyPaletteFor(AcademyStyle s)
        {
            switch (s)
            {
                case AcademyStyle.Huaxia:   return new AcademyPalette(Plaster, Lacquer, Slate, Gold, StoneCap);
                case AcademyStyle.Japan:    return new AcademyPalette(0xe8dec3, 0x4b382f, 0x485666, 0xc7a35e, 0x99958f);
                case AcademyStyle.Xizang:   return new AcademyPalette(0xeae2cc, 0x5c3e35, 0x9c3d30, 0xd9ad58, 0x9d8f7e);
                case AcademyStyle.Roma:     return new AcademyPalette(0xe5d3b2, 0xb89d7e, 0xb66248, 0xcfa45a, 0xc3b49d);
                case AcademyStyle.Gothic:   return new AcademyPalette(0xcbc0ac, 0x6f5c4a, 0x556478, 0xc29954, 0x9f9587);
                case AcademyStyle.Slavonic: return new AcademyPalette(0xe2d7c2, 0x734e37, 0x4c7c85, 0xd8ad52, 0x9f9380);
                case AcademyStyle.Viking:   return new AcademyPalette(0x9a7149, 0x5b422e, 0x697651, 0xb89858, 0x89846f);
                case AcademyStyle.Islamic:  return new AcademyPalette(0xdec494, 0x9c7552, 0x3f847c, 0xd9ad58, 0xbfa278);
                case AcademyStyle.Egypt:    return new AcademyPalette(0xe3c28a, 0xb18858, 0xcba66e, 0x3e898a, 0xbea47c);
                case AcademyStyle.India:    return new AcademyPalette(0xdfab80, 0x945e45, 0xb86649, 0xe1b766, 0xba8d73);
                case AcademyStyle.Steppe:   return new AcademyPalette(0xe4d7b4, 0x7c5439, 0xd4c4a2, 0xb84836, 0xa38c68);
                case AcademyStyle.Aztec:    return new AcademyPalette(0xdcd0b0, 0x9a644f, 0xb59c66, 0x3b8c82, 0xaaa089);
                case AcademyStyle.African:  return new AcademyPalette(0xc78957, 0x6e482e, 0xb57a49, 0xdcb46a, 0xa8764c);
                case AcademyStyle.Woodland: return new AcademyPalette(0xcab792, 0x6e5640, 0xb29874, 0x9b5038, 0x998e78);
                default:                    return new AcademyPalette(Plaster, Lacquer, Slate, Gold, StoneCap);
            }
        }

        public static GameObject Academy(Transform parent, string family, int level, bool simplified, AW3CivCircle fallback = AW3CivCircle.Huaxia)
            => Academy(parent, ResolveAcademyStyle(family, fallback), level, simplified);

        public static GameObject Academy(Transform parent, AcademyStyle style, int level, bool simplified)
        {
            int tier = Mathf.Clamp(level, 1, AcademyTierCount);
            return Instance(parent, $"{style} Academy Lv{tier}",AcademyPrototype(style,tier,simplified));
        }

        // Street facilities combine this borrowed mesh with their plinth.
        // Do not create a temporary GameObject for a bounds or geometry query.
        internal static Mesh AcademyPrototype(AcademyStyle style,int level,bool simplified)
        {
            int tier=Mathf.Clamp(level,1,AcademyTierCount);
            int idx = ((int)style * AcademyTierCount + (tier - 1)) * 2 + (simplified ? 1 : 0);
            if (!academyMeshes[idx])
            {
                var art = new Form(simplified);
                BuildAcademyGeometry(art, style, tier);
                academyMeshes[idx] = art.FinishBuilding($"{style} Academy Lv{tier}" + (simplified ? " · atlas" : " · local"));
            }
            return academyMeshes[idx];
        }

        public static GameObject ScholarParty(Transform parent, AW3TravelTransportMode mode)
        {
            int idx = Mathf.Clamp((int)mode, 0, scholarParties.Length - 1);
            if (!scholarParties[idx])
            {
                var art = new Form(false);
                BuildScholarTransport(art, mode);
                scholarParties[idx] = art.Finish("Scholar " + mode);
            }
            return Instance(parent, "Scholar " + mode, scholarParties[idx]);
        }

        // ---------- Procedural Geometry Helpers (Self-contained for clean Didu_main merge) ----------

        static void AcadTaper(Form a, float x, float y, float z, float w, float d, float rise, float uw, float ud, uint color)
        {
            Vector3 l = P(x - w * .5f, y, z - d * .5f), r = P(x + w * .5f, y, z - d * .5f), rear = Vector3.forward * d;
            Vector3 u = P(x - uw * .5f, y + rise, z - ud * .5f), v = P(x + uw * .5f, y + rise, z - ud * .5f), back = Vector3.forward * ud;
            a.Quad(l, r, v, u, Vector3.back, color);
            a.Quad(r + rear, l + rear, u + back, v + back, Vector3.forward, color);
            a.Quad(l + rear, l, u, u + back, Vector3.left, color);
            a.Quad(r, r + rear, v + back, v, Vector3.right, color);
            if (uw > .001f && ud > .001f) a.Quad(u, v, v + back, u + back, Vector3.up, color);
        }

        static void AcadPitched(Form a, float x, float y, float z, float w, float d, float rise, float ridgeRatio, uint roof, uint fascia, bool transverse = false)
        {
            float topW = transverse ? 0 : w * ridgeRatio, topD = transverse ? d * ridgeRatio : 0;
            a.Box(x, y - .07f, z, w, .08f, d, fascia);
            AcadTaper(a, x, y, z, w, d, rise, topW, topD, roof);
            a.Box(x, y + rise - .02f, z, Mathf.Max(.085f, topW + .07f), .07f, Mathf.Max(.085f, topD + .07f), fascia);
            if (a.simple) return;
            for (int row = 1; row < 4; row++)
            {
                float t = row / 4f;
                float edgeW = Mathf.Lerp(w, topW, t), edgeD = Mathf.Lerp(d, topD, t);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 across = transverse ? Vector3.forward * edgeD : Vector3.right * edgeW;
                    Vector3 run = transverse ? Vector3.right * edgeW : Vector3.forward * edgeD;
                    Vector3 center = P(x, y + rise * t + .014f, z) + run * .5f * side;
                    a.Beam(center - across * .46f, center + across * .46f, .028f, .032f, Shade(roof, (row & 1) == 0 ? 8 : -10));
                }
            }
        }

        static void AcadCupola(Form a, float x, float y, float z, float rx, float rz, float h, uint roof, uint trim, bool onion = false)
        {
            int n = a.simple ? 8 : 12;
            float shoulder = onion ? 1.16f : .92f;
            a.Round(x, y, z, rx, rz, h * .30f, shoulder, roof, n);
            a.Round(x, y + h * .30f, z, rx * shoulder, rz * shoulder, h * .38f, .64f / shoulder, roof, n);
            a.Round(x, y + h * .68f, z, rx * .64f, rz * .64f, h * .32f, .07f, Shade(roof, 7), n);
            a.Round(x, y + h, z, .05f, .05f, .16f, .20f, trim, 6);
        }

        static void AcadParapet(Form a, float x, float topY, float z, float w, float d, uint roof, uint wall, float h = .20f)
        {
            a.Box(x, topY - .05f, z, w + .16f, .12f, d + .16f, roof);
            float y = topY + .06f;
            for (int s = -1; s <= 1; s += 2)
            {
                a.Box(x, y, z + s * d * .5f, w + .12f, h, .10f, wall);
                a.Box(x + s * w * .5f, y, z, .10f, h, d + .08f, wall);
            }
        }

        static void AcadColumns(Form a, float x, float floorY, float z, float spanW, int count, float h, uint shaft, uint cap, uint baseCol, bool round = true)
        {
            float r = Mathf.Clamp(spanW / (count * 6.5f), .07f, .12f);
            for (int i = 0; i < count; i++)
            {
                float cx = count == 1 ? x : x - spanW * .5f + spanW * i / (count - 1f);
                a.Box(cx, floorY, z, r * 2.7f, .12f, r * 2.7f, baseCol);
                if (round) a.Round(cx, floorY + .11f, z, r, r, h - .22f, .90f, shaft, a.simple ? 6 : 10);
                else a.Box(cx, floorY + .11f, z, r * 1.75f, h - .22f, r * 1.75f, shaft);
                a.Box(cx, floorY + h - .12f, z, r * 3.1f, .13f, r * 2.9f, cap);
            }
        }

        static void AcadDoorAndWindows(Form a, float x, float floorY, float frontZ, float w, float h, uint doorCol, uint trimCol)
        {
            Door(a, P(x, floorY, frontZ), Mathf.Min(1.05f, w * .26f), Mathf.Min(1.42f, h * .76f), doorCol);
            if (w >= 2.6f)
            {
                for (int s = -1; s <= 1; s += 2)
                    Window(a, P(x + s * w * .32f, floorY + h * .34f, frontZ), Mathf.Min(.95f, w * .20f), h * .40f);
            }
            if (!a.simple)
            {
                a.Box(x, floorY + h * .82f, frontZ - .06f, Mathf.Min(1.1f, w * .30f), .22f, .07f, DarkWood);
                a.Box(x, floorY + h * .85f, frontZ - .10f, Mathf.Min(.92f, w * .25f), .15f, .03f, trimCol);
            }
        }

        static void AcadStele(Form a, float x, float y, float z, uint stone, uint cap)
        {
            a.Box(x, y, z, .42f, .15f, .28f, stone);
            a.Box(x, y + .15f, z, .29f, .78f, .11f, Shade(stone, -14));
            a.Box(x, y + .92f, z, .36f, .12f, .18f, cap);
        }

        static void AcadStandard(Form a, float x, float y, float z, float h, uint pole, uint cloth, uint finial)
        {
            a.Box(x, y, z, .22f, .14f, .22f, Stone);
            a.Box(x, y + .13f, z, .075f, h, .075f, pole);
            a.Round(x, y + .13f + h, z, .06f, .06f, .12f, .2f, finial, 6);
            a.Box(x + .18f, y + h - .02f, z, .44f, .048f, .055f, pole);
            Banner(a, x + .19f, y + h - .05f, z - .02f, .34f, .64f, cloth);
        }

        static void BuildAcademyGeometry(Form a, AcademyStyle style, int tier)
        {
            var p = AcademyPaletteFor(style);
            switch (style)
            {
                case AcademyStyle.Huaxia:   BuildHuaxiaAcademy(a, p, tier); break;
                case AcademyStyle.Japan:    BuildJapanAcademy(a, p, tier); break;
                case AcademyStyle.Xizang:   BuildXizangAcademy(a, p, tier); break;
                case AcademyStyle.Roma:     BuildRomaAcademy(a, p, tier); break;
                case AcademyStyle.Gothic:   BuildGothicAcademy(a, p, tier); break;
                case AcademyStyle.Slavonic: BuildSlavonicAcademy(a, p, tier); break;
                case AcademyStyle.Viking:   BuildVikingAcademy(a, p, tier); break;
                case AcademyStyle.Islamic:  BuildIslamicAcademy(a, p, tier); break;
                case AcademyStyle.Egypt:    BuildEgyptAcademy(a, p, tier); break;
                case AcademyStyle.India:    BuildIndiaAcademy(a, p, tier); break;
                case AcademyStyle.Steppe:   BuildSteppeAcademy(a, p, tier); break;
                case AcademyStyle.Aztec:    BuildAztecAcademy(a, p, tier); break;
                case AcademyStyle.African:  BuildAfricanAcademy(a, p, tier); break;
                case AcademyStyle.Woodland: BuildWoodlandAcademy(a, p, tier); break;
            }
        }

        // ---------- 1. HUAXIA (精舍乡塾 -> 州府书院 -> 皇家太学) ----------

        static void BuildHuaxiaAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                a.Box(0, 0, .20f, 4.10f, .26f, 2.70f, p.stone);
                Steps(a, 0, -1.16f, .26f, 1.30f, .55f, a.simple ? 2 : 3);
                Room(a, 0, .26f, .35f, 3.20f, 1.48f, 1.85f, p.wall, Timber);
                AcadDoorAndWindows(a, 0, .26f, -.575f, 3.20f, 1.48f, Timber, Jade);
                for (int s = -1; s <= 1; s += 2)
                    Pillar(a, s * 1.45f, .26f, -.92f, .09f, 1.72f, Timber);
                Roof(a, new RoofShape(0, .20f, 2.15f, 1.45f, 1.72f, .76f, .64f, .18f), p.roof, Ridge);
                AcadStele(a, -1.65f, 0, -1.35f, p.stone, p.roof);
                if (!a.simple) Vessel(a, 1.50f, 0, -1.30f, .16f, .38f, Pot);
            }
            else if (tier == 2)
            {
                // U-shaped Prefectural Academy (州府书院: 明伦堂 + 东西厢房 + 鼎炉 + 学幡)
                a.Box(0, 0, .22f, 6.20f, .34f, 4.00f, Stone);
                a.Box(0, .30f, .22f, 6.38f, .14f, 4.14f, p.stone);
                Steps(a, 0, -1.85f, .44f, 1.80f, .75f, a.simple ? 3 : 4);
                // Main Lecture Hall (明伦堂)
                Room(a, 0, .44f, .88f, 4.30f, 1.72f, 1.90f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .44f, -.07f, 4.30f, 1.72f, p.beam, Jade);
                for (int s = -1; s <= 1; s += 2)
                {
                    Pillar(a, s * 1.05f, .44f, -.45f, .10f, 2.14f, p.beam);
                    Pillar(a, s * 2.12f, .44f, -.45f, .10f, 2.14f, p.beam);
                    // Side study wings (东西厢房)
                    float wx = s * 2.28f;
                    Room(a, wx, .44f, -.88f, 1.32f, 1.24f, 1.48f, p.wall, Timber);
                    Roof(a, new RoofShape(wx, -.88f, .92f, .98f, 1.66f, .52f, .60f, .14f), Shade(p.roof, 6), Ridge);
                }
                Roof(a, new RoofShape(0, .74f, 2.75f, 1.56f, 2.14f, .86f, .62f, .22f), p.roof, Ridge);
                // Courtyard Bronze Tripod (鼎)
                a.Round(0, .44f, -.98f, .28f, .28f, .14f, .90f, p.stone, 8);
                Vessel(a, 0, .58f, -.98f, .22f, .46f, Jade);
                AcadStandard(a, -2.55f, 0, -1.96f, 1.55f, p.beam, RedCloth, p.trim);
                AcadStandard(a, 2.55f, 0, -1.96f, 1.55f, p.beam, RedCloth, p.trim);
            }
            else
            {
                // Grand Imperial Academy (皇家太学 / 稷下学宫: 双层汉白玉台基 + 重檐庑殿顶 + 藏书双楼 + 棂星牌坊)
                a.Box(0, 0, .26f, 7.20f, .32f, 4.40f, Stone);
                a.Box(0, .32f, .42f, 5.90f, .30f, 3.30f, p.stone);
                Steps(a, 0, -1.94f, .32f, 2.20f, .70f, a.simple ? 2 : 3);
                Steps(a, 0, -1.23f, .62f, 1.80f, .58f, a.simple ? 2 : 3);
                // Main Hall Tier 1 + Double-Eaved Upper Pavilion
                Room(a, 0, .62f, .68f, 4.70f, 1.78f, 2.20f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .62f, -.42f, 4.70f, 1.78f, p.beam, p.trim);
                for (int s = -1; s <= 1; s += 2)
                {
                    Pillar(a, s * 1.15f, .62f, -.82f, .11f, 2.38f, p.beam);
                    Pillar(a, s * 2.35f, .62f, -.82f, .115f, 2.38f, p.beam);
                    // Flanking Bell & Library Pavilions (东西藏书楼)
                    float px = s * 2.78f;
                    Room(a, px, .32f, -.65f, 1.24f, 1.76f, 1.38f, p.wall, p.beam);
                    Roof(a, new RoofShape(px, -.65f, .86f, .92f, 2.06f, .55f, .45f, .18f), p.roof, p.trim);
                    if (!a.simple) a.Round(px, 2.60f, -.65f, .07f, .07f, .24f, .15f, p.trim, 6);
                }
                Roof(a, new RoofShape(0, .58f, 3.10f, 1.75f, 2.38f, .78f, .64f, .24f), p.roof, p.trim);
                Room(a, 0, 2.86f, .62f, 3.40f, .64f, 1.56f, p.beam, p.trim);
                if (!a.simple)
                    for (int i = -1; i <= 1; i++)
                        Window(a, P(i * .90f, 3.04f, -.16f), .56f, .30f);
                Roof(a, new RoofShape(0, .62f, 2.35f, 1.32f, 3.48f, .96f, .62f, .26f), Shade(p.roof, 6), p.trim);
                // Front Ceremonial Gateway Arch (棂星门牌坊)
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Box(s * 1.12f, 0, -2.02f, .16f, 1.65f, .16f, p.beam);
                    AcadStandard(a, s * 1.75f, 0, -2.06f, 1.78f, p.beam, RedCloth, p.trim);
                }
                a.Box(0, 1.48f, -2.02f, 2.65f, .18f, .22f, p.beam);
                a.Box(0, 1.65f, -2.02f, 2.85f, .12f, .36f, p.roof);
                a.Box(0, 1.50f, -2.14f, .78f, .22f, .04f, p.trim);
            }
        }

        // ---------- 2. JAPAN (寺子私塾 -> 藩校讲堂 -> 大学寮学问所) ----------

        static void BuildJapanAcademy(Form a, AcademyPalette p, int tier)
        {
            void Irimoya(float x, float topY, float z, float w, float d, float h, bool goldFinial)
            {
                AcadTaper(a, x, topY - .05f, z, w, d, h * .48f, w * .70f, d * .56f, p.roof);
                a.Box(x, topY + h * .42f, z, w * .68f, .16f, d * .55f, p.wall);
                AcadPitched(a, x, topY + h * .56f, z, w * .78f, d * .68f, h * .44f, .94f, p.roof, p.beam);
                if (goldFinial)
                    for (int s = -1; s <= 1; s += 2)
                        a.Box(x + s * w * .34f, topY + h * .96f, z, .11f, .24f, .16f, p.trim);
            }

            if (tier == 1)
            {
                a.Box(0, 0, .15f, 3.90f, .24f, 2.65f, p.stone);
                a.Box(0, .24f, -.88f, 3.60f, .12f, .52f, p.beam); // Engawa veranda
                Room(a, 0, .24f, .30f, 3.20f, 1.42f, 1.85f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .24f, -.625f, 3.20f, 1.42f, p.beam, p.trim);
                Irimoya(0, 1.66f, .22f, 4.15f, 2.95f, .95f, false);
                // Stone lantern (石灯笼)
                a.Box(-1.55f, 0, -1.35f, .24f, .58f, .24f, p.stone);
                a.Box(-1.55f, .58f, -1.35f, .38f, .14f, .38f, p.roof);
            }
            else if (tier == 2)
            {
                a.Box(0, 0, .20f, 5.90f, .26f, 3.90f, p.stone);
                Room(a, -.45f, .26f, .70f, 3.80f, 1.68f, 2.00f, p.wall, p.beam);
                AcadDoorAndWindows(a, -.45f, .26f, -.30f, 3.80f, 1.68f, p.beam, p.trim);
                Irimoya(-.45f, 1.94f, .70f, 4.75f, 3.05f, 1.08f, false);
                // Library wing (文库)
                Room(a, 2.05f, .26f, -.65f, 1.45f, 1.38f, 1.75f, p.wall, p.beam);
                Irimoya(2.05f, 1.64f, -.65f, 2.00f, 2.35f, .72f, false);
                // Front wall & school gate (校门)
                a.Box(-1.75f, .26f, -1.68f, 2.10f, .62f, .18f, p.wall);
                a.Box(-1.75f, .88f, -1.68f, 2.22f, .10f, .28f, p.roof);
                for (int s = -1; s <= 1; s += 2)
                    a.Box(.25f + s * .62f, 0, -1.72f, .16f, 1.38f, .16f, p.beam);
                AcadPitched(a, .25f, 1.36f, -1.72f, 1.75f, .72f, .36f, .88f, p.roof, p.beam);
            }
            else
            {
                // Grand Daigakuryo (大学寮学问所: 两重入母屋大成殿 + 左右寮舍 + 大门)
                a.Box(0, 0, .24f, 7.00f, .36f, 4.30f, p.stone);
                Steps(a, 0, -1.90f, .36f, 2.10f, .68f, a.simple ? 2 : 4);
                Room(a, 0, .36f, .78f, 4.50f, 1.75f, 2.10f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .36f, -.27f, 4.50f, 1.75f, p.beam, p.trim);
                AcadTaper(a, 0, 2.05f, .78f, 5.55f, 3.05f, .52f, 3.90f, 2.05f, p.roof);
                Room(a, 0, 2.55f, .78f, 3.20f, .66f, 1.55f, p.wall, p.beam);
                Irimoya(0, 3.20f, .78f, 4.20f, 2.40f, 1.05f, true);
                for (int s = -1; s <= 1; s += 2)
                {
                    float sx = s * 2.68f;
                    Room(a, sx, .36f, -.72f, 1.28f, 1.32f, 1.70f, p.wall, p.beam);
                    Irimoya(sx, 1.68f, -.72f, 1.75f, 2.25f, .68f, false);
                    a.Box(s * 1.45f, .36f, -1.72f, .24f, .62f, .24f, p.stone);
                    a.Box(s * 1.45f, .98f, -1.72f, .38f, .14f, .38f, p.roof);
                }
                for (int s = -1; s <= 1; s += 2)
                    a.Box(s * .88f, 0, -2.00f, .17f, 1.56f, .17f, Lacquer);
                a.Box(0, 1.46f, -2.00f, 2.35f, .16f, .24f, Lacquer);
                AcadPitched(a, 0, 1.60f, -2.00f, 2.48f, .88f, .44f, .86f, p.roof, p.trim);
            }
        }

        // ---------- 3. XIZANG (经堂学舍 -> 扎仓辩经院 -> 大寺显密学院) ----------

        static void BuildXizangAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                AcadTaper(a, 0, 0, .20f, 3.60f, 2.50f, 1.65f, 3.30f, 2.24f, p.wall);
                a.Box(0, 1.45f, .20f, 3.38f, .20f, 2.32f, p.roof);
                AcadParapet(a, 0, 1.65f, .20f, 3.30f, 2.24f, p.beam, p.wall, .18f);
                AcadDoorAndWindows(a, 0, 0, -.95f, 3.20f, 1.45f, p.roof, p.trim);
                for (int s = -1; s <= 1; s += 2)
                    a.Box(s * 1.48f, 1.82f, -.82f, .05f, .52f, .05f, p.trim);
            }
            else if (tier == 2)
            {
                a.Box(0, 0, .18f, 5.80f, .24f, 3.90f, p.stone);
                AcadTaper(a, 0, .24f, .88f, 4.60f, 2.15f, 1.85f, 4.25f, 1.90f, p.wall);
                a.Box(0, 1.88f, .88f, 4.34f, .22f, 1.98f, p.roof);
                AcadParapet(a, 0, 2.09f, .88f, 4.25f, 1.90f, p.beam, p.wall, .20f);
                AcadDoorAndWindows(a, 0, .24f, -.14f, 4.10f, 1.65f, p.roof, p.trim);
                // Upper golden sanctuary box (金顶经阁)
                a.Box(0, 2.22f, .92f, 1.85f, .72f, 1.15f, p.roof);
                Roof(a, new RoofShape(0, .92f, 1.25f, .84f, 2.94f, .52f, .60f, .16f), p.trim, Shade(p.trim, 14));
                // Open Debate Courtyard Walls (辩经场围墙)
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Box(s * 2.55f, .24f, -.85f, .42f, 1.05f, 1.75f, p.wall);
                    a.Box(s * 2.55f, 1.28f, -.85f, .48f, .14f, 1.80f, p.roof);
                }
            }
            else
            {
                // Three-Tiered Monastic College (Potala / Sera style 大寺显密学院)
                AcadTaper(a, 0, 0, .35f, 6.80f, 4.10f, 1.25f, 6.30f, 3.70f, p.wall);
                Steps(a, 0, -1.70f, 1.25f, 1.50f, .95f, a.simple ? 3 : 6);
                AcadTaper(a, 0, 1.25f, .55f, 5.20f, 2.80f, 1.30f, 4.80f, 2.50f, p.wall);
                a.Box(0, 2.38f, .55f, 4.92f, .20f, 2.60f, p.roof);
                // Crimson Red Palace top college (红宫经殿)
                AcadTaper(a, 0, 2.55f, .68f, 3.20f, 1.90f, 1.12f, 2.95f, 1.72f, p.roof);
                Roof(a, new RoofShape(0, .68f, 1.95f, 1.24f, 3.66f, .76f, .64f, .22f), p.trim, Shade(p.trim, 16));
                // Flanking white stupas (白塔)
                for (int s = -1; s <= 1; s += 2)
                {
                    float sx = s * 2.68f;
                    a.Box(sx, 1.25f, -.65f, .68f, .42f, .68f, p.stone);
                    a.Round(sx, 1.67f, -.65f, .28f, .28f, .55f, .75f, p.wall, 8);
                    a.Round(sx, 2.22f, -.65f, .18f, .18f, .45f, .06f, p.trim, 8);
                }
            }
        }

        // ---------- 4. ROMA / CLASSICAL (柱廊学舍 -> 吕克昂博学院 -> 缪斯大图书馆) ----------

        static void BuildRomaAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                a.Box(0, 0, .15f, 4.00f, .30f, 2.85f, p.stone);
                Steps(a, 0, -1.28f, .30f, 1.80f, .50f, a.simple ? 2 : 3);
                a.Box(0, .30f, .45f, 3.25f, 1.52f, 1.75f, p.wall);
                AcadDoorAndWindows(a, 0, .30f, -.425f, 3.25f, 1.52f, p.beam, p.trim);
                AcadColumns(a, 0, .30f, -.95f, 3.10f, 4, 1.52f, p.wall, p.stone, p.stone, true);
                a.Box(0, 1.80f, -.95f, 3.55f, .16f, .32f, p.wall);
                AcadPitched(a, 0, 1.94f, .12f, 3.70f, 2.75f, .66f, 1f, p.roof, p.wall, true);
                a.Tri(P(-1.72f, 1.96f, -1.26f), P(1.72f, 1.96f, -1.26f), P(0, 2.52f, -1.26f), Vector3.back, p.wall);
            }
            else if (tier == 2)
            {
                // Lyceum / Athenaeum with 6-column portico + twin wings + semicircular exedra!
                a.Box(0, 0, .20f, 6.20f, .38f, 3.90f, p.stone);
                Steps(a, 0, -1.75f, .38f, 2.60f, .66f, a.simple ? 3 : 4);
                a.Box(0, .38f, .82f, 4.20f, 1.75f, 1.90f, p.wall);
                AcadDoorAndWindows(a, 0, .38f, -.13f, 4.20f, 1.75f, p.beam, p.trim);
                AcadColumns(a, 0, .38f, -.65f, 4.10f, 6, 1.75f, p.wall, p.trim, p.stone, true);
                a.Box(0, 2.10f, -.65f, 4.50f, .18f, .34f, p.wall);
                AcadPitched(a, 0, 2.26f, .42f, 4.65f, 2.65f, .78f, 1f, p.roof, p.wall, true);
                a.Tri(P(-2.18f, 2.28f, -.91f), P(2.18f, 2.28f, -.91f), P(0, 2.94f, -.91f), Vector3.back, p.wall);
                for (int s = -1; s <= 1; s += 2)
                {
                    float wx = s * 2.48f;
                    a.Box(wx, .38f, -.62f, 1.05f, 1.32f, 1.65f, p.wall);
                    AcadPitched(a, wx, 1.70f, -.62f, 1.28f, 1.85f, .44f, 1f, p.roof, p.wall, true);
                }
                // Exedra debate bench in front plaza
                a.Round(0, .38f, -1.25f, .72f, .45f, .24f, 1f, p.stone, 8);
            }
            else
            {
                // Grand Museion / Pantheon Dome Academy!
                a.Box(0, 0, .25f, 7.10f, .44f, 4.45f, p.stone);
                Steps(a, 0, -1.98f, .44f, 3.20f, .72f, a.simple ? 3 : 5);
                // Grand central cylindrical drum + ribbed Pantheon Dome
                int n = a.simple ? 10 : 16;
                a.Round(0, .44f, .92f, 2.05f, 1.85f, 1.95f, 1f, p.wall, n);
                a.Round(0, 2.38f, .92f, 2.15f, 1.95f, .22f, 1f, p.stone, n);
                AcadCupola(a, 0, 2.60f, .92f, 1.98f, 1.80f, 1.55f, p.roof, p.trim, false);
                // 8-column classical portico projecting forward
                a.Box(0, .44f, -.55f, 4.30f, 1.85f, .90f, p.wall);
                AcadDoorAndWindows(a, 0, .44f, -1.00f, 4.00f, 1.75f, p.beam, p.trim);
                AcadColumns(a, 0, .44f, -1.42f, 4.30f, 6, 1.85f, p.wall, p.trim, p.stone, true);
                a.Box(0, 2.26f, -1.42f, 4.70f, .20f, .36f, p.wall);
                AcadPitched(a, 0, 2.44f, -.88f, 4.80f, 1.55f, .76f, 1f, p.roof, p.wall, true);
                a.Tri(P(-2.25f, 2.46f, -1.66f), P(2.25f, 2.46f, -1.66f), P(0, 3.12f, -1.66f), Vector3.back, p.wall);
                // Flanking colonnaded archive wings
                for (int s = -1; s <= 1; s += 2)
                {
                    float wx = s * 2.75f;
                    a.Box(wx, .44f, .35f, 1.25f, 1.55f, 2.45f, p.wall);
                    AcadPitched(a, wx, 1.99f, .35f, 1.46f, 2.65f, .50f, 1f, p.roof, p.wall, true);
                }
            }
        }

        // ---------- 5. WESTERN / GOTHIC (修院经堂 -> 博雅学院 -> 皇家大学堂) ----------

        static void BuildGothicAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                a.Box(0, 0, .18f, 4.00f, .22f, 2.60f, p.stone);
                a.Box(0, .22f, .25f, 3.30f, 1.55f, 1.95f, p.wall);
                AcadDoorAndWindows(a, 0, .22f, -.725f, 3.30f, 1.55f, p.beam, p.trim);
                AcadPitched(a, 0, 1.77f, .25f, 3.70f, 2.35f, .92f, .92f, p.roof, p.beam, false);
                // Small timber bellcote turret
                a.Box(0, 2.45f, .25f, .44f, .52f, .44f, p.beam);
                AcadTaper(a, 0, 2.97f, .25f, .54f, .54f, .58f, 0, 0, p.roof);
            }
            else if (tier == 2)
            {
                // Collegiate Quadrangle + Octagonal Stair Turret
                a.Box(0, 0, .20f, 6.00f, .26f, 3.90f, p.stone);
                a.Box(-.35f, .26f, .72f, 4.10f, 1.82f, 2.00f, p.wall);
                AcadDoorAndWindows(a, -.35f, .26f, -.28f, 4.10f, 1.82f, p.beam, p.trim);
                AcadPitched(a, -.35f, 2.08f, .72f, 4.50f, 2.40f, 1.02f, .92f, p.roof, p.beam, false);
                // Octagonal stair tower
                a.Round(2.08f, .26f, -.22f, .55f, .55f, 2.65f, .95f, p.wall, 8);
                a.Round(2.08f, 2.90f, -.22f, .66f, .66f, 1.05f, .04f, p.roof, 8);
                // Cloister side wing
                a.Box(-2.15f, .26f, -.78f, 1.25f, 1.32f, 1.65f, p.wall);
                AcadPitched(a, -2.15f, 1.58f, -.78f, 1.48f, 1.90f, .55f, .88f, p.roof, p.beam, true);
                Banner(a, 2.08f, 2.50f, -.80f, .30f, .62f, RedCloth);
            }
            else
            {
                // Grand Gothic University with Tall Central Clock Spire & Twin Turrets!
                a.Box(0, 0, .25f, 7.10f, .34f, 4.30f, p.stone);
                Steps(a, 0, -1.88f, .34f, 2.00f, .62f, a.simple ? 2 : 4);
                // Twin Academic Wings
                a.Box(0, .34f, .75f, 5.80f, 1.92f, 2.05f, p.wall);
                AcadPitched(a, 0, 2.26f, .75f, 6.20f, 2.40f, 1.05f, .94f, p.roof, p.beam, false);
                for (int s = -1; s <= 1; s += 2)
                {
                    float wx = s * 2.55f;
                    a.Box(wx, .34f, -.72f, 1.48f, 1.55f, 1.75f, p.wall);
                    AcadPitched(a, wx, 1.89f, -.72f, 1.72f, 1.98f, .68f, .90f, p.roof, p.beam, true);
                    // Corner turrets
                    a.Round(s * 3.10f, .34f, .68f, .44f, .44f, 2.55f, .96f, p.wall, 8);
                    a.Round(s * 3.10f, 2.89f, .68f, .54f, .54f, .92f, .04f, p.roof, 8);
                    Banner(a, s * 1.45f, 2.10f, -.36f, .30f, .65f, p.trim);
                }
                // Central Clock & Bell Spire Tower (尖塔钟楼)
                a.Box(0, .34f, .10f, 1.65f, 3.25f, 1.55f, p.wall);
                AcadDoorAndWindows(a, 0, .34f, -.68f, 1.65f, 1.80f, p.beam, p.trim);
                // Clock / Rose window medallion
                a.Round(0, 2.75f, -.69f, .36f, .06f, .36f, 1f, p.trim, 8);
                AcadTaper(a, 0, 3.59f, .10f, 1.82f, 1.72f, 1.55f, .08f, .08f, p.roof);
                a.Box(0, 5.10f, .10f, .07f, .36f, .07f, p.trim);
            }
        }

        // ---------- 6. SLAVONIC (木构经舍 -> 金顶神学院 -> 帝国大科学院) ----------

        static void BuildSlavonicAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                a.Box(0, 0, .18f, 3.90f, .24f, 2.60f, p.stone);
                Room(a, 0, .24f, .28f, 3.20f, 1.50f, 1.90f, p.beam, DarkWood);
                AcadDoorAndWindows(a, 0, .24f, -.67f, 3.20f, 1.50f, DarkWood, p.trim);
                AcadPitched(a, 0, 1.74f, .28f, 3.65f, 2.30f, .68f, .82f, p.roof, p.trim);
                a.Round(0, 2.34f, .28f, .32f, .32f, .30f, .95f, p.wall, 8);
                AcadCupola(a, 0, 2.64f, .28f, .44f, .44f, .58f, p.roof, p.trim, true);
            }
            else if (tier == 2)
            {
                a.Box(0, 0, .20f, 5.80f, .30f, 3.70f, p.stone);
                Steps(a, 0, -1.66f, .30f, 1.60f, .56f, a.simple ? 2 : 4);
                a.Box(0, .30f, .45f, 4.70f, 1.82f, 2.30f, p.wall);
                AcadDoorAndWindows(a, 0, .30f, -.70f, 4.70f, 1.82f, p.beam, p.trim);
                AcadPitched(a, 0, 2.12f, .45f, 5.10f, 2.65f, .72f, .86f, p.roof, p.trim);
                // Three onion domes (三洋葱顶)
                for (int i = -1; i <= 1; i++)
                {
                    float r = i == 0 ? .58f : .38f;
                    float dy = i == 0 ? 2.80f : 2.55f;
                    a.Round(i * 1.48f, dy, .45f, r * .72f, r * .72f, .42f, .95f, p.wall, 8);
                    AcadCupola(a, i * 1.48f, dy + .42f, .45f, r, r, r * 1.38f, i == 0 ? p.trim : p.roof, p.trim, true);
                }
            }
            else
            {
                // Grand Five-Dome Imperial Academy (五穹顶帝国科学院)
                a.Box(0, 0, .24f, 7.00f, .38f, 4.25f, p.stone);
                Steps(a, 0, -1.90f, .38f, 2.20f, .68f, a.simple ? 3 : 4);
                a.Box(0, .38f, .55f, 5.80f, 2.00f, 2.65f, p.wall);
                AcadDoorAndWindows(a, 0, .38f, -.775f, 5.80f, 2.00f, p.beam, p.trim);
                AcadParapet(a, 0, 2.38f, .55f, 5.80f, 2.65f, p.roof, p.wall, .24f);
                // Central towering golden dome drum
                a.Round(0, 2.50f, .55f, .82f, .82f, .95f, .96f, p.wall, 10);
                AcadCupola(a, 0, 3.45f, .55f, 1.05f, 1.05f, 1.35f, p.trim, Shade(p.trim, 16), true);
                // Four corner turquoise onion cupolas
                for (int ix = -1; ix <= 1; ix += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        float cx = ix * 2.15f, cz = .55f + iz * .82f;
                        a.Round(cx, 2.50f, cz, .36f, .36f, .55f, .95f, p.wall, 8);
                        AcadCupola(a, cx, 3.05f, cz, .48f, .48f, .68f, p.roof, p.trim, true);
                    }
            }
        }

        // ---------- 7. VIKING (符文诗厅 -> 律法长屋院 -> 圣木智慧大厅) ----------

        static void BuildVikingAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                a.Box(0, 0, .18f, 3.90f, .20f, 2.70f, p.stone);
                Room(a, 0, .20f, .30f, 3.15f, 1.38f, 1.95f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .20f, -.675f, 3.15f, 1.38f, p.beam, p.trim);
                AcadTaper(a, 0, 1.50f, .30f, 3.70f, 2.55f, .88f, 2.90f, .20f, p.roof);
                // Standing runestone
                AcadStele(a, -1.55f, 0, -1.32f, p.stone, p.trim);
            }
            else if (tier == 2)
            {
                a.Box(0, 0, .20f, 5.80f, .26f, 3.80f, p.stone);
                Room(a, 0, .26f, .55f, 4.60f, 1.65f, 2.25f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .26f, -.575f, 4.60f, 1.65f, p.beam, p.trim);
                AcadTaper(a, 0, 1.85f, .55f, 5.25f, 2.95f, .62f, 4.20f, 1.65f, p.roof);
                AcadTaper(a, 0, 2.47f, .55f, 4.20f, 1.65f, .64f, 3.40f, .18f, Shade(p.roof, 8));
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Beam(P(s * 1.60f, 2.90f, .55f), P(s * 2.15f, 3.55f, .55f), .11f, .12f, p.trim);
                    AcadStele(a, s * 1.65f, 0, -1.45f, p.stone, p.trim);
                }
            }
            else
            {
                // Three-Tiered Stave Academy (三层叠檐圣木智慧大厅)
                a.Box(0, 0, .24f, 6.80f, .32f, 4.20f, p.stone);
                Steps(a, 0, -1.85f, .32f, 1.80f, .60f, a.simple ? 2 : 3);
                Room(a, 0, .32f, .52f, 5.40f, 1.48f, 2.65f, p.wall, p.beam);
                AcadDoorAndWindows(a, 0, .32f, -.805f, 5.40f, 1.48f, p.beam, p.trim);
                AcadTaper(a, 0, 1.76f, .52f, 6.00f, 3.25f, .58f, 4.20f, 2.15f, p.roof);
                Room(a, 0, 2.34f, .52f, 3.85f, .96f, 1.92f, p.beam, DarkWood);
                AcadTaper(a, 0, 3.26f, .52f, 4.45f, 2.42f, .68f, 2.40f, 1.25f, Shade(p.roof, 6));
                Room(a, 0, 3.94f, .52f, 1.85f, .72f, 1.05f, p.wall, p.beam);
                AcadTaper(a, 0, 4.64f, .52f, 2.25f, 1.45f, .72f, .16f, .16f, p.roof);
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Beam(P(s * 1.25f, 3.80f, .52f), P(s * 1.82f, 4.42f, .52f), .10f, .10f, p.trim);
                    AcadStandard(a, s * 2.25f, 0, -1.85f, 1.65f, p.beam, RedCloth, p.trim);
                }
            }
        }

        // ---------- 8. ISLAMIC / PERSIA (库塔布学塾 -> 四拱经学院 -> 智慧宫大书院) ----------

        static void BuildIslamicAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                a.Box(0, 0, .18f, 3.90f, .20f, 2.70f, p.stone);
                a.Box(0, .20f, .25f, 3.30f, 1.52f, 2.00f, p.wall);
                AcadParapet(a, 0, 1.72f, .25f, 3.30f, 2.00f, p.wall, p.wall, .22f);
                a.Box(0, 1.62f, -.76f, 3.36f, .14f, .05f, p.roof); // Turquoise tile band
                AcadDoorAndWindows(a, 0, .20f, -.75f, 3.30f, 1.52f, p.beam, p.roof);
                // Wind-catcher (风塔)
                a.Box(1.05f, 1.80f, .62f, .52f, .78f, .52f, p.wall);
                a.Box(1.05f, 2.58f, .62f, .60f, .10f, .60f, p.roof);
            }
            else if (tier == 2)
            {
                // Classic Four-Iwan Madrasa (四拱经学院 + 高拱门 Pishtaq + 碧玉穹顶)
                a.Box(0, 0, .20f, 6.00f, .28f, 4.00f, p.stone);
                a.Box(0, .28f, .75f, 4.80f, 1.72f, 2.10f, p.wall);
                AcadParapet(a, 0, 2.00f, .75f, 4.80f, 2.10f, p.wall, p.wall, .22f);
                // Tall Turquoise Pishtaq Portal (伊万高拱门)
                a.Box(0, .28f, -.52f, 1.95f, 2.48f, .55f, p.wall);
                a.Box(0, .38f, -.80f, 1.55f, 2.12f, .08f, p.roof);
                a.Box(0, .28f, -.85f, 1.05f, 1.62f, .09f, DarkWood);
                // Central turquoise dome
                a.Round(0, 2.12f, .88f, 1.05f, 1.05f, .34f, .96f, p.wall, 12);
                AcadCupola(a, 0, 2.46f, .88f, 1.00f, 1.00f, 1.10f, p.roof, p.trim, true);
                // Flanking courtyard student cells
                for (int s = -1; s <= 1; s += 2)
                {
                    a.Box(s * 2.28f, .28f, -.72f, 1.05f, 1.30f, 1.65f, p.wall);
                    AcadParapet(a, s * 2.28f, 1.58f, -.72f, 1.05f, 1.65f, p.wall, p.wall, .16f);
                }
            }
            else
            {
                // Grand House of Wisdom (智慧宫大书院: 双宣礼尖塔 + 碧玉大穹顶 + 中庭喷泉 + 观象穹龛)
                a.Box(0, 0, .24f, 7.10f, .34f, 4.35f, p.stone);
                Steps(a, 0, -1.94f, .34f, 2.10f, .60f, a.simple ? 2 : 4);
                a.Box(0, .34f, .78f, 5.60f, 1.90f, 2.20f, p.wall);
                AcadParapet(a, 0, 2.24f, .78f, 5.60f, 2.20f, p.wall, p.wall, .24f);
                // Grand central dome
                a.Round(0, 2.36f, .86f, 1.48f, 1.48f, .52f, .96f, p.wall, 14);
                AcadCupola(a, 0, 2.88f, .86f, 1.42f, 1.42f, 1.52f, p.roof, p.trim, true);
                // Monumental Pishtaq Iwan
                a.Box(0, .34f, -.54f, 2.25f, 2.85f, .62f, p.wall);
                a.Box(0, .44f, -.86f, 1.85f, 2.45f, .09f, p.roof);
                a.Box(0, .34f, -.92f, 1.25f, 1.85f, .10f, DarkWood);
                // Twin slender minarets (双宣礼尖塔) + symmetrical library wings
                for (int s = -1; s <= 1; s += 2)
                {
                    float mx = s * 2.95f;
                    a.Box(s * 2.42f, .34f, -.65f, 1.32f, 1.48f, 1.85f, p.wall);
                    AcadParapet(a, s * 2.42f, 1.82f, -.65f, 1.32f, 1.85f, p.wall, p.wall, .18f);
                    AcadCupola(a, s * 2.42f, 1.94f, -.65f, .52f, .52f, .62f, p.roof, p.trim, false);
                    // Minaret shaft + balcony + spire
                    a.Round(mx, .34f, .75f, .34f, .34f, 3.40f, .78f, p.wall, 10);
                    a.Round(mx, 3.05f, .75f, .44f, .44f, .18f, 1f, p.roof, 10);
                    AcadCupola(a, mx, 3.74f, .75f, .28f, .28f, .68f, p.roof, p.trim, true);
                }
                // Octagonal courtyard fountain (喷泉水池)
                a.Round(0, .34f, -1.35f, .56f, .56f, .20f, 1f, p.stone, 8);
                a.Round(0, .54f, -1.35f, .44f, .44f, .04f, 1f, p.roof, 8);
            }
        }

        // ---------- 9. EGYPT (书吏学堂 -> 生命之屋 -> 双碑神庙书库) ----------

        static void BuildEgyptAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                AcadTaper(a, 0, 0, .25f, 3.60f, 2.40f, 1.58f, 3.30f, 2.15f, p.wall);
                AcadParapet(a, 0, 1.58f, .25f, 3.30f, 2.15f, p.roof, p.wall, .16f);
                AcadColumns(a, 0, 0, -1.08f, 2.80f, 4, 1.32f, p.wall, p.trim, p.stone, true);
                a.Box(0, 1.30f, -.95f, 3.20f, .10f, .65f, Reed);
            }
            else if (tier == 2)
            {
                a.Box(0, 0, .20f, 5.80f, .26f, 3.85f, p.stone);
                AcadTaper(a, 0, .26f, .88f, 4.60f, 2.00f, 1.80f, 4.25f, 1.75f, p.wall);
                AcadParapet(a, 0, 2.06f, .88f, 4.25f, 1.75f, p.roof, p.wall, .18f);
                // Twin monumental battered Pylons (双塔门)
                for (int s = -1; s <= 1; s += 2)
                {
                    AcadTaper(a, s * 1.55f, .26f, -.95f, 1.90f, .85f, 2.35f, 1.55f, .58f, p.wall);
                    a.Box(s * 1.55f, 2.55f, -.95f, 1.68f, .14f, .68f, p.trim);
                }
                a.Box(0, 1.62f, -.95f, 1.50f, .28f, .55f, p.trim);
                AcadColumns(a, 0, .26f, -.12f, 3.40f, 4, 1.65f, p.wall, p.trim, p.stone, true);
            }
            else
            {
                // Grand Double-Pylon Temple Library + Paired Gilded Obelisks (双碑神庙书库)
                a.Box(0, 0, .24f, 7.00f, .34f, 4.35f, p.stone);
                Steps(a, 0, -1.94f, .34f, 2.00f, .60f, a.simple ? 2 : 3);
                AcadTaper(a, 0, .34f, .96f, 5.40f, 2.20f, 2.15f, 4.95f, 1.92f, p.wall);
                AcadParapet(a, 0, 2.49f, .96f, 4.95f, 1.92f, p.roof, p.wall, .22f);
                AcadColumns(a, 0, .34f, -.25f, 4.60f, 6, 1.95f, p.wall, p.trim, p.stone, true);
                a.Box(0, 2.26f, -.25f, 5.00f, .18f, .55f, p.roof);
                for (int s = -1; s <= 1; s += 2)
                {
                    // Monumental Pylons
                    AcadTaper(a, s * 1.85f, .34f, -1.12f, 2.15f, .92f, 2.85f, 1.72f, .62f, p.wall);
                    a.Box(s * 1.85f, 3.12f, -1.12f, 1.86f, .16f, .72f, p.trim);
                    // Paired Tall Gilded Obelisks (双座方尖碑)
                    float ox = s * 1.25f;
                    a.Box(ox, 0, -2.02f, .48f, .28f, .48f, p.stone);
                    AcadTaper(a, ox, .28f, -2.02f, .34f, .34f, 2.85f, .18f, .18f, p.wall);
                    AcadTaper(a, ox, 3.13f, -2.02f, .18f, .18f, .38f, 0, 0, Gold);
                }
            }
        }

        // ---------- 10. INDIA (森林精舍 -> 僧伽蓝书院 -> 那烂陀大寺学院) ----------

        static void BuildIndiaAcademy(Form a, AcademyPalette p, int tier)
        {
            void Chhatri(float x, float y, float z, float r)
            {
                for (int ix = -1; ix <= 1; ix += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                        a.Box(x + ix * r * .55f, y, z + iz * r * .55f, .08f, .42f, .08f, p.beam);
                a.Box(x, y + .40f, z, r * 1.55f, .08f, r * 1.55f, p.trim);
                AcadCupola(a, x, y + .48f, z, r * .78f, r * .78f, r * .82f, p.roof, p.trim, false);
            }

            if (tier == 1)
            {
                a.Box(0, 0, .18f, 4.00f, .26f, 2.70f, p.stone);
                a.Box(0, .26f, .35f, 3.25f, 1.48f, 1.85f, p.wall);
                AcadDoorAndWindows(a, 0, .26f, -.575f, 3.25f, 1.48f, p.beam, p.trim);
                AcadColumns(a, 0, .26f, -.92f, 3.00f, 4, 1.48f, p.wall, p.trim, p.stone, true);
                a.Box(0, 1.72f, .18f, 3.85f, .14f, 2.55f, p.beam);
                AcadTaper(a, 0, 1.86f, .25f, 3.55f, 2.25f, .52f, 2.30f, 1.35f, p.roof);
            }
            else if (tier == 2)
            {
                // Vihara Monastic College with Twin Chhatri Domes (僧伽蓝书院)
                a.Box(0, 0, .20f, 6.00f, .34f, 3.90f, p.stone);
                Steps(a, 0, -1.75f, .34f, 1.80f, .60f, a.simple ? 2 : 4);
                a.Box(0, .34f, .62f, 5.10f, 1.75f, 2.35f, p.wall);
                AcadDoorAndWindows(a, 0, .34f, -.555f, 5.10f, 1.75f, p.beam, p.trim);
                AcadColumns(a, 0, .34f, -1.02f, 4.80f, 6, 1.75f, p.wall, p.trim, p.stone, true);
                a.Box(0, 2.08f, .35f, 5.50f, .14f, 3.05f, p.beam);
                AcadTaper(a, 0, 2.22f, .55f, 5.15f, 2.55f, .38f, 3.90f, 1.85f, p.roof);
                for (int s = -1; s <= 1; s += 2)
                    Chhatri(s * 1.42f, 2.60f, .55f, .56f);
            }
            else
            {
                // Grand Nalanda Mahavihara with Stepped Shikhara Tower + 4 Chhatri Domes + Lotus Stupa!
                a.Box(0, 0, .24f, 7.10f, .38f, 4.35f, p.stone);
                Steps(a, 0, -1.94f, .38f, 2.20f, .65f, a.simple ? 3 : 4);
                a.Box(0, .38f, .62f, 5.90f, 1.85f, 2.65f, p.wall);
                AcadColumns(a, 0, .38f, -1.06f, 5.50f, 6, 1.85f, p.wall, p.trim, p.stone, true);
                a.Box(0, 2.20f, .40f, 6.25f, .16f, 3.25f, p.beam);
                // Towering stepped Shikhara spire (悉卡拉高塔)
                float sy = 2.36f;
                for (int step = 0; step < 5; step++)
                {
                    float w = 2.15f - step * .32f, d = 1.95f - step * .28f, h = .46f;
                    AcadTaper(a, 0, sy, .65f, w, d, h, w * .86f, d * .86f, (step & 1) == 0 ? p.roof : p.wall);
                    sy += h;
                }
                // Golden Amalaka finial
                a.Round(0, sy, .65f, .36f, .36f, .18f, .85f, p.trim, 10);
                a.Round(0, sy + .18f, .65f, .14f, .14f, .32f, .1f, Gold, 8);
                // Four corner Chhatri pavilions
                for (int ix = -1; ix <= 1; ix += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                        Chhatri(ix * 2.25f, 2.36f, .55f + iz * .88f, .48f);
                // Front Lotus Stupa
                a.Round(0, .38f, -1.55f, .46f, .46f, .18f, .9f, p.stone, 10);
                AcadCupola(a, 0, .56f, -1.55f, .36f, .36f, .58f, p.trim, Gold, false);
            }
        }

        // ---------- 11. STEPPE (穹庐帐塾 -> 汗廷大帐书院 -> 金顶万邦讲坛) ----------

        static void BuildSteppeAcademy(Form a, AcademyPalette p, int tier)
        {
            void Yurt(float x, float y, float z, float r, float h, uint trimCol)
            {
                int n = a.simple ? 8 : 14;
                a.Round(x, y, z, r, r, h * .65f, 1f, p.wall, n);
                a.Round(x, y + h * .34f, z, r * 1.02f, r * 1.02f, .07f, 1f, trimCol, n);
                a.Round(x, y + h * .64f, z, r * 1.04f, r * 1.04f, h * .55f, .26f, p.roof, n);
                a.Round(x, y + h * 1.18f, z, r * .28f, r * .28f, .12f, .88f, trimCol, n);
                a.Box(x, y, z - r + .02f, r * .46f, h * .54f, .12f, p.beam);
            }

            if (tier == 1)
            {
                a.Round(0, 0, .18f, 1.95f, 1.95f, .18f, .96f, p.stone, 12);
                Yurt(0, .18f, .18f, 1.55f, 1.65f, p.trim);
                AcadStandard(a, -1.65f, 0, -1.10f, 1.55f, p.beam, p.trim, Gold);
            }
            else if (tier == 2)
            {
                a.Round(0, 0, .20f, 3.15f, 2.35f, .24f, .97f, p.stone, 14);
                Yurt(0, .24f, .55f, 1.95f, 2.15f, p.trim);
                a.Round(0, 2.75f, .55f, .12f, .12f, .34f, .15f, Gold, 6);
                for (int s = -1; s <= 1; s += 2)
                {
                    Yurt(s * 2.15f, .24f, -.55f, 1.02f, 1.25f, p.beam);
                    AcadStandard(a, s * 1.45f, 0, -1.68f, 1.68f, p.beam, p.trim, Gold);
                }
            }
            else
            {
                // Grand Octagonal Khanate Pavilion + Twin Yurts + Golden Sulde Spire!
                a.Box(0, 0, .24f, 6.80f, .34f, 4.10f, p.stone);
                Steps(a, 0, -1.80f, .34f, 1.90f, .60f, a.simple ? 2 : 3);
                // Octagonal two-tier Mongol-Imperial Hall
                a.Round(0, .34f, .58f, 2.10f, 1.95f, 1.65f, 1f, p.wall, 8);
                a.Round(0, 1.98f, .58f, 2.35f, 2.20f, .68f, .62f, p.trim, 8);
                a.Round(0, 2.66f, .58f, 1.38f, 1.28f, .86f, 1f, p.trim, 8);
                a.Round(0, 3.52f, .58f, 1.65f, 1.55f, .82f, .12f, Gold, 8);
                a.Round(0, 4.34f, .58f, .16f, .16f, .46f, .1f, Gold, 8);
                for (int s = -1; s <= 1; s += 2)
                {
                    Yurt(s * 2.48f, .34f, -.58f, 1.05f, 1.28f, p.trim);
                    AcadStandard(a, s * 1.55f, 0, -1.90f, 1.85f, p.beam, RedCloth, Gold);
                }
            }
        }

        // ---------- 12. AZTEC (祭司学舍 -> 卡尔梅卡克院 -> 太阳观星大学院) ----------

        static void BuildAztecAcademy(Form a, AcademyPalette p, int tier)
        {
            if (tier == 1)
            {
                AcadTaper(a, 0, 0, .20f, 4.00f, 2.80f, .48f, 3.70f, 2.55f, p.stone);
                Steps(a, 0, -1.25f, .48f, 1.30f, .55f, a.simple ? 2 : 4);
                a.Box(0, .48f, .28f, 3.10f, 1.40f, 1.85f, p.wall);
                AcadDoorAndWindows(a, 0, .48f, -.645f, 3.10f, 1.40f, p.beam, p.trim);
                a.Box(0, 1.86f, .28f, 3.25f, .24f, 1.98f, p.trim);
                a.Box(0, 2.10f, .28f, 3.00f, .16f, 1.78f, p.wall);
            }
            else if (tier == 2)
            {
                // Calmecac 2-Tier Stepped Stone Pyramid College
                AcadTaper(a, 0, 0, .24f, 5.90f, 3.90f, .68f, 5.35f, 3.45f, p.stone);
                AcadTaper(a, 0, .68f, .36f, 4.95f, 3.10f, .68f, 4.45f, 2.75f, p.wall);
                Steps(a, 0, -1.72f, 1.36f, 1.65f, 1.05f, a.simple ? 4 : 7);
                a.Box(0, 1.36f, .52f, 3.60f, 1.32f, 1.85f, p.wall);
                AcadDoorAndWindows(a, 0, 1.36f, -.405f, 3.60f, 1.32f, p.beam, p.trim);
                a.Box(0, 2.68f, .52f, 3.80f, .26f, 1.98f, p.trim);
                a.Box(0, 2.94f, .52f, 3.20f, .32f, .38f, p.wall); // Roof comb (顶冠)
            }
            else
            {
                // Grand Teocalli & Caracol Observatory Academy (太阳观星大学院)
                AcadTaper(a, -.45f, 0, .26f, 5.40f, 4.10f, .68f, 4.85f, 3.65f, p.stone);
                AcadTaper(a, -.45f, .68f, .36f, 4.55f, 3.30f, .68f, 4.05f, 2.90f, p.wall);
                AcadTaper(a, -.45f, 1.36f, .46f, 3.70f, 2.55f, .66f, 3.25f, 2.22f, p.stone);
                Steps(a, -.45f, -1.82f, 2.02f, 1.55f, 1.25f, a.simple ? 5 : 9);
                // Twin crowned sanctuary chambers atop pyramid
                for (int s = -1; s <= 1; s += 2)
                {
                    float tx = -.45f + s * .82f;
                    a.Box(tx, 2.02f, .56f, 1.32f, 1.22f, 1.48f, p.wall);
                    a.Box(tx, 3.24f, .56f, 1.42f, .24f, 1.58f, p.trim);
                    a.Box(tx, 3.48f, .56f, 1.15f, .38f, .30f, s < 0 ? RedCloth : p.trim);
                }
                // Iconic Circular Caracol Astronomical Observatory Tower on east terrace!
                a.Box(2.45f, 0, -.30f, 1.95f, .78f, 2.20f, p.stone);
                a.Round(2.45f, .78f, -.30f, .86f, .86f, 1.35f, .96f, p.wall, 12);
                a.Round(2.45f, 2.13f, -.30f, .94f, .94f, .16f, 1f, p.trim, 12);
                a.Round(2.45f, 2.29f, -.30f, .62f, .62f, .82f, .82f, p.wall, 12);
                AcadCupola(a, 2.45f, 3.11f, -.30f, .54f, .54f, .46f, p.trim, Gold, false);
            }
        }

        // ---------- 13. AFRICAN / SANKORE (泥砖经舍 -> 桑科雷学院 -> 廷巴克图大书院) ----------

        static void BuildAfricanAcademy(Form a, AcademyPalette p, int tier)
        {
            void Torons(float x, float floorY, float frontZ, float w, float h, int rows, int cols)
            {
                if (a.simple) return;
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                    {
                        float tx = x - w * .38f + w * .76f * c / Mathf.Max(1, cols - 1);
                        float ty = floorY + h * (.30f + .55f * r / Mathf.Max(1, rows - 1));
                        a.Box(tx, ty, frontZ - .14f, .06f, .06f, .32f, p.beam);
                    }
            }

            if (tier == 1)
            {
                AcadTaper(a, 0, 0, .20f, 3.70f, 2.50f, 1.62f, 3.42f, 2.26f, p.wall);
                AcadParapet(a, 0, 1.62f, .20f, 3.42f, 2.26f, p.roof, p.wall, .20f);
                AcadDoorAndWindows(a, 0, 0, -1.00f, 3.30f, 1.48f, p.beam, p.trim);
                Torons(0, 0, -1.00f, 3.10f, 1.50f, 2, 4);
            }
            else if (tier == 2)
            {
                // Sankore Adobe College with Stepped Pyramid Minaret & Torons
                a.Box(0, 0, .20f, 5.80f, .22f, 3.85f, p.stone);
                AcadTaper(a, 0, .22f, .52f, 4.95f, 2.45f, 1.75f, 4.62f, 2.20f, p.wall);
                AcadParapet(a, 0, 1.97f, .52f, 4.62f, 2.20f, p.roof, p.wall, .24f);
                AcadDoorAndWindows(a, 0, .22f, -.68f, 4.50f, 1.65f, p.beam, p.trim);
                Torons(0, .22f, -.68f, 4.30f, 1.65f, 3, 5);
                // Central stepped adobe minaret
                AcadTaper(a, 0, 2.05f, .62f, 1.65f, 1.55f, 1.45f, .72f, .68f, p.wall);
                Torons(0, 2.15f, -.12f, 1.15f, 1.25f, 3, 3);
                a.Round(0, 3.50f, .62f, .16f, .16f, .32f, .2f, p.trim, 6);
            }
            else
            {
                // Grand Timbuktu Sankore University (廷巴克图大书院: 三座突木土坯高塔 + 柱廊中庭)
                a.Box(0, 0, .24f, 7.00f, .28f, 4.30f, p.stone);
                AcadTaper(a, 0, .28f, .62f, 5.95f, 2.65f, 1.92f, 5.55f, 2.38f, p.wall);
                AcadParapet(a, 0, 2.20f, .62f, 5.55f, 2.38f, p.roof, p.wall, .26f);
                AcadColumns(a, 0, .28f, -1.06f, 5.20f, 6, 1.65f, p.wall, p.beam, p.stone, false);
                a.Box(0, 1.90f, -.85f, 5.45f, .14f, .68f, p.beam);
                Torons(0, .28f, -.68f, 5.20f, 1.85f, 3, 7);
                // Grand central pyramidal earthen tower + two flanking towers
                AcadTaper(a, 0, 2.26f, .68f, 2.05f, 1.90f, 2.25f, .78f, .74f, p.wall);
                Torons(0, 2.40f, -.22f, 1.45f, 1.95f, 4, 4);
                a.Round(0, 4.51f, .68f, .22f, .22f, .38f, .2f, p.trim, 8);
                for (int s = -1; s <= 1; s += 2)
                {
                    AcadTaper(a, s * 2.42f, 2.26f, .68f, 1.15f, 1.15f, 1.38f, .54f, .54f, p.wall);
                    a.Round(s * 2.42f, 3.64f, .68f, .15f, .15f, .28f, .2f, p.trim, 6);
                }
            }
        }

        // ---------- 14. WOODLAND / OJIBWE (桦皮学堂 -> 图腾议事书舍 -> 联盟智慧圣堂) ----------

        static void BuildWoodlandAcademy(Form a, AcademyPalette p, int tier)
        {
            void Longhouse(float x, float y, float z, float w, float d, float h)
            {
                int segs = a.simple ? 6 : 10;
                float rx = w * .5f;
                Vector3 At(float t, float zz) => P(x + rx * Mathf.Cos(t), y + .15f + (h - .15f) * Mathf.Sin(t), zz);
                float front = z - d * .5f, back = z + d * .5f;
                for (int j = 0; j < segs; j++)
                {
                    float t = Mathf.PI * j / segs, nt = Mathf.PI * (j + 1) / segs;
                    Vector3 f = At(t, front), g = At(nt, front), rear = Vector3.forward * d;
                    a.Quad(f, g, g + rear, f + rear, P(Mathf.Cos((t + nt) * .5f), 1, 0), Shade(p.roof, (j % 3) * 4 - 4));
                    a.Tri(P(x, y + .15f, front), g, f, Vector3.back, p.wall);
                    a.Tri(P(x, y + .15f, back), f + rear, g + rear, Vector3.forward, p.wall);
                }
                a.Box(x, y, front - .04f, Mathf.Min(.76f, w * .28f), h * .55f, .09f, p.beam);
            }

            void Totem(float x, float y, float z, float h)
            {
                a.Round(x, y, z, .16f, .16f, h, .88f, p.beam, 8);
                a.Box(x, y + h * .76f, z - .05f, .86f, .14f, .12f, p.trim); // Carved wings
                a.Round(x, y + h, z, .18f, .18f, .24f, .3f, p.trim, 6);
            }

            if (tier == 1)
            {
                a.Box(0, 0, .15f, 3.60f, .14f, 2.90f, p.stone);
                Longhouse(0, .14f, .20f, 2.50f, 2.60f, 1.85f);
            }
            else if (tier == 2)
            {
                a.Box(0, 0, .20f, 5.60f, .18f, 3.90f, p.stone);
                Longhouse(0, .18f, .35f, 3.40f, 3.10f, 2.25f);
                for (int s = -1; s <= 1; s += 2)
                    Totem(s * 2.15f, .18f, -1.35f, 2.15f);
            }
            else
            {
                a.Box(0, 0, .24f, 6.80f, .24f, 4.30f, p.stone);
                Longhouse(0, .24f, .45f, 3.85f, 3.35f, 2.65f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Longhouse(s * 2.48f, .24f, -.25f, 1.45f, 2.05f, 1.55f);
                    Totem(s * 1.45f, .24f, -1.78f, 2.85f);
                }
            }
        }

        // ---------- Dedicated Scholar Travel Transport 3D Meshes (Facing +Z) ----------

        static void BuildScholarTransport(Form a, AW3TravelTransportMode mode)
        {
            switch (mode)
            {
                case AW3TravelTransportMode.Carriage:
                    // Scholar Canopy Carriage (轺车书舆): spoked wheels + lacquered canopy + scroll chest + banner + scholar!
                    Wheel(a, -.64f, -.22f);
                    Wheel(a, .64f, -.22f);
                    a.Beam(P(-.68f, .46f, -.22f), P(.68f, .46f, -.22f), .10f, .10f, DarkWood);
                    a.Box(0, .49f, -.22f, 1.12f, .14f, 1.68f, Lacquer);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        a.Beam(P(s * .45f, .48f, -1.06f), P(s * .24f, .58f, 1.38f), .07f, .08f, Timber);
                        for (int end = -1; end <= 1; end += 2)
                            a.Box(s * .50f, .62f, -.22f + end * .66f, .075f, 1.06f, .075f, Lacquer);
                    }
                    // Jade-and-gold scholar canopy roof (书舆华盖)
                    AcadTaper(a, 0, 1.66f, -.22f, 1.48f, 1.92f, .38f, .92f, 1.25f, Jade);
                    a.Box(0, 2.02f, -.22f, .98f, .07f, 1.30f, Gold);
                    // Scroll chest inside carriage
                    a.Box(0, .63f, -.48f, .76f, .38f, .64f, Timber);
                    for (int k = -1; k <= 1; k++)
                        a.Round(k * .18f, 1.01f, -.48f, .055f, .28f, .06f, 1f, Linen, 6);
                    // Academy pennant at rear
                    a.Box(.52f, .62f, -.98f, .05f, 1.65f, .05f, Timber);
                    Banner(a, .52f, 2.18f, -1.02f, .26f, .55f, Gold);
                    Traveller(a, 0, 1.32f, 1.00f, Indigo, false, 1, false);
                    break;

                case AW3TravelTransportMode.CamelCaravan:
                    // Scholar Pack Camel Caravan (驼队书旅)
                    // Stylized camel carrying scroll panniers
                    a.Box(0, .82f, -.25f, .54f, .52f, 1.22f, Thatch);
                    a.Round(0, 1.32f, -.25f, .24f, .30f, .26f, .45f, Shade(Thatch, -10), 8); // Hump
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            a.Box(sx * .20f, 0, -.25f + sz * .44f, .11f, .86f, .11f, Shade(Thatch, -14));
                    a.Beam(P(0, 1.15f, .32f), P(0, 1.68f, .68f), .18f, .18f, Thatch); // Neck
                    a.Box(0, 1.62f, .78f, .22f, .20f, .36f, Shade(Thatch, -8)); // Head
                    // Turquoise scroll saddlebags
                    for (int s = -1; s <= 1; s += 2)
                        a.Box(s * .38f, .92f, -.25f, .24f, .36f, .68f, Jade);
                    Traveller(a, .04f, 1.28f, .98f, Linen, false, 1, false);
                    Traveller(a, -.38f, -.96f, .94f, Indigo, false, -1, true);
                    break;

                case AW3TravelTransportMode.RiverBoat:
                    // River Scholar Boat (舟楫航渡): sleek single-sail wooden river canopy skiff
                    AcadTaper(a, 0, .05f, 0, .74f, 1.85f, .42f, .96f, 2.28f, Timber);
                    a.Box(0, .44f, -.22f, .70f, .52f, .92f, Lacquer);
                    AcadTaper(a, 0, .96f, -.22f, .80f, 1.00f, .20f, .50f, .76f, Jade);
                    a.Box(0, .46f, .48f, .08f, 1.85f, .08f, DarkWood);
                    a.Box(0, .92f, .52f, 1.12f, 1.18f, .05f, Linen);
                    a.Box(0, 1.48f, .55f, 1.14f, .10f, .05f, Gold);
                    a.Round(0, .48f, .84f, .14f, .12f, .46f, .72f, Indigo, 8);
                    a.Round(0, .94f, .84f, .095f, .095f, .15f, 1f, Skin, 8);
                    a.Box(0, 1.08f, .84f, .16f, .10f, .16f, DarkWood);
                    break;

                case AW3TravelTransportMode.OceanShip:
                    // Grand Ocean Academy Junk / Galleon (航海商船): broad deep hull + raised poop deck + twin masts & pennant!
                    AcadTaper(a, 0, .06f, 0, 1.02f, 2.38f, .58f, 1.38f, 3.05f, Timber);
                    a.Box(0, .62f, -.82f, 1.16f, .58f, 1.10f, Lacquer); // Raised stern quarterdeck cabin
                    AcadTaper(a, 0, 1.20f, -.82f, 1.24f, 1.18f, .24f, .86f, .90f, Jade);
                    // Main mast + large ribbed sail + golden pennant
                    a.Box(0, .62f, .12f, .10f, 2.75f, .10f, DarkWood);
                    a.Box(0, 1.18f, .16f, 1.68f, 1.65f, .055f, Linen);
                    a.Box(0, 1.92f, .19f, 1.70f, .14f, .05f, Gold);
                    Banner(a, .22f, 3.30f, .12f, .32f, .52f, RedCloth);
                    // Foremast + secondary sail
                    a.Box(0, .62f, 1.02f, .08f, 2.05f, .08f, DarkWood);
                    a.Box(0, 1.06f, 1.06f, 1.18f, 1.18f, .05f, Shade(Linen, -8));
                    a.Box(0, 1.60f, 1.09f, 1.20f, .10f, .05f, Gold);
                    // Standing master scholar on foredeck
                    a.Round(-.24f, .64f, .62f, .14f, .12f, .46f, .72f, Indigo, 8);
                    a.Round(-.24f, 1.10f, .62f, .095f, .095f, .15f, 1f, Skin, 8);
                    a.Box(-.24f, 1.24f, .62f, .16f, .10f, .16f, DarkWood);
                    break;

                case AW3TravelTransportMode.SteppeHorse:
                    // Steppe Scholar Pack-Horse & Mounted Retinue (骏马毡车)
                    a.Box(0, .74f, .05f, .46f, .44f, 1.12f, Timber);
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            a.Box(sx * .17f, 0, .05f + sz * .40f, .095f, .78f, .095f, DarkWood);
                    a.Beam(P(0, 1.05f, .55f), P(0, 1.48f, .82f), .16f, .16f, Timber);
                    a.Box(0, 1.42f, .90f, .18f, .18f, .34f, DarkWood);
                    a.Box(0, 1.14f, .02f, .48f, .16f, .52f, RedCloth); // Felt saddlecloth
                    for (int s = -1; s <= 1; s += 2)
                        a.Box(s * .32f, .84f, .02f, .18f, .30f, .52f, Linen); // Scroll saddlebags
                    a.Box(.28f, .85f, -.38f, .05f, 1.65f, .05f, LightWood);
                    Banner(a, .28f, 2.40f, -.41f, .28f, .56f, RedCloth);
                    Traveller(a, .48f, .88f, .98f, Indigo, false, 1, false);
                    Traveller(a, -.42f, -.72f, .92f, RedCloth, true, -1, true);
                    break;

                default:
                    // Foot Scholar Retinue (徒步负笈: 博带先生 + 负笈书童 + 学幡)
                    Traveller(a, .06f, .72f, 1.04f, Indigo, false, 1, false);
                    // Tall scholar cap & handheld scroll
                    a.Box(.06f, 1.12f, .72f, .14f, .14f, .16f, DarkWood);
                    a.Box(.25f, .62f, .88f, .06f, .26f, .06f, Linen);
                    // Disciple carrying wooden bamboo-scroll book-box (负笈书箱)
                    Traveller(a, -.36f, -.25f, .92f, Jade, true, -1, false);
                    a.Box(-.36f, .46f, -.48f, .34f, .44f, .24f, LightWood);
                    a.Box(-.36f, .90f, -.48f, .38f, .07f, .28f, Timber);
                    // Rear banner bearer
                    Traveller(a, .38f, -.65f, .94f, RedCloth, true, 1, false);
                    a.Box(.56f, .35f, -.60f, .05f, 1.65f, .05f, Timber);
                    Banner(a, .56f, 1.92f, -.63f, .26f, .54f, Gold);
                    break;
            }
        }
    }
}
