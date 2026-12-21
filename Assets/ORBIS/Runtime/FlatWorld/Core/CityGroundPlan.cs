using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A survey can distinguish a navigable strait from a ford. Neighbouring
    // settlements are also a limit to growth, never a reason to scale a house.
    public interface ICityGroundLimits : ICityTerrain
    {
        bool StopRoad(double x, double y);
    }

    // Optional combined test for an ordinary street with no bridge budget.
    // It must include the surveyed boundary as well as open water.
    public interface ICityStreetGround : ICityGroundLimits
    {
        bool BlocksStreet(double x,double y);
    }

    // Terrain that can classify a point once for the combined water and
    // slope test. Other surveys retain their separate checks.
    public interface ICityDryGround : ICityTerrain
    {
        bool IsDry(double x,double y);
    }

    public sealed partial class CityGrowth
    {
        bool terrainBound;

        bool Dry(CityPoint p)
        {
            var t=Site.Terrain;
            if(!Field.Inside(p))return false;
            return t is ICityDryGround land ? land.IsDry(p.X,p.Y) :
                t==null || !(t.IsWater(p.X,p.Y) || t.IsSteep(p.X,p.Y));
        }

        static readonly CityPoint[] clearanceRays=Array.ConvertAll(new[]{0,1,2,3,4,5,6,7},
            k=>CityPoint.FromAngle(k*Math.PI*.25));

        bool Clear(CityPoint p,double r)
        {
            if (!Dry(p)) return false;
            foreach(var ray in clearanceRays)if(!Dry(p+ray*r))return false;
            return true;
        }

        bool DryLine(CityPoint a,CityPoint b,double clearance=0)
        {
            int n=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/3));
            for(int j=0;j<=n;j++)
            {
                var p=CityPoint.Lerp(a,b,(double)j/n);
                if (clearance>0 ? !Clear(p,clearance) : !Dry(p)) return false;
            }
            return true;
        }

        // A gate can fall a few metres short of a ring after clipping. Snap
        // its drive to the actual street, before any lots are awarded. Preserve
        // the through axis of a T and avoid bridging a bay at a sharp corner.
        internal void JoinApproaches()
        {
            if(Era==5)JoinIslandQuays();
            var g=Graph;
            bool StreetBetween(int a,int b)
            {
                foreach(int id in g.Nodes[a].Edges)
                {
                    var arm=g.Edges[id];
                    if(arm.Alive && !arm.Bridge && arm.Class<=StreetClass.Trunk &&
                       (arm.A==b || arm.B==b))return true;
                }
                return false;
            }
            int count=g.Edges.Count;
            for(int i=0;i<count;i++)
            {
                var e=g.Edges[i];
                if(!e.Alive || e.Class<StreetClass.Arterial || e.Class>StreetClass.Trunk || e.Bridge)continue;
                void TryEnd(int from,int to)
                {
                    if(!e.Alive || g.Degree(to)!=1)return;
                    var p=g.P(to);
                    var exit=(p-g.P(from)).Normalized;
                    int next=-1;
                    CityPoint join=default;
                    double best=18;
                    foreach(int id in g.EdgesNear(p,p,best))
                    {
                        var target=g.Edges[id];
                        if(id==i || target.Class>=StreetClass.Expressway || target.Bridge ||
                            target.A==from || target.B==from)continue;
                        var a=g.PA(target);var b=g.PB(target);
                        CityGeometry.SegmentDistance(p,a,b,out double t);
                        var hit=CityPoint.Lerp(a,b,t);
                        if(CityGeometry.Intersect(p,p+exit*best,a,b,out _,out double u))
                            hit=CityPoint.Lerp(a,b,u);
                        if(CityPoint.Distance(hit,a)<2)hit=a;
                        if(CityPoint.Distance(hit,b)<2)hit=b;
                        double len=CityPoint.Distance(p,hit);
                        if(len<.2 || len>=best)continue;
                        var dir=(hit-p).Normalized;
                        double facing=CityPoint.Dot(dir,exit);
                        if(facing<.52 || Math.Abs(CityPoint.Dot(dir,(b-a).Normalized))>.92 && g.Degree(target.A)>1 && g.Degree(target.B)>1)continue;
                        // A short overhang and a return to its own crossing
                        // can turn an existing lane into a sliver of tarmac.
                        // Leave the lane open, then prune the unused tip.
                        int node=hit.Equals(a)?target.A:hit.Equals(b)?target.B:-1;
                        if(node>=0 && e.Era>=4 && e.Born==g.Generation &&
                           (g.P(from)-p).Length<=g.PavedHalfWidth(e.Class) && StreetBetween(from,node) &&
                           !CityBridgeLandings.Accepts(g,node,(b-a).Normalized,dir*(-1),false))continue;
                        double cost=len*(1+(1-facing)*2);
                        if(cost>=best || !DryLine(p,hit,1.1))continue;
                        next=id; best=cost; join=hit;
                    }
                    if(next>=0) g.Insert(p,join,e.Class,(byte)Era);
                }
                TryEnd(e.A,e.B);
                TryEnd(e.B,e.A);
            }
            // A trunk cut free of the ring at both ends cannot serve traffic.
            // Drop only these unconnected remnants, never an occupied frontage.
            for(int i=0;i<count;i++)
            {
                var e=g.Edges[i];
                if(e.Alive && e.Class>=StreetClass.Arterial && e.Class<=StreetClass.Trunk &&
                    !e.Bridge && g.Degree(e.A)==1 && g.Degree(e.B)==1) e.Alive=false;
            }
        }

        // Dry inland sites take the original historical grid, radial or organic
        // path. Constrained sites spend the same land budget along the shore.
        bool Constrained(double r)
        {
            if(Site.Terrain==null) return false;
            for(int i=1;i<=9;i++)
                for(int a=0;a<48;a++)
                    if(!Dry(C+CityPoint.FromAngle(a*Math.PI/24,r*i/9))) return true;
            return false;
        }

        // Flood just the land reachable from the founding junction. Walking
        // distance restricts the ends of a valley while the two flanks hug its
        // slopes. Trace the outer contour, ignoring ponds inside the walls.
        List<CityPoint> Foothold(double radius,bool timber,out CityPoint axis,bool reserveQuay=false)
        {
            // A large, well supplied basin can reserve a public waterfront
            // between the first enceinte and the water. Leave constrained
            // islands and narrow valleys at their normal housing capacity.
            if(reserveQuay && !timber && radius>=340 && Clear(C,60))
            {
                // Two future arterials and a tree belt, plus allowance for
                // the coarser contour and its smoothing at the next expansion.
                double reserve=2*CityStreetGraph.HalfWidth(StreetClass.Arterial)+4+
                    Math.Min(45,Math.Max(28,radius/14));
                var setBack=SurveyFootprint(radius,false,false,out axis,reserve);
                if(setBack!=null && Math.Abs(CityGeometry.SignedArea(setBack))>Math.PI*radius*radius*.93)
                    return setBack;
            }
            var result=SurveyFootprint(radius,timber,false,out axis);
            if(result!=null || !Dry(C)) return result;
            // A thin tributary can fit between the eight radial clearance samples
            // and invalidate a whole contour. Retry the affected survey with the
            // actual edges of each square before considering an inland plan.
            return SurveyFootprint(radius,timber,true,out axis);
        }

        List<CityPoint> SurveyFootprint(double radius,bool timber,bool refine,out CityPoint axis,double verge=0)
        {
            axis=new CityPoint(1,0);
            double step=refine ? Math.Max(2,Math.Min(4,radius/125)) : Math.Max(timber?3:4, radius/90);
            double reach=Math.Min(Site.HalfExtent-step*2,radius*(timber?1.48:1.85));
            int half=(int)Math.Ceiling(reach/step)+2, stride=half*2+1;
            int origin=half*stride+half;
            var state=new byte[stride*stride];
            var queue=new Queue<int>();
            double margin=step*.78+(timber?2:10)+verge;
            if (!Clear(C,margin)) margin=Math.Max(2,step*.78);
            if (refine) margin=Math.Min(margin,step*.78+(timber?2:6));
            bool Usable(CityPoint q)
            {
                if (!Clear(q,margin)) return false;
                if (!refine) return true;
                double r=timber?1.2:2.3;
                for(int ix=-1;ix<=1;ix++) for(int iy=-1;iy<=1;iy++)
                    if((ix!=0 || iy!=0) && !Clear(q+new CityPoint(ix,iy)*(step*.5),r)) return false;
                return true;
            }
            int budget=Math.Max(30,(int)Math.Round(Math.PI*radius*radius/(step*step)));
            var dir=new[]{1,stride,-1,-stride};
            CityPoint At(int k)=>new CityPoint(k%stride-half,k/stride-half)*step;
            int count=0; double xx=0,xy=0,yy=0,sx=0,sy=0;
            queue.Enqueue(origin); state[origin]=1;
            int first=origin;
            while(queue.Count>0 && count<budget)
            {
                int k=queue.Dequeue();
                var d=At(k);
                if (d.Length>reach || !Usable(C+d)) continue;
                state[k]=2;
                if(k<first) first=k;
                count++;
                sx+=d.X; sy+=d.Y; xx+=d.X*d.X; xy+=d.X*d.Y; yy+=d.Y*d.Y;
                foreach(int delta in dir)
                {
                    int q=k+delta;
                    if(state[q]!=0) continue;
                    state[q]=1; queue.Enqueue(q);
                }
            }
            if(count<6) return null;
            // Major axis of the connected developable ground (translation independent).
            axis=CityPoint.FromAngle(.5*Math.Atan2(2*(xy-sx*sy/count),xx-yy+(sy*sy-sx*sx)/count));
            var raw=new List<CityPoint>();
            // Directed lattice edges, dry square on the left. Prefer the left
            // turn at a diagonal contact so the wall never jumps an inlet.
            int v=first, heading=0;
            var left=new[]{0,-1,-stride-1,-stride};
            for(int s=0;s<=count*4;s++)
            {
                raw.Add(C+At(v)-new CityPoint(.5,.5)*step);
                v+=dir[heading];
                if (v==first) break;
                int turn=(heading+1)%4;
                if(state[v+left[heading]]!=2) heading=turn;
                else if(state[v+left[(heading+3)%4]]==2) heading=(heading+3)%4;
            }
            if(raw.Count<4 || !CityGeometry.Contains(raw,C)) return null;
            var clean=CityGeometry.Simplify(raw,step*1.2);
            var smooth=CityGeometry.Chaikin(clean,2);
            bool Good(List<CityPoint> p)
            {
                if(p.Count<3 || !CityGeometry.Contains(p,C)) return false;
                for(int i=0;i<p.Count;i++) if(!DryLine(p[i],p[(i+1)%p.Count],timber?1:2)) return false;
                return true;
            }
            if(Good(smooth)) return smooth;
            if(Good(clean)) return clean;
            var tidy=CityGeometry.Simplify(raw,step*.05);
            if(Good(tidy)) return tidy;
            return refine && Good(raw) ? raw : null;
        }

        // A coast can leave room for a wall but no room to offset it six
        // metres further out. Allocate that corridor before cutting the
        // streets and lots. One failed shoulder must not place the entire
        // curtain on the centreline of the ring street.
        List<CityPoint> ShoreWall(List<CityPoint> original,CityWall wall,bool outer)
        {
            original=ShoreBoulevard(original);
            if(Site.Terrain is ICityRoadSurvey survey && survey.StreetGround!=Site.Terrain)
                original=DryCircuit(original,C,survey.StreetGround,Site.Terrain);
            int n=original.Count;
            var line=new List<CityPoint>(n);
            var room=new double[n];
            var normals=new CityPoint[n];
            // The exposed footings are 1.88 and 2.28 metres from the
            // centreline. Reserve the actual shoulder in half-metre steps.
            double clearance=outer?2.35:2.0;
            bool fit=true;
            for(int i=0;i<n;i++)
            {
                var a=original[(i+n-1)%n];var p=original[i];var b=original[(i+1)%n];
                var normal=(outer?(b-a).Normalized:((p-a).Normalized+(b-p).Normalized).Normalized).Perp*(-1);
                normals[i]=normal;
                var q=p+normal*6.5;
                line.Add(q);
                room[i]=6.5;
                while(room[i]>.001 && !Clear(p+normal*room[i],clearance))
                { fit=false;room[i]=Math.Max(0,room[i]-.5); }
            }
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                if(CityPoint.Dot(line[j]-line[i],original[j]-original[i])<=0 || !DryLine(line[i],line[j],2))
                {fit=false;break;}
            }
            if(fit){wall.Outline=BypassFoundations(wall,line);return EaseInnerCourse(original,line);}

            // Spread a setback gradually rather than introducing a new
            // hairpin at the last unconstrained survey post. Limit the
            // displacement at a concave turn before the inner offset flips.
            for(int pass=0;pass<10;pass++)
            {
                bool changed=false;
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    var a=original[i];var b=original[j];
                    double allowance=CityPoint.Distance(a,b)*.47;
                    double change=CityPoint.Dot(normals[i]-normals[j],(b-a).Normalized);
                    if(change>.001)
                    {
                        double limit=allowance*1.72/change;
                        if(room[i]>limit || room[j]>limit)
                        {room[i]=Math.Min(room[i],limit);room[j]=Math.Min(room[j],limit);changed=true;}
                    }
                    if(room[i]>room[j]+allowance){room[i]=room[j]+allowance;changed=true;}
                    if(room[j]>room[i]+allowance){room[j]=room[i]+allowance;changed=true;}
                    if(!DryLine(a+normals[i]*room[i],b+normals[j]*room[j],2) && room[i]+room[j]>.001)
                    {
                        room[i]=Math.Max(0,room[i]-.5);
                        room[j]=Math.Max(0,room[j]-.5);
                        changed=true;
                    }
                }
                if(!changed)break;
            }
            var street=new List<CityPoint>(n);
            for(int i=0;i<n;i++)
            {
                var p=original[i];var normal=normals[i];
                line[i]=p+normal*room[i];
                // A half-metre allowance keeps the paved shoulder clear on
                // the inside of a bend when the two offset lengths differ.
                double inset=7-room[i];
                while(inset>.001 && !Clear(p-normal*inset,2))
                    inset=Math.Max(0,inset-1);
                street.Add(p-normal*inset);
            }
            // Tight inlets can bend back on themselves as the inner course
            // is offset. Clip only the short loop, leaving the main body and
            // the old crossing axes intact.
            void ClipReturns(List<CityPoint> points)
            {
                for(int i=0;i<points.Count && points.Count>4;i++)
                {
                    int count=points.Count;
                    for(int k=2;k<=Math.Min(24,count-3);k++)
                    {
                        int j=(i+k)%count;
                        var a=points[i];var b=points[(i+1)%count];
                        if(!CityGeometry.Intersect(a,b,points[j],points[(j+1)%count],out double t,out _))continue;
                        var cut=CityPoint.Lerp(a,b,t);
                        if(CityPoint.Distance(cut,C)<.1)continue;
                        points[(i+1)%count]=cut;
                        int start=(i+2)%count;
                        int tail=Math.Min(k-1,count-start);
                        points.RemoveRange(start,tail);
                        if(tail<k-1)points.RemoveRange(0,k-1-tail);
                        i=Math.Max(-1,i-k);
                        break;
                    }
                }
            }
            ClipReturns(line);
            ClipReturns(street);
            wall.Outline=BypassFoundations(wall,line);
            return EaseInnerCourse(CityGeometry.Contains(street,C)?street:original,line);
        }

        void PlanByShore(CityWall wall, List<CityPoint> ring, CityPoint axis)
        {
            terrainBound=true;
            Core=ShoreWall(ring,wall,false);
            // The historical replay keeps the paths to the old ford, including
            // on narrow promontories where the wall changes its orientation.
            if(Themed || Origins!=null)wall.Gates.AddRange(Crossings(Core,StreetClass.Trunk));
            else
            {
                Graph.Kill(e=>e.Class!=StreetClass.Trunk && e.Era<2 &&
                    CityGeometry.Contains(Core,CityPoint.Lerp(Graph.PA(e),Graph.PB(e),.5)));
                CutTrunksAt(Core,wall);
            }
            for(int i=wall.Gates.Count-1;i>=0;i--)
                for(int j=0;j<i;j++) if(CityPoint.Distance(wall.Gates[i],wall.Gates[j])<26)
                { wall.Gates.RemoveAt(i); break; }
            InsertRing(Core,StreetClass.Street);
            Field.FillPolygon(CityField.Core,Core);
            wall.RingStreet=Core;
            Walls.Add(wall);
            OldRadius=MaxDistance(Core);
            CityPoint mid=CityGeometry.Centroid(Core);
            if (!Clear(mid,14) || !CityGeometry.Contains(Core,mid)) mid=C;
            // Use the long axis for the high street and short streets to the
            // water. Keep joints exact by clipping against polygon edges.
            void Street(CityPoint at,CityPoint dir,StreetClass kind,bool principal)
            {
                double r=OldRadius*2+10;
                var from=at-dir*r; var to=at+dir*r;
                var cuts=new List<double>();
                for(int i=0;i<Core.Count;i++)
                    if(CityGeometry.Intersect(from,to,Core[i],Core[(i+1)%Core.Count],out double t,out _))
                        cuts.Add(t);
                cuts.Sort();
                for(int i=1;i<cuts.Count;i++)
                {
                    var a=CityPoint.Lerp(from,to,cuts[i-1]);
                    var b=CityPoint.Lerp(from,to,cuts[i]);
                    if (CityPoint.Distance(a,b)<18 || !CityGeometry.Contains(Core,(a+b)*.5)) continue;
                    if (!DryLine(a,b,2))
                    {
                        InsertClipped(a,b,kind,p=>Clear(p,3),15);
                        continue;
                    }
                    Graph.Insert(a,b,kind,2);
                    if (principal) { Gate(a,-1); Gate(b,1); }
                }
                void Gate(CityPoint at,int sign)
                {
                    var tip=at+dir*(sign*15);
                    if(!DryLine(at,tip,2)) return;
                    foreach(var g in wall.Gates) if(CityPoint.Distance(at,g)<32) return;
                    wall.Gates.Add(at);
                    Graph.Insert(at,tip,kind,2);
                }
            }
            double longPitch=Site.Form==CityForm.Grid ? 66 : 54;
            double crossPitch=Site.Form==CityForm.Grid ? 75 : 59;
            Street(mid,axis,StreetClass.Street,true);
            Street(mid,axis.Perp,StreetClass.Street,true);
            for(int sign=-1;sign<=1;sign+=2)
            {
                for(double offset=longPitch;offset<2*OldRadius;offset+=longPitch)
                    Street(mid+axis.Perp*(sign*offset),axis,StreetClass.Lane,false);
                for(double offset=crossPitch;offset<2*OldRadius;offset+=crossPitch)
                {
                    var lean=Site.Form switch { CityForm.Organic=>rng.Gauss(.13), CityForm.Radial=>sign*.18, _=>0 };
                    Street(mid+axis*(sign*offset),axis.Perp.Rotate(lean),StreetClass.Lane,false);
                }
            }
            if (wall.Gates.Count==0)
            {
                int best=0;
                for(int i=1;i<Core.Count;i++)
                    if(CityPoint.Distance(Core[i],C)<CityPoint.Distance(Core[best],C)) best=i;
                wall.Gates.Add(Core[best]);
                if (DryLine(C,Core[best])) Graph.Insert(C,Core[best],StreetClass.Street,2);
            }
            var seat=mid+axis*22+axis.Perp*24;
            if(Clear(seat,24) && CityGeometry.Contains(Core,seat))
                Palace=new List<CityPoint>(CityGeometry.Quad(seat,axis,24,25));
        }
    }
}
