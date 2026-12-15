using System;
using System.Collections.Generic;
using EmpireCraft.Core;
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
            internal bool SleepingOutdoors;
            public bool HiddenInside => Sleeping && !SleepingOutdoors;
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
        // Unseen field hands visit the same beds every sixth day, at local noon.
        const int FieldShiftDays = 6;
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
            PublishTimberReserve();
            RegisterGatheringGround();
        }

        void RegisterGatheringGround()
        {
            if (Village || Site?.City?.World?.Map != WorkWorld || Site == null || Site.Scale <= 0) return;
            var granary=Site.Offset(WarehouseDoor(0));
            var door=Site.Offset(CivicDoor(0));
            for (int i=0;i<Beds.Length;i++)
            {
                var p=Site.Offset(FieldDoor(Beds[i]));
                CityGatheringSites.SetWorkGeometry(Site.City,door.Longitude,door.Latitude,granary.Longitude,granary.Latitude,i,p.Longitude,p.Latitude,Site.Scale);
            }
        }

        Vector2 CivicDoor(int worker) => PioneerFounded && !HasCompletedTownHall ? Depot(worker) :
            HallLotIndex >= 0 ? Door(Lots[HallLotIndex], worker) : WarehouseDoor(worker);
        double FarmCalendarOrigin()
        {
            var driver=EmpireCraft.Presentation.EmpireCoreDriver.Instance;
            return driver && driver.Runner?.World==Site.City.World ?
                GameDay-driver.Runner.MapMonth(GameDay)*EmpireRunner.DaysPerMonth : WorkWorld.Day-Site.City.World.Month*EmpireRunner.DaysPerMonth;
        }

        bool SharesUrbanFields => !Village && Site?.City?.World?.Map != null && Site.City.World.Map == WorkWorld;
        void SyncUrbanFields()
        {
            if (!SharesUrbanFields) return;
            var farm=CityGatheringSites.Farm(Site.City);
            double origin=FarmCalendarOrigin();
            for (int i=0;i<Beds.Length;i++) Beds[i].SownDay=farm.Sown[i]+origin;
        }

        // The unloading door and the rack flank the service lane. On a reflected city
        // plan they change sides together so warehouse carts never block that lane.
        float ReceivingSide => LayoutPlan == 2 && !Village ? -1f : 1f;
        bool UsingFoundingYard => PioneerFounded && Completed <= granaryIndex;
        internal bool ShowsPioneerFarmAndStore => !UsingFoundingYard;
        internal Vector2 GranaryRack => Lots[granaryIndex].Position + new Vector2(ReceivingSide * 1.65f, -3.54f);
        Vector2 GranaryDoor(int index) => Lots[granaryIndex].Position + new Vector2(ReceivingSide * (-.52f - .10f * (index % 3)), -3.35f);
        internal Vector2 WarehouseRack => UsingFoundingYard ? Depot(2) + Vector2.left * 1.50f : GranaryRack;
        internal Vector2 WarehouseDoor(int index) => UsingFoundingYard ? Depot(index) : GranaryDoor(index);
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

        internal void InvalidateObstructedRoute(Resident person, bool relocated = false)
        {
            // Keep the errand, its clock, and any load. Most residents only need a new
            // A* route to the same destination when a scaffold crosses their old one.
            bool keepGoal = person.HasGoal && navigation.CanWorkAt(this, person.RouteGoal, person.RouteGoal);
            ClearRoute(person);
            person.HasGoal = keepGoal;
            if (relocated) person.WorkingAtSource = false;
            if (!IsProduction(person.Task) || navigation.CanWorkAt(this, person.WorkPoint, person.WorkPoint)) return;
            // If the old working stance itself was covered, try another side of the same
            // real source before releasing this assignment. A* runs on the next work tick.
            if (TryLocateWorkSource(person, out var root) && StartAtSource(person, person.Task, root, person.Remaining, reassignStance: true)) return;
            ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
        }

        bool TryLocateWorkSource(Resident person, out Vector2 root)
        {
            root = default;
            if (Site == null || WorkWorld == null) return false;
            if (person.Task == Activity.Hunt)
            {
                var prey = Prey(person.PreyId);
                if (prey == null) return false;
                root = AnimalPosition(prey);
            }
            else if (IsMining(person.Task) && CityGatheringSites.TryFind(Site.City, Ore(person.Task), out var mine))
                root = Site.LocalMetres(new PlanetLocation(mine.Longitude, mine.Latitude));
            else if ((person.Task == Activity.Fell || person.Task == Activity.Forage) &&
                FlatPhysicalTrees.TryGet(WorkWorld, person.TreeTile, person.TreeSlot, out var tree) && !tree.IsStump)
                root = Site.LocalMetres(new PlanetLocation(tree.Longitude, tree.Latitude));
            else return false;
            return true;
        }

        void ReturnHome(Resident person, float dt, bool alreadyAtHome)
        {
            if (person.Sleeping) return;
            if (person.Task != Activity.GoHome) ChangeWork(person, Activity.GoHome);
            person.SleepingOutdoors = PioneerFounded && Completed == 0;
            Vector2 door = person.SleepingOutdoors ? Depot(person.Index) : Door(Lots[HomeLot(person)], person.Index);
            if (!alreadyAtHome && !Travel(person, door, dt)) return;
            person.Position = door;
            person.Walking = false;
            ChangeWork(person, Activity.Sleep);
        }

        bool IsProduction(Activity task) =>
            task == Activity.Farm || task == Activity.Forage || task == Activity.Fell || task == Activity.Hunt || IsMining(task);

        static bool IsMining(Activity task) => task >= Activity.Quarry && task <= Activity.MineIron;
        static GatheringKind Ore(Activity task) => task == Activity.Quarry ? GatheringKind.Stone : task == Activity.MineGold ? GatheringKind.Gold : GatheringKind.Iron;
        static CityWorkKind OutdoorKind(GatheringKind kind) => (CityWorkKind)((int)kind + 4);

        bool ReservedBed(Resident worker, int bed)
        {
            foreach (var other in People)
                if (other != worker && other.Task == Activity.Farm && other.Bed == bed) return true;
            return false;
        }

        int BedWorkers()
        {
            if (ManagedBeds || !ShowsPioneerFarmAndStore || Site?.City?.Alive != true ||
                Site.Scale <= 0 || !Land.KindOf(WorkWorld, Site.Tile).CanBeFarm ||
                Village && LivelihoodSystem.Of(Site.Rural) != LivelihoodSystem.Farm) return 0;
            // Campaign villages have their own census. A detached worksite
            // without a campaign register only has the local city headcount.
            int population = Site.City.World == null ? Site.City.PopulationCount() : Site.Population;
            return CountWorkers(population, Beds.Length, false);
        }

        static int GrainPerBed(int index, float harvestFactor) =>
            (int)Math.Floor((7 + index) * harvestFactor + .5f);

        void DeliverCargo(TownCargo cargo)
        {
            if (WorkWorld == null) return;
            // Conquest can change the receiver before the next site-catalog refresh.
            var city = Site?.City?.World?.CityAt(Site.Tile);
            int realmId = city?.Realm?.Id ?? RealmId;
            // The rural granary follows the village through a takeover. Its
            // goods reach the capital only via a settled freight order. Match
            // surveyed field workers and retain the city ID for city labour.
            int cityId = Village && Site != null
                ? OverlandEconomyDirector.StockIdForSite(Site.Key, true)
                : city?.Id ?? CityId;
            if (cargo.Grain > 0)
            {
                var stores = FlatHarvestResources.Of(WorkWorld);
                int fullest = Math.Max(stores.Camp.Grain, Math.Max(stores.RealmStock(realmId).Grain, stores.CityStock(cityId).Grain));
                cargo.Grain = Math.Min(cargo.Grain, int.MaxValue - fullest);
            }
            FlatHarvestResources.StoreCargo(WorkWorld, realmId, cityId, cargo);
        }

        void AdvanceBackgroundFields(double from, double until)
        {
            if (SharesUrbanFields) { SyncUrbanFields(); return; }
            if (navigation != null || UnderSiegeBlockade) return;
            // At a surveyed bank the longitude is often fractional. Fix local noon
            // to 1/65536 day so the same shift stays exact throughout the saved calendar.
            double noon = Math.Round((.5 - Site.Location.Longitude / (2 * Math.PI)) * 65536) / 65536;
            double phase = noon + FMath.Hash(unchecked((uint)Site.Key)) % FieldShiftDays;
            double first = phase + (Math.Floor((from - phase) / FieldShiftDays) + 1) * FieldShiftDays;
            if (first > until) return;
            int bedsWorked = BedWorkers();
            if (bedsWorked == 0) return;
            int grain = 0;
            float factor = DisasterSystem.HarvestFactor(Site.City);
            // A cut frees the bed. It is next sown one shift later, so even a long
            // calendar jump takes one calculation per bed, independently of frame count.
            const int cycleDays = CropDays + FieldShiftDays;
            for (int i = 0; i < bedsWorked; i++)
            {
                var bed = Beds[i];
                if (!bed.Sown) bed.SownDay = first;
                double harvest = first + Math.Max(0, Math.Ceiling((bed.SownDay + CropDays - first) / FieldShiftDays)) * FieldShiftDays;
                if (harvest > until) continue;
                int cuts = 1 + (int)Math.Floor((until - harvest) / cycleDays);
                grain += cuts * GrainPerBed(i, factor);
                double nextSowing = harvest + (cuts - 1d) * cycleDays + FieldShiftDays;
                bed.SownDay = nextSowing <= until ? nextSowing : double.NaN;
            }
            if (grain > 0) DeliverCargo(new TownCargo { Grain = grain });
        }

        bool StartFarm(Resident person)
        {
            if (BedWorkers() == 0 || SharesUrbanFields && CityGatheringSites.HasParty(Site.City,CityWorkKind.Grain)) return false;
            SyncUrbanFields();
            for (int j = 0; j < Beds.Length; j++)
            {
                int i = (j + person.Index + person.JobCycle) % Beds.Length;
                var bed = Beds[i];
                if (ReservedBed(person, i) || bed.Sown && GameDay < bed.SownDay + CropDays) continue;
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
        bool StartAtSource(Resident person, Activity job, Vector2 root, float duration, bool reassignStance = false)
        {
            if (root.sqrMagnitude > GatheringRadius * GatheringRadius) return false;
            Vector2 near = person.Position - root;
            near = near.sqrMagnitude > .01f ? near.normalized : Vector2.down;
            var side = new Vector2(-near.y, near.x);
            bool TrySide(Vector2 direction)
            {
                var stance = root + direction * .78f;
                if (navigation == null || !navigation.CanWorkAt(this, stance, root)) return false;
                if (!reassignStance) return navigation.CanRequestResidentPath && StartTrip(person, job, stance, duration);
                person.WorkPoint = stance;
                person.WorkingAtSource = person.HasGoal = false;
                return true;
            }
            return TrySide(near) || TrySide(side) || TrySide(-side) || TrySide(-near);
        }

        List<FlatTreeInstance> nearbyTrees;
        List<(FlatTreeInstance tree, Vector2 point, float distance)> treeTargets;
        List<(WildlifeActor animal, Vector2 point, float distance)> gameTargets;

        bool StartTree(Resident person, bool fruit)
        {
            if (!Village && CityGatheringSites.HasParty(Site?.City, fruit ? CityWorkKind.Fruit : CityWorkKind.Wood)) return false;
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
            if (!Village && CityGatheringSites.HasParty(Site?.City, CityWorkKind.Hunt)) return false;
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

        bool StartMining(Resident person, Activity activity)
        {
            if (Village || Site?.City?.World?.Map != WorkWorld || Site?.City == null) return false;
            var kind = Ore(activity);
            if (CityGatheringSites.HasParty(Site.City,OutdoorKind(kind)) || !CityGatheringSites.TryFind(Site.City,kind,out var site) || !site.NearSeat) return false;
            int miners=0;
            foreach (var peer in People) if (peer!=person && peer.Task==activity) miners++;
            if (miners>=6 || !CityGatheringSites.CanMine(Site.City,kind,site)) return false;
            var root=Site.LocalMetres(new PlanetLocation(site.Longitude,site.Latitude));
            return StartAtSource(person,activity,root,activity==Activity.Quarry?2.2f:2.8f);
        }

        internal bool UnderSiegeBlockade =>
            (WallContactActive && !WallDrillActive) ||
            CapturedWallRingsMask != 0 ||
            (Site?.City?.World != null && OverlandEconomyDirector.IsCityUnderAttack(Site.City.World, Site.City));

        void NextTask(Resident person)
        {
            if (!person.Carrying.IsEmpty) { ChangeWork(person, Activity.Unload); return; }
            if (navigation == null || !navigation.CanRequestResidentPath) return;
            int cycle = person.JobCycle++;
            bool build = Current != null && IssueBuildingTimber();
            // During active enemy siege/attack, keep ALL civilians inside the walls — NO outside farming/logging/hunting!
            if (UnderSiegeBlockade)
            {
                if (build) person.Destination = Completed;
                person.VisitOffset = 0;
                ChangeWork(person, build && person.Index % 3 == 0 ? Activity.Deliver : Activity.Visit);
                return;
            }
            if (PioneerFounded && Site != null && Current != null && !build && StartTree(person, false)) return;
            // Stagger daytime breaks across the working crew. The resident on an active building
            // shift continues deliveries while other representatives are available for a walk.
            if (Completed > 0 && (person.Index+cycle)%5 == 2 && (!build || person.Index%3 != 0 || People.Length < 3))
            {
                person.VisitOffset = 0;
                ChangeWork(person,Activity.Visit);
                return;
            }
            // Keep an active building crew. Other residents alternate real food and
            // material jobs, returning to construction whenever no source is reachable.
            if (Site != null && (!build || person.Index % 3 != 0))
            {
                int choices=Village ? 4 : 7;
                int first = (person.Index + cycle) % choices;
                for (int i = 0; i < choices; i++)
                {
                    if (!navigation.CanRequestResidentPath) return;
                    switch ((first + i) % choices)
                    {
                        case 0: if (StartFarm(person)) return; break;
                        case 1: if (StartTree(person, true)) return; break;
                        case 2: if (StartTree(person, false)) return; break;
                        case 3: if (StartHunt(person)) return; break;
                        case 4: if (StartMining(person, Activity.Quarry)) return; break;
                        case 5: if (StartMining(person, Activity.MineGold)) return; break;
                        case 6: if (StartMining(person, Activity.MineIron)) return; break;
                    }
                }
            }
            if (build) person.Destination = Completed;
            person.VisitOffset = 0;
            if (!build && Completed == 0) { person.Remaining = 1f; return; }
            ChangeWork(person, build ? Activity.Deliver : Activity.Visit);
        }

        void Stroll(Resident person, float dt)
        {
            if (person.HasGoal)
            {
                if (!Travel(person,person.RouteGoal,dt)) return;
                person.Walking = false;
                ChangeWork(person,Activity.Rest);
                person.Visits++;
                person.VisitOffset = 0;
                person.Remaining = 2f + ((person.Index+person.Visits)%4)*.65f;
                return;
            }
            person.RouteRetry -= dt;
            if (person.RouteRetry > 0 || navigation == null || !navigation.CanRequestResidentPath) return;
            // Sample three different points per courtyard before giving up. One unsuccessful
            // route draws at most one A* request per tick, even with sealed gates or wet ground.
            while (person.VisitOffset < Completed*3)
            {
                int attempt = person.VisitOffset++;
                int lot = (person.Index + person.Visits + attempt)%Completed;
                if (!TryGetStrollArea(lot,out var yard)) continue;
                int point = (person.Index*2 + person.Visits*4 + (attempt/Completed)*5)%9;
                var goal = new Vector2(Mathf.Lerp(yard.xMin,yard.xMax,(point%3+.5f)/3f),
                    Mathf.Lerp(yard.yMin,yard.yMax,(point/3+.5f)/3f));
                if (StartTrip(person,Activity.Visit,goal,0)) person.Destination = lot;
                else person.RouteRetry = .42f + person.Index*.03f;
                return;
            }
            person.VisitOffset = 0;
            ChangeWork(person,Activity.Collect);
            person.Remaining = 1.2f;
        }

        string StrollPlace(int lot)
        {
            var building = Lots[lot];
            return building.Kind switch
            {
                TownBuildingKind.Hall or TownBuildingKind.Market => building.Name+"广场",
                TownBuildingKind.Cottage or TownBuildingKind.Workshop => building.Name+"院落",
                _ => building.Name+"前场"
            };
        }

        void FinishProduction(Resident person)
        {
            var cargo = new TownCargo();
            if (person.Task == Activity.Farm)
            {
                SyncUrbanFields();
                var bed = Beds[person.Bed];
                if (BedWorkers() > 0)
                {
                    if (!bed.Sown) bed.SownDay = GameDay;
                    else if (GameDay >= bed.SownDay + CropDays)
                    {
                        cargo.Grain = GrainPerBed(person.Bed, DisasterSystem.HarvestFactor(Site.City));
                        bed.SownDay = double.NaN;
                    }
                    if (SharesUrbanFields) CityGatheringSites.Farm(Site.City).Sown[person.Bed]=bed.SownDay-FarmCalendarOrigin();
                }
            }
            else if (IsMining(person.Task))
            {
                var kind=Ore(person.Task);
                if (CityGatheringSites.TryFind(Site.City,kind,out var mine))
                {
                    var root=Site.LocalMetres(new PlanetLocation(mine.Longitude,mine.Latitude));
                    if ((root-person.Position).sqrMagnitude<=1.55f*1.55f && navigation!=null && navigation.CanWorkAt(this,person.Position,root))
                        cargo=CityGatheringSites.TakeMinerals(Site.City,kind,mine,kind==GatheringKind.Stone?5:3);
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
            // If an attack/siege begins while a civilian is gathering outside the walls, abort immediately and shelter inside!
            if (UnderSiegeBlockade && IsProduction(person.Task))
            {
                ChangeWork(person, person.Carrying.IsEmpty ? Activity.Visit : Activity.Unload);
                return;
            }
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
            var receivingDoor=person.Carrying.Grain>0 ? WarehouseDoor(person.Index) : CivicDoor(person.Index);
            if (!Travel(person,receivingDoor,dt)) return;
            DeliverCargo(person.Carrying);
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
