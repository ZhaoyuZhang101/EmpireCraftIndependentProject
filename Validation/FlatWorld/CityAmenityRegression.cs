using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

internal static class CityAmenityRegression
{
    sealed class Land : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    static void Check(bool pass,string reason)
    {
        if(!pass)throw new InvalidOperationException("Public spaces: "+reason);
    }

    static CityGrowth Grow(int era)
    {
        var site=new CitySite{Terrain=new Land(),Seed=37,Form=CityForm.Grid,HalfExtent=920,IsCapital=true};
        site.AddTrunks(.04,Math.PI*.5,Math.PI,Math.PI*1.5);
        var town=new CityGrowth(site);
        int[] populations={170,670,1800,4500,8600,15200};
        for(int i=0;i<=era;i++)town.Grow(i,populations[i]);
        return town;
    }

    internal static void Run()
    {
        var city=Grow(5);
        var plan=CityLayout.Build(city);
        plan.FinishApproaches(city);
        CityAmenities.Place(city,plan);
        var facilities=plan.Lots.SelectMany(l=>l.Buildings).Where(b=>CityAmenities.Is(b.Kind)).ToList();
        foreach(var kind in new[]{CityBuildingKind.PocketPark,CityBuildingKind.PublicToilet,
            CityBuildingKind.Recreation,CityBuildingKind.Eatery})
            Check(facilities.Any(b=>b.Kind==kind),"no "+kind+" in a mature city with vacant streets");
        Console.WriteLine("PASS amenities "+facilities.Count);
    }
}
