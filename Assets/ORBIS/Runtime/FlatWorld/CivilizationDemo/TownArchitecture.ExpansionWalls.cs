using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Dictionary<(CultureStyle, int, int, int, bool, int), Mesh> expansionWallSections = new();
        static readonly Dictionary<(CultureStyle, int, int, uint, uint), Mesh> expansionWallSides = new();
        static readonly Dictionary<(CultureStyle, int, bool, bool), Mesh> expansionCorners = new();
        static readonly Dictionary<(CultureStyle, int, bool, bool), Mesh> expansionGateDoors = new();

        internal static Mesh ExpansionGateDoors(string family, int era, bool open, bool simple)
        {
            era = Mathf.Clamp(era, 2, 3);
            var style = StyleOf(family);
            var key = (style, era, open, simple);
            if (expansionGateDoors.TryGetValue(key, out var cached) && cached) return cached;
            var leaf = FortMesh(style, false, FortPart.Leaf, 0, simple, era);
            float scaleY = (ExpansionGateSpring(era) - 0.12f) / Mathf.Max(1.0f, GateSpring(false, era) - 0.12f);
            var pair = new CombineInstance[2];
            for (int i = 0; i < 2; i++)
            {
                FortLeafPose(family, era, i == 0, open ? 1f : 0f, out var p, out var q);
                pair[i] = new CombineInstance
                {
                    mesh = leaf,
                    transform = Matrix4x4.TRS(p, q, new Vector3(1f, scaleY, 1f))
                };
            }
            var mesh = new Mesh { name = $"{style} era{era} gate doors {(open ? "open" : "shut")}", hideFlags = HideFlags.DontSave };
            mesh.CombineMeshes(pair, true, true, false);
            return expansionGateDoors[key] = mesh;
        }

        static uint BlendHex(uint a, uint b, float t)
        {
            int ra = (int)((a >> 16) & 255), ga = (int)((a >> 8) & 255), ba = (int)(a & 255);
            int rb = (int)((b >> 16) & 255), gb = (int)((b >> 8) & 255), bb = (int)(b & 255);
            int r = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(ra, rb, t)), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(ga, gb, t)), 0, 255);
            int bl = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(ba, bb, t)), 0, 255);
            return (uint)((r << 16) | (g << 8) | bl);
        }

        // Visually separates the three historical fortification periods within the same city:
        //   Era 1 (inner core): warm rammed-earth / early timber-stone
        //   Era 2 (middle expansion): dressed warm-grey limestone / brick courses
        //   Era 3 (grand outer metropolis): monumental pale blue-grey fortress ashlar & dark slate plinth
        static Pigments EraWallPalette(CultureStyle style, int era)
        {
            var basePal = style == CultureStyle.Huaxia ? new Pigments(Earth, Timber, Slate, Lacquer, Stone) : Palette(style);
            if (era <= 1) return basePal;
            if (era == 2)
            {
                return new Pigments(
                    BlendHex(basePal.wall, 0xa29d92, 0.58f),
                    Shade(basePal.beam, -8),
                    BlendHex(basePal.roof, 0x4c5862, 0.35f),
                    basePal.trim,
                    BlendHex(basePal.baseStone, 0x7b7870, 0.50f));
            }
            return new Pigments(
                BlendHex(basePal.wall, 0x7f8b96, 0.68f),
                BlendHex(basePal.beam, 0x4a3428, 0.35f),
                BlendHex(basePal.roof, 0x3b4958, 0.55f),
                BlendHex(basePal.trim, Lacquer, 0.42f),
                BlendHex(basePal.baseStone, 0x565f68, 0.65f));
        }

        static float ExpansionWallHeight(int era) => era >= 3 ? 3.85f : 3.22f;
        static float ExpansionGateSpring(int era) => era >= 3 ? 3.25f : 2.95f;

        internal static Mesh FortExpansionSectionMesh(TownFortifications layout, string family, int side, int index, int era, bool simple, bool seawall = false, bool harborPier = false)
        {
            era = Mathf.Clamp(era, 2, 3);
            var style = StyleOf(family);
            var section = layout.Sections[side * TownFortifications.SectionsPerSide + index];
            // Organic rings give every curtain its own chord length: cache by quantised length instead of by side axis.
            // Organic curtains overlap their neighbours slightly so the bend at each joint stays sealed.
            float length = layout.IsOrganic && !section.Gate ? section.Length + .34f : section.Length;
            int lengthKey = layout.IsOrganic ? 1000 + Mathf.RoundToInt(length * 20f) : side % 2;
            int seaFlags = (seawall ? 1 : 0) | (harborPier && section.Gate ? 2 : 0);
            var key = (style, layout.RingIndex, lengthKey, section.Gate ? 2 : index, simple, seaFlags);
            if (expansionWallSections.TryGetValue(key, out var cached) && cached) return cached;

            var art = new Form(simple);
            var p = EraWallPalette(style, era);
            if (section.Gate) BuildExpansionGatehouse(art, p, style, era, seawall, harborPier);
            else BuildExpansionCurtain(art, p, style, length, era, index, seawall);

            return expansionWallSections[key] = art.Finish($"{style} era{era} ring{layout.RingIndex} sec{index}{(seawall ? " sea" : "")}{(harborPier ? " pier" : "")}{(simple ? " regional" : "")}");
        }

        internal static Mesh FortExpansionSideMesh(TownFortifications layout, string family, int side, int era, uint seawallMask = 0u, uint pierMask = 0u)
        {
            era = Mathf.Clamp(era, 2, 3);
            var style = StyleOf(family);
            uint sideSeaBits = (seawallMask >> (side * TownFortifications.SectionsPerSide)) & 31u;
            uint sidePierBits = (pierMask >> (side * TownFortifications.SectionsPerSide)) & 31u;
            // Organic layouts are unique per city, so key them by layout identity and the exact side.
            var key = (style, layout.IsOrganic ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(layout) : layout.RingIndex,
                layout.IsOrganic ? side : side % 2, sideSeaBits, sidePierBits);
            if (expansionWallSides.TryGetValue(key, out var cached) && cached) return cached;

            var pieces = new CombineInstance[TownFortifications.SectionsPerSide];
            var gate = layout.Sections[TownFortifications.GateSection(side)];
            for (int j = 0; j < pieces.Length; j++)
            {
                var sec = layout.Sections[side * pieces.Length + j];
                var d = sec.Center - gate.Center;
                // Gate-local frame: +x along the gate tangent, +z inward; organic pieces also turn by their chord yaw.
                var offset = new Vector3(Vector2.Dot(d, gate.Tangent), 0f, Vector2.Dot(d, gate.Inward));
                var turn = Quaternion.Euler(0f, sec.Yaw - gate.Yaw, 0f);
                bool sea = (sideSeaBits & (1u << j)) != 0;
                bool pier = (sidePierBits & (1u << j)) != 0;
                pieces[j] = new CombineInstance
                {
                    mesh = FortExpansionSectionMesh(layout, family, side, j, era, simple: true, seawall: sea, harborPier: pier),
                    transform = Matrix4x4.TRS(offset, turn, Vector3.one)
                };
            }
            var mesh = new Mesh { name = $"{style} era{era} regional side", hideFlags = HideFlags.DontSave };
            mesh.CombineMeshes(pieces, true, true, false);
            var reveal = mesh.uv;
            int v = 0;
            for (int j = 0; j < pieces.Length; j++)
                for (int i = 0; i < pieces[j].mesh.vertexCount; i++, v++)
                    reveal[v].x = (j + reveal[v].x) / pieces.Length;
            mesh.uv = reveal;
            return expansionWallSides[key] = mesh;
        }

        internal static Mesh FortCornerBastionMesh(string family, int era, bool simple, bool seawall = false)
        {
            era = Mathf.Clamp(era, 2, 3);
            var style = StyleOf(family);
            var key = (style, era, simple, seawall);
            if (expansionCorners.TryGetValue(key, out var cached) && cached) return cached;

            var art = new Form(simple);
            var p = EraWallPalette(style, era);
            float h = ExpansionWallHeight(era);
            float baseW = era >= 3 ? 2.55f : 1.95f;
            float topW = era >= 3 ? 2.15f : 1.65f;
            float towerTop = h + (era >= 3 ? 0.55f : 0.28f);

            // Coastal headland bastion: deep battered wet-stone breakwater skirt plunging into the seabed!
            if (seawall)
            {
                uint seaStone = BlendHex(p.baseStone, 0x3b4852, 0.56f);
                uint wetTide = BlendHex(seaStone, 0x222c34, 0.58f);
                Taper(art, 0, -2.15f, 0, baseW + 1.15f, baseW + 1.15f, 2.35f, baseW + 0.18f, baseW + 0.18f, seaStone);
                art.Box(0, -2.15f, 0, baseW + 1.24f, 1.55f, baseW + 1.24f, wetTide);
            }

            // Heavy battered corner bastion plinth & masonry shaft
            Taper(art, 0, -0.14f, 0, baseW, baseW, towerTop + 0.14f, topW, topW, p.wall);
            art.Box(0, -0.14f, 0, baseW + 0.16f, era >= 3 ? 1.15f : 0.72f, baseW + 0.16f, p.baseStone);
            art.Box(0, towerTop - 0.10f, 0, topW + 0.24f, 0.22f, topW + 0.24f, p.baseStone);

            // Corner crenellations around bastion deck
            float rim = topW * 0.44f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                art.Box(sx * rim, towerTop + 0.12f, sz * rim, 0.42f, 0.40f, 0.42f, p.wall);

            // Culture-matched corner watchtower pavilion (角楼)
            float pavW = era >= 3 ? 1.72f : 1.32f;
            float pavH = era >= 3 ? 1.25f : 0.82f;
            var upper = new Bay(TownBuildingKind.Watchtower, 0, towerTop + 0.12f, 0, pavW, pavW, pavH);
            float roofPeakY;
            if (style == CultureStyle.Huaxia)
            {
                Shell(art, upper, p, true);
                Roof(art, new RoofShape(0, 0, pavW * 0.66f, pavW * 0.66f, upper.Top, 0.68f, 0.72f, 0.16f), p.roof, p.trim);
                roofPeakY = upper.Top + 0.72f;
                if (era >= 3)
                {
                    var lantern = new Bay(TownBuildingKind.Watchtower, 0, upper.Top + 0.48f, 0, pavW * 0.68f, pavW * 0.68f, 0.62f);
                    Shell(art, lantern, p, true);
                    Roof(art, new RoofShape(0, 0, pavW * 0.50f, pavW * 0.50f, lantern.Top, 0.58f, 0.76f, 0.12f), p.roof, p.trim);
                    roofPeakY = lantern.Top + 0.65f;
                }
            }
            else
            {
                Pavilion(art, style, p, upper);
                roofPeakY = upper.Top + 0.85f;
                if (era >= 3)
                {
                    art.Box(0, upper.Top + 0.35f, 0, 0.12f, 1.05f, 0.12f, p.beam);
                    art.Box(0.28f, upper.Top + 1.05f, 0, 0.52f, 0.30f, 0.05f, p.trim);
                }
            }

            // Harbor beacon lantern atop coastal headland corner bastions (海防灯台)
            if (seawall)
            {
                art.Box(0, roofPeakY - 0.05f, 0, 0.34f, 0.24f, 0.34f, 0x3b3f46);
                art.Box(0, roofPeakY + 0.19f, 0, 0.26f, 0.34f, 0.26f, 0xf6c252);
                art.Box(0, roofPeakY + 0.53f, 0, 0.42f, 0.10f, 0.42f, 0x3b3f46);
            }
            else
            {
                AddCivCornerMoat(art, p, style, era, seawall: false);
            }

            return expansionCorners[key] = art.Finish($"{style} era{era} corner bastion{(seawall ? " sea" : "")}{(simple ? " regional" : "")}");
        }

        static void BuildExpansionCurtain(Form a, Pigments p, CultureStyle style, float length, int era, int sectionInSide, bool seawall)
        {
            const float skin = -0.22f;
            float h = ExpansionWallHeight(era);
            float baseD = era >= 3 ? 0.62f : 0.44f;
            float topD = era >= 3 ? 0.42f : 0.32f;

            // Coastal seawall / river embankment (沿岸拍墙):
            // Heavy battered breakwater foundation plunging down to y=-2.15m so walls seat solidly into beaches & surf,
            // plus a projecting stone quayside apron and timber mooring bollards on the seaward face.
            if (seawall)
            {
                uint seaStone = BlendHex(p.baseStone, 0x3b4852, 0.56f);
                uint wetTide = BlendHex(seaStone, 0x222c34, 0.58f);
                float seaZ = skin - 0.18f;
                Taper(a, 0, -2.15f, seaZ, length + 0.08f, baseD + 1.12f, 2.35f, length + 0.04f, baseD + 0.26f, seaStone);
                a.Box(0, -2.15f, seaZ - 0.04f, length + 0.12f, 1.55f, baseD + 1.18f, wetTide);
                // Projecting stone quay apron & timber mooring bollards along the seaward foot
                float quayZ = skin - baseD * 0.5f - 0.56f;
                a.Box(0, -0.35f, quayZ, length, 0.56f, 0.86f, seaStone);
                a.Box(0, 0.20f, quayZ, length + 0.04f, 0.10f, 0.92f, BlendHex(p.baseStone, 0xc9c2b2, 0.35f));
                if (!a.simple)
                {
                    int bollards = Mathf.Max(2, Mathf.RoundToInt(length / 2.6f));
                    for (int i = 0; i < bollards; i++)
                    {
                        float bx = -length * 0.5f + length * (i + 0.5f) / bollards;
                        a.Box(bx, 0.28f, quayZ - 0.28f, 0.16f, 0.46f, 0.16f, 0x4b3522);
                        a.Box(bx, 0.72f, quayZ - 0.28f, 0.21f, 0.07f, 0.21f, 0x3a2818);
                    }
                }
            }

            // Main tapered fortress curtain wall
            Taper(a, 0, -0.14f, skin, length, baseD, h + 0.14f, length, topD, p.wall);
            // Distinct era plinth / glacis stone base
            a.Box(0, -0.14f, skin, length, era >= 3 ? 1.05f : 0.64f, baseD + 0.08f, p.baseStone);
            // Upper parapet cornice & inner walkway deck
            a.Box(0, h - 0.12f, skin, length, 0.20f, topD + 0.10f, p.baseStone);
            a.Box(0, h - 0.18f, 0.38f, length, 0.14f, 0.64f, p.baseStone);
            a.Box(0, h + 0.24f, 0.68f, length, 0.08f, 0.08f, p.beam);

            // Era-specific outer architectural articulation
            if (era == 2)
            {
                // Era 2: Rhythmic stone buttress pilasters along outer wall face
                int pilasters = Mathf.Max(2, Mathf.RoundToInt(length / 2.65f));
                for (int i = 0; i < pilasters; i++)
                {
                    float x = -length * 0.5f + length * (i + 0.5f) / pilasters;
                    Taper(a, x, seawall ? -1.45f : -0.12f, skin - baseD * 0.46f, 0.46f, seawall ? 0.36f : 0.24f,
                        h - 0.05f + (seawall ? 1.33f : 0f), 0.32f, 0.14f, p.baseStone);
                }
            }
            else
            {
                // Era 3: Monumental protruding square bastions (敌台 / 馬面) with imperial trim!
                int bastions = length >= 8.5f ? 2 : 1;
                for (int b = 0; b < bastions; b++)
                {
                    float bx = bastions == 1 ? 0f : (b == 0 ? -length * 0.26f : length * 0.26f);
                    float bw = Mathf.Min(1.95f, length * 0.22f);
                    float bd = 0.92f;
                    float bz = skin - baseD * 0.42f;
                    if (seawall)
                    {
                        uint seaStone = BlendHex(p.baseStone, 0x3b4852, 0.56f);
                        Taper(a, bx, -2.15f, bz - 0.08f, bw + 0.85f, bd + 0.78f, 2.35f, bw + 0.26f, bd + 0.20f, seaStone);
                    }
                    Taper(a, bx, -0.14f, bz, bw + 0.22f, bd + 0.16f, h + 0.44f, bw, bd, p.wall);
                    a.Box(bx, -0.14f, bz, bw + 0.30f, 1.12f, bd + 0.22f, p.baseStone);
                    a.Box(bx, h + 0.22f, bz, bw + 0.16f, 0.18f, bd + 0.14f, p.baseStone);
                    a.Box(bx, h + 0.40f, bz - bd * 0.42f, bw * 0.92f, 0.38f, 0.22f, p.wall);
                    if (!a.simple)
                    {
                        // Small sentry shelter / banner mast atop bastion
                        a.Box(bx, h + 0.38f, bz + 0.08f, 0.09f, 1.10f, 0.09f, p.beam);
                        a.Box(bx + 0.24f, h + 1.15f, bz + 0.08f, 0.42f, 0.24f, 0.04f, p.trim);
                    }
                }
            }

            // Masonry course lines in detailed view
            if (!a.simple)
            {
                int courses = era >= 3 ? 6 : 5;
                int blocks = Mathf.Max(3, Mathf.RoundToInt(length / 1.35f));
                for (int j = 0; j < courses; j++)
                {
                    float y = 0.72f + (h - 0.90f) * j / courses;
                    float front = skin - Mathf.Lerp(baseD * 0.5f, topD * 0.5f, y / h);
                    a.Box(0, y, front, length, 0.03f, 0.035f, Shade(p.wall, -26));
                    for (int i = 0; i < blocks; i++)
                        a.Box(-length * 0.5f + length * (i + 0.25f + 0.40f * (j & 1)) / blocks,
                            y, front + 0.008f, 0.028f, (h - 0.90f) / courses, 0.034f, Shade(p.wall, -20));
                }
            }

            // Battlement merlons (垛口) matching culture
            int bays = Mathf.Max(3, Mathf.RoundToInt(length / (era >= 3 ? 1.25f : 1.35f)));
            float spacing = length / bays;
            for (int i = 0; i < bays; i++)
            {
                float x = -length * 0.5f + spacing * (i + 0.5f);
                Crown(a, style, p, x, h + 0.06f, spacing * 0.70f, era, skin);
            }

            // Civilization-specific outer wall defenses (护城河 / 扇坡石垣 / 双壕拒马 / 干壕斜坡 / 鹿砦土壕)
            AddCivCurtainDefenses(a, p, style, length, era, h, skin, sectionInSide - 2, village: false, seawall: seawall, isExpansion: true);
        }

        static void BuildExpansionGatehouse(Form a, Pigments p, CultureStyle style, int era, bool seawall, bool harborPier)
        {
            const float portal = TownFortifications.PortalHalf;
            const float outer = TownFortifications.GateHalf;
            float pier = (outer + portal) * 0.5f;
            float width = outer - portal + (era >= 3 ? 0.35f : 0.16f);
            float spring = ExpansionGateSpring(era);
            float crown = spring + (era >= 3 ? 0.92f : 0.65f);
            float deck = crown + 0.24f;
            float depth = era >= 3 ? 1.35f : 0.98f;

            // Monumental twin flanking gate piers (with deep breakwater foundations when facing sea/river!)
            uint seaStone = BlendHex(p.baseStone, 0x3b4852, 0.56f);
            uint wetTide = BlendHex(seaStone, 0x222c34, 0.58f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * (pier + (era >= 3 ? 0.14f : 0.05f));
                if (seawall)
                {
                    Taper(a, x, -2.15f, -0.10f, width + 0.85f, depth + 0.95f, 2.35f, width + 0.24f, depth + 0.24f, seaStone);
                    a.Box(x, -2.15f, -0.12f, width + 0.92f, 1.50f, depth + 1.02f, wetTide);
                }
                Taper(a, x, -0.14f, 0, width + 0.18f, depth + 0.18f, deck + 0.14f, width, depth, p.wall);
                a.Box(x, -0.14f, 0, width + 0.24f, era >= 3 ? 1.05f : 0.68f, depth + 0.24f, p.baseStone);
                a.Box(x, spring - 0.05f, 0, width + 0.22f, 0.20f, depth + 0.18f, p.trim);

                // Flanking barbican / watch turrets rising above the gate deck
                float turretH = era >= 3 ? 1.55f : 0.85f;
                Taper(a, x, deck, 0, width + 0.12f, depth + 0.10f, turretH, width - 0.04f, depth - 0.06f, p.wall);
                a.Box(x, deck + turretH - 0.06f, 0, width + 0.18f, 0.16f, depth + 0.16f, p.baseStone);
                Crown(a, style, p, x, deck + turretH + 0.10f, width * 0.85f, era, -depth * 0.35f);
            }

            // Central archway / lintel bridge
            a.Box(0, spring + 0.05f, 0, 2 * outer + 0.32f, crown - spring, depth * 0.86f, p.wall);
            a.Box(0, crown - 0.04f, 0, 2 * outer + 0.56f, 0.28f, depth + 0.32f, p.baseStone);

            // Sea-Gate & Harbor Pier (水门木栈桥码头 + 泊岸艚船): only on the outermost waterfront gate!
            if (harborPier) BuildHarborPier(a, seaStone, p);
            else AddCivGateDefenses(a, p, style, era, spring, village: false, seawall: seawall, harborPier: false);

            // Grand multi-tier gate tower (城楼 / 重檐箭楼)
            float w = era >= 3 ? 4.35f : 3.65f;
            float d = era >= 3 ? 1.75f : 1.38f;
            float h = era >= 3 ? 1.48f : 1.08f;
            var watch = new Bay(TownBuildingKind.Watchtower, 0, deck, 0, w, d, h);
            if (style == CultureStyle.Huaxia)
            {
                Shell(a, watch, p, true);
                Roof(a, new RoofShape(0, 0, w * 0.60f + 0.18f, d * 0.62f + 0.16f, watch.Top, 0.68f, 0.75f, 0.18f), p.roof, p.trim);
                if (era >= 3)
                {
                    var secondFloor = new Bay(TownBuildingKind.Watchtower, 0, watch.Top + 0.50f, 0, w * 0.72f, d * 0.72f, 0.92f);
                    Shell(a, secondFloor, p, true);
                    Roof(a, new RoofShape(0, 0, w * 0.48f, d * 0.50f, secondFloor.Top, 0.62f, 0.78f, 0.14f), p.roof, p.trim);
                }
            }
            else
            {
                Pavilion(a, style, p, watch);
                if (era >= 3)
                {
                    var upperTower = new Bay(TownBuildingKind.Watchtower, 0, watch.Top + 0.38f, 0, w * 0.62f, d * 0.66f, 0.88f);
                    Pavilion(a, style, p, upperTower);
                }
            }
        }

        // Seaward harbor quay apron, timber jetty on seabed pilings, harbor lantern, cargo barrels and a moored coastal boat.
        static void BuildHarborPier(Form a, uint seaStone, Pigments p)
        {
            const uint pilingCol = 0x46301f, plankCol = 0x85633f, curbCol = 0x5c4128;
            // Stone landing threshold beneath the water-gate portal
            a.Box(0, -1.85f, -0.75f, 3.6f, 2.10f, 1.35f, seaStone);

            // Timber jetty extending seaward from z = -1.25 to z = -5.75
            const float pierW = 2.65f, pierStart = -1.25f, pierEnd = -5.75f;
            float pierMid = (pierStart + pierEnd) * 0.5f, pierLen = pierStart - pierEnd;
            a.Box(0, 0.24f, pierMid, pierW, 0.16f, pierLen, plankCol);
            a.Box(-pierW * 0.46f, 0.38f, pierMid, 0.16f, 0.12f, pierLen, curbCol);
            a.Box(pierW * 0.46f, 0.38f, pierMid, 0.16f, 0.12f, pierLen, curbCol);

            // Paired seabed timber pilings & mooring bollards
            float[] pileZ = { -1.85f, -3.15f, -4.45f, -5.55f };
            for (int i = 0; i < pileZ.Length; i++)
            {
                float z = pileZ[i];
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    float x = sx * (pierW * 0.44f);
                    a.Box(x, -2.35f, z, 0.22f, 3.05f, 0.22f, pilingCol);
                    a.Box(x, 0.68f, z, 0.26f, 0.08f, 0.26f, 0x382516);
                }
            }

            if (!a.simple)
            {
                // Transverse deck plank joints
                for (int k = 0; k < 10; k++)
                {
                    float z = Mathf.Lerp(pierStart - 0.2f, pierEnd + 0.2f, k / 9f);
                    a.Box(0, 0.405f, z, pierW - 0.22f, 0.025f, 0.04f, Shade(plankCol, -22));
                }
                // Cargo crates & grain/wine barrels stacked on the jetty
                a.Box(-0.72f, 0.40f, -2.55f, 0.62f, 0.52f, 0.56f, 0x9c7446);
                a.Box(-0.68f, 0.92f, -2.58f, 0.44f, 0.38f, 0.44f, 0xad8452);
                a.Round(-0.78f, 0.40f, -3.55f, 0.22f, 0.22f, 0.56f, 0.92f, 0x6b472b, 8);
                a.Round(-0.36f, 0.40f, -3.72f, 0.22f, 0.22f, 0.56f, 0.92f, 0x765031, 8);
            }

            // Harbor lantern post at the seaward end of the pier (港灯)
            a.Box(-pierW * 0.42f, 0.36f, pierEnd + 0.22f, 0.12f, 2.20f, 0.12f, pilingCol);
            a.Box(-pierW * 0.42f + 0.26f, 2.46f, pierEnd + 0.22f, 0.62f, 0.09f, 0.09f, pilingCol);
            a.Box(-pierW * 0.42f + 0.48f, 2.06f, pierEnd + 0.22f, 0.24f, 0.34f, 0.24f, 0xf6c456);
            a.Box(-pierW * 0.42f + 0.48f, 2.40f, pierEnd + 0.22f, 0.32f, 0.08f, 0.32f, 0x3b3f46);

            // Moored coastal merchant boat (泊岸艚船) nestled along the starboard side of the pier
            const float bx = 2.30f, bz = -3.85f;
            Taper(a, bx, -0.45f, bz, 0.92f, 2.45f, 0.68f, 1.24f, 3.05f, 0x5c3c24);
            a.Box(bx, 0.12f, bz, 1.06f, 0.10f, 2.65f, 0x8d6c46); // deck
            a.Box(bx, 0.22f, bz - 1.52f, 0.38f, 0.28f, 0.45f, 0x4c301c); // prow
            a.Box(bx, 0.22f, bz + 1.48f, 0.48f, 0.24f, 0.38f, 0x4c301c); // stern
            // Mast, yardarm & furled cream canvas sail
            a.Box(bx, 0.18f, bz - 0.10f, 0.11f, 2.45f, 0.11f, 0x46301f);
            a.Box(bx, 1.78f, bz - 0.10f, 0.10f, 0.12f, 1.75f, 0x46301f);
            a.Box(bx + 0.06f, 1.56f, bz - 0.10f, 0.26f, 0.34f, 1.62f, 0xe8e0cc);
            // Mooring hawser tying the boat to the pier bollard
            a.Beam(P(pierW * 0.44f, 0.56f, -3.15f), P(bx - 0.48f, 0.30f, bz + 0.65f), 0.045f, 0.045f, 0xc9b48a);
        }
    }
}
