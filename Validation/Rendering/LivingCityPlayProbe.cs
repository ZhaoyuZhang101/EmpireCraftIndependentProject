// Copy this file to Assets/ORBIS/Runtime/FlatWorld/CityView in a disposable project.
// -batchmode -force-d3d11 -executeMethod Orbis.Flat.LivingCityPlayProbe.Run -cityMode Baseline -cityReport <dir>
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    [InitializeOnLoad]
    public static class LivingCityPlayProbe
    {
        const string Key = "Orbis.LivingCityProbe.";
        static string Folder => SessionState.GetString(Key + "out", "");
        static string Mode => SessionState.GetString(Key + "mode", "");
        static string error;
        static Camera cam;
        static FlatWorldApp app;
        static FlatScrollNavigator nav;
        static TownCivilizationDemo demo;
        static TownSite site;
        static void Report(string s) => File.AppendAllText(Path.Combine(Folder, "report.txt"), s + "\n");
        static LivingCityPlayProbe()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && Folder.Length > 0) _ = Observe();
            };
        }
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use an isolated test project.");
            var args = Environment.GetCommandLineArgs();
            var dest = args[Array.IndexOf(args, "-cityReport") + 1];
            Directory.CreateDirectory(dest);
            SessionState.SetString(Key+"out", dest);
            SessionState.SetString(Key+"mode", args[Array.IndexOf(args, "-cityMode") + 1]);
            File.WriteAllText(Path.Combine(dest, "report.txt"), "Play probe " + Mode + "\n");
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            PlayModeWindow.SetCustomRenderingResolution(1600, 900, "Living city");
            EditorApplication.EnterPlaymode();
        }
        static void OnLog(string s, string trace, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) error ??= s + "\n" + trace;
        }
        static void Check(bool ok, string why)
        {
            if (!ok || error != null) throw new InvalidOperationException(error ?? why);
        }
        static async Task Wait(Func<bool> ok, string phase, int timeout = 160)
        {
            double end = EditorApplication.timeSinceStartup + timeout;
            while (!ok())
            {
                Check(EditorApplication.timeSinceStartup < end, "Timeout " + phase);
                await Awaitable.NextFrameAsync();
            }
        }
        static async Task Frames(int n)
        {
            while (n-- > 0) { Check(true, "frame"); await Awaitable.NextFrameAsync(); }
        }
        static Color32[] Shot(string name, bool compare=false)
        {
            int w = cam.pixelWidth, h = cam.pixelHeight;
            var old = cam.targetTexture;
            var active = RenderTexture.active;
            var output = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(w,h,TextureFormat.RGB24,false,false);
            try
            {
                cam.targetTexture = output;
                cam.Render();
                RenderTexture.active = output;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply(false);
                File.WriteAllBytes(Path.Combine(Folder, name + ".png"), pixels.EncodeToPNG());
                Report($"{name} {w}x{h} ppt={nav.PixelsPerTile:F1} ppm={CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width):F3} era={demo.CityMaps?.ShownEra(site.Key)}");
                return compare ? pixels.GetPixels32() : null;
            }
            finally
            {
                cam.targetTexture = old;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(output);
                UnityEngine.Object.Destroy(pixels);
            }
        }
        static async Task CheckGreen()
        {
            var trees = (FlatTreePresenter)typeof(FlatWorldApp).GetField("trees",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(app);
            var world = app.World;
            bool grove = false, marsh = false;
            for (int i = world.Count/3; i < world.Count*2/3 && (!grove || !marsh); i++)
            {
                var wet = world.Facts.Vegetation[i] == VegetationCover.Marsh;
                if (wet ? marsh : grove || world.Facts.Canopy[i] < .81f) continue;
                if (FlatTerrainAnalysis.AreaWater(world.Water[i]) || world.Elevation[i] > 1800 || world.Buildings[i] != Structure.None) continue;
                var loc = PlanetCoordinateSystem.FromMapUV(((i%world.Width)+.5)/world.Width, ((i/world.Width)+.5)/world.Height);
                if (!wet)
                {
                    if (!FlatPhysicalTrees.TryGet(world,i,0,out var tree)) continue;
                    loc = new PlanetLocation(tree.Longitude,tree.Latitude);
                }
                nav.SetStreetScale(0);
                nav.BeginTownView(loc, 1250, app.CalendarDay);
                nav.SurfaceMaterial.SetFloat("_FlatDayNight",0);
                trees.Tick(true);
                if (wet && trees.SedgesInView < 30 || !wet && trees.VisibleCount < 2) continue;
                foreach (var target in wet ? new[]{1600f} : new[]{60f, 350f, 1500f})
                {
                    nav.BeginTownView(loc,target,app.CalendarDay);
                    nav.SurfaceMaterial.SetFloat("_FlatDayNight",0);
                    trees.Tick(true);
                    string key = (wet ? "wetland-" : "forest-") + (int)target;
                    Shot(key);
                    Check(trees.VisibleSprites == 0 && trees.IsDrawingModels, "Flat vegetation in " + key);
                    Check(trees.GrassTuftsInView <= 2048 && (!wet || trees.SedgesInView > 0), "grass or sedge missing");
                    Report($"terrain={i} meshes={trees.VisibleCount} grass={trees.GrassTuftsInView} sedge={trees.SedgesInView} groups={trees.GrassBatchesInView}");
                }
                if (wet) marsh = true; else grove = true;
                await Frames(1);
            }
            Check(grove && marsh,"No forest or marsh test site");
            for (float metres=3500;metres<=15000;metres+=500)
            {
                float size = FlatTreePresenter.CloseStature(metres,metres)*.172f*metres;
                Check(size >= 9.9f && size < 10.8f, "tree not at world scale " + size);
            }
        }

        static async Task CheckStreetScale(LivingCitySurface layer,float ppt,CityStreetWallPlan.Portal gate)
        {
            var doorway = new Vector3((float)gate.Centre.X,0,(float)gate.Centre.Y);
            // The reference street view has an adult about 64 pixels tall on a 900px frame.
            // Increase the room available to the camera. Never rescale the resident to fit.
            var near = new Vector2(doorway.x,doorway.z)+(new Vector2((float)gate.Outside.X,(float)gate.Outside.Y)*7);
            nav.BeginTownView(site.Offset(near * CityViewTerrain.TownMetresPerCityMetre),ppt*2.35f,app.CalendarDay);
            await Frames(8);
            var cursor = cam.pixelRect.center+new Vector2(-17,11);
            var anchor = layer.Frame.Ground(cursor);
            float drift=0;
            int count=0;
            while(count<24 && layer.Frame.PixelsPerMetre<68.5f)
            {
                demo.BeforeWheel(cursor,-3);
                nav.Wheel(-3,cursor,app.CalendarDay);
                await Frames(5);
                drift=Mathf.Max(drift,(layer.Frame.Screen(anchor)-cursor).magnitude);
                count++;
            }
            await Frames(42);
            float actor=(layer.Frame.Screen(anchor+Vector3.up*1.68f)-layer.Frame.Screen(anchor)).magnitude;
            Report($"wheel {count} steps, cursor slip {drift:F3}px, adult {actor:F2}px, street {layer.Frame.PixelsPerMetre:F2}px/m");
            Check(actor>=80 && actor<=84 && Math.Abs(ppt*69-4058.8f)<1,"camera cannot reach original worker scale");
            Check(CityViewTerrain.TownMetresPerCityMetre==1,"original workers must not be scaled to the map plan");
            Check(drift<=3.5f,"street slips away under wheel");
            Vector3 at = doorway + new Vector3((float)gate.Outside.X,0,(float)gate.Outside.Y)*5;
            nav.BeginTownView(site.Offset(new Vector2(at.x,at.z)*CityViewTerrain.TownMetresPerCityMetre),ppt*52,app.CalendarDay);
            await Frames(22);
            Shot("scale-door");
            Report($"Han RT positions={layer.HanSubmitted} real wardrobe={layer.HanWardrobe}");
            Check(layer.HanWardrobe && layer.HanSubmitted>0,"original Han RT wardrobe missing");
        }

        static async Task CheckWalls(LivingCitySurface layer, float ppt)
        {
            var ring=layer.Rings.First(r=>r.Rank==0);
            var part=Enumerable.Range(0,20).Select(k=>ring.HitSpan(k)).Where(layer.CanPractice)
                .OrderByDescending(s=>s.Length-Math.Abs(s.Outside.Y+1)*3).First();
            var at=new Vector2((float)part.Centre.X,(float)part.Centre.Y);
            nav.BeginTownView(site.Offset(at),ppt*31,app.CalendarDay);
            await Frames(14);
            var town=layer.Town;
            var real=demo.CityMaps.SiegeOf(site.Key);
            long original=real?.Signature??0;
            Check(layer.ToggleExercise(part.Section),"exercise unavailable");
            void Step(float time)
            {
                while(time>.0001f)
                {
                    var dt=Mathf.Min(.1f,time);
                    time-=dt;
                    layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,dt,town,dt);
                }
            }
            Step(2.4f);
            Check(layer.WallGuardCount>0 && layer.WallOpponents>0,"no animated soldiers");
            Shot("wall-ascent");
            Step(2.25f);
            Report($"rampart section={part.Section} length={part.Length:F2}m guards={layer.WallGuardCount} opponents={layer.WallOpponents}");
            Shot("wall-exchange");
            Step(5);
            Check(layer.ContactStage==1,"wall scar missing");
            Step(2);
            Check(layer.ContactStage==2,"wall damage missing");
            Shot("wall-damaged");
            Step(1.6f);
            await Wait(()=>!layer.PassagePending,"breach A*",8);
            Check(layer.HasPassage,"A* could not reach inner street");
            Step(5.8f);
            Check(layer.ContactStage==3 && layer.InsideCount>0,"no one passed the actual gap");
            Report($"stage={layer.ContactStage} A* crossing={layer.HasPassage} inside={layer.InsideCount}");
            Shot("wall-breach");
            Check(layer.ToggleExercise(part.Section),"could not end practice");
            Step(1);
            Check(!layer.Exercising && !layer.HasPassage && (demo.CityMaps.SiegeOf(site.Key)?.Signature??0)==original,"drill changed campaign");
            Shot("wall-restored");
        }

        static async Task CheckHome(CityBuilding house, float ppt)
        {
            var xy=new Vector2((float)house.Centre.X,(float)house.Centre.Y);
            nav.BeginTownView(site.Offset(xy),ppt*63,app.CalendarDay);
            await Frames(14);
            var layer=demo.Streets;
            var spot=layer.Frame.Screen(new Vector3(xy.x,2,xy.y));
            Check(layer.HouseAt(spot,out _)==house, "missed occupied lot");
            var before=Shot("house",true);
            Check(demo.Pick(spot),"click on a house was ignored");
            await Frames(4);
            Check(layer.OpenRoom==house && layer.RoomScale.x>0 && layer.RoomScale.y==1, "room left its lot");
            var open=Shot("interior",true);
            int changed=0;
            for(int i=0;i<before.Length;i++) if(Math.Abs(before[i].r-open[i].r)>32)changed++;
            Check(changed>17000,"roof still covers the room");
            Report($"interior {house.Kind}, size={house.Width:F1}x{house.Depth:F1}, scale={layer.RoomScale} affected={changed}, indoors={layer.Indoors}");
            Check(layer.Indoors>0,"room has no resident");
            if (layer.Indoors>0)
            {
                var guest=layer.RoomResident;
                var p=layer.Frame.Screen((guest.Feet+guest.Head)*.5f);
                Check(demo.Pick(p) && demo.Inspected==guest.Person && demo.TryReadPerson(out var card)
                    && card.Activity.Contains("室内"),"cannot select the resident inside");
                demo.ClosePerson();
            }
            var edge=layer.Frame.Screen(new Vector3(xy.x, .3f,xy.y));
            Check(demo.Pick(edge) && layer.OpenRoom==null,"second click did not close cutaway");
            await Frames(2);
            Check(demo.Pick(spot),"could not open twice");
            nav.BeginTownView(site.Location,ppt*4,app.CalendarDay);
            await Frames(10);
            Check(layer.OpenRoom==null,"interior stayed active at city scale");
        }

        static async Task Observe()
        {
            int code = 1;
            Application.logMessageReceived += OnLog;
            try
            {
                Report($"{Application.unityVersion} {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
                await Wait(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && app.World != null && !app.Busy
                    && (demo = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>()) && demo.DemonstrationSite != null, "world", 420);
                nav = app.Navigation;
                cam = Camera.main;
                site = demo.DemonstrationSite;
                Report($"world={app.World.Width}, site={site.Name}/{site.Key} family={site.ArchitectureFamily} population={site.Population} live={CityViewBuilder.EraOf(site)} scale={site.Scale}");
                if (Mode=="Terrain")
                {
                    var town=demo.DevelopmentAt(site.Key);
                    var others = new TownSiteCatalog(site.City.World);
                    others.Refresh();
                    foreach(var other in others.Sites.Where(s=>s.Key!=site.Key).OrderBy(s=>site.LocalMetres(s.Location).magnitude).Take(20))
                        Report($"{other.Key}: {other.Name} {site.LocalMetres(other.Location)} {(other.Village?"village":"town")}");
                    for(int y=360;y>=-360;y-=12)
                    {
                        var line="";
                        for(int x=-540;x<=540;x+=12)
                            line+=(x==0 && y==0) ? "+" : town.SampleUrbanTerrain(new Vector2(x,y)) switch {
                            UrbanTerrainKind.DryFlat=>".", UrbanTerrainKind.River=>"R", UrbanTerrainKind.SteepSlope=>"^",_=>"~" };
                        Report(line);
                    }
                    Check(Mathf.Abs(1-CityViewTerrain.TownMetresPerCityMetre)<.0001f, "The town and its workers must use a common metre");
                    Report("PASS");
                    code=0;return;
                }
                var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
                root.Q<DropdownField>("layer").index = (int)MapLayer.Natural;
                var grid = root.Q<Toggle>("grid");
                if (grid != null) grid.value = false;
                var contours = root.Q<Toggle>("contours");
                if (contours != null) contours.value = false;
                app.GetComponentInChildren<FlatMapRenderer>().CompleteLayerWarmup();
                CityMapLayer.PreviewEra = 2;
                nav.BeginTownView(site.Location, 70, app.CalendarDay);
                await Wait(() => demo.CityMaps != null && demo.CityMaps.HasNear(site.Key) && !nav.UsingShaderPreview, "first plan");
                await Frames(12);
                var plan = demo.CityMaps.StreetPlan(site.Key);
                Check(plan?.City != null && plan.Layout != null, "No committed layout at near zoom");
                Report($"plan {plan.Era}, {plan.City.Graph.Nodes.Count} nodes, {plan.City.Graph.Edges.Count(e=>e.Alive)} roads, " +
                    $"{plan.Layout.Lots.Sum(l=>l.Buildings.Count)} lots, {plan.City.Walls.Count(w=>!w.Demolished)} walls, {plan.City.Walls.Sum(w=>w.Gates.Count)} gates.");
                Shot("overview");
                nav.BeginTownView(site.Location, 87, app.CalendarDay);
                await Frames(16);
                Shot("map");
                Check(ReferenceEquals(plan, demo.CityMaps.StreetPlan(site.Key)), "Zoom rebuilt the city");
                if (Mode != "Baseline")
                {
                    float ppt = 1f / CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width) * nav.PixelsPerTile;
                    Report($"tile span={ppt:F2}m, actual worker metre={site.Scale*app.World.Width/(Mathf.PI*2):F5} tiles");
                    foreach (float resolution in new[]{2.35f, 4.5f, 11f})
                    {
                        nav.BeginTownView(site.Location, ppt*resolution, app.CalendarDay);
                        await Wait(()=>demo.InStreets && demo.Streets.HousesDrawn>0,"street view");
                        await Frames(24);
                        var layer = demo.Streets;
                        var frame = layer.Frame;
                        Check(layer.Paved,"missing road mesh");
                        Check(layer.ShadowResolution >= 1024, "solar atlas unavailable");
                        float angle = Mathf.PI*2/app.World.Width;
                        float height = nav.StreetModelScale(site.Scale, angle) / angle * nav.CityMetresPerTile;
                        Check(Mathf.Abs(height-1) < .001f, "a road person and a city person use different metres");
                        var test = new Vector3(23,0,18);
                        Check((frame.Ground(frame.Screen(test))-test).magnitude < .02f, "street pick projection");
                        Check(ReferenceEquals(layer.Plan,plan), "lost published plan");
                        Check(Mathf.Abs(frame.PixelsPerMetre-resolution) < .02, "zoom clamp");
                        Report($"models={layer.HousesDrawn}, adjacent={layer.AdjacentSites}, batches={layer.Batches}, opacity={demo.InStreets}");
                        if (resolution < 2.5f)
                            Check(layer.ResidentCount == 0 && layer.RouteSearches == 0, "street agents active at map zoom");
                        if (resolution >= 4)
                        {
                            await Wait(()=>layer.ResidentCount>0,"pedestrian routes");
                            Report($"A* searches={layer.RouteSearches} routes={layer.RoutedPaths} residents={layer.ResidentCount}, visible={layer.WalkersDrawn}, night={layer.Town.IsNight}");
                            Check(layer.RoutedPaths>0 && layer.ResidentCount<=240,"uncapped census");
                            var walker = layer.Residents.FirstOrDefault(r=>r.Drawn && r.Motion==TownStreetMotion.Walk);
                            if (resolution<5)
                            {
                                Check(walker!=null,"no pedestrians near the square");
                                var start=walker.Feet;
                                var t=layer.WalkClock;
                                for(int j=0;j<12;j++) layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,.05f);
                                float walked = Vector3.Distance(start,walker.Feet);
                                Check(walked>.05f && walked < 2.5f,"unphysical walk " + walked);
                                var stop=walker.Feet;
                                layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,0);
                                Check(Vector3.Distance(stop,walker.Feet)<.0001f,"route advanced during pause");
                                Report($"walked={walked:F3}m dt={layer.WalkClock-t:F3}s paused=stable");
                                var selected = layer.Residents.FirstOrDefault(r=>r.Drawn && layer.PersonAt(
                                    layer.Frame.Screen((r.Head+r.Feet)*.5f),out var match) && r==match);
                                Check(selected!=null && demo.Pick(layer.Frame.Screen((selected.Head+selected.Feet)*.5f)),
                                    "street resident not pickable");
                                Check(demo.Inspected==selected.Person && demo.TryReadPerson(out var card) &&
                                    !string.IsNullOrEmpty(card.Name) && !string.IsNullOrEmpty(card.Family),"missing street profile");
                                var window = root.Q<VisualElement>("townPersonWindow");
                                await Frames(12);
                                Report($"profile {selected.Person.Id} record={selected.Person.IsRecorded} selection={demo.Inspected.Id} active={demo.Inspected.IsValid} site={layer.Site?.Key} visible={window?.resolvedStyle.display} residents={layer.ResidentCount} name={selected.Name}");
                                Shot("people");
                                Check(window!=null && window.resolvedStyle.display!=DisplayStyle.None &&
                                    window.Q<Label>("townPersonHealth").text.Contains("/ 100"),"person window did not open");
                                Report("resident card "+window.Q<Label>("townPersonName").text+" shown");
                                demo.ClosePerson();
                            }
                        }
                        Shot("street-"+Mathf.RoundToInt(resolution*10));
                    }
                    var house = plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Kind==CityBuildingKind.House)
                        .OrderBy(b=>b.Centre.Length).FirstOrDefault();
                    if (house != null)
                    {
                        var point = new Vector2((float)house.Centre.X,(float)house.Centre.Y);
                        nav.BeginTownView(site.Offset(point * CityViewTerrain.TownMetresPerCityMetre),ppt * 13,app.CalendarDay);
                        await Frames(12);
                        var city = demo.Streets;
                        var ground = nav.SurfaceMaterial;
                        float old = ground.GetFloat("_FlatDayNight"), clouds = ground.GetFloat("_FlatCloudShadows");
                        Report($"live day/night={old} clouds={clouds} sun={ground.GetVector("_FlatSun")}");
                        Shot("courtyard-live");
                        ground.SetFloat("_FlatDayNight",0);
                        ground.SetFloat("_FlatCloudShadows",0);
                        city.SkipShadows=true;
                        city.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,0);
                        var a=Shot("courtyard-unshaded",true);
                        city.SkipShadows=false;
                        city.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,0);
                        var b=Shot("courtyard",true);
                        int cast = 0;
                        for (int p=0;p<a.Length;p++) if (a[p].g-b[p].g > 12) cast++;
                        Report("Solar shadow affected pixels=" + cast);
                        Check(cast > 750,"missing cast shadows");
                        ground.SetFloat("_FlatDayNight",old);
                        ground.SetFloat("_FlatCloudShadows",clouds);
                        await CheckHome(house,ppt);
                    }
                    if (plan.City.Walls.Any(r=>!r.Demolished && r.Gates.Count>0))
                    {
                        var layer = demo.Streets;
                        var ring = layer.Rings.First(r=>r.Portals.Count>0);
                        var gate = ring.Portals.OrderBy(g=>g.Outside.Y).First();
                        var p = new Vector2((float)gate.Centre.X,(float)gate.Centre.Y);
                        nav.BeginTownView(site.Offset(p*CityViewTerrain.TownMetresPerCityMetre),ppt*15,app.CalendarDay);
                        await Frames(18);
                        Report($"gate camera {p} walls={layer.CurtainsDrawn} gates={layer.PortalsDrawn} visible={layer.Visible}");
                        Check(layer.CurtainsDrawn>0 && layer.PortalsDrawn>0,"no gate at the surveyed threshold");
                        Shot("gate");
                        var town=layer.Town;
                        int prevStage=town.NightStageOverride;
                        town.NightStageOverride=0;
                        Vector3 up=layer.Frame.Radial;
                        float tilt=Mathf.PI*2/app.World.Width;
                        void Step(float dt) => layer.Tick(nav,demo.CityMaps,site,tilt,dt,town,0);
                        var mat=nav.SurfaceMaterial;
                        Vector4 sun=mat.GetVector("_FlatSun");
                        town.SampleNightWatch(app.CalendarDay,up);
                        Step(1);
                        var centre=layer.Frame.Screen(new Vector3(p.x,7,p.y));
                        Check(layer.GateAt(centre,out var face) && face==gate.Face,"cannot pick the visible gate");
                        Check(layer.Opening(face)==1 && demo.Pick(centre),"day gate interaction");
                        Step(.32f);
                        float mid=layer.Opening(face);
                        Check(mid>.41f && mid<.59f && (layer.BlockMask&(1<<face))!=0, "door closed discontinuously");
                        Step(.34f);
                        Check(layer.Opening(face)==0 && layer.ToggleGate(face),"gate close and reverse");
                        Step(.19f);
                        Check((layer.BlockMask&(1<<face))!=0, "walker walked through moving leaves");
                        Step(.6f);
                        Check((layer.BlockMask&(1<<face))==0,"walker cannot enter open gate");
                        town.SampleNightWatch(app.CalendarDay,-up);
                        mat.SetVector("_FlatSun",-up);
                        Step(1);
                        Report($"curfew side={face}, mid={mid:F2}, closed={layer.BlockMask}, watch={layer.WatchDrawn}, torches={layer.LitTorches}");
                        Check(layer.Opening(face)==0 && layer.LitTorches>0 && layer.WatchDrawn>0,"curfew or watch absent");
                        Shot("night-guard");
                        town.SampleNightWatch(app.CalendarDay,up);
                        mat.SetVector("_FlatSun",sun);
                        Step(1);
                        Check(layer.Opening(face)==1,"not reopened at dawn");
                        town.NightStageOverride=prevStage;
                        await CheckStreetScale(layer,ppt,gate);
                        await CheckWalls(layer,ppt);

                    }
                    nav.BeginTownView(site.Location, 70, app.CalendarDay);
                    await Frames(12);
                    Check(!demo.InStreets && demo.Streets.HousesDrawn==0,"still rendering residents offscreen");
                    Check(demo.Streets.ResidentCount==0 && demo.Streets.RouteSearches==0,"resident graph retained offscreen");
                    Shot("return");
                }
                if (Mode == "Green" || Mode == "All") await CheckGreen();
                Check(true,"render");
                Report("PASS");
                code = 0;
            }
            catch (Exception e) { Report("FAIL " + e); }
            finally
            {
                CityMapLayer.PreviewEra = -1;
                CityMapLayer.PreviewSiege = null;
                Application.logMessageReceived -= OnLog;
                SessionState.EraseString(Key + "out");
                SessionState.EraseString(Key + "mode");
                EditorApplication.Exit(code);
            }
        }
    }
}
#endif
