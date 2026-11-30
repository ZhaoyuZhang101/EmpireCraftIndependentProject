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
        const int Width = 568, Height = 178, Columns = 4;
        static readonly int[] PortraitOrder = { 0, 2, 4, 1, 3, 5 };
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
            var movements = new Texture2D(Columns * Width, rows * Height, TextureFormat.RGBA32, false);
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
                camera.aspect = (float)Width / Height;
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
                label.transform.SetPositionAndRotation(camera.ViewportToWorldPoint(new Vector3(.018f,.952f,3)),
                    camera.transform.rotation);
                for (int column = 0; column < PortraitOrder.Length; column++)
                {
                    int slot = PortraitOrder[column];
                    var caption = InScene("Identity caption").AddComponent<TextMesh>();
                    caption.font = label.font;
                    caption.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
                    caption.fontSize = 48;
                    caption.characterSize = .020f;
                    caption.color = label.color;
                    caption.anchor = TextAnchor.MiddleCenter;
                    caption.text = ((slot & 1) == 0 ? "M" : "F") + (slot / 2 + 1);
                    caption.transform.SetPositionAndRotation(camera.ViewportToWorldPoint(
                        new Vector3((column+.5f)/PortraitOrder.Length,.059f,3)),camera.transform.rotation);
                }

                int[] siteKeys = { 37, -71 };
                const int corePopulation = 6;
                var saved = new (int Appearance, Vector4 Look, Bounds Bounds, int Vertices)[siteKeys.Length, corePopulation];
                var block = new MaterialPropertyBlock();
                for (int visit = 0; visit < 2; visit++)
                    for (int city = 0; city < siteKeys.Length; city++)
                    {
                        // Rebuild both sites and their rosters in reverse order on return.
                        int site = visit == 0 ? city : siteKeys.Length - 1 - city;
                        var people = InScene("Recreated population");
                        int mask = 0;
                        for (int i = 0; i < corePopulation; i++)
                        {
                            int resident = visit == 0 ? i : corePopulation - 1 - i;
                            var actor = HanTownVillager.Create(people.transform, resident, "Viking", siteKeys[site]);
                            var twin = HanTownVillager.Create(people.transform, resident + 6, "Viking", siteKeys[site]);
                            var mesh = actor.GetComponent<MeshFilter>().sharedMesh;
                            actor.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                            var current = (actor.AppearanceIndex, block.GetVector("_HanLook"), mesh.bounds, mesh.vertexCount);
                            if (visit == 0) saved[site, resident] = current;
                            else Require(current.Equals(saved[site, resident]), "site rebuild changed resident " + resident);
                            Require(actor.IsFemale == ((resident & 1) != 0) && twin.GetComponent<MeshFilter>().sharedMesh == mesh,
                                "seeded roster changed sex or appearance cycle");
                            mask |= 1 << actor.AppearanceIndex;
                        }
                        Require(mask == (1 << corePopulation) - 1, "seeded roster missing an appearance");
                        UnityEngine.Object.DestroyImmediate(people);
                    }
                Require(saved[0, 0].Appearance != saved[1, 0].Appearance, "different settlements used the same rotation");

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
                    int total = PortraitOrder.Length;
                    var actors = new MeshRenderer[total];
                    var civilians = new Mesh[total];
                    for (int column = 0; column < total; column++)
                    {
                        int slot = PortraitOrder[column];
                        var actor = HanTownVillager.Create(group.transform, slot, family);
                        var twin = HanTownVillager.Create(group.transform, slot + 6, family);
                        twin.gameObject.SetActive(false);
                        actor.transform.position = camera.transform.right * (column - 2.5f) *
                            (2 * camera.orthographicSize * Width / Height / total);
                        var mesh = actor.GetComponent<MeshFilter>().sharedMesh;
                        civilians[slot] = mesh;
                        var renderer = actors[column] = actor.GetComponent<MeshRenderer>();
                        Require(meshes.Add(mesh) && twin.GetComponent<MeshFilter>().sharedMesh == mesh &&
                                actor.AppearanceIndex == slot && actor.IsFemale == ((slot & 1) != 0) &&
                                actor.GetComponentsInChildren<Renderer>(true).Length == 1 &&
                                renderer.sharedMaterial == material && renderer.receiveShadows && renderer.shadowCastingMode == ShadowCastingMode.On,
                            family + " failed distinct appearance, shared same-identity mesh, roster sex or shadows: " + slot);
                        renderer.GetPropertyBlock(block);
                        var originalLook = block.GetVector("_HanLook");
                        Require(!actor.IsFemale || originalLook.y == 0, family + " female face has facial hair");
                        actor.SetMotion(0, true);
                        var role = (TownGuardRole)(1 + (index + slot) % 4);
                        actor.SetGuardRole(role);
                        twin.SetGuardRole(role);
                        renderer.GetPropertyBlock(block);
                        Require(actor.GuardRole == role && renderer.sharedMaterial == material && block.GetVector("_HanLook") == originalLook &&
                            actor.GetComponent<MeshFilter>().sharedMesh == twin.GetComponent<MeshFilter>().sharedMesh &&
                            actor.GetComponent<MeshFilter>().sharedMesh != mesh, family + " uniform lost identity " + slot);
                        actor.SetGuardRole(TownGuardRole.Civilian);
                        renderer.GetPropertyBlock(block);
                        Require(actor.GetComponent<MeshFilter>().sharedMesh == mesh && block.GetVector(Playback).x == 68 &&
                            block.GetVector("_HanLook") == originalLook, family + " civilian restoration " + slot);
                        actor.SetMotion(1, false);
                        renderer.GetPropertyBlock(block);
                        Require(block.GetVector(Playback).x == 48 && block.GetVector(Pose).w == 1, family + " walk binding");
                        actor.SetMotion(0, false);
                        renderer.GetPropertyBlock(block);
                        Require(block.GetVector(Playback).x == 0, family + " idle binding");
                        Frame(renderer, 11);
                    }
                    if (family == "Huaxia") Require(civilians[0] == originalMesh, "legacy Han factory changed its costume");
                    if (family == "Neutral")
                    {
                        var fallback = HanTownVillager.Create(group.transform, 1, "UnregisteredFamily");
                        var missing = HanTownVillager.Create(group.transform, 2, null);
                        Require(fallback.GetComponent<MeshFilter>().sharedMesh == civilians[1]
                                && missing.GetComponent<MeshFilter>().sharedMesh == civilians[2], "unknown culture fallback");
                        fallback.gameObject.SetActive(false);
                        missing.gameObject.SetActive(false);
                    }
                    label.text = family;
                    var pixels = Capture();
                    for (int column = 0; column < total; column++) Frame(actors[column], column % 2 == 0 ? 49 : 83);
                    var action = Capture();
                    var background = pixels[Width - 1];
                    for (int column = 0; column < total; column++)
                    {
                        int ink = 0, moving = 0;
                        for (int y = Height / 6; y < Height * .92f; y++)
                            for (int x = column * Width / total; x < (column + 1) * Width / total; x++)
                            {
                                int at = y * Width + x;
                                if (Difference(pixels[at], background) > 27) ink++;
                                if (Difference(pixels[at], action[at]) > 24) moving++;
                            }
                        Require(ink > 260 && moving > 65, family + " empty or static identity " + PortraitOrder[column]);
                    }
                    sheet.SetPixels32((index % Columns) * Width,(rows - 1 - index / Columns) * Height,Width,Height,pixels);
                    movements.SetPixels32((index % Columns) * Width,(rows - 1 - index / Columns) * Height,Width,Height,action);
                    UnityEngine.Object.DestroyImmediate(group);
                }
                sheet.Apply(false);
                string output = Path.GetFullPath("Library/ORBIS-Validation/TownResidents.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                movements.Apply(false);
                File.WriteAllBytes(output, movements.EncodeToPNG());
                string identities = Path.GetFullPath("Library/ORBIS-Validation/TownResidentIdentities.png");
                File.WriteAllBytes(identities, sheet.EncodeToPNG());
                Debug.Log($"PASS town residents | {families.Length} families × 3 male and 3 female silhouettes, identity/guard restoration, idle/walk/work | {identities}");
            }
            finally
            {
                if (material) material.SetVector("_TownChartCenter", oldCenter);
                RenderTexture.active = oldTarget;
                EditorSceneManager.ClosePreviewScene(scene);
                RenderTexture.ReleaseTemporary(tile);
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(sheet);
                UnityEngine.Object.DestroyImmediate(movements);
                ShaderUtil.allowAsyncCompilation = oldAsync;
            }
        }

        static int Difference(Color32 a, Color32 b) => Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b);
    }
}
