using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using Action = System.Action;

namespace Orbis.Flat
{
    // 列国榜与国务两个窗口，版式照模组 Scripts/UI/Shell/Pages 的 RealmSummaryPage、TreasuryPage、RealmListPage：
    // 按像素直接摆，一页不滚，长名单自己滚
    public sealed partial class FlatWorldApp
    {
        // ───────── 共用 ─────────
        // 图：尺寸跟着卡片走，窗口大小是定的，所以每页的图各建一次
        void PlaceMap(Pane card, float x, float y, MapPicker map) => card.Put(map.Root, x, y, map.Root.style.width.value.value, map.Root.style.height.value.value);

        MapPicker ShellPolitical(ref MapPicker picker, ref EmpireWorld world, EmpireWorld w, float width, float height, Func<Realm, Color32> colour, Action<Realm> pick, int salt = 0)
        {
            if (picker == null || !ReferenceEquals(world, w)) { world = w; picker = new MapPicker(w.Map, (int)width - 4, (int)height - 4); picker.ShowAll(); }
            return PoliticalMap(ref picker, ref world, w, colour, pick, salt);
        }

        // 图例：一排小色块
        static void ShellLegend(Pane card, float x, float y, params (Color32 color, string text)[] parts)
        {
            foreach (var (color, text) in parts)
            {
                card.Fill(x, y + 5f, 10f, 10f, color);
                float wide = Pane.TextWidth(text, 13f) + 4f;
                card.Text(text, x + 15f, y, wide, 20f, ShellColors.Muted, 13f);
                x += 15f + wide + 10f;
            }
        }

        static Color32 Ink(uint rgb) => ShellColors.Hex((int)(rgb & 0xFFFFFF));
        static Color32 Worry(float value, float good, float bad) => ShellColors.Tone(Tone(value, good, bad));
        static string Signed(long v) => (v >= 0 ? "+" : "−") + Arc.Count(Math.Abs((double)v));
        static string Signed(int v) => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v);
        static readonly int[] PartTones = { 0x8A7434, 0x3D5590, 0x9C3328, 0x626A74, 0x6D4A7C, 0x4C7A55, 0xC07038 };

        bool NoCore(Pane page, string text = null) { page.Card(0f, 0f, page.W, page.H).Empty("globe", text ?? "列国尚在立国，稍候即可。"); return true; }

        // ───────── 列国榜 ─────────
        MapPicker shellNationsMap; EmpireWorld shellNationsWorld;

        ShellRail NationsRail(ArchiveWindow x)
        {
            var w = CoreHere();
            x.SetNation(w, null);
            if (w == null) return ShellRail.Of("globe", "天下列国", "尚未就绪");
            int live = w.Realms.Count(r => r.Alive), dead = w.Realms.Count - live;
            var rail = ShellRail.Of("globe", "天下列国", "第 " + w.Year + " 年");
            rail.Nav("all", "globe", "全部列国", live.ToString(), false, () => { nationsFallen = false; nationsCulture = null; x.Again(); }, !nationsFallen && nationsCulture == null);
            foreach (var g in w.LiveRealms.Where(r => r.Alive).GroupBy(r => CultureId(r) ?? "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                string id = g.Key;
                rail.Nav("c:" + id, "people", CultureName(id), g.Count().ToString(), false, () => { nationsFallen = false; nationsCulture = id; x.Again(); }, !nationsFallen && nationsCulture == id);
            }
            rail.Nav("dead", "tablet", "已亡之国", dead.ToString(), false, () => { nationsFallen = true; x.Again(); }, nationsFallen);
            rail.Foot.Add(("book", "史书", OpenCoreAnnals, null));
            return rail;
        }

        bool DrawNations(ArchiveWindow x, Pane page)
        {
            var w = CoreHere();
            if (w == null) return NoCore(page);
            if (nationsFallen) { DrawFallen(w, page); return true; }
            var realms = w.LiveRealms.Where(r => r.Alive && (nationsCulture == null || (CultureId(r) ?? "") == nationsCulture)).ToList();
            var pop = realms.ToDictionary(r => r, r => (double)SafeValue(() => r.PopulationCount(), 0));
            Comparison<Realm> order = nationsSort == 1 ? (a, b) => b.Cities.Count != a.Cities.Count ? b.Cities.Count.CompareTo(a.Cities.Count) : pop[b].CompareTo(pop[a])
                : nationsSort == 2 ? (a, b) => a.FoundedMonth != b.FoundedMonth ? a.FoundedMonth.CompareTo(b.FoundedMonth) : a.Id.CompareTo(b.Id)
                : (Comparison<Realm>)((a, b) => pop[b] != pop[a] ? pop[b].CompareTo(pop[a]) : a.Id.CompareTo(b.Id));
            realms.Sort(order);
            int war = realms.Count(r => r.Wars.Count > 0);
            float top = page.Head(new (string, bool, Action)[]
                {
                    ("按人口", nationsSort == 0, () => { nationsSort = 0; x.Again(); }),
                    ("按城池", nationsSort == 1, () => { nationsSort = 1; x.Again(); }),
                    ("按立国", nationsSort == 2, () => { nationsSort = 2; x.Again(); })
                },
                ("globe", realms.Count + " 国", ShellColors.Text, "现存列国"), ("people", Arc.Count(pop.Values.Sum()), ShellColors.Text, "列国人口"),
                ("swords", war.ToString(), war > 0 ? ShellColors.Red : ShellColors.Muted, "正在交战的国家"));
            if (realms.Count == 0) { page.Card(0f, top, page.W, page.H - top).Empty("globe", "没有符合的国家"); return true; }

            const float left = 546f, upper = 412f;
            var held = NationsLand(w);
            var map = page.Card(0f, top, left, upper, "疆域", "globe", "已辟 " + held + "%");
            PlaceMap(map, 0f, 0f, ShellPolitical(ref shellNationsMap, ref shellNationsWorld, w, map.W, map.H,
                r => nationsCulture == null || (CultureId(r) ?? "") == nationsCulture ? Ink(r.Color) : Dim, r => { FocusCoreRealm(r); OpenCoreState(r); }, nationsCulture?.GetHashCode() ?? 0));

            float y = top + upper + 8f, low = page.H - y, half = (left - 8f) / 2f;
            DrawPeoples(page.Card(0f, y, half, low, "民族", "people"), x, w);
            DrawRise(page.Card(half + 8f, y, half, low, "兴亡", "calendar", "近十年"), w);

            var list = page.Card(left + 8f, top, page.W - left - 8f, page.H - top, "实力榜", "shield", realms.Count + " 国");
            const float row = 58f;
            var rows = list.Scroll(0f, 0f, list.W, list.H, realms.Count * row, "nations");
            double most = Math.Max(1d, pop.Values.Max());
            for (int i = 0; i < realms.Count; i++)
            {
                var r = realms[i]; float at = i * row;
                var cell = rows.Cell(0f, at, rows.W, row - 5f, r == activeRealm);
                cell.Text((i + 1).ToString(), 4f, 0f, 26f, 53f, i < 3 ? ShellColors.Gold : ShellColors.Muted, 15f, TextAnchor.MiddleCenter);
                cell.Flag(w, r, 34f, 8f, 52f);
                bool empire = SafeValue(() => r.IsEmpire(), false);
                string right = r.Cities.Count + " 城 · " + Arc.Count(pop[r]);
                float wide = Pane.TextWidth(right, 14f) + 4f;
                cell.Text(r.Name, 96f, 4f, cell.W - 104f - wide, 22f, empire ? ShellColors.Gold : ShellColors.Text);
                cell.Text(right, cell.W - wide - 8f, 4f, wide, 22f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                float barWide = cell.W - 96f - 8f - 96f;
                cell.Bar(96f, 34f, barWide, 8f, ((float)(pop[r] / most), ShellColors.Shade(ShellArt.Nation(w, r), 1.5f)));
                cell.Text(r.Wars.Count > 0 ? "交战" : empire ? "帝国" : RegimeOf(r), cell.W - 98f, 27f, 90f, 22f, r.Wars.Count > 0 ? ShellColors.Red : ShellColors.Muted, 13f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, cell.W, cell.H, () => { FocusCoreRealm(r); OpenCoreState(r); }, r.Name, RegimeOf(r) + " · " + CultureOf(r) + "\n立国 " + r.GetAge() + " 年");
            }
            return true;
        }

        int NationsLand(EmpireWorld w)
        {
            if (!ReferenceEquals(nationsStatsWorld, w) || nationsStatsRevision != w.TerritoryRevision)
            {
                nationsStatsWorld = w; nationsStatsRevision = w.TerritoryRevision;
                nationsHeldCount = nationsLandCount = 0;
                for (int t = 0; t < w.TileCity.Length; t++) { if (w.Settleable(t)) nationsLandCount++; if (w.TileCity[t] >= 0) nationsHeldCount++; }
            }
            return nationsLandCount == 0 ? 0 : Mathf.RoundToInt(100f * nationsHeldCount / nationsLandCount);
        }

        void DrawPeoples(Pane card, ArchiveWindow x, EmpireWorld w)
        {
            var peoples = w.LiveRealms.Where(r => r.Alive).GroupBy(r => CultureId(r) ?? "").Select(g => (id: g.Key, name: CultureName(g.Key), n: g.Count())).OrderByDescending(p => p.n).ToList();
            int total = Math.Max(1, peoples.Sum(p => p.n));
            var shown = peoples.Take(peoples.Count > 6 ? 5 : 6).ToList();
            if (peoples.Count > 6) shown.Add((null, "其余", peoples.Skip(5).Sum(p => p.n)));
            const int radius = 30;
            float side = (2 * radius + 6) * 2f, room = card.H, row = Mathf.Min(32f, room / Math.Max(1, shown.Count)), at = (room - row * shown.Count) / 2f;
            card.Pie(shown.Select((p, i) => ((float)p.n / total, ShellColors.Hex(PartTones[i]), (string)null)).ToList(), -4f, (room - side) / 2f, radius, 15, "people");
            for (int i = 0; i < shown.Count; i++)
            {
                var p = shown[i]; float y = at + i * row, lx = side + 2f;
                card.Fill(lx, y + 2f, 4f, row - 4f, ShellColors.Hex(PartTones[i]));
                card.Text(p.name, lx + 10f, y, card.W - lx - 42f, row, ShellColors.Text, 14f);
                card.Text(p.n.ToString(), card.W - 32f, y, 32f, row, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                if (p.id != null) card.Hit(lx, y, card.W - lx, row, () => { nationsCulture = p.id; x.Again(); }, p.name, "占列国 " + Mathf.RoundToInt(100f * p.n / total) + "%");
            }
        }

        void DrawRise(Pane card, EmpireWorld w)
        {
            int since = w.Month - 120;
            var lines = new List<(string, string, Color32, Action)>();
            var entries = w.Annals.Entries;
            for (int i = entries.Count - 1; i >= 0 && entries[i].Month >= since && lines.Count < 40; i--)
            {
                var e = entries[i];
                if (e.Kind != AnnalKind.RealmFounded && e.Kind != AnnalKind.RealmEnded && e.Kind != AnnalKind.Secession) continue;
                var r = e.A >= 0 && e.A < w.Realms.Count ? w.Realms[e.A] : null;
                string what = e.Kind == AnnalKind.RealmEnded ? "灭亡" : e.Kind == AnnalKind.Secession ? "自立" : "立国";
                lines.Add((YearText(w, e.Month) + " 年", (r?.Name ?? "?") + what, e.Kind == AnnalKind.RealmEnded ? ShellColors.Red : e.Kind == AnnalKind.Secession ? ShellColors.Orange : ShellColors.Green,
                    r != null && r.Alive ? () => OpenCoreState(r) : (Action)null));
            }
            card.Log(lines, "十年无兴亡", 70f);
        }

        void DrawFallen(EmpireWorld w, Pane page)
        {
            var fallen = w.Realms.Where(r => !r.Alive).OrderByDescending(r => r.EndedMonth).ToList();
            float top = page.Head(new (string, bool, Action)[] { ("已亡之国", true, null) }, ("tablet", fallen.Count + " 国", ShellColors.Muted, "已亡之国"));
            var card = page.Card(0f, top, page.W, page.H - top, "亡国录", "tablet", "立国 — 亡国");
            if (fallen.Count == 0) { card.Empty("tablet", "尚无亡国"); return; }
            const float row = 46f; const int columns = 3;
            int shown = Math.Min(fallen.Count, 180);
            var list = card.Scroll(0f, 0f, card.W, card.H, Mathf.Ceil(shown / (float)columns) * row, "fallen");
            float wide = (list.W - 6f * (columns - 1)) / columns;
            for (int i = 0; i < shown; i++)
            {
                var r = fallen[i];
                var cell = list.Cell(i % columns * (wide + 6f), i / columns * row, wide, row - 6f);
                cell.Fill(8f, 10f, 26f, 19f, ShellColors.Shade(Ink(r.Color), .7f));
                cell.Text(r.Name, 42f, 0f, 110f, 40f, ShellColors.Text, 15f);
                cell.Text(YearOf(w, r.FoundedMonth) + "—" + YearOf(w, r.EndedMonth) + " 年", 150f, 0f, wide - 158f, 40f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, wide, 40f, null, r.Name, CultureOf(r) + " · 国祚 " + Math.Max(0, (r.EndedMonth - r.FoundedMonth) / 12) + " 年");
            }
        }

        // ───────── 国务 ─────────
        MapPicker shellStateMap, shellCitiesMap, shellForeignMap; EmpireWorld shellStateWorld, shellCitiesWorld, shellForeignWorld; object shellStateAim, shellCitiesAim, shellForeignAim;
        int stateFinanceTab;

        ShellRail StateRail(ArchiveWindow x)
        {
            var w = CoreHere(); var r = StateRealm(w);
            x.SetNation(w, r);
            if (r == null) { x.SetTitle("国务"); return ShellRail.Of("governance", "国务", "尚未选中国家"); }
            x.SetTitle(r.Name);
            var k = r.Ruler != null && r.Ruler.Alive ? r.Ruler : null;
            var rail = ShellRail.Of(w, r, k == null ? "宜早立新君" : w.AgeOf(k) + " 岁 · 在位 " + Math.Max(0, (w.Month - ReignStart(w, r)) / 12) + " 年",
                RegimeOf(r) + " · " + CultureOf(r) + "\n立国 " + r.GetAge() + " 年\n都城 " + (r.Capital != null ? r.Capital.Name : "—"),
                k == null ? () => OpenCoreCrown(r) : () => OpenCoreClan(k.Clan, k));
            rail.Nav("overview", "governance", "概要");
            if (EmpireMembershipService.MapEmpire(r)?.CoreKingdom != null) rail.Nav("domain", "peaks", "帝国疆域");
            rail.Nav("finance", "cash_coins", "国库", w.Ledger.Realm(r.Id).Treasury < 0 ? "亏" : null, true);
            rail.Nav("cities", "city", "城池", r.Cities.Count(c => c.Alive).ToString());
            rail.Nav("lineage", "book", "国史");
            rail.Nav("foreign", "envoy", "外交", r.Wars.Count > 0 ? r.Wars.Count.ToString() : null, true, tip: r.Wars.Count > 0 ? "正打着 " + r.Wars.Count + " 场仗" : null);
            rail.Nav("military", "helmet", "军事");
            rail.Nav("culture", "bulb", "文明");
            rail.Foot.Add(("crown", "立君", () => OpenCoreCrown(r), null));
            rail.Foot.Add(("globe", "列国榜", OpenCoreNations, null));
            return rail;
        }

        bool DrawState(ArchiveWindow x, Pane page)
        {
            var w = CoreHere(); var r = StateRealm(w);
            if (w == null || r == null) return NoCore(page, "尚未选中国家。点地图上某国的地块，或在列国榜中点选。");
            switch (x.Page)
            {
                case "finance": DrawFinance(w, r, page, x); return true;
                case "cities": DrawCities(w, r, page); return true;
                case "lineage": DrawLineage(w, r, page); return true;
                case "foreign": DrawForeign(w, r, page); return true;
                case "culture": DrawCulture(w, r, page); return true;
                case "military": return DrawMilitary(w, r, page);
                case "domain": return false;
                default: DrawSummary(w, r, page, x); return true;
            }
        }

        MapPicker RealmMap(ref MapPicker picker, ref EmpireWorld world, ref object aimed, EmpireWorld w, Realm r, float width, float height, HashSet<Realm> lit, Func<Realm, Color32> colour, float margin,
            Action<Realm> pick, IEnumerable<int> tiles)
        {
            if (picker == null || !ReferenceEquals(world, w)) { world = w; picker = new MapPicker(w.Map, (int)width - 4, (int)height - 4); aimed = null; }
            return AimedMap(ref picker, ref world, ref aimed, w, r, tiles, margin,
                t => { int c = w.TileCity[t]; if (c < 0) return -1; var z = w.Cities[c].Realm; return z != null && z.Alive ? z.Id : -1; },
                id =>
                {
                    var z = w.Realms[id]; bool near = z == r || lit.Contains(z);
                    return new MapPicker.Look { Fill = colour(z), Label = near ? z.Name : null, Clickable = true, Edge = z == r ? MapPicker.Edge.Gold : MapPicker.Edge.Plain,
                        CapitalTilePlusOne = near && z.Capital != null && z.Capital.Alive ? z.Capital.Tile + 1 : 0 };
                }, id => pick(w.Realms[id]), citySubGeometry: true);
        }

        static HashSet<Realm> Neighbours(Realm r)
        {
            var near = new HashSet<Realm>();
            foreach (var c in r.Cities) if (c.Alive) foreach (var n in SafeValue(() => c.NeighbourRealms, new HashSet<Realm>())) if (n != null && n != r && n.Alive) near.Add(n);
            return near;
        }

        // 概要：左边疆域图与朝堂，右边国力、眼下、往来
        void DrawSummary(EmpireWorld w, Realm r, Pane page, ArchiveWindow x)
        {
            var books = w.Ledger.Realm(r.Id);
            var live = w.LiveRealms.Where(z => z.Alive).ToList();
            double mine = SafeValue(() => r.PopulationCount(), 0);
            int rank = 1 + live.Count(z => z != r && SafeValue(() => z.PopulationCount(), 0) > mine);
            float stability = AverageStability(w, r);
            float top = page.Head(new (string, bool, Action)[] { ("本国", true, null), ("对准地图", false, () => FocusCoreRealm(r)) },
                ("shield", "第 " + rank, rank <= 3 ? ShellColors.Gold : ShellColors.Text, "天下名次，按人口"),
                ("seal", books.Legitimacy.ToString(), books.Legitimacy < 50 ? ShellColors.Red : ShellColors.Green, "正统"),
                ("houses", stability.ToString("0"), Worry(stability, 70, 40), "各城平均稳定"));
            const float left = 546f, upper = 412f;
            var map = page.Card(0f, top, left, upper, "疆域", "peaks", r.Cities.Count(c => c.Alive) + " 城 · " + r.Cities.Sum(c => c.Tiles.Count).ToString("N0") + " 格");
            var near = Neighbours(r);
            PlaceMap(map, 0f, 0f, RealmMap(ref shellStateMap, ref shellStateWorld, ref shellStateAim, w, r, map.W, map.H, near,
                z => z == r ? Ink(z.Color) : near.Contains(z) ? (Color32)Color.Lerp(Ink(z.Color), new Color(.24f, .2f, .17f), .5f) : Dim, .5f,
                z => { if (z == r) FocusCoreRealm(r); else OpenCoreDiplomacy(r, z); }, r.Cities.SelectMany(c => c.Tiles)));
            DrawCourtSeats(page, 0f, top + upper + 8f, left, page.H - top - upper - 8f, w, r);

            float rx = left + 8f, rw = page.W - rx;
            var power = page.Card(rx, top, rw, 244f, "国力", "shield", "天下第 " + rank);
            var tech = SafeValue(() => TechnologySystem.GetState(CultureId(r)), null);
            long net = 0; var months = SafeValue(() => TreasurySystem.MonthlyFlows(r), null);
            if (months != null) foreach (var m in months) net += m.In - m.Out;
            int men = MenOf(r);
            float cw = (power.W - 6f) / 2f, ch = (power.H - 12f) / 3f;
            void Cell(int i, string icon, string label, string value, string extra, Color32 color, Action open, string tip)
            {
                var c = power.Cell(i % 2 * (cw + 6f), i / 2 * (ch + 6f), cw, ch);
                c.Icon(icon, 10f, (ch - 28f) / 2f);
                c.Text(label, 46f, 5f, cw - 52f, 20f, ShellColors.Muted, 14f);
                c.Text(value, 46f, 25f, cw - 52f, 24f, color, 18f);
                float at = 46f + Pane.TextWidth(value, 18f) + 8f;
                if (extra != null && cw - at > 30f) c.Text(extra, at, 26f, cw - at - 6f, 22f, ShellColors.Muted, 14f);
                c.Hit(0f, 0f, cw, ch, open, label, tip);
            }
            double all = live.Sum(z => (double)SafeValue(() => z.PopulationCount(), 0));
            Cell(0, "people", "人口", Arc.Count(mine), all > 0 ? "占天下 " + (100 * mine / all).ToString("0.#") + "%" : null, ShellColors.Text, () => x.Go("cities"), "列国人口的份额");
            Cell(1, "helmet", "兵力", men.ToString("N0"), r.Wars.Count > 0 ? "交战" : null, ShellColors.Text, () => x.Go("military"), "各城驻军加野战军团");
            Cell(2, "cash_coins", "国库", Arc.Count(books.Treasury), months == null ? null : Signed(net) + "/年", books.Treasury < 0 ? ShellColors.Red : ShellColors.Gold, () => x.Go("finance"), "现有钱粮与近十二个月的结余");
            Cell(3, "city", "城池", r.Cities.Count(c => c.Alive).ToString(), "都" + (r.Capital?.Name ?? "—"), ShellColors.Text, () => x.Go("cities"), null);
            Cell(4, "bulb", "科技", tech == null ? "—" : tech.researched_techs.Count + " 项", Safe(() => TechnologySystem.GetEraName(CultureId(r))), ShellColors.Cyan, () => x.Go("culture"), CultureOf(r));
            Cell(5, "money_bag", "腐败", Pct(books.Corruption), null, books.Corruption > .25f ? ShellColors.Red : ShellColors.Text, () => x.Go("finance"), "全国平均");

            // 眼下：要拿主意的事，没有的就写平安
            float y = top + 252f; const float tiesHeight = 4 * 40f + 54f;
            float nowHeight = page.H - y - tiesHeight - 8f;
            var now = new List<(string icon, string text, Color32 color, Action open)>();
            if (r.Ruler == null || !r.Ruler.Alive) now.Add(("crown", "君位空悬，宜早立新君", ShellColors.Red, () => OpenCoreCrown(r)));
            foreach (var war in r.Wars) { var v = war; now.Add(("swords", WarName(v) + "，已打 " + v.AgeYears() + " 年", ShellColors.Red, () => OpenCoreWar(v))); }
            if (books.Unpaid > 0) now.Add(("helmet", "欠饷 " + Arc.Count(books.Unpaid) + "，军心不稳", ShellColors.Orange, () => x.Go("finance")));
            if (books.Treasury < 0) now.Add(("cash_coins", "国库亏空 " + Arc.Count(-books.Treasury), ShellColors.Red, () => x.Go("finance")));
            foreach (var c in r.Cities.Where(c => c.Alive && w.Ledger.City(c.Id).Stability < 50).OrderBy(c => w.Ledger.City(c.Id).Stability).Take(4))
            { var city = c; now.Add(("houses", c.Name + "不稳，稳定 " + w.Ledger.City(c.Id).Stability.ToString("0"), ShellColors.Orange, () => FocusCoreTile(city.Tile))); }
            if (books.Pressure > 60) now.Add(("broken_chain", "王朝积弊 " + books.Pressure.ToString("0"), ShellColors.Orange, () => x.Go("finance")));
            if (tech != null && !string.IsNullOrEmpty(tech.current_tech)) now.Add(("bulb", "正在研究" + Safe(() => TechnologySystem.GetTechName(tech.current_tech, CultureId(r)), tech.current_tech), ShellColors.Cyan, () => x.Go("culture")));
            var agenda = page.Card(rx, y, rw, nowHeight, "眼下", "sun", now.Count > 0 ? now.Count + " 事" : null);
            if (now.Count == 0) agenda.Text("四境安宁，诸事平顺", 0f, 0f, agenda.W, agenda.H, ShellColors.Muted, 15f, TextAnchor.MiddleCenter);
            var list = agenda.Scroll(0f, 0f, agenda.W, agenda.H, now.Count * 39f, "now");
            for (int i = 0; i < now.Count; i++)
            {
                var n = now[i]; var line = list.Cell(0f, i * 39f, list.W, 34f);
                line.Icon(n.icon, 6f, 3f);
                line.Text(n.text, 41f, 0f, line.W - 60f, 34f, n.color, 15f);
                line.Text("›", line.W - 18f, 0f, 12f, 34f, ShellColors.Muted, 16f, TextAnchor.MiddleCenter);
                line.Hit(0f, 0f, line.W, 34f, n.open);
            }

            // 往来：宗主、属国、盟友、敌国，一排小旗
            var ties = page.Card(rx, page.H - tiesHeight, rw, tiesHeight, "往来", "envoy", near.Count + " 邻国");
            var alliance = r.GetAlliance();
            var enemies = SafeValue(() => r.GetEnemies(), new List<Realm>());
            var empire = SafeValue(() => r.GetEmpire(), null);
            var lord = empire?.CoreKingdom != null && empire.CoreKingdom != r && empire.CoreKingdom.Alive ? new List<Realm> { empire.CoreKingdom } : new List<Realm>();
            var members = empire != null && empire.CoreKingdom == r ? live.Where(z => z != r && SafeValue(() => z.GetEmpire(), null) == empire).ToList() : new List<Realm>();
            var allies = alliance == null ? new List<Realm>() : SafeValue(() => alliance.Members.Where(m => m != r && m.Alive).ToList(), new List<Realm>());
            TieRow(ties, 0, w, "token", "宗主", lord, z => OpenCoreState(z));
            TieRow(ties, 1, w, "banners", "属国", members, z => OpenCoreState(z));
            TieRow(ties, 2, w, "hands", "盟友", allies, z => OpenCoreDiplomacy(r, z));
            TieRow(ties, 3, w, "swords", "敌国", enemies, z => OpenCoreDiplomacy(r, z));
        }

        static void TieRow(Pane card, int i, EmpireWorld w, string icon, string label, List<Realm> realms, Action<Realm> open)
        {
            float y = i * 40f;
            card.Icon(icon, 0f, y + 4f, 28f, realms.Count == 0);
            card.Text(label, 34f, y, 50f, 36f, realms.Count == 0 ? ShellColors.Locked : ShellColors.Text, 15f);
            if (realms.Count == 0) { card.Text("无", 90f, y, 60f, 36f, ShellColors.Locked, 14f); return; }
            int room = Mathf.FloorToInt((card.W - 90f) / 50f), shown = realms.Count > room ? room - 1 : realms.Count;
            for (int n = 0; n < shown; n++) { var z = realms[n]; card.Flag(w, z, 90f + n * 50f, y + 3f, 43f, () => open(z)); }
            if (realms.Count > shown) card.Text("+" + (realms.Count - shown), 90f + shown * 50f, y, 46f, 36f, ShellColors.Muted, 15f);
        }

        // 朝堂：华夏官制的国家列在任的高官，别的列储君、王室与城主
        void DrawCourtSeats(Pane page, float x, float y, float width, float height, EmpireWorld w, Realm r)
        {
            var seats = new List<(string title, Person p, string note)>();
            var heir = SafeValue(() => r.GetHeir(), null);
            seats.Add(("储君", heir, heir == null ? "未立" : KinOf(r.Ruler, heir) + " · " + w.AgeOf(heir) + " 岁"));
            bool court = AW3FeatureGate.IsEnabledForRealm(w, r, AW3FeatureGate.CourtFeature);
            if (court)
                foreach (var o in SafeValue(() => AW3CourtAdapter.GetRealmOfficials(w, r.Id), new List<AW3OfficialCareerRecord>()).OrderByDescending(o => o.Rank))
                {
                    if (seats.Count >= 4) break;
                    var p = o.PersonId >= 0 && o.PersonId < w.People.Count ? w.People[o.PersonId] : null;
                    if (p == null || !p.Alive || string.IsNullOrEmpty(o.CurrentOfficeTitle) || seats.Any(s => s.p == p)) continue;
                    seats.Add((o.CurrentOfficeTitle, p, w.AgeOf(p) + " 岁 · 政绩 " + o.CivilMerit.ToString("0")));
                }
            foreach (var c in r.Cities.Where(c => c.Alive).OrderByDescending(c => c.Population))
            {
                if (seats.Count >= 4) break;
                var p = w.Living.FirstOrDefault(z => z.City == c && z.IsCityLeader());
                if (p != null && seats.All(s => s.p != p)) seats.Add((c.Name + "城主", p, w.AgeOf(p) + " 岁 · 名望 " + p.Renown));
            }
            while (seats.Count < 4) seats.Add(("空缺", null, "—"));
            var card = page.Card(x, y, width, height, "朝堂", "hu", court ? "官署录 ›" : null);
            if (court) page.Hit(x + width - 110f, y + 6f, 100f, 28f, () => OpenAW3CourtWindow(r, 0));
            float wide = (card.W - 8f) / 2f, tall = (card.H - 8f) / 2f;
            for (int i = 0; i < 4; i++)
            {
                var (title, p, note) = seats[i];
                var cell = card.Cell(i % 2 * (wide + 8f), i / 2 * (tall + 8f), wide, tall);
                float a = Mathf.Min(64f, tall - 14f);
                cell.Avatar(w, p, 10f, (tall - a) / 2f, a);
                float lx = a + 22f, ly = (tall - 66f) / 2f;
                cell.Text(title, lx, ly, wide - lx - 8f, 22f, ShellColors.Gold, 15f);
                cell.Text(p == null ? "空缺" : w.FullName(p), lx, ly + 22f, wide - lx - 8f, 22f, p == null ? ShellColors.Orange : ShellColors.Text);
                cell.Text(note, lx, ly + 44f, wide - lx - 8f, 22f, ShellColors.Muted, 14f);
                if (p != null) { var q = p; cell.Hit(0f, 0f, wide, tall, () => OpenCoreClan(q.Clan, q), w.FullName(p), Role(w, p) + "\n" + Talents(p)); }
            }
        }

        // ───────── 国库 ─────────
        void DrawFinance(EmpireWorld w, Realm r, Pane page, ArchiveWindow x)
        {
            var books = w.Ledger.Realm(r.Id);
            bool flows = PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) && SafeValue(() => TreasurySystem.Enabled(r), false);
            void Tab(int t) { stateFinanceTab = t; x.Again(); }
            float top = page.Head(new (string, bool, Action)[] { ("收支", stateFinanceTab == 0, () => Tab(0)), ("吏治", stateFinanceTab == 1, () => Tab(1)), ("国债", stateFinanceTab == 2, () => Tab(2)), ("工商世家", stateFinanceTab == 3, () => Tab(3)) },
                ("cash_coins", books.Treasury.ToString("N0"), books.Treasury < 0 ? ShellColors.Red : ShellColors.Gold, "国库"),
                ("helmet", books.Unpaid > 0 ? "欠 " + Arc.Count(books.Unpaid) : "足饷", books.Unpaid > 0 ? ShellColors.Red : ShellColors.Text, "军饷"));
            if (stateFinanceTab == 1) { DrawGovernance(w, r, page, top); return; }
            if (!flows) { page.Card(0f, top, page.W, page.H - top, "国库", "cash_coins").Empty("cash_coins", "国库尚无收支记录"); return; }
            if (stateFinanceTab == 2) DrawDebt(w, r, page, top);
            else if (stateFinanceTab == 3) DrawTrade(w, r, page, top);
            else DrawFlow(w, r, page, top);
        }

        void DrawFlow(EmpireWorld w, Realm r, Pane page, float top)
        {
            const float upper = 290f, side = 290f;
            var report = TreasurySystem.Report(r);
            DrawMonths(page.Card(0f, top, page.W, upper, "近十二个月的收支", "cash_coins"), report, SafeValue(() => TreasurySystem.MonthlyFlows(r), new List<TreasuryMonth>()));
            float y = top + upper + 8f, height = page.H - y, half = (page.W - side - 16f) / 2f;
            long treasury = w.Ledger.Realm(r.Id).Treasury;
            DrawSources(page.Card(0f, y, half, height, "收入", "ingots", Arc.Count(report.income + report.transfer_in)), report.income_sources, "ingots",
                ("open_book", "期初国库", Arc.Count(treasury - report.cash_balance), ShellColors.Text));
            DrawSources(page.Card(half + 8f, y, half, height, "支出", "helmet", Arc.Count(report.expense + report.transfer_out)), report.expense_sources, "cash_coins",
                ("open_book", "如今国库", Arc.Count(treasury), ShellColors.Gold));
            float rx = page.W - side;
            var rate = page.Card(rx, y, side, 122f, "税率", "staff", null, true);
            float tax = (float)SafeValue(() => r.GetTaxRate(), 0d), burden = SafeValue(() => HarshRuleSystem.GetBurden(r), 0f);
            rate.Meter(0f, 0f, rate.W, "staff", "税率", tax, ShellColors.Gold, Mathf.RoundToInt(tax * 100f) + "%", 64f, 44f);
            rate.Meter(0f, 34f, rate.W, "people", "民怨", burden / 100f, burden > 60f ? ShellColors.Against : burden > 30f ? ShellColors.Hex(0xB08A3E) : ShellColors.For, burden.ToString("0"), 64f, 44f, "苛政积下的民怨，高了会起变乱");
            var empire = SafeValue(() => r.GetEmpire(), null);
            var members = empire == null || empire.CoreKingdom != r ? new List<(Realm z, long paid)>()
                : w.LiveRealms.Where(z => z.Alive && z != r && SafeValue(() => z.GetEmpire(), null) == empire && TreasurySystem.Enabled(z))
                    .Select(z => (z, paid: SafeValue(() => TreasurySystem.Report(z).transfer_out, 0L))).OrderByDescending(t => t.paid).ToList();
            var card = page.Card(rx, y + 130f, side, height - 130f, "各国上供", "banners", members.Count == 0 ? null : Arc.Count(members.Sum(m => m.paid)));
            if (members.Count == 0) { card.Text("没有成员国上供", 0f, 0f, card.W, card.H, ShellColors.Muted, 15f, TextAnchor.MiddleCenter); return; }
            const float row = 39f;
            float most = Mathf.Max(1f, members.Max(m => m.paid));
            var list = card.Scroll(0f, 0f, card.W, card.H, members.Count * row, "tributes");
            for (int i = 0; i < members.Count; i++)
            {
                var (z, paid) = members[i]; float at = i * row;
                list.Flag(w, z, 0f, at + 5f, 38f);
                list.Text(z.Name, 46f, at, 62f, row - 2f, ShellColors.Text, 15f);
                string value = Arc.Count(paid); float wide = Mathf.Max(34f, Pane.TextWidth(value, 15f) + 4f);
                list.Bar(112f, at + 14f, list.W - 112f - wide - 6f, 9f, (paid / most, ShellColors.Gold));
                list.Text(value, list.W - wide, at, wide, row - 2f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
                list.Hit(0f, at, list.W, row, () => OpenCoreState(z), z.Name);
            }
        }

        // 上收下支的月度图，右边三个大数
        static void DrawMonths(Pane card, TreasuryReport report, List<TreasuryMonth> months)
        {
            const float stats = 342f, label = 20f;
            float width = card.W - stats - 14f, height = card.H - label;
            double most = Math.Max(1d, months.Select(m => (double)Math.Max(m.In, m.Out)).DefaultIfEmpty(1d).Max());
            float middle = Mathf.Round(height * .52f), step = width / Mathf.Max(1, months.Count);
            for (int i = 0; i < months.Count; i++)
            {
                var m = months[i];
                float x = Mathf.Round(i * step) + 3f, bar = Mathf.Round(step) - 7f;
                float up = Mathf.Round((float)(m.In / most) * (middle - 6f) / 2f) * 2f, down = Mathf.Round((float)(m.Out / most) * (height - middle - 6f) / 2f) * 2f;
                if (up > 0f) { card.Fill(x, middle - up, bar, up, ShellColors.For); card.Fill(x, middle - up, bar, 2f, ShellColors.Shade(ShellColors.For, 1.4f)); }
                if (down > 0f) card.Fill(x, middle + 2f, bar, down, ShellColors.Against);
                string name = m.months_ago == 0 ? "本月" : m.month + "月";
                card.Text(name, x - 4f, height, bar + 8f, label, m.months_ago == 0 ? ShellColors.Gold : ShellColors.Muted, 13f, TextAnchor.MiddleCenter);
                card.Hit(Mathf.Round(i * step), 0f, step, height + label, null, name, !m.has_data ? "没有记录"
                    : "收 " + Arc.Count(m.In) + "\n" + Flows(m.inflow) + "支 " + Arc.Count(m.Out) + "\n" + Flows(m.outflow) + "结余 " + Signed(m.In - m.Out));
            }
            card.Fill(0f, middle, width, 2f, ShellColors.Rule);
            float at = card.W - stats, tall = (card.H - 16f) / 3f;
            card.Stat(at, 0f, stats, tall, "ingots", "这一年收入", "+" + Arc.Count(report.income + report.transfer_in), ShellColors.Green);
            card.Stat(at, tall + 8f, stats, tall, "helmet", "这一年支出", "−" + Arc.Count(report.expense + report.transfer_out), ShellColors.Red);
            card.Stat(at, 2f * (tall + 8f), stats, tall, "cash_coins", "结余", Signed(report.cash_balance), report.cash_balance < 0L ? ShellColors.Red : ShellColors.Gold);
        }

        static string Flows(Dictionary<string, long> flows) => string.Concat(flows.Where(p => p.Value > 0L).OrderByDescending(p => p.Value).Select(p => "  " + FiscalName(p.Key) + " " + Arc.Count(p.Value) + "\n"));

        static string SourceIcon(string key)
        {
            switch (key)
            {
                case "LandTax": case "SharedLandTax": return "farmland";
                case "ResidentTax": case "SharedResidentTax": return "people";
                case "CommercialTax": case "SharedCommercialTax": case "PublicTrade": return "market";
                case "IndustrialTax": case "SharedIndustrialTax": case "PublicEnterprise": return "factory";
                case "InternalTransfer": case "ImperialLevy": return "banners";
                case "Tribute": case "Diplomacy": case "Gift": case "Reparations": return "envoy";
                case "Military": case "MilitaryArrears": return "helmet";
                case "War": return "swords";
                case "Garrison": case "GarrisonArrears": return "shield";
                case "Administration": return "hu";
                case "Governance": case "GovernanceArrears": return "governance";
                case "Welfare": return "wheat";
                case "Maintenance": return "chain";
                case "Research": return "bulb";
                case "Construction": return "brush";
                case "Corruption": return "money_bag";
                case "Policy": return "edict";
                case "Palace": return "palace";
                case "Tithe": case "Rites": return "temple";
                case "Customs": return "anchor";
                case "Borrowing": case "DebtInterest": case "DebtPrincipal": return "seal";
                case "RecoveredFunds": return "keys";
                default: return "cash_coins";
            }
        }

        // 一张饼带图例，底下一行账目
        static void DrawSources(Pane card, Dictionary<string, long> sources, string middle, (string icon, string label, string value, Color32 color) foot)
        {
            card.Fill(0f, card.H - 36f, card.W, 2f, ShellColors.Rule);
            card.Line(0f, card.H - 30f, card.W, foot.icon, foot.label, foot.value, foot.color);
            var items = (sources ?? new Dictionary<string, long>()).Where(p => p.Value > 0L).OrderByDescending(p => p.Value).ToList();
            if (items.Count == 0) { card.Text("无", 0f, 0f, card.W, card.H - 40f, ShellColors.Muted, 16f, TextAnchor.MiddleCenter); return; }
            double total = items.Sum(p => (double)p.Value);
            const int most = 7, radius = 37;
            var shown = items.Take(items.Count > most ? most - 1 : most).Select(p => (icon: SourceIcon(p.Key), name: FiscalName(p.Key), value: p.Value, tip: (string)null)).ToList();
            if (items.Count > most)
            {
                var rest = items.Skip(most - 1).ToList();
                shown.Add(("list", "其他", rest.Sum(p => p.Value), string.Join("\n", rest.Select(p => FiscalName(p.Key) + " " + Arc.Count(p.Value)))));
            }
            float room = card.H - 44f, side = (2 * radius + 6) * 2f;
            card.Pie(shown.Select((p, i) => ((float)(p.value / total), ShellColors.Hex(PartTones[i]), (string)null)).ToList(), 0f, Mathf.Max(0f, (room - side) / 2f), radius, 19, middle);
            float row = Mathf.Min(38f, room / shown.Count), at = (room - row * shown.Count) / 2f, x = side + 8f, width = card.W - x;
            for (int i = 0; i < shown.Count; i++)
            {
                var p = shown[i]; float line = at + i * row;
                card.Fill(x, line, 3f, row, ShellColors.Hex(PartTones[i]));
                card.Icon(p.icon, x + 7f, line + (row - 26f) / 2f, 26f);
                card.Text(p.name, x + 37f, line, width - 79f, row, ShellColors.Text, 14f);
                card.Text(Mathf.RoundToInt((float)(100 * p.value / total)) + "%", card.W - 42f, line, 42f, row, ShellColors.Text, 14f, TextAnchor.MiddleRight);
                card.Hit(x, line, width, row, null, p.name + "  " + Arc.Count(p.value), p.tip);
            }
        }

        void DrawGovernance(EmpireWorld w, Realm r, Pane page, float top)
        {
            var books = w.Ledger.Realm(r.Id);
            const float left = 340f; float height = page.H - top;
            var sick = page.Card(0f, top, left, height, "积弊", "broken_chain", books.Pressure > 60 ? "积重" : "尚可", true);
            float worst = Mathf.Clamp01((float)books.Pressure / 100f);
            sick.Picture(ShellArt.Gauge(worst), (sick.W - 200f) / 2f, 4f, 200f, 110f);
            sick.Text(books.Pressure.ToString("0"), 0f, 70f, sick.W, 40f, books.Pressure > 60 ? ShellColors.Red : ShellColors.Text, 28f, TextAnchor.MiddleCenter);
            sick.Text("王朝积弊", 0f, 114f, sick.W, 24f, ShellColors.Muted, 14f, TextAnchor.MiddleCenter);
            sick.Stat(0f, 152f, sick.W, 60f, "seal", "正统", books.Legitimacy.ToString(), books.Legitimacy < 50 ? ShellColors.Red : ShellColors.Green);
            sick.Stat(0f, 220f, sick.W, 60f, "money_bag", "全国腐败", Pct(books.Corruption), books.Corruption > .25f ? ShellColors.Red : ShellColors.Text);
            sick.Stat(0f, 288f, sick.W, 60f, "helmet", "欠饷", books.Unpaid.ToString("N0"), books.Unpaid > 0 ? ShellColors.Red : ShellColors.Text);
            var cities = r.Cities.Where(c => c.Alive).OrderBy(c => w.Ledger.City(c.Id).Stability).ToList();
            var card = page.Card(left + 8f, top, page.W - left - 8f, height, "各城吏治", "governance", "稳定低的在上");
            const float row = 40f;
            var list = card.Scroll(0f, 0f, card.W, card.H, cities.Count * row, "governance");
            for (int i = 0; i < cities.Count; i++)
            {
                var c = cities[i]; var acc = w.Ledger.City(c.Id);
                var line = list.Cell(0f, i * row, list.W, row - 5f);
                line.Icon("city", 8f, 3f);
                line.Text(c.Name, 44f, 0f, 120f, 35f, c.IsCapital() ? ShellColors.Gold : ShellColors.Text, 15f);
                line.Text("稳定", 170f, 0f, 36f, 35f, ShellColors.Muted, 13f);
                line.Bar(208f, 13f, 130f, 9f, (acc.Stability / 100f, acc.Stability < 50f ? ShellColors.Orange : ShellColors.For));
                line.Text(acc.Stability.ToString("0"), 344f, 0f, 34f, 35f, acc.Stability < 50f ? ShellColors.Orange : ShellColors.Text, 14f, TextAnchor.MiddleRight);
                line.Text("腐败", 396f, 0f, 36f, 35f, ShellColors.Muted, 13f);
                line.Bar(434f, 13f, line.W - 434f - 58f, 9f, (acc.Corruption, acc.Corruption > .25f ? ShellColors.Against : ShellColors.Hex(0xB08A3E)));
                line.Text(Pct(acc.Corruption), line.W - 54f, 0f, 46f, 35f, ShellColors.Text, 14f, TextAnchor.MiddleRight);
                line.Hit(0f, 0f, line.W, 35f, () => FocusCoreTile(c.Tile));
            }
        }

        void DrawDebt(EmpireWorld w, Realm r, Pane page, float top)
        {
            float height = page.H - top; const float left = 340f;
            long debt = StateDebtSystem.Outstanding(r), income = SafeValue(() => StateDebtSystem.AnnualStableIncome(r), 0L);
            bool defaulted = SafeValue(() => StateDebtSystem.DefaultedRecently(r), false);
            if (debt <= 0L) { page.Card(0f, top, page.W, height, "国债", "seal", defaulted ? "一年内违过约" : null).Empty("seal", "没有未偿的国债"); return; }
            float rate = SafeValue(() => StateDebtSystem.AverageRate(r), 0f);
            double years = income > 0L ? debt / (double)income : 0d;
            var card = page.Card(0f, top, left, height, "国债", "seal", defaulted ? "一年内违过约" : "按期付息", true);
            card.Picture(ShellArt.Gauge((float)Math.Min(1d, years / 3d)), (card.W - 200f) / 2f, 4f, 200f, 110f);
            card.Text(income > 0L ? years.ToString("0.0") : "—", 0f, 70f, card.W, 40f, years > 2d ? ShellColors.Red : ShellColors.Text, 28f, TextAnchor.MiddleCenter);
            card.Text("相当于几年经常收入", 0f, 114f, card.W, 24f, ShellColors.Muted, 14f, TextAnchor.MiddleCenter);
            card.Stat(0f, 152f, card.W, 60f, "seal", "本金", Arc.Count(debt), ShellColors.Orange);
            card.Stat(0f, 220f, card.W, 60f, "staff", "平均年息", (rate * 100f).ToString("0.0") + "%");
            card.Stat(0f, 288f, card.W, 60f, "calendar", "一年利息", Arc.Count(debt * (double)rate), ShellColors.Orange);
            var bonds = (StateDebtSystem.Bonds(r) ?? new List<StateBond>()).Where(b => b.principal > 0L).OrderByDescending(b => b.principal).ToList();
            var list = page.Card(left + 8f, top, page.W - left - 8f, height, "谁借的", "list", bonds.Count + " 笔");
            var rows = list.Scroll(0f, 0f, list.W, list.H, bonds.Count * 44f, "bonds");
            float most = Mathf.Max(1f, bonds.Select(b => (float)b.principal).DefaultIfEmpty(1f).Max());
            for (int i = 0; i < bonds.Count; i++)
            {
                var b = bonds[i];
                var company = b.company_id > 0 ? SafeValue(() => CompanySystem.All.FirstOrDefault(c => c.id == b.company_id), null) : null;
                string lender = company?.name ?? w.Cities.FirstOrDefault(c => c.Id == b.city_id)?.Name ?? "—";
                var line = rows.Cell(0f, i * 44f, rows.W, 40f);
                line.Icon(b.company_id > 0 ? "factory" : "city", 8f, 6f);
                line.Text(lender, 44f, 0f, 170f, 40f);
                line.Bar(222f, 15f, line.W - 222f - 190f, 10f, (b.principal / most, ShellColors.Gold));
                line.Text(Arc.Count(b.principal), line.W - 180f, 0f, 90f, 40f, ShellColors.Orange, 16f, TextAnchor.MiddleRight);
                line.Text((b.rate * 100f).ToString("0.0") + "%", line.W - 78f, 0f, 68f, 40f, ShellColors.Muted, 15f, TextAnchor.MiddleRight);
            }
        }

        void DrawTrade(EmpireWorld w, Realm r, Pane page, float top)
        {
            float height = page.H - top, half = (page.W - 8f) / 2f;
            var realm = SafeValue(() => CompanyRealm.Of(r), null);
            var own = realm == null ? new List<CompanyData>() : SafeValue(() => CompanySystem.All.Where(c => !CompanySystem.IsCharter(c) && CompanySystem.HostOf(c) == realm).OrderByDescending(CompanySystem.Worth).ToList(), new List<CompanyData>());
            int sites = SafeValue(() => r.Cities.Where(c => c.Alive).Sum(c => FactorySystem.InCity(c).Count), 0);
            string term = SafeValue(() => CompanySystem.RealmForm(realm).guild, true) ? "商号" : "公司";
            var firms = page.Card(0f, top, half, height, term, "factory", own.Count + " 家 · 厂坊 " + sites + " 处");
            if (own.Count == 0) firms.Empty("factory", sites > 0 ? "已有厂坊，年底对账才结成" + term : "城里还只有手工作坊");
            var rows = firms.Scroll(0f, 0f, firms.W, firms.H, own.Count * 56f, "firms");
            float most = Mathf.Max(1f, own.Select(c => c.capital).DefaultIfEmpty(1f).Max());
            for (int i = 0; i < own.Count; i++)
            {
                var c = own[i]; var cell = rows.Cell(0f, i * 56f, rows.W, 51f);
                cell.Icon(c.state ? "governance" : "factory", 8f, 11f);
                cell.Text(c.name, 46f, 3f, cell.W - 150f, 22f);
                cell.Text(Arc.Count(c.capital), cell.W - 100f, 3f, 92f, 22f, ShellColors.Gold, 15f, TextAnchor.MiddleRight);
                cell.Bar(46f, 33f, cell.W - 46f - 110f, 8f, (c.capital / most, ShellColors.Gold));
                cell.Text(c.state ? "官办" : SafeValue(() => CompanySystem.Licensed(c), false) ? "皇商" : "私营", cell.W - 100f, 25f, 92f, 22f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, cell.W, 51f, null, c.name, "资本 " + Arc.Count(c.capital) + "\n年商税 " + Arc.Count(c.tax_paid));
            }
            var empire = SafeValue(() => r.GetEmpire(), null);
            if (empire != null && empire.CoreKingdom != r) empire = null;
            var gentry = SafeValue(() => empire != null ? GentrySystem.Of(empire).ToList()
                : r.Cities.Where(c => c.Alive).SelectMany(GentrySystem.SeatedIn).Distinct().OrderByDescending(GentrySystem.Pedigree).ToList(), new List<SpecificClan>());
            var card = page.Card(half + 8f, top, half, height, "世家", "gentry", gentry.Count + " 族");
            if (gentry.Count == 0) { card.Empty("gentry", "国内没有在册的门阀"); return; }
            var list = card.Scroll(0f, 0f, card.W, card.H, gentry.Count * 62f, "gentry");
            for (int i = 0; i < gentry.Count; i++)
            {
                var g = gentry[i]; var (o, l, m) = SafeValue(() => GentrySystem.Legs(g), (0f, 0f, 0f)); float sum = Mathf.Max(1f, o + l + m);
                var cell = list.Cell(0f, i * 62f, list.W, 57f);
                cell.Text(Safe(() => GentrySystem.JunWang(g)), 10f, 4f, cell.W - 150f, 24f);
                cell.Text(Safe(() => GentrySystem.GradeName(g)) + " · 门第 " + Mathf.RoundToInt(GentrySystem.Pedigree(g)), cell.W - 170f, 4f, 162f, 24f, ShellColors.Gold, 14f, TextAnchor.MiddleRight);
                cell.Bar(10f, 36f, cell.W - 20f, 9f, (o / sum, ShellColors.Hex(0x3D5590)), (l / sum, ShellColors.For), (m / sum, ShellColors.Hex(0x8A7434)));
                cell.Hit(0f, 0f, cell.W, 57f, null, Safe(() => GentrySystem.JunWang(g)), "官 " + o.ToString("0") + " · 田 " + l.ToString("0") + " · 商 " + m.ToString("0") + "\n家资 " + Arc.Count(SafeValue(() => GentrySystem.Wealth(g), 0f)));
            }
        }

        // ───────── 城池 ─────────
        void DrawCities(EmpireWorld w, Realm r, Pane page)
        {
            var cities = r.Cities.Where(c => c.Alive).OrderByDescending(c => c.Population).ToList();
            int garrison = cities.Sum(c => (int)w.Ledger.City(c.Id).Garrison), shaky = cities.Count(c => w.Ledger.City(c.Id).Stability < 50f);
            float top = page.Head(new (string, bool, Action)[] { ("各城", true, null) }, ("city", cities.Count + " 城", ShellColors.Text, "城池"), ("people", Arc.Count(cities.Sum(c => (double)c.Population)), ShellColors.Text, "城中人口"),
                ("shield", garrison.ToString("N0"), ShellColors.Text, "驻军"), ("houses", shaky + " 不稳", shaky > 0 ? ShellColors.Orange : ShellColors.Muted, "稳定低于 50 的城"));
            const float left = 480f, upper = 400f;
            var map = page.Card(0f, top, left, upper, "辖境", "peaks", "按城上色");
            var ids = new HashSet<int>(cities.Select(c => c.Id));
            if (shellCitiesMap == null || !ReferenceEquals(shellCitiesWorld, w)) { shellCitiesWorld = w; shellCitiesMap = new MapPicker(w.Map, (int)map.W - 4, (int)map.H - 4); shellCitiesAim = null; }
            PlaceMap(map, 0f, 0f, AimedMap(ref shellCitiesMap, ref shellCitiesWorld, ref shellCitiesAim, w, r, cities.SelectMany(c => c.Tiles), .4f,
                t => w.TileCity[t] >= 0 && ids.Contains(w.TileCity[t]) ? w.TileCity[t] : -1,
                id => { var c = w.Cities[id]; return new MapPicker.Look { Fill = Color.Lerp(Ink(r.Color), Color.white, (id * 37 % 5) * .08f), Label = c.Name, Clickable = true, Edge = c.IsCapital() ? MapPicker.Edge.Gold : MapPicker.Edge.Plain, CapitalTilePlusOne = c.IsCapital() ? c.Tile + 1 : 0 }; },
                id => FocusCoreTile(w.Cities[id].Tile)));
            float y = top + upper + 8f;
            var share = page.Card(0f, y, left, page.H - y, "驻军分布", "shield", garrison.ToString("N0") + " 人");
            var posts = cities.OrderByDescending(c => w.Ledger.City(c.Id).Garrison).Take(6).ToList();
            float step = Mathf.Min(34f, share.H / Math.Max(1, posts.Count)), top1 = posts.Count == 0 ? 1f : Mathf.Max(1f, w.Ledger.City(posts[0].Id).Garrison);
            for (int i = 0; i < posts.Count; i++)
                share.Meter(0f, i * step, share.W, "helmet", posts[i].Name, w.Ledger.City(posts[i].Id).Garrison / top1, ShellColors.Cyan, w.Ledger.City(posts[i].Id).Garrison.ToString("N0"), 120f, 60f);
            var card = page.Card(left + 8f, top, page.W - left - 8f, page.H - top, "城池", "city", "按人口");
            const float row = 54f;
            var list = card.Scroll(0f, 0f, card.W, card.H, cities.Count * row, "cities");
            double most = Math.Max(1d, cities.Select(c => (double)c.Population).DefaultIfEmpty(1d).Max());
            for (int i = 0; i < cities.Count; i++)
            {
                var c = cities[i]; var acc = w.Ledger.City(c.Id);
                var cell = list.Cell(0f, i * row, list.W, row - 5f, c.IsCapital());
                cell.Icon(c.IsCapital() ? "palace" : "city", 8f, 10f);
                cell.Text(c.Name, 46f, 3f, 170f, 22f, c.IsCapital() ? ShellColors.Gold : ShellColors.Text);
                cell.Text(Arc.Count(c.Population), cell.W - 128f, 3f, 120f, 22f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
                cell.Bar(46f, 33f, cell.W - 46f - 200f, 8f, ((float)(c.Population / most), ShellColors.Shade(ShellArt.Nation(w, r), 1.5f)));
                cell.Text("稳 " + acc.Stability.ToString("0"), cell.W - 190f, 25f, 60f, 20f, acc.Stability < 50f ? ShellColors.Orange : ShellColors.Muted, 13f, TextAnchor.MiddleRight);
                cell.Text("驻 " + Arc.Count(acc.Garrison), cell.W - 120f, 25f, 112f, 20f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, cell.W, row - 5f, () => FocusCoreTile(c.Tile), c.Name, "辖地 " + c.Tiles.Count + " 格 · 腐败 " + Pct(acc.Corruption));
            }
        }

        // ───────── 国史 ─────────
        // 上：一段一位君主(宽窄按在位年数，各朝一色)；左：历代；右：本国大事
        void DrawLineage(EmpireWorld w, Realm r, Pane page)
        {
            var reigns = new List<(int from, int person, int house)>();
            int house = 0;
            foreach (var e in w.Annals.Entries)
                if (e.A == r.Id && (e.Kind == AnnalKind.Accession || e.Kind == AnnalKind.NewDynasty))
                {
                    if (reigns.Count > 0 && reigns[reigns.Count - 1].from == e.Month && reigns[reigns.Count - 1].person == e.B) continue;
                    if (e.Kind == AnnalKind.NewDynasty) house++;
                    reigns.Add((e.Month, e.B, house));
                }
            // 开国之君的即位不在史书里时，从立国那天补一段
            if (reigns.Count == 0 || reigns[0].from > r.FoundedMonth) reigns.Insert(0, (r.FoundedMonth, reigns.Count == 0 && r.Ruler != null ? r.Ruler.Id : -1, 0));
            Person At(int i) => reigns[i].person >= 0 && reigns[i].person < w.People.Count ? w.People[reigns[i].person] : null;
            string NameAt(int i) => At(i) != null ? w.FullName(At(i)) : "开国之君";
            int End(int i) => i + 1 < reigns.Count ? reigns[i + 1].from : w.Month;
            bool court = AW3FeatureGate.IsEnabledForRealm(w, r, AW3FeatureGate.CourtFeature);
            var chips = new List<(string, bool, Action)> { ("国史", true, null) };
            if (court) { chips.Add(("朝堂官署录", false, () => OpenAW3CourtWindow(r, 0))); chips.Add(("后宫妃嫔", false, () => OpenAW3CourtWindow(r, 3))); }
            float top = page.Head(chips.ToArray(), ("crown", reigns.Count + " 君", ShellColors.Text, "历代君主"), ("gentry", house + " 次易姓", house > 0 ? ShellColors.Orange : ShellColors.Muted, "改朝换代"),
                ("calendar", r.GetAge() + " 年", ShellColors.Gold, "国祚"));
            const float upper = 170f;
            var strip = page.Card(0f, top, page.W, upper, "国祚", "calendar", YearText(w, r.FoundedMonth) + "—" + YearText(w, w.Month) + " 年");
            // 城数随年起落：从今天往回倒推
            int span = Math.Max(1, w.Month - r.FoundedMonth), cities = r.Cities.Count(c => c.Alive);
            var curve = new float[41]; curve[40] = cities;
            int at = w.Annals.Entries.Count - 1, held = cities;
            for (int i = 39; i >= 0; i--)
            {
                int when = r.FoundedMonth + span * i / 40;
                for (; at >= 0 && w.Annals.Entries[at].Month > when; at--)
                {
                    var e = w.Annals.Entries[at];
                    if (e.Kind == AnnalKind.CityFounded && e.B == r.Id) held--;
                    else if (e.Kind == AnnalKind.CityTransferred) { if (e.C == r.Id) held--; else if (e.B == r.Id) held++; }
                }
                curve[i] = Mathf.Max(0, held);
            }
            strip.Curve(0f, 0f, strip.W, strip.H - 34f, curve, ShellColors.Shade(ShellArt.Nation(w, r), 1.25f));
            strip.Text("最多 " + Mathf.RoundToInt(curve.Max()) + " 城", 6f, 0f, 160f, 20f, ShellColors.Muted, 13f);
            for (int i = 0; i < reigns.Count; i++)
            {
                float a = (reigns[i].from - r.FoundedMonth) / (float)span * strip.W, b = (End(i) - r.FoundedMonth) / (float)span * strip.W, wide = Mathf.Max(2f, b - a - 2f);
                strip.Fill(a, strip.H - 28f, wide, 26f, ShellColors.Shade(ShellColors.Hex(PartTones[reigns[i].house % PartTones.Length]), i % 2 == 0 ? 1f : .8f));
                if (wide > 34f) strip.Text(NameAt(i), a + 3f, strip.H - 28f, wide - 6f, 26f, ShellColors.Cream, 13f, TextAnchor.MiddleCenter);
                var p = At(i);
                strip.Hit(a, strip.H - 28f, wide, 26f, p?.Clan != null ? () => OpenCoreClan(p.Clan, p) : (Action)null, NameAt(i), "在位 " + (End(i) - reigns[i].from) / 12 + " 年");
            }
            float y = top + upper + 8f; const float left = 420f;
            var line = page.Card(0f, y, left, page.H - y, "世系", "crown", "新的在上");
            const float row = 62f;
            var rows = line.Scroll(0f, 0f, line.W, line.H, reigns.Count * row, "reigns");
            for (int n = 0; n < reigns.Count; n++)
            {
                int i = reigns.Count - 1 - n; var p = At(i);
                var cell = rows.Person(w, 0f, n * row, rows.W, row - 5f, p, NameAt(i), YearText(w, reigns[i].from) + "—" + (i + 1 == reigns.Count ? "今" : YearText(w, End(i))) + " 年", null, i + 1 == reigns.Count,
                    p?.Clan != null ? () => OpenCoreClan(p.Clan, p) : (Action)null);
                cell.Fill(2f, 2f, 4f, row - 9f, ShellColors.Hex(PartTones[reigns[i].house % PartTones.Length]));
                cell.Text((End(i) - reigns[i].from) / 12 + " 年", cell.W - 70f, 0f, 62f, row - 5f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            }
            var log = new List<(string, string, Color32, Action)>();
            for (int i = w.Annals.Entries.Count - 1; i >= 0 && log.Count < 120; i--)
            {
                var e = w.Annals.Entries[i];
                if (RealmsOf(e).Contains(r.Id)) log.Add((YearText(w, e.Month) + " 年", AnnalText(w, e), AnnalInk(e.Kind), null));
            }
            page.Card(left + 8f, y, page.W - left - 8f, page.H - y, "大事", "book", log.Count + " 件").Log(log, "尚无大事");
        }

        static Color32 AnnalInk(AnnalKind kind)
        {
            switch (AnnalGroup(kind)) { case 1: return ShellColors.Gold; case 2: return ShellColors.Green; case 4: return ShellColors.Orange; default: return ShellColors.Text; }
        }

        // ───────── 外交 ─────────
        void DrawForeign(EmpireWorld w, Realm r, Pane page)
        {
            var near = Neighbours(r);
            var opinions = near.ToDictionary(n => n, n => SafeValue(() => w.Diplomacy.GetOpinion(r, n)?.Total ?? 0, 0));
            var alliance = r.GetAlliance();
            var allies = alliance == null ? new List<Realm>() : SafeValue(() => alliance.Members.Where(m => m != r && m.Alive).ToList(), new List<Realm>());
            var enemies = new HashSet<Realm>(SafeValue(() => r.GetEnemies(), new List<Realm>()));
            float top = page.Head(new (string, bool, Action)[] { ("四邻", true, null), ("外交 ›", false, () => OpenCoreDiplomacy(r, null)), ("藩属树", false, () => OpenAW3VassalTree(r)) },
                ("swords", r.Wars.Count + " 场", r.Wars.Count > 0 ? ShellColors.Red : ShellColors.Muted, "战事"), ("hands", allies.Count + " 国", allies.Count > 0 ? ShellColors.Green : ShellColors.Muted, "盟友"),
                ("envoy", near.Count + " 国", ShellColors.Text, "邻国"));
            const float left = 546f, upper = 412f;
            var map = page.Card(0f, top, left, upper, "四邻", "globe", "点国看外交");
            Color32 self = MapSelf, foe = MapWar, friend = MapFriend;
            PlaceMap(map, 0f, 0f, RealmMap(ref shellForeignMap, ref shellForeignWorld, ref shellForeignAim, w, r, map.W, map.H - 24f, near,
                z => z == r ? self : enemies.Contains(z) ? foe : allies.Contains(z) ? friend : near.Contains(z) ? (Color32)Color.Lerp(Ink(z.Color), new Color(.24f, .2f, .17f), .35f) : Dim, .3f,
                z => { if (z != r && z.Alive) OpenCoreDiplomacy(r, z); }, r.Cities.SelectMany(c => c.Tiles).Concat(near.SelectMany(n => n.Cities.SelectMany(c => c.Tiles)))));
            ShellLegend(map, 0f, map.H - 20f, (self, "本国"), (foe, "交战"), (friend, "盟友"), (Dim, "远国"));
            float y = top + upper + 8f, low = page.H - y, half = (left - 8f) / 2f;
            var wars = page.Card(0f, y, half, low, "战事", "swords", r.Wars.Count + " 场");
            if (r.Wars.Count == 0) wars.Empty("swords", "四境无战事");
            var wl = wars.Scroll(0f, 0f, wars.W, wars.H, r.Wars.Count * 44f, "wars");
            for (int i = 0; i < r.Wars.Count; i++)
            {
                var v = r.Wars[i]; bool attacking = v.IsAttacker(r); var foeRealm = attacking ? v.MainDefender : v.MainAttacker;
                var cell = wl.Cell(0f, i * 44f, wl.W, 39f);
                cell.Flag(w, foeRealm, 7f, 6f, 37f);
                cell.Text(foeRealm?.Name ?? "—", 52f, 0f, cell.W - 150f, 39f);
                cell.Text((attacking ? "攻" : "守") + " · " + v.AgeYears() + " 年", cell.W - 94f, 0f, 86f, 39f, attacking ? ShellColors.Red : ShellColors.Cyan, 14f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, cell.W, 39f, () => OpenCoreWar(v), WarName(v));
            }
            var pact = page.Card(half + 8f, y, half, low, "盟约", "hands", alliance == null ? null : Safe(() => alliance.Name));
            if (allies.Count == 0) pact.Empty("hands", "没有盟友");
            var al = pact.Scroll(0f, 0f, pact.W, pact.H, allies.Count * 44f, "allies");
            for (int i = 0; i < allies.Count; i++)
            {
                var z = allies[i]; var cell = al.Cell(0f, i * 44f, al.W, 39f);
                cell.Flag(w, z, 7f, 6f, 37f);
                cell.Text(z.Name, 52f, 0f, cell.W - 130f, 39f);
                cell.Text(z.Cities.Count + " 城", cell.W - 74f, 0f, 66f, 39f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, cell.W, 39f, () => OpenCoreState(z), z.Name);
            }
            var card = page.Card(left + 8f, top, page.W - left - 8f, page.H - top, "邻国好感", "envoy", "交恶的在上");
            if (near.Count == 0) { card.Empty("envoy", "四境无邻"); return; }
            OpinionRows(card, w, near.OrderBy(n => opinions[n]).Select(n => (n, opinions[n])).ToList(), enemies, null, z => OpenCoreDiplomacy(r, z));
        }

        // 一国一行：旗、名、从中间往两边走的好感条
        void OpinionRows(Pane card, EmpireWorld w, List<(Realm r, int op)> realms, ICollection<Realm> enemies, Realm on, Action<Realm> open)
        {
            const float row = 50f;
            var list = card.Scroll(0f, 0f, card.W, card.H, realms.Count * row, "opinions");
            for (int i = 0; i < realms.Count; i++)
            {
                var (z, op) = realms[i]; var cell = list.Cell(0f, i * row, list.W, row - 5f, z == on);
                cell.Flag(w, z, 8f, 7f, 43f);
                cell.Text(z.Name, 60f, 0f, 110f, 45f, enemies.Contains(z) ? ShellColors.Red : ShellColors.Text, 15f);
                cell.Balance(176f, 18f, cell.W - 176f - 62f, 9f, op / 100f, ShellColors.For, ShellColors.Against);
                cell.Text(Signed(op), cell.W - 56f, 0f, 48f, 45f, op > 0 ? ShellColors.Green : op < 0 ? ShellColors.Orange : ShellColors.Muted, 15f, TextAnchor.MiddleRight);
                cell.Hit(0f, 0f, cell.W, 45f, () => open(z), z.Name, (enemies.Contains(z) ? "交战 · " : "") + z.Cities.Count + " 城 · " + RegimeOf(z));
            }
        }

        // ───────── 文明 ─────────
        void DrawCulture(EmpireWorld w, Realm r, Pane page)
        {
            string id = CultureId(r);
            var tech = SafeValue(() => TechnologySystem.GetState(id), null);
            var inst = SafeValue(() => InstitutionSystem.GetOrCreateCultureState(id), null);
            float top = page.Head(new (string, bool, Action)[] { (CultureOf(r), true, null), ("百家学派馆", false, () => OpenAW3SchoolsWindow(r, 0)), ("万国史馆", false, () => OpenNationWikiForRealm(r)) },
                ("sun", Safe(() => TechnologySystem.GetEraName(id)), ShellColors.Cyan, "时代"), ("bulb", (tech?.researched_techs.Count ?? 0) + " 项", ShellColors.Text, "已研科技"),
                ("edict", (inst?.enacted_node_ids?.Count ?? 0) + " 项", ShellColors.Text, "已行制度"));
            const float upper = 330f; float half = (page.W - 8f) / 2f;
            string Tech(string t) => Safe(() => TechnologySystem.GetTechName(t, id), t);
            string Node(string n) => Safe(() => InstitutionSystem.GetNodeName(InstitutionDefinitionRegistry.Get(n), id), n);
            var tc = page.Card(0f, top, half, upper, "科技", "bulb", tech == null ? null : "每年 " + tech.last_yearly_points.ToString("0") + " 点", true);
            bool busy = tech != null && !string.IsNullOrEmpty(tech.current_tech);
            tc.Text(busy ? "正在研究" : "眼下没有研究", 0f, 0f, 90f, 24f, ShellColors.Muted, 14f);
            if (busy)
            {
                tc.Text(Tech(tech.current_tech), 92f, 0f, tc.W - 150f, 24f, ShellColors.Gold, 17f);
                tc.Bar(0f, 30f, tc.W, 12f, (tech.progress, ShellColors.Cyan));
                if (tech.progress <= 1.001f) tc.Text(Pct(tech.progress), tc.W - 56f, 0f, 56f, 24f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            }
            var tl = new List<(string, string, Color32, Action)>();
            if (tech != null) foreach (var t in Enumerable.Reverse(tech.researched_techs)) tl.Add((tech.timestamps != null && tech.timestamps.TryGetValue(t, out double s) ? YearText(w, (int)s) + " 年" : "", Tech(t), ShellColors.Text, null));
            tc.Sub(0f, 54f, tc.W, tc.H - 54f).Log(tl, "尚无科技");
            var ic = page.Card(half + 8f, top, half, upper, "制度", "edict", null, true);
            bool drift = inst != null && !string.IsNullOrEmpty(inst.drift_node_id);
            ic.Text(drift ? "正在推行" : "眼下没有推行", 0f, 0f, drift ? 88f : ic.W, 24f, ShellColors.Muted, 14f);
            if (drift)
            {
                ic.Text(Node(inst.drift_node_id), 92f, 0f, ic.W - 150f, 24f, ShellColors.Gold, 17f);
                ic.Bar(0f, 30f, ic.W, 12f, (inst.drift_progress, ShellColors.Orange));
                if (inst.drift_progress <= 1.001f) ic.Text(Pct(inst.drift_progress), ic.W - 56f, 0f, 56f, 24f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            }
            var il = new List<(string, string, Color32, Action)>();
            if (inst?.enacted_node_ids != null) foreach (var n in Enumerable.Reverse(inst.enacted_node_ids)) il.Add((inst.enacted_timestamps != null && inst.enacted_timestamps.TryGetValue(n, out double s) ? YearText(w, (int)s) + " 年" : "", Node(n), ShellColors.Text, null));
            ic.Sub(0f, 54f, ic.W, ic.H - 54f).Log(il, "尚无制度");

            float y = top + upper + 8f, low = page.H - y, third = (page.W - 16f) / 3f;
            var snap = SafeValue(() => AW3SchoolAdapter.GetRealmSnapshot(w, r.Id), null);
            var schools = page.Card(0f, y, third, low, "学派", "open_book", string.IsNullOrEmpty(snap?.StateReligionName) ? "学派馆 ›" : "国教·" + snap.StateReligionName + " ›");
            page.Hit(0f, y, third, 40f, () => OpenAW3SchoolsWindow(r, 0));
            // 采纳的外邦学派占卡片最下面一行
            var adopted = SafeValue(() => AW3SchoolAdapter.GetActiveAdoptedSchool(w, r.Id), null);
            bool foreign = !string.IsNullOrEmpty(adopted?.SchoolId);
            if (foreign) schools.Line(0f, schools.H - 28f, schools.W, null, "采纳外邦学派",
                AW3SchoolCatalog.CivCircleShortName(adopted.SourceCivCircle) + "·" + AW3SchoolCatalog.SchoolName(adopted.SchoolId), ShellColors.Gold);
            var shares = snap?.SchoolShares.OrderByDescending(p => p.Value).Take(Mathf.Clamp((int)((schools.H - (foreign ? 32f : 0f)) / 36f), 1, 6)).ToList();
            if (shares == null || shares.Count == 0) schools.Empty("open_book", "学派未兴");
            else for (int i = 0; i < shares.Count; i++)
                    schools.Meter(0f, i * 36f, schools.W, null, AW3SchoolCatalog.SchoolName(shares[i].Key), shares[i].Value / Mathf.Max(.0001f, shares.Sum(p => p.Value)), ShellColors.Hex(PartTones[i]),
                        Mathf.RoundToInt(100f * shares[i].Value / Mathf.Max(.0001f, shares.Sum(p => p.Value))) + "%", 70f, 46f);
            var kin = w.LiveRealms.Where(z => z.Alive && CultureId(z) == id).OrderByDescending(z => z.Cities.Count).ToList();
            var kc = page.Card(third + 8f, y, third, low, "同族之国", "people", kin.Count + " 国");
            var kl = kc.Scroll(0f, 0f, kc.W, kc.H, kin.Count * 40f, "kin");
            for (int i = 0; i < kin.Count; i++)
            {
                var z = kin[i];
                kl.Flag(w, z, 0f, i * 40f + 4f, 38f);
                kl.Text(z.Name, 48f, i * 40f, kl.W - 120f, 36f, z == r ? ShellColors.Gold : ShellColors.Text, 15f);
                kl.Text(z.Cities.Count + " 城", kl.W - 66f, i * 40f, 62f, 36f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                if (z != r) kl.Hit(0f, i * 40f, kl.W, 36f, () => OpenCoreState(z));
            }
            var pace = page.Card(2f * (third + 8f), y, third, low, "研究快慢", "compass", "各族每年的点数");
            var paces = w.LiveRealms.Where(z => z.Alive).Select(z => CultureId(z)).Where(c => c != null).Distinct()
                .Select(c => (c, v: SafeValue(() => (float)TechnologySystem.GetState(c).last_yearly_points, 0f))).OrderByDescending(p => p.v).ToList();
            float most = Mathf.Max(1f, paces.Select(p => p.v).DefaultIfEmpty(1f).Max());
            var pl = pace.Scroll(0f, 0f, pace.W, pace.H, paces.Count * 32f, "pace");
            for (int i = 0; i < paces.Count; i++)
                pl.Meter(0f, i * 32f, pl.W, null, CultureName(paces[i].c), paces[i].v / most, paces[i].c == id ? ShellColors.Gold : ShellColors.Neutral, paces[i].v.ToString("0"), 70f, 50f);
        }
    }
}
