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
            if(left?.Covered==false && right?.Covered==false && line.Tiles.Count<=16 &&
                (LinkNearbyPlatforms(line,way,left,right,true) ||
                    LinkNearbyPlatforms(line,way,left,right,false)))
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
                int direction=throat.ExitDirection(aim);
                double along=CityPoint.Dot(heading,throat.Axis);
                double reach=Math.Min(Math.Max(26,Math.Abs(along)*.76),Math.Min(heading.Length*.48,
                    Math.Min(178,direction>0?throat.PositiveReach:throat.NegativeReach)));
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
            entry.Bypasses+=EaseRailReversals(line,way,head,tail);
            return way.ToArray();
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

        // Adjacent cities may be only a few cells apart. Their surveyed stops
        // can be well off both city-centre cells, so retaining those centres as
        // waypoints would double back through houses and produce several tiny
        // tunnel openings. Fit one curve between the actual platform tangents.
        bool LinkNearbyPlatforms(IntercityRailLink line,List<PlanetLocation> way,
            CityRailTerminal a,CityRailTerminal b,bool junction)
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
            bool positive=a.ExitDirection(RegionalPassengerService.Approach(from,map,line))>0;
            bool negative=b.ExitDirection(RegionalPassengerService.Approach(to,map,line))<0;
            if(!positive)head*= -1;
            if(!negative)tail*= -1;
            // A through service and a diverging service can leave by the
            // same end of a terminal. Allow a broad turn beyond its switch.
            // A strict forward-only projection forced the branch to return
            // via the old central city cell and left a kink at the station.
            if(CityPoint.Dot(head,along)<-.64 || CityPoint.Dot(tail,along)<-.64)return false;
            double reachA=positive?a.PositiveReach:a.NegativeReach;
            double reachB=(negative?b.NegativeReach:b.PositiveReach)*to.Scale/from.Scale;
            double share=Math.Min(1,distance*.71/(reachA+reachB));
            double sharedA=junction?SharedPassengerLead(line,from,a,positive):0;
            double sharedB=junction?SharedPassengerLead(line,to,b,!negative):0;
            if(junction && sharedA==0 && sharedB==0)return false;
            if(sharedA>distance+unit*.75 || sharedB*to.Scale/from.Scale>distance+unit*.75)return false;
            var start=p+head*(sharedA>0?sharedA:Math.Max(6,(reachA-1)*share));
            var end=q-tail*Math.Max(6,(reachB-to.Scale/from.Scale)*share);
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
            var chord=(end-start).Normalized;
            // A cubic whose control points both face back along the chord
            // can make a cusp immediately outside a common throat. Join two
            // circular arcs by their common tangent instead. Keep this small
            // search off the ordinary, forward facing station path.
            if(junction || Math.Min(CityPoint.Dot(head,chord),CityPoint.Dot(tail,chord))<.18)
            {
                for(int trial=0;trial<(junction?6:5);trial++)
                {
                    double radius=unit*(junction?.466-.041*trial:.46+.066*((trial+1)/2)*(trial%2==0?1:-1));
                    if(!TangentRoute(start,end,head,tail,radius,unit,from,way[0],way[way.Count-1],
                        out var turn,out double extra,junction))continue;
                    Score(turn,extra*.15+unit*unit*.066/radius);
                }
                if(found)return true;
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
                bool underground=false;
                for(int i=1;i<candidate.Length;i++)
                {
                    bool covered=false;
                    foreach(var (town,access) in railTowns)
                    {
                        bool seat=town==from || town==to;
                        var x=RailLocal(town,candidate[i-1]);
                        var y=RailLocal(town,candidate[i]);
                        double w=angle*(seat?.04:.068)/town.Scale+.14;
                        if(access.Parcels.Blocked(x,y,w) || access.Curtains?.Blocked(x,y,w)==true ||
                            access.Crops?.Blocked(x,y,w+CityLayout.FieldVerge)==true){covered=true;break;}
                    }
                    if(covered)
                    {
                        penalty+=Separation(candidate[i-1],candidate[i])/from.Scale;
                        if(!underground)penalty+=unit*.75;
                    }
                    underground=covered;
                    if(penalty>=best)return;
                }
                if(penalty>=best || !ContinuousDryRail(line,candidate))return;
                best=penalty;
                way.Clear();way.AddRange(candidate);found=true;
            }
        }

        static bool TangentRoute(CityPoint a,CityPoint b,CityPoint head,CityPoint tail,double r,double unit,
            TownSite chart,PlanetLocation origin,PlanetLocation destination,out PlanetLocation[] path,out double extra,
            bool returnBend=false)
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
                    if(Math.Abs(headTurn)+Math.Abs(tailTurn)>4.42)continue;
                }
                else if(s*headTurn<0 || t*tailTurn<0 || Math.Abs(headTurn)>2.68 || Math.Abs(tailTurn)>2.68)continue;
                var enter=left-tangent.Perp*(s*r);
                var leave=right-tangent.Perp*(t*r);
                double distance=CityPoint.Distance(enter,leave);
                double added=(Math.Abs(headTurn)+Math.Abs(tailTurn))*r+distance-CityPoint.Distance(a,b);
                if(added>=extra || added>CityPoint.Distance(a,b)*.47+(returnBend?unit*1.53:0))continue;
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
            var a=railSites[line.A].City?.Realm;
            var b=railSites[line.B].City?.Realm;
            int previous=-1;
            for(int j=1;j<points.Length;j++)
            {
                var leg=new TownMapRoad.Leg(points[j-1],points[j],0);
                int n=Math.Max(1,(int)Math.Ceiling(leg.Angle/(angle*.062)));
                for(int i=j==1?0:1;i<=n;i++)
                {
                    var p=leg.At((double)i/n);
                    double x=PlanetCoordinateSystem.MapU(p)*map.Width;
                    double y=PlanetCoordinateSystem.MapV(p)*map.Height;
                    int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                    if(tile<0 || map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge ||
                        !SettlementGround.DryWorkPoint(map,tile,x,y))return false;
                    if(tile==previous)continue;
                    var realm=boundWorld.RealmAt(tile);
                    if(realm!=null && realm!=a && realm!=b)return false;
                    if(previous>=0 && (SettlementGround.RoadGrade(map,previous,tile)>.105 ||
                        !SettlementGround.RoadEdge(map,previous,tile)))return false;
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
                int n=Math.Max(2,(int)Math.Ceiling(chord.Angle/(angle*.083)));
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
            double clear=unit*.083+.39;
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
                    double margin=angle*.083/other.site.Scale+.39;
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
                    int count=Math.Max(2,(int)Math.Ceiling((v-u).Length/(unit*.065)));
                    var side=(v-u).Normalized.Perp*(unit*.045);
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
