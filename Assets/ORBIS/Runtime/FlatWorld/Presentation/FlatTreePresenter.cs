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
        public const float ModelPixelsPerTile=152f, PickPixelsPerTile=64f;
        const float SpritePixelsPerTile=36f, KeepModelPixelsPerTile=132f;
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
        readonly Mesh regionalQuad;
        readonly Texture2D crownAtlas;
        static readonly int RegionalId=Shader.PropertyToID("_TreeRegional");
        static readonly int SceneryWeightId=Shader.PropertyToID("_ParchmentSceneryWeight");
        float lastSceneryWeight=1;
        readonly Dictionary<int,Group> groups=new Dictionary<int,Group>();
        readonly List<FlatTreeInstance> candidates=new List<FlatTreeInstance>();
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
        float previousMode,mode,timeDrawn,lastPixels,lastMorph,queryMorph;
        int revision=-1,terrainRevision,lastTileRevision,projectedRevision,lastCullingMask;
        double seasonStamp,queryRadius;
        PlanetLocation queryCentre;
        Vector2 lastCentre;
        Quaternion queryRotation;
        Rect queryRect;
        Matrix4x4 lastVP;
        public bool IsDrawingModels { get; private set; }
        bool regionalSprites;
        int fillCount;
        public int VisibleSprites => regionalSprites ? drawn.Count : 0;
        public bool CanPickIndividuals => (regionalSprites || IsDrawingModels) && nav.PixelsPerTile>=PickPixelsPerTile;
        public int VisibleCount => IsDrawingModels?drawn.Count-fillCount:0;
#if UNITY_EDITOR
        int hiddenTile=-1,hiddenSlot=-1;
        internal void IsolateTreePixels(int tile,int slot,bool hidden)
        {
            hiddenTile=hidden?tile:-1;
            hiddenSlot=hidden?slot:-1;
            hasView=false;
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
            crownAtlas=Resources.Load<Texture2D>("ORBIS/FlatWorld/RegionalTreeCrowns");
            material.SetTexture("_TreeAtlas",crownAtlas);
            castShadow=new Material(material){name="Geographic tree canopy shadows",hideFlags=HideFlags.DontSave,renderQueue=2010};
            castShadow.SetFloat("_TreeContact",2);castShadow.SetFloat("_TreeZWrite",0);
            ConfigureShadowTarget();
            regionalQuad=new Mesh{name="Regional tree crown",hideFlags=HideFlags.DontSave};
            regionalQuad.vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)};
            regionalQuad.normals=new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up};regionalQuad.triangles=new[]{0,1,2,0,2,3};
            regionalQuad.bounds=new Bounds(Vector3.up*.4f,new Vector3(4.4f,1.2f,4.4f));
            camera.AddCommandBuffer(ForestPass,forest);
            Camera.onPreCull+=BeforeCamera;Camera.onPostRender+=AfterCamera;
        }

        void BeforeCamera(Camera rendering)
        {
            if(disposed||rendering!=camera)return;
            ConfigureShadowTarget();
            // Canvas resizing, explicit captures and zoom can change projection
            // between simulation Update and camera culling.
            if (!hasView || !(camera.projectionMatrix*camera.worldToCameraMatrix).Equals(lastVP) ||
                queryRect!=camera.pixelRect || lastCullingMask!=camera.cullingMask) PrepareView(vegetationRequested);
            previousMode=Shader.GetGlobalFloat(ModeId);Shader.SetGlobalFloat(ModeId,mode);bound=true;
            previousGrassWeight=Shader.GetGlobalFloat(GrassWeightId);
            Shader.SetGlobalFloat(GrassWeightId,grassWeight);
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
            if (grassWeight > 0)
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
            Shader.SetGlobalFloat(GrassWeightId,previousGrassWeight);bound=false;
        }

        public void Tick(bool vegetationVisible)
        {
            vegetationRequested=vegetationVisible;
            PrepareView(vegetationVisible);
        }

        void PrepareView(bool vegetationVisible)
        {
            if(disposed||!nav||!camera)return;
            float pixels=nav.PixelsPerTile;
            float sceneryWeight=nav.ParchmentSceneryWeight;
            bool wasModels=IsDrawingModels;
            bool stands=vegetationVisible&&sceneryWeight>0&&world.Facts!=null&&!nav.IsGlobe&&!nav.IsAtlas&&pixels>=SpritePixelsPerTile;
            IsDrawingModels=stands&&nav.IsFlat&&pixels>=(wasModels?KeepModelPixelsPerTile:ModelPixelsPerTile);
            grassWeight=GrassVisibility(pixels)*sceneryWeight;
            if (grassWeight <= 0) { grassCount=0; grassRadius=0; }
            regionalSprites=stands&&!IsDrawingModels&&crownAtlas&&SystemInfo.supportsInstancing;
            mode=!vegetationVisible?3:IsDrawingModels||regionalSprites?2:1;
            if(!IsDrawingModels&&!regionalSprites){if(hasView)forest.Clear();hasView=false;return;}
            var vp=camera.projectionMatrix*camera.worldToCameraMatrix;
            var centre=nav.CenterTile;
            var ground=nav.SurfaceMaterial;
            bool windChanged=IsDrawingModels&&ReadWindSource(ground);
            int treeRevision=FlatPhysicalTrees.Revision(world);
            double stamp=Math.Floor(world.Day*2);
            bool changedState=treeRevision!=revision||terrainRevision!=world.EffectiveTerrainRevision||
                lastTileRevision!=world.TileRevision||seasonStamp!=stamp;
            bool changedView=!hasView||wasModels!=IsDrawingModels||!vp.Equals(lastVP)||centre!=lastCentre||pixels!=lastPixels||lastCullingMask!=camera.cullingMask
                ||nav.Morph!=lastMorph||projectedRevision!=nav.TownSurfaceRevision;
            if(changedState||changedView)
            {
                var loc=PlanetCoordinateSystem.FromMapUV(centre.x/world.Width,centre.y/world.Height);
                double desired=tileAngle*(1.5+.71*camera.pixelRect.size.magnitude/Math.Max(1,pixels));
                bool wider=Distance(loc,queryCentre)+desired>queryRadius*.96;
                bool differentChart=queryRect!=camera.pixelRect||Quaternion.Angle(camera.transform.rotation,queryRotation)>5 ||
                    !hasView || Mathf.Abs(queryMorph-nav.Morph)>.10f;
                if(changedState||differentChart||wider||desired<queryRadius*.50)
                {
                    var rect=camera.pixelRect;
                    // This cap is only a padded broad phase. The minimap inverse avoids a full
                    // terrain-triangle pick at every corner while the wheel is unfolding the map.
                    var footprint=nav.MinimapProjection();
                    for(int j=0;j<3;j++)for(int i=0;i<3;i++)
                    {
                        if(i==1&&j==1)continue;
                        Vector2 uv=footprint.Sample(new Vector2(i-1,j-1));
                        var edge=PlanetCoordinateSystem.FromMapUV(uv.x,uv.y);
                        desired=Math.Max(desired,Distance(loc,edge)+tileAngle);
                    }
                    queryCentre=loc;queryRadius=Math.Min(Math.PI,desired*1.17+tileAngle*.55);
                    queryRotation=camera.transform.rotation;queryRect=rect;queryMorph=nav.Morph;
                    FlatPhysicalTrees.CollectNear(world,loc.Longitude,loc.Latitude,queryRadius,candidates);
                    tileWeather.Clear();tileWind.Clear();
                }
                Rebuild(pixels);
                if (grassWeight > 0) RebuildGrass(loc,pixels,changedState);
                revision=treeRevision;terrainRevision=world.EffectiveTerrainRevision;lastTileRevision=world.TileRevision;seasonStamp=stamp;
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
                castShadow.SetFloat(SceneryWeightId,sceneryWeight);
                lastSceneryWeight=sceneryWeight;
            }
            material.SetFloat(ClockId,timeDrawn);castShadow.SetFloat(ClockId,timeDrawn);
            if (grassWeight > 0) SetGrassClock(timeDrawn);
            if(changedState || changedView || windChanged)
            {
                forest.Clear();
                if ((camera.cullingMask & (1<<layer))==0)return;
                material.SetFloat(RegionalId,regionalSprites?1:0);castShadow.SetFloat(RegionalId,regionalSprites?1:0);
                foreach(var group in groups.Values)
                    foreach(var batch in group.Batches)if(batch.Count>0)Record(group,batch,castShadow);
                RecordGrass(grassShadow);
                RecordGrass(grassMaterial);
                foreach(var group in groups.Values)
                    foreach(var batch in group.Batches)if(batch.Count>0)Record(group,batch,material);
            }
        }

        static double Distance(PlanetLocation a,PlanetLocation b)
        {
            double x=Math.Sin((a.Latitude-b.Latitude)*.5),y=Math.Sin((a.Longitude-b.Longitude)*.5);
            return 2*Math.Asin(Math.Sqrt(Math.Min(1,x*x+y*y*Math.Cos(a.Latitude)*Math.Cos(b.Latitude))));
        }

        Vector2 Weather(FlatTreeInstance tree)
        {
            if(tileWeather.TryGetValue(tree.Tile,out var climate))return climate;
            FlatEcology.SampleSurfaceSeason(world,tree.Tile,world.Day,out _,out float leaf,out float snow,out _);
            climate=new Vector2(leaf,snow);tileWeather.Add(tree.Tile,climate);return climate;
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

        void Rebuild(float pixels)
        {
            drawn.Clear();fillCount=0;
            foreach(var group in groups.Values)
            {group.Count=0;foreach(var batch in group.Batches)batch.Count=0;}
            var rect=camera.pixelRect;
            float stature=CloseStature(pixels);
            // Fill-in trees per standing tree, growing in one at a time as the camera closes.
            float fill=regionalSprites||stature>=.999f?0:Mathf.Min(MaxFill,(1/stature-1)*FillPerShrink);
            foreach(var tree in candidates)
            {
#if UNITY_EDITOR
                if(tree.Tile==hiddenTile && tree.Slot==hiddenSlot)continue;
#endif
                Place(tree,tree.Longitude,tree.Latitude,tree.HeightInTiles*stature,tree.Variation,false,pixels,rect);
                if(fill<=0||tree.IsStump)continue;
                // The map-scale crown stood for a grove. Scatter it, sunflower-fashion, over that crown.
                uint seed=FMath.Hash(unchecked((uint)tree.Tile*9u+(uint)tree.Slot)^0x51ed27u);
                double cos=Math.Max(.05,Math.Cos(tree.Latitude));
                for(int i=0;i<Mathf.CeilToInt(fill);i++)
                {
                    uint id=FMath.Hash(seed+(uint)i*0x9e3779b9u);
                    float grow=Mathf.Clamp01(fill-i)*(.62f+.5f*FMath.Unit(id^0x2c1bu));
                    float height=tree.HeightInTiles*stature*grow,radius=tree.RadiusInTiles*stature*grow;
                    double reach=tree.RadiusInTiles*(.30+.70*Math.Sqrt((i+.5+.6*FMath.Unit(id^0x7a3u))/MaxFill));
                    double turn=i*2.39996323+tree.Variation*Math.PI*2+.4*FMath.Unit(id^0x1f9u);
                    double lat=tree.Latitude+reach*Math.Sin(turn)*tileAngle,lon=tree.Longitude+reach*Math.Cos(turn)*tileAngle/cos;
                    if(!FlatPhysicalTrees.AllowsUnderstorey(world,lon,lat,height,radius))continue;
                    Place(tree,lon,lat,height,FMath.Unit(id^0x63d5u),true,pixels,rect);
                }
            }
            foreach(var group in groups.Values)foreach(var batch in group.Batches)
            {
                if(batch.Count==0)continue;
                batch.Properties.SetVectorArray(LifeId,batch.Life);batch.Properties.SetVectorArray(GeoId,batch.Geo);
                batch.Properties.SetVectorArray(FlowId,batch.Flow);
            }
        }

        // At map zoom a tree stands for its whole grove and is drawn far larger than life. Closing in
        // on towns it shrinks towards house proportions (about twice a town house's size), and
        // fill-in trees take over the ground its crown covered.
        const float ShrinkFromPixelsPerTile=180f,ShrinkFullPixelsPerTile=1100f,MinStature=.14f;
        const int MaxFill=10;
        const float FillPerShrink=1.6f;

        static float CloseStature(float pixels)
        {
            if(pixels<=ShrinkFromPixelsPerTile)return 1;
            float t=Mathf.Clamp01(Mathf.Log(pixels/ShrinkFromPixelsPerTile)/Mathf.Log(ShrinkFullPixelsPerTile/ShrinkFromPixelsPerTile));
            return Mathf.Exp(Mathf.Log(MinStature)*t*t*(3-2*t));
        }

        void Place(FlatTreeInstance tree,double lon,double lat,float heightInTiles,float variation,bool fill,float pixels,Rect rect)
        {
            float heightPx=heightInTiles*pixels;
            float margin=heightPx*(regionalSprites?2.2f:ShadowReach)+3;
            if(!nav.TryTownSurface(new PlanetLocation(lon,lat),camera,rect,margin,out var at,out var frame))return;
            bool detailed=IsDrawingModels&&heightPx>=18;
            Vector3 up=frame*Vector3.up;
            if(!nav.IsFlat&&Vector3.Dot(up,camera.transform.position-at)<=0)return;
            int variant=Math.Min(2,(int)(variation*3));
            int key=regionalSprites ? -1 : (tree.IsStump?64+(int)tree.Species*2:((int)tree.Species*3+variant)*2)+(detailed?1:0);
            if(!groups.TryGetValue(key,out var group))
            {
                var shape=regionalSprites?null:FlatTreeModels.Build(tree.Species,variant,detailed,tree.IsStump);
                var mesh=regionalSprites?regionalQuad:shape.Upload(tree.IsStump?"Harvested tree stump":tree.Species+" geographic tree");
                if(!regionalSprites)mesh.bounds=new Bounds(new Vector3(0,.5f,0),new Vector3(ShadowReach*2,1.28f,ShadowReach*2));
                group=new Group{Shape=shape,Mesh=mesh};
                groups.Add(key,group);
            }
            float scale=heightInTiles*tileAngle,yaw=variation*Mathf.PI*2;
            var matrix=Matrix4x4.TRS(at+up*(scale*.006f),frame*Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0),Vector3.one*scale);
            var weather=Weather(tree);var localWind=regionalSprites?Vector2.zero:LocalWind(tree.Tile,yaw)*.10f;
            var geo=new Vector4((float)lon,(float)lat,yaw,(int)tree.Species);
            var life=new Vector4(weather.x,weather.y,!fill&&tree.FruitReady?1:0,variation);
            var flow=new Vector4(localWind.x,localWind.y,tree.RadiusInTiles/tree.HeightInTiles,tree.IsStump?1:0);
            int block=group.Count/BatchSize,index=group.Count%BatchSize;
            if(block==group.Batches.Count)group.Batches.Add(new Batch());
            var batch=group.Batches[block];
            batch.Matrices[index]=matrix;batch.Geo[index]=geo;batch.Flow[index]=flow;batch.Life[index]=life;batch.Count++;group.Count++;
            if(fill)fillCount++;
            drawn.Add(new Drawn{Tree=tree,Fill=fill,Group=group,Batch=batch,BatchIndex=index,Matrix=matrix,Centre=at+up*(scale*.49f),Scale=scale,Life=life,Geo=geo,Flow=flow});
        }

        void Record(Group group,Batch batch,Material drawMaterial)
        {
            if(SystemInfo.supportsInstancing)
            {
                forest.DrawMeshInstanced(group.Mesh,0,drawMaterial,0,batch.Matrices,batch.Count,batch.Properties);
                return;
            }
            for(int i=0;i<batch.Count;i++)
            {
                single.SetVector(LifeId,batch.Life[i]); single.SetVector(FlowId,batch.Flow[i]); single.SetVector(GeoId,batch.Geo[i]);
                forest.DrawMesh(group.Mesh,batch.Matrices[i],drawMaterial,0,0,single);
            }
        }

        public bool TryPick(Vector2 screen,out FlatTreeInstance tree)=>TryPick(screen,out tree,out _);

        public bool TryPick(Vector2 screen,out FlatTreeInstance tree,out float rayDistance)
        {
            tree=default;rayDistance=float.PositiveInfinity;
            if(disposed||!CanPickIndividuals||!camera.pixelRect.Contains(screen))return false;
            var ray=camera.ScreenPointToRay(screen);float nearest=float.PositiveInfinity;
            if(nav.TryGetPlanetLocation(screen,out var ground)&&nav.TryTownSurface(ground,out var receiver,out _))
                nearest=Vector3.Dot(receiver-ray.origin,ray.direction)+tileAngle*.00004f;
            bool hit=false;
            foreach(var item in drawn)
            {
                if(item.Fill)continue; // only real trees can be picked, felled or harvested
                var offset=item.Centre-ray.origin;float d=Vector3.Dot(offset,ray.direction),bound=item.Scale*1.04f;
                if(d+bound<=0||d-bound>nearest||(offset-ray.direction*d).sqrMagnitude>bound*bound)continue;
                var inverse=item.Matrix.inverse;
                Vector3 origin=inverse.MultiplyPoint3x4(ray.origin),dir=inverse.MultiplyVector(ray.direction);
                if(regionalSprites)
                {
                    if(Mathf.Abs(dir.y)<1e-8f)continue;
                    float hitTime=((item.Tree.IsStump?.07f:.52f)-origin.y)/dir.y;
                    if(hitTime<=0||hitTime>=nearest)continue;
                    Vector3 point=origin+dir*hitTime;
                    float u=.5f+point.x/1.6f,v=.5f+point.z/1.6f;
                    if(u<0||u>1||v<0||v>1)continue;
                    float stage=item.Tree.IsStump?3:Mathf.Clamp01(item.Life.x)*2;
                    int low=Mathf.FloorToInt(stage),high=Mathf.CeilToInt(stage);
                    float atlasU=((int)item.Tree.Species+u)/8;
                    float alpha=crownAtlas.GetPixelBilinear(atlasU,(low+v)/4).a;
                    if(high!=low)alpha=Mathf.Lerp(alpha,crownAtlas.GetPixelBilinear(atlasU,(high+v)/4).a,stage-low);
                    if(alpha<.36f)continue;
                    nearest=hitTime;tree=item.Tree;hit=true;continue;
                }
                var shape=item.Group.Shape;
                if(pickingVertices.Length<shape.Vertices.Length)pickingVertices=new Vector3[shape.Vertices.Length];
                for(int i=0;i<shape.Vertices.Length;i++)
                {
                    Vector3 p=shape.Vertices[i];
                    float part=shape.Parts[i].x;bool leaf=part>.5f&&part<1.5f;
                    float f=leaf?Mathf.Clamp01((item.Life.x-shape.Parts[i].y+.09f)*3.7f)*Mathf.Clamp01(item.Life.x*14):
                        part>1.5f?item.Life.z:1;
                    p=shape.Anchors[i]+(p-shape.Anchors[i])*f;
                    float stem=Mathf.Max(0,p.y-.10f),phase=timeDrawn*1.9f+item.Geo.z*2.7f+p.y*3.4f;
                    float along=.66f+.46f*Mathf.Sin(phase),cross=.20f*Mathf.Cos(phase),flex=stem*stem*(leaf?1.27f:1);
                    p.x+=(item.Flow.x*along-item.Flow.y*cross)*flex;
                    p.z+=(item.Flow.y*along+item.Flow.x*cross)*flex;pickingVertices[i]=p;
                }
                for(int k=0;k<shape.Triangles.Length;k+=3)
                {
                    if(!RayTriangle(origin,dir,pickingVertices[shape.Triangles[k]],pickingVertices[shape.Triangles[k+1]],
                        pickingVertices[shape.Triangles[k+2]],out float t)||t>=nearest)continue;
                    nearest=t;tree=item.Tree;hit=true;
                }
            }
            if(hit)rayDistance=nearest;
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
            Camera.onPreCull-=BeforeCamera;Camera.onPostRender-=AfterCamera;
            if(camera)camera.RemoveCommandBuffer(ForestPass,forest);
            forest.Release();
            if(bound){Shader.SetGlobalFloat(ModeId,previousMode);Shader.SetGlobalFloat(GrassWeightId,previousGrassWeight);bound=false;}
            DisposeGrass();
            foreach(var group in groups.Values)if(group.Shape!=null)Release(group.Mesh);
            Release(regionalQuad);Release(castShadow);Release(material);
            groups.Clear();drawn.Clear();candidates.Clear();tileWeather.Clear();tileWind.Clear();
        }
        static void Release(UnityEngine.Object o)
        {if(o){if(Application.isPlaying)UnityEngine.Object.Destroy(o);else UnityEngine.Object.DestroyImmediate(o);}}
    }
}
