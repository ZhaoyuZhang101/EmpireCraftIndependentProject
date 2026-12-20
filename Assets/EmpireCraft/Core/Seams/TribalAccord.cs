using System;
using System.Linq;

namespace EmpireCraft.Core
{
    public static partial class TribalFissionService
    {
        // Quote a union only within the same reach and capacity as Incorporate.
        // Do not create the league or debit a treasury while testing a proposal.
        internal static bool CanOfferUnion(Realm winner, Realm loser)
        {
            if (ModClass.EMPIRE_MANAGER == null || !TribalWarSystem.Unified(winner)) return false;
            var league = LeagueOf(winner);
            if (league != null) return league.CoreKingdom != loser && CanHold(league, loser);
            return !winner.IsInEmpire() &&
                Distance(winner, loser) <= ReachBase + ReachPerStage * Stage(CultureService.GetRealmCulture(winner));
        }
    }

    // Only used for automatic, ordinary war talks. A land transfer of the
    // last seat followed by EnforceOneCity would re-found the same tribe.
    // Explicit treaties, forced truces and partial cessions stay on the table.
    internal static class TribalAccord
    {
        internal static bool IsLastSeatOffer(War war, PeaceDeal offer)
        {
            if (war?.Kind != WarKinds.Normal || !war.Alive || offer?.terms.Count != 1 ||
                WarGoalSystem.Get(war) != WarGoal.吞并 || war.GetOrCreate().scripted_war ||
                UnificationSystem.IsUnificationWar(war)) return false;
            var term = offer.terms[0];
            var defender = war.MainDefender;
            return term.kind == PeaceTermKind.City && !term.by_attacker &&
                defender?.Cities.Count == 1 && defender.Capital?.Key == term.city_id &&
                IndependentTribe(defender) && IndependentTribe(war.MainAttacker);
        }

        static bool IndependentTribe(Realm realm) =>
            TribalFissionService.IsTribal(realm) && TribalFissionService.OverlordOf(realm) == null &&
            FeudalVassalService.GetOverlord(realm) == null && !PuppetStateSystem.IsPuppet(realm);

        internal static bool TrySettle(War war, PeaceBasis basis)
        {
            var winner = war.MainAttacker;
            var loser = war.MainDefender;
            // TrySubmit resolves the first war in which these realms oppose
            // each other. Never settle a different front on its behalf.
            if (basis.attacker.Total <= basis.defender.Total ||
                loser.Wars.FirstOrDefault(w => w.Alive && w.IsInWarWith(winner, loser)) != war) return false;

            // Negotiate the actual outcome. A confederate keeps its seat and
            // pays the ordinary subject price, not same-sphere annexation.
            int cost = PeaceTermRules.MoneyValue(loser, TribalWarSystem.ConcessionGold(loser));
            if (TribalFissionService.CanOfferUnion(winner, loser))
                cost += (int)Math.Round(basis.defenderRealm * PeaceTermRules.VassalShare);
            var (attacker, defender) = PeaceTable.Evaluate(war, new PeaceDeal(), basis);
            if (attacker.Total + cost < 0 || defender.Total - cost < 0) return false;
            return TribalWarSystem.TrySubmit(loser.Capital, winner);
        }
    }
}
