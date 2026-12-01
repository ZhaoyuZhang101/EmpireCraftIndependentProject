using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // 铭牌字体 (reference: the territory-font mockup approved 2026-12-02, v5 house layout): the mod's three modes,
    // 华夏国号用篆书 and the fallback font, with every font previewed in its own glyphs. Three pages: traditional
    // styles, other installed fonts, fallback & seal.
    public sealed partial class FlatWorldApp
    {
        const int FontsPerPage = 9;
        const string FontPreviewText = "华夏大秦帝国";
        string fontSearch = "";
        int fontPage;
        bool fontsHooked;

        void OpenTerritoryFonts()
        {
            if (hudWindowKey == "fonts") { CloseHudWindow(); return; }
            if (!fontsHooked) { fontsHooked = true; TerritoryFonts.Changed += () => { aw3LabelRevision = -1; UpdateAW3MapLabels(); }; }
            fontSearch = ""; fontPage = 0;
            var win = new ArchiveWindow("铭牌字体", "iconKingdom", CloseHudWindow, "styles", "others", "fallback");
            win.Rail = BuildFontsRail;
            win.Main = BuildFontsPage;
            OpenHudWindow("fonts", win);
        }

        string FontModeText() => TerritoryFonts.Choice == TerritoryFonts.Auto ? "自动" : TerritoryFonts.Choice == TerritoryFonts.Game ? "游戏字体" : "指定";

        static string FontNameText(string id) => id == null ? TerritoryFonts.Beiwei.Name + "(游戏字体)" : TerritoryFonts.DisplayName(id);

        // A name drawn in a given font, as on the map: cream ink, dark outline.
        static Label FontSample(string text, FontDefinition? font, float size)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("ec-font-sample");
            l.style.fontSize = size;
            if (font.HasValue) l.style.unityFontDefinition = font.Value;
            return l;
        }

        string SampleRealmName()
        {
            var w = CoreHere();
            var r = activeRealm != null && activeRealm.Alive ? activeRealm : w?.LiveRealms.FirstOrDefault(x => x != null && x.Alive);
            return r?.Name ?? "大晋";
        }

        void BuildFontsRail(ArchiveWindow x, VisualElement rail)
        {
            var now = Arc.InfoCard("当前", null, Arc.Badge(FontModeText(), "g"));
            now.Add(FontSample(SampleRealmName(), TerritoryFonts.Main, 28));
            now.Add(Arc.Note(FontNameText(TerritoryFonts.Resolved())));
            rail.Add(now);
            var menu = Arc.Card();
            menu.Add(Arc.MenuItem("iconKingdom", "传统书体", TerritoryFonts.Traditional().Count.ToString(), x.Page == "styles", () => { fontPage = 0; x.Go("styles"); }));
            menu.Add(Arc.MenuItem("iconHistory", "其他字体", TerritoryFonts.Others().Count.ToString(), x.Page == "others", () => { fontPage = 0; x.Go("others"); }));
            menu.Add(Arc.MenuItem("iconQuestionMark", "兜底与国号", null, x.Page == "fallback", () => x.Go("fallback")));
            rail.Add(menu);
            rail.Add(Arc.Steps("怎么用", "iconQuestionMark", "新装的字体：右键「为所有用户安装」，再按「重新扫描」",
                (Arc.StepState.Now, "在字体卡上按「选用」"), (Arc.StepState.Todo, "地图上的国名当场换字")));
        }

        void BuildFontsPage(ArchiveWindow x, VisualElement page)
        {
            if (x.Page == "fallback") { BuildFontsFallback(x, page); return; }
            bool styles = x.Page != "others";
            page.Add(Arc.PageHead(styles ? "铭牌字体" : "其他字体", styles ? "地图上的国名用哪种书体" : "本机装的其他字体，也能拿来写国名"));
            var traditional = TerritoryFonts.Traditional();
            string seal = TerritoryFonts.SealHuaxia ? (TerritoryFonts.Seal.HasValue ? "小篆" : "缺字体") : "不用";
            page.Add(Arc.KpiRow(("模式", FontModeText(), null, false), ("实际用", FontNameText(TerritoryFonts.Resolved()), null, true),
                ("华夏国号", seal, TerritoryFonts.SealHuaxia && TerritoryFonts.Seal.HasValue ? "g" : null, false),
                ("本机传统书体", traditional.Count(t => TerritoryFonts.FindShipped(t.name) == null) + " 款", null, false)));

            if (styles)
            {
                var preview = Arc.InfoCard("地图预览", "iconKingdom", Arc.Badge("随选随换", "m"));
                var strip = new VisualElement(); strip.AddToClassList("ec-font-strip");
                strip.Add(FontSample(SampleRealmName(), TerritoryFonts.Main, 40));
                if (TerritoryFonts.SealHuaxia && TerritoryFonts.Seal.HasValue) strip.Add(FontSample(TerritoryFonts.SealText("秦"), TerritoryFonts.Seal, 34));
                preview.Add(strip);
                preview.Add(Arc.Verdict(TerritoryFonts.SealHuaxia ? "左为国名，右为华夏国号篆书(小篆，不带后缀)" : "国名照上面的字体写；华夏国号篆书已关"));
                page.Add(preview);

                var grid = Arc.Grid(2);
                var mode = Arc.InfoCard("模式", "iconQuestionMark", Arc.Badge("三选一", "m"));
                var list = Arc.ListBlock();
                ModeRow(x, list, "自动：传统书体优先", TerritoryFonts.Auto);
                ModeRow(x, list, "游戏字体：各台电脑一致", TerritoryFonts.Game);
                bool named = TerritoryFonts.Choice != TerritoryFonts.Auto && TerritoryFonts.Choice != TerritoryFonts.Game;
                Arc.ListRow(list, "指定字体：在下方点一款", named ? Arc.Badge(TerritoryFonts.DisplayName(TerritoryFonts.Choice), "g") : null, null,
                    Arc.Button(named ? "已选" : "去选", null, named ? Arc.ButtonKind.Off : Arc.ButtonKind.Plain, null));
                mode.Add(list);
                mode.Add(Arc.Verdict("自动按 隶 → 篆 → 草 → 行 → 魏碑 → 楷 → 宋 挑本机已有的；缺字用兜底字体"));
                Arc.GridAdd(grid, mode);
                Arc.GridAdd(grid, SealCard(x));
                page.Add(grid);
            }

            var names = (styles ? traditional.Select(t => (t.name, (string)t.style)) : TerritoryFonts.Others().Select(n => (n, (string)null))).ToList();
            if (!string.IsNullOrWhiteSpace(fontSearch))
                names = names.Where(n => n.Item1.IndexOf(fontSearch, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         TerritoryFonts.DisplayName(n.Item1).Contains(fontSearch) ||
                                         (n.Item2 != null && TerritoryFonts.StyleName(n.Item2).Contains(fontSearch))).ToList();
            int pages = Math.Max(1, (names.Count + FontsPerPage - 1) / FontsPerPage);
            fontPage = Mathf.Clamp(fontPage, 0, pages - 1);
            int shipped = names.Count(n => TerritoryFonts.FindShipped(n.Item1) != null);
            var fonts = Arc.InfoCard(styles ? "传统书体" : "已安装字体", "iconHistory",
                Arc.Badge(styles ? "本机 " + (names.Count - shipped) + " 款 · 内置 " + shipped + " 款" : names.Count + " 款", "m"));
            var search = new TextField { value = fontSearch };
            search.AddToClassList("ec-savename");
            search.RegisterCallback<FocusOutEvent>(_ => { if (search.value != fontSearch) { fontSearch = search.value ?? ""; fontPage = 0; x.Refresh(); } });
            search.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { fontSearch = search.value ?? ""; fontPage = 0; x.Refresh(); } });
            fonts.Add(Arc.Row(Arc.Grow(search, 1), Arc.Button("搜索", null, Arc.ButtonKind.Plain, () => { fontSearch = search.value ?? ""; fontPage = 0; x.Refresh(); }),
                Arc.Button("重新扫描", null, Arc.ButtonKind.Plain, () => { TerritoryFonts.Rescan(); x.Refresh(); })));
            var tiles = new VisualElement(); tiles.AddToClassList("ec-font-tiles");
            foreach (var (name, style) in names.Skip(fontPage * FontsPerPage).Take(FontsPerPage)) tiles.Add(FontTile(x, name, style));
            fonts.Add(tiles);
            if (names.Count == 0) fonts.Add(Arc.Empty(string.IsNullOrWhiteSpace(fontSearch) ? (styles ? "本机没有找到隶书、篆书、草书等传统书体" : "没有别的字体") : "没有匹配的字体"));
            fonts.Add(Arc.Row(Arc.Verdict("点「选用」即切换并记住；第 " + (fontPage + 1) + "/" + pages + " 页", "m"), Arc.Fill(),
                Arc.Button("上一页", null, fontPage > 0 ? Arc.ButtonKind.Plain : Arc.ButtonKind.Off, fontPage > 0 ? () => { fontPage--; x.Refresh(); } : (Action)null),
                Arc.Button("下一页", null, fontPage < pages - 1 ? Arc.ButtonKind.Plain : Arc.ButtonKind.Off, fontPage < pages - 1 ? () => { fontPage++; x.Refresh(); } : (Action)null)));
            page.Add(fonts);
        }

        void ModeRow(ArchiveWindow x, VisualElement list, string text, string value)
        {
            bool on = TerritoryFonts.Choice == value;
            Arc.ListRow(list, text, on ? Arc.Badge("当前", "g") : null, null,
                Arc.Button(on ? "已选" : "改用", null, on ? Arc.ButtonKind.Off : Arc.ButtonKind.Gold, on ? (Action)null : () => { TerritoryFonts.Choice = value; x.Refresh(); }));
        }

        VisualElement SealCard(ArchiveWindow x)
        {
            bool on = TerritoryFonts.SealHuaxia, has = TerritoryFonts.Load(TerritoryFonts.ShuoWen.Id) != null;
            var card = Arc.InfoCard("华夏国号用篆书", "iconKingdom", Arc.Badge(on ? "开" : "关", on ? "g" : "m"));
            var row = Arc.Row(Arc.Button(on ? "关掉" : "打开", null, on ? Arc.ButtonKind.Plain : Arc.ButtonKind.Gold, () => { TerritoryFonts.SealHuaxia = !on; x.Refresh(); }));
            if (has) { row.Add(FontSample(TerritoryFonts.SealText("秦"), TerritoryFonts.Preview(TerritoryFonts.ShuoWen.Id), 28)); row.Add(FontSample(TerritoryFonts.SealText("楚"), TerritoryFonts.Preview(TerritoryFonts.ShuoWen.Id), 28)); }
            row.Add(Arc.Note("华夏非近代政体的国号"));
            card.Add(row);
            card.Add(Arc.Verdict(has ? "不受上面的模式影响；缺字的国号换同音字，再缺走兜底字体" : "内置的说文小篆没有载入，国号照常用上面的字体", has ? "o" : "r"));
            return card;
        }

        VisualElement FontTile(ArchiveWindow x, string name, string style)
        {
            bool chosen = string.Equals(TerritoryFonts.Choice, name, StringComparison.OrdinalIgnoreCase);
            var tile = new VisualElement(); tile.AddToClassList("ec-font-tile");
            tile.EnableInClassList("ec-font-tile-on", chosen);
            var def = TerritoryFonts.Preview(name);
            var shipped = TerritoryFonts.FindShipped(name);
            string text = shipped == TerritoryFonts.ShuoWen ? TerritoryFonts.SealText(FontPreviewText) : FontPreviewText;
            tile.Add(def.HasValue ? FontSample(text, def, 26) : Arc.Note("这款字体读不出来"));
            var row = Arc.Row(Arc.Text(TerritoryFonts.DisplayName(name), "ec-font-name"));
            if (style != null) row.Add(Arc.Badge(TerritoryFonts.StyleName(style), "m"));
            if (shipped != null) row.Add(Arc.Badge("内置", "g"));
            row.Add(Arc.Fill());
            row.Add(Arc.Button(chosen ? "已选" : "选用", null, chosen ? Arc.ButtonKind.Off : def.HasValue ? Arc.ButtonKind.Gold : Arc.ButtonKind.Off,
                chosen || !def.HasValue ? (Action)null : () => { TerritoryFonts.Choice = name; x.Refresh(); }));
            tile.Add(row);
            return tile;
        }

        void BuildFontsFallback(ArchiveWindow x, VisualElement page)
        {
            page.Add(Arc.PageHead("兜底与国号", "字体缺字时用什么补"));
            string fb = TerritoryFonts.Fallback;
            string fbName = fb == TerritoryFonts.FallbackClerical ? "隶书(默认)" : fb == TerritoryFonts.Game ? "游戏字体" : TerritoryFonts.DisplayName(fb);
            page.Add(Arc.KpiRow(("兜底字体", fbName, null, true), ("华夏国号", TerritoryFonts.SealHuaxia ? "小篆" : "不用", TerritoryFonts.SealHuaxia ? "g" : null, false),
                ("再缺字", TerritoryFonts.Beiwei.Name, null, false)));
            var grid = Arc.Grid(2);
            var card = Arc.InfoCard("兜底字体", "iconQuestionMark", Arc.Badge("缺字时用", "m"));
            var list = Arc.ListBlock();
            void Pick(string label, string value, Label tag = null)
            {
                bool on = fb == value;
                Arc.ListRow(list, label, on ? Arc.Badge("当前", "g") : tag, null,
                    Arc.Button(on ? "已选" : "改用", null, on ? Arc.ButtonKind.Off : Arc.ButtonKind.Gold, on ? (Action)null : () => { TerritoryFonts.Fallback = value; x.Refresh(); }));
            }
            Pick("隶书(本机的隶书，没有就用游戏字体)", TerritoryFonts.FallbackClerical);
            Pick("游戏字体：" + TerritoryFonts.Beiwei.Name, TerritoryFonts.Game);
            foreach (var (name, style) in TerritoryFonts.Traditional().Where(t => TerritoryFonts.FindShipped(t.name) == null).Take(8))
                Pick(TerritoryFonts.DisplayName(name), name, Arc.Badge(TerritoryFonts.StyleName(style), "m"));
            card.Add(list);
            card.Add(Arc.Verdict("主字体、篆书缺字或画不出来时，用这里选的字体补上"));
            Arc.GridAdd(grid, card);
            Arc.GridAdd(grid, SealCard(x));
            page.Add(grid);
            page.Add(Arc.Note("· 设置记在本机，换存档、重开游戏都沿用；内置字体：说文小篆(全字库，政府资料开放授权)、中山王篆与志莽行(OFL)"));
        }
    }
}
