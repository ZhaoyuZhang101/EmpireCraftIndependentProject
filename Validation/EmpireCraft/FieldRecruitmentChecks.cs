using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;
using Arm=EmpireCraft.Core.CorpsArmSystem.Arm;

public static partial class RulesChecks
{
    public static void FieldRecruitment()
    {
        checks=0;
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        byte[] source=File.ReadAllBytes("Assets/ORBIS/Resources/ORBIS/FlatWorld/Earth512.bytes");
        const int width=128, height=64;
        var bed=new byte[width*height*2];
        for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
                Buffer.BlockCopy(source,((4*y+2)*512+4*x+2)*2,bed,(y*width+x)*2,2);
        var map=FlatGenerator.Generate(width,height,"FIELD-MUSTER",TerrainPreset.Earth,default,bed);
        var world=EmpireRunner.Open(map,7123);
        City city=world.LiveRealms[0].Capital;
        Realm realm=city.Realm;
        var account=world.Ledger.Realm(realm.Id);
        account.Treasury=100;
        string culture=TechnologySystem.GetCultureOf(realm);
        Check(CultureService.IsValidCulture(culture),"Earth town has a real founding culture");
        TechnologySystem.EnsureLoaded();
        var state=TechnologySystem.GetState(culture);
        state.bootstrapped=true;
        var book=CityPopulationSystem.Get(city);
        double opening=city.Population;
        Check(book.groups.Count==0 && opening>=10,"opening census starts on the saved head count");
        Check(!CorpsSystem.QuoteRecruit(city,Arm.Cavalry).CanRecruit && !CorpsSystem.TryRecruit(city,Arm.Cavalry),
            "research-locked cavalry");
        Check(!CorpsSystem.TryRecruit(city,Arm.Archer) && city.Population==opening && account.Treasury==100 &&
            book.groups.Count==0 && CorpsSystem.Of(realm).Count==0,"empty stores refuse without materializing an opening census or corps");

        void Supply(int grain,int wood,int pelt=0) =>
            FlatHarvestResources.StoreCargo(map,realm.Id,city.Id,new TownCargo{Grain=grain,Wood=wood,Pelts=pelt});
        Supply(1,2);
        var stores=FlatHarvestResources.Of(map);
        var local=stores.CityStock(city.Id); var national=stores.RealmStock(realm.Id);
        var q=CorpsSystem.QuoteRecruit(city,Arm.Archer);
        Check(q.CanRecruit && q.Grain==1 && q.Wood==2 && q.Gold==1 && q.GrainStock==1 && q.WoodStock==2 && q.Funds==100,
            "archer quote matches actual city stock and treasury");
        Check(CorpsSystem.TryRecruit(city,Arm.Archer) && CorpsSystem.HomeMuster(city,Arm.Archer)==1 &&
            account.Treasury==99 && city.Population==opening-1 && Near(CityPopulationSystem.GetBackgroundTotal(city),opening-1,.05),
            "first village-scale archer moves one real opening resident to the army");
        Check(local.Wood==0 && national.Wood==0 && stores.Camp.Wood==0 && local.TotalWoodHarvested==2 &&
            !CorpsSystem.TryRecruit(city,Arm.Archer),"three ledgers mirror a single issue and harvest history stays intact");
        Check(CorpsSystem.HomeMuster(city,Arm.Infantry)==city.Warriors() && !CorpsSystem.TryRecruit(city,Arm.Infantry),
            "paid field units never create an infantry watch slot");
        foreach (string tech in new[]{"ironworking","gunpowder",CorpsArmSystem.HeavyCannonTech})
        {
            TechnologySystem.ForceResearch(culture,tech);
            TechnologySystem.GetRealmState(realm).Adopt(tech);
        }
        Supply(12,4,2);
        account.Treasury=2;
        q=CorpsSystem.QuoteRecruit(city,Arm.Cavalry);
        Check(!q.CanRecruit && q.Funds==2 && q.Pelts==1 && q.Gold==3 && q.Wood==2 && q.Grain==6 &&
            !CorpsSystem.TryRecruit(city,Arm.Cavalry) && local.Pelts==2 && city.Population==opening-1,
            "unaffordable cavalry leaves every balance and person intact");
        account.Treasury=100;
        Check(CorpsSystem.TryRecruit(city,Arm.Cavalry) && CorpsSystem.TryRecruit(city,Arm.Cavalry) &&
            !CorpsSystem.TryRecruit(city,Arm.Cavalry) && CorpsSystem.HomeMuster(city,Arm.Cavalry)==2,
            "two complete kits purchase exactly two horses and their riders");
        var horse=CorpsSystem.Of(realm).Single(c=>c.arm==(int)Arm.Cavalry);
        Check(horse.strength==2 && horse.full==2 && LegionPopulationRules.Total(horse.population)==2 &&
            account.Treasury==94 && local.Pelts==0 && local.Wood==0 && local.Grain==0 &&
            national.Pelts==0 && stores.Camp.Pelts==0,"one funded company, recorded sources, no duplicate charges");
        horse.task="attack";
        Check(CorpsSystem.HomeMuster(city,Arm.Cavalry)==0,"deployed troops do not appear at home");
        horse.task="reserve"; horse.embarked=true;
        Check(CorpsSystem.HomeMuster(city,Arm.Cavalry)==0,"embarked troops do not appear at home");
        horse.embarked=false;
        horse.full=3;
        Check(CorpsSystem.Enlist(realm,horse,city,1)==0 && horse.strength==2 && local.Pelts==0,
            "regular corps reinforcement cannot bypass a missing kit");
        Supply(6,2,1);
        Check(CorpsSystem.Enlist(realm,horse,city,1)==1 && horse.strength==3 && account.Treasury==91 && local.Pelts==0,
            "normal army reinforcement buys its single kit exactly once");
        int beforeSplit=realm.GetMoney();
        var part=CorpsSystem.Detach(realm,horse,1);
        Check(part!=null && part.arm==horse.arm && horse.strength+part.strength==3 && CorpsSystem.HomeMuster(city,Arm.Cavalry)==2 &&
            realm.GetMoney()==beforeSplit,"splitting existing riders preserves their equipment and does not add local troops");
        Check(!CorpsSystem.TryRecruit(city,Arm.Artillery),"artillery needs real limber timber and supplies");
        Supply(3,6);
        Check(CorpsSystem.TryRecruit(city,Arm.Artillery) && account.Treasury==85 && local.Grain==0 && local.Wood==0,
            "new artillery must consume its complete kit");
        var guns=CorpsSystem.Of(realm).Single(c=>c.arm==(int)Arm.Artillery);
        Check(!CorpsArmSystem.Refit(realm,guns) && guns.arm==(int)Arm.Artillery && realm.GetMoney()==85,
            "armed corps cannot upgrade to unfunded heavy artillery");
        Supply(4,9);
        Check(CorpsArmSystem.Refit(realm,guns) && guns.arm==(int)Arm.HeavyArtillery && account.Treasury==76 &&
            local.Grain==0 && local.Wood==0,"refit consumes the heavy kit once, inclusive of its quoted treasury fee");
        int beforeRead=realm.GetMoney(); float strength=guns.strength;
        CorpsArmSystem.Of(guns); CorpsSystem.HomeMuster(city,Arm.HeavyArtillery); CorpsSystem.QuoteRecruit(city,Arm.HeavyArtillery);
        Check(beforeRead==realm.GetMoney() && guns.strength==strength,"model and quote lookups never charge historical units");
        Check(CorpsSystem.MergeTarget(realm,guns)==null,"merging archers into guns cannot outfit them for free");

        var soldier=book.groups.First(g=>g.Background>=1);
        SocialClass social=soldier.social_class;
        soldier.social_class=SocialClass.Slave;
        Supply(6,2,1);
        long held=account.Treasury;
        Check(!CorpsSystem.TryRecruit(city,Arm.Cavalry) && account.Treasury==held && local.Grain==6 &&
            local.Wood==2 && local.Pelts==1,"ineligible source causes no charge");
        soldier.social_class=social;
        var empireBytes=EmpireSave.Encode(world);
        var mapBytes=FlatSave.Encode(map);
        var loadedMap=FlatSave.Decode(mapBytes);
        FlatTerrainAnalysis.Build(loadedMap,default,false);
        var loaded=EmpireSave.Decode(empireBytes,loadedMap); loaded.Activate();
        City again=loaded.Cities[city.Id];
        Check(CorpsSystem.HomeMuster(again,Arm.Cavalry)==2 && CorpsSystem.HomeMuster(again,Arm.Archer)==1 &&
            CorpsSystem.HomeMuster(again,Arm.HeavyArtillery)==1 && again.Realm.GetMoney()==held &&
            FlatHarvestResources.Of(loadedMap).CityStock(again.Id).Grain==6,
            "normal empire and terrain save sections round-trip paid formations, treasury and warehouse");
        var loadedBook=CityPopulationSystem.Get(again);
        float prior=CityPopulationSystem.GetBackgroundTotal(again);
        PopulationBridge.Before(loaded);
        Check(Near(prior,CityPopulationSystem.GetBackgroundTotal(again),.01),"loading and running a census does not recreate soldiers");
        loadedBook.naturalization=new float[NaturalizationSystem.StateCount];
        loadedBook.naturalization[(int)NaturalizationState.Soldier]=4;
        var landed=CorpsSystem.RaiseLanding(again.Realm,again,4,Arm.Cavalry);
        var supply=FlatHarvestResources.Of(loadedMap);
        var localAgain=supply.CityStock(again.Id);
        Check(landed?.arm==(int)Arm.Cavalry && landed.strength==1 && again.Realm.GetMoney()==held-3 &&
            localAgain.Grain==0 && localAgain.Wood==0 && localAgain.Pelts==0 && Near(again.Population,prior-1,.05),
            "specified arm is outfitted before a landing forms and capped by available whole kits");
        Check(CorpsSystem.RaiseLanding(again.Realm,again,4,Arm.Artillery)==null &&
            !CorpsSystem.TryRecruit(again,Arm.Cavalry),"specified reinforcements never substitute an unpaid arm");
        CorpsSystem.Disband(again.Realm,landed);
        Check(Near(again.Population,prior,.05) && Near(CityPopulationSystem.GetBackgroundTotal(again),prior,.05) &&
            localAgain.Pelts==0,"demobilization returns the soldier to the source census without minting a replacement kit");
        int automatic=0;
        for(int i=0;i<16;i++)
        {
            var regular=CorpsSystem.RaiseStanding(again.Realm,again,1,"standing");
            Check(regular!=null && !CorpsSystem.NeedsEquipment(CorpsArmSystem.Of(regular)),
                "unstocked ordinary recruitment falls back to an unlocked uncharged arm");
            automatic++;
        }
        Check(automatic==16 && again.Realm.GetMoney()==held-3,"ordinary army entry points remain usable");
        Realm oldOwner=again.Realm, nextOwner=loaded.LiveRealms.First(r=>r!=oldOwner);
        FlatHarvestResources.StoreCargo(loadedMap,oldOwner.Id,again.Id,new TownCargo{Grain=8,Wood=4,Pelts=2,Fish=3,Stone=5,Gold=2,Iron=1});
        int globalGrain=supply.Camp.Grain;
        (int fish,int stone,int gold,int iron) Materials(HarvestStockpile s) => (s.Fish,s.Stone,s.Gold,s.Iron);
        var delivered = Materials(localAgain);
        WorldOps.TransferCity(loaded,again,nextOwner);
        Check(supply.RealmStock(oldOwner.Id).Grain==0 && supply.RealmStock(nextOwner.Id).Grain==8 &&
            CorpsSystem.QuoteRecruit(again,Arm.Archer).GrainStock==8 && supply.Camp.Grain==globalGrain,
            "a conquered warehouse moves once from the old realm to the new one");
        Check(delivered == (3,5,2,1) && Materials(supply.RealmStock(oldOwner.Id)) == (0,0,0,0) &&
            Materials(supply.RealmStock(nextOwner.Id)) == delivered && Materials(supply.Camp) == delivered,
            "captured fish and minerals change national ownership without increasing the camp balance");
        var rebel=WorldOps.Birth(loaded,"测试",Sex.Male,WorldOps.NewClan(loaded,"本"),again,null,null,26);
        var successor=WorldOps.FoundRealm(loaded,"本城",0x448876,again,rebel);
        Check(supply.RealmStock(nextOwner.Id).Grain==0 && supply.RealmStock(successor.Id).Grain==8 &&
            localAgain.Wood==4 && supply.Camp.Grain==globalGrain,"local stocks follow secession without duplicating the world inventory");
        Check(Materials(supply.RealmStock(nextOwner.Id)) == (0,0,0,0) && Materials(supply.RealmStock(successor.Id)) == delivered &&
            Materials(localAgain) == delivered && Materials(supply.Camp) == delivered,
            "on secession the new realm can draw the same fish and minerals still held locally");
        Console.WriteLine("PASS Earth field recruitment ("+checks+" checks)");
    }
}
