#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Editor
{
    /// <summary>
    /// Validates and renders 3D isometric contact sheets of all 14 civilization academy styles x 3 tiers (Lv.1 / Lv.2 / Lv.3)
    /// plus all 6 dedicated scholar travel transport vehicles (Carriage, CamelCaravan, SteppeHorse, RiverBoat, OceanShip, FootRetinue).
    /// Runs cleanly in Unity 6000 batchmode or GUI mode with zero scene dependencies.
    /// </summary>
    public static class TownAcademyArchitectureValidation
    {
        const string OutDir = "ValidationOutput/TownAcademyArchitecture";
        const string AcademiesSheetPath = OutDir + "/academies_sheet.png";
        const string TransportSheetPath = OutDir + "/scholar_transport_sheet.png";
        const string ReportPath = OutDir + "/report.txt";

        [MenuItem("Tools/ORBIS/Civilization/Validate multi-civ academies & scholar transport")]
        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            var lines = new List<string>();
            int failures = 0;

            void Check(bool ok, string msg)
            {
                if (!ok) failures++;
                string line = (ok ? "PASS " : "FAIL ") + msg;
                lines.Add(line);
                Debug.Log("[AcademyArchVal] " + line);
            }

            var holder = new GameObject("AcademyArchitectureValidation") { hideFlags = HideFlags.HideAndDontSave };
            holder.SetActive(false);
            try
            {
                // 1. Validate & render 14 styles x 3 tiers = 42 detailed + 42 compact academy meshes!
                int styles = TownArchitecture.AcademyStyleCount;
                int tiers = TownArchitecture.AcademyTierCount;
                const int LabelW = 104, CellW = 186, CellH = 128, HeaderH = 28;
                int sheetW = LabelW + CellW * tiers;
                int sheetH = HeaderH + CellH * styles;
                var sheet = new Color32[sheetW * sheetH];
                FillRect(sheet, sheetW, sheetH, 0, 0, sheetW, sheetH, new Color32(34, 38, 42, 255));
                DrawText(sheet, sheetW, sheetH, 8, sheetH - 18, "CIV STYLE", new Color32(236, 214, 158, 255));
                DrawText(sheet, sheetW, sheetH, LabelW + 14, sheetH - 18, "LV1 STUDY", new Color32(236, 214, 158, 255));
                DrawText(sheet, sheetW, sheetH, LabelW + CellW + 14, sheetH - 18, "LV2 COLLEGE", new Color32(236, 214, 158, 255));
                DrawText(sheet, sheetW, sheetH, LabelW + CellW * 2 + 14, sheetH - 18, "LV3 GRAND ACADEMY", new Color32(236, 214, 158, 255));

                var allHashes = new HashSet<ulong>();
                int meshPairsChecked = 0;
                Material sharedMat = null;

                for (int sIdx = 0; sIdx < styles; sIdx++)
                {
                    var style = (TownArchitecture.AcademyStyle)sIdx;
                    int bottom = sheetH - HeaderH - (sIdx + 1) * CellH;
                    Color32 rowBg = (sIdx & 1) == 0 ? new Color32(48, 53, 58, 255) : new Color32(42, 46, 51, 255);
                    FillRect(sheet, sheetW, sheetH, 0, bottom, sheetW, CellH - 1, rowBg);
                    DrawText(sheet, sheetW, sheetH, 8, bottom + CellH / 2 - 4, TownArchitecture.AcademyStyleLabel(style), new Color32(244, 234, 213, 255));

                    var tierHashes = new HashSet<ulong>();
                    float prevVolume = 0f;
                    for (int tier = 1; tier <= tiers; tier++)
                    {
                        var near = TownArchitecture.Academy(holder.transform, style, tier, simplified: false);
                        var far = TownArchitecture.Academy(holder.transform, style, tier, simplified: true);
                        try
                        {
                            var closeMesh = near.GetComponent<MeshFilter>().sharedMesh;
                            var compactMesh = far.GetComponent<MeshFilter>().sharedMesh;
                            var nearRend = near.GetComponent<MeshRenderer>();
                            var farRend = far.GetComponent<MeshRenderer>();
                            if (!sharedMat) sharedMat = nearRend.sharedMaterial;

                            bool meshOk = VerifyMesh(closeMesh, out string errClose) && VerifyMesh(compactMesh, out string errCompact);
                            Check(meshOk, $"{style} Lv{tier} geometry valid (close={closeMesh.vertexCount}v, compact={compactMesh.vertexCount}v)");
                            Check(closeMesh.vertexCount >= compactMesh.vertexCount,
                                $"{style} Lv{tier} detailed LOD ({closeMesh.vertexCount}) >= compact LOD ({compactMesh.vertexCount})");
                            Check(nearRend.shadowCastingMode == ShadowCastingMode.On && nearRend.receiveShadows &&
                                  nearRend.sharedMaterial == sharedMat && farRend.sharedMaterial == sharedMat,
                                $"{style} Lv{tier} shadow casting & shared TownArchitecture material valid");

                            Bounds b = closeMesh.bounds;
                            Check(b.min.y >= -0.08f && b.size.x <= 8.5f && b.size.z <= 6.5f && b.max.y <= 6.2f,
                                $"{style} Lv{tier} lot bounds clean ({b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2}m, minY={b.min.y:F2})");

                            ulong h = HashMesh(closeMesh);
                            Check(tierHashes.Add(h) && allHashes.Add(h),
                                $"{style} Lv{tier} has unique 3D silhouette (hash={h:X8})");

                            float vol = b.size.x * b.size.y * b.size.z;
                            if (tier > 1)
                                Check(vol > prevVolume * 1.10f, $"{style} Lv{tier} scales grander than Lv{tier - 1} (vol {vol:F1} > {prevVolume:F1})");
                            prevVolume = vol;

                            RenderIsometric(closeMesh, sheet, sheetW, sheetH,
                                LabelW + (tier - 1) * CellW + 4, bottom + 4, CellW - 8, CellH - 8);
                            meshPairsChecked++;
                        }
                        finally
                        {
                            Object.DestroyImmediate(near);
                            Object.DestroyImmediate(far);
                        }
                    }
                }

                // 2. Validate & render all 6 dedicated scholar travel transport vehicles!
                var modes = (AW3TravelTransportMode[])Enum.GetValues(typeof(AW3TravelTransportMode));
                const int TCellW = 210, TCellH = 170, THeader = 32;
                int tW = TCellW * 3, tH = THeader + TCellH * 2;
                var tSheet = new Color32[tW * tH];
                FillRect(tSheet, tW, tH, 0, 0, tW, tH, new Color32(36, 40, 44, 255));
                DrawText(tSheet, tW, tH, 10, tH - 20, "DEDICATED SCHOLAR TRAVEL TRANSPORT 3D MODELS", new Color32(236, 214, 158, 255));
                var transportHashes = new HashSet<ulong>();

                for (int i = 0; i < modes.Length; i++)
                {
                    var mode = modes[i];
                    var go = TownArchitecture.ScholarParty(holder.transform, mode);
                    try
                    {
                        var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                        bool ok = VerifyMesh(mesh, out _);
                        Check(ok && mesh.vertexCount >= 120, $"ScholarParty {mode} geometry valid ({mesh.vertexCount}v)");
                        Check(transportHashes.Add(HashMesh(mesh)), $"ScholarParty {mode} has unique silhouette");
                        int col = i % 3, row = i / 3;
                        int bx = col * TCellW, by = tH - THeader - (row + 1) * TCellH;
                        FillRect(tSheet, tW, tH, bx + 2, by + 2, TCellW - 4, TCellH - 4, new Color32(48, 53, 58, 255));
                        DrawText(tSheet, tW, tH, bx + 10, by + TCellH - 18, mode.ToString().ToUpperInvariant(), new Color32(244, 234, 213, 255));
                        RenderIsometric(mesh, tSheet, tW, tH, bx + 6, by + 6, TCellW - 12, TCellH - 28, yawDeg: -135f);
                    }
                    finally
                    {
                        Object.DestroyImmediate(go);
                    }
                }

                // 3. Verify culture alias resolution covers all major ORBIS families!
                Check(TownArchitecture.ResolveAcademyStyle("Huaxia") == TownArchitecture.AcademyStyle.Huaxia &&
                      TownArchitecture.ResolveAcademyStyle("Culture_华夏") == TownArchitecture.AcademyStyle.Huaxia &&
                      TownArchitecture.ResolveAcademyStyle("Japan") == TownArchitecture.AcademyStyle.Japan &&
                      TownArchitecture.ResolveAcademyStyle("Xizang") == TownArchitecture.AcademyStyle.Xizang &&
                      TownArchitecture.ResolveAcademyStyle("Roma") == TownArchitecture.AcademyStyle.Roma &&
                      TownArchitecture.ResolveAcademyStyle("Frankish") == TownArchitecture.AcademyStyle.Gothic &&
                      TownArchitecture.ResolveAcademyStyle("Arab") == TownArchitecture.AcademyStyle.Islamic &&
                      TownArchitecture.ResolveAcademyStyle("Persepolis") == TownArchitecture.AcademyStyle.Islamic &&
                      TownArchitecture.ResolveAcademyStyle("Egypt") == TownArchitecture.AcademyStyle.Egypt &&
                      TownArchitecture.ResolveAcademyStyle("India") == TownArchitecture.AcademyStyle.India &&
                      TownArchitecture.ResolveAcademyStyle("Youmu") == TownArchitecture.AcademyStyle.Steppe &&
                      TownArchitecture.ResolveAcademyStyle("Aztec") == TownArchitecture.AcademyStyle.Aztec &&
                      TownArchitecture.ResolveAcademyStyle("Swahili") == TownArchitecture.AcademyStyle.African &&
                      TownArchitecture.ResolveAcademyStyle("Ojibwe") == TownArchitecture.AcademyStyle.Woodland,
                    "All 14 civilization academy culture aliases resolve cleanly");

                SavePng(AcademiesSheetPath, sheetW, sheetH, sheet);
                SavePng(TransportSheetPath, tW, tH, tSheet);

                string summary = $"SUMMARY styles={styles} tiers={tiers} meshPairs={meshPairsChecked} transports={modes.Length} failures={failures}";
                lines.Add(summary);
                File.WriteAllLines(ReportPath, lines);
                Debug.Log("[AcademyArchVal] " + summary + " | " + Path.GetFullPath(AcademiesSheetPath));

                if (Application.isBatchMode)
                    EditorApplication.Exit(failures == 0 ? 0 : 1);
            }
            catch (Exception ex)
            {
                lines.Add("EXCEPTION: " + ex);
                File.WriteAllLines(ReportPath, lines);
                Debug.LogException(ex);
                if (Application.isBatchMode) EditorApplication.Exit(2);
                else throw;
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        static bool VerifyMesh(Mesh m, out string error)
        {
            error = null;
            if (!m || m.vertexCount < 24 || m.triangles.Length < 24) { error = "empty mesh"; return false; }
            var verts = m.vertices;
            var norms = m.normals;
            var cols = m.colors32;
            if (norms.Length != verts.Length || cols.Length != verts.Length) { error = "missing attributes"; return false; }
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i], n = norms[i];
                if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsNaN(n.x) || n.sqrMagnitude < 0.25f)
                { error = "invalid vertex/normal"; return false; }
            }
            return true;
        }

        static ulong HashMesh(Mesh m)
        {
            ulong h = 14695981039346656037UL;
            var v = m.vertices;
            var c = m.colors32;
            h = unchecked((h ^ (uint)v.Length) * 1099511628211UL);
            for (int i = 0; i < v.Length; i += Math.Max(1, v.Length / 96))
            {
                int qx = Mathf.RoundToInt(v[i].x * 20f);
                int qy = Mathf.RoundToInt(v[i].y * 20f);
                int qz = Mathf.RoundToInt(v[i].z * 20f);
                h = unchecked((h ^ (uint)(qx * 73856093 ^ qy * 19349663 ^ qz * 83492791 ^ c[i].r)) * 1099511628211UL);
            }
            return h;
        }

        // Crisp top-down 3/4 isometric 3D triangle rasterizer with Z-buffer & warm directional daylight shading
        static void RenderIsometric(Mesh mesh, Color32[] dst, int dstW, int dstH, int ox, int oy, int w, int h, float yawDeg = 32f)
        {
            var verts = mesh.vertices;
            var norms = mesh.normals;
            var cols = mesh.colors32;
            var tris = mesh.triangles;

            // Apply yaw first, then pitch -28° in screen space so camera ALWAYS looks down onto roofs/decks regardless of yaw!
            Quaternion rot = Quaternion.Euler(-28f, 0f, 0f) * Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 sun = new Vector3(-0.48f, 0.78f, -0.42f).normalized;

            var proj = new Vector3[verts.Length];
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = rot * verts[i];
                proj[i] = p;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }
            float spanX = Mathf.Max(0.5f, maxX - minX);
            float spanY = Mathf.Max(0.5f, maxY - minY);
            float scale = Mathf.Min((w - 10f) / spanX, (h - 10f) / spanY);
            float cx = (minX + maxX) * 0.5f;
            float cy = (minY + maxY) * 0.5f;

            var zbuf = new float[w * h];
            for (int i = 0; i < zbuf.Length; i++) zbuf[i] = float.NegativeInfinity;

            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector3 p0 = proj[i0], p1 = proj[i1], p2 = proj[i2];
                Vector2 s0 = new Vector2((p0.x - cx) * scale + w * 0.5f, (p0.y - cy) * scale + h * 0.5f);
                Vector2 s1 = new Vector2((p1.x - cx) * scale + w * 0.5f, (p1.y - cy) * scale + h * 0.5f);
                Vector2 s2 = new Vector2((p2.x - cx) * scale + w * 0.5f, (p2.y - cy) * scale + h * 0.5f);

                float area = (s1.x - s0.x) * (s2.y - s0.y) - (s2.x - s0.x) * (s1.y - s0.y);
                if (Mathf.Abs(area) < 0.01f) continue;

                // Back-face cull in rotated view space (-Z is toward camera in Unity after Euler rot)
                Vector3 nWorld = (norms[i0] + norms[i1] + norms[i2]).normalized;
                float ndl = Mathf.Max(0f, Vector3.Dot(nWorld, sun));
                float sky = 0.5f + 0.5f * Mathf.Clamp(nWorld.y, -1f, 1f);
                float light = 0.34f + 0.66f * ndl + 0.16f * sky;

                Color32 baseC = cols[i0];
                Color32 shaded = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseC.r * light), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseC.g * light * 0.99f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(baseC.b * light * 0.96f), 0, 255),
                    255);

                int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(s0.x, Mathf.Min(s1.x, s2.x))), 0, w - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(s0.x, Mathf.Max(s1.x, s2.x))), 0, w - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(s0.y, Mathf.Min(s1.y, s2.y))), 0, h - 1);
                int y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(s0.y, Mathf.Max(s1.y, s2.y))), 0, h - 1);
                float invA = 1f / area;

                for (int py = y0; py <= y1; py++)
                {
                    float fy = py + 0.5f;
                    for (int px = x0; px <= x1; px++)
                    {
                        float fx = px + 0.5f;
                        float w0 = ((s1.x - fx) * (s2.y - fy) - (s2.x - fx) * (s1.y - fy)) * invA;
                        float w1 = ((s2.x - fx) * (s0.y - fy) - (s0.x - fx) * (s2.y - fy)) * invA;
                        float w2 = 1f - w0 - w1;
                        if (w0 < -0.001f || w1 < -0.001f || w2 < -0.001f) continue;
                        // Higher -z is closer to camera
                        float depth = -(w0 * p0.z + w1 * p1.z + w2 * p2.z);
                        int zi = py * w + px;
                        if (depth > zbuf[zi])
                        {
                            zbuf[zi] = depth;
                            int dx = ox + px, dy = oy + py;
                            if (dx >= 0 && dx < dstW && dy >= 0 && dy < dstH)
                                dst[dy * dstW + dx] = shaded;
                        }
                    }
                }
            }
        }

        static void FillRect(Color32[] buf, int w, int h, int x, int y, int rw, int rh, Color32 c)
        {
            int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y), x1 = Mathf.Min(w, x + rw), y1 = Mathf.Min(h, y + rh);
            for (int py = y0; py < y1; py++)
                for (int px = x0; px < x1; px++)
                    buf[py * w + px] = c;
        }

        static void SavePng(string path, int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            try
            {
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(tex); }
        }

        // Tiny crisp 3x5 bitmap font for contact-sheet labels
        static readonly Dictionary<char, string> Font3x5 = new Dictionary<char, string>
        {
            ['A'] = "010101111101101", ['B'] = "110101110101110", ['C'] = "011100100100011",
            ['D'] = "110101101101110", ['E'] = "111100110100111", ['F'] = "111100110100100",
            ['G'] = "011100101101011", ['H'] = "101101111101101", ['I'] = "111010010010111",
            ['J'] = "001001001101010", ['K'] = "101101110101101", ['L'] = "100100100100111",
            ['M'] = "101111101101101", ['N'] = "110101101101101", ['O'] = "010101101101010",
            ['P'] = "110101110100100", ['Q'] = "010101101010001", ['R'] = "110101110101101",
            ['S'] = "011100010001110", ['T'] = "111010010010010", ['U'] = "101101101101111",
            ['V'] = "101101101010010", ['W'] = "101101101111101", ['X'] = "101101010101101",
            ['Y'] = "101101010010010", ['Z'] = "111001010100111",
            ['0'] = "111101101101111", ['1'] = "010110010010111", ['2'] = "110001010100111",
            ['3'] = "110001010001110", ['4'] = "101101111001001", ['5'] = "111100110001110",
            ['6'] = "011100111101111", ['7'] = "111001010010010", ['8'] = "111101111101111",
            ['9'] = "111101111001110", [' '] = "000000000000000", ['_'] = "000000000000111"
        };

        static void DrawText(Color32[] buf, int w, int h, int x, int y, string text, Color32 c)
        {
            int curX = x;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = char.ToUpperInvariant(text[i]);
                if (Font3x5.TryGetValue(ch, out string glyph))
                {
                    for (int gy = 0; gy < 5; gy++)
                        for (int gx = 0; gx < 3; gx++)
                            if (glyph[gy * 3 + gx] == '1')
                                FillRect(buf, w, h, curX + gx * 2, y + (4 - gy) * 2, 2, 2, c);
                }
                curX += 8;
            }
        }
    }
}
#endif
