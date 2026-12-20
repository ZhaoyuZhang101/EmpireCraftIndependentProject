using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        const double WardReach=152;

        // A row of houses can survive on a single clipped cross street.
        // Give it one public access, preserving its yards, the old street
        // centre lines and all municipal limits. Joining components cannot
        // enclose a new block or require an existing lot to be subdivided.
        int ConnectOccupiedWards(CityGrowth city,CityParcelIndex property,int[] district,int main,bool draft)
        {
            if(city.Site.Terrain==null || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            var g=city.Graph;
            var addresses=new CityParcelIndex();
            var lots=new CityParcelIndex();
            var protectedGround=new CityParcelIndex();
            foreach(var lot in Lots)
            {
                if(lot.Outline?.Count>=3)
                {
                    var shape=lot.Outline.ToArray();
                    lots.Add(shape);
                    if(lot.Zone is CityZone.Park or CityZone.Palace or CityZone.Field)protectedGround.Add(shape);
                }
                foreach(var b in lot.Buildings)
                    if(b.Kind!=CityBuildingKind.FishingBoat)addresses.Add(b.Footprint);
            }
            foreach(var b in Facilities)
                if(b.Kind!=CityBuildingKind.FishingBoat)addresses.Add(b.Footprint);
            var pending=new List<List<int>>();
            var streets=new Dictionary<int,List<int>>();
            for(int n=0;n<district.Length;n++)
            {
                int id=district[n];
                if(id==main || id==0)continue;
                if(!streets.TryGetValue(id,out var group))
                {
                    streets[id]=group=new List<int>();
                    pending.Add(group);
                }
                group.Add(n);
            }

            // Before sale, an isolated grid can use the same clearance
            // survey as an occupied block. Never withdraw a published
            // street, a foundation, a rail connection or a bridge.
            if(draft)pending.RemoveAll(group=>!Proposed(group));
            bool Proposed(List<int> group)
            {
                foreach(int n in group)
                foreach(int id in g.Nodes[n].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive)continue;
                    if(e.Era<4 || e.Born!=g.Generation || e.Bridge ||
                       e.Class==StreetClass.Rail || e.Class==StreetClass.Trunk)return false;
                    if(e.A!=n)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    double width=g.PavedHalfWidth(e.Class)+1;
                    if(city.RimReserved(a,b,width,null,null,this) || g.GateApproaches?.Contains(e.Id)==true ||
                       CityGeometry.SegmentDistance(city.Site.Centre,a,b,out _)<32 ||
                       city.Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,width)))
                        return false;
                }
                return true;
            }

            // Try the next block again if we just opened its closest street.
            // Node IDs added by a new T always belong to the main network.
            int joins=0;
            bool linked;
            do
            {
                linked=false;
                foreach(var group in pending)
                {
                    if(group.Count==0)continue;
                    double reach=draft?WardReach+28:AccessReach(group);
                    if(reach==0 || !Join(group,reach))continue;
                    foreach(int n in group)district[n]=main;
                    group.Clear();
                    linked=true;joins++;
                }
            }while(linked && joins<pending.Count);
            // An unconnected drawing is not a usable building plot. Leave
            // it for a later survey before any frontage has been assigned.
            if(draft)
                foreach(var group in pending)
                {
                    city.DeferIslandQuay(group);
                    foreach(int n in group)
                    foreach(int id in g.Nodes[n].Edges)g.Edges[id].Alive=false;
                }
            return joins;

            double AccessReach(List<int> group)
            {
                bool oldApproach=city.Station.HasValue;
                bool nearStation=false;
                foreach(int n in group)
                foreach(int id in g.Nodes[n].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.A!=n || e.Class==StreetClass.Rail)continue;
                    if(e.Era>1 || e.Class!=StreetClass.Lane || e.Bridge)oldApproach=false;
                    // Count homes on the outside of a bypass as well.
                    // Join still admits only ordinary street junctions.
                    if(e.Bridge)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(addresses.Blocked(a,b,g.PavedHalfWidth(e.Class)+11))
                    {
                        // An industrial frontage can stop a little over a
                        // block from the occupied ring. Allow a single short
                        // row its missing approach across both dry setbacks.
                        // The full land, shoulder and angular checks below
                        // still apply to every metre of the connection.
                        bool row=group.Count==2 && e.Era==4 && e.Class==StreetClass.Street &&
                            (a-b).Length<=65;
                        return row?WardReach+28:WardReach;
                    }
                    if(oldApproach && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<57)nearStation=true;
                }
                // For an old service lane beside the station, only bridge
                // the verge. A station radius cannot justify a new street.
                return oldApproach && nearStation ? 2*g.PavedHalfWidth(StreetClass.Arterial) : 0;
            }

            bool Join(List<int> group,double reach)
            {
                // Stay within a city block. Prefer to continue an existing
                // alignment or meet the side of a road at a right angle.
                double best=double.PositiveInfinity;
                var from=default(CityPoint);var to=default(CityPoint);
                StreetEdge receiving=null;
                int source=-1,target=-1;
                foreach(int n in group)
                    if(g.Degree(n)<=2)Explore(g.P(n),n,null);
                // Parallel streets with occupied corners have no free end.
                // Prefer established junctions, then try a tee between them.
                if(best>24)
                foreach(int n in group)
                foreach(int id in g.Nodes[n].Edges)
                {
                    var road=g.Edges[id];
                    if(!road.Alive || road.A!=n || road.Bridge || road.Class>=StreetClass.Expressway)continue;
                    var x=g.PA(road);var y=g.PB(road);
                    double len=(y-x).Length;
                    if(len<32)continue;
                    Explore((x+y)*.5,-1,road);
                    if(len>=72)
                    {
                        Explore(CityPoint.Lerp(x,y,.25),-1,road);
                        Explore(CityPoint.Lerp(x,y,.75),-1,road);
                    }
                }
                if(receiving==null)return false;
                // A real through street requires vehicle access on both
                // sides, enough room for a turning vehicle, and a second
                // survey including both sidewalks. A foot alley must not
                // become an abrupt dead end for a car or delivery truck.
                bool CarriesCars(int node)
                {
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var road=g.Edges[id];
                        if(road.Alive && !road.Bridge && road.Class>=StreetClass.Street &&
                           road.Class<=StreetClass.Trunk)return true;
                    }
                    return false;
                }
                var kind=StreetClass.Lane;
                if(source>=0 && (to-from).Length>=18 && CarriesCars(source) &&
                    (target<0?receiving.Class>=StreetClass.Street:CarriesCars(target)))
                {
                    if(Clear(from,to,source,target,null,receiving,StreetClass.Street))kind=StreetClass.Street;
                    else if(target>=0 && RoundApproach())return true;
                }
                return g.Insert(from,to,kind,(byte)city.Era).Count>0;

                // An oblique approach can clear a bypass as a footpath
                // but clip its shoulder as a road. At two ordinary corners
                // use the existing axes to enter both junctions squarely.
                // Survey the entire curve before committing a single node.
                bool RoundApproach()
                {
                    double length=(to-from).Length;
                    if(length<72 || g.Degree(source)!=2 || g.Degree(target)!=2)return false;
                    var dir=(to-from).Normalized;
                    var u=Heading(source,dir);var v=Heading(target,dir*(-1));
                    if(u.Length==0 || v.Length==0)return false;
                    var p=from+u*(length*.4);var q=to+v*(length*.4);
                    var path=new CityPoint[7];
                    path[0]=from;
                    double distance=0;
                    for(int i=1;i<=6;i++)
                    {
                        double t=i/6d,s=1-t;
                        var a=path[i-1];
                        var b=path[i]=from*(s*s*s)+p*(3*s*s*t)+q*(3*s*t*t)+to*(t*t*t);
                        distance+=(b-a).Length;
                        if(distance>reach || CityPoint.Dot(b-a,dir)<=0 ||
                           i==1 && double.IsInfinity(AngleCost(source,(b-a).Normalized)) ||
                           i==6 && double.IsInfinity(AngleCost(target,(a-b).Normalized)) ||
                           i>=2 && CityBridgeAlignment.Radius(path[i-2],a,b)<24 ||
                           !Clear(a,b,i==1?source:-1,i==6?target:-1,null,null,StreetClass.Street))return false;
                    }
                    return g.JoinAvenues(path,StreetClass.Street,(byte)city.Era);
                }

                CityPoint Heading(int node,CityPoint toward)
                {
                    var heading=default(CityPoint);
                    double alignment=.85;
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || e.Class<StreetClass.Street)continue;
                        var axis=(g.P(node)-g.P(e.A==node?e.B:e.A)).Normalized;
                        Consider(axis);
                        Consider(CityPoint.Dot(axis.Perp,toward)>0?axis.Perp:axis.Perp*(-1));
                    }
                    return heading;
                    void Consider(CityPoint v)
                    {
                        double dot=CityPoint.Dot(v,toward);
                        if(dot<=alignment || double.IsInfinity(AngleCost(node,v)))return;
                        alignment=dot;heading=v;
                    }
                }

                void Explore(CityPoint a,int n,StreetEdge stem)
                {
                    foreach(int id in g.EdgesNear(a,a,Math.Min(reach,best)))
                    {
                        var e=g.Edges[id];
                        if(e.Bridge || e.Class>=StreetClass.Expressway ||
                           e.A<district.Length && district[e.A]!=main)continue;
                        var x=g.PA(e);var y=g.PB(e);
                        double gap=CityGeometry.SegmentDistance(a,x,y,out double t);
                        if(gap>reach || gap>=best)continue;
                        Offer(x,e.A);Offer(y,e.B);
                        var foot=CityPoint.Lerp(x,y,t);
                        // When the two paved widths already touch, the
                        // new edge is entirely inside a junction. Short
                        // facets along a curve need their own T node too.
                        double berth=gap<=g.PavedHalfWidth(e.Class)+g.PavedHalfWidth(StreetClass.Lane)
                            ? CityStreetGraph.NodeEps*8 : Math.Min(8,g.PavedHalfWidth(e.Class));
                        if((foot-x).Length>=berth && (foot-y).Length>=berth)Offer(foot,-1);

                        void Offer(CityPoint b,int node)
                        {
                            var v=b-a;double len=v.Length;
                            if(len<CityStreetGraph.NodeEps*4 || len>reach || len>=best)return;
                            var u=v.Normalized;
                            double turn;
                            if(stem==null)turn=AngleCost(n,u);
                            else
                            {
                                double tangent=Math.Abs(CityPoint.Dot((g.PB(stem)-g.PA(stem)).Normalized,u));
                                if(tangent>.52)return;
                                turn=24+24*tangent;
                            }
                            if(node>=0)turn+=AngleCost(node,u*(-1));
                            double score=len+turn;
                            if(score>=best || !Clear(a,b,n,node,stem,e))return;
                            best=score;from=a;to=b;
                            source=n;target=node;receiving=e;
                        }
                    }
                }
            }

            double AngleCost(int node,CityPoint toward)
            {
                if(g.Degree(node)>3)return double.PositiveInfinity;
                double cost=double.PositiveInfinity;
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive)continue;
                    if(e.Bridge || e.Class>=StreetClass.Expressway)return double.PositiveInfinity;
                    var axis=(g.P(e.A==node?e.B:e.A)-g.P(node)).Normalized;
                    double dot=CityPoint.Dot(toward,axis);
                    if(dot>.48)return double.PositiveInfinity;
                    cost=Math.Min(cost,Math.Min(16+24*Math.Abs(dot),58*(1+dot)));
                }
                return cost;
            }

            bool Clear(CityPoint a,CityPoint b,int start,int finish,StreetEdge stem,StreetEdge street,
                StreetClass kind=StreetClass.Lane)
            {
                double half=g.PavedHalfWidth(kind)+.36;
                // An old plot outline can extend into a newer paved
                // turning head. Link the two centre lines only if the
                // connector and its kerbs fit wholly inside that head.
                // Occupied footprints and public grounds remain reserved.
                bool WithinApron()
                {
                    if(start<0 || kind!=StreetClass.Lane || g.Degree(start)!=1 ||
                       protectedGround.Blocked(a,b,half))return false;
                    foreach(int id in g.Nodes[start].Edges)
                    {
                        var arm=g.Edges[id];
                        if(arm.Alive && !arm.Bridge && arm.Class<StreetClass.Expressway &&
                           (b-a).Length+half<=g.PavedHalfWidth(arm.Class))return true;
                    }
                    return false;
                }
                if(draft && city.Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,half)))
                    return false;
                if(property.Blocked(a,b,half) || lots.Blocked(a,b,half) && !WithinApron() ||
                   g.Reserves?.Blocked(a,b,half)==true || heritageIndex?.Blocked(a,b,half)==true ||
                   city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<30)return false;
                foreach(int id in g.EdgesNear(a,b,half+18))
                {
                    var e=g.Edges[id];
                    if(e==street || e==stem || e.A==start || e.B==start || e.A==finish || e.B==finish)continue;
                    var x=g.PA(e);var y=g.PB(e);
                    double clearance=half+g.PavedHalfWidth(e.Class);
                    if(CityGeometry.Intersect(a,b,x,y,out _,out _))return false;
                    if(CityGeometry.SegmentDistance(a,x,y,out _)>=clearance &&
                       CityGeometry.SegmentDistance(b,x,y,out _)>=clearance &&
                       CityGeometry.SegmentDistance(x,a,b,out _)>=clearance &&
                       CityGeometry.SegmentDistance(y,a,b,out _)>=clearance)continue;
                    // A curve must clear every unrelated edge without
                    // borrowing a neighbouring junction's paved apron.
                    if(street==null)return false;
                    // A narrow lane can end completely under the
                    // widened ring. Its final metres retrace existing
                    // pavement, including the mouth of the next street.
                    if(!e.Bridge && e.Class<=StreetClass.Arterial && street.Class<=StreetClass.Arterial &&
                       (b-a).Length+half<=g.PavedHalfWidth(street.Class) &&
                       (e.A>=district.Length || district[e.A]==main))continue;
                    // Both widths are already paved. Adjacent pieces
                    // of this same kerb may overlap the junction apron.
                    // A rail, bridge, crossing or independent street cannot.
                    if(!e.Bridge && e.Class==street.Class && e.Era==street.Era &&
                       (street.A==e.A || street.A==e.B || street.B==e.A || street.B==e.B) &&
                       (b-a).Length<=clearance && CityGeometry.SegmentDistance(b,x,y,out _)<=clearance)continue;
                    // The kerb around a bend can be several short segments
                    // wide. Only allow a neighbouring segment on this same
                    // frontage, and only in the throat of the junction.
                    if(e.Bridge || e.Class!=street.Class || e.Era!=street.Era ||
                       !(finish>=0 ? g.Connected(finish,e.A) || g.Connected(finish,e.B) :
                           street.A==e.A || street.A==e.B || street.B==e.A || street.B==e.B) ||
                       Math.Abs(CityPoint.Dot((y-x).Normalized,(b-a).Normalized))>.52 ||
                       CityGeometry.SegmentDistance(b,x,y,out _)>=clearance ||
                       CityGeometry.SegmentDistance(a,x,y,out _)<clearance)return false;
                    var limit=b+(a-b).Normalized*Math.Min(clearance*1.6,(b-a).Length);
                    if(CityGeometry.SegmentDistance(limit,x,y,out _)<clearance ||
                       CityGeometry.SegmentDistance(x,a,limit,out _)<clearance ||
                       CityGeometry.SegmentDistance(y,a,limit,out _)<clearance)return false;
                }
                if(!CityAvenueConnections.DryShoulders(g,a,b,kind))return false;
                var side=(b-a).Normalized.Perp*(half*.5);
                int steps=(int)Math.Ceiling((b-a).Length);
                var survey=(g.Survey as ICityRoadSurvey)?.StreetGround;
                var region=city.Site.Terrain as ICityGroundLimits;
                for(int i=0;i<=steps;i++)
                for(int j=-2;j<=2;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/steps)+side*j;
                    if(!city.Field.Inside(p) || !Dry(g.Survey,p) ||
                       region!=null && region!=g.Survey && !Dry(region,p) ||
                       survey!=null && survey!=g.Survey && !Dry(survey,p))return false;
                }
                return true;
            }

            bool Dry(ICityGroundLimits ground,CityPoint p)=>!ground.StopRoad(p.X,p.Y) &&
                !ground.IsWater(p.X,p.Y) && !ground.IsSteep(p.X,p.Y);
        }
    }
}
