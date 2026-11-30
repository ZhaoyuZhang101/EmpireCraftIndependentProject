using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // Physical dimensions shared by the section mesh, siege ladders and infantry routes.
    // A point on a section is measured along its tangent, up, and towards the town.
    internal static class TownWallWalk
    {
        internal const int SlotsPerSide = 4;
        internal const float DeckDepth = .73f, StairDepth = .09f, StairWidth = .36f, DeckWidth = .72f;
        internal const float OuterLip = -.34f, BridgeEnd = TownFortifications.GateHalf + .30f;
        internal const float BridgeBend = 1.93f, BridgeDepth = 1.80f;
        internal static float DeckHeight(bool village) => village ? 2.65f : 2.76f;

        static int Hand(int slot) => (slot & 1) == 0 ? -1 : 1;
        internal static int StairSection(int side, int slot) => TownFortifications.GateSection(side) + Hand(slot);
        internal static int PostSection(int side, int slot) => TownFortifications.GateSection(side) + Hand(slot) * (1 + slot / 2);
        internal const float EntryInset = .76f;
        internal static float StairRun(float length) => Mathf.Min(2.60f, length - EntryInset - .64f);
        internal static float EntryX(float length, int hand) => hand * (EntryInset - length * .5f);
        internal static float LandingX(float length, int hand) => EntryX(length, hand) + hand * StairRun(length);
        internal static float PostX(float length, int wing) => Mathf.Abs(wing) == 1 ?
            Mathf.Sign(wing) * Mathf.Min(length*.5f-.21f, EntryInset + StairRun(length) - length*.5f + .48f) : 0;

        static Vector3 At(TownFortifications.Section section, float x, float up, float depth)
        {
            var p = section.Center + section.Tangent * x + section.Inward * depth;
            return new Vector3(p.x, up, p.y);
        }

        static TownFortifications.Section Stair(bool village, int side, int slot) =>
            TownFortifications.For(village).Sections[StairSection(side, slot)];

        internal static Vector3 StairFoot(bool village, int side, int slot)
        {
            var stair = Stair(village, side, slot);
            return At(stair, EntryX(stair.Length, Hand(slot)), 0, village ? .56f : .61f);
        }

        internal static Vector3 StairTop(bool village, int side, int slot, int tier)
        {
            var stair = Stair(village, side, slot);
            return At(stair, LandingX(stair.Length, Hand(slot)), DeckHeight(village), StairDepth);
        }

        internal static Vector3 Post(bool village, int side, int slot, int tier)
        {
            var section = TownFortifications.For(village).Sections[PostSection(side, slot)];
            return At(section, PostX(section.Length, Hand(slot) * (1 + slot / 2)), DeckHeight(village), DeckDepth);
        }

        internal static Vector3 Lip(bool village, int side, int slot)
        {
            var section = TownFortifications.For(village).Sections[PostSection(side,slot)];
            return At(section,PostX(section.Length,Hand(slot)*(1+slot/2)),DeckHeight(village),OuterLip);
        }

        internal static bool HasGateBridge(bool village, byte plan, int side) => village && plan == 0 && (side == 1 || side == 2);
        internal static bool TryRoute(TownSettlement town, int side, int slot, out Vector3[] route)
        {
            route = null;
            if (town == null || (uint)side >= TownFortifications.Sides || (uint)slot >= SlotsPerSide) return false;
            bool village = town.Village, bridge = HasGateBridge(village, town.LayoutPlan, side) &&
                (side == 1 ? Hand(slot) > 0 : Hand(slot) < 0);
            int entry = bridge ? (slot ^ 1) : slot;
            int section = StairSection(side, entry), destination = PostSection(side, slot);
            if (!Standing(section) || !Standing(destination) || !Standing(StairSection(side, slot)) ||
                bridge && !town.GateBuilt(side)) return false;
            bool Standing(int i) => town.FortificationSectionTier(i) > 0 && town.WallDamageStage(i) < 3;
            float height = DeckHeight(village);
            var stair = Stair(village, side, entry);
            int hand = Hand(entry);
            var points = new List<Vector3>(bridge ? 13 : 5) {
                StairFoot(village, side, entry),
                At(stair, EntryX(stair.Length, hand), 0, StairDepth),
                StairTop(village, side, entry, town.FortificationSectionTier(section)),
                At(stair, LandingX(stair.Length, hand), height, DeckDepth)
            };
            if (bridge)
            {
                var gate = town.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                points.Add(At(gate, hand*BridgeEnd, height, DeckDepth));
                points.Add(At(gate, hand*BridgeEnd, height, 1.26f));
                points.Add(At(gate, hand*BridgeBend, height, BridgeDepth));
                points.Add(At(gate, -hand*BridgeBend, height, BridgeDepth));
                points.Add(At(gate, -hand*BridgeEnd, height, 1.26f));
                points.Add(At(gate, -hand*BridgeEnd, height, DeckDepth));
            }
            points.Add(Post(village, side, slot, town.FortificationSectionTier(destination)));
            route = points.ToArray();
            return true;
        }
    }
}
