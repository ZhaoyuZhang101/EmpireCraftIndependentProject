// Copy beside LivingCityPlayProbe in the disposable validation project.
// -cityMode Production exercises finite stocks, motion and actual staffed lots.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using EC=EmpireCraft.Core;
using Counter=Orbis.Flat.CityProvisions.Station;
using Emergency=Orbis.Flat.CityInteriorMotion.Emergency;
using Clinic=Orbis.Flat.CityInteriorMotion.Clinic;
using Loom=Orbis.Flat.CityInteriorMotion.Loom;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Validate staffing, raw stock and the actual town-save envelope on an
        // isolated mature settlement, not the player's construction progress.
        internal TownSettlement ProvisionFixture()
        {
            var fixture=new TownSettlement(Site.Name,Vector2.zero,true,false,Site.Key);
            fixture.ResetBuildings(fixture.Lots.Length);
            fixture.Site=Site;
            fixture.WorkWorld=WorkWorld;
            fixture.CityId=CityId;
            fixture.RealmId=RealmId;
            fixture.DevelopmentDay=DevelopmentDay;
            return fixture;
        }
        internal CityProvisions ExchangeProvision(CityProvisions next)
        {
            var old=Provision;
            Provision=next;
            return old;
        }
    }

    internal sealed partial class LivingCitySurface
    {
        // A seek is used only to frame each shot. Subsequent observations use
        // Tick and actual actor ownership, renderer and street-clock deltas.
        internal void SeekProduction(float clock)
        {
            streetTime=clock;
            for(int i=0;i<staffCount;i++)staff[i].Placed=false;
        }

        internal bool CrewIsUnique()
        {
            var present=new HashSet<TownCrowdResident>();
            for(int i=0;i<staffCount;i++)
            {
                var s=staff[i];
                if(!s.Present)continue;
                if(s.Person==null || !s.Person.AtCourt || !present.Add(s.Person) ||
                    s.Slot>=residents.Count || residents[s.Slot]!=s.Person || s.Person.AtWork!=null ||
                    s.Person==Keeper || walkers[s.Slot].InView)return false;
            }
            return true;
        }

        internal string TradeCrew()=>string.Join(", ",staff.Take(staffCount).Where(s=>s.Present)
            .Select(s=>$"{s.Slot}:{s.Task}/{s.Label}"));
        internal int[] ServingGuests()=>staff.Take(staffCount).Where(s=>s.Present)
            .Select(s=>s.Person.Person.Id).ToArray();
        internal bool ClinicMatch(LabourCycle action)=>staffCount>=2 &&
            (OnTask(0,action) || action==LabourCycle.Cook && OnTask(2,action) && OnTask(0,LabourCycle.Converse)) &&
            OnTask(1,action==LabourCycle.TakePulse?LabourCycle.SitPulse:LabourCycle.SitRest);
        internal bool DoctorClear()
        {
            var at=staff[0].At;
            return at.x>.64f+.15f/RoomScale.x || at.z>1.254f+.13f/RoomScale.z;
        }

        internal bool DeliveryDestination(CityBuilding b)
        {
            if(!assignedOvens)
            {
                IndexBusinesses();
                SurveyBakeries();
            }
            return flourRoutes.ContainsKey(b);
        }

        // Cut and restore the active supplier while the bakery is still open.
        // Only the disposable play probe may edit a local survey this way.
        internal (int before,int reduced,int restored,bool valid) TestMillClosure()
        {
            var oven=OpenRoom;
            if(oven==null || !flourRoutes.TryGetValue(oven,out var route))return default;
            var mill=mills[route.source];
            var old=InteriorFlour;
            if(ruins.ContainsKey(mill) || old.Received<=0)return default;
            int before=flourRoutes.Count, reduced=0;
            bool valid=false;
            try
            {
                ruins.Add(mill,new Scar(1,0,3));
                CheckFlourClosures();
                AdvanceShift();
                var replacement=ProvisionShop(Counter.Mill);
                reduced=flourRoutes.Count;
                bool rerouted=flourRoutes.TryGetValue(oven,out var other);
                valid=replacement!=mill && !flourRoutes.Values.Any(r=>mills[r.source]==mill) &&
                    (rerouted ? CounterAvailable(mills[other.source]) : InteriorFlour.Received==0);
            }
            finally
            {
                CheckFlourClosures();
                ruins.Remove(mill);
                AdvanceShift();
            }
            return (before,reduced,flourRoutes.Count,valid && flourRoutes.TryGetValue(oven,out var back) &&
                back==route && InteriorFlour.Received==old.Received && InteriorFlour.Dispatched==old.Dispatched);
        }

        internal bool DrawEmptyBench(bool noWorkers)
        {
            var saved=interiorShift;
            int n=staffCount;
            try
            {
                if(noWorkers)staffCount=0;
                else interiorShift=new CityInteriorShift(0,0,0,0,true,false,0);
                DrawProcessing();
                return !InteriorWorking && InteriorEffects==0 &&
                    (noWorkers || InteriorInputPacks==0 && InteriorFinishedPacks==0);
            }
            finally {interiorShift=saved;staffCount=n;}
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckClinicReach()
        {
            float gap=0,stroke=0,pull=0,rest=1;
            for(int i=0;i<LabourPose.Frames;i++)
            {
                var patient=LabourPose.At(LabourCycle.SitPulse,i).Left-Vector3.forward*LabourPose.SeatOffset.z;
                var doctor=LabourPose.At(LabourCycle.TakePulse,i).Right;
                var hand=new Vector3(-doctor.x,doctor.y,2*Clinic.Reach-doctor.z);
                gap=Mathf.Max(gap,Vector3.Distance(hand,patient));
                Check(patient.y>=.848f && patient.y<.906f && hand.y>patient.y &&
                    Mathf.Abs(patient.x+.163f)<.014f && Mathf.Abs(patient.z-Clinic.Reach)<.018f,
                    "patient missed the pulse rest");
                float time=LabourPose.Period(LabourCycle.OpenDrawer)*i/LabourPose.Frames;
                float shift=LivingCitySurface.DrawerPull(time);
                var grip=LabourPose.At(LabourCycle.OpenDrawer,i).Right;
                float error=Vector3.Distance(new Vector3(.116f,1.103f,.557f-shift),grip);
                stroke=Mathf.Max(stroke,error);
                pull=Mathf.Max(pull,shift);rest=Mathf.Min(rest,shift);
            }
            Report($"CLINIC wrist gap={gap:F3}m handle error={stroke:F3}m travel={pull-rest:F3}m frames={LabourPose.Frames}");
            Check(gap<.115f && stroke<.02f && pull-rest>.164f,"floating wrist or stuck medicine drawer");
        }

        static void CheckLoom()
        {
            float clearance=1,front=0,back=0,reedGap=1;
            int runs=0;
            for(int i=0;i<480;i++)
            {
                var pick=new Loom(i/480f);
                float x=Math.Abs(pick.Shuttle);
                if(x<.86f+.122f)
                {
                    float room=Math.Abs(pick.Shed)*(Loom.Race-.054f-Loom.Front)/(Loom.Harness-Loom.Front);
                    clearance=Math.Min(clearance,room-.059f-.014f-.054f*(Loom.Rear-Loom.Fell)/(Loom.Back-Loom.Front));
                    if(i<240)front=Math.Max(front,pick.Shed);else back=Math.Min(back,pick.Shed);
                }
                if(Math.Abs(Loom.Race-pick.Reed)<.087f)
                {
                    runs++;
                    reedGap=Math.Min(reedGap,x-.122f-.947f);
                }
            }
            var last=new Loom(1);var start=new Loom(0);
            Report($"LOOM shed={front:F3}/{back:F3}m min-thread={clearance:F3}m reed={reedGap:F3}m passes={runs}");
            Check(front>.24f && back<-.24f && clearance>.005f && runs>0 && reedGap>.005f &&
                last.Shuttle==start.Shuttle && last.Beat==start.Beat && last.Shed==start.Shed,
                "loom hit a warp thread, reed or cycle seam");
        }

        static void CheckFlourTransfers()
        {
            int samples=0, delivered=0;
            foreach(int source in new[]{0,1,7,26,750})
            foreach(int distance in new[]{0,61,899})
            foreach(int outlets in new[]{1,2,5})
            {
                const uint key=61;
                var stock=new TownCargo{Grain=source};
                int last=0;
                for(int minute=0;minute<1440;minute++)
                {
                    var mill=CityInteriorProgram.Sample(CityInteriorUse.Mill,minute,key,stock,800,0,1);
                    int sent=0,received=0,used=0;
                    for(int rank=0;rank<outlets;rank++)
                    {
                        var bakery=CityInteriorDeliveries.Bakery(minute,(uint)(70+rank),800,0,
                            key,source,distance,rank,outlets,out var r);
                        Check(r.Received>=0 && r.Received<=r.Dispatched && r.Minutes>=4 &&
                            bakery.Inbound==r.Received && bakery.Used<=bakery.Inbound && bakery.Shipped<=bakery.Made &&
                            bakery.Made<=4*bakery.Used && (r.Received>0 || !bakery.Producing),"invalid bakery receipt");
                        sent+=r.Dispatched;received+=r.Received;used+=bakery.Used;samples++;
                    }
                    var loaded=CityInteriorProgram.Sample(CityInteriorUse.Mill,
                        Math.Max(0,minute-(3+Math.Max(1,(distance+59)/60))),key,stock,800,0,1);
                    Check(sent==mill.Shipped && received==loaded.Shipped && used<=received && received>=last,
                        "flour teleported or used twice");
                    last=received;
                }
                delivered+=last;
            }
            var empty=CityInteriorProgram.Sample(CityInteriorUse.Coffee,900,65,new TownCargo{Meat=80},500,0,1);
            Check(!empty.Producing && empty.Inbound==0 && empty.Made==0,"meat at coffee machine");
            Report($"DELIVERIES receipts={samples} flour={delivered} minutes=1440 outlets=1/2/5 metres=0/61/899");
        }

        static void CheckIndustrialMotion()
        {
            var last=new CityInteriorMotion.Weld(0);
            var oldLift=new CityInteriorMotion.Lift(0);
            int contacts=0,lifts=0;
            for(int i=1;i<=6000;i++)
            {
                float t=i/6000f;
                var head=new CityInteriorMotion.Weld(t);
                Check(Math.Abs(head.TipX-last.TipX)<.002f && Math.Abs(head.TipY-last.TipY)<.002f,
                    "welding head skipped a pitch");
                if(head.Contact)
                {
                    Check(Math.Abs(head.TipX-head.Workpiece)<.0001f && Math.Abs(head.TipY-1.401f)<.0001f,
                        "welder missed blank");
                    contacts++;
                }
                var lift=new CityInteriorMotion.Lift(t);
                Check(Math.Abs(lift.Cab-oldLift.Cab)<.004f && Math.Abs(lift.Fork-oldLift.Fork)<.003f,"vehicle teleported");
                if(oldLift.Visible && lift.Visible)
                    Check(Math.Abs(lift.LoadX-oldLift.LoadX)<.004f && Math.Abs(lift.LoadY-oldLift.LoadY)<.003f &&
                        Math.Abs(lift.LoadZ-oldLift.LoadZ)<.003f,"load lost at transfer");
                if(lift.OnFork)
                {
                    Check(Math.Abs(lift.Cab-lift.LoadX-CityInteriorMotion.Lift.Reach)<.0001f &&
                        Math.Abs(lift.LoadY-lift.Fork-.064f)<.0001f,"detached load");
                    lifts++;
                }
                last=head;
                oldLift=lift;
            }
            Check(contacts>2000 && lifts>2400 && Math.Abs(last.TipX-new CityInteriorMotion.Weld(0).TipX)<.0001f &&
                Math.Abs(oldLift.Cab-CityInteriorMotion.Lift.Park)<.0001f,"work cycle never closed");
            Report($"FACTORY samples=6000 contacts={contacts} load={lifts} drift<0.1mm");
        }

        static void CheckEmergencyMotion()
        {
            // Project the entire rotating stretcher, including its handle.
            // The only allowed intersection with the van is a straight
            // transfer above the deck through fully opened rear doors.
            int loading=0,unloading=0,turns=0,handovers=0,grips=0,releases=0;
            float gap=float.PositiveInfinity;
            var old=new Emergency(0);
            float[] scales={.6f,.7f,.75f,.82f,1,1.32f};
            for(int i=0;i<=7200;i++)
            {
                float t=i/7200f;
                var m=new Emergency(t);
                float s=Mathf.Sin(m.Yaw*Mathf.Deg2Rad),c=Mathf.Cos(m.Yaw*Mathf.Deg2Rad);
                float xmin=m.TrolleyX-1.103f*s-.367f*c,xmax=m.TrolleyX+.946f*s+.367f*c;
                float zmin=m.TrolleyZ-1.103f*c-.367f*s,zmax=m.TrolleyZ+.946f*c+.367f*s;
                float rear=m.Van-1.914f;
                Check(Math.Abs(m.Yaw-old.Yaw)<.3f && Math.Abs(m.TrolleyX-old.TrolleyX)<.01f &&
                    Math.Abs(m.TrolleyZ-old.TrolleyZ)<.01f,"trolley jumped");
                if(zmin<Emergency.Entrance+.811f)
                {
                    if(xmin<rear+.051f && xmax>rear-.051f)
                    {
                        Check(m.Doors>.998f && m.Yaw==90 && Math.Abs(m.TrolleyZ-Emergency.Entrance)<.001f,
                            "stretcher crossed a hinge, a shut door or a side wall");
                        if(m.Boarding)unloading++;else loading++;
                    }
                    if(m.Wheels>.001f)
                        Check(m.TrolleyX+.694f*s+.327f*c<m.Van-1.86f,"stretcher wheel through loading deck");
                    if(m.Yaw<90)Check(xmax<rear-.79f*m.Doors,"stretcher turned before clearing the rear doors");
                }
                if(m.Yaw>0 && m.Yaw<90)turns++;
                if(zmax>1.18f)Check(xmin>-2.625f && xmax<2.158f && zmax<3.565f,"stretcher in bed or monitor");
                if(m.Admission>0 && m.Admission<1)
                {
                    Check(m.Yaw==0 && Math.Abs(m.TrolleyX-1.655f)<.001f &&
                        Math.Abs(m.TrolleyZ-Emergency.BedZ)<.001f,"moving trolley during handoff");
                    handovers++;
                }
                foreach(float sx in scales)
                foreach(float sz in scales)
                {
                    var worker=m.AlongBed(sx,sz,true);
                    Check(worker.z> -3.5f && worker.x> -3.53f,"porter hit entry wall or stairs");
                    if(worker.gripping!=old.AlongBed(sx,sz,true).gripping)
                    {
                        if(worker.gripping)grips++;else releases++;
                    }
                    float reachX=(m.TrolleyX-Emergency.Handle*s-worker.x)*sx;
                    float reachZ=(m.TrolleyZ-Emergency.Handle*c-worker.z)*sz;
                    float reach=Mathf.Sqrt(reachX*reachX+reachZ*reachZ);
                    Check(worker.gripping?Math.Abs(reach-.543f)<.0001f:reach>.5429f && m.Yaw==90,
                        "porter lost the handles or pushed an empty space");
                    Check(!worker.gripping || m.Wheels>0 || m.Doors>.998f,"porter reaching through ambulance doors");
                    if(!m.WalkingOut)continue;
                    float dx=(m.ExitX-worker.x)*sx,dz=(m.ExitZ-worker.z)*sz;
                    gap=Math.Min(gap,Mathf.Sqrt(dx*dx+dz*dz));
                    if(m.ExitZ< -3.5f)Check(Math.Abs(m.ExitX)<.4f,"patient missed exit");
                }
                old=m;
            }
            Check(grips==36 && releases==36 && gap>.6f && turns>800 && loading>300 && unloading>300 && handovers>350 &&
                old.Doors==0 && old.Wheels==0,"incomplete emergency call or blocked discharge");
            Report($"WARD samples=7201 plots=36 door-out={unloading} door-back={loading} turns={turns} handover={handovers} grip/release={grips}/{releases} gap={gap:F3}m");
        }

        static void CheckRetailMotion()
        {
            for(int quantity=0;quantity<6;quantity++)
            for(int present=0;present<8;present++)
            {
                bool courier=(present&1)!=0,counter=(present&2)!=0,tray=(present&4)!=0;
                var q=new CityInteriorMotion.Collection(quantity,courier,counter,tray);
                int slots=(courier?1:0)+(counter?1:0)+(tray?1:0);
                int served=(q.Courier?1:0)+(q.Counter?1:0)+(q.Tray?1:0);
                Check(served==Math.Min(slots,quantity) && (!q.Courier || courier) &&
                    (!q.Counter || counter) && (!q.Tray || tray),"order promised twice");
            }
            const int samples=6000;
            var first=new CityInteriorMotion.Checkout(0);
            var previous=first;
            int scans=0,belt=0,detections=0;
            for(int n=1;n<=samples;n++)
            {
                var p=new CityInteriorMotion.Checkout(n/(float)samples);
                if(p.Scan)
                {
                    Check(Math.Abs(p.X-CityInteriorMotion.Checkout.Beam)<.151f &&
                        p.Y>.961f && p.Y<.973f && p.Z>1 && Math.Abs(p.CartZ-.104f)<.001f,"scanner missed package");
                    scans++;if(!previous.Scan)detections++;
                }
                Check(Math.Abs(previous.CartZ-p.CartZ)<.004f && Math.Abs(previous.X-p.X)<.004f &&
                    Math.Abs(previous.Y-p.Y)<.004f && Math.Abs(previous.Z-p.Z)<.004f,"packet jumped");
                if(p.Z>=.45f){Check(p.Y>.93f,"package passed through counter");belt++;}
                Check(p.CartZ<.105f,"cart passed through counter");
                previous=p;
            }
            Check(scans>36 && detections==1 && belt>1200 && previous.X==first.X &&
                previous.Y==first.Y && previous.Z==first.Z,"shopping run did not close");
            Report($"TILL scans={detections} detected samples={scans} on belt={belt} order allocations=48");
        }

        static void CheckStationMotion()
        {
            int observed=0,entries=0;
            float minimum=100;
            for(int side=0;side<2;side++)
            for(int i=0;i<=1400;i++)
            {
                float t=i*.005f;
                float gap=CityInteriorMotion.Doorway(t);
                Check(gap>=0 && gap<=1,"train doors out of bounds");
                for(int slot=0;slot<6;slot++)
                {
                    var p=new CityInteriorMotion.Passenger(slot,t,side==0);
                    if(p.Inside)continue;
                    if(p.Z>=1.52f)
                    {
                        Check(gap>.998f && Math.Abs(Math.Abs(p.X)-1.879f)<.01f,"passenger hit a closed door");
                        entries++;
                    }
                    if(p.Z> -1.67f && p.Z<-.212f)
                        Check(Math.Abs(Math.Abs(p.X)%1.167f-.5835f)<.002f,"passenger hit a turnstile");
                    for(int j=0;j<slot;j++)
                    {
                        var q=new CityInteriorMotion.Passenger(j,t,side==0);
                        if(q.Inside)continue;
                        float d=(q.X-p.X)*(q.X-p.X)+(q.Z-p.Z)*(q.Z-p.Z);
                        minimum=Math.Min(minimum,d);
                    }
                    observed++;
                }
            }
            minimum=(float)Math.Sqrt(minimum);
            Check(minimum>.486f && entries>0,"platform queues intersect: "+minimum);
            Report($"STATION samples={observed} doorEntries={entries} closest={minimum:F3} m");
        }

        static void CheckStudyMotion()
        {
            int frames=0,shapes=0;
            foreach(float sx in new[]{.63f,1f,1.34f})
            foreach(float sz in new[]{.68f,1f,1.32f})
            for(int age=0;age<3;age++)
            {
                var scale=new Vector3(sx,1,sz);
                var first=LivingCitySurface.SchoolShot(0,age,scale);
                var last=first;
                for(int i=1;i<=1200;i++)
                {
                    var p=LivingCitySurface.SchoolShot(i/1200f,age,scale);
                    Check((last-p).sqrMagnitude<.002f && p.y>.149f && p.y<2.965f && p.x>2.598f &&
                        p.x<4.622f && p.z<2.651f && p.z>-2.02f,"student ball discontinuity");
                    last=p;frames++;
                }
                var rim=LivingCitySurface.SchoolShot(.536f,age,scale);
                Check((last-first).sqrMagnitude<1e-6f && (rim-new Vector3(3.537f,2.123f,2.496f)).sqrMagnitude<1e-6f,
                    "school shot missed hand or rim");
            }
            foreach(CityStreetHouses.Region region in Enum.GetValues(typeof(CityStreetHouses.Region)))
            for(int era=0;era<=5;era++)
            for(int variant=0;variant<=5;variant++)
            {
                var cap=CityInteriorArt.FoldedRoof(region,era,variant);
                try
                {
                    var bounds=cap.bounds;
                    Check(bounds.max.y<=.341f && bounds.min.y>=-.001f && bounds.max.x<=5 && bounds.min.x>=-5 &&
                        bounds.max.z<=4 && bounds.min.z>=-4 && cap.vertexCount>160,
                        $"bad neighbour roof {region} E{era}.{variant} vertices={cap.vertexCount} bounds={bounds.min:F4}/{bounds.max:F4}");
                    shapes++;
                }
                finally { UnityEngine.Object.Destroy(cap); }
            }
            Report($"SCHOOL samples={frames} ages=child/teen/adult roofShapes={shapes}");
        }

        static int ProductionDifference(LivingCitySurface v,Color32[] a,Color32[] b)
        {
            int w=cam.pixelWidth,h=cam.pixelHeight;
            var mid=v.Frame.Screen(v.ValidationRoomPoint(0,.847f,0));
            float r=v.Frame.PixelsPerMetre*Mathf.Abs(v.Frame.Forward.y);
            int xLimit=(int)(3.61f*v.RoomScale.x*r),yLimit=(int)(2.93f*v.RoomScale.z*r);
            int count=0;
            for(int y=Mathf.Max(0,(int)mid.y-yLimit);y<Mathf.Min(h,(int)mid.y+yLimit);y++)
            for(int x=Mathf.Max(0,(int)mid.x-xLimit);x<Mathf.Min(w,(int)mid.x+xLimit);x++)
            {
                int i=x+y*w;
                int gap=Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].b-b[i].b);
                if(gap>47)count++;
            }
            return count;
        }

        static async Task CheckProvisionCounter(LivingCitySurface v)
        {
            var town=v.Town;
            int today=town.ProvisionDay;
            Check(today>=-1 && town.WorkWorld==app.World && town.Site?.Key==site.Key,"unknown kitchen date");
            var fixture=town.ProvisionFixture();
            var stores=FlatHarvestResources.Of(town.WorkWorld);
            var camp=stores.Camp;
            bool hadLocal=stores.Cities.TryGetValue(town.CityId,out var local);
            bool hadRealm=stores.Realms.TryGetValue(town.RealmId,out var realm);
            var before=(camp.Grain,camp.Fish,camp.Fruit,camp.Meat);
            double midnight=today-site.Location.Longitude/(2*Math.PI);
            CityProvisions bill;
            const int openingTest=431, ovenTest=481;
            var bin=new HarvestStockpile {Grain=60,Fruit=25,Fish=11,Meat=9};
            try
            {
                var regional=new HarvestStockpile{Grain=60,Fruit=25,Fish=11,Meat=9};
                stores.Cities[town.CityId]=bin;
                stores.Realms[town.RealmId]=regional;
                camp.Grain=60;
                camp.Fruit=25;
                camp.Fish=11;
                camp.Meat=9;
                fixture.ProvisionMeals(midnight,midnight+openingTest/1440d);
                var issued=fixture.DailyProvisions;
                Check(issued!=null && issued.Grain>=4 && issued.Worked==openingTest-CityProvisions.Opening &&
                    issued.At(Counter.Mill).Working && issued.Produce>0 && bin.Grain==60-issued.Grain &&
                    issued.Fish==5 && issued.Meat==3 && issued.Fruit>0 &&
                    bin.Fruit==25-issued.Fruit && bin.Meat==9-issued.Meat && bin.Fish==11-issued.Fish &&
                    regional.Grain==bin.Grain && camp.Fruit==bin.Fruit && regional.Fish==bin.Fish &&
                    regional.Meat==bin.Meat && camp.Fish==bin.Fish && camp.Meat==bin.Meat,
                    "staffed town failed to issue a single morning order");
                // Reload into a detached town, so registering the old work
                // record cannot move any of the world's reserved farm paths.
                var copy=new TownSettlement(site.Name,Vector2.zero,true,false,site.Key);
                copy.RestoreWork(fixture.CaptureWork());
                bill=copy.Provision;
                Check(bill!=null && bill.Through==issued.Through && bill.Worked==issued.Worked &&
                    bill.Grain==issued.Grain && bill.Fruit==issued.Fruit && bill.Fish==issued.Fish &&
                    bill.Meat==issued.Meat,"missing kitchen after town load");
                fixture.ProvisionMeals(midnight,midnight+openingTest/1440d);
                Check(bin.Grain==60-issued.Grain && bin.Fruit==25-issued.Fruit &&
                    bin.Fish==11-issued.Fish && bin.Meat==9-issued.Meat,"repeated kitchen withdrawal");
            }
            finally
            {
                (camp.Grain,camp.Fish,camp.Fruit,camp.Meat)=before;
                if(hadLocal)stores.Cities[town.CityId]=local;else stores.Cities.Remove(town.CityId);
                if(hadRealm)stores.Realms[town.RealmId]=realm;else stores.Realms.Remove(town.RealmId);
            }
            var previous=town.ExchangeProvision(bill);
            int priorMinute=v.InteriorMinuteOverride;
            int visits=0;
            try
            {
                Check(!town.ProvisionPaused,"local kitchen roster unavailable");
                await OnCityPanel(async (ui,capture)=>
                {
                    foreach(var station in new[]{Counter.Mill,Counter.Oven,Counter.Kitchen})
                    {
                        var place=v.ProvisionShop(station);
                        Check(place!=null,"no municipal counter "+station);
                        v.SetInteriorMode(1);
                        int minute=station==Counter.Mill?openingTest:ovenTest;
                        v.InteriorMinuteOverride=minute;
                        CityProvisions.Settle(bill,null,0,0,bill.Through,(long)today*1440+minute,4);
                        var batch=bill.At(station);
                        var served=bill.ServedToday;
                        var through=bill.Through;
                        Check(batch.Working,"receipt outside staffed window "+station);
                        demo.OpenCityWindow(site,2);
                        await Frames(25);
                        var button=ui.Q<Button>("townVisit"+station);
                        var receipt=ui.Q<Label>("townProvisionReceipt");
                        Check(receipt!=null && receipt.text.Contains("今日已领 "+served+" 份") &&
                            receipt.text.Contains("谷物 "+bill.Grain+" → 面粉 "+bill.At(Counter.Mill).Made+" 袋"),
                            "warehouse meal counts disagree with the paid order "+receipt?.text);
                        if(station==Counter.Oven)capture("meals-warehouse");
                        var scroll=button?.GetFirstAncestorOfType<ScrollView>();
                        scroll?.ScrollTo(button);
                        await Frames(4);
                        Press(button);
                        await Wait(()=>!demo.IsCityWindowOpen && v.OpenRoom==place && v.InteriorReveal>.998f,
                            "inspect municipal "+station,15);
                        await Frames(16);
                        var s=v.InteriorShift;
                        Report($"MEALS {station} t={minute} service={served} grain={bill.Grain} fresh={bill.Produce} "+
                            $"working={v.InteriorWorking} staff={v.InteriorStaff} linked={v.InteriorFlour.Metres} "+
                            $"ledger={v.InteriorProcess} {v.TradeCrew()}");
                        Check(v.ServingOrder && v.InteriorWorking && v.CrewIsUnique() && s.Inbound==batch.Input &&
                            s.Used==batch.Used && s.Made==batch.Made && s.Shipped==batch.Sent &&
                            served==bill.ServedToday && through==bill.Through && v.InteriorProcess.Contains("城仓供餐") &&
                            (station!=Counter.Oven || v.InteriorFlour.Received==batch.Input && v.InteriorFlour.Metres>0),
                            "paid kitchen or counter mismatch "+station);
                        Shot("meals-"+station);
                        if(station==Counter.Kitchen)
                        {
                            Check(v.InteriorInputPacks==s.Left && v.FreshBaskets==(bill.Fish-s.Used,bill.Meat,bill.Fruit) &&
                                v.InteriorFinishedPacks==0 && v.InteriorEffects>0 &&
                                (!v.TeaKitchen || v.TradeCrew().Contains("登台说书") &&
                                    v.TradeCrew().Contains("茶楼后厨")),"unaccounted produce or missing kitchen service");
                            Report($"MEALS fresh baskets {v.FreshBaskets} tea kitchen={v.TeaKitchen}");
                            var diners=v.ServingGuests();
                            int afterBreakfast=530;
                            CityProvisions.Settle(bill,null,0,0,bill.Through,(long)today*1440+afterBreakfast,4);
                            v.InteriorMinuteOverride=afterBreakfast;
                            await Frames(12);
                            var later=bill.At(Counter.Kitchen);
                            if(v.TeaKitchen)Check(diners.Length==5 && diners.SequenceEqual(v.ServingGuests()) &&
                                v.CrewIsUnique() && v.TradeCrew().Contains("登台说书") && !v.InteriorWorking,
                                "tea service guests vanished between cooking batches");
                            Check(v.InteriorShift.Shipped==batch.Sent && later.Made==batch.Made+6 &&
                                later.Used==batch.Used+1 && v.InteriorInputPacks==later.Input-later.Used &&
                                v.InteriorFinishedPacks+v.OrdersInHand==later.Made-later.Sent &&
                                bill.ServedToday==served && bin.Fish==11-bill.Fish && bin.Meat==9-bill.Meat,
                                "meals on display left the kitchen before service");
                            Report($"MEALS plates waiting {v.InteriorFinishedPacks}, held {v.OrdersInHand}, baskets {v.FreshBaskets}, people={v.InteriorStaff}");
                            Shot("meals-plates");
                        }
                        visits++;
                    }
                });
                Check(visits==3 && bill.ServedToday>0 && bin.Grain==60-bill.Grain && bin.Fruit==25-bill.Fruit &&
                    bin.Fish==11-bill.Fish && bin.Meat==9-bill.Meat,
                    "kitchen did not serve breakfast or consumed supplies twice");
                var tomorrow=(long)(today+1)*1440+500;
                CityProvisions.Settle(fixture.Provision,null,0,0,fixture.Provision.Through,tomorrow,4);
                fixture.DevelopmentDay=midnight+1.5;
                Check(fixture.Provision.Complete && fixture.DailyProvisions==null,"empty shelf still advertises yesterday's meal");
                Report($"MEALS visits={visits} served={bill.ServedToday} town save, raw stock, UI pointer and expiry checked");
            }
            finally
            {
                demo.CloseCityWindow();
                v.SetInteriorMode(1);
                v.InteriorMinuteOverride=priorMinute;
                town.ExchangeProvision(previous);
            }
        }

        static async Task CheckProduction()
        {
            app.SetFieldSaveTestPause(true);
            CheckRainTickets();
            CheckFlourTransfers();
            CheckClinicReach();
            CheckLoom();
            CheckIndustrialMotion();
            CheckEmergencyMotion();
            CheckRetailMotion();
            CheckStudyMotion();
            CheckStationMotion();
            CheckInteriorData();
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            // The new world starts before the first annual school pass. Let
            // the actual AW3 scheduler found any due academies, then visit
            // those sites. No synthetic facilities or stand-in scholars.
            var world=demo.Empire;
            if(world.AW3?.Schools?.Academies.Count==0)EC.AW3SchoolAdapter.Year(world);
            var towns=catalogue.Sites.Where(s=>!s.Village && s.Scale>0 && s.Population>0).ToArray();
            var principal=towns.FirstOrDefault(s=>s.Key==5) ?? site;
            var campuses=towns.Where(s=>EC.AW3SchoolAdapter.GetCityPrimaryAcademy(world,s.City.Id)!=null).ToArray();
            var ports=towns.Where(s=>EC.CityGatheringSites.HasDock(s.City)).ToArray();
            Report($"SURVEY seats={towns.Length} campuses={campuses.Length} ports={ports.Length}");
            var surveyed=new HashSet<CityInteriorUse>();
            int observed=0,wet=0,closed=0,stopped=0,linked=0,changed=0;
            int preview=CityMapLayer.PreviewEra;
            try
            {
                await Visit(principal,5,CityInteriorUse.Factory,CityInteriorUse.Hospital,CityInteriorUse.Coffee,
                    CityInteriorUse.School,CityInteriorUse.Supermarket,CityInteriorUse.Restaurant,
                    CityInteriorUse.Office,CityInteriorUse.Parcel);
                await Visit(principal,2,CityInteriorUse.Mill,CityInteriorUse.Bakery,CityInteriorUse.TeaHouse,
                    CityInteriorUse.Forge,CityInteriorUse.Weave,CityInteriorUse.Apothecary,CityInteriorUse.Academy,
                    CityInteriorUse.Bazaar,CityInteriorUse.Carpentry,CityInteriorUse.Pottery);
                // The first town can lack a craft altogether after a shoreline
                // or parcel change. Sample actual doors in a bounded number of
                // additional market towns. Do not fabricate a room or its crew.
                var trades=new[]{CityInteriorUse.Forge,CityInteriorUse.Weave,CityInteriorUse.Apothecary,
                    CityInteriorUse.Bazaar,CityInteriorUse.Carpentry,CityInteriorUse.Pottery};
                int markets=1;
                foreach(var market in towns.Where(t=>t.Key!=principal.Key && t.Population>=900)
                    .OrderByDescending(t=>t.Population).ThenBy(t=>t.Key).Take(4))
                {
                    var missing=trades.Where(t=>!surveyed.Contains(t)).ToArray();
                    if(missing.Length==0)break;
                    await Visit(market,2,missing);
                    markets++;
                }
                Report($"CRAFT markets={markets} visited={trades.Count(surveyed.Contains)}/{trades.Length} " +
                    $"unseen={string.Join(",",trades.Where(t=>!surveyed.Contains(t)))}");
                // Preview eras intentionally omit the current campaign's
                // paid civic sites. Inspect the real academy in its live era.
                foreach(var s in campuses.OrderByDescending(s=>s.Population))
                {
                    if(surveyed.Contains(CityInteriorUse.Academy))break;
                    if(TownSettlement.StreetAcademy(s.City)==null)continue;
                    await OpenCampus(s);
                    await Visit(s,-1,CityInteriorUse.Academy);
                }
                foreach(int key in new[]{68,23,25,53,48})
                {
                    if(surveyed.Contains(CityInteriorUse.Parcel))break;
                    var hub=towns.FirstOrDefault(s=>s.Key==key);
                    if(hub!=null)await Visit(hub,5,CityInteriorUse.Parcel);
                }
                foreach(var s in ports.OrderByDescending(s=>s.Population).Take(2))
                    if(!surveyed.Contains(CityInteriorUse.Harbour))await Visit(s,-1,CityInteriorUse.Harbour);
                Report($"PRODUCTION lots={observed} linked={linked} stopped={stopped} closed={closed} wet={wet} changed={changed}");
                Check(observed>=10 && linked>=1 && stopped==observed && closed>=6 && wet>=2,"incomplete trade coverage");
                Check(trades.Count(surveyed.Contains)>=4,"insufficient staffed trades across surveyed market towns");
                Check(campuses.Length==0 || surveyed.Contains(CityInteriorUse.Academy),"AW3 campus had no usable school");
                Check(surveyed.Contains(CityInteriorUse.Parcel),"no staffed parcel office");
            }
            finally {CityMapLayer.PreviewEra=preview;}

            // Founding grants a charter. Visit the real school after the
            // town has paid for it and its builders have finished the job.
            async Task OpenCampus(TownSite home)
            {
                CityMapLayer.PreviewEra=-1;
                var city=home.City;
                var town=demo.DevelopmentAt(home.Key);
                var record=TownSettlement.StreetAcademy(city);
                Check(town!=null && record!=null,"missing town or academy charter");
                const CityBuildingKind kind=CityBuildingKind.Academy;
                town.RegisterFacilityWorks();
                CityFacilityWorks.Order Order()
                {
                    Check(town.FacilityWorks.TryGet(kind,out var order) &&
                        order.Identity==record.AcademyId,"academy order did not match its founder");
                    return order;
                }
                var initial=Order();
                if(initial.Pending)
                {
                    SupplyRemainingLots(town);
                    FlatHarvestResources.StoreCargo(app.World,city.Realm.Id,city.Id,
                        new TownCargo{Wood=48,Stone=30,Grain=160});
                    double day=app.CalendarDay;
                    town.AdvanceTo(day,0);
                    for(int i=0;i<240 && Order().Pending;i++)
                    {
                        day+=.29;
                        town.AdvanceTo(day,1);
                    }
                }
                var final=Order();
                Check(!final.Pending && final.Built>=1,"academy construction stalled");
                float ppt=Mathf.PI*2/app.World.Width/home.Scale;
                await CentreOn(home.Location,ppt*.72f);
                await Wait(()=>demo.CityMaps?.SurveyCurrent(town)==true &&
                    demo.CityMaps.StreetPlan(home.Key)?.Layout.Facilities.Any(b=>
                        b.Kind==kind && b.Facility?.Construction==0 && b.Facility.Tier==final.Built)==true,
                    "completed campus did not appear on the street plan",100);
                Report($"CHARTER #{city.Id} academy={record.AcademyId} built={initial.Built}->{final.Built}");
            }

            async Task Visit(TownSite target,int era,params CityInteriorUse[] list)
            {
                site=target;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float angle=Mathf.PI*2/app.World.Width;
                float ppt=angle/site.Scale;
                LivingCitySurface v=null;
                var stores=FlatHarvestResources.Of(app.World);
                int id=EC.OverlandEconomyDirector.StockIdForSite(site.Key,site.Village);
                bool hadStock=stores.Cities.TryGetValue(id,out var saved);
                var test=new HarvestStockpile {Grain=887,Iron=927,Fruit=1096,Stone=1170,
                    Wood=850,Meat=810,Pelts=776,Fish=634};
                void Restore()
                {
                    if(hadStock)stores.Cities[id]=saved;
                    else stores.Cities.Remove(id);
                }
                void Step(float dt)
                {
                    v.Tick(nav,demo.CityMaps,site,angle,dt,v.Town,dt);
                    Check(v.CrewIsUnique(),"duplicate indoor worker "+v.InteriorUse);
                    Check(v.InteriorInputPacks<=v.InteriorShift.Left && v.InteriorFinishedPacks+v.OrdersInHand<=v.InteriorShift.Awaiting,
                        "shelves exceed stock "+v.InteriorUse);
                }
                try
                {
                    CityMapLayer.PreviewEra=era;
                    if(era<0)era=CityViewBuilder.EraOf(site);
                    await CentreOn(site.Location,ppt*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                        demo.Streets.Plan.Era==era && demo.Streets.Paved && demo.Streets.StreetsOpaque,
                        "production plan E"+era,70);
                    v=demo.Streets;
                    var buildings=v.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                        .Where(b=>b.Width>5 && b.Depth>5 && b.Construction==0 && !(b.Facility?.Construction>0))
                        .OrderByDescending(b=>Math.Min(b.Width,b.Depth)).ToArray();
                    Report($"VISIT E{era} city={site.Key} {site.Name} pop={site.Population} lots={buildings.Length}");
                    foreach(var use in list)
                    {
                        var choices=buildings.Where(b=>v.ValidationUse(b)==use).ToArray();
                        if(choices.Length==0){ Report($"SKIP E{era} city={site.Key} no {use} at this site");continue; }
                        var b=use==CityInteriorUse.Bakery?choices.FirstOrDefault(v.DeliveryDestination)??choices[0]:choices[0];
                        v.SetInteriorMode(1);
                        Restore();
                        int minute=use==CityInteriorUse.Factory?401:use==CityInteriorUse.Bakery?822:
                            use==CityInteriorUse.Apothecary?935:use==CityInteriorUse.Weave?979:958;
                        v.InteriorMinuteOverride=minute;
                        await CentreOn(site.Offset(new Vector2((float)b.Centre.X,(float)b.Centre.Y)),ppt*64);
                        await Wait(()=>v.StreetsOpaque && v.ResidentCount>0 && v.InteriorReveal<.005f,"production census",35);
                        v.SetInteriorMode(2);
                        if(v.OpenRoom!=b)v.ToggleRoom(b);
                        await Wait(()=>v.OpenRoom==b && v.InteriorReveal>.998f,"production room "+use,8);
                        await Frames(5);
                        Report($"NATURAL E{era} {use} {v.InteriorActivity} {v.InteriorProcess}");
                        stores.Cities[id]=test;
                        await Frames(4);
                        int loads=v.InteriorShift.Made;
                        float phase=use switch
                        {
                            CityInteriorUse.Factory=>6.903f,CityInteriorUse.Hospital=>7.216f,
                            CityInteriorUse.Mill=>1.551f,CityInteriorUse.Bakery=>3.991f,
                            CityInteriorUse.Weave=>.411f,
                            CityInteriorUse.School=>24.342f,CityInteriorUse.TeaHouse=>5.15f,
                            CityInteriorUse.Coffee=>11.31f,CityInteriorUse.Forge=>6.061f,_=>6.18f
                        };
                        v.SeekProduction(phase); Step(0);
                        Check(v.Indoors>0 && v.InteriorWorking && v.InteriorShift.Producing &&
                            v.ValidationIndoorGear==0,"missing crew or production "+use+" "+v.TradeCrew());
                        string shot=$"work-E{era}-{use}";
                        var a=Shot(shot,true);
                        int staticPixels=ProductionDifference(v,a,Shot(null,true));
                        for(int i=0;i<7;i++)Step(.13f);
                        var b2=Shot(null,true);
                        int diff=ProductionDifference(v,a,b2);
                        Check(v.InteriorShift.Made==loads,"camera advanced production");
                        Check(diff>staticPixels+32,"inert room "+use+" changed="+diff+" control="+staticPixels);
                        Check(surveyed.Add(use),"duplicated production sample "+use);
                        observed++;changed+=diff-staticPixels;
                        Report($"CONTROLLED E{era} {use} {v.InteriorProcess} staff={v.InteriorStaff} effects={v.InteriorEffects} "+
                            $"racks={v.InteriorInputPacks}/{v.InteriorFinishedPacks} picked={v.OrdersInHand} changed={diff} control={staticPixels} {v.TradeCrew()}");
                        if(v.InteriorFlour.Minutes>0)
                        {
                            Check(v.InteriorFlour.Received>0 && v.InteriorFlour.Received<=v.InteriorFlour.Dispatched,
                                "mill failed to deliver");
                            linked++;
                            Report($"MILL ROUTE destinations={v.InteriorFlourStops} door={v.InteriorFlour.Metres} m "+
                                $"travel={v.InteriorFlour.Minutes} min received={v.InteriorFlour.Received}");
                            var closure=v.TestMillClosure();
                            Report($"MILL RECOVERY links={closure.before}/{closure.reduced}/{closure.restored} valid={closure.valid}");
                            Check(closure.valid && closure.before>0 && closure.restored==closure.before,
                                "damaged mill kept supplying a bakery or lost a route after restoration");
                        }
                        if(use==CityInteriorUse.Academy)
                        {
                            var academy=EC.AW3SchoolAdapter.GetCityPrimaryAcademy(world,site.City.Id);
                            Check(academy!=null && b.Kind==CityBuildingKind.Academy && b.Facility!=null &&
                                v.TradeCrew().Contains("研墨习字"),"academy was not founded or no learner reached class");
                            Report($"AW3 campus city={site.City.Id} founded={academy.FoundedMonth} name={academy.Name} level={academy.Level}");
                        }
                        if(use==CityInteriorUse.Harbour)
                        {
                            v.SeekProduction(9.11f);Step(0);Shot(shot+"-haul");
                        }
                        if(use==CityInteriorUse.Apothecary)
                        {
                            Check(v.ClinicMatch(LabourCycle.TakePulse),"physician and patient missed the consultation");
                            var patients=v.ServingGuests();
                            foreach(var beat in new[]{(940,LabourCycle.OpenDrawer),(949,LabourCycle.Press),
                                (958,LabourCycle.Cook),(965,LabourCycle.TakePulse)})
                            {
                                v.InteriorMinuteOverride=beat.Item1;
                                int ticks=0;
                                do
                                {
                                    Step(.12f);ticks++;
                                    Check(v.DoctorClear() && patients.SequenceEqual(v.ServingGuests()),
                                        "doctor walked through the dispensary or the roster changed during treatment");
                                }while(!v.ClinicMatch(beat.Item2) && ticks<62);
                                Check(v.ClinicMatch(beat.Item2) && v.InteriorFinishedPacks==Math.Min(3,v.InteriorShift.Awaiting),
                                    "dispensary action or medicine stock diverged at "+beat.Item1+" "+v.TradeCrew());
                                if(beat.Item2==LabourCycle.OpenDrawer){v.SeekProduction(1.74f);Step(0);}
                                Report($"CLINIC minute={beat.Item1} ticks={ticks} packs={v.InteriorFinishedPacks} {v.TradeCrew()}");
                                Shot(shot+"-"+beat.Item2);
                            }
                        }
                        if(use==CityInteriorUse.Weave)
                        {
                            Check(v.LoomTurning && v.LoomCloth>.1f && v.InteriorShift.Used>loads,
                                "weaver never took the loom or no thread was charged");
                            float mid=v.LoomCloth;
                            var people=v.ServingGuests();
                            v.SeekProduction(1.468f);Step(0);Shot(shot+"-return");
                            v.SeekProduction(.879f);Step(0);Shot(shot+"-pack");
                            v.InteriorMinuteOverride=996;Step(0);Shot(shot+"-measure");
                            float final=v.LoomCloth;
                            Check(!v.LoomTurning && final>mid && v.InteriorShift.Made==loads,
                                "woven panel disappeared before measuring or grew another order");
                            v.InteriorMinuteOverride=1003;Step(0);Shot(shot+"-rethread");
                            Check(!v.LoomTurning && v.LoomCloth==0 && v.InteriorShift.Made==loads+1 &&
                                v.InteriorShift.Used==v.InteriorShift.Made && people.SequenceEqual(v.ServingGuests()),
                                "a second panel started without a spindle or changed workers");
                            Report($"LOOM panel={mid:F3}/{final:F3}/{v.LoomCloth:F3}m cloth={loads}->{v.InteriorShift.Made} {v.TradeCrew()}");
                        }
                        if(use==CityInteriorUse.Hospital)
                        {
                            foreach(var beat in new[]{(9.38f,"clear"),(11.43f,"turn"),(14.56f,"in"),
                                (17.57f,"ward"),(19.96f,"admitted"),(23.8f,"empty"),(29.12f,"return"),(32.63f,"exit")})
                            {
                                v.SeekProduction(beat.Item1);Step(0);Shot(shot+"-"+beat.Item2);
                                Check(v.CrewIsUnique() && v.InteriorWorking && v.InteriorStaff>=5,
                                    "missing or duplicate emergency crew during "+beat.Item2);
                            }
                        }
                        if(use==CityInteriorUse.Factory)
                        {
                            v.SeekProduction(8.91f);Step(0);Shot(shot+"-loaded");
                        }
                        if(use==CityInteriorUse.Bakery)
                        {
                            v.SeekProduction(15.91f);Step(0);Shot(shot+"-oven");
                        }
                        Check(v.DrawEmptyBench(true) && v.DrawEmptyBench(false),"isolated stop test "+use);
                        stopped++;
                        if(CityInteriorProgram.Describe(use).Close<1440)
                        {
                            v.InteriorMinuteOverride=1435;
                            await Frames(4);Step(0);
                            Check(!v.InteriorWorking && v.InteriorEffects==0 && v.InteriorStaff==0,"night shift still staffed "+use);
                            closed++;
                        }
                        if(use==CityInteriorUse.Hospital || use==CityInteriorUse.Bakery)
                        {
                            CheckIndoorRain(v,shot);wet++;
                        }
                        v.SetInteriorMode(1);
                    }
                    Check(test.Grain==887 && test.Fruit==1096 && test.Iron==927 && test.Pelts==776 &&
                        test.Meat==810 && test.Wood==850 && test.Fish==634 && test.Stone==1170,"stock changed by room visit");
                    if(era==2 && list.Contains(CityInteriorUse.Bakery))await CheckProvisionCounter(v);
                    v.SetInteriorMode(1);
                    v.InteriorMinuteOverride=-1;
                    await CentreOn(site.Location,ppt*4.3f);
                    await Frames(7);
                }
                finally
                {
                    if(v!=null){v.SetInteriorMode(1);v.InteriorMinuteOverride=-1;}
                    Restore();
                }
            }
        }
    }
}
#endif
