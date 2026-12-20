using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        CityPoint[] parkPerimeter;
        const double CollectorPitch=115;

        // Beyond the belt an inherited trade radial can acquire a local
        // intersection and be classified as an avenue during finishing.
        // The controlled carriageway and its ramps are never branch seeds.
        static bool SuburbanFrontage(StreetEdge e) =>
            e.Class==StreetClass.Expressway && e.Era<5 && !e.Bridge ||
            e.Class==StreetClass.Arterial || e.Class==StreetClass.Street && e.Era==5;

        // The grid is sampled at 10 m, but a street end needs the exact curb.
        // Clip each surveyed avenue to the two intersections of the park
        // rectangle. No dangling tips or dead-end repairs inside the lawns.
        void ClipToPark(CityPoint a,CityPoint b,StreetClass kind)
        {
            double first=1,last=0;
            for(int k=0;k<4;k++)
            {
                if(!CityGeometry.Intersect(a,b,parkPerimeter[k],parkPerimeter[(k+1)%4],out double t,out _))continue;
                first=Math.Min(first,t); last=Math.Max(last,t);
            }
            if(last<first)
            {
                if(!CityGeometry.Contains(parkPerimeter,(a+b)*.5))Graph.Insert(a,b,kind,4);
                return;
            }
            if(first>0 && !CityGeometry.Contains(parkPerimeter,a))
                Graph.Insert(a,CityPoint.Lerp(a,b,first),kind,4);
            if(last<1 && !CityGeometry.Contains(parkPerimeter,b))
                Graph.Insert(CityPoint.Lerp(a,b,last),b,kind,4);
        }

        // Survey before the grid is laid down, retaining every pre-existing
        // street. Shrink the park on a narrow peninsula, never reclaim water.
        void ReserveCentralPark(double inner,double outer,CityPoint preferred)
        {
            var u=Chronicle.Axis;
            var v=u.Perp;
            double length=Math.Min(434,(outer-inner)*.38);
            double width=length*.32;
            for(int size=0;size<5;size++,length*=.73,width*=.73)
            for(int offset=0;offset<13;offset++)
            for(int radial=0;radial<5;radial++)
            {
                int shift=(offset+1)/2*(offset%2==0?1:-1);
                var dir=preferred.Rotate(shift*.095);
                var p=C+dir*(inner+(outer-inner)*(.5+(radial+1)/2*(radial%2==0?.08:-.08)));
                var park=CityGeometry.Quad(p,u,length,width);
                if(!Field.Has(p,CityField.Grid) || CityLayout.OnRoad(Graph,park))continue;
                bool good=true;
                for(double x=-length;x<=length && good;x+=10)
                for(double y=-width;y<=width;y+=10)
                {
                    var q=p+u*x+v*y;
                    if(!Field.Has(q,CityField.Grid) || !Dry(q)){good=false;break;}
                }
                for(int k=0;k<4 && good;k++)
                    good=DryLine(park[k],park[(k+1)%4],6);
                if(!good)continue;
                // The recorded green space excludes the bounding avenues and
                // their turning aprons. Their centrelines are still graph edges.
                const double setback=13;
                if(width<setback+13)continue;
                parkPerimeter=park;
                var lawn=CityGeometry.Quad(p,u,length-setback,width-setback);
                Chronicle.Park.AddRange(lawn);
                Field.FillPolygon(CityField.Park,park);
                // Perimeter streets continue to delimit real faces. The
                // interior is excluded from the subsequent grid survey.
                Graph.InsertPolyline(park,StreetClass.Street,4,true);
                (Graph.Reserves??=new CityParcelIndex()).Add(lawn);
                return;
            }
        }

        void DistrictArteries(double r,Func<CityPoint,bool> allowed)
        {
            var u=Chronicle.Axis;
            var v=u.Perp;
            bool Permit(CityPoint p)=>allowed(p) && !Field.Has(p,CityField.Park) && !IsHistoric(p);
            switch(Site.Style)
            {
                case MetropolitanStyle.Boulevards:
                case MetropolitanStyle.CastleRail:
                {
                    bool castle=Site.Style==MetropolitanStyle.CastleRail;
                    int spokes=castle?13:10;
                    for(int k=0;k<spokes;k++)
                    {
                        var dir=u.Rotate(k*2*Math.PI/spokes);
                        InsertClipped(C,C+dir*r,StreetClass.Arterial,Permit,60);
                    }
                    for(double radius=castle?310:490;radius<r-60;radius+=castle?375:495)
                    {
                        int count=castle?45:spokes;
                        var prev=C+u*radius;
                        for(int k=1;k<=count;k++)
                        {
                            double a=k*2*Math.PI/count;
                            var next=C+u.Rotate(a)*(radius*(castle?1+.065*Math.Sin(3*a):1));
                            InsertClipped(prev,next,StreetClass.Arterial,Permit,39);
                            prev=next;
                        }
                    }
                    break;
                }
                default:
                {
                    bool avenue=Site.Style==MetropolitanStyle.Manhattan;
                    double along=avenue?312:426,across=avenue?215:475;
                    for(int i=-1;i<=1;i+=2)
                    {
                        for(double s=along*.5;s<r;s+=along)
                            InsertClipped(C+u*(s*i)-v*r,C+u*(s*i)+v*r,StreetClass.Arterial,Permit,60);
                        for(double s=across*.5;s<r;s+=across)
                            InsertClipped(C+v*(s*i)-u*r,C+v*(s*i)+u*r,StreetClass.Arterial,Permit,60);
                    }
                    break;
                }
            }
        }

        // Place a metro entrance at a served junction, never on a platform
        // stub, an expressway, a protected gate or a notional point in water.
        CityPoint? StopNear(CityPoint target,double tolerance)
        {
            double best=tolerance;
            CityPoint? result=null;
            foreach(int id in Graph.EdgesNear(target,target,tolerance))
            {
                var e=Graph.Edges[id];
                if(e.Class>=StreetClass.Expressway || e.Bridge)continue;
                Consider(e.A);
                Consider(e.B);
            }
            return result;

            void Consider(int id)
            {
                var p=Graph.P(id);
                double score=CityPoint.Distance(target,p);
                if(score>=best || !Field.Has(p,CityField.Urban) ||
                    Field.Has(p,CityField.Park) || IsHistoric(p))return;
                int roads=0,arterials=0;
                foreach(int link in Graph.Nodes[id].Edges)
                {
                    var edge=Graph.Edges[link];
                    if(!edge.Alive || edge.Class>=StreetClass.Expressway || edge.Bridge)continue;
                    roads++;
                    if(edge.Class>=StreetClass.Arterial)arterials++;
                }
                if(roads<3 || !Clear(p,5))return;
                if(arterials==0)score+=tolerance*.19;
                if(roads<4)score+=tolerance*.06;
                if(score>=best)return;
                result=p;
                best=score;
            }
        }

        // Underground lines are independent of the planar surface graph. Only
        // their entrances and interchange walks consume ground. Cache actual
        // street coordinates and extend the network once at each threshold.
        void PlanMetro()
        {
            bool extension=Chronicle.Stage==8;
            if(metroCore && (!extension || outerCentres))return;
            var u=Chronicle.Axis;
            var v=u.Perp;
            var style=Site.Style;
            double reach=Math.Min(Site.HalfExtent*.78,MaxDistance(Ring)*.90);
            double step=Math.Clamp(reach/4.3,70,395);
            double radius=Math.Clamp(step*.69,56,260);
            var stops=Chronicle.Stops;
            if(!metroCore)
            {
                metroCore=true;
                // Make the first line call at the historical railway terminus
                // when the station has a street connection.
                if(Station is CityPoint station)
                    Line(new[]{station,C+(station-C)*.67,C+(station-C)*.33,C},false);
                if(style==MetropolitanStyle.CastleRail)Loop(.61);
                Across(C,u);
                if(style==MetropolitanStyle.Manhattan)Across(C+v*step,u);
                else Across(C,v);
                if(style==MetropolitanStyle.Boulevards)Across(C,u.Rotate(.72));
                AddCentre(CbdCentre);
                if(Chronicle.Centres.Count>0)CbdCentre=Chronicle.Centres[0];
            }
            if(!extension)return;
            outerCentres=true;
            switch(style)
            {
                case MetropolitanStyle.Manhattan:
                    Across(C-v*step,u);
                    Across(C+u*(step*2.2),v);
                    break;
                case MetropolitanStyle.Boulevards:
                    Across(C,u.Rotate(-.75));
                    Loop(.73);
                    break;
                case MetropolitanStyle.CastleRail:
                    Across(C,u.Rotate(-.8));
                    Across(C,u.Rotate(.8));
                    Loop(.9);
                    break;
                default:
                    Across(C+v*step*1.8,u);
                    Across(C-u*step*2.1,v);
                    break;
            }
            if(style==MetropolitanStyle.CastleRail)
            {
                for(int k=0;k<5;k++)AddCentre(C+u.Rotate(k*2*Math.PI/5)*(.61*reach));
            }
            else
            {
                AddCentre(C+u*(reach*.78));
                AddCentre(C-u*(reach*.63));
                if(style==MetropolitanStyle.Boulevards)AddCentre(C-v*(reach*.6));
            }

            void AddCentre(CityPoint aim)
            {
                double best=double.MaxValue;
                CityPoint? focus=null;
                foreach(var p in stops)
                {
                    if(Field.Has(p,CityField.Core|CityField.Park|CityField.Industry))continue;
                    bool tooClose=false;
                    foreach(var old in Chronicle.Centres)
                        if(CityPoint.Distance(old,p)<CbdRadius*1.72) {tooClose=true;break;}
                    if(tooClose)continue;
                    double d=CityPoint.Distance(p,aim);
                    if(d<best){focus=p;best=d;}
                }
                if(focus.HasValue)Chronicle.Centres.Add(focus.Value);
            }

            void Across(CityPoint at,CityPoint axis)
            {
                var places=new List<CityPoint>();
                for(int j=-4;j<=4;j++)places.Add(at+axis*(j*step));
                Line(places,false);
            }

            void Loop(double share)
            {
                var places=new List<CityPoint>();
                for(int j=0;j<16;j++)
                {
                    double a=j*Math.PI/8;
                    places.Add(C+u*(Math.Cos(a)*reach*share)+v*(Math.Sin(a)*reach*share*.85));
                }
                Line(places,true);
            }

            void Line(IReadOnlyList<CityPoint> places,bool loop)
            {
                var line=new List<CityPoint>();
                bool continuous=true;
                foreach(var aim in places)
                {
                    var pick=StopNear(aim,radius);
                    if(!pick.HasValue)continue;
                    var p=pick.Value;
                    foreach(var existing in stops)
                        if(CityPoint.Distance(existing,p)<step*.32){p=existing;break;}
                    if(line.Contains(p))continue;
                    if(line.Count>0)
                    {
                        double d=CityPoint.Distance(p,line[line.Count-1]);
                        if(d<step*.35)continue;
                        if(d>step*2.8){Publish();continuous=false;}
                    }
                    line.Add(p);
                }
                if(loop && continuous && line.Count>=5 && CityPoint.Distance(line[0],line[line.Count-1])<step*2.8)
                    line.Add(line[0]);
                Publish();

                void Publish()
                {
                    if(line.Count>=2)
                    {
                        Chronicle.Transit.Add(line);
                        foreach(var p in line)if(!stops.Contains(p))stops.Add(p);
                    }
                    line=new List<CityPoint>();
                }
            }
        }
    }
}
