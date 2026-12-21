using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Reserve room on long thoroughfares without emptying a short market
        // lane. Round-robin within each weight keeps the first (night) shift
        // spread out too. Runs only when the census or the A* window changes.
        readonly int[] streetSlots = new int[TownCrowdPopulation.Capacity];
        readonly int[] streetRank = new int[TownCrowdPopulation.Capacity];
        readonly int[] walkingSlots = new int[CityStreetPaths.MaxRoutes];
        readonly float[] cadence = new float[CityStreetPaths.MaxRoutes];
        readonly int[] reservations = new int[CityStreetPaths.MaxRoutes];

        void AllocateWalks(int count)
        {
            int n=routes.Routes.Count;
            routes.WalkingCapacity(cadence);
            for (int i=0;i<n;i++)
            {
                walkingSlots[i]=0;
                var path=routes.Routes[i];
                float weight=path.HasPassingRoom ? Mathf.Clamp(cadence[i],5f,137f)
                                                 : Mathf.Clamp(path.Length,46f,137f);
                cadence[i]=1f/weight;
            }
            // A new street can lower a route's quota. Seat its visible
            // walkers first. On a household-only revision keep every seat,
            // including those above quota on the last street survey.
            // The first census has no claims and keeps the original order.
            Array.Clear(reservations,0,n);
            int existing=Math.Min(residents.Count,count);
            for(int slot=0;slot<count;slot++)
            {
                streetRank[slot]=-1;
                if(slot>=existing)continue;
                var old=residents[slot];
                if(continuingWalks.Count!=0 && (!old.Drawn || old.AtWork!=null || old.AtCourt))continue;
                int route=routes.Routes.IndexOf(old.Route);
                if(route<0)continue;
                streetSlots[slot]=route;
                streetRank[slot]=walkingSlots[route]++;
                reservations[route]++;
            }
            for (int slot=0;slot<count;slot++)
            {
                if(streetRank[slot]>=0)continue;
                float best=float.MaxValue;
                int next=0;
                for (int i=0;i<n;i++)
                {
                    float score=(walkingSlots[i]+.5f)*cadence[i];
                    if (score>=best) continue;
                    next=i;
                    best=score;
                }
                streetSlots[slot]=next;
                if(existing==0)streetRank[slot]=walkingSlots[next];
                walkingSlots[next]++;
            }
            if (residents.Count==0)return;

            // Keep the weights and capacities above, but claim each surviving
            // walk for its own households before handing vacant slots to new
            // itineraries. A route gaining one passenger must not shift every
            // subsequent resident to the next street.
            for(int slot=0;slot<existing;slot++)
            {
                if(streetRank[slot]>=0)continue;
                int original=routes.Routes.IndexOf(residents[slot].Route);
                if(original<0 || reservations[original]>=walkingSlots[original])continue;
                streetSlots[slot]=original;
                streetRank[slot]=reservations[original]++;
            }
            for(int slot=0;slot<count;slot++)
            {
                if(streetRank[slot]>=0)continue;
                int next=streetSlots[slot];
                if(reservations[next]>=walkingSlots[next])
                {
                    float best=float.MaxValue;
                    for(int i=0;i<n;i++)
                    {
                        if(reservations[i]>=walkingSlots[i])continue;
                        float score=(reservations[i]+.5f)*cadence[i];
                        if(score>=best)continue;
                        next=i;
                        best=score;
                    }
                }
                streetSlots[slot]=next;
                streetRank[slot]=reservations[next]++;
            }
        }

        // A* checks the shared street's centre line. At a skew gate a
        // perfectly legal centre line can still put the outer lane through
        // the jamb. Index only the solid spans when this survey opens.
        Dictionary<(int x,int y),List<(CityPoint a,CityPoint b,float half)>> streetWalls;
        static int WallCell(double coordinate)=>(int)Math.Floor(coordinate/16);

        void IndexStreetWalls()
        {
            streetWalls?.Clear();
            adjacentDoors.Clear();
            if(plan.Era>=4 || rings.Count==0 && trunkSources.Count==0)return;
            streetWalls??=new();
            void Add(CityPoint a,CityPoint b,float half)
            {
                // Four metres of pre-industrial lane offset, the wall
                // thickness and room to ease back to the road centre.
                const double pad=10;
                int l=WallCell(Math.Min(a.X,b.X)-pad),r=WallCell(Math.Max(a.X,b.X)+pad);
                int s=WallCell(Math.Min(a.Y,b.Y)-pad),n=WallCell(Math.Max(a.Y,b.Y)+pad);
                for(int y=s;y<=n;y++)
                for(int x=l;x<=r;x++)
                {
                    if(!streetWalls.TryGetValue((x,y),out var edges))streetWalls.Add((x,y),edges=new());
                    edges.Add((a,b,half));
                }
            }
            foreach(var ring in rings)
            {
                if(Fallen(ring))continue;
                var damage=Damage(ring);
                float half=CityStreetRampartArt.Width(Tier(ring))*.5f;
                foreach(var span in ring.Spans)
                    if(span.Gate<0 && ring.SpanStage(span,damage)<3)Add(span.A,span.B,half);
            }
            foreach(var source in trunkSources)
            {
                if(!source.open)continue;
                var peer=source.peer;
                CityStreetJoin.Transform chart;
                CityPoint at;
                if(source.join!=null)
                {
                    chart=source.join.Into(site.Key);
                    var spine=source.join.Path(peer.site.Key);
                    at=source.join.A==peer.site.Key?spine[0]:spine[spine.Length-1];
                }
                else
                {
                    // A common gate has no intercity road. Its matching end
                    // points give a well-conditioned chart even for a zero
                    // length crossing. Include the partner's walls as usual.
                    var here=TwinThreshold(peer.site.Key);
                    var there=peer.TwinThreshold(site.Key);
                    if(here==null || there==null)continue;
                    chart=new CityStreetJoin.Transform(there.Centre,there.Approach,here.Centre,here.Centre+here.Across*12);
                    at=there.Centre;
                }
                ShareDoors(peer,chart,at);
                foreach(var ring in peer.rings)
                {
                    if(peer.Fallen(ring))continue;
                    var damage=peer.Damage(ring);
                    float half=CityStreetRampartArt.Width(peer.Tier(ring))*.5f*(float)chart.Scale;
                    foreach(var span in ring.Spans)
                        if(span.Gate<0 && CityPoint.Distance(span.Centre,at)<62 && ring.SpanStage(span,damage)<3)
                            Add(chart.Apply(span.A),chart.Apply(span.B),half);
                }
            }
        }

        // A join at the end of a wall may be inside a walker's footprint
        // without mathematically crossing the span. SealedByWall already
        // rejects intersections. The closest pair then contains an endpoint.
        bool TouchesStreetWall(CityPoint a,CityPoint b)
        {
            if(streetWalls==null || streetWalls.Count==0)return false;
            int l=WallCell(Math.Min(a.X,b.X)),r=WallCell(Math.Max(a.X,b.X));
            int s=WallCell(Math.Min(a.Y,b.Y)),n=WallCell(Math.Max(a.Y,b.Y));
            for(int y=s;y<=n;y++)
            for(int x=l;x<=r;x++)
            {
                if(!streetWalls.TryGetValue((x,y),out var edges))continue;
                foreach(var e in edges)
                {
                    double space=e.half+.24;
                    if(CityGeometry.SegmentDistance(e.a,a,b,out _)<space ||
                       CityGeometry.SegmentDistance(e.b,a,b,out _)<space ||
                       CityGeometry.SegmentDistance(a,e.a,e.b,out _)<space ||
                       CityGeometry.SegmentDistance(b,e.a,e.b,out _)<space)return true;
                }
            }
            return false;
        }

        static bool MissingDeck(ICityTerrain ground,CityPoint p,CityViewResult map,TownSettlement town) =>
            ground.IsWater(p.X,p.Y) && map.Layout.BridgeHeight(p)<=0 &&
            town.SurveyTerrain(new Vector2((float)p.X,(float)p.Y),true) is UrbanTerrainKind.River or UrbanTerrainKind.SeaWater;

        // Test the actual pavement, which can follow a bank several metres
        // from the road surveyed for the bridge. Consult the full shoreline
        // only for submerged points in the cached town terrain.
#if UNITY_EDITOR
        internal int PavementTests;
#endif
        bool BlockedFootpath(CityPoint a,CityPoint b) => FootpathBarrier(a,b) || FootpathWater(a,b);
        bool FootpathBarrier(CityPoint a,CityPoint b) => SealedByWall(a,b) || TouchesStreetWall(a,b);

        // The deck is only accessible at its abutments. A bank walk cut by a
        // skew bridge used to enter from the side and jump onto the railing.
        // Clip to the span first, so a normal turn on dry land stays legal.
        static bool EntersDeckSide(in CityBridge span,CityPoint a,CityPoint b)
        {
            var p=a-span.Start;
            var q=b-span.Start;
            double t=CityPoint.Dot(p,span.Axis),u=CityPoint.Dot(q,span.Axis);
            if(t>u){(t,u)=(u,t);(p,q)=(q,p);}
            if(u<=.001 || t>=span.Length-.001)return false;
            double first=CityPoint.Dot(p,span.Axis.Perp),last=CityPoint.Dot(q,span.Axis.Perp);
            double slope=last-first;
            if(u>span.Length)last-=slope*((u-span.Length)/(u-t));
            if(t<0)first-=slope*(t/(u-t));
            // The rail centre is 16 cm inside the mesh. Bridge height also
            // reaches 30 cm beyond it, and walkers have two passing lanes.
            double inner=span.Half-.16,outer=span.Half+.30+TownCrowdRoute.LaneWidth+.002;
            double lo=Math.Min(first,last),hi=Math.Max(first,last);
            return lo<outer && hi>-outer && (hi>inner || lo< -inner);
        }

        bool FootpathWater(CityPoint a,CityPoint b)=>FootpathWater(a,b,plan,Town);

        bool FootpathWater(CityPoint a,CityPoint b,CityViewResult map,TownSettlement town)
        {
#if UNITY_EDITOR
            PavementTests++;
#endif
            foreach(var span in map.Layout.Bridges)
                if(!span.Flyover && EntersDeckSide(in span,a,b))return true;
            var ground=map.City.Site.Terrain;
            if(ground==null || ground is CityViewTerrain grid && grid.DryPavement(a,b,TownCrowdRoute.LaneWidth))return false;
            var side=(b-a).Normalized.Perp*TownCrowdRoute.LaneWidth;
            int steps=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/.95));
            for(int i=0;i<=steps;i++)
            {
                var p=CityPoint.Lerp(a,b,(double)i/steps);
                if(MissingDeck(ground,p,map,town) || MissingDeck(ground,p-side,map,town) ||
                    MissingDeck(ground,p+side,map,town))return true;
            }
            return false;
        }

        void KeepInsideStreet(TownCrowdResident r,Vector2 axis)
        {
            if(streetWalls==null || !streetWalls.TryGetValue((WallCell(axis.x),WallCell(axis.y)),out var edges))return;
            var centre=new CityPoint(axis.x,axis.y);
            float room=float.MaxValue;
            foreach(var edge in edges)
                room=Mathf.Min(room,(float)CityGeometry.SegmentDistance(centre,edge.a,edge.b,out _)-edge.half);
            // The distance field also tapers the offset on the way out of
            // a gate. It does not change the walker clock or reverse a turn.
            var offset=r.Position-axis;
            float limit=Mathf.Max(0,(room-.24f)*.72f);
            if(offset.sqrMagnitude>limit*limit)r.Position=axis+offset.normalized*limit;
        }

        // A fixed hash of neighbouring metres, also used by approaching buses.
        // No colliders, physics objects, per-frame lists or per-person paths.
        struct Pedestrian
        {
            internal Vector2 Point, Direction, Stop;
            internal int Next;
            internal float Travel, StopDistanceSq, Waited, Clock;
            internal int Seen;
            internal bool CanQueue, Walking, InView, Crossing, Held, Door, Returning, MakeRoom;
        }
        readonly int[] sidewalkBins=new int[1024];
        readonly Pedestrian[] walkers=new Pedestrian[TownCrowdPopulation.Capacity];
        static int Bin(float d)=>Mathf.FloorToInt(d*.5f);
        static int HashBin(int x,int y)=>unchecked((x*73856093 ^ y*19349663)&1023);
        // A bounded list of walkers reaching a stripe in their next second.
        readonly (Vector2 a,Vector2 b,int slot)[] zebraSteps = new (Vector2,Vector2,int)[TownCrowdPopulation.Capacity];
        int zebraCount,walkIteration;
        void ClearWalkers()
        {
            walkIteration++;
            zebraCount=0;
            Array.Clear(sidewalkBins,0,sidewalkBins.Length);
        }

        bool OccupiedOnArrival(Vector2 p)
        {
            const float space=.48f;
            for(int y=Bin(p.y-space);y<=Bin(p.y+space);y++)
            for(int x=Bin(p.x-space);x<=Bin(p.x+space);x++)
            for(int j=sidewalkBins[HashBin(x,y)]-1;j>=0;j=walkers[j].Next-1)
                if((walkers[j].Point-p).sqrMagnitude<space*space)return true;
            return false;
        }

        // The turn can already be on the departure side of the pavement
        // before the first work pose. A normal straight arrival is handled
        // by ApproachCorner, which preserves the lane when moving it back.
        bool DelayOccupiedDoor(TownCrowdResident r,float clock,float lane,bool returning,bool rest) =>
            (rest || (returning ? lane>-.99f : lane<.99f)) && r.Route.ModernSidewalk &&
            r.Route.HasPassingRoom && r.Companion==null && OccupiedOnArrival(r.Position) &&
            r.DelayFirstArrival(clock);

        void ApproachCorner(TownCrowdResident r,float previous,ref float travel,float lane,bool returning,
            ref Vector2 facing,ref Vector2 across,ref bool stationary,bool makeRoom=false)
        {
            if((!stationary || previous==0) && StreetSignals!=null && r.SignalApproach(travel,returning,out float edge) &&
                r.Route.CrossingAhead(edge,edge+(returning?-3.6f:3.6f),lane,out var a,out var b) &&
                (returning ? SignalStopsWalker(b,a) : SignalStopsWalker(a,b)) &&
                r.WaitForSignal(previous,ref travel,returning,streetDelta,edge,makeRoom))
            {
                r.Route.SampleLocal(travel,lane,out r.Position,out facing,out across);
                stationary=r.Motion!=TownStreetMotion.Walk;
                TrafficYields++;
            }
            // Different walk sheets can first publish a commuter on the very
            // same step. On that first sample only, try earlier phases of the
            // same walk. Do not move an existing walker or cross a road.
            if(previous!=0 || !r.Route.HasPassingRoom ||
               (returning ? lane>-.99f : lane<.99f) || !OccupiedOnArrival(r.Position))return;
            const float step=.76f;
            float from=travel;
            for(int k=0;k<4;k++)
            {
                float before=from+(returning?step:-step);
                if(Mathf.Abs(r.NextStride(from,!returning)-from)<step)return;
                if(r.Route.CrossingAhead(from,before,lane,out _,out _))
                {
                    float origin=r.Route.PavementStop(from,returning);
                    if(origin==from || r.Route.PavementStop(before,returning)!=origin)return;
                }
                r.Route.SampleLocal(before,lane,out var p,out var dir,out var side);
                from=before;
                if(OccupiedOnArrival(p))continue;
                r.TrafficWait+=Mathf.Abs(travel-before)/r.Stride;
                travel=before;
                r.Position=p;
                facing=dir;across=side;
                return;
            }
        }

        // In the last metre into a shop let the turning visitor finish
        // before an approaching passer-by enters the doorway.
        static bool TakingDoor(in Pedestrian turn,in Pedestrian pass) =>
            turn.Door && turn.StopDistanceSq<1 && pass.CanQueue && !pass.Crossing && pass.StopDistanceSq<0 &&
            Vector2.Dot(turn.Direction,pass.Direction)<-.7f && Vector2.Dot(pass.Point-turn.Stop,turn.Direction)>.01f;

        // Pedestrians coming off a stripe have priority at its shared tip.
        // Ties at a common stop use the census index, independent of bin order.
        static bool StopOccupied(in Pedestrian me,in Pedestrian other,bool otherFirst,bool turningAcross)
        {
            if(me.StopDistanceSq<0 || !me.Door && me.StopDistanceSq>=1.18f*1.18f)return false;
            float distance=(me.Stop-other.Point).sqrMagnitude;
            if(!me.Door && other.Crossing && distance<1)return true;
            if(distance<.44f*.44f && !turningAcross && (!other.Walking && (me.Door || !other.CanQueue) ||
                me.Door && Vector2.Dot(me.Direction,other.Direction)<.1f))return true;
            float radius=me.Door ? .44f : .38f;
            return other.StopDistanceSq>=0 && (me.Stop-other.Stop).sqrMagnitude<radius*radius &&
                (other.StopDistanceSq<me.StopDistanceSq-.0001f ||
                 other.StopDistanceSq<=me.StopDistanceSq+.0001f && otherFirst);
        }

        void RememberWalker(int i,TownCrowdResident r,Vector2 dir,float travel,bool crossing,bool rest,bool returning,float lane)
        {
            int bin=HashBin(Bin(r.Position.x),Bin(r.Position.y));
            walkers[i]=new Pedestrian
            {
                Point=r.Position, Direction=dir, Travel=travel, Next=sidewalkBins[bin], Crossing=crossing,
                Clock=streetTime-r.TrafficWait, Seen=walkIteration,
                CanQueue=!rest && r.Companion==null, Returning=returning,
                Walking=r.Motion==TownStreetMotion.Walk,
                Waited=r.Motion==TownStreetMotion.Walk ? 0 : walkers[i].Waited+streetDelta
            };
            sidewalkBins[bin]=i+1;
            ref var person=ref walkers[i];
            person.StopDistanceSq=-1;
            bool vehicles=person.Walking && (Riders.Count>0 || HasSurfaceTram);
            bool reserve=person.CanQueue && !crossing && r.Route.ModernSidewalk;
            if(!vehicles && !reserve)return;
            if(r.Route.CrossingAhead(travel,r.NextStride(travel,returning),lane,out var a,out var b,toFarKerb:vehicles))
            {
                if(returning)(a,b)=(b,a);
                if(vehicles)zebraSteps[zebraCount++]=(a,b,i);
                // The first few centimetres of a ramp are still at sidewalk
                // height. A walker already on the stripe must finish crossing.
                if(!reserve)return;
                if(r.Route.PavementStop(travel,returning)!=travel){person.Crossing=true;return;}
                person.Stop=a;
            }
            else
            {
                if(!reserve)return;
                // Let both feet clear the far kerb before joining a queue.
                // This extends pedestrian clearance only. Cars keep the exact
                // stripe and shoulder checks above, including on a reverse walk.
                float trailing=travel+(returning?.58f:-.58f);
                if(r.Route.PavementStop(trailing,returning)!=trailing){person.Crossing=true;return;}
                if(!r.ApproachingDoor(travel,returning,out person.Stop))return;
                person.Door=true;
            }
            person.StopDistanceSq=(person.Stop-r.Position).sqrMagnitude;
        }

        // Keep pace within the same stream, leaving scripted meetings alone.
        // On a zebra separate close pairs without stopping either walker.
        void QueueOnStreet()
        {
            if (streetDelta<=0) return;
            for (int bin=0;bin<sidewalkBins.Length;bin++)
            for (int i=sidewalkBins[bin]-1;i>=0;i=walkers[i].Next-1)
            {
                ref var me=ref walkers[i];
                if (!me.CanQueue) continue;
                int x=Bin(me.Point.x),y=Bin(me.Point.y);
                float stride=residents[i].Stride;
                // Keep one long frame of reaction space when a running
                // pedestrian catches a queue that's just come to rest.
                float margin=.16f*stride;
                float headway=1.48f+margin;
                float gap=headway;
                bool stopped=false,pressed=false,separate=false,behind=false;
                for (int v=y-1;v<=y+1;v++)
                for (int u=x-1;u<=x+1;u++)
                for (int j=sidewalkBins[HashBin(u,v)]-1;j>=0;j=walkers[j].Next-1)
                {
                    if (j==i) continue;
                    ref var other=ref walkers[j];
                    var d=other.Point-me.Point;
                    if(d.sqrMagnitude>headway*headway)continue;
                    // Two streams can come to rest shoulder-to-shoulder
                    // after a turn. Leave the earlier queue intact, but
                    // allow a step which increases the actual separation.
                    // Progress still follows A* and the kerb signal.
                    if(!me.Crossing && !me.Door && !other.Crossing && other.CanQueue &&
                       !other.Walking && d.sqrMagnitude<.46f*.46f &&
                       Vector2.Dot(me.Direction,d)<=0)
                    {
                        separate=true;
                        // Someone leaving a short crossing can reach the
                        // rear of this same line before their feet are clear.
                        behind|=!other.Door && me.Returning==other.Returning &&
                            residents[i].Route==residents[j].Route &&
                            Vector2.Dot(me.Direction,other.Direction)>.73f;
                    }
                    if(TakingDoor(in me,in other))continue;
                    if(TakingDoor(in other,in me))
                    {
                        // A push from behind may use only the space left
                        // after the arriving shopper has completed the turn.
                        gap=Mathf.Min(gap,Mathf.Sqrt(Mathf.Min(d.sqrMagnitude,(me.Point-other.Stop).sqrMagnitude)));
                        stopped=true;
                        continue;
                    }
                    // A person waiting to turn into a shop is yielding to
                    // this stream. Making the stream yield back can stop the
                    // entire block. A common destination still has one owner.
                    float alignment=Vector2.Dot(me.Direction,other.Direction);
                    bool turningAcross=other.Door && alignment<.1f &&
                        (me.Door || (other.Stop-me.Point).sqrMagnitude<.44f*.44f);
                    if(StopOccupied(in me,in other,j<i,turningAcross))
                    {
                        // Keep the real spare space available for a short
                        // courtesy step when pressed from behind.
                        float remaining=Mathf.Sqrt(Mathf.Min(me.StopDistanceSq,d.sqrMagnitude));
                        gap=Mathf.Min(gap,Mathf.Min(1,remaining));
                        stopped=true;
                        continue;
                    }
                    // At a sharp bend the front person has already turned.
                    // On a shared itinerary follow its arclength through the
                    // turn, even when the two current headings are orthogonal.
                    bool followBend=alignment<.99f && other.CanQueue && me.Returning==other.Returning &&
                        residents[i].Route==residents[j].Route && residents[i].Route.HasPassingRoom &&
                        Mathf.Abs(other.Travel-me.Travel)<2*headway;
                    float lateral=d.x*me.Direction.y-d.y*me.Direction.x;
                    // Several routes converge on the same signal. While the
                    // head of that queue waits, reserve shoulder room across
                    // adjacent tracks too. Keep the opposite stream moving.
                    bool waitingLine=!me.Crossing && !other.Walking && other.CanQueue &&
                        !other.Crossing && alignment>.73f && !other.Door;
                    if(!followBend && Mathf.Abs(lateral)>=(waitingLine?.78f:.385f))continue;
                    if(!followBend && !other.Walking && !turningAcross && (!other.CanQueue || other.Waited>me.Waited ||
                       other.Waited==me.Waited && j<i))
                    {
                        // At a bend the earlier queue may face across this one.
                        // Give its actual footprint priority regardless of heading.
                        float door=Vector2.Dot(d,me.Direction);
                        if(door<=.01f && d.sqrMagnitude<.55f*.55f)pressed=true;
                        if(!me.Crossing && d.sqrMagnitude>=.38f*.38f && door>.01f && door<.92f+margin && door<gap)
                        {
                            gap=door;
                            stopped=true;
                        }
                        if(!other.CanQueue)continue;
                    }
                    if(!followBend && alignment<.73f)continue;
                    // Project onto the same axis for both walkers. Otherwise
                    // two approaches to one pavement can each see a leader.
                    float ahead=followBend ? (me.Returning ? me.Travel-other.Travel : other.Travel-me.Travel)
                                           : Vector2.Dot(d,me.Direction+other.Direction)*.5f;
                    if(followBend && ahead>.01f)ahead=Mathf.Min(ahead,d.magnitude);
                    // Dry routes can join one line at a bend. During a
                    // brief stop a 0.16 m/s crawl can overtake its leader.
                    // Keep the measured order and use the census slot for
                    // ties, including the first frame of a shared position.
                    bool merged=d.sqrMagnitude<.38f*.38f && alignment>.985f &&
                        Mathf.Abs(lateral)<.23f && Mathf.Abs(d.x*other.Direction.y-d.y*other.Direction.x)<.23f &&
                        !me.Crossing && !other.Crossing && other.CanQueue &&
                        me.StopDistanceSq<0 && other.StopDistanceSq<0 &&
                        residents[i].Route!=residents[j].Route &&
                        residents[i].Route.ModernSidewalk && residents[j].Route.ModernSidewalk;
                    float tie=merged?.0001f:.01f;
                    if(ahead<-tie || ahead<=tie && i<j)
                    {
                        separate|=merged && !other.Walking;
                        // Pass pressure along the line before the last person
                        // is squeezed back onto a crossing.
                        pressed|=d.sqrMagnitude<.76f*.76f;
                        continue;
                    }
                    if(ahead<gap)
                    {
                        gap=Mathf.Max(0,ahead);
                        stopped=!other.Walking || merged;
                    }
                }
                me.MakeRoom=behind && gap>.76f;
                if (gap<headway)
                {
                    // In a close queue use a walking pace in metres/second.
                    // A fraction of a child's running speed would close the
                    // space just opened by the walker at the front.
                    float delay=Mathf.Clamp01((headway-gap)*1.75f)*Mathf.Max(0,1-.16f/stride);
                    // The outside queue is waiting for the door to close
                    // and reopen. Like a walker on a zebra, anyone already
                    // in the passage must be able to finish their walk.
                    if (me.Crossing || GateEntry(me.Point,me.Point,.39f,true))
                    {
                        float pace=Mathf.Lerp(.54f,.72f,Mathf.InverseLerp(.25f,.50f,gap));
                        delay=Mathf.Min(delay,Mathf.Max(0,1-pace/stride));
                    }
                    // A kerb queue must come to rest instead of creeping into
                    // the front person. Never propagate that pause into a zebra.
                    else if(gap<1.18f+margin)
                    {
                        // If a doorway opens directly into a queue, the front
                        // occupant can take a short step into their spare room.
                        // Never teleport, push backward or cross a red signal.
                        float reserve=separate?.43f:stopped && !me.Door?.91f:.58f;
                        if((pressed || separate) && gap>reserve+.06f)
                        {
                            float pace=Mathf.Min(.70f,(gap-reserve)/streetDelta);
                            delay=Mathf.Min(delay,Mathf.Max(0,1-pace/stride));
                        }
                        else if(stopped){me.Held=true;delay=1f;}
                    }
                    residents[i].TrafficWait+=streetDelta*delay;
                }
            }
        }

        // Separating axes of the rectangle and the short walk segment.
        static bool AcrossVehicle(Vector2 a,Vector2 b,Vector2 at,Vector2 dir,float back,float front,float half)
        {
            a-=at;
            b-=at;
            float x0=Vector2.Dot(a,dir),x1=Vector2.Dot(b,dir);
            if(Mathf.Max(x0,x1)<=-back || Mathf.Min(x0,x1)>=front)return false;
            float y0=a.x*dir.y-a.y*dir.x,y1=b.x*dir.y-b.y*dir.x;
            if(Mathf.Min(y0,y1)>=half || Mathf.Max(y0,y1)<=-half)return false;
            float dx=x1-x0,dy=y1-y0;
            return Mathf.Abs((x0-(front-back)*.5f)*dy-y0*dx)<=
                (front+back)*.5f*Mathf.Abs(dy)+half*Mathf.Abs(dx);
        }

        bool PedestrianAhead(Vector2 at,Vector2 dir,float halfLength,float bodyHalfWidth)
        {
            // CityStreetPaving draws its stop bar 2.30 m before the centre
            // of a stripe. The walking lane can be offset towards either side.
            float stop=halfLength+2.30f+TownCrowdRoute.LaneWidth;
            float halfWidth=bodyHalfWidth+.38f;
            for(int i=0;i<zebraCount;i++)
            {
                var (a,target,slot)=zebraSteps[i];
                if (!walkers[slot].InView) continue;
                // The opposite kerb may be more than 10 metres away. Cull
                // the whole remaining segment, not just the first foot.
                float reach=stop+halfWidth;
                if(Mathf.Min(a.x,target.x)>at.x+reach || Mathf.Max(a.x,target.x)<at.x-reach ||
                   Mathf.Min(a.y,target.y)>at.y+reach || Mathf.Max(a.y,target.y)<at.y-reach)continue;
                var offset=a-at;
                var travel=target-a;
                float side=offset.x*dir.y-offset.y*dir.x;
                // Once clear of the body and moving away, release just
                // the stop bar. The current foot still gets the ordinary buffer.
                if(Mathf.Abs(side)>=bodyHalfWidth+.20f && side*(travel.x*dir.y-travel.y*dir.x)>0)continue;
                if(AcrossVehicle(a,target,at,dir,0,stop,halfWidth))return true;
            }
            // Outside a reserved stripe keep the ordinary pedestrian buffer.
            float front=halfLength+1.15f;
            float x=dir.x*front,y=dir.y*front,dx=Mathf.Abs(dir.y)*halfWidth,dy=Mathf.Abs(dir.x)*halfWidth;
            int l=Bin(at.x+Mathf.Min(0,x)-dx),r=Bin(at.x+Mathf.Max(0,x)+dx);
            int b=Bin(at.y+Mathf.Min(0,y)-dy),t=Bin(at.y+Mathf.Max(0,y)+dy);
            for (int j=b;j<=t;j++)
            for (int i=l;i<=r;i++)
            for (int k=sidewalkBins[HashBin(i,j)]-1;k>=0;k=walkers[k].Next-1)
            {
                ref var person=ref walkers[k];
                if (!person.Walking || !person.InView) continue;
                var delta=person.Point-at;
                float d=Vector2.Dot(delta,dir);
                if (d>0 && d<front && Mathf.Abs(delta.x*dir.y-delta.y*dir.x)<halfWidth) return true;
            }
            return false;
        }
    }
}
