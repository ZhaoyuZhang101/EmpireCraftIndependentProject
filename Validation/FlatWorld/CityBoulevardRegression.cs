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

    sealed class HiddenBrook : ICityCoastalGround
    {
        public bool IsWater(double x,double y)=>y>68 && Math.Abs(x-y+50)<2;
        public bool StopRoad(double x,double y)=>false;
        public bool IsSea(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }

    public static void Run(string[] args)
    {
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
