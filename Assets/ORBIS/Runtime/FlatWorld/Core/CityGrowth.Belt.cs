using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        const double BeltMinimum=85;
        internal const double AvenueMinimum=40;
        const double BeltSetback=20;

        // The boundary is also a zoning mask. Where a narrow headland
        // cannot carry a motorway, preserve that boundary but build only
        // the dry continuous arcs which have a route back to an avenue.
        internal List<CityPoint> RelaxBelt(double target)
        {
            double desired=Math.Max(1,target);
            int count=Math.Clamp((int)Math.Ceiling(Math.PI/Math.Acos(1-.10/desired)),80,480);
            double angle=2*Math.PI/count;
            double floor=Math.Min(desired,Graph.LimitedFrontage?desired:BeltMinimum+5);
            var normal=new CityPoint[count];
            var limit=new double[count];
            var radius=new double[count];
            var next=new double[count];
            var border=new CityPoint[12];
            double clearance=Graph.PavedHalfWidth(StreetClass.Expressway)+BeltSetback+1.5;
            for(int i=0;i<border.Length;i++)border[i]=CityPoint.FromAngle(i*Math.PI/6,clearance);
            bool Room(CityPoint p)
            {
                if(!BeltLand(p))return false;
                foreach(var offset in border)
                    if(!BeltLand(p+offset) || !BeltLand(p+offset*.5))return false;
                return true;
            }
            for(int i=0;i<count;i++)
            {
                var u=normal[i]=CityPoint.FromAngle(angle*i);
                double r=desired,upper=desired;
                // Refine the outermost usable bank to decimetres. A
                // nearby cliff constrains a neighbourhood of the curve.
                while(r>floor && !Room(C+u*r))
                {
                    upper=r;
                    r=Math.Max(floor,r-8);
                }
                if(r<upper && Room(C+u*r))
                {
                    for(int k=0;k<7;k++)
                    {
                        double mid=(upper+r)*.5;
                        if(Room(C+u*mid))r=mid;else upper=mid;
                    }
                }
                radius[i]=limit[i]=r;
            }
            // Projected descent of squared second differences, with
            // tension and a weak outward pull. Work on a snapshot so a
            // change of seam never gives one bank priority over another.
            for(int pass=0;pass<96;pass++)
            {
                double change=0;
                for(int i=0;i<count;i++)
                {
                    double p=radius[i];
                    double pair=radius[(i+count-1)%count]+radius[(i+1)%count];
                    double far=radius[(i+count-2)%count]+radius[(i+2)%count];
                    double slope=pair-2*p;
                    double bend=far-4*pair+6*p;
                    next[i]=Math.Clamp(p+.27*slope-.046*bend+.002*(desired-p),floor,limit[i]);
                    change=Math.Max(change,Math.Abs(next[i]-p));
                }
                (next,radius)=(radius,next);
                if(change<.002)break;
            }
            // Project tight bends towards the chord. At a constrained
            // valley bring both neighbours inward instead of pushing the
            // centre out onto the water. The final ribbon check is strict.
            double cosine=Math.Cos(angle);
            for(int pass=0;pass<96;pass++)
            {
                bool altered=false;
                Array.Copy(radius,next,count);
                for(int i=0;i<count;i++)
                {
                    int l=(i+count-1)%count,h=(i+1)%count;
                    double a=radius[l],b=radius[i],c=radius[h];
                    var left=normal[l]*a;var right=normal[h]*c;
                    if(CityBridgeAlignment.Radius(left,normal[i]*b,right)>=BeltMinimum+2)continue;
                    double middle=2*a*c*cosine/(a+c);
                    if(b>middle)next[i]=Math.Min(next[i],Math.Max(floor,b-(b-middle)*.38));
                    else
                    {
                        double scale=1-.42*(middle-b)/middle;
                        next[l]=Math.Min(next[l],Math.Max(floor,a*scale));
                        next[h]=Math.Min(next[h],Math.Max(floor,c*scale));
                    }
                    altered=true;
                }
                if(!altered)break;
                (next,radius)=(radius,next);
            }
            var line=new List<CityPoint>(count);
            for(int i=0;i<count;i++)line.Add(C+normal[i]*radius[i]);
            return line;
        }

        bool BeltLand(CityPoint p)
        {
            if(!Field.Inside(p))return false;
            ICityTerrain land=Graph.Survey??Site.Terrain;
            return !land.IsWater(p.X,p.Y) && !land.IsSteep(p.X,p.Y) &&
                Graph.Survey?.StopRoad(p.X,p.Y)!=true;
        }

        internal bool BeltRibbon(CityPoint a,CityPoint b)
        {
            double half=Graph.PavedHalfWidth(StreetClass.Expressway);
            if(Graph.Reserves?.Blocked(a,b,half+.5)==true)return false;
            int intervals=Math.Max(1,(int)Math.Ceiling((b-a).Length/2.5));
            var side=(b-a).Normalized.Perp;
            for(int i=0;i<=intervals;i++)
            {
                var p=CityPoint.Lerp(a,b,(double)i/intervals);
                if(!BeltLand(p) || Field.Has(p,CityField.Core))return false;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var n=side*sign;
                    if(!BeltLand(p+n*(half+19)) || !BeltLand(p+n*(half+10)) ||
                       !BeltLand(p+n*half) || !BeltLand(p+n*(half*.5)))return false;
                }
            }
            return true;
        }

        internal int LayBelt(IReadOnlyList<CityPoint> line)
        {
            int n=line.Count;
            if(n<3)return 0;
            var valid=new bool[n];
            int start=0;
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                var a=line[i];var b=line[j];
                valid[i]=CityBridgeAlignment.Radius(line[(i+n-1)%n],a,b)>=BeltMinimum &&
                    CityBridgeAlignment.Radius(a,b,line[(j+1)%n])>=BeltMinimum && BeltRibbon(a,b);
                if(!valid[i])start=j;
            }
            int built=0;
            for(int i=0;i<n;)
            {
                int head=i;
                double length=0;
                while(i<n && valid[(start+i)%n])
                {
                    int k=(start+i)%n;
                    length+=(line[(k+1)%n]-line[k]).Length;
                    i++;
                }
                // Test the complete arc, not each short sampled chord. A
                // short natural span must never become a detached strip.
                if(length>=2*BeltMinimum)
                {
                    for(int j=head;j<i;j++)
                    {
                        int k=(start+j)%n;
                        built+=Graph.Insert(line[k],line[(k+1)%n],StreetClass.Expressway,5).Count;
                    }
                    if(i-head<n)
                    {
                        int a=(start+head)%n,b=(start+i)%n;
                        LinkBelt(line[a],line[(a+1)%n]);
                        LinkBelt(line[b],line[(b+n-1)%n]);
                    }
                }
                i++;
            }
            return built;
        }

        // A clipped section of belt can leave an isolated pair of motorway
        // chords with short surface approaches on both ends. Before selling
        // lots, retain an existing through avenue when the entire proposal
        // overlaps its paving. Keep any branch serving another street.
        void RemoveBeltOverlays()
        {
            if(Era!=5 || Ring==null)return;
            var g=Graph;
            var branch=new List<StreetEdge>();
            var avenue=new List<StreetEdge>();
            foreach(var first in g.Edges)
            {
                if(!New(first) || first.Class!=StreetClass.Arterial)continue;
                int start=g.Degree(first.A)==3?first.A:first.B;
                if(!Continuous(start,first))continue;
                int finish=Trace(start,first,branch,true);
                if(finish<0 || start>=finish || branch.Count<3 ||
                   !branch.Exists(e=>e.Class==StreetClass.Expressway) ||
                   !Continuous(finish,branch[branch.Count-1]))continue;
                bool duplicate=false;
                foreach(int id in g.Nodes[start].Edges)
                {
                    var old=g.Edges[id];
                    if(!Old(old) || Trace(start,old,avenue,false)!=finish)continue;
                    duplicate=Covered(branch,avenue) && Covered(avenue,branch);
                    if(duplicate)break;
                }
                if(!duplicate || branch.Exists(Protected))continue;
                foreach(var e in branch)e.Alive=false;
            }

            bool New(StreetEdge e)=>e.Alive && !e.Bridge && e.Era==5 && e.Born==g.Generation &&
                e.Class is StreetClass.Arterial or StreetClass.Expressway;
            bool Old(StreetEdge e)=>e.Alive && !e.Bridge && e.Era==0 && e.Class==StreetClass.Arterial;
            bool Protected(StreetEdge e)
            {
                var a=g.PA(e);var b=g.PB(e);
                double half=g.PavedHalfWidth(e.Class);
                return g.GateApproaches?.Contains(e.Id)==true || RimReserved(a,b,half+11,null,null,null) ||
                    Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,half+.65));
            }
            bool Continuous(int node,StreetEdge proposal)
            {
                if(g.Degree(node)!=3 || proposal.Class!=StreetClass.Arterial)return false;
                StreetEdge a=null;
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e==proposal)continue;
                    if(!Old(e))return false;
                    if(a==null)a=e;
                    else return g.BendRadius(node,a,e)>=AvenueMinimum &&
                        CityPoint.Dot((g.P(a.A==node?a.B:a.A)-g.P(node)).Normalized,
                            (g.P(e.A==node?e.B:e.A)-g.P(node)).Normalized)<-.90;
                }
                return false;
            }
            int Trace(int start,StreetEdge arm,List<StreetEdge> path,bool proposed)
            {
                path.Clear();
                int node=start;
                double length=0;
                while(arm!=null)
                {
                    if(!(proposed?New(arm):Old(arm)))return -1;
                    path.Add(arm);
                    length+=(g.PA(arm)-g.PB(arm)).Length;
                    if(length>2*BeltMinimum)return -1;
                    node=arm.A==node?arm.B:arm.A;
                    if(node==start)return -1;
                    if(g.Degree(node)!=2)return node;
                    int previous=arm.Id;
                    arm=null;
                    foreach(int id in g.Nodes[node].Edges)
                        if(id!=previous && g.Edges[id].Alive){arm=g.Edges[id];break;}
                }
                return -1;
            }
            bool Covered(List<StreetEdge> path,List<StreetEdge> other)
            {
                foreach(var e in path)
                {
                    var a=g.PA(e);var b=g.PB(e);
                    // At four-metre spacing the nearest sample is at most
                    // two metres away. Require that much overlap as margin.
                    int steps=Math.Max(1,(int)Math.Ceiling((b-a).Length/4));
                    for(int i=0;i<=steps;i++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)i/steps);
                        bool overlaps=false;
                        foreach(var road in other)
                            if(CityGeometry.SegmentDistance(p,g.PA(road),g.PB(road),out _)<=
                               g.PavedHalfWidth(e.Class)+g.PavedHalfWidth(road.Class)-2)
                            {overlaps=true;break;}
                        if(!overlaps)return false;
                    }
                }
                return true;
            }
        }

        // A peninsula can carry two returning avenues but no complete
        // expressway. Follow the departure tangent to a real inland road,
        // stopping at the first conflict. Never invent an offshore link.
        void LinkBelt(CityPoint tip,CityPoint previous)
        {
            var g=Graph;
            int node=g.FindNode(tip,.06);
            if(node<0 || g.Degree(node)!=1)return;
            var dir=(tip-previous).Normalized;
            double best=double.PositiveInfinity;
            var join=default(CityPoint);
            foreach(int id in g.EdgesNear(tip,tip,165))
            {
                var e=g.Edges[id];
                if(e.Bridge || e.Class<StreetClass.Arterial || e.Class>=StreetClass.Expressway ||
                   e.A==node || e.B==node)continue;
                CityGeometry.SegmentDistance(tip,g.PA(e),g.PB(e),out double t);
                var q=CityPoint.Lerp(g.PA(e),g.PB(e),t);var v=q-tip;
                if(v.Length<20 || v.Length>165 || CityPoint.Dot(dir,v.Normalized)<.64 ||
                   (q-C).Length>(tip-C).Length+8)continue;
                double score=v.Length+72*(1-CityPoint.Dot(v.Normalized,dir));
                if(score>=best || !DryLine(tip,q,g.PavedHalfWidth(StreetClass.Arterial)+.4) ||
                   !CityAvenueConnections.DryShoulders(g,tip,q,StreetClass.Arterial))continue;
                bool clear=true;
                foreach(int test in g.EdgesNear(tip,q,.1))
                {
                    var other=g.Edges[test];
                    if(test==id || other.A==node || other.B==node)continue;
                    if(CityGeometry.Intersect(tip,q,g.PA(other),g.PB(other),out double v0,out _) && v0<.999)
                    {clear=false;break;}
                }
                if(clear){best=score;join=q;}
            }
            if(!double.IsInfinity(best))g.Insert(tip,join,StreetClass.Arterial,5);
        }
    }
}
