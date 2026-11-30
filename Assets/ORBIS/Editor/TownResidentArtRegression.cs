using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Orbis.Flat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Orbis.Editor
{
    public static class TownResidentArtRegression
    {
        const int Width = 312, Height = 178, Columns = 4;
        static readonly int Pose = Shader.PropertyToID("_HanPose"), Playback = Shader.PropertyToID("_HanClip");

        [MenuItem("ORBIS/Validation/Town resident art")]
        public static void Run()
        {
            string rules = Path.Combine(Application.dataPath, "EmpireCraft/Data/Locales/Cultures");
            var families = Directory.EnumerateDirectories(rules, "Culture_*")
                .Where(folder => File.Exists(Path.Combine(folder, "CultureRule.jsonc")))
                .Select(folder => (string)JObject.Parse(File.ReadAllText(Path.Combine(folder, "CultureRule.jsonc")))["name"]
                                  ?? Path.GetFileName(folder).Substring("Culture_".Length))
                .OrderBy(family => family, StringComparer.Ordinal).Concat(new[] { "Neutral" }).ToArray();
            int rows = (families.Length + Columns - 1) / Columns;
            var scene = EditorSceneManager.NewPreviewScene();
            var oldTarget = RenderTexture.active;
            bool oldAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var tile = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var sheet = new Texture2D(Columns * Width, rows * Height, TextureFormat.RGBA32, false);
            Material material = null;
            Vector4 oldCenter = default;
            try
            {
                GameObject InScene(string name)
                {
                    var go = new GameObject(name);
                    SceneManager.MoveGameObjectToScene(go, scene);
                    return go;
                }
                void Require(bool condition, string message)
                {
                    if (!condition) throw new InvalidOperationException("Town resident art | " + message);
                }
                var camera = InScene("Portrait camera").AddComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 1.135f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.105f, .133f, .147f, 1);
                camera.renderingPath = RenderingPath.Forward;
                camera.targetTexture = tile;
                camera.transform.position = new Vector3(1.47f, 1.54f, 4.4f);
                camera.transform.LookAt(new Vector3(0, .90f, 0));
                var sun = InScene("Daylight").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(40, -32, 0);
                sun.shadows = LightShadows.None;

                var label = InScene("Culture name").AddComponent<TextMesh>();
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
                label.fontSize = 48;
                label.characterSize = .024f;
                label.anchor = TextAnchor.MiddleLeft;
                label.color = new Color(.91f,.87f,.76f);
                label.transform.SetPositionAndRotation(camera.ViewportToWorldPoint(new Vector3(.045f,.065f,3)),
                    camera.transform.rotation);

                // Hold the legacy actor throughout the survey to verify every family
                // shares one live material and that cleanup occurs at the last owner.
                var legacy = HanTownVillager.Create(InScene("Legacy root").transform, 0);
                material = legacy.GetComponent<MeshRenderer>().sharedMaterial;
                var originalMesh = legacy.GetComponent<MeshFilter>().sharedMesh;
                oldCenter = material.GetVector("_TownChartCenter");
                material.SetVector("_TownChartCenter", Vector4.zero);
                Require(material.enableInstancing && material.FindPass("ShadowCaster") >= 0, "instanced material or caster missing");
                for (int pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
                Require(material.shader.isSupported && !ShaderUtil.ShaderHasError(material.shader), "resident shader failed");
                legacy.gameObject.SetActive(false);
                var meshes = new HashSet<Mesh>();
                var block = new MaterialPropertyBlock();

                void Frame(MeshRenderer actor, int frame)
                {
                    actor.GetPropertyBlock(block);
                    block.SetVector(Pose, new Vector4(frame, frame, 1, 0));
                    actor.SetPropertyBlock(block);
                }
                Color32[] Capture()
                {
                    camera.Render();
                    RenderTexture.active = tile;
                    readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                    return readback.GetPixels32();
                }
                for (int index = 0; index < families.Length; index++)
                {
                    string family = families[index];
                    var group = InScene(family);
                    var actors = new MeshRenderer[3];
                    Mesh shared = null;
                    for (int person = 0; person < 3; person++)
                    {
                        var actor = HanTownVillager.Create(group.transform, person, family);
                        actor.transform.position = camera.transform.right * (person - 1) * 1.25f;
                        if (person == 1) actor.transform.rotation = Quaternion.Euler(0, -31, 0);
                        var mesh = actor.GetComponent<MeshFilter>().sharedMesh;
                        if (person == 0) shared = mesh;
                        var renderer = actors[person] = actor.GetComponent<MeshRenderer>();
                        Require(mesh == shared && renderer.sharedMaterial == material && renderer.receiveShadows &&
                                renderer.shadowCastingMode == ShadowCastingMode.On, family + " failed mesh/material sharing or shadows");
                        actor.SetMotion(person == 1 ? 1 : 0, person == 2);
                        renderer.GetPropertyBlock(block);
                        var clip = block.GetVector(Playback);
                        Require(Mathf.Approximately(clip.x, person == 0 ? 0 : person == 1 ? 48 : 68)
                                && block.GetVector(Pose).w == 1, family + " has incorrect live clip binding");
                        Frame(renderer, person == 0 ? 11 : person == 1 ? 49 : 83);
                    }
                    Require(meshes.Add(shared), family + " shares another family's geometry");
                    if (family == "Huaxia") Require(shared == originalMesh, "legacy Han factory changed its costume");
                    if (family == "Neutral")
                    {
                        var fallback = HanTownVillager.Create(group.transform, 1, "UnregisteredFamily");
                        var missing = HanTownVillager.Create(group.transform, 2, null);
                        Require(fallback.GetComponent<MeshFilter>().sharedMesh == shared
                                && missing.GetComponent<MeshFilter>().sharedMesh == shared, "unknown culture fallback");
                        fallback.gameObject.SetActive(false);
                        missing.gameObject.SetActive(false);
                    }
                    label.text = family;
                    var pixels = Capture();
                    var background = pixels[Width - 1];
                    int stride = Width / 3;
                    for (int person = 0; person < 3; person++)
                    {
                        int ink = 0;
                        for (int y = Height / 6; y < Height; y++)
                            for (int x = person * stride; x < (person + 1) * stride; x++)
                                if (Difference(pixels[y * Width + x], background) > 27) ink++;
                        Require(ink > 260, family + " empty pose " + person + " (" + ink + " pixels)");
                    }
                    Frame(actors[0], 83);
                    var working = Capture();
                    int moved = 0;
                    for (int y = Height / 6; y < Height; y++)
                        for (int x = 0; x < stride; x++)
                            if (Difference(pixels[y * Width + x], working[y * Width + x]) > 24) moved++;
                    Require(moved > 80, family + " animated render is static (" + moved + " pixels)");
                    sheet.SetPixels32((index % Columns) * Width,(rows - 1 - index / Columns) * Height,Width,Height,pixels);
                    UnityEngine.Object.DestroyImmediate(group);
                }
                sheet.Apply(false);
                string output = Path.GetFullPath("Library/ORBIS-Validation/TownResidents.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllBytes(output, sheet.EncodeToPNG());
                Debug.Log($"PASS town residents | {families.Length} silhouettes × idle, walk and work | {output}");
            }
            finally
            {
                if (material) material.SetVector("_TownChartCenter", oldCenter);
                RenderTexture.active = oldTarget;
                EditorSceneManager.ClosePreviewScene(scene);
                RenderTexture.ReleaseTemporary(tile);
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(sheet);
                ShaderUtil.allowAsyncCompilation = oldAsync;
            }
        }

        static int Difference(Color32 a, Color32 b) => Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b);
    }
}
