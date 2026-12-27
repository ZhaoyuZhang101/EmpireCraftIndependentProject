using System;

namespace EmpireCraft.Core
{
    public static partial class CorpsSystem
    {
        // A march beat pays for part of ONE edge. The target can be a distant
        // city or even another continent. Do not issue path requests, advance
        // the cache, commission equipment or consume the campaign's budget here.
        public static bool TryMapMarchLeg(CorpsData corps, double mapMonth, out int from, out int to, out float fraction)
        {
            from = to = -1;
            fraction = 0;
            var world = EmpireWorld.Current;
            if (world == null || corps == null || corps.embarked || corps.InContact || corps.pocket_months > 0 ||
                (uint)corps.zone_id >= (uint)world.Map.Count || (uint)corps.target_zone_id >= (uint)world.Map.Count ||
                corps.zone_id == corps.target_zone_id || !(corps.march_progress >= 0 && corps.march_progress < 1) ||
                MarchBlocked.TryGetValue(corps.id, out int blocked) && blocked == corps.target_zone_id)
                return false;

            // Unlike the mod's per-second tick, this host settles five beats
            // together each month. _lastSecond already includes every paid beat.
            // Do not count a sliced month twice or extrapolate into another one.
            float progress = corps.march_progress;
            if (_lastSecond >= 0 && MarchRates.TryGetValue(corps.id, out float rate) && rate > 0)
                progress += rate * (float)Math.Clamp(mapMonth * 5d - _lastSecond, 0d, 5d);

            from = corps.zone_id;
            if (Paths.TryGetValue(corps.id, out var cached) && cached.target == corps.target_zone_id &&
                cached.path.Count >= 2 && cached.path[0] == from)
            {
                int leg = Math.Min((int)progress, cached.path.Count - 2);
                from = cached.path[leg];
                to = cached.path[leg + 1];
                progress -= leg;
            }
            else if ((uint)corps.arm <= (uint)CorpsArmSystem.Arm.HeavyArtillery &&
                CorpsArmSystem.Flies((CorpsArmSystem.Arm)corps.arm))
            {
                // This is the same stateless neighbour choice used by StepTowardTarget.
                var target = ZoneById(corps.target_zone_id);
                var here = ZoneById(from);
                while (here != null && here != target)
                {
                    var next = FlyStep(here, target);
                    if (next == null) return false;
                    from = here.Index;
                    to = next.Index;
                    if (progress < 1 || next == target) break;
                    progress -= 1;
                    here = next;
                }
            }
            else
            {
                // Until the first path reply, only a directly adjacent destination
                // has a known segment. Deferred work (progress >= 1) is not travel.
                to = corps.target_zone_id;
                if (!world.Map.Walkable(from) || !world.Map.Walkable(to)) return false;
            }
            if ((uint)from >= (uint)world.Map.Count || (uint)to >= (uint)world.Map.Count || from == to) return false;
            int width = world.Width;
            int dx = Math.Abs(from % width - to % width);
            if (Math.Min(dx, width - dx) > 1 || Math.Abs(from / width - to / width) > 1) return false;
            fraction = Math.Clamp(progress, 0f, 1f);
            return true;
        }
    }
}
