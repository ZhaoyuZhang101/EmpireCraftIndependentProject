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
        internal static Mesh BattlefieldDressing(int seed, float minX, float maxX, float minZ, float maxZ)
        {
            var a = new Form(false);
            var rng = new System.Random(seed);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            float w = maxX - minX, d = maxZ - minZ;
            float cx = (minX + maxX) * .5f, cz = (minZ + maxZ) * .5f;

            // Colours tuned darker than raw terrain because the lit shader brightens up-facing ground ~10%
            uint[] grassRing = { 0x245c20u, 0x34561eu, 0x4a4c1cu, 0x58441cu, 0x4e3818u };

            // 1. Trampled earth patches (small irregular blobs fading from dark grass to churned mud)
            int patches = Mathf.Clamp(Mathf.RoundToInt(w * d / 70f), 24, 110);
            for (int i = 0; i < patches; i++)
            {
                float px = R(minX, maxX), pz = R(minZ, maxZ);
                // Bias toward the clash centre where armies meet
                if (rng.NextDouble() < .45) { px = Mathf.Lerp(px, cx, .55f); pz = Mathf.Lerp(pz, cz, .35f); }
                float rad = R(.55f, 1.6f);
                float stretch = R(.45f, .9f);
                float rot = R(0f, Mathf.PI);
                MudBlob(a, rng, px, pz, rad, stretch, rot, grassRing);
            }

            // 2. Churned march lanes: chains of small hoof/boot-trodden scuffs running between the battle lines
            for (int lane = -1; lane <= 1; lane += 2)
            {
                float lz = cz + lane * d * R(.12f, .22f);
                int steps = Mathf.Max(10, Mathf.RoundToInt(w / 1.4f));
                for (int s = 0; s < steps; s++)
                {
                    float t = (s + .5f) / steps;
                    float lx = Mathf.Lerp(minX + 4f, maxX - 4f, t) + R(-.4f, .4f);
                    float wob = Mathf.Sin(t * 9f + lane) * 1.1f + R(-.5f, .5f);
                    MudBlob(a, rng, lx, lz + wob, R(.45f, .85f), R(.4f, .65f), R(-.4f, .4f), grassRing, 1);
                }
            }

            // 3. Scattered field stones
            int rocks = Mathf.Clamp(Mathf.RoundToInt(w * d / 120f), 14, 60);
            for (int i = 0; i < rocks; i++)
            {
                float rx = R(minX, maxX), rz = R(minZ, maxZ);
                float s = R(.12f, .48f);
                uint stone = rng.NextDouble() < .5 ? 0x7d7a72u : 0x8f8a7eu;
                a.Round(rx, -.05f, rz, s, s * R(.65f, 1f), s * R(.45f, .8f), R(.35f, .7f), stone, 5 + rng.Next(2));
                if (s > .3f) a.Round(rx + s * .7f, -.03f, rz + s * .3f, s * .45f, s * .4f, s * .35f, .5f, Shade(stone, -12), 5);
            }

            // 4. Two-sided grass tufts & wildflowers for meadow texture at close zoom
            uint[] blades = { 0x4f8a2eu, 0x67a03au, 0x3e7a28u, 0x8aa84au, 0xa89a50u };
            int tufts = Mathf.Clamp(Mathf.RoundToInt(w * d / 9f), 120, 720);
            for (int i = 0; i < tufts; i++)
            {
                float tx = R(minX - 6f, maxX + 6f), tz = R(minZ - 6f, maxZ + 6f);
                int n = 3 + rng.Next(3);
                for (int b = 0; b < n; b++)
                {
                    float ang = R(0f, Mathf.PI * 2f);
                    float h = R(.28f, .66f);
                    float lean = R(.05f, .18f);
                    var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    var side = new Vector3(-dir.z, 0f, dir.x) * R(.025f, .045f);
                    var root = new Vector3(tx + dir.x * .05f, 0f, tz + dir.z * .05f);
                    var tip = root + Vector3.up * h + dir * lean;
                    uint col = blades[rng.Next(blades.Length)];
                    a.Tri(root - side, root + side, tip, Vector3.Cross(side, Vector3.up), col);
                    a.Tri(root - side, root + side, tip, -Vector3.Cross(side, Vector3.up), Shade(col, -10));
                }
                if (rng.NextDouble() < .16)
                {
                    uint petal = rng.NextDouble() < .5 ? 0xf2d04au : (rng.NextDouble() < .5 ? 0xf4efe2u : 0xc85a8au);
                    a.Round(tx + .08f, .30f, tz, .045f, .045f, .03f, .6f, petal, 5);
                }
            }

            // 5. Fallen battle debris near the clash line: broken spears & dropped round shields
            int debris = Mathf.Clamp(Mathf.RoundToInt(w / 6f), 6, 18);
            for (int i = 0; i < debris; i++)
            {
                float dx = Mathf.Lerp(R(minX, maxX), cx, .6f), dz = R(minZ + 3f, maxZ - 3f);
                if (rng.NextDouble() < .6)
                {
                    float ang = R(0f, Mathf.PI);
                    float len = R(.9f, 1.8f);
                    var dirv = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    var p0 = new Vector3(dx, .03f, dz) - dirv * len * .5f;
                    var p1 = p0 + dirv * len;
                    a.Beam(p0, p1, .045f, .045f, 0x6e4c30u);
                    if (rng.NextDouble() < .5) a.Beam(p1, p1 + dirv * .18f, .07f, .02f, 0xb8bec6u);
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

        static void MudBlob(Form a, System.Random rng, float x, float z, float rad, float stretch, float rot, uint[] ring, int startRing = 0)
        {
            const int sides = 16;
            float[] jitter = new float[sides];
            for (int k = 0; k < sides; k++) jitter[k] = .70f + (float)rng.NextDouble() * .55f;
            // Smooth the jitter so blobs read as organic puddles instead of spiky stars
            for (int pass = 0; pass < 2; pass++)
            {
                var sm = new float[sides];
                for (int k = 0; k < sides; k++)
                    sm[k] = (jitter[(k + sides - 1) % sides] + jitter[k] * 2f + jitter[(k + 1) % sides]) * .25f;
                jitter = sm;
            }
            float cr = Mathf.Cos(rot), sr = Mathf.Sin(rot);
            int rings = ring.Length;
            for (int r = startRing; r < rings; r++)
            {
                float f = 1f - (r - startRing) / (float)(rings - startRing) * .78f;
                float y = .010f + r * .004f;
                uint col = ring[r];
                var center = new Vector3(x, y, z);
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    Vector3 Pt(int idx)
                    {
                        float ang = idx * Mathf.PI * 2f / sides;
                        float lx = Mathf.Cos(ang) * rad * f * jitter[idx];
                        float lz = Mathf.Sin(ang) * rad * f * jitter[idx] * stretch;
                        return new Vector3(x + lx * cr - lz * sr, y, z + lx * sr + lz * cr);
                    }
                    a.Tri(center, Pt(k), Pt(k1), Vector3.up, col);
                }
            }
        }
    }
}
