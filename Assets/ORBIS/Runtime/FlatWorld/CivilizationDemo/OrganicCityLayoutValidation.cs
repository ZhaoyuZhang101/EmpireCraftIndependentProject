#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Offline plan-view art QA for terrain-adaptive organic city growth (因地制宜) & suburban farmsteads (城郊农庄):
    ///   - Row 1: Planned grid (Huaxia), Organic medieval burg (Germanic), Round city (Arab), Riverfront city (滨河城)
    ///   - Row 2: Coastal bay port (临海港城·沿岸拍墙), Island fortress (海岛城·环岸筑垣), Peninsula headland, Mountain pass (山城)
    /// Shows ocean/river/cliff contours, Era 1/2/3 wall rings (coastal seawalls highlighted in marine cyan + sea-gate piers),
    /// dry-only expansion parcels, curved avenues, and suburban wheat/paddy/vegetable/orchard farmsteads.
    /// </summary>
    public static class OrganicCityLayoutValidation
    {
        const int Panel = 420;

        sealed class CaseSpec
        {
            public string Name;
            public string Family;
            public int Seed;
            public TownTerrainArchetype ExpectedArchetype;
            public Func<Vector2, UrbanTerrainKind> Probe;
        }

        static readonly CaseSpec[] Cases =
        {
            // Row 1 (top)
            new CaseSpec { Name = "plains_grid", Family = "Huaxia", Seed = 1000, ExpectedArchetype = TownTerrainArchetype.Plains, Probe = null },
            new CaseSpec { Name = "plains_burg", Family = "Germanic", Seed = 1037, ExpectedArchetype = TownTerrainArchetype.Plains, Probe = null },
            new CaseSpec { Name = "plains_round", Family = "Arab", Seed = 1074, ExpectedArchetype = TownTerrainArchetype.Plains, Probe = null },
            new CaseSpec
            {
                Name = "riverfront", Family = "Huaxia", Seed = 2111, ExpectedArchetype = TownTerrainArchetype.Riverfront,
                Probe = p =>
                {
                    // Winding river curving past the East & South-East flank
                    float rx = 24.5f + 5.2f * Mathf.Sin(p.y * 0.075f) + 0.14f * p.y;
                    return Mathf.Abs(p.x - rx) < 5.5f ? UrbanTerrainKind.River : UrbanTerrainKind.DryFlat;
                }
            },
            // Row 2 (bottom)
            new CaseSpec
            {
                Name = "coastal_bay", Family = "Mediterranean", Seed = 3017, ExpectedArchetype = TownTerrainArchetype.Coastal,
                Probe = p =>
                {
                    // Curved sea bay cutting in from the South-East (沿岸拍墙 + asymmetric NW inland sprawl + inland farms)
                    float bayEdge = -17.5f + 0.42f * p.x + 3.6f * Mathf.Sin(p.x * 0.08f + 0.6f);
                    return p.y < bayEdge || p.x > 29.0f + 4.0f * Mathf.Sin(p.y * 0.09f) ? UrbanTerrainKind.SeaWater : UrbanTerrainKind.DryFlat;
                }
            },
            new CaseSpec
            {
                Name = "island_fortress", Family = "Mediterranean", Seed = 4099, ExpectedArchetype = TownTerrainArchetype.Island,
                Probe = p =>
                {
                    // Irregular rocky island surrounded on all 360° by ocean -> continuous perimeter seawall (环岸筑垣)!
                    float th = Mathf.Atan2(p.y, p.x);
                    float islandR = 27.5f + 4.4f * Mathf.Cos(2f * th - 0.5f) + 2.8f * Mathf.Sin(3f * th + 0.9f) + 1.4f * Mathf.Cos(5f * th);
                    return p.magnitude > islandR ? UrbanTerrainKind.SeaWater : UrbanTerrainKind.DryFlat;
                }
            },
            new CaseSpec
            {
                Name = "peninsula_port", Family = "Huaxia", Seed = 5123, ExpectedArchetype = TownTerrainArchetype.Coastal,
                Probe = p =>
                {
                    // Promontory jutting south into ocean on East, South & West; narrow dry isthmus to the North!
                    float th = Mathf.Atan2(p.y, p.x);
                    if (p.y > 16f && Mathf.Abs(p.x) < 28f + (p.y - 16f) * 0.9f) return UrbanTerrainKind.DryFlat;
                    float coast = 25.0f + 3.2f * Mathf.Cos(3f * th) + 2.0f * Mathf.Sin(2f * th);
                    return p.magnitude > coast ? UrbanTerrainKind.SeaWater : UrbanTerrainKind.DryFlat;
                }
            },
            new CaseSpec
            {
                Name = "mountain_pass", Family = "Germanic", Seed = 6203, ExpectedArchetype = TownTerrainArchetype.Mountain,
                Probe = p =>
                {
                    // Steep mountain ridge blocking the North & West; flat agricultural valley opens to the South-East!
                    float ridge = 19.0f - 0.35f * p.x + 3.4f * Mathf.Sin(p.x * 0.09f);
                    if (p.y > ridge || p.x < -24.5f + 3.0f * Mathf.Cos(p.y * 0.08f)) return UrbanTerrainKind.SteepSlope;
                    return UrbanTerrainKind.DryFlat;
                }
            }
        };

        [MenuItem("ORBIS/Validation/Organic City Layout Plans")]
        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/OrganicCityLayout");
            Directory.CreateDirectory(outDir);
            var lines = new List<string>();
            int failures = 0;

            const int cols = 4, rows = 2;
            var sheet = new Texture2D(Panel * cols, Panel * rows, TextureFormat.RGBA32, false);
            var px = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(214, 204, 176, 255);

            for (int c = 0; c < Cases.Length; c++)
            {
                var spec = Cases[c];
                var town = new TownSettlement("规划_" + spec.Name, Vector2.zero, true, false, spec.Seed)
                {
                    LayoutFamilyOverride = spec.Family,
                    TerrainProbeOverride = spec.Probe
                };
                town.RebuildOrganicLayoutPreview();

                var r1 = town.ExpansionRings[0].Layout;
                var r2 = town.ExpansionRings[1].Layout;
                var ring1 = town.ExpansionRings[0];
                var ring2 = town.ExpansionRings[1];

                bool ok = r1.IsOrganic && r2.IsOrganic
                    && town.TerrainArchetype == spec.ExpectedArchetype
                    && r2.EnclosedAreaSqM > r1.EnclosedAreaSqM * 1.12f
                    && r1.EnclosedAreaSqM > TownFortifications.ForRing(0).EnclosedAreaSqM * 1.15f;

                // Every dry parcel must sit strictly inside its ring belt AND on DryFlat terrain.
                foreach (var lot in town.ExpansionLots)
                {
                    if (!lot.Dry) continue;
                    var inner = lot.Ring == 1 ? TownFortifications.ForRing(0) : r1;
                    var outer = lot.Ring == 1 ? r1 : r2;
                    if (inner.OutlineContains(lot.Position, -.2f) || !outer.OutlineContains(lot.Position, .2f)) { ok = false; break; }
                    if (spec.Probe != null && spec.Probe(lot.Position) != UrbanTerrainKind.DryFlat) { ok = false; break; }
                }

                // Every suburban farmstead must sit strictly on DryFlat land (zero fields in sea/river/cliffs!).
                foreach (var farm in town.Farmsteads)
                {
                    if (spec.Probe != null && (spec.Probe(farm.Field) != UrbanTerrainKind.DryFlat || spec.Probe(farm.House) != UrbanTerrainKind.DryFlat))
                    {
                        ok = false;
                        break;
                    }
                }

                if (spec.ExpectedArchetype == TownTerrainArchetype.Plains && town.Farmsteads.Length < 14) ok = false;
                if (spec.ExpectedArchetype == TownTerrainArchetype.Coastal && (ring2.ShoreSectionMask == 0u || town.Farmsteads.Length < 8)) ok = false;
                if (spec.ExpectedArchetype == TownTerrainArchetype.Island && (CountBits(ring2.ShoreSectionMask) < 12 || ring2.DryFraction < 0.85f || town.Farmsteads.Length != 0)) ok = false;
                if (spec.ExpectedArchetype == TownTerrainArchetype.Riverfront && ring2.RiverSectionMask == 0u) ok = false;

                if (!ok) failures++;
                lines.Add($"{(ok ? "PASS" : "FAIL")} {spec.Name} ({spec.Family}): archetype={town.TerrainArchetype}({town.TerrainArchetypeLabel}) era2={r1.EnclosedAreaSqM:0}m2 era3={r2.EnclosedAreaSqM:0}m2 shore2={CountBits(ring1.ShoreSectionMask)} shore3={CountBits(ring2.ShoreSectionMask)} river3={CountBits(ring2.RiverSectionMask)} dry3={ring2.DryFraction:P0} farms={town.Farmsteads.Length}");

                int col = c % cols;
                int row = 1 - (c / cols); // top row first in image
                DrawPanel(px, sheet.width, col * Panel, row * Panel, town, spec.Probe);
            }

            sheet.SetPixels32(px);
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "organic_layout_plans.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            lines.Add("SHOT organic_layout_plans.png");
            lines.Add($"SUMMARY failures={failures}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            Debug.Log("[OrganicCityLayout] " + string.Join(" | ", lines));
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static int CountBits(uint m)
        {
            int c = 0;
            while (m != 0) { c += (int)(m & 1u); m >>= 1; }
            return c;
        }

        static void DrawPanel(Color32[] px, int stride, int ox, int oy, TownSettlement town, Func<Vector2, UrbanTerrainKind> probe)
        {
            const float worldHalf = 66f; // ±66m covers Era 3 walls + 2-tier suburban farmsteads
            float scale = (Panel - 20) / (2f * worldHalf);
            Vector2 Map(Vector2 p) => new Vector2(ox + Panel * .5f + p.x * scale, oy + Panel * .5f + p.y * scale);

            void Plot(int x, int y, Color32 c)
            {
                if (x < ox || y < oy || x >= ox + Panel || y >= oy + Panel) return;
                px[y * stride + x] = c;
            }

            // Paint terrain background (ocean blue, river teal, mountain rocky grey-brown, dry plains parchment)
            for (int y = 0; y < Panel; y++)
                for (int x = 0; x < Panel; x++)
                {
                    if (x <= 1 || y <= 1 || x >= Panel - 2 || y >= Panel - 2)
                    {
                        Plot(ox + x, oy + y, new Color32(72, 66, 56, 255));
                        continue;
                    }
                    var wp = new Vector2((x - Panel * .5f) / scale, (y - Panel * .5f) / scale);
                    var k = probe != null ? probe(wp) : UrbanTerrainKind.DryFlat;
                    Color32 bg = k switch
                    {
                        UrbanTerrainKind.SeaWater => new Color32(66, 126, 168, 255),
                        UrbanTerrainKind.River => new Color32(82, 152, 174, 255),
                        UrbanTerrainKind.SteepSlope => new Color32(148, 136, 122, 255),
                        _ => new Color32(214, 206, 176, 255)
                    };
                    Plot(ox + x, oy + y, bg);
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
            void RectBox(Vector2 c, float yawDeg, float halfW, float halfD, Color32 col)
            {
                float a = -yawDeg * Mathf.Deg2Rad;
                var t = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * halfW;
                var n = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * halfD;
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

            // Suburban farm ring lanes & spur lanes
            var farmRoad = new Color32(168, 150, 114, 255);
            if (town.FarmRingLanes != null)
                foreach (var lane in town.FarmRingLanes)
                    for (int i = 1; i < lane.Points.Length; i++) Line(lane.Points[i - 1], lane.Points[i], farmRoad, 1.0f);
            foreach (var farm in town.Farmsteads)
            {
                if (farm.SpurPoints != null)
                    for (int i = 1; i < farm.SpurPoints.Length; i++) Line(farm.SpurPoints[i - 1], farm.SpurPoints[i], farmRoad, 0.9f);
                Color32 cropCol = farm.Crop switch
                {
                    FarmCrop.RicePaddy => new Color32(114, 174, 134, 255),
                    FarmCrop.Vegetables => new Color32(112, 152, 74, 255),
                    FarmCrop.Orchard => new Color32(82, 132, 62, 255),
                    _ => new Color32(212, 182, 92, 255)
                };
                RectBox(farm.Field, farm.YawDeg, farm.FieldWidth * .48f, farm.FieldDepth * .48f, cropCol);
                RectBox(farm.House, farm.YawDeg, 1.35f, 1.15f, new Color32(142, 82, 54, 255));
            }

            // Urban streets & boulevards
            var road = new Color32(146, 128, 100, 255);
            foreach (var street in town.Streets) for (int i = 1; i < street.Points.Length; i++) Line(street.Points[i - 1], street.Points[i], road, 1.1f);
            foreach (var set in new[] { town.MiddleRingStreetsPreview, town.OuterRingStreetsPreview })
                if (set != null) foreach (var street in set) for (int i = 1; i < street.Points.Length; i++) Line(street.Points[i - 1], street.Points[i], road, 1.4f);

            // Expansion & core buildings
            foreach (var lot in town.ExpansionLots)
            {
                if (!lot.Dry) continue;
                byte shade = (byte)Mathf.Clamp(190 - (lot.Storeys - 1f) * 300f, 90, 200);
                var col = lot.Kind == TownBuildingKind.Market ? new Color32(186, 92, 60, 255)
                    : lot.Kind == TownBuildingKind.Watchtower ? new Color32(90, 90, 110, 255)
                    : new Color32(shade, (byte)(shade * .82f), (byte)(shade * .62f), 255);
                RectBox(lot.Position, lot.YawDeg, 1.55f, 1.55f, col);
            }
            foreach (var lot in town.Lots) RectBox(lot.Position, 0f, 1.8f, 1.8f, new Color32(120, 70, 50, 255));

            void DrawRing(TownFortifications layout, TownSettlement.ExpansionWallRing ringState, Color32 landCol, float w)
            {
                for (int i = 0; i < TownFortifications.SectionCount; i++)
                {
                    if (ringState != null && !ringState.SectionDry(i)) continue;
                    var s = layout.Sections[i];
                    bool sea = ringState != null && ringState.SectionShore(i);
                    bool riv = ringState != null && ringState.SectionRiver(i);
                    var half = s.Tangent * (s.Length * .5f);
                    Color32 col = s.Gate
                        ? (sea || riv ? new Color32(246, 196, 68, 255) : new Color32(204, 44, 34, 255))
                        : sea ? new Color32(28, 66, 98, 255)
                        : riv ? new Color32(46, 98, 108, 255)
                        : landCol;
                    Line(s.Center - half, s.Center + half, col, sea ? w + 0.6f : w);
                    // Draw harbor pier spur extending seaward from waterfront gates!
                    if (s.Gate && (sea || riv))
                        Line(s.Center, s.Center - s.Inward * 5.2f, new Color32(138, 92, 48, 255), 1.8f);
                }
            }
            DrawRing(TownFortifications.ForRing(0), null, new Color32(72, 60, 50, 255), 1.9f);
            DrawRing(town.ExpansionRings[0].Layout, town.ExpansionRings[0], new Color32(96, 86, 76, 255), 2.0f);
            DrawRing(town.ExpansionRings[1].Layout, town.ExpansionRings[1], new Color32(58, 64, 78, 255), 2.3f);
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
#endif
