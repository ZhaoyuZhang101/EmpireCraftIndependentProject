#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using Orbis.Planet;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    public static class TownResidentShadowRegression
    {
        const int Size = 256;
        static readonly int poseId = Shader.PropertyToID("_HanPose");
        static readonly int lookId = Shader.PropertyToID("_HanLook");

        [MenuItem("Tools/ORBIS/Civilization/Validate posed ground shadows")]
        public static void Run()
        {
            var root = new GameObject("Town shadow projection check") { layer = 30 };
            var surface = new Material(Resources.Load<Shader>("ORBIS/FlatWorld/ScrollSurface"));
            var read = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            var sheet = new Texture2D(Size * 4, Size * 2, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var stencilled = Target(GraphicsFormat.D24_UNorm_S8_UInt);
            var depthOnly = Target(GraphicsFormat.D16_UNorm);
            var chartField = typeof(TownArchitecture).GetField("lightFrame", BindingFlags.Static | BindingFlags.NonPublic);
            var originalChart = chartField.GetValue(null);
            bool async = ShaderUtil.allowAsyncCompilation;
            TownBuildingShadows shadows = null;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var chart = new FlatSkyRenderer.ModelFrame(new PlanetVector(0, 0, 1), 1, 0);
                chartField.SetValue(null, chart);
                var radial = Vector3.forward;
                var survey = Quaternion.LookRotation(Vector3.up, Vector3.back) * Quaternion.Euler(0, 0, 7);
                var east = new Vector3(.72f, .16f, .72f).normalized;
                var west = new Vector3(-.72f, .16f, .72f).normalized;
                var cameraObject = new GameObject("Projection camera");
                cameraObject.transform.SetParent(root.transform, false);
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 3.5f;
                camera.aspect = 1;
                camera.allowHDR = camera.allowMSAA = false;
                camera.renderingPath = RenderingPath.Forward;
                camera.cullingMask = 1 << root.layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(1, 1, 1, 0);
                camera.transform.localPosition = Vector3.up * 12;
                camera.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                camera.targetTexture = stencilled;
                shadows = new TownBuildingShadows(camera);
                var caster = new TownBuildingShadows.Caster();
                var staticCaster = new TownBuildingShadows.Caster();
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.layer = root.layer;
                block.transform.SetParent(root.transform, false);
                block.transform.localPosition = new Vector3(-.45f, .4f, 0);
                block.GetComponent<MeshRenderer>().enabled = false;
                var actor = HanTownVillager.Create(root.transform, 0);
                actor.transform.localRotation = Quaternion.Euler(0, 28, 0);
                var body = actor.GetComponent<MeshRenderer>();
                body.enabled = false;
                var look = actor.PoseProperties.GetVector(lookId);
                look.w = 1;
                actor.PoseProperties.SetVector(lookId, look);
                surface.SetVector("_LocalNorth", Vector3.up);
                surface.SetFloat("_FlatDayNight", 1);
                surface.SetFloat("_FlatCloudShadows", 1);
                surface.SetFloat("_SkyReady", 1);
                int shot = 0, matches = 0;
                double worst = 0;

                Color32[] Read()
                {
                    camera.Render();
                    RenderTexture.active = camera.targetTexture;
                    read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                    return read.GetPixels32();
                }
                Color32[] Capture(string name, int frame, Vector3 sun, bool cloudy = false, bool compareBody = true,
                                  int column = -1, bool duplicate = false, bool building = false, bool person = true, bool raised = false)
                {
                    // RenderMesh submissions live until end-of-frame. Each measurement
                    // uses the same camera and caster cache in a fresh section of space.
                    root.transform.SetPositionAndRotation(Vector3.right * (24 * ++shot), survey);
                    actor.transform.localPosition = raised ? Vector3.up * 1.25f : Vector3.zero;
                    actor.transform.localRotation = Quaternion.Euler(raised ? 17 : 0, 28, raised ? -11 : 0);
                    surface.SetVector("_FlatSun", sun);
                    surface.SetTexture("_SkyTex", cloudy ? Texture2D.whiteTexture : Texture2D.blackTexture);
                    shadows.Bind(surface);
                    if (frame >= 0) actor.PoseProperties.SetVector(poseId, new Vector4(frame, frame, 1, 0));
                    Color32[] expected = null;
                    if (compareBody)
                    {
                        // An independent orthographic view down the solar ray projects
                        // the actual body's alpha onto the surveyed east/north plane.
                        var localSun = Quaternion.Inverse(survey) * chart.WorldToPlanet.transpose.MultiplyVector(sun);
                        var shear = Matrix4x4.identity;
                        shear.m01 = -localSun.x / localSun.y;
                        shear.m21 = -localSun.z / localSun.y;
                        camera.worldToCameraMatrix *= root.transform.localToWorldMatrix * shear * root.transform.worldToLocalMatrix;
                        body.SetPropertyBlock(actor.PoseProperties);
                        body.enabled = true;
                        expected = Read();
                        body.enabled = false;
                        camera.ResetWorldToCameraMatrix();
                    }
                    if (building) shadows.Draw(ref staticCaster, block, radial, 1, 1);
                    Vector4 groundPlane = raised ? TownBuildingShadows.TerrainPlane(actor.transform, root.transform.position, root.transform.up, 1) : default;
                    if (person) shadows.DrawResident(ref caster, actor, radial, groundPlane);
                    if (duplicate) shadows.DrawResident(ref caster, actor, radial);
                    var actual = Read();
                    if (expected != null)
                    {
                        int different = 0, total = 0;
                        for (int i = 0; i < actual.Length; i++)
                        {
                            bool ink = expected[i].a > 128, shaded = actual[i].r < 249;
                            if (ink || shaded) total++;
                            if (ink != shaded) different++;
                            if (column >= 0) expected[i] = ink ? new Color32(47, 56, 65, 255) : new Color32(255, 255, 255, 255);
                        }
                        double error = (double)different / Math.Max(1, total);
                        Check(total > 180 && error < .14, $"{name}: body/shadow mismatch {different}/{total} ({error:P2})");
                        matches++;
                        worst = Math.Max(worst, error);
                        if (column >= 0)
                        {
                            sheet.SetPixels32(column * Size, Size, Size, Size, expected);
                            sheet.SetPixels32(column * Size, 0, Size, Size, actual);
                        }
                    }
                    return actual;
                }

                var idle = Capture("idle with hat", 0, east);
                look.w = 0;
                actor.PoseProperties.SetVector(lookId, look);
                var bare = Capture("hidden hat", 0, east);
                var stride = Capture("civilian stride", 53, east, column: 0);
                var work = Capture("civilian work", 82, east);
                Check(Changed(idle, bare) > 20 && Changed(bare, stride) > 35 && Changed(work, stride) > 35,
                    "Hat, stride and working arms failed to move the ground outline");
                actor.SetMotion(1, false);
                Capture("live playback and crossfade", -1, east);
                foreach (var role in new[] { TownGuardRole.Infantry, TownGuardRole.Archer, TownGuardRole.Cavalry, TownGuardRole.Artillery })
                {
                    actor.SetGuardRole(role);
                    var uniform = Capture(role.ToString(), 53, east, column: role == TownGuardRole.Infantry ? -1 : (int)role - 1);
                    Check(caster.Mesh == actor.PoseMesh && Changed(uniform, stride) > 45, $"Projected mesh failed to follow {role}");
                }
                var single = Capture("artillery cart", 55, east);
                var twice = Capture("overlapping crews", 55, east, compareBody: false, duplicate: true);
                var structure = Capture("static structure", 55, east, compareBody: false, building: true, person: false);
                var combined = Capture("structure and crew", 55, east, compareBody: false, building: true);
                var reverse = Capture("western sun", 55, west);
                var cloud = Capture("overcast", 55, east, cloudy: true, compareBody: false);
                var night = Capture("sun below horizon", 55, Vector3.back, compareBody: false);
                Check(Changed(single, twice) < 10 && Math.Abs(Darkness(twice) / Darkness(single) - 1) < .015, "Overlapping shadows darkened twice");
                int intersect = 0, wrong = 0;
                for (int i = 0; i < single.Length; i++)
                {
                    if (single[i].r < 249 && structure[i].r < 249) intersect++;
                    if (Math.Abs(Math.Min(single[i].r, structure[i].r) - combined[i].r) > 3) wrong++;
                }
                Check(intersect > 100 && wrong < 12, $"Building and resident failed shared stencil: overlap={intersect}, wrong={wrong}");
                Check(CentreX(reverse) - CentreX(single) > 24, "The shadow did not reverse with the sun");
                Check(Darkness(cloud) < .45 * Darkness(single) && Darkness(night) == 0, "Overcast or night retained full sunlight");
                camera.targetTexture = depthOnly;
                var dither = Capture("depth-only fallback", 55, east, compareBody: false);
                var overlap = Capture("depth-only overlap", 55, east, compareBody: false, duplicate: true);
                Check(Darkness(dither) > .70 * Darkness(single) && Darkness(dither) < 1.30 * Darkness(single)
                      && Changed(dither, overlap) < 10, "Depth-only fallback lost coverage or accumulated overlap");
                camera.targetTexture = stencilled;
                actor.SetGuardRole(TownGuardRole.Infantry);
                actor.SetWallPose(false, .47f);
                var raisedEast = Capture("raised attacking infantry on a tilted section", -1, east, raised: true);
                var raisedWest = Capture("raised pose at opposite sun azimuth", -1, west, raised: true);
                Check(CentreX(raisedWest) - CentreX(raisedEast) > 45, "Raised silhouettes stayed at deck elevation above the terrain");
                actor.SetHanCombatPose("hurt", .075f);
                var held = Capture("held Han action on the deck", -1, east, raised: true);
                actor.SetHanCombatPose("hurt", .075f, 1, -1, new Vector2(.015f, -.007f));
                var impact = Capture("same held frame with source impact", -1, east, raised: true);
                Check(Changed(held, impact) > 35, "Body recoil did not move its projected shadow");
                Directory.CreateDirectory("ValidationOutput/TownStreets");
                File.WriteAllBytes("ValidationOutput/TownStreets/resident-ground-shadows.png", sheet.EncodeToPNG());
                Debug.Log($"PASS town resident ground shadows | {matches} body/render comparisons, worst mismatch {worst:P2}; "
                          + $"hat/stride/work, uniforms, mount, cart, live playback, sky, stencil and depth-only overlap; "
                          + $"shared building pixels={intersect}, cloud/clear={Darkness(cloud) / Darkness(single):F3}, "
                          + $"sunset shift={CentreX(reverse) - CentreX(single):F1}px");
            }
            finally
            {
                RenderTexture.active = previous;
                shadows?.Dispose();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(surface);
                Object.DestroyImmediate(read);
                Object.DestroyImmediate(sheet);
                RenderTexture.ReleaseTemporary(stencilled);
                RenderTexture.ReleaseTemporary(depthOnly);
                chartField.SetValue(null, originalChart);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        static RenderTexture Target(GraphicsFormat depth)
        {
            var desc = new RenderTextureDescriptor(Size, Size, GraphicsFormat.R8G8B8A8_UNorm, depth);
            return RenderTexture.GetTemporary(desc);
        }
        static int Changed(Color32[] a, Color32[] b)
        {
            int changed = 0;
            for (int i = 0; i < a.Length; i++) if ((a[i].r < 249) != (b[i].r < 249)) changed++;
            return changed;
        }
        static double Darkness(Color32[] a)
        {
            double dark = 0;
            foreach (var pixel in a) dark += 255 - pixel.r;
            return dark;
        }
        static double CentreX(Color32[] a)
        {
            double weighted = 0;
            for (int i = 0; i < a.Length; i++) weighted += i % Size * (255 - a[i].r);
            return weighted / Darkness(a);
        }
        static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
        }
    }
}
#endif
