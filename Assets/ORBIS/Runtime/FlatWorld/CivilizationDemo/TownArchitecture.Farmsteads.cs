using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Dictionary<(FarmCrop, int, int, int), Mesh> farmMeshes = new Dictionary<(FarmCrop, int, int, int), Mesh>();

        /// <summary>
        /// Farm field art in local metres (width along X, depth along Z, +Z toward the city):
        /// part 0 = ground (soil / paddy water & bunds / orchard grass, furrows, fence or bunds, haystacks),
        /// part 1 = growing crop (scaled in height by the season), part 2 = ripe heads / fruit.
        /// </summary>
        internal static Mesh FarmFieldMesh(FarmCrop crop, float width, float depth, int part)
        {
            int wq = Mathf.RoundToInt(width * 2f), dq = Mathf.RoundToInt(depth * 2f);
            var key = (crop, wq, dq, part);
            if (farmMeshes.TryGetValue(key, out var cached) && cached) return cached;
            float w = wq * .5f, d = dq * .5f;
            var a = new Form(false);
            switch (part)
            {
                case 0: FarmGround(a, crop, w, d); break;
                case 1: FarmCropGrowth(a, crop, w, d, false); break;
                default: FarmCropGrowth(a, crop, w, d, true); break;
            }
            return farmMeshes[key] = a.Finish($"Farm {crop} {w}x{d} part{part}");
        }

        static void FarmGround(Form a, FarmCrop crop, float w, float d)
        {
            switch (crop)
            {
                case FarmCrop.RicePaddy:
                    // Flooded terraces: earthen bunds around reflective water split into two paddies
                    a.Box(0, -.02f, 0, w + .5f, .04f, d + .5f, 0x6e5434);
                    a.Box(0, .005f, 0, w, .02f, d, 0x6f9c92);
                    a.Box(0, .012f, 0, w * .92f, .012f, d * .9f, 0x86b2a6);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        a.Box(s * (w * .5f + .12f), 0, 0, .26f, .16f, d + .5f, 0x7d6140);
                        a.Box(0, 0, s * (d * .5f + .12f), w + .5f, .16f, .26f, 0x7d6140);
                    }
                    a.Box(0, 0, 0, .22f, .14f, d, 0x7d6140);
                    break;
                case FarmCrop.Orchard:
                    a.Box(0, -.02f, 0, w + .4f, .04f, d + .4f, 0x5d7a35);
                    for (int i = 0; i < 6; i++)
                        a.Box(-w * .5f + w * (i + .5f) / 6f, .005f, 0, w / 6f - .25f, .02f, d - .2f, Shade(0x6b8a3d, (i & 1) * 8));
                    FarmFence(a, w, d);
                    break;
                default:
                {
                    uint soil = crop == FarmCrop.Vegetables ? 0x4e3826u : 0x6b4a2fu;
                    a.Box(0, -.02f, 0, w + .3f, .04f, d + .3f, soil);
                    int rows = Mathf.Max(4, Mathf.RoundToInt(d / .5f));
                    for (int r = 0; r < rows; r++)
                    {
                        float z = -d * .5f + d * (r + .5f) / rows;
                        a.Box(0, .01f, z, w - .3f, .06f, d / rows * .55f, Shade(soil, 16 + (r & 1) * 6)); // raised ridge
                    }
                    FarmFence(a, w, d);
                    break;
                }
            }
            // Two haystacks & a tool shed at the city-side corner (toward the farmhouse)
            float hx = w * .5f - .6f, hz = d * .5f + .9f;
            a.Round(hx, 0, hz, .42f, .42f, .55f, .85f, 0xc9a65a, 10);
            a.Round(hx, .55f, hz, .37f, .37f, .32f, .05f, 0xd8b768, 10);
            a.Round(hx - .95f, 0, hz + .15f, .34f, .34f, .45f, .85f, 0xbf9d52, 10);
            a.Round(hx - .95f, .45f, hz + .15f, .30f, .30f, .26f, .05f, 0xd1b062, 10);
        }

        static void FarmFence(Form a, float w, float d)
        {
            const uint post = 0x6a4a2e, rail = 0x8a6a44;
            int nx = Mathf.Max(2, Mathf.RoundToInt(w / 1.25f)), nz = Mathf.Max(2, Mathf.RoundToInt(d / 1.25f));
            float hw = w * .5f + .18f, hd = d * .5f + .18f;
            for (int i = 0; i <= nx; i++)
            {
                float x = -hw + 2f * hw * i / nx;
                a.Box(x, 0, -hd, .07f, .62f, .07f, post);
                if (i < nx / 2 - 1 || i > nx / 2 + 1) a.Box(x, 0, hd, .07f, .62f, .07f, post); // gate gap on city side
            }
            for (int i = 1; i < nz; i++)
            {
                float z = -hd + 2f * hd * i / nz;
                a.Box(-hw, 0, z, .07f, .62f, .07f, post);
                a.Box(hw, 0, z, .07f, .62f, .07f, post);
            }
            foreach (float y in new[] { .26f, .50f })
            {
                a.Box(0, y, -hd, 2f * hw, .045f, .045f, rail);
                a.Box(-hw, y, 0, .045f, .045f, 2f * hd, rail);
                a.Box(hw, y, 0, .045f, .045f, 2f * hd, rail);
                float gx = 2f * hw * (nx / 2 - 1) / nx;
                a.Box(-hw + gx * .5f, y, hd, gx, .045f, .045f, rail);
                a.Box(hw - gx * .5f, y, hd, gx, .045f, .045f, rail);
            }
        }

        static void FarmCropGrowth(Form a, FarmCrop crop, float w, float d, bool ripe)
        {
            switch (crop)
            {
                case FarmCrop.Wheat:
                case FarmCrop.RicePaddy:
                {
                    bool rice = crop == FarmCrop.RicePaddy;
                    int rows = Mathf.Max(4, Mathf.RoundToInt(d / (rice ? .55f : .5f)));
                    int cols = Mathf.Max(6, Mathf.RoundToInt(w / (rice ? .5f : .42f)));
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < cols; c++)
                        {
                            float x = -w * .5f + w * (c + .5f) / cols + .05f * Mathf.Sin(r * 3.1f + c);
                            float z = -d * .5f + d * (r + .5f) / rows;
                            float h = (rice ? .46f : .68f) + .09f * Mathf.Sin(r * 1.7f + c * 2.3f);
                            var root = P(x, .04f, z);
                            var tip = P(x + .05f * Mathf.Sin(c), h, z + .03f);
                            if (!ripe)
                            {
                                uint g = rice ? 0x6fb848u : 0x99a845u;
                                a.Beam(root, tip, .062f, .036f, Shade(g, (r + c) % 3 * 7));
                                a.Beam(P(x, .14f, z), P(x - .12f, h * .76f, z + .03f), .048f, .018f, Shade(g, -10));
                            }
                            else
                            {
                                uint ear = rice ? 0xe4cd62u : 0xe6be54u;
                                a.Beam(tip, tip + P(.04f, .18f, .02f), .072f, .052f, Shade(ear, (r + c) % 3 * 8));
                            }
                        }
                    break;
                }
                case FarmCrop.Vegetables:
                {
                    int rows = Mathf.Max(4, Mathf.RoundToInt(d / .5f));
                    int cols = Mathf.Max(5, Mathf.RoundToInt(w / .55f));
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < cols; c++)
                        {
                            float x = -w * .5f + w * (c + .5f) / cols, z = -d * .5f + d * (r + .5f) / rows;
                            int kind = r % 3;
                            if (!ripe)
                            {
                                uint leaf = kind == 0 ? 0x6f9a3eu : kind == 1 ? 0x4f7e3au : 0x85a44au;
                                a.Round(x, .05f, z, .17f, .17f, .16f, .55f, leaf, 7);
                                a.Round(x, .19f, z, .11f, .11f, .07f, .3f, Shade(leaf, 12), 6);
                            }
                            else if ((r + c) % 2 == 0)
                            {
                                uint fruit = kind == 0 ? 0xd77a2au : kind == 1 ? 0x6a3a6eu : 0xc84a36u; // pumpkin, aubergine, pepper
                                a.Round(x + .08f, .06f, z + .06f, .09f, .09f, .10f, .7f, fruit, 6);
                            }
                        }
                    break;
                }
                default: // Orchard
                {
                    int cols = Mathf.Max(2, Mathf.RoundToInt(w / 2.1f)), rows = Mathf.Max(2, Mathf.RoundToInt(d / 2.1f));
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < cols; c++)
                        {
                            float x = -w * .5f + w * (c + .5f) / cols, z = -d * .5f + d * (r + .5f) / rows;
                            if (!ripe)
                            {
                                a.Round(x, 0, z, .09f, .09f, .95f, .75f, 0x6b4a30, 6);
                                a.Round(x, .78f, z, .62f, .62f, .55f, 1.05f, Shade(0x4f7a34, (r + c) % 3 * 6), 9);
                                a.Round(x, 1.30f, z, .58f, .58f, .38f, .25f, Shade(0x5f8a3c, (r + c) % 2 * 6), 9);
                            }
                            else
                                for (int k = 0; k < 6; k++)
                                {
                                    float ang = k * 1.05f + r + c;
                                    a.Round(x + Mathf.Cos(ang) * .52f, .95f + (k % 3) * .18f, z + Mathf.Sin(ang) * .52f, .07f, .07f, .08f, .7f,
                                        (k & 1) == 0 ? 0xd8462eu : 0xe8a032u, 6);
                                }
                        }
                    break;
                }
            }
        }
    }
}
