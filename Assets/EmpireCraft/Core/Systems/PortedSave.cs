using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // The ported systems' state in a save. The mod wrote it beside the base game's save as one file
    // (DataManager.SaveAll: every realm's, city's, person's, war's and clan's extra data, the empires and their titles,
    // offices, wilderness, settlements, roads, decisions, companies, the systems' own records) and read it back after
    // the base game had rebuilt its world (DataManager.LoadAll). Here that file rides inside the core's save section
    // (EmpireSave, version 8), compressed, after the base layout.
    //
    // The ported systems keep their state in statics that belong to the current world (they are reset when another
    // world becomes current, see WorldSwitch), so only the current world has any to write. A loaded world keeps the
    // state it was saved with until it becomes current (EmpireWorld.Activate), and then it is put back.
    //
    // The mod's save and load go through a file in a folder; a folder of their own under the system's temporary folder
    // is made for each and removed after.
    public static class PortedSave
    {
        public static bool Applies(EmpireWorld w) => PortedSystems.Enabled && w != null && ReferenceEquals(EmpireWorld.Current, w);

        // The last census may predate a dismissal or appointment. Save the actual links.
        static bool Local(EmpireWorld w, City c, Person p) =>
            c != null && p != null && p.City == c && w.CityByKey(c.Id) == c && w.PersonByKey(p.Id) == p;

        internal static bool HasCityLeaders(EmpireWorld w) => w.Cities.Exists(c => Local(w, c, c.Leader));

        internal static Dictionary<int, int> CityLeadersOf(EmpireWorld w)
        {
            Dictionary<int, int> result = null;
            foreach (var c in w.Cities)
                if (Local(w, c, c.Leader)) (result ??= new Dictionary<int, int>()).Add(c.Id, c.Leader.Id);
            return result;
        }

        internal static void RestoreCityLeaders(EmpireWorld w, Dictionary<int, int> leaders)
        {
            if (leaders == null) return;
            foreach (var pair in leaders)
            {
                var city = w.CityByKey(pair.Key);
                var person = w.PersonByKey(pair.Value);
                // Reattach directly. SetLeader would also replace a freight captain.
                if (Local(w, city, person)) city.Leader = person;
            }
        }

        // A standalone world only needs the local links. Keep the existing compressed
        // JSON section and avoid importing unrelated static systems on activation.
        static bool RestoreLeadersOnly(EmpireWorld w, byte[] packed)
        {
            // Probe only the opening tokens. A full save usually starts with
            // actorsExtraData, so this never needs an expanded copy in RAM.
            using var stream = new GZipStream(new MemoryStream(packed, false), CompressionMode.Decompress);
            using var text = new StreamReader(stream, Encoding.UTF8);
            using var reader = new JsonTextReader(text);
            try
            {
                if (!reader.Read() || reader.TokenType != JsonToken.StartObject ||
                    !reader.Read() || reader.TokenType != JsonToken.PropertyName ||
                    (string)reader.Value != nameof(SaveData.city_leaders)) return false;
                if (!reader.Read() || reader.TokenType != JsonToken.StartObject) return false;
                var links = JsonSerializer.CreateDefault().Deserialize<Dictionary<int, int>>(reader);
                if (!reader.Read() || reader.TokenType != JsonToken.EndObject || reader.Read()) return false;
                RestoreCityLeaders(w, links);
                return true;
            }
            catch (JsonException) { return false; } // DataManager handles malformed save files.
        }

        public static byte[] Capture(EmpireWorld w)
        {
            if (!Applies(w))
            {
                var links = w == null ? null : CityLeadersOf(w);
                if (links == null) return Array.Empty<byte>();
                using var leaders = new MemoryStream(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { city_leaders = links })));
                return Pack(leaders);
            }
            string folder = Folder();
            try
            {
                DataManager.SaveAll(folder);
                string file = Path.Combine(folder, DataManager.EmpireCraftSaveFileName);
                if (!File.Exists(file)) return Array.Empty<byte>();
                using var input = File.OpenRead(file);
                return Pack(input);
            }
            finally { Remove(folder); }
        }

        public static void Restore(EmpireWorld w, byte[] packed)
        {
            if (packed == null || packed.Length == 0 || !ReferenceEquals(EmpireWorld.Current, w)) return;
            if (RestoreLeadersOnly(w, packed)) return;
            string folder = Folder();
            try
            {
                using (var output = File.Create(Path.Combine(folder, DataManager.EmpireCraftSaveFileName)))
                    Unpack(packed, output);
                DataManager.LoadAll(folder);
                ProvincialEconomy.Restore(w);
            }
            finally { Remove(folder); }
        }

        static string Folder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "EmpireCraftSave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        static void Remove(string folder)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // A long campaign can expand beyond the CLR byte[] limit even when
        // core.ecs is only 200 MB. Keep the same v8 gzip member on disk,
        // streaming the raw side in both directions. Only the compressed
        // section participates in the outer format's 32-bit length limit.
        internal static byte[] Pack(Stream raw)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
                raw.CopyTo(gzip, 1 << 16);
            return output.ToArray();
        }

        internal static void Unpack(byte[] packed,Stream output)
        {
            using var input = new GZipStream(new MemoryStream(packed, false), CompressionMode.Decompress);
            input.CopyTo(output, 1 << 16);
        }
    }
}
