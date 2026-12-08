using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace EmpireCraft.Core
{
    public enum PolityEventCategory : byte
    {
        Founding = 0,
        Expansion = 1,
        Capital = 2,
        Diplomacy = 3,
        Dynasty = 4,
        Culture = 5,
        Fall = 6,
        War = 7,
        Disaster = 8,
        Ruler = 9,
        Other = 10
    }

    public sealed class PolityEventEntry
    {
        public int Month;
        public PolityEventCategory Category;
        public string Text = "";
        public int TargetPolityId = -1;
        public int TargetPersonId = -1;
        public int TargetCityId = -1;
        public int WarId = -1;
    }

    public sealed class DisasterChronicleEntry
    {
        public int Month;
        public string RulerName = "";
        public string Kind = "drought"; // drought, flood, locust, pestilence, hail
        public int Level = 2;           // 2 = 中灾, 3 = 大灾
        public int CityCount = 1;
        public string RegionName = "";
    }

    public sealed class RulerReignRecord
    {
        public int Order;               // 1-based serial in this polity
        public int PersonId = -1;
        public string Name = "";
        public string TempleName = "";
        public string PosthumousName = "";
        public string EraName = "";
        public int StartMonth;
        public int EndMonth = -1;       // -1 while currently reigning
        public string AccessionKind = "继承";
        public int AccessionAge = -1;
        public bool IsAbnormalAccession;
        public string EndKind = "";     // 去世 / 驾崩 / 哗变 / 被废 / 禅让 / 亡国
        public int EndAge = -1;
        public int StartCities;
        public int MaxCities;
        public int EndCities;
        public int WarsWon;
        public int WarsLost;
    }

    public sealed class PopulationPoint
    {
        public int Month;
        public int Population;
        public int Cities;
        public int Warriors;
        public long Treasury;
    }

    public sealed class FlagChangeEntry
    {
        public int Month;
        public uint Color;
        public int BannerIconId;
        public int BannerBackgroundId;
        public string Note = "";
        // 这时挂的生成旗(PolityFlags.FlagSpec.Key)；旧档没有，界面照本国现挂的旗
        public string FlagKey = "";
    }

    public sealed class ChronicleWarSummary
    {
        public int WarId;
        public string Name = "";
        public string KindId = "";
        public int StartedMonth;
        public int EndedMonth = -1;
        public WarOutcome Outcome;
        public int MainAttackerPolityId = -1;
        public int MainDefenderPolityId = -1;
        public string MainAttackerName = "";
        public string MainDefenderName = "";
        public int AttackerCasualties;
        public int DefenderCasualties;
        public int CitiesTransferred;
        public List<string> TransferredCityNames = new List<string>();
        public List<int> AttackerPolityIds = new List<int>();
        public List<int> DefenderPolityIds = new List<int>();
    }

    // One Wikipedia article entity ("晋朝 (姜氏)", "阿尔瓦帝国", etc.).
    // Independent of Realm.Id so dynastic changes (易姓/篡位) produce distinct
    // Predecessor -> Successor encyclopedia entries with their own lifespans,
    // emperor tables, and Founding / Peak / BeforeFall territory snapshots.
    public sealed class PolityRecord
    {
        public int PolityId;
        public int RealmId = -1;
        public long EmpireRecordId = -1L;

        public string Name = "";
        public string FullName = "";
        public string CultureId = "";
        public string CultureName = "";
        public string CultureFamily = "";
        public string RegimeType = "";
        public string RegimeName = "";
        public string ReligionName = "";
        public string ScriptName = "";
        public bool IsEmpire;
        public bool IsRepublic;
        public string HeadTitle = "";

        public uint Color;
        public int BannerIconId;
        public int BannerBackgroundId;
        public int RulingClanId = -1;
        public string RulingClanName = "";

        public int FoundedMonth;
        public int EndedMonth = -1;
        public int PredecessorPolityId = -1;
        public int SuccessorPolityId = -1;
        public string FoundingNote = "";
        public string FallCause = "";
        public string FallActorName = "";
        public int FallConquerorPolityId = -1;

        public string FoundingCapitalName = "";
        public int FoundingCapitalTile = -1;
        public string LastCapitalName = "";
        public int LastCapitalTile = -1;

        // Peak historical statistics
        public int PeakMonth;
        public int PeakProvinces;
        public int PeakDirectTiles;
        public int PeakScore;
        public int PeakPopulation;
        public int PeakPopulationMonth;
        public int PeakWarriors;
        public int PeakWarriorsMonth;
        public long PeakTreasury;
        public int PeakTreasuryMonth;

        // Milestone territory maps
        public TerritorySnapshot FoundingSnapshot;
        public TerritorySnapshot PeakSnapshot;
        public TerritorySnapshot BeforeFallSnapshot;

        // Non-persisted live safety buffer so BeforeFallSnapshot is never empty
        // even when a realm's last city is transferred right before RealmEnded fires.
        [NonSerialized] public TerritorySnapshot PreFallBuffer;

        public List<RulerReignRecord> Rulers = new List<RulerReignRecord>();
        public List<DisasterChronicleEntry> Disasters = new List<DisasterChronicleEntry>();
        public List<PolityEventEntry> Events = new List<PolityEventEntry>();
        public List<PopulationPoint> PopulationHistory = new List<PopulationPoint>();
        public List<FlagChangeEntry> FlagHistory = new List<FlagChangeEntry>();
        public List<string> HeldTitles = new List<string>();

        public bool Alive => EndedMonth < 0;

        public const int SchemaVersion = 2;

        public void Write(BinaryWriter b)
        {
            b.Write(PolityId); b.Write(RealmId); b.Write(EmpireRecordId);
            b.Write(Name ?? ""); b.Write(FullName ?? ""); b.Write(CultureId ?? ""); b.Write(CultureName ?? ""); b.Write(CultureFamily ?? "");
            b.Write(RegimeType ?? ""); b.Write(RegimeName ?? ""); b.Write(ReligionName ?? ""); b.Write(ScriptName ?? "");
            b.Write(IsEmpire); b.Write(IsRepublic); b.Write(HeadTitle ?? "");
            b.Write(Color); b.Write(BannerIconId); b.Write(BannerBackgroundId);
            b.Write(RulingClanId); b.Write(RulingClanName ?? "");
            b.Write(FoundedMonth); b.Write(EndedMonth);
            b.Write(PredecessorPolityId); b.Write(SuccessorPolityId);
            b.Write(FoundingNote ?? ""); b.Write(FallCause ?? ""); b.Write(FallActorName ?? ""); b.Write(FallConquerorPolityId);
            b.Write(FoundingCapitalName ?? ""); b.Write(FoundingCapitalTile);
            b.Write(LastCapitalName ?? ""); b.Write(LastCapitalTile);
            b.Write(PeakMonth); b.Write(PeakProvinces); b.Write(PeakDirectTiles); b.Write(PeakScore);
            b.Write(PeakPopulation); b.Write(PeakPopulationMonth);
            b.Write(PeakWarriors); b.Write(PeakWarriorsMonth);
            b.Write(PeakTreasury); b.Write(PeakTreasuryMonth);

            WriteSnap(b, FoundingSnapshot);
            WriteSnap(b, PeakSnapshot);
            WriteSnap(b, BeforeFallSnapshot);

            b.Write(Rulers.Count);
            foreach (var r in Rulers)
            {
                b.Write(r.Order); b.Write(r.PersonId); b.Write(r.Name ?? "");
                b.Write(r.TempleName ?? ""); b.Write(r.PosthumousName ?? ""); b.Write(r.EraName ?? "");
                b.Write(r.StartMonth); b.Write(r.EndMonth);
                b.Write(r.AccessionKind ?? ""); b.Write(r.AccessionAge); b.Write(r.IsAbnormalAccession);
                b.Write(r.EndKind ?? ""); b.Write(r.EndAge);
                b.Write(r.StartCities); b.Write(r.MaxCities); b.Write(r.EndCities);
                b.Write(r.WarsWon); b.Write(r.WarsLost);
            }
            b.Write(Disasters.Count);
            foreach (var d in Disasters)
            {
                b.Write(d.Month); b.Write(d.RulerName ?? ""); b.Write(d.Kind ?? "");
                b.Write(d.Level); b.Write(d.CityCount); b.Write(d.RegionName ?? "");
            }
            b.Write(Events.Count);
            foreach (var ev in Events)
            {
                b.Write(ev.Month); b.Write((byte)ev.Category); b.Write(ev.Text ?? "");
                b.Write(ev.TargetPolityId); b.Write(ev.TargetPersonId); b.Write(ev.TargetCityId); b.Write(ev.WarId);
            }
            b.Write(PopulationHistory.Count);
            foreach (var pt in PopulationHistory)
            {
                b.Write(pt.Month); b.Write(pt.Population); b.Write(pt.Cities); b.Write(pt.Warriors); b.Write(pt.Treasury);
            }
            b.Write(FlagHistory.Count);
            foreach (var f in FlagHistory)
            {
                b.Write(f.Month); b.Write(f.Color); b.Write(f.BannerIconId); b.Write(f.BannerBackgroundId); b.Write(f.Note ?? ""); b.Write(f.FlagKey ?? "");
            }
            b.Write(HeldTitles.Count);
            foreach (var t in HeldTitles) b.Write(t ?? "");
        }

        public static PolityRecord Read(BinaryReader b, int schema = SchemaVersion)
        {
            var p = new PolityRecord
            {
                PolityId = b.ReadInt32(), RealmId = b.ReadInt32(), EmpireRecordId = b.ReadInt64(),
                Name = b.ReadString(), FullName = b.ReadString(), CultureId = b.ReadString(), CultureName = b.ReadString(), CultureFamily = b.ReadString(),
                RegimeType = b.ReadString(), RegimeName = b.ReadString(), ReligionName = b.ReadString(), ScriptName = b.ReadString(),
                IsEmpire = b.ReadBoolean(), IsRepublic = b.ReadBoolean(), HeadTitle = b.ReadString(),
                Color = b.ReadUInt32(), BannerIconId = b.ReadInt32(), BannerBackgroundId = b.ReadInt32(),
                RulingClanId = b.ReadInt32(), RulingClanName = b.ReadString(),
                FoundedMonth = b.ReadInt32(), EndedMonth = b.ReadInt32(),
                PredecessorPolityId = b.ReadInt32(), SuccessorPolityId = b.ReadInt32(),
                FoundingNote = b.ReadString(), FallCause = b.ReadString(), FallActorName = b.ReadString(), FallConquerorPolityId = b.ReadInt32(),
                FoundingCapitalName = b.ReadString(), FoundingCapitalTile = b.ReadInt32(),
                LastCapitalName = b.ReadString(), LastCapitalTile = b.ReadInt32(),
                PeakMonth = b.ReadInt32(), PeakProvinces = b.ReadInt32(), PeakDirectTiles = b.ReadInt32(), PeakScore = b.ReadInt32(),
                PeakPopulation = b.ReadInt32(), PeakPopulationMonth = b.ReadInt32(),
                PeakWarriors = b.ReadInt32(), PeakWarriorsMonth = b.ReadInt32(),
                PeakTreasury = b.ReadInt64(), PeakTreasuryMonth = b.ReadInt32(),
                FoundingSnapshot = ReadSnap(b),
                PeakSnapshot = ReadSnap(b),
                BeforeFallSnapshot = ReadSnap(b)
            };
            int n = b.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                p.Rulers.Add(new RulerReignRecord
                {
                    Order = b.ReadInt32(), PersonId = b.ReadInt32(), Name = b.ReadString(),
                    TempleName = b.ReadString(), PosthumousName = b.ReadString(), EraName = b.ReadString(),
                    StartMonth = b.ReadInt32(), EndMonth = b.ReadInt32(),
                    AccessionKind = b.ReadString(), AccessionAge = b.ReadInt32(), IsAbnormalAccession = b.ReadBoolean(),
                    EndKind = b.ReadString(), EndAge = b.ReadInt32(),
                    StartCities = b.ReadInt32(), MaxCities = b.ReadInt32(), EndCities = b.ReadInt32(),
                    WarsWon = b.ReadInt32(), WarsLost = b.ReadInt32()
                });
            }
            n = b.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                p.Disasters.Add(new DisasterChronicleEntry
                {
                    Month = b.ReadInt32(), RulerName = b.ReadString(), Kind = b.ReadString(),
                    Level = b.ReadInt32(), CityCount = b.ReadInt32(), RegionName = b.ReadString()
                });
            }
            n = b.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                p.Events.Add(new PolityEventEntry
                {
                    Month = b.ReadInt32(), Category = (PolityEventCategory)b.ReadByte(), Text = b.ReadString(),
                    TargetPolityId = b.ReadInt32(), TargetPersonId = b.ReadInt32(), TargetCityId = b.ReadInt32(), WarId = b.ReadInt32()
                });
            }
            n = b.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                p.PopulationHistory.Add(new PopulationPoint
                {
                    Month = b.ReadInt32(), Population = b.ReadInt32(), Cities = b.ReadInt32(),
                    Warriors = b.ReadInt32(), Treasury = b.ReadInt64()
                });
            }
            n = b.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var f = new FlagChangeEntry
                {
                    Month = b.ReadInt32(), Color = b.ReadUInt32(),
                    BannerIconId = b.ReadInt32(), BannerBackgroundId = b.ReadInt32(), Note = b.ReadString()
                };
                if (schema >= 2) f.FlagKey = b.ReadString();
                p.FlagHistory.Add(f);
            }
            n = b.ReadInt32();
            for (int i = 0; i < n; i++) p.HeldTitles.Add(b.ReadString());
            return p;
        }

        static void WriteSnap(BinaryWriter b, TerritorySnapshot s)
        {
            b.Write(s != null);
            if (s != null) s.Write(b);
        }

        static TerritorySnapshot ReadSnap(BinaryReader b)
        {
            return b.ReadBoolean() ? TerritorySnapshot.Read(b) : null;
        }
    }

    // Per-world historical archive stored alongside EmpireWorld and serialized in EmpireSave v9.
    public sealed class NationChronicle
    {
        public readonly List<PolityRecord> Polities = new List<PolityRecord>();
        public readonly Dictionary<int, int> ActivePolityByRealmId = new Dictionary<int, int>();
        public readonly List<ChronicleWarSummary> Wars = new List<ChronicleWarSummary>();
        public int LastTrackedAnnalIndex;
        public int LastTrackedMonth = -1;
        [NonSerialized] public int LastSnapshotRevision = -1;
        [NonSerialized] internal readonly Dictionary<long, double> LoggedDisasterUntilByRealm = new Dictionary<long, double>();

        public bool HasData => Polities.Count > 0;

        public PolityRecord Get(int polityId) => polityId >= 0 && polityId < Polities.Count ? Polities[polityId] : null;

        public PolityRecord ActiveForRealm(int realmId)
        {
            if (ActivePolityByRealmId.TryGetValue(realmId, out int pid)) return Get(pid);
            // Fall back to latest polity recorded for this realm (for fallen realms).
            for (int i = Polities.Count - 1; i >= 0; i--)
                if (Polities[i].RealmId == realmId) return Polities[i];
            return null;
        }

        public int PolityIdOfRealm(int realmId)
        {
            var p = ActiveForRealm(realmId);
            return p != null ? p.PolityId : -1;
        }

        public byte[] EncodeCompressed()
        {
            if (!HasData) return Array.Empty<byte>();
            using var raw = new MemoryStream();
            using (var b = new BinaryWriter(raw, System.Text.Encoding.UTF8, true))
            {
                b.Write(PolityRecord.SchemaVersion); // internal chronicle schema version (2: flag history keeps the generated flag)
                b.Write(LastTrackedAnnalIndex);
                b.Write(LastTrackedMonth);
                b.Write(Polities.Count);
                for (int i = 0; i < Polities.Count; i++) Polities[i].Write(b);
                b.Write(Wars.Count);
                for (int i = 0; i < Wars.Count; i++)
                {
                    var w = Wars[i];
                    b.Write(w.WarId); b.Write(w.Name ?? ""); b.Write(w.KindId ?? "");
                    b.Write(w.StartedMonth); b.Write(w.EndedMonth); b.Write((byte)w.Outcome);
                    b.Write(w.MainAttackerPolityId); b.Write(w.MainDefenderPolityId);
                    b.Write(w.MainAttackerName ?? ""); b.Write(w.MainDefenderName ?? "");
                    b.Write(w.AttackerCasualties); b.Write(w.DefenderCasualties); b.Write(w.CitiesTransferred);
                    b.Write(w.TransferredCityNames.Count);
                    foreach (var cn in w.TransferredCityNames) b.Write(cn ?? "");
                    b.Write(w.AttackerPolityIds.Count);
                    foreach (var id in w.AttackerPolityIds) b.Write(id);
                    b.Write(w.DefenderPolityIds.Count);
                    foreach (var id in w.DefenderPolityIds) b.Write(id);
                }
            }
            using var packed = new MemoryStream();
            using (var gz = new GZipStream(packed, CompressionLevel.Optimal, true))
            {
                raw.Position = 0;
                raw.CopyTo(gz);
            }
            return packed.ToArray();
        }

        public void DecodeCompressed(byte[] bytes)
        {
            Polities.Clear();
            ActivePolityByRealmId.Clear();
            Wars.Clear();
            LoggedDisasterUntilByRealm.Clear();
            if (bytes == null || bytes.Length == 0) return;

            using var raw = new MemoryStream();
            using (var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress))
                gz.CopyTo(raw);
            raw.Position = 0;
            using var b = new BinaryReader(raw, System.Text.Encoding.UTF8);
            int schema = b.ReadInt32();
            if (schema < 1 || schema > PolityRecord.SchemaVersion) throw new InvalidDataException("Unsupported chronicle schema " + schema);
            LastTrackedAnnalIndex = b.ReadInt32();
            LastTrackedMonth = b.ReadInt32();
            LastSnapshotRevision = 0;
            int pCount = b.ReadInt32();
            for (int i = 0; i < pCount; i++)
            {
                var p = PolityRecord.Read(b, schema);
                Polities.Add(p);
                if (p.Alive && p.RealmId >= 0) ActivePolityByRealmId[p.RealmId] = p.PolityId;
            }
            int wCount = b.ReadInt32();
            for (int i = 0; i < wCount; i++)
            {
                var ws = new ChronicleWarSummary
                {
                    WarId = b.ReadInt32(), Name = b.ReadString(), KindId = b.ReadString(),
                    StartedMonth = b.ReadInt32(), EndedMonth = b.ReadInt32(), Outcome = (WarOutcome)b.ReadByte(),
                    MainAttackerPolityId = b.ReadInt32(), MainDefenderPolityId = b.ReadInt32(),
                    MainAttackerName = b.ReadString(), MainDefenderName = b.ReadString(),
                    AttackerCasualties = b.ReadInt32(), DefenderCasualties = b.ReadInt32(), CitiesTransferred = b.ReadInt32()
                };
                int n = b.ReadInt32(); for (int k = 0; k < n; k++) ws.TransferredCityNames.Add(b.ReadString());
                n = b.ReadInt32(); for (int k = 0; k < n; k++) ws.AttackerPolityIds.Add(b.ReadInt32());
                n = b.ReadInt32(); for (int k = 0; k < n; k++) ws.DefenderPolityIds.Add(b.ReadInt32());
                Wars.Add(ws);
            }
        }
    }
}
