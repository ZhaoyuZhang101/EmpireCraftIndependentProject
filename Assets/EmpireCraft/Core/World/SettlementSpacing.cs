using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Founding clearance in the same local metres used by the wall and farm
    // planners. A tile is not a fixed-width plot on the globe. This survey is
    // only for a new seat. Existing saves and explicitly placed seats stay put.
    internal static class SettlementSpacing
    {
        static readonly double Stockade = Math.Sqrt(CityGrowth.TargetArea(0, 600) / Math.PI);
        const double Street = 10, Headland = 24, Yard = 7;

        static double Radius(SubordinateSettlementStage stage)
        {
            if (stage >= SubordinateSettlementStage.SmallCity) return Stockade;
            return CityLayout.VillageHouseReach((int)stage) + Yard;
        }

        internal static bool Town(EmpireWorld world, int tile, SettlementGround.Footing foot,
            HashSet<int> reserved, HashSet<int> rural) =>
            Clear(world, tile, foot, Stockade, false, reserved, rural, -1);

        internal static bool Village(EmpireWorld world, int tile, SubordinateSettlementStage stage,
            int suburbOf = -1)
        {
            if (!SettlementGround.TryFooting(world.Map, tile, true, out var foot)) return false;
            return Clear(world, tile, foot, Radius(stage), true, null, PioneerLand.RuralSites(world), suburbOf);
        }

        static bool Clear(EmpireWorld world, int tile, SettlementGround.Footing foot, double radius,
            bool village, HashSet<int> reserved, HashSet<int> rural, int suburbOf)
        {
            var map = world.Map;
            int x = tile % map.Width, y = tile / map.Width;
            double unit = 2 * Math.PI / map.Width;
            // Include the sub-tile displacement chosen by TryFooting on each
            // shore. At a pole this band may cover every longitude in a row.
            int reach = (int)Math.Ceiling((radius + Stockade + Headland) * SettlementGround.MetreInTiles + 1);
            double lat = Math.Min(Math.PI * .5, Math.Abs(foot.Latitude) + (reach + 1) * unit);
            int east = Math.Min(map.Width / 2, (int)Math.Ceiling(reach / Math.Max(.0001, Math.Cos(lat))) + 1);
            for (int dy = -reach; dy <= reach; dy++)
            {
                if ((uint)(y + dy) >= map.Height) continue;
                for (int dx = -east; dx <= east; dx++)
                {
                    int near = map.Index(x + dx, y + dy);
                    int owner = world.TileCity[near];
                    bool city = owner >= 0 && world.Cities[owner].Tile == near && world.Cities[owner].Alive;
                    bool farm = rural?.Contains(near) == true;
                    if (!city && !farm && reserved?.Contains(near) != true) continue;
                    if (near == tile) return false;
                    if (!SettlementGround.TryFooting(map, near, farm, out var other)) continue;
                    double theirRadius = Stockade;
                    if (farm)
                    {
                        var record = RuralSettlementSystem.At(near % map.Width, near / map.Width);
                        theirRadius = Radius(ProvinceSettlementSystem.StageOf(record));
                    }
                    // A town that has already outgrown its wall may establish
                    // an attached suburb. Its houses can share a local lane
                    // with the parent, but not with another independent town.
                    bool attached = city && owner == suburbOf;
                    double ours = attached ? CityLayout.VillageHouseReach(0) : radius;
                    double gap = attached || !farm && !village ? Street : Headland;
                    double minimum = ours * foot.Scale + theirRadius * other.Scale +
                        gap * Math.Min(foot.Scale, other.Scale);
                    double a = Math.Sin((foot.Latitude - other.Latitude) * .5);
                    double b = Math.Sin((foot.Longitude - other.Longitude) * .5);
                    double limit = Math.Sin(minimum * .5);
                    if (a*a + b*b * Math.Cos(foot.Latitude) * Math.Cos(other.Latitude) < limit*limit)
                        return false;
                }
            }
            return true;
        }
    }
}
