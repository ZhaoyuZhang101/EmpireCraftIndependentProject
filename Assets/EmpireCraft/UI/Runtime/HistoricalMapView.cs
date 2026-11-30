using System;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Interactive 7-layer historical territory map renderer for 万国史馆 (Nation Wiki).
    // Renders cropped RLE TerritorySnapshots into a crisp point-filtered Texture2D with:
    //   1. CoreDirect (deep jade green)       4. TributaryExternal (45-deg hatched green)
    //   2. DynastyOther (meadow green)        5. Neighbor (multi-shade slate greys)
    //   3. VassalFief (warm sand gold)        6. Crimson 1px outer empire border
    //   7. Golden capital star (★) + optional gain/loss diff overlay + hover polity tooltip!
    public sealed class HistoricalMapView
    {
        public readonly VisualElement Root;
        public Action<int> OnPickPolity;
        public Action OnMapClick;
        public Action<string> OnHoverInfo;
        public bool HasHover => tooltipKey >= 0;

        readonly VisualElement canvas, starMarker, tooltipBox, zoomHint;
        readonly MapGestureRedraw gestureRedraw;
        readonly Label tooltipName, tooltipRole;
        readonly int texW, texH, worldW, worldH;
        readonly bool interactivePanZoom, tightFraming;
        readonly Texture2D texture;
        readonly Color32[] pixels;
        readonly byte[] hitKeys;
        readonly WorldData terrainWorld;
        readonly PoliticalMapTerrain terrain;
        readonly int[] westTiles;
        readonly float[] eastWeights;
        readonly MapRelationKind[] activeRelations = new MapRelationKind[256], compareRelations = new MapRelationKind[256];

        TerritorySnapshot activeSnap, compareSnap;
        byte[] decodedActive, decodedCompare;
        int drawnTerrainRevision;
        FlatTerrainFacts drawnFacts;
        FlatGeographicSurface drawnSurvey;
        bool traditional;

        // Viewport in snapshot-box coordinates [0..BoxW, 0..BoxH].
        float viewX, viewY, viewW, viewH;
        bool dragging, moved;
        int dragPointer = -1;
        Vector2 downPos, lastPos;
        Vector2? pointerOnPanel;
        TerritorySnapshot tooltipSnapshot;
        int tooltipKey = -1;
        bool tooltipTraditional;

        // Reference-faithful 7-layer geopolitical palette with crisp continent/sea separation
        static readonly Color32 ColOcean = new Color32(22, 34, 46, 255);
        static readonly Color32 ColOceanShallow = new Color32(27, 42, 56, 255);
        static readonly Color32 ColCoastline = new Color32(34, 52, 68, 255);
        static readonly Color32 ColUnclaimed = new Color32(54, 63, 73, 255);
        static readonly Color32 ColCoreDirect = new Color32(44, 126, 72, 255);
        static readonly Color32 ColDynastyOther = new Color32(82, 174, 98, 255);
        static readonly Color32 ColVassalFief = new Color32(222, 196, 126, 255);
        static readonly Color32 ColTribA = new Color32(78, 154, 114, 255);
        static readonly Color32 ColTribB = new Color32(44, 90, 68, 255);
        static readonly Color32[] ColNeighbors =
        {
            new Color32(68, 79, 91, 255),
            new Color32(80, 93, 107, 255),
            new Color32(92, 106, 121, 255),
            new Color32(74, 86, 99, 255)
        };
        static readonly Color32 ColEmpireBorder = new Color32(224, 68, 60, 255);
        static readonly Color32 ColInternalBorder = new Color32(20, 26, 32, 255);
        static readonly Color32 ColDiffGain = new Color32(66, 218, 164, 255);
        static readonly Color32 ColDiffLossA = new Color32(176, 70, 70, 255);
        static readonly Color32 ColDiffLossB = new Color32(68, 36, 40, 255);

        public HistoricalMapView(int worldWidth, int worldHeight, int displayWidth, int displayHeight, int texelScale, bool interactivePanZoom, bool tightFraming = false)
            : this(worldWidth, worldHeight, displayWidth, displayHeight, texelScale, interactivePanZoom, tightFraming, null) { }

        public HistoricalMapView(int worldWidth, int worldHeight, int displayWidth, int displayHeight, int texelScale, bool interactivePanZoom, bool tightFraming, WorldData terrainWorld)
        {
            worldW = Math.Max(1, worldWidth);
            worldH = Math.Max(1, worldHeight);
            this.interactivePanZoom = interactivePanZoom;
            this.tightFraming = tightFraming;
            int scale = Math.Max(1, texelScale);
            texW = Math.Max(32, displayWidth / scale);
            texH = Math.Max(20, displayHeight / scale);

            texture = new Texture2D(texW, texH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "HistoricalTerritoryMap"
            };
            pixels = new Color32[texW * texH];
            hitKeys = new byte[texW * texH];
            westTiles = new int[texW];
            eastWeights = new float[texW];
            if (terrainWorld != null && terrainWorld.Width == worldW && terrainWorld.Height == worldH)
            {
                this.terrainWorld = terrainWorld;
                terrain = new PoliticalMapTerrain(terrainWorld);
            }

            Root = new VisualElement();
            Root.AddToClassList("ec-wmap");
            if (tightFraming) Root.AddToClassList("ec-wmap-compact");
            Root.style.width = displayWidth;
            Root.style.height = displayHeight;
            gestureRedraw = new MapGestureRedraw(Root, Redraw);

            canvas = new VisualElement { pickingMode = PickingMode.Ignore };
            canvas.AddToClassList("ec-wmap-canvas");
            canvas.style.backgroundImage = new StyleBackground(texture);
            Root.Add(canvas);

            starMarker = new VisualElement { pickingMode = PickingMode.Ignore };
            starMarker.AddToClassList("ec-wmap-star");
            starMarker.Add(Hud.Text("★", "ec-wmap-star-t"));
            Root.Add(starMarker);

            if (tightFraming)
            {
                zoomHint = new VisualElement { pickingMode = PickingMode.Ignore };
                zoomHint.AddToClassList("ec-wmap-zoomhint");
                zoomHint.Add(Hud.Text("点图看大图", "ec-wmap-zoomhint-t"));
                Root.Add(zoomHint);
            }

            tooltipBox = new VisualElement { pickingMode = PickingMode.Ignore };
            tooltipBox.AddToClassList("ec-wmap-tip");
            tooltipBox.AddToClassList("ec-hidden");
            tooltipName = Hud.Text("", "ec-wmap-tip-name");
            tooltipRole = Hud.Text("", "ec-wmap-tip-role");
            tooltipBox.Add(tooltipName);
            tooltipBox.Add(tooltipRole);
            Root.Add(tooltipBox);
            tooltipBox.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (tooltipKey >= 0 && pointerOnPanel.HasValue && e.newRect.size != e.oldRect.size)
                    PositionTooltip(Root.WorldToLocal(pointerOnPanel.Value));
            });

            Root.RegisterCallback<PointerDownEvent>(OnPointerDown);
            Root.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            Root.RegisterCallback<PointerUpEvent>(OnPointerUp);
            Root.RegisterCallback<PointerLeaveEvent>(_ => { pointerOnPanel = null; HideTooltip(); });
            Root.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (e.pointerId == dragPointer) { dragging = false; dragPointer = -1; RefreshTooltip(); }
            });
            if (interactivePanZoom) Root.RegisterCallback<WheelEvent>(OnWheel);
        }

        public void SetSnapshot(TerritorySnapshot snapshot, TerritorySnapshot compareAgainst, bool traditional, bool preserveView = false)
        {
            var last = activeSnap;
            bool sameLayers = last != null && last == snapshot && compareSnap == compareAgainst;
            BindSnapshot(snapshot, ref activeSnap, ref decodedActive, activeRelations);
            BindSnapshot(compareAgainst, ref compareSnap, ref decodedCompare, compareRelations);
            this.traditional = traditional;
            if (zoomHint != null)
            {
                var lbl = zoomHint.Q<Label>();
                if (lbl != null) lbl.text = ChineseScript.Format("点图看大图", traditional);
            }
            if (sameLayers && (preserveView || !interactivePanZoom) && drawnTerrainRevision == (terrainWorld?.EffectiveTerrainRevision ?? 0) &&
                drawnFacts == terrainWorld?.Facts && drawnSurvey == terrainWorld?.GeographicSurface)
            {
                RefreshTooltip();
                return;
            }
            if (preserveView && last != null && last.HasTerritory && snapshot != null && snapshot.HasTerritory)
            {
                // Keep the same geographic window when a milestone's archive crop moves across the date line.
                viewX += last.BoxX - snapshot.BoxX;
                viewX -= worldW * Mathf.FloorToInt((viewX + (viewW - snapshot.BoxW) * 0.5f) / worldW + 0.5f);
                viewY += last.BoxY - snapshot.BoxY;
            }
            else ResetView();
            Redraw();
        }

        static void BindSnapshot(TerritorySnapshot next, ref TerritorySnapshot current, ref byte[] grid, MapRelationKind[] relations)
        {
            if (next == current) return;
            current = next;
            grid = next?.DecodeGrid();
            Array.Clear(relations, 0, relations.Length);
            if (next?.Palette == null) return;
            for (int i = 0; i < next.Palette.Count && i < relations.Length; i++)
                relations[i] = next.Palette[i].Relation;
        }

        public void ZoomBy(float factor) => ZoomBy(factor, false);

        void ZoomBy(float factor, bool fromWheel)
        {
            if (activeSnap == null || !activeSnap.HasTerritory) return;
            float maxW = Math.Max(activeSnap.BoxW * 1.4f, 16f);
            float minW = Mathf.Clamp(activeSnap.BoxW * 0.125f, 6f, 12f);
            float newW = Mathf.Clamp(viewW * factor, minW, maxW);
            float aspect = (float)texW / texH;
            float newH = newW / aspect;
            if (newW == viewW && newH == viewH) return;
            viewX += (viewW - newW) * 0.5f;
            viewY += (viewH - newH) * 0.5f;
            viewW = newW; viewH = newH;
            ClampView();
            if (fromWheel) gestureRedraw.Request();
            else Redraw();
        }

        public void ResetView()
        {
            if (activeSnap == null || !activeSnap.HasTerritory)
            {
                viewX = 0; viewY = 0; viewW = 1; viewH = 1;
                return;
            }
            float aspect = (float)texW / texH;
            int bw = activeSnap.BoxW, bh = activeSnap.BoxH;
            var pal = activeSnap.Palette;

            // Compute tight bounds of actual subject/vassal/tributary territory so the empire
            // fills the Infobox thumbnail boldly (~55–70%) instead of shrinking into a tiny speck!
            int minX = bw, maxX = -1, minY = bh, maxY = -1;
            if (decodedActive != null && pal != null)
            {
                for (int dy = 0; dy < bh; dy++)
                {
                    int row = dy * bw;
                    for (int dx = 0; dx < bw; dx++)
                    {
                        byte k = decodedActive[row + dx];
                        if (k < 2 || k >= pal.Count) continue;
                        var rel = pal[k].Relation;
                        if (rel == MapRelationKind.CoreDirect || rel == MapRelationKind.DynastyOther ||
                            rel == MapRelationKind.VassalFief || rel == MapRelationKind.TributaryExternal)
                        {
                            if (dx < minX) minX = dx;
                            if (dx > maxX) maxX = dx;
                            if (dy < minY) minY = dy;
                            if (dy > maxY) maxY = dy;
                        }
                    }
                }
            }

            if (maxX >= minX && maxY >= minY)
            {
                float spanX = maxX - minX + 1f;
                float spanY = maxY - minY + 1f;
                float margin = tightFraming ? 0.16f : 0.26f;
                float padX = Mathf.Max(tightFraming ? 1.2f : 2f, spanX * margin);
                float padY = Mathf.Max(tightFraming ? 1f : 1.6f, spanY * margin);
                float wantW = spanX + padX * 2f;
                float wantH = spanY + padY * 2f;

                if (wantW / wantH < aspect) wantW = wantH * aspect;
                else wantH = wantW / aspect;

                // Keep compact thumbnail zoomed nicely even for small 1-province realms.
                float minViewW = tightFraming ? 7f : 10f;
                if (wantW < minViewW) { wantW = minViewW; wantH = wantW / aspect; }
                wantW = Mathf.Min(wantW, Math.Max(bw, bh * aspect));
                wantH = wantW / aspect;

                float cx = (minX + maxX + 1f) * 0.5f;
                float cy = (minY + maxY + 1f) * 0.5f;
                viewW = wantW;
                viewH = wantH;
                viewX = cx - viewW * 0.5f;
                viewY = cy - viewH * 0.5f;
                ClampView();
                return;
            }

            if (bw / (float)bh < aspect) { viewH = bh; viewW = bh * aspect; }
            else { viewW = bw; viewH = bw / aspect; }
            viewX = (bw - viewW) * 0.5f;
            viewY = (bh - viewH) * 0.5f;
        }

        public void Redraw()
        {
            drawnTerrainRevision = terrainWorld?.EffectiveTerrainRevision ?? 0;
            drawnFacts = terrainWorld?.Facts;
            drawnSurvey = terrainWorld?.GeographicSurface;
            if (activeSnap == null || decodedActive == null || !activeSnap.HasTerritory)
            {
                for (int i = 0; i < pixels.Length; i++) { pixels[i] = ColOcean; hitKeys[i] = 0; }
                starMarker.AddToClassList("ec-hidden");
                HideTooltip();
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                return;
            }

            bool doDiff = compareSnap != null && decodedCompare != null && compareSnap != activeSnap;
            float originX = activeSnap.BoxX + viewX, originY = activeSnap.BoxY + viewY;
            originX -= worldW * Mathf.FloorToInt(originX / worldW);
            terrain?.Prepare(originX, originY, viewW, viewH, texW, texH);
            for (int px = 0; px < texW; px++)
            {
                float x = originX + (px + 0.5f) / texW * viewW - 0.5f;
                int west = Mathf.FloorToInt(x);
                westTiles[px] = west;
                eastWeights[px] = SmoothWeight(x - west);
            }

            var workers = FlatWorkerPolicy.Options(default);
            Parallel.For(0, texH, workers, py =>
            {
                float y = originY + (py + 0.5f) / texH * viewH - 0.5f;
                int south = Mathf.FloorToInt(y), lastWest = int.MinValue, modernLand = 0;
                float northWeight = SmoothWeight(y - south);
                SnapshotQuad now = default, then = default;
                for (int px = 0; px < texW; px++)
                {
                    int west = westTiles[px];
                    if (west != lastWest)
                    {
                        lastWest = west;
                        int x0 = FMath.Wrap(west, worldW), x1 = (x0 + 1) % worldW;
                        modernLand = LandMask(x0, x1, south);
                        now = ReadQuad(activeSnap, decodedActive, activeRelations, x0, x1, south, modernLand);
                        if (doDiff) then = ReadQuad(compareSnap, decodedCompare, compareRelations, x0, x1, south, modernLand);
                    }
                    float east = eastWeights[px];
                    var weights = new Vector4((1f - east) * (1f - northWeight), east * (1f - northWeight),
                                              (1f - east) * northWeight, east * northWeight);
                    int pixel = py * texW + px;
                    bool ground = terrain != null && terrain.IsLand(pixel);
                    int nearest = (northWeight >= 0.5f ? 4 : 1) * (east >= 0.5f ? 2 : 1);
                    byte key = now.Sample(weights, nearest, terrain != null, ground, modernLand);
                    hitKeys[pixel] = key;
                    var rel = activeRelations[key];
                    Color32 col = Shade(rel, key, px, py);
                    if (terrain != null && ground && key != 0)
                    {
                        int tone = Mathf.RoundToInt(terrain.Relief(pixel) * 11f);
                        col = new Color32((byte)(col.r + tone), (byte)(col.g + tone), (byte)(col.b + tone), 255);
                    }
                    else if (terrain != null && !ground && key == 0)
                    {
                        int shelf = Mathf.RoundToInt(terrain.Shallowness(pixel) * 6f);
                        col = new Color32((byte)(col.r + 2 * shelf / 3), (byte)(col.g + shelf), (byte)(col.b + 3 * shelf / 2), 255);
                    }
                    if (doDiff)
                    {
                        byte oldKey = then.Sample(weights, nearest, terrain != null, ground, modernLand);
                        bool nowMine = IsDirect(rel), wasMine = IsDirect(compareRelations[oldKey]);
                        if (nowMine && !wasMine) col = ColDiffGain;
                        else if (!nowMine && wasMine) col = ((px + py) & 2) == 0 ? ColDiffLossA : ColDiffLossB;
                    }
                    pixels[pixel] = col;
                }
            });

            // Finish all ownership rows before reading neighbouring rows for the shoreline and borders.
            Parallel.For(0, texH, workers, py =>
            {
                int rowOut = py * texW;
                for (int px = 0; px < texW; px++)
                {
                    int pixel = rowOut + px;
                    byte key = hitKeys[pixel];
                    MapRelationKind rel = activeRelations[key];

                    // Borders:
                    //   - Unbroken 8-connected 1px OUTER crimson empire rim so narrow peninsulas/islands
                    //     retain 100% vivid green/gold interior fill even in compact Infobox thumbnails!
                    //   - Crisp 1px hairline internal border (right/bottom edge only) between states/vassals.
                    //   - Clean 1px coastline + subtle 2px shallow-water shelf around continents.
                    bool inEmpire = IsInsideEmpireBorder(rel);
                    bool edgeEmpireOuter = false, edgeInternal = false, edgeCoast = false, edgeShelf = false;
                    CheckNeighbor(px - 1, py, key, rel, inEmpire, false, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    CheckNeighbor(px + 1, py, key, rel, inEmpire, true, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    CheckNeighbor(px, py - 1, key, rel, inEmpire, false, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    CheckNeighbor(px, py + 1, key, rel, inEmpire, true, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    if (!inEmpire && !edgeEmpireOuter)
                    {
                        if (IsEmpireAt(px - 1, py - 1) || IsEmpireAt(px + 1, py - 1) ||
                            IsEmpireAt(px - 1, py + 1) || IsEmpireAt(px + 1, py + 1))
                            edgeEmpireOuter = true;
                    }
                    if (rel == MapRelationKind.Ocean && !edgeEmpireOuter && !edgeCoast)
                    {
                        if (IsLandAt(px - 2, py) || IsLandAt(px + 2, py) ||
                            IsLandAt(px, py - 2) || IsLandAt(px, py + 2) ||
                            IsLandAt(px - 1, py - 1) || IsLandAt(px + 1, py - 1) ||
                            IsLandAt(px - 1, py + 1) || IsLandAt(px + 1, py + 1))
                            edgeShelf = true;
                    }

                    if (edgeEmpireOuter) pixels[pixel] = ColEmpireBorder;
                    else if (edgeInternal) pixels[pixel] = ColInternalBorder;
                    else if (edgeCoast && rel == MapRelationKind.Ocean) pixels[pixel] = ColCoastline;
                    else if (edgeShelf) pixels[pixel] = ColOceanShallow;
                }
            });

            texture.SetPixelData(pixels, 0);
            texture.Apply(false, false);

            // Position golden capital star marker (note UI y=0 is top, tile y=0 is bottom!).
            if (activeSnap.CapitalTile >= 0)
            {
                int cx = activeSnap.CapitalTile % worldW;
                int cy = activeSnap.CapitalTile / worldW;
                float dx = cx - activeSnap.BoxX;
                dx -= worldW * Mathf.FloorToInt((dx + 0.5f - viewX - viewW * 0.5f) / worldW + 0.5f);
                int dy = cy - activeSnap.BoxY;
                float u = (dx + 0.5f - viewX) / Mathf.Max(0.01f, viewW);
                float v = (dy + 0.5f - viewY) / Mathf.Max(0.01f, viewH);
                if (u >= 0.02f && u <= 0.98f && v >= 0.02f && v <= 0.98f)
                {
                    starMarker.RemoveFromClassList("ec-hidden");
                    starMarker.style.left = Length.Percent(u * 100f);
                    starMarker.style.top = Length.Percent((1f - v) * 100f);
                }
                else starMarker.AddToClassList("ec-hidden");
            }
            else starMarker.AddToClassList("ec-hidden");
            RefreshTooltip();
        }

        static float SmoothWeight(float t) => t * t * (3f - 2f * t);

        int LandMask(int west, int east, int south)
        {
            if (terrainWorld == null) return 0;
            return (ModernLand(west, south) ? 1 : 0) | (ModernLand(east, south) ? 2 : 0) |
                   (ModernLand(west, south + 1) ? 4 : 0) | (ModernLand(east, south + 1) ? 8 : 0);
        }

        bool ModernLand(int x, int y)
        {
            if (y < 0 || y >= worldH) return false;
            var water = terrainWorld.Water[y * worldW + x];
            return water == WaterKind.Land || water == WaterKind.River;
        }

        SnapshotQuad ReadQuad(TerritorySnapshot snap, byte[] grid, MapRelationKind[] relations, int west, int east, int south, int modernLand)
        {
            var sw = ReadCell(snap, grid, west, south, (modernLand & 1) != 0);
            var se = ReadCell(snap, grid, east, south, (modernLand & 2) != 0);
            var nw = ReadCell(snap, grid, west, south + 1, (modernLand & 4) != 0);
            var ne = ReadCell(snap, grid, east, south + 1, (modernLand & 8) != 0);
            return new SnapshotQuad(sw, se, nw, ne, relations);
        }

        (byte key, bool recorded) ReadCell(TerritorySnapshot snap, byte[] grid, int x, int y, bool modernLand)
        {
            int dx = x - snap.BoxX, dy = y - snap.BoxY;
            if (dx < 0) dx += worldW;
            if (dx < snap.BoxW && dy >= 0 && dy < snap.BoxH)
                return (grid[dy * snap.BoxW + dx], true);

            if (terrainWorld != null || y < 0 || y >= worldH || snap.BoxW <= 0 || snap.BoxH <= 0)
                return (modernLand ? (byte)1 : (byte)0, false);

            // Standalone archives without a terrain source can extend the closest recorded coast class only.
            if (dx >= snap.BoxW) dx = dx - snap.BoxW + 1 < worldW - dx ? snap.BoxW - 1 : 0;
            dy = Mathf.Clamp(dy, 0, snap.BoxH - 1);
            return (grid[dy * snap.BoxW + dx] != 0 ? (byte)1 : (byte)0, false);
        }

        // Four adjacent recorded tile centers bound the interpolation. Corners use SW, SE, NW, NE bits.
        readonly struct SnapshotQuad
        {
            readonly byte sw, se, nw, ne;
            readonly int recorded, land, direct, swVotes, seVotes, nwVotes, neVotes;

            public SnapshotQuad((byte key, bool recorded) a, (byte key, bool recorded) b,
                (byte key, bool recorded) c, (byte key, bool recorded) d, MapRelationKind[] relations)
            {
                sw = a.key; se = b.key; nw = c.key; ne = d.key;
                recorded = Mask(a.recorded, b.recorded, c.recorded, d.recorded);
                land = Mask(sw != 0, se != 0, nw != 0, ne != 0);
                direct = Mask(IsDirect(relations[sw]), IsDirect(relations[se]), IsDirect(relations[nw]), IsDirect(relations[ne]));
                swVotes = Mask(true, sw == se, sw == nw, sw == ne);
                seVotes = se == sw ? 0 : Mask(false, true, se == nw, se == ne);
                nwVotes = nw == sw || nw == se ? 0 : Mask(false, false, true, nw == ne);
                neVotes = ne == sw || ne == se || ne == nw ? 0 : 8;
            }

            static int Mask(bool a, bool b, bool c, bool d) =>
                (a ? 1 : 0) | (b ? 2 : 0) | (c ? 4 : 0) | (d ? 8 : 0);

            static float Coverage(int mask, Vector4 w) => mask == 15 ? 1f :
                ((mask & 1) == 0 ? 0f : w.x) + ((mask & 2) == 0 ? 0f : w.y) +
                ((mask & 4) == 0 ? 0f : w.z) + ((mask & 8) == 0 ? 0f : w.w);

            public byte Sample(Vector4 weights, int nearest, bool hasTerrain, bool physicalLand, int modernLand)
            {
                if (hasTerrain)
                {
                    // Where recorded terrain was edited later, add/remove only the old cells' weighted footprint.
                    if (land != modernLand)
                    {
                        float change = Coverage(land & ~modernLand, weights) - Coverage(modernLand & ~land, weights);
                        physicalLand = (physicalLand ? 0.5f : -0.5f) + change > 0f;
                    }
                    if (!physicalLand) return 0;
                }
                else if (Coverage(land, weights) < 0.5f) return 0;

                // A resolved island in a tile archived as water has no recorded political owner.
                if ((recorded & land & nearest) == 0) return 1;
                if (swVotes == 15) return sw;

                // The two direct colors share one political footprint even when a province changes role.
                int eligible = land;
                if (direct != 0 && direct != land)
                    eligible = 2f * Coverage(direct, weights) >= Coverage(land, weights) ? direct : land & ~direct;
                byte owner = 1;
                float best = 0f;
                Choose(sw, swVotes & eligible, weights, ref owner, ref best);
                Choose(se, seVotes & eligible, weights, ref owner, ref best);
                Choose(nw, nwVotes & eligible, weights, ref owner, ref best);
                Choose(ne, neVotes & eligible, weights, ref owner, ref best);
                return owner;
            }

            static void Choose(byte key, int mask, Vector4 weights, ref byte owner, ref float best)
            {
                if (mask == 0) return;
                float votes = Coverage(mask, weights);
                if (votes > best) { best = votes; owner = key; }
            }
        }

        static bool IsDirect(MapRelationKind rel) => rel == MapRelationKind.CoreDirect || rel == MapRelationKind.DynastyOther;

        static bool IsInsideEmpireBorder(MapRelationKind rel) =>
            IsDirect(rel) || rel == MapRelationKind.VassalFief;

        bool IsEmpireAt(int nx, int ny)
        {
            if (nx < 0 || nx >= texW || ny < 0 || ny >= texH) return false;
            byte nk = hitKeys[ny * texW + nx];
            return IsInsideEmpireBorder(activeRelations[nk]);
        }

        bool IsLandAt(int nx, int ny)
        {
            if (nx < 0 || nx >= texW || ny < 0 || ny >= texH) return false;
            byte nk = hitKeys[ny * texW + nx];
            return activeRelations[nk] != MapRelationKind.Ocean;
        }

        void CheckNeighbor(int nx, int ny, byte key, MapRelationKind rel, bool inEmpire, bool allowInternalHairline,
            ref bool edgeEmpireOuter, ref bool edgeInternal, ref bool edgeCoast)
        {
            if (nx < 0 || nx >= texW || ny < 0 || ny >= texH) return;
            byte nk = hitKeys[ny * texW + nx];
            if (nk == key) return;
            MapRelationKind nrel = activeRelations[nk];
            if (!inEmpire && IsInsideEmpireBorder(nrel)) edgeEmpireOuter = true;
            else if (allowInternalHairline && rel != MapRelationKind.Ocean && nrel != MapRelationKind.Ocean &&
                     !(rel == MapRelationKind.CoreDirect && nrel == MapRelationKind.DynastyOther) &&
                     !(rel == MapRelationKind.DynastyOther && nrel == MapRelationKind.CoreDirect))
                edgeInternal = true;
            else if (rel == MapRelationKind.Ocean && nrel != MapRelationKind.Ocean)
                edgeCoast = true;
        }

        static Color32 Shade(MapRelationKind rel, byte key, int px, int py)
        {
            switch (rel)
            {
                case MapRelationKind.CoreDirect: return ColCoreDirect;
                case MapRelationKind.DynastyOther: return ColDynastyOther;
                case MapRelationKind.VassalFief: return ColVassalFief;
                case MapRelationKind.TributaryExternal: return (((px + py) >> 1) & 1) == 0 ? ColTribA : ColTribB;
                case MapRelationKind.Neighbor: return ColNeighbors[key % ColNeighbors.Length];
                case MapRelationKind.Unclaimed: return ColUnclaimed;
                default: return ColOcean;
            }
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            gestureRedraw.Flush();
            if (e.clickCount >= 2 && interactivePanZoom) { ResetView(); Redraw(); e.StopPropagation(); return; }
            dragging = true; moved = false; dragPointer = e.pointerId;
            HideTooltip();
            downPos = lastPos = e.localPosition;
            Root.CapturePointer(dragPointer);
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (dragging && e.pointerId == dragPointer && interactivePanZoom)
            {
                Vector2 cur = e.localPosition;
                if (!moved && (cur - downPos).sqrMagnitude > 25f) moved = true;
                if (moved)
                {
                    Vector2 delta = cur - lastPos;
                    var r = Root.contentRect;
                    if (r.width > 1 && r.height > 1)
                    {
                        float prevX = viewX, prevY = viewY;
                        viewX -= delta.x / r.width * viewW;
                        viewY += delta.y / r.height * viewH; // inverted Y
                        ClampView();
                        if (prevX != viewX || prevY != viewY) gestureRedraw.Request();
                    }
                }
                lastPos = cur;
                e.StopPropagation();
                return;
            }
            pointerOnPanel = e.position;
            RefreshTooltip();
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (!dragging || e.pointerId != dragPointer) return;
            if (pointerOnPanel.HasValue) pointerOnPanel = e.position;
            dragging = false;
            gestureRedraw.Flush();
            Root.ReleasePointer(dragPointer);
            dragPointer = -1;
            RefreshTooltip();
            if (!moved)
            {
                if (TryHitPolity(e.localPosition, out _, out var entry) && entry.PolityId >= 0 && OnPickPolity != null)
                    OnPickPolity(entry.PolityId);
                else
                    OnMapClick?.Invoke();
            }
            e.StopPropagation();
        }

        void OnWheel(WheelEvent e)
        {
            if (activeSnap == null || !activeSnap.HasTerritory) return;
            if (pointerOnPanel.HasValue) pointerOnPanel = e.mousePosition;
            ZoomBy(e.delta.y > 0 ? 1.18f : 0.85f, true);
            e.StopPropagation();
        }

        void ClampView()
        {
            if (activeSnap == null) return;
            float bw = activeSnap.BoxW, bh = activeSnap.BoxH;
            float minX = -bw * 0.35f, maxX = bw * 1.35f - viewW;
            viewX = minX > maxX ? (bw - viewW) * 0.5f : Mathf.Clamp(viewX, minX, maxX);
            float minY = -bh * 0.35f, maxY = bh * 1.35f - viewH;
            viewY = minY > maxY ? (bh - viewH) * 0.5f : Mathf.Clamp(viewY, minY, maxY);
        }

        bool TryHitPolity(Vector2 localPos, out int key, out SnapshotPolityEntry entry)
        {
            key = -1;
            entry = default;
            if (activeSnap == null || activeSnap.Palette == null) return false;
            var r = Root.contentRect;
            if (r.width <= 1 || r.height <= 1 || !r.Contains(localPos)) return false;
            int px = Mathf.Clamp(Mathf.FloorToInt((localPos.x - r.xMin) / r.width * texW), 0, texW - 1);
            int py = texH - 1 - Mathf.Clamp(Mathf.FloorToInt((localPos.y - r.yMin) / r.height * texH), 0, texH - 1);
            key = hitKeys[py * texW + px];
            if (key < 2 || key >= activeSnap.Palette.Count) return false;
            entry = activeSnap.Palette[key];
            return !string.IsNullOrEmpty(entry.NameAtTime);
        }

        void RefreshTooltip()
        {
            if (!pointerOnPanel.HasValue || dragging || Root.panel == null) return;
            Vector2 localPos = Root.WorldToLocal(pointerOnPanel.Value);
            if (!TryHitPolity(localPos, out int key, out var entry)) { HideTooltip(); return; }
            if (key != tooltipKey || tooltipSnapshot != activeSnap || tooltipTraditional != traditional)
            {
                tooltipKey = key;
                tooltipSnapshot = activeSnap;
                tooltipTraditional = traditional;
                tooltipName.text = ChineseScript.Format(entry.NameAtTime, traditional);
                tooltipRole.text = ChineseScript.Format(entry.SubRoleLabel + (entry.CityCount > 0 ? $" · {entry.CityCount} 省" : ""), traditional);
                tooltipBox.RemoveFromClassList("ec-hidden");
                if (OnHoverInfo != null)
                {
                    string hint = entry.PolityId >= 0 ? ChineseScript.Format(" · 点击查阅词条", traditional) : "";
                    OnHoverInfo($"{tooltipName.text}（{tooltipRole.text}）{hint}");
                }
            }
            PositionTooltip(localPos);
        }

        void PositionTooltip(Vector2 localPos)
        {
            var r = Root.contentRect;
            var size = tooltipBox.layout.size;
            if (!(size.x > 0f && size.y > 0f)) return;
            Vector2 cursor = localPos - r.min;
            float x = cursor.x + 10f;
            if (x + size.x > r.width - 2f) x = cursor.x - size.x - 10f;
            float y = cursor.y - size.y - 4f;
            if (y < 2f) y = cursor.y + 8f;
            tooltipBox.style.left = Mathf.Clamp(x, 2f, Mathf.Max(2f, r.width - size.x - 2f));
            tooltipBox.style.top = Mathf.Clamp(y, 2f, Mathf.Max(2f, r.height - size.y - 2f));
        }

        void HideTooltip()
        {
            if (tooltipKey < 0) return;
            tooltipKey = -1;
            tooltipSnapshot = null;
            tooltipBox.AddToClassList("ec-hidden");
            OnHoverInfo?.Invoke(null);
        }

        public void Dispose()
        {
            gestureRedraw.Cancel();
            if (texture) UnityEngine.Object.Destroy(texture);
        }
    }
}
