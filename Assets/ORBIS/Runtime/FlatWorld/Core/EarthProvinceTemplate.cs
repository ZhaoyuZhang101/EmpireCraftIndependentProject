using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Orbis.Flat
{
    public enum EarthDivisionLevel
    {
        Location = 0,
        Province = 1,
        Area = 2,
        Region = 3,
        Subcontinent = 4
    }

    public readonly struct EarthDivisionScope : IEquatable<EarthDivisionScope>
    {
        public readonly EarthDivisionLevel Level;
        public readonly ushort Id;
        public EarthDivisionScope(EarthDivisionLevel level, ushort id) { Level = level; Id = id; }
        public bool Equals(EarthDivisionScope other) => Level == other.Level && Id == other.Id;
        public override bool Equals(object obj) => obj is EarthDivisionScope other && Equals(other);
        public override int GetHashCode() => ((int)Level << 16) | Id;
    }

    /// <summary>
    /// Pre-baked high-resolution RLE template reprojecting full-globe 5-tier EU5 Locations/Provinces/Areas/
    /// Regions/Subcontinents (plus legacy ECP1-ECP3 templates), impassable terrain silhouettes, pre-baked
    /// 8K interior label anchors, and localized Chinese names (+ per-culture exonyms) onto ORBIS Earth.
    /// Pure C# (no Unity dependency) so Unity runtime, Editor tools, and headless .NET tests share one source of truth.
    /// </summary>
    public sealed class EarthProvinceTemplate
    {
        public readonly struct LabelAnchor
        {
            public readonly ushort Cx, Cy, SpanX, SpanY;
            public bool Valid => SpanX > 0 && SpanY > 0;
            public LabelAnchor(ushort cx, ushort cy, ushort spanX, ushort spanY)
            {
                Cx = cx; Cy = cy; SpanX = spanX; SpanY = spanY;
            }
        }

        public const uint MagicV1 = 0x31504345; // "ECP1"
        public const uint MagicV2 = 0x32504345; // "ECP2"
        public const uint MagicV3 = 0x33504345; // "ECP3" (2-tier: Location -> Province -> Area)
        public const uint MagicV4 = 0x34504345; // "ECP4" (5-tier: Location -> Province -> Area -> Region -> Subcontinent + 8K anchors)
        public const string ResourcePath = "ORBIS/FlatWorld/EarthEurasiaCk3Provinces";

        static readonly object CacheLock = new object();
        static EarthProvinceTemplate cached;
        static bool attemptedDefaultLoad;

        /// <summary>Optional host hook (e.g. Unity Resources.Load) to supply the binary bytes.</summary>
        public static Func<byte[]> ExternalLoader { get; set; }

        public int FullWidth { get; }
        public int FullHeight { get; }
        public int CropX0 { get; }
        public int CropY0 { get; } // South-first row index (0 = south pole, FullHeight - 1 = north pole)
        public int CropWidth { get; }
        public int CropHeight { get; }
        public int LocationCount { get; }     // Tier 0: playable EU5 locations (1 .. LocationCount)
        public bool HasLocations => LocationCount > 0;
        public int CountyCount { get; }       // Tier 1: playable provinces/counties (1 .. CountyCount)
        public int DuchyCount { get; }        // Tier 2: playable areas/duchies (1 .. DuchyCount)
        public int RegionCount { get; }       // Tier 3: playable regions (1 .. RegionCount, 0 for V1-V3)
        public int SubcontinentCount { get; } // Tier 4: playable subcontinents (1 .. SubcontinentCount, 0 for V1-V3)
        public bool HasDivisions => RegionCount > 0 && SubcontinentCount > 0;
        public int ImpassableCount { get; }   // Impassable mountain/desert/jungle/polar blocks
        public int TotalLocationIds => LocationCount + ImpassableCount;
        public int TotalCountyIds => CountyCount + ImpassableCount;
        public int TotalDuchyIds => DuchyCount + ImpassableCount;
        public int TotalRegionIds => RegionCount + ImpassableCount;
        public int TotalSubcontinentIds => SubcontinentCount + ImpassableCount;

        readonly ushort[] locationToProvince;   // [0..LocationCount + ImpassableCount]
        readonly ushort[] countyToDuchy;        // [0..CountyCount + ImpassableCount]
        readonly ushort[] areaToRegion;         // [0..DuchyCount + ImpassableCount] (V4)
        readonly ushort[] regionToSubcontinent; // [0..RegionCount + ImpassableCount] (V4)
        readonly int[] provLocOffsets;          // CSR offsets per province (1..CountyCount) -> child location IDs
        readonly ushort[] provLocList;          // CSR child location IDs
        readonly int[] rowOffsets;
        readonly ushort[] runStarts;
        readonly ushort[] runValues;
        readonly string[] locationNames;
        readonly string[] countyNames;
        readonly string[] duchyNames;
        readonly string[] regionNames;
        readonly string[] subcontinentNames;
        readonly LabelAnchor[] locationAnchors;
        LabelAnchor[] provinceAnchors;
        readonly LabelAnchor[] areaAnchors;
        readonly LabelAnchor[] regionAnchors;
        readonly LabelAnchor[] subcontinentAnchors;
        readonly Dictionary<string, int> familyIndex;
        readonly Dictionary<int, string> countyExonyms; // key = (countyId << 8) | familyIdx
        readonly Dictionary<int, string> duchyExonyms;  // key = (duchyId << 8) | familyIdx

        EarthProvinceTemplate(
            int fullWidth, int fullHeight,
            int cropX0, int cropY0, int cropWidth, int cropHeight,
            int locationCount, int countyCount, int duchyCount, int regionCount, int subcontinentCount, int impassableCount,
            ushort[] locationToProvince, ushort[] countyToDuchy, ushort[] areaToRegion, ushort[] regionToSubcontinent,
            int[] rowOffsets, ushort[] runStarts, ushort[] runValues,
            string[] locationNames, string[] countyNames, string[] duchyNames, string[] regionNames, string[] subcontinentNames,
            LabelAnchor[] locationAnchors, LabelAnchor[] areaAnchors, LabelAnchor[] regionAnchors, LabelAnchor[] subcontinentAnchors,
            Dictionary<string, int> familyIndex,
            Dictionary<int, string> countyExonyms,
            Dictionary<int, string> duchyExonyms)
        {
            FullWidth = fullWidth;
            FullHeight = fullHeight;
            CropX0 = cropX0;
            CropY0 = cropY0;
            CropWidth = cropWidth;
            CropHeight = cropHeight;
            LocationCount = locationCount;
            CountyCount = countyCount;
            DuchyCount = duchyCount;
            RegionCount = regionCount;
            SubcontinentCount = subcontinentCount;
            ImpassableCount = impassableCount;
            this.locationToProvince = locationToProvince;
            this.countyToDuchy = countyToDuchy;
            this.areaToRegion = areaToRegion;
            this.regionToSubcontinent = regionToSubcontinent;
            this.rowOffsets = rowOffsets;
            this.runStarts = runStarts;
            this.runValues = runValues;
            this.locationNames = locationNames;
            this.countyNames = countyNames;
            this.duchyNames = duchyNames;
            this.regionNames = regionNames;
            this.subcontinentNames = subcontinentNames;
            this.locationAnchors = locationAnchors;
            this.areaAnchors = areaAnchors;
            this.regionAnchors = regionAnchors;
            this.subcontinentAnchors = subcontinentAnchors;
            this.familyIndex = familyIndex;
            this.countyExonyms = countyExonyms;
            this.duchyExonyms = duchyExonyms;

            if (locationToProvince != null && locationCount > 0 && countyCount > 0)
            {
                var counts = new int[countyCount + 1];
                for (int lid = 1; lid <= locationCount; lid++)
                {
                    ushort pid = locationToProvince[lid];
                    if (pid > 0 && pid <= countyCount) counts[pid]++;
                }
                provLocOffsets = new int[countyCount + 2];
                for (int pid = 1; pid <= countyCount; pid++)
                    provLocOffsets[pid + 1] = provLocOffsets[pid] + counts[pid];
                provLocList = new ushort[provLocOffsets[countyCount + 1]];
                var cursor = new int[countyCount + 1];
                for (int pid = 1; pid <= countyCount; pid++) cursor[pid] = provLocOffsets[pid];
                for (int lid = 1; lid <= locationCount; lid++)
                {
                    ushort pid = locationToProvince[lid];
                    if (pid > 0 && pid <= countyCount) provLocList[cursor[pid]++] = (ushort)lid;
                }
            }
        }

        public bool UseDuchiesForWidth(int worldWidth) => worldWidth <= 512;

        public bool IsImpassable(ushort tplId, bool useDuchies) =>
            tplId > (useDuchies ? DuchyCount : CountyCount);

        public static void SetDefault(EarthProvinceTemplate template)
        {
            lock (CacheLock)
            {
                cached = template;
                attemptedDefaultLoad = template != null;
            }
        }

        public static void EnsureLoaded(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 12) return;
            lock (CacheLock)
            {
                if (cached != null) return;
                cached = Read(bytes);
                attemptedDefaultLoad = true;
            }
        }

        public static void ResetCache()
        {
            lock (CacheLock)
            {
                cached = null;
                attemptedDefaultLoad = false;
            }
        }

        public static EarthProvinceTemplate TryGetDefault()
        {
            lock (CacheLock)
            {
                if (cached != null) return cached;
                byte[] bytes = null;
                var loader = ExternalLoader;
                if (loader != null)
                {
                    try { bytes = loader(); }
                    catch { bytes = null; }
                }
                if (bytes == null && !attemptedDefaultLoad)
                {
                    bytes = TryReadFromDisk();
                }
                attemptedDefaultLoad = true;
                if (bytes == null || bytes.Length < 12) return null;
                cached = Read(bytes);
                return cached;
            }
        }

        static byte[] TryReadFromDisk()
        {
            const string rel = "Assets/ORBIS/Resources/ORBIS/FlatWorld/EarthEurasiaCk3Provinces.bytes";
            string dir = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(dir); depth++)
            {
                string candidate = Path.Combine(dir, rel);
                if (File.Exists(candidate))
                    return File.ReadAllBytes(candidate);
                dir = Path.GetDirectoryName(dir);
            }
            return null;
        }

        static string ReadUtf8(BinaryReader reader)
        {
            int len = reader.ReadUInt16();
            if (len == 0) return "";
            byte[] buf = reader.ReadBytes(len);
            if (buf.Length != len) throw new EndOfStreamException("Truncated UTF-8 string in Earth province template.");
            return Encoding.UTF8.GetString(buf);
        }

        public static EarthProvinceTemplate Read(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            using var rawStream = new MemoryStream(data, false);
            using var rawReader = new BinaryReader(rawStream);
            uint magic = rawReader.ReadUInt32();
            if (magic == MagicV1)
                return ReadBody(rawReader, version: 1);
            int version = magic == MagicV2 ? 2 : magic == MagicV3 ? 3 : magic == MagicV4 ? 4 : 0;
            if (version == 0)
                throw new InvalidDataException("Invalid Earth province template header.");

            uint flags = rawReader.ReadUInt32();
            if ((flags & 1u) != 0u)
            {
                using var deflate = new DeflateStream(rawStream, CompressionMode.Decompress, leaveOpen: true);
                using var mem = new MemoryStream();
                deflate.CopyTo(mem);
                mem.Position = 0;
                using var reader = new BinaryReader(mem);
                return ReadBody(reader, version);
            }
            return ReadBody(rawReader, version);
        }

        static LabelAnchor[] ReadAnchors(BinaryReader reader, int count)
        {
            var arr = new LabelAnchor[count + 1];
            for (int i = 1; i <= count; i++)
            {
                ushort cx = reader.ReadUInt16();
                ushort cy = reader.ReadUInt16();
                ushort sx = reader.ReadUInt16();
                ushort sy = reader.ReadUInt16();
                arr[i] = new LabelAnchor(cx, cy, sx, sy);
            }
            return arr;
        }

        static EarthProvinceTemplate ReadBody(BinaryReader reader, int version)
        {
            bool isV2Plus = version >= 2;
            bool isV3Plus = version >= 3;
            bool isV4 = version >= 4;
            int fullW = reader.ReadUInt16();
            int fullH = reader.ReadUInt16();
            int cropX0 = reader.ReadUInt16();
            int cropY0 = reader.ReadUInt16();
            int cropW = reader.ReadUInt16();
            int cropH = reader.ReadUInt16();
            int locationCount = isV3Plus ? reader.ReadUInt16() : 0;
            int countyCount = reader.ReadUInt16();
            int duchyCount = reader.ReadUInt16();
            int regionCount = isV4 ? reader.ReadUInt16() : 0;
            int subCount = isV4 ? reader.ReadUInt16() : 0;
            int impassCount = isV2Plus ? reader.ReadUInt16() : 0;
            int totalLocationIds = locationCount + impassCount;
            int totalCountyIds = countyCount + impassCount;
            int totalDuchyIds = duchyCount + impassCount;
            int totalRegionIds = regionCount + impassCount;
            int totalSubIds = subCount + impassCount;
            int maxRunVal = isV3Plus ? totalLocationIds : totalCountyIds;
            if (fullW == 0 || fullH == 0 || cropW == 0 || cropH == 0 ||
                cropX0 + cropW > fullW || cropY0 + cropH > fullH || countyCount == 0 || duchyCount == 0 ||
                (isV3Plus && locationCount == 0) || (isV4 && (regionCount == 0 || subCount == 0)))
                throw new InvalidDataException("Invalid Earth province template dimensions.");

            ushort[] locationToProvince = null;
            if (isV3Plus)
            {
                locationToProvince = new ushort[totalLocationIds + 1];
                for (int i = 0; i <= totalLocationIds; i++)
                {
                    ushort p = reader.ReadUInt16();
                    if (p > totalCountyIds) throw new InvalidDataException("Invalid location-to-province mapping.");
                    locationToProvince[i] = p;
                }
            }

            var countyToDuchy = new ushort[totalCountyIds + 1];
            for (int i = 0; i <= totalCountyIds; i++)
            {
                ushort d = reader.ReadUInt16();
                if (d > totalDuchyIds) throw new InvalidDataException("Invalid county-to-duchy mapping.");
                countyToDuchy[i] = d;
            }

            ushort[] areaToRegion = null;
            ushort[] regionToSub = null;
            if (isV4)
            {
                areaToRegion = new ushort[totalDuchyIds + 1];
                for (int i = 0; i <= totalDuchyIds; i++)
                {
                    ushort r = reader.ReadUInt16();
                    if (r > totalRegionIds) throw new InvalidDataException("Invalid area-to-region mapping.");
                    areaToRegion[i] = r;
                }
                regionToSub = new ushort[totalRegionIds + 1];
                for (int i = 0; i <= totalRegionIds; i++)
                {
                    ushort s = reader.ReadUInt16();
                    if (s > totalSubIds) throw new InvalidDataException("Invalid region-to-subcontinent mapping.");
                    regionToSub[i] = s;
                }
            }

            var offsets = new int[cropH + 1];
            for (int r = 0; r <= cropH; r++)
            {
                offsets[r] = reader.ReadInt32();
                if (r == 0 ? offsets[r] != 0 : offsets[r] <= offsets[r - 1])
                    throw new InvalidDataException("Invalid Earth province template row offsets.");
            }

            int totalRuns = offsets[cropH];
            var starts = new ushort[totalRuns];
            var values = new ushort[totalRuns];
            for (int r = 0; r < cropH; r++)
            {
                int col = 0;
                for (int i = offsets[r]; i < offsets[r + 1]; i++)
                {
                    ushort count = reader.ReadUInt16();
                    ushort val = reader.ReadUInt16();
                    if (count == 0 || col + count > cropW || val > maxRunVal)
                        throw new InvalidDataException("Invalid Earth province template run.");
                    starts[i] = (ushort)col;
                    values[i] = val;
                    col += count;
                }
                if (col != cropW) throw new InvalidDataException("Incomplete Earth province template row.");
            }

            string[] locationNames = null;
            string[] countyNames = null;
            string[] duchyNames = null;
            string[] regionNames = null;
            string[] subNames = null;
            LabelAnchor[] locAnchors = null;
            LabelAnchor[] areaAnchors = null;
            LabelAnchor[] regAnchors = null;
            LabelAnchor[] subAnchors = null;
            Dictionary<string, int> familyIndex = null;
            Dictionary<int, string> countyExonyms = null;
            Dictionary<int, string> duchyExonyms = null;

            if (isV2Plus && reader.BaseStream.Position < reader.BaseStream.Length)
            {
                int famCount = reader.ReadUInt16();
                familyIndex = new Dictionary<string, int>(famCount, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < famCount; i++)
                {
                    string fam = ReadUtf8(reader);
                    if (!string.IsNullOrEmpty(fam)) familyIndex[fam] = i;
                }

                if (isV3Plus)
                {
                    locationNames = new string[locationCount + 1];
                    locationNames[0] = "";
                    for (int i = 1; i <= locationCount; i++) locationNames[i] = ReadUtf8(reader);
                }

                countyNames = new string[countyCount + 1];
                countyNames[0] = "";
                for (int i = 1; i <= countyCount; i++) countyNames[i] = ReadUtf8(reader);

                duchyNames = new string[duchyCount + 1];
                duchyNames[0] = "";
                for (int i = 1; i <= duchyCount; i++) duchyNames[i] = ReadUtf8(reader);

                if (isV4)
                {
                    regionNames = new string[regionCount + 1];
                    regionNames[0] = "";
                    for (int i = 1; i <= regionCount; i++) regionNames[i] = ReadUtf8(reader);

                    subNames = new string[subCount + 1];
                    subNames[0] = "";
                    for (int i = 1; i <= subCount; i++) subNames[i] = ReadUtf8(reader);
                }

                int cExoCount = reader.ReadInt32();
                countyExonyms = new Dictionary<int, string>(cExoCount);
                for (int i = 0; i < cExoCount; i++)
                {
                    ushort cid = reader.ReadUInt16();
                    byte fIdx = reader.ReadByte();
                    string zh = ReadUtf8(reader);
                    if (cid > 0 && cid <= countyCount && !string.IsNullOrEmpty(zh))
                        countyExonyms[(cid << 8) | fIdx] = zh;
                }

                int dExoCount = reader.ReadInt32();
                duchyExonyms = new Dictionary<int, string>(dExoCount);
                for (int i = 0; i < dExoCount; i++)
                {
                    ushort did = reader.ReadUInt16();
                    byte fIdx = reader.ReadByte();
                    string zh = ReadUtf8(reader);
                    if (did > 0 && did <= duchyCount && !string.IsNullOrEmpty(zh))
                        duchyExonyms[(did << 8) | fIdx] = zh;
                }

                if (isV4 && reader.BaseStream.Position < reader.BaseStream.Length)
                {
                    locAnchors = ReadAnchors(reader, locationCount);
                    areaAnchors = ReadAnchors(reader, duchyCount);
                    regAnchors = ReadAnchors(reader, regionCount);
                    subAnchors = ReadAnchors(reader, subCount);
                }
            }

            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Unexpected trailing bytes in Earth province template.");

            return new EarthProvinceTemplate(
                fullW, fullH, cropX0, cropY0, cropW, cropH,
                locationCount, countyCount, duchyCount, regionCount, subCount, impassCount,
                locationToProvince, countyToDuchy, areaToRegion, regionToSub,
                offsets, starts, values,
                locationNames, countyNames, duchyNames, regionNames, subNames,
                locAnchors, areaAnchors, regAnchors, subAnchors,
                familyIndex, countyExonyms, duchyExonyms);
        }

        public ushort AtLocation(int fullX, int fullY)
        {
            int lx = fullX - CropX0;
            int ly = fullY - CropY0;
            if ((uint)lx >= (uint)CropWidth || (uint)ly >= (uint)CropHeight) return 0;
            int low = rowOffsets[ly], high = rowOffsets[ly + 1];
            while (high - low > 1)
            {
                int mid = low + ((high - low) >> 1);
                if (runStarts[mid] <= lx) low = mid;
                else high = mid;
            }
            return runValues[low];
        }

        public ushort At(int fullX, int fullY)
        {
            ushort raw = AtLocation(fullX, fullY);
            if (raw == 0) return 0;
            return locationToProvince != null ? locationToProvince[raw] : raw;
        }

        public ushort AtMapped(int fullX, int fullY, bool useDuchies)
        {
            ushort cid = At(fullX, fullY);
            return cid == 0 ? (ushort)0 : (useDuchies ? countyToDuchy[cid] : cid);
        }

        public ushort LocationToProvince(ushort locId, bool useDuchies)
        {
            if (locId == 0) return 0;
            ushort prov = locationToProvince != null
                ? (locId < locationToProvince.Length ? locationToProvince[locId] : (ushort)0)
                : locId;
            if (prov == 0) return 0;
            return useDuchies ? (prov < countyToDuchy.Length ? countyToDuchy[prov] : (ushort)0) : prov;
        }

        public string GetLocationName(ushort locId)
        {
            if (locationNames == null || locId == 0 || locId > LocationCount || locId >= locationNames.Length)
                return null;
            string nm = locationNames[locId];
            return string.IsNullOrWhiteSpace(nm) ? null : nm;
        }

        public string GetAreaNameForProvince(ushort provId)
        {
            if (duchyNames == null || provId == 0 || provId > CountyCount || provId >= countyToDuchy.Length)
                return null;
            ushort aid = countyToDuchy[provId];
            if (aid == 0 || aid > DuchyCount || aid >= duchyNames.Length) return null;
            string nm = duchyNames[aid];
            return string.IsNullOrWhiteSpace(nm) ? null : nm;
        }

        public int DivisionPlayableCount(EarthDivisionLevel level, bool useDuchiesForProvince = false) => level switch
        {
            EarthDivisionLevel.Location => LocationCount,
            EarthDivisionLevel.Province => useDuchiesForProvince ? DuchyCount : CountyCount,
            EarthDivisionLevel.Area => DuchyCount,
            EarthDivisionLevel.Region => RegionCount,
            EarthDivisionLevel.Subcontinent => SubcontinentCount,
            _ => CountyCount
        };

        public int DivisionTotalCount(EarthDivisionLevel level, bool useDuchiesForProvince = false) =>
            DivisionPlayableCount(level, useDuchiesForProvince) + ImpassableCount;

        public bool IsDivisionImpassable(EarthDivisionLevel level, ushort divId, bool useDuchiesForProvince = false) =>
            divId > DivisionPlayableCount(level, useDuchiesForProvince);

        public ushort LocationToDivision(ushort locId, EarthDivisionLevel level, bool useDuchiesForProvince = false)
        {
            if (locId == 0) return 0;
            if (level == EarthDivisionLevel.Location) return locId <= TotalLocationIds ? locId : (ushort)0;
            ushort prov = LocationToProvince(locId, false);
            if (prov == 0) return 0;
            if (level == EarthDivisionLevel.Province)
                return useDuchiesForProvince ? (prov < countyToDuchy.Length ? countyToDuchy[prov] : (ushort)0) : prov;
            ushort area = prov < countyToDuchy.Length ? countyToDuchy[prov] : (ushort)0;
            if (area == 0 || level == EarthDivisionLevel.Area) return area;
            if (areaToRegion == null || area >= areaToRegion.Length) return 0;
            ushort reg = areaToRegion[area];
            if (reg == 0 || level == EarthDivisionLevel.Region) return reg;
            if (regionToSubcontinent == null || reg >= regionToSubcontinent.Length) return 0;
            return regionToSubcontinent[reg];
        }

        public ushort ProvinceToDivision(ushort provId, EarthDivisionLevel level, bool useDuchiesForProvince = false)
        {
            if (provId == 0) return 0;
            if (level == EarthDivisionLevel.Province)
                return useDuchiesForProvince ? (provId < countyToDuchy.Length ? countyToDuchy[provId] : (ushort)0) : provId;
            ushort area = useDuchiesForProvince
                ? provId
                : (provId < countyToDuchy.Length ? countyToDuchy[provId] : (ushort)0);
            if (area == 0 || level == EarthDivisionLevel.Area) return area;
            if (areaToRegion == null || area >= areaToRegion.Length) return 0;
            ushort reg = areaToRegion[area];
            if (reg == 0 || level == EarthDivisionLevel.Region) return reg;
            if (regionToSubcontinent == null || reg >= regionToSubcontinent.Length) return 0;
            return regionToSubcontinent[reg];
        }

        public string GetDivisionName(EarthDivisionLevel level, ushort id, string cultureFamily = null)
        {
            if (id == 0) return null;
            switch (level)
            {
                case EarthDivisionLevel.Location:
                    return GetLocationName(id);
                case EarthDivisionLevel.Province:
                    return GetName(id, false, cultureFamily);
                case EarthDivisionLevel.Area:
                    return GetName(id, true, cultureFamily);
                case EarthDivisionLevel.Region:
                    return regionNames != null && id <= RegionCount && id < regionNames.Length && !string.IsNullOrWhiteSpace(regionNames[id])
                        ? regionNames[id] : null;
                case EarthDivisionLevel.Subcontinent:
                    return subcontinentNames != null && id <= SubcontinentCount && id < subcontinentNames.Length && !string.IsNullOrWhiteSpace(subcontinentNames[id])
                        ? subcontinentNames[id] : null;
                default:
                    return null;
            }
        }

        LabelAnchor[] EnsureProvinceAnchors()
        {
            if (provinceAnchors != null) return provinceAnchors;
            if (locationAnchors == null || provLocOffsets == null || provLocList == null || CountyCount <= 0) return null;
            var arr = new LabelAnchor[CountyCount + 1];
            double twoPi = Math.PI * 2.0;
            for (int pid = 1; pid <= CountyCount; pid++)
            {
                int start = provLocOffsets[pid], end = provLocOffsets[pid + 1];
                if (end <= start) continue;
                double sumW = 0, sumSin = 0, sumCos = 0, sumY = 0;
                for (int i = start; i < end; i++)
                {
                    var a = locationAnchors[provLocList[i]];
                    if (!a.Valid) continue;
                    double w = Math.Max(1.0, (double)a.SpanX * a.SpanY);
                    double ang = a.Cx / (double)FullWidth * twoPi;
                    sumSin += Math.Sin(ang) * w;
                    sumCos += Math.Cos(ang) * w;
                    sumY += a.Cy * w;
                    sumW += w;
                }
                if (sumW <= 0) continue;
                double meanAng = Math.Atan2(sumSin, sumCos);
                if (meanAng < 0) meanAng += twoPi;
                double cxD = meanAng / twoPi * FullWidth;
                double cyD = sumY / sumW;
                double minDx = 0, maxDx = 0, minDy = 0, maxDy = 0;
                for (int i = start; i < end; i++)
                {
                    var a = locationAnchors[provLocList[i]];
                    if (!a.Valid) continue;
                    double dx = a.Cx - cxD;
                    if (dx > FullWidth * 0.5) dx -= FullWidth;
                    else if (dx < -FullWidth * 0.5) dx += FullWidth;
                    double hx = a.SpanX * 0.5, hy = a.SpanY * 0.5;
                    if (dx - hx < minDx) minDx = dx - hx;
                    if (dx + hx > maxDx) maxDx = dx + hx;
                    double dy = a.Cy - cyD;
                    if (dy - hy < minDy) minDy = dy - hy;
                    if (dy + hy > maxDy) maxDy = dy + hy;
                }
                int cx = Math.Max(0, Math.Min(FullWidth - 1, (int)Math.Round(cxD)));
                int cy = Math.Max(0, Math.Min(FullHeight - 1, (int)Math.Round(cyD)));
                int sx = Math.Max(4, Math.Min(ushort.MaxValue, (int)Math.Round(maxDx - minDx)));
                int sy = Math.Max(4, Math.Min(ushort.MaxValue, (int)Math.Round(maxDy - minDy)));
                arr[pid] = new LabelAnchor((ushort)cx, (ushort)cy, (ushort)sx, (ushort)sy);
            }
            provinceAnchors = arr;
            return arr;
        }

        public LabelAnchor GetDivisionAnchor(EarthDivisionLevel level, ushort id)
        {
            if (id == 0) return default;
            LabelAnchor[] arr = level switch
            {
                EarthDivisionLevel.Location => locationAnchors,
                EarthDivisionLevel.Province => EnsureProvinceAnchors(),
                EarthDivisionLevel.Area => areaAnchors,
                EarthDivisionLevel.Region => regionAnchors,
                EarthDivisionLevel.Subcontinent => subcontinentAnchors,
                _ => null
            };
            return arr != null && id < arr.Length ? arr[id] : default;
        }

        /// <summary>
        /// Resolves which geographic division tier and ID a raw location pixel displays at under
        /// a base division tier plus an optional progressive peel-open drill stack (coarse -> fine).
        /// </summary>
        public bool ResolveVisibleDivision(
            ushort locId, EarthDivisionLevel baseLevel, IReadOnlyList<EarthDivisionScope> drillStack,
            out EarthDivisionLevel visLevel, out ushort visId, out bool isFocused, out bool isImpassable)
        {
            visLevel = baseLevel;
            visId = 0;
            isFocused = false;
            isImpassable = false;
            if (locId == 0 || locId > TotalLocationIds) return false;
            if (locId > LocationCount)
            {
                isImpassable = true;
                visLevel = baseLevel;
                visId = (ushort)(DivisionPlayableCount(baseLevel, false) + (locId - LocationCount));
                return true;
            }
            bool hasDrill = drillStack != null && drillStack.Count > 0;
            isFocused = !hasDrill;
            if (hasDrill)
            {
                for (int i = 0; i < drillStack.Count; i++)
                {
                    var scope = drillStack[i];
                    if (LocationToDivision(locId, scope.Level, false) != scope.Id) break;
                    if (scope.Level > EarthDivisionLevel.Location)
                    {
                        visLevel = (EarthDivisionLevel)((int)scope.Level - 1);
                        if (i == drillStack.Count - 1) isFocused = true;
                    }
                }
            }
            visId = LocationToDivision(locId, visLevel, false);
            return visId > 0;
        }

        /// <summary>
        /// Updates <paramref name="drillStack"/> in-place when the player clicks a visible block
        /// (<paramref name="clickedLevel"/>, <paramref name="clickedId"/>) to peel it open one layer.
        /// Clicking a sibling or coarser outer block cleanly folds the old branch and peels the new block.
        /// Returns true if the drill stack changed (i.e. a layer was peeled open).
        /// </summary>
        public bool ApplyDrillClick(
            List<EarthDivisionScope> drillStack, EarthDivisionLevel baseLevel,
            EarthDivisionLevel clickedLevel, ushort clickedId)
        {
            if (drillStack == null || clickedId == 0 || clickedLevel <= EarthDivisionLevel.Location || clickedLevel > baseLevel)
                return false;
            if (IsDivisionImpassable(clickedLevel, clickedId, false))
                return false;
            while (drillStack.Count > 0 && drillStack[drillStack.Count - 1].Level <= clickedLevel)
                drillStack.RemoveAt(drillStack.Count - 1);
            var scope = new EarthDivisionScope(clickedLevel, clickedId);
            drillStack.Add(scope);
            return true;
        }

        /// <summary>
        /// Maps viewport-normalized 8K pixels per screen pixel (<paramref name="normHrPx"/>) to the natural
        /// auto-unfolding geographic division tier with anti-flicker hysteresis:
        /// Subcontinent (space/atlas) &lt;-&gt; Region (continental) &lt;-&gt; Area (country) &lt;-&gt; Province (local).
        /// Always stops recoloring at Province so zooming further in keeps Provinces intact while revealing inner Location names.
        /// </summary>
        public static EarthDivisionLevel ResolveAutoZoomLevel(float normHrPx, EarthDivisionLevel currentLevel)
        {
            var cur = currentLevel < EarthDivisionLevel.Province ? EarthDivisionLevel.Province : currentLevel;
            if (cur > EarthDivisionLevel.Subcontinent) cur = EarthDivisionLevel.Subcontinent;

            // Step finer (zooming in)
            while (cur > EarthDivisionLevel.Province)
            {
                float enterFiner = cur switch
                {
                    EarthDivisionLevel.Subcontinent => 2.15f,
                    EarthDivisionLevel.Region => 0.92f,
                    EarthDivisionLevel.Area => 0.36f,
                    _ => -1f
                };
                if (normHrPx <= enterFiner) cur = (EarthDivisionLevel)((int)cur - 1);
                else break;
            }

            // Step coarser (zooming out)
            while (cur < EarthDivisionLevel.Subcontinent)
            {
                float exitCoarser = cur switch
                {
                    EarthDivisionLevel.Province => 0.44f,
                    EarthDivisionLevel.Area => 1.12f,
                    EarthDivisionLevel.Region => 2.55f,
                    _ => float.MaxValue
                };
                if (normHrPx >= exitCoarser) cur = (EarthDivisionLevel)((int)cur + 1);
                else break;
            }

            return cur;
        }

        public bool GetProvinceLocations(ushort provId, out int start, out int count, out ushort[] list)
        {
            start = 0; count = 0; list = provLocList;
            if (provLocOffsets == null || provLocList == null || provId == 0 || provId > CountyCount) return false;
            start = provLocOffsets[provId];
            count = provLocOffsets[provId + 1] - start;
            return count > 0;
        }

        public void GetHierarchyNames(
            ushort locId,
            out string locName, out string provName, out string areaName, out string regionName, out string subName)
        {
            locName = provName = areaName = regionName = subName = null;
            if (locId == 0 || locId > LocationCount) return;
            locName = GetLocationName(locId);
            ushort pid = LocationToProvince(locId, false);
            if (pid == 0 || pid > CountyCount) return;
            provName = GetName(pid, false);
            ushort aid = pid < countyToDuchy.Length ? countyToDuchy[pid] : (ushort)0;
            if (aid == 0 || aid > DuchyCount) return;
            areaName = GetName(aid, true);
            if (areaToRegion == null || aid >= areaToRegion.Length) return;
            ushort rid = areaToRegion[aid];
            if (rid == 0 || rid > RegionCount) return;
            regionName = GetDivisionName(EarthDivisionLevel.Region, rid);
            if (regionToSubcontinent == null || rid >= regionToSubcontinent.Length) return;
            ushort sid = regionToSubcontinent[rid];
            if (sid == 0 || sid > SubcontinentCount) return;
            subName = GetDivisionName(EarthDivisionLevel.Subcontinent, sid);
        }

        /// <summary>
        /// Decodes the raw 8K location raster (1..TotalLocationIds for ECP3, or 1..TotalCountyIds for ECP1/ECP2) into <paramref name="dst"/>.
        /// </summary>
        public void DecodeLocationCrop(ushort[] dst)
        {
            if (dst == null || dst.Length < CropWidth * CropHeight)
                throw new ArgumentException("Destination buffer too small for Earth location crop.", nameof(dst));
            for (int r = 0; r < CropHeight; r++)
            {
                int rowBase = r * CropWidth;
                int start = rowOffsets[r], end = rowOffsets[r + 1];
                for (int i = start; i < end; i++)
                {
                    int colStart = runStarts[i];
                    int colEnd = (i + 1 < end) ? runStarts[i + 1] : CropWidth;
                    ushort raw = runValues[i];
                    for (int c = colStart; c < colEnd; c++)
                        dst[rowBase + c] = raw;
                }
            }
        }

        /// <summary>
        /// Decodes the province/area crop (CropWidth x CropHeight, south-first) into <paramref name="dst"/>.
        /// </summary>
        public void DecodeCrop(ushort[] dst, bool useDuchies)
        {
            if (dst == null || dst.Length < CropWidth * CropHeight)
                throw new ArgumentException("Destination buffer too small for Earth province crop.", nameof(dst));
            for (int r = 0; r < CropHeight; r++)
            {
                int rowBase = r * CropWidth;
                int start = rowOffsets[r], end = rowOffsets[r + 1];
                for (int i = start; i < end; i++)
                {
                    int colStart = runStarts[i];
                    int colEnd = (i + 1 < end) ? runStarts[i + 1] : CropWidth;
                    ushort raw = runValues[i];
                    ushort val = LocationToProvince(raw, useDuchies);
                    for (int c = colStart; c < colEnd; c++)
                        dst[rowBase + c] = val;
                }
            }
        }

        static string NormalizeCultureBucket(string cultureFamily)
        {
            if (string.IsNullOrWhiteSpace(cultureFamily)) return null;
            string trimmed = cultureFamily.Trim();
            if (trimmed.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring("Culture_".Length);
            switch (trimmed.ToLowerInvariant())
            {
                case "china":
                case "huaxia":
                case "aosong":
                case "shanhai":
                case "emperor":
                    return "Huaxia";
                case "egypt":
                case "arab":
                    return "Arab";
                case "persepolis":
                case "persia":
                    return "Persepolis";
                case "roma":
                case "roman":
                case "greek":
                    return "Roma";
                case "frankish":
                case "french":
                    return "Frankish";
                case "germanic":
                case "german":
                    return "Germanic";
                case "viking":
                case "norse":
                    return "Viking";
                case "slavonic":
                case "russian":
                    return "Slavonic";
                case "western":
                case "english":
                    return "Western";
                case "youmu":
                case "mongol":
                case "turkic":
                    return "Youmu";
                case "manzhou":
                case "jurchen":
                    return "Manzhou";
                case "xizang":
                case "tibet":
                    return "Xizang";
                case "japan":
                    return "Japan";
                case "india":
                    return "India";
                default:
                    return trimmed;
            }
        }

        /// <summary>
        /// Returns the localized Chinese CK3 title name for <paramref name="tplId"/>, honoring CK3 cultural_names
        /// for <paramref name="cultureFamily"/> when available. Returns null for 0 or impassable terrain blocks.
        /// </summary>
        public string GetName(ushort tplId, bool useDuchies, string cultureFamily = null)
        {
            if (tplId == 0 || IsImpassable(tplId, useDuchies)) return null;
            string[] table = useDuchies ? duchyNames : countyNames;
            if (table == null || tplId >= table.Length) return null;

            if (!string.IsNullOrWhiteSpace(cultureFamily) && familyIndex != null)
            {
                string bucket = NormalizeCultureBucket(cultureFamily);
                if (!string.IsNullOrEmpty(bucket) && familyIndex.TryGetValue(bucket, out int fIdx))
                {
                    var exo = useDuchies ? duchyExonyms : countyExonyms;
                    if (exo != null && exo.TryGetValue((tplId << 8) | fIdx, out string exonym) &&
                        !string.IsNullOrWhiteSpace(exonym))
                        return exonym;
                }
            }

            string baseName = table[tplId];
            return string.IsNullOrWhiteSpace(baseName) ? null : baseName;
        }

        /// <summary>
        /// Samples the CK3 template ID (county/duchy or impassable block) for an ORBIS Earth tile at (tileX, tileY)
        /// in south-first coordinates. Uses majority voting when downsampling and nearest-center when matching/upsampling.
        /// </summary>
        public ushort Sample(int worldWidth, int worldHeight, int tileX, int tileY, bool useDuchies)
        {
            int fx0 = (int)((long)tileX * FullWidth / worldWidth);
            int fx1 = (int)((long)(tileX + 1) * FullWidth / worldWidth);
            int fy0 = (int)((long)tileY * FullHeight / worldHeight);
            int fy1 = (int)((long)(tileY + 1) * FullHeight / worldHeight);
            if (fx1 <= fx0) fx1 = fx0 + 1;
            if (fy1 <= fy0) fy1 = fy0 + 1;

            if (fx1 <= CropX0 || fx0 >= CropX0 + CropWidth || fy1 <= CropY0 || fy0 >= CropY0 + CropHeight)
                return 0;

            if (worldWidth >= FullWidth && worldHeight >= FullHeight)
            {
                int cx = Math.Min(FullWidth - 1, (int)(((tileX + 0.5) * FullWidth) / worldWidth));
                int cy = Math.Min(FullHeight - 1, (int)(((tileY + 0.5) * FullHeight) / worldHeight));
                return AtMapped(cx, cy, useDuchies);
            }

            // Downsampling footprint majority vote (zero allocation on stack)
            Span<ushort> ids = stackalloc ushort[64];
            Span<ushort> counts = stackalloc ushort[64];
            int distinct = 0, nonZero = 0;
            int xStart = Math.Max(CropX0, fx0), xEnd = Math.Min(CropX0 + CropWidth, fx1);
            int yStart = Math.Max(CropY0, fy0), yEnd = Math.Min(CropY0 + CropHeight, fy1);
            int stepX = Math.Max(1, (fx1 - fx0) >> 2);
            int stepY = Math.Max(1, (fy1 - fy0) >> 2);
            int total = 0;

            for (int fy = fy0; fy < fy1; fy += stepY)
            {
                bool inY = fy >= yStart && fy < yEnd;
                for (int fx = fx0; fx < fx1; fx += stepX)
                {
                    total++;
                    if (!inY || fx < xStart || fx >= xEnd) continue;
                    ushort cid = At(fx, fy);
                    if (cid == 0) continue;
                    ushort key = useDuchies ? countyToDuchy[cid] : cid;
                    nonZero++;
                    int slot = -1;
                    for (int k = 0; k < distinct; k++)
                    {
                        if (ids[k] == key) { slot = k; break; }
                    }
                    if (slot >= 0) counts[slot]++;
                    else if (distinct < ids.Length)
                    {
                        ids[distinct] = key;
                        counts[distinct] = 1;
                        distinct++;
                    }
                }
            }

            // Require at least ~35% template coverage in the downsampled cell so outside-Eurasia borders stay clean
            if (nonZero == 0 || nonZero * 3 < total) return 0;
            ushort bestId = 0;
            int bestCount = 0;
            for (int k = 0; k < distinct; k++)
            {
                if (counts[k] > bestCount || (counts[k] == bestCount && ids[k] < bestId))
                {
                    bestCount = counts[k];
                    bestId = ids[k];
                }
            }
            return bestId;
        }

        /// <summary>
        /// Resolves the dominant CK3 template ID for an existing NaturalProvince on Earth by voting across its tiles.
        /// </summary>
        public ushort ResolveForProvince(
            NaturalProvinceMap provinces, int worldWidth, int worldHeight, int provinceId, out bool isImpassable)
        {
            isImpassable = false;
            if (provinces == null || provinceId <= 0) return 0;
            var tiles = provinces.TilesOf(provinceId);
            if (tiles == null || tiles.Count == 0) return 0;
            bool useDuchies = UseDuchiesForWidth(worldWidth);

            // Fast path for single-tile or very small provinces
            if (tiles.Count == 1)
            {
                int t0 = tiles[0];
                ushort id0 = Sample(worldWidth, worldHeight, t0 % worldWidth, t0 / worldWidth, useDuchies);
                isImpassable = IsImpassable(id0, useDuchies);
                return id0;
            }

            Span<ushort> keys = stackalloc ushort[32];
            Span<int> counts = stackalloc int[32];
            int distinct = 0;
            int step = tiles.Count > 128 ? Math.Max(1, tiles.Count / 64) : 1;
            int sampled = 0, hits = 0;
            for (int i = 0; i < tiles.Count; i += step)
            {
                sampled++;
                int t = tiles[i];
                ushort id = Sample(worldWidth, worldHeight, t % worldWidth, t / worldWidth, useDuchies);
                if (id == 0) continue;
                hits++;
                int slot = -1;
                for (int k = 0; k < distinct; k++)
                {
                    if (keys[k] == id) { slot = k; break; }
                }
                if (slot >= 0) counts[slot]++;
                else if (distinct < keys.Length)
                {
                    keys[distinct] = id;
                    counts[distinct] = 1;
                    distinct++;
                }
            }

            if (hits == 0 || hits * 2 < sampled) return 0;
            ushort best = 0;
            int bestCnt = 0;
            for (int k = 0; k < distinct; k++)
            {
                if (counts[k] > bestCnt || (counts[k] == bestCnt && keys[k] < best))
                {
                    bestCnt = counts[k];
                    best = keys[k];
                }
            }
            isImpassable = IsImpassable(best, useDuchies);
            return best;
        }
    }
}
