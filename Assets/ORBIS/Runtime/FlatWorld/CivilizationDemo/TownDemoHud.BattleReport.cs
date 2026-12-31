using System;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        // Day ledger: the title, close and enter controls stay fixed. Only the
        // details scroll on short displays, clear of the map and terrain desk.
        const float ReportWidth = 512f, ReportHeight = 552f;
        Pane ck3Panel, reportBody;
        ScrollView reportScroll;
        Label reportTitle, reportDay, reportTerrain;
        VisualElement reportMark;
        BattleKey reportEnter;
        Ck3BattleSimulation displayedReport;
        int displayedDay, reportTab;
        string displayedEvent;
        bool displayedCanEnter;
        Ck3BattlePhase displayedPhase;
        Action zoomReport, closeReport;

        internal bool IsCk3BattlePanelVisible => Showing(ck3Panel);
        internal string BattlePanelTitle => reportTitle?.text ?? "";

        void BuildReport()
        {
            ck3Panel = BattlePane("ck3MapNumericalBattlePanel", ReportWidth, ReportHeight, ShellStyle.Window);
            var top = ck3Panel.Sub(8f, 8f, ReportWidth - 16f, 40f).Style(ShellStyle.Header);
            reportMark = top.Picture(null, 8f, 6f, 28f, 28f);
            reportTitle = top.Text("", 44f, 0f, 262f, 40f, ShellColors.Cream, 16f);
            reportTitle.pickingMode = PickingMode.Position;
            ShellTip.Attach(reportTitle, () => (reportTitle.text, null));
            reportEnter = new BattleKey(top, 310f, 6f, 144f, 28f, "field-inspect", "进入实时战场", () => zoomReport?.Invoke());
            new BattleKey(top, 458f, 6f, 30f, 28f, "field-report-close", "×", () => closeReport?.Invoke(), "关闭战报。");
            reportDay = ck3Panel.Text("", 16f, 50f, 116f, 28f, ShellColors.Gold);
            reportTerrain = ck3Panel.Text("", 132f, 50f, 364f, 28f, ShellColors.Text, 14f, TextAnchor.MiddleRight);
            reportScroll = new ScrollView(ScrollViewMode.Vertical) { name = "campaign-report",
                horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Auto };
            reportScroll.AddToClassList("ec-shell");
            reportScroll.style.translate = new Translate(0f, 0f);
            ck3Panel.Put(reportScroll, 12f, 80f, ReportWidth - 24f, ReportHeight - 92f);
            reportBody = Pane.Create(reportScroll, 0f, 0f, ReportWidth - 36f, ReportHeight - 92f);
            reportBody.Root.style.position = Position.Relative;
            reportBody.Root.style.flexShrink = 0f;
        }

        void FitReport()
        {
            float w = Root.layout.width, h = Root.layout.height;
            if (!(w > 0f && h > 0f)) return;
            float scale = Mathf.Clamp((w * .5f - 20f) / ReportWidth, .25f, 1f);
            float height = Mathf.Clamp(Mathf.Floor((h - BattleTop - 220f) / scale), 196f, ReportHeight);
            ck3Panel.Root.style.height = height;
            reportScroll.style.height = height - 92f;
            reportBounds = PlaceBattle(ck3Panel, w - 12f - ReportWidth * scale, BattleTop, scale);
            reportBounds.height = height * scale;
        }

        void HideReport()
        {
            if (displayedReport == null) return;
            Visible(ck3Panel.Root, false);
            displayedReport = null;
            displayedEvent = null;
            zoomReport = closeReport = null;
            reportBounds = default;
        }

        internal void UpdateCk3MapBattleHud(TownArmyMapLayer.FieldBattleEncounter encounter, Action onZoomRts, Action onClose)
        {
            EnsureBattleHud();
            LeaveFieldControls();
            Visible(rtsConsole.Root, false);
            var sim = encounter?.Ck3Sim;
            if (sim == null) { HideReport(); return; }
            zoomReport = onZoomRts;
            closeReport = onClose;
            FitReport();
            if (IsCk3BattlePanelVisible && displayedReport == sim && displayedDay == sim.BattleDay &&
                displayedEvent == sim.LastEventLog && displayedCanEnter == encounter.CanObserve && displayedPhase == sim.Phase) return;

            if (displayedReport != sim)
            {
                reportTab = 0;
                reportScroll.scrollOffset = Vector2.zero;
            }
            displayedDay = sim.BattleDay;
            displayedReport = sim;
            displayedEvent = sim.LastEventLog;
            displayedCanEnter = encounter.CanObserve;
            displayedPhase = sim.Phase;
            var a = sim.Attacker;
            var b = sim.Defender;
            reportMark.style.backgroundImage = new StyleBackground(ShellArt.Icon(BattleArtAtlas.TheaterIcon(sim.Theater)));
            reportTitle.text = sim.IsFinished ? "会战落幕 · " + (sim.WinnerSide == 0 ? a.RealmName : b.RealmName) + " 胜"
                : $"{BattleArtAtlas.TheaterName(sim.Theater)} · {a.RealmName} 对 {b.RealmName}";
            reportDay.text = sim.IsFinished ? $"历时 {sim.BattleDay} 日" : $"第 {sim.BattleDay} 日";
            reportTerrain.text = $"{Ck3BattleSimulation.TerrainLabel(sim.Terrain)} · {sim.Conditions} · 战宽 {sim.CombatWidth:N0}" +
                (sim.RiverCrossing ? $" · 渡河 {a.CrossingPenalty:+0;-0;0}" : "");
            string lockText = sim.IsFinished ? "会战已结束" : sim.Phase == Ck3BattlePhase.Pursuit ? "正在结算追击"
                : !encounter.CanObserve ? "海岸过窄 · 推演中" : null;
            reportEnter.Control.text = lockText ?? "进入实时战场";
            reportEnter.Control.tooltip = lockText ?? "按现有兵力和士气进入战场。";
            reportEnter.State(enabled: lockText == null, primary: true);
            DrawReportBody();
            Visible(ck3Panel.Root, true);
        }

        void DrawReportBody()
        {
            var sim = displayedReport;
            if (sim == null) return;
            var a = sim.Attacker;
            var b = sim.Defender;
            reportBody.Root.Clear();
            var body = reportBody.Sub(0f, 0f, reportBody.W, reportBody.H);
            const float step = 120f;
            for (int i = 0; i < 4; i++)
            {
                bool current = (int)sim.Phase == i, done = (int)sim.Phase > i;
                var phase = body.Sub(i * step, 0f, step - 4f, 26f).Style(current ? ShellStyle.ChipOn : ShellStyle.Chip);
                phase.Text((done ? "✓ " : (i + 1) + "  ") + Ck3BattleSimulation.PhaseLabel((Ck3BattlePhase)i),
                    2f, 0f, phase.W - 4f, 26f, current ? ShellColors.TabOn : done ? ShellColors.Green : ShellColors.Muted, 14f, TextAnchor.MiddleCenter);
            }
            body.Fill(0f, 40f, 14f, 10f, Team(a.TeamRgb));
            body.Fill(body.W - 14f, 40f, 14f, 10f, Team(b.TeamRgb));
            body.Text($"攻 · {a.AliveSoldiers:N0} 人   {a.RealmName}", 22f, 30f, 212f, 28f, ShellColors.Text, 15f);
            body.Text($"守 · {b.AliveSoldiers:N0} 人   {b.RealmName}", 242f, 30f, 212f, 28f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            BalanceBar(body, 0f, 60f, body.W, out var left, out var right);
            SetBalance(left, right, a.AliveSoldiers, b.AliveSoldiers, a.TeamRgb, b.TeamRgb);
            body.Text(sim.AdvantageSummaryText(), 0f, 72f, body.W, 26f, ShellColors.Orange, 15f, TextAnchor.MiddleCenter);

            void Page(int i)
            {
                if (i == reportTab) return;
                reportTab = i;
                DrawReportBody();
            }
            var tabs = body.Sub(0f, 102f, 330f, 30f);
            tabs.Root.name = "field-report-tabs";
            tabs.Chips(0f, 0f, ("军情", reportTab == 0, () => Page(0)),
                ("将领与交锋", reportTab == 1, () => Page(1)), ("逐日战报", reportTab == 2, () => Page(2)));
            body.Text(reportTab == 2 ? $"最近 {sim.ReportCount} 条" : "左攻 · 右守", 336f, 102f, 140f, 30f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
            var detail = body.Sub(0f, 140f, body.W, 260f);
            detail.Root.name = "field-report-page-" + reportTab;
            if (reportTab == 2) DrawDailyReports(detail, sim);
            else
            {
                DrawBattleSide(detail, 0f, a, reportTab == 1);
                DrawBattleSide(detail, (body.W + 8f) / 2f, b, reportTab == 1);
            }
            if (!string.IsNullOrEmpty(sim.LastEventLog))
            {
                var note = body.Text(sim.LastEventLog, 0f, 408f, body.W, 48f, ShellColors.Orange, 14f, TextAnchor.UpperLeft, true);
                note.style.overflow = Overflow.Hidden;
                note.pickingMode = PickingMode.Position;
                ShellTip.Attach(note, "最新战况", sim.LastEventLog);
            }
        }

        static void DrawBattleSide(Pane parent, float x, Ck3BattleSide s, bool combat)
        {
            float width = (parent.W - 8f) / 2f;
            var card = parent.Card(x, 0f, width, parent.H, combat ? s.CommanderName : s.Doctrine,
                s.Side == 0 ? "sword" : "shield", combat ? $"军事 {s.CommanderMartial}" : s.RealmName);
            void Line(int index, string title, string value, Color32? ink = null, string tip = null) =>
                card.Line(4f, index * 28f, card.W - 8f, null, title, value, ink, tip);
            if (combat)
            {
                card.Fill(0f, 0f, card.W, 56f, ShellColors.Cell);
                Line(0, s.CommanderTrait, $"{s.CommanderTraitAdvantage:+0;-0;0}", ShellColors.Gold);
                Line(1, "交锋优势", $"{s.TotalAdvantage:+0;-0;0}", ShellColors.Cyan,
                    $"军事 {s.CommanderMartial} · 地形 {s.TerrainAdvantage:+0;-0;0} · 渡河 {s.CrossingPenalty:+0;-0;0} · 掷骰 {s.DiceRoll:+0;-0;0}");
                Line(2, "日伤害", $"{s.DailyDamageOutput:0}");
                Line(3, "坚韧", $"{s.EffectiveToughness:0.0}");
                Line(4, "克制效率", $"{100 * s.AvgCounterEfficiency:0}%");
                Line(5, "战宽利用", $"{100 * s.CombatWidthFactor:0}%");
                Line(6, "在阵将领", $"{s.KnightsAlive} / {s.Knights.Count}", ShellColors.Gold,
                    $"追击 {s.TotalPursuit:0} · 掩护 {s.TotalScreen:0}");
            }
            else
            {
                Line(0, "初始兵力", s.InitialSoldiers.ToString("N0"));
                card.Meter(4f, 28f, card.W - 8f, null, "士气", s.Morale * .01f, ReadinessInk(s.Morale * .01f), $"{s.Morale:0}%", 38f, 48f);
                card.Meter(4f, 56f, card.W - 8f, null, "补给", s.Supply, ReadinessInk(s.Supply), $"{s.Supply * 100:0}%", 38f, 48f);
                card.Meter(4f, 84f, card.W - 8f, null, "疲劳", s.Fatigue * .01f, s.Fatigue > 70f ? ShellColors.Red : ShellColors.Orange, $"{s.Fatigue:0}", 38f, 48f);
                card.Fill(0f, 112f, card.W, 56f, ShellColors.Cell);
                Line(4, "预备队", s.Reserves.ToString("N0"));
                Line(5, "阵亡", s.Killed.ToString("N0"), s.Killed > 0 ? ShellColors.Orange : ShellColors.Text);
                Line(6, "溃散 / 逃兵", $"{s.Routed:N0} / {s.Deserters:N0}");
            }
        }

        static void DrawDailyReports(Pane card, Ck3BattleSimulation sim)
        {
            if (sim.ReportCount == 0) { card.Empty("book", "接战后按日记载双方战损"); return; }
            card.Fill(0f, 0f, card.W, card.H, ShellColors.Cell);
            for (int i = -1; i < sim.ReportCount; i++)
            {
                bool head = i < 0;
                var day = head ? default : sim.Report(i);
                float y = (i + 1) * 28f + 4f;
                var ink = head ? ShellColors.Muted : ShellColors.Text;
                card.Text(head ? "日期" : $"第{day.Day}日", 8f, y, 66f, 28f, head ? ink : ShellColors.Gold, 14f);
                card.Text(head ? "攻方 / 守方" : day.AttackPlan + " / " + day.DefensePlan, 80f, y, 180f, 28f, ink, 14f);
                card.Text(head ? "攻损" : day.AttackLoss.ToString("N0"), 268f, y, 92f, 28f, ink, 14f, TextAnchor.MiddleRight);
                card.Text(head ? "守损" : day.DefenseLoss.ToString("N0"), 376f, y, 92f, 28f, ink, 14f, TextAnchor.MiddleRight);
            }
        }
    }
}
