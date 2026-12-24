using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal LivingCitySurface StreetView;
    }

    internal sealed partial class LivingCitySurface
    {
        internal TownRoadNetwork Roads;
        internal int PortersDrawn {get;private set;}
        internal int DriversDrawn {get;private set;}
        internal int CarriersDrawn=>vehicles.Count;
        internal int PackagesDrawn {get;private set;}
        internal Vector3 LastHub, LastPorter;
        internal float LastWheel;
        readonly List<(OverlandDispatch d, Vector3 centre, Vector3 along)> vehicles=new();
        readonly List<(OverlandDispatch d,TownCrowdResident worker,bool assistant)> freightCrew=new(8);
        readonly Dictionary<long,TownCrowdResident> porters=new();
        readonly Dictionary<long,TownCrowdResident> assistants=new();
        readonly List<long> retiredPorters=new();
        void ClearFreight()
        {
            porters.Clear(); assistants.Clear(); vehicles.Clear(); freightCrew.Clear(); retiredPorters.Clear(); approaching.Clear();
            TravellersDrawn=PortersDrawn=DriversDrawn=PackagesDrawn=0;
        }
        internal bool HasCarrier(OverlandDispatch d)
        {
            if(!Visible)return false;
            foreach(var item in vehicles)if(item.d==d)return true;
            return false;
        }
        internal bool FreightAt(Vector2 screen,out string text)
        {
            text=null;
            if(!Visible)return false;
            if(!ShipmentAt(screen,out var trip,out var assistant))return TransitAt(screen,out text);
            text=assistant?"随车搬运工 · 正在装卸":trip.Manifest();
            return true;
        }

        // The captain may be on foot supervising a hired porter. Hit-test the
        // actual presented bodies first so selecting the porter never opens
        // somebody else's family record.
        internal bool ShipmentAt(Vector2 screen,out OverlandDispatch trip,out bool assistant)
        {
            trip=null;
            assistant=false;
            if(!Visible || !frame.Viewport.Contains(screen))return false;
            float best=float.MaxValue;
            foreach(var body in freightCrew)
            {
                if(body.d.IsFinished || !HitTraveller(body.worker,screen,ref best))continue;
                trip=body.d;
                assistant=body.assistant;
            }
            if(trip!=null)return true;
            float radius=Mathf.Max(8,frame.PixelsPerMetre*1.25f);
            best=radius*radius;
            Vector3 nearest=default;
            foreach(var item in vehicles)
            {
                if(item.d.IsFinished)continue;
                var start=item.centre-item.along*1.7f;
                var end=item.centre+item.along*1.7f;
                var a=frame.Screen(start);
                var dir=frame.Screen(end)-a;
                float t=Mathf.Clamp01(Vector2.Dot(screen-a,dir)/Mathf.Max(.001f,dir.sqrMagnitude));
                float dist=(screen-(a+t*dir)).sqrMagnitude;
                if(dist>=best)continue;
                best=dist;
                trip=item.d;
                nearest=Vector3.Lerp(start,end,t);
            }
            if(trip!=null && HouseAt(screen,out var roof)!=null &&
                roof<Vector3.Dot(nearest-frame.Ground(screen,1024),frame.Forward)-.2f)trip=null;
            return trip!=null;
        }

        int CrewSlot=>TownCrowdPopulation.Capacity+TownSettlement.MaxCrew+TravellersDrawn+freightCrew.Count;

        void MarkWorker(OverlandDispatch d,TownCrowdResident worker,Vector3 foot)
        {
            worker.Drawn=true;
            worker.Feet=foot;
            worker.Head=foot+Vector3.up*1.68f;
            freightCrew.Add((d,worker,worker!=porters[d.Id]));
        }

        internal bool FindCaptain(TownPersonRef who,out TownCrowdResident captain)
        {
            captain=null;
            if(!Visible || !who.IsRecorded)return false;
            foreach(var body in freightCrew)
            {
                if(body.d.IsFinished || body.d.CaptainId!=who.Id || body.worker.Person!=who || body.assistant)continue;
                float best=float.MaxValue;
                if(!HitTraveller(body.worker,frame.Screen(body.worker.Head),ref best))continue;
                captain=body.worker;
                return true;
            }
            return false;
        }

        // Overland cargo retains its own clock. A vehicle beyond this frame
        // can reach a crossing before somebody stepping off the kerb clears it.
        internal float FreightDelta;
        readonly List<(TownRoadNetwork.CarrierPath path,OverlandDispatch trip,Vector2 point)> approaching=new();

        bool HaulConflict(TownCrowdResident walker,float edge,float travel,float lane,bool returning)
        {
            float end=walker.Route.PavementStop(travel,!returning);
            if(!walker.Route.CrossingAhead(edge,end,lane,out var from,out var to))return false;
            if(returning)(from,to)=(to,from);
            float length=Mathf.Abs(end-edge);
            var walk=(to-from)/length;
            float entered=Mathf.Abs(travel-edge);
            // A slower walker in front can shorten the next stride. QueueOnStreet
            // keeps a moving queue at or above 0.54 m/s on a marked crossing.
            float slow=walker.Stride;
            for(int i=0;i<residents.Count;i++)
            {
                ref var other=ref walkers[i];
                if(residents[i]==walker || !other.CanQueue || Vector2.Dot(other.Direction,walk)<.32f)continue;
                var diff=other.Point-from;
                float ahead=Vector2.Dot(diff,walk);
                if(ahead>=-.4f && ahead<length && Mathf.Abs(diff.x*walk.y-diff.y*walk.x)<1.2f)
                { slow=.54f;break; }
            }
            float until=(length-entered)/slow;
            foreach(var (path,trip,point) in approaching)
            {
                float stop=trip.HandlingFraction;
                float rate=FreightDelta/streetDelta*(path.Open ? 1f : .45f)/Mathf.Max(4,trip.TravelDurationSeconds);
                if(rate<=0)continue;
                float initial=trip.Returning?1-trip.Progress:trip.Progress;
                float wait=Mathf.Max(0,(stop-initial)/rate);
                float speed=path.Scale*rate/(1-2*stop);
                float metres=(float)(path.Length/site.Scale);
                float reach=length+4+Mathf.Max(0,until-wait)*speed*metres;
                if((point-from).sqrMagnitude>reach*reach)continue;
                bool forward=path.Forward;
                float t=path.Station;
                float step=Mathf.Min(.18f,1.8f/(speed*metres));
                var p=point;
                for(float start=0;start<until;)
                {
                    float finish=Mathf.Min(start+step,until);
                    float change=speed*Mathf.Max(0,finish-wait);
                    float next=Mathf.Clamp01(t+(forward?change:-change));
                    var q=site.LocalMetres(path.At(next));
                    var axis=q-p;
                    float distance=axis.magnitude;
                    if(distance<.0001f)
                    {
                        float look=1.17f/metres;
                        axis=site.LocalMetres(path.At(next+look))-site.LocalMetres(path.At(next-look));
                        if(!forward)axis=-axis;
                    }
                    // Intersect swept bodies over the same slice of time.
                    // A truck that has already passed must not block the kerb.
                    var a=from+walk*(entered+slow*start);
                    var b=from+walk*Mathf.Min(length,entered+walker.Stride*finish);
                    if(AcrossVehicle(a,b,p,axis.normalized,3.02f,3.48f+distance,1.39f))return true;
                    if((forward && next>=1 || !forward && next<=0) || finish<=wait)
                    {
                        float parked=finish<=wait?Mathf.Min(until,wait):until;
                        b=from+walk*Mathf.Min(length,entered+walker.Stride*parked);
                        if(AcrossVehicle(a,b,q,axis.normalized,3.02f,3.48f,1.39f))return true;
                        finish=parked;
                    }
                    p=q;
                    start=finish;
                }
            }
            return false;
        }

        Vector3 FreightPosition(TownRoadNetwork.CarrierPath path,float t)
        {
            var loc=path.At(t);
            var offset=site.LocalMetres(loc);
            var p=new CityPoint(offset.x,offset.y);
            float y=(float)plan.Layout.BridgeHeight(p);
            return new Vector3(offset.x,GateDeck(p,y+.045f),offset.y);
        }

        bool following;
        Vector3 focusVehicle;
        internal int TrafficYields {get;private set;}

        // On mixed streets pedestrians keep to the clear shoulder. On the
        // sidewalk graph wait at the kerb before a conflicting zebra crossing.
        void YieldToTraffic(TownCrowdResident r,float previous,ref float travel,float lane,bool returning,
            ref Vector2 direction,ref Vector2 across,ref bool stationary)
        {
            // A green indication is permission to enter, never a reason to
            // stop in the middle. WaitAtKerb accounts for the unused portion
            // of the step and refuses to pull a pedestrian back onto the kerb.
            if(!stationary && r.Route.ModernSidewalk && (StreetSignals!=null || Riders.Count>0 || HasSurfaceTram))
            {
                float edge=r.Route.PavementStop(travel,returning);
                if(edge!=travel && Mathf.Abs(edge-travel)<=streetDelta*r.Stride+.001f &&
                    r.Route.CrossingAhead(edge,edge+(returning?-3.6f:3.6f),lane,out var a,out var b,toFarKerb:true))
                {
                    bool wait=returning ? SignalStopsWalker(b,a) : SignalStopsWalker(a,b);
                    // An occupied crossing is still unsafe on green.
                    if(!wait && r.Companion==null)
                    {
                        foreach(var car in Riders)
                        {
                            float half=car.Half+.36f;
                            if(!AcrossVehicle(a,b,car.At,car.Dir,half,half,car.Width+.36f) &&
                                !SharesStripe(car,returning?b:a,returning?a:b))continue;
                            wait=true;
                            break;
                        }
                    }
                    if(wait && r.WaitAtKerb(previous,ref travel,returning,streetDelta))
                    {
                        r.Route.SampleLocal(travel,lane,out r.Position,out direction,out across);
                        stationary=true;
                        TrafficYields++;
                        return;
                    }
                }
            }
            if(!stationary && r.Route.ModernSidewalk && r.Companion==null && approaching.Count>0 && streetDelta>0)
            {
                float edge=r.Route.PavementStop(travel,returning);
                if(edge!=travel && Mathf.Abs(edge-travel)<=streetDelta*r.Stride+.001f &&
                    HaulConflict(r,edge,travel,lane,returning) && r.WaitAtKerb(previous,ref travel,returning,streetDelta))
                {
                    r.Route.SampleLocal(travel,lane,out r.Position,out direction,out across);
                    stationary=true;
                    TrafficYields++;
                    return;
                }
            }
            if(vehicles.Count==0 || r.Route.ModernSidewalk)return;
            foreach(var item in vehicles)
            {
                Vector2 pos=new Vector2(item.centre.x,item.centre.z);
                Vector2 f=new Vector2(item.along.x,item.along.z);
                var d=r.Position-pos;
                if(d.sqrMagnitude>100f)continue;
                float front=Vector2.Dot(d,f);
                var side=new Vector2(f.y,-f.x);
                float perpendicular=Vector2.Dot(d,side);
                if(Mathf.Abs(perpendicular)>2.12f)continue;
                float ahead=item.d.Stop==FreightStop.OnRoad ? 7f : 4.75f;
                if(front< -4.1f || front>ahead)continue;
                float ease=Mathf.Min(Mathf.SmoothStep(0,1,Mathf.InverseLerp(-4.1f,-2.36f,front)),
                    Mathf.SmoothStep(0,1,Mathf.InverseLerp(ahead,3.06f,front)));
                float room=(1.364f-Mathf.Abs(perpendicular))*ease;
                if(room<=0f)continue;
                var shifted=r.Position+side*(perpendicular<0?-room:room);
                var p=new CityPoint(shifted.x,shifted.y);
                if(Roads.StreetMaps?.Access(site.Key)?.Parcels.Blocked(p,p,.235)==true) continue;
                r.Position=shifted;
                TrafficYields++;
            }
        }

        bool MasksTrackedWagon(Vector3 centre,float height,float width,float depth,CityPoint axis)
        {
            if(!following || OpenRoom!=null || frame.PixelsPerMetre<10 || height<=1.25f)return false;
            var forward=frame.Forward;
            var behind=focusVehicle-centre;
            var segment=-forward*((height-1.2f)/Mathf.Max(.1f,-forward.y));
            float lo=0,hi=1;
            bool Intersects(CityPoint normal,float half)
            {
                float d=Vector3.Dot(behind,P(normal)),v=Vector3.Dot(segment,P(normal));
                if(Mathf.Abs(v)<.0001f)return Mathf.Abs(d)<half;
                float a=(-half-d)/v,b=(half-d)/v;
                lo=Mathf.Max(lo,Mathf.Min(a,b)); hi=Mathf.Min(hi,Mathf.Max(a,b));
                return lo<=hi;
            }
            return Intersects(axis,width*.5f+.46f) && Intersects(axis.Perp,depth*.5f+.46f);
        }

        void DrawFreight(long tracking)
        {
            following=false;
            TrafficYields=0;
            vehicles.Clear();
            freightCrew.Clear();
            approaching.Clear();
            TravellersDrawn=PortersDrawn=DriversDrawn=PackagesDrawn=0;
            if(Roads==null || frame.PixelsPerMetre<1.72f)return;
            Roads.StreetHouseholds(this);
            foreach(var link in Roads.Links)
            {
                if(link.Dispatches.Count==0 || link.TripLength<=.001*site.Scale)continue;
                bool modern=Roads.LinkUsesModernVehicles(link);
                foreach(var d in link.Dispatches)
                {
                    if(!d.IsFreight || d.IsFinished)continue;
                    var path=Roads.ProjectCarrier(link,d);
                    float t=path.Station;
                    Vector3 pos=FreightPosition(path,t);
                    if(plan.Era>=4 && FreightDelta>0 && frame.PixelsPerMetre>=2.8f)
                        approaching.Add((path,d,new Vector2(pos.x,pos.z)));
                    if(!frame.Visible(pos,4.5f))continue;
                    // Sample both sides: a parked vehicle at t=0 or t=1 must
                    // use its actual last road heading rather than atan2(0,0).
                    float look=(float)(1.17*site.Scale/path.Length)*(path.Forward?1:-1);
                    var vector=FreightPosition(path,t+look)-FreightPosition(path,t-look);
                    if(vector.sqrMagnitude<1e-8f)continue;
                    var along=vector.normalized;
                    var rot=Quaternion.LookRotation(along);
                    var basis=Matrix4x4.TRS(pos,rot,Vector3.one);
                    vehicles.Add((d,pos+Vector3.up,along));
                    if(tracking==d.Id){ following=true;focusVehicle=pos+Vector3.up*1.2f; }
                    var stop=d.Stop;
                    if(stop==FreightStop.OnRoad && FreightDelta>0)
                    {
                        if(modern)Motor(pos,6);
                        else Hear(WorldCue.Carriage,pos,68,.36f);
                    }
                    float metres=(float)(path.Rolled/site.Scale);
                    float phase=metres*2.56f;
                    void Part(FreightPart kind,Vector3 at,Quaternion pivot) =>
                        Enqueue(TownArchitecture.Carrier(kind),basis*Matrix4x4.TRS(at,pivot,Vector3.one));
                    Part(modern?FreightPart.Truck:FreightPart.Cart,Vector3.zero,Quaternion.identity);
                    float radius=modern?.41f:.571f;
                    LastHub=pos;
                    LastWheel=metres/radius;
                    var spin=Quaternion.AngleAxis(LastWheel*Mathf.Rad2Deg,Vector3.right)*Quaternion.Euler(0,0,90);
                    for(int s=-1;s<=1;s+=2)
                    {
                        if(modern)
                        {
                            Part(FreightPart.Tyre,new Vector3(s*.871f,radius,-1.45f),spin);
                            Part(FreightPart.Tyre,new Vector3(s*.871f,radius,1.54f),spin);
                        }
                        else Part(FreightPart.CartWheel,new Vector3(s*.872f,radius,-.83f),spin);
                    }
                    if(!modern)
                    {
                        float travel=stop==FreightStop.OnRoad ? 1f : 0;
                        float breathe=Mathf.Sin(streetTime*1.91f+(int)(d.Id%79));
                        float lift=.024f*Mathf.Abs(Mathf.Sin(phase))*travel+.012f*breathe;
                        Part(FreightPart.DraftHorse,new Vector3(0,lift,1.5f),Quaternion.identity);
                        Part(FreightPart.Tail,new Vector3(0,1.344f+lift,.646f),
                            Quaternion.Euler(9+6*breathe,0,13*Mathf.Sin(phase+streetTime*1.3f)));
                        for(int flank=-1;flank<=1;flank+=2)
                        for(int s=-1;s<=1;s+=2)
                        {
                            float tick=phase+(flank<0?Mathf.PI:0)+(s<0?Mathf.PI*.5f:0);
                            float kick=travel*Mathf.Sin(tick);
                            Part(s>0?FreightPart.NearLeg:FreightPart.FarLeg,
                                new Vector3(flank*.21f,.961f+.041f*travel*Mathf.Max(0,Mathf.Cos(tick)),1.5f+s*.516f),
                                Quaternion.Euler(22*kick,0,0));
                        }
                    }
                    if(!modern && stop==FreightStop.OnRoad && actors!=null && frame.PixelsPerMetre>=3f &&
                        PortersDrawn+DriversDrawn<8)
                    {
                        var driver=Member(d);
                        driver.Motion=TownStreetMotion.Idle;
                        var ride=basis*Matrix4x4.Translate(new Vector3(0,.776f,.41f));
                        actors.Add(driver,CrewSlot,ride,streetTime);
                        MarkWorker(d,driver,ride.MultiplyPoint3x4(Vector3.zero));
                        DriversDrawn++;
                    }
                    if(d.Payload.IsEmpty)continue;
                    // Stand on the side facing the receiving building. Loading and
                    // unloading both run from the same saved, paid consignment.
                    float side=1;
                    var bay=t<.5f ? link.BayA : link.BayB;
                    if(bay.HasValue && stop!=FreightStop.OnRoad)
                    {
                        var dest=bay.Value.Centre;
                        var terminal=t<.5f?link.A:link.B;
                        var centre=site.LocalMetres(terminal.Offset(new Vector2((float)dest.X,(float)dest.Y)));
                        var local=Quaternion.Inverse(rot)*(new Vector3(centre.x,0,centre.y)-pos);
                        side=local.x<0?-1:1;
                    }
                    DrawManifest(d,modern,basis,side);
                }
            }
            if(porters.Count==0)return;
            retiredPorters.Clear();
            foreach(var pair in porters)
            {
                bool keep=false;
                foreach(var item in vehicles)if(item.d.Id==pair.Key) {keep=true;break;}
                if(!keep)retiredPorters.Add(pair.Key);
            }
            foreach(long key in retiredPorters){porters.Remove(key);assistants.Remove(key);}
        }

        TownCrowdResident Member(OverlandDispatch trip)
        {
            var captain=site.City?.World?.Lives.FreightCaptain(trip);
            if(porters.TryGetValue(trip.Id,out var worker) && worker.Record==captain &&
                (captain!=null || worker.Name==trip.LeaderName))return worker;
            return porters[trip.Id]=captain!=null ? new TownCrowdResident(site,captain) :
                new TownCrowdResident(trip.LeaderName,trip.CrewSeed,TownProfession.Porter,trip.CrewFemale,
                    culture:trip.CultureFamily);
        }

        readonly OverlandCargoType[] cargoSlots=new OverlandCargoType[12];

        // A slot is a visual sample, never a change to the manifest. Give
        // each product a slot where possible, then fill by relative volume.
        internal static int PackLoad(OverlandCargoBundle cargo,bool truck,OverlandCargoType[] slots)
        {
            int total=cargo.TotalUnits;
            if (total==0) return 0;
            const int kinds=(int)OverlandCargoType.Iron;
            Span<byte> assigned=stackalloc byte[kinds+1];
            assigned.Clear();
            int distinct=0;
            for (int i=1;i<=kinds;i++) if (cargo.Get((OverlandCargoType)i)>0) distinct++;
            int count=Math.Min(Math.Min(truck?12:8,slots.Length),Math.Max(distinct,(total-1)/3+1));
            for (int k=0;k<count;k++)
            {
                int best=0;
                long bestVolume=0;
                for (int i=1;i<=kinds;i++)
                {
                    int volume=cargo.Get((OverlandCargoType)i);
                    if (volume<=0 || k<distinct && assigned[i]!=0) continue;
                    if ((long)volume*(assigned[best]+1)<=bestVolume*(assigned[i]+1)) continue;
                    best=i;
                    bestVolume=volume;
                }
                slots[k]=(OverlandCargoType)best;
                assigned[best]++;
            }
            return count;
        }

        void DrawManifest(OverlandDispatch trip,bool truck,Matrix4x4 basis,float side)
        {
            int packCount=PackLoad(trip.Payload,truck,cargoSlots);
            if(packCount==0)return;
            float booked=trip.LoadFraction*packCount;
            float deck=truck?.87f:.819f;
            bool handling=trip.Stop!=FreightStop.OnRoad;
            var shelf=new Vector3(side*2.23f,0,-1.54f);
            // The pallet is on the street apron and may not clip a shop.
            if(handling)
            {
                var depot=TownArchitecture.Carrier(FreightPart.Pallet);
                Enqueue(depot,basis*Matrix4x4.Translate(shelf));
            }
            for(int i=0;i<packCount;i++)
            {
                int k=i%(truck?6:4);
                Vector3 secured=new Vector3(((k&1)-.5f)*.63f,deck+(i/(truck?6:4))*.505f,
                    (k/2)*(truck?.885f:.878f)-(truck?1.69f:1.274f));
                float ratio=Mathf.Clamp01(booked-i);
                if(ratio<=0f && !handling)continue;
                // Only the current package travels through the worker's hands.
                // The rest of the shipment is checked in, inside the warehouse.
                if(ratio<=0f && i>Mathf.FloorToInt(booked)+1)break;
                var off=shelf+Vector3.up*.157f;
                var at=Vector3.Lerp(off,secured,Mathf.SmoothStep(0,1,ratio));
                at.y+=Mathf.Sin(ratio*Mathf.PI)*1.14f;
                if(ratio<=0f && i>Mathf.FloorToInt(booked))continue;
                PackagesDrawn++;
                var load=TownArchitecture.Carrier(TownArchitecture.Package(cargoSlots[i]));
                Enqueue(load,basis*Matrix4x4.TRS(at,Quaternion.identity,Vector3.one));
            }
            if(!handling || actors==null || frame.PixelsPerMetre<3f || PortersDrawn>=4)return;
            var worker=Member(trip);
            // Supervisors keep their actual face, rank and original rain gear.
            // Cargo belongs in a labourer's hands, never through an umbrella.
            if(worker.Record!=null && (!worker.RainGearPref.HandsFree ||
                (worker.Roles&(LifeRole.Noble|LifeRole.Renowned|LifeRole.Adventurer))!=0))
            {
                if(DriversDrawn+PortersDrawn<7 && DrawBudget>1)
                {
                    worker.Motion=TownStreetMotion.Idle;
                    var guard=basis*Matrix4x4.TRS(new Vector3(side*1.62f,.013f,.75f),
                        Quaternion.LookRotation(new Vector3(-side*.21f,0,-1)),Vector3.one);
                    actors.Add(worker,CrewSlot,guard,streetTime);
                    MarkWorker(trip,worker,guard.MultiplyPoint3x4(Vector3.zero));
                    DriversDrawn++;
                }
                if(!assistants.TryGetValue(trip.Id,out worker))
                {
                    uint id=TownCrowdResident.Hash(trip.CrewSeed^0x9bbd412bu);
                    assistants[trip.Id]=worker=new TownCrowdResident("随车搬运工",id,TownProfession.Porter,
                        (id&1)==0,culture:trip.CultureFamily);
                }
            }
            if(DrawBudget<=0)return;
            float turn=Mathf.Repeat(booked,1f);
            float swing=Mathf.SmoothStep(0,1,turn);
            var position=new Vector3(side*(1.78f-swing*.41f),.013f,-.92f);
            var forward=Vector3.Slerp(new Vector3(side*.56f,0,-.7f),new Vector3(-side,0,.54f),swing);
            var mat=basis*Matrix4x4.TRS(position,Quaternion.LookRotation(forward),Vector3.one);
            worker.Motion=TownStreetMotion.Work;
            LastPorter=mat.MultiplyPoint3x4(Vector3.zero);
            actors.Add(worker,CrewSlot,mat,turn*LabourPose.Period(LabourCycle.Hoist),LabourCycle.Hoist);
            MarkWorker(trip,worker,LastPorter);
            PortersDrawn++;
        }
    }
}
