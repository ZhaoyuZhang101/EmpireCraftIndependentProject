using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A resident may have exactly one owner for a frame. The existing
        // roster, occupation, appearance, family records and picking IDs survive
        // the change of stage. No indoor-only stand-ins are manufactured.
        struct RoomCast
        {
            internal TownCrowdResident Person;
            internal int Slot;
            internal Vector3 At;
            internal float Yaw,Stride;
            internal string Label;
            internal bool Placed, Present;
            internal CityInteriorAisles.Trip Trip;
            internal Vector3 Destination;
            internal LabourCycle Task;
            internal CityInteriorRoutine Routine;
        }
        readonly struct Chore
        {
            internal readonly Vector3 Target;
            internal readonly float Yaw;
            internal readonly LabourCycle Job;
            internal readonly string Label;
            internal readonly bool Walking, Hidden, Following;
            internal Chore Mirrored()=>new(-Target.x,Target.z,-Yaw,Job,Label,Target.y,Walking,Hidden,Following);
            internal Chore(float x,float z,float yaw,LabourCycle job,string action,float y=.012f,bool walking=false,bool hidden=false,bool following=false)
            {
                Target=new Vector3(x,y,z); Yaw=yaw; Job=job; Label=action; Walking=walking; Hidden=hidden; Following=following;
            }
        }

        const float PerformerOffset=.317f;
        readonly RoomCast[] staff=new RoomCast[8];
        int staffVisible, staffCount, staffRequested, previousStaffMinute;
        bool commuters;
        internal int InteriorStaff => staffCount;
        internal int InteriorCommuters { get; private set; }
        internal LabourCycle InteriorPose { get; private set; }
        internal float InteriorDoor { get; private set; }

        void ClearIndoorStaff()
        {
            for(int i=0;i<staffCount;i++)
            {
                var r=staff[i].Person;
                if(r==null) continue;
                r.AtCourt=false;
                r.RainDoor(1);
                r.Drawn=false;
                if(RoomResident==r) RoomResident=null;
                staff[i]=default;
            }
            staffVisible=staffCount=staffRequested=InteriorCommuters=0;
            commuters=false;
            InteriorPose=LabourCycle.None;
        }

        static TownProfession InteriorTrade(CityInteriorUse use) => use switch
        {
            CityInteriorUse.Mill or CityInteriorUse.Farm=>TownProfession.Farmer,
            CityInteriorUse.Bakery or CityInteriorUse.Restaurant or CityInteriorUse.Coffee or CityInteriorUse.TeaHouse=>TownProfession.Cook,
            CityInteriorUse.Forge or CityInteriorUse.Factory=>TownProfession.Smith,
            CityInteriorUse.Weave=>TownProfession.Weaver,
            CityInteriorUse.Carpentry=>TownProfession.Carpenter,
            CityInteriorUse.Construction or CityInteriorUse.Pottery=>TownProfession.Mason,
            CityInteriorUse.StoneYard=>TownProfession.Stonecutter,
            CityInteriorUse.Harbour or CityInteriorUse.FishShop=>TownProfession.Fisher,
            CityInteriorUse.Depot or CityInteriorUse.Granary or CityInteriorUse.Parcel=>TownProfession.Porter,
            CityInteriorUse.Apothecary or CityInteriorUse.Hospital=>TownProfession.Doctor,
            CityInteriorUse.Civic or CityInteriorUse.Academy or CityInteriorUse.School or CityInteriorUse.Office=>TownProfession.Scholar,
            CityInteriorUse.Residence=>TownProfession.Commoner,
            _=>TownProfession.Merchant
        };

        int DesiredAttendance(bool atStation)
        {
            if (atStation) return Mathf.Clamp(rail.Passengers/9+2,2,rail.Modern?7:4);
            if (OpenRoom==null || Town==null) return 0;
            if (OpenRoom.Kind==CityBuildingKind.Palace) return 1;
            if (interiorUse==CityInteriorUse.Residence) return routine==CityInteriorRoutine.Work ? 1:2;
            if (!interiorShift.Open) return 0;
            if(roundBin)return 2;
            if(MakingFrames)return 1;
            int n=interiorUse switch
            {
                CityInteriorUse.Concert=>8,CityInteriorUse.Athletics=>6,CityInteriorUse.Observation=>5,
                CityInteriorUse.Station or CityInteriorUse.Metro=>ConcourseArrival() ? 7:3,
                CityInteriorUse.School or CityInteriorUse.Academy or CityInteriorUse.Office=>6,
                CityInteriorUse.Supermarket or CityInteriorUse.Bakery or CityInteriorUse.TeaHouse or
                CityInteriorUse.Coffee or CityInteriorUse.Restaurant=>5,
                CityInteriorUse.Hospital=>6,CityInteriorUse.Factory=>4,
                CityInteriorUse.Bazaar or CityInteriorUse.Civic=>4,
                CityInteriorUse.Parcel or CityInteriorUse.Apothecary or
                CityInteriorUse.Depot or CityInteriorUse.Granary or CityInteriorUse.Construction=>3,
                _=>2
            };
            // A pause between pots of soup is still a service period for
            // tea, conversation and the storyteller. Keep the same guests.
            if (!interiorShift.Producing && !TeaKitchen) n=Mathf.Min(n,2);
            if (RoomScale.x<.6f || RoomScale.z<.6f)n=Mathf.Min(2,n);
            return n;
        }

        bool StaffEligible(TownCrowdResident r,bool pupil)
        {
            if (r==null || r.AgeClass==3 || r.AgeClass!=0 && !pupil || r.Companion!=null ||
                r.Carrying || r.AtWork!=null || r==Keeper || r.IsRoyal) return false;
            if(MakingFrames && !commuters && OpenRoom==joinery &&
                (r.Record!=null || r.Age<18 || r.Age>64 || !r.RainGearPref.HandsFree))return false;
            return r.Record==null || !commuters && Eligible(r.Record,site.City) &&
                (interiorUse is CityInteriorUse.Academy or CityInteriorUse.School && r.IsScholar ||
                 interiorUse is CityInteriorUse.Civic or CityInteriorUse.Palace && r.IsOfficial);
        }

        bool Pupil(int index) => !commuters && index>0 && interiorUse is CityInteriorUse.Academy or CityInteriorUse.School;

        int ChooseWorker(int index)
        {
            int requestedSpouse=index==1 && !commuters && interiorUse==CityInteriorUse.Residence ?
                staff[0].Person.Household?.SpouseIndex??-1 : -1;
            bool delivery=!commuters && (interiorUse==CityInteriorUse.Parcel && index==1 || index==4 && plan.Era>=5 &&
                interiorUse is CityInteriorUse.Bakery or CityInteriorUse.Restaurant or CityInteriorUse.Coffee);
            var job=commuters?TownProfession.Commoner:index==0?InteriorTrade(interiorUse):
                delivery ? TownProfession.Porter : TownProfession.Commoner;
            int best=-1,maximum=-1;
            int first=(int)((interiorKey+unchecked(139u*(uint)index)+83u*(uint)roomLevel)%(uint)residents.Count);
            bool pupil=Pupil(index);
            for(int j=0;j<residents.Count;j++)
            {
                int slot=(first+j)%residents.Count;
                var r=residents[slot];
                if(r.AtCourt || delivery && !r.RainGearPref.HandsFree || !StaffEligible(r,pupil)) continue;
                if(requestedSpouse>=0 && r.Household?.Id==requestedSpouse) return slot;
                int score=r.Profession==job?5:0;
                if (index==0 && r.Record!=null)score+=8;
                if (pupil && r.AgeClass!=0)score+=7;
                if (!commuters && interiorUse==CityInteriorUse.Residence && index==0 && r.Household?.SpouseIndex>=0)score+=7;
                if (score>maximum){ maximum=score;best=slot; }
            }
            // Do not invent a relationship to fill the second place in bed.
            if (index==1 && !commuters && interiorUse==CityInteriorUse.Residence) return -1;
            return best;
        }

        void ReserveIndoorStaff()
        {
            if(InConcourse)AdvanceShift();
            bool junction=OpenRoom==null && closingRoom==null && ServingRail && rail.Doors &&
                frame.PixelsPerMetre>=6.5f && frame.Visible(P(new CityPoint(rail.Origin.x+rail.Axis.x*rail.Platform,
                    rail.Origin.y+rail.Axis.y*rail.Platform)),19f);
            int need=DesiredAttendance(junction);
            bool rebuild=commuters!=junction || staffRequested!=need || (need!=0 && staffCount==0);
            for(int i=0;!rebuild && i<staffCount;i++)
            {
                ref readonly var old=ref staff[i];
                rebuild=old.Slot>=residents.Count || residents[old.Slot]!=old.Person || !StaffEligible(old.Person,Pupil(i));
            }
            staffVisible=InteriorCommuters=0;
            if(!rebuild) return;
            ClearIndoorStaff();
            if (need<=0 || residents.Count==0) return;
            commuters=junction; staffRequested=need;
            for(int i=0;i<need;i++)
            {
                int slot=ChooseWorker(i);
                if(slot<0) break;
                var r=residents[slot];
                r.AtCourt=true;
                // A reserved indoor actor must not remain in a stale sidewalk
                // queue or be picked at their previous outdoor position.
                if((uint)slot<(uint)walkers.Length)walkers[slot]=default;
                staff[i]=new RoomCast{Person=r,Slot=slot};
                staffCount++;
            }
            RoomResident=!junction && staffCount>0 ? staff[0].Person : null;
            previousStaffMinute=InteriorMinute;
        }

        string StaffActivity(TownCrowdResident who)
        {
            for(int i=0;i<staffCount;i++)
                if(staff[i].Person==who)
                    return (commuters ? "站台" : InteriorCaption+"室内")+" · "+(staff[i].Label??InteriorActivity);
            return who.Activity;
        }

        int DrawBudget => actors.Limit-WalkersDrawn-LabourersDrawn-PortersDrawn-DriversDrawn-TravellersDrawn;

        void DrawIndoorStaff()
        {
            if(staffCount==0)return;
            if(commuters){DrawStationCrowd();return;}
            if(OpenRoom==null || !roomMesh || !stagedInterior && interiorUse!=CityInteriorUse.Palace)return;
            // Calendar scrubbing while paused has no travel ticks. Seek to
            // the chosen task, but never advance it on repeated paused frames.
            bool snap=Mathf.Abs(InteriorMinute-previousStaffMinute)>60 ||
                streetDelta<=0 && previousStaffMinute!=InteriorMinute;
            previousStaffMinute=InteriorMinute;
            int budget=DrawBudget;
            float door=0;
            for(int i=0;i<staffCount && i<budget;i++)
            {
                ref var cast=ref staff[i];
                var r=cast.Person;
                if (r==null || r.AtWork!=null || r==Keeper || r.Drawn) continue;
                var duty=interiorUse==CityInteriorUse.Residence ? HouseholdTask(i) : OccupationTask(i);
                if(homePlan.Mirrors(duty.Target.z,routine==CityInteriorRoutine.Sleep))duty=duty.Mirrored();
                if (duty.Hidden) {cast.Placed=cast.Present=false;continue;}
                var previous=cast.At;
                bool stepping=cast.Placed && !snap;
                bool moving=PlaceInRoom(ref cast,duty,snap);
                var job=moving ? LabourCycle.None : duty.Job;
                var clock=streetTime+i*PerformerOffset;
                if(LabourPose.Travelling(job))
                {
                    // Clock the loaded gait by signed distance in metres.
                    // A stopped trolley no longer makes its operator moonwalk.
                    if(stepping)
                    {
                        var delta=Vector3.Scale(cast.At-previous,RoomScale);
                        var direction=Quaternion.Euler(0,cast.Yaw,0)*Vector3.forward;
                        float metres=Vector3.Dot(delta,direction);
                        cast.Stride=Mathf.Repeat(cast.Stride+metres/LabourPose.StepMetres,1);
                    }
                    else cast.Stride=.5f;
                    clock=cast.Stride;
                }
                // Culling a person at the edge of the viewport must not stop
                // a machine in the visible half of the same room.
                cast.Task=job;
                cast.Present=true;
                bool seated=LabourPose.Seated(job), sleeping=job==LabourCycle.Rest;
                var facing=roomRotation*Quaternion.Euler(0,cast.Yaw,0);
                var at=interiorUse==CityInteriorUse.Palace?station:bay.MultiplyPoint3x4(cast.At);
                if (sleeping)
                {
                    var rest=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                    if(interiorUse==CityInteriorUse.Hospital && roomLevel==1 && i==2 && staffCount>=5)
                        rest=Quaternion.Slerp(rest,Quaternion.identity,new CityInteriorMotion.Emergency(MedicalRun).Rise);
                    facing*=rest;
                }
                if (seated)
                {
                    float h=LabourPose.HeightFor(r.AgeClass);
                    if(h<1)
                    {
                        float lift=.886f*(1-h);
                        var seat=at+Vector3.up*.422f;
                        Enqueue(InteriorProp(CityInteriorPart.Booster),Matrix4x4.TRS(seat,facing,
                            new Vector3(1,1-h,1)));
                        at+=Vector3.up*lift;
                    }
                    at-=facing*new Vector3(0,0,LabourPose.SeatOffset.z*LabourPose.WidthFor(r.AgeClass));
                }
                if(!frame.Visible(at,2.4f))continue;
                float outside=openYard.HasValue ? 1 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(-3.44f,-4.35f,cast.At.z));
                if (Mathf.Abs(cast.At.x-doorX)<.92f)door=Mathf.Max(door,Mathf.Clamp01(1.19f-Mathf.Abs(cast.At.z+3.994f)));
                r.RainDoor(outside);
                r.Feet=at;
                r.Head=at+facing*LabourPose.FitAge(Vector3.up*1.68f+(seated ? LabourPose.SeatOffset : Vector3.zero),r.AgeClass);
                r.Motion=moving ? TownStreetMotion.Walk : job==LabourCycle.None ? TownStreetMotion.Idle : TownStreetMotion.Work;
                r.AtNight=Town.IsNight;
                r.Drawn=true;
                cast.Label=moving && !duty.Walking ? "走向工位" : duty.Label;
                var model=Matrix4x4.TRS(at,facing,Vector3.one);
                var outfit=DressForShift(i,job,out CityInteriorPart accessory);
                bool headwear=accessory!=CityInteriorPart.Count && accessory!=CityInteriorPart.Pack;
                actors.Add(r,cast.Slot,model,clock,job,indoor:outside<=0,uniform:ShiftUniform(i),
                    uniformCut:outfit,cap:headwear);
                if(accessory!=CityInteriorPart.Count)
                    Enqueue(InteriorProp(accessory),model*actors.UniformSocket(r,job,headwear));
                if(i==0)InteriorPose=LabourPose.Stationary(job);else staffVisible++;
            }
            InteriorDoor=Mathf.MoveTowards(InteriorDoor,door,streetDelta*4f);
        }

        // Work cycles and calendar movement use the same pause-aware street
        // clock. While a route is in progress, labour poses and props wait for
        // the actor to reach the bench. A jumped calendar seeks directly.
        bool PlaceInRoom(ref RoomCast c,Chore task,bool snap)
        {
            bool departure=interiorUse==CityInteriorUse.Residence && routine==CityInteriorRoutine.Depart && c.Routine!=routine;
            if (!c.Placed || snap || task.Walking && !departure || task.Following)
            {
                c.Trip=null;c.Destination=task.Target;
                c.At=task.Target;c.Yaw=task.Yaw;c.Placed=true;c.Routine=routine;
                return task.Walking;
            }
            var destination=task.Walking && departure ? new Vector3(doorX,.012f,-.84f) : task.Target;
            var goal=destination;
            if (interiorUse==CityInteriorUse.Residence && c.Routine!=routine)
            {
                if (routine==CityInteriorRoutine.Sleep || c.Routine==CityInteriorRoutine.Sleep)
                {
                    c.Trip=null;c.Destination=goal;
                    c.At=goal;c.Yaw=task.Yaw;c.Routine=routine;
                    return false;
                }
                // The isolated building preview has no pathfinding engine.
                if(aisles==null && !HearthHome)goal=ThroughDoor(c.At,goal);
            }
            else if(interiorUse==CityInteriorUse.Apothecary)
                goal=ClinicAisle(c.At,goal,RoomScale.x,RoomScale.z);
            if(aisles!=null)
            {
                if((c.Destination-destination).sqrMagnitude>.0064f)
                {
                    c.Destination=destination;
                    c.Trip=aisles.Start(c.At,destination);
                }
                if(c.Trip!=null)
                {
                    if(c.Trip.Steps==null)return true;
                    while(c.Trip.Next<c.Trip.Steps.Length &&
                        (c.Trip.Steps[c.Trip.Next]-c.At).sqrMagnitude<.0064f)c.Trip.Next++;
                    if(c.Trip.Next<c.Trip.Steps.Length)goal=c.Trip.Steps[c.Trip.Next];
                    else c.Trip=null;
                }
            }
            var delta=goal-c.At;
            if (delta.sqrMagnitude<.0064f)
            {
                c.At=goal;
                // Do not play a wash or meal pose on an intermediate
                // doorway waypoint before reaching the corresponding room.
                if((goal-destination).sqrMagnitude>=.0064f)return true;
                c.Routine=routine;
                c.Yaw=Mathf.MoveTowardsAngle(c.Yaw,task.Yaw,streetDelta*420f);
                if((interiorUse==CityInteriorUse.Apothecary || aisles!=null) && Mathf.Abs(Mathf.DeltaAngle(c.Yaw,task.Yaw))>1)return true;
                return task.Walking;
            }
            float d=Vector3.Scale(delta,RoomScale).magnitude;
            float amount=Mathf.Min(1,1.7f*streetDelta/Mathf.Max(.001f,d));
            float turn=Mathf.Atan2(delta.x*RoomScale.x,delta.z*RoomScale.z)*Mathf.Rad2Deg;
            c.Yaw=Mathf.MoveTowardsAngle(c.Yaw,turn,streetDelta*540);
            // Stop sliding sideways through a turn in a stretched room.
            float angularGap=Mathf.Abs(Mathf.DeltaAngle(c.Yaw,turn));
            c.At+=delta*(amount*Mathf.Clamp01((90-angularGap)/55));
            return true;
        }

        static Vector3 ThroughDoor(Vector3 at,Vector3 to)
        {
            const float threshold=.18f;
            if(at.z>threshold && (to.z<=threshold || at.x*to.x<0))
            {
                float x=Mathf.Sign(at.x)*1.72f;
                if(at.z>.84f && Mathf.Abs(at.x-x)>.12f)return new Vector3(x,.012f,.8f);
                return new Vector3(x,.012f,-.41f);
            }
            if(to.z>threshold && at.z<=threshold)
            {
                float x=Mathf.Sign(to.x)*1.72f;
                if(Mathf.Abs(at.x-x)>.12f)return new Vector3(x,.012f,-.41f);
            }
            return to;
        }

        void DrawStationCrowd()
        {
            if(!ServingRail || !rail.Doors)return;
            var anchor=new Vector3(rail.Origin.x,0,rail.Origin.y);
            var rot=Quaternion.LookRotation(new Vector3(rail.Axis.x,0,rail.Axis.y));
            float elapsed=CityStreetRail.StationDwell-rail.Pause;
            bool boarding=StationBoarding;
            int budget=DrawBudget;
            for(int i=0;i<staffCount && i<budget;i++)
            {
                ref var c=ref staff[i];
                var trip=new CityStreetRail.PlatformWalk(rail.Modern,boarding,i,elapsed,rail.Covered);
                if(!trip.Visible)continue;
                var at=anchor+rot*(trip.Feet+Vector3.forward*rail.Platform);
                if(!frame.Visible(at,2)) continue;
                var r=c.Person;
                r.RainDoor(trip.Exposure);
                r.Feet=at;r.Head=at+Vector3.up*1.68f;
                r.Motion=trip.Walking?TownStreetMotion.Walk:TownStreetMotion.Idle;
                r.Drawn=true;
                c.Label=boarding?"检票上车":"下车换乘";
                actors.Add(r,c.Slot,Matrix4x4.TRS(at,rot*Quaternion.LookRotation(trip.Forward),Vector3.one),streetTime+i*.37f);
                InteriorCommuters++;
            }
        }
    }
}
