using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Built once from a published layout. Keep only eave polygons and bin references,
    // so that a funded road can still avoid an off-screen town after its map is evicted.
    public sealed class CityParcelIndex
    {
        const double Cell = 36;
        readonly Dictionary<(int x,int y),List<CityPoint[]>> occupied = new();
        int left = int.MaxValue, bottom = int.MaxValue, right = int.MinValue, top = int.MinValue;
        public double Radius { get; private set; }
        static int Bin(double at) => (int)Math.Floor(at/Cell);

        // Separate from the building index: roads reserve ground for planting but
        // are still legal junctions. Split long diagonals to limit bucket occupancy.
        public static CityParcelIndex Paving(CityGrowth city,double half)
        {
            var index=new CityParcelIndex();
            foreach(var e in city.Graph.Edges)
            {
                if (!e.Alive) continue;
                index.Strip(city.Graph.PA(e),city.Graph.PB(e),city.Graph.PavedHalfWidth(e.Class),half);
            }
            foreach(var w in city.Walls)
            {
                if(w.Demolished || w.Outline==null)continue;
                for(int i=0;i<w.Outline.Count;i++)
                    index.Strip(w.Outline[i],w.Outline[(i+1)%w.Outline.Count],CityLayout.WallClearance(w),half);
            }
            return index;
        }

        public void Strip(CityPoint a,CityPoint b,double radius,double limit)
        {
            double length=CityPoint.Distance(a,b);
            if(length<.01)return;
            var dir=(b-a).Normalized;
            int count=(int)Math.Ceiling(length/(Cell*2));
            double step=length/count;
            for(int j=0;j<count;j++)
            {
                var mid=a+dir*((j+.5)*step);
                if (Math.Max(Math.Abs(mid.X),Math.Abs(mid.Y))>limit+step*.5+radius)continue;
                Add(CityGeometry.Quad(mid,dir,step*.5+radius,radius));
            }
        }

        public void Add(CityPoint[] roof)
        {
            if (roof == null || roof.Length < 3) return;
            int x0=int.MaxValue, y0=int.MaxValue, x1=int.MinValue, y1=int.MinValue;
            foreach(var p in roof)
            {
                int x=Bin(p.X),y=Bin(p.Y);
                x0=Math.Min(x0,x); y0=Math.Min(y0,y);
                x1=Math.Max(x1,x); y1=Math.Max(y1,y);
                Radius=Math.Max(Radius,p.Length);
            }
            left=Math.Min(left,x0); right=Math.Max(right,x1);
            bottom=Math.Min(bottom,y0); top=Math.Max(top,y1);
            for(int x=x0;x<=x1;x++)
            for(int y=y0;y<=y1;y++)
            {
                if (!occupied.TryGetValue((x,y),out var list)) occupied[(x,y)]=list=new List<CityPoint[]>(4);
                list.Add(roof);
            }
        }

        public bool Blocked(CityPoint a, CityPoint b, double halfWidth) => FirstHit(a,b,halfWidth)!=null;

        public CityPoint[] FirstHit(CityPoint a, CityPoint b, double halfWidth)
        {
            int x0=Math.Max(left,Bin(Math.Min(a.X,b.X)-halfWidth));
            int x1=Math.Min(right,Bin(Math.Max(a.X,b.X)+halfWidth));
            int y0=Math.Max(bottom,Bin(Math.Min(a.Y,b.Y)-halfWidth));
            int y1=Math.Min(top,Bin(Math.Max(a.Y,b.Y)+halfWidth));
            if (x1<x0 || y1<y0) return null;
            for(int x=x0;x<=x1;x++)
            for(int y=y0;y<=y1;y++)
            {
                if (!occupied.TryGetValue((x,y),out var list)) continue;
                foreach (var roof in list)
                    if (CityGeometry.TouchesParcel(a,b,halfWidth,roof)) return roof;
            }
            return null;
        }
    }
}
