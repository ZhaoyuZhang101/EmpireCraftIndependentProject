#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class EeWarfarePlayValidation
    {
        static Camera grassCamera;
        static RenderTexture grassTarget, previousGrassTarget;
        static int grassStartFrame, liveGrassFrames, grassHabitat;
        static PlanetLocation dryGrassRoot, grassVerge;
        static string dryGrassTown, grassTown;

        static void ObserveGrassCamera(Camera rendered)
        {
            if (rendered==grassCamera && rendered.targetTexture==grassTarget) liveGrassFrames++;
        }

        static bool CheckGrassPixels(string output,FlatWorldApp app,Camera camera,FlatScrollNavigator nav)
        {
            var trees=Get<FlatTreePresenter>(app,"trees");
            if (!grassCamera)
            {
                grassCamera=camera;
                previousGrassTarget=camera.targetTexture;
                grassTarget=RenderTexture.GetTemporary(Width,Height,24,RenderTextureFormat.ARGB32);
                camera.targetTexture=grassTarget;
                grassStartFrame=Time.frameCount;
                liveGrassFrames=0;
                Camera.onPostRender+=ObserveGrassCamera;
                return false;
            }
            if (Time.frameCount-grassStartFrame>180)
                throw new InvalidOperationException("Automatic game camera did not render the roadside");
            if (liveGrassFrames<2) return false;
            Camera.onPostRender-=ObserveGrassCamera;
            var active=RenderTexture.active;
            int sampleFrame=Time.frameCount;
            var start=PlanetCoordinateSystem.FromWorld(nav.LocalFrame.Up,default,1);
            float startZoom=nav.PixelsPerTile;
            Color32[] Shot(string name)
            {
                camera.Render();
                return ReadGrassFrame(grassTarget,output,name);
            }
            // Keep the terrain handoff and every other scene object intact when isolating mesh coverage.
            Color32[] WithoutGrass()
            {
                trees.HideGrassGeometryForValidation=true;
                try {return Shot(null);}
                finally {trees.HideGrassGeometryForValidation=false;}
            }
            try
            {
                var live=ReadGrassFrame(grassTarget,output,"07_live_roadside.png");
                var ordinary=Shot(null);
                var hidden=WithoutGrass();
                int rendered=0,seenLive=0;
                for(int i=0;i<ordinary.Length;i++)
                {
                    if (Difference(ordinary[i],hidden[i])<12) continue;
                    rendered++;
                    if(Difference(live[i],ordinary[i])<Difference(live[i],hidden[i]))seenLive++;
                }
                Check(camera.cameraType==CameraType.Game && rendered>200 && seenLive>=rendered*.60f,
                    $"Automatic Game camera contains {seenLive}/{rendered} independently isolated roadside grass pixels");
                trees.SuppressGrassForValidation=true;
                var painted=Shot("07f_painted_fallback_ground.png");
                var ground=nav.SurfaceMaterial;
                var footprint=ground.GetVector("_TownFootprint");
                try
                {
                    ground.SetVector("_TownFootprint",Vector4.zero);
                    var regional=Shot("06d_regional_plants_at_street_zoom.png");
                    var humanScale=footprint;
                    humanScale.w=humanScale.w>0 ? humanScale.w :
                        (float)(app.World.Width/(2*Math.PI*EmpireCraft.Core.SettlementGround.MetreInTiles));
                    ground.SetVector("_TownFootprint",humanScale);
                    var street=Shot("06e_street_scale_plants.png");
                    int coarse=PixelChanges(regional,street,15), wrong=PixelChanges(painted,street,15);
                    Check(coarse>5000 && wrong<coarse*.05,
                        $"Grass verge uses worker-scale plants: {wrong} mismatches; regional control changes {coarse} pixels");
                }
                finally { ground.SetVector("_TownFootprint",footprint); }
                trees.SuppressGrassForValidation=false;
                int replaced=PixelChanges(hidden,painted,5);
                Check(replaced>1000,$"The street handoff replaces {replaced} painted pixels with both 3D draws hidden");
                trees.GrassClockForValidation=.5f;
                var climateWind=Shot(null);
                trees.GrassClockForValidation=1.8f;
                var later=Shot(null);
                int naturalBlades=0,naturalMotion=0;
                for(int i=0;i<climateWind.Length;i++)
                {
                    if(Difference(climateWind[i],hidden[i])<10)continue;
                    naturalBlades++;
                    if(Difference(climateWind[i],later[i])>=3)naturalMotion++;
                }
                Check(naturalBlades>100 && naturalMotion>naturalBlades*.015f,
                    $"Published local wind moves {naturalMotion}/{naturalBlades} grass pixels when only its clock advances");
                trees.GrassWindForValidation=new Vector2(.9f,.3f);
                trees.GrassClockForValidation=.5f;
                var visible=Shot("07a_roadside_grass.png");
                int tufts=trees.GrassTuftsInView;
                trees.HideGrassGeometryForValidation=true;
                hidden=Shot("07b_grass_geometry_hidden.png");
                trees.HideGrassGeometryForValidation=false;
                var restored=Shot(null);
                trees.GrassClockForValidation=1.25f;
                var breeze=Shot("07c_grass_wind.png");
                trees.GrassClockForValidation=.5f;
                trees.GrassWindForValidation=new Vector2(-.9f,-.3f);
                var reversed=Shot(null);
                int pixels=0,stable=0,moving=0,windTurn=0;
                for(int i=0;i<visible.Length;i++)
                {
                    if(Difference(visible[i],hidden[i])<10)continue;
                    pixels++;
                    if(Difference(visible[i],restored[i])<2)stable++;
                    if(Difference(visible[i],breeze[i])>=5)moving++;
                    if(Difference(visible[i],reversed[i])>=5)windTurn++;
                }
                Check(tufts>0 && pixels>200 && stable>=pixels*.985f,
                    $"Roadside 3D grass draw contributes {pixels} visible pixels from {tufts} tufts; {stable} return at frozen time");
                Check(pixels>0 && moving>pixels*.04f && Time.frameCount==sampleFrame,
                    $"Advancing only the grass wind clock moves {moving}/{pixels} blade pixels in the same game frame");
                Check(pixels>0 && windTurn>pixels*.04f,
                    $"Reversing east/north wind moves {windTurn}/{pixels} blade pixels at identical time");
                trees.GrassWindForValidation=Vector2.zero;
                var calm=Shot(null);
                trees.GrassClockForValidation=2.75f;
                int calmChanges=PixelChanges(calm,Shot(null),2);
                Check(calmChanges<=2,$"Advancing the same clock in still air changes {calmChanges} pixels");
                CheckGrassLighting(nav,trees,Shot,WithoutGrass);
                var frames=Arg("-ecGrassFrames");
                if(!string.IsNullOrEmpty(frames))
                {
                    RecordGrassSequence(frames,app,nav,camera,trees,Shot,start,startZoom);
                    nav.BeginTownView(start,startZoom,app.CalendarDay);
                    trees.GrassWindForValidation=Vector2.zero;
                }
                CheckGrassCameraMove(app,nav,camera,trees,Shot,WithoutGrass);
                void DistantView(string name,bool expected,string filename)
                {
                    nav.SyncMaterials();
                    trees.Tick(true);
                    var normal=Shot(filename);
                    int count=trees.GrassTuftsInView;
                    trees.SuppressGrassForValidation=true;
                    int changes=PixelChanges(normal,Shot(null),2);
                    trees.SuppressGrassForValidation=false;
                    Check(expected && count==0 && changes<=2,
                        $"{name} camera draws {count} 3D tufts; disabling the handoff changes {changes} pixels");
                }
                nav.BeginTownView(start,72,app.CalendarDay);
                DistantView($"Regional {nav.PixelsPerTile:F1} px/tile",nav.IsFlat && nav.PixelsPerTile<96,"07g_regional.png");
                nav.GoGlobe(app.CalendarDay);
                for(int i=0;i<24;i++)nav.Tick(1f/12,app.CalendarDay);
                DistantView("Globe",nav.IsGlobe,"07h_globe.png");
                return true;
            }
            finally
            {
                trees.SuppressGrassForValidation=false;
                trees.HideGrassGeometryForValidation=false;
                trees.GrassClockForValidation=null;
                trees.GrassWindForValidation=null;
                camera.targetTexture=previousGrassTarget;
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(grassTarget);
                grassTarget=null;
                grassCamera=null;
                nav.BeginTownView(start,startZoom,app.CalendarDay);
                trees.Tick(true);
            }
        }

        static Color32[] ReadGrassFrame(RenderTexture rt,string output,string name)
        {
            var capture=ReadBack(rt);
            try
            {
                if(name!=null)
                {
                    string path=Path.Combine(output,name);
                    if(path.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase))
                    {
                        File.WriteAllBytes(path,capture.EncodeToJPG(96));
                        return null;
                    }
                    File.WriteAllBytes(path,capture.EncodeToPNG());
                }
                return capture.GetPixels32();
            }
            finally {UnityEngine.Object.DestroyImmediate(capture);}
        }

        static int PixelChanges(Color32[] a,Color32[] b,int threshold)
        {
            int changed=0;
            for(int i=0;i<a.Length;i++) if(Difference(a[i],b[i])>=threshold) changed++;
            return changed;
        }

        static void CheckGrassLighting(FlatScrollNavigator nav,FlatTreePresenter trees,
            Func<string,Color32[]> shot,Func<Color32[]> withoutGrass)
        {
            var ground=nav.SurfaceMaterial;
            var sun=ground.GetVector("_FlatSun");
            var dayNight=ground.GetFloat("_FlatDayNight");
            var clouds=ground.GetFloat("_FlatCloudShadows");
            var up=nav.LocalFrame.Up;
            Vector3 overhead=new Vector3((float)up.X,(float)up.Y,(float)up.Z);
            try
            {
                ground.SetFloat("_FlatDayNight",1);
                ground.SetFloat("_FlatCloudShadows",0);
                ground.SetVector("_FlatSun",overhead);
                trees.Tick(true);
                var day=shot("07d_grass_day.png");
                var dayGround=withoutGrass();
                ground.SetVector("_FlatSun",-overhead);
                trees.Tick(true);
                var night=shot("07e_grass_night.png");
                var nightGround=withoutGrass();
                int shared=0;
                long daylight=0,nightlight=0;
                for(int i=0;i<day.Length;i++)
                {
                    if(Difference(day[i],dayGround[i])<18 || Difference(night[i],nightGround[i])<3)continue;
                    shared++;
                    daylight+=day[i].r+2*day[i].g+day[i].b;
                    nightlight+=night[i].r+2*night[i].g+night[i].b;
                }
                double meanDay=daylight/(4.0*Math.Max(1,shared)),meanNight=nightlight/(4.0*Math.Max(1,shared));
                Check(shared>=200 && meanDay>meanNight+10,
                    $"Light received by {shared} pixels covered in both controls: daylight {meanDay:F1}, night {meanNight:F1} (8-bit luma)");
            }
            finally
            {
                ground.SetVector("_FlatSun",sun);
                ground.SetFloat("_FlatDayNight",dayNight);
                ground.SetFloat("_FlatCloudShadows",clouds);
                trees.Tick(true);
            }
        }

        static byte[] GrassCoverage(Color32[] on,Color32[] off)
        {
            var mask=new byte[on.Length];
            for(int i=0;i<on.Length;i++)mask[i]=(byte)Difference(on[i],off[i]);
            return mask;
        }

        static bool ProjectGrassGround(FlatScrollNavigator nav,Camera camera,PlanetLocation site,out Vector2 px)
        {
            px=Vector2.zero;
            if(!nav.TryTownSurface(site,out var root,out _))return false;
            var screen=camera.WorldToViewportPoint(root);
            px=new Vector2(Width*screen.x,Height*screen.y);
            return screen.z>0;
        }

        static void CheckGrassCameraMove(FlatWorldApp app,FlatScrollNavigator nav,Camera camera,FlatTreePresenter trees,
            Func<string,Color32[]> shot,Func<Color32[]> withoutGrass)
        {
            // Freeze the breeze and lighting for the geographic registration measurement.
            // A new camera transform rebinds the local material from the ordinary map.
            var up=nav.LocalFrame.Up;
            var overhead=new Vector3((float)up.X,(float)up.Y,(float)up.Z);
            trees.GrassWindForValidation=new Vector2(.9f,.3f);
            trees.GrassClockForValidation=.5f;
            void PrepareFrame()
            {
                nav.SyncMaterials();
                var ground=nav.SurfaceMaterial;
                ground.SetVector("_FlatSun",overhead);
                ground.SetFloat("_FlatDayNight",1);
                ground.SetFloat("_FlatCloudShadows",0);
                trees.Tick(true);
            }
            PrepareFrame();
            var first=GrassCoverage(shot(null),withoutGrass());
            var samples=new List<(Vector2Int Centre,PlanetLocation Site,Vector2 Screen)>();
            // Cover contiguous windows across the image. In a sparse dry field most visible
            // tufts can sit near the edges, while the middle of the camera is road and paving.
            const int side=72;
            for(int y=side/2;y<Height+side/2;y+=side)
            for(int x=side/2;x<Width;x+=side)
            {
                Vector2 screen=camera.ViewportToScreenPoint(new Vector3((float)x/Width,(float)Math.Min(y,Height-1)/Height,0));
                if(nav.TryGetPlanetLocation(screen,out var site) && ProjectGrassGround(nav,camera,site,out var px))
                    samples.Add((new Vector2Int(x,y),site,px));
            }

            // Each window follows a known geographic point. Check against a deliberately wrong
            // 13-pixel offset as well, so even a dense, unrelated grass pattern cannot pass by chance.
            void VerifyMove(string motion,bool rebase)
            {
                PrepareFrame();
                var current=GrassCoverage(shot(null),withoutGrass());
                int count=0,match=0,wrong=0,landmarks=0;
                float travel=0;
                for(int k=0;k<samples.Count;k++)
                {
                    var sample=samples[k];
                    if(!ProjectGrassGround(nav,camera,sample.Site,out var px))continue;
                    var offset=px-sample.Screen;
                    if(rebase)samples[k]=(sample.Centre,sample.Site,px);
                    int dx=Mathf.RoundToInt(offset.x),dy=Mathf.RoundToInt(offset.y);
                    travel+=offset.magnitude;
                    landmarks++;
                    int xMax=Math.Min(Width,sample.Centre.x+side/2);
                    int yMax=Math.Min(Height,sample.Centre.y+side/2);
                    for(int y=sample.Centre.y-side/2;y<yMax;y++)
                    for(int x=sample.Centre.x-side/2;x<xMax;x++)
                    {
                        if(first[y*Width+x]<16)continue;
                        int xx=x+dx,yy=y+dy;
                        if(xx<2||xx>=Width-16||yy<2||yy>=Height-2)continue;
                        count++;
                        if(NearGrass(current,xx,yy))match++;
                        if(NearGrass(current,xx+13,yy))wrong++;
                    }
                }
                float meanMove=travel/Math.Max(1,landmarks);
                Check(landmarks>=16 && meanMove>=.7f && count>=200 && match>=count*.8f && match-wrong>=count*.08f,
                    $"{motion}: {match}/{count} blade pixels follow the reprojected ground within one pixel ({wrong} at false offset), {landmarks} landmarks moved {meanMove:F2} px");
                if(rebase)first=current;
            }
            float zoom=nav.PixelsPerTile;
            nav.Drag(new Vector2(12,5));
            VerifyMove("Camera drag",true);
            nav.Wheel(-.04f,camera.pixelRect.center,app.CalendarDay);
            for(int i=0;i<12;i++)nav.Tick(1f/30,app.CalendarDay);
            VerifyMove("Fine wheel zoom",false);
            float scale=nav.PixelsPerTile/zoom;
            Check(scale>1.0004f && scale<1.025f,$"Normal wheel input magnifies the grass footprint by {scale:F5}x");
        }

        static bool NearGrass(byte[] mask,int x,int y)
        {
            for(int j=y-1;j<=y+1;j++)
            for(int i=x-1;i<=x+1;i++)
                if(mask[j*Width+i]>=10)return true;
            return false;
        }

        // Look for a sunlit, vegetated town edge independently of where the
        // economy happened to send the first logger (including inside its own town).
        static (PlanetLocation Location,string Town) FindGrassVerge(FlatWorldApp app,TownCivilizationDemo demo)
        {
            var catalog=Get<TownSiteCatalog>(demo,"catalog");
            var states=Get<Dictionary<int,TownSettlement>>(demo,"states");
            var world=app.World;
            double tileAngle=2*Math.PI/world.Width;
            var sun=app.Navigation.SurfaceMaterial.GetVector("_FlatSun");
            var sites=new List<FlatGrassSite>();
            int bestScore=0;
            (PlanetLocation Location,string Town) best=default;
            foreach(var town in catalog.Sites)
            {
                if(town.Scale<=0 || !states.TryGetValue(town.Key,out var state))continue;
                var up=PlanetCoordinateSystem.SurfaceNormal(town.Location);
                if(up.X*sun.x+up.Y*sun.y+up.Z*sun.z<.25)continue;
                for(int k=0;k<8;k++)
                {
                    float a=k*(Mathf.PI/4);
                    float metres=state.UrbanOuterRadiusMetres+(float)(.025*tileAngle/town.Scale);
                    var edge=town.Offset(new Vector2(Mathf.Cos(a),Mathf.Sin(a))*metres);
                    FlatGrassSites.Collect(world,edge.Longitude,edge.Latitude,.24*tileAngle,sites);
                    int reeds=sites.Count(s=>world.Facts.Vegetation[s.Tile]==VegetationCover.Marsh);
                    int score=sites.Count+2*reeds;
                    if(score<=bestScore)continue;
                    bestScore=score;
                    best=(edge,town.Name);
                }
            }
            if(best.Town==null)throw new InvalidOperationException("No sunlit grass verge beside an inhabited town");
            return best;
        }

        static bool CheckGrassHabitats(string output,FlatWorldApp app,TownCivilizationDemo demo,
            FlatScrollNavigator nav,Camera camera)
        {
            var city=demo.FindSiteForCity(workCity.Id);
            var world=app.World;
            var centre=PlanetCoordinateSystem.FromWorld(nav.LocalFrame.Up,default,1);
            var trees=Get<FlatTreePresenter>(app,"trees");
            var map=Get<FlatMapRenderer>(app,"map");
            double angle=2*Math.PI/world.Width;
            var sites=new List<FlatGrassSite>();
            int Tile(PlanetLocation p)=>FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(p)*world.Width,
                PlanetCoordinateSystem.MapV(p)*world.Height,world.Width,world.Height);
            void Capture(string name,PlanetLocation location,bool close,bool regional)
            {
                int tile=Tile(location);
                FlatGrassSites.Collect(world,location.Longitude,location.Latitude,.45*angle,sites);
                var target=RenderTexture.GetTemporary(Width,Height,24,RenderTextureFormat.ARGB32);
                var saved=camera.targetTexture;
                var active=RenderTexture.active;
                try
                {
                    camera.targetTexture=target;
                    camera.Render();
                    var on=ReadGrassFrame(target,output,name+".png");
                    int tufts=trees.GrassTuftsInView;
                    trees.HideGrassGeometryForValidation=true;
                    camera.Render();
                    int pixels=PixelChanges(on,ReadGrassFrame(target,output,null),8);
                    bool natural=map.VisibleLayer==MapLayer.Natural || map.VisibleLayer==MapLayer.Nations;
                    bool dry=grassHabitat!=2 || (world.Facts.Vegetation[tile]==VegetationCover.DrySteppe && sites.Count>0);
                    bool closeVisible=!close || (tufts>0 && pixels>30);
                    bool properRegional=!regional || (!nav.TownZoomAvailable && nav.PixelsPerTile<=nav.NativeMaximumPixelsPerTile*1.01f && tufts==0 && pixels==0);
                    Check(natural && nav.IsFlat && dry && closeVisible && properRegional,
                        $"{name}: {map.VisibleLayer} {world.Facts.Vegetation[tile]} tile={tile}, flat={nav.IsFlat}, zoom={nav.PixelsPerTile:F1} px/tile, townZoom={nav.TownZoomAvailable}, proceduralSites={sites.Count}, tufts={tufts}, visiblePixels={pixels}, town={(grassHabitat==2?dryGrassTown:grassHabitat==1?grassTown:city.Name)}");
                }
                finally
                {
                    trees.HideGrassGeometryForValidation=false;
                    camera.targetTexture=saved;
                    RenderTexture.active=active;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
            if(grassHabitat==2)
            {
                // Wilderness outside a settlement or outdoor job returns to the normal map zoom.
                // Wait for the real navigator to settle, then isolate the same ecology at worker scale.
                if(!nav.TownZoomAvailable && nav.IsZoomMoving)return false;
                bool regional=!nav.TownZoomAvailable;
                Capture(regional?"08c_dry_steppe_regional":"08c_dry_steppe",centre,!regional,regional);
                if(regional)
                {
                    nav.BeginTownView(dryGrassRoot,1450,app.CalendarDay);
                    demo.Tick(0,false,true,true,nav.SurfaceMaterial.GetVector("_FlatSun"));
                    trees.Tick(true);
                    Capture("08d_dry_steppe_controlled_close",dryGrassRoot,true,false);
                }
                return true;
            }
            if(grassHabitat==0)
            {
                Capture("08a_city_delivery_gate",centre,false,false);
                (grassVerge,grassTown)=FindGrassVerge(app,demo);
                nav.BeginTownView(grassVerge,1820,app.CalendarDay);
                grassHabitat=1;
                return false;
            }
            if(!CheckGrassPixels(output,app,camera,nav))return false;
            nav.BeginTownView(grassVerge,975,app.CalendarDay);
            demo.Tick(0,false,true,true,nav.SurfaceMaterial.GetVector("_FlatSun"));
            trees.Tick(true);
            Capture("08b_city_fringe",grassVerge,true,false);
            grassHabitat=2;
            PlanetLocation TileCentre(int i)=>PlanetCoordinateSystem.FromMapUV((i%world.Width+.5)/world.Width,
                (i/world.Width+.5)/world.Height);
            // Look for a dry tile at the edge of an actual settlement. Aim just inside
            // the inhabited footprint so normal gameplay keeps the worker-scale camera.
            var catalog=Get<TownSiteCatalog>(demo,"catalog");
            var states=Get<Dictionary<int,TownSettlement>>(demo,"states");
            foreach(var town in catalog.Sites.OrderBy(t=>TownRoadNetwork.Separation(city.Location,t.Location)))
            {
                float outer=states.TryGetValue(town.Key,out var state)?state.UrbanOuterRadiusMetres:16;
                double radius=outer*town.Scale+.38*angle;
                FlatGrassSites.Collect(world,town.Location.Longitude,town.Location.Latitude,radius,sites);
                foreach(var site in sites)
                {
                    if(world.Facts.Vegetation[site.Tile]!=VegetationCover.DrySteppe || site.LodRank>.82f)continue;
                    var root=new PlanetLocation(site.Longitude,site.Latitude);
                    var offset=town.LocalMetres(root);
                    var focus=town.Offset(Vector2.ClampMagnitude(offset,outer));
                    if(world.Facts.Vegetation[Tile(focus)]!=VegetationCover.DrySteppe ||
                        TownRoadNetwork.Separation(focus,root)>.25*angle)continue;
                    dryGrassRoot=root;
                    dryGrassTown=town.Name;
                    nav.BeginTownView(focus,1450,app.CalendarDay);
                    return false;
                }
            }
            var dryTiles=Enumerable.Range(0,world.Width*world.Height).Where(i=>world.Facts.Vegetation[i]==VegetationCover.DrySteppe)
                .OrderBy(i=>TownRoadNetwork.Separation(city.Location,TileCentre(i)));
            foreach(int i in dryTiles)
            {
                var loc=TileCentre(i);
                FlatGrassSites.Collect(world,loc.Longitude,loc.Latitude,.45*angle,sites);
                var index=sites.FindIndex(s=>s.Tile==i);
                if(index<0)continue;
                var site=sites[index];
                dryGrassRoot=new PlanetLocation(site.Longitude,site.Latitude);
                dryGrassTown="open country";
                nav.BeginTownView(dryGrassRoot,1450,app.CalendarDay);
                return false;
            }
            throw new InvalidOperationException("Could not find dry-steppe grass in the generated world");
        }

        static void RecordGrassSequence(string frames,FlatWorldApp app,FlatScrollNavigator nav,Camera camera,
            FlatTreePresenter trees,Func<string,Color32[]> shot,PlanetLocation start,float zoom)
        {
            Directory.CreateDirectory(frames);
            trees.GrassWindForValidation=new Vector2(.9f,.3f);
            var town=Get<TownCivilizationDemo>(app,"townDemo");
            for(int pass=0;pass<2;pass++)
            {
                trees.SuppressGrassForValidation=pass==1;
                if(pass>0)nav.BeginTownView(start,zoom,app.CalendarDay);
                var panCosts=new List<double>();
                int minTufts=int.MaxValue,maxTufts=0,maxBatches=0;
                for(int i=0;i<60;i++)
                {
                    // 2 s of wind at rest, followed by a slow drag and a fine wheel input on the same camera.
                    if(i>=24 && i<48)nav.Drag(new Vector2(1.25f,.4f));
                    if(i==48)nav.Wheel(-.04f,camera.pixelRect.center,app.CalendarDay);
                    nav.Tick(1f/12,app.CalendarDay);
                    nav.SyncMaterials();
                    town.Tick(0,false,true,true,nav.SurfaceMaterial.GetVector("_FlatSun"));
                    trees.GrassClockForValidation=.5f+i/12f;
                    long begin=System.Diagnostics.Stopwatch.GetTimestamp();
                    trees.Tick(true);
                    double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-begin)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                    if(i>=25 && i<48)
                    {
                        panCosts.Add(ms);
                        minTufts=Math.Min(minTufts,trees.GrassTuftsInView);
                        maxTufts=Math.Max(maxTufts,trees.GrassTuftsInView);
                        maxBatches=Math.Max(maxBatches,trees.GrassBatchesInView);
                    }
                    if(pass==0)shot(Path.Combine(frames,$"grass-{i:D3}.jpg"));
                    else camera.Render();
                }
                panCosts.Sort();
                lines.Add($"GRASS PAN mesh={pass==0} tufts={minTufts}..{maxTufts} maxBatches={maxBatches} treeAndGrassTickMedianMs={panCosts[panCosts.Count/2]:F3} samples={panCosts.Count} excludes camera render/readback");
            }
            trees.SuppressGrassForValidation=false;
        }
    }
}
#endif
