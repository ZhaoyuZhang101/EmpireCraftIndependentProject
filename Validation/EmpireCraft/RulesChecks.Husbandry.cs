using System;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void Husbandry()
    {
        checks=0;
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map=RoadMap("farm on a vernal plain");
        map.Facts=new FlatTerrainFacts(map.Count);
        var w=new EmpireWorld(map,1289); w.Activate();
        var realm=RoadRealm(w,24,20,"丰原");
        var c=realm.Capital; c.Population=850;
        int t=c.Tile;
        map.Facts.AnnualRain[t]=740;
        for(int m=0;m<12;m++)map.Temperature[t*12+m]=17;
        var stocks=FlatHarvestResources.Of(map);
        var grain=stocks.CityStock(c.Id);
        var data=CityPopulationSystem.Get(c);
        var farm=CityGatheringSites.Farm(c);
        farm.Sown[0]=0;
        void Advance()
        {
            w.Month++;
            // Isolate the monthly pasture clock from daily deliveries.
            stocks.LastGatherDay=0;
            CityGatheringSites.AdvanceWorld(w,0);
        }
        Advance();
        Check(data.herd==0,"empty grain bins cannot buy a founding herd");
        FlatHarvestResources.StoreCargo(map,realm.Id,c.Id,new TownCargo{Grain=240});
        Advance();
        Check(data.herd>=2 && grain.Grain<240 && grain.Grain>=12,"stock a farm from a real surplus");
        int paid=grain.Grain;
        float initial=data.herd;
        CityGatheringSites.AdvanceWorld(w,0);
        Check(grain.Grain==paid && data.herd==initial,"UI and simulation clocks cannot both settle pasture");
        for(int month=0;month<48;month++)Advance();
        Check(data.herd>initial && data.herd<80 && grain.Meat>0 && grain.Pelts>0,"breeding, stocking limit and marketable produce");
        Check(grain.TotalMeatHunted==0 && stocks.Camp.TotalMeatHunted==0,"domestic produce counted as hunting");
        int head=(int)data.herd;
        int meat=grain.Meat;
        int pelts=grain.Pelts;
        var bytes=EmpireSave.Encode(w);
        var restored=EmpireSave.Decode(bytes,map);
        restored.Activate(); w=restored; c=w.Cities[c.Id];
        var read=CityPopulationSystem.Get(c);
        Check(read.herd==data.herd && read.herd>=head,"existing population record keeps fractional heads through active restore");
        CityGatheringSites.AdvanceWorld(w,0);
        Check(read.herd==data.herd && grain.Meat==meat,"loading must not replay a monthly harvest");
        for(int m=0;m<12;m++)map.Temperature[t*12+m]=-15;
        int feed=grain.Grain;
        Advance();
        Check(grain.Grain<feed && grain.Grain>=12,"winter uses surplus feed");
        int spent=feed-grain.Grain;
        grain.Grain=12;
        float fed=read.herd;
        for(int m=0;m<6;m++)Advance();
        Check(read.herd<fed && grain.Grain==12,"shortage shrinks the herd without touching the food reserve");
        read.herd=float.NaN;
        Advance();
        Check(read.herd==0,"an invalid head count recovers without invented animals");
        read.herd=12;
        map.Water[t]=WaterKind.DeepOcean;
        Advance();
        Check(read.herd==0,"flooded holdings do not breed on open water");
        var plain=FlatGenerator.Generate(128,64,"ee fields forest herds",TerrainPreset.Continents,default);
        int field=-1;
        for(int i=0;i<plain.Count;i++)
            if(Land.KindOf(plain,i).CanBeFarm && SettlementGround.RoadTile(plain,i) &&
                plain.Biomes[i]==Biome.Grassland && SettlementGround.TryFooting(plain,i,false,out _))
            { field=i; break; }
        Check(field>=0,"generated grassland farm");
        var open=new EmpireWorld(plain,253);
        open.Activate();
        var village=RoadRealm(open,field%plain.Width,field/plain.Width,"北原").Capital;
        village.Population=730;
        int peak=0;
        for(int m=0;m<=24;m++)
        {
            open.Month=m;
            plain.Day=m*30;
            CityGatheringSites.AdvanceWorld(open,plain.Day);
            peak=Math.Max(peak,CityLivestock.Head(village));
        }
        int endGrain=FlatHarvestResources.Of(plain).CityStock(village.Id).Grain;
        Check(peak>=2,"no herd founded from two years of actual harvests, grain="+endGrain);
        Console.WriteLine($"No starting stores: peak {peak} head, {endGrain} remaining grain after two years");
        Console.WriteLine($"Husbandry: {checks} checks (starter {initial:F1}, mature {head} head, {meat} meat, {pelts} hides, winter spent {spent} grain)");
    }
}
