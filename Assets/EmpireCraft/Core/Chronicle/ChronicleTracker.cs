using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Pure-C# deterministic historical event tracker & milestone territory snapshotter.
    // Never mutates EmpireWorld simulation state or random streams; only records into
    // EmpireWorld.Chronicle so simulation outcomes stay bit-for-bit unchanged.
    public static class ChronicleTracker
    {
        // Called right after EmpireRunner.Open names opening cultures & realms.
        public static void InitializeOpening(EmpireWorld w)
        {
            if (w == null) return;
            EnsureInitialized(w);
        }

        // Called right BEFORE a city leaves `from` (TransferCity or Secession) so the realm's
        // PreFallBuffer captures its last territory BEFORE it drops to 0 cities!
        public static void OnBeforeCityLoss(EmpireWorld w, Realm from, City lostCity, Realm to)
        {
            if (w == null || from == null || !w.Chronicle.HasData) return;
            var p = w.Chronicle.ActiveForRealm(from.Id);
            if (p == null || !p.Alive) return;
            // Capture safety buffer when down to <= 3 cities or on first loss (zero-empty-map guarantee!).
            if (from.Cities.Count <= 3 || p.PreFallBuffer == null)
            {
                var snap = TerritorySnapshot.Capture(w, from, p.PolityId, w.Chronicle.PolityIdOfRealm);
                if (snap != null && snap.HasTerritory) p.PreFallBuffer = snap;
            }
            if (from.Cities.Count == 1 && to != null)
            {
                // This transfer will extinguish `from`: record who delivered the final blow.
                p.FallConquerorPolityId = w.Chronicle.PolityIdOfRealm(to.Id);
                p.FallActorName = to.Name ?? "";
                p.FallCause = "亡于" + (to.Name ?? "外敌");
            }
        }

        // Called right BEFORE EndRealm clears r.Capital and r.Ruler.
        public static void OnBeforeRealmEnd(EmpireWorld w, Realm r)
        {
            if (w == null || r == null || !w.Chronicle.HasData) return;
            var p = w.Chronicle.ActiveForRealm(r.Id);
            if (p == null || !p.Alive) return;
            if (r.Cities.Count > 0)
            {
                var snap = TerritorySnapshot.Capture(w, r, p.PolityId, w.Chronicle.PolityIdOfRealm);
                if (snap != null && snap.HasTerritory) p.BeforeFallSnapshot = snap;
            }
            if (p.BeforeFallSnapshot == null && p.PreFallBuffer != null)
                p.BeforeFallSnapshot = p.PreFallBuffer.Clone();
            if (p.BeforeFallSnapshot == null && p.PeakSnapshot != null)
                p.BeforeFallSnapshot = p.PeakSnapshot.Clone();
            if (p.BeforeFallSnapshot == null && p.FoundingSnapshot != null)
                p.BeforeFallSnapshot = p.FoundingSnapshot.Clone();
            CloseActiveRuler(w, p, r.Cities.Count, "亡国");
            p.EndedMonth = w.Month;
            if (string.IsNullOrEmpty(p.FallCause)) p.FallCause = "国灭";
            w.Chronicle.ActivePolityByRealmId.Remove(r.Id);
            p.Events.Add(new PolityEventEntry
            {
                Month = w.Month,
                Category = PolityEventCategory.Fall,
                Text = FormatFallText(p),
                TargetPolityId = p.FallConquerorPolityId
            });
        }

        // Runs at the end of EmpireSimulation.Month(w).
        public static void TickMonth(EmpireWorld w)
        {
            if (w == null) return;
            EnsureInitialized(w);
            var ch = w.Chronicle;

            // 1. Consume all newly appended Annals entries in strict chronological order.
            var annals = w.Annals.Entries;
            while (ch.LastTrackedAnnalIndex < annals.Count)
            {
                ProcessAnnal(w, annals[ch.LastTrackedAnnalIndex]);
                ch.LastTrackedAnnalIndex++;
            }

            // 2. Ensure every living realm has an active PolityRecord (catches realms created before init).
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r == null || !r.Alive) continue;
                var p = EnsurePolityForRealm(w, r, r.FoundedMonth, "开国", -1);
                SyncPolityMetadata(w, p, r);
            }

            // 3. Detect ported DisasterSystem moderate/major disasters without modifying DisasterSystem.cs.
            if (PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w))
                SyncPortedDisastersAndEmpires(w);

            // 4. Sync running & ended wars into ChronicleWarSummary.
            SyncWars(w);

            // 5. Update peak metrics, population samples, and milestone territory snapshots.
            bool territoryChanged = w.TerritoryRevision != ch.LastSnapshotRevision;
            bool isYearStart = w.Month % 12 == 0;
            bool isFiveYear = w.Month % 60 == 0;
            if (territoryChanged || isYearStart)
            {
                ch.LastSnapshotRevision = w.TerritoryRevision;
                for (int i = 0; i < w.LiveRealms.Count; i++)
                {
                    var r = w.LiveRealms[i];
                    if (r == null || !r.Alive) continue;
                    var p = ch.ActiveForRealm(r.Id);
                    if (p == null || !p.Alive) continue;
                    UpdateMetricsAndSnapshots(w, p, r, isYearStart, isFiveYear);
                }
            }
            ch.LastTrackedMonth = w.Month;
        }

        // Reconstructs a rich chronicle for legacy v1–v8 saves or freshly opened worlds
        // when the user opens 万国史馆 before the first simulation tick.
        public static void EnsureInitialized(EmpireWorld w)
        {
            if (w == null) return;
            var ch = w.Chronicle;
            if (ch.HasData) return;

            // Create polities for all realms in id order (living and already-ended).
            for (int i = 0; i < w.Realms.Count; i++)
            {
                var r = w.Realms[i];
                if (r == null) continue;
                var p = EnsurePolityForRealm(w, r, r.FoundedMonth, "开国", -1);
                if (!r.Alive)
                {
                    p.EndedMonth = r.EndedMonth >= 0 ? r.EndedMonth : w.Month;
                    if (string.IsNullOrEmpty(p.FallCause)) p.FallCause = "国灭";
                    ch.ActivePolityByRealmId.Remove(r.Id);
                }
            }

            // Replay all historical annals so rulers, events, dynastic transitions, and wars populate.
            var annals = w.Annals.Entries;
            for (int i = 0; i < annals.Count; i++)
                ProcessAnnal(w, annals[i]);
            ch.LastTrackedAnnalIndex = annals.Count;

            // Sync metadata, empires, wars, and initial snapshots for all living realms.
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r == null || !r.Alive) continue;
                var p = ch.ActiveForRealm(r.Id);
                if (p == null) continue;
                SyncPolityMetadata(w, p, r);
                UpdateMetricsAndSnapshots(w, p, r, true, true);
            }
            if (PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w))
                SyncPortedDisastersAndEmpires(w);
            SyncWars(w);
            ch.LastSnapshotRevision = w.TerritoryRevision;
            ch.LastTrackedMonth = w.Month;
        }

        static PolityRecord EnsurePolityForRealm(EmpireWorld w, Realm r, int foundedMonth, string foundingNote, int predecessorPolityId)
        {
            var ch = w.Chronicle;
            if (ch.ActivePolityByRealmId.TryGetValue(r.Id, out int existingId))
                return ch.Get(existingId);

            var p = new PolityRecord
            {
                PolityId = ch.Polities.Count,
                RealmId = r.Id,
                Name = r.Name ?? ("王国#" + r.Id),
                FullName = r.Name ?? ("王国#" + r.Id),
                Color = r.Color,
                BannerIconId = r.BannerIconId,
                BannerBackgroundId = r.BannerBackgroundId,
                RulingClanId = r.RulingClan.IdOf(),
                RulingClanName = r.RulingClan != null ? (r.RulingClan.Surname ?? "") : "",
                FoundedMonth = foundedMonth,
                EndedMonth = r.Alive ? -1 : r.EndedMonth,
                PredecessorPolityId = predecessorPolityId,
                FoundingNote = foundingNote ?? "开国",
                FoundingCapitalName = r.Capital != null ? (r.Capital.Name ?? "") : "",
                FoundingCapitalTile = r.Capital != null ? r.Capital.Tile : -1,
                LastCapitalName = r.Capital != null ? (r.Capital.Name ?? "") : "",
                LastCapitalTile = r.Capital != null ? r.Capital.Tile : -1,
                PeakMonth = foundedMonth
            };
            ch.Polities.Add(p);
            if (p.Alive) ch.ActivePolityByRealmId[r.Id] = p.PolityId;

            if (r.Alive)
            {
                SyncPolityMetadata(w, p, r);
                // 立国那一面：Sync 已按生成旗记了一条就改成立国的年份与说明，没记上(没有生成旗)就补一条
                if (p.FlagHistory.Count == 0)
                    p.FlagHistory.Add(new FlagChangeEntry
                    {
                        Color = r.Color,
                        BannerIconId = r.BannerIconId,
                        BannerBackgroundId = r.BannerBackgroundId,
                    });
                p.FlagHistory[0].Month = foundedMonth;
                p.FlagHistory[0].Note = foundingNote ?? "立国定制";
                if (r.Ruler != null)
                    OpenRulerReign(w, p, r, r.Ruler, foundedMonth, predecessorPolityId >= 0 ? "改朝换代" : "开国", false);
                var snap = TerritorySnapshot.Capture(w, r, p.PolityId, ch.PolityIdOfRealm);
                if (snap != null && snap.HasTerritory)
                {
                    p.FoundingSnapshot = snap;
                    p.PeakSnapshot = snap.Clone();
                    p.PreFallBuffer = snap.Clone();
                    p.PeakMonth = snap.Month;
                    p.PeakProvinces = snap.DirectProvinces;
                    p.PeakDirectTiles = snap.DirectTiles;
                    p.PeakScore = snap.Score;
                }
            }
            return p;
        }

        static void ProcessAnnal(EmpireWorld w, AnnalEntry e)
        {
            var ch = w.Chronicle;
            Realm R(int id) => id >= 0 && id < w.Realms.Count ? w.Realms[id] : null;
            City C(int id) => id >= 0 && id < w.Cities.Count ? w.Cities[id] : null;
            Person P(int id) => id >= 0 && id < w.People.Count ? w.People[id] : null;

            switch (e.Kind)
            {
                case AnnalKind.RealmFounded:
                {
                    var r = R(e.A);
                    if (r == null) break;
                    var p = EnsurePolityForRealm(w, r, e.Month, "开国", -1);
                    var founder = P(e.B);
                    var seat = C(e.C);
                    if (seat != null && string.IsNullOrEmpty(p.FoundingCapitalName))
                    {
                        p.FoundingCapitalName = seat.Name ?? "";
                        p.FoundingCapitalTile = seat.Tile;
                    }
                    if (p.Rulers.Count == 0 && founder != null)
                        OpenRulerReign(w, p, r, founder, e.Month, "开国", false);
                    AddEventUnique(p, e.Month, PolityEventCategory.Founding,
                        (founder != null ? w.FullName(founder) : "开国之君") + "据" + (seat != null ? seat.Name : "故地") + "建立" + p.Name + "。",
                        -1, founder.IdOf(), seat.IdOf(), -1);
                    break;
                }
                case AnnalKind.Secession:
                {
                    var r = R(e.A);
                    var seat = C(e.B);
                    var from = R(e.C);
                    if (r == null) break;
                    int parentPolityId = from != null ? ch.PolityIdOfRealm(from.Id) : -1;
                    var p = EnsurePolityForRealm(w, r, e.Month, from != null ? "自" + from.Name + "独立建国" : "独立建国", -1);
                    AddEventUnique(p, e.Month, PolityEventCategory.Founding,
                        (seat != null ? seat.Name : "地方") + (from != null ? "脱离" + from.Name + "，" : "") + "自立为" + p.Name + "。",
                        parentPolityId, r.Ruler.IdOf(), seat.IdOf(), -1);
                    if (parentPolityId >= 0)
                    {
                        var parent = ch.Get(parentPolityId);
                        if (parent != null)
                            AddEventUnique(parent, e.Month, PolityEventCategory.Expansion,
                                (seat != null ? seat.Name : "属地") + "叛离自立，建立" + p.Name + "。",
                                p.PolityId, -1, seat.IdOf(), -1);
                    }
                    break;
                }
                case AnnalKind.NewDynasty:
                {
                    var r = R(e.A);
                    var ruler = P(e.B);
                    var clan = e.C >= 0 && e.C < w.Clans.Count ? w.Clans[e.C] : ruler?.Clan;
                    if (r == null) break;
                    var old = ch.ActiveForRealm(r.Id);
                    if (old != null && old.Alive && e.Month > old.FoundedMonth)
                    {
                        // Split into Predecessor -> Successor dynastic Wikipedia entries!
                        if (old.BeforeFallSnapshot == null)
                        {
                            var endSnap = r.Alive ? TerritorySnapshot.Capture(w, r, old.PolityId, ch.PolityIdOfRealm) : null;
                            old.BeforeFallSnapshot = endSnap ?? old.PreFallBuffer?.Clone() ?? old.PeakSnapshot?.Clone() ?? old.FoundingSnapshot?.Clone();
                        }
                        CloseActiveRuler(w, old, r.Cities.Count, "改朝换代");
                        old.EndedMonth = e.Month;
                        old.FallActorName = ruler != null ? w.FullName(ruler) : "";
                        old.FallCause = (ruler != null ? w.FullName(ruler) + "改朝为" + (clan != null ? clan.Surname + "氏" : "新朝") : "改朝换代");
                        ch.ActivePolityByRealmId.Remove(r.Id);

                        string note = ruler != null && clan != null
                            ? w.FullName(ruler) + "改朝为" + clan.Surname + "氏"
                            : "改朝换代";
                        var next = EnsurePolityForRealm(w, r, e.Month, note, old.PolityId);
                        old.SuccessorPolityId = next.PolityId;
                        next.RulingClanId = clan.IdOf();
                        next.RulingClanName = clan != null ? (clan.Surname ?? "") : "";
                        AddEventUnique(old, e.Month, PolityEventCategory.Dynasty,
                            (ruler != null ? w.FullName(ruler) : "新主") + "易姓代立，" + old.Name + "改朝换代。",
                            next.PolityId, ruler.IdOf(), -1, -1);
                        AddEventUnique(next, e.Month, PolityEventCategory.Founding,
                            note + (r.Capital != null ? "，定都" + r.Capital.Name : "") + "，" + next.Name + "由此开始。",
                            old.PolityId, ruler.IdOf(), r.Capital.IdOf(), -1);
                        if (ruler != null && next.Rulers.Count == 0)
                            OpenRulerReign(w, next, r, ruler, e.Month, "改朝换代", true);
                    }
                    else if (old != null && ruler != null)
                    {
                        old.RulingClanId = clan.IdOf();
                        old.RulingClanName = clan != null ? (clan.Surname ?? "") : "";
                        OpenRulerReign(w, old, r, ruler, e.Month, "改朝换代", true);
                    }
                    break;
                }
                case AnnalKind.Accession:
                {
                    var r = R(e.A);
                    var ruler = P(e.B);
                    if (r == null || ruler == null) break;
                    var p = EnsurePolityForRealm(w, r, r.FoundedMonth, "开国", -1);
                    if (p.Rulers.Count > 0 && p.Rulers[p.Rulers.Count - 1].PersonId == ruler.Id) break;
                    var (kind, abnormal) = ClassifyAccession(w, p, r, ruler, e.Month);
                    CloseActiveRuler(w, p, r.Cities.Count, abnormal ? "被废" : "退位");
                    OpenRulerReign(w, p, r, ruler, e.Month, kind, abnormal);
                    break;
                }
                case AnnalKind.RulerDied:
                {
                    var r = R(e.A);
                    var ruler = P(e.B);
                    if (r == null) break;
                    var p = ch.ActiveForRealm(r.Id);
                    if (p == null) break;
                    string endLabel = p.IsEmpire ? "驾崩" : "去世";
                    CloseActiveRuler(w, p, r.Cities.Count, endLabel, e.Month, e.C);
                    break;
                }
                case AnnalKind.CapitalMoved:
                {
                    var r = R(e.A);
                    var city = C(e.B);
                    if (r == null || city == null) break;
                    var p = ch.ActiveForRealm(r.Id);
                    if (p == null) break;
                    p.LastCapitalName = city.Name ?? "";
                    p.LastCapitalTile = city.Tile;
                    AddEventUnique(p, e.Month, PolityEventCategory.Capital,
                        "迁都" + city.Name + "。", -1, -1, city.Id, -1);
                    break;
                }
                case AnnalKind.CityFounded:
                {
                    var city = C(e.A);
                    var r = R(e.B);
                    if (r == null || city == null) break;
                    var p = ch.ActiveForRealm(r.Id);
                    if (p == null || e.Month <= p.FoundedMonth) break;
                    if (p.Events.Count < 80)
                        AddEventUnique(p, e.Month, PolityEventCategory.Expansion,
                            e.C>=0 ? (C(e.C)?.Name??"")+"所辖"+city.Name+"繁盛置城，另立首府。" :
                            "开拓" + city.Name + "并筑城纳入版图。", -1, -1, city.Id, -1);
                    break;
                }
                case AnnalKind.CityTransferred:
                {
                    var city = C(e.A);
                    var from = R(e.B);
                    var to = R(e.C);
                    int toPid = to != null ? ch.PolityIdOfRealm(to.Id) : -1;
                    int fromPid = from != null ? ch.PolityIdOfRealm(from.Id) : -1;
                    if (to != null && city != null)
                    {
                        var tp = ch.Get(toPid);
                        if (tp != null && tp.Events.Count < 80)
                            AddEventUnique(tp, e.Month, PolityEventCategory.Expansion,
                                "收复/攻取" + (from != null ? from.Name + "之" : "") + city.Name + "。", fromPid, -1, city.Id, -1);
                    }
                    if (from != null && city != null)
                    {
                        var fp = ch.Get(fromPid);
                        if (fp != null && fp.Events.Count < 80)
                            AddEventUnique(fp, e.Month, PolityEventCategory.Expansion,
                                city.Name + "落入" + (to != null ? to.Name : "他国") + "之手。", toPid, -1, city.Id, -1);
                    }
                    // Attribute city capture to any active war between from & to.
                    if (from != null && to != null && city != null)
                    {
                        for (int i = 0; i < w.Wars.Count; i++)
                        {
                            var war = w.Wars[i];
                            if (war == null || !war.Alive) continue;
                            if (war.IsInWarWith(from, to))
                            {
                                var ws = EnsureWarSummary(w, war);
                                ws.CitiesTransferred++;
                                if (ws.TransferredCityNames.Count < 12 && !ws.TransferredCityNames.Contains(city.Name))
                                    ws.TransferredCityNames.Add(city.Name ?? "");
                                break;
                            }
                        }
                    }
                    break;
                }
                case AnnalKind.RealmEnded:
                {
                    var r = R(e.A);
                    if (r == null) break;
                    var p = ch.ActiveForRealm(r.Id);
                    if (p != null && p.Alive) OnBeforeRealmEnd(w, r);
                    break;
                }
                case AnnalKind.WarStarted:
                {
                    var war = e.A >= 0 && e.A < w.Wars.Count ? w.Wars[e.A] : null;
                    if (war != null) EnsureWarSummary(w, war);
                    break;
                }
                case AnnalKind.WarEnded:
                {
                    var war = e.A >= 0 && e.A < w.Wars.Count ? w.Wars[e.A] : null;
                    if (war == null) break;
                    var ws = EnsureWarSummary(w, war);
                    FinalizeWarSummary(w, ws, war);
                    break;
                }
                case AnnalKind.AllianceFormed:
                {
                    var a = R(e.B); var b = R(e.C);
                    if (a == null || b == null) break;
                    int pa = ch.PolityIdOfRealm(a.Id), pb = ch.PolityIdOfRealm(b.Id);
                    var recA = ch.Get(pa); var recB = ch.Get(pb);
                    if (recA != null) AddEventUnique(recA, e.Month, PolityEventCategory.Diplomacy, "与" + b.Name + "缔结同盟。", pb, -1, -1, -1);
                    if (recB != null) AddEventUnique(recB, e.Month, PolityEventCategory.Diplomacy, "与" + a.Name + "缔结同盟。", pa, -1, -1, -1);
                    break;
                }
            }
        }

        static (string kind, bool abnormal) ClassifyAccession(EmpireWorld w, PolityRecord p, Realm r, Person ruler, int month)
        {
            if (p.Rulers.Count == 0) return ("开国", false);

            // Check EmpireCraft ported succession_note first if available.
            if (PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) && r.GetOrCreate(true) != null)
            {
                try
                {
                    var empire = r.GetEmpire();
                    string note = empire?.data?.currentHistory?.succession_note;
                    if (string.IsNullOrEmpty(note)) note = r.GetOrCreate(true)?.succession_note;
                    if (!string.IsNullOrEmpty(note))
                    {
                        switch (note)
                        {
                            case "coup": return ("兵变夺位", true);
                            case "palace_coup": return ("宫廷政变", true);
                            case "deposed": return ("权臣废立", true);
                            case "strife": return ("诸王争位", true);
                        }
                    }
                    if (empire != null && RepublicSystem.IsRepublic(empire))
                        return ("推举执政", false);
                }
                catch { }
            }

            int age = (month - ruler.BirthMonth) / 12;
            var prevRec = p.Rulers[p.Rulers.Count - 1];
            var prevPerson = prevRec.PersonId >= 0 && prevRec.PersonId < w.People.Count ? w.People[prevRec.PersonId] : null;
            if (age < 16) return ("幼主即位", false);
            if (prevPerson != null && (ruler.Father == prevPerson || ruler.Mother == prevPerson)) return ("继承", false);
            if (prevPerson != null && prevPerson.Clan != null && ruler.Clan == prevPerson.Clan) return ("宗室继位", false);
            if (prevPerson != null && prevPerson.Alive) return ("禁卫军拥立", true);
            return ("入继大统", false);
        }

        static void OpenRulerReign(EmpireWorld w, PolityRecord p, Realm r, Person ruler, int month, string accessionKind, bool abnormal)
        {
            int age = Math.Max(0, (month - ruler.BirthMonth) / 12);
            int cities = r.Cities.Count(c => c.Alive);
            var rec = new RulerReignRecord
            {
                Order = p.Rulers.Count + 1,
                PersonId = ruler.Id,
                Name = w.FullName(ruler),
                StartMonth = month,
                EndMonth = -1,
                AccessionKind = accessionKind,
                AccessionAge = age,
                IsAbnormalAccession = abnormal,
                StartCities = cities,
                MaxCities = cities,
                EndCities = cities
            };
            p.Rulers.Add(rec);
        }

        static void CloseActiveRuler(EmpireWorld w, PolityRecord p, int currentCities, string endKind, int endMonth = -1, int explicitEndAge = -1)
        {
            if (p.Rulers.Count == 0) return;
            var last = p.Rulers[p.Rulers.Count - 1];
            if (last.EndMonth >= 0) return;
            int m = endMonth >= 0 ? endMonth : w.Month;
            last.EndMonth = m;
            last.EndKind = endKind ?? "去世";
            last.EndCities = currentCities;
            if (explicitEndAge >= 0) last.EndAge = explicitEndAge;
            else if (last.PersonId >= 0 && last.PersonId < w.People.Count)
                last.EndAge = Math.Max(0, (m - w.People[last.PersonId].BirthMonth) / 12);
            else if (last.AccessionAge >= 0)
                last.EndAge = last.AccessionAge + Math.Max(0, (m - last.StartMonth) / 12);
        }

        // 旗帜沿革照模组(KingdomFlagSystem.Note)：挂的生成旗变了(立国、进入过渡期或近代、换执政理念、改国号)才记一条，
        // 国家颜色变了不再算换旗(生成旗不按国家颜色染)
        const int FlagHistoryCap = 24;

        static void NoteFlagChange(EmpireWorld w, PolityRecord p, Realm r)
        {
            string key = PolityFlags.KeyOf(w, p.PolityId);
            if (string.IsNullOrEmpty(key)) return;
            var last = p.FlagHistory.Count > 0 ? p.FlagHistory[p.FlagHistory.Count - 1] : null;
            if (last != null && last.FlagKey == key) return;
            if (last != null && string.IsNullOrEmpty(last.FlagKey))
            {
                // 旧档的条目没记旗：最后一条认作现在这面，不另记
                last.FlagKey = key;
                return;
            }
            p.FlagHistory.Add(new FlagChangeEntry
            {
                Month = w.Month,
                Color = r.Color,
                BannerIconId = r.BannerIconId,
                BannerBackgroundId = r.BannerBackgroundId,
                Note = last == null ? "立国定旗" : PolityFlags.ChangeReason(last.FlagKey, key),
                FlagKey = key
            });
            if (p.FlagHistory.Count > FlagHistoryCap) p.FlagHistory.RemoveAt(1);   // 头一面(立国)留着
        }

        static void SyncPolityMetadata(EmpireWorld w, PolityRecord p, Realm r)
        {
            if (!string.IsNullOrEmpty(r.Name)) p.Name = r.Name;
            p.FullName = p.Name;
            p.Color = r.Color;
            p.BannerIconId = r.BannerIconId;
            p.BannerBackgroundId = r.BannerBackgroundId;
            NoteFlagChange(w, p, r);
            if (r.Capital != null && r.Capital.Alive)
            {
                p.LastCapitalName = r.Capital.Name ?? p.LastCapitalName;
                p.LastCapitalTile = r.Capital.Tile;
            }
            if (r.RulingClan != null)
            {
                p.RulingClanId = r.RulingClan.Id;
                p.RulingClanName = r.RulingClan.Surname ?? "";
            }
            if (r.Religion != null && r.Religion.Alive && !string.IsNullOrEmpty(r.Religion.Name))
                p.ReligionName = r.Religion.Name;
            if (r.Culture != null && r.Culture.Alive)
            {
                p.CultureFamily = r.Culture.Family ?? "";
                if (string.IsNullOrEmpty(p.CultureId)) p.CultureId = r.Culture.Family ?? r.Culture.Name ?? "";
                if (string.IsNullOrEmpty(p.CultureName)) p.CultureName = r.Culture.Name ?? p.CultureFamily;
            }

            if (PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) && r.GetOrCreate(true) != null)
            {
                try
                {
                    string cid = CultureService.GetRealmCulture(r);
                    if (!string.IsNullOrEmpty(cid))
                    {
                        p.CultureId = cid;
                        string cname = cid.GetCultureTranslate();
                        if (!string.IsNullOrEmpty(cname)) p.CultureName = cname;
                    }
                    var regime = r.GetRegime();
                    if (regime != null)
                    {
                        p.RegimeType = regime.type.ToString();
                        string rname = CompositeEmpireService.GetRegimeName(regime.type);
                        if (!string.IsNullOrEmpty(rname)) p.RegimeName = rname;
                    }
                    var empire = r.GetEmpire();
                    if (empire != null && empire.Alive && empire.CoreKingdom == r)
                    {
                        p.IsEmpire = true;
                        p.EmpireRecordId = empire.data != null ? empire.data.id : -1L;
                        string full = empire.GetEmpireFullName();
                        if (!string.IsNullOrEmpty(full)) p.FullName = full;
                        p.IsRepublic = RepublicSystem.IsRepublic(empire);
                        p.HeadTitle = p.IsRepublic ? RepublicSystem.GetHeadOfStateTitle(empire) : "皇帝";
                        if (empire.data?.currentHistory != null && p.Rulers.Count > 0)
                        {
                            var h = empire.data.currentHistory;
                            var cur = p.Rulers[p.Rulers.Count - 1];
                            if (!string.IsNullOrEmpty(h.year_name)) cur.EraName = h.year_name;
                            if (!string.IsNullOrEmpty(h.miaohao_name)) cur.TempleName = h.miaohao_name + (h.miaohao_suffix ?? "");
                            if (!string.IsNullOrEmpty(h.shihao_name)) cur.PosthumousName = h.shihao_name;
                        }
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(p.HeadTitle)) p.HeadTitle = "君主";
                    }
                }
                catch { }
            }
            if (string.IsNullOrEmpty(p.CultureName)) p.CultureName = string.IsNullOrEmpty(p.CultureFamily) ? "诸夏" : p.CultureFamily;
            if (string.IsNullOrEmpty(p.RegimeName)) p.RegimeName = p.IsEmpire ? "帝国" : "王国";
            if (string.IsNullOrEmpty(p.ScriptName)) p.ScriptName = InferScriptName(p.CultureId, p.CultureFamily, p.CultureName);
        }

        static string InferScriptName(string cultureId, string family, string cultureName)
        {
            string probe = (cultureId + " " + family + " " + cultureName).ToLowerInvariant();
            if (probe.Contains("huaxia") || probe.Contains("华夏") || probe.Contains("汉") || probe.Contains("中夏")) return "汉字";
            if (probe.Contains("western") || probe.Contains("west") || probe.Contains("西方") || probe.Contains("拉丁") || probe.Contains("罗马")) return "拉丁文";
            if (probe.Contains("arab") || probe.Contains("大食") || probe.Contains("伊斯兰")) return "阿拉伯文";
            if (probe.Contains("nomad") || probe.Contains("youmu") || probe.Contains("草原") || probe.Contains("游牧")) return "草原回鹘文";
            if (probe.Contains("japan") || probe.Contains("bakufu") || probe.Contains("东瀛") || probe.Contains("幕府")) return "和文";
            return "本族文字";
        }

        static void SyncPortedDisastersAndEmpires(EmpireWorld w)
        {
            var ch = w.Chronicle;
            // 1. Scan for active moderate/major disasters across living realms.
            foreach (var r in w.LiveRealms)
            {
                if (r == null || !r.Alive) continue;
                var p = ch.ActiveForRealm(r.Id);
                if (p == null) continue;
                int stricken = 0, maxLevel = 0;
                double until = 0;
                string kind = "drought", region = "";
                foreach (var c in r.Cities)
                {
                    if (!c.Alive) continue;
                    try
                    {
                        var cd = c.GetOrCreate(true);
                        if (cd == null) continue;
                        if (cd.disaster_level >= 2 && w.Month < cd.disaster_until)
                        {
                            stricken++;
                            if (cd.disaster_level > maxLevel)
                            {
                                maxLevel = cd.disaster_level;
                                kind = string.IsNullOrEmpty(cd.disaster_kind) ? "drought" : cd.disaster_kind;
                                region = c.Name ?? "";
                                until = cd.disaster_until;
                            }
                        }
                    }
                    catch { }
                }
                if (stricken > 0 && maxLevel >= 2)
                {
                    long key = r.Id;
                    if (!ch.LoggedDisasterUntilByRealm.TryGetValue(key, out double prevUntil) || Math.Abs(prevUntil - until) > 0.5)
                    {
                        ch.LoggedDisasterUntilByRealm[key] = until;
                        p.Disasters.Add(new DisasterChronicleEntry
                        {
                            Month = w.Month,
                            RulerName = r.Ruler != null ? w.FullName(r.Ruler) : "",
                            Kind = kind,
                            Level = maxLevel,
                            CityCount = stricken,
                            RegionName = string.IsNullOrEmpty(region) ? p.Name + "境内" : region + "一带"
                        });
                    }
                }
            }

            // 2. Sync historical temple/posthumous names & titles from EmpireData / KingdomTitles.
            try
            {
                if (w.Empires?.list != null)
                {
                    foreach (var emp in w.Empires.list)
                    {
                        if (emp?.data == null || emp.CoreKingdom == null) continue;
                        var p = ch.ActiveForRealm(emp.CoreKingdom.Id);
                        if (p == null) continue;
                        if (emp.data.history != null)
                        {
                            foreach (var h in emp.data.history)
                            {
                                if (h == null) continue;
                                var match = p.Rulers.FirstOrDefault(rr => rr.PersonId == h.id || (!string.IsNullOrEmpty(h.emperor) && rr.Name == h.emperor));
                                if (match != null)
                                {
                                    if (!string.IsNullOrEmpty(h.miaohao_name)) match.TempleName = h.miaohao_name + (h.miaohao_suffix ?? "");
                                    if (!string.IsNullOrEmpty(h.shihao_name)) match.PosthumousName = h.shihao_name;
                                    if (!string.IsNullOrEmpty(h.year_name)) match.EraName = h.year_name;
                                    if (h.wars_won > match.WarsWon) match.WarsWon = h.wars_won;
                                    if (h.wars_lost > match.WarsLost) match.WarsLost = h.wars_lost;
                                }
                            }
                        }
                    }
                }
                if (FallenEmpireRecords.Records != null)
                {
                    foreach (var rec in FallenEmpireRecords.Records)
                    {
                        if (rec == null) continue;
                        var p = ch.Polities.LastOrDefault(pp => pp != null &&
                            ((rec.id >= 0 && pp.EmpireRecordId == rec.id) || (!pp.Alive && rec.core_id >= 0 && pp.RealmId == rec.core_id)));
                        if (p == null) continue;
                        if (p.EmpireRecordId < 0 && rec.id >= 0) p.EmpireRecordId = rec.id;
                        if (string.IsNullOrEmpty(p.FallActorName) && !string.IsNullOrEmpty(rec.fallen_by))
                        {
                            p.FallActorName = rec.fallen_by;
                            if (string.IsNullOrEmpty(p.FallCause) || p.FallCause == "国灭")
                                p.FallCause = "亡于" + rec.fallen_by;
                        }
                        foreach (var h in FallenEmpireRecords.Histories(rec))
                        {
                            if (h == null) continue;
                            var match = p.Rulers.FirstOrDefault(rr => rr.PersonId == h.id || (!string.IsNullOrEmpty(h.emperor) && rr.Name == h.emperor));
                            if (match != null)
                            {
                                if (string.IsNullOrEmpty(match.TempleName) && !string.IsNullOrEmpty(h.miaohao_name))
                                    match.TempleName = h.miaohao_name + (h.miaohao_suffix ?? "");
                                if (string.IsNullOrEmpty(match.PosthumousName) && !string.IsNullOrEmpty(h.shihao_name))
                                    match.PosthumousName = h.shihao_name;
                                if (string.IsNullOrEmpty(match.EraName) && !string.IsNullOrEmpty(h.year_name))
                                    match.EraName = h.year_name;
                            }
                        }
                    }
                }
                if (w.Titles?.list != null)
                {
                    foreach (var title in w.Titles.list)
                    {
                        if (title?.data == null || !title.Alive || string.IsNullOrEmpty(title.Name)) continue;
                        if (title.main_kingdom == null || !title.main_kingdom.Alive) continue;
                        var p = ch.ActiveForRealm(title.main_kingdom.Id);
                        if (p != null && p.HeldTitles.Count < 16 && !p.HeldTitles.Contains(title.Name))
                            p.HeldTitles.Add(title.Name);
                    }
                }
            }
            catch { }
        }

        static void UpdateMetricsAndSnapshots(EmpireWorld w, PolityRecord p, Realm r, bool isYearStart, bool isFiveYear)
        {
            int cities = 0, directTiles = 0;
            for (int i = 0; i < r.Cities.Count; i++)
            {
                var c = r.Cities[i];
                if (!c.Alive) continue;
                cities++;
                directTiles += c.Tiles.Count;
            }
            if (cities == 0) return;

            int pop = r.PopulationCount();
            int warriors = r.Warriors();
            long treasury = r.Id < w.Ledger.Realms.Count ? w.Ledger.Realms[r.Id].Treasury : 0;

            if (pop > p.PeakPopulation) { p.PeakPopulation = pop; p.PeakPopulationMonth = w.Month; }
            if (warriors > p.PeakWarriors) { p.PeakWarriors = warriors; p.PeakWarriorsMonth = w.Month; }
            if (treasury > p.PeakTreasury) { p.PeakTreasury = treasury; p.PeakTreasuryMonth = w.Month; }
            if (p.Rulers.Count > 0)
            {
                var cur = p.Rulers[p.Rulers.Count - 1];
                if (cur.EndMonth < 0)
                {
                    if (cities > cur.MaxCities) cur.MaxCities = cities;
                    cur.EndCities = cities;
                }
            }

            if (p.PopulationHistory.Count == 0 || isFiveYear)
            {
                if (p.PopulationHistory.Count == 0 || p.PopulationHistory[p.PopulationHistory.Count - 1].Month != w.Month)
                {
                    p.PopulationHistory.Add(new PopulationPoint
                    {
                        Month = w.Month,
                        Population = pop,
                        Cities = cities,
                        Warriors = warriors,
                        Treasury = treasury
                    });
                    if (p.PopulationHistory.Count > 120) p.PopulationHistory.RemoveAt(1); // keep founding point!
                }
            }

            // Compute fast score before deciding whether to build a full RLE TerritorySnapshot.
            int vassalProvinces = 0, tributaries = 0;
            if (p.IsEmpire && PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) && r.GetOrCreate(true) != null)
            {
                try
                {
                    var emp = r.GetEmpire();
                    if (emp != null && emp.Alive && emp.CoreKingdom == r)
                    {
                        if (emp.kingdoms_list != null)
                            foreach (var m in emp.kingdoms_list)
                                if (m != null && m.Alive && m != r) vassalProvinces += m.Cities.Count(c => c.Alive);
                        if (emp.data?.taken_Kingdoms != null) tributaries += emp.data.taken_Kingdoms.Count;
                    }
                }
                catch { }
            }
            int score = directTiles * 2 + vassalProvinces * 6 + tributaries * 2;
            bool needPeak = p.PeakSnapshot == null ||
                (score > p.PeakScore && (cities > p.PeakProvinces || score >= p.PeakScore + Math.Max(4, p.PeakScore / 25)));

            if (p.FoundingSnapshot == null || needPeak || (isYearStart && p.PreFallBuffer == null))
            {
                var snap = TerritorySnapshot.Capture(w, r, p.PolityId, w.Chronicle.PolityIdOfRealm);
                if (snap != null && snap.HasTerritory)
                {
                    if (p.FoundingSnapshot == null) p.FoundingSnapshot = snap;
                    if (needPeak)
                    {
                        p.PeakSnapshot = snap.Clone();
                        p.PeakMonth = snap.Month;
                        p.PeakProvinces = snap.DirectProvinces;
                        p.PeakDirectTiles = snap.DirectTiles;
                        p.PeakScore = snap.Score;
                    }
                    p.PreFallBuffer = snap;
                }
            }
            else if (isFiveYear)
            {
                // Keep a fresh rolling pre-fall buffer every 5 years in memory.
                var snap = TerritorySnapshot.Capture(w, r, p.PolityId, w.Chronicle.PolityIdOfRealm);
                if (snap != null && snap.HasTerritory) p.PreFallBuffer = snap;
            }
        }

        static ChronicleWarSummary EnsureWarSummary(EmpireWorld w, War war)
        {
            var ch = w.Chronicle;
            while (ch.Wars.Count <= war.Id) ch.Wars.Add(null);
            var ws = ch.Wars[war.Id];
            if (ws == null)
            {
                ws = new ChronicleWarSummary
                {
                    WarId = war.Id,
                    Name = war.Name ?? "",
                    KindId = war.Kind != null ? (war.Kind.Id ?? "") : "",
                    StartedMonth = war.StartedMonth,
                    EndedMonth = war.EndedMonth,
                    Outcome = war.Outcome,
                    MainAttackerPolityId = war.MainAttacker != null ? ch.PolityIdOfRealm(war.MainAttacker.Id) : -1,
                    MainDefenderPolityId = war.MainDefender != null ? ch.PolityIdOfRealm(war.MainDefender.Id) : -1,
                    MainAttackerName = war.MainAttacker != null ? (war.MainAttacker.Name ?? "") : "",
                    MainDefenderName = war.MainDefender != null ? (war.MainDefender.Name ?? "") : ""
                };
                ch.Wars[war.Id] = ws;
            }
            SyncWarSides(ch, ws, war);
            return ws;
        }

        static void SyncWarSides(NationChronicle ch, ChronicleWarSummary ws, War war)
        {
            void AddSide(List<int> target, List<Realm> source)
            {
                if (source == null) return;
                for (int i = 0; i < source.Count; i++)
                {
                    int pid = ch.PolityIdOfRealm(source[i].Id);
                    if (pid >= 0 && !target.Contains(pid)) target.Add(pid);
                }
            }
            AddSide(ws.AttackerPolityIds, war.Attackers);
            AddSide(ws.AttackerPolityIds, war.PastAttackers);
            AddSide(ws.DefenderPolityIds, war.Defenders);
            AddSide(ws.DefenderPolityIds, war.PastDefenders);
        }

        static void FinalizeWarSummary(EmpireWorld w, ChronicleWarSummary ws, War war)
        {
            ws.EndedMonth = war.EndedMonth >= 0 ? war.EndedMonth : w.Month;
            ws.Outcome = war.Outcome;
            SyncWarSides(w.Chronicle, ws, war);

            // Deterministic casualty estimate scaled by war duration, armies involved, and cities changed hands.
            int months = Math.Max(1, ws.EndedMonth - ws.StartedMonth);
            int baseScale = Math.Max(1, ws.CitiesTransferred + 1);
            int attPop = war.MainAttacker != null ? Math.Max(200, war.MainAttacker.PopulationCount()) : 500;
            int defPop = war.MainDefender != null ? Math.Max(200, war.MainDefender.PopulationCount()) : 500;
            if (ws.AttackerCasualties == 0 && ws.DefenderCasualties == 0)
            {
                int attLoss = Math.Max(50, Math.Min(attPop / 5, months * 35 * baseScale));
                int defLoss = Math.Max(50, Math.Min(defPop / 5, months * 40 * baseScale));
                if (war.Outcome == WarOutcome.Attackers) defLoss = (int)(defLoss * 1.45f);
                else if (war.Outcome == WarOutcome.Defenders) attLoss = (int)(attLoss * 1.45f);
                ws.AttackerCasualties = attLoss;
                ws.DefenderCasualties = defLoss;
            }

            // Credit ruler win/loss counters.
            void Credit(int pid, bool won)
            {
                var p = w.Chronicle.Get(pid);
                if (p == null || p.Rulers.Count == 0) return;
                var cur = p.Rulers[p.Rulers.Count - 1];
                if (won) cur.WarsWon++; else cur.WarsLost++;
            }
            if (war.Outcome == WarOutcome.Attackers)
            {
                Credit(ws.MainAttackerPolityId, true);
                Credit(ws.MainDefenderPolityId, false);
            }
            else if (war.Outcome == WarOutcome.Defenders)
            {
                Credit(ws.MainDefenderPolityId, true);
                Credit(ws.MainAttackerPolityId, false);
            }
        }

        static void SyncWars(EmpireWorld w)
        {
            for (int i = 0; i < w.Wars.Count; i++)
            {
                var war = w.Wars[i];
                if (war == null) continue;
                var ws = EnsureWarSummary(w, war);
                if (!war.Alive && ws.EndedMonth < 0) FinalizeWarSummary(w, ws, war);
            }
        }

        static void AddEventUnique(PolityRecord p, int month, PolityEventCategory cat, string text, int targetPolityId, int targetPersonId, int targetCityId, int warId)
        {
            if (p.Events.Count > 0)
            {
                var last = p.Events[p.Events.Count - 1];
                if (last.Month == month && last.Category == cat && last.Text == text) return;
            }
            p.Events.Add(new PolityEventEntry
            {
                Month = month,
                Category = cat,
                Text = text,
                TargetPolityId = targetPolityId,
                TargetPersonId = targetPersonId,
                TargetCityId = targetCityId,
                WarId = warId
            });
        }

        static string FormatFallText(PolityRecord p)
        {
            if (!string.IsNullOrEmpty(p.FallCause) && p.FallCause != "国灭")
                return p.Name + p.FallCause + "，国祚告终。";
            return p.Name + "灭亡。";
        }
    }
}
