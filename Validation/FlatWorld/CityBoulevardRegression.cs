using System;
using System.Linq;
using Orbis.Flat;

internal static class CityBoulevardRegression
{
    sealed class Peninsula : ICityCoastalGround
    {
        readonly double phase;
        public Peninsula(double theta){phase=theta;}
        public bool IsWater(double x,double y)
        {
            double a=y-29*Math.Sin(x/44+phase);
            double width=99+41*Math.Cos(x/53+phase)-.12*x;
            return Math.Abs(a)>width || x>382 ||
                Math.Abs(a+.05*x)<12+4*Math.Cos(x/30) && x>76+18*Math.Sin(y/60);
        }
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || IsWater(x,y);
        public bool IsSea(double x,double y)=>IsWater(x,y);
        public bool IsSteep(double x,double y)=>x< -305 || (x<-114 && y>67+.12*x);
    }

    sealed class Coast : ICityCoastalGround,ICityRoadSurvey
    {
        public ICityGroundLimits StreetGround=>this;
        readonly double phase;
        readonly int shape;
        public Coast(double theta,int form){phase=theta;shape=form;}
        public bool IsWater(double x,double y){
            double a=y-48*Math.Sin(x/96+phase);
            if(shape==0)return Math.Abs(a)>205+96*Math.Cos(x/121+phase)-.08*x || x>740 ||
                 (Math.Abs(a+.06*x)<28+6*Math.Cos(x/80) && x>145+18*Math.Sin(y/60));
            if(shape==1)return x>300+112*Math.Sin(y/112+phase)+59*Math.Cos(y/71+phase) ||
                 Math.Abs(a-220)<26+12*Math.Cos(x/74) && x> -260+28*Math.Sin(y/60);
            return x*x+1.45*a*a>355*355+70500*Math.Sin(phase+Math.Atan2(y,x)*4) ||
                (Math.Abs(a+.13*x)<12 && x>160+81*Math.Sin(y/130));
        }
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || IsWater(x,y);
        public bool IsSea(double x,double y)=>IsWater(x,y);
        public bool IsSteep(double x,double y)=>x< -732 || (x<-375 && y>322+.12*x);
    }

    // --city-coast-fragments [count]. Evaluate the final, published plan,
    // including the addresses. A rail crossing isn't a public road junction.
    public static void SurveyCoasts(string[] args)
    {
        CheckClippedBypass();
        CheckUnservedFragments();
        int count=args.Length>1?int.Parse(args[1]):160;
        if(count<=0)throw new ArgumentOutOfRangeException(nameof(count));
        int streets=0,addresses=0,bridges=0,express=0,secondary=0,blind=0,empty=0;
        for(int i=0;i<count;i++)
        {
            int shape=i%4,seed=i/4;
            double phase=seed*.47;
            var site=new CitySite{Terrain=shape==3?new Peninsula(phase):new Coast(phase,shape),
                Seed=(ulong)(27+seed*4243),Form=(CityForm)(seed%3),HalfExtent=1200};
            site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
            var city=new CityGrowth(site);
            city.Grow(0,600);city.Grow(1,1800);city.Grow(2,6400);
            city.Grow(3,9800);city.Grow(4,19600);city.Grow(5,27700);
            var g=city.Graph;
            var layout=CityLayout.Build(city);
            var houses=layout.Lots.SelectMany(l=>l.Buildings).Concat(layout.Facilities).ToArray();
            layout.FinishApproaches(city);
            var nodes=Enumerable.Range(0,g.Nodes.Count).ToArray();
            var degree=new int[nodes.Length];
            int Root(int id)
            {
                while(id!=nodes[id])id=nodes[id]=nodes[nodes[id]];
                return id;
            }
            var roads=g.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToList();
            foreach(var e in roads){nodes[Root(e.A)]=Root(e.B);degree[e.A]++;degree[e.B]++;}
            var parts=roads.GroupBy(e=>Root(e.A)).OrderByDescending(z=>z.Sum(e=>(g.PB(e)-g.PA(e)).Length)).ToArray();
            streets+=roads.Count;
            addresses+=houses.Length;
            bridges+=layout.Bridges.Count;
            if(parts.Length==0 || houses.Length==0 || layout.Bridges.Any(d=>!g.Edges[d.Edge].Alive))
                throw new Exception($"empty city or bridge without its road at coast {i}");
            foreach(var group in parts.Skip(1))
            {
                secondary++;
                bool served=group.Any(e=>houses.Any(b=>CityGeometry.SegmentDistance(b.Centre,g.PA(e),g.PB(e),out _)<
                    Math.Max(b.Depth,b.Width)*.55+g.PavedHalfWidth(e.Class)+11));
                if(served)continue;
                empty++;
                Console.WriteLine($"No frontage at coast {i}, roads {string.Join(",",group.Select(e=>e.Id))}");
            }
            foreach(var e in roads)
            {
                if(e.Era!=5 || e.Class!=StreetClass.Expressway)continue;
                express++;
                if(degree[e.A]==1 || degree[e.B]==1)blind++;
            }
        }
        Console.WriteLine($"Coastal districts towns={count} roads={streets} buildings={addresses} bridges={bridges} "+
            $"additional districts={secondary} without addresses={empty} beltways={express} blind={blind}");
        if(empty!=0 || blind!=0 || count>=160 && (express==0 || bridges==0 || secondary==0))
            throw new Exception("detached streets without addresses or blind new expressways");
    }

    sealed class HiddenBrook : ICityCoastalGround
    {
        public bool IsWater(double x,double y)=>y>68 && Math.Abs(x-y+50)<2;
        public bool StopRoad(double x,double y)=>false;
        public bool IsSea(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }

    // A clipped outer ring once painted a 35 m motorway in a residential
    // block. A crossing rail or a vertex in a bend is not a second exit.
    static void CheckClippedBypass()
    {
        var g=new CityStreetGraph();
        g.Generation=7;
        void Road(double x,double y,double a,double b,StreetClass cls,byte era=5)=>
            g.Insert(new CityPoint(x,y),new CityPoint(a,b),cls,era);
        Road(-100,0,100,0,StreetClass.Arterial,2);
        Road(-100,100,100,100,StreetClass.Street,3);
        Road(10,0,10,100,StreetClass.Expressway);
        Road(10,100,18,132,StreetClass.Expressway);
        Road(18,132,43,146,StreetClass.Expressway);
        Road(-50,0,-50,35.5,StreetClass.Expressway);
        Road(-74,0,-74,-60,StreetClass.Expressway,0);
        Road(-80,26,-30,26,StreetClass.Rail,4);
        Road(30,-45,100,-45,StreetClass.Expressway);
        Road(170,-60,210,-60,StreetClass.Expressway);
        Road(210,-60,193,-20,StreetClass.Expressway);
        Road(193,-20,170,-60,StreetClass.Expressway);
        g.TidyDeadEnds(5);
        var roads=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Expressway).ToList();
        if(roads.Count!=2 || roads.Count(e=>e.Era==0)!=1 ||
           !roads.Any(e=>(g.PB(e)-g.PA(e)).Length==100) ||
           Math.Abs(g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Rail).Sum(e=>(g.PB(e)-g.PA(e)).Length)-50)>.01)
            throw new Exception($"clipped motorway left {roads.Count} pieces instead of one through link and an older trunk");
        var bytes=g.Encode();
        g.TidyDeadEnds(5);
        if(!g.Encode().SequenceEqual(bytes) || !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
            throw new Exception("repeated junction survey or graph reload moved a driveway");
    }

    // A bend can have two, three or more edges even though neither end
    // goes anywhere. A rail crossing splits it again without adding access.
    static void CheckUnservedFragments()
    {
        var city=new CityGrowth(new CitySite{Terrain=new HiddenBrook(),HalfExtent=850,Seed=137}){Era=5};
        var g=city.Graph;
        g.PlanEra=5;g.Generation=6;
        void Road(double x,double y,double a,double b,StreetClass kind,byte era=4)=>
            g.Insert(new CityPoint(x,y),new CityPoint(a,b),kind,era);
        Road(-110,0,110,0,StreetClass.Arterial,2);
        Road(0,0,0,-40,StreetClass.Street);
        // The west detached group folds round a bay, the east one is a
        // small grid junction. Neither touches a street, gate or building.
        Road(-215,-90,-215,-114,StreetClass.Lane,1);
        Road(-215,-114,-203,-126,StreetClass.Lane,1);
        Road(-203,-126,-184,-126,StreetClass.Lane,1);
        Road(-195,-150,-195,-90,StreetClass.Rail);
        Road(130,-90,199,-90,StreetClass.Arterial);
        Road(166,-90,166,-133,StreetClass.Street);
        // Do not sacrifice a bridge, a farm entry, an
        // inhabited lane or a historical alignment for being short.
        Road(-250,-218,-190,-218,StreetClass.Street);
        Road(-190,-218,-157,-242,StreetClass.Lane,1);
        Road(105,-243,161,-243,StreetClass.Street);
        Road(-82,-311,-35,-311,StreetClass.Lane,2);
        Road(168,-310,203,-311,StreetClass.Street);
        g.Edges[g.Edges.Count-1].Bridge=true;
        var l=new CityLayout();
        var home=new CityLot{Zone=CityZone.Old};
        home.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=new CityPoint(-228,-230),
            Width=8,Depth=10,Footprint=CityGeometry.Quad(new CityPoint(-228,-230),new CityPoint(1,0),4,5)});
        l.Lots.Add(home);
        l.Lots.Add(new CityLot{Zone=CityZone.Field,
            Outline=CityGeometry.Quad(new CityPoint(127,-264),new CityPoint(1,0),18,11).ToList()});
        Road(-100,-416,-50,-416,StreetClass.Street);
        city.Station=new CityPoint(-75,-435);
        var keep=g.Edges.Where(e=>e.Alive && (e.Class==StreetClass.Rail ||
            g.PA(e).Y> -60 || g.PA(e).Y< -160)).ToArray();
        int ghosts=g.Edges.Count(e=>e.Alive)-keep.Length;
        if(ghosts<6 || keep.Length<8)throw new Exception("invalid clipped street fixture");
        l.FinishApproaches(city);
        if(keep.Any(e=>!e.Alive) || g.Edges.Count(e=>e.Alive)!=keep.Length)
            throw new Exception($"unserved coastal roads {g.Edges.Count(e=>e.Alive)-keep.Length}/{ghosts} remain or access was lost");
        var bytes=g.Encode();
        if(l.FinishApproaches(city)!=0 || !g.Encode().SequenceEqual(bytes) ||
           !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
            throw new Exception("repeated frontage pass changed the retained road sheet");
    }

    public static void Run(string[] args)
    {
        CheckClippedBypass();
        CheckUnservedFragments();
        int count=args.Length>1?int.Parse(args[1]):12;
        // A concave channel can cut a rectangle even though every corner
        // passes the inside test and the annex more than doubles its area.
        CityPoint[] Square(double r)=>new[]{new CityPoint(-r,-r),new CityPoint(r,-r),new CityPoint(r,r),new CityPoint(-r,r)};
        var first=Square(100);
        var brook=new HiddenBrook();
        var bank=CityGrowth.DryCircuit(first.ToList(),default,brook);
        if(CityGeometry.SignedArea(bank)<34000 || !CityGeometry.Contains(bank,default))
            throw new Exception("a narrow brook deleted the old town");
        for(int i=0;i<bank.Count;i++)
        {
            var a=bank[i];var b=bank[(i+1)%bank.Count];
            int n=(int)Math.Ceiling((b-a).Length*2);
            for(int j=0;j<=n;j++)
            {
                var q=CityPoint.Lerp(a,b,(double)j/n);
                if(brook.IsWater(q.X,q.Y))throw new Exception("a wall circuit entered a tributary");
            }
        }
        if(!ReferenceEquals(bank,CityGrowth.DryCircuit(bank,default,brook)))
            throw new Exception("an already dry quay drifted on re-survey");
        var notch=new[]{new CityPoint(-250,-250),new CityPoint(250,-250),new CityPoint(250,250),
            new CityPoint(68,250),new CityPoint(68,76),new CityPoint(50,76),new CityPoint(50,250),new CityPoint(-250,250)};
        if(!CityGrowth.SeparateRings(first,Square(140),22) || CityGrowth.SeparateRings(first,Square(117),22) ||
           CityGrowth.SeparateRings(first,notch,22) || CityGrowth.SeparateRings(Square(180),first,22) ||
           CityGrowth.SeparateRings(first,Square(140).Select(p=>p+new CityPoint(0,39)).ToArray(),22))
            throw new Exception("overlapping ring streets claimed the same bank");
        var inlet=new[]{new CityPoint(-48,-45),new CityPoint(48,-45),new CityPoint(48,45),
            new CityPoint(15,45),new CityPoint(15,-21),new CityPoint(-15,-21),new CityPoint(-15,45),new CityPoint(-48,45)};
        var quays=CityGrowth.BypassedQuays(inlet,new[]{(new CityPoint(-15,34),new CityPoint(15,34))});
        if(quays==null || !quays(new CityPoint(0,-21)) || quays(new CityPoint(-48,0)) || quays(new CityPoint(-15,42)) ||
            CityGrowth.BypassedQuays(inlet,Array.Empty<(CityPoint,CityPoint)>())!=null)
            throw new Exception("bridge bypass incorrectly promoted the warehouse quays");
        int vertices=0,old=0,pinched=0,loops=0,wet=0,sharp=0,shortEnds=0,roads=0;
        double peak=0,area=0;
        for(int i=0;i<count;i++)
        {
            var terrain=new Peninsula(i*.47);
            var site=new CitySite{Terrain=terrain,Seed=(ulong)(27+i*4243),Form=(CityForm)(i%3),HalfExtent=1200};
            site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
            var city=new CityGrowth(site);
            city.Grow(0,600);city.Grow(1,1800);city.Grow(2,6400);city.Grow(3,9800);
            var graph=city.Graph;
            var original=graph.Edges.Where(e=>e.Alive && e.Class==StreetClass.Street)
                .Select(e=>(a:graph.PA(e),b:graph.PB(e))).ToArray();
            city.Grow(4,19600);
            foreach(var (a,b) in original)
            {
                var p=(a+b)*.5;
                if(!graph.EdgesNear(p,p,.2).Any(id=>CityGeometry.SegmentDistance(p,graph.PA(graph.Edges[id]),
                    graph.PB(graph.Edges[id]),out _)<=.08))throw new Exception($"realignment moved existing street {i} {p}");
                old++;
            }
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || e.Class!=StreetClass.Arterial || e.Bridge)continue;
                roads++;
                if((graph.Degree(e.A)==1 || graph.Degree(e.B)==1) && (graph.PA(e)-graph.PB(e)).Length<graph.PavedHalfWidth(e.Class)*1.5)
                    shortEnds++;
            }
            foreach(var wall in city.Walls)
            {
                var path=wall.RingStreet;
                if(path==null || path.Count<3)continue;
                loops++;
                double half=graph.PavedHalfWidth(StreetClass.Arterial);
                area+=Math.Abs(CityGeometry.SignedArea(path));
                if(!CityGeometry.Contains(path,site.Centre))throw new Exception("empty district");
                for(int k=0;k<path.Count;k++)
                {
                    var a=path[(k+path.Count-1)%path.Count];var b=path[k];var c=path[(k+1)%path.Count];
                    var u=b-a;var v=c-b;
                    if(u.Length<.12 || v.Length<.12)throw new Exception("collapsed bend");
                    double rad=CityGeometry.AngleBetween(u,v,true), degrees=rad*180/Math.PI;
                    double radius=(u.Length+v.Length)/(4*Math.Max(1e-6,Math.Sin(.5*rad)));
                    if(degrees>25 && radius<1.35*half)pinched++;
                    if(degrees>32)sharp++;
                    peak=Math.Max(peak,degrees);
                    vertices++;
                    for(double d=0;d<v.Length;d+=1)
                    {
                        var q=b+v.Normalized*d;
                        if(terrain.StopRoad(q.X,q.Y))wet++;
                    }
                }
            }
        }
        Console.WriteLine($"Coastal avenues towns={count} rings={loops} vertices={vertices} turns>32={sharp} pinch={pinched} peak={peak:F2} wet={wet} shortTips={shortEnds}/{roads} area={area/count:F0} retained={old}");
        if(loops<count || vertices==0 || roads<count*5 || area<count*40000 || wet>0 ||
            sharp>.06*vertices || pinched>.018*vertices || peak>105 || shortEnds>.05*roads)
            throw new Exception("bank boulevard has sharp returns, collapsed kerbs or inadequate dry land");
    }
}
