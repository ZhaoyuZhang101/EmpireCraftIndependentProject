using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        static Vector2 VisitPlane(Vector3 v)=>new(v.x,v.z);

        // Excursions never use a vehicle lane. Road junctions and clipped
        // corners are reserved independently of the current traffic phase.
        bool AlongPavement(CityPoint a,CityPoint b)
        {
            var g=plan.City.Graph;
            foreach(int id in g.EdgesNear(a,b,17))
            {
                var e=g.Edges[id];
                double half=g.PavedHalfWidth(e.Class);
                double drive=e.Bridge || e.Class is StreetClass.Rail or StreetClass.Expressway
                    ?half:half-(.32+half*.163);
                if(CityStreetFurniture.Overlaps(a,b,g.PA(e),g.PB(e),drive+.24))return false;
            }
            return true;
        }

        internal static bool VisitMeetsVehicle(Vector2 a,Vector2 b,Commuter rider,float dt)=>
            AcrossVehicle(a,b,rider.At,rider.Dir,rider.Half+.37f,
                rider.Half+.37f+rider.Speed*dt,rider.Width+.33f);

        bool TrafficAtVisit(Vector2 a,Vector2 b)
        {
            foreach(var rider in Riders)
            {
                if((rider.At-a).sqrMagnitude>18*18)continue;
                if(VisitMeetsVehicle(a,b,rider,streetDelta))return true;
            }
            foreach(var shipment in approaching)
                if((shipment.point-a).sqrMagnitude<4.8f*4.8f)return true;
            if(HasSurfaceTram && TramCrossing(a,b))return true;
            return ServingRail && (rail.Crossing(a,.75f) || rail.Crossing(b,.75f));
        }

        bool SafeVisit(CityAmenityVisit visit,bool leaving=false)
        {
            var access=vergeAccess;
            var except=visit.Site?.Footprint;
            if(access==null || visit.Site!=null && except==null)return false;
            CityPoint? seat=visit.Site==null ? OnLot(visit.Address) : null;
            for(int j=1;j<visit.Count;j++)
            {
                var from=VisitPlane(visit.Waypoint(j-1,leaving));var to=VisitPlane(visit.Waypoint(j,leaving));
                var a=OnLot(from);var b=OnLot(to);
                if(access.Parcels.FirstHitExcept(a,b,.28,except)!=null ||
                    access.Crops?.Blocked(a,b,.28)==true || access.Curtains?.Blocked(a,b,.28)==true ||
                    furnitureClearance?.Blocked(a,b,.27)==true || verge.BlocksWalk(a,b,seat) ||
                    changingFronts.BlocksWalk(a,b,null) || lightRail?.Occupied(a,b,.47)==true ||
                    !AlongPavement(a,b) || IntersectsApproach(a,b) || BlockedFootpath(a,b) ||
                    GateEntry(from,to,.43f) || !Town.IsUrbanDrySegment(from,to) ||
                    TrafficAtVisit(from,to))return false;
                // Do not use an open gate court as a place to linger. A
                // night order must never leave a guest on the wrong side.
                foreach(var door in reservationsAtGates)
                    if(CityAmenityVisit.ThroughGate(door,a,b))return false;
                foreach(var (_,door) in adjacentDoors)
                    if(CityAmenityVisit.ThroughGate(door,a,b))return false;
                if(visit.Site==null || j==1)
                {
                    if(NearGateHouse((a+b)*.5,CityPoint.Distance(a,b)*.5+.34) ||
                        InFold(to,.35f))return false;
                }
            }
            return true;
        }

        // Use the existing lot blocks and bounded lamp-survey neighbourhood.
        // No full-city building scan and no outstanding search per guest.
        bool VisitNearby(CityAmenityVisit visit,TownCrowdResident r)
        {
            var p=r.Position;
            var start=new Vector3(p.x,.104f,p.y);
            uint key=r.Appearance;
            int side=(key&1)==0?1:-1;
            if(seatedAtKerb<3 && LeisureOpen(null))
            foreach(var garden in plan.Layout.Commons)
            {
                // Divert only at a reachable park entrance or from its
                // existing walk. Preserve the source A* route for the return.
                var axis=garden.Axis;
                var delta=OnLot(p)-garden.Kerb;
                double station=CityPoint.Dot(delta,axis);
                if(station< -2.2 || station>(garden.Centre-garden.Kerb).Length-1 ||
                    Math.Abs(CityPoint.Dot(delta,axis.Perp))>(station<.4?1.43:.95) ||
                    TakenForVisit(Plane(garden.Seat(side)),p))continue;
                visit.Garden(start,garden,side);
                if(SafeVisit(visit) && SafeVisit(visit,leaving:true))return true;
            }
            const float reach=16;
            for(int iz=Block(p.y-reach);iz<=Block(p.y+reach);iz++)
            for(int ix=Block(p.x-reach);ix<=Block(p.x+reach);ix++)
            {
                if(!blocks.TryGetValue(new Vector2Int(ix,iz),out var lots))continue;
                foreach(var b in lots)
                {
                    if(b.Kind is not (CityBuildingKind.PocketPark or CityBuildingKind.Eatery or CityBuildingKind.Recreation)
                        || IsSiteWork(b) || b==OpenRoom || b==closingRoom || ruins.ContainsKey(b) ||
                        !LeisureOpen(b.Kind))continue;
                    var offset=b.Centre-OnLot(p);
                    double distance=CityPoint.Dot(offset,b.Axis.Perp)-b.Depth*.5;
                    if(distance<.25 || distance>5.8 || Math.Abs(CityPoint.Dot(offset,b.Axis))>2.15 ||
                        TakenForVisit(Plane(b.Centre),p))continue;
                    visit.Venue(start,b,side,(key&2)==0);
                    if(SafeVisit(visit))return true;
                }
            }
            if(!LeisureOpen(null) || seatedAtKerb>=3)return false;
            foreach(var spot in visibleVerge)
            {
                if(spot.item!=CityStreetFurniture.Kind.Bench)continue;
                var delta=start-spot.at;
                if(delta.sqrMagnitude>2.4f*2.4f)continue;
                var forward=spot.turn*Vector3.forward;
                if(Vector3.Dot(delta,forward)<.51f ||
                    Mathf.Abs(Vector3.Dot(delta,spot.turn*Vector3.right))>1.18f ||
                    TakenForVisit(VisitPlane(spot.at),p))continue;
                visit.Bench(start,spot.at,forward);
                if(SafeVisit(visit))return true;
            }
            visit.Clear();
            return false;
        }
    }
}
