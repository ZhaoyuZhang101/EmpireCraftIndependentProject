using System;
using System.Linq;
using Orbis.Flat;

internal static class CountryRoofRegression
{
    sealed class Meadow : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    // The same folded chart can show the two sides of a street at once.
    // Roof lights must agree with each other, regardless of door direction.
    public static void Run()
    {
        int houses=0,underlit=0,reversed=0;
        double difference=0;
        for(int seed=1;seed<=24;seed++)
        {
            var site=new CitySite {Seed=(uint)(197*seed),HalfExtent=460,Terrain=new Meadow(),
                Trade=CountryTrade.Grain,RuralStage=1};
            double angle=Math.PI*seed/24;
            site.AddTrunks(angle,angle+Math.PI);
            var city=new CityGrowth(site);
            city.Grow(0,290);
            city.Grow(1,830);
            var plan=CityLayout.Build(city);
            const int size=CityMapRaster.OverviewSize;
            double half=CityMapRaster.Extent(city,plan),scale=size/(2*half);
            var pixels=CityMapRaster.Render(city,plan,size,half,true);
            double Luma(CityPoint p)
            {
                int k=4*((int)((p.Y+half)*scale)*size+(int)((p.X+half)*scale));
                return (.2126*pixels[k]+.7152*pixels[k+1]+.0722*pixels[k+2])*pixels[k+3]/255;
            }
            foreach(var b in plan.Lots.SelectMany(l=>l.Buildings))
            {
                if(b.VillageWork!=CountryTrade.None || b.Kind is not (CityBuildingKind.Hut or CityBuildingKind.House)
                    || Math.Min(b.Width,b.Depth)*scale<5)continue;
                var axis=b.Axis.Perp;
                double northwest=axis.Y-axis.X;
                if(Math.Abs(northwest)<.46)continue;
                var offset=axis*(Math.Sign(northwest)*b.Depth*.22);
                double sun=Luma(b.Centre+offset),shade=Luma(b.Centre-offset);
                if(sun<160 || shade<85)underlit++;
                if(sun<=shade+8)reversed++;
                difference+=sun-shade;
                houses++;
            }
        }
        Console.WriteLine($"Rural map roofs={houses} dim={underlit} reversed/flat={reversed} mean contrast={difference/Math.Max(1,houses):F1}");
        if(houses<60 || underlit>houses*.05 || reversed>houses*.05 || difference<22*houses)
            throw new Exception("Regional roofs lost their folds or switched light direction across the lane");
    }
}
