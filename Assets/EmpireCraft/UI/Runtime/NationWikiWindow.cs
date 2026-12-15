using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Wikipedia-style Nation History Chronicle Window ("万国史馆"):
    //   - Strictly follows docs/design/ui-style.md (漆器朱 pixel style):
    //       * Hard pixel edges (zero border-radius), Lacquer nine-slice frames/buttons/badges/banners/wells,
    //       * Fusion Pixel 12/16/24 bitmap hierarchy, 4/8/12 spacing grid, single-level frames,
    //       * 220px sticky left rail (Arc.IdCard + culture menu / live scroll-spy 13-chapter TOC),
    //       * PageHead + KpiRow + equal 2-col Arc.Grid cards + right-aligned numbers + orange Verdicts.
    //   - History chapter records chronologically by "君主时期 - 第 X 年" (and "第 X 年" when monarchless),
    //     with collapsible monarch blocks, category filter chips, and jump-from-Emperor-Table support.
    //   - Interactive historical territory map (建国 / 最大疆域 / 现在 / 灭亡前) with in-place switching,
    //     ▶ timelapse playback, 对比增减 gain/loss diff, +/-/reset zoom, hover info bar, and click-to-jump.
    //   - Live Simplified / Traditional Chinese toggle (简体 / 繁體) + draggable/collapsible IHudWindow!
    public sealed class NationWikiWindow : IHudWindow
    {
        const string TraditionalPref = "EmpireCraft.WikiTraditional";

        public VisualElement Root { get; }
        public bool CurrentIsLive => false;
        public bool IsCollapsed => floating != null && floating.IsCollapsed;
        public HudFloatingPanel Floating => floating;
        public bool IsTraditional => traditional;
        public int CurrentPolityId => currentPolityId;
        public int ActiveMilestoneIndex => activeMilestoneIndex;
        public bool DiffEnabled => diffEnabled;
        public bool IsPlayingTimelapse => timelapseAnim != null;
        public string ActiveChapterId => activeChapterId;
        public IReadOnlyCollection<string> RegisteredChapterIds => sectionAnchors.Keys;
        public float CurrentScrollY => mainScroll.scrollOffset.y;

        readonly Func<EmpireWorld> getWorld;
        readonly Action close;
        readonly Action<int> onFocusRealm;
        readonly Action<int> onOpenPerson;

        readonly VisualElement titleBar, backBtn, fwdBtn, scriptBtn, backToTocBtn;
        readonly Label titleLabel;
        readonly ScrollView railScroll, mainScroll;
        readonly VisualElement railHost, contentHost;
        HudFloatingPanel floating;

        readonly Stack<int> backStack = new Stack<int>();
        readonly Stack<int> forwardStack = new Stack<int>();
        readonly Dictionary<string, VisualElement> sectionAnchors = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, VisualElement> railTocItems = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, VisualElement> periodAnchors = new Dictionary<string, VisualElement>();
        readonly List<string> sectionOrder = new List<string>();

        // Live in-place territory map bindings (so milestone/diff/timelapse never rebuilds the article!)
        WikiArticleModel activeArticle;
        HistoricalMapView infoboxMap, sectionMap;
        readonly List<VisualElement> miniMilestoneChips = new List<VisualElement>();
        readonly List<VisualElement> bigMilestoneChips = new List<VisualElement>();
        VisualElement bigDiffChip, bigPlayChip, bigLegendHost;
        Label miniCaptionLabel, bigCaptionLabel;
        string bigBaseCaption = "";

        VisualElement tocAnchorElement;
        IVisualElementScheduledItem scrollAnim, scrollRestoreAnim, timelapseAnim;

        bool traditional;
        string cultureFilter = "";
        int statusFilter; // 0 = all, 1 = living, 2 = fallen
        string searchQuery = "";
        int indexSort; // 0 = peak provinces, 1 = population, 2 = duration, 3 = founding year
        int currentPolityId = -1; // -1 = World Index ("全览")
        int activeMilestoneIndex;
        bool diffEnabled;
        bool flagHistoryExpanded;
        string historyFilter = ""; // "" = all, "war", "territory", "ruler", "disaster"
        string activeChapterId = "history";
        bool suppressScrollSpy;
        float pinScrollSpyUntil;
        readonly HashSet<string> collapsedPeriods = new HashSet<string>();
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

            titleBar = new VisualElement { tooltip = T("按住标题栏可拖动窗口") };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon("iconHistory"));
            titleLabel = Hud.Text(T("万国史馆"), "ec-win-title");
            titleBar.Add(titleLabel);

            backBtn = Hud.Button("ec-win-back", null, T("‹ 返回"), NavigateBack);
            titleBar.Add(backBtn);
            fwdBtn = Hud.Button("ec-win-fwd", null, T("前进 ›"), NavigateForward);
            titleBar.Add(fwdBtn);

            scriptBtn = Hud.Button("ec-win-script", null, traditional ? "繁體" : "简体", ToggleScript);
            scriptBtn.tooltip = "切换简体中文 / 繁體中文";
            titleBar.Add(scriptBtn);
            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", close));
            Root.Add(titleBar);

            var body = new VisualElement();
            body.AddToClassList("ec-win-body");

            railScroll = new ScrollView(ScrollViewMode.Vertical);
            railScroll.AddToClassList("ec-wiki-rail");
            railScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            railHost = new VisualElement();
            railScroll.Add(railHost);

            mainScroll = new ScrollView(ScrollViewMode.Vertical);
            mainScroll.AddToClassList("ec-wiki-main");
            mainScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            mainScroll.verticalScroller.valueChanged += _ => OnMainScrolled();

            contentHost = new VisualElement();
            contentHost.AddToClassList("ec-wiki-content");
            mainScroll.Add(contentHost);

            body.Add(railScroll);
            body.Add(mainScroll);
            Root.Add(body);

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
            Hud.SetText(backBtn, T("‹ 返回"));
            Hud.SetText(fwdBtn, T("前进 ›"));
            titleLabel.text = T("万国史馆");
            Hud.SetText(backToTocBtn, T("↑ 目录"));
            RebuildPreservingScroll();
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

        public void SetCollapsed(bool collapsed)
        {
            if (collapsed) StopTimelapse();
            floating?.SetCollapsed(collapsed, save: false);
        }

        public void Show(int page)
        {
            if (page < 0) OpenIndex();
            else OpenArticle(page, pushHistory: false);
        }

        public void Refresh() => Rebuild();

        public void OpenIndex(string culture = null)
        {
            StopAllAnimations();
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
            StopAllAnimations();
            if (pushHistory && currentPolityId != polityId)
            {
                backStack.Push(currentPolityId);
                forwardStack.Clear();
            }
            currentPolityId = polityId;
            activeMilestoneIndex = -1;
            diffEnabled = false;
            flagHistoryExpanded = false;
            historyFilter = "";
            activeChapterId = "history";
            collapsedPeriods.Clear();
            expandedWars.Clear();
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public void NavigateBack()
        {
            StopAllAnimations();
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
            historyFilter = "";
            collapsedPeriods.Clear();
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public void NavigateForward()
        {
            if (forwardStack.Count == 0) return;
            StopAllAnimations();
            backStack.Push(currentPolityId);
            currentPolityId = forwardStack.Pop();
            activeMilestoneIndex = -1;
            diffEnabled = false;
            historyFilter = "";
            collapsedPeriods.Clear();
            mainScroll.scrollOffset = Vector2.zero;
            Rebuild();
        }

        public bool JumpToChapter(string chapterId, bool immediate = false)
        {
            if (string.IsNullOrEmpty(chapterId) || !sectionAnchors.TryGetValue(chapterId, out var anchor) || anchor == null)
                return false;
            SetActiveRailToc(chapterId);
            ScrollToElement(anchor, flash: true, immediate: immediate, pinChapterId: chapterId);
            return true;
        }

        public bool JumpToPeriod(string periodKey, bool immediate = false)
        {
            if (string.IsNullOrEmpty(periodKey)) return false;
            bool needRebuild = collapsedPeriods.Remove(periodKey) || !string.IsNullOrEmpty(historyFilter);
            if (!string.IsNullOrEmpty(historyFilter)) historyFilter = "";
            if (needRebuild)
            {
                Rebuild();
                mainScroll.schedule.Execute(() =>
                {
                    if (periodAnchors.TryGetValue(periodKey, out var a))
                    {
                        SetActiveRailToc("history");
                        ScrollToElement(a, flash: true, immediate: immediate);
                    }
                }).ExecuteLater(2);
                return true;
            }
            if (!periodAnchors.TryGetValue(periodKey, out var anchor) || anchor == null) return false;
            SetActiveRailToc("history");
            ScrollToElement(anchor, flash: true, immediate: immediate);
            return true;
        }

        public void SetHistoryFilter(string filter)
        {
            filter = filter ?? "";
            if (historyFilter == filter) return;
            historyFilter = filter;
            RebuildPreservingScroll();
        }

        public void SelectMilestone(int index, bool fromTimelapse = false)
        {
            if (!fromTimelapse) StopTimelapse();
            if (activeArticle == null || activeArticle.Milestones.Count == 0) return;
            int clamped = Mathf.Clamp(index, 0, activeArticle.Milestones.Count - 1);
            activeMilestoneIndex = clamped;
            SyncMapsInPlace(preserveView: fromTimelapse);
        }

        public void SetDiffEnabled(bool enabled)
        {
            if (diffEnabled == enabled) return;
            diffEnabled = enabled;
            SyncMapsInPlace(preserveView: true);
        }

        public void TogglePlayback()
        {
            if (timelapseAnim != null) { StopTimelapse(); return; }
            if (activeArticle == null || activeArticle.Milestones.Count < 2) return;
            // Start from Founding (index 0) and cycle through Peak -> Present/BeforeFall every 1.4s.
            activeMilestoneIndex = 0;
            SyncMapsInPlace(preserveView: false);
            UpdatePlayChipLabel(playing: true);
            timelapseAnim = Root.schedule.Execute(() =>
            {
                if (activeArticle == null || activeArticle.Milestones.Count < 2) { StopTimelapse(); return; }
                int next = (activeMilestoneIndex + 1) % activeArticle.Milestones.Count;
                SelectMilestone(next, fromTimelapse: true);
            }).Every(1400);
        }

        void StopTimelapse()
        {
            timelapseAnim?.Pause();
            timelapseAnim = null;
            UpdatePlayChipLabel(playing: false);
        }

        void UpdatePlayChipLabel(bool playing)
        {
            if (bigPlayChip == null) return;
            bigPlayChip.EnableInClassList("ec-on", playing);
            var lbl = bigPlayChip.Q<Label>();
            if (lbl != null) lbl.text = T(playing ? "❚❚ 暂停" : "▶ 演进");
        }

        void SyncMapsInPlace(bool preserveView)
        {
            if (activeArticle == null || activeArticle.Milestones.Count == 0) return;
            int idx = Mathf.Clamp(activeMilestoneIndex, 0, activeArticle.Milestones.Count - 1);
            var activeTab = activeArticle.Milestones[idx];

            TerritorySnapshot compareSnap = null;
            if (diffEnabled && activeArticle.Milestones.Count >= 2)
            {
                int baseIdx = idx == 0 ? activeArticle.Milestones.Count - 1 : 0;
                compareSnap = activeArticle.Milestones[baseIdx].Snapshot;
            }

            bigBaseCaption = activeTab.Caption;
            infoboxMap?.SetSnapshot(activeTab.Snapshot, null, traditional, preserveView: false);
            sectionMap?.SetSnapshot(activeTab.Snapshot, compareSnap, traditional, preserveView: preserveView);

            for (int i = 0; i < miniMilestoneChips.Count; i++)
                miniMilestoneChips[i].EnableInClassList("ec-on", i == idx);
            for (int i = 0; i < bigMilestoneChips.Count; i++)
                bigMilestoneChips[i].EnableInClassList("ec-on", i == idx);
            bigDiffChip?.EnableInClassList("ec-on", diffEnabled);

            if (miniCaptionLabel != null) miniCaptionLabel.text = activeTab.Caption;
            if (bigCaptionLabel != null && sectionMap?.HasHover != true) bigCaptionLabel.text = bigBaseCaption;
            if (bigLegendHost != null)
            {
                bigLegendHost.Clear();
                bigLegendHost.Add(BuildMapLegend(showDiff: diffEnabled && compareSnap != null));
            }
        }

        void StopAllAnimations()
        {
            scrollAnim?.Pause(); scrollAnim = null;
            scrollRestoreAnim?.Pause(); scrollRestoreAnim = null;
            StopTimelapse();
        }

        void RebuildPreservingScroll()
        {
            Vector2 pos = mainScroll.scrollOffset;
            scrollRestoreAnim?.Pause();
            Rebuild();
            scrollRestoreAnim = mainScroll.schedule.Execute(() =>
            {
                mainScroll.scrollOffset = pos;
                OnMainScrolled();
            });
            scrollRestoreAnim.ExecuteLater(1);
        }

        void UpdateNavButtons()
        {
            fwdBtn.EnableInClassList("ec-off", forwardStack.Count == 0);
            fwdBtn.pickingMode = forwardStack.Count > 0 ? PickingMode.Position : PickingMode.Ignore;
        }

        void Rebuild()
        {
            StopTimelapse();
            DisposeMaps();
            railHost.Clear();
            contentHost.Clear();
            sectionAnchors.Clear();
            railTocItems.Clear();
            periodAnchors.Clear();
            sectionOrder.Clear();
            miniMilestoneChips.Clear();
            bigMilestoneChips.Clear();
            bigDiffChip = null; bigPlayChip = null; bigLegendHost = null;
            miniCaptionLabel = null; bigCaptionLabel = null;
            tocAnchorElement = null;
            activeArticle = null;
            backToTocBtn.AddToClassList("ec-hidden");
            titleLabel.text = T("万国史馆");
            floating?.SetPillContent("iconHistory", T("万国史馆"));
            UpdateNavButtons();

            var w = getWorld?.Invoke();
            if (w == null)
            {
                contentHost.Add(Hud.Text(T("文明核心尚未就绪，请稍候。"), "ec-empty"));
                return;
            }

            var index = ChronicleCompiler.BuildWorldIndex(w, traditional);
            if (currentPolityId < 0)
            {
                BuildIndexView(w, index);
                return;
            }

            var art = ChronicleCompiler.BuildArticle(w, currentPolityId, traditional);
            if (art == null)
            {
                currentPolityId = -1;
                BuildIndexView(w, index);
                return;
            }

            activeArticle = art;
            if (activeMilestoneIndex < 0 || activeMilestoneIndex >= art.Milestones.Count)
                activeMilestoneIndex = art.DefaultMilestoneIndex;

            BuildArticleView(w, art);
        }

        // =====================================================================
        // World Index View ("全览") — Lacquer Wide-Window Rail + Equal 2-Col Grid
        // =====================================================================
        void BuildIndexView(EmpireWorld w, WikiIndexModel index)
        {
            int liveTotal = index.Entries.Count(e => e.Alive);
            int deadTotal = index.Entries.Count - liveTotal;

            // --- Left Rail (220px): Identity + Search + Status + Culture Menu ---
            railHost.Add(Arc.IdCard(
                T("万国史馆"),
                T($"收录古今 {index.Entries.Count} 政权"),
                T($"现存 {liveTotal} · 已亡 {deadTotal}"),
                tag: Arc.Badge(T($"第 {w.Year} 年"), "y")));

            var filterCard = Arc.Card(T("检索与筛选"), "iconHistory");
            var search = new TextField { value = searchQuery };
            search.AddToClassList("ec-wiki-rail-search");
            search.RegisterValueChangedCallback(e => { searchQuery = e.newValue ?? ""; Rebuild(); });
            filterCard.Add(search);

            var statusRow = new VisualElement();
            statusRow.AddToClassList("ec-wiki-rail-chips");
            string[] statusNames = { "全部", "现存", "已亡" };
            for (int i = 0; i < statusNames.Length; i++)
            {
                int si = i;
                statusRow.Add(Arc.Chip(T(statusNames[i]), statusFilter == si, () => { statusFilter = si; Rebuild(); }));
            }
            filterCard.Add(statusRow);
            railHost.Add(filterCard);

            railHost.Add(Arc.MenuHead(T("文明分类")));
            foreach (var (key, label, count) in index.CultureTabs)
            {
                string k = key;
                railHost.Add(Arc.MenuItem(null, label, count.ToString(), cultureFilter == k, () =>
                {
                    cultureFilter = k;
                    mainScroll.scrollOffset = Vector2.zero;
                    Rebuild();
                }));
            }

            // --- Right Main: PageHead + KpiRow + Sort Chips + Equal 2-Col Polity Grid ---
            string headTitle = string.IsNullOrEmpty(cultureFilter) ? "万国史馆 · 全览" : cultureFilter + "诸国史馆";
            contentHost.Add(Arc.PageHead(T(headTitle), T("历代兴亡、君主编年与历史疆域图总目")));
            contentHost.Add(Arc.KpiRow(
                (T("收录政权"), index.Entries.Count.ToString(), "y", true),
                (T("现存诸国"), liveTotal.ToString(), "g", false),
                (T("已亡王朝"), deadTotal.ToString(), "m", false),
                (T("当前纪年"), T($"第 {w.Year} 年"), "c", false)));

            var sortBar = new VisualElement();
            sortBar.AddToClassList("ec-wiki-bar");
            string[] sorts = { "按极盛疆域", "按人口", "按国祚", "按立国先后" };
            for (int i = 0; i < sorts.Length; i++)
            {
                int si = i;
                sortBar.Add(Arc.Chip(T(sorts[i]), indexSort == si, () => { indexSort = si; Rebuild(); }));
            }
            contentHost.Add(sortBar);

            IEnumerable<WikiIndexEntry> filtered = index.Entries;
            if (!string.IsNullOrEmpty(cultureFilter))
                filtered = filtered.Where(e => e.CultureKey == cultureFilter);
            if (statusFilter == 1) filtered = filtered.Where(e => e.Alive);
            else if (statusFilter == 2) filtered = filtered.Where(e => !e.Alive);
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

            if (living.Count > 0)
            {
                contentHost.Add(Arc.Banner("iconHistory", T("现存诸国"), T($"{living.Count} 国")));
                var grid = Arc.Grid(2);
                foreach (var e in living) Arc.GridAdd(grid, BuildIndexCard(e));
                contentHost.Add(grid);
            }
            if (fallen.Count > 0)
            {
                contentHost.Add(Arc.Banner("iconHistory", T("历代已亡王朝"), T($"{fallen.Count} 朝")));
                var grid = Arc.Grid(2);
                foreach (var e in fallen) Arc.GridAdd(grid, BuildIndexCard(e));
                contentHost.Add(grid);
            }
            if (living.Count == 0 && fallen.Count == 0)
            {
                contentHost.Add(Hud.Text(T("当前筛选条件下暂无符合的国家记录。"), "ec-empty"));
            }
            contentHost.Add(Hud.Text(T("· 点选任意国家查阅维基全史、君主时期编年与历史疆域变化图；左栏可按文明与存亡筛选"), "ec-wiki-foot-hint"));
        }

        VisualElement BuildIndexCard(WikiIndexEntry e)
        {
            int pid = e.PolityId;
            var card = new VisualElement();
            card.AddToClassList("ec-frame");
            card.AddToClassList("ec-card");
            card.AddToClassList("ec-icard");
            card.AddToClassList("ec-click");
            card.AddToClassList("ec-wiki-icard");
            if (!e.Alive) card.AddToClassList("ec-wiki-icard-dead");
            card.AddManipulator(new Clickable(() => OpenArticle(pid)));

            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.AddToClassList("ec-wiki-icard-top");
            string flagGlyph = !string.IsNullOrEmpty(e.Name) ? e.Name.Substring(0, 1) : "国";
            top.Add(Arc.Flag(e.Color, flagGlyph));
            top.Add(Hud.Text(e.Name, "ec-wiki-icard-name"));
            top.Add(Arc.Badge(T(e.Alive ? "现存" : "已亡"), e.Alive ? "g" : "m"));
            card.Add(top);

            var list = Arc.ListBlock();
            string clanPart = string.IsNullOrEmpty(e.RulingClan) ? e.RegimeName : $"{e.RegimeName} · {e.RulingClan}";
            Arc.ListRow(list, T(e.CultureName), null, T(clanPart));
            Arc.ListRow(list, T("国祚"), null, e.Lifespan);
            Arc.ListRow(list, T(e.Alive ? "现领 / 极盛" : "末年 / 极盛"), null, T($"{e.CurrentProvinces} 省 / {e.PeakProvinces} 省"));
            card.Add(list);

            int pop = e.Alive ? e.CurrentPopulation : e.PeakPopulation;
            card.Add(Arc.Verdict(T($"极盛 {e.PeakProvinces} 省 · 人口 {FormatCompact(pop)}，点击查阅全史。"), e.Alive ? "o" : "m"));
            return card;
        }

        // =====================================================================
        // Wikipedia Article View — Sticky Left Rail TOC + Dual-Col Top + Full-Width Maps
        // =====================================================================
        void BuildArticleView(EmpireWorld w, WikiArticleModel art)
        {
            // --- Left Rail (220px): Identity Card + Actions + Live Scroll-Spy TOC ---
            string flagGlyph = !string.IsNullOrEmpty(art.Title) ? art.Title.Substring(0, 1) : "国";
            string clanTail = string.IsNullOrEmpty(art.RulingClan) ? "" : " · " + art.RulingClan;
            railHost.Add(Arc.IdCard(
                art.Title,
                $"{art.CultureName} · {art.RegimeName}{clanTail}",
                art.Lifespan,
                flag: art.Color,
                flagText: flagGlyph,
                tag: Arc.Badge(T(art.Alive ? "现存" : "已亡"), art.Alive ? "g" : "m")));

            var railActions = new VisualElement();
            railActions.AddToClassList("ec-wiki-rail-btns");
            railActions.Add(Arc.Button(T("全览"), null, Arc.ButtonKind.Plain, () => OpenIndex("")));
            if (art.Alive && art.RealmId >= 0 && onFocusRealm != null)
            {
                int rid = art.RealmId;
                railActions.Add(Arc.Button(T("定位疆域"), null, Arc.ButtonKind.Gold, () => onFocusRealm(rid)));
            }
            else
            {
                railActions.Add(Arc.Button(T("国已灭亡"), null, Arc.ButtonKind.Off, null));
            }
            railHost.Add(railActions);

            railHost.Add(Arc.MenuHead(T("章节索引")));
            foreach (var sec in art.Sections)
            {
                string sid = sec.Id;
                string countNote = sec.Id == "history" ? sec.Eras.Count.ToString()
                    : sec.Id == "wars" && sec.Wars.Count > 0 ? sec.Wars.Count.ToString()
                    : sec.Id == "rulers" && sec.EmperorRows.Count > 0 ? sec.EmperorRows.Count.ToString()
                    : sec.Id == "territory" && art.Milestones.Count > 0 ? art.Milestones.Count.ToString()
                    : null;
                var mi = Arc.MenuItem(null, $"{sec.Number}. {sec.Title}", countNote, sid == activeChapterId, () => JumpToChapter(sid));
                mi.name = "ecWikiRailToc_" + sid;
                railTocItems[sid] = mi;
                sectionOrder.Add(sid);
                railHost.Add(mi);
            }

            if (art.Predecessor != null || art.Successor != null)
            {
                railHost.Add(Arc.MenuHead(T("世系承续")));
                if (art.Predecessor != null)
                {
                    int preId = art.Predecessor.PolityId;
                    railHost.Add(Arc.MenuItem(null, T("‹ 前身：") + art.Predecessor.Label, null, false, () => OpenArticle(preId)));
                }
                if (art.Successor != null)
                {
                    int sucId = art.Successor.PolityId;
                    railHost.Add(Arc.MenuItem(null, T("后继：") + art.Successor.Label + " ›", null, false, () => OpenArticle(sucId)));
                }
            }

            // --- Right Main: PageHead + Succession Banner + KPIs ---
            contentHost.Add(Arc.PageHead(art.Title, art.Subtitle));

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

            contentHost.Add(Arc.KpiRow(
                (T("极盛疆域"), T($"{art.PeakProvinces} 省"), "y", true),
                (T(art.Alive ? "现领疆域" : "灭亡前"), T($"{art.CurrentProvinces} 省"), art.Alive ? "g" : "m", false),
                (T("极盛人口"), T(FormatCompact(art.PeakPopulation)), "c", false),
                (T("历战战绩"), T($"{art.WarsWon} 胜 {art.WarsLost} 败"), art.WarsLost > art.WarsWon ? "r" : null, false)));

            // --- Top Two-Column Wikipedia Area: Left (Overview + In-Article TOC + Ch 1–3) | Right (Infobox) ---
            var topRow = new VisualElement();
            topRow.AddToClassList("ec-wiki-top");
            var leftCol = new VisualElement();
            leftCol.AddToClassList("ec-wiki-maincol");
            var rightCol = new VisualElement();
            rightCol.AddToClassList("ec-wiki-infocol");

            // Lead Overview Card + Clickable 2-Column TOC
            var leadCard = Arc.InfoCard(T("总览"), "iconHistory", Arc.Badge(T(art.Alive ? "现存" : "已亡"), art.Alive ? "g" : "m"));
            foreach (var para in art.LeadParagraphs)
                leadCard.Add(Hud.Text(para, "ec-wiki-p"));
            var toc = BuildTocBox(art);
            tocAnchorElement = toc;
            leadCard.Add(toc);
            leftCol.Add(leadCard);

            // Ch 1..3 beside Infobox
            for (int i = 0; i < art.Sections.Count && i < 3; i++)
                leftCol.Add(BuildSectionElement(w, art, art.Sections[i]));

            rightCol.Add(BuildInfobox(w, art));
            topRow.Add(leftCol);
            topRow.Add(rightCol);
            contentHost.Add(topRow);

            // Ch 4: Full-Width Large Interactive Historical Territory Map
            if (art.Sections.Count > 3)
                contentHost.Add(BuildSectionElement(w, art, art.Sections[3]));

            // Ch 5–10: Equal 2-Column Lacquer Grid (ui-style.md §1.3 & §6!)
            if (art.Sections.Count > 4)
            {
                var grid = Arc.Grid(2);
                for (int i = 4; i < art.Sections.Count && i < 10; i++)
                    Arc.GridAdd(grid, BuildSectionElement(w, art, art.Sections[i]));
                contentHost.Add(grid);
            }

            // Ch 11..13: Full-Width Dynasty, 6-Col Emperor Table, See Also
            for (int i = 10; i < art.Sections.Count; i++)
                contentHost.Add(BuildSectionElement(w, art, art.Sections[i]));

            contentHost.Add(Hud.Text(T("· 左侧目录随滚动同步高亮；疆域图支持滚轮缩放、拖拽平移与演进播放，点选邻国直达其史馆词条"), "ec-wiki-foot-hint"));
        }

        VisualElement BuildTocBox(WikiArticleModel art)
        {
            var box = Arc.ListBlock();
            box.name = "ecWikiToc";
            box.AddToClassList("ec-wiki-toc");
            box.Add(Hud.Text(T("目录"), "ec-ch-title"));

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
        // Right Infobox (Single card_gold Frame: Flag + Seal + Compact Map + Facts)
        // =====================================================================
        VisualElement BuildInfobox(EmpireWorld w, WikiArticleModel art)
        {
            var box = Arc.InfoCard(art.Title, null, Arc.Badge(art.RegimeName, "y"));
            box.name = "ecWikiInfobox";
            box.AddToClassList("ec-on"); // gold-corner frame for focal infobox
            box.AddToClassList("ec-wiki-infobox");

            var emblems = new VisualElement();
            emblems.AddToClassList("ec-wiki-emblems");
            emblems.Add(BuildFlagBadge(art));
            emblems.Add(BuildSealBadge(art));
            box.Add(emblems);

            if (art.Milestones.Count > 0)
            {
                box.Add(BuildMilestoneTabs(art, isLargeMap: false));
                var activeTab = art.Milestones[activeMilestoneIndex];
                infoboxMap = new HistoricalMapView(w.Width, w.Height, 260, 152, 1, interactivePanZoom: false, tightFraming: true, terrainWorld: w.Map);
                infoboxMap.SetSnapshot(activeTab.Snapshot, null, traditional);
                infoboxMap.OnMapClick = () => JumpToChapter("territory");
                infoboxMap.OnPickPolity = pid =>
                {
                    if (pid == art.PolityId) JumpToChapter("territory");
                    else OpenArticle(pid);
                };
                box.Add(infoboxMap.Root);
                box.Add(BuildMapLegend(showDiff: false));
                miniCaptionLabel = Hud.Text(activeTab.Caption, "ec-wiki-mapcap");
                box.Add(miniCaptionLabel);
            }

            var table = Arc.ListBlock();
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
                    var link = new VisualElement(); link.AddToClassList("ec-click"); link.style.marginLeft = StyleKeyword.Auto;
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

        // 国旗、国徽照模组的生成器画(见 Core/Flags/PolityFlags)；同一组参数只成一次贴图
        static readonly Dictionary<PolityFlags.Picture, Texture2D> flagTextures = new Dictionary<PolityFlags.Picture, Texture2D>();

        static Texture2D FlagTexture(PolityFlags.Picture pic)
        {
            if (pic == null) return null;
            if (flagTextures.TryGetValue(pic, out var hit) && hit != null) return hit;
            if (flagTextures.Count > 300)
            {
                foreach (var old in flagTextures.Values) if (old != null) UnityEngine.Object.Destroy(old);
                flagTextures.Clear();
            }
            var tex = new Texture2D(pic.Width, pic.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
            };
            var px = new Color32[pic.Width * pic.Height];
            for (int y = 0; y < pic.Height; y++)
                for (int x = 0; x < pic.Width; x++)
                {
                    int o = (y * pic.Width + x) * 4;
                    px[(pic.Height - 1 - y) * pic.Width + x] = new Color32(pic.Rgba[o], pic.Rgba[o + 1], pic.Rgba[o + 2], pic.Rgba[o + 3]);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            flagTextures[pic] = tex;
            return tex;
        }

        static Texture2D PolityFlagTexture(EmpireWorld w, int polityId, bool badge)
        {
            PolityFlags.KitPath = System.IO.Path.Combine(Application.streamingAssetsPath, "flagkit", "FlagKit.bin");
            try { return FlagTexture(badge ? PolityFlags.BadgeOf(w, polityId) : PolityFlags.FlagOf(w, polityId)); }
            catch (Exception e) { Debug.LogWarning("[EmpireCraft] wiki flag: " + e.Message); return null; }
        }

        internal static Texture2D FlagOfPolity(EmpireWorld w, int polityId) => PolityFlagTexture(w, polityId, false);

        static Texture2D HistoryFlagTexture(EmpireWorld w, int polityId, string flagKey)
        {
            if (string.IsNullOrEmpty(flagKey)) return PolityFlagTexture(w, polityId, false);
            PolityFlags.KitPath = System.IO.Path.Combine(Application.streamingAssetsPath, "flagkit", "FlagKit.bin");
            try { return FlagTexture(PolityFlags.FlagOfKey(flagKey)); }
            catch (Exception e) { Debug.LogWarning("[EmpireCraft] wiki flag history: " + e.Message); return null; }
        }

        VisualElement BuildFlagBadge(WikiArticleModel art)
        {
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.AddToClassList("ec-wiki-emblem");
            var flag = new VisualElement { pickingMode = PickingMode.Ignore };
            flag.AddToClassList("ec-wiki-flag");
            var tex = PolityFlagTexture(getWorld?.Invoke(), art.PolityId, false);
            if (tex != null)
            {
                flag.AddToClassList("ec-wiki-flag-img");
                flag.style.backgroundImage = new StyleBackground(tex);
                flag.style.width = 84; flag.style.height = Mathf.RoundToInt(84f * tex.height / tex.width);
                wrap.Add(flag);
                wrap.Add(Hud.Text(T("国旗"), "ec-wiki-emblem-cap"));
                return wrap;
            }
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
            var tex = PolityFlagTexture(getWorld?.Invoke(), art.PolityId, true);
            if (tex != null)
            {
                seal.AddToClassList("ec-wiki-badge-img");
                seal.style.backgroundImage = new StyleBackground(tex);
                wrap.Add(seal);
                wrap.Add(Hud.Text(T("国徽"), "ec-wiki-emblem-cap"));
                return wrap;
            }
            string title = art.Title ?? "";
            string first = title.Length > 0 ? title.Substring(0, 1) : "国";
            string sealText = (title.Length <= 2 || title.EndsWith("朝", StringComparison.Ordinal))
                ? $"{first}朝\n之宝"
                : $"{title.Substring(0, Math.Min(2, title.Length))}\n国玺";
            seal.Add(Hud.Text(T(sealText), "ec-wiki-seal-text"));
            wrap.Add(seal);
            wrap.Add(Hud.Text(T("国徽"), "ec-wiki-emblem-cap"));
            return wrap;
        }

        VisualElement BuildMilestoneTabs(WikiArticleModel art, bool isLargeMap)
        {
            var row = new VisualElement();
            row.AddToClassList("ec-wiki-mtabs");
            var list = isLargeMap ? bigMilestoneChips : miniMilestoneChips;
            list.Clear();

            for (int i = 0; i < art.Milestones.Count; i++)
            {
                int idx = i;
                var m = art.Milestones[i];
                var chip = Arc.Chip(m.Label, i == activeMilestoneIndex, () => SelectMilestone(idx));
                chip.name = (isLargeMap ? "ecWikiBigTab_" : "ecWikiMiniTab_") + m.Key;
                list.Add(chip);
                row.Add(chip);
            }

            if (isLargeMap)
            {
                var right = new VisualElement();
                right.AddToClassList("ec-wiki-mtabs-r");
                if (art.Milestones.Count >= 2)
                {
                    bigPlayChip = Arc.Chip(T(IsPlayingTimelapse ? "❚❚ 暂停" : "▶ 演进"), IsPlayingTimelapse, TogglePlayback);
                    bigPlayChip.name = "ecWikiPlayBtn";
                    bigPlayChip.tooltip = T("自动轮播建国、最大疆域与现在/灭亡前疆域演进");
                    right.Add(bigPlayChip);

                    bigDiffChip = Arc.Chip(T("对比增减"), diffEnabled, () => SetDiffEnabled(!diffEnabled));
                    bigDiffChip.name = "ecWikiDiffBtn";
                    bigDiffChip.tooltip = T("叠加显示相对首个里程碑的新拓领土（青绿）与丧失领土（暗红斜线）");
                    right.Add(bigDiffChip);
                }

                var zoomIn = Arc.Chip("+", false, () => sectionMap?.ZoomBy(0.78f));
                zoomIn.tooltip = T("放大疆域图");
                right.Add(zoomIn);
                var zoomOut = Arc.Chip("−", false, () => sectionMap?.ZoomBy(1.25f));
                zoomOut.tooltip = T("缩小疆域图");
                right.Add(zoomOut);
                var resetBtn = Arc.Chip(T("复位"), false, () => { sectionMap?.ResetView(); sectionMap?.Redraw(); });
                resetBtn.tooltip = T("重置地图缩放与视野");
                right.Add(resetBtn);
                row.Add(right);
            }
            return row;
        }

        VisualElement BuildMapLegend(bool showDiff)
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
            AddSwatch(new Color32(43, 114, 67, 255), "朝廷直辖本土");
            AddSwatch(new Color32(77, 160, 91, 255), "王朝其他领土");
            AddSwatch(new Color32(215, 189, 122, 255), "封国·藩镇·都护府");
            AddSwatch(new Color32(204, 62, 58, 255), "帝国边界");
            AddSwatch(new Color32(74, 146, 108, 255), "朝贡国（边界外）", hatched: true);

            var star = new VisualElement { pickingMode = PickingMode.Ignore };
            star.AddToClassList("ec-wiki-mleg-i");
            star.Add(Hud.Text("★ ", "ec-wiki-mleg-star"));
            star.Add(Hud.Text(T("都城 · 灰块为邻国"), "ec-wiki-mleg-t"));
            leg.Add(star);

            if (showDiff)
            {
                AddSwatch(new Color32(62, 212, 160, 255), "新拓领土");
                AddSwatch(new Color32(168, 66, 66, 255), "丧失领土", hatched: true);
            }
            return leg;
        }

        // =====================================================================
        // Individual Wikipedia Sections (Chapters 1..13) — Single-Level Lacquer Cards
        // =====================================================================
        VisualElement BuildSectionElement(EmpireWorld w, WikiArticleModel art, WikiSection sec)
        {
            Label headTag = null;
            if (sec.Id == "history") headTag = Arc.Badge(T($"{sec.Eras.Count} 时期"), "y");
            else if (sec.Id == "wars" && sec.Wars.Count > 0) headTag = Arc.Badge(T($"{sec.Wars.Count} 场"), "c");
            else if (sec.Id == "disasters" && sec.BulletItems.Count > 0) headTag = Arc.Badge(T($"{sec.BulletItems.Count} 次"), "o");
            else if (sec.Id == "territory" && art.Milestones.Count > 0) headTag = Arc.Badge(T($"{art.Milestones.Count} 节点"), "c");
            else if (sec.Id == "rulers" && sec.EmperorRows.Count > 0) headTag = Arc.Badge(T($"共 {sec.EmperorRows.Count} 位"), "y");

            var card = Arc.InfoCard($"{sec.Number}. {sec.Title}", null, headTag);
            card.name = "ecWikiSec_" + sec.Id;
            card.AddToClassList("ec-wiki-sec");
            sectionAnchors[sec.Id] = card;

            if (!string.IsNullOrEmpty(sec.Question))
                card.Add(Hud.Text(sec.Question, "ec-wiki-sec-q"));

            // Section 4: Full-Width Large Interactive Territory Change Map
            if (sec.HasTerritoryMap)
            {
                if (art.Milestones.Count > 0)
                {
                    card.Add(BuildMilestoneTabs(art, isLargeMap: true));
                    var activeTab = art.Milestones[activeMilestoneIndex];
                    TerritorySnapshot compareSnap = null;
                    if (diffEnabled && art.Milestones.Count >= 2)
                    {
                        int baseIdx = activeMilestoneIndex == 0 ? art.Milestones.Count - 1 : 0;
                        compareSnap = art.Milestones[baseIdx].Snapshot;
                    }
                    sectionMap = new HistoricalMapView(w.Width, w.Height, 816, 336, 1, interactivePanZoom: true, tightFraming: false, terrainWorld: w.Map);
                    sectionMap.SetSnapshot(activeTab.Snapshot, compareSnap, traditional);
                    sectionMap.OnPickPolity = pid => { if (pid >= 0 && pid != art.PolityId) OpenArticle(pid); };
                    sectionMap.OnHoverInfo = info =>
                    {
                        if (bigCaptionLabel != null) bigCaptionLabel.text = string.IsNullOrEmpty(info) ? bigBaseCaption : info;
                    };
                    card.Add(sectionMap.Root);

                    bigBaseCaption = activeTab.Caption;
                    bigCaptionLabel = Hud.Text(bigBaseCaption, "ec-wiki-mapcap");
                    card.Add(bigCaptionLabel);

                    bigLegendHost = new VisualElement { pickingMode = PickingMode.Ignore };
                    bigLegendHost.Add(BuildMapLegend(showDiff: diffEnabled && compareSnap != null));
                    card.Add(bigLegendHost);
                }
                else
                {
                    card.Add(Hud.Text(T("暂无可用的历史疆域快照。"), "ec-wiki-p"));
                }
                if (!string.IsNullOrEmpty(sec.Verdict)) card.Add(Arc.Verdict(sec.Verdict));
                return card;
            }

            // Section 1: Monarch-Period–Year History ("君主时期 - 第 X 年" / monarchless "第 X 年")
            if (sec.Id == "history")
            {
                BuildHistoryContent(card, art, sec);
                if (!string.IsNullOrEmpty(sec.Verdict)) card.Add(Arc.Verdict(sec.Verdict));
                return card;
            }

            // Plain Paragraphs
            foreach (var para in sec.Paragraphs)
                card.Add(Hud.Text(para, "ec-wiki-p"));

            // Bullet Items (Disasters, Diplomacy) inside dark well
            if (sec.BulletItems.Count > 0)
            {
                var list = Arc.ListBlock();
                for (int i = 0; i < sec.BulletItems.Count; i++)
                {
                    var row = new VisualElement();
                    row.AddToClassList("ec-wiki-evrow");
                    if (i % 2 == 1) row.AddToClassList("ec-alt");
                    row.Add(Hud.Text(sec.BulletItems[i], "ec-wiki-evtext"));
                    list.Add(row);
                }
                card.Add(list);
            }

            // Section 3: Wars (with clickable enemy + expandable 看战争记录 › inside dark well)
            if (sec.Wars.Count > 0)
            {
                var list = Arc.ListBlock();
                for (int i = 0; i < sec.Wars.Count; i++)
                {
                    var war = sec.Wars[i];
                    var item = new VisualElement();
                    item.AddToClassList("ec-wiki-war");
                    if (i % 2 == 1) item.AddToClassList("ec-alt");

                    var line1 = new VisualElement();
                    line1.AddToClassList("ec-wiki-war-top");
                    line1.Add(Hud.Text($"{war.Title}（{war.Years}）", "ec-wiki-war-title"));
                    line1.Add(Arc.Badge(T(war.Won ? "获胜" : "战事"), war.Won ? "g" : "o"));
                    if (war.EnemyPolityId >= 0 && war.EnemyPolityId != art.PolityId)
                    {
                        int ep = war.EnemyPolityId;
                        var el = new VisualElement(); el.AddToClassList("ec-click"); el.style.marginLeft = 8;
                        el.Add(Hud.Text(T("对手：") + war.EnemyName, "ec-wiki-dotted-link"));
                        el.AddManipulator(new Clickable(() => OpenArticle(ep)));
                        line1.Add(el);
                    }
                    item.Add(line1);
                    item.Add(Hud.Text(war.ResultSummary, "ec-wiki-war-body"));

                    int wid = war.WarId;
                    bool expanded = expandedWars.Contains(wid);
                    var toggle = new VisualElement();
                    toggle.AddToClassList("ec-click");
                    toggle.AddToClassList("ec-wiki-more");
                    toggle.Add(Hud.Text(T(expanded ? "收起战争记录 ▴" : "看战争记录 ›"), "ec-wiki-more-t"));
                    toggle.AddManipulator(new Clickable(() =>
                    {
                        if (!expandedWars.Add(wid)) expandedWars.Remove(wid);
                        RebuildPreservingScroll();
                    }));
                    item.Add(toggle);
                    if (expanded) item.Add(Hud.Text(war.DetailText, "ec-wiki-war-detail"));
                    list.Add(item);
                }
                card.Add(list);
            }

            // Population Mini Bar Chart (Ch 8)
            if (sec.PopSeries.Count >= 2)
            {
                int maxPop = Math.Max(1, sec.PopSeries.Max(pt => pt.Population));
                var chart = new VisualElement { pickingMode = PickingMode.Ignore };
                chart.AddToClassList("ec-wiki-popchart");
                int step = Math.Max(1, sec.PopSeries.Count / 20);
                for (int i = 0; i < sec.PopSeries.Count; i += step)
                {
                    var pt = sec.PopSeries[i];
                    var col = new VisualElement { tooltip = T($"第 {w.StartYear + pt.Month / 12} 年：{FormatCompact(pt.Population)}（{pt.Cities} 省）") };
                    col.AddToClassList("ec-wiki-popbar-col");
                    var bar = new VisualElement { pickingMode = PickingMode.Ignore };
                    bar.AddToClassList("ec-wiki-popbar");
                    bar.style.height = Length.Percent(Mathf.Clamp((float)pt.Population / maxPop * 100f, 8f, 100f));
                    col.Add(bar);
                    chart.Add(col);
                }
                card.Add(chart);
            }

            // Key-Value Fact Tables (Ch 5, 7, 8, 9, 10) inside dark well
            if (sec.TableRows.Count > 0)
            {
                var tbl = Arc.ListBlock();
                for (int i = 0; i < sec.TableRows.Count; i++)
                {
                    var tr = sec.TableRows[i];
                    var r = new VisualElement();
                    r.AddToClassList("ec-wiki-frow");
                    if (i % 2 == 1) r.AddToClassList("ec-alt");
                    r.Add(Hud.Text(tr.Key, "ec-wiki-fkey"));
                    r.Add(Hud.Text(tr.Value, "ec-wiki-fval"));
                    tbl.Add(r);
                }
                card.Add(tbl);
            }

            // Collapsible ▸ 国旗变迁 (Ch 11)
            if (sec.FlagChanges.Count > 0)
            {
                var fold = new VisualElement();
                fold.AddToClassList("ec-click");
                fold.AddToClassList("ec-wiki-fold");
                fold.Add(Hud.Text(T((flagHistoryExpanded ? "▾ 国旗变迁" : "▸ 国旗变迁") + $"（{sec.FlagChanges.Count}）"), "ec-wiki-fold-t"));
                fold.AddManipulator(new Clickable(() => { flagHistoryExpanded = !flagHistoryExpanded; RebuildPreservingScroll(); }));
                card.Add(fold);

                if (flagHistoryExpanded)
                {
                    var row = new VisualElement();
                    row.AddToClassList("ec-wiki-flags-row");
                    foreach (var fc in sec.FlagChanges)
                    {
                        var item = new VisualElement();
                        item.AddToClassList("ec-wiki-flag-hist");
                        var sw = new VisualElement(); sw.AddToClassList("ec-wiki-flag-sm");
                        // 当时挂的生成旗；旧档的条目没记旗，照本国现挂的那面
                        var histTex = HistoryFlagTexture(w, art.PolityId, fc.FlagKey);
                        if (histTex != null)
                        {
                            sw.AddToClassList("ec-wiki-flag-img");
                            sw.style.backgroundImage = new StyleBackground(histTex);
                            sw.style.width = 30; sw.style.height = Mathf.RoundToInt(30f * histTex.height / histTex.width);
                        }
                        else sw.style.backgroundColor = Hud.Rgb(fc.Color);
                        item.Add(sw);
                        item.Add(Hud.Text(T($"第 {w.StartYear + fc.Month / 12} 年 · {fc.Note}"), "ec-wiki-flag-hist-t"));
                        row.Add(item);
                    }
                    card.Add(row);
                }
            }

            // Section 12: 6-Column Emperor Chronicle Table
            if (sec.EmperorRows.Count > 0)
                card.Add(BuildEmperorTable(sec.EmperorRows));

            // Clickable Polity Link Chips (Diplomacy & Section 13 参见)
            if (sec.Links.Count > 0)
            {
                var chips = new VisualElement();
                chips.AddToClassList("ec-wiki-links");
                foreach (var lk in sec.Links)
                {
                    int targetPid = lk.PolityId;
                    var c = Arc.Chip(lk.Label, false, targetPid >= 0 ? (Action)(() => OpenArticle(targetPid)) : null);
                    if (lk.Color != 0)
                    {
                        var sw = new VisualElement { pickingMode = PickingMode.Ignore };
                        sw.AddToClassList("ec-wiki-swatch-sm");
                        sw.style.backgroundColor = Hud.Rgb(lk.Color);
                        c.Insert(0, sw);
                    }
                    if (!string.IsNullOrEmpty(lk.Sub)) c.Add(Hud.Text("· " + lk.Sub, "ec-wiki-linkchip-sub"));
                    chips.Add(c);
                }
                card.Add(chips);
            }

            if (!string.IsNullOrEmpty(sec.Verdict))
                card.Add(Arc.Verdict(sec.Verdict));
            return card;
        }

        // =====================================================================
        // Section 1: Monarch-Period–Year History with Filters & Collapsible Eras
        // =====================================================================
        void BuildHistoryContent(VisualElement card, WikiArticleModel art, WikiSection sec)
        {
            var bar = new VisualElement();
            bar.AddToClassList("ec-wiki-bar");
            var filters = new (string key, string label)[]
            {
                ("", "全部"), ("war", "战事"), ("territory", "疆域"), ("ruler", "君位"), ("court", "朝政"), ("disaster", "灾异")
            };
            foreach (var (fk, fl) in filters)
            {
                string key = fk;
                var chip = Arc.Chip(T(fl), historyFilter == key, () => SetHistoryFilter(key));
                chip.name = "ecWikiHistFilter_" + (string.IsNullOrEmpty(key) ? "all" : key);
                bar.Add(chip);
            }

            if (sec.Eras.Count > 1)
            {
                bool allCollapsed = sec.Eras.All(e => collapsedPeriods.Contains(e.PeriodKey));
                var foldAll = Arc.Chip(T(allCollapsed ? "全部展开" : "全部收起"), false, () =>
                {
                    if (allCollapsed) collapsedPeriods.Clear();
                    else foreach (var e in sec.Eras) collapsedPeriods.Add(e.PeriodKey);
                    RebuildPreservingScroll();
                });
                foldAll.style.marginLeft = StyleKeyword.Auto;
                bar.Add(foldAll);
            }
            card.Add(bar);

            bool MatchesFilter(PolityEventCategory cat)
            {
                switch (historyFilter)
                {
                    case "war": return cat == PolityEventCategory.War;
                    case "territory": return cat == PolityEventCategory.Expansion || cat == PolityEventCategory.Capital || cat == PolityEventCategory.Founding || cat == PolityEventCategory.Fall;
                    case "ruler": return cat == PolityEventCategory.Ruler || cat == PolityEventCategory.Dynasty || cat == PolityEventCategory.Founding;
                    case "court": return cat == PolityEventCategory.Culture || cat == PolityEventCategory.Diplomacy || cat == PolityEventCategory.Other;
                    case "disaster": return cat == PolityEventCategory.Disaster;
                    default: return true;
                }
            }

            int shownBlocks = 0;
            foreach (var era in sec.Eras)
            {
                var lines = string.IsNullOrEmpty(historyFilter)
                    ? era.Lines
                    : era.Lines.Where(l => MatchesFilter(l.Category)).ToList();
                if (!string.IsNullOrEmpty(historyFilter) && lines.Count == 0) continue;
                shownBlocks++;

                string pkey = era.PeriodKey;
                bool isCollapsed = collapsedPeriods.Contains(pkey);

                var wrap = new VisualElement { name = "ecWikiEra_" + pkey };
                wrap.AddToClassList("ec-wiki-era");
                if (!string.IsNullOrEmpty(pkey)) periodAnchors[pkey] = wrap;

                var hd = new VisualElement();
                hd.AddToClassList("ec-click");
                hd.AddToClassList("ec-wiki-era-hd");
                if (era.IsAbnormal) hd.AddToClassList("ec-wiki-era-warn");
                hd.Add(Hud.Text(isCollapsed ? "▸" : "▾", "ec-wiki-era-arrow"));
                hd.Add(Hud.Text(era.Heading, "ec-wiki-era-title"));
                if (!string.IsNullOrEmpty(era.BadgeText))
                    hd.Add(Arc.Badge(era.BadgeText, era.IsAbnormal ? "r" : (era.HasMonarch ? "y" : "c")));
                hd.Add(Hud.Text(era.Years, "ec-wiki-era-years"));
                hd.AddManipulator(new Clickable(() =>
                {
                    if (!collapsedPeriods.Add(pkey)) collapsedPeriods.Remove(pkey);
                    RebuildPreservingScroll();
                }));
                wrap.Add(hd);

                if (!isCollapsed)
                {
                    var list = Arc.ListBlock();
                    for (int i = 0; i < lines.Count; i++)
                    {
                        var ln = lines[i];
                        var row = new VisualElement();
                        row.AddToClassList("ec-wiki-evrow");
                        if (i % 2 == 1) row.AddToClassList("ec-alt");

                        var tagLbl = Hud.Text(ln.YearLabel, "ec-wiki-evtag");
                        if (!era.HasMonarch) tagLbl.AddToClassList("ec-wiki-evtag-year");
                        row.Add(tagLbl);
                        row.Add(Hud.Text(ln.Text, "ec-wiki-evtext"));

                        if (ln.LinkPolityId >= 0 && ln.LinkPolityId != art.PolityId)
                        {
                            int targetPid = ln.LinkPolityId;
                            row.AddToClassList("ec-click");
                            row.AddManipulator(new Clickable(() => OpenArticle(targetPid)));
                        }
                        list.Add(row);
                    }
                    wrap.Add(list);
                    if (!string.IsNullOrEmpty(era.Verdict))
                        wrap.Add(Arc.Verdict(era.Verdict, era.IsAbnormal ? "r" : "o"));
                }

                card.Add(wrap);
            }

            if (shownBlocks == 0)
                card.Add(Hud.Text(T("当前筛选分类下暂无历史记事。"), "ec-wiki-p"));
        }

        // =====================================================================
        // Section 12: 6-Column Emperor Chronicle Table + Jump-to-Period
        // =====================================================================
        VisualElement BuildEmperorTable(List<WikiEmperorRow> rows)
        {
            var table = Arc.ListBlock();
            table.name = "ecWikiEmperorTable";

            var hd = new VisualElement { pickingMode = PickingMode.Ignore };
            hd.AddToClassList("ec-wiki-erow");
            hd.AddToClassList("ec-wiki-ehd");
            hd.Add(Hud.Text("#", "ec-wiki-ec-num"));
            hd.Add(Hud.Text(T("皇帝"), "ec-wiki-ec-name"));
            hd.Add(Hud.Text(T("史事"), "ec-wiki-ec-act"));
            hd.Add(Hud.Text(T("在位"), "ec-wiki-ec-reign"));
            hd.Add(Hud.Text(T("年"), "ec-wiki-ec-yrs"));
            hd.Add(Hud.Text(T("即位"), "ec-wiki-ec-acc"));
            hd.Add(Hud.Text(T("结局"), "ec-wiki-ec-end"));
            table.Add(hd);

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                var row = new VisualElement();
                row.AddToClassList("ec-wiki-erow");
                if (i % 2 == 1) row.AddToClassList("ec-alt");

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

                // Quick jump right to this monarch's "君主时期" history block in Ch 1!
                var actCell = new VisualElement(); actCell.AddToClassList("ec-wiki-ec-act");
                string pkey = "ruler_" + r.Order;
                var jumpBtn = new VisualElement(); jumpBtn.AddToClassList("ec-click");
                jumpBtn.Add(Hud.Text(T("时期 ›"), "ec-wiki-dotted-link"));
                jumpBtn.AddManipulator(new Clickable(() => JumpToPeriod(pkey)));
                actCell.Add(jumpBtn);
                row.Add(actCell);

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
        // Smooth Anchor Scrolling, Live Scroll-Spy & Back-to-TOC Button
        // =====================================================================
        void ScrollToElement(VisualElement target, bool flash = false, bool immediate = false, string pinChapterId = null)
        {
            if (target == null) return;
            scrollAnim?.Pause();
            scrollRestoreAnim?.Pause();

            float contentY = mainScroll.contentContainer.worldBound.y;
            float targetTop = target.worldBound.y - contentY - 8f;
            float maxScroll = Mathf.Max(0f, mainScroll.contentContainer.layout.height - mainScroll.contentViewport.layout.height);
            float dest = Mathf.Clamp(targetTop, 0f, maxScroll);
            float start = mainScroll.scrollOffset.y;

            if (!string.IsNullOrEmpty(pinChapterId))
                pinScrollSpyUntil = Time.realtimeSinceStartup + 0.35f;

            if (immediate || Mathf.Abs(dest - start) < 2f || !Application.isPlaying)
            {
                suppressScrollSpy = !string.IsNullOrEmpty(pinChapterId);
                mainScroll.scrollOffset = new Vector2(0f, dest);
                suppressScrollSpy = false;
                UpdateBackToTocVisibility();
                if (!string.IsNullOrEmpty(pinChapterId)) SetActiveRailToc(pinChapterId);
                else UpdateScrollSpy();
            }
            else
            {
                float startedAt = Time.realtimeSinceStartup;
                const float duration = 0.18f;
                scrollAnim = mainScroll.schedule.Execute(() =>
                {
                    float u = Mathf.Clamp01((Time.realtimeSinceStartup - startedAt) / duration);
                    float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                    suppressScrollSpy = !string.IsNullOrEmpty(pinChapterId);
                    mainScroll.scrollOffset = new Vector2(0f, Mathf.Lerp(start, dest, ease));
                    suppressScrollSpy = false;
                    UpdateBackToTocVisibility();
                    if (!string.IsNullOrEmpty(pinChapterId)) SetActiveRailToc(pinChapterId);
                    else UpdateScrollSpy();
                    if (u >= 1f) scrollAnim?.Pause();
                }).Every(16);
            }

            if (flash)
            {
                target.AddToClassList("ec-wiki-flash");
                target.schedule.Execute(() => target.RemoveFromClassList("ec-wiki-flash")).ExecuteLater(650);
            }
        }

        void OnMainScrolled()
        {
            UpdateBackToTocVisibility();
            if (!suppressScrollSpy && Time.realtimeSinceStartup >= pinScrollSpyUntil) UpdateScrollSpy();
        }

        void UpdateBackToTocVisibility()
        {
            if (tocAnchorElement == null || currentPolityId < 0) { backToTocBtn.AddToClassList("ec-hidden"); return; }
            bool show = mainScroll.scrollOffset.y > 260f;
            backToTocBtn.EnableInClassList("ec-hidden", !show);
        }

        void UpdateScrollSpy()
        {
            if (currentPolityId < 0 || sectionOrder.Count == 0) return;
            float contentHeight = mainScroll.contentContainer.layout.height;
            if (contentHeight <= 10f) return;
            float contentY = mainScroll.contentContainer.worldBound.y;
            float probeY = mainScroll.scrollOffset.y + 44f;
            string current = sectionOrder[0];
            for (int i = 0; i < sectionOrder.Count; i++)
            {
                string id = sectionOrder[i];
                if (sectionAnchors.TryGetValue(id, out var el) && el != null && el.layout.height > 1f)
                {
                    float secTop = el.worldBound.y - contentY;
                    if (secTop <= probeY) current = id;
                }
            }
            SetActiveRailToc(current);
        }

        void SetActiveRailToc(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            activeChapterId = id;
            foreach (var kv in railTocItems)
            {
                bool on = kv.Key == id;
                if (kv.Value.ClassListContains("ec-active") != on)
                {
                    kv.Value.EnableInClassList("ec-active", on);
                    kv.Value.MarkDirtyRepaint();
                }
            }
            railScroll.MarkDirtyRepaint();
        }

        static string FormatCompact(int count)
        {
            if (count >= 10000) return (count / 10000.0).ToString("0.#") + "万";
            return count.ToString("N0");
        }

        public void Dispose()
        {
            StopAllAnimations();
            DisposeMaps();
        }

        void DisposeMaps()
        {
            infoboxMap?.Dispose(); infoboxMap = null;
            sectionMap?.Dispose(); sectionMap = null;
        }
    }
}
