using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using Action = System.Action;

namespace Orbis.Flat
{
    // 战争、宗族、史书三个窗口，版式照模组的 WarInfoWindow、SpecificClanWindow、AnnalsPage
    public sealed partial class FlatWorldApp
    {
        // 战争窗口按军旗标记攻守，文字用同色系的亮色。世界地图仍以国色标明归属。
        static readonly Color32 AttackTone = BattleArtAtlas.StandardInk(0), DefendTone = BattleArtAtlas.StandardInk(1),
            AttackInk = ShellColors.Hex(0x8FB0E0), DefendInk = ShellColors.Hex(0xE0806C);

        // 两边对比的一行：左数、从图标往两边伸的条、右数。份额按大的一方算满格
        static void Versus(Pane card, float y, string icon, string label, double left, double right, string leftText, string rightText, Color32 leftTone, Color32 rightTone)
        {
            double most = Math.Max(1e-6, Math.Max(left, right));
            float middle = card.W / 2f, room = middle - 18f - 66f;
            float a = Mathf.Clamp01((float)(left / most)) * room, b = Mathf.Clamp01((float)(right / most)) * room;
            card.Text(leftText, 0f, y, 60f, 28f, ShellColors.Text, 15f);
            card.Text(rightText, card.W - 60f, y, 60f, 28f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            card.Fill(middle - 18f - room, y + 9f, room, 10f, ShellColors.Trough);
            card.Fill(middle + 18f, y + 9f, room, 10f, ShellColors.Trough);
            card.Fill(middle - 18f - a, y + 9f, a, 10f, leftTone);
            card.Fill(middle + 18f, y + 9f, b, 10f, rightTone);
            card.Icon(icon, middle - 14f, y);
            card.Hit(0f, y, card.W, 28f, null, label, leftText + " / " + rightText);
        }

        // ───────── 战争 ─────────
        MapPicker shellWarMap, shellWarsMap; EmpireWorld shellWarWorld, shellWarsWorld; object shellWarAim;

        ShellRail WarRail(ArchiveWindow x)
        {
            var w = CoreHere();
            var v = activeWar;
            if (w == null || v == null)
            {
                x.SetTitle("战争"); x.SetNation(w, null);
                var none = ShellRail.Of("swords", "天下战事", w == null ? "" : w.LiveWars.Count == 0 ? "四海无战" : w.LiveWars.Count + " 场正在打");
                if (w != null) none.Nav("list", "globe", "天下战事", w.LiveWars.Count.ToString());
                if (w != null && w.LiveRealms.Count > 0) none.Nav("military", "shield", "驻军港防");
                return none;
            }
            x.SetTitle(WarName(v)); x.SetNation(w, v.MainAttacker);
            var rail = new ShellRail
            {
                World = w, Centered = true, Flag = ShellArt.Flag(w, v.MainAttacker), Rival = ShellArt.Flag(w, v.MainDefender), Nation = ShellArt.Nation(w, v.MainAttacker),
                Name = WarName(v), Line = v.HasEnded() ? Outcome(v) : "第 " + (v.AgeYears() + 1) + " 年", Title = WarName(v),
                Facts = WarKindName(v) + "\n" + YearOf(w, v.StartedMonth) + " 年开战" + (v.HasEnded() ? "，" + YearOf(w, v.EndedMonth) + " 年罢兵" : "")
            };
            rail.Nav("overview", "swords", "战局");
            rail.Nav("sides", "helmet", "双方", (Side(v, true).Count + Side(v, false).Count).ToString());
            rail.Nav("reports", "book", "战报", WarReport(w, v).Count().ToString());
            rail.Nav("military", "shield", "驻军港防");
            rail.Nav("list", "globe", "天下战事", w.LiveWars.Count.ToString());
            return rail;
        }

        bool DrawWar(ArchiveWindow x, Pane page)
        {
            var w = CoreHere();
            if (w == null) return NoCore(page);
            if (x.Page == "military") return DrawWarMilitary(w, page, x);
            if (activeWar == null || x.Page == "list") DrawWars(w, page, x);
            else if (x.Page == "sides") DrawWarSides(w, activeWar, page);
            else if (x.Page == "reports") DrawWarReports(w, activeWar, page);
            else DrawWarField(w, activeWar, page, x);
            return true;
        }

        static double Men(IEnumerable<Realm> side) => side.Where(r => r.Alive).Sum(r => (double)MenOf(r));
        // 一国的兵：各城驻军加野战军团
        static int MenOf(Realm r) => SafeValue(() => r.Warriors(), 0) + SafeValue(() => Mathf.RoundToInt(CorpsSystem.Of(r).Sum(c => Mathf.Max(0f, c.strength))), 0);
        // 有的姓本身就带「氏」，不再叠一个
        static string HouseOf(Clan c) => c.Surname != null && c.Surname.EndsWith("氏") ? c.Surname : c.Surname + "氏";

        void DrawWarField(EmpireWorld w, War v, Pane page, ArchiveWindow x)
        {
            var att = Side(v, true).Where(r => r.Alive).ToList(); var def = Side(v, false).Where(r => r.Alive).ToList();
            double am = Men(att), dm = Men(def); int taken = CitiesTaken(w, v);
            var goal = SafeValue(() => WarGoalSystem.Get(v), WarGoal.None);
            string goalName = goal == WarGoal.None ? WarKindName(v) : Safe(() => WarGoalSystem.Name(goal));
            string standing = v.HasEnded() ? Outcome(v) : am >= dm * 1.4 ? "攻方占优" : dm >= am * 1.4 ? "守方占优" : "相持";
            float top = page.Head(null, ("calendar", v.HasEnded() ? YearOf(w, v.StartedMonth) + " – " + YearOf(w, v.EndedMonth) : "第 " + (v.AgeYears() + 1) + " 年", ShellColors.Text, YearOf(w, v.StartedMonth) + " 年开战"),
                ("token", goalName, ShellColors.Gold, "战争目标"), ("sun", standing, standing == "攻方占优" ? AttackInk : standing == "守方占优" ? DefendInk : ShellColors.Text, "战局"));
            const float armies = 232f, versus = 234f, left = 546f;
            var card = page.Card(0f, top, page.W, armies, "两军", "swords");
            double total = am + dm; float share = total > 0 ? (float)(am / total) : .5f;
            const int radius = 34; float ring = (2f * radius + 6f) * 2f, rx = (card.W - ring) / 2f;
            card.Pie(new List<(float, Color32, string)> { (share, AttackTone, null), (1f - share, DefendTone, null) }, rx, 0f, radius, 20, "swords");
            int percent = Mathf.RoundToInt(share * 100f);
            card.Text(percent + " : " + (100 - percent), rx - 20f, card.H - 32f, ring + 40f, 30f, ShellColors.Gold, 22f, TextAnchor.MiddleCenter);
            card.Hit(rx, 0f, ring, card.H, null, "兵力", Arc.Count(am) + " / " + Arc.Count(dm));
            DrawArmy(card, w, v, true, rx - 24f);
            DrawArmy(card, w, v, false, rx - 24f);

            float y = top + armies + 8f;
            var field = page.Card(0f, y, left, page.H - y, "战场", "peaks", taken > 0 ? "易手 " + taken + " 城" : null);
            var aSet = new HashSet<Realm>(att); var dSet = new HashSet<Realm>(def);
            if (shellWarMap == null || !ReferenceEquals(shellWarWorld, w)) { shellWarWorld = w; shellWarMap = new MapPicker(w.Map, (int)field.W - 4, (int)field.H - 28); shellWarAim = null; }
            PlaceMap(field, 0f, 0f, AimedMap(ref shellWarMap, ref shellWarWorld, ref shellWarAim, w, v, att.Concat(def).SelectMany(r => r.Cities.SelectMany(c => c.Tiles)), .3f,
                t => { int c = w.TileCity[t]; if (c < 0) return -1; var z = w.Cities[c].Realm; return z != null && z.Alive ? z.Id : -1; },
                id =>
                {
                    var z = w.Realms[id]; bool a = aSet.Contains(z), d = dSet.Contains(z), main = z == v.MainAttacker || z == v.MainDefender;
                    Color32 fill = !a && !d ? Dim : main ? a ? AttackTone : DefendTone : (Color32)Color.Lerp(a ? AttackTone : DefendTone, Dim, .3f);
                    return new MapPicker.Look { Fill = fill, Label = a || d ? z.Name : null, Clickable = true, CapitalTilePlusOne = (a || d) && z.Capital != null ? z.Capital.Tile + 1 : 0 };
                }, id => FocusCoreRealm(w.Realms[id]), citySubGeometry: true));
            ShellLegend(field, 0f, field.H - 20f, (AttackTone, "攻方"), (DefendTone, "守方"), (Dim, "旁观"));

            float rx2 = left + 8f, rw = page.W - rx2;
            var vs = page.Card(rx2, y, rw, versus, "对比", "military");
            int ac = att.Sum(r => r.Cities.Count), dc = def.Sum(r => r.Cities.Count);
            double ap = att.Sum(r => (double)SafeValue(() => r.PopulationCount(), 0)), dp = def.Sum(r => (double)SafeValue(() => r.PopulationCount(), 0));
            double ag = att.Sum(r => (double)Math.Max(0, w.Ledger.Realm(r.Id).Treasury)), dg = def.Sum(r => (double)Math.Max(0, w.Ledger.Realm(r.Id).Treasury));
            var sets = WarReport(w, v).Where(e => e.Kind == AnnalKind.CityTransferred).ToList();
            var aIds = new HashSet<int>(Side(v, true).Select(r => r.Id)); var dIds = new HashSet<int>(Side(v, false).Select(r => r.Id));
            int aLost = sets.Count(e => aIds.Contains(e.B) && dIds.Contains(e.C)), dLost = sets.Count(e => dIds.Contains(e.B) && aIds.Contains(e.C));
            Versus(vs, 0f, "helmet", "兵力", am, dm, Arc.Count(am), Arc.Count(dm), AttackTone, DefendTone);
            Versus(vs, 37f, "city", "城池", ac, dc, ac.ToString(), dc.ToString(), AttackTone, DefendTone);
            Versus(vs, 74f, "people", "人口", ap, dp, Arc.Count(ap), Arc.Count(dp), AttackTone, DefendTone);
            Versus(vs, 111f, "cash_coins", "国库", ag, dg, Arc.Count(ag), Arc.Count(dg), AttackTone, DefendTone);
            Versus(vs, 148f, "broken_chain", "失城", aLost, dLost, aLost.ToString(), dLost.ToString(), AttackTone, DefendTone);

            float gy = y + versus + 8f;
            var gc = page.Card(rx2, gy, rw, page.H - gy, "目标", "token", goalName);
            float at = gc.Paragraph(0f, 0f, gc.W, GoalNote(goal), ShellColors.Text, 15f) + 8f;
            var last = WarReport(w, v).Take(3).ToList();
            if (last.Count == 0) gc.Text("尚无战报", 0f, at, gc.W, 28f, ShellColors.Muted, 14f);
            foreach (var e in last)
            {
                if (at + 26f > gc.H) break;
                gc.Text(YearText(w, e.Month) + " 年", 0f, at, 64f, 26f, ShellColors.Muted, 13f);
                gc.Text(AnnalText(w, e), 66f, at, gc.W - 66f, 26f, AnnalInk(e.Kind), 14f);
                at += 28f;
            }
            gc.Hit(0f, 0f, gc.W, gc.H, () => x.Go("reports"));
        }

        // 一边：旗、君主头像、国名、攻守与君主；下面一排盟国小旗
        void DrawArmy(Pane card, EmpireWorld w, War v, bool attackers, float width)
        {
            var main = attackers ? v.MainAttacker : v.MainDefender;
            const float flag = 84f, face = 62f;
            float X(float at, float wide) => attackers ? at : card.W - at - wide;
            var side = attackers ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            if (main == null || !main.Alive) { card.Text((main?.Name ?? "") + " 已亡", X(0f, width), 40f, width, 30f, ShellColors.Muted, 18f, side); return; }
            var ruler = main.Ruler != null && main.Ruler.Alive ? main.Ruler : null;
            card.Flag(w, main, X(0f, flag), 20f, flag, () => OpenCoreState(main));
            card.Avatar(w, ruler, X(flag + 12f, face), 19f, face);
            if (ruler != null) card.Hit(X(flag + 12f, face), 19f, face, face, () => OpenCoreClan(ruler.Clan, ruler), w.FullName(ruler), Talents(ruler));
            float left = flag + face + 24f, wide = width - left;
            var all = Side(v, attackers);
            card.Text(main.Name, X(left, wide), 6f, wide, 26f, ShellColors.Text, 20f, side);
            card.Text((attackers ? "攻方" : "守方") + " · " + all.Count + " 国", X(left, wide), 32f, wide, 22f, attackers ? AttackInk : DefendInk, 14f, side);
            card.Text(ruler == null ? "君位空悬" : w.FullName(ruler) + " 武 " + ruler.Warfare, X(left, wide), 54f, wide, 22f, ShellColors.Gold, 14f, side);
            card.Text("兵 " + Arc.Count(Men(all)), X(left, wide), 76f, wide, 22f, ShellColors.Muted, 14f, side);
            var allies = all.Where(r => r != main).ToList();
            int room = Mathf.Max(1, (int)((width - 40f) / 48f));
            for (int i = 0; i < allies.Count && i < room; i++) { var z = allies[i]; card.Flag(w, z, X(i * 48f, 40f), 122f, 40f, z.Alive ? () => OpenCoreState(z) : (Action)null); }
            if (allies.Count > room) card.Text("+" + (allies.Count - room), X(room * 48f, 40f), 122f, 40f, 29f, ShellColors.Muted, 15f, side);
        }

        void DrawWarSides(EmpireWorld w, War v, Pane page)
        {
            float half = (page.W - 8f) / 2f;
            for (int s = 0; s < 2; s++)
            {
                bool attackers = s == 0; var side = Side(v, attackers).OrderByDescending(r => r == (attackers ? v.MainAttacker : v.MainDefender)).ToList();
                var card = page.Card(s * (half + 8f), 0f, half, page.H, attackers ? "攻方" : "守方", attackers ? "sword" : "shield", side.Count + " 国 · 兵 " + Arc.Count(Men(side)));
                double most = Math.Max(1d, side.Where(r => r.Alive).Select(r => (double)MenOf(r)).DefaultIfEmpty(1d).Max());
                var list = card.Scroll(0f, 0f, card.W, card.H, side.Count * 78f, "side" + s);
                for (int i = 0; i < side.Count; i++)
                {
                    var r = side[i]; bool main = r == (attackers ? v.MainAttacker : v.MainDefender), here = (attackers ? v.Attackers : v.Defenders).Contains(r);
                    var ruler = r.Alive && r.Ruler != null && r.Ruler.Alive ? r.Ruler : null;
                    var cell = list.Cell(0f, i * 78f, list.W, 73f, main);
                    cell.Flag(w, r, 9f, 13f, 64f);
                    cell.Avatar(w, ruler, 82f, 12f, 48f);
                    cell.Text(r.Name, 140f, 6f, 150f, 24f, r.Alive ? ShellColors.Text : ShellColors.Muted, 17f);
                    cell.Text(!r.Alive ? "已亡" : main ? attackers ? "主攻" : "主守" : here ? "助战" : "已退出", cell.W - 98f, 6f, 90f, 24f, main ? ShellColors.Gold : ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                    cell.Text(ruler == null ? "—" : w.FullName(ruler) + " · 武 " + ruler.Warfare, 140f, 28f, cell.W - 260f, 20f, ShellColors.Muted, 14f);
                    cell.Text(r.Alive ? r.Cities.Count + " 城" : "", cell.W - 98f, 28f, 90f, 20f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                    double men = r.Alive ? MenOf(r) : 0;
                    cell.Bar(140f, 55f, cell.W - 140f - 76f, 8f, ((float)(men / most), attackers ? AttackTone : DefendTone));
                    cell.Text(Arc.Count(men), cell.W - 72f, 48f, 64f, 20f, ShellColors.Text, 14f, TextAnchor.MiddleRight);
                    if (r.Alive) cell.Hit(0f, 0f, cell.W, 73f, () => OpenCoreState(r));
                }
            }
        }

        void DrawWarReports(EmpireWorld w, War v, Pane page)
        {
            var lines = WarReport(w, v).ToList();
            int moved = lines.Count(e => e.Kind == AnnalKind.CityTransferred), thrones = lines.Count(e => AnnalGroup(e.Kind) == 1);
            float top = page.Head(new (string, bool, Action)[] { ("新的在上", true, null) }, ("book", lines.Count + " 条", ShellColors.Text, "战报"), ("city", moved + " 城", moved > 0 ? ShellColors.Orange : ShellColors.Muted, "易手的城"),
                ("crown", thrones + " 次", ShellColors.Text, "君位变动"));
            page.Card(0f, top, page.W, page.H - top, "战报", "book").Log(lines.Take(200).Select(e => (YearText(w, e.Month) + "年" + MonthName(e.Month), AnnalText(w, e), AnnalInk(e.Kind), (Action)null)).ToList(), "尚无战报", 110f);
        }

        void DrawWars(EmpireWorld w, Pane page, ArchiveWindow x)
        {
            var live = w.LiveWars.OrderByDescending(v => Men(v.Attackers.Concat(v.Defenders))).ToList();
            var ended = w.Wars.Where(v => v != null && v.HasEnded()).OrderByDescending(v => v.EndedMonth).ToList();
            var involved = new HashSet<Realm>(live.SelectMany(v => v.Attackers.Concat(v.Defenders)));
            int yearStart = w.Month - w.Month % 12, moved = 0;
            for (int i = w.Annals.Entries.Count - 1; i >= 0 && w.Annals.Entries[i].Month >= yearStart; i--) if (w.Annals.Entries[i].Kind == AnnalKind.CityTransferred) moved++;
            float top = page.Head(new (string, bool, Action)[] { ("进行中 " + live.Count, !warListPast, () => { warListPast = false; x.Again(); }), ("往事 " + ended.Count, warListPast, () => { warListPast = true; x.Again(); }) },
                ("swords", live.Count + " 场", live.Count > 0 ? ShellColors.Red : ShellColors.Muted, "正在打的仗"), ("banners", involved.Count + " 国", ShellColors.Text, "卷入战事的国家"), ("city", moved + " 城", moved > 0 ? ShellColors.Orange : ShellColors.Muted, "今年易手的城"));
            const float left = 546f, upper = 412f;
            var map = page.Card(0f, top, left, upper, "战场", "peaks", involved.Count == 0 ? "天下太平" : null);
            PlaceMap(map, 0f, 0f, ShellPolitical(ref shellWarsMap, ref shellWarsWorld, w, map.W, map.H - 24f, r => involved.Contains(r) ? MapWar : new Color32(90, 120, 92, 255), FocusCoreRealm, live.Count * 97 + involved.Count * 13));
            ShellLegend(map, 0f, map.H - 20f, (MapWar, "交战中"), (new Color32(90, 120, 92, 255), "和平"));
            float y = top + upper + 8f;
            var ends = page.Card(0f, y, left, page.H - y, "胜负", "ding", ended.Count + " 场已了");
            var tally = new[] { ("攻方胜", ended.Count(v => v.Outcome == WarOutcome.Attackers), AttackTone, "sword"), ("守方胜", ended.Count(v => v.Outcome == WarOutcome.Defenders), DefendTone, "shield"), ("议和", ended.Count(v => v.Outcome == WarOutcome.Peace), ShellColors.For, "whiteflag"), ("其他", 0, ShellColors.Neutral, "list") };
            tally[3].Item2 = ended.Count - tally[0].Item2 - tally[1].Item2 - tally[2].Item2;
            if (ended.Count == 0) ends.Empty("ding", "还没有打完的仗");
            else for (int i = 0; i < 4; i++) ends.Meter(0f, i * Mathf.Min(40f, ends.H / 4f), ends.W, tally[i].Item4, tally[i].Item1, tally[i].Item2 / (float)ended.Count, tally[i].Item3, tally[i].Item2 + " 场", 70f, 70f);
            var shown = warListPast ? ended.Take(120).ToList() : live;
            var card = page.Card(left + 8f, top, page.W - left - 8f, page.H - top, warListPast ? "往事" : "战事榜", warListPast ? "tablet" : "swords", warListPast ? "新的在上" : "按兵力");
            if (shown.Count == 0) card.Empty("whiteflag", warListPast ? "还没有打完的仗" : "天下暂无战事");
            const float row = 64f;
            var list = card.Scroll(0f, 0f, card.W, card.H, shown.Count * row, warListPast ? "past" : "live");
            for (int i = 0; i < shown.Count; i++)
            {
                var v = shown[i]; var cell = list.Cell(0f, i * row, list.W, row - 5f, v == activeWar);
                cell.Flag(w, v.MainAttacker, 8f, 13f, 46f);
                cell.Flag(w, v.MainDefender, cell.W - 54f, 13f, 46f);
                float room = cell.W - 128f;
                cell.Text(WarName(v), 64f, 4f, room, 24f, ShellColors.Text, 16f, TextAnchor.MiddleCenter);
                string note = v.HasEnded() ? YearText(w, v.StartedMonth) + "—" + YearText(w, v.EndedMonth) + " 年 · " + Outcome(v) : Safe(() => WarGoalSystem.Name(WarGoalSystem.Get(v)), WarKindName(v)) + " · 第 " + (v.AgeYears() + 1) + " 年";
                cell.Text(note, 64f, 27f, room, 18f, ShellColors.Muted, 13f, TextAnchor.MiddleCenter);
                if (!v.HasEnded())
                {
                    double a = Men(v.Attackers), d = Men(v.Defenders), sum = Math.Max(1d, a + d);
                    cell.Bar(74f, 48f, room - 20f, 6f, ((float)(a / sum), AttackTone), ((float)(d / sum), DefendTone));
                }
                cell.Hit(0f, 0f, cell.W, row - 5f, () => { activeWar = v; x.Go("overview"); });
            }
        }

        // ───────── 宗族 ─────────
        string clanSearch = ""; int clanHousesPage, clanMemberFilter;

        ShellRail ClanRail(ArchiveWindow x)
        {
            var w = CoreHere(); var c = w == null ? null : ActiveClan(w);
            if (c == null) { x.SetTitle("宗族"); x.SetNation(w, null); return ShellRail.Of("gentry", "天下宗族", "尚无在世的宗族"); }
            var throne = w.LiveRealms.FirstOrDefault(r => r.Alive && r.RulingClan == c);
            var chief = SafeValue(() => c.GetChief(), null);
            bool one = x.Page == "kin" && activePerson != null;
            var person = one ? activePerson : chief;
            x.SetTitle(one ? w.FullName(person) : HouseOf(c)); x.SetNation(w, throne ?? person?.Realm);
            var rail = new ShellRail
            {
                World = w, Centered = true, Portrait = true, Person = person, Nation = ShellArt.Nation(w, throne ?? person?.Realm), Name = one ? w.FullName(person) : HouseOf(c),
                Line = one ? Role(w, person) : throne != null ? throne.Name + "王室" : "庶姓 · " + Generations(chief, c) + " 世", Title = HouseOf(c),
                Facts = "开族 " + YearText(w, c.FoundedMonth) + " 年" + (chief == null ? "" : "\n族长 " + w.FullName(chief))
            };
            rail.Nav("overview", "gentry", "宗族总览");
            rail.Nav("members", "people", "族人", w.Living.Count(z => z.Clan == c).ToString());
            rail.Nav("kin", "phoenix", "亲属");
            rail.Nav("houses", "houses", "天下宗族", w.Living.Where(z => z.Clan != null).Select(z => z.Clan).Distinct().Count().ToString());
            if (throne != null) rail.Foot.Add(("banners", throne.Name, () => OpenCoreState(throne), null));
            return rail;
        }

        bool DrawClan(ArchiveWindow x, Pane page)
        {
            var w = CoreHere();
            if (w == null) return NoCore(page);
            var c = ActiveClan(w);
            if (c == null || x.Page == "houses") DrawHouses(w, page, x);
            else if (x.Page == "members") DrawMembers(w, c, page, x);
            else if (x.Page == "kin") DrawKin(w, c, page, x);
            else DrawClanHome(w, c, page, x);
            return true;
        }

        static string PostOf(Person p) => p.IsRuler() ? p.Throne.Name + "君主" : p.IsCityLeader() ? p.City.Name + "城主" : null;

        void ShowPerson(ArchiveWindow x, Person p) { activePerson = p; activeClan = p.Clan ?? activeClan; x.Go("kin"); x.Again(); }

        void DrawClanHome(EmpireWorld w, Clan c, Pane page, ArchiveWindow x)
        {
            var living = w.Living.Where(p => p.Clan == c).ToList();
            int ever = w.People.Count(p => p.Clan == c), posts = living.Count(p => p.IsRuler() || p.IsCityLeader());
            var chief = SafeValue(() => c.GetChief(), null);
            var house = PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) ? SafeValue(() => SpecificClanManager.Get(c.Id), null) : null;
            float top = page.Head(new (string, bool, Action)[] { (HouseOf(c), true, null) }, ("tablet", YearText(w, c.FoundedMonth) + " 年", ShellColors.Muted, "开族"), ("people", living.Count + " 人", living.Count > 0 ? ShellColors.Green : ShellColors.Red, "在世，历代共 " + ever + " 人"),
                ("hu", posts.ToString(), ShellColors.Gold, "在位与守城的族人"));
            const float ladder = 200f;
            var card = page.Card(0f, top, page.W, ladder, "门第", "gentry", house == null ? null : Safe(() => GentrySystem.GradeName(house), null));
            float[] parts = house == null ? null : SafeValue(() => Enumerable.Range(0, GentrySystem.PartIds.Length).Select(i => GentrySystem.Part(house, i)).ToArray(), null);
            float pedigree = house == null ? 0f : GentrySystem.Pedigree(house);
            var throne = w.LiveRealms.FirstOrDefault(r => r.Alive && r.RulingClan == c);
            bool great = house != null && GentrySystem.IsGentry(house);
            const float gap = 26f, tall = 92f; float width = (card.W - 2f * gap) / 3f;
            void Step(int i, string icon, string name, string value, bool reached, bool current, float share)
            {
                float lx = i * (width + gap); var cell = card.Cell(lx, 0f, width, tall, current);
                cell.Icon(icon, 10f, (tall - 56f) / 2f, 56f, !reached);
                Color32 color = current ? ShellColors.Gold : reached ? ShellColors.Green : ShellColors.Muted;
                cell.Text(name, 78f, 8f, width - 88f, 24f, color, 18f);
                cell.Text(value, 78f, 34f, width - 88f, 22f, ShellColors.Text, 15f);
                cell.Bar(78f, 66f, width - 90f, 10f, (Mathf.Clamp01(share), color));
                if (i > 0) card.Text("›", lx - gap, 0f, gap, tall, reached ? ShellColors.Gold : ShellColors.Locked, 24f, TextAnchor.MiddleCenter);
            }
            Step(0, "people", "宗族", Generations(chief, c) + " 世 · " + living.Count + " 人", true, !great && throne == null, 1f);
            Step(1, "gentry", "世家", great ? Safe(() => GentrySystem.JunWang(house)) : "门第 " + Mathf.RoundToInt(pedigree), great || throne != null, great && throne == null, great || throne != null ? 1f : pedigree / 40f);
            Step(2, "crown", "王室", throne != null ? throne.Name : "无人在位", throne != null, throne != null, throne != null ? 1f : 0f);
            if (parts != null)
            {
                string[] icons = { "hu", "tablet", "farmland", "sun", "people", "calendar", "phoenix", "money_bag" }, names = { "官爵", "先世", "田产", "名望", "人丁", "年久", "婚姻", "家资" };
                int n = Math.Min(parts.Length, 8); float most = Mathf.Max(10f, parts.Max()), wide = (card.W - 12f * (n - 1)) / n;
                for (int i = 0; i < n; i++)
                {
                    float lx = i * (wide + 12f);
                    card.Icon(icons[i], lx, tall + 12f, 28f, parts[i] <= 0f);
                    card.Text(names[i] + " " + parts[i].ToString("0.#"), lx + 34f, tall + 10f, wide - 34f, 18f, parts[i] > 0f ? ShellColors.Text : ShellColors.Muted, 14f);
                    card.Bar(lx + 34f, tall + 30f, wide - 34f, 8f, (parts[i] / most, ShellColors.Gold));
                }
            }
            else card.Text("还没有评过门第", 0f, tall + 8f, card.W, 34f, ShellColors.Muted, 14f, TextAnchor.MiddleCenter);

            float y = top + ladder + 8f, low = page.H - y; const float lead = 300f;
            var (hero, at) = page.Hero(w, 0f, y, lead, low, ShellArt.Nation(w, throne ?? chief?.Realm), chief, chief == null ? "无族长" : w.FullName(chief), chief == null ? null : w.AgeOf(chief) + " 岁", chief == null ? null : PostOf(chief) ?? "族长",
                chief == null ? "族中已无在世之人" : "名望 " + chief.Renown + " · " + Strong(chief), chief == null ? (Action)null : () => ShowPerson(x, chief), "gentry");
            if (chief != null) Gifts(hero, 13f, at + 4f, lead - 26f, chief);
            float mx = lead + 8f, mw = 330f;
            var fame = page.Card(mx, y, mw, low, "显赫族人", "minister", "按名望");
            var ranked = living.OrderByDescending(p => p.Renown).Take(30).ToList();
            var list = fame.Scroll(0f, 0f, fame.W, fame.H, ranked.Count * 62f, "fame");
            for (int i = 0; i < ranked.Count; i++) { var p = ranked[i]; list.Person(w, 0f, i * 62f, list.W, 57f, p, w.FullName(p), PostOf(p) ?? (p == chief ? "族长" : null), w.AgeOf(p) + " 岁 · 名望 " + p.Renown, p == chief, () => ShowPerson(x, p), Talents(p)); }
            if (ranked.Count == 0) fame.Empty("minister", "族中已无在世之人");
            float rx = mx + mw + 8f, rw = page.W - rx;
            var ids = new HashSet<int>(w.People.Where(p => p.Clan == c).Select(p => p.Id));
            var log = new List<(string, string, Color32, Action)>();
            for (int i = w.Annals.Entries.Count - 1; i >= 0 && log.Count < 60; i--)
            {
                var e = w.Annals.Entries[i];
                if ((e.Kind == AnnalKind.Accession || e.Kind == AnnalKind.NewDynasty || e.Kind == AnnalKind.RulerDied) && ids.Contains(e.B)) log.Add((YearText(w, e.Month) + " 年", AnnalText(w, e), AnnalInk(e.Kind), null));
            }
            page.Card(rx, y, rw, low, "族中往事", "book", "君位").Log(log, "族中无人登位", 70f);
        }

        // 四项才具
        static void Gifts(Pane card, float x, float y, float width, Person p)
        {
            var rows = new (string icon, string name, int value, Color32 tone)[] { ("governance", "治", p.Stewardship, Steward), ("sword", "武", p.Warfare, ShellColors.Against), ("book", "智", p.Intelligence, Wit), ("envoy", "交", p.Diplomacy, Grace) };
            for (int i = 0; i < 4; i++) card.Meter(x, y + i * 30f, width, rows[i].icon, rows[i].name, rows[i].value / 20f, rows[i].tone, rows[i].value.ToString(), 22f, 30f);
        }

        void DrawMembers(EmpireWorld w, Clan c, Pane page, ArchiveWindow x)
        {
            var all = w.Living.Where(p => p.Clan == c).OrderByDescending(p => p.Renown).ThenBy(p => p.BirthMonth).ToList();
            void Pick(int f) { clanMemberFilter = f; x.Again(); }
            float top = page.Head(new (string, bool, Action)[] { ("全部", clanMemberFilter == 0, () => Pick(0)), ("有职", clanMemberFilter == 1, () => Pick(1)), ("男", clanMemberFilter == 2, () => Pick(2)), ("女", clanMemberFilter == 3, () => Pick(3)) },
                ("people", all.Count + " 人", ShellColors.Green, "在世"), ("hu", all.Count(p => PostOf(p) != null).ToString(), ShellColors.Gold, "有职"));
            page.Search(290f, 0f, 200f, clanSearch, "按名字找人", text => { clanSearch = text; x.Again(); });
            var shown = all.Where(p => clanMemberFilter == 1 ? PostOf(p) != null : clanMemberFilter == 2 ? p.Sex == Sex.Male : clanMemberFilter != 3 || p.Sex != Sex.Male)
                .Where(p => clanSearch.Length == 0 || w.FullName(p).Contains(clanSearch)).Take(240).ToList();
            var card = page.Card(0f, top, page.W, page.H - top);
            if (shown.Count == 0) { card.Empty("people", "没有符合的族人"); return; }
            PeopleGrid(card, w, shown.Select(p => (p, PostOf(p), w.AgeOf(p) + " 岁 · 名望 " + p.Renown)).ToList(), x, "members");
        }

        void PeopleGrid(Pane card, EmpireWorld w, List<(Person p, string post, string note)> people, ArchiveWindow x, string keep)
        {
            const int columns = 4; const float tall = 76f;
            var list = card.Scroll(0f, 0f, card.W, card.H, Mathf.Ceil(people.Count / (float)columns) * (tall + 6f), keep);
            float wide = (list.W - 6f * (columns - 1)) / columns;
            for (int i = 0; i < people.Count; i++)
            {
                var (p, post, note) = people[i];
                list.Person(w, i % columns * (wide + 6f), i / columns * (tall + 6f), wide, tall, p, w.FullName(p), post, note, p == activePerson, () => ShowPerson(x, p), Role(w, p) + "\n" + Talents(p));
            }
        }

        void DrawKin(EmpireWorld w, Clan c, Pane page, ArchiveWindow x)
        {
            var p = activePerson;
            if (p == null || (p.Clan != c && p.Clan != null)) p = activePerson = SafeValue(() => c.GetChief(), null);
            if (p == null) { page.Card(0f, 0f, page.W, page.H).Empty("phoenix", "无可显示的人物"); return; }
            const float lead = 300f;
            var (hero, at) = page.Hero(w, 0f, 0f, lead, page.H, ShellArt.Nation(w, p.Realm), p, w.FullName(p), p.Alive ? w.AgeOf(p) + " 岁" : "已故", PostOf(p) ?? Role(w, p),
                YearText(w, p.BirthMonth) + " 年生" + (p.Alive ? "" : " · " + YearText(w, p.DeathMonth) + " 年卒"));
            Gifts(hero, 13f, at + 4f, lead - 26f, p);
            float fy = at + 132f;
            hero.Line(13f, fy, lead - 26f, "sun", "名望", p.Renown.ToString(), ShellColors.Gold);
            hero.Line(13f, fy + 32f, lead - 26f, "bamboo", "子女", p.Children.Count + " 人");
            hero.Line(13f, fy + 64f, lead - 26f, "gentry", "宗族", p.Clan == null ? "—" : HouseOf(p.Clan));
            hero.Line(13f, fy + 96f, lead - 26f, "banners", "国家", p.Realm?.Name ?? "—", null, null, p.Realm != null && p.Realm.Alive ? () => OpenCoreState(p.Realm) : (Action)null);

            string Birth(Person s, string elder, string younger) => s.BirthMonth < p.BirthMonth ? elder : younger;
            var parent = p.Father ?? p.Mother;
            var sections = new List<(string title, string icon, List<(Person p, string rel)> people)>();
            void Section(string title, string icon, IEnumerable<(Person p, string rel)> people) { var l = people.Where(t => t.p != null).GroupBy(t => t.p).Select(g => g.First()).ToList(); if (l.Count > 0) sections.Add((title, icon, l)); }
            Section("祖辈", "staff", new[] { (p.Father?.Father, "祖父"), (p.Father?.Mother, "祖母"), (p.Mother?.Father, "外祖父"), (p.Mother?.Mother, "外祖母") });
            Section("父母", "staff", new[] { (p.Father, "父"), (p.Mother, "母") });
            Section("同辈", "people", parent == null ? Enumerable.Empty<(Person, string)>() : parent.Children.Where(s => s != p).OrderBy(s => s.BirthMonth).Select(s => (s, s.Sex == Sex.Male ? Birth(s, "兄", "弟") : Birth(s, "姊", "妹"))));
            Section("配偶", "phoenix", new[] { (p.Spouse, p.Sex == Sex.Male ? "妻" : "夫") });
            Section("子女", "bamboo", p.Children.OrderBy(s => s.BirthMonth).Select(s => (s, s.Sex == Sex.Male ? "子" : "女")));
            Section("孙辈", "bamboo", p.Children.SelectMany(s => s.Children).OrderBy(s => s.BirthMonth).Take(40).Select(s => (s, s.Sex == Sex.Male ? "孙" : "孙女")));
            var card = page.Card(lead + 8f, 0f, page.W - lead - 8f, page.H, "亲属", "phoenix", sections.Sum(s => s.people.Count) + " 人");
            if (sections.Count == 0) { card.Empty("phoenix", "没有在册的亲属"); return; }
            const int columns = 3; const float tall = 76f, head = 36f;
            float Tall(int n) => head + Mathf.Ceil(n / (float)columns) * (tall + 6f) + 8f;
            var body = card.Scroll(0f, 0f, card.W, card.H, sections.Sum(s => Tall(s.people.Count)), "kin" + p.Id);
            float wide = (body.W - 6f * (columns - 1)) / columns, y = 0f;
            foreach (var (title, icon, people) in sections)
            {
                body.IconText(icon, title, 0f, y, ShellColors.Gold);
                body.Text(people.Count.ToString(), body.W - 60f, y, 60f, 28f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                body.Fill(0f, y + 30f, body.W, 2f, ShellColors.Rule);
                for (int i = 0; i < people.Count; i++)
                {
                    var (q, rel) = people[i];
                    body.Person(w, i % columns * (wide + 6f), y + head + i / columns * (tall + 6f), wide, tall, q, w.FullName(q), rel + (PostOf(q) == null ? "" : " · " + PostOf(q)), q.Alive ? w.AgeOf(q) + " 岁" : "已故", false, () => ShowPerson(x, q), Talents(q));
                }
                y += Tall(people.Count);
            }
        }

        void DrawHouses(EmpireWorld w, Pane page, ArchiveWindow x)
        {
            var living = new Dictionary<Clan, int>();
            foreach (var p in w.Living) if (p.Clan != null) { living.TryGetValue(p.Clan, out int n); living[p.Clan] = n + 1; }
            var ruling = new Dictionary<Clan, Realm>();
            foreach (var r in w.LiveRealms) if (r.Alive && r.RulingClan != null) ruling[r.RulingClan] = r;
            var clans = living.Keys.OrderBy(c => ruling.ContainsKey(c) ? 0 : 1).ThenByDescending(c => living[c]).ThenBy(c => c.Id).Where(c => clanSearch.Length == 0 || c.Surname.Contains(clanSearch)).ToList();
            float top = page.Head(new (string, bool, Action)[] { ("天下宗族", true, null) }, ("houses", living.Count + " 族", ShellColors.Text, "在世的宗族"), ("people", w.Living.Count.ToString("N0"), ShellColors.Text, "在册人物"), ("crown", ruling.Count + " 家", ShellColors.Gold, "在位王室"));
            page.Search(120f, 0f, 180f, clanSearch, "按姓氏找", text => { clanSearch = text; clanHousesPage = 0; x.Again(); });
            const float left = 620f; const int columns = 2; const float tall = 76f;
            var card = page.Card(0f, top, left, page.H - top, "门第", "gentry");
            int size = Mathf.Max(1, Mathf.FloorToInt((card.H + 6f) / (tall + 6f))) * columns, pages = Mathf.Max(1, Mathf.CeilToInt(clans.Count / (float)size));
            clanHousesPage = Mathf.Clamp(clanHousesPage, 0, pages - 1);
            page.Pager(left - 11f, top + 7f, clanHousesPage, pages, p => { clanHousesPage = p; x.Refresh(); });
            if (clans.Count == 0) card.Empty("gentry", "没有符合的宗族");
            float wide = (card.W - 6f) / 2f;
            for (int i = 0; i < size && clanHousesPage * size + i < clans.Count; i++)
            {
                var c = clans[clanHousesPage * size + i]; ruling.TryGetValue(c, out var throne);
                var chief = SafeValue(() => c.GetChief(), null);
                var sc = throne == null && PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w) ? SafeValue(() => SpecificClanManager.Get(c.Id), null) : null;
                string rank = throne != null ? throne.Name + "王室" : sc != null && GentrySystem.IsGentry(sc) ? Safe(() => GentrySystem.JunWang(sc)) : "庶姓";
                var cell = card.Person(w, i % columns * (wide + 6f), i / columns * (tall + 6f), wide, tall, chief, HouseOf(c), rank, living[c] + " 人 · " + Generations(chief, c) + " 世", c == activeClan,
                    () => { activeClan = c; activePerson = null; x.Go("overview"); }, chief == null ? null : "族长 " + w.FullName(chief));
                if (throne != null) cell.Flag(w, throne, wide - 50f, 22f, 42f);
            }
            var fame = page.Card(left + 8f, top, page.W - left - 8f, page.H - top, "名望榜", "sun", "天下前三十");
            var people = w.Living.OrderByDescending(p => p.Renown).Take(30).ToList();
            var list = fame.Scroll(0f, 0f, fame.W, fame.H, people.Count * 62f, "renown");
            for (int i = 0; i < people.Count; i++)
            {
                var p = people[i];
                var cell = list.Person(w, 0f, i * 62f, list.W, 57f, p, w.FullName(p), PostOf(p), Role(w, p), false, p.Clan == null ? (Action)null : () => ShowPerson(x, p));
                cell.Text(p.Renown.ToString(), cell.W - 80f, 0f, 70f, 57f, i < 3 ? ShellColors.Gold : ShellColors.Text, 16f, TextAnchor.MiddleRight);
            }
        }

        // ───────── 史书 ─────────
        ShellRail AnnalsRail(ArchiveWindow x)
        {
            var w = CoreHere();
            x.SetNation(w, null);
            if (w == null) return ShellRail.Of("book", "天下史书", "尚未就绪");
            var rail = ShellRail.Of("book", "天下史书", "第 " + w.Year + " 年 · " + w.Annals.Entries.Count.ToString("N0") + " 条");
            var counts = new int[5];
            foreach (var e in w.Annals.Entries) counts[AnnalGroup(e.Kind)]++;
            counts[0] = w.Annals.Entries.Count;
            string[] icons = { "book", "crown", "ding", "city", "swords" }, names = { "编年", "君位", "兴亡", "城池", "战事" };
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                rail.Nav("k" + i, icons[i], names[i], Arc.Count(counts[i]), false, () => { annalsKind = k; if (x.Page != "annals") x.Go("annals"); x.Again(); }, x.Page == "annals" && annalsKind == k);
            }
            rail.Nav("news", "sun", "天下大事", w.News.Items.Count.ToString());
            return rail;
        }

        bool DrawAnnals(ArchiveWindow x, Pane page)
        {
            var w = CoreHere();
            if (w == null) return NoCore(page);
            var realm = StateRealm(w); bool only = annalsRealmOnly && realm != null;
            var chips = new List<(string, bool, Action)> { ("天下", !only, () => { annalsRealmOnly = false; x.Again(); }) };
            if (realm != null) chips.Add((realm.Name, only, () => { annalsRealmOnly = true; x.Again(); }));
            if (x.Page == "news") { DrawNews(w, page, only ? realm : null, chips.ToArray()); return true; }
            var all = new List<AnnalEntry>(); var entries = w.Annals.Entries;
            for (int i = entries.Count - 1; i >= 0 && all.Count < 600; i--)
            {
                var e = entries[i];
                if (annalsKind != 0 && AnnalGroup(e.Kind) != annalsKind || only && !RealmsOf(e).Contains(realm.Id)) continue;
                all.Add(e);
            }
            int year = YearOf(w, w.Month); var now = all.Where(e => YearOf(w, e.Month) == year).ToList();
            float top = page.Head(chips.ToArray(), ("calendar", now.Count + " 件", ShellColors.Text, "今年"), ("crown", now.Count(e => e.Kind == AnnalKind.NewDynasty) + " 次", ShellColors.Orange, "今年改朝"),
                ("ding", now.Count(e => e.Kind == AnnalKind.RealmEnded) + " 国", ShellColors.Red, "今年亡国"));
            // 上面一条：史上每段时间的战事与兴亡有多密
            const float upper = 150f, columns = 60f;
            var strip = page.Card(0f, top, page.W, upper, "大事疏密", "compass", "自开辟以来");
            int first = entries.Count == 0 ? 0 : entries[0].Month, span = Math.Max(1, w.Month - first);
            var dense = new int[(int)columns, 5]; var sum = new int[(int)columns];
            foreach (var e in entries)
            {
                if (only && !RealmsOf(e).Contains(realm.Id)) continue;
                int at = Mathf.Clamp((int)((e.Month - first) / (float)span * columns), 0, (int)columns - 1), g = AnnalGroup(e.Kind);
                if (annalsKind != 0 && g != annalsKind) continue;
                dense[at, g]++; sum[at]++;
            }
            float step = strip.W / columns, tall = strip.H - 20f; int most = Math.Max(1, sum.Max());
            Color32[] tones = { ShellColors.Neutral, ShellColors.Hex(0xB08A3E), ShellColors.For, ShellColors.Hex(0x3D5590), ShellColors.Against };
            for (int i = 0; i < columns; i++)
            {
                float y = tall;
                for (int g = 1; g < 5; g++) { float h = dense[i, g] / (float)most * tall; if (h < .5f) continue; y -= h; strip.Fill(Mathf.Round(i * step), y, Mathf.Round(step) - 3f, h, tones[g]); }
                strip.Hit(i * step, 0f, step, tall, null, YearText(w, first + (int)(span * i / columns)) + " 年起", "君位 " + dense[i, 1] + " · 兴亡 " + dense[i, 2] + " · 城池 " + dense[i, 3] + " · 战事 " + dense[i, 4]);
            }
            strip.Fill(0f, tall, strip.W, 2f, ShellColors.Rule);
            strip.Text(YearText(w, first) + " 年", 0f, tall + 3f, 120f, 18f, ShellColors.Muted, 13f);
            strip.Text(YearText(w, w.Month) + " 年", strip.W - 120f, tall + 3f, 120f, 18f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
            ShellLegend(strip, strip.W / 2f - 130f, tall + 2f, (tones[1], "君位"), (tones[2], "兴亡"), (tones[3], "城池"), (tones[4], "战事"));

            float ly = top + upper + 8f;
            var card = page.Card(0f, ly, page.W, page.H - ly, annalsKind == 0 ? "编年" : AnnalGroupNames[annalsKind], "book", "新的在上");
            if (all.Count == 0) { card.Empty("book", "没有符合的记载"); return true; }
            // 一年一节，每节两列
            const float row = 28f; const float yearWide = 92f;
            var years = all.Take(400).GroupBy(e => YearOf(w, e.Month)).ToList();
            float total = years.Sum(g => Mathf.Ceil(g.Count() / 2f) * row + 10f), yy = 0f;
            var list = card.Scroll(0f, 0f, card.W, card.H, total, "annals");
            float half = (list.W - yearWide - 8f) / 2f;
            foreach (var g in years)
            {
                int n = 0;
                list.Text((g.Key >= 1 ? g.Key.ToString() : "前" + (1 - g.Key)) + " 年", 4f, yy, yearWide - 8f, row, ShellColors.Gold, 16f);
                foreach (var e in g)
                {
                    float lx = yearWide + n % 2 * (half + 8f), yr = yy + n / 2 * row;
                    int id = RealmsOf(e).FirstOrDefault(i => i >= 0 && i < w.Realms.Count && w.Realms[i].Alive);
                    var r = id >= 0 && id < w.Realms.Count && w.Realms[id].Alive ? w.Realms[id] : null;
                    list.Fill(lx, yr + 5f, 3f, row - 10f, tones[AnnalGroup(e.Kind)]);
                    list.Text(MonthName(e.Month), lx + 8f, yr, 44f, row, ShellColors.Muted, 13f);
                    list.Text(AnnalText(w, e), lx + 52f, yr, half - 54f, row, ShellColors.Text, 14f);
                    list.Hit(lx, yr, half, row, r == null ? (Action)null : () => FocusCoreRealm(r));
                    n++;
                }
                yy += Mathf.Ceil(n / 2f) * row + 10f;
                list.Fill(0f, yy - 6f, list.W, 2f, ShellColors.Alpha(ShellColors.Rule, .6f));
            }
            return true;
        }

        void DrawNews(EmpireWorld w, Pane page, Realm only, (string, bool, Action)[] chips)
        {
            var shown = new List<(string, string, Color32, Action)>(); var items = w.News.Items; int big = 0;
            for (int i = items.Count - 1; i >= 0 && shown.Count < 200; i--)
            {
                var n = items[i];
                if (only != null && n.RealmId != only.Id) continue;
                var target = n.RealmId >= 0 ? w.RealmByKey(n.RealmId) : null;
                if (n.OnScreen) big++;
                shown.Add((YearText(w, n.Month) + "年" + MonthName(n.Month), n.Text, n.OnScreen ? ShellColors.Gold : ShellColors.Text, target != null ? () => FocusCoreRealm(target) : (Action)null));
            }
            float top = page.Head(chips, ("sun", shown.Count + " 条", ShellColors.Text, "近事"), ("seal", big + " 条", ShellColors.Gold, "上过屏的大事"));
            page.Card(0f, top, page.W, page.H - top, "天下大事", "sun", "新的在上").Log(shown, "尚无大事", 120f);
        }
    }
}
