using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CitySite
    {
        // Null for the standalone historical scenarios. A campaign supplies
        // the surveyed directions; an empty set means no main-line service.
        public CityPoint[] PassengerCorridors;
#if UNITY_EDITOR
        // Optional inputs for a previously surveyed station. The player
        // always chooses its site from the generated streets below.
        public (byte[] Streets,CityPoint Crossing,CityPoint Outward,double Offset,bool Hall)? ArchivedRailPlot;
#endif
    }

#if UNITY_EDITOR
    public sealed partial class CityStreetGraph
    {
        internal void ReadBeforeRail(byte[] data)
        {
            var survey=Decode(data);
            if(survey.Edges.Exists(e=>e.Class==StreetClass.Rail))
                throw new ArgumentException("pre-rail street survey contains track");
            Nodes.Clear();Edges.Clear();nodeCells.Clear();edgeCells.Clear();
            Nodes.AddRange(survey.Nodes);Edges.AddRange(survey.Edges);
            foreach(var p in survey.nodeCells)nodeCells.Add(p.Key,p.Value);
            foreach(var p in survey.edgeCells)edgeCells.Add(p.Key,p.Value);
        }
    }
#endif

    // A surveyed city plot. Crossing is the centre of a pre-existing public
    // street, Stop is where the train and both platform doors actually stop.
    // All distances are city metres, regardless of atlas magnification.
    public sealed class CityRailTerminal
    {
        public readonly CityPoint Crossing,Stop,Axis,Outward,Entrance;
        public readonly double Offset;
        public readonly bool Hall,Covered;
        public CityPoint[] Plot {get;private set;}
        public readonly CityPoint[] Walk;
        public bool Square {get;private set;}
        // Distances along either side of the station from the stopping point.
        // These belong to the plan, including when only the far sheet is kept.
        public double PositiveReach {get;internal set;}
        public double NegativeReach {get;internal set;}
        // The street graph owns only the straight before the first rounded
        // turnout. Keep the longer, surveyed control tangent for the regional
        // curve without reserving a second track through the rest of town.
        public const double MaxTurnout=178;
        public const double StraightLead=MaxTurnout*(1-FlatPhysicalTrees.CornerTrim);
        public double PositiveTangent {get;internal set;}
        public double NegativeTangent {get;internal set;}
        public bool PositiveTerminus {get;internal set;}
        public bool NegativeTerminus {get;internal set;}
        internal CityRailTerminal(CityPoint street,CityPoint outward,double offset,bool hall)
        {
            Crossing=street; Outward=outward; Axis=outward.Perp;
            Offset=offset; Stop=street+Axis*offset; Hall=hall;
            Entrance=street-Outward*3.09;
            double width=hall?15.5:5.6;
            Plot=CityGeometry.Quad(Stop-outward*(width*.5),Axis,18.62,width*.5);
            Walk=CityGeometry.Quad(Entrance+Axis*(offset*.5),Axis,Math.Abs(offset)*.5,1.68);
        }

        // A narrow street above a tunnel only reserves the head of its
        // stairwell. No surface railway, crossing or fictitious siding.
        internal CityRailTerminal(CityPoint kerb,CityPoint outward)
        {
            Entrance=kerb;
            Outward=outward; Axis=outward.Perp;
            Stop=Crossing=kerb+outward*2.34;
            Covered=true;
            Plot=CityGeometry.Quad(Stop,Axis,2.87,1.94);
            Walk=CityGeometry.Quad(kerb+outward*.32,Axis,1.47,.52);
        }

        // Keep the stairwell and the train stop fixed if road finishing
        // narrows the street. Only the pavement between kerb and landing grows.
        internal CityRailTerminal(CityRailTerminal original,CityPoint kerb)
        {
            Covered=true;Stop=Crossing=original.Stop;
            Axis=original.Axis;Outward=original.Outward;Plot=original.Plot;
            Entrance=kerb;
            var landing=Stop-Outward*1.70;
            Walk=CityGeometry.Quad((landing+kerb)*.5,Axis,1.47,(landing-kerb).Length*.5+.20);
        }

        // Reserve the public forecourt as part of the original station plot.
        // Later infill, fields and new streets all see the same larger polygon.
        internal void IncludeSquare(CityPoint[] outline){Plot=outline;Square=true;}

        // The platform, the main-line curve and the scheduled departure use
        // the very same turnout, even when a curved route doubles back later.
        public int ExitDirection(CityPoint approach)
        {
            if(PositiveTerminus!=NegativeTerminus)return PositiveTerminus?-1:1;
            return CityPoint.Dot(approach-Stop,Axis)>=0?1:-1;
        }

        // A survey is immutable after publication. The worker can reissue
        // the very same station as a different object on a new street sheet.
        // Compare only inputs to the railway curve. Parcels, forecourt and
        // sidewalks are checked separately when reprinting the surface mask.
        public static bool SameApproach(CityRailTerminal a,CityRailTerminal b) =>
            ReferenceEquals(a,b) || a!=null && b!=null && a.Covered==b.Covered &&
            a.Stop.Equals(b.Stop) && a.Axis.Equals(b.Axis) &&
            a.PositiveReach==b.PositiveReach && a.NegativeReach==b.NegativeReach &&
            a.PositiveTangent==b.PositiveTangent && a.NegativeTangent==b.NegativeTangent &&
            a.PositiveTerminus==b.PositiveTerminus && a.NegativeTerminus==b.NegativeTerminus;

        // Rank competing neighbourhood links in metres. The first part
        // of a through line needs room to curve away from the station.
        // Keep this deterministic when trains, tiles or portals are culled.
        // A legal crossing can still win if the coast leaves no better route.
        public double RoadApproachCost(CityPoint a,CityPoint b,double roadHalf)
        {
            if(Covered || NegativeTerminus && PositiveTerminus)return 0;
            var delta=b-a;
            double length=delta.Length;
            if(length<.1)return 0;
            double along=CityPoint.Dot(delta,Axis);
            double alignment=Math.Abs(along)/length;
            if(alignment<=.62)return 0;
            double first=CityPoint.Dot(a-Stop,Axis);
            double last=first+along;
            double lo=Math.Min(first,last),hi=Math.Max(first,last);
            // Use the final 24m of track and one coach pair beyond the
            // throat. Only the part alongside this road contributes.
            double cost=0;
            if(!PositiveTerminus)cost=Penalty(PositiveReach-24,PositiveReach+48);
            if(!NegativeTerminus)cost=Math.Max(cost,Penalty(-NegativeReach-48,-NegativeReach+24));
            return cost;

            double Penalty(double start,double end)
            {
                double l=Math.Max(lo,start),r=Math.Min(hi,end);
                if(r<=l)return 0;
                double side=CityPoint.Dot(a-Stop,Outward);
                double slope=CityPoint.Dot(delta,Outward)/along;
                // Give a parallel road a verge and turning clearance.
                double separation=Math.Abs(side+((l+r)*.5-first)*slope);
                double width=roadHalf+1.72;
                double near=Math.Clamp((width+9-separation)/9,0,1);
                return Math.Min(44,r-l)*1.6*near*(alignment-.62)/.38;
            }
        }

        internal bool Occupies(CityPoint[] polygon,double x0,double y0,double x1,double y1,double pad)
        {
            // This is also called for every planting bed. Reject distant
            // blocks before doing any polygon or segment arithmetic.
            double r=Math.Abs(Offset)+23+pad;
            if(x1<Stop.X-r || x0>Stop.X+r || y1<Stop.Y-r || y0>Stop.Y+r)return false;
            if(CityGeometry.ConvexOverlap(polygon,Plot) || CityGeometry.ConvexOverlap(polygon,Walk))return true;
            if(pad<=0)return false;
            return Near(Plot) || Near(Walk);
            bool Near(CityPoint[] shape)
            {
                for(int i=0;i<4;i++)
                    if(CityGeometry.TouchesParcel(shape[i],shape[(i+1)&3],pad,polygon))return true;
                return false;
            }
        }
    }

    public sealed partial class CityGrowth
    {
        public CityRailTerminal PassengerTerminal => Graph.PassengerTerminal;

        static bool MainRoadAtGrade(StreetEdge e)=>e.Alive && !e.Bridge &&
            e.Class is StreetClass.Arterial or StreetClass.Street;

        bool OpenRailBed(CityPoint p,CityPoint outward)
        {
            if(!Dry(p) || Graph.Survey?.StopRoad(p.X,p.Y)==true ||
                Graph.Reserves?.Blocked(p,p,2.56)==true)return false;
            if(Palace!=null && Palace.Count>2 && CityGeometry.Contains(Palace,p))return false;
            return Dry(p+outward*2.35) && Dry(p-outward*2.35);
        }

        // Rank the rail axis, not the public street normal. A sampled
        // approach can hit both halves of a split boulevard at one node.
        internal double ObliqueRailCost(CityPoint origin,CityPoint axis,List<StreetEdge> roads=null)
        {
            const double shallow=.90630778703665,steep=.42261826174070; // cos(25), cos(65)
            var normal=axis.Perp;
            List<(double at,CityPoint along,int cost)> hits=null;
            foreach(var edge in roads??Graph.Edges)
            {
                if(!MainRoadAtGrade(edge))continue;
                var a=Graph.PA(edge);var delta=Graph.PB(edge)-a;
                double slope=CityPoint.Dot(delta,normal);
                if(Math.Abs(slope)<.00001)continue;
                double t=CityPoint.Dot(origin-a,normal)/slope;
                if(t<-.000001 || t>1.000001)continue;
                var u=delta.Normalized;
                double cos=Math.Abs(CityPoint.Dot(axis,u));
                if(cos>shallow+.0000001 || cos<steep-.0000001)continue;
                double at=CityPoint.Dot(a+delta*t-origin,axis);
                int cost=edge.Class==StreetClass.Arterial?160:105;
                hits??=new();
                bool duplicate=false;
                for(int j=0;j<hits.Count;j++)
                {
                    var prev=hits[j];
                    if(Math.Abs(prev.at-at)>.05 || Math.Abs(CityPoint.Dot(prev.along,u))<.97)continue;
                    if(cost>prev.cost)hits[j]=(at,u,cost);
                    duplicate=true;
                    break;
                }
                if(!duplicate)hits.Add((at,u,cost));
            }
            if(hits==null)return 0;
            // Walk each lead once. A road beyond a cliff, protected
            // precinct or the far shore of a bay cannot affect this score.
            double reachPositive=0,reachNegative=0;
            foreach(var hit in hits)
                if(hit.at>0)reachPositive=Math.Max(reachPositive,hit.at);
                else reachNegative=Math.Max(reachNegative,-hit.at);
            double ClearReach(double limit,int side)
            {
                for(double d=3;d<limit+3;d+=3)
                {
                    var p=origin+axis*(d*side);
                    if(!OpenRailBed(p,normal) || !RailBedDry(p) ||
                        !RailBedDry(p+normal*2.35) || !RailBedDry(p-normal*2.35))return d-3;
                }
                return limit;
            }
            double to=ClearReach(reachPositive,1),from=-ClearReach(reachNegative,-1);
            int result=0;
            foreach(var hit in hits)if(hit.at>=from && hit.at<=to)result+=hit.cost;
            return result;
        }

        // On a headland that can fit only a small halt, a second track
        // across the entire built-up spit can displace a row of houses.
        // Given two equally clean routes, prefer the smaller easement.
        double CompactRailFootprint(CityPoint p,CityPoint axis,double radius)
        {
            double built=0;
            for(int sign=-1;sign<=1;sign+=2)
            for(double d=3;d<=2*radius;d+=3)
            {
                var point=p+axis*(sign*d);
                if(!OpenRailBed(point,axis.Perp) || !RailBedDry(point))break;
                if(Field.Has(point,CityField.Core|CityField.Outer|CityField.Urban))built+=3;
            }
            return built*.16;
        }

        // Survey an inhabited street on the inside of the former wall.
        // A distant flat plain can be cheaper to build on, but it has no
        // passengers. Keep the public approach, the rail bed and the stop
        // together as one reservation before housing or fields are allotted.
        void Railway()
        {
            var corridors=Site.PassengerCorridors;
            if(corridors!=null && corridors.Length==0)return;
            double radius=Math.Max(76,Math.Min(OldRadius,Site.HalfExtent-16));
            if(corridors!=null)
                radius=Math.Min(radius,Math.Max(118,Math.Min(310,Math.Sqrt(Population*1.25))));
            double target=Math.Max(62,Math.Min(radius*.87,Math.Max(102,UrbanRadius(.9))));
#if UNITY_EDITOR
            if(Site.ArchivedRailPlot is { } survey)
            {
                Graph.ReadBeforeRail(survey.Streets);
                var existing=new CityRailTerminal(survey.Crossing,survey.Outward,survey.Offset,survey.Hall);
                if(!Graph.InPaving(existing.Crossing,.1) || CityPoint.Distance(existing.Stop,C)>radius+4 ||
                    !DryLine(C,existing.Stop) || !PlatformClear(existing) || !OpenRailway(existing))
                    throw new InvalidOperationException("archived railway plot no longer clear "+Site.Seed);
                return;
            }
#endif
            // Keep the same pre-rail road set for every score. Trying a
            // previous site can split a road, but its node positions persist.
            var mainRoads=new List<StreetEdge>();
            foreach(var edge in Graph.Edges)
                if(MainRoadAtGrade(edge))
                    mainRoads.Add(new StreetEdge{A=edge.A,B=edge.B,Class=edge.Class});
            CityParcelIndex bridges=null;
            var sites=new List<(double score,int edge,CityPoint foot,CityPoint outward)>();
            for(int i=0;i<Graph.Edges.Count;i++)
            {
                var e=Graph.Edges[i];
                if(!e.Alive || e.Class==StreetClass.Rail)continue;
                if(e.Bridge)
                {
                    // The dry ends are part of the surveyed deck too. Do
                    // not split either abutment to make a level crossing.
                    (bridges??=new CityParcelIndex()).Strip(Graph.PA(e),Graph.PB(e),
                        Graph.PavedHalfWidth(e.Class),double.PositiveInfinity);
                    continue;
                }
                if(e.Class==StreetClass.Expressway)continue;
                var a=Graph.PA(e);var b=Graph.PB(e);
                double len=CityPoint.Distance(a,b);
                if(len<8)continue;
                var drive=(b-a).Normalized;
                int samples=Math.Min(13,Math.Max(1,(int)Math.Ceiling(len/48)));
                for(int j=0;j<samples;j++)
                {
                    var p=CityPoint.Lerp(a,b,(j+.5)/samples);
                    double d=CityPoint.Distance(C,p);
                    if(d<46 || d>radius || d>target*1.7+48)continue;
                    if(CityPoint.Dot(p-C,drive)<0)drive=drive*(-1);
                    bool built=Field.Has(p,CityField.Core|CityField.Outer|CityField.Urban);
                    double cost=Math.Abs(d-target)*.72+(built?0:52)+
                        (e.Class==StreetClass.Lane?32:e.Class==StreetClass.Street?10:0);
                    if(Themed)cost+=CityGeometry.AngleBetween(drive.Perp,Chronicle.Axis,false)*27;
                    if(corridors!=null)
                    {
                        // A radial trunk can continue on a remote island.
                        // It cannot by itself establish an urban station.
                        if(!DryLine(C,p) || !built && d>99)continue;
                        int neighbours=0;
                        foreach(int id in Graph.EdgesNear(p,p,84))
                        {
                            var nearby=Graph.Edges[id];
                            if(!nearby.Alive || nearby.Bridge || nearby.Class==StreetClass.Trunk ||
                                CityGeometry.SegmentDistance(p,Graph.PA(nearby),Graph.PB(nearby),out _)>84)continue;
                            if(++neighbours==12)break;
                        }
                        if(neighbours<2)continue;
                        double direction=1;
                        foreach(var line in corridors)
                            direction=Math.Min(direction,1-Math.Abs(CityPoint.Dot((line-p).Normalized,drive.Perp)));
                        cost+=direction*125+(12-neighbours)*7;
                    }
                    sites.Add((cost,i,p,drive));
                }
            }
            static int Compare((double score,int edge,CityPoint foot,CityPoint outward) a,
                (double score,int edge,CityPoint foot,CityPoint outward) b)
            {
                int c=a.score.CompareTo(b.score);
                if(c==0)c=a.edge.CompareTo(b.edge);
                if(c==0)c=a.foot.X.CompareTo(b.foot.X);
                return c!=0?c:a.foot.Y.CompareTo(b.foot.Y);
            }
            // Both remaining costs are nonnegative. The sorted base
            // scores bound the best possible rank of the untested sites.
            // Keep only the best 96 exact scores, the original trial limit.
            sites.Sort(Compare);
            int scored=0;
            const int limit=96;
            // A near-parallel lane can become a collector in the next era.
            // Defer only plots whose actual, clipped railway shares that
            // lane. A projected line beyond the buffer is not a conflict.
            var deferred=corridors==null?null:new List<CityRailTerminal>();
            // A small coastal town may fit a sheltered halt but no headhouse.
            // Try both platform sides before abandoning a street altogether.
            for(int pass=terrainBound && radius<135?1:0;pass<2;pass++)
            {
                for(int rank=0;rank<Math.Min(sites.Count,limit);rank++)
                {
                    // Evaluate the next lower bound only if it could beat
                    // this rank, including the original edge/position ties.
                    while(scored<sites.Count && (scored==rank || Compare(sites[scored],sites[rank])<0))
                    {
                        var candidate=sites[scored];
                        var axis=candidate.outward.Perp;
                        candidate.score+=ObliqueRailCost(candidate.foot,axis,mainRoads);
                        if(terrainBound && radius<135)candidate.score+=CompactRailFootprint(candidate.foot,axis,radius);
                        int at=Math.Min(scored,limit);
                        scored++;
                        while(at>rank && Compare(candidate,sites[at-1])<0)
                        {
                            if(at<limit)sites[at]=sites[at-1];
                            at--;
                        }
                        if(at<limit)sites[at]=candidate;
                    }
                    var s=sites[rank];
                    var edge=Graph.Edges[s.edge];
                    // A founding trunk inside the future belt becomes a
                    // four-lane avenue. Reserve that kerb now so widening
                    // cannot close the station or move its platform later.
                    var frontage=edge.Class==StreetClass.Trunk?StreetClass.Arterial:edge.Class;
                    double offset=Math.Max(26,Math.Ceiling(Graph.PavedHalfWidth(frontage))+20);
                    // Put a compact coast halt's platform on the outer
                    // frontage first, away from the inhabited inner strip.
                    int preferred=terrainBound && radius<135?-1:1;
                    for(int i=0;i<2;i++)
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        int side=i==0?preferred:-preferred;
                        var stop=new CityRailTerminal(s.foot,s.outward*side,offset*sign,pass==0);
                        if(CityPoint.Distance(stop.Stop,C)>radius+4 ||
                            corridors!=null && !DryLine(C,stop.Stop) || !PlatformClear(stop))continue;
                        if(OpenRailway(stop,bridges,deferred))return;
                    }
                }
            }
            // A sheltered station must still work in a constrained port.
            // Keep the original ranking if every feasible site is shared.
            if(deferred!=null)foreach(var stop in deferred)
                if(OpenRailway(stop,bridges))return;
            if(corridors is {Length:>0})OpenTunnelStation(radius);
        }

        // A scheduled mountain stop needs street access even when both
        // 102 m surface alignments run into the hillside. Place it only on
        // existing public frontage within walking distance of the centre.
        void OpenTunnelStation(double radius)
        {
            double best=double.MaxValue;
            CityRailTerminal choice=null;
            foreach(var edge in Graph.Edges)
            {
                if(!edge.Alive || edge.Bridge || edge.Class>=StreetClass.Trunk)continue;
                var a=Graph.PA(edge);var b=Graph.PB(edge);
                double length=CityPoint.Distance(a,b);
                if(length<6 || CityGeometry.SegmentDistance(C,a,b,out _)>Math.Min(radius,108))continue;
                var normal=(b-a).Normalized.Perp;
                int samples=Math.Min(18,Math.Max(1,(int)Math.Ceiling((length-6)/7)));
                for(int i=0;i<samples;i++)
                {
                    var middle=CityPoint.Lerp(a,b,(i+.5)/samples);
                    double d=CityPoint.Distance(C,middle);
                    double cost=Math.Abs(d-46)+(edge.Class==StreetClass.Lane?14:edge.Class==StreetClass.Street?6:0);
                    if(cost>=best || d>Math.Min(108,radius) || !DryLine(C,middle))continue;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var side=normal*sign;
                        var candidate=new CityRailTerminal(middle+side*Graph.PavedHalfWidth(edge.Class),side);
                        if(CityLayout.OnRoad(Graph,candidate.Plot,.18) ||
                            !ClearFrontage(candidate.Plot) || !ClearFrontage(candidate.Walk))continue;
                        choice=candidate;
                        best=cost;
                        break;
                    }
                }
            }
            if(choice==null)return;
            Station=railA=railB=choice.Stop;
            RailBearing=choice.Outward.Angle;
            Graph.PassengerTerminal=choice;
            (Graph.Reserves??=new CityParcelIndex()).Add(choice.Plot);
            Graph.Reserves.Add(choice.Walk);

            bool ClearFrontage(CityPoint[] plot)
            {
                var centre=CityGeometry.Centroid(plot);
                if(!CityLayout.OnLand(this,centre,plot) || !RailBedDry(centre) ||
                    Palace is {Count:>2} && CityGeometry.ConvexOverlap(Palace,plot))return false;
                for(int j=0;j<4;j++)
                {
                    var p=plot[j];var q=plot[(j+1)&3];
                    if(!DryLine(p,q) || Graph.Survey?.StopRoad(p.X,p.Y)==true ||
                        Graph.Reserves?.Blocked(p,q,.25)==true)return false;
                    if(!ReferenceEquals(Graph.Survey,Site.Terrain))
                    {
                        int steps=(int)Math.Ceiling(CityPoint.Distance(p,q));
                        for(int k=0;k<steps;k++)if(!RailBedDry(CityPoint.Lerp(p,q,(double)k/steps)))return false;
                    }
                }
                return true;
            }
        }

        // The bend and ring-road passes can narrow a former boulevard
        // after the station survey. Follow only the same aligned frontage.
        // The old reserve is wholly contained in the extended footway.
        void ReconnectTunnelEntrance()
        {
            var stop=Graph.PassengerTerminal;
            if(stop?.Covered!=true || Graph.InPaving(stop.Entrance,.01))return;
            double best=Graph.PavedHalfWidth(StreetClass.Arterial);
            CityRailTerminal replacement=null;
            foreach(int id in Graph.EdgesNear(stop.Entrance,stop.Entrance,best))
            {
                var edge=Graph.Edges[id];
                if(!edge.Alive || edge.Bridge || edge.Class>=StreetClass.Trunk)continue;
                var p=Graph.PA(edge);var q=Graph.PB(edge);
                if(Math.Abs(CityPoint.Dot((q-p).Normalized,stop.Axis))<.9999)continue;
                double d=CityGeometry.SegmentDistance(stop.Entrance,p,q,out double t);
                var v=stop.Entrance-CityPoint.Lerp(p,q,t);
                double gap=d-Graph.PavedHalfWidth(edge.Class);
                if(gap<=0 || gap>=best || CityPoint.Dot(v,stop.Outward)<=0 ||
                    Math.Abs(CityPoint.Dot(v,stop.Axis))>.005)continue;
                var kerb=stop.Entrance-stop.Outward*gap;
                if(!DryLine(kerb,stop.Entrance,1.47))continue;
                var candidate=new CityRailTerminal(stop,kerb);
                if(!CityLayout.OnLand(this,CityGeometry.Centroid(candidate.Walk),candidate.Walk))continue;
                best=gap;replacement=candidate;
            }
            if(replacement==null)return;
            Graph.PassengerTerminal=replacement;
            Graph.Reserves.Add(replacement.Walk);
        }

        // A street survey may discover a small river missed by the coarser
        // founding grid. StopRoad permits a road bridge over that river.
        // A station cannot silently use such a bridge for its reversing lead.
        bool RailBedDry(CityPoint point) => Graph.Survey==null ||
            ReferenceEquals(Graph.Survey,Site.Terrain) ||
            !Graph.Survey.IsWater(point.X,point.Y) && !Graph.Survey.StopRoad(point.X,point.Y);

        bool PlatformClear(CityRailTerminal stop)
        {
            if(CityLayout.OnRoad(Graph,stop.Plot,.4))return false;
            if(Palace!=null && Palace.Count>2 && CityGeometry.ConvexOverlap(Palace,stop.Plot))return false;
            foreach(var plot in new[]{stop.Plot,stop.Walk})
            {
                if(!CityLayout.OnLand(this,CityGeometry.Centroid(plot),plot))return false;
                for(int i=0;i<4;i++)
                    if(Graph.Reserves?.Blocked(plot[i],plot[(i+1)&3],.6)==true)return false;
            }
            for(double x=0;x<=(stop.Hall?15.5:5.6);x+=2.5)
            {
                var centre=stop.Stop-stop.Outward*x;
                if(!DryLine(centre-stop.Axis*18.6,centre+stop.Axis*18.6))return false;
                if(!ReferenceEquals(Graph.Survey,Site.Terrain))
                    for(int n=-19;n<=19;n++)
                        if(!RailBedDry(centre+stop.Axis*n))return false;
            }
            if(!DryLine(stop.Entrance,stop.Stop-stop.Outward*3.09,1.65))return false;
            if(stop.Hall)
            {
                // A constrained halt still fits without the arrival square.
                var extended=CityGeometry.Quad(stop.Stop-stop.Outward*11.4,stop.Axis,18.62,11.4);
                if(!CityLayout.OnRoad(Graph,extended,.4) &&
                    CityLayout.OnLand(this,CityGeometry.Centroid(extended),extended) &&
                    !(Palace!=null && Palace.Count>2 && CityGeometry.ConvexOverlap(Palace,extended)))
                {
                    bool clear=true;
                    for(double x=15.5;x<=22.8 && clear;x+=1.2)
                    {
                        var centre=stop.Stop-stop.Outward*x;
                        var p=centre-stop.Axis*18.6;
                        var q=centre+stop.Axis*18.6;
                        clear=DryLine(p,q) && Graph.Reserves?.Blocked(p,q,.66)!=true;
                        if(!ReferenceEquals(Graph.Survey,Site.Terrain))
                            for(int j=-19;clear && j<=19;j++)clear=RailBedDry(centre+stop.Axis*j);
                    }
                    if(clear)stop.IncludeSquare(extended);
                }
            }
            return true;
        }

        internal bool SharesRailBed(CityPoint a,CityPoint b)
        {
            var axis=(b-a).Normalized;
            const double nearParallel=.965925826289068; // cos(15 degrees)
            foreach(int id in Graph.EdgesNear(a,b,CityStreetGraph.NodeEps))
            {
                var road=Graph.Edges[id];
                if(road.Bridge || road.Class==StreetClass.Rail)continue;
                var start=Graph.PA(road);var end=Graph.PB(road);
                if(Math.Abs(CityPoint.Dot((end-start).Normalized,axis))<=nearParallel)continue;
                if(CityGeometry.Intersect(a,b,start,end,out _,out _))return true;
                // Intersect excludes collinear segments. Count only their
                // shared length; a street ending at a buffer is harmless.
                if(Math.Abs(CityPoint.Cross(axis,start-a))>CityStreetGraph.NodeEps ||
                   Math.Abs(CityPoint.Cross(axis,end-a))>CityStreetGraph.NodeEps)continue;
                double x=CityPoint.Dot(axis,start-a),y=CityPoint.Dot(axis,end-a);
                if(Math.Min((b-a).Length,Math.Max(x,y))-Math.Max(0,Math.Min(x,y))>CityStreetGraph.NodeEps)return true;
            }
            return false;
        }

        bool OpenRailway(CityRailTerminal stop,CityParcelIndex bridges=null,List<CityRailTerminal> deferred=null)
        {
            bool Permitted(CityPoint p)=>OpenRailBed(p,stop.Outward);
            bool ClearBuffer(int side,double at)=>!Graph.InPaving(stop.Crossing+stop.Axis*((at-1)*side),1.72);
            // Only the contiguous alignment containing the platform is built.
            // No detached track on the far shore of a bay or through a ridge.
            double End(int sign)
            {
                double d=0;
                var shoulder=stop.Outward*2.35;
                while(d+3<Site.HalfExtent*2 && Permitted(stop.Crossing+stop.Axis*((d+3)*sign)))
                {
                    // Test the whole chord, including its swept shoulders.
                    // Shorten a reversing lead before displacing a station.
                    if(bridges?.Blocked(stop.Crossing+stop.Axis*(d*sign),
                       stop.Crossing+stop.Axis*((d+3)*sign),2.35)==true)
                    {
                        // Standalone stations have stop blocks on both sides.
                        // Campaign buffers are placed by Siding below.
                        if(Site.PassengerCorridors==null)
                            while(d>=36 && !ClearBuffer(sign,d))d--;
                        return d;
                    }
                    // Match OverWater's 1.25 m probes before committing any
                    // nodes. Otherwise it cuts a supposedly continuous lead
                    // in two when it flags the hidden stream as a bridge.
                    if(!ReferenceEquals(Graph.Survey,Site.Terrain))
                    for(int j=d==0?0:1;j<=3;j++)
                    {
                        var point=stop.Crossing+stop.Axis*((d+j)*sign);
                        if(!RailBedDry(point) || !RailBedDry(point+shoulder) || !RailBedDry(point-shoulder))return d;
                    }
                    d+=3;
                }
                return d;
            }
            if(!Permitted(stop.Crossing))return false;
            double west=End(-1),east=End(1);
            if(Site.PassengerCorridors is {Length:>0} corridors)
            {
                bool forward=false,backward=false;
                foreach(var p in corridors)
                {
                    if(stop.ExitDirection(p)>0)forward=true;
                    else backward=true;
                }
                stop.PositiveTerminus=!forward;
                stop.NegativeTerminus=!backward;
                // On the unused side fit the reversing train between the
                // platform and a marked buffer. Keep a full consist clear of
                // the level crossing, not a speculative siding to the shore.
                // Leave a dry margin by a quay or cliff for the final buffer.
                if(west+east>=120)
                {
                    if(forward)east=Math.Min(east,Math.Max(Math.Max(36,stop.Offset+25),east-8));
                    if(backward)west=Math.Min(west,Math.Max(Math.Max(36,25-stop.Offset),west-8));
                }
                if(Site.District!=null)
                {
                    if(forward)
                    {
                        stop.PositiveTangent=Math.Min(CityRailTerminal.MaxTurnout,east-stop.Offset);
                        east=Math.Min(east,stop.Offset+CityRailTerminal.StraightLead);
                    }
                    if(backward)
                    {
                        stop.NegativeTangent=Math.Min(CityRailTerminal.MaxTurnout,west+stop.Offset);
                        west=Math.Min(west,CityRailTerminal.StraightLead-stop.Offset);
                    }
                }
                if(!forward)east=Siding(1,east,west);
                if(!backward)west=Siding(-1,west,east);
            }
            if(west<(stop.NegativeTerminus?28:36) || east<(stop.PositiveTerminus?28:36) || east+west<102 ||
               stop.Offset+21>east || -stop.Offset+21>west)return false;
            var a=stop.Crossing-stop.Axis*west;
            var b=stop.Crossing+stop.Axis*east;
            if(Palace!=null && Palace.Count>2 && CityGeometry.TouchesParcel(a,b,2.4,Palace.ToArray()))return false;
            if(deferred!=null && SharesRailBed(a,b))
            {
                deferred.Add(stop);
                return false;
            }
            if(Graph.Insert(a,b,StreetClass.Rail,4).Count==0)return false;
            railA=a; railB=b;
            stop.PositiveReach=east-stop.Offset;
            stop.NegativeReach=west+stop.Offset;
            RailBearing=stop.Outward.Angle;
            Station=stop.Stop;
            Graph.PassengerTerminal=stop;
            (Graph.Reserves??=new CityParcelIndex()).Add(stop.Plot);
            Graph.Reserves.Add(stop.Walk);
            if(stop.PositiveTerminus)Graph.Reserves.Add(CityGeometry.Quad(b-stop.Axis,stop.Axis,1.16,1.56));
            if(stop.NegativeTerminus)Graph.Reserves.Add(CityGeometry.Quad(a+stop.Axis,stop.Axis,1.16,1.56));
            return true;

            double Siding(int sign,double available,double opposite)
            {
                // Recess the stop block before the next sidewalk. If there
                // is no such pocket, look for a safe seat beyond the crossing.
                double minimum=Math.Max(28,Math.Max(102-opposite,stop.Offset*sign+21));
                double maximum=Math.Min(available,stop.Offset*sign+78);
                if(maximum<minimum)return 0;
                double target=Math.Clamp(Math.Max(36,stop.Offset*sign+28),0,maximum);
                for(double d=target;d>=minimum;d--)
                    if(ClearBuffer(sign,d))return d;
                for(double d=Math.Max(target+1,minimum);d<=maximum;d++)
                    if(ClearBuffer(sign,d))return d;
                return 0;
            }
        }
    }
}
