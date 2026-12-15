using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityTwinSurvey
    {
        // Estimate the same land budget and walk-distance front as Foothold.
        // No second growth graph and no town needs to be in the street cache.
        // Intersect the common supporting lines with the municipal bisector.
        static (int lo,int hi) Envelope(TownSite a,TownSite b,IReadOnlyList<TownSite> all,
            Vector2 normal,Vector2 along,Vector2 mid,Func<Vector2,bool> ground)
        {
            var points=new List<CityPoint>();
            var limits=new List<(Vector2 dir,float span)>();
            const int n=40;
            var rays=new (Vector2 dir,float max,float scale)[n];
            float r=(float)Math.Sqrt(CityGrowth.TargetArea(0,600)/Math.PI);
            void Trace(TownSite seat,Vector2 origin)
            {
                limits.Clear();
                foreach(var other in all)
                {
                    if(other==null || other.Key==seat.Key || other.Scale<=0)continue;
                    var v=a.LocalMetres(other.Location)-origin;
                    float d=v.magnitude;
                    if(d>.1 && d<318)limits.Add((v/d,d*(other.Village?.62f:.5f)-4));
                }
                bool constrained=false;
                for(int k=0;k<n;k++)
                {
                    float angle=k*Mathf.PI*2/n;
                    var u=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    float max=r*1.48f;
                    foreach(var l in limits)
                    {
                        float amount=Vector2.Dot(u,l.dir);
                        if(amount>0)max=Mathf.Min(max,l.span/amount);
                    }
                    for(float d=14;d<=max;d+=10)
                    {
                        if(ground(origin+u*d))continue;
                        max=Mathf.Max(0,d-7);break;
                    }
                    constrained|=max<r+3;
                    rays[k]=(u,max,Mathf.Abs(u.x)+Mathf.Abs(u.y));
                }
                float lo=0,hi=r*2.1f;
                for(int step=0;step<11;step++)
                {
                    float budget=(lo+hi)*.5f;
                    float sum=0;
                    foreach(var ray in rays)
                    {
                        float d=Mathf.Min(ray.max,budget/ray.scale);
                        sum+=d*d;
                    }
                    if(sum<n*r*r)lo=budget;else hi=budget;
                }
                foreach(var ray in rays)
                {
                    var p=origin-mid+ray.dir*Mathf.Min(ray.max,constrained?hi/ray.scale:r);
                    points.Add(new CityPoint(Vector2.Dot(p,normal),Vector2.Dot(p,along)));
                }
            }
            Trace(a,Vector2.zero);
            Trace(b,mid*2);
            var hull=CityGeometry.ConvexHull(points);
            double lower=0,upper=0;
            for(int i=0;i<hull.Count;i++)
            {
                var p=hull[i];var q=hull[(i+1)%hull.Count];
                if(p.X*q.X>0 || Math.Abs(q.X-p.X)<.001)continue;
                double y=p.Y-(q.Y-p.Y)*(p.X/(q.X-p.X));
                lower=Math.Min(lower,y);upper=Math.Max(upper,y);
            }
            return ((int)Math.Floor(lower),(int)Math.Ceiling(upper));
        }
    }
}
