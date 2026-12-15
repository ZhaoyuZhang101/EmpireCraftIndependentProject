using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Pathfinding;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int TravellersDrawn { get; private set; }

        // The first and last blocks share the active walk graph with local
        // residents. Retain a compact approved walk across zoom changes.
        internal void ApproachWalk(TownRoadNetwork network,TownRoadNetwork.HouseholdView view,bool departing,float progress,
            ref CityStreetPaths.JourneyWalk leg)
        {
            if(Town==null || Town.UnderSiegeBlockade || routes==null || !routes.Ready || plan.Era<4)return;
            var map=network.StreetMaps?.Access(site.Key);
            if(map==null || map.Pioneer)return;
            if(leg!=null && leg.SiteCurrent(site,map,routes))return;
            // Do not schedule route searches for offscreen households just
            // because their origin or destination is the selected city.
            var at=site.LocalMetres(network.JourneyLine(view,progress,out _));
            if(!frame.Visible(new Vector3(at.x,0,at.y),32) ||
                (at-new Vector2(frame.Centre.x,frame.Centre.z)).sqrMagnitude>520*520)return;
            var previous=leg;
            leg=new CityStreetPaths.JourneyWalk(site,map,routes);
            if(previous?.Map==map && TownDemoView.SameGround(site,previous.Town))leg.First=previous.First;
            RequestWalk(network,view,departing,leg);
        }

        void RequestWalk(TownRoadNetwork network,TownRoadNetwork.HouseholdView view,bool departing,
            CityStreetPaths.JourneyWalk leg)
        {
            var start=site.LocalMetres(network.JourneyLine(view,departing?0:1,out _));
            var link=view.Highway;
            float limit=.5f;
            if(link!=null)
            {
                var drive=link.A.Key==site.Key?link.DriveA:link.DriveB;
                double length=drive is { Length:>0 }?drive[drive.Length-1].End:0;
                limit=(float)Math.Min(.5,(length+.2*link.Road.TotalLength)/link.TripLength);
            }
            Vector2 At(float fraction)=>site.LocalMetres(network.JourneyLine(view,departing?fraction:1-fraction,out _));
            // Keep a long intercity trip inside the existing local A* window.
            float span=(At(limit)-start).magnitude;
            if(span>420)limit*=420/span;
            routes.PlanJourney(leg,start,limit,At,Town,SealedByWall,crossings);
        }

        // Arrivals are in transit and do not occupy the host town's census.
        // Render the original recorded guide in the same depth and shadow pass.
        internal bool DrawTraveller(Person person,ref TownCrowdResident model,PlanetLocation location,
            float heading,float height,bool advancing,bool tracked,out Vector2 pixel)
        {
            pixel=default;
            if(Town==null || person==null || !person.Alive || !Visible)return false;
            var offset=site.LocalMetres(location);
            var here=new CityPoint(offset.x,offset.y);
            var feet=new Vector3(offset.x,(float)plan.Layout.BridgeHeight(here)+height,offset.y);
            if(!frame.Visible(feet,1.9f) || Roads.StreetMaps?.Access(site.Key)?.Parcels.Blocked(here,here,.24)==true)return false;
            if(actors==null)
            {
                actors=new HanTownVillager.StreetArt(site.Family??family,loadingOutfits) { GearQueue=Enqueue };
                loadingOutfits=null;
                actors.BeginStreets(frame.PixelsPerMetre,plan.Era>=4);
            }
            if(TravellersDrawn>=actors.Limit)return false;
            if(model==null || model.Record!=person)model=new TownCrowdResident(site,person);
            model.Position=offset;
            model.Motion=advancing?TownStreetMotion.Walk:TownStreetMotion.Idle;
            model.Feet=feet;
            model.Head=feet+Vector3.up*1.68f;
            model.Drawn=true;
            pixel=frame.Screen(model.Feet);
            var rotation=Quaternion.Euler(0,heading,0);
            int slot=TownCrowdPopulation.Capacity+TownSettlement.MaxCrew+TravellersDrawn;
            actors.Add(model,slot,Matrix4x4.TRS(feet,rotation,Vector3.one),streetTime,rain:StreetRainAmount,era:plan.Era);
            TravellersDrawn++;
            if(tracked)
            {
                following=true;
                focusVehicle=feet+Vector3.up*1.1f;
            }
            return true;
        }

        internal bool HitTraveller(TownCrowdResident model,Vector2 pixel,ref float best)
        {
            if(!Visible || model==null || !model.Drawn || !frame.Viewport.Contains(pixel))return false;
            var feet=frame.Screen(model.Feet);
            var delta=frame.Screen(model.Head)-feet;
            var to=pixel-feet;
            float t=Mathf.Clamp01(Vector2.Dot(to,delta)/Mathf.Max(.01f,delta.sqrMagnitude));
            float squared=(to-t*delta).sqrMagnitude;
            float radius=Mathf.Max(5,frame.PixelsPerMetre*.4f);
            if(squared>=best || squared>radius*radius)return false;
            var surface=Vector3.Lerp(model.Feet,model.Head,t);
            float depth=Vector3.Dot(surface-frame.Ground(pixel,1024),frame.Forward);
            if(HouseAt(pixel,out float roof)!=null && roof<depth-.2f)return false;
            best=squared;
            return true;
        }
    }

    internal sealed partial class CityStreetPaths
    {
        // The regional map already knows the carriageway and roof outlines.
        // Use the straight part of a clear sidewalk while the common A* graph
        // is still loading. No mesh, actor, or graph is built at map scale.
        internal readonly struct FirstBlock
        {
            internal readonly Vector2 Start,Forward,End;
            internal readonly float Distance,Turn,Join;

            internal FirstBlock(Vector2 start,Vector2 forward,float length,Vector2 end,float join)
            {
                Start=start;
                Forward=forward;
                Distance=length;
                End=end;
                Join=join;
                Turn=join*length/(length+Vector2.Distance(start+forward*length,end));
            }

            internal bool Sample(float part,out Vector2 p,out Vector2 along)
            {
                p=along=default;
                if(part>=Join)return false;
                var next=Start+Forward*Distance;
                if(part<Turn)
                {
                    p=Vector2.Lerp(Start,next,part/Turn);
                    along=Forward;
                }
                else
                {
                    p=Vector2.Lerp(next,End,(part-Turn)/(Join-Turn));
                    along=(End-next).normalized;
                }
                return true;
            }
        }

        internal static FirstBlock LocateStart(CityStreetAccess access,TownSettlement town,Vector2 origin,Vector2 end,float join,float run=3)
        {
            var roads=access.PublicRoads;
            var axis=(end-origin).normalized;
            var right=new Vector2(axis.y,-axis.x);
            var aim=origin+axis*9.5f+right*2.5f;
            FirstBlock result=default;
            float best=18*18;
            for(int i=0;i<roads.Count;i++)
            {
                var road=roads[i];
                if(road.Kind>=StreetClass.Expressway)continue;
                var a=XZ(road.A);
                var line=XZ(road.B)-a;
                float length=line.magnitude;
                if(length<run+4)continue;
                var forward=line/length;
                if(Vector2.Dot(forward,axis)<0){a+=line;forward=-forward;}
                if(Vector2.Dot(forward,axis)<.3f)continue;
                float half=(float)access.HalfWidth(road.Kind);
                // Match CityStreetPaving.Kerb's walking level on a straight.
                var offset=new Vector2(forward.y,-forward.x)*(half-.49f*(.32f+half*.163f));
                float station=Mathf.Clamp(Vector2.Dot(aim-a,forward),2,length-run-2);
                for(int flank=1;flank>=-1;flank-=2)
                {
                    var start=a+forward*station+offset*flank;
                    float score=(start-aim).sqrMagnitude+36*(1-Vector2.Dot(forward,axis));
                    if(score>=best)continue;
                    var x=Local(start);
                    var y=Local(start+forward*run);
                    if(access.Parcels.Blocked(x,y,.24) || access.Parcels.Blocked(y,Local(end),.24))continue;
                    bool clear=true;
                    for(int j=0;j<roads.Count;j++)
                    {
                        if(j==i)continue;
                        var other=roads[j];
                        if(other.Kind>=StreetClass.Expressway)continue;
                        double margin=access.HalfWidth(other.Kind)+.27;
                        if(CityGeometry.SegmentDistance(x,other.A,other.B,out _)<margin ||
                            CityGeometry.SegmentDistance(y,other.A,other.B,out _)<margin ||
                            CityGeometry.SegmentDistance(other.A,x,y,out _)<margin ||
                            CityGeometry.SegmentDistance(other.B,x,y,out _)<margin ||
                            CityGeometry.Intersect(x,y,other.A,other.B,out _,out _))
                        {clear=false;break;}
                    }
                    if(!clear || !town.IsUrbanDrySegment(start,start+forward*run) ||
                        !town.IsUrbanDrySegment(start+forward*run,end))continue;
                    best=score;
                    result=new FirstBlock(start,forward,run,end,join);
                }
            }
            return result;
        }

        // Keep only the approved polyline when the viewport releases its A*
        // graph. A failed or cancelled job can retry on a new survey.
        internal sealed class JourneyWalk
        {
            internal readonly TownSite Town;
            internal readonly CityStreetAccess Map;
            internal TownCrowdRoute Route;
            internal float Fraction;
            internal FirstBlock First;
            internal float Retained;
            internal bool UseFirst=>Retained>0;
            internal float Metres(float part)
            {
                if(!UseFirst)return Route.Length*(part/Fraction);
                float turn=First.Turn*Retained/First.Distance;
                if(part<turn)return Retained*(part/turn);
                return Mathf.Lerp(Retained,Route.Length,(part-turn)/(Fraction-turn));
            }
            internal Vector2[] Way;
            readonly WeakReference<CityStreetPaths> source;

            internal JourneyWalk(TownSite town,CityStreetAccess map,CityStreetPaths paths)
            {
                Town=town;
                Map=map;
                if(paths!=null)source=new WeakReference<CityStreetPaths>(paths);
            }

            internal bool SiteCurrent(TownSite site,CityStreetAccess map,CityStreetPaths paths)=>
                Map==map && TownDemoView.SameGround(site,Town) &&
                (Route!=null || source!=null && source.TryGetTarget(out var owner) && owner==paths);
        }

        internal void PlanJourney(JourneyWalk walk,Vector2 origin,float limit,Func<float,Vector2> pointAt,
            TownSettlement town,Func<CityPoint,CityPoint,bool> closed,List<(CityPoint a,CityPoint b)> stripes)
        {
            if(disposed || !engine || engine!=AstarPath.active || graph==null || points.Count<2 || limit<=0)return;
            var map=walk.Map;
            // A terrain cell often starts at an intersection centre. Prefer
            // the outgoing pavement facing the next stop. The closest point
            // behind the traveller can be on a different side of a boulevard.
            var toward=pointAt(limit*.15f)-origin;
            var axis=toward.normalized;
            var right=new Vector2(axis.y,-axis.x);
            var departure=origin+axis*Mathf.Min(6,toward.magnitude*.65f)+right*2.5f;
            // A palace or a roundabout can enclose the closest sidewalk.
            // Consider only components that also reach the departing party's
            // terrain route. No connection is added between those components.
            var doors=new Dictionary<uint,(PointNode node,float distance)>();
            float reach=Mathf.Clamp((pointAt(limit)-origin).magnitude*.48f,24,64);
            foreach(var node in points)
            {
                var pt=Point(node);
                if((pt-origin).sqrMagnitude>reach*reach || !node.Walkable)continue;
                float score=Vector2.Distance(pt,departure);
                if(doors.TryGetValue(node.Area,out var door) && door.distance<=score ||
                    map.Parcels.Blocked(Local(pt),Local(pt),.24))continue;
                doors[node.Area]=(node,score);
            }
            if(doors.Count==0)return;
            // A second legal outlet just along the same road may save an
            // entire block. Compare both kerbs in one A* multi-target search.
            PointNode start=null;
            float bestAccess=float.PositiveInfinity;
            var exits=new List<(PointNode node,Vector2 end,float t,float cost)>();
            var previous=Local(pointAt(limit));
            for(int step=0;step<28;step++)
            {
                float t=limit*(1-step*.025f);
                var anchor=pointAt(t);
                float radial=Vector2.Distance(anchor,origin);
                if(radial<12 || (anchor-centre).sqrMagnitude>550*550)continue;
                var a=Local(anchor);
                // Rejoining early is illegal if the very next block on the
                // surveyed line would take the traveller through a frontage.
                if(map.Parcels.Blocked(a,previous,.24) || closed(a,previous))break;
                previous=a;
                foreach(var node in points)
                {
                    var pt=Point(node);
                    float d=(pt-anchor).sqrMagnitude;
                    if(d>10*10 || !node.Walkable || !doors.TryGetValue(node.Area,out var door) ||
                        door.node==node || (pt-origin).magnitude<(Point(door.node)-origin).magnitude+10)continue;
                    var b=Local(pt);
                    if(map.Parcels.Blocked(a,b,.24) || closed(a,b) || !town.IsUrbanDrySegment(pt,anchor))continue;
                    float tail=Mathf.Sqrt(d);
                    float access=door.distance+tail*.3f-radial*.35f;
                    if(access<bestAccess)
                    {
                        bestAccess=access;
                        start=door.node;
                    }
                    float cost=tail*1.65f-radial*1.45f;
                    int at=0;
                    while(at<exits.Count && exits[at].node!=node)at++;
                    if(at==exits.Count)exits.Add((node,anchor,t,cost));
                    else if(cost<exits[at].cost)exits[at]=(node,anchor,t,cost);
                }
            }
            if(start==null)return;
            for(int i=exits.Count-1;i>=0;i--)
                if(exits[i].node.Area!=start.Area)exits.RemoveAt(i);
            // Limit the search fan even on a dense mesh of clipped corners.
            if(exits.Count>12)
            {
                exits.Sort((a,b)=>a.cost.CompareTo(b.cost));
                exits.RemoveRange(12,exits.Count-12);
            }
            var ends=new Vector3[exits.Count];
            for(int i=0;i<ends.Length;i++)ends[i]=(Vector3)exits[i].node.position;
            bool Stripe(Vector2 a,Vector2 b)
            {
                if(stripes==null)return false;
                foreach(var s in stripes)
                {
                    var x=XZ(s.a);
                    var y=XZ(s.b);
                    if((a-x).sqrMagnitude+(b-y).sqrMagnitude<.00001f ||
                        (b-x).sqrMagnitude+(a-y).sqrMagnitude<.00001f)return true;
                }
                return false;
            }
            // A map kerb may be split into several short pavement edges.
            // Match the exact directed prefix up to its first node. Continue
            // in that component using the same search as the other guides.
            PointNode Starter()
            {
                var first=walk.First;
                if(first.Turn<=0)return null;
                foreach(var exit in exits)if(first.Turn>=exit.t)return null;
                var from=Local(first.Start);
                foreach(var node in points)
                {
                    if((Point(node)-first.Start).sqrMagnitude>24*24 || !node.Walkable ||
                        node.Area!=start.Area || node.connections==null)continue;
                    var a=Local(Point(node));
                    foreach(var edge in node.connections)
                    {
                        if(!edge.isOutgoing || edge.node is not PointNode next || !next.Walkable ||
                            next.Area!=node.Area)continue;
                        var b=Local(Point(next));
                        float span=Mathf.Min(Vector2.Distance(first.Start,Point(next)),first.Distance);
                        var to=Local(first.Start+first.Forward*span);
                        if(span<.3f || CityGeometry.SegmentDistance(from,a,b,out var s)>.002 ||
                            CityGeometry.SegmentDistance(to,a,b,out var e)>.002 || e<=s ||
                            Stripe(Point(node),Point(next)) || map.Parcels.Blocked(from,b,.24) ||
                            closed(from,b) || !town.IsUrbanDrySegment(first.Start,Point(next)))continue;
                        return next;
                    }
                }
                return null;
            }
            var starter=Starter();
            if(starter!=null)start=starter;
            var request=MultiTargetPath.Construct((Vector3)start.position,ends,null,p=>
            {
                if(disposed || p.error || p is not MultiTargetPath result)return;
                int winner=-1;
                float best=float.PositiveInfinity;
                for(int i=0;i<exits.Count;i++)
                {
                    var path=result.nodePaths[i];
                    if(path==null || path.Count<(starter==null?2:1) || path[0]!=start || path[path.Count-1]!=exits[i].node)continue;
                    float score=result.targetPathCosts[i]*.001f+exits[i].cost;
                    if(score>=best)continue;
                    bool open=true;
                    for(int j=1;j<path.Count;j++)
                    {
                        var a=Local(Point(path[j-1]));
                        var b=Local(Point(path[j]));
                        if(map.Parcels.Blocked(a,b,.24) || closed(a,b)){open=false;break;}
                    }
                    if(!open)continue;
                    best=score;
                    winner=i;
                }
                if(winner<0)return;
                var route=result.nodePaths[winner];
                var exit=exits[winner];
                int prefix=starter==null?0:1;
                int n=route.Count+prefix;
                bool verge=(Point(exit.node)-exit.end).sqrMagnitude>.000001f;
                var ordered=new Vector2[verge?n+1:n];
                var crossing=new bool[ordered.Length];
                var room=new (float room,float limit)[ordered.Length];
                if(prefix>0)ordered[0]=walk.First.Start;
                for(int i=prefix;i<n;i++)
                {
                    ordered[i]=Point(route[i-prefix]);
                    if(i>prefix)crossing[i]=Stripe(ordered[i-1],ordered[i]);
                }
                if(verge)ordered[n]=exit.end;
                if(prefix>0)
                    walk.Retained=Mathf.Min(Vector2.Distance(ordered[0],ordered[1]),walk.First.Distance);
                walk.Fraction=exit.t;
                walk.Way=ordered;
                walk.Route=new TownCrowdRoute(ordered,TownDistrict.Housing,0,0,null,true,crossing,room);
            });
            request.nnConstraint.graphMask=GraphMask.FromGraph(graph);
            request.heuristic=Heuristic.Euclidean;
            request.heuristicScale=.95f;
            AstarPath.StartPath(request);
        }
    }
}
