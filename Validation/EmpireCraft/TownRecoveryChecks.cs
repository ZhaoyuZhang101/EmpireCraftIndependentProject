using System;
using EmpireCraft.Core;
using Orbis.Flat;

// dotnet run --project Validation/EmpireCraft -c Release -- --group TownRecovery
public static partial class RulesChecks
{
    public static void TownRecovery()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load(); WorldLaws.Reset(); PortedSystems.Reset(); PortedSystems.Enabled = true;
        var world = Start(FlatGenerator.Generate(128,64,"COURT-YARD",TerrainPreset.Continents,default));
        world.Activate();
        var city = world.LiveRealms[0].Capital;
        int id = city.Id, tile = city.Tile;
        CityExtension.TownWallPost Post() => city.GetOrCreate().town_wall_posts[tile];
        TownReconstruction Ledger() => TownWallDefense.RecoveryAt(city,id,tile);
        double Tick(double seconds, int hands = 1, bool alarm = false) =>
            TownWallDefense.AdvanceRecovery(city,id,tile,seconds,hands,alarm);
        void Loss(int section, int level)
        {
            var post=Post();
            int shift=section*2;
            post.damage=(post.damage & ~(3UL << shift)) | ((ulong)level << shift);
            TownWallDefense.RecordLoss(post,section);
        }
        void Supply(int wood,int stone,int grain) => FlatHarvestResources.StoreCargo(world.Map,city.Realm.Id,id,
            new TownCargo { Wood=wood,Stone=stone,Grain=grain });
        HarvestStockpile Stock() => FlatHarvestResources.Of(world.Map).CityStock(id);
        void Reload()
        {
            var bytes=EmpireSave.Encode(world);
            var map=FlatSave.Decode(FlatSave.Encode(world.Map));
            FlatTerrainAnalysis.Build(map,default,false);
            world=EmpireSave.Decode(bytes,map);
            world.Activate(); city=world.Cities[id];
        }
        const int first=1, other=13;
        TownWallDefense.Sync(city,id,tile,3,0,7);
        Check(Post().recovery==null && Ledger()==null && Tick(50)==0,"undamaged posts incur no ledger, cost or work");
        Loss(first,3);
        Check(Ledger().FireSeconds==0 && !Ledger().FireContained,"recent impact starts a fresh fire");
        Check(Ledger().Wall(3)==Post().damage && Ledger().DistrictStage(first)==3,"real loss marks outer curtain and adjacent street");
        Check(TownWallDefense.RecoveryAt(city,id+1,tile)==null &&
            TownWallDefense.AdvanceRecovery(city,id+1,tile,60,1,false)==0,"wrong site never consumes another site's shift");
        int orders=Ledger().Outstanding;
        var bill=Ledger().Order;
        var initial=Ledger().RemainingCosts();
        Check(initial==(3,3,27,24,15,336d) && initial.Homes+initial.Walls==orders,
            "three home and three outer wall steps use distinct material and labour rates");
        Check(orders>=4 && bill.Section==first && bill.Timber>0 && bill.Stone>0 && bill.Grain>0,"persistent work order at real incident");
        Supply(bill.Timber,bill.Stone-1,bill.Grain);
        Check(Tick(100)==0 && !Ledger().Funded && Stock().Wood==bill.Timber && Stock().Stone==bill.Stone-1 &&
            Stock().Grain==bill.Grain && Ledger().Work==0,"short supply leaves all stock and progress untouched");
        Supply(0,1,0);
        Check(Tick(100,0)==0 && Tick(100,3,true)==0 && Tick(double.NaN)==0 && Tick(double.PositiveInfinity)==0 &&
            Tick(-1)==0 && Tick(0)==0 && Stock().Wood==bill.Timber && Ledger().Work==0,
            "labour, daylight, clock and alert checks happen before reservation");
        Check(Tick(1,2)==1 && Ledger().Work==2 && Ledger().Funded && Stock().Wood==0 && Stock().Grain==0 &&
            Stock().Stone==0 && FlatHarvestResources.Of(world.Map).RealmStock(city.Realm.Id).Wood==0 &&
            FlatHarvestResources.Of(world.Map).Camp.Stone==0,"one real warehouse transaction buys the active stage");
        Check(Ledger().FireContained,"a funded crew cannot build inside active flames");
        var partial=Ledger().RemainingCosts();
        Check(partial==(3,3,21,22,13,334d) && Stock().Wood==0 && Stock().Grain==0,
            "remaining costs exclude issued material but include all unfinished paid work");
        var old=city;
        Reload();
        Check(Ledger().RemainingCosts()==partial,"a reload cannot duplicate the active invoice");
        Check(Ledger().FireContained,"reload preserves contained fire");
        Check(TownWallDefense.RecoveryAt(old,id,tile)==null && Ledger().Work==2 && Ledger().Funded && Ledger().Outstanding==orders &&
            Ledger().Wall(3)==Post().damage && Ledger().DistrictStage(first)==3,"real map and campaign save preserve invoice, work and damage");
        Check(Tick(25,0)==0 && Tick(25,2,true)==0 && Ledger().Work==2,"paid work cannot advance without workers or during another siege");
        var duration=bill.Seconds-2;
        Check(Tick(100)==duration && Ledger().Outstanding==orders-1 && !Ledger().Funded && Ledger().Work==0 &&
            Ledger().SpentWood==bill.Timber && Ledger().SpentStone==bill.Stone && Ledger().SpentGrain==bill.Grain,
            "prepaid stage finishes once and next stage cannot borrow materials or time");
        Supply(800,800,800);
        Tick(1);
        var next=Ledger().Order;
        int paid=Ledger().SpentWood;
        Loss(other,3);
        Check(!Ledger().FireContained && Ledger().FireSeconds==0 && Ledger().LastSection==other,
            "new damage can ignite another street without corrupting the paid site");
        Check(Ledger().Order.Section==next.Section && Ledger().Work==1 && Ledger().SpentWood==paid,"fresh damage cannot reassign paid labour");
        var outer=Ledger().Wall(3);
        Post().captured_rings_mask=4;
        Post().damage=0;
        Loss(first,2);
        Check(Ledger().Wall(3)==outer && Ledger().Wall(2)!=0,"moving to another ring never erases outer losses");
        TownWallDefense.OnCityTransferred(city);
        Check(Ledger().Wall(3)==outer && Ledger().Wall(2)!=0 && Ledger().Order.Section==next.Section && Ledger().Work==1,
            "change of owner carries the paid works and wreckage");
        Reload();
        var active=Ledger();
        var forecast=active.RemainingCosts();
        int finalWood=active.SpentWood+forecast.Timber,finalStone=active.SpentStone+forecast.Stone,
            finalFood=active.SpentGrain+forecast.Food;
        double finalLabour=active.Labour+forecast.Seconds;
        Tick(100000,3);
        Check(active.RemainingCosts()==(0,0,0,0,0,0d) && active.SpentWood==finalWood &&
            active.SpentStone==finalStone && active.SpentGrain==finalFood && active.Labour==finalLabour,
            "projected invoice matches all charges after renewed damage and a change of owner");
        Check(Ledger()==null && Post().damage==0 && active.Outstanding==0 && active.SpentWood>paid && active.SpentStone>0 &&
            active.SpentGrain>0 && active.Labour>bill.Seconds && Tick(100,3)==0,"full rebuilding takes paid shifts and stops at completion");
        // Old saves store only the packed wall levels. A read has no side effects.
        Post().damage=3UL << (other*2);
        Check(Ledger()==null && Post().recovery==null,"incompatible legacy data is never created by looking at the map");
        Tick(.25);
        Check(Ledger()?.DistrictStage(other)==3 && Ledger().Work>.0,"first simulation step adopts legacy damage");
        TownWallDefense.Sync(city,id,tile,0,0);
        var heritage=Ledger().RemainingCosts();
        Check(heritage==(3,0,12,4,4,131.75d),"heritage conversion drops wall costs, keeps paid residential work");
        Check(TownWallDefense.DamageStages(city,id,tile)==0 && Ledger()?.DistrictStage(other)==3,"demolition cannot erase adjacent ruined homes");
        Tick(100000,3);
        Check(Ledger()==null,"civilian recovery can finish after gates become heritage");
        TownWallDefense.Sync(city,id,tile,3,0,7);
        Loss(first,3);
        var single=Ledger();
        double full=Tick(2000,3);
        Loss(first,3);
        var split=Ledger();
        double pieces=0;
        for(int i=0;i<1000 && Ledger()!=null;++i)pieces+=Tick(.119,3);
        Check(split.Outstanding==0 && Math.Abs(full-pieces)<1e-8 && Math.Abs(single.Labour-split.Labour)<1e-7 &&
            single.SpentWood==split.SpentWood && single.SpentStone==split.SpentStone && single.SpentGrain==split.SpentGrain,
            "fragmenting a work day must not duplicate reservations or create labour");
        Loss(first,1);
        Tick(.1);
        int reserved=Ledger().SpentWood;
        Check(Ledger().FireContained,"the crew secures its current street first");
        Loss(first,2);
        Check(!Ledger().FireContained && Ledger().Funded,"damaging a paid street reopens the incident");
        var reopened=Ledger().RemainingCosts();
        Check(reopened.Homes==2 && reopened.Walls==2 && reopened.Timber==12 && reopened.Stone==14 &&
            reopened.Food==8 && Math.Abs(reopened.Seconds-223.9)<1e-8,
            "fresh damage adds new work without charging the original invoice again");
        Tick(.1);
        Check(Ledger().FireContained && Ledger().SpentWood==reserved && Math.Abs(Ledger().Work-.2)<1e-7,
            "a returning crew secures the same street without billing twice");
        Loss(other,2);
        Tick(4,0,true);
        Loss(first,3);
        int ring=Ledger().LastRing;
        Check(Ledger().IncidentAt(ring,other,out double age,out bool secured) &&
            age==4 && !secured && Ledger().EmergencySite==ring*20+first,
            "new impact cannot extinguish the earlier street");
        Tick(.1);
        Reload();
        Check(Ledger().IncidentAt(ring,other,out age,out secured) && !secured &&
            Math.Abs(age-4.1)<1e-8 && Ledger().EmergencySite==ring*20+other && Ledger().FireContained,
            "the next active street takes precedence after a crew and a reload");
        Tick(70,0,true);
        Check(Ledger().EmergencySite==0 && Ledger().IncidentAt(ring,other,out age,out _) && age>69,
            "after the fire only the smoke remains while work is suspended");
        Loss(other,1);
        Loss(first,2);
        Loss(other,2);
        Check(Ledger().IncidentAt(ring,other,out age,out secured) && !secured && age==0 &&
            Ledger().IncidentAt(ring,first,out age,out secured) && age==0 && !secured,
            "repeated strikes replace the local incident without hiding other fires");
        Tick(150,0,true);
        Check(!Ledger().IncidentAt(ring,other,out _,out _) && !Ledger().IncidentAt(ring,first,out _,out _) &&
            Ledger().HasLoss && Ledger().SpentWood==reserved,"smoke dissipates without deleting damage or spending materials");
        CheckRecoveryFreight();
        Console.WriteLine($"PASS city recovery, material reservations, labour, siege pause, relief freight and save reload ({checks} checks)");
    }
}
