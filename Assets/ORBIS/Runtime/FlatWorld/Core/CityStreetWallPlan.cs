using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A measured, read-only view of one surveyed outline. The generator marks gates
    // on the ring street; that street can be several metres inside the actual wall.
    // Cutting intervals on the perimeter also handles a portal crossing vertex zero.
    public sealed class CityStreetWallPlan
    {
        public readonly struct Portal
        {
            public readonly CityPoint Centre, Along, Outside;
            public readonly double Station, Width;
            public readonly int Face, Section;
            internal Portal(CityPoint p,CityPoint along,CityPoint outside,double s,int face,int section,double width)
            { Centre=p; Along=along; Outside=outside; Station=s; Face=face; Section=section; Width=width; }
        }
        public readonly struct Span
        {
            public readonly CityPoint A, B, Centre, Outside;
            public readonly int Gate, Section;
            public readonly double Length;
            internal Span(CityPoint a,CityPoint b,CityPoint outside,int gate,int section)
            {
                A=a; B=b; Centre=(a+b)*.5; Outside=outside;
                Gate=gate; Section=section; Length=CityPoint.Distance(a,b);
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
            return new CityStreetWallPlan(main[0],0,city.Graph,null,portalsOnly:true).Portals;
        }

        public static List<CityStreetWallPlan> Build(CityGrowth city)
        {
            var minor = new List<CityWall>();
            var main = MainWalls(city,minor);
            var rings = new List<CityStreetWallPlan>();
            for (int i=0;i<main.Count;i++) rings.Add(new CityStreetWallPlan(main[i],i,city.Graph,city.Site.Terrain));
            foreach (var hamlet in minor) rings.Add(new CityStreetWallPlan(hamlet,-1,city.Graph,city.Site.Terrain));
            return rings;
        }

        CityStreetWallPlan(CityWall wall,int rank,CityStreetGraph streets,ICityTerrain terrain,bool portalsOnly=false)
        {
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
            foreach (var mark in Wall.Gates)
            {
                double closest=double.MaxValue, station=0;
                var entry=mark;
                // Prefer the point where a through-road crosses the curtain. A
                // radial projection of the ring-street marker would miss oblique roads.
                foreach (int id in streets.EdgesNear(mark,mark,18))
                {
                    var e=streets.Edges[id];
                    if (e.Class==StreetClass.Rail || e.Class==StreetClass.Expressway) continue;
                    var a=streets.PA(e); var b=streets.PB(e);
                    if (CityGeometry.SegmentDistance(mark,a,b,out _)>1) continue;
                    for (int k=0;k<p.Count;k++)
                    {
                        if (!CityGeometry.Intersect(a,b,p[k],p[(k+1)%p.Count],out double t,out _)) continue;
                        var candidate=CityPoint.Lerp(a,b,t);
                        double d=CityPoint.Distance(candidate,mark);
                        if (d<18 && d<closest) { closest=d; entry=candidate; }
                    }
                }
                closest=double.MaxValue;
                for (int k=0;k<p.Count;k++)
                {
                    double d=CityGeometry.SegmentDistance(entry,p[k],p[(k+1)%p.Count],out double t);
                    if (d>=closest) continue;
                    closest=d;
                    station=vertex[k]+t*(vertex[k+1]-vertex[k]);
                }
                // Leave room for both flanking towers and an actual section of
                // wall. Several road segments can mark the very same land gate.
                if (GateAt(station,Timber?10:24)>=0) continue;
                var left=At(station-HalfGate); var right=At(station+HalfGate);
                var u=(right-left).Normalized;
                if (u.Length<.9) continue;
                var centre=(left+right)*.5;
                int section=SectionAt(centre);
                Portals.Add(new Portal(centre,u,u.Perp*winding,station,section/5,section,(right-left).Length));
            }
            if(portalsOnly)return;
            // Split at the corners and the exact threshold of every opening. No
            // segment straddles a door leaf, irrespective of the zoom level.
            var cuts=new List<double>(vertex);
            foreach (var g in Portals)
            {
                cuts.Add(Wrap(g.Station-HalfGate));
                cuts.Add(Wrap(g.Station+HalfGate));
            }
            cuts.Sort();
            for (int k=1;k<cuts.Count;k++)
            {
                double begin=cuts[k-1], size=cuts[k]-begin;
                if (size<1e-6) continue;
                int n=(int)Math.Ceiling(size/(Timber?6:12));
                for (int j=0;j<n;j++)
                {
                    var a=At(begin+size*j/n); var b=At(begin+size*(j+1)/n);
                    if ((b-a).Length<1e-6) continue;
                    var outward=(b-a).Normalized.Perp*winding;
                    Spans.Add(new Span(a,b,outward,GateAt(begin+size*(j+.5)/n,HalfGate),SectionAt((a+b)*.5)));
                }
            }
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
        int GateAt(double s,double radius)
        {
            for (int i=0;i<Portals.Count;i++)
            {
                double d=Math.Abs(Portals[i].Station-s);
                if (Math.Min(d,Length-d)<radius) return i;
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
