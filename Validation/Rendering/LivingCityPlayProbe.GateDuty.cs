#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EmpireCraft.Core;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        internal sealed partial class StreetArt
        {
            // Check the seat of the rig actually sent to the close or distant pass.
            internal bool HasMarketDriver(int slot,Vector3 seat)
            {
                Vector4 ink=(Color)ReadbackColor(964+slot);
                foreach(var batch in batches.Concat(near))
                    if(batch!=null)
                        for(int i=0;i<batch.Count;i++)
                            if(batch.Ids[i]==ink && ((Vector3)batch.Matrices[i].GetColumn(3)-seat).sqrMagnitude<.0001f)
                                return true;
                return false;
            }
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal object GateRoutes=>routes;
        internal object GateService=>transit;
        internal bool SameGateParty(TownCrowdResident[] people,Commuter[] cars)=>
            people.SequenceEqual(residents) && cars.SequenceEqual(Riders);

        // Keep the live town untouched. Exercise its surveyed gate geometry
        // with the shipped driver and pedestrian clocks on a straight approach.
        // A car-free era still needs to catch regressions in either direction.
        internal string CheckGateCrossing(CityStreetWallPlan.Portal door)
        {
            int bit=1<<door.Face;
            var measured=reservationsAtGates.First(g=>g.Bit==bit && g.Inside(door.Centre,.01));
            int stopped=0,exited=0,samples=0;
            float maxFoot=0,maxDrive=0;
            foreach(bool shared in new[]{false,true})
            foreach(int sign in new[]{-1,1})
            for(int mode=0;mode<3;mode++)
            {
                var test=new LivingCitySurface(this){site=site,plan=plan};
                var owner=shared?new LivingCitySurface(test):test;
                owner.reservationsAtGates.Add(measured);
                owner.closedSides=bit;
                var opening=measured;
                if(shared)
                {
                    // A remote gate is expressed in the neighbour's rotated,
                    // differently scaled chart. There is one walker and one
                    // physical clearance decision, even on a shared street.
                    var to=door.Centre+new CityPoint(-12,25);
                    var chart=new CityStreetJoin.Transform(door.Centre,door.Centre+door.Outside,to,
                        to+door.Outside.Rotate(.62)*1.13);
                    test.ShareDoors(owner,chart,door.Centre);
                    opening=test.adjacentDoors.Single().gate;
                }
                var centre=Plane(opening.Centre);
                var axis=Plane(opening.Axis)*sign;
                var start=centre-axis*120;
                var finish=centre+axis*120;
                Commuter car=null;
                TownCrowdResident walker=null;
                if(mode==0)
                {
                    var route=new TownCrowdRoute(new[]{start,centre,finish},TownDistrict.Housing,0,0,null,false);
                    // Pick a registered itinerary whose two stops actually
                    // straddle this door. Begin on a normal outward step.
                    for(uint seed=80;seed<140 && walker==null;seed++)
                    {
                        var candidate=new TownCrowdResident(site,0,null,route,seed,false);
                        if(candidate.NextStride(159,false)<=159)continue;
                        for(int n=0;n<600;n++)
                        {
                            candidate.ComputeScheduledState(n,out float at,out _,out bool back,out bool rest);
                            if(back || rest || at<68 || at>77)continue;
                            walker=candidate;
                            test.streetTime=n;
                            break;
                        }
                    }
                    if(walker==null)throw new InvalidOperationException("no crossing errand");
                    test.residents.Add(walker);
                }
                else
                {
                    var line=new CityStreetTransit.Line();
                    line.Add(start);line.Add(finish);line.Add(start);
                    car=new Commuter {Line=line,Bus=mode==2,S=70,ToStop=210,Occupants=1};
                    line.Sample(car.S,out car.At,out car.Dir);
                    test.Riders.Add(car);
                }
                var delay=new[]{.16f,.013f,.12f,.08f};
                Vector2 previous=default;
                bool released=false,occupied=false,departed=false;
                int waiting=0;
                for(int n=0;n<2100;n++)
                {
                    float dt=test.streetDelta=delay[n%delay.Length];
                    test.streetTime+=dt;
                    Vector2 point;
                    if(car!=null)
                    {
                        test.TickCommute(dt);
                        point=car.At;
                    }
                    else
                    {
                        test.ClearWalkers();
                        walker.ComputeScheduledState(test.streetTime-walker.TrafficWait,out var travel,out var lane,
                            out var returning,out var stationary);
                        walker.Route.SampleLocal(travel,lane,out walker.Position,out var face,out var side);
                        test.WaitAtDoor(walker,in test.walkers[0],ref travel,ref lane,ref returning,
                            ref face,ref side,ref stationary);
                        test.RememberWalker(0,walker,returning?-face:face,travel,false,false,returning,lane);
                        point=walker.Position;
                    }
                    float stride=n==0 ? 0 : Vector2.Distance(previous,point);
                    samples++;
                    float limit=car==null ? walker.Stride : car.Bus ? 7.22f : 8.8f;
                    if(stride>dt*limit+.002f)throw new InvalidOperationException($"gate teleport {stride}m in {dt}s");
                    if(car==null)maxFoot=Mathf.Max(maxFoot,stride);else maxDrive=Mathf.Max(maxDrive,stride);
                    bool inDoor=opening.Inside(OnLot(point),car==null ? .39f : car.Half+.18f);
                    if(!released)
                    {
                        if(inDoor)throw new InvalidOperationException("entered reserved door");
                        if(n>0 && stride<.0001f)waiting++;
                        else waiting=0;
                        if(waiting==16){owner.closedSides=0;released=true;stopped++;}
                    }
                    else if(inDoor)
                    {
                        if(!owner.ClearingDoor(bit))throw new InvalidOperationException("closing on traffic");
                        owner.closedSides=bit;occupied=true;
                    }
                    else if(occupied && Vector2.Dot(point-centre,axis)>0)
                    {
                        if(owner.ClearingDoor(bit))throw new InvalidOperationException("stale crossing");
                        departed=true;exited++;break;
                    }
                    previous=point;
                }
                if(!departed)throw new InvalidOperationException($"gate stuck sign={sign} mode={mode} wait={waiting}");
            }
            return $"PASSAGE measured={door.Centre} directions=2 charts=2 stop={stopped} clear={exited} steps={samples} " +
                $"maxFoot={maxFoot:F3}m maxDrive={maxDrive:F3}m";
        }

        internal bool DutyGate(CityStreetWallPlan ring,CityStreetWallPlan.Portal gate) =>
            !Fallen(ring) && !ring.GateLost(gate,Damage(ring)) && !gate.WaterGate && !SharedElsewhere(ring,gate.Centre)
            && (!surveyedGates.TryGetValue(gate.Centre,out var works) || !works.Water);
        internal Vector2[] SentryPixels()=>militaryFigures.Where(m=>TownFortifications.GateNames.Contains(m.post))
            .Select(m=>frame.Screen(m.feet+Vector3.up*.95f)).ToArray();
        internal (int,long,int,int)[] SentryNumbers()=>militaryFigures.Select(m=>m.soldier.Identity).ToArray();
        internal float PostSpacing()
        {
            float nearest=float.PositiveInfinity;
            for(int i=0;i<militaryFigures.Count;i++)
            {
                var a=militaryFigures[i];
                if(!TownFortifications.GateNames.Contains(a.post))continue;
                for(int j=0;j<i;j++)
                {
                    var b=militaryFigures[j];
                    if(TownFortifications.GateNames.Contains(b.post))
                        nearest=Mathf.Min(nearest,Vector3.Distance(a.feet,b.feet));
                }
            }
            return nearest;
        }

        internal bool GateOccupied(int face)=>ClearingDoor(1<<face);
        internal string GateQueue(int face)
        {
            int bit=1<<face;
            var line=new System.Text.StringBuilder($"gate {face} frame={walkIteration} clock={streetTime:F2}");
            double hour=FortificationGateController.Hour(Town.GameDay,site.Location.Longitude);
            foreach(var market in marketGates.Values)
                if(market.Occupies(bit,hour))line.Append($" market={market.Lane.Origin}");
            void Show(LivingCitySurface view,GatePassage gate)
            {
                if(gate.Bit!=bit || !view.UsingDoor(gate))return;
                line.Append($" centre={gate.Centre}");
                foreach(var head in view.sidewalkBins)
                for(int i=head-1;i>=0;i=view.walkers[i].Next-1)
                {
                    var w=view.walkers[i];
                    if(!gate.Inside(OnLot(w.Point),.39f))continue;
                    var r=view.residents[i];
                    line.Append($" walker={i} p={w.Point} face={w.Direction} walk={w.Walking} rest={!w.CanQueue} " +
                        $"t={w.Travel:F2}/{r.Route.Length:F2} back={w.Returning} waited={w.Waited:F2}/{r.TrafficWait:F2} " +
                        $"next={r.NextStride(w.Travel,false):F2}/{r.NextStride(w.Travel,true):F2}");
                }
                foreach(var rider in view.Riders)
                    if(gate.Inside(OnLot(rider.At),rider.Half+.18f))line.Append($" car={rider.At}");
                for(int i=0;i<view.patrolPositions.Length;i++)
                    if((view.patrolMask&(1<<i))!=0 && gate.Inside(view.patrolPositions[i],.39f))
                        line.Append($" patrol={i} p={view.patrolPositions[i]}");
            }
            foreach(var gate in reservationsAtGates)Show(this,gate);
            if(districtOwner!=null)foreach(var (peer,door) in districtOwner.adjacentDoors)
                if(peer==this)Show(districtOwner,door);
            return line.ToString();
        }

        // Use the same sky switches as FlatSkyRenderer.Bind. Only the
        // local rain session sees the dry interval. Keep the street clock,
        // camera, gate and market traffic frozen for this second exposure.
        internal void ClearCartWeather(Material sky,Action redraw,Action capture)
        {
            string[] fields={"_FlatClouds","_FlatCloudShadows","_FlatLightning","_FlatRain"};
            var values=Array.ConvertAll(fields,n=>sky.GetFloat(n));
            var shower=Town.StreetShower;
            var wet=(StreetRainAmount,streetFilm,streetPools,gotColumn,nextColumn);
            try
            {
                foreach(string field in fields)sky.SetFloat(field,0);
                Town.StreetShower.Advance(0,CityRainSession.DrySeconds);
                redraw();
                capture();
            }
            finally
            {
                for(int i=0;i<fields.Length;i++)sky.SetFloat(fields[i],values[i]);
                Town.StreetShower=shower;
                (StreetRainAmount,streetFilm,streetPools,gotColumn,nextColumn)=wet;
                redraw();
            }
        }

        // Sample the actual final pedestrian positions against each drawn
        // cart. In a top-down image a body hidden behind the wagon can look
        // like a passenger, so count both contact and the centre-line margin.
        internal sealed class MarketFootCheck
        {
            readonly Dictionary<TownCrowdResident,(int tick,Vector2 point)> last=new();
            int tick,pairs,hits,walls,steps;
            float maxStep,minGap=99;
            string example="";
            internal void Sample(LivingCitySurface view)
            {
                ++tick;
                for(int i=0;i<view.residents.Count;i++)
                {
                    ref var walker=ref view.walkers[i];
                    if(walker.Seen!=view.walkIteration || !walker.InView)continue;
                    var person=view.residents[i];
                    bool near=false;
                    for(int k=0;k<view.MarketCartsDrawn;k++)
                    {
                        var cart=view.cartBodies[k];
                        var diff=walker.Point-cart.at;
                        if(diff.sqrMagnitude>64)continue;
                        near=true;
                        float f=Vector2.Dot(diff,cart.front);
                        float s=diff.x*cart.front.y-diff.y*cart.front.x;
                        // Horse, shafts, cart bed and exposed hubs, with the
                        // width of the pedestrian included on both sides.
                        if(f< -2.25f || f>3.15f)continue;
                        float edge=f>2.4f?.46f:f>.63f?.74f:f>-.14f?1.02f:f> -1.5f?1.22f:1.02f;
                        float gap=Mathf.Abs(s)-edge;
                        minGap=Mathf.Min(minGap,gap);
                        ++pairs;
                        if(gap>=0)continue;
                        ++hits;
                        if(example.Length<325)example+=$" t{tick}r{i}c{k}({f:F2},{s:F2})";
                    }
                    if(!near)continue;
                    if(last.TryGetValue(person,out var prev) && prev.tick==tick-1)
                    {
                        ++steps;
                        maxStep=Mathf.Max(maxStep,Vector2.Distance(prev.point,walker.Point));
                        if(view.FixedFootBarrier(OnLot(prev.point),OnLot(walker.Point)))++walls;
                    }
                    last[person]=(tick,walker.Point);
                }
            }

            internal bool Clear=>hits==0 && walls==0 && maxStep<=.32f;
            internal bool Sampled=>pairs>0 && steps>0;
            internal string Summary=>$"CART WALK ticks={tick} steps={steps} pairs={pairs} overlaps={hits} " +
                $"clearance={minGap:F3}m barriers={walls} maxStep={maxStep:F3}m{example}";
        }

        // Match the actual leading cart submitted for rendering, not a
        // waiting clock at another entrance that happened to be nearby.
        internal TownCrowdResident LeadCart(CityPoint gate,bool waiting)
        {
            if(MarketCartsDrawn==0 || !marketGates.TryGetValue(gate,out var entry) || entry.Lane.Carts==0)return null;
            var step=entry.Visits[0].Last;
            if(!step.Visible || step.Returning || step.Waiting!=waiting)return null;
            var position=entry.Lane.Point(step.Distance);
            return (FirstMarketCart-P(position,GateDeck(position,.061f))).sqrMagnitude<.0001f ? entry.Trades[0] : null;
        }

        // More than one gate enters a wide frame. The first submission
        // need not be the same wagon we followed through the arch.
        internal int FindMarketDriver(CityPoint gate,TownCrowdResident driver,bool waiting,out Vector3 at)
        {
            at=default;
            if(!marketGates.TryGetValue(gate,out var entry) || entry.Lane.Carts==0 || entry.Trades[0]!=driver)return -1;
            var step=entry.Visits[0].Last;
            if(!step.Visible || step.Returning || step.Waiting!=waiting)return -2;
            var position=entry.Lane.Point(step.Distance);
            at=P(position,GateDeck(position,.061f));
            for(int i=0;i<MarketCartsDrawn;i++)
            {
                var body=cartBodies[i];
                if((body.at-new Vector2(at.x,at.z)).sqrMagnitude>=.0001f)continue;
                var seat=at+Vector3.up*.776f+new Vector3(body.front.x,0,body.front.y)*.41f;
                return actors.HasMarketDriver(i,seat)?i:-3;
            }
            return -4;
        }

        // The ordinary city preview has no scripted garrison. An empty
        // post is correct when the field army is elsewhere.
        internal int VerifyWatchRoll()
        {
            var roll=new List<TownSoldier>();
            int available=TownWallDefense.PresentInfantry(site.City,site.Key,site.Tile,roll,96);
            if(effectiveGuard!=available || assignedGateSlots>available || WatchDrawn>assignedGateSlots)
                throw new InvalidOperationException("watch exceeds the field roll");
            var seen=new HashSet<(int,long,int,int)>();
            int visible=0;
            foreach(var mark in militaryFigures)
            {
                if(mark.soldier.Attacking)continue;
                var number=mark.soldier.Identity;
                if(!seen.Add(number) || !roll.Any(s=>s.Identity==number))
                    throw new InvalidOperationException("duplicate or departed watchman");
                if(TownFortifications.GateNames.Contains(mark.post))visible++;
            }
            if(visible!=WatchDrawn || visible>0 && LitTorches==0)
                throw new InvalidOperationException("unaccounted night post or missing torch");
            return available;
        }

        internal (int active,int posted,int visible,int picked) CheckDuty(long unit)
        {
            int picked=0;
            var seen=new HashSet<(int,long,int,int)>();
            foreach(var mark in militaryFigures)
            {
                var who=mark.soldier;
                if(who.CorpsId!=unit || who.Slot>=who.Present || !seen.Add(who.Identity))
                    throw new InvalidOperationException("unbacked or duplicate soldier");
                if(SoldierAt(frame.Screen(mark.feet+Vector3.up*.95f),out var text) && text.Contains("#"+unit))picked++;
            }
            return (effectiveGuard,assignedGateSlots,seen.Count,picked);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // The closure reserves the route at once, even if its leaves must
        // stay open while the last walker, cart or patrol clears the sill.
        static void ClearGateBeforeTravel(LivingCitySurface view,int face,float angle)
        {
            int steps=0;
            while(view.GateOccupied(face))
            {
                if(steps==64 || steps==256 || steps==512)
                    Report($"GATE draining {steps} "+view.GateQueue(face));
                Check(++steps<=512,"traffic stalled inside closing gate");
                var town=view.Town;
                view.Tick(nav,demo.CityMaps,site,angle,.16f,town,.16f);
                Check(view.GateMotion(face).CanCross && (view.BlockMask&(1<<face))!=0,
                    "shutter closed on an occupant or admitted new traffic");
                // An in-flight cart also needs its market clock. Keep
                // the scheduled 05:24 and 19:30 bell samples exact.
                if(!town.WatchClockPreview)
                    town.SampleNightWatch(town.GameDay+.16/FlatSolarClock.SecondsPerDayAtNormalSpeed,
                        view.Frame.Radial*(town.IsNight?-1:1));
            }
            if(steps>0)Report($"GATE drained side={face} steps={steps}");
        }

        static void DutyInteriorShot(string name,RenderTexture view)
        {
            var previous=RenderTexture.active;
            var target=RenderTexture.GetTemporary(view.width,view.height,0,RenderTextureFormat.ARGB32);
            var copy=new Texture2D(view.width,view.height,TextureFormat.RGB24,false,false);
            try
            {
                Graphics.Blit(view,target);
                RenderTexture.active=target;
                copy.ReadPixels(new Rect(0,0,view.width,view.height),0,0);
                copy.Apply(false);
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),copy.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(copy);
            }
        }

        static void DutyInside(LivingCitySurface view,EC.CorpsData unit)
        {
            var city=site.City;
            var snapshot=BuildingInteriorBuilder.Build(city.World,city,0,BuildingInteriorKind.Watchtower,"望楼",
                site.ArchitectureFamily,site.Family,null,null,false,site.Key,site.Tile);
            using(var room=new BuildingInteriorStage{PostedOutside=view.PostedOutside})
            {
                room.Load(snapshot);
                Check(room.ActorCount==4 && snapshot.Occupants.All(o=>o.Soldier is TownSoldier member &&
                    member.CorpsId==unit.id && !view.PostedOutside(member)),"watchtower reused a sentry or civilian");
                float gap=1;
                for(int i=0;i<room.ActorCount;i++)
                for(int j=0;j<i;j++)
                    gap=Mathf.Min(gap,Vector2.Distance(room.ViewportPosOfOccupantHead(i),room.ViewportPosOfOccupantHead(j)));
                Check(gap>.065f,"overlapping arms-rack sentries");
                Report($"TOWER distinct={room.ActorCount} nearestHeads={gap:F3}");
                DutyInteriorShot("gate-duty-tower",room.Texture);
                unit.task="march";
                room.Tick(.04f);
                Check(room.ActorCount==0 && snapshot.Occupants.Count==0,"tower lost contact with unit");
                DutyInteriorShot("gate-duty-tower-empty",room.Texture);
                unit.task="reserve";
                room.Tick(.04f);
                Check(room.ActorCount==4,"watchtower failed to restaff");
            }
            var session=CK3CourtEventEngine.OpenSession(city.World,city.Realm,site.ArchitectureFamily,site.Family);
            var capital=city.World.CityByKey(session.CapitalCityId);
            var state=capital.GetOrCreate().stability;
            float old=state?.virtual_garrison??0;
            try
            {
                if(state!=null)state.virtual_garrison=0;
                unit.zone_id=capital.Tile;
                using var court=new RoyalCourtStage{PostedOutside=view.PostedOutside};
                court.LoadSession(session);
                Check(court.GuardCount==2 && session.Guards.All(g=>g.CorpsId==unit.id && !view.PostedOutside(g)),
                    "invalid throne-room appointment");
                DutyInteriorShot("gate-duty-escort",court.Texture);
                unit.task="march";
                court.Tick(.04f,RoyalCourtPhase.PetitionerSpeaking,false);
                Check(court.GuardCount==0 && session.Guards.Count==0,"court retained a departed guard");
                DutyInteriorShot("gate-duty-escort-empty",court.Texture);
                Report($"INTERIOR actual=#{unit.id} tower=4/0/4 court=2/0 capital={capital.Id} streetDuplicates=0");
            }
            finally
            {
                if(state!=null)state.virtual_garrison=old;
                unit.zone_id=site.Tile;
                unit.task="reserve";
            }
        }

        // A historic gate can have an alley with no room for an axle.
        // Run its real survey and a separate three-cart road in all cases.
        static async Task CheckMarketDay(LivingCitySurface view)
        {
            var roads=view.Rings.Where(r=>r.Rank==0)
                .SelectMany(r=>r.Portals.Where(g=>view.DutyGate(r,g)).Select(g=>view.MarketApproach(r,g)))
                .Where(l=>l.Available).OrderByDescending(l=>l.Carts).ToArray();
            var trader=await FindMarketTraffic(true);
            Check(trader.Carts>0,"no same-camera view of an arriving driver, horse and load beyond both sides of a gate");
            var actual=await FindMarketTraffic();
            Check(actual.Carts>0,"no rendered morning cart on a surveyed gate road");
            int ticks=0,admitted=0,declined=0;
            // Include one road shorter than the second waiting place
            // and another too short for a single parked cart.
            foreach(var lane in roads.Take(1).Append(actual)
                .Append(new CityWatchApproach(default,new CityPoint(1,0),11.04,24.84,3.4))
                .Append(new CityWatchApproach(default,new CityPoint(1,0),5.52,9.66,4.1))
                .Append(new CityWatchApproach(default,new CityPoint(1,0),5.52,5.52,1.44)))
            for(int mode=0;mode<4;mode++)
            {
                var clocks=new CityWatchApproach.VisitClock[3];
                const double step=.013;
                for(double t=0;t<48;t+=step)
                {
                    double hour=t%24;
                    bool late=hour>=14;
                    bool pass=hour>=6 && hour<19 && (mode==0 || mode==2 && hour>(late?18.45:9.3) ||
                        mode==3 && hour%.29<.135);
                    double stride=step*FlatSolarClock.SecondsPerDayAtNormalSpeed/24*(late?3.31:3.91)+1e-5;
                    double near=-lane.Inner+(late?.58:3.21),far=lane.Outer-(late?.48:2);
                    for(int i=0;i<clocks.Length;i++)
                    {
                        ticks++;
                        var prev=clocks[i].Last;
                        var next=clocks[i].Advance(lane,hour,i,pass);
                        if(prev.Visible && !next.Visible)
                        {
                            if(prev.Turn>0)
                            {
                                Check(mode!=0 && far-prev.Distance<=stride,"queue lost at the bell");
                                declined++;
                            }
                            else
                            {
                                Check(mode!=1 && prev.Distance-near<=stride,"visitor vanished mid-street");
                                admitted++;
                            }
                        }
                        if(!next.Visible)continue;
                        Check(next.Returning==late && (!prev.Visible ? far-next.Distance<=stride :
                            Math.Abs(next.Distance-prev.Distance)<=stride),"visitor jumped at shutter");
                        if(!pass && (!prev.Visible || prev.Distance>=lane.Park-.001))
                            Check(next.Distance>=lane.Park-.001,"visitor entered reserved gate");
                        if(i>0 && clocks[i-1].Last.Visible)
                            Check((clocks[i-1].Last.Distance-next.Distance)*(late?1:-1)>=(late?2.39:6.38),
                                "market line collided");
                    }
                }
            }
            Check(admitted>0 && declined>0,"untested market closure");
            Report($"MARKET days=2 measured={roads.Length} capacity={roads.FirstOrDefault().Carts} " +
                $"cartLane={actual.Carts} referenceRoads=3 ticks={ticks} admitted={admitted} turned={declined}");
        }

        // Compare with the same paused frame and the market layer hidden.
        // Only the actual street render is saved. Keep the same driver,
        // axle position and shutter angle across the two reference draws.
        static bool CartPortrait(LivingCitySurface view,CityStreetWallPlan.Portal gate,CityWatchApproach lane,
            TownCrowdResident driver,bool waiting,float angle,string name)
        {
            int slot=view.FindMarketDriver(gate.Centre,driver,waiting,out var at);
            Check(slot>=0,"missing cart or driver at the recorded road station "+slot);
            bool Unmoved()=>view.FindMarketDriver(gate.Centre,driver,waiting,out var current)>=0 && current==at;
            var frame=view.Frame;
            var facing=new Vector3((float)-lane.Out.X,0,(float)-lane.Out.Y);
            var photo=Shot(name,true);
            var before=view.Opening(gate.Face);
            bool visits=CityWatchPresentation.MarketVisits;
            Color32[] bare;
            try
            {
                CityWatchPresentation.MarketVisits=false;
                view.Tick(nav,demo.CityMaps,site,angle,0,view.Town,0);
                bare=Shot(null,true);
            }
            finally
            {
                CityWatchPresentation.MarketVisits=visits;
                view.Tick(nav,demo.CityMaps,site,angle,0,view.Town,0);
            }
            Check(Unmoved() && view.Opening(gate.Face)==before,"reference draw displaced cart or gate");
            int Ink(float forward,float height,float width,float half)
            {
                var p=frame.Screen(at+facing*forward+Vector3.up*height);
                int w=Mathf.CeilToInt(frame.PixelsPerMetre*width),h=Mathf.CeilToInt(frame.PixelsPerMetre*half);
                int x=(int)p.x,y=(int)p.y,count=0;
                if(x<w || y<h || x+w>cam.pixelWidth || y+h>cam.pixelHeight)return 0;
                for(int j=y-h;j<y+h;j++)
                for(int i=x-w;i<x+w;i++)
                {
                    int n=cam.pixelWidth*j+i;
                    var a=photo[n];var b=bare[n];
                    if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>32)count++;
                }
                return count;
            }
            int torso=Ink(.41f,1.96f,.22f,.29f),load=Ink(-.83f,1.05f,.48f,.34f),horse=Ink(1.6f,1.2f,.25f,.30f);
            Report($"CART PHOTO {name} centre={frame.Screen(at)} pixels(driver/load/horse)={torso}/{load}/{horse}");
            if(torso<45 || load<100 || horse<50)return false;
            var rain=view.Moisture;
            int gear=view.RainGearDrawn;
            void Redraw()
            {
                view.Tick(nav,demo.CityMaps,site,angle,0,view.Town,0);
                Check(view.Frame.Centre==frame.Centre && view.Frame.Forward==frame.Forward &&
                    view.Frame.PixelsPerMetre==frame.PixelsPerMetre && Unmoved() && view.Opening(gate.Face)==before,
                    "weather redraw moved the camera, gate or trader");
            }
            view.ClearCartWeather(nav.SurfaceMaterial,Redraw,()=>
            {
                Check(view.Moisture==Vector3.zero && !view.Town.StreetShower.Active && view.RainGearDrawn==0,
                    "rain, puddles or umbrellas in clear market weather");
                Shot(name+"-clear");
            });
            Check(view.Moisture==rain && view.RainGearDrawn==gear,"failed to restore market weather");
            Report($"CART SKY {name} live={rain:F3} gear={gear} clear=(0,0,0) gear=0 restored=True");
            return true;
        }

        // Find an exterior-facing approach in the same campaign. Retain
        // the compact one-cart market as a separate stop and restart test.
        static async Task<CityWatchApproach> FindMarketTraffic(bool portrait=false)
        {
            var original=site;
            int originalEra=CityMapLayer.PreviewEra;
            double day=app.World.Day;
            float angle=Mathf.PI*2/app.World.Width;
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            try
            {
                var stops=portrait?new[]{(1,2),(original.Key,2),(15,2),(6,2),(5,1),(4,1),(4,3),(original.Key,1)}:
                    new[]{(53,2),(4,2),(5,1),(53,3),(4,3)};
                foreach(var (key,era) in stops)
                {
                    site=catalogue.Sites.FirstOrDefault(s=>s.Key==key);
                    if(site==null)continue;
                    CityMapLayer.PreviewEra=era;
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    float ppt=angle/site.Scale;
                    await CentreOn(site.Location,ppt*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Paved &&
                        demo.Streets.StreetsOpaque && demo.Streets.Plan?.Era==era,"cart road "+key,80);
                    var view=demo.Streets;
                    var town=view.Town;
                    if(town==null)continue;
                    bool Focused()=>demo.InStreets && view.Site?.Key==key && view.Town==town && view.Plan?.Era==era;
                    await Frames(48);
                    if(!Focused())continue;
                    var roads=view.Rings.Where(r=>r.Rank==0).SelectMany(r=>r.Portals.Where(g=>view.DutyGate(r,g))
                        .Select(g=>(gate:g,lane:view.MarketApproach(r,g)))).Where(x=>x.lane.Carts>0)
                        .OrderByDescending(x=>x.lane.Inner>=10).ThenByDescending(x=>x.lane.Carts)
                        .ThenByDescending(x=>x.lane.Inner).ToArray();
                    int pairs=0;
                    for(int i=0;i<roads.Length;i++)
                    for(int j=0;j<i;j++)
                    {
                        var x=roads[i].lane;var y=roads[j].lane;
                        var a=x.Point(-x.Inner);var b=x.Point(x.Outer);
                        var p=y.Point(-y.Inner);var q=y.Point(y.Outer);
                        Check(!CityGeometry.Intersect(a,b,p,q,out _,out _) &&
                            CityGeometry.SegmentDistance(a,p,q,out _)>=4.4 && CityGeometry.SegmentDistance(b,p,q,out _)>=4.4 &&
                            CityGeometry.SegmentDistance(p,a,b,out _)>=4.4 && CityGeometry.SegmentDistance(q,a,b,out _)>=4.4,
                            "two market queues share a junction");
                        pairs++;
                    }
                    Report($"MARKET search site={key} era={era} roads={roads.Length} separatePairs={pairs}");
                    var forward=view.Frame.Forward;
                    double Facing(CityPoint normal)=>-(forward.x*normal.X+forward.z*normal.Y)/
                        Math.Max(.001,Math.Sqrt(forward.x*forward.x+forward.z*forward.z));
                    // With a head-on lane the flag can cover the driver as
                    // he emerges on the far side. Prefer a clear three-quarter
                    // view for the joint portrait. Measure every surveyed pair
                    // above, and keep the same cart, clock and flag throughout.
                    bool ClearOfMast(CityStreetWallPlan.Portal gate,CityWatchApproach lane)
                    {
                        var axle=lane.Point(-Math.Min(13,lane.Inner-3.4));
                        var side=view.Frame.Right;
                        return Math.Abs((axle.X-gate.Centre.X)*side.x+(axle.Y-gate.Centre.Y)*side.z)>4;
                    }
                    var candidates=portrait?roads.Where(r=>Facing(r.gate.Outside)>.08 && Facing(r.lane.Out)>0)
                        .OrderByDescending(r=>ClearOfMast(r.gate,r.lane))
                        .ThenByDescending(r=>r.lane.Inner>=13)
                        .ThenByDescending(r=>Facing(r.lane.Out)).ToArray():roads;
                    if(portrait)Report("CART APPROACH "+string.Join(" ",roads.Select(r=>
                        $"s{r.gate.Section} face={Facing(r.gate.Outside):F2} lane={Facing(r.lane.Out):F2} inner={r.lane.Inner:F1}m")));
                    foreach(var (gate,lane) in candidates)
                    {
                        double inside=Math.Min(portrait?13:8,lane.Inner-3.4);
                        var target=lane.Point(portrait?(lane.Park-inside)*.5:lane.Park-.6);
                        float ppm=16;
                        if(portrait)
                        {
                            var span=new Vector3((float)lane.Out.X,0,(float)lane.Out.Y)*(float)(lane.Park+inside);
                            float w=Mathf.Abs(Vector3.Dot(view.Frame.Right,span))+11;
                            float h=Mathf.Abs(Vector3.Dot(view.Frame.Up,span))+9;
                            ppm=Mathf.Min(52,Mathf.Min(cam.pixelWidth/w,cam.pixelHeight/h));
                        }
                        string prefix=portrait?"gate-duty-trader-":"gate-duty-market-";
                        await CentreOn(site.Offset(new Vector2((float)target.X,(float)target.Y)*
                            CityViewTerrain.TownMetresPerCityMetre),ppt*ppm);
                        if(!Focused())break;
                        int stage=town.NightStageOverride,bit=1<<gate.Face;
                        double time=town.GameDay;
                        double midnight=Math.Floor(time)+1-site.Location.Longitude/(2*Math.PI);
                        bool preview=town.WatchClockPreview,ordered=false;
                        void Clock(double hour)
                        {
                            town.SampleNightWatch(midnight+hour/24,view.Frame.Radial);
                            view.Tick(nav,demo.CityMaps,site,angle,1,town,.08f);
                        }
                        try
                        {
                            town.NightStageOverride=0;town.WatchClockPreview=true;
                            Clock(5.65);
                            if(view.GateMotion(gate.Face).CanCross)
                            {
                                ClearGateBeforeTravel(view,gate.Face,angle);
                                Clock(5.65);
                            }
                            var driver=view.LeadCart(gate.Centre,true);
                            if(driver==null || view.WaitingCarts<=0)continue;
                            int waiting=view.WaitingCarts;
                            var walk=new LivingCitySurface.MarketFootCheck();
                            walk.Sample(view);
                            var station=view.FirstMarketCart;
                            Check((view.BlockMask&bit)!=0 && view.Opening(gate.Face)<.005f,"unsecured gate before dawn");
                            var camera=view.Frame;
                            if(portrait)
                            {
                                if(!CartPortrait(view,gate,lane,driver,true,angle,prefix+"line"))continue;
                            }
                            else Shot(prefix+"line");
                            int samples=0;
                            float step=0;
                            var last=station;
                            void Follow(double hour)
                            {
                                Clock(hour);
                                walk.Sample(view);
                                Check(view.LeadCart(gate.Centre,false)==driver,"lost the cart beneath the gatehouse");
                                Check(view.Frame.Centre==camera.Centre && view.Frame.Forward==camera.Forward &&
                                    view.Frame.PixelsPerMetre==camera.PixelsPerMetre,"camera moved while cart was entering");
                                step=Mathf.Max(step,Vector3.Distance(last,view.FirstMarketCart));
                                last=view.FirstMarketCart;
                                samples++;
                            }
                            Clock(6.01);walk.Sample(view);Follow(6.12);
                            Check((view.BlockMask&bit)==0 && view.LeadCart(gate.Centre,false)==driver,
                                "market gate did not release the waiting driver");
                            float first=Vector3.Distance(station,view.FirstMarketCart);
                            Check(first>.4f && view.GateOccupied(gate.Face),"cart did not start its approach");
                            if(portrait)Shot(prefix+"release");
                            ordered=view.ToggleGate(gate.Face);
                            Check(ordered,"gate order while a market cart was crossing");
                            for(int k=1;k<=4;k++)Follow(6.12+k*.05);
                            Check((view.BlockMask&bit)!=0 && view.GateMotion(gate.Face).CanCross &&
                                view.LeadCart(gate.Centre,false)==driver,"cart vanished or gate closed on the cart");
                            float distance=Vector3.Distance(station,view.FirstMarketCart);
                            Check(Mathf.Abs(distance-4.8875f)<.1f,"gate order displaced the leading cart");
                            Shot(prefix+"admission");
                            // The lintel can hide the whole cart. Follow
                            // this driver until he emerges on the inside.
                            double until=6.07+(lane.Park+inside)/(3.91*FlatSolarClock.SecondsPerDayAtNormalSpeed/24);
                            for(double at=6.37;at<until;at+=.05)Follow(at);
                            Follow(until);
                            Check(view.LeadCart(gate.Centre,false)==driver &&
                                Mathf.Abs(Vector3.Distance(station,view.FirstMarketCart)-(float)(lane.Park+inside))<.1f,
                                "same cart did not emerge on the inside road");
                            Check(step<=1.01f,"market cart skipped over a part of the road");
                            if(portrait)
                            {
                                if(!CartPortrait(view,gate,lane,driver,false,angle,prefix+"inside"))continue;
                            }
                            else Shot(prefix+"inside");
                            Report(walk.Summary);
                            Check(walk.Clear && (!portrait || walk.Sampled),"invalid pedestrian clearance at market gate");
                            Report($"MARKET rendered site={key} era={era} section={gate.Section} capacity={lane.Carts} " +
                                $"waiting={waiting} first={first:F2} closing={distance:F2} inside={inside:F2} sameDriver=True " +
                                $"exterior={portrait} samples={samples} maxStep={step:F3}m");
                            if(portrait)
                            {
                                // The close driver view crops out the roof. Keep the
                                // actual gate, trading party and local weather, and
                                // check the owning country's flag in the same frame.
                                var mast=view.ProbeMast(gate.Centre);
                                var flag=mast+Vector3.up*2.42f;
                                var parked=view.FirstMarketCart;
                                // The gate drill advances its clock synchronously.
                                // CentreOn yields real game frames, so freeze the
                                // world on the very same morning before reframing.
                                app.World.Day+=town.GameDay-app.CalendarDay+1e-8;
                                var mid=view.Frame.Ground((view.Frame.Screen(flag)+
                                    view.Frame.Screen(view.FirstMarketCart+Vector3.up))*.5f);
                                await CentreOn(site.Offset(new Vector2(mid.x,mid.z)*
                                    CityViewTerrain.TownMetresPerCityMetre),ppt*34);
                                Check(Focused(),"market standard lost its town");
                                int slot=view.FindMarketDriver(gate.Centre,driver,false,out var tracked);
                                float shift=Vector3.Distance(parked,tracked);
                                Report($"MARKET shift={shift:F4}m carts={view.MarketCartsDrawn} sameDriver={slot>=0} slot={slot} "+
                                    $"hour={FortificationGateController.Hour(town.GameDay,site.Location.Longitude):F5} target={until:F5} mast={view.ProbeMast(gate.Centre)}");
                                Check(view.ProbeMast(gate.Centre)==mast && slot>=0 && shift<.01f,
                                    "showing the gate standard replaced the cart or moved the roof");
                                var safe=view.Frame.Viewport;
                                safe.xMin+=106; safe.yMin+=90; safe.xMax-=106; safe.yMax-=90;
                                var top=view.Frame.Screen(flag);
                                var cart=view.Frame.Screen(tracked);
                                Check(safe.Contains(top) && safe.Contains(cart),"clipped cart or standard at "+top+" / "+cart);
                                CheckFlagPixels(view.ProbeStandard,site.City,"market");
                                Report($"MARKET colours site={key} gate={gate.Centre} flag={top} cart={cart} rain={view.StreetRainAmount:F3} gear={view.RainGearDrawn}");
                                WriteEnsign(FlagSource(site.City),prefix+"national-source");
                                Check(CartPortrait(view,gate,lane,driver,false,angle,prefix+"national"),
                                    "national standard view obscured the trader, grain or horse");
                            }
                            return lane;
                        }
                        finally
                        {
                            if(ordered)town.SetStreetOrder(gate.Face,false);
                            town.WatchClockPreview=preview;town.NightStageOverride=stage;
                            town.SampleNightWatch(time,nav.SurfaceMaterial.GetVector("_FlatSun"));
                        }
                    }
                }
                return default;
            }
            finally
            {
                CityMapLayer.PreviewEra=originalEra;site=original;app.World.Day=day;
            }
        }

        // A roof can cover both projected hit boxes. Capture the same
        // assigned soldiers from an outward-facing gate and measure their
        // pixels while the campaign and pedestrian clocks remain paused.
        static async Task CheckSentryImages(LivingCitySurface view,CityStreetWallPlan.Portal[] gates,EC.CorpsData unit,float ppt)
        {
            var forward=view.Frame.Forward;
            float spacing=float.PositiveInfinity;
            bool confirmed=false;
            foreach(var door in gates.OrderBy(g=>forward.x*g.Outside.X+forward.z*g.Outside.Y))
            {
                unit.task="reserve";
                var centre=new Vector2((float)door.Centre.X,(float)door.Centre.Y);
                await CentreOn(site.Offset(centre*CityViewTerrain.TownMetresPerCityMetre),ppt*50);
                await Frames(5);
                spacing=Mathf.Min(spacing,view.PostSpacing());
                var positions=view.SentryPixels();
                var status=view.CheckDuty(unit.id);
                if(confirmed || positions.Length!=2 || status.picked<2)continue;
                var armed=Shot("gate-duty-sentries",true);
                var still=Shot(null,true);
                unit.task="march";
                await Frames(2);
                Check(view.CheckDuty(unit.id)==(0,0,0,0),"sentry retained a marching unit");
                var empty=Shot("gate-duty-sentries-released",true);
                int Ink(Vector2 mid,Color32[] other)
                {
                    int changed=0;
                    for(int y=Math.Max(0,(int)mid.y-36);y<Math.Min(cam.pixelHeight,(int)mid.y+36);y++)
                    for(int x=Math.Max(0,(int)mid.x-22);x<Math.Min(cam.pixelWidth,(int)mid.x+22);x++)
                    {
                        int p=y*cam.pixelWidth+x;
                        var a=armed[p];var b=other[p];
                        if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>32)changed++;
                    }
                    return changed;
                }
                var changed=positions.Select(mid=>Ink(mid,empty)-Ink(mid,still)).ToArray();
                Report($"SENTRY #{unit.id} face={door.Face} section={door.Section} mid={string.Join("/",positions)} bodyPixels={string.Join("/",changed)}");
                confirmed=changed.Min()>=100;
            }
            Report($"POSTS gates={gates.Length} minSpacing={spacing:F3}m");
            Check(confirmed,"no unobstructed view of both real sentries");
            Check(spacing>=.85f,"neighbouring portals put two soldiers on the same ground");
            unit.task="march";
            await Frames(2);
            Check(view.CheckDuty(unit.id)==(0,0,0,0),"a secondary gate kept the departing formation");
        }

        static async Task CheckGateDuty()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=2;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==2 &&
                demo.Streets.Paved && demo.Streets.Rings?.Count>0,"historic walls",55);
            var view=demo.Streets;
            var gates=view.Rings.SelectMany(r=>r.Portals.Where(g=>view.DutyGate(r,g))).ToArray();
            Check(gates.Length>0,"no dry gate");
            var city=site.City;
            var units=EC.CorpsSystem.Of(city.Realm);
            // All changes stay within this isolated, paused campaign probe.
            // Retain object identities as well as the assignment order.
            var old=units.ToArray();
            var data=city.GetOrCreate();
            var state=data.stability;
            float guard=state?.virtual_garrison??0;
            var unit=new EC.CorpsData{id=city.World.NextRecordId,serial=57,kingdom_id=city.Realm.Id,
                home_city_id=city.Id,zone_id=site.Tile,arm=(int)EC.CorpsArmSystem.Arm.Infantry,
                task="reserve",strength=80,full=80,phantom=.25f};
            var gate=gates[0];
            var point=site.Offset(new Vector2((float)gate.Centre.X,(float)gate.Centre.Y)*CityViewTerrain.TownMetresPerCityMetre);
            try
            {
                units.Clear();
                if(state!=null)state.virtual_garrison=0;
                await CentreOn(point,ppt*12);
                await Wait(()=>view.ResidentCount>0,"pedestrian roster",35);
                await Frames(8);
                var people=view.Residents.ToArray();
                var cars=view.Riders.ToArray();
                var routes=view.GateRoutes;
                var service=view.GateService;
                Check(view.CheckDuty(unit.id)==(0,0,0,0) && view.WatchDrawn==0,"unpaid guard at empty gate");
                Shot("gate-duty-empty");
                units.Add(unit);
                await Frames(3);
                var supplied=view.CheckDuty(unit.id);
                Report($"GATE face={gate.Face} site={site.Key} era={view.Plan.Era} corps={EC.CorpsSystem.Enabled} " +
                    $"armed={supplied} portals={view.PortalsDrawn} watch={view.WatchDrawn}");
                Check(supplied.active==60 && supplied.visible>0 && supplied.picked>0,"real guard unavailable at wall");
                Shot("gate-duty-real");
                var numbers=view.SentryNumbers();
                for(int action=0;action<4;action++)
                {
                    Check(view.ToggleGate(gate.Face),"reversible gate order");
                    if((action&1)==0)ClearGateBeforeTravel(view,gate.Face,Mathf.PI*2/app.World.Width);
                    for(int n=0;n<8;n++)
                    {
                        view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.1f,view.Town,.1f);
                        Check(numbers.SequenceEqual(view.SentryNumbers()),"a shutter order replaced a posted soldier");
                        Check(routes==view.GateRoutes && service==view.GateService && view.SameGateParty(people,cars),
                            "a shutter order replaced an agent during movement");
                    }
                    await Frames(2);
                    Report($"GATE order={action+1} opening={view.Opening(gate.Face):F3} mask={view.BlockMask}");
                    Check(view.Opening(gate.Face)==(action&1),"reversed gate missed its stop after draining");
                    if(action<2)Shot(action==0?"gate-duty-closed":"gate-duty-reopened");
                    Check(routes==view.GateRoutes && service==view.GateService && view.SameGateParty(people,cars),
                        "a shutter order replaced a route, a rider, or a resident");
                }
                Report($"GATE continuity orders=4 pedestrians={people.Length} cars={cars.Length} sameObjects=True");
                Report(view.CheckGateCrossing(gate));
                await CentreOn(point,ppt*45);
                var nearby=view.CheckDuty(unit.id);
                Check(nearby.visible>0 && nearby.picked>0 && view.SentryNumbers().All(n=>numbers.Contains(n)),
                    "zoom changed the unit on duty");
                Shot("gate-duty-portrait");
                DutyInside(view,unit);
                unit.task="march";
                await Frames(2);
                Check(view.CheckDuty(unit.id)==(0,0,0,0),"marching formation left a copy at the gate");
                Shot("gate-duty-withdrawn");
                await CheckSentryImages(view,gates,unit,ppt);
                await CentreOn(point,ppt*12);
                Shot("gate-duty-deployed");
                unit.task="defend";unit.sector_city_id=city.Id;unit.target_zone_id=site.Tile;
                await Frames(2);
                EC.CorpsSystem.Casualties(unit,76);
                await Frames(2);
                var hurt=view.CheckDuty(unit.id);
                Check(hurt.active==3 && hurt.posted<=3 && hurt.visible<=3,"stale slots after battle losses");
                var dry=view.Rings.First(r=>r.Rank==0);
                var span=Enumerable.Range(0,20).Select(dry.HitSpan).Where(view.CanPractice)
                    .OrderBy(s=>CityPoint.Distance(s.Centre,gate.Centre)).First();
                await CentreOn(site.Offset(new Vector2((float)span.Centre.X,(float)span.Centre.Y)*
                    CityViewTerrain.TownMetresPerCityMetre),ppt*26);
                Check(view.ToggleExercise(span.Section),"a pair of real soldiers could not train");
                for(int i=0;i<36;i++)
                    view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.1f,view.Town,.1f);
                var exercise=view.CheckDuty(unit.id);
                Check(view.Exercising && exercise.active==3 && exercise.visible<=3 &&
                    view.WallGuardCount==1 && view.WallOpponents==1,"unfunded training pair");
                Shot("gate-duty-drill");
                EC.CorpsSystem.Casualties(unit,4);
                await Frames(2);
                Check(!view.Exercising && view.WallGuardCount==0 && view.WallOpponents==0 &&
                    !view.ToggleExercise(span.Section),"empty roll continued to damage a practice wall");
                Check(view.CheckDuty(unit.id)==(0,0,0,0),"guard remained after annihilation");
                Report($"DRILL section={span.Section} roll=3 defenders=1 partners=1 lost=3 resumed=False");
                Report($"DUTY #{unit.id} empty=0 supplied={supplied} marching=0 afterLoss={hurt} annihilated=0");
            }
            finally
            {
                units.Clear();
                units.AddRange(old);
                if(state!=null)state.virtual_garrison=guard;
            }
            await CheckMarketDay(view);
        }
    }
}
#endif
