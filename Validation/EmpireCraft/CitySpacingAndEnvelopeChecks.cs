using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    sealed class OwnedPlain : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    public static void CitySpacingAndEnvelopeChecks()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var world=DistrictPlain(1);
        var city=world.Cities[0];
        var map=world.Map;
        Check(SettlementGround.TryFooting(map,city.Tile,false,out var raw),"Survey the town centre.");
        var projected=DistrictFootprint.Project(map,raw);
        double tiles=projected.Scale*map.Width/(2*Math.PI);
        var target=new[]{(600,.0,1.0),(1500,.0,1.0),(15000,1.2,1.8),(60000,2.0,2.8)};
        for(int era=0;era<target.Length;era++)
        {
            var (people,min,max)=target[era];
            double diameter=2*Math.Min(DistrictFootprint.BuiltRadius(era,1),Math.Sqrt(CityGrowth.TargetArea(era,people)/Math.PI))*tiles;
            Console.WriteLine($"Built area era {era}: {people} people, {diameter:F3} tiles");
            Check(diameter>=min && diameter<max,"Built area should not cover several other settlements at birth.");
        }
        for(int n=1;n<=6;n++)
        {
            double span=2*tiles*DistrictFootprint.BuiltRadius(5,n);
            Check(n==1 ? span<2.8 : span>3 && span<7,"Only a multi-province city can become a metropolis.");
        }
        var ledger=DistrictFootprint.Capture(city,projected);
        Check(ledger.ProvinceCount==2 && ledger.Matches(city) && ledger.Contains(0,0),"Capital starts on held land.");
        Check(!ledger.Contains(-1/tiles,0) && !ledger.ContainsDisc(0,0,1/tiles),"Do not build outside the owned block.");
        Check(GodOps.ClaimTileByGod(world,city,map.Index(22,16),out _) && !ledger.Matches(city) &&
            !ledger.Owns(map.Index(22,16)),"A new land title invalidates the snapshot without modifying it.");
        var fresh=DistrictFootprint.Capture(city,projected);
        world.TerritoryRevision++;
        Check(fresh.Matches(city) && fresh.Owns(map.Index(22,16)),"An unrelated conquest does not invalidate this layout.");
        foreach(int row in new[]{1,8,16,25,30})
        foreach(int col in new[]{0,18,63})
        {
            var site=new SettlementGround.Footing(((col+.5)/map.Width-.5)*2*Math.PI,((row+.5)/map.Height-.5)*Math.PI,
                projected.Scale,0);
            var chart=DistrictFootprint.Capture(city,site);
            Check(chart.Tile(0,0)==map.Index(col,row),"Spherical tile address at "+col+","+row);
            for(int y=-3200;y<=3200;y+=160)
            for(int x=-3200;x<=3200;x+=160)
            {
                int at=chart.Tile(x,y);
                Check((uint)at<(uint)map.Count && chart.Contains(x,y)==(world.TileCity[at]==city.Id),
                    "A tangent chart must test real land ownership at its projected tile.");
                if(!chart.ContainsDisc(x,y,40))continue;
                for(int j=0;j<12;j++)
                    Check(chart.Contains(x+40*Math.Cos(j*Math.PI/6),y+40*Math.Sin(j*Math.PI/6)),"A parcel escaped the held land.");
            }
        }
        var siteA=new CitySite { Seed=571, Centre=new CityPoint(0,0), HalfExtent=960,Terrain=new OwnedPlain(),District=fresh };
        siteA.AddTrunks(0,1.5,3,4.5);
        var tribe=new CityGrowth(siteA);
        tribe.Grow(0,4200);
        Check(tribe.Hamlets.Count==0,"A populous tribe must not draw unregistered daughter villages over the district.");
        Console.WriteLine($"Spherical district footprints {checks} checks");
    }
}
