#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Offline plan-view art QA for terrain-adaptive organic city growth: renders the Era 1 core, the curved
    /// Era 2 / Era 3 wall rings, every zoned parcel (rotated to its frontage, sized by skyline storeys) and the
    /// bending avenues/boulevards for the three historical urban forms across two seeds.
    /// </summary>
    public static class OrganicCityLayoutValidation
    {
        const int Panel = 420;
        static readonly (string family, string label)[] Forms =
        {
            ("Huaxia", "planned grid"), ("Germanic", "organic burg"), ("Arab", "round city")
        };

        [MenuItem("ORBIS/Validation/Organic City Layout Plans")]
        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/OrganicCityLayout");
            Directory.CreateDirectory(outDir);
            var lines = new List<string>();
            int failures = 0;
            var sheet = new Texture2D(Panel * Forms.Length, Panel * 2, TextureFormat.RGBA32, false);
            var px = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(214, 204, 176, 255);

            for (int f = 0; f < Forms.Length; f++)
                for (int s = 0; s < 2; s++)
                {
                    var town = new TownSettlement("规划" + f + s, Vector2.zero, true, false, 1000 + f * 37 + s * 911)
                    {
                        LayoutFamilyOverride = Forms[f].family
                    };
                    town.RebuildOrganicLayoutPreview();
                    var r1 = town.ExpansionRings[0].Layout;
                    var r2 = town.ExpansionRings[1].Layout;
                    bool ok = r1.IsOrganic && r2.IsOrganic && r2.EnclosedAreaSqM > r1.EnclosedAreaSqM * 1.3f
                              && r1.EnclosedAreaSqM > TownFortifications.ForRing(0).EnclosedAreaSqM * 1.8f;
                    // Every parcel must sit strictly inside its ring belt
                    foreach (var lot in town.ExpansionLots)
                    {
                        var inner = lot.Ring == 1 ? TownFortifications.ForRing(0) : r1;
                        var outer = lot.Ring == 1 ? r1 : r2;
                        if (inner.OutlineContains(lot.Position, -.2f) || !outer.OutlineContains(lot.Position, .2f)) { ok = false; break; }
                    }
                    if (!ok) failures++;
                    lines.Add($"{(ok ? "PASS" : "FAIL")} {Forms[f].family} seed{s}: form={town.UrbanForm} era2={r1.EnclosedAreaSqM:0}m2 era3={r2.EnclosedAreaSqM:0}m2");
                    DrawPanel(px, sheet.width, f * Panel, (1 - s) * Panel, town, r1, r2);
                }

            sheet.SetPixels32(px);
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "organic_layout_plans.png"), sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            lines.Add("SHOT organic_layout_plans.png");
            lines.Add($"SUMMARY failures={failures}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            Debug.Log("[OrganicCityLayout] " + string.Join(" | ", lines));
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static void DrawPanel(Color32[] px, int stride, int ox, int oy, TownSettlement town, TownFortifications r1, TownFortifications r2)
        {
            float scale = (Panel - 30) / 2f / 52f; // ±52 m fits the panel
            Vector2 Map(Vector2 p) => new Vector2(ox + Panel * .5f + p.x * scale, oy + Panel * .5f + p.y * scale);

            void Plot(int x, int y, Color32 c)
            {
                if (x < ox || y < oy || x >= ox + Panel || y >= oy + Panel) return;
                px[y * stride + x] = c;
            }
            void Line(Vector2 a, Vector2 b, Color32 c, float w)
            {
                var A = Map(a); var B = Map(b);
                int steps = Mathf.CeilToInt((B - A).magnitude * 2f) + 1;
                int r = Mathf.CeilToInt(w);
                for (int i = 0; i <= steps; i++)
                {
                    var p = Vector2.Lerp(A, B, i / (float)steps);
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (dx * dx + dy * dy <= w * w) Plot(Mathf.RoundToInt(p.x) + dx, Mathf.RoundToInt(p.y) + dy, c);
                }
            }
            void Box(Vector2 c, float yawDeg, float half, Color32 col)
            {
                float a = -yawDeg * Mathf.Deg2Rad;
                var t = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * half;
                var n = new Vector2(-t.y, t.x);
                var A = Map(c - t - n); var B = Map(c + t - n); var C = Map(c + t + n); var D = Map(c - t + n);
                float minX = Mathf.Min(A.x, B.x, C.x, D.x), maxX = Mathf.Max(A.x, B.x, C.x, D.x);
                float minY = Mathf.Min(A.y, B.y, C.y, D.y), maxY = Mathf.Max(A.y, B.y, C.y, D.y);
                for (int y = Mathf.FloorToInt(minY); y <= maxY; y++)
                    for (int x = Mathf.FloorToInt(minX); x <= maxX; x++)
                    {
                        var p = new Vector2(x, y);
                        if (Cross(B - A, p - A) >= 0 && Cross(C - B, p - B) >= 0 && Cross(D - C, p - C) >= 0 && Cross(A - D, p - D) >= 0)
                            Plot(x, y, col);
                    }
            }

            var road = new Color32(150, 132, 104, 255);
            foreach (var street in town.Streets) for (int i = 1; i < street.Points.Length; i++) Line(street.Points[i - 1], street.Points[i], road, 1.2f);
            foreach (var set in new[] { town.MiddleRingStreetsPreview, town.OuterRingStreetsPreview })
                if (set != null) foreach (var street in set) for (int i = 1; i < street.Points.Length; i++) Line(street.Points[i - 1], street.Points[i], road, 1.6f);

            foreach (var lot in town.ExpansionLots)
            {
                byte shade = (byte)Mathf.Clamp(190 - (lot.Storeys - 1f) * 300f, 90, 200);
                var col = lot.Kind == TownBuildingKind.Market ? new Color32(186, 92, 60, 255)
                    : lot.Kind == TownBuildingKind.Watchtower ? new Color32(90, 90, 110, 255)
                    : new Color32(shade, (byte)(shade * .82f), (byte)(shade * .62f), 255);
                Box(lot.Position, lot.YawDeg, 1.65f, col);
            }
            foreach (var lot in town.Lots) Box(lot.Position, 0f, 1.9f, new Color32(120, 70, 50, 255));

            void Ring(TownFortifications layout, Color32 col, float w)
            {
                for (int i = 0; i < TownFortifications.SectionCount; i++)
                {
                    var s = layout.Sections[i];
                    var half = s.Tangent * (s.Length * .5f);
                    Line(s.Center - half, s.Center + half, s.Gate ? new Color32(200, 40, 30, 255) : col, w);
                }
            }
            Ring(TownFortifications.ForRing(0), new Color32(70, 60, 52, 255), 2.2f);
            Ring(r1, new Color32(96, 86, 76, 255), 2.2f);
            Ring(r2, new Color32(60, 66, 80, 255), 2.6f);
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
#endif
