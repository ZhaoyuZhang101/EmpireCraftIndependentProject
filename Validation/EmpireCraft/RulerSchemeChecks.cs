using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // A ruler's own diplomacy: calling off a war that has stalled, and leaving an alliance that has outgrown the world.
    public static void RulerSchemes()
    {
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var map = FlatGenerator.Generate(256, 128, "RULER-SCHEMES", TerrainPreset.Continents, default);
        var w = EmpireRunner.Open(map, 4242);
        EmpireSimulation.Month(w);
        // By default the world allows no ordinary alliances (the rule dissolves them, also while saving): this check is about them.
        WorldLaws.BanVanillaAlliance.Enabled = false;
        try { SchemesOfRulers(w); } finally { WorldLaws.Reset(); }
    }

    static void SchemesOfRulers(EmpireWorld w)
    {
        foreach (string id in new[] { DiplomacySchemes.OfferPeace, DiplomacySchemes.LeaveAlliance, MemberWarAid.RequestPlot, MemberWarAid.NeighbourPlot, MemberWarAid.CenterPlot })
            Check(PlotKinds.Library.get(id) != null, "the decision " + id + " is registered");

        // An alliance of the three strongest, the first two first; a fourth realm comes in later.
        var order = w.LiveRealms.Where(r => r.Alive && r.Ruler != null && !r.IsInEmpire()).OrderByDescending(r => r.power).ToList();
        Realm first = order[0], second = order[1], late = order[2], outsider = order[3];
        foreach (var war in w.LiveWars.ToList()) WorldOps.EndWar(w, war, WarOutcome.Peace);
        foreach (var old in w.Alliances.Where(a => a.Alive).ToList()) WorldOps.DissolveAlliance(w, old);
        FrameClock.Step();
        var ranked = w.LiveRealms.OrderByDescending(r => r.power).ToList();
        Check(ranked[0].isSupreme() && !ranked[0].isSecondBest() && ranked[1].isSecondBest() && w.LiveRealms.Count(r => r.isSupreme() || r.isSecondBest()) == 2,
            "exactly one realm is the strongest and one the next");
        Check(BitConverter.ToInt32(EmpireSave.Encode(w), 4) < 19, "a world where no alliance has grown keeps its older save layout");
        var pact = WorldOps.FormAlliance(w, first, second, "天下盟");
        Check(pact.LastJoinedMonth == w.Month && pact.getAge() == 0, "a new alliance counts from its founding");
        int founded = w.Month;
        w.Month += 30;
        WorldOps.JoinAlliance(w, pact, late);
        Check(pact.FoundedMonth == founded && pact.LastJoinedMonth == w.Month && pact.getAge() == 2, "a later member moves the date it last grew, not its age");
        var bytes = EmpireSave.Encode(w);
        var loaded = EmpireSave.Decode(bytes, w.Map);
        Check(loaded.Alliances[pact.Id].LastJoinedMonth == pact.LastJoinedMonth && loaded.Alliances[pact.Id].FoundedMonth == founded &&
            EmpireSave.Encode(loaded).SequenceEqual(bytes), "the save keeps when an alliance last grew");
        w.Activate();

        // The rest of the world is let into the alliance until it holds twice the strength of everyone outside.
        foreach (var r in ranked.Skip(3))
        {
            if (w.LiveRealms.Where(o => o.Alliance != pact).Sum(o => o.power) * 2f <= pact.power) break;
            if (r != outsider && r != late && r.Alliance == null && !pact.Members.Any(r.IsAtWarWith)) WorldOps.JoinAlliance(w, pact, r);
        }
        var leaver = w.LiveRealms.First(r => r.isSupreme());
        Check(Raise(leaver, DiplomacySchemes.LeaveAlliance) == null, "nobody leaves an alliance that grew within the last ten years");
        w.Month += 121;
        FrameClock.Step();
        Check(pact.Alive && Raise(leaver, DiplomacySchemes.LeaveAlliance) != null, "the strongest realm may leave an alliance that outweighs the rest of the world");
        Settle(w, () => leaver.Alliance != pact);
        Check(leaver.Alliance != pact, "the decision is carried through and the realm leaves");

        // A war of aggression that has come to nothing for twelve years is called off by its attacker.
        foreach (var war in w.LiveWars.ToList()) WorldOps.EndWar(w, war, WarOutcome.Peace);
        foreach (var old in w.Alliances.Where(a => a.Alive).ToList()) WorldOps.DissolveAlliance(w, old);
        var weak = w.LiveRealms.Where(r => r != leaver && r.Ruler != null && !r.IsInEmpire()).OrderBy(r => r.Warriors()).First();
        var quarrel = w.StartWar(leaver, weak, WarKinds.Normal);
        Check(quarrel != null && Raise(leaver, DiplomacySchemes.OfferPeace) == null, "a fresh war is fought on");
        w.Month += 145;
        FrameClock.Step();
        var offer = Raise(leaver, DiplomacySchemes.OfferPeace);
        Check(offer != null, "a war stalled for twelve years may be called off (strength " + leaver.Warriors() + " to " + weak.Warriors() + ")");
        Settle(w, () => !quarrel.Alive);
        Check(!quarrel.Alive && !leaver.IsAtWarWith(weak), "the decision is carried through and the two are at peace");
        // This host calls the war-goal system monthly. An unrelated number of
        // calls in a previous world must never delay a pending settlement.
        var terms = new WarSettlementData { started_at = GameClock.Now, loser_id = weak.Key, lead_id = leaver.Key };
        var docket = weak.GetOrCreate().settlements ??= new System.Collections.Generic.List<WarSettlementData>();
        docket.Add(terms);
        WarSettlement.ResetWorldState();
        WarSettlement.Tick();
        Check(terms.stage == 0 && WarSettlement.All().Contains(terms), "terms stay open in the ceasefire month");
        w.Month++;
        WarSettlement.Tick();
        Check(terms.stage == 1 && docket.Contains(terms), "terms are ruled on in the next month");
        WarSettlement.ResetWorldState();
        w.Month++;
        WarSettlement.Tick();
        Check(!docket.Contains(terms) && !WarSettlement.All().Contains(terms), "terms take effect in month two after reindexing");
        Check(PortedSystems.TotalFaults == 0, "no system failed");
        Console.WriteLine("Ruler schemes: stalled war called off, outgrown alliance left, alliance dates saved.");
    }

    static DecisionCase Raise(Realm realm, string id)
    {
        var ruler = realm.RulerPerson();
        var busy = DecisionSystem.OfPerson(ruler.Id);
        if (busy != null) DecisionSystem.Cancel(busy, quiet: true);
        return DecisionSystem.Start(ruler, id, forced: false, check: true);
    }

    // The decisions' own steps, without the rest of the world moving on.
    static void Settle(EmpireWorld w, Func<bool> done)
    {
        for (int month = 0; month < 48 && !done(); month++)
        {
            w.Month++;
            for (int slice = 0; slice < 4; slice++) { FrameClock.Step(); DecisionSystem.Tick(); }
        }
    }
}
