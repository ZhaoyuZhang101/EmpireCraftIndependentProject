using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A local market visit is a street performance on the measured end
        // of a road. Only the overland dispatch system owns paid consignments.
        sealed class MarketGate
        {
            internal readonly CityWatchApproach Lane;
            internal readonly TownCrowdResident[] Trades;
            internal readonly TownCrowdResident Inspector;
            internal readonly CityPoint Booth;
            readonly int side;
            internal readonly CityWatchApproach.VisitClock[] Visits=new CityWatchApproach.VisitClock[3];
            internal bool HasVisitors=>Visits[0].Last.Visible || Visits[1].Last.Visible || Visits[2].Last.Visible;
            internal bool Occupies(int bit,double hour)
            {
                if(bit!=side || !Lane.Available)return false;
                foreach(var trip in Visits)if(trip.Committed(Lane,hour))return true;
                return false;
            }

            internal MarketGate(CityWatchApproach lane,CityStreetWallPlan.Portal gate,
                TownSite home,CityGrowth city,CityStreetAccess access)
            {
                side=1<<gate.Face;
                Lane=lane;
                if(!lane.Available)return;
                Trades=new TownCrowdResident[6];
                uint key=TownCrowdResident.Hash(unchecked((uint)(home.Key*31847+gate.Section*79)+(uint)(gate.Station*32)));
                for(int i=0;i<3;++i)
                {
                    uint seed=TownCrowdResident.Hash(key+(uint)i*1531);
                    if(i<lane.Carts)
                        Trades[i]=new TownCrowdResident("赶集车夫",seed,TownProfession.Merchant,(seed&3)==0,true);
                    Trades[i+3]=new TownCrowdResident("晚归行人",TownCrowdResident.Hash(seed+37),
                        i==1 ? TownProfession.Farmer : TownProfession.Commoner,(seed&1)==0);
                }
                if(lane.Carts==0)return;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var offset=lane.Facing(lane.Park-.49).Perp*(1.54*sign);
                    var p=lane.Point(lane.Park-.49)+offset;
                    var terrain=city.Site.Terrain;
                    if(terrain!=null && (terrain.IsWater(p.X,p.Y) || terrain.IsSteep(p.X,p.Y)) ||
                        access.Parcels.Blocked(p,p,.4)) continue;
                    Inspector=new TownCrowdResident("验货吏",TownCrowdResident.Hash(key+89),TownProfession.Merchant,false,true);
                    Booth=p;
                    break;
                }
            }
        }

        readonly Dictionary<CityPoint,MarketGate> marketGates=new();
        int marketSurveys;
        readonly (Vector2 at,Vector2 front)[] cartBodies=new (Vector2,Vector2)[6];
        internal int MarketCartsDrawn {get;private set;}
        internal int MarketChecks {get;private set;}
        internal int WaitingCarts {get;private set;}
        internal int ReturningDrawn {get;private set;}
        internal Vector3 FirstMarketCart {get;private set;}
        internal Vector3 FirstHomebound {get;private set;}

#if UNITY_EDITOR
        internal CityWatchApproach MarketApproach(CityStreetWallPlan ring,CityStreetWallPlan.Portal gate)
        {
            if(!surveyedGates.TryGetValue(gate.Centre,out var works) || works.Water)return default;
            marketSurveys=0;
            return MarketAt(gate,Tier(ring),works)?.Lane ?? default;
        }
#endif

        void BeginMarketVisits()
        {
            MarketCartsDrawn=ReturningDrawn=MarketChecks=WaitingCarts=0;
            marketSurveys=0;
        }

        MarketGate MarketAt(CityStreetWallPlan.Portal gate,int tier,GateWorks works)
        {
            if(marketGates.TryGetValue(gate.Centre,out var market))return market;
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null || marketSurveys>=2)return null;
            marketSurveys++;
            double apron=works.Bridge ? works.DeckStart+6.31 : works.Court ? works.DeckStart :
                tier==1 ? 1.44 : CityStreetRampartArt.Width(tier)*.5+1.7;
            var lane=CityWatchApproach.Measure(plan.City,plan.Layout,access.Parcels,rings,gate,apron);
            foreach(var existing in marketGates.Values)
            {
                if(!lane.Available)break;
                lane=lane.BeforeJunction(existing.Lane);
            }
            return marketGates[gate.Centre]=new MarketGate(lane,gate,site,plan.City,access);
        }

        void DrawGateVisits(CityStreetWallPlan.Portal gate,int tier)
        {
            if(!CityWatchPresentation.MarketVisits || actors==null || districtOwner!=null || Town==null || plan.Era>=4 || Town.WallsAreCeremonial ||
                martialLaw || site.Population<60 || frame.PixelsPerMetre<3.2f ||
                MarketCartsDrawn+ReturningDrawn>=6 ||
                !surveyedGates.TryGetValue(gate.Centre,out var works) || works.Water)return;
            double hour=FortificationGateController.Hour(Town.GameDay,site.Location.Longitude);
            if(hour<4.4)return;
            // Don't start a visit after the bell. Finish the road segment
            // of any traveller already present, including a refused cart.
            if((hour>10 && hour<14 || hour>=19) &&
                (!marketGates.TryGetValue(gate.Centre,out var previous) || !previous.HasVisitors))return;
            var entry=MarketAt(gate,tier,works);
            if(entry==null || !entry.Lane.Available)return;
            bool pass=(closedSides&(1<<gate.Face))==0;
            var lane=entry.Lane;
            int density=Mathf.Min(3,1+site.Population/330);
            for(int slot=0;slot<density && ReturningDrawn+MarketCartsDrawn<6;++slot)
            {
                var step=entry.Visits[slot].Advance(lane,hour,slot,pass);
                if (!step.Visible)continue;
                var station=lane.Point(step.Distance);
                if(WatchReserved(station,step.Returning?.43f:1.31f))continue;
                var at=P(station,GateDeck(station,.061f));
                if(!frame.Visible(at,step.Returning?2.4f:4.4f))continue;
                bool conflict=false;
                foreach(var item in vehicles)
                    if((item.centre-at).sqrMagnitude<34) { conflict=true; break; }
                if(conflict)continue;
                var member=entry.Trades[slot+(step.Returning?3:0)];
                var rotation=Quaternion.LookRotation(-P(lane.Facing(step.Distance)));
                var facingRoad=step.Turn==0 ? rotation :
                    rotation*Quaternion.Euler(0,Mathf.SmoothStep(0,180,(float)step.Turn),0);
                var pose=Matrix4x4.TRS(at,facingRoad,Vector3.one);
                if(step.Returning)
                {
                    if(ReturningDrawn==0)FirstHomebound=at;
                    member.Motion=step.Waiting ? TownStreetMotion.Idle : TownStreetMotion.Walk;
                    actors.Add(member,984+ReturningDrawn,pose*Matrix4x4.Rotate(Quaternion.Euler(6,0,0)),
                        streetTime*1.88f+member.PoseOffset);
                    ++ReturningDrawn;
                    continue;
                }
                if(MarketCartsDrawn==0)FirstMarketCart=at;
                if(!step.Waiting)Hear(WorldCue.Carriage,at,68,.36f);
                var front=facingRoad*Vector3.forward;
                cartBodies[MarketCartsDrawn]=(new Vector2(at.x,at.z),new Vector2(front.x,front.z));
                DrawMarketCart(pose,member,(float)(lane.Park+slot*6.39-entry.Visits[slot].WheelStation),step.Waiting,slot);
                ++MarketCartsDrawn;
                if(step.Waiting && step.Turn==0)++WaitingCarts;
            }
            // The inspector stays at the booth during the morning shift.
            // Opening a gate ends the inspection pose, not the shift.
            if(hour>10 || entry.Inspector==null || WatchReserved(entry.Booth,.4f))return;
            var position=P(entry.Booth,.061f);
            if(!frame.Visible(position,2.4f))return;
            bool checking=entry.Visits[0].Last.Waiting && entry.Visits[0].Last.Turn==0;
            var facing=Quaternion.LookRotation((P(lane.Point(lane.Park),.061f)-position).normalized);
            var inspector=entry.Inspector;
            inspector.Motion=checking ? TownStreetMotion.Work : TownStreetMotion.Idle;
            actors.Add(inspector,974+MarketChecks,Matrix4x4.TRS(position,facing,Vector3.one),
                streetTime+inspector.PoseOffset,checking ? LabourCycle.Inspect : LabourCycle.None);
            if(checking)++MarketChecks;
        }

        // Pedestrians on the shared pre-industrial streets keep the
        // shoulder that they approached on, including while the cart is
        // under the lintel. The timetable never recreates the commuter.
        int[] detourStep;
        bool CanStepAside(Vector2 from,Vector2 to)
        {
            if((from-to).sqrMagnitude<.000001f)return true;
            var a=OnLot(from);var b=OnLot(to);
            return !GateEntry(from,to,.39f) && !FixedFootBarrier(a,b) &&
                Roads?.StreetMaps?.Access(site.Key)?.Parcels?.Blocked(a,b,.235)!=true &&
                !FootpathWater(a,b);
        }

        void ShareCartLane(int index,TownCrowdResident person,Vector2 direction,ref float travel,ref bool stationary)
        {
            ref var before=ref walkers[index];
            bool continued=before.Seen!=0 && before.Seen==walkIteration-1;
            bool diverted=continued && detourStep!=null && detourStep[index]==before.Seen;
            if(MarketCartsDrawn==0 && !diverted)return;
            var scheduled=person.Position;
            var previous=continued ? before.Point : scheduled;
            var target=scheduled;
            bool wait=false;
            for(int k=0;k<MarketCartsDrawn;k++)
            {
                var cart=cartBodies[k];
                var d=target-cart.at;
                if(d.sqrMagnitude>100)continue;
                float along=Vector2.Dot(d,cart.front);
                if(along< -5.2f || along>8.9f)continue;
                var side=new Vector2(cart.front.y,-cart.front.x);
                float lateral=Vector2.Dot(d,side);
                float last=Vector2.Dot(previous-cart.at,side);
                float sign=Mathf.Abs(last)>.025f ? Mathf.Sign(last) :
                    Mathf.Abs(lateral)>.025f ? Mathf.Sign(lateral) : Mathf.Sign(Vector2.Dot(direction,cart.front));
                // Start making room before the horse reaches the crossing,
                // and fall back in behind the last axle, not between carts.
                float taper=Mathf.Min(Mathf.InverseLerp(-5.2f,-2.32f,along),
                    Mathf.InverseLerp(8.9f,3.24f,along));
                float room=1.42f*Mathf.SmoothStep(0,1,taper);
                if(Mathf.Abs(lateral)>2.2f || lateral*sign>=room)continue;
                // A shallow diagonal can reach the second axle even when
                // it initially follows the road. Retain the crossing side
                // until the last vehicle has passed the walker.
                float crossing=-Vector2.Dot(direction,side)*sign;
                if(continued && !stationary && (crossing>.08f || crossing>0 && lateral*sign<-.025f) &&
                    Mathf.Abs(last)<=room+.18f &&
                    !GateEntry(previous,previous,.39f,true))
                    wait=true;
                target+=side*(room*sign-lateral);
            }
            if(!diverted && target==scheduled)return;
            if(continued)
                target=Vector2.MoveTowards(previous,target,streetDelta*3.2f);
            if(!CanStepAside(previous,target))
            {
                if(!diverted)return;
                target=previous;
                wait=true;
            }
            if(wait)
            {
                person.TrafficWait=streetTime-before.Clock;
                travel=before.Travel;
                stationary=true;
                person.Motion=TownStreetMotion.Idle;
            }
            if(target==scheduled)
            {
                if(diverted && (streetDelta==0 || stationary && previous==scheduled))detourStep[index]=walkIteration;
                return;
            }
            person.Position=target;
            detourStep??=new int[walkers.Length];
            detourStep[index]=walkIteration;
            TrafficYields++;
        }

        void DrawMarketCart(Matrix4x4 basis,TownCrowdResident driver,float metres,bool waiting,int slot)
        {
            void Part(FreightPart kind,Vector3 at,Quaternion pivot) =>
                Enqueue(TownArchitecture.Carrier(kind),basis*Matrix4x4.TRS(at,pivot,Vector3.one));
            Part(FreightPart.Cart,Vector3.zero,Quaternion.identity);
            var spin=Quaternion.AngleAxis(metres/.571f*Mathf.Rad2Deg,Vector3.right)*Quaternion.Euler(0,0,90);
            for(int side=-1;side<=1;side+=2)
                Part(FreightPart.CartWheel,new Vector3(side*.872f,.571f,-.83f),spin);
            float gait=metres*2.56f;
            float breath=Mathf.Sin(streetTime*2.3f+driver.PoseOffset);
            float lift=waiting ? .011f*breath : .033f*Mathf.Abs(Mathf.Sin(gait*2));
            Part(FreightPart.DraftHorse,new Vector3(0,lift,1.5f),Quaternion.identity);
            Part(FreightPart.Tail,new Vector3(0,1.344f+lift,.646f),Quaternion.Euler(9+6*breath,0,12*Mathf.Sin(gait+streetTime)));
            for(int flank=-1;flank<=1;flank+=2)
            for(int sign=-1;sign<=1;sign+=2)
            {
                float t=gait+(flank<0?Mathf.PI:0)+(sign<0?Mathf.PI*.5f:0);
                float kick=waiting?0:Mathf.Sin(t);
                Part(sign>0?FreightPart.NearLeg:FreightPart.FarLeg,
                    new Vector3(.21f*flank,.961f+(waiting?0:.041f*Mathf.Max(0,Mathf.Cos(t))),1.5f+sign*.516f),
                    Quaternion.Euler(22*kick,0,0));
                var load=slot==1?FreightPart.Fruit:slot==2?FreightPart.Leather:FreightPart.Grain;
                Part(load,new Vector3(.316f*flank,.813f,-.85f+.486f*sign),Quaternion.identity);
            }
            driver.Motion=TownStreetMotion.Idle;
            actors.Add(driver,964+MarketCartsDrawn,basis*Matrix4x4.Translate(new Vector3(0,.776f,.41f)),streetTime);
        }
    }
}
