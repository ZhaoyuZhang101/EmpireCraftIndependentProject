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

    static void Housing()
    {
        var unit=new CityBuilding{Kind=CityBuildingKind.House,Infill=true,Storeys=1,Width=9.4,Depth=9.6};
        Check(CityAmenities.Residents(unit)==4,"a courtyard home must accommodate a household");
        unit.Infill=false;
        Check(CityAmenities.Residents(unit)==0,"original residents counted twice");
        unit.Infill=true;
        foreach(var kind in new[]{CityBuildingKind.PublicToilet,CityBuildingKind.PocketPark,
            CityBuildingKind.Eatery,CityBuildingKind.Recreation,CityBuildingKind.Highrise,CityBuildingKind.Warehouse})
        {
            unit.Kind=kind;
            Check(CityAmenities.Residents(unit)==0,"non-residential beds at "+kind);
        }
        unit.Kind=CityBuildingKind.Midrise;
        unit.Width=16;unit.Depth=12;unit.Storeys=5;
        unit.Centre=default;
        Check(CityAmenities.GroundShop(unit) && CityAmenities.Residents(unit)==24,"exclude the ground shop");
        unit.Storeys=4;
        Check(CityAmenities.Residents(unit)==18,"fourth floor");
        unit.Construction=1;
        Check(CityAmenities.Residents(unit)==0,"construction granted new residents");
        unit.Construction=0;unit.Demolishing=true;
        Check(CityAmenities.Residents(unit)==0,"a demolition order granted residents");
        unit.Demolishing=false;unit.UpgradeJob=123;
        Check(CityAmenities.Residents(unit)==0,"unaccepted housing order");
        unit.UpgradeJob=0;unit.ContractIndex=2;
        Check(CityAmenities.Residents(unit)==0,"contract double credit");
    }

    internal static void Run()
    {
        Housing();
        var city=Grow(5);
        var plan=CityLayout.Build(city);
        plan.FinishApproaches(city);
        CityAmenities.Place(city,plan);
        var facilities=plan.Lots.SelectMany(l=>l.Buildings).Where(b=>CityAmenities.Is(b.Kind)).ToList();
        foreach(var kind in new[]{CityBuildingKind.PocketPark,CityBuildingKind.PublicToilet,
            CityBuildingKind.Recreation,CityBuildingKind.Eatery})
            Check(facilities.Any(b=>b.Kind==kind),"no "+kind+" in a mature city with vacant streets");
        var homes=plan.Lots.SelectMany(l=>l.Buildings).Where(b=>CityAmenities.Residents(b)>0).ToArray();
        var survey=CityAmenities.Housing(city,plan);
        Check(homes.Length>0 && survey.addresses==homes.Length && survey.residents==homes.Sum(CityAmenities.Residents),
            "actual completed housing count");
        CityAmenities.Place(city,plan);
        Check(CityAmenities.Housing(city,plan)==survey,"repeat survey duplicated homes");
        Console.WriteLine($"PASS amenities {facilities.Count}, homes {survey.addresses} residents +{survey.residents}");
    }
}
