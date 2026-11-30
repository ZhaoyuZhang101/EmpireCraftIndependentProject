#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownNightWatchRegression
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate night gate schedule")]
        public static void Run()
        {
            var root = new GameObject("Night watch navigation");
            try
            {
                using var paths = new TownAstarNavigation(root.transform);
                var town = new TownSettlement("夜间城防", Vector2.zero, true);
                town.StartFortifications();
                town.AdvanceFortifications(TownFortifications.TotalWork);
                paths.BindTown(town);
                town.Tick(0, 41.5, 1);
                Require(town.AssignGuard(1, TownGuardRole.Infantry), "Could not assign the wall drill guard.");
                Require(town.SetGateClosed(0, true), "Could not set up a manually locked gate.");
                town.AdvanceGateMotion(2);

                var section = town.FortificationLayout.Sections[TownFortifications.GateSection(1)];
                var occupant = town.People[0];
                occupant.Position = section.Center;
                town.Tick(.05f, 41.9, -1);
                Require(town.IsNight && town.ClosedGateMask == 13 && town.GatePassable(1),
                    "At nightfall only the occupied gate should stay open.");
                Require(town.GateOpening(2) > 0 && !town.GatePassable(2), "A closing gate lost its animated sweep or route block.");
                occupant.Position = town.Depot(0);
                town.Tick(.05f, 41.91, -1);
                town.AdvanceGateMotion(2);
                Require(town.ClosedGateMask == 15 && town.GateOpening(1) == 0, "The shutter did not retry after the doorway cleared.");

                var saved = town.CaptureWork();
                var loaded = new TownSettlement("夜间城防", Vector2.zero, true);
                loaded.RestoreWork(saved);
                loaded.Tick(0, 41.92, -1);
                Require(loaded.ClosedGateMask == 15 && loaded.People.Length == 0,
                    "Reloading at night did not reconstruct scheduled gates without binding residents.");
                loaded.Tick(0, 42.1, 1);
                Require(loaded.ClosedGateMask == 1 && loaded.GatePassable(1), "A dawn reload erased a manually locked gate.");

                Require(town.SetGateClosed(2, false), "Could not manually reopen a night gate.");
                town.Tick(.05f, 41.92, -.5f);
                town.AdvanceGateMotion(2);
                Require(town.ClosedGateMask == 11 && town.GatePassable(2), "The night watch immediately undid a manual order.");
                Require(town.ToggleWallDrill(), "A completed town could not start the wall drill.");
                town.Tick(.05f, 42.1, 1);
                Require(town.ClosedGateMask == 11, "Scheduled gates opened while the wall was under alert.");
                Require(town.ToggleWallDrill(), "The wall drill could not be recalled.");
                town.Tick(.05f, 42.11, 1);
                Require(town.ClosedGateMask == 1 && !town.GatePassable(1), "Dawn did not reopen the scheduled leaves through their motor.");
                town.AdvanceGateMotion(2);
                Require(town.GatePassable(1) && town.GatePassable(2) && town.GatePassable(3), "Opened portals did not restore navigation.");
                paths.UnbindTown(town);
                var solves = paths.ResidentPathsFound;
                town.Tick(0, 42.9, -1);
                Require(town.ClosedGateMask == 15 && town.People.Length == 0 && paths.ResidentPathsFound == solves,
                    "An offscreen settlement failed its next night schedule or requested a resident path.");
                town.Tick(0, 43.1, 1);
                Require(town.ClosedGateMask == 1 && paths.BoundTownCount == 0, "An offscreen settlement failed its dawn schedule.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            CheckSkippedDaylight();
            Debug.Log("PASS town night gate schedule | occupied entry, moving topology, saves, manual orders, alert, offscreen dawn and skipped daylight");
        }

        static void CheckSkippedDaylight()
        {
            var map = new WorldData(64, 32, "night gate clock", TerrainPreset.Continents);
            var site = new TownSite(0, 0, "夜间城防", "城邦", false, 1, default);
            var town = new TownSettlement(site.Name, Vector2.zero, true);
            town.BindWorksite(map, site, -1, 0);
            town.StartFortifications();
            town.AdvanceFortifications(TownFortifications.TotalWork);
            town.Tick(0, 41 + 22d / 24, -.5f);
            Require(town.SetGateClosed(0, false), "Could not manually reopen the first night gate.");
            town.Tick(0, 42 + 4d / 24, -.5f);
            Require(!town.GateClosed(0), "A local midnight erased the manual order in the same night.");
            town.Tick(0, 42 + 22d / 24, -.5f);
            Require(town.GateClosed(0), "A skipped local dawn carried a manual opening into the next night.");
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
#endif
