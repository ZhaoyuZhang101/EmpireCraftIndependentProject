using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    // The atlas' existing indexed wash accepts geographic districts as well as city districts.
    // Dense render slots keep retired, durable province identifiers out of GPU allocation sizes.
    // On the pre-made Earth preset, a dedicated 8192x4096 global RG16 province texture (67 MB,
    // CK3 Eurasia + EU5 Rest-of-World + Polar) supplies exact polygon boundaries and sub-pixel CPU picking,
    // with micro-provinces adjacency-merged along genuine edges (zero coarse square tile fallbacks).
    internal sealed class ParchmentProvinceSurface : IDisposable
    {
        struct Rg8 { public byte R, G; }

        readonly WorldData world;
        readonly NaturalProvinceMap provinces;
        readonly Dictionary<int, int> slots = new Dictionary<int, int>();
        readonly List<int> ids = new List<int> { 0 };
        readonly List<int> paletteIndex = new List<int> { -1 };
        readonly HashSet<int> impassableProvinces = new HashSet<int>();
        readonly HashSet<int> dirtyChunks = new HashSet<int>();
        readonly Stack<int> freeSlots = new Stack<int>();
        readonly HashSet<int> recolored = new HashSet<int>();
        readonly Texture2D districts;
        readonly EarthProvinceTemplate earthTemplate;
        Texture2D colors, patch, earthCk3Crop, earthLocToSlot;
        Texture2D earthDivisionColors, earthDivisionLocLut;
        readonly Texture2D[] cachedDivColors = new Texture2D[5];
        readonly Texture2D[] cachedDivLuts = new Texture2D[5];
        readonly ushort[][] cachedDivLocToSlot = new ushort[5][];
        readonly int[] cachedDivCounts = new int[5];
        EarthDivisionLevel builtDivisionLevel = EarthDivisionLevel.Province;
        int builtDivisionRevision = -1;
        int builtDivisionColorCount;
        ushort[] earthDivisionLocToSlotCpu;
        ushort[] earthDivisionDynamicLocToSlotCpu;
        ushort[] earthCropSlots;
        ushort[] earthLocToSlotCpu;
        bool earthLocRasterUploaded;
        long observedRevision;
        bool rebuild;
        int publishedColors;
        EmpireWorld adminWorld;
        int adminRevision=-1;
        readonly Dictionary<int,int> districtInk=new();
        Color[] naturalColors=Array.Empty<Color>();

        const int EarthLocLutWidth = 256;

        internal Texture2D Districts => districts;
        internal Texture2D Colors => colors;
        internal Texture2D EarthCk3Crop => earthCk3Crop;
        internal Texture2D EarthLocToSlot => earthLocToSlot;
        internal bool HasEarthShape => earthCk3Crop != null && earthTemplate != null;
        internal bool HasEarthLocations => earthTemplate != null && earthTemplate.HasLocations && earthLocToSlot != null;
        internal bool HasEarthDivisions => HasEarthLocations && earthTemplate.HasDivisions;
        internal Vector4 EarthCk3Bounds => earthTemplate == null
            ? Vector4.zero
            : new Vector4(
                earthTemplate.CropX0 / (float)earthTemplate.FullWidth,
                earthTemplate.CropY0 / (float)earthTemplate.FullHeight,
                earthTemplate.CropWidth / (float)earthTemplate.FullWidth,
                earthTemplate.CropHeight / (float)earthTemplate.FullHeight);
        internal Vector4 EarthCk3Size => earthTemplate == null
            ? Vector4.zero
            : new Vector4(
                earthTemplate.CropWidth,
                earthTemplate.CropHeight,
                1f / earthTemplate.CropWidth,
                1f / earthTemplate.CropHeight);
        internal Vector4 EarthLocMeta(float subBorderAlpha) => HasEarthLocations
            ? new Vector4(earthTemplate.LocationCount, 1f, EarthLocLutWidth, subBorderAlpha)
            : Vector4.zero;
        internal int ColorCount => ids.Count;
        internal int ProvinceIdOfSlot(int slot) => (uint)slot < (uint)ids.Count ? ids[slot] : 0;
        internal bool Matches(WorldData source) => world == source && provinces == source.NaturalProvinces;

        internal ParchmentProvinceSurface(WorldData source)
        {
            world = source;
            provinces = source.NaturalProvinces;
            districts = NewTexture(world.Width, world.Height, TextureFormat.RGBA32, "Atlas natural provinces");
            if (world.Preset == TerrainPreset.Earth)
            {
                var tpl = EarthProvinceTemplate.TryGetDefault();
                if (tpl != null && SystemInfo.maxTextureSize >= Math.Max(tpl.CropWidth, tpl.CropHeight))
                    earthTemplate = tpl;
            }
            rebuild = true;
        }

        static Texture2D NewTexture(int width, int height, TextureFormat format, string name) =>
            new Texture2D(width, height, format, false, true)
            { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };

        internal void RecordEdit()
        {
            if (observedRevision == provinces.Revision || rebuild) return;
            if (observedRevision + 1 != provinces.Revision || earthTemplate != null) rebuild = true;
            else
            {
                var changed = provinces.LastChangedTiles;
                var existing = districts.GetPixelData<Color32>(0);
                for (int i = 0; i < changed.Count; i++)
                {
                    int tile = changed[i];
                    var rgba = existing[tile];
                    int oldSlot = rgba.r | rgba.g << 8 | rgba.b << 16 | rgba.a << 24;
                    if (oldSlot > 0)
                    {
                        int oldId = ids[oldSlot];
                        if (oldId > 0 && provinces.TilesOf(oldId).Count == 0 && slots.Remove(oldId))
                        {
                            ids[oldSlot] = 0;
                            if (oldSlot < paletteIndex.Count) paletteIndex[oldSlot] = -1;
                            freeSlots.Push(oldSlot);
                        }
                    }
                    dirtyChunks.Add(tile / world.Width / WorldData.ChunkSide * world.ChunkWidth
                        + tile % world.Width / WorldData.ChunkSide);
                }
            }
            observedRevision = provinces.Revision;
        }

        internal bool Publish(EmpireWorld core=null)
        {
            RecordEdit();
            if (core?.Map!=world || !core.SyncProvinceNames) core=null;
            int revision=core?.TerritoryRevision ?? -1;
            if (!rebuild && dirtyChunks.Count==0)
            {
                if (core==adminWorld && revision==adminRevision) return false;
                return PublishDistrictInk(core,revision,false);
            }
            if (rebuild)
            {
                slots.Clear();
                ids.Clear(); ids.Add(0);
                paletteIndex.Clear(); paletteIndex.Add(-1);
                impassableProvinces.Clear();
                freeSlots.Clear();
                recolored.Clear();
                publishedColors = 0;

                var pixels = districts.GetPixelData<Color32>(0);
                for (int i = 0; i < world.Count; i++) pixels[i] = Pixel(i);
                districts.Apply(false, false);

                if (earthTemplate != null)
                    PublishEarthCk3Crop();

                observedRevision = provinces.Revision;
                rebuild = false;
            }
            else
            {
                const int side = WorldData.ChunkSide;
                bool copy = (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0;
                if (copy && !patch) patch = NewTexture(side, side, TextureFormat.RGBA32, "Atlas province edit");
                foreach (int chunk in dirtyChunks)
                {
                    int left = chunk % world.ChunkWidth * side, bottom = chunk / world.ChunkWidth * side;
                    int width = Math.Min(side, world.Width - left), height = Math.Min(side, world.Height - bottom);
                    var pixels = districts.GetPixelData<Color32>(0);
                    var block = copy ? patch.GetPixelData<Color32>(0) : default;
                    for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int tile = (bottom + y) * world.Width + left + x;
                        var ink = Pixel(tile);
                        pixels[tile] = ink;
                        if (copy) block[y * side + x] = ink;
                    }
                    if (copy)
                    {
                        patch.Apply(false, false);
                        Graphics.CopyTexture(patch, 0, 0, 0, 0, width, height, districts, 0, 0, left, bottom);
                    }
                }
                if (!copy) districts.Apply(false, false);
            }
            dirtyChunks.Clear();
            UpdatePalette();
            return PublishDistrictInk(core,revision,true);
        }

        // Keep the fine-grained picking raster unchanged. The palette alpha
        // already supplies the border category, so there is no new sampler
        // and a territorial edit never uploads the whole geographic texture.
        bool PublishDistrictInk(EmpireWorld core,int revision,bool geometry)
        {
            adminWorld=core;
            adminRevision=revision;
            var ink=colors.GetPixelData<Color>(0);
            bool changed=geometry || districtInk.Count>0;
            foreach(var kv in districtInk)
                if ((uint)kv.Key<(uint)ids.Count) ink[kv.Key]=naturalColors[kv.Key];
            districtInk.Clear();
            if (core!=null)
            {
                foreach(var city in core.Cities)
                {
                    if (!city.Alive || city.Realm?.Alive!=true ||
                        !slots.TryGetValue(provinces.ProvinceAt(city.Tile),out int root)) continue;
                    foreach(int tile in city.Tiles)
                    {
                        if (!slots.TryGetValue(provinces.ProvinceAt(tile),out int child) || child==root ||
                            districtInk.ContainsKey(child)) continue;
                        districtInk[child]=root;
                        ink[child]=naturalColors[root];
                        changed=true;
                    }
                }
            }
            if (changed) colors.Apply(false,false);
            return changed;
        }

        void PublishEarthCk3Crop()
        {
            var tpl = earthTemplate;
            int fw = tpl.FullWidth, fh = tpl.FullHeight;
            int cx0 = tpl.CropX0, cy0 = tpl.CropY0, cw = tpl.CropWidth, ch = tpl.CropHeight;
            int w = world.Width, h = world.Height;
            bool useDuchies = tpl.UseDuchiesForWidth(w);
            int maxTplId = useDuchies ? tpl.TotalDuchyIds : tpl.TotalCountyIds;

            // 1) Map every live NaturalProvince ID on Earth -> its CK3 template ID.
            var tplToPid = new int[maxTplId + 1];
            var tplBestSize = new int[maxTplId + 1];
            var pidToTpl = new Dictionary<int, ushort>(ids.Count);
            for (int s = 1; s < ids.Count; s++)
            {
                int pid = ids[s];
                if (pid <= 0) continue;
                ushort tplId = tpl.ResolveForProvince(provinces, w, h, pid, out bool impass);
                if (tplId == 0 || tplId > maxTplId) continue;
                pidToTpl[pid] = tplId;
                if (impass) impassableProvinces.Add(pid);
                int tileCount = provinces.TilesOf(pid).Count;
                if (tileCount > tplBestSize[tplId] || (tileCount == tplBestSize[tplId] && (tplToPid[tplId] == 0 || pid < tplToPid[tplId])))
                {
                    tplBestSize[tplId] = tileCount;
                    tplToPid[tplId] = pid;
                }
            }

            // 2) Decode the 8192x4096 Earth raster.
            //    For 2-tier ECP3 templates (EU5 Locations -> Provinces -> Areas), decode raw 16-bit Location IDs ONCE
            //    into earthCropSlots and upload to earthCk3Crop (RG16, 67 MB), then publish only a tiny 64 KB
            //    earthLocToSlot LUT mapping each locId -> live outer Province render slot!
            if (tpl.HasLocations)
            {
                if (earthCropSlots == null || earthCropSlots.Length != cw * ch)
                {
                    earthCropSlots = new ushort[cw * ch];
                    earthLocRasterUploaded = false;
                }
                if (!earthCk3Crop || earthCk3Crop.width != cw || earthCk3Crop.height != ch)
                {
                    if (earthCk3Crop) Object.Destroy(earthCk3Crop);
                    earthCk3Crop = NewTexture(cw, ch, TextureFormat.RG16, "Atlas Earth 8K location map");
                    earthLocRasterUploaded = false;
                }
                if (!earthLocRasterUploaded)
                {
                    tpl.DecodeLocationCrop(earthCropSlots);
                    var shapePixels = earthCk3Crop.GetPixelData<Rg8>(0);
                    int total = cw * ch;
                    for (int i = 0; i < total; i++)
                    {
                        ushort lid = earthCropSlots[i];
                        shapePixels[i] = new Rg8 { R = (byte)lid, G = (byte)(lid >> 8) };
                    }
                    earthCk3Crop.Apply(false, false);
                    earthLocRasterUploaded = true;
                }

                // Adjacency-merge unmapped micro-provinces using province IDs projected from the raw location raster.
                int playableLimit = useDuchies ? tpl.DuchyCount : tpl.CountyCount;
                bool wrapX = cw == fw;
                var unmappedEdges = new Dictionary<ushort, Dictionary<ushort, int>>();
                int totalLocIds = tpl.TotalLocationIds;
                var locToProvCache = new ushort[totalLocIds + 1];
                for (int lid = 1; lid <= totalLocIds; lid++)
                    locToProvCache[lid] = tpl.LocationToProvince((ushort)lid, useDuchies);

                bool anyMissing = false;
                for (int p = 1; p <= maxTplId; p++)
                    if (tplToPid[p] == 0) { anyMissing = true; break; }

                if (anyMissing)
                {
                    for (int ly = 0; ly < ch; ly++)
                    {
                        int row = ly * cw;
                        for (int lx = 0; lx < cw; lx++)
                        {
                            ushort la = earthCropSlots[row + lx];
                            if (la == 0 || la > totalLocIds) continue;
                            ushort a = locToProvCache[la];
                            if (a == 0 || a > maxTplId) continue;
                            bool aMissing = tplToPid[a] == 0;
                            int nx = lx + 1 < cw ? lx + 1 : (wrapX ? 0 : -1);
                            if (nx >= 0)
                            {
                                ushort lb = earthCropSlots[row + nx];
                                if (lb > 0 && lb <= totalLocIds && lb != la)
                                {
                                    ushort b = locToProvCache[lb];
                                    if (b > 0 && b <= maxTplId && b != a)
                                    {
                                        if (aMissing) RecordEdge(a, b);
                                        if (tplToPid[b] == 0) RecordEdge(b, a);
                                    }
                                }
                            }
                            if (ly + 1 < ch)
                            {
                                ushort lb = earthCropSlots[row + cw + lx];
                                if (lb > 0 && lb <= totalLocIds && lb != la)
                                {
                                    ushort b = locToProvCache[lb];
                                    if (b > 0 && b <= maxTplId && b != a)
                                    {
                                        if (aMissing) RecordEdge(a, b);
                                        if (tplToPid[b] == 0) RecordEdge(b, a);
                                    }
                                }
                            }
                        }
                    }
                    void RecordEdge(ushort from, ushort to)
                    {
                        if (!unmappedEdges.TryGetValue(from, out var map))
                            unmappedEdges[from] = map = new Dictionary<ushort, int>();
                        map.TryGetValue(to, out int cnt);
                        map[to] = cnt + 1;
                    }
                    for (int pass = 0; pass < 8 && unmappedEdges.Count > 0; pass++)
                    {
                        var resolved = new List<(ushort tpl, int pid)>();
                        foreach (var pair in unmappedEdges)
                        {
                            bool fromPlayable = pair.Key <= playableLimit;
                            int bestSamePid = 0, bestSameCnt = 0;
                            int bestAnyPid = 0, bestAnyCnt = 0;
                            foreach (var nb in pair.Value)
                            {
                                int npid = tplToPid[nb.Key];
                                if (npid <= 0) continue;
                                bool nbPlayable = nb.Key <= playableLimit;
                                if (nbPlayable == fromPlayable && (nb.Value > bestSameCnt || (nb.Value == bestSameCnt && npid < bestSamePid)))
                                {
                                    bestSameCnt = nb.Value;
                                    bestSamePid = npid;
                                }
                                if (nb.Value > bestAnyCnt || (nb.Value == bestAnyCnt && npid < bestAnyPid))
                                {
                                    bestAnyCnt = nb.Value;
                                    bestAnyPid = npid;
                                }
                            }
                            int bestPid = bestSamePid > 0 ? bestSamePid : bestAnyPid;
                            if (bestPid > 0) resolved.Add((pair.Key, bestPid));
                        }
                        if (resolved.Count == 0) break;
                        for (int i = 0; i < resolved.Count; i++)
                        {
                            tplToPid[resolved[i].tpl] = resolved[i].pid;
                            unmappedEdges.Remove(resolved[i].tpl);
                        }
                    }
                }

                // Upload tiny 256x128 RG16 LUT (64 KB) mapping every locId -> outer Province render slot!
                int lutRows = Mathf.NextPowerOfTwo(Math.Max(1, (totalLocIds + 1 + EarthLocLutWidth - 1) / EarthLocLutWidth));
                if (!earthLocToSlot || earthLocToSlot.width != EarthLocLutWidth || earthLocToSlot.height != lutRows)
                {
                    if (earthLocToSlot) Object.Destroy(earthLocToSlot);
                    earthLocToSlot = NewTexture(EarthLocLutWidth, lutRows, TextureFormat.RG16, "Atlas Earth location-to-slot LUT");
                }
                if (earthLocToSlotCpu == null || earthLocToSlotCpu.Length != totalLocIds + 1)
                    earthLocToSlotCpu = new ushort[totalLocIds + 1];

                var tplToSlot = new ushort[maxTplId + 1];
                for (int p = 1; p <= maxTplId; p++)
                {
                    int pid = tplToPid[p];
                    if (pid <= 0) continue;
                    int slot = SlotForProvince(pid);
                    if (slot > 0 && slot <= ushort.MaxValue) tplToSlot[p] = (ushort)slot;
                }

                var lutPixels = earthLocToSlot.GetPixelData<Rg8>(0);
                lutPixels[0] = default;
                earthLocToSlotCpu[0] = 0;
                for (int lid = 1; lid <= totalLocIds; lid++)
                {
                    ushort p = locToProvCache[lid];
                    ushort s16 = (p > 0 && p <= maxTplId) ? tplToSlot[p] : (ushort)0;
                    earthLocToSlotCpu[lid] = s16;
                    lutPixels[lid] = new Rg8 { R = (byte)s16, G = (byte)(s16 >> 8) };
                }
                earthLocToSlot.Apply(false, false);
                return;
            }

            // Legacy V1/V2 single-tier path (stores render slot directly in earthCk3Crop).
            var cropTpl = new ushort[cw * ch];
            tpl.DecodeCrop(cropTpl, useDuchies);

            // 3) Adjacency-merge ANY micro-province/micro-island whose template ID didn't survive at coarse
            //    world width (e.g. Earth1024/Earth512) into its most-bordering surviving neighbor!
            //    Playable provinces strongly prefer merging into playable neighbors (keeping narrow Sahara/Amazon/
            //    Siberia corridors playable rather than swallowed by adjacent wasteland), and vice versa.
            int legacyPlayableLimit = useDuchies ? tpl.DuchyCount : tpl.CountyCount;
            bool legacyWrapX = cw == fw;
            var legacyUnmappedEdges = new Dictionary<ushort, Dictionary<ushort, int>>();
            for (int ly = 0; ly < ch; ly++)
            {
                int row = ly * cw;
                for (int lx = 0; lx < cw; lx++)
                {
                    ushort a = cropTpl[row + lx];
                    if (a == 0 || a > maxTplId) continue;
                    bool aMissing = tplToPid[a] == 0;
                    int nx = lx + 1 < cw ? lx + 1 : (legacyWrapX ? 0 : -1);
                    if (nx >= 0)
                    {
                        ushort b = cropTpl[row + nx];
                        if (b > 0 && b <= maxTplId && b != a)
                        {
                            if (aMissing) RecordLegacyEdge(a, b);
                            if (tplToPid[b] == 0) RecordLegacyEdge(b, a);
                        }
                    }
                    if (ly + 1 < ch)
                    {
                        ushort b = cropTpl[row + cw + lx];
                        if (b > 0 && b <= maxTplId && b != a)
                        {
                            if (aMissing) RecordLegacyEdge(a, b);
                            if (tplToPid[b] == 0) RecordLegacyEdge(b, a);
                        }
                    }
                }
            }
            void RecordLegacyEdge(ushort from, ushort to)
            {
                if (!legacyUnmappedEdges.TryGetValue(from, out var map))
                    legacyUnmappedEdges[from] = map = new Dictionary<ushort, int>();
                map.TryGetValue(to, out int cnt);
                map[to] = cnt + 1;
            }
            for (int pass = 0; pass < 8 && legacyUnmappedEdges.Count > 0; pass++)
            {
                var resolved = new List<(ushort tpl, int pid)>();
                foreach (var pair in legacyUnmappedEdges)
                {
                    bool fromPlayable = pair.Key <= legacyPlayableLimit;
                    int bestSamePid = 0, bestSameCnt = 0;
                    int bestAnyPid = 0, bestAnyCnt = 0;
                    foreach (var nb in pair.Value)
                    {
                        int npid = tplToPid[nb.Key];
                        if (npid <= 0) continue;
                        bool nbPlayable = nb.Key <= legacyPlayableLimit;
                        if (nbPlayable == fromPlayable && (nb.Value > bestSameCnt || (nb.Value == bestSameCnt && npid < bestSamePid)))
                        {
                            bestSameCnt = nb.Value;
                            bestSamePid = npid;
                        }
                        if (nb.Value > bestAnyCnt || (nb.Value == bestAnyCnt && npid < bestAnyPid))
                        {
                            bestAnyCnt = nb.Value;
                            bestAnyPid = npid;
                        }
                    }
                    int bestPid = bestSamePid > 0 ? bestSamePid : bestAnyPid;
                    if (bestPid > 0) resolved.Add((pair.Key, bestPid));
                }
                if (resolved.Count == 0) break;
                for (int i = 0; i < resolved.Count; i++)
                {
                    tplToPid[resolved[i].tpl] = resolved[i].pid;
                    legacyUnmappedEdges.Remove(resolved[i].tpl);
                }
            }

            // 4) Upload the 8192x4096 RG16 texture (2 bytes/px = 16-bit slot index) and retain ushort[] CPU slots.
            if (!earthCk3Crop || earthCk3Crop.width != cw || earthCk3Crop.height != ch)
            {
                if (earthCk3Crop) Object.Destroy(earthCk3Crop);
                earthCk3Crop = NewTexture(cw, ch, TextureFormat.RG16, "Atlas Earth 8K province map");
            }
            if (earthCropSlots == null || earthCropSlots.Length != cw * ch)
                earthCropSlots = new ushort[cw * ch];

            var legacyTplToSlot = new ushort[maxTplId + 1];
            var tplToRg = new Rg8[maxTplId + 1];
            for (int t = 1; t <= maxTplId; t++)
            {
                int pid = tplToPid[t];
                if (pid <= 0) continue;
                int slot = SlotForProvince(pid);
                if (slot <= 0 || slot > ushort.MaxValue) continue;
                ushort s16 = (ushort)slot;
                legacyTplToSlot[t] = s16;
                tplToRg[t] = new Rg8 { R = (byte)s16, G = (byte)(s16 >> 8) };
            }

            var legacyShapePixels = earthCk3Crop.GetPixelData<Rg8>(0);
            bool edited = provinces.Revision > 1;
            if (!edited)
            {
                int total = cw * ch;
                for (int i = 0; i < total; i++)
                {
                    ushort tid = cropTpl[i];
                    if (tid == 0 || tid > maxTplId)
                    {
                        earthCropSlots[i] = 0;
                        legacyShapePixels[i] = default;
                    }
                    else
                    {
                        earthCropSlots[i] = legacyTplToSlot[tid];
                        legacyShapePixels[i] = tplToRg[tid];
                    }
                }
            }
            else
            {
                for (int ly = 0; ly < ch; ly++)
                {
                    int ty = Math.Min(h - 1, (int)((long)(cy0 + ly) * h / fh));
                    int tileRow = ty * w;
                    int cropRow = ly * cw;
                    for (int lx = 0; lx < cw; lx++)
                    {
                        int i = cropRow + lx;
                        ushort tid = cropTpl[i];
                        if (tid == 0 || tid > maxTplId)
                        {
                            earthCropSlots[i] = 0;
                            legacyShapePixels[i] = default;
                            continue;
                        }
                        int tx = Math.Min(w - 1, (int)((long)(cx0 + lx) * w / fw));
                        int tilePid = provinces.ProvinceAt(tileRow + tx);
                        int pid = tplToPid[tid];
                        if (tilePid > 0 && (!pidToTpl.TryGetValue(tilePid, out ushort tileTpl) || tileTpl != tid))
                            pid = tilePid;
                        int slot = pid > 0 ? SlotForProvince(pid) : 0;
                        ushort s16 = (slot > 0 && slot <= ushort.MaxValue) ? (ushort)slot : (ushort)0;
                        earthCropSlots[i] = s16;
                        legacyShapePixels[i] = s16 > 0 ? new Rg8 { R = (byte)s16, G = (byte)(s16 >> 8) } : default;
                    }
                }
            }
            earthCk3Crop.Apply(false, false);
        }

        internal void EnsureEarthDivisionOverlay(
            EarthDivisionLevel baseLevel, IReadOnlyList<EarthDivisionScope> drillStack, int drillRevision,
            out Texture2D outColors, out int outColorCount, out Texture2D outLocLut)
        {
            bool hasDrill = drillStack != null && drillStack.Count > 0;
            if ((baseLevel == EarthDivisionLevel.Province && !hasDrill) || !HasEarthLocations || earthTemplate == null)
            {
                outColors = colors;
                outColorCount = ids.Count;
                outLocLut = earthLocToSlot;
                return;
            }
            int tierIdx = (int)baseLevel;
            if (!hasDrill && (uint)tierIdx < (uint)cachedDivColors.Length &&
                cachedDivColors[tierIdx] && cachedDivLuts[tierIdx] && cachedDivLocToSlot[tierIdx] != null)
            {
                earthDivisionLocToSlotCpu = cachedDivLocToSlot[tierIdx];
                outColors = cachedDivColors[tierIdx];
                outColorCount = cachedDivCounts[tierIdx];
                outLocLut = cachedDivLuts[tierIdx];
                return;
            }
            if (hasDrill && builtDivisionLevel == baseLevel && builtDivisionRevision == drillRevision &&
                earthDivisionColors && earthDivisionLocLut && earthDivisionDynamicLocToSlotCpu != null)
            {
                earthDivisionLocToSlotCpu = earthDivisionDynamicLocToSlotCpu;
                outColors = earthDivisionColors;
                outColorCount = builtDivisionColorCount;
                outLocLut = earthDivisionLocLut;
                return;
            }

            var tpl = earthTemplate;
            int totalLocs = tpl.TotalLocationIds;
            ushort[] locToSlotCpu;
            if (hasDrill)
            {
                if (earthDivisionDynamicLocToSlotCpu == null || earthDivisionDynamicLocToSlotCpu.Length != totalLocs + 1)
                    earthDivisionDynamicLocToSlotCpu = new ushort[totalLocs + 1];
                else
                    Array.Clear(earthDivisionDynamicLocToSlotCpu, 0, earthDivisionDynamicLocToSlotCpu.Length);
                locToSlotCpu = earthDivisionDynamicLocToSlotCpu;
            }
            else
            {
                locToSlotCpu = new ushort[totalLocs + 1];
            }
            earthDivisionLocToSlotCpu = locToSlotCpu;

            // Pack dense 16-bit render slots for all visible (tier, divId) blocks in this mixed peel view.
            var keyToSlot = new Dictionary<int, ushort>(hasDrill ? 512 : Math.Min(4096, tpl.DivisionTotalCount(baseLevel, false) + 1));
            var slotLevel = new List<EarthDivisionLevel> { baseLevel };
            var slotDivId = new List<ushort> { 0 };
            var slotFocused = new List<bool> { false };
            var slotImpass = new List<bool> { false };
            int playableSlotCount = 0;

            for (int lid = 1; lid <= totalLocs; lid++)
            {
                if (!tpl.ResolveVisibleDivision((ushort)lid, baseLevel, drillStack,
                        out var visLevel, out ushort visId, out bool focused, out bool impass) || visId == 0)
                    continue;
                int key = ((int)visLevel << 18) | (impass ? 0x20000 : 0) | visId;
                if (!keyToSlot.TryGetValue(key, out ushort slot))
                {
                    if (slotDivId.Count >= ushort.MaxValue) continue;
                    slot = (ushort)slotDivId.Count;
                    keyToSlot.Add(key, slot);
                    slotLevel.Add(visLevel);
                    slotDivId.Add(visId);
                    slotFocused.Add(focused);
                    slotImpass.Add(impass);
                    if (!impass) playableSlotCount++;
                }
                locToSlotCpu[lid] = slot;
            }

            int totalSlots = slotDivId.Count - 1;
            int colorCount = totalSlots + 1;

            // Neighbor-avoiding atlas palette coloring across all touching visible blocks (even across mixed peel boundaries!).
            var palIdx = new sbyte[colorCount];
            for (int i = 0; i < palIdx.Length; i++) palIdx[i] = -1;
            if (baseLevel != EarthDivisionLevel.Location && earthCropSlots != null && playableSlotCount <= 6000)
            {
                int cw = tpl.CropWidth, ch = tpl.CropHeight;
                var adj = new HashSet<int>[colorCount];
                int step = (baseLevel == EarthDivisionLevel.Region || baseLevel == EarthDivisionLevel.Subcontinent) && !hasDrill ? 8 : 4;
                for (int y = 0; y < ch; y += step)
                {
                    int row = y * cw;
                    for (int x = 0; x < cw; x += step)
                    {
                        ushort la = earthCropSlots[row + x];
                        if (la == 0 || la > tpl.LocationCount) continue;
                        ushort sa = locToSlotCpu[la];
                        if (sa == 0 || slotImpass[sa]) continue;
                        if (x + step < cw)
                        {
                            ushort lb = earthCropSlots[row + x + step];
                            if (lb > 0 && lb <= tpl.LocationCount && lb != la)
                            {
                                ushort sb = locToSlotCpu[lb];
                                if (sb > 0 && sb != sa && !slotImpass[sb]) Link(sa, sb);
                            }
                        }
                        if (y + step < ch)
                        {
                            ushort lb = earthCropSlots[(y + step) * cw + x];
                            if (lb > 0 && lb <= tpl.LocationCount && lb != la)
                            {
                                ushort sb = locToSlotCpu[lb];
                                if (sb > 0 && sb != sa && !slotImpass[sb]) Link(sa, sb);
                            }
                        }
                    }
                }
                void Link(int a, int b)
                {
                    (adj[a] ??= new HashSet<int>()).Add(b);
                    (adj[b] ??= new HashSet<int>()).Add(a);
                }
                for (int s = 1; s <= totalSlots; s++)
                {
                    if (slotImpass[s]) continue;
                    uint used = 0u;
                    var nbs = adj[s];
                    if (nbs != null)
                        foreach (int nb in nbs)
                            if (palIdx[nb] >= 0) used |= 1u << palIdx[nb];
                    uint h = FMath.Hash((uint)slotDivId[s] ^ ((uint)slotLevel[s] * 0x9e3779b9u) ^ 0x517cc1b7u);
                    int start = (int)(h % (uint)AtlasPalette.Length);
                    int chosen = start;
                    for (int k = 0; k < AtlasPalette.Length; k++)
                    {
                        int cand = (start + k) % AtlasPalette.Length;
                        if ((used & (1u << cand)) == 0u) { chosen = cand; break; }
                    }
                    palIdx[s] = (sbyte)chosen;
                }
            }

            const int colW = 256;
            int colRows = Mathf.NextPowerOfTwo(Math.Max(1, (colorCount + colW - 1) / colW));
            Texture2D targetColors;
            if (hasDrill)
            {
                if (!earthDivisionColors || earthDivisionColors.width != colW || earthDivisionColors.height != colRows)
                {
                    if (earthDivisionColors) Object.Destroy(earthDivisionColors);
                    earthDivisionColors = NewTexture(colW, colRows, TextureFormat.RGBAFloat, "Atlas Earth division inks");
                }
                targetColors = earthDivisionColors;
            }
            else
            {
                if (cachedDivColors[tierIdx]) Object.Destroy(cachedDivColors[tierIdx]);
                targetColors = cachedDivColors[tierIdx] = NewTexture(colW, colRows, TextureFormat.RGBAFloat, "Atlas Earth " + baseLevel + " inks");
            }
            var cPix = targetColors.GetPixelData<Color>(0);
            cPix[0] = default;
            for (int s = 1; s <= totalSlots; s++)
            {
                uint hash = FMath.Hash((uint)slotDivId[s] ^ ((uint)slotLevel[s] * 0x9e3779b9u) ^ 0x517cc1b7u);
                if (slotImpass[s])
                {
                    float vJit = (((hash >> 12) & 15u) / 15f - .5f) * .04f;
                    Color imp = Color.HSVToRGB(0.095f, 0.11f, Mathf.Clamp01(0.73f + vJit));
                    imp.a = s;
                    cPix[s] = imp;
                }
                else
                {
                    int chosen = palIdx[s] >= 0 ? palIdx[s] : (int)(hash % (uint)AtlasPalette.Length);
                    var p = AtlasPalette[chosen];
                    float hJit = (((hash >> 8) & 31u) / 31f - .5f) * .022f;
                    float sJit = (((hash >> 13) & 31u) / 31f - .5f) * .045f;
                    float vJit = (((hash >> 18) & 31u) / 31f - .5f) * .045f;
                    float sat = Mathf.Clamp01(p.S + sJit);
                    float val = Mathf.Clamp01(p.V + vJit);
                    // When peeled open, freshly revealed children pop with rich atlas hues while outer unpeeled context gently softens!
                    if (hasDrill)
                    {
                        if (slotFocused[s]) { sat = Mathf.Clamp01(sat * 1.15f); val = Mathf.Clamp01(val * 1.02f); }
                        else { sat *= 0.62f; val *= 0.96f; }
                    }
                    Color tint = Color.HSVToRGB((p.H + hJit + 1f) % 1f, sat, val);
                    tint.a = s;
                    cPix[s] = tint;
                }
            }
            targetColors.Apply(false, false);

            int lutRows = Mathf.NextPowerOfTwo(Math.Max(1, (totalLocs + 1 + EarthLocLutWidth - 1) / EarthLocLutWidth));
            Texture2D targetLut;
            if (hasDrill)
            {
                if (!earthDivisionLocLut || earthDivisionLocLut.width != EarthLocLutWidth || earthDivisionLocLut.height != lutRows)
                {
                    if (earthDivisionLocLut) Object.Destroy(earthDivisionLocLut);
                    earthDivisionLocLut = NewTexture(EarthLocLutWidth, lutRows, TextureFormat.RG16, "Atlas Earth division LUT");
                }
                targetLut = earthDivisionLocLut;
                builtDivisionLevel = baseLevel;
                builtDivisionRevision = drillRevision;
                builtDivisionColorCount = colorCount;
            }
            else
            {
                if (cachedDivLuts[tierIdx]) Object.Destroy(cachedDivLuts[tierIdx]);
                targetLut = cachedDivLuts[tierIdx] = NewTexture(EarthLocLutWidth, lutRows, TextureFormat.RG16, "Atlas Earth " + baseLevel + " LUT");
                cachedDivLocToSlot[tierIdx] = locToSlotCpu;
                cachedDivCounts[tierIdx] = colorCount;
            }
            var lPix = targetLut.GetPixelData<Rg8>(0);
            lPix[0] = default;
            for (int lid = 1; lid <= totalLocs; lid++)
            {
                ushort slot = locToSlotCpu[lid];
                lPix[lid] = new Rg8 { R = (byte)slot, G = (byte)(slot >> 8) };
            }
            targetLut.Apply(false, false);

            outColors = targetColors;
            outColorCount = colorCount;
            outLocLut = targetLut;
        }

        internal bool PickEarthVisibleDivision(
            float u, float v, EarthDivisionLevel activeLevel, IReadOnlyList<EarthDivisionScope> drillStack,
            out EarthDivisionLevel visLevel, out ushort visDivId, out bool visImpassable,
            out int provinceId, out int divisionInk,
            out string locName, out string areaName, out string regionName, out string subName)
        {
            visLevel = activeLevel; visDivId = 0; visImpassable = false;
            provinceId = 0; divisionInk = 0;
            locName = areaName = regionName = subName = null;
            if (earthTemplate == null || earthCropSlots == null) return false;
            u -= Mathf.Floor(u);
            int fx = Mathf.Clamp(Mathf.FloorToInt(u * earthTemplate.FullWidth), 0, earthTemplate.FullWidth - 1);
            int fy = Mathf.Clamp(Mathf.FloorToInt(v * earthTemplate.FullHeight), 0, earthTemplate.FullHeight - 1);
            int lx = fx - earthTemplate.CropX0;
            int ly = fy - earthTemplate.CropY0;
            if ((uint)lx >= (uint)earthTemplate.CropWidth || (uint)ly >= (uint)earthTemplate.CropHeight)
                return false;
            ushort raw = earthCropSlots[ly * earthTemplate.CropWidth + lx];
            if (raw == 0) return false;
            int provSlot;
            if (earthTemplate.HasLocations)
            {
                if (earthLocToSlotCpu == null || raw >= earthLocToSlotCpu.Length) return false;
                provSlot = earthLocToSlotCpu[raw];
                earthTemplate.GetHierarchyNames(raw, out locName, out _, out areaName, out regionName, out subName);
                bool hasDrill = drillStack != null && drillStack.Count > 0;
                earthTemplate.ResolveVisibleDivision(raw, activeLevel, drillStack,
                    out visLevel, out visDivId, out _, out visImpassable);
                if (activeLevel == EarthDivisionLevel.Province && !hasDrill)
                    divisionInk = provSlot;
                else
                    divisionInk = earthDivisionLocToSlotCpu != null && raw < earthDivisionLocToSlotCpu.Length
                        ? earthDivisionLocToSlotCpu[raw] : 0;
            }
            else
            {
                provSlot = raw;
                divisionInk = provSlot;
            }
            provinceId = (uint)provSlot < (uint)ids.Count ? ids[provSlot] : 0;
            return provinceId > 0;
        }

        internal bool PickEarthHierarchy(
            float u, float v, EarthDivisionLevel activeLevel,
            out int provinceId, out int divisionInk,
            out string locName, out string areaName, out string regionName, out string subName) =>
            PickEarthVisibleDivision(u, v, activeLevel, null, out _, out _, out _, out provinceId, out divisionInk,
                out locName, out areaName, out regionName, out subName);

        internal bool PickEarthLocation(float u, float v, out int provinceId, out string locationName, out string areaName) =>
            PickEarthHierarchy(u, v, EarthDivisionLevel.Province, out provinceId, out _, out locationName, out areaName, out _, out _);

        internal int PickEarthProvince(float u, float v)
        {
            PickEarthLocation(u, v, out int pid, out _, out _);
            return pid;
        }

        internal int Ink(int province)
        {
            if (!slots.TryGetValue(province,out int slot)) return 0;
            return districtInk.TryGetValue(slot,out int root) ? root : slot;
        }

        int SlotForProvince(int id)
        {
            if (id <= 0) return 0;
            if (!slots.TryGetValue(id, out int slot))
            {
                if (freeSlots.Count > 0)
                {
                    slot = freeSlots.Pop();
                    ids[slot] = id;
                    if (slot < paletteIndex.Count) paletteIndex[slot] = -1;
                    recolored.Add(slot);
                }
                else
                {
                    slot = ids.Count;
                    ids.Add(id);
                    paletteIndex.Add(-1);
                }
                slots.Add(id, slot);
            }
            return slot;
        }

        Color32 Pixel(int tile)
        {
            int id = provinces.ProvinceAt(tile);
            if (id <= 0) return default;
            int slot = SlotForProvince(id);
            return new Color32((byte)slot, (byte)(slot >> 8), (byte)(slot >> 16), (byte)(slot >> 24));
        }

        // 14 harmonious hand-tinted cartographic atlas hues (warm parchment tones) with high neighbor contrast.
        static readonly (float H, float S, float V)[] AtlasPalette =
        {
            (0.04f, 0.28f, 0.87f), // Terracotta rose
            (0.11f, 0.30f, 0.90f), // Warm ochre
            (0.16f, 0.24f, 0.88f), // Antique gold
            (0.24f, 0.25f, 0.83f), // Olive sage
            (0.35f, 0.27f, 0.81f), // Meadow celadon
            (0.45f, 0.26f, 0.82f), // Jade teal
            (0.54f, 0.27f, 0.85f), // Slate cerulean
            (0.61f, 0.24f, 0.86f), // Periwinkle blue
            (0.71f, 0.20f, 0.86f), // Lavender mist
            (0.95f, 0.23f, 0.88f), // Dusty coral
            (0.08f, 0.23f, 0.82f), // Umber sand
            (0.29f, 0.22f, 0.87f), // Spring lichen
            (0.49f, 0.22f, 0.88f), // River mist
            (0.14f, 0.19f, 0.84f), // Parchment buff
        };

        void UpdatePalette()
        {
            const int width = 256;
            int rows = (ids.Count + width - 1) / width;
            if (!colors || colors.height < rows)
            {
                if (colors) Object.Destroy(colors);
                colors = NewTexture(width, Mathf.NextPowerOfTwo(rows), TextureFormat.RGBAFloat, "Atlas natural province inks");
                publishedColors = 0;
            }
            if (publishedColors == ids.Count && recolored.Count == 0) return;
            while (paletteIndex.Count < ids.Count) paletteIndex.Add(-1);
            var pixels = colors.GetPixelData<Color>(0);
            pixels[0] = default;
            if (naturalColors.Length<ids.Count) Array.Resize(ref naturalColors,pixels.Length);
            for (int i = Math.Max(1, publishedColors); i < ids.Count; i++)
            { Paint(i); naturalColors[i]=pixels[i]; }
            foreach (int i in recolored)
            { Paint(i); naturalColors[i]=pixels[i]; }
            publishedColors = ids.Count;
            recolored.Clear();

            void Paint(int i)
            {
                int pid = ids[i];
                if (pid <= 0) { paletteIndex[i] = -1; pixels[i] = default; return; }
                uint hash = FMath.Hash((uint)pid ^ 0x517cc1b7u);
                if (impassableProvinces.Contains(pid))
                {
                    // CK3-style muted parchment stone wash for Alps, Pyrenees, Himalayas, Taklamakan, Gobi, Rub' al Khali.
                    paletteIndex[i] = -1;
                    float vJitImp = (((hash >> 12) & 15u) / 15f - .5f) * .04f;
                    Color impTint = Color.HSVToRGB(0.095f, 0.11f, Mathf.Clamp01(0.73f + vJitImp));
                    impTint.a = i;
                    pixels[i] = impTint;
                    return;
                }
                uint used = 0u;
                var tiles = provinces.TilesOf(pid);
                for (int k = 0; k < tiles.Count; k++)
                {
                    int t = tiles[k];
                    for (int d = 0; d < 4; d++)
                    {
                        int nb = world.Neighbor(t, d);
                        if (nb < 0) continue;
                        int np = provinces.ProvinceAt(nb);
                        if (np <= 0 || np == pid) continue;
                        if (slots.TryGetValue(np, out int ns) && ns < paletteIndex.Count)
                        {
                            int pi = paletteIndex[ns];
                            if (pi >= 0 && pi < AtlasPalette.Length) used |= 1u << pi;
                        }
                    }
                }
                int start = (int)(hash % (uint)AtlasPalette.Length);
                int chosen = start;
                for (int step = 0; step < AtlasPalette.Length; step++)
                {
                    int cand = (start + step) % AtlasPalette.Length;
                    if ((used & (1u << cand)) == 0u) { chosen = cand; break; }
                }
                paletteIndex[i] = chosen;
                var p = AtlasPalette[chosen];
                float hJit = (((hash >> 8) & 31u) / 31f - .5f) * .022f;
                float sJit = (((hash >> 13) & 31u) / 31f - .5f) * .04f;
                float vJit = (((hash >> 18) & 31u) / 31f - .5f) * .04f;
                Color tint = Color.HSVToRGB((p.H + hJit + 1f) % 1f, Mathf.Clamp01(p.S + sJit), Mathf.Clamp01(p.V + vJit));
                tint.a = i;
                pixels[i] = tint;
            }
        }

        public void Dispose()
        {
            if (districts) Object.Destroy(districts);
            if (colors) Object.Destroy(colors);
            if (patch) Object.Destroy(patch);
            if (earthCk3Crop) Object.Destroy(earthCk3Crop);
            if (earthLocToSlot) Object.Destroy(earthLocToSlot);
            if (earthDivisionColors) Object.Destroy(earthDivisionColors);
            if (earthDivisionLocLut) Object.Destroy(earthDivisionLocLut);
            for (int i = 0; i < cachedDivColors.Length; i++)
            {
                if (cachedDivColors[i]) Object.Destroy(cachedDivColors[i]);
                if (cachedDivLuts[i]) Object.Destroy(cachedDivLuts[i]);
            }
        }
    }
}
