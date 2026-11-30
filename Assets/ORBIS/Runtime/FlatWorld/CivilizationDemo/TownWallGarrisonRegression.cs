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
                foreach (byte plan in new byte[] { 1, 2 })
                {
                    var town = new TownSettlement("城防测试", Vector2.zero, true, village);
                    town.RestoreLayout(true, plan);
                    town.Restart();
                    paths.BindTown(town);
                    try { Check(town, paths); }
                    finally { paths.UnbindTown(town); }
                }
                Debug.Log("PASS wall garrisons | both zoned city and village layouts, day/night, 64 directed stations, closed gates, " +
                    "V5 wall posts, V6 mid-stair households, damaged-save rollback, occupied mixed-tier works, " +
                    "rehearsal and withdrawal, A* budget and offscreen release");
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
                    guard = CheckWallSaves(town, guard);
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

        static TownSettlement.Resident CheckWallSaves(TownSettlement town, TownSettlement.Resident guard)
        {
            Vector2 savedPosition = guard.Position;
            float savedHeight = guard.WallHeight, savedProgress = guard.WallProgress;
            guard.Health = 73; guard.Nutrition = 81; guard.Satiety = 62;
            const int streetId = TownSettlement.MaxCrew;
            town.RegisterStreetResident(streetId, "周禾", 32, false, "仓吏");
            var current = town.CaptureWork();
            Require(BitConverter.ToInt32(current, 0) == 0x36574E54, "Wall and household data must select TNW6");

            var old = LegacyWallPost(town.Village);
            CheckDamagedSave(town, old);
            town.RestoreWork(old);
            var veteran = town.People[0];
            Require(veteran.Name == "卫平" && veteran.Trade == "石匠" && veteran.Age == 37 && veteran.GuardRole == TownGuardRole.Infantry &&
                veteran.OrderedWallSection == 1 && veteran.WallSide == 0 && veteran.WallSlot == 0 && veteran.WallOrder == 5 &&
                veteran.OnWallWalk && veteran.AtPost && veteran.WallProgress == 1 && veteran.WallGuardSection == 1 &&
                Mathf.Abs(veteran.WallHeight - TownWallWalk.DeckHeight(town.Village)) < .001f && town.ClosedGateMask == 15,
                "TNW5 lost its guard, assigned post or completed wall");
            Require(veteran.Health == 100 && veteran.Nutrition == 100 && veteran.Satiety == 100 && veteran.SpouseIndex == -1 &&
                town.StreetRecord(streetId) == null, "TNW5 inherited household data from the previous town state");

            CheckDamagedSave(town, current);
            town.RestoreWork(current);
            var restored = town.People[0];
            var neighbor = town.StreetRecord(streetId);
            Require(restored.Name == guard.Name && restored.OnWallWalk && restored.WallProgress == savedProgress &&
                (restored.Position - savedPosition).sqrMagnitude < .00001f && Mathf.Abs(restored.WallHeight - savedHeight) < .001f,
                "TNW6 moved the infantry off its stair");
            Require(restored.Health == 73 && restored.Nutrition == 81 && restored.Satiety == 62 && neighbor?.Name == "周禾" &&
                neighbor.Trade == "仓吏" && current.SequenceEqual(town.CaptureWork()), "TNW6 lost the guard's vitals or the street register");
            return restored;
        }

        static void CheckDamagedSave(TownSettlement town, byte[] record)
        {
            var guard = town.People[0];
            var before = town.CaptureWork();
            foreach (var damaged in new[] { record.Take(record.Length - 1).ToArray(), record.Concat(new byte[] { 0 }).ToArray() })
            {
                town.RestoreWork(damaged);
                Require(ReferenceEquals(town.People[0], guard) && before.SequenceEqual(town.CaptureWork()),
                    "A damaged wall save partially replaced the guard or household");
            }
        }

        // Captured by d9a4d989's TNW5 writer with one infantryman at the first wall post and four closed gates.
        static byte[] LegacyWallPost(bool village) => Convert.FromBase64String(village ?
                "VE5XNQEBAAAAAAAAQEVAAwAAAAQAAAAAAIA/AABAQQAAcEEAAAAAAwAAAAAAAAAAAPj/AAAAAAAA+P8A" +
                "AAAAAAD4/wEAAAAG5Y2r5bmzBuefs+WMoCUAAAAN61GwwClc18AAAAAAAACAvwAAAD8AAAAAAAAAAAAA" +
                "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAQAA8EIP" +
                "AAAAAAAAAAABAQEAAAAAAQAABQEAAIA/" :
                "VE5XNQABAAAAAAAAQEVABAAAAAgAAAAAAIA/AABQQQAAiEEAAKhBAAAAAAAAAAAAAAAAAAAAAAMAAAAA" +
                "AAAAAAD4/wAAAAAAAPj/AAAAAAAA+P8BAAAABuWNq+W5swbnn7PljKAlAAAADQnXw8AK1zfBAAAAAAAA" +
                "gL8AAAA/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
                "AAAAAAAAAAEAAAEAAPBCDwAAAAAAAAAAAQEBAAAAAAEAAAUBAACAPw==");

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
#endif
