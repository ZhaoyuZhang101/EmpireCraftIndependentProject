using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

public static partial class RulesChecks
{
    public static void SiegeOperations()
    {
        checks = 0;
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        var map = FlatGenerator.Generate(128,64,"TOWN-WALLS",TerrainPreset.Continents,default);
        // Recreate the recorded siege's pre-province political layout. Its exact garrison,
        // terrain and frontage drive the breach comparisons below. New-game fronts have a
        // dedicated province scenario in TownWalls.
        var geography = map.NaturalProvinces;
        map.NaturalProvinces = null;
        var world = new EmpireWorld(map,8192);
        world.Activate();
        int seat = Enumerable.Range(0,map.Count).First(t => t % world.Width > 5 && t % world.Width < world.Width - 6 &&
            t / world.Width > 4 && t / world.Width < world.Height - 4 &&
            Enumerable.Range(-3,7).All(x => Enumerable.Range(-3,7).All(y => world.Settleable(t + x + y * world.Width))));
        Realm Found(string name, int tile)
        {
            var leader = WorldOps.Birth(world,name,Sex.Male,WorldOps.NewClan(world,name),null,null,null,30);
            return WorldOps.FoundRealmAt(world,name,0x557788,tile,name,leader);
        }
        var neutral = Found("西",seat - 3);
        var owner = Found("城",seat);
        var foe = Found("东",seat + 3);
        var city = owner.Capital;
        int village = seat + world.Width;
        WorldOps.ClaimTile(world,city,village);
        WorldOps.ClaimTile(world,foe.Capital,seat + 2);
        WorldOps.ClaimTile(world,foe.Capital,seat + 1);
        map.NaturalProvinces = geography;
        var rural = RuralSettlementSystem.Add(village % world.Width,village / world.Width,false,1,false);
        int villageKey = -rural.id, cityId = city.Id, ownerId = owner.Id, foeId = foe.Id;
        TownWallDefense.Sync(city,cityId,seat,3,6);
        TownWallDefense.Sync(city,villageKey,village,2,0);
        CorpsData Add(Realm realm, Arm arm, int at, int target, int strength, string task)
        {
            var unit = new CorpsData { id = world.TakeRecordId(), kingdom_id = realm.Id, home_city_id = realm.Capital.Id,
                arm = (int)arm, zone_id = at, target_zone_id = target, sector_city_id = city.Id, strength = strength,
                full = strength, org = 100, task = task };
            CorpsSystem.Of(realm).Add(unit);
            return unit;
        }
        var gun = Add(foe,Arm.Artillery,seat+1,seat,24,"attack");
        var guard=Add(owner,Arm.Infantry,seat,seat,200,"defend");
        var foot=Add(foe,Arm.Infantry,seat+1,seat,360,"attack");
        WorldOps.StartWar(world,foe,owner);
        var where=world.CellAt(seat);
        var guns=new System.Collections.Generic.List<CorpsData> {gun};
        var joint=new System.Collections.Generic.List<CorpsData> {gun,foot};
        bool Blocked()=>TownWallDefense.TryInterceptRingCapture(city,foe,where,out _,out _);
        TownWallDefense.Sync(city,city.Id,seat,3,6,7);
        var crew=new System.Collections.Generic.List<TownSoldier>();
        Check(TownWallDefense.BatteryRoll(city,cityId,seat,foeId,1,crew)==24 && crew.Count==2 &&
            crew.All(t=>t.Attacking && t.CorpsId==gun.id && t.Branch==Arm.Artillery) &&
            crew[0].Identity!=crew[1].Identity,"A battery is served by two distinct members of the gun company");
        Check(TownWallDefense.BatteryRoll(city,cityId,seat,foeId,3,crew)==0 && crew.Count==0,"Wrong side cannot staff this battery");
        gun.strength=1;
        Check(TownWallDefense.BatteryRoll(city,cityId,seat,foeId,1,crew)==1 && crew.Count==1,"Single survivor cannot be repeated");
        gun.strength=24;
        foot.task="reserve";
        TownWallDefense.ResolveVolleys(city,guns);
        Check(Blocked() && TownWallDefense.RemainingRingCount(city,city.Id,seat)==3,
            "An unescorted battery cannot enter or capture a ring");
        bool sortie=TownWallDefense.Investment(city,cityId,seat)?.action==SiegeOperation.Sally;
        for (int j=1;j<=2;j++)
        {
            world.Month=j;
            gun.org=100;
            TownWallDefense.ResolveVolleys(city,guns);
            var op=TownWallDefense.Investment(city,cityId,seat);
            if(op?.action==SiegeOperation.Sally)sortie=true;
            float remaining=gun.strength,defenders=guard.strength;
            TownWallDefense.ResolveVolleys(city,guns);
            Check(remaining==gun.strength && defenders==guard.strength,"No repeated payment for the same sortie");
        }
        Check(TownWallDefense.DamageStage(city,city.Id,seat,6)==3 && Blocked() &&
            TownWallDefense.RemainingRingCount(city,city.Id,seat)==3,"Breach without infantry cannot change control");
        foot.task="attack";
        foot.zone_id=seat-1;
        Check(Blocked() && TownWallDefense.RemainingRingCount(city,city.Id,seat)==3,"Wrong face opening");
        foot.zone_id=seat+1;
        Check(Blocked() && TownWallDefense.RemainingRingCount(city,city.Id,seat)==2,"Cross outer ring");
        Check(Blocked() && TownWallDefense.RemainingRingCount(city,city.Id,seat)==2,"No two rings in one month");
        Check(TownWallDefense.DamageStages(city,city.Id,seat)==0,"No borrowed breach on fresh wall");
        // The third shot already produced a breach. Guarantee a raiding window
        // on the fresh inner curtain, then test sustained infantry pressure.
        foot.task="reserve";
        do
        {
            world.Month++;
            TownWallDefense.ResolveVolleys(city,guns);
            sortie|=TownWallDefense.Investment(city,cityId,seat)?.action==SiegeOperation.Sally;
        } while(!sortie && world.Month<5);
        Check(sortie && gun.strength<24 && guard.strength<200,"Exposed battery provokes a real garrison sortie");
        foot.task="attack";
        world.Month++;
        var beforeGun=gun.strength;
        TownWallDefense.ResolveVolleys(city,joint);
        var inner=TownWallDefense.Investment(city,cityId,seat);
        Check(inner.action!=SiegeOperation.Sally && beforeGun==gun.strength && inner.infantry==360,
            "Infantry screen deters sorties without replacing the battery");
        gun.task="reserve";
        int effort=inner.pressure;
        foot.supply=0;
        world.Month++;
        TownWallDefense.ResolveVolleys(city,joint);
        Check(inner.pressure<effort && Blocked(),"A starving assault loses progress and cannot enter");
        foot.supply=1;
        for(int month=0;month<4 && inner.pressure<100;month++)
        {
            world.Month++;
            TownWallDefense.ResolveVolleys(city,joint);
        }
        Check(inner.pressure==100 && Blocked() && TownWallDefense.RemainingRingCount(city,cityId,seat)==1,
            "Supported foot can take an intact ring after sustained ladder work");
        Check(Blocked(),"The same army cannot instantly take the inner keep");
        world.Month++;
        TownWallDefense.ResolveVolleys(city,joint);
        Check(inner.pressure<100 && Blocked(),"Inner keep requires a fresh ladder operation");
        int campaignDay=world.Month;
        var save=EmpireSave.Encode(world);
        var copy=EmpireSave.Decode(save,map);
        copy.Activate();
        var cityCopy=copy.CityByKey(cityId);
        var saved=TownWallDefense.Investment(cityCopy,cityId,seat);
        Check(saved!=null && saved.month==campaignDay && saved.pressure==inner.pressure &&
            TownWallDefense.RemainingRingCount(cityCopy,cityId,seat)==1,"Save restores the current ring and escalade work");
        var foeCopy=copy.RealmByKey(foeId);
        foreach(var c in CorpsSystem.Of(foeCopy)) c.task="reserve";
        copy.Month++;
        TownWallDefense.CloseAbandonedSieges(copy);
        Check(TownWallDefense.RemainingRingCount(cityCopy,cityId,seat)==1,
            "A missed month is still a contested investment");
        copy.Month++;
        TownWallDefense.CloseAbandonedSieges(copy);
        Check(TownWallDefense.RemainingRingCount(cityCopy,cityId,seat)==3 &&
            TownWallDefense.Investment(cityCopy,cityId,seat)==null,
            "The real garrison reoccupies abandoned outer works");
        Check(TownWallDefense.DamageStage(cityCopy,cityId,seat,6)==3,
            "Relief restores control, not free masonry");
        Check(TownWallDefense.TryInterceptRingCapture(cityCopy,foeCopy,copy.CellAt(seat),out _,out _) &&
            TownWallDefense.RemainingRingCount(cityCopy,cityId,seat)==3,
            "War declarations and distant reserves alone cannot occupy a garrisoned fort");
        Console.WriteLine($"Siege operations: {checks} checks passed");
    }
}
