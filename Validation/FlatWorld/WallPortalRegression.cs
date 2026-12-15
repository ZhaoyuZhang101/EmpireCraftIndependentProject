using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Orbis.Flat;

// --wall-portals [number of generated towns]. The oracle uses the original
// street graph, not the list of openings reported by the renderer.
internal static class WallPortalRegression
{
    static int checks, failures, cities, walls, crossings, bridges, gates, splitNodes, shoulders;
    static long elapsed;

    static void Check(bool ok, string why)
    {
        checks++;
        if (ok) return;
        failures++;
        if (failures<=20) Console.WriteLine("FAIL "+why);
    }

    sealed class Channel : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>x>51 && x<68;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    static CityWall Ring(CityGrowth city, double x, double width, byte era, bool reversed=false)
    {
        var outline=CityGeometry.Quad(new CityPoint(x,0),new CityPoint(1,0),width,42).ToList();
        if(reversed)outline.Reverse();
        var wall=new CityWall{Outline=outline,Era=era};
        city.Walls.Add(wall);
        return wall;
    }

    static void Twins(int era)
    {
        var city=new CityGrowth(new CitySite { HalfExtent=330, Terrain=new Channel() }){Era=era};
        var g=city.Graph;
        g.PlanEra=era;
        byte age=(byte)(era==1?0:era);
        var near=Ring(city,0,43,age);
        var far=Ring(city,119,43,age,true);
        if(era>=2)Ring(city,0,23,age,true);
        var left=new CityPoint(0,0);
        var right=new CityPoint(119,0);
        g.Insert(left,right,StreetClass.Trunk,age);
        near.Gates.Add(new CityPoint(37,0));
        if(era==3)
        {
            // A bridge split exactly at a junction on the opposite wall.
            g.Split(g.Edges.Single(e=>e.Alive).Id,new CityPoint(76,0));
            g.Insert(new CityPoint(76,0),new CityPoint(88,15),StreetClass.Lane,age);
        }
        Check(CityBridgeSurvey.Build(g,era).Count==1,"missing test bridge");
        var before=g.Encode();
        var rings=CityStreetWallPlan.Build(city);
        Check(rings.Count==city.Walls.Count,"wrong number of active bridge rings");
        foreach(var ring in rings)
        {
            string id=$"twin E{era} rank={ring.Rank}";
            Check(ring.Portals.Count==1,id+" expected one measured gate");
            double half=g.PavedHalfWidth(StreetClass.Trunk);
            foreach(double y in new[]{-.99*half,0,.99*half})
            {
                var shift=new CityPoint(0,y);
                Check(!ring.Blocks(left+shift,right+shift,0,null),id+" open crossing blocked at y="+y);
                Check(ring.Blocks(left+shift,right+shift,15,null),id+" closed crossing leaked at y="+y);
            }
        }
        Check(before.SequenceEqual(g.Encode()) && near.Gates.Count==1 && far.Gates.Count==0,
            "survey modified saved graph or author marks");
        Check(rings[0].Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),"outer survey differs");
    }

    static void Edges()
    {
        var city=new CityGrowth(new CitySite{HalfExtent=330,Terrain=new Terrain(0)}){Era=2};
        var g=city.Graph;
        g.PlanEra=2;
        var wall=Ring(city,0,50,2);
        wall.Gates.Add(new CityPoint(46,0));
        wall.Gates.Add(new CityPoint(45,13));
        foreach(int y in new[]{0,13})
            g.Insert(new CityPoint(0,y),new CityPoint(99,y),StreetClass.Street,2);
        g.Insert(new CityPoint(-100,30),new CityPoint(-10,-30),StreetClass.Arterial,2);
        g.Insert(new CityPoint(0,0),new CityPoint(0,100),StreetClass.Rail,2);
        g.Insert(new CityPoint(0,0),new CityPoint(0,-100),StreetClass.Expressway,2);
        g.Insert(new CityPoint(16,0),new CityPoint(16,-100),StreetClass.Street,2);
        g.Kill(e=>e.Alive && g.PA(e).X==16 && g.PB(e).X==16);
        var ring=CityStreetWallPlan.Build(city).Single();
        Check(ring.Portals.Count==3,"separate nearby roads, exclude rail/expressway/dead edges");
        foreach(int y in new[]{0,13})
            Check(!ring.Blocks(new CityPoint(0,y),new CityPoint(99,y),0,null),"neighbouring portal suppressed");
        var a=new CityPoint(-100,30);
        var b=new CityPoint(-10,-30);
        foreach(int k in new[]{-1,0,1})
        {
            var offset=(b-a).Normalized.Perp*(g.PavedHalfWidth(StreetClass.Arterial)*k*.99);
            Check(!ring.Blocks(a+offset,b+offset,0,null),"oblique portal clips paving");
        }
        Check(ring.Blocks(default,new CityPoint(0,100),0,null),"rail cut a gate");
        Check(ring.Blocks(default,new CityPoint(0,-100),0,null),"expressway cut a gate");
        Check(ring.Blocks(new CityPoint(16,0),new CityPoint(16,-100),0,null),"dead edge cut a gate");
    }

    static void Seam()
    {
        var city=new CityGrowth(new CitySite{HalfExtent=330,Terrain=new Terrain(0)}){Era=2};
        var g=city.Graph;
        g.PlanEra=2;
        var wall=Ring(city,0,42,2);
        var a=new CityPoint(-74,-74);
        var b=new CityPoint(0,0);
        g.Insert(a,b,StreetClass.Street,2);
        g.Split(g.Edges.Single().Id,wall.Outline[0]);
        g.Insert(new CityPoint(-42,2),new CityPoint(-42,21),StreetClass.Street,2);
        var ring=CityStreetWallPlan.Build(city).Single();
        Check(ring.Portals.Count==1,"vertex zero deduplication or parallel wall road");
        Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),"wrapped gate mismatch");
        Check(Math.Abs(ring.Spans.Sum(s=>s.Length)-ring.Length)<.0001,"wrapped intervals lost length");
    }

    // A narrow lane branches off the main road just inside a corner.
    // Fitting the throat only to the trunk clips the far side of the lane.
    static void ForkByStockade()
    {
        var city=new CityGrowth(new CitySite { HalfExtent=330, Terrain=new Terrain(0) }){Era=1};
        city.Walls.Add(new CityWall {Era=0,Outline=new List<CityPoint>{
            new CityPoint(-50.25,85.88),new CityPoint(-84.75,52.13),new CityPoint(-110,3.47),
            new CityPoint(85,-78),new CityPoint(81,75)}});
        var g=city.Graph;
        g.PlanEra=1;
        var fork=new CityPoint(-83.6,50.93);
        g.Insert(new CityPoint(-62.39,38),fork,StreetClass.Trunk,0);
        g.Insert(fork,new CityPoint(-108.37,66.01),StreetClass.Trunk,0);
        g.Insert(fork,new CityPoint(-59.91,86.65),StreetClass.Lane,1);
        var ring=CityStreetWallPlan.Build(city).Single();
        var gate=ring.Portals.Single();
        foreach(var edge in g.Edges)
        {
            var a=g.PA(edge); var b=g.PB(edge);
            if(CityGeometry.Contains(ring.Wall.Outline,a)==CityGeometry.Contains(ring.Wall.Outline,b))continue;
            var axis=(b-a).Normalized;
            double d=CityPoint.Dot(axis,gate.Outside);
            double travel=CityPoint.Dot(gate.Centre-a,gate.Outside)/d;
            var p=a+axis*travel;
            double remaining=gate.Width*.5-Math.Abs(CityPoint.Dot(p-gate.Centre,gate.Along));
            double clear=remaining*Math.Abs(d)-.94*Math.Abs(CityPoint.Dot(axis,gate.Along));
            Check(clear>=g.PavedHalfWidth(edge.Class),"Shared gate clips the "+edge.Class+" approach");
            Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),
                "Shared timber gate failed to open or close over "+edge.Class);
        }
    }

    static void Corners()
    {
        foreach(bool timber in new[]{false,true})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{HalfExtent=330,Terrain=new Terrain(0)}){Era=timber?1:2};
            var wall=Ring(city,0,56,(byte)(timber?0:2),reverse);
            city.Graph.PlanEra=city.Era;
            city.Graph.Insert(default,new CityPoint(115,0),StreetClass.Trunk,1);
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            Check(CityPoint.Distance(gate.Centre,new CityPoint(56,0))<.001,"fairing moved a door");
            double outside=timber?1.30:2.30;
            foreach(var corner in wall.Outline)
                Check(ring.Spans.Min(s=>CityGeometry.SegmentDistance(corner,s.A,s.B,out _))>(timber?.52:1.05),
                    "uncut sharp corner at "+corner);
            for(int i=0;i<ring.Spans.Count;i++)
            {
                var a=ring.Spans[i];var b=ring.Spans[(i+1)%ring.Spans.Count];
                if(a.Gate>=0 || b.Gate>=0)continue;
                Check(CityPoint.Dot(a.Outside,b.Outside)>.88,"hard turn at "+a.B);
                foreach(double z in new[]{-outside,0,outside})
                {
                    var u=(a.Trace(1,z)-a.Trace(.999,z)).Normalized;
                    var v=(b.Trace(.001,z)-b.Trace(0,z)).Normalized;
                    Check(CityPoint.Dot(u,v)>.985,"crease on parapet at "+a.B);
                    double step=timber?.5:2;
                    double length=a.Course(z,step,out var offset,out var pitch);
                    b.Course(z,step,out var next,out var following);
                    Check(length>0 && Math.Abs(offset+length-next)<1e-6 &&
                        Math.Abs(pitch-following)<1e-6 && Math.Abs(pitch-step)<.03,"merlon pitch reset at "+a.B);
                }
            }
        }
    }

    sealed class Terrain : ICityGroundLimits
    {
        readonly int style;
        readonly double offset;
        public Terrain(int seed){style=seed%4;offset=seed%17-8;}
        public bool IsWater(double x,double y) => style switch
        {
            0=>false,
            1=>Math.Abs(y+55+offset+Math.Sin(x/26)*9)<4.2,
            2=>Math.Abs(y-.45*x)>79+Math.Sin(x/53)*12 || x>166,
            _=>Math.Abs(x-89+offset+Math.Sin(y/38)*7)<9 || y<-170
        };
        public bool IsSteep(double x,double y)=>style!=0 && (x<-227 || y>199+.35*x);
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || style==2 && IsWater(x,y);
    }

    sealed class Headland : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>x*x/(112*112)+(y+.32*x)*(y+.32*x)/(85*85)>1;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    static void Shoreline()
    {
        var site=new CitySite {Terrain=new Headland(),Seed=777,Form=CityForm.Organic,HalfExtent=810,FoundingScale=2.5};
        site.AddTrunks(.3,1.8,3.55,4.7);
        var city=new CityGrowth(site);
        city.Grow(0,550);
        city.Grow(1,1000);
        city.Grow(2,6000);
        var wall=city.Walls.First(w=>w.Era==2 && !w.Demolished);
        var p=wall.Outline;
        foreach(var at in wall.RingStreet)
        {
            double gap=double.MaxValue;
            for(int i=0;i<p.Count;i++)gap=Math.Min(gap,CityGeometry.SegmentDistance(at,p[i],p[(i+1)%p.Count],out _));
            Check(gap>city.Graph.PavedHalfWidth(StreetClass.Street)+1.9,"wall occupies coastal ring street at "+at);
        }
        for(int i=0;i<p.Count;i++)
        {
            var a=p[i];var b=p[(i+1)%p.Count];
            int steps=Math.Max(1,(int)Math.Ceiling((b-a).Length));
            for(int j=0;j<steps;j++)
            {
                var q=CityPoint.Lerp(a,b,(double)j/steps);
                Check(!site.Terrain.IsWater(q.X,q.Y),"coast wall over water at "+q);
            }
        }
    }

    static void Sample(int seed)
    {
        int era=(seed/4)%4;
        var site=new CitySite{ Form=(CityForm)(seed%3), Seed=(ulong)seed, HalfExtent=620,
            Terrain=new Terrain(seed), IsCapital=seed%6==2, FoundingScale=seed%6==2?1.8:1 };
        double theta=seed*.73;
        site.AddTrunks(theta,theta+1.38,theta+2.87,theta+4.38);
        var city=new CityGrowth(site);
        city.Grow(0,600);
        if(era>=1)city.Grow(1,1500);
        if(era>=2)city.Grow(2,3214+seed%9*320);
        if(era>=3)city.Grow(3,16400);
        var g=city.Graph;
        var time=Stopwatch.GetTimestamp();
        var rings=CityStreetWallPlan.Build(city);
        elapsed+=Stopwatch.GetTimestamp()-time;
        cities++;
        foreach(var ring in rings)
        {
            walls++;
            var id=$"seed={seed} E{era} rank={ring.Rank}";
            gates+=ring.Portals.Count;
            if(ring.Rank==0)
                Check(ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),id+" far/near discrepancy");
            Check(Math.Abs(ring.Spans.Sum(s=>s.Length)-ring.Length)<.0001,id+" perimeter");
            bool forward=true;
            for(int j=0;j<ring.Spans.Count;j++)
            {
                var span=ring.Spans[j];
                if(span.Gate>=0)continue;
                double z=ring.Timber?1.3:2.3;
                double a=span.Course(-z,2,out _,out var inner);
                double b=span.Course(z,2,out _,out var outer);
                if(!(a>0 && b>0 && inner>0 && outer>0 &&
                    CityPoint.Dot(span.StartOffset,span.Outside)>0 && CityPoint.Dot(span.EndOffset,span.Outside)>0))
                {forward=false;break;}
            }
            Check(forward,id+" inside of bend folded back");
            foreach(var gate in ring.Portals)
            {
                var start=gate.Centre-gate.Outside*.18;
                var end=gate.Centre+gate.Outside*.18;
                Check(gate.Width>1 && !ring.Blocks(start,end,0,null) && ring.Blocks(start,end,1<<gate.Face,null),
                    id+" invalid door "+gate.Centre);
                var half=gate.Along*(gate.Width*.5);
                foreach(int k in g.EdgesNear(gate.Centre-half,gate.Centre+half,.05))
                {
                    var e=g.Edges[k];
                    if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(!CityGeometry.Intersect(gate.Centre-half,gate.Centre+half,a,b,out _,out _))continue;
                    Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,1<<gate.Face,null),
                        id+" sidestreet obstructed by a jamb or missed a closed door at edge="+k);
                }
            }
            var outline=ring.Wall.Outline;
            for(int i=0;i<outline.Count;i++)
            {
                var p=outline[i];var q=outline[(i+1)%outline.Count];
                foreach(int k in g.EdgesNear(p,q,.05))
                {
                    var e=g.Edges[k];
                    if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(!CityGeometry.Intersect(a,b,p,q,out var t,out _))continue;
                    var at=CityPoint.Lerp(a,b,t);
                    var u=(b-a).Normalized;
                    // An independent side test excludes streets which merely
                    // meet the wall from the inside or follow its tangent.
                    if(CityGeometry.Contains(outline,at-u*.12)==CityGeometry.Contains(outline,at+u*.12))continue;
                    double length=CityPoint.Distance(a,b);
                    if(Math.Min(t,1-t)*length<.13)
                    {
                        int node=t<.5?e.A:e.B;
                        bool inner=false,outer=false;
                        foreach(int j in g.Nodes[node].Edges)
                        {
                            var other=g.Edges[j];
                            if(!other.Alive || other.Class>=StreetClass.Expressway)continue;
                            var next=g.P(other.A==node?other.B:other.A);
                            var s=at+(next-at).Normalized*.12;
                            if(CityGeometry.SegmentDistance(s,p,q,out _)<.001) continue;
                            if(CityGeometry.Contains(outline,s))inner=true;
                            else outer=true;
                        }
                        if(!(inner && outer))continue;
                        splitNodes++;
                    }
                    else
                    {
                        // The road turns at the next junction. Test only its
                        // actual paved reach through both sides of the portal.
                        var from=at-u*Math.Min(5,t*length);
                        var to=at+u*Math.Min(5,(1-t)*length);
                        var verge=u.Perp*(g.PavedHalfWidth(e.Class)*.95);
                        bool clear=!ring.Blocks(from+verge,to+verge,0,null) &&
                            !ring.Blocks(from-verge,to-verge,0,null);
                        Check(clear,$"{id} jamb clips paving {e.Class} edge={e.Id} at={at}");
                        shoulders++;
                    }
                    crossings++;
                    if(e.Bridge)bridges++;
                    Check(!ring.Blocks(a,b,0,null),$"{id} blocked {e.Class} edge={e.Id} at={at} bridge={e.Bridge}");
                }
            }
        }
    }

    public static int Run(string[] args)
    {
        checks=failures=cities=walls=crossings=bridges=gates=splitNodes=shoulders=0;
        elapsed=0;
        for(int e=1;e<=3;e++)Twins(e);
        Edges();
        Seam();
        ForkByStockade();
        Corners();
        Shoreline();
        int count=args.Length>1 && int.TryParse(args[1],out int n)?Math.Max(0,n):128;
        for(int i=1;i<=count;i++) Sample(i);
        Console.WriteLine($"Wall portals towns={cities} walls={walls} gates={gates} crossings={crossings} " +
            $"bridge={bridges} junctions={splitNodes} shoulders={shoulders} checks={checks} failures={failures} " +
            $"survey={1000.0*elapsed/Stopwatch.Frequency/Math.Max(1,cities):F3} ms/town");
        return failures==0?0:1;
    }
}
