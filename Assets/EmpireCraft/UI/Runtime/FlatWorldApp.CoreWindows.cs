using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine.UIElements;
using Action = System.Action;

namespace Orbis.Flat
{
    // 卷册 archive windows on the EmpireCraft core, laid out after the mod's wide windows
    // (empire list, empire home and finance, war, house, chronicle): a fixed left column
    // with the identity card, people, key figures and the page menu, and a scrolling page.
    // The selection (realm, war, house, person) and the filters live here, so a window
    // rebuilt every second keeps its place.
    public sealed partial class FlatWorldApp
    {
        War activeWar; Clan activeClan; Person activePerson;
        string nationsCulture; int nationsSort; bool nationsFallen;
        bool financeYear = true;
        int annalsKind; bool annalsRealmOnly; bool warListPast;

        // ---------- shared ----------
        static string Pct(float v) => (v * 100).ToString("0") + "%";
        static string Tone(float v, float good, float bad) => v >= good ? "g" : v <= bad ? "r" : "o";

        static VisualElement NoCore(EmpireWorld w, VisualElement into, string text = null)
        {
            into.Add(Arc.Empty(text ?? "列国尚在立国，稍候即可。"));
            return into;
        }

        string Talents(Person p) => "治" + p.Stewardship + " 武" + p.Warfare + " 智" + p.Intelligence + " 交" + p.Diplomacy;

        string Role(EmpireWorld w, Person p)
        {
            if (p.IsRuler()) return p.Throne.Name + "君主";
            if (p.IsCityLeader()) return p.City.Name + "城主";
            return p.Realm != null ? p.Realm.Name + "人" : "布衣";
        }

        // Month the ruler came to the throne: the last accession the chronicle has for the realm.
        static int ReignStart(EmpireWorld w, Realm r)
        {
            var e = w.Annals.Entries;
            for (int i = e.Count - 1; i >= 0; i--)
                if ((e[i].Kind == AnnalKind.Accession || e[i].Kind == AnnalKind.NewDynasty) && e[i].A == r.Id) return e[i].Month;
            return r.FoundedMonth;
        }

        static string RulerNote(EmpireWorld w, Realm r)
        {
            var k = r.Ruler;
            if (k == null || !k.Alive) return "君位空悬";
            return w.AgeOf(k) + " 岁 · 在位 " + Math.Max(0, (w.Month - ReignStart(w, r)) / 12) + " 年 · 名望 " + k.Renown;
        }

        VisualElement RulerRow(EmpireWorld w, Realm r, bool talents)
        {
            var k = r.Ruler;
            if (k == null || !k.Alive) return Arc.Person("civ_crown", "君主", "君位空悬", null);
            return Arc.Person("civ_crown", "君主", w.FullName(k), talents ? w.AgeOf(k) + " 岁 · " + Talents(k) : RulerNote(w, r), () => OpenCoreClan(k.Clan, k));
        }

        static float AverageStability(EmpireWorld w, Realm r)
        {
            float sum = 0; int n = 0;
            foreach (var c in r.Cities) if (c.Alive) { sum += w.Ledger.City(c.Id).Stability; n++; }
            return n == 0 ? 0 : sum / n;
        }

        // Realms an entry of the chronicle is about (for the war report and the per-realm filter).
        static IEnumerable<int> RealmsOf(AnnalEntry e)
        {
            switch (e.Kind)
            {
                case AnnalKind.RealmFounded: case AnnalKind.RealmEnded: case AnnalKind.Accession: case AnnalKind.RulerDied:
                case AnnalKind.CapitalMoved: case AnnalKind.NewDynasty: yield return e.A; break;
                case AnnalKind.CityFounded: yield return e.B; break;
                case AnnalKind.CityTransferred: case AnnalKind.WarStarted: case AnnalKind.AllianceFormed: yield return e.B; yield return e.C; break;
                case AnnalKind.Secession: yield return e.A; yield return e.C; break;
            }
        }

        // 0 all, 1 thrones and houses, 2 founding and fall, 3 cities, 4 war and alliance.
        static int AnnalGroup(AnnalKind k)
        {
            switch (k)
            {
                case AnnalKind.Accession: case AnnalKind.RulerDied: case AnnalKind.NewDynasty: return 1;
                case AnnalKind.RealmFounded: case AnnalKind.RealmEnded: case AnnalKind.Secession: return 2;
                case AnnalKind.CityFounded: case AnnalKind.CityTransferred: case AnnalKind.CapitalMoved: return 3;
                default: return 4;
            }
        }
        static readonly string[] AnnalTones = { null, "r", "y", "g", "o" };
        static readonly string[] AnnalGroupNames = { "全部", "易姓 · 君主", "立国 · 亡国", "筑城 · 城池", "战争 · 盟约" };

        // The chronicle line without its date (the window prints the month itself).
        static string AnnalText(EmpireWorld w, AnnalEntry e)
        {
            string s = Safe(() => Annals.Format(w, e));
            int cut = s.IndexOf('，');
            return cut >= 0 && cut < 12 ? s.Substring(cut + 1) : s;
        }

        // Chronicle lines grouped by year, newest first.
        void AddAnnalLines(EmpireWorld w, VisualElement card, IEnumerable<AnnalEntry> entries, int limit)
        {
            int year = int.MinValue, shown = 0;
            foreach (var e in entries)
            {
                if (shown++ >= limit) break;
                int y = YearOf(w, e.Month);
                if (y != year) { year = y; card.Add(Arc.Year(y + " 年")); }
                int target = RealmsOf(e).FirstOrDefault(id => id >= 0 && id < w.Realms.Count && w.Realms[id].Alive);
                var realm = target >= 0 && target < w.Realms.Count && w.Realms[target].Alive ? w.Realms[target] : null;
                card.Add(Arc.Event(MonthName(e.Month), AnnalText(w, e), AnnalTones[AnnalGroup(e.Kind)], realm != null ? () => FocusCoreRealm(realm) : (Action)null));
            }
        }

        static string WarName(War war) =>
            !string.IsNullOrEmpty(war.Name) ? war.Name : (war.MainAttacker != null ? war.MainAttacker.Name : "?") + "与" + (war.MainDefender != null ? war.MainDefender.Name : "?") + "之战";
        static string WarKindName(War war) =>
            war.Kind == WarKinds.Rebellion ? "叛乱" : war.Kind == WarKinds.Inspire ? "起事" : war.Kind == WarKinds.WhisperOfWar ? "挑唆" : "征伐";
        static string Outcome(War war)
        {
            switch (war.Outcome)
            {
                case WarOutcome.Attackers: return "攻方胜";
                case WarOutcome.Defenders: return "守方胜";
                case WarOutcome.Peace: return "议和";
                case WarOutcome.Merged: return "并入他战";
                default: return "不了了之";
            }
        }

        // =====================================================================
        // 列国榜 (the mod's empire list): peoples and filters on the left, headline
        // figures and realm cards grouped by people on the right.
        void OpenCoreNations()
        {
            var win = new ArchiveWindow("列国榜", "globe", CloseHudWindow, "list");
            win.Rail = NationsRail;
            win.Draw = DrawNations;
            win.Main = (x, page) =>
            {
                var w = CoreHere(); if (w == null) { NoCore(w, page); return; }
                if (nationsFallen) { BuildFallenRealms(w, page); return; }
                var realms = w.LiveRealms.Where(r => r.Alive && (nationsCulture == null || (CultureId(r) ?? "") == nationsCulture)).ToList();
                var pop = realms.ToDictionary(r => r, r => SafeValue(() => r.PopulationCount(), 0));
                Comparison<Realm> order = nationsSort == 1 ? (a, b) => b.Cities.Count != a.Cities.Count ? b.Cities.Count.CompareTo(a.Cities.Count) : pop[b].CompareTo(pop[a])
                    : nationsSort == 2 ? (a, b) => a.FoundedMonth != b.FoundedMonth ? a.FoundedMonth.CompareTo(b.FoundedMonth) : a.Id.CompareTo(b.Id)
                    : (Comparison<Realm>)((a, b) => pop[b] != pop[a] ? pop[b].CompareTo(pop[a]) : a.Id.CompareTo(b.Id));
                realms.Sort(order);
                BuildNationsV5(w, page, x, realms);
                return;
            };
            OpenHudWindow("nations", win);
        }

        void BuildFallenRealms(EmpireWorld w, VisualElement page)
        {
            var fallen = w.Realms.Where(r => !r.Alive).OrderByDescending(r => r.EndedMonth).ToList();
            page.Add(Arc.Head("已亡之国", fallen.Count + " 国"));
            if (fallen.Count == 0) { page.Add(Arc.Empty("尚无亡国。")); return; }
            var card = Arc.Card("亡国录", "iconHistory", "立国 — 亡国");
            for (int i = 0; i < fallen.Count && i < 80; i++)
            {
                var r = fallen[i];
                card.Add(Arc.Line(i, null, Arc.Swatch(r.Color), Arc.Text(r.Name, "ec-label"), Arc.Fill(),
                    Arc.Text(CultureOf(r), "ec-label", "m"), Arc.Text(YearOf(w, r.FoundedMonth) + "—" + YearOf(w, r.EndedMonth) + " 年", "ec-label")));
            }
            page.Add(card);
        }

        // =====================================================================
        // 国务 (the mod's empire home): identity, ruler and house, key figures and the page
        // menu on the left; 总览 / 财政 / 城池 / 世系 / 外交战事 / 文明 pages.

        void OpenCoreState(Realm realm, string page = "overview")
        {
            if (realm != null) activeRealm = realm;
            var win = new ArchiveWindow("国务", "governance", CloseHudWindow, "overview", "finance", "cities", "lineage", "foreign", "military", "culture", "domain");
            ImperialDomainView domain = null;
            win.RefreshMainInPlace = () =>
            {
                if (win.Page != "domain" || domain?.panel == null) return false;
                var world = CoreHere();
                if (world != domain.World || domain.Empire.CoreKingdom?.Alive != true ||
                    EmpireMembershipService.MapEmpire(StateRealm(world)) != domain.Empire) return false;
                domain.Refresh();
                return true;
            };
            win.Root.RegisterCallback<DetachFromPanelEvent>(e =>
            {
                if (e.target == win.Root) { domain?.Dispose(); domain = null; }
            });
            win.Rail = StateRail;
            win.Draw = DrawState;
            win.Main = (x, into) =>
            {
                var w = CoreHere(); var r = StateRealm(w);
                if (r == null) { NoCore(w, into, "尚未选中国家。"); return; }
                switch (x.Page)
                {
                    case "domain":
                        var empire = EmpireMembershipService.MapEmpire(r);
                        if (empire?.CoreKingdom == null) { into.Add(Arc.Empty("该国当前未归属帝国。")); break; }
                        if (domain == null || domain.Empire != empire || domain.World != w)
                        {
                            domain?.Dispose();
                            domain = new ImperialDomainView(w, empire);
                        }
                        else domain.Refresh();
                        into.Add(domain);
                        break;
                    case "finance": BuildStateFinanceV5(w, r, into, x); break;
                    case "cities": BuildStateCitiesV5(w, r, into); break;
                    case "lineage": BuildStateLineageV5(w, r, into); break;
                    case "foreign": BuildStateForeignV5(w, r, into); break;
                    case "military": BuildMilitaryForces(w, r, into); break;
                    case "culture": BuildStateCultureV5(w, r, into); break;
                    default: BuildStateOverviewV5(w, r, into); break;
                }
            };
            OpenHudWindow("state", win, Math.Max(0, win.Pages.IndexOf(page)));
        }

        Realm StateRealm(EmpireWorld w)
        {
            if (w == null) return null;
            if (activeRealm == null || !activeRealm.Alive || activeRealm.World != w)
            {
                activeRealm = null;
                foreach (var x in w.LiveRealms) if (x.Alive && (activeRealm == null || x.Cities.Count > activeRealm.Cities.Count)) activeRealm = x;
            }
            return activeRealm;
        }

        // =====================================================================
        // 战争 (the mod's war window): the war's identity and both sides on the left;
        // 概况 / 双方 / 战报, and 天下战事 (running and past wars).
        void OpenCoreWar(War war = null)
        {
            var w0 = CoreHere();
            if (war != null) activeWar = war;
            if (w0 != null && (activeWar == null || !w0.Wars.Contains(activeWar))) activeWar = w0.LiveWars.Count > 0 ? w0.LiveWars[0] : null;
            var win = new ArchiveWindow("战争", "swords", CloseHudWindow, "overview", "sides", "reports", "list", "military");
            win.Rail = WarRail;
            win.Draw = DrawWar;
            win.Main = (x, page) =>
            {
                var w = CoreHere(); if (w == null) { NoCore(w, page); return; }
                if (x.Page == "military")
                {
                    var targetRealm = activeWar?.MainAttacker ?? StateRealm(w);
                    if (targetRealm != null) BuildMilitaryForces(w, targetRealm, page);
                    else NoCore(w, page, "尚未选中国家。");
                    return;
                }
                if (activeWar == null || x.Page == "list") { if (warListPast) BuildWarPastV5(w, page, x); else BuildWarsV5(w, page, x); return; }
                switch (x.Page)
                {
                    case "sides": BuildWarSidesV5(w, activeWar, page); break;
                    case "reports": BuildWarReportsV5(w, activeWar, page); break;
                    default: BuildWarOverviewV5(w, activeWar, page); break;
                }
            };
            OpenHudWindow("war", win, activeWar == null ? 3 : 0);
        }

        static List<Realm> Side(War v, bool attackers)
        {
            var list = new List<Realm>(attackers ? v.Attackers : v.Defenders);
            foreach (var r in attackers ? v.PastAttackers : v.PastDefenders) if (!list.Contains(r)) list.Add(r);
            return list;
        }

        IEnumerable<AnnalEntry> WarReport(EmpireWorld w, War v)
        {
            var ids = new HashSet<int>(Side(v, true).Concat(Side(v, false)).Select(r => r.Id));
            int end = v.HasEnded() ? v.EndedMonth : int.MaxValue;
            var e = w.Annals.Entries;
            for (int i = e.Count - 1; i >= 0; i--)
            {
                if (e[i].Month < v.StartedMonth) break;
                if (e[i].Month > end) continue;
                if (e[i].Kind == AnnalKind.WarEnded ? e[i].A == v.Id : RealmsOf(e[i]).Any(ids.Contains)) yield return e[i];
            }
        }

        int CitiesTaken(EmpireWorld w, War v)
        {
            var a = new HashSet<int>(Side(v, true).Select(r => r.Id)); var d = new HashSet<int>(Side(v, false).Select(r => r.Id));
            return WarReport(w, v).Count(e => e.Kind == AnnalKind.CityTransferred && (a.Contains(e.B) && d.Contains(e.C) || d.Contains(e.B) && a.Contains(e.C)));
        }

        // =====================================================================
        // 宗族 (the mod's house window): the house, its head and the page menu on the left;
        // 宗族总览 / 族人名录 / 亲属 (around one person) / 天下宗族.
        void OpenCoreClan(Clan clan = null, Person person = null)
        {
            if (clan != null) { activeClan = clan; activePerson = person; }
            var win = new ArchiveWindow("宗族", "people", CloseHudWindow, "overview", "members", "kin", "houses");
            win.Rail = ClanRail;
            win.Draw = DrawClan;
            win.Main = (x, page) =>
            {
                var w = CoreHere(); if (w == null) { NoCore(w, page); return; }
                var c = ActiveClan(w);
                if (c == null || x.Page == "houses") { BuildClanHousesV5(w, page, x); return; }
                switch (x.Page)
                {
                    case "members": BuildClanMembersV5(w, c, page, x); break;
                    case "kin": BuildClanKinV5(w, c, page, x); break;
                    default: BuildClanOverviewV5(w, c, page, x); break;
                }
            };
            OpenHudWindow("clans", win, person != null ? 2 : 0);
        }

        void OpenHudClansCore(int first) { OpenCoreClan(null, null); if (first == 1) hudWindow?.Show(3); }

        Clan ActiveClan(EmpireWorld w)
        {
            if (activeClan != null && w.Clans.Contains(activeClan)) return activeClan;
            var r = StateRealm(w);
            activeClan = r?.RulingClan;
            if (activeClan == null) activeClan = w.Living.Where(p => p.Clan != null).GroupBy(p => p.Clan).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            return activeClan;
        }

        static int Generations(Person p, Clan c)
        {
            int n = 0;
            for (var x = p; x != null && x.Clan == c && n < 99; x = x.Father ?? x.Mother) n++;
            return Math.Max(1, n);
        }

        // =====================================================================
        // 史书 (the mod's chronicle): volumes and filters on the left; the annals grouped by
        // year and coloured by kind, or the recent news.
        void OpenCoreAnnals()
        {
            var win = new ArchiveWindow("史书", "book", CloseHudWindow, "annals", "news");
            win.Rail = AnnalsRail;
            win.Draw = DrawAnnals;
            win.Main = (x, page) =>
            {
                var w = CoreHere(); if (w == null) { NoCore(w, page); return; }
                var realm = StateRealm(w);
                if (x.Page == "news") { BuildNewsV5(w, page, realm); return; }
                BuildAnnalsV5(w, page, x, realm);
                return;
            };
            OpenHudWindow("annals", win);
        }
    }
}
