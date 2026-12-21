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
        internal const double FarmBelt = 4 * Headland;
        // A pair of independent stockades needs an unbuilt belt at least
        // as wide as a third stockade. This is a founding rule only. Later
        // suburbs are allowed to meet, and no saved town is relocated.
        static readonly double TownBelt = Stockade * 2;

        static double Radius(SubordinateSettlementStage stage)
        {
            if (stage >= SubordinateSettlementStage.SmallCity) return Stockade;
            return CityLayout.VillageHouseReach((int)stage) + Yard;
        }

        internal static bool Town(EmpireWorld world, int tile, SettlementGround.Footing foot,
            HashSet<int> reserved, HashSet<int> rural, out bool tight, out double room) =>
            Clear(world,tile,foot,Stockade,false,reserved,rural,-1,out tight,out room);

        internal static bool Village(EmpireWorld world, int tile, SubordinateSettlementStage stage, int suburbOf = -1) =>
            Village(world, tile, stage, out _, suburbOf);

        internal static bool Village(EmpireWorld world, int tile, SubordinateSettlementStage stage,
            out bool tight, int suburbOf = -1)
        {
            tight = false;
            if (!SettlementGround.TryFooting(world.Map, tile, true, out var foot)) return false;
            return Clear(world, tile, foot, Radius(stage), true, null, PioneerLand.RuralSites(world), suburbOf, out tight, out _);
        }

        // Neighbouring candidates repeatedly test the very same 6x6 dry
        // footprint. Share that geometry for one monthly pass. New farms,
        // occupations and stages still take effect on the next candidate.
        internal class VillageSurvey
        {
            protected readonly EmpireWorld world;
            readonly Dictionary<int,SettlementGround.Footing> measured = new();

            internal VillageSurvey(EmpireWorld world) { this.world = world; }

            internal bool Hamlet(int tile) =>
                SettlementGround.TryFooting(world.Map,tile,true,out var foot) &&
                Clear(world,tile,foot,Radius(SubordinateSettlementStage.Hamlet),true,
                    null,PioneerLand.RuralSites(world),-1,out _,out _,this);

            // The land and the river curves do not change during one survey.
            // Reuse even a failed survey. Village and town plots differ in size.
            internal bool Footing(int tile, bool village, out SettlementGround.Footing foot)
            {
                int key = village ? tile : ~tile;
                if (!measured.TryGetValue(key,out foot))
                {
                    SettlementGround.TryFooting(world.Map,tile,village,out foot);
                    measured.Add(key,foot);
                }
                return foot.Scale > 0;
            }
        }

        // During the opening survey every village has a reserved fallback
        // before any one of them can take a roomier site. The ledger exists
        // only until their actual records are created.
        internal sealed class OpeningSurvey : VillageSurvey
        {
            internal readonly HashSet<int> Occupied;

            readonly HashSet<int> reserved;

            internal OpeningSurvey(EmpireWorld world, HashSet<int> proposed = null) : base(world)
            {
                reserved = proposed;
                var existing=PioneerLand.RuralSites(world);
                Occupied = existing==null ? new HashSet<int>() : new HashSet<int>(existing);
            }

            internal bool Farm(int tile, out bool tight, out double room)
            {
                tight = false;
                room = 0;
                return !Occupied.Contains(tile) && Footing(tile,true,out var foot) &&
                    Clear(world,tile,foot,Radius(SubordinateSettlementStage.Village),true,
                        reserved,Occupied,-1,out tight,out room,this);
            }
        }

        static bool Clear(EmpireWorld world, int tile, SettlementGround.Footing foot, double radius,
            bool village, HashSet<int> reserved, HashSet<int> rural, int suburbOf,
            out bool tight, out double room, VillageSurvey survey = null)
        {
            tight = false;
            var map = world.Map;
            int x = tile % map.Width, y = tile / map.Width;
            double unit = 2 * Math.PI / map.Width;
            // Include the sub-tile displacement chosen by TryFooting on each
            // shore. At a pole this band may cover every longitude in a row.
            bool opening = survey is OpeningSurvey;
            // Founders still need the large strategic reserve. Later expeditions
            // enter a surveyed district. Use the very same metre as their real
            // buildings and crops, in addition to a two-tile strategic gap.
            bool district=village && !opening && map.NaturalProvinces!=null;
            if(district)foot=DistrictFootprint.Project(map,foot);
            double widestGap = !village ? TownBelt : opening ? FarmBelt : Headland * 2;
            room = widestGap;
            // In a live campaign, founding the next settlement also draws a
            // new local border. Keep the old farm lane on its original side.
            // CityViewTerrain gives a village half of a village-to-village
            // frontage and 38% of a village-to-capital frontage. An opening
            // survey has no existing farm rights yet.
            double farmRange=!opening && rural?.Count>0 ?
                (CityLayout.FarmLaneReach+Yard)/(village?.5:.38):0;
            double metresToTiles=district ? DistrictFootprint.TilesPerMetre(map) : SettlementGround.MetreInTiles;
            int reach = (int)Math.Ceiling(Math.Max(radius + Stockade + widestGap,farmRange) * metresToTiles + 1);
            if(district)reach=Math.Max(reach,3);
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
                    if (near == tile || district && world.Distance(tile,near)<2f) return false;
                    bool found = survey != null ? survey.Footing(near,farm,out var other) :
                        SettlementGround.TryFooting(map,near,farm,out other);
                    if (!found) continue;
                    if(district)other=DistrictFootprint.Project(map,other);
                    double theirRadius = Stockade;
                    bool planted=false;
                    if (farm)
                    {
                        var record = RuralSettlementSystem.At(near % map.Width, near / map.Width);
                        var stage=ProvinceSettlementSystem.StageOf(record);
                        theirRadius = Radius(stage);
                        planted=farmRange>0 && stage<=SubordinateSettlementStage.Town && record?.trade==LivelihoodSystem.Farm &&
                            !record.cleared && !record.fort && record.ruined_at<0;
                    }
                    // A town that has already outgrown its wall may establish
                    // an attached suburb. Its houses can share a local lane
                    // with the parent, but not with another independent town.
                    bool attached = city && owner == suburbOf;
                    double ours = attached ? CityLayout.VillageHouseReach(0) : radius;
                    double gap = attached ? Street : farm || village ? Headland : TownBelt;
                    double minimum = ours * foot.Scale + theirRadius * other.Scale +
                        gap * Math.Min(foot.Scale, other.Scale);
                    if(planted)minimum=Math.Max(minimum,farmRange*other.Scale);
                    double a = Math.Sin((foot.Latitude - other.Latitude) * .5);
                    double b = Math.Sin((foot.Longitude - other.Longitude) * .5);
                    double limit = Math.Sin(minimum * .5);
                    double distance = a*a + b*b * Math.Cos(foot.Latitude) * Math.Cos(other.Latitude);
                    if (opening || !village && !farm && distance < limit*limit)
                    {
                        double arc = 2 * Math.Asin(Math.Sqrt(Math.Min(1,distance)));
                        double free = (arc - ours * foot.Scale - theirRadius * other.Scale) / Math.Min(foot.Scale, other.Scale);
                        room = Math.Min(room,free);
                    }
                    if (distance >= limit*limit)
                    {
                        if (village && !attached)
                        {
                            // Prefer two field margins where a comparable parcel
                            // exists. One remains enough on a confined site.
                            double both = Math.Sin((minimum + Headland * Math.Min(foot.Scale, other.Scale)) * .5);
                            if (distance < both * both) tight = true;
                        }
                        continue;
                    }
                    // On separate banks an unbridged channel is itself a
                    // boundary. Keep two 47.5 m riverfronts even here.
                    if (gap != TownBelt) return false;
                    // On a narrow coastal strip the stockades retreat from
                    // water on both sides. Permit up to one half survey cell
                    // of latitude, but never trade the belt away for crowding.
                    double clearance;
                    if (OppositeBanks(map, x, y, dx, dy)) clearance = 95;
                    else if (Confined(map, tile) && Confined(map, near))
                        clearance = TownBelt - .5 / SettlementGround.MetreInTiles;
                    else return false;
                    double reduced = Math.Sin((minimum - (TownBelt - clearance) * Math.Min(foot.Scale, other.Scale)) * .5);
                    if (distance < reduced * reduced) return false;
                    // Below three quarters of the normal green belt, keep
                    // the legal seat as a fallback and look inland first.
                    double preferred = Math.Sin((minimum - TownBelt * .25 * Math.Min(foot.Scale, other.Scale)) * .5);
                    if (distance < preferred * preferred) tight = true;
                }
            }
            return true;
        }

        static bool Confined(WorldData map, int tile)
        {
            int water = 0;
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                int cell = map.Index(tile % map.Width + x, tile / map.Width + y);
                if (cell >= 0 && map.Water[cell] != WaterKind.Land && ++water >= 6) return true;
            }
            return false;
        }

        static bool OppositeBanks(WorldData map, int x, int y, int dx, int dy)
        {
            int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            for (int i = 1; i < steps; i++)
            {
                int tile = map.Index(x + (int)Math.Round(dx * (double)i / steps),
                    y + (int)Math.Round(dy * (double)i / steps));
                if (tile >= 0 && map.Water[tile] == WaterKind.River && map.Buildings[tile] != Structure.Bridge)
                    return true;
            }
            return false;
        }
    }
}
