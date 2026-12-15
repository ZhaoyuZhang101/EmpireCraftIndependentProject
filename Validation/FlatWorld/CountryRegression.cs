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
    public static void Enclosures(string[] args)
    {
        int count=args.Length>1?int.Parse(args[1]):48;
        int walls=0,lots=0,baseCuts=0,yards=0,houses=0,farms=0,fieldErrors=0;
        for(int seed=0;seed<count;seed++)
        {
            var site=new CitySite { Seed=(uint)(seed*887+11),HalfExtent=850,
                Terrain=(seed&1)==0?new Plain():new Shore(), Form=(CityForm)(seed%3) };
            double a=seed*.042;
            site.AddTrunks(a,a+1.63,a+3.19,a+4.4);
            var city=new CityGrowth(site);
            city.Grow(0,600);
            for(int era=0;era<=2;era++)
            {
                if(era>0)city.Grow(era,era==1?7200:16000);
                if(!city.Walls.Any(w=>!w.Demolished))continue;
                var map=CityLayout.Build(city);
                walls+=city.Walls.Count(w=>!w.Demolished);
                foreach(var poly in map.Ground)if(CityLayout.OnWall(city,poly))baseCuts++;
                foreach(var l in map.Lots)
                {
                    lots++;
                    houses+=l.Buildings.Count;
                    if(l.Buildings.Count>0 && CityLayout.OnWall(city,l.Outline))yards++;
                    if(l.Zone!=CityZone.Field)continue;
                    farms++;
                    if(CityLayout.OnWall(city,l.Outline)||CityLayout.OnRoad(city.Graph,l.Outline.ToArray())||
                        !CityLayout.OnLand(city,CityGeometry.Centroid(l.Outline),l.Outline)||
                        map.Lots.Any(o=>o.Buildings.Any(q=>CityGeometry.ConvexOverlap(q.Footprint,l.Outline))))fieldErrors++;
                }
            }
        }
        Console.WriteLine($"Enclosures settlements={count} standing={walls} lots={lots} buildings={houses} farms={farms} yardsCut={yards} groundCut={baseCuts} badFields={fieldErrors}");
        if(yards!=0 || baseCuts!=0 || fieldErrors!=0 || houses<count*12 || walls<count || farms==0)throw new Exception("enclosure easements");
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
            if(seed<24)
            {
                // Reopen the survey with an oblique road and a second town's
                // curtain across a previously occupied field. No camera needed.
                var home=map.Lots.First(l=>l.Zone==CityZone.Field).Outline;
                var middle=(home[0]+home[2])*.5;
                var offset=CityPoint.FromAngle(.41*seed,64);
                city.Site.ReserveRightOfWay(middle-offset,middle+offset,3.2);
                city.Site.ReserveRightOfWay(middle-offset.Perp*.38,middle+offset.Perp*.38,1.4);
                var next=CityLayout.Build(city);
                var beds=next.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
                Check(beds.Length>=3,$"{seed} lost the village when a shared gate opened");
                foreach(var field in beds)
                    Check(!city.Site.Interferes(field.Outline.ToArray()),$"{seed} field reissued across the neighbouring gate");
            }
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
                Check(!CityLayout.OnRoad(city.Graph,poly.ToArray(),.8),$"{seed} planted on road shoulder");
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
            foreach(var job in new[]{CountryTrade.Grain,CountryTrade.Pasture,CountryTrade.Forest,CountryTrade.Mine,CountryTrade.Fish})
            {
                var village=job==CountryTrade.Grain?map:job==CountryTrade.Pasture?herd:CityLayout.Build(Village(job));
                var yards=village.Lots.SelectMany(l=>l.Buildings).Where(b=>b.VillageWork!=CountryTrade.None).ToArray();
                Check(yards.Length==1 && yards[0].VillageWork==job,$"{seed} wrong founding workplace in {job} village");
            }
            fields+=crops.Length;homes+=rows.Length;acres+=area;
            lanes+=city.Graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Lane);
        }
        Console.WriteLine($"Country villages={count} fields={fields} buildings={homes} lanes={lanes} total={acres/10000:F1} ha checks={checks} errors={fail}");
        if(fail!=0)throw new Exception("country layout");
    }
}
