using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // A walk inset behind a short wall tooth can acquire a new acute
        // turn even after the *outer* survey was faired. Round only those
        // teeth before allocating gates. The original curtain and every
        // later generation of street centrelines stay untouched.
        List<CityPoint> EaseInnerCourse(List<CityPoint> street,List<CityPoint> curtain)
        {
            if(street.Count<5 || Graph.Survey==null)return street;
            double half=Graph.LimitedFrontage ? 5.36 : 11.18;
            var line=new List<CityPoint>(street.Count);
            int n=street.Count;
            double Gap(CityPoint p)
            {
                double best=double.MaxValue;
                for(int j=0;j<curtain.Count;j++)
                    best=Math.Min(best,CityGeometry.SegmentDistance(p,curtain[j],curtain[(j+1)%curtain.Count],out _));
                return best;
            }
            for(int k=0;k<n;k++)
            {
                var a=street[(k+n-1)%n];var p=street[k];var b=street[(k+1)%n];
                var u=p-a;var v=b-p;
                double angle=CityGeometry.AngleBetween(u,v,true);
                if(angle<31*Math.PI/180 || Math.Min(u.Length,v.Length)<.58)
                {line.Add(p);continue;}
                double reach=Math.Min(Math.Min(u.Length,v.Length)*.42,Math.Tan(angle*.5)*half*2.65);
                int segments=Math.Clamp((int)Math.Ceiling(angle*180/(Math.PI*22)),2,8);
                // Around a concave point an inset chord runs *towards*
                // the wall. Limit its excursion to local available space.
                bool inward=CityPoint.Cross(u,v)>0;
                double gap=inward?0:Math.Min(5.35,Gap(p)*.84);
                bool made=false;
                for(int retry=0;retry<5 && reach>.24;retry++,reach*=.63)
                {
                    var l=p-u.Normalized*reach;var r=p+v.Normalized*reach;
                    var arc=new List<CityPoint>(segments+1){l};
                    bool inside=true;
                    for(int j=1;j<=segments;j++)
                    {
                        double t=(double)j/segments;
                        var z=CityPoint.Lerp(CityPoint.Lerp(l,p,t),CityPoint.Lerp(p,r,t),t);
                        var last=arc[arc.Count-1];
                        if((z-last).Length<.14 || !DryLine(last,z,2) ||
                           !CityGeometry.Contains(curtain,z) || gap>0 && Gap(z)<gap)
                        {inside=false;break;}
                        arc.Add(z);
                    }
                    if(!inside)continue;
                    line.AddRange(arc);made=true;break;
                }
                if(!made)line.Add(p);
            }
            if(line.Count==n || !CityGeometry.Contains(line,C) ||
               CityGeometry.SignedArea(line)<CityGeometry.SignedArea(street)*.96)return street;
            for(int i=0;i<line.Count;i++)
            {
                var a=line[i];var b=line[(i+1)%line.Count];
                if((a-b).Length<.12)return street;
                for(int j=i+2;j<line.Count;j++)
                {
                    if(i==0 && j==line.Count-1)continue;
                    var c=line[j];var d=line[(j+1)%line.Count];
                    if(Math.Min(a.X,b.X)>Math.Max(c.X,d.X) || Math.Max(a.X,b.X)<Math.Min(c.X,d.X) ||
                       Math.Min(a.Y,b.Y)>Math.Max(c.Y,d.Y) || Math.Max(a.Y,b.Y)<Math.Min(c.Y,d.Y))continue;
                    if(CityGeometry.Intersect(a,b,c,d,out _,out _))return street;
                }
            }
            return line;
        }

        // A flood fill measures developable land, not road curvature. Survey
        // the future boulevard while the old inner walk is still being planned.
        // It is too late to move its centre line when the wall comes down:
        // side streets, plots and surviving gates already use these coordinates.
        List<CityPoint> ShoreBoulevard(List<CityPoint> trace)
        {
            if(trace==null || trace.Count<4 || Graph.Survey==null)return trace;
            double area=CityGeometry.SignedArea(trace);
            if(area<1100)return trace;
            double perimeter=0;
            for(int i=0;i<trace.Count;i++)
                perimeter+=(trace[i]-trace[(i+1)%trace.Count]).Length;
            // A small, already round harbour needs its original shopfronts.
            // A second inset on a compact island loses an entire housing row.
            if(4*Math.PI*area>perimeter*perimeter*.835)return trace;
            double half=Graph.LimitedFrontage ? 5.36 : 11.18;
            double pitch=Graph.LimitedFrontage ? 4.8 : 6.4;
            var line=new List<CityPoint>(trace.Count*2);
            for(int i=0;i<trace.Count;i++)
            {
                var a=trace[i];var b=trace[(i+1)%trace.Count];
                int n=(int)Math.Ceiling((b-a).Length/pitch);
                for(int j=0;j<n;j++)line.Add(CityPoint.Lerp(a,b,(double)j/n));
            }
            if(line.Count<6)return trace;
            // Keep the two shoulders on the same bank. An obstructed shoulder
            // constrains just its local arc, not every bend of the peninsula.
            bool Fits(CityPoint a,CityPoint b,double w)
            {
                int n=Math.Max(1,(int)Math.Ceiling((b-a).Length/1.45));
                var edge=(b-a).Normalized.Perp*w;
                for(int i=0;i<=n;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/n);
                    if(!Dry(p) || !Dry(p+edge) || !Dry(p-edge))return false;
                }
                return true;
            }
            CityPoint Along(int i,int direction,double offset)
            {
                var a=line[i];
                for(int k=1;k<line.Count;k++)
                {
                    i=(i+line.Count+direction)%line.Count;
                    var b=line[i];double d=(b-a).Length;
                    if(d>=offset)return CityPoint.Lerp(a,b,offset/d);
                    offset-=d;a=b;
                }
                return a;
            }
            // Re-sample in metres, not by vertex index. The original shoreline
            // can have forty short survey posts immediately next to one chord.
            void Compact(double threshold)
            {
                if(line.Count<8)return;
                int count=0;
                var retained=new List<CityPoint>();
                for(int i=0;i<line.Count;i++)
                {
                    var a=retained.Count==0?line[line.Count-1]:retained[retained.Count-1];
                    var p=line[i];var b=line[(i+1)%line.Count];
                    double left=(a-p).Length,right=(b-p).Length;
                    if(line.Count-count>8 && (Math.Min(left,right)<threshold ||
                       CityGeometry.SegmentDistance(p,a,b,out _)<.115 && left+right<34) &&
                       DryLine(a,b,2) && CityGeometry.SegmentDistance(C,a,b,out _)>.2)
                    {count++;continue;}
                    retained.Add(p);
                }
                line=retained;
            }
            bool Simple()
            {
                int n=line.Count;
                if(!CityGeometry.Contains(line,C) || CityGeometry.SignedArea(line)<area*.82)return false;
                for(int i=0;i<n;i++)
                {
                    var a=line[i];var b=line[(i+1)%n];
                    if((a-b).Length<.14 || !DryLine(a,b,2))return false;
                    for(int j=i+2;j<n;j++)
                    {
                        if(i==0 && j==n-1)continue;
                        var c=line[j];var d=line[(j+1)%n];
                        if(Math.Min(a.X,b.X)>Math.Max(c.X,d.X) || Math.Max(a.X,b.X)<Math.Min(c.X,d.X) ||
                           Math.Min(a.Y,b.Y)>Math.Max(c.Y,d.Y) || Math.Max(a.Y,b.Y)<Math.Min(c.Y,d.Y))continue;
                        if(CityGeometry.Intersect(a,b,c,d,out _,out _))return false;
                    }
                }
                return true;
            }
            // First remove metre-scale quantisation, then lay out the long
            // approaches. The two directions use the same snapshot so that a
            // change in polygon start does not move a neighbourhood.
            var result=trace;
            double sweep=Math.Min(Math.Sqrt(area)*.092,half*2+9);
            foreach(double spread in new[]{.50,.92,1,.74,.46,.30})
            {
                var next=new List<CityPoint>(line.Count);
                for(int i=0;i<line.Count;i++)
                {
                    int n=line.Count;
                    var a=line[(i+n-1)%n];var p=line[i];var b=line[(i+1)%n];
                    double span=spread*sweep;
                    CityPoint Pair(double d)=>(Along(i,-1,d)+Along(i,1,d))*.5;
                    var target=Pair(span)*.24+Pair(span*.61)*.38+Pair(span*.31)*.38;
                    if((target-p).Length<.025){next.Add(p);continue;}
                    double width=Math.Max(8.85,half+.22);
                    if(!Clear(p,width))width=Clear(p,half+.22)?half+.22:2.05;
                    // Try moving the proposed tangent point without clipping
                    // an isthmus. In a tight inlet a smaller move still helps.
                    for(double weight=1;weight>=.12;weight*=.5)
                    {
                        var q=CityPoint.Lerp(p,target,weight);
                        if(!Clear(q,width) || !DryLine(p,q,2))continue;
                        var prev=next.Count>0?next[next.Count-1]:a;
                        if(!DryLine(prev,q,2) || !DryLine(q,b,2))continue;
                        // Do not allow a single narrow neighbour to freeze
                        // every vertex of a broad bank. Enforce a full-width
                        // ribbon where the old and new shoulders both fit.
                        if(width>=half && (!Fits(prev,q,half) && Fits(prev,line[i],half) ||
                           !Fits(q,b,half) && Fits(line[i],b,half)))continue;
                        p=q;break;
                    }
                    next.Add(p);
                }
                line=next;
                Compact(pitch*.68);
                if(Simple())result=line;
            }
            return result;
        }
    }
}
