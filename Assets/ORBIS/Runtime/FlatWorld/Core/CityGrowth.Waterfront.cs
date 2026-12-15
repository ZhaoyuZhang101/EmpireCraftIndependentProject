using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // Area growth alone cannot justify a second curtain. A city on a
        // peninsula can double in area but still have a single viable quay.
        // Check segment pairs so a narrow inlet between two dry corners
        // cannot cut back through the old ring.
        internal static bool SeparateRings(IReadOnlyList<CityPoint> inner,IReadOnlyList<CityPoint> outer,double gap)
        {
            if(inner==null || outer==null || inner.Count<3 || outer.Count<3 || !CityGeometry.Contains(outer,inner[0]))return false;
            for(int i=0;i<inner.Count;i++)
            {
                var a=inner[i];var b=inner[(i+1)%inner.Count];
                double xmin=Math.Min(a.X,b.X)-gap,xmax=Math.Max(a.X,b.X)+gap;
                double ymin=Math.Min(a.Y,b.Y)-gap,ymax=Math.Max(a.Y,b.Y)+gap;
                for(int j=0;j<outer.Count;j++)
                {
                    var p=outer[j];var q=outer[(j+1)%outer.Count];
                    if(p.X<xmin && q.X<xmin || p.X>xmax && q.X>xmax ||
                       p.Y<ymin && q.Y<ymin || p.Y>ymax && q.Y>ymax)continue;
                    if(CityGeometry.Intersect(a,b,p,q,out _,out _) ||
                       CityGeometry.SegmentDistance(a,p,q,out _)<gap || CityGeometry.SegmentDistance(b,p,q,out _)<gap ||
                       CityGeometry.SegmentDistance(p,a,b,out _)<gap || CityGeometry.SegmentDistance(q,a,b,out _)<gap)return false;
                }
            }
            return true;
        }

        // At a long, narrow inlet the historic walk led all the way to the
        // head of the creek. Where an existing crossing now carries through
        // traffic, retain both old streets as local frontage roads.
        internal static Predicate<CityPoint> BypassedQuays(IReadOnlyList<CityPoint> ring,
            IReadOnlyList<(CityPoint a,CityPoint b)> crossings)
        {
            if(ring==null || ring.Count<3 || crossings.Count==0)return null;
            var station=new double[ring.Count+1];
            for(int i=0;i<ring.Count;i++)
                station[i+1]=station[i]+(ring[(i+1)%ring.Count]-ring[i]).Length;
            double circuit=station[ring.Count];
            if(circuit<90)return null;
            double Locate(CityPoint p,out CityPoint foot)
            {
                double best=double.PositiveInfinity,at=0;
                foot=default;
                for(int i=0;i<ring.Count;i++)
                {
                    var a=ring[i];var b=ring[(i+1)%ring.Count];
                    double d=CityGeometry.SegmentDistance(p,a,b,out double t);
                    if(d>=best)continue;
                    best=d;foot=CityPoint.Lerp(a,b,t);
                    at=station[i]+(station[i+1]-station[i])*t;
                }
                return at;
            }
            var bypasses=new List<(double from,double length)>();
            foreach(var (a,b) in crossings)
            {
                if((a-b).Length>95)continue;
                double lo=Locate(a,out var p);double hi=Locate(b,out var q);
                if((p-a).Length>22 || (q-b).Length>22)continue;
                double across=(q-p).Length;
                if(across<7 || across>85 || CityPoint.Dot((p-q).Normalized,(a-b).Normalized)<.63)continue;
                if(lo>hi)(lo,hi)=(hi,lo);
                double distance=hi-lo;
                if(distance>circuit*.5){lo=hi;distance=circuit-distance;}
                if(distance>=Math.Max(48,across*2.3) && distance<Math.Min(500,circuit*.38))
                    bypasses.Add((lo,distance));
            }
            if(bypasses.Count==0)return null;
            return p=>
            {
                double at=Locate(p,out _);
                foreach(var section in bypasses)
                {
                    double delta=at-section.from;
                    if(delta<0)delta+=circuit;
                    if(delta<section.length)return true;
                }
                return false;
            };
        }

        List<(CityPoint,CityPoint)> SurveyShortcuts()
        {
            var result=new List<(CityPoint,CityPoint)>();
            if(Graph.Survey==null)return result;
            foreach(var e in Graph.Edges)
            {
                if(!e.Alive || !e.Bridge || e.Class<StreetClass.Arterial || e.Class==StreetClass.Rail)continue;
                var a=Graph.PA(e);var b=Graph.PB(e);
                if(Graph.Degree(e.A)<2 || Graph.Degree(e.B)<2 || (a-b).Length>95)continue;
                result.Add((a,b));
            }
            return result;
        }
    }
}
