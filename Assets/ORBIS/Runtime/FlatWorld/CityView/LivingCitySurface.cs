using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // One neighbourhood attached to the gameplay camera. The metre-space depth target prevents
    // adjacent building faces sharing a planet-scale depth value, even on a 4096-wide world.
    internal sealed partial class LivingCitySurface : IDisposable
    {
        internal const float StartPpm = 1.28f;
        const CameraEvent Event = CameraEvent.AfterForwardAlpha;
        static readonly int SceneId = Shader.PropertyToID("_LivingCityScene");
        static readonly int ShadowId = Shader.PropertyToID("_CityShadowHeights");
        static readonly int GridId = Shader.PropertyToID("_CityShadowGrid");
        static readonly int UnitId = Shader.PropertyToID("_CityShadowUnit");
        static readonly int ClipId = Shader.PropertyToID("_CityClip");
        static readonly int RadialId = Shader.PropertyToID("_CityRadial");
        static readonly int OpacityId = Shader.PropertyToID("_CityOpacity");
        static readonly int CoverageId=Shader.PropertyToID("_OrbisStreetCoverage");
        readonly CommandBuffer commands;
        readonly CommandBuffer present;
        readonly bool canCover;
        bool early;
        RenderTexture coveredStreets;
        readonly Camera camera;
        readonly Material surface, composite;
        readonly Dictionary<Mesh,List<Matrix4x4>> groups = new Dictionary<Mesh,List<Matrix4x4>>();
        readonly Matrix4x4[] instances = new Matrix4x4[512];
        CityViewResult plan;
        TownSite site;
        string family;
        CityStreetFrame frame;
        float fade;
        bool attached;

        internal bool Visible => attached && fade > .001f;
        internal float StreetOpacity => attached ? fade : 0;
        internal int HousesDrawn { get; private set; }
        internal int Batches { get; private set; }
        internal CityStreetFrame Frame => frame;
        internal CityViewResult Plan => plan;
        internal TownSite Site => site;

        public LivingCitySurface(Camera camera, TownAstarNavigation navigation, FlatTreePresenter trees)
        {
            commands=new CommandBuffer { name = "ORBIS / City streets" };
            present=new CommandBuffer { name = "ORBIS / Street composite" };
            canCover=SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11 &&
                SystemInfo.graphicsShaderLevel>=45;
            this.camera = camera;
            this.trees = trees;
            this.navigation = navigation;
            surface = MakeMaterial("CityStreet", true);
            paving = MakeMaterial("CityStreet", false);
            if (paving) paving.EnableKeyword("CITY_PAVING");
            // GatherRed requires more than the baseline SM4.0 path.
            // Pick the retained local variant only when creating the pair.
            if (surface && paving && SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11 &&
                SystemInfo.graphicsShaderLevel>=45)
            {
                surface.EnableKeyword("CITY_SOFT_SHADOW");
                paving.EnableKeyword("CITY_SOFT_SHADOW");
            }
            composite = MakeMaterial("CityStreetComposite", false);
        }

        static Material MakeMaterial(string path, bool instanced)
        {
            var shader = Resources.Load<Shader>("ORBIS/" + path);
            if (!shader || !shader.isSupported) return null;
            return new Material(shader) { name = path, hideFlags = HideFlags.DontSave, enableInstancing = instanced && SystemInfo.supportsInstancing };
        }

        static readonly Unity.Profiling.ProfilerMarker timePaving=new("ORBIS.Street.Paving");
        static readonly Unity.Profiling.ProfilerMarker timeOutfits=new("ORBIS.Street.Outfits");
        static readonly Unity.Profiling.ProfilerMarker timeJobs=new("ORBIS.Street.Jobs");
        static readonly Unity.Profiling.ProfilerMarker timeBuildings=new("ORBIS.Street.Buildings");
        static readonly Unity.Profiling.ProfilerMarker timeWalls=new("ORBIS.Street.Walls");
        static readonly Unity.Profiling.ProfilerMarker timeAdjacent=new("ORBIS.Street.Adjacent");
        static readonly Unity.Profiling.ProfilerMarker timePlants=new("ORBIS.Street.Plants");
        static readonly Unity.Profiling.ProfilerMarker timeWalking=new("ORBIS.Street.Walking");
        static readonly Unity.Profiling.ProfilerMarker timeTransit=new("ORBIS.Street.Transit");
        static readonly Unity.Profiling.ProfilerMarker timeInteriors=new("ORBIS.Street.Interiors");
        static readonly Unity.Profiling.ProfilerMarker timePeopleInk=new("ORBIS.Street.PeopleInk");
        static readonly Unity.Profiling.ProfilerMarker timeSubmit=new("ORBIS.Street.Submit");
        static readonly Unity.Profiling.ProfilerMarker timeShadow=new("ORBIS.Street.Shadow");
        static readonly Unity.Profiling.ProfilerMarker measureStreet=new("ORBIS.City.Streets");
        // Implemented only by the play probe. Calls disappear from shipped builds.
        partial void ProfileStreetPhase(string stage);
        internal void Tick(FlatScrollNavigator nav, CityMapLayer maps, TownSite focus, float tileAngle, float dt, TownSettlement town = null, float seconds = 0)
        {
            ProfileStreetPhase("start");
            using var zone=measureStreet.Auto();
            var next = focus != null ? maps.StreetPlan(focus.Key) : null;
            float ppm = next != null ? CityMapLayer.PixelsPerMetre(nav, focus, tileAngle) : 0;
            if (next == null || ppm < StartPpm || !surface || !composite || !nav.IsFlat || nav.IsAtlas)
            {
                Hide();
                return;
            }
            string culture = focus.ArchitectureFamily ?? focus.Family ?? "";
            if (!ReferenceEquals(plan, next) || family != culture || site?.Key != focus.Key)
            {
                ResetPlan();
                site = focus;
                family = culture;
                plan = next;
                IndexLots();
            }
            site = focus;
            Town = town ?? Town;
            frame = new CityStreetFrame(nav, camera, site, ppm);
            using (timePaving.Auto())
            {
                StageOutfits();
                PrepareStreets();
            }
            if (!streetBed && !pavingFailed) return;
            float target = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(StartPpm, 2.15f, ppm));
            fade = Mathf.MoveTowards(fade, target, Mathf.Min(.16f, dt * 5));
            if (fade <= 0) { Hide(); return; }
            float opacity=fade*nav.ParchmentSceneryWeight;
            bool cover=canCover && opacity>=1 && !camera.stereoEnabled &&
                !camera.allowDynamicResolution && camera.actualRenderingPath==RenderingPath.Forward &&
                camera.rect==new Rect(0,0,1,1);
            maps.SetPaperOpacity(site.Key, 1 - fade, nav);
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, surface);
            surface.SetMatrix(ClipId, frame.Clip);
            surface.SetVector(RadialId, frame.Radial);
            composite.SetFloat(OpacityId,opacity);
            StreetWeather(nav,tileAngle,seconds);

            commands.Clear();
            Batches = HousesDrawn = 0;
            foreach (var group in groups.Values) group.Clear();
            lanternCount = 0;
            clearCanopies.Clear();
            using (timeOutfits.Auto())
                BeginPeople(seconds);
            using (timeJobs.Auto())
            {
                AdvanceInteriors(dt);
                BeginStreetLife(nav);
                DrawFreight(nav.MovingShipment);
                DrawRail(maps,nav.PassengerDay);
                DrawParcels(Town);
                DrawLabour();
                DrawFold();
            }
            using (timeBuildings.Auto())
                DrawLots();
            using (timeWalls.Auto())
            {
                DrawWalls(maps.SiegeOf(site.Key),dt);
                DrawHeritage();
            }
            ProfileStreetPhase("adjacent");
            using (timeAdjacent.Auto())
            {
                DrawNeighbours(nav,maps,tileAngle,dt);
                DrawRoadSigns();
            }
            // Rebuild only after adjacent sites have supplied their street and lot masks.
            // Tree submission happens before the caster pass. Publish this
            // frame's actual capability instead of consulting the previous RT.
            useStreetShadows=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf);
#if UNITY_EDITOR
            useStreetShadows &= !SkipShadows;
#endif
            ProfileStreetPhase("plants");
            using (timePlants.Auto())
            {
                trees?.TickStreets(this);
                DrawCourtyards();
            }
            var previousFootpaths=routes;
            ProfileStreetPhase("walk");
            using (timeWalking.Auto())
                DrawPeople();
            ProfileStreetPhase("transit");
            using (timeTransit.Auto())
            {
                DrawFieldHands();
                DrawTransit(previousFootpaths!=routes);
            }
            ProfileStreetPhase("finish");
            using (timeInteriors.Auto())
            {
                DrawInside();
                DrawStreetLife();
            }
            using (timePeopleInk.Auto())
            {
                BindLanterns();
                actors?.PrepareStreets(nav.SurfaceMaterial,frame);
            }
            bool shadow;
            using (timeShadow.Auto())shadow=RecordSunShadows();
            var desc = new RenderTextureDescriptor(camera.pixelWidth,camera.pixelHeight,RenderTextureFormat.ARGBHalf,24)
                { msaaSamples=2, sRGB=false };
            desc.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc);
            BindEvents(cover && PrepareCoverage(desc));
            if(early) commands.SetRenderTarget(coveredStreets);
            else
            {
                ReleaseCoverage();
                commands.GetTemporaryRT(SceneId,desc,FilterMode.Bilinear);
                commands.SetRenderTarget(SceneId);
            }
            commands.ClearRenderTarget(true,true,Color.clear);
            using (timeSubmit.Auto())
            {
                DrawStreets(nav);
                Submit(surface, 0);
                if (trees!=null) Batches+=trees.SubmitStreets(commands,false);
                Batches += actors?.SubmitStreet(commands,false,frame.PixelsPerMetre>6) ?? 0;
                SubmitClearRain();
                SubmitWatchEffects();
                ReceiveOnTerrain();
            }
            // Keep the normal premultiplied composite at its original
            // event. Only the independent metre-space image moves earlier.
            // Unity drops command-local temporary targets between events.
            // A street image used in two passes must belong to this camera.
            if(early)
            {
                commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                commands.SetGlobalTexture(SceneId,coveredStreets);
                commands.SetGlobalVector(CoverageId,new Vector4(desc.width,desc.height,0,0));
                present.Clear();
                present.SetGlobalVector(CoverageId,Vector4.zero);
                present.SetGlobalTexture(SceneId,Texture2D.blackTexture);
                present.Blit(coveredStreets,BuiltinRenderTextureType.CameraTarget,composite,0);
            }
            else
            {
                commands.Blit(SceneId,BuiltinRenderTextureType.CameraTarget,composite,0);
                commands.ReleaseTemporaryRT(SceneId);
            }
            if (shadow) commands.ReleaseTemporaryRT(ShadowId);
            ProfileStreetPhase("end");
        }

        bool PrepareCoverage(RenderTextureDescriptor desc)
        {
            if(coveredStreets && coveredStreets.IsCreated() && coveredStreets.width==desc.width &&
               coveredStreets.height==desc.height && coveredStreets.antiAliasing==desc.msaaSamples)return true;
            ReleaseCoverage();
            coveredStreets=new RenderTexture(desc)
            {
                name="ORBIS / Opaque street layer",hideFlags=HideFlags.HideAndDontSave,
                filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
            };
            return coveredStreets.Create();
        }

        void ReleaseCoverage()
        {
            if(!coveredStreets)return;
            present.Clear();
            coveredStreets.Release();
            UnityEngine.Object.Destroy(coveredStreets);
            coveredStreets=null;
        }

        void BindEvents(bool cover)
        {
            if(attached && early==cover)return;
            RemoveEvents();
            early=cover;
            camera.AddCommandBuffer(early ? CameraEvent.BeforeForwardOpaque : Event,commands);
            if(early)camera.AddCommandBuffer(Event,present);
            attached=true;
        }

        void RemoveEvents()
        {
            if(!attached || !camera)return;
            camera.RemoveCommandBuffer(early ? CameraEvent.BeforeForwardOpaque : Event,commands);
            if(early)camera.RemoveCommandBuffer(Event,present);
        }

#if UNITY_EDITOR
        internal bool SkipShadows;
#endif
        bool useStreetShadows;
        internal int ShadowResolution { get; private set; }
        bool RecordSunShadows()
        {
            // Quantising the footprint and its centre keeps the shadow grid anchored
            // in street space during a drag, even when the map camera is oblique.
            int n = frame.PixelsPerMetre < 1 ? 1024 : Mathf.Clamp(Mathf.NextPowerOfTwo(camera.pixelWidth),1024,2048);
            bool enabled = useStreetShadows;
            ShadowResolution = enabled ? n : 0;
            float span = Mathf.Ceil((frame.Radius*2 + 16) / 8) * 8;
            float step = span / n;
            var grid = new Vector4(Mathf.Round(frame.Centre.x/step)*step,Mathf.Round(frame.Centre.z/step)*step,enabled ? 1/span : 0,n);
            surface.SetVector(GridId,grid);
            surface.SetFloat(UnitId,step);
            if (paving)
            {
                paving.SetVector(GridId,grid);
                paving.SetFloat(UnitId,step);
            }
            if (actors!=null)
            {
                actors.StreetMaterial.SetVector(GridId,grid);
                actors.StreetMaterial.SetFloat(UnitId,step);
            }
            trees?.BindStreetShadow(grid,step);
            if (!enabled) return false;
            commands.GetTemporaryRT(ShadowId,n,n,0,FilterMode.Point,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear);
            commands.SetRenderTarget(ShadowId);
            commands.ClearRenderTarget(false,true,Color.clear);
            Submit(surface,1);
            if (bridgeCasters)
            {
                commands.DrawMesh(bridgeCasters,Matrix4x4.identity,surface,0,1);
                Batches++;
            }
            foreach(var peer in adjoining)
            {
                if(!peer.drawing || !peer.bridgeCasters)continue;
                commands.DrawMesh(peer.bridgeCasters,peer.placement,surface,0,1);
                Batches++;
            }
            if (trees!=null) Batches+=trees.SubmitStreets(commands,true);
            Batches += actors?.SubmitStreet(commands,true,false) ?? 0;
            return true;
        }

        void Enqueue(Mesh mesh, Matrix4x4 matrix)
        {
            if (!mesh) return;
            if (districtOwner!=null)
            {
                districtOwner.Enqueue(mesh,placement*matrix);
                return;
            }
            if (!groups.TryGetValue(mesh, out var group)) groups.Add(mesh, group = new List<Matrix4x4>());
            group.Add(matrix);
        }

        void Submit(Material material, int pass)
        {
            foreach (var group in groups)
            {
                var transforms = group.Value;
                if (transforms.Count == 0) continue;
                if (!material.enableInstancing || transforms.Count == 1)
                {
                    for (int i=0; i<transforms.Count; ++i)
                        commands.DrawMesh(group.Key,transforms[i],material,0,pass);
                    Batches += transforms.Count;
                    continue;
                }
                for (int start=0; start<transforms.Count; start+=instances.Length)
                {
                    int n = Math.Min(transforms.Count-start, instances.Length);
                    transforms.CopyTo(start,instances,0,n);
                    commands.DrawMeshInstanced(group.Key,0,material,pass,instances,n);
                    Batches++;
                }
            }
        }

        internal void Hide()
        {
            RemoveEvents();
            present.Clear();
            ReleaseCoverage();
            if (attached) trees?.LeaveStreets(this);
            attached = early = false;
            fade = 0;
            HousesDrawn = Batches = 0;
            commands.Clear();
            if (plan != null) ResetPlan();
            ReleaseDistricts();
        }

        void ResetPlan()
        {
            groups.Clear();
            blocks.Clear();
            occupiedGround.Clear();
            workOrders.Clear(); construction.Clear();
            lotsInFront.Clear();
            scaffoldHits.Clear();
            CloseRoom();
            ReleaseInteriors();
            ReleaseSkyline();
            ReleaseHouses();
            ReleaseYardModels();
            ClearRoadSigns();
            ResetStreetWeather();
            if(lowNeighbour) UnityEngine.Object.Destroy(lowNeighbour);
            lowNeighbour=null;
            ClearFreight();
            ClearTransit();
            ClearRail();
            ClearFold();
            ForgetPlotLocations();
            ReleaseFieldHands();
            ReleasePeople();
            ReleaseHeritage();
            ReleaseWalls();
            ReleaseStreets();
            plan = null;
            site = null;
        }

        public void Dispose()
        {
            Hide();
            commands.Release();
            present.Release();
            if (surface) UnityEngine.Object.Destroy(surface);
            if (openGround) UnityEngine.Object.Destroy(openGround);
            if (paving) UnityEngine.Object.Destroy(paving);
            if (composite) UnityEngine.Object.Destroy(composite);
        }
    }
}
