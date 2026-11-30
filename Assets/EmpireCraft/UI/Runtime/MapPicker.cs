using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 天下简图 (docs/design/ui-style.md §5.6). A supersampled political picker over the world's
    // physical surface. Country and city boundaries share a hit map; capital symbols and labels are annotations.
    public sealed class MapPicker
    {
        public struct Look
        {
            public Color32 Fill;
            public Edge Edge;
            public string Label;            // country name (hover-only on the imperial map)
            public bool Clickable;
            public bool InDomain;
            public int CapitalTilePlusOne;  // 0: none, >0: tile + 1
        }

        public enum Edge : byte { Plain, Gold, White }

        struct AnchorEntry
        {
            public float wx, wy;
            public int count;
        }

        struct Palette
        {
            public Look look;
            public Color32 fill, border, innerBorder;
        }

        public readonly VisualElement Root;
        public Texture2D Texture => texture;    // the drawn map (save thumbnails use it)
        public Func<int, int> KeyAt;            // tile -> key (-1: nobody's)
        public Func<int, int> SubKeyAt;         // optional tile -> city/sub-key (-1: nobody's) for city-first smooth geometry
        public Func<int, int> KeyFromSubKey;    // optional sub-key -> key
        public Func<int, bool> IsWater;         // optional logical tile-water override for ownership / legacy maps
        public Func<int, Look> LookOf;          // key -> look
        public Action<int> Pick;                // a clickable key was clicked
        public Action<int> Hover;               // key under the pointer (-1 when off any key)
        public int DataRevision = -1;           // optional revision token for debounce & zero-cost refresh skip
        public bool HarmonizeColors = true;

        readonly int worldW, worldH, displayW, displayH, tw, th, superScale;
        readonly WorldData world;
        readonly PoliticalMapTerrain terrain;
        readonly VisualElement image, labels;
        readonly MapGestureRedraw gestureRedraw;
        readonly Texture2D texture;
        MapRegionHighlight domainHighlight;
        MapHoverTooltip domainTooltip;
        Label capitalStar;
        Vector2? pointerOnPanel;
        readonly Color32[] pixels;
        readonly int[] keys, subKeys, macroZones;
        readonly int zoneColumns;
        readonly float zoneWidth;
        readonly Vector2[] zoneSites;
        readonly int gw, gh;
        readonly int[] gKey, gDist;
        readonly Dictionary<int, AnchorEntry> anchorCache = new Dictionary<int, AnchorEntry>();
        readonly List<Label> labelPool = new List<Label>();
        readonly List<Rect> placedRects = new List<Rect>();
        readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        readonly Dictionary<int, (float sx, float sy, float sw)> sumXY = new Dictionary<int, (float, float, float)>();
        readonly Dictionary<int, (float x, float y, int dist, float score)> bestPole = new Dictionary<int, (float, float, int, float)>();
        readonly Dictionary<int, Vector2> markedCapitals = new Dictionary<int, Vector2>();
        readonly List<KeyValuePair<int, int>> labelOrder = new List<KeyValuePair<int, int>>();

        readonly int[] worldKeySnap, worldSubSnap;
        bool[] occupiedColumns;
        readonly Dictionary<int, int> firstOwnedTile = new Dictionary<int, int>();
        Palette[] palettes = Array.Empty<Palette>();

        float x0, y0, rw, rh;                   // the view, in tiles (x wraps)
        bool pressed, dragged; Vector2 pressAt, lastAt;
        bool hasDrawn, trailingScheduled, drawnUseSub, drawnHarmonize;
        float drawnX0, drawnY0, drawnRw, drawnRh, lastDataDrawTime = -10f;
        int drawnDataRevision, drawnTerrainRevision;
        FlatTerrainFacts drawnFacts;
        FlatGeographicSurface drawnSurvey;

        static readonly Color32
            SeaDeep = new Color32(184, 206, 224, 255),
            SeaShallow = new Color32(201, 219, 234, 255),
            WildLand = new Color32(234, 227, 211, 255),
            WildMesh = new Color32(213, 206, 189, 255),
            ParchmentTint = new Color32(239, 234, 220, 255),
            DarkInk = new Color32(32, 24, 19, 255),
            GoldEdge = new Color32(250, 214, 108, 255),
            WhiteEdge = new Color32(255, 255, 255, 255),
            CapGold = new Color32(252, 212, 90, 255),
            CapRim = new Color32(40, 26, 16, 255);

        const float BorderNoiseCell = 3.2f;
        const float DataDebounceSeconds = 0.45f;

        public MapPicker(WorldData world, int width = 336, int height = 128, int texelSize = 4)
            : this(world.Width, world.Height, width, height, texelSize)
        {
            this.world = world;
            terrain = new PoliticalMapTerrain(world);
        }

        public MapPicker(int worldWidth, int worldHeight, int width = 336, int height = 128, int texelSize = 4)
        {
            worldW = Mathf.Max(1, worldWidth);
            worldH = Mathf.Max(1, worldHeight);
            zoneColumns = Mathf.Max(4, Mathf.RoundToInt(worldW / Mathf.Max(5f, worldW / 44f)));
            zoneWidth = (float)worldW / zoneColumns;
            int zoneRows = Mathf.FloorToInt(worldH / zoneWidth) + 3; // One neighbour row beyond either pole.
            zoneSites = new Vector2[zoneRows * zoneColumns];
            for (int row = 0; row < zoneRows; row++)
                for (int col = 0; col < zoneColumns; col++)
                    zoneSites[row * zoneColumns + col] = new Vector2(
                        .16f + .68f * Hash01(col, row - 1, 4177), .16f + .68f * Hash01(col, row - 1, 8831));
            int block = Mathf.Max(1, texelSize);
            displayW = Mathf.Max(8, width / block) * block;
            displayH = Mathf.Max(8, height / block) * block;
            // 2x supersampling for standard UI maps gives crisp anti-aliased coastlines, borders, and ◎ rings;
            // tiny save thumbnails (<200px) render 1x to keep PNG size compact.
            superScale = displayW >= 200 ? 2 : 1;
            tw = displayW * superScale;
            th = displayH * superScale;
            gw = Mathf.Max(8, displayW / 2);
            gh = Mathf.Max(8, displayH / 2);

            texture = new Texture2D(tw, th, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "MapPicker"
            };
            pixels = new Color32[tw * th];
            keys = new int[tw * th];
            subKeys = new int[tw * th];
            macroZones = new int[tw * th];
            gKey = new int[gw * gh];
            gDist = new int[gw * gh];
            worldKeySnap = new int[worldW * worldH];
            worldSubSnap = new int[worldKeySnap.Length];

            Root = new VisualElement(); Root.AddToClassList("ec-mappick");
            Root.style.width = displayW + 4; Root.style.height = displayH + 4;
            image = new VisualElement { pickingMode = PickingMode.Ignore }; image.AddToClassList("ec-mappick-img");
            image.style.width = displayW; image.style.height = displayH;
            image.style.backgroundImage = new StyleBackground(texture);
            labels = new VisualElement { pickingMode = PickingMode.Ignore }; labels.AddToClassList("ec-mappick-labels");
            Root.Add(image); Root.Add(labels);
            gestureRedraw = new MapGestureRedraw(Root, Redraw);

            ShowAll();
            Root.RegisterCallback<PointerDownEvent>(OnDown);
            Root.RegisterCallback<PointerMoveEvent>(OnMove);
            Root.RegisterCallback<PointerUpEvent>(OnUp);
            Root.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                pointerOnPanel = null;
                if (!Root.HasPointerCapture(activePointer)) pressed = false;
                domainHighlight?.SetKey(-1);
                domainTooltip?.Hide();
                Hover?.Invoke(-1);
            });
            Root.RegisterCallback<PointerCaptureOutEvent>(e => { if (e.pointerId == activePointer) pressed = false; });
            Root.RegisterCallback<WheelEvent>(OnWheel);
        }

        public void EnableDomainOverlay()
        {
            if (domainHighlight != null) return;
            domainHighlight = new MapRegionHighlight(keys, tw, th);
            image.Add(domainHighlight);
            labels.Clear();
            labelPool.Clear();
            capitalStar = Hud.Text("★", "ec-wmap-star-t");
            capitalStar.name = "ecDomainCapital";
            capitalStar.AddToClassList("ec-mappick-label");
            capitalStar.AddToClassList("ec-domain-star");
            capitalStar.pickingMode = PickingMode.Ignore;
            capitalStar.style.display = DisplayStyle.None;
            labels.Add(capitalStar);
            domainTooltip = new MapHoverTooltip();
            Root.Add(domainTooltip);
            Root.RegisterCallback<DetachFromPanelEvent>(e =>
            {
                if (e.target != Root) return;
                pressed = false;
                pointerOnPanel = null;
                UpdateDomainHover();
            });
            hasDrawn = false;
        }

        public void Dispose()
        {
            gestureRedraw.Cancel();
            if (texture) UnityEngine.Object.Destroy(texture);
        }

        // ---------- view ----------
        public void ShowAll()
        {
            x0 = 0; y0 = 0; rw = worldW; rh = worldW * (float)displayH / displayW;
            if (rh > worldH) { rh = worldH; rw = worldH * (float)displayW / displayH; }
            Center(worldW / 2f, worldH / 2f);
        }

        // Aim at a set of tiles (with a margin), keeping the picture's proportions.
        public void FocusOn(IEnumerable<int> tiles, float margin = .35f)
        {
            occupiedColumns ??= new bool[worldW];
            Array.Clear(occupiedColumns, 0, worldW);
            int minX = worldW, maxX = -1, minY = worldH, maxY = -1;
            foreach (int t in tiles)
            {
                if (t < 0 || t >= worldKeySnap.Length) continue;
                int x = t % worldW, y = t / worldW;
                occupiedColumns[x] = true;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            if (maxX < 0) { ShowAll(); return; }
            // Put the unoccupied longitude gap outside the frame, including for island empires across the date line.
            int start = minX, end = maxX, gap = minX + worldW - maxX, previous = minX;
            for (int x = minX + 1; x <= maxX; x++)
            {
                if (!occupiedColumns[x]) continue;
                if (x - previous > gap) { gap = x - previous; start = x; end = previous + worldW; }
                previous = x;
            }
            minX = start; maxX = end;
            float w = (maxX - minX + 1) * (1 + 2 * margin), h = (maxY - minY + 1) * (1 + 2 * margin);
            float aspect = (float)displayW / displayH;
            if (w / h < aspect) w = h * aspect; else h = w / aspect;
            w = Mathf.Clamp(w, Mathf.Min(worldW, 16f), worldW); h = w / aspect;
            if (h > worldH) { h = worldH; w = h * aspect; }
            rw = w; rh = h;
            Center((minX + maxX) / 2f, (minY + maxY) / 2f);
        }

        void Center(float cx, float cy)
        {
            x0 = cx - rw / 2f;
            y0 = Mathf.Clamp(cy - rh / 2f, 0, Mathf.Max(0, worldH - rh));
        }

        // ---------- drawing & debounce ----------
        public void Redraw() => RedrawInternal(false);
        public void ForceRedraw() => RedrawInternal(true);
        public void FrameDomain() => RedrawInternal(true, frameDomain: true);

        IEnumerable<int> DomainTiles()
        {
            for (int tile = 0; tile < worldKeySnap.Length; tile++)
                if (DomainOwns(worldKeySnap[tile])) yield return tile;
        }

        void ScheduleTrailingRedraw()
        {
            if (trailingScheduled) return;
            trailingScheduled = true;
            Root.schedule.Execute(() =>
            {
                trailingScheduled = false;
                if (Root.panel != null) RedrawInternal(false);
            }).ExecuteLater(460);
        }

        void RefreshWorldSnapshot(bool useSub)
        {
            // Resolve gameplay delegates on the main thread. Workers only read tile IDs and colours.
            firstOwnedTile.Clear();
            int maxKey = -1;
            for (int t = 0; t < worldKeySnap.Length; t++)
            {
                bool water = IsWater != null ? IsWater(t)
                    : world != null && world.Water[t] != WaterKind.Land && world.Water[t] != WaterKind.River;
                int key = -2, sub = -1;
                if (!water)
                {
                    sub = useSub ? SubKeyAt(t) : -1;
                    key = sub >= 0 ? KeyFromSubKey(sub) : KeyAt(t);
                    if (key >= 0)
                    {
                        firstOwnedTile.TryAdd(key, t);
                        maxKey = Mathf.Max(maxKey, key);
                    }
                    else { key = -1; sub = -1; }
                }
                worldKeySnap[t] = key;
                worldSubSnap[t] = sub;
            }
            if (maxKey >= palettes.Length) Array.Resize(ref palettes, maxKey + 1);
        }

        void RefreshPalettes()
        {
            foreach (int key in firstOwnedTile.Keys)
            {
                Look look = LookOf(key);
                Color32 fill = HarmonizeColors ? LerpColor(look.Fill, ParchmentTint, 0.08f) : look.Fill;
                palettes[key] = new Palette
                {
                    look = look,
                    fill = fill,
                    border = look.Edge == Edge.White ? WhiteEdge : look.Edge == Edge.Gold ? GoldEdge : LerpColor(fill, DarkInk, 0.65f),
                    innerBorder = LerpColor(fill, DarkInk, 0.18f)
                };
            }
        }

        int InterpolatedTile(ReadOnlySpan<int> tiles, ReadOnlySpan<float> weights)
        {
            // The containing tile comes first and wins ties. City IDs distinguish internal boundaries;
            // a tile without a city still carries its caller-supplied realm or wilderness ownership.
            int bestTile = tiles[0];
            float bestWeight = 0f;
            for (int i = 0; i < tiles.Length; i++)
            {
                int tile = tiles[i], key = worldKeySnap[tile], sub = worldSubSnap[tile];
                if (key == -2) continue;
                float weight = 0f;
                for (int j = 0; j < tiles.Length; j++)
                    if (worldKeySnap[tiles[j]] == key && worldSubSnap[tiles[j]] == sub) weight += weights[j];
                if (weight > bestWeight)
                {
                    bestWeight = weight;
                    bestTile = tile;
                }
            }
            return bestTile;
        }

        void RedrawInternal(bool force, bool frameDomain = false)
        {
            if (KeyAt == null || LookOf == null) return;

            bool viewChanged = !hasDrawn
                || Mathf.Abs(x0 - drawnX0) > 1e-4f
                || Mathf.Abs(y0 - drawnY0) > 1e-4f
                || Mathf.Abs(rw - drawnRw) > 1e-4f
                || Mathf.Abs(rh - drawnRh) > 1e-4f;
            bool useSub = SubKeyAt != null && KeyFromSubKey != null;
            int terrainRevision = world?.EffectiveTerrainRevision ?? 0;
            bool terrainChanged = !hasDrawn || terrainRevision != drawnTerrainRevision
                || !ReferenceEquals(drawnFacts, world?.Facts) || !ReferenceEquals(drawnSurvey, world?.GeographicSurface);
            bool dataChanged = !hasDrawn || DataRevision != drawnDataRevision || useSub != drawnUseSub;
            bool paletteChanged = !hasDrawn || HarmonizeColors != drawnHarmonize;

            float now = Time.realtimeSinceStartup;
            if (!force && !viewChanged && !terrainChanged && !paletteChanged && useSub == drawnUseSub && DataRevision != -1)
            {
                if (!dataChanged) return;
                if (now - lastDataDrawTime < DataDebounceSeconds)
                {
                    ScheduleTrailingRedraw();
                    return;
                }
            }

            if (dataChanged || terrainChanged || DataRevision == -1) RefreshWorldSnapshot(useSub);
            if (force || dataChanged || terrainChanged || paletteChanged || DataRevision == -1) RefreshPalettes();
            if (frameDomain) FocusOn(DomainTiles(), .25f);
            terrain?.Prepare(x0, y0, rw, rh, tw, th);
            int wW = worldW, wH = worldH, texW = tw, texH = th;
            float vx0 = x0, vy0 = y0, vrw = rw, vrh = rh;

            var workers = FlatWorkerPolicy.Options(default);
            bool drawDomain = domainHighlight != null;
            Parallel.For(0, texH, workers, j =>
            {
                Span<int> tiles = stackalloc int[4];
                Span<float> weights = stackalloc float[4];
                float wy = Mathf.Clamp(vy0 + (j + 0.5f) * vrh / texH, 0f, wH - 0.001f);
                int zy = (int)wy, tileRow = zy * wW;
                float dy = wy - (zy + 0.5f);
                int nearRow = Mathf.Clamp(zy + (dy < 0f ? -1 : 1), 0, wH - 1) * wW;
                float fy = Mathf.Abs(dy);
                fy = fy * fy * (3f - 2f * fy);
                int row = j * texW;

                for (int i = 0; i < texW; i++)
                {
                    int k = row + i;
                    float wx = vx0 + (i + 0.5f) * vrw / texW;
                    wx -= Mathf.Floor(wx / wW) * wW;
                    if (wx >= wW) wx = 0f;
                    int zx = (int)wx, tile = tileRow + zx;
                    int key = worldKeySnap[tile];
                    bool land = terrain != null ? terrain.IsLand(k) : key != -2;
                    if (!land)
                    {
                        keys[k] = subKeys[k] = -2;
                        pixels[k] = terrain != null ? LerpColor(SeaDeep, SeaShallow, terrain.Shallowness(k)) : SeaDeep;
                        continue;
                    }

                    // Round political junctions within claimed terrain. The physical mask alone decides water.
                    // Surveyed islands in a logical ocean tile and all unclaimed land keep their neutral fill.
                    if (key >= 0)
                    {
                        float dx = wx - (zx + 0.5f);
                        float fx = Mathf.Abs(dx);
                        fx = fx * fx * (3f - 2f * fx);
                        float centreWeight = (1f - fx) * (1f - fy);
                        if (centreWeight < 0.5f)
                        {
                            int nx = zx + (dx < 0f ? -1 : 1);
                            if (nx < 0) nx = wW - 1;
                            else if (nx == wW) nx = 0;
                            tiles[0] = tile; tiles[1] = tileRow + nx; tiles[2] = nearRow + zx; tiles[3] = nearRow + nx;
                            weights[0] = centreWeight; weights[1] = fx * (1f - fy); weights[2] = (1f - fx) * fy; weights[3] = fx * fy;
                            tile = InterpolatedTile(tiles, weights);
                            key = worldKeySnap[tile];
                        }
                    }

                    keys[k] = key >= 0 ? key : -1;
                    subKeys[k] = worldSubSnap[tile];
                    float relief = terrain != null ? terrain.Relief(k) : 0f;
                    if (key >= 0) pixels[k] = Shade(palettes[key].fill, relief, 11f);
                    else
                    {
                        macroZones[k] = SampleMacroZone(wx, wy);
                        pixels[k] = Shade(WildLand, relief, 14f);
                    }
                }
            });

            // Pass 2 (Parallel): Crisp realm-tinted outer borders (1.5px at 2x supersample), subtle internal city
            // borders, and organic Voronoi province lines on unclaimed cream land.
            int borderRadius = superScale; // 2 texels at 2x supersample = crisp ~1.2px display stroke
            Parallel.For(0, texH, workers, j =>
            {
                int row = j * texW;
                for (int i = 0; i < texW; i++)
                {
                    int k = row + i, key = keys[k];
                    if (drawDomain && !DomainOwns(key) && TouchesDomain(i, j, k))
                    {
                        pixels[k] = DomainBorder;
                        continue;
                    }
                    bool immediateEdge = (i + 1 < texW && keys[k + 1] != key)
                                      || (i > 0 && keys[k - 1] != key)
                                      || (j + 1 < texH && keys[k + texW] != key)
                                      || (j > 0 && keys[k - texW] != key);
                    if (key == -2)
                    {
                        if (immediateEdge) pixels[k] = LerpColor(pixels[k], SeaShallow, 0.5f);
                        continue;
                    }

                    if (key < 0)
                    {
                        int mz = macroZones[k];
                        bool meshEdge = (i + 1 < texW && keys[k + 1] == -1 && macroZones[k + 1] != mz)
                                     || (j + 1 < texH && keys[k + texW] == -1 && macroZones[k + texW] != mz);
                        if (meshEdge) pixels[k] = LerpColor(pixels[k], WildMesh, 0.75f);
                        continue;
                    }

                    if (immediateEdge)
                    {
                        pixels[k] = palettes[key].border;
                        continue;
                    }

                    if (borderRadius >= 2)
                    {
                        bool secondRing = (i + 2 < texW && keys[k + 2] != key)
                                       || (i >= 2 && keys[k - 2] != key)
                                       || (j + 2 < texH && keys[k + texW * 2] != key)
                                       || (j >= 2 && keys[k - texW * 2] != key)
                                       || (i + 1 < texW && j + 1 < texH && keys[k + texW + 1] != key)
                                       || (i > 0 && j + 1 < texH && keys[k + texW - 1] != key)
                                       || (i + 1 < texW && j > 0 && keys[k - texW + 1] != key)
                                       || (i > 0 && j > 0 && keys[k - texW - 1] != key);
                        if (secondRing)
                        {
                            pixels[k] = LerpColor(pixels[k], palettes[key].border, 0.62f);
                            continue;
                        }
                    }

                    if (useSub)
                    {
                        int sk = subKeys[k];
                        bool subEdge = (i + 1 < texW && keys[k + 1] == key && subKeys[k + 1] != sk)
                                    || (j + 1 < texH && keys[k + texW] == key && subKeys[k + texW] != sk);
                        if (subEdge)
                        {
                            pixels[k] = palettes[key].innerBorder;
                        }
                    }
                }
            });

            if (drawDomain) PlaceDomainCapital();
            else PlaceCapitalsAndLabels();

            texture.SetPixelData(pixels, 0);
            texture.Apply(false, false);
            if (drawDomain)
            {
                domainHighlight.MarkDirtyRepaint();
                UpdateDomainHover();
            }

            hasDrawn = true;
            drawnX0 = x0; drawnY0 = y0; drawnRw = rw; drawnRh = rh;
            drawnDataRevision = DataRevision; drawnTerrainRevision = terrainRevision; drawnUseSub = useSub;
            drawnHarmonize = HarmonizeColors;
            drawnFacts = world?.Facts; drawnSurvey = world?.GeographicSurface;
            if (dataChanged || terrainChanged) lastDataDrawTime = now;
        }

        public static readonly Color32 DomainBorder = new Color32(205, 64, 57, 255);

        bool DomainOwns(int key) => key >= 0 && key < palettes.Length && palettes[key].look.InDomain;

        bool TouchesDomain(int x, int y, int pixel)
        {
            for (int d = 1; d <= superScale; d++)
                if ((x >= d && DomainOwns(keys[pixel - d])) || (x + d < tw && DomainOwns(keys[pixel + d])) ||
                    (y >= d && DomainOwns(keys[pixel - d * tw])) || (y + d < th && DomainOwns(keys[pixel + d * tw])))
                    return true;
            return false;
        }

        void PlaceDomainCapital()
        {
            foreach (int key in firstOwnedTile.Keys)
            {
                int tile = palettes[key].look.CapitalTilePlusOne - 1;
                if (tile < 0 || tile >= worldKeySnap.Length || worldKeySnap[tile] != key) continue;
                if (!TryOwnedTileAnchor(tile, key, out var anchor, projectSubpixel: true)) continue;
                capitalStar.style.left = anchor.x;
                capitalStar.style.top = displayH - anchor.y;
                capitalStar.style.display = DisplayStyle.Flex;
                return;
            }
            capitalStar.style.display = DisplayStyle.None;
        }

        void PlaceCapitalsAndLabels()
        {
            int stepX = Mathf.Max(1, tw / gw), stepY = Mathf.Max(1, th / gh);
            counts.Clear();
            for (int gy = 0; gy < gh; gy++)
            {
                int sy = Mathf.Min(th - 1, gy * stepY + stepY / 2);
                for (int gx = 0; gx < gw; gx++)
                {
                    int sx = Mathf.Min(tw - 1, gx * stepX + stepX / 2);
                    int key = keys[sy * tw + sx];
                    int gk = gy * gw + gx;
                    gKey[gk] = key;
                    if (key < 0)
                    {
                        gDist[gk] = 0;
                        continue;
                    }
                    counts.TryGetValue(key, out int c);
                    counts[key] = c + 1;
                    if (gx == 0 || gy == 0 || gx == gw - 1 || gy == gh - 1 || gKey[gk - 1] != key || gKey[gk - gw] != key)
                        gDist[gk] = 1;
                    else
                        gDist[gk] = 1 + Mathf.Min(gDist[gk - 1], gDist[gk - gw]);
                }
            }

            for (int gy = gh - 1; gy >= 0; gy--)
            {
                for (int gx = gw - 1; gx >= 0; gx--)
                {
                    int gk = gy * gw + gx, key = gKey[gk];
                    if (key < 0) continue;
                    int d = gDist[gk];
                    if (gx + 1 >= gw || gy + 1 >= gh || gKey[gk + 1] != key || gKey[gk + gw] != key)
                        d = Mathf.Min(d, 1);
                    else
                        d = Mathf.Min(d, 1 + Mathf.Min(gDist[gk + 1], gDist[gk + gw]));
                    gDist[gk] = d;
                }
            }

            sumXY.Clear();
            for (int gy = 0; gy < gh; gy++)
            {
                for (int gx = 0; gx < gw; gx++)
                {
                    int gk = gy * gw + gx, key = gKey[gk];
                    if (key < 0) continue;
                    float w = gDist[gk] * gDist[gk];
                    sumXY.TryGetValue(key, out var s);
                    sumXY[key] = (s.sx + gx * w, s.sy + gy * w, s.sw + w);
                }
            }

            bestPole.Clear();
            for (int gy = 0; gy < gh; gy++)
            {
                for (int gx = 0; gx < gw; gx++)
                {
                    int gk = gy * gw + gx, key = gKey[gk];
                    if (key < 0) continue;
                    int d = gDist[gk];
                    var avg = sumXY[key];
                    float mx = avg.sx / Mathf.Max(1f, avg.sw), my = avg.sy / Mathf.Max(1f, avg.sw);
                    float dx = gx - mx, dy = gy - my;
                    float score = d - 0.025f * Mathf.Sqrt(dx * dx + dy * dy);
                    if (!bestPole.TryGetValue(key, out var b) || score > b.score)
                        bestPole[key] = ((gx + 0.5f) * displayW / gw, (gy + 0.5f) * displayH / gh, d, score);
                }
            }

            // A small realm can fit between samples on the label grid. Anchor its name to its actual
            // capital (or to an owned tile for city maps). Symbols never change the underlying hit map.
            int largestCount = 0;
            foreach (int count in counts.Values) largestCount = Mathf.Max(largestCount, count);
            markedCapitals.Clear();
            foreach (var entry in firstOwnedTile)
            {
                int key = entry.Key;
                var look = palettes[key].look;
                counts.TryGetValue(key, out int count);
                int cap = look.CapitalTilePlusOne - 1;
                bool hasCapital = cap >= 0 && cap < worldKeySnap.Length && worldKeySnap[cap] == key;
                bool prominent = look.Edge == Edge.Gold || (count >= 48 && count >= largestCount * 0.45f);
                bool showCapital = hasCapital && (prominent || count <= 2);
                bool needsAnchor = count <= 1 && !string.IsNullOrEmpty(look.Label);
                if (!showCapital && !needsAnchor) continue;
                int tile = hasCapital ? cap : entry.Value;
                if (!TryOwnedTileAnchor(tile, key, out var anchor, projectSubpixel: false)) continue;
                if (needsAnchor)
                {
                    bestPole[key] = (anchor.x, anchor.y, 1, 0f);
                    if (count == 0) counts.Add(key, 1);
                }
                if (showCapital)
                {
                    markedCapitals[key] = anchor;
                    StampCapitalRing(anchor.x * superScale, anchor.y * superScale, prominent ? 1f : 0.6f);
                }
            }

            labelOrder.Clear();
            foreach (var entry in counts) labelOrder.Add(entry);
            labelOrder.Sort((a, b) =>
            {
                var la = palettes[a.Key].look; var lb = palettes[b.Key].look;
                int pa = a.Value * (la.Edge == Edge.Gold ? 4 : la.Edge == Edge.White ? 2 : 1);
                int pb = b.Value * (lb.Edge == Edge.Gold ? 4 : lb.Edge == Edge.White ? 2 : 1);
                int cmp = pb.CompareTo(pa);
                return cmp != 0 ? cmp : a.Key.CompareTo(b.Key);
            });

            placedRects.Clear();
            int usedLabels = 0;

            Span<Vector2> shifts = stackalloc Vector2[7]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, -11f),
                new Vector2(0f, 11f),
                new Vector2(-14f, 0f),
                new Vector2(14f, 0f),
                new Vector2(0f, -20f),
                new Vector2(0f, 20f)
            };

            foreach (var kv in labelOrder)
            {
                if (usedLabels >= 16) break;
                int key = kv.Key, gCount = kv.Value;
                var look = palettes[key].look;
                string text = look.Label;
                if (string.IsNullOrEmpty(text) || !bestPole.TryGetValue(key, out var pole)) continue;

                // Display-space coordinates (0..displayW, 0..displayH bottom-up for candDy).
                float candDx = pole.x;
                float candDy = pole.y;
                float candWx = x0 + candDx / displayW * rw;
                candWx -= Mathf.Floor(candWx / worldW) * worldW;
                float candWy = Mathf.Clamp(y0 + candDy / displayH * rh, 0.5f, worldH - 0.5f);

                float useDx = candDx, useDy = candDy;
                if (anchorCache.TryGetValue(key, out var prev)
                    && TryWorldToDisplay(prev.wx, prev.wy, out float pdx, out float pdy))
                {
                    int pgx = Mathf.Clamp((int)(pdx / displayW * gw), 0, gw - 1);
                    int pgy = Mathf.Clamp((int)(pdy / displayH * gh), 0, gh - 1);
                    int pgk = pgy * gw + pgx;
                    bool countStable = Mathf.Abs(gCount - prev.count) <= Mathf.Max(6, prev.count * 0.22f);
                    if (gKey[pgk] == key && gDist[pgk] >= Mathf.Max(1, Mathf.FloorToInt(pole.dist * 0.65f)) && countStable)
                    {
                        useDx = pdx;
                        useDy = pdy;
                    }
                    else
                    {
                        anchorCache[key] = new AnchorEntry { wx = candWx, wy = candWy, count = gCount };
                    }
                }
                else
                {
                    anchorCache[key] = new AnchorEntry { wx = candWx, wy = candWy, count = gCount };
                }

                float baseCx = useDx;
                float baseCy = displayH - useDy;
                if (markedCapitals.TryGetValue(key, out var capital))
                {
                    float capCy = displayH - capital.y;
                    if (Mathf.Abs(baseCx - capital.x) < 18f && Mathf.Abs(baseCy - capCy) < 10f)
                        baseCy = capCy + 11f <= displayH - 9f ? capCy + 11f : capCy - 11f;
                }

                float labelW = EstimateLabelWidth(text);
                float labelH = 14.5f;
                float minCx = labelW * 0.5f + 3f, maxCx = displayW - labelW * 0.5f - 3f;
                float minCy = labelH * 0.5f + 2f, maxCy = displayH - labelH * 0.5f - 2f;
                if (minCx > maxCx || minCy > maxCy) continue;

                float clampedCx = Mathf.Clamp(baseCx, minCx, maxCx);
                float clampedCy = Mathf.Clamp(baseCy, minCy, maxCy);
                if (Mathf.Abs(clampedCx - baseCx) > labelW * 0.6f || Mathf.Abs(clampedCy - baseCy) > labelH)
                    continue;

                bool placed = false;
                float finalCx = clampedCx, finalCy = clampedCy;
                for (int s = 0; s < shifts.Length; s++)
                {
                    float tx = clampedCx + shifts[s].x;
                    float ty = clampedCy + shifts[s].y;
                    if (tx < minCx || tx > maxCx || ty < minCy || ty > maxCy) continue;

                    if (s > 0 && gCount >= 10)
                    {
                        int checkI = Mathf.Clamp(Mathf.RoundToInt(tx * superScale), 0, tw - 1);
                        int checkJ = Mathf.Clamp(Mathf.RoundToInt((displayH - ty) * superScale), 0, th - 1);
                        if (keys[checkJ * tw + checkI] != key) continue;
                    }

                    var rect = new Rect(tx - labelW * 0.5f - 2f, ty - labelH * 0.5f - 1.5f, labelW + 4f, labelH + 3f);
                    bool hit = false;
                    for (int r = 0; r < placedRects.Count; r++)
                    {
                        if (placedRects[r].Overlaps(rect)) { hit = true; break; }
                    }
                    if (!hit)
                    {
                        placedRects.Add(rect);
                        finalCx = tx;
                        finalCy = ty;
                        placed = true;
                        break;
                    }
                }

                if (!placed) continue;

                Label lbl;
                if (usedLabels < labelPool.Count)
                {
                    lbl = labelPool[usedLabels];
                    lbl.style.display = DisplayStyle.Flex;
                }
                else
                {
                    lbl = new Label { pickingMode = PickingMode.Ignore };
                    lbl.AddToClassList("ec-mappick-label");
                    labelPool.Add(lbl);
                    labels.Add(lbl);
                }
                if (lbl.text != text) lbl.text = text;
                lbl.EnableInClassList("ec-mappick-label-gold", look.Edge == Edge.Gold);
                lbl.style.left = finalCx;
                lbl.style.top = finalCy;
                usedLabels++;
            }

            for (int i = usedLabels; i < labelPool.Count; i++)
                labelPool[i].style.display = DisplayStyle.None;
        }

        bool TryWorldToDisplay(float wx, float wy, out float dxOut, out float dyOut)
        {
            float dx = wx - x0;
            dx -= Mathf.Floor(dx / worldW) * worldW;
            dxOut = dx / rw * displayW;
            dyOut = (wy - y0) / rh * displayH;
            return dxOut >= 2f && dxOut <= displayW - 2f && dyOut >= 2f && dyOut <= displayH - 2f;
        }

        bool TryOwnedTileAnchor(int tile, int key, out Vector2 anchor, bool projectSubpixel)
        {
            anchor = default;
            if (!TryWorldToDisplay(tile % worldW + 0.5f, tile / worldW + 0.5f, out float dx, out float dy)) return false;
            float cx = dx * superScale, cy = dy * superScale;
            float halfW = tw / (2f * rw), halfH = th / (2f * rh);
            // Only texels whose centres fall inside this tile can host its marker. At overview
            // scale a whole tile may fit between texels; at survey scale its centre may be a strait.
            int left = Mathf.Max(0, Mathf.CeilToInt(cx - halfW - 0.5f));
            int right = Mathf.Min(tw - 1, Mathf.CeilToInt(cx + halfW - 0.5f) - 1);
            int bottom = Mathf.Max(0, Mathf.CeilToInt(cy - halfH - 0.5f));
            int top = Mathf.Min(th - 1, Mathf.CeilToInt(cy + halfH - 0.5f) - 1);
            int ix = (int)cx, iy = (int)cy;
            if (ix >= left && ix <= right && iy >= bottom && iy <= top && keys[iy * tw + ix] == key)
            {
                anchor = new Vector2((ix + 0.5f) / superScale, (iy + 0.5f) / superScale);
                return true;
            }
            float best = float.PositiveInfinity;
            for (int y = bottom; y <= top; y++)
                for (int x = left; x <= right; x++)
                {
                    if (keys[y * tw + x] != key) continue;
                    float tx = x + 0.5f - cx, ty = y + 0.5f - cy;
                    float distance = tx * tx + ty * ty;
                    if (distance >= best) continue;
                    best = distance;
                    anchor = new Vector2((x + 0.5f) / superScale, (y + 0.5f) / superScale);
                }
            if (best < float.PositiveInfinity) return true;
            // A small inland capital may fall between sample centres in an empire-wide view.
            if (projectSubpixel && (left > right || bottom > top) && keys[iy * tw + ix] == key)
            {
                anchor = new Vector2(dx, dy);
                return true;
            }
            return false;
        }

        void StampCapitalRing(float cpx, float cpy, float size)
        {
            float scale = superScale * size;
            float maxR = 3.5f * scale;
            int xMin = Mathf.Max(1, Mathf.FloorToInt(cpx - maxR - 1f));
            int xMax = Mathf.Min(tw - 2, Mathf.CeilToInt(cpx + maxR + 1f));
            int yMin = Mathf.Max(1, Mathf.FloorToInt(cpy - maxR - 1f));
            int yMax = Mathf.Min(th - 2, Mathf.CeilToInt(cpy + maxR + 1f));
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    float dx = (x + 0.5f) - cpx, dy = (y + 0.5f) - cpy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / scale;
                    if (d > 3.45f) continue;
                    int idx = y * tw + x;
                    float outerAlpha = Mathf.Clamp01((3.45f - d) * 1.9f);
                    Color32 mark;
                    if (d < 0.90f)
                        mark = CapRim;
                    else if (d < 2.25f)
                        mark = LerpColor(CapGold, CapRim, Mathf.Clamp01((d - 1.85f) * 2.4f));
                    else
                        mark = CapRim;
                    pixels[idx] = LerpColor(pixels[idx], mark, outerAlpha);
                }
            }
        }

        static float EstimateLabelWidth(string text)
        {
            float w = 4f;
            for (int i = 0; i < text.Length; i++)
                w += text[i] > 127 ? 12.6f : 7.2f;
            return w;
        }

        int SampleMacroZone(float wx, float wy)
        {
            float fx = wx / zoneWidth, fy = wy / zoneWidth;
            int bx = Mathf.FloorToInt(fx), by = Mathf.FloorToInt(fy);
            float lx = fx - bx, ly = fy - by;

            int bestId = 0;
            float bestDistSq = float.MaxValue;
            float warpX = (BorderNoise(wx * 0.65f, wy * 0.65f, 9137) - 0.5f) * 0.24f;
            float warpY = (BorderNoise(wx * 0.65f, wy * 0.65f, 19457) - 0.5f) * 0.24f;

            for (int dj = -1; dj <= 1; dj++)
            {
                int cy = by + dj;
                for (int di = -1; di <= 1; di++)
                {
                    int cx = bx + di;
                    if (cx < 0) cx += zoneColumns;
                    else if (cx >= zoneColumns) cx -= zoneColumns;
                    var site = zoneSites[(cy + 1) * zoneColumns + cx];
                    float dx = (di + site.x) - (lx + warpX);
                    float dy = (dj + site.y) - (ly + warpY);
                    float d2 = dx * dx + dy * dy;
                    if (d2 < bestDistSq)
                    {
                        bestDistSq = d2;
                        bestId = (cy * 4099) ^ (cx * 131);
                    }
                }
            }
            return bestId;
        }

        public static float BorderNoise(float x, float y, int seed)
        {
            float fx = x / BorderNoiseCell, fy = y / BorderNoiseCell;
            int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
            float sx = fx - ix, sy = fy - iy;
            sx = sx * sx * (3f - 2f * sx);
            sy = sy * sy * (3f - 2f * sy);
            float a = Hash01(ix, iy, seed), b = Hash01(ix + 1, iy, seed);
            float c = Hash01(ix, iy + 1, seed), d = Hash01(ix + 1, iy + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
        }

        static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * (int)2246822519u);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777215f;
            }
        }

        static Color32 Shade(Color32 color, float relief, float amplitude)
        {
            int delta = Mathf.RoundToInt(relief * amplitude);
            return new Color32((byte)Mathf.Clamp(color.r + delta, 0, 255), (byte)Mathf.Clamp(color.g + delta, 0, 255),
                (byte)Mathf.Clamp(color.b + delta, 0, 255), color.a);
        }

        static Color32 LerpColor(Color32 a, Color32 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color32(
                (byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t),
                (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t),
                (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t),
                (byte)Mathf.RoundToInt(a.a + (b.a - a.a) * t));
        }

        // ---------- input ----------
        int activePointer;

        void UpdateDomainHover()
        {
            int id = !pressed && pointerOnPanel.HasValue && Root.panel != null
                ? KeyUnder(Root.WorldToLocal(pointerOnPanel.Value)) : -1;
            string name = id >= 0 && id < palettes.Length ? palettes[id].look.Label : null;
            if (string.IsNullOrEmpty(name)) domainTooltip.Hide();
            else
            {
                domainTooltip.Show(name);
                domainTooltip.PositionAt(pointerOnPanel.Value);
            }
            int member = DomainOwns(id) ? id : -1;
            domainHighlight.SetKey(member);
            Hover?.Invoke(member);
        }

        int KeyUnder(Vector2 local)
        {
            int i = Mathf.FloorToInt((local.x - 2f) * superScale);
            int j = th - 1 - Mathf.FloorToInt((local.y - 2f) * superScale);
            if (i < 0 || j < 0 || i >= tw || j >= th) return -1;
            return keys[j * tw + i];
        }

        void OnDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            gestureRedraw.Flush();
            pressed = true; dragged = false; pressAt = lastAt = e.localPosition;
            activePointer = e.pointerId;
            if (domainHighlight != null) UpdateDomainHover();
            Root.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (domainHighlight != null) pointerOnPanel = e.position;
            if (pressed)
            {
                if (activePointer != e.pointerId) return;
                Vector2 p = e.localPosition;
                if (!dragged && (p - pressAt).sqrMagnitude > 9f) dragged = true;
                if (dragged)
                {
                    if (domainHighlight != null) UpdateDomainHover();
                    Vector2 d = p - lastAt; lastAt = p;
                    float nx = x0 - d.x * rw / displayW;
                    float ny = Mathf.Clamp(y0 + d.y * rh / displayH, 0, Mathf.Max(0, worldH - rh));
                    if (nx != x0 || ny != y0)
                    {
                        x0 = nx; y0 = ny;
                        gestureRedraw.Request();
                    }
                }
                return;
            }
            if (domainHighlight != null) UpdateDomainHover();
            else Hover?.Invoke(KeyUnder(e.localPosition));
        }

        void OnUp(PointerUpEvent e)
        {
            if (!pressed || activePointer != e.pointerId) return;
            pressed = false;
            if (domainHighlight != null) { pointerOnPanel = e.position; UpdateDomainHover(); }
            if (Root.HasPointerCapture(e.pointerId)) Root.ReleasePointer(e.pointerId);
            if (dragged)
            {
                gestureRedraw.Flush();
                return;
            }
            int key = KeyUnder(e.localPosition);
            if (key >= 0 && LookOf != null && LookOf(key).Clickable) Pick?.Invoke(key);
            e.StopPropagation();
        }

        void OnWheel(WheelEvent e)
        {
            if (domainHighlight != null) pointerOnPanel = e.mousePosition;
            float f = e.delta.y > 0 ? 1.25f : .8f;
            float px = Mathf.Clamp(e.localMousePosition.x - 2f, 0f, displayW);
            float py = Mathf.Clamp(displayH - (e.localMousePosition.y - 2f), 0f, displayH);
            float cx = x0 + px * rw / displayW, cy = y0 + py * rh / displayH;
            float nw = Mathf.Clamp(rw * f, Mathf.Min(worldW, 16f), worldW), nh = nw * displayH / displayW;
            if (nh > worldH) { nh = worldH; nw = nh * displayW / displayH; }
            if (nw == rw && nh == rh) { e.StopPropagation(); return; }
            x0 = cx - (cx - x0) * nw / rw;
            y0 = Mathf.Clamp(cy - (cy - y0) * nh / rh, 0, Mathf.Max(0, worldH - nh));
            rw = nw; rh = nh;
            gestureRedraw.Request();
            e.StopPropagation();
        }
    }
}
