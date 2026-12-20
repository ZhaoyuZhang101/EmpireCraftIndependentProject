using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The simulation owns jobs and time. These snapshots only seat
        // residents and choose a mesh for the already published plan.
        struct SiteOrder
        {
            public readonly CityBuilding Lot;
            public readonly long Job;
            public readonly int Hands,Section,Levels;
            public readonly CityBuildingKind Target;
            public readonly bool Road;
            public bool PublicWorks=>Lot.UpgradeJob!=0 || Lot.DistrictWorks ||
                Lot.ContractSource.Ledger is CityContractLedger.Expansion or CityContractLedger.Reclaimed
                    or CityContractLedger.Farmstead or CityContractLedger.Modern;
            public int Seats;
            public float Distance;
            public SiteOrder(CityBuilding b,long job,int hands,CityBuildingKind target,int levels,int section,bool road=false)
            { Lot=b;Job=job;Hands=hands;Target=target;Levels=levels;Section=section;Road=road;Seats=0;Distance=0; }
            public static int Compare(SiteOrder left,SiteOrder right)
            {
                int priority=(right.Seats>0).CompareTo(left.Seats>0);
                if(priority!=0)return priority;
                int distance=left.Distance.CompareTo(right.Distance);
                return distance==0?left.Job.CompareTo(right.Job):distance;
            }
        }

        readonly List<SiteOrder> staffedSites=new();
        static readonly System.Comparison<SiteOrder> compareSites=SiteOrder.Compare;
        readonly HashSet<long> countedJobs=new();
        readonly Dictionary<long,int> activeShifts=new();
        readonly Dictionary<(long job,int hand),int> appointments=new();
        readonly Dictionary<int,(long job,int hand)> residentJobs=new();
        readonly HashSet<int> returningBuilders=new();
        readonly Dictionary<CityBuilding,CityUpgradeRoad> roadWork=new();
        int crewTown=int.MinValue;

        void IndexWorks()
        {
            roadWork.Clear();
            staffedSites.Clear();
            countedJobs.Clear();
            if(plan.Layout.UpgradeStation is CityBuilding station)workOrders.Add(station);
            foreach(var section in plan.Layout.WallWorks.Values)
                if(section.Order!=null)workOrders.Add(section.Order);
            var roads=plan.Layout.UpgradeRoads;
            if(crewTown!=site.Key || workOrders.Count==0 && (roads==null || roads.Count==0))
            {
                appointments.Clear();
                residentJobs.Clear();
                activeShifts.Clear();
                crewTown=site.Key;
            }
            if(roads==null || roads.Count==0)return;
            // A single contract may span many survey chords. Retain one
            // active face for the crew. The proxy never enters Lots, the
            // economy, picking, the building census or the street graph.
            var faces=new Dictionary<long,CityBuilding>();
            foreach(var road in roads)
            {
                var axis=GradedEnd(road)-road.A;
                if(road.UpgradeJob==0 || axis.Length<3.6)continue;
                if(faces.TryGetValue(road.UpgradeJob,out var face))
                {
                    var previous=roadWork[face];
                    if(previous.Progress>road.Progress ||
                       previous.Progress==road.Progress && face.Width>=axis.Length)continue;
                }
                else
                {
                    face=new CityBuilding{Kind=CityBuildingKind.Workshop,UpgradeJob=road.UpgradeJob};
                    faces.Add(road.UpgradeJob,face);workOrders.Add(face);
                }
                face.Centre=GradeFront(road);face.Axis=axis.Normalized;
                face.Width=axis.Length;face.Depth=2*road.HalfWidth;
                roadWork[face]=road;
            }
        }

        static CityPoint GradedEnd(CityUpgradeRoad road)=>road.GradedEnd;
        static CityPoint GradeFront(CityUpgradeRoad road)
        {
            var laid=GradedEnd(road)-road.A;
            // Bridge material is delivered to the surveyed dry landing.
            return road.A+laid.Normalized*(road.Bridge?1.68:laid.Length-1.68);
        }

        void DrawRoadWorks()
        {
            DrawRailWorks();
            var roads=plan.Layout.UpgradeRoads;
            if(roads==null || roads.Count==0)return;
            for(int i=0;i<roads.Count;i++)
            {
                var road=roads[i];
                var v=GradedEnd(road)-road.A;
                float length=(float)v.Length;
                if(length<.1f || road.HalfWidth<=0)continue;
                var at=P(road.A+v*.5,road.Bridge?.16f:.035f);
                if(!frame.Visible(at,length*.5f+(float)road.HalfWidth))continue;
                int stage=road.Progress<34?0:road.Progress<67?1:2;
                float width=(float)road.HalfWidth*(stage==0?1.38f:stage==1?1.65f:1.86f);
                // Stay below an existing crossing. Only the real survey
                // can open a road, place signals or add paths for traffic.
                PlaceStructure(CityModernModels.RoadBed(road.Bridge?3:stage),at,Alignment(v.Normalized),
                    new Vector3(length,road.Bridge?24:1,width));
            }
        }

        internal static int WorkSection(int phase,float progress,bool removing)
        {
            int first=1+3*(Mathf.Clamp(phase,1,3)-1);
            int section=Mathf.Clamp(1+Mathf.FloorToInt(Mathf.Clamp01(progress)*9),first,first+2);
            return removing?10-section:section;
        }

        SiteOrder ReadOrder(CityBuilding b)
        {
            var wall=plan.Layout.WallAt(b.Centre);
            if(wall.Order==b)
            {
                int crew=0;
                float fraction=0;
                long id=b.UpgradeJob;
                if(wall.Fortifying)
                {
                    var bill=wall.Circuit==0 ? plan.Layout.Fortification : plan.City.Contracts.WallOrder(wall.Circuit);
                    id=bill.Job;
                    if(Town==null || !Town.TryFortificationOrder(wall.Circuit,bill.Section,out long current,
                        out crew,out fraction,out _) || current!=id)crew=0;
                }
                else if(Town==null || !Town.TryRoadConstructionOrder(plan.Layout,id,out crew,out fraction,b))crew=0;
                else fraction=b.UpgradeProgress(fraction);
                return new SiteOrder(b,id,crew,b.Kind,1,WorkSection(b.Construction,fraction,b.Demolishing),true);
            }
            if(roadWork.TryGetValue(b,out var road))
            {
                int assigned=0;
                if(Town==null || !Town.TryRoadConstructionOrder(plan.Layout,road.UpgradeJob,out assigned,out _))assigned=0;
                return new SiteOrder(b,road.UpgradeJob,assigned,b.Kind,1,road.Progress,true);
            }
            int phase=b.Construction>0?b.Construction:b.Facility?.Construction??0;
            if(Town!=null && Town.TryConstructionOrder(b,out long job,out int hands,out float progress,
                out var target,out int storeys,plan.Layout))
            {
                if(b.Renovation is CityRenovation active)
                    return new SiteOrder(b,job,hands,target,CityModernModels.WorkLevels(target,active.Floors(progress)),
                        active.Section(progress));
                return new SiteOrder(b,job,hands,target,CityModernModels.WorkLevels(target,storeys),
                    WorkSection(phase,progress,b.Demolishing));
            }
            if(b.Renovation is CityRenovation saved)
                return new SiteOrder(b,saved.Job,0,saved.Target,
                    CityModernModels.WorkLevels(saved.Target,saved.Floors(saved.Published)),saved.Section(saved.Published));
            // Adjacent sheets can be published without a live settlement.
            // Keep their recorded phase visible, without borrowing a crew.
            return new SiteOrder(b,b.UpgradeJob,0,b.Kind,CityModernModels.WorkLevels(b.Kind,b.Storeys),
                WorkSection(phase,(phase-.5f)/3,b.Demolishing));
        }

        Mesh WorkModel(CityBuilding b,bool detail)
        {
            var order=ReadOrder(b);
            int era=b.UpgradeEra>=0 ? b.UpgradeEra : plan.Era;
            return CityModernModels.WorkShell(order.Target,order.Levels,order.Section,era>=4,detail);
        }

        // A job quote is a ceiling, not an extra crew. Keep people
        // already working in view, then give each unstaffed front a
        // foreman before filling any carrying and finishing positions.
        void PlanCrews(CityStreetAccess access)
        {
            int ordinary=0;
            bool publicWorks=false;
            returningBuilders.Clear();
            foreach(var lot in workOrders)
            {
                var at=P(lot.Centre);
                bool visible=frame.Visible(at,roadWork.ContainsKey(lot)?3f:
                    Mathf.Max((float)lot.Width,(float)lot.Depth)*.5f+2.2f);
                construction.TryGetValue(lot,out var cached);
                if(!visible && (cached?.Trip==null || !CarrierInView(cached)))continue;
                var order=ReadOrder(lot);
                // A corner of a large lot may remain in frame long after
                // its working face has passed out of view.
                if(visible && cached!=null && cached.Section==order.Section &&
                    !frame.Visible(new Vector3(cached.Carpenter.x,cached.Deck,cached.Carpenter.y),4.2f) &&
                    (cached.Trip==null || !CarrierInView(cached)))continue;
                if(order.Hands<=0 || !countedJobs.Add(order.Job))continue;
                order.Distance=(frame.Centre-at).sqrMagnitude;
                if(activeShifts.TryGetValue(order.Job,out int occupied))
                    order.Seats=Mathf.Min(occupied,order.Hands);
                staffedSites.Add(order);
                if(order.PublicWorks)publicWorks=true;
                else ordinary=Mathf.Max(ordinary,order.Hands);
            }
            activeShifts.Clear();
            if(staffedSites.Count==0)return;
            if(staffedSites.Count>1)staffedSites.Sort(compareSites);
            if(ordinary>0)ordinary=Mathf.Min(ordinary,Town.ConstructionShift(site.Population));
            // An ordinary workshop, school or military slot may borrow
            // from the same shift, never the larger municipal allowance.
            int remaining=publicWorks?Town.PublicWorksHands:ordinary;
            remaining=Mathf.Min(remaining,Mathf.Max(0,actors.Limit-WalkersDrawn-
                LabourersDrawn-PortersDrawn-DriversDrawn-TravellersDrawn));
            for(int i=0;i<staffedSites.Count;i++)
            {
                var order=staffedSites[i];
                int available=order.PublicWorks?remaining:Mathf.Min(ordinary,remaining);
                order.Seats=Mathf.Min(order.Seats,available);
                if(order.Seats>0)order.Seats=Mathf.Min(order.Seats,Room(order));
                remaining-=order.Seats;
                if(!order.PublicWorks)ordinary-=order.Seats;
                staffedSites[i]=order;
            }
            for(int post=1;post<=3 && remaining>0;post++)
            for(int i=0;i<staffedSites.Count && remaining>0;i++)
            {
                var order=staffedSites[i];
                if(order.Seats!=post-1 || order.Hands<post || !order.PublicWorks && ordinary==0 ||
                    Room(order)<post)continue;
                order.Seats++;
                remaining--;
                if(!order.PublicWorks)ordinary--;
                staffedSites[i]=order;
            }
            // Protect the entire returning roster before the first foreman
            // can hire a porter from a second lot on the same street.
            foreach(var order in staffedSites)
            for(int hand=0;hand<order.Seats;hand++)
                if(appointments.TryGetValue((order.Job,hand),out int id))returningBuilders.Add(id);

            int Room(in SiteOrder order)
            {
                // A short chord may be entirely inside a live junction.
                if(order.Road)
                {
                    if(!construction.TryGetValue(order.Lot,out var stance))
                        construction[order.Lot]=stance=RoadShift(order,access);
                    return stance?.Hands??0;
                }
                if(construction.TryGetValue(order.Lot,out var shift))
                {
                    if(shift==null)return 0;
                    if(shift.Deck>0)return shift.Hands;
                }
                return 3;
            }

            bool CarrierInView(BuildingShift shift)
            {
                if(float.IsNaN(shift.DockedAt))return false;
                var trip=shift.Trip;
                float duration=trip.Length/1.28f;
                float dwell=LabourPose.Period(LabourCycle.Hoist);
                float t=Mathf.Repeat(streetTime-shift.DockedAt+duration,(duration+dwell)*2);
                bool back=t>=duration+dwell;
                if(back)t-=duration+dwell;
                var p=trip.Sample(Mathf.Clamp01(back?1-t/duration:t/duration),out _);
                return frame.Visible(new Vector3(p.x,shift.Deck,p.y),2.4f);
            }
        }

        // Hash the persistent local person ID rather than the screen
        // position or route. Stick to that adult whenever the roster is
        // rebuilt after the camera moves, or a new phase replaces a lot.
        int HireBuilder(long job,int hand,bool repair)
        {
            int previous=-1;
            bool returning=!repair && appointments.TryGetValue((job,hand),out previous);
            if(returning)
            {
                int slot=previous-TownSettlement.MaxCrew;
                if((uint)slot<residents.Count && residents[slot].Person.Id==previous &&
                    Available(residents[slot]))return slot;
            }
            int best=-1,score=-1;
            uint tie=0;
            uint salt=unchecked((uint)job^(uint)(job>>32)^(uint)hand*0x9e3779b9u);
            for(int k=0;k<residents.Count;k++)
            {
                var r=residents[k];
                if(!Available(r) || !repair && returningBuilders.Contains(r.Person.Id))continue;
                int rank=hand==1 && r.Profession==TownProfession.Porter?3:
                    r.Profession is TownProfession.Mason or TownProfession.Carpenter?2:
                    r.Profession is TownProfession.Smith or TownProfession.Commoner?1:0;
                // Keep offscreen appointments intact while another adult
                // is free. The reverse index is bounded by the local census.
                if(!repair && !residentJobs.ContainsKey(r.Person.Id))rank+=4;
                if(rank<score)continue;
                uint value=repair?0:TownCrowdResident.Hash(salt^(uint)r.Person.Id);
                if(rank==score && value<=tie)continue;
                score=rank;tie=value;best=k;
            }
            if(!repair && best>=0)
            {
                int current=residents[best].Person.Id;
                if(returning)residentJobs.Remove(previous);
                if(residentJobs.TryGetValue(current,out var old))appointments.Remove(old);
                residentJobs[current]=(job,hand);
                appointments[(job,hand)]=current;
            }
            return best;

            bool Available(TownCrowdResident r)=>r.AtWork==null && !r.AtCourt && r!=RoomResident &&
                r.Companion==null && r.Record==null && r.AgeClass==0 && r.Age>=18 && r.Age<=64 &&
                r.RainGearPref.HandsFree;
        }

        // Bring the bench onto the scaffold in a landlocked courtyard.
        // The post and board coordinates are shared with WorkShell.
        BuildingShift InboardShift(in SiteOrder order)
        {
            var lot=order.Lot;
            if(lot.Width<1.32 || lot.Depth<2.5)return null;
            var forward=Plane(lot.Axis.Perp);
            if(CityModernModels.QuayWorks(order.Target))forward=-forward;
            var at=Plane(lot.Centre)-forward*(float)(lot.Depth*.405);
            float floor=.1f+CityModernModels.SiteDeck(order.Target,order.Levels,order.Section);
            var bench=at+forward*Mathf.Min(.6f,(float)(lot.Depth*.052));
            var scale=new Vector3(Mathf.Min(1,(float)lot.Width*.5f),1,Mathf.Min(1,(float)lot.Depth*.10f));
            var shift=new BuildingShift{
                Carpenter=at,Shoulder=Plane(lot.Axis),Towards=forward,Deck=floor,
                Hands=lot.Width>=5.8?3:lot.Width>=4.9?2:1,
                Bench=Matrix4x4.TRS(new Vector3(bench.x,floor,bench.y),
                    Quaternion.LookRotation(new Vector3(forward.x,0,forward.y)),scale)};
            // The gantry has its own stack at the right-hand end. Never
            // invent a path from the pavement onto an elevated platform.
            float dock=(float)(lot.Width*(3.05/12))-.36f;
            if(shift.Hands>=2 && order.Hands>1 && dock>2.01f)
            {
                var supply=new CityStreetPaths.WorkRoute{
                    Resource=bench,Dock=at+shift.Shoulder*dock,Stance=at+shift.Shoulder*1.34f};
                supply.Finish(new List<Vector2>{supply.Dock,supply.Stance});
                shift.Delivery=supply;
            }
            return shift;
        }

        BuildingShift RoadShift(in SiteOrder order,CityStreetAccess access)
        {
            var lot=order.Lot;
            var wall=plan.Layout.WallAt(lot.Centre);
            if(wall.Order==lot)return MasonStance(order,wall,access);
            var grade=roadWork[lot];
            var across=Plane(lot.Axis.Perp);var axis=Plane(lot.Axis);
            // Keep the gang on the construction lift, clear of live roads,
            // deck landings, walls and parcels. Try either shoulder.
            int sign=(order.Job&1)==0?1:-1;
            for(int i=0;i<6;i++)
            {
                var normal=across*(i%2==0?sign:-sign);
                var at=Plane(i<2?lot.Centre:grade.Bridge?grade.A:
                    CityPoint.Lerp(grade.A,GradedEnd(grade),i<4?.5:.27))
                    +normal*Mathf.Min(1.7f,(float)grade.HalfWidth*.42f);
                var bench=at-normal*.68f;
                if(!OpenWorkStance(access,at,bench,.45) ||
                   !OpenWorkStance(access,bench-axis*.82f,bench+axis*.82f,.31))continue;
                int hands=1;
                if(OpenWorkStance(access,at,at+axis*1.34f,.38))
                    hands=OpenWorkStance(access,at,at-axis*1.031f,.38)?3:2;
                var shift=new BuildingShift{
                    Carpenter=at,Shoulder=axis,Towards=-normal,Hands=hands,
                    Bench=Matrix4x4.TRS(new Vector3(bench.x,.056f,bench.y),
                        Quaternion.LookRotation(new Vector3(-normal.x,0,-normal.y)),Vector3.one)};
                shift.Section=order.Section;
                return shift;
            }
            return null;
        }

        // A mason works against the dry side of the actual wall. Keep the
        // gateway lane and both guard posts clear, even on a drawbridge.
        BuildingShift MasonStance(in SiteOrder order,CityWallWork wall,CityStreetAccess access)
        {
            var b=order.Lot;
            var along=Plane(b.Axis);
            var outside=Plane(wall.Outside);
            // A water gate is supplied from the landward pier. Do not put a
            // builder in the water just to satisfy the nominal roster.
            for(int side=-1;side<=1;side+=2)
            for(int pass=0;pass<6;pass++)
            {
                var normal=outside*side;
                var axis=along*((pass&1)==0?1:-1);
                float dx=wall.Gate?(float)(b.Width*.5)+(wall.Timber?1.9f:3.38f)+(pass/2)*1.34f:
                    (float)b.Width*(pass<2?0:pass<4?.21f:.34f);
                float dz=(float)b.Depth*.5f+(wall.Gate?3.24f:side<0?2.14f:1.52f);
                var at=Plane(b.Centre)+axis*dx+normal*dz;
                var bench=at-normal*.68f;
                if(!OpenWorkStance(access,at,bench,.43) ||
                   !OpenWorkStance(access,bench-axis*.79f,bench+axis*.79f,.33))continue;
                int hands=1;
                if(order.Hands>1 && OpenWorkStance(access,at,at+axis*1.34f,.38))
                    hands=OpenWorkStance(access,at,at-axis*1.031f,.38)?3:2;
                return new BuildingShift{Carpenter=at,Shoulder=axis,Towards=-normal,Hands=hands,
                    Section=order.Section,Bench=Matrix4x4.TRS(new Vector3(bench.x,.056f,bench.y),
                        Quaternion.LookRotation(new Vector3(-normal.x,0,-normal.y)),Vector3.one)};
            }
            return null;
        }

        bool OpenWorkStance(CityStreetAccess access,Vector2 a,Vector2 b,double clearance)
        {
            var x=OnLot(a);var y=OnLot(b);
            if(access.Parcels.Blocked(x,y,clearance) || SealedByWall(x,y) || !DryBuilderStance(a,b))return false;
            var g=plan.City.Graph;
            foreach(int id in g.EdgesNear(x,y,18))
            {
                var road=g.Edges[id];
                double width=g.PavedHalfWidth(road.Class)+clearance;
                if(CityGeometry.SegmentDistance(x,g.PA(road),g.PB(road),out _)<width ||
                   CityGeometry.SegmentDistance(y,g.PA(road),g.PB(road),out _)<width)return false;
            }
            return true;
        }

        void RequestSupply(BuildingShift shift,CityStreetAccess access,CityBuilding lot,Vector2 bench,long job,
            bool repair=false)
        {
            var delivery=new CityStreetPaths.WorkRoute {
                Resource=bench,Stance=shift.Carpenter+shift.Shoulder*1.34f };
            shift.AwaitRoute=routes==null || !routes.Ready;
            if(!shift.AwaitRoute && routes.WorkTo(access,delivery,Plane(lot.Centre),(int)(job&7),SealedByWall))
                shift.Delivery=delivery;
            if(repair)return;
            // A self-contained work yard may have no reachable depot.
            // Keep a short local haul only if its entire strip is passable.
            for(float length=3.2f;length>.85f;length-=.8f)
            {
                var dock=delivery.Stance+shift.Shoulder*length;
                if(!OpenWorkStance(access,dock,delivery.Stance,.36))continue;
                var stack=new CityStreetPaths.WorkRoute{Resource=bench,Dock=dock,Stance=delivery.Stance};
                stack.Finish(new List<Vector2>{dock,delivery.Stance});
                shift.Stack=stack;
                break;
            }
        }
    }
}
