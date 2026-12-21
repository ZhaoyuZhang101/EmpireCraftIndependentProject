using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public static partial class CityAmenities
    {
        // Only the original surveyed parcels establish adjacency. A new
        // boundary must never act as a stepping stone across another block.
        sealed class ParkBlock
        {
            public readonly List<CityCommon> Plots;
            public readonly CityCommon Park;

            public ParkBlock(CityCommon park,List<CityCommon> plots)
            { Park=park;Plots=plots; }
        }

        internal static void PublishGardens(CityGrowth city,CityLayout sheet,CityParcelIndex occupied,
            CityParcelIndex green,List<CityCommon> plots)
        {
            if(plots.Count==0)return;
            var blocks=new List<ParkBlock>(plots.Count);
            foreach(var plot in plots)blocks.Add(new ParkBlock(plot,new List<CityCommon>{plot}));
            for(int i=0;i<blocks.Count;i++)
            for(int j=i+1;j<blocks.Count;j++)
            {
                var a=blocks[i];var b=blocks[j];
                var joined=Join(a,b);
                if(joined==null)continue;
                blocks[i]=joined;
                blocks.RemoveAt(j);
                j=i; // An earlier neighbour may be next to the new member.
            }
            foreach(var block in blocks)
            {
                var p=block.Park.Centre;
                sheet.AddGarden(block.Park,(uint)CityRng.Hash(city.Site.Seed,(long)(p.X*10),(long)(p.Y*10)));
            }

            ParkBlock Join(ParkBlock a,ParkBlock b)
            {
                var left=a.Park.Bound;var right=b.Park.Bound;
                List<CityCommon> members=null;
                foreach(var x in a.Plots)
                foreach(var y in b.Plots)
                {
                    const double gap=4;
                    if((x.Centre-y.Centre).Length>64+gap || !Touches(x.Bound,y.Bound,gap))continue;
                    if(members==null)
                    {
                        members=new List<CityCommon>(a.Plots);
                        members.AddRange(b.Plots);
                        var corners=new List<CityPoint>(left);
                        corners.AddRange(right);
                        var hull=CityGeometry.ConvexHull(corners).ToArray();
                        double area=CityGeometry.SignedArea(left)+CityGeometry.SignedArea(right);
                        if(CityGeometry.SignedArea(hull)<=area*1.42 && Try(hull,out var broad))return broad;
                    }
                    // Recess the seam around existing homes, side streets
                    // and water. A narrow pinch cannot carry two walks.
                    for(double half=19;half>=10;half-=3)
                    {
                        var outline=Stitch(left,right,x.Centre,y.Centre,half);
                        if(outline!=null && Try(outline,out var park))return park;
                    }
                }
                return null;

                bool Try(CityPoint[] ring,out ParkBlock result)
                {
                    result=null;
                    foreach(var other in blocks)
                    {
                        if(other==a || other==b)continue;
                        if(Touches(ring,other.Park.Bound,.1))return false;
                        foreach(var plot in other.Plots)
                            if(CityGeometry.TouchesParcel(plot.Kerb,plot.Centre,1.62,ring))return false;
                    }
                    if(!GardenClear(city,occupied,green,members[0].Centre,ring))return false;
                    var garden=SharedWalks(ring,members);
                    if(garden==null)return false;
                    result=new ParkBlock(garden,members);
                    return true;
                }
            }
        }

        static bool Touches(CityPoint[] a,CityPoint[] b,double gap)
        {
            if(CityGeometry.Contains(a,b[0]))return true;
            for(int i=0;i<a.Length;i++)
                if(CityGeometry.TouchesParcel(a[i],a[(i+1)%a.Length],gap,b))return true;
            return false;
        }

        // The two facing arcs become interior lawn. Follow the remainder
        // of each CCW perimeter between the same two parallel cuts.
        static CityPoint[] Stitch(CityPoint[] a,CityPoint[] b,CityPoint x,CityPoint y,double half)
        {
            var v=(y-x).Normalized.Perp*half;
            var outline=new List<CityPoint>(a.Length+b.Length+4);
            if(!Arc(a,x,y,v) || !Arc(b,y,x,v*-1))return null;
            if(!Simple(outline) ||
                CityGeometry.SignedArea(outline)<CityGeometry.SignedArea(a)+CityGeometry.SignedArea(b))return null;
            // Concave blocks can have a second wing between the two cuts.
            // Never allow an existing title to be clipped away.
            var ring=outline.ToArray();
            if(!Covered(a) || !Covered(b))return null;
            return ring;

            bool Arc(CityPoint[] poly,CityPoint from,CityPoint to,CityPoint offset)
            {
                if(!CityGeometry.Contains(poly,from+offset) || !CityGeometry.Contains(poly,from-offset))return false;
                int enter=Crossing(poly,from+offset,to+offset,out var first);
                int leave=Crossing(poly,from-offset,to-offset,out var last);
                if(enter<0 || leave<0)return false;
                outline.Add(first);
                int i=enter;
                do
                {
                    i=(i+1)%poly.Length;
                    if((poly[i]-first).Length>.001 && (poly[i]-last).Length>.001)outline.Add(poly[i]);
                }while(i!=leave);
                outline.Add(last);
                return true;
            }

            bool Covered(CityPoint[] poly)
            {
                foreach(var p in poly)
                    if(!CityGeometry.TouchesParcel(p,p,.002,ring))return false;
                return true;
            }
        }

        static int Crossing(IReadOnlyList<CityPoint> ring,CityPoint from,CityPoint to,out CityPoint point)
        {
            double first=double.PositiveInfinity;
            int edge=-1;
            for(int i=0;i<ring.Count;i++)
                if(CityGeometry.Intersect(from,to,ring[i],ring[(i+1)%ring.Count],out double t,out _) && t<first)
                { edge=i;first=t; }
            point=edge<0?default:CityPoint.Lerp(from,to,first);
            return edge;
        }

        static bool Simple(IReadOnlyList<CityPoint> ring)
        {
            int n=ring.Count;
            if(n<3 || CityGeometry.SignedArea(ring)<=0)return false;
            for(int i=0;i<n;i++)
            {
                var a=ring[i];var b=ring[(i+1)%n];
                if((b-a).Length<.001)return false;
                for(int j=i+2;j<n;j++)
                {
                    if(i==0 && j==n-1)continue;
                    var c=ring[j];var d=ring[(j+1)%n];
                    if(CityGeometry.Intersect(a,b,c,d,out _,out _) ||
                        CityGeometry.SegmentDistance(a,c,d,out _)<.001 ||
                        CityGeometry.SegmentDistance(c,a,b,out _)<.001)return false;
                }
            }
            return true;
        }

        // Follow the perimeter, not rays from one of the old pavilions.
        // The loop may turn inward around a house. Try progressively smaller
        // offsets if a corner would fold or pinch a surveyed entrance.
        static CityCommon SharedWalks(CityPoint[] bound,List<CityCommon> plots)
        {
            var centre=CityGeometry.Centroid(bound);
            var samples=new List<CityPoint>();
            for(int i=0;i<bound.Length;i++)
            {
                var a=bound[i];var b=bound[(i+1)%bound.Length];
                int n=Math.Max(1,(int)Math.Round((b-a).Length/3.6));
                for(int k=0;k<n;k++)samples.Add(CityPoint.Lerp(a,b,(double)k/n));
            }
            int count=samples.Count;
            var smooth=new CityPoint[count];
            for(double inset=9.5;inset>=3.5;inset-=2)
            {
                for(int i=0;i<count;i++)
                {
                    var tangent=samples[(i+3)%count]-samples[(i+count-3)%count];
                    smooth[i]=samples[i]+tangent.Normalized.Perp*inset;
                }
                for(int pass=0;pass<5;pass++)
                {
                    var last=smooth[count-1];var first=smooth[0];
                    for(int i=0;i<count;i++)
                    {
                        var p=smooth[i];
                        smooth[i]=p*.5+(last+(i==count-1?first:smooth[i+1]))*.25;
                        last=p;
                    }
                }
                var loop=new List<CityPoint>(count+plots.Count);
                foreach(var p in smooth)
                    if(loop.Count==0 || (loop[loop.Count-1]-p).Length>1.3)loop.Add(p);
                if(loop.Count>1 && (loop[0]-loop[loop.Count-1]).Length<=1.3)loop.RemoveAt(loop.Count-1);
                if(loop.Count<16 || !Simple(loop))continue;
                var paths=new CityPoint[plots.Count][];
                int primary=-1;
                double best=double.MaxValue;
                for(int i=0;i<plots.Count;i++)
                {
                    var plot=plots[i];
                    var q=plot.Centre;
                    int edge=Crossing(loop,plot.Kerb,q,out var node);
                    if(edge<0)break;
                    int next=(edge+1)%loop.Count;
                    if((loop[edge]-node).Length<.65)loop[edge]=node;
                    else if((loop[next]-node).Length<.65)loop[next]=node;
                    else loop.Insert(edge+1,node);
                    paths[i]=new[]{plot.Walk[0],node};
                    if(!CityGeometry.Contains(loop,q))continue;
                    if(!ClearOfEdges(loop,q,q,5.25))continue;
                    var roof=q+plot.Axis*7.15;
                    bool shelter=CityGeometry.Contains(loop,roof) && ClearOfEdges(loop,roof,roof,5.1);
                    double score=(q-centre).Length+(shelter?0:1000);
                    if(score<best){best=score;primary=i;}
                }
                if(primary<0 || paths[paths.Length-1]==null || !Simple(loop))continue;
                if(!SafeLoop(bound,loop,paths))continue;
                var main=plots[primary];
                var entry=paths[primary][1];
                int start=loop.IndexOf(entry);
                var circuit=new CityPoint[loop.Count+1];
                for(int k=0;k<circuit.Length;k++)circuit[k]=loop[(start+k)%loop.Count];
                var walk=new[]{main.Walk[0],entry,main.Centre};
                paths[primary]=paths[0];
                paths[0]=walk;
                return new CityCommon{Centre=main.Centre,Kerb=main.Kerb,Bound=bound,
                    Walk=walk,Entrances=paths,Circuit=circuit,LawnInset=GrassEdge(bound)};
            }
            return null;
        }

        // Scaling a concave boundary toward the pavilion can put grass
        // outside the park. Offset along each local inward bisector instead.
        static CityPoint[] GrassEdge(CityPoint[] bound)
        {
            int n=bound.Length;
            var inner=new CityPoint[n];
            for(int i=0;i<n;i++)
            {
                var prev=bound[i]-bound[(i+n-1)%n];
                var next=bound[(i+1)%n]-bound[i];
                var a=prev.Normalized.Perp;var b=next.Normalized.Perp;
                var direction=(a+b).Normalized;
                // Clamp the tangential step at very short clipped edges
                // so neighbouring bisectors cannot cross one another.
                double run=Math.Abs(CityPoint.Cross(direction,a));
                double limit=.45*Math.Min(prev.Length,next.Length)/Math.Max(.01,run);
                inner[i]=bound[i]+direction*Math.Min(limit,1.03/Math.Max(.6,CityPoint.Dot(direction,a)));
            }
            if(!Simple(inner) || !CityGeometry.Contains(bound,inner[0]))return Array.Empty<CityPoint>();
            for(int i=0;i<n;i++)
                if(!ClearOfEdges(bound,inner[i],inner[(i+1)%n],.01))return Array.Empty<CityPoint>();
            return inner;
        }

        static bool SafeLoop(CityPoint[] bound,List<CityPoint> loop,CityPoint[][] paths)
        {
            if(!CityGeometry.Contains(bound,loop[0]))return false;
            foreach(var path in paths)if(!loop.Contains(path[1]))return false;
            for(int k=0;k<loop.Count;k++)
            {
                var a=loop[k];var b=loop[(k+1)%loop.Count];
                if((a-b).Length<=.5 || !ClearOfEdges(bound,a,b,1.45))return false;
            }
            return true;
        }

        static bool ClearOfEdges(IReadOnlyList<CityPoint> ring,CityPoint a,CityPoint b,double pad)
        {
            var p=ring[ring.Count-1];
            for(int i=0;i<ring.Count;i++)
            {
                var q=ring[i];
                if(CityGeometry.SegmentDistance(a,p,q,out _)<pad ||
                    CityGeometry.SegmentDistance(b,p,q,out _)<pad ||
                    CityGeometry.SegmentDistance(p,a,b,out _)<pad ||
                    CityGeometry.Intersect(a,b,p,q,out _,out _))return false;
                p=q;
            }
            return true;
        }
    }
}
