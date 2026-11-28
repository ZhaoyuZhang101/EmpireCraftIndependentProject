using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 天下简图 (docs/design/ui-style.md §5.6): 2x supersampled cartographic geopolitical map & picker:
    //   1) Soft misty-blue ocean (#B8CEE0) with gentle coastal halo, zero horizontal scanlines;
    //   2) Warm ivory-parchment landmass (#EAE3D2) partitioned into organic curved Voronoi provinces (#D4CDBC);
    //   3) Smooth quadratic B-spline + low-frequency noise (SmoothBorders style) realm territories masked to coastlines,
    //      with province-cell presence for newly founded settlements, crisp dark realm-tinted national borders,
    //      subtle internal city/prefecture borders, and golden imperial/capital rings (◎);
    //   4) Revision + time debounce (防抖), world-space hysteresis interior label anchors, margin clamping, and
    //      strict AABB anti-overlap so dragging, zooming, or fast-forwarding never jitters or overlaps country names.
    public sealed class MapPicker
    {
        public struct Look
        {
            public Color32 Fill;
            public Edge Edge;
            public string Label;            // name written on the map (null: none)
            public bool Clickable;
            public int CapitalTilePlusOne;  // 0: none, >0: tile + 1
        }

        public enum Edge : byte { Plain, Gold, White }

        struct AnchorEntry
        {
            public float wx, wy;
            public int count;
        }

        public readonly VisualElement Root;
        public Texture2D Texture => texture;    // the drawn map (save thumbnails use it)
        public Func<int, int> KeyAt;            // tile -> key (-1: nobody's)
        public Func<int, int> SubKeyAt;         // optional tile -> city/sub-key (-1: nobody's) for city-first smooth geometry
        public Func<int, int> KeyFromSubKey;    // optional sub-key -> key
        public Func<int, bool> IsWater;
        public Func<int, Look> LookOf;          // key -> look
        public Action<int> Pick;                // a clickable key was clicked
        public Action<int> Hover;               // key under the pointer (-1 when off any key)
        public int DataRevision = -1;           // optional revision token for debounce & zero-cost refresh skip
        public bool HarmonizeColors = true;

        readonly int worldW, worldH, displayW, displayH, tw, th, superScale;
        readonly VisualElement image, labels;
        readonly Texture2D texture;
        readonly Color32[] pixels;
        readonly int[] keys, subKeys, macroZones;
        readonly int gw, gh;
        readonly int[] gKey, gDist;
        readonly Dictionary<int, AnchorEntry> anchorCache = new Dictionary<int, AnchorEntry>();
        readonly List<Label> labelPool = new List<Label>();
        readonly List<Rect> placedRects = new List<Rect>();

        int[] worldKeySnap = Array.Empty<int>(), worldSubSnap = Array.Empty<int>(), worldProvOwner = Array.Empty<int>();
        bool[] worldWaterSnap = Array.Empty<bool>();

        float x0, y0, rw, rh;                   // the view, in tiles (x wraps)
        bool pressed, dragged; Vector2 pressAt, lastAt;
        bool hasDrawn, trailingScheduled;
        float drawnX0, drawnY0, drawnRw, drawnRh, lastDataDrawTime = -10f;
        int drawnDataRevision = int.MinValue, snapDataRevision = int.MinValue, lastDragRedrawFrame = -1;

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

        const float BorderNoiseAmp = 0.34f;
        const float BorderNoiseCell = 3.2f;
        const float DataDebounceSeconds = 0.45f;

        public MapPicker(int worldWidth, int worldHeight, int width = 336, int height = 128, int texelSize = 4)
        {
            worldW = Mathf.Max(1, worldWidth);
            worldH = Mathf.Max(1, worldHeight);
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

            Root = new VisualElement(); Root.AddToClassList("ec-mappick");
            Root.style.width = displayW + 4; Root.style.height = displayH + 4;
            image = new VisualElement { pickingMode = PickingMode.Ignore }; image.AddToClassList("ec-mappick-img");
            image.style.width = displayW; image.style.height = displayH;
            image.style.backgroundImage = new StyleBackground(texture);
            labels = new VisualElement { pickingMode = PickingMode.Ignore }; labels.AddToClassList("ec-mappick-labels");
            Root.Add(image); Root.Add(labels);

            ShowAll();
            Root.RegisterCallback<PointerDownEvent>(OnDown);
            Root.RegisterCallback<PointerMoveEvent>(OnMove);
            Root.RegisterCallback<PointerUpEvent>(OnUp);
            Root.RegisterCallback<PointerLeaveEvent>(_ => { pressed = false; Hover?.Invoke(-1); });
            Root.RegisterCallback<WheelEvent>(OnWheel);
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
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue; int n = 0;
            foreach (int t in tiles)
            {
                if (t < 0) continue;
                float x = t % worldW, y = t / worldW;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); n++;
            }
            if (n == 0) { ShowAll(); return; }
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

        void ScheduleTrailingRedraw()
        {
            if (trailingScheduled) return;
            trailingScheduled = true;
            Root.schedule.Execute(() =>
            {
                trailingScheduled = false;
                if (Root.panel != null) RedrawInternal(true);
            }).ExecuteLater(460);
        }

        void RefreshWorldSnapshot(bool useSub, float macroCell)
        {
            int worldCount = worldW * worldH;
            if (worldKeySnap.Length != worldCount)
            {
                worldWaterSnap = new bool[worldCount];
                worldKeySnap = new int[worldCount];
                worldSubSnap = new int[worldCount];
                worldProvOwner = new int[worldCount];
                snapDataRevision = int.MinValue;
            }

            if (DataRevision >= 0 && snapDataRevision == DataRevision) return;
            snapDataRevision = DataRevision;

            // Snapshot delegates on the main thread once so Parallel.For pixel passes are 100% lock-free & thread-safe.
            var provSubWinner = new Dictionary<int, int>();
            var provConflict = new HashSet<int>();

            for (int t = 0; t < worldCount; t++)
            {
                bool water = IsWater != null && IsWater(t);
                worldWaterSnap[t] = water;
                if (water)
                {
                    worldKeySnap[t] = -2;
                    worldSubSnap[t] = -2;
                    continue;
                }
                if (useSub)
                {
                    int sub = SubKeyAt(t);
                    int key = sub >= 0 ? KeyFromSubKey(sub) : KeyAt(t);
                    if (sub < 0 && key >= 0) sub = 100000 + key;
                    worldSubSnap[t] = sub;
                    worldKeySnap[t] = key;
                }
                else
                {
                    int key = KeyAt(t);
                    worldKeySnap[t] = key;
                    worldSubSnap[t] = key;
                }
            }

            // Early-settlement rounded footprint: when a newly founded city holds <= 4 tiles (Year 1),
            // give it a small circular 2-tile seed on unclaimed land (without Voronoi facet clipping) so B-spline + noise
            // turns early settlements into smooth organic droplets, while multi-tile cities use their exact organic tiles!
            var subCounts = new Dictionary<int, int>();
            for (int t = 0; t < worldCount; t++)
            {
                int s = worldSubSnap[t];
                if (s >= 0) { subCounts.TryGetValue(s, out int cnt); subCounts[s] = cnt + 1; }
            }

            int seedRad = worldW >= 400 ? 2 : 1;
            Array.Copy(worldSubSnap, worldProvOwner, worldCount);
            for (int y = 0; y < worldH; y++)
            {
                for (int x = 0; x < worldW; x++)
                {
                    int t = y * worldW + x;
                    if (worldWaterSnap[t] || worldSubSnap[t] >= 0) continue;
                    int bestSub = -1;
                    int bestDistSq = int.MaxValue;
                    for (int dy = -seedRad; dy <= seedRad; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= worldH) continue;
                        for (int dx = -seedRad; dx <= seedRad; dx++)
                        {
                            int d2 = dx * dx + dy * dy;
                            if (d2 > seedRad * seedRad + 1 || d2 >= bestDistSq) continue;
                            int nx = ((x + dx) % worldW + worldW) % worldW;
                            int nt = ny * worldW + nx;
                            int nSub = worldSubSnap[nt];
                            if (nSub < 0) continue;
                            if (subCounts.TryGetValue(nSub, out int sc) && sc > 4) continue;
                            bestDistSq = d2;
                            bestSub = nSub;
                        }
                    }
                    if (bestSub >= 0) worldProvOwner[t] = bestSub;
                }
            }
        }

        void RedrawInternal(bool force)
        {
            if (KeyAt == null || LookOf == null) return;

            bool viewChanged = !hasDrawn
                || Mathf.Abs(x0 - drawnX0) > 1e-4f
                || Mathf.Abs(y0 - drawnY0) > 1e-4f
                || Mathf.Abs(rw - drawnRw) > 1e-4f
                || Mathf.Abs(rh - drawnRh) > 1e-4f;

            float now = Time.realtimeSinceStartup;
            if (!force && !viewChanged && DataRevision >= 0)
            {
                if (DataRevision == drawnDataRevision) return;
                if (now - lastDataDrawTime < DataDebounceSeconds)
                {
                    ScheduleTrailingRedraw();
                    return;
                }
            }

            hasDrawn = true;
            drawnX0 = x0; drawnY0 = y0; drawnRw = rw; drawnRh = rh;
            if (DataRevision != drawnDataRevision || lastDataDrawTime < 0f) lastDataDrawTime = now;
            drawnDataRevision = DataRevision;

            bool useSub = SubKeyAt != null && KeyFromSubKey != null;
            float macroScale = Mathf.Max(5f, worldW / 44f);
            RefreshWorldSnapshot(useSub, macroScale);

            // Pre-evaluate Look palettes for all keys present in the snapshot on the main thread.
            var looks = new Dictionary<int, Look>();
            var fills = new Dictionary<int, Color32>();
            var borders = new Dictionary<int, Color32>();
            var innerBorders = new Dictionary<int, Color32>();

            Look LookFor(int key)
            {
                if (!looks.TryGetValue(key, out var l))
                {
                    looks[key] = l = LookOf(key);
                    Color32 baseFill = HarmonizeColors ? LerpColor(l.Fill, ParchmentTint, 0.08f) : l.Fill;
                    fills[key] = baseFill;
                    borders[key] = l.Edge == Edge.White ? WhiteEdge
                        : l.Edge == Edge.Gold ? GoldEdge
                        : LerpColor(baseFill, DarkInk, 0.65f);
                    innerBorders[key] = LerpColor(baseFill, DarkInk, 0.18f);
                }
                return l;
            }

            // Build fast array lookup tables for Parallel.For.
            int maxKey = -1, maxSub = -1;
            int worldCount = worldW * worldH;
            for (int t = 0; t < worldCount; t++)
            {
                int k = worldKeySnap[t];
                if (k > maxKey) maxKey = k;
                int s = worldProvOwner[t];
                if (s >= 100000)
                {
                    int rk = s - 100000;
                    if (rk > maxKey) maxKey = rk;
                }
                else if (s > maxSub)
                {
                    maxSub = s;
                }
            }
            if (useSub)
            {
                for (int s = 0; s <= maxSub; s++)
                {
                    int rk = KeyFromSubKey(s);
                    if (rk > maxKey) maxKey = rk;
                }
            }
            int[] subToKeyTable = useSub ? new int[Mathf.Max(0, maxSub + 1)] : Array.Empty<int>();
            for (int s = 0; s < subToKeyTable.Length; s++) subToKeyTable[s] = KeyFromSubKey(s);

            Color32[] fillTable = new Color32[Mathf.Max(0, maxKey + 1)];
            Color32[] borderTable = new Color32[Mathf.Max(0, maxKey + 1)];
            Color32[] innerTable = new Color32[Mathf.Max(0, maxKey + 1)];
            for (int k = 0; k <= maxKey; k++)
            {
                LookFor(k);
                fillTable[k] = fills[k];
                borderTable[k] = borders[k];
                innerTable[k] = innerBorders[k];
            }

            bool[] waterSnap = worldWaterSnap;
            int[] provSubSnap = worldProvOwner;
            int[] keySnap = worldKeySnap;
            int wW = worldW, wH = worldH, texW = tw, texH = th;
            float vx0 = x0, vy0 = y0, vrw = rw, vrh = rh;

            // Pass 1 (Parallel): Smooth quadratic B-spline coastlines, SmoothBorders territory ownership, and Voronoi provinces.
            Parallel.For(0, texH, j =>
            {
                Span<int> candIds = stackalloc int[9];
                Span<float> candWeights = stackalloc float[9];

                float wy = Mathf.Clamp(vy0 + (j + 0.5f) * vrh / texH, 0.001f, wH - 0.001f);
                int zy = Mathf.FloorToInt(wy);
                float ty = wy - (zy + 0.5f);
                float ay0 = 0.5f * (0.5f - ty) * (0.5f - ty), ay1 = 0.75f - ty * ty, ay2 = 0.5f * (0.5f + ty) * (0.5f + ty);
                int row = j * texW;

                for (int i = 0; i < texW; i++)
                {
                    int k = row + i;
                    float wx = vx0 + (i + 0.5f) * vrw / texW;
                    int zx = Mathf.FloorToInt(wx);
                    float tx = wx - (zx + 0.5f);
                    float ax0 = 0.5f * (0.5f - tx) * (0.5f - tx), ax1 = 0.75f - tx * tx, ax2 = 0.5f * (0.5f + tx) * (0.5f + tx);

                    float landW = 0f;
                    int count = 0;

                    for (int dj = -1; dj <= 1; dj++)
                    {
                        int ny = Mathf.Clamp(zy + dj, 0, wH - 1);
                        float wyWeight = dj < 0 ? ay0 : dj == 0 ? ay1 : ay2;
                        for (int di = -1; di <= 1; di++)
                        {
                            int nx = ((zx + di) % wW + wW) % wW;
                            int tile = ny * wW + nx;
                            if (waterSnap[tile]) continue;
                            float w = wyWeight * (di < 0 ? ax0 : di == 0 ? ax1 : ax2);
                            landW += w;
                            int id = useSub ? provSubSnap[tile] : (provSubSnap[tile] >= 0 ? provSubSnap[tile] : keySnap[tile]);
                            int idx = 0;
                            while (idx < count && candIds[idx] != id) idx++;
                            if (idx == count)
                            {
                                candIds[count] = id;
                                candWeights[count] = 0f;
                                count++;
                            }
                            candWeights[idx] += w;
                        }
                    }

                    float canonWx = wx - Mathf.Floor(wx / wW) * wW;
                    float coastScore = landW + 0.08f * (BorderNoise(canonWx, wy, 131071) - 0.5f);
                    if (count == 0 || coastScore < 0.45f)
                    {
                        keys[k] = -2;
                        subKeys[k] = -2;
                        macroZones[k] = -1;
                        pixels[k] = LerpColor(SeaDeep, SeaShallow, Mathf.Clamp01(landW * 2.4f));
                        continue;
                    }

                    int chosen = candIds[0];
                    if (count > 1)
                    {
                        float bestScore = float.MinValue;
                        for (int c = 0; c < count; c++)
                        {
                            int cid = candIds[c];
                            float normW = candWeights[c] / Mathf.Max(1e-4f, landW);
                            float n = BorderNoise(canonWx, wy, cid * 7919 + 17);
                            float score = normW + (cid >= 0 ? 0.08f : 0f) + BorderNoiseAmp * (n - 0.5f);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                chosen = cid;
                            }
                        }
                    }

                    int finalKey;
                    if (chosen < 0) finalKey = -1;
                    else if (chosen >= 100000) finalKey = chosen - 100000;
                    else if (useSub) finalKey = chosen < subToKeyTable.Length ? subToKeyTable[chosen] : -1;
                    else finalKey = chosen;

                    keys[k] = finalKey;
                    subKeys[k] = chosen;

                    if (finalKey < 0 || finalKey >= fillTable.Length)
                    {
                        keys[k] = -1;
                        macroZones[k] = SampleMacroZone(canonWx, wy, macroScale, wW);
                        pixels[k] = WildLand;
                    }
                    else
                    {
                        macroZones[k] = -1;
                        pixels[k] = fillTable[finalKey];
                    }
                }
            });

            // Pass 2 (Parallel): Crisp realm-tinted outer borders (1.5px at 2x supersample), subtle internal city
            // borders, and organic Voronoi province lines on unclaimed cream land.
            int borderRadius = superScale; // 2 texels at 2x supersample = crisp ~1.2px display stroke
            Color32[] baseSnapshot = (Color32[])pixels.Clone();
            Parallel.For(0, texH, j =>
            {
                int row = j * texW;
                for (int i = 0; i < texW; i++)
                {
                    int k = row + i, key = keys[k];
                    if (key == -2) continue;

                    if (key < 0)
                    {
                        int mz = macroZones[k];
                        bool meshEdge = (i + 1 < texW && keys[k + 1] == -1 && macroZones[k + 1] != mz)
                                     || (j + 1 < texH && keys[k + texW] == -1 && macroZones[k + texW] != mz);
                        if (meshEdge) pixels[k] = WildMesh;
                        continue;
                    }

                    bool immediateEdge = (i + 1 < texW && keys[k + 1] != key)
                                      || (i > 0 && keys[k - 1] != key)
                                      || (j + 1 < texH && keys[k + texW] != key)
                                      || (j > 0 && keys[k - texW] != key);
                    if (immediateEdge)
                    {
                        pixels[k] = borderTable[key];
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
                            pixels[k] = LerpColor(baseSnapshot[k], borderTable[key], 0.62f);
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
                            pixels[k] = innerTable[key];
                        }
                    }
                }
            });

            // Pass 3: Capital ring markers (◎) + debounced collision-free country nameplates.
            PlaceCapitalsAndLabels(LookFor);

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
        }

        void PlaceCapitalsAndLabels(Func<int, Look> lookFor)
        {
            int stepX = Mathf.Max(1, tw / gw), stepY = Mathf.Max(1, th / gh);
            var counts = new Dictionary<int, int>();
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

            // Stamp golden capital rings (◎) onto texture pixels for major/imperial or active realms (like 梁朝 in Fig 2).
            int largestCount = 0;
            foreach (var kv in counts) if (kv.Value > largestCount) largestCount = kv.Value;
            foreach (var kv in counts)
            {
                var look = lookFor(kv.Key);
                bool showCap = look.Edge == Edge.Gold || (kv.Value >= 48 && kv.Value >= largestCount * 0.45f);
                if (!showCap || look.CapitalTilePlusOne <= 0) continue;
                int capTile = look.CapitalTilePlusOne - 1;
                float capWx = (capTile % worldW) + 0.5f;
                float capWy = (capTile / worldW) + 0.5f;
                if (TryWorldToDisplay(capWx, capWy, out float cdx, out float cdy))
                    StampCapitalRing(cdx * superScale, cdy * superScale);
            }

            var sumXY = new Dictionary<int, (float sx, float sy, float sw)>();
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

            var bestPole = new Dictionary<int, (int gx, int gy, int dist, float score)>();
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
                        bestPole[key] = (gx, gy, d, score);
                }
            }

            var order = new List<KeyValuePair<int, int>>(counts);
            order.Sort((a, b) =>
            {
                var la = lookFor(a.Key); var lb = lookFor(b.Key);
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

            foreach (var kv in order)
            {
                if (usedLabels >= 16) break;
                int key = kv.Key, gCount = kv.Value;
                var look = lookFor(key);
                if (gCount < 2 && look.Edge == Edge.Plain) continue;
                string text = look.Label;
                if (string.IsNullOrEmpty(text) || !bestPole.TryGetValue(key, out var pole)) continue;

                // Display-space coordinates (0..displayW, 0..displayH bottom-up for candDy).
                float candDx = (pole.gx + 0.5f) / gw * displayW;
                float candDy = (pole.gy + 0.5f) / gh * displayH;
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
                if ((gCount >= 12 || look.Edge == Edge.Gold) && look.CapitalTilePlusOne > 0)
                {
                    int capTile = look.CapitalTilePlusOne - 1;
                    if (TryWorldToDisplay((capTile % worldW) + 0.5f, (capTile / worldW) + 0.5f, out float capDx, out float capDy))
                    {
                        float capCy = displayH - capDy;
                        if (Mathf.Abs(baseCx - capDx) < 18f && Mathf.Abs(baseCy - capCy) < 10f)
                            baseCy = capCy + 11f <= displayH - 9f ? capCy + 11f : capCy - 11f;
                    }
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

        void StampCapitalRing(float cpx, float cpy)
        {
            float scale = superScale;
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

        static int SampleMacroZone(float wx, float wy, float cellSize, int worldW)
        {
            // Jittered 2D Voronoi (Worley) cells with wrapped X give organic curved polygonal land provinces (like Fig 2).
            int cols = Mathf.Max(4, Mathf.RoundToInt(worldW / cellSize));
            float cellW = (float)worldW / cols;
            float fx = wx / cellW, fy = wy / cellW;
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
                    int cx = ((bx + di) % cols + cols) % cols;
                    float jx = 0.16f + 0.68f * Hash01(cx, cy, 4177);
                    float jy = 0.16f + 0.68f * Hash01(cx, cy, 8831);
                    float dx = (di + jx) - (lx + warpX);
                    float dy = (dj + jy) - (ly + warpY);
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
            pressed = true; dragged = false; pressAt = lastAt = e.localPosition;
            Root.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (pressed)
            {
                Vector2 p = e.localPosition;
                if (!dragged && (p - pressAt).sqrMagnitude > 9f) dragged = true;
                if (dragged)
                {
                    Vector2 d = p - lastAt; lastAt = p;
                    x0 -= d.x * rw / displayW;
                    y0 = Mathf.Clamp(y0 + d.y * rh / displayH, 0, Mathf.Max(0, worldH - rh));
                    if (Time.frameCount != lastDragRedrawFrame)
                    {
                        lastDragRedrawFrame = Time.frameCount;
                        RedrawInternal(true);
                    }
                    else
                    {
                        ScheduleTrailingRedraw();
                    }
                }
                return;
            }
            Hover?.Invoke(KeyUnder(e.localPosition));
        }

        void OnUp(PointerUpEvent e)
        {
            if (!pressed) return;
            pressed = false;
            if (Root.HasPointerCapture(e.pointerId)) Root.ReleasePointer(e.pointerId);
            if (dragged)
            {
                RedrawInternal(true);
                return;
            }
            int key = KeyUnder(e.localPosition);
            if (key >= 0 && LookOf != null && LookOf(key).Clickable) Pick?.Invoke(key);
            e.StopPropagation();
        }

        void OnWheel(WheelEvent e)
        {
            float f = e.delta.y > 0 ? 1.25f : .8f;
            float px = Mathf.Clamp(e.localMousePosition.x - 2f, 0f, displayW);
            float py = Mathf.Clamp(displayH - (e.localMousePosition.y - 2f), 0f, displayH);
            float cx = x0 + px * rw / displayW, cy = y0 + py * rh / displayH;
            float nw = Mathf.Clamp(rw * f, Mathf.Min(worldW, 16f), worldW), nh = nw * displayH / displayW;
            if (nh > worldH) { nh = worldH; nw = nh * displayW / displayH; }
            x0 = cx - (cx - x0) * nw / rw;
            y0 = Mathf.Clamp(cy - (cy - y0) * nh / rh, 0, Mathf.Max(0, worldH - nh));
            rw = nw; rh = nh;
            RedrawInternal(true);
            e.StopPropagation();
        }
    }
}
