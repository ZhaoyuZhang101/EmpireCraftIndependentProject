using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // Survey the three rights of way against the founding grid, not the
        // current headcount or the set of roofs that finished this month.
        // A cleared curtain remains an open boulevard. Reserving it again on
        // reload keeps later towers from displacing an earlier farmhouse.
        CityParcelIndex PioneerCircuits(Func<int,int,CityPoint> corner,CityPoint along,CityPoint block,
            CityStreetGraph survey,Dictionary<int,int> back,Action<int> open,Dictionary<int,double> approaches)
        {
            var reserved=new CityParcelIndex();
            var axes=new[]{along,along.Perp,along*(-1),along.Perp*(-1)};
            double Cell(int i)=>i%2==0?block.X:block.Y;
            // Walk the same grid as the paid lanes. Each wall face stops
            // independently at the first wet or steep shoulder. The other
            // three faces can still expand on a cape or a river bank.
            var envelope=new double[4];
            var side=new double[4];
            // Seven blocks across at full extent, plus one cell of interpolation.
            const int half=4;
            var points=new CityPoint[2*half+1,2*half+1];
            for(int x=-half;x<=half;x++)
                for(int y=-half;y<=half;y++)points[x+half,y+half]=corner(x,y);
            CityPoint At(int x,int y)=>points[x+half,y+half];
            var blocked=new bool[4];
            const int samples=40;
            for(int step=1;step<=3.5*samples;step++)
            for(int i=0;i<4;i++)
            {
                if(blocked[i])continue;
                double reach=(double)step/samples;
                double from=-envelope[(i+3)%4],end=envelope[(i+1)%4];
                var p=Grid(i,reach,from);
                bool dry=Clear(p,3.2);
                for(double t=Math.Floor(from)+1;dry;t++)
                {
                    var q=Grid(i,reach,Math.Min(t,end));
                    dry=DryLine(p,q,3.2);
                    if(t>=end)break;
                    p=q;
                }
                if(!dry)blocked[i]=true;
                else envelope[i]=reach;
            }

            for(int ring=2;ring>=0;ring--)
            {
                for(int i=0;i<4;i++)
                {
                    double gap=Math.Clamp((envelope[i]*Cell(i)-12)*.5,.2,8.6);
                    double previous=ring==2?envelope[i]:Math.Max(0,side[i]-gap/Cell(i));
                    double setback=Site.Form==CityForm.Grid?7:Cell(i)*.38;
                    double target=Math.Min(ring+1+setback/Cell(i),previous);
                    // A transverse street receives a gate. Keep the parallel
                    // streets and the corner junctions clear of the masonry.
                    double low=Math.Max(Math.Min((12+gap*ring)/Cell(i),target),target-.55);
                    double best=double.MaxValue;
                    side[i]=target;
                    for(double x=Math.Min(previous,target+.3);x>=low-1e-8;x-=.5/samples)
                    {
                        double clearance=Math.Abs(x-Math.Round(x))*Cell(i);
                        double cost=Math.Abs(x-target)+10*Math.Max(0,Math.Min(9,setback)-clearance);
                        if(cost<best){best=cost;side[i]=x;}
                    }
                }
                var outline=new List<CityPoint>(28);
                for(int i=0;i<4;i++)
                {
                    double from=-side[(i+3)%4],end=side[(i+1)%4];
                    outline.Add(Grid(i,side[i],from));
                    for(double t=Math.Floor(from)+1;t<end-1e-6;t++)
                        outline.Add(Grid(i,side[i],t));
                }
                if(!CityGeometry.Contains(outline,C) || !DryRim(outline))continue;
                for(int i=0;i<outline.Count;i++)
                    reserved.Strip(outline[i],outline[(i+1)%outline.Count],4.0,double.PositiveInfinity);
                var receipt=Contracts.WallOrder(ring);
                if(receipt.TargetTier==0)continue;
                var wall=new CityWall {PioneerRing=ring,Era=(byte)(ring==2?3:2),Outline=outline};
                foreach(var direction in axes)Gate(wall,direction);
                Walls.Add(wall);
                if(ring==0)Core=outline;
                foreach(var p in outline)FrontageRadius=Math.Max(FrontageRadius,(p-C).Length);
            }
            return reserved;

            // Bilinear interpolation gives the same oblique or bent crossing
            // as the founding survey, without cutting across a curved lane.
            CityPoint Grid(int face,double x,double y)
            {
                for(int j=0;j<face;j++)(x,y)=(-y,x);
                int a=(int)Math.Floor(x),b=(int)Math.Floor(y);
                return CityPoint.Lerp(CityPoint.Lerp(At(a,b),At(a+1,b),x-a),
                    CityPoint.Lerp(At(a,b+1),At(a+1,b+1),x-a),y-b);
            }

            bool DryRim(List<CityPoint> line)
            {
                for(int i=0;i<line.Count;i++)
                    if(!DryLine(line[i],line[(i+1)%line.Count],2.5))return false;
                return true;
            }

            void Gate(CityWall wall,CityPoint direction)
            {
                // Follow a surveyed right of way up to its threshold. Later
                // extensions use the same edge; don't lay the whole outer
                // neighbourhood while the inner gate is being assembled.
                var outline=wall.Outline;
                double best=double.MaxValue,station=0;
                int selected=-1;
                CityPoint post=default;
                for(int i=0;i<outline.Count;i++)
                {
                    var p=outline[i];var q=outline[(i+1)%outline.Count];
                    var tangent=(q-p).Normalized;
                    foreach(int id in survey.EdgesNear(p,q,.1))
                    {
                        var road=survey.Edges[id];
                        if(!road.Alive)continue;
                        var a=survey.PA(road);var b=survey.PB(road);
                        var line=(b-a).Normalized;
                        if(CityPoint.Dot(line,direction)<.55 || Math.Abs(CityPoint.Cross(line,tangent))<.55 ||
                            !CityGeometry.Intersect(a,b,p,q,out double t,out _) ||
                            t*(a-b).Length<1.2 || !CityGeometry.Contains(outline,a))continue;
                        var at=CityPoint.Lerp(a,b,t);
                        if(CityPoint.Dot(at-C,direction)<6)continue;
                        double score=Math.Abs(CityPoint.Dot(at-C,direction.Perp))+
                            10*(1-Math.Abs(CityPoint.Cross(line,tangent)))+(road.Class==StreetClass.Lane?8:0);
                        if(score>=best)continue;
                        bool free=true;
                        foreach(var other in wall.Gates)
                            if(CityPoint.Distance(at,other)<16){free=false;break;}
                        if(!free)continue;
                        best=score;post=at;station=t;selected=id;
                    }
                }
                if(selected<0)return;
                var inward=survey.Edges[selected].A;
                if(back.TryGetValue(inward,out int parent))open(parent);
                if(!approaches.TryGetValue(selected,out double previous) || previous<station)
                    approaches[selected]=station;
                wall.Gates.Add(post);
            }
        }
    }
}
