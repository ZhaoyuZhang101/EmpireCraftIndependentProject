#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Orbis.Flat
{
    internal static class TownDevelopmentRegression
    {
        internal static void CheckCityStyle(TownSite site)
        {
            var data = EmpireCraft.Core.CityExtension.GetOrCreate(site.City);
            string saved = data.map_style;
            bool manual = data.map_style_by_hand;
            int camp = data.map_style_camp;
            try
            {
                data.map_style_by_hand = false;
                data.map_style = "huaxia";
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Xizang") == "Xizang", "Specific culture lost to broad style");
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Arab") == "huaxia", "Conquest changed an established architectural style");
                data.map_style_by_hand = true;
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Manzhou") == "huaxia", "Manual urban style ignored");
                data.map_style = "nomad"; data.map_style_camp = 2;
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Youmu") == "nomad_winter", "Winter camp override lost");
                var village = new EmpireCraft.Core.RuralSettlement { style = "persia", style_by_hand = true };
                Check(TownSiteCatalog.ArchitectureFor(site.City, village, "Arab") == "persia", "Manual rural style ignored");
                village.yurt = true;
                Check(TownSiteCatalog.ArchitectureFor(site.City, village, "Arab") == "yurt", "Yurt settlement lost its model");
            }
            finally { data.map_style = saved; data.map_style_by_hand = manual; data.map_style_camp = camp; }
        }

        internal static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            Check(TownSettlement.DaylightDays(0, .25, 0, 0) == 0, "Greenwich midnight is dark");
            Check(TownSettlement.DaylightDays(.25, .75, 0, 0) == .5, "Equatorial daylight");
            Check(Math.Abs(TownSettlement.DaylightDays(0, .25, Math.PI, 0) - .25) < 1e-6, "Dateline daylight");
            Check(TownSettlement.DaylightDays(170, 171, 1, 1.55) == 1 && TownSettlement.DaylightDays(350, 351, 1, 1.55) == 0, "Polar day and night");
            double all = TownSettlement.DaylightDays(121.37, 493.88, .8, 1.09), split = 0;
            for (double d = 121.37; d < 493.88; d += .373)
                split += TownSettlement.DaylightDays(d, Math.Min(493.88, d + .373), .8, 1.09);
            Check(Math.Abs(all - split) < 1e-8, "Daylight scheduling depends on batch boundaries");
            var root = new GameObject("Town development regression");
            try
            {
                using var nav = new TownAstarNavigation(root.transform);
                var near = new TownSettlement("观察", Vector2.zero, false);
                var far = new TownSettlement("未查看", Vector2.zero, false);
                nav.BindTown(near);
                for (int frame = 0; frame < 1600; frame++)
                {
                    near.AdvanceDevelopment(.05, 1000);
                    nav.BeginResidentFrame(2);
                    near.Tick(.05f, frame / 2400d, 1);
                    Check(nav.ResidentSearchesThisFrame <= nav.ResidentRequestsThisFrame && nav.ResidentRequestsThisFrame <= 2,
                        "Resident A* request cap exceeded");
                }
                far.AdvanceDevelopment(80, 1000);
                Check(far.People.Length == 0 && near.Completed == far.Completed && near.Completed > 1 &&
                    Math.Abs(far.FortificationWork - near.FortificationWork) < 1e-6 &&
                    near.Lots.Select(b => b.Done).SequenceEqual(far.Lots.Select(b => b.Done)), "Construction depends on camera/individuals");
                nav.UnbindTown(near);
                var recovered = new TownSettlement("重建", Vector2.zero, false);
                recovered.RestoreWork(far.CaptureWork());
                Check(recovered.People.Length == 0 && recovered.CaptureWork().SequenceEqual(far.CaptureWork()), "Unvisited save round trip");
                var legacy = new TownSettlement("旧档", Vector2.zero, true);
                legacy.RestoreWork(LegacySix());
                Check(legacy.Completed == 1 && !legacy.FortificationsStarted && legacy.People.Length == 0, "Legacy construction migration");
                Check(legacy.Lots[1].Position.x == -7 && legacy.Lots[2].Position.x == 8, "New-city legacy street plan flipped after a month boundary");
                nav.BindTown(legacy);
                var carrier = legacy.People[5];
                Check(carrier.Name == "陶安" && carrier.Age == 18 && carrier.Carrying.Wood == 7 && carrier.Task == TownSettlement.Activity.Unload,
                    "V1 carrier lost when current settlement template has four workers");
                legacy.AdvanceDevelopment(400, 5000);
                Check(legacy.SetGateClosed(0, true), "Gate save setup");
                nav.UnbindTown(legacy);
                byte[] payload = legacy.CaptureWork();
                recovered.RestoreWork(payload);
                Check(recovered.CaptureWork().SequenceEqual(payload), "Fortifications or resident identity changed on load");
                recovered.RestoreWork(payload.Take(payload.Length - 3).ToArray());
                Check(recovered.CaptureWork().SequenceEqual(payload), "Partial save applied");
                nav.BindTown(recovered);
                Check(recovered.People[5].Name == carrier.Name && recovered.People[5].Carrying.Wood == 7 &&
                    recovered.GateClosed(0), "Re-entering lost carried cargo or closed gate");
                nav.UnbindTown(recovered);
                CheckGuardRecords(nav);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("Town development PASS | independent daylight construction, bounded A*, legacy crew and cargo, wall save round trip");
        }

        static void CheckGuardRecords(TownAstarNavigation nav)
        {
            var town = new TownSettlement("守门值班", Vector2.zero, false);
            town.RestoreWork(LegacyTwo());
            Check(town.LayoutPlan == 0 && town.Lots[1].Position.x == 7 &&
                town.CompletedFortificationTier == 1 && town.GateClosed(1), "V2 lost its established street plan or closed gate");
            nav.BindTown(town);
            var person = town.People[0];
            Check(person.Name == "旧城木匠" && person.GuardRole == TownGuardRole.Civilian, "V2 civilian migration");
            Check(!town.AssignGuard(0, TownGuardRole.Artillery) && !town.AssignGuard(0, TownGuardRole.Cavalry),
                "An unresearched arm was available");
            Check(town.AssignGuard(0, TownGuardRole.Archer), "Cannot assign a resident to the watch");
            Check(!person.NightShift && town.ChangeWatchShift(0) && person.NightShift, "Cannot change the new guard's shift");
            Check(person.Trade == "木匠" && person.Carrying.Wood == 3 && person.Task == TownSettlement.Activity.Unload,
                "Guard assignment lost the original trade or undelivered cargo");
            Check(town.TryUpgradeFortifications(), "Cannot upgrade a migrated wall");
            town.AdvanceDevelopment(49, 800);
            var payload = town.CaptureWork();
            nav.UnbindTown(town);
            var loaded = new TownSettlement("已读", Vector2.zero, false);
            loaded.RestoreWork(payload);
            Check(loaded.CaptureWork().SequenceEqual(payload) && loaded.People.Length == 0 &&
                loaded.FortificationTargetTier == 2 && loaded.CompletedFortificationTier == 1, "V3 guard and unfinished upgrade round trip");
            foreach (int trim in new[] {1, 6, 13, payload.Length / 2})
            {
                loaded.RestoreWork(payload.Take(payload.Length - trim).ToArray());
                Check(loaded.CaptureWork().SequenceEqual(payload), "Truncated V3 partially mutated the town");
            }
            nav.BindTown(loaded);
            Check(loaded.People[0].GuardRole == TownGuardRole.Archer && loaded.People[0].NightShift && loaded.AssignGuard(0, TownGuardRole.Civilian) &&
                loaded.People[0].Name == person.Name && loaded.People[0].Trade == person.Trade &&
                loaded.People[0].Carrying.Wood == 3, "Retiring the guard replaced the citizen or its cargo");
            nav.UnbindTown(loaded);
        }

        // Independent shipped V2 record: one named worker carrying lumber and a completed wall.
        static byte[] LegacyTwo()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(0x32574E54); w.Write(false); w.Write(true); w.Write(false); w.Write(20.5);
            w.Write(1); w.Write(8);
            for (int i = 0; i < 8; i++) w.Write(i == 0 ? 1f : 0f);
            w.Write(3); for (int i = 0; i < 3; i++) w.Write(double.NaN);
            w.Write(1); w.Write("旧城木匠"); w.Write("木匠"); w.Write(30); w.Write((byte)TownSettlement.Activity.Unload);
            for (int k = 0; k < 5; k++) w.Write(0f);
            for (int k = 0; k < 8; k++) w.Write(0);
            w.Write(0f); w.Write(0f); w.Write(false);
            w.Write(3); for (int k = 0; k < 4; k++) w.Write(0);
            w.Write(true); w.Write(120f); w.Write((byte)2); w.Write(0d); w.Write(true);
            return stream.ToArray();
        }

        // The shipped V1 payload did not write identities or wall state. Build it
        // independently of today's serializer to exercise a real migration boundary.
        static byte[] LegacySix()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(0x31574E54); w.Write(false); w.Write(true); w.Write(false); w.Write(12.5);
            w.Write(1); w.Write(8);
            for (int i = 0; i < 8; i++) w.Write(i == 0 ? 1f : 0f);
            w.Write(3); for (int i = 0; i < 3; i++) w.Write(double.NaN);
            w.Write(6);
            for (int i = 0; i < 6; i++)
            {
                w.Write((byte)TownSettlement.Activity.Collect);
                for (int k = 0; k < 5; k++) w.Write(0f);
                for (int k = 0; k < 8; k++) w.Write(0);
                w.Write(0f); w.Write(0f); w.Write(false);
                w.Write(i == 5 ? 7 : 0); for (int k = 0; k < 4; k++) w.Write(0);
            }
            return stream.ToArray();
        }
    }
}
#endif
