#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Play-mode art QA lineup for town residents: occupations with their garments & props (male/female),
    /// children of every life stage, and walking / running / working motion — rendered under studio lighting.
    /// </summary>
    [InitializeOnLoad]
    public static class ResidentLineupValidation
    {
        const string Flag = "ResidentLineup.Out";
        const int Layer = 29, W = 1800, H = 760;
        static readonly Vector3 Origin = new Vector3(0f, -2600f, 0f);

        static int lastFrame = -1, frames, errors;
        static bool hooked;
        static readonly List<string> lines = new List<string>();
        static readonly List<(HanTownVillager actor, float motion, bool work)> cast = new List<(HanTownVillager, float, bool)>();
        static GameObject stageRoot;
        static Camera cam;
        static RenderTexture rt;

        static ResidentLineupValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, ""))) EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/ResidentLineup");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string c, string s, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; lines.Add("UNITY_ERR: " + c); }
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!hooked) { Application.logMessageReceived += OnLog; hooked = true; }
            if (!EditorApplication.isPlaying || Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            frames++;
            if (frames == 40) Build();
            if (frames > 40 && frames < 70)
            {
                foreach (var c in cast) c.actor.SetMotion(c.motion, c.work);
                Light();
            }
            if (frames == 70)
            {
                Light();
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(outDir, "resident_lineup.png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                lines.Add("SHOT resident_lineup.png");
                bool childOk = cast.Exists(c => c.actor.AgeClass == 1) && cast.Exists(c => c.actor.AgeClass == 3) && cast.Exists(c => c.actor.AgeClass == 2);
                bool runOk = cast.Exists(c => c.actor.IsRunning);
                lines.Add((childOk ? "PASS" : "FAIL") + " child life stages (small child / child / teen) present");
                lines.Add((runOk ? "PASS" : "FAIL") + " running residents lean into an accelerated stride");
                int fails = (childOk ? 0 : 1) + (runOk ? 0 : 1);
                lines.Add($"SUMMARY failures={fails} unityErrors={errors}");
                File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
                SessionState.EraseString(Flag);
                EditorApplication.update -= Step;
                EditorApplication.Exit(fails == 0 && errors == 0 ? 0 : 1);
            }
        }

        static void Light()
        {
            TownArchitecture.SyncStudioLighting(
                new Vector4(Origin.x - 6f, Origin.y + 3.5f, Origin.z - 3f, 14f),
                new Vector4(Origin.x + 6f, Origin.y + 3.5f, Origin.z - 3f, 14f),
                new Vector4(Origin.x, Origin.y + 1.6f, Origin.z - 2f, .55f),
                keyDir: new Vector3(-.25f, .62f, -.74f), keyColor: new Color(1.18f, 1.08f, .94f), rimColor: new Color(1.0f, .86f, .6f));
        }

        static void Build()
        {
            stageRoot = new GameObject("ResidentLineupStage");
            stageRoot.transform.position = Origin;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.layer = Layer;
            floor.transform.SetParent(stageRoot.transform, false);
            floor.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(40f, 14f, 1f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = TownArchitecture.InteriorSharedMaterial;

            var jobs = new[]
            {
                TownProfession.Farmer, TownProfession.Carpenter, TownProfession.Smith, TownProfession.Merchant,
                TownProfession.Scholar, TownProfession.Porter, TownProfession.Fisher, TownProfession.Doctor,
                TownProfession.Weaver, TownProfession.Cook, TownProfession.Woodcutter, TownProfession.Stonecutter
            };
            for (int i = 0; i < jobs.Length; i++)
            {
                bool female = jobs[i] == TownProfession.Weaver || jobs[i] == TownProfession.Cook || (i % 3 == 2);
                var a = Spawn(i * 2 + (female ? 1 : 0), new Vector3(-8.8f + i * 1.6f, 0f, 1.4f), 180f);
                a.SetLife(jobs[i], 0);
                bool working = i % 2 == 0;
                cast.Add((a, working ? 0f : .7f, working));
                lines.Add($"ADULT {jobs[i]} female={a.IsFemale} working={working}");
            }
            // Children: small child, child, teen (both sexes), plus running children and a running adult
            (int stage, bool female, float motion)[] kids =
            {
                (3, false, 0f), (3, true, .6f), (1, false, 0f), (1, true, .7f), (2, false, 0f), (2, true, .7f),
                (1, false, 1.8f), (1, true, 1.6f), (2, false, 1.9f), (0, false, 1.9f), (0, true, 1.7f)
            };
            for (int i = 0; i < kids.Length; i++)
            {
                var a = Spawn(40 + i * 2 + (kids[i].female ? 1 : 0), new Vector3(-8.0f + i * 1.6f, 0f, -1.0f), kids[i].motion > 1f ? 90f : 180f);
                a.SetLife(kids[i].stage == 0 ? TownProfession.Porter : TownProfession.Child, kids[i].stage);
                cast.Add((a, kids[i].motion, false));
                lines.Add($"YOUNG stage={kids[i].stage} female={a.IsFemale} motion={kids[i].motion}");
            }

            var camGo = new GameObject("LineupCamera") { layer = Layer };
            camGo.transform.SetParent(stageRoot.transform, false);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.16f, .14f, .12f);
            cam.fieldOfView = 26f;
            cam.nearClipPlane = .1f; cam.farClipPlane = 60f;
            camGo.transform.position = Origin + new Vector3(0f, 6.2f, -19.5f);
            camGo.transform.LookAt(Origin + new Vector3(0f, .9f, .2f));
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();
            cam.targetTexture = rt;
        }

        static HanTownVillager Spawn(int variant, Vector3 local, float yaw)
        {
            var a = HanTownVillager.Create(stageRoot.transform, variant, "Huaxia", 4242, portrait: true);
            a.transform.localPosition = local;
            a.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            a.ConfigureForStudio(Layer, 0u, 0f, hideStrawHat: false);
            return a;
        }
    }
}
#endif
