using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // These slots borrow actual walkers only after the paid shifts,
        // household, watch, market and indoor staff have been assigned.
        const int VisitLimit=7;
        CityAmenityVisit[] guests,guestAt;
        float[] visitAgain;
        int nextVisitor,seatedAtKerb;
        internal int ActiveLeisureVisits { get; private set; }
        internal int SeatedVisitors { get; private set; }
        internal Vector3 FirstLeisureVisitor { get; private set; }

        void ClearLeisure()
        {
            if(guests==null)return;
            foreach(var visit in guests)visit.Clear();
            Array.Clear(guestAt,0,guestAt.Length);
            Array.Clear(visitAgain,0,visitAgain.Length);
            ActiveLeisureVisits=SeatedVisitors=nextVisitor=0;
            FirstLeisureVisitor=default;
        }

        bool LeisureOpen(CityBuildingKind? kind)=>!martialLaw && !Town.UnderSiegeBlockade &&
            CityAmenityVisit.Open(kind,solarMinute,Town.IsNight,Town.HasNightMarket,
                Town.StreetShower.Active,StreetRainAmount,squareSnow,squareTemperature,streetFilm);

        bool TakenForVisit(Vector2 address,Vector2 from)
        {
            foreach(var visit in guests)
                if(visit.Person!=null && ((visit.Address-address).sqrMagnitude<1 ||
                    (VisitPlane(visit.Path[0])-from).sqrMagnitude<2.6f*2.6f))return true;
            return false;
        }

        bool VisitSpace(int slot,Vector2 p)
        {
            const float space=.52f;
            for(int y=Bin(p.y-space);y<=Bin(p.y+space);y++)
            for(int x=Bin(p.x-space);x<=Bin(p.x+space);x++)
            for(int j=sidewalkBins[HashBin(x,y)]-1;j>=0;j=walkers[j].Next-1)
                if(j!=slot && (walkers[j].Point-p).sqrMagnitude<space*space)return false;
            return true;
        }

        bool ChairPresent(Vector2 address)
        {
            foreach(var garden in plan.Layout.Commons)
                if((address-Plane(garden.Seat(-1))).sqrMagnitude<.001f ||
                    (address-Plane(garden.Seat(1))).sqrMagnitude<.001f)return true;
            foreach(var spot in visibleVerge)
                if(spot.item==CityStreetFurniture.Kind.Bench &&
                    (VisitPlane(spot.at)-address).sqrMagnitude<.001f)return true;
            return false;
        }

        bool AvailableForVisit(TownCrowdResident r)=>r!=RoomResident && r!=Keeper &&
            r.FreeForLeisure && r.Route.ModernSidewalk && r.Route.HasPassingRoom &&
            (r.Record==null || Eligible(r.Record,site.City));

        void PrepareLeisure(bool pending,int cap)
        {
            SeatedVisitors=ActiveLeisureVisits=seatedAtKerb=0;
            FirstLeisureVisitor=default;
            bool accepting=!Engaged && !Town.UnderSiegeBlockade && !pending && cap>0 && plan.Era>=4 && streetDelta>0 &&
                frame.PixelsPerMetre>=3.2f && LampSurveyReady && vergeAccess!=null &&
                vergeStripes==ownStripes && !commuters && OpenRoom==null && closingRoom==null &&
                (LeisureOpen(CityBuildingKind.PocketPark) || LeisureOpen(CityBuildingKind.Eatery));
            if(guests==null)
            {
                if(!accepting)return;
                guestAt=new CityAmenityVisit[TownCrowdPopulation.Capacity];
                visitAgain=new float[guestAt.Length];
                guests=new CityAmenityVisit[VisitLimit];
                for(int i=0;i<guests.Length;i++)guests[i]=new CityAmenityVisit();
            }
            CityAmenityVisit free=null;
            foreach(var v in guests)
            {
                var r=v.Person;
                if(r==null){free=v;continue;}
                int slot=v.Slot;
                // A new census, a duty call or leaving the street layer has
                // priority. Never rebind a guest by slot number alone.
                if(slot>=cap || residents[slot]!=r || !AvailableForVisit(r) ||
                    pending && !continuingWalks.Contains(r.Route) || v.Back)
                {
                    guestAt[slot]=null;
                    visitAgain[slot]=streetTime+19+(r.Appearance%11);
                    v.Clear();free=v;
                    continue;
                }
                if(v.Site==null)seatedAtKerb++;
                bool leave=!LeisureOpen(v.Site?.Kind) || (v.Site==null ? !ChairPresent(v.Address) :
                    v.Site==OpenRoom || IsSiteWork(v.Site) || ruins.ContainsKey(v.Site));
                if(!v.PrepareStep(streetDelta,leave,out var goal))continue;
                var here=VisitPlane(v.At);
                var step=VisitPlane(goal);
                v.Step(goal,VisitSpace(slot,step) && !TrafficAtVisit(here,step));
            }
            if(free==null || !accepting)return;

            // A rotating budget bounds the local search even at maximum
            // census. A new guest must have a visible, accepted step on a
            // real route, clear of signals, queueing and doorway turns.
            int inspected=0;
            for(int i=0;i<Math.Min(32,cap);i++)
            {
                if(nextVisitor>=cap)nextVisitor=0;
                int slot=nextVisitor++;
                ref var w=ref walkers[slot];
                if(guestAt[slot]!=null || visitAgain[slot]>streetTime || w.Seen!=walkIteration ||
                    !w.InView || w.Held || w.Crossing || w.Door || !w.Walking && w.CanQueue)continue;
                var r=residents[slot];
                if(!AvailableForVisit(r) || r.Motion==TownStreetMotion.Work || r.Position!=w.Point ||
                    r.Route.SurfaceHeight(w.Travel)<.103f || r.Route.CrossingAhead(w.Travel-2.55f,
                        w.Travel+2.55f,0,out _,out _) || !VisitSpace(slot,w.Point))continue;
                if(VisitNearby(free,r))
                {
                    free.Start(slot,r,w.Travel,w.Clock,w.Returning);
                    guestAt[slot]=free;
                    return;
                }
                visitAgain[slot]=streetTime+.37f;
                if(++inspected==3)break;
            }
        }

        bool DrawLeisure(int slot,TownCrowdResident r)
        {
            var v=guestAt?[slot];
            if(v==null || v.Person!=r)return false;
            // Freeze only the route clock. On returning, the next normal
            // stride starts at exactly the accepted pavement sample.
            r.TrafficWait=streetTime-v.Clock;
            r.Position=VisitPlane(v.At);
            r.Motion=v.Resting || v.Waiting ? TownStreetMotion.Idle:TownStreetMotion.Walk;
            var forward=VisitPlane(v.Forward);
            RememberWalker(slot,r,forward,v.Travel,false,true,v.Returning,0);
            if(!frame.Visible(v.At,2.6f) ||
                WalkersDrawn+LabourersDrawn+PortersDrawn+DriversDrawn+TravellersDrawn>=actors.Limit)return true;
            var turn=Quaternion.LookRotation(v.Forward,Vector3.up);
            var job=v.Resting?v.Pose:LabourCycle.None;
            actors.Add(r,slot,Matrix4x4.TRS(v.At,turn,Vector3.one),
                job==LabourCycle.None?streetTime:streetTime+r.PoseOffset,job);
            r.Feet=v.At;
            r.Head=v.At+turn*(Vector3.up*1.68f+(v.Seated?LabourPose.SeatOffset:Vector3.zero));
            r.Drawn=walkers[slot].InView=true;
            WalkersDrawn++;
            if(ActiveLeisureVisits++==0)FirstLeisureVisitor=v.At;
            if(v.Seated)SeatedVisitors++;
            return true;
        }

        string LeisureActivity(TownCrowdResident r)
        {
            if(guests!=null && r!=null)
                foreach(var v in guests)
                    if(v.Person==r)return v.Resting?v.Action:v.Leaving?"沿原路返回人行道":
                        v.Site==null?"走向街边长椅":v.Site.Kind==CityBuildingKind.Eatery?"走向餐桌":
                        v.Site.Kind==CityBuildingKind.PocketPark?"去公园散步":"走向休闲场地";
            return r?.Activity;
        }
    }
}
