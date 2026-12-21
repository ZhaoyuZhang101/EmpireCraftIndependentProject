#if UNITY_EDITOR
using System;
using UnityEngine;
using Kind=Orbis.Flat.CityBuildingKind;

namespace Orbis.Flat
{
    // Pure managed fixture. This runs without a scene, device or live census.
    // The separate CheckLeisureVisits observes the actual submitted actors.
    internal static class CityLeisureRegression
    {
        static void Require(bool ok,string issue)
        {
            if(!ok)throw new InvalidOperationException("Leisure: "+issue);
        }

        internal static string Run(CityCommon garden)
        {
            var town=new TownSite(-11,0,"","",false,1,default);
            var walk=new TownCrowdRoute(new[]{new Vector2(-14,0),new Vector2(14,0)},
                TownDistrict.Housing,1,1,null,true,null,new[]{(0f,0f),(.27f,.27f)});
            var home=new TownSettlement.StreetPerson{Id=TownSettlement.MaxCrew,Age=28,Name="Lin",Trade="居民"};
            var r=new TownCrowdResident(town,0,null,walk,81,false,registered:home);
            var gear=r.RainGearPref;
            Require(r.FreeForLeisure,"visitor eligibility");
            r.AtCourt=true;Require(!r.FreeForLeisure,"interior duty");r.AtCourt=false;
            r.Carrying=true;Require(!r.FreeForLeisure,"carrying goods");r.Carrying=false;
            r.AtWork=new CityBuilding();Require(!r.FreeForLeisure,"paid shift");r.AtWork=null;
            var gate=new GatePassage(default,new CityPoint(0,1),0,3,2);
            var a=new CityPoint(0,-4);var b=new CityPoint(0,4);
            Require(CityAmenityVisit.ThroughGate(gate,a,b) && CityAmenityVisit.ThroughGate(gate,b,a)
                && CityAmenityVisit.ThroughGate(gate,default,b) &&
                !CityAmenityVisit.ThroughGate(gate,new CityPoint(4,-4),new CityPoint(4,4)),"gate sweep");
            var car=new LivingCitySurface.Commuter{At=Vector2.zero,Dir=Vector2.right,Speed=6};
            Require(LivingCitySurface.VisitMeetsVehicle(new Vector2(3,-3),new Vector2(3,3),car,.15f)
                && !LivingCitySurface.VisitMeetsVehicle(new Vector2(4,-3),new Vector2(4,3),car,.15f),"vehicle sweep");
            var parcels=new CityParcelIndex();
            var owner=CityGeometry.Quad(default,new CityPoint(1,0),2,2);
            var wall=CityGeometry.Quad(new CityPoint(0,3),new CityPoint(1,0),.7,.25);
            parcels.Add(owner);
            Require(parcels.FirstHitExcept(a,b,.28,owner)==null,"own threshold");
            parcels.Add(wall);
            Require(parcels.FirstHitExcept(a,b,.28,owner)==wall,"second parcel");
            var markers=new CityStreetFurniture();
            markers.Reserve(default,1.21,CityStreetFurniture.Kind.Bench);
            Require(!markers.BlocksWalk(a,b,default(CityPoint)) && markers.BlocksWalk(a,b,null),"seat access");
            markers.Reserve(new CityPoint(0,2),.33,CityStreetFurniture.Kind.Lamp);
            Require(markers.BlocksWalk(a,b,default(CityPoint)),"lamp obstruction");

            // A bench on the left must not send the visitor up the
            // oncoming A* lane. Observe both halves of the round trip,
            // including a rain recall before reaching the bench.
            int gardenWalks=0;
            if(garden!=null)
            {
                var axis=garden.Axis;
                var forward=new Vector3((float)axis.X,0,(float)axis.Y);
                var right=new Vector3(forward.z,0,-forward.x);
                var kerb=new Vector3((float)garden.Kerb.X,.104f,(float)garden.Kerb.Y);
                float length=(float)(garden.Centre-garden.Kerb).Length;
                var visit=new CityAmenityVisit();
                foreach(int side in new[]{-1,1})
                foreach(bool recall in new[]{false,true})
                {
                    var start=kerb-forward*.82f;
                    visit.Garden(start,garden,side);
                    visit.Start(0,r,12,70,false);
                    int inside=0,outside=0;
                    bool seated=false;
                    float turnAt=-1;
                    for(int tick=0;tick<1600 && !visit.Back;tick++)
                    {
                        var last=visit.At;
                        float station=Vector3.Dot(last-kerb,forward);
                        bool rain=recall && station>length*.62f;
                        if(rain && turnAt<0)turnAt=station;
                        float dt=tick%2==0?.14f:.058f;
                        if(visit.PrepareStep(dt,rain,out var step))visit.Step(step,true);
                        Require((visit.At-last).magnitude<=dt*r.Stride+.0005f,"jumped across garden");
                        seated|=visit.Seated;
                        station=Vector3.Dot(visit.At-kerb,forward);
                        if(station<.25f || station>length-.25f)continue;
                        float lane=Vector3.Dot(visit.At-kerb,right)*(visit.Leaving?-1:1);
                        // The opposing stream tapers to the centre at the
                        // circuit entrance. Reserve .52 m even at that point.
                        if(!recall || !visit.Leaving || station<turnAt-1.1f)
                            Require(lane>=.52f && lane<.9f,"garden visitor met opposing walkers head-on");
                        if(visit.Leaving)outside++;else inside++;
                    }
                    Require(visit.Back && visit.At==start && seated!=recall && inside>0 && outside>0 &&
                        r.Route==walk && visit.Person==r,"garden round trip");
                    gardenWalks++;
                }
            }

            int trips=0,returns=0,seats=0,standing=0;
            foreach(Kind? kind in new Kind?[]{Kind.PocketPark,Kind.Recreation,Kind.Eatery,null})
            {
                bool Open(int minute,bool dark=false,bool rain=false,bool market=false)=>
                    CityAmenityVisit.Open(kind,minute,dark,market,rain,0,0,18,0);
                Require(Open(720) && !Open(720,rain:true) && !Open(90,true) &&
                    Open(1140,true,market:true)==(kind==Kind.Eatery),"solar/weather schedule");
                int variants=kind==Kind.Recreation?3:kind==null?1:2;
                for(int variant=0;variant<variants;variant++)
                for(int sign=-1;sign<=1;sign+=2)
                for(int quarter=0;quarter<4;quarter++)
                {
                    var path=new CityAmenityVisit();
                    var axis=CityPoint.FromAngle(.317+quarter*Math.PI*.5,1);
                    var forward=new Vector3((float)axis.Perp.X,0,(float)axis.Perp.Y);
                    if(kind==null)path.Bench(forward*1.3f+Vector3.up*.104f,Vector3.up*.017f,forward);
                    else
                    {
                        var (width,depth)=CityAmenityArt.Size(kind.Value);
                        var lot=new CityBuilding{Kind=kind.Value,Width=width,Depth=depth,Axis=axis};
                        for(int i=0;i<150 && CityAmenities.Variant(lot)!=variant;i++)
                            lot.Centre=new CityPoint(i*.73,1.21);
                        Require(CityAmenities.Variant(lot)==variant,"model variant");
                        var start=new Vector3((float)lot.Centre.X,.104f,(float)lot.Centre.Y)-forward*(depth*.5f+2);
                        path.Venue(start,lot,sign,quarter%2==0);
                    }
                    for(int reverse=0;reverse<2;reverse++)
                    {
                        path.Start(0,r,12,70,false);
                        bool paused=false;
                        for(int tick=0;tick<800 && !path.Back;tick++)
                        {
                            var last=path.At;
                            Require(!path.PrepareStep(0,false,out _) && path.At==last,"paused clock");
                            float dt=tick%2==0?.16f:.054f;
                            if(path.PrepareStep(dt,reverse==1 && tick==3,out var step))
                            {
                                path.Step(step,false);
                                Require(path.Waiting && path.At==last,"wait at occupied exit");
                                path.Step(step,true);
                            }
                            Require(Vector3.Distance(last,path.At)<=r.Stride*dt+.0005f,"travel discontinuity");
                            if(!path.Resting || paused)continue;
                            paused=true;
                            if(path.Seated)seats++;else standing++;
                            Require(path.At==path.Path[path.Count-1] && path.Forward.sqrMagnitude>.99f,"endpoint");
                        }
                        Require(path.Back && path.At==path.Path[0] && paused==(reverse==0) &&
                            path.Person==r && path.Travel==12 && path.Clock==70 &&
                            r.Route==walk && r.Household==home && r.RainGearPref.Equals(gear),"route/identity");
                        if(reverse==0)trips++;else returns++;
                    }
                }
            }
            return $"LEISURE TEST trips={trips} earlyReturns={returns} seated={seats} standing={standing} "+
                $"gates=4 vehicles=2 shifts=3 parcels=2 gardenWalks={gardenWalks}";
        }
    }
}
#endif
