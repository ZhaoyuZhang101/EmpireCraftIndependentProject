using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // Per-world state container for all AncientWarfare 3.0 (AW3) fusion modules.
    // Replaces AW3's 90 SQLite [TableDef] tables with pure C# deterministic in-memory
    // dictionaries serialized as a single compressed EmpireSave v10 section — zero static
    // cross-world leaks, zero native SQLite DLLs, and deterministic across saves/replays.
    public sealed class AW3State
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;

        // Culture-level feature overrides (cultureFamily -> enabled) for editor / runtime control.
        // Defaults are governed by AW3FeatureGate (Huaxia enabled by default; others opt-in via CultureRule).
        public Dictionary<string, bool> CultureFeatureOverrides = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // Audit trail of AW3 fusion events bridged into NationChronicle (PolityId -> count).
        public Dictionary<int, int> BridgedEventCounts = new Dictionary<int, int>();

        // Monotonic deterministic ID generator scoped strictly to this world's AW3 records
        // (schools, careers, exam sessions, bureaus, treaties, etc. added in Phases 1–3).
        public long NextRecordId = 1;

        // Extensible versioned module payloads populated incrementally across Phases 1–3
        // (kept null/empty when unused so bare worlds never bloat saves).
        public Dictionary<string, string> ModulePayloads = new Dictionary<string, string>(StringComparer.Ordinal);

        [JsonIgnore]
        public bool HasData =>
            CultureFeatureOverrides.Count > 0 ||
            BridgedEventCounts.Count > 0 ||
            ModulePayloads.Count > 0 ||
            NextRecordId > 1;

        public long TakeId() => NextRecordId++;

        public void Clear()
        {
            SchemaVersion = CurrentSchemaVersion;
            CultureFeatureOverrides.Clear();
            BridgedEventCounts.Clear();
            ModulePayloads.Clear();
            NextRecordId = 1;
        }

        public byte[] EncodeCompressed()
        {
            if (!HasData) return Array.Empty<byte>();
            var dto = new SerializedDto
            {
                SchemaVersion = SchemaVersion,
                NextRecordId = NextRecordId,
                CultureFeatureOverrides = SortDict(CultureFeatureOverrides),
                BridgedEventCounts = SortDict(BridgedEventCounts),
                ModulePayloads = SortDict(ModulePayloads)
            };
            string json = JsonConvert.SerializeObject(dto, Formatting.None);
            byte[] utf8 = Encoding.UTF8.GetBytes(json);
            using var ms = new MemoryStream(Math.Max(64, utf8.Length / 2));
            using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                gz.Write(utf8, 0, utf8.Length);
            return ms.ToArray();
        }

        public void DecodeCompressed(byte[] bytes)
        {
            Clear();
            if (bytes == null || bytes.Length == 0) return;
            using var src = new MemoryStream(bytes);
            using var gz = new GZipStream(src, CompressionMode.Decompress);
            using var sr = new StreamReader(gz, Encoding.UTF8);
            string json = sr.ReadToEnd();
            if (string.IsNullOrWhiteSpace(json)) return;
            var dto = JsonConvert.DeserializeObject<SerializedDto>(json);
            if (dto == null) return;
            SchemaVersion = dto.SchemaVersion > 0 ? dto.SchemaVersion : CurrentSchemaVersion;
            NextRecordId = Math.Max(1, dto.NextRecordId);
            if (dto.CultureFeatureOverrides != null)
                foreach (var kv in dto.CultureFeatureOverrides) CultureFeatureOverrides[kv.Key] = kv.Value;
            if (dto.BridgedEventCounts != null)
                foreach (var kv in dto.BridgedEventCounts) BridgedEventCounts[kv.Key] = kv.Value;
            if (dto.ModulePayloads != null)
                foreach (var kv in dto.ModulePayloads) ModulePayloads[kv.Key] = kv.Value;
        }

        static SortedDictionary<TKey, TVal> SortDict<TKey, TVal>(Dictionary<TKey, TVal> source)
        {
            var sorted = new SortedDictionary<TKey, TVal>();
            if (source != null)
                foreach (var kv in source) sorted[kv.Key] = kv.Value;
            return sorted;
        }

        sealed class SerializedDto
        {
            public int SchemaVersion;
            public long NextRecordId;
            public SortedDictionary<string, bool> CultureFeatureOverrides;
            public SortedDictionary<int, int> BridgedEventCounts;
            public SortedDictionary<string, string> ModulePayloads;
        }
    }
}
