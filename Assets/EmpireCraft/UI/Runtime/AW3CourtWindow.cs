using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 朝堂官署录：外框、左栏、页首与数字格照外壳的样式，卡片与名录用 Arc 部件排版后由 ShellSkin 换装。
    //   0 朝堂官场(九品官、中枢官制树 / 藩属树、履历)  1 科举录  2 地方官署(民州、军府)  3 后宫妃嫔
    public sealed class AW3CourtWindow : IHudWindow
    {
        const string TraditionalPref = "EmpireCraft.WikiTraditional";

        public VisualElement Root => frame.Root;
        public bool CurrentIsLive => !frame.Busy;
        public bool IsCollapsed => frame.IsCollapsed;
        public HudFloatingPanel Floating => frame.Floating;
        public bool IsTraditional => traditional;
        public int CurrentPage => currentPage;
        public int FocusedRealmId => focusedRealmId;

        readonly Func<EmpireWorld> getWorld;
        readonly Action close;
        readonly Action<int> onFocusRealm;
        readonly Action<int> onFocusTile;
        readonly Action<int> onOpenPerson;

        readonly ShellFrame frame;
        readonly Label scriptBtn;
        readonly ScrollView mainScroll;
        readonly VisualElement contentHost;

        bool traditional;
        int currentPage; // 0=Court, 1=Exams, 2=Bureaus, 3=Harem
        int focusedRealmId = -1;
        bool realmScope;
        int selectedOfficerPersonId = -1;
        long selectedExamSessionId = -1;
        int selectedBureauCityId = -1;
        int bureauFilter; // 0=all, 1=civil, 2=military
        int courtTreeMode; // 0=Central Court Org Tree (中枢官制树), 1=Vassal Hierarchy Tree (帝国藩属树)
        string selectedTreeNodeId = "";

        public int CourtTreeMode => courtTreeMode;
        public void SetCourtTreeMode(int mode) { courtTreeMode = Mathf.Clamp(mode, 0, 1); Refresh(); }

        static readonly Color32 MeterGold = ShellColors.Gold, MeterCyan = ShellColors.Cyan, MeterGreen = ShellColors.Green, MeterRed = ShellColors.Red, MeterOrange = ShellColors.Orange;

        public AW3CourtWindow(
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

            frame = new ShellFrame("aw3_court", T("朝堂官署录"), "governance", close, null);
            Root.AddToClassList("ec-shell-flow");
            scriptBtn = frame.AddButton(traditional ? "繁體" : "简体", 52f, ToggleScript, "切换简体中文 / 繁體中文");
            mainScroll = frame.Main;
            contentHost = new VisualElement();
            contentHost.style.width = ShellFrame.FlowWidth;
            mainScroll.Add(contentHost);
        }

        string T(string s) => ChineseScript.Format(s ?? "", traditional);

        public void SetTraditional(bool value)
        {
            if (traditional == value) return;
            traditional = value;
            PlayerPrefs.SetInt(TraditionalPref, traditional ? 1 : 0);
            scriptBtn.text = traditional ? "繁體" : "简体";
            frame.SetTitle(T("朝堂官署录"));
            Refresh();
        }

        void ToggleScript() => SetTraditional(!traditional);

        public void SetFocusRealm(int realmId, bool preferRealmScope = true)
        {
            focusedRealmId = realmId;
            realmScope = preferRealmScope && realmId >= 0;
            selectedOfficerPersonId = -1;
            selectedExamSessionId = -1;
            selectedBureauCityId = -1;
            Refresh();
        }

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null) => frame.AttachFloating(container, onCollapsedChanged);
        public void SetCollapsed(bool collapsed) => frame.SetCollapsed(collapsed);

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
            contentHost.Clear();

            if (w == null)
            {
                contentHost.Add(Arc.Empty(T("世界尚在初始化中。")));
                return;
            }

            Realm focusRealm = focusedRealmId >= 0 && focusedRealmId < w.Realms.Count ? w.Realms[focusedRealmId] : null;
            if (focusRealm == null || !focusRealm.Alive) { focusRealm = null; realmScope = false; }
            int activeRealmId = realmScope && focusRealm != null ? focusRealm.Id : -1;

            BuildRail(w, focusRealm, activeRealmId);

            switch (currentPage)
            {
                case 0: BuildCourtCareersPage(w, focusRealm, activeRealmId); break;
                case 1: BuildExamsPage(w, focusRealm, activeRealmId); break;
                case 2: BuildBureausPage(w, focusRealm, activeRealmId); break;
                case 3: BuildHaremPage(w, focusRealm, activeRealmId); break;
            }

            ShellSkin.Apply(contentHost);
            mainScroll.scrollOffset = oldMain;
        }

        // ---------- 左栏 ----------

        void BuildRail(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            var snap = activeRealmId >= 0 ? AW3CourtAdapter.GetRealmSnapshot(w, activeRealmId) : null;
            var officials = AW3CourtAdapter.GetRealmOfficials(w, activeRealmId, activeOnly: true);
            var exams = AW3CourtAdapter.GetExamSessions(w, activeRealmId, limit: 120);
            var bureaus = AW3CourtAdapter.GetRealmBureaus(w, activeRealmId);
            var harem = AW3CourtAdapter.GetHaremSeats(w, activeRealmId, activeOnly: true);

            ShellRail rail;
            var shown = activeRealmId >= 0 ? focusRealm : null;
            if (shown != null)
            {
                string tier = snap == null ? "九品官制" : snap.Tier == AW3RealmCourtTier.Empire ? "帝国官制" : snap.Tier == AW3RealmCourtTier.Kingdom ? "王国官制" : "诸侯官制";
                string facts = T(snap != null ? $"中枢 {snap.CentralFilled}/{snap.CentralSlots} · 署效 {snap.AvgBureauEfficiency:0}%" : $"在任官员 {officials.Count} 人");
                var ruler = shown.Ruler != null && shown.Ruler.Alive ? shown.Ruler : null;
                rail = ShellRail.Of(w, shown, T(tier), facts, ruler != null && onOpenPerson != null ? () => onOpenPerson(ruler.Id) : (Action)null);
                frame.SetTitle(T(shown.Name + " · 朝堂官署录"));
            }
            else
            {
                rail = ShellRail.Of("governance", T("诸夏朝堂"), T($"第 {w.Year} 年"));
                frame.SetTitle(T("朝堂官署录"));
            }
            frame.SetNation(w, shown);
            rail.Nav("0", "governance", T("朝堂官场"), officials.Count.ToString());
            rail.Nav("1", "brush", T("科举录"), exams.Count.ToString());
            rail.Nav("2", "city", T("地方官署"), bureaus.Count.ToString());
            rail.Nav("3", "phoenix", T("后宫妃嫔"), harem.Count.ToString());
            if (focusRealm != null)
                rail.Foot.Add(realmScope ? ("globe", T("放眼天下"), () => SetScope(false), null) : ("flag", T("只看" + focusRealm.Name), (Action)(() => SetScope(true)), (string)null));
            frame.DrawRail(rail, currentPage.ToString(), id => Show(int.Parse(id)));
        }

        void SetScope(bool realm) { realmScope = realm; selectedOfficerPersonId = -1; selectedBureauCityId = -1; Refresh(); }

        static Label Say(string text, string tone = "m") => Arc.Verdict(text, tone);

        // 页首一行：小签在左，右边一句这页看的是哪国
        void Head(string scope, string note, params (string text, bool on, Action action)[] chips)
        {
            var head = ShellFrame.Strip(contentHost, 30f);
            float at = chips.Length == 0 ? 0f : head.Chips(0f, 0f, chips) + 14f;
            if (chips.Length == 0) head.Text(note, 0f, 0f, 700f, 30f, ShellColors.Muted, 14f);
            else head.Text(note, at, 0f, head.W - at - 180f, 30f, ShellColors.Muted, 14f);
            head.Text(scope, head.W - 170f, 0f, 170f, 30f, ShellColors.Gold, 16f, TextAnchor.MiddleRight);
        }

        public void ShowVassalTree() { courtTreeMode = 1; selectedTreeNodeId = ""; Show(0); }

        // ---------- Page 0: 朝堂官场 ----------

        void BuildCourtCareersPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            Head(scopeTitle, T("九品官阶如何迁转，名臣履历与考课功勋"),
                (T("中枢官制树"), courtTreeMode == 0, () => { courtTreeMode = 0; selectedTreeNodeId = ""; Refresh(); }),
                (T("帝国藩属树"), courtTreeMode == 1, () => { courtTreeMode = 1; selectedTreeNodeId = ""; Refresh(); }));

            var allActive = AW3CourtAdapter.GetRealmOfficials(w, activeRealmId, activeOnly: true);
            var allRecords = AW3CourtAdapter.GetRealmOfficials(w, activeRealmId, activeOnly: false);
            var seated = allActive.Where(o => !string.IsNullOrEmpty(o.CurrentOfficeId)).ToList();
            int reserve = allActive.Count(o => string.IsNullOrEmpty(o.CurrentOfficeId) && o.Qualification >= AW3ExamQualification.Gongshi);
            int archived = allRecords.Count(o => !o.Active);
            var snap = activeRealmId >= 0 ? AW3CourtAdapter.GetRealmSnapshot(w, activeRealmId) : null;
            string centralText = snap != null ? $"{snap.CentralFilled} / {snap.CentralSlots}" : seated.Count(o => AW3CourtCatalog.FindOffice(o.CurrentOfficeId)?.IsCentral == true).ToString();

            ShellFrame.Stats(contentHost,
                ("minister", T("在任官员"), seated.Count + T(" 人"), ShellColors.Tone("y")),
                ("seal", T("中枢满编"), centralText, ShellColors.Tone("c")),
                ("brush", T("候补举子"), reserve + T(" 人"), ShellColors.Tone(reserve > 0 ? "g" : "m")),
                ("book", T("历代归档"), archived + T(" 人"), ShellColors.Tone(null)));

            // Full-Width Visual Political Organization Tree (中枢官制树 / 帝国藩属树)
            Realm treeRealm = ResolveTreeRealm(w, focusRealm, seated);
            if (treeRealm != null)
            {
                float nw = 128f;
                float nh = 66f;
                float gx = 8f;
                float gy = 24f;
                var orgTree = courtTreeMode == 1
                    ? AW3OrgTreeLayout.BuildVassalHierarchyTree(w, treeRealm, nw, nh, gx, gy)
                    : AW3OrgTreeLayout.BuildCentralCourtTree(w, treeRealm, nw, nh, gx, gy);

                var treeCard = ShellFrame.Card(
                    T(courtTreeMode == 1 ? $"{treeRealm.Name} · 帝国藩属与政统树" : $"{treeRealm.Name} · 中枢朝堂官制树"),
                    "governance",
                    Arc.Badge(T($"{orgTree.MaxDepth + 1}级 · {orgTree.Nodes.Count}席"), "y"));

                string activeNodeId = selectedTreeNodeId;
                if (string.IsNullOrEmpty(activeNodeId) && selectedOfficerPersonId >= 0)
                {
                    var matchedNode = orgTree.Nodes.FirstOrDefault(n => n.PersonId == selectedOfficerPersonId);
                    if (matchedNode != null) activeNodeId = matchedNode.NodeId;
                }

                treeCard.Add(ArcOrgTree.Build(orgTree, T, activeNodeId, node =>
                {
                    selectedTreeNodeId = node.NodeId;
                    if (courtTreeMode == 1 && node.RealmId >= 0 && node.RealmId != treeRealm.Id && onFocusRealm != null)
                    {
                        onFocusRealm(node.RealmId);
                        return;
                    }
                    if (node.PersonId >= 0)
                    {
                        selectedOfficerPersonId = node.PersonId;
                        Refresh();
                    }
                    else if (node.CityId >= 0)
                    {
                        selectedBureauCityId = node.CityId;
                        Show(2);
                    }
                }, minHeight: 196f, maxHeight: 340f));

                treeCard.Add(Say(T(courtTreeMode == 1
                    ? "金色主脉示宗主与核心封藩；点击藩属国卡片可跳转聚焦对应国境。"
                    : "君主统摄三公（丞相·大司马·御史大夫），下领诸卿与边镇州府；点击树中官员节点即可在下方查阅履历。")));
                contentHost.Add(treeCard);
            }

            var grid = Arc.Grid(2);

            // Card 1: Officials Roster (Central + Top Local + Deceased Notable)
            var rosterPool = seated.Concat(allRecords.Where(o => !o.Active && o.History.Count > 0)).Take(12).ToList();
            var selected = rosterPool.FirstOrDefault(o => o.PersonId == selectedOfficerPersonId) ?? rosterPool.FirstOrDefault();

            var rosterCard = ShellFrame.Card(T("当朝百官与名臣录"), "governance",
                Arc.Badge(T($"录 {rosterPool.Count} 位"), "y"));
            var rl = Arc.ListBlock();
            if (rosterPool.Count == 0)
            {
                Arc.ListRow(rl, T("尚无实任官员记录"), null, "—");
            }
            else
            {
                foreach (var o in rosterPool)
                {
                    int pid = o.PersonId;
                    bool isSel = selected != null && o.PersonId == selected.PersonId;
                    string office = !string.IsNullOrEmpty(o.CurrentOfficeTitle) ? o.CurrentOfficeTitle : T("故臣");
                    string grade = AW3CourtRules.FormatRankGrade(o.Rank);
                    string tagTone = !o.Active ? "m" : (AW3CourtCatalog.FindOffice(o.CurrentOfficeId)?.IsCentral == true ? "y" : "c");
                    string rightText = T($"{grade} · {AW3CourtRules.FormatNamedRank(o.Track, o.Rank)}");
                    Color? dot = !string.IsNullOrEmpty(o.SchoolId) ? (Color?)SchoolColor(o.SchoolId) : null;
                    Arc.ListRow(rl, T(o.PersonName), Arc.Badge(T(office), tagTone), rightText,
                        null, dot, isSel ? "y" : (!o.Active ? "m" : null),
                        () => { selectedOfficerPersonId = pid; Refresh(); });
                }
            }
            rosterCard.Add(rl);
            rosterCard.Add(Say(T("点任一官员在右侧查阅其九品迁转、科举功名、考课与完整官场履历。")));
            Arc.GridAdd(grid, rosterCard);

            // Card 2: Selected Official Full Career Biography
            var bioCard = ShellFrame.Card(T("官场履历详单"), "book",
                selected != null ? Arc.Badge(T(selected.Active ? "在任" : "已故归档"), selected.Active ? "g" : "m") : Arc.Badge(T("未选"), "m"));
            if (selected == null)
            {
                bioCard.Add(Say(T("尚无可查阅的官员履历。"), "m"));
            }
            else
            {
                int selPid = selected.PersonId;
                var meta = Arc.ListBlock();
                string schoolName = !string.IsNullOrEmpty(selected.SchoolId) ? AW3SchoolCatalog.SchoolName(selected.SchoolId) : "无门派";
                string qualText = AW3CourtCatalog.QualificationName(selected.Qualification) + (string.IsNullOrEmpty(selected.ExamHonor) ? "" : " · " + selected.ExamHonor);
                string noble = selected.NobleRank > 0 ? AW3CourtCatalog.NobleRankName(selected.NobleRank) : "无爵";
                Arc.ListRow(meta, T(selected.PersonName), Arc.Badge(T(AW3CourtRules.FormatFullRankTitle(selected.Track, selected.Rank)), "y"),
                    T(selected.CurrentOfficeTitle.Length > 0 ? selected.CurrentOfficeTitle : "致仕/故臣"),
                    null, !string.IsNullOrEmpty(selected.SchoolId) ? (Color?)SchoolColor(selected.SchoolId) : null, null,
                    onOpenPerson != null ? (Action)(() => onOpenPerson(selPid)) : null);
                Arc.ListRow(meta, T("科举与学派"), Arc.Badge(T(qualText), selected.Qualification >= AW3ExamQualification.Jinshi ? "g" : "c"), T(schoolName));
                Arc.ListRow(meta, T("爵位与考课"), Arc.Badge(T(AW3CourtCatalog.EvaluationGradeName(selected.LastEvaluationGrade)), "c"), T(noble));
                bioCard.Add(meta);

                bioCard.Add(WideMeter(T("官阶"), selected.Rank / 18f, $"{selected.Rank}/18", MeterGold));
                if (selected.Track == AW3CareerTrack.Military)
                    bioCard.Add(WideMeter(T("武勋"), selected.MilitaryMerit / 100f, selected.MilitaryMerit.ToString(), MeterRed));
                else
                    bioCard.Add(WideMeter(T("政绩"), Math.Min(1f, selected.CivilMerit / 12f), selected.CivilMerit.ToString("0.0"), MeterGreen));

                var hist = Arc.ListBlock();
                for (int i = selected.History.Count - 1; i >= 0 && hist.childCount < 6; i--)
                {
                    var h = selected.History[i];
                    string span = h.IsCurrent ? T($"第{h.StartYear}年–今") : T($"第{h.StartYear}–{h.EndYear}年");
                    string badge = h.IsCurrent ? T("现任") : T(string.IsNullOrEmpty(h.EndReason) ? "迁转" : h.EndReason);
                    Arc.ListRow(hist, T($"{h.CityName}·{h.OfficeTitle}"), Arc.Badge(badge, h.IsCurrent ? "g" : "m"), span);
                }
                bioCard.Add(hist);
                bioCard.Add(Say(T($"共录 {selected.History.Count} 段仕途履历；点姓名可跳转宗族人物卡。")));
            }
            Arc.GridAdd(grid, bioCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 官员任期届满将行考课晋秩，功勋卓著者获朝廷赐爵；故去后仍永久保留履历档案")));
        }

        // ---------- Page 1: 科举录 ----------

        void BuildExamsPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            Head(scopeTitle, T("三阶科举如何选贤取士，历科鼎甲花落谁家"));

            var sessions = AW3CourtAdapter.GetExamSessions(w, activeRealmId, limit: 80);
            var snap = activeRealmId >= 0 ? AW3CourtAdapter.GetRealmSnapshot(w, activeRealmId) : null;
            int totalPassed = sessions.Sum(s => s.FinalPassed);
            string modeLabel = snap != null
                ? (snap.ExamMode == AW3ExamMode.Imperial ? "三阶殿试" : "诸侯贡举")
                : (sessions.Any(s => s.Mode == AW3ExamMode.Imperial) ? "三阶殿试" : "诸侯贡举");
            string nextExam = snap != null && snap.NextExamYear > 0 ? T($"第 {snap.NextExamYear} 年") : T("三年一科");

            ShellFrame.Stats(contentHost,
                ("calendar", T("历开科次"), sessions.Count + T(" 科"), ShellColors.Tone("y")),
                ("hud_famous", T("累计及第"), totalPassed + T(" 人"), ShellColors.Tone("g")),
                ("edict", T("科举体制"), T(modeLabel), ShellColors.Tone("c")),
                ("sun", T("下科开考"), nextExam, ShellColors.Tone(null)));

            var grid = Arc.Grid(2);
            var featured = sessions.FirstOrDefault(s => s.SessionId == selectedExamSessionId) ?? sessions.FirstOrDefault();

            // Card 1: Featured Gold Roll (三鼎甲与三阶漏斗)
            var goldCard = ShellFrame.Card(T("焦点科举金榜"), "hud_famous",
                featured != null ? Arc.Badge(T($"第 {featured.Year} 年"), "y") : Arc.Badge(T("未开科"), "m"));
            if (featured == null)
            {
                goldCard.Add(Say(T("尚无科举放榜记录；华夏诸国每三年举行一次科举或贡举。"), "m"));
            }
            else
            {
                string modeStr = featured.Mode == AW3ExamMode.Imperial ? "帝国三阶科举（乡试→会试→殿试）" : "诸侯二阶贡举（郡试→国试）";
                goldCard.Add(WideMeter(T("乡试"), featured.ApplicantCount > 0 ? (float)featured.Stage1Passed / featured.ApplicantCount : 0f,
                    T($"{featured.Stage1Passed}/{featured.ApplicantCount}"), MeterCyan));
                if (featured.Mode == AW3ExamMode.Imperial)
                    goldCard.Add(WideMeter(T("会试"), featured.Stage1Passed > 0 ? (float)featured.Stage2Passed / featured.Stage1Passed : 0f,
                        T($"{featured.Stage2Passed}/{featured.Stage1Passed}"), MeterGold));
                goldCard.Add(WideMeter(T("殿试"), featured.ApplicantCount > 0 ? (float)featured.FinalPassed / featured.ApplicantCount : 0f,
                    T($"取 {featured.FinalPassed} 人"), MeterGreen));

                var gl = Arc.ListBlock();
                Arc.ListHead(gl, T("金榜题名"), T("出身"), T("总分"));
                foreach (var l in featured.TopLaureates)
                {
                    int pid = l.PersonId;
                    string honor = string.IsNullOrEmpty(l.HonorTitle) ? $"第{l.Rank}名" : l.HonorTitle;
                    string tone = l.Rank == 1 ? "y" : l.Rank <= 3 ? "g" : "c";
                    Color? dot = !string.IsNullOrEmpty(l.SchoolId) ? (Color?)SchoolColor(l.SchoolId) : null;
                    string shortOrigin = l.SocialOrigin == "noble" ? "世家" : l.SocialOrigin == "declined_noble" ? "旧族" : "寒士";
                    var row = Arc.ListRow(gl, T(l.PersonName), Arc.Badge(T(honor), tone), null, null, dot, l.Rank == 1 ? "y" : null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                    row.Add(Arc.Col(T(shortOrigin)));
                    row.Add(Arc.Col(l.FinalScore.ToString()));
                }
                goldCard.Add(gl);
                string domNote = !string.IsNullOrEmpty(featured.DominantSchoolId)
                    ? $"（朝廷主导学派：{AW3SchoolCatalog.SchoolName(featured.DominantSchoolId)}）" : "";
                goldCard.Add(Say(T($"{featured.RealmName}行{modeStr}{domNote}。")));
            }
            Arc.GridAdd(grid, goldCard);

            // Card 2: Chronological Exam Archive
            var archCard = ShellFrame.Card(T("历科放榜编年"), "book", Arc.Badge(sessions.Count + T(" 科"), "c"));
            var al = Arc.ListBlock();
            if (sessions.Count == 0)
            {
                Arc.ListRow(al, T("暂无科举放榜记录"), null, "—");
            }
            else
            {
                foreach (var s in sessions.Take(12))
                {
                    long sid = s.SessionId;
                    bool isSel = featured != null && s.SessionId == featured.SessionId;
                    string topStr = s.TopLaureates.Count > 0
                        ? $"{s.TopLaureates[0].HonorTitle} {s.TopLaureates[0].PersonName}"
                        : "及第";
                    string modeBadge = s.Mode == AW3ExamMode.Imperial ? "殿试" : "贡举";
                    Arc.ListRow(al, T($"第 {s.Year} 年 · {s.RealmName}"),
                        Arc.Badge(T(modeBadge), isSel ? "y" : "c"),
                        T($"{topStr} · 取 {s.FinalPassed} 人"),
                        null, null, isSel ? "y" : null,
                        () => { selectedExamSessionId = sid; Refresh(); });
                }
            }
            archCard.Add(al);
            archCard.Add(Say(T("点任一科次可在左侧查阅该科三阶录用比例与一甲鼎甲金榜。")));
            Arc.GridAdd(grid, archCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 科举按世家、寒门旧族、布衣寒士三类保底配额取士，殿试名次受朝廷主导学派影响")));
        }

        // ---------- Page 2: 地方官署 ----------

        void BuildBureausPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            Head(scopeTitle, T("内地民州与边陲军府如何分治，官署效能几何"),
                (T("全部"), bureauFilter == 0, () => { bureauFilter = 0; Refresh(); }),
                (T("民州"), bureauFilter == 1, () => { bureauFilter = 1; Refresh(); }),
                (T("军府"), bureauFilter == 2, () => { bureauFilter = 2; Refresh(); }));

            var allBureaus = AW3CourtAdapter.GetRealmBureaus(w, activeRealmId);
            int civCount = allBureaus.Count(b => b.Kind == AW3BureauKind.CivilPrefecture);
            int milCount = allBureaus.Count(b => b.Kind == AW3BureauKind.MilitaryCommandery);
            float avgEff = allBureaus.Count > 0 ? allBureaus.Average(b => b.Efficiency) : 0f;

            var filtered = bureauFilter == 1
                ? allBureaus.Where(b => b.Kind == AW3BureauKind.CivilPrefecture).ToList()
                : bureauFilter == 2
                    ? allBureaus.Where(b => b.Kind == AW3BureauKind.MilitaryCommandery).ToList()
                    : allBureaus;

            ShellFrame.Stats(contentHost,
                ("city", T("在管州府"), allBureaus.Count + T(" 署"), ShellColors.Tone("y")),
                ("houses", T("内地民州"), civCount + T(" 署"), ShellColors.Tone("c")),
                ("shield", T("边镇军府"), milCount + T(" 镇"), ShellColors.Tone(milCount > 0 ? "o" : "m")),
                ("compass", T("平均署效"), avgEff.ToString("0") + "%", ShellColors.Tone(avgEff >= 75f ? "g" : "o")));

            var grid = Arc.Grid(2);
            var selected = filtered.FirstOrDefault(b => b.CityId == selectedBureauCityId) ?? filtered.FirstOrDefault();

            // Full-Width Visual Local Administration Tree (中央朝廷 -> 民州/军府 -> 三槽僚属)
            Realm bureauRealm = focusRealm ?? (selected != null && selected.RealmId >= 0 && selected.RealmId < w.Realms.Count ? w.Realms[selected.RealmId] : null);
            if (bureauRealm != null && bureauRealm.Alive)
            {
                var bTree = AW3OrgTreeLayout.BuildLocalBureausTree(
                    w, bureauRealm, bureauFilter, selected != null ? selected.CityId : -1,
                    nodeWidth: 128f,
                    nodeHeight: 66f,
                    gapX: 8f,
                    gapY: 24f);
                var bTreeCard = ShellFrame.Card(
                    T($"{bureauRealm.Name} · 地方官署三级管辖树"),
                    "city",
                    Arc.Badge(T($"民州 {civCount} · 军府 {milCount}"), "c"));
                bTreeCard.Add(Arc.Legend(
                    ((Color)MeterGold, T("中央统辖与当前展开州府")),
                    ((Color)MeterCyan, T("内地民州（民政仓廪）")),
                    ((Color)MeterRed, T("边镇军府（专司防务）"))));
                string selBureauNode = selected != null ? "bureau_" + selected.CityId : "";
                bTreeCard.Add(ArcOrgTree.Build(bTree, T, selBureauNode, node =>
                {
                    if (node.NodeId.StartsWith("slot_", StringComparison.Ordinal) && node.PersonId >= 0 && onOpenPerson != null)
                        onOpenPerson(node.PersonId);
                    else if (node.CityId >= 0)
                    {
                        selectedBureauCityId = node.CityId;
                        Refresh();
                    }
                }, minHeight: 196f, maxHeight: 340f));
                bTreeCard.Add(Say(T("点击树中任一民州或军府可展开其三槽属官分支；点击属官节点可直达其宗族人物卡。")));
                contentHost.Add(bTreeCard);
            }

            // Card 1: Bureau List
            var listCard = ShellFrame.Card(T("民州与军府名录"), "city", Arc.Badge(filtered.Count + T(" 处"), "c"));
            var bl = Arc.ListBlock();
            if (filtered.Count == 0)
            {
                Arc.ListRow(bl, T("暂无符合条件的地方官署"), null, "—");
            }
            else
            {
                foreach (var b in filtered.Take(12))
                {
                    int cid = b.CityId;
                    bool isSel = selected != null && b.CityId == selected.CityId;
                    int staffed = b.Slots.Count(s => s.HolderPersonId >= 0);
                    string kindText = b.Kind == AW3BureauKind.MilitaryCommandery ? "军府" : "民州";
                    string kindTone = b.Kind == AW3BureauKind.MilitaryCommandery ? "o" : "c";
                    Arc.ListRow(bl, T(b.BureauName), Arc.Badge(T(kindText), kindTone),
                        T($"署效 {b.Efficiency:0}% · {staffed}/{b.Slots.Count} 席"),
                        null, null, isSel ? "y" : null,
                        () => { selectedBureauCityId = cid; Refresh(); });
                }
            }
            listCard.Add(bl);
            listCard.Add(Say(T("内地城池置民州以安民减腐，临敌边城置军府以专司防务。")));
            Arc.GridAdd(grid, listCard);

            // Card 2: Selected Bureau 3-Slot Staffing
            var detCard = ShellFrame.Card(T("官署属官与效能"), "governance",
                selected != null ? Arc.Badge(T(selected.Kind == AW3BureauKind.MilitaryCommandery ? "军府" : "民州"),
                    selected.Kind == AW3BureauKind.MilitaryCommandery ? "o" : "c") : Arc.Badge(T("未选"), "m"));
            if (selected == null)
            {
                detCard.Add(Say(T("请在左侧点选一座州府官署。"), "m"));
            }
            else
            {
                detCard.Add(WideMeter(T("署效"), selected.Efficiency / 100f, $"{selected.Efficiency:0}%",
                    selected.Efficiency >= 75f ? MeterGreen : MeterOrange));
                var sl = Arc.ListBlock();
                var headRow = Arc.ListHead(sl, T("属官席位"), T("学派"), T("主官"));
                if (headRow.childCount >= 3) headRow[headRow.childCount - 1].style.minWidth = 58;
                foreach (var s in selected.Slots)
                {
                    int pid = s.HolderPersonId;
                    bool matched = pid >= 0 && !string.IsNullOrEmpty(s.PreferredSchoolId) &&
                                   string.Equals(s.HolderSchoolId, s.PreferredSchoolId, StringComparison.Ordinal);
                    string holderText = pid >= 0 ? s.HolderName : T("虚席");
                    string prefName = !string.IsNullOrEmpty(s.PreferredSchoolId) ? AW3SchoolCatalog.SchoolShortName(s.PreferredSchoolId) : "—";
                    var row = Arc.ListRow(sl, T(s.OfficeTitle),
                        matched ? Arc.Badge(T("学派契合"), "g") : (pid >= 0 ? Arc.Badge(T("在任"), "c") : Arc.Badge(T("缺员"), "r")),
                        null, null, pid >= 0 && !string.IsNullOrEmpty(s.HolderSchoolId) ? (Color?)SchoolColor(s.HolderSchoolId) : null, null,
                        pid >= 0 && onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                    row.Add(Arc.Col(T(prefName)));
                    var holderCol = Arc.Col(T(holderText));
                    holderCol.style.minWidth = 58;
                    row.Add(holderCol);
                }
                detCard.Add(sl);
                var city = selected.CityId >= 0 && selected.CityId < w.Cities.Count ? w.Cities[selected.CityId] : null;
                detCard.Add(Say(T(selected.Kind == AW3BureauKind.MilitaryCommandery
                    ? $"{selected.BureauName}为边陲重镇，都督与军司马协理防务。"
                    : $"{selected.BureauName}主理民政仓廪，满编且学派契合可大幅提升署效。")));
                if (city != null && city.Alive && onFocusTile != null)
                {
                    int tile = city.Tile;
                    detCard.Add(Arc.Button(T("定位 " + city.Name), "city", Arc.ButtonKind.Plain, () => onFocusTile(tile), big: true));
                }
            }
            Arc.GridAdd(grid, detCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 点官署属官可查看其人物与宗族；地方官署每三年依边疆态势评估民州/军府建制")));
        }

        // ---------- Page 3: 后宫妃嫔 ----------

        void BuildHaremPage(EmpireWorld w, Realm focusRealm, int activeRealmId)
        {
            string scopeTitle = activeRealmId >= 0 && focusRealm != null ? focusRealm.Name : T("天下");
            Head(scopeTitle, T("中宫位份与固定妃席，嫡庶子嗣传承"));

            var activeSeats = AW3CourtAdapter.GetHaremSeats(w, activeRealmId, activeOnly: true);
            var pastSeats = AW3CourtAdapter.GetHaremSeats(w, activeRealmId, activeOnly: false).Where(s => !s.Active).ToList();
            var principal = activeSeats.FirstOrDefault(s => s.Kind == AW3HaremKind.PrincipalWife);
            int consortCount = activeSeats.Count(s => s.Kind == AW3HaremKind.Consort);
            var snap = activeRealmId >= 0 ? AW3CourtAdapter.GetRealmSnapshot(w, activeRealmId) : null;
            int cap = snap != null ? snap.ConsortCapacity : activeSeats.Select(s => s.RealmId).Distinct().Count() * 4;
            int totalChildren = activeSeats.Sum(s => s.ChildrenBorn) + pastSeats.Sum(s => s.ChildrenBorn);

            ShellFrame.Stats(contentHost,
                ("phoenix", T("中宫主位"), principal != null ? T(principal.ConsortName) : T("暂缺"), ShellColors.Tone(principal != null ? "y" : "m")),
                ("cocoons", T("在位妃嫔"), consortCount + T(" 位"), ShellColors.Tone("c")),
                ("tablet", T("妃席上限"), cap + T(" 席"), ShellColors.Tone(null)),
                ("people", T("后宫育嗣"), totalChildren + T(" 人"), ShellColors.Tone(totalChildren > 0 ? "g" : "m")));

            // Full-Width Visual Imperial/Royal Harem & Legitimate/Consort Offspring Tree!
            Realm haremRealm = focusRealm ?? (activeSeats.Count > 0 && activeSeats[0].RealmId >= 0 && activeSeats[0].RealmId < w.Realms.Count ? w.Realms[activeSeats[0].RealmId] : null);
            if (haremRealm != null && haremRealm.Alive)
            {
                var hTree = AW3OrgTreeLayout.BuildHaremTree(
                    w, haremRealm,
                    nodeWidth: 128f,
                    nodeHeight: 66f,
                    gapX: 8f,
                    gapY: 24f);
                var hTreeCard = ShellFrame.Card(
                    T($"{haremRealm.Name} · 中宫后宫与嫡庶世系树"),
                    "phoenix",
                    Arc.Badge(T($"{hTree.MaxDepth + 1}代 · {hTree.Nodes.Count}人"), "y"));
                hTreeCard.Add(Arc.Legend(
                    ((Color)MeterGold, T("帝王 / 中宫正室 / 嫡出子嗣")),
                    (new Color32(196, 106, 132, 255), T("固定妃席（德/丽/庄/贤等妃）")),
                    ((Color)MeterCyan, T("庶出皇子与公主"))));
                hTreeCard.Add(ArcOrgTree.Build(hTree, T, selectedTreeNodeId, node =>
                {
                    selectedTreeNodeId = node.NodeId;
                    if (node.PersonId >= 0 && onOpenPerson != null) onOpenPerson(node.PersonId);
                    else Refresh();
                }, minHeight: 196f, maxHeight: 340f));
                hTreeCard.Add(Say(T("金色主脉标示中宫皇后与嫡出正统子嗣，旁支列固定妃席与庶出宗室；点击节点查阅人物宗族。")));
                contentHost.Add(hTreeCard);
            }

            var grid = Arc.Grid(2);

            // Card 1: Active Principal Wife & Fixed Imperial/Royal Consort Seats
            var curCard = ShellFrame.Card(T("中宫与现位妃嫔"), "phoenix", Arc.Badge(activeSeats.Count + T(" 位"), "y"));
            var cl = Arc.ListBlock();
            Arc.ListHead(cl, T("姓名与位份"), T("母族"), T("宠爱"), T("子嗣"));
            if (activeSeats.Count == 0)
            {
                Arc.ListRow(cl, T("当前君主尚无入册后妃"), null, "—");
            }
            else
            {
                foreach (var s in activeSeats.Take(10))
                {
                    int pid = s.ConsortPersonId;
                    string tone = s.Kind == AW3HaremKind.PrincipalWife ? "y" : "c";
                    var row = Arc.ListRow(cl, T(s.ConsortName), Arc.Badge(T(s.Title), tone), null, null, null,
                        s.Kind == AW3HaremKind.PrincipalWife ? "y" : null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
                    row.Add(Arc.Col(T(s.OriginClanName)));
                    row.Add(Arc.Col(s.Favor.ToString()));
                    row.Add(Arc.Col(s.ChildrenBorn + T(" 子")));
                }
            }
            curCard.Add(cl);
            curCard.Add(Say(principal != null
                ? T($"中宫{principal.Title}「{principal.ConsortName}」统摄后宫；帝国上限 1 后 9 妃，王国上限 1 后 4 妃。")
                : T("中宫虚悬，待择名门淑女册立主位。")));
            Arc.GridAdd(grid, curCard);

            // Card 2: Legitimate vs Consort Royal Children & Past Harem Archive
            var kidCard = ShellFrame.Card(T("王室嫡庶子嗣与往事"), "people", Arc.Badge(T($"往事 {pastSeats.Count}"), "m"));
            var kl = Arc.ListBlock();
            Realm shownRealm = focusRealm ?? (activeSeats.Count > 0 && activeSeats[0].RealmId >= 0 && activeSeats[0].RealmId < w.Realms.Count ? w.Realms[activeSeats[0].RealmId] : null);
            int childRows = 0;
            if (shownRealm?.Ruler != null && shownRealm.Ruler.Alive)
            {
                var ruler = shownRealm.Ruler;
                var princId = principal != null && principal.RulerPersonId == ruler.Id ? principal.ConsortPersonId : -1;
                foreach (var ch in ruler.Children.Where(c => c != null && c.Alive).Take(6))
                {
                    int cpid = ch.Id;
                    bool isLegit = (princId >= 0 && (ch.Mother?.Id == princId || ch.Father?.Id == princId)) ||
                                   (ruler.Spouse != null && (ch.Mother == ruler.Spouse || ch.Father == ruler.Spouse));
                    string sexLabel = ch.Sex == Sex.Male ? "皇子/公子" : "公主/宗女";
                    Arc.ListRow(kl, AW3SchoolAdapter.ScholarDisplayName(w, cpid),
                        Arc.Badge(T(isLegit ? "嫡出" : "庶出"), isLegit ? "y" : "c"),
                        T($"{w.AgeOf(ch)} 岁 · {sexLabel}"),
                        null, null, null,
                        onOpenPerson != null ? (Action)(() => onOpenPerson(cpid)) : null);
                    childRows++;
                }
            }
            foreach (var p in pastSeats.Take(Math.Max(2, 6 - childRows)))
            {
                int pid = p.ConsortPersonId;
                Arc.ListRow(kl, T($"{p.Title} {p.ConsortName}（{p.RulerName}朝）"),
                    Arc.Badge(T(string.IsNullOrEmpty(p.EndReason) ? "归档" : p.EndReason), "m"),
                    T($"育 {p.ChildrenBorn} 子"), null, null, "m",
                    onOpenPerson != null ? (Action)(() => onOpenPerson(pid)) : null);
            }
            if (kl.childCount == 0) Arc.ListRow(kl, T("暂未录得后宫子嗣或前朝归档"), null, "—");
            kidCard.Add(kl);
            kidCard.Add(Say(T("正室所出记为「嫡出」，诸妃所出记为「庶出」；君主更替后先朝后宫自动归档留史。")));
            Arc.GridAdd(grid, kidCard);

            contentHost.Add(grid);
            contentHost.Add(Arc.Note(T("· 点后妃或王室子嗣可打开其宗族人物卡；位份一经册封不因年长黜降")));
        }

        // ---------- Helpers ----------

        VisualElement WideMeter(string label, float fraction, string valueText, Color colour)
        {
            var m = Arc.Meter(label, Mathf.Clamp01(fraction), valueText, colour);
            if (m.childCount > 0)
            {
                m[0].style.width = StyleKeyword.Auto;
                m[0].style.minWidth = 36;
                m[0].style.marginRight = 6;
            }
            return m;
        }

        static Realm ResolveTreeRealm(EmpireWorld w, Realm focusRealm, List<AW3OfficialCareerRecord> seated)
        {
            if (focusRealm != null && focusRealm.Alive) return focusRealm;
            if (seated != null && seated.Count > 0)
            {
                int rid = seated[0].RealmId;
                if (rid >= 0 && rid < w.Realms.Count && w.Realms[rid].Alive) return w.Realms[rid];
            }
            return w.LiveRealms.FirstOrDefault(r => r != null && r.Alive);
        }

        static Color SchoolColor(string schoolId)
        {
            var def = AW3SchoolCatalog.FindSchool(schoolId);
            return Hud.Rgb(def != null ? def.ColorRgb : 0xB44335u);
        }
    }
}
