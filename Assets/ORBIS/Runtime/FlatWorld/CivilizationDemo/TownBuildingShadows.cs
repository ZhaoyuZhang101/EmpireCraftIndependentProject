using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // The geographic map shades its own terrain. Project the currently visible
    // construction mesh into that receiver's tangent plane using the same sky.
    internal sealed class TownBuildingShadows : IDisposable
    {
        internal struct Caster
        {
            internal GameObject Source;
            internal Mesh Mesh;
            internal Vector3 Centre;
            internal float Radius, LastProgress, LastFraction;
            internal MaterialPropertyBlock Properties;
        }

        static readonly int radialId = Shader.PropertyToID("_RoofRadial");
        static readonly int progressId = Shader.PropertyToID("_BuildProgress");
        static readonly int fractionId = Shader.PropertyToID("_RegionalModelFraction");
        static readonly int sunId = Shader.PropertyToID("_FlatSun");
        static readonly int dayNightId = Shader.PropertyToID("_FlatDayNight");
        readonly Camera camera;
        Material surface, material;
        Vector3 sun;
        bool geographicSun, prepared;
        bool? stencil;

        internal TownBuildingShadows(Camera camera) { this.camera = camera; }

        internal void Bind(Material ground)
        {
            surface = ground;
            prepared = false;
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
                material.SetInt("_ShadowStencilWrite", hasStencil ? 1 : 0);
                material.SetInt("_ShadowStencilTest", (int)(hasStencil ? CompareFunction.NotEqual : CompareFunction.Always));
                material.SetInt("_ShadowBlendOp", (int)(hasStencil ? BlendOp.Add : BlendOp.Min));
                stencil = hasStencil;
            }
            FlatSkyRenderer.CopySurfaceLighting(surface, material);
            prepared = true;
        }

        internal void Draw(ref Caster caster, GameObject model, Vector3 radial, float progress, float fraction)
        {
            if (!model || !surface || progress <= 0 || fraction <= 0 ||
                (geographicSun && Vector3.Dot(radial, sun) <= .012f)) return;
            if (!prepared) Prepare();
            if (caster.Source != model)
            {
                caster.Source = model;
                caster.Mesh = model.GetComponent<MeshFilter>().sharedMesh;
                var bounds = caster.Mesh.bounds;
                caster.Centre = new Vector3(bounds.center.x, .013f, bounds.center.z);
                // Match the grazing-angle clamp in the vertex shader. An offscreen
                // tower can still cast into the view, including on a tilted chart.
                caster.Radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude + Mathf.Max(0, bounds.max.y) / .27f;
                if (caster.Properties == null) caster.Properties = new MaterialPropertyBlock();
                caster.Properties.SetVector(radialId, radial);
                caster.LastProgress = -1;
            }
            if (progress != caster.LastProgress || fraction != caster.LastFraction)
            {
                caster.Properties.SetFloat(progressId, progress);
                caster.Properties.SetFloat(fractionId, fraction);
                caster.LastProgress = progress;
                caster.LastFraction = fraction;
            }
            var t = model.transform;
            var draw = new RenderParams(material) {
                camera = camera, layer = model.layer, matProps = caster.Properties,
                worldBounds = new Bounds(t.TransformPoint(caster.Centre), Vector3.one * (2 * caster.Radius * t.lossyScale.x)),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off
            };
            Graphics.RenderMesh(draw, caster.Mesh, 0, t.localToWorldMatrix);
        }

        public void Dispose()
        {
            if (material) UnityEngine.Object.Destroy(material);
            surface = material = null;
        }
    }
}
