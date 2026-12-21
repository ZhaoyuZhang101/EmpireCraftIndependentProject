// Copy this file to Assets/ORBIS/Runtime/FlatWorld/CityView in a disposable project.
// -batchmode -force-d3d11 -executeMethod Orbis.Flat.LivingCityPlayProbe.Run -cityMode Baseline -cityReport <dir>
#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using EC = EmpireCraft.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal string CheckPlotFootprint(int index)
        {
            var plot=plots[index];
            if(plot?.Located!=true || plot.Side<2)throw new InvalidOperationException("no actual harvest terrace");
            var graph=plan.City.Graph;
            var access=Roads.StreetMaps.Access(site.Key);
            var forward=(plot.Route.Resource-plot.Route.Stance).normalized;
            var right=new Vector2(forward.y,-forward.x);
            int n=0;
            for(int y=0;y<=16;y++)
            for(int x=0;x<=16;x++)
            {
                var point=plot.Middle+forward*((y-8)*.0975f*plot.Side)+right*((x-8)*.12581f*plot.Side);
                var p=OnLot(point);
                if(graph.InPaving(p,.02) || access.Parcels.Blocked(p,p,.02) || SealedByWall(p,p) ||
                    trees!=null && trees.CourtyardOnRoad(site.Offset(point),.02f*site.Scale) ||
                    !Town.IsUrbanDrySegment(plot.Middle,point))
                    throw new InvalidOperationException($"terrace on path, wall, building or wet ground {point}");
                n++;
            }
            return $"HARVEST terrace={plot.Side}x{plot.Side} checked={n} centre={plot.Middle}";
        }
    }

    internal sealed partial class CityStreetAccess
    {
        // Diagnostic snapshot of the exact immutable frontage used by the regional survey.
        internal void RegionalSnapshot(StreamWriter file)
        {
            string XY(CityPoint p)=>$"{p.X:R},{p.Y:R}";
            file.WriteLine($"ACCESS era={Era} roadEra={RoadEra} measured={MeasuredGates} pioneer={Pioneer} reach={Reach:R} gates={gates.Count} structures={Structures}");
            foreach(var g in gates)file.WriteLine($"GATE {XY(g.Point)} {XY(g.Out)} {g.Kind}");
            foreach(var g in Ends)file.WriteLine($"END {XY(g.Point)} {XY(g.Out)} {g.Kind}");
            foreach(var r in roads)file.WriteLine($"EDGE {XY(r.A)} {XY(r.B)} {r.Kind} {r.TipA} {r.TipB}");
            void Dump(string kind,CityParcelIndex index)
            {
                index?.VisitFootprints(fp=>file.WriteLine(kind+" "+string.Join(" ",fp.Select(XY))));
            }
            Dump("PARCEL",Parcels);
            Dump("WALL",Curtains);
            Dump("FIELD",Crops);
        }
    }

    public sealed partial class TownMapRoad
    {
        internal void RegionalRows(StreamWriter file,TownSite origin)
        {
            string Local(PlanetLocation p)
            {
                var v=origin.LocalMetres(p);
                return $"{v.x:R},{v.y:R}";
            }
            for(int i=0;i<rows.Length;i++)
            {
                var r=rows[i];
                file.WriteLine($"ROW {i} {Local(r.Center)} {Local(r.LeftEdge)} {Local(r.RightEdge)} {r.HalfTiles:R} {r.Distance:R}");
            }
        }
    }

    internal sealed partial class CityMapLayer
    {
        // A private layer gives the probe a deterministic publication order.
        internal void ValidationMarketSheet(TownSite town,CityStreetAccess access)
        {
            entries.Add(town.Key,new Entry{Site=town,Access=access});
            StreetRevision++;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal Link ValidationMarketLane(TownSite a,TownSite b,int[] route)
        {
            var tiles=(int[])route.Clone();
            var job=EC.RoadConstructionProject.Create(1,map,a.Key,b.Key,a.Name,b.Name,a.Realm,a.Family,tiles);
            var initial=new TownMapRoad(root,map,GateRoad(a,b,tiles),angle,null,tiles,
                RegionalHalfWidth(a,b,false),.63f*a.Scale/angle,.63f*b.Scale/angle);
            initial.SetBuildProgress(job.Progress);
            var link=new Link{A=a,B=b,Road=initial,Construction=job,CrewId=job.ProjectId};
            links.Add(link);
            return link;
        }

        internal bool ValidationPublishLane(Link link)
        {
            var prior=link.Road;
            JoinPublishedStreets();
            return link.Road!=prior && link.Road.IsPrinted && link.Road.DryMarket(corridor) &&
                link.AccessA==StreetMaps.Access(link.A.Key) && link.AccessB==StreetMaps.Access(link.B.Key) &&
                link.RejectedA==null && link.RejectedB==null;
        }
    }

    [InitializeOnLoad]
    public static partial class LivingCityPlayProbe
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
                if(name!=null)File.WriteAllBytes(Path.Combine(Folder, name + ".png"), pixels.EncodeToPNG());
                if(name!=null)Report($"{name} {w}x{h} ppt={nav.PixelsPerTile:F1} ppm={CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width):F3} era={demo.CityMaps?.ShownEra(site.Key)}");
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
            for(int variant=0;variant<3;variant++)
            {
                var a=FlatGrassModels.Build(false,variant);
                var b=FlatGrassModels.Build(true,variant);
                var lite=FlatGrassModels.Build(false,variant,true);
                int flowers=a.colors32.Count(v=>v.a>100 && v.a<170);
                Report($"GRASS {variant} meadow={a.vertexCount}, marsh={b.vertexCount}, distant={lite.vertexCount} flower vertices={flowers}");
                Check(a.vertexCount>lite.vertexCount && a.vertexCount<=165 && b.vertexCount<=150 && lite.vertexCount<=36,
                    "grass geometry budget");
                if(variant==2)Check(flowers>0,"meadow missing seasonal wildflowers");
                UnityEngine.Object.Destroy(a);UnityEngine.Object.Destroy(b);UnityEngine.Object.Destroy(lite);
            }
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
                    if(target>=1500)
                    {
                        try
                        {
                            trees.GrassClockForValidation=1.23f;
                            trees.HideGrassGeometryForValidation=true; trees.Tick(true);
                            var bare=Shot(key+"-hidden",true);
                            trees.HideGrassGeometryForValidation=false; trees.Tick(true);
                            var start=Shot(key+"-still",true);
                            trees.GrassClockForValidation=1.88f;
                            var moved=Shot(key+"-breeze",true);
                            int visible=0,active=0;
                            for(int pixel=0;pixel<start.Length;pixel++)
                            {
                                if(Math.Abs(bare[pixel].g-start[pixel].g)<6)continue;
                                visible++;
                                if(Math.Abs(moved[pixel].g-start[pixel].g)>=2)active++;
                            }
                            Report($"Wind {key} moved={active} grass pixels={visible}");
                            Check(visible>100 && active>8,"no visible response to atmospheric wind");
                        }
                        finally { trees.GrassClockForValidation=null; trees.HideGrassGeometryForValidation=false; }
                    }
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
            var originSite=layer.Site;
            var anchorGeo=originSite.Offset(new Vector2(anchor.x,anchor.z)*CityViewTerrain.TownMetresPerCityMetre);
            int previous=originSite.Key;
            float drift=0;
            int count=0;
            while(count<24 && layer.Frame.PixelsPerMetre<68.5f)
            {
                demo.BeforeWheel(cursor,-3);
                nav.Wheel(-3,cursor,app.CalendarDay);
                await Frames(5);
                // A neighbouring town may own the next view. Its local origin is
                // different, so compare the same *geographic* point under the cursor.
                if(previous!=layer.Site.Key) Report($"wheel step {count} origin {previous} -> {layer.Site.Key}");
                previous=layer.Site.Key;
                var coordinate=layer.Site.LocalMetres(anchorGeo)/CityViewTerrain.TownMetresPerCityMetre;
                drift=Mathf.Max(drift,(layer.Frame.Screen(new Vector3(coordinate.x,0,coordinate.y))-cursor).magnitude);
                count++;
            }
            await Frames(42);
            float actor=(layer.Frame.Screen(anchor+Vector3.up*1.68f)-layer.Frame.Screen(anchor)).magnitude;
            Report($"wheel {count} steps, cursor slip {drift:F3}px, adult {actor:F2}px, street {layer.Frame.PixelsPerMetre:F2}px/m");
            double metre=site.District==null?EmpireCraft.Core.SettlementGround.MetreInTiles:EmpireCraft.Core.DistrictFootprint.TilesPerMetre;
            Check(actor>=80 && actor<=84 && Math.Abs(ppt*69-69/metre)<1,"camera cannot reach original worker scale");
            Check(CityViewTerrain.TownMetresPerCityMetre==1,"original workers must not be scaled to the map plan");
            Check(drift<=3.5f,"street slips away under wheel");
            Vector3 at = doorway + new Vector3((float)gate.Outside.X,0,(float)gate.Outside.Y)*5;
            nav.BeginTownView(site.Offset(new Vector2(at.x,at.z)*CityViewTerrain.TownMetresPerCityMetre),ppt*52,app.CalendarDay);
            await Frames(22);
            Shot("scale-door");
            Report($"Gate scale positions={layer.HanSubmitted} real wardrobe={layer.HanWardrobe} site={layer.Site?.Key}");
            Check(layer.HanWardrobe,"gate view lost the Han wardrobe");
            // The two gates can share a camera footprint. A gate outside a
            // resident's route need not have a passer-by during this exact tick.
            // Verify a real visible adult at the same zoom, without spawning one.
            await CentreOn(site.Location,ppt*6);
            await Wait(()=>layer.Site?.Key==site.Key && layer.Residents.Any(r=>r.Drawn && r.Age>=18 && !r.AtCourt && r.AtWork==null),
                "daytime pedestrian after the gate handoff",18);
            var person=layer.Residents.Where(r=>r.Drawn && r.Age>=18 && !r.AtCourt && r.AtWork==null)
                .OrderBy(r=>r.Position.sqrMagnitude).First();
            await CentreOn(site.Offset(person.Position*CityViewTerrain.TownMetresPerCityMetre),ppt*52);
            await Frames(20);
            Check(layer.Site?.Key==site.Key && person.Drawn && layer.Frame.PixelsPerMetre>=51.9f,"street adult absent at close range");
            Shot("scale-resident");
            Report($"Han RT positions={layer.HanSubmitted} real wardrobe={layer.HanWardrobe}");
            Check(layer.HanWardrobe && layer.HanSubmitted>0,"original Han RT wardrobe missing");
        }

        static async Task CheckWalls(LivingCitySurface layer, float ppt)
        {
            CheckPalaceModel();
            Report($"After wheel: primary={layer.Site?.Key} expected={site.Key}, walls={layer.Rings?.Count}");
            await CentreOn(site.Location,ppt*6);
            await Wait(()=>layer.Site==site && layer.Rings!=null,"return to walled town");
            var ring=layer.Rings.First(r=>r.Rank==0);
            var seats=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Kind==CityBuildingKind.Palace).ToList();
            Check(seats.Count==(layer.Plan.City.Site.IsCapital?1:0),"royal district missing or duplicated");
            if (seats.Count>0)
            {
                var seat=seats[0];
                await CentreOn(site.Offset(new Vector2((float)seat.Centre.X,(float)seat.Centre.Y)),ppt*23);
                await Frames(12);
                Shot("royal-court");
                Check(layer.Site==site,"palace selects neighbouring town");
                layer.ToggleRoom(seat);
                await Frames(12);
                Shot("royal-hall");
                Report($"Court room scale={layer.RoomScale} attending={layer.CourtAttendance} annex={layer.HasCourtYard}");
                Check(layer.RoomScale.x<=1.151f && layer.RoomScale.z<=1.151f &&
                    (seat.Width<22 || seat.Depth<22 || layer.HasCourtYard),"royal furniture scaled to the palace parcel");
                Check(layer.Residents.Where(r=>r.AtCourt && r.Drawn).All(r=>r.Record!=null && site.City.World.Lives.IsPresent(r.Record,site.City)),"phantom visitor");
                foreach(var guest in layer.Residents.Where(r=>r.AtCourt && r.Drawn))
                {
                    var pointer=layer.Frame.Screen((guest.Head+guest.Feet)*.5f);
                    Check(layer.PersonAt(pointer,out var seen) && seen.Record==guest.Record,"attendee photo and selection disagree");
                }
                Report($"Palace {seat.Width:F1}x{seat.Depth:F1} occupant={layer.RoomResident?.Record?.Id} ruler={site.City?.Realm?.Ruler?.Id}");
                var ruler=site.City?.Realm?.Ruler;
                if(ruler!=null && ruler.Alive && ruler.City==site.City)
                {
                    Check(layer.RoomResident?.Record==ruler && layer.RoomResident.Drawn,"capital ruler not inside palace");
                    Check(layer.GearPieces>=2,"ruler has no identity regalia");
                    var mark=layer.RoomResident.Feet;
                    await CentreOn(site.Offset(new Vector2(mark.x,mark.z)),ppt*68f);
                    await Frames(14);
                    Shot("kings-audience");
                    if(!layer.Town.IsNight && layer.CourtAttendance>0)
                    {
                        var audiencePose=layer.RoomResident.Pose;
                        for(int i=0;i<12;i++)layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.1f,layer.Town,.1f);
                        Check(layer.RoomResident.Pose!=audiencePose,"court audience stuck in one pose");
                    }
                    float y=layer.CrownPosition.y-layer.RoomResident.Feet.y;
                    Report($"regalia={layer.GearPieces} crown base {y:F4}m above the floor");
                    Check(layer.GearPieces>=2 && y>1.48f && y<1.79f,"poor royal accessory fit");
                }
                layer.CloseRoom();
            }
            var t=layer.Plan.City.Site.Terrain;
            var c=layer.Plan.City;
            Report($"Shore core={c.Core?.Count} palace={c.Palace?.Count} form={c.Site.Form} center={t.IsWater(0,0)}/{t.IsSteep(0,0)} scale={c.Site.FoundingScale} wall wet={ring.Spans.Count(s=>t.IsWater(s.Centre.X,s.Centre.Y))} steep={ring.Spans.Count(s=>t.IsSteep(s.Centre.X,s.Centre.Y))}");
            Check(ring.Spans.All(s=>!t.IsWater(s.Centre.X,s.Centre.Y) && !t.IsSteep(s.Centre.X,s.Centre.Y)), "curtain crosses shoreline or adjoining settlement");
            for(int r=5;r<=200;r*=2)
            {
                var samples=Enumerable.Range(0,64).Select(k=>CityPoint.FromAngle(k*Math.PI/32,r));
                Report($"Radius {r} wet={samples.Count(q=>t.IsWater(q.X,q.Y))}/64 steep={samples.Count(q=>t.IsSteep(q.X,q.Y))}/64");
            }
            var options=Enumerable.Range(0,20).Select(k=>ring.HitSpan(k)).Where(layer.CanPractice)
                .OrderByDescending(s=>s.Length-Math.Abs(s.Outside.Y+1)*3).ToList();
            Report($"Segments with dry approaches: {options.Count} of 20; curtain={ring.Spans.Count} dry={ring.Spans.Count(layer.CanPractice)}");
            Check(options.Count>0,"no dry wall view remains");
            var part=options[0];
            var at=new Vector2((float)part.Centre.X,(float)part.Centre.Y);
            nav.BeginTownView(site.Offset(at),ppt*31,app.CalendarDay);
            await Frames(14);
            var town=layer.Town;
            var real=demo.CityMaps.SiegeOf(site.Key);
            long original=real?.Signature??0;
            using var detachment=new PracticeDetachment(site);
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
            layer.SetInteriorMode(1);
            Check(layer.OpenRoom==null && !layer.RoomAt(spot,out _),"intact roof allowed interior input");
            var before=Shot("house",true);
            layer.SetInteriorMode(2);
            if(layer.OpenRoom!=house)Check(demo.Pick(spot),"click on a house was ignored");
            await Wait(()=>layer.InteriorReveal>=.999f,"interior transition",4);
            await Frames(4);
            Check(layer.OpenRoom==house && layer.RoomScale.x>0 && layer.RoomScale.y==1, "room left its lot");
            var open=Shot("interior",true);
            int changed=0;
            for(int i=0;i<before.Length;i++) if(Math.Abs(before[i].r-open[i].r)>32)changed++;
            Check(changed>17000,"roof still covers the room");
            Report($"interior {house.Kind}, size={house.Width:F1}x{house.Depth:F1}, scale={layer.RoomScale} affected={changed}, indoors={layer.Indoors}, foreground cutaways={layer.ForegroundRoofs}");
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

        // Compare feet against the triangles actually uploaded by the street baker.
        // Actor lane ratios are not evidence: a lane can belong to a narrower road.
        static async Task CheckFootfalls(LivingCitySurface layer,float angle,string id)
        {
            await Wait(()=>layer.WalkersDrawn>0 && layer.ResidentCount>0,"modern pedestrians in "+id,35);
            var pavement=layer.ValidationWalkSurface();
            var v=pavement.vertices;var t=pavement.triangles;
            var u=pavement.uv;var paint=pavement.uv2;
            var strips=new System.Collections.Generic.List<Vector4>();
            pavement.GetUVs(2,strips);
            // Same discriminator as CityStreetPaving.cginc. Negative W stores
            // a screen-space thickness vector for 3D bridge members.
            bool Zebra(Vector4 m)=>m.w>=.5f && (m.y>=.01f || m.z>=.01f);
            int bands=strips.Count(Zebra);
            Report($"MARKINGS {id}: {bands} vertices on streets with crossings");
            Check(layer.Plan.Era==5 ? bands>0 : bands==0,"zebra crossings must belong to modern streets");
            var squares=new System.Collections.Generic.Dictionary<(int,int),System.Collections.Generic.List<int>>();
            int Bin(float s)=>Mathf.FloorToInt(s/8);
            for(int n=0;n<t.Length;n+=3)
            {
                var a=v[t[n]];var b=v[t[n+1]];var c=v[t[n+2]];
                bool sidewalk=Math.Abs(a.y-.101f)+Math.Abs(b.y-.101f)+Math.Abs(c.y-.101f)<.00001f;
                bool marked=strips.Count>0 && Zebra(strips[t[n]]);
                if(!sidewalk&&!marked) continue;
                var lo=Vector3.Min(Vector3.Min(a,b),c);var hi=Vector3.Max(Vector3.Max(a,b),c);
                for(int j=Bin(lo.z-.01f);j<=Bin(hi.z+.01f);j++)
                for(int i=Bin(lo.x-.01f);i<=Bin(hi.x+.01f);i++)
                {
                    if(!squares.TryGetValue((i,j),out var list))squares.Add((i,j),list=new());
                    list.Add(n);
                }
            }
            UnityEngine.Object.Destroy(pavement);
            bool Right(Vector3 a,Vector3 b,Vector3 p) =>
                Vector3.Cross(b-a,p-a).y>=-.003f*(b-a).magnitude;
            int SurfaceAt(Vector3 p)
            {
                if(!squares.TryGetValue((Bin(p.x),Bin(p.z)),out var list))return 0;
                foreach(int n in list)
                {
                    int k=t[n],j=t[n+1],l=t[n+2];
                    var a=v[k];var b=v[j];var c=v[l];
                    if(!Right(a,b,p)||!Right(b,c,p)||!Right(c,a,p)) continue;
                    if(Math.Abs(a.y-.101f)+Math.Abs(b.y-.101f)+Math.Abs(c.y-.101f)<.00001f)return 1;
                    float area=Vector3.Cross(b-a,c-a).y;
                    if(Math.Abs(area)<.000001f) continue;
                    var uv=u[k]+(u[j]-u[k])*(Vector3.Cross(p-a,c-a).y/area)+(u[l]-u[k])*(Vector3.Cross(b-a,p-a).y/area);
                    var m=strips[k];
                    if(m.y>0 && Math.Abs(paint[k].y+uv.x-m.y)<1.42 ||
                       m.z>0 && Math.Abs(paint[k].y-uv.x-m.z)<1.42)
                        return paint[k].x==0 ? 3 : 2; // the 4.5 cm kerb bevel inside the same stripe
                }
                return 0;
            }
            int total=0,bad=0,still=0,walk=0,crossed=0,kerb=0,stoppedInRoad=0;
            float biggest=0;
            var old=new Vector3[256];
            var seen=new bool[256];
            Vector3 example=default, crossCentre=default;
            for(int frame=0;frame<180;frame++)
            {
                layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,.15f);
                for(int i=0;i<layer.Residents.Count;i++)
                {
                    var r=layer.Residents[i];
                    if(seen[i] && r.Drawn)biggest=Mathf.Max(biggest,(old[i]-r.Feet).magnitude);
                    old[i]=r.Feet;seen[i]=r.Drawn;
                    if (!r.Drawn) continue;
                    if(r.Motion==TownStreetMotion.Walk)walk++;else still++;
                    int surface=SurfaceAt(r.Feet);
                    if(surface==0){bad++;example=r.Feet;}
                    if(surface==2 || surface==3)
                    {
                        if(surface==2){crossed++;if(crossCentre==default)crossCentre=r.Feet;}else kerb++;
                        if(r.Motion!=TownStreetMotion.Walk)stoppedInRoad++;
                    }
                    total++;
                }
            }
            Report($"SIDEWALK {id}: {total-bad}/{total}, moving={walk} stopped={still} zebra={crossed} stepOff={kerb} waitingOnRoad={stoppedInRoad} invalid={bad} example={example}, maxStep={biggest:F3}m / .15s, A* routes={layer.RoutedPaths}");
            Check(total>300 && walk>0 && still>0 && bad==0 && biggest<.55f,"feet outside pavement and marked crossings or jumped");
            Check(stoppedInRoad==0 && (layer.Plan.Era<5 || crossed>0),"pedestrians do not use the crossings or stopped on asphalt");
            if (crossed>0)
            {
                await CentreOn(site.Offset(new Vector2(crossCentre.x,crossCentre.z)),angle/site.Scale*38);
                await Frames(15);
                Shot(id+"-crossing");
            }
        }

        static void CheckTreeDepth(LivingCitySurface layer, float angle, string id)
        {
            int budget=0;
            for(int s=0;s<8;s++)
            for(int variant=0;variant<3;variant++)
            {
                var near=FlatTreeModels.Build((TreeSpecies)s,variant,true,false,true);
                var far=FlatTreeModels.Build((TreeSpecies)s,variant,false,false,true);
                int count=near.Triangles.Length/3;
                budget=Math.Max(count,budget);
                Check(count>far.Triangles.Length/3 && count<2600 && near.RootRadius<.15f,"species budget "+s+" "+count);
                Check(near.Vertices.All(v=>v.sqrMagnitude<2 && v.y>-.11f) && near.Normals.All(n=>n.sqrMagnitude>.98f),"tree geometry "+s);
                if((TreeSpecies)s!=TreeSpecies.Palm)continue;
                int fronds=near.Parts.Count(v=>v.x>.5f && v.x<1.5f)/3;
                int tips=near.Parts.Select((v,i)=>v.x>.5f && v.x<1.5f?near.Anchors[i]:Vector3.zero).Distinct().Count();
                Report($"PALM LOD {variant} triangles={count} leaf faces={fronds} joint anchors={tips}");
                Check(fronds>=390 && tips>=36,"single hub and detached triangular palm fronds");
            }
            Report($"24 close and 24 middle tree meshes, maximum {budget} triangles");
            var trees=(FlatTreePresenter)typeof(FlatWorldApp).GetField("trees",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(app);
            var frame=layer.Frame;
            var graph=layer.Plan.City.Graph;
            float height=8.9f;
            var direction=frame.Forward;
            var lean=new CityPoint(direction.x,direction.z).Normalized;
            var buildings=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            foreach(var road in graph.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail)
                .OrderByDescending(e=>CityPoint.Distance(graph.PA(e),graph.PB(e))))
            {
                var a=graph.PA(road);var b=graph.PB(road);
                var axis=(b-a).Normalized;
                var across=axis.Perp;
                if(Math.Abs(CityPoint.Dot(across,lean))<.31) continue;
                if(CityPoint.Dot(across,lean)>0)across=across*-1;
                double half=graph.RoadHalfWidth(road.Class)+.18;
                if(half<2.2 || CityPoint.Distance(a,b)<9)continue;
                for(int sample=1;sample<10;sample++)
                {
                    var mid=CityPoint.Lerp(a,b,sample*.1);
                    var root=mid+across*(half+1.35);
                    var q=CityGeometry.Quad(root,axis,.68,.68);
                    if(CityLayout.OnRoad(graph,q)||CityLayout.OnWall(layer.Plan.City,q)||
                       buildings.Any(h=>CityGeometry.ConvexOverlap(h.Footprint,q))) continue;
                    // Exclude roots on the actual regional approach and the next
                    // town's paid streets as well as this graph's roadbeds.
                    var atRoot=site.Offset(new Vector2((float)root.X,(float)root.Y));
                    if (nav.StreetCover?.Covers(atRoot,.5*site.Scale/angle)==true ||
                        !layer.CanRoot(atRoot,layer.TreeRoot(atRoot),.5f,height) ||
                        layer.Plan.City.Site.Terrain.IsWater(root.X,root.Y) || layer.Plan.City.Site.Terrain.IsSteep(root.X,root.Y)) continue;
                    var centre=frame.Screen(new Vector3((float)mid.X,0,(float)mid.Y));
                    if(centre.x<120 || centre.x>cam.pixelWidth-120 || centre.y<120 || centre.y>cam.pixelHeight-120)continue;
                    void At(CityPoint p)
                    {
                        var location=site.Offset(new Vector2((float)p.X,(float)p.Y));
                        object specimen = new FlatTreeInstance();
                        void Set(string name, object value) => typeof(FlatTreeInstance).GetProperty(name).SetValue(specimen,value);
                        Set("Tile",site.Tile); Set("Slot",987); Set("Species",TreeSpecies.Palm);
                        Set("Longitude",location.Longitude); Set("Latitude",location.Latitude); Set("Variation",.4f);
                        Set("HeightInTiles",height/60); Set("RadiusInTiles",height*.42f/60);
                        trees.ProbeTree=(FlatTreeInstance)specimen;
                        layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,0);
                    }
                    try
                    {
                        layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,0);
                        var normal=Shot(id+"-reference",true);
                        At(root);
                        var with=Shot(id+"-canopy",true);
                        int over=0,hit=0,changed=0;
                        for(int y=(int)centre.y-116;y<centre.y+116;y++)
                        for(int x=(int)centre.x-116;x<centre.x+116;x++)
                        {
                            var pixel=new Vector2(x+.5f,y+.5f);
                            int i=y*cam.pixelWidth+x;
                            var s=with[i];
                            if(s.g<=s.r+7||s.g<=s.b+7||Math.Abs(s.g-normal[i].g)+Math.Abs(s.r-normal[i].r)<12)continue;
                            changed++;
                            var p=frame.Ground(pixel,.056f);
                            if(CityGeometry.SegmentDistance(new CityPoint(p.x,p.z),a,b,out _)>=half-.4)continue;
                            over++;
                            if(hit<5 && trees.TryPick(pixel,out var tree) && tree.Slot==987)hit++;
                        }
                        Report($"TREE {id} root={root} road={mid} green={changed} over-road={over} pick={hit}");
                        Check(over>=45 && hit>0,"pavement cut the crown or tree picked in another projection");
                        float trunk=trees.TrunkRadiusForProbe(site.Tile,987);
                        Report($"Palm {height:F1}m trunk radius {trunk:F3}m");
                        Check(trunk>.08f && trunk<.40f,"street palm has a map-scale trunk");
                        At(mid);
                        Shot(id+"-lane");
                        Check(!trees.ProjectsModel(site.Tile,987),"tree rooted in traffic");
                        var plumb=frame.Screen(frame.Centre+Vector3.up*height)-frame.Screen(frame.Centre);
                        Report($"Tree vertical projected Δx={plumb.x:F3}px, Δy={plumb.y:F3}px");
                        Check(Math.Abs(plumb.x)<.05f,"city camera roll makes upright trees look tilted");
                        return;
                    }
                    finally
                    {
                        trees.ProbeTree=null;
                        layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,0);
                    }
                }
            }
            Check(false,"no visible street for tree probe");
        }

        static float RegionalZoom(float reference) => site.District==null ? reference :
            (float)(reference * EmpireCraft.Core.SettlementGround.MetreInTiles/EmpireCraft.Core.DistrictFootprint.TilesPerMetre);

        static async Task CentreOn(PlanetLocation centre, float ppt)
        {
            // Ignore an in-flight startup focus or wheel event when measuring another zoom level.
            for(int n=0;n<8;n++)
            {
                nav.BeginTownView(centre,ppt,app.CalendarDay);
                await Frames(12);
                if(Mathf.Abs(nav.PixelsPerTile-ppt)<.25f)return;
            }
            Check(false,$"Camera zoom {nav.PixelsPerTile} did not settle at {ppt}");
        }

        // Independent test on final, rounded road ribbons. Includes routes unrelated to
        // a town as well as incoming lanes, and observes the projected edges at their widest LOD.
        static int RoadContacts(TownMapRoad road,TownSite s,CityViewResult plan,string label)
        {
            CityPoint Local(PlanetLocation p)
            {
                var v=s.LocalMetres(p);
                return new CityPoint(v.x,v.y);
            }
            int hits=0;
            var seen=new HashSet<CityBuilding>();
            var buildings=plan.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            var q=new CityPoint[4];
            for(int i=1;i<road.SurveyRows;i++)
            {
                var a=road.StripAt(i-1); var b=road.StripAt(i);
                q[0]=Local(a.left); q[1]=Local(a.right); q[2]=Local(b.right); q[3]=Local(b.left);
                var at=(q[0]+q[2])*.5;
                double r=(q[0]-q[2]).Length*.5+8;
                foreach(var building in buildings)
                {
                    if (Math.Abs(building.Centre.X-at.X)>building.Width+building.Depth+r ||
                        Math.Abs(building.Centre.Y-at.Y)>building.Width+building.Depth+r || seen.Contains(building)) continue;
                    if(!CityGeometry.ConvexOverlap(building.Footprint,q))continue;
                    seen.Add(building);
                    if(hits++<3)Report($"CLASH {label} city {s.Key} road {i}, {building.Kind} centre={building.Centre.X:F1},{building.Centre.Y:F1} at={at.X:F1},{at.Y:F1}");
                }
            }
            return hits;
        }

        static void RegionalCamera()
        {
            typeof(FlatWorldApp).GetProperty("StreetViewEnabled",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(app,false);
            app.SetFieldSaveTestPause(true);
            // A batch GameView can receive real desktop wheel events. Only
            // isolate the fixed-camera measurements, not the interactive game.
            var hud=app.GetComponentInChildren<UIDocument>();
            hud?.rootVisualElement.RegisterCallback<WheelEvent>(e=>e.StopImmediatePropagation(),TrickleDown.TrickleDown);
        }

        // Measure the two surfaces alone: a full-camera Always comparison also
        // includes foreground walkers, carts and the next temporal cloud sample.
        // Normal screenshots still use cam.Render with all foreground enabled.
        static Color32[] DepthPair(MeshRenderer ground, MeshRenderer[] pictures, int compare)
        {
            int w=cam.pixelWidth,h=cam.pixelHeight;
            var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var old=RenderTexture.active;
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false,false);
            try
            {
                using var cmd=new CommandBuffer { name="Local surface + published city ink" };
                cmd.SetRenderTarget(rt);
                cmd.ClearRenderTarget(true,true,Color.black);
                cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix,cam.projectionMatrix);
                cmd.DrawRenderer(ground,ground.sharedMaterial,0,ground.sharedMaterial.passCount-1);
                // Keep the actual relief depth but remove time-dependent water colour.
                cmd.ClearRenderTarget(false,true,Color.black);
                if(compare>0)
                    foreach(var r in pictures)
                    {
                        r.sharedMaterial.SetInt("_MapDepthTest",compare);
                        cmd.DrawRenderer(r,r.sharedMaterial,0,0);
                    }
                Graphics.ExecuteCommandBuffer(cmd);
                RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply(false);
                return pixels.GetPixels32();
            }
            finally
            {
                foreach(var r in pictures) r.sharedMaterial.SetInt("_MapDepthTest",4);
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(pixels);
            }
        }

        static async Task CheckDrape()
        {
            RegionalCamera();
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            int peak=0, visible=0, total=0, extraPeak=0, extraVisible=0, extraTotal=0;
            foreach(var (target,era,windowCheck) in DrapeSites(catalogue))
            {
                site=target;
                int id=target.Key;
                CityMapLayer.PreviewEra=era;
                await CentreOn(site.Location,145);
                await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)!=null && demo.CityMaps.ShownEra(site.Key)==era,
                    "regional drape at "+site.Name,60);
                foreach(var (ppt,reference,extra) in DrapeZooms(target))
                {
                    string tag=extra?$"drape-paper-only-{id}-e{era}-ref{reference}":$"drape-{id}-e{era}-p{ppt}";
                    bool sameScale=extra || nav.PaperLimitForValidation==0 &&
                        site.Scale*app.World.Width>=.99f*Mathf.PI*2*(float)EmpireCraft.Core.SettlementGround.MetreInTiles;
                    await CentreOn(site.Location,ppt);
                    await Frames(12);
                    if(reference>=600 && sameScale)
                    {
                        for(int k=0;k<360 && (demo.CityMaps.WindowTown!=id || demo.CityMaps.WindowHalf*CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width)>1550);k++)
                            await Frames(1);
                        Report($"window for {id} at {ppt}: {demo.CityMaps.WindowTown} half={demo.CityMaps.WindowHalf:F1} m");
                        if(windowCheck && reference==610) Check(demo.CityMaps.WindowTown==id,"no high resolution city window");
                    }
                    Shot(tag);
                    var ground=(MeshRenderer)typeof(FlatScrollNavigator).GetField("terrain",
                        System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(nav);
                    var sheets=Resources.FindObjectsOfTypeAll<MeshRenderer>()
                        .Where(r=>r.enabled && r.gameObject.activeInHierarchy && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name=="ORBIS/FlatWorld/CityMap").ToArray();
                    Check(sheets.Length>0 && ground && ground.enabled,$"missing projected map or terrain ({sheets.Length} sheets, ground={ground?.enabled})");
                    Check(sheets.All(r=>r.sharedMaterial.GetInt("_MapDepthTest")==4),"wrong depth comparison");
                    var a=DepthPair(ground,sheets,4);
                    var b=DepthPair(ground,sheets,8);
                    var blank=DepthPair(ground,sheets,0);
                    bool Different(Color32 x,Color32 y) => Math.Abs((int)x.r-y.r)+Math.Abs((int)x.g-y.g)+Math.Abs((int)x.b-y.b)>12;
                    int changed=0, ink=0;
                    for(int k=0;k<a.Length;k++)
                    {
                        if (Different(a[k],b[k]))changed++;
                        if (Different(a[k],blank[k]))ink++;
                    }
                    if(extra)
                    {
                        extraTotal++; if(ink>500)extraVisible++;
                        extraPeak=Math.Max(extraPeak,changed);
                        Report($"PAPER-ONLY {id} E{era} editor limit={nav.PaperLimitForValidation:F2} reference={reference} lost={changed}/{a.Length} visible={ink}");
                        continue;
                    }
                    total++; if(ink>500)visible++;
                    peak=Math.Max(peak,changed);
                    Report($"DEPTH {id} {era} at {ppt} lost={changed}/{a.Length} visible={ink}");
                }
            }
            Report($"Drape views with visible artwork {visible}/{total}, peak={peak}");
            Check(total==28 && visible==total,"missing or completely obscured city plan");
            Check(peak==0,$"ground clipped city texture peak={peak}");
            Report($"Extra paper-only depth controls (Editor zoom override) {extraVisible}/{extraTotal}, peak={extraPeak}");
            Check(extraVisible==extraTotal && extraPeak==0 && nav.PaperLimitForValidation==0,
                "missing paper-only depth sample, clipped ink or validation zoom left active");
        }

        static void RegionalDiagnostic(int era,TownRoadNetwork.Link link,TownSite observed,CityViewResult plan,int hit)
        {
            var a=link.A;var b=link.B;var road=link.Road;
            var maps=demo.CityMaps;
            var publishedA=maps.Access(a.Key);var publishedB=maps.Access(b.Key);
            var left=publishedA??link.AccessA;var right=publishedB??link.AccessB;
            var tiles=link.Construction?.Tiles??link.Plan?.tiles.ToArray()??Array.Empty<int>();
            string State(CityStreetAccess c)=>c==null?"none":$"E{c.Era}/m{c.MeasuredGates}/p{c.Pioneer}/n{c.Structures}";
            string Local(TownSite t,PlanetLocation point)
            {
                var v=t.LocalMetres(point);
                return $"{v.x:R},{v.y:R}";
            }
            string Side(TownSite t,CityStreetAccess access,CityStreetAccess old,CityStreetAccess rejected)
                =>$"#{t.Key} live={State(access)} installed={State(old)} rejected={State(rejected)} district={t.District!=null}";
            Report($"REG-LINK E{era} {a.Key}->{b.Key} seen={observed.Key} hits={hit} rows={road.SurveyRows} " +
                $"start={Local(a,road.At(0))} end={Local(b,road.At(1))} widthScale={a.Scale:R}/{b.Scale:R} " +
                $"progress={road.BuiltProgress:R} open={link.Open} building={link.Building} version={link.StreetRevision}/{maps.StreetRevision} " +
                $"cutA={road.CrossesParcels(a,left)} cutB={road.CrossesParcels(b,right)} {Side(a,publishedA,link.AccessA,link.RejectedA)} " +
                $"{Side(b,publishedB,link.AccessB,link.RejectedB)} tiles={string.Join(",",tiles)}");
            if(hit==0)return;
            using var file=new StreamWriter(Path.Combine(Folder,$"regional-E{era}-{a.Key}-to-{b.Key}-seen{observed.Key}.txt"));
            file.WriteLine($"ROUTE {a.Key} {b.Key} {observed.Key} {era} {hit} {string.Join(",",tiles)}");
            file.WriteLine($"LAYOUT {plan.City.Graph.Edges.Count(e=>e.Alive)} {plan.Layout.Lots.Count} {plan.Layout.Lots.Sum(l=>l.Buildings.Count)}");
            if(plan.City.Site.FoundingSizes is CitySizes sizes)
                file.WriteLine($"MODELS #{observed.Key} "+string.Join(",",Enumerable.Range(0,sizes.Width.Length).Select(i=>$"{sizes.Width[i]:R}/{sizes.Depth[i]:R}")));
            foreach(var l in plan.Layout.Lots)
                foreach(var h in l.Buildings)
                    file.WriteLine($"BUILDING {h.Kind} {h.Centre.X:R},{h.Centre.Y:R} "+string.Join(" ",h.Footprint.Select(p=>$"{p.X:R},{p.Y:R}")));
            road.RegionalRows(file,observed);
            void Capture(TownSite town,CityStreetAccess access)
            {
                file.WriteLine($"SITE {town.Key} {town.Tile} {town.Scale:R} {town.Location.Longitude:R} {town.Location.Latitude:R} {town.ArchitectureFamily}");
                access?.RegionalSnapshot(file);
            }
            Capture(a,left);Capture(b,right);
            var nearby=new List<(TownSite site,CityStreetAccess access)>();
            maps.Surroundings(road.At(.5f),road.TotalLength*.5+Mathf.PI*2/app.World.Width,nearby);
            foreach(var other in nearby)
                if(other.site.Key!=a.Key && other.site.Key!=b.Key)Capture(other.site,other.access);
        }

        // -cityMode MarketLane. Check the entire rounded ribbon, including
        // the unbuilt portion, independently of the route finder's clearance.
        static (int roofs,int fields,int walls) MarketContacts(TownMapRoad road,TownSite town,CityStreetAccess access)
        {
            CityPoint Point(PlanetLocation p){var v=town.LocalMetres(p);return new CityPoint(v.x,v.y);}
            var strip=new List<CityPoint[]>();
            for(int i=1;i<road.SurveyRows;i++)
            {
                var p=road.StripAt(i-1);var q=road.StripAt(i);
                strip.Add(new[]{Point(p.left),Point(p.right),Point(q.right),Point(q.left)});
            }
            int Hits(CityParcelIndex index)
            {
                int hits=0;
                index?.VisitFootprints(poly=>{if(strip.Any(q=>CityGeometry.ConvexOverlap(poly,q)))hits++;});
                return hits;
            }
            return (Hits(access.Parcels),Hits(access.Crops),Hits(access.Curtains));
        }

        static void CheckMarketLane()
        {
            app.SetFieldSaveTestPause(true);
            var sites=demo.ChartSites;
            var towns=new[]{17,-58,-41,-18}.Select(key=>sites.Single(s=>s.Key==key)).ToArray();
            var seat=towns[0];var village=towns[1];
            Check(app.World.Width==512 && seat.Tile==59793 && village.Tile==61849 &&
                seat.City==village.City && !seat.Village && village.Village,"wrong market lane world");
            var sheets=new Dictionary<TownSite,CityStreetAccess>();
            foreach(var town in towns)
            {
                // Rebuild the two E2 sheets and the two E0 neighbours from
                // this world, without changing PreviewEra or moving the camera.
                int era=town==seat || town==village ? 2 : 0;
                var local=demo.DevelopmentAt(town.Key);
                int live=CityViewBuilder.StreetEra(town,local);
                var ground=CityViewBuilder.MakeSite(town,local,sites,null,era);
                var steps=ground.UnwalledVillage ? new List<(int,int)>{(era,town.Population)} :
                    CityViewBuilder.Plan(CityViewBuilder.History(town,live,record:false),live,era);
                var sizes=CityViewStage.MeasureModels(town.ArchitectureFamily??town.Family);
                var plan=CityViewBuilder.Grow(ground,town.Name,steps,sizes);
                if(plan.Error!=null)throw plan.Error;
                var access=new CityStreetAccess(plan.City,plan.Layout,CityMapRaster.Extent(plan.City,plan.Layout));
                sheets.Add(town,access);
                Report($"MARKET-SHEET #{town.Key} E{access.Era} measured={access.MeasuredGates} "+
                    $"structures={access.Structures} streets={plan.City.Graph.Edges.Count(e=>e.Alive)}");
                Check(access.Era==era && access.HasStreets && (town==seat ? access.StoneGates && access.Curtains!=null :
                    access.OpenVillage && access.Crops!=null) && (town!=village || access.Structures==14),
                    "missing market gate, village frontage or fields at "+town.Key);
            }

            bool Run(TownSite a,TownSite b,int[] route,bool villageFirst)
            {
                using var maps=new CityMapLayer(null);
                using var roads=new TownRoadNetwork(null,app.World,null,null,seat.City.World){StreetMaps=maps};
                var link=roads.ValidationMarketLane(a,b,route);
                var job=link.Construction;
                int crew=link.CrewId,workers=job.WorkerCount,stamped=job.StampedTilesCount;
                var tiles=job.Tiles;
                bool Inspect()
                {
                    bool installed=roads.ValidationPublishLane(link);
                    var road=link.Road;
                    bool ledger=job==link.Construction && crew==link.CrewId && crew==job.ProjectId &&
                        workers==job.WorkerCount && stamped==job.StampedTilesCount && job.Tiles==tiles &&
                        route.SequenceEqual(tiles) && job.Progress==.05f && road.BuiltProgress==job.Progress &&
                        link.Building && !link.Open;
                    bool Joined(TownSite town,PlanetLocation end,TownMapRoad.Leg[] drive)
                    {
                        var access=maps.Access(town.Key);
                        if(access==null)return town==seat && villageFirst;
                        return drive?.Length>0 && TownRoadNetwork.Separation(drive[0].A,end)<town.Scale*.03 &&
                            (town.Village ? access.VillageMouth(town,end,out _,out _) : access.StoneMouth(town,end,out _,out _));
                    }
                    bool left=Joined(a,road.At(0),link.DriveA),right=Joined(b,road.At(1),link.DriveB);
                    int roofs=0,fields=0,walls=0;
                    foreach(var town in towns)
                    {
                        if(maps.Access(town.Key) is not CityStreetAccess access)continue;
                        var hit=MarketContacts(road,town,access);
                        roofs+=hit.roofs;fields+=hit.fields;walls+=hit.walls;
                    }
                    Report($"MARKET-LANE {a.Key}->{b.Key} tile4={tiles[4]} seat={maps.Access(seat.Key)!=null} "+
                        $"installed={installed} ends={left}/{right} rows={road.SurveyRows} roofs={roofs} fields={fields} "+
                        $"walls={walls} ledger={ledger} workers={workers} progress={road.BuiltProgress:R}");
                    return installed && ledger && left && right && road.SurveyRows>=2 && roofs+fields+walls==0;
                }
                foreach(var town in towns)if(town!=seat)maps.ValidationMarketSheet(town,sheets[town]);
                bool passed=!villageFirst || Inspect();
                maps.ValidationMarketSheet(seat,sheets[seat]);
                return Inspect() && passed;
            }
            // Both discovery orders occurred on the same map. Reversing the
            // funded list tests orientation separately from the other A* path.
            var route=new[]{59793,59794,60306,60307,60308,60309,60821,60822,60823,60824,61336,61337,61849};
            var other=new[]{61849,61848,61336,61335,61334,60822,60821,60309,60308,60307,60306,59794,59793};
            bool ok=true;
            foreach(bool villageFirst in new[]{false,true})
            {
                ok&=Run(seat,village,route,villageFirst);
                ok&=Run(village,seat,route.Reverse().ToArray(),villageFirst);
                ok&=Run(village,seat,other,villageFirst);
            }
            Check(ok,"market lane missed a gate, crossed protected ground or changed paid construction");
        }

        static async Task SurveyRegionalRoads()
        {
            var catalogue = new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            float angle = Mathf.PI*2/app.World.Width;
            var towns = catalogue.Sites.Where(s=>s.Scale>0).OrderBy(s=>s.Key).ToArray();
            var seats = towns.Where(s=>!s.Village).ToArray();
            RegionalCamera();
            int routes=0, misses=0, views=0, crossings=0, shots=0;
            // Work is paused during this tour. A changed frontage may
            // replace the mesh, never the survey, crew or paid progress.
            // A projected link can legitimately leave the cache and later
            // be rediscovered, so compare only the same live link.
            int checkedProjects=0, refitted=0;
            var projects=new Dictionary<TownRoadNetwork.Link,(EC.RoadConstructionProject Job,
                int[] Tiles,int Crew,int Workers,int Stamped,float Progress,TownMapRoad Road)>();
            void CheckProjects()
            {
                foreach(var link in demo.Roads.Links)
                {
                    var job=link.Construction;
                    if(projects.TryGetValue(link,out var before))
                    {
                        Check(job==before.Job && link.CrewId==before.Crew && job.WorkerCount==before.Workers &&
                            job.StampedTilesCount==before.Stamped && job.Progress==before.Progress &&
                            Mathf.Abs(link.Road.BuiltProgress-job.Progress)<=.0005f && job.Tiles.SequenceEqual(before.Tiles),
                            $"road work changed while surveying {link.A.Key}->{link.B.Key}");
                        checkedProjects++;
                        if(link.Road==before.Road)continue;
                        refitted++;
                    }
                    if(job!=null)
                        projects[link]=(job,(int[])job.Tiles.Clone(),link.CrewId,job.WorkerCount,job.StampedTilesCount,
                            job.Progress,link.Road);
                }
            }
            bool rural=Mode=="RuralSurvey";
            var targets=rural ? towns.Where(t=>t.Village).ToArray() : seats;
            Report($"survey: {seats.Length} capitals and seats, {towns.Length} inhabited sites, checking {targets.Length} {(rural?"villages":"seats")}");
            int connected=0;
            foreach(int era in new[]{rural?0:-1,2,5})
            {
                CityMapLayer.PreviewEra=era;
                foreach(var s in targets)
                {
                    float zoom=Mathf.Min(77,angle*.92f/s.Scale);
                    nav.BeginTownView(s.Location,zoom,app.CalendarDay);
                    await Frames(8);
                    int rank=Math.Max(CityViewBuilder.StreetEra(s,demo.DevelopmentAt(s.Key)),era);
                    await Wait(()=>demo.CityMaps?.StreetPlan(s.Key)!=null && demo.CityMaps.ShownEra(s.Key)==rank,
                        $"regional survey #{s.Key} E{rank}",45);
                    await Frames(12);
                    Check(demo.CityMaps?.StreetPlan(s.Key)!=null && demo.CityMaps.ShownEra(s.Key)==rank,
                        $"survey lost the published map #{s.Key} E{rank}");
                    CheckProjects();
                    int local=0, tests=0;
                    if(demo.Roads.Links.Any(l=>(l.A.Key==s.Key || l.B.Key==s.Key) && l.Road.SurveyRows>=2))connected++;
                    foreach(var seen in towns)
                    {
                        var plan=demo.CityMaps.StreetPlan(seen.Key);
                        if (plan==null || seen.LocalMetres(s.Location).magnitude>840) continue;
                        double radius=CityMapRaster.Extent(plan.City)*seen.Scale*1.5+angle*2;
                        foreach(var link in demo.Roads.Links)
                        {
                            var road=link.Road;
                            if (road.SurveyRows<2 || TownRoadNetwork.Separation(road.At(.5f),seen.Location)>radius+road.TotalLength*.5)continue;
                            tests++;
                            int hit=RoadContacts(road,seen,plan,$"era {era} {link.A.Key}->{link.B.Key}");
                            if(hit>0 || link.Construction!=null && link.A.Village!=link.B.Village && seen.Village==rural)
                                RegionalDiagnostic(era,link,seen,plan,hit);
                            local+=hit;
                            if (hit>0 && seen.Key!=link.A.Key && seen.Key!=link.B.Key) crossings+=hit;
                        }
                    }
                    views++; routes+=tests; misses+=local;
                    if (local>0 && shots++<16 || s.Key is 0 or 10 or 15 or 16 or -39 or -56) Shot($"road-{s.Key}-e{era}");
                    Report($"view {s.Key} {s.Name}, era={era}, tested={tests}, roof overlaps={local}, totals={misses}/{routes} third-party={crossings}");
                }
            }
            Report($"regional roads: views={views} strips={routes} overlaps={misses} third-party={crossings} linked={connected}");
            Report($"regional work: checks={checkedProjects} replaced meshes={refitted} retained full tile order, crew and progress");
            Check(views==3*targets.Length && routes>=20 && connected>0 && misses==0 && checkedProjects>0 && refitted>0,
                "Regional survey overlaps or inadequate samples");
        }

        static async Task CheckBridges()
        {
            RegionalCamera();
            var toggle=typeof(FlatWorldApp).GetProperty("StreetViewEnabled",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            CityMapLayer.PreviewEra=5;
            int bridges=0,sea=0,views=0,close=0,walking=0,submerged=0;
            var samples=new List<(TownSite town,CityBridge bridge)>();
            int channelTown=-1;
            foreach(var candidate in catalogue.Sites.Where(t=>!t.Village && t.Scale>0)
                .OrderByDescending(t=>t.RiverScore).ThenByDescending(t=>t.Population).ThenBy(t=>t.Key))
            {
                if(views>=15 && sea>0 && channelTown>=0 && samples.Select(x=>x.town.Key).Distinct().Count()>=4)break;
                site=candidate;
                int id=site.Key;
                await CentreOn(site.Location,80);
                await Wait(()=>demo.CityMaps?.StreetPlan(id)!=null && demo.CityMaps.ShownEra(id)==5,"modern bridge in "+site.Name,45);
                var plan=demo.CityMaps.StreetPlan(id);
                var spans=plan.Layout.Bridges.Where(b=>!b.Flyover).ToList();
                var terrain=(plan.City.Site.Terrain as ICityRoadSurvey)?.StreetGround??plan.City.Site.Terrain;
                int marine=0;
                // Follow the surveyed span even when a new province seed
                // puts a different town at the former benchmark location.
                bool channel=false;
                if(channelTown<0)
                foreach(var section in spans.Where(d=>!d.Marine && d.WaterLength>6 &&
                    (d.WaterLength<90 || site.District!=null))
                    .OrderBy(d=>d.WaterLength>=90).ThenBy(d=>(d.Start+d.End).Length))
                {
                    int surveyed=0,water=0,coarse=0,mean=0,staged=0;
                    var centre=(section.Start+section.End)*.5;
                    if(centre.Length>=demo.CityMaps.StreetRadius(id))continue;
                    // Retain the 106 one-metre samples on narrow rivers.
                    // A wider district crossing needs both banks in the
                    // transect, including at least eight metres of dry margin.
                    int radius=section.WaterLength<90?52:(int)Math.Ceiling(section.WaterLength*.5)+8;
                    for(int j=-radius;j<=radius+1;j++)
                    {
                        var at=centre+section.Axis*j;
                        var l=site.Offset(new Vector2((float)at.X,(float)at.Y));
                        var map=app.World;
                        double gx=PlanetCoordinateSystem.MapU(l)*map.Width,gy=PlanetCoordinateSystem.MapV(l)*map.Height;
                        // Ground plans retain their mean-stage banks so a
                        // changing season never relocates the same road.
                        // Measure the stage shift on the same map curve.
                        bool plot=terrain.IsWater(at.X,at.Y);
                        if(plot)surveyed++;
                        float x=(float)gx,y=(float)gy;
                        var curves=map.Facts.RiverCurves;
                        bool live=FlatWaterGeometry.Coverage(map,x,y,out _)>.08;
                        if(live)water++;
                        bool average=live,now=plot;
                        if(curves!=null && curves.SegmentCount>0)
                        {
                            float fixedBank=curves.SampleMap(x,y).Distance;
                            float currentBank=curves.SampleMapAtDay(x,y,map.Day).Distance;
                            float shore=FlatSurfaceSampling.SampleShore(map,x,y);
                            // Reconstruct mean-stage water with the same 8%
                            // coverage cutoff as the rendered survey.
                            float signed=Math.Max(shore,-fixedBank);
                            average=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.025f,.025f,signed))>.08f;
                            // Independently evaluate the visible water mask at
                            // today's stage. Apply only the seasonal change to
                            // the surveyed result, never substitute the map.
                            float today=Math.Max(shore,-currentBank);
                            bool wetToday=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.025f,.025f,today))>.08f;
                            if(average!=wetToday)now=wetToday;
                        }
                        if(average)mean++;
                        if(now)staged++;
                        if(FlatGeographicSurface.WaterAt(map,new FlatSeaPoint(l.Longitude*180/Math.PI,l.Latitude*180/Math.PI))==WaterKind.River)coarse++;
                    }
                    Report($"Channel cross-section #{id} edge={section.Edge} survey={surveyed} mean={mean} " +
                        $"staged={staged} surface={water} coarse grid={coarse} deck={section.Length:F2}m samples={2*radius+2}");
                    if(section.WaterLength>=90)
                        Check(Math.Abs(surveyed-section.WaterLength)<=3 && 2*radius+2-surveyed>=12,
                            "district transect missed an abutment or a bank");
                    Check(mean>5 && water>5 && Math.Abs(surveyed-mean)<=3 && Math.Abs(staged-water)<=3,
                        "mouth bridge differs from the surveyed banks or seasonal surface");
                    channel=true;channelTown=id;break;
                }
                foreach(var bridge in spans)
                {
                    Check(!terrain.IsWater(bridge.Start.X,bridge.Start.Y) && !terrain.IsWater(bridge.End.X,bridge.End.Y),
                        "unsupported crossing "+id);
                    var p=(bridge.Start+bridge.End)*.5;
                    Check(terrain.IsWater(p.X,p.Y),"island in the span "+id);
                    if (bridge.Marine)marine++;
                    if(p.Length<demo.CityMaps.StreetRadius(id))samples.Add((site,bridge));
                }
                Report($"BRIDGES {id} {site.Name} spans={spans.Count} marine={marine} graph={plan.City.Graph.Edges.Count(e=>e.Alive && e.Bridge)}");
                bridges+=spans.Count;sea+=marine;views++;
                if(channel || marine>0 || spans.Count>0 && views<6)
                {
                    for(int frame=0;frame<360 && !demo.CityMaps.HasNear(id);frame++)await Frames(1);
                    await Frames(16);
                    await CentreOn(site.Location,80);
                    Shot("banks-"+id);
                }
                if(channel)
                {
                    await CentreOn(site.Location,610);
                    for(int k=0;k<480 && demo.CityMaps.WindowTown!=id;k++) await Frames(1);
                    await CentreOn(site.Location,610);
                    Shot("river-mouth");
                }
            }
            var picks=samples.OrderByDescending(x=>x.bridge.Marine).ThenByDescending(x=>x.bridge.Length)
                .GroupBy(x=>x.town.Key).Select(g=>g.First()).Take(4).ToList();
            var focus=samples.Where(x=>x.town.Key==channelTown && !x.bridge.Marine).OrderBy(x=>(x.bridge.Start+x.bridge.End).Length).FirstOrDefault();
            Check(channelTown>=0 && focus.town!=null,"no measured river-mouth cross section");
            if(!picks.Any(x=>x.town==focus.town && x.bridge.Edge==focus.bridge.Edge))picks.Insert(0,focus);
            int serial=0;
            foreach(var (s,b) in picks)
            {
                site=s;serial++;
                toggle.SetValue(app,false);
                float ppt=Mathf.PI*2/app.World.Width/s.Scale;
                var mid=(b.Start+b.End)*.5;
                var at=s.Offset(new Vector2((float)mid.X,(float)mid.Y));
                float ppm=Mathf.Clamp(800f/(float)(b.Length+35),4,13);
                // A tour through the entire catalogue can evict the first city.
                // Enter through its centre before panning out to a remote bank.
                await CentreOn(s.Location,80);
                await Wait(()=>demo.CityMaps.StreetPlan(s.Key)!=null && demo.CityMaps.ShownEra(s.Key)==5,"bridge regional "+s.Name,60);
                var sheet=demo.CityMaps.StreetPlan(s.Key);
                Check(sheet.Layout.Bridges.Any(d=>!d.Flyover && (d.Start-b.Start).Length<.02 && (d.End-b.End).Length<.02),
                    "bridge moved after reloading "+s.Key);
                Report($"FOCUS {serial} {s.Key} {s.Name} {b.Kind} wet={b.WaterLength:F1}m deck={b.Length:F1}m bays={b.Bays} midpoint={mid.X:F1},{mid.Y:F1} radius={demo.CityMaps.StreetRadius(s.Key):F1}");
                float requested=ppm*ppt;
                await CentreOn(at,Mathf.Min(1800,requested));
                for (int k=0;k<240 && demo.CityMaps.WindowTown!=s.Key;k++)await Frames(1);
                Check(demo.CityMaps.StreetPlan(s.Key)!=null,"bridge left the ordinary map "+s.Key);
                if(requested>1800)
                {
                    Shot($"bridge-{serial}-regional");
                    // A disabled street layer normally stops at 2000 px/tile.
                    // Only the extra paper comparison uses the street's scale.
                    try
                    {
                        nav.PaperLimitForValidation=requested;
                        await CentreOn(at,requested);
                        await Frames(24);
                        Shot($"bridge-{serial}-map");
                    }
                    finally {nav.PaperLimitForValidation=0;}
                }
                else Shot($"bridge-{serial}-map");
                toggle.SetValue(app,true);
                await CentreOn(at,Mathf.Min(1800,requested));
                await CentreOn(at,requested);
                for(int k=0;k<400 && !(demo.InStreets && demo.Streets.Site.Key==s.Key && demo.Streets.Paved);k++)await Frames(1);
                if(!(demo.InStreets && demo.Streets.Site.Key==s.Key && demo.Streets.Paved))
                { Report($"No street focus for bridge {serial}"); continue; }
                await Frames(30);
                Report($"mesh {serial} street bridges={demo.Streets.DeckCount}");
                Check(demo.Streets.DeckCount>0,"street mesh missing bridge structures");
                Shot($"bridge-{serial}-near");
                int steps=0;
                for(int frame=0;frame<75;frame++)
                {
                    foreach (var person in demo.Streets.Residents)
                    {
                        if (!person.Drawn) continue;
                        var foot=person.Feet;
                        var p=new CityPoint(foot.x,foot.z);
                        double height=b.Height(p);
                        if (height<.12) continue;
                        steps++;
                        if (foot.y<height-.03 || foot.y>height+.23) submerged++;
                    }
                    if (steps>80) break;
                    await Frames(1);
                }
                Report($"bridge {serial}: tracked {steps} visible pedestrian footfalls on the raised deck");
                walking+=steps;
                close++;
            }
            Report($"Bridge test: towns={views} crossings={bridges} marine={sea} street views={close}");
            Report($"Footfalls: {walking}, outside the deck height range: {submerged}");
            Check(bridges>sea && close==picks.Count && close>=2 && nav.PaperLimitForValidation==0,"missing bridge sample");
            Check(walking>0 && submerged==0,"pedestrians do not follow the deck");
            // This campaign may have no admissible marine corridor. Preserve
            // the original harbour as a separate, generated regression case.
            if(sea==0 && site.District!=null)await CheckArchivedMarineCrossing();
            else Check(sea>0,"missing marine bridge sample");
        }

        static async Task CheckShoppingStreets()
        {
            app.SetFieldSaveTestPause(true);
            var cities=new TownSiteCatalog(site.City.World);
            cities.Refresh();
            float tile=Mathf.PI*2/app.World.Width;
            var kinds=new[]{CityBuildingKind.Market,CityBuildingKind.Workshop,CityBuildingKind.Granary,
                CityBuildingKind.Hall,CityBuildingKind.Watchtower};
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var lookup=typeof(LivingCitySurface).GetMethod("Model",flags);
            var fine=typeof(LivingCitySurface).GetField("finest",flags);
            int local=0,modern=0,bad=0,access=0,maxTris=0;
            foreach(var (id,era) in new[]{(68,5),(5,2),(72,5),(12,3)})
            {
                site=cities.Sites.First(s=>s.Key==id);
                CityMapLayer.PreviewEra=era;
                double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=midday-Math.Floor(midday);
                await CentreOn(site.Location,tile/site.Scale*9);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==id && demo.Streets.Plan.Era==era &&
                    demo.Streets.ResidentCount>0,"artisan district",60);
                await Frames(36);
                var layer=demo.Streets;
                var plots=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>kinds.Contains(b.Kind))
                    .OrderBy(b=>b.Centre.Length).ToList();
                if(plots.Count>0)
                {
                    var at=(plots.FirstOrDefault(b=>b.Kind==CityBuildingKind.Market)??plots[0]).Centre;
                    await CentreOn(site.Offset(new Vector2((float)at.X,(float)at.Y)),tile/site.Scale*33f);
                    await Frames(30);
                    Shot($"shops-{id}-e{era}");
                }
                int diff=0;
                foreach(var kind in kinds)
                for(int i=0;i<4;i++)
                {
                    var sample=new CityBuilding {Kind=kind,Width=11,Depth=8,Storeys=1};
                    Mesh Get(bool close)
                    {
                        fine.SetValue(layer,close);
                        return (Mesh)lookup.Invoke(layer,new object[]{sample,i});
                    }
                    var far=Get(false);
                    var near=Get(true);
                    access++;
                    if(near!=far && near.vertexCount>far.vertexCount) diff++;
                    if(near.name.Contains("local"))local++;
                    if(near.name.StartsWith("Modern"))modern++;
                    if(near!=Get(true) || !far || near.bounds.size.y<1 || near.vertices.Any(p=>!float.IsFinite(p.x+p.y+p.z)))bad++;
                    maxTris=Math.Max(maxTris,(int)near.GetIndexCount(0)/3);
                }
                Report($"SHOPS site={id} era={era} plots={plots.Count} extra detail={diff}/20");
                Check(diff==20,"detailed meshes were not used at street scale");
                fine.SetValue(layer,true);
                if (era==5)
                {
                    var depot=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                        .Where(b=>b.Kind==CityBuildingKind.Warehouse).OrderBy(b=>b.Centre.Length).FirstOrDefault();
                    if(depot!=null)
                    {
                        await CentreOn(site.Offset(new Vector2((float)depot.Centre.X,(float)depot.Centre.Y)),tile/site.Scale*19);
                        await Frames(28);
                        Shot($"dock-{id}");
                    }
                    foreach(int size in new[]{8,14,28,51})
                    {
                        var test=new CityBuilding {Kind=CityBuildingKind.Warehouse, Width=size, Depth=14,Storeys=1};
                        fine.SetValue(layer,false);
                        var remote=(Mesh)lookup.Invoke(layer,new object[]{test,2});
                        fine.SetValue(layer,true);
                        var dock=(Mesh)lookup.Invoke(layer,new object[]{test,2});
                        Report($"DEPOT {size}m far={remote.vertexCount} near={dock.vertexCount} bounds delta={(dock.bounds.size-remote.bounds.size).magnitude:F4}");
                        Check(dock.vertexCount>remote.vertexCount && (dock.bounds.size-remote.bounds.size).sqrMagnitude<.0001f &&
                            dock.GetIndexCount(0)<5600,"warehouse lacks a bounded loading area or changes footprint");
                    }
                }
            }
            Report($"TRADE models={access} near={local} modern={modern} invalid={bad} maxTriangles={maxTris}");
            Check(local==access && modern>=16 && bad==0 && maxTris<16000,"close lots still reuse the map mesh or wrong-era shop");
        }

        static void CheckPalaceModel()
        {
            var original=TownArchitecture.StreetMesh("Egypt",TownBuildingKind.Hall,0,false);
            var near=TownArchitecture.PalaceResidence("Egypt",false);
            var far=TownArchitecture.PalaceResidence("Egypt",true);
            var a=original.bounds;
            var b=near.bounds;
            int rear=near.vertices.Count(v=>v.z>1.59f && v.y>.4f && v.y<1.95f);
            int skylight=near.vertices.Count(v=>v.y>2.30f && v.z>0 && Mathf.Abs(v.x)<1.7f);
            Report($"PALACE old={original.triangles.Length/3} near={near.triangles.Length/3} far={far.triangles.Length/3} rear={rear} clerestory={skylight} bounds={b}");
            Check(near==TownArchitecture.PalaceResidence("Egypt",false) && near!=original && rear>40 && skylight>28,
                "palace needs shaded rear bays and an elevated clerestory");
            Check(Mathf.Abs(b.size.x-a.size.x)<.001f && Mathf.Abs(b.size.z-a.size.z)<.001f &&
                (b.size-far.bounds.size).sqrMagnitude<1e-6f && (b.center-far.bounds.center).sqrMagnitude<1e-6f,
                "royal stage or street footprint changed at the detail transition");
            Check(near.triangles.Length/3<2000 && far.triangles.Length<near.triangles.Length &&
                TownArchitecture.PalaceResidence("Huaxia",false)==TownArchitecture.StreetMesh("Huaxia",TownBuildingKind.Hall,0,false),
                "royal mesh exceeds budget or replaced another culture");
        }

        static async Task CheckRoofForms()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            float ppm=Mathf.PI*2/app.World.Width/site.Scale;
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            await CentreOn(site.Location,ppm*6.8f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.ResidentCount>0,"street art",50);
            await Frames(90);
            Shot("roofs");
            var layer=demo.Streets;
            var buildings=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(h=>h.Kind==CityBuildingKind.Rowhouse ||
                h.Kind==CityBuildingKind.House || h.Kind==CityBuildingKind.Villa).OrderBy(h=>h.Centre.Length).ToArray();
            Check(buildings.Length>12,"missing residential street");
            var where=buildings[0].Centre;
            await CentreOn(site.Offset(new Vector2((float)where.X,(float)where.Y)),ppm*25f);
            await Frames(28);
            Shot("market-street");
            int models=0,bad=0,worst=0;
            var shapes=new HashSet<int>();
            foreach(string region in new[]{"Egypt","Japan","Huaxia","Arab","Roma","Viking","Zulu","Slavonic","Youmu","France"})
            foreach(int era in new[]{1,2,3,4,5})
            foreach(var kind in new[]{CityBuildingKind.Rowhouse,CityBuildingKind.House,CityBuildingKind.Villa})
            for(int v=0;v<6;v++)
            foreach(bool detail in new[]{false,true})
            {
                var m=CityStreetHouses.Build(region,era,kind,v,detail);
                try
                {
                    var size=m.bounds.size;
                    int panes=m.uv.Count(uv=>uv.y<=-256);
                    Check(panes>0 && panes%4==0 && panes<m.vertexCount*.35f,"window mask must cover glass faces only");
                    if(size.sqrMagnitude<.1 || size.y<2 || size.y>27 || size.x>12 || size.z>12 ||
                        m.vertices.Any(p=>!float.IsFinite(p.x+p.y+p.z)))bad++;
                    worst=Mathf.Max(worst,(int)m.GetIndexCount(0)/3);
                    models++;
                    if(region=="Egypt" && era==5 && kind==CityBuildingKind.Rowhouse && detail)
                    {
                        float top=.29f+3*(3.1f+(v%3-1)*.07f);
                        int distinct=m.vertices.Count(p=>p.y>top+.74f);
                        shapes.Add(distinct);
                        Report($"Terrace {v} vertices above parapet={distinct} height={size.y:F1}");
                    }
                }
                finally {UnityEngine.Object.Destroy(m);}
            }
            Report($"HOUSING models={models} invalid={bad} worst={worst} triangles unique terrace counts={shapes.Count}");
            Check(bad==0 && models==1800 && shapes.Count>=4 && worst<4200,"repeated roof kits or invalid art");
        }

        static async Task CheckRail()
        {
            app.SetFieldSaveTestPause(true);
            var hud=app.GetComponentInChildren<UIDocument>();
            hud?.rootVisualElement.RegisterCallback<WheelEvent>(e=>e.StopImmediatePropagation(),TrickleDown.TrickleDown);
            int surveyed=0,trains=0,observed=0;
            foreach(var era in new[]{4,5})
            {
                CityMapLayer.PreviewEra=era;
                // Each era has its own timetable, including a smaller set
                // of steam stations. Inspect four running surface platforms
                // per era, with the busiest junctions visited first.
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"local rail timetable E"+era,120);
                RegionalPassengerService.Query(demo.Empire,out var book);
                int completed=0;
                foreach(var scheduled in book.Stations.OrderByDescending(s=>s.Degree).ThenBy(s=>s.CityId))
                {
                    int key=scheduled.CityId;
                    site=demo.FindSiteForCity(key);
                    Check(site!=null && site.Scale>0 && !site.Village,"station outside the campaign "+key);
                    bool directory=completed==0,zoom=completed<2;
                    // The main-line run takes over the local train for its
                    // dwell and final three minutes. Observe the shuttle in
                    // a daylight gap between those published calls.
                    double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    double day=app.CalendarDay+midday-Math.Floor(midday);
                    bool Busy()=>book.CallAt(key,day,out _) || book.CallAt(key,day+3d/1440,out _);
                    for(int n=0;n<12 && Busy();n++)day+=10d/1440;
                    Check(!Busy(),"no daylight shuttle interval at "+key);
                    app.World.Day+=day-app.CalendarDay;
                    float ppm=Mathf.PI*2/app.World.Width/site.Scale;
                    await CentreOn(site.Location,ppm*3.6f);
                    await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.Era==era,"rail map "+site.Name,60);
                    var city=demo.Streets.Plan.City;
                    if(!city.Station.HasValue || city.PassengerTerminal?.Covered==true)
                    {
                        Report($"No surface shuttle at #{key} in E{era}");
                        continue;
                    }
                    var track=city.Graph;
                    var stop=city.Station.Value;
                    var g=site.Offset(new Vector2((float)stop.X,(float)stop.Y));
                    Report($"STATION {key} {site.Name} E{era} {stop} edges="+string.Join(" ",track.Edges.Where(e=>e.Class==StreetClass.Rail && e.Alive).Select(e=>$"{track.PA(e)}->{track.PB(e)}")));
                    if(directory)
                    {
                        demo.OpenCityWindow(site,1);
                        await Frames(29);
                        var visit=hud.rootVisualElement.Q<Button>("townVisitStation");
                        Check(visit!=null && visit.enabledInHierarchy,"no station button on the city transport page");
                        visit.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(visit);
                        await Frames(4);
                        Press(visit);
                        await Frames(15);
                        Check(!demo.IsCityWindowOpen && (site.LocalMetres(nav.ChartCentre)-new Vector2((float)stop.X,(float)stop.Y)).sqrMagnitude<64,
                            "station click did not move the camera");
                        Report($"Rail directory pointer jump {site.LocalMetres(nav.ChartCentre)}");
                    }
                    await CentreOn(g,ppm*9);
                    for(int t=0;t<240 && !(demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Paved);t++)await Frames(1);
                    await Frames(48);
                    if(!demo.InStreets || demo.Streets.Site.Key!=key){Report($"station camera lost at {key}");continue;}
                    surveyed++;
                    var layer=demo.Streets;
                    Shot($"station-{key}-e{era}");
                    Report($"STATION frames={layer.Frame.Centre} away={layer.Frame.PixelsPerMetre:F2} roof={layer.HousesDrawn}");
                    var engine=layer.Railway;
                    if(engine==null || !engine.Active){Report($"No dry platform {key}");continue;}
                    trains++;
                    var pos=engine.Centre;
                    await Frames(6);
                    Check(engine.Centre==pos && engine.Doors && layer.CoachesDrawn==2,"train not paused at platform");
                    int clipped=0,dry=0,overlap=0,arrivals=0;
                    var booking=engine.Passengers;
                    bool vacant=false;
                    var rails=track.Edges.Where(e=>e.Class==StreetClass.Rail && e.Alive).ToArray();
                    var parcel=demo.CityMaps.Access(site.Key).Parcels;
                    var stopOnTrack=site.Offset(engine.Point(engine.Platform));
                    if(zoom)
                    {
                        await CentreOn(stopOnTrack,ppm*27);
                        await Frames(22);
                    }
                    for(int i=0;i<1820;i++)
                    {
                        var before=engine.Doors;
                        if(i<90)layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.12f,layer.Town,.12f);
                        else engine.Advance(.12f);
                        if(!before && engine.Doors)arrivals++;
                        if(i==27 && zoom)
                        {
                            await Frames(6);
                            float error=app.TerrainTrees.StreetStatureError(out int count);
                            Report($"Rapid zoom tree roots={count}, maximum height error={error:F5}m");
                            Check(error<.001f,"tree size changed while zooming to the station");
                            Shot($"train-{key}-e{era}");
                        }
                        if(i==65)vacant=booking!=engine.Passengers;
                        if(i==83 && directory)
                        {
                            await Frames(5);
                            Shot($"depart-{key}-e{era}");
                        }
                        foreach(float point in new[]{-11.2f,0,11.2f})
                        {
                            var q=engine.Point(engine.Centre+point);
                            var p=new CityPoint(q.x,q.y);
                            if(!rails.Any(e=>CityGeometry.SegmentDistance(p,track.PA(e),track.PB(e),out _)<=.2))clipped++;
                            if(city.Site.Terrain.IsWater(p.X,p.Y))dry++;
                            if(parcel.Blocked(p,p,1.36))overlap++;
                            observed++;
                        }
                    }
                    Report($"TRAIN {key} era={era} travel={engine.Metres:F2}m ends={engine.West:F1}..{engine.East:F1} platform={engine.Platform} hall={engine.Hall} link={engine.Approach:F2} doors={arrivals} exchanges={vacant} offtrack={clipped} in-water={dry} parcel={overlap}");
                    Check(vacant && arrivals>=1 && engine.Metres>120 && clipped+dry+overlap==0,"bad rail clearance or no return");
                    await CentreOn(site.Location,ppm*1.03f);
                    await Frames(20);
                    Check(!layer.ServingRail && layer.CoachesDrawn==0,"train not released on zoom out");
                    if(++completed==4)break;
                }
                Report($"SHUTTLE E{era} scheduled={book.Stations.Count} full trips={completed}");
                Check(completed==4,"missing four running surface platforms in E"+era);
            }
            Report($"RAIL surveyed={surveyed} running={trains} checked={observed}");
            Check(surveyed>=4 && trains>=4 && observed>=12000,"no visible train at both generations of stations");
        }

        static TownSite[] CensusStreets(int count)
        {
            // The same settled towns in every era. Exclude satellite farms
            // and new settlements without a complete street history.
            var sites=demo.Empire.Cities.Where(c=>c?.Alive==true && c.PioneerMotherRealmId<0)
                .Select(c=>demo.FindSiteForCity(c.Id)).Where(s=>s!=null && !s.Village && s.Scale>0)
                .OrderByDescending(s=>s.Population).ThenBy(s=>s.Key).Take(count).ToArray();
            Check(sites.Length==count,"insufficient established cities for the street census");
            Report("STREET CENSUS "+string.Join(" ",sites.Select(s=>$"#{s.Key}({s.Population})")));
            return sites;
        }

        static async Task SurveyServices()
        {
            app.SetFieldSaveTestPause(true);
            var sample=CensusStreets(10);
            int found=0,vehicles=0,pass=0,modern=0;
            var hud=app.GetComponentInChildren<UIDocument>();
            hud?.rootVisualElement.RegisterCallback<WheelEvent>(e=>e.StopImmediatePropagation(),TrickleDown.TrickleDown);
            foreach(var era in new[]{5,4})
            {
                CityMapLayer.PreviewEra=era;
                foreach(var district in sample)
                {
                    site=district;
                    int key=site.Key;
                    double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=midday-Math.Floor(midday);
                    float ppm=Mathf.PI*2/app.World.Width/site.Scale;
                    await CentreOn(site.Location,ppm*4.5f);
                    await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==era,"traffic in "+site.Name,65);
                    var layer=demo.Streets;
                    await Frames(77);
                    if(layer.Plan==null || layer.Site!=null && layer.Site.Key!=key)
                    {
                        await CentreOn(site.Location,ppm*4.5f);
                        await Wait(()=>demo.InStreets && layer.Site.Key==key && layer.Plan?.Era==era,"return to streets",45);
                        await Frames(60);
                    }
                    Check(layer.Plan!=null && layer.Site?.Key==key,"camera lost district "+key);
                    var plan=layer.Plan.City; var g=plan.Graph;
                    var tracks=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Rail);
                    Report($"CITY {key} pop={site.Population} era={era} {site.Name} {layer.ReportBuses()} station={plan.Station} rail={tracks.Count()} length={tracks.Sum(e=>(g.PA(e)-g.PB(e)).Length):F1}m");
                    if(plan.Station.HasValue)found++;
                    if(era==5 && layer.Riders.Count>0)
                    {
                        modern++;
                        if(modern<=2)Shot($"city-{key}-traffic");
                        var cars=layer.Riders.ToArray();
                        int outside=0,collide=0;
                        var lots=demo.CityMaps.Access(site.Key).Parcels;
                        for(int i=0;i<420;i++)
                        {
                            layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.13f,layer.Town,.13f);
                            for(int j=0;j<cars.Length;j++)
                            {
                                var agent=cars[j];
                                var pos=new CityPoint(agent.At.x,agent.At.y);
                                var dir=new CityPoint(agent.Dir.x,agent.Dir.y)*agent.Half;
                                if(!g.InPaving(pos,0) || lots.Blocked(pos-dir,pos+dir,.96))outside++;
                                for(int k=0;k<j;k++) if((agent.At-cars[k].At).sqrMagnitude<3.24f)collide++;
                            }
                            if((i%60)==0) await Frames(1);
                        }
                        int passed=cars.Count(c=>c.Odometer>22);
                        Report($"SERVICE {key} traffic={cars.Length} active={passed} least={cars.Min(c=>c.Odometer):F1} most={cars.Max(c=>c.Odometer):F1} stops={cars.Sum(c=>c.Changes)} off={outside} overlap={collide}");
                        Check(outside+collide==0,"street safety "+key);
                        vehicles+=cars.Length; pass+=passed;
                    }
                    if(era<5) Check(layer.Riders.Count==0,"motors in early era");
                }
            }
            Report($"SERVICES cities={modern} total={vehicles} active={pass} rail locations={found}");
            Check(found>0 && modern>=6 && vehicles>=18 && pass>=vehicles*.85f,"missing working local services");
        }

        static async Task CheckTransit()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            await CentreOn(site.Location,ppt*5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.ResidentCount>0,"modern lanes",55);
            var layer=demo.Streets;
            await Frames(125);
            Report($"TRANSIT city={site.Name} era={layer.Plan.Era} edges={layer.Plan.City.Graph.Edges.Count} road agents={layer.Riders.Count}, {layer.ReportBuses()}");
            Shot("transit-centre");
            Check(layer.Riders.Count>=3 && layer.Riders.Count<=32,"no bounded commuter service on the street plan");
            var depot=layer.Riders.FirstOrDefault(x=>x.Bus);
            Check(depot!=null,"no passenger vehicle or stops");
            var park=depot.Odometer;
            await Frames(12);
            Check(Mathf.Abs(depot.Odometer-park)<.001f,"traffic moves during pause");
            int samples=0,offRoad=0,hits=0,near=0;
            float jump=0;
            var swept=new Vector2[layer.Riders.Count];
            int stops=0;
            float delta=.1f;
            var lots=demo.CityMaps.Access(site.Key).Parcels;
            var graph=layer.Plan.City.Graph;
            bool sawStop=false,boarding=false;
            int deadline=LivingCitySurface.TransitDeadline(depot,delta);
            Report($"TIMETABLE route={depot.Line.Length:F1}m stops={depot.Line.Stops.Count} deadline={deadline*delta:F1}s");
            for(int time=0;time<deadline && (time<1300 || depot.Odometer<depot.Line.Length);time++)
            {
                for(int i=0;i<layer.Riders.Count;i++)swept[i]=layer.Riders[i].At;
                // Advance both clocks. Freezing pedestrians while stepping only
                // the buses leaves a person standing in the zebra indefinitely.
                layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,delta,layer.Town,delta);
                if(!sawStop && depot.Wait>0)
                {
                    sawStop=true;
                    var where=site.Offset(depot.At);
                    await CentreOn(where,ppt*29);
                    await Frames(15);
                    Shot("bus-stop");
                }
                if(!boarding && depot.Wait>2.1f && depot.Wait<2.63f)
                {
                    boarding=true;
                    await Frames(6);
                    Shot("boarding");
                    await CentreOn(site.Location,ppt*5);
                    await Frames(12);
                }
                if(time%50==0)await Frames(1);
                for(int i=0;i<layer.Riders.Count;i++)
                {
                    var driver=layer.Riders[i];
                    if(driver.Wait>0)stops++;
                    jump=Mathf.Max(jump,(driver.At-swept[i]).magnitude);
                    var at=new CityPoint(driver.At.x,driver.At.y);
                    var end=new CityPoint(driver.Dir.x,driver.Dir.y)*driver.Half;
                    if(!graph.InPaving(at,0))offRoad++;
                    if(lots.Blocked(at-end,at+end,.96))hits++;
                    for(int j=0;j<i;j++) if((driver.At-layer.Riders[j].At).sqrMagnitude<3.24f)near++;
                    samples++;
                }
            }
            Report($"DRIVE samples={samples} outside={offRoad} roofs={hits} close={near} largest step={jump:F3}m stops={stops} first bus={depot.Odometer:F1}m passenger changes={depot.Changes} {layer.ReportBuses()}");
            foreach(var i in layer.Riders)
                Report($"route={i.Route} bus={i.Bus} ring={i.Line.Length:F2}m s={i.S:F1}m next={i.ToStop:F2}m driven={i.Odometer:F2}m stops={i.Line.Stops.Count} speed={i.Speed:F2}");
            Check(samples>3600 && offRoad==0 && hits==0 && near==0 && jump<1.21f,"unsafe lane or movement");
            Check(stops>0 && sawStop && boarding && depot.Changes>0 && depot.Odometer>=depot.Line.Length,
                "no complete service after passengers board");
            await CentreOn(site.Offset(depot.At),ppt*34);
            await Frames(24);
            Shot("bus-line");
            await CentreOn(site.Location,ppt*1.8f);
            await Frames(40);
            Check(layer.Riders.Count==0,"distant traffic still ticking");
        }

        static async Task CheckFold()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=1;
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            var c=site.City;
            var data=EC.CityPopulationSystem.Get(c);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            data.herd=0;
            await CentreOn(site.Location,ppt*6);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.ResidentCount>0,"fold census",50);
            var view=demo.Streets;
            Check(view.HerdDrawn==0 && !view.HasFold,"stock painted without live animals");
            data.herd=12.8f;
            await Wait(()=>view.HasFold,"a clear grazable site",10);
            var at=view.FoldCentre;
            Report($"Paddock centre={at} town={site.Name} species={EC.CityLivestock.MainStock(c)} probes={view.FoldProbes} heads={EC.CityLivestock.Head(c)}");
            var doc=app.GetComponentInChildren<UIDocument>();
            var panel=doc.panelSettings;
            var last=panel.targetTexture;
            bool clears=panel.clearColor; Color beforeColor=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                panel.targetTexture=target; panel.clearColor=true; panel.colorClearValue=Color.clear;
                demo.OpenCityWindow(site,2);
                await Frames(35);
                var root=doc.rootVisualElement;
                FlatPlayViewCapture.SavePng(Path.Combine(Folder,"farm-ledger.png"),cam,target);
                var b=root.Q<Button>("townVisitFarm");
                Check(b!=null && b.text.Contains("12"),"missing real herd on warehouse page");
                var buildings=root.Q<Label>("townSurveyCount");
                var footprint=root.Q<Label>("townSurveyArea");
                int count=0; double area=0;
                foreach(var lot in view.Plan.Layout.Lots)
                    foreach(var house in lot.Buildings)
                        if(house.Kind!=CityBuildingKind.FishingBoat && house.Construction==0 && !(house.Facility?.Construction>0))
                        { count++;area+=Math.Abs(CityGeometry.SignedArea(house.Footprint)); }
                Report($"STREETS survey structures={count} area={area:F1}m² vs HUD={buildings?.text} {footprint?.text}");
                Check(buildings?.text==count.ToString("N0") && area>0 && footprint.text.Contains(area>10000?"公顷":"㎡"),"unrelated town statistics");
                void CheckScale()
                {
                    var scale=root.Q<Label>("mapScaleDistance");
                    float line=root.Q("mapScaleLine").worldBound.width;
                    float metres=line*cam.pixelWidth/root.worldBound.width/view.Frame.PixelsPerMetre;
                    Report($"SCALE {scale.text} projects {metres:F3} street metres");
                    Check(scale.text.StartsWith("街景 ") && scale.text.EndsWith(" 米") &&
                          float.TryParse(scale.text.Split(' ')[1],out float stated) && Math.Abs(metres-stated)<.21f,
                          "city showing geographic kilometres");
                }
                CheckScale();
                Press(b);
                await Frames(14);
                Check(!demo.IsCityWindowOpen && demo.InStreets && (site.LocalMetres(nav.ChartCentre)-at).magnitude<1.5,"farm navigation failed");
                Check(Mathf.Abs(view.Frame.PixelsPerMetre-Mathf.Min(56,nav.StreetClose))<.1f,
                    "Farm navigation was clamped to a legacy regional symbol scale");
                CheckScale();
                Shot("farm-visit");
            }
            finally
            {
                panel.targetTexture=last;panel.clearColor=clears;panel.colorClearValue=beforeColor;
                target.Release();UnityEngine.Object.Destroy(target);
            }
            await CentreOn(site.Offset(at),ppt*61);
            await Frames(43);
            view.SkipOpenGround=true;
            view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,0);
            var before=Shot("no-ground",true);
            view.SkipOpenGround=false;
            view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,0);
            var after=Shot("stockyard",true);
            int darker=0,lighter=0;
            for(int i=0;i<before.Length;i++)
            {
                if(before[i].g-after[i].g>6)darker++;
                if(after[i].g-before[i].g>6)lighter++;
            }
            Report($"GROUND pixels with new cast={darker}, lighter={lighter}");
            Check(darker>340 && darker<before.Length*.27 && lighter<500,"missing or global shadow under uncovered ground");
            Check(!view.Town.IsNight && view.HerdDrawn==9 && view.HerdSpecies>=4 && view.HerdParts>40,"no active mixed herd");
            var still=view.HerdPose;
            await Frames(14);
            Check(view.HerdPose==still,"paused animals changed pose");
            app.SetFieldSaveTestPause(false);
            await Frames(38);
            app.SetFieldSaveTestPause(true);
            await Frames(6);
            Check(view.HerdPose!=still,"articulated animals remained frozen");
            Report($"Animals={view.HerdDrawn} breeds={view.HerdSpecies} parts={view.HerdParts} pose={still}=>{view.HerdPose}");
            await CentreOn(site.Offset(at+new Vector2(-1,-.77f)),ppt*69);
            await Frames(24);
            Shot("graze");
            foreach(var animal in new[]{EC.FarmAnimal.Cattle,EC.FarmAnimal.Goat,EC.FarmAnimal.Sheep})
            {
                float size=TownArchitecture.Withers(animal)*.75f;
                var pad=TownArchitecture.DrinkingStand(animal,size,out var dip);
                var mouth=pad+size*(TownArchitecture.FarmPivot(animal,StockPart.Head)+
                                    Quaternion.Euler(dip,0,0)*TownArchitecture.MuzzleLip);
                var goal=TownArchitecture.StockWater(animal);
                Report($"DRINK {animal} stand={pad} dip={dip:F2} contact={mouth} water={goal}");
                Check((goal-mouth).magnitude<.001f && dip>10 && dip<54 && pad.z+size*.62f<goal.z-(animal==EC.FarmAnimal.Cattle?.282f:TownArchitecture.LowTroughRadius)-.025f,
                    "muzzle misses trough or forefeet in water");
            }
            var shift=view.Residents.Where(r=>r.Drawn && view.Activity(r).StartsWith("牧场")).ToArray();
            Check(shift.Length==1 && shift[0].Age>=18 && shift[0].AtWork==null,
                "pasture lacks a single adult attendant from this city's census");
            var hand=shift[0];
            Vector2 lastAt=hand.Position;
            float travelled=0;
            int care=0,legs=0,drinks=0;
            var duties=new HashSet<string>();
            var oldHerd=data.herd;
            for (int j=0;j<226;j++)
            {
                view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.12f,view.Town,.12f);
                var previous=lastAt;
                lastAt=hand.Position;
                Check(hand.Drawn && (lastAt-previous).magnitude<.22f &&
                    Mathf.Abs(lastAt.x-at.x)<6.55f && Mathf.Abs(lastAt.y-at.y)<5.22f,
                    "keeper left the paddock, duplicated or hopped between tasks");
                travelled+=(previous-lastAt).magnitude;
                if(view.Drinking)drinks++;
                if(hand.Motion==TownStreetMotion.Walk)legs++;
                else if(hand.Assignment!=LabourCycle.None)care++;
                string duty=view.Activity(hand);
                if(duties.Add(duty))
                {
                    Report($"FOLD {duty} at {lastAt-at} {hand.Assignment}");
                    await Frames(2);
                    Shot("keeper-"+duties.Count);
                }
            }
            Check(care>30 && legs>30 && drinks>5 && duties.Count>=3 && travelled>10 && data.herd==oldHerd,"pasture task loop or accounting");
            Report($"KEEPER {hand.Name} age={hand.Age} distance={travelled:F1}m care={care} walking={legs} drinking={drinks} tasks={duties.Count}");
            app.World.Day+=.5;
            await Frames(72);
            Report($"NIGHT {view.Town.IsNight}, resting={view.Sleepers}, animals={view.HerdDrawn}");
            Check(view.Town.IsNight && view.Sleepers==view.HerdDrawn && view.Sleepers>0,"stock walking in the night pen");
            Check(!view.Residents.Any(r=>r.Drawn && view.Activity(r).StartsWith("牧场")),"keeper still working after dusk");
            Shot("roost");
            var bedding=view.HerdPose;
            for(int tick=0;tick<40;tick++)view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.12f,view.Town,.12f);
            Check(view.HerdPose==bedding && view.Sleepers==9,"sleeping animals still sliding around their pen");
            data.herd=2;
            await Frames(12);
            Check(view.HerdDrawn<=2,"the camera invented animals beyond the census");
            await CentreOn(site.Location,ppt*1.9f);
            await Frames(32);
            Check(view.HerdDrawn==0,"distant stock are still animating");
            await CentreOn(site.Location,ppt*.62f);
            await Frames(28);
            Check(!demo.InStreets && !doc.rootVisualElement.Q<Label>("mapScaleDistance").text.StartsWith("街景"),"street units leaked onto regional map");
            demo.VisitFarm(site);
            await Wait(()=>demo.InStreets && demo.Streets.HerdDrawn>0 && demo.Streets.Frame.PixelsPerMetre>45,
                "enter fold from the regional map",35);
            Check((site.LocalMetres(nav.ChartCentre)-demo.Streets.FoldCentre).magnitude<1.5,"wrong distant farm");
            Report($"REGIONAL visit -> paddock passed at {demo.Streets.Frame.PixelsPerMetre:F2} px/m");
            Shot("farm-from-region");
        }

        static async Task CheckBuilders()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=-1;
            var ledger=site.City;
            var state=new TownSettlement(site.Name,Vector2.zero,false,false,site.Key,true);
            ledger.PioneerMotherRealmId=ledger.Realm.Id;
            state.BindWorksite(app.World,site,ledger.Realm.Id,ledger.Id);
            var towns=(Dictionary<int,TownSettlement>)typeof(TownCivilizationDemo).GetField("states",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(demo);
            towns[site.Key]=state;
            var stock=FlatHarvestResources.Of(app.World);
            var depot=stock.CityStock(ledger.Id);
            FlatHarvestResources.StoreCargo(app.World,ledger.Realm.Id,ledger.Id,new TownCargo{Wood=240});
            int before=depot.Wood;
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            if(Mode=="BuildingCrews")app.World.Day+=UntilLastShift();
            state.DevelopmentDay=app.CalendarDay;
            for(int n=0;n<500 && (state.Completed<3 || (state.Completed==3 && state.Current.Progress<.41f));n++)
                state.AdvanceDevelopment(.25,site.Population);
            Check(state.Completed==3 && state.PioneerLotFunded && state.Current.Progress>=.41f && depot.Wood<before,
                $"No paid works after 3 buildings {state.Completed} stock={depot.Wood}");
            var bills=state.CapturePaidStreets();
            Report($"PAID site active={bills.Active} complete={bills.Finished} timber={before}->{depot.Wood} progress={state.Current.Progress:F4}");
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*7f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.City.Contracts?.Active>0,"paid site",50);
            var plan=demo.Streets.Plan;
            var lot=plan.City.Frontages.First(b=>b.Construction>0);
            var at=new Vector2((float)lot.Centre.X,(float)lot.Centre.Y);
            var where=site.Offset(at);
            await CentreOn(where,ppt*27);
            await Frames(105);
            var layer=demo.Streets;
            Report($"BUILD paid={lot.ContractIndex} night={state.IsNight} streets={layer?.WalkersDrawn} workers={layer?.BuildersDrawn} population={site.Population} routes={layer?.Residents.Count} ppm={nav.PixelsPerTile/ppt}");
            Shot("site");
            Check(layer.ResidentCount>=6 && layer.ResidentCount<=22,"the first three homes cannot supply a metropolitan crowd");
            Check(layer.BuildersDrawn==3,"unfilled jobs on the paid scaffold");
            var builder=layer.Residents.First(r=>r.AtWork!=null && r.Drawn);
            Check(builder.Age>=18 && !builder.IsRoyal && builder.AtWork==lot && layer.Activity(builder).Contains("施工"),"wrong construction roster");
            await CentreOn(site.Offset(builder.Position),ppt*54);
            await Frames(32);
            int selected=0;
            foreach(var r in layer.Residents.Where(a=>a.AtWork==lot && a.Drawn))
            {
                var pixel=layer.Frame.Screen((r.Head+r.Feet)*.5f);
                Check(layer.PersonAt(pixel,out var actual) && actual==r,
                    $"construction worker {r.Name} ({r.Assignment}) is not selectable");
                selected++;
            }
            var foundation=layer.Frame.Screen(new Vector3(at.x,.3f,at.y));
            Check(selected==3 && layer.HouseAt(foundation,out _)==lot,
                "crew count or picking the actual construction plinth");
            Report($"CREW {selected}/3 selected on the apron, plinth selectable");
            var start=builder.Pose;
            Shot("beam");
            app.SetFieldSaveTestPause(false);
            await Frames(14);
            app.SetFieldSaveTestPause(true);
            await Frames(3);
            Check(builder.Pose!=start,"builder animation did not advance");
            Report($"BUILDER {builder.Name} age={builder.Age} work={layer.Activity(builder)} pose={start}=>{builder.Pose}");
            if(Mode=="BuildingCrews")CheckOvernightCrew(state,layer,lot);
            app.World.Day+=Mode=="BuildingCrews" ? nextNoon-.5-app.CalendarDay : .5;
            await Frames(90);
            Report($"BUILD after dark night={state.IsNight} workers={layer.BuildersDrawn}");
            Check(state.IsNight && layer.BuildersDrawn==0,"construction continues at night");
        }

        static async Task CheckFieldCrew()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=2;
            var world=site.City.World;
            double Date()=>EmpireCraft.Presentation.EmpireCoreDriver.Instance.Runner.MapMonth(app.CalendarDay)*EC.EmpireRunner.DaysPerMonth;
            var stock=FlatHarvestResources.Of(world.Map);
            EC.CityGatheringSites.AdvanceWorld(world,Date());
            var jobs=new List<EC.GatheringWorkerView>();
            var choices=new Dictionary<EC.CityWorkKind,(EC.City city,EC.GatheringWorkerView job)>();
            var logging=new List<(EC.City City,EC.GatheringWorkerView Job,GatheringTrip Trip)>();
            foreach(var city in world.Cities)
            {
                if(!city.Alive || demo.FindSiteForCity(city.Id) is not {Scale:>0}) continue;
                EC.CityGatheringSites.CollectWorkers(city,Date(),jobs);
                foreach(var j in jobs)
                {
                    if(!choices.ContainsKey(j.Kind))choices.Add(j.Kind,(city,j));
                    if(j.Kind==EC.CityWorkKind.Wood && jobs.Any(x=>x.Kind==EC.CityWorkKind.Grain))
                        logging.Add((city,j,stock.GatheringTrips[j.Id]));
                }
            }
            Report("Crews day="+Date()+" "+string.Join(" ",choices.Keys));
            Check(choices.ContainsKey(EC.CityWorkKind.Wood),"No forestry crews");
            // A sawyer can also be far beyond the street graph. Exercise both
            // ends of the live roster without choosing on the basis of path success.
            var (home,wood,treeTrip)=logging.OrderBy(x=>x.Trip.WorkDay).ThenBy(x=>x.City.Id).First();
            var (outer,remote,forestTrip)=logging.OrderByDescending(x=>x.Trip.WorkDay).ThenBy(x=>x.City.Id).First();
            Check(home!=outer && forestTrip.WorkDay>treeTrip.WorkDay+12,"missing provincial crews");
            var clock=Date();
            Report($"WORKDAYS local={home.Id}/{treeTrip.WorkDay:F2} outside={outer.Id}/{forestTrip.WorkDay:F2}");
            async Task<TownGatheringMapLayer.Actor> See(EC.City city,int id,double at,string label,float ppm)
            {
                Check(at>=Date()-.00001,"calendar moved backwards to "+label);
                app.World.Day+=at-Date();
                // MapMonth clamps to the end of the loaded month until the next
                // simulation tick. A distant trip can cross that edge on its
                // outward leg, well before the crew reaches the actual tree.
                double firstRead=Date();
                await Wait(()=>Date()>=at-.00001 && !EC.EmpireSimulation.InMonth(world),"work calendar "+label,20);
                Check(Math.Abs(Date()-at)<.0001,"work calendar drift "+label);
                Report($"SHIFT {label} requested={at:F4} first={firstRead:F4} settled={Date():F4} month={world.Month}");
                EC.CityGatheringSites.AdvanceWorld(world,Date());
                EC.CityGatheringSites.CollectWorkers(city,Date(),jobs);
                var job=jobs.FirstOrDefault(x=>x.Id==id);
                Check(job.Count>0,"no work "+label+" "+Date()+" expected "+at);
                var source=demo.FindSiteForCity(city.Id);
                var loc=new PlanetLocation(job.Longitude,job.Latitude);
                float zoom=ppm*Mathf.PI*2/world.Map.Width/source.Scale;
                nav.BeginTownView(loc,zoom,app.CalendarDay);
                await Frames(100);
                nav.BeginTownView(loc,zoom,app.CalendarDay);
                await Frames(95);
                if(demo.InStreets && demo.Streets.Site.Key==source.Key && job.Kind!=EC.CityWorkKind.Fish)
                {
                    var adjusted=job;
                    var path=demo.Streets.WorkPath(id);
                    bool moved=demo.Streets.GroundTrip(source,ref adjusted,Date(),out _);
                    Report($"Work path {id} changed={moved} len={path?.Length} stops={path?.Points?.Length} depot={path?.Dock} face={path?.Resource} stance={path?.Stance}");
                    if(moved)
                    {
                        nav.BeginTownView(new PlanetLocation(adjusted.Longitude,adjusted.Latitude),zoom,app.CalendarDay);
                        await Frames(25);
                    }
                }
                nav.SurfaceMaterial.SetFloat("_FlatDayNight",0);
                nav.SurfaceMaterial.SetFloat("_FlatCloudShadows",0);
                await Frames(7);
                var placed=job;
                var live=demo.InStreets && demo.Streets.Site.Key==source.Key ? demo.Streets : null;
                bool atStreet=live!=null && live.GroundTrip(source,ref placed,Date(),out _);
                var feet=new PlanetLocation(placed.Longitude,placed.Latitude);
                var pin=nav.TryProjectLocationToScreen(feet,out var lifted);
                var surface=nav.TryTownSurface(feet,out var point,out _);
                var ground=cam.WorldToScreenPoint(point);
                Report($"FOOT {label} day={Date():F3}/{demo.FieldCrews.Day:F3} local={atStreet} position={source.LocalMetres(feet)} pin={pin}/{lifted} ground={surface}/{ground} screen={live?.Frame.Screen(live.TreeRoot(feet))} view={live?.Frame.Centre} visible={demo.FieldCrews.VisibleCount}");
                if(!demo.FieldCrews.VisibleActors.Any(a=>a.Job.Id==id)) Shot("trace-"+label);
                await Wait(()=>demo.FieldCrews.VisibleActors.Any(a=>a.Job.Id==id),"workers "+label+" "+city.Id,20);
                var actor=demo.FieldCrews.VisibleActors.First(a=>a.Job.Id==id);
                Report($"FIELD {label} city={city.Name}/{city.Id} day={Date():F3} {actor.Job.Kind}:{actor.Job.Phase} {actor.Cycle} cargo={!actor.Job.Cargo.IsEmpty} ppm={nav.PixelsPerTile*source.Scale*world.Map.Width/(2*Math.PI):F2} street={actor.InStreet} location={source.LocalMetres(actor.PreviousFooting)}");
                Check(actor.Person.CurrentLabour==actor.Cycle && actor.InStreet!=actor.Person.gameObject.activeInHierarchy,"crew drawn twice or lost rig");
                float frozen=actor.Clock;
                for(int hold=0;hold<24;hold++)
                {
                    await Frames(1);
                    Check(actor.Visible,$"lost active crew {label} frame={hold} revision={demo.Streets?.RootRevision} cover={nav.StreetCover?.Revision}");
                }
                Check(actor.Clock==frozen,"paused crew moved "+label);
                if(demo.InStreets)
                {
                    var v=demo.Streets;
                    Report($"TRACE {label} active={actor.Visible} centre={v.Frame.Centre} projector={v.Frame.Screen(v.TreeRoot(actor.PreviousFooting))} foot={actor.ScreenFoot} last={Time.frameCount-actor.PreviousFrame} paths={v.WorkPath(id)?.Dock} revision={v.RootRevision} cover={nav.StreetCover?.Revision} subject={source.Key} surface={v.Site.Key}");
                }
                Shot(label);
                var trees=app.TerrainTrees;
                var access=demo.CityMaps?.Access(source.Key);
                var xy=source.LocalMetres(actor.PreviousFooting);
                var foot=new CityPoint(xy.x,xy.y);
                Report($"inspection {label} streets={demo.InStreets} city={demo.Streets?.Site?.Key} activeLayout={access!=null} masks={access?.Parcels.Blocked(foot,foot,.3)}/{nav.StreetCover?.Covers(actor.PreviousFooting,.01)} tree={trees?.ProjectsModel(job.SourceTile,job.Target)} trees={trees?.VisibleCount} overlap={demo.FieldCrews.VisibleActors.Count(x=>TownRoadNetwork.Separation(x.PreviousFooting,actor.PreviousFooting)<source.Scale*.62f)}");
                if(actor.InStreet && !actor.AtSea)
                {
                    Check(actor.Visible && demo.FieldCrews.VisibleActors.Contains(actor),label+" crew disappeared while paused");
                    Check(actor.HoverRadius>0 && demo.FieldCrews.TryHover(cam,(actor.ScreenHead+actor.ScreenFoot)*.5f,out var tip) &&
                        tip.Contains(city.Name),"no worker tooltip at "+label);
                    Check(access!=null && !access.Parcels.Blocked(foot,foot,.28),label+" crew behind a facade");
                    if(label=="wood-source")
                    {
                        Check(trees.ProjectsModel(job.SourceTile,job.Target),"worker missing real tree "+job.SourceTile+"/"+job.Target);
                        var surfaceView=demo.Streets;
                        var mid=(actor.ScreenFoot+actor.ScreenHead)*.5f;
                        var cover=surfaceView.HouseAt(mid,out float depth);
                        var body=surfaceView.TreeRoot(actor.PreviousFooting)+Vector3.up*.87f;
                        float worker=Vector3.Dot(body-surfaceView.Frame.Ground(mid,1024),surfaceView.Frame.Forward);
                        Report($"FOREST FACE occluder={cover?.Kind} depth={depth} worker={worker}");
                        Check(cover==null || depth>=worker-.2f,"sawyer hidden behind a foreground roof");
                    }
                }
                return actor;
            }
            var cutting=await See(home,wood.Id,Math.Max(clock,treeTrip.WorkDay+.69),"wood-source",65);
            Check(cutting.Cycle==LabourCycle.Fell,"not working at actual tree");
            Check(cutting.InStreet && demo.Streets!=null,"local wood crew did not reach its street");
            var path=demo.Streets.WorkPath(wood.Id);
            Check(path?.Length>0 && path.Points.Length>=3,"no warehouse route");
            int tested=0;
            var parcels=demo.CityMaps.Access(demo.Streets.Site.Key).Parcels;
            for(int k=1;k<path.Points.Length;k++)
            {
                var a=path.Points[k-1];var b=path.Points[k];
                Check(!parcels.Blocked(new CityPoint(a.x,a.y),new CityPoint(b.x,b.y),.25),"crew walked through roof");
                tested++;
            }
            Report($"Employment plugin A* path {path.Length:F2}m / {tested} legs tested");
            EC.CityGatheringSites.CollectWorkers(home,Date(),jobs);
            foreach(var j in jobs)
            {
                var way=demo.Streets.WorkPath(j.Id);
                Report($"SURVEY {j.Kind} {j.Phase} {j.SourceTile}/{j.Target} cargo={j.Cargo.IsEmpty} length={way?.Length} root={way?.Resource} target={way?.Stance} bay={way?.Dock}");
            }
            var planting=jobs.First(j=>j.Kind==EC.CityWorkKind.Grain);
            var planter=await See(home,planting.Id,Date(),"planting",61);
            Check(planter.Cycle is LabourCycle.Sow or LabourCycle.Till,"sowing labour not connected");
            Check(demo.InStreets && demo.Streets.FieldRowsDrawn>0 && demo.Streets.RipeRowsDrawn==0,"no empty field before sowing");
            var returnCrew=await See(home,wood.Id,Math.Ceiling(treeTrip.ReturnDay)-.011,"wood-delivery",52);
            Check(returnCrew.Loading && returnCrew.Cycle==LabourCycle.None,"tree delivery has no load");
            double now=Date();
            EC.City fishery=null;
            foreach(var city in world.Cities)
            {
                if(!city.Alive || demo.FindSiteForCity(city.Id) is not {Scale:>0} ||
                    !EC.CityGatheringSites.TryFind(city,GatheringKind.Fish,out _))continue;
                fishery=city; break;
            }
            Check(fishery!=null,"no navigable fishery in campaign");
            // Supply 20 timber to a surveyed shore in this disposable world.
            // Advance the actual pier/boat/voyage code, including its fishing allowance.
            stock.CityStock(fishery.Id).Wood+=32;
            stock.RealmStock(fishery.Realm.Id).Wood+=32;
            for(int i=0;i<12;i++)
            {
                now=Math.Ceiling(Date())+.37;
                app.World.Day+=now-Date();
                EC.CityGatheringSites.AdvanceWorld(world,Date());
                EC.CityGatheringSites.CollectWorkers(fishery,Date(),jobs);
                var j=jobs.FirstOrDefault(x=>x.Kind==EC.CityWorkKind.Fish);
                if(j.Count<=0 || j.Phase!=EC.WorkPhase.Working)continue;
                var boat=await See(fishery,j.Id,now,"fishing",94);
                Check(boat.Cycle==LabourCycle.Net && boat.Person && boat.Hull,"empty fishing boat");
                var row=await See(fishery,j.Id,now+1,"fish-return",98);
                Check(row.Cycle==LabourCycle.Row && row.Loading,"returning fishing boat without cargo");
                Check(row.Wake && row.Foam.sharedMaterial.name.StartsWith("SW3") && row.Foam.sharedMaterial.GetFloat("_VendorWaterReady")>.5,
                    "fishing boat lost its SW3 material");
                bool sawHarvest=false;
                int seasonEnd=(int)Math.Ceiling(Date())+30;
                for(int d=(int)Math.Floor(Date())+1;d<=seasonEnd;d++)
                {
                    app.World.Day+=d+.51-Date();
                    EC.CityGatheringSites.AdvanceWorld(world,Date());
                    EC.CityGatheringSites.CollectWorkers(home,Date(),jobs);
                    var field=jobs.FirstOrDefault(x=>x.Kind==EC.CityWorkKind.Grain && x.Harvesting && x.Phase==EC.WorkPhase.Working);
                    if(field.Count==0)continue;
                    var harvest=await See(home,field.Id,Date(),"reaping",61);
                    if(harvest.Job.Phase==EC.WorkPhase.Outbound)continue;
                    Report($"SEASON visible rows={demo.Streets.FieldRowsDrawn} ripe={demo.Streets.RipeRowsDrawn}");
                    Check(harvest.Cycle==LabourCycle.Reap && demo.Streets.RipeRowsDrawn>=20,"ripe field squeezed under the eaves");
                    var surface=demo.Streets;
                    var mid=(harvest.ScreenFoot+harvest.ScreenHead)*.5f;
                    var mask=surface.HouseAt(mid,out float depth);
                    var at=surface.TreeRoot(harvest.PreviousFooting)+Vector3.up*.87f;
                    float worker=Vector3.Dot(at-surface.Frame.Ground(mid,1024),surface.Frame.Forward);
                    var delivery=surface.WorkPath(field.Id);
                    Report($"CROP FACE occluder={mask?.Kind} depth={depth} worker={worker} route={delivery?.Length}");
                    Check(mask==null || depth>=worker-.2f,"harvester hidden behind a foreground roof");
                    Check(delivery?.Length>0,"no street connection for the harvester");
                    Report(surface.CheckPlotFootprint(field.Target));
                    sawHarvest=true;
                    Report("HARVEST PASS sowing through to ripe grain");
                    break;
                }
                Check(sawHarvest,"the planted bed never progressed to harvest");
                Check(Date()<forestTrip.FetchDay && !forestTrip.Fetched,"remote site already cleared");
                var logger=await See(outer,remote.Id,Math.Max(Date(),forestTrip.WorkDay+.4),"forest-work",57);
                float outdoorPpm=nav.PixelsPerTile*nav.GroundMetre;
                Check(!logger.InStreet && logger.Person && logger.Visible && logger.Cycle==LabourCycle.Fell &&
                    outdoorPpm>48 && app.TerrainTrees.ProjectsModel(remote.SourceTile,remote.Target),
                    "remote work needs a true-scale worker and the actual tree outside street mode");
                Vector2 pointer=cam.WorldToScreenPoint(logger.Root.TransformPoint(logger.HitBounds.center));
                Check(demo.FieldCrews.TryHover(cam,pointer,out var title) && title.Contains(outer.Name),
                    "remote logger cannot be inspected");
                Report($"FOREST OUTSIDE {outer.Id} tree={remote.SourceTile}/{remote.Target} ppm={outdoorPpm:F2} hover={title}");
                // An active rig and a successful hover can both be true while
                // the person is hidden behind a root or under the terrain.
                var renderers=logger.Person.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
                var eye=cam.WorldToScreenPoint(logger.Root.TransformPoint(Vector3.up*1.65f));
                Report($"FOREST BODY feet={cam.WorldToScreenPoint(logger.Root.position)} eyes={eye} mid={pointer} parts={renderers.Length} mask={cam.cullingMask} layer={logger.Person.gameObject.layer}");
                SurveyRoadInk("forest-work");
                var lit=Shot(null,true);
                Color32[] empty;
                try
                {
                    foreach(var part in renderers)part.enabled=false;
                    empty=Shot(null,true);
                }
                finally { foreach(var part in renderers)part.enabled=true; }
                int changed=0;
                int sx=(int)pointer.x,sy=(int)pointer.y;
                for(int y=Math.Max(0,sy-80); y<Math.Min(cam.pixelHeight,sy+80); y++)
                for(int x=Math.Max(0,sx-56); x<Math.Min(cam.pixelWidth,sx+56); x++)
                {
                    int px=y*cam.pixelWidth+x;
                    var a=lit[px];var b=empty[px];
                    if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>12)changed++;
                }
                Report($"FOREST INK body={changed}");
                Check(changed>=80,"forest worker is active but absent from the camera image");
                Report("FIELD PASS working tree, loading, sowing, reaping, outside work and a paid fishing trip with crew, net, oar and fish");
                return;
            }
            throw new Exception("no fishery trip in 12 days at "+fishery.Id);
        }

        // Work at a bench locks both soles. A porter instead advances by
        // StepMetres each cycle, exactly cancelling the planted foot's travel.
        static void CheckWorkerFeet(LabourCycle cycle,int k,LabourPose pose)
        {
            if(!LabourPose.Travelling(cycle))
            {
                Check(pose.Motor(7)==Matrix4x4.identity && pose.Motor(16)==Matrix4x4.identity,"sliding sole "+cycle);
                return;
            }
            int support=k<LabourPose.Frames/2?7:16;
            var at=pose.Motor(support).MultiplyPoint3x4(Vector3.zero);
            var next=LabourPose.At(cycle,(k+1)%LabourPose.Frames).Motor(support).MultiplyPoint3x4(Vector3.zero);
            float lift=pose.Motor(23-support).MultiplyPoint3x4(Vector3.zero).y;
            Check(Mathf.Abs(at.y)<.0001f && Mathf.Abs(next.y)<.0001f && Mathf.Abs(next.x-at.x)<.0001f &&
                Mathf.Abs(next.z-at.z+LabourPose.StepMetres/LabourPose.Frames)<.0001f,
                $"sliding loaded walk {cycle} {k}");
            Check(lift>=-.0001f && lift<.12f && (k%(LabourPose.Frames/2)!=LabourPose.Frames/4 || lift>.08f),
                $"swing sole height {cycle} {k} {lift}");
        }

        static async Task CheckLabour()
        {
            await CheckWorkKit();
            Report(ValidateGatheringAssets());
            // Bind-pose lengths, planted soles and end effectors, independent of
            // the photographic checks. These are the actual frames sent to the GPU.
            int frames=0;
            foreach(LabourCycle cycle in Enum.GetValues(typeof(LabourCycle)))
            {
                if(cycle==LabourCycle.None)continue;
                float low=10f,high=-10f,maxStep=0;
                Vector3 previous=default;
                for(int n=0;n<=LabourPose.Frames;n++)
                {
                    var key=LabourPose.At(cycle,n%LabourPose.Frames);
                    CheckWorkerFeet(cycle,n%LabourPose.Frames,key);
                    foreach(int k in new[]{0,7,16,18,23,25,27,28,30,32,242})
                    {
                        var m=key.Motor(k);
                        Check(Mathf.Abs(m.determinant-1)<.0002f,"non-rigid work pose "+cycle+"/"+k);
                    }
                    float reach=Vector3.Distance(key.Right,key.RightElbow);
                    Check(Mathf.Abs(reach-.32f)<.012f && Mathf.Abs(Vector3.Distance(key.Left,key.LeftElbow)-.32f)<.012f,
                        $"stretched arm {cycle} {reach}");
                    Check((key.Motor(32).MultiplyPoint3x4(LabourPose.RightBind)-key.Right).magnitude<.001f,"detached prop "+cycle);
                    if(n>0)maxStep=Mathf.Max(maxStep,Vector3.Distance(previous,key.Right));
                    previous=key.Right;
                    low=Mathf.Min(low,key.Right.y);high=Mathf.Max(high,key.Right.y);
                    frames++;
                }
                Check(maxStep<.43f,"joint popped "+cycle);
                Report($"WORK {cycle} palmY={low:f2}..{high:f2} maxDelta={maxStep:f3}");
            }
            Report($"Measured {frames} rigid poses");
            var holder=new GameObject("Worker · motion switches");
            var actor=HanTownVillager.Create(holder.transform,3,site.Family,site.Key);
            actor.SetLife(TownProfession.Farmer,0);
            var renderer=actor.GetComponent<MeshRenderer>();
            var mesh=actor.GetComponent<MeshFilter>().sharedMesh;
            var block=new MaterialPropertyBlock();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            actor.SetLabour(LabourCycle.Reap,0);
            Report($"work atlas ready in {watch.Elapsed.TotalMilliseconds:F2}ms");
            foreach(LabourCycle cycle in Enum.GetValues(typeof(LabourCycle)))
            {
                if(cycle==LabourCycle.None)continue;
                actor.SetLabour(cycle,1.091f);
                renderer.GetPropertyBlock(block);
                var tex=block.GetTexture("_HanAtlas");
                Check(tex && tex.height==LabourPose.Count && actor.GetComponent<MeshFilter>().sharedMesh==mesh,
                    "work pose changed rig or bound wrong atlas");
                var grip=actor.HandPoint;
                actor.SetLabour(cycle,1.091f);
                Check(actor.HandPoint==grip && actor.CurrentLabour==cycle,"pause jitter on "+cycle);
                float window=LabourPose.Period(cycle)/LabourPose.Frames;
                int good=0;
                for(int k=0;k<LabourPose.Frames;k++)
                {
                    actor.SetLabour(cycle,(k+.5f)*window);
                    var left=LabourPose.At(cycle,k).PropPosition(cycle);
                    var right=LabourPose.At(cycle,(k+1)%LabourPose.Frames).PropPosition(cycle);
                    renderer.GetPropertyBlock(block);
                    var pose=block.GetVector("_HanPose");
                    if ((actor.HandPoint-(left+right)*.5f).magnitude<.001f &&
                        pose.x==LabourPose.Index(cycle,k) && pose.y==LabourPose.Index(cycle,(k+1)%LabourPose.Frames) &&
                        Mathf.Abs(pose.z-.5f)<.001f)good++;
                }
                Check(good==LabourPose.Frames,"tool/head motion still advances by whole frames: "+cycle+" "+good);
                actor.SetMotion(1,false);
                renderer.GetPropertyBlock(block);
                Check(actor.CurrentLabour==LabourCycle.None && block.GetTexture("_HanAtlas")!=tex,
                    "work pose persisted into walk");
            }
            actor.SetLabour(LabourCycle.Build,.1f);
            actor.SetGuardRole(TownGuardRole.Infantry);
            Check(actor.CurrentLabour==LabourCycle.None,"tool persisted into guard state");
            UnityEngine.Object.Destroy(holder);
            await CheckFieldCrew();
            await Frames(3);
        }

        static bool Depot(CityBuilding b) => b.Construction==0 && b.Kind is
            CityBuildingKind.FarmGranary or CityBuildingKind.Warehouse or CityBuildingKind.Granary or
            CityBuildingKind.Market or CityBuildingKind.TradeMarket or CityBuildingKind.Store or CityBuildingKind.TimberYard;
        static void CheckLoadModels()
        {
            var items=new EC.OverlandCargoType[12];
            var empty=default(EC.OverlandCargoBundle);
            Check(LivingCitySurface.PackLoad(empty,false,items)==0,"cargo on an empty cart");
            var mixed=empty;
            var kits=new HashSet<Mesh>();
            for (int i=1;i<=(int)EC.OverlandCargoType.Iron;i++)
            {
                var kind=(EC.OverlandCargoType)i;
                var mesh=TownArchitecture.Carrier(TownArchitecture.Package(kind));
                var size=mesh.bounds.size;
                Check(kits.Add(mesh) && size.x<.64f && size.y<.56f && size.z<.87f &&
                    mesh.vertexCount>30,"missing, duplicated or oversized package: "+kind+" "+size);
                mixed.Add(kind,1);
            }
            mixed.Add(EC.OverlandCargoType.Wood,31);
            int n=LivingCitySurface.PackLoad(mixed,true,items);
            Check(n==12 && items.Distinct().Count()==9 && items.Count(t=>t==EC.OverlandCargoType.Wood)==4,
                "mixed load hides goods or ignores quantities");
            Check(LivingCitySurface.PackLoad(mixed,false,items)==8 && items.Take(8).Distinct().Count()==8,
                "cart exceeds physical capacity");
            Check(LivingCitySurface.PackLoad(new EC.OverlandCargoBundle{Gold=int.MaxValue},true,items)==12,
                "overflow in a very large manifest");
            Report($"CARGO {kits.Count} unique packages, 8 cart spots, 12 truck spots, mixed and empty loads passed");
        }

        static async Task CheckFreight()
        {
            CheckLoadModels();
            var market=MarketCensus();
            var plans=new Dictionary<int,CityViewResult>();
            foreach(int era in new[]{2,5})
            {
                var routes=await PublishMarket(market,era,plans);
                var link=routes[0];
                int good=0, count=0;
                foreach(var city in new[]{link.A,link.B})
                {
                    var plan=plans[city.Key];
                    var bays=plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(Depot).ToArray();
                    var g=plan.City.Graph;
                    var legs=city==link.A ? link.DriveA : link.DriveB;
                    var point=city.LocalMetres(link.TravelAt(city==link.A?0:1));
                    var end=new CityPoint(point.x,point.y);
                    double dock=bays.Select(b=>CityPoint.Distance(end,b.Centre)).DefaultIfEmpty(-1).Min();
                    int bad=0, wall=0;
                    var parcel=city==link.A?link.AccessA:link.AccessB;
                    foreach(var leg in legs)
                    {
                        var first=city.LocalMetres(leg.A);
                        var second=city.LocalMetres(leg.B);
                        if(parcel.Parcels.Blocked(new CityPoint(first.x,first.y),new CityPoint(second.x,second.y),.8))wall++;
                        int n=Math.Max(1,(int)Math.Ceiling(leg.Angle/city.Scale/1.5));
                        for(int k=0;k<=n;k++)
                        {
                            var v=city.LocalMetres(leg.At((double)k/n));
                            if(!g.Edges.Any(e=>e.Alive && e.Class!=StreetClass.Rail &&
                                CityGeometry.SegmentDistance(new CityPoint(v.x,v.y),g.PA(e),g.PB(e),out _) <.08)) bad++;
                            count++;
                        }
                    }
                    Report($"FREIGHT {city.Key} era={era} A*={demo.Roads.FreightRoutes} bays={parcel.Bays.Count} binding={(city==link.A?link.BayA:link.BayB)?.Kind} waypoint={legs.Length} terminal={point} nearest of {bays.Length} stalls={dock:f2} m offroad={bad} facade={wall}");
                    Check(bad==0 && wall==0,"freight did not follow the drivable street");
                    if(dock>=0 && dock<32) good++;
                }
                Check(good==2 && count>0 && link.BayA.HasValue && link.BayB.HasValue,"dispatch did not reach the market or warehouse");
                await InspectFreight(link,era);
            }
        }

        static async Task InspectFreight(TownRoadNetwork.Link link,int era)
        {
            var w=demo.Empire;
            var a=link.A; var b=link.B;
            var origin=a.Village?a:b;
            var sink=a.Village?b:a;
            var stocks=FlatHarvestResources.Of(app.World);
            var vs=stocks.CityStock(EC.OverlandEconomyDirector.StockIdForSite(origin.Key,true));
            var dest=stocks.CityStock(sink.Key);
            vs.Wood=40; vs.Grain=2; dest.Grain=40; dest.Wood=3;
            app.SetFieldSaveTestPause(true);
            var booking=EC.OverlandEconomyDirector.TryCreateDemandDispatch(w,a.Key,a.Village,a.Name,a.City.Id,a.Realm,a.Family,
                b.Key,b.Village,b.Name,b.City.Id,b.Realm,b.Family,24);
            Check(booking!=null && booking.Payload.Wood>0,"dispatch did not pick up timber");
            link.Dispatches.Add(booking);
            int timber=booking.Payload.Wood;
            float seconds=booking.TravelDurationSeconds;
            float handling=seconds*booking.HandlingFraction;
            void Step(float dt) => EC.OverlandEconomyDirector.TickDispatch(w,booking,dt,1);
            float ppm=(float)(2*Math.PI/app.World.Width)/sink.Scale;
            Step(seconds*.5f);
            await CentreOn(link.TravelAt(booking.LinkProgress),68);
            await Frames(10);
            Check(link.DispatchActors.TryGetValue(booking.Id,out var symbol) && symbol && symbol.gameObject.activeInHierarchy,
                "dispatch missing from regional view");
            Shot("supply-route-"+era);
            Step(seconds*.5f-handling*.68f);
            var entry=link.TravelAt(booking.LinkProgress);
            await CentreOn(sink.Location,ppm*5);
            await Wait(()=>demo.InStreets,"freight streets");
            await CentreOn(entry,ppm*56);
            await Frames(16);
            var layer=demo.Streets;
            Report($"TRADE era={era} city={layer.Site.Key} wheels={layer.LastWheel:f1}m parts={layer.PackagesDrawn} porters={layer.PortersDrawn} near={layer.CarriersDrawn} camera={layer.Frame.Centre} target={layer.LastHub} trip={booking.Progress:f3}");
            Check(layer.HasCarrier(booking) && !symbol.gameObject.activeInHierarchy && layer.PortersDrawn>0 &&
                layer.PackagesDrawn>0 && dest.Wood==3,"unloading is not rendered once in street layer before settlement");
            Check(layer.FreightAt(layer.Frame.Screen(layer.LastHub+Vector3.up),out var caption) && caption.Contains("木材"),"freight hover missing");
            Shot("unload-"+era);
            if (era==5)
            {
                // Paused art fixture only. Restore the real booked outbound
                // cargo before advancing the economy or recording a save.
                var original=booking.OutboundCargo;
                try
                {
                    booking.OutboundCargo=new EC.OverlandCargoBundle{Wood=4,Fish=3,Meat=3,Gold=4,
                        Iron=4,Stone=5,Pelts=2,Fruit=3,Grain=4};
                    await Frames(8);
                    Shot("mixed-pallet");
                }
                finally { booking.OutboundCargo=original; }
                await Frames(8);
            }
            float wheels=layer.LastWheel;
            int bundles=layer.PackagesDrawn;
            Step(handling*.59f);
            await Frames(8);
            Check(layer.LastWheel==wheels && layer.PackagesDrawn<bundles && dest.Wood==3,"wheels turn while stopped or cargo settled prematurely");
            Shot("pallet-"+era);
            Step(handling*.1f);
            Check(booking.Returning && booking.Payload.Grain>0 && dest.Wood==3+timber,"wrong warehouse on first settlement");
            Step(seconds*booking.HandlingFraction*.86f);
            await Frames(10);
            Shot("return-grain-"+era);
            int grain=booking.Payload.Grain;
            float rest=booking.Progress*seconds;
            Step(rest*.18f);
            await CentreOn(link.TravelAt(booking.LinkProgress),ppm*64);
            await Frames(6);
            Check(layer.HasCarrier(booking) && layer.LastWheel!=wheels && layer.PortersDrawn==0,"loaded vehicle did not leave the terminal");
            nav.TrackShipment(booking.Id,link.TravelAt(booking.LinkProgress),ppm*64,app.CalendarDay);
            await Frames(20);
            Shot("enroute-"+era);
            if(era==2)Check(layer.DriversDrawn>0,"no driver on the loaded wagon");
            float spin=layer.LastWheel;
            Step(.05f);
            await Frames(5);
            Check(Math.Abs(layer.LastWheel-spin)>.02f && layer.HasCarrier(booking),"wheels did not advance with shipment");
            await Frames(16);
            Check(nav.MovingShipment==booking.Id && demo.Roads.LocateShipment(booking,out var followed) &&
                TownRoadNetwork.Separation(nav.ChartCentre,followed)<.25f*sink.Scale,"tracking did not keep up with the party");
            Report($"TRACK era={era} tracking={nav.MovingShipment} low roofs={layer.ForegroundRoofs} yields={layer.TrafficYields}");
            nav.Drag(new Vector2(15,0));
            Check(nav.MovingShipment==0,"manual pan did not release moving party");
            if(era==5)
            {
                var doc=app.GetComponentInChildren<UIDocument>();
                var panel=doc.panelSettings;
                var last=panel.targetTexture;
                bool clears=panel.clearColor; Color before=panel.colorClearValue;
                var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
                try
                {
                    panel.targetTexture=target; panel.clearColor=true; panel.colorClearValue=Color.clear;
                    await Frames(10);
                    demo.OpenCityWindow(sink,2);
                    await Frames(26);
                    var ledger=doc.rootVisualElement.Q<VisualElement>("townFreightLedger");
                    var row=ledger.Query<Button>().ToList().FirstOrDefault(q=>q.tooltip?.Contains(booking.LeaderName)==true && q.text.Contains("谷物"));
                    Check(row!=null,"no row for the returning party");
                    var scroll=row.GetFirstAncestorOfType<ScrollView>();
                    if(scroll!=null)
                    {
                        scroll.ScrollTo(row);
                        await Frames(8);
                        Check(scroll.contentViewport.worldBound.Contains(row.worldBound.center),"goods list cannot reveal the returning party");
                    }
                    FlatPlayViewCapture.SavePng(Path.Combine(Folder,"shipment-ledger.png"),cam,target);
                    Press(row);
                    await Frames(45);
                    Check(!demo.IsCityWindowOpen,"freight row not interactive");
                }
                finally
                {
                    panel.targetTexture=last;panel.clearColor=clears;panel.colorClearValue=before;
                    target.Release(); UnityEngine.Object.Destroy(target);
                }
            }
            Step(seconds);
            await Frames(8);
            Check(booking.IsFinished && nav.MovingShipment==0 && !w.OverlandDispatches.Contains(booking) && vs.Grain==2+grain,
                "settlement failed on the final return");
            Report($"FREIGHT PASS {era}: {timber} timber delivered, {grain} grain returned, single vehicle across zoom and unload");
        }

        // Keep the live frame as well as a survey plate of the same camera.
        // Apply the display switches only for the synchronous camera render.
        static void SurveyRoadInk(string label)
        {
            var ground=nav.SurfaceMaterial;
            string[] keys={"_FlatDayNight","_FlatRain","_FlatCloudShadows"};
            var previous=keys.Select(k=>ground.GetFloat(k)).ToArray();
            try
            {
                foreach(string key in keys)ground.SetFloat(key,0f);
                Shot(label+"-daylight");
            }
            finally
            {
                for(int i=0;i<keys.Length;i++)ground.SetFloat(keys[i],previous[i]);
            }
        }

        static async Task CheckLinks()
        {
            var delta=MarketCensus();
            var plans=new Dictionary<int,CityViewResult>();
            int clashes=0;
            foreach(int era in new[]{4,2,5})
            {
                var streets=await PublishMarket(delta,era,plans);
                Shot("delta-"+era);
                SurveyRoadInk("delta-"+era);
                Report($"district joins={demo.Roads.DistrictJoins} inter-province roads={streets.Length}");
                // Distant provincial seats must use built roads. A separate
                // block-to-block seam is only legal when the footprints touch.
                Check(streets.Length==delta.Length-1 && streets.Length>=3,"market missing one or more paid approaches");
                int aligned=0;
                foreach(var s in delta)
                {
                    var plan=plans[s.Key];
                    foreach(var road in demo.Roads.Links)
                        clashes+=RoadContacts(road.Road,s,plan,$"era {era} {road.A.Key}->{road.B.Key}");
                }
                Report($"road/ribbon overlaps through era {era} = {clashes}");
                foreach(var link in streets)
                {
                    foreach(var s in new[]{link.A,link.B})
                    {
                        var plan=plans[s.Key];
                        var point=s.LocalMetres(link.Road.At(s.Key==link.A.Key?0f:1f));
                        var p=new CityPoint(point.x,point.y);
                        var graph=plan.City.Graph;
                        double depth=graph.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail)
                            .Min(e=>CityGeometry.SegmentDistance(p,graph.PA(e),graph.PB(e),out _));
                        Report($"JOIN {s.Key} at {point} offset={depth:F4}m routeLength={link.Road.TotalLength/s.Scale:F2}m trip={link.TripLength/s.Scale:F2}m");
                        Check(point.magnitude>3f && depth<.08,"intercity traffic must meet an actual street at the boundary");
                        if (link==streets[0] || link.BayA.HasValue && link.BayB.HasValue)
                        {
                            var gate=s.Key==link.A.Key?0f:1f;
                            Check(link.TripLength>link.Road.TotalLength+3*s.Scale, "travellers disappeared at the city boundary");
                            var p2=s.LocalMetres(link.TravelAt(gate));
                            Check(graph.Edges.Any(e=>e.Alive && CityGeometry.SegmentDistance(new CityPoint(p2.x,p2.y),
                                graph.PA(e),graph.PB(e),out _) <.08),"cart entered a house instead of the last street");
                        }
                        aligned++;
                    }
                }
                Check(aligned==streets.Length*2,"a projected road is missing a street entrance");
                foreach(var s in delta)
                {
                    var plan=plans[s.Key];
                    var g=plan.City.Graph;
                    var tips=g.Nodes.Where(n=>g.Degree(n.Id)==1 && n.Edges.Any(e=>g.Edges[e].Alive && g.Edges[e].Class>=StreetClass.Arterial)).ToArray();
                    var limits=(ICityGroundLimits)plan.City.Site.Terrain;
                    int wet=0;
                    foreach(var edge in g.Edges)
                    {
                        if(!edge.Alive || edge.Bridge) continue;
                        var a=g.PA(edge); var b=g.PB(edge);
                        int n=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/1.5));
                        for(int k=0;k<=n;k++)
                        {
                            var q=CityPoint.Lerp(a,b,k/(double)n);
                            if(!limits.StopRoad(q.X,q.Y))continue;
                            wet++;
                            if(wet<4) Report($"  blocked {s.Key}/{edge.Class} {q.X:f2},{q.Y:f2} step={k}/{n}");
                            break;
                        }
                    }
                    Check(wet==0,"unbridged street enters excluded ground");
                    var districtFolder=Path.Combine(Folder,"market-"+plan.Era);
                    Directory.CreateDirectory(districtFolder);
                    WriteCase(s,plan,districtFolder);
                    File.WriteAllBytes(Path.Combine(districtFolder,"roads-"+s.Key+".bin"),g.Encode());
                    if(s.Village)SurveyFarmApproach(s,plan);
                    Report($"DELTA {s.Key} {s.Name} era={plan.Era} terminus={tips.Length} blockedStreets={wet} half={CityMapRaster.Extent(plan.City):f1} streets={g.Edges.Count(e=>e.Alive)}");
                }
                if(era!=4)continue;
                var dam=delta[0];
                await CentreOn(dam.Location,72);
                await Frames(110);
                Shot("approach");
                // Hold the existing flat-map option just for this probe. Do not
                // modify the player's saved setting to obtain the detail view.
                var setting=typeof(FlatWorldApp).GetProperty("StreetViewEnabled",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                bool before=app.StreetViewEnabled;
                try
                {
                    setting.SetValue(app,false);
                    var street=streets[0];
                    await CentreOn(street.Road.At(.48f),200);
                    await Frames(46);
                    Check(!demo.InStreets && street.Road.IsPrinted,"wheel exposed wheel tracks on the regional map");
                    Shot("flat-junction");
                    SurveyRoadInk("flat-junction");
                    var surface=(FlatMapRenderer)typeof(FlatWorldApp).GetField("map",
                        System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(app);
                    int covered=0, missing=0;
                    foreach (int tile in street.Construction.Tiles)
                    {
                        if (app.World.Buildings[tile]!=Structure.Road) continue;
                        byte symbol=surface.InfoTexture.GetPixelData<Color32>(0)[tile].b;
                        if (!surface.HasProjectedRoad(tile) || symbol!=FlatMapRenderer.ProjectedRoadCode) missing++;
                        else covered++;
                    }
                    Report($"ROAD SYMBOLS replaced={covered} orphaned={missing} route={street.A.Key}/{street.B.Key}");
                    Check(covered>0 && missing==0,"duplicate terrain stroke under a paid village approach");
                    await CentreOn(dam.Location,72);
                    await Frames(15);
                }
                finally { setting.SetValue(app,before); }
                var strips=demo.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.sharedMaterial && r.sharedMaterial.shader.name.EndsWith("/TownMapRoad")).ToArray();
                Report("LINKS "+string.Join(",",strips.Select(r=>r.name+" / "+r.sharedMaterial.name).Take(32)));
                Check(strips.Length>0 && strips.All(r=>r.sharedMaterial.HasProperty("_CityRoadInk") &&
                    r.sharedMaterial.GetFloat("_CityRoadInk")>.5f), "old dirt links still overlay the map");
            }
            Check(clashes==0,$"Road width crosses {clashes} roofs");
        }

        static async Task Survey()
        {
            var catalogue = new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var towns=catalogue.Sites.Where(s=>!s.Village && s.Scale>0).ToArray();
            Report($"catalogue {towns.Length} seats, {catalogue.Sites.Count} settlements");
            foreach(var s in towns.OrderBy(s=>s.Key))
                Report($"site {s.Key} {s.Name} {s.ArchitectureFamily} {s.Population} {s.Location.Longitude*180/Math.PI:F2} {s.Location.Latitude*180/Math.PI:F2}");
            float angle=Mathf.PI*2/app.World.Width;
            var original=site;
            var samples=towns.GroupBy(s=>s.ArchitectureFamily)
                .Select(g=>g.OrderByDescending(s=>s.Population).First()).OrderByDescending(s=>s.Population)
                .Where(s=>s.Key!=original.Key).Take(15).Prepend(original);
            if(Mode=="Walk" || Mode=="Trees")samples=new[]{original};
            foreach (var s in samples)
            {
                site=s;
                int[] eras=s==original ? new[]{-1,2,3,4,5} : new[]{2};
                if(Mode=="Walk")eras=new[]{4,5};
                if(Mode=="Trees")eras=new[]{5};
                foreach(int era in eras)
                {
                    string id=$"s{s.Key}-e{era}";
                    CityMapLayer.PreviewEra=era;
                    int target=Math.Max(CityViewBuilder.EraOf(s),era);
                    float ppt=angle/s.Scale;
                    nav.BeginTownView(s.Location,Mathf.Max(96,ppt*2.45f),app.CalendarDay);
                    float start=Time.realtimeSinceStartup;
                    while(Time.realtimeSinceStartup-start<15 && !(demo.InStreets && demo.Streets.Site.Key==s.Key &&
                        demo.Streets.Plan.Era==target && demo.Streets.Paved)) await Frames(2);
                    if (!demo.InStreets || demo.Streets.Site.Key!=s.Key || demo.Streets.Plan.Era!=target)
                    {
                        Report($"MISSING {id} {s.Name} at {s.Location.Longitude}, active={demo.Streets?.Site?.Name}, era={demo.Streets?.Plan?.Era}");
                        continue;
                    }
                    await CentreOn(s.Location,Mathf.Max(96,ppt*2.45f));
                    await Frames(10);
                    var layer=demo.Streets;
                    var plan=layer.Plan;
                    var buildings=plan.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                    int occupied=buildings.Count(b=>CityPoint.Distance(b.Centre,plan.City.Site.Centre)<100);
                    var ground=plan.City.Site.Terrain;
                    bool Wet(CityPoint p)=>ground.IsWater(p.X,p.Y)||ground.IsSteep(p.X,p.Y);
                    int flooded=buildings.Count(b=>b.Facility==null && (Wet(b.Centre)||b.Footprint.Any(Wet)));
                    var wall=plan.City.Walls.LastOrDefault(w=>!w.Demolished);
                    double area=wall==null?0:Math.Abs(CityGeometry.SignedArea(wall.Outline));
                    Report($"sample {id} {s.Name} {s.ArchitectureFamily}era={target} core={occupied} total={buildings.Length} water={flooded} " +
                        $"walls={area:F0} lots={plan.Layout.Lots.Count} roads={plan.City.Graph.Edges.Count(e=>e.Alive)} " +
                        $"visible={layer.HousesDrawn} batches={layer.Batches} time={Time.realtimeSinceStartup-start:F2}s");
                    Shot(id);
                    await CentreOn(s.Location,ppt*8.5f);
                    await Wait(()=>layer.ResidentCount>0 && layer.RoutedPaths>0 && Mathf.Abs(layer.Frame.PixelsPerMetre-8.5f)<.1f,"sidewalk crowd "+id,15);
                    await Frames(18);
                    Shot(id+"-streets");
                    Check(flooded==0, "non-wharf building over water");
                    if (Mode=="Trees")
                    {
                        CheckTreeDepth(layer,angle,id);
                        foreach(float ppm in new[]{5.5f,13f,8.5f})
                        {
                            nav.BeginTownView(s.Location,ppt*ppm,app.CalendarDay);
                            await Frames(14);
                            var plumb=layer.Frame.Screen(layer.Frame.Centre+Vector3.up*10)-layer.Frame.Screen(layer.Frame.Centre);
                            Report($"vertical {ppm:F1}px/m horizontal={plumb.x:F3}px");
                            Check(Mathf.Abs(plumb.x)<.05f,"upright lost on zoom");
                            Shot(id+"-zoom-"+Mathf.RoundToInt(ppm*10));
                        }
                    }
                    else if (target>=4) await CheckFootfalls(layer,angle,id);
                }
            }
            site=original;
        }

        // Separate application-frame cadence from the street CPU budget.
        // No readbacks, screenshots, test inputs or per-frame logging during sampling.
        static async Task MeasureStreetLife()
        {
            app.SetFieldSaveTestPause(true);
            var sample=CensusStreets(3);
            float angle=Mathf.PI*2/app.World.Width;
            int mid=0,visible=0,close=0,all=0;
            foreach(var era in new[]{2,5})
            foreach(var district in sample)
            {
                CityMapLayer.PreviewEra=era;
                site=district;
                int id=site.Key;
                double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=midday-Math.Floor(midday);
                foreach(float ppm in new[]{5f,16f,38f})
                {
                    await CentreOn(site.Location,angle/site.Scale*ppm);
                    await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                        demo.Streets.Plan.Era==era && demo.Streets.ResidentCount>0,"crowd "+site.Name,60);
                    await Frames(53);
                    var street=demo.Streets;
                    int low=int.MaxValue,high=0,hits=0,total=0,seen=0,walking=0;
                    double sum=0; long bytes=0;
                    float[] ms=new float[180];
                    for(int i=0;i<ms.Length;i++)
                    {
                        long before=GC.GetAllocatedBytesForCurrentThread(),start=System.Diagnostics.Stopwatch.GetTimestamp();
                        street.Tick(nav,demo.CityMaps,site,angle,.13f,street.Town,.13f);
                        ms[i]=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency);
                        if(i>=30)bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                        if(i%30==0)await Frames(1);
                        if(i%5!=0)continue;
                        var list=street.Residents;
                        int current=0;
                        for(int j=0;j<list.Count;j++)
                        {
                            var a=list[j];
                            if(!a.Drawn || a.AtWork!=null || a.AtCourt) continue;
                            var p=street.Frame.Screen(a.Feet+Vector3.up*.8f);
                            if(!street.Frame.Viewport.Contains(p))continue;
                            current++;
                            if(a.Motion==TownStreetMotion.Walk)walking++;
                            for(int k=0;k<j;k++)
                            {
                                var b=list[k];
                                if(b.Drawn && b.AtWork==null && !b.AtCourt && (a.Feet-b.Feet).sqrMagnitude<.38f*.38f)
                                {hits++;break;}
                            }
                        }
                        low=Math.Min(low,current);high=Math.Max(high,current);
                        sum+=current;seen++;total+=current;
                    }
                    Array.Sort(ms);
                    Report($"CROWD site={id} E{era} ppm={ppm} pop={site.Population} night={street.Town.IsNight} residents={street.ResidentCount} mean={sum/seen:F1} low={low} high={high} walk={walking}/{total} close={hits} tick={ms[90]:F3}/{ms[171]:F3}ms alloc={bytes/150}");
                    if(ppm==38 || ppm==16)Shot($"life-{id}-e{era}-{ppm}");
                    if(ppm==38 && !street.Town.IsNight)
                    {
                        mid++;visible+=total/seen;
                    }
                    close+=hits;all+=total;
                    Check(street.ResidentCount<=240 && street.RoutedPaths<=22,"resident budget failed");
                    Check(total>0 && hits<.10f*total && walking>total*.55f,"empty, jammed or overlapping local street");
                    Check(bytes==0,"street tick allocated during steady crowd simulation");
                }
            }
            Report($"DENSITY crowded samples={mid} screen mean={visible/(float)Math.Max(mid,1):F1} encounters too close={close}/{all} ({100f*close/Math.Max(all,1):F2}%)");
            Check(mid>=2 && visible>=mid*10 && close<.04f*all,"street density or pedestrian overlap");
        }

        // Open the production UI with pointer events, never by invoking a private
        // button callback. All experimental people live only in this test player.
        static void Press(VisualElement control)
        {
            Check(control!=null && control.panel!=null && control.resolvedStyle.display!=DisplayStyle.None,"missing control "+control?.name);
            var where=control.worldBound.center;
            var target=control.panel.Pick(where);
            if(target!=control && (target==null || !control.Contains(target)))
            {
                for(var element=target;element!=null;element=element.parent)
                    Report($"HIT {element.GetType().Name}#{element.name} [{string.Join(" ",element.GetClasses())}] {element.worldBound}");
                Check(false,control.name+" intercepted by "+target?.name+" at "+where);
            }
            using var down=PointerDownEvent.GetPooled(new Event{type=EventType.MouseDown,button=0,mousePosition=where});
            down.target=target; target.SendEvent(down);
            using var up=PointerUpEvent.GetPooled(new Event{type=EventType.MouseUp,button=0,mousePosition=where});
            up.target=target; target.SendEvent(up);
        }

        static async Task CheckPeople(VisualElement root,float ppt)
        {
            var w=demo.Empire;
            var here=site.City;
            var save=app.GetType().GetField("paused",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            save.SetValue(app,true);
            var king=here.Realm.Ruler;
            Check(here.Realm.Capital==here && w.Lives.IsPresent(king,here),"missing sovereign in opening capital");
            Report($"opening lives={w.Lives.Count} king={king.Name}/{king.Id} city={here.Name}");
            Check(w.Lives.For(king)?.Has(EC.LifeRole.Ruler)==true,"opening ruler is unrecorded");
            king.BirthMonth=w.Month-54*12;
            var kin=EC.WorldOps.Birth(w,"阿蒙",EC.Sex.Male,king.Clan,here,king,null,21);
            var teacher=EC.WorldOps.Birth(w,"安妮",EC.Sex.Female,EC.WorldOps.NewClan(w,"舒"),here,null,null,29);
            var visitor=EC.WorldOps.Birth(w,"阿努",EC.Sex.Male,EC.WorldOps.NewClan(w,"罗"),here,null,null,25);
            var child=EC.WorldOps.Birth(w,"荷",EC.Sex.Female,king.Clan,here,king,null,9);
            w.AW3.Schools.SpawnedCanonicalMasters["probe-teacher"]=teacher.Id;
            w.Lives.Refresh();
            Check(w.Lives.BeginAdventure(visitor) && w.Lives.Meet(teacher,visitor),"encounter in a real settlement");
            var appearance=w.Lives.Appearance(visitor);
            var doc=app.GetComponentInChildren<UIDocument>();
            var panel=doc.panelSettings;
            var last=panel.targetTexture;
            bool clears=panel.clearColor; Color before=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                panel.targetTexture=target; panel.clearColor=true; panel.colorClearValue=Color.clear;
                void Ui(string name) => FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target);
                await Frames(12);
                demo.OpenCityWindow(site);
                await Frames(24);
                Press(root.Q<Button>("townCityTab4"));
                await Frames(18);
                Ui("city-directory");
                var rows=root.Q<VisualElement>("townRegisterRows");
                int count=rows.childCount;
                Report("register entries first page="+count);
                Check(count>=5,"missing present people");
                Press(rows.Q<Button>("townRegisterPerson"+king.Id));
                await Frames(18);
                var window=root.Q<VisualElement>("townPersonWindow");
                Check(demo.Inspected.Id==king.Id && demo.TryReadPerson(out var card) && card.MayReadGenealogy,"king's page not readable");
                Ui("sovereign");
                var visit=window.Q<Button>("townVisitResident");
                Check(visit!=null && visit.resolvedStyle.display!=DisplayStyle.None && visit.text.Contains("宫"),
                    "the sovereign's city record has no palace visit");
                // A visit no longer enables cutaways without consent.
                demo.Streets.SetInteriorMode(2);
                Press(visit);
                await Wait(()=>demo.InStreets && demo.Streets.RoomResident?.Record==king && demo.Streets.RoomResident.Drawn,
                    "governor register did not reach a live royal audience");
                await Frames(22);
                Check(demo.Inspected.Id==king.Id && demo.Streets.OpenRoom?.Kind==CityBuildingKind.Palace &&
                    demo.Streets.Residents.All(r=>r.Record!=king),"palace visit lost identity or duplicated the ruler");
                Report($"AUDIENCE ruler={king.Id} record and model matched, ppm={demo.Streets.Frame.PixelsPerMetre:F2}");
                var tag=root.Q<Label>("townSelectedResident");
                Check(tag!=null && tag.resolvedStyle.display!=DisplayStyle.None &&
                    tag.worldBound.xMax+8<window.worldBound.xMin && tag.worldBound.yMin>60,
                    "king's name lost behind the register or the top bar");
                Report($"VISIT pin right={tag.worldBound.xMax:F1} register left={window.worldBound.xMin:F1}");
                Ui("meet-ruler");
                demo.Streets.CloseRoom();
                Press(window.Q<Button>("townPersonGenealogy"));
                await Frames(12);
                Check(window.Q<Label>("townPersonTree").text.Contains(kin.Name),"son missing in real genealogy");
                Ui("family");
                Press(window.Q<Button>("townRelation"+kin.Id));
                await Frames(14);
                Check(demo.Inspected.Id==kin.Id && demo.TryReadPerson(out var son) && son.Record==kin,"cannot follow relation");
                Press(window.Q<Button>("townPersonBiography"));
                await Frames(12);
                Check(window.Q<Label>("townPersonHistory").resolvedStyle.display!=DisplayStyle.None,"biography hidden");
                Ui("heir-record");
                Press(window.Q<Button>("townRegisterBack"));
                await Frames(14);
                Check(demo.Inspected.Id==king.Id,"lost previous record");
                Press(window.Q<Button>("townRegisterBack"));
                await Frames(14);
                Check(demo.CityWindowSite==site && rows.resolvedStyle.display!=DisplayStyle.None,"back to city roster");
                demo.CloseCityWindow();
                await Frames(10);
            }
            finally
            {
                panel.targetTexture=last;panel.clearColor=clears;panel.colorClearValue=before;
                target.Release(); UnityEngine.Object.Destroy(target);
            }
            double lunch=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=lunch-Math.Floor(lunch);
            nav.BeginTownView(site.Location,ppt*6f,app.CalendarDay);
            await Wait(()=>demo.InStreets && demo.Streets.ResidentCount>0,"recorded walkers");
            await Frames(16);
            var layer=demo.Streets;
            TownCrowdResident At(EC.Person who)=>layer.Residents.SingleOrDefault(x=>x.Record==who);
            var a=At(teacher);var b=At(visitor);
            Check(a!=null && b!=null && At(kin)!=null && At(child)?.AgeClass==1 && At(king)==null,"street register must include priority adults and children, no duplicate sovereign");
            Check(a.Route==b.Route,"acquaintances assigned unrelated streets");
            float nearest=1000;
            int meetings=0;
            for(int f=0;f<360;f++)
            {
                float t=f*.25f;
                a.ComputeScheduledState(t,out var s1,out var l1,out _,out bool idle1);
                b.ComputeScheduledState(t,out var s2,out var l2,out _,out bool idle2);
                if(!idle1 || !idle2)continue;
                a.Route.SampleLocal(s1,l1,out var p1,out _,out _);
                b.Route.SampleLocal(s2,l2,out var p2,out _,out _);
                float gap=Vector2.Distance(p1,p2);
                if(gap>.55f && gap<1.65f){meetings++;nearest=Mathf.Min(nearest,gap);}
            }
            Report($"meeting frames={meetings} closest={nearest:F2}m youth={At(child).AgeClass} visitor={visitor.Id} style={b.Style}");
            Check(meetings>=5,"acquaintances never talk");
            Shot("street-visitors");
            demo.InspectRecord(visitor.Id);
            await Frames(16);
            var seek=root.Q<Button>("townVisitResident");
            Check(seek!=null && seek.resolvedStyle.display!=DisplayStyle.None && seek.text.Contains("寻"),
                "the resident's street visit is unavailable");
            void ReportSeek(string phase)
            {
                var visitorBody=At(visitor);
                var centre=new Vector2(layer.Frame.Centre.x,layer.Frame.Centre.z);
                float gap=visitorBody==null?float.NaN:Vector2.Distance(visitorBody.Position,centre);
                Report($"SEEK {phase} frame={Time.frameCount} time={Time.unscaledTime:F3} selected={demo.Inspected.Id}/{visitor.Id} drawn={visitorBody?.Drawn} record={visitorBody?.Record==visitor} model={visitorBody==b} style={visitorBody?.Style}/{b.Style} position={visitorBody?.Position} feet={visitorBody?.Feet} centre={centre} gap={gap:F3}m ppm={layer.Frame.PixelsPerMetre:F2} parties={demo.Roads.VisibleHouseholds} travellers={layer.TravellersDrawn}");
            }
            ReportSeek("before");
            Press(seek);
            await Wait(()=>At(visitor)?.Drawn==true && layer.Frame.PixelsPerMetre>20,"visit a resident at their street location");
            ReportSeek("zoom");
            await Frames(14);
            var found=At(visitor);
            ReportSeek("settled");
            Check(found.Drawn && found.Record==visitor && found.Style==b.Style && demo.Inspected.Id==visitor.Id &&
                Vector2.Distance(found.Position,new Vector2(layer.Frame.Centre.x,layer.Frame.Centre.z))<4,"visitor was replaced or the camera went to the wrong feet");
            Report($"SEEK resident={found.Record.Id} offset={Vector2.Distance(found.Position,new Vector2(layer.Frame.Centre.x,layer.Frame.Centre.z)):F2} m");
            Shot("meet-wanderer");
            demo.ClosePerson();
            await CentreOn(site.Location,ppt*6f);
            await Frames(10);
            int talks=0;
            for (int tick=0;tick<240;tick++)
            {
                a.ComputeScheduledState(tick*.1f,out _,out _,out _,out _);
                b.ComputeScheduledState(tick*.1f,out _,out _,out _,out _);
                if(a.Conversing && b.Conversing && a.Craft!=LabourCycle.None && b.Craft!=LabourCycle.None)
                    talks++;
            }
            Check(talks>5,"recorded neighbours only stand rigidly when conversing");
            Check(a.Route.ConversationSpot(out float spot),"dialogue missing a pavement");
            a.Route.SampleLocal(spot,0,out var meeting,out _,out _);
            await CentreOn(site.Offset(meeting),ppt*69);
            await Frames(17);
            layer=demo.Streets;
            int peopleShots=0;
            for(int tick=0;tick<228 && peopleShots<2;tick++)
            {
                layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.11f,layer.Town,.11f);
                a=At(teacher);b=At(visitor);
                if(a is not {Conversing:true,Drawn:true} || b is not {Conversing:true,Drawn:true})continue;
                float t=Mathf.Repeat(a.ConversationClock,6.4f);
                if(Mathf.Abs(t-(peopleShots==0?1.45f:4.65f))>.09f)continue;
                Check(Mathf.Abs(Mathf.Abs(a.ConversationClock-b.ConversationClock)-3.2f)<.002f &&
                    a.Craft==LabourCycle.Converse && b.Craft==LabourCycle.Converse,"conversation timing out of step");
                int poses=layer.GearPieces;
                await Frames(2);
                Shot(peopleShots==0?"greeting":"answer");
                Report($"DIALOGUE phase={t:F2} gap={Vector2.Distance(a.Position,b.Position):F2}m attachments={poses}");
                peopleShots++;
            }
            Check(peopleShots==2,"street pair did not take turns");
            await CentreOn(site.Location,ppt*6f);
            await Frames(10);
            var other=w.Cities.FirstOrDefault(c=>c.Alive && c!=here && w.Lives.Travel(visitor,c));
            Check(other!=null,"test destination unreachable");
            await Frames(10);
            Check(At(visitor)==null && !w.Lives.IsPresent(visitor,other),"traveller on two streets");
            Check(demo.Roads.TryJourney(visitor.Id,.25f,out var quarter) && demo.Roads.TryJourney(visitor.Id,.5f,out _),
                "expedition missing a surveyed route");
            demo.Roads.TryJourney(visitor.Id,.5f,out var middle);
            Check(TownRoadNetwork.Separation(quarter,middle)>1e-6,"calendar does not move travellers");
            await CentreOn(middle,90);
            await Frames(20);
            var flight=w.Lives.For(visitor);
            var half=(flight.Departure+flight.Arrival)*.5;
            var roadNet=demo.Roads;
            roadNet.DrawHouseholds(w,nav,cam,middle,1,half,true,null);
            var marker=roadNet.JourneyMarker(visitor.Id);
            Check(marker && marker.gameObject.activeInHierarchy,"no visible person on the route");
            var pixel=(Vector2)cam.WorldToScreenPoint(marker.position);
            Report($"meeting a traveller pixel={pixel} date={half:F2}");
            Check(roadNet.HitHousehold(cam,pixel)==visitor.Id,"map traveller cannot be selected");
            Shot("family-migration");
            demo.InspectRecord(visitor.Id);
            await Frames(10);
            Check(demo.TryReadPerson(out var onRoad) && onRoad.Activity.Contains(other.Name),"traveller card missing the destination");
            Check(seek.resolvedStyle.display==DisplayStyle.None,"in-transit resident can still be visited in town");
            var follow=root.Q<Button>("townPersonLocate");
            Check(follow!=null && follow.resolvedStyle.display!=DisplayStyle.None && follow.text.Contains(other.Name),
                "cannot follow an active recorded household from their profile");
            Press(follow);
            await Frames(70);
            var travelTime=roadNet.CurrentMapMonth(w,app.CalendarDay);
            Check(nav.MovingResident==visitor.Id && nav.MovingShipment==0 &&
                demo.Roads.TryJourney(visitor.Id,(float)((travelTime-flight.Departure)/(flight.Arrival-flight.Departure)),out var expected) &&
                TownRoadNetwork.Separation(nav.ChartCentre,expected)<.3f*site.Scale,"camera did not follow the saved person");
            Report($"TRACKPERSON target={other.Name} command={follow.text}");
            Check(follow.text.Contains("停止跟随"),"missing follow release");
            Press(follow);
            await Frames(14);
            Check(!nav.TrackingParty,"toggle did not release family tracking");
            Press(follow);
            await Frames(12);
            nav.Drag(new Vector2(41,0));
            Check(!nav.TrackingParty,"manual pan cannot leave person tracking");
            demo.ClosePerson();
            var bytes=EC.EmpireSave.Encode(w);
            var loaded=EC.EmpireSave.Decode(bytes,w.Map);
            var rebound=loaded.People[visitor.Id];
            Check(loaded.Lives.InTransit(rebound) && loaded.Lives.Appearance(rebound)==appearance,"readback lost moving figure");
            w.Activate();
            Report("journey "+EC.PersonRegister.Where(w,visitor)+" saved="+bytes.Length);
            // Use the same calendar seams as the campaign to visit successive
            // months in this QA world. Both parties remain the original records.
            int beforeJourney=w.Month;
            w.Month=flight.Arrival;
            w.Lives.Refresh();
            Check(w.Lives.IsPresent(visitor,other) && w.Lives.Appearance(visitor)==appearance,"arrival changed identity");
            var backward=new EC.AW3ScholarRoute(w,other.Tile,here.Tile,EC.AW3TravelTransportMode.FootRetinue);
            backward.Step(1024);
            Report($"RETRACE from={other.Id}/{other.Tile} to={here.Id}/{here.Tile} reverse={backward.Tiles?.Length} complete={backward.Finished} forward={w.Lives.Route(here,other).Length} role={w.Lives.For(visitor).Roles} health={visitor.Health} city={visitor.City.Id} lead={visitor.IsCityLeader()}");
            Check(w.Lives.Travel(visitor,here),"return through a safe route");
            w.Month=flight.Arrival;
            w.Lives.Refresh();
            Check(w.Lives.Meet(teacher,visitor) && !w.Lives.TryMarry(teacher,visitor),"relationship advanced too fast");
            w.Month++;
            Check(w.Lives.Meet(teacher,visitor) && w.Lives.TryMarry(teacher,visitor) &&
                w.Lives.ExpectChild(teacher,visitor),"historical scholar and visiting adventurer could not form a household");
            int birth=w.Lives.For(teacher).Expected;
            w.Month=birth-1;
            w.Lives.Refresh();
            Check(teacher.Children.Count==0,"early birth");
            w.Month=birth;
            w.Lives.Refresh();
            var baby=teacher.Children.Single();
            Check(baby.Mother==teacher && baby.Father==visitor && visitor.Children.Contains(baby) &&
                w.Lives.Travel(visitor,other) && w.Lives.For(baby).Guide==visitor.Id,"family did not migrate as one party");
            var group=new List<EC.HouseholdJourney>();
            w.Lives.CollectJourneys(group);
            Check(group.Single(g=>g.Leader==visitor.Id).Count==3,"family party lost a dependent");
            // Align the terrain and household dates during this accelerated
            // fixture, then follow the party partway down its actual road.
            app.World.Day+=(w.Month-beforeJourney+.42)*EC.EmpireRunner.DaysPerMonth;
            demo.InspectRecord(teacher.Id);
            await Frames(18);
            Press(follow);
            await Frames(38);
            Check(nav.MovingResident==teacher.Id && w.Lives.For(teacher).Guide==visitor.Id,"selected spouse did not follow the guide");
            var tripSave=EC.EmpireSave.Encode(w);
            var reload=EC.EmpireSave.Decode(tripSave,w.Map);
            Check(reload.People[teacher.Id].Spouse==reload.People[visitor.Id] &&
                reload.People[baby.Id].Mother==reload.People[teacher.Id] && reload.Lives.For(reload.People[baby.Id]).Guide==visitor.Id,
                "saved household members no longer related");
            w.Activate();
            Report($"FAMILY guide={visitor.Id} spouse={teacher.Id} child={baby.Id} born={birth} next={other.Name} saved={tripSave.Length}");
            var screen=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                panel.targetTexture=screen;panel.clearColor=true;panel.colorClearValue=Color.clear;
                await Frames(12);
                FlatPlayViewCapture.SavePng(Path.Combine(Folder,"follow-household.png"),cam,screen);
                app.World.Day+=(flight.Arrival-w.Month-.42)*EC.EmpireRunner.DaysPerMonth;
                w.Month=flight.Arrival;
                w.Lives.Refresh();
                await Frames(65);
                Check(!nav.TrackingParty && new[]{teacher,visitor,baby}.All(p=>w.Lives.IsPresent(p,other)),
                    "tracking did not terminate at the household's new residence");
                Check(follow.text.Contains(other.Name) && !follow.text.Contains("行旅"),"profile still describes a past trip");
                Press(root.Q<Button>("townPersonBiography"));
                await Frames(12);
                FlatPlayViewCapture.SavePng(Path.Combine(Folder,"family-arrival.png"),cam,screen);
                Report($"ARRIVED all 3 in {other.Name}, tracking released, location={follow.text}");
                demo.InspectRecord(baby.Id);
                await Frames(18);
                Check(seek.resolvedStyle.display==DisplayStyle.None,"infant assigned an independent street route");
            }
            finally
            {
                panel.targetTexture=last;panel.clearColor=clears;panel.colorClearValue=before;
                screen.Release();UnityEngine.Object.Destroy(screen);
            }
            demo.ClosePerson();
            await CentreOn(site.Location,ppt*6f);
            await Wait(()=>demo.InStreets && demo.Streets.ResidentCount>0,"return to seat");
            layer=demo.Streets;
            EC.WorldOps.Death(w,kin);
            demo.InspectRecord(kin.Id);
            await Frames(15);
            Check(demo.TryReadPerson(out var archive) && !archive.Record.Alive && archive.MayReadGenealogy && At(kin)==null,"death without archive");
            Check(seek.resolvedStyle.display==DisplayStyle.None,"deceased person still has a visit command");
            Report("deceased relative remains readable without a street body");
            demo.ClosePerson();
        }

        // Fixed-step review footage, never used for performance measurements.
        // Advance one frame between captures so presentation and skinning also update.
        static async Task RecordReel()
        {
            app.SetFieldSaveTestPause(true);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            const float dt=1f/24;
            float angle=Mathf.PI*2/app.World.Width, ppt=angle/site.Scale;
            int w=cam.pixelWidth,h=cam.pixelHeight,number=0;
            string dest=Path.Combine(Folder,"frames");
            Directory.CreateDirectory(dest);
            var output=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false,false);
            var capture=Time.captureDeltaTime;
            Time.captureDeltaTime=dt;
            async Task Enter(int era)
            {
                await CentreOn(site.Location,70);
                CityMapLayer.PreviewEra=era;
                await Frames(18);
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                    demo.Streets.Plan?.Era==era && demo.Streets.ResidentCount>0,"street plan "+era,70);
                await Frames(100);
            }
            void Step(float delta)
            {
                var view=demo.Streets;
                view.Tick(nav,demo.CityMaps,site,angle,delta,view.Town,delta);
            }
            async Task Clip(string label,int count)
            {
                await Frames(10);
                Report($"SHOT {label} from={number} frames={count} city={site.Key} era={demo.Streets.Plan.Era} ppm={demo.Streets.Frame.PixelsPerMetre:F2} size={w}x{h}");
                for(int i=0;i<count;i++)
                {
                    await Frames(1);
                    Step(dt);
                    var old=cam.targetTexture;
                    var active=RenderTexture.active;
                    try
                    {
                        cam.targetTexture=output;
                        cam.Render();
                        RenderTexture.active=output;
                        pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                        pixels.Apply(false);
                        File.WriteAllBytes(Path.Combine(dest,(number++).ToString("D4")+".jpg"),pixels.EncodeToJPG(97));
                    }
                    finally
                    {
                        cam.targetTexture=old;
                        RenderTexture.active=active;
                    }
                }
            }
            try
            {
                await Enter(2);
                var layer=demo.Streets;
                await CentreOn(site.Location,ppt*14);
                await Clip("streets",72);
                var walkers=layer.Residents.Where(r=>r.Drawn && r.Age>=18 && !r.AtCourt && r.AtWork==null).ToList();
                Check(walkers.Count>0,"no pedestrian street");
                Vector2 hub=walkers.OrderByDescending(a=>walkers.Count(b=>(b.Position-a.Position).sqrMagnitude<130)).First().Position;
                await CentreOn(site.Offset(hub),ppt*50);
                await Clip("pedestrians",120);
                var seat=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings).First(b=>b.Kind==CityBuildingKind.Palace);
                await CentreOn(site.Offset(new Vector2((float)seat.Centre.X,(float)seat.Centre.Y)),ppt*26);
                layer.ToggleRoom(seat);
                await Wait(()=>layer.RoomResident?.Drawn==true,"audience",15);
                var at=layer.RoomResident.Feet;
                await CentreOn(site.Offset(new Vector2(at.x,at.z)),ppt*60);
                await Clip("audience",96);
                layer.CloseRoom();
                EC.CityPopulationSystem.Get(site.City).herd=12.8f;
                await Enter(1);
                await Wait(()=>demo.Streets.HasFold,"herd",20);
                await CentreOn(site.Offset(demo.Streets.FoldCentre),ppt*57);
                await Clip("pasture",168);
                EC.CityPopulationSystem.Get(site.City).herd=0;
                await Enter(5);
                var bus=demo.Streets.Riders.First(x=>x.Bus);
                for(int i=0;i<1300 && bus.Wait<=0;i++)
                {
                    Step(.1f);
                    if(i%40==0)await Frames(1);
                }
                Check(bus.Wait>0,"public transport has not arrived");
                await CentreOn(site.Offset(bus.At),ppt*33);
                float before=bus.Odometer;
                await Clip("boarding",168);
                Report($"Passenger service advanced {bus.Odometer-before:F2}m");
                Check(bus.Odometer>before && number==624,"reel incomplete");
            }
            finally
            {
                Time.captureDeltaTime=capture;
                RenderTexture.ReleaseTemporary(output);
                UnityEngine.Object.Destroy(pixels);
            }
        }

        static void CheckProjectedNorth()
        {
            float worst=0;
            int count=0;
            foreach (double lat in new[]{-1.54,-1.1,-.1,.75,1.49})
            foreach (double lon in new[]{-3.1415,0,3.14})
            {
                var chart=new PlanetLocalProjection(new PlanetLocation(lon,lat));
                chart.AlignEast(chart.Frame.East*.78+chart.Frame.North*.62);
                for (int ix=-8;ix<=8;ix++) for (int iy=-8;iy<=8;iy++)
                {
                    var v=chart.LocalExp(ix*.17,iy*.17,1);
                    var where=PlanetCoordinateSystem.FromWorld(v,default,1);
                    var geo=PlanetCoordinateSystem.LocalFrame(where,default,1);
                    var a=chart.LocalLog(geo.Up+geo.North*.0001,1);
                    var b=chart.LocalLog(geo.Up-geo.North*.0001,1);
                    var reference=new Vector2((float)(a.X-b.X),(float)(a.Y-b.Y)).normalized;
                    var actual=FlatScrollNavigator.ChartNorth(geo,chart.Frame).normalized;
                    worst=Mathf.Max(worst,(actual-reference).magnitude);
                    count++;
                }
            }
            Check(worst<.000002f,"spherical north changed at polar or chart-seam locations");
            Report($"PROJECTED NORTH {count} centres, poles and date line, maximum unit error={worst:E3}");
        }

        // Optional suites live beside this file. The ordinary probe can also
        // be copied on its own into a disposable project.
        static partial void TryAdditionalSuite(string name,ref Task test);

        static async Task Observe()
        {
            int code = 1;
            Application.logMessageReceived += OnLog;
            try
            {
                Report($"{Application.unityVersion} {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
                if(Mode=="TraceEntry" || Mode=="StreetEntry" || Mode=="Amenities" || Mode=="Housing" || Mode=="AddressChronicle" || Mode=="UrbanWorks" || Mode=="WallHands" ||
                    Mode=="Play" || Mode=="World" || Mode=="Bench" || Mode=="Drive" || Mode=="TraceDrive" || Mode=="Junctions" || Mode=="Crowd" || Mode=="Planting" || Mode=="CrossTown" || Mode=="Verge" || Mode=="Stream" || Mode=="Rain" || Mode=="StreetRain")
                {
                    var ui=UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()?.GetComponentInChildren<UIDocument>();
                    ui?.rootVisualElement.RegisterCallback<WheelEvent>(e=>e.StopImmediatePropagation(),TrickleDown.TrickleDown);
                }
                if (Mode=="Outposts")
                {
                    TownDevelopmentRegression.Run();
                    Report("PASS independent district construction and reload");
                    code=0;
                    return;
                }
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
                Task extra=null;
                TryAdditionalSuite(Mode,ref extra);
                if (extra!=null) { await extra; Report("PASS"); code=0; return; }
                if (Mode=="RiverStart")
                {
                    await CheckRiverArrival(); Report("PASS"); code=0; return;
                }
                if (Mode=="Reel")
                {
                    await RecordReel(); Report("PASS"); code=0; return;
                }
                if (Mode=="DistrictEnvelope") { await CheckDistrictEnvelope(); Report("PASS"); code=0; return; }
                if (Mode=="DistrictAtlas") { await CheckDistrictAtlas(); Report("PASS"); code=0; return; }
                if (Mode=="DistrictCampaign") { await CheckDistrictCampaign(); Report("PASS"); code=0; return; }
                if (Mode=="NearSurface")
                {
                    await NearSurfaceLodAndDepthChecks(); Report("PASS"); code=0; return;
                }
                if (Mode=="Drape")
                {
                    await CheckDrape(); Report("PASS"); code=0; return;
                }
                if (Mode=="MarketLane") { CheckMarketLane(); Report("PASS"); code=0; return; }
                if (Mode=="Regional" || Mode=="RuralSurvey")
                {
                    await SurveyRegionalRoads(); Report("PASS"); code=0; return;
                }
                if (Mode=="Bridges")
                {
                    await CheckBridges(); Report("PASS"); code=0;return;
                }
                if (Mode=="Shops")
                {
                    await CheckShoppingStreets(); Report("PASS");code=0;return;
                }
                if (Mode=="Roof")
                {
                    CheckPalaceModel();
                    await CheckRoofForms(); Report("PASS");code=0;return;
                }
                if (Mode=="Rail")
                {
                    await CheckRail(); Report("PASS");code=0;return;
                }
                if (Mode=="Services")
                {
                    await SurveyServices(); Report("PASS"); code=0;return;
                }
                if (Mode=="Transit")
                {
                    await CheckTransit(); Report("PASS"); code=0;return;
                }
                if (Mode=="Meadow")
                {
                    CheckProjectedNorth();
                    await CheckGreen(); Report("PASS"); code=0;return;
                }
                if (Mode=="Fold")
                {
                    await CheckFold(); Report("PASS"); code=0;return;
                }
                if (Mode=="GateFlags" || Mode=="GateFilm" || Mode=="GateAnnex") { await CheckGateFlags(); Report("PASS"); code=0;return; }
                if (Mode=="GateDuty")
                {
                    await CheckGateDuty(); Report("PASS"); code=0;return;
                }
                if (Mode=="FacilityWorks") { await CheckFacilityWorks(); Report("PASS"); code=0; return; }
                if (Mode=="TraceEntry" || Mode=="StreetEntry" || Mode=="Amenities") { await CheckStreetEntry(); Report("PASS"); code=0; return; }
                if (Mode=="CivicSurvey") { await CheckCivicSurvey(); Report("PASS"); code=0; return; }
                if (Mode=="UrbanWorks" || Mode=="Housing" || Mode=="AddressChronicle" || Mode=="WallHands")
                { await CheckUrbanWorks(); Report("PASS"); code=0; return; }
                if (Mode=="PaidWorks") { CheckPaidWorks(); Report("PASS"); code=0; return; }
                if (Mode=="BuildingCrews")
                {
                    await CheckBuildingCrews(); Report("PASS"); code=0;return;
                }
                if (Mode=="Building")
                {
                    await CheckBuilders(); Report("PASS"); code=0;return;
                }
                if (Mode=="Labour")
                {
                    await CheckLabour(); Report("PASS"); code=0;return;
                }
                if (Mode=="Freight")
                {
                    await CheckFreight(); Report("PASS"); code=0;return;
                }
                if (Mode=="Links")
                {
                    await CheckLinks(); Report("PASS"); code=0;return;
                }
                if (Mode=="Density")
                {
                    await MeasureStreetLife(); Report("PASS");code=0;return;
                }
                if (Mode=="Bench" || Mode=="Drive" || Mode=="TraceDrive")
                {
                    await Measure(); Report("PASS"); code=0; return;
                }
                if (Mode=="World" || Mode=="Walk" || Mode=="Trees")
                {
                    await Survey();
                    Report("PASS");
                    code=0;
                    return;
                }
                CityMapLayer.PreviewEra = 2;
                nav.BeginTownView(site.Location, RegionalZoom(70), app.CalendarDay);
                await Wait(() => demo.CityMaps != null && demo.CityMaps.HasNear(site.Key) && !nav.UsingShaderPreview, "first plan");
                await Frames(12);
                var plan = demo.CityMaps.StreetPlan(site.Key);
                Check(plan?.City != null && plan.Layout != null, "No committed layout at near zoom");
                Report($"plan {plan.Era}, {plan.City.Graph.Nodes.Count} nodes, {plan.City.Graph.Edges.Count(e=>e.Alive)} roads, " +
                    $"{plan.Layout.Lots.Sum(l=>l.Buildings.Count)} lots, {plan.City.Walls.Count(w=>!w.Demolished)} walls, {plan.City.Walls.Sum(w=>w.Gates.Count)} gates.");
                Shot("overview");
                nav.BeginTownView(site.Location, RegionalZoom(87), app.CalendarDay);
                await Frames(16);
                Shot("map");
                Check(ReferenceEquals(plan, demo.CityMaps.StreetPlan(site.Key)), "Zoom rebuilt the city");
                if (Mode != "Baseline")
                {
                    float ppt = 1f / CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width) * nav.PixelsPerTile;
                    Report($"tile span={ppt:F2}m, actual worker metre={site.Scale*app.World.Width/(Mathf.PI*2):F5} tiles");
                    if (Mode=="People")
                    {
                        await CheckPeople(root,ppt); Report("PASS"); code=0; return;
                    }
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
                        if(resolution>=5 && resolution<=15)
                        {
                            Report($"yards drawn={layer.YardsDrawn} trees={layer.YardTreesDrawn}");
                            Check(layer.YardsDrawn>0,"missing household details");
                        }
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
                        var originalSun=ground.GetVector("_FlatSun");
                        var sky=city.Frame.Radial;
                        var clock=city.Town.GameDay;
                        var stage=city.Town.NightStageOverride;
                        try
                        {
                            double evening=System.Math.Floor(clock)+.84-site.Location.Longitude/(System.Math.PI*2);
                            ground.SetFloat("_FlatDayNight",1);
                            city.Town.NightStageOverride=(int)TownNightStage.OilLamps;
                            city.Town.SampleNightWatch(evening,-sky);
                            ground.SetVector("_FlatSun",-sky);
                            int Difference(string name)
                            {
                                void TickLamps()=>city.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,0);
                                city.SkipWindowLight=true;
                                TickLamps();
                                var dark=Shot(name+"-unlit",true);
                                city.SkipWindowLight=false;
                                TickLamps();
                                var bright=Shot(name,true);
                                int changed=0;
                                for(int i=0;i<dark.Length;i++)if(bright[i].r-dark[i].r>14) changed++;
                                return changed;
                            }
                            int lamps=Difference("evening");
                            city.Town.SampleNightWatch(evening+.235,-sky);
                            int curfew=Difference("past-midnight");
                            city.Town.SampleNightWatch(evening+.65,sky);
                            ground.SetVector("_FlatSun",sky);
                            int noon=Difference("noon");
                            Report($"WINDOWS evening={lamps} predawn={curfew} noon={noon}");
                            Check(lamps>180 && lamps<Screen.width*Screen.height/15 && curfew<lamps && noon<10,
                                "glass illumination missing, brightening the whole facade, or detached from the local day");
                        }
                        finally
                        {
                            city.SkipWindowLight=false;
                            city.Town.NightStageOverride=stage;
                            city.Town.SampleNightWatch(clock,originalSun);
                            ground.SetVector("_FlatSun",originalSun);
                            ground.SetFloat("_FlatDayNight",old);
                            ground.SetFloat("_FlatCloudShadows",clouds);
                        }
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
                        ClearGateBeforeTravel(layer,face,tilt);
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
                        ClearGateBeforeTravel(layer,face,tilt);
                        Step(1);
                        int present=layer.VerifyWatchRoll();
                        Report($"curfew side={face}, mid={mid:F2}, closed={layer.BlockMask}, watch={layer.WatchDrawn}/{present}, torches={layer.LitTorches}");
                        Check(layer.Opening(face)==0 && (layer.BlockMask&(1<<face))!=0,"curfew gate did not close");
                        Shot("night-guard");
                        town.SampleNightWatch(app.CalendarDay,up);
                        mat.SetVector("_FlatSun",sun);
                        Step(1);
                        Check(layer.Opening(face)==1,"not reopened at dawn");
                        town.NightStageOverride=prevStage;
                        await CheckStreetScale(layer,ppt,gate);
                        await CheckWalls(layer,ppt);

                    }
                    nav.BeginTownView(site.Location, RegionalZoom(70), app.CalendarDay);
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
