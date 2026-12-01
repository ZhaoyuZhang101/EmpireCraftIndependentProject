#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using EmpireCraft.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Unity 6000 D3D11 Play-Mode art QA: renders the live 3D RTS unit portrait ("大头贴") for every
    /// military arm (Infantry / Archer / Cavalry / Artillery) across several cultures & faction colors
    /// into a single contact sheet so framing, lighting & silhouette separation can be inspected at once.
    /// </summary>
    [InitializeOnLoad]
    public static class RtsPortraitGalleryValidation
    {
        const string Flag = "RtsPortraitGallery.Out";
        const int Cell = 256;

        static readonly RtsArmType[] Arms = { RtsArmType.Infantry, RtsArmType.Archer, RtsArmType.Cavalry, RtsArmType.Artillery };
        static readonly string[] Cultures = { "Huaxia", "Roma", "Neutral" };
        static readonly uint[] Teams = { 0xC94B38u, 0x3E6FB0u, 0x5E9A48u };

        static int lastFrame = -1, frames, cellIndex, cellFrames, unityErrors;
        static double startedAt = -1;
        static bool hooked;
        static RtsUnitPortraitStage stage;
        static Texture2D sheet;
        static readonly List<string> lines = new List<string>();

        static RtsPortraitGalleryValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/RtsPortraitGallery");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add("UNITY_ERR: " + condition);
            }
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!hooked) { Application.logMessageReceived += OnLog; hooked = true; }
            if (!EditorApplication.isPlaying) return;
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (startedAt < 0) startedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - startedAt > 240) { Finish(outDir, 3); return; }

            frames++;
            if (frames < 45) return;

            if (stage == null)
            {
                stage = new RtsUnitPortraitStage(Cell);
                sheet = new Texture2D(Cell * Arms.Length, Cell * Cultures.Length, TextureFormat.RGBA32, false);
            }

            int total = Arms.Length * Cultures.Length;
            if (cellIndex >= total)
            {
                File.WriteAllBytes(Path.Combine(outDir, "portrait_contact_sheet.png"), sheet.EncodeToPNG());
                lines.Add("SHOT portrait_contact_sheet.png");
                Finish(outDir, unityErrors == 0 ? 0 : 1);
                return;
            }

            int ai = cellIndex % Arms.Length;
            int ci = cellIndex / Arms.Length;
            bool combat = (cellIndex & 1) == 1;
            stage.SyncAndRender(Arms[ai], Teams[ci], combat, 1f / 30f, Cultures[ci]);
            cellFrames++;
            if (cellFrames < 8) return;

            var rt = stage.Texture;
            var prev = RenderTexture.active;
            var resolved = RenderTexture.GetTemporary(Cell, Cell, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(rt, resolved);
            RenderTexture.active = resolved;
            var tmp = new Texture2D(Cell, Cell, TextureFormat.RGBA32, false);
            tmp.ReadPixels(new Rect(0, 0, Cell, Cell), 0, 0);
            tmp.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(resolved);

            // Row 0 (top) = first culture
            int dstY = (Cultures.Length - 1 - ci) * Cell;
            sheet.SetPixels(ai * Cell, dstY, Cell, Cell, tmp.GetPixels());
            sheet.Apply();
            UnityEngine.Object.DestroyImmediate(tmp);
            lines.Add($"CELL {Cultures[ci]} {Arms[ai]} team=#{Teams[ci]:X6} combat={combat}");

            cellIndex++;
            cellFrames = 0;
        }

        static void Finish(string outDir, int exit)
        {
            SessionState.EraseString(Flag);
            EditorApplication.update -= Step;
            if (hooked) { Application.logMessageReceived -= OnLog; hooked = false; }
            stage?.Dispose();
            stage = null;
            lines.Add($"SUMMARY cells={cellIndex} unityErrors={unityErrors} exit={exit}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            EditorApplication.Exit(exit);
        }
    }
}
#endif
