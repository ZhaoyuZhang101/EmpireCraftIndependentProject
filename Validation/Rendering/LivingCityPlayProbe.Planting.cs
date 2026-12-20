// Run alongside LivingCityPlayProbe.cs in the isolated street test project.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        // Recover each submitted tuft's full-precision address from its wind
        // source index. Shader coordinates are floats and can alias at high zoom.
        internal HashSet<(double lon,double lat)> ProbePlantingGrass()
        {
            var result=new HashSet<(double,double)>();
            if(grassWeight<=0)return result;
            foreach(var group in grassGroups)
            {
                if(group==null)continue;
                foreach(var batch in group.Batches)
                    for(int i=0;i<batch.Count;i++)
                    {
                        var p=grassSites[(int)batch.Flow[i].z];
                        result.Add((p.Longitude,p.Latitude));
                    }
            }
            return result;
        }

        // Compare the real model submissions at identical camera, clock,
        // atmosphere and solar direction, without changing the map itself.
        internal (int tile,int slot,Matrix4x4 matrix,Vector4 life,Vector4 geo,Vector4 flow)[] ProbeTreePackets() =>
            IsDrawingModels ? drawn.Select(d=>(d.Tree.Tile,d.Tree.Slot,d.Matrix,d.Life,d.Geo,d.Flow)).ToArray() :
                Array.Empty<(int,int,Matrix4x4,Vector4,Vector4,Vector4)>();

        internal CommandBuffer ProbeForest => forest;
        internal void ProbeLateCanopy() => PrepareView(vegetationRequested,true);

        // Keep this root offscreen over a near edit, over distant edits and
        // past the history limit. Exercise both sides of the same kerb while
        // zooming in and out, also across the longitude seam and near a pole.
        internal static int ProbeCrownMask(PlanetLocation origin)
        {
            const int width=512;
            var chart=new PlanetLocalProjection(origin);
            PlanetLocation At(double x,double y) => PlanetCoordinateSystem.FromWorld(
                chart.Exp(x*2*Math.PI/width,y*2*Math.PI/width),default,1);
            var cover=new CityRoadCover(width);
            var owner=new object();
            var mask=new CrownMask();
            int probes=0;
            void Test(bool kerb)
            {
                bool blocked=false,clear=false;
                foreach(float height in new[]{.14f,.055f,.08f,.19f,.09f,.015f,.12f,.08f,.14f})
                {
                    bool reference=cover.Covers(origin,height*.32);
                    if(mask.Covered(cover,origin,height)!=reference)
                        throw new InvalidOperationException("stale regional canopy mask");
                    blocked|=reference;
                    clear|=!reference;
                    probes++;
                }
                if(!clear || blocked!=kerb)throw new InvalidOperationException("invalid canopy control");
            }
            void Strip(double x,bool add) => cover.Change(owner,0,At(x,-.08),At(x,.08),.02,add);
            Test(false);
            Strip(.05,true);
            Test(true);
            var alias=At(CrownSide,0);
            if(mask.Covered(cover,alias,.14f)!=cover.Covers(alias,.14f*.32))
                throw new InvalidOperationException("stale canopy after survey address wrap");
            probes++;
            Test(true);
            Strip(4,true);
            Test(true);
            Strip(.05,false);
            Test(false);
            Strip(.05,true);
            for(int i=0;i<33;i++){Strip(5,true);Strip(5,false);}
            Test(true);
            Strip(.05,false);
            Test(false);
            return probes;
        }

        internal void ProbeTreePass(bool crowns,bool shadows)
        {
            if(street!=null || !IsDrawingModels || grassWeight>0)throw new InvalidOperationException("map tree pass unavailable");
            forest.Clear();
            if(shadows)foreach(var group in groups.Values)
                foreach(var batch in group.Batches)if(batch.Count>0)Record(group,batch,castShadow);
            if(crowns)foreach(var group in groups.Values)
                foreach(var batch in group.Batches)if(batch.Count>0)Record(group,batch,material);
        }

        // A newly cleared verge can still be drawing its fallback. Identify
        // the *submitted* mesh, not merely a model present in the cache.
        internal Mesh ProbeFineCrown(int tile,int slot)
        {
            foreach(var d in drawn)
            {
                if(d.Fill || d.Tree.Tile!=tile || d.Tree.Slot!=slot)continue;
                foreach(var pair in groups)
                    if(pair.Value==d.Group && pair.Key>=256 && (pair.Key&1)!=0)return d.Group.Mesh;
            }
            return null;
        }

        // Replay the real instanced batch from above, with all other trees
        // outside the receiver. This exercises both street shader variants and
        // their property arrays, including slot reuse after demolition.
        internal (int total,int beyond,int back) ProbeWallPixels(int tile,int slot,bool caster,float limit)
        {
            var d=drawn.Single(t=>!t.Fill && t.Tree.Tile==tile && t.Tree.Slot==slot);
            var point=d.Matrix.MultiplyPoint3x4(Vector3.zero);
            const int size=512;
            const float half=6;
            var target=RenderTexture.GetTemporary(size,size,caster?0:24,
                caster?RenderTextureFormat.RHalf:RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var read=new Texture2D(size,size,caster?TextureFormat.RHalf:TextureFormat.RGBA32,false,true);
            var material=new Material(caster?streetCaster:streetCrown);
            var active=RenderTexture.active;
            using var cmds=new CommandBuffer();
            try
            {
                var clip=Matrix4x4.zero;
                clip.SetRow(0,new Vector4(1/half,0,0,-point.x/half));
                clip.SetRow(1,new Vector4(0,0,1/half,-point.z/half));
                clip.m23=.5f;
                clip.m33=1;
                material.SetMatrix("_CityClip",clip);
                // Runtime-only uniforms on the source are not material properties.
                // Bind the local radial and clock explicitly on this isolated receiver.
                material.SetVector("_CityRadial",street.Frame.Radial);
                material.SetFloat(ClockId,timeDrawn);
                material.SetVector("_FlatSun",street.Frame.Radial);
                material.SetFloat("_FlatDayNight",1);
                material.SetVector("_CityShadowGrid",new Vector4(point.x,point.z,.5f/half,size));
                var transforms=(Matrix4x4[])d.Batch.Street.Clone();
                for(int i=0;i<d.Batch.Count;i++)
                    if(i!=d.BatchIndex)transforms[i]=Matrix4x4.Translate(Vector3.right*100000);
                cmds.SetRenderTarget(target);
                cmds.ClearRenderTarget(!caster,true,Color.clear);
                cmds.DrawMeshInstanced(d.Group.Mesh,0,material,0,transforms,d.Batch.Count,d.Batch.Properties);
                Graphics.ExecuteCommandBuffer(cmds);
                RenderTexture.active=target;
                read.ReadPixels(new Rect(0,0,size,size),0,0);
                // CITY_HEIGHT stores the maximum positive half-precision
                // height in red. Its production target has no alpha channel.
                var heights=caster?read.GetPixelData<ushort>(0):default;
                var rgba=caster?default:read.GetPixelData<Color32>(0);
                int total=0,beyond=0,back=0;
                for(int j=0;j<size*size;j++)
                {
                    if(caster?heights[j]==0:rgba[j].a<128)continue;
                    float x=((j%size+.5f)*2/size-1)*half;
                    total++;
                    if(x>limit+.09f)beyond++;
                    if(x<-.15f)back++;
                }
                return (total,beyond,back);
            }
            finally
            {
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(read);
                UnityEngine.Object.Destroy(material);
            }
        }

        // Reconstruct the live seasonal mesh from the submitted transforms.
        // At calm wind the only difference between the two sets is the eave
        // response. Verify complete eave polygons, including corners.
        internal (int trunks,int near,int before,int after,int moved) ProbeBuiltRoofs(
            List<(int tile,int slot,PlanetLocation root)> untrimmed)
        {
            var roofs=new CityParcelIndex();
            foreach(var lot in street.Plan.Layout.Lots)
            foreach(var b in lot.Buildings)
                if(b.Kind!=CityBuildingKind.FishingBoat)roofs.Add(b.Footprint);
            int trunks=0,near=0,before=0,after=0,moved=0;
            foreach(var d in drawn)
            {
                if(d.Fill || d.Tree.IsStump)continue;
                trunks++;
                var origin=d.Matrix.MultiplyPoint3x4(Vector3.zero);
                var root=new CityPoint(origin.x,origin.z);
                var where=new PlanetLocation(d.Tree.Longitude,d.Tree.Latitude);
                if(street.SurveyedTree(d.Tree.Tile,d.Tree.Slot,out var surveyed))where=surveyed;
                if((origin-street.TreeRoot(where)).sqrMagnitude>1e-6f ||
                   Mathf.Abs(d.Scale-d.Tree.HeightInTiles*60)>.001f)moved++;
                if(!roofs.Blocked(root,root,d.Scale*StreetCrownRatio(d.Tree.Species)))continue;
                near++;
                var shape=d.Group.Shape;
                var a=d.Batch.WallA?[d.BatchIndex]??default;
                var b=d.Batch.WallB?[d.BatchIndex]??default;
                bool was=false,now=false;
                for(int i=0;i<shape.Vertices.Length;i++)
                {
                    var part=shape.Parts[i];
                    float t=part.x<.5f?1:part.x>1.5f?d.Life.z:
                        Mathf.Clamp01((d.Life.x-part.y+.09f)*3.7f)*Mathf.Clamp01(d.Life.x*14);
                    if(t==0)continue;
                    var p=Vector3.LerpUnclamped(shape.Anchors[i],shape.Vertices[i],t);
                    var q=FitStreetTip(p,a,b);
                    if(!was)was=Inside(d.Matrix.MultiplyPoint3x4(p));
                    if(!now)now=Inside(d.Matrix.MultiplyPoint3x4(q));
                }
                if(was)
                {
                    before++;
                    untrimmed.Add((d.Tree.Tile,d.Tree.Slot,where));
                }
                if(now)after++;
            }
            return (trunks,near,before,after,moved);

            bool Inside(Vector3 p)
            {
                var xy=new CityPoint(p.x,p.z);
                return roofs.Blocked(xy,xy,0);
            }
        }

        // Read the submitted transform and the actual street mesh. The next
        // Tick restores the normal courtyard batches before rendering.
        internal float ProbePlantingSpan(int tile,PlanetLocation where,Vector3 p)
        {
            BeginCourtyardTrees();
            if(!CourtyardTree(tile,where,p,1,1))return 0;
            foreach(var group in courtyardTrees.Values)
            {
                if(group.Count==0)continue;
                var matrix=group.Batches[0].Street[0];
                float radius=0;
                foreach(var vertex in group.Shape.Vertices)
                {
                    var delta=matrix.MultiplyPoint3x4(vertex)-p;
                    radius=Mathf.Max(radius,Mathf.Sqrt(delta.x*delta.x+delta.z*delta.z));
                }
                return radius;
            }
            return 0;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckPlantingCover()
        {
            const int width=512;
            const double metre=.017,scale=metre*2*Math.PI/width;
            int samples=0;
            foreach(double latitude in new[]{0,1.25,-1.51})
            {
                var origin=new PlanetLocation(Math.PI,latitude);
                Report($"CANOPY-MASK latitude={latitude} exact={FlatTreePresenter.ProbeCrownMask(origin)}");
                var chart=new PlanetLocalProjection(origin);
                var cover=new CityRoadCover(width);
                PlanetLocation At(double x,double y) =>
                    PlanetCoordinateSystem.FromWorld(chart.Exp(x*scale,y*scale),default,1);
                var owner=new object();
                for(int x=-128;x<=128;x++)
                {
                    var a=At(x,-4);
                    var b=At(x,4);
                    int prior=cover.Revision;
                    cover.Change(owner,x,a,b,1.7*metre,true);
                    Check(cover.ChangedNear(At(x+1.75,0),.1*metre,prior) &&
                        !cover.ChangedNear(At(x+9,0),.1*metre,prior),"road cache change area");
                    Check(cover.Covers(At(x+1.75,0),.10*metre) && !cover.Covers(At(x+1.85,0),.10*metre),
                        "lost kerb or hid a free verge");
                    Check(cover.Covers(At(x+10.5,0),9.13*metre) && !cover.Covers(At(x+11,0),9.13*metre),
                        "wide footprint lost the edge across a road bin");
                    cover.Change(owner,x,a,b,1.7*metre,false);
                    Check(cover.CellCount==0 && !cover.Covers(At(x,0),9.13*metre),"stale strip after demolition");
                    samples++;
                }
                var lots=new CityParcelIndex();
                lots.Add(CityGeometry.Quad(new CityPoint(4,0),new CityPoint(1,0),1,6));
                lots.Add(CityGeometry.Quad(new CityPoint(-2.2,0),new CityPoint(1,0),.5,6));
                var paving=new CityParcelIndex();
                paving.Strip(new CityPoint(-7,1.5),new CityPoint(7,1.5),.75,150);
                int beforeDistrict=cover.Revision;
                cover.AddDistrict(owner,origin,scale,lots,paving);
                Check(cover.ChangedNear(At(4,0),.52*metre,beforeDistrict) &&
                    !cover.ChangedNear(At(64,0),.52*metre,beforeDistrict),"district cache change area");
                Check(!cover.Covers(origin,.5*metre) && cover.Covers(At(0,1),.5*metre),"street/roof exclusion");
                Check(Math.Abs(cover.RoofClearance(origin,5*metre)/metre-1.7)<.0001 &&
                      Math.Abs(cover.RoofClearance(At(0,1),5*metre)/metre-1.7)<.0001 &&
                      cover.RoofClearance(At(4,0),5*metre)==0,"near roof missed or pavement clipped the crown");
                int afterDistrict=cover.Revision;
                cover.RemoveDistrict(owner);
                Check(cover.ChangedNear(At(4,0),.52*metre,afterDistrict) &&
                    cover.ChangedNear(At(64,0),.52*metre,0),"district removal or change history overflow");
                Check(cover.RoofClearance(origin,5*metre)==5*metre,"stale roof exclusion");
            }
            Report($"PLANTING {samples} date-line/latitude roadside checks and nearest roof clearance passed");
        }

        // Compare the conservative window against the original rendered
        // terrain lookup. Include roots outside the screen whose grazing
        // shadow or outer crown can still reach it.
        static void CheckTreeWindow()
        {
            var viewport=cam.pixelRect;
            float pixels=nav.PixelsPerTile;
            float margin=.24f*pixels*3.25f+4;
            Check(nav.TryTownBounds(cam,viewport,margin,out var window),"missing tree window");
            int shown=0,edge=0,rejected=0,samples=0;
            float extent=viewport.size.magnitude*(2*Mathf.PI/app.World.Width)/pixels;
            for(int i=0;i<4096;i++)
            {
                float a=i*2.39996323f;
                var p=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(extent*Mathf.Sqrt((i+.5f)/4096));
                var loc=PlanetCoordinateSystem.FromWorld(nav.LocalDirection(p),default,1);
                bool before=nav.TryTownSurface(loc,cam,viewport,margin,out var projected,out _);
                bool inside=nav.InTownBounds(loc,window);
                samples++;
                if(!inside)rejected++;
                if(before && !inside)
                {
                    var pixel=cam.WorldToScreenPoint(projected);
                    var vp=cam.projectionMatrix*cam.worldToCameraMatrix;
                    var q=vp*new Vector4(projected.x,projected.y,projected.z,1);
                    var clipPixel=viewport.center+Vector2.Scale(new Vector2(q.x,q.y),viewport.size)*(.5f/q.w);
                    var root=PlanetCoordinateSystem.SurfaceNormal(loc);
                    Report($"MISSED i={i} ppt={pixels:F2} morph={nav.Morph:F5} pixel={pixel:F5} vp={clipPixel:F5} " +
                        $"p={p:F6} tangent={PlanetVector.Dot(root,nav.LocalFrame.East):F6}/{PlanetVector.Dot(root,nav.LocalFrame.North):F6} " +
                        $"window={window:F6} margin={margin:F1} camera={cam.pixelRect}");
                    Check(false,"tree, crown or shadow rejected before surface projection");
                }
                if(!before)continue;
                shown++;
                if(!viewport.Contains(cam.WorldToScreenPoint(projected)))edge++;
            }
            Report($"TREE-WINDOW ppt={pixels:F2} tested={samples} visible={shown} offscreen roots={edge} culled={rejected}");
            Check(shown>0 && edge>0 && rejected>0,"no edge or outside coverage in projection comparison");
        }

        static void CompareGrassWindow(LivingCitySurface view)
        {
            var trees=app.TerrainTrees;
            var saved=trees.UnfilteredWindowForValidation;
            try
            {
                trees.UnfilteredWindowForValidation=true;
                trees.TickStreets(view);
                var reference=trees.ProbePlantingGrass();
                trees.UnfilteredWindowForValidation=false;
                trees.TickStreets(view);
                var actual=trees.ProbePlantingGrass();
                Report($"GRASS-WINDOW ppm={view.Frame.PixelsPerMetre:F2} full={reference.Count} window={actual.Count}");
                Check(reference.Count>0 && reference.SetEquals(actual),"grass projection dropped an in-frame root");
                CheckStreetRuler(view.Site,"meadow",view.Frame.PixelsPerMetre);
            }
            finally
            {
                trees.UnfilteredWindowForValidation=saved;
                trees.TickStreets(view);
            }
        }

        static int CanopyPixelChanges(Color32[] a,Color32[] b)
        {
            int changed=0;
            for(int p=0;p<a.Length;p++)
                if(a[p].r!=b[p].r || a[p].g!=b[p].g || a[p].b!=b[p].b)changed++;
            return changed;
        }

        static void CheckCanopySky(string name,OrbisAtmosphereRenderer sky)
        {
            // The first Render in a frame may use the previous frame's clouds.
            // A second Render normally starts fresh, even at an identical clock.
            var m=sky.view.CloudMaterial;
            var ground=nav.SurfaceMaterial;
            var day=app.CalendarDay;
            float clock=ground.GetFloat("_SkyClock"),weather=m.GetFloat("_ScrollWeatherTime");
            var first=Shot(name+"-live",true);
            float active=m.GetFloat("_CloudTemporalActive"),jitter=m.GetFloat("_CloudTemporalJitter");
            var second=Shot(name+"-live-repeat",true);
            float next=m.GetFloat("_CloudTemporalActive"),phase=m.GetFloat("_CloudTemporalJitter");
            var third=Shot(null,true);
            int changed=CanopyPixelChanges(first,second),repeat=CanopyPixelChanges(second,third);
            Report($"SKY {name} day={day:R} sky={clock:R} weather={weather:R} history={active}/{next} " +
                $"jitter={jitter:F4}/{phase:F4} changed={changed} repeat={repeat} ground={ground.shader.name} volume={m.shader.name}");
            if(changed!=0 || repeat!=0)
            {
                int count=0;
                for(int i=0;i<first.Length && count<12;i++)
                {
                    var a=first[i];var b=second[i];var c=third[i];
                    if(a.r==b.r && a.g==b.g && a.b==b.b && b.r==c.r && b.g==c.g && b.b==c.b)continue;
                    Report($"SKY-PIXEL {name} ({i%cam.pixelWidth},{i/cam.pixelWidth}) {a}/{b}/{c}");
                    count++;
                }
            }
            Check(day==app.CalendarDay && weather==m.GetFloat("_ScrollWeatherTime") && clock==ground.GetFloat("_SkyClock"),
                "weather advanced during camera-only comparison");
            // This live triplet measures the sky alone. The following clear
            // control and filtered renders must agree exactly at every zoom.
            Check(!app.TerrainTrees.IsDrawingModels && app.TerrainTrees.ProbeTreePackets().Length==0,
                "distant sky check contained local trees");
        }

        static void CheckCanopyLighting(string name,bool models,bool night,OrbisAtmosphereRenderer sky)
        {
            var trees=app.TerrainTrees;
            var ground=nav.SurfaceMaterial;
            var volume=sky.view;
            var settings=volume.world.settings;
            var cloud=volume.CloudMaterial;
            string[] fields={"_FlatDayNight","_FlatCloudShadows","_FlatClouds","_FlatRain","_FlatLightning"};
            var saved=fields.Select(key=>ground.GetFloat(key)).ToArray();
            var sun=ground.GetVector("_FlatSun");
            var volumeSun=volume.VisualSunLocal;
            float clouds=cloud.GetFloat("_Clouds"),rays=cloud.GetFloat("_GodRays");
            bool temporal=sky.temporalReprojection,cloudsEnabled=settings.clouds,full=sky.fullResolutionReference;
            bool original=trees.UnfilteredWindowForValidation;
            var holder=new GameObject("Canopy comparison"){hideFlags=HideFlags.HideAndDontSave};
            var target=RenderTexture.GetTemporary(cam.pixelWidth,cam.pixelHeight,24,RenderTextureFormat.ARGB32);
            var readback=new Texture2D(target.width,target.height,TextureFormat.RGB24,false,false);
            try
            {
                var f=nav.LocalFrame;
                var direction=night ? f.Up*(-1) : f.Up*.55+f.East*.835;
                var light=new Vector3((float)direction.X,(float)direction.Y,(float)direction.Z).normalized;
                foreach(string key in fields)ground.SetFloat(key,0);
                ground.SetFloat("_FlatDayNight",1);
                ground.SetVector("_FlatSun",light);
                // Keep a full-resolution, clear-sky pair on the scene camera
                // as well as the isolated strict comparison below.
                sky.temporalReprojection=false;
                sky.fullResolutionReference=true;
                settings.clouds=false;
                volume.SyncVolumeSettings(light,-1,app.CalendarDay);
                string label=name+(night?"-night":"-day");
                // The real planetary background can change a few RGB values
                // even between two untouched renders. Replay the production
                // camera's very same forest buffer over a fixed receiver, with
                // its exact view and projection. No other renderers or effects.
                var layer=holder.AddComponent<Camera>();
                layer.enabled=false;
                layer.CopyFrom(cam);
                layer.enabled=false;
                layer.RemoveAllCommandBuffers();
                layer.cullingMask=0;
                layer.clearFlags=CameraClearFlags.SolidColor;
                layer.backgroundColor=new Color(.46f,.51f,.36f,1);
                layer.depthTextureMode=DepthTextureMode.None;
                layer.allowHDR=false;
                layer.allowMSAA=false;
                layer.renderingPath=RenderingPath.Forward;
                layer.transform.SetPositionAndRotation(cam.transform.position,cam.transform.rotation);
                layer.targetTexture=target;
                layer.pixelRect=cam.pixelRect;
                layer.worldToCameraMatrix=cam.worldToCameraMatrix;
                layer.projectionMatrix=cam.projectionMatrix;
                layer.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,trees.ProbeForest);
                Color32[] Layer(string suffix)
                {
                    var active=RenderTexture.active;
                    try
                    {
                        layer.Render();
                        RenderTexture.active=target;
                        readback.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                        readback.Apply(false);
                        if(suffix!=null)System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,label+suffix+".png"),readback.EncodeToPNG());
                        return readback.GetPixels32();
                    }
                    finally { RenderTexture.active=active; }
                }
                trees.UnfilteredWindowForValidation=true;
                trees.Tick(true);
                var scene=Shot(label+"-control",true);
                var packets=trees.ProbeTreePackets();
                var reference=Layer("-trees-control");
                int control=CanopyPixelChanges(reference,Layer("-trees-repeat"));
                int sceneControl=CanopyPixelChanges(scene,Shot(label+"-repeat",true));
                trees.UnfilteredWindowForValidation=false;
                trees.Tick(true);
                var rendered=Shot(label,true);
                var submitted=trees.ProbeTreePackets();
                var actual=Layer("-trees");
                bool equal=packets.SequenceEqual(submitted);
                int diff=CanopyPixelChanges(reference,actual),crown=0,shade=0,visible=0;
                if(models)
                {
                    trees.ProbeTreePass(true,false);
                    var lit=Layer("-trees-lit");
                    trees.ProbeTreePass(false,false);
                    var bare=Layer("-trees-bare");
                    var background=Shot(label+"-bare",true);
                    trees.ProbeTreePass(true,true);
                    for(int p=0;p<actual.Length;p++)
                    {
                        if(Math.Abs(bare[p].g-lit[p].g)>=2)crown++;
                        if(lit[p].g-actual[p].g>=2)shade++;
                        if(Math.Abs(background[p].g-rendered[p].g)>=6)visible++;
                    }
                }
                Report($"CANOPY {label} ppt={nav.PixelsPerTile:F2} morph={nav.Morph:F4} control={control} " +
                    $"full={packets.Length} window={submitted.Length} packetsEqual={equal} changed={diff} " +
                    $"leaves={crown} shadows={shade} sceneControl={sceneControl} sceneChanged={CanopyPixelChanges(scene,rendered)} visible={visible}");
                Check(control==0,"two identical forest command renders differed at "+label);
                Check(equal,"tree window changed model packets at "+label);
                Check(diff==0,"tree window changed canopy or shadow pixels at "+label);
                if(!models)Check(!trees.IsDrawingModels && packets.Length==0 && trees.ProbeForest.sizeInBytes==0,
                    "distant view inherited local tree models at "+label);
                else Check(submitted.Length>0 && crown>0 && visible>0 && (night?shade==0:shade>0),
                    "incorrect canopy or sun shadow at "+label);
            }
            finally
            {
                if(holder.TryGetComponent<Camera>(out var camera))
                {
                    camera.RemoveAllCommandBuffers();
                    camera.targetTexture=null;
                }
                UnityEngine.Object.Destroy(holder);
                UnityEngine.Object.Destroy(readback);
                RenderTexture.ReleaseTemporary(target);
                for(int i=0;i<fields.Length;i++)ground.SetFloat(fields[i],saved[i]);
                ground.SetVector("_FlatSun",sun);
                settings.clouds=cloudsEnabled;
                sky.temporalReprojection=temporal;
                sky.fullResolutionReference=full;
                volume.SyncVolumeSettings(volumeSun,-1,app.CalendarDay);
                cloud.SetFloat("_Clouds",clouds);
                cloud.SetFloat("_GodRays",rays);
                trees.UnfilteredWindowForValidation=original;
                trees.Tick(true);
            }
        }

        static async Task CompareCanopyFold()
        {
            float entry=nav.ReturnPixelsPerTile;
            foreach(var (name,scale) in new[]{("globe",.055f),("orbit",.24f),("entry",.38f),
                ("fold",.74f),("seam",.99f),("map",1.08f)})
            {
                await CentreOn(site.Location,entry*scale);
                bool globe=name=="globe" || name=="orbit";
                bool models=!globe && name!="entry";
                Check(nav.IsGlobe==globe && nav.IsTransitioning==(!globe && name!="map"),
                    "camera missed fold sample "+name);
                var sky=cam.GetComponents<OrbisAtmosphereRenderer>().SingleOrDefault(v=>v.isActiveAndEnabled && v.view);
                Check(sky && sky.view.CloudMaterial && sky.view.CloudMaterial.shader.isSupported &&
                    !nav.UsingShaderPreview && nav.SurfaceMaterial.shader.isSupported,"unavailable sky or surface shader at "+name);
                if(globe)CheckCanopySky(name,sky);
                CheckCanopyLighting(name,models,false,sky);
                CheckCanopyLighting(name,models,true,sky);
            }
        }

        static async Task CheckBuiltPlanting()
        {
            var previous=site;
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            CityMapLayer.PreviewEra=5;
            var trees=app.TerrainTrees;
            float angle=Mathf.PI*2/app.World.Width;
            async Task Focus(PlanetLocation centre,float ppm)
            {
                await CentreOn(centre,angle/site.Scale*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                    demo.Streets.Paved && demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==5,
                    "built planting "+site.Name);
                await Frames(15);
            }
            try
            {
                // Regenerated capitals do not retain the historical seat IDs.
                // Require a real wet crossing inside the city's accessible radius.
                var seatsBySize=catalogue.Sites.Where(s=>!s.Village && s.Scale>0)
                    .OrderByDescending(s=>s.Population).ThenBy(s=>s.Key).ToArray();
                CityBridge[] spans=Array.Empty<CityBridge>();
                int selectedEdge=-1;
                foreach(var candidate in seatsBySize.OrderByDescending(s=>s.Key==(app.World.NaturalProvinces!=null?previous.Key:5))
                    .ThenByDescending(s=>s.RiverScore))
                {
                    site=candidate;
                    await Focus(site.Location,8.5f);
                    var plan=demo.Streets.Plan;
                    var terrain=(plan.City.Site.Terrain as ICityRoadSurvey)?.StreetGround??plan.City.Site.Terrain;
                    spans=plan.Layout.Bridges.Where(s=>!s.Flyover && s.WaterLength>0)
                        .OrderBy(s=>(s.Start+s.End).Length).ToArray();
                    Report($"BRIDGE-SURVEY site={site.Key} wet={spans.Length} centreDecks={demo.Streets.DeckCount} radius={demo.CityMaps.StreetRadius(site.Key):F1}");
                    selectedEdge=-1;
                    foreach(var bridge in spans)
                    {
                        var centre=(bridge.Start+bridge.End)*.5;
                        if(centre.Length>=demo.CityMaps.StreetRadius(site.Key) || !terrain.IsWater(centre.X,centre.Y))continue;
                        // The street bed is windowed. A valid bridge may be
                        // kilometres beyond the initial town-centre bake.
                        await Focus(site.Offset(new Vector2((float)centre.X,(float)centre.Y)),34);
                        await Wait(()=>demo.Streets.PavingSettled(false),"bridge paving "+site.Key);
                        if(demo.Streets.DeckCount==0)continue;
                        Report($"BRIDGE-VIEW site={site.Key} edge={bridge.Edge} centre={centre} decks={demo.Streets.DeckCount}");
                        selectedEdge=bridge.Edge;break;
                    }
                    if(selectedEdge>=0)break;
                    spans=Array.Empty<CityBridge>();
                }
                Check(spans.Length>0 && demo.Streets.DeckCount>0,"no built crossing");
                int seats=0,overlaps=0,views=0;
                // Keep the centre control. A 97 m bridge fills a 34 px/m
                // frame with open water, so inspect both banks independently.
                var grass=trees.ProbePlantingGrass();
                Shot("bridge-deck");
                foreach(var b in spans)
                foreach(var foot in new[]{b.Start,b.End})
                foreach(int sign in new[]{-1,1})
                {
                    var toe=foot+b.Axis.Perp*((b.Half+.17)*sign);
                    var geo=site.Offset(new Vector2((float)toe.X,(float)toe.Y));
                    Check(nav.StreetCover.Covers(geo,0),"bridge seat missing from planted surface");
                    seats++;
                    if(b.Edge!=selectedEdge)continue;
                    await Focus(geo,34);
                    Check(demo.Streets.DeckCount>0 && nav.StreetCover.Covers(geo,0),"lost focused bridge seat");
                    var submitted=trees.ProbePlantingGrass();
                    Report($"BRIDGE-BANK site={site.Key} toe={toe} ppm={demo.Streets.Frame.PixelsPerMetre:F2} roots={submitted.Count}");
                    grass.UnionWith(submitted);
                    Shot("bridge-verge-"+(++views));
                }
                Check(views>=4,"missing bridge approaches");
                foreach(var g in grass)
                {
                    var p=site.LocalMetres(new PlanetLocation(g.lon,g.lat));
                    foreach(var b in spans)
                    {
                        var delta=new CityPoint(p.x,p.y)-b.Start;
                        double t=CityPoint.Dot(delta,b.Axis);
                        if(Math.Min(Math.Abs(t),Math.Abs(t-b.Length))<.58 &&
                            Math.Abs(CityPoint.Dot(delta,b.Axis.Perp))<b.Half+.19)overlaps++;
                    }
                }
                Report($"BRIDGE-ROOTS {site.Key} seats={seats} submitted grass={grass.Count} overlaps={overlaps}");
                Check(grass.Count>0 && overlaps==0,"grass through a bridge seat or empty sample");
                bool positive=false;
                foreach(var candidate in seatsBySize.OrderByDescending(s=>s.Key==48))
                {
                    site=candidate;
                    // A positive at the edge of a wide view can disappear
                    // completely on zoom. Use its surveyed trunk as the
                    // common camera centre and require the same physical
                    // tree, by tile and slot, to be a positive at both scales.
                    await Focus(site.Location,2.75f);
                    var choices=new List<(int tile,int slot,PlanetLocation root)>();
                    var search=trees.ProbeBuiltRoofs(choices);
                    Report($"HOUSE-SURVEY {site.Key} trees={search.trunks} near={search.near} unconstrained={search.before}");
                    Check(search.after==0 && search.moved==0,"branch entered a roof or trunk changed in survey");
                    var observed=new List<(int tile,int slot,PlanetLocation root)>();
                    foreach(var tree in choices)
                    {
                        foreach(float ppm in new[]{2.75f,7.5f})
                        {
                            await Focus(tree.root,ppm);
                            observed.Clear();
                            var test=trees.ProbeBuiltRoofs(observed);
                            bool same=observed.Any(t=>t.tile==tree.tile && t.slot==tree.slot);
                            Report($"HOUSE-ROOTS {site.Key} ppm={ppm} trees={test.trunks} near={test.near} "+
                                $"unconstrained={test.before} through={test.after} moved={test.moved} "+
                                $"control={tree.tile}/{tree.slot} paired={same}");
                            Check(test.after==0 && test.moved==0,"branch entered a roof or trunk changed");
                            if(!same)break;
                            Shot(ppm>4?"roofs-near":"roofs-mid");
                            if(ppm>4)positive=true;
                        }
                        if(positive)break;
                    }
                    if(positive)break;
                }
                Check(positive,"no paired positive roof controls on the generated map");
                await CheckCoastalCaps(Focus);
            }
            finally { site=previous; CityMapLayer.PreviewEra=4; }
        }

        static async Task CheckStreetPlanting()
        {
            CheckPlantingCover();
            float maxCast=0;
            for(int s=0;s<8;s++)
            for(int v=0;v<3;v++)
            foreach(bool detail in new[]{false,true})
            foreach(bool stump in new[]{false,true})
            {
                var species=(TreeSpecies)s;
                var shape=FlatTreeModels.Build(species,v,detail,stump,true);
                Check(shape.RootRadius<=FlatTreePresenter.StreetRootRatio(species,stump),"wood exceeds reserved root "+species);
                foreach(var p in shape.Vertices)
                {
                    // Upper envelope of the vertex shader at max published wind.
                    float y=p.y+.018f;
                    float tip=Mathf.Sqrt(p.x*p.x+p.z*p.z)+.018f+.27f*Mathf.Pow(Mathf.Max(0,y-.1f),2);
                    Check(tip<=FlatTreePresenter.StreetCrownRatio(species) && y<1.21f,"projected tree exceeds its courtyard envelope");
                    maxCast=Mathf.Max(maxCast,tip+y*2.962f);
                }
            }
            Check(maxCast<FlatTreePresenter.StreetShadowReach,"street clips wind-blown shadows");
            Report($"BOUNDS 96 forms, maximum grazing cast <= {maxCast:F3} heights");
            float angle=Mathf.PI*2/app.World.Width;
            float span=angle/site.Scale;
            CityMapLayer.PreviewEra=4;
            await CentreOn(site.Location,span*2.75f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque &&
                demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era>=4,"planting survey");
            await Frames(45);
            var view=demo.Streets;
            var trees=app.TerrainTrees;
            var cover=nav.StreetCover;
            const float h=8;
            int slot=Enumerable.Range(0,FlatPhysicalTrees.SlotsPerTile)
                .First(n=>!FlatPhysicalTrees.TryGet(app.World,site.Tile,n,out _));
            // A real clear verge, away from buildings and dynamic farm reservations.
            Vector2 seed=default;
            bool found=false;
            for(int step=0;step<1500;step++)
            {
                float a=step*2.3999632f;
                var p=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*Mathf.Sqrt(step)*2.2f;
                var loc=site.Offset(p);
                if(cover.Covers(loc,4.9/span) || !view.CanRoot(loc,view.TreeRoot(loc),1.25f,h) ||
                    view.Plan.City.Site.Terrain.IsWater(p.x,p.y) || view.Plan.City.Site.Terrain.IsSteep(p.x,p.y))continue;
                seed=p;
                found=true;
                break;
            }
            Check(found,"no clear surveyed verge");
            var root=site.Offset(seed);
            var row=new object();
            var a0=site.Offset(seed+new Vector2(1.25f,-2));
            var a1=site.Offset(seed+new Vector2(1.25f,2));
            object specimen=new FlatTreeInstance();
            void Set(string key,object value)=>typeof(FlatTreeInstance).GetProperty(key).SetValue(specimen,value);
            Set("Tile",site.Tile); Set("Slot",slot); Set("Species",TreeSpecies.Tropical);
            Set("Longitude",root.Longitude); Set("Latitude",root.Latitude); Set("Variation",.4f);
            Set("HeightInTiles",h/60); Set("RadiusInTiles",h*.64f/60);
            bool added=false;
            bool Draw()
            {
                view=demo.Streets;
                view.Tick(nav,demo.CityMaps,view.Site,angle,0,view.Town,0);
                return trees.ProjectsModel(site.Tile,slot);
            }
            bool savedGrass=trees.SuppressGrassForValidation;
            bool savedStones=trees.HideStonesForValidation;
            bool savedReceiver=view.SkipOpenGround;
            try
            {
                // Grass and stones share the terrain command buffer. Isolate
                // the canopy before checking for zero map-shadow submissions.
                trees.SuppressGrassForValidation=true;
                trees.HideStonesForValidation=true;
                trees.ProbeTree=(FlatTreeInstance)specimen;
                Check(Draw(),"clear tree missing before construction");
                var forest=cam.GetCommandBuffers(CameraEvent.BeforeForwardAlpha)
                    .Single(b=>b.name=="Geographic tree crowns and contact shadows");
                Check(view.ReceivesStreetShadows,"no street ground receiver");
                int street=forest.sizeInBytes;
                view.SkipOpenGround=true;
                Check(Draw(),"tree lost with map-shadow fallback");
                int fallback=forest.sizeInBytes;
                cover.Change(row,0,a0,a1,.50/span,true);
                added=true;
                trees.ProbeLateCanopy();
                Check(!trees.ProjectsModel(site.Tile,slot),"terrain fallback missed a late road");
                cover.Change(row,0,a0,a1,.50/span,false);
                added=false;
                trees.ProbeLateCanopy();
                Check(trees.ProjectsModel(site.Tile,slot),"terrain fallback missed a late demolition");
                view.SkipOpenGround=false;
                Check(Draw(),"tree lost after restoring ground receiver");
                int restored=forest.sizeInBytes;
                Report($"SHADOW map command bytes opaque={street}, fallback={fallback}, restored={restored}");
                // The lip lies .75 m from this trunk, between its two uncorrected LOD radii.
                cover.Change(row,0,a0,a1,.50/span,true);
                added=true;
                trees.ProbeLateCanopy();
                Check(trees.ProjectsModel(site.Tile,slot),"pre-cull changed picking after street submission");
                bool far=Draw();
                Report($"LATE-ROOT fallback changed on edit and demolition, submitted trunk cleared next tick={!far}");
                float farPixels=view.Frame.PixelsPerMetre*h;
                await CentreOn(site.Location,span*5.75f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"planting close");
                bool near=Draw();
                float nearPixels=view.Frame.PixelsPerMetre*h;
                cover.Change(row,0,a0,a1,.50/span,false);
                added=false;
                bool released=Draw();
                Report($"ROOT at {seed:F2} h={h}m, beside strip={far}/{near} ({farPixels:F1}/{nearPixels:F1}px), after removal={released}");
                Shot("verge-restored");
                Check(farPixels<NearSurfaceLod.RetainTree && nearPixels>=NearSurfaceLod.PromoteTree && !far && !near && released,"trunk crossed the kerb when LOD changed");
                Check(street==0 && fallback>0 && restored==0,"duplicate terrain shadow or missing fallback");

                // The first frame after demolition admits the trunk. Its
                // detailed canopy has the same one-per-frame budget as every
                // other tree. Compare identical geometry across the wall edit.
                int admitted=Time.frameCount;
                await Wait(()=>trees.ProbeFineCrown(site.Tile,slot)!=null,"detailed eave control",5);
                var control=trees.ProbeFineCrown(site.Tile,slot);
                Report($"EAVE-LOD wait={Time.frameCount-admitted} tris={control.GetIndexCount(0)/3}");
                int palm=Array.IndexOf(app.World.Facts.Trees,TreeSpecies.Palm);
                Check(palm>=0,"no palm species in this world");
                var at=view.TreeRoot(root);
                float open=trees.ProbePlantingSpan(palm,root,at);
                const float wall=2.10f;
                var freeColour=trees.ProbeWallPixels(site.Tile,slot,false,wall);
                var freeShade=trees.ProbeWallPixels(site.Tile,slot,true,wall);
                var lots=new CityParcelIndex();
                lots.Add(CityGeometry.Quad(new CityPoint(4,0),new CityPoint(1,0),1.90,6));
                float beside;
                cover.AddDistrict(row,root,view.Site.Scale,lots,new CityParcelIndex());
                try
                {
                    Check(Draw(),"roof removed the physical trunk");
                    Check(trees.ProbeFineCrown(site.Tile,slot)==control,"eave comparison crossed a canopy LOD");
                    beside=trees.ProbePlantingSpan(palm,root,at);
                    var colour=trees.ProbeWallPixels(site.Tile,slot,false,wall);
                    var shade=trees.ProbeWallPixels(site.Tile,slot,true,wall);
                    Report($"EAVE-GPU crown={freeColour}/{colour} shadow={freeShade}/{shade} (all, beyond, back)");
                    Check(freeColour.beyond>20 && freeShade.beyond>20 && colour.beyond==0 && shade.beyond==0,
                        "visible or shadow branches crossed the eave");
                    Check(colour.back>200 && shade.back>200 && colour.back==freeColour.back && shade.back==freeShade.back,
                        "lost or rescaled the far side of the canopy");
                }
                finally { cover.RemoveDistrict(row); }
                Check(Draw() && trees.ProbeFineCrown(site.Tile,slot)==control &&
                      trees.ProbeWallPixels(site.Tile,slot,false,wall)==freeColour &&
                      trees.ProbeWallPixels(site.Tile,slot,true,wall)==freeShade,"stale eave after rebuilding the batch");
                float reopened=trees.ProbePlantingSpan(palm,root,at);
                Report($"EAVE palm mesh radius clear={open:F3} beside wall(2.10m)={beside:F3} reopened={reopened:F3}");
                Check(open>2.10f && beside<=2.10f && beside>1.50f && Mathf.Abs(open-reopened)<.001f,
                    "eave clipped the tree, removed it, or retained the previous shape after demolition");
            }
            finally
            {
                if(added)cover.Change(row,0,a0,a1,.50/span,false);
                trees.ProbeTree=null;
                trees.SuppressGrassForValidation=savedGrass;
                trees.HideStonesForValidation=savedStones;
                view.SkipOpenGround=savedReceiver;
                Draw();
            }

            // Pick a real grass root present at both ranks. Overlay a short
            // road on it, change rank again, and then remove that same row.
            // A new seat may have only paving and rooftops at its centre.
            // Select a real meadow from the uncropped reference, before
            // comparing the submitted roots. Never insert blades for a test.
            var meadow=site.Location;
            bool selected=false;
            try
            {
                trees.UnfilteredWindowForValidation=true;
                for(int step=0;step<32;step++)
                {
                    float a=step*2.39996323f;
                    meadow=site.Offset(new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(Mathf.Sqrt(step)*76));
                    await CentreOn(meadow,span*8.5f);
                    if(!demo.InStreets || demo.Streets.Site.Key!=site.Key)continue;
                    Draw();
                    var roots=trees.ProbePlantingGrass();
                    if(roots.Count==0)continue;
                    await CentreOn(meadow,span*13);
                    if(!demo.InStreets || demo.Streets.Site.Key!=site.Key)continue;
                    Draw();
                    if(!roots.Overlaps(trees.ProbePlantingGrass()))continue;
                    selected=true;
                    break;
                }
            }
            finally { trees.UnfilteredWindowForValidation=false; }
            Check(selected,"no shared meadow on surveyed city land");
            Report($"MEADOW site={site.Key} at={site.LocalMetres(meadow):F3}");
            await CentreOn(meadow,span*8.5f);
            Draw();
            CompareGrassWindow(view);
            var low=trees.ProbePlantingGrass();
            await CentreOn(meadow,span*13);
            Draw();
            CompareGrassWindow(view);
            var high=trees.ProbePlantingGrass();
            var both=low.Intersect(high).ToArray();
            Check(both.Length>0,"no shared meadow roots at street zoom");
            var picked=both.OrderBy(p=>site.LocalMetres(new PlanetLocation(p.lon,p.lat)).sqrMagnitude).First();
            var tuft=new PlanetLocation(picked.lon,picked.lat);
            Check(!cover.Covers(tuft,.12/span),"submitted grass inside existing paving");
            cover.Change(row,2,tuft,tuft,.2/span,true);
            try
            {
                Draw();
                Check(!trees.ProbePlantingGrass().Contains(picked),"grass remained on a new road");
                await CentreOn(meadow,span*8.5f);
                Draw();
                Check(!trees.ProbePlantingGrass().Contains(picked),"rank change restored grass through paving");
            }
            finally { cover.Change(row,2,tuft,tuft,.2/span,false); }
            Draw();
            var releasedGrass=trees.ProbePlantingGrass();
            Check(releasedGrass.Contains(picked),"demolition left a stale bare verge");
            Check(!releasedGrass.Any(p=>cover.Covers(new PlanetLocation(p.lon,p.lat),.119/span)),
                "submitted tuft on a road or in a building");
            Report($"GRASS roots={low.Count}/{high.Count}, shared={both.Length}, after demolition={releasedGrass.Count}");
            foreach(float ppm in new[]{24f,60f})
            {
                await CentreOn(tuft,span*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"near meadow");
                Draw();
                CompareGrassWindow(view);
            }
            foreach(float ppt in new[]{48f,73f,180f,495f})
            {
                await CentreOn(site.Location,ppt);
                CheckTreeWindow();
            }
            await CompareCanopyFold();
            await CheckBuiltPlanting();
        }
    }
}
#endif
