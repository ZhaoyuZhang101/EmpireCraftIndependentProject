#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using EmpireCraft.Core;
using Unity.Profiling;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownScalePlayValidation
    {
        static IEnumerator CheckNightWatch(FlatWorldApp app, TownCivilizationDemo layer, TownSite site)
        {
            Stage("night gates and infantry torch in Play Mode");
            TownNightWatchRegression.Run();
            var town = layer.DevelopmentAt(site.Key);
            app.SetFieldSaveTestPause(true);
            var owner = FrontSystem.Controller(site.City.World.CellAt(site.Tile));
            var units = CorpsSystem.Of(owner);
            var saved = units.ToArray();
            var stability = site.City.GetOrCreate().stability;
            float local = stability?.virtual_garrison ?? 0;
            try
            {
                units.RemoveAll(unit => unit != null && unit.zone_id == site.Tile);
                if (stability != null) stability.virtual_garrison = 0;
                var cycle = CheckNightDuty(app, layer, site, town);
                while (cycle.MoveNext()) yield return null;
            }
            finally
            {
                units.Clear();
                units.AddRange(saved);
                if (stability != null) stability.virtual_garrison = local;
            }
        }

        static IEnumerator CheckNightDuty(FlatWorldApp app, TownCivilizationDemo layer, TownSite site, TownSettlement town)
        {
            double localDay = System.Math.Ceiling(app.World.Day) - site.Location.Longitude / (2 * System.Math.PI);
            town.StartFortifications();
            town.AdvanceFortifications(TownFortifications.TotalWork);
            // Let the regular offscreen settlement schedule see local midnight before approaching.
            app.World.Day = localDay;
            for (int i = 0; i < 35; i++) yield return null;
            Require(town.IsNight && town.ClosedGateMask == 15 && town.People.Length == 0 &&
                layer.ResidentNavigation.BoundTownCount == 0, "Local midnight was not observed from the globe.");

            var nav = app.Navigation;
            nav.BeginTownView(site.Location, 2600, app.CalendarDay);
            while (layer.DetailView?.Site.Key != site.Key || layer.DetailView.Actors == null) yield return null;
            var view = layer.DetailView;
            var paths = layer.ResidentNavigation;
            Require(town.Recruited(TownGuardRole.Infantry) == 0 &&
                town.People.All(p => p.GuardRole != TownGuardRole.Infantry) && view.ActivePatrolGuardCount == 0 &&
                !town.AssignGuard(0, TownGuardRole.Infantry), "An empty garrison supplied a night watch.");
            var company = StationInfantry(site, 1);
            town.Tick(0, app.CalendarDay, -1);
            var guard = town.People.FirstOrDefault(p => p.GuardRole == TownGuardRole.Infantry && p.NightShift);
            Require(guard != null && !town.ToggleWallDrill(),
                "A lone defender was unavailable for the watch or was duplicated in a wall drill.");
            Require(view.Actors.Length == TownSettlement.CrewSize(false, site.Population) &&
                town.People.Count(p => p.GuardRole == TownGuardRole.Infantry) == 1,
                "Default watch materialized extra actors or reassigned more than one resident.");
            for (int i = 0; i < 1600 && !guard.AtPost; i++)
            {
                paths.BeginResidentFrame(2);
                town.Tick(.05f, app.CalendarDay, -1);
            }
            Require(guard.AtPost && guard.Task == TownSettlement.Activity.Guard, "Night infantry did not reach its real post.");
            var actor = view.Actors[guard.Index];
            var atPost = site.Offset(guard.Position);
            nav.BeginTownView(atPost, 5900, app.CalendarDay);
            for (int i = 0; i < 15; i++) yield return null;
            Require(layer.DetailView == view && actor.GuardRole == TownGuardRole.Infantry && actor.gameObject.activeInHierarchy,
                "The selected night infantry is not being drawn.");
            var flame = actor.GetComponentsInChildren<MeshRenderer>().SingleOrDefault(r => r.name == "火焰");
            Require(flame && flame.enabled, "The drawn infantryman has no flame at his post.");
            Require(actor.transform.InverseTransformPoint(flame.transform.position).y > 1.4f, "The flame is not held above the guard's chest.");

            camera.Render();
            var on = Capture("night-watch-on.png", true);
            int pointA = Shader.PropertyToID("_TownWatchLightA"), pointB = Shader.PropertyToID("_TownWatchLightB");
            Vector4 lightA = Shader.GetGlobalVector(pointA), lightB = Shader.GetGlobalVector(pointB);
            Require(lightA.w > 0, "The flame has no bounded lighting source.");
            Color32[] noLight, noFlame;
            try
            {
                Shader.SetGlobalVector(pointA, Vector4.zero);
                Shader.SetGlobalVector(pointB, Vector4.zero);
                camera.Render();
                noLight = Capture("night-watch-unlit.png", true);
                flame.enabled = false;
                camera.Render();
                noFlame = Capture(null, true);
            }
            finally
            {
                Shader.SetGlobalVector(pointA, lightA);
                Shader.SetGlobalVector(pointB, lightB);
                flame.enabled = true;
            }
            int flamePixels = 0, warmPixels = 0;
            for (int i = 0; i < on.Length; i++)
            {
                var a = noLight[i];
                var b = noFlame[i];
                if (a.r > b.r + 18 && a.r > a.b + 20) flamePixels++;
                var lit = on[i];
                if (lit.r > a.r + 4 && lit.r - a.r > lit.b - a.b + 2) warmPixels++;
            }
            Require(flamePixels > 12 && warmPixels > 100 && warmPixels < on.Length / 3,
                $"Night watch pixel coverage failed: {flamePixels} flame, {warmPixels} warmly lit environment.");
            Report($"PASS native night watch: {flamePixels} visible flame pixels, {warmPixels} locally warmed pixels");

            using var cpu = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ORBIS.Towns.Tick", 1);
            var watch = Measure("night watch at street level", paths, cpu, 2);
            while (watch.MoveNext()) yield return null;

            Require(town.AssignGuard(guard.Index, TownGuardRole.Civilian), "Could not retire the default watch.");
            for (int i = 0; i < 10; i++) yield return null;
            Require(town.People.All(p => p.GuardRole != TownGuardRole.Infantry) && !flame.gameObject.activeInHierarchy,
                "The default watch overrode retirement during the same night.");

            app.World.Day = localDay + .5;
            for (int i = 0; i < 30; i++) yield return null;
            Require(!town.IsNight && town.ClosedGateMask == 0 && !flame.gameObject.activeInHierarchy &&
                Shader.GetGlobalVector(pointA).w == 0 && Shader.GetGlobalVector(pointB).w == 0,
                "A gate, flame or light stayed active at local noon.");

            app.World.Day = localDay + 1;
            for (int i = 0; i < 12; i++) yield return null;
            Require(town.Recruited(TownGuardRole.Infantry) == 1 && view.ExteriorPosts == 1 &&
                town.People.Count(p => p.GuardRole == TownGuardRole.Infantry && p.NightShift) == 1,
                "The next night did not refill the watch from the same single campaign slot.");
            company.task = "march";
            town.RefreshCensus();
            yield return null;
            Require(town.Recruited(TownGuardRole.Infantry) == 0 && view.ExteriorPosts == 0 &&
                town.People.All(p => p.GuardRole != TownGuardRole.Infantry), "A withdrawn company left a night guard.");
            Report("PASS empty post, single defender, same-night retirement, relief after dawn and withdrawal");
            nav.Focus(site.Location, app.CalendarDay);
            while (layer.DetailView != null || paths.BoundTownCount != 0) yield return null;
            Require(town.People.Length == 0, "The night watch kept residents alive after leaving the city.");
        }
    }
}
#endif
