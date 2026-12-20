using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void TribalAccords()
    {
        checks=0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(),"Locales","ch.json")); LM.Language="ch";
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        PortedSystems.Reset(); PortedSystems.Enabled=true;
        var map=FlatGenerator.Generate(256,128,"EMPIRE-ARISE",TerrainPreset.Continents,default);
        var w=Start(map);
        var founding=w.Cities.ToDictionary(c=>c,c=>c.Realm);
        Run(w,15);
        var member=founding.Keys.FirstOrDefault(c=>TribalFissionService.OverlordOf(c.Realm)!=null);
        Check(member!=null && founding.All(p=>p.Key.Alive && p.Key.Realm==p.Value),
            "Negotiating a tribe's only seat must leave a member in possession, not transfer it and spawn a replacement tribe");
        Check(member.Realm.Capital==member && member.Realm.Cities.Contains(member) &&
              member.Tiles.All(t=>w.CityAt(t)==member) && PortedSystems.TotalFaults==0,
            "A negotiated confederation must not displace the provincial seat or its district");
        // The map above actually ran negotiations. Exercise the rejection
        // paths separately without relying on another 150-year war sequence.
        var memberLord=TribalFissionService.OverlordOf(member.Realm).CoreKingdom;
        var outsider=w.LiveRealms.First(r=>TribalFissionService.IsTribal(r) && r!=memberLord &&
            TribalFissionService.OverlordOf(r)==null && !r.HasAlliance());
        var clientWar=WorldOps.StartWar(w,outsider,member.Realm,WarKinds.Normal);
        clientWar.GetOrCreate().war_goal=WarGoal.吞并;
        Check(!TribalAccord.IsLastSeatOffer(clientWar,PeaceTable.Offer(clientWar)),
            "A confederate cannot be bartered out of its existing league by the final-seat shortcut");
        PortedSystems.Reset(); PortedSystems.Enabled=true;
        var trial=Start(map);
        var pairs=(from a in trial.LiveRealms from d in trial.LiveRealms
            where a!=d && TribalFissionService.IsTribal(a) && TribalFissionService.IsTribal(d) &&
                TribalWarSystem.Unified(a) && d.Cities.Count==1 && !a.HasAlliance()
            select (a,d)).ToArray();
        var far=pairs.First(pair=>!TribalFissionService.CanOfferUnion(pair.a,pair.d));
        Check(far.a.GetEmpire()==null && far.d.GetEmpire()==null,"A distance quote cannot create an empty league");
        var (winner,loser)=pairs.First(pair=>TribalFissionService.CanOfferUnion(pair.a,pair.d));
        var conflict=WorldOps.StartWar(trial,winner,loser,WarKinds.Normal);
        var data=conflict.GetOrCreate();
        data.war_goal=WarGoal.吞并;
        var offer=PeaceTable.Offer(conflict);
        Check(TribalAccord.IsLastSeatOffer(conflict,offer),"Normal annexation missed the final seat");
        data.scripted_war=true;
        Check(!TribalAccord.IsLastSeatOffer(conflict,offer),"A scenario owns its peace terms");
        data.scripted_war=false;
        data.war_goal=WarGoal.赔款;
        Check(!TribalAccord.IsLastSeatOffer(conflict,offer),"Reparations cannot transfer the final seat");
        data.war_goal=WarGoal.吞并;
        offer.terms[0].by_attacker=true;
        Check(!TribalAccord.IsLastSeatOffer(conflict,offer),"An attacker cannot surrender the other side's capital");
        offer.terms[0].by_attacker=false;
        offer.terms.Add(new PeaceTerm{kind=PeaceTermKind.Vassal,by_attacker=true});
        Check(!TribalAccord.IsLastSeatOffer(conflict,offer),"A negotiated counteroffer must never be rewritten");
        loser.AddMoney(1000);
        int before=loser.GetMoney();
        var basis=new PeaceBasis{ defenderRealm=1000 };
        Check(!TribalAccord.TrySettle(conflict,basis),"A draw cannot coerce a concession");
        basis.attacker.strength=20;
        Check(!TribalAccord.TrySettle(conflict,basis) && conflict.Alive && before==loser.GetMoney() &&
            !loser.IsInEmpire() && TribalFissionService.OverlordOf(loser)==null,
            "An unwilling defender paid, submitted or lost its seat");
        basis.attackerWear.years=basis.defenderWear.years=2000;
        Check(TribalAccord.TrySettle(conflict,basis) && conflict.HasEnded() &&
            loser.GetMoney()==before-(int)(before*.3f) && TribalFissionService.OverlordOf(loser)?.CoreKingdom==winner &&
            loser.Capital.Realm==loser, "Both sides agreed but the one-time concession did not settle cleanly");
        Console.WriteLine($"PASS tribal accord, month={w.Month} retained={founding.Count} member={member.Id} checks={checks}");
        PortedSystems.Reset(); EmpireWorld.Current=null;
    }
}
