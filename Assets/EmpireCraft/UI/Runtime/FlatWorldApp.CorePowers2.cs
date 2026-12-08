using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;
using Action = System.Action;

namespace Orbis.Flat
{
    // More god powers (reference: the "more powers" mockup, v5 house layout): the diplomacy
    // window's 结交 / 宗属 / 借道与市场 / 好感 pages, built from the core's DiplomacyActions groups
    // (one card per kind of action, one row per action, greyed with the reason when it cannot
    // be done), the 结盟 / 附庸 quick powers, and the 列国 powers 建立文明 and 扩张.
    public sealed partial class FlatWorldApp
    {
        sealed class ActionCard { public string title, icon; public string[] keys; }
        sealed class ActionPage { public string key, title, icon, question; public ActionCard[] cards; }

        static readonly ActionPage[] DiploActionPages =
        {
            new ActionPage { key = "alliance", title = "结交", icon = "plot_kingdom_start_join_taken_alliance", question = "结盟、和亲还是通好", cards = new[]
            {
                new ActionCard { title = "同盟", icon = "plot_kingdom_start_join_taken_alliance", keys = new[] { "diplomacy_act_ally", "diplomacy_act_leave_alliance" } },
                new ActionCard { title = "和亲", icon = "specificClanIcon", keys = new[] { "diplomacy_act_marry" } },
                new ActionCard { title = "通好", icon = "diplomacy", keys = new[] { "diplomacy_act_pact" } },
                new ActionCard { title = "保护", icon = "place_fort", keys = new[] { "diplomacy_act_protect" } },
            } },
            new ActionPage { key = "subjects", title = "宗属", icon = "force_vassal", question = "谁奉谁为主", cards = new[]
            {
                new ActionCard { title = "朝贡", icon = "jimi_policy", keys = new[] { "diplomacy_act_tribute", "diplomacy_act_end_tribute" } },
                new ActionCard { title = "附庸", icon = "force_vassal", keys = new[] { "diplomacy_act_vassalize", "diplomacy_act_release_vassal" } },
                new ActionCard { title = "殖民地", icon = "port", keys = new[] { "diplomacy_act_colonize", "diplomacy_act_charter", "diplomacy_act_free_colony" } },
                new ActionCard { title = "总督与公司", icon = "TabEmpire", keys = new[] { "diplomacy_act_rotate_governor", "diplomacy_act_nationalize" } },
            } },
            new ActionPage { key = "access", title = "借道与市场", icon = "market_layer", question = "借不借道，通不通商", cards = new[]
            {
                new ActionCard { title = "借道", icon = "road_connect", keys = new[] { "diplomacy_act_access_short", "diplomacy_act_access_long", "diplomacy_act_access_end" } },
                new ActionCard { title = "关税同盟", icon = "market_layer", keys = new[] { "diplomacy_act_union_in", "diplomacy_act_union_out" } },
                new ActionCard { title = "关税战", icon = "wealth_layer", keys = new[] { "diplomacy_act_trade_war", "diplomacy_act_trade_peace" } },
            } },
            new ActionPage { key = "opinion", title = "好感", icon = "diplomacy", question = "两国彼此怎么看", cards = new[]
            {
                new ActionCard { title = "神力修正", icon = "diplomacy", keys = new[] { "diplomacy_act_opinion_up", "diplomacy_act_opinion_down", "diplomacy_act_opinion_reset" } },
            } },
        };

        // Two clicks on the map do one diplomacy action (结盟 / 附庸), as the 停战 power does.
        void CoreQuickAction(string key, Realm a, Realm b)
        {
            var action = CoreAction(key);
            string name = Safe(() => LM.Get(key), key);
            if (action == null) { SetStatus(name + "暂时用不了。"); return; }
            string r = SafeValue(() => DiplomacyActions.Do(action, a, b, WarGoal.None), "diplomacy_reason_failed");
            SetStatus(r == null ? a.Name + "与" + b.Name + "：" + name + "。" : name + "没办成：" + LM.Get(r) + "。");
            hudWindow?.Refresh();
        }

        void BuildDiploActions(EmpireWorld w, ArchiveWindow x, VisualElement page, string key)
        {
            var def = DiploActionPages.FirstOrDefault(p => p.key == key) ?? DiploActionPages[0];
            Realm a = diploFocus, b = diploOther;
            page.Add(Arc.PageHead(def.title, a.Name + "与" + b.Name + "：" + def.question));
            if (diploToast != null) page.Add(Arc.Toast(null, diploToast, diploToastBad));
            int ab = SafeValue(() => w.Diplomacy.GetOpinion(a, b)?.Total ?? 0, 0), ba = SafeValue(() => w.Diplomacy.GetOpinion(b, a)?.Total ?? 0, 0);
            double pa = SafeValue(() => WarSituation.Power(a), 0d), pb = SafeValue(() => WarSituation.Power(b), 0d);
            bool allied = a.HasAlliance() && a.Alliance == b.Alliance;
            page.Add(Arc.KpiRow(("两国", a.IsAtWarWith(b) ? "交战" : allied ? "同盟" : "和平", a.IsAtWarWith(b) ? "r" : allied ? "g" : null, false),
                ("本国看对方", (ab > 0 ? "+" : "") + ab, ab < 0 ? "r" : ab > 0 ? "g" : null, false), ("对方看本国", (ba > 0 ? "+" : "") + ba, ba < 0 ? "r" : ba > 0 ? "g" : null, false),
                ("国力比", pb > 0 ? (pa / pb).ToString("0.0") + " : 1" : "—", null, true)));
            var grid = Arc.Grid(2);
            foreach (var c in def.cards) Arc.GridAdd(grid, ActionCardFor(x, c, a, b));
            if (key == "opinion") Arc.GridAdd(grid, OpinionCard(w, a, b));
            if (grid.childCount > 0 && grid[grid.childCount - 1].childCount == 1)
            { var pad = new VisualElement(); pad.AddToClassList("ec-pgrid-cell"); grid[grid.childCount - 1].Add(pad); }
            page.Add(grid);
            page.Add(Arc.Note("· 灰按钮写明为何做不了；挂橙色标签的有顾虑，照样能按"));
        }

        VisualElement ActionCardFor(ArchiveWindow x, ActionCard c, Realm a, Realm b)
        {
            var rows = new List<(DiplomacyActions.Action act, string key, string check, string warn)>();
            foreach (var k in c.keys)
            {
                var act = CoreAction(k);
                if (act == null) continue;
                string check = SafeValue(() => DiplomacyActions.Check(act, a, b), "diplomacy_reason_failed");
                string warn = check == null ? SafeValue(() => DiplomacyActions.Warn(act, a, b), null) : null;
                rows.Add((act, k, check, warn));
            }
            int open = rows.Count(r => r.check == null);
            var card = Arc.InfoCard(c.title, c.icon, rows.Count == 0 ? Arc.Badge("未开放", "m") : open == 0 ? Arc.Badge("做不了", "m") : rows.Any(r => r.check == null && r.warn != null) ? Arc.Badge("有顾虑", "o") : Arc.Badge("可行", "g"));
            var list = Arc.ListBlock();
            foreach (var (act, k, check, warn) in rows)
            {
                var chosen = act; string name = Safe(() => LM.Get(k), k);
                Arc.ListRow(list, name, check != null ? Arc.Badge(LM.Get(check), "m") : warn != null ? Arc.Badge(LM.Get(warn), "o") : null, null,
                    Arc.Button("执行", null, check == null ? Arc.ButtonKind.Gold : Arc.ButtonKind.Off, () => DiploDo(x, chosen, name, "已" + name)));
            }
            if (rows.Count == 0) Arc.ListRow(list, "核心里还没有这类行动", null, null);
            card.Add(list);
            var first = rows.FirstOrDefault(r => r.check == null);
            string verdict = first.act != null ? Safe(() => LM.Get(first.key + "_desc"), "") : rows.Count > 0 ? "眼下做不了：" + LM.Get(rows[0].check) : "—";
            card.Add(Arc.Verdict(verdict, first.act != null ? "o" : "m"));
            return card;
        }

        VisualElement OpinionCard(EmpireWorld w, Realm a, Realm b)
        {
            var op = SafeValue(() => w.Diplomacy.GetOpinion(a, b), null);
            var card = Arc.InfoCard("好感由来", "iconHistory", Arc.Badge(a.Name + "看" + b.Name, "m"));
            var list = Arc.ListBlock();
            if (op != null) foreach (var kv in op.Results.OrderBy(k => k.Value)) { string lk = "opinion_" + kv.Key.ToString().ToLowerInvariant(), label = Safe(() => LM.Get(lk), lk); Arc.ListRow(list, label == lk ? kv.Key.ToString() : label, null, (kv.Value > 0 ? "+" : "") + kv.Value); }
            if (list.childCount == 0) Arc.ListRow(list, "无特别缘由", null, "0");
            card.Add(list);
            int god = SafeValue(() => DiplomacyActions.GodOpinion(a, b), 0);
            card.Add(Arc.Verdict(god != 0 ? "其中神力修正 " + (god > 0 ? "+" : "") + god : "没有神力修正"));
            return card;
        }

        // ---------- 建立文明 / 扩张 ----------
        // The core's god hand (GodOps): found a realm on a free tile by the opening's rules, or grow a city by one tile
        // by the mod's expansion rules. A refusal comes back as a locale key.
        City expandCity;

        void CoreFoundRealm(EmpireWorld w, int tile)
        {
            string reason = null; Realm realm = null;
            try { realm = GodOps.FoundRealmByGod(w, tile, out reason); }
            catch (Exception e) { Debug.LogException(e); reason = null; }
            if (realm == null) { SetStatus("立不了：" + (reason != null ? LM.Get(reason) : "这里不宜立国") + "。"); return; }
            activeRealm = realm;
            SetStatus("立" + realm.Name + "：" + CultureOf(realm) + " · " + RegimeOf(realm) + (realm.Ruler != null ? " · 首领 " + w.FullName(realm.Ruler) : "") + "。");
            hudWindow?.Refresh();
        }

        void CoreExpandPick(EmpireWorld w, int tile)
        {
            int ci = w.TileCity[tile];
            if (ci >= 0)
            {
                var city = w.Cities[ci];
                expandCity = city;
                SetStatus("扩张：已选" + city.Name + "，再点它旁边的无主自然省块。");
                return;
            }
            if (expandCity == null || !expandCity.Alive) { SetStatus("扩张：先点本国一座城。"); return; }
            string reason = null; bool ok = false;
            int provinceId = w.Map?.NaturalProvinces?.ProvinceAt(tile) ?? 0;
            int beforeTiles = expandCity.Tiles.Count;
            try { ok = GodOps.ClaimTileByGod(w, expandCity, tile, out reason); }
            catch (Exception e) { Debug.LogException(e); }
            if (ok)
            {
                int gained = Math.Max(1, expandCity.Tiles.Count - beforeTiles);
                string pName = provinceId > 0 ? ParchmentProvinceLabels.ProvinceName(w, provinceId) : null;
                SetStatus(provinceId > 0
                    ? $"{expandCity.Name} 吞并了「{(string.IsNullOrEmpty(pName) ? "自然省块 #" + provinceId : pName)}」省块（+{gained} 格）。"
                    : expandCity.Name + "辟地一块。");
            }
            else SetStatus("划不过去：" + (reason != null ? LM.Get(reason) : "扩张没成") + "。");
        }
    }
}
