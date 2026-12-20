using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class GoogleMaps2DRenderer
    {
        sealed partial class Paper
        {
            double RoadRadius(StreetClass type)
            {
                double minimum=type switch
                {
                    StreetClass.Expressway=>2.58, StreetClass.Trunk or StreetClass.Arterial=>1.84,
                    StreetClass.Street=>1.08, StreetClass.Rail=>1.55, _=>.72
                };
                return Math.Max(minimum*design,CityStreetInk.Radius(type,map.city.Graph.RoadHalfWidth(type))*scale);
            }

            void Roads()
            {
                SurveyConnections();
                // Draw the casings first across the whole connected network.
                // A junction has no seam, regardless of edge insertion order.
                var radii=new double[(int)StreetClass.Rail];
                for(int i=0;i<radii.Length;i++)radii[i]=RoadRadius((StreetClass)i);
                for(int pass=0;pass<2;pass++)
                {
                    bool rim=pass==0;
                    NeighbourStreets(rim);
                    for(StreetClass kind=StreetClass.Lane;kind<StreetClass.Rail;kind++)
                    {
                        bool smallLanes=kind==StreetClass.Lane && LogicalScale<.125;
                        if(smallLanes && map.connectingLanes==null)continue;
                        double radius=radii[(int)kind];
                        double stroke=Math.Min(radius*.43,design*(kind>=StreetClass.Arterial?.81:.52));
                        foreach(var seg in map.streets)
                        {
                            if(seg.Class!=kind || smallLanes && !map.connectingLanes.Contains(seg.Edge))continue;
                            if(seg.Reserved && map.layout.SurveyedOutlet(seg.Edge,out var tip) && Pending(tip))
                            {
                                if(!map.city.Site.UnwalledVillage)PlotSurvey(seg.A,seg.B,rim);
                                continue;
                            }
                            if(seg.Field && map.layout.FarmApproach(seg.Edge,out tip) && Pending(tip))
                            {FieldRoad(seg.A,seg.B,rim);continue;}
                            bool main=map.rings[seg.Edge] || kind==StreetClass.Expressway;
                            int rgb=main?(rim?0xDDA367:0xFCD6A4):rim?0xBDC4CA:0xFFFFFF;
                            Line(seg.A,seg.B,rim?radius:radius-stroke,rgb,kind==StreetClass.Lane?.84:1);
                        }
                    }
                }
                if(theme==CityTheme.Traffic)
                {
                    foreach(var seg in map.streets)
                    {
                        if(seg.Class==StreetClass.Rail || seg.Class==StreetClass.Lane && LogicalScale<.65)continue;
                        if(seg.Reserved && map.layout.SurveyedOutlet(seg.Edge,out var tip) && Pending(tip))continue;
                        if(seg.Field && map.layout.FarmApproach(seg.Edge,out tip) && Pending(tip))continue;
                        double radius=radii[(int)seg.Class];
                        float live=observed!=null && seg.Edge<observed.Length?observed[seg.Edge]:0;
                        Line(seg.A,seg.B,Math.Max(.63*design,radius*.67),
                            TrafficInk(map.audit.Congestion(seg.Edge,hour,live)),seg.Class<StreetClass.Arterial?.77:.96);
                    }
                }
                foreach(var bridge in map.layout.Bridges)
                {
                    if(bridge.WaterLength*LogicalScale<2.8)continue;
                    var side=bridge.Axis.Perp*(RoadRadius(bridge.Class)/scale);
                    foreach(int sign in BothSides)
                    {
                        var a=bridge.Start+side*sign;var b=bridge.End+side*sign;
                        Line(a,b,.79*design,0xF6FCFF);
                        Line(a,b,.51*design,0x74889E);
                        if(LogicalScale>.49)
                        {
                            Line(a,a,1.17*design,0x697B8D);
                            Line(b,b,1.17*design,0x697B8D);
                        }
                    }
                }
            }

            static readonly int[] BothSides={-1,1};
            static readonly int[] MetroInk={0xAD53A0,0x147DA3,0xCE6346,0x008B78,0x7252B0,0xD68A22};
            const int StationInk=0x195D9B,TramInk=0x12887A;

            void Transport()
            {
                var history=map.city.Chronicle;
                // Surface rail uses a high-contrast sleeper pattern. A tunnel
                // stays legible beneath a block but does not hide the block.
                var station=map.city.PassengerTerminal;
                if(station!=null)
                {
                    Fill(station.Walk,0xFFFFFF);
                    Fill(station.Plot,0xB8D7F1);
                    Border(station.Plot,.6*design,0x6C98C2);
                }
                double baseRadius=RoadRadius(StreetClass.Rail);
                double dash=design*Math.Clamp(10+LogicalScale*2,10,27);
                for(int pass=0;pass<3;pass++)
                {
                    bool white=pass==2;
                    double r=pass==0?baseRadius+design*.7:white?baseRadius*.62:baseRadius;
                    int colour=pass==1?0x46596A:0xFFFFFF;
                    foreach(var route in map.approaches)
                    {
                        if(route.Points==null || route.Points.Length<2)continue;
                        if(route.Tunnel)
                        {
                            if(pass==0)Path(route.Points,Math.Min(1.95*design,r),0xF3F7FA,.79);
                            if(pass==1)Path(route.Points,Math.Min(1.12*design,r),0x4D7293,.81,7.5*design);
                            continue;
                        }
                        Path(route.Points,r,colour,1,white?dash:0);
                    }
                    foreach(var seg in map.streets)
                    {
                        if(seg.Class!=StreetClass.Rail)continue;
                        // A platform may have been split into many short
                        // edges. Anchor the phase to its surveyed axis.
                        var axis=station?.Axis??(seg.B-seg.A).Normalized;
                        var a=seg.A;var b=seg.B;
                        if(CityPoint.Dot(b-a,axis)<0)(a,b)=(b,a);
                        double phase=(CityPoint.Dot(a,axis)*scale%dash+dash)%dash;
                        Line(a,b,r,colour,1,white?dash:0,phase);
                    }
                }
                for(int n=0;n<history.Transit.Count;n++)
                {
                    var line=history.Transit[n];
                    Path(line,design*1.95,0xFFFFFF,.87);
                    Path(line,design*1.19,MetroInk[n%MetroInk.Length],.91);
                }
                if(map.trams!=null)
                    foreach(var line in map.trams.Lines)
                    {
                        Path(line.Points,design*2.2,0xFFFFFF);
                        Path(line.Points,design*1.36,TramInk);
                    }
                if(map.trams!=null)
                    foreach(var line in map.trams.Lines)
                        foreach(var stop in line.Stops)Platform(stop.Point,stop.Along,TramInk,stop.Interchange>0?1.21:.95);
                foreach(var stop in history.Stops)Platform(stop,MetroAxis(stop,out int ink),ink,1);
                if(map.region!=null)
                    foreach(var nearby in map.region.Towns)
                        if(nearby.Station is CityPoint stop)Platform(stop,nearby.Axis,0x3C749D,1.44);
                if(map.city.Station is CityPoint main)
                    Platform(main,station?.Axis??new CityPoint(1,0),StationInk,1.67);
            }

            CityPoint MetroAxis(CityPoint p,out int ink)
            {
                var lines=map.city.Chronicle.Transit;
                var along=new CityPoint(1,0);ink=MetroInk[0];double best=double.PositiveInfinity;
                for(int i=0;i<lines.Count;i++)
                {
                    var path=lines[i];
                    for(int j=1;j<path.Count;j++)
                    {
                        var a=path[j-1]; var b=path[j];
                        double d=CityGeometry.SegmentDistance(p,a,b,out _);
                        if(d>=best)continue;
                        best=d;along=(b-a).Normalized;ink=MetroInk[i%MetroInk.Length];
                    }
                }
                return along;
            }

            void Platform(CityPoint p,CityPoint axis,int ink,double size)
            {
                double r=design*size*Math.Clamp(2.2+LogicalScale*.42,2.4,4.3);
                var d=axis*(r*.77/scale);
                Line(p-d,p+d,r+.6*design,0xFFFFFF);
                Line(p-d,p+d,r,ink);
                Line(p-d,p+d,r*.51,0xFFFFFF);
            }
        }
    }
}
