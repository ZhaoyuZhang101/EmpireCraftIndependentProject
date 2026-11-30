using UnityEngine;

namespace Orbis.Flat
{
    // Street-scale representatives use the ordinary settlement graph. The
    // campaign owns troops and wall damage. This state owns footsteps only.
    internal sealed class TownBreachApproach
    {
        internal const int Slots = 2;
        sealed class Footsteps
        {
            internal Vector2[] Route;
            internal Vector2 Position, Facing;
            internal int Next, StreetChoice;
            internal float Retry, Unopposed;
            internal bool Inside;
            internal bool Arrived => Route != null && Next == Route.Length;
        }
        Footsteps[] men;
        int section = -1, turn;
        float lastSeconds;
        string family;

        internal void Clear() { men = null; section = -1; family = null; turn = 0; lastSeconds = 0; }
        internal bool AtPost(int slot) => men != null && (uint)slot < Slots && !men[slot].Inside && men[slot].Arrived;
        internal bool AdvancingInside(int slot) => men != null && (uint)slot < Slots && men[slot].Inside;
        internal bool OnInnerStreet(int slot) => AdvancingInside(slot) && men[slot].Arrived;
        internal bool TryPose(int slot, out Vector2 position, out Vector2 facing, out bool arrived)
        {
            position = facing = default; arrived = false;
            if (men == null || (uint)slot >= Slots || men[slot].Route == null) return false;
            var man = men[slot];
            position = man.Position; facing = man.Facing; arrived = AtPost(slot);
            return true;
        }

        static bool Free(TownSettlement town, Vector2 a, Vector2 b)
        {
            var lo = Vector2.Min(a,b); var hi = Vector2.Max(a,b);
            foreach (var lot in town.Lots)
                if (TownFortifications.Intersects(TownAstarNavigation.Footprint(lot), a, b-a, lo, hi)) return false;
            return town.DryWorkSegment(a,b) && town.ClearBreachStance(a,b);
        }

        static bool Formation(TownSettlement town, int panel, int slot, out Vector2 front, out Vector2 guard)
        {
            var wall = town.FortificationLayout.Sections[panel];
            var inward = wall.Inward;
            var along = wall.Tangent * (slot == 0 ? -1 : 1);
            var center = town.FortificationLayout.BreachPoint(panel, 0);
            float lane = Mathf.Clamp(town.FortificationLayout.BreachClearHalfWidth(panel) * .55f, .34f, .44f);
            front = center + along * lane + inward * .55f;
            guard = front + inward * .90f;
            // Narrow lanes beside the old village granary sometimes turn along
            // the inside of the wall just past the opening.
            for (int step = 0; step < 6; step++)
                for (int angle = 0; angle < 4; angle++)
                {
                    Vector2 point = center + along * (lane + step * .30f) + inward * (.55f + .12f * (step % 2));
                    Vector2 station = point + (angle == 0 ? inward * .90f :
                        angle == 1 ? (inward*.62f + along*.65f) : angle == 2 ? along*.90f : along*.82f - inward*.24f);
                    if (!Free(town, point, station)) continue;
                    front = point; guard = station;
                    return true;
                }
            return false;
        }

        internal static Vector2 GuardPoint(TownSettlement town, int panel, int slot)
        {
            Formation(town, panel, slot, out _, out var guard);
            return guard;
        }
        internal static bool TryGuardPoint(TownSettlement town, int panel, int slot, out Vector2 guard)
        {
            guard = default;
            return (uint)panel < TownFortifications.SectionCount && (uint)slot < Slots &&
                Formation(town, panel, slot, out _, out guard);
        }

        internal static bool CrossesOpening(TownSettlement town, int panel, Vector2 start, Vector2[] route)
        {
            if (route == null || route.Length == 0) return false;
            var wall = town.FortificationLayout.Sections[panel];
            var center = town.FortificationLayout.BreachPoint(panel, 0);
            float width = town.FortificationLayout.BreachClearHalfWidth(panel) + .002f;
            float before = Vector2.Dot(start - center, wall.Inward);
            if (before >= -.01f || Vector2.Dot(route[route.Length-1] - center, wall.Inward) < .01f) return false;
            // Validate the first crossing, so a path routed through an adjacent
            // open gate cannot be presented as a march through this collapse.
            foreach (var point in route)
            {
                float after = Vector2.Dot(point - center, wall.Inward);
                if (before < 0 && after >= 0)
                {
                    var cross = Vector2.Lerp(start, point, -before / (after-before));
                    return Mathf.Abs(Vector2.Dot(cross - center, wall.Tangent)) <= width;
                }
                before = after; start = point;
            }
            return false;
        }

        static bool StreetGoal(TownSettlement town, int panel, int slot, int choice, out Vector2 target)
        {
            var wall = town.FortificationLayout.Sections[panel];
            var center = town.FortificationLayout.BreachPoint(panel,0);
            var aim = center + wall.Inward * (town.Village ? 4f : 6f) + wall.Tangent * (slot==0 ? -.8f:.8f);
            var streets = town.Streets;
            target = default;
            for (int i=0; i<streets.Length; i++)
            {
                var points = streets[(i+choice)%streets.Length].Points;
                float best = float.PositiveInfinity;
                for (int j=1; j<points.Length; j++)
                {
                    var edge = points[j]-points[j-1];
                    float t = Mathf.Clamp01(Vector2.Dot(aim-points[j-1],edge) / Mathf.Max(.0001f,edge.sqrMagnitude));
                    var point = points[j-1]+edge*t;
                    float depth = Vector2.Dot(point-center,wall.Inward);
                    float distance = (aim-point).sqrMagnitude;
                    if (depth < 2.8f || distance >= best || !Free(town,point,point)) continue;
                    best = distance; target = point;
                }
                if (!float.IsPositiveInfinity(best)) return true;
            }
            return false;
        }

        static bool WithinTown(TownSettlement town, int panel, Vector2[] route)
        {
            if (route == null || route.Length == 0) return false;
            var wall = town.FortificationLayout.Sections[panel];
            var center = town.FortificationLayout.BreachPoint(panel,0);
            foreach (var point in route)
                if (Vector2.Dot(point-center,wall.Inward) < 0) return false;
            return true;
        }

        internal void Tick(TownSettlement town, float dt)
        {
            int panel = town.ActiveBreachSection;
            if (!town.WallHasAssaultInfantry || town.WallDrillActive || (uint)panel >= TownFortifications.SectionCount ||
                (town.WallBreachMask & 1u << panel) == 0) { Clear(); return; }
            if (section != panel || family != town.WallEnemyFamily || town.WallContactSeconds < lastSeconds)
            {
                Clear();
                section = panel; family = town.WallEnemyFamily;
                men = new[] { new Footsteps(), new Footsteps() };
            }
            lastSeconds = town.WallContactSeconds;
            bool requested = false;
            bool responding = false;
            foreach (var guard in town.People)
                if (guard.GuardRole == TownGuardRole.Infantry && guard.BreachPost >= 0) { responding = true; break; }
            int first = turn;
            for (int i = 0; i < Slots; i++)
            {
                int slot = (first + i) % Slots;
                var man = men[slot];
                man.Retry -= dt;
                if (man.Route == null)
                {
                    if (requested || man.Retry > 0) continue;
                    requested = true; turn = 1 - slot; man.Retry = .42f;
                    if (!Formation(town, panel, slot, out var destination, out _)) continue;
                    var wall = town.FortificationLayout.Sections[panel];
                    var entry = town.FortificationLayout.BreachPoint(panel, -1.65f - slot*.34f);
                    entry += wall.Tangent * ((slot == 0 ? -1 : 1) * .26f);
                    if (!town.TryFindAssaultPath(entry, destination, out var route) || !CrossesOpening(town, panel, entry, route)) continue;
                    man.Route = route; man.Position = entry; man.Facing = wall.Inward;
                }
                else if (man.Inside && responding || !man.Inside && man.Arrived && !responding)
                {
                    // Give a newly assigned garrison a beat to respond. An
                    // unopposed column uses the same A* budget to reach a real street.
                    man.Unopposed += dt;
                    if (requested || man.Retry > 0 || !responding && man.Unopposed < .50f) continue;
                    requested = true; turn = 1-slot; man.Retry = .50f;
                    Vector2 destination;
                    if (responding)
                    {
                        if (!Formation(town,panel,slot,out destination,out _)) continue;
                    }
                    else if (!StreetGoal(town,panel,slot,man.StreetChoice++,out destination)) continue;
                    if (!town.TryFindAssaultPath(man.Position,destination,out var route) || !WithinTown(town,panel,route)) continue;
                    man.Route = route; man.Next = 0; man.Inside = !responding; man.Unopposed = 0;
                }
                else man.Unopposed = 0;
                float travel = Mathf.Max(0, dt) * 1.12f;
                while (travel > 0 && !man.Arrived)
                {
                    var delta = man.Route[man.Next] - man.Position;
                    float distance = delta.magnitude;
                    if (distance > .0001f) man.Facing = delta / distance;
                    if (distance > travel) { man.Position += man.Facing * travel; break; }
                    man.Position = man.Route[man.Next++]; travel -= distance;
                    if (man.Arrived && !man.Inside)
                        man.Facing = (GuardPoint(town, panel, slot) - man.Position).normalized;
                }
            }
        }
    }
}
