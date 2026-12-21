using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A measured, read-only view of one surveyed outline. The generator marks gates
    // on the ring street; that street can be several metres inside the actual wall.
    // Cutting intervals on the perimeter also handles a portal crossing vertex zero.
    public sealed partial class CityStreetWallPlan
    {
        public readonly struct Portal
        {
            public readonly CityPoint Centre, Along, Outside;
            // The door is a chord. At a bend its width is less than the
            // corresponding arc removed from the curtain.
            public readonly double Station, Width, HalfArc;
            public readonly int Face, Section;
            public readonly bool Compact,WaterGate;
            internal readonly bool Shoulders;
            internal Portal(CityPoint p,CityPoint along,CityPoint outside,double s,int section,
                double width,double halfArc,bool compact,bool waterGate=false,bool shoulders=false)
            {
                Centre=p; Along=along; Outside=outside; Station=s;
                Face=section/5; Section=section; Width=width; HalfArc=halfArc;
                Compact=compact || waterGate; WaterGate=waterGate; Shoulders=shoulders;
            }
        }
        public readonly struct Span
        {
            public readonly CityPoint A, B, Centre, Outside;
            public readonly CityPoint StartOffset, EndOffset;
            public bool Bends => CityPoint.Dot(StartOffset-Outside,StartOffset-Outside)>1e-9 ||
                CityPoint.Dot(EndOffset-Outside,EndOffset-Outside)>1e-9;
            public readonly int Gate, Section;
            public readonly double Length;
            readonly double runAt,runLength,turnAt,turnLength;
            public bool RowStarts => runAt<1e-6;
            public bool RowEnds => runAt+Length>=runLength-1e-6;
            internal Span(CityPoint a,CityPoint b,CityPoint outside,int gate,int section)
                : this(a,b,outside,gate,section,outside,outside) {}
            internal Span(CityPoint a,CityPoint b,CityPoint outside,int gate,int section,
                CityPoint startOffset,CityPoint endOffset,double runAt=0,double runLength=0,
                double turnAt=0,double turnLength=0)
            {
                A=a; B=b; Centre=(a+b)*.5; Outside=outside;
                StartOffset=startOffset; EndOffset=endOffset;
                Gate=gate; Section=section; Length=CityPoint.Distance(a,b);
                this.runAt=runAt;this.runLength=runLength;
                this.turnAt=turnAt;this.turnLength=turnLength;
            }

            // Projected chainage along a course at a signed offset. Its inner
            // and outer rows can have different counts of full-sized stones.
            // Neither a sector boundary nor a mesh batch restarts the spacing.
            public double Course(double outward,double nominal,out double station,out double pitch)
            {
                double width=Length+CityPoint.Dot(EndOffset-StartOffset,(B-A).Normalized)*outward;
                station=runAt+outward*turnAt;
                double length=runLength+outward*turnLength;
                pitch=length/Math.Max(1,Math.Round(length/nominal));
                return width;
            }

            // Chord error for n equal steps is at most max|f''|/(8*n*n).
            // Trace's sideways cubic has linear second derivative. Its
            // endpoint values are also affine in the signed course offset.
            // Check both extremes of that offset to include either footing.
            double Curvature(double z)
            {
                var delta=(B-A)+(EndOffset-StartOffset)*z;
                double a=CityPoint.Dot(delta,StartOffset)/Math.Max(.5,CityPoint.Dot(Outside,StartOffset));
                double b=CityPoint.Dot(delta,EndOffset)/Math.Max(.5,CityPoint.Dot(Outside,EndOffset));
                return Math.Max(Math.Abs(4*a+2*b),Math.Abs(2*a+4*b));
            }

            public int SurfaceSteps(double reach,bool detail)
            {
                if(!Bends)return 1;
                // Clamping either handle to the common cap cannot increase
                // max(|4a+2b|,|2a+4b|), and limits the sum to six caps.
                double max=Math.Min(6*Math.Min(1.1,Length*.36),Math.Max(Curvature(-reach),Curvature(reach)));
                return Math.Max(1,(int)Math.Ceiling(Math.Sqrt(max/(8*(detail?.010:.030)))));
            }

            // Follow the shared cross sections. A short Hermite transition
            // softens survey corners without displacing an actual doorway,
            // spreading a sharp turn into a neighbouring street, or lifting
            // the masonry off the ground. Parameter t is monotone along AB.
            public CityPoint Trace(double t,double outward)
            {
                if(t<=0)return A+StartOffset*outward;
                if(t>=1)return B+EndOffset*outward;
                var p=A+StartOffset*outward;
                var q=B+EndOffset*outward;
                var delta=q-p;
                double d0=-CityPoint.Dot(delta,StartOffset)/Math.Max(.5,CityPoint.Dot(Outside,StartOffset));
                double d1=-CityPoint.Dot(delta,EndOffset)/Math.Max(.5,CityPoint.Dot(Outside,EndOffset));
                double cap=Math.Min(1.1,Length*.36);
                d0=Math.Max(-cap,Math.Min(cap,d0));
                d1=Math.Max(-cap,Math.Min(cap,d1));
                return p+delta*t+Outside*(t*(1-t)*((1-t)*d0-t*d1));
            }
        }

        public readonly CityWall Wall;
        public readonly double Length, HalfGate;
        public readonly List<Portal> Portals = new List<Portal>();
        public readonly List<Span> Spans = new List<Span>();
        public readonly int Rank;
        public bool Timber => Wall.Era==0;
        readonly double[] vertex;
        readonly Span[] impact = new Span[20];
        readonly double winding;
        readonly double cx, cy, hx, hy;
        const int GroupSize=12;
        readonly (double x0,double y0,double x1,double y1)[] groupBounds=Array.Empty<(double,double,double,double)>();

        static List<CityWall> MainWalls(CityGrowth city,List<CityWall> minor)
        {
            var main = new List<CityWall>();
            foreach (var ring in city.Walls)
            {
                if (ring.Demolished || ring.Outline==null || ring.Outline.Count<3) continue;
                (CityGeometry.Contains(ring.Outline,city.Site.Centre) ? main : minor)?.Add(ring);
            }
            main.Sort((x,y)=>Math.Abs(CityGeometry.SignedArea(y.Outline)).CompareTo(Math.Abs(CityGeometry.SignedArea(x.Outline))));
            return main;
        }

        // A distant map only needs the outer road crossings. Use the same
        // chord and gate spacing as the street mesh, without subdividing
        // walls, surveying siege approaches or retaining the growth graph.
        public static IReadOnlyList<Portal> OuterPortals(CityGrowth city)
        {
            var main=MainWalls(city,null);
            if(main.Count==0)return Array.Empty<Portal>();
            return new CityStreetWallPlan(main[0],0,city.Graph,city.Site.Terrain,portalsOnly:true,civic:city.Origins?.Plots).Portals;
        }

        public static List<CityStreetWallPlan> Build(CityGrowth city) => Build(city,false);

        // A static overview has no paths and no active damage. Keep its spans
        // identical, but skip the collision index and walkability samples.
        internal static List<CityStreetWallPlan> Build(CityGrowth city,bool mapOnly)
        {
            var minor = new List<CityWall>();
            var main = MainWalls(city,minor);
            var rings = new List<CityStreetWallPlan>();
            for (int i=0;i<main.Count;i++) rings.Add(new CityStreetWallPlan(main[i],i,city.Graph,city.Site.Terrain,mapOnly:mapOnly,civic:city.Origins?.Plots));
            foreach (var hamlet in minor) rings.Add(new CityStreetWallPlan(hamlet,-1,city.Graph,city.Site.Terrain,mapOnly:mapOnly,civic:city.Origins?.Plots));
            return rings;
        }

        CityStreetWallPlan(CityWall wall,int rank,CityStreetGraph streets,ICityTerrain terrain,
            bool portalsOnly=false,bool mapOnly=false,CityParcelIndex civic=null)
        {
            // Paid streets reserve their enclosure before the first house.
            // A later approach may open a gate, never relocate that corner.
            for(int k=0;wall.PioneerRing<0 && civic==null && k<6;k++)
            {
                var next=EaseGrazingLanes(wall,streets,terrain);
                if(ReferenceEquals(next,wall))break;
                wall=next;
            }
            Wall=wall;
            Rank=rank;
            HalfGate=Timber ? 2.75 : 4.2;
            var p=wall.Outline;
            vertex=new double[p.Count+1];
            winding=CityGeometry.SignedArea(p)>=0 ? -1 : 1;
            double x0=p[0].X, x1=x0, y0=p[0].Y, y1=y0;
            for (int i=0;i<p.Count;i++)
            {
                vertex[i+1]=vertex[i]+CityPoint.Distance(p[i],p[(i+1)%p.Count]);
                x0=Math.Min(x0,p[i].X); x1=Math.Max(x1,p[i].X);
                y0=Math.Min(y0,p[i].Y); y1=Math.Max(y1,p[i].Y);
            }
            cx=(x0+x1)*.5; cy=(y0+y1)*.5;
            hx=Math.Max(1,(x1-x0)*.5); hy=Math.Max(1,(y1-y0)*.5);
            Length=vertex[p.Count];
            if (Length<.01) return;
            bool published=wall.Streetside!=null && wall.PublishedAt==streets.Generation;
            if(published)
            {
                Portals.AddRange(wall.Streetside.Portals);
                if(portalsOnly)return;
                Spans.AddRange(wall.Streetside.Spans);
            }
            else if(portalsOnly && civic==null)
            {
                SurveyPortals(streets,terrain);
                return;
            }
            else SurveyCourses(streets,terrain,civic);
            double measured=0;
            foreach(var piece in Spans)measured+=piece.Length;
            Length=measured;
            if(!published)JoinSpans();
            if(mapOnly || portalsOnly)return;
            // Neighbouring pieces follow the same outline. Bound short runs
            // once so a street query need not intersect the entire perimeter.
            groupBounds=new (double,double,double,double)[(Spans.Count+GroupSize-1)/GroupSize];
            for(int k=0;k<groupBounds.Length;k++)
            {
                int start=k*GroupSize, end=Math.Min(start+GroupSize,Spans.Count);
                var corner=Spans[start].A;
                double left=corner.X, right=corner.X, bottom=corner.Y, top=corner.Y;
                for(int j=start;j<end;j++)
                {
                    var piece=Spans[j];
                    left=Math.Min(left,Math.Min(piece.A.X,piece.B.X));
                    right=Math.Max(right,Math.Max(piece.A.X,piece.B.X));
                    bottom=Math.Min(bottom,Math.Min(piece.A.Y,piece.B.Y));
                    top=Math.Max(top,Math.Max(piece.A.Y,piece.B.Y));
                }
                groupBounds[k]=(left-1e-6,bottom-1e-6,right+1e-6,top+1e-6);
            }
            // Each campaign sector can be hundreds of metres long. Pick one piece
            // for the hole, away from the doors, with the widest continuous deck.
            var best=new double[impact.Length];
            foreach (var span in Spans)
            {
                if (span.Gate>=0) continue;
                double gap=22;
                foreach (var gate in Portals)
                    gap=Math.Min(gap,CityPoint.Distance(gate.Centre,span.Centre));
                double score=Math.Min(span.Length,8.5)+Math.Max(0,gap-7)*.22;
                // A short section with a real land approach is preferable to an
                // otherwise perfect stretch that drops straight into a harbour.
                if (HasDryApproach(span,terrain)) score+=16;
                if (score<=best[span.Section]) continue;
                impact[span.Section]=span;
                best[span.Section]=score;
            }
        }

        void SurveyCourses(CityStreetGraph streets,ICityTerrain terrain,CityParcelIndex civic)
        {
            var crossings=SurveyPortals(streets,terrain);
            // Split at the corners and the exact threshold of every opening. No
            // segment straddles a door leaf, irrespective of the zoom level.
            var cuts=new List<double>(vertex);
            foreach (var g in Portals)
            {
                cuts.Add(Wrap(g.Station-g.HalfArc));
                cuts.Add(Wrap(g.Station+g.HalfArc));
            }
            cuts.Sort();
            // Start in masonry rather than the middle of a portal which
            // straddles station zero. Each door gets exactly one straight
            // threshold plus, for oblique streets, two short return walls.
            int first=0;
            for(int i=0;i+1<cuts.Count;i++)
                if(cuts[i+1]-cuts[i]>1e-6 && GateAt((cuts[i+1]+cuts[i])*.5)<0){first=i;break;}
            int previous=-1;
            for (int k=0;k+1<cuts.Count;k++)
            {
                int i=(first+k)%(cuts.Count-1);
                double begin=cuts[i],end=cuts[i+1];
                if(end-begin<1e-6)continue;
                int index=GateAt((begin+end)*.5);
                if(index<0)Append(At(begin),At(end),-1);
                else if(index!=previous)
                {
                    var door=Portals[index];
                    var half=door.Along*(door.Width*.5);
                    // Two compact wickets share the dry return between
                    // their inner piers when their reserved arcs touch.
                    int prev=(index+Portals.Count-1)%Portals.Count;
                    int next=(index+1)%Portals.Count;
                    bool Shares(Portal a,Portal b)=>
                        Math.Abs(Wrap(b.Station-a.Station)-a.HalfArc-b.HalfArc)<1e-6;
                    var prior=Portals[prev];
                    var tie=Shares(prior,door)?prior.Centre+prior.Along*(prior.Width*.5):
                        At(door.Station-door.HalfArc);
                    var left=door.Centre-half;var right=door.Centre+half;
                    var before=door.Shoulders?Shoulder(left,tie,door.Along*(-1)):left;
                    Append(tie,before,-1);Append(before,left,-1);
                    Append(left,right,index);
                    if(!Shares(door,Portals[next]))
                    {
                        var endTie=At(door.Station+door.HalfArc);
                        var after=door.Shoulders?Shoulder(right,endTie,door.Along):right;
                        Append(right,after,-1);Append(after,endTie,-1);
                    }
                }
                previous=index;
            }
            void Append(CityPoint start,CityPoint end,int gate)
            {
                double distance=CityPoint.Distance(start,end);
                if(distance<1e-6)return;
                int count=(int)Math.Ceiling(distance/(Timber?6:12));
                var outward=(end-start).Normalized.Perp*winding;
                var a=start;
                for(int j=1;j<=count;j++)
                {
                    var b=j==count?end:CityPoint.Lerp(start,end,(double)j/count);
                    Spans.Add(new Span(a,b,outward,gate,SectionAt((a+b)*.5)));
                    a=b;
                }
            }
            ClearReturns(terrain,crossings,civic!=null);
            RoundReturns(streets,terrain);
            if(civic!=null)FitCivicEdges(streets,terrain,civic);
        }

        public static bool HasDryApproach(Span span,ICityTerrain terrain)
        {
            if(span.Gate>=0 || span.Length<3) return false;
            if(terrain==null) return true;
            for(int i=-5;i<=8;i++)
            {
                var p=span.Centre+span.Outside*i;
                if(terrain.IsWater(p.X,p.Y) || terrain.IsSteep(p.X,p.Y)) return false;
            }
            return true;
        }

        public Span HitSpan(int section) => (uint)section<impact.Length ? impact[section] : default;
        public int SpanStage(Span span,CitySiegeMarks damage)
        {
            int stage=Stage(damage,span.Section);
            if (stage==0) return 0;
            var focus=impact[span.Section];
            if (span.Centre.Equals(focus.Centre)) return stage;
            double distance=CityPoint.Distance(focus.Centre,span.Centre);
            return distance<=14 ? Math.Max(0,stage-1) : 0;
        }
        // On a tiny stockade the entire section can be occupied by a gate.
        public bool GateLost(Portal gate,CitySiegeMarks damage) =>
            impact[gate.Section].Length==0 && Stage(damage,gate.Section)==3;

        int SectionAt(CityPoint p)
        {
            CitySiegeMarks.Locate(cx,cy,hx,hy,p,out int face,out int part);
            return face*5+part;
        }

        double Wrap(double s) => s-Math.Floor(s/Length)*Length;
        CityPoint At(double station)
        {
            var pts=Wall.Outline;
            double s=Wrap(station);
            int i=Array.BinarySearch(vertex,s);
            if (i>=0) return pts[i%pts.Count];
            i=Math.Max(0,~i-1);
            return CityPoint.Lerp(pts[i],pts[(i+1)%pts.Count],(s-vertex[i])/(vertex[i+1]-vertex[i]));
        }
        int GateAt(double s)
        {
            for (int i=0;i<Portals.Count;i++)
            {
                double d=Math.Abs(Portals[i].Station-s);
                if (Math.Min(d,Length-d)<Portals[i].HalfArc) return i;
            }
            return -1;
        }
        public static int Stage(CitySiegeMarks marks,int section) => marks?.Stage(section/5,section%5) ?? 0;

        // The caller supplies only this ring's active damage and its current door mask.
        public bool Blocks(CityPoint a, CityPoint b, int closed, CitySiegeMarks damage)
        {
            // A door is a straight chord, including at sharp corners of an organic stockade.
            if (closed!=0) foreach (var gate in Portals)
            {
                if ((closed & (1<<gate.Face))==0 || GateLost(gate,damage)) continue;
                var half=gate.Along*(gate.Width*.5);
                if (CityGeometry.Intersect(a,b,gate.Centre-half,gate.Centre+half,out _,out _)) return true;
            }
            double x0=Math.Min(a.X,b.X), x1=Math.Max(a.X,b.X), y0=Math.Min(a.Y,b.Y), y1=Math.Max(a.Y,b.Y);
            for(int k=0;k<groupBounds.Length;k++)
            {
                var box=groupBounds[k];
                if(x1<box.x0 || y1<box.y0 || x0>box.x1 || y0>box.y1)continue;
                int start=k*GroupSize, end=Math.Min(start+GroupSize,Spans.Count);
                for(int j=start;j<end;j++)
                {
                    var span=Spans[j];
                    if(span.Gate<0 && CityGeometry.Intersect(a,b,span.A,span.B,out _,out _) && SpanStage(span,damage)<3)
                        return true;
                }
            }
            return false;
        }
    }
}
