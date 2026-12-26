using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly TownAstarNavigation navigation;
        HanTownVillager.StreetArt actors;
        internal int HanSubmitted => actors?.SubmittedPeople ?? 0;
        internal bool HanWardrobe => actors?.FullSize == true;
        internal int GearPieces=>actors?.GearPieces??0;
        internal int RainGearDrawn=>actors?.RainGearDrawn??0;
        internal int RainUmbrellasDrawn=>actors?.RainUmbrellasDrawn??0;
        internal int RainCapesDrawn=>actors?.RainCapesDrawn??0;
        internal int RainHatsDrawn=>actors?.RainHatsDrawn??0;
        internal int RainChildrenDrawn=>actors?.RainChildrenDrawn??0;
        internal int RainTravellersDrawn=>actors?.RainTravellersDrawn??0;
        internal string RainGearStyle=>actors?.RainGearStyle??"";
#if UNITY_EDITOR
        // A depth-tested actor may be fully behind a roof. Inspect a visible
        // wearer with the same occlusion test used to pick a person in play.
        (TownCrowdResident person,Vector3 grip,Vector3 top) RainSubject()
        {
            if(actors==null)return default;
            var best=(actors.RainGearSubject,actors.RainGrip,actors.RainCanopy);
            float score=float.NegativeInfinity;
            foreach(var candidate in actors.RainSubjects)
            {
                var r=candidate.person;
                if(!r.Drawn || (actors.RainUmbrellasDrawn>0 && candidate.top==default))continue;
                var palm=candidate.grip-r.Feet;
                palm.y=0;
                float rank=candidate.top!=default ? -Vector3.Dot(palm,frame.Forward) :
                    r.IsRoyal || r.IsOfficial || r.AgeClass!=0 ? 0 : 1;
                rank-=(r.Feet-frame.Centre).magnitude/Mathf.Max(1,frame.Radius)*.13f;
                if(rank<=score || !PersonAt(frame.Screen(Vector3.Lerp(r.Feet,r.Head,.62f)),out var torso) ||
                    torso!=r || !PersonAt(frame.Screen(Vector3.Lerp(r.Feet,r.Head,.13f)),out var legs) || legs!=r)continue;
                score=rank;
                best=candidate;
            }
            return best;
        }
        internal TownCrowdResident RainGearSubject=>RainSubject().person;
        internal Vector3 RainGrip=>RainSubject().grip;
        internal Vector3 RainCanopy=>RainSubject().top;
#endif
        internal Vector3 CrownPosition=>actors?.CrownPosition??Vector3.zero;
        readonly List<TownCrowdResident> residents = new List<TownCrowdResident>(TownCrowdPopulation.Capacity);
        CityStreetPaths routes;
        readonly HashSet<TownCrowdRoute> continuingWalks=new(CityStreetPaths.MaxRoutes);
        readonly List<TownCrowdRoute> occupiedWalks=new(CityStreetPaths.MaxRoutes);
        int censusMonth = -1, censusRevision;
        float streetTime, streetDelta;

        internal TownSettlement Town { get; private set; }
        internal int ResidentCount => residents.Count;
        internal int RoutedPaths => routes?.Routes.Count ?? 0;
        internal int RouteSearches => routes?.Searches ?? 0;
        internal int WalkersDrawn { get; private set; }
        internal float WalkClock => streetTime;
        internal IReadOnlyList<TownCrowdResident> Residents => residents;

        HanTownVillager.StreetArt.Outfits loadingOutfits;
        HanTownVillager.StreetArt stagedActors;

        HanTownVillager.StreetArt TakeOutfits()
        {
            var ready=stagedActors ?? new HanTownVillager.StreetArt(site.Family??family,loadingOutfits)
                { GearQueue=Enqueue,CanopyQueue=QueueClearRain };
            stagedActors=null;
            loadingOutfits=null;
            return ready;
        }

        void StageOutfits()
        {
            if(Town==null || actors!=null || stagedActors!=null || frame.PixelsPerMetre<1.6f)return;
            if(loadingOutfits!=null)
            {
                // Move the two basic rig uploads off the first graph frame.
                // This private batch has no census, actor or behaviour attached.
                if(loadingOutfits.Ready && frame.PixelsPerMetre>=2.15f && frame.PixelsPerMetre<2.8f)
                {
                    stagedActors=TakeOutfits();
                    stagedActors.BeginStreets(frame.PixelsPerMetre,plan.Era>=4,this);
                }
                return;
            }
            // A direct jump into an already-paved city takes the synchronous
            // path. Never enqueue a new job just to wait on it this frame.
            if(streetBed && frame.PixelsPerMetre>=2.8f)return;
            loadingOutfits=new HanTownVillager.StreetArt.Outfits(site.Family??family);
        }

        void BeginPeople(float seconds)
        {
            streetDelta=Mathf.Clamp(seconds,0,.16f);
            streetTime+=streetDelta;
            if (frame.PixelsPerMetre>=2.8f && Town!=null && actors==null)
            {
                actors=TakeOutfits();
            }
            actors?.BeginStreets(frame.PixelsPerMetre,plan.Era>=4,this);
            if(actors!=null)
            {
                actors.RainActive=Town?.StreetShower.Active==true;
                actors.RainEra=plan.Era;
            }
        }

        readonly List<Person> prominent = new List<Person>();
        readonly HashSet<int> represented = new HashSet<int>();
        int livesRevision;

        static bool Eligible(Person p, City city)
        {
            if (city==null || !city.World.Lives.IsPresent(p,city)) return false;
            if (p.IsRuler() && city.Realm?.Capital==city) return false; // an audience has its own pose
            if (p.IsProfessionCitizen && p.IsAdult()) return true;
            return city.World.AgeOf(p)>=4 && (PersonRegister.Roles(city.World,p)!=LifeRole.None ||
                city.World.Lives.For(p)?.MayReadTree==true);
        }

        int TargetResidents()
        {
            int population=site.Population;
            int count = Mathf.Min(TownCrowdPopulation.Capacity,Mathf.Max(0,population - Town.People.Length));
            count = Mathf.Min(count,Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max(1,population))*(site.Village ? 1.55f : 4f)));
            // A large parent population may arrive before its first street exists.
            // Four or five passers-by per occupied plot, plus the paid crew, is
            // enough to populate that street without filling every doorstep.
            if (plan.City.Contracts is CityConstructionBook book)
                count=Mathf.Min(count,Mathf.Max(6,book.Finished*5+book.Active*3));
            return count;
        }

        // The word lists are main-thread data. Use the spare frames while the
        // initial walking requests are outstanding. No people, occupations or
        // households are registered until Census sees a completed route set.
        string[] pendingNames;
        TownSettlement namingTown;
        EmpireWorld namingWorld;
        int namingSlot,namingMonth,namingSite;
        string namingFamily;
        bool SameNamingContext() => namingTown==Town && namingWorld==site.City?.World &&
            namingMonth==(namingWorld?.Month??0) && namingSite==site.Key && namingFamily==site.Family;

        void PrepareNames()
        {
            if(!SameNamingContext())
            {
                ForgetNames();
                namingTown=Town;
                namingWorld=site.City?.World;
                namingMonth=namingWorld?.Month??0;
                namingSite=site.Key;
                namingFamily=site.Family;
            }
            int end=Math.Min(TargetResidents(),namingSlot+32);
            for(;namingSlot<end;namingSlot++)
            {
                int id=TownSettlement.MaxCrew+namingSlot;
                if(Town.StreetRecord(id)!=null)continue;
                pendingNames??=new string[TownCrowdPopulation.Capacity];
                pendingNames[namingSlot]=TownCrowdResident.LocalName(site,id);
            }
        }

        void ForgetNames()
        {
            if(namingSlot>0 && pendingNames!=null)Array.Clear(pendingNames,0,namingSlot);
            namingSlot=0;
            namingWorld=null;
            namingTown=null;
            namingFamily=null;
        }

        // The same bounded street register as the pioneer-town view. Visiting a city
        // does not create economic workers or retrofit a 3D object to every citizen.
        void Census()
        {
            var ledger=site.City;
            int count=TargetResidents();
            int revision=ledger?.World.Residents.Revision(ledger)??0;
            int lives=ledger?.World.Lives.Revision??0;
            if (residents.Count == count && censusMonth == (ledger?.World.Month ?? 0) && revision==censusRevision && lives==livesRevision) return;
            livesRevision=lives;
            represented.Clear();
            censusRevision=revision;
            censusMonth = ledger?.World.Month ?? 0;
            int n=routes.Routes.Count;
            if(n==0 || count==0)
            {
                RoomResident=null;
                residents.Clear();
                Array.Clear(walkers,0,walkers.Length);
                ClearWalkers();
                return;
            }
            bool useNames=namingSlot>0 && pendingNames!=null && SameNamingContext();
            int filled=0,previous=residents.Count;
            bool changed=count!=previous;
            AllocateWalks(count);

            void Resident(Person record,TownCrowdRoute together=null,Person companion=null,float spot=0)
            {
                int slot = filled++;
                int key = record?.Id ?? TownSettlement.MaxCrew+slot;
                uint seed = record!=null ? ledger.World.Lives.Appearance(record) :
                    TownCrowdResident.Hash(unchecked((uint)site.Key * 2654435761u + (uint)key * 251u));
                int rank = streetRank[slot];
                int perRoute = walkingSlots[streetSlots[slot]];
                var route = together ?? routes.Routes[streetSlots[slot]];
                if (record!=null)represented.Add(record.Id);
                if(slot<previous)
                {
                    var old=residents[slot];
                    if(old.Continues(site,record,companion,route,seed) &&
                        (record!=null || Town.StreetRecord(old.Person.Id)==old.Household))return;
                    if(RoomResident==old)RoomResident=null;
                }
                changed=true;
                walkers[slot]=default;
                var registered=record==null?Town.StreetRecord(key):null;
                string name=record==null ? registered?.Name ??
                    (useNames && slot<namingSlot ? pendingNames[slot] : null) : null;
                var who = new TownCrowdResident(site,slot,record,route,seed,companion!=null,rank,perRoute,
                    (rank&1)==0 ? 1 : -1,companion,spot,name,registered);
                if (record == null)
                    who.Household = Town.RegisterStreetResident(who.Person.Id,who.Name,who.Age,who.Female,who.Trade);
                if(slot<previous)residents[slot]=who;
                else residents.Add(who);
            }
            if (!site.Village && ledger != null)
            {
                var world=ledger.World;
                // Reserve a few local slots for the active shifts. A scholar or
                // a visiting child cannot fill a carpenter's slot by accident.
                int civilSlots = count-Mathf.Min(count/2,(workOrders.Count+(reserveRepairCrew?1:0))*5);
                PersonRegister.Collect(world,ledger,prominent);
                foreach (var p in prominent)
                {
                    if (filled>=civilSlots) break;
                    if (represented.Contains(p.Id) || !Eligible(p,ledger)) continue;
                    var record=world.Lives.For(p);
                    if (record!=null && record.LastContact==world.Month && filled+1<civilSlots)
                    {
                        var friend=world.PersonByKey(record.Friend);
                        if (friend!=null && world.Lives.For(friend)?.Friend==p.Id &&
                            !represented.Contains(friend.Id) && Eligible(friend,ledger))
                        {
                            int start=filled;
                            if(filled<previous && residents[filled].Record==p && residents[filled].Companion==friend)
                            {
                                int meeting=routes.Routes.IndexOf(residents[filled].Route);
                                if(meeting>=0)start=meeting;
                            }
                            for (int i=0;i<n;i++)
                            {
                                var path=routes.Routes[(start+i)%n];
                                if (!path.ConversationSpot(out float where)) continue;
                                Resident(p,path,friend,where);
                                Resident(friend,path,p,where);
                                break;
                            }
                            if (represented.Contains(p.Id)) continue;
                        }
                    }
                    Resident(p);
                }
                var present=world.Residents.In(ledger);
                for(int i=0;i<present.Count && filled<civilSlots;i++)
                {
                    var p=present[i];
                    if (!represented.Contains(p.Id) && Eligible(p,ledger)) Resident(p);
                }
            }
            while (filled < count) Resident(null);
            if(previous>filled)
            {
                for(int i=filled;i<previous;i++)if(residents[i]==RoomResident)RoomResident=null;
                residents.RemoveRange(filled,previous-filled);
                Array.Clear(walkers,filled,previous-filled);
            }
            // Hash chains refer to slot numbers. Keep each continuing walker's
            // travel sample and kerb delay, but drop references to vacant slots.
            if(changed)ClearWalkers();
            Town.RegisterStreetHouseholds();
        }

        // Only a junction shared with another active pavement sheet has
        // through traffic. Respect the normal realm and blockade checks.
        bool OnApproach(Vector2 at)
        {
            var p=new CityPoint(at.x,at.y);
            foreach(var link in surveyed)
            foreach(var (peer,_) in walkSheets)
            {
                if(link.Other(site.Key)!=peer.site.Key || Array.IndexOf(peer.surveyed,link)<0)continue;
                var line=link.Path(site.Key);
                double half=link.A==site.Key ? link.HalfA : link.HalfB;
                for(int j=1;j<line.Length;j++)
                    if(CityGeometry.SegmentDistance(p,line[j-1],line[j],out _)<=half)return true;
            }
            return false;
        }

        bool CollectWalks()
        {
            foreach(var r in residents)
                if(r.Drawn && !occupiedWalks.Contains(r.Route))occupiedWalks.Add(r.Route);
            if(occupiedWalks.Count==CityStreetPaths.MaxRoutes)return true;
            foreach(var r in residents)
                if(!r.Drawn && !occupiedWalks.Contains(r.Route))occupiedWalks.Add(r.Route);
            return false;
        }

        static readonly Unity.Profiling.ProfilerMarker footCensus=new("ORBIS.Footpaths.Census");
        static readonly Unity.Profiling.ProfilerMarker footQueue=new("ORBIS.Footpaths.Queue");
        static readonly Unity.Profiling.ProfilerMarker footResidents=new("ORBIS.Footpaths.Residents");
        static readonly Unity.Profiling.ProfilerMarker footNames=new("ORBIS.Footpaths.Names");
        partial void ProfileActivation(CityStreetPaths graph,int surveyedRows);
        void DrawPeople()
        {
            WalkersDrawn = BuildersDrawn = 0;
            ProfileStreetPhase("detail");
            StagePavement();
            ProfileStreetPhase("survey-walk");
            if (Town == null || (plan.Era >= 4 && footways == null) || frame.PixelsPerMetre < (routes == null ? 3.2f : 2.8f))
            {
                ReleaseRoutes();
                return;
            }
            if (refreshFootways || routes == null || !routes.HasCentre(frame.Centre))
            {
                // Give visible households first claim on unchanged pavement.
                // A blockade or a move to a different town starts from scratch.
                bool allVisible=false;
                if(refreshFootways && routes!=null && routes.HasCentre(frame.Centre) &&
                    residents.Count!=0 && !Town.UnderSiegeBlockade)
                {
                    allVisible=CollectWalks();
                    ReleaseSurvey();
                    ClearWalkers();
                }
                else ReleaseRoutes();
                // Joined footways follow our own in the shared sheet. If a
                // frontage has several entrances use the conservative bounds.
                float min=1,max=1;
                if (walkSheets.Count>0)
                    foreach(var link in surveyed)
                    {
                        float scale=(float)link.Into(site.Key).Scale;
                        min=Mathf.Min(min,scale);
                        max=Mathf.Max(max,scale);
                    }
                IndexStreetWalls();
                // Test the live gate and wall collections at activation, after
                // indexing both districts. In a city with no such obstacles
                // the same predicate is false for every surveyed kerb.
                bool clear=rings.Count==0 && courts.Count==0 && (closedSides==0 || decks.Count==0)
                    && (streetWalls==null || streetWalls.Count==0);
                CityStreetPaths.PavementDraft prepared=null;
                var water=upcomingPavement?.Consume(this,out prepared);
                // Transfer the single-use draft before registering any nodes.
                // Even a failed graph build must not offer them to a retry.
                EndPavementSurvey();
                routes = new CityStreetPaths(navigation.Engine,plan.City,frame.Centre,FixedFootpath,footways,crossings,
                    walkSheets.Count==0 ? null : OnApproach,(ownWalks?.Count??0,min,max),occupiedWalks,allVisible,trunkWalks,
                    water,clear ? null : FixedFootBarrier,prepared,workStarts!=null,plan.Layout.Commons);
                ProfileActivation(routes,prepared?.Rows??0);
                occupiedWalks.Clear();
                continuingWalks.Clear();
                // Before Step, only walks verified on the new graph are here.
                foreach(var walk in routes.Routes)continuingWalks.Add(walk);
            }
            ProfileStreetPhase("detail");
            routes.Step();
            ProfileStreetPhase("walk-step");
            bool pending=!routes.Ready;
            if(pending)
            {
                if(continuingWalks.Count==0)
                {
                    ClearLeisure();
                    if(residents.Count==0 && routes.Searches>=6)
                        using(footNames.Auto())PrepareNames();
                    foreach(var r in residents)r.Drawn=false;
                    DrawPendingRepairShift();
                    return;
                }
            }
            else
            {
                if(routes.Routes.Count==0 && residents.Count==0){ForgetNames();ClearLeisure();return;}
                using(footCensus.Auto())Census();
                if(namingTown!=null)ForgetNames();
                continuingWalks.Clear();
                if(residents.Count==0){ClearLeisure();return;}
            }
            ReserveIndoorRoles();
            bool night = Town.IsNight;
            if(hadBuilders) foreach(var r in residents)r.AtWork=null;
            hadBuilders=false;
            if(!night && !Town.UnderSiegeBlockade && !AssignRecoveryBuilders() && workOrders.Count>0) AssignBuilders();
            AttendFold();
            bool nightMarket = night && Town.HasNightMarket;
            int cap = !night ? residents.Count : nightMarket ? (residents.Count+1)/2 : (residents.Count+7)/8;
            using(footQueue.Auto())QueueOnStreet();
            using var movement=footResidents.Auto();
            PrepareLeisure(pending,cap);
            ClearWalkers();
            for (int i=0;i<residents.Count;i++)
            {
                var r = residents[i];
                bool held=walkers[i].Held || (streetDelta<=0 && walkers[i].CanQueue && !walkers[i].Walking);
                walkers[i].Held=false;
                if(r.AtWork!=null || r==Keeper)continue;
                r.Drawn = false;
                if (pending && !continuingWalks.Contains(r.Route)) { walkers[i]=default; continue; }
                if (r==RoomResident || r.AtCourt || i>=cap || (night && (r.AgeClass!=0 || r.Companion!=null)) ||
                    (r.Record != null && !Eligible(r.Record,site.City))) continue;
                r.AtNight = night;
                r.InNightMarket = nightMarket;
                if(DrawLeisure(i,r))continue;
                r.ComputeScheduledState(streetTime-r.TrafficWait,out float travel,out float lane,out bool returning,out bool stationary);
                bool rest=stationary;
                if (held && !rest) { stationary=true; r.Motion=TownStreetMotion.Idle; }
                r.Route.SampleLocal(travel,lane,out r.Position,out var facing,out var across);
                if(streetDelta>0 && !stationary && CombatZone(out var origin,out var end))
                {
                    // Look ahead on the route, not through a corner. Only
                    // approaching walkers turn back. Those leaving keep going.
                    var direction=end-origin;
                    float DistanceSq(Vector2 point)
                    {
                        var v=point-origin;
                        return (v-direction*Mathf.Clamp01(Vector2.Dot(v,direction)/Mathf.Max(.01f,direction.sqrMagnitude))).sqrMagnitude;
                    }
                    float radius=9f+(r.Appearance%5)*.55f;
                    if(DistanceSq(r.Position)<radius*radius)
                    {
                        r.Route.SampleLocal(Mathf.Clamp(travel+(returning?-1:1)*1.1f,0,r.Route.Length),lane,
                            out var future,out _,out _);
                        if(DistanceSq(future)<DistanceSq(r.Position)-.01f)
                        {
                            if(r.FleeAlongRoute(streetTime,travel,returning))
                            {
                                StreetRetreats++;
                                r.ComputeScheduledState(streetTime-r.TrafficWait,out travel,out lane,out returning,out rest);
                                r.Route.SampleLocal(travel,lane,out r.Position,out facing,out across);
                            }
                            else
                            {
                                r.TrafficWait+=streetDelta;
                                stationary=true;
                                r.Motion=TownStreetMotion.Idle;
                            }
                        }
                    }
                }
                if(walkers[i].Travel==0 && DelayOccupiedDoor(r,streetTime-r.TrafficWait,lane,returning,rest))
                {
                    r.ComputeScheduledState(streetTime-r.TrafficWait,out travel,out lane,out returning,out rest);
                    stationary=rest;
                    r.Route.SampleLocal(travel,lane,out r.Position,out facing,out across);
                }
                var streetCentre=r.Route.ModernSidewalk ? default : r.Position-across*lane;
                YieldToTraffic(r,walkers[i].Travel,ref travel,lane,returning,ref facing,ref across,ref stationary);
                if(!rest && r.Route.ModernSidewalk && r.Companion==null)
                    ApproachCorner(r,walkers[i].Travel,ref travel,lane,returning,ref facing,ref across,
                        ref stationary,walkers[i].MakeRoom);
                if(!r.Route.ModernSidewalk)KeepInsideStreet(r,streetCentre);
                if(ServingRail && rail.Crossing(r.Position,.65f))
                {
                    // Wait a short distance back along this same sidewalk.
                    r.TrafficWait+=streetDelta;
                    for(int k=0;k<24 && rail.Crossing(r.Position,.65f);k++)
                    {
                        travel=Mathf.Clamp(travel+(returning?.32f:-.32f),0,r.Route.Length);
                        r.Route.SampleLocal(travel,lane,out r.Position,out facing,out across);
                    }
                    if(rail.Crossing(r.Position,.34f))continue;
                    stationary=true;
                    r.Motion=TownStreetMotion.Idle;
                }
                if(closedSides!=0 || adjacentDoors.Count!=0)
                    WaitAtDoor(r,in walkers[i],ref travel,ref lane,ref returning,ref facing,ref across,ref stationary);
                if(!r.Route.ModernSidewalk && (MarketCartsDrawn!=0 ||
                    detourStep!=null && detourStep[i]==walkIteration-1))
                    ShareCartLane(i,r,returning ? -facing : facing,ref travel,ref stationary);
                if (returning) facing = -facing;
                float height=r.Route.SurfaceHeight(travel);
                float previous=walkers[i].InView && walkers[i].Seen==walkIteration-1 ? walkers[i].Travel : travel;
                RememberWalker(i,r,facing,travel,r.Route.ModernSidewalk && height<.103f,rest,returning,lane);
                if (rest && !r.Conversing) facing = lane<0 ? -across : across;
                Vector3 at = new Vector3(r.Position.x,height,r.Position.y);
                if(plan.Layout.Bridges.Count>0)
                    at.y+=(float)plan.Layout.BridgeHeight(new CityPoint(at.x,at.z));
                if(decks.Count>0)at.y=GateDeck(new CityPoint(at.x,at.z),at.y);
                if (!frame.Visible(at,2.6f)) continue;
                float size = r.AgeClass switch { 1 => .70f, 2 => .88f, 3 => .56f, _ => 1f };
                if (WalkersDrawn+LabourersDrawn+PortersDrawn+DriversDrawn+TravellersDrawn>=actors.Limit) continue;
                var rot = Quaternion.LookRotation(new Vector3(facing.x,0,facing.y),Vector3.up);
                var craft=frame.PixelsPerMetre>=8f?r.Craft:LabourCycle.None;
                float clipTime=craft==LabourCycle.None ? streetTime :
                    craft==LabourCycle.Converse ? r.ConversationClock : streetTime+r.PoseOffset;
                actors.Add(r,i,Matrix4x4.TRS(at,rot,Vector3.one),clipTime,craft);
                if(!stationary && r.Motion==TownStreetMotion.Walk)Footfall(at,previous,travel);
                r.Drawn = walkers[i].InView = true;
                r.Feet = at;
                r.Head = at + Vector3.up*(1.68f*size);
                WalkersDrawn++;
            }
        }

        void ReleaseSurvey()
        {
            refreshFootways=false;
            adjacentDoors.Clear();
            if(namingTown!=null)ForgetNames();
            ClearSurveys();
            construction.Clear();
            routes?.Dispose();
            routes=null;
            censusMonth=-1;
        }

        void ReleaseRoutes()
        {
            ClearLeisure();
            ClearWalkers();
            ReleaseSurvey();
            continuingWalks.Clear();
            hadBuilders=false;
            ClearCourt();
            represented.Clear(); prominent.Clear();
            RoomResident=null;
            residents.Clear();
            WalkersDrawn = 0;
        }

        void ReleasePeople()
        {
            ReleaseRoutes();
            EndPavementSurvey();
            previousWalkScale=0;
            streetWalls=null;
            loadingOutfits=null;
            stagedActors?.Dispose();
            stagedActors=null;
            actors?.Dispose();
            actors=null;
            Town=null;
            streetTime=0;
        }
    }
}
