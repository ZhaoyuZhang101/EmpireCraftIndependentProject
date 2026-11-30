#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    public static class TownWallEncounterArtRegression
    {
        const int Width = 288, Height = 204;

        [MenuItem("Tools/ORBIS/Civilization/Validate wall encounter poses")]
        public static void Run()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            bool async = ShaderUtil.allowAsyncCompilation;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var sheet = new Texture2D(Width * 5, Height, TextureFormat.RGB24, false);
            var combatSheet = new Texture2D(Width * 7, Height * 2, TextureFormat.RGB24, false);
            var recoilSheet = new Texture2D(Width * 4, Height, TextureFormat.RGB24, false);
            var root = new GameObject("Wall encounter art review") { layer = 30 };
            SceneManager.MoveGameObjectToScene(root, scene);
            Material material = null;
            Vector4 oldCenter = default;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var camera = TownDemoView.Child(root.transform, "Camera").gameObject.AddComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.cullingMask = 1 << root.layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.11f, .14f, .16f, 0);
                camera.orthographic = true;
                camera.orthographicSize = 1.43f;
                camera.aspect = (float)Width / Height;
                camera.allowMSAA = camera.allowHDR = false;
                camera.renderingPath = RenderingPath.Forward;
                camera.targetTexture = target;
                camera.transform.position = new Vector3(.8f, 2.1f, 5.8f);
                camera.transform.LookAt(new Vector3(0, 1.02f, 0));
                var lamp = TownDemoView.Child(root.transform, "Daylight").gameObject.AddComponent<Light>();
                lamp.type = LightType.Directional;
                lamp.transform.rotation = Quaternion.Euler(40, -32, 0);
                var defender = HanTownVillager.Create(root.transform, 2, "Huaxia");
                var visitor = HanTownVillager.Create(root.transform, 1, "Roma");
                defender.SetGuardRole(TownGuardRole.Infantry);
                visitor.SetGuardRole(TownGuardRole.Infantry);
                material = HanTownVillager.SharedMaterial;
                oldCenter = material.GetVector("_TownChartCenter");
                material.SetVector("_TownChartCenter", Vector4.zero);
                var normalAtlas = HanTownVillager.PoseAtlas;
                var normalBounds = defender.LocalModelBounds;
                defender.transform.SetPositionAndRotation(new Vector3(-.64f, 0, -.07f), Quaternion.Euler(0, 90, 0));
                visitor.transform.SetPositionAndRotation(new Vector3(.62f, -.08f, .07f), Quaternion.Euler(0, -90, 0));
                Require(normalAtlas.height == 98 && defender.PoseMesh != visitor.PoseMesh && defender.CultureFamily != visitor.CultureFamily,
                    "Normal guard frames or opposing cultural figures");
                for (int slot = 0; slot < TownWallWalk.SlotsPerSide; slot++)
                {
                    float arrival = 3.15f + slot * .36f;
                    Require(!TownWallEncounter.AtParapet(arrival - .01f, slot) && TownWallEncounter.AtParapet(arrival + .01f, slot), "Staggered arrivals");
                    Require(TownWallEncounter.StrikePhase(arrival - .01f, slot) == 0 &&
                        Mathf.Abs(TownWallEncounter.StrikePhase(arrival + .75f, slot) - .5f) < .001f, "Pauseable beat clock");
                }

                Color32[] Sample(int tile, Texture2D destination)
                {
                    camera.Render(); RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    var pixels = image.GetPixels32();
                    int ink = 0;
                    foreach (var p in pixels) if (p.a > 128) ink++;
                    Require(ink > 800, "Empty guard render");
                    int columns = destination.width / Width;
                    int row = destination.height / Height - 1 - tile / columns;
                    destination.SetPixels32(tile % columns * Width, row * Height, Width, Height, pixels);
                    return pixels;
                }
                Color32[] Exchange(int column, float phase)
                {
                    defender.SetWallPose(false, phase);
                    visitor.SetWallPose(false, phase + .5f);
                    int id = Shader.PropertyToID("_HanPose");
                    var row = defender.PoseProperties.GetVector(id);
                    Require(row.x >= 98 && row.y < 155 && row.w == 0 && !defender.IsClimbingWall, "Legacy exchange samples original atk1");
                    return Sample(column, sheet);
                }
                var brace = Exchange(0, .18f);
                var strike = Exchange(1, .47f);
                var recover = Exchange(2, .77f);
                Require(Changed(brace, strike) > 160 && Changed(strike, recover) > 120 && Changed(recover, brace) > 85,
                    "The brace, contact and recovery silhouettes must all read");
                defender.gameObject.SetActive(false);
                visitor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, -67, 0));
                visitor.SetWallPose(true, .105f);
                var reach = Sample(3, sheet);
                visitor.SetWallPose(true, .23f);
                var step = Sample(4, sheet);
                Require(visitor.IsClimbingWall && Changed(reach, step) > 140, "Alternating climbing limbs");
                Require(HanTownVillager.PoseAtlas.height == 728 && root.GetComponentsInChildren<HanTownVillager>(true).Length == 2 &&
                    defender.GetComponentsInChildren<MeshRenderer>(true).Length == 1, "Bounded actors and shared atlas");
                var clips = new[] { ("atk1", .31f), ("atk2", .19f), ("atk3", .27f), ("atk4", .26f),
                    ("atk5", .38f), ("dashAtk", .24f), ("spinAtk", .35f), ("hurt", .075f), ("guard", .65f),
                    ("block", .06f), ("idleCombat", .5f), ("dodge", .21f), ("dodgeBack", .15f), ("death", .78f) };
                int poseId = Shader.PropertyToID("_HanPose");
                float previousRow = -1;
                Color32[] idle = null, guard = null;
                for (int i = 0; i < clips.Length; i++)
                {
                    var (name, time) = clips[i];
                    visitor.SetHanCombatPose(name, time);
                    var row = visitor.PoseProperties.GetVector(poseId);
                    Require(visitor.HasWallPose && !visitor.IsClimbingWall && row.w == 0 && row.x > previousRow,
                        "Han source action row " + name);
                    previousRow = row.x;
                    var pixels = Sample(i, combatSheet);
                    if (name == "guard") guard = pixels;
                    if (name == "idleCombat") idle = pixels;
                    var box = visitor.LocalModelBounds;
                    visitor.SetHanCombatPose(name, time);
                    Require(visitor.PoseProperties.GetVector(poseId) == row && visitor.LocalModelBounds == box,
                        "Hitstop changed the pose or culling bounds " + name);
                }
                Require(Changed(guard, idle) > 85, "Original held guard and idle silhouettes");
                visitor.SetHanCombatPose("guardBreak", 0);
                var guardBreak = visitor.PoseProperties.GetVector(poseId);
                visitor.SetHanCombatPose("hurt", .075f);
                Require(visitor.PoseProperties.GetVector(poseId) == guardBreak, "Original guard-break snap time");
                var held = Sample(0, recoilSheet);
                var footing = visitor.transform.position;
                var baseBox = visitor.LocalModelBounds;
                visitor.SetHanCombatPose("hurt", .075f, 1, -1, new Vector2(.014f, -.008f));
                var recoiled = Sample(1, recoilSheet);
                Require(visitor.PoseProperties.GetVector(poseId) == guardBreak && visitor.transform.position == footing &&
                    visitor.LocalModelBounds.Contains(baseBox.min) && visitor.LocalModelBounds.Contains(baseBox.max) &&
                    Changed(held, recoiled) > 100, "Source recoil must move the body during a frozen frame at fixed footing");
                visitor.SetHanCombatPose("hurt", .075f, 1, 1, Vector2.zero);
                Require(Changed(recoiled, Sample(2, recoilSheet)) > 70, "Opposite source recoil side");
                visitor.SetHanCombatPose("hurt", .075f, -.4f, 1, Vector2.zero);
                Require(Changed(recoiled, Sample(3, recoilSheet)) > 100, "Signed attacker recoil");
                defender.SetMotion(0, false);
                visitor.SetMotion(0, false);
                Require(HanTownVillager.PoseAtlas == normalAtlas && defender.LocalModelBounds == normalBounds &&
                    visitor.PoseProperties.GetVector(Shader.PropertyToID("_HanImpact")) == Vector4.zero &&
                    defender.PoseProperties.GetVector(Shader.PropertyToID("_HanPose")).w == 1, "Release special poses and restore ordinary playback");
                sheet.Apply(false);
                combatSheet.Apply(false);
                recoilSheet.Apply(false);
                var output = Path.GetFullPath("ValidationOutput/TownStreets/wall-encounter-poses.png");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllBytes(output, sheet.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(output), "han-mmo-combat-poses.png"), combatSheet.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(output), "han-mmo-hit-recoil.png"), recoilSheet.EncodeToPNG());
                Debug.Log("PASS wall encounter art: paired brace, strike, recovery, alternating climbs, cultural meshes, " +
                    "14 original Han MMO actions, frozen pose bounds and original guard break, normal atlas/playback restored. " + output);
            }
            finally
            {
                if (material) material.SetVector("_TownChartCenter", oldCenter);
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(image); Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(combatSheet);
                Object.DestroyImmediate(recoilSheet);
                RenderTexture.ReleaseTemporary(target);
                EditorSceneManager.ClosePreviewScene(scene);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        static int Changed(Color32[] a, Color32[] b)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++)
                if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > 35) n++;
            return n;
        }
        static void Require(bool valid, string label) { if (!valid) throw new InvalidOperationException(label); }
    }
}
#endif
