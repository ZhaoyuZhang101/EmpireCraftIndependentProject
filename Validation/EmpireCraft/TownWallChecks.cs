using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // The siege needs three different city seats, a friendly village immediately south
    // and hostile artillery immediately east. Locate a real boundary with that geometry.
    static int TownWallBorderSeat(EmpireWorld world)
    {
        var map = world.Map;
        int Province(int t) => map.NaturalProvinces.ProvinceAt(t);
        return Enumerable.Range(0, map.Count).First(t => t % map.Width > 5 && t % map.Width < map.Width - 6 &&
            t / map.Width > 4 && t / map.Width < map.Height - 4 && Province(t) == Province(t + map.Width) &&
            Province(t + 1) == Province(t + 2) && Province(t + 2) == Province(t + 3) &&
            Province(t) != Province(t + 3) && Province(t - 3) != Province(t) && Province(t - 3) != Province(t + 3) &&
            Enumerable.Range(-3, 7).All(x => Enumerable.Range(-3, 7).All(y => world.Settleable(t + x + y * map.Width))));
    }

    public static void TownWalls()
    {
        checks = 0;
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        var map = FlatGenerator.Generate(128, 64, "TOWN-WALLS", TerrainPreset.Continents, default);
        var w = new EmpireWorld(map, 8192);
        w.Activate();
        int seat = TownWallBorderSeat(w);
        Realm Found(string name, int tile)
        {
            var p = WorldOps.Birth(w, name, Sex.Male, WorldOps.NewClan(w,name), null, null, null, 30);
            return WorldOps.FoundRealmAt(w,name,0x557788,tile,name,p);
        }
        var outsider = Found("西",seat-3);
        var owner = Found("城",seat);
        var foe = Found("东",seat+3);
        var city = owner.Capital;
        var seatCell = w.CellAt(seat);
        var corps = new CorpsData { id=w.TakeRecordId(), kingdom_id=foe.Id, home_city_id=foe.Capital.Id, strength=80, full=80,
            task="attack", sector_city_id=city.Id, zone_id=seat+1, target_zone_id=seat, arm=(int)CorpsArmSystem.Arm.Infantry };
        CorpsSystem.Of(foe).Add(corps);
        bool Contact(out TownWallContact contact) => TownWallDefense.TryGetContact(city,city.Id,seat,out contact);
        Check(!Contact(out _), "An army at peace cannot trigger a wall encounter");
        var war = WorldOps.StartWar(w,foe,owner);
        Check(war != null && Contact(out var hit) && hit.Side==1 && hit.CorpsId==corps.id && hit.RealmId==foe.Id,
            "Arrived eastern attacker must be the city's actual hostile corps");
        int[] offsets = {-w.Width,1,w.Width,-1};
        for (int side=0;side<4;side++)
        {
            corps.zone_id=seat+offsets[side];
            Check(Contact(out hit) && hit.Side==side,"Town gate numbering matches the world grid, side "+side);
        }
        corps.zone_id=seat;
        Check(Contact(out hit) && hit.Side==3,"An army on the seat keeps the side it actually entered");
        var savedMove=Newtonsoft.Json.JsonConvert.DeserializeObject<CorpsData>(Newtonsoft.Json.JsonConvert.SerializeObject(corps));
        var oldMove=Newtonsoft.Json.JsonConvert.DeserializeObject<CorpsData>("{\"zone_id\":7}");
        Check(savedMove.zone_id==seat && savedMove.previous_zone_id==seat-1 && oldMove.zone_id==7 && oldMove.previous_zone_id<0,
              "Save restores the actual approach; a historical position has no invented previous step");
        corps.zone_id=seat+3;
        FrontSystem.Battles[city.Id]=new FrontSystem.BattleView{city_id=city.Id,attacker_id=foe.Id,time=w.Month};
        Check(!Contact(out _),"This month's battle marker cannot keep a departed army in contact");
        corps.zone_id=seat+1;
        corps.arm=(int)CorpsArmSystem.Arm.Fighter; Check(!Contact(out _),"An overflying aircraft cannot become a gate assault");
        corps.arm=-1; Check(Contact(out _) && corps.arm==-1,"A legacy troop can be read without setting or purchasing its equipment");
        corps.arm=(int)CorpsArmSystem.Arm.Infantry;
        corps.sector_city_id=outsider.Capital.Id;
        Check(!Contact(out _),"A nearby force attacking another city is passing through");
        corps.sector_city_id=city.Id;
        corps.target_zone_id=outsider.Capital.Tile;
        Check(!Contact(out _),"The target of the current order must belong to this city");
        corps.target_zone_id=seat;
        corps.embarked=true; Check(!Contact(out _),"An embarked force has not landed");
        corps.embarked=false; corps.task="retreat"; Check(!Contact(out _),"Retreat ends local contact immediately");
        corps.task="attack"; corps.strength=.5f; Check(!Contact(out _),"A destroyed company cannot appear at the walls");
        corps.strength=80;
        var townData=city.GetOrCreate();
        townData.OccupiedZoneOwners[seat+2]=outsider.Id;
        Check(Contact(out _),"An unrelated occupied cell does not hand its unoccupied capital to realm zero");
        townData.OccupiedZoneOwners[seat]=foe.Id;
        Check(!Contact(out _),"The local controller can never be its own attacker");
        var retaker=new CorpsData { id=w.TakeRecordId(),kingdom_id=owner.Id,task="attack",sector_city_id=city.Id,
            strength=10,zone_id=seat-1,target_zone_id=seat };
        CorpsSystem.Of(owner).Add(retaker);
        Check(Contact(out hit) && hit.RealmId==owner.Id && hit.Side==3,
              "A homeland army retaking its occupied seat is hostile to the current controller");
        CorpsSystem.Of(owner).Remove(retaker);
        townData.OccupiedZoneOwners.Clear();
        TownWallDefense.Sync(city,city.Id,seat,1,2);
        Check(RuralSettlementSystem.FortFactor(city,seatCell)==1,"An unfilled duty list cannot defend a wall");
        var holder = new CorpsData { id=w.TakeRecordId(), kingdom_id=owner.Id, home_city_id=city.Id, strength=100, full=100,
            org=100, task="defend", sector_city_id=city.Id, zone_id=seat, target_zone_id=seat, arm=(int)CorpsArmSystem.Arm.Infantry };
        CorpsSystem.Of(owner).Add(holder);
        float first=RuralSettlementSystem.FortFactor(city,seatCell);
        TownWallDefense.Sync(city,city.Id,seat,3,12);
        float maximum=RuralSettlementSystem.FortFactor(city,seatCell);
        TownWallDefense.Sync(city,city.Id,seat,3,6);
        Check(RuralSettlementSystem.FortFactor(city,seatCell)==maximum,"Six sentries exhaust the benefit, extra people do not multiply it");
        Check(first>1 && maximum>first && maximum<=1.30f,"Tier and assigned watch benefit the existing defenders within a cap");
        Check(RuralSettlementSystem.FortFactor(foe.Capital,w.CellAt(foe.Capital.Tile))==1,"Preparedness cannot leak into a different city");
        TownWallDefense.Sync(city,city.Id,seat,0,12);
        Check(RuralSettlementSystem.FortFactor(city,seatCell)==1,"An incomplete enclosure has no wall benefit");
        TownWallDefense.Sync(city,city.Id,seat,3,0);
        Check(RuralSettlementSystem.FortFactor(city,seatCell)==1,"An unstaffed enclosure adds no soldiers");
        TownWallDefense.Sync(city,city.Id,seat,3,12);
        Check(w.CityAt(seat+w.Width)==city,"The nearby village belongs to its seat province");
        var rural = RuralSettlementSystem.Add(seatCell.X,seatCell.Y+1,false,1,false);
        int village=seat+w.Width;
        Check(rural!=null && !TownWallDefense.TryGetContact(city,-rural.id,village,out _),"Nearby village does not inherit an attack on the capital");
        corps.target_zone_id=village;
        Check(!Contact(out _) && TownWallDefense.TryGetContact(city,-rural.id,village,out _),"A village assault has its own exact site");
        TownWallDefense.Sync(city,-rural.id,village,1,1);
        Check(RuralSettlementSystem.FortFactor(city,w.CellAt(village))==1,"A village cannot borrow the same city defenders");
        var ruralWatch = new CorpsData { id=w.TakeRecordId(), kingdom_id=owner.Id, home_city_id=city.Id,
            strength=1, full=1, task="reserve", zone_id=village, arm=(int)CorpsArmSystem.Arm.Infantry };
        CorpsSystem.Of(owner).Add(ruralWatch);
        float ruralFactor=RuralSettlementSystem.FortFactor(city,w.CellAt(village));
        Check(ruralFactor>1 && ruralFactor<maximum,"Separate walls in one administrative city keep separate readiness");
        corps.target_zone_id=seat;
        PopulationBridge.Before(w);
        var packed=EmpireSave.Encode(w);
        (float ratio,float attackLeft,float holdLeft,float recordedDefense) Fight(bool wall, bool visible, bool militia, bool siegeGuns=false)
        {
            var game=EmpireSave.Decode(packed,map); game.Activate();
            var place=game.Cities[city.Id];
            var attack=CorpsSystem.Of(game.Realms[foe.Id]).Single(c=>c.id==corps.id);
            var guard=CorpsSystem.Of(place.Realm).Single(c=>c.id==holder.id);
            if (siegeGuns) attack.arm=(int)CorpsArmSystem.Arm.HeavyArtillery;
            if (militia) guard.task="reserve";
            TownWallDefense.Sync(place,place.Id,seat,wall?3:0,wall?6:0);
            for (int frame=0;visible && frame<120;frame++)
                if (!TownWallDefense.TryGetContact(place,place.Id,seat,out _)) throw new Exception("View lost a present attacker");
            Check(attack.strength==80 && guard.strength==100,"Reading threat cannot produce losses or new troops");
            FrontSystem.EndMonth();
            Check(FrontSystem.Battles.TryGetValue(place.Id,out var battle),"The normal month-end front must resolve this battle");
            return (battle.ratio,attack.strength,guard.strength,battle.defend);
        }
        var unarmed=Fight(false,false,false);
        var distant=Fight(true,false,false);
        var local=Fight(true,true,false);
        Check(distant==local && distant.ratio<unarmed.ratio && distant.attackLeft<unarmed.attackLeft && distant.holdLeft>unarmed.holdLeft &&
              distant.recordedDefense==unarmed.recordedDefense && distant.recordedDefense==100,
              $"Same real roster, different odds and casualties, identical near/far outcome: bare={unarmed}, wall={distant}, near={local}");
        var bareMilitia=Fight(false,false,true);
        var walledMilitia=Fight(true,true,true);
        Check(bareMilitia.recordedDefense>0 && walledMilitia.recordedDefense==bareMilitia.recordedDefense &&
              walledMilitia.ratio<bareMilitia.ratio && walledMilitia.attackLeft<bareMilitia.attackLeft,
              $"Watch supports the existing militia without duplicating its strength: bare={bareMilitia}, wall={walledMilitia}");
        var bareGuns=Fight(false,false,false,true);
        var walledGuns=Fight(true,false,false,true);
        double Odds(float ratio) => (1d - ratio) / ratio;
        Check(Near(Odds(distant.ratio)/Odds(unarmed.ratio),1.18,.001) &&
              Near(Odds(walledGuns.ratio)/Odds(bareGuns.ratio),1.09,.001),
              "The normal breaching rule halves the town's bounded guard advantage");
        var restored=EmpireSave.Decode(packed,map); restored.Activate();
        var again=restored.Cities[city.Id];
        var restoredCorps=CorpsSystem.Of(restored.Realms[foe.Id]).Single(c=>c.id==corps.id);
        Check(RuralSettlementSystem.FortFactor(again,restored.CellAt(seat))==maximum, "The strategic simulation restores the staffed capital");
        restoredCorps.target_zone_id=village;
        Check(RuralSettlementSystem.FortFactor(again,restored.CellAt(village))==ruralFactor,
              "Strategic simulation restores village readiness without creating a visible town");
        restoredCorps.target_zone_id=seat;
        Check(!TownWallDefense.TryGetContact(city,city.Id,seat,out _) && TownWallDefense.TryGetContact(again,again.Id,seat,out _),
              "Another world's city with the same numeric ID has no contact");
        WorldOps.FinishWar(restored,restored.LiveWars[0],WarOutcome.Peace);
        Check(!TownWallDefense.TryGetContact(again,again.Id,seat,out _),"A truce clears contact in the same month");
        Console.WriteLine($"PASS town wall encounters and defense ({checks} checks) | attacker share {unarmed.ratio:F4} -> {distant.ratio:F4}, "
            + $"survivors attack {unarmed.attackLeft:F3} -> {distant.attackLeft:F3}, defense {unarmed.holdLeft:F3} -> {distant.holdLeft:F3}; "
            + $"militia {bareMilitia.recordedDefense:F2} in both cases, ratio {bareMilitia.ratio:F4} -> {walledMilitia.ratio:F4}");
    }
}
