using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Lacquer ("漆器朱") Hundred Schools Window ("百家学派馆") for AW3 Phase 1A:
    //   - Strictly follows docs/design/ui-style.md:
    //       * Hard pixel edges (zero border-radius), Lacquer nine-slice frames/buttons/badges/wells,
    //       * Fusion Pixel 12/16/24 bitmap hierarchy (zero bold, zero italic), 4/8/12 spacing,
    //       * 220px left rail (Arc.IdCard + scope selector + 4-page menu + summary),
    //       * One question per page (Arc.PageHead), equal KpiRow, equal 2-col Arc.Grid(2),
    //       * Right-aligned numbers, single frame level (dark ec-list), orange Arc.Verdict.
    //   - 4 Pages:
    //       0) 诸子总览 (Overview: prestige share bar, 7-axis AI policy bias, academies, live pulse)
    //       1) 掌门谱系 (Master Lineage: all 14 schools, preserved deceased + living masters, disciples)
    //       2) 游学客卿 (Guest Ministers: active & historical cross-state scholars, tenure & origin)
    //       3) 学派辩论 (Debates: interactive featured debate with Tug comparison + chronological log)
    //   - Supports live Simplified/Traditional Chinese toggle & draggable/collapsible HudFloatingPanel.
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

        readonly Func<EmpireWorld> getWorld;
        readonly Action close;
        readonly Action<int> onFocusRealm;
        readonly Action<int> onFocusTile;
        readonly Action<int> onOpenPerson;

        readonly VisualElement titleBar, scriptBtn;
        readonly Label titleLabel;
        readonly ScrollView railScroll, mainScroll;
        readonly VisualElement railHost, contentHost;
        HudFloatingPanel floating;

        bool traditional;
        int currentPage; // 0=Overview, 1=Lineage, 2=Guests, 3=Debates
        int focusedRealmId = -1; // -1 = World view ("天下")
        bool realmScope;
        string selectedSchoolId = AW3SchoolId.Ru;
        int guestFilter; // 0=all, 1=active, 2=historical
        string debateTopicFilter = "";
        long selectedDebateId = -1;

        static readonly Color32 AxisLivelihood = new Color32(101, 214, 110, 255);
        static readonly Color32 AxisWar = new Color32(226, 103, 90, 255);
        static readonly Color32 AxisAggression = new Color32(240, 160, 80, 255);
        static readonly Color32 AxisPeace = new Color32(127, 216, 234, 255);
        static readonly Color32 AxisOrder = new Color32(214, 172, 78, 255);
        static readonly Color32 AxisCommerce = new Color32(198, 152, 74, 255);
        static readonly Color32 AxisTech = new Color32(142, 184, 224, 255);
        static readonly Color32 ShareRestColor = new Color32(78, 64, 58, 255);

        public AW3SchoolsWindow(
            Func<EmpireWorld> getWorld,
            Action close,
            Action<int> onFocusRealm = null,
            Action<int> onFocusTile = null,
            Action<int> onOpenPerson = null)
        {
            this.getWorld = getWorld;
            this.close = close;
            this.onFocusRealm = onFocusRealm;
            this.onFocusTile = onFocusTile;
            this.onOpenPerson = onOpenPerson;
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

        public void SetFocusRealm(int realmId, bool preferRealmScope = true)
        {
            focusedRealmId = realmId;
            realmScope = preferRealmScope && realmId >= 0;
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
            }
            Refresh();
        }

        public void SelectSchool(string schoolId, bool jumpToLineage = true)
        {
            if (string.IsNullOrEmpty(schoolId)) return;
            selectedSchoolId = schoolId;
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

            // Ensure selectedSchoolId points to an existing founded school when available.
            var ranked = AW3SchoolAdapter.GetSchoolsRanked(w);
            if (ranked.Count > 0 && !w.AW3.Schools.Schools.ContainsKey(selectedSchoolId ?? ""))
                selectedSchoolId = ranked[0].SchoolId;

            BuildRail(w, focusRealm, activeRealmId, ranked);

            switch (currentPage)
            {
                case 0: BuildOverviewPage(w, focusRealm, activeRealmId, ranked); break;
                case 1: BuildLineagePage(w, ranked); break;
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

            string cardTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下诸子");
            string domName = snap != null && !string.IsNullOrEmpty(snap.DominantSchoolId)
                ? AW3SchoolCatalog.SchoolName(snap.DominantSchoolId)
                : (ranked.Count > 0 ? AW3SchoolCatalog.SchoolName(ranked[0].SchoolId) : T("尚待兴起"));
            bool contending = snap != null ? snap.Contending : ranked.Count >= 3;
            string orthoId = snap != null ? snap.OrthodoxSchoolId : "";
            Label stateBadge = !string.IsNullOrEmpty(orthoId)
                ? Arc.Badge(T("定于一尊"), "y")
                : contending
                    ? Arc.Badge(T("百家争鸣"), "c")
                    : Arc.Badge(T("诸子初兴"), "m");

            uint? flagColor = activeRealmId >= 0 && focusRealm != null ? (uint?)focusRealm.Color : null;
            string flagText = activeRealmId >= 0 && focusRealm != null && !string.IsNullOrEmpty(focusRealm.Name)
                ? focusRealm.Name.Substring(0, 1) : null;
            string line1 = T($"主派：{domName}");
            string line2 = T($"第 {w.Year} 年 · 已兴 {ranked.Count} / {AW3SchoolCatalog.Schools.Count} 家");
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
            menu.Add(Arc.MenuItem("TabInstitutions", T("诸子总览"), ranked.Count.ToString(), currentPage == 0, () => Show(0)));
            menu.Add(Arc.MenuItem("TabDynasty", T("掌门谱系"), st.SpawnedCanonicalMasters.Count.ToString(), currentPage == 1, () => Show(1)));
            menu.Add(Arc.MenuItem("diplomacy", T("游学客卿"), activeGuests.ToString(), currentPage == 2, () => Show(2)));
            menu.Add(Arc.MenuItem("iconHistory", T("学派辩论"), debateCount.ToString(), currentPage == 3, () => Show(3)));
            railHost.Add(menu);

            // Compact summary card in rail
            var summary = Arc.Card(T("传道要览"), "famous_talents");
            summary.Add(Arc.Kv(T("先贤降世"), $"{st.SpawnedCanonicalMasters.Count} / {AW3SchoolCatalog.Masters.Count}", 0, "y"));
            summary.Add(Arc.Kv(T("书院学舍"), AW3SchoolAdapter.GetRealmAcademies(w, activeRealmId).Count.ToString(), 1, "c"));
            summary.Add(Arc.Kv(T("在册门人"), st.Memberships.Count.ToString(), 2));
            summary.Add(Arc.Kv(T("游学客卿"), activeGuests.ToString(), 3, activeGuests > 0 ? "g" : "m"));
            railHost.Add(summary);
        }

        // ---------- Page 0: 诸子总览 ----------

        void BuildOverviewPage(EmpireWorld w, Realm focusRealm, int activeRealmId, List<AW3SchoolRecord> ranked)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            contentHost.Add(Arc.PageHead(T("诸子总览"), T($"{scopeTitle}：百家中谁领风骚，思想怎样左右朝政")));

            var academies = AW3SchoolAdapter.GetRealmAcademies(w, activeRealmId);
            var activeGuests = AW3SchoolAdapter.GetGuestMinisters(w, activeRealmId, activeOnly: true);
            var debates = AW3SchoolAdapter.GetRecentDebates(w, activeRealmId, limit: 160);
            var snap = activeRealmId >= 0 ? AW3SchoolAdapter.GetRealmSnapshot(w, activeRealmId) : null;

            contentHost.Add(Arc.KpiRow(
                (T("已兴学派"), ranked.Count + T(" 家"), "y", true),
                (T("书院学舍"), academies.Count + T(" 处"), "c", false),
                (T("在任客卿"), activeGuests.Count + T(" 人"), activeGuests.Count > 0 ? "g" : "m", false),
                (T("历届辩论"), debates.Count + T(" 场"), "o", false)));

            var grid = Arc.Grid(2);

            // Card 1: School Prestige & Share Breakdown
            var shareCard = Arc.InfoCard(T("学派声望格局"), "TabInstitutions",
                ranked.Count >= 3 ? Arc.Badge(T("百家争鸣"), "c") : Arc.Badge(T("初开宗派"), "m"));
            if (ranked.Count == 0)
            {
                shareCard.Add(Arc.Verdict(T("华夏诸国尚在蓄势，数载后将有先贤开宗立派。"), "m"));
            }
            else
            {
                var shareParts = new List<(string name, double value, Color color)>();
                if (snap != null && snap.SchoolShares.Count > 0)
                {
                    foreach (var kv in snap.SchoolShares.OrderByDescending(x => x.Value))
                    {
                        var def = AW3SchoolCatalog.FindSchool(kv.Key);
                        shareParts.Add((T(def?.Name ?? kv.Key), kv.Value, SchoolColor(kv.Key)));
                    }
                }
                else
                {
                    foreach (var s in ranked)
                        shareParts.Add((T(AW3SchoolCatalog.SchoolName(s.SchoolId)), Math.Max(1.0, s.Prestige), SchoolColor(s.SchoolId)));
                }
                shareCard.Add(BuildColoredShareBar(shareParts, 5));

                var list = Arc.ListBlock();
                foreach (var s in ranked.Take(6))
                {
                    var sid = s.SchoolId;
                    string sName = T(AW3SchoolCatalog.SchoolName(sid));
                    var masterP = PersonById(w, s.CurrentMasterPersonId);
                    string masterLabel = masterP != null && masterP.Alive
                        ? AW3SchoolAdapter.ScholarDisplayName(w, masterP.Id) : T("虚席");
                    string shareVal = snap != null && snap.SchoolShares.TryGetValue(sid, out float sh)
                        ? $"{sh * 100f:0}% · 声望 {s.Prestige:0}"
                        : T($"声望 {s.Prestige:0} · {s.TotalFollowers} 徒");
                    Arc.ListRow(list, sName, Arc.Badge(T("掌门 " + masterLabel), masterP != null && masterP.Alive ? "g" : "m"),
                        shareVal, null, SchoolColor(sid), null, () => SelectSchool(sid, jumpToLineage: true));
                }
                shareCard.Add(list);
                var top = ranked[0];
                shareCard.Add(Arc.Verdict(T($"天下以{AW3SchoolCatalog.SchoolName(top.SchoolId)}声望居首（{top.Prestige:0}），点学派可查阅历代掌门谱系。")));
            }
            Arc.GridAdd(grid, shareCard);

            // Card 2: 7-Axis AI Policy Inclination
            AW3PolicyWeights weights = snap != null
                ? snap.ToWeights()
                : ComputeWorldAverageWeights(w, ranked);
            string trendLabel = snap != null && !string.IsNullOrEmpty(snap.OrthodoxSchoolId)
                ? T("独尊" + AW3SchoolCatalog.SchoolName(snap.OrthodoxSchoolId))
                : (snap != null && snap.Contending || ranked.Count >= 3) ? T("诸子并立") : T("均衡");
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

            // Card 3: Academies
            var acadCard = Arc.InfoCard(T("书院与学舍"), "place_city", Arc.Badge(academies.Count + T(" 处"), "c"));
            var al = Arc.ListBlock();
            if (academies.Count == 0)
            {
                Arc.ListRow(al, T("尚无建成书院"), null, "—");
            }
            else
            {
                foreach (var a in academies.Take(6))
                {
                    var city = a.CityId >= 0 && a.CityId < w.Cities.Count ? w.Cities[a.CityId] : null;
                    int tile = city != null ? city.Tile : -1;
                    string sShort = T(AW3SchoolCatalog.SchoolShortName(a.SchoolId));
                    Arc.ListRow(al, T(a.Name), Arc.Badge(sShort + " · Lv." + a.Level, "c"),
                        T($"{a.StudentTally} 生徒"), null, SchoolColor(a.SchoolId), null,
                        tile >= 0 && onFocusTile != null ? (Action)(() => onFocusTile(tile)) : null);
                }
            }
            acadCard.Add(al);
            int totalStudents = academies.Sum(a => a.StudentTally);
            acadCard.Add(Arc.Verdict(academies.Count == 0
                ? T("待先贤开坛设馆后，诸城将兴办书院。")
                : T($"共 {academies.Count} 处书院育才，在学诸生约 {totalStudents} 人；点书院跳转城池。")));
            Arc.GridAdd(grid, acadCard);

            // Card 4: Latest Guests & Debates Pulse
            var pulseCard = Arc.InfoCard(T("客卿与辩论动态"), "iconHistory",
                Arc.Badge(T($"近 {debates.Count} 辩"), "o"));
            var pl = Arc.ListBlock();
            foreach (var g in activeGuests.Take(3))
            {
                int pid = g.PersonId;
                Arc.ListRow(pl, T($"{g.PersonName}（{AW3SchoolCatalog.SchoolShortName(g.SchoolId)}）"),
                    Arc.Badge(T("客卿"), "g"),
                    T($"{g.OriginRealmName} → {g.HostRealmName} · {g.OfficeTitle}"),
                    null, SchoolColor(g.SchoolId), null,
                    onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
            }
            foreach (var d in debates.Take(3))
            {
                long did = d.DebateId;
                Arc.ListRow(pl, T($"{d.TopicName} · {AW3SchoolCatalog.SchoolShortName(d.FirstSchoolId)} vs {AW3SchoolCatalog.SchoolShortName(d.SecondSchoolId)}"),
                    Arc.Badge(T("第" + YearOf(w, d.Month) + "年"), "c"),
                    T(d.CityName), null, null, null,
                    () => { selectedDebateId = did; Show(3); });
            }
            if (pl.childCount == 0) Arc.ListRow(pl, T("暂未录得游学客卿或学派辩论"), null, "—");
            pulseCard.Add(pl);
            pulseCard.Add(Arc.Verdict(activeGuests.Count > 0 || debates.Count > 0
                ? T("诸子往来列国游说论道，可在左栏切入「游学客卿」与「学派辩论」详览。")
                : T("当列国并立且多派兴起后，将展开跨国游学与学派辩论。")));
            Arc.GridAdd(grid, pulseCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 点学派进入掌门谱系，点书院跳转城池，点人物查阅宗族与生平")));
        }

        // ---------- Page 1: 掌门谱系 ----------

        void BuildLineagePage(EmpireWorld w, List<AW3SchoolRecord> ranked)
        {
            contentHost.Add(Arc.PageHead(T("掌门谱系"), T("各派道统源流，保留故掌门与现任师承")));

            // 14-school selector chip strip
            var chipBox = new VisualElement();
            chipBox.style.flexDirection = FlexDirection.Row;
            chipBox.style.flexWrap = Wrap.Wrap;
            chipBox.style.marginBottom = 8;
            foreach (var def in AW3SchoolCatalog.Schools)
            {
                string sid = def.Id;
                bool founded = w.AW3.Schools.Schools.ContainsKey(sid);
                bool active = string.Equals(selectedSchoolId, sid, StringComparison.Ordinal);
                string label = founded ? T(def.Name) : T(def.ShortName + "·未兴");
                var chip = Arc.Chip(label, active, () => SelectSchool(sid, jumpToLineage: false));
                chip.style.marginRight = 4;
                chip.style.marginBottom = 4;
                if (!founded && !active) chip.style.opacity = 0.55f;
                chipBox.Add(chip);
            }
            contentHost.Add(chipBox);

            var defSel = AW3SchoolCatalog.FindSchool(selectedSchoolId) ?? AW3SchoolCatalog.Schools[0];
            w.AW3.Schools.Schools.TryGetValue(defSel.Id, out var rec);

            if (rec == null)
            {
                var emptyCard = Arc.InfoCard(T(defSel.Name), "TabDynasty", Arc.Badge(T("尚未开宗"), "m"));
                var previewList = Arc.ListBlock();
                Arc.ListRow(previewList, T("宗派宗旨"), null, T(defSel.Doctrine));
                Arc.ListRow(previewList, T("代表学舍"), null, T(defSel.AcademyTitle));
                var canonicals = AW3SchoolCatalog.GetMastersForSchool(defSel.Id);
                string names = string.Join("、", canonicals.Select(m => m.CanonicalName));
                Arc.ListRow(previewList, T("待出先贤"), Arc.Badge(canonicals.Count + T(" 位"), "y"), T(names));
                emptyCard.Add(previewList);
                emptyCard.Add(Arc.Verdict(T($"{defSel.Name}尚待历史波次先贤降世开宗立派。"), "m"));
                contentHost.Add(emptyCard);
                return;
            }

            var curMaster = PersonById(w, rec.CurrentMasterPersonId);
            string curMasterName = curMaster != null && curMaster.Alive
                ? AW3SchoolAdapter.ScholarDisplayName(w, curMaster.Id) : T("虚席以待");
            int deceasedMasters = rec.MasterLineage.Count(n => !n.Alive);

            contentHost.Add(Arc.KpiRow(
                (T("学派声望"), rec.Prestige.ToString("0"), "y", true),
                (T("现任掌门"), T(curMasterName), curMaster != null && curMaster.Alive ? "g" : "m", false),
                (T("历代掌门"), T($"{rec.MasterLineage.Count} 位（故 {deceasedMasters}）"), "c", false),
                (T("天下门徒"), Arc.Count(rec.TotalFollowers), null, false)));

            var grid = Arc.Grid(2);

            // Card 1: Full Master Lineage Tree (Living + Preserved Deceased Ancestors!)
            var linCard = Arc.InfoCard(T(defSel.Name + " · 历代掌门谱系"), "TabDynasty",
                Arc.Badge(T($"共 {rec.MasterLineage.Count} 代"), "y"));
            var ll = Arc.ListBlock();
            if (rec.MasterLineage.Count == 0)
            {
                Arc.ListRow(ll, T("暂无掌门记录"), null, "—");
            }
            else
            {
                foreach (var node in rec.MasterLineage)
                {
                    int pid = node.PersonId;
                    int sy = YearOf(w, node.TookOfficeMonth);
                    string span = node.Alive
                        ? T($"第{sy}年–今")
                        : T($"第{sy}–{YearOf(w, node.EndedMonth >= 0 ? node.EndedMonth : w.Month)}年");
                    string mentorNote = !string.IsNullOrEmpty(node.MentorName) ? T($" · 师{node.MentorName}") : T(" · 开派");
                    string tagText = node.IsCurrentMaster ? T("现任掌门")
                        : !node.Alive ? T("故掌门")
                        : node.IsCanonical ? T("先贤") : T("长老");
                    string tagTone = node.IsCurrentMaster ? "g"
                        : !node.Alive ? "m"
                        : node.IsCanonical ? "y" : "c";
                    string disp = pid >= 0 ? AW3SchoolAdapter.ScholarDisplayName(w, pid) : node.DisplayName;
                    if (string.IsNullOrEmpty(disp)) disp = node.DisplayName;
                    string namePrefix = T($"{node.Generation}代 · ") + disp;
                    string rightVal = span + mentorNote;
                    Arc.ListRow(ll, namePrefix, Arc.Badge(tagText, tagTone), rightVal, null,
                        node.Alive ? SchoolColor(defSel.Id) : new Color(0.45f, 0.40f, 0.36f, 1f),
                        node.Alive ? null : "m",
                        pid >= 0 && onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                }
            }
            linCard.Add(ll);
            linCard.Add(Arc.Verdict(deceasedMasters > 0
                ? T($"已完整保留 {deceasedMasters} 位已故掌门节点与师承脉络，道统薪火相传。")
                : T($"自第 {YearOf(w, rec.FoundedMonth)} 年{rec.FounderName}于{rec.OriginCityName}立派以来，首代宗师犹在传道。")));
            Arc.GridAdd(grid, linCard);

            // Card 2: Doctrine, Classic Works & Living Scholars/Disciples
            var docCard = Arc.InfoCard(T("宗旨典籍与在世门人"), "iconHistory",
                Arc.Badge(T(rec.OriginCityName), "c"));
            var infoList = Arc.ListBlock();
            Arc.ListRow(infoList, T("学派宗旨"), null, T(defSel.Doctrine));
            Arc.ListRow(infoList, T("开宗之地"), null, T($"{rec.OriginRealmName} · {rec.OriginCityName}（第 {YearOf(w, rec.FoundedMonth)} 年）"));
            string worksText = rec.Works.Count > 0 ? string.Join("、", rec.Works.Select(x => "《" + x + "》")) : T("口耳相传");
            Arc.ListRow(infoList, T("传世典籍"), Arc.Badge(rec.Works.Count + T(" 部"), "y"), T(worksText));
            docCard.Add(infoList);

            var scholars = AW3SchoolAdapter.GetSchoolScholars(w, defSel.Id, livingOnly: true);
            var sl = Arc.ListBlock();
            Arc.ListHead(sl, T("在世名士与弟子"), T("声望"), T("辩胜"));
            if (scholars.Count == 0)
            {
                Arc.ListRow(sl, T("当前无在册活口门人"), null, "—");
            }
            else
            {
                foreach (var m in scholars.Take(8))
                {
                    var p = PersonById(w, m.PersonId);
                    if (p == null) continue;
                    int pid = p.Id;
                    string stText = StandingName(m.Standing);
                    string stTone = m.Standing >= AW3SchoolStanding.Leader ? "y" : m.Standing == AW3SchoolStanding.Teacher ? "c" : "m";
                    var row = Arc.ListRow(sl, AW3SchoolAdapter.ScholarDisplayName(w, pid), Arc.Badge(T(stText), stTone), null, null, null, null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                    row.Add(Arc.Col(m.Reputation.ToString("0")));
                    row.Add(Arc.Col(m.DebateWins.ToString()));
                }
            }
            docCard.Add(sl);
            docCard.Add(Arc.Verdict(T($"现有在世核心门人 {scholars.Count} 位；掌门逝世后将由声望与智识最高之直传弟子继任。")));
            Arc.GridAdd(grid, docCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 点上方学派标签切换谱系；点任一掌门或弟子可打开其宗族人物卡")));
        }

        // ---------- Page 2: 游学客卿 ----------

        void BuildGuestsPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            contentHost.Add(Arc.PageHead(T("游学客卿"), T($"{scopeTitle}：诸子跨国游说入仕，任期几载、政绩几何")));

            var filterRow = Arc.Row(
                Arc.Chip(T("全部"), guestFilter == 0, () => { guestFilter = 0; Refresh(); }),
                Arc.Chip(T("在任"), guestFilter == 1, () => { guestFilter = 1; Refresh(); }),
                Arc.Chip(T("历任致仕"), guestFilter == 2, () => { guestFilter = 2; Refresh(); }));
            filterRow.AddToClassList("ec-mapmodes");
            contentHost.Add(filterRow);

            var allGuests = AW3SchoolAdapter.GetGuestMinisters(w, activeRealmId, activeOnly: false);
            var activeGuests = allGuests.Where(g => g.Active).ToList();
            var pastGuests = allGuests.Where(g => !g.Active).ToList();
            int totalRenewals = allGuests.Sum(g => g.Renewals);
            int hostCount = allGuests.Select(g => g.HostRealmId).Distinct().Count();

            contentHost.Add(Arc.KpiRow(
                (T("在任客卿"), activeGuests.Count + T(" 人"), "g", true),
                (T("历聘总计"), allGuests.Count + T(" 人次"), "y", false),
                (T("获准续任"), totalRenewals + T(" 次"), "c", false),
                (T("礼聘诸侯"), hostCount + T(" 国"), null, false)));

            var grid = Arc.Grid(2);

            // Card 1: Active Guest Ministers (or filtered list)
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
                ? T($"现有 {activeGuests.Count} 位诸子名士跨国出任客卿，任满后按声望与君主纳贤度决定续任或归乡。")
                : T("当多国并立且诸子游学兴盛时，贤士将受诸侯礼聘入仕为客卿。")));
            Arc.GridAdd(grid, gCard1);

            // Card 2: School Supply Breakdown + Historical Tenure Archive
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
                : T("各国延揽客卿可提升治下稳定，并扩大该学派在朝堂的建言权重。")));
            Arc.GridAdd(grid, gCard2);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 点任一客卿可查看其人物与宗族；客卿任期 5–12 年，期满依礼续任或致仕归乡")));
        }

        // ---------- Page 3: 学派辩论 ----------

        void BuildDebatesPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            contentHost.Add(Arc.PageHead(T("学派辩论"), T($"{scopeTitle}：诸子论道争鸣，胜负如何改写声望")));

            var allDebates = AW3SchoolAdapter.GetRecentDebates(w, activeRealmId, limit: 160);

            // Topic filter chips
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

            int decisiveCount = filtered.Count(d => d.Outcome == AW3DebateOutcome.DecisiveFirstWin || d.Outcome == AW3DebateOutcome.DecisiveSecondWin);
            string hotTopic = topTopics.Count > 0 ? AW3DebateTopicId.DisplayName(topTopics[0]) : "—";
            string topWinSchool = FindTopDebateSchool(filtered);

            contentHost.Add(Arc.KpiRow(
                (T("辩论场次"), filtered.Count + T(" 场"), "y", true),
                (T("大胜折服"), decisiveCount + T(" 场"), "o", false),
                (T("最热议题"), T(hotTopic), "c", false),
                (T("常胜学派"), T(topWinSchool), "g", false)));

            var grid = Arc.Grid(2);

            // Card 1: Featured Debate Breakdown with Arc.Tug score comparison
            var featured = filtered.FirstOrDefault(d => d.DebateId == selectedDebateId) ?? filtered.FirstOrDefault();
            var featCard = Arc.InfoCard(T("焦点辩论复盘"), "TabWarfare",
                featured != null ? Arc.Badge(T(featured.TopicName), "c") : Arc.Badge(T("暂无"), "m"));
            if (featured == null)
            {
                featCard.Add(Arc.Verdict(T("尚无学派辩论记录；当两家以上学派汇聚同城或同国时将展开大辩论。"), "m"));
            }
            else
            {
                Color c1 = SchoolColor(featured.FirstSchoolId);
                Color c2 = SchoolColor(featured.SecondSchoolId);
                string s1 = T(AW3SchoolCatalog.SchoolName(featured.FirstSchoolId));
                string s2 = T(AW3SchoolCatalog.SchoolName(featured.SecondSchoolId));
                featCard.Add(Arc.Legend((c1, $"{s1} · {featured.FirstSpeakerName}"), (c2, $"{s2} · {featured.SecondSpeakerName}")));
                featCard.Add(Arc.Tug("iconHistory", featured.FirstScore, featured.SecondScore,
                    featured.FirstScore.ToString("0.0"), featured.SecondScore.ToString("0.0"), c1, c2));

                var fl = Arc.ListBlock();
                Arc.ListRow(fl, T("辩论时间与地点"), Arc.Badge(T("第 " + YearOf(w, featured.Month) + " 年"), "y"), T($"{featured.RealmName} · {featured.CityName}"));
                Arc.ListRow(fl, T("论战议题"), null, T(featured.TopicName));
                Arc.ListRow(fl, T("辩论赛果"), Arc.Badge(T(OutcomeLabel(featured.Outcome)), OutcomeTone(featured.Outcome)),
                    T($"声望变动 ±{featured.PrestigeShift:0.0}"));
                Arc.ListRow(fl, T("正方主辩"), Arc.Badge(s1, "c"), featured.FirstSpeakerName, null, c1, null,
                    featured.FirstSpeakerId >= 0 && onOpenPerson != null ? (Action)(() => onOpenPerson(featured.FirstSpeakerId)) : null);
                Arc.ListRow(fl, T("反方主辩"), Arc.Badge(s2, "c"), featured.SecondSpeakerName, null, c2, null,
                    featured.SecondSpeakerId >= 0 && onOpenPerson != null ? (Action)(() => onOpenPerson(featured.SecondSpeakerId)) : null);
                featCard.Add(fl);
                featCard.Add(Arc.Verdict(T(featured.Summary)));
            }
            Arc.GridAdd(grid, featCard);

            // Card 2: Chronological Debate Log
            var logCard = Arc.InfoCard(T("辩论编年录"), "iconHistory", Arc.Badge(filtered.Count + T(" 录"), "o"));
            var dl = Arc.ListBlock();
            if (filtered.Count == 0)
            {
                Arc.ListRow(dl, T("暂无符合筛选的辩论"), null, "—");
            }
            else
            {
                foreach (var d in filtered.Take(12))
                {
                    long did = d.DebateId;
                    bool isSel = featured != null && d.DebateId == featured.DebateId;
                    string pair = T($"{AW3SchoolCatalog.SchoolShortName(d.FirstSchoolId)}·{d.FirstSpeakerName} vs {AW3SchoolCatalog.SchoolShortName(d.SecondSchoolId)}·{d.SecondSpeakerName}");
                    string right = T($"第 {YearOf(w, d.Month)} 年 · {d.CityName}");
                    Arc.ListRow(dl, pair, Arc.Badge(T(d.TopicName), isSel ? "y" : "c"), right,
                        null, null, isSel ? "y" : null,
                        () => { selectedDebateId = did; Refresh(); });
                }
            }
            logCard.Add(dl);
            logCard.Add(Arc.Verdict(T("点任一场辩论可在左侧复盘双方辞锋得分、城邑影响与声望消长。")));
            Arc.GridAdd(grid, logCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 重大辩论将自动载入万国史馆「历史（君主时期 - 年份）」与「文化与宗教」章")));
        }

        // ---------- Visual & Formatting Helpers ----------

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

        static string StandingName(AW3SchoolStanding s)
        {
            switch (s)
            {
                case AW3SchoolStanding.CanonicalMaster: return "先贤宗师";
                case AW3SchoolStanding.Leader: return "掌门";
                case AW3SchoolStanding.Teacher: return "讲师名士";
                case AW3SchoolStanding.Disciple: return "直传弟子";
                default: return "门人";
            }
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

        static string Pct(float f) => Mathf.RoundToInt(Mathf.Clamp01(f) * 100f) + "%";
        static int YearOf(EmpireWorld w, int month) => w.StartYear + Math.Max(0, month) / 12;
        static Person PersonById(EmpireWorld w, int id) => id >= 0 && id < w.People.Count ? w.People[id] : null;
    }
}
