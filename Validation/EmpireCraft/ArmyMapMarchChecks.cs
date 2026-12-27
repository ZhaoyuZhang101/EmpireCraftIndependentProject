// dotnet run --project Validation/EmpireCraft -c Release -- --group ArmyMapMarch
using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Only the headless validation project compiles these drivers into Core.
    public static partial class CorpsSystem
    {
        internal static void PayMapTestMonth(CorpsData corps, int month)
        {
            _lastSecond = month * 5d;
            MarchBeat(corps, 5);
        }
    }

    public static partial class EeCityMilitarySystem
    {
        internal static void PayMapTestVoyage(EmpireWorld world, FleetData fleet)
        {
            EnsureWorld(world);
            fleet.zone_id = AdvanceSeaCourse(world.Map, fleet, fleet.zone_id, fleet.ee_course_tile, 4);
        }
    }
}

public static partial class RulesChecks
{
    public static void ArmyMapMarch()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        PortedSystems.Reset();
        var w = Start(FlatGenerator.Generate(256, 128, "EE-WARFARE-WORLD", TerrainPreset.Continents, default));
        w.Activate();
        try
        {
            var realm = w.LiveRealms.First(r => r.Capital != null);
            int start = Enumerable.Range(0, w.Map.Count - 15).First(t =>
                t % w.Width < w.Width - 14 && Enumerable.Range(t, 11).All(w.Map.Walkable));
            var c = new CorpsData
            {
                id = w.TakeRecordId(), kingdom_id = realm.Id, home_city_id = realm.Capital.Id,
                zone_id = start, target_zone_id = start + 9, task = "march",
                strength = 830, full = 830, org = 95, arm = (int)CorpsArmSystem.Arm.Infantry,
                march_progress = .99f
            };
            CorpsSystem.Of(realm).Add(c);
            Check(!CorpsSystem.TryMapMarchLeg(c, 0, out _, out _, out _), "A distant order alone is not a route");
            c.target_zone_id = start + 1;
            Check(CorpsSystem.TryMapMarchLeg(c, 0, out int a, out int b, out float p) &&
                a == start && b == start + 1 && p == .99f, "Adjacent order uses the paid fraction");
            c.march_progress = 1.35f;
            Check(!CorpsSystem.TryMapMarchLeg(c, 0, out _, out _, out _), "Deferred path budget is not distance");
            c.march_progress = .99f;
            c.target_zone_id = start + 9;

            const int samples = 120;
            int months = 0;
            double x = 0, y = 0, worst = 0;
            for (int month = 0; month < 45; ++month)
            {
                CorpsSystem.PayMapTestMonth(c, month);
                bool arrived = c.zone_id == c.target_zone_id;
                var snapshot = Newtonsoft.Json.JsonConvert.SerializeObject(c);
                for (int i = 0; i <= samples; ++i)
                {
                    bool valid = CorpsSystem.TryMapMarchLeg(c, month + i / (double)samples, out a, out b, out p);
                    Check(valid != arrived, "Motion must stop at the paid destination");
                    if (arrived) { a = b = c.zone_id; p = 0; }
                    if (i == 0 && valid)
                        Check(a == c.zone_id && p == c.march_progress, "Month boundary double counted a settled beat");
                    double u = a % w.Width + (b % w.Width - a % w.Width) * p;
                    double v = a / w.Width + (b / w.Width - a / w.Width) * p;
                    if (month > 0 || i > 0)
                    {
                        double distance = Math.Sqrt((u - x) * (u - x) + (v - y) * (v - y));
                        worst = Math.Max(distance, worst);
                        Check(distance < (i == 0 ? .00001 : .007), "Army jumped within or across a settled month");
                    }
                    x = u; y = v;
                    if (arrived) break;
                }
                Check(snapshot == Newtonsoft.Json.JsonConvert.SerializeObject(c), "Map moved or changed a saved corps");
                if (arrived) break;
                months++;
            }
            Check(months > 4 && c.zone_id == c.target_zone_id, "Real march did not reach its destination");
            c.target_zone_id = c.zone_id + 1;
            c.embarked = true;
            Check(!CorpsSystem.TryMapMarchLeg(c, months, out _, out _, out _), "Embarked army rendered on land");
            c.embarked = false;
            c.pocket_months = 1;
            Check(!CorpsSystem.TryMapMarchLeg(c, months, out _, out _, out _), "Encircled army kept walking");

            int sea = Enumerable.Range(w.Map.Count / 3, w.Map.Count / 3).First(t =>
                t % w.Width + 6 < w.Width && Enumerable.Range(t, 6).All(s => EeCityMilitarySystem.IsSeaTile(w.Map, s)));
            var fleet = new FleetData {id=w.TakeRecordId(), zone_id=sea, ee_course_tile=sea+5, warships=10};
            EeCityMilitarySystem.PayMapTestVoyage(w, fleet);
            int cursor = sea;
            for (int i = 1; i <= 4; i++)
            {
                Check(EeCityMilitarySystem.TryMapSailedStep(fleet, cursor, out int next) && next == sea + i,
                    "Missed a traversed water cell");
                cursor = next;
            }
            Check(fleet.zone_id == cursor && !EeCityMilitarySystem.TryMapSailedStep(fleet, cursor, out _),
                "The marker sailed ahead of the fleet");
            fleet.ee_course_tile = sea;
            Check(!EeCityMilitarySystem.TryMapSailedStep(fleet, sea, out _), "Changed course reused stale path");
            Console.WriteLine($"Army map march {checks} checks passed, id={c.id}, months={months}, maxStep={worst:F7}");
        }
        finally { EmpireWorld.Current = null; }
    }
}
