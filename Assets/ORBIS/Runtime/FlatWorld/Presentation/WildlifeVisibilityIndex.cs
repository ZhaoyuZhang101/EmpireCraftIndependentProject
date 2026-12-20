using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Buckets contain indices, so sprite animation and picking still use the same
    // actor buffers. The simulation continues to advance the entire population.
    internal sealed class WildlifeVisibilityIndex
    {
        const int Size=16;
        int width,height,columns,rows;
        int[] head=Array.Empty<int>(),next=Array.Empty<int>();
        readonly List<int> visible=new();

        internal void Reset(int mapWidth,int mapHeight,int count)
        {
            width=mapWidth;
            height=mapHeight;
            columns=(width+Size-1)/Size;
            rows=(height+Size-1)/Size;
            if(head.Length<columns*rows)head=new int[columns*rows];
            if(next.Length<count)next=new int[count];
            Array.Fill(head,-1,0,columns*rows);
        }

        internal void Add(int index,double x,double y)
        {
            int col=(int)Math.Floor(x-Math.Floor(x/width)*width)/Size;
            int row=Math.Clamp((int)y/Size,0,rows-1);
            int cell=row*columns+Math.Min(columns-1,col);
            next[index]=head[cell];
            head[cell]=index;
        }

        // Map longitude wraps. A spherical cap reaching a pole spans every
        // longitude, while the latitude range can still reject entire rows.
        internal List<int> Query(double u,double v,double radius)
        {
            visible.Clear();
            double latitude=Math.Abs(v-.5)*Math.PI;
            double lon=latitude+radius>=Math.PI*.5 ? .5 :
                Math.Asin(Math.Min(1,Math.Sin(radius)/Math.Cos(latitude)))/(2*Math.PI);
            double centre=(u-Math.Floor(u))*width;
            int bottom=Math.Max(0,(int)Math.Floor((v-radius/Math.PI)*height-1e-6)/Size);
            int top=Math.Min(rows-1,(int)Math.Floor((v+radius/Math.PI)*height+1e-6)/Size);
            int left=(int)Math.Floor(centre-lon*width-1e-6);
            int right=(int)Math.Floor(centre+lon*width+1e-6);
            int first=((left%width+width)%width)/Size;
            int last=(right%width)/Size;
            bool wrapped=left<0 || right>=width;
            int span=right-left+1>=width ? columns : wrapped ? Math.Min(columns,columns-first+last+1) : last-first+1;
            for(int row=bottom;row<=top;row++)
            for(int n=0;n<span;n++)
            {
                int cell=row*columns+(first+n)%columns;
                for(int i=head[cell];i>=0;i=next[i])visible.Add(i);
            }
            // Preserve draw and tie-breaking order across a bucket boundary.
            visible.Sort();
            return visible;
        }
    }
}
