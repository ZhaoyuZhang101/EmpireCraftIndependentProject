#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownWallGarrisonRegression
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate walkable wall garrisons")]
        public static void Run()
        {
            var root = new GameObject("Wall garrison navigation");
            try
            {
                using var paths = new TownAstarNavigation(root.transform);
                foreach (bool village in new[] { false, true })
                {
                    var town = new TownSettlement("城防测试", Vector2.zero, true, village);
                    paths.BindTown(town);
                    try { Check(town, paths); }
                    finally { paths.UnbindTown(town); }
                }
                Debug.Log("PASS wall garrisons | city and village, day/night, 32 directed stations, closed gates, " +
                    "mid-stair save, occupied mixed-tier works, rehearsal and withdrawal, A* budget and offscreen release");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void Check(TownSettlement town, TownAstarNavigation paths)
        {
            Require(town.AssignGuard(0, TownGuardRole.Infantry), "Could not assign an infantry guard");
            var guard = town.People[0];
            bool climbed = false, descended = false;
            float sun = 1f;
            void Step()
            {
                float last = guard.WallHeight;
                Vector2 pos = guard.Position;
                paths.BeginResidentFrame(2);
                town.Tick(.08f, 42, sun);
                float delta = guard.WallHeight - last;
                Require(Mathf.Abs(delta) < .15f && (guard.Position - pos).magnitude < .23f, "Watch teleported");
                Require(paths.ResidentRequestsThisFrame <= 2, "Exceeded district path budget");
                climbed |= delta > .005f; descended |= delta < -.005f;
            }
            void Until(Func<bool> condition, string label)
            {
                for (int i = 0; i < 1600 && !condition(); i++) Step();
                Require(condition(), label + $" (at {guard.Position}, wall {guard.WallSide}/{guard.WallSlot}, {guard.Task}, {town.Describe(guard)})");
            }

            Until(() => guard.AtPost, "Ground watch before completion");
            Require(!guard.OnWallWalk && !town.ToggleWallDrill() && !town.OrderWallPost(0, 0), "Unbuilt wall allowed an order");
            town.StartFortifications();
            town.AdvanceFortifications(TownFortifications.TotalWork);
            for (int i = 0; i < 4; i++) Require(town.SetGateClosed(i, true), "Could not close test gate");
            town.AdvanceGateMotion(2);
            for (int side = 0; side < TownFortifications.Sides; side++)
            for (int slot = 0; slot < TownWallWalk.SlotsPerSide; slot++)
            {
                int section = TownWallWalk.PostSection(side, slot);
                Require(town.OrderWallPost(0, section), "Rejected completed walkable section " + section);
                if (side == 0 && slot == 0)
                {
                    Until(() => guard.WallHeight > .4f && guard.WallHeight < 2.3f && !guard.AtPost, "Never ascended the actual stair");
                    var payload = town.CaptureWork();
                    Require(payload[3] == 0x35, "Missing elevated save");
                    Vector2 savedPosition = guard.Position;
                    float savedHeight = guard.WallHeight;
                    town.RestoreWork(payload);
                    guard = town.People[0];
                    Require((guard.Position - savedPosition).sqrMagnitude < .00001f && Mathf.Abs(guard.WallHeight - savedHeight) < .001f &&
                        payload.SequenceEqual(town.CaptureWork()), "Reload moved the infantry off its stair");
                    Require(town.TryUpgradeFortifications(), "Cannot start tier 2");
                    town.AdvanceFortifications(TownFortifications.TierTwoWork * .42f);
                }
                Until(() => guard.AtPost && guard.WallSide == side && guard.WallSlot == slot, "Failed wall station " + section);
                Require(Mathf.Abs(guard.WallHeight - TownWallWalk.DeckHeight(town.Village)) < .002f &&
                    guard.WallGuardSection == section && !guard.WallFighting, "Not standing on the completed deck");
            }
            Require(climbed && descended && town.ClosedGateMask == 15 && !town.DoorwayOccupied(3), "Stair traversal or gate clearance failed");
            Require(town.ToggleWallDrill() && town.WallDrillActive && !guard.WallFighting, "Could not start a peaceful drill");
            Until(() => guard.WallFighting, "No engagement at the parapet");
            float phase = guard.WallStrikePhase;
            Step(); Step();
            Require(Mathf.Abs(guard.WallStrikePhase - phase) > .01f && town.WallContactSide == guard.WallSide, "Frozen combat pose");
            Require(town.ToggleWallDrill(), "Cannot dismiss drill");
            Step();
            Require(!guard.WallFighting && !town.WallContactActive, "Continued fighting after recall");
            sun = -1;
            Until(() => guard.Sleeping, "Off-duty infantry did not descend and return home");
            Require(!guard.OnWallWalk && guard.WallHeight == 0 && guard.OrderedWallSection >= 0, "Shift change lost the order or height");
            sun = 1;
            Until(() => guard.AtPost && guard.OnWallWalk, "Day watch did not resume on its assigned wall");
            string name = guard.Name;
            Require(town.AssignGuard(0, TownGuardRole.Civilian), "Cannot relieve a guard on the wall");
            Step();
            Require(guard.WallHeight > .3f && !guard.WallFighting && guard.Name == name, "Retirement dropped the guard through the wall");
            Until(() => !guard.OnWallWalk, "Civilian could not descend");
            Require(guard.GuardRole == TownGuardRole.Civilian && guard.WallHeight == 0 && guard.OrderedWallSection == -1, "Invalid civilian role on return");
            paths.UnbindTown(town);
            int solves = paths.ResidentPathsFound;
            town.Tick(.1f, 43, 1);
            Require(paths.BoundTownCount == 0 && solves == paths.ResidentPathsFound && town.People.Length == 0 && !town.WallContactActive,
                "The far settlement kept local combat or pathfinding alive");
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
#endif
