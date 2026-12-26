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
        readonly Dictionary<Mesh,StreetBatch> groups=new();
        readonly Matrix4x4[] instances = new Matrix4x4[512];
        CityViewResult plan;
        TownSite site;
        string family;
        CityStreetFrame frame;
        float presentedTileScale;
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
            double wallStart=rings?.Count>0 ? Time.realtimeSinceStartupAsDouble : 0;
            var next = focus != null ? maps.StreetPlan(focus.Key) : null;
            float ppm = focus?.Scale>0 ? CityMapLayer.PixelsPerMetre(nav, focus, tileAngle) : 0;
            if (next == null || ppm < StartPpm || !surface || !composite || !nav.IsFlat || nav.IsAtlas)
            {
                if(plan!=null)
                {
                    nextApproach=Time.unscaledTime+.4f;
                    LeaveStreet();
                }
                ApproachCity(nav,maps,focus,town,next,ppm);
                ProfileStreetPhase("end");
                return;
            }
            string culture = focus.ArchitectureFamily ?? focus.Family ?? "";
            if (family!=culture || site?.Key!=focus.Key || site.City!=focus.City || !FollowPublication(next,town))
            {
                SuspendStreet();
                ResetPlan();
                site = focus;
                family = culture;
                plan = next;
                if(wallEntrance!=null && !wallEntrance.Matches(site,plan,family))ClearWallEntrance();
                IndexLots();
            }
            site = focus;
            Town = town ?? Town;
            frame = new CityStreetFrame(nav, camera, site, ppm);
            ProfileStreetPhase("paving");
            bool firstBed=!attached && !drewLots && !streetBed;
            double beganBed=firstBed ? Time.realtimeSinceStartupAsDouble : 0;
            using (timePaving.Auto())
            {
                ProfileStreetPhase("detail");
                StageOutfits();
                ProfileStreetPhase("stage-outfits");
                PrepareStreets();
                // On a cache hit the bed is already available for next tick.
                // Use this request frame to survey the old town's outline.
                if(!streetBed && !pavingFailed && baking!=null &&
                    (!baking.IsCompleted || plan.Era<4 && plan.City.Walls.Count>0))
                {
                    ProfileStreetPhase("detail");
                    // Consume a completed worker result before looking for
                    // synchronous models. Both share a single upload slot.
                    PrepareSkylineEntrance();
                    PrepareEntrance(maps);
                    ProfileStreetPhase("entrance");
                }
            }
            ProfileStreetPhase("scene");
            if (!streetBed && !pavingFailed) { ProfileStreetPhase("end"); return; }
            // Keep the map fully visible for this frame if installing the
            // first road mesh was expensive. The mesh persists, so this can
            // never hold a zoom on a stationary view or defer a live street.
            if(firstBed && streetBed && Time.realtimeSinceStartupAsDouble-beganBed>.005)
            {
                ProfileStreetPhase("end");
                return;
            }
            float target = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(StartPpm, 2.15f, ppm));
            fade = Mathf.MoveTowards(fade, target, Mathf.Min(.16f, dt * 5));
            if (fade <= 0) { Hide(); ProfileStreetPhase("end"); return; }
            float opacity=fade*nav.ParchmentSceneryWeight;
            bool cover=canCover && opacity>=1 && !camera.stereoEnabled &&
                !camera.allowDynamicResolution && camera.actualRenderingPath==RenderingPath.Forward &&
                camera.rect==new Rect(0,0,1,1);
            commands.Clear();
            var desc=new RenderTextureDescriptor(camera.pixelWidth,camera.pixelHeight,RenderTextureFormat.ARGBHalf,24)
                { msaaSamples=NearSurfaceLod.SceneSamples(camera.pixelWidth,camera.pixelHeight,nav.FineStreetQuality),sRGB=false };
            if(desc.msaaSamples>1)desc.msaaSamples=SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc);
            if(!PrepareCoverage(desc))
            {
                // Leave the paper map visible if this device lost its render target.
                SuspendStreet();
                maps.SetPaperOpacity(site.Key,1,nav);
                ProfileStreetPhase("end");
                return;
            }
            BindEvents(cover);
            coverageNav=nav;
            presentedTileScale=nav.PixelsPerTile;
            nav.SetStreetCoverage(streetBed ? opacity : 0);
            PrepareSunTarget(nav.FineStreetQuality);
            maps.SetPaperOpacity(site.Key, 1 - fade, nav);
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, surface);
            surface.SetMatrix(ClipId, frame.Clip);
            surface.SetVector(RadialId, frame.Radial);
            composite.SetFloat(OpacityId,opacity);
            StreetWeather(nav,tileAngle,seconds);

            Batches = HousesDrawn = 0;
            layoutChanged=false;
            foreach(var group in groups.Values)group.Begin();
            lanternCount = 0;
            clearCanopies.Clear();
            ProfileStreetPhase("detail");
            using (timeOutfits.Auto())
                BeginPeople(seconds);
            BeginStreetSounds();
            ProfileStreetPhase("begin-people");
            using (timeJobs.Auto())
            {
                AdvanceInteriors(dt);
                ProfileStreetPhase("detail");
                BeginStreetLife(nav);
                ProfileStreetPhase("street-life");
                DrawFreight(nav.MovingShipment);
                DrawRail(maps,nav.PassengerDay);
                DrawParcels(Town);
                DrawLabour();
                DrawFold();
            }
            ProfileStreetPhase("buildings");
            using (timeBuildings.Auto())
                DrawLots();
            ProfileStreetPhase("walls");
            using (timeWalls.Auto())
            {
                DrawWalls(maps.SiegeOf(site.Key),dt);
                ProfileStreetPhase("detail");
                using(timeHeritage.Auto())DrawHeritage();
                ProfileStreetPhase("heritage");
            }
            ProfileStreetPhase("adjacent");
            using (timeAdjacent.Auto())
            {
                DrawNeighbours(nav,maps,tileAngle,dt);
                DrawRoadSigns();
            }
            // Rebuild only after adjacent sites have supplied their street and lot masks.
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
                ProfileStreetPhase("detail");
                DrawFieldHands();
                ProfileStreetPhase("field-hands");
                ProfileStreetPhase("detail");
                DrawTransit(previousFootpaths!=routes);
                ProfileStreetPhase("transit-step");
                DrawModernStreetLights();
            }
            ProfileStreetPhase("finish");
            PrepareFacade();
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
            using (timeShadow.Auto())RecordSunShadows();
            commands.SetRenderTarget(coveredStreets);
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
            // Both orderings share the same HDR + alpha target. The shadow
            // texture is private to this draw, including on cache hits.
            if(useStreetShadows)commands.SetGlobalTexture(ShadowId,Texture2D.blackTexture);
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
                commands.Blit(coveredStreets,BuiltinRenderTextureType.CameraTarget,composite,0);
            }
            if(wallStart!=0 && rings?.Count>0)PrepareWiderWalls(nav,wallStart);
            ProfileStreetPhase("end");
        }

        bool PrepareCoverage(RenderTextureDescriptor desc)
        {
            if(coveredStreets && coveredStreets.IsCreated() && coveredStreets.width==desc.width &&
               coveredStreets.height==desc.height && coveredStreets.antiAliasing==desc.msaaSamples)return true;
            ReleaseCoverage();
            shadowCurrent=false;
            coveredStreets=new RenderTexture(desc)
            {
                name="ORBIS / Street layer",hideFlags=HideFlags.HideAndDontSave,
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
            Camera.onPostRender+=ConfirmShadow;
            camera.AddCommandBuffer(early ? CameraEvent.BeforeForwardOpaque : Event,commands);
            if(early)camera.AddCommandBuffer(Event,present);
            attached=true;
        }

        void RemoveEvents()
        {
            if(!attached)return;
            Camera.onPostRender-=ConfirmShadow;
            if(!camera)return;
            camera.RemoveCommandBuffer(early ? CameraEvent.BeforeForwardOpaque : Event,commands);
            if(early)camera.RemoveCommandBuffer(Event,present);
        }

#if UNITY_EDITOR
        internal bool SkipShadows;
#endif
        bool useStreetShadows;
        internal int ShadowResolution { get; private set; }
        void RecordSunShadows()
        {
            int n=useStreetShadows ? ShadowResolution : 1024;
            bool enabled=useStreetShadows;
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
            ShadowDraws=0;
            shadowPending=false;
            if (!enabled) return;
            commands.SetGlobalTexture(ShadowId,streetShadow);
            if(!ShadowNeedsDraw(grid))return;
            int before=Batches;
            commands.SetRenderTarget(streetShadow);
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
            ShadowDraws=Batches-before;
        }

        void Enqueue(Mesh mesh, Matrix4x4 matrix)
        {
            if (!mesh) return;
            if (districtOwner!=null)
            {
                districtOwner.Enqueue(mesh,placement*matrix);
                return;
            }
            BatchFor(mesh).Add(matrix);
        }

        void Submit(Material material, int pass)
        {
            foreach (var group in groups)
            {
                int count=group.Value.Count;
                if(count==0)continue;
                var transforms=group.Value.Matrices;
                if (!material.enableInstancing || count == 1)
                {
                    for (int i=0; i<count; ++i)
                        commands.DrawMesh(group.Key,transforms[i],material,0,pass);
                    Batches += count;
                    continue;
                }
                for (int start=0; start<count; start+=instances.Length)
                {
                    int n = Math.Min(count-start, instances.Length);
                    transforms.CopyTo(start,instances,0,n);
                    commands.DrawMeshInstanced(group.Key,0,material,pass,instances,n);
                    Batches++;
                }
            }
        }

        void SuspendStreet()
        {
            RemoveEvents();
            present.Clear();
            if(coverageNav)coverageNav.SetStreetCoverage(0);
            coverageNav=null;
            shadowCurrent=shadowPending=false;
            ShadowDraws=0;
            if (attached) trees?.LeaveStreets(this);
            attached = early = false;
            fade = 0;
            HousesDrawn = Batches = 0;
            commands.Clear();
        }

        internal void Hide()
        {
            DropApproach();
            LeaveStreet();
        }

        void LeaveStreet()
        {
            SuspendStreet();
            ReleaseCoverage();
            ReleaseSunTarget();
            if (plan != null) ResetPlan();
            ReleaseDistricts();
        }

        void ResetPlan()
        {
            pendingPublication=bakingPublication=null;
            publishingParcels=null;
            retainedShifts.Clear();
            FinishEntrance();
            groups.Clear();
            blocks.Clear();
            occupiedGround.Clear();
            workOrders.Clear(); construction.Clear();
            lotsInFront.Clear();
            scaffoldHits.Clear();
            CloseRoom();
            ReleaseInteriors();
            ReleaseSkyline();
            drewLots=primeDetail=finest=false;
            warmedFacades.Clear();
            nextFacade=default;
            ReleaseYardModels();
            ClearRoadSigns();
            ResetStreetWeather();
            ReleaseModel(lowNeighbour);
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
            if(districtOwner!=null)RetireArt(activeArt);
            activeArt=null;
            plan = null;
            site = null;
        }

        public void Dispose()
        {
            Hide();
            retainedSheet=null;
            walkScratch=null;
            streetBuffers=null;
            ClearSkylineCache();
            ClearWallEntrance();
            DisposeModels();
            commands.Release();
            present.Release();
            if (surface) UnityEngine.Object.Destroy(surface);
            if (openGround) UnityEngine.Object.Destroy(openGround);
            if (paving) UnityEngine.Object.Destroy(paving);
            if (composite) UnityEngine.Object.Destroy(composite);
        }
    }
}
