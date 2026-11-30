using UnityEngine;

namespace Orbis.Flat
{
    // Metres on the same east/north chart as buildings, beds, workers and the A* grid.
    internal sealed class TownFortifications
    {
        internal const int Sides = 4, SectionsPerSide = 5, SectionCount = Sides * SectionsPerSide;
        internal const float SecondsPerSection = 6f, TotalWork = SectionCount * SecondsPerSection;
        internal const int MaxTier = 3;
        internal const float TierTwoWork = 180f, TierThreeWork = 240f, AllUpgradeWork = TierTwoWork + TierThreeWork;
        internal const float GateTravelSeconds = .64f;
        internal const float GateHalf = 2.28f, PortalHalf = 1.44f, WallHalfDepth = .33f;
        const float ResidentRadius = .18f, SolidAt = .40f;
        internal static readonly string[] GateNames = { "南门", "东门", "北门", "西门" };
        static readonly TownFortifications urban = new TownFortifications(false), rural = new TownFortifications(true);

        internal readonly struct Section
        {
            internal readonly Vector2 Center, Inward, Tangent;
            internal readonly float Length, Yaw;
            internal readonly int Side;
            internal readonly bool Gate;

            internal Section(Vector2 center, Vector2 inward, Vector2 tangent, float length, int side, bool gate)
            {
                Center = center; Inward = inward; Tangent = tangent;
                Length = length; Side = side; Gate = gate; Yaw = -side * 90f;
            }
        }

        readonly struct Barrier
        {
            internal readonly Rect Bounds;
            internal readonly uint Bit;

            internal Barrier(Section section, float left, float right, float front, float back, uint bit)
            {
                var a = section.Center + section.Tangent * left + section.Inward * front;
                var b = section.Center + section.Tangent * right + section.Inward * back;
                var lo = Vector2.Min(a, b) - Vector2.one * ResidentRadius;
                var hi = Vector2.Max(a, b) + Vector2.one * ResidentRadius;
                Bounds = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
                Bit = bit;
            }
        }

        internal readonly Section[] Sections = new Section[SectionCount];
        readonly Barrier[] barriers = new Barrier[SectionCount + 5 * Sides];
        readonly Vector2 inner, outer;
        internal readonly float SouthLane;
        internal static TownFortifications For(bool village) => village ? rural : urban;
        internal static int GateSection(int side) => side * SectionsPerSide + 2;
        internal static uint DoorBit(int side) => 1u << (SectionCount + side);
        static uint FoldedLeafBit(int side) => 1u << (SectionCount + Sides + side);
        static uint SweepBit(int side) => 1u << (SectionCount + 2 * Sides + side);
        internal static float Progress(float work, int section) => Mathf.Clamp01(work / SecondsPerSection - section);

        TownFortifications(bool village)
        {
            // The full foundation stays within the existing river/sea-surveyed rectangle.
            // A clear apron remains outside the ring, within the original A* grid on all four sides.
            var survey = EmpireCraft.Core.SettlementGround.PlotHalfExtents(village);
            float inset = village ? .34f : .38f, curtainDepth = village ? .28f : WallHalfDepth;
            float east = (float)survey.East - inset, north = (float)survey.North - inset;
            outer = new Vector2(east, north) + Vector2.one * (WallHalfDepth + ResidentRadius);
            inner = new Vector2(east, north) - Vector2.one * (PortalHalf + ResidentRadius);
            SouthLane = -north + WallHalfDepth + ResidentRadius + .13f;
            int barrier = 0;
            for (int side = 0; side < Sides; side++)
            {
                var inward = side == 0 ? Vector2.up : side == 1 ? Vector2.left : side == 2 ? Vector2.down : Vector2.right;
                var tangent = new Vector2(inward.y, -inward.x);
                var center = -inward * (side % 2 == 0 ? north : east);
                float half = side % 2 == 0 ? east : north;
                // The village's east gate joins the cross-street south of the granary rack.
                // The north gate meets the lane between the back of the cottage and the granary.
                float gateOffset = village && side == 1 ? -1.35f : village && side == 2 ? -3f : 0;
                float leftPost = gateOffset - GateHalf, rightPost = gateOffset + GateHalf;
                float[] joins = { -half, (leftPost - half) * .5f, leftPost, rightPost, (half + rightPost) * .5f, half };
                for (int j = 0; j < SectionsPerSide; j++)
                {
                    int i = side * SectionsPerSide + j;
                    float length = joins[j + 1] - joins[j];
                    var section = Sections[i] = new Section(center + tangent * ((joins[j] + joins[j + 1]) * .5f),
                        inward, tangent, length, side, j == 2);
                    if (section.Gate)
                    {
                        // Open leaves fold back beside the piers, leaving the central channel clear.
                        barriers[barrier++] = new Barrier(section, -GateHalf, -PortalHalf, -WallHalfDepth, WallHalfDepth, 1u << i);
                        barriers[barrier++] = new Barrier(section, PortalHalf, GateHalf, -WallHalfDepth, WallHalfDepth, 1u << i);
                        barriers[barrier++] = new Barrier(section, -PortalHalf - .07f, -PortalHalf + .07f, 0, PortalHalf, FoldedLeafBit(side));
                        barriers[barrier++] = new Barrier(section, PortalHalf - .07f, PortalHalf + .07f, 0, PortalHalf, FoldedLeafBit(side));
                        barriers[barrier++] = new Barrier(section, -PortalHalf, PortalHalf, -.12f, .12f, DoorBit(side));
                        barriers[barrier++] = new Barrier(section, -PortalHalf, PortalHalf, -.12f, PortalHalf, SweepBit(side));
                    }
                    else barriers[barrier++] = new Barrier(section, -length * .5f, length * .5f,
                        -curtainDepth, curtainDepth, 1u << i);
                }
            }
        }

        internal static uint BlockMask(float work, byte closed, byte moving = 0)
        {
            // One mask covers independently operable doorways and raised masonry, including overlapping corners.
            int solid = Mathf.Clamp(Mathf.FloorToInt(work / SecondsPerSection + 1 - SolidAt), 0, SectionCount);
            int barred = closed | moving;
            uint result = ((1u << solid) - 1u) | ((uint)barred << SectionCount);
            for (int side = 0; side < Sides; side++)
            {
                if ((barred & (1 << side)) != 0) result |= SweepBit(side);
                else if (Progress(work, GateSection(side)) >= 1) result |= FoldedLeafBit(side);
            }
            return result;
        }

        internal bool ClearOfPerimeter(Rect footing)
        {
            foreach (var barrier in barriers) if (barrier.Bounds.Overlaps(footing)) return false;
            return true;
        }

        internal uint Intersections(Vector2 a, Vector2 b, uint active)
        {
            if (active == 0) return 0;
            var lo = Vector2.Min(a, b); var hi = Vector2.Max(a, b);
            if (lo.x > -inner.x && hi.x < inner.x && lo.y > -inner.y && hi.y < inner.y ||
                lo.x > outer.x || hi.x < -outer.x || lo.y > outer.y || hi.y < -outer.y) return 0;
            var delta = b - a;
            uint hits = 0;
            foreach (var barrier in barriers)
            {
                if ((active & barrier.Bit) == 0 || (hits & barrier.Bit) != 0) continue;
                if (Intersects(barrier.Bounds, a, delta, lo, hi)) hits |= barrier.Bit;
            }
            return hits;
        }

        // Inclusive slab test prevents both diagonal corner cuts and interaction through the face of a wall.
        internal static bool Intersects(Rect box, Vector2 a, Vector2 delta, Vector2 lo, Vector2 hi)
        {
            if (hi.x < box.xMin || lo.x > box.xMax || hi.y < box.yMin || lo.y > box.yMax) return false;
            float enter = 0, leave = 1;
            return Overlap(box.xMin, box.xMax, a.x, delta.x, ref enter, ref leave)
                && Overlap(box.yMin, box.yMax, a.y, delta.y, ref enter, ref leave);
        }

        static bool Overlap(float low, float high, float origin, float delta, ref float enter, ref float leave)
        {
            if (Mathf.Abs(delta) < .00001f) return origin >= low && origin <= high;
            float a = (low - origin) / delta, b = (high - origin) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            leave = Mathf.Min(leave, Mathf.Max(a, b));
            return enter <= leave;
        }
    }
}
