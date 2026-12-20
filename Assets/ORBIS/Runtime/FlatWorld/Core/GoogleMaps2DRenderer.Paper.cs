using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class GoogleMaps2DRenderer
    {
        // Render an immutable survey into a viewport, not a world-sized
        // texture. Only the visible fraction is sampled on the worker.
        sealed partial class Paper
        {
            readonly GoogleMaps2DRenderer map;
            readonly CityMapViewport view;
            readonly CityMapSheet sheet;
            readonly byte[] pixels;
            readonly int width,height;
            readonly double scale;
            readonly CityTheme theme;
            readonly double hour;
            readonly float[] observed;
            readonly double design;
            double[] crossings=new double[16];

            internal Paper(GoogleMaps2DRenderer map,CityMapViewport view,CityTheme theme,double hour,float[] observed,double design)
            {
                this.map=map;this.view=view;this.theme=theme;this.hour=hour;this.observed=observed;
                this.design=design;
                sheet=new CityMapSheet(view,theme);pixels=sheet.Pixels;
                width=view.Width;height=view.Height;scale=view.Scale;
            }

            static int Mix(int a,int b,double t)
            {
                t=Math.Clamp(t,0,1);
                int Blend(int k)=>(int)(((a>>k)&255)*(1-t)+((b>>k)&255)*t+.5);
                return (Blend(16)<<16)|(Blend(8)<<8)|Blend(0);
            }

            void Ink(int x,int y,int colour,double alpha=1)
            {
                int k=4*((height-1-y)*width+x);
                if(alpha>=.999)
                {
                    pixels[k]=(byte)(colour>>16);pixels[k+1]=(byte)(colour>>8);pixels[k+2]=(byte)colour;
                }
                else
                {
                    pixels[k]=(byte)(pixels[k]*(1-alpha)+((colour>>16)&255)*alpha+.5);
                    pixels[k+1]=(byte)(pixels[k+1]*(1-alpha)+((colour>>8)&255)*alpha+.5);
                    pixels[k+2]=(byte)(pixels[k+2]*(1-alpha)+(colour&255)*alpha+.5);
                }
                pixels[k+3]=255;
            }

            bool Visible(CityPoint point,double radius)
            {
                var p=view.Pixel(point);
                return p.X>=-radius && p.Y>=-radius && p.X<=width+radius && p.Y<=height+radius;
            }

            // Fill true parcel outlines, including concave ones. The
            // horizontal edge coverage remains fractional at any zoom.
            void Fill(IReadOnlyList<CityPoint> poly,int colour,double alpha=1,double dx=0,double dy=0,bool grading=false)
            {
                if(poly==null || poly.Count<3)return;
                int n=poly.Count;
                var a=view.Pixel(poly[n-1]);
                double top=a.Y,bottom=a.Y,left=a.X,right=a.X;
                for(int i=0;i<n;i++)
                {
                    var q=view.Pixel(poly[i]);
                    top=Math.Min(top,q.Y);bottom=Math.Max(bottom,q.Y);
                    left=Math.Min(left,q.X);right=Math.Max(right,q.X);
                }
                if(right+dx<0 || left+dx>width || top+dy>=height || bottom+dy<=0)return;
                if(n>crossings.Length)crossings=new double[n+8];
                int y0=Math.Max(0,(int)Math.Floor(top+dy)),y1=Math.Min(height,(int)Math.Ceiling(bottom+dy));
                for(int y=y0;y<y1;y++)
                {
                    double fy=y+.5-dy;
                    int count=0;
                    for(int i=0;i<n;i++)
                    {
                        var b=view.Pixel(poly[i]);
                        if((a.Y>fy)!=(b.Y>fy))
                            crossings[count++]=a.X+dx+(fy-a.Y)*(b.X-a.X)/(b.Y-a.Y);
                        a=b;
                    }
                    if(count==2 && crossings[0]>crossings[1])(crossings[0],crossings[1])=(crossings[1],crossings[0]);
                    else if(count>2)Array.Sort(crossings,0,count);
                    for(int k=0;k+1<count;k+=2)
                    {
                        double start=Math.Max(0,crossings[k]),end=Math.Min(width,crossings[k+1]);
                        int x0=(int)Math.Floor(start),x1=(int)Math.Ceiling(end);
                        if(end<=start)continue;
                        for(int x=x0;x<x1;x++)
                            if(!grading || MayGrade(x,y))Ink(x,y,colour,alpha*Math.Min(1,Math.Min(end,x+1)-Math.Max(start,x)));
                    }
                }
            }

            void Border(IReadOnlyList<CityPoint> poly,double radius,int colour,double opacity=1)
            {
                if(poly==null || poly.Count<2)return;
                for(int i=0;i<poly.Count;i++)Line(poly[i],poly[(i+1)%poly.Count],radius,colour,opacity);
            }

            void Line(CityPoint a,CityPoint b,double radius,int colour,double opacity=1,double period=0,double phase=0)
            {
                var p=view.Pixel(a);var q=view.Pixel(b);
                double pad=radius+.6;
                if(Math.Max(p.X,q.X)<-pad || Math.Min(p.X,q.X)>width+pad ||
                   Math.Max(p.Y,q.Y)<-pad || Math.Min(p.Y,q.Y)>height+pad)return;
                var v=q-p;double l2=CityPoint.Dot(v,v);
                double len=Math.Sqrt(l2);
                double lenInv=l2>1e-9?1/l2:0;
                // Scan along the longer axis. A single diagonal trunk need
                // not visit a million unrelated pixels on either side.
                bool steep=Math.Abs(v.Y)>Math.Abs(v.X);
                double x0=steep?p.Y:p.X,y0=steep?p.X:p.Y;
                double dx=steep?v.Y:v.X,dy=steep?v.X:v.Y;
                double delta=Math.Abs(dx)>1e-8?dy/dx:0;
                int start=Math.Max(0,(int)Math.Floor(Math.Min(x0,x0+dx)-pad));
                int end=Math.Min(steep?height:width,(int)Math.Ceiling(Math.Max(x0,x0+dx)+pad));
                double limit=pad*pad;
                double reach=pad*Math.Sqrt(1+delta*delta);
                for(int x=start;x<end;x++)
                {
                    double s=x+.5-x0;
                    double edge=y0+delta*s;
                    int bottom=Math.Max(0,(int)Math.Floor(edge-reach));
                    int top=Math.Min(steep?width:height,(int)Math.Ceiling(edge+reach));
                    for(int y=bottom;y<top;y++)
                    {
                        double t=y+.5-y0;
                        double f=Math.Clamp((s*dx+t*dy)*lenInv,0,1);
                        double u=s-dx*f,w=t-dy*f,d=u*u+w*w;
                        if(d>limit || period>0 && (phase+len*f)%period>=period*.54)continue;
                        double weight=Math.Min(1,radius+.5-Math.Sqrt(d))*opacity;
                        if(weight>0)Ink(steep?y:x,steep?x:y,colour,weight);
                    }
                }
            }

            void Path(IReadOnlyList<CityPoint> points,double radius,int colour,double opacity=1,double dash=0)
            {
                double phase=0;
                for(int i=1;i<points.Count;i++)
                {
                    Line(points[i-1],points[i],radius,colour,opacity,dash,phase);
                    if(dash>0)phase+=(points[i]-points[i-1]).Length*scale;
                }
            }
        }
    }
}
