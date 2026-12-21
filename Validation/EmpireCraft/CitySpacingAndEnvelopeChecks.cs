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

    static void ConstrainedRedevelopment(ICityDistrict deeds)
    {
        var site=new CitySite {Seed=9351,Centre=new CityPoint(0,0),HalfExtent=720,Terrain=new OwnedPlain(),District=deeds};
        site.AddTrunks(0,Math.PI*.5,Math.PI,Math.PI*1.5);
        var city=new CityGrowth(site);
        city.Grow(0,480);
        for(int era=1;era<=5;era++)city.Grow(era,era==5?76000:4200*era);
        // Keep the building mix fixed; only the title and the completed work
        // budget may change between snapshots of this encircled city.
        long floors=0;
        int units=0;
        foreach(var work in new[]{0,40,160,160})
        {
            var layout=CityLayout.Build(city);
            var automatic=CityDistrictPlan.Empty.BeginRenewal().Advance(work);
            var structures=layout.Lots.SelectMany(x=>x.Buildings).ToArray();
            var original=structures.Select(b=>(b.Centre,b.Storeys,b.Width,b.Depth,b.Kind,b.Landmark,b.ContractIndex)).ToArray();
            var constrained=ZoningAndLandValueEngine.Survey(city,layout,automatic,true);
            Check(structures.Length>0 && structures.Length==original.Length,"A bounded city has homes.");
            int count=0;
            long sum=0;
            for(int i=0;i<structures.Length;i++)
            {
                var building=structures[i];var b=original[i];
                Check(b.Centre.Equals(building.Centre) && b.Width==building.Width && b.Depth==building.Depth,
                    "Additional population must not enlarge a footprint.");
                if(work==0 || b.Landmark!=0 || b.ContractIndex>=0 || city.IsHistoric(b.Centre))
                    Check(b.Storeys==building.Storeys,"Unpaid work and historic addresses cannot be rebuilt.");
                if(building.Storeys>b.Storeys)count++;
                sum+=building.Storeys;
            }
            if(work==40)Check(constrained.Building>0,"Crowded redevelopment has a staffed construction phase.");
            if(work==160)
            {
                var saved=site.District;site.District=null;
                var unrestricted=CityLayout.Build(city);
                ZoningAndLandValueEngine.Survey(city,unrestricted,automatic,true);
                site.District=saved;
                long normal=unrestricted.Lots.SelectMany(x=>x.Buildings).Sum(b=>(long)b.Storeys);
                Console.WriteLine($"Bounded land: {structures.Length} structures, {count} upgraded, floors {normal} -> {sum}");
                Check(count>0 && sum>normal,"A constrained capital fits extra housing vertically within its deeds.");
                if(floors>0)Check(floors==sum && count==units,"Repainting never compounds an extension.");
                floors=sum;units=count;
            }
        }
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
        // The street survey may skip only rows where every disc would
        // give the same answer. Exercise both sides of the meridian seam
        // and the deliberate fallback near the poles and crossed deeds.
        int inside=0,outside=0,fallback=0,seams=0;
        foreach(var centre in new[]{projected,
            new SettlementGround.Footing(Math.PI-1e-6,0,projected.Scale,0),
            new SettlementGround.Footing(-Math.PI+1e-6,0,projected.Scale,0),
            new SettlementGround.Footing(0,1.52,projected.Scale,0),
            new SettlementGround.Footing(0,-1.52,projected.Scale,0)})
        {
            var chart=DistrictFootprint.Capture(city,centre);
            foreach(double step in new[]{3.75,8.0,17.25,36.0})
            for(int j=-20;j<=20;j++)
            for(int i=-72;i<=72;i+=8)
            {
                float west=(float)((i+.5)*step),east=(float)((i+7.5)*step),north=(float)((j+.5)*step);
                double radius=step*1.42+12;
                if(!chart.TryClassifyDiscRow(west,east,north,radius,out bool held))
                {
                    fallback++;
                    continue;
                }
                Check(Math.Abs(centre.Latitude)<1.45,"Polar surveys must retain point checks.");
                if(Math.Abs(centre.Longitude)>3.14 && i is -8 or 0)seams++;
                if(held)inside++;else outside++;
                for(int k=0;k<8;k++)
                    Check(chart.ContainsDisc((float)((i+k+.5)*step),north,radius)==held,
                        "Coalescing a ground survey changed the owned land.");
            }
        }
        Check(inside>0 && outside>0 && fallback>0 && seams>0,"Missing survey coverage.");
        Console.WriteLine($"District survey rows inside={inside} outside={outside} fallback={fallback} seams={seams}");
        var siteA=new CitySite { Seed=571, Centre=new CityPoint(0,0), HalfExtent=960,Terrain=new OwnedPlain(),District=fresh };
        siteA.AddTrunks(0,1.5,3,4.5);
        var tribe=new CityGrowth(siteA);
        tribe.Grow(0,4200);
        Check(tribe.Hamlets.Count==0,"A populous tribe must not draw unregistered daughter villages over the district.");
        ConstrainedRedevelopment(fresh);
        Console.WriteLine($"Spherical district footprints {checks} checks");
    }
}
