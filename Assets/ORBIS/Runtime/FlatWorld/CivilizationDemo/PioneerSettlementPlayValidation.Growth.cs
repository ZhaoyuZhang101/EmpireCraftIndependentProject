#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    public static partial class PioneerSettlementPlayValidation
    {
        static void GrowthPhase(string name)
        {
            phase = name;
            started = EditorApplication.timeSinceStartup;
            Record("phase " + name);
        }

        static bool VisibleBuilding(TownDemoView view, TownSettlement.Lot lot)
        {
            var plot = view.Root.Find(lot.Name);
            if (!plot || !plot.gameObject.activeInHierarchy) return false;
            var block = new MaterialPropertyBlock();
            foreach (var mesh in plot.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mesh.enabled || !mesh.gameObject.activeInHierarchy) continue;
                mesh.GetPropertyBlock(block);
                if (block.HasFloat("_BuildProgress") && Mathf.Abs(block.GetFloat("_BuildProgress") - lot.Progress) < .015f)
                    return true;
            }
            return false;
        }

        static bool VisiblePerson(TownDemoView view, TownSettlement.Resident worker, Camera camera)
        {
            if (view?.Actors == null || worker.Index >= view.Actors.Length) return false;
            var actor = view.Actors[worker.Index];
            if (!actor || !actor.gameObject.activeInHierarchy || !actor.GetComponentInChildren<MeshRenderer>().enabled) return false;
            var screen = camera.WorldToScreenPoint(actor.transform.position);
            return screen.z > 0 && camera.pixelRect.Contains(screen);
        }

        static void SubmitButton(VisualElement root, string name)
        {
            var button = root.Q<Button>(name);
            Require(button != null && button.enabledInHierarchy && button.resolvedStyle.display != DisplayStyle.None,
                "Missing button " + name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        static IEnumerator CaptureSurface(FlatWorldApp app, string filename)
        {
            var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            var mode = root.Q<Label>("ecDateSub");
            var scale = root.Q<Label>("mapScaleDistance");
            var viewport = root.Q("viewport");
            var towns=Object.FindFirstObjectByType<TownCivilizationDemo>();
            var bar=root.Q("mapScaleLine");
            var view=Camera.main;
            string expected = null;
            int stable = 0;
            for (int i = 0; i < 300 && stable < 3; i++)
            {
                yield return null;
                var nav = app.Navigation;
                float width = viewport.contentRect.width;
                if(towns && towns.InStreets && nav.IsFlat && !nav.IsAtlas)
                {
                    // Measure the actual line in the street plane. The same
                    // geographic arc is much larger on the compressed planet.
                    float px=towns.Streets.Frame.PixelsPerMetre*width/view.pixelWidth;
                    float distance=bar.worldBound.width/px;
                    int length=Mathf.RoundToInt(distance);
                    expected=$"街景 {length} 米";
                    stable=length>0 && Mathf.Abs(length-distance)<.21f && mode.text.EndsWith(nav.ModeName)
                        && scale.text==expected ? stable+1 : 0;
                    continue;
                }
                var offset = new Vector2(Mathf.Min(96, width * .16f) / width, 0);
                var projection = nav.MinimapProjection();
                var left = projection.Sample(-offset);
                var right = projection.Sample(offset);
                var a = PlanetCoordinateSystem.SurfaceNormal(PlanetCoordinateSystem.FromMapUV(left.x, left.y));
                var b = PlanetCoordinateSystem.SurfaceNormal(PlanetCoordinateSystem.FromMapUV(right.x, right.y));
                double metres = PlanetLocalProjection.Distance(a, b, FlatGlobeGeometry.GroundRadiusMetres);
                expected = metres >= 1000 ? $"{Math.Round(metres / 1000):N0} 公里" : $"{Math.Round(metres)} 米";
                stable = nav.IsFlat && mode.text.EndsWith(nav.ModeName) && scale.text == expected ? stable + 1 : 0;
            }
            Require(stable >= 3, $"Surface HUD did not repaint before {filename}: {mode.text}, scale={scale.text}, expected={expected}");
            SavePanel(filename);
            Record($"map capture={filename} hud={mode.text} scale={scale.text}");
        }

        static IEnumerator CapturePanorama(FlatWorldApp app, VisualElement root)
        {
            var panorama = app.CityPanorama;
            var rendered = panorama.Stage.Texture;
            Image cityImage = null;
            for (int i = 0; i < 180; i++)
            {
                yield return null;
                cityImage = panorama.Root.Query<Image>().ToList().FirstOrDefault(e => e.image == rendered);
                if (cityImage != null && cityImage.panel == root.panel && cityImage.worldBound.width > 100 && cityImage.worldBound.height > 100) break;
            }
            Require(cityImage != null && cityImage.panel == root.panel && cityImage.worldBound.width > 100 && cityImage.worldBound.height > 100,
                "The panorama has no visible on-screen stage");
            for (int i = 0; i < 4; i++) yield return null;
            var stageColors = new HashSet<int>();
            var stagePixels = Read(rendered);
            for (int i = 0; i < stagePixels.Length; i += 71)
            {
                var c = stagePixels[i];
                stageColors.Add((c.r >> 4) << 8 | (c.g >> 4) << 4 | (c.b >> 4));
            }
            Require(stageColors.Count >= 16, $"Panorama camera rendered only {stageColors.Count} quantized colors");
            // Isolate the live camera image in the real panel so a stale city record cannot pass.
            var visible = Read(ui);
            var opacity = cityImage.style.opacity;
            cityImage.style.opacity = 0;
            for (int i = 0; i < 4; i++) yield return null;
            var hidden = Read(ui);
            cityImage.style.opacity = opacity;
            for (int i = 0; i < 5; i++) yield return null;
            var restored = Read(ui);
            Rect bounds = cityImage.worldBound, panelBounds = root.worldBound;
            int changed = 0, samples = 0;
            for (int y = 0; y < ui.height; y += 3)
            for (int x = 0; x < ui.width; x += 3)
            {
                var point = new Vector2(panelBounds.xMin + (x + .5f) * panelBounds.width / ui.width,
                    panelBounds.yMax - (y + .5f) * panelBounds.height / ui.height);
                if (!bounds.Contains(point)) continue;
                samples++;
                int p = x + y * ui.width;
                if (Math.Min(Difference(visible[p], hidden[p]), Difference(restored[p], hidden[p])) > 12) changed++;
            }
            Require(changed > 1500 && changed > samples / 10,
                $"The panorama camera has too little visible contribution to the panel: {changed}/{samples} sample points");
            SavePanel("08-settlement-panorama.png");
            Record($"panorama image verified drawnStageSamples={changed}/{samples} stageColors={stageColors.Count} facts={panorama.Facts}");
        }

        static IEnumerator CheckPioneerMap(FlatWorldApp app, TownCivilizationDemo towns, TownSite site,
            int completed, int partial, string filename, bool openCity = false)
        {
            var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            app.Navigation.BeginTownView(site.Location, 86, app.CalendarDay);
            Label pin = null;
            for (int i = 0; i < 400; i++)
            {
                yield return null;
                pin = root.Q<Label>("townCityPin_" + site.Key);
                if (towns.DetailView == null && towns.CityMaps?.Ready(site.Key) == true &&
                    towns.CityMaps.PioneerBuildingCount(site.Key) == completed &&
                    towns.CityMaps.PioneerConstructionCount(site.Key) == partial &&
                    pin?.text == site.Name && pin.resolvedStyle.display != DisplayStyle.None && pin.panel.Pick(pin.worldBound.center) == pin) break;
            }
            Require(towns.DetailView == null && towns.CityMaps?.Ready(site.Key) == true &&
                towns.CityMaps.PioneerBuildingCount(site.Key) == completed && towns.CityMaps.PioneerConstructionCount(site.Key) == partial &&
                pin?.text == site.Name && pin.panel.Pick(pin.worldBound.center) == pin,
                $"Regional picture at {app.Navigation.PixelsPerTile:F1} px/tile: buildings={towns.CityMaps?.PioneerBuildingCount(site.Key)}, building sites={towns.CityMaps?.PioneerConstructionCount(site.Key)}, expected={completed}/{partial}, pin={pin?.text}");
            var badge = root.Q<Label>("townPioneerStage_" + site.Key);
            Require(badge != null && badge.resolvedStyle.display != DisplayStyle.None &&
                badge.text == (completed == 0 ? "新营地" : completed < 3 ? "聚落" : completed < 4 ? "小村" : completed < 6 ? "村庄" : "集镇"),
                $"Pioneer nameplate has no settlement stage for {completed} buildings, found {badge?.text}");
            Require(badge.worldBound.xMin>=pin.worldBound.xMin+9+Math.Min(165,pin.text.Length*15) &&
                badge.worldBound.xMax<=pin.worldBound.xMax && badge.worldBound.yMax<=pin.worldBound.yMax &&
                badge.worldBound.yMin>=pin.worldBound.yMin, $"Pioneer rank overlaps name or pin: {pin.worldBound} / {badge.worldBound}");
            bool hasTents=completed==0 && PioneerCityFootprint.For(towns.DevelopmentAt(site.Key)).Parts.Any(
                part=>part.Use==PioneerCityFootprint.Kind.Camp && part.Mesh && part.BuildingUnits==0);
            Require(hasTents==(completed==0) && towns.CityMaps.Access(site.Key)?.Pioneer == hasTents,
                "Camp footprint must stop at the first roof");
            Record($"pioneer stage={badge.text} buildings={completed} sites={partial} label={pin.text} camp={hasTents}");
            var surface = CaptureSurface(app, filename);
            while (surface.MoveNext()) yield return null;
            Record($"regional pin={pin.name} buildings={completed} constructionSites={partial} image={filename}");
            if (!openCity) yield break;
            var town = towns.DevelopmentAt(site.Key);
            var shortcut = root.Q<Button>("townCityPanoramaPin");
            var display = root.panel.visualTree;
            var size = display.contentRect.size;
            foreach (var lot in town.Lots.Take(town.MaterializedLotCount))
            {
                Require(app.Navigation.TryProjectLocationToScreen(site.Offset(lot.Position), out var screen),
                    "Cannot project the regional plot " + lot.Name);
                var roof = display.LocalToWorld(new Vector2(screen.x * size.x / Screen.width, (1 - screen.y / Screen.height) * size.y));
                Require(!pin.worldBound.Contains(roof) && !shortcut.worldBound.Contains(roof),
                    "The city pin or panorama shortcut hides the regional plot " + lot.Name);
            }
            Vector2 point = pin.worldBound.center;
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = point, button = 0, clickCount = 1 }))
            { down.target = pin; pin.SendEvent(down); }
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = point, button = 0, clickCount = 1 }))
            { up.target = pin; pin.SendEvent(up); }
            for (int i = 0; i < 6; i++) yield return null;
            Require(towns.IsCityWindowOpen && towns.CityWindowSite?.City == site.City, "Clicking the actual city nameplate did not open its record");
            var window = root.Q("townCityWindow");
            var rebuild = window.Query<Button>().ToList().SingleOrDefault(b => b.text == "从首间民居重建");
            var census = window.Query<Label>().ToList().Select(l => l.text ?? "").ToArray();
            var rebuildHit = rebuild == null ? null : root.panel.Pick(rebuild.worldBound.center);
            string summary;
            if (town.Current == null) summary = census.FirstOrDefault(l => l.Contains(completed + " 座建筑已落成"));
            else
            {
                int stock = towns.StockpileFor(site)?.Wood ?? 0;
                int available = stock + (completed == 0 ? site.City.PioneerSiteTimber : 0);
                string status = !town.PioneerLotFunded && available < town.CurrentTimberCost ? "等待本地木料" :
                    town.IsNight ? "夜间停工" : "工人白天轮班营建";
                summary = census.FirstOrDefault(l => l.Contains(town.Current.Name) && l.Contains(status) && l.Contains("已建 " + completed + "/"));
            }
            Require(rebuild != null && (rebuildHit == rebuild || rebuild.Contains(rebuildHit)) &&
                census.Any(l => l.Contains("人口 " + site.Population.ToString("N0"))) &&
                summary != null && !census.Any(l => l.Contains("城内小人 0 人")),
                $"Offscreen city window: rebuild={rebuild?.text}, hit={rebuildHit?.name}, population={site.Population}, plots={completed}/{town.Lots.Length}, labels={string.Join(" | ", census.Where(l => l.Length > 0))}");
            var milestone=window.Q<Label>("pioneerNextStep");
            Require(milestone?.text?.Length>0 && milestone.text.Contains("小城") &&
                census.Any(l=>l.Contains("集镇")) && !census.Any(l=>l.Contains("大省首府")),
                "The city window did not explain how to establish a small city");
            Record("pioneer milestones: "+milestone.text);
            SavePanel("07-settlement-window.png");
            Record($"clickable city pin={pin.name} opened={towns.CityWindowSite.Name} mother={towns.CityWindowSite.Realm} rebuild={rebuild.text} display={summary}");
            SubmitButton(root, "townCityPanorama");
            for (int i = 0; i < 450 && app.CityPanorama?.Ready != true; i++) yield return null;
            Require(app.CityPanorama?.Ready == true && app.CityPanorama.Stage.BuildingCount == completed &&
                app.CityPanorama.Stage.PioneerConstructionCount == partial,
                $"Live panorama buildings={app.CityPanorama?.Stage.BuildingCount}, constructionSites={app.CityPanorama?.Stage.PioneerConstructionCount}");
            var picture = CapturePanorama(app, root);
            while (picture.MoveNext()) yield return null;
            Record($"panorama completedBuildings={completed} constructionSites={partial}");
        }

        static IEnumerator VerifyFoundersAtWork(FlatWorldApp app, TownCivilizationDemo towns, EmpireWorld world, TownSite site, int timber)
        {
            GrowthPhase("founders begin with no buildings");
            var navigation = app.Navigation;
            var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            var camera = Camera.main;
            var city = site.City;
            int cityId = city.Id;
            var town = towns.DevelopmentAt(site.Key);
            var house = town.Lots[0];
            Require(TownCivilizationDemo.FlatCityMaps && town.PioneerFounded && town.Completed == 0 && !town.HasCompletedTownHall &&
                house.Kind == TownBuildingKind.Cottage && house.Done == 0 && house == town.Current && city.PioneerSiteTimber == timber,
                $"Initial layout: type={house.Kind}, finished={town.Completed}, work={house.Done}, timber={city.PioneerSiteTimber}/{timber}");
            Record($"arrival completed=0 hall=False first={house.Name}/{house.Kind} work={house.Done}/{house.Work} deliveredTimber={city.PioneerSiteTimber}");
            var mapCheck = CheckPioneerMap(app, towns, site, 0, 0, "02-bare-settlement.png");
            while (mapCheck.MoveNext()) yield return null;

            GrowthPhase("first cottage on the ground");
            navigation.BeginTownView(site.Location, 1500, app.CalendarDay);
            for (int i = 0; i < 160 && (towns.DetailView?.Site.Key != site.Key || towns.DetailView.Actors == null); i++) yield return null;
            var view = towns.DetailView;
            Require(view?.Town == town && view.Actors != null && town.People.Length > 0 && town.Completed == 0 && house.Done == 0,
                $"Entering the first close view must keep bare ground: near={view?.Site.Key}, people={town.People.Length}, completed={town.Completed}, work={house.Done}");
            var harvest = FlatHarvestResources.Of(world.Map);
            int localStart = harvest.CityStock(cityId).Wood;
            if (app.TownClockRate == 1) SubmitButton(root, "speed");
            app.SetFieldSaveTestPause(false);
            bool walked = false;
            int builder = -1;
            var lastPositions = town.People.Select(p => p.Position).ToArray();
            for (int frame = 0; frame < 2200; frame++)
            {
                float before = house.Done;
                int workersBefore = town.BuildersAtSite;
                yield return null;
                foreach (var person in town.People)
                {
                    if (person.Walking && person.Task == TownSettlement.Activity.Deliver &&
                        Vector2.Distance(lastPositions[person.Index], person.Position) > .001f && VisiblePerson(view, person, camera)) walked = true;
                    lastPositions[person.Index] = person.Position;
                    if (person.Task == TownSettlement.Activity.Build && person.Working && VisiblePerson(view, person, camera)) builder = person.Index;
                }
                Require(house.Done <= before || workersBefore > 0 || town.BuildersAtSite > 0,
                    $"Detailed house advanced without an attending builder: {before:F3} -> {house.Done:F3}");
                if (walked && builder >= 0 && town.BuildersAtSite > 0 && house.Progress >= .30f && VisibleBuilding(view, house)) break;
            }
            Require(walked && builder >= 0 && town.BuildersAtSite > 0 && house.Progress is >= .3f and < 1f && town.Completed == 0 &&
                VisibleBuilding(view, house) && town.PioneerLotFunded && city.PioneerSiteTimber == 0,
                $"First cottage: walked={walked}, builder={builder}, workers={town.BuildersAtSite}, progress={house.Progress:P1}, paid={town.PioneerLotFunded}, reserve={city.PioneerSiteTimber}");
            SavePanel("03-workers-building-first-house.png");
            Record($"first cottage builder={town.People[builder].Name}#{builder} onSite={town.BuildersAtSite} deliveredOnFoot={walked} paid={town.PioneerLotFunded} progress={house.Progress:P2} visibleCut=True localWood={harvest.CityStock(cityId).Wood}");

            GrowthPhase("partial cottage survives a full save-slot reload");
            app.SetFieldSaveTestPause(true);
            var savedWork = house.Done;
            int savedWood = harvest.CityStock(cityId).Wood;
            int savedReserve = city.PioneerTimberReserve;
            var oldWorld = world;
            var slots = Directory.CreateDirectory(Path.Combine(DirectoryName, "construction-slot"));
            var previousSlots = Directory.GetDirectories(slots.FullName);
            app.RoundTripValidationSlot(slots.FullName, "拓荒聚落回归");
            string written = Directory.GetDirectories(slots.FullName).Except(previousSlots).Single();
            int coreVersion;
            using (var core = new BinaryReader(File.OpenRead(Path.Combine(written, "core.ecs"))))
            {
                core.ReadUInt32();
                coreVersion = core.ReadInt32();
            }
            do
            {
                yield return null;
                world = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
                towns = Object.FindFirstObjectByType<TownCivilizationDemo>();
            } while (app.Busy || world == null || ReferenceEquals(world, oldWorld) || !towns || towns.Empire != world || towns.FindSiteForCity(cityId) == null);
            app.SetFieldSaveTestPause(true);
            site = towns.FindSiteForCity(cityId); city = site.City; town = towns.DevelopmentAt(cityId); house = town.Lots[0];
            harvest = FlatHarvestResources.Of(world.Map);
            Require(EmpireCoreDriver.Instance.Restored && city.IsMotherCountrySettlement && town.PioneerFounded && town.Completed == 0 &&
                house.Done == savedWork && town.PioneerLotFunded && city.PioneerSiteTimber == 0 && harvest.CityStock(cityId).Wood == savedWood &&
                coreVersion >= 14 && savedReserve > 0 && city.PioneerTimberReserve == savedReserve,
                $"Slot changed partial house or timber: {house.Done:F4}/{savedWork:F4}, stock={harvest.CityStock(cityId).Wood}/{savedWood}, earmarked={city.PioneerTimberReserve}/{savedReserve}, paid={town.PioneerLotFunded}");
            Record($"reloaded same partial cottage {house.Done:F4}/{house.Work} confirmed stock={savedWood} earmarkedForNextLot={savedReserve} coreVersion={coreVersion} paidOnce=True");
            navigation = app.Navigation;
            navigation.BeginTownView(site.Location, 1500, app.CalendarDay);
            for (int i = 0; i < 160 && (towns.DetailView?.Site.Key != site.Key || towns.DetailView.Actors == null); i++) yield return null;
            view = towns.DetailView;
            Require(view?.Town == town && house.Done == savedWork && town.Completed == 0, "Entering the loaded site instantly finished or reset the house");

            GrowthPhase("the builders finish the first home");
            app.SetFieldSaveTestPause(false);
            for (int i = 0; i < 2500 && town.Completed == 0; i++)
            {
                float previous = house.Done; int workers = town.BuildersAtSite;
                int loads = town.People.Sum(p => p.Loads);
                yield return null;
                if (town.Completed == 0 && towns.DetailView?.Town != town)
                {
                    var xy = navigation.CenterTile;
                    var center = PlanetCoordinateSystem.FromMapUV(xy.x / world.Width, xy.y / world.Height);
                    double offset = TownRoadNetwork.Separation(center, site.Location) * world.Width / (2 * Math.PI);
                    throw new InvalidOperationException($"Lost the loaded site {site.Key} at {navigation.PixelsPerTile:F1} px/tile, center offset={offset:F3} tiles, detailed={towns.DetailView?.Site.Key}");
                }
                if (house.Done > previous && workers == 0 && town.BuildersAtSite == 0 && towns.DetailView != null)
                {
                    int delivered = town.People.Sum(p => p.Loads) - loads;
                    int atDoor = town.People.Count(p => p.GuardRole == TownGuardRole.Civilian &&
                        Vector2.Distance(p.Position, TownSettlement.Door(house, p.Index)) < .55f);
                    string detail = $"work={previous:F3}->{house.Done:F3} finished={town.Completed} loadedThisFrame={delivered} atDoor={atDoor} near={towns.DetailView?.Site.Key} expected={site.Key} time={town.GameDay:F5} night={town.IsNight} people={string.Join(",", town.People.Select(p => $"{p.Index}:{p.Task}/{p.Destination}/{Vector2.Distance(p.Position, TownSettlement.Door(house, p.Index)):F2}"))}";
                    Require(towns.DetailView?.Town == town && delivered > 0 && atDoor > 0,
                        "Returning to the partial house credited work without its crew: " + detail);
                    Record("Builder arrived and finished a shift inside one rendered frame: " + detail);
                }
            }
            app.SetFieldSaveTestPause(true);
            float ppt = (Mathf.PI*2/app.World.Width)/site.Scale;
            for (int i=0;i<500 && (!towns.InStreets || towns.Streets.Site.Key!=site.Key);i++) yield return null;
            Require(town.Completed == 1 && house.Progress == 1 && !town.HasCompletedTownHall &&
                towns.DetailView == null && towns.InStreets && towns.Streets.Site.Key == site.Key,
                $"First cottage did not hand off to city streets: roofs={town.Completed}, hall={town.HasCompletedTownHall}, legacyView={towns.DetailView!=null}, streets={towns.InStreets}, ppm={navigation.PixelsPerTile/ppt:F2}");
            var firstPlan = towns.CityMaps.StreetPlan(site.Key);
            Require(firstPlan!=null && ReferenceEquals(firstPlan,towns.Streets.Plan) &&
                firstPlan.City.Stockade==null && !firstPlan.City.Walls.Any(w=>!w.Demolished) &&
                towns.CityMaps.PioneerBuildingCount(site.Key)==1 &&
                firstPlan.Layout.Lots.SelectMany(l=>l.Buildings).Count(b=>b.Kind==CityBuildingKind.House)==1,
                "First occupied street is missing, stockaded or contains speculative houses");
            var home=firstPlan.City.Frontages[0].Centre;
            navigation.BeginTownView(site.Offset(new Vector2((float)home.X,(float)home.Y)), ppt*11, app.CalendarDay);
            for (int i=0;i<24;i++) yield return null;
            Require(towns.Streets.HousesDrawn>0, "The new street does not show a real dwelling");
            var firstPicture=CaptureSurface(app, "04-first-house-complete.png");
            while(firstPicture.MoveNext()) yield return null;
            Record($"handoff same camera, street edges={firstPlan.City.Graph.Edges.Count(e=>e.Alive)}, population={firstPlan.Population}, paid roofs=1");
            Record($"completed first cottage work={house.Done}/{house.Work} second={town.Current?.Kind} secondTimberCost={town.CurrentTimberCost} localWood={harvest.CityStock(cityId).Wood} initialLocalWood={localStart}");

            // Leave this city completely. Each dated sample goes through the normal game calendar,
            // offscreen town labor scheduler and the persistent home/source/return timber trips.
            GrowthPhase("offscreen timber gathering and settlement development");
            navigation.GoGlobe(app.CalendarDay);
            for (int i = 0; i < 180 && towns.DetailView != null; i++) yield return null;
            Require(towns.DetailView == null, "City crew did not release its close simulation");
            int last = 1, loadedTimber = 0, woodAtHome = 0;
            int observedHaul = 0;
            double haulDue = double.PositiveInfinity;
            long receivedBeforeHaul = 0;
            bool deposited = false;
            var crews = new List<GatheringWorkerView>();
            int goal = Math.Min(6, town.Lots.Length);
            double nextStep = 1;
            for (int day = 0; day < 550; day++)
            {
                app.World.Day += nextStep;
                nextStep = 1;
                yield return null;
                double workDay = EmpireCoreDriver.Instance.Runner.MapMonth(app.CalendarDay) * EmpireRunner.DaysPerMonth;
                CityGatheringSites.CollectWorkers(city, workDay, crews);
                foreach (var crew in crews)
                {
                    if (crew.Kind != CityWorkKind.Wood || crew.Cargo.Wood < 1) continue;
                    var trip = harvest.GatheringTrips[crew.Id];
                    if (crew.Phase == WorkPhase.Packing && observedHaul == 0)
                    {
                        // Sample the short loaded walk before the ledger credits the city.
                        double untilHaul = Math.Ceiling(trip.ReturnDay) - .25 / FlatSolarClock.SecondsPerDayAtNormalSpeed - workDay;
                        if (untilHaul > 1e-7) nextStep = Math.Min(nextStep, untilHaul);
                    }
                    if (crew.Phase != WorkPhase.Returning) continue;
                    loadedTimber = Math.Max(loadedTimber, crew.Cargo.Wood);
                    if (observedHaul > 0) continue;
                    Require(FlatPhysicalTrees.TryGet(world.Map, trip.SourceTile, trip.Target, out var tree) && tree.IsStump,
                        $"Wood is in transit but physical source {trip.SourceTile}/{trip.Target} is not a stump");
                    observedHaul = crew.Cargo.Wood;
                    haulDue = trip.ReturnDay;
                    receivedBeforeHaul = harvest.CityStock(cityId).TotalWoodHarvested;
                    Record($"woodcutters returning sourceTile={trip.SourceTile} treeSlot={trip.Target} stump=True workers={crew.Count} carried={observedHaul} dueDay={haulDue:F2} cityWoodReceivedBefore={receivedBeforeHaul}");
                }
                if (!deposited && workDay >= Math.Ceiling(haulDue))
                {
                    long received = harvest.CityStock(cityId).TotalWoodHarvested;
                    Require(received >= receivedBeforeHaul + observedHaul, $"Returning timber was missing from receipts at day {workDay:F2}");
                    deposited = true;
                    Record($"woodcutters delivered day={workDay:F2} cumulativeReceived={receivedBeforeHaul}->{received} carried={observedHaul}");
                }
                woodAtHome = Math.Max(woodAtHome, harvest.CityStock(cityId).Wood);
                if (town.Completed != last)
                {
                    last = town.Completed;
                    Record($"offscreen day={day + 1} month={world.Month} completed={last} next={town.Current?.Kind} localWood={harvest.CityStock(cityId).Wood} hall={town.HasCompletedTownHall}");
                }
                if (town.Completed >= goal && town.HasCompletedTownHall && deposited) break;
            }
            Require(town.Completed >= goal && town.HasCompletedTownHall && deposited,
                $"Subsequent real local timber: maxCarried={loadedTimber}, confirmedReceipt={deposited}, maxStored={woodAtHome}, completed={town.Completed}, hall={town.HasCompletedTownHall}");
            Record($"offscreen summary completed={town.Completed}/{town.Lots.Length} hall={town.HasCompletedTownHall} maxReturningWood={loadedTimber} maxStoredWood={woodAtHome} core={string.Join(",", town.Lots.Take(town.Completed).Select(l => l.Name))}");

            GrowthPhase("developed city in the real near and regional views");
            double noon = .5 - site.Location.Longitude / (2 * Math.PI);
            app.World.Day = Math.Ceiling(app.World.Day - noon) + noon;
            navigation.BeginTownView(site.Location, ppt*6, app.CalendarDay);
            for (int i=0;i<600 && (!towns.InStreets || towns.Streets.Site.Key!=site.Key ||
                towns.CityMaps.PioneerBuildingCount(site.Key)!=town.Completed);i++) yield return null;
            for (int i=0;i<24;i++) yield return null;
            var developed=towns.CityMaps.StreetPlan(site.Key);
            Require(towns.DetailView==null && towns.InStreets && towns.Streets.Site.Key==site.Key &&
                developed!=null && ReferenceEquals(towns.Streets.Plan,developed) &&
                developed.City.Stockade==null && developed.City.Graph.Edges.Count(e=>e.Alive)>=6 &&
                towns.Streets.HousesDrawn>0 && towns.CityMaps.PioneerBuildingCount(site.Key)==town.Completed,
                $"Market town has not graduated: paid={town.Completed}, streets={towns.InStreets}, rendered={towns.CityMaps.PioneerBuildingCount(site.Key)}");
            Record($"market town paid={town.Completed} street edges={developed.City.Graph.Edges.Count(e=>e.Alive)} buildings drawn={towns.Streets.HousesDrawn} citizens={towns.Streets.ResidentCount}");
            int approaches=0, cut=0;
            foreach(var road in towns.Roads.Links)
            {
                if (road.A.Key!=site.Key && road.B.Key!=site.Key) continue;
                Vector2 end=site.LocalMetres(road.Road.At(road.A.Key==site.Key ? 0 : 1));
                float distance=float.PositiveInfinity;
                var g=developed.City.Graph;
                foreach(var edge in g.Edges)
                    if(edge.Alive) distance=Math.Min(distance,(float)CityGeometry.SegmentDistance(
                        new CityPoint(end.x,end.y),g.PA(edge),g.PB(edge),out _));
                Record($"regional approach {road.A.Key}/{road.B.Key}: mouth={end}, street gap={distance:F3}m, built={road.Road.BuiltProgress:F3}, printed={road.Road.IsPrinted}");
                if (distance>.09f || !road.Road.IsPrinted) cut++;
                approaches++;
            }
            var nearPicture = CaptureSurface(app, "05-developed-settlement-near.png");
            while (nearPicture.MoveNext()) yield return null;
            Require(approaches>0 && cut==0, $"Missing or misaligned pioneer road: {cut}/{approaches}");
            int partial = town.MaterializedLotCount - town.Completed;
            mapCheck = CheckPioneerMap(app, towns, site, town.Completed, partial, "06-developed-settlement-map.png", true);
            while (mapCheck.MoveNext()) yield return null;
            Require(app.CityPanorama?.Shown?.City!=null &&
                app.CityPanorama.Shown.City.Graph.Encode().SequenceEqual(developed.City.Graph.Encode()),
                "The panorama diverged from the regional/street graph");
        }
    }
}
#endif
