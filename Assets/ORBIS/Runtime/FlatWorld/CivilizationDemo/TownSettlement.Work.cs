using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal sealed partial class Resident
        {
            public TownCargo Carrying;
            public bool Sleeping => Task == Activity.Sleep;
            public bool HiddenInside => Sleeping;
            public bool Working => Task == Activity.Build || WorkingAtSource || HammeringWall;
            internal int JobCycle, Bed, TreeTile, TreeSlot, PreyId;
            internal Vector2 WorkPoint;
            internal bool WorkingAtSource;
            internal float PursuitTime;
        }

        internal sealed class CropBed
        {
            internal readonly Vector2 Position;
            internal double SownDay = double.NaN;
            internal CropBed(Vector2 position) { Position = position; }
            public bool Sown => !double.IsNaN(SownDay);
            public float Growth(double day) => Sown ? Mathf.Clamp01((float)((day - SownDay) / CropDays)) : 0;
        }

        internal const int CropDays = 18;
        internal const float GatheringRadius = 42f;
        internal readonly bool Village;
        internal CropBed[] Beds { get; private set; }
        internal WorldData WorkWorld { get; private set; }
        internal TownSite Site { get; private set; }
        internal int RealmId { get; private set; } = -1;
        internal int CityId { get; private set; } = -1;
        internal double GameDay { get; private set; }
        internal bool IsNight { get; private set; }
        bool observedSun;
        int granaryIndex;

        public void BindWorksite(WorldData world, TownSite site, int realmId, int cityId)
        {
            if (world == null || site == null) throw new ArgumentNullException(world == null ? nameof(world) : nameof(site));
            if (WorkWorld != world) GameDay = world.Day;
            WorkWorld = world; Site = site; RealmId = realmId; CityId = cityId;
        }

        // The rack stands at the receiving side of the granary parcel, including
        // while its permanent building is under construction.
        // The unloading door and the rack flank the service lane. On a reflected city
        // plan they change sides together so warehouse carts never block that lane.
        float ReceivingSide => LayoutPlan == 2 && !Village ? -1f : 1f;
        internal Vector2 WarehouseRack => Lots[granaryIndex].Position + new Vector2(ReceivingSide * 1.65f, -3.54f);
        internal Vector2 WarehouseDoor(int index) =>
            Lots[granaryIndex].Position + new Vector2(ReceivingSide * (-.52f - .10f * (index % 3)), -3.35f);
        internal static Vector2 FieldDoor(CropBed bed) => bed.Position + new Vector2(0, -1.30f);
        internal int HomeLot(Resident person)
        {
            int cottages = 0;
            for (int i = 0; i < Completed; i++) if (Lots[i].Kind == TownBuildingKind.Cottage) cottages++;
            if (cottages == 0) return 0;
            int wanted = person.Index % cottages;
            for (int i = 0; i < Completed; i++)
                if (Lots[i].Kind == TownBuildingKind.Cottage && wanted-- == 0) return i;
            return 0;
        }

        static void ChangeWork(Resident person, Activity task)
        {
            ClearRoute(person);
            person.Task = task;
            person.WorkingAtSource = false;
            person.PursuitTime = 0;
        }

        void ReturnHome(Resident person, float dt, bool alreadyAtHome)
        {
            if (person.Sleeping) return;
            if (person.Task != Activity.GoHome) ChangeWork(person, Activity.GoHome);
            Vector2 door = Door(Lots[HomeLot(person)], person.Index);
            if (!alreadyAtHome && !Travel(person, door, dt)) return;
            person.Position = door;
            person.Walking = false;
            ChangeWork(person, Activity.Sleep);
        }

        bool IsProduction(Activity task) =>
            task == Activity.Farm || task == Activity.Forage || task == Activity.Fell || task == Activity.Hunt;

        bool ReservedBed(Resident worker, int bed)
        {
            foreach (var other in People)
                if (other != worker && other.Task == Activity.Farm && other.Bed == bed) return true;
            return false;
        }

        bool StartFarm(Resident person)
        {
            for (int j = 0; j < Beds.Length; j++)
            {
                int i = (j + person.Index + person.JobCycle) % Beds.Length;
                var bed = Beds[i];
                if (ReservedBed(person, i) || bed.Sown && bed.Growth(GameDay) < 1) continue;
                if (!StartTrip(person, Activity.Farm, FieldDoor(bed), bed.Sown ? 2.4f : 1.85f)) continue;
                person.Bed = i;
                return true;
            }
            return false;
        }

        bool StartTrip(Resident person, Activity job, Vector2 target, float duration)
        {
            if (navigation == null || !navigation.TryFindLocal(this, person.Position, target, out var path)) return false;
            ChangeWork(person, job);
            person.Route = path; person.RouteGoal = target; person.HasGoal = true;
            person.WorkPoint = target; person.Remaining = duration;
            return true;
        }

        // Move to the accessible side of the actual source. Test other sides if
        // the nearest side is in a building, a field bed or across a river.
        bool StartAtSource(Resident person, Activity job, Vector2 root, float duration)
        {
            if (root.sqrMagnitude > GatheringRadius * GatheringRadius) return false;
            Vector2 near = person.Position - root;
            near = near.sqrMagnitude > .01f ? near.normalized : Vector2.down;
            var side = new Vector2(-near.y, near.x);
            bool TrySide(Vector2 direction)
            {
                var stance = root + direction * .78f;
                return navigation != null && navigation.CanRequestResidentPath &&
                    navigation.CanWorkAt(this, stance, root) && StartTrip(person, job, stance, duration);
            }
            return TrySide(near) || TrySide(side) || TrySide(-side) || TrySide(-near);
        }

        List<FlatTreeInstance> nearbyTrees;
        List<(FlatTreeInstance tree, Vector2 point, float distance)> treeTargets;
        List<(WildlifeActor animal, Vector2 point, float distance)> gameTargets;

        bool StartTree(Resident person, bool fruit)
        {
            nearbyTrees ??= new List<FlatTreeInstance>();
            treeTargets ??= new List<(FlatTreeInstance, Vector2, float)>();
            FlatPhysicalTrees.CollectNear(WorkWorld, Site.Location.Longitude, Site.Location.Latitude,
                GatheringRadius * Site.Scale, nearbyTrees);
            treeTargets.Clear();
            foreach (var tree in nearbyTrees)
            {
                if (tree.IsStump || fruit && !tree.FruitReady) continue;
                bool reserved = false;
                foreach (var other in People)
                    reserved |= other != person && (other.Task == Activity.Fell || other.Task == Activity.Forage)
                        && other.TreeTile == tree.Tile && other.TreeSlot == tree.Slot;
                if (reserved) continue;
                var point = Site.LocalMetres(new PlanetLocation(tree.Longitude, tree.Latitude));
                treeTargets.Add((tree, point, (point - person.Position).sqrMagnitude));
            }
            treeTargets.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var target in treeTargets)
            {
                if (!navigation.CanRequestResidentPath) break;
                if (!StartAtSource(person, fruit ? Activity.Forage : Activity.Fell, target.point, fruit ? 1.7f : 3.1f)) continue;
                person.TreeTile = target.tree.Tile; person.TreeSlot = target.tree.Slot;
                return true;
            }
            return false;
        }

        Vector2 AnimalPosition(WildlifeActor animal) => Site.LocalMetres(PlanetCoordinateSystem.FromMapUV(
            animal.X / WorkWorld.Width, animal.Y / WorkWorld.Height));

        WildlifeActor Prey(int id)
        {
            foreach (var animal in WorkWorld.Wildlife)
                if (animal.Id == id && FlatHarvestResources.IsHuntable(animal.Species)) return animal;
            return null;
        }

        bool StartHunt(Resident person)
        {
            gameTargets ??= new List<(WildlifeActor, Vector2, float)>();
            gameTargets.Clear();
            foreach (var animal in WorkWorld.Wildlife)
            {
                if (!FlatHarvestResources.IsHuntable(animal.Species)) continue;
                var p = AnimalPosition(animal);
                if (p.sqrMagnitude > GatheringRadius * GatheringRadius) continue;
                bool reserved = false;
                foreach (var other in People) reserved |= other != person && other.Task == Activity.Hunt && other.PreyId == animal.Id;
                if (!reserved) gameTargets.Add((animal, p, (p - person.Position).sqrMagnitude));
            }
            gameTargets.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var target in gameTargets)
            {
                if (!navigation.CanRequestResidentPath) break;
                if (!StartAtSource(person, Activity.Hunt, target.point, .65f)) continue;
                person.PreyId = target.animal.Id;
                return true;
            }
            return false;
        }

        void NextTask(Resident person)
        {
            if (!person.Carrying.IsEmpty) { ChangeWork(person, Activity.Unload); return; }
            if (navigation == null || !navigation.CanRequestResidentPath) return;
            // Keep an active building crew. Other residents alternate real food and
            // material jobs, returning to construction whenever no source is reachable.
            if (Site != null && (Current == null || person.Index % 3 != 0))
            {
                int first = (person.Index + person.JobCycle++) % 4;
                for (int i = 0; i < 4; i++)
                {
                    if (!navigation.CanRequestResidentPath) return;
                    switch ((first + i) % 4)
                    {
                        case 0: if (StartFarm(person)) return; break;
                        case 1: if (StartTree(person, true)) return; break;
                        case 2: if (StartTree(person, false)) return; break;
                        case 3: if (StartHunt(person)) return; break;
                    }
                }
            }
            if (Current != null) person.Destination = Completed;
            ChangeWork(person, Current == null ? Activity.Visit : Activity.Deliver);
        }

        void FinishProduction(Resident person)
        {
            var cargo = new TownCargo();
            if (person.Task == Activity.Farm)
            {
                var bed = Beds[person.Bed];
                if (!bed.Sown) bed.SownDay = GameDay;
                else if (bed.Growth(GameDay) >= 1)
                {
                    cargo.Grain = 7 + person.Bed;
                    bed.SownDay = double.NaN;
                }
            }
            else if (person.Task == Activity.Hunt)
            {
                var animal = Prey(person.PreyId);
                if (animal != null)
                {
                    var live = AnimalPosition(animal);
                    if ((live - person.Position).sqrMagnitude <= 1.65f * 1.65f && navigation != null && navigation.CanWorkAt(this, person.Position, live))
                        FlatHarvestResources.TryTakeGame(WorkWorld, animal, out cargo);
                }
            }
            else if (FlatPhysicalTrees.TryGet(WorkWorld, person.TreeTile, person.TreeSlot, out var tree) && !tree.IsStump)
            {
                var root = Site.LocalMetres(new PlanetLocation(tree.Longitude, tree.Latitude));
                if ((root - person.Position).sqrMagnitude <= 1.55f * 1.55f && navigation != null && navigation.CanWorkAt(this, person.Position, root))
                {
                    if (person.Task == Activity.Forage && tree.FruitReady)
                        FlatPhysicalTrees.TryGatherFruit(WorkWorld, tree.Tile, tree.Slot, out cargo.Fruit);
                    else if (person.Task == Activity.Fell)
                        FlatPhysicalTrees.TryCut(WorkWorld, tree.Tile, tree.Slot, out cargo.Wood);
                }
            }
            person.Carrying = cargo;
            ChangeWork(person, cargo.IsEmpty ? Activity.Collect : Activity.Unload);
            person.Remaining = .65f;
        }

        void Produce(Resident person, float dt)
        {
            if (person.Task == Activity.Hunt)
            {
                var animal = Prey(person.PreyId);
                if (animal == null) { ChangeWork(person, Activity.Collect); return; }
                Vector2 p = AnimalPosition(animal);
                if (p.sqrMagnitude > GatheringRadius * GatheringRadius) { ChangeWork(person, Activity.Collect); return; }
                person.PursuitTime -= dt;
                if ((p - person.WorkPoint).sqrMagnitude > 1.45f * 1.45f && person.PursuitTime <= 0)
                {
                    if (!StartAtSource(person, Activity.Hunt, p, .65f)) ChangeWork(person, Activity.Collect);
                    person.PursuitTime = .65f;
                    return;
                }
            }
            if (!person.WorkingAtSource)
            {
                if (!Travel(person, person.WorkPoint, dt)) return;
                person.WorkingAtSource = true;
                person.Walking = false;
            }
            person.Remaining -= dt;
            if (person.Remaining <= 0) FinishProduction(person);
        }

        void Unload(Resident person, float dt)
        {
            if (person.Carrying.IsEmpty) { ChangeWork(person, Activity.Collect); return; }
            if (!Travel(person, WarehouseDoor(person.Index), dt)) return;
            FlatHarvestResources.StoreCargo(WorkWorld, RealmId, CityId, person.Carrying);
            person.Carrying = default;
            person.Loads++;
            ChangeWork(person, Activity.Collect);
            person.Remaining = .75f;
        }

        // Most street nodes are inside the continuously surveyed building plot.
        // Only a work trip beyond it samples the real river, bank, slope and land.
        internal bool DryWorkSegment(Vector2 from, Vector2 to, Dictionary<Vector2, int> groundAt = null)
        {
            if (Site == null || WorkWorld == null) return true;
            var extents = EmpireCraft.Core.SettlementGround.PlotHalfExtents(Village);
            bool Inside(Vector2 p) => Math.Abs(p.x) <= extents.East && Math.Abs(p.y) <= extents.North;
            if (Inside(from) && Inside(to)) return true;
            if (Mathf.Max(from.sqrMagnitude, to.sqrMagnitude) > (GatheringRadius+2) * (GatheringRadius+2)) return false;
            float length = (to-from).magnitude;
            int steps = Math.Max(1, (int)Math.Ceiling(length / .32));
            int last = -1;
            for (int i = 0; i <= steps; i++)
            {
                var position = Vector2.Lerp(from, to, i/(float)steps);
                int tile;
                // Adjacent street segments share endpoints. Cache their exact surveyed result
                // only while building this district, before work or the river stage can advance.
                if (groundAt == null || !groundAt.TryGetValue(position, out tile))
                {
                    var loc = Site.Offset(position);
                    double gx = PlanetCoordinateSystem.MapU(loc)*WorkWorld.Width, gy = PlanetCoordinateSystem.MapV(loc)*WorkWorld.Height;
                    tile = WorkWorld.Index((int)gx, Math.Min(WorkWorld.Height-1, (int)gy));
                    if (!EmpireCraft.Core.SettlementGround.DryWorkPoint(WorkWorld, tile, gx, gy)) tile = -1;
                    groundAt?.Add(position, tile);
                }
                if (tile < 0) return false;
                if (last != -1 && last != tile && EmpireCraft.Core.SettlementGround.RoadGrade(WorkWorld,last,tile) > .22) return false;
                last = tile;
            }
            return true;
        }
    }
}
