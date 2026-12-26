using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void CampaignBattles()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        PortedSystems.Reset();
        var world = Start(FlatGenerator.Generate(256, 128, "EE-WARFARE-WORLD", TerrainPreset.Continents, default));
        world.Activate();
        try
        {
            var realms = world.LiveRealms.Where(r => r.Capital != null).Take(2).ToArray();
            var attack = realms[0];
            var defense = realms[1];
            var war = WorldOps.StartWar(world, attack, defense);
            int tile = Enumerable.Range(0, world.Map.Count).First(t => world.Map.Walkable(t) && world.TileCity[t]<0 &&
                Enumerable.Range(0,4).Any(i=>world.Map.Neighbor(t,i)>=0 && world.Map.Walkable(world.Map.Neighbor(t,i))));
            CorpsData Join(Realm realm, long id, int people, string task, float supply)
            {
                var c = new CorpsData { id=id, kingdom_id=realm.Id, home_city_id=realm.Capital.Id, task=task, zone_id=tile,
                    strength=people, full=people, org=90, supply=supply, arm=(int)CorpsArmSystem.Arm.Infantry };
                CorpsSystem.Of(realm).Add(c);
                return c;
            }
            var a=Join(attack, 8901, 840, "attack", 1f);
            var b=Join(defense, 8902, 640, "defend", .28f);
            var day0=world.Month*30;
            var book=world.FieldBattles;
            book.AdvanceTo(world,day0);
            var contact=book.Active.Single(c=>c.AttackerCorps==a && c.DefenderCorps==b);
            var sim=contact.Simulation;
            Check(a.localBattle==sim && b.localBattle==sim && sim.BattleDay==1, "Invisible armies meet once without a Unity camera");
            Check(!Newtonsoft.Json.JsonConvert.SerializeObject(a).Contains("localBattle"), "The transient ownership token is not saved in army data");
            for(int i=0;i<40;i++) book.AdvanceTo(world,day0+.99);
            Check(sim.BattleDay==1 && a.strength==840 && b.strength==640, "Pause and duplicate frames cannot advance or levy losses");
            book.AdvanceTo(world,day0+6);
            Check(sim.BattleDay==7 && sim.Defender.Supply<.3f && sim.Defender.Fatigue>sim.Attacker.Fatigue,
                "Calendar catchup uses actual supply and changes battle readiness");
            Check(a.strength==sim.Attacker.AliveSoldiers && b.strength==sim.Defender.AliveSoldiers && b.strength<640,
                "Campaign strength follows paid losses on the same day");
            byte[] daySeven=EmpireSave.Encode(world);
            Check(BitConverter.ToInt32(daySeven,4)==21,"A live battle is part of the campaign save");
            byte[] legacy=EmpireSave.Encode(world,20);
            Check(BitConverter.ToInt32(legacy,4)==20,"Explicit legacy format remains available");
            int previous=sim.BattleDay;
            float strength=a.strength;
            var field=RtsFieldBattleSim.CreateEeBattle(world,EeBattleTheater.Land,attack,0,a,null,840,defense,0,b,null,640,sim);
            sim.ApplyCk3StateToRtsSim(field);
            book.AdvanceTo(world,day0+12);
            Check(sim.BattleDay==previous && a.strength==strength && sim.ObservedInRts, "Observation owns the battle without accumulating offscreen days");
            var hit=field.Units.First(x=>x.Side==0 && x.IsAlive);
            hit.ApplyDamage(hit.MaxHp*.10f,false,true);
            byte[] observed=EmpireSave.Encode(world);
            Check(sim.ObservedInRts && a.strength==strength && sim.BattleDay==previous,
                "Saving a live encounter leaves the local observer and strategic balance intact");
            sim.ImportFromRtsSim(field);
            contact.Synchronize();
            float remaining=a.strength;
            contact.Synchronize();
            Check(remaining<strength && remaining==a.strength && remaining==sim.Attacker.AliveSoldiers, "RTS losses are paid exactly once");
            int observedDay=sim.BattleDay;
            int observedAlive=sim.Attacker.AliveSoldiers;
            float observedMorale=sim.Attacker.Morale;
            int observedLoss=sim.Attacker.Killed;
            book.AdvanceTo(world,day0+13);
            Check(sim.BattleDay==previous+1,"Closing the view never fast-forwards the time spent observing");
            sim.Defender.Morale=0;
            book.AdvanceTo(world,day0+18);
            Check(sim.IsFinished && sim.AftermathApplied && book.Recent.Contains(contact) && !book.Active.Contains(contact),
                "The numerical battle closes after pursuit without the map layer");
            Check(a.localBattle==null && b.localBattle==null && sim.WinnerSide==0,
                $"Both battle tokens release at one final outcome. Winner {sim.WinnerSide} armies {a.strength}/{b.strength} morale {a.org}/{b.org}");
            Check(sim.Attacker.InitialSoldiers==sim.Attacker.AliveSoldiers+sim.Attacker.Killed+sim.Attacker.Routed+sim.Attacker.Deserters &&
                sim.Defender.InitialSoldiers==sim.Defender.AliveSoldiers+sim.Defender.Killed+sim.Defender.Routed+sim.Defender.Deserters,
                "Killed, routed, deserters and survivors account for both armies");
            var retreatSave=EmpireSave.Encode(world);
            var originalRoute=contact.Retreat;
            Check(originalRoute!=null && !originalRoute.Complete,"A surviving defeated regiment is still withdrawing");
            book.AdvanceTo(world,day0+27);
            Check(b.strength==0 || b.zone_id!=tile && world.Map.Walkable(b.zone_id), "Survivors physically retreat over walkable land without a view");
            int refuge=b.zone_id;
            b.task="defend"; a.task="attack"; a.zone_id=b.zone_id=tile; a.strength=200; b.strength=221; a.org=b.org=80;
            book.AdvanceTo(world,day0+28);
            Check(a.localBattle!=null && a.localBattle!=sim,"A rematch gets fresh state and live manpower");
            // A signed treaty is final. EndWar is only a proposal and may
            // legitimately be rejected by the campaign minimum-duration policy.
            var rematch=book.Active.Single();
            WorldOps.FinishWar(world,war,WarOutcome.Peace);
            Check(rematch.Cancelled && book.Active.Count==0 && !a.InContact && !b.InContact,
                "Signing a treaty unlocks both armies even if the clock is frozen");
            book.AdvanceTo(world,day0+29);
            Check(a.localBattle==null && b.localBattle==null && a.strength==200 && b.strength==221,"Peace cancels encounters immediately without a phantom loss");
            EmpireWorld Load(byte[] bytes)
            {
                var restored=EmpireSave.Decode(bytes,world.Map);
                restored.Activate();
                return restored;
            }
            var first=Load(daySeven);
            var saved=first.FieldBattles.Active.Single().Simulation;
            Check(saved.BattleDay==7 && saved.ReportCount>0 && saved.Report(0).Day==7 && saved.Defender.Supply==.28f &&
                first.FieldBattles.CurrentDay==day0+6 && first.FieldBattles.Active[0].AttackerCorps.strength==strength,
                "Restore date, paid casualties, day reports, readiness and formation identities");
            var runner=new EmpireRunner(first,1010);
            runner.Frame(1010);
            Check(saved.BattleDay==7,"Opening a paused save does not run a battle twice");
            runner.Frame(1011);
            Check(saved.BattleDay==8,"The real calendar resumes at the next battle day");
            first.FieldBattles.AdvanceTo(first,day0+11);
            int loss=saved.Defender.Killed,attackDice=saved.Attacker.DiceRoll,defDice=saved.Defender.DiceRoll;
            float defenseMorale=saved.Defender.Morale;
            var replay=Load(daySeven);
            replay.FieldBattles.AdvanceTo(replay,day0+11);
            var same=replay.FieldBattles.Active.Single().Simulation;
            Check(same.Defender.Killed==loss && same.Defender.Morale==defenseMorale &&
                same.Attacker.DiceRoll==attackDice && same.Defender.DiceRoll==defDice,"Daily combat is deterministic across reload and catch-up");
            var after=Load(observed);
            var live=after.FieldBattles.Active.Single();
            Check(!live.Simulation.ObservedInRts && live.Simulation.Attacker.AliveSoldiers==observedAlive &&
                live.Simulation.Attacker.Killed==observedLoss && live.Simulation.Attacker.Morale==observedMorale &&
                live.Simulation.BattleDay==observedDay && live.AttackerCorps.strength==remaining,
                "Mid-observation save resumes in strategy with the real-time ledger applied once");
            var atPeace=RtsFieldBattleSim.CreateEeBattle(after,EeBattleTheater.Land,
                live.Attacker,0,live.AttackerCorps,null,live.Simulation.Attacker.InitialSoldiers,
                live.Defender,0,live.DefenderCorps,null,live.Simulation.Defender.InitialSoldiers,live.Simulation);
            live.Simulation.ApplyCk3StateToRtsSim(atPeace);
            var front=atPeace.Units.First(x=>x.Side==0 && x.IsAlive);
            front.ApplyDamage(front.MaxHp*.18f,false,true);
            atPeace.Summary(out int survivors,out _,out _,out _,out _,out _);
            Check(survivors<remaining,"The active field incurred losses before the truce");
            WorldOps.FinishWar(after,after.LiveWars.Single(),WarOutcome.Peace);
            Check(live.Cancelled && !live.Simulation.ObservedInRts && live.AttackerCorps.strength==survivors,
                "Peace preserves already observed losses and ends live combat immediately");
            live.Simulation.ImportFromRtsSim(atPeace);
            live.Synchronize();
            after.FieldBattles.AdvanceTo(after,day0+21);
            Check(live.AttackerCorps.strength==survivors && after.FieldBattles.Recent.Count==0,
                "Closing the view after peace never replays damage or declares victory");
            var routed=Load(retreatSave);
            var march=routed.FieldBattles.Retreats.Single();
            Check(march.Path.SequenceEqual(originalRoute.Path) && march.Corps.withdrawal==march &&
                march.Corps.InContact && march.Progress<1,"Recover the retreat route and lock the real regiment");
            routed.FieldBattles.AdvanceTo(routed,day0+27);
            Check(march.Complete && march.Corps.zone_id==refuge && !march.Corps.InContact,"Reload reaches the same refuge");
            var oldWorld=Load(legacy);
            Check(oldWorld.FieldBattles.Active.Count==0 && oldWorld.FieldBattles.Retreats.Count==0 &&
                CorpsSystem.Of(oldWorld.Realms[attack.Id]).Any(x=>x.id==8901 && x.strength==strength),"Pre-battle saves preserve paid strength");
            // Real fleet lists, not a stand-alone simulation. A paused survey,
            // a save and the ordinary monthly loop must all agree on the hulls.
            var left=oldWorld.Realms[attack.Id];
            var right=oldWorld.Realms[defense.Id];
            int ocean=Enumerable.Range(0,oldWorld.Map.Count).First(t=>EeCityMilitarySystem.IsSeaTile(oldWorld.Map,t) &&
                Enumerable.Range(0,4).All(d=>oldWorld.Map.Neighbor(t,d)>=0 &&
                EeCityMilitarySystem.IsSeaTile(oldWorld.Map,oldWorld.Map.Neighbor(t,d))));
            FleetData Launch(Realm owner,long id,int n)
            {
                var fleet=new FleetData { id=id, kingdom_id=owner.Id, home_city_id=owner.Capital.Id,
                    zone_id=ocean, warships=n, transports=3, org=89, task="patrol" };
                NavySystem.Of(owner).Add(fleet);
                return fleet;
            }
            var red=Launch(left,91001,12);
            var blue=Launch(right,91002,14);
            CampaignEncounter FindSea(EmpireWorld game) => game.FieldBattles.Active.Single(
                f=>f.AttackerFleet!=null && f.DefenderFleet!=null && f.AttackerFleet.zone_id==ocean);
            var seaBook=oldWorld.FieldBattles;
            seaBook.Survey(oldWorld);
            var duel=FindSea(oldWorld);
            Check(seaBook.CurrentDay==day0 && red.localBattle==duel.Simulation && blue.localBattle==duel.Simulation,
                "A paused fleet encounter starts on the real calendar and owns both manifests");
            seaBook.AdvanceTo(oldWorld,day0+4);
            int atSave=duel.Simulation.BattleDay;
            byte[] naval=EmpireSave.Encode(oldWorld);
            seaBook.AdvanceTo(oldWorld,day0+8);
            var navy=Load(naval);
            var twin=FindSea(navy);
            Check(twin.Simulation.BattleDay==atSave && twin.AttackerFleet.localBattle==twin.Simulation &&
                twin.DefenderFleet.localBattle==twin.Simulation,"Reload attaches once to each participating fleet");
            navy.FieldBattles.AdvanceTo(navy,day0+8);
            Check(twin.Simulation.Attacker.AliveSoldiers==duel.Simulation.Attacker.AliveSoldiers &&
                twin.Simulation.Defender.Morale==duel.Simulation.Defender.Morale &&
                twin.Simulation.Attacker.DiceRoll==duel.Simulation.Attacker.DiceRoll &&
                twin.AttackerFleet.warships==red.warships && twin.DefenderFleet.warships==blue.warships &&
                twin.AttackerFleet.ee_hulls.SequenceEqual(red.ee_hulls) &&
                twin.DefenderFleet.ee_hulls.SequenceEqual(blue.ee_hulls),"Uninterrupted naval campaign and save replay preserve the same ships, dice and morale");
            var tactical=RtsFieldBattleSim.CreateEeBattle(navy,EeBattleTheater.Naval,twin.Attacker,0,null,twin.AttackerFleet,0,
                twin.Defender,0,null,twin.DefenderFleet,0,twin.Simulation);
            twin.Simulation.ApplyCk3StateToRtsSim(tactical);
            var squadron=tactical.Units.First(u=>u.IsCombatCapable && u.Domain==EeDomain.Sea);
            var hx=squadron.X;
            var hz=squadron.Z;
            squadron.OrderOverride=RtsTacticalOrder.Hold;
            for(int n=0;n<15;n++)tactical.Tick(.05f);
            Check(hx==squadron.X && hz==squadron.Z,"An anchored squadron obeys the hold order");
            squadron.OrderOverride=null;
            for(int n=0;n<170;n++)tactical.Tick(.05f);
            Check(tactical.GroundMarks.Count==0 && !tactical.Deserters.Any(),"Fleets never scatter infantry casualties on water");
            Check(squadron.X!=hx || squadron.Z!=hz,"Releasing hold allows manoeuvre and broadside fire");
            byte[] localSea=EmpireSave.Encode(navy);
            twin.Simulation.ImportFromRtsSim(tactical);
            twin.Synchronize();
            var resumedSea=Load(localSea);
            var recorded=FindSea(resumedSea);
            Check(!recorded.Simulation.ObservedInRts && recorded.AttackerFleet.warships==twin.AttackerFleet.warships &&
                recorded.DefenderFleet.warships==twin.DefenderFleet.warships &&
                recorded.Simulation.Attacker.AliveSoldiers==twin.Simulation.Attacker.AliveSoldiers &&
                recorded.Simulation.Defender.AliveSoldiers==twin.Simulation.Defender.AliveSoldiers,
                "Naval tactical save imports the exact field losses once");
            recorded.Simulation.Defender.Morale=0;
            int beforeMonth=resumedSea.Month;
            EmpireSimulation.Month(resumedSea);
            Check(resumedSea.Month==beforeMonth+1 && resumedSea.FieldBattles.CurrentDay==day0+30 &&
                recorded.Simulation.AftermathApplied && recorded.DefenderFleet.localBattle!=recorded.Simulation,
                "Campaign month end resolves pursuit and releases a defeated fleet without a map layer");
            Console.WriteLine($"Campaign battles: {checks} checks passed");
        }
        finally { EmpireWorld.Current=null; }
    }
}
