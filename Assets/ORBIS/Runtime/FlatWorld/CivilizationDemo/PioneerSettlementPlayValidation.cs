#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    // -batchmode -force-d3d11 -executeMethod Orbis.Flat.PioneerSettlementPlayValidation.Run -pioneerOut <directory>
    [InitializeOnLoad]
    public static partial class PioneerSettlementPlayValidation
    {
        const string Output = "PioneerPlayValidation.Output";
        static string DirectoryName => SessionState.GetString(Output, "");
        static IEnumerator checks;
        static int lastFrame = -1, errors;
        static double started;
        static string phase;
        static PanelSettings panel;
        static RenderTexture ui, previousPanelTarget;

        static PioneerSettlementPlayValidation()
        {
            if (DirectoryName.Length > 0) Listen();
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run in an isolated batch Editor");
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-pioneerOut");
            string directory = index < 0 ? Path.GetFullPath("ValidationOutput/PioneerSettlement") : args[index + 1];
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "report.txt"), "");
            SessionState.SetString(Output, directory);
            AssetDatabase.DisallowAutoRefresh();
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            Listen();
            EditorApplication.EnterPlaymode();
        }

        static void Listen()
        {
            phase = "opening scene";
            started = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind != LogType.Exception && kind != LogType.Error && kind != LogType.Assert) return;
            errors++;
            Record("UNITY ERROR " + message);
        }

        static void Record(string line)
        {
            File.AppendAllText(Path.Combine(DirectoryName, "report.txt"), line + Environment.NewLine);
            Debug.Log("[PioneerPlay] " + line);
        }

        static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }

        static void Finish(int code)
        {
            Record($"exit={code} unityErrors={errors} frame={Time.frameCount}");
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (panel) panel.targetTexture = previousPanelTarget;
            if (ui) { ui.Release(); Object.DestroyImmediate(ui); }
            SessionState.EraseString(Output);
            EditorApplication.Exit(code);
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup - started > 300) throw new TimeoutException(phase);
                if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                checks ??= Verify();
                if (!checks.MoveNext()) Finish(errors == 0 ? 0 : 1);
            }
            catch (Exception e) { Record("FAIL during " + phase + ": " + e); Finish(1); }
        }

        static IEnumerator Verify()
        {
            FlatWorldApp app;
            TownCivilizationDemo towns;
            EmpireWorld world;
            while (true)
            {
                app = Object.FindFirstObjectByType<FlatWorldApp>();
                towns = Object.FindFirstObjectByType<TownCivilizationDemo>();
                world = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
                if (app && !app.Busy && towns && world != null && ReferenceEquals(app.World, world.Map) && ReferenceEquals(towns.Empire, world)) break;
                yield return null;
            }
            var runner = EmpireCoreDriver.Instance.Runner;
            var nav = app.Navigation;
            var camera = Camera.main;
            var document = app.GetComponentInChildren<UIDocument>();
            panel = document.panelSettings;
            previousPanelTarget = panel.targetTexture;
            int scale = Screen.width < 1000 ? 2 : 1;
            ui = new RenderTexture(Screen.width * scale, Screen.height * scale, 24, RenderTextureFormat.ARGB32);
            panel.targetTexture = ui;
            panel.clearColor = true;
            panel.colorClearValue = Color.clear;
            app.SetFieldSaveTestPause(true);
            double origin = app.World.Day - runner.MapMonth(app.World.Day) * EmpireRunner.DaysPerMonth;
            int CampaignTier(Realm polity)
            {
                string culture = TechnologySystem.GetCultureOf(polity);
                return string.IsNullOrEmpty(culture) ? 1 : Math.Max(1, TechnologySystem.GetEraTier(culture));
            }
            void Clock(double month) => app.World.Day = origin + month * EmpireRunner.DaysPerMonth;
            void Daylight(double month, PlanetLocation at)
            {
                Clock(month);
                app.World.Day = Math.Floor(app.World.Day) + .5 - at.Longitude / PlanetCoordinateSystem.Tau;
            }
            int openingMonth = world.Month, openingCities = world.Cities.Count;
            Record($"opening seed={world.Map.Seed} map={world.Width}x{world.Height} realms={world.LiveRealms.Count} cities={openingCities} month={openingMonth} frame={Time.frameCount}; unmodified population, territory and policies");

            var timberStocks = FlatHarvestResources.Of(world.Map);
            var displaced = new Dictionary<PioneerExpedition, (City refuge, double population, int wood)>();
            void ObserveDisplaced()
            {
                foreach (var tracked in displaced.ToArray())
                {
                    var traveling = tracked.Key;
                    if (world.Pioneers.Contains(traveling)) continue;
                    var refuge = tracked.Value.refuge;
                    Require(!world.Cities.Any(c => c.Tile == traveling.DestinationTile && c.PioneerMotherRealmId == traveling.RealmId),
                        "A displaced party also founded a city at its former destination");
                    int wood = timberStocks.Cities.TryGetValue(refuge.Id, out var stock) ? stock.Wood : 0;
                    Record($"displaced party retired month={world.Month} source={traveling.SourceCityId} mother={traveling.RealmId} refugees={traveling.Population} timber={traveling.Timber} refuge={refuge.Name}#{refuge.Id} populationAcrossMonth={tracked.Value.population:F0}->{refuge.Population:F0} woodAcrossMonth={tracked.Value.wood}->{wood} foundedAtTarget=False");
                    displaced.Remove(traveling);
                }
                foreach (var traveling in world.Pioneers)
                {
                    var home = world.CityByKey(traveling.SourceCityId);
                    var mother = world.RealmByKey(traveling.RealmId);
                    if (home?.Realm == mother || displaced.ContainsKey(traveling)) continue;
                    var refuge = mother?.Capital ?? home;
                    if (refuge == null || !refuge.Alive || refuge.Realm == null)
                        refuge = world.Cities.FirstOrDefault(c => c.Alive && c.Realm != null);
                    if (refuge == null) continue;
                    int wood = timberStocks.Cities.TryGetValue(refuge.Id, out var stock) ? stock.Wood : 0;
                    displaced.Add(traveling, (refuge, refuge.Population, wood));
                    Record($"displaced party observed month={world.Month} source={home?.Id} sourceOwner={home?.Realm?.Id} mother={traveling.RealmId} expectedRefuge={refuge.Id} travelers={traveling.Population} timber={traveling.Timber}");
                }
            }
            var observed = new HashSet<PioneerExpedition>();
            TownSite verifiedSite = null;
            int transferredTimber = 0;
            while (verifiedSite == null)
            {
                phase = "finding an early expedition that reaches its destination";
                Require(world.Month < openingMonth + 30, "No early expedition reached a still-free site in thirty campaign months");
                ObserveDisplaced();
                var party = world.Pioneers.Where(p => !observed.Contains(p) && p.DepartureMonth + p.TravelMonths > world.Month &&
                    world.CityByKey(p.SourceCityId)?.Realm == world.RealmByKey(p.RealmId) &&
                    world.Realms[p.RealmId].Alive && CampaignTier(world.Realms[p.RealmId]) <= 4 &&
                    PioneerLand.ValidDestination(world, p.DestinationTile, p.SourceCityId) && p.Route.All(t => PioneerLand.CanTraverse(world, t, p.RealmId)))
                    .OrderByDescending(p => timberStocks.StandingWood[p.DestinationTile] > 0)
                    .ThenByDescending(p => world.Realms[p.RealmId].Capital?.Id == p.SourceCityId)
                    .FirstOrDefault();
                if (party == null)
                {
                    int requested = world.Month + 1;
                    Clock(requested + .01);
                    while (world.Month < requested) yield return null;
                    continue;
                }
                observed.Add(party);
                var trip = TraceExpedition(party);
                while (trip.MoveNext()) yield return null;
            }
            var growth = VerifyFoundersAtWork(app, towns, world, verifiedSite, transferredTimber);
            while (growth.MoveNext()) yield return null;
            GrowthPhase("existing independent town development regressions");
            TownDevelopmentRegression.Run();
            Record("PASS TownDevelopmentRegression.Run including CheckPioneerConstruction");

            IEnumerator TraceExpedition(PioneerExpedition party)
            {
                var source = world.Cities[party.SourceCityId];
                var realm = world.Realms[party.RealmId];
                var route = party.Route;
                int target = party.DestinationTile, due = party.DepartureMonth + party.TravelMonths, foundingTimber = party.Timber;
                Record($"observed candidate in month {world.Month}: source={source.Id}@{source.Tile}, routeStart={route[0]}, owner={source.Realm?.Id}/{realm.Id}, target={target} ownedBy={world.TileCity[target]}, cityOnTarget={world.Cities.Any(c => c.Alive && c.Tile == target)}, travelers={party.Population}, timber={foundingTimber}");
                Require(party.Timber == PioneerSettlementSystem.FoundingTimber && source.Realm == realm && party.Population > 0 && route.Length >= 2 && route[0] == source.Tile &&
                    world.TileCity[target] == -1 && !world.Cities.Any(c => c.Alive && c.Tile == target), "Invalid source, travelers, or destination already settled");
                for (int i = 1; i < route.Length; i++)
                {
                    int a = route[i - 1], b = route[i];
                    Require(Enumerable.Range(0, 4).Any(d => world.Map.SphereNeighbor(a, d) == b) &&
                        PioneerLand.CanTraverse(world, b, realm.Id) && SettlementGround.RoadEdge(world.Map, a, b),
                        $"Not a traversable shared land edge: {a} -> {b}");
                }
                Record($"departed month={party.DepartureMonth} due={due} source={source.Name}#{source.Id} mother={realm.Name}#{realm.Id} tier={CampaignTier(realm)} travelers={party.Population} foundingTimber={party.Timber} route={string.Join(",", route)} targetOwner={world.TileCity[target]}");

                phase = "the two in-transit map positions";
                double firstMonth = world.Month + .18, secondMonth = world.Month + .76;
                var center = Location(world, route, party.RoutePosition((firstMonth + secondMonth) * .5));
                Daylight(firstMonth, center);
                nav.BeginTownView(center, 200, app.CalendarDay);
                Vector2 firstScreen = default;
                float firstRoutePosition = 0;
                for (int sample = 0; sample < 2; sample++)
                {
                    if (sample == 1) Daylight(secondMonth, center);
                    for (int i = 0; i < 8; i++) yield return null;
                    var actor = towns.Roads.PioneerActor(source.Id);
                    var renderers = actor ? actor.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray() : Array.Empty<MeshRenderer>();
                    double month = runner.MapMonth(app.CalendarDay);
                    float pos = (float)party.RoutePosition(month);
                    var location = Location(world, route, pos);
                    Require(towns.RegionVisible && towns.Roads.VisiblePioneerCount > 0 && actor && renderers.Length > 0,
                        $"No regional pioneer meshes at month {month:F3}, px/tile={nav.PixelsPerTile:F1}, region={towns.RegionVisible}, visible={towns.Roads.VisiblePioneerCount}");
                    Vector3 screen = camera.WorldToScreenPoint(actor.position);
                    bool expectedOnMap = nav.TryProjectLocationToScreen(location, out var expected);
                    float error = Vector2.Distance(expected, screen);
                    Require(world.TileCity[target] == -1 && expectedOnMap && screen.z > 0 && camera.pixelRect.Contains(screen) && error < 5,
                        $"Pioneer is off its projected route at {month:F3}: expected {expected}, actor {screen}, error {error:F1}px");
                    var pick = camera.WorldToScreenPoint(actor.TransformPoint(new Vector3(0, .85f, -.1f)));
                    Require(towns.Roads.TryInspectPioneer(camera, pick, out string caption) && caption.Contains(source.Name) && caption.Contains(party.Population.ToString()),
                        "The projected party does not identify its actual home and travelers");
                    SavePanel(sample == 0 ? "00a-transit-map.png" : "00b-transit-map.png");
                    if (sample == 0)
                    {
                        firstScreen = screen;
                        firstRoutePosition = pos;
                        int pixels = PioneerPixels(camera, actor, renderers);
                        Require(pixels > 0, "The regional pioneer meshes did not affect any camera pixels");
                        Record($"transit visible month={month:F3} routeIndex={pos:F3} screen={screen} errorPx={error:F2} activeMeshes={renderers.Length} pixels={pixels} title={caption.Replace('\n', ' ')}");
                    }
                    else
                    {
                        float moved = Vector2.Distance(screen, firstScreen);
                        Require(pos > firstRoutePosition && moved > 12, $"The party did not advance across the stationary map camera: {moved:F1}px");
                        Record($"transit moved month={month:F3} routeIndex={pos:F3} screen={screen} errorPx={error:F2} movedPx={moved:F1} frame={Time.frameCount}");
                    }
                }

                phase = "close map view of the walking party and its live hover";
                var close = Location(world, route, party.RoutePosition(runner.MapMonth(app.CalendarDay)));
                nav.Recenter(close, app.CalendarDay);
                yield return null;
                var anchor = camera.pixelRect.center;
                float wheel = (float)(Math.Log(nav.PixelsPerTile / 1600d) / PlanetScrollNavigationMath.ZoomRate);
                towns.BeforeWheel(anchor, wheel);
                Require(nav.TownZoomAvailable && towns.Roads.HasPioneerNear(close, 2 * Mathf.PI / world.Width * .25f),
                    "Zooming onto the visible party did not unlock the outdoor close view");
                while (wheel < -.001f)
                {
                    float notch = Mathf.Max(wheel, -12);
                    towns.BeforeWheel(anchor, notch);
                    nav.Wheel(notch, anchor, app.CalendarDay);
                    wheel -= notch;
                    yield return null;
                }
                for (int i = 0; i < 180 && nav.PixelsPerTile < 1450; i++) yield return null;
                Require(nav.PixelsPerTile >= 1200 && nav.TownZoomAvailable, $"The in-game zoom stopped at {nav.PixelsPerTile:F1} pixels/tile");
                var walkers = towns.Roads.PioneerActor(source.Id);
                Require(walkers && towns.RegionVisible, "Party is missing from the close map camera");
                var root = document.rootVisualElement;
                var body = walkers.GetComponentInChildren<MeshRenderer>();
                var properties = new MaterialPropertyBlock();
                body.GetPropertyBlock(properties);
                float idleClip = properties.GetVector("_HanClip").x;
                double stoppedAt = runner.MapMonth(app.CalendarDay);
                app.SetFieldSaveTestPause(false);
                for (int i = 0; i < 5; i++)
                {
                    Vector2 pointOnScreen = camera.WorldToScreenPoint(walkers.TransformPoint(new Vector3(0, .85f, -.1f)));
                    var size = root.contentRect.size;
                    var pointOnPanel = root.LocalToWorld(new Vector2(pointOnScreen.x * size.x / Screen.width,
                        (1 - pointOnScreen.y / Screen.height) * size.y));
                    var hit = root.panel.Pick(pointOnPanel) ?? root;
                    using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = pointOnPanel });
                    move.target = hit; hit.SendEvent(move);
                    yield return null;
                }
                bool named = root.Query<Label>(className: "town-party-pin").ToList().Any(label => label.text == "拓荒队" &&
                    label.resolvedStyle.display != DisplayStyle.None && label.visible);
                var hover = root.Q<Label>("outdoorWorkTooltip");
                Require(named && hover != null && hover.resolvedStyle.display != DisplayStyle.None &&
                    hover.text.Contains(source.Name) && hover.text.Contains(party.Population.ToString()), "The map label or hovered expedition information failed to display");
                int closePixels = PioneerPixels(camera, walkers, walkers.GetComponentsInChildren<MeshRenderer>()
                    .Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray());
                Require(closePixels >= 80, $"Close map only drew {closePixels} traveler pixels at {nav.PixelsPerTile:F1} px/tile");
                body.GetPropertyBlock(properties);
                var walkingClip = properties.GetVector("_HanClip");
                Require(runner.MapMonth(app.CalendarDay) > stoppedAt && walkingClip.x != idleClip && walkingClip.y > 1,
                    $"The live clock did not switch the actor to its walking clip: idle={idleClip}, current={walkingClip}");
                SavePanel("01-pioneers-en-route.png");
                Record($"close map={ui.width}x{ui.height} zoom={nav.PixelsPerTile:F0}px/tile geometryPixels={closePixels} walkingClip={walkingClip} idleStart={idleClip} pin=拓荒队 hover={hover.text.Replace('\n', ' ')}");
                app.SetFieldSaveTestPause(true);

                phase = "arrival on the originally unclaimed site";
                while (world.Month < due)
                {
                    int requested = world.Month + 1;
                    if (requested == due)
                    {
                        CheckNationalCensus(app, root, world, realm);
                        var seat = Location(world, route, route.Length - 1);
                        double noon = .5 - seat.Longitude / PlanetCoordinateSystem.Tau;
                        app.World.Day = Math.Ceiling(origin + requested * EmpireRunner.DaysPerMonth - noon) + noon;
                    }
                    else Clock(requested + .01);
                    while (world.Month < requested) yield return null;
                    ObserveDisplaced();
                    if (world.Month < due)
                    {
                        if (!world.Pioneers.Contains(party) || world.TileCity[target] != -1)
                        {
                            Record($"interrupted month={world.Month} due={due} source={source.Id} sourceOwner={source.Realm?.Id} target={target} targetOwner={world.TileCity[target]} stillTraveling={world.Pioneers.Contains(party)} routeOwners={string.Join(",", route.Select(world.RealmOfTile))}");
                            yield break;
                        }
                    }
                }
                var colony = world.CityAt(target);
                if (colony == null || colony.Tile != target || colony.PioneerMotherRealmId != realm.Id || colony.FoundedMonth != due || colony.Realm != realm)
                {
                    Record($"arrival prevented month={world.Month} due={due} source={source.Id} sourceOwner={source.Realm?.Id} target={target} tileCity={world.TileCity[target]} stillTraveling={world.Pioneers.Contains(party)} routeOwners={string.Join(",", route.Select(world.RealmOfTile))}");
                    yield break;
                }
                Require(!world.Pioneers.Contains(party) && colony.Alive &&
                    colony.Realm == realm && realm.Cities.Contains(colony) && colony.IsMotherCountrySettlement && world.RealmAt(target) == realm &&
                    colony.Tiles.Contains(target) && colony.FoundedMonth == due && colony.Population > 0, "Arriving party failed to found a living mother-country city");
                Require(world.Annals.Entries.Count(e => e.Kind == AnnalKind.CityFounded && e.A == colony.Id && e.B == realm.Id) == 1, "Incorrect number of founding entries");
                for (int i = 0; i < 5; i++) yield return null;
                var site = towns.FindSiteForCity(colony.Id);
                Require(site != null && !site.Village && site.Tile == target && site.City == colony && site.Realm == realm.Name && site.Scale > 0 &&
                    towns.Roads.PioneerActor(source.Id) == null, "New city missing from the live map catalog or its travelers still exist");
                Record($"founded month={world.Month} city={colony.Name}#{colony.Id} mother={realm.Name}#{realm.Id} tile={target} tileCity={world.TileCity[target]} tileRealm={world.RealmOfTile(target)} population={colony.Population:F0} catalogPopulation={site.Population} cityCount={world.Cities.Count} foundingEvents=1 actorRetired=True");
                CheckNationalCensus(app, root, world, realm);

                verifiedSite = site;
                transferredTimber = foundingTimber;
            }
        }

        static void CheckNationalCensus(FlatWorldApp app, VisualElement root, EmpireWorld world, Realm realm)
        {
            const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(FlatWorldApp).GetMethod("OpenCoreState", methods).Invoke(app, new object[] { realm, "cities" });
            var page = root.Q(className: "ec-win-main");
            var population = page.Query<Label>(className: "ec-kpi-l").ToList().Single(label => label.text == "人口");
            string shown = population.parent.Q<Label>(className: "ec-kpi-n").text;
            string verdict = page.Query<Label>(className: "ec-verdict").ToList().Single(label => label.text.StartsWith("都城占全国人口")).text;
            var traveling = world.Pioneers.Where(p => p.RealmId == realm.Id).Sum(p => p.Population);
            int total = (int)(realm.Cities.Where(c => c.Alive).Sum(c => c.Population) + traveling);
            int share = Mathf.RoundToInt((float)(100 * realm.Capital.Population / total));
            Require(shown == Arc.Count(total) && verdict == $"都城占全国人口 {share}%",
                $"National census shows {shown} and {verdict}; expected {total} including {traveling} travelers and {share}%");
            Record($"national census month={world.Month} total={total} traveling={traveling} capitalShare={share}%");
            typeof(FlatWorldApp).GetMethod("CloseHudWindow", methods).Invoke(app, null);
        }

        static PlanetLocation Location(EmpireWorld world, int[] route, double position)
        {
            int i = Math.Min((int)position, route.Length - 2);
            PlanetVector Normal(int tile) => PlanetCoordinateSystem.SurfaceNormal(PlanetCoordinateSystem.FromMapUV(
                (tile % world.Width + .5) / world.Width, (tile / world.Width + .5) / world.Height));
            var a = Normal(route[i]);
            var b = Normal(route[i + 1]);
            return PlanetCoordinateSystem.FromWorld(a * (1 - position + i) + b * (position - i), default, 1);
        }

        static Color32[] Read(RenderTexture target)
        {
            var old = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                texture.Apply(false, false);
                return texture.GetPixels32();
            }
            finally { RenderTexture.active = old; Object.DestroyImmediate(texture); }
        }

        static int Difference(Color32 a, Color32 b) => Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));

        // Compare on/off/on within one rendered frame; only this party's previously enabled meshes change.
        static int PioneerPixels(Camera camera, Transform actor, MeshRenderer[] renderers)
        {
            var previous = camera.targetTexture;
            var target = RenderTexture.GetTemporary(camera.pixelWidth, camera.pixelHeight, 24, RenderTextureFormat.ARGB32);
            try
            {
                camera.targetTexture = target;
                Vector3 uv = camera.WorldToViewportPoint(actor.position);
                int x = (int)(uv.x * target.width), y = (int)(uv.y * target.height);
                camera.Render(); var on = Read(target);
                foreach (var renderer in renderers) renderer.enabled = false;
                camera.Render(); var off = Read(target);
                foreach (var renderer in renderers) renderer.enabled = true;
                camera.Render(); var restored = Read(target);
                int changed = 0;
                for (int row = Math.Max(0, y - 72); row < Math.Min(y + 72, target.height); row++)
                for (int col = Math.Max(0, x - 72); col < Math.Min(x + 72, target.width); col++)
                {
                    int k = row * target.width + col;
                    if (Difference(on[k], off[k]) >= 12 && Difference(restored[k], off[k]) >= 12 && Difference(on[k], restored[k]) < 8) changed++;
                }
                return changed;
            }
            finally
            {
                foreach (var renderer in renderers) renderer.enabled = true;
                camera.targetTexture = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // The game camera and UI Toolkit panel have different viewports. Composite the real camera inside its HUD opening.
        static void SavePanel(string filename)
        {
            var camera = Camera.main;
            var rect = camera.pixelRect;
            float scaleX = ui.width / (float)Screen.width, scaleY = ui.height / (float)Screen.height;
            var viewport = new RectInt(Mathf.RoundToInt(rect.x * scaleX), Mathf.RoundToInt(rect.y * scaleY),
                Mathf.RoundToInt(rect.width * scaleX), Mathf.RoundToInt(rect.height * scaleY));
            var previous = camera.targetTexture;
            var target = RenderTexture.GetTemporary(viewport.width, viewport.height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(ui.width, ui.height, TextureFormat.RGBA32, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                var map = Read(target);
                var pixels = Read(ui);
                for (int y = 0; y < ui.height; y++)
                for (int x = 0; x < ui.width; x++)
                {
                    int k = x + y * ui.width;
                    var hud = pixels[k];
                    int mx = x - viewport.x, my = y - viewport.y;
                    var ground = (uint)mx < target.width && (uint)my < target.height ? map[mx + my * target.width] : new Color32(15, 20, 24, 255);
                    int alpha = 255 - hud.a;
                    pixels[k] = new Color32((byte)Math.Min(255, hud.r + ground.r * alpha / 255),
                        (byte)Math.Min(255, hud.g + ground.g * alpha / 255), (byte)Math.Min(255, hud.b + ground.b * alpha / 255), 255);
                }
                image.SetPixels32(pixels); image.Apply(false, false);
                File.WriteAllBytes(Path.Combine(DirectoryName, filename), image.EncodeToPNG());
            }
            finally { camera.targetTexture = previous; RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(image); }
        }
    }
}
#endif
