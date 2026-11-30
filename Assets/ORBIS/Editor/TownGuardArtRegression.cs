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
    public static class TownGuardArtRegression
    {
        const int TileWidth = 146, TileHeight = 180, CulturesPerRow = 4;
        static readonly int Pose = Shader.PropertyToID("_HanPose"), Clip = Shader.PropertyToID("_HanClip");
        static readonly int Look = Shader.PropertyToID("_HanLook");
        static readonly TownGuardRole[] Duties =
        {
            TownGuardRole.Infantry, TownGuardRole.Archer, TownGuardRole.Cavalry, TownGuardRole.Artillery
        };

        [MenuItem("ORBIS/Validation/Town guard art")]
        public static void Run()
        {
            string rules = Path.Combine(Application.dataPath, "EmpireCraft/Data/Locales/Cultures");
            var families = Directory.EnumerateDirectories(rules, "Culture_*")
                .Where(folder => File.Exists(Path.Combine(folder, "CultureRule.jsonc")))
                .Select(folder => (string)JObject.Parse(File.ReadAllText(Path.Combine(folder, "CultureRule.jsonc")))["name"]
                                  ?? Path.GetFileName(folder).Substring("Culture_".Length))
                .OrderBy(family => family, StringComparer.Ordinal).Concat(new[] { "Neutral" }).ToArray();
            int rows = (families.Length + CulturesPerRow - 1) / CulturesPerRow;
            var scene = EditorSceneManager.NewPreviewScene();
            var oldTarget = RenderTexture.active;
            bool oldAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var target = RenderTexture.GetTemporary(TileWidth, TileHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var tile = new Texture2D(TileWidth, TileHeight, TextureFormat.RGBA32, false);
            var sheet = new Texture2D(CulturesPerRow * Duties.Length * TileWidth, rows * TileHeight, TextureFormat.RGBA32, false);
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
                var camera = InScene("Guard portrait camera").AddComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.105f, .133f, .147f, 1);
                camera.renderingPath = RenderingPath.Forward;
                camera.targetTexture = target;
                var sun = InScene("Daylight").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(40, -32, 0);
                var label = InScene("Duty caption").AddComponent<TextMesh>();
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
                label.fontSize = 48;
                label.anchor = TextAnchor.MiddleLeft;
                label.color = new Color(.91f, .87f, .76f);
                var block = new MaterialPropertyBlock();
                var legacy = HanTownVillager.Create(InScene("Legacy cache owner").transform, 0);
                material = legacy.GetComponent<MeshRenderer>().sharedMaterial;
                oldCenter = material.GetVector("_TownChartCenter");
                material.SetVector("_TownChartCenter", Vector4.zero);
                for (int pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
                Require(material.enableInstancing && material.FindPass("ShadowCaster") >= 0
                        && !ShaderUtil.ShaderHasError(material.shader), "resident pixel lighting and shadow caster");
                legacy.gameObject.SetActive(false);
                var meshes = new HashSet<Mesh>();

                Color32[] Draw(MeshRenderer renderer, int frame)
                {
                    renderer.GetPropertyBlock(block);
                    block.SetVector(Pose, new Vector4(frame, frame, 1, 0));
                    renderer.SetPropertyBlock(block);
                    camera.Render();
                    RenderTexture.active = target;
                    tile.ReadPixels(new Rect(0,0,TileWidth,TileHeight), 0, 0, false);
                    return tile.GetPixels32();
                }
                camera.orthographicSize = 1.15f;
                camera.transform.position = new Vector3(1.4f,1.42f,4.4f);
                camera.transform.LookAt(new Vector3(0,.91f,0));
                label.text = "";
                legacy.gameObject.SetActive(true);
                var originalRenderer = legacy.GetComponent<MeshRenderer>();
                var originalPixels = Draw(originalRenderer, 11);
                legacy.SetGuardRole(TownGuardRole.Cavalry);
                legacy.SetGuardRole(TownGuardRole.Civilian);
                var restoredPixels = Draw(originalRenderer, 11);
                int changed = 0;
                for (int i = 0; i < originalPixels.Length; i++)
                    if (Difference(originalPixels[i], restoredPixels[i]) > 9) changed++;
                Require(changed < 8, "extending the pose/pigment textures changed the original Han portrait");
                legacy.gameObject.SetActive(false);
                for (int index = 0; index < families.Length; index++)
                {
                    string family = families[index];
                    var group = InScene(family);
                    var person = HanTownVillager.Create(group.transform, 0, family);
                    var twin = HanTownVillager.Create(group.transform, 6, family);
                    twin.gameObject.SetActive(false);
                    var filter = person.GetComponent<MeshFilter>();
                    var twinFilter = twin.GetComponent<MeshFilter>();
                    var civilian = filter.sharedMesh;
                    var renderer = person.GetComponent<MeshRenderer>();
                    renderer.GetPropertyBlock(block);
                    var faceAndCloth = block.GetVector(Look);
                    for (int i = 0; i < Duties.Length; i++)
                    {
                        var role = Duties[i];
                        string which = family + " · " + role;
                        person.SetMotion(0, true);
                        person.SetGuardRole(role);
                        person.SetGuardRole(role);
                        twin.SetGuardRole(role);
                        var mesh = filter.sharedMesh;
                        Require(person.GuardRole == role && mesh != civilian && meshes.Add(mesh) && twinFilter.sharedMesh == mesh,
                            which + " shared duty model");
                        Require(renderer.sharedMaterial == material && renderer.receiveShadows &&
                                renderer.shadowCastingMode == ShadowCastingMode.On && person.GetComponentsInChildren<Renderer>().Length == 1,
                            which + " integrated caster");
                        renderer.GetPropertyBlock(block);
                        Require(block.GetVector(Look) == faceAndCloth && block.GetVector(Clip).x == 0, which + " preserved face and sentry idle");
                        var bounds = person.LocalModelBounds;
                        Require(bounds == mesh.bounds && bounds.size.y > 1.45f &&
                                (role != TownGuardRole.Cavalry || bounds.size.y > 2.05f && bounds.size.z > 1.50f) &&
                                (role != TownGuardRole.Artillery || bounds.size.x > .90f && bounds.size.z > 1.45f),
                            which + " projected mount/equipment bounds");

                        bool riding = role == TownGuardRole.Cavalry, gun = role == TownGuardRole.Artillery;
                        Vector3 center = riding ? new Vector3(0,1.12f,0) : gun ? new Vector3(.16f,.79f,.42f) : new Vector3(0,.91f,.03f);
                        Vector3 view = riding ? new Vector3(1.78f,.49f,1) : gun ? new Vector3(-1.17f,.56f,1) :
                            role == TownGuardRole.Archer ? new Vector3(-.63f,.24f,1) : new Vector3(.52f,.20f,1);
                        camera.orthographicSize = riding ? 1.41f : gun ? 1.31f : 1.19f;
                        camera.transform.position = center + view.normalized * 4.5f;
                        camera.transform.LookAt(center);
                        label.characterSize = .019f * camera.orthographicSize;
                        label.text = which;
                        label.transform.SetPositionAndRotation(camera.ViewportToWorldPoint(new Vector3(.038f,.064f,3)),
                            camera.transform.rotation);
                        var idle = Draw(renderer, 11);
                        person.SetMotion(1, false);
                        renderer.GetPropertyBlock(block);
                        Require(block.GetVector(Clip).x == 48 && block.GetVector(Pose).w == 1, which + " walking playback");
                        var walking = Draw(renderer, riding ? 50 : 49);
                        int ink = 0, moved = 0;
                        var background = idle[TileWidth - 1];
                        for (int y = TileHeight / 6; y < TileHeight; y++)
                            for (int x = 0; x < TileWidth; x++)
                            {
                                int at = y * TileWidth + x;
                                if (Difference(idle[at], background) > 25) ink++;
                                if (Difference(idle[at], walking[at]) > 25) moved++;
                            }
                        Require(ink > 330 && moved > 85, which + " visible guard and motion: " + ink + " / " + moved);
                        int column = (index % CulturesPerRow) * Duties.Length + i;
                        sheet.SetPixels32(column * TileWidth,(rows - 1 - index / CulturesPerRow) * TileHeight,
                            TileWidth,TileHeight,role == TownGuardRole.Infantry ? idle : walking);
                        person.SetMotion(0, true);
                        person.SetGuardRole(TownGuardRole.Civilian);
                        renderer.GetPropertyBlock(block);
                        Require(filter.sharedMesh == civilian && person.GuardRole == TownGuardRole.Civilian &&
                                block.GetVector(Look) == faceAndCloth && block.GetVector(Clip).x == 68,
                            which + " restored civilian costume and work");
                    }
                    UnityEngine.Object.DestroyImmediate(group);
                }
                sheet.Apply(false);
                string output = Path.GetFullPath("Library/ORBIS-Validation/TownGuardRoles.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllBytes(output, sheet.EncodeToPNG());
                Debug.Log($"PASS town guard art | {families.Length} cultural variants × {Duties.Length} duties, idle/walk and civilian restore | {output}");
            }
            finally
            {
                if (material) material.SetVector("_TownChartCenter", oldCenter);
                RenderTexture.active = oldTarget;
                EditorSceneManager.ClosePreviewScene(scene);
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(tile);
                UnityEngine.Object.DestroyImmediate(sheet);
                ShaderUtil.allowAsyncCompilation = oldAsync;
            }
        }

        static void Require(bool test, string message)
        {
            if (!test) throw new InvalidOperationException("Town guard art | " + message);
        }
        static int Difference(Color32 a, Color32 b) => Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b);
    }
}
