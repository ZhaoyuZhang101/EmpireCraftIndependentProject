#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Unity.Collections;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownScalePlayValidation
    {
        public static void CheckBreachAssets()
        {
            TownWallWalkRegression.Run();
            TownSiegeArtRegression.Run();
            TownWallEncounterArtRegression.Run();
            TownHanImpactRegression.Run();
            TownResidentShadowRegression.Run();
            Orbis.Editor.TownFortificationArtValidation.Run();
        }

        // -townBreach runs a disposable siege in the ordinary Earth scene via month-end combat.
        static IEnumerator CheckBreachBattle(FlatWorldApp app, TownCivilizationDemo layer, TownSite site)
        {
            Stage("artillery at a town with all four gates shut");
            var town = layer.DevelopmentAt(site.Key);
            var world = layer.Empire;
            var paths = layer.ResidentNavigation;
            var seat = world.CellAt(site.Tile);
            var approaches = new[] { seat.Down, seat.Right, seat.Up, seat.Left };
            int side = Array.FindIndex(approaches, cell => cell != null && cell != seat && !cell.IsWater);
            Require(side >= 0, "Test city needs a dry approach for the artillery");
            bool record = Environment.GetCommandLineArgs().Contains("-recordTownBreach");
            bool wasPaused = app.SetFieldSaveTestPause(true);
            float oldStep = Time.captureDeltaTime;
            if (record) { Time.captureFramerate = 24; Directory.CreateDirectory(Path.Combine(Folder, "BreachFilm")); }
            app.World.Day = Math.Floor(app.World.Day) + .48 - site.Location.Longitude / (2 * Math.PI);
            town.StartFortifications();
            town.AdvanceFortifications(TownFortifications.TotalWork);
            for (int i = 0; i < 4; i++) Require(town.SetGateClosed(i, true), "Could not close gate " + i);
            town.AdvanceGateMotion(2);
            app.Navigation.BeginTownView(site.Location, 820, app.CalendarDay);
            while (layer.DetailView?.Site.Key != site.Key || layer.DetailView.Actors == null) yield return null;
            var view = layer.DetailView;
            var nav = app.Navigation;
            foreach (var p in town.People)
            {
                if (p.GuardRole != TownGuardRole.Infantry) Require(town.AssignGuard(p.Index, TownGuardRole.Infantry), "Infantry assignment failed");
                if (p.NightShift) town.ChangeWatchShift(p.Index);
            }
            void Step(float dt = .05f)
            {
                paths.BeginResidentFrame(2);
                town.Tick(dt, app.CalendarDay, 1);
                Require(paths.ResidentRequestsThisFrame <= 2, "Siege exceeded the district search budget");
            }
            for (int i = 0; i < 2400 && !town.People.All(p => p.OnWallWalk && p.AtPost); i++) Step();
            Require(town.People.All(p => p.OnWallWalk && p.AtPost), "Pre-siege wall stations were unreachable");
            foreach (var p in town.People)
                Require(town.OrderWallPost(p.Index, p.WallGuardSection), "Could not give the guard a standing wall order");
            for (int i = 0; i < 10; i++) yield return null;
            var controller = FrontSystem.Controller(seat);
            var enemy = world.LiveRealms.First(r => r.Capital != null && FrontSystem.ModRealm(r) != FrontSystem.ModRealm(controller) &&
                !r.IsOnSameSide(controller));
            if (!FrontSystem.Hostile(enemy, controller)) WorldOps.StartWar(world, enemy, controller);
            CorpsData Company(Realm realm, string task, CorpsArmSystem.Arm arm, float strength, Cell at)
            {
                var corps = new CorpsData { id = world.TakeRecordId(), kingdom_id = realm.Id, home_city_id = realm.Capital.Id,
                    arm = (int)arm, task = task, org = 100, strength = strength, full = strength,
                    zone_id = at.Index, target_zone_id = seat.Index, sector_city_id = site.City.Id };
                CorpsSystem.Of(realm).Add(corps);
                return corps;
            }
            var gun = Company(enemy, "attack", CorpsArmSystem.Arm.Artillery, 50, approaches[side]);
            var hold = Company(controller, "defend", CorpsArmSystem.Arm.Infantry, 130, seat);
            int blockedTopology = paths.FortificationUpdates, section = -1, filmFrame = 0;
            var family = Names.PeopleOf(enemy) ?? "Neutral";
            bool captureAudio = record && AudioRenderer.Start();
            using var pcm = captureAudio ? new BinaryWriter(File.Create(Path.Combine(Folder, "BreachFilm", "stereo.pcm"))) : null;
            if (captureAudio) Require(AudioSettings.speakerMode == AudioSpeakerMode.Stereo, "Recording requires stereo output");
            void Film()
            {
                if (!record) return;
                camera.Render(); Screenshot($"BreachFilm/shot-{filmFrame++:D4}.png");
                if (captureAudio)
                {
                    using var samples = new NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * 2, Allocator.Temp);
                    Require(AudioRenderer.Render(samples), "Could not record the game audio mix");
                    for (int i = 0; i < samples.Length; i++) pcm.Write(samples[i]);
                }
            }
            // Skip the campaign interval between volleys. All three shots run through
            // the real front resolver and the normal local camera, mesh and pose paths.
            for (int salvo = 1; salvo <= 3; salvo++)
            {
                Stage("campaign artillery volley " + salvo);
                world.Month++;
                FrontSystem.BeginMonth(world.Month);
                FrontSystem.EndMonth();
                Require(TownWallDefense.TryGetLastVolley(site.City, site.Key, site.Tile, out var hit) &&
                    hit.Month == world.Month && hit.RealmId == enemy.Id && hit.Section / TownFortifications.SectionsPerSide == side,
                    $"The battery missed its campaign target in month {world.Month}, task={gun.task} strength={gun.strength} org={gun.org}");
                if (section < 0) section = hit.Section;
                Require(hit.Section == section, "Battery changed targets before breaching the wall");
                var wall = town.FortificationLayout.Sections[section];
                if (salvo == 1) nav.BeginTownView(site.Offset(wall.Center - wall.Inward * .5f), 2650, app.CalendarDay);
                int phases = 0;
                if (record) app.SetFieldSaveTestPause(false);
                for (int frame = 0; frame < 76; frame++)
                {
                    if (!record) Step(1f / 24);
                    yield return null;
                    Require(paths.ResidentRequestsThisFrame <= 2, "Artillery exceeded the resident path budget");
                    Require(layer.DetailView == view, "Artillery camera left the settlement");
                    int phase = view.VolleyPhase;
                    if (phase > 0)
                    {
                        phases |= 1 << phase;
                        Require(view.VolleyCrew && view.VolleyCrew.gameObject.activeInHierarchy && view.VolleyCrew.CultureFamily == family,
                            "Visible artillery crew or its culture is missing");
                        Require(view.DisplayedWallDamage(section) == (phase < 4 ? salvo - 1 : salvo),
                            $"Wall changed outside the impact frame: volley={salvo} phase={phase} shown={view.DisplayedWallDamage(section)}");
                    }
                    Require(Enumerable.Range(0,4).All(slot => !view.WallOpponent(slot)) &&
                        Enumerable.Range(0,2).All(slot => !view.BreachOpponent(slot)), "A battery produced phantom assault infantry");
                    Film();
                }
                if (record) app.SetFieldSaveTestPause(true);
                Require((phases & 30) == 30 && view.VolleyCount == salvo, $"Missing artillery phases, mask={phases}, events={view.VolleyCount}");
                Require(town.WallDamageStage(section) == salvo && view.DisplayedWallDamage(section) == salvo, "Wall damage failed to persist");
                var entry = town.FortificationLayout.BreachPoint(section, -1.8f);
                var target = town.FortificationLayout.BreachPoint(section, .9f);
                paths.BeginResidentFrame(2);
                bool pass = paths.TryFindLocal(town, entry, target, out var route) && TownBreachApproach.CrossesOpening(town, section, entry, route);
                Require(pass == (salvo == 3) && town.ClosedGateMask == 15, "Closed wall and breach disagree with the A* graph");
                Require(paths.FortificationUpdates - blockedTopology == (salvo == 3 ? 1 : 0), "Graph changed before collapse or rebuilt multiple times");
                Report($"PASS month {world.Month}, wall section {section}, damage {salvo}/3, four firing phases, gate mask {town.ClosedGateMask}, A* crossing={pass}");
            }
            Stage("infantry entering the breach and sentries leaving the wall");
            Require(FrontSystem.Controller(seat) == controller && town.ActiveBreachSection == section, "Guns captured the test city or guards ignored the opening");
            var assault = Company(enemy, "attack", CorpsArmSystem.Arm.Infantry, 45, approaches[side]);
            var shape = town.FortificationLayout.Sections[section];
            if (record) nav.FocusTownView(site.Offset(shape.Center + shape.Inward * .65f), 3950, app.CalendarDay);
            int outside = 0, inside = 0;
            bool exchanged = false;
            int framesInContact = 0;
            if (record) app.SetFieldSaveTestPause(false);
            for (int frame = 0; frame < 1000; frame++)
            {
                if (!record) Step(1f / 24);
                yield return null;
                for (int slot = 0; slot < TownBreachApproach.Slots; slot++)
                {
                    if (!view.BreachOpponent(slot) || !town.BreachAssault.TryPose(slot, out var at, out _, out _)) continue;
                    float distance = Vector2.Dot(at - shape.Center, shape.Inward);
                    if (distance < -.1f) outside |= 1 << slot;
                    if (distance > .1f) inside |= 1 << slot;
                }
                exchanged = town.People.Count(p => p.AtPost && p.BreachFighting && p.BreachPost >= 0 && !p.OnWallWalk &&
                    view.Actors[p.Index].HasWallPose && view.BreachOpponent(p.BreachPost) && view.BreachOpponent(p.BreachPost).HasWallPose) == 2;
                if (exchanged) framesInContact++;
                Film();
                if (framesInContact >= 120 && view.HanContacts >= 3 && view.HanDeflections > 0 && view.HanVisibleCues > 0) break;
            }
            if (record) app.SetFieldSaveTestPause(true);
            if (captureAudio) { AudioRenderer.Stop(); pcm.Flush(); }
            Require(view.HanSwings >= 3 && view.HanContacts >= 3 && view.HanDeflections > 0 && view.HanVisibleCues > 0,
                $"HanRT produced no visible exchange: swings={view.HanSwings}, contacts={view.HanContacts}, deflections={view.HanDeflections}, cues={view.HanVisibleCues}");
            int pausedContacts = view.HanContacts, pausedCues = view.HanVisibleCues;
            for (int i = 0; i < 12; i++) yield return null;
            Require(view.HanContacts == pausedContacts && view.HanVisibleCues == pausedCues, "Paused encounter continued hitting");
            Require(assault.strength == 45, "Street-level contacts charged the campaign twice");
            Report($"PASS HanRT at the breach: {view.HanSwings} swings, {view.HanContacts} contacts including {view.HanDeflections} deflections, {view.HanVisibleCues} visible effects, paused counts stable, attack strength {assault.strength}, recorded audio {captureAudio} at {AudioSettings.outputSampleRate} Hz");
            Require(exchanged && outside == 3 && inside == 3 && town.People.Any(p => p.WallSide >= 0 && p.AtPost),
                $"Missing guard interception or actual crossing: outside={outside}, inside={inside}, section={town.ActiveBreachSection}, " +
                string.Join(" / ", town.People.Select(p => $"{p.Index} wall={p.WallSide} order={p.OrderedWallSection} breach={p.BreachPost} pos={p.Position} fight={p.BreachFighting}")));
            camera.Render(); Screenshot("breach-engagement.png");
            Report("PASS two enemy infantry crossed the wall plane into the city, two sentries intercepted on foot, other wall stations remained manned");
            var session = view.HanSession;
            Require(session != null, "Close infantry are missing their combat session");
            if (!record)
            {
                app.SetFieldSaveTestPause(false);
                using var cpu = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "ORBIS.Towns.Tick", 1);
                int oldContacts = view.HanContacts;
                var sample = Measure("two active HanRT duels at a breach", paths, cpu, 2);
                float lastTick = town.WallContactSeconds, lastRender = view.PresentedCombatClock;
                int betweenTicks = 0;
                while (sample.MoveNext())
                {
                    yield return null;
                    if (town.WallContactSeconds == lastTick && view.PresentedCombatClock > lastRender) betweenTicks++;
                    lastTick = town.WallContactSeconds; lastRender = view.PresentedCombatClock;
                }
                Require(view.HanContacts > oldContacts, "Performance sample lost its fighting pairs");
                Require(betweenTicks > 0, "Strike presentation remained locked to the district's 20 Hz clock");
                Report($"HanRT source initialization on the worker {session.StartupMilliseconds:F1} ms; {view.HanContacts-oldContacts} contacts, {betweenTicks} visual advances between district ticks");
                app.SetFieldSaveTestPause(true);
                nav.Focus(site.Location, app.CalendarDay);
                while (layer.DetailView != null || paths.BoundTownCount != 0) yield return null;
                for (int i = 0; i < 90 && !session.Retired; i++) yield return null;
                Require(session.Retired && view.HanSession == null && !view.BreachOpponent(0) && !view.BreachOpponent(1) &&
                    town.People.Length == 0 && view.HanVisibleCues == 0, "Live assault retained actors, interpreter, worker jobs or voices on zoom-out");
                nav.BeginTownView(site.Offset(shape.Center), 2650, app.CalendarDay);
                while (layer.DetailView?.Site.Key != site.Key || layer.DetailView.Actors == null) yield return null;
                view = layer.DetailView;
                int returningContacts = view.HanContacts;
                for (int i = 0; i < 1200 && view.HanContacts == returningContacts; i++) { Step(); yield return null; }
                Require(view.HanContacts > returningContacts && view.HanSession != null && view.HanSession != session &&
                    town.WallDamageStage(section) == 3 && !view.VolleyCrew, "Returning to the siege replayed the salvo or failed to resume infantry contact");
                session = view.HanSession;
                Report("PASS live fight zoom-out retired the interpreter, voices and both pairs; zoom-in resumed infantry contact at the saved breach");
            }
            foreach (var p in town.People) town.AssignGuard(p.Index, TownGuardRole.Civilian);
            for (int i = 0; i < 1500; i++)
            {
                Step();
                if (town.BreachAssault.OnInnerStreet(0) && town.BreachAssault.OnInnerStreet(1)) break;
            }
            Require(town.BreachAssault.OnInnerStreet(0) && town.BreachAssault.OnInnerStreet(1), "Unopposed attackers failed to advance past the breach into the streets");
            Report("PASS both attackers reached the inner streets after the watch was withdrawn");
            assault.task = gun.task = "retreat";
            for (int i = 0; i < 20; i++) { Step(); yield return null; }
            Require(town.WallBreachMask == (1u << section) && !town.WallContactActive &&
                !view.BreachOpponent(0) && !view.BreachOpponent(1) && !view.VolleyCrew && view.HanVisibleCues == 0, "Withdrawal left an attacker or repaired the breach");
            layer.CaptureWork();
            byte[] work = town.CaptureWork();
            nav.Focus(site.Location, app.CalendarDay);
            while (layer.DetailView != null || paths.BoundTownCount != 0) yield return null;
            for (int i = 0; i < 60 && !session.Retired; i++) yield return null;
            Require(view.HanSession == null && session.Retired, "Strategic view retained the close combat interpreter or a queued job");
            int counted = paths.ResidentPathsFound;
            // A background city can already have published its roster for the new
            // month when the split-frame campaign finishes resolving that month.
            world.Month++;
            town.AdvanceTo(app.CalendarDay, 0);
            gun.task = "attack"; gun.org = 100;
            FrontSystem.BeginMonth(world.Month);
            FrontSystem.EndMonth();
            for (int i = 0; i < 15; i++) yield return null;
            Require(TownWallDefense.TryGetLastVolley(site.City, site.Key, site.Tile, out var unseen) &&
                unseen.Month == world.Month && unseen.Section != section && town.WallDamageStage(unseen.Section) == 1,
                "Regional walls missed offscreen campaign damage after roster publication");
            Require(town.People.Length == 0 && paths.ResidentPathsFound == counted &&
                layer.GetComponentsInChildren<HanTownVillager>(true).Length == 0, "Siege actors or A* ran at map scale");
            town.RestoreWork(work);
            nav.BeginTownView(site.Location, 850, app.CalendarDay);
            while (layer.DetailView?.Site.Key != site.Key) yield return null;
            for (int i = 0; i < 10; i++) { Step(); yield return null; }
            Require(town.WallBreachMask == (1u << section) && layer.DetailView.DisplayedWallDamage(section) == 3 &&
                layer.DetailView.DisplayedWallDamage(unseen.Section) == 1 && town.ClosedGateMask == 15 &&
                !layer.DetailView.VolleyCrew, "Returning after a reload repaired the gap or replayed old fire");
            Report($"PASS retreat, saved town reopened with the breach and four shut gates, no remote individuals or A* searches; recorded {filmFrame} frames");
            Time.captureDeltaTime = oldStep;
            app.SetFieldSaveTestPause(wasPaused);
        }
    }

    internal sealed partial class TownDemoView
    {
        internal float PresentedCombatClock => combatClock;
        internal int DisplayedWallDamage(int section) => fortifications.DisplayedWallDamage(section);
    }

    internal sealed partial class TownFortificationView
    {
        internal int DisplayedWallDamage(int section) => sections[section]?.Damage ?? -1;
    }
}
#endif
