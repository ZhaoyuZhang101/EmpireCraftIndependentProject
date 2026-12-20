using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Built once from a published layout. Keep only eave polygons and bin references,
    // so that a funded road can still avoid an off-screen town after its map is evicted.
    public sealed class CityParcelIndex
    {
        const double Cell = 36;
        readonly Dictionary<(int x,int y),List<Parcel>> occupied = new();

        // A blade of grass or a trunk tests the same point at both ends.
        // Reject nearby unrelated parcels before walking their polygons.
        readonly struct Parcel
        {
            internal readonly CityPoint[] Roof;
            readonly double x0,y0,x1,y1;

            internal Parcel(CityPoint[] roof)
            {
                Roof=roof;
                x0=x1=roof[0].X; y0=y1=roof[0].Y;
                foreach(var q in roof)
                {
                    x0=Math.Min(x0,q.X); y0=Math.Min(y0,q.Y);
                    x1=Math.Max(x1,q.X); y1=Math.Max(y1,q.Y);
                }
            }

            internal bool Overlaps(double left,double right,double bottom,double top) =>
                x1>=left && x0<=right && y1>=bottom && y0<=top;

            internal bool FirstOverlap(int x,int y,int firstX,int firstY) =>
                (x==firstX || x0>=x*Cell) && (y==firstY || y0>=y*Cell);

            // Project the two extreme corners onto the road normal. A box
            // outside the infinite strip cannot meet the finite capsule.
            // Keep border cases for the original polygon test below.
            internal bool InStrip(CityPoint a,double dx,double dy,double pad)
            {
                double lo=dx*((dx>0?y0:y1)-a.Y)-dy*((dy>0?x1:x0)-a.X);
                if(lo>pad)return false;
                double hi=dx*((dx>0?y1:y0)-a.Y)-dy*((dy>0?x0:x1)-a.X);
                return hi>=-pad;
            }

            internal bool Covers(CityPoint p,double radius)
            {
                if(p.X<x0-radius || p.Y<y0-radius || p.X>x1+radius || p.Y>y1+radius)return false;
                bool inside=false;
                var b=Roof[Roof.Length-1];
                foreach(var a in Roof)
                {
                    if((a.Y>p.Y)!=(b.Y>p.Y) && p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;
                    if(radius>0 && CityGeometry.SegmentDistance(p,b,a,out _)<radius)return true;
                    b=a;
                }
                return inside;
            }
        }
        int left = int.MaxValue, bottom = int.MaxValue, right = int.MinValue, top = int.MinValue;
        public double Radius { get; private set; }
        static int Bin(double at) => (int)Math.Floor(at/Cell);

        // Separate from the building index: roads reserve ground for planting but
        // are still legal junctions. Split long diagonals to limit bucket occupancy.
        public static CityParcelIndex Paving(CityGrowth city,double half)
        {
            var index=new CityParcelIndex();
            if(city.PassengerTerminal is CityRailTerminal terminal)
            {
                index.Add(terminal.Plot);
                index.Add(terminal.Walk);
            }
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
            var parcel=new Parcel(roof);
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
                if (!occupied.TryGetValue((x,y),out var list)) occupied[(x,y)]=list=new List<Parcel>(4);
                list.Add(parcel);
            }
        }

        // Walk populated bins, visiting each footprint in its original
        // southwest bin exactly once. A long diagonal roof spans many bins.
        public void VisitFootprints(Action<CityPoint[]> visit)
        {
            if(visit==null)throw new ArgumentNullException(nameof(visit));
            foreach(var bin in occupied)
            {
                int x=bin.Key.x,y=bin.Key.y;
                foreach(var parcel in bin.Value)
                    if(parcel.FirstOverlap(x,y,left,bottom))visit(parcel.Roof);
            }
        }

        // One vector to the nearest edge of each nearby convex roof. Callers
        // have already tested the trunk itself and reuse the output list.
        public void NearbyEaves(CityPoint root,double reach,List<CityPoint> offsets)
        {
            offsets.Clear();
            int x0=Math.Max(left,Bin(root.X-reach)), x1=Math.Min(right,Bin(root.X+reach));
            int y0=Math.Max(bottom,Bin(root.Y-reach)), y1=Math.Min(top,Bin(root.Y+reach));
            for(int x=x0;x<=x1;x++)
            for(int y=y0;y<=y1;y++)
            {
                if(!occupied.TryGetValue((x,y),out var list))continue;
                foreach(var parcel in list)
                {
                    // Multi-bin parcels belong to the first shared bin only.
                    if(!parcel.FirstOverlap(x,y,x0,y0) ||
                        !parcel.Overlaps(root.X-reach,root.X+reach,root.Y-reach,root.Y+reach))continue;
                    var p=parcel.Roof[parcel.Roof.Length-1];
                    double best=reach;
                    CityPoint delta=default;
                    foreach(var q in parcel.Roof)
                    {
                        double distance=CityGeometry.SegmentDistance(root,p,q,out double t);
                        if(distance<best)
                        {
                            best=distance;
                            delta=(p-root)+(q-p)*t;
                        }
                        p=q;
                    }
                    if(best<reach)offsets.Add(delta);
                }
            }
        }

        public bool Blocked(CityPoint a, CityPoint b, double halfWidth) => FirstHit(a,b,halfWidth)!=null;

        // A frontage can look across a whole district to the next
        // regional waypoint. A diagonal's bounding box includes most of
        // the town. This boolean query walks the ribbon instead. Callers
        // needing the identity of the first obstacle still use FirstHit.
        public bool BlocksApproach(CityPoint a,CityPoint b,double radius)
        {
            const double eps=1e-6;
            double dx=b.X-a.X,dy=b.Y-a.Y;
            // A point query and a short local lane both fit in a handful of
            // bins. Keep the original allocation-free lookup for those.
            if(radius<0 || Math.Abs(dx)<Cell*2 || Math.Abs(dy)<Cell*2)
                return Blocked(a,b,radius);
            double lo=Math.Min(a.X,b.X)-radius,hi=Math.Max(a.X,b.X)+radius;
            double south=Math.Min(a.Y,b.Y)-radius,north=Math.Max(a.Y,b.Y)+radius;
            int x0=Math.Max(left,Bin(lo)),x1=Math.Min(right,Bin(hi));
            int y0=Math.Max(bottom,Bin(south)),y1=Math.Min(top,Bin(north));
            if(x1<x0 || y1<y0)return false;
            int sx=dx>0?1:-1,sy=dy>0?1:-1;
            double pad=radius+eps;
            double strip=pad*Math.Sqrt(dx*dx+dy*dy);
            for(int x=sx>0?x0:x1;x>=x0 && x<=x1;x+=sx)
            {
                // Every contact has a centreline point in this column
                // expanded by the radius. Its ordinate lies between the
                // two clipped ends, plus at most the same radius.
                double aY=a.Y+dy*Math.Clamp((x*Cell-pad-a.X)/dx,0,1);
                double bY=a.Y+dy*Math.Clamp(((x+1)*Cell+pad-a.X)/dx,0,1);
                int from=Math.Max(y0,Bin(Math.Min(aY,bY)-pad));
                int until=Math.Min(y1,Bin(Math.Max(aY,bY)+pad));
                for(int y=sy>0?from:until;y>=from && y<=until;y+=sy)
                {
                    if(!occupied.TryGetValue((x,y),out var list))continue;
                    foreach(var parcel in list)
                        if(parcel.Overlaps(lo,hi,south,north) && parcel.InStrip(a,dx,dy,strip) &&
                           CityGeometry.TouchesParcel(a,b,radius,parcel.Roof))
                            return true;
                }
            }
            return false;
        }

        // A protected courtyard can be entirely inside a face without
        // touching its boundary. Test each nearby footprint only once.
        internal bool Occupies(IReadOnlyList<CityPoint> face)
        {
            if(face.Count<3 || occupied.Count==0)return false;
            double x0=face[0].X,x1=x0,y0=face[0].Y,y1=y0;
            foreach(var p in face)
            {
                x0=Math.Min(x0,p.X);x1=Math.Max(x1,p.X);
                y0=Math.Min(y0,p.Y);y1=Math.Max(y1,p.Y);
            }
            int loX=Math.Max(left,Bin(x0)),hiX=Math.Min(right,Bin(x1));
            int loY=Math.Max(bottom,Bin(y0)),hiY=Math.Min(top,Bin(y1));
            for(int x=loX;x<=hiX;x++)
            for(int y=loY;y<=hiY;y++)
            {
                if(!occupied.TryGetValue((x,y),out var parcels))continue;
                foreach(var parcel in parcels)
                {
                    if(!parcel.FirstOverlap(x,y,loX,loY) || !parcel.Overlaps(x0,x1,y0,y1))continue;
                    if(CityGeometry.Contains(face,parcel.Roof[0]))return true;
                    for(int i=0;i<face.Count;i++)
                        if(CityGeometry.TouchesParcel(face[i],face[(i+1)%face.Count],.01,parcel.Roof))return true;
                }
            }
            return false;
        }

        // Furthest occupied eave along a terminal street, measured from
        // its parent. Use the full footprint so a long shop, field corner
        // or frontage at a bin edge never loses its entrance.
        internal double LastAddress(CityPoint a,CityPoint b,double reach)
        {
            var u=(b-a).Normalized;
            int loX=Math.Max(left,Bin(Math.Min(a.X,b.X)-reach));
            int hiX=Math.Min(right,Bin(Math.Max(a.X,b.X)+reach));
            int loY=Math.Max(bottom,Bin(Math.Min(a.Y,b.Y)-reach));
            int hiY=Math.Min(top,Bin(Math.Max(a.Y,b.Y)+reach));
            double last=-1;
            for(int x=loX;x<=hiX;x++)
            for(int y=loY;y<=hiY;y++)
            {
                if(!occupied.TryGetValue((x,y),out var parcels))continue;
                foreach(var parcel in parcels)
                {
                    if(!parcel.FirstOverlap(x,y,loX,loY) ||
                       !CityGeometry.TouchesParcel(a,b,reach,parcel.Roof))continue;
                    foreach(var p in parcel.Roof)last=Math.Max(last,CityPoint.Dot(p-a,u));
                }
            }
            return last;
        }

        public CityPoint[] FirstHit(CityPoint a, CityPoint b, double halfWidth) =>
            FirstHitExcept(a,b,halfWidth,null);

        // When checking an existing doorway, ignore that one roof in every
        // bin. A second address or a field still vetoes the change.
        public CityPoint[] FirstHitExcept(CityPoint a,CityPoint b,double halfWidth,CityPoint[] except)
        {
            double minX=Math.Min(a.X,b.X)-halfWidth, maxX=Math.Max(a.X,b.X)+halfWidth;
            double minY=Math.Min(a.Y,b.Y)-halfWidth, maxY=Math.Max(a.Y,b.Y)+halfWidth;
            int x0=Math.Max(left,Bin(minX)), x1=Math.Min(right,Bin(maxX));
            int y0=Math.Max(bottom,Bin(minY)), y1=Math.Min(top,Bin(maxY));
            if (x1<x0 || y1<y0) return null;
            bool point=a.Equals(b) && halfWidth>=0;
            double dx=b.X-a.X,dy=b.Y-a.Y;
            double strip=point?0:(halfWidth+1e-6)*Math.Sqrt(dx*dx+dy*dy);
            for(int x=x0;x<=x1;x++)
            for(int y=y0;y<=y1;y++)
            {
                if (!occupied.TryGetValue((x,y),out var list)) continue;
                foreach (var parcel in list)
                {
                    // A lane often shares a bin with dozens of unrelated roofs.
                    // Keep boundary contacts and the original first-hit ordering.
                    if (parcel.Roof==except || !point && halfWidth>=0 &&
                        (!parcel.Overlaps(minX,maxX,minY,maxY) || !parcel.FirstOverlap(x,y,x0,y0) ||
                         !parcel.InStrip(a,dx,dy,strip)))continue;
                    if (point ? parcel.Covers(a,halfWidth) : CityGeometry.TouchesParcel(a,b,halfWidth,parcel.Roof))
                        return parcel.Roof;
                }
            }
            return null;
        }
    }
}
