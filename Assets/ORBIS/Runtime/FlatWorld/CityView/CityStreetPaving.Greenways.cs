using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal int ParkConnections { get; private set; }

        // The shared node is a real point on the existing clipped sidewalk.
        // Leave both the traffic graph and the road paint untouched.
        void PaveGreenways(CityGrowth city,CityLayout layout,CityPoint centre,double extent)
        {
            foreach(var spine in layout.Greenways)
            {
                if(spine.Length<2)continue;
                var a=spine[0];var exit=spine[1];
                if(Math.Max(Math.Abs(a.X-centre.X),Math.Abs(a.Y-centre.Y))>extent+170)
                    {WholePlan=false;continue;}
                var u=(exit-a).Normalized;
                var end=a+u*Math.Min(25,(exit-a).Length);
                double best=double.PositiveInfinity;
                int first=-1;
                CityPoint start=default;
                for(int i=0;i<Footways.Count;i++)
                {
                    var (p,q,_)=Footways[i];
                    if(!CityGeometry.Intersect(a,end,p,q,out double t,out _) || t<.01 || t>=best)continue;
                    // Only the sidewalk on our side of the parent avenue.
                    if(Math.Abs(CityPoint.Dot(u,(q-p).Normalized))>.87)continue;
                    first=i;best=t;start=CityPoint.Lerp(a,end,t);
                }
                if(first<0)continue;
                Cut(first,start);
                ParkConnections++;
                var last=start;
                for(int k=1;k<spine.Length;k++)
                {
                    var p=spine[k];
                    var axis=(p-last).Normalized;double length=(p-last).Length;
                    if(length<.05)continue;
                    var mid=(p+last)*.5;
                    if(layout.IsResidentialWalk(spine))
                    {
                        var border=CityGeometry.Quad(mid,axis,length*.5,3.82);
                        Floor(new List<CityPoint>(border),.041f,C(121,151,89),Surface.Grass,axis);
                    }
                    var path=CityGeometry.Quad(mid,axis,length*.5+.08,1.29);
                    var curb=CityGeometry.Quad(mid,axis,length*.5+.08,1.45);
                    Floor(new List<CityPoint>(curb),.045f,C(132,124,102),Surface.Setts,axis);
                    Floor(new List<CityPoint>(path),.052f,C(221,207,176),Surface.Flags,axis);
                    Footways.Add((last,p,1.18f));
                    last=p;
                }
                // A rounded gravel landing, not a street with a painted
                // stop bar or a traffic light in front of a stand of trees.
                var cap=new List<CityPoint>(16);
                for(int i=0;i<16;i++)cap.Add(last+CityPoint.FromAngle(i*Math.PI/8,1.36));
                Floor(cap,.053f,C(218,204,174),Surface.Flags,u);
            }
        }
    }
}
