using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal enum FortPart { Curtain, Gatehouse, Leaf, ShutGate, Scaffold }
        static readonly Dictionary<(CultureStyle, bool, FortPart, float, bool), Mesh> fortParts =
            new Dictionary<(CultureStyle, bool, FortPart, float, bool), Mesh>();
        static readonly Dictionary<(CultureStyle, bool, int), Mesh> fortSides =
            new Dictionary<(CultureStyle, bool, int), Mesh>();

        internal static bool CampWallStyle(string family)
        {
            var style = StyleOf(family);
            return style == CultureStyle.Youmu || style == CultureStyle.WinterCamp || style == CultureStyle.Ojibwe
                || style == CultureStyle.Bantu || style == CultureStyle.Zulu ||
                style == CultureStyle.Neutral && !string.IsNullOrEmpty(family) &&
                EmpireCraft.Core.CityStyleSystem.Camp(EmpireCraft.Core.CityStyleSystem.Family(family));
        }

        internal static GameObject FortModel(Transform parent, string label, Mesh mesh) => Instance(parent, label, mesh);

        internal static Mesh FortMesh(string family, bool village, FortPart part, float length, bool simple) =>
            FortMesh(StyleOf(family), village, part, length, simple);

        static Mesh FortMesh(CultureStyle style, bool village, FortPart part, float length, bool simple)
        {
            var key = (style, village, part, length, simple);
            if (fortParts.TryGetValue(key, out var mesh) && mesh) return mesh;
            var art = new Form(simple);
            var palette = style == CultureStyle.Huaxia ? new Pigments(Earth, Timber, Slate, Lacquer, Stone) : Palette(style);
            bool timber = village || style is CultureStyle.Youmu or CultureStyle.WinterCamp or CultureStyle.Ojibwe
                or CultureStyle.Bantu or CultureStyle.Zulu or CultureStyle.Viking or CultureStyle.Slavonic or CultureStyle.Germanic;
            switch (part)
            {
                case FortPart.Curtain:
                    Curtain(art, palette, length, timber, village);
                    break;
                case FortPart.Gatehouse:
                    Gatehouse(art, palette, style, timber, village);
                    break;
                case FortPart.Leaf:
                    GateLeaf(art, palette, village);
                    break;
                case FortPart.ShutGate:
                    art.Box(0, .04f, 0, 2 * TownFortifications.PortalHalf, village ? 1.53f : 1.88f, .20f, palette.beam);
                    break;
                case FortPart.Scaffold:
                    WallScaffold(art, length);
                    break;
            }
            return fortParts[key] = art.Finish(style + " " + part + (simple ? " · regional" : ""));
        }

        // One cached, progressively revealed draw per regional side. All five sections reuse the actual metre layout.
        internal static Mesh FortSideMesh(string family, bool village, int side)
        {
            var style = StyleOf(family);
            var key = (style, village, village ? side : side % 2);
            if (fortSides.TryGetValue(key, out var mesh) && mesh) return mesh;
            var layout = TownFortifications.For(village);
            var pieces = new CombineInstance[TownFortifications.SectionsPerSide];
            var entry = layout.Sections[TownFortifications.GateSection(side)];
            for (int j = 0; j < pieces.Length; j++)
            {
                var section = layout.Sections[side * pieces.Length + j];
                float center = Vector2.Dot(section.Center - entry.Center, entry.Tangent);
                pieces[j] = new CombineInstance {
                    mesh = FortMesh(style, village, section.Gate ? FortPart.Gatehouse : FortPart.Curtain, section.Length, true),
                    transform = Matrix4x4.Translate(Vector3.right * center)
                };
            }
            mesh = new Mesh { name = style + " regional curtain and gate", hideFlags = HideFlags.DontSave };
            mesh.CombineMeshes(pieces, true, true, false);
            var reveal = mesh.uv;
            int vertex = 0;
            for (int j = 0; j < pieces.Length; j++)
                for (int i = 0; i < pieces[j].mesh.vertexCount; i++, vertex++)
                    reveal[vertex].x = (j + reveal[vertex].x) / pieces.Length;
            mesh.uv = reveal;
            return fortSides[key] = mesh;
        }

        static void Curtain(Form a, Pigments p, float length, bool timber, bool village)
        {
            float height = village ? 1.7f : 2.15f;
            if (timber)
            {
                if (a.simple) a.Box(0, -.08f, 0, length, height, .55f, p.beam);
                else
                {
                    int count = Mathf.CeilToInt(length / .37f);
                    float step = length / count;
                    for (int i = 0; i < count; i++)
                    {
                        float x = -length * .5f + (i + .5f) * step, top = height + (i % 3) * .085f;
                        uint wood = Shade(p.beam, i % 4 * 5 - 5);
                        a.Round(x, -.11f, 0, step * .58f, .24f, top, 1, wood, 6);
                        a.Round(x, top - .11f, 0, step * .58f, .24f, .29f, .04f, Shade(wood, 13), 6);
                    }
                }
                a.Box(0, .49f, .23f, length, .14f, .13f, Shade(p.beam, -12));
                a.Box(0, height - .45f, .23f, length, .14f, .13f, Shade(p.beam, -12));
                return;
            }
            a.Box(0, -.18f, 0, length, .65f, TownFortifications.WallHalfDepth * 2, p.baseStone);
            a.Box(0, .44f, 0, length, 1.58f, .57f, Shade(p.wall, -12));
            a.Box(0, 1.95f, 0, length, .17f, .65f, p.baseStone);
            int merlons = Mathf.Max(3, Mathf.RoundToInt(length / .91f));
            float spacing = length / merlons;
            for (int i = 0; i < merlons; i++)
                a.Box(-length * .5f + spacing * (i + .5f), 2.10f, -.14f, spacing * .58f, .33f, .39f, p.wall);
            if (a.simple) return;
            for (int course = 0; course < 3; course++)
                a.Box(0, .52f + course * .43f, -.287f, length, .032f, .012f, Shade(p.wall, -26));
        }

        static void Gatehouse(Form a, Pigments p, CultureStyle style, bool timber, bool village)
        {
            const float portal = TownFortifications.PortalHalf, outer = TownFortifications.GateHalf;
            float width = outer - portal, pier = (outer + portal) * .5f;
            bool tiled = style is CultureStyle.Huaxia or CultureStyle.Japan or CultureStyle.Manzhou or CultureStyle.Shanhai;
            float spring = village ? 1.75f : 2.08f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * pier;
                a.Box(x, -.13f, 0, width, .48f, .66f, p.baseStone);
                a.Box(x, .30f, 0, width - .07f, timber ? spring + .20f : 2.55f, .73f, timber ? p.beam : p.wall);
                if (timber)
                {
                    a.Box(x, spring, 0, width, .20f, .86f, Shade(p.beam, -12));
                    if (!a.simple) a.Beam(P(sign * (outer - .07f), .42f, -.38f),
                        P(sign * (portal + .05f), spring, -.38f), .13f, .11f, p.trim);
                }
                else a.Box(x, 2.73f, 0, width + .12f, .18f, .91f, p.baseStone);
            }
            if (timber)
            {
                a.Box(0, spring + .34f, 0, 2 * outer + .12f, .30f, .44f, p.beam);
                a.Box(0, spring + .61f, 0, 2 * outer + .30f, .13f, .64f, p.trim);
                if (!a.simple) for (int sign = -1; sign <= 1; sign += 2)
                    a.Beam(P(sign * (portal + .06f), spring - .12f, -.17f),
                        P(sign * (portal - .43f), spring + .40f, -.17f), .15f, .13f, p.beam);
            }
            else if (tiled)
            {
                a.Box(0, 2.40f, 0, 2 * outer, .33f, .82f, p.beam);
                a.Box(0, 2.70f, 0, 2 * outer + .20f, .14f, .94f, p.trim);
                foreach (float x in new[] { -1.77f, -.64f, .64f, 1.77f })
                    a.Box(x, 2.81f, 0, .15f, .64f, .58f, p.beam);
                Roof(a, new RoofShape(0, 0, outer + .37f, .84f, 3.43f, .76f, .78f, .14f), p.roof, p.trim);
            }
            else if (style is CultureStyle.Aztec or CultureStyle.Xizang or CultureStyle.Egypt)
            {
                a.Box(0, 2.58f, 0, 2 * outer, .43f, .77f, p.wall);
                a.Box(0, 2.98f, 0, 2 * outer + .14f, .19f, .91f, p.trim);
                for (int sign = -1; sign <= 1; sign += 2)
                    a.Box(sign * pier, 3.14f, 0, width - .10f, .34f, .73f, p.wall);
            }
            else
            {
                // A masonry arch leaves the full width clear at head height.
                int count = a.simple ? 6 : 12;
                float cap = spring + .87f;
                for (int i = 0; i < count; i++)
                {
                    float x0 = -portal + i * (2 * portal / count), x1 = -portal + (i + 1) * (2 * portal / count);
                    float Arch(float x) => spring + .61f * Mathf.Sqrt(Mathf.Max(0, 1 - x * x / (portal * portal)));
                    float y0 = Arch(x0), y1 = Arch(x1);
                    uint stone = Shade(p.baseStone, i % 2 == 0 ? 5 : -3);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float z = sign * .37f;
                        a.Quad(P(x0, y0, z), P(x1, y1, z), P(x1, cap, z), P(x0, cap, z), Vector3.forward * sign, stone);
                    }
                    a.Quad(P(x0, y0, -.37f), P(x0, y0, .37f), P(x1, y1, .37f), P(x1, y1, -.37f), Vector3.down, stone);
                }
                a.Box(0, cap - .01f, 0, 2 * outer + .14f, .17f, .89f, p.baseStone);
                for (int i = -2; i <= 2; i++) a.Box(i * .88f, cap + .15f, 0, .46f, .30f, .57f, p.wall);
            }
        }

        static void GateLeaf(Form a, Pigments p, bool village)
        {
            const float width = TownFortifications.PortalHalf;
            float height = village ? 1.55f : 1.93f;
            // Back the plank joints with timber; the close face stays solid right through the centre seam.
            a.Box(width * .5f, .04f, 0, width, height, .102f, Shade(p.beam, -19));
            for (int i = 0; i < 5; i++)
                a.Box(width * (i + .5f) / 5, .04f, 0, width / 5 - .009f, height, .12f, Shade(p.beam, (i % 3) * 5));
            for (int face = -1; face <= 1; face += 2)
            {
                a.Box(width * .5f, .30f, face * .066f, width, .115f, .052f, p.trim);
                a.Box(width * .5f, height - .24f, face * .066f, width, .115f, .052f, p.trim);
                a.Beam(P(.12f, .38f, face * .066f), P(width - .12f, height - .16f, face * .066f), .10f, .045f, p.trim);
            }
        }

        static void WallScaffold(Form a, float length)
        {
            float end = length * .40f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * end;
                a.Box(x, -.05f, .77f, .10f, 2.20f, .10f, Timber);
                a.Box(x, -.05f, 1.21f, .10f, 2.00f, .10f, Timber);
                a.Beam(P(x, .18f, .78f), P(-x, 1.60f, .78f), .075f, .075f, LightWood);
            }
            a.Box(0, 1.05f, .98f, length * .89f, .11f, .55f, LightWood);
            a.Box(0, 1.80f, 1.22f, length * .89f, .075f, .07f, Timber);
            for (int i = 0; i < 3; i++) a.Box(end - .35f * i, 0, 1.77f, .32f, .25f, .46f, i % 2 == 0 ? Stone : Earth);
        }
    }
}
