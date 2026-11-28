using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Wikipedia-style Nation History Chronicle Window ("万国史馆"):
    //   - Top culture filter bar (全览 / 华夏 / 西方 / ...) + 简/繁 live script toggle
    //   - World index view (现存诸国 + 历代已亡王朝, sortable & searchable)
    //   - Dual-column Wikipedia article view (lead prose, clickable 2-column TOC with smooth scroll,
    //     infobox with flag/emblem + compact milestone map + facts, full-width Section 4 interactive
    //     territory change map with 建国/最大疆域/现在/灭亡前 + gain/loss diff, 6-column Emperor Table,
    //     collapsible flag history, and cross-article navigation stack).
    // Implements IHudWindow so it inherits title-bar dragging & collapse-to-draggable-pill!
    public sealed class NationWikiWindow : IHudWindow
    {
        const string TraditionalPref = "EmpireCraft.WikiTraditional";

        public VisualElement Root { get; }
        public bool CurrentIsLive => false; // Preserve reading scroll & expanded cards; manual/nav refresh.
        public bool IsCollapsed => floating != null && floating.IsCollapsed;
        public HudFloatingPanel Floating => floating;
        public bool IsTraditional => traditional;
        public int CurrentPolityId => currentPolityId;
        public int ActiveMilestoneIndex => activeMilestoneIndex;
        public bool DiffEnabled => diffEnabled;

        readonly Func<EmpireWorld> getWorld;
        readonly Action close;
        readonly Action<int> onFocusRealm;
        readonly Action<int> onOpenPerson;

        readonly VisualElement titleBar, scriptBtn, cultureBar, navStrip, contentHost, backToTocBtn;
        readonly Label titleLabel;
        readonly ScrollView mainScroll;
        HudFloatingPanel floating;

        readonly Stack<int> backStack = new Stack<int>();
        readonly Stack<int> forwardStack = new Stack<int>();
        readonly Dictionary<string, VisualElement> sectionAnchors = new Dictionary<string, VisualElement>();

        HistoricalMapView infoboxMap, sectionMap;
        VisualElement tocAnchorElement;
        IVisualElementScheduledItem scrollAnim, scrollRestoreAnim;

        bool traditional;
        string cultureFilter = "";
        string searchQuery = "";
        int indexSort; // 0 = peak provinces, 1 = population, 2 = duration, 3 = founding year
        int currentPolityId = -1; // -1 = World Index ("全览")
        int activeMilestoneIndex;
        bool diffEnabled;
        bool flagHistoryExpanded;
        readonly HashSet<int> expandedWars = new HashSet<int>();

        public NationWikiWindow(
            Func<EmpireWorld> getWorld,
            Action close,
            Action<int> onFocusRealm = null,
            Action<int> onOpenPerson = null)
        {
            this.getWorld = getWorld;
            this.close = close;
            this.onFocusRealm = onFocusRealm;
            this.onOpenPerson = onOpenPerson;
            traditional = PlayerPrefs.GetInt(TraditionalPref, 0) == 1;

            Root = new VisualElement();
            Root.AddToClassList("ec-frame");
            Root.AddToClassList("ec-win");
            Root.AddToClassList("ec-wiki-win");

            titleBar = new VisualElement { tooltip = "按住标题栏可拖动窗口" };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon("iconHistory"));
            titleLabel = Hud.Text(T("万国史馆"), "ec-win-title");
            titleBar.Add(titleLabel);
            titleBar.Add(Hud.Button("ec-win-back", null, "‹ 返回", NavigateBack));

            scriptBtn = Hud.Button("ec-win-script", null, traditional ? "繁體" : "简体", ToggleScript);
            scriptBtn.tooltip = "切换简体中文 / 繁體中文";
            titleBar.Add(scriptBtn);
            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", close));
            Root.Add(titleBar);

            cultureBar = new VisualElement();
            cultureBar.AddToClassList("ec-wiki-cbar");
            Root.Add(cultureBar);

            navStrip = new VisualElement();
            navStrip.AddToClassList("ec-wiki-nav");
            Root.Add(navStrip);

            mainScroll = new ScrollView(ScrollViewMode.Vertical);
            mainScroll.AddToClassList("ec-wiki-scroll");
            mainScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            mainScroll.verticalScroller.valueChanged += _ => UpdateBackToTocVisibility();

            contentHost = new VisualElement();
            contentHost.AddToClassList("ec-wiki-content");
            mainScroll.Add(contentHost);
            Root.Add(mainScroll);

            backToTocBtn = Hud.Button("ec-wiki-totoc", null, T("↑ 目录"), () => ScrollToElement(tocAnchorElement));
            backToTocBtn.AddToClassList("ec-hidden");
            Root.Add(backToTocBtn);
        }

        string T(string s) => ChineseScript.Format(s, traditional);

        public void SetTraditional(bool value)
        {
            if (traditional == value) return;
            traditional = value;
            PlayerPrefs.SetInt(TraditionalPref, traditional ? 1 : 0);
            Hud.SetText(scriptBtn, traditional ? "繁體" : "简体");
            titleLabel.text = T("万国史馆");
            Hud.SetText(backToTocBtn, T("↑ 目录"));
            Rebuild();
        }

        void ToggleScript() => SetTraditional(!traditional);

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            floating = new HudFloatingPanel(
                "nation_wiki",
                Root,
                container,
                titleBar,
                "iconHistory",
                T("万国史馆"),
                rightAligned: false,
                bottomAligned: false,
                dragOnPanelSurface: false,
                persist: false,
                onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed) => floating?.SetCollapsed(collapsed, save: false);

        public void Show(int page)
        {
            // page < 0 opens index; page >= 0 opens polityId directly.
            if (page < 0) OpenIndex();
            else OpenArticle(page, pushHistory: false);
        }

        public void Refresh() => Rebuild();

        public void OpenIndex(string culture = null)
        {
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();
            if (currentPolityId >= 0) backStack.Push(currentPolityId);
            forwardStack.Clear();
            currentPolityId = -1;
            if (culture != null) cultureFilter = culture;
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public void OpenArticle(int polityId, bool pushHistory = true)
        {
            if (polityId < 0) { OpenIndex(); return; }
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();
            if (pushHistory && currentPolityId != polityId)
            {
                backStack.Push(currentPolityId);
                forwardStack.Clear();
            }
            currentPolityId = polityId;
            activeMilestoneIndex = -1; // pick article default
            diffEnabled = false;
            flagHistoryExpanded = false;
            expandedWars.Clear();
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public void NavigateBack()
        {
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();
            if (backStack.Count == 0)
            {
                if (currentPolityId >= 0) { currentPolityId = -1; mainScroll.scrollOffset = Vector2.zero; Rebuild(); }
                else close?.Invoke();
                return;
            }
            forwardStack.Push(currentPolityId);
            currentPolityId = backStack.Pop();
            activeMilestoneIndex = -1;
            diffEnabled = false;
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public void NavigateForward()
        {
            if (forwardStack.Count == 0) return;
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();
            backStack.Push(currentPolityId);
            currentPolityId = forwardStack.Pop();
            activeMilestoneIndex = -1;
            diffEnabled = false;
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public bool JumpToChapter(string chapterId, bool immediate = false)
        {
            if (string.IsNullOrEmpty(chapterId) || !sectionAnchors.TryGetValue(chapterId, out var anchor) || anchor == null)
                return false;
            ScrollToElement(anchor, flash: true, immediate: immediate);
            return true;
        }

        public void SelectMilestone(int index)
        {
            var w = getWorld?.Invoke();
            if (w == null || currentPolityId < 0) return;
            var art = ChronicleCompiler.BuildArticle(w, currentPolityId, traditional);
            if (art == null || art.Milestones.Count == 0) return;
            activeMilestoneIndex = Mathf.Clamp(index, 0, art.Milestones.Count - 1);
            RebuildPreservingScroll();
        }

        public void SetDiffEnabled(bool enabled)
        {
            if (diffEnabled == enabled) return;
            diffEnabled = enabled;
            RebuildPreservingScroll();
        }

        public IReadOnlyCollection<string> RegisteredChapterIds => sectionAnchors.Keys;
        public float CurrentScrollY => mainScroll.scrollOffset.y;

        void RebuildPreservingScroll()
        {
            Vector2 pos = mainScroll.scrollOffset;
            scrollRestoreAnim?.Pause();
            Rebuild();
            scrollRestoreAnim = mainScroll.schedule.Execute(() =>
            {
                mainScroll.scrollOffset = pos;
                UpdateBackToTocVisibility();
            });
            scrollRestoreAnim.ExecuteLater(1);
        }

        void Rebuild()
        {
            DisposeMaps();
            cultureBar.Clear();
            navStrip.Clear();
            contentHost.Clear();
            sectionAnchors.Clear();
            tocAnchorElement = null;
            backToTocBtn.AddToClassList("ec-hidden");
            titleLabel.text = T("万国史馆");
            floating?.SetPillContent("iconHistory", T("万国史馆"));

            var w = getWorld?.Invoke();
            if (w == null)
            {
                contentHost.Add(Hud.Text(T("文明核心尚未就绪，请稍候。"), "ec-empty"));
                return;
            }

            var index = ChronicleCompiler.BuildWorldIndex(w, traditional);
            BuildCultureBar(index);

            if (currentPolityId < 0)
            {
                BuildIndexView(index);
                return;
            }

            var art = ChronicleCompiler.BuildArticle(w, currentPolityId, traditional);
            if (art == null)
            {
                currentPolityId = -1;
                BuildIndexView(index);
                return;
            }

            if (activeMilestoneIndex < 0 || activeMilestoneIndex >= art.Milestones.Count)
                activeMilestoneIndex = art.DefaultMilestoneIndex;

            BuildArticleView(w, art);
        }

        void BuildCultureBar(WikiIndexModel index)
        {
            foreach (var (key, label, count) in index.CultureTabs)
            {
                string k = key;
                bool active = currentPolityId < 0 && cultureFilter == k;
                var pill = new VisualElement();
                pill.AddToClassList("ec-click");
                pill.AddToClassList("ec-wiki-ctab");
                if (active) pill.AddToClassList("ec-active");
                pill.Add(Hud.Text(label, "ec-wiki-ctab-t"));
                if (count > 0) pill.Add(Hud.Text(count.ToString(), "ec-wiki-ctab-n"));
                pill.AddManipulator(new Clickable(() => OpenIndex(k)));
                cultureBar.Add(pill);
            }
        }

        // =====================================================================
        // World Index View ("全览")
        // =====================================================================
        void BuildIndexView(WikiIndexModel index)
        {
            // Navigation / Sort / Search strip
            var sortRow = new VisualElement();
            sortRow.AddToClassList("ec-wiki-nav-l");
            string[] sorts = { "按极盛疆域", "按人口", "按国祚", "按立国先后" };
            for (int i = 0; i < sorts.Length; i++)
            {
                int si = i;
                var chip = new VisualElement();
                chip.AddToClassList("ec-click");
                chip.AddToClassList("ec-wiki-chip");
                if (indexSort == si) chip.AddToClassList("ec-active");
                chip.Add(Hud.Text(T(sorts[i]), "ec-wiki-chip-t"));
                chip.AddManipulator(new Clickable(() => { indexSort = si; Rebuild(); }));
                sortRow.Add(chip);
            }
            navStrip.Add(sortRow);

            var search = new TextField { value = searchQuery };
            search.AddToClassList("ec-wiki-search");
            search.RegisterValueChangedCallback(e => { searchQuery = e.newValue ?? ""; Rebuild(); });
            navStrip.Add(Hud.Text(T("检索"), "ec-wiki-search-l"));
            navStrip.Add(search);

            IEnumerable<WikiIndexEntry> filtered = index.Entries;
            if (!string.IsNullOrEmpty(cultureFilter))
                filtered = filtered.Where(e => e.CultureKey == cultureFilter);
            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                string q = searchQuery.Trim();
                filtered = filtered.Where(e =>
                    (e.Name != null && e.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (e.CultureName != null && e.CultureName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (e.RulingClan != null && e.RulingClan.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
            }

            List<WikiIndexEntry> SortEntries(IEnumerable<WikiIndexEntry> src)
            {
                switch (indexSort)
                {
                    case 1: return src.OrderByDescending(e => Math.Max(e.CurrentPopulation, e.PeakPopulation)).ThenBy(e => e.PolityId).ToList();
                    case 2: return src.OrderByDescending(e => e.DurationYears).ThenByDescending(e => e.PeakProvinces).ToList();
                    case 3: return src.OrderBy(e => e.FoundedYear).ThenBy(e => e.PolityId).ToList();
                    default: return src.OrderByDescending(e => e.PeakProvinces).ThenByDescending(e => e.PeakPopulation).ToList();
                }
            }

            var living = SortEntries(filtered.Where(e => e.Alive));
            var fallen = SortEntries(filtered.Where(e => !e.Alive));

            var title = new Label(T(string.IsNullOrEmpty(cultureFilter) ? "万国史馆 · 全览" : cultureFilter + "诸国史馆"));
            title.AddToClassList("ec-wiki-h1");
            contentHost.Add(title);
            contentHost.Add(Hud.Text(T($"收录古今政权 {living.Count + fallen.Count} 朝（现存 {living.Count}，已亡 {fallen.Count}）。点击任意国家查阅维基式全史、皇帝年表与历史疆域变化图。"), "ec-wiki-sub"));

            if (living.Count == 0 && fallen.Count == 0)
            {
                contentHost.Add(Hud.Text(T("暂无符合条件的国家词条。"), "ec-empty"));
                return;
            }

            if (living.Count > 0)
            {
                contentHost.Add(MakeIndexHeading(T($"现存诸国（{living.Count}）")));
                contentHost.Add(MakeIndexGrid(living));
            }
            if (fallen.Count > 0)
            {
                contentHost.Add(MakeIndexHeading(T($"历代已亡王朝（{fallen.Count}）")));
                contentHost.Add(MakeIndexGrid(fallen));
            }
        }

        VisualElement MakeIndexHeading(string text)
        {
            var h = new Label(text);
            h.AddToClassList("ec-wiki-h2");
            return h;
        }

        VisualElement MakeIndexGrid(List<WikiIndexEntry> list)
        {
            var grid = new VisualElement();
            grid.AddToClassList("ec-wiki-igrid");
            foreach (var item in list)
            {
                int pid = item.PolityId;
                var card = new VisualElement();
                card.AddToClassList("ec-click");
                card.AddToClassList("ec-wiki-icard");
                if (!item.Alive) card.AddToClassList("ec-wiki-icard-dead");

                var top = new VisualElement { pickingMode = PickingMode.Ignore };
                top.AddToClassList("ec-wiki-icard-top");
                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.AddToClassList("ec-wiki-swatch");
                swatch.style.backgroundColor = Hud.Rgb(item.Color);
                top.Add(swatch);
                top.Add(Hud.Text(item.Name, "ec-wiki-icard-name"));
                var badge = Hud.Text(item.Alive ? T("现存") : T("已亡"), "ec-wiki-ibadge");
                badge.AddToClassList(item.Alive ? "ec-wiki-ibadge-live" : "ec-wiki-ibadge-dead");
                top.Add(badge);
                card.Add(top);

                card.Add(Hud.Text($"{item.CultureName} · {item.RegimeName} · {item.RulingClan}", "ec-wiki-icard-meta"));
                card.Add(Hud.Text(item.Lifespan, "ec-wiki-icard-meta"));
                string stat = item.Alive
                    ? T($"现 {item.CurrentProvinces} 省 · 极盛 {item.PeakProvinces} 省 · 人口 {FormatCompact(item.CurrentPopulation)}")
                    : T($"极盛 {item.PeakProvinces} 省 · 峰值人口 {FormatCompact(item.PeakPopulation)}");
                card.Add(Hud.Text(stat, "ec-wiki-icard-stat"));

                card.AddManipulator(new Clickable(() => OpenArticle(pid)));
                grid.Add(card);
            }
            return grid;
        }

        // =====================================================================
        // Wikipedia Article View (Screenshots 1, 2, 3)
        // =====================================================================
        void BuildArticleView(EmpireWorld w, WikiArticleModel art)
        {
            // Breadcrumb & browser-like history controls
            var left = new VisualElement(); left.AddToClassList("ec-wiki-nav-l");
            var crumb = new VisualElement(); crumb.AddToClassList("ec-click"); crumb.AddToClassList("ec-wiki-crumb");
            crumb.Add(Hud.Text(T("‹ 全览"), "ec-wiki-crumb-t"));
            crumb.AddManipulator(new Clickable(() => OpenIndex("")));
            left.Add(crumb);

            if (backStack.Count > 0)
            {
                var bk = new VisualElement(); bk.AddToClassList("ec-click"); bk.AddToClassList("ec-wiki-crumb");
                bk.Add(Hud.Text(T("‹ 上一篇"), "ec-wiki-crumb-t"));
                bk.AddManipulator(new Clickable(NavigateBack));
                left.Add(bk);
            }
            if (forwardStack.Count > 0)
            {
                var fw = new VisualElement(); fw.AddToClassList("ec-click"); fw.AddToClassList("ec-wiki-crumb");
                fw.Add(Hud.Text(T("下一篇 ›"), "ec-wiki-crumb-t"));
                fw.AddManipulator(new Clickable(NavigateForward));
                left.Add(fw);
            }
            navStrip.Add(left);

            if (art.Alive && art.RealmId >= 0 && onFocusRealm != null)
            {
                int rid = art.RealmId;
                var locBtn = new VisualElement(); locBtn.AddToClassList("ec-click"); locBtn.AddToClassList("ec-wiki-chip");
                locBtn.Add(Hud.Text(T("定位疆域"), "ec-wiki-chip-t"));
                locBtn.AddManipulator(new Clickable(() => onFocusRealm(rid)));
                navStrip.Add(locBtn);
            }

            // Title & Subtitle
            var h1 = new Label(art.Title);
            h1.AddToClassList("ec-wiki-h1");
            contentHost.Add(h1);
            contentHost.Add(Hud.Text(art.Subtitle, "ec-wiki-sub"));

            // Predecessor / Successor Strip (Screenshot 1)
            if (art.Predecessor != null || art.Successor != null)
            {
                var succBar = new VisualElement();
                succBar.AddToClassList("ec-wiki-succ");
                if (art.Predecessor != null)
                {
                    int preId = art.Predecessor.PolityId;
                    var pre = new VisualElement(); pre.AddToClassList("ec-click"); pre.AddToClassList("ec-wiki-succ-item");
                    pre.Add(Hud.Text(T("‹ 前身：") + art.Predecessor.Label, "ec-wiki-succ-link"));
                    pre.AddManipulator(new Clickable(() => OpenArticle(preId)));
                    succBar.Add(pre);
                }
                var spacer = new VisualElement { pickingMode = PickingMode.Ignore };
                spacer.style.flexGrow = 1;
                succBar.Add(spacer);
                if (art.Successor != null)
                {
                    int sucId = art.Successor.PolityId;
                    var suc = new VisualElement(); suc.AddToClassList("ec-click"); suc.AddToClassList("ec-wiki-succ-item");
                    suc.Add(Hud.Text(T("后继：") + art.Successor.Label + " ›", "ec-wiki-succ-link"));
                    suc.AddManipulator(new Clickable(() => OpenArticle(sucId)));
                    succBar.Add(suc);
                }
                contentHost.Add(succBar);
            }

            // Top Two-Column Wikipedia Area: Left (Lead + TOC + Ch 1–3) | Right (Infobox)
            var topRow = new VisualElement();
            topRow.AddToClassList("ec-wiki-top");
            var leftCol = new VisualElement();
            leftCol.AddToClassList("ec-wiki-maincol");
            var rightCol = new VisualElement();
            rightCol.AddToClassList("ec-wiki-infocol");

            // Lead Paragraphs
            foreach (var para in art.LeadParagraphs)
                leftCol.Add(Hud.Text(para, "ec-wiki-p"));

            // Clickable 2-Column Table of Contents (TOC)
            var toc = BuildTocBox(art);
            tocAnchorElement = toc;
            leftCol.Add(toc);

            // Ch 1..3 stay in left column beside Infobox (just like Screenshot 1!)
            for (int i = 0; i < art.Sections.Count && i < 3; i++)
                leftCol.Add(BuildSectionElement(w, art, art.Sections[i]));

            // Right Infobox
            rightCol.Add(BuildInfobox(w, art));

            topRow.Add(leftCol);
            topRow.Add(rightCol);
            contentHost.Add(topRow);

            // Full-Width Sections Ch 4..13 (Large Territory Change Map + Politics..Emperor Table + See Also!)
            for (int i = 3; i < art.Sections.Count; i++)
                contentHost.Add(BuildSectionElement(w, art, art.Sections[i]));
        }

        VisualElement BuildTocBox(WikiArticleModel art)
        {
            var box = new VisualElement { name = "ecWikiToc" };
            box.AddToClassList("ec-wiki-toc");
            box.Add(Hud.Text(T("目录"), "ec-wiki-toc-title"));

            var cols = new VisualElement();
            cols.AddToClassList("ec-wiki-toc-cols");
            var c1 = new VisualElement(); c1.AddToClassList("ec-wiki-toc-col");
            var c2 = new VisualElement(); c2.AddToClassList("ec-wiki-toc-col");

            int split = (art.Sections.Count + 1) / 2;
            for (int i = 0; i < art.Sections.Count; i++)
            {
                var sec = art.Sections[i];
                string targetId = sec.Id;
                var link = new VisualElement { name = "ecWikiToc_" + targetId };
                link.AddToClassList("ec-click");
                link.AddToClassList("ec-wiki-toc-item");
                link.Add(Hud.Text($"{sec.Number}. {sec.Title}", "ec-wiki-toc-link"));
                link.AddManipulator(new Clickable(() => JumpToChapter(targetId)));
                if (i < split) c1.Add(link); else c2.Add(link);
            }
            cols.Add(c1);
            cols.Add(c2);
            box.Add(cols);
            return box;
        }

        // =====================================================================
        // Right Infobox (Flag + Emblem + Compact Territory Map + Facts)
        // =====================================================================
        VisualElement BuildInfobox(EmpireWorld w, WikiArticleModel art)
        {
            var box = new VisualElement { name = "ecWikiInfobox" };
            box.AddToClassList("ec-wiki-infobox");

            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("ec-wiki-ib-head");
            head.Add(Hud.Text(art.Title, "ec-wiki-ib-title"));
            box.Add(head);

            // Flag & Imperial/Royal Seal Emblem Row
            var emblems = new VisualElement();
            emblems.AddToClassList("ec-wiki-emblems");
            emblems.Add(BuildFlagBadge(art));
            emblems.Add(BuildSealBadge(art));
            box.Add(emblems);

            // Compact Territory Snapshot Map + Milestone Buttons
            if (art.Milestones.Count > 0)
            {
                box.Add(BuildMilestoneTabs(art, includeDiffToggle: false));

                var activeTab = art.Milestones[activeMilestoneIndex];
                infoboxMap = new HistoricalMapView(w.Width, w.Height, 292, 146, 2, interactivePanZoom: false);
                infoboxMap.SetSnapshot(activeTab.Snapshot, null, traditional);
                infoboxMap.OnMapClick = () => JumpToChapter("territory");
                infoboxMap.OnPickPolity = pid =>
                {
                    if (pid == art.PolityId) JumpToChapter("territory");
                    else OpenArticle(pid);
                };
                box.Add(infoboxMap.Root);
                box.Add(BuildMapLegend(compact: true, showDiff: false));
                box.Add(Hud.Text(activeTab.Caption, "ec-wiki-mapcap"));
            }

            // Key-Value Fact Table
            var table = new VisualElement();
            table.AddToClassList("ec-wiki-facts");
            for (int i = 0; i < art.InfoboxFacts.Count; i++)
            {
                var f = art.InfoboxFacts[i];
                var row = new VisualElement();
                row.AddToClassList("ec-wiki-frow");
                if (i % 2 == 1) row.AddToClassList("ec-alt");
                row.Add(Hud.Text(f.Key, "ec-wiki-fkey"));
                if (f.LinkPersonId >= 0 && onOpenPerson != null)
                {
                    int pid = f.LinkPersonId;
                    var link = new VisualElement(); link.AddToClassList("ec-click");
                    link.Add(Hud.Text(f.Value, "ec-wiki-fval-link"));
                    link.AddManipulator(new Clickable(() => onOpenPerson(pid)));
                    row.Add(link);
                }
                else
                {
                    row.Add(Hud.Text(f.Value, "ec-wiki-fval"));
                }
                table.Add(row);
            }
            box.Add(table);
            return box;
        }

        VisualElement BuildFlagBadge(WikiArticleModel art)
        {
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.AddToClassList("ec-wiki-emblem");
            var flag = new VisualElement { pickingMode = PickingMode.Ignore };
            flag.AddToClassList("ec-wiki-flag");
            flag.style.backgroundColor = Hud.Rgb(art.Color);
            string glyph = art.Title.Length > 0 ? art.Title.Substring(0, Math.Min(2, art.Title.Length)) : "国";
            flag.Add(Hud.Text(glyph, "ec-wiki-flag-glyph"));
            wrap.Add(flag);
            wrap.Add(Hud.Text(T("国旗"), "ec-wiki-emblem-cap"));
            return wrap;
        }

        VisualElement BuildSealBadge(WikiArticleModel art)
        {
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.AddToClassList("ec-wiki-emblem");
            var seal = new VisualElement { pickingMode = PickingMode.Ignore };
            seal.AddToClassList("ec-wiki-seal");
            string title = art.Title ?? "";
            string first = title.Length > 0 ? title.Substring(0, 1) : "国";
            string sealText;
            if (title.Length <= 2 || title.EndsWith("朝", StringComparison.Ordinal))
                sealText = $"{first}朝\n之宝";
            else
                sealText = $"{title.Substring(0, Math.Min(2, title.Length))}\n国玺";
            seal.Add(Hud.Text(T(sealText), "ec-wiki-seal-text"));
            wrap.Add(seal);
            wrap.Add(Hud.Text(T("国徽"), "ec-wiki-emblem-cap"));
            return wrap;
        }

        VisualElement BuildMilestoneTabs(WikiArticleModel art, bool includeDiffToggle)
        {
            var row = new VisualElement();
            row.AddToClassList("ec-wiki-mtabs");
            for (int i = 0; i < art.Milestones.Count; i++)
            {
                int idx = i;
                var m = art.Milestones[i];
                var btn = new VisualElement { name = (includeDiffToggle ? "ecWikiBigTab_" : "ecWikiMiniTab_") + m.Key };
                btn.AddToClassList("ec-click");
                btn.AddToClassList("ec-wiki-mtab");
                if (i == activeMilestoneIndex) btn.AddToClassList("ec-active");
                btn.Add(Hud.Text(m.Label, "ec-wiki-mtab-t"));
                btn.AddManipulator(new Clickable(() => SelectMilestone(idx)));
                row.Add(btn);
            }
            if (includeDiffToggle && art.Milestones.Count >= 2)
            {
                var diffBtn = new VisualElement { name = "ecWikiDiffBtn", tooltip = T("叠加显示相对首个里程碑的新拓领土（青绿）与丧失领土（暗红斜线）") };
                diffBtn.AddToClassList("ec-click");
                diffBtn.AddToClassList("ec-wiki-mtab");
                diffBtn.AddToClassList("ec-wiki-mtab-diff");
                if (diffEnabled) diffBtn.AddToClassList("ec-active");
                diffBtn.Add(Hud.Text(T("对比增减"), "ec-wiki-mtab-t"));
                diffBtn.AddManipulator(new Clickable(() => SetDiffEnabled(!diffEnabled)));
                row.Add(diffBtn);

                var resetBtn = new VisualElement { tooltip = T("重置地图缩放与视野") };
                resetBtn.AddToClassList("ec-click");
                resetBtn.AddToClassList("ec-wiki-mtab");
                resetBtn.Add(Hud.Text(T("复位"), "ec-wiki-mtab-t"));
                resetBtn.AddManipulator(new Clickable(() => { sectionMap?.ResetView(); sectionMap?.Redraw(); }));
                row.Add(resetBtn);
            }
            return row;
        }

        VisualElement BuildMapLegend(bool compact, bool showDiff)
        {
            var leg = new VisualElement { pickingMode = PickingMode.Ignore };
            leg.AddToClassList("ec-wiki-mleg");
            void AddSwatch(Color32 col, string label, bool hatched = false)
            {
                var it = new VisualElement { pickingMode = PickingMode.Ignore };
                it.AddToClassList("ec-wiki-mleg-i");
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.AddToClassList("ec-wiki-mleg-sw");
                box.style.backgroundColor = (Color)col;
                if (hatched) box.AddToClassList("ec-wiki-mleg-hatch");
                it.Add(box);
                it.Add(Hud.Text(T(label), "ec-wiki-mleg-t"));
                leg.Add(it);
            }
            AddSwatch(new Color32(43, 114, 67, 255), "朝廷直辖的本土");
            AddSwatch(new Color32(77, 160, 91, 255), "王朝其他领土");
            AddSwatch(new Color32(215, 189, 122, 255), "封国·藩镇·都护府");
            AddSwatch(new Color32(204, 62, 58, 255), "帝国边界");
            AddSwatch(new Color32(74, 146, 108, 255), "朝贡国·其他附庸（在边界外）", hatched: true);

            var star = new VisualElement { pickingMode = PickingMode.Ignore };
            star.AddToClassList("ec-wiki-mleg-i");
            star.Add(Hud.Text("★ ", "ec-wiki-mleg-star"));
            star.Add(Hud.Text(T("都城 · 灰色深浅是邻国"), "ec-wiki-mleg-t"));
            leg.Add(star);

            if (showDiff)
            {
                AddSwatch(new Color32(62, 212, 160, 255), "新拓领土");
                AddSwatch(new Color32(168, 66, 66, 255), "丧失领土", hatched: true);
            }
            return leg;
        }

        // =====================================================================
        // Individual Wikipedia Sections (Chapters 1..13)
        // =====================================================================
        VisualElement BuildSectionElement(EmpireWorld w, WikiArticleModel art, WikiSection sec)
        {
            var wrap = new VisualElement { name = "ecWikiSec_" + sec.Id };
            wrap.AddToClassList("ec-wiki-sec");

            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("ec-wiki-h2-row");
            var h2 = new Label(sec.Title);
            h2.AddToClassList("ec-wiki-h2");
            head.Add(h2);
            wrap.Add(head);
            sectionAnchors[sec.Id] = wrap;

            // Section 4: Large Interactive Territory Change Map (Screenshot 2)
            if (sec.HasTerritoryMap)
            {
                if (art.Milestones.Count > 0)
                {
                    wrap.Add(BuildMilestoneTabs(art, includeDiffToggle: true));
                    var activeTab = art.Milestones[activeMilestoneIndex];
                    TerritorySnapshot compareSnap = null;
                    if (diffEnabled && art.Milestones.Count >= 2)
                    {
                        int baseIdx = activeMilestoneIndex == 0 ? art.Milestones.Count - 1 : 0;
                        compareSnap = art.Milestones[baseIdx].Snapshot;
                    }
                    sectionMap = new HistoricalMapView(w.Width, w.Height, 920, 350, 2, interactivePanZoom: true);
                    sectionMap.SetSnapshot(activeTab.Snapshot, compareSnap, traditional);
                    sectionMap.OnPickPolity = pid => { if (pid >= 0 && pid != art.PolityId) OpenArticle(pid); };
                    wrap.Add(sectionMap.Root);
                    wrap.Add(BuildMapLegend(compact: false, showDiff: diffEnabled && compareSnap != null));
                    wrap.Add(Hud.Text(activeTab.Caption, "ec-wiki-mapcap"));
                }
                else
                {
                    wrap.Add(Hud.Text(T("暂无可用的历史疆域快照。"), "ec-wiki-p"));
                }
                wrap.Add(Hud.Text(art.TerritorySummary, "ec-wiki-p"));
                return wrap;
            }

            // Section 1: Historical Era Blocks
            foreach (var era in sec.Eras)
            {
                var eh = new VisualElement(); eh.AddToClassList("ec-wiki-era-hd");
                eh.Add(Hud.Text(era.Heading, "ec-wiki-era-title"));
                eh.Add(Hud.Text(era.Years, "ec-wiki-era-years"));
                wrap.Add(eh);
                if (!string.IsNullOrEmpty(era.Summary)) wrap.Add(Hud.Text(era.Summary, "ec-wiki-p"));
                foreach (var line in era.Lines)
                {
                    var row = new VisualElement();
                    row.AddToClassList("ec-wiki-bullet");
                    row.Add(Hud.Text(line.Text, "ec-wiki-bullet-t"));
                    if (line.LinkPolityId >= 0 && line.LinkPolityId != art.PolityId)
                    {
                        int targetPid = line.LinkPolityId;
                        row.AddToClassList("ec-click");
                        row.AddManipulator(new Clickable(() => OpenArticle(targetPid)));
                    }
                    wrap.Add(row);
                }
            }

            // Plain Paragraphs
            foreach (var para in sec.Paragraphs)
                wrap.Add(Hud.Text(para, "ec-wiki-p"));

            // Bullet Items (Disasters, Diplomacy)
            foreach (var b in sec.BulletItems)
            {
                var row = new VisualElement();
                row.AddToClassList("ec-wiki-bullet");
                row.Add(Hud.Text(b, "ec-wiki-bullet-t"));
                wrap.Add(row);
            }

            // Section 3: Wars (with clickable enemy + expandable 看战争记录 ›)
            foreach (var war in sec.Wars)
            {
                var card = new VisualElement();
                card.AddToClassList("ec-wiki-war");
                var line1 = new VisualElement();
                line1.AddToClassList("ec-wiki-war-top");
                line1.Add(Hud.Text($"{war.Title}（{war.Years}）：", "ec-wiki-war-title"));
                if (war.EnemyPolityId >= 0 && war.EnemyPolityId != art.PolityId)
                {
                    int ep = war.EnemyPolityId;
                    var el = new VisualElement(); el.AddToClassList("ec-click");
                    el.Add(Hud.Text(war.EnemyName, "ec-wiki-dotted-link"));
                    el.AddManipulator(new Clickable(() => OpenArticle(ep)));
                    line1.Add(el);
                }
                card.Add(line1);
                card.Add(Hud.Text(war.ResultSummary, "ec-wiki-war-body"));

                int wid = war.WarId;
                bool expanded = expandedWars.Contains(wid);
                var more = new VisualElement(); more.AddToClassList("ec-click"); more.AddToClassList("ec-wiki-more");
                more.Add(Hud.Text(expanded ? T("收起战争记录 ▴") : T("看战争记录 ›"), "ec-wiki-more-t"));
                more.AddManipulator(new Clickable(() =>
                {
                    if (!expandedWars.Add(wid)) expandedWars.Remove(wid);
                    RebuildPreservingScroll();
                }));
                card.Add(more);
                if (expanded) card.Add(Hud.Text(war.DetailText, "ec-wiki-war-detail"));
                wrap.Add(card);
            }

            // Key-Value Tables (Polity, Military, Population, Economy, Culture)
            if (sec.TableRows.Count > 0)
            {
                var tbl = new VisualElement();
                tbl.AddToClassList("ec-wiki-tbl");
                for (int i = 0; i < sec.TableRows.Count; i++)
                {
                    var r = new VisualElement(); r.AddToClassList("ec-wiki-frow");
                    if (i % 2 == 1) r.AddToClassList("ec-alt");
                    r.Add(Hud.Text(sec.TableRows[i].Key, "ec-wiki-fkey"));
                    r.Add(Hud.Text(sec.TableRows[i].Value, "ec-wiki-fval"));
                    tbl.Add(r);
                }
                wrap.Add(tbl);
            }

            // Population Mini Bar Chart (Section 8)
            if (sec.PopSeries.Count >= 2)
            {
                var chart = new VisualElement();
                chart.AddToClassList("ec-wiki-popchart");
                int maxPop = Math.Max(1, sec.PopSeries.Max(pt => pt.Population));
                int step = Math.Max(1, sec.PopSeries.Count / 16);
                for (int i = 0; i < sec.PopSeries.Count; i += step)
                {
                    var pt = sec.PopSeries[i];
                    var barWrap = new VisualElement { tooltip = T($"第 {w.StartYear + pt.Month / 12} 年 · {pt.Population:N0} 人 · {pt.Cities} 省") };
                    barWrap.AddToClassList("ec-wiki-popbar-col");
                    var bar = new VisualElement { pickingMode = PickingMode.Ignore };
                    bar.AddToClassList("ec-wiki-popbar");
                    bar.style.height = Length.Percent(Mathf.Clamp((float)pt.Population / maxPop * 100f, 6f, 100f));
                    barWrap.Add(bar);
                    chart.Add(barWrap);
                }
                wrap.Add(chart);
            }

            // Section 11: Collapsible Flag History ("▸ 国旗变迁", Screenshot 3 top!)
            if (sec.FlagChanges.Count > 0)
            {
                var toggle = new VisualElement(); toggle.AddToClassList("ec-click"); toggle.AddToClassList("ec-wiki-fold");
                toggle.Add(Hud.Text((flagHistoryExpanded ? "▾ " : "▸ ") + T("国旗变迁") + $"（{sec.FlagChanges.Count}）", "ec-wiki-fold-t"));
                toggle.AddManipulator(new Clickable(() => { flagHistoryExpanded = !flagHistoryExpanded; RebuildPreservingScroll(); }));
                wrap.Add(toggle);
                if (flagHistoryExpanded)
                {
                    var row = new VisualElement(); row.AddToClassList("ec-wiki-flags-row");
                    foreach (var fc in sec.FlagChanges)
                    {
                        var item = new VisualElement(); item.AddToClassList("ec-wiki-flag-hist");
                        var sw = new VisualElement(); sw.AddToClassList("ec-wiki-flag-sm");
                        sw.style.backgroundColor = Hud.Rgb(fc.Color);
                        item.Add(sw);
                        item.Add(Hud.Text(T($"第 {w.StartYear + fc.Month / 12} 年 · {fc.Note}"), "ec-wiki-flag-hist-t"));
                        row.Add(item);
                    }
                    wrap.Add(row);
                }
            }

            // Section 12: 6-Column Emperor / Monarch Chronicle Table (exact match to Screenshot 3!)
            if (sec.EmperorRows.Count > 0)
                wrap.Add(BuildEmperorTable(sec.EmperorRows));

            // Section 6 / 13: Cross-link Chips
            if (sec.Links.Count > 0)
            {
                var chips = new VisualElement(); chips.AddToClassList("ec-wiki-links");
                foreach (var lk in sec.Links)
                {
                    int targetPid = lk.PolityId;
                    var c = new VisualElement();
                    c.AddToClassList("ec-wiki-linkchip");
                    if (targetPid >= 0) { c.AddToClassList("ec-click"); c.AddManipulator(new Clickable(() => OpenArticle(targetPid))); }
                    if (lk.Color != 0)
                    {
                        var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                        dot.AddToClassList("ec-wiki-swatch-sm");
                        dot.style.backgroundColor = Hud.Rgb(lk.Color);
                        c.Add(dot);
                    }
                    c.Add(Hud.Text(lk.Label, "ec-wiki-linkchip-t"));
                    if (!string.IsNullOrEmpty(lk.Sub)) c.Add(Hud.Text(" · " + lk.Sub, "ec-wiki-linkchip-sub"));
                    chips.Add(c);
                }
                wrap.Add(chips);
            }

            return wrap;
        }

        VisualElement BuildEmperorTable(List<WikiEmperorRow> rows)
        {
            var table = new VisualElement { name = "ecWikiEmperorTable" };
            table.AddToClassList("ec-wiki-etbl");

            var hd = new VisualElement { pickingMode = PickingMode.Ignore };
            hd.AddToClassList("ec-wiki-erow");
            hd.AddToClassList("ec-wiki-ehd");
            hd.Add(Hud.Text("#", "ec-wiki-ec-num"));
            hd.Add(Hud.Text(T("皇帝"), "ec-wiki-ec-name"));
            hd.Add(Hud.Text(T("在位"), "ec-wiki-ec-reign"));
            hd.Add(Hud.Text(T("年"), "ec-wiki-ec-yrs"));
            hd.Add(Hud.Text(T("即位"), "ec-wiki-ec-acc"));
            hd.Add(Hud.Text(T("结局"), "ec-wiki-ec-end"));
            table.Add(hd);

            foreach (var r in rows)
            {
                var row = new VisualElement();
                row.AddToClassList("ec-wiki-erow");
                row.Add(Hud.Text(r.Order.ToString(), "ec-wiki-ec-num"));

                var nameCell = new VisualElement(); nameCell.AddToClassList("ec-wiki-ec-name");
                var nameLabel = Hud.Text(r.DisplayName, r.PersonId >= 0 && onOpenPerson != null ? "ec-wiki-dotted-link" : "ec-wiki-ename");
                if (r.PersonId >= 0 && onOpenPerson != null)
                {
                    int pid = r.PersonId;
                    nameCell.AddToClassList("ec-click");
                    nameCell.AddManipulator(new Clickable(() => onOpenPerson(pid)));
                }
                nameCell.Add(nameLabel);
                if (!string.IsNullOrEmpty(r.EraNote)) nameCell.Add(Hud.Text(r.EraNote, "ec-wiki-esub"));
                row.Add(nameCell);

                row.Add(Hud.Text(r.ReignYears, "ec-wiki-ec-reign"));
                row.Add(Hud.Text(r.DurationYears.ToString(), "ec-wiki-ec-yrs"));

                var accCell = new VisualElement { pickingMode = PickingMode.Ignore };
                accCell.AddToClassList("ec-wiki-ec-acc");
                var accMain = Hud.Text(r.AccessionKind, "ec-wiki-ecell-main");
                if (r.IsAbnormalAccession) accMain.AddToClassList("ec-wiki-abnormal");
                accCell.Add(accMain);
                if (!string.IsNullOrEmpty(r.AccessionAge)) accCell.Add(Hud.Text(r.AccessionAge, "ec-wiki-esub"));
                row.Add(accCell);

                var endCell = new VisualElement { pickingMode = PickingMode.Ignore };
                endCell.AddToClassList("ec-wiki-ec-end");
                endCell.Add(Hud.Text(r.EndKind, "ec-wiki-ecell-main"));
                if (!string.IsNullOrEmpty(r.EndAge)) endCell.Add(Hud.Text(r.EndAge, "ec-wiki-esub"));
                row.Add(endCell);

                table.Add(row);
            }
            return table;
        }

        // =====================================================================
        // Smooth Anchor Scrolling & Flash Highlight
        // =====================================================================
        void ScrollToElement(VisualElement target, bool flash = false, bool immediate = false)
        {
            if (target == null) return;
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();

            float contentY = mainScroll.contentContainer.worldBound.y;
            float targetTop = target.worldBound.y - contentY - 12f;
            float maxScroll = Mathf.Max(0f, mainScroll.contentContainer.layout.height - mainScroll.contentViewport.layout.height);
            float dest = Mathf.Clamp(targetTop, 0f, maxScroll);
            float start = mainScroll.scrollOffset.y;

            if (immediate || Mathf.Abs(dest - start) < 2f || !Application.isPlaying)
            {
                mainScroll.scrollOffset = new Vector2(0f, dest);
                UpdateBackToTocVisibility();
            }
            else
            {
                float startedAt = Time.realtimeSinceStartup;
                const float duration = 0.18f;
                scrollAnim = mainScroll.schedule.Execute(() =>
                {
                    float u = Mathf.Clamp01((Time.realtimeSinceStartup - startedAt) / duration);
                    float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                    mainScroll.scrollOffset = new Vector2(0f, Mathf.Lerp(start, dest, ease));
                    UpdateBackToTocVisibility();
                    if (u >= 1f) scrollAnim?.Pause();
                }).Every(16);
            }

            if (flash)
            {
                target.AddToClassList("ec-wiki-flash");
                target.schedule.Execute(() => target.RemoveFromClassList("ec-wiki-flash")).ExecuteLater(650);
            }
        }

        void UpdateBackToTocVisibility()
        {
            if (tocAnchorElement == null || currentPolityId < 0) { backToTocBtn.AddToClassList("ec-hidden"); return; }
            bool show = mainScroll.scrollOffset.y > 260f;
            backToTocBtn.EnableInClassList("ec-hidden", !show);
        }

        static string FormatCompact(int count)
        {
            if (count >= 10000) return (count / 10000.0).ToString("0.#") + "万";
            return count.ToString("N0");
        }

        public void Dispose()
        {
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();
            DisposeMaps();
        }

        void DisposeMaps()
        {
            infoboxMap?.Dispose(); infoboxMap = null;
            sectionMap?.Dispose(); sectionMap = null;
        }
    }
}
