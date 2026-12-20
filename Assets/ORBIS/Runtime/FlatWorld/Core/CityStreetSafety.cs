using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetGraph
    {
        // A rail crossing is a split in the saved graph, not a street exit.
        internal int StreetDegree(int node)
        {
            int count=0;
            foreach(int id in Nodes[node].Edges)
                if(Edges[id].Alive && Edges[id].Class!=StreetClass.Rail)count++;
            return count;
        }

        // Measure from the actual opening along both arms of the avenue.
        // Bend samples, bridge seams and railway splits aren't intersections.
        bool LaneAccess(CityPoint p,int node,int edge)
        {
            if(node>=0)
            {
                foreach(int id in Nodes[node].Edges)
                {
                    var arm=Edges[id];
                    if(!arm.Alive)continue;
                    if(arm.Bridge || arm.Class>=StreetClass.Expressway || IsSlipArm(arm,node))return false;
                    if(arm.Class==StreetClass.Arterial &&
                       (StreetDegree(node)>2 || !Room(arm,arm.A==node?arm.B:arm.A)))return false;
                }
                return true;
            }
            if(edge<0)return true;
            var host=Edges[edge];
            if(host.Bridge || host.Class>=StreetClass.Expressway ||
               IsSlipArm(host,host.A) || IsSlipArm(host,host.B))return false;
            return host.Class!=StreetClass.Arterial || Room(host,host.A) && Room(host,host.B);

            bool Room(StreetEdge arm,int at)
            {
                double metres=CityPoint.Distance(p,P(at));
                while(metres<52-1e-7)
                {
                    int exits=StreetDegree(at);
                    if(exits!=2)return exits<3;
                    StreetEdge next=null;
                    foreach(int id in Nodes[at].Edges)
                        if(id!=arm.Id && Edges[id].Alive && Edges[id].Class==StreetClass.Arterial)
                        { next=Edges[id];break; }
                    if(next==null)return true;
                    at=next.A==at?next.B:next.A;
                    metres+=CityPoint.Distance(PA(next),PB(next));
                    arm=next;
                }
                return true;
            }
        }

        internal double ReachLength(StreetEdge arm,int node,out int end,List<int> chain=null)
        {
            double length=0;
            end=node;
            while(true)
            {
                chain?.Add(arm.Id);
                end=arm.A==end?arm.B:arm.A;
                length+=CityPoint.Distance(PA(arm),PB(arm));
                if(end==node || StreetDegree(end)!=2)break;
                StreetEdge next=null;
                foreach(int id in Nodes[end].Edges)
                    if(id!=arm.Id && Edges[id].Alive && Edges[id].Class==arm.Class)
                    { next=Edges[id];break; }
                if(next==null || next.Bridge!=arm.Bridge)break;
                arm=next;
            }
            return length;
        }

        public bool IsSignalApproach(StreetEdge arm,int node,CityLayout layout,List<CityPoint> squares=null)
        {
            if(arm.Class==StreetClass.Lane || arm.Class>=StreetClass.Expressway || arm.Bridge)return false;
            if(ReachLength(arm,node,out int end)>=65 || StreetDegree(end)!=1)return true;
            var tip=P(end);
            if(PassengerTerminal!=null && (CityPoint.Distance(tip,PassengerTerminal.Stop)<=25 ||
                CityPoint.Distance(tip,PassengerTerminal.Entrance)<=25))return true;
            foreach(var p in squares??SignalSquares(layout))if(CityPoint.Distance(tip,p)<=25)return true;
            return false;
        }

        public static List<CityPoint> SignalSquares(CityLayout layout)
        {
            var squares=new List<CityPoint>();
            void Consider(CityBuilding building)
            {
                if(building.Landmark!=CityLandmarkKind.None ||
                   building.Kind is CityBuildingKind.Palace or CityBuildingKind.TownCentre ||
                   building.Kind==CityBuildingKind.Market && building.Width*building.Depth>=300)
                    squares.Add(building.Centre);
            }
            foreach(var lot in layout.Lots)foreach(var b in lot.Buildings)Consider(b);
            foreach(var b in layout.Facilities)Consider(b);
            return squares;
        }

        // Continue along the straightest mutual pair, even across a real
        // four-way. Side roads must not inherit the avenue's stationing.
        internal StreetEdge AlongStreet(StreetEdge edge,int at)
        {
            StreetEdge Straight(StreetEdge arriving)
            {
                var axis=(P(at)-P(arriving.A==at?arriving.B:arriving.A)).Normalized;
                StreetEdge best=null;
                double score=StreetDegree(at)==2?-.34:.60;
                foreach(int id in Nodes[at].Edges)
                {
                    var e=Edges[id];
                    if(e==arriving || !e.Alive || e.Class!=arriving.Class)continue;
                    double alignment=CityPoint.Dot(axis,(P(e.A==at?e.B:e.A)-P(at)).Normalized);
                    if(alignment>score){score=alignment;best=e;}
                }
                return best;
            }
            var next=Straight(edge);
            return next!=null && Straight(next)==edge?next:null;
        }
    }

    // The curb survey is derived from a published layout. It is deliberately
    // absent from the V1 road payload and is recreated for a legacy sheet.
    public sealed class CityCrossingSurvey
    {
        readonly CityStreetGraph g;
        readonly CityLayout layout;
        readonly CityParcelIndex fronts;
        readonly List<CityPoint> nearby=new();

        public CityCrossingSurvey(CityStreetGraph graph,CityLayout layout,CityParcelIndex parcels=null)
        {
            g=graph;
            this.layout=layout;
            fronts=parcels??new CityParcelIndex();
            if(parcels!=null)return;
            foreach(var lot in layout.Lots)
                foreach(var b in lot.Buildings)
                    if(b.Kind!=CityBuildingKind.FishingBoat)fronts.Add(b.Footprint);
            foreach(var b in layout.Facilities)fronts.Add(b.Footprint);
        }

        // Follow this side for 45 m in either direction. In particular a
        // T on the inland kerb does not grant access to the river railing.
        public bool HasCrossingDestination(StreetEdge road,CityPoint centre,CityPoint normal)
        {
            double half=g.PavedHalfWidth(road.Class);
            return Visit(road.A) || Visit(road.B);

            bool Visit(int node)
            {
                var e=road;var from=centre;var outward=normal;
                double remaining=45;
                while(remaining>.0001)
                {
                    var target=g.P(node);
                    double span=(target-from).Length;
                    var tangent=(target-from).Normalized;
                    var to=span<=remaining?target:from+tangent*remaining;
                    if(Frontage(from,to,outward,half))return true;
                    if(span>remaining)break;
                    remaining-=span;
                    var through=g.AlongStreet(e,node);
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var arm=g.Edges[id];
                        if(!arm.Alive || arm==e || arm==through || arm.Class>=StreetClass.Expressway)continue;
                        var offset=g.P(arm.A==node?arm.B:arm.A)-target;
                        if(CityPoint.Dot(outward,offset)>half-.25)return true;
                    }
                    if(through==null || through==road)break;
                    node=through.A==node?through.B:through.A;
                    var turn=(g.P(node)-target).Normalized.Perp;
                    outward=turn*(CityPoint.Dot(tangent.Perp,outward)>=0?1:-1);
                    e=through;from=target;
                }
                return false;
            }
        }

        bool Frontage(CityPoint a,CityPoint b,CityPoint outwards,double half)
        {
            foreach(var spine in layout.Greenways)
                if(spine.Length>1 && CityGeometry.SegmentDistance(spine[0],a,b,out _)<.15 &&
                    CityPoint.Dot(outwards,spine[1]-spine[0])>half-.25)return true;
            var start=a+outwards*half;
            var end=b+outwards*half;
            if(g.PassengerTerminal!=null &&
                CityGeometry.SegmentDistance(g.PassengerTerminal.Entrance,start,end,out _)<3)return true;
            // Cheap cell rejection before examining individual eaves. Test
            // the access spur too: a roof across a creek is not a doorway.
            const double setback=14;
            if(!fronts.Blocked(start,end,setback))return false;
            var mid=(start+end)*.5;
            fronts.NearbyEaves(mid,(start-end).Length*.5+setback,nearby);
            foreach(var delta in nearby)
            {
                var door=mid+delta;
                if(CityPoint.Dot(delta,outwards)<-.12 ||
                   CityGeometry.SegmentDistance(door,start,end,out double t)>setback)continue;
                var at=CityPoint.Lerp(start,end,t);
                if(Math.Abs(CityPoint.Cross(door-at,outwards))>.5)continue;
                bool dry=true;
                int steps=Math.Max(1,(int)Math.Ceiling((door-at).Length/1.2));
                for(int i=0;i<=steps;i++)
                {
                    var p=CityPoint.Lerp(at,door,(double)i/steps);
                    if((g.Survey?.IsWater(p.X,p.Y)??g.Water(p.X,p.Y)) ||
                       g.Survey?.IsSteep(p.X,p.Y)==true){dry=false;break;}
                }
                if(dry)return true;
            }
            return false;
        }
    }

    public sealed class CityCrossingSpacing
    {
        readonly CityStreetGraph g;
        readonly Dictionary<int,List<double>> occupied=new();
        public CityCrossingSpacing(CityStreetGraph graph){g=graph;}

        // Measure metres around the ring seam as well as through T mouths
        // and four-way joints. Stop at the first dissimilar street or once
        // the local exclusion window has been consumed.
        public bool TryAdd(StreetEdge edge,CityPoint centre,double from=0,double to=0)
        {
            double gap=edge.Class==StreetClass.Street?32:60;
            CityGeometry.SegmentDistance(centre,g.PA(edge),g.PB(edge),out double t);
            double length=from==to?(g.PB(edge)-g.PA(edge)).Length:Math.Abs(to-from);
            double station=length*t;
            occupied.TryGetValue(edge.Id,out var list);
            if(list!=null)foreach(double s in list)if(Math.Abs(station-s)<gap-1e-6)return false;
            if(Near(edge.A,station) || Near(edge.B,length-station))return false;
            if(list==null)occupied[edge.Id]=list=new List<double>(2);
            list.Add(station);
            return true;

            bool Near(int at,double travelled)
            {
                var e=edge;
                while(travelled<gap-1e-6)
                {
                    e=g.AlongStreet(e,at);
                    if(e==null)break;
                    double span=(g.PB(e)-g.PA(e)).Length;
                    if(occupied.TryGetValue(e.Id,out var others))
                        foreach(var s in others)
                            if(travelled+(e.A==at?s:span-s)<gap-1e-6)return true;
                    if(e==edge || span<1e-6)break;
                    travelled+=span;
                    at=e.A==at?e.B:e.A;
                }
                return false;
            }
        }
    }
}
