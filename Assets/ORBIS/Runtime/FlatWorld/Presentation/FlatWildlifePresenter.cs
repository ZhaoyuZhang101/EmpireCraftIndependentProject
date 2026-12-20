using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Orbis.Planet;

namespace Orbis.Flat
{
    /// <summary>Persistent actors, with articulated field models and a distant map representation.</summary>
    public sealed partial class FlatWildlifePresenter : MonoBehaviour
    {
        static readonly string[] SpeciesNames={"","兔子","鹿","鸟","蝴蝶"};
        static readonly string[] StateNames={"休息","闲逛","寻找食物","进食","寻找休息处","睡觉"};
        static readonly string[] StormModeNames={"","顺风伏低行进","避风蹲伏","顶风俯身行进"};
        public const byte StormModeCalm=0,StormModeSeekingShelter=1,StormModeSheltered=2,StormModeBracingHeadwind=3;
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Vector2> pixels=new List<Vector2>(),geography=new List<Vector2>();
        readonly List<Vector4> actors=new List<Vector4>(),states=new List<Vector4>(),motion=new List<Vector4>(),cellMappings=new List<Vector4>();
        readonly List<int> indices=new List<int>();
        readonly StringBuilder description=new StringBuilder(256);
        WorldData world;
        FlatScrollNavigator navigation;
        FlatMapRenderer map;
        Camera viewCamera;
        Mesh mesh;
        Material material;
#if UNITY_EDITOR
        readonly FlatShaderPreview editorPreview = new FlatShaderPreview();
#endif
        MeshRenderer display;
        FlatWildlifeModel models;
        readonly WildlifeVisibilityIndex visibility=new();
        bool indexed;
        struct MapHit { public WildlifeActor Actor; public Vector2 Center, Right, Up; public float Depth; }
        readonly List<MapHit> mapHits=new List<MapHit>();
        public int ModeledActors => models?.Count ?? 0;
        Vector2[] previousPositions,directions,stormWinds;
        int[] actorIds;
        float[] screenFacing;
        byte[] stormModes;
        bool renderNatural,motionAdvanced;
        public FlatWildlifeSimulation Simulation {get;private set;}
        public FlatWildlifePathfinder Pathfinder {get;private set;}
        public int VisibleActors {get;private set;}
        public byte GetActorStormMode(int index)=>stormModes!=null&&(uint)index<stormModes.Length?stormModes[index]:StormModeCalm;
        public Vector2 GetActorStormWind(int index)=>stormWinds!=null&&(uint)index<stormWinds.Length?stormWinds[index]:Vector2.zero;

        // Exact CPU mirror of FlatCycloneWind.cginc so wildlife presentation shares the identical published storm field (zero allocations).
        public static Vector2 SamplePublishedCycloneWind(double u,double v,Vector4 cycloneNorth,Vector4 cycloneSouth)
        {
            if(cycloneNorth.w+cycloneSouth.w<=.025f)return Vector2.zero;
            double lon=(u-.5)*Math.PI*2.0,lat=(v-.5)*Math.PI;
            double sl=Math.Sin(lon),cl=Math.Cos(lon),sp=Math.Sin(lat),cp=Math.Cos(lat);
            var up=new Vector3((float)(sl*cp),(float)sp,(float)(cl*cp));
            var east=new Vector3((float)cl,0f,(float)(-sl));
            var north=new Vector3((float)(-sp*sl),(float)cp,(float)(-sp*cl));
            Vector3 flow=EvaluateCycloneWind3D(up,cycloneNorth,1f)+EvaluateCycloneWind3D(up,cycloneSouth,-1f);
            return new Vector2(Vector3.Dot(east,flow),Vector3.Dot(north,flow));
        }

        static Vector3 EvaluateCycloneWind3D(Vector3 up,Vector4 centre,float spin)
        {
            float strength=centre.w;
            if(strength<=.025f)return Vector3.zero;
            var c=new Vector3(centre.x,centre.y,centre.z);
            float distance=(up-c).magnitude;
            float extent=Mathf.Lerp(.115f,.218f,Mathf.Sqrt(Mathf.Clamp01(strength)));
            if(distance>=extent*1.15f)return Vector3.zero;
            float r=distance/extent;
            Vector3 inward=c-up*Vector3.Dot(up,c);
            float inSq=inward.sqrMagnitude;
            inward/=Mathf.Sqrt(Mathf.Max(1e-7f,inSq));
            float s0=Smoothstep(.015f,.12f,r),s1=Smoothstep(.16f,1.15f,r);
            float speed=strength*s0*(1f-s1);
            return (Vector3.Cross(inward,up)*spin+inward*.23f)*(speed*1.9f);
        }

        static float Smoothstep(float edge0,float edge1,float x)
        {
            float t=Mathf.Clamp01((x-edge0)/Mathf.Max(1e-6f,edge1-edge0));
            return t*t*(3f-2f*t);
        }

        void EnsureActorBuffers()
        {
            int n=world?.Wildlife?.Count??0;
            bool same=previousPositions!=null&&actorIds!=null&&previousPositions.Length==n;
            if(same)
            {
                for(int i=0;i<n;i++)if(actorIds[i]!=world.Wildlife[i].Id){same=false;break;}
            }
            if(same)return;
            indexed=false;
            previousPositions=new Vector2[n];directions=new Vector2[n];stormWinds=new Vector2[n];
            actorIds=new int[n];screenFacing=new float[n];stormModes=new byte[n];
            for(int i=0;i<n;i++)
            {
                var actor=world.Wildlife[i];
                actorIds[i]=actor.Id;
                previousPositions[i]=new Vector2((float)actor.X,(float)actor.Y);
                directions[i]=new Vector2(actor.Facing,0);
                screenFacing[i]=actor.Facing;
            }
        }

        public void Initialize(WorldData data,FlatScrollNavigator navigator,FlatMapRenderer renderer,Camera camera)
        {
            world=data;navigation=navigator;map=renderer;viewCamera=camera;
            Pathfinder=gameObject.AddComponent<FlatWildlifePathfinder>();Pathfinder.Initialize(world);
            Simulation=new FlatWildlifeSimulation(world,Pathfinder);
            EnsureActorBuffers();
            var shader=Resources.Load<Shader>("ORBIS/FlatWorld/WildlifeActors");
            if(!shader||!shader.isSupported)throw new InvalidOperationException("WildlifeActors shader is unavailable.");
            material=new Material(shader){name="ORBIS simulated wildlife"};
            mesh=new Mesh{name="Batched wildlife actors",indexFormat=IndexFormat.UInt32};mesh.MarkDynamic();
            var go=new GameObject("Wildlife actor artwork",typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(transform,false);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;display=go.GetComponent<MeshRenderer>();display.sharedMaterial=material;
            display.shadowCastingMode=ShadowCastingMode.Off;display.receiveShadows=false;display.enabled=false;
            models=new FlatWildlifeModel(transform);
            map.Material.SetFloat("_WildlifeActors",1);
            Camera.onPreCull+=BeforeCameraRender;
        }
        // Time only presentation and pre-cull. Simulation has its own budget.
        partial void ProfileWildlife(bool begin);
        public void Tick(float seconds,double calendarDay,Vector3 sun,bool natural,float pathWaitSeconds=-1)
        {
            Simulation.Tick(seconds,calendarDay,pathWaitSeconds>=0?pathWaitSeconds:seconds);
            ProfileWildlife(true);
            EnsureActorBuffers();
            renderNatural=natural;motionAdvanced=seconds>0;
            UpdateStormPresentationState();
            ProfileWildlife(false);
        }

        // Pure presentation classification reusing pre-allocated buffers (zero GC, zero coordinate/path mutation).
        void UpdateStormPresentationState()
        {
            Vector4 cycN=map&&map.Sky?map.Sky.PublishedCycloneNorth:Vector4.zero;
            Vector4 cycS=map&&map.Sky?map.Sky.PublishedCycloneSouth:Vector4.zero;
            bool anyStorm=cycN.w+cycS.w>.025f;
            int count=world.Wildlife.Count;
            visibility.Reset(world.Width,world.Height,count);
            indexed=true;
            for(int i=0;i<count;i++)
            {
                var actor=world.Wildlife[i];
                visibility.Add(i,actor.X,actor.Y);
                TrackTravel(i,actor);
                if(!anyStorm)
                {
                    stormWinds[i]=Vector2.zero;
                    stormModes[i]=StormModeCalm;
                    continue;
                }
                Vector2 wind=SamplePublishedCycloneWind(actor.X/world.Width,actor.Y/world.Height,cycN,cycS);
                stormWinds[i]=wind;
                float windMag=wind.magnitude;
                float storm=Smoothstep(.22f,1.20f,windMag);
                if(storm<.08f)
                {
                    stormModes[i]=StormModeCalm;
                    continue;
                }
                Vector2 windDir=windMag>1e-4f?wind/windMag:Vector2.right;
                int tile=FlatWildlifeSimulation.Tile(world,actor);
                bool sheltered=IsTileSheltered(tile,windDir);
                bool moving=actor.MoveSpeed>.001f;
                if(sheltered||!moving)
                {
                    stormModes[i]=StormModeSheltered;
                }
                else
                {
                    float headwind=-Vector2.Dot(directions[i],windDir);
                    stormModes[i]=headwind>.20f?StormModeBracingHeadwind:StormModeSeekingShelter;
                }
            }
        }

        bool IsTileSheltered(int tile,Vector2 windDir)
        {
            if(world?.Facts==null||tile<0||tile>=world.Count)return false;
            var veg=world.Facts.Vegetation[tile];
            return (veg>=VegetationCover.SeasonalForest&&veg<=VegetationCover.TropicalRainforest)||veg==VegetationCover.Shrubland;
        }
        static readonly Unity.Profiling.ProfilerMarker wildlifeCull=new("ORBIS.Wildlife.PreCull");
        static readonly Unity.Profiling.ProfilerMarker wildlifeSetup=new("ORBIS.Wildlife.Prepare");
        static readonly Unity.Profiling.ProfilerMarker wildlifeModels=new("ORBIS.Wildlife.ProjectModel");
        static readonly Unity.Profiling.ProfilerMarker wildlifeSprites=new("ORBIS.Wildlife.Sprites");

        void BeforeCameraRender(Camera camera)
        {
            if(camera!=viewCamera||!isActiveAndEnabled)return;
            using var measure=wildlifeCull.Auto();
            ProfileWildlife(true);
            RefreshArtwork();
            ProfileWildlife(false);
        }
        void RefreshArtwork(bool input=false)
        {
            // A direct pick may follow a harvest between Tick and pre-cull.
            if(input || !indexed || actorIds.Length!=world.Wildlife.Count)
            {
                EnsureActorBuffers();
                UpdateStormPresentationState();
            }
            VisibleActors=0;
            mapHits.Clear();
            models.Begin(navigation);
            bool visible=renderNatural&&navigation.IsFlat&&navigation.DetailWeight>.001f;
            if(!visible){models.End();display.enabled=false;return;}
            wildlifeSetup.Begin();
            material.CopyPropertiesFromMaterial(navigation.SurfaceMaterial);
            material.renderQueue=(int)RenderQueue.Transparent-10;
            material.SetFloat("_WildlifeOcclusionReady",1);
            material.SetFloat("_LocalPhysicalArtwork",navigation.IsAtlas?0:1);
#if UNITY_EDITOR
            if(navigation.UsingShaderPreview)material.EnableKeyword("ORBIS_PREVIEW");
            var draw = editorPreview.ForDraw(material, 0);
            if (display.sharedMaterial != draw) display.sharedMaterial = draw;
#endif
            vertices.Clear();pixels.Clear();actors.Clear();states.Clear();geography.Clear();motion.Clear();cellMappings.Clear();indices.Clear();
            float tileAngle=(float)(PlanetCoordinateSystem.Tau/world.Width), pixelScale=tileAngle/32f;
            float pixelsPerTile=navigation.PixelsPerTile;
            float metre=navigation.StreetModelScale(FlatScrollNavigator.RegionalMetre,1f);
            float pixelsPerMetre=pixelsPerTile*metre;
            bool allowModels=!navigation.IsAtlas&&models.Supported;
            var centre=navigation.LocalFrame.Up;
            double reach=Math.Min(Math.PI,tileAngle*(3+.85*viewCamera.pixelRect.size.magnitude/pixelsPerTile));
            double minimumDot=Math.Cos(reach);
            uint seed=FMath.Seed(world.Seed);
            Vector3 screenRight=viewCamera.transform.right*pixelScale,screenUp=viewCamera.transform.up*pixelScale;
            var chart=navigation.ChartCentre;
            var nearby=navigation.IsAtlas || reach>=Math.PI*.5 ? null :
                visibility.Query(PlanetCoordinateSystem.MapU(chart),PlanetCoordinateSystem.MapV(chart),reach);
            int length=nearby?.Count ?? world.Wildlife.Count;
            wildlifeSetup.End();
            for(int cursor=0;cursor<length;cursor++)
            {
                int i=nearby==null ? cursor : nearby[cursor];
                var actor=world.Wildlife[i];
                var location=PlanetCoordinateSystem.FromMapUV(actor.X/world.Width,actor.Y/world.Height);
                var frame=PlanetCoordinateSystem.LocalFrame(location,default,1);
                if(!navigation.IsAtlas&&PlanetVector.Dot(centre,frame.Up)<minimumDot)continue;
                // The background herd keeps moving, but the flat map must not
                // composite a pasture animal on top of an occupied rooftop.
                if(navigation.StreetCover?.Covers(location,.003)==true)continue;
                var size=FlatWildlifeModel.Dimensions(actor.Species);
                float variant=FMath.Unit((uint)actor.Id^seed);
                int tile=FlatWildlifeSimulation.Tile(world,actor);
                float projected=Mathf.Max(size.Length,size.Span)*pixelsPerMetre;
                if(allowModels&&projected>=size.DetailPixels
                    &&TryShowModel(i,actor,location,size,pixelsPerMetre,tileAngle*metre,variant,tile))continue;
                if(!navigation.TryActorSurface(location,out var ground,out var east,out var north,out var cellAxes))continue;
                var viewport=viewCamera.WorldToViewportPoint(ground);
                if(viewport.z<0||viewport.x<-.1f||viewport.x>1.1f||viewport.y<-.1f||viewport.y>1.1f)continue;
                // Only warm a visible sprite approaching its model threshold.
                if(allowModels&&projected>=size.DetailPixels*.75f)models.Warm(actor.Species);
                var travel=east*directions[i].x+north*directions[i].y;
                var right=screenRight;var up=screenUp;
                float facing=actor.Facing;
                float span=actor.Species==WildlifeSpecies.Deer?8.5f:actor.Species==WildlifeSpecies.Rabbit?6.5f:6;
                if(navigation.IsAtlas)
                {
                    if(actor.MoveSpeed>.001f&&Math.Abs(travel.x)>.01f)screenFacing[i]=travel.x<0?-1:1;
                    facing=screenFacing[i];
                }
                else
                {
                    float latitudeScale=Mathf.Max(.000001f,(float)Math.Cos(location.Latitude));
                    FlatGlobeGeometry.LocalArtworkAxes(cellAxes,latitudeScale,out var eastPixel,out var northPixel);
                    right=screenRight*eastPixel.x+screenUp*eastPixel.y;
                    up=screenRight*northPixel.x+screenUp*northPixel.y;
                    // Artwork, shadows, travel and the occluder's geographic lookup share these axes.
                    travel=new Vector2(directions[i].x*latitudeScale,directions[i].y).normalized;
                    cellAxes=new Vector4(1f/32,0,0,latitudeScale/32);
                }
                // Measure the actual projected sprite axes, including an oblique atlas copy.
                // Shadow, footfalls, occlusion lookup and pick footprint share this scale.
                Vector3 rootPixel=viewCamera.WorldToScreenPoint(ground);
                Vector2 projectedRight=viewCamera.WorldToScreenPoint(ground+right)-rootPixel;
                Vector2 projectedUp=viewCamera.WorldToScreenPoint(ground+up)-rootPixel;
                float artworkPixels=2*span*Mathf.Max(projectedRight.magnitude,projectedUp.magnitude);
                float fit=Mathf.Min(1,size.DetailPixels/Mathf.Max(.001f,artworkPixels));
                right*=fit;up*=fit;cellAxes*=fit;
                // Presentation-only storm posture adjustments (never mutates authoritative simulation state or coordinates):
                // stationary/sheltered actors turn to brace into gales; flying birds/butterflies hunker down in severe winds.
                Vector2 localWind=stormWinds[i];
                float renderSpeed=actor.MoveSpeed;
                float stormStrength=Smoothstep(.22f,1.20f,localWind.magnitude);
                if(stormStrength>=.35f)
                {
                    if(actor.Species==WildlifeSpecies.Bird||actor.Species==WildlifeSpecies.Butterfly)
                        renderSpeed=0f;
                    if(renderSpeed<=.001f&&Mathf.Abs(localWind.x)>.05f)
                        facing=localWind.x<0f?1f:-1f;
                }
                var actorData=new Vector4((float)actor.Species,facing,actor.AnimationTime,variant);
                var stateData=new Vector4((float)actor.State,renderSpeed,navigation.DetailWeight,world.Facts.Wetness[tile]);
                var geoData=new Vector2((float)(actor.X/world.Width),(float)(actor.Y/world.Height));
                var motionData=new Vector4(travel.x,travel.y,actor.Activity,actor.LocalTemperature);
                if(FlatHarvestResources.IsHuntable(actor.Species))
                {
                    mapHits.Add(new MapHit { Actor=actor,Center=rootPixel,Depth=rootPixel.z,
                        Right=projectedRight*(fit*span),Up=projectedUp*(fit*(actor.Species==WildlifeSpecies.Bird?6:5)) });
                }
                int start=vertices.Count;
                AddVertex(ground,right,up,new Vector2(-24,-24),actorData,stateData,geoData,motionData,cellAxes);
                AddVertex(ground,right,up,new Vector2(24,-24),actorData,stateData,geoData,motionData,cellAxes);
                AddVertex(ground,right,up,new Vector2(-24,24),actorData,stateData,geoData,motionData,cellAxes);
                AddVertex(ground,right,up,new Vector2(24,24),actorData,stateData,geoData,motionData,cellAxes);
                indices.Add(start);indices.Add(start+2);indices.Add(start+1);indices.Add(start+1);indices.Add(start+2);indices.Add(start+3);
                VisibleActors++;
            }
            models.End();
            display.enabled=VisibleActors>0;
            if(display.enabled)
            {
                using var measure=wildlifeSprites.Auto();
                mesh.Clear();mesh.SetVertices(vertices);mesh.SetUVs(0,pixels);mesh.SetUVs(1,actors);mesh.SetUVs(2,states);
                mesh.SetUVs(3,geography);mesh.SetUVs(4,motion);mesh.SetUVs(5,cellMappings);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
            }
            VisibleActors+=models.Count;
        }
        void TrackTravel(int i,WildlifeActor actor)
        {
            var current=new Vector2((float)actor.X,(float)actor.Y);
            var delta=current-previousPositions[i];delta.x=(float)FlatScrollMath.Shortest(delta.x,world.Width);
            if(motionAdvanced&&delta.sqrMagnitude>1e-12f)directions[i]=delta.normalized;
            previousPositions[i]=current;
        }

        bool TryShowModel(int i,WildlifeActor actor,PlanetLocation location,
            FlatWildlifeModel.SpeciesSize size,float pixelsPerMetre,float radiansPerMetre,float variant,int tile)
        {
            using var measure=wildlifeModels.Auto();
            if(!navigation.TryTownSurface(location,out var ground,out var terrainRotation))return false;
            var p=viewCamera.WorldToViewportPoint(ground);
            if(p.z<=0||p.x<-.1f||p.x>1.1f||p.y<-.1f||p.y>1.1f)return false;
            var heading=new Vector2(directions[i].x*(float)Math.Cos(location.Latitude),directions[i].y);
            if(stormModes[i]==StormModeSheltered&&stormWinds[i].sqrMagnitude>.01f)heading=-stormWinds[i];
            if(heading.sqrMagnitude<1e-10f)heading=new Vector2(actor.Facing,0);
            var yaw=Quaternion.Euler(0,Mathf.Atan2(heading.x,heading.y)*Mathf.Rad2Deg,0);
            var rotation=terrainRotation*yaw;
            if(!size.Resolves(Quaternion.Inverse(rotation)*viewCamera.transform.forward,pixelsPerMetre))return false;
            var forward=yaw*Vector3.forward;
            models.Show(actor,ground,rotation,radiansPerMetre,
                new Vector2((float)(actor.X/world.Width),(float)(actor.Y/world.Height)),new Vector2(forward.x,forward.z),
                stormModes[i],variant,world.Facts.Wetness[tile]);
            return true;
        }

        public bool TryPickPrey(Vector2 screen,out WildlifeActor actor) => TryPickPrey(screen,out actor,out _);

        public bool TryPickPrey(Vector2 screen,out WildlifeActor actor,out float rayDistance)
        {
            actor=null; rayDistance=float.PositiveInfinity;
            if(!isActiveAndEnabled||!renderNatural||!navigation||!navigation.IsFlat||!viewCamera||!viewCamera.pixelRect.Contains(screen)) return false;
            // Input can arrive after a zoom or atlas switch and before Camera.onPreCull.
            RefreshArtwork(true);
            var ray=viewCamera.ScreenPointToRay(screen);
            models.TryPick(ray,world.Wildlife,out actor,out rayDistance);
            float bestRadius=float.PositiveInfinity;
            foreach(var hit in mapHits)
            {
                Vector2 p=screen-hit.Center;
                float det=hit.Right.x*hit.Up.y-hit.Up.x*hit.Right.y;
                if(Mathf.Abs(det)<.001f)continue;
                float x=(p.x*hit.Up.y-p.y*hit.Up.x)/det,y=(hit.Right.x*p.y-hit.Right.y*p.x)/det;
                float radius=x*x+y*y;
                if(radius>1||!world.Wildlife.Contains(hit.Actor))continue;
                var point=viewCamera.ScreenToWorldPoint(new Vector3(screen.x,screen.y,hit.Depth));
                float distance=Vector3.Dot(point-ray.origin,ray.direction);
                if(distance>=0&&(distance<rayDistance||distance==rayDistance&&radius<bestRadius))
                {actor=hit.Actor;rayDistance=distance;bestRadius=radius;}
            }
            if(actor!=null&&navigation.TryGetPlanetLocation(screen,out var location)&&navigation.TryTownSurface(location,out var ground,out _))
            {
                float tolerance=(float)(PlanetCoordinateSystem.Tau/world.Width)*.0003f;
                if(rayDistance>Vector3.Dot(ground-ray.origin,ray.direction)+tolerance)
                { actor=null;rayDistance=float.PositiveInfinity; }
            }
            return actor!=null;
        }

        void AddVertex(Vector3 centre,Vector3 right,Vector3 up,Vector2 pixel,Vector4 actor,Vector4 state,Vector2 geographic,Vector4 movement,Vector4 mapping)
        {
            vertices.Add(centre+right*pixel.x+up*pixel.y);pixels.Add(pixel);
            actors.Add(actor);states.Add(state);geography.Add(geographic);motion.Add(movement);
            cellMappings.Add(mapping);
        }
        public string DescribeTile(int tile)
        {
            description.Clear();int shown=0;
            for(int i=0;i<world.Wildlife.Count;i++)
            {
                var actor=world.Wildlife[i];
                if(FlatWildlifeSimulation.Tile(world,actor)!=tile)continue;
                byte sMode=GetActorStormMode(i);
                description.Append("\n").Append(SpeciesNames[(int)actor.Species]).Append(" #").Append(actor.Id).Append(" · ").Append(StateNames[(int)actor.State]);
                if(sMode>0&&sMode<StormModeNames.Length)description.Append(" · ").Append(StormModeNames[sMode]);
                FlatHarvestResources.YieldOf(actor.Species,out int meat,out int pelts);
                if(meat>0)
                {
                    description.Append(" · 可打猎收获 ").Append(meat).Append(" 肉食");
                    if(pelts>0)description.Append(" / ").Append(pelts).Append(" 兽皮");
                }
                description.Append("\n饥饿 ").Append((actor.Hunger*100).ToString("F0")).Append("% · 疲劳 ").Append((actor.Fatigue*100).ToString("F0")).Append('%');
                if(++shown==4)break;
            }
            return description.ToString();
        }
        void OnDisable()
        {
            if(display) display.enabled=false;
            if(models!=null){ models.Begin(null); models.End(); }
            mapHits.Clear(); VisibleActors=0;
        }

        void OnDestroy()
        {
#if UNITY_EDITOR
            editorPreview.Dispose();
#endif
            Camera.onPreCull-=BeforeCameraRender;
            models?.Dispose();
            Simulation?.Dispose();
            if(mesh)Destroy(mesh);if(material)Destroy(material);
        }
    }
}
