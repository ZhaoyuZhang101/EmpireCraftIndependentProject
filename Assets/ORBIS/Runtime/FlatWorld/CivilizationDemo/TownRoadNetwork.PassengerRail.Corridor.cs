using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        // The station survey survives culling and changes of magnification.
        // Only these stretches have a permanent above-ground easement. A
        // rendered inter-city ribbon can be culled, tunnelled or shared.
        internal bool ConflictsWithRail(TownSite site,CityPoint a,CityPoint b,double roadHalf)
        {
            if(site==null || StreetMaps?.Access(site.Key)?.Railway is not CityRailTerminal stop)return false;
            double clearance=roadHalf+1.72;
            var left=stop.Stop-stop.Axis*stop.NegativeReach;
            var right=stop.Stop+stop.Axis*stop.PositiveReach;
            if(CityGeometry.SegmentDistance(stop.Stop,a,b,out _)>
                Math.Max(52,Math.Max(stop.NegativeReach,stop.PositiveReach))+clearance)return false;
            if(CityGeometry.TouchesParcel(a,b,roadHalf+.12,stop.Plot) ||
                CityGeometry.TouchesParcel(a,b,roadHalf+.12,stop.Walk) ||
                stop.NegativeTerminus && CityGeometry.SegmentDistance(left+stop.Axis,a,b,out _)<clearance ||
                stop.PositiveTerminus && CityGeometry.SegmentDistance(right-stop.Axis,a,b,out _)<clearance)return true;
            if(stop.Covered)return false;
            var road=b-a;
            if(road.Length>.01 && Math.Abs(CityPoint.Dot(road.Normalized,stop.Axis))<.43)return false;
            return CityGeometry.Intersect(a,b,left,right,out _,out _) ||
                CityGeometry.SegmentDistance(a,left,right,out _)<clearance ||
                CityGeometry.SegmentDistance(b,left,right,out _)<clearance ||
                CityGeometry.SegmentDistance(left,a,b,out _)<clearance ||
                CityGeometry.SegmentDistance(right,a,b,out _)<clearance;
        }

        static PlanetLocation RailGeo(TownSite town,CityPoint p) =>
            town.Offset(new Vector2((float)p.X,(float)p.Y));

        static CityPoint RailLocal(TownSite town,PlanetLocation p)
        {
            var v=town.LocalMetres(p);
            return new CityPoint(v.x,v.y);
        }

        PlanetLocation[] SurveyPassengerApproach(IntercityRailLink line,PassengerPath entry,CityRailTerminal left,CityRailTerminal right)
        {
            var way=new List<PlanetLocation>(line.Tiles.Count+6){entry.A};
            for(int j=1;j<line.Tiles.Count-1;j++)way.Add(TrainLocation(line.Tiles[j]));
            way.Add(entry.B);
            entry.Bypasses=0;
            int first=Exit(line.A,left),last=Exit(line.B,right);
            int Exit(int key,CityRailTerminal terminal)
            {
                if(terminal==null || terminal.Covered)return 0;
                var town=railSites[key];
                return RegionalPassengerService.Departure(town,map,terminal,
                    RegionalPassengerService.Approach(town,map,line));
            }
            if(left?.Covered==false && right?.Covered==false && line.Tiles.Count<=16 &&
                (ShortRailTriangle(line,left,right,out bool bothStubs) && (LinkDistrictTriangle(line,way,left,right,first,last) ||
                    bothStubs && LinkNearbyPlatforms(line,way,left,right,first,last,true,triangle:true)) ||
                    LinkNearbyPlatforms(line,way,left,right,first,last,true) ||
                    LinkNearbyPlatforms(line,way,left,right,first,last,false) ||
                    LinkNearbyPlatforms(line,way,left,right,first,last,false,compact:true)))
            {
                entry.Bypasses=1;
                return way.ToArray();
            }
            bool head=Turnout(railSites[line.A],left,true);
            bool tail=Turnout(railSites[line.B],right,false);
            EasePassengerTrace(line,way,head,tail);

            bool Turnout(TownSite town,CityRailTerminal throat,bool start)
            {
                if(throat==null || throat.Covered)return false;
                var aim=RegionalPassengerService.Approach(town,map,line);
                var heading=aim-throat.Stop;
                int direction=start?first:last;
                double along=CityPoint.Dot(heading,throat.Axis);
                double reach=direction>0?throat.PositiveTangent:throat.NegativeTangent;
                if(reach<=0)reach=Math.Min(Math.Max(26,Math.Abs(along)*.76),Math.Min(heading.Length*.48,
                    Math.Min(CityRailTerminal.MaxTurnout,direction>0?throat.PositiveReach:throat.NegativeReach)));
                // A diverted service shares the platform lead only. Following
                // the opposite line to its end would cross it a second time.
                if(direction!=throat.ExitDirection(aim))reach=Math.Min(reach,29);
                if(reach<6)return false;
                var point=RailGeo(town,throat.Stop+throat.Axis*(direction*reach));
                way.Insert(start?1:way.Count-1,point);
                return true;
            }

            if(way.Count<3)return way.ToArray();
            railTowns.Clear();
            StreetMaps.Surroundings(way[way.Count/2],line.Kilometres/6371.0088*.62+angle*2,railTowns);
            foreach(var town in railTowns)
            {
                if(town.site.Key==line.A || town.site.Key==line.B || town.access.ObstacleRadius<=0)continue;
                if(TryPassengerBypass(line,way,town.site,town.access) && ++entry.Bypasses==4)break;
            }
            if(head && RejoinPassengerTrunk(line,way,true))entry.Bypasses++;
            if(tail && RejoinPassengerTrunk(line,way,false))entry.Bypasses++;
            entry.Bypasses+=EaseRailReversals(line,way,head,tail);
            return way.ToArray();
        }

        // A bank can lie between a station's local switch and the first
        // intercity cell. Retain the through trunk and its paid crossings.
        // Seek a curve tangent to the dry part of the platform and rejoin
        // at either the first land vertex or the original town junction.
        bool RejoinPassengerTrunk(IntercityRailLink line,List<PlanetLocation> way,bool head)
        {
            if(boundWorld==null || way.Count<4)return false;
            var town=railSites[head?line.A:line.B];
            PlanetLocation Point(int n)=>way[head?n:way.Count-1-n];
            var origin=Point(0);
            var switchPoint=Point(1);
            var next=Point(2);
            var prior=new[]{origin,switchPoint,next};
            var p=RailLocal(town,origin);
            var grid=RailLocal(town,next);
            var delta=RailLocal(town,switchPoint)-p;
            double turn=CityPoint.Dot(delta.Normalized,(grid-p-delta).Normalized);
            var after=RailLocal(town,Point(3));
            double rejoin=CityPoint.Dot((grid-p-delta).Normalized,(after-grid).Normalized);
            bool dogleg=way.Count>=5 && (turn<-.13 || rejoin<-.13);
            bool dry=ContinuousDryRail(line,prior);
            if(turn>-.13 && dry && !dogleg)return false;
            int cell=line.Tiles[head?1:line.Tiles.Count-2];
            if(map.Buildings[cell]==Structure.Bridge || map.Water[cell]!=WaterKind.Land)return false;
            double unit=angle/town.Scale;
            var u=delta.Normalized;
            const double bankLead=.63,bankRadius=.155;
            if(dogleg && (SmoothDogleg() || ReturnToTrunk()))return true;
            if(turn>-.13 && dry)return false;
            var trunk=(after-grid).Normalized;
            for(int anchor=0;anchor<(dry?3:6);anchor++)
            {
                // A concave bank can cut the chord to the junction even
                // though its through line is clear. Extend that line back
                // towards the platform to meet the curve *before* the inlet.
                var end=anchor switch
                {
                    0=>grid,
                    1=>default,
                    2=>grid.Normalized*(unit*-.32),
                    _=>grid-trunk*(unit*(anchor==3?.77:anchor==4?1.1:.49))
                };
                var v=anchor==0?trunk:(grid-end).Normalized;
                if(v.Length<.5)continue;
                if(anchor>=3 && !Dry(end))continue;
                for(int i=0;i<4;i++)
                {
                    double reach=Math.Min(delta.Length,unit*(i==0?3.1:i==1?bankLead:i==2?.31:.16));
                    if(i>0 && reach>=delta.Length)continue;
                    var start=p+u*reach;
                    double length=CityPoint.Distance(start,end);
                    if(length<.37*unit || length>8*unit)continue;
                    for(int attempt=0;attempt<7;attempt++)
                    {
                        double r=unit*(attempt==6?bankRadius:.593-.073*attempt);
                        if(!TangentRoute(start,end,u,v,r,unit,town,origin,next,out var curve,out _,true,
                                stationLoop:turn<-.94) ||
                            !ContinuousDryRail(line,curve) || !ShouldersFit(curve))continue;
                        // Keep exact old trunk coordinates at both junctions.
                        int at=head?1:way.Count-2;
                        way.RemoveAt(at);
                        if(!head)Array.Reverse(curve);
                        way.InsertRange(at,new ArraySegment<PlanetLocation>(curve,head?1:anchor==0?2:1,
                            curve.Length-(anchor==0?3:2)));
                        return true;
                    }
                }
            }
            return false;

            // On the inside of a river bend, visiting a former central
            // junction can require a near reversal. Join the dry straight
            // beyond that junction with two arcs and a common tangent.
            // Retain the full platform and the untouched end of the trunk.
            bool ReturnToTrunk()
            {
                if(turn>-.66 && rejoin>-.66 || delta.Length<19.5)return false;
                double span=(after-grid).Length;
                if(span<unit*.83 || span>unit*7 || !ContinuousDryRail(line,new[]{next,Point(3)}))return false;
                var v=(after-grid).Normalized;
                // At a single-ended junction the two services need one
                // approach round the bank. Use the same lead and curvature
                // as the compact through alignment above. Search towards
                // the farthest dry merge on this straight so they separate
                // once, instead of splitting early and crossing again.
                if(turn<-.94 && dry && unit*bankLead>=19.5 &&
                    StreetMaps.Access(town.Key)?.Railway is CityRailTerminal stop &&
                    stop.NegativeTerminus!=stop.PositiveTerminus &&
                    published.TryStation(town.Key,out var station) && station.Degree>1)
                {
                    var start=p+u*Math.Min(delta.Length,unit*bankLead);
                    PlanetLocation[] joint=null;
                    double lo=.4,hi=.8;
                    for(int i=0;i<5;i++)
                    {
                        double at=(lo+hi)*.5;
                        if(Fit(start,at,unit*bankRadius,out var candidate)){lo=at;joint=candidate;}
                        else hi=at;
                    }
                    if(joint!=null)return Insert(joint);
                }
                for(int i=0;i<2;i++)
                {
                    double reach=Math.Min(delta.Length,i==0?26:19.5);
                    if(i>0 && reach>=delta.Length)continue;
                    var start=p+u*reach;
                    for(int j=0;j<6;j++)
                    for(int trial=0;trial<5;trial++)
                    {
                        double r=unit*(.465-.05*j);
                        double fraction=.66+((trial+1)/2)*(trial%2==0?1:-1)*.105;
                        if(Fit(start,fraction,r,out var curve))return Insert(curve);
                    }
                }
                return false;

                bool Fit(CityPoint start,double t,double radius,out PlanetLocation[] curve) =>
                    TangentRoute(start,CityPoint.Lerp(grid,after,t),u,v,radius,unit,town,origin,Point(3),
                        out curve,out _,true,true) && ContinuousDryRail(line,curve) && ShouldersFit(curve);

                bool Insert(PlanetLocation[] curve)
                {
                    int at=head?1:way.Count-3;
                    way.RemoveRange(at,2);
                    if(!head)Array.Reverse(curve);
                    way.InsertRange(at,new ArraySegment<PlanetLocation>(curve,1,curve.Length-2));
                    return true;
                }
            }

            // An outlying platform may already be beyond the first town
            // cell. Rounding both bends separately still sends trains back
            // across the city and straight out again. Keep the station lead,
            // bypass just that old cell, and rejoin tangent to the next span.
            bool SmoothDogleg()
            {
                var start=p+delta;
                var chord=after-start;
                var v=(RailLocal(town,Point(4))-after).Normalized;
                if(chord.Length<unit*.52 || chord.Length>unit*8 ||
                    CityPoint.Dot(u,chord.Normalized)<.15 || CityPoint.Dot(v,chord.Normalized)<.15 ||
                    (grid-start).Length+(after-grid).Length-chord.Length<unit*.35)return false;
                // Never remove a paid bridge, even if the alternative seems dry.
                var oldLeg=new TownMapRoad.Leg(next,Point(3),0);
                int count=Math.Max(1,(int)Math.Ceiling(oldLeg.Angle/(angle*.06)));
                for(int j=0;j<=count;j++)
                {
                    var loc=oldLeg.At((double)j/count);
                    int tile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(loc)*map.Width,
                        PlanetCoordinateSystem.MapV(loc)*map.Height,map.Width,map.Height);
                    if(tile<0 || map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge)return false;
                }
                for(int pass=0;pass<5;pass++)
                {
                    double r=unit*(1.37-.266*pass);
                    if(!TangentRoute(start,after,u,v,r,unit,town,origin,Point(3),out var path,out var extra) ||
                        extra+chord.Length>=(grid-start).Length+(after-grid).Length ||
                        !ContinuousDryRail(line,path) || !ShouldersFit(path))continue;
                    int at=head?1:way.Count-3;
                    way.RemoveRange(at,2);
                    if(!head)Array.Reverse(path);
                    way.InsertRange(at,new ArraySegment<PlanetLocation>(path,head?1:2,path.Length-3));
                    return true;
                }
                return false;
            }

            bool ShouldersFit(PlanetLocation[] path)
            {
                for(int j=1;j<path.Length;j++)
                {
                    var a=RailLocal(town,path[j-1]);
                    var b=RailLocal(town,path[j]);
                    if(CityPoint.Distance(a,b)<.01)continue;
                    var side=(b-a).Normalized.Perp*(unit*.042*PassengerScale);
                    int steps=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/Math.Min(unit*.026,4)));
                    for(int k=0;k<=steps;k++)
                    {
                        var x=CityPoint.Lerp(a,b,k/(double)steps);
                        if(!Dry(x+side) || !Dry(x-side))return false;
                    }
                }
                return true;
            }
            bool Dry(CityPoint point)
            {
                var loc=RailGeo(town,point);
                double x=PlanetCoordinateSystem.MapU(loc)*map.Width;
                double y=PlanetCoordinateSystem.MapV(loc)*map.Height;
                int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                return tile>=0 && map.Water[tile]==WaterKind.Land && SettlementGround.DryWorkPoint(map,tile,x,y);
            }
        }

        // A station may be several survey cells beyond the old centre. In
        // particular, a long trunk with only one platform loaded can point
        // back along its own approach after the grid has been simplified.
        // Preserve the platform leads and replace only the offending bend.
        int EaseRailReversals(IntercityRailLink line,List<PlanetLocation> way,bool head,bool tail)
        {
            if(boundWorld==null)return 0;
            int changes=0;
            for(int i=1;i<way.Count-1 && changes<4;i++)
            {
                var chart=railSites[i<=way.Count/2?line.A:line.B];
                var pivot=RailLocal(chart,way[i]);
                var incoming=(pivot-RailLocal(chart,way[i-1])).Normalized;
                var outgoing=(RailLocal(chart,way[i+1])-pivot).Normalized;
                if(CityPoint.Dot(incoming,outgoing)>-.13)continue;
                double unit=angle/chart.Scale;
                int first=head?1:0,last=way.Count-(tail?2:1);
                // Start with just the adjacent two spans. A second or third
                // stale waypoint may otherwise force the new line to U-turn.
                int done=-1;
                for(int n=0;n<3 && done<0;n++)
                {
                    int f=Math.Max(first,i-1-n),l=Math.Min(last,i+1+n);
                    if(l<=f)break;
                    bool bridge=false;
                    for(int k=f;k<=l && !bridge;k++)
                    {
                        int tile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(way[k])*map.Width,
                            PlanetCoordinateSystem.MapV(way[k])*map.Height,map.Width,map.Height);
                        bridge=tile<0 || map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge;
                    }
                    if(bridge)break;
                    var a=RailLocal(chart,way[f]);
                    var b=RailLocal(chart,way[l]);
                    double span=CityPoint.Distance(a,b);
                    if(span>unit*11)break;
                    if(span<unit*.26)continue;
                    var forward=(b-a).Normalized;
                    var u=f>0?(a-RailLocal(chart,way[f-1])).Normalized:forward;
                    var v=l+1<way.Count?(RailLocal(chart,way[l+1])-b).Normalized:forward;
                    for(int pass=0;pass<4;pass++)
                    {
                        double r=unit*(.47-.10*pass);
                        if(!TangentRoute(a,b,u,v,r,unit,chart,way[f],way[l],out var path,out _,true) ||
                            !ContinuousDryRail(line,path))continue;
                        // The helper includes both terminal positions; for a
                        // middle section the original junctions remain exact.
                        way.RemoveRange(f+1,l-f-1);
                        way.InsertRange(f+1,new ArraySegment<PlanetLocation>(path,2,path.Length-4));
                        done=f+path.Length-4;
                        changes++;
                        break;
                    }
                    if(f==first && l==last)break;
                }
                if(done>=0)i=done;
            }
            return changes;
        }

        // Trains using the same approach should merge before the built-up
        // blocks. Derive that switch from the timetable's surveyed corridors,
        // independently of which branch happens to be rendered first.
        double SharedPassengerLead(IntercityRailLink route,TownSite town,CityRailTerminal terminal,bool positive)
        {
            if(!published.TryStation(town.Key,out var station) || station.Degree<2)return 0;
            double unit=angle/town.Scale;
            var axis=terminal.Axis*(positive?1:-1);
            double shortest=double.MaxValue;
            int count=0;
            bool current=false;
            foreach(var branch in station.Services)
            {
                if(branch.Tiles.Count>16)continue;
                var direction=RegionalPassengerService.Approach(town,map,branch)-terminal.Stop;
                double ahead=CityPoint.Dot(axis,direction);
                if(ahead<unit*2.2 || ahead<.92*direction.Length)continue;
                if(branch==route)current=true;
                count++;
                shortest=Math.Min(shortest,ahead);
            }
            if(!current || count<2)return 0;
            double lead=Math.Min(unit*6.15,shortest*.968);
            return lead>(positive?terminal.PositiveReach:terminal.NegativeReach)+unit*.61?lead:0;
        }

        // At district scale the first regional bend can be kilometres
        // from a stub station. Both departures use the same straight
        // platform, circular bend and bisector of the two destinations.
        // Only after that switch do we join the two terminal tangents.
        // The timetable determines the common track even if the third
        // station is off screen. The ordinary survey handles blocked land.
        bool LinkDistrictTriangle(IntercityRailLink line,List<PlanetLocation> way,
            CityRailTerminal a,CityRailTerminal b,int first,int last)
        {
            var from=railSites[line.A];
            var to=railSites[line.B];
            if(from.District==null || to.District==null || boundWorld==null)return false;
            foreach(int tile in line.Tiles)
                if(map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge)return false;
            double unit=angle/from.Scale;
            double distance=Separation(way[0],way[way.Count-1])/from.Scale;
            if(distance<unit*3 || distance>unit*13)return false;
            if(!Throat(from,a,first,out var left) || !Throat(to,b,last,out var right))return false;
            var start=RailLocal(from,left[left.Count-1]);
            var end=RailLocal(from,right[right.Count-1]);
            var u=(start-RailLocal(from,left[left.Count-2])).Normalized;
            var v=(RailLocal(from,right[right.Count-2])-end).Normalized;
            if((end-start).Length<unit*.45)return false;
            for(int k=0;k<4;k++)
            {
                double radius=unit*(.343-.044*k);
                if(!TangentRoute(start,end,u,v,radius,unit,from,way[0],way[way.Count-1],
                    out var curve,out _,true))continue;
                if(Join(curve))return true;
            }

            // A bay can block the chord between two dry turnouts. Keep both
            // turnouts fixed and try a short detour with a common tangent at
            // its midpoint. Abandoning just one arm can recross its sibling.
            var chord=(end-start).Normalized;
            var middle=(start+end)*.5;
            double step=Math.Min(unit*.18,(end-start).Length*.08);
            for(int k=1;k<=6;k++)
            for(int sign=-1;sign<=1;sign+=2)
            {
                var apex=middle+chord.Perp*(step*sign*k);
                var pivot=RailGeo(from,apex);
                double radius=unit*.343;
                if(!TangentRoute(start,apex,u,chord,radius,unit,from,way[0],pivot,out var head,out _) ||
                   !TangentRoute(apex,end,chord,v,radius,unit,from,pivot,way[way.Count-1],out var tail,out _))continue;
                // Each half includes an extra endpoint. Keep the shared pivot once.
                var curve=new PlanetLocation[head.Length+tail.Length-3];
                Array.Copy(head,curve,head.Length-1);
                Array.Copy(tail,2,curve,head.Length-1,tail.Length-2);
                if(Join(curve))return true;
            }
            return false;

            bool Join(PlanetLocation[] curve)
            {
                var join=new PlanetLocation[left.Count+right.Count+curve.Length-4];
                left.CopyTo(join,0);
                Array.Copy(curve,2,join,left.Count,curve.Length-4);
                for(int i=0;i<right.Count;i++)join[join.Length-1-i]=right[i];
                double length=0;
                for(int j=1;j<join.Length;j++)length+=Separation(join[j-1],join[j]);
                if(length>distance*from.Scale*1.62 || !ContinuousDryRail(line,join))return false;
                way.Clear();way.AddRange(join);return true;
            }

            bool Throat(TownSite town,CityRailTerminal station,int sign,out List<PlanetLocation> arm)
            {
                arm=null;
                if(!published.TryStation(town.Key,out var info))return false;
                if(sign==0 || info.Degree!=2)return false;
                var axis=station.Axis*sign;
                double reach=sign>0?station.PositiveReach:station.NegativeReach;
                double lead=Math.Min(CityRailTerminal.StraightLead,reach);
                if(lead<=0)return false;
                // Opposite departures have no common bend at a through stop.
                // Preserve the surveyed platform tangent at this end only.
                if(!station.PositiveTerminus && !station.NegativeTerminus)
                {
                    if(lead<19.5)return false;
                    arm=new List<PlanetLocation>{RailGeo(town,station.Stop),RailGeo(town,station.Stop+axis*lead)};
                    return true;
                }
                var direction=default(CityPoint);
                double cell=angle/town.Scale;
                bool leftSide=false,rightSide=false;
                double shortest=double.PositiveInfinity;
                foreach(var pair in info.Services)
                {
                    var ptr=RegionalPassengerService.Approach(town,map,pair)-station.Stop;
                    if(CityPoint.Dot(ptr,axis)<0)return false;
                    double cross=CityPoint.Cross(axis,ptr.Normalized);
                    leftSide|=cross>.10;rightSide|=cross<-.10;
                    direction+=ptr.Normalized;
                    shortest=Math.Min(shortest,ptr.Length);
                }
                if(direction.Length<.01)return false;
                // Both services must make the same decision at an inlet.
                // If the bisector cuts water, sweep the common straight
                // around the end of the platform bend. Independent detours
                // can cross each other again well beyond the turnout.
                var origin=station.Stop+axis*lead;
                double radius=.30*cell;
                double straight=leftSide && rightSide?
                    Math.Min(2.2*cell,shortest*.57):Math.Min(1.5*cell,shortest*.45);
                var start=RailGeo(town,station.Stop);
                var leadEnd=RailGeo(town,origin);
                for(int trial=0;trial<=20;trial++)
                {
                    var forward=trial==0?direction:direction.Rotate((trial%2==1?-1:1)*((trial+1)/2)*.06);
                    if(CityPoint.Dot(axis,forward)<=0)continue;
                    double bend=Math.Atan2(CityPoint.Cross(axis,forward),CityPoint.Dot(axis,forward));
                    var centre=origin+axis.Perp*(Math.Sign(bend)*radius);
                    int steps=(int)Math.Ceiling(Math.Abs(bend)/.10);
                    var route=new PlanetLocation[steps+3];
                    route[0]=start;route[1]=leadEnd;
                    for(int i=1;i<=steps;i++)
                        route[i+1]=RailGeo(town,centre+(origin-centre).Rotate(bend*i/steps));
                    var next=centre+(origin-centre).Rotate(bend);
                    route[steps+2]=RailGeo(town,next+forward.Normalized*straight);
                    if(!ContinuousDryRail(info.Services[0],route) ||
                       !ContinuousDryRail(info.Services[1],route))continue;
                    arm=new List<PlanetLocation>(route);
                    return true;
                }
                return false;
            }
        }

        // A stub shares its departure even when the opposite station is
        // a through stop. Keep the old two-stub fallback separate. Read the
        // timetable only so loading the third plan cannot move a running train.
        bool ShortRailTriangle(IntercityRailLink route,CityRailTerminal a,CityRailTerminal b,out bool bothStubs)
        {
            bool stubA=a.PositiveTerminus!=a.NegativeTerminus;
            bool stubB=b.PositiveTerminus!=b.NegativeTerminus;
            bothStubs=stubA && stubB;
            if(!stubA && !stubB)return false;
            int Neighbour(int town)
            {
                if(!published.TryStation(town,out var station) || station.Degree!=2)return -1;
                var other=station.Services[station.Services[0]==route?1:0];
                return other.Tiles.Count<=16?other.Other(town):-1;
            }
            int third=Neighbour(route.A);
            return third>=0 && third==Neighbour(route.B);
        }

        // On a compact three-station circuit both branches can turn to
        // the same side of a terminal. Give those trains a common straight
        // lead before the shared bend. Basing it on the short city mesh
        // alone made the other approach turn into a bay and double back
        // across its sibling. The full candidate still needs dry, legal
        // ground and must pass the ordinary length and parcel checks.
        double TriangleLead(TownSite town,CityRailTerminal terminal,bool positive)
        {
            double unit=angle/town.Scale;
            double reach=positive?terminal.PositiveReach:terminal.NegativeReach;
            double tangent=positive?terminal.PositiveTangent:terminal.NegativeTangent;
            if(town.District==null || tangent<=0 || !published.TryStation(town.Key,out var station))
                return Math.Min(reach-1,unit*1.5);
            var axis=terminal.Axis*(positive?1:-1);
            int side=0;
            foreach(var line in station.Services)
            {
                var direction=(RegionalPassengerService.Approach(town,map,line)-terminal.Stop).Normalized;
                double across=CityPoint.Cross(axis,direction);
                if(Math.Abs(across)<.12 || side*across<0)return Math.Min(reach-1,unit*1.5);
                side=Math.Sign(across);
            }
            return Math.Max(tangent,Math.Min(tangent*2,unit*.55));
        }

        // Reuse the broad-phase survey and the preceding projected point
        // across each candidate. No reference to a city survives the survey.
        struct RailWindow
        {
            readonly PlanetVector east,north;
            readonly double radius,width;
            int run,row;
            CityPoint last;

            internal RailWindow(TownSite town,CityStreetAccess access,double width)
            {
                var chart=PlanetCoordinateSystem.LocalFrame(town.Location,default,1);
                east=chart.East;
                north=chart.North;
                this.width=width;
                radius=(access.ObstacleRadius+width)*town.Scale+1e-6;
                run=row=0;
                last=default;
            }

            static bool SameSide(PlanetVector a,PlanetVector b,PlanetVector axis,double limit)
            {
                double x=PlanetVector.Dot(a,axis),y=PlanetVector.Dot(b,axis);
                return x>limit && y>limit || x< -limit && y< -limit;
            }

            internal bool Blocked(TownSite town,CityStreetAccess access,PlanetVector a,PlanetVector b,
                PlanetLocation[] candidate,int pass,int i)
            {
                // The local map is the tangent-plane projection times
                // theta/sin(theta) >= 1. Both endpoints outside the same
                // edge stay outside after projection. If either might be
                // inside, retain the original exact parcel and field tests.
                if(SameSide(a,b,east,radius) || SameSide(a,b,north,radius))return false;
                var x=run==pass && row==i?last:RailLocal(town,candidate[i-1]);
                var y=RailLocal(town,candidate[i]);
                run=pass;
                row=i+1;
                last=y;
                return access.Parcels.Blocked(x,y,width) || access.Curtains?.Blocked(x,y,width)==true ||
                    access.Crops?.Blocked(x,y,width+CityLayout.FieldVerge)==true;
            }
        }
        RailWindow[] railWindows=Array.Empty<RailWindow>();

        // Adjacent cities may be only a few cells apart. Their surveyed stops
        // can be well off both city-centre cells, so retaining those centres as
        // waypoints would double back through houses and produce several tiny
        // tunnel openings. Fit one curve between the actual platform tangents.
        bool LinkNearbyPlatforms(IntercityRailLink line,List<PlanetLocation> way,
            CityRailTerminal a,CityRailTerminal b,int first,int last,bool junction,bool compact=false,bool triangle=false)
        {
            if(boundWorld==null)return false;
            foreach(int tile in line.Tiles)
                if(map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge)return false;
            var from=railSites[line.A];
            var to=railSites[line.B];
            double unit=angle/from.Scale;
            var p=a.Stop;
            var q=RailLocal(from,way[way.Count-1]);
            double distance=CityPoint.Distance(p,q);
            if(distance<unit*1.6 || distance>unit*13)return false;
            var along=(q-p).Normalized;
            var head=a.Axis;
            var tail=(RailLocal(from,RailGeo(to,b.Stop+b.Axis*10))-q).Normalized;
            bool positive=first>0;
            bool negative=last<0;
            if(!positive)head*= -1;
            if(!negative)tail*= -1;
            // A through service and a diverging service can leave by the
            // same end of a terminal. Allow a broad turn beyond its switch.
            // A strict forward-only projection forced the branch to return
            // via the old central city cell and left a kink at the station.
            double heading=Math.Min(CityPoint.Dot(head,along),CityPoint.Dot(tail,along));
            if(heading<-.64 || compact && heading>.3)return false;
            double reachA=positive?a.PositiveReach:a.NegativeReach;
            double reachB=(negative?b.NegativeReach:b.PositiveReach)*to.Scale/from.Scale;
            double share=Math.Min(1,distance*.71/(reachA+reachB));
            double sharedA=junction?SharedPassengerLead(line,from,a,positive):0;
            double sharedB=junction?SharedPassengerLead(line,to,b,!negative):0;
            if(triangle)
            {
                // Preserve any long joint approach. On the other legs take a
                // fixed turnout from the station's own survey, never a share
                // of the distance to a particular destination. Both services
                // then start the same circle and peel away at their tangents.
                if(sharedA==0)sharedA=TriangleLead(from,a,positive);
                if(sharedB==0)sharedB=TriangleLead(to,b,!negative);
                if(sharedA<19.5 || sharedB<19.5)return false;
            }
            if(junction && sharedA==0 && sharedB==0)return false;
            if(sharedA>distance+unit*.75 || sharedB*to.Scale/from.Scale>distance+unit*.75)return false;
            // A transverse platform near a lake sometimes has a dry siding
            // but no room for a turn beyond its far end. After both ordinary
            // fits fail, put a turnout just beyond the 37.24 m platform.
            // Preserve the actual stop, departure side and a full tangent.
            if(compact)share*=.46;
            var start=p+head*(sharedA>0?sharedA:Math.Max(compact?19.5:6,(reachA-1)*share));
            var end=q-tail*Math.Max(compact?19.5*to.Scale/from.Scale:6,(reachB-to.Scale/from.Scale)*share);
            // Anchor the shared switch on the platform's own spherical
            // chart. Building it in another city's tangent plane would
            // separate the nominally shared routes by several metres.
            var switchA=RailGeo(from,start);
            var switchB=sharedB>0?RailGeo(to,b.Stop+b.Axis*(negative?-sharedB:sharedB)):RailGeo(from,end);
            if(sharedB>0)
            {
                end=RailLocal(from,switchB);
                tail=(q-end).Normalized;
            }
            double length=CityPoint.Distance(start,end);
            if(length<unit*.45 || junction && length+CityPoint.Distance(start,p)+
                CityPoint.Distance(end,q)>distance*1.62)return false;
            var u=start+head*(length*.31);
            var v=end-tail*(length*.31);
            railTowns.Clear();
            StreetMaps.Surroundings(RailGeo(from,(p+q)*.5),distance*.67*from.Scale+angle,railTowns);
            int count=Math.Clamp((int)Math.Ceiling(length/(unit*.16)),14,64);
            var track=new PlanetLocation[count+3];
            track[0]=way[0];track[track.Length-1]=way[way.Count-1];
            double best=double.MaxValue;
            bool found=false;
            if(railWindows.Length<railTowns.Count)railWindows=new RailWindow[Math.Max(8,railTowns.Count*2)];
            for(int k=0;k<railTowns.Count;k++)
            {
                var (town,access)=railTowns[k];
                bool seat=town==from || town==to;
                railWindows[k]=new RailWindow(town,access,angle*(seat?.04:.068)*PassengerScale/town.Scale+.14);
            }
            int pass=0;
            var chord=(end-start).Normalized;
            if(triangle)
            {
                // Use the same urban radius on every arm. Independent radius
                // searches left thin slivers and a second crossing after the
                // split. A blocked triangle falls back to the ordinary survey.
                if(TangentRoute(start,end,head,tail,unit*.343,unit,from,way[0],way[way.Count-1],
                    out var joint,out _,true))Score(joint,0);
                return found;
            }
            // A cubic whose control points both face back along the chord
            // can make a cusp immediately outside a common throat. Join two
            // circular arcs by their common tangent instead. Keep this small
            // search off the ordinary, forward facing station path.
            if(junction || compact || Math.Min(CityPoint.Dot(head,chord),CityPoint.Dot(tail,chord))<.18)
            {
                for(int trial=0;trial<(junction?6:compact?8:5);trial++)
                {
                    double radius=unit*(compact?.441-.034*trial:junction?.466-.041*trial:
                        .46+.066*((trial+1)/2)*(trial%2==0?1:-1));
                    if(!TangentRoute(start,end,head,tail,radius,unit,from,way[0],way[way.Count-1],
                        out var turn,out double extra,junction))continue;
                    Score(turn,extra*.15+unit*unit*.066/radius);
                }
                if(found || compact)return found;
            }
            for(int trial=0;trial<9;trial++)
            {
                double bend=unit*.145*((trial+1)/2)*(trial%2==1?-1:1);
                if(Math.Abs(bend)>.25*length)break;
                var before=p;
                var previous=head;
                double penalty=Math.Abs(bend)*.12;
                bool valid=true;
                for(int j=0;j<=count;j++)
                {
                    double t=(double)j/count,h=1-t;
                    var at=start*(h*h*h)+u*(3*h*h*t)+v*(3*h*t*t)+end*(t*t*t)+along.Perp*(bend*16*h*h*t*t);
                    var direction=(at-before).Normalized;
                    double turn=CityPoint.Dot(direction,previous);
                    if(turn<.78 || j==count && CityPoint.Dot(direction,tail)<.78)
                    {valid=false;break;}
                    penalty+=unit*1.12*(1-turn);
                    previous=direction;
                    track[j+1]=RailGeo(from,at);
                    before=at;
                }
                if(!valid)continue;
                Score(track,penalty);
                if(best==0)break;
            }
            return found;

            void Score(PlanetLocation[] candidate,double penalty)
            {
                if(junction)
                {
                    candidate[1]=switchA;
                    candidate[candidate.Length-2]=switchB;
                }
                if(penalty>=best)return;
                // There is no score to beat until a dry route is found.
                // Never walk thousands of parcels for an impossible crossing.
                bool surveying=best==double.MaxValue;
                if(surveying && !ContinuousDryRail(line,candidate))return;
                pass++;
                var before=PlanetCoordinateSystem.SurfaceNormal(candidate[0]);
                bool underground=false;
                for(int i=1;i<candidate.Length;i++)
                {
                    var after=PlanetCoordinateSystem.SurfaceNormal(candidate[i]);
                    bool covered=false;
                    for(int k=0;k<railTowns.Count;k++)
                    {
                        var (town,access)=railTowns[k];
                        if(!railWindows[k].Blocked(town,access,before,after,candidate,pass,i))continue;
                        covered=true;
                        break;
                    }
                    before=after;
                    if(covered)
                    {
                        penalty+=Separation(candidate[i-1],candidate[i])/from.Scale;
                        if(!underground)penalty+=unit*.75;
                    }
                    underground=covered;
                    if(penalty>=best)return;
                }
                if(penalty>=best || !surveying && !ContinuousDryRail(line,candidate))return;
                best=penalty;
                way.Clear();way.AddRange(candidate);found=true;
            }
        }

        static bool TangentRoute(CityPoint a,CityPoint b,CityPoint head,CityPoint tail,double r,double unit,
            TownSite chart,PlanetLocation origin,PlanetLocation destination,out PlanetLocation[] path,out double extra,
            bool returnBend=false,bool stationLoop=false)
        {
            path=null;extra=double.MaxValue;
            for(int s=-1;s<=1;s+=2)
            for(int t=-1;t<=1;t+=2)
            {
                var left=a+head.Perp*(s*r);
                var right=b+tail.Perp*(t*r);
                var d=right-left;
                double cross=(t-s)*r;
                if(d.Length<=Math.Abs(cross)+unit*.16)continue;
                var tangent=CityPoint.FromAngle(d.Angle-Math.Asin(cross/d.Length));
                double headTurn=Math.Atan2(CityPoint.Cross(head,tangent),CityPoint.Dot(head,tangent));
                double tailTurn=Math.Atan2(CityPoint.Cross(tangent,tail),CityPoint.Dot(tangent,tail));
                if(returnBend)
                {
                    if(s*headTurn<0)headTurn+=s*2*Math.PI;
                    if(t*tailTurn<0)tailTurn+=t*2*Math.PI;
                    // A nearly reversed terminal behind a river can require
                    // a three-quarter turn on the dry bank. Keep this extra
                    // sweep unavailable to ordinary through lines and wyes.
                    if(Math.Abs(headTurn)+Math.Abs(tailTurn)>(stationLoop?5.02:4.42))continue;
                }
                else if(s*headTurn<0 || t*tailTurn<0 || Math.Abs(headTurn)>2.68 || Math.Abs(tailTurn)>2.68)continue;
                var enter=left-tangent.Perp*(s*r);
                var leave=right-tangent.Perp*(t*r);
                double distance=CityPoint.Distance(enter,leave);
                double added=(Math.Abs(headTurn)+Math.Abs(tailTurn))*r+distance-CityPoint.Distance(a,b);
                if(added>=extra || added>CityPoint.Distance(a,b)*.47+
                    (stationLoop?unit*2.32:returnBend?unit*1.53:0))continue;
                int n=Math.Max(1,(int)Math.Ceiling(Math.Abs(headTurn)/.114));
                int m=Math.Max(1,(int)Math.Ceiling(Math.Abs(tailTurn)/.114));
                int k=Math.Max(1,(int)Math.Ceiling(distance/(.15*unit)));
                var points=new PlanetLocation[n+k+m+3];
                points[0]=origin;
                points[1]=RailGeo(chart,a);
                for(int j=1;j<=n;j++)points[j+1]=RailGeo(chart,left+(a-left).Rotate(headTurn*j/n));
                for(int j=1;j<=k;j++)points[n+j+1]=RailGeo(chart,CityPoint.Lerp(enter,leave,(double)j/k));
                for(int j=1;j<=m;j++)points[n+k+j+1]=RailGeo(chart,right+(leave-right).Rotate(tailTurn*j/m));
                points[points.Length-1]=destination;
                extra=added;path=points;
            }
            return path!=null;
        }

        bool ContinuousDryRail(IntercityRailLink line,PlanetLocation[] points)
        {
            // Every knot is already an endpoint of a fully sampled leg below.
            // Reject a wet knot before running the precise bank, grade and
            // ownership tests. A successful preflight never admits a route.
            if(points.Length>=8)
            {
                for(int j=0;j<points.Length;j++)
                {
                    var pt=points[j];
                    int cell=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(pt)*map.Width,
                        PlanetCoordinateSystem.MapV(pt)*map.Height,map.Width,map.Height);
                    if(cell<0 || map.Water[cell]!=WaterKind.Land || map.Buildings[cell]==Structure.Bridge)return false;
                }
            }
            var a=railSites[line.A].City?.Realm;
            var b=railSites[line.B].City?.Realm;
            bool Pass(int from,int to)=>SettlementGround.RoadGrade(map,from,to)<=.105 &&
                SettlementGround.RoadEdge(map,from,to);
            bool Open(int tile,double x,double y,int previousTile)
            {
                if(tile<0 || map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge ||
                    !SettlementGround.DryWorkPoint(map,tile,x,y))return false;
                if(tile==previousTile)return true;
                var realm=boundWorld.RealmAt(tile);
                return realm==null || realm==a || realm==b;
            }
            // A very short visit to a third cell at a corner can fall between
            // probes. RoadEdge correctly rejects a diagonal step. Locate the
            // actual intervening cell on this arc and verify both edges. Do
            // not choose whichever neighbouring cell happens to be passable.
            bool CrossCorner(TownMapRoad.Leg leg,double lo,double hi,int from,int to)
            {
                if(Math.Abs(from/map.Width-to/map.Width)!=1 || from%map.Width==to%map.Width)return false;
                for(int scan=0;scan<16;scan++)
                {
                    double t=(lo+hi)*.5;
                    var sample=leg.At(t);
                    double x=PlanetCoordinateSystem.MapU(sample)*map.Width;
                    double y=PlanetCoordinateSystem.MapV(sample)*map.Height;
                    int via=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                    if(via==from){lo=t;continue;}
                    if(via==to){hi=t;continue;}
                    return Open(via,x,y,from) && Pass(from,via) && Pass(via,to);
                }
                return false;
            }
            int previous=-1;
            for(int j=1;j<points.Length;j++)
            {
                var leg=new TownMapRoad.Leg(points[j-1],points[j],0);
                int n=Math.Max(1,(int)Math.Ceiling(leg.Angle/(angle*Math.Min(.062,.132*PassengerScale))));
                for(int i=j==1?0:1;i<=n;i++)
                {
                    var p=leg.At((double)i/n);
                    double x=PlanetCoordinateSystem.MapU(p)*map.Width;
                    double y=PlanetCoordinateSystem.MapV(p)*map.Height;
                    int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                    if(!Open(tile,x,y,previous))return false;
                    if(tile==previous)continue;
                    if(previous>=0 && !Pass(previous,tile) &&
                        !CrossCorner(leg,(double)(i-1)/n,(double)i/n,previous,tile))return false;
                    previous=tile;
                }
            }
            return true;
        }

        // Replace a staircase of cardinal cells by a small number of verified
        // chords. Keep the actual platform axis at either end, and never cut
        // a corner over a wet inlet or an unauthorised land frontier.
        void EasePassengerTrace(IntercityRailLink line,List<PlanetLocation> way,bool head,bool tail)
        {
            if(boundWorld==null || way.Count<3)return;
            int end=way.Count-(tail?2:1);
            for(int i=head?1:0;i<end-1;i++)
            {
                int last=Math.Min(end,i+6);
                while(last>i+1)
                {
                    var chord=new TownMapRoad.Leg(way[i],way[last],0);
                    if(chord.Angle>angle*.32 && chord.Angle<angle*6.24 && Fits(i,last,chord))
                    {
                        way.RemoveRange(i+1,last-i-1);
                        end-=last-i-1;
                        break;
                    }
                    last--;
                }
            }

            bool Fits(int first,int last,TownMapRoad.Leg chord)
            {
                int realmA=railSites[line.A].City?.Realm?.Id??-1;
                int realmB=railSites[line.B].City?.Realm?.Id??-1;
                for(int i=first+1;i<last;i++)
                {
                    var corresponding=chord.At((i-first)/(double)(last-first));
                    if(Separation(corresponding,way[i])>angle*1.75)return false;
                }
                int previous=-1;
                int n=Math.Max(2,(int)Math.Ceiling(chord.Angle/(angle*Math.Min(.083,.132*PassengerScale))));
                for(int i=0;i<=n;i++)
                {
                    var p=chord.At((double)i/n);
                    double x=PlanetCoordinateSystem.MapU(p)*map.Width;
                    double y=PlanetCoordinateSystem.MapV(p)*map.Height;
                    int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                    if(tile<0 || map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge ||
                        !SettlementGround.DryWorkPoint(map,tile,x,y))return false;
                    if(tile==previous)continue;
                    var owner=boundWorld.RealmAt(tile);
                    if(owner!=null && owner.Id!=realmA && owner.Id!=realmB)return false;
                    if(previous>=0 && SettlementGround.RoadGrade(map,previous,tile)>.105)return false;
                    previous=tile;
                }
                return true;
            }
        }

        // A village between two stops gets a gradual low-curvature deviation.
        // No new crossing, steeper slope, third-country transit or new right of
        // way through a planted field may be invented by this map projection.
        bool TryPassengerBypass(IntercityRailLink line,List<PlanetLocation> way,TownSite town,CityStreetAccess access)
        {
            double unit=angle/town.Scale;
            double clear=unit*.083*PassengerScale+.39;
            double zone=(access.ObstacleRadius+clear)*town.Scale;
            int first=-1,last=-1;
            for(int i=1;i<way.Count;i++)
            {
                if(Separation(town.Location,way[i])>zone+Separation(way[i-1],way[i]))continue;
                var a=RailLocal(town,way[i-1]);
                var b=RailLocal(town,way[i]);
                if(!Blocked(a,b))continue;
                if(first<0)first=i-1;
                last=i;
            }
            if(boundWorld==null || first<=0 || last>=way.Count-1 || last-first>6)return false;
            first--;last++;
            var start=RailLocal(town,way[first]);
            var end=RailLocal(town,way[last]);
            var direction=(end-start).Normalized;
            double span=(end-start).Length;
            if(span<1.1*unit || span>9*unit || Blocked(start,start) || Blocked(end,end))return false;
            // Preserve the approach to an existing bridge, its bank seats and
            // every part of the route that the planner paid to cross water.
            for(int i=first;i<=last;i++)
            {
                int t=Tile(way[i]);
                if(t<0 || map.Water[t]!=WaterKind.Land || map.Buildings[t]==Structure.Bridge)return false;
            }
            double preferred=CityPoint.Dot(start,direction.Perp)>=0?1:-1;
            var candidate=new CityPoint[9];
            var geography=new PlanetLocation[9];
            for(int trial=0;trial<=16;trial++)
            {
                int radius=(trial+1)/2;
                double shift=radius*.139*unit*preferred*(trial%2==0?-1:1);
                if(Math.Abs(shift)>span*.42)break;
                candidate[0]=start;
                bool ok=true;
                for(int s=1;s<=8;s++)
                {
                    double t=s*.125;
                    double bell=.5-.5*Math.Cos(t*Math.PI*2);
                    candidate[s]=CityPoint.Lerp(start,end,t)+direction.Perp*(shift*bell);
                    if(Blocked(candidate[s-1],candidate[s])){ok=false;break;}
                }
                if(!ok)continue;

                for(int j=0;j<9;j++)geography[j]=RailGeo(town,candidate[j]);
                foreach(var other in railTowns)
                {
                    if(other.site==town || Separation(other.site.Location,town.Location)>
                        zone+span*town.Scale+other.access.ObstacleRadius*other.site.Scale)continue;
                    var p=RailLocal(other.site,geography[0]);
                    double margin=angle*.083*PassengerScale/other.site.Scale+.39;
                    for(int j=1;j<9;j++)
                    {
                        var q=RailLocal(other.site,geography[j]);
                        if(other.access.RoadObstacle(p,q,margin)!=null || other.access.Curtains?.Blocked(p,q,margin)==true)
                        {ok=false;break;}
                        p=q;
                    }
                    if(!ok)break;
                }
                if(!ok || !DryCurve())continue;
                way.RemoveRange(first+1,last-first-1);
                for(int i=1;i<=7;i++)way.Insert(first+i,geography[i]);
                return true;
            }
            return false;

            int Tile(PlanetLocation p)=>FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(p)*map.Width,
                PlanetCoordinateSystem.MapV(p)*map.Height,map.Width,map.Height);
            bool Blocked(CityPoint x,CityPoint y)=>access.RoadObstacle(x,y,clear)!=null ||
                access.Curtains?.Blocked(x,y,clear)==true;
            bool DryCurve()
            {
                int prior=-1;
                for(int i=1;i<9;i++)
                {
                    var u=candidate[i-1];var v=candidate[i];
                    int count=Math.Max(2,(int)Math.Ceiling((v-u).Length/Math.Min(unit*.065,7.5)));
                    var side=(v-u).Normalized.Perp*(unit*.045*PassengerScale);
                    for(int j=i==1?0:1;j<=count;j++)
                    {
                        var p=CityPoint.Lerp(u,v,j/(double)count);
                        for(int k=-1;k<=1;k++)
                        {
                            var q=RailGeo(town,p+side*k);
                            double x=PlanetCoordinateSystem.MapU(q)*map.Width;
                            double y=PlanetCoordinateSystem.MapV(q)*map.Height;
                            int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                            if(tile<0 || map.Water[tile]!=WaterKind.Land ||
                                map.Buildings[tile]==Structure.Bridge ||
                                !SettlementGround.DryWorkPoint(map,tile,x,y))return false;
                            var realm=boundWorld.RealmAt(tile);
                            if(realm!=null && realm!=railSites[line.A].City?.Realm && realm!=railSites[line.B].City?.Realm)return false;
                            if(k!=0 || prior==tile)continue;
                            if(prior>=0 && (SettlementGround.RoadGrade(map,prior,tile)>.105 ||
                                !SettlementGround.RoadEdge(map,prior,tile)))return false;
                            prior=tile;
                        }
                    }
                }
                return true;
            }
        }
    }
}
