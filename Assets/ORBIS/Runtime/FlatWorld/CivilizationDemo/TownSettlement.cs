using UnityEngine;

namespace Orbis.Flat
{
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

        internal enum Activity { Collect, Deliver, Build, Return, Visit, Rest, GoHome, Sleep, Farm, Forage, Fell, Hunt, Unload }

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

            public Resident(string name, string trade, int age, int index)
            {
                Name = name; Trade = trade; Age = age; Index = index;
                Position = Depot(index);
                Facing = Vector2.down;
                Remaining = .5f + index * .44f;
            }
        }

        public readonly string Name;
        public readonly Vector2 Origin;
        public readonly Lot[] Lots;
        public readonly Resident[] People;
        TownAstarNavigation navigation;
        readonly int initialCompleted;
        public int Completed { get; private set; }
        public Lot Current => Completed < Lots.Length ? Lots[Completed] : null;

        public TownSettlement(string name, Vector2 origin, bool established, bool village = false)
        {
            Name = name; Origin = origin; Village = village;
            Lots = village ? new[] {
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
            People = village
                ? new[] { new Resident("陈谷", "农户", 33, 0), new Resident("阿禾", "脚夫", 25, 1),
                          new Resident("木生", "木匠", 40, 2) }
                : established
                ? new[] { new Resident("杜仲", "木匠", 34, 0), new Resident("柳青", "泥瓦匠", 28, 1),
                          new Resident("周禾", "脚夫", 21, 2), new Resident("蔡石", "石匠", 42, 3) }
                : new[] { new Resident("沈舟", "木匠", 31, 0), new Resident("阿棠", "泥瓦匠", 26, 1),
                          new Resident("田丰", "脚夫", 22, 2), new Resident("许衡", "石匠", 37, 3),
                          new Resident("林秋", "木匠", 29, 4), new Resident("陶安", "学徒", 18, 5) };
            var field = village ? new Vector2(-5.75f, 3.65f) : new Vector2(-4.7f, 9.9f);
            Beds = new[] { new CropBed(field + Vector2.left * 1.30f), new CropBed(field), new CropBed(field + Vector2.right * 1.30f) };
            granaryIndex = System.Array.FindIndex(Lots, lot => lot.Kind == TownBuildingKind.Granary);
            initialCompleted = established ? (village ? 3 : 4) : 1;
            Restart();
        }

        public void Restart() => ResetBuildings(initialCompleted);

        public void RestartFromHall() => ResetBuildings(1);

        void ResetBuildings(int completed)
        {
            Completed = completed;
            for (int i = 0; i < Lots.Length; i++) Lots[i].Done = i < Completed ? Lots[i].Work : 0;
            foreach (var person in People)
            {
                person.Position = Depot(person.Index);
                person.Facing = Vector2.down;
                person.Destination = person.Loads = person.Visits = 0;
                person.VisitOffset = 0;
                person.Remaining = .5f + person.Index * .44f;
                person.Walking = false;
                ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
            }
        }

        static Vector2 Depot(int i) => new Vector2(-2.15f + .85f * i, .98f - (i % 2) * .32f);
        static Vector2 Door(Lot lot, int i)
        {
            float doorX = lot.Kind == TownBuildingKind.Cottage ? .48f : lot.Kind == TownBuildingKind.Workshop ? -.91f : 0f;
            float apron = lot.Kind == TownBuildingKind.Hall ? 3.58f : lot.Kind == TownBuildingKind.Cottage ? 2.35f : 2.65f;
            return lot.Position + new Vector2(doorX + (i - 2.5f) * .33f, -apron);
        }

        internal void BindNavigation(TownAstarNavigation service)
        {
            navigation = service;
            foreach (Resident person in People) ClearRoute(person);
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
                if (person.RouteRetry > 0) return false;
                if (!navigation.TryFindLocal(this, person.Position, goal, out var path))
                {
                    // Keep the resident at a valid position. Re-query a blocked worksite;
                    // an off-duty visitor can choose another destination on the next tick.
                    person.RouteRetry = 1.2f + .09f * person.Index;
                    if (person.Task == Activity.Visit)
                    {
                        person.VisitOffset++;
                        person.Task = Activity.Rest;
                        person.Remaining = person.RouteRetry;
                    }
                    return false;
                }
                person.Route = path;
            }
            float distance = dt * (2.05f + (person.Index % 3) * .21f);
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
            GameDay = gameDay;
            bool firstNight = !observedSun && sunAltitude < -.055f;
            if (sunAltitude < -.055f) IsNight = true;
            else if (sunAltitude > .015f) IsNight = false;
            observedSun = true;
            if (dt <= 0)
            {
                if (firstNight) foreach (var person in People) ReturnHome(person, 0, true);
                return;
            }
            Lot site = Current;
            foreach (Resident person in People)
            {
                person.Walking = false;
                if (IsNight) { ReturnHome(person, dt, firstNight); continue; }
                if (person.Sleeping || person.Task == Activity.GoHome)
                {
                    ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
                    person.Remaining = .35f + person.Index * .13f;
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
                        if (site != null && Travel(person, Door(site, person.Index), dt))
                        {
                            person.Task = Activity.Build;
                            person.Remaining = 2.1f + .19f * person.Index;
                            person.Facing = (site.Position - person.Position).normalized;
                            person.Loads++;
                        }
                        break;
                    case Activity.Build:
                        if (site != null) site.Done = Mathf.Min(site.Work, site.Done + dt * (1 + .08f * (person.Index % 3)));
                        person.Remaining -= dt;
                        if (person.Remaining <= 0) person.Task = Activity.Return;
                        break;
                    case Activity.Return:
                        if (Travel(person, Depot(person.Index), dt))
                        {
                            person.Task = Activity.Collect;
                            person.Remaining = .65f + .09f * person.Index;
                        }
                        break;
                    case Activity.Visit:
                        person.Destination = (person.Index + person.Visits * 3 + person.VisitOffset + 1) % Lots.Length;
                        if (Travel(person, Door(Lots[person.Destination], person.Index), dt))
                        {
                            person.Task = Activity.Rest;
                            person.Remaining = 2 + person.Index;
                            person.Visits++;
                            person.VisitOffset = 0;
                        }
                        break;
                    case Activity.Rest:
                        person.Remaining -= dt;
                        if (person.Remaining <= 0) ChangeWork(person, Site == null ? Activity.Visit : Activity.Collect);
                        break;
                }
            }
            if (site == null || site.Done < site.Work) return;
            Completed++;
            foreach (Resident person in People)
                if (person.Task == Activity.Deliver || person.Task == Activity.Build) ChangeWork(person, Activity.Return);
        }

        public string Describe(Resident person)
        {
            switch (person.Task)
            {
                case Activity.Sleep: return "在" + Lots[HomeLot(person)].Name + "内歇息";
                case Activity.GoHome: return "天色渐暗，正步行回" + Lots[HomeLot(person)].Name;
                case Activity.Farm: return (person.WorkingAtSource ? "正在" : "前往田间") + (Beds[person.Bed].Sown ? "收割谷物" : "播种");
                case Activity.Forage: return person.WorkingAtSource ? "正在采摘熟果" : "正走向结果的树";
                case Activity.Fell: return person.WorkingAtSource ? "正在伐木" : "正走向林地";
                case Activity.Hunt: return person.WorkingAtSource ? "正在捕猎" : "正追踪野生猎物";
                case Activity.Unload: return "正将" + CargoLabel(person.Carrying) + "送至仓棚";
                case Activity.Collect: return "在" + Lots[0].Name + "前领取物料";
                case Activity.Deliver: return "运送材料至" + Current?.Name;
                case Activity.Build: return "正在营建" + Current?.Name;
                case Activity.Return: return "沿街返回" + Lots[0].Name;
                case Activity.Visit: return "前往" + Lots[person.Destination].Name;
                default: return "在" + Lots[person.Destination].Name + "歇脚";
            }
        }
    }
}
