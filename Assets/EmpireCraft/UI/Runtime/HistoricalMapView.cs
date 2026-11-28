using System;
using System.Collections.Generic;
using EmpireCraft.Core;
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

        readonly VisualElement canvas, starMarker, tooltipBox, zoomHint;
        readonly Label tooltipName, tooltipRole;
        readonly int texW, texH, worldW, worldH;
        readonly bool interactivePanZoom, tightFraming;
        readonly Texture2D texture;
        readonly Color32[] pixels;
        readonly byte[] hitKeys;

        TerritorySnapshot activeSnap, compareSnap;
        byte[] decodedActive, decodedCompare;
        bool traditional;

        // Viewport in snapshot-box coordinates [0..BoxW, 0..BoxH].
        float viewX, viewY, viewW, viewH;
        bool dragging, moved;
        int dragPointer = -1;
        Vector2 downPos, lastPos;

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

            Root = new VisualElement();
            Root.AddToClassList("ec-wmap");
            if (tightFraming) Root.AddToClassList("ec-wmap-compact");
            Root.style.width = displayWidth;
            Root.style.height = displayHeight;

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

            Root.RegisterCallback<PointerDownEvent>(OnPointerDown);
            Root.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            Root.RegisterCallback<PointerUpEvent>(OnPointerUp);
            Root.RegisterCallback<PointerLeaveEvent>(_ => { HideTooltip(); });
            if (interactivePanZoom) Root.RegisterCallback<WheelEvent>(OnWheel);
        }

        public void SetSnapshot(TerritorySnapshot snapshot, TerritorySnapshot compareAgainst, bool traditional, bool preserveView = false)
        {
            bool sameBox = preserveView && activeSnap != null && snapshot != null &&
                activeSnap.BoxX == snapshot.BoxX && activeSnap.BoxY == snapshot.BoxY &&
                activeSnap.BoxW == snapshot.BoxW && activeSnap.BoxH == snapshot.BoxH;
            activeSnap = snapshot;
            compareSnap = compareAgainst;
            this.traditional = traditional;
            decodedActive = snapshot != null ? snapshot.DecodeGrid() : null;
            decodedCompare = compareAgainst != null ? compareAgainst.DecodeGrid() : null;
            if (zoomHint != null)
            {
                var lbl = zoomHint.Q<Label>();
                if (lbl != null) lbl.text = ChineseScript.Format("点图看大图", traditional);
            }
            if (!sameBox) ResetView();
            Redraw();
        }

        public void ZoomBy(float factor)
        {
            if (activeSnap == null || !activeSnap.HasTerritory) return;
            float maxW = Math.Max(activeSnap.BoxW * 1.4f, 16f);
            float minW = Math.Max(12f, activeSnap.BoxW * 0.25f);
            float newW = Mathf.Clamp(viewW * factor, minW, maxW);
            float aspect = (float)texW / texH;
            float newH = newW / aspect;
            viewX += (viewW - newW) * 0.5f;
            viewY += (viewH - newH) * 0.5f;
            viewW = newW; viewH = newH;
            ClampView();
            Redraw();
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
                float margin = tightFraming ? 0.16f : 0.30f;
                float padX = Mathf.Max(tightFraming ? 1.6f : 4.0f, spanX * margin);
                float padY = Mathf.Max(tightFraming ? 1.3f : 2.8f, spanY * margin);
                float wantW = spanX + padX * 2f;
                float wantH = spanY + padY * 2f;

                if (wantW / wantH < aspect) wantW = wantH * aspect;
                else wantH = wantW / aspect;

                // Keep compact thumbnail zoomed nicely even for small 1-province realms.
                float minViewW = tightFraming ? 9f : 15f;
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
            if (activeSnap == null || decodedActive == null || !activeSnap.HasTerritory)
            {
                for (int i = 0; i < pixels.Length; i++) { pixels[i] = ColOcean; hitKeys[i] = 0; }
                starMarker.AddToClassList("ec-hidden");
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                return;
            }

            int bw = activeSnap.BoxW, bh = activeSnap.BoxH;
            var pal = activeSnap.Palette;

            // Pass 1: sample palette keys across viewport with crisp 45-deg sub-tile corner chamfering
            // when zoomed in (>=2.5 px/tile), turning blocky grid staircases into organic cartographic
            // coastlines & borders while keeping 100% hard pixel-art edges (zero blur).
            bool smoothCorners = (texW / Mathf.Max(0.01f, viewW)) >= 2.5f;
            const float CornerCut = 0.46f;
            for (int py = 0; py < texH; py++)
            {
                // Texture2D y=0 is bottom; map tile y=0 is south (bottom).
                float sy = viewY + (py + 0.5f) / texH * viewH;
                int dy = Mathf.FloorToInt(sy);
                float fy = sy - dy;
                int rowOut = py * texW;
                for (int px = 0; px < texW; px++)
                {
                    float sx = viewX + (px + 0.5f) / texW * viewW;
                    int dx = Mathf.FloorToInt(sx);
                    byte key = SampleKey(dx, dy, bw, bh);
                    if (smoothCorners)
                    {
                        float fx = sx - dx;
                        byte l = SampleKey(dx - 1, dy, bw, bh);
                        byte r = SampleKey(dx + 1, dy, bw, bh);
                        byte b = SampleKey(dx, dy - 1, bw, bh);
                        byte t = SampleKey(dx, dy + 1, bw, bh);
                        if ((1f - fx) + (1f - fy) < CornerCut && r == t && r != key) key = r;
                        else if (fx + (1f - fy) < CornerCut && l == t && l != key) key = l;
                        else if ((1f - fx) + fy < CornerCut && r == b && r != key) key = r;
                        else if (fx + fy < CornerCut && l == b && l != key) key = l;
                    }
                    hitKeys[rowOut + px] = key;
                }
            }

            // Pass 2: shade semantic 7 layers + optional diff + borders.
            bool doDiff = compareSnap != null && decodedCompare != null && compareSnap != activeSnap;
            for (int py = 0; py < texH; py++)
            {
                int rowOut = py * texW;
                float sy = viewY + (py + 0.5f) / texH * viewH;
                int dy = Mathf.FloorToInt(sy);
                int worldTy = activeSnap.BoxY + dy;

                for (int px = 0; px < texW; px++)
                {
                    byte key = hitKeys[rowOut + px];
                    MapRelationKind rel = key < pal.Count ? pal[key].Relation : MapRelationKind.Ocean;
                    Color32 col = Shade(rel, key, px, py);

                    if (doDiff && dy >= 0 && dy < bh)
                    {
                        float sx = viewX + (px + 0.5f) / texW * viewW;
                        int dx = Mathf.FloorToInt(sx);
                        if (dx >= 0 && dx < bw)
                        {
                            int worldTx = (activeSnap.BoxX + dx) % worldW;
                            byte cKey = compareSnap.SampleAtWorldTile(decodedCompare, worldW, worldTx, worldTy);
                            MapRelationKind cRel = cKey < compareSnap.Palette.Count ? compareSnap.Palette[cKey].Relation : MapRelationKind.Ocean;
                            bool nowMine = rel == MapRelationKind.CoreDirect || rel == MapRelationKind.DynastyOther;
                            bool wasMine = cRel == MapRelationKind.CoreDirect || cRel == MapRelationKind.DynastyOther;
                            if (nowMine && !wasMine) col = ColDiffGain;
                            else if (!nowMine && wasMine) col = ((px + py) & 2) == 0 ? ColDiffLossA : ColDiffLossB;
                        }
                    }

                    // Borders:
                    //   - Unbroken 8-connected 1px OUTER crimson empire rim so narrow peninsulas/islands
                    //     retain 100% vivid green/gold interior fill even in compact Infobox thumbnails!
                    //   - Crisp 1px hairline internal border (right/bottom edge only) between states/vassals.
                    //   - Clean 1px coastline + subtle 2px shallow-water shelf around continents.
                    bool inEmpire = IsInsideEmpireBorder(rel);
                    bool edgeEmpireOuter = false, edgeInternal = false, edgeCoast = false, edgeShelf = false;
                    CheckNeighbor(px - 1, py, key, rel, inEmpire, false, pal, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    CheckNeighbor(px + 1, py, key, rel, inEmpire, true, pal, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    CheckNeighbor(px, py - 1, key, rel, inEmpire, false, pal, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    CheckNeighbor(px, py + 1, key, rel, inEmpire, true, pal, ref edgeEmpireOuter, ref edgeInternal, ref edgeCoast);
                    if (!inEmpire && !edgeEmpireOuter)
                    {
                        if (IsEmpireAt(px - 1, py - 1, pal) || IsEmpireAt(px + 1, py - 1, pal) ||
                            IsEmpireAt(px - 1, py + 1, pal) || IsEmpireAt(px + 1, py + 1, pal))
                            edgeEmpireOuter = true;
                    }
                    if (rel == MapRelationKind.Ocean && !edgeEmpireOuter && !edgeCoast)
                    {
                        if (IsLandAt(px - 2, py, pal) || IsLandAt(px + 2, py, pal) ||
                            IsLandAt(px, py - 2, pal) || IsLandAt(px, py + 2, pal) ||
                            IsLandAt(px - 1, py - 1, pal) || IsLandAt(px + 1, py - 1, pal) ||
                            IsLandAt(px - 1, py + 1, pal) || IsLandAt(px + 1, py + 1, pal))
                            edgeShelf = true;
                    }

                    if (edgeEmpireOuter) col = ColEmpireBorder;
                    else if (edgeInternal) col = ColInternalBorder;
                    else if (edgeCoast && rel == MapRelationKind.Ocean) col = ColCoastline;
                    else if (edgeShelf) col = ColOceanShallow;

                    pixels[rowOut + px] = col;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);

            // Position golden capital star marker (note UI y=0 is top, tile y=0 is bottom!).
            if (activeSnap.CapitalTile >= 0)
            {
                int cx = activeSnap.CapitalTile % worldW;
                int cy = activeSnap.CapitalTile / worldW;
                int dx = (cx - activeSnap.BoxX + worldW) % worldW;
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
        }

        byte SampleKey(int dx, int dy, int bw, int bh) =>
            (dx >= 0 && dx < bw && dy >= 0 && dy < bh) ? decodedActive[dy * bw + dx] : (byte)0;

        static bool IsInsideEmpireBorder(MapRelationKind rel) =>
            rel == MapRelationKind.CoreDirect || rel == MapRelationKind.DynastyOther || rel == MapRelationKind.VassalFief;

        bool IsEmpireAt(int nx, int ny, List<SnapshotPolityEntry> pal)
        {
            if (nx < 0 || nx >= texW || ny < 0 || ny >= texH) return false;
            byte nk = hitKeys[ny * texW + nx];
            return nk < pal.Count && IsInsideEmpireBorder(pal[nk].Relation);
        }

        bool IsLandAt(int nx, int ny, List<SnapshotPolityEntry> pal)
        {
            if (nx < 0 || nx >= texW || ny < 0 || ny >= texH) return false;
            byte nk = hitKeys[ny * texW + nx];
            return nk < pal.Count && pal[nk].Relation != MapRelationKind.Ocean;
        }

        void CheckNeighbor(int nx, int ny, byte key, MapRelationKind rel, bool inEmpire, bool allowInternalHairline, List<SnapshotPolityEntry> pal,
            ref bool edgeEmpireOuter, ref bool edgeInternal, ref bool edgeCoast)
        {
            if (nx < 0 || nx >= texW || ny < 0 || ny >= texH) return;
            byte nk = hitKeys[ny * texW + nx];
            if (nk == key) return;
            MapRelationKind nrel = nk < pal.Count ? pal[nk].Relation : MapRelationKind.Ocean;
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
            if (e.clickCount >= 2 && interactivePanZoom) { ResetView(); Redraw(); e.StopPropagation(); return; }
            dragging = true; moved = false; dragPointer = e.pointerId;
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
                        viewX -= delta.x / r.width * viewW;
                        viewY += delta.y / r.height * viewH; // inverted Y
                        ClampView();
                        Redraw();
                    }
                }
                lastPos = cur;
                e.StopPropagation();
                return;
            }
            UpdateTooltip(e.localPosition);
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (!dragging || e.pointerId != dragPointer) return;
            dragging = false;
            Root.ReleasePointer(dragPointer);
            dragPointer = -1;
            if (!moved)
            {
                if (TryHitPolity(e.localPosition, out var entry) && entry.PolityId >= 0 && OnPickPolity != null)
                    OnPickPolity(entry.PolityId);
                else
                    OnMapClick?.Invoke();
            }
            e.StopPropagation();
        }

        void OnWheel(WheelEvent e)
        {
            if (activeSnap == null || !activeSnap.HasTerritory) return;
            ZoomBy(e.delta.y > 0 ? 1.18f : 0.85f);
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

        bool TryHitPolity(Vector2 localPos, out SnapshotPolityEntry entry)
        {
            entry = default;
            if (activeSnap == null || activeSnap.Palette == null) return false;
            var r = Root.contentRect;
            if (r.width <= 1 || r.height <= 1) return false;
            int px = Mathf.Clamp(Mathf.FloorToInt(localPos.x / r.width * texW), 0, texW - 1);
            int py = Mathf.Clamp(Mathf.FloorToInt((1f - localPos.y / r.height) * texH), 0, texH - 1);
            byte key = hitKeys[py * texW + px];
            if (key < 2 || key >= activeSnap.Palette.Count) return false;
            entry = activeSnap.Palette[key];
            return !string.IsNullOrEmpty(entry.NameAtTime);
        }

        void UpdateTooltip(Vector2 localPos)
        {
            if (!TryHitPolity(localPos, out var entry)) { HideTooltip(); return; }
            string name = ChineseScript.Format(entry.NameAtTime, traditional);
            string role = ChineseScript.Format(entry.SubRoleLabel + (entry.CityCount > 0 ? $" · {entry.CityCount} 省" : ""), traditional);
            tooltipName.text = name;
            tooltipRole.text = role;
            tooltipBox.RemoveFromClassList("ec-hidden");
            var r = Root.contentRect;
            float tx = Mathf.Clamp(localPos.x + 12f, 4f, Mathf.Max(4f, r.width - 170f));
            float ty = Mathf.Clamp(localPos.y - 28f, 4f, Mathf.Max(4f, r.height - 32f));
            tooltipBox.style.left = tx;
            tooltipBox.style.top = ty;
            if (OnHoverInfo != null)
            {
                string hint = entry.PolityId >= 0 ? ChineseScript.Format(" · 点击查阅词条", traditional) : "";
                OnHoverInfo($"{name}（{role}）{hint}");
            }
        }

        void HideTooltip()
        {
            tooltipBox.AddToClassList("ec-hidden");
            OnHoverInfo?.Invoke(null);
        }

        public void Dispose()
        {
            if (texture) UnityEngine.Object.Destroy(texture);
        }
    }
}
