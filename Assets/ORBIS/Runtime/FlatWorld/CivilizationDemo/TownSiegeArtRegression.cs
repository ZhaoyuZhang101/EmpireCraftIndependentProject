#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownSiegeArtRegression
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate breach encounters and siege cues")]
        public static void Run()
        {
            Check();
            Debug.Log("PASS siege view cues | observed new volley once, reentry/restore, flight and impact, genuine breach crossing and separated interceptors");
        }

        internal static void Check()
        {
            var cue = new TownVolleyCue();
            Require(!cue.Observe(12) && !cue.Observe(12), "Entering an old volley replayed it");
            Require(cue.Observe(13) && !cue.Observe(13), "A new strategic volley did not produce exactly one cue");
            Require(!cue.Observe(5) && !cue.Observe(5) && cue.Observe(6), "Restoring an earlier campaign volley replayed it");
            cue.Reset();
            Require(!cue.Observe(30) && !cue.Observe(30), "Returning from regional view replayed an unseen volley");
            Require(TownVolleyCue.Phase(.3f) == 1 && TownVolleyCue.Phase(.83f) == 2 &&
                TownVolleyCue.Phase(1.10f) == 3 && TownVolleyCue.Phase(1.50f) == 4 && TownVolleyCue.Phase(3) == 0, "Siege cue sequence");
            foreach (bool village in new[] { false, true })
            for (byte plan = 0; plan < 3; plan++)
            {
                var town = new TownSettlement("缺口路径", Vector2.zero, true, village);
                town.RestoreLayout(true, plan);
                for (int s = 0; s < TownFortifications.SectionCount; s++)
                {
                    var opening = town.FortificationLayout.BreachPoint(s, 0);
                    var section = town.FortificationLayout.Sections[s];
                    var start = opening - section.Inward * 2;
                    var inside = opening + section.Inward;
                    Require(TownBreachApproach.CrossesOpening(town, s, start, new[] { opening, inside }), "Valid route across a breach");
                    var bypass = section.Tangent * 4;
                    Require(!TownBreachApproach.CrossesOpening(town, s, start,
                        new[] { start + bypass, inside + bypass, inside }), "A path around a solid wall counted as entering its breach");
                    var a = TownBreachApproach.GuardPoint(town, s, 0);
                    var b = TownBreachApproach.GuardPoint(town, s, 1);
                    Require((a-b).sqrMagnitude > .18f, "Ground interceptors overlapped");
                    foreach (var q in new[] { a, b })
                        foreach (var lot in town.Lots)
                            Require(!TownAstarNavigation.Footprint(lot).Contains(q), "A guard was sent inside a building");
                }
            }
        }

        static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    }
}
#endif
