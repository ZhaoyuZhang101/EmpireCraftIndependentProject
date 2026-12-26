using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        /// <summary>
        /// Vegetation and perimeter features in local metres (x east, z north).
        /// The active forces lay down wheel marks, footprints and debris separately.
        /// </summary>
        internal static Mesh BattlefieldDressing(int seed, float minX, float maxX, float minZ, float maxZ, bool gunpowderField = false)
        {
            var a = new Form(false);
            var rng = new System.Random(seed);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            float w = maxX - minX, d = maxZ - minZ;
            float cx = (minX + maxX) * .5f, cz = (minZ + maxZ) * .5f;

            // Low rustic stone walls / timber rail fences framing the outer flanks (Waterloo / Total War countryside feel!)
            if (gunpowderField)
            {
                uint fenceWood = 0x6f5134u, stoneWall = 0x847e72u;
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    float fz = cz + edge * (d * 0.44f);
                    float x0 = minX + w * 0.14f, x1 = maxX - w * 0.14f;
                    int segs = 9;
                    for (int k = 0; k < segs; k++)
                    {
                        if (k == 4) continue; // Center gap for cavalry flanking sweep!
                        float sx = Mathf.Lerp(x0, x1, k / (float)segs);
                        float ex = Mathf.Lerp(x0, x1, (k + 0.88f) / (float)segs);
                        if ((k & 1) == 0)
                        {
                            // Low field stone wall
                            a.Beam(P(sx, 0.24f, fz), P(ex, 0.24f, fz), 0.36f, 0.48f, stoneWall);
                        }
                        else
                        {
                            // Rustic split-rail timber fence
                            a.Beam(P(sx, 0.52f, fz), P(ex, 0.52f, fz), 0.08f, 0.08f, fenceWood);
                            a.Beam(P(sx, 0.28f, fz), P(ex, 0.28f, fz), 0.08f, 0.08f, fenceWood);
                            a.Beam(P(sx, 0f, fz), P(sx, 0.68f, fz), 0.10f, 0.10f, Shade(fenceWood, -14));
                            a.Beam(P(ex, 0f, fz), P(ex, 0.68f, fz), 0.10f, 0.10f, Shade(fenceWood, -14));
                        }
                    }
                }
            }

            // Scattered field stones
            int rocks = Mathf.Clamp(Mathf.RoundToInt(w * d / 135f), 16, 72);
            for (int i = 0; i < rocks; i++)
            {
                float rx = R(minX, maxX), rz = R(minZ, maxZ);
                float s = R(.14f, .52f);
                uint stone = rng.NextDouble() < .5 ? 0x7d7a72u : 0x8f8a7eu;
                a.Round(rx, -.05f, rz, s, s * R(.65f, 1f), s * R(.45f, .8f), R(.35f, .7f), stone, 5 + rng.Next(2));
                if (s > .3f) a.Round(rx + s * .7f, -.03f, rz + s * .3f, s * .45f, s * .4f, s * .35f, .5f, Shade(stone, -12), 5);
            }

            // Two-sided grass tufts & wildflowers for meadow texture at close zoom
            uint[] blades = { 0x497338u, 0x7b9643u, 0x496330u, 0x8f9c51u, 0xb7ad6au };
            int tufts = Mathf.Clamp(Mathf.RoundToInt(w * d / 4.4f), 190, 1690);
            for (int i = 0; i < tufts; i++)
            {
                float tx = R(minX - 6f, maxX + 6f), tz = R(minZ - 6f, maxZ + 6f);
                float meadow = Mathf.PerlinNoise(tx*.17f+31,tz*.23f+71);
                if(meadow<.36f)continue;
                int n = 3 + rng.Next(3);
                for (int b = 0; b < n; b++)
                {
                    float ang = R(0f, Mathf.PI * 2f);
                    float h = R(.12f, .36f);
                    float lean = R(.05f, .18f);
                    var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    var side = new Vector3(-dir.z, 0f, dir.x) * R(.032f, .063f);
                    var root = new Vector3(tx + dir.x * .05f, 0f, tz + dir.z * .05f);
                    var tip = root + Vector3.up * h + dir * lean;
                    uint col = blades[rng.Next(blades.Length)];
                    a.Tri(root - side, root + side, tip, Vector3.Cross(side, Vector3.up), col);
                    a.Tri(root + side, root - side, tip, -Vector3.Cross(side, Vector3.up), Shade(col, -10));
                }
                if (rng.NextDouble() < .045)
                {
                    uint petal = rng.NextDouble() < .5 ? 0xf2d04au : 0xf4efe2u;
                    a.Round(tx + .08f, .17f, tz, .04f, .04f, .03f, .6f, petal, 5);
                }
            }

            return a.Finish("Battlefield ground dressing");
        }
    }
}
