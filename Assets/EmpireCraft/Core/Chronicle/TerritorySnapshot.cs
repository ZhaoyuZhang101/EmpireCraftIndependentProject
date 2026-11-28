using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EmpireCraft.Core
{
    // 7-layer geopolitical semantic classification used by both the Wikipedia infobox
    // thumbnail map and the Section 4 large interactive territory change map.
    public enum MapRelationKind : byte
    {
        Ocean = 0,
        Unclaimed = 1,
        CoreDirect = 2,        // 朝廷直辖的本土 (imperial core / capital province)
        DynastyOther = 3,      // 王朝其他领土 (other direct territory)
        VassalFief = 4,        // 封国·藩镇·都护府 (enfeoffed realms, circuits, protectorates)
        TributaryExternal = 5, // 朝贡国·其他附庸（在边界外）
        Neighbor = 6           // 邻国（灰色深浅区分）
    }

    public struct SnapshotPolityEntry
    {
        public int PolityId;           // NationChronicle PolityId (-1 if unlinked)
        public int RealmId;            // Underlying EmpireWorld Realm.Id
        public string NameAtTime;      // Realm name at snapshot time
        public MapRelationKind Relation;
        public string SubRoleLabel;    // e.g. "王朝本土" / "藩王" / "都护府" / "朝贡国" / "邻国"
        public short CityCount;
    }

    // Compact cropped RLE historical map snapshot (~1.5–4 KB each) capturing a polity's
    // direct core, other territory, vassals/fiefs, external tributaries, capital, and
    // neighboring realms at a specific historical milestone (Founding / Peak / BeforeFall / Present).
    public sealed class TerritorySnapshot
    {
        public int Month;
        public int CapitalTile = -1;
        public string CapitalName = "";
        public int DirectProvinces;
        public int DirectTiles;
        public int VassalRealmCount;
        public int VassalProvinces;
        public int TributaryCount;
        public ulong TerritoryHash;

        // Cropped world-tile window (BoxX in [0, worldW), wraps horizontally across date line).
        public short BoxX, BoxY, BoxW, BoxH;

        // Palette[0] = Ocean, Palette[1] = Unclaimed, Palette[2..N-1] = realms inside the window.
        public List<SnapshotPolityEntry> Palette = new List<SnapshotPolityEntry>();

        // RLE byte stream of (byte paletteIndex, ushort runLength) pairs covering BoxW * BoxH cells.
        public byte[] RleRuns = Array.Empty<byte>();

        public int Score => DirectTiles * 2 + VassalProvinces * 6 + TributaryCount * 2;
        public bool HasTerritory => DirectTiles > 0 && BoxW > 0 && BoxH > 0 && RleRuns != null && RleRuns.Length > 0;

        public TerritorySnapshot Clone()
        {
            return new TerritorySnapshot
            {
                Month = Month,
                CapitalTile = CapitalTile,
                CapitalName = CapitalName,
                DirectProvinces = DirectProvinces,
                DirectTiles = DirectTiles,
                VassalRealmCount = VassalRealmCount,
                VassalProvinces = VassalProvinces,
                TributaryCount = TributaryCount,
                TerritoryHash = TerritoryHash,
                BoxX = BoxX,
                BoxY = BoxY,
                BoxW = BoxW,
                BoxH = BoxH,
                Palette = new List<SnapshotPolityEntry>(Palette),
                RleRuns = RleRuns != null ? (byte[])RleRuns.Clone() : Array.Empty<byte>()
            };
        }

        public static TerritorySnapshot Capture(
            EmpireWorld w,
            Realm subject,
            int subjectPolityId,
            Func<int, int> polityIdOfRealm)
        {
            if (w == null || subject == null || subject.Cities.Count == 0) return null;

            int worldW = w.Width, worldH = w.Height;
            var realmRelation = new Dictionary<int, (MapRelationKind kind, string role)>();
            var directTileSet = new List<int>(subject.CountZones());
            int directProvinces = 0, directTiles = 0, vassalRealms = 0, vassalProvinces = 0, tributaries = 0;

            // 1. Classify subject, empire members/vassals, and external tributaries.
            Empire empire = null;
            if (PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) && subject.GetOrCreate(true) != null)
            {
                try { empire = subject.GetEmpire(); } catch { empire = null; }
            }

            // Is this subject the head of an empire (core kingdom)?
            bool isEmpireCore = empire != null && empire.Alive && empire.CoreKingdom == subject;
            if (isEmpireCore)
            {
                realmRelation[subject.Id] = (MapRelationKind.CoreDirect, "朝廷直辖本土");
                try
                {
                    if (empire.kingdoms_list != null)
                    {
                        foreach (var member in empire.kingdoms_list)
                        {
                            if (member == null || !member.Alive || member == subject) continue;
                            string role = "封国·藩镇";
                            try
                            {
                                if (empire.data?.jimi_chiefs != null && empire.data.jimi_chiefs.ContainsKey(member.Key))
                                    role = "羁縻都护府";
                            }
                            catch { }
                            realmRelation[member.Id] = (MapRelationKind.VassalFief, role);
                            vassalRealms++;
                            vassalProvinces += member.Cities.Count(c => c.Alive);
                        }
                    }
                    if (empire.data?.taken_Kingdoms != null)
                    {
                        foreach (long key in empire.data.taken_Kingdoms)
                        {
                            var trib = w.RealmByKey(key);
                            if (trib == null || !trib.Alive || trib == subject || realmRelation.ContainsKey(trib.Id)) continue;
                            realmRelation[trib.Id] = (MapRelationKind.TributaryExternal, "朝贡国");
                            tributaries++;
                        }
                    }
                    if (empire.data?.given_Kingdoms != null)
                    {
                        foreach (long key in empire.data.given_Kingdoms)
                        {
                            var trib = w.RealmByKey(key);
                            if (trib == null || !trib.Alive || trib == subject || realmRelation.ContainsKey(trib.Id)) continue;
                            realmRelation[trib.Id] = (MapRelationKind.TributaryExternal, "岁币附庸");
                            tributaries++;
                        }
                    }
                }
                catch { }
            }
            else
            {
                realmRelation[subject.Id] = (MapRelationKind.CoreDirect, "王朝本土");
            }

            // Collect all focus tiles (subject + vassals + tributaries) to compute tight date-line-safe BBox.
            var focusTiles = new List<int>(256);
            int capitalCityId = subject.Capital != null && subject.Capital.Alive ? subject.Capital.Id : -1;
            int capitalTile = subject.Capital != null && subject.Capital.Alive ? subject.Capital.Tile : -1;
            string capitalName = subject.Capital != null && subject.Capital.Alive ? (subject.Capital.Name ?? "") : "";

            foreach (var c in subject.Cities)
            {
                if (!c.Alive) continue;
                directProvinces++;
                directTiles += c.Tiles.Count;
                for (int i = 0; i < c.Tiles.Count; i++) focusTiles.Add(c.Tiles[i]);
            }
            if (directTiles == 0) return null;

            foreach (var kv in realmRelation)
            {
                if (kv.Key == subject.Id) continue;
                var r = kv.Key >= 0 && kv.Key < w.Realms.Count ? w.Realms[kv.Key] : null;
                if (r == null || !r.Alive) continue;
                foreach (var c in r.Cities)
                {
                    if (!c.Alive) continue;
                    for (int i = 0; i < c.Tiles.Count; i++) focusTiles.Add(c.Tiles[i]);
                }
            }

            ComputeWrappedBox(focusTiles, worldW, worldH, out int boxX, out int boxY, out int boxW, out int boxH);

            // 2. Build deterministic palette:
            //    0 = Ocean, 1 = Unclaimed, 2 = Subject CoreDirect, 3 = Subject DynastyOther, 4+ = Vassals/Tributaries/Neighbors.
            var palette = new List<SnapshotPolityEntry>(24)
            {
                new SnapshotPolityEntry { PolityId = -1, RealmId = -1, NameAtTime = "", Relation = MapRelationKind.Ocean, SubRoleLabel = "" },
                new SnapshotPolityEntry { PolityId = -1, RealmId = -1, NameAtTime = "", Relation = MapRelationKind.Unclaimed, SubRoleLabel = "" },
                new SnapshotPolityEntry
                {
                    PolityId = subjectPolityId,
                    RealmId = subject.Id,
                    NameAtTime = subject.Name ?? "",
                    Relation = MapRelationKind.CoreDirect,
                    SubRoleLabel = isEmpireCore ? "朝廷直辖本土" : "王朝本土",
                    CityCount = (short)Math.Min(short.MaxValue, directProvinces)
                },
                new SnapshotPolityEntry
                {
                    PolityId = subjectPolityId,
                    RealmId = subject.Id,
                    NameAtTime = subject.Name ?? "",
                    Relation = MapRelationKind.DynastyOther,
                    SubRoleLabel = "王朝其他领土",
                    CityCount = (short)Math.Min(short.MaxValue, directProvinces)
                }
            };

            // Map non-subject Realm.Id -> palette index (assigned in deterministic scan order).
            var realmToPalette = new Dictionary<int, byte>();
            var raw = new byte[boxW * boxH];
            ulong hash = 1469598103934665603UL;

            // Determine which cities of the subject count as "CoreDirect" vs "DynastyOther":
            // If subject has >= 4 cities, capital + cities adjacent to capital (or top 40% nearest capital) are CoreDirect,
            // remaining cities are DynastyOther — matching reference screenshot's deep green core + medium green provinces.
            HashSet<int> coreCityIds = null;
            if (directProvinces >= 4 && capitalTile >= 0)
            {
                coreCityIds = new HashSet<int> { capitalCityId };
                var ordered = subject.Cities
                    .Where(c => c.Alive && c.Id != capitalCityId)
                    .OrderBy(c => w.Distance(c.Tile, capitalTile))
                    .ThenBy(c => c.Id)
                    .ToList();
                int coreExtra = Math.Max(1, ordered.Count / 3);
                for (int i = 0; i < coreExtra && i < ordered.Count; i++) coreCityIds.Add(ordered[i].Id);
            }

            var tileCity = w.TileCity;
            var cities = w.Cities;
            for (int dy = 0; dy < boxH; dy++)
            {
                int ty = boxY + dy;
                int rowBase = dy * boxW;
                for (int dx = 0; dx < boxW; dx++)
                {
                    int tx = (boxX + dx) % worldW;
                    int tile = ty * worldW + tx;
                    byte idx;
                    if (!w.Claimable(tile))
                    {
                        idx = 0; // Ocean
                    }
                    else
                    {
                        int cid = tileCity[tile];
                        var city = cid >= 0 && cid < cities.Count ? cities[cid] : null;
                        var owner = city != null && city.Alive ? city.Realm : null;
                        if (owner == null || !owner.Alive)
                        {
                            idx = 1; // Unclaimed
                        }
                        else if (owner.Id == subject.Id)
                        {
                            bool isCore = coreCityIds == null || coreCityIds.Contains(city.Id);
                            idx = isCore ? (byte)2 : (byte)3;
                            unchecked { hash ^= (ulong)(tile * 31 + idx); hash *= 1099511628211UL; }
                        }
                        else
                        {
                            if (!realmToPalette.TryGetValue(owner.Id, out idx))
                            {
                                if (palette.Count < 254)
                                {
                                    idx = (byte)palette.Count;
                                    MapRelationKind rel = MapRelationKind.Neighbor;
                                    string role = "邻国";
                                    if (realmRelation.TryGetValue(owner.Id, out var info)) { rel = info.kind; role = info.role; }
                                    int pid = polityIdOfRealm != null ? polityIdOfRealm(owner.Id) : -1;
                                    palette.Add(new SnapshotPolityEntry
                                    {
                                        PolityId = pid,
                                        RealmId = owner.Id,
                                        NameAtTime = owner.Name ?? "",
                                        Relation = rel,
                                        SubRoleLabel = role,
                                        CityCount = (short)Math.Min(short.MaxValue, owner.Cities.Count(c => c.Alive))
                                    });
                                    realmToPalette[owner.Id] = idx;
                                }
                                else idx = 1;
                            }
                            if (palette[idx].Relation == MapRelationKind.VassalFief || palette[idx].Relation == MapRelationKind.TributaryExternal)
                            {
                                unchecked { hash ^= (ulong)(tile * 37 + (int)palette[idx].Relation); hash *= 1099511628211UL; }
                            }
                        }
                    }
                    raw[rowBase + dx] = idx;
                }
            }

            return new TerritorySnapshot
            {
                Month = w.Month,
                CapitalTile = capitalTile,
                CapitalName = capitalName,
                DirectProvinces = directProvinces,
                DirectTiles = directTiles,
                VassalRealmCount = vassalRealms,
                VassalProvinces = vassalProvinces,
                TributaryCount = tributaries,
                TerritoryHash = hash,
                BoxX = (short)boxX,
                BoxY = (short)boxY,
                BoxW = (short)boxW,
                BoxH = (short)boxH,
                Palette = palette,
                RleRuns = EncodeRle(raw)
            };
        }

        // Date-line-aware minimal horizontal arc + vertical bounds with generous neighbor context.
        static void ComputeWrappedBox(List<int> tiles, int worldW, int worldH, out int boxX, out int boxY, out int boxW, out int boxH)
        {
            int minY = worldH - 1, maxY = 0;
            var xs = new List<int>(tiles.Count);
            for (int i = 0; i < tiles.Count; i++)
            {
                int t = tiles[i];
                int x = t % worldW, y = t / worldW;
                xs.Add(x);
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            xs.Sort();
            // Find the largest empty longitude gap so we wrap cleanly around the date line if needed.
            int bestGap = -1, bestGapStart = 0;
            for (int i = 0; i < xs.Count; i++)
            {
                int a = xs[i];
                int b = i + 1 < xs.Count ? xs[i + 1] : xs[0] + worldW;
                int gap = b - a;
                if (gap > bestGap) { bestGap = gap; bestGapStart = (b % worldW); }
            }
            int spanX = Math.Max(1, worldW - Math.Max(0, bestGap - 1));
            int spanY = Math.Max(1, maxY - minY + 1);
            int padX = Math.Max(8, spanX / 3);
            int padY = Math.Max(5, spanY / 3);

            int totalW = Math.Min(worldW, spanX + padX * 2);
            int totalH = Math.Min(worldH, spanY + padY * 2);
            // Keep roughly 2:1 landscape proportions so infobox and section-4 maps look balanced.
            if (totalW < totalH * 2) totalW = Math.Min(worldW, totalH * 2);
            if (totalH * 3 < totalW) totalH = Math.Min(worldH, totalW / 2);

            int extraX = Math.Max(0, (totalW - spanX) / 2);
            int startX = ((bestGapStart - extraX) % worldW + worldW) % worldW;
            int centerY = (minY + maxY) / 2;
            int startY = Math.Max(0, Math.Min(worldH - totalH, centerY - totalH / 2));

            boxX = startX;
            boxY = startY;
            boxW = Math.Max(8, totalW);
            boxH = Math.Max(8, totalH);
        }

        public static byte[] EncodeRle(byte[] grid)
        {
            if (grid == null || grid.Length == 0) return Array.Empty<byte>();
            using var ms = new MemoryStream(Math.Max(64, grid.Length / 4));
            int i = 0, n = grid.Length;
            while (i < n)
            {
                byte val = grid[i];
                int run = 1;
                while (i + run < n && grid[i + run] == val && run < 65535) run++;
                ms.WriteByte(val);
                ms.WriteByte((byte)(run & 0xFF));
                ms.WriteByte((byte)((run >> 8) & 0xFF));
                i += run;
            }
            return ms.ToArray();
        }

        public byte[] DecodeGrid()
        {
            int total = Math.Max(0, BoxW * BoxH);
            var grid = new byte[total];
            if (RleRuns == null || RleRuns.Length < 3 || total == 0) return grid;
            int pos = 0;
            for (int i = 0; i + 2 < RleRuns.Length && pos < total; i += 3)
            {
                byte val = RleRuns[i];
                int run = RleRuns[i + 1] | (RleRuns[i + 2] << 8);
                int end = Math.Min(total, pos + run);
                for (int k = pos; k < end; k++) grid[k] = val;
                pos = end;
            }
            return grid;
        }

        // Lookup decoded relation at arbitrary world tile (returns Ocean/Unclaimed if outside snapshot box).
        public byte SampleAtWorldTile(byte[] decodedGrid, int worldW, int tx, int ty)
        {
            if (decodedGrid == null || ty < BoxY || ty >= BoxY + BoxH) return 0;
            int dx = (tx - BoxX + worldW) % worldW;
            if (dx >= BoxW) return 0;
            return decodedGrid[(ty - BoxY) * BoxW + dx];
        }

        public void Write(BinaryWriter b)
        {
            b.Write(Month);
            b.Write(CapitalTile);
            b.Write(CapitalName ?? "");
            b.Write(DirectProvinces);
            b.Write(DirectTiles);
            b.Write(VassalRealmCount);
            b.Write(VassalProvinces);
            b.Write(TributaryCount);
            b.Write(TerritoryHash);
            b.Write(BoxX); b.Write(BoxY); b.Write(BoxW); b.Write(BoxH);
            b.Write(Palette.Count);
            for (int i = 0; i < Palette.Count; i++)
            {
                var e = Palette[i];
                b.Write(e.PolityId);
                b.Write(e.RealmId);
                b.Write(e.NameAtTime ?? "");
                b.Write((byte)e.Relation);
                b.Write(e.SubRoleLabel ?? "");
                b.Write(e.CityCount);
            }
            b.Write(RleRuns != null ? RleRuns.Length : 0);
            if (RleRuns != null && RleRuns.Length > 0) b.Write(RleRuns);
        }

        public static TerritorySnapshot Read(BinaryReader b)
        {
            var s = new TerritorySnapshot
            {
                Month = b.ReadInt32(),
                CapitalTile = b.ReadInt32(),
                CapitalName = b.ReadString(),
                DirectProvinces = b.ReadInt32(),
                DirectTiles = b.ReadInt32(),
                VassalRealmCount = b.ReadInt32(),
                VassalProvinces = b.ReadInt32(),
                TributaryCount = b.ReadInt32(),
                TerritoryHash = b.ReadUInt64(),
                BoxX = b.ReadInt16(),
                BoxY = b.ReadInt16(),
                BoxW = b.ReadInt16(),
                BoxH = b.ReadInt16()
            };
            int pCount = b.ReadInt32();
            s.Palette = new List<SnapshotPolityEntry>(Math.Max(0, pCount));
            for (int i = 0; i < pCount; i++)
            {
                s.Palette.Add(new SnapshotPolityEntry
                {
                    PolityId = b.ReadInt32(),
                    RealmId = b.ReadInt32(),
                    NameAtTime = b.ReadString(),
                    Relation = (MapRelationKind)b.ReadByte(),
                    SubRoleLabel = b.ReadString(),
                    CityCount = b.ReadInt16()
                });
            }
            int rLen = b.ReadInt32();
            s.RleRuns = rLen > 0 ? b.ReadBytes(rLen) : Array.Empty<byte>();
            return s;
        }
    }
}
