using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        /// <summary>
        /// Total War-style battlefield ground dressing built in local metres (x = east, z = north):
        /// trampled earth patches with soft concentric grass-to-mud falloff, churned march lanes between
        /// the two battle lines, scattered rocks, two-sided grass tufts, wildflowers and fallen battle debris.
        /// </summary>
        internal static Mesh BattlefieldDressing(int seed, float minX, float maxX, float minZ, float maxZ, bool gunpowderField = false)
        {
            var a = new Form(false);
            var rng = new System.Random(seed);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            float w = maxX - minX, d = maxZ - minZ;
            float cx = (minX + maxX) * .5f, cz = (minZ + maxZ) * .5f;

            // Subtle earthy battleground turf & dirt scuffs (single-layer flat organic shapes — ZERO concentric bullseye rings!)
            uint[] turfScuffs = { 0x456e30u, 0x526b32u, 0x5e6434u, 0x695d38u, 0x594e31u };

            // 1. Subtle trampled meadow wear patches (flat organic single-tone patches so they blend smoothly into terrain)
            int patches = Mathf.Clamp(Mathf.RoundToInt(w * d / 140f), 18, 72);
            for (int i = 0; i < patches; i++)
            {
                float px = R(minX, maxX), pz = R(minZ, maxZ);
                if (rng.NextDouble() < .45) { px = Mathf.Lerp(px, cx, .55f); pz = Mathf.Lerp(pz, cz, .35f); }
                float rad = R(.55f, 1.35f);
                float stretch = R(.48f, .88f);
                float rot = R(0f, Mathf.PI);
                uint col = turfScuffs[rng.Next(turfScuffs.Length)];
                FlatScuff(a, rng, px, pz, rad, stretch, rot, col);
            }

            // 2. Subtle dirt wagon/boot march tracks between the two battle lines
            for (int lane = -1; lane <= 1; lane += 2)
            {
                float lz = cz + lane * d * R(.15f, .24f);
                int steps = Mathf.Max(10, Mathf.RoundToInt(w / 2.6f));
                for (int s = 0; s < steps; s++)
                {
                    float t = (s + .5f) / steps;
                    float lx = Mathf.Lerp(minX + 5f, maxX - 5f, t) + R(-.35f, .35f);
                    float wob = Mathf.Sin(t * 6f + lane) * 1.0f + R(-.35f, .35f);
                    FlatScuff(a, rng, lx, lz + wob, R(.40f, .72f), R(.32f, .52f), R(-.25f, .25f), 0x5f5534u);
                }
            }

            // 3. Low rustic stone walls / timber rail fences framing the outer flanks (Waterloo / Total War countryside feel!)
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

            // 4. Scattered field stones
            int rocks = Mathf.Clamp(Mathf.RoundToInt(w * d / 135f), 16, 72);
            for (int i = 0; i < rocks; i++)
            {
                float rx = R(minX, maxX), rz = R(minZ, maxZ);
                float s = R(.14f, .52f);
                uint stone = rng.NextDouble() < .5 ? 0x7d7a72u : 0x8f8a7eu;
                a.Round(rx, -.05f, rz, s, s * R(.65f, 1f), s * R(.45f, .8f), R(.35f, .7f), stone, 5 + rng.Next(2));
                if (s > .3f) a.Round(rx + s * .7f, -.03f, rz + s * .3f, s * .45f, s * .4f, s * .35f, .5f, Shade(stone, -12), 5);
            }

            // 5. Two-sided grass tufts & wildflowers for meadow texture at close zoom
            uint[] blades = { 0x4f8a2eu, 0x67a03au, 0x3e7a28u, 0x8aa84au, 0xa89a50u };
            int tufts = Mathf.Clamp(Mathf.RoundToInt(w * d / 11f), 140, 820);
            for (int i = 0; i < tufts; i++)
            {
                float tx = R(minX - 6f, maxX + 6f), tz = R(minZ - 6f, maxZ + 6f);
                int n = 3 + rng.Next(3);
                for (int b = 0; b < n; b++)
                {
                    float ang = R(0f, Mathf.PI * 2f);
                    float h = R(.28f, .64f);
                    float lean = R(.05f, .18f);
                    var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    var side = new Vector3(-dir.z, 0f, dir.x) * R(.025f, .045f);
                    var root = new Vector3(tx + dir.x * .05f, 0f, tz + dir.z * .05f);
                    var tip = root + Vector3.up * h + dir * lean;
                    uint col = blades[rng.Next(blades.Length)];
                    a.Tri(root - side, root + side, tip, Vector3.Cross(side, Vector3.up), col);
                    a.Tri(root - side, root + side, tip, -Vector3.Cross(side, Vector3.up), Shade(col, -10));
                }
                if (rng.NextDouble() < .12)
                {
                    uint petal = rng.NextDouble() < .5 ? 0xf2d04au : 0xf4efe2u;
                    a.Round(tx + .08f, .28f, tz, .04f, .04f, .03f, .6f, petal, 5);
                }
            }

            // 6. Fallen battle debris near the clash line: broken spears/muskets & shields/wheels
            int debris = Mathf.Clamp(Mathf.RoundToInt(w / 6f), 6, 18);
            for (int i = 0; i < debris; i++)
            {
                float dx = Mathf.Lerp(R(minX, maxX), cx, .6f), dz = R(minZ + 3f, maxZ - 3f);
                if (rng.NextDouble() < .65 || gunpowderField)
                {
                    float ang = R(0f, Mathf.PI);
                    float len = R(.9f, 1.6f);
                    var dirv = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    var p0 = new Vector3(dx, .03f, dz) - dirv * len * .5f;
                    var p1 = p0 + dirv * len;
                    a.Beam(p0, p1, .045f, .045f, 0x6e4c30u);
                    if (rng.NextDouble() < .6) a.Beam(p1, p1 + dirv * .22f, .05f, .02f, 0xb8bec6u);
                }
                else
                {
                    uint face = rng.NextDouble() < .5 ? 0x8f2a24u : 0x2f4f86u;
                    a.Round(dx, 0f, dz, .32f, .32f, .045f, .92f, Shade(face, -20), 10);
                    a.Round(dx, .045f, dz, .27f, .27f, .02f, .9f, face, 10);
                    a.Round(dx, .06f, dz, .07f, .07f, .03f, .6f, Gold, 6);
                }
            }

            return a.Finish("Battlefield ground dressing");
        }

        static void FlatScuff(Form a, System.Random rng, float x, float z, float rad, float stretch, float rot, uint col)
        {
            const int sides = 10;
            float[] jitter = new float[sides];
            for (int k = 0; k < sides; k++) jitter[k] = .76f + (float)rng.NextDouble() * .44f;
            float cr = Mathf.Cos(rot), sr = Mathf.Sin(rot);
            const float y = .012f;
            var center = new Vector3(x, y, z);
            for (int k = 0; k < sides; k++)
            {
                int k1 = (k + 1) % sides;
                Vector3 Pt(int idx)
                {
                    float ang = idx * Mathf.PI * 2f / sides;
                    float lx = Mathf.Cos(ang) * rad * jitter[idx];
                    float lz = Mathf.Sin(ang) * rad * jitter[idx] * stretch;
                    return new Vector3(x + lx * cr - lz * sr, y, z + lx * sr + lz * cr);
                }
                a.Tri(center, Pt(k), Pt(k1), Vector3.up, col);
            }
        }
    }
}
