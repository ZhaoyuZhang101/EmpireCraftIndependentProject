using System;
using UnityEditor;
using UnityEngine;

namespace Orbis.Editor
{
    public static class GongbiSamplingRegression
    {
        const int Side = 256;

        [MenuItem("Tools/ORBIS/Local Planet/Validate ground brush sampling")]
        public static void Run()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ORBIS/Editor/GongbiSamplingProbe.shader");
            var material = new Material(shader);
            var target = RenderTexture.GetTemporary(Side, Side, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var read = new Texture2D(Side, Side, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            bool async = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                ShaderUtil.CompilePass(material, 0, true);
                Require(!ShaderUtil.ShaderHasError(shader), "Brush sampling probe did not compile");

                Color[] Capture(int width, Vector2 centre, float zoom, Vector4 axes, int copy = 0)
                {
                    material.SetVector("_MapSize", new Vector4(width, width / 2f, 1f / width, 2f / width));
                    material.SetVector("_ProbeFrame", new Vector4(centre.x, centre.y, zoom, Side));
                    material.SetVector("_ProbeBasis", axes / zoom);
                    material.SetFloat("_ProbeCopy", copy);
                    Graphics.Blit(null, target, material);
                    RenderTexture.active = target;
                    read.ReadPixels(new Rect(0, 0, Side, Side), 0, 0, false);
                    return read.GetPixels();
                }

                var topDown = new Vector4(1, 0, 0, 1);
                var east = new Vector2(385.273f, 193.341f);
                var places = new[]
                {
                    (512, new Vector2(8.173f, 6.241f), 384f, topDown),
                    (512, east, 384f, topDown),
                    (4096, new Vector2(3173.273f, 1607.341f), 384f, topDown),
                    (512, new Vector2(391.273f, 199.341f), 1536f, topDown),
                    (4096, new Vector2(3876.273f, 1897.341f), 2000f, topDown),
                    (512, east, 384f, new Vector4(1, 0, .72f, 13))
                };
                foreach (var (width, centre, zoom, axes) in places)
                {
                    var frame = Capture(width, centre, zoom, axes);
                    var dx = new Vector2(axes.x, axes.y) / zoom;
                    var dy = new Vector2(axes.z, axes.w) / zoom;
                    int yDirection = frame[Side].a > frame[0].a ? 1 : -1;
                    double halfX = Reprojection(frame, Capture(width, centre + .5f * dx, zoom, axes), 1, 0, .5f);
                    double halfY = Reprojection(frame, Capture(width, centre + .5f * dy, zoom, axes), 0, yDirection, .5f);
                    double whole = Reprojection(frame, Capture(width, centre + 7 * dx, zoom, axes), 7, 0, 1);
                    double detail = EightPixelContrast(frame);
                    Require(Math.Max(halfX, halfY) < .0015 && whole < .0011 && detail > .0032,
                        $"Pan/detail at {centre}, {zoom} px/tile, axes {axes}: half=({halfX:F6},{halfY:F6}), seven={whole:F6}, detail={detail:F5}");
                    if (axes == topDown && zoom == 384)
                    {
                        foreach (int copy in new[] { -1, 1 })
                        {
                            double error = Reprojection(frame, Capture(width, centre, zoom, axes, copy), 0, 0, 0);
                            Require(error < .001, $"Longitude copy {copy} at {centre} changed the pigment by {error:F6}");
                        }
                    }
                }

                foreach (int threshold in new[] { 385, 665, 512 })
                {
                    var before = Capture(512, east, threshold - .03f, topDown);
                    var after = Capture(512, east, threshold + .03f, topDown);
                    double error = Reprojection(before, after, 0, 0, 0);
                    Require(error < .0008, $"Small zoom across {threshold} px/tile changed the pigment by {error:F6}");
                }

                // At street scale the mesh supplies every blade. Regional art and a local view
                // without drawable meshes still use the same painted marks.
                var street = new Vector2(391.273f, 199.341f);
                var regional = Capture(512, street, 1536, topDown);
                material.SetFloat("_OrbisGrassMeshWeight", 1);
                Require(Reprojection(regional, Capture(512, street, 1536, topDown), 0, 0, 0) < 1e-6,
                    "Local mesh weight altered the regional surface");
                material.EnableKeyword("ORBIS_PROBE_LOCAL_GRASS");
                material.SetFloat("_OrbisGrassMeshWeight", 0);
                var fallback = Capture(512, street, 1536, topDown);
                material.SetFloat("_OrbisGrassMeshWeight", .5f);
                var halfMesh = Capture(512, street, 1536, topDown);
                material.SetFloat("_OrbisGrassMeshWeight", 1);
                var fullMesh = Capture(512, street, 1536, topDown);
                Require(Reprojection(regional, fallback, 0, 0, 0) < 1e-6, "Painting changed on the mesh fallback");
                double midpoint = 0, pigmentChroma = 0, pigmentRange = 0;
                for (int i = 0; i < fallback.Length; i++)
                {
                    midpoint += Distance(halfMesh[i], .5f * (fallback[i] + fullMesh[i]));
                    pigmentChroma += Mathf.Abs(fallback[i].r / fallback[i].b - fullMesh[i].r / fullMesh[i].b);
                    pigmentRange += Distance(fullMesh[i], fullMesh[0]);
                }
                Require(midpoint / fallback.Length < .00001 && pigmentChroma / fallback.Length < .00001 &&
                    pigmentRange / fallback.Length > .008 && EightPixelContrast(fullMesh) < .0012 &&
                    EightPixelContrast(fallback) > .0032, "Street grass must replace painted marks while retaining the underlying pigment");
                material.DisableKeyword("ORBIS_PROBE_LOCAL_GRASS");
                material.SetFloat("_OrbisGrassMeshWeight", 0);
                foreach (int width in new[] { 512, 4096 })
                {
                    double seam = 0;
                    for (int j = 0; j < 6; j++)
                    {
                        float y = (j + .623f) * width / 16;
                        var left = Capture(width, new Vector2((-.5f - 1f / 16) / 384, y), 384, topDown);
                        var right = Capture(width, new Vector2((-.5f + 1f / 16) / 384, y), 384, topDown);
                        double strip = 0;
                        for (int row = 0; row < Side; row++)
                        {
                            int i = row * Side + Side / 2;
                            strip += Distance(left[i], right[i]);
                        }
                        seam += strip / Side;
                        Require(strip / Side < .0035, $"Antimeridian at width {width}, y={y}: {strip / Side:F6}");
                    }
                    Require(seam / 6 < .0015, $"Mean date-line discontinuity at width {width}: {seam / 6:F6}");
                }
                var overview = Capture(512, east, 24, topDown);
                foreach (var pixel in overview) Require(Distance(pixel, Color.white) < 1e-6, "Brush visible at overview zoom");
                Debug.Log("PASS ground brush reprojection, small zoom steps, longitude copies, date line, brush contrast, local mesh handoff and overview");
            }
            finally
            {
                RenderTexture.active = previous;
                ShaderUtil.allowAsyncCompilation = async;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(read);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        static double Reprojection(Color[] reference, Color[] shifted, int dx, int dy, float fraction)
        {
            double error = 0;
            for (int y = Math.Max(0, -dy); y < Side - Math.Max(0, dy); y++)
            for (int x = Math.Max(0, -dx); x < Side - Math.Max(0, dx); x++)
            {
                int i = y * Side + x;
                var estimate = Color.LerpUnclamped(reference[i], reference[i + dy * Side + dx], fraction);
                error += Distance(estimate, shifted[i]);
            }
            return error / ((Side - Math.Abs(dx)) * (Side - Math.Abs(dy)));
        }

        static double EightPixelContrast(Color[] frame)
        {
            double sum = 0;
            for (int y = 8; y < Side - 8; y++)
            for (int x = 8; x < Side - 8; x++)
            {
                int i = y * Side + x;
                var surrounding = (frame[i - 8] + frame[i + 8] + frame[i - 8 * Side] + frame[i + 8 * Side]) * .25f;
                sum += Distance(frame[i], surrounding);
            }
            return sum / ((Side - 16) * (Side - 16));
        }

        static float Distance(Color a, Color b) =>
            (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b)) / 3;

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
