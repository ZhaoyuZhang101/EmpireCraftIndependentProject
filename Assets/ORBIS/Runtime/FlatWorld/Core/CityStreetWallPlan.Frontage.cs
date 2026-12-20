using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetWallPlan
    {
        // A coastal arterial and a service lane can leave no room for masonry
        // between them. Move the entire obstructed run to one side. Unlike the
        // short returns, the new frontage can itself have several cross streets.
        static readonly int[] frontageInsets={0,4,-4,8,-8,12,-12};

        bool FitFrontage(CityStreetGraph streets,ICityTerrain terrain,CityParcelIndex civic,
            int start,int count,double depth,Action<CityPoint,CityPoint,bool> addDoor,List<Span> result)
        {
            var a=Spans[start].A;
            var b=Spans[(start+count-1)%Spans.Count].B;
            var length=(b-a).Length;
            if(length<11 || length>170 || count==Spans.Count)return false;
            var along=(b-a).Normalized;
            var courses=new List<(CityPoint a,CityPoint b,bool door,bool wet)>();
            var bands=new List<(double lo,double hi,bool road,bool water)>();
            List<CityBridge> decks=null;

            // Intersect the complete paved rectangle with the depth of the
            // wall. Project just that slice along the course to locate jambs.
            bool Lay(CityPoint l,CityPoint r)
            {
                var run=(r-l).Length;
                if(run<2.4 || civic.Blocked(l,r,depth+.35) || !DryThreshold(l,r,terrain))return false;
                var axis=(r-l).Normalized;
                var normal=axis.Perp*winding;
                double band=depth+.28;
                bands.Clear();
                foreach(int id in streets.EdgesNear(l,r,9))
                {
                    var edge=streets.Edges[id];
                    if(!edge.Alive || edge.Class>=StreetClass.Expressway)continue;
                    var u=streets.PA(edge);var v=streets.PB(edge);
                    var road=new Pavement(u,v,streets.PavedHalfWidth(edge.Class)+.08);
                    if(road.Clearance(l,r,band,band).Length<.001)continue;
                    double lo=double.MaxValue,hi=double.MinValue;
                    var side=road.Axis.Perp*road.Half;
                    void Clip(CityPoint x,CityPoint y)
                    {
                        double s=CityPoint.Dot(x-l,normal),t=CityPoint.Dot(y-l,normal);
                        if(s>band && t>band || s< -band && t< -band)return;
                        double p=CityPoint.Dot(x-l,axis),q=CityPoint.Dot(y-l,axis);
                        if(Math.Abs(s-t)>1e-8)
                        {
                            double delta=(q-p)/(t-s);
                            p+=(Math.Clamp(s,-band,band)-s)*delta;
                            q+=(Math.Clamp(t,-band,band)-t)*delta;
                        }
                        lo=Math.Min(lo,Math.Min(p,q)); hi=Math.Max(hi,Math.Max(p,q));
                    }
                    Clip(u-side,v-side);Clip(u+side,v+side);
                    Clip(u-side,u+side);Clip(v-side,v+side);
                    // Keep the full mitre out of the street, even at a bend.
                    if(lo<2.55 || hi>run-2.55)return false;
                    bool crossing=CityGeometry.Intersect(u,v,l,r,out var t,out _);
                    bool wet=crossing && !LandExit(streets,terrain,CityPoint.Lerp(u,v,t),road.Axis,normal,ref decks);
                    bands.Add((lo-.2,hi+.2,crossing,wet));
                }
                bands.Sort((x,y)=>x.lo.CompareTo(y.lo));
                void Curtain(double from,double to)
                {
                    int n=(int)Math.Ceiling((to-from)/10);
                    for(int j=0;j<n;j++)
                        courses.Add((l+axis*(from+(to-from)*j/n),l+axis*(from+(to-from)*(j+1)/n),false,false));
                }
                double last=0;
                for(int i=0;i<bands.Count;)
                {
                    var cut=bands[i++];
                    while(i<bands.Count && bands[i].lo<cut.hi+4.25)
                    {
                        var other=bands[i++];
                        cut.hi=Math.Max(cut.hi,other.hi);
                        cut.road|=other.road;
                        cut.water|=other.water;
                    }
                    if(!cut.road || cut.hi-cut.lo>24 || cut.hi-cut.lo<2.2)return false;
                    Curtain(last,cut.lo);
                    courses.Add((l+axis*cut.lo,l+axis*cut.hi,true,cut.water));
                    last=cut.hi;
                }
                Curtain(last,run);
                return true;
            }

            bool CutsExisting(CityPoint p,CityPoint q)
            {
                for(int n=count;n<Spans.Count;n++)
                {
                    var s=Spans[(start+n)%Spans.Count];
                    if(CityGeometry.Intersect(p,q,s.A,s.B,out _,out _) ||
                        CityGeometry.Intersect(a,p,s.A,s.B,out var u,out _) && u>.0001 ||
                        CityGeometry.Intersect(q,b,s.A,s.B,out var v,out _) && v<.9999)return true;
                }
                return false;
            }
            for(int h=6;h<=33;h+=3)
            for(int sign=-1;sign<=1;sign+=2)
            {
                var delta=along.Perp*(h*winding*sign);
                foreach(int left in frontageInsets)
                {
                    var p=a+delta+along*left;
                    courses.Clear();
                    if(!Lay(a,p))continue;
                    int head=courses.Count;
                    foreach(int right in frontageInsets)
                    {
                        if(length-left-right<4)continue;
                        var q=b+delta-along*right;
                        courses.RemoveRange(head,courses.Count-head);
                        if(!Lay(p,q) || !Lay(q,b) || CutsExisting(p,q))continue;
                        foreach(var c in courses)
                        {
                            if(c.door)addDoor(c.a,c.b,c.wet);
                            else result.Add(new Span(c.a,c.b,(c.b-c.a).Normalized.Perp*winding,-1,SectionAt((c.a+c.b)*.5)));
                        }
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
