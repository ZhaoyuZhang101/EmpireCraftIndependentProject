using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetWallPlan
    {
        readonly struct Pavement
        {
            public readonly CityPoint Centre,Axis;
            public readonly double Length,Half;
            public Pavement(CityPoint a,CityPoint b,double width)
            {
                Axis=(b-a).Normalized;Centre=(a+b)*.5;Length=(b-a).Length*.5;Half=width;
            }
            // Minimum translation of the curtain outside a finite carriageway.
            public CityPoint Clearance(CityPoint a,CityPoint b,double inside,double outside)
            {
                var dir=(b-a).Normalized;
                var delta=(a+b)*.5-Centre+dir.Perp*((outside-inside)*.5);
                double length=(b-a).Length*.5,radius=(inside+outside)*.5;
                var x=Axis;var y=Axis.Perp;
                double c=Math.Abs(CityPoint.Dot(x,dir)),s=Math.Abs(CityPoint.Cross(x,dir));
                double best=double.MaxValue;
                CityPoint force=default;
                bool Test(CityPoint axis,double extent)
                {
                    double d=CityPoint.Dot(axis,delta),depth=extent-Math.Abs(d);
                    if(depth<=0)return false;
                    if(depth<best){best=depth;force=axis*(d<0?-depth:depth);}
                    return true;
                }
                return Test(x,Length+c*length+s*radius) && Test(y,Half+s*length+c*radius) &&
                    Test(dir,Length*c+Half*s+length) && Test(dir.Perp,Length*s+Half*c+radius)?force:default;
            }
        }

        static readonly int[] returnOffsets={0,2,-2,4,-4,7,-7,9};

        // Where there is less than one footing between two approaches,
        // use a single compact threshold instead of burying a short return.
        internal void UnifyOpenings(CityStreetGraph streets,ICityTerrain terrain,CityParcelIndex civic)
        {
            int n=Spans.Count;
            var overlap=new bool[n];
            var stone=Timber?1.30:Wall.Era==2?1.88:2.28;
            var inner=stone;
            bool any=false;
            bool Fits(CityPoint a,CityPoint b,double d,double w)
            {
                foreach(int id in streets.EdgesNear(a,b,9))
                {
                    var road=streets.Edges[id];if(road.Class>=StreetClass.Expressway)continue;
                    var sheet=new Pavement(streets.PA(road),streets.PB(road),streets.PavedHalfWidth(road.Class)+.045);
                    if(sheet.Clearance(a,b,d,w).Length>.001)return false;
                }
                return true;
            }
            bool Open(CityPoint a,CityPoint b,bool small)
            {
                var dir=(b-a).Normalized;
                double jamb=Timber?(b-a).Length*.18:small?1.28:4.94;
                double reach=Timber?.96:small?1.8:Wall.Era==2?3.36:3.77;
                return Fits(a-dir*jamb,a,reach,reach)&&Fits(b,b+dir*jamb,reach,reach);
            }
            int first=0;
            for(int i=0;i<n;i++)
            {
                var part=Spans[i];
                if(part.Gate<0 ? Fits(part.A,part.B,stone+.055,inner+.055) :
                    Open(part.A,part.B,Portals[part.Gate].Compact))
                {first=(i+1)%n;continue;}
                overlap[i]=any=true;
            }
            if(!any)return;
            for(int i=0;i<n;i++)
            {
                if(!overlap[i])continue;
                int j=(i+n-1)%n,k=(i+1)%n;
                if(!overlap[j]&&Spans[j].Gate<0 && Spans[j].Length<5 && Spans[i].Gate<0)overlap[j]=true;
                if(!overlap[k]&&Spans[k].Gate<0 && Spans[k].Length<5 && Spans[i].Gate<0)overlap[k]=true;
            }
            for(int i=0;i<n;i++)if(!overlap[i]){first=(i+1)%n;break;}
            var next=new List<Span>();
            var doors=new List<Portal>();
            void Keep(Span s)
            {
                if(s.Gate<0)next.Add(s);
                else
                {
                    next.Add(new Span(s.A,s.B,s.Outside,doors.Count,s.Section));
                    doors.Add(Portals[s.Gate]);
                }
            }
            void AddDoor(CityPoint a,CityPoint b,bool water)
            {
                var p=(a+b)*.5;
                int sector=SectionAt(p);
                double best=double.MaxValue,station=0;
                var path=Wall.Outline;
                for(int j=0;j<path.Count;j++)
                {
                    double dist=CityGeometry.SegmentDistance(p,path[j],path[(j+1)%path.Count],out double t);
                    if(dist<best){best=dist;station=vertex[j]+(vertex[j+1]-vertex[j])*t;}
                }
                var axis=(b-a).Normalized;
                var face=axis.Perp*winding;
                next.Add(new Span(a,b,face,doors.Count,sector));
                doors.Add(new Portal(p,axis,face,station,sector,(b-a).Length,(b-a).Length*.5,true,water));
            }
            for(int k=0;k<n;)
            {
                int i=(first+k)%n;
                if(!overlap[i]){Keep(Spans[i]);k++;continue;}
                int begin=k;
                bool water=false;
                while(k<n && overlap[(first+k)%n])
                {
                    var s=Spans[(first+k++)%n];
                    if(s.Gate>=0)water|=Portals[s.Gate].WaterGate;
                }
                var a=Spans[i].A;var b=Spans[(first+k-1)%n].B;
                bool Legal(CityPoint l,CityPoint r)=> (r-l).Length>=2.2 && Open(l,r,true) &&
                    DryThreshold(l,r,terrain) && !civic.Blocked(l,r,.5);
                var span=(b-a).Length;
                if(span<=17 && Legal(a,b)){AddDoor(a,b,water);continue;}
                bool Setback()
                {
                    var t=(b-a).Normalized;
                    if(span<2.5)return false;
                    double side=winding;
                    bool Clear(CityPoint p,CityPoint q)=>Fits(p,q,inner+.28,inner+.28) &&
                        !civic.Blocked(p,q,inner+.35) && DryThreshold(p,q,terrain);
                    for(int h=3;h<=18;h++)
                    for(int direction=-1;direction<=1;direction+=2)
                    foreach(int inset in returnOffsets)
                    {
                        if(2*inset>span-2.5)continue;
                        var shift=t.Perp*(side*direction*h);
                        var p=a+shift+t*inset;var q=b+shift-t*inset;
                        if(!Clear(p,q))continue;
                        bool l=Clear(a,p),r=Clear(q,b);
                        if(!l&&!Legal(a,p) || !r&&!Legal(q,b))continue;
                        bool crosses=false;
                        for(int j=0;j<n;j++)
                        {
                            var s=Spans[j];int x=(j+n-first)%n;
                            if(x>=begin && x<k)continue;
                            if(CityGeometry.Intersect(p,q,s.A,s.B,out _,out _)||
                                CityGeometry.Intersect(a,p,s.A,s.B,out double u,out _) && u>.0001 ||
                                CityGeometry.Intersect(q,b,s.A,s.B,out double v,out _) && v<.9999)
                                {crosses=true;break;}
                        }
                        if(crosses)continue;
                        void Solid(CityPoint start,CityPoint end)
                        {
                            int count=(int)Math.Ceiling((end-start).Length/10);
                            for(int j=0;j<count;j++)
                            {
                                var from=CityPoint.Lerp(start,end,(double)j/count);
                                var to=CityPoint.Lerp(start,end,(double)(j+1)/count);
                                next.Add(new Span(from,to,(end-start).Normalized.Perp*winding,-1,SectionAt((from+to)*.5)));
                            }
                        }
                        if(l)Solid(a,p);else AddDoor(a,p,water);
                        Solid(p,q);
                        if(r)Solid(q,b);else AddDoor(q,b,water);
                        return true;
                    }
                    return false;
                }
                if(Setback())continue;
                if(span<=44&&Legal(a,b)){AddDoor(a,b,water);continue;}
                if(FitFrontage(streets,terrain,civic,i,k-begin,stone,AddDoor,next))continue;
                for(int j=begin;j<k;j++)Keep(Spans[(first+j)%n]);
            }
            // A new wicket can replace the last fragment of wall beside a
            // landing. Seat the common post on both final openings. Reserve
            // the full width of the straight street while the masonry can
            // still move, before publication and before the first house.
            if(!Timber && Wall.PioneerRing<0)
            for(int i=0;i<next.Count;i++)
            {
                var span=next[i];
                if(span.Gate<0 || !doors[span.Gate].WaterGate || span.Length<8)continue;
                int left=(i+next.Count-1)%next.Count,right=(i+1)%next.Count;
                if(next[left].Gate>=0)ClearCorner(i,left,false);
                if(next[right].Gate>=0)ClearCorner(i,right,true);
            }
            void ClearCorner(int i,int j,bool right)
            {
                var gate=next[i];var stub=next[j];
                if(gate.Gate==stub.Gate || !doors[stub.Gate].Compact || stub.Length>gate.Length*.6)return;
                var away=right?gate.A:gate.B;
                var post=right?gate.B:gate.A;
                var other=right?stub.B:stub.A;
                var along=(post-away).Normalized;
                double width=0;
                foreach(int id in streets.EdgesNear(gate.Centre,gate.Centre,2))
                {
                    var e=streets.Edges[id];
                    if(e.Class>=StreetClass.Expressway || e.Bridge ||
                        CityGeometry.SegmentDistance(gate.Centre,streets.PA(e),streets.PB(e),out _)>1.4)continue;
                    int tip=streets.Degree(e.A)==1?e.A:streets.Degree(e.B)==1?e.B:-1;
                    if(tip<0 || (streets.P(tip)-gate.Centre).Length>12)continue;
                    width=Math.Max(width,streets.PavedHalfWidth(e.Class));
                }
                if(width<=0 || width+.4>=gate.Length*.5)return;
                bool Clear(CityPoint p)
                {
                    var line=new Pavement((p+away)*.5-gate.Outside*4,(p+away)*.5+gate.Outside*4,width+.15);
                    return line.Clearance(p,p+(p-other).Normalized*1.28,1.82,1.82).Length<.001;
                }
                if(Clear(post))return;
                for(double d=.2;d<.81;d+=.2)
                {
                    var p=post+along*d;
                    if(!Clear(p) || (other-p).Length<2.6 || !Open(away,p,true) || !Open(p,other,true) ||
                        !DryThreshold(p,other,terrain) || !DryThreshold(post,p,terrain) ||
                        civic.Blocked(p,other,1.8) || civic.Blocked(post,p,1.8))continue;
                    if(streets.Reserves?.Blocked(post,p,1.8)==true ||
                       streets.Reserves?.Blocked(other,p,1.8)==true)continue;
                    bool crossed=false;
                    for(int s=0;s<next.Count;s++)
                    {
                        if(s==i || s==j)continue;
                        var segment=next[s];
                        if(CityGeometry.Intersect(post,p,segment.A,segment.B,out _,out _) ||
                           CityGeometry.Intersect(other,p,segment.A,segment.B,out double t,out _) && t>1e-6)
                        {crossed=true;break;}
                    }
                    if(crossed)continue;
                    void Put(int k,CityPoint a,CityPoint b)
                    {
                        var h=next[k];var prior=doors[h.Gate];
                        var along=(b-a).Normalized;
                        next[k]=new Span(a,b,along.Perp*winding,h.Gate,h.Section);
                        doors[h.Gate]=new Portal((a+b)*.5,along,along.Perp*winding,prior.Station,prior.Section,
                            (b-a).Length,prior.HalfArc,true,prior.WaterGate);
                    }
                    Put(i,right?away:p,right?p:away);
                    Put(j,right?p:other,right?other:p);
                    break;
                }
            }
            Spans.Clear();Spans.AddRange(next);
            Portals.Clear();Portals.AddRange(doors);
        }

        // A historic entrance can point down a vacated cul-de-sac between
        // two public courtyards. End the wall at the useful corner instead
        // of fitting a sub-metre gate and doubled-back courses into that slit.
        void RetireBlindWickets(CityStreetGraph streets,ICityTerrain terrain,CityParcelIndex civic)
        {
            for(int id=Portals.Count-1;id>=0 && Portals.Count>1;id--)
            {
                var gate=Portals[id];
                if(gate.Width>=2.2)continue;
                int i=Spans.FindIndex(s=>s.Gate==id);
                if(i<0 || Spans.Count<5)continue;
                int left=(i+Spans.Count-1)%Spans.Count,right=(i+1)%Spans.Count;
                var before=Spans[left];var after=Spans[right];
                if(before.Gate>=0 || after.Gate>=0)continue;
                var a=before.A;var b=after.B;
                if((b-a).Length<.05 || (b-a).Length>24 || !DryThreshold(a,b,terrain) || civic.Blocked(a,b,3.1))continue;
                bool ok=true;
                foreach(int k in streets.EdgesNear(a,b,8))
                {
                    var e=streets.Edges[k];
                    if(e.Class>=StreetClass.Expressway)continue;
                    var road=new Pavement(streets.PA(e),streets.PB(e),streets.PavedHalfWidth(e.Class));
                    if(road.Clearance(a,b,2.75,2.75).Length>0){ok=false;break;}
                }
                if(!ok)continue;
                Portals.RemoveAt(id);
                Spans[left]=new Span(a,b,(b-a).Normalized.Perp*winding,-1,before.Section);
                Spans.RemoveAt(Math.Max(i,right));
                Spans.RemoveAt(Math.Min(i,right));
                for(int j=0;j<Spans.Count;j++)
                {
                    var s=Spans[j];
                    if(s.Gate>id)Spans[j]=new Span(s.A,s.B,s.Outside,s.Gate-1,s.Section);
                }
            }
        }

        // A widened road can clip one edge of a pier without crossing
        // the centreline. Resolve finite street rectangles and inherited
        // eaves together. A shared post moves both adjoining courses.
        void FitCivicEdges(CityStreetGraph streets,ICityTerrain terrain,CityParcelIndex civic)
        {
            if(Wall.Twins.Length!=0 || Spans.Count<3)return;
            // A tight mitre can swing the 1.30 m timber walk past either
            // end of a short stockade. Reserve its full reach on both sides.
            double depth=Timber?1.30:Wall.Era==2?1.88:2.28;
            var points=new List<CityPoint>(Spans.Count);
            var steps=new List<int>(Spans.Count);
            var tests=new List<(int point,Pavement street)>();
            foreach(var span in Spans)
            {
                if(span.Gate>=0 && steps.Count>0 && span.Gate==steps[steps.Count-1])continue;
                points.Add(span.A);steps.Add(span.Gate);
            }
            int n=points.Count;
            for(int i=0;i<n;i++)
            {
                var a=points[i];var b=points[(i+1)%n];
                var reach=steps[i]>=0?12:9;
                foreach(int id in streets.EdgesNear(a,b,reach))
                {
                    var edge=streets.Edges[id];
                    if(edge.Class>=StreetClass.Expressway)continue;
                    var x=streets.PA(edge);var y=streets.PB(edge);
                    if(Math.Max(x.X,y.X)<Math.Min(a.X,b.X)-reach || Math.Min(x.X,y.X)>Math.Max(a.X,b.X)+reach ||
                       Math.Max(x.Y,y.Y)<Math.Min(a.Y,b.Y)-reach || Math.Min(x.Y,y.Y)>Math.Max(a.Y,b.Y)+reach)continue;
                    tests.Add((i,new Pavement(x,y,streets.PavedHalfWidth(edge.Class)+.12)));
                }
            }
            var compact=new bool[Portals.Count];
            for(int i=0;i<compact.Length;i++)compact[i]=Portals[i].Compact;
            civic.VisitFootprints(roof=>
            {
                if(roof.Length!=4)return;
                var building=new Pavement((roof[0]+roof[3])*.5,(roof[1]+roof[2])*.5,(roof[3]-roof[0]).Length*.5+.45);
                for(int i=0;i<n;i++)
                   if((points[i]-building.Centre).Length<=building.Length+building.Half+36)tests.Add((i,building));
            });
            var shifts=new CityPoint[n];
            bool changed=false;
            for(int pass=0;pass<8;pass++)
            {
                Array.Clear(shifts,0,n);
                bool adjusted=false;
                foreach(var (i,road) in tests)
                {
                    int j=(i+1)%n;
                    var a=points[i];var b=points[j];
                    int gate=steps[i];
                    if(gate<0)
                    {
                        var offset=road.Clearance(a,b,depth+.18,depth+.18);
                        Move(i,offset);Move(j,offset);
                    }
                    else
                    {
                        var t=(b-a).Normalized;
                        for(int k=-1;k<=1;k+=2)
                        {
                            var end=k<0?a:b;
                            CityPoint Gap()
                            {
                                double d=Timber?.97:compact[gate]?1.82:Wall.Era==2?3.38:3.78;
                                double length=Timber?(b-a).Length*.18:compact[gate]?1.28:4.94;
                                return road.Clearance(end,end+t*(k*length),d,d);
                            }
                            var force=Gap();
                            if(!compact[gate]&&!Timber&&force.Length>.0001)
                            {compact[gate]=true;changed=true;force=Gap();}
                            Move(k<0?i:j,force);
                        }
                    }
                }
                if(!adjusted)break;
                changed=true;
                for(int smooth=0;smooth<3;smooth++)
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    double limit=(points[j]-points[i]).Length*.43;
                    var diff=shifts[i]-shifts[j];
                    double dist=diff.Length;
                    if(dist<=limit)continue;
                    var step=diff*(1-limit/dist);
                    if(shifts[i].Length>=shifts[j].Length)shifts[j]+=step;
                    else shifts[i]-=step;
                }
                for(int i=0;i<n;i++)
                {
                    if(shifts[i].Length<.001)continue;
                    var target=points[i]+shifts[i];
                    if(terrain!=null)
                    for(int k=0;k<6 && (terrain.IsWater(target.X,target.Y)||terrain.IsSteep(target.X,target.Y)
                        ||terrain.IsWater(target.X+.15,target.Y+.15)||terrain.IsWater(target.X-.15,target.Y-.15));k++)
                        target=CityPoint.Lerp(points[i],target,.5);
                    if(terrain!=null && (terrain.IsWater(target.X,target.Y)||terrain.IsSteep(target.X,target.Y)))continue;
                    points[i]=target;
                }
                void Move(int i,CityPoint force)
                {
                    double length=force.Length;
                    if(length<.004 || shifts[i].Length>=length)return;
                    shifts[i]=force*(Math.Min(2.1,length)/length);
                    adjusted=true;
                }
            }
            if(!changed)return;
            Spans.Clear();
            for(int i=0;i<n;i++)
            {
                var a=points[i];var b=points[(i+1)%n];
                int gate=steps[i];
                var along=(b-a).Normalized;
                var centre=(a+b)*.5;
                var outside=along.Perp*winding;
                if(gate>=0)
                {
                    var p=Portals[gate];
                    Portals[gate]=new Portal(centre,along,outside,p.Station,p.Section,(b-a).Length,p.HalfArc,compact[gate],p.WaterGate);
                }
                Spans.Add(new Span(a,b,outside,gate,SectionAt(centre)));
            }
            UnifyOpenings(streets,terrain,civic);
            RetireBlindWickets(streets,terrain,civic);
        }
    }
}
