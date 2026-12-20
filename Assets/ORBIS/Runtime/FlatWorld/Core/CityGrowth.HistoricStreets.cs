using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        bool portDistrict, metroCore, outerCentres;
        int recordedRings;

        // Choose a direction that actually fits the valley or peninsula. On
        // flat ground prefer the existing trade road, or a ceremonial meridian.
        void SurveyAxis()
        {
            var style=Site.Style;
            var aim=style==MetropolitanStyle.Imperial || Site.Trunks.Count==0 || Site.Trunks[0].Length<2
                ? new CityPoint(0,1) : (Site.Trunks[0][1]-C).Normalized;
            double best=double.NegativeInfinity;
            for(int b=0;b<24;b++)
            {
                var dir=aim.Rotate(b*Math.PI/24);
                double score=-Math.Abs(Math.Sin(b*Math.PI/24))*(style==MetropolitanStyle.Imperial ? 12 : 3);
                double forward=0,backward=0;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    for(double s=25;s<=Math.Min(1250,Site.HalfExtent-12) && Dry(C+dir*(sign*s));s+=25)
                    {
                        score+=1;
                        if(sign>0)forward=s; else backward=s;
                    }
                    for(double s=25;s<=200 && Dry(C+dir.Perp*(sign*s));s+=25)score+=.4;
                }
                if(score<=best)continue;
                best=score;
                Chronicle.Axis=forward>=backward?dir:dir*(-1);
            }
        }

        // Reserve the original civic plot while the first urban wall still
        // stands. It is not reselected from the centroids of changing blocks.
        void CharterSeat()
        {
            if(Core==null || Core.Count<3)return;
            if(Origins!=null && Chronicle.Seat is CityPoint issued)
            {
                Palace=new List<CityPoint>(CityGeometry.Quad(issued,Chronicle.SeatAxis,
                    Chronicle.SeatWidth*.5+1.35,Chronicle.SeatDepth*.5+1.35));
                return;
            }
            var target=Palace==null?C:CityGeometry.Centroid(Palace);
            double best=double.PositiveInfinity;
            double reach=Math.Clamp(OldRadius,95,235);
            foreach(int id in Graph.EdgesNear(target,target,reach))
            {
                var edge=Graph.Edges[id];
                if(edge.Bridge || edge.Class>=StreetClass.Expressway)continue;
                var a=Graph.PA(edge);var b=Graph.PB(edge);
                double length=CityPoint.Distance(a,b);
                if(length<5)continue;
                var u=(b-a).Normalized;
                double d=CityGeometry.SegmentDistance(target,a,b,out double t);
                if(d>reach || d>best+30)continue;
                for(int band=0;band<3;band++)
                {
                    double width=band==0?31:band==1?24:16;
                    double depth=band==0?25:band==1?18:12;
                    if(!Site.CapitalPlot && band==2)continue;
                    double margin=Math.Min(length*.5,width*.5+2);
                    double station=Math.Clamp(t*length,margin,length-margin);
                    for(int sample=0;sample<3;sample++)
                    {
                        double s=sample==0?station:sample==1?margin:length-margin;
                        if(sample!=0 && Math.Abs(s-station)<.1)continue;
                        for(int sign=-1;sign<=1;sign+=2)
                        {
                            var along=u*sign;
                            var q=a+u*s+along.Perp*(ReserveWidth(edge)+2.3+depth*.5);
                            double score=CityPoint.Distance(q,target)+band*22;
                            if(score>=best || CityPoint.Distance(q,target)>reach)continue;
                            var test=CityGeometry.Quad(q,along,width*.5+1.3,depth*.5+1.3);
                            if(!CityGeometry.ContainsQuad(Core,test) || CityLayout.OnWall(this,test) ||
                                !CityLayout.OnLand(this,q,test))continue;
                            bool clear=true;
                            foreach(int other in Graph.EdgesNear(q,q,38))
                            {
                                var e=Graph.Edges[other];
                                if(!CityGeometry.TouchesParcel(Graph.PA(e),Graph.PB(e),ReserveWidth(e),test))continue;
                                clear=false;break;
                            }
                            if(!clear || Origins?.Plots.Occupies(test)==true)continue;
                            for(double x=-width*.5;x<=width*.5 && clear;x+=3)
                            for(double y=-depth*.5;y<=depth*.5;y+=3)
                                if(!Dry(q+along*x+along.Perp*y)){clear=false;break;}
                            if(!clear)continue;
                            best=score;
                            Chronicle.Seat=q;
                            Chronicle.SeatAxis=along;
                            Chronicle.SeatWidth=width;
                            Chronicle.SeatDepth=depth;
                        }
                    }
                }
            }
            if(Chronicle.Seat is CityPoint p)
            {
                var court=CityGeometry.Quad(p,Chronicle.SeatAxis,
                    Chronicle.SeatWidth*.5+1.35,Chronicle.SeatDepth*.5+1.35);
                (Graph.Reserves??=new CityParcelIndex()).Add(court);
                // The original geometric plaza may have the main trade road
                // through it. The inscribed block, not that roadway, is the seat.
                if(Palace==null || !CityGeometry.Contains(Palace,p))
                    Palace=new List<CityPoint>(court);
            }

            double ReserveWidth(StreetEdge e)
            {
                bool avenue=e.Class>=StreetClass.Arterial || e.Class==StreetClass.Street &&
                    OnPolyline(Core,Graph.PA(e)) && OnPolyline(Core,Graph.PB(e));
                if(avenue)return Graph.LimitedFrontage?5.55:11.45;
                return e.Class==StreetClass.Lane?2.85:5.35;
            }
        }

        void Market()
        {
            // The palisade was temporary. Paths and the trade axes remain.
            foreach(var wall in Walls)if(wall.Era==0)wall.Demolished=true;
            Stockade=null;
            Hamlets.Clear();
            var u=Chronicle.Axis;
            var v=u.Perp;
            double width=Site.Style==MetropolitanStyle.Manhattan ? 24 : 35;
            // Make the market street touch both the crossroads and the old
            // footpath. Do not start a detached lane across an inlet.
            for(int sign=-1;sign<=1;sign+=2)
            {
                var p=C+u*(sign*71);
                if(!DryLine(C,p,2))continue;
                Graph.Insert(C,p,StreetClass.Street,1);
                var side=v*(sign*width);
                if(!DryLine(p,p+side,2) || !DryLine(p+side,C+side,2) || !DryLine(C+side,C,2))continue;
                Graph.Insert(p,p+side,StreetClass.Lane,1);
                Graph.Insert(p+side,C+side,StreetClass.Lane,1);
                Graph.Insert(C+side,C,StreetClass.Lane,1);
            }
            Quay(185);
        }

        // A quay must be reachable by land and sit on an actual river or sea
        // edge. Check the approach as well as the two ends of the embankment.
        void Quay(double reach)
        {
            if(Chronicle.Port.HasValue || Field.WaterDistanceAt(C)>reach*1.25)return;
            double best=double.MaxValue;
            CityPoint foot=default,shore=default,bank=default;
            for(int b=0;b<96;b++)
            {
                var dir=CityPoint.FromAngle(b*Math.PI/48);
                for(double r=12;r<=reach;r+=6)
                {
                    var p=C+dir*r;
                    if(!Field.Inside(p) || Site.Terrain.IsSteep(p.X,p.Y))break;
                    if(!Site.Terrain.IsWater(p.X,p.Y))continue;
                    var q=p-dir*18;
                    if(!Clear(q,5))break;
                    double run=Era==1?22:40;
                    for(int j=0;j<7;j++)
                    {
                        int turn=(j+1)/2*(j%2==0?1:-1);
                        var line=dir.Perp.Rotate(turn*Math.PI/16);
                        if(!DryLine(q-line*run,q+line*run,3))continue;
                        double distance=Math.Min(145,reach);
                        foreach(int id in Graph.EdgesNear(q,q,distance))
                        {
                            var edge=Graph.Edges[id];
                            if(edge.Bridge || edge.Class>=StreetClass.Expressway)continue;
                            var a=Graph.PA(edge);var end=Graph.PB(edge);
                            double d=CityGeometry.SegmentDistance(q,a,end,out double s);
                            double score=d+r*.21+Math.Abs(turn)*4+(edge.Class==StreetClass.Trunk?0:8);
                            if(d>distance || score>=best)continue;
                            var hit=CityPoint.Lerp(a,end,s);
                            if(!DryLine(hit,q,2))continue;
                            best=score;foot=hit;shore=q;bank=line;
                        }
                    }
                    break;
                }
            }
            if(best==double.MaxValue)return;
            if(CityPoint.Distance(foot,shore)>.25 && Graph.Insert(foot,shore,StreetClass.Street,(byte)Era).Count==0)return;
            Chronicle.Port=shore;
            Chronicle.Bank=bank;
            double half=Era==1?22:40;
            Graph.Insert(shore-bank*half,shore+bank*half,StreetClass.Street,(byte)Era);
        }

        bool MarketFront(CityPoint a,CityPoint b)
        {
            if(!DryLine(a,b,3) || Graph.Reserves?.Blocked(a,b,5.4)==true)return false;
            var fp=CityGeometry.Quad((a+b)*.5,(b-a).Normalized,CityPoint.Distance(a,b)*.5+1,4);
            return !CityLayout.OnWall(this,fp);
        }

        // Project new streets onto a live approach, not the centre of a
        // slightly asymmetric gate chord, and never onto the curtain itself.
        CityPoint? Approach(CityPoint target,CityPoint normal,double reach)
        {
            double best=reach;
            CityPoint? result=null;
            foreach(int id in Graph.EdgesNear(target,target,reach))
            {
                var e=Graph.Edges[id];
                if(e.Bridge || e.Class==StreetClass.Rail)continue;
                var a=Graph.PA(e); var b=Graph.PB(e);
                if(Math.Abs(CityPoint.Dot((b-a).Normalized,normal))<.5)continue;
                double d=CityGeometry.SegmentDistance(target,a,b,out double t);
                if(d>=best)continue;
                var p=CityPoint.Lerp(a,b,t);
                if(!Clear(p,3))continue;
                best=d; result=p;
            }
            return result;
        }

        void DockQuarter()
        {
            portDistrict=true;
            Quay(Math.Min(950,Math.Max(430,OldRadius*1.85)));
            // An inland exchange grows beside a real caravan gate. Don't dig a
            // canal over dry land just because the selected script is a port.
            if(!Chronicle.Port.HasValue && Chronicle.Relics.Count==0)return;
            bool wet=Chronicle.Port.HasValue;
            var last=wet?default:Chronicle.Relics[Chronicle.Relics.Count-1];
            var landing=Chronicle.Port??Approach(last.Centre+last.Outside*64,last.Outside,39);
            if(!landing.HasValue)return;
            var p=landing.Value;
            var along=wet?Chronicle.Bank:last.Along;
            var across=wet?along.Perp:last.Outside;
            if(wet && CityPoint.Dot(across,p-C)>0)across=across*(-1);
            double depth=wet?62:82;
            double span=Site.Style==MetropolitanStyle.Manhattan?188:132;
            // Break the wharf into connected sections. Stop at the first cove.
            for(int sign=-1;sign<=1;sign+=2)
            {
                var a=p;
                var b=p+across*depth;
                double first=wet?40:44;
                for(double r=first;r<=span;r+=44)
                {
                    var c=p+along*(sign*r); var d=c+across*depth;
                    if(!MarketFront(a,c) || !MarketFront(c,d) || !MarketFront(d,b))break;
                    Graph.Insert(a,c,StreetClass.Street,3);
                    Graph.Insert(c,d,StreetClass.Lane,3);
                    Graph.Insert(d,b,StreetClass.Street,3);
                    a=c;b=d;
                }
            }
        }

        // A castle town has a rising spiral of dry streets around its enclosure.
        // On a promontory we keep the shoreline plan rather than crossing a bay.
        void CastleSpiral()
        {
            if(terrainBound || Core==null || OldRadius<125)return;
            double r0=Math.Max(51,OldRadius*.24);
            var start=C+Chronicle.Axis*r0;
            if(!DryLine(C,start,3))return;
            Graph.Insert(C,start,StreetClass.Street,2);
            var p=start;
            for(int i=1;i<=84;i++)
            {
                double t=i/84.0;
                var q=C+Chronicle.Axis.Rotate(t*Math.PI*3.64)*(r0+(OldRadius*.83-r0)*t);
                if(!CityGeometry.Contains(Core,q) || !DryLine(p,q,3))break;
                Graph.Insert(p,q,StreetClass.Street,2);
                p=q;
            }
        }

        // Record portals measured against the live streets, never the coarse
        // gate guesses on the wall's inner road. Retain each selected doorway at
        // its original chainage after the curtain has become a ring boulevard.
        void RecordGates()
        {
            if(Era<2 || Era>3 || Walls.Count==recordedRings)return;
            recordedRings=Walls.Count;
            var gates=CityStreetWallPlan.OuterPortals(this);
            int count=Chronicle.Heritage.Count;
            int wanted=count==0?2:1;
            for(int pick=0;pick<wanted;pick++)
            {
                double best=double.MinValue;
                int choice=-1;
                for(int k=0;k<gates.Count;k++)
                {
                    var gate=gates[k];
                    if(!Clear(gate.Centre,4))continue;
                    double gap=Site.HalfExtent;
                    foreach(var old in Chronicle.Heritage)gap=Math.Min(gap,CityPoint.Distance(gate.Centre,old));
                    if(gap<Math.Min(90,OldRadius*.7))continue;
                    double axial=CityPoint.Dot(gate.Outside,Chronicle.Axis);
                    double score=(gate.Compact?0:3)+Math.Min(13,gate.Width)+Math.Min(1,gap/Math.Max(20,OldRadius))*5+
                        (pick==0?axial:-axial)*(Site.Style==MetropolitanStyle.Imperial?8:2);
                    if(score<=best)continue;
                    best=score;
                    choice=k;
                }
                if(choice<0)break;
                Chronicle.Relics.Add(gates[choice]);
                Chronicle.Heritage.Add(gates[choice].Centre);
            }
        }

        void Boulevards()
        {
            if(Core==null || OldRadius<80)return;
            // Turn the historic road junctions into places, then drive new
            // boulevards outward. The old lanes behind them stay in the graph.
            int i=0;
            foreach(var gate in Chronicle.Relics)
            {
                if(++i>3)break;
                var at=Approach(gate.Centre,gate.Outside,8);
                if(!at.HasValue)continue;
                var p=at.Value;
                var outward=(p-C).Normalized;
                for(int k=-1;k<=1;k++)
                {
                    var dir=outward.Rotate(k*.68);
                    var end=p;
                    for(double r=52;r<Math.Min(OldRadius*1.45,960);r+=52)
                    {
                        var b=p+dir*r;
                        if(!DryLine(end,b,Graph.PavedHalfWidth(StreetClass.Arterial)))break;
                        end=b;
                    }
                    if((end-p).Length>52)Graph.Insert(p,end,StreetClass.Arterial,4);
                }
            }
        }
    }
}
