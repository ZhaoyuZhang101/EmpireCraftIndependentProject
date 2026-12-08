using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Civilization-specific exterior fortification structures (文明特色城防结构):
    ///   - Huaxia / Shanhai / Manzhou: Wengcheng barbican courtyard + outer arrow tower + water moat + stone arch bridge + Mamian bastions (瓮城·护城河·马面)
    ///   - Japan: Water moat (水堀) + steeply battered Ishigaki fan-slope stone glacis + Masugata outer gate courtyard + timber bridge (水堀·扇坡石垣·升形虎口)
    ///   - Frankish / Western / Emperor / Aosong: Deep castle moat + timber drawbridge with iron chains + twin cylindrical drum towers + half-round mural towers (护城河·吊桥·双圆塔)
    ///   - Roma: Double legionary fossa ditches + angled pila muralia stakes + twin D-shaped castra gate bastions & triumphal outer arch (罗马双壕·拒马桩·凯旋堡门)
    ///   - Arab / Persepolis / India / Kosher / Swahili: Sloped stone talus glacis + dry moat + twin octagonal/sandstone barbican towers with tilework/chhatris (干壕斜坡·曲折瓮门)
    ///   - Egypt / Aztec: Monumental battered twin pylon towers + ceremonial braziers + stone-banked canal moat & causeway (塔门巨堡·运河水壕)
    ///   - Youmu / WinterCamp / Viking / Germanic / Slavonic / Bantu / Zulu / Ojibwe: Earthen rampart ditch + bristling crossed abatis stakes + twin timber gate watchtowers (鹿砦拒马·环寨土壕·木塔)
    ///   - China / Corporate: Armored sloped bastion glacis + concrete dragon's-teeth anti-charge pyramids + fortified outer security wings (棱堡防线·防冲锥)
    ///   - ElfFancy: Moon-stone water moat + twin slender ivory spire-towers + arched marble bridge (月石护水壕·尖塔门楼)
    ///   - Xizang: Steeply battered white-and-ochre Dzong fortress talus + flanking monastery guard bastions (宗堡峭基·碉楼角台)
    ///
    /// Geometric invariants preserved on EVERY civilization:
    ///   1) All curtain additions stay strictly outside z &lt;= -0.35 (never encroaching on inner wall walkway or stairs).
    ///   2) All gate additions keep the mounted clearance box |x| &lt;= 1.46, y in [0.01, 2.55] 100% open across all Z.
    ///   3) Coastal seawall sections automatically suppress land-side moats/ditches, and harbor piers suppress moat bridges.
    /// </summary>
    public static partial class TownArchitecture
    {
        internal enum CivFortDoctrine : byte
        {
            HuaxiaWengchengMoat = 0,
            JapanIshigakiMoat = 1,
            EuroMoatDrawbridge = 2,
            RomaFossaPila = 3,
            NearEastGlacisBarbican = 4,
            MonumentalPylonCanal = 5,
            SteppeAbatisDitch = 6,
            BastionModern = 7,
            ElfMoonMoat = 8,
            TibetDzongTalus = 9
        }

        const uint MoatWaterDeep = 0x26596e;
        const uint MoatWaterBright = 0x3b788e;
        const uint MoatFoam = 0x7cb0bd;
        const uint CanalWater = 0x2c6e78;
        const uint ElfWater = 0x3f88a8;
        const uint DitchEarth = 0x4b3c2d;
        const uint DitchBerm = 0x756046;
        const uint StakeWood = 0x6b4d32;
        const uint StakeTip = 0xcbb086;
        const uint ChainIron = 0x34383d;

        static CivFortDoctrine DoctrineOf(CultureStyle style) => style switch
        {
            CultureStyle.Huaxia or CultureStyle.Shanhai or CultureStyle.Manzhou => CivFortDoctrine.HuaxiaWengchengMoat,
            CultureStyle.Japan => CivFortDoctrine.JapanIshigakiMoat,
            CultureStyle.Frankish or CultureStyle.Western or CultureStyle.Emperor or CultureStyle.Aosong => CivFortDoctrine.EuroMoatDrawbridge,
            CultureStyle.Roma => CivFortDoctrine.RomaFossaPila,
            CultureStyle.Arab or CultureStyle.Persepolis or CultureStyle.India or CultureStyle.Kosher or CultureStyle.Swahili => CivFortDoctrine.NearEastGlacisBarbican,
            CultureStyle.Egypt or CultureStyle.Aztec => CivFortDoctrine.MonumentalPylonCanal,
            CultureStyle.China or CultureStyle.Corporate => CivFortDoctrine.BastionModern,
            CultureStyle.ElfFancy => CivFortDoctrine.ElfMoonMoat,
            CultureStyle.Xizang => CivFortDoctrine.TibetDzongTalus,
            _ => CivFortDoctrine.SteppeAbatisDitch
        };

        internal static string CivFortFeatureName(string family) => DoctrineOf(StyleOf(family)) switch
        {
            CivFortDoctrine.HuaxiaWengchengMoat => "瓮城 · 护城河 · 马面",
            CivFortDoctrine.JapanIshigakiMoat => "水堀 · 扇坡石垣 · 升形虎口",
            CivFortDoctrine.EuroMoatDrawbridge => "护城河 · 吊桥 · 双圆塔",
            CivFortDoctrine.RomaFossaPila => "罗马双壕 · 拒马桩 · 凯旋堡门",
            CivFortDoctrine.NearEastGlacisBarbican => "干壕斜坡 · 双塔瓮门",
            CivFortDoctrine.MonumentalPylonCanal => "巨石塔门 · 运河护壕",
            CivFortDoctrine.BastionModern => "星形棱堡 · 防冲锥阵",
            CivFortDoctrine.ElfMoonMoat => "月石护水壕 · 尖塔门楼",
            CivFortDoctrine.TibetDzongTalus => "宗堡峭基 · 碉楼敌台",
            _ => "环寨土壕 · 鹿砦拒马 · 木塔"
        };

        internal static float CivFortDefenseBonus(string family) => DoctrineOf(StyleOf(family)) switch
        {
            CivFortDoctrine.HuaxiaWengchengMoat => 0.25f,
            CivFortDoctrine.EuroMoatDrawbridge => 0.25f,
            CivFortDoctrine.JapanIshigakiMoat => 0.22f,
            CivFortDoctrine.RomaFossaPila => 0.22f,
            CivFortDoctrine.NearEastGlacisBarbican => 0.20f,
            CivFortDoctrine.MonumentalPylonCanal => 0.20f,
            CivFortDoctrine.BastionModern => 0.24f,
            CivFortDoctrine.ElfMoonMoat => 0.22f,
            CivFortDoctrine.TibetDzongTalus => 0.20f,
            _ => 0.15f
        };

        internal static bool CivHasWaterMoat(string family) => DoctrineOf(StyleOf(family)) is
            CivFortDoctrine.HuaxiaWengchengMoat or CivFortDoctrine.JapanIshigakiMoat or
            CivFortDoctrine.EuroMoatDrawbridge or CivFortDoctrine.MonumentalPylonCanal or
            CivFortDoctrine.ElfMoonMoat;

        /// <summary>
        /// Adds civilization-specific exterior defenses along a curtain section (strictly at z &lt;= -0.35).
        /// Wing = -2 (far left corner), -1 (left of gate), +1 (right of gate), +2 (far right corner).
        /// </summary>
        static void AddCivCurtainDefenses(
            Form a, Pigments p, CultureStyle style, float length, int tierOrEra,
            float wallHeight, float skinZ, int wing, bool village, bool seawall, bool isExpansion)
        {
            if (village || seawall) return;
            var doc = DoctrineOf(style);

            // Era 1 is a 90° rectangle so outer wings extend 3.25m to miter cleanly at square corners.
            // Era 2/3 expansion rings are organic curved polygons: use a tight 0.56m miter extension so angled
            // moat segments meet smoothly without shooting overlapping blue spears out past the corners!
            float extL = !isExpansion ? (wing == -2 ? 3.25f : 0.12f) : 0.56f;
            float extR = !isExpansion ? (wing == 2 ? 3.25f : 0.12f) : 0.56f;
            float spanX = (-extL + extR) * 0.5f;
            float spanLen = length + extL + extR;

            switch (doc)
            {
                case CivFortDoctrine.HuaxiaWengchengMoat:
                {
                    // Stone-lined Water Moat (护城河) from Tier 1+ (broader & richer at Tier 2–3 / Era 2–3)
                    float moatZ = -2.25f;
                    float moatW = tierOrEra >= 2 ? 1.85f : 1.38f;
                    BuildWaterMoatChannel(a, spanX, spanLen, moatZ, moatW, p.baseStone, MoatWaterDeep, MoatWaterBright, MoatFoam);
                    // Protruding rectangular Mamian flanking bastion (马面敌台) on Tier 2+ outer curtains (strictly outside z <= -0.40!)
                    if (tierOrEra >= 2 && !isExpansion && length >= 4.2f && Mathf.Abs(wing) == 2)
                    {
                        float mx = wing < 0 ? -length * 0.26f : length * 0.26f;
                        float mw = 1.42f, md = 0.78f, mz = skinZ - 0.62f;
                        Taper(a, mx, -0.14f, mz, mw + 0.16f, md + 0.12f, wallHeight + 0.14f, mw, md, Shade(p.wall, -6));
                        a.Box(mx, -0.12f, mz, mw + 0.22f, 0.56f, md + 0.16f, p.baseStone);
                        a.Box(mx, wallHeight - 0.02f, mz, mw + 0.10f, 0.14f, md + 0.08f, p.baseStone);
                        Crown(a, style, p, mx, wallHeight + 0.12f, mw * 0.78f, tierOrEra, mz - md * 0.36f);
                    }
                    break;
                }

                case CivFortDoctrine.JapanIshigakiMoat:
                {
                    // Steeply battered stone fan-curve glacis (扇坡石垣 Ishigaki) rising out of a broad Water Moat (水堀)
                    uint granite = BlendHex(p.baseStone, 0x62676c, 0.55f);
                    Taper(a, 0, -0.16f, skinZ - 0.34f, length + 0.04f, 0.92f, wallHeight * 0.62f, length, 0.24f, granite);
                    a.Box(0, -0.16f, skinZ - 0.42f, length + 0.06f, 0.28f, 0.96f, Shade(granite, -18));
                    float moatW = tierOrEra >= 2 ? 2.05f : 1.55f;
                    BuildWaterMoatChannel(a, spanX, spanLen, -2.35f, moatW, granite, 0x225166, 0x346f85, MoatFoam);
                    break;
                }

                case CivFortDoctrine.EuroMoatDrawbridge:
                {
                    // Deep Castle Water Moat + projecting half-round mural turret (半圆附壁敌楼)
                    float moatW = tierOrEra >= 2 ? 1.95f : 1.45f;
                    BuildWaterMoatChannel(a, spanX, spanLen, -2.30f, moatW, p.baseStone, 0x204d66, 0x306a88, MoatFoam);
                    if (tierOrEra >= 2 && !isExpansion && length >= 4.0f && Mathf.Abs(wing) == 2)
                    {
                        float tx = wing < 0 ? -length * 0.26f : length * 0.26f;
                        float tz = skinZ - 0.86f;
                        a.Round(tx, -0.14f, tz, 0.62f, 0.60f, wallHeight + 0.42f, 0.92f, p.wall, a.simple ? 6 : 10);
                        a.Round(tx, -0.14f, tz, 0.68f, 0.66f, 0.55f, 0.96f, p.baseStone, a.simple ? 6 : 10);
                        a.Round(tx, wallHeight + 0.24f, tz, 0.66f, 0.64f, 0.16f, 1.0f, p.baseStone, a.simple ? 6 : 10);
                        a.Round(tx, wallHeight + 0.40f, tz, 0.70f, 0.68f, 0.88f, 0.05f, p.roof, a.simple ? 6 : 10);
                    }
                    break;
                }

                case CivFortDoctrine.RomaFossaPila:
                {
                    // Roman Double V-Ditch (Fossa) + angled sharpened Legionary Stakes (Pila Muralia / 拒马桩)
                    BuildDryDitch(a, spanX, spanLen, -1.85f, 1.15f, DitchEarth, DitchBerm);
                    if (tierOrEra >= 2)
                        BuildDryDitch(a, spanX, spanLen, -3.25f, 1.00f, DitchEarth, DitchBerm);
                    BuildAbatisRow(a, length, -1.12f, tierOrEra >= 2 ? 0.58f : 0.78f, 0.72f, p.beam, StakeTip);
                    break;
                }

                case CivFortDoctrine.NearEastGlacisBarbican:
                {
                    // Monumental battered desert-stone Talus / Glacis (斜坡防冲基座) + carved stone Dry Moat (干壕)
                    Taper(a, 0, -0.14f, skinZ - 0.34f, length + 0.04f, 0.88f, wallHeight * 0.54f, length, 0.22f, p.baseStone);
                    if (tierOrEra >= 2 && !a.simple)
                        a.Box(0, wallHeight * 0.52f, skinZ - 0.28f, length, 0.09f, 0.28f, p.trim);
                    BuildDryDitch(a, spanX, spanLen, -2.25f, tierOrEra >= 2 ? 1.75f : 1.30f, Shade(p.baseStone, -34), p.baseStone);
                    break;
                }

                case CivFortDoctrine.MonumentalPylonCanal:
                {
                    // Stepped battered sandstone plinth + Stone-Banked Canal Moat (运河水壕)
                    Taper(a, 0, -0.14f, skinZ - 0.28f, length, 0.74f, wallHeight * 0.45f, length, 0.26f, p.baseStone);
                    BuildWaterMoatChannel(a, spanX, spanLen, -2.25f, tierOrEra >= 2 ? 1.85f : 1.40f, p.wall, CanalWater, 0x418d96, MoatFoam);
                    break;
                }

                case CivFortDoctrine.BastionModern:
                {
                    // Sloped concrete armored glacis + Dragon's-Teeth anti-charge concrete pyramids (防冲锥)
                    uint concrete = BlendHex(p.baseStone, 0x8f959a, 0.65f);
                    Taper(a, 0, -0.14f, skinZ - 0.38f, length, 0.95f, wallHeight * 0.52f, length, 0.24f, concrete);
                    int teeth = Mathf.Max(2, Mathf.RoundToInt(length / (a.simple ? 1.35f : 0.92f)));
                    for (int i = 0; i < teeth; i++)
                    {
                        float tx = -length * 0.44f + length * 0.88f * (i + 0.5f) / teeth;
                        float tz = (i & 1) == 0 ? -1.45f : -2.10f;
                        Taper(a, tx, -0.06f, tz, 0.56f, 0.56f, 0.62f, 0.14f, 0.14f, concrete);
                    }
                    break;
                }

                case CivFortDoctrine.ElfMoonMoat:
                {
                    // Gleaming ivory-rimmed Moon-Stone Water Moat (月石环水壕)
                    BuildWaterMoatChannel(a, spanX, spanLen, -2.20f, tierOrEra >= 2 ? 1.80f : 1.35f, 0xe8e4d8, ElfWater, 0x62b4cf, 0xc2edf7);
                    break;
                }

                case CivFortDoctrine.TibetDzongTalus:
                {
                    // Steeply battered whitewashed Dzong fortress slope with red ochre band
                    Taper(a, 0, -0.14f, skinZ - 0.36f, length, 0.96f, wallHeight * 0.65f, length, 0.24f, p.wall);
                    a.Box(0, wallHeight * 0.62f, skinZ - 0.22f, length, 0.18f, 0.36f, p.trim);
                    BuildDryDitch(a, spanX, spanLen, -2.25f, 1.35f, DitchEarth, p.baseStone);
                    break;
                }

                default:
                {
                    // Steppe / Viking / Germanic / Slavonic / African / Woodland: Earthen Rampart Ditch + Crossed Abatis Stakes (土壕鹿砦)
                    BuildDryDitch(a, spanX, spanLen, -2.10f, tierOrEra >= 2 ? 1.55f : 1.18f, DitchEarth, DitchBerm);
                    BuildAbatisRow(a, length, -1.16f, tierOrEra >= 2 ? 0.64f : 0.85f, 0.80f, StakeWood, StakeTip);
                    break;
                }
            }
        }

        /// <summary>
        /// Adds civilization-specific exterior gatehouse defenses (瓮城 / 升形虎口 / 吊桥双圆塔 / 凯旋堡门 / 塔门 / 护城河桥).
        /// Strictly preserves the mounted clearance corridor |x| &lt;= 1.46, y in [0.01, 2.55] across all Z!
        /// </summary>
        static void AddCivGateDefenses(
            Form a, Pigments p, CultureStyle style, int tierOrEra, float gateSpring,
            bool village, bool seawall, bool harborPier)
        {
            if (village || harborPier) return;
            var doc = DoctrineOf(style);
            float h = Mathf.Max(2.50f, gateSpring - 0.12f);

            switch (doc)
            {
                case CivFortDoctrine.HuaxiaWengchengMoat:
                {
                    // ICONIC CHINESE WENGCHENG BARBICAN (瓮城 + 外箭楼 + 护城河青石拱桥)!
                    // On Tier 1 inner wall: Stone bridge over moat + flanking stone gate cheek-walls.
                    // On Tier 2–3 & Era 2–3: Full U-shaped Wengcheng barbican courtyard + outer Arrow Tower + Stone Bridge over Moat!
                    if (tierOrEra >= 2 && !seawall)
                    {
                        const float wingX = 2.16f, frontZ = -3.32f, pierIn = 1.54f, pierOut = 2.40f;
                        float pierMid = (pierIn + pierOut) * 0.5f, pierW = pierOut - pierIn;
                        float barbH = h * 0.90f;

                        // Flanking U-shaped Wengcheng curtain wings (x = +-2.16, z = -0.35..-3.32) flush with gatehouse piers!
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            float x = sign * wingX;
                            Taper(a, x, -0.14f, -1.84f, 0.52f, 3.00f, barbH + 0.14f, 0.40f, 2.94f, Shade(p.wall, -6));
                            a.Box(x, -0.12f, -1.84f, 0.58f, 0.54f, 3.06f, p.baseStone);
                            a.Box(x, barbH - 0.08f, -1.84f, 0.48f, 0.14f, 3.02f, p.baseStone);
                            // Wing battlements facing outward
                            for (int b = 0; b < 3; b++)
                                a.Box(x + sign * 0.13f, barbH + 0.06f, -0.85f - b * 0.95f, 0.22f, 0.34f, 0.62f, p.wall);

                            // Front outer barbican piers (x = +-1.97, z = -3.32) leaving |x| <= 1.54 100% OPEN!
                            float px = sign * pierMid;
                            Taper(a, px, -0.14f, frontZ, pierW + 0.14f, 0.78f, barbH + 0.22f, pierW, 0.66f, p.wall);
                            a.Box(px, -0.12f, frontZ, pierW + 0.20f, 0.56f, 0.84f, p.baseStone);
                            a.Box(px, barbH - 0.06f, frontZ, pierW + 0.18f, 0.16f, 0.80f, p.trim);
                        }

                        // Outer Wengcheng lintel beam & Arrow-Tower pavilion (瓮城箭楼) cleanly above y = gateSpring!
                        float lintelY = Mathf.Max(gateSpring, 2.66f);
                        a.Box(0, lintelY, frontZ, pierOut * 2f + 0.18f, 0.32f, 0.78f, p.wall);
                        a.Box(0, lintelY + 0.28f, frontZ, pierOut * 2f + 0.34f, 0.18f, 1.02f, p.beam);

                        float aw = 3.55f, ad = 1.06f, ah = 0.78f;
                        var arrowBay = new Bay(TownBuildingKind.Watchtower, 0, lintelY + 0.44f, frontZ, aw, ad, ah);
                        if (style == CultureStyle.Huaxia)
                        {
                            Shell(a, arrowBay, p, true);
                            Roof(a, new RoofShape(0, frontZ, aw * 0.58f + 0.10f, ad * 0.62f + 0.12f, arrowBay.Top, 0.50f, 0.76f, 0.14f), Slate, StoneCap);
                        }
                        else
                        {
                            Pavilion(a, style, p, arrowBay);
                        }

                        // Outer Moat bending seamlessly around the Wengcheng + Carved Stone Arch Bridge (护城河青石桥)
                        // Continuous water L-bends on both flanks (banks ONLY on outer/inner stone walls, never cutting across water!)
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            float fx = sign * 3.04f;
                            // Flanking water channel bridging curtain moat (z = -1.32..-3.18) smoothly down to outer barbican moat (z = -3.64..-5.32)
                            a.Box(fx, 0.00f, -3.28f, 1.56f, 0.082f, 3.85f, MoatWaterDeep);
                            a.Box(fx, 0.082f, -3.28f, 0.94f, 0.016f, 3.65f, MoatWaterBright);
                            // Outer side bank curb along the far flank of the moat elbow
                            a.Box(fx + sign * 0.90f, -0.04f, -4.18f, 0.28f, 0.26f, 2.35f, Shade(p.baseStone, -12));
                            // Inner stone revetment hugging the Wengcheng outer corner
                            a.Box(sign * 2.26f, -0.04f, -3.62f, 0.30f, 0.26f, 0.54f, p.baseStone);
                        }
                        // Outer front moat across the front of the Wengcheng (terminated cleanly at stone bridge abutments |x| >= 1.52!)
                        BuildWaterMoatChannel(a, 0f, 7.40f, -4.48f, 1.68f, p.baseStone, MoatWaterDeep, MoatWaterBright, MoatFoam, bridgeGapHalf: 1.52f);
                        BuildStoneMoatBridge(a, -3.50f, -5.44f, 1.60f, p.baseStone, StoneCap, p.trim);
                    }
                    else if (!seawall)
                    {
                        // Tier 1: Clean stone bridge over the moat right outside the gate
                        BuildWaterMoatChannel(a, 0f, TownFortifications.GateHalf * 2f + 0.28f, -2.25f, 1.38f, p.baseStone, MoatWaterDeep, MoatWaterBright, MoatFoam, bridgeGapHalf: 1.50f);
                        BuildStoneMoatBridge(a, -1.45f, -3.05f, 1.58f, p.baseStone, StoneCap, p.trim);
                    }
                    break;
                }

                case CivFortDoctrine.JapanIshigakiMoat:
                {
                    // Masugata Outer Courtyard (升形虎口) + Timber Taiko Bridge over Water Moat (水堀木桥)
                    uint granite = BlendHex(p.baseStone, 0x62676c, 0.55f);
                    if (!seawall)
                    {
                        float moatW = tierOrEra >= 2 ? 2.05f : 1.55f;
                        BuildWaterMoatChannel(a, 0f, TownFortifications.GateHalf * 2f + 0.30f, -2.35f, moatW, granite, 0x225166, 0x346f85, MoatFoam, bridgeGapHalf: 1.50f);
                        BuildTimberBridge(a, -1.25f, -3.45f, 1.58f, p.beam, p.trim);
                    }
                    if (tierOrEra >= 2)
                    {
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            float x = sign * 2.28f;
                            // Steep Ishigaki battered gate bastion + white shikkui corner yagura turret (角橹)
                            Taper(a, x, -0.14f, -0.78f, 1.38f, 1.48f, h * 0.65f, 1.05f, 1.14f, granite);
                            a.Box(x, h * 0.64f - 0.14f, -0.78f, 1.02f, h * 0.42f, 1.08f, p.wall);
                            Roof(a, new RoofShape(x, -0.78f, 0.72f, 0.76f, h * 1.06f - 0.14f, 0.42f, 0.72f, 0.10f), p.roof, p.baseStone);
                        }
                    }
                    break;
                }

                case CivFortDoctrine.EuroMoatDrawbridge:
                {
                    // Iconic Medieval Castle: Twin Cylindrical Drum Towers (双圆堡塔) + Timber Drawbridge & Iron Chains (护城河吊桥)
                    if (!seawall)
                    {
                        float moatW = tierOrEra >= 2 ? 1.95f : 1.45f;
                        BuildWaterMoatChannel(a, 0f, TownFortifications.GateHalf * 2f + 0.30f, -2.30f, moatW, p.baseStone, 0x204d66, 0x306a88, MoatFoam, bridgeGapHalf: 1.50f);
                        BuildDrawbridge(a, -1.22f, -3.38f, 1.58f, gateSpring + 0.15f, p.beam, ChainIron);
                    }
                    float rad = tierOrEra >= 2 ? 0.86f : 0.72f;
                    float th = h + (tierOrEra >= 2 ? 0.95f : 0.48f);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * (1.56f + rad); // inner edge strictly >= 1.56!
                        float tz = -0.58f;
                        a.Round(tx, -0.14f, tz, rad + 0.10f, rad + 0.10f, 0.56f, 0.96f, p.baseStone, a.simple ? 6 : 10);
                        a.Round(tx, -0.14f, tz, rad, rad, th, 0.94f, p.wall, a.simple ? 6 : 10);
                        a.Round(tx, th - 0.24f, tz, rad + 0.08f, rad + 0.08f, 0.18f, 1.0f, p.baseStone, a.simple ? 6 : 10);
                        // Conical slate turret roof
                        a.Round(tx, th - 0.06f, tz, rad + 0.14f, rad + 0.14f, 0.96f + tierOrEra * 0.16f, 0.04f, p.roof, a.simple ? 6 : 10);
                    }
                    break;
                }

                case CivFortDoctrine.RomaFossaPila:
                {
                    // Twin D-shaped Castra Gate Bastions + Triumphal Stone Outer Arch + Double Ditch Causeway!
                    if (!seawall)
                    {
                        BuildDryDitch(a, 0f, TownFortifications.GateHalf * 2f + 0.28f, -1.85f, 1.15f, DitchEarth, DitchBerm, bridgeGapHalf: 1.48f);
                        if (tierOrEra >= 2)
                            BuildDryDitch(a, 0f, TownFortifications.GateHalf * 2f + 0.28f, -3.25f, 1.00f, DitchEarth, DitchBerm, bridgeGapHalf: 1.48f);
                        BuildStoneMoatBridge(a, -1.18f, tierOrEra >= 2 ? -3.85f : -2.55f, 1.56f, p.baseStone, p.wall, p.roof);
                    }
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.24f;
                        a.Round(tx, -0.14f, -0.64f, 0.72f, 0.78f, h + 0.45f, 0.95f, p.wall, a.simple ? 6 : 10);
                        a.Round(tx, -0.14f, -0.64f, 0.78f, 0.84f, 0.48f, 0.98f, p.baseStone, a.simple ? 6 : 10);
                        a.Round(tx, h + 0.30f, -0.64f, 0.82f, 0.88f, 0.56f, 0.08f, p.roof, a.simple ? 6 : 10);
                    }
                    break;
                }

                case CivFortDoctrine.NearEastGlacisBarbican:
                {
                    // Twin Octagonal / Glazed-Trim Barbican Towers + Stone Causeway over Dry Moat
                    if (!seawall)
                    {
                        BuildDryDitch(a, 0f, TownFortifications.GateHalf * 2f + 0.28f, -2.25f, tierOrEra >= 2 ? 1.75f : 1.30f, Shade(p.baseStone, -34), p.baseStone, bridgeGapHalf: 1.50f);
                        BuildStoneMoatBridge(a, -1.30f, -3.20f, 1.58f, p.baseStone, p.wall, p.trim);
                    }
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.34f, tz = -0.78f;
                        a.Round(tx, -0.14f, tz, 0.80f, 0.80f, h + 0.55f, 0.90f, p.wall, 8);
                        a.Box(tx, h + 0.16f, tz, 1.48f, 0.14f, 1.48f, p.trim);
                        if (style == CultureStyle.India)
                            a.Round(tx, h + 0.42f, tz, 0.62f, 0.62f, 0.68f, 0.12f, p.roof, 8);
                        else
                            Crown(a, style, p, tx, h + 0.40f, 1.18f, tierOrEra, tz - 0.52f);
                    }
                    break;
                }

                case CivFortDoctrine.MonumentalPylonCanal:
                {
                    // Twin Towering Battered Pylon Gate Towers (埃及塔门 / 阿兹特克阶梯双塔) + Canal Moat Bridge
                    if (!seawall)
                    {
                        BuildWaterMoatChannel(a, 0f, TownFortifications.GateHalf * 2f + 0.30f, -2.25f, tierOrEra >= 2 ? 1.85f : 1.40f, p.wall, CanalWater, 0x418d96, MoatFoam, bridgeGapHalf: 1.50f);
                        BuildStoneMoatBridge(a, -1.25f, -3.25f, 1.58f, p.wall, p.baseStone, p.trim);
                    }
                    float ph = h + 1.05f + tierOrEra * 0.22f;
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.38f, tz = -0.68f;
                        Taper(a, tx, -0.14f, tz, 1.56f, 1.38f, ph, 1.12f, 0.96f, p.wall);
                        a.Box(tx, ph - 0.24f, tz, 1.24f, 0.18f, 1.08f, p.trim);
                        // Ceremonial gate brazier / golden obelisk finial atop each pylon
                        a.Box(tx, ph - 0.06f, tz - 0.18f, 0.36f, 0.26f, 0.36f, p.baseStone);
                        a.Box(tx, ph + 0.20f, tz - 0.18f, 0.24f, 0.22f, 0.24f, 0xf2b544);
                    }
                    break;
                }

                case CivFortDoctrine.BastionModern:
                {
                    uint concrete = BlendHex(p.baseStone, 0x8f959a, 0.65f);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.42f;
                        Taper(a, tx, -0.14f, -1.05f, 1.55f, 1.65f, h * 0.92f, 1.18f, 1.28f, concrete);
                        a.Box(tx, h * 0.78f, -1.70f, 0.76f, 0.18f, 0.12f, ChainIron); // armored embrasure slit
                        a.Box(tx, h * 0.90f - 0.14f, -1.05f, 1.26f, 0.16f, 1.36f, p.trim);
                    }
                    break;
                }

                case CivFortDoctrine.ElfMoonMoat:
                {
                    if (!seawall)
                    {
                        BuildWaterMoatChannel(a, 0f, TownFortifications.GateHalf * 2f + 0.30f, -2.20f, tierOrEra >= 2 ? 1.80f : 1.35f, 0xe8e4d8, ElfWater, 0x62b4cf, 0xc2edf7, bridgeGapHalf: 1.50f);
                        BuildStoneMoatBridge(a, -1.25f, -3.18f, 1.58f, 0xe8e4d8, 0xf4f0e4, p.roof);
                    }
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.24f, tz = -0.62f;
                        a.Round(tx, -0.14f, tz, 0.64f, 0.64f, h + 1.15f, 0.82f, 0xf0ece0, 8);
                        a.Round(tx, h + 1.00f, tz, 0.68f, 0.68f, 1.45f, 0.04f, p.roof, 8);
                    }
                    break;
                }

                case CivFortDoctrine.TibetDzongTalus:
                {
                    if (!seawall)
                    {
                        BuildDryDitch(a, 0f, TownFortifications.GateHalf * 2f + 0.28f, -2.25f, 1.35f, DitchEarth, p.baseStone, bridgeGapHalf: 1.50f);
                        BuildStoneMoatBridge(a, -1.45f, -3.05f, 1.58f, p.baseStone, p.wall, p.trim);
                    }
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.34f, tz = -0.68f;
                        Taper(a, tx, -0.14f, tz, 1.46f, 1.32f, h + 0.72f, 1.06f, 0.96f, p.wall);
                        a.Box(tx, h + 0.42f, tz, 1.14f, 0.24f, 1.04f, p.trim);
                    }
                    break;
                }

                default:
                {
                    // Timber Palisade / Steppe / Viking / Germanic / African: Flanking Timber Gate Watchtowers + Log Bridge over Ditch
                    if (!seawall)
                    {
                        BuildDryDitch(a, 0f, TownFortifications.GateHalf * 2f + 0.28f, -2.10f, tierOrEra >= 2 ? 1.55f : 1.18f, DitchEarth, DitchBerm, bridgeGapHalf: 1.48f);
                        BuildTimberBridge(a, -1.25f, -2.95f, 1.56f, p.beam, p.trim);
                    }
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float tx = sign * 2.26f, tz = -0.68f;
                        // Four corner timber stilts + raised sentry deck + thatched/timber pitched cap
                        for (int ox = -1; ox <= 1; ox += 2)
                        for (int oz = -1; oz <= 1; oz += 2)
                            a.Box(tx + ox * 0.44f, -0.12f, tz + oz * 0.44f, 0.14f, h + 0.75f, 0.14f, p.beam);
                        a.Box(tx, h + 0.12f, tz, 1.18f, 0.14f, 1.18f, LightWood);
                        a.Box(tx, h + 0.26f, tz - 0.54f, 1.18f, 0.48f, 0.10f, p.beam);
                        a.Round(tx, h + 0.68f, tz, 0.84f, 0.84f, 0.68f, 0.06f, p.roof, 4);
                    }
                    break;
                }
            }
        }

        /// <summary>
        /// Adds matching moat corner elbow under Era 2/3 Corner Bastions so expansion rings have continuous corner water moats!
        /// </summary>
        static void AddCivCornerMoat(Form a, Pigments p, CultureStyle style, int era, bool seawall)
        {
            if (seawall) return;
            var doc = DoctrineOf(style);
            if (doc is CivFortDoctrine.HuaxiaWengchengMoat or CivFortDoctrine.JapanIshigakiMoat or
                CivFortDoctrine.EuroMoatDrawbridge or CivFortDoctrine.MonumentalPylonCanal or CivFortDoctrine.ElfMoonMoat)
            {
                uint water = doc == CivFortDoctrine.ElfMoonMoat ? ElfWater : (doc == CivFortDoctrine.MonumentalPylonCanal ? CanalWater : MoatWaterDeep);
                uint sheen = doc == CivFortDoctrine.ElfMoonMoat ? 0x62b4cf : MoatWaterBright;
                uint bank = doc == CivFortDoctrine.ElfMoonMoat ? 0xe8e4d8 : p.baseStone;
                // Compact rounded octagonal moat basin directly outside the corner bastion (-Z along the corner bisector),
                // matching any organic polygon corner angle smoothly with ZERO protruding 90° X-crossing moat shards!
                a.Round(0f, -0.04f, -2.25f, 1.38f, 1.22f, 0.24f, 1f, bank, 8);
                a.Round(0f, 0.00f, -2.25f, 1.12f, 0.96f, 0.082f, 1f, water, 8);
                a.Round(0f, 0.082f, -2.25f, 0.72f, 0.62f, 0.016f, 1f, sheen, 8);
            }
        }

        // ---- Shared low-poly architectural sub-builders (strictly keeping y <= 0.005 inside road corridor!) ----

        static void BuildWaterMoatChannel(Form a, float cx, float length, float cz, float width, uint bankCol, uint deepWater, uint brightWater, uint foamCol, float bridgeGapHalf = 0f)
        {
            // Render stone revetment banks (y = -0.04..0.24m) and shimmering water (y = 0.02..0.095m) cleanly ABOVE the flat terrain!
            // When bridgeGapHalf > 0 (on a gatehouse), stop both banks & above-ground water cleanly at bridge abutments (|x| >= bridgeGapHalf)
            // so the mounted gate clearance corridor |x| <= 1.46 stays 100% unobstructed while vivid blue water frames both sides of the bridge!
            void Span(float sx, float slen)
            {
                a.Box(sx, -0.04f, cz + width * 0.5f + 0.15f, slen, 0.26f, 0.30f, bankCol);
                a.Box(sx, -0.04f, cz - width * 0.5f - 0.15f, slen, 0.26f, 0.30f, Shade(bankCol, -12));
                a.Box(sx, 0.00f, cz, slen, 0.082f, width, deepWater);
                a.Box(sx, 0.082f, cz, slen, 0.016f, width * 0.60f, brightWater);
                if (!a.simple)
                {
                    a.Box(sx, 0.098f, cz + width * 0.40f, slen, 0.010f, 0.10f, foamCol);
                    a.Box(sx, 0.098f, cz - width * 0.40f, slen, 0.010f, 0.10f, foamCol);
                }
            }

            if (bridgeGapHalf <= 0.01f)
            {
                Span(cx, length);
            }
            else
            {
                float half = length * 0.5f;
                float seg = Mathf.Max(0.12f, half - bridgeGapHalf);
                float segMid = bridgeGapHalf + seg * 0.5f;
                for (int sign = -1; sign <= 1; sign += 2)
                    Span(cx + sign * segMid, seg);
            }
        }

        static void BuildDryDitch(Form a, float cx, float length, float cz, float width, uint floorCol, uint bermCol, float bridgeGapHalf = 0f)
        {
            // Dark recessed-look trench floor (y = 0.045m) framed by raised earthen/stone berms (y = 0..0.34m) cleanly visible above grass terrain!
            void Span(float sx, float slen)
            {
                a.Box(sx, 0.00f, cz, slen, 0.052f, width, floorCol);
                Taper(a, sx, -0.02f, cz - width * 0.5f - 0.24f, slen, 0.56f, 0.34f, slen, 0.18f, bermCol);
                a.Box(sx, -0.02f, cz + width * 0.5f + 0.14f, slen, 0.20f, 0.28f, Shade(bermCol, -10));
            }

            if (bridgeGapHalf <= 0.01f)
            {
                Span(cx, length);
            }
            else
            {
                float half = length * 0.5f;
                float seg = Mathf.Max(0.12f, half - bridgeGapHalf);
                float segMid = bridgeGapHalf + seg * 0.5f;
                for (int sign = -1; sign <= 1; sign += 2)
                    Span(cx + sign * segMid, seg);
            }
        }

        static void BuildAbatisRow(Form a, float length, float z, float spacing, float height, uint shaftCol, uint tipCol)
        {
            int count = Mathf.Max(2, Mathf.RoundToInt(length / (a.simple ? spacing * 1.6f : spacing)));
            float step = length / count;
            for (int i = 0; i < count; i++)
            {
                float x = -length * 0.5f + (i + 0.5f) * step;
                // Angled sharpened wooden stake pointing outward (-Z) & upward (+Y)
                a.Beam(P(x, -0.06f, z + 0.14f), P(x, height, z - 0.48f), 0.085f, 0.085f, shaftCol);
                a.Box(x, height - 0.04f, z - 0.48f, 0.09f, 0.12f, 0.09f, tipCol);
                if (!a.simple && (i & 1) == 0)
                    a.Beam(P(x - 0.14f, -0.06f, z + 0.12f), P(x + 0.16f, height * 0.82f, z - 0.36f), 0.068f, 0.068f, Shade(shaftCol, -12));
            }
            // Horizontal binding rail linking the stakes
            a.Box(0, 0.26f, z - 0.08f, length * 0.94f, 0.08f, 0.08f, Shade(shaftCol, -18));
        }

        static void BuildStoneMoatBridge(Form a, float zStart, float zEnd, float railX, uint stoneCol, uint capCol, uint accentCol)
        {
            float zMid = (zStart + zEnd) * 0.5f;
            float len = Mathf.Abs(zStart - zEnd);
            float roadW = railX * 2f - 0.14f;
            // Ground-flush stone causeway slab (top at y = 0.009 < 0.01: eliminates terrain Z-fighting while keeping mounted clearance 100% open!)
            a.Box(0, -0.18f, zMid, roadW, 0.189f, len, stoneCol);
            // Flanking stone bridge parapets & carved balustrade posts strictly at |x| >= railX (>= 1.56!)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * railX;
                a.Box(x, -0.18f, zMid, 0.22f, 0.56f, len, capCol);
                a.Box(x, 0.38f, zMid, 0.26f, 0.09f, len + 0.08f, accentCol);
                // Bridge end guard pillars (望柱)
                a.Box(x, -0.16f, zStart - 0.10f, 0.30f, 0.78f, 0.30f, capCol);
                a.Box(x, -0.16f, zEnd + 0.10f, 0.30f, 0.78f, 0.30f, capCol);
                a.Box(x, 0.62f, zEnd + 0.10f, 0.22f, 0.16f, 0.22f, accentCol);
            }
        }

        static void BuildTimberBridge(Form a, float zStart, float zEnd, float railX, uint woodCol, uint accentCol)
        {
            float zMid = (zStart + zEnd) * 0.5f;
            float len = Mathf.Abs(zStart - zEnd);
            float roadW = railX * 2f - 0.14f;
            a.Box(0, -0.16f, zMid, roadW, 0.169f, len, LightWood);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * railX;
                a.Box(x, -0.16f, zMid, 0.16f, 0.38f, len, woodCol);
                a.Box(x, 0.44f, zMid, 0.14f, 0.09f, len + 0.06f, accentCol);
                for (int k = 0; k < 3; k++)
                {
                    float pz = Mathf.Lerp(zStart - 0.12f, zEnd + 0.12f, k * 0.5f);
                    a.Box(x, -0.14f, pz, 0.18f, 0.74f, 0.18f, woodCol);
                    a.Box(x, 0.60f, pz, 0.22f, 0.12f, 0.22f, accentCol);
                }
            }
        }

        static void BuildDrawbridge(Form a, float zStart, float zEnd, float railX, float winchY, uint woodCol, uint ironCol)
        {
            float zMid = (zStart + zEnd) * 0.5f;
            float len = Mathf.Abs(zStart - zEnd);
            float roadW = railX * 2f - 0.16f;
            // Heavy oak plank drawbridge deck (top at y = 0.0085 < 0.01)
            a.Box(0, -0.16f, zMid, roadW, 0.1685f, len, woodCol);
            if (!a.simple)
            {
                int planks = 6;
                for (int i = 0; i < planks; i++)
                {
                    float pz = Mathf.Lerp(zStart - 0.15f, zEnd + 0.15f, i / (float)(planks - 1));
                    a.Box(0, 0.004f, pz, roadW - 0.12f, 0.005f, 0.04f, Shade(woodCol, -24));
                }
            }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * railX;
                // Heavy iron-bound side runner beams
                a.Box(x, -0.14f, zMid, 0.18f, 0.28f, len, Shade(woodCol, -14));
                a.Box(x, 0.14f, zEnd + 0.22f, 0.20f, 0.22f, 0.20f, ironCol);
                // Angled iron draw-chains running from outer deck edge up into the gatehouse winch ports (strictly at |x| = railX >= 1.56!)
                a.Beam(P(x, 0.18f, zEnd + 0.24f), P(x, winchY, -0.32f), 0.068f, 0.068f, ironCol);
                // Projecting overhead wooden counterpoise / winch gaff beam
                a.Beam(P(x, winchY + 0.28f, -0.25f), P(x, winchY + 0.58f, -1.35f), 0.12f, 0.12f, woodCol);
            }
        }
    }
}
