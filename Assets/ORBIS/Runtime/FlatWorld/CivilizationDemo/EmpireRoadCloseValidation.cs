#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Orbis.Flat
{
    public static class EmpireRoadCloseValidation
    {
        const string Flag = "ORBIS.EmpireRoadClose";

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-ecRoadCloseOut");
            SessionState.SetString(Flag, at >= 0 && at + 1 < args.Length ? args[at + 1] : "ValidationOutput/EmpireRoadClose");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Resume();
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (string.IsNullOrEmpty(SessionState.GetString(Flag, ""))) return;
            EditorApplication.update -= Inspect;
            EditorApplication.update += Inspect;
        }

        static void Inspect()
        {
            if (!Application.isPlaying || Time.frameCount < 4) return;
            EditorApplication.update -= Inspect;
            string output = SessionState.GetString(Flag, "");
            SessionState.EraseString(Flag);
            Directory.CreateDirectory(output);
            var report = new List<string>();
            int result = 0;
            try { Survey(output, report); }
            catch (Exception e) { result = 2; report.Add(e.ToString()); Debug.LogException(e); }
            File.WriteAllLines(Path.Combine(output, "near-road.txt"), report);
            Debug.Log(string.Join("\n", report));
            EditorApplication.Exit(result);
        }

        static void Survey(string output, List<string> report)
        {
            void Check(bool ok, string description)
            {
                if (!ok) throw new InvalidOperationException(description);
                report.Add("PASS " + description);
            }
            var map = new WorldData(128, 64, "treaty road close view", TerrainPreset.Continents);
            for (int i = 0; i < map.Count; i++)
            {
                map.Water[i] = WaterKind.Land;
                map.Elevation[i] = map.WaterLevel[i] = 100;
                map.Biomes[i] = Biome.Grassland;
                map.Climates[i] = Koppen.Cfb;
                map.Fertility[i] = .7f;
                map.DrainOrder[i] = i;
                map.Downstream[i] = -1;
            }
            for (int y = 0; y < map.Height; y++)
            {
                int t=map.Index(61,y);
                map.Water[t]=WaterKind.River;
                map.Runoff[t]=24;
                if (y+1<map.Height) map.Downstream[t]=map.Index(61,y+1);
            }
            FlatTerrainAnalysis.Build(map,default,false);
            Check(map.Facts.RiverCurves.SegmentCount>0,"Fixture has a sub-cell channel.");
            var world = new EmpireWorld(map, 741);
            world.Activate();
            City Found(string name, int x, int y)
            {
                var ruler = WorldOps.Birth(world, name, Sex.Male, WorldOps.NewClan(world, name), null, null, null, 32);
                return WorldOps.FoundRealmAt(world, name, 0x336633, map.Index(x, y), name, ruler).Capital;
            }
            var a = Found("西关", 46, 32);
            var b = Found("东关", 73, 32);
            var c = Found("邻营", 43, 35);
            for (int x = 47; x <= 58; x++) WorldOps.ClaimTile(world, a, map.Index(x, 32));
            for (int x = 72; x >= 59; x--) WorldOps.ClaimTile(world, b, map.Index(x, 32));
            a.Realm.AddMoney(50000); b.Realm.AddMoney(50000);
            var key = (a.Key, b.Key);
            void Month(int month)
            {
                world.Month = month;
                for (int frame = 0; frame < 16; frame++) { FrameClock.Advance(1.1f); RoadNetwork.Tick(); }
            }
            Month(0);
            var plan = RoadNetwork.PlanOf(key);
            Check(plan != null && plan.tiles.Count > 22 && plan.tiles.Any(t => map.Water[t] == WaterKind.River),
                "A real intercity plan runs over 22 cells and crosses a river.");
            Month(1);
            var catalog = new TownSiteCatalog(world);
            catalog.Refresh();
            var root = new GameObject("Close treaty road");
            var camera = new GameObject("Road crew camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f,.14f,.16f);
            var rt = RenderTexture.GetTemporary(832, 384, 24);
            camera.targetTexture = rt;
            var renderer = root.AddComponent<FlatMapRenderer>();
            TownRoadNetwork roads = null;
            float angle = 2f * Mathf.PI / map.Width;
            try
            {
                renderer.Initialize(map);
                var nav = root.AddComponent<FlatScrollNavigator>();
                nav.Initialize(map, camera, renderer);
                nav.SetViewport(new Rect(0, 0, rt.width, rt.height));
                var origin = catalog.Records[a.Id].Location;
                var center = origin;
                void View(PlanetLocation location)
                {
                    center = location;
                    nav.BeginTownView(center, 128f, .5);
                    renderer.Configure(false, nav.PixelsPerTile);
                    nav.SyncMaterials();
                }
                void Draw(float dt = 0) => roads.Draw(nav, center, 5 * angle, 1f, camera, null, true, false, world, dt, dt > 0);
                void Capture(string name)
                {
                    var old = RenderTexture.active;
                    var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    try
                    {
                        camera.Render();
                        RenderTexture.active = rt;
                        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        texture.Apply(false, false);
                        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
                    }
                    finally { RenderTexture.active = old; UnityEngine.Object.Destroy(texture); }
                }
                View(origin);
                using var ruralPaths = new TownAstarNavigation(root.transform);
                roads = new TownRoadNetwork(root.transform, map, ruralPaths, renderer, world);
                roads.Discover(catalog.Records[a.Id], catalog.Sites);
                Check(!roads.DiscoverEmpireRoad(catalog.Records, origin, 4 * angle) && roads.Links.Count == 0 &&
                    RoadBuildingSystem.Get(key) == null && catalog.Records.ContainsKey(c.Id),
                    "A close foreign city and an unfunded international plan create zero local roads.");

                RoadTreatySystem.Save().treaties[$"{a.Realm.Key}_{b.Realm.Key}"] = world.Month;
                int next = 2;
                Month(next++);
                var paid = RoadBuildingSystem.Get(key);
                Check(paid != null && paid.grade == 0 && paid.building > 0, "A cross-border road opens after the treaty and fiscal month.");
                while (paid.building != 0 && paid.progress / plan.terrain < .4f && next < 24) Month(next++);
                Check(paid.progress > 0 && paid.grade == 0 &&
                    roads.DiscoverEmpireRoad(catalog.Records, origin, 4 * angle), "The unfinished treaty road appears from its funded plan.");
                var link = roads.Links.Single();
                Check(link.Plan == plan && link.EmpireRoad == paid && link.Construction == null,
                    "The mesh consumes the core record with no second construction project.");
                float oldWork = paid.progress;
                // The near link extends well past the viewport. Looking only
                // at its origin must not build an invisible articulated crew.
                Draw();
                Check(roads.ActiveConstructionCount == 1 && paid.progress == oldWork &&
                    link.Workers == null && !link.WorkerCart,
                    "Offscreen construction remains funded without spawning unseen workers or their cart.");
                View(link.Road.At(link.Roadhead));
                Draw();
                var crew = link.Workers;
                var cart = link.WorkerCart;
                Check(crew?.Length == 3 && crew.All(w => w && w.gameObject.activeInHierarchy) &&
                    link.WorkerCart && link.WorkerCart.gameObject.activeInHierarchy,
                    "The first view of the roadhead shows all three workers and the cart immediately.");
                var harvest = FlatHarvestResources.Of(map);
                var seller = harvest.CityStock(a.Id);
                var buyer = harvest.CityStock(b.Id);
                seller.Wood = 45; buyer.Wood = 0;
                for (int i = 0; i < 24; i++) Draw(.25f);
                Check(!link.Open && paid.progress == oldWork && link.Road.BuiltProgress == link.Roadhead &&
                    link.Workers?.Length == 3 && link.Workers.All(w => w && w.gameObject.activeInHierarchy) &&
                    link.WorkerCart && link.WorkerCart.gameObject.activeInHierarchy && world.OverlandDispatches.Count == 0,
                    $"Paused calendar keeps all three visible workers and paving at {link.WorkFraction:P1}. Freight waits for completion.");
                var head = link.Road.At(link.Roadhead);
                Check(nav.TryTownSurface(head, out var workPosition, out _) &&
                    Vector3.Distance(link.Workers[1].transform.position, workPosition) < angle * .28f,
                    "The visible worker stands at the same geographic roadhead as the mesh.");
                Check(plan.tiles.All(t => map.Buildings[t] != Structure.Road), "Projecting and animating a core project never stamps independent road cells.");
                Capture("treaty-work-front");
                nav.BeginTownView(head, 1800f, .5);
                renderer.Configure(false, nav.PixelsPerTile);
                nav.SyncMaterials();
                Draw();
                Check(ReferenceEquals(crew, link.Workers) && ReferenceEquals(cart, link.WorkerCart) &&
                    crew.All(w => w && w.gameObject.activeInHierarchy) &&
                    link.WorkerCart && link.WorkerCart.gameObject.activeInHierarchy,
                    "Zooming up to the crew reuses the same three workers and cart.");
                Capture("treaty-crew-close");
                View(head);
                Draw();

                int legs = RoadBuildingSystem.ConnectByPower(a, b, out int built);
                Draw();
                Check(legs == 1 && built == 1 && link.Open && !link.Building && link.Workers == null &&
                    link.Road.BuiltProgress == 1 && roads.Links.Count == 1 &&
                    !roads.DiscoverEmpireRoad(catalog.Records, origin, 4 * angle) && link.Road.HasContinuousGround(),
                    "ConnectByPower completes the existing strip and river bridge, releases its crew and preserves one mesh.");
                var mid = link.Road.At(.5f);
                View(mid);
                Draw();
                Capture("completed-crossing");
                // The printed palette used to return before reading the deck
                // channel. Check both shores on the actual funded road.
                var crossingFilter = root.GetComponentsInChildren<MeshFilter>()
                    .First(f=>f.sharedMesh && f.sharedMesh.name=="Geographic cart road"
                        && f.GetComponent<MeshRenderer>().enabled);
                var marks = crossingFilter.sharedMesh.uv3;
                Check(crossingFilter.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_RoadHasCrossings")>.5f,
                    "The funded deck must enable bank shading.");
                Check(marks.Any(m=>m.x>0 && m.y>0) && marks.Any(m=>m.x<0 || m.y<0),
                    "Paid crossing carries two bank distances instead of a tile-wide boolean.");
                float width=marks.Where(m=>m.x>0 && m.y>0).Max(m=>m.x+m.y);
                Check(width>.09f && width<.65f,$"Crossing follows the river, measured {width:F3} of a cell.");
                var crossing=PlanetCoordinateSystem.FromMapUV(61.5/map.Width,32.5/map.Height);
                var printed=link.Road.IsPrinted;
                link.Road.PrintAs(StreetClass.Trunk);
                nav.BeginTownView(crossing,644f,.5);
                renderer.Configure(false,nav.PixelsPerTile);
                nav.SyncMaterials();
                link.Road.Refresh(nav);
                Capture("paid-bridge-map");
                if (!printed) link.Road.PrintAs(null);
                View(mid);
                Draw();

                // A higher-grade project may start while the road remains open.
                paid.building = Math.Min(5, paid.grade + 1);
                paid.progress = plan.terrain * .5f;
                RoadNetwork.RefreshNow();
                Draw();
                Check(link.Open && link.Building && link.Road.BuiltProgress == 1 && link.Workers?.Length == 3 &&
                    link.Roadhead > .1f && link.Roadhead < .9f, "An upgrade keeps the whole lower-grade road open and brings workers to the partial new surface.");
                paid.building = 0; paid.progress = 0; RoadNetwork.RefreshNow();
                link.NextDemandPoll = 0;
                Draw(.25f);
                var shipment = world.OverlandDispatches.Single();
                Check(shipment.OutboundCargo.Wood > 0 && seller.Wood < 45 && buyer.Wood == 0,
                    "Real surplus dispatches on the completed road and the destination is still empty.");
                float before = shipment.Progress;
                int inventory = seller.Wood;
                roads.Clear();
                Check(!shipment.IsFinished && world.OverlandDispatches.Single() == shipment && shipment.Progress == before &&
                    seller.Wood == inventory && buyer.Wood == 0, "Discarding near geometry preserves the exact in-transit party, progress and inventories.");
                roads.Draw(nav, center, 5 * angle, 1f, camera, null, true, false, world, .25f, true);
                Check(shipment.Progress > before && buyer.Wood == 0, "An undiscovered saved route advances its existing cargo by elapsed time only.");
                before = shipment.Progress;
                Check(roads.DiscoverEmpireRoad(catalog.Records, mid, 3 * angle), "Camera can discover a long paid road from its midpoint.");
                Draw();
                Check(roads.Links.Single().Dispatches.Single() == shipment && shipment.Progress == before &&
                    seller.Wood == inventory && buyer.Wood == 0, "Rediscovery reattaches exactly once without settling or rewinding cargo.");
                roads.Hide();
                int[] sharedTiles = Enumerable.Range(49, 6).Select(x => map.Index(x, 34)).ToArray();
                var points = Array.ConvertAll(sharedTiles, t => PlanetCoordinateSystem.FromMapUV(
                    (t % map.Width + .5) / map.Width, (t / map.Width + .5) / map.Height));
                View(points[2]);
                var older = new GameObject("Shared trunk original");
                var newer = new GameObject("Shared trunk in reverse");
                older.transform.SetParent(root.transform); newer.transform.SetParent(root.transform);
                using var original = new TownMapRoad(older.transform, map, points, angle, null, sharedTiles, empireCorridor: true);
                Array.Reverse(points); Array.Reverse(sharedTiles);
                using var upgrade = new TownMapRoad(newer.transform, map, points, angle, null, sharedTiles, empireCorridor: true);
                var projected = older.GetComponentInChildren<MeshFilter>().sharedMesh;
                original.SetEmpireGrades(2, 0, 0);
                original.Refresh(nav);
                uint full = projected.GetIndexCount(0);
                var owners = new Dictionary<(long, long), int>();
                void ResolveOverlap()
                {
                    owners.Clear();
                    original.ClaimSharedSpans(owners, 2); upgrade.ClaimSharedSpans(owners, 1);
                    original.ApplySharedSpans(owners, 2); upgrade.ApplySharedSpans(owners, 1);
                    original.Refresh(nav); upgrade.Refresh(nav);
                }
                upgrade.SetBuildProgress(.45f); upgrade.SetEmpireGrades(0, 4, .45f);
                ResolveOverlap();
                Check(projected.GetIndexCount(0) > 0 && projected.GetIndexCount(0) < full,
                    "A higher-grade partial project shares the trunk once and preserves the rest of the old mesh.");
                upgrade.SetBuildProgress(1); upgrade.SetEmpireGrades(4, 0, 0);
                ResolveOverlap();
                Check(projected.GetIndexCount(0) == 0 && newer.GetComponentInChildren<MeshFilter>().sharedMesh.GetIndexCount(0) == full,
                    "Opposite-direction copies of the same open trunk emit one surface at the highest grade.");
                owners.Clear(); original.ClaimSharedSpans(owners, 2); original.ApplySharedSpans(owners, 2); original.Refresh(nav);
                Check(projected.GetIndexCount(0) == full, "Dropping the higher-grade route restores the full surviving surface.");
                var gateApproach = points.Skip(1).Take(points.Length - 2).ToArray();
                using var gates = new TownMapRoad(older.transform, map, gateApproach, angle, renderer, sharedTiles, empireCorridor: true);
                gates.Refresh(nav);
                Check(renderer.HasProjectedRoad(sharedTiles[0]) && renderer.HasProjectedRoad(sharedTiles[sharedTiles.Length - 1]),
                    "Rendered city gate approaches replace the seat's regional stub even at an off-centre settlement.");
                gates.Refresh(null);
                Check(!renderer.HasProjectedRoad(sharedTiles[0]) && !renderer.HasProjectedRoad(sharedTiles[sharedTiles.Length - 1]),
                    "Both logical seat strokes return when the gate spans leave the view.");

                // Replace the terrain under a live bridge. This must not require
                // rebuilding the road object or reactivating the campaign.
                var fordTiles=Enumerable.Range(59,6).Select(x=>map.Index(x,32)).ToArray();
                var fordPoints=Array.ConvertAll(fordTiles,t=>PlanetCoordinateSystem.FromMapUV(
                    (t%map.Width+.5)/map.Width,(t/map.Width+.5)/map.Height));
                var fordRoot=new GameObject("Edited crossing");
                fordRoot.transform.SetParent(root.transform,false);
                View(crossing);
                using var ford=new TownMapRoad(fordRoot.transform,map,fordPoints,angle,renderer,fordTiles,empireCorridor:true);
                ford.Refresh(nav);
                var drawn=fordRoot.GetComponentInChildren<MeshFilter>().sharedMesh;
                var paint=fordRoot.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                bool DeckEnabled()=>paint.GetFloat("_RoadHasCrossings")>.5f;
                Check(ford.HasContinuousGround() && DeckEnabled() && drawn.uv3.Any(m=>m.x>0 && m.y>0),"Edited fixture starts with a funded bridge.");
                for(int y=0;y<map.Height;y++) map.Water[map.Index(61,y)]=WaterKind.Land;
                map.Facts=null;
                map.MarkLocalTerrainEdited();
                ford.Refresh(nav);
                Check(ford.HasContinuousGround() && !DeckEnabled() && drawn.uv3.Length==0,"Removing the channel clears the former abutments.");
                map.Water[map.Index(61,32)]=WaterKind.Lake;
                map.MarkLocalTerrainEdited();
                ford.Refresh(nav);
                Check(ford.HasContinuousGround() && DeckEnabled() && drawn.uv3.Any(m=>m.x>0 && m.y>0),"A funded lake crossing rebuilds its deck.");
                map.Water[map.Index(61,32)]=WaterKind.DeepOcean;
                map.MarkLocalTerrainEdited();
                ford.Refresh(nav);
                Check(!ford.HasContinuousGround() && !DeckEnabled() && drawn.uv3.Length==0,"Drowning the crossing cannot create an ocean highway.");
            }
            finally
            {
                roads?.Dispose();
                renderer.ReleaseRenderJobs();
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(root);
            }
        }
    }
}
#endif
