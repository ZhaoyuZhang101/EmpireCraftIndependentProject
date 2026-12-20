using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 万国史馆：外框与总目照外壳的样式按像素画(ShellFrame / Pane)，词条正文是一篇长文，
    // 用 Arc 部件排版后由 ShellSkin 换装。
    //   - 总目：左栏按文明分类，右边三列政权卡，检索、存亡、排序、翻页都在页首一行。
    //   - 词条：左栏十三章目录随滚动同步高亮；历史按「君主时期 - 第 X 年」编年；
    //     历史疆域图可切换时期、播放演进、对比增减、缩放与点选。
    //   - 简体 / 繁體随时切换。
    public sealed class NationWikiWindow : IHudWindow
    {
        const string TraditionalPref = "EmpireCraft.WikiTraditional";

        public VisualElement Root => frame.Root;
        public bool CurrentIsLive => false;
        public bool IsCollapsed => frame.IsCollapsed;
        public HudFloatingPanel Floating => frame.Floating;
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

        readonly ShellFrame frame;
        readonly Label fwdBtn, scriptBtn, tocLabel;
        readonly VisualElement backToTocBtn, contentHost;
        readonly ScrollView mainScroll;
        Pane indexPage;
        int indexPageNumber;

        readonly Stack<int> backStack = new Stack<int>();
        readonly Stack<int> forwardStack = new Stack<int>();
        readonly Dictionary<string, VisualElement> sectionAnchors = new Dictionary<string, VisualElement>();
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

            frame = new ShellFrame("nation_wiki", T("万国史馆"), "open_book", close, NavigateBack);
            Root.AddToClassList("ec-shell-flow");
            scriptBtn = frame.AddButton(traditional ? "繁體" : "简体", 52f, ToggleScript, "切换简体中文 / 繁體中文");
            fwdBtn = frame.AddButton(T("前进 ›"), 64f, NavigateForward);

            mainScroll = frame.Main;
            mainScroll.verticalScroller.valueChanged += _ => OnMainScrolled();
            contentHost = new VisualElement();
            contentHost.style.width = ShellFrame.FlowWidth;
            mainScroll.Add(contentHost);

            var toc = frame.Window.Sub(ShellFrame.Width - 120f, ShellFrame.Height - 56f, 84f, 30f).Style(ShellStyle.Button);
            tocLabel = toc.Text(T("↑ 目录"), 0f, 0f, 84f, 30f, ShellColors.Hex(0xFFE9B8), 15f, TextAnchor.MiddleCenter);
            toc.Hit(0f, 0f, 84f, 30f, () => ScrollToElement(tocAnchorElement));
            backToTocBtn = toc.Root;
            backToTocBtn.name = "ecWikiBackToToc";
            backToTocBtn.AddToClassList("ec-hidden");
        }

        string T(string s) => ChineseScript.Format(s, traditional);

        public void SetTraditional(bool value)
        {
            if (traditional == value) return;
            traditional = value;
            PlayerPrefs.SetInt(TraditionalPref, traditional ? 1 : 0);
            scriptBtn.text = traditional ? "繁體" : "简体";
            fwdBtn.text = T("前进 ›");
            tocLabel.text = T("↑ 目录");
            RebuildPreservingScroll();
        }

        void ToggleScript() => SetTraditional(!traditional);

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null) => frame.AttachFloating(container, onCollapsedChanged);

        public void SetCollapsed(bool collapsed)
        {
            if (collapsed) StopTimelapse();
            frame.SetCollapsed(collapsed);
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
            indexPageNumber = 0;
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
            frame.CanGoBack = backStack.Count > 0 || currentPolityId >= 0;
            fwdBtn.parent.visible = forwardStack.Count > 0;
        }

        void Rebuild()
        {
            StopTimelapse();
            DisposeMaps();
            contentHost.Clear();
            indexPage?.Root.RemoveFromHierarchy();
            indexPage = null;
            mainScroll.style.display = DisplayStyle.Flex;
            sectionAnchors.Clear();
            periodAnchors.Clear();
            sectionOrder.Clear();
            miniMilestoneChips.Clear();
            bigMilestoneChips.Clear();
            bigDiffChip = null; bigPlayChip = null; bigLegendHost = null;
            miniCaptionLabel = null; bigCaptionLabel = null;
            tocAnchorElement = null;
            activeArticle = null;
            backToTocBtn.AddToClassList("ec-hidden");
            frame.SetTitle(T("万国史馆"));
            frame.SetNation(ShellArt.DefaultNation, null);
            Floating?.SetPillContent("open_book", T("万国史馆"));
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
            ShellSkin.Apply(contentHost);
        }

        static Label Say(string text, string tone = "m") => Arc.Verdict(text, tone);

        // ───────── 总目 ─────────
        void BuildIndexView(EmpireWorld w, WikiIndexModel index)
        {
            var rail = ShellRail.Of("open_book", T("万国史馆"), T($"古今 {index.Entries.Count} 国"));
            foreach (var (key, label, count) in index.CultureTabs)
            {
                string k = key;
                rail.Nav("culture_" + k, string.IsNullOrEmpty(k) ? "globe" : "temple", label, count.ToString(), false, () =>
                {
                    cultureFilter = k;
                    indexPageNumber = 0;
                    Rebuild();
                }, cultureFilter == k);
            }
            frame.DrawRail(rail, null, null);

            mainScroll.style.display = DisplayStyle.None;
            var page = indexPage = frame.Window.Sub(ShellFrame.MainLeft, ShellFrame.BodyTop, ShellFrame.MainWidth, ShellFrame.BodyHeight);
            page.Root.name = "ecWikiIndex";
            Pane.BeginScope("nation_wiki/index/");

            // 页首一行：检索、存亡、次序、翻页
            void Pick(Action change) { change(); indexPageNumber = 0; Rebuild(); }
            page.Search(0f, 0f, 190f, searchQuery, T("国名 / 文明 / 家族"), text => Pick(() => searchQuery = text));
            float at = 200f;
            string[] statusNames = { "全部", "现存", "已亡" };
            at += page.Chips(at, 0f, statusNames.Select((name, i) => (T(name), statusFilter == i, (Action)(() => Pick(() => statusFilter = i)))).ToArray()) + 22f;
            page.Text(T("排序"), at, 0f, 34f, 30f, ShellColors.Muted, 14f);
            string[] sorts = { "极盛疆域", "人口", "国祚", "立国先后" };
            page.Chips(at + 38f, 0f, sorts.Select((name, i) => (T(name), indexSort == i, (Action)(() => Pick(() => indexSort = i)))).ToArray());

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

            // 现存的在前，亡国在后
            var living = filtered.OrderByDescending(e => e.Alive);
            List<WikiIndexEntry> entries;
            switch (indexSort)
            {
                case 1: entries = living.ThenByDescending(e => Math.Max(e.CurrentPopulation, e.PeakPopulation)).ThenBy(e => e.PolityId).ToList(); break;
                case 2: entries = living.ThenByDescending(e => e.DurationYears).ThenByDescending(e => e.PeakProvinces).ToList(); break;
                case 3: entries = living.ThenBy(e => e.FoundedYear).ThenBy(e => e.PolityId).ToList(); break;
                default: entries = living.ThenByDescending(e => e.PeakProvinces).ThenByDescending(e => e.PeakPopulation).ToList(); break;
            }
            if (entries.Count == 0)
            {
                page.Sub(0f, 38f, page.W, page.H - 38f).Style(ShellStyle.Card).Empty("open_book", T("当前筛选条件下暂无符合的国家记录。"));
                return;
            }

            const int columns = 3, rows = 6;
            const float gap = 8f, top = 38f;
            int pages = (entries.Count + columns * rows - 1) / (columns * rows);
            indexPageNumber = Mathf.Clamp(indexPageNumber, 0, pages - 1);
            page.Pager(page.W, 2f, indexPageNumber, pages, to => { indexPageNumber = to; Rebuild(); });
            float width = (page.W - gap * (columns - 1)) / columns, height = (page.H - top - gap * (rows - 1)) / rows;
            int first = indexPageNumber * columns * rows;
            for (int i = first; i < entries.Count && i < first + columns * rows; i++)
            {
                int cell = i - first;
                DrawIndexCard(w, page.Sub(cell % columns * (width + gap), top + cell / columns * (height + gap), width, height), entries[i]);
            }
        }

        void DrawIndexCard(EmpireWorld w, Pane card, WikiIndexEntry e)
        {
            int pid = e.PolityId;
            card.Style(ShellStyle.Card);
            card.Root.AddToClassList("ec-wiki-icard");
            const float left = 112f;
            float wide = card.W - left - 11f;
            var flag = card.Picture(PolityFlagTexture(w, pid, false), 11f, (card.H - 64f) / 2f, 90f, 64f);
            if (!e.Alive) flag.style.unityBackgroundImageTintColor = new Color(.62f, .62f, .62f, 1f);
            string state = T(e.Alive ? "现存" : "已亡");
            float tag = Pane.TextWidth(state, 13f) + 2f;
            card.Text(e.Name, left, 9f, wide - tag - 6f, 24f, e.Alive ? ShellColors.Gold : ShellColors.Text, 17f);
            card.Text(state, left + wide - tag, 9f, tag, 24f, e.Alive ? ShellColors.Green : ShellColors.Muted, 13f, TextAnchor.MiddleRight);
            string clan = string.IsNullOrEmpty(e.RulingClan) ? e.RegimeName : $"{e.RegimeName} · {e.RulingClan}";
            card.Text(T($"{e.CultureName} · {clan}"), left, 34f, wide, 20f, ShellColors.Muted, 14f);
            card.Text(e.Lifespan, left, 55f, wide, 20f, ShellColors.Text, 14f);
            int pop = e.Alive ? e.CurrentPopulation : e.PeakPopulation;
            card.Text(T(e.Alive ? $"{e.CurrentProvinces} 省 · 极盛 {e.PeakProvinces} 省 · {FormatCompact(pop)}人" : $"极盛 {e.PeakProvinces} 省 · {FormatCompact(pop)}人"),
                left, 76f, wide, 20f, ShellColors.Cyan, 14f);
            card.Hit(0f, 0f, card.W, card.H, () => OpenArticle(pid));
        }

        // ───────── 词条 ─────────
        static string ChapterIcon(string id)
        {
            switch (id)
            {
                case "history": return "open_book";
                case "disasters": return "fire";
                case "wars": return "swords";
                case "territory": return "hud_atlas";
                case "polity": return "governance";
                case "diplomacy": return "envoy";
                case "military": return "shield";
                case "population": return "people";
                case "economy": return "money_bag";
                case "culture": return "temple";
                case "dynasty": return "banners";
                case "rulers": return "crown";
                default: return "list";
            }
        }

        // 左栏：旗、国名、国祚，十三章目录，底下回总目与定位疆域
        void DrawArticleRail()
        {
            var art = activeArticle;
            if (art == null) return;
            var w = getWorld?.Invoke();
            var rail = new ShellRail
            {
                Centered = true, Flag = PolityFlagTexture(w, art.PolityId, false), Name = art.Title, Line = art.Lifespan.Split('（')[0].Trim(),
                Nation = ShellArt.NationOf(w, art.PolityId, art.Color), Title = art.Title,
                Facts = $"{art.Lifespan}\n{art.CultureName} · {art.RegimeName}" + (string.IsNullOrEmpty(art.RulingClan) ? "" : " · " + art.RulingClan)
            };
            foreach (var sec in art.Sections)
            {
                string sid = sec.Id;
                string count = sid == "history" ? sec.Eras.Count.ToString()
                    : sid == "wars" && sec.Wars.Count > 0 ? sec.Wars.Count.ToString()
                    : sid == "rulers" && sec.EmperorRows.Count > 0 ? sec.EmperorRows.Count.ToString()
                    : null;
                rail.Nav(sid, ChapterIcon(sid), sid == "territory" ? T("疆域区划") : sec.Title, count, false, () => JumpToChapter(sid), sid == activeChapterId);
            }
            rail.Foot.Add(("list", T("回到总目"), () => OpenIndex(""), null));
            if (art.Alive && art.RealmId >= 0 && onFocusRealm != null)
            {
                int rid = art.RealmId;
                rail.Foot.Add(("hud_atlas", T("定位疆域"), () => onFocusRealm(rid), null));
            }
            frame.DrawRail(rail, null, null);
        }

        void BuildArticleView(EmpireWorld w, WikiArticleModel art)
        {
            frame.SetTitle(T("万国史馆") + " · " + art.Title);
            frame.SetNation(ShellArt.NationOf(w, art.PolityId, art.Color), PolityFlagTexture(w, art.PolityId, false));
            foreach (var sec in art.Sections) sectionOrder.Add(sec.Id);
            DrawArticleRail();

            // 页首一行：前身后继在左，几个要紧的数在右
            var links = new List<(string, bool, Action)>();
            if (art.Predecessor != null) { int id = art.Predecessor.PolityId; links.Add((T("‹ 前身：") + art.Predecessor.Label, false, () => OpenArticle(id))); }
            if (art.Successor != null) { int id = art.Successor.PolityId; links.Add((T("后继：") + art.Successor.Label + " ›", false, () => OpenArticle(id))); }
            if (links.Count == 0) links.Add((art.Subtitle, false, null));
            var head = ShellFrame.Strip(contentHost, 30f);
            head.Root.name = "ecWikiHead";
            head.Head(links.ToArray(),
                ("hud_atlas", T(art.Alive ? $"{art.CurrentProvinces} 省 · 极盛 {art.PeakProvinces}" : $"极盛 {art.PeakProvinces} 省"), ShellColors.Text, T("疆域")),
                ("people", T(FormatCompact(art.PeakPopulation)), ShellColors.Text, T("极盛人口")),
                ("swords", T($"{art.WarsWon} 胜 {art.WarsLost} 败"), art.WarsLost > art.WarsWon ? ShellColors.Red : ShellColors.Green, T("历战战绩")));

            // --- Top Two-Column Wikipedia Area: Left (Overview + In-Article TOC + Ch 1–3) | Right (Infobox) ---
            var topRow = new VisualElement();
            topRow.AddToClassList("ec-wiki-top");
            var leftCol = new VisualElement();
            leftCol.AddToClassList("ec-wiki-maincol");
            var rightCol = new VisualElement();
            rightCol.AddToClassList("ec-wiki-infocol");

            // Lead Overview Card + Clickable 2-Column TOC
            var leadCard = ShellFrame.Card(T("总览"), "open_book", Arc.Badge(T(art.Alive ? "现存" : "已亡"), art.Alive ? "g" : "m"));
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
                infoboxMap = new HistoricalMapView(w.Width, w.Height, 268, 158, 1, interactivePanZoom: false, tightFraming: true, terrainWorld: w.Map);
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

            var card = ShellFrame.Card($"{sec.Number}. {sec.Title}", ChapterIcon(sec.Id), headTag);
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
                    sectionMap = new HistoricalMapView(w.Width, w.Height, 950, 392, 1, interactivePanZoom: true, tightFraming: false, terrainWorld: w.Map);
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
                if (!string.IsNullOrEmpty(sec.Verdict)) card.Add(Say(sec.Verdict));
                return card;
            }

            // Section 1: Monarch-Period–Year History ("君主时期 - 第 X 年" / monarchless "第 X 年")
            if (sec.Id == "history")
            {
                BuildHistoryContent(card, art, sec);
                if (!string.IsNullOrEmpty(sec.Verdict)) card.Add(Say(sec.Verdict));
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
                card.Add(Say(sec.Verdict));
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
                        wrap.Add(Say(era.Verdict, era.IsAbnormal ? "r" : "m"));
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
                bool whole = target.ClassListContains("ec-card");
                ShellSkin.Frame(target, whole ? ShellStyle.CardOn : ShellStyle.CellOn);
                target.schedule.Execute(() => ShellSkin.Frame(target, whole ? ShellStyle.Card : ShellStyle.None)).ExecuteLater(650);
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
            if (string.IsNullOrEmpty(id) || activeChapterId == id) return;
            activeChapterId = id;
            DrawArticleRail();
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
