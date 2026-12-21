using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum EePortAccess { Inland, Open, Contested, Blockaded }

    public static partial class EeCityMilitarySystem
    {
        // Transient paths only. Saved positions and destinations reconstruct the route after a load.
        static readonly Dictionary<long, (int target, int[] path, int cursor)> FleetCourses = new();
        // Resolve tuple equality at cache construction, before the first passage hit.
        static readonly Dictionary<(int, int), bool> WaterPassages = new(EqualityComparer<(int, int)>.Default);
        static WorldData passageMap;
        static FlatGeographicSurface passageSurvey;
        static FlatTerrainFacts passageFacts;
        static int passageRevision;

        static bool Passage(WorldData map, int a, int b)
        {
            if (passageMap != map || passageRevision != map.EffectiveTerrainRevision ||
                passageSurvey != map.GeographicSurface || passageFacts != map.Facts)
            {
                passageMap = map;
                passageRevision = map.EffectiveTerrainRevision;
                passageSurvey = map.GeographicSurface;
                passageFacts = map.Facts;
                WaterPassages.Clear();
            }
            var key = a <= b ? (a,b) : (b,a);
            if (!WaterPassages.TryGetValue(key, out bool clear))
                WaterPassages[key] = clear = FlatSeaNavigation.IsWaterPassage(map, a, b);
            return clear;
        }

        static int AdvanceSeaCourse(WorldData map, FleetData fleet, int from, int to, int steps)
        {
            if (from == to) return from;
            if (!FleetCourses.TryGetValue(fleet.id, out var course) || course.target != to ||
                course.cursor >= course.path.Length || course.path[course.cursor] != from)
                course = (to, FlatSeaNavigation.CampaignRoute(map, from, to), 0);
            if (course.path.Length == 0)
            {
                FleetCourses.Remove(fleet.id);
                return from;
            }
            course.cursor = Math.Min(course.cursor + steps, course.path.Length - 1);
            FleetCourses[fleet.id] = course;
            return course.path[course.cursor];
        }

        // Up to two navigable faces. Cells separated by a peninsula or an isthmus cannot exchange control.
        public static bool SharesApproach(WorldData map, int a, int b)
        {
            if (!IsSeaTile(map, a) || !IsSeaTile(map, b)) return false;
            if (a == b) return Passage(map, a, a);
            if (Math.Abs(a / map.Width - b / map.Width) > 2) return false;
            int dx = Math.Abs(a % map.Width - b % map.Width);
            if (Math.Min(dx, map.Width - dx) > 2) return false;
            for (int d = 0; d < 4; d++)
            {
                int via = map.Neighbor(a, d);
                if (!IsSeaTile(map, via)) continue;
                if (via == b) return Passage(map, a, b);
                for (int e = 0; e < 4; e++)
                    if (map.Neighbor(via, e) == b && Passage(map, a, via) && Passage(map, via, b)) return true;
            }
            return false;
        }

        public static bool CanEngageShore(WorldData map, int sea, int land)
        {
            if (!IsLandTile(map, land)) return false;
            for (int d = 0; d < 4; d++)
                if (SharesApproach(map, sea, map.Neighbor(land, d))) return true;
            return false;
        }

        public static EePortAccess PortAccess(EmpireWorld world, City port)
        {
            if (world == null || port?.Realm == null || !port.Alive) return EePortAccess.Inland;
            int entrance = FindPortSeaTile(world, port);
            if (entrance < 0) return EePortAccess.Inland;
            if (!world.HasWars(port.Realm) && !world.HasWars(FrontSystem.ModRealm(port.Realm)))
                return EePortAccess.Open;

            float escort = 0f, raiders = 0f;
            foreach (var side in world.LiveRealms)
            {
                bool enemy = FrontSystem.Hostile(side, port.Realm);
                if (!enemy && FrontSystem.ModRealm(side) != FrontSystem.ModRealm(port.Realm)) continue;
                var fleets = NavySystem.Of(side);
                foreach (var fleet in fleets)
                {
                    if (fleet == null || fleet.warships < 1 || fleet.task == "retreat" || fleet.org < 26f ||
                        !SharesApproach(world.Map, fleet.zone_id, entrance)) continue;
                    float ready = fleet.warships * Math.Min(1f, fleet.org / 100f);
                    if (enemy) raiders += ready;
                    else escort += ready;
                }
            }
            if (raiders <= 0f) return EePortAccess.Open;
            return raiders > escort * 1.25f ? EePortAccess.Blockaded : EePortAccess.Contested;
        }
    }
}
