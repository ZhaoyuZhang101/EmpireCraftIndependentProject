#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;

namespace Orbis.Flat
{
    // Kept in the runtime assembly to exercise the same private-to-the-game town and A* services.
    public static class TownFortificationRegression
    {
        public static void Run()
        {
            var root = new GameObject("Fortification route checks");
            try
            {
                using var paths = new TownAstarNavigation(root.transform);
                CheckUpgrades();
                CheckLayout(paths, false);
                CheckLayout(paths, true);
                CheckModelGaps();
                Debug.Log("Town fortifications PASS | staged walls, four functioning gates, live A* detours, sealed perimeter, outside work and reopening");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckLayout(TownAstarNavigation paths, bool village)
        {
            paths.BeginResidentFrame(int.MaxValue);
            var town = new TownSettlement("城门寻路", Vector2.zero, false, village);
            var layout = town.FortificationLayout;
            var wall = layout.Sections[0];
            var gate = layout.Sections[TownFortifications.GateSection(0)];
            Vector2 from = gate.Center + gate.Inward * (TownFortifications.PortalHalf + .70f), outside = gate.Center - gate.Inward * 5f;
            Vector2 insideWall = wall.Center + wall.Inward * .88f, outsideWall = wall.Center - wall.Inward * .88f;
            paths.BindTown(town);
            try
            {
                town.AdvanceFortifications(10);
                Check(!town.FortificationsStarted && paths.CanWorkAt(town, insideWall, outsideWall), "A new settlement leaves the perimeter free");
                Check(town.StartFortifications() && !town.StartFortifications(), "One construction order starts a project");
                int changes = paths.FortificationUpdates;
                town.AdvanceFortifications(.1f);
                Check(paths.FortificationUpdates == changes, "Visible scaffolding leaves A* untouched before the foundation rises");
                town.AdvanceFortifications(TownFortifications.SecondsPerSection * .78f);
                Check(!paths.CanWorkAt(town, insideWall, outsideWall) && paths.CanWorkAt(town, from, outside),
                    "Raised first wall obstructs work while the unfinished gate site remains accessible");

                town.AdvanceFortifications(TownFortifications.TotalWork);
                CheckMountedTraffic(town);
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    var entry = layout.Sections[TownFortifications.GateSection(side)];
                    Check(paths.CanWorkAt(town, entry.Center + entry.Inward, entry.Center - entry.Inward), "Open gate clears its own archway " + side);
                }
                Check(paths.TryFindLocal(town, from, outside, out var open) && CrossesGate(layout, 0, from, open), "Resident exits through the near open gate");
                var resident = town.People[0];
                resident.Route = open;
                resident.HasGoal = true;
                Check(town.SetGateClosed(0, true) && resident.Route == null && !resident.HasGoal, "Closing a gate invalidates the current resident route");
                Check(!paths.CanWorkAt(town, from, outside), "A closed gate blocks a direct gather interaction");
                Vector2 swept = gate.Center + gate.Inward * 1.20f;
                Check(paths.CanWorkAt(town,from,from) && !paths.CanWorkAt(town,swept,swept),
                    "The resident starts behind the moving door and its entire sweep is reserved");
                Check(paths.TryFindLocal(town, from, outside, out var detour) && !CrossesGate(layout, 0, from, detour),
                    "The real point graph detours through a different gate to the outside job");
                for (int side = 1; side < TownFortifications.Sides; side++)
                    Check(town.SetGateClosed(side, true), "Each finished gate closes independently");
                town.AdvanceGateMotion(2);
                Check(!paths.TryFindLocal(town, from, outside, out _), "A sealed perimeter has no exit path, including diagonal corner cuts");
                Check(paths.TryFindLocal(town, town.WarehouseDoor(0), TownSettlement.FieldDoor(town.Beds[0]), out _),
                    "Indoor warehouse and field work stays accessible when all gates are shut");
                var door = (Func<TownSettlement.Lot, int, Vector2>)Delegate.CreateDelegate(typeof(Func<TownSettlement.Lot, int, Vector2>),
                    typeof(TownSettlement).GetMethod("Door", BindingFlags.NonPublic | BindingFlags.Static));
                foreach (var lot in town.Lots)
                    for (int i = 0; i < (village ? 3 : TownSettlement.MaxCrew); i++)
                        Check(paths.TryFindLocal(town, town.WarehouseDoor(0), door(lot, i), out _), $"Sealed town still reaches {lot.Name} porch {i}");
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    town.SetGateClosed(side, false);
                    town.AdvanceGateMotion(2);
                    var entry = layout.Sections[TownFortifications.GateSection(side)];
                    var goal = entry.Center - entry.Inward * 1.3f;
                    Check(paths.TryFindLocal(town, town.WarehouseDoor(0), goal, out var only)
                        && CrossesGate(layout, side, town.WarehouseDoor(0), only), "A worker can leave by gate " + side + " alone");
                    town.SetGateClosed(side, true);
                    town.AdvanceGateMotion(2);
                }
                Check(town.SetGateClosed(0, false) && !paths.CanWorkAt(town, from, outside), "An opening gate waits for the leaves");
                town.AdvanceGateMotion(.18f);
                Check(town.GateOpening(0) > 0 && town.GateOpening(0) < 1 && !paths.CanWorkAt(town, from, outside),
                    "Partially swung leaves still protect their swept area");
                town.AdvanceGateMotion(2);
                Check(paths.TryFindLocal(town, outside, from, out var home)
                    && CrossesGate(layout, 0, outside, home), "Reopening admits the outside worker without rebuilding the district");
                var earlier = resident.Position;
                resident.Position = gate.Center;
                Check(!town.SetGateClosed(0, true), "An occupied doorway cannot close on a resident");
                resident.Position = earlier;
                var earlierRole = resident.GuardRole;
                var earlierFacing = resident.Facing;
                Check(town.SetGateClosed(0,true), "Closing can start after the road clears");
                resident.GuardRole = TownGuardRole.Artillery;
                resident.Facing = gate.Inward;
                resident.Position = gate.Center - gate.Inward*1.32f;
                town.AdvanceGateMotion(.22f);
                Check(town.GateOpening(0)==1 && !town.GatePassable(0), "Closing waits for an arriving cart nose");
                resident.Position = earlier; resident.GuardRole = earlierRole; resident.Facing = earlierFacing;
                town.AdvanceGateMotion(2);
                Check(town.GateOpening(0)==0 && town.SetGateClosed(0,false), "Closing resumes once the cart clears");
                town.AdvanceGateMotion(2);

                var loaded = new TownSettlement("读档", Vector2.zero, true, village);
                loaded.AdvanceFortifications(1);
                Check(loaded.FortificationsStarted == !village, "Settled cities begin automatically and rural palisades require an order");
                loaded.RestoreFortifications(town.FortificationsStarted, town.FortificationWork, town.ClosedGateMask);
                Check(loaded.FortificationBlockMask == town.FortificationBlockMask, "Restored work and gates recreate the same blockers");
                loaded.ResetFortifications();
                Check(!loaded.FortificationsStarted && loaded.FortificationBlockMask == 0, "Legacy and restarted towns begin open");
                town.SetGateClosed(0,true);
                town.AdvanceGateMotion(2);
                int beforeUpgrade=paths.FortificationUpdates;
                Check(town.TryUpgradeFortifications(), "Order a reinforcement of the real sealed district");
                town.AdvanceFortifications(27);
                Check(town.FortificationSectionTier(TownFortifications.GateSection(0))==2 &&
                    !paths.TryFindLocal(town,from,outside,out _) && paths.FortificationUpdates==beforeUpgrade,
                    "Rebuilt and unreplaced curtains keep the old circuit sealed without an A* rebuild");
                Check(town.SetGateClosed(0,false), "An upgraded gate opens independently");
                town.AdvanceGateMotion(.24f);
                float mid=town.GateOpening(0);
                Check(mid>0 && mid<1 && !town.GatePassable(0) && town.SetGateClosed(0,true), "A mid-stroke gate can reverse safely");
                town.AdvanceGateMotion(.12f);
                Check(town.GateOpening(0)<mid && !town.GatePassable(0), "Reversed leaves move back from their current pose");
                town.SetGateClosed(0,false);
                town.AdvanceGateMotion(2);
                paths.BeginResidentFrame(1);
                Check(paths.TryFindLocal(town, from, outside, out _) && !paths.CanRequestResidentPath &&
                    !paths.TryFindLocal(town, outside, from, out _) && paths.ResidentSearchesThisFrame == 1,
                    "The shared resident budget caps real ABPath calculations across calls");
            }
            finally { paths.UnbindTown(town); }
        }

        static void CheckUpgrades()
        {
            var town = new TownSettlement("三级城防", Vector2.zero, false);
            Check(!town.TryUpgradeFortifications() && town.FortificationTargetTier == 0, "An unbuilt wall cannot skip to tier two");
            town.StartFortifications();
            town.AdvanceFortifications(TownFortifications.TotalWork);
            Check(town.CompletedFortificationTier == 1 && town.TryUpgradeFortifications() && !town.TryUpgradeFortifications(), "One upgrade at a time");
            uint mask = town.FortificationBlockMask;
            town.AdvanceDevelopment(18, 600);
            Check(town.FortificationSectionTier(0) == 2 && town.FortificationSectionTier(2) == 1 && town.FortificationBlockMask == mask,
                "Two rebuilt sections, intact old perimeter and the original four doorways");
            town.AdvanceDevelopment(3000, 600);
            Check(town.CompletedFortificationTier == 2 && town.TryUpgradeFortifications(), "Large offscreen intervals finish tier two");
            town.AdvanceDevelopment(24, 600);
            var loaded = new TownSettlement("读档", Vector2.zero, false);
            loaded.RestoreFortifications(true, town.FortificationWork, town.ClosedGateMask);
            loaded.RestoreFortificationTiers(town.FortificationTargetTier, town.FortificationUpgradeWork);
            Check(loaded.CompletedFortificationTier == 2 && loaded.FortificationSectionTier(1) == 3 && loaded.FortificationSectionTier(2) == 2,
                "Partial tier-three reinforcement retains its section after restore");
            loaded.AdvanceDevelopment(3000, 600);
            Check(loaded.CompletedFortificationTier == 3 && !loaded.TryUpgradeFortifications(), "Maximum tier keeps the finished circuit");
            Check(!TownSettlement.ValidFortificationTiers(true, 6, 2, 0) && !TownSettlement.ValidFortificationTiers(false, 0, 0, float.NaN),
                "Invalid or non-finite tier saves are rejected");
        }

        static void CheckMountedTraffic(TownSettlement town)
        {
            var person = town.People[0];
            var origin = person.Position;
            var facing = person.Facing;
            var oldRole = person.GuardRole;
            try
            {
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    var gate = town.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                    person.GuardRole = TownGuardRole.Cavalry;
                    person.Facing = gate.Inward;
                    person.Position = gate.Center + gate.Inward * (TownFortifications.PortalHalf + .76f);
                    Check(town.DoorwayOccupied(side) && !town.SetGateClosed(side,true),
                        "Horse hindquarters still in the moving gate at side "+side);
                    person.GuardRole = TownGuardRole.Artillery;
                    person.Position = gate.Center - gate.Inward * 1.32f;
                    Check(town.DoorwayOccupied(side) && !town.SetGateClosed(side,true),
                        "Cart nose enters before its pivot at side "+side);
                    person.Facing = -gate.Inward;
                    Check(!town.DoorwayOccupied(side), "An outward facing cart has cleared the road at side "+side);
                    foreach (var role in new[] { TownGuardRole.Cavalry, TownGuardRole.Artillery })
                    for (int flank = -1; flank <= 1; flank += 2)
                    {
                        person.GuardRole = role;
                        float postDepth = role == TownGuardRole.Artillery ? 2.15f : 1.75f;
                        person.Position = gate.Center + gate.Inward * postDepth +
                            gate.Tangent * (flank * (TownFortifications.PortalHalf+1f));
                        Check(!town.DoorwayOccupied(side),
                            role+" guards the flank while leaving the gate operable at side "+side);
                    }
                }
            }
            finally { person.Position = origin; person.Facing = facing; person.GuardRole = oldRole; }
        }

        static bool CrossesGate(TownFortifications layout, int side, Vector2 start, Vector2[] route)
        {
            uint doorway = TownFortifications.DoorBit(side);
            foreach (var point in route)
            {
                if ((layout.Intersections(start, point, doorway) & doorway) != 0) return true;
                start = point;
            }
            return false;
        }

        static void CheckModelGaps()
        {
            foreach (string family in new[] { "Huaxia", "Roma", "Youmu" })
            foreach (bool village in new[] { false, true })
            {
                float half = TownFortifications.PortalHalf;
                var entry = TownArchitecture.FortMesh(family, village, TownArchitecture.FortPart.Gatehouse, 2 * TownFortifications.GateHalf, false);
                var leaf = TownArchitecture.FortMesh(family, village, TownArchitecture.FortPart.Leaf, 0, false);
                var shut = TownArchitecture.FortMesh(family, village, TownArchitecture.FortPart.ShutGate, 0, true);
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    var regional = TownArchitecture.FortSideMesh(family, village, side);
                    Check(!Covers(regional, Matrix4x4.identity, .58f) && !Covers(entry, Matrix4x4.identity, .58f)
                        && Covers(shut, Matrix4x4.identity, .58f), "Near and regional meshes have a real gateway opening and a closure");
                }
                var hinge = Vector3.left * half;
                var shutPose = Matrix4x4.Translate(hinge);
                var openPose = Matrix4x4.TRS(hinge, Quaternion.Euler(0, -90, 0), Vector3.one);
                for (float x = -half + .20f; x < 0; x += .03f)
                    Check(Covers(leaf, shutPose, x) && !Covers(leaf, openPose, x),
                        "The hinged leaf spans the open arch when shut and physically swings clear at " + x);
            }
        }

        // Cast horizontally through the gate at a pedestrian's waist, in its local frame.
        static bool Covers(Mesh mesh, Matrix4x4 pose, float x)
        {
            var vertices = mesh.vertices; var tris = mesh.triangles;
            var ray = new Vector2(x, .86f);
            float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector2 a = pose.MultiplyPoint3x4(vertices[tris[i]]);
                Vector2 b = pose.MultiplyPoint3x4(vertices[tris[i + 1]]);
                Vector2 c = pose.MultiplyPoint3x4(vertices[tris[i + 2]]);
                float area = Cross(b - a, c - a);
                if (Mathf.Abs(area) < .000001f) continue;
                float u = Cross(ray - a, c - a) / area, v = Cross(b - a, ray - a) / area;
                if (u >= 0 && v >= 0 && u + v <= 1) return true;
            }
            return false;
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
#endif
