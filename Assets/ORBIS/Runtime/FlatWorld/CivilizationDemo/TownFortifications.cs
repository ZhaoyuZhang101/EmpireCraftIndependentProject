using UnityEngine;

namespace Orbis.Flat
{
    // Metres on the same east/north chart as buildings, beds, workers and the A* grid.
    internal sealed partial class TownFortifications
    {
        internal const int Sides = 4, SectionsPerSide = 5, SectionCount = Sides * SectionsPerSide;
        internal const float SecondsPerSection = 6f, TotalWork = SectionCount * SecondsPerSection;
        internal const int MaxTier = 3;
        internal const int MaxWallRings = 3;
        internal const float TierTwoWork = 180f, TierThreeWork = 240f, AllUpgradeWork = TierTwoWork + TierThreeWork;
        internal const float GateTravelSeconds = .64f;
        internal const float GateHalf = 2.28f, PortalHalf = 1.44f, WallHalfDepth = .33f;
        internal const float MiddleRingHalfEast = 28.60f, MiddleRingHalfNorth = 21.00f;
        internal const float OuterRingHalfEast = 40.40f, OuterRingHalfNorth = 30.20f;
        const float ResidentRadius = .18f, SolidAt = .40f;
        internal static readonly string[] GateNames = { "南门", "东门", "北门", "西门" };
        static readonly TownFortifications urban = new TownFortifications(false), rural = new TownFortifications(true);
        static readonly TownFortifications middleRing = new TownFortifications(false, MiddleRingHalfEast, MiddleRingHalfNorth, 1);
        static readonly TownFortifications outerRing = new TownFortifications(false, OuterRingHalfEast, OuterRingHalfNorth, 2);
        static readonly uint curtainBits = CurtainBits();

        internal readonly struct Section
        {
            internal readonly Vector2 Center, Inward, Tangent;
            internal readonly float Length, Yaw;
            internal readonly int Side;
            internal readonly bool Gate;

            internal Section(Vector2 center, Vector2 inward, Vector2 tangent, float length, int side, bool gate)
            {
                Center = center; Inward = inward; Tangent = tangent;
                Length = length; Side = side; Gate = gate;
                // Identical to -side*90 for the axis-aligned core; follows the chord for organic rings.
                Yaw = Mathf.Abs(tangent.x) > .9999f || Mathf.Abs(tangent.y) > .9999f
                    ? -side * 90f
                    : -Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
            }
        }

        readonly struct Barrier
        {
            internal readonly Rect Bounds;
            internal readonly ulong Bit;

            internal Barrier(Section section, float left, float right, float front, float back, ulong bit)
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
        internal readonly Vector2[] Corners = new Vector2[Sides];
        readonly Barrier[] barriers = new Barrier[SectionCount + 5 * Sides + 2 * (SectionCount - Sides)];
        readonly Vector2 inner, outer;
        internal readonly float HalfEast, HalfNorth, SouthLane;        internal readonly int RingIndex;
        internal float EnclosedAreaSqM => Outline != null ? OutlineArea : 4f * HalfEast * HalfNorth;
        internal static TownFortifications For(bool village) => village ? rural : urban;
        internal static TownFortifications ForRing(int ringIndex) => ringIndex switch
        {
            1 => middleRing,
            2 => outerRing,
            _ => urban
        };
        internal static float RingSecondsPerSection(int ringIndex) => ringIndex switch
        {
            1 => 8f,
            2 => 10f,
            _ => SecondsPerSection
        };
        internal static float RingTotalWork(int ringIndex) => SectionCount * RingSecondsPerSection(ringIndex);
        internal static float RingProgress(float work, int section, int ringIndex) =>
            Mathf.Clamp01(work / RingSecondsPerSection(ringIndex) - section);
        internal bool IsWithinWall(Vector2 position) => Outline != null
            ? OutlineContains(position, PortalHalf + ResidentRadius)
            : Mathf.Abs(position.x) < inner.x && Mathf.Abs(position.y) < inner.y;
        internal static int GateSection(int side) => side * SectionsPerSide + 2;
        internal static uint DoorBit(int side) => 1u << (SectionCount + side);
        static uint FoldedLeafBit(int side) => 1u << (SectionCount + Sides + side);
        static uint SweepBit(int side) => 1u << (SectionCount + 2 * Sides + side);
        internal static float Progress(float work, int section) => Mathf.Clamp01(work / SecondsPerSection - section);
        internal static float CurtainHalfDepth(bool village) => village ? .28f : WallHalfDepth;
        internal static float BreachEndWidth(float length) => Mathf.Min(.78f, length * .19f);
        internal Vector2 BreachPoint(int section, float inwardOffset) =>
            Sections[section].Center + Sections[section].Inward * inwardOffset;
        internal float BreachClearHalfWidth(int section) =>
            Sections[section].Length * .5f - BreachEndWidth(Sections[section].Length) - ResidentRadius;

        static uint CurtainBits()
        {
            uint bits = (1u << SectionCount) - 1;
            for (int side = 0; side < Sides; side++) bits &= ~(1u << GateSection(side));
            return bits;
        }

        // Low bits select full curtains and gate components. High bits select only the two surviving ends.
        internal static ulong TraversalMask(uint solid, uint breaches, float work = TotalWork) =>
            breaches == 0 ? solid : solid | ((ulong)(breaches & curtainBits & RaisedSections(work)) << 32);

        static uint RaisedSections(float work)
        {
            int count = Mathf.Clamp(Mathf.FloorToInt(work / SecondsPerSection + 1 - SolidAt), 0, SectionCount);
            return (1u << count) - 1u;
        }

        TownFortifications(bool village) : this(village,
            (float)EmpireCraft.Core.SettlementGround.PlotHalfExtents(village).East - (village ? .34f : .38f),
            (float)EmpireCraft.Core.SettlementGround.PlotHalfExtents(village).North - (village ? .34f : .38f), 0)
        { }

        TownFortifications(bool village, float east, float north, int ringIndex)
        {
            // The inner core stays within the existing river/sea-surveyed rectangle;
            // outer expansion rings (ringIndex 1 & 2) enclose the middle and outer metropolis belts.
            RingIndex = ringIndex;
            HalfEast = east;
            HalfNorth = north;
            float curtainDepth = CurtainHalfDepth(village);
            outer = new Vector2(east, north) + Vector2.one * (WallHalfDepth + ResidentRadius);
            inner = new Vector2(east, north) - Vector2.one * (PortalHalf + ResidentRadius);
            SouthLane = -north + WallHalfDepth + ResidentRadius + .13f;
            Corners[0] = new Vector2(-east, -north);
            Corners[1] = new Vector2(east, -north);
            Corners[2] = new Vector2(east, north);
            Corners[3] = new Vector2(-east, north);
            var joints = new Vector2[Sides][];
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
                joints[side] = new Vector2[joins.Length];
                for (int k = 0; k < joins.Length; k++) joints[side][k] = center + tangent * joins[k];
            }
            BuildSections(joints, curtainDepth);
        }

        // Sections are chords between consecutive joints walked counter-clockwise; inward is the chord's left normal.
        void BuildSections(Vector2[][] joints, float curtainDepth)
        {
            int barrier = 0;
            for (int side = 0; side < Sides; side++)
            {
                for (int j = 0; j < SectionsPerSide; j++)
                {
                    int i = side * SectionsPerSide + j;
                    var a = joints[side][j];
                    var b = joints[side][j + 1];
                    var chord = b - a;
                    float length = chord.magnitude;
                    var tangent = length > 1e-5f ? chord / length : Vector2.right;
                    var inward = new Vector2(-tangent.y, tangent.x);
                    var section = Sections[i] = new Section((a + b) * .5f, inward, tangent, length, side, j == 2);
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
                    else
                    {
                        float extent = length * .5f, end = BreachEndWidth(length);
                        ulong remains = 1ul << (32 + i);
                        barriers[barrier++] = new Barrier(section, -extent, extent, -curtainDepth, curtainDepth, 1u << i);
                        barriers[barrier++] = new Barrier(section, -extent, -extent + end, -curtainDepth, curtainDepth, remains);
                        barriers[barrier++] = new Barrier(section, extent - end, extent, -curtainDepth, curtainDepth, remains);
                    }
                }
            }
        }

        internal static uint BlockMask(float work, byte closed, byte moving = 0, uint breaches = 0)
        {
            // One mask covers independently operable doorways and raised masonry, including overlapping corners.
            int barred = closed | moving;
            uint result = RaisedSections(work) | ((uint)barred << SectionCount);
            for (int side = 0; side < Sides; side++)
            {
                if ((barred & (1 << side)) != 0) result |= SweepBit(side);
                else if (Progress(work, GateSection(side)) >= 1) result |= FoldedLeafBit(side);
            }
            return result & ~(breaches & curtainBits);
        }

        internal bool ClearOfPerimeter(Rect footing)
        {
            foreach (var barrier in barriers) if (barrier.Bounds.Overlaps(footing)) return false;
            return true;
        }

        internal uint Intersections(Vector2 a, Vector2 b, uint active) => (uint)Intersections(a, b, (ulong)active);

        internal ulong Intersections(Vector2 a, Vector2 b, ulong active)
        {
            if (active == 0) return 0;
            var lo = Vector2.Min(a, b); var hi = Vector2.Max(a, b);
            if (lo.x > -inner.x && hi.x < inner.x && lo.y > -inner.y && hi.y < inner.y ||
                lo.x > outer.x || hi.x < -outer.x || lo.y > outer.y || hi.y < -outer.y) return 0;
            var delta = b - a;
            ulong hits = 0;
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
