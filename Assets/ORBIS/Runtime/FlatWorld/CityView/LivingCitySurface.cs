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
        const CameraEvent Event = CameraEvent.AfterForwardAlpha;
        static readonly int SceneId = Shader.PropertyToID("_LivingCityScene");
        static readonly int ClipId = Shader.PropertyToID("_CityClip");
        static readonly int RadialId = Shader.PropertyToID("_CityRadial");
        static readonly int OpacityId = Shader.PropertyToID("_CityOpacity");
        readonly CommandBuffer commands = new CommandBuffer { name = "ORBIS / City streets" };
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
        internal int HousesDrawn { get; private set; }
        internal int Batches { get; private set; }
        internal CityStreetFrame Frame => frame;
        internal CityViewResult Plan => plan;
        internal TownSite Site => site;

        public LivingCitySurface(Camera camera)
        {
            this.camera = camera;
            surface = MakeMaterial("CityStreet", true);
            paving = MakeMaterial("CityStreet", false);
            if (paving) paving.EnableKeyword("CITY_PAVING");
            composite = MakeMaterial("CityStreetComposite", false);
        }

        static Material MakeMaterial(string path, bool instanced)
        {
            var shader = Resources.Load<Shader>("ORBIS/" + path);
            if (!shader || !shader.isSupported) return null;
            return new Material(shader) { name = path, hideFlags = HideFlags.DontSave, enableInstancing = instanced && SystemInfo.supportsInstancing };
        }

        internal void Tick(FlatScrollNavigator nav, CityMapLayer maps, TownSite focus, float tileAngle, float dt)
        {
            var next = focus != null ? maps.StreetPlan(focus.Key) : null;
            float ppm = next != null ? CityMapLayer.PixelsPerMetre(nav, focus, tileAngle) : 0;
            if (next == null || ppm < .30f || !surface || !composite || !nav.IsFlat || nav.IsAtlas)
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
            frame = new CityStreetFrame(nav, camera, site, ppm);
            PrepareStreets();
            if (!streetBed && !pavingFailed) return;
            float target = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.30f, .83f, ppm));
            fade = Mathf.MoveTowards(fade, target, Mathf.Min(.16f, dt * 5));
            if (fade <= 0) { Hide(); return; }
            if (!attached)
            {
                camera.AddCommandBuffer(Event, commands);
                attached = true;
            }
            maps.SetPaperOpacity(site.Key, 1 - fade, nav);
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, surface);
            surface.SetMatrix(ClipId, frame.Clip);
            surface.SetVector(RadialId, frame.Radial);
            composite.SetFloat(OpacityId, fade * nav.ParchmentSceneryWeight);

            commands.Clear();
            Batches = HousesDrawn = 0;
            foreach (var group in groups.Values) group.Clear();
            DrawLots();
            var desc = new RenderTextureDescriptor(camera.pixelWidth,camera.pixelHeight,RenderTextureFormat.ARGBHalf,24)
                { msaaSamples=2, sRGB=false };
            desc.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc);
            commands.GetTemporaryRT(SceneId,desc,FilterMode.Bilinear);
            commands.SetRenderTarget(SceneId);
            commands.ClearRenderTarget(true,true,Color.clear);
            DrawStreets(nav);
            Submit(surface, 0);
            commands.Blit(SceneId,BuiltinRenderTextureType.CameraTarget,composite,0);
            commands.ReleaseTemporaryRT(SceneId);
        }

        void Enqueue(Mesh mesh, Matrix4x4 matrix)
        {
            if (!mesh) return;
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
            if (attached && camera) camera.RemoveCommandBuffer(Event,commands);
            attached = false;
            fade = 0;
            HousesDrawn = Batches = 0;
            commands.Clear();
            if (plan != null) ResetPlan();
        }

        void ResetPlan()
        {
            groups.Clear();
            blocks.Clear();
            ReleaseHouses();
            ReleaseStreets();
            plan = null;
            site = null;
        }

        public void Dispose()
        {
            Hide();
            commands.Release();
            if (surface) UnityEngine.Object.Destroy(surface);
            if (paving) UnityEngine.Object.Destroy(paving);
            if (composite) UnityEngine.Object.Destroy(composite);
        }
    }
}
