using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityWall
    {
        internal List<CityPoint> CoastalSurvey;
        internal CityStreetWallPlan Streetside;
        internal int PublishedAt;
    }

    public sealed partial class CityStreetWallPlan
    {
        internal static CityStreetWallPlan CivicCourse(CityGrowth city,CityWall wall,int rank)=>
            new CityStreetWallPlan(wall,rank,city.Graph,city.Site.Terrain,mapOnly:true,civic:city.Origins.Plots);
    }

    public sealed partial class CityGrowth
    {
        // Retain every old public address on an occupied waterfront.
        List<CityPoint> BypassFoundations(CityWall wall,List<CityPoint> original)
        {
            var sites=Origins?.Plots;
            if(sites==null)return original;
            bool any=false;
            for(int i=0;i<original.Count;i++)
                if(sites.FirstHit(original[i],original[(i+1)%original.Count],12)!=null){any=true;break;}
            if(!any)return original;
            wall.CoastalSurvey=original;
            return Bypass(original,9.5)??original;
        }

        // Split the dry perimeter and the four sides of each public yard
        // at their true intersections. Reverse the courtyard winding. This
        // retains the land on the left of each run, including along narrow
        // passages between the back of an academy and an adjoining hall.
        List<CityPoint> Bypass(List<CityPoint> original,double pad)
        {
            var loops=new List<IReadOnlyList<CityPoint>>{original};
            Origins.Plots.VisitFootprints(roof=>
            {
                if(roof.Length!=4)return;
                var axis=roof[1]-roof[0];
                var block=CityGeometry.Quad((roof[0]+roof[2])*.5,axis.Normalized,axis.Length*.5+pad,
                    (roof[2]-roof[1]).Length*.5+pad);
                if(CityGeometry.Contains(block,C))
                {
                    block=CityGeometry.Quad((roof[0]+roof[2])*.5,axis.Normalized,axis.Length*.5+5,(roof[2]-roof[1]).Length*.5+5);
                    if(CityGeometry.Contains(block,C))return;
                }
                Array.Reverse(block);
                loops.Add(block);
            });
            var runs=new Dictionary<CityPoint,CityPoint>();
            var cuts=new List<double>();
            CityPoint Snap(CityPoint p)=>new CityPoint(Math.Round(p.X,6),Math.Round(p.Y,6));
            for(int i=0;i<loops.Count;i++)
            {
                var path=loops[i];
                for(int j=0;j<path.Count;j++)
                {
                    var a=path[j];var b=path[(j+1)%path.Count];
                    cuts.Clear();cuts.Add(0);cuts.Add(1);
                    for(int k=0;k<loops.Count;k++)if(k!=i)
                    {
                        var other=loops[k];
                        for(int h=0;h<other.Count;h++)
                            if(CityGeometry.Intersect(a,b,other[h],other[(h+1)%other.Count],out var t,out _))
                                cuts.Add(t);
                    }
                    cuts.Sort();
                    for(int h=1;h<cuts.Count;h++)
                    {
                        var start=cuts[h-1]==0?a:Snap(CityPoint.Lerp(a,b,cuts[h-1]));
                        var end=cuts[h]==1?b:Snap(CityPoint.Lerp(a,b,cuts[h]));
                        if(start.Equals(end))continue;
                        var mid=(start+end)*.5;
                        bool keep=true;
                        for(int k=0;k<loops.Count;k++)
                            if(k!=i && CityGeometry.Contains(loops[k],mid)!=(k==0)){keep=false;break;}
                        if(keep)runs[start]=end;
                    }
                }
            }
            // A small outbound spit can be cut off by two overlapping
            // properties. Follow only the cycle enclosing the original seat.
            var walked=new HashSet<CityPoint>();
            foreach(var start in runs.Keys)
            {
                if(walked.Contains(start))continue;
                var p=start;
                var result=new List<CityPoint>();
                while(walked.Add(p))
                {
                    result.Add(p);
                    if(!runs.TryGetValue(p,out p))break;
                }
                if(!p.Equals(start) || result.Count<3 || !CityGeometry.Contains(result,C) ||
                    CityGeometry.SignedArea(result)<80)continue;
                return result;
            }
            return null;
        }

        CityParcelIndex masonry;
        internal CityParcelIndex StandingMasonry=>wallGeneration==Graph.Generation?masonry:null;
        int wallGeneration=-1;
        // The final street survey is available at publication. A corner
        // near a protected yard may need a different setback to fit a real
        // gate, its piers and two shoulders. Never edit a street or rerun the
        // street generator here. The map and the street view use this survey.
        internal void SurveyStandingWalls()
        {
            if(StandingMasonry!=null)return;
            masonry=null;
            if(Origins==null || Era>=4 || Walls.Count==0)return;
            var posts=new CityParcelIndex();
            CityParcelIndex lanes=null;
            foreach(var raw in Walls)raw.Streetside=null;
            foreach(var plan in CityStreetWallPlan.Build(this,true))
            {
                var ring=plan;
                var wall=plan.Wall;
                var original=wall.CoastalSurvey;
                if(original!=null)
                {
                    int best=Rate(plan);
                    if(best>=40)
                    {
                        var chosen=wall.Outline;
                        foreach(double pad in new[]{7.2,12.8,16,5.5,18.5,10.5,4.2,22,26,8.3,14,21,31})
                        {
                            var path=Bypass(original,pad);
                            if(path==null)continue;
                            wall.Outline=path;
                            var trial=CityStreetWallPlan.CivicCourse(this,wall,ring.Rank);
                            int fit=Rate(trial);
                            if(fit>=best)continue;
                            ring=trial;chosen=path;best=fit;
                            if(best<40)break;
                        }
                        wall.Outline=chosen;
                    }
                }
                Measure(ring,posts);
                wall.PublishedAt=Graph.Generation;
                wall.Streetside=ring;
            }
            masonry=posts;
            wallGeneration=Graph.Generation;

            int Rate(CityStreetWallPlan ring)
            {
                if(lanes==null)
                {
                    lanes=new CityParcelIndex();
                    foreach(var e in Graph.Edges)
                    {
                        if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                        var a=Graph.PA(e);var b=Graph.PB(e);
                        lanes.Add(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,Graph.PavedHalfWidth(e.Class)));
                    }
                }
                int cost=ring.Portals.Count==0?1000000:0;
                foreach(var g in ring.Portals)
                    if(g.Width<2 || g.Width>24)cost++;
                return cost+Measure(ring,null);
            }

            int Measure(CityStreetWallPlan ring,CityParcelIndex board)
            {
                double inside=ring.Timber?1.30:ring.Wall.Era>=3?2.28:1.88;
                double outside=ring.Timber?.39:inside;
                int cost=0;
                foreach(var s in ring.Spans)if(s.Gate<0)
                {
                    int n=s.SurfaceSteps(inside,false);
                    for(int t=0;t<n;t++)Visit(new[]{s.Trace((double)t/n,-inside-.04),s.Trace((double)t/n,outside+.04),
                        s.Trace((t+1d)/n,outside+.04),s.Trace((t+1d)/n,-inside-.04)});
                    if(board==null)
                    {
                        if(!Dry(s.Centre))cost+=10000;
                        if(s.Course(-2.3,2,out _,out _)<0 || s.Course(2.3,2,out _,out _)<0 ||
                            CityPoint.Dot(s.StartOffset,s.Outside)<=0 || CityPoint.Dot(s.EndOffset,s.Outside)<=0)cost+=100000;
                    }
                }
                foreach(var g in ring.Portals)
                {
                    double half=ring.Timber?.49*g.Width/5.5:g.Compact?.63:2.46;
                    double depth=ring.Timber?.95:g.Compact?1.79:ring.Wall.Era>=3?3.75:3.35;
                    for(int sign=-1;sign<=1;sign+=2)
                        Visit(CityGeometry.Quad(g.Centre+g.Along*(sign*(g.Width*.5+half)),g.Along,half,depth));
                    if(board==null && Origins.Plots.Blocked(g.Centre-g.Along*(g.Width*.5),g.Centre+g.Along*(g.Width*.5),.2))
                        cost+=1000000;
                }
                return cost;
                void Visit(CityPoint[] shape)
                {
                    if(board!=null){board.Add(shape);return;}
                    if(Origins.Plots.Occupies(shape))cost+=1000000;
                    if(!lanes.Occupies(shape))return;
                    cost+=40;
                    foreach(var id in Graph.EdgesNear(shape[0],shape[2],5))
                    {
                        var e=Graph.Edges[id];
                        if(e.Class>=StreetClass.Expressway)continue;
                        if(CityGeometry.TouchesParcel(Graph.PA(e),Graph.PB(e),.15,shape)){cost+=10000;break;}
                    }
                }
            }
        }
    }
}
