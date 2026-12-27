namespace EmpireCraft.Core
{
    public static partial class EeCityMilitarySystem
    {
        // Read only edges already covered by AdvanceSeaCourse. A retarget,
        // fresh load, contact or unrelated placement has no animation history.
        public static bool TryMapSailedStep(FleetData fleet, int lastTile, out int nextTile)
        {
            nextTile = -1;
            if (fleet == null || fleet.localBattle != null || fleet.zone_id == lastTile ||
                !FleetCourses.TryGetValue(fleet.id, out var course) || course.target != fleet.ee_course_tile ||
                (uint)course.cursor >= (uint)course.path.Length || course.path[course.cursor] != fleet.zone_id)
                return false;
            for (int i = course.cursor - 1; i >= 0; --i)
            {
                if (course.path[i] != lastTile) continue;
                nextTile = course.path[i + 1];
                return true;
            }
            return false;
        }
    }
}
