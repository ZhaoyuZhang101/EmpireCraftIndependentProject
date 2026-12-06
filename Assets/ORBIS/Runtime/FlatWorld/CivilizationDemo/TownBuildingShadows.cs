using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // The geographic map shades its own terrain. Project the currently visible
    // model into that receiver's tangent plane using the same sky.
    internal sealed class TownBuildingShadows : IDisposable
    {
        internal struct Caster
        {
            internal GameObject Source;
            internal Mesh Mesh;
            internal Vector3 Centre, Radial;
            internal float Radius, LastProgress, LastFraction;
            internal MaterialPropertyBlock Properties;
        }

        static readonly int radialId = Shader.PropertyToID("_RoofRadial");
        static readonly int progressId = Shader.PropertyToID("_BuildProgress");
        static readonly int fractionId = Shader.PropertyToID("_RegionalModelFraction");
        static readonly int sunId = Shader.PropertyToID("_FlatSun");
        static readonly int dayNightId = Shader.PropertyToID("_FlatDayNight");
        static readonly int atlasId = Shader.PropertyToID("_HanAtlas");
        static readonly int terrainPlaneId = Shader.PropertyToID("_TownGroundPlane");
        readonly Camera camera;
        Material surface, material, residentMaterial;
        Texture residentAtlas;
        Vector3 sun;
        bool geographicSun, prepared, residentsPrepared;
        bool? stencil;

        internal TownBuildingShadows(Camera camera) { this.camera = camera; }

        internal void Bind(Material ground)
        {
            surface = ground;
            prepared = residentsPrepared = false;
            if (!ground) return;
            geographicSun = ground.GetFloat(dayNightId) > .5f;
            sun = ground.GetVector(sunId);
        }

        void Prepare()
        {
            if (!material)
            {
                var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownGroundShadow");
                material = new Material(shader) { name = "Settlement ground shadows", hideFlags = HideFlags.DontSave,
                    enableInstancing = SystemInfo.supportsInstancing };
            }
            var target = camera.targetTexture ? camera.targetTexture : camera.activeTexture;
            var format = target ? target.depthStencilFormat : SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            bool hasStencil = GraphicsFormatUtility.IsStencilFormat(format);
            if (hasStencil != stencil)
            {
                ConfigureStencil(material, hasStencil);
                if (residentMaterial) ConfigureStencil(residentMaterial, hasStencil);
                stencil = hasStencil;
            }
            TownArchitecture.ApplyMapLighting(material, surface);
            prepared = true;
        }

        static void ConfigureStencil(Material target, bool hasStencil)
        {
            target.SetInt("_ShadowStencilWrite", hasStencil ? 1 : 0);
            target.SetInt("_ShadowStencilTest", (int)(hasStencil ? CompareFunction.NotEqual : CompareFunction.Always));
            target.SetInt("_ShadowBlendOp", (int)(hasStencil ? BlendOp.Add : BlendOp.Min));
        }

        bool Lit(Vector3 radial) => surface && (!geographicSun || Vector3.Dot(radial, sun) > .012f);

        static void CacheBounds(ref Caster caster, GameObject source, Mesh mesh)
        {
            caster.Source = source;
            caster.Mesh = mesh;
            var bounds = mesh.bounds;
            caster.Centre = new Vector3(bounds.center.x, .013f, bounds.center.z);
            // At grazing angles even an offscreen tower or rider can cast into the view.
            caster.Radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude + Mathf.Max(0, bounds.max.y) / .27f;
        }

        internal void Draw(ref Caster caster, GameObject model, Vector3 radial, float progress, float fraction)
        {
            if (!model || progress <= 0 || fraction <= 0 || !Lit(radial)) return;
            if (!prepared) Prepare();
            if (caster.Source != model)
            {
                CacheBounds(ref caster, model, model.GetComponent<MeshFilter>().sharedMesh);
                if (caster.Properties == null) caster.Properties = new MaterialPropertyBlock();
                caster.LastProgress = -1;
            }
            if (caster.Radial != radial)
            {
                caster.Radial = radial;
                caster.Properties.SetVector(radialId, radial);
            }
            if (progress != caster.LastProgress || fraction != caster.LastFraction)
            {
                caster.Properties.SetFloat(progressId, progress);
                caster.Properties.SetFloat(fractionId, fraction);
                caster.LastProgress = progress;
                caster.LastFraction = fraction;
            }
            Submit(ref caster, material, caster.Properties);
        }

        internal static Vector4 TerrainPlane(Transform actor, Vector3 ground, Vector3 up, float scale)
        {
            var local = actor.InverseTransformDirection(up);
            return new Vector4(local.x, local.y, local.z, Vector3.Dot(ground - actor.position, up) / scale);
        }

        internal void DrawResident(ref Caster caster, HanTownVillager actor, Vector3 radial, Vector4 terrain = default)
        {
            if (!Lit(radial)) return;
            if (!prepared) Prepare();
            if (!residentsPrepared)
            {
                if (!residentMaterial)
                {
                    residentMaterial = new Material(material) { name = "Settlement resident ground shadows", hideFlags = HideFlags.DontSave };
                    residentMaterial.EnableKeyword("TOWN_HAN_POSE");
                }
                TownArchitecture.ApplyMapLighting(residentMaterial, surface);
                residentsPrepared = true;
            }
            // Equipping the first guard widens the shared atlas during this very frame.
            var atlas = HanTownVillager.PoseAtlas;
            if (residentAtlas != atlas)
            {
                residentAtlas = atlas;
                residentMaterial.SetTexture(atlasId, atlas);
            }
            var mesh = actor.PoseMesh;
            if (caster.Mesh != mesh || caster.Source != actor.gameObject)
                CacheBounds(ref caster, actor.gameObject, mesh);
            var properties = actor.PoseProperties;
            properties.SetVector(radialId, radial);
            properties.SetVector(terrainPlaneId, terrain);
            float reach = Mathf.Abs(terrain.w) * 4.8f;
            if (actor.HasWallPose)
            {
                var bounds = actor.LocalModelBounds;
                reach += Mathf.Max(0, bounds.extents.magnitude + bounds.max.y / .27f - caster.Radius);
            }
            Submit(ref caster, residentMaterial, properties, reach);
        }

        void Submit(ref Caster caster, Material target, MaterialPropertyBlock properties, float extraRadius = 0)
        {
            var t = caster.Source.transform;
            var draw = new RenderParams(target) {
                camera = camera, layer = caster.Source.layer, matProps = properties,
                worldBounds = new Bounds(t.TransformPoint(caster.Centre), Vector3.one * (2 * (caster.Radius + extraRadius) * t.lossyScale.x)),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off
            };
            Graphics.RenderMesh(draw, caster.Mesh, 0, t.localToWorldMatrix);
        }

        public void Dispose()
        {
            Release(material);
            Release(residentMaterial);
            surface = material = residentMaterial = null;
            residentAtlas = null;
        }

        static void Release(Material item)
        {
            if (!item) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(item);
            else UnityEngine.Object.DestroyImmediate(item);
        }
    }
}
