using System;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Terrain-adaptive organic city wall rings. A closed counter-clockwise outline (sampled uniformly in
    /// polar angle, sample 0 at θ = 0 / due east) is converted into the same 4 sides × 5 sections API used
    /// by every wall consumer: gates stay centred on the four cardinal radials, corners sit on the diagonals,
    /// and each curtain section is the straight chord between consecutive joints of the curved outline.
    /// </summary>
    internal sealed partial class TownFortifications
    {
        internal readonly Vector2[] Outline;   // dense CCW polygon (null = legacy axis-aligned rectangle)
        readonly float[] outlineRadius;         // radius per polar sample (Outline[i] = dir(i) * radius[i])
        float OutlineArea;

        internal bool IsOrganic => Outline != null;

        /// <summary>Radius of the outline along polar angle θ (radians), linearly interpolated.</summary>
        internal float RadiusAt(float theta)
        {
            if (outlineRadius == null)
            {
                // Ray/rectangle distance for the legacy layout.
                float c = Mathf.Abs(Mathf.Cos(theta)), s = Mathf.Abs(Mathf.Sin(theta));
                float tx = c > 1e-5f ? HalfEast / c : float.MaxValue;
                float ty = s > 1e-5f ? HalfNorth / s : float.MaxValue;
                return Mathf.Min(tx, ty);
            }
            int n = outlineRadius.Length;
            float u = Mathf.Repeat(theta / (Mathf.PI * 2f), 1f) * n;
            int i0 = Mathf.FloorToInt(u) % n;
            int i1 = (i0 + 1) % n;
            return Mathf.Lerp(outlineRadius[i0], outlineRadius[i1], u - Mathf.Floor(u));
        }

        internal bool OutlineContains(Vector2 p, float inset = 0f)
        {
            if (Outline == null) return Mathf.Abs(p.x) < HalfEast - inset && Mathf.Abs(p.y) < HalfNorth - inset;
            float r = p.magnitude;
            if (r < 1e-4f) return true;
            return r < RadiusAt(Mathf.Atan2(p.y, p.x)) - inset;
        }

        /// <summary>Builds an organic ring from per-sample radii (sample i at θ = 2πi/n, n divisible by 8).</summary>
        internal static TownFortifications FromRadii(float[] radii, int ringIndex) => new TownFortifications(radii, ringIndex);

        TownFortifications(float[] radii, int ringIndex)
        {
            int n = radii.Length;
            RingIndex = ringIndex;
            outlineRadius = (float[])radii.Clone();
            Outline = new Vector2[n];
            float maxX = 0f, maxY = 0f, minR = float.MaxValue, area = 0f;
            for (int i = 0; i < n; i++)
            {
                float th = i * Mathf.PI * 2f / n;
                Outline[i] = new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * radii[i];
                maxX = Mathf.Max(maxX, Mathf.Abs(Outline[i].x));
                maxY = Mathf.Max(maxY, Mathf.Abs(Outline[i].y));
                minR = Mathf.Min(minR, radii[i]);
            }
            for (int i = 0; i < n; i++)
            {
                var a = Outline[i]; var b = Outline[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
            }
            OutlineArea = Mathf.Abs(area) * .5f;
            HalfEast = maxX;
            HalfNorth = maxY;
            outer = new Vector2(maxX, maxY) + Vector2.one * (WallHalfDepth + ResidentRadius + .5f);
            float box = Mathf.Max(0f, minR * .70f - (PortalHalf + ResidentRadius));
            inner = new Vector2(box, box);
            SouthLane = -RadiusAt(-Mathf.PI * .5f) + WallHalfDepth + ResidentRadius + .13f;

            // Arc-length parameterisation of the closed outline, starting at sample 0 (east).
            var cumulative = new float[n + 1];
            for (int i = 0; i < n; i++) cumulative[i + 1] = cumulative[i] + (Outline[(i + 1) % n] - Outline[i]).magnitude;
            float total = cumulative[n];

            float ArcAtSample(float sample) => cumulative[Mathf.Clamp(Mathf.FloorToInt(sample), 0, n)]
                + (Outline[(Mathf.FloorToInt(sample) + 1) % n] - Outline[Mathf.FloorToInt(sample) % n]).magnitude * (sample - Mathf.Floor(sample));
            Vector2 PointAtArc(float s)
            {
                s = Mathf.Repeat(s, total);
                int lo = 0, hi = n;
                while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (cumulative[mid] <= s) lo = mid; else hi = mid; }
                float seg = cumulative[lo + 1] - cumulative[lo];
                float t = seg > 1e-6f ? (s - cumulative[lo]) / seg : 0f;
                return Vector2.Lerp(Outline[lo], Outline[(lo + 1) % n], t);
            }

            // Cardinal gate & diagonal corner arc positions (sample index = angle fraction × n).
            float[] gateArc = new float[Sides];
            float[] cornerArc = new float[Sides];
            for (int side = 0; side < Sides; side++)
            {
                // side 0 = south (θ = 270°), 1 = east (0°), 2 = north (90°), 3 = west (180°)
                float gateFrac = side == 0 ? .75f : side == 1 ? 0f : side == 2 ? .25f : .5f;
                gateArc[side] = ArcAtSample(gateFrac * n);
                // Corner preceding this side's gate (CCW): SW, SE, NE, NW
                float cornerFrac = side == 0 ? .625f : side == 1 ? .875f : side == 2 ? .125f : .375f;
                cornerArc[side] = ArcAtSample(cornerFrac * n);
                Corners[side] = PointAtArc(cornerArc[side]);
            }

            float Forward(float from, float to) { float d = to - from; while (d < 0f) d += total; return d; }

            var joints = new Vector2[Sides][];
            for (int side = 0; side < Sides; side++)
            {
                float c0 = cornerArc[side];
                float g = c0 + Forward(c0, gateArc[side]);
                float c1 = c0 + Forward(c0, cornerArc[(side + 1) % Sides]);
                // Keep gate piers strictly between the two corners even on sharply indented coastal coves.
                float maxLeft = Mathf.Max(.4f, (g - c0) * .45f);
                float maxRight = Mathf.Max(.4f, (c1 - g) * .45f);
                float lp = g - Mathf.Min(GateHalf, maxLeft);
                float rp = g + Mathf.Min(GateHalf, maxRight);
                joints[side] = new[]
                {
                    PointAtArc(c0), PointAtArc((c0 + lp) * .5f), PointAtArc(lp),
                    PointAtArc(rp), PointAtArc((rp + c1) * .5f), PointAtArc(c1)
                };
            }
            BuildSections(joints, WallHalfDepth);
        }
    }
}
