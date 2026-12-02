using System;

namespace EmpireCraft.Core
{
    public sealed partial class Ck3BattleSide
    {
        public int AliveWarships
        {
            get
            {
                int total = 0;
                foreach (var regiment in Regiments) total += regiment.SurvivingHulls;
                return total;
            }
        }

        public void SynchronizeFleet(FleetData fleet)
        {
            if (fleet == null || !IsNavalForce) return;
            foreach (var regiment in Regiments)
            {
                if (regiment.EeSpec.Domain != EeDomain.Sea) continue;
                int losses = regiment.RawUnits - regiment.SurvivingHulls;
                int delta = losses - regiment.ReportedHullLosses;
                if (delta <= 0) continue;
                int design = (int)regiment.EeSpec.Id;
                // The original roster records only the ships present at contact. Preserve later commissions.
                int sunk = Math.Min(fleet.ee_hulls[design], delta);
                fleet.ee_hulls[design] -= sunk;
                fleet.warships -= sunk;
                regiment.ReportedHullLosses = losses;
            }
            fleet.org = Math.Clamp(Morale, 0f, 100f);
        }
    }

    public sealed partial class Ck3BattleSimulation
    {
        public bool AftermathApplied { get; private set; }

        public bool TryClaimFleets(FleetData attack, FleetData defense)
        {
            if (IsFinished || !Available(attack) || !Available(defense)) return false;
            if (attack != null) attack.localBattle = this;
            if (defense != null) defense.localBattle = this;
            return true;

            bool Available(FleetData fleet) => fleet == null ||
                (fleet.task != "retreat" && fleet.warships > 0 && (fleet.localBattle == null || fleet.localBattle == this));
        }

        public void ReleaseFleets(FleetData attack, FleetData defense)
        {
            if (attack?.localBattle == this) attack.localBattle = null;
            if (defense?.localBattle == this) defense.localBattle = null;
        }

        public bool ApplyCampaignOutcome(CorpsData attack, FleetData attackFleet, CorpsData defense, FleetData defenseFleet)
        {
            if (!IsFinished || WinnerSide < 0 || AftermathApplied) return false;
            var loser = WinnerSide == 0 ? defense : attack;
            var losingFleet = WinnerSide == 0 ? defenseFleet : attackFleet;
            if (loser != null) loser.task = "retreat";
            if (losingFleet != null) losingFleet.task = "retreat";
            ReleaseFleets(attackFleet, defenseFleet);
            AftermathApplied = true;
            return true;
        }
    }
}
