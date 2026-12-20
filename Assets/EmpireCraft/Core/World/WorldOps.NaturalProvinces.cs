using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public static partial class WorldOps
    {
        public static bool CanFoundAt(EmpireWorld world, int tile, City releasing = null, HashSet<int> held = null) =>
            (uint)tile < (uint)world.Map.Count && world.Settleable(tile) && world.TileCity[tile] == (releasing?.Id ?? -1) &&
            (releasing == null || CanReleaseLand(world, releasing, tile, transferringSeat:true)) && ProvinceObstacle(world, tile, null, releasing, held) == null;

        // Whether ClaimTile would take this cell for the city.
        public static bool CanClaim(EmpireWorld world, City city, int tile) =>
            (uint)tile < (uint)world.Map.Count && world.Claimable(tile) && world.TileCity[tile] < 0 &&
            ClaimEntryObstacle(world, city, tile) == null && ProvinceObstacle(world, tile, city) == null;

        // A click anywhere in a province is valid if one of its free cells has an open
        // land crossing with the city. Ordinary surveys usually supply that very cell.
        internal static string ClaimEntryObstacle(EmpireWorld world, City city, int tile,
            System.Func<int, string> entryRule = null)
        {
            var provinces = world.Map.NaturalProvinces;
            string reason = "god_fail_not_adjacent";
            bool Open(int member)
            {
                if (world.TileCity[member] >= 0) return false;
                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbor = world.Map.Neighbor(member, direction);
                    if (neighbor < 0 || world.TileCity[neighbor] != city.Id) continue;
                    if (provinces != null && (!SettlementGround.RoadTile(world.Map, neighbor) ||
                        !SettlementGround.RoadTile(world.Map, member) || !SettlementGround.RoadEdge(world.Map, neighbor, member)))
                    {
                        reason = "god_fail_unreachable";
                        continue;
                    }
                    reason = entryRule?.Invoke(member);
                    return reason == null;
                }
                return false;
            }
            if (Open(tile)) return null;
            if (provinces != null)
                foreach (int member in provinces.TilesOf(provinces.ProvinceAt(tile)))
                    if (member != tile && Open(member)) return null;
            return reason;
        }

        // An old save can have several historical owners in one natural province. Their titles,
        // seats and original tile lists survive loading verbatim. Only a sole owner may complete
        // a partial province through normal expansion. A new settlement needs a wholly free one.
        internal static string ProvinceObstacle(EmpireWorld world, int tile, City city, City releasing = null, HashSet<int> held = null,
            StateSettlementProject redeem = null)
        {
            var provinces = world.Map.NaturalProvinces;
            if (provinces == null) return null;
            int province = provinces.ProvinceAt(tile);
            if (province == 0) return "god_fail_water";
            if (held?.Contains(province) == true) return "god_fail_owned";
            bool active = ReferenceEquals(EmpireWorld.Current, world);
            bool hasWilderness = active && WildernessSystem.Regions.Count > 0;
            int foundingPlot = city == null && active ? WildernessPlotSystem.IdAt(tile) : -1;
            foreach (int member in provinces.TilesOf(province))
            {
                if (!world.Claimable(member)) return "god_fail_water";
                int owner = world.TileCity[member];
                if (owner >= 0 && owner != (releasing?.Id ?? -1))
                {
                    if (city == null || owner != city.Id) return "god_fail_owned";
                    continue;
                }
                if (world.PioneerDestinations.Count > 0 && world.PioneerDestinations.Contains(member) &&
                    (city != null || member != tile)) return "god_fail_owned";
                if (!active) continue;
                if (hasWilderness && WildernessSystem.IsWild(world.CellAt(member)) &&
                    !WildernessSystem.SettlesPlateau(city, world.CellAt(member))) return "god_fail_wild";
                int plot = WildernessPlotSystem.IdAt(member);
                if (plot >= 0 && !WildernessPlotSystem.MayTake(city, world.CellAt(member)) &&
                    (plot != foundingPlot || WildernessPlotSystem.Taken(world.CellAt(member)))) return "god_fail_plot";
            }
            if (held == null && active && PioneerLand.PendingProvince(world, province, city == null ? tile : -1,redeem))
                return "god_fail_owned";
            return null;
        }

        // Only the named expedition may redeem its own reservation. No
        // other colony, automatic growth or manual territorial grant can do so.
        internal static bool CanClaimDistrict(City source,int tile,bool overseas,StateSettlementProject project)
        {
            var world=source.World;
            if (project!=null && (project.source!=source.Key || project.owner!=source.Realm.Key ||
                project.zone!=tile || StateSettlementSystem.FundingRealm(source.Realm)?.GetOrCreate(true)?.settlement?.project!=project))
                return false;
            return world.Claimable(tile) && world.TileCity[tile]<0 &&
                (overseas || ClaimEntryObstacle(world,source,tile)==null) &&
                ProvinceObstacle(world,tile,source,redeem:project)==null;
        }

        internal static bool ClaimDistrict(City source,StateSettlementProject project)
        {
            if (project==null || !CanClaimDistrict(source,project.zone,project.overseas,project) ||
                project.overseas && !SettlementSeaSearch.Validate(project,source,out _,out _)) return false;
            AcquireLand(source.World,source,project.zone);
            return true;
        }

        // All eligibility checks finish before either index changes. Put the chosen seat first,
        // as City.Zones and the pre-province save layout do.
        static void AcquireLand(EmpireWorld world, City city, int tile)
        {
            void Add(int member)
            {
                if (world.TileCity[member] >= 0) return;
                world.TileCity[member] = city.Id;
                city.Tiles.Add(member);
                if (world.Map.NaturalProvinces != null && ReferenceEquals(EmpireWorld.Current, world) && WildernessSystem.Regions.Count > 0)
                    WildernessSystem.OnZoneTaken(world.CellAt(member));
            }
            Add(tile);
            var provinces = world.Map.NaturalProvinces;
            if (provinces != null)
            {
                int first = city.Tiles.Count;
                foreach (int member in provinces.TilesOf(provinces.ProvinceAt(tile))) Add(member);
                // Generation grows out from terrain seeds; the save rebuilds membership in row order.
                city.Tiles.Sort(first, city.Tiles.Count - first, Comparer<int>.Default);
                world.Map.MarkProvinceOwnershipEdited();
                DistrictTitles.ProvinceJoined(city,provinces.ProvinceAt(tile));
            }
            world.TerritoryRevision++;
        }

        internal static bool CanReleaseLand(EmpireWorld world, City city, int tile, bool transferringSeat = false)
        {
            if (tile == city.Tile) return false;
            var provinces = world.Map.NaturalProvinces;
            if (provinces == null) return true;
            int id = provinces.ProvinceAt(tile);
            if (id == 0 || id == provinces.ProvinceAt(city.Tile)) return false;
            if (!transferringSeat && ReferenceEquals(world, EmpireWorld.Current) &&
                ProvinceSettlementSystem.CivilSeatInProvince(world,city,id) != null) return false;
            foreach (int member in provinces.TilesOf(id))
                if (world.TileCity[member] >= 0 && world.TileCity[member] != city.Id) return false;
            return true;
        }

        static void ClearOccupation(EmpireWorld world, City city, int tile)
        {
            if (ReferenceEquals(world, EmpireWorld.Current) && city.GetOrCreate(true)?.OccupiedStatus?.Count > 0)
                city.RemoveOccupiedTileZoneFromAll(world.CellAt(tile));
        }

        // Reconcile only units reached by this brush edit. Mixed historical borders remain as
        // saved. Land attached to an empty province has no political owner to inherit.
        public static void ReconcileNaturalProvinceChanges(EmpireWorld world, IReadOnlyList<int> changedTiles, bool landMaskChanged)
        {
            var provinces = world?.Map.NaturalProvinces;
            if (world == null || changedTiles == null || changedTiles.Count == 0) return;
            if (landMaskChanged) world.InvalidateLandmasses();
            var affected = new HashSet<int>();
            var flooded = new HashSet<City>();
            foreach (int tile in changedTiles)
            {
                if ((uint)tile >= (uint)world.Map.Count) continue;
                if (provinces == null && world.Claimable(tile)) continue;
                int province = provinces?.ProvinceAt(tile) ?? 0;
                if (province > 0) { affected.Add(province); continue; }
                var city = world.CityAt(tile);
                if (city == null || city.Tile == tile) continue;
                ClearOccupation(world, city, tile);
                world.TileCity[tile] = -1;
                flooded.Add(city);
            }
            foreach (var city in flooded) city.Tiles.RemoveAll(tile => world.TileCity[tile] != city.Id);

            // Ordering keeps the serialized City.Tiles sequence deterministic across runtimes.
            var ordered = new List<int>(affected);
            ordered.Sort();
            foreach (int province in ordered)
            {
                int owner = -1, free = -1;
                bool contested = false;
                foreach (int tile in provinces.TilesOf(province))
                {
                    int holder = world.TileCity[tile];
                    if (holder < 0) { if (free < 0 || tile < free) free = tile; }
                    else if (owner < 0) owner = holder;
                    else if (owner != holder) { contested = true; break; }
                }
                if (contested || owner < 0 || free < 0) continue;
                var city = world.Cities[owner];
                if (ProvinceObstacle(world, free, city) == null)
                    AcquireLand(world, city, free);
            }
            if (flooded.Count > 0)
            {
                world.TerritoryRevision++;
                world.Map.MarkProvinceOwnershipEdited();
            }
        }
    }
}
