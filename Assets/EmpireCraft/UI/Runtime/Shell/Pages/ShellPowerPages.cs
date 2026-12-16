using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using Action = System.Action;

namespace Orbis.Flat
{
    // 外交、立君、存档三个窗口，外交照模组 DiplomacyWindow：总览(图、各国、两国卡)、两国、操作
    public sealed partial class FlatWorldApp
    {
        const float DiploLeft = 546f;

        // 办完一件事的回话：页首右边一条
        static void Notice(Pane page, float x, string text, bool bad)
        {
            if (string.IsNullOrEmpty(text)) return;
            float wide = Mathf.Min(page.W - x, Pane.TextWidth(text, 14f) + 24f);
            var cell = page.Sub(x, 0f, wide, 30f).Style(ShellStyle.CellOn);
            cell.Text(text, 12f, 0f, wide - 20f, 30f, bad ? ShellColors.Red : ShellColors.Green, 14f);
        }

        // ───────── 外交 ─────────
        int diploFilter, diploListPage; string diploSearch = "";

        ShellRail DiploRail(ArchiveWindow x)
        {
            var w = CoreHere(); var a = diploFocus;
            if (w == null || a == null || !a.Alive) { x.SetNation(w, null); return ShellRail.Of("banners", "外交", "先点一国"); }
            x.SetTitle(a.Name + "外交"); x.SetNation(w, a);
            var rail = new ShellRail
            {
                World = w, Centered = true, Flag = ShellArt.Flag(w, a), Nation = ShellArt.Nation(w, a), Name = a.Name, Line = RegimeOf(a) + (a.HasAlliance() ? " · 在盟" : ""),
                Title = a.Name, Facts = CultureOf(a) + " · " + a.Cities.Count + " 城", Open = () => OpenCoreState(a)
            };
            rail.Nav("overview", "compass", "总览", SafeValue(() => w.LiveRealms.Count(r => r.Alive) - 1, 0).ToString());
            rail.Nav("pair", "banners", "两国");
            rail.Nav("actions", "envoy", "操作");
            rail.Foot.Add(("governance", "国务", () => OpenCoreState(a), null));
            if (diploOther != null && diploOther.Alive) rail.Foot.Add(("road_connect", "换" + diploOther.Name + "来看", () => { var was = diploFocus; diploFocus = diploOther; diploOther = was; diploMapAim = null; diploToast = null; x.Again(); }, "两国对调"));
            return rail;
        }

        bool DrawDiplo(ArchiveWindow x, Pane page)
        {
            var w = CoreHere();
            if (w == null || diploFocus == null || !diploFocus.Alive) { page.Card(0f, 0f, page.W, page.H, "外交", "banners").Empty("banners", "这一国已亡"); return true; }
            if (diploOther != null && !diploOther.Alive) diploOther = null;
            // 没挑过对方的，先拿最要紧的一国：交战的、再是最交恶的邻国
            if (diploOther == null)
            {
                var a = diploFocus;
                var pool = SafeValue(() => a.GetEnemies(), new List<Realm>()).Concat(Neighbours(a).OrderBy(n => Opinion(w, a, n))).Concat(w.LiveRealms).Where(r => r.Alive && r != a);
                diploOther = pool.FirstOrDefault();
            }
            if (x.Page == "actions" && diploOther != null) DrawActions(w, x, page);
            else if (x.Page == "pair" && diploOther != null) DrawBilateral(w, x, page);
            else DrawDiploOverview(w, x, page);
            return true;
        }

        static int Opinion(EmpireWorld w, Realm a, Realm b) => SafeValue(() => w.Diplomacy.GetOpinion(a, b)?.Total ?? 0, 0);
        static Color32 OpinionInk(int op) => op >= 50 ? ShellColors.Green : op >= 0 ? ShellColors.Text : op > -50 ? ShellColors.Orange : ShellColors.Red;
        static string Mood(int op) => op >= 25 ? "友好" : op > -25 ? "冷淡" : "敌视";

        // 两国之间的名分
        static List<(string text, Color32 color)> Ties(EmpireWorld w, Realm a, Realm b)
        {
            var ties = new List<(string, Color32)>();
            if (SafeValue(() => a.IsAtWarWith(b), false)) ties.Add(("交战", ShellColors.Red));
            if (a.HasAlliance() && a.Alliance == b.Alliance) ties.Add(("同盟", ShellColors.Green));
            var ea = SafeValue(() => a.GetEmpire(), null); var eb = SafeValue(() => b.GetEmpire(), null);
            if (ea != null && ea == eb) ties.Add((ea.CoreKingdom == a ? "属国" : ea.CoreKingdom == b ? "宗主" : "同奉一主", ShellColors.Gold));
            double ended = SafeValue(() => w.Diplomacy.GetRelation(a, b)?.Record?.LastWarEnded ?? -1d, -1d);
            float since = ended > 0 ? SafeValue(() => GameClock.YearsSince(ended), -1f) : -1f;
            if (since >= 0 && since < WorldRules.m.minimum_years_between_wars) ties.Add(("停战第 " + Mathf.FloorToInt(since + 1) + " 年", ShellColors.Cyan));
            return ties;
        }

        void DrawDiploOverview(EmpireWorld w, ArchiveWindow x, Pane page)
        {
            var a = diploFocus; var near = Neighbours(a);
            var all = w.LiveRealms.Where(r => r.Alive && r != a).Select(r => (r, op: Opinion(w, a, r), ties: Ties(w, a, r))).ToList();
            int wars = all.Count(t => a.IsAtWarWith(t.r)), allies = all.Count(t => t.ties.Any(z => z.text == "同盟"));
            void Sift(int f) { diploFilter = f; diploListPage = 0; x.Refresh(); }
            float top = page.Head(new (string, bool, Action)[] { ("全部", diploFilter == 0, () => Sift(0)), ("邻国", diploFilter == 1, () => Sift(1)), ("有约", diploFilter == 2, () => Sift(2)), ("交战", diploFilter == 3, () => Sift(3)) },
                ("banners", allies.ToString(), ShellColors.Green, "盟友"), ("swords", wars.ToString(), wars > 0 ? ShellColors.Red : ShellColors.Muted, "交战"), ("envoy", near.Count.ToString(), ShellColors.Cyan, "邻国"));
            page.Search(DiploLeft + 8f, 0f, 200f, diploSearch, "按国名找", text => { diploSearch = text; diploListPage = 0; x.Refresh(); });
            const float tall = 388f;
            var map = page.Card(0f, top, DiploLeft, tall, "天下", "compass");
            void Mode(int m) { diploMapMode = m; x.Refresh(); }
            page.Chips(DiploLeft - 176f, top + 5f, ("关系", diploMapMode == 0, () => Mode(0)), ("可否开战", diploMapMode == 1, () => Mode(1)));
            DiploMap(w); PlaceMap(map, 0f, 0f, diploMap);
            DiploLegend(map);
            var rows = all.Where(t => diploFilter == 1 ? near.Contains(t.r) : diploFilter == 2 ? t.ties.Count > 0 : diploFilter != 3 || a.IsAtWarWith(t.r)).Where(t => diploSearch.Length == 0 || t.r.Name.Contains(diploSearch))
                .OrderByDescending(t => t.ties.Count > 0).ThenByDescending(t => near.Contains(t.r)).ThenByDescending(t => t.op).ToList();
            float y = top + tall + 8f; const int size = 5;
            var card = page.Card(0f, y, DiploLeft, page.H - y, "各国", "flag");
            int pages = Mathf.Max(1, Mathf.CeilToInt(rows.Count / (float)size)); diploListPage = Mathf.Clamp(diploListPage, 0, pages - 1);
            page.Pager(DiploLeft - 11f, y + 7f, diploListPage, pages, p => { diploListPage = p; x.Refresh(); });
            if (rows.Count == 0) card.Empty("flag", "没有符合的国家");
            float step = card.H / size;
            for (int i = 0; i < size && diploListPage * size + i < rows.Count; i++)
            {
                var (r, op, ties) = rows[diploListPage * size + i]; float h = step - 4f;
                var row = card.Cell(0f, i * step, card.W, h, r == diploOther);
                row.Flag(w, r, 6f, (h - 30f) / 2f, 42f);
                row.Text(r.Name, 58f, 0f, 150f, h);
                if (ties.Count > 0) row.Text(ties[0].text, 214f, 0f, 120f, h, ties[0].color, 14f);
                else if (near.Contains(r)) row.Text("接壤", 214f, 0f, 120f, h, ShellColors.Muted, 14f);
                row.Balance(344f, h / 2f - 5f, card.W - 406f, 10f, op / 100f, ShellColors.For, ShellColors.Against);
                row.Text(Signed(op), card.W - 56f, 0f, 48f, h, OpinionInk(op), 16f, TextAnchor.MiddleRight);
                row.Hit(0f, 0f, card.W, h, () => ChooseOther(x, r), r.Name, ties.Count == 0 ? "没有约定" : string.Join("\n", ties.Select(t => t.text)));
            }
            if (diploOther != null) DrawPair(w, x, page, DiploLeft + 8f, top, page.W - DiploLeft - 8f, page.H - top, false);
        }

        void DiploLegend(Pane card)
        {
            if (diploMapMode == 1) ShellLegend(card, 0f, card.H - 20f, (MapSelf, "本国"), (MapOpen, "可宣战"), (MapWorry, "停战期"), (MapFriend, "有约"), (MapFar, "够不着"), (MapWar, "交战"));
            else ShellLegend(card, 0f, card.H - 20f, (MapSelf, "本国"), (MapWar, "交战"), (MapFriend, "盟友·有约"), (MapNeutral, "其余"));
        }

        // 已经是对方的再点一下，进两国页
        void ChooseOther(ArchiveWindow x, Realm r)
        {
            if (r == null || !r.Alive || r == diploFocus) return;
            bool again = r == diploOther;
            diploOther = r; diploToast = null;
            if (again && x.Page == "overview") x.Go("pair"); else x.Refresh();
        }

        // 描金的两国卡：旗、君主、好感、名分，国力对比；下半截是常用操作
        void DrawPair(EmpireWorld w, ArchiveWindow x, Pane page, float px, float y, float width, float height, bool full)
        {
            Realm a = diploFocus, b = diploOther; bool war = a.IsAtWarWith(b); int op = Opinion(w, a, b);
            var ties = Ties(w, a, b);
            var card = page.Card(px, y, width, height, a.Name + "与" + b.Name, war ? "swords" : "banners", war ? "交战" : "和平", true);
            const float flag = 96f, side = 110f; float right = card.W - flag, middle = card.W - 2f * side;
            card.Flag(w, a, 0f, 0f, flag, () => OpenCoreState(a));
            card.Flag(w, b, right, 0f, flag, () => OpenCoreState(b));
            card.Text(Signed(op), side, 2f, middle, 40f, OpinionInk(op), 32f, TextAnchor.MiddleCenter);
            card.Text(Mood(op), side, 44f, middle, 22f, ShellColors.Muted, 14f, TextAnchor.MiddleCenter);
            card.Hit(side, 0f, middle, 66f, () => x.Go("pair"), a.Name + "看" + b.Name, string.Join("\n", OpinionParts(w, a, b).Select(p => p.label + "  " + Signed(p.value))));
            card.Text(a.Name, 0f, 70f, flag, 20f, ShellColors.Gold, 14f, TextAnchor.MiddleCenter);
            card.Text(b.Name, right, 70f, flag, 20f, ShellColors.Gold, 14f, TextAnchor.MiddleCenter);
            foreach (var (r, at) in new[] { (a, 21f), (b, card.W - 75f) })
            {
                var k = r.Ruler != null && r.Ruler.Alive ? r.Ruler : null;
                card.Avatar(w, k, at, 92f, 54f);
                if (k != null) card.Hit(at, 92f, 54f, 54f, () => OpenCoreClan(k.Clan, k), w.FullName(k), Talents(k));
            }
            if (ties.Count == 0) card.Text("没有约定", side, 92f, middle, 24f, ShellColors.Muted, 15f, TextAnchor.MiddleCenter);
            for (int i = 0; i < Math.Min(3, ties.Count); i++) card.Text(ties[i].text, side, 72f + i * 24f, middle, 24f, ties[i].color, 15f, TextAnchor.MiddleCenter);
            double pa = SafeValue(() => WarSituation.Power(a), 0d), pb = SafeValue(() => WarSituation.Power(b), 0d), wa = SafeValue(() => (double)WarSituation.SideWarriors(a), 0d), wb = SafeValue(() => (double)WarSituation.SideWarriors(b), 0d);
            double ga = Math.Max(0, w.Ledger.Realm(a.Id).Treasury), gb = Math.Max(0, w.Ledger.Realm(b.Id).Treasury);
            Color32 ca = ShellColors.Against, cb = ShellColors.For;
            float line = 156f;
            void Row(string icon, string label, double l, double r) { Versus(card, line, icon, label, l, r, Arc.Count(l), Arc.Count(r), ca, cb); line += 30f; }
            Row("crown", "国力", pa, pb);
            Row("helmet", "兵力，算上盟友", wa, wb);
            Row("city", "城池", a.Cities.Count, b.Cities.Count);
            if (full) Row("people", "人口", People(a), People(b));
            Row("cash_coins", "国库", ga, gb);
            if (full) return;
            line += 6f;
            const float gap = 6f; float wide = (card.W - gap * 2f) / 3f, tall = (card.H - line - gap * 2f) / 3f;
            var list = DiplomacyActions.Groups.SelectMany(g => g.actions).Select(act => (act, reason: SafeValue(() => DiplomacyActions.Check(act, a, b), "diplomacy_reason_failed"))).OrderBy(t => t.reason != null).Take(8).ToList();
            for (int i = 0; i < list.Count; i++) ActionTile(card, x, i % 3 * (wide + gap), line + i / 3 * (tall + gap), wide, tall, list[i].act, list[i].reason, true);
            card.Tile(2f * (wide + gap), line + 2f * (tall + gap), wide, tall, "list", "更多", action: () => x.Go("actions"));
        }

        static string ActionIcon(string key)
        {
            switch (key)
            {
                case "diplomacy_act_declare": return "swords";
                case "diplomacy_act_peace": return "whiteflag";
                case "diplomacy_act_truce": case "diplomacy_act_union_out": return "lock";
                case "diplomacy_act_ally": return "banners";
                case "diplomacy_act_leave_alliance": case "diplomacy_act_end_tribute": case "diplomacy_act_release_vassal": case "diplomacy_act_free_colony": return "broken_chain";
                case "diplomacy_act_marry": return "phoenix";
                case "diplomacy_act_pact": return "envoy";
                case "diplomacy_act_protect": return "shield";
                case "diplomacy_act_access_short": case "diplomacy_act_access_long": return "road_connect";
                case "diplomacy_act_access_end": return "wall";
                case "diplomacy_act_tribute": return "ding";
                case "diplomacy_act_vassalize": return "chain";
                case "diplomacy_act_colonize": return "sailboat";
                case "diplomacy_act_charter": return "compass";
                case "diplomacy_act_rotate_governor": return "token";
                case "diplomacy_act_nationalize": return "factory";
                case "diplomacy_act_union_in": return "market";
                case "diplomacy_act_trade_war": return "cash_coins";
                case "diplomacy_act_trade_peace": return "money_bag";
                case "diplomacy_act_opinion_up": return "wine";
                case "diplomacy_act_opinion_down": return "axe";
                case "diplomacy_act_opinion_reset": return "temple";
                default: return "seal";
            }
        }

        // 能做但有顾虑的写橙字，照常能点；做不了的灰掉写明缘由
        void ActionTile(Pane pane, ArchiveWindow x, float px, float y, float width, float height, DiplomacyActions.Action act, string reason, bool quick)
        {
            Realm a = diploFocus, b = diploOther; bool can = reason == null;
            string warn = can ? SafeValue(() => DiplomacyActions.Warn(act, a, b), null) : null, line = !can ? LM.Get(reason) : warn != null ? LM.Get(warn) : null;
            string name = Safe(() => LM.Get(act.key), act.key);
            pane.Tile(px, y, width, height, ActionIcon(act.key), name, line, can ? ShellColors.Orange : ShellColors.Locked, false, can, () =>
            {
                if (act.key != "diplomacy_act_declare") { DiploDo(x, act, name, "已" + name); return; }
                // 宣战先去操作页挑目标
                if (quick) { x.Go("actions"); return; }
                var goal = DiplomacyActions.Goals[Mathf.Clamp(diploGoal, 0, DiplomacyActions.Goals.Length - 1)]; string goalName = Safe(() => DiplomacyActions.GoalName(goal), goal.ToString());
                string failed = SafeValue(() => DiplomacyActions.Do(act, a, b, goal), "diplomacy_reason_failed");
                diploToastBad = failed != null;
                diploToast = failed == null ? "已以「" + goalName + "」向" + b.Name + "开战" : "宣战没办成：" + LM.Get(failed);
                if (failed == null) SetStatus(a.Name + "以「" + goalName + "」向" + b.Name + "宣战。");
                x.Refresh();
            }, Safe(() => LM.Get(act.key + "_desc"), "") + (line == null ? "" : "\n" + line));
        }

        List<(string label, int value)> OpinionParts(EmpireWorld w, Realm a, Realm b)
        {
            var op = SafeValue(() => w.Diplomacy.GetOpinion(a, b), null);
            if (op == null) return new List<(string, int)>();
            return op.Results.Select(kv =>
            {
                if (kv.Key == OpinionKind.AtWar) return ("两国交战", kv.Value);
                if (kv.Key == OpinionKind.Allied) return ("同盟", kv.Value);
                string key = "opinion_" + kv.Key.Id, label = Safe(() => LM.Get(key), key);
                return (label == key ? "其他" : label, kv.Value);
            }).OrderByDescending(p => Math.Abs(p.Item2)).ToList();
        }

        void DrawBilateral(EmpireWorld w, ArchiveWindow x, Pane page)
        {
            Realm a = diploFocus, b = diploOther; bool war = a.IsAtWarWith(b), near = Borders(w, a, b);
            float top = page.Head(new (string, bool, Action)[] { ("两国", true, null), ("操作", false, () => x.Go("actions")) },
                (war ? "swords" : "bamboo", war ? "交战" : "和平", war ? ShellColors.Red : ShellColors.Green, null), ("title", near ? "接壤" : "不接壤", ShellColors.Text, "两国的地界"));
            const float tall = 388f, pair = 356f;
            var map = page.Card(0f, top, DiploLeft, tall, "两国地界", "title");
            DiploMap(w); PlaceMap(map, 0f, 0f, diploMap); DiploLegend(map);
            float y = top + tall + 8f, half = (DiploLeft - 8f) / 2f;
            DrawOpinion(w, page, 0f, y, half, page.H - y, a, b);
            DrawOpinion(w, page, half + 8f, y, half, page.H - y, b, a);
            float rx = DiploLeft + 8f, rw = page.W - rx;
            DrawPair(w, x, page, rx, top, rw, pair, true);
            var log = new List<(string, string, Color32, Action)>();
            for (int i = w.Annals.Entries.Count - 1; i >= 0 && log.Count < 80; i--)
            {
                var e = w.Annals.Entries[i];
                if (e.Kind != AnnalKind.WarStarted && e.Kind != AnnalKind.CityTransferred && e.Kind != AnnalKind.AllianceFormed && e.Kind != AnnalKind.Secession) continue;
                var ids = RealmsOf(e).ToList();
                if (ids.Contains(a.Id) && ids.Contains(b.Id)) log.Add((YearText(w, e.Month) + " 年", AnnalText(w, e), AnnalInk(e.Kind), null));
            }
            float ly = top + pair + 8f;
            page.Card(rx, ly, rw, page.H - ly, "往来", "book", log.Count + " 件").Log(log, "两国素无往来", 70f);
        }

        void DrawOpinion(EmpireWorld w, Pane page, float px, float y, float width, float height, Realm from, Realm to)
        {
            var parts = OpinionParts(w, from, to); int total = Opinion(w, from, to);
            var card = page.Card(px, y, width, height, from.Name + "看" + to.Name, "calligraphy", Signed(total));
            if (parts.Count == 0) { card.Empty("calligraphy", "没有特别的缘由"); return; }
            float most = Mathf.Max(20f, parts.Max(p => Mathf.Abs(p.value)));
            var list = card.Scroll(0f, 0f, card.W, card.H, parts.Count * 30f, "opinion" + from.Id);
            for (int i = 0; i < parts.Count; i++)
            {
                float at = i * 30f; var (label, value) = parts[i];
                list.Text(label, 0f, at, list.W - 130f, 28f, ShellColors.Text, 14f);
                list.Balance(list.W - 124f, at + 9f, 76f, 10f, value / most, ShellColors.For, ShellColors.Against);
                list.Text(Signed(value), list.W - 44f, at, 42f, 28f, OpinionInk(value * 4), 15f, TextAnchor.MiddleRight);
            }
        }

        // 操作：各组的行动格子，开战那组下面挑目标；右边两国卡与好感由来
        void DrawActions(EmpireWorld w, ArchiveWindow x, Pane page)
        {
            Realm a = diploFocus, b = diploOther; const int columns = 5; const float gap = 6f, step = 98f;
            float top = page.Head(new (string, bool, Action)[] { ("两国", false, () => x.Go("pair")), ("操作", true, null) });
            Notice(page, 160f, diploToast, diploToastBad);
            var card = page.Card(0f, top, DiploLeft, page.H - top, a.Name + " → " + b.Name, "envoy");
            var goals = DiplomacyActions.Goals; diploGoal = Mathf.Clamp(diploGoal, 0, goals.Length - 1);
            float goalTall = Mathf.CeilToInt(goals.Length / (float)columns) * 34f + 30f;
            float content = DiplomacyActions.Groups.Sum(g => 34f + Mathf.Ceil(g.actions.Count / (float)columns) * step + (g.withGoals ? goalTall : 0f) + 4f);
            var list = card.Scroll(0f, 0f, card.W, card.H, content, "actions");
            float wide = (list.W - gap * (columns - 1)) / columns, at = 0f;
            foreach (var g in DiplomacyActions.Groups)
            {
                list.Text(Safe(() => LM.Get(g.titleKey), g.titleKey), 0f, at, list.W, 26f, ShellColors.Gold, 15f);
                list.Fill(0f, at + 27f, list.W, 2f, ShellColors.Rule);
                at += 34f;
                for (int i = 0; i < g.actions.Count; i++)
                {
                    var act = g.actions[i];
                    ActionTile(list, x, i % columns * (wide + gap), at + i / columns * step, wide, step - gap, act, SafeValue(() => DiplomacyActions.Check(act, a, b), "diplomacy_reason_failed"), false);
                }
                at += Mathf.Ceil(g.actions.Count / (float)columns) * step;
                if (g.withGoals)
                {
                    for (int i = 0; i < goals.Length; i++)
                    {
                        int k = i; bool on = k == diploGoal; string name = Safe(() => DiplomacyActions.GoalName(goals[k]), goals[k].ToString());
                        var chip = list.Sub(i % columns * (wide + gap), at + i / columns * 34f, wide, 29f).Style(on ? ShellStyle.ChipOn : ShellStyle.Chip);
                        chip.Text(name, 2f, 0f, wide - 4f, 29f, on ? ShellColors.TabOn : ShellColors.Tab, 15f, TextAnchor.MiddleCenter);
                        chip.Hit(0f, 0f, wide, 29f, () => { diploGoal = k; x.Refresh(); }, name, GoalNote(goals[k]));
                    }
                    list.Text("宣战目标：" + GoalNote(goals[diploGoal]), 0f, at + goalTall - 30f, list.W, 26f, ShellColors.Muted, 14f);
                    at += goalTall;
                }
                at += 4f;
            }
            float rx = DiploLeft + 8f, rw = page.W - rx; const float pair = 356f;
            DrawPair(w, x, page, rx, top, rw, pair, true);
            float y = top + pair + 8f;
            DrawOpinion(w, page, rx, y, rw, page.H - y, a, b);
        }

        // ───────── 立君 ─────────
        ShellRail CrownRail(ArchiveWindow x)
        {
            var w = CoreHere(); var r = crownRealm;
            x.SetNation(w, r);
            if (w == null || r == null) return ShellRail.Of("crown", "立君", "先点一国");
            x.SetTitle(r.Name + "立君");
            var k = r.Ruler != null && r.Ruler.Alive ? r.Ruler : null;
            var rail = ShellRail.Of(w, r, k == null ? "宜早立新君" : w.AgeOf(k) + " 岁", RegimeOf(r) + " · " + CultureOf(r) + "\n立国 " + SafeValue(() => r.GetAge(), 0) + " 年", k == null ? (Action)null : () => OpenCoreClan(k.Clan, k));
            rail.Nav("crown", "crown", "立君");
            rail.Foot.Add(("governance", "国务", () => OpenCoreState(r), null));
            return rail;
        }

        bool DrawCrown(ArchiveWindow x, Pane page)
        {
            var w = CoreHere(); var r = crownRealm;
            if (w == null || r == null || !r.Alive) { page.Card(0f, 0f, page.W, page.H).Empty("crown", "这一国已亡"); return true; }
            var ruler = r.Ruler; var house = r.RulingClan;
            var kin = w.Living.Where(p => p != ruler && p.Clan != null && p.Clan == house && p.Throne == null && w.AgeOf(p) >= Person.AdultAge)
                .Select(p => (p, rel: KinOf(ruler, p))).OrderBy(t => KinRank(t.rel)).ThenBy(t => t.p.BirthMonth).Take(24).ToList();
            var others = w.Living.Where(p => p.Throne == null && p.Realm == r && p.Clan != house && w.AgeOf(p) >= Person.AdultAge).OrderByDescending(p => p.Renown).Take(24).ToList();
            int reign = ruler == null ? 0 : Math.Max(0, (w.Month - ReignStart(w, r)) / 12);
            float top = page.Head(null, ("calendar", reign + " 年", ShellColors.Text, "当今在位"), ("edict", Safe(() => LM.Get(r.GetHeirLaw().ToString())), ShellColors.Gold, "继承法"), ("people", (kin.Count + others.Count) + " 人", ShellColors.Text, "可立之人"));
            Notice(page, 0f, crownToast, crownToastBad);
            const float lead = 300f;
            var (hero, at) = page.Hero(w, 0f, top, lead, page.H - top, ShellArt.Nation(w, r), ruler, ruler == null ? "君位空悬" : w.FullName(ruler), ruler == null ? null : w.AgeOf(ruler) + " 岁", r.Name + "君主",
                house == null ? null : HouseOf(house), ruler == null ? (Action)null : () => OpenCoreClan(ruler.Clan, ruler));
            if (ruler != null) { Gifts(hero, 13f, at + 4f, lead - 26f, ruler); hero.Line(13f, at + 130f, lead - 26f, "sun", "名望", ruler.Renown.ToString(), ShellColors.Gold); }
            hero.Paragraph(13f, at + 172f, lead - 26f, "立宗室，王朝不变；立外姓，改朝换代，" + (house != null ? HouseOf(house) : "旧王室") + "会离心。原君退位，仍在世。", ShellColors.Muted, 14f);
            float px = lead + 8f, wide = (page.W - px - 8f) / 2f;
            Candidates(w, x, page.Card(px, top, wide, page.H - top, "宗室", "phoenix", "按继承次序"), r, kin.Select(t => (t.p, t.rel)).ToList(), false);
            Candidates(w, x, page.Card(px + wide + 8f, top, wide, page.H - top, "外姓名人", "minister", "立之改朝"), r, others.Select(p => (p, p.Warfare >= p.Stewardship ? "名将" : "名臣")).ToList(), true);
            return true;
        }

        void Candidates(EmpireWorld w, ArchiveWindow x, Pane card, Realm r, List<(Person p, string rel)> people, bool outsider)
        {
            if (people.Count == 0) { card.Empty("people", outsider ? "国中没有成年的外姓人" : "宗室没有成年的人"); return; }
            const float row = 82f;
            var list = card.Scroll(0f, 0f, card.W, card.H, people.Count * row, outsider ? "out" : "kin");
            for (int i = 0; i < people.Count; i++)
            {
                var (p, rel) = people[i];
                var cell = list.Person(w, 0f, i * row, list.W, row - 6f, p, w.FullName(p), rel + " · " + w.AgeOf(p) + " 岁", Talents(p), !outsider && i == 0, () => OpenCoreClan(p.Clan, p));
                cell.Button(outsider ? "改朝立之" : "立为君主", cell.W - 92f, cell.H - 32f, 84f, 26f, () =>
                {
                    try
                    {
                        var old = r.Ruler;
                        WorldOps.SetRuler(w, r, p);
                        crownToastBad = false;
                        crownToast = (outsider ? "改朝换代：" : "") + w.FullName(p) + "即位" + (old != null ? "，" + w.FullName(old) + "退位" : "");
                        SetStatus(r.Name + "：" + crownToast + "。");
                    }
                    catch (Exception e) { crownToastBad = true; crownToast = "立君没办成：" + e.Message; }
                    x.Refresh();
                }, outsider, size: 14f);
            }
        }

        // ───────── 存档 ─────────
        ShellRail SavesRail(ArchiveWindow x)
        {
            var w = CoreHere(); x.SetNation(w, null);
            var rail = ShellRail.Of("globe", w != null ? "第 " + YearText(w, w.Month) + " 年" : "世界未就绪", w != null ? w.LiveRealms.Count + " 国并立" : "");
            if (World != null) { rail.Title = "当前世界"; rail.Facts = "种子 " + World.Seed + "\n" + World.Width + "×" + World.Height; }
            rail.Nav("saves", "book", "存档", ReadSlots().Count.ToString());
            rail.Nav("world", "compass", "世界设置", open: () => OpenHudWorld(0), on: false);
            return rail;
        }

        bool DrawSaves(ArchiveWindow x, Pane page)
        {
            var w = CoreHere(); var slots = ReadSlots(); var last = slots.FirstOrDefault(s => !s.meta.auto);
            float top = page.Head(null, ("book", slots.Count + " 份", ShellColors.Text, "存档"), ("calendar", last == null ? "从未" : Ago(last.meta.savedAt), ShellColors.Text, "上次手动保存"), ("locomotive", "每 " + AutoEveryYears + " 年", ShellColors.Muted, "自动存一份，留最近 " + AutoKeep + " 份"));
            Notice(page, 0f, saveToast, saveToastBad);
            var create = page.Card(0f, top, page.W, 88f, "新存档", "brush", "名字可改");
            create.Input(0f, 0f, create.W - 130f, 32f, saveName, "写个名字", text => saveName = text, 40);
            create.Button("存档", create.W - 122f, 0f, 122f, 32f, () =>
            {
                string n = string.IsNullOrWhiteSpace(saveName) ? DefaultSaveName() : saveName.Trim(), failed = WriteSlot(n, false);
                saveToastBad = failed != null;
                saveToast = failed == null ? "已存档「" + n + "」" : "存档没成：" + failed;
                if (failed == null) { SetStatus("已存档「" + n + "」。"); saveName = DefaultSaveName(); }
                x.Refresh();
            });
            float y = top + 96f;
            var card = page.Card(0f, y, page.W, page.H - y, "存档", "book", "新的在上");
            if (slots.Count == 0) { card.Empty("book", "还没有存档"); return true; }
            const float tall = 178f;
            var list = card.Scroll(0f, 0f, card.W, card.H, Mathf.Ceil(slots.Count / 2f) * (tall + 8f), "slots");
            float wide = (list.W - 8f) / 2f;
            for (int i = 0; i < slots.Count; i++) DrawSlot(list.Cell(i % 2 * (wide + 8f), i / 2 * (tall + 8f), wide, tall), x, w, slots[i]);
            return true;
        }

        void DrawSlot(Pane cell, ArchiveWindow x, EmpireWorld w, Slot slot)
        {
            var m = slot.meta; bool same = World != null && m.seed == World.Seed && m.width == World.Width && m.height == World.Height;
            cell.Text(m.name, 12f, 6f, cell.W - 120f, 26f, ShellColors.Gold, 17f);
            cell.Text(m.auto ? "自动" : "手动", cell.W - 102f, 6f, 90f, 26f, m.auto ? ShellColors.Cyan : ShellColors.Muted, 14f, TextAnchor.MiddleRight);
            const float pw = 168f, ph = 92f;
            cell.Sub(10f, 36f, pw + 4f, ph + 4f).Style(ShellStyle.Slot).Picture(slot.thumb, 2f, 2f, pw, ph);
            float lx = pw + 28f, lw = cell.W - lx - 12f;
            string now = !same ? "另一张地图" : !m.core ? "只有地图" : w == null ? "" : m.year < YearOf(w, w.Month) ? "早 " + (YearOf(w, w.Month) - m.year) + " 年" : m.year > YearOf(w, w.Month) ? "晚 " + (m.year - YearOf(w, w.Month)) + " 年" : "同年";
            cell.Line(lx, 36f, lw, "calendar", "第 " + m.year + " 年", now, same && m.core ? ShellColors.Muted : ShellColors.Orange);
            cell.Line(lx, 68f, lw, "globe", m.realms + " 国", string.IsNullOrEmpty(m.biggest) ? null : m.biggest, ShellColors.Muted);
            cell.Line(lx, 100f, lw, "book", "存于", Ago(m.savedAt), ShellColors.Muted);
            bool armed = deleteArmed == slot.dir;
            cell.Buttons(10f, cell.H - 40f, cell.W - 20f, 32f,
                ("读取", () => LoadSlot(slot), false, true, same ? null : "会换成另一张地图"),
                ("覆盖", () =>
                {
                    string failed = OverwriteSlot(slot);
                    saveToastBad = failed != null; saveToast = failed == null ? "已覆盖「" + m.name + "」" : "覆盖没成：" + failed;
                    x.Refresh();
                }, true, !m.auto, m.auto ? "自动存档不能覆盖" : null),
                (armed ? "确认删除" : "删除", () =>
                {
                    if (!armed) { deleteArmed = slot.dir; x.Refresh(); return; }
                    try { Directory.Delete(slot.dir, true); saveToastBad = false; saveToast = "已删除「" + m.name + "」"; }
                    catch (Exception e) { saveToastBad = true; saveToast = "删除没成：" + e.Message; }
                    deleteArmed = null; x.Refresh();
                }, !armed, true, null));
        }
    }
}
