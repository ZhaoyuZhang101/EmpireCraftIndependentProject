using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

public static partial class RulesChecks
{
    public static void TownWallArtillery()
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
        var heavy = Add(foe,Arm.HeavyArtillery,seat+1,seat,16,"reserve");
        var foot = Add(foe,Arm.Infantry,seat+1,seat,60,"reserve");
        var guard = Add(owner,Arm.Infantry,seat,seat,300,"defend");
        long gunId = gun.id, heavyId = heavy.id, footId = foot.id, guardId = guard.id;
        // Months of siege would empty the stores, and a starving garrison loses men and opens the gates (FrontSystem.Siege,
        // see SiegeHungerEnds): every month starts with full stores here, this is about the wall alone.
        void ResolveMonth() { CityPopulationSystem.Get(city).siege_at = -1d; FrontSystem.BeginMonth(world.Month); FrontSystem.EndMonth(); }
        bool Contact(out TownWallContact contact) => TownWallDefense.TryGetContact(city,cityId,seat,out contact);
        bool Volley(out TownWallVolley volley) => TownWallDefense.TryGetLastVolley(city,cityId,seat,out volley);
        ulong Stages() => TownWallDefense.DamageStages(city,cityId,seat);
        void Restore(byte[] bytes)
        {
            world = EmpireSave.Decode(bytes,map); world.Activate();
            city = world.Cities[cityId]; owner = world.Realms[ownerId]; foe = world.Realms[foeId];
            var force = CorpsSystem.Of(foe);
            gun = force.Single(c => c.id == gunId); heavy = force.Single(c => c.id == heavyId);
            foot = force.Single(c => c.id == footId); guard = CorpsSystem.Of(owner).Single(c => c.id == guardId);
        }

        ResolveMonth();
        Check(!Contact(out _) && !Volley(out _) && Stages() == 0,"A peace-time battery cannot fire");
        WorldOps.StartWar(world,foe,owner);
        Check(Contact(out var contact) && !contact.HasAssaultInfantry,"A gun crew alone supplies no assault infantry");
        foot.task = "attack"; foot.zone_id = seat-1; foot.strength = 4;
        Check(Contact(out contact) && contact.Side == 1 && !contact.HasAssaultInfantry,"Infantry approaching another face cannot scale this one");
        foot.zone_id = seat+1; foot.arm = -1;
        Check(Contact(out contact) && contact.HasAssaultInfantry && foot.arm == -1,"Legacy untyped infantry can accompany the real battery without assigning equipment");
        foot.embarked = true;
        Check(Contact(out contact) && !contact.HasAssaultInfantry,"Embarked infantry cannot follow a battery onto the wall");
        foot.embarked = false; foot.arm = (int)Arm.Infantry; foot.strength = 60; foot.task = "reserve";
        PopulationBridge.Before(world);
        byte[] initial = EmpireSave.Encode(world);
        void NoShot(string why, Action prepare)
        {
            Restore(initial);
            prepare();
            FrontSystem.Battles[cityId] = new FrontSystem.BattleView { city_id = cityId, attacker_id = foeId, time = world.Month };
            ResolveMonth();
            Check(!Volley(out _) && Stages() == 0,why);
        }
        NoShot("A different target within the sector does not expose the capital",() => gun.target_zone_id = village);
        NoShot("A battery in another sector cannot bombard this capital",() => gun.sector_city_id = neutral.Capital.Id);
        NoShot("A battery still two cells away cannot bombard even when counted in the field battle",() => gun.zone_id = seat+2);
        NoShot("An embarked battery cannot bombard",() => gun.embarked = true);
        var oldWater = map.Water[seat+1];
        try { NoShot("A battery still at sea cannot bombard",() => map.Water[seat+1] = WaterKind.ShallowOcean); }
        finally { map.Water[seat+1] = oldWater; }
        NoShot("A retreating battery and a stale battle report cannot bombard",() => gun.task = "retreat");
        NoShot("An infantry-only battle cannot bombard",() => gun.arm = (int)Arm.Infantry);
        NoShot("A militia record with a stale gun assignment cannot bombard",() => gun.militia = true);
        NoShot("A dispersed or exhausted battery cannot bombard",() => gun.org = 0);
        NoShot("A battery whose entry direction was never recorded cannot pick a wall",() =>
            { gun.zone_id = seat; gun.previous_zone_id = -1; });
        NoShot("An unfinished enclosure cannot take a volley",() => TownWallDefense.Sync(city,cityId,seat,0,6));
        NoShot("An arrived battery ordered to wait for the larger force cannot bombard",() =>
            { foot.task = "attack"; foot.zone_id = seat+3; });

        Restore(initial);
        foot.task = "attack"; heavy.task = "attack";
        Check(Contact(out contact) && contact.CorpsId == foot.id,"Infantry is the dominant contact in the mixed battle");
        ResolveMonth();
        Check(Volley(out var first) && first.Month == 0 && first.RealmId == foeId && first.Section / 5 == 1 &&
            first.Section % 5 != 2, "Two batteries behind stronger infantry register one real, eastern, non-gate volley in month zero");
        ulong expected = 1UL << (2 * first.Section);
        Check(Stages() == expected && TownWallDefense.DamageStage(city,cityId,seat,first.Section) == 1 &&
            TownWallDefense.DamageStage(city,cityId,seat,20) == 0 && TownWallDefense.DamageStage(city,cityId,seat,-1) == 0,
            "The packed snapshot and single-section reads agree on exactly one changed section");
        for (int frame = 0; frame < 120; frame++)
        {
            Contact(out _); Volley(out _); Stages(); RuralSettlementSystem.FortFactor(city,world.CellAt(seat));
        }
        ResolveMonth();
        Check(Stages() == expected,"Repeated front resolution and near-view reads cannot add another shot in the same month");
        var oldCity = city;
        Restore(EmpireSave.Encode(world));
        Check(Volley(out var loaded) && loaded.Month == first.Month && loaded.RealmId == first.RealmId &&
            loaded.Section == first.Section && Stages() == expected && TownWallDefense.DamageStages(oldCity,cityId,seat) == 0,
            "Offscreen save and reload restore the volley and damage to this world only");
        ResolveMonth();
        Check(Stages() == expected,"Reloading and resolving the original month cannot replay its volley");
        world.Month = 7;
        gun.org = heavy.org = foot.org = guard.org = 100;
        TownWallDefense.Sync(city,cityId,seat,3,0);
        ResolveMonth();
        Check(Stages() == expected*2 && Volley(out loaded) && loaded.Month == 7 && loaded.Section == first.Section,
            "An unmanned built wall takes one more stage after seven skipped months");
        TownWallDefense.Sync(city,cityId,seat,3,6);
        Check(RuralSettlementSystem.FortFactor(city,world.CellAt(seat)) > 1 && Stages() == expected*2,
            "Restaffing keeps both the remaining wall defense and the heavy damage");
        world.Month++;
        ResolveMonth();
        Check(Stages() == expected*3 && Volley(out loaded) && loaded.Month == 8 &&
            RuralSettlementSystem.FortFactor(city,world.CellAt(seat)) == 1 && FrontSystem.Controller(world.CellAt(seat)) == owner,
            "The third successful month opens the same section, removes its defense, and cannot itself capture the city");
        byte[] breached = EmpireSave.Encode(world);
        gun.zone_id = heavy.zone_id = foot.zone_id = seat-1;
        Check(RuralSettlementSystem.FortFactor(city,world.CellAt(seat)) > 1,"Attacking a different face still encounters the intact defense");
        Restore(breached);
        // Tribal wars return captured land after tribute. Use a conquering realm for the ownership comparison.
        foe.SetRegimeType(RegimeType.LvLing);
        foe.GetOrCreate().regime_manually_selected = true;
        foe.LoadRegime();
        gun.task = heavy.task = "reserve";
        foot.zone_id = seat+1; foot.strength = foot.full = 2000; foot.org = guard.org = 100;
        byte[] assault = EmpireSave.Encode(world);
        (float share, int controller, int taken, int leadTile) Push(bool opening)
        {
            Restore(assault);
            if (!opening) { TownWallDefense.Sync(city,cityId,seat,0,0); TownWallDefense.Sync(city,cityId,seat,3,6); }
            world.Month++;
            float realDefenders = guard.strength;
            ResolveMonth();
            var battle = FrontSystem.Battles[cityId];
            Check(battle.attack == 2000 && battle.defend == realDefenders && realDefenders > 0,
                "A wall contributes no extra attacking or defending soldiers");
            return (battle.ratio,FrontSystem.Controller(world.CellAt(seat)).Id,battle.taken,foot.zone_id);
        }
        var intactPush = Push(false); var openPush = Push(true);
        Check(openPush.share > intactPush.share && openPush.controller == foeId && openPush.taken > 0 && openPush.leadTile == seat &&
            intactPush.controller == ownerId && intactPush.leadTile == seat+1,
            $"Winning infantry can advance into the breach while an intact wall still defers the defended seat: intact={intactPush}, breach={openPush}");
        foreach (bool infantryOnOtherFace in new[] { false, true })
        {
            Restore(assault);
            foot.arm = (int)Arm.Artillery; foot.zone_id = seat + 1;
            if (infantryOnOtherFace)
            {
                heavy.arm = (int)Arm.Rifle; heavy.task = "attack"; heavy.zone_id = seat - 1; heavy.org = 100;
            }
            world.Month++;
            ResolveMonth();
            Check(FrontSystem.Battles[cityId].ratio >= .55f && FrontSystem.Controller(world.CellAt(seat)) == owner &&
                foot.zone_id != seat && Volley(out loaded) && loaded.Month == world.Month,
                $"The winning battery can fire but cannot lead a breach assault without infantry on that face (other face infantry {infantryOnOtherFace})");
        }
        Restore(initial);
        heavy.task = "attack"; heavy.zone_id = village-1; heavy.target_zone_id = village;
        ResolveMonth();
        Check(Volley(out first) && TownWallDefense.TryGetLastVolley(city,villageKey,village,out var ruralShot) &&
            ruralShot.Section / 5 == 3 && ruralShot.Month == first.Month &&
            TownWallDefense.DamageStage(city,villageKey,village,ruralShot.Section) == 1 &&
            TownWallDefense.DamageStage(city,cityId,seat,ruralShot.Section) == 0 &&
            TownWallDefense.DamageStages(city,cityId,village) == 0,
            "A capital and an unmanned village in one sector each take their own directional volley");
        WorldOps.FinishWar(world,world.LiveWars[0],WarOutcome.Peace);
        expected = Stages(); world.Month += 12; ResolveMonth();
        Check(Stages() == expected && Volley(out loaded) && loaded.Month == first.Month,"Peace and elapsed years never replay old bombardments");

        Restore(initial);
        gun.zone_id = seat-1;
        for (int month = 0; month < 3; month++)
        {
            world.Month = month; gun.org = guard.org = 100;
            ResolveMonth();
        }
        Check(Volley(out var westernShot) && westernShot.Section / 5 == 3 &&
            TownWallDefense.DamageStage(city,cityId,seat,westernShot.Section) == 3,"The battery opened a western breach");
        gun.zone_id = seat+1; gun.org = guard.org = 100;
        foot.task = "attack"; foot.zone_id = seat-1; foot.strength = 3; foot.org = 100;
        world.Month++;
        ResolveMonth();
        Check(Volley(out var eastShot) && eastShot.Section / 5 == 1 && gun.strength > foot.strength &&
            TownWallDefense.BreachTargets(city,foe,new System.Collections.Generic.List<Cell> { world.CellAt(seat) },
                CorpsSystem.Of(foe))?.Contains(world.CellAt(seat)) == true,
            "The stronger battery fired in the east, while the western infantry can enter the breach in this campaign");
        Check(Contact(out contact) && contact.Side == 3 && contact.CorpsId == foot.id && contact.HasAssaultInfantry &&
            Volley(out loaded) && loaded.Section == eastShot.Section && loaded.Month == eastShot.Month,
            "The near-town contact must show the real western infantry and keep the independent eastern volley");
        var third = world.Realms[neutral.Id];
        WorldOps.StartWar(world,third,owner);
        var westernRifles = Add(third,Arm.Rifle,seat-1,seat,4,"attack");
        foot.task = "retreat";
        Check(Contact(out contact) && contact.Side == 3 && contact.CorpsId == westernRifles.id && contact.RealmId == third.Id &&
            contact.HasAssaultInfantry && Volley(out loaded) && loaded.RealmId == foeId,
            "The breach assault identifies the actual infantry realm even when a different realm owns the battery");
        westernRifles.embarked = true;
        Check(Contact(out contact) && contact.Side == 1 && contact.CorpsId == gun.id && !contact.HasAssaultInfantry,
            "When the western infantry withdraw or embark only the real eastern battery remains");

        Restore(initial);
        ResolveMonth();
        TownWallDefense.Sync(city,cityId,seat,0,0);
        TownWallDefense.Sync(city,cityId,seat,3,0);
        ResolveMonth();
        Check(Stages() == 0,"Demolishing and rebuilding after the volley does not grant another in the same month");
        world.Month++;
        ResolveMonth();
        Check(Volley(out loaded) && loaded.Month == 1 && TownWallDefense.DamageStage(city,cityId,seat,loaded.Section) == 1,
            "The new unstaffed enclosure can be bombarded the following month");
        Restore(initial);
        for (int month = 0; month < 13; month++)
        {
            world.Month = month;
            gun.org = guard.org = 100;
            ResolveMonth();
            int damage = Enumerable.Range(0,20).Sum(s => TownWallDefense.DamageStage(city,cityId,seat,s));
            Check(damage == Math.Min(month + 1,12),"Four non-gate sections on the eastern face absorb at most twelve volleys, month " + month);
        }
        Check(Volley(out loaded) && loaded.Month == 11 && Enumerable.Range(0,20).All(s =>
            TownWallDefense.DamageStage(city,cityId,seat,s) == (s / 5 == 1 && s % 5 != 2 ? 3 : 0)),
            "A fully open face cannot damage a gate, a wall behind the city, or invent another volley");
        world.Month++;
        heavy.task = "attack"; heavy.zone_id = seat-1; heavy.strength = 2; gun.org = heavy.org = guard.org = 100;
        ResolveMonth();
        Check(Volley(out loaded) && loaded.Month == world.Month && loaded.Section / 5 == 3,
            "A second real battery on an intact face can still fire when the first face is entirely open");
        void Retaking(bool contested)
        {
            Restore(initial);
            city.GetOrCreate().OccupiedZoneOwners[village] = foe.Id;
            gun.task = contested ? "attack" : "reserve";
            guard.task = "attack"; guard.zone_id = village - 1; guard.target_zone_id = village; guard.arm = (int)Arm.Artillery;
            ResolveMonth();
        }
        Retaking(false);
        Check(!TownWallDefense.TryGetLastVolley(city,villageKey,village,out _),"An uncontested recovery does not bombard its own village");
        Retaking(true);
        Check(FrontSystem.EngagedLastMonth(guard) && TownWallDefense.TryGetLastVolley(city,villageKey,village,out ruralShot) &&
            ruralShot.RealmId == ownerId && ruralShot.Section / 5 == 3,"A homeland battery in the actual battle can fire on the occupier");
        Console.WriteLine($"PASS campaign artillery and sectional town walls ({checks} checks), garrisoned seat share {intactPush.share:F4} -> {openPush.share:F4}");
    }
}
