using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Lacquer ("漆器朱") Multi-Civilization Schools & Lineage Tree Window ("百家学派馆"):
    //   - Strictly follows docs/design/ui-style.md:
    //       * Hard pixel edges (zero border-radius), Lacquer nine-slice frames/buttons/badges/wells,
    //       * Fusion Pixel 12/16/24 bitmap hierarchy (zero bold, zero italic), 4/8/12 spacing,
    //       * 220px left rail (Arc.IdCard + scope selector + 4-page menu + summary),
    //       * Equal KpiRow, equal 2-col Arc.Grid(2), right-aligned numbers, orange Arc.Verdict.
    //   - Features:
    //       * 7 Civilization Circles × 37 native historical schools (Huaxia + World civilizations),
    //       * Religion as a subsystem of Schools (strongest school automatically becomes State Religion),
    //       * Cross-school / cross-civilization mutual influence edges (思想会通 / 启迪借鉴 / 论争激荡),
    //       * Cross-civilization foreign school adoption (natural diffusion + player Royal Decree button),
    //       * True interactive pixel-Lacquer Visual Lineage Tree (传承谱系树) with orthogonal 2px connectors,
    //         preserved deceased ancestors, sitting master, and branching disciples!
    public sealed class AW3SchoolsWindow : IHudWindow
    {
        const string TraditionalPref = "EmpireCraft.WikiTraditional";

        public VisualElement Root { get; }
        public bool CurrentIsLive => true;
        public bool IsCollapsed => floating != null && floating.IsCollapsed;
        public HudFloatingPanel Floating => floating;
        public bool IsTraditional => traditional;
        public int CurrentPage => currentPage;
        public int FocusedRealmId => focusedRealmId;
        public string SelectedSchoolId => selectedSchoolId;
        public int SelectedTreePersonId => selectedTreePersonId;
        public AW3CivCircle? CivFilter => civFilter;

        readonly Func<EmpireWorld> getWorld;
        readonly Action close;
        readonly Action<int> onFocusRealm;
        readonly Action<int> onFocusTile;
        readonly Action<int> onOpenPerson;
        readonly Action<AW3SchoolDebateRecord> onOpenInterior;

        readonly VisualElement titleBar, scriptBtn;
        readonly Label titleLabel;
        readonly ScrollView railScroll, mainScroll;
        readonly VisualElement railHost, contentHost;
        HudFloatingPanel floating;

        bool traditional;
        int currentPage; // 0=Overview, 1=Lineage Tree, 2=Guests, 3=Debates
        int focusedRealmId = -1; // -1 = World view ("天下")
        bool realmScope;
        AW3CivCircle? civFilter; // null = All civilizations
        string selectedSchoolId = AW3SchoolId.Ru;
        int selectedTreePersonId = -1;
        bool compactTreeMode;
        int guestFilter; // 0=all, 1=active, 2=historical
        string debateTopicFilter = "";
        long selectedDebateId = -1;
        string lastStatusNote = "";

        static readonly Color32 AxisLivelihood = new Color32(101, 214, 110, 255);
        static readonly Color32 AxisWar = new Color32(226, 103, 90, 255);
        static readonly Color32 AxisAggression = new Color32(240, 160, 80, 255);
        static readonly Color32 AxisPeace = new Color32(127, 216, 234, 255);
        static readonly Color32 AxisOrder = new Color32(214, 172, 78, 255);
        static readonly Color32 AxisCommerce = new Color32(198, 152, 74, 255);
        static readonly Color32 AxisTech = new Color32(142, 184, 224, 255);
        static readonly Color32 ShareRestColor = new Color32(78, 64, 58, 255);

        // Lacquer Pixel Lineage Tree palette (zero blur, hard 2px edges)
        static readonly Color32 TreeWellBg = new Color32(22, 17, 15, 255);
        static readonly Color32 TreeWellBorder = new Color32(79, 64, 55, 255);
        static readonly Color32 SpineLineColor = new Color32(214, 172, 78, 255);
        static readonly Color32 BranchLineColor = new Color32(122, 104, 92, 255);
        static readonly Color32 NodeCurBg = new Color32(48, 35, 26, 255);
        static readonly Color32 NodeCurBorder = new Color32(224, 180, 82, 255);
        static readonly Color32 NodeCanonBg = new Color32(41, 31, 25, 255);
        static readonly Color32 NodeCanonBorder = new Color32(176, 134, 62, 255);
        static readonly Color32 NodeDeadBg = new Color32(29, 25, 23, 255);
        static readonly Color32 NodeDeadBorder = new Color32(107, 95, 88, 255);
        static readonly Color32 NodeDiscBg = new Color32(34, 27, 23, 255);
        static readonly Color32 NodeDiscBorder = new Color32(92, 76, 66, 255);
        static readonly Color32 NodeSelectedBorder = new Color32(246, 218, 128, 255);
        static readonly Color32 TextIvory = new Color32(244, 234, 213, 255);
        static readonly Color32 TextMuted = new Color32(166, 151, 138, 255);
        static readonly Color32 TextGold = new Color32(224, 184, 96, 255);

        public AW3SchoolsWindow(
            Func<EmpireWorld> getWorld,
            Action close,
            Action<int> onFocusRealm = null,
            Action<int> onFocusTile = null,
            Action<int> onOpenPerson = null,
            Action<AW3SchoolDebateRecord> onOpenInterior = null)
        {
            this.getWorld = getWorld;
            this.close = close;
            this.onFocusRealm = onFocusRealm;
            this.onFocusTile = onFocusTile;
            this.onOpenPerson = onOpenPerson;
            this.onOpenInterior = onOpenInterior;
            traditional = PlayerPrefs.GetInt(TraditionalPref, 0) == 1;

            Root = new VisualElement();
            Root.AddToClassList("ec-frame");
            Root.AddToClassList("ec-win");
            Root.AddToClassList("ec-arc");

            titleBar = new VisualElement { tooltip = T("按住标题栏可拖动窗口") };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon("iconHistory"));
            titleLabel = Hud.Text(T("百家学派馆"), "ec-win-title");
            titleBar.Add(titleLabel);

            scriptBtn = Hud.Button("ec-win-script", null, traditional ? "繁體" : "简体", ToggleScript);
            scriptBtn.tooltip = "切换简体中文 / 繁體中文";
            titleBar.Add(scriptBtn);
            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", close));
            Root.Add(titleBar);

            var body = new VisualElement();
            body.AddToClassList("ec-win-body");

            railScroll = new ScrollView(ScrollViewMode.Vertical);
            railScroll.AddToClassList("ec-arc-rail");
            railScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            railHost = new VisualElement();
            railScroll.Add(railHost);

            mainScroll = new ScrollView(ScrollViewMode.Vertical);
            mainScroll.AddToClassList("ec-win-main");
            mainScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            contentHost = new VisualElement();
            mainScroll.Add(contentHost);

            body.Add(railScroll);
            body.Add(mainScroll);
            Root.Add(body);
        }

        string T(string s) => ChineseScript.Format(s ?? "", traditional);

        public void SetTraditional(bool value)
        {
            if (traditional == value) return;
            traditional = value;
            PlayerPrefs.SetInt(TraditionalPref, traditional ? 1 : 0);
            Hud.SetText(scriptBtn, traditional ? "繁體" : "简体");
            titleLabel.text = T("百家学派馆");
            Refresh();
        }

        void ToggleScript() => SetTraditional(!traditional);

        public void SetCivFilter(AW3CivCircle? civ)
        {
            civFilter = civ;
            Refresh();
        }

        public void SetFocusRealm(int realmId, bool preferRealmScope = true)
        {
            focusedRealmId = realmId;
            realmScope = preferRealmScope && realmId >= 0;
            lastStatusNote = "";
            var w = getWorld?.Invoke();
            if (w != null)
            {
                var snap = realmScope ? AW3SchoolAdapter.GetRealmSnapshot(w, realmId) : null;
                if (snap != null && !string.IsNullOrEmpty(snap.DominantSchoolId))
                    selectedSchoolId = snap.DominantSchoolId;
                else
                {
                    var ranked = AW3SchoolAdapter.GetSchoolsRanked(w);
                    if (ranked.Count > 0) selectedSchoolId = ranked[0].SchoolId;
                }
                selectedTreePersonId = -1;
            }
            Refresh();
        }

        public void SelectSchool(string schoolId, bool jumpToLineage = true)
        {
            if (string.IsNullOrEmpty(schoolId)) return;
            selectedSchoolId = schoolId;
            selectedTreePersonId = -1;
            lastStatusNote = "";
            if (jumpToLineage) currentPage = 1;
            mainScroll.scrollOffset = Vector2.zero;
            Refresh();
        }

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            floating = new HudFloatingPanel(
                "aw3_schools",
                Root,
                container,
                titleBar,
                "iconHistory",
                T("百家学派馆"),
                rightAligned: false,
                bottomAligned: false,
                dragOnPanelSurface: false,
                persist: false,
                onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed)
        {
            floating?.SetCollapsed(collapsed, save: false);
        }

        public void Show(int page)
        {
            currentPage = Mathf.Clamp(page, 0, 3);
            mainScroll.scrollOffset = Vector2.zero;
            Refresh();
        }

        public void Refresh()
        {
            var w = getWorld?.Invoke();
            Vector2 oldMain = mainScroll.scrollOffset;
            Vector2 oldRail = railScroll.scrollOffset;
            railHost.Clear();
            contentHost.Clear();

            if (w == null)
            {
                contentHost.Add(Arc.Empty(T("世界尚在初始化中。")));
                return;
            }

            Realm focusRealm = focusedRealmId >= 0 && focusedRealmId < w.Realms.Count ? w.Realms[focusedRealmId] : null;
            if (focusRealm == null || !focusRealm.Alive) { focusRealm = null; realmScope = false; }
            int activeRealmId = realmScope && focusRealm != null ? focusRealm.Id : -1;

            var ranked = AW3SchoolAdapter.GetSchoolsRanked(w);
            if (ranked.Count > 0 && !w.AW3.Schools.Schools.ContainsKey(selectedSchoolId ?? ""))
                selectedSchoolId = ranked[0].SchoolId;

            BuildRail(w, focusRealm, activeRealmId, ranked);

            switch (currentPage)
            {
                case 0: BuildOverviewPage(w, focusRealm, activeRealmId, ranked); break;
                case 1: BuildLineagePage(w, focusRealm, ranked); break;
                case 2: BuildGuestsPage(w, focusRealm, activeRealmId); break;
                case 3: BuildDebatesPage(w, focusRealm, activeRealmId); break;
            }

            mainScroll.scrollOffset = oldMain;
            railScroll.scrollOffset = oldRail;
        }

        // ---------- Left Rail (220px) ----------

        void BuildRail(EmpireWorld w, Realm focusRealm, int activeRealmId, List<AW3SchoolRecord> ranked)
        {
            var st = w.AW3.Schools;
            AW3RealmSchoolSnapshot snap = activeRealmId >= 0 ? AW3SchoolAdapter.GetRealmSnapshot(w, activeRealmId) : null;
            var activeCivs = ranked.Select(r => AW3SchoolCatalog.SchoolCivCircle(r.SchoolId)).Distinct().Count();
            var allEdges = AW3SchoolAdapter.GetInfluenceEdges(w);
            var allAdopted = AW3SchoolAdapter.GetAllAdoptedSchools(w, activeOnly: true);

            string cardTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("万邦诸子");
            string domName = snap != null && !string.IsNullOrEmpty(snap.DominantSchoolId)
                ? AW3SchoolCatalog.SchoolName(snap.DominantSchoolId)
                : (ranked.Count > 0 ? AW3SchoolCatalog.SchoolName(ranked[0].SchoolId) : T("尚待兴起"));
            string relName = snap != null && !string.IsNullOrEmpty(snap.StateReligionName)
                ? snap.StateReligionName
                : (ranked.Count > 0 ? AW3SchoolCatalog.SchoolReligionTitle(ranked[0].SchoolId) : T("未立国教"));

            bool hasAdopted = snap != null && !string.IsNullOrEmpty(snap.AdoptedSchoolId);
            bool contending = snap != null ? snap.Contending : ranked.Count >= 3;
            string orthoId = snap != null ? snap.OrthodoxSchoolId : "";
            Label stateBadge = hasAdopted
                ? Arc.Badge(T("采纳" + snap.AdoptedFromCivName), "y")
                : !string.IsNullOrEmpty(orthoId)
                    ? Arc.Badge(T("定于一尊"), "y")
                    : contending
                        ? Arc.Badge(T("百家争鸣"), "c")
                        : Arc.Badge(T("学派初兴"), "m");

            uint? flagColor = activeRealmId >= 0 && focusRealm != null ? (uint?)focusRealm.Color : null;
            string flagText = activeRealmId >= 0 && focusRealm != null && !string.IsNullOrEmpty(focusRealm.Name)
                ? focusRealm.Name.Substring(0, 1) : null;
            string line1 = activeRealmId >= 0
                ? T($"国教：{relName}（{domName}）")
                : T($"主派：{domName} · {activeCivs} 文明圈");
            string line2 = T($"第 {w.Year} 年 · 已兴 {ranked.Count} / {AW3SchoolCatalog.Schools.Count} 派");
            railHost.Add(Arc.IdCard(cardTitle, line1, line2, flagColor, flagText, stateBadge));

            if (focusRealm != null)
            {
                var scopeRow = Arc.Row(
                    Arc.Grow(Arc.Chip(T("天下"), !realmScope, () => { realmScope = false; Refresh(); }), 1),
                    Arc.Grow(Arc.Chip(T(focusRealm.Name), realmScope, () => { realmScope = true; Refresh(); }), 1));
                scopeRow.style.marginTop = 4;
                scopeRow.style.marginBottom = 4;
                railHost.Add(scopeRow);
            }

            railHost.Add(Arc.MenuHead(T("学派卷册")));
            int activeGuests = AW3SchoolAdapter.GetGuestMinisters(w, activeRealmId, activeOnly: true).Count;
            int debateCount = AW3SchoolAdapter.GetRecentDebates(w, activeRealmId, limit: 200).Count;
            var menu = new VisualElement();
            menu.Add(Arc.MenuItem("TabInstitutions", T("学派与国教"), ranked.Count.ToString(), currentPage == 0, () => Show(0)));
            menu.Add(Arc.MenuItem("TabDynasty", T("传承谱系树"), st.SpawnedCanonicalMasters.Count.ToString(), currentPage == 1, () => Show(1)));
            menu.Add(Arc.MenuItem("diplomacy", T("游学客卿"), activeGuests.ToString(), currentPage == 2, () => Show(2)));
            menu.Add(Arc.MenuItem("iconHistory", T("学派辩论"), debateCount.ToString(), currentPage == 3, () => Show(3)));
            railHost.Add(menu);

            var summary = Arc.Card(T("万邦文教要览"), "famous_talents");
            summary.Add(Arc.Kv(T("先贤降世"), $"{st.SpawnedCanonicalMasters.Count} / {AW3SchoolCatalog.Masters.Count}", 0, "y"));
            summary.Add(Arc.Kv(T("兴起文明"), $"{activeCivs} / {AW3SchoolCatalog.AllCivCircles.Length}", 1, "c"));
            summary.Add(Arc.Kv(T("跨派交融"), allEdges.Count.ToString(), 2, allEdges.Count > 0 ? "g" : "m"));
            summary.Add(Arc.Kv(T("采纳外邦"), allAdopted.Count.ToString(), 3, allAdopted.Count > 0 ? "y" : "m"));
            railHost.Add(summary);
        }

        // ---------- Page 0: 学派与国教总览 ----------

        void BuildOverviewPage(EmpireWorld w, Realm focusRealm, int activeRealmId, List<AW3SchoolRecord> ranked)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下万邦");
            contentHost.Add(Arc.PageHead(T("学派与国教总览"), T($"{scopeTitle}：诸文明学派争鸣，最强学派衍生国教并跨邦交融")));

            // Civilization circle filter bar
            contentHost.Add(BuildCivFilterRow(w, ranked, includeAll: true));

            var filteredRanked = civFilter.HasValue
                ? ranked.Where(r => AW3SchoolCatalog.SchoolCivCircle(r.SchoolId) == civFilter.Value).ToList()
                : ranked;
            var academies = AW3SchoolAdapter.GetRealmAcademies(w, activeRealmId);
            var activeGuests = AW3SchoolAdapter.GetGuestMinisters(w, activeRealmId, activeOnly: true);
            var debates = AW3SchoolAdapter.GetRecentDebates(w, activeRealmId, limit: 160);
            var snap = activeRealmId >= 0 ? AW3SchoolAdapter.GetRealmSnapshot(w, activeRealmId) : null;
            var allEdges = AW3SchoolAdapter.GetInfluenceEdges(w);
            var allAdopted = AW3SchoolAdapter.GetAllAdoptedSchools(w, activeOnly: true);

            if (activeRealmId >= 0 && snap != null)
            {
                string stateRel = !string.IsNullOrEmpty(snap.StateReligionName) ? snap.StateReligionName : T("未立");
                string adoptKpi = !string.IsNullOrEmpty(snap.AdoptedSchoolId)
                    ? $"{snap.AdoptedFromCivName}·{AW3SchoolCatalog.SchoolShortName(snap.AdoptedSchoolId)}"
                    : T("本邦正统");
                contentHost.Add(Arc.KpiRow(
                    (T("本国国教"), T(stateRel), "y", true),
                    (T("外邦采纳"), T(adoptKpi), !string.IsNullOrEmpty(snap.AdoptedSchoolId) ? "g" : "m", false),
                    (T("书院学舍"), academies.Count + T(" 处"), "c", false),
                    (T("历届辩论"), debates.Count + T(" 场"), "o", false)));
            }
            else
            {
                int activeCivs = ranked.Select(r => AW3SchoolCatalog.SchoolCivCircle(r.SchoolId)).Distinct().Count();
                contentHost.Add(Arc.KpiRow(
                    (T("已兴学派"), filteredRanked.Count + T(" 派"), "y", true),
                    (T("兴起文明"), activeCivs + T(" 圈"), "c", false),
                    (T("学派交融"), allEdges.Count + T(" 脉"), allEdges.Count > 0 ? "g" : "m", false),
                    (T("外邦采纳"), allAdopted.Count + T(" 国"), allAdopted.Count > 0 ? "o" : "m", false)));
            }

            var grid = Arc.Grid(2);

            // Card 1: School Prestige, Native Civ & State Religion
            string badgeStr = snap != null && !string.IsNullOrEmpty(snap.StateReligionName)
                ? T("国教·" + snap.StateReligionName)
                : (filteredRanked.Count >= 3 ? T("百家争鸣") : T("初开宗派"));
            var shareCard = Arc.InfoCard(T("学派格局与衍生国教"), "TabInstitutions",
                Arc.Badge(badgeStr, snap != null && !string.IsNullOrEmpty(snap.StateReligionName) ? "y" : "c"));
            if (filteredRanked.Count == 0)
            {
                shareCard.Add(Arc.Verdict(T("该文明圈尚在蓄势，数载后将有先贤开宗立派、衍生国教。"), "m"));
            }
            else
            {
                var shareParts = new List<(string name, double value, Color color)>();
                if (snap != null && snap.SchoolShares.Count > 0 && !civFilter.HasValue)
                {
                    foreach (var kv in snap.SchoolShares.OrderByDescending(x => x.Value))
                    {
                        var def = AW3SchoolCatalog.FindSchool(kv.Key);
                        string civTag = def != null && def.OriginCivCircle != snap.NativeCivCircle
                            ? AW3SchoolCatalog.CivCircleShortName(def.OriginCivCircle) + "·" : "";
                        shareParts.Add((T(civTag + (def?.Name ?? kv.Key)), kv.Value, SchoolColor(kv.Key)));
                    }
                }
                else
                {
                    foreach (var s in filteredRanked)
                        shareParts.Add((T(AW3SchoolCatalog.SchoolName(s.SchoolId)), Math.Max(1.0, s.Prestige), SchoolColor(s.SchoolId)));
                }
                shareCard.Add(BuildColoredShareBar(shareParts, 5));

                var list = Arc.ListBlock();
                var displayList = (snap != null && snap.SchoolShares.Count > 0 && !civFilter.HasValue)
                    ? snap.SchoolShares.OrderByDescending(kv => kv.Value)
                        .Select(kv => w.AW3.Schools.Schools.TryGetValue(kv.Key, out var sr) ? sr : null)
                        .Where(sr => sr != null).Take(6).ToList()
                    : filteredRanked.Take(6).ToList();

                foreach (var s in displayList)
                {
                    string sid = s.SchoolId;
                    var def = AW3SchoolCatalog.FindSchool(sid);
                    string civShort = def != null ? AW3SchoolCatalog.CivCircleShortName(def.OriginCivCircle) : "诸子";
                    string sTitle = T($"{civShort}·{AW3SchoolCatalog.SchoolName(sid)}");
                    bool isStateRel = snap != null && string.Equals(snap.StateReligionSchoolId, sid, StringComparison.Ordinal);
                    bool isAdopted = snap != null && string.Equals(snap.AdoptedSchoolId, sid, StringComparison.Ordinal);
                    string relTag = isStateRel ? T("国教·" + AW3SchoolCatalog.SchoolReligionTitle(sid))
                        : isAdopted ? T("采纳外邦")
                        : T(AW3SchoolCatalog.SchoolReligionTitle(sid));
                    string relTone = isStateRel ? "g" : isAdopted ? "y" : "c";
                    string shareVal = snap != null && snap.SchoolShares.TryGetValue(sid, out float sh)
                        ? T($"{sh * 100f:0}% · 声望 {s.Prestige:0}")
                        : T($"声望 {s.Prestige:0} · {s.TotalFollowers} 徒");
                    Arc.ListRow(list, sTitle, Arc.Badge(relTag, relTone), shareVal, null, SchoolColor(sid), null,
                        () => SelectSchool(sid, jumpToLineage: true));
                }
                shareCard.Add(list);
                string verdictTxt = snap != null && !string.IsNullOrEmpty(snap.StateReligionName)
                    ? T($"{focusRealm.Name}以「{AW3SchoolCatalog.SchoolName(snap.StateReligionSchoolId)}」势冠全国，自然奉「{snap.StateReligionName}」为国教；点学派阅谱系树。")
                    : T($"各文明皆有本土学派，一国最强之学派即为其国教；点任一学派可查阅其传承谱系树。");
                shareCard.Add(Arc.Verdict(verdictTxt));
            }
            Arc.GridAdd(grid, shareCard);

            // Card 2: 7-Axis AI Policy Inclination
            AW3PolicyWeights weights = snap != null ? snap.ToWeights() : ComputeWorldAverageWeights(w, filteredRanked);
            string trendLabel = snap != null && !string.IsNullOrEmpty(snap.OrthodoxSchoolId)
                ? T("独尊" + AW3SchoolCatalog.SchoolName(snap.OrthodoxSchoolId))
                : (snap != null && snap.Contending || filteredRanked.Count >= 3) ? T("诸子并立") : T("均衡");
            var policyCard = Arc.InfoCard(T("朝政思想倾向"), "TabConstitution", Arc.Badge(trendLabel, "y"));
            policyCard.Add(PolicyMeter(T("民生"), weights.Livelihood, AxisLivelihood));
            policyCard.Add(PolicyMeter(T("军武"), weights.War, AxisWar));
            policyCard.Add(PolicyMeter(T("开拓"), weights.Aggression, AxisAggression));
            policyCard.Add(PolicyMeter(T("弭兵"), weights.Peace, AxisPeace));
            policyCard.Add(PolicyMeter(T("礼法"), weights.Order, AxisOrder));
            policyCard.Add(PolicyMeter(T("食货"), weights.Commerce, AxisCommerce));
            policyCard.Add(PolicyMeter(T("百工"), weights.Technology, AxisTech));
            policyCard.Add(Arc.Verdict(T(DescribePolicyLeaning(weights))));
            Arc.GridAdd(grid, policyCard);

            // Card 3: Cross-Civilization Influence & Foreign Adoption
            int crossCount = allEdges.Count(e => e.CrossCiv);
            var crossCard = Arc.InfoCard(T("跨文明影响与外邦采纳"), "diplomacy",
                Arc.Badge(T($"跨文明 {crossCount} 脉 · 采纳 {allAdopted.Count}"), crossCount > 0 || allAdopted.Count > 0 ? "g" : "m"));
            var cl = Arc.ListBlock();
            foreach (var ad in allAdopted.Take(3))
            {
                var r = ad.RealmId >= 0 && ad.RealmId < w.Realms.Count ? w.Realms[ad.RealmId] : null;
                if (r == null) continue;
                string srcCiv = AW3SchoolCatalog.CivCircleShortName(ad.SourceCivCircle);
                string sid = ad.SchoolId;
                Arc.ListRow(cl,
                    T($"{r.Name} 采纳 {srcCiv}·{AW3SchoolCatalog.SchoolShortName(sid)}"),
                    Arc.Badge(T(AW3SchoolRules.AdoptionSourceName(ad.Source)), "y"),
                    T("第" + YearOf(w, ad.AdoptedMonth) + "年"),
                    null, SchoolColor(sid), null,
                    () => SelectSchool(sid, jumpToLineage: true));
            }
            var shownEdges = civFilter.HasValue
                ? allEdges.Where(e => AW3SchoolCatalog.SchoolCivCircle(e.SourceSchoolId) == civFilter.Value ||
                                      AW3SchoolCatalog.SchoolCivCircle(e.TargetSchoolId) == civFilter.Value).ToList()
                : allEdges;
            foreach (var e in shownEdges.Take(5))
            {
                string srcS = AW3SchoolCatalog.CivCircleShortName(AW3SchoolCatalog.SchoolCivCircle(e.SourceSchoolId)) + "·" + AW3SchoolCatalog.SchoolShortName(e.SourceSchoolId);
                string dstS = AW3SchoolCatalog.CivCircleShortName(AW3SchoolCatalog.SchoolCivCircle(e.TargetSchoolId)) + "·" + AW3SchoolCatalog.SchoolShortName(e.TargetSchoolId);
                string targetSid = e.SourceSchoolId;
                string tone = e.Kind == AW3SchoolInfluenceKind.Syncretism ? "g" : e.Kind == AW3SchoolInfluenceKind.Rivalry ? "o" : "c";
                Arc.ListRow(cl, T($"{srcS} → {dstS}"),
                    Arc.Badge(T(AW3SchoolRules.InfluenceKindName(e.Kind)), tone),
                    T($"强度 {e.Strength:0}"), null, SchoolColor(e.SourceSchoolId), null,
                    () => SelectSchool(targetSid, jumpToLineage: true));
            }
            if (cl.childCount == 0)
                Arc.ListRow(cl, T("列国学派尚在各自扎根，接壤交游后将生跨文明会通"), null, "—");
            crossCard.Add(cl);
            crossCard.Add(Arc.Verdict(allAdopted.Count > 0 || crossCount > 0
                ? T("不同文明学派经由边邑、客卿与辩论相互会通；前往「传承谱系树」可诏令本国采纳任意外邦学派。")
                : T("前往「传承谱系树」浏览他国文明学派，并可主动诏令本国采纳外邦学派。")));
            Arc.GridAdd(grid, crossCard);

            // Card 4: Academies & Latest Pulse (Tiered Multi-Civ Academies + Real-Presence Debates/Exchanges)
            var acadCard = Arc.InfoCard(T("各文明等级学院与传道动态"), "place_city", Arc.Badge(academies.Count + T(" 院"), "c"));
            var al = Arc.ListBlock();
            foreach (var a in academies.Take(4))
            {
                var city = a.CityId >= 0 && a.CityId < w.Cities.Count ? w.Cities[a.CityId] : null;
                int tile = city != null ? city.Tile : -1;
                string tierRank = AW3SchoolCatalog.AcademyTierRankName(a.Level);
                string civShort = AW3SchoolCatalog.CivCircleShortName(a.CivCircle);
                int presentCnt = AW3SchoolAdapter.GetAcademyPresentScholars(w, a.AcademyId).Count;
                Arc.ListRow(al, T(a.Name), Arc.Badge(T($"{civShort}·{tierRank}"), a.Level >= 3 ? "y" : (a.Level == 2 ? "g" : "c")),
                    T($"在场{presentCnt}儒 · {a.StudentTally}生"), null, SchoolColor(a.SchoolId), null,
                    tile >= 0 && onFocusTile != null ? (Action)(() => onFocusTile(tile)) : null);
            }
            foreach (var d in debates.Take(2))
            {
                long did = d.DebateId;
                string tag = d.IsGrandExchange ? T("学院大交流") : T("学院大辩论");
                string venue = !string.IsNullOrEmpty(d.AcademyName) ? d.AcademyName : d.CityName;
                Arc.ListRow(al, T($"{d.TopicName} · {AW3SchoolCatalog.SchoolShortName(d.FirstSchoolId)} × {AW3SchoolCatalog.SchoolShortName(d.SecondSchoolId)}"),
                    Arc.Badge(tag, d.IsGrandExchange ? "g" : "y"), T(venue), null, null, null,
                    () => { selectedDebateId = did; Show(3); });
            }
            if (al.childCount == 0) Arc.ListRow(al, T("尚无建成学院或会讲动态"), null, "—");
            acadCard.Add(al);
            int totalStudents = academies.Sum(a => a.StudentTally);
            int activeTravelCnt = AW3SchoolAdapter.GetActiveJourneys(w, activeRealmId).Count;
            acadCard.Add(Arc.Verdict(academies.Count == 0
                ? T("待先贤开坛设馆后，各文明城邑将兴办一至三阶学院。")
                : T($"共 {academies.Count} 座学院（诸生约 {totalStudents} 人，在途游学 {activeTravelCnt} 队）；所有大辩论与大交流均在学院内双方亲临进行。")));
            Arc.GridAdd(grid, acadCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 宗教为学派之子系统：国内最强学派即奉为国教；点任一学派进入「传承谱系树」")));
        }

        // ---------- Page 1: 传承谱系树 (TRUE Visual Pixel-Lacquer Lineage Tree!) ----------

        void BuildLineagePage(EmpireWorld w, Realm focusRealm, List<AW3SchoolRecord> ranked)
        {
            contentHost.Add(Arc.PageHead(T("传承谱系树"), T("历代祖师、故掌门、现任掌门与门人师承脉络（树状图）")));

            // Row 1: Civilization Circle Filter Chips
            contentHost.Add(BuildCivFilterRow(w, ranked, includeAll: true));

            // Row 2: School Selector Chips matching the active civ filter (or all founded + active civ)
            var chipBox = new VisualElement();
            chipBox.style.flexDirection = FlexDirection.Row;
            chipBox.style.flexWrap = Wrap.Wrap;
            chipBox.style.marginBottom = 8;
            var schoolDefs = civFilter.HasValue
                ? AW3SchoolCatalog.GetSchoolsForCiv(civFilter.Value)
                : (IReadOnlyList<AW3SchoolDefinition>)AW3SchoolCatalog.Schools;

            // When viewing "All Civilizations", show all founded schools first (plus currently selected) so chip bar stays clean!
            var shownDefs = new List<AW3SchoolDefinition>();
            for (int i = 0; i < schoolDefs.Count; i++)
            {
                var d = schoolDefs[i];
                bool founded = w.AW3.Schools.Schools.ContainsKey(d.Id);
                if (civFilter.HasValue || founded || string.Equals(d.Id, selectedSchoolId, StringComparison.Ordinal))
                    shownDefs.Add(d);
            }
            if (shownDefs.Count == 0) shownDefs.AddRange(AW3SchoolCatalog.HuaxiaSchools.Take(6));

            for (int i = 0; i < shownDefs.Count; i++)
            {
                var def = shownDefs[i];
                string sid = def.Id;
                bool founded = w.AW3.Schools.Schools.ContainsKey(sid);
                bool active = string.Equals(selectedSchoolId, sid, StringComparison.Ordinal);
                string prefix = civFilter.HasValue ? "" : AW3SchoolCatalog.CivCircleShortName(def.OriginCivCircle) + "·";
                string label = founded ? T(prefix + def.Name) : T(def.ShortName + "·未兴");
                var chip = Arc.Chip(label, active, () => SelectSchool(sid, jumpToLineage: false));
                chip.style.marginRight = 4;
                chip.style.marginBottom = 4;
                if (!founded && !active) chip.style.opacity = 0.52f;
                chipBox.Add(chip);
            }
            contentHost.Add(chipBox);

            var defSel = AW3SchoolCatalog.FindSchool(selectedSchoolId) ?? AW3SchoolCatalog.Schools[0];
            w.AW3.Schools.Schools.TryGetValue(defSel.Id, out var rec);

            if (rec == null)
            {
                var emptyCard = Arc.InfoCard(
                    T($"{AW3SchoolCatalog.CivCircleShortName(defSel.OriginCivCircle)} · {defSel.Name}"),
                    "TabDynasty", Arc.Badge(T("尚未开宗"), "m"));
                var previewList = Arc.ListBlock();
                Arc.ListRow(previewList, T("所属文明圈"), Arc.Badge(T(AW3SchoolCatalog.CivCircleName(defSel.OriginCivCircle)), "c"), T("衍生国教：" + defSel.ReligionTitle));
                Arc.ListRow(previewList, T("宗派宗旨"), null, T(defSel.Doctrine));
                Arc.ListRow(previewList, T("代表学宫"), null, T(defSel.AcademyTitle));
                var canonicals = AW3SchoolCatalog.GetMastersForSchool(defSel.Id);
                string names = string.Join("、", canonicals.Select(m => m.CanonicalName));
                Arc.ListRow(previewList, T("待出先贤"), Arc.Badge(canonicals.Count + T(" 位"), "y"), T(names));
                emptyCard.Add(previewList);
                emptyCard.Add(Arc.Verdict(T($"{defSel.Name}尚待该文明历史波次先贤降世开宗立派。"), "m"));
                contentHost.Add(emptyCard);
                return;
            }

            var tree = AW3SchoolAdapter.BuildLineageTree(
                w, defSel.Id,
                maxExtraDisciples: compactTreeMode ? 10 : 12,
                nodeWidth: compactTreeMode ? 114f : 126f,
                nodeHeight: compactTreeMode ? 56f : 64f,
                gapX: compactTreeMode ? 8f : 10f,
                gapY: compactTreeMode ? 24f : 30f);

            // Default selected tree node to current master (or root founder)
            if (selectedTreePersonId < 0 || !tree.ByPersonId.ContainsKey(selectedTreePersonId))
            {
                selectedTreePersonId = tree.ByPersonId.ContainsKey(rec.CurrentMasterPersonId)
                    ? rec.CurrentMasterPersonId
                    : (tree.Nodes.Count > 0 ? tree.Nodes[0].PersonId : -1);
            }

            var curMaster = PersonById(w, rec.CurrentMasterPersonId);
            string curMasterName = curMaster != null && curMaster.Alive
                ? AW3SchoolAdapter.ScholarDisplayName(w, curMaster.Id) : T("虚席");
            var relRealms = AW3SchoolAdapter.GetRealmsFollowingSchoolReligion(w, defSel.Id);

            contentHost.Add(Arc.KpiRow(
                (T($"声望 · {AW3SchoolCatalog.CivCircleShortName(defSel.OriginCivCircle)}"), rec.Prestige.ToString("0"), "y", true),
                (T(relRealms.Count > 0 ? $"衍生国教 · {relRealms.Count}国" : "衍生国教"), T(defSel.ReligionTitle), relRealms.Count > 0 ? "g" : "c", false),
                (T("现任掌门"), T(curMasterName), curMaster != null && curMaster.Alive ? "g" : "m", false),
                (T(tree.DeceasedMasterCount > 0 ? $"传承树 · 故{tree.DeceasedMasterCount}" : "传承树"), T($"{tree.MaxDepth + 1}代 · {tree.Nodes.Count}人"), "c", false)));

            // Full-Width Visual Pixel-Lacquer Lineage Tree Card!
            var treeCard = Arc.InfoCard(
                T($"{AW3SchoolCatalog.CivCircleShortName(defSel.OriginCivCircle)}·{defSel.Name} — 传承谱系树"),
                "TabDynasty",
                Arc.Badge(T($"共 {tree.MaxDepth + 1} 代 · {tree.Nodes.Count} 节点"), "y"));

            var treeToolbar = new VisualElement();
            treeToolbar.style.flexDirection = FlexDirection.Row;
            treeToolbar.style.justifyContent = Justify.SpaceBetween;
            treeToolbar.style.alignItems = Align.Center;
            treeToolbar.style.marginBottom = 6;
            treeToolbar.Add(Arc.Legend(
                ((Color)SpineLineColor, T("掌门承续主脉")),
                ((Color)NodeCurBorder, T("现任掌门")),
                ((Color)NodeDeadBorder, T("故掌门（永久保留）")),
                ((Color)BranchLineColor, T("直传门人支脉"))));
            var viewChips = Arc.Row(
                Arc.Chip(T("标准树图"), !compactTreeMode, () => { compactTreeMode = false; Refresh(); }),
                Arc.Chip(T("紧凑树图"), compactTreeMode, () => { compactTreeMode = true; Refresh(); }));
            viewChips[0].style.marginRight = 4;
            treeToolbar.Add(viewChips);
            treeCard.Add(treeToolbar);

            treeCard.Add(BuildVisualLineageTreeView(w, defSel, tree));
            treeCard.Add(Arc.Verdict(tree.DeceasedMasterCount > 0
                ? T($"金色主脉串联历代开派祖师与 {tree.DeceasedMasterCount} 位已故掌门至现任掌门{curMasterName}；点击任意树节点可查看生平与师承。")
                : T($"自第 {YearOf(w, rec.FoundedMonth)} 年{rec.FounderName}于{rec.OriginCityName}开宗立派以来，门下枝叶渐繁；点击任意树节点查阅详情。")));
            contentHost.Add(treeCard);

            // Below Tree: Equal 2-Column Grid (Selected Node Inspector + Religion / Influence / Foreign Adoption)
            var grid = Arc.Grid(2);

            // Card A: Selected Tree Node Inspector
            tree.ByPersonId.TryGetValue(selectedTreePersonId, out var selNode);
            var inspCard = Arc.InfoCard(
                T(selNode != null ? $"节点详情 · {selNode.DisplayName}" : "谱系节点详情"),
                "famous_talents",
                selNode != null ? Arc.Badge(T(selNode.RoleBadge), selNode.RoleTone) : Arc.Badge(T("未选"), "m"));
            var il = Arc.ListBlock();
            if (selNode == null)
            {
                Arc.ListRow(il, T("点击上方树图中任一人物卡片即可查看详情"), null, "—");
            }
            else
            {
                Arc.ListRow(il, T("辈分与任期"), Arc.Badge(T($"第 {selNode.Generation} 代"), selNode.IsSuccessionSpine ? "y" : "c"), T(selNode.YearSpan));
                if (selNode.ParentPersonId >= 0 && tree.ByPersonId.TryGetValue(selNode.ParentPersonId, out var mentorNode))
                {
                    int mpid = mentorNode.PersonId;
                    Arc.ListRow(il, T("师承授业"), Arc.Badge(T(mentorNode.RoleBadge), mentorNode.RoleTone),
                        T(mentorNode.DisplayName), null, null, null, () => { selectedTreePersonId = mpid; Refresh(); });
                }
                else
                {
                    Arc.ListRow(il, T("师承授业"), Arc.Badge(T("宗派源头"), "y"), T("开宗立派"));
                }
                string childNames;
                if (selNode.Children.Count == 0)
                    childNames = T("暂无入谱直传门人");
                else
                {
                    var picked = selNode.Children.Take(2)
                        .Select(cid => tree.ByPersonId.TryGetValue(cid, out var cn) ? ShortName(cn.DisplayName, 8) : "")
                        .Where(s => !string.IsNullOrEmpty(s)).ToList();
                    childNames = string.Join("、", picked) + (selNode.Children.Count > 2 ? T($" 等{selNode.Children.Count}人") : "");
                }
                Arc.ListRow(il, T("门下直传"), Arc.Badge(selNode.Children.Count + T(" 人"), "c"), T(childNames));
                Arc.ListRow(il, T("声望与辩胜"), null, T($"声望 {selNode.Reputation:0} · 辩胜 {selNode.DebateWins} 场"));
                if (!string.IsNullOrEmpty(selNode.CityName))
                    Arc.ListRow(il, T("驻讲城邑"), null, T(selNode.CityName));
                if (selNode.Works.Count > 0)
                    Arc.ListRow(il, T("代表著述"), Arc.Badge(selNode.Works.Count + T(" 部"), "y"),
                        T(string.Join("、", selNode.Works.Take(2).Select(x => "《" + x + "》"))));
            }
            inspCard.Add(il);
            if (selNode != null && selNode.PersonId >= 0 && onOpenPerson != null)
            {
                int openPid = selNode.PersonId;
                inspCard.Add(Arc.Button(T($"查阅 {selNode.DisplayName} 宗族与生平"), "TabDynasty", Arc.ButtonKind.Plain,
                    () => onOpenPerson(openPid), big: true));
            }
            inspCard.Add(Arc.Verdict(selNode != null
                ? T(selNode.Alive
                    ? $"{selNode.DisplayName}现仍活跃于学林；点击上方师父条目可在树中回溯上代。"
                    : $"{selNode.DisplayName}虽已辞世，其节点与师承脉络永久镌刻于本派传承树中。")
                : T("点选树中任一节点查看其师承、著作与弟子。")));
            Arc.GridAdd(grid, inspCard);

            // Card B: State Religion, Cross-School Influences & Foreign Adoption
            var relCard = Arc.InfoCard(T("衍生国教、跨派影响与采纳"), "diplomacy",
                Arc.Badge(T(defSel.ReligionTitle), relRealms.Count > 0 ? "g" : "c"));
            var rl = Arc.ListBlock();
            Arc.ListRow(rl, T("所属文明圈"), Arc.Badge(T(AW3SchoolCatalog.CivCircleShortName(defSel.OriginCivCircle)), "y"), T(AW3SchoolCatalog.CivCircleName(defSel.OriginCivCircle)));
            string followersStr = relRealms.Count == 0
                ? T("暂未成为国教")
                : string.Join("、", relRealms.Take(2).Select(r => r.Name)) + (relRealms.Count > 2 ? T($" 等{relRealms.Count}国") : "");
            Arc.ListRow(rl, T("奉为国教"), Arc.Badge(relRealms.Count + T(" 国"), relRealms.Count > 0 ? "g" : "m"), T(followersStr));
            string worksText = rec.Works.Count > 0
                ? string.Join("、", rec.Works.Take(2).Select(x => "《" + x + "》")) + (rec.Works.Count > 2 ? T($" 等{rec.Works.Count}部") : "")
                : T("口耳相传");
            Arc.ListRow(rl, T("镇派典籍"), Arc.Badge(rec.Works.Count + T(" 部"), "y"), T(worksText));

            var edges = AW3SchoolAdapter.GetInfluenceEdges(w, defSel.Id, crossCivOnly: false);
            if (edges.Count == 0)
            {
                Arc.ListRow(rl, T("跨派思想影响"), null, T("尚无显著交融脉络"));
            }
            else
            {
                foreach (var e in edges.Take(4))
                {
                    bool outgoing = string.Equals(e.SourceSchoolId, defSel.Id, StringComparison.Ordinal);
                    string partnerId = outgoing ? e.TargetSchoolId : e.SourceSchoolId;
                    var pDef = AW3SchoolCatalog.FindSchool(partnerId);
                    string pLabel = (pDef != null ? AW3SchoolCatalog.CivCircleShortName(pDef.OriginCivCircle) + "·" + pDef.Name : partnerId);
                    string dirText = outgoing ? T($"影响 → {pLabel}") : T($"受学 ← {pLabel}");
                    string kTone = e.Kind == AW3SchoolInfluenceKind.Syncretism ? "g" : e.Kind == AW3SchoolInfluenceKind.Rivalry ? "o" : "c";
                    Arc.ListRow(rl, dirText, Arc.Badge(T(AW3SchoolRules.InfluenceKindName(e.Kind)), kTone),
                        T($"强度 {e.Strength:0}"), null, SchoolColor(partnerId), null,
                        () => SelectSchool(partnerId, jumpToLineage: false));
                }
            }
            relCard.Add(rl);

            // Interactive Cross-Civilization Foreign School Adoption Button!
            if (focusRealm != null && focusRealm.Alive)
            {
                AW3CivCircle focusCiv = AW3FeatureGate.ResolveRealmCivCircle(focusRealm);
                if (focusCiv != defSel.OriginCivCircle)
                {
                    var activeAd = AW3SchoolAdapter.GetActiveAdoptedSchool(w, focusRealm.Id);
                    bool alreadyAdopted = activeAd != null && string.Equals(activeAd.SchoolId, defSel.Id, StringComparison.Ordinal);
                    if (alreadyAdopted)
                    {
                        relCard.Add(Arc.Verdict(T($"{focusRealm.Name}已正式采纳【{AW3SchoolCatalog.CivCircleShortName(defSel.OriginCivCircle)}·{defSel.Name}】，该派及其衍生国教「{defSel.ReligionTitle}」正在本国大行！"), "g"));
                    }
                    else
                    {
                        string sidAdopt = defSel.Id;
                        relCard.Add(Arc.Button(
                            T($"诏令 {focusRealm.Name} 采纳此派（外邦学派）"),
                            "EmperorQuest",
                            Arc.ButtonKind.Gold,
                            () =>
                            {
                                if (AW3SchoolAdapter.AdoptForeignSchool(w, focusRealm, sidAdopt, AW3AdoptionSource.RoyalDecree))
                                    lastStatusNote = $"已颁诏令：{focusRealm.Name}采纳【{AW3SchoolCatalog.CivCircleShortName(defSel.OriginCivCircle)}·{defSel.Name}】并广设学宫！";
                                Refresh();
                            },
                            big: true));
                    }
                }
            }
            if (!string.IsNullOrEmpty(lastStatusNote))
                relCard.Add(Arc.Verdict(T(lastStatusNote), "g"));
            else
                relCard.Add(Arc.Verdict(T($"点击「影响/受学」学派可直接切换至其传承谱系树；一国最强学派即奉「{defSel.ReligionTitle}」为国教。")));
            Arc.GridAdd(grid, relCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 传承树支持横向与纵向滚动；选中非本国文明圈的学派时，可点击金色按钮诏令本国采纳外邦学派")));
        }

        // Renders the pure pixel-Lacquer visual tree canvas (orthogonal 2px connectors + Lacquer node cards)
        VisualElement BuildVisualLineageTreeView(EmpireWorld w, AW3SchoolDefinition def, AW3LineageTreeModel tree)
        {
            var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            scroll.style.backgroundColor = (Color)TreeWellBg;
            scroll.style.borderTopWidth = 2;
            scroll.style.borderBottomWidth = 2;
            scroll.style.borderLeftWidth = 2;
            scroll.style.borderRightWidth = 2;
            scroll.style.borderTopColor = (Color)TreeWellBorder;
            scroll.style.borderBottomColor = (Color)TreeWellBorder;
            scroll.style.borderLeftColor = (Color)TreeWellBorder;
            scroll.style.borderRightColor = (Color)TreeWellBorder;
            scroll.style.marginBottom = 8;
            scroll.style.height = Mathf.Clamp(tree.CanvasHeight + 18f, 210f, 340f);
            scroll.style.minHeight = 210f;

            var canvas = new VisualElement();
            canvas.style.position = Position.Relative;
            canvas.style.width = Mathf.Max(560f, tree.CanvasWidth);
            canvas.style.height = Mathf.Max(180f, tree.CanvasHeight);
            canvas.style.marginLeft = StyleKeyword.Auto;
            canvas.style.marginRight = StyleKeyword.Auto;

            // Auto-center the tree horizontally on initial geometry layout, keeping the succession spine in view!
            if (tree.Nodes.Count > 0)
            {
                float minSpineX = float.MaxValue;
                for (int i = 0; i < tree.Nodes.Count; i++)
                    if (tree.Nodes[i].IsSuccessionSpine && tree.Nodes[i].X < minSpineX)
                        minSpineX = tree.Nodes[i].X;
                float rootCenterX = tree.Nodes[0].X + tree.Nodes[0].Width * 0.5f;
                bool centeredOnce = false;
                scroll.RegisterCallback<GeometryChangedEvent>(_ =>
                {
                    if (centeredOnce) return;
                    float vw = scroll.contentViewport.resolvedStyle.width;
                    if (vw > 40f && tree.CanvasWidth > vw)
                    {
                        centeredOnce = true;
                        float targetX = Mathf.Clamp(rootCenterX - vw * 0.5f, 0f, Mathf.Max(0f, tree.CanvasWidth - vw));
                        if (minSpineX < float.MaxValue)
                            targetX = Mathf.Min(targetX, Mathf.Max(0f, minSpineX - 16f));
                        scroll.scrollOffset = new Vector2(targetX, 0f);
                    }
                });
            }

            // Layer 1: Orthogonal 2px crisp pixel connectors (group by parent for clean horizontal bus bars!)
            var edgesByParent = new Dictionary<int, List<AW3LineageTreeEdge>>();
            for (int i = 0; i < tree.Edges.Count; i++)
            {
                var e = tree.Edges[i];
                if (!edgesByParent.TryGetValue(e.ParentPersonId, out var list))
                    edgesByParent[e.ParentPersonId] = list = new List<AW3LineageTreeEdge>();
                list.Add(e);
            }

            foreach (var kv in edgesByParent)
            {
                var list = kv.Value;
                if (list.Count == 0) continue;
                var first = list[0];
                bool anySpine = list.Any(x => x.IsSuccessionSpine);

                // 1a. Parent bottom stem down to MidY
                canvas.Add(PixelLine(first.FromX - 1f, first.FromY, 2f, Mathf.Max(2f, first.MidY - first.FromY),
                    anySpine ? (Color)SpineLineColor : (Color)BranchLineColor));

                // 1b. Horizontal bus bar connecting all children of this parent
                float minX = first.FromX, maxX = first.FromX;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].ToX < minX) minX = list[i].ToX;
                    if (list[i].ToX > maxX) maxX = list[i].ToX;
                }
                if (maxX - minX >= 1f)
                {
                    canvas.Add(PixelLine(minX - 1f, first.MidY - 1f, (maxX - minX) + 2f, 2f, (Color)BranchLineColor));
                    // Overlay gold highlight strictly along the succession-spine segment if present!
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!list[i].IsSuccessionSpine) continue;
                        float sx0 = Math.Min(first.FromX, list[i].ToX);
                        float sx1 = Math.Max(first.FromX, list[i].ToX);
                        if (sx1 - sx0 >= 1f)
                            canvas.Add(PixelLine(sx0 - 1f, first.MidY - 1f, (sx1 - sx0) + 2f, 2f, (Color)SpineLineColor));
                    }
                }

                // 1c. Child vertical drops from MidY to ToY + 4x4 crisp pixel terminal anchor
                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    Color col = e.IsSuccessionSpine ? (Color)SpineLineColor : (Color)BranchLineColor;
                    canvas.Add(PixelLine(e.ToX - 1f, e.MidY, 2f, Mathf.Max(2f, e.ToY - e.MidY), col));
                    canvas.Add(PixelLine(e.ToX - 2f, e.ToY - 3f, 4f, 3f, col));
                }
            }

            // Layer 2: Interactive Lacquer Node Cards
            Color schoolCol = SchoolColor(def.Id);
            for (int i = 0; i < tree.Nodes.Count; i++)
            {
                var node = tree.Nodes[i];
                int pid = node.PersonId;
                bool isSel = pid == selectedTreePersonId;

                var card = new VisualElement();
                card.style.position = Position.Absolute;
                card.style.left = node.X;
                card.style.top = node.Y;
                card.style.width = node.Width;
                card.style.height = node.Height;
                card.style.paddingLeft = 7;
                card.style.paddingRight = 5;
                card.style.paddingTop = 4;
                card.style.paddingBottom = 4;
                card.style.flexDirection = FlexDirection.Column;
                card.style.justifyContent = Justify.SpaceBetween;
                card.style.overflow = Overflow.Hidden;

                Color bg = node.IsCurrentMaster ? (Color)NodeCurBg
                    : !node.Alive ? (Color)NodeDeadBg
                    : node.IsCanonical ? (Color)NodeCanonBg
                    : (Color)NodeDiscBg;
                Color border = isSel ? (Color)NodeSelectedBorder
                    : node.IsCurrentMaster ? (Color)NodeCurBorder
                    : !node.Alive ? (Color)NodeDeadBorder
                    : node.IsCanonical ? (Color)NodeCanonBorder
                    : (Color)NodeDiscBorder;
                int bw = (isSel || node.IsCurrentMaster || node.IsSuccessionSpine) ? 2 : 1;

                card.style.backgroundColor = bg;
                card.style.borderTopWidth = bw;
                card.style.borderBottomWidth = bw;
                card.style.borderRightWidth = bw;
                card.style.borderLeftWidth = 4; // Crisp left school-color ribbon!
                card.style.borderTopColor = border;
                card.style.borderBottomColor = border;
                card.style.borderRightColor = border;
                card.style.borderLeftColor = node.Alive ? schoolCol : (Color)NodeDeadBorder;

                // Row 1: Generation + Role Badge
                var topRow = new VisualElement();
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.justifyContent = Justify.SpaceBetween;
                topRow.style.alignItems = Align.Center;

                var genLbl = new Label(T($"第{node.Generation}代"));
                genLbl.style.fontSize = 10;
                genLbl.style.color = (Color)TextMuted;
                genLbl.style.marginLeft = 0; genLbl.style.marginRight = 2;
                genLbl.style.paddingLeft = 0; genLbl.style.paddingRight = 0;
                topRow.Add(genLbl);

                var badge = Arc.Badge(T(node.RoleBadge), node.RoleTone);
                badge.style.fontSize = 10;
                badge.style.paddingLeft = 3;
                badge.style.paddingRight = 3;
                badge.style.paddingTop = 0;
                badge.style.paddingBottom = 0;
                topRow.Add(badge);
                card.Add(topRow);

                // Row 2: Scholar Name
                var nameLbl = new Label(T(node.DisplayName));
                nameLbl.style.fontSize = compactTreeMode ? 12 : 13;
                nameLbl.style.color = node.Alive ? (Color)TextIvory : (Color)TextMuted;
                nameLbl.style.overflow = Overflow.Hidden;
                nameLbl.style.whiteSpace = WhiteSpace.NoWrap;
                nameLbl.style.unityTextOverflowPosition = TextOverflowPosition.End;
                nameLbl.style.textOverflow = TextOverflow.Ellipsis;
                nameLbl.style.marginTop = 1;
                nameLbl.style.marginBottom = 1;
                card.Add(nameLbl);

                // Row 3: Span (left) + Reputation (right-aligned)
                var botRow = new VisualElement();
                botRow.style.flexDirection = FlexDirection.Row;
                botRow.style.justifyContent = Justify.SpaceBetween;
                botRow.style.alignItems = Align.Center;

                var spanLbl = new Label(T(node.YearSpan));
                spanLbl.style.fontSize = 10;
                spanLbl.style.color = (Color)TextMuted;
                spanLbl.style.overflow = Overflow.Hidden;
                spanLbl.style.whiteSpace = WhiteSpace.NoWrap;
                botRow.Add(spanLbl);

                var repLbl = new Label(T($"声{node.Reputation:0}"));
                repLbl.style.fontSize = 10;
                repLbl.style.color = node.Alive ? (Color)TextGold : (Color)TextMuted;
                repLbl.style.unityTextAlign = TextAnchor.MiddleRight;
                botRow.Add(repLbl);
                card.Add(botRow);

                card.tooltip = T($"{node.DisplayName}（{node.RoleBadge} · {node.YearSpan}）\n点击查看详情与师承");
                card.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    selectedTreePersonId = pid;
                    Refresh();
                });

                canvas.Add(card);
            }

            scroll.Add(canvas);
            return scroll;
        }

        static VisualElement PixelLine(float x, float y, float w, float h, Color color)
        {
            var el = new VisualElement { pickingMode = PickingMode.Ignore };
            el.style.position = Position.Absolute;
            el.style.left = Mathf.Round(x);
            el.style.top = Mathf.Round(y);
            el.style.width = Mathf.Max(1f, Mathf.Round(w));
            el.style.height = Mathf.Max(1f, Mathf.Round(h));
            el.style.backgroundColor = color;
            return el;
        }

        // ---------- Page 2: 游学客卿 ----------

        void BuildGuestsPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下万邦");
            contentHost.Add(Arc.PageHead(T("游学客卿"), T($"{scopeTitle}：诸子跨国跨文明游说入仕，任期几载、政绩几何")));

            var filterRow = Arc.Row(
                Arc.Chip(T("全部"), guestFilter == 0, () => { guestFilter = 0; Refresh(); }),
                Arc.Chip(T("在任"), guestFilter == 1, () => { guestFilter = 1; Refresh(); }),
                Arc.Chip(T("历任致仕"), guestFilter == 2, () => { guestFilter = 2; Refresh(); }));
            filterRow.AddToClassList("ec-mapmodes");
            contentHost.Add(filterRow);

            var allGuests = AW3SchoolAdapter.GetGuestMinisters(w, activeRealmId, activeOnly: false);
            var activeGuests = allGuests.Where(g => g.Active).ToList();
            var pastGuests = allGuests.Where(g => !g.Active).ToList();
            var recentJourneys = AW3SchoolAdapter.GetRecentJourneys(w, activeRealmId, limit: 12);
            int activeJourneyCount = recentJourneys.Count(j => j.Active);
            int totalRenewals = allGuests.Sum(g => g.Renewals);

            contentHost.Add(Arc.KpiRow(
                (T("在途游学"), activeJourneyCount + T(" 队"), activeJourneyCount > 0 ? "c" : "m", true),
                (T("在任客卿"), activeGuests.Count + T(" 人"), "g", false),
                (T("历聘总计"), allGuests.Count + T(" 人次"), "y", false),
                (T("获准续任"), totalRenewals + T(" 次"), null, false)));

            // Full-width Card: Active Scholar Travel & Dedicated Transport (游学交通与在途队伍)
            var journeyCard = Arc.InfoCard(T("游学交通与在途队伍"), "place_city",
                Arc.Badge(T($"在途 {activeJourneyCount} · 近期 {recentJourneys.Count}"), activeJourneyCount > 0 ? "c" : "m"));
            var jl = Arc.ListBlock();
            if (recentJourneys.Count == 0)
            {
                Arc.ListRow(jl, T("当前尚无游学行程；学者将乘轺车、驼队或舟楫奔赴各文明学院论道会讲"), null, "—");
            }
            else
            {
                foreach (var j in recentJourneys.Take(6))
                {
                    int pid = j.PersonId;
                    string transport = AW3SchoolCatalog.TransportModeName(j.TransportMode);
                    string purpose = AW3SchoolCatalog.TravelPurposeName(j.Purpose);
                    int remMonths = Math.Max(0, j.ArrivalMonth - w.Month);
                    string statusText = j.Active
                        ? T($"{purpose} · 余 {remMonths} 月")
                        : T($"已抵 {j.TargetAcademyName}");
                    Arc.ListRow(jl,
                        T($"{j.PersonName}（{j.FromCityName} → {j.TargetAcademyName}）"),
                        Arc.Badge(T(transport), j.Active ? "y" : "m"),
                        statusText, null, SchoolColor(j.SchoolId), null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                }
            }
            journeyCard.Add(jl);
            journeyCard.Add(Arc.Verdict(T("学者须经实际车马、驼队或航船交通抵院入驻后，方能与驻院诸儒展开面对面的大辩论与大交流。")));
            contentHost.Add(journeyCard);

            var grid = Arc.Grid(2);

            var shownPrimary = guestFilter == 2 ? pastGuests : activeGuests;
            string card1Title = guestFilter == 2 ? T("已致仕客卿名录") : T("在任游学客卿");
            var gCard1 = Arc.InfoCard(card1Title, "diplomacy",
                Arc.Badge(shownPrimary.Count + T(" 人"), guestFilter == 2 ? "m" : "g"));
            var gl1 = Arc.ListBlock();
            if (shownPrimary.Count == 0)
            {
                Arc.ListRow(gl1, T(guestFilter == 2 ? "尚无任满致仕记录" : "当前无在任客卿"), null, "—");
            }
            else
            {
                foreach (var g in shownPrimary.Take(10))
                {
                    int pid = g.PersonId;
                    string sName = T(AW3SchoolCatalog.SchoolShortName(g.SchoolId));
                    string tenure = g.Active
                        ? T($"第{YearOf(w, g.StartMonth)}–{YearOf(w, g.TermEndMonth)}年")
                        : T($"{g.EndReason} · 绩{g.ContributionScore:0}");
                    string route = T($"{g.PersonName}·{g.OriginRealmName}→{g.HostRealmName}");
                    Arc.ListRow(gl1, route, Arc.Badge(sName + " · " + T(g.OfficeTitle), g.Active ? "g" : "m"),
                        tenure, null, SchoolColor(g.SchoolId), null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                }
            }
            gCard1.Add(gl1);
            gCard1.Add(Arc.Verdict(activeGuests.Count > 0
                ? T($"现有 {activeGuests.Count} 位名士跨国出任客卿，推动不同文明学派交融并可促成外邦采纳。")
                : T("当多国并立且诸子游学兴盛时，贤士将受诸侯礼聘入仕为客卿。")));
            Arc.GridAdd(grid, gCard1);

            var gCard2 = Arc.InfoCard(T("客卿学派分布与往绩"), "famous_talents",
                Arc.Badge(T($"往绩 {pastGuests.Count}"), "c"));
            if (allGuests.Count > 0)
            {
                var bySchool = allGuests.GroupBy(g => g.SchoolId)
                    .Select(grp => (T(AW3SchoolCatalog.SchoolName(grp.Key)), (double)grp.Count(), SchoolColor(grp.Key)))
                    .OrderByDescending(x => x.Item2)
                    .ToList();
                gCard2.Add(BuildColoredShareBar(bySchool, 5));
            }
            var gl2 = Arc.ListBlock();
            var archiveList = guestFilter == 1 ? activeGuests : pastGuests;
            if (archiveList.Count == 0)
            {
                Arc.ListRow(gl2, T("尚无历任归档客卿"), null, "—");
            }
            else
            {
                foreach (var g in archiveList.Take(8))
                {
                    int pid = g.PersonId;
                    string badgeText = g.Active ? T($"续任 {g.Renewals} 次") : T(string.IsNullOrEmpty(g.EndReason) ? "致仕" : g.EndReason);
                    Arc.ListRow(gl2, T($"{g.PersonName} · {g.HostRealmName}{g.OfficeTitle}"),
                        Arc.Badge(badgeText, g.Active ? "c" : "m"),
                        T($"政绩 {g.ContributionScore:0}"), null, SchoolColor(g.SchoolId), null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                }
            }
            gCard2.Add(gl2);
            var topSup = allGuests.GroupBy(g => g.SchoolId).OrderByDescending(x => x.Count()).FirstOrDefault();
            gCard2.Add(Arc.Verdict(topSup != null
                ? T($"{AW3SchoolCatalog.SchoolName(topSup.Key)}最善游说列国，共出客卿 {topSup.Count()} 人次。")
                : T("各国延揽他国学派客卿将播撒思想火种，并可能促使本国采纳外邦学派。")));
            Arc.GridAdd(grid, gCard2);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 点任一客卿可查看其人物与宗族；客卿任期 5–12 年，期满依礼续任或致仕归乡")));
        }

        // ---------- Page 3: 学派辩论 ----------

        void BuildDebatesPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下万邦");
            contentHost.Add(Arc.PageHead(T("学派辩论"), T($"{scopeTitle}：诸子论道争鸣，胜负改写声望与跨文明影响")));

            var allDebates = AW3SchoolAdapter.GetRecentDebates(w, activeRealmId, limit: 160);

            var topTopics = allDebates.GroupBy(d => d.TopicId)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Take(6).Select(g => g.Key).ToList();
            var filterRow = new VisualElement();
            filterRow.style.flexDirection = FlexDirection.Row;
            filterRow.style.flexWrap = Wrap.Wrap;
            filterRow.style.marginBottom = 8;
            var allChip = Arc.Chip(T("全部议题"), string.IsNullOrEmpty(debateTopicFilter), () => { debateTopicFilter = ""; Refresh(); });
            allChip.style.marginRight = 4;
            filterRow.Add(allChip);
            foreach (var tid in topTopics)
            {
                string topicId = tid;
                var c = Arc.Chip(T(AW3DebateTopicId.DisplayName(topicId)), debateTopicFilter == topicId, () => { debateTopicFilter = topicId; Refresh(); });
                c.style.marginRight = 4;
                filterRow.Add(c);
            }
            contentHost.Add(filterRow);

            var filtered = string.IsNullOrEmpty(debateTopicFilter)
                ? allDebates
                : allDebates.Where(d => string.Equals(d.TopicId, debateTopicFilter, StringComparison.Ordinal)).ToList();

            int exchangeCount = filtered.Count(d => d.IsGrandExchange);
            int crossCivDebates = filtered.Count(d => AW3SchoolCatalog.SchoolCivCircle(d.FirstSchoolId) != AW3SchoolCatalog.SchoolCivCircle(d.SecondSchoolId));
            string hotTopic = topTopics.Count > 0 ? AW3DebateTopicId.DisplayName(topTopics[0]) : "—";
            string topWinSchool = FindTopDebateSchool(filtered);

            contentHost.Add(Arc.KpiRow(
                (T("学院场次"), filtered.Count + T(" 场"), "y", true),
                (T("学院大交流"), exchangeCount + T(" 场"), exchangeCount > 0 ? "g" : "m", false),
                (T("跨文明交锋"), crossCivDebates + T(" 场"), crossCivDebates > 0 ? "c" : "m", false),
                (T("常胜学派"), T(topWinSchool), "o", false)));

            var grid = Arc.Grid(2);

            var featured = filtered.FirstOrDefault(d => d.DebateId == selectedDebateId) ?? filtered.FirstOrDefault();
            string featKind = featured != null ? (featured.IsGrandExchange ? "学院大交流" : "学院大辩论") : "暂无";
            var featCard = Arc.InfoCard(T("焦点辩论与会讲复盘"), "TabWarfare",
                featured != null ? Arc.Badge(T($"{featKind} · {featured.TopicName}"), featured.IsGrandExchange ? "g" : "c") : Arc.Badge(T("暂无"), "m"));
            if (featured == null)
            {
                featCard.Add(Arc.Verdict(T("尚无学院辩论或会讲记录；须有两家以上学派学者真实齐聚同一座学院后方能召开。"), "m"));
            }
            else
            {
                Color c1 = SchoolColor(featured.FirstSchoolId);
                Color c2 = SchoolColor(featured.SecondSchoolId);
                string s1 = T(AW3SchoolCatalog.CivCircleShortName(AW3SchoolCatalog.SchoolCivCircle(featured.FirstSchoolId)) + "·" + AW3SchoolCatalog.SchoolName(featured.FirstSchoolId));
                string s2 = T(AW3SchoolCatalog.CivCircleShortName(AW3SchoolCatalog.SchoolCivCircle(featured.SecondSchoolId)) + "·" + AW3SchoolCatalog.SchoolName(featured.SecondSchoolId));
                featCard.Add(Arc.Legend((c1, $"{s1} · {featured.FirstSpeakerName}"), (c2, $"{s2} · {featured.SecondSpeakerName}")));
                featCard.Add(Arc.Tug("iconHistory", featured.FirstScore, featured.SecondScore,
                    featured.FirstScore.ToString("0.0"), featured.SecondScore.ToString("0.0"), c1, c2));

                var fl = Arc.ListBlock();
                string venueDisplay = !string.IsNullOrEmpty(featured.AcademyName)
                    ? $"{featured.AcademyName}·{AW3SchoolCatalog.AcademyTierRankName(featured.AcademyLevel)}"
                    : featured.CityName;
                Arc.ListRow(fl, T("举办学院与在场"), Arc.Badge(T(featured.BothPresentVerified ? "双方亲临在场" : "城邑讲堂"), "g"), null);
                Arc.ListRow(fl, T("学院场地"), Arc.Badge(T(AW3SchoolCatalog.AcademyTierRankName(featured.AcademyLevel)), featured.AcademyLevel >= 3 ? "y" : "c"), T(!string.IsNullOrEmpty(featured.AcademyName) ? featured.AcademyName : featured.CityName));
                Arc.ListRow(fl, T("时间与国度"), Arc.Badge(T("第 " + YearOf(w, featured.Month) + " 年"), "y"), T($"{featured.RealmName} · {featured.CityName}"));
                Arc.ListRow(fl, T("议题与赛果"), Arc.Badge(T(featured.IsGrandExchange ? "会讲互鉴" : OutcomeLabel(featured.Outcome)), featured.IsGrandExchange ? "g" : OutcomeTone(featured.Outcome)),
                    T($"声望变动 ±{featured.PrestigeShift:0.0}"));
                Arc.ListRow(fl, T("正方主辩"), Arc.Badge(s1, "c"), featured.FirstSpeakerName, null, c1, null,
                    featured.FirstSpeakerId >= 0 && onOpenPerson != null ? (Action)(() => onOpenPerson(featured.FirstSpeakerId)) : null);
                Arc.ListRow(fl, T("反方主辩"), Arc.Badge(s2, "c"), featured.SecondSpeakerName, null, c2, null,
                    featured.SecondSpeakerId >= 0 && onOpenPerson != null ? (Action)(() => onOpenPerson(featured.SecondSpeakerId)) : null);
                featCard.Add(fl);
                featCard.Add(Arc.Verdict(T(featured.Summary)));
                if (onOpenInterior != null)
                {
                    var captured = featured;
                    string btnLabel = featured.IsGrandExchange ? "进入学院室内观摩会讲" : "进入学院室内观辩（看双方发言）";
                    featCard.Add(Arc.Button(T(btnLabel), "TabInstitutions", Arc.ButtonKind.Gold,
                        () => onOpenInterior(captured), big: true));
                }
            }
            Arc.GridAdd(grid, featCard);

            var logCard = Arc.InfoCard(T("学院辩论与大交流编年录"), "iconHistory", Arc.Badge(filtered.Count + T(" 录"), "o"));
            var dl = Arc.ListBlock();
            if (filtered.Count == 0)
            {
                Arc.ListRow(dl, T("暂无符合筛选的记录"), null, "—");
            }
            else
            {
                foreach (var d in filtered.Take(12))
                {
                    long did = d.DebateId;
                    bool isSel = featured != null && d.DebateId == featured.DebateId;
                    string s1Short = AW3SchoolCatalog.SchoolShortName(d.FirstSchoolId);
                    string s2Short = AW3SchoolCatalog.SchoolShortName(d.SecondSchoolId);
                    string pair = T($"{s1Short} × {s2Short}");
                    string venueName = !string.IsNullOrEmpty(d.AcademyName) ? d.AcademyName : d.CityName;
                    string right = T($"第{YearOf(w, d.Month)}年 · {venueName}");
                    string bText = d.IsGrandExchange ? T("大交流·" + d.TopicName) : T("大辩论·" + d.TopicName);
                    Arc.ListRow(dl, pair, Arc.Badge(bText, d.IsGrandExchange ? "g" : (isSel ? "y" : "o")), right,
                        null, null, isSel ? "y" : null,
                        () => { selectedDebateId = did; Refresh(); });
                }
            }
            logCard.Add(dl);
            logCard.Add(Arc.Verdict(T("每场辩论均会加深两派之间的思想影响（会通/启迪/论争），并改写城邑声望与国教格局。")));
            Arc.GridAdd(grid, logCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 重大辩论将自动载入万国史馆「历史（君主时期 - 年份）」与「文化与宗教」章")));
        }

        // ---------- Visual & Formatting Helpers ----------

        VisualElement BuildCivFilterRow(EmpireWorld w, List<AW3SchoolRecord> ranked, bool includeAll)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 6;
            if (includeAll)
            {
                var allC = Arc.Chip(T($"全部文明（{ranked.Count}）"), !civFilter.HasValue, () => { civFilter = null; Refresh(); });
                allC.style.marginRight = 4;
                allC.style.marginBottom = 4;
                row.Add(allC);
            }
            for (int i = 0; i < AW3SchoolCatalog.AllCivCircles.Length; i++)
            {
                var civ = AW3SchoolCatalog.AllCivCircles[i];
                int cnt = ranked.Count(r => AW3SchoolCatalog.SchoolCivCircle(r.SchoolId) == civ);
                bool active = civFilter.HasValue && civFilter.Value == civ;
                string lbl = cnt > 0
                    ? T($"{AW3SchoolCatalog.CivCircleShortName(civ)}·{cnt}")
                    : T(AW3SchoolCatalog.CivCircleShortName(civ));
                var chip = Arc.Chip(lbl, active, () =>
                {
                    civFilter = civ;
                    var firstInCiv = ranked.FirstOrDefault(r => AW3SchoolCatalog.SchoolCivCircle(r.SchoolId) == civ);
                    if (firstInCiv != null && currentPage == 1)
                    {
                        selectedSchoolId = firstInCiv.SchoolId;
                        selectedTreePersonId = -1;
                    }
                    else if (currentPage == 1)
                    {
                        var defs = AW3SchoolCatalog.GetSchoolsForCiv(civ);
                        if (defs.Count > 0) { selectedSchoolId = defs[0].Id; selectedTreePersonId = -1; }
                    }
                    Refresh();
                });
                chip.style.marginRight = 4;
                chip.style.marginBottom = 4;
                if (cnt == 0 && !active) chip.style.opacity = 0.55f;
                row.Add(chip);
            }
            return row;
        }

        VisualElement PolicyMeter(string label, float fraction, Color colour)
        {
            var m = Arc.Meter(label, fraction, Pct(fraction), colour);
            if (m.childCount > 0)
            {
                m[0].style.width = StyleKeyword.Auto;
                m[0].style.minWidth = 34;
                m[0].style.marginRight = 6;
            }
            return m;
        }

        VisualElement BuildColoredShareBar(List<(string name, double value, Color color)> parts, int maxColored)
        {
            var box = new VisualElement();
            double total = Math.Max(1e-9, parts.Sum(p => Math.Max(0, p.value)));
            var bar = new VisualElement();
            bar.AddToClassList("ec-share");
            var legend = new List<(Color, string)>();
            double rest = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                double val = Math.Max(0, parts[i].value);
                if (i >= maxColored) { rest += val; continue; }
                var seg = new VisualElement();
                seg.AddToClassList("ec-share-seg");
                seg.style.width = Length.Percent((float)(val / total * 100.0));
                seg.style.backgroundColor = parts[i].color;
                bar.Add(seg);
                legend.Add((parts[i].color, parts[i].name));
            }
            if (rest > 0)
            {
                var seg = new VisualElement();
                seg.AddToClassList("ec-share-seg");
                seg.style.width = Length.Percent((float)(rest / total * 100.0));
                seg.style.backgroundColor = (Color)ShareRestColor;
                bar.Add(seg);
                legend.Add((ShareRestColor, T("其余")));
            }
            box.Add(bar);
            box.Add(Arc.Legend(legend.ToArray()));
            return box;
        }

        static AW3PolicyWeights ComputeWorldAverageWeights(EmpireWorld w, List<AW3SchoolRecord> ranked)
        {
            var shares = new Dictionary<string, float>(StringComparer.Ordinal);
            float sum = 0f;
            for (int i = 0; i < ranked.Count; i++) sum += Math.Max(1f, ranked[i].Prestige);
            if (sum <= 0f) return new AW3PolicyWeights(0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);
            for (int i = 0; i < ranked.Count; i++) shares[ranked[i].SchoolId] = Math.Max(1f, ranked[i].Prestige) / sum;
            return AW3SchoolRules.AggregatePolicyWeights(shares);
        }

        static string DescribePolicyLeaning(AW3PolicyWeights w)
        {
            var axes = new (string name, float val)[]
            {
                ("民生休养", w.Livelihood), ("经武整军", w.War), ("开疆拓土", w.Aggression),
                ("弭兵睦邻", w.Peace), ("礼法纲纪", w.Order), ("食货商贸", w.Commerce), ("格物百工", w.Technology)
            };
            Array.Sort(axes, (a, b) => b.val.CompareTo(a.val));
            return $"朝野思潮最重「{axes[0].name}」（{axes[0].val * 100f:0}%）与「{axes[1].name}」（{axes[1].val * 100f:0}%）。";
        }

        static string FindTopDebateSchool(List<AW3SchoolDebateRecord> debates)
        {
            if (debates.Count == 0) return "—";
            var wins = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var d in debates)
            {
                string winner = null;
                if (d.Outcome == AW3DebateOutcome.NarrowFirstWin || d.Outcome == AW3DebateOutcome.DecisiveFirstWin)
                    winner = d.FirstSchoolId;
                else if (d.Outcome == AW3DebateOutcome.NarrowSecondWin || d.Outcome == AW3DebateOutcome.DecisiveSecondWin)
                    winner = d.SecondSchoolId;
                if (string.IsNullOrEmpty(winner)) continue;
                wins.TryGetValue(winner, out int c);
                wins[winner] = c + 1;
            }
            if (wins.Count == 0) return "均势";
            var best = wins.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).First();
            return $"{AW3SchoolCatalog.SchoolName(best.Key)}（{best.Value} 胜）";
        }

        static Color SchoolColor(string schoolId)
        {
            var def = AW3SchoolCatalog.FindSchool(schoolId);
            uint rgb = def != null ? def.ColorRgb : 0xB44335u;
            return Hud.Rgb(rgb);
        }

        static string OutcomeLabel(AW3DebateOutcome o)
        {
            switch (o)
            {
                case AW3DebateOutcome.DecisiveFirstWin: return "正方大胜";
                case AW3DebateOutcome.NarrowFirstWin: return "正方险胜";
                case AW3DebateOutcome.DecisiveSecondWin: return "反方大胜";
                case AW3DebateOutcome.NarrowSecondWin: return "反方险胜";
                default: return "难分伯仲";
            }
        }

        static string OutcomeTone(AW3DebateOutcome o)
        {
            switch (o)
            {
                case AW3DebateOutcome.DecisiveFirstWin:
                case AW3DebateOutcome.DecisiveSecondWin: return "y";
                case AW3DebateOutcome.NarrowFirstWin:
                case AW3DebateOutcome.NarrowSecondWin: return "g";
                default: return "c";
            }
        }

        static string ShortName(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? "";
            return s.Substring(0, Math.Max(1, maxLen - 1)) + "…";
        }

        static string Pct(float f) => Mathf.RoundToInt(Mathf.Clamp01(f) * 100f) + "%";
        static int YearOf(EmpireWorld w, int month) => w.StartYear + Math.Max(0, month) / 12;
        static Person PersonById(EmpireWorld w, int id) => id >= 0 && id < w.People.Count ? w.People[id] : null;
    }
}
