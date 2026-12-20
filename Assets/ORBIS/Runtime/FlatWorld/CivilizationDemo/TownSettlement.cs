using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    // The roster is persisted in index order, including all legacy saves. Name
    // generation and the visual wardrobe therefore recover the same identity.
    internal readonly struct TownResidentIdentity
    {
        internal readonly int Subject, Appearance;
        internal bool Female => (Appearance & 1) != 0;

        internal TownResidentIdentity(int settlementKey, int index)
        {
            Subject = unchecked(settlementKey * 397 ^ (index + 1) * 65537);
            uint place = unchecked((uint)settlementKey * 2654435761u);
            place ^= place >> 16;
            uint sex = (uint)index & 1u;
            uint rotation = (place >> (sex == 0 ? 0 : 11)) % 3u;
            Appearance = (int)((((uint)index / 2u % 3u + rotation) % 3u) * 2u + sex);
        }
    }

    // The demo owns this state for the life of the play session. Both map scales read it.
    internal sealed partial class TownSettlement
    {
        internal sealed class Lot
        {
            public readonly TownBuildingKind Kind;
            public readonly string Name;
            public readonly Vector2 Position;
            public readonly float Work;
            public float Done;
            public float Progress => Mathf.Clamp01(Done / Work);

            public Lot(TownBuildingKind kind, string name, float x, float z, float work)
            {
                Kind = kind; Name = name; Position = new Vector2(x, z); Work = work;
            }
        }

        internal enum Activity { Collect, Deliver, Build, Return, Visit, Rest, GoHome, Sleep, Farm, Forage, Fell, Hunt, Unload, Guard, Muster, Quarry, MineGold, MineIron }

        internal sealed partial class Resident
        {
            public readonly string Name, Trade;
            public readonly int Age, Index;
            public Vector2 Position, Facing;
            public Activity Task;
            public int Loads, Visits, Destination;
            public bool Walking;
            public float Remaining;
            internal Vector2[] Route;
            internal Vector2 RouteGoal;
            internal int Waypoint, VisitOffset;
            internal float RouteRetry;
            internal bool HasGoal;

            public Resident(string name, string trade, int age, int index, Vector2 position = default)
            {
                Name = name; Trade = trade; Age = age; Index = index;
                Position = position;
                Facing = Vector2.down;
                Remaining = .5f + index * .44f;
            }
        }

        public readonly string Name;
        public readonly Vector2 Origin;
        public Lot[] Lots { get; private set; }
        public Resident[] People { get; private set; } = Array.Empty<Resident>();
        // Retain only the visited representatives' identities and undelivered cargo.
        // People is the active, possibly smaller, slice used by the detail simulation.
        Resident[] roster = Array.Empty<Resident>();
        internal const int MaxCrew = 12;
        TownAstarNavigation navigation;
        int nextResident;
        bool establishedLayout;
        bool pioneerLayout;
        internal bool PioneerFounded { get; private set; }
        internal bool PioneerLotFunded { get; private set; }
        internal int HallLotIndex { get; private set; }
        internal bool HasCompletedTownHall => HallLotIndex >= 0 && HallLotIndex < Completed;
        internal int MaterializedLotCount => Completed + (Current != null &&
            (HasLocalContracts ? LocalLotPaid : !PioneerFounded || PioneerLotFunded || Current.Done > 0f) ? 1 : 0);
        int InitialCompleted => pioneerLayout ? 0 : establishedLayout ? (Village ? 3 : 4) : 1;
        public int Completed { get; private set; }
        public Lot Current => Completed < Lots.Length ? Lots[Completed] : null;

        public TownSettlement(string name, Vector2 origin, bool established, bool village = false, int settlementKey = 0, bool pioneerFounded = false)
        {
            Name = name; Origin = origin; Village = village;
            PioneerFounded = pioneerLayout = pioneerFounded && !village;
            SettlementSeed = settlementKey;
            RestoreLayout(established && !pioneerLayout, ChoosePlan(settlementKey));
            Restart();
        }

        // Version 1/2 stored progress and people by lot index, with all positions in this chart.
        Lot[] RectangularLots(bool established)
        {
            return Village ? new[] {
                new Lot(TownBuildingKind.Cottage, "村舍", 0, 4.2f, 1),
                new Lot(TownBuildingKind.Cottage, "农家院", -5.5f, -3.7f, 12),
                new Lot(TownBuildingKind.Granary, "村仓", 5.8f, 3.8f, 15),
                new Lot(TownBuildingKind.Market, "村口集棚", 4.8f, -4.3f, 12)
            } : new[] {
                new Lot(TownBuildingKind.Hall, "议事厅", 0, 5, 1),
                new Lot(TownBuildingKind.Cottage, "民居", established ? 7 : -7, -4.6f, 13),
                new Lot(TownBuildingKind.Granary, "粮仓", established ? -9 : 8, 4.9f, 17),
                new Lot(TownBuildingKind.Workshop, "木工作坊", established ? 12 : -8.3f, 5.8f, 21),
                new Lot(TownBuildingKind.Market, "集市", established ? -7 : 6.8f, -5.2f, 18),
                new Lot(TownBuildingKind.Watchtower, "望楼", established ? -13 : 13, 4.2f, 20),
                new Lot(TownBuildingKind.Cottage, "里巷民居", established ? 12 : -13, -4.1f, 15),
                new Lot(TownBuildingKind.Cottage, "南里民居", established ? 3.7f : -3.7f, -9.3f, 15)
            };
        }

        public void Restart() => ResetBuildings(InitialCompleted);

        public void RestartFromHall()
        {
            if (pioneerLayout) PioneerSettlementSystem.DiscardFoundingTimberReceipt(Site?.City);
            ResetBuildings(pioneerLayout ? 0 : 1);
        }

        void ResetBuildings(int completed)
        {
            EndWallContact();
            Completed = completed;
            paidLocalLot=-1;
            PioneerLotFunded = false;
            PublishTimberReserve();
            if (PioneerFounded)
            {
                pioneerFarmWork = null;
                Array.Clear(modernBlockBuilt, 0, modernBlockBuilt.Length);
                ModernCompletedBlocks = 0;
                ActiveModernSites.Clear();
                bankedModernWorkSeconds = 0;
            }
            for (int i = 0; i < Lots.Length; i++) Lots[i].Done = i < Completed ? Lots[i].Work : 0;
            navigation?.UpdatePioneerParcels(this);
            ResetFortifications();
            ResetExpansion();
            pendingWorkSeconds = 0;
            foreach (var person in roster)
            {
                LeaveBreach(person);
                ReleaseWallPost(person);
                person.OrderedWallSection = -1;
                person.Position = Depot(person.Index);
                person.Facing = Vector2.down;
                person.Destination = person.Loads = person.Visits = 0;
                person.VisitOffset = 0;
                person.AtPost = false;
                person.PostAttempt = 0;
                person.Remaining = .5f + person.Index * .44f;
                person.Walking = false;
                ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
            }
        }

        internal Vector2 Depot(int i) => PioneerFounded ? Door(Lots[HallLotIndex], i) : LayoutPlan == 0 ?
            new Vector2(-2.15f + .85f * (i % 6), .98f - (i % 2) * .32f - i / 6 * .48f) : Door(Lots[0], i);
        internal static Vector2 Door(Lot lot, int i)
        {
            float doorX = lot.Kind == TownBuildingKind.Cottage ? .48f : lot.Kind == TownBuildingKind.Workshop ? -.91f : 0f;
            float apron = lot.Kind == TownBuildingKind.Hall ? 3.58f : lot.Kind == TownBuildingKind.Cottage ? 2.35f : 2.65f;
            float secondRow = lot.Position.y < -8 ? .12f : -.36f;
            return lot.Position + new Vector2(doorX + (i % 6 - 2.5f) * .33f, -apron + i / 6 * secondRow);
        }

        // The first six keep their historical order (saves & regressions); the rest add specialised town trades.
        static readonly string[] trades = { "木匠", "泥瓦匠", "农户", "石匠", "脚夫", "学徒", "铁匠", "商贩", "樵夫", "织工", "郎中", "厨子" };
        static readonly string[] legacyVillage = { "陈谷", "阿禾", "木生" };
        static readonly string[] legacyEstablished = { "杜仲", "柳青", "周禾", "蔡石" };
        static readonly string[] legacyNew = { "沈舟", "阿棠", "田丰", "许衡", "林秋", "陶安" };
        static readonly string[] legacyVillageTrades = { "农户", "脚夫", "木匠" };
        static readonly string[] legacyCityTrades = { "木匠", "泥瓦匠", "脚夫", "石匠", "木匠", "学徒" };
        static readonly int[] legacyVillageAges = { 33, 25, 40 }, legacyEstablishedAges = { 34, 28, 21, 42 },
            legacyNewAges = { 31, 26, 22, 37, 29, 18 };

        Resident NewResident(int i, bool legacy = false, int oldCount = 0)
        {
            if (legacy)
            {
                var names = Village ? legacyVillage : oldCount == 4 ? legacyEstablished : legacyNew;
                return new Resident(names[i], (Village ? legacyVillageTrades : legacyCityTrades)[i],
                    (Village ? legacyVillageAges : oldCount == 4 ? legacyEstablishedAges : legacyNewAges)[i], i, Depot(i));
            }
            string name = "居民 " + (i + 1);
            var world = Site?.City?.World;
            if (world != null)
            {
                var identity = new TownResidentIdentity(Site.Key, i);
                string surname = Names.Surname(world, identity.Subject, Site.Family);
                string given = Names.Given(world, identity.Female ? Sex.Female : Sex.Male, identity.Subject, Site.Family);
                bool joined = given.EndsWith("·", StringComparison.Ordinal) || given.EndsWith("・", StringComparison.Ordinal);
                name = CultureNames.GivenFirst(Site.Family) ? given + (joined ? "" : " ") + surname : surname + given;
            }
            var arm = InitialGuardRole(i);
            return new Resident(name, trades[i % trades.Length], 20 + (i * 7 + 11) % 28, i, Depot(i))
            {
                GuardRole = arm,
                // A one-guard garrison posts that infantryman at night. Larger
                // garrisons keep the two existing watches without adding residents.
                NightShift = arm == TownGuardRole.Infantry && (i == 6 && !roster[1].NightShift || i == 1 &&
                    (Recruited(TownGuardRole.Infantry) < 2 || CrewSize(Village, Site.Population) <= 6))
            };
        }

        internal static int CrewSize(bool village, int population) =>
            Math.Min(Math.Max(0, population), village ? 3 : population < 100 ? 6 : population < 1000 ? 8 : MaxCrew);

        void ActivateResidents()
        {
            int count = CrewSize(Village, Site?.Population ?? 6);
            int previousCount = People.Length;
            for (int i = count; i < roster.Length; i++) { LeaveBreach(roster[i]); ParkWallPost(roster[i]); }
            for (int i = count; i < previousCount; i++)
            {
                ClearRoute(People[i]);
                People[i].Walking = false;
            }
            if (roster.Length < count)
            {
                int first = roster.Length;
                Array.Resize(ref roster, count);
                for (int i = first; i < count; i++)
                {
                    roster[i] = NewResident(i);
                    RegisterHousehold(i);
                }
            }
            if (count == roster.Length) People = roster;
            else
            {
                var active = new Resident[count];
                Array.Copy(roster, active, count);
                People = active;
            }
            // A gate may have closed or a wall risen while this representative was absent.
            if (count > previousCount) navigation.ClearOccupiedSites(this, 0, previousCount);
            for (int i = previousCount; i < count; i++) RestoreWallFooting(People[i]);
            foreach (var p in People)
                if ((p.Task == Activity.Deliver || p.Task == Activity.Build) && (Current == null || p.Destination != Completed))
                    ChangeWork(p, Activity.Return);
        }

        internal void RefreshCensus()
        {
            navigation?.UpdatePioneerParcels(this);
            if (navigation != null && People.Length != CrewSize(Village, Site?.Population ?? 6)) ActivateResidents();
            if (navigation != null) RefreshMilitaryAssignments();
        }

        internal void BindNavigation(TownAstarNavigation service)
        {
            navigation = service;
            if (!Village && Site?.City?.World != null)
                EmpireCraft.Core.CityGatheringSites.SetLocalCrew(Site.City,service != null && Site.City.Population >= 1);
            contactPoll = 0;
            if (service != null) { ReadWallDamage(); ActivateResidents(); RefreshMilitaryAssignments(true); }
            foreach (Resident person in People)
            {
                ClearRoute(person);
                if (service == null) person.Walking = false;
            }
            if (service == null)
            {
                wallPassages = null;
                EndWallContact();
                ActiveBreachSection = -1;
                foreach (var p in roster) { p.WallFighting = false; LeaveBreach(p); }
                People = Array.Empty<Resident>();
                observedSun = false;
            }
        }

        static void ClearRoute(Resident person)
        {
            person.Route = null;
            person.Waypoint = 0;
            person.RouteRetry = 0;
            person.HasGoal = false;
        }

        bool Travel(Resident person, Vector2 goal, float dt)
        {
            if (navigation == null) return false;
            if (!person.HasGoal || (person.RouteGoal - goal).sqrMagnitude > .000001f)
            {
                ClearRoute(person);
                person.RouteGoal = goal;
                person.HasGoal = true;
            }
            if (person.Route == null)
            {
                person.RouteRetry -= dt;
                if (person.RouteRetry > 0 || !navigation.CanRequestResidentPath) return false;
                if (!navigation.TryFindLocal(this, person.Position, goal, out var path))
                {
                    // Keep the resident on a valid footing while the workplace is unreachable.
                    person.RouteRetry = 1.2f + .09f * person.Index;
                    return false;
                }
                person.Route = path;
            }
            float distance = dt * (2.05f + (person.Index % 3) * .21f);
            if (person.Task == Activity.Visit) distance *= .67f;
            if (person.GuardRole == TownGuardRole.Cavalry) distance *= CorpsArmSystem.Speed(CorpsArmSystem.Arm.Cavalry);
            if (person.GuardRole == TownGuardRole.Artillery) distance *= CorpsArmSystem.Speed(CorpsArmSystem.Arm.Artillery);
            while (person.Waypoint < person.Route.Length && distance > 0)
            {
                Vector2 target = person.Route[person.Waypoint], delta = target - person.Position;
                float length = delta.magnitude;
                if (length > .000001f)
                {
                    person.Facing = delta / length;
                    person.Walking = true;
                    if (length > distance)
                    {
                        person.Position += person.Facing * distance;
                        return false;
                    }
                }
                person.Position = target;
                distance -= length;
                person.Waypoint++;
            }
            if (person.Waypoint < person.Route.Length) return false;
            ClearRoute(person);
            return true;
        }

        public void Tick(float dt) => Tick(dt, WorkWorld?.Day ?? 0, 1);

        public void Tick(float dt, double gameDay, float sunAltitude)
        {
            UpdateWallContact(dt);
            bool firstNight = !observedSun && sunAltitude < NightWatchStart;
            SampleNightWatch(gameDay, sunAltitude);
            observedSun = true;
            if (dt <= 0)
            {
                if (firstNight) foreach (var person in People)
                    if (!person.OnWallWalk && !OnWatch(person) && (person.GuardRole == TownGuardRole.Civilian || person.Carrying.IsEmpty))
                        ReturnHome(person, 0, true);
                return;
            }
            DeployAtBreach(dt);
            Lot site = Current;
            bool staffed = false;
            if (!IsNight)
                foreach (var member in People)
                    if (FitWorker(member)) { staffed = true; break; }
            if (staffed) TryStartAutomaticFortifications();
            int wallSection = FortificationBuildingSection;
            var foreman = staffed && wallSection >= 0 ? FindWallBuilder(site != null) : null;
            float buildingWork = 0, wallWork = 0;
            int count = People.Length, first = nextResident;
            if (count > 0 && navigation != null && navigation.CanRequestResidentPath) nextResident = (first + 1) % count;
            for (int offset = 0; offset < count; offset++)
            {
                var person = People[(first + offset) % count];
                person.Walking = false;
                if (person != foreman) LeaveWallWork(person);
                if (person.OnWallWalk) { WalkRampart(person, dt); continue; }
                if (person.GuardRole == TownGuardRole.Infantry) { Watch(person, dt, firstNight); continue; }
                if (IsFieldTroop(person.GuardRole)) { Muster(person,dt,firstNight); continue; }
                if (IsNight) { ReturnHome(person, dt, firstNight); continue; }
                if (!FitWorker(person))
                {
                    // Retain any undelivered load. NextTask unloads it first
                    // once this resident can return to the work roster.
                    if (person.Task != Activity.Rest) ChangeWork(person, Activity.Rest);
                    person.Remaining = 1f;
                    continue;
                }
                if (person.Sleeping || person.Task == Activity.GoHome)
                {
                    ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
                    person.Remaining = .35f + person.Index * .13f;
                }
                if (person == foreman)
                {
                    bool hammering = person.HammeringWall && person.WallSection == wallSection;
                    if (TryAttendFortification(person, dt))
                    {
                        if (hammering && person.HammeringWall) wallWork += dt * WallWorkPerSecond;
                        continue;
                    }
                }
                if (IsProduction(person.Task)) { Produce(person, dt); continue; }
                if (person.Task == Activity.Unload) { Unload(person, dt); continue; }
                switch (person.Task)
                {
                    case Activity.Collect:
                        if ((person.Position - Depot(person.Index)).sqrMagnitude > .0001f && !Travel(person, Depot(person.Index), dt)) break;
                        person.Remaining -= dt;
                        if (person.Remaining <= 0) NextTask(person);
                        break;
                    case Activity.Deliver:
                        if (site == null || person.Destination != Completed)
                        {
                            ChangeWork(person, Activity.Return);
                            break;
                        }
                        if (Travel(person, Door(site, person.Index), dt))
                        {
                            ChangeWork(person, Activity.Build);
                            person.Walking = false;
                            person.Remaining = 2.1f + .19f * person.Index;
                            person.Facing = (site.Position - person.Position).normalized;
                            person.Loads++;
                        }
                        break;
                    case Activity.Build:
                        if (site == null || person.Destination != Completed)
                        {
                            ChangeWork(person, Activity.Return);
                            break;
                        }
                        if (!AtBuildingDoor(person, site))
                        {
                            ChangeWork(person, Activity.Deliver);
                            break;
                        }
                        buildingWork += Mathf.Clamp(person.Remaining, 0, dt) * BuildingWorkPerSecond;
                        person.Remaining -= dt;
                        if (person.Remaining <= 0) ChangeWork(person, Activity.Return);
                        break;
                    case Activity.Return:
                        if (Travel(person, Depot(person.Index), dt))
                        {
                            person.Task = Activity.Collect;
                            person.Remaining = .65f + .09f * person.Index;
                        }
                        break;
                    case Activity.Visit:
                        Stroll(person,dt);
                        break;
                    case Activity.Rest:
                        person.Remaining -= dt;
                        if (person.Remaining <= 0) ChangeWork(person, Site == null && Current == null ? Activity.Visit : Activity.Collect);
                        break;
                }
            }
            if (buildingWork > 0) CreditBuildingWork(site, buildingWork);
            if (wallWork > 0) CreditWallSection(wallSection, wallWork);
            SyncExpansionSiegeGates(UnderSiegeBlockade);
            if (staffed) AdvanceUrbanGrowth(dt, Site?.Population ?? Math.Max(6, People.Length * 12), liveForeground: true);
        }

        public string Describe(Resident person)
        {
            if (person.BreachPost >= 0 && ActiveBreachSection >= 0)
            {
                string face = TownFortifications.GateNames[ActiveBreachSection / TownFortifications.SectionsPerSide].Substring(0, 1);
                return person.BreachFighting ? "正在" + face + "墙缺口迎击敌军" : person.AtPost ?
                    "正在" + face + "墙缺口驻守" : "正赶往" + face + "墙缺口增援";
            }
            if (person.WallSide >= 0)
            {
                string side = TownFortifications.GateNames[person.WallSide].Substring(0, 1) + "墙";
                if (person.WallFighting) return "正在" + side + (WallDrillActive ? "与训练对手交锋" : "迎击攻城步兵");
                if (person.OnWallWalk && (!WantsWall(person) || person.WallOrder != WallOrderFor(person))) return "正沿" + side + "的内梯下城";
                if (person.AtPost) return "在" + side + (WallContactSide == person.WallSide ? "墙头迎敌" : "墙头值守");
                return person.OnWallWalk ? "正沿" + side + "的步道前往战位" : "正沿街前往" + side + "内梯";
            }
            if (person.Task == Activity.Guard)
            {
                string gate = TownFortifications.GateNames[person.WatchGate];
                return person.AtPost ? "正在" + gate + "值守" : "正前往" + gate + "换岗";
            }
            if (person.Task == Activity.Muster) return person.WorkingAtSource ? "在"+StrollPlace(person.Destination)+"集结待命" :
                person.HasGoal ? "前往"+StrollPlace(person.Destination)+"集结" : "正在准备集结";
            if (person.GuardRole != TownGuardRole.Civilian && person.Task == Activity.GoHome)
                return person.GuardRole == TownGuardRole.Infantry ? "已交班，正在回家休息" : "已收操，正在回家休息";
            if (!IsNight && person.AttendingWall) return person.HammeringWall ? "正在修筑城防" : "正前往城墙工地";
            switch (person.Task)
            {
                case Activity.Sleep: return person.SleepingOutdoors ? "在拓荒营地露宿" : "在" + Lots[HomeLot(person)].Name + "内歇息";
                case Activity.GoHome: return "天色渐暗，正步行回" + (PioneerFounded && Completed == 0 ? "拓荒营地" : Lots[HomeLot(person)].Name);
                case Activity.Farm: return (person.WorkingAtSource ? "正在" : "前往田间") + (Beds[person.Bed].Sown ? "收割谷物" : "播种");
                case Activity.Forage: return person.WorkingAtSource ? "正在采摘熟果" : "正走向结果的树";
                case Activity.Fell: return person.WorkingAtSource ? "正在伐木" : "正走向林地";
                case Activity.Hunt: return person.WorkingAtSource ? "正在捕猎" : "正追踪野生猎物";
                case Activity.Quarry: return person.WorkingAtSource ? "正在采石" : "正前往采石场";
                case Activity.MineGold: return person.WorkingAtSource ? "正在采金矿" : "正前往金矿";
                case Activity.MineIron: return person.WorkingAtSource ? "正在采铁矿" : "正前往铁矿";
                case Activity.Unload: return "正将" + CargoLabel(person.Carrying) + (PioneerFounded && !HasCompletedTownHall &&
                    (person.Carrying.Grain <= 0 || Completed <= granaryIndex) ? "送至拓荒料场" : person.Carrying.Grain>0 || Village ? "送至粮仓" : "送至城镇中心");
                case Activity.Collect: return PioneerFounded && !HasCompletedTownHall ? "在拓荒料场领取物料" : "在" + Lots[Math.Max(0, HallLotIndex)].Name + "前领取物料";
                case Activity.Deliver: return "运送材料至" + Current?.Name;
                case Activity.Build: return "正在营建" + Current?.Name;
                case Activity.Return: return PioneerFounded && !HasCompletedTownHall ? "返回拓荒料场" : "沿街返回" + Lots[Math.Max(0, HallLotIndex)].Name;
                case Activity.Visit: return person.HasGoal ? "沿街散步，前往" + StrollPlace(person.Destination) : "准备沿街散步";
                default: return "在" + StrollPlace(person.Destination) + "歇脚";
            }
        }
    }
}
