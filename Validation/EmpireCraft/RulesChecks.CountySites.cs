using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // A narrow parent holding, one river crossing and two long natural
    // provinces. Monthly founding must use a real dry walk to the seat.
    static EmpireWorld CountyBank(bool extend=false,int timber=6)
    {
        var world=PioneerFixture(1200,timber,map=>
        {
            var labels=Enumerable.Range(1,map.Count).ToArray();
            for(int x=18;x<=40;x++)
            {
                int t=map.Index(x,16);
                labels[t]=labels[map.Index(x<22?18:x<30?22:30,16)];
                map.Fertility[t]=.4f;
                map.Facts.Forms[t]=Landform.Plain;
                map.Facts.FreshDistance[t]=8;
                map.Facts.Canopy[t]=.1f;
            }
            map.NaturalProvinces=NaturalProvinceMap.Restore(map,labels,map.Count+1);
        });
        var capital=world.Cities[0];
        WorldOps.ClaimTile(world,capital,world.Map.Index(22,16));
        if(extend)WorldOps.ClaimTile(world,capital,world.Map.Index(30,16));
        return world;
    }

    static void SettleCounty(EmpireWorld world)
    {
        var city=world.Cities[0];
        int seats=ProvinceSettlementSystem.StandingSubordinates(city).Count;
        int before=ProvinceSettlementSystem.SlotsUsed(city);
        double citizens=city.Population;
        int stock=FlatHarvestResources.Of(world.Map).CityStock(city.Id).Wood;
        ProvinceSettlementSystem.MonthTick(world);
        if(world.Pioneers.Count==0)return;
        var party=world.Pioneers.Single();
        Check(party.Route.All(tile=>world.TileCity[tile]==city.Id) && party.Timber==6 &&
            FlatHarvestResources.Of(world.Map).CityStock(city.Id).Wood==stock-6 &&
            Math.Abs(city.Population+party.Population-citizens)<.1,"Real county pioneers need the first home's wood and original families.");
        Check(ProvinceSettlementSystem.StandingSubordinates(city).Count==seats &&
            ProvinceSettlementSystem.SlotsUsed(city)==before+1,"In transit only the quota is held. Do not spawn a village ahead of its settlers.");
        for(int i=0;i<party.TravelMonths;i++) { world.Month++; PioneerSettlementSystem.Month(world); }
        var m=world.Map;
        var settlement=RuralSettlementSystem.At(party.DestinationTile%m.Width,party.DestinationTile/m.Width);
        Check(settlement?.settled_migrants==party.Population && settlement.founding_families?.Sum(g=>g.size)==party.Population &&
            ProvinceSettlementSystem.SlotsUsed(city)==before+1,"The reserved place must now house the same cohort.");
    }

    static void CountySites()
    {
        {
            var world=CountyBank(timber:5);
            ProvinceSettlementSystem.MonthTick(world);
            Check(world.Pioneers.Count==0 && RuralSettlementSystem.Save().Count==0 &&
                FlatHarvestResources.Of(world.Map).CityStock(0).Wood==5,
                "An already owned but empty province cannot gain a village out of thin air.");
        }
        foreach(bool bridge in new[]{false,true})
        {
            var world=CountyBank();
            var m=world.Map;
            int river=m.Index(25,16);
            m.Water[river]=WaterKind.River;
            if(bridge)m.Buildings[river]=Structure.Bridge;
            m.Fertility[m.Index(22,16)]=.67f;
            m.Fertility[m.Index(28,16)]=.99f;
            SettleCounty(world);
            var village=RuralSettlementSystem.Save().Single();
            Check(village.x==(bridge?28:22) && village.y==16,
                $"A county cannot jump over a river for a better field. Bridge={bridge}, actual x={village.x}.");
            Check(m.Buildings[river]==(bridge?Structure.Bridge:Structure.None),"A founding survey cannot create a bridge.");
        }
        {
            var world=CountyBank();
            var m=world.Map;
            int river=m.Index(20,16);
            m.Water[river]=WaterKind.River;
            SettleCounty(world);
            Check(RuralSettlementSystem.Save().Count==0,"An isolated province waits for a bridge.");
            m.Buildings[river]=Structure.Bridge;
            SettleCounty(world);
            Check(RuralSettlementSystem.Save().Count==1,"An unsuccessful survey must not start the founding cooldown.");
        }
        {
            var world=CountyBank();
            var m=world.Map;
            int field=m.Index(23,16),harbour=m.Index(28,16);
            m.Fertility[field]=.83f;
            m.Facts.Forms[field]=Landform.Floodplain;
            m.Fertility[harbour]=.84f;
            m.Water[m.Index(28,15)]=WaterKind.Lake;
            int pid=m.NaturalProvinces.ProvinceAt(field);
            Check(ProvincialEconomy.Survey(world,field,pid)==CountryTrade.Grain &&
                ProvincialEconomy.Survey(world,harbour,pid)==CountryTrade.Fish,"Competing productive plots.");
            SettleCounty(world);
            var village=RuralSettlementSystem.Save().Single();
            Check(village.x==23 && village.trade==LivelihoodSystem.Farm,"A fertile irrigated holding comes before a second shore bonus.");
        }
        foreach(var specialist in new[]{CountryTrade.Mine,CountryTrade.Forest,CountryTrade.Fish})
        {
            var world=CountyBank(true);
            var m=world.Map;
            var c=world.Cities[0];
            var original=ProvinceSettlementSystem.FoundSubordinateInCapital(world,c,m.Index(22,16),out _);
            original.trade=LivelihoodSystem.Farm;
            original.trade_manual=true;
            m.Fertility[m.Index(31,16)]=.84f;
            int site=m.Index(35,16);
            m.Fertility[site]=.76f;
            if(specialist==CountryTrade.Mine)m.Elevation[site]=1210;
            if(specialist==CountryTrade.Fish)m.Water[m.Index(35,15)]=WaterKind.ShallowOcean;
            if(specialist==CountryTrade.Forest)
            {
                for(int x=33;x<=37;x++)
                {
                    int t=m.Index(x,16);
                    m.Facts.Canopy[t]=.92f;
                    m.Facts.Vegetation[t]=VegetationCover.DeciduousForest;
                    FlatHarvestResources.Of(m).SyncTileFromFacts(m,t,false);
                }
            }
            Check(ProvincialEconomy.Survey(world,site,m.NaturalProvinces.ProvinceAt(site))==specialist,"Target industry exists.");
            SettleCounty(world);
            var village=RuralSettlementSystem.Save().Single(s=>s!=original);
            Check(village.x==35 && village.trade==(int)specialist,
                $"A supplied town should open its own {specialist} at a viable work site. Actual {village.x}/{village.trade}.");
            Check(original.trade_manual && original.trade==LivelihoodSystem.Farm && original.x==22,
                "Opening a specialist county cannot displace an existing holding.");
        }
        {
            var world=CountyBank();
            var m=world.Map;
            world.Cities[0].GetOrCreate().nomad_settlers=true;
            m.Fertility[m.Index(22,16)]=.34f;
            for(int y=14;y<=18;y++)
            for(int x=24;x<=30;x++)
            {
                int tile=m.Index(x,y);
                m.Biomes[tile]=Biome.Steppe;
                m.Fertility[tile]=.28f;
            }
            m.Fertility[m.Index(27,16)]=.30f;
            Check(RuralSettlementSystem.YurtGround(27,16,false,0),"The hinterland supports a dry camp.");
            SettleCounty(world);
            var village=RuralSettlementSystem.Save().Single();
            Check(village.yurt && village.trade==LivelihoodSystem.Pasture && village.x==27,
                "Nomad households need genuine grazing land before considering an ordinary farm.");
        }
        Console.WriteLine("County location, bridges and livelihoods passed");
    }
}
