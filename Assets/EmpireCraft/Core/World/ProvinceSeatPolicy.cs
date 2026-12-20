using System.Linq;
using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static partial class RuralSettlementSystem
    {
        // EmpireCraft zones are individual map cells. Avoid allocating an
        // empty list or materializing a Cell for every unoccupied brush tile.
        internal static bool CivilSiteAt(int tile)
        {
            if (ByZone().TryGetValue(tile, out var group))
                foreach (var place in group)
                    if (!place.cleared && !place.fort) return true;
            return false;
        }
    }

    public static partial class ProvinceSettlementSystem
    {
        public const int DependencyLimit = 5;

        // A burned village keeps its plot and its slot until it is actually
        // cleared. Otherwise rebuilding after a siege could create a sixth seat.
        static bool CivilSeat(RuralSettlement s) => s != null && !s.cleared && !s.fort;

        public static bool OccupiedSite(EmpireWorld world, int tile)
        {
            if (world == null || (uint)tile >= (uint)world.TileCity.Length) return false;
            var owner = world.CityAt(tile);
            return owner?.Alive == true && (owner.Tile == tile ||
                ReferenceEquals(world, EmpireWorld.Current) && RuralSettlementSystem.CivilSiteAt(tile));
        }

        public static int SlotsUsed(City city)
        {
            if (city == null || !city.Alive) return 0;
            int count = ReservedSlots(city);
            foreach (var s in RuralSettlementSystem.InCityShared(city))
                if (CivilSeat(s)) count++;
            return count;
        }

        public static int ReservedSlots(City city)
        {
            if (city?.World?.Map?.NaturalProvinces == null) return 0;
            int count = 0;
            foreach (var party in city.World.Pioneers)
                if (party.SourceCityId == city.Id) count++;
            var payer = StateSettlementSystem.FundingRealm(city.Realm);
            if (payer != null && ExtensionManager<Realm, KingdomExtension.KingdomExtraData>._table.TryGetValue(payer,out var record) &&
                record.settlement?.project is StateSettlementProject project && project.source == city.Key &&
                project.owner == city.Realm.Key && project.zone >= 0 && project.city < 0 && !project.committing)
                count++;
            return count;
        }

        internal static RuralSettlement CivilSeatInProvince(EmpireWorld world, City city, int province)
        {
            if (city != null && province > 0)
                foreach (var s in RuralSettlementSystem.InCityShared(city))
                    if (CivilSeat(s) && ProvinceIdOf(world, s) == province) return s;
            return null;
        }

        // One walk may use the parent's existing land and the interior of
        // exactly one adjacent holding. Entering a second free province or
        // walking through another city is never a shortcut to a legal site.
        internal static bool TryFrontierPlot(EmpireWorld world, City city, out int[] path,
            SettlementSpacing.OpeningSurvey opening = null, HashSet<int> promised = null)
        {
            path = Array.Empty<int>();
            if (!CityExpansionPatch.CanExtendProvince(city) || SlotsUsed(city) >= DependencyLimit) return false;
            var map=world.Map;
            var units=map.NaturalProvinces;
            var blocked=PioneerLand.ReservedProvinces(world,PioneerLand.ReservedSites(world,-1));
            var rural=PioneerLand.RuralSites(world);
            var seen=new HashSet<int>{city.Tile};
            var free=new Dictionary<int,bool>();
            var walk=new List<(int Tile,int Parent,int Depth)>{(city.Tile,-1,0)};
            var choices=new List<(int Node,float Score)>();
            for (int i=0;i<walk.Count;i++)
            {
                var step=walk[i];
                if (step.Depth>=PioneerLand.MaxTravelSteps) continue;
                bool inside=world.TileCity[step.Tile]==city.Id;
                for(int dir=0;dir<4;dir++)
                {
                    int n=map.Neighbor(step.Tile,dir);
                    if(n<0 || seen.Contains(n))continue;
                    int owner=world.TileCity[n], pid=units.ProvinceAt(n);
                    if(pid<=0 || owner>=0 && owner!=city.Id ||
                        !inside && (owner>=0 || units.ProvinceAt(step.Tile)!=pid))continue;
                    if(!map.Habitable(n) || !SettlementGround.RoadTile(map,n) ||
                        !SettlementGround.RoadEdge(map,step.Tile,n))continue;
                    if(owner<0)
                    {
                        if(!free.TryGetValue(pid,out bool legal))
                            free[pid]=legal=!blocked.Contains(pid) && promised?.Contains(pid)!=true &&
                                WorldOps.ProvinceObstacle(world,n,city,held:blocked)==null;
                        if(!legal || !world.Claimable(n) || (inside && !CityExpansionPatch.CanClaimZone(city,world.CellAt(n))))continue;
                    }
                    if(opening==null && !PioneerLand.CanTraverse(world,n,city.Realm.Id,rural))continue;
                    seen.Add(n);
                    int index=walk.Count;
                    walk.Add((n,i,step.Depth+1));
                    if(owner>=0 || map.Buildings[n]!=Structure.None || map.Water[n]!=WaterKind.Land ||
                        rural?.Contains(n)==true || world.Distance(city.Tile,n)<1.8f) continue;
                    float soil=EmpireBootstrap.SiteScore(world,n);
                    if(soil<0)continue;
                    float distance=world.Distance(city.Tile,n);
                    // Prefer fertile plots with room to grow. A distant, well
                    // connected river terrace can eventually be a new capital.
                    float score=soil + .08f*Math.Min(8,distance) - .025f*step.Depth;
                    choices.Add((index,score));
                }
            }
            choices.Sort((a,b)=>a.Score!=b.Score ? b.Score.CompareTo(a.Score) : a.Node.CompareTo(b.Node));
            foreach(var choice in choices)
            {
                int at=choice.Node, tile=walk[at].Tile;
                if(opening!=null ? !opening.Farm(tile,out _,out _) :
                    !SettlementSpacing.Village(world,tile,SubordinateSettlementStage.Village,city.Id)) continue;
                path=new int[walk[at].Depth+1];
                for(int n=path.Length-1;n>=0;n--){path[n]=walk[at].Tile;at=walk[at].Parent;}
                return true;
            }
            return false;
        }

        internal static bool ReachablePlot(City city,int destination)
        {
            var world=city.World;
            var map=world.Map;
            int district=map.NaturalProvinces.ProvinceAt(destination);
            var seen=new HashSet<int>{city.Tile};
            var walk=new List<(int Tile,int Depth)>{(city.Tile,0)};
            for(int i=0;i<walk.Count;i++)
            {
                var step=walk[i];
                if (step.Depth>=PioneerLand.MaxTravelSteps) continue;
                bool free=world.TileCity[step.Tile]<0;
                for(int dir=0;dir<4;dir++)
                {
                    int n=map.Neighbor(step.Tile,dir);
                    if(n<0 || seen.Contains(n)) continue;
                    int owner=world.TileCity[n];
                    if(owner<0 ? map.NaturalProvinces.ProvinceAt(n)!=district : free || owner!=city.Id) continue;
                    if(!SettlementGround.RoadTile(map,n) || !SettlementGround.RoadEdge(map,step.Tile,n) ||
                        !free && owner<0 && !CityExpansionPatch.CanClaimZone(city,world.CellAt(n))) continue;
                    if(n==destination)return true;
                    seen.Add(n);
                    walk.Add((n,step.Depth+1));
                }
            }
            return false;
        }

        static bool CanPlaceDependency(EmpireWorld world, City city, int tile, out string reason)
        {
            reason = null;
            var provinces = world.Map.NaturalProvinces;
            if (provinces == null) return true;
            int pid = provinces.ProvinceAt(tile);
            if (pid <= 0 || pid == provinces.ProvinceAt(city.Tile))
                reason = "settlement_same_province_as_capital";
            else if (OwningAdminProvince(world, pid) != city)
                reason = "settlement_outside_capital";
            else if (world.Pioneers.Any(p=>provinces.ProvinceAt(p.DestinationTile)==pid))
                reason = "settlement_place_taken";
            else if (IsIncorporated(city,pid))
                reason = "settlement_place_urban";
            else if (CivilSeatInProvince(world, city, pid) != null)
                reason = "settlement_province_already_has_seat";
            else if (SlotsUsed(city) >= DependencyLimit)
                reason = "settlement_capital_full";
            return reason == null;
        }
    }
}
