using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>Camera-local projected stands on the original ORBIS terrain, independent of settlement visibility.</summary>
    public sealed partial class FlatTreePresenter : IDisposable
    {
        public const float ModelPixelsPerTile=36f, PickPixelsPerTile=64f;
        const float KeepModelPixelsPerTile=32f;
        const int BatchSize=256;
        // Maximum crown overhang plus the longest grazing shadow, in normalized model heights.
        const float ShadowReach=3.25f;
        static readonly int ModeId=Shader.PropertyToID("_OrbisPhysicalTreeMode"),LifeId=Shader.PropertyToID("_TreeLife"),
            GeoId=Shader.PropertyToID("_TreeGeo"),FlowId=Shader.PropertyToID("_TreeFlow"),ClockId=Shader.PropertyToID("_TreeClock"),
            SkyClockId=Shader.PropertyToID("_SkyClock"),
            WindTexId=Shader.PropertyToID("_VegetationWindTex"),WindReadyId=Shader.PropertyToID("_VegetationWindReady"),
            WindBlendId=Shader.PropertyToID("_VegetationWindBlend"),NorthWindId=Shader.PropertyToID("_CycloneNorth"),
            SouthWindId=Shader.PropertyToID("_CycloneSouth");
        readonly WorldData world;
        readonly FlatScrollNavigator nav;
        readonly Camera camera;
        readonly int layer;
        readonly float tileAngle;
        readonly Material material,castShadow;
        readonly CommandBuffer forest = new CommandBuffer { name = "Geographic tree crowns and contact shadows" };
        // The depth-tested pass runs on every Game-camera render, including a
        // second render into a capture target and frames without a simulation tick.
        const CameraEvent ForestPass = CameraEvent.BeforeForwardAlpha;
        bool vegetationRequested;
        static readonly int SceneryWeightId=Shader.PropertyToID("_ParchmentSceneryWeight");
        float lastSceneryWeight=1,lastShadowWeight=1;
        readonly Dictionary<int,Group> groups=new Dictionary<int,Group>();
        readonly List<FlatTreeInstance> candidates=new List<FlatTreeInstance>();
        // For a fixed root the road/lot test is monotone in crown height. A
        // smaller clear footprint or a larger blocked one stays on that side
        // of the boundary. Never quantise the size at which a crown vanishes.
        struct CrownMask
        {
            double longitude,latitude;
            float clearThrough,blockedFrom;
            int revision;

            internal bool Covered(CityRoadCover roads,PlanetLocation root,float height)
            {
                if(longitude!=root.Longitude || latitude!=root.Latitude)
                {
                    longitude=root.Longitude;
                    latitude=root.Latitude;
                    clearThrough=blockedFrom=0;
                    revision=roads.Revision;
                }
                else if(revision!=roads.Revision)
                {
                    float previous=Mathf.Max(clearThrough,blockedFrom);
                    if(previous>0 && roads.ChangedNear(root,previous*.32,revision))
                        clearThrough=blockedFrom=0;
                    revision=roads.Revision;
                }
                if(clearThrough>0 && height<=clearThrough)return false;
                if(blockedFrom>0 && height>=blockedFrom)return true;
                bool covered=roads.Covers(root,height*.32);
                if(covered)blockedFrom=height;
                else clearThrough=height;
                return covered;
            }
        }
        // Expanding the geographic survey reorders its source array. Keep a
        // rolling 32x32 tile cache keyed by trunk slot, checking the complete
        // geographic address above. Aliases cost a query, never a wrong mask.
        const int CrownSide=32;
        CrownMask[] crownMask;
        bool[] visibleCrowns=Array.Empty<bool>();
        CityRoadCover crownRoads;
        readonly List<Drawn> drawn=new List<Drawn>();
        readonly Dictionary<int,Vector2> tileWeather=new Dictionary<int,Vector2>(),tileWind=new Dictionary<int,Vector2>();
        readonly MaterialPropertyBlock single=new MaterialPropertyBlock();
        Vector3[] pickingVertices=Array.Empty<Vector3>();
        bool disposed,bound,hasView;
        bool? hasShadowStencil;
        Texture2D windTexture;
        uint windUpload;
        bool windInitialized;
        float windBlend,nextWindSample;
        Vector4 northWind,southWind;
        float previousMode,mode,timeDrawn,lastPixels,lastMorph,queryMorph,lastCityMetres,streetMetres;
        int roadRevision;
        CityRoadCover roadCover;
        int revision=-1,terrainRevision,lastTileRevision,projectedRevision,lastCullingMask;
        double seasonStamp,queryRadius;
        PlanetLocation queryCentre;
        Vector2 lastCentre;
        Quaternion queryRotation;
        Rect queryRect;
        Matrix4x4 lastVP;
        public bool IsDrawingModels { get; private set; }
        int fillCount;
        public int VisibleSprites => 0; // Kept for existing diagnostics. All silhouettes now use depth-tested meshes.
        public bool CanPickIndividuals => IsDrawingModels && nav.PixelsPerTile>=PickPixelsPerTile;
        public int VisibleCount => IsDrawingModels?drawn.Count-fillCount:0;
#if UNITY_EDITOR
        int hiddenTile=-1,hiddenSlot=-1;
        bool unfilteredWindow;
        internal bool UnfilteredWindowForValidation
        {
            get => unfilteredWindow;
            set { if(unfilteredWindow!=value){unfilteredWindow=value;hasView=false;} }
        }
        internal FlatTreeInstance? ProbeTree
        {
            get => testTree;
            set { testTree=value; streetRoots.Clear(); hasView=false; }
        }
        FlatTreeInstance? testTree;
        internal void IsolateTreePixels(int tile,int slot,bool hidden)
        {
            hiddenTile=hidden?tile:-1;
            hiddenSlot=hidden?slot:-1;
            hasView=false;
        }
        internal float TrunkRadiusForProbe(int tile,int slot)
        {
            foreach(var d in drawn)
            {
                if(d.Tree.Tile!=tile || d.Tree.Slot!=slot || d.Fill) continue;
                float radius=0;
                foreach(var p in d.Group.Shape.Vertices)
                    if(p.y<.1f) radius=Mathf.Max(radius,Mathf.Sqrt(p.x*p.x+p.z*p.z)*d.Scale);
                return radius;
            }
            return 0;
        }

        internal bool ProjectsModel(int tile,int slot)
        {
            if(!IsDrawingModels)return false;
            foreach(var item in drawn)
                if(!item.Fill && item.Tree.Tile==tile && item.Tree.Slot==slot && item.Group.Shape!=null)return true;
            return false;
        }
#endif

        sealed class Batch
        {
            public readonly Matrix4x4[] Matrices=new Matrix4x4[BatchSize];
            public Matrix4x4[] Street;
            public Vector4[] WallA,WallB;
            public readonly Vector4[] Life=new Vector4[BatchSize],Geo=new Vector4[BatchSize],Flow=new Vector4[BatchSize];
            public readonly MaterialPropertyBlock Properties=new MaterialPropertyBlock();
            public int Count;
        }
        sealed class Group
        {
            public FlatTreeModels.Shape Shape;
            public Mesh Mesh;
            public readonly List<Batch> Batches=new List<Batch>();
            public int Count;
        }
        struct Drawn
        {
            public FlatTreeInstance Tree;
            public bool Fill; // drawn only, for close-up scale: not a tree of its own
            public Group Group;
            public Batch Batch;
            public int BatchIndex;
            public Matrix4x4 Matrix;
            public Vector3 Centre;
            public float Scale;
            public Vector4 Life,Geo,Flow;
        }

        public FlatTreePresenter(Transform parent, WorldData world, FlatScrollNavigator nav, Camera cam)
        {
            this.world=world??throw new ArgumentNullException(nameof(world));
            this.nav=nav?nav:throw new ArgumentNullException(nameof(nav));
            camera=cam?cam:throw new ArgumentNullException(nameof(cam));
            layer=parent?parent.gameObject.layer:0;tileAngle=(float)(2*Math.PI/world.Width);
            var template=Resources.Load<Material>("ORBIS/FlatWorld/PhysicalTreeMaterial");
            var shader=Resources.Load<Shader>("ORBIS/FlatWorld/PhysicalTrees");
            if(!shader)throw new InvalidOperationException("Missing physical tree surface shader.");
            material=template?new Material(template):new Material(shader);
            material.name="Geographic tree crowns and branches";material.hideFlags=HideFlags.DontSave;
            material.enableInstancing=SystemInfo.supportsInstancing;
            castShadow=new Material(material){name="Geographic tree canopy shadows",hideFlags=HideFlags.DontSave,renderQueue=2010};
            castShadow.SetFloat("_TreeContact",2);castShadow.SetFloat("_TreeZWrite",0);
            ConfigureShadowTarget();
            camera.AddCommandBuffer(ForestPass,forest);
            Camera.onPreCull+=BeforeCamera;Camera.onPostRender+=AfterCamera;
        }

        void BeforeCamera(Camera rendering)
        {
            if(disposed||rendering!=camera||!nav)return;
            ConfigureShadowTarget();
            // Canvas resizing, explicit captures and zoom can change projection
            // between simulation Update and camera culling.
            bool roadsChanged=roadCover!=nav.StreetCover || roadRevision!=(nav.StreetCover?.Revision??0);
            if (!hasView || roadsChanged || !(camera.projectionMatrix*camera.worldToCameraMatrix).Equals(lastVP) ||
                queryRect!=camera.pixelRect || lastCullingMask!=camera.cullingMask || lastCityMetres!=nav.CityMetresPerTile)
            {
                using var measure=preCullPlants.Auto();
                using var cause=(roadsChanged?preCullRoads:preCullProjection).Auto();
                PrepareView(vegetationRequested,true);
            }
            previousMode=Shader.GetGlobalFloat(ModeId);Shader.SetGlobalFloat(ModeId,mode);bound=true;
        }

        void ConfigureShadowTarget()
        {
            var target=camera.targetTexture?camera.targetTexture:camera.activeTexture;
            var format=target?target.depthStencilFormat:SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            bool stencil=format==GraphicsFormat.D24_UNorm_S8_UInt||format==GraphicsFormat.D32_SFloat_S8_UInt||format==GraphicsFormat.S8_UInt;
            if(stencil==hasShadowStencil)return;
            hasShadowStencil=stencil;
            castShadow.SetInt("_TreeStencilWrite",stencil?1:0);
            castShadow.SetInt("_TreeStencilTest",(int)(stencil?CompareFunction.NotEqual:CompareFunction.Always));
            castShadow.SetInt("_TreeBlendOp",(int)(stencil?BlendOp.Add:BlendOp.Min));
        }

        void BindSky(Material ground)
        {
            var frame=new FlatSkyRenderer.ModelFrame(nav.LocalFrame.Up,nav.Morph,nav.DisplaySpin);
            FlatSkyRenderer.CopySurfaceLighting(ground,material);
            FlatSkyRenderer.CopySurfaceLighting(ground,castShadow);
            frame.Apply(material);
            frame.Apply(castShadow);
            if (grassWeight > 0 || stoneWeight > 0)
            {
                FlatSkyRenderer.CopySurfaceLighting(ground,grassMaterial);
                FlatSkyRenderer.CopySurfaceLighting(ground,grassShadow);
                frame.Apply(grassMaterial);
                frame.Apply(grassShadow);
            }
        }
        void AfterCamera(Camera rendering)
        {
            if(rendering!=camera||!bound)return;
            Shader.SetGlobalFloat(ModeId,previousMode);
            bound=false;
        }

        public void Tick(bool vegetationVisible)
        {
            if (street!=null) LeaveStreets(street);
            vegetationRequested=vegetationVisible;
            PrepareView(vegetationVisible);
        }

        static readonly Unity.Profiling.ProfilerMarker collectPlants=new("ORBIS.Plants.Survey");
        static readonly Unity.Profiling.ProfilerMarker drawTrees=new("ORBIS.Plants.Trees");
        static readonly Unity.Profiling.ProfilerMarker preCullPlants=new("ORBIS.Plants.PreCull");
        static readonly Unity.Profiling.ProfilerMarker preCullRoads=new("ORBIS.Plants.PreCullRoads");
        static readonly Unity.Profiling.ProfilerMarker preCullProjection=new("ORBIS.Plants.PreCullProjection");
        static readonly Unity.Profiling.ProfilerMarker maskTrees=new("ORBIS.Plants.TreeMask");
        static readonly Unity.Profiling.ProfilerMarker placeMapTrees=new("ORBIS.Plants.MapTrees");
        static readonly Unity.Profiling.ProfilerMarker placeStreetTrees=new("ORBIS.Plants.StreetTrees");
        static readonly Unity.Profiling.ProfilerMarker drawStones=new("ORBIS.Plants.Stones");
        static readonly Unity.Profiling.ProfilerMarker drawGrass=new("ORBIS.Plants.Grass");
        static readonly Unity.Profiling.ProfilerMarker buildTreeMesh=new("ORBIS.Plants.Mesh");
        // Implemented only by the isolated render probe.
        partial void ProfilePlantRebuild(bool grass,bool begin);
        internal enum FirstPlant { Trunk,Clearance,Ground,Signals,YardEaves,YardMesh,GrassLookup,GrassBind }
        partial void ProfileFirstPlant(FirstPlant field,bool begin);
        void PrepareView(bool vegetationVisible,bool preCull=false)
        {
            if(disposed||!nav||!camera)return;
            float pixels=nav.PixelsPerTile;
            // The field uses its own metre-scale cover. The strategic layer's
            // individual tufts would be as large as an entire regiment.
            float sceneryWeight=nav.BattlefieldVisible ? 0 : nav.ParchmentSceneryWeight;
            bool wasModels=IsDrawingModels;
            float threshold=SystemInfo.supportsInstancing ? (wasModels ? KeepModelPixelsPerTile : ModelPixelsPerTile) : 152f;
            IsDrawingModels=vegetationVisible && sceneryWeight>0 && world.Facts!=null && !nav.IsGlobe && !nav.IsAtlas &&
                pixels>=threshold && (camera.cullingMask & (1<<layer))!=0;
            // The zoom spring can still be returning from street level when the surveyed site changes.
            // Keep the small models until the camera actually returns to the ordinary map.
            if(street!=null)
                streetMetres=tileAngle/(street.Site.Scale*CityViewTerrain.TownMetresPerCityMetre);
            else if(!nav.ReturningFromTown || nav.CityMetresPerTile>0 || pixels<=StreetStart) streetMetres=nav.CityMetresPerTile;
            float nextGrassWeight=GrassVisibility(pixels)*sceneryWeight;
            float nextStoneWeight=StonesVisible(pixels)*sceneryWeight;
            bool dragChanged=UpdateGrassMotion(preCull,nextGrassWeight);
            bool grassChanged=grassWeight!=nextGrassWeight || stoneWeight!=nextStoneWeight || dragChanged;
            stoneWeight=nextStoneWeight;
            grassWeight=nextGrassWeight;
            if (grassWeight <= 0) grassCount=0;
            mode=!vegetationVisible?3:IsDrawingModels?2:1;
            if(!IsDrawingModels){if(hasView||wasModels)forest.Clear();hasView=false;return;}
            var vp=camera.projectionMatrix*camera.worldToCameraMatrix;
            var centre=nav.CenterTile;
            var ground=nav.SurfaceMaterial;
            bool windChanged=ReadWindSource(ground);
            int treeRevision=FlatPhysicalTrees.Revision(world);
            double stamp=Math.Floor(world.Day*2);
            bool changedState=treeRevision!=revision||terrainRevision!=world.EffectiveTerrainRevision||
                lastTileRevision!=world.TileRevision||seasonStamp!=stamp;
            int nextRoad=nav.StreetCover?.Revision??0;
            bool changedGround=!hasView||wasModels!=IsDrawingModels||!vp.Equals(lastVP)||centre!=lastCentre||pixels!=lastPixels||
                grassChanged||lastCityMetres!=nav.CityMetresPerTile||queryRect!=camera.pixelRect||lastCullingMask!=camera.cullingMask
                ||nav.Morph!=lastMorph||projectedRevision!=nav.TownSurfaceRevision;
            bool roadsChanged=roadCover!=nav.StreetCover || nextRoad!=roadRevision;
            bool promoted=!preCull && WarmTreeDetail();
            bool changedView=promoted || changedGround || streetPoseChanged || streetClipChanged || roadsChanged ||
                builtLimit!=Mathf.Clamp(UnderstoreyLimit,0,MaxFill);
            bool newTrees=false,newGrass=false;
            if(!preCull && !changedState && !changedView && street!=null && grassMaterial && grassWeight<=0 &&
                pixels>=2.15f*streetMetres)
            {
                ProfilePlantRebuild(true,true);
                WarmGrass(nav.ChartCentre,pixels,false);
                ProfilePlantRebuild(true,false);
            }
            if(changedState||changedView)
            {
                // TickStreets has already submitted the street buffer. A late
                // camera/road change can only affect the terrain pass here.
                // Keep picking aligned with the submitted street geometry and
                // resurvey on the next street tick. During the cross-fade the
                // terrain still needs an immediate update for every local edit.
                bool submitted=preCull && hasView && street!=null && !changedState && !streetPoseChanged;
                bool reuse=submitted && streetOpaque && streetReceives;
                if(reuse)streetSubmissionDirty=true;
                else if(submitted && !changedGround && roadCover!=null && roadCover==nav.StreetCover)
                    reuse=!roadCover.ChangedNear(treeSite.Location,(streetRootReach*1.00001+.01)/streetMetres,roadRevision);
                if(changedState || roadCover!=nav.StreetCover)streetRoots.Clear();
                roadCover=nav.StreetCover;
                roadRevision=nextRoad;
                var loc=nav.ChartCentre;
                // At street magnification an entire screen is a small fraction of one tile.
                // Only keep enough offscreen land for the widest original grove and its shadow.
                float stature=CloseStature(pixels,streetMetres);
                double diagonal=camera.pixelRect.size.magnitude/Math.Max(1,pixels);
                double padding=.21+stature*(street!=null ? 1.1 : .94);
                double desired=tileAngle*(padding+.71*diagonal);
                bool wider=Distance(loc,queryCentre)+desired>queryRadius*.96;
                bool differentChart=queryRect!=camera.pixelRect||Quaternion.Angle(camera.transform.rotation,queryRotation)>5 ||
                    !hasView || Mathf.Abs(queryMorph-nav.Morph)>.10f;
                bool resurvey=changedState||differentChart||wider||desired<queryRadius*.50;
                if(resurvey)
                {
                    using var measure=collectPlants.Auto();
                    var rect=camera.pixelRect;
                    // This cap is only a padded broad phase. The minimap inverse avoids a full
                    // terrain-triangle pick at every corner while the wheel is unfolding the map.
                    var footprint=nav.MinimapProjection();
                    for(int j=0;j<3;j++)for(int i=0;i<3;i++)
                    {
                        if(i==1&&j==1)continue;
                        Vector2 uv=footprint.Sample(new Vector2(i-1,j-1));
                        var edge=PlanetCoordinateSystem.FromMapUV(uv.x,uv.y);
                        desired=Math.Max(desired,Distance(loc,edge)+tileAngle*padding);
                    }
                    // A seam or a failed footprint inversion must not trigger a world-sized survey.
                    desired=Math.Min(desired,tileAngle*(padding+1.25*diagonal));
                    queryCentre=loc;queryRadius=Math.Min(Math.PI,desired*1.17+tileAngle*.26*padding);
                    queryRotation=camera.transform.rotation;queryRect=rect;queryMorph=nav.Morph;
                    FlatPhysicalTrees.CollectNear(world,loc.Longitude,loc.Latitude,queryRadius,candidates);
                    tileWeather.Clear();tileWind.Clear();
                    unchecked { groveSurvey++; }
                }
                if(!reuse && !resurvey && !roadsChanged && !promoted && !preCull)
                    reuse=CanReuseStreetWindow(pixels,stature);
                if(!reuse)
                {
                    newTrees=true;
                    using var measure=drawTrees.Auto();
                    ProfilePlantRebuild(false,true);
                    Rebuild(pixels,stature);
                    ProfilePlantRebuild(false,false);
                }
                else if(windChanged)RefreshVisibleWind();
                using (drawStones.Auto())
                {
                    if (stoneWeight>0) RebuildStones(loc,pixels,changedState);
                    else {stoneCount=0;if(changedState)stoneRadius=0;}
                }
                using (drawGrass.Auto())
                {
                    if (grassWeight <= 0)
                    {
                        ProfilePlantRebuild(true,true);
                        WarmGrass(loc,pixels,changedState);
                        ProfilePlantRebuild(true,false);
                    }
                    else if (changedState || changedGround || !SameGrassSurvey(pixels))
                    {
                        ProfilePlantRebuild(true,true);
                        RebuildGrass(loc,pixels,changedState);
                        ProfilePlantRebuild(true,false);
                        newGrass=true;
                    }
                    else if (windChanged) RefreshGrassWind();
                }
                revision=treeRevision;terrainRevision=world.EffectiveTerrainRevision;lastTileRevision=world.TileRevision;seasonStamp=stamp;
                lastCityMetres=nav.CityMetresPerTile;
                lastVP=vp;lastCentre=centre;lastPixels=pixels;lastMorph=nav.Morph;projectedRevision=nav.TownSurfaceRevision;lastCullingMask=camera.cullingMask;hasView=true;
            }
            else if(windChanged)
            {
                RefreshVisibleWind();
                if (grassWeight > 0) RefreshGrassWind();
            }
            timeDrawn=ground?ground.GetFloat(SkyClockId):Time.time;
            if(ground)BindSky(ground);
            if(sceneryWeight!=lastSceneryWeight)
            {
                material.SetFloat(SceneryWeightId,sceneryWeight);
                lastSceneryWeight=sceneryWeight;
            }
            // Once the street receiver owns open ground, a second flat contact
            // pass would cast the same crown along a different ray. Cross-fade
            // the map shadow with the street sheet, retaining the full fallback
            // when the height target or its ground receiver is unavailable.
            float shadowWeight=streetReceives ? sceneryWeight*(1-street.StreetOpacity) : sceneryWeight;
            bool shadowChanged=(shadowWeight>=.05f)!=(lastShadowWeight>=.05f);
            if(shadowWeight!=lastShadowWeight)
            {
                castShadow.SetFloat(SceneryWeightId,shadowWeight);
                lastShadowWeight=shadowWeight;
            }
            material.SetFloat(ClockId,timeDrawn);castShadow.SetFloat(ClockId,timeDrawn);
            if (grassWeight > 0) SetGrassClock(timeDrawn);
            if(newTrees || newGrass || grassChanged || shadowChanged || windChanged ||
                (changedState || changedView) && stoneWeight>0)
            {
                forest.Clear();
                if(shadowWeight>=.05f)
                    foreach(var group in groups.Values)
                        foreach(var batch in group.Batches)if(batch.Count>0)Record(group,batch,castShadow);
                if (grassCastsShadows) RecordGrass(grassShadow);
                RecordStones(grassShadow);
                RecordGrass(grassMaterial);
                RecordStones(grassMaterial);
                if (!streetOpaque)
                    foreach(var group in groups.Values)
                        foreach(var batch in group.Batches)if(batch.Count>0)Record(group,batch,material);
            }
        }

        static double Distance(PlanetLocation a,PlanetLocation b)
        {
            double x=Math.Sin((a.Latitude-b.Latitude)*.5),y=Math.Sin((a.Longitude-b.Longitude)*.5);
            return 2*Math.Asin(Math.Sqrt(Math.Min(1,x*x+y*y*Math.Cos(a.Latitude)*Math.Cos(b.Latitude))));
        }

        Vector2 Weather(int tile)
        {
            if(tileWeather.TryGetValue(tile,out var climate))return climate;
            FlatEcology.SampleSurfaceSeason(world,tile,world.Day,out _,out float leaf,out float snow,out _);
            climate=new Vector2(leaf,snow);tileWeather.Add(tile,climate);return climate;
        }

        bool ReadWindSource(Material surface)
        {
            if(windInitialized&&Time.unscaledTime<nextWindSample)return false;
            nextWindSample=Time.unscaledTime+.20f;
            var texture=surface&&surface.GetFloat(WindReadyId)>.5f?surface.GetTexture(WindTexId) as Texture2D:null;
            if(texture&&!texture.isReadable)texture=null;
            uint upload=texture?texture.updateCount:0;
            float blend=surface?Mathf.Clamp01(surface.GetFloat(WindBlendId)):0;
            var north=surface?surface.GetVector(NorthWindId):Vector4.zero;
            var south=surface?surface.GetVector(SouthWindId):Vector4.zero;
            if(windInitialized&&texture==windTexture&&upload==windUpload&&Mathf.Abs(blend-windBlend)<.0005f&&
                (north-northWind).sqrMagnitude<1e-8f&&(south-southWind).sqrMagnitude<1e-8f)return false;
            windInitialized=true;windTexture=texture;windUpload=upload;windBlend=blend;northWind=north;southWind=south;
            tileWind.Clear();return true;
        }

        Vector2 LocalWind(int tile,float yaw)
        {
            if(!tileWind.TryGetValue(tile,out var flow))
            {
                double u=(tile%world.Width+.5)/world.Width,v=(tile/world.Width+.5)/world.Height;
                if(windTexture)
                {
                    var months=windTexture.GetPixelBilinear((float)u,(float)v);
                    flow=Vector2.ClampMagnitude(Vector2.Lerp(new Vector2(months.r,months.g),new Vector2(months.b,months.a),windBlend),1.5f);
                }
                // Matches the cyclone field published to the visible ground, including the atlas and hidden-weather states.
                flow+=FlatWildlifePresenter.SamplePublishedCycloneWind(u,v,northWind,southWind);
                flow=Vector2.ClampMagnitude(flow,1.85f);
                tileWind.Add(tile,flow);
            }
            return RotateWind(flow,yaw);
        }

        void RefreshVisibleWind()
        {
            for(int i=0;i<drawn.Count;i++)
            {
                var item=drawn[i];var local=LocalWind(item.Tree.Tile,item.Geo.z)*.10f;
                item.Flow.x=local.x;item.Flow.y=local.y;
                item.Batch.Flow[item.BatchIndex]=item.Flow;drawn[i]=item;
            }
            foreach(var group in groups.Values)foreach(var batch in group.Batches)
                if(batch.Count>0)batch.Properties.SetVectorArray(FlowId,batch.Flow);
        }

        void FilterCrowns(CityRoadCover roads,bool clipMap,Vector2 window,float stature)
        {
            using var measure=maskTrees.Auto();
            if(visibleCrowns.Length<candidates.Count)visibleCrowns=new bool[Mathf.NextPowerOfTwo(candidates.Count)];
            if(roads!=null && roads!=crownRoads)
            {
                if(crownMask==null)crownMask=new CrownMask[CrownSide*CrownSide*FlatPhysicalTrees.SlotsPerTile];
                else Array.Clear(crownMask,0,crownMask.Length);
                crownRoads=roads;
            }
            for(int k=0;k<candidates.Count;k++)
            {
                var tree=candidates[k];
                var root=new PlanetLocation(tree.Longitude,tree.Latitude);
                // Leave the revision of an offscreen root untouched until it
                // comes back into view, including any intervening road edits.
                visibleCrowns[k]=!clipMap || nav.InTownBounds(Basis(treeBasisCache,k,root).Up,window);
                if(!visibleCrowns[k] || roads==null)continue;
                float height=tree.HeightInTiles*stature;
#if UNITY_EDITOR
                if(unfilteredWindow){visibleCrowns[k]=!roads.Covers(root,height*.32);continue;}
#endif
                int x=tree.Tile%world.Width%CrownSide, y=tree.Tile/world.Width%CrownSide;
                int index=(y*CrownSide+x)*FlatPhysicalTrees.SlotsPerTile+tree.Slot;
                visibleCrowns[k]=!crownMask[index].Covered(roads,root,height);
            }
        }

        internal int StreetTreeRevision { get; private set; }
        void Rebuild(float pixels,float stature)
        {
            unchecked { StreetTreeRevision++; }
            BeginTreeWindow(stature);
            futureTrees.Clear();
            drawn.Clear();fillCount=0;streetRootReach=0;
            foreach(var group in groups.Values)
            {group.Count=0;foreach(var batch in group.Batches)batch.Count=0;}
            var rect=camera.pixelRect;
            // Fill-in trees per standing tree, growing in one at a time as the camera closes.
            float fill=stature>=.999f?0:Mathf.Min(builtLimit,(1/stature-1)*FillPerShrink);
#if UNITY_EDITOR
            if (testTree is FlatTreeInstance sample)
                Place(sample,sample.Longitude,sample.Latitude,sample.HeightInTiles*stature,sample.Variation,false,pixels,rect);
#endif
            // Only the map has a screen-space rejection in TryTownSurface.
            // Street receivers keep their complete dual projection.
            Vector2 window=default;
            bool clipMap=false;
            if(street==null && candidates.Count>0)
            {
                float tallest=0;
                for(int k=0;k<candidates.Count;k++)tallest=Mathf.Max(tallest,candidates[k].HeightInTiles);
                // A filling sapling can reach 1.12 times its source height.
                float margin=tallest*stature*(fill>0?1.12f:1f)*pixels*ShadowReach+4;
                clipMap=nav.TryTownBounds(camera,rect,margin,out window);
#if UNITY_EDITOR
                if(unfilteredWindow)clipMap=false;
#endif
            }
            var roads=street==null?nav.StreetCover:null;
            bool filtered=clipMap || roads!=null;
            if(filtered)FilterCrowns(roads,clipMap,window,stature);
            using var placement=(street==null?placeMapTrees:placeStreetTrees).Auto();
            for(int k=0;k<candidates.Count;k++)
            {
                var tree=candidates[k];
#if UNITY_EDITOR
                if(tree.Tile==hiddenTile && tree.Slot==hiddenSlot)continue;
#endif
                if (!filtered || visibleCrowns[k])
                    Place(tree,tree.Longitude,tree.Latitude,tree.HeightInTiles*stature,tree.Variation,false,pixels,rect,true,k);
                if(fill<=0||tree.IsStump)continue;
                ScatterGrove(k,tree,fill,stature,clipMap,window,pixels,rect);
            }
            foreach(var group in groups.Values)foreach(var batch in group.Batches)
            {
                if(batch.Count==0)continue;
                batch.Properties.SetVectorArray(LifeId,batch.Life);batch.Properties.SetVectorArray(GeoId,batch.Geo);
                batch.Properties.SetVectorArray(FlowId,batch.Flow);
                if(batch.WallA!=null)
                {
                    batch.Properties.SetVectorArray(WallAId,batch.WallA);
                    batch.Properties.SetVectorArray(WallBId,batch.WallB);
                }
            }
        }

        // At map zoom a tree stands for its whole grove and is drawn far larger than life. Closing in
        // on towns it shrinks towards house proportions (about twice a town house's size), and
        // fill-in trees take over the ground its crown covered.
        const float ShrinkFromPixelsPerTile=180f,ShrinkFullPixelsPerTile=1100f,MinStature=.14f;
        const float FillPerShrink=1.6f;

        const float StreetStart=460f;

        // Display scale only. The authoritative model, source slot and harvest yield stay in map units.
        // Log interpolation avoids a step when a surveyed settlement unlocks the last zoom stops.
        internal static float StreetScale(float pixels,float metresPerTile,float ordinary,float metres,float endPixelsPerMetre)
        {
            if(metresPerTile<=0 || pixels<=StreetStart)return ordinary;
            float target=metres/metresPerTile;
            float end=Mathf.Max(StreetStart*1.6f,metresPerTile*endPixelsPerMetre);
            float t=Mathf.Clamp01(Mathf.Log(pixels/StreetStart)/Mathf.Log(end/StreetStart));
            return ordinary*Mathf.Exp(Mathf.Log(target/ordinary)*t*t*(3-2*t));
        }

        internal static float CloseStature(float pixels,float metresPerTile)
        {
            if(metresPerTile>0)
            {
                // A cropped or high-latitude site may represent thousands of
                // metres per tile. Reach human scale by one pixel per metre;
                // linear interpolation left a 10 m tree over 500 m tall there.
                float scale=FlatTreeInstance.MetresPerReferenceTile/metresPerTile;
                float start=Mathf.Min(120f,metresPerTile*.45f);
                if(pixels<=start) return 1;
                if(pixels>=metresPerTile) return scale;
                float tMetres=Mathf.Log(pixels/start)/Mathf.Log(metresPerTile/start);
                return Mathf.Exp(Mathf.Log(scale)*tMetres*tMetres*(3-2*tMetres));
            }
            if(pixels<=ShrinkFromPixelsPerTile)return 1;
            float t=Mathf.Clamp01(Mathf.Log(pixels/ShrinkFromPixelsPerTile)/Mathf.Log(ShrinkFullPixelsPerTile/ShrinkFromPixelsPerTile));
            float town=Mathf.Exp(Mathf.Log(MinStature)*t*t*(3-2*t));
            // Heights authored as 0.136..0.205 tiles become 8..12 metre trees. Shrubs remain smaller.
            return town;
        }

        void Place(FlatTreeInstance tree,double lon,double lat,float heightInTiles,float variation,bool fill,
            float pixels,Rect rect,bool checkedRoad=false,int source=-1)
        {
            float heightPx=heightInTiles*pixels;
            float margin=heightPx*ShadowReach+3;
            if(!fill && street!=null && street.SurveyedTree(tree.Tile,tree.Slot,out var local))
            { lon=local.Longitude;lat=local.Latitude; }
            var location=new PlanetLocation(lon,lat);
            // In the atlas crowns may not obscure the route symbol. At street
            // level allow branches above the pavement; only the trunk must clear it.
            if(!checkedRoad && street==null && nav.StreetCover?.Covers(location,heightInTiles*.32)==true)return;
            StreetFooting planting=default;
            float metres=0;
            if(street!=null)
            {
                // A camera pre-cull can see this frame's tile size while the
                // street clip still belongs to the previous wheel position.
                // Keep physical height independent of both screen scales.
                metres=heightInTiles*streetMetres;
                ProfileFirstPlant(FirstPlant.Trunk,true);
                bool admitted=StreetPlant(tree,location,metres,variation,fill,out planting);
                ProfileFirstPlant(FirstPlant.Trunk,false);
                if(!admitted)return;
            }
            float scale=heightInTiles*tileAngle,yaw=variation*Mathf.PI*2;
            var at=planting.Point;
            var up=Vector3.up;
            var matrix=default(Matrix4x4);
            if(!streetOpaque || !streetReceives)
            {
                // The street and terrain projections can disagree on slopes and
                // near the viewport edges. The street plane already culled its
                // own roots. Only the map-only case needs the second rectangle.
                if(!ProjectRoot(treeBasisCache,source,location,street==null?camera:null,rect,margin,out at,out var frame))return;
                up=frame*Vector3.up;
                if(!nav.IsFlat&&Vector3.Dot(up,camera.transform.position-at)<=0)return;
                matrix=Matrix4x4.TRS(at+up*(scale*.006f),frame*Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0),Vector3.one*scale);
            }
            bool compact=street==null && heightPx<14f;
            bool detailed=CrownDetail(tree,fill,heightInTiles,pixels);
            int variant=Math.Min(2,(int)(variation*3));
            // The smallest trees share one form per species, with orientation, life and wind per instance.
            // Keep the exact same geometry for picking at every scale.
            int key=compact ? 128+(int)tree.Species*2+(tree.IsStump?1:0) :
                (tree.IsStump ? 64+(int)tree.Species*2 : ((int)tree.Species*3+variant)*2)+(detailed?1:0);
            // A forestry crew can unlock metre scale miles from any street.
            // Use the same physical root profile as the lot survey here.
            if (street!=null || (!compact && streetMetres>0 && pixels>=streetMetres)) key+=256;
            if(!compact && !fill && heightPx>=32)
            {
                int fine=key|1;
                if(!groups.ContainsKey(fine))
                {
                    if(!futureTrees.TryGetValue(fine,out var request) || !request.needed && detailed)
                        futureTrees[fine]=(tree.Species,variant,tree.IsStump,street!=null,detailed);
                    key&=~1;
                    detailed=false;
                }
            }
            if(!groups.TryGetValue(key,out var group))group=BuildTreeGroup(key,tree.Species,variant,detailed,tree.IsStump,compact);
            var weather=Weather(tree.Tile);var localWind=LocalWind(tree.Tile,yaw)*.10f;
            var geo=new Vector4((float)lon,(float)lat,yaw,(int)tree.Species);
            var life=new Vector4(weather.x,weather.y,!fill&&tree.FruitReady?1:0,variation);
            var flow=new Vector4(localWind.x,localWind.y,tree.RadiusInTiles/tree.HeightInTiles,tree.IsStump?1:0);
            int block=group.Count/BatchSize,index=group.Count%BatchSize;
            if(block==group.Batches.Count)group.Batches.Add(new Batch());
            var batch=group.Batches[block];
            batch.Matrices[index]=matrix;batch.Geo[index]=geo;batch.Flow[index]=flow;batch.Life[index]=life;batch.Count++;group.Count++;
            if (street!=null)
            {
                batch.Street ??= new Matrix4x4[BatchSize];
                // Most street groups remain clear of buildings. Allocate the
                // extra streams only on first use and reset reused slots.
                if(planting.WallB.w!=0 || batch.WallA!=null)
                {
                    batch.WallA??=new Vector4[BatchSize];
                    batch.WallB??=new Vector4[BatchSize];
                    batch.WallA[index]=planting.WallA;
                    batch.WallB[index]=planting.WallB;
                }
                scale=metres;
                up=Vector3.up;
                at=planting.Point;
                var turn=Quaternion.Euler(0,(yaw+planting.North)*Mathf.Rad2Deg,0);
                if(fallingTree && !fill && !tree.IsStump)
                    turn=street.TipFieldTree(tree.Tile*FlatPhysicalTrees.SlotsPerTile+tree.Slot)*turn;
                batch.Street[index]=matrix=Matrix4x4.TRS(at,turn,Vector3.one*scale);
            }
            if(fill)fillCount++;
            drawn.Add(new Drawn{Tree=tree,Fill=fill,Group=group,Batch=batch,BatchIndex=index,Matrix=matrix,Centre=at+up*(scale*.49f),Scale=scale,Life=life,Geo=geo,Flow=flow});
        }

        void Record(Group group,Batch batch,Material drawMaterial,CommandBuffer streetBuffer=null)
        {
            var buffer=streetBuffer??forest;
            var transforms=streetBuffer==null?batch.Matrices:batch.Street;
            if(SystemInfo.supportsInstancing)
            {
                buffer.DrawMeshInstanced(group.Mesh,0,drawMaterial,0,transforms,batch.Count,batch.Properties);
                return;
            }
            for(int i=0;i<batch.Count;i++)
            {
                single.SetVector(LifeId,batch.Life[i]); single.SetVector(FlowId,batch.Flow[i]); single.SetVector(GeoId,batch.Geo[i]);
                if(streetBuffer!=null)
                {
                    single.SetVector(WallAId,batch.WallA?[i]??default);
                    single.SetVector(WallBId,batch.WallB?[i]??default);
                }
                buffer.DrawMesh(group.Mesh,transforms[i],drawMaterial,0,0,single);
            }
        }

        public bool TryPick(Vector2 screen,out FlatTreeInstance tree)=>TryPick(screen,out tree,out _);

        public bool TryPick(Vector2 screen,out FlatTreeInstance tree,out float rayDistance)
        {
            tree=default;rayDistance=float.PositiveInfinity;
            if(disposed||!CanPickIndividuals||!camera.pixelRect.Contains(screen))return false;
            var ray=camera.ScreenPointToRay(screen);float nearest=float.PositiveInfinity;
            if(street!=null)
            {
                var view=street.Frame;
                ray=new Ray(view.Ground(screen,1024),view.Forward);
                nearest=1024/-view.Forward.y;
                if (street.HouseAt(screen,out float roof)!=null) nearest=Mathf.Min(nearest,roof);
            }
            else if(nav.TryGetPlanetLocation(screen,out var ground)&&nav.TryTownSurface(ground,out var receiver,out _))
                nearest=Vector3.Dot(receiver-ray.origin,ray.direction)+tileAngle*.00004f;
            bool hit=false;
            foreach(var item in drawn)
            {
                if(item.Fill)continue; // only real trees can be picked, felled or harvested
                var offset=item.Centre-ray.origin;float d=Vector3.Dot(offset,ray.direction),bound=item.Scale*1.04f;
                if(d+bound<=0||d-bound>nearest||(offset-ray.direction*d).sqrMagnitude>bound*bound)continue;
                var inverse=item.Matrix.inverse;
                Vector3 origin=inverse.MultiplyPoint3x4(ray.origin),dir=inverse.MultiplyVector(ray.direction);
                var shape=item.Group.Shape;
                var wallA=item.Batch.WallA?[item.BatchIndex]??default;
                var wallB=item.Batch.WallB?[item.BatchIndex]??default;
                if(pickingVertices.Length<shape.Vertices.Length)pickingVertices=new Vector3[shape.Vertices.Length];
                for(int i=0;i<shape.Vertices.Length;i++)
                {
                    Vector3 p=shape.Vertices[i];
                    float part=shape.Parts[i].x;bool leaf=part>.5f&&part<1.5f;
                    float f=leaf?Mathf.Clamp01((item.Life.x-shape.Parts[i].y+.09f)*3.7f)*Mathf.Clamp01(item.Life.x*14):
                        part>1.5f?item.Life.z:1;
                    p=shape.Anchors[i]+(p-shape.Anchors[i])*f;
                    if(street!=null && leaf)
                    {
                        float tip=Mathf.Clamp01((p-shape.Anchors[i]).sqrMagnitude*19f);
                        float ripple=Mathf.Sin(timeDrawn*4.18f+item.Geo.z*3.13f+shape.Parts[i].y*13.73f+p.x*4.5f+p.z*6.1f);
                        float flutter=ripple*tip*Mathf.Min(.155f,Mathf.Abs(item.Flow.x)+Mathf.Abs(item.Flow.y));
                        p.y+=.116f*flutter;
                        p.x-=item.Flow.y*(.62f*flutter);
                        p.z+=item.Flow.x*(.62f*flutter);
                    }
                    float stem=Mathf.Max(0,p.y-.10f),phase=timeDrawn*1.9f+item.Geo.z*2.7f+p.y*3.4f;
                    float along=.66f+.46f*Mathf.Sin(phase),cross=.20f*Mathf.Cos(phase),flex=stem*stem*(leaf?1.27f:1);
                    p.x+=(item.Flow.x*along-item.Flow.y*cross)*flex;
                    p.z+=(item.Flow.y*along+item.Flow.x*cross)*flex;
                    pickingVertices[i]=wallB.w!=0 ? FitStreetTip(p,wallA,wallB) : p;
                }
                for(int k=0;k<shape.Triangles.Length;k+=3)
                {
                    if(!RayTriangle(origin,dir,pickingVertices[shape.Triangles[k]],pickingVertices[shape.Triangles[k+1]],
                        pickingVertices[shape.Triangles[k+2]],out float t)||t>=nearest)continue;
                    nearest=t;tree=item.Tree;hit=true;
                }
            }
            if(hit)
            {
                rayDistance=nearest;
                if(street!=null)
                {
                    // Keep the public hit distance in the camera ray's world units.
                    var surfaceRay=camera.ScreenPointToRay(screen);
                    var geo=nav.TryGetPlanetLocation(screen,out var origin)?origin:nav.ChartCentre;
                    if (!nav.TryTownSurface(geo,out var anchor,out _)) anchor=surfaceRay.GetPoint(camera.nearClipPlane);
                    float groundDepth=Vector3.Dot(anchor-surfaceRay.origin,surfaceRay.direction);
                    rayDistance=Mathf.Max(0,groundDepth+(nearest-1024/-street.Frame.Forward.y)*tileAngle*
                        street.Frame.PixelsPerMetre/nav.PixelsPerTile);
                }
            }
            return hit;
        }

        static bool RayTriangle(Vector3 origin,Vector3 direction,Vector3 a,Vector3 b,Vector3 c,out float t)
        {
            t=0;var e1=b-a;var e2=c-a;var normal=Vector3.Cross(direction,e2);
            float det=Vector3.Dot(e1,normal);if(Mathf.Abs(det)<1e-9f)return false;
            float inv=1/det;var ray=origin-a;float u=Vector3.Dot(ray,normal)*inv;if(u<0||u>1)return false;
            var q=Vector3.Cross(ray,e1);float v=Vector3.Dot(direction,q)*inv;if(v<0||u+v>1)return false;
            t=Vector3.Dot(e2,q)*inv;return t>0;
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;IsDrawingModels=false;
            firstForms=null;
            Camera.onPreCull-=BeforeCamera;Camera.onPostRender-=AfterCamera;
            if(camera)camera.RemoveCommandBuffer(ForestPass,forest);
            forest.Release();
            if(bound){Shader.SetGlobalFloat(ModeId,previousMode);bound=false;}
            foreach(var group in stoneGroups)if(group!=null)Release(group.Mesh);
            DisposeGrass();
            foreach(var group in groups.Values)if(group.Shape!=null)Release(group.Mesh);
            Release(streetCrown);Release(streetCaster);
            foreach(var courtyard in courtyardTrees.Values) Release(courtyard.Mesh);
            courtyardTrees.Clear();
            Release(castShadow);Release(material);
            groups.Clear();drawn.Clear();candidates.Clear();tileWeather.Clear();tileWind.Clear();
        }
        static void Release(UnityEngine.Object o)
        {if(o){if(Application.isPlaying)UnityEngine.Object.Destroy(o);else UnityEngine.Object.DestroyImmediate(o);}}
    }
}
