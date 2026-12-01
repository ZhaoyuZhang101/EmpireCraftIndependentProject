#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public static partial class TownScalePlayValidation
    {
        static IEnumerator CheckWallEncounter(FlatWorldApp app, TownCivilizationDemo layer, TownSite site)
        {
            Stage("deploying an infantryman and meeting an actual hostile field corps at the parapet");
            var town = layer.DetailView.Town;
            var view = layer.DetailView;
            var paths = layer.ResidentNavigation;
            var nav = app.Navigation;
            var world = layer.Empire;
            var ui = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            bool previousPause = app.SetFieldSaveTestPause(true);
            double savedDay = app.World.Day;
            bool record = Array.IndexOf(Environment.GetCommandLineArgs(), "-recordTownWalls") >= 0;
            float previousCaptureDelta = Time.captureDeltaTime;
            War newWar = null;
            CorpsData attacking = null;
            Realm enemy = null;
            try
            {
                if (record)
                {
                    Directory.CreateDirectory(Path.Combine(Folder, "WallFilm"));
                    Time.captureFramerate = 24;
                }
                app.World.Day = Math.Floor(savedDay) + .52 - site.Location.Longitude / (2 * Math.PI);
                for (int i = 0; i < 8; i++) yield return null;
                Require(town.People.All(p => p.WallHeight > 2 && p.AtPost), "A displayed infantry watch was still on the ground");
                Require(Enumerable.Range(0,4).All(slot => !view.WallOpponent(slot)), "An attacker was visible in peacetime");
                var seat = world.CellAt(site.Tile);
                var approaches = new[] { seat.Down, seat.Right, seat.Up, seat.Left };

                var guard = town.People.First(p =>
                {
                    var actor = view.Actors[p.Index];
                    Vector3 pixel = camera.WorldToScreenPoint(actor.transform.TransformPoint(actor.LocalModelBounds.center));
                    return pixel.z > 0 && camera.pixelRect.Contains(pixel) && view.Hit(camera, pixel) == p.Index && layer.Pick(pixel);
                });
                int destination = -1, side = -1;
                for (int candidate = 0; candidate < approaches.Length && destination < 0; candidate++)
                {
                    var cell = approaches[candidate];
                    if (cell == null || cell == seat || cell.IsWater) continue;
                    for (int slot = 0; slot < TownWallWalk.SlotsPerSide && destination < 0; slot++)
                    {
                        if (town.People.Any(p => p.WallSide == candidate && p.WallSlot == slot)) continue;
                        int section = TownWallWalk.PostSection(candidate, slot);
                        var shape = town.FortificationLayout.Sections[section];
                        if (!nav.TryTownSurface(site.Offset(shape.Center), out var anchor, out var orientation)) continue;
                        Vector3 pixel = camera.WorldToScreenPoint(anchor + orientation * Vector3.up * (site.Scale * 1.3f));
                        for (int dy = -16; dy <= 16 && destination < 0; dy += 4)
                        for (int dx = -16; dx <= 16 && destination < 0; dx += 4)
                        {
                            Vector2 click = (Vector2)pixel + new Vector2(dx,dy);
                            if (!camera.pixelRect.Contains(click) || view.Hit(camera,click) >= 0 ||
                                !view.TryHitWall(camera,click,out var hit) || hit != section) continue;
                            Require(layer.Pick(click) && guard.OrderedWallSection == section, "Clicking a completed wall did not order the selected infantry");
                            destination = section;
                            side = candidate;
                        }
                    }
                }
                Require(destination >= 0, "Could not select a visible free wall on any land approach. Land sides: " +
                    string.Join(",", Enumerable.Range(0, approaches.Length).Where(i => approaches[i] != null && !approaches[i].IsWater)) +
                    "; occupied (side/slot): " + string.Join(", ", town.People.Select(p => $"{p.WallSide}/{p.WallSlot}")));
                var entry = approaches[side];
                if (record)
                {
                    // Catch up to the foot of the chosen stair. Record the ascent and watch change on the running game clock.
                    for (int i = 0; i < 2400 && !(guard.OnWallWalk && guard.WallOrder == TownFortifications.Sides + destination); i++)
                    { paths.BeginResidentFrame(2); town.Tick(.05f, app.CalendarDay, 1); }
                    Require(guard.OnWallWalk && guard.WallHeight < .2f, "The infantryman did not enter the selected stair from the street");
                    nav.BeginTownView(site.Offset(Vector2.Lerp(guard.Position, guard.GuardPost, .5f)), 2600, app.CalendarDay);
                    app.SetFieldSaveTestPause(false);
                    int frames = 0;
                    while (!guard.AtPost && frames < 480)
                    {
                        yield return null;
                        camera.Render(); Screenshot($"WallFilm/stair-{frames++:D4}.png");
                    }
                    Require(frames > 10 && guard.AtPost && guard.WallGuardSection == destination, "The filmed guard did not reach the parapet");
                    Report($"Wall film: {frames} stair frames");
                    app.SetFieldSaveTestPause(true);
                    nav.BeginTownView(site.Location, 820, app.CalendarDay);
                }
                for (int i = 0; i < 2400 && !(guard.AtPost && guard.WallGuardSection == destination); i++)
                { paths.BeginResidentFrame(2); town.Tick(.05f,app.CalendarDay,1); }
                Require(guard.AtPost && guard.WallGuardSection == destination, "Selected soldier did not reach the clicked wall");

                layer.OpenCityWindow(site, initialTab: 0);
                for (int i = 0; i < 10; i++) yield return null;
                Submit(ui, "townWallDrill");
                Require(town.WallDrillActive, "HUD drill switch did not start the exercise");
                for (int i = 0; i < 70; i++) { paths.BeginResidentFrame(2); town.Tick(.08f,app.CalendarDay,1); yield return null; }
                Require(town.People.Any(p => p.WallFighting && view.Actors[p.Index].HasWallPose) &&
                    Enumerable.Range(0,4).Any(slot => view.WallOpponent(slot)), "No facing pair in the drill");
                Submit(ui, "townWallDrill");
                for (int i = 0; i < 3; i++) yield return null;
                Require(!town.WallContactActive && Enumerable.Range(0,4).All(slot => !view.WallOpponent(slot)), "Drill actors survived dismissal");
                layer.ClearSelection();

                var controller = FrontSystem.Controller(world.CellAt(site.Tile));
                enemy = world.LiveRealms.FirstOrDefault(r => r != controller && r.Capital != null && FrontSystem.Hostile(r,controller)) ??
                    world.LiveRealms.First(r => r != controller && r.Capital != null && FrontSystem.ModRealm(r) != FrontSystem.ModRealm(controller) &&
                        !r.IsOnSameSide(controller));
                if (!FrontSystem.Hostile(enemy,controller)) newWar = WorldOps.StartWar(world,enemy,controller);
                attacking = new CorpsData { id = world.TakeRecordId(), kingdom_id = enemy.Id, home_city_id = enemy.Capital.Id,
                    strength = 80, full = 80, org = 100, arm = (int)CorpsArmSystem.Arm.Infantry, task = "attack",
                    sector_city_id = site.City.Id, zone_id = entry.Index, target_zone_id = site.Tile };
                CorpsSystem.Of(enemy).Add(attacking);
                Require(TownWallDefense.TryGetContact(site.City,site.Key,site.Tile,out var contact) && contact.CorpsId == attacking.id && contact.Side == side,
                    $"Wrong contact at ({seat.X},{seat.Y}): expected corps {attacking.id} on side {side}, got {contact.CorpsId} on side {contact.Side}; " +
                    $"currentWorld={EmpireWorld.Current == world}, wars={world.LiveWars.Count}, hostile={FrontSystem.Hostile(enemy,controller)}, tileOwner={world.TileCity[site.Tile]}, site={site.Key}");
                int slotToFilm = guard.WallSlot;
                var location = site.Offset(guard.GuardPost);
                nav.BeginTownView(location, 3000, app.CalendarDay);
                bool sawClimb = false, sawStrike = false;
                int contactsBeforeAssault = view.HanContacts;
                if (record) app.SetFieldSaveTestPause(false);
                int attackFrames = record ? 192 : 80;
                for (int frame = 0; frame < attackFrames; frame++)
                {
                    if (!record) { paths.BeginResidentFrame(2); town.Tick(.08f, app.CalendarDay, 1); }
                    yield return null;
                    Require(layer.DetailView == view, "Camera left the defended settlement");
                    var other = view.WallOpponent(slotToFilm);
                    if (other)
                    {
                        Require(other.GuardRole == TownGuardRole.Infantry && other.CultureFamily == (Names.PeopleOf(enemy) ?? "Neutral"),
                            "The attacker does not wear its army's culture");
                        sawClimb |= other.IsClimbingWall;
                        if (guard.WallFighting && view.Actors[guard.Index].HasWallPose && other.HasWallPose && !other.IsClimbingWall) sawStrike = true;
                    }
                    if (record) { camera.Render(); Screenshot($"WallFilm/attack-{frame:D4}.png"); }
                }
                if (record) app.SetFieldSaveTestPause(true);
                Require(sawClimb && sawStrike && view.HanContacts > contactsBeforeAssault && !town.WallDrillActive && town.WallContactSide == side,
                    "Missing real approach, climb or original HanRT contact at parapet");
                camera.Render(); Screenshot("wall-defence.png");
                Require(attacking.strength == 80, "Local combat charged the campaign a second casualty");
                attacking.task = "retreat";
                for (int i = 0; i < 18; i++) { paths.BeginResidentFrame(2); town.Tick(.08f,app.CalendarDay,1); yield return null; }
                Require(!town.WallContactActive && town.People.All(p => !p.WallFighting) && Enumerable.Range(0,4).All(slot => !view.WallOpponent(slot)),
                    "Withdrawn corps left combatants at the wall");
                Report($"PASS picked a rendered infantryman and wall, raised stations, drill on/off, live assault from {TownFortifications.GateNames[side]} " +
                    $"({Names.PeopleOf(enemy)}), climb and melee animation, retreat, zero local casualties");
            }
            finally
            {
                if (attacking != null && enemy != null) CorpsSystem.Of(enemy).Remove(attacking);
                if (newWar != null) WorldOps.EndWar(world,newWar,WarOutcome.Peace);
                app.World.Day = savedDay;
                nav.BeginTownView(site.Location,820,app.CalendarDay);
                if (record) Time.captureDeltaTime = previousCaptureDelta;
                app.SetFieldSaveTestPause(previousPause);
            }
        }
    }
}
#endif
