using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

public static partial class RulesChecks
{
    public static void TownGarrisonDuty()
    {
        checks=0;
        GameData.Folder=DataFolder();RuleData.Load();WorldLaws.Reset();
        var map=FlatGenerator.Generate(128,64,"TOWN-WALLS",TerrainPreset.Continents,default);
        var world=new EmpireWorld(map,8192);
        world.Activate();
        int seat=TownWallBorderSeat(world);
        Realm Found(string name,int tile)
        {
            var leader=WorldOps.Birth(world,name,Sex.Male,WorldOps.NewClan(world,name),null,null,null,30);
            return WorldOps.FoundRealmAt(world,name,0x557788,tile,name,leader);
        }
        var owner=Found("城",seat);
        var enemy=Found("东",seat+3);
        var city=owner.Capital;
        var cell=world.CellAt(seat);
        var campaign=WorldOps.StartWar(world,enemy,owner);
        CorpsData Company(Realm side,int serial,int strength,Arm arm,string task,int tile)
        {
            var unit=new CorpsData{id=world.TakeRecordId(),serial=serial,strength=strength,full=strength,
                kingdom_id=side.Id,home_city_id=side.Capital.Id,zone_id=tile,arm=(int)arm,task=task,
                target_zone_id=task=="reserve"?-1:seat,sector_city_id=task=="reserve"?-1:city.Id};
            CorpsSystem.Of(side).Add(unit);
            return unit;
        }
        var battery=Company(enemy,2,90,Arm.Artillery,"attack",seat+1);
        var attack=Company(enemy,3,3,Arm.Infantry,"attack",seat+1);
        world.Ledger.City(city.Id).Garrison=79;
        TownWallDefense.Sync(city,city.Id,seat,3,12);
        float Factor()=>RuralSettlementSystem.FortFactor(city,cell);
        Check(campaign!=null && Factor()==1 && CorpsSystem.HomeMuster(city,Arm.Infantry)==0,
            "A payroll estimate and an unfilled watch must not put a single soldier at an empty gate");
        var tower=BuildingInteriorBuilder.Build(world,city,3,BuildingInteriorKind.Watchtower,
            "望楼","Huaxia","Huaxia",null,new[]{new BuildingLocalCandidate{LocalId=8,Name="木匠",Trade="木匠"}},false);
        Check(tower.Occupants.Count==0,"An empty tower must not dress a carpenter or an invented resident as a soldier");
        var session=CK3CourtEventEngine.OpenSession(world,owner,"Huaxia","Huaxia");
        Check(session.Guards.Count==0 && session.Courtiers.All(c=>!c.IsMilitary),
            "No imperial guards or military uniforms from missing appointments");
        var guard=Company(owner,17,8,Arm.Infantry,"reserve",seat);
        guard.phantom=.25f;
        Check(CorpsSystem.HomeMuster(city,Arm.Infantry)==6 && Near(Factor(),1.18,.0001),
            "Only six real infantry of eight payroll entries can staff these walls");
        bool Busy(TownSoldier soldier)=>soldier.Slot<=1;
        session.RefreshGuards(Busy);
        Check(session.Guards.Count==2 && session.Guards.All(g=>g.CorpsId==guard.id && g.Slot>=2),
            "The royal escort uses real soldiers outside gate duty");
        bool Claimed(TownSoldier soldier)=>Busy(soldier) || session.Guards.Any(g=>g.Identity==soldier.Identity);
        Check(BuildingInteriorBuilder.RefreshWatch(tower,Claimed) && tower.Occupants.Count==2 &&
            tower.Occupants.All(x=>x.Soldier is TownSoldier s && s.Slot>=4 && s.CorpsId==guard.id) &&
            !BuildingInteriorBuilder.RefreshWatch(tower,Claimed),"Only the two unallocated troops can use the tower");
        guard.zone_id=seat+1;
        session.RefreshGuards(Busy);
        Check(session.Guards.Count==0 && BuildingInteriorBuilder.RefreshWatch(tower) && tower.Occupants.Count==0,
            "An open tower and court lose a redeployed unit");
        Check(CorpsSystem.HomeMuster(city,Arm.Infantry)==0 && Factor()==1,"A departed guard must leave the wall");
        guard.zone_id=seat;
        guard.task="march";
        Check(CorpsSystem.HomeMuster(city,Arm.Infantry)==0 && Factor()==1,"Marching while still on the seat");
        guard.task="defend";guard.sector_city_id=city.Id;guard.target_zone_id=seat;
        CorpsSystem.Casualties(guard,5);
        Check(CorpsSystem.HomeMuster(city,Arm.Infantry)==2 && Near(Factor(),1.06,.0001),
            "Five battle deaths leave two effective guards, not the old six-man benefit");
        var roster=new List<TownSoldier>();
        int Count()=>TownWallDefense.PresentInfantry(city,city.Id,seat,roster);
        Check(Count()==2 && roster[0].CorpsId==guard.id && roster[0].Serial==17 &&
            roster[1].Slot==1 && roster[0].Present==2 && roster[0].Identity!=roster[1].Identity,
            "Every post identifies a distinct remaining slot in the field roll");
        var first=roster[0].Identity;
        void Absent(string reason)=>Check(Count()==0 && roster.Count==0 && Factor()==1,reason);
        guard.embarked=true;Absent("No disembarkation by looking at the gate");guard.embarked=false;
        guard.org=0;Absent("Broken formation");guard.org=100;
        guard.task="retreat";Absent("Retreat");guard.task="defend";
        guard.target_zone_id=seat-1;Absent("Redeployment order");guard.target_zone_id=seat;
        guard.refusing=true;Absent("Refusing duty");guard.refusing=false;
        guard.arm=(int)Arm.Archer;Absent("No double use of specialist troops");guard.arm=(int)Arm.Infantry;
        guard.zone_id=seat+1;Absent("Field deployment");guard.zone_id=seat;
        Check(Count()==2 && roster[0].Identity==first,"Returning formation keeps its own roll");
        var assailants=new List<TownSoldier>();
        int Enemy()=>TownWallDefense.AssaultRoll(city,city.Id,seat,enemy.Id,1,assailants);
        Check(TownWallDefense.TryGetContact(city,city.Id,seat,out var hit) && hit.CorpsId==battery.id &&
            hit.HasAssaultInfantry && Enemy()==3 && assailants.All(p=>p.CorpsId==attack.id && p.Attacking),
            "A larger battery never supplies the identities of its escort");
        attack.zone_id=seat-1;
        Check(Enemy()==0 && assailants.Count==0,"Different wall face");
        attack.zone_id=seat+1;
        CorpsSystem.Casualties(attack,2);
        Check(Enemy()==1 && assailants.Count==1 && assailants[0].Present==1,"A single surviving attacker");
        long guardId=guard.id;
        PopulationBridge.Before(world);
        // A live mod save also runs a migration and serializes unrelated
        // managers. Compare the complete military data, random stream and
        // deterministic base-world books without invoking those managers.
        string Military()=>Newtonsoft.Json.JsonConvert.SerializeObject(new {
            owner=CorpsSystem.Of(owner),enemy=CorpsSystem.Of(enemy),
            posts=city.GetOrCreate().town_wall_posts,stability=city.GetOrCreate().stability });
        var before=Military();
        var books=EmpireSave.Encode(world,7);
        ulong stream=EcRandom.State;
        for(int f=0;f<120;f++){Count();Enemy();Factor();}
        Check(stream==EcRandom.State && before==Military() && books.SequenceEqual(EmpireSave.Encode(world,7)),
            "A visible watch must not write campaign state");
        byte[] packed=EmpireSave.Encode(world);
        var restored=EmpireSave.Decode(packed,map);restored.Activate();
        Check(Count()==0 && Enemy()==0,"The old world must release its roll");
        var town=restored.Cities[city.Id];
        Check(TownWallDefense.PresentInfantry(town,town.Id,seat,roster)==2 && roster[0].Identity==first &&
            roster[0].CorpsId==guardId,"The same military slot is present after a save and reload");
        var savedGuard=CorpsSystem.Of(town.Realm).Single(c=>c.id==guard.id);
        CorpsSystem.Casualties(savedGuard,savedGuard.strength);
        Check(TownWallDefense.PresentInfantry(town,town.Id,seat,roster)==0 && roster.Count==0 &&
            RuralSettlementSystem.FortFactor(town,restored.CellAt(seat))==1,"No guard or wall bonus after the last combat death");
        if(CorpsSystem.NoMilitaryUnits)
        {
            var state=town.GetOrCreate().stability??=new CityStabilityData();
            state.virtual_garrison=4.75f;
            Check(TownWallDefense.PresentInfantry(town,town.Id,seat,roster,2)==4 && roster.Count==2 &&
                roster[0].Register==TownSoldier.Source.CityGuard && roster[0].Present==4,
                "A city contingent has four whole soldiers, never the separate payroll estimate");
            state.virtual_garrison=0;
        }
        Console.WriteLine($"PASS gate roster ({checks} checks)");
    }
}
