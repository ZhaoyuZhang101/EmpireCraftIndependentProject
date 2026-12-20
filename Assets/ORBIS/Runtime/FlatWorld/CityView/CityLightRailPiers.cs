using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal CityLightRailPiers[] RailFeet;

        // Raw supports are planning anchors. A zebra's final station is set
        // only when the real clipped kerbs and intercity approaches exist.
        // Resolve here on the paving worker and publish with that same bed.
        void SeatViaduct(CityGrowth city,CityLayout layout,CityStreetJoin[] joins,int key,
            CityParcelIndex lots,CityPoint centre,double halfExtent)
        {
            if(city.Era<5 || city.Population<9000 || city.Contracts!=null || city.Site.UnwalledVillage)return;
            var transit=layout.LightRail(city);
            if(transit.Lines.Count==0)return;
            var reserved=new CityParcelIndex();
            if(joins!=null)
            foreach(var join in joins)
            {
                var path=join.Path(key);
                double half=join.A==key?join.HalfA:join.HalfB;
                for(int i=1;i<path.Length;i++)reserved.Strip(path[i-1],path[i],half+2.09,city.Site.HalfExtent+45);
            }
            if(lots==null)
            {
                lots=new CityParcelIndex();
                foreach(var lot in layout.Lots)
                    foreach(var building in lot.Buildings)lots.Add(building.Footprint);
            }
            var stops=new List<(CityPoint,CityPoint)>();
            if(Signals!=null)
            foreach(var arm in Signals.Arms)
            {
                var start=arm.StopBar;var end=start+arm.Right*arm.Drive;
                stops.Add((new CityPoint(start.x,start.y),new CityPoint(end.x,end.y)));
            }
            RailFeet=new CityLightRailPiers[transit.Lines.Count];
            foreach(var line in transit.Lines)
            {
                var fit=CityLightRailPiers.Fit(line,city.Graph,Crossings,reserved,lots,stops,transit);
                RailFeet[line.Number-1]=fit;
                if(fit.Seats.Length==0)continue;
                foreach(var seat in fit.Seats)
                {
                    if(!seat.Portal)continue;
                    var p=line.At(seat.Metres);var wing=line.Along(seat.Metres).Perp*seat.Half;
                    KeepClear(p-wing);KeepClear(p+wing);
                }
                foreach(var m in fit.Medians)
                {
                    var mid=line.At((m.Start+m.End)*.5)-centre;
                    if(Math.Max(Math.Abs(mid.X),Math.Abs(mid.Y))>halfExtent+(m.End-m.Start)*.5+2)continue;
                    RaiseMedian(line,m.Start,m.End);
                }
            }
        }

        // Geometry and paint share stationing through eased bends. A narrow
        // asphalt wearing course replaces the original centre paint only
        // along this actual island, retaining both road arms at a crossing.
        void RaiseMedian(CityLightRail.Line line,double start,double end)
        {
            const double radius=CityLightRailPiers.MedianWidth*.5;
            const float high=RoadY+(float)CityLightRailPiers.MedianHeight;
            var face=C(143,141,132);var stone=C(205,202,187);var grass=C(112,146,78);
            double a=start+radius,b=end-radius,mid=(a+b)*.5;
            var shift=new Vector4(0,0,0,2.44f);
            markings??=PaintStream();
            FillMarkings();
            int paint=vertices.Count;
            PaintBand(start-1.28);
            for(int i=1;i<line.Metres.Count-1;i++)
                if(line.Metres[i]>start && line.Metres[i]<end)PaintBand(line.Metres[i]);
            PaintBand(end+1.28);

            void PaintBand(double d)
            {
                var u=line.Along(d);
                var p=line.At(d)+u*(d-Math.Clamp(d,0,line.Length));
                int n=vertices.Count;
                for(int side=-1;side<=1;side+=2)
                {
                    var q=p+u.Perp*(side*1.02);
                    Vertex(V(q,RoadY+.008f),Vector3.up,C(105,105,101),
                        new Vector2((float)(d-mid),side*1.02f),Surface.Avenue,(float)((end-start)*.5));
                    markings.Add(shift);
                }
                if(n==paint)return;
                Triangle(n-2,n-1,n);Triangle(n-1,n+1,n);
            }

            int last=-1;
            Strip(a);
            for(int i=1;i<line.Metres.Count-1;i++)
                if(line.Metres[i]>a+.01 && line.Metres[i]<b-.01)Strip(line.Metres[i]);
            Strip(b);
            CapEnd(a,-1);CapEnd(b,1);

            void Grass(CityPoint p)=>Vertex(V(p,high),Vector3.up,grass,
                new Vector2((float)p.X,(float)p.Y),Surface.Grass,0);

            // Each section shares vertices with its neighbours. The turf
            // and 14 cm stone coping meet exactly at the inner ring.
            void LipAt(CityPoint p,CityPoint side)
            {
                var outer=p+side*radius;var inner=p+side*(radius-.14);
                Vertex(V(outer,high),Vector3.up,stone,default,Surface.Plain,0);
                Vertex(V(inner,high),Vector3.up,stone,default,Surface.Plain,0);
                Grass(inner);
            }
            void Link(int from,int to)
            {
                var a=vertices[from];var b=vertices[to];
                var normal=Vector3.Cross(b-a,Vector3.up).normalized;
                if(Vector3.Dot(normal,a-vertices[from+1])<0)normal=-normal;
                Wall(new CityPoint(a.x,a.z),new CityPoint(b.x,b.z),RoadY,high,normal,face);
                Triangle(from,from+1,to);
                Triangle(from+1,to+1,to);
            }
            void Strip(double d)
            {
                var p=line.At(d);var normal=line.Along(d).Perp;
                int n=vertices.Count;
                LipAt(p,normal);LipAt(p,normal*-1);
                if(last>=0)
                {
                    Link(last,n);Link(last+3,n+3);
                    Triangle(last+2,last+5,n+2);Triangle(last+5,n+5,n+2);
                }
                last=n;
            }
            void CapEnd(double d,int sign)
            {
                var p=line.At(d);var u=line.Along(d);
                int n=vertices.Count;
                Grass(p);
                int previous=-1;
                int steps=lowDetail?5:10;
                for(int k=0;k<=steps;k++)
                {
                    double angle=k*Math.PI/steps;
                    int j=vertices.Count;
                    LipAt(p,u.Perp*Math.Cos(angle)+u*(sign*Math.Sin(angle)));
                    if(previous>=0)
                    {
                        Link(previous,j);
                        Triangle(n,previous+2,j+2);
                    }
                    previous=j;
                }
            }
        }
    }
}
