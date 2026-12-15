using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

internal static class CountryRegression
{
    sealed class Plain : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }
    sealed class Shore : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>y< -74+.16*x || x>131 && x<143;
        public bool IsSteep(double x,double y)=>x< -125-.45*y;
        public bool StopRoad(double x,double y)=>y< -74+.16*x || IsSteep(x,y);
    }
    public static void Run(string[] args)
    {
        int count=args.Length>1 ? int.Parse(args[1]):64;
        int checks=0,fail=0,fields=0,homes=0,lanes=0;
        double acres=0;
        void Check(bool ok,string why)
        {
            checks++;
            if(ok)return;
            if(++fail<18)Console.WriteLine(why);
        }
        for(int seed=0;seed<count;seed++)
        {
            CityGrowth Village(CountryTrade trade)
            {
                var site=new CitySite { Seed=(uint)(seed*12883+1),HalfExtent=600,
                    RuralStage=seed%3, Trade=trade, Terrain=(seed&1)==0?new Plain():new Shore() };
                double a=Math.PI*seed*.0581;
                site.AddTrunks(a,a+Math.PI-.14);
                var city=new CityGrowth(site);
                city.Grow(0,360);
                city.Grow(1,720);
                return city;
            }
            var city=Village(CountryTrade.Grain);
            var map=CityLayout.Build(city);
            Check(city.Stockade==null && city.Walls.Count==0,$"{seed} unexpected city walls");
            var crops=map.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
            var rows=map.Lots.SelectMany(l=>l.Buildings).ToArray();
            Check(crops.Length>=4,$"{seed} too few farm strips {crops.Length}");
            Check(rows.Length>=3 && rows.All(r=>r.Storeys<=2),$"{seed} no houses or wrong density {rows.Length}");
            Check(rows.Any(b=>b.Kind is CityBuildingKind.Granary or CityBuildingKind.Store),$"{seed} missing grain store");
            Check(city.Graph.Edges.Any(e=>e.Alive && e.Class==StreetClass.Lane),$"{seed} lacks lanes");
            double area=0;
            foreach(var a in crops)
            {
                var poly=a.Outline;
                Check(poly.Count==4 && CityGeometry.SignedArea(poly)>90,$"{seed} invalid cultivated area");
                Check(!CityLayout.OnRoad(city.Graph,poly.ToArray()),$"{seed} planted on road");
                Check(CityLayout.OnLand(city,CityGeometry.Centroid(poly),poly),$"{seed} planted on water");
                foreach(var b in rows)Check(!CityGeometry.ConvexOverlap(poly,b.Footprint),$"{seed} field hits a home");
                foreach(var other in crops)if(other!=a)Check(!CityGeometry.ConvexOverlap(poly,other.Outline),$"{seed} overlapping crops");
                area+=CityGeometry.SignedArea(poly);
            }
            Check(area>2000 && area>rows.Sum(r=>r.Width*r.Depth)*1.5,$"{seed} urban bias {area:F0} m2");
            var rebuild=CityLayout.Build(Village(CountryTrade.Grain));
            Check(map.Lots.SelectMany(l=>l.Outline).SequenceEqual(rebuild.Lots.SelectMany(l=>l.Outline)),$"{seed} non deterministic");
            var herd=CityLayout.Build(Village(CountryTrade.Pasture));
            Check(herd.Lots.All(l=>l.Zone!=CityZone.Field),$"{seed} pasture turned into crops");
            fields+=crops.Length;homes+=rows.Length;acres+=area;
            lanes+=city.Graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Lane);
        }
        Console.WriteLine($"Country villages={count} fields={fields} buildings={homes} lanes={lanes} total={acres/10000:F1} ha checks={checks} errors={fail}");
        if(fail!=0)throw new Exception("country layout");
    }
}
