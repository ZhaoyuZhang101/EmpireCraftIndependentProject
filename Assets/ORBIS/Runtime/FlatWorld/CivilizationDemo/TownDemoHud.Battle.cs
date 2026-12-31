using System;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // The map, field and siege share one set of retained controls. Pane uses the
    // same pixel coordinates, frames, palette and font as the 战争 archive.
    internal sealed partial class TownDemoHud
    {
        const float BattleTop = 76f, BattleGap = 8f;
        const float CommandWidth = 736f, BannerHeight = 120f;
        Pane battleBanner, battleFacts;
        VisualElement battleMark, battleFlagA, battleFlagB, battleBarA, battleBarB;
        Label battleTitle, battleLeftLbl, battleRightLbl, battleClock, battleTicker;
        readonly Label[] factLabels = new Label[10];
        BattleKey fieldPause, fieldSpeed, fieldControl, fieldExit, fieldMore;
        TownBattlefieldView commandView;
        TownDemoView siegeView;
        TownArmyMapLayer inspectedArmy;
        Action exitBattle;
        bool battleHudInitialized;
        int factCount;
        readonly int[] factNumbers = new int[10];
        readonly string[] factNames = new string[10];
        string eventText, matchup;

        // Keep real Button targets for keyboard activation, press sounds and
        // player probes. ShellPaint belongs on their parent, behind the text.
        sealed class BattleKey
        {
            public readonly Pane Frame;
            public readonly Button Control;

            public BattleKey(Pane parent, float x, float y, float w, float h, string key, string label, Action action, string help = null)
            {
                Frame = parent.Sub(x, y, w, h);
                Frame.Root.pickingMode = PickingMode.Position;
                Control = new Button(action) { name = key, text = label, tooltip = help };
                Control.AddToClassList("battle-command");
                Frame.Put(Control, 0f, 0f, w, h);
                ShellTip.Attach(Frame.Root, () => string.IsNullOrEmpty(Control.tooltip)
                    ? (null, null) : (Control.text, Control.tooltip));
                State();
            }

            public void Show(bool show) => Visible(Frame.Root, show);

            public void State(bool selected = false, bool enabled = true, bool primary = false)
            {
                if (Control.enabledSelf != enabled) Control.SetEnabled(enabled);
                Frame.Style(!enabled ? ShellStyle.ButtonOff : selected ? ShellStyle.CellOn :
                    primary ? ShellStyle.Button : ShellStyle.ButtonQuiet);
                Control.style.color = (Color)(!enabled ? ShellColors.Muted : selected ? ShellColors.TabOn :
                    primary ? ShellColors.Cream : ShellColors.Text);
            }
        }

        Pane BattlePane(string key, float w, float h, ShellStyle style = ShellStyle.Card, bool interactive = true)
        {
            var pane = Pane.Create(Root, 0f, 0f, w, h).Style(style);
            var box = pane.Root;
            box.name = key;
            ShellFont.Apply(box);
            box.style.transformOrigin = new TransformOrigin(0f, 0f, 0f);
            if (interactive)
            {
                box.pickingMode = PickingMode.Position;
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            }
            Visible(box, false);
            return pane;
        }

        static VisualElement Swatch(Pane parent, float x, float y, float w, float h, Color32 colour)
        {
            var el = parent.Sub(x, y, w, h).Root;
            el.style.backgroundColor = (Color)colour;
            return el;
        }

        // A fill lives in its own trough. Its percentage is independent of
        // zoom, and an empty side occupies zero pixels even at the last tick.
        static VisualElement Gauge(Pane parent, float x, float y, float width, float height)
        {
            var trough = parent.Sub(x, y, width, height);
            trough.Fill(0f, 0f, width, height, ShellColors.Trough);
            return Swatch(trough, 0f, 0f, width, height, ShellColors.Green);
        }

        static void Level(VisualElement fill, float amount, Color32 ink)
        {
            fill.style.width = Length.Percent(100f * Mathf.Clamp01(amount));
            fill.style.backgroundColor = (Color)ink;
        }

        static Color32 ReadinessInk(float ratio) => ratio > .55f ? ShellColors.Green : ratio > .28f ? ShellColors.Orange : ShellColors.Red;
        static Color32 Team(uint rgb) => ShellColors.Hex((int)rgb);

        static void BalanceBar(Pane pane, float x, float y, float wide, out VisualElement left, out VisualElement right)
        {
            var bar = pane.Sub(x, y, wide, 10f);
            bar.Fill(0f, 0f, wide, 10f, ShellColors.Trough);
            left = Swatch(bar, 0f, 0f, 0f, 10f, ShellColors.Neutral);
            right = Swatch(bar, 0f, 0f, 0f, 10f, ShellColors.Neutral);
            right.style.left = StyleKeyword.Auto;
            right.style.right = 0f;
            var mid = bar.Sub(wide / 2f - 1f, -2f, 2f, 14f);
            mid.Fill(0f, 0f, 2f, 14f, ShellColors.Cream);
        }

        static void SetBalance(VisualElement left, VisualElement right, int a, int b, uint inkA, uint inkB)
        {
            float total = Mathf.Max(1f, (float)a + b);
            Level(left, a / total, Team(inkA));
            Level(right, b / total, Team(inkB));
        }

        static bool Showing(Pane pane) => pane != null && pane.Root.style.display == DisplayStyle.Flex;

        // Align fixed pixel layouts after a resize or selection change. The
        // upper left belongs to the news column, the lower right to the map.
        static Rect PlaceBattle(Pane pane, float left, float top, float scale)
        {
            var box = pane.Root;
            box.style.left = Mathf.Round(left);
            box.style.top = Mathf.Round(top);
            box.style.scale = new Scale(new Vector3(scale, scale, 1f));
            return new Rect(Mathf.Round(left), Mathf.Round(top), pane.W * scale, pane.H * scale);
        }

        Rect bannerBounds, commandBounds, planBounds, reportBounds;
        VisualElement newsPanel, nationPanel, miniPanel;
        static bool OnScreen(VisualElement el) => el?.panel != null && el.visible && el.resolvedStyle.display != DisplayStyle.None;

        Rect Dock(Pane pane, float y, bool bottom)
        {
            float w = Root.layout.width, max = w - BattleGap, min = BattleGap;
            float baseY = bottom ? Root.layout.height - y - pane.H : y;
            void Reserve(VisualElement el)
            {
                if (!OnScreen(el)) return;
                var panel = Root.WorldToLocal(el.worldBound);
                if (panel.yMax <= baseY || panel.yMin >= baseY + pane.H) return;
                if (panel.center.x < w * .5f && panel.xMax < w * .6f) min = Mathf.Max(min, panel.xMax + BattleGap);
                if (panel.center.x >= w * .5f && panel.xMin > w * .4f) max = Mathf.Min(max, panel.xMin - BattleGap);
            }
            Reserve(newsPanel);
            Reserve(nationPanel);
            Reserve(miniPanel);
            float scale = Mathf.Clamp((max - min) / pane.W, .25f, 1f);
            float left = Mathf.Clamp((w - pane.W * scale) * .5f, min, Mathf.Max(min, max - pane.W * scale));
            return PlaceBattle(pane, left, bottom ? Root.layout.height - y - pane.H * scale : y, scale);
        }

        void PlaceBattleControls()
        {
            if (!(Root.layout.width > 0f && Root.layout.height > 0f)) return;
            bannerBounds = commandBounds = planBounds = default;
            if (Showing(battleBanner))
            {
                bannerBounds = Dock(battleBanner, BattleTop, false);
                if (Showing(battleFacts))
                {
                    var extra = Dock(battleFacts, bannerBounds.yMax + 4f, false);
                    bannerBounds.yMax = extra.yMax;
                }
            }
            float floor = commandView != null ? 12f : 148f;
            if (Showing(rtsConsole)) commandBounds = Dock(rtsConsole, floor, true);
            else if (Showing(battleRosterBar)) commandBounds = Dock(battleRosterBar, floor, true);
            if (Showing(planBar)) planBounds = Dock(planBar, floor + commandBounds.height + (commandBounds.height > 0f ? BattleGap : 0f), true);
        }

        void EnsureBattleHud()
        {
            if (battleHudInitialized) return;
            battleHudInitialized = true;
            var host = Root.parent?.parent;
            newsPanel = host?.Q("ecFeed");
            nationPanel = host?.Q("ecInfo");
            miniPanel = host?.Q("minimap")?.parent;
            BuildHoverCard();
            BuildBattleBanner();
            BuildPlanBar();
            BuildRegimentDesk();
            BuildReport();
        }

        void BuildBattleBanner()
        {
            var bar = battleBanner = BattlePane("rtsBattleBanner", CommandWidth, BannerHeight, ShellStyle.Window);
            var header = bar.Sub(8f, 8f, bar.W - 16f, 40f).Style(ShellStyle.Header);
            battleMark = header.Picture(null, 8f, 6f, 28f, 28f);
            battleTitle = header.Text("", 44f, 0f, 296f, 40f, ShellColors.Cream, 17f);
            battleTitle.pickingMode = PickingMode.Position;
            ShellTip.Attach(battleTitle, () => (battleTitle.text, matchup));

            fieldPause = new BattleKey(header, 344f, 6f, 52f, 28f, "field-pause", "暂停", () =>
            {
                if (commandView != null) commandView.Paused = !commandView.Paused;
            }, "只控制这场战斗。");
            fieldSpeed = new BattleKey(header, 400f, 6f, 60f, 28f, "field-tempo", "1×", () =>
            {
                if (commandView == null) return;
                float speed = commandView.SpeedMultiplier;
                commandView.SpeedMultiplier = speed < .5f ? .5f : speed < 1f ? 1f : speed < 2f ? 2f : .25f;
            }, "战场速度依次为 0.25×、0.5×、1×、2×。");
            fieldControl = new BattleKey(header, 464f, 6f, 84f, 28f, "field-order-auto", "统帅指挥", () =>
            {
                var sim = commandView?.Sim;
                if (sim == null) return;
                if (!sim.PlayerAiAutoControl || HasIndividualOrders(sim)) sim.RestoreCommand();
                else sim.PlayerAiAutoControl = false;
            });
            fieldMore = new BattleKey(header, 552f, 6f, 52f, 28f, "field-stats", "战况", () =>
            {
                Visible(battleFacts.Root, !Showing(battleFacts));
                fieldMore.State(Showing(battleFacts));
                PlaceBattleControls();
            }, "展开本场交战数据。");
            fieldExit = new BattleKey(header, 608f, 6f, 104f, 28f, "field-exit", "返回大地图", () => exitBattle?.Invoke());

            battleFlagA = Swatch(bar, 16f, 57f, 14f, 10f, ShellColors.Neutral);
            battleFlagB = Swatch(bar, bar.W - 30f, 57f, 14f, 10f, ShellColors.Neutral);
            battleFlagA.name = "field-attacker-flag";
            battleFlagB.name = "field-defender-flag";
            battleLeftLbl = bar.Text("", 38f, 50f, 278f, 24f, ShellColors.Text, 15f);
            battleRightLbl = bar.Text("", bar.W - 316f, 50f, 278f, 24f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            battleLeftLbl.pickingMode = battleRightLbl.pickingMode = PickingMode.Position;
            ShellTip.Attach(battleLeftLbl, () => ("攻方", battleLeftLbl.text));
            ShellTip.Attach(battleRightLbl, () => ("守方", battleRightLbl.text));
            battleClock = bar.Text("", 316f, 50f, 104f, 24f, ShellColors.Gold, 15f, TextAnchor.MiddleCenter);
            BalanceBar(bar, 16f, 76f, bar.W - 32f, out battleBarA, out battleBarB);
            battleTicker = bar.Text("", 16f, 88f, bar.W - 32f, 24f, ShellColors.Orange, 14f, TextAnchor.MiddleCenter);
            battleTicker.pickingMode = PickingMode.Position;
            ShellTip.Attach(battleTicker, () => ("最新战况", eventText));

            battleFacts = BattlePane("field-statistics", CommandWidth, 68f);
            for (int i = 0; i < factLabels.Length; i++)
                factLabels[i] = battleFacts.Text("", 12f + 144f * (i % 5), 8f + 26f * (i / 5), 136f, 26f, ShellColors.Text, 14f, TextAnchor.MiddleCenter);
        }

        void ShowMatch(string icon, string title, string teams, int a, int b, uint inkA, uint inkB, string left, string right, float elapsed, string note)
        {
            battleMark.style.backgroundImage = new StyleBackground(ShellArt.Icon(icon));
            matchup = teams;
            battleTitle.text = title;
            battleFlagA.style.backgroundColor = (Color)Team(inkA);
            battleFlagB.style.backgroundColor = (Color)Team(inkB);
            battleLeftLbl.text = left;
            battleRightLbl.text = right;
            battleClock.text = $"{(int)elapsed / 60:00}:{(int)elapsed % 60:00}";
            SetBalance(battleBarA, battleBarB, a, b, inkA, inkB);
            eventText = battleTicker.text = note;
            Visible(battleBanner.Root, true);
        }

        static bool HasIndividualOrders(RtsFieldBattleSim sim)
        {
            foreach (var u in sim.Units)
                if (u.Side == 0 && u.IsCombatCapable && (u.HasManualMoveOrder || u.ManualTargetUnitId >= 0 || u.OrderOverride.HasValue)) return true;
            return false;
        }

        void RefreshFacts(RtsFieldBattleSim sim)
        {
            if (!Showing(battleFacts)) return;
            factCount = 0;
            void Count(string label, int n)
            {
                int i = factCount++;
                if (factNames[i] == label && factNumbers[i] == n) return;
                factNames[i] = label;
                factNumbers[i] = n;
                factLabels[i].text = $"{label}  {n:N0}";
            }
            if (sim.Era != RtsBattleEra.Classic)
            {
                Count("排枪", sim.TotalMusketVolleys);
                Count("三眼铳", sim.TotalHandgonneBursts);
                Count("半回旋", sim.TotalCaracoleVolleys);
                Count("方阵拒骑", sim.TotalSquareBraces);
                Count("逃兵", sim.TotalDeserters);
                Count("炮击", sim.TotalCannonSalvos);
                Count("跳弹", sim.TotalRicochetBounces);
                Count("霰弹", sim.TotalCanisterBlasts);
                Count("榴弹", sim.TotalShellExplosions);
                Count("溃退", sim.TotalRouts);
            }
            else if (sim.Theater == EeBattleTheater.Land)
            {
                Count("冲锋", sim.TotalCharges);
                Count("侧背", sim.TotalFlankHits);
                Count("格挡", sim.Parries);
                Count("破防", sim.GuardsBroken);
                Count("溃退", sim.TotalRouts);
                Count("箭雨", sim.TotalArrowVolleys);
                Count("炮击", sim.TotalCannonSalvos);
                Count("逃兵", sim.TotalDeserters);
                Count("布阵", sim.PlansIssued);
                Count("调防", sim.TacticalReassignments);
            }
            else
            {
                Count("重火力", sim.TotalCannonSalvos);
                Count("其他射击", sim.TotalArrowVolleys);
                Count("溃退", sim.TotalRouts);
                Count("布阵", sim.PlansIssued);
                Count("调防", sim.TacticalReassignments);
                factNames[factCount] = null;
                factLabels[factCount++].text = "攻方  " + sim.AttackerPlan;
                factNames[factCount] = null;
                factLabels[factCount++].text = "守方  " + sim.DefenderPlan;
            }
            for (int i = factCount; i < factLabels.Length; i++)
            {
                factNames[i] = null;
                factLabels[i].text = "";
            }
        }

        void CloseFacts()
        {
            Visible(battleFacts.Root, false);
            fieldMore.State();
        }

        internal void UpdateFieldBattleHud(TownBattlefieldView battle, float dt, Action onExit)
        {
            if (battle == null) { HideBattleHud(); return; }
            EnsureBattleHud();
            if (commandView != battle)
            {
                CloseFacts();
                ForgetRoster();
                regimentPage = 0;
                commandView = battle;
            }
            inspectedArmy = null;
            siegeView = null;
            exitBattle = onExit;
            HideReport();
            var sim = battle.Sim;
            bool live = sim.WinnerSide < 0;
            fieldMore.Show(true);
            fieldPause.Show(live);
            fieldSpeed.Show(live);
            fieldControl.Show(live);
            fieldPause.Control.text = battle.Paused ? sim.Elapsed <= 0f ? "开战" : "继续" : "暂停";
            fieldSpeed.Control.text = battle.SpeedMultiplier switch { <= .25f => "0.25×", <= .5f => "0.5×", <= 1f => "1×", _ => "2×" };
            fieldPause.State(primary: battle.Paused);
            bool auto = sim.PlayerAiAutoControl && !HasIndividualOrders(sim);
            fieldControl.Control.text = auto ? "统帅指挥" : "全军托管";
            fieldControl.Control.tooltip = auto ? "切换至手动指挥。" : "取消单队命令，交回统帅指挥。";
            fieldControl.State(auto);
            sim.Summary(out int a, out int b, out _, out _, out float moraleA, out float moraleB);
            string title = sim.Era == RtsBattleEra.Classic ? BattleArtAtlas.TheaterName(sim.Theater) : sim.EraDisplayLabel;
            string teams = $"{sim.AttackerRealm}（{EeUnitCatalog.EpochName(sim.AttackerEpoch)}） 对 {sim.DefenderRealm}（{EeUnitCatalog.EpochName(sim.DefenderEpoch)}）";
            if (battle.Encounter.Exercise is RtsFieldExercise drill)
            {
                title = "演武场 · " + TownCivilizationDemo.ExerciseName(drill);
                fieldExit.Control.text = "结束演练";
            }
            else fieldExit.Control.text = "返回大地图";
            string note = !live ? (sim.WinnerSide == 0 ? sim.AttackerRealm : sim.DefenderRealm) + " 取胜，战斗结束"
                : battle.Paused && sim.Elapsed <= 0 ? "部署中 · 点选部队查看编制，按「开战」开始交锋"
                : sim.LastTacticalEvent;
            ShowMatch(BattleArtAtlas.TheaterIcon(sim.Theater), title, teams, a, b, BattleArtAtlas.Standard(0), BattleArtAtlas.Standard(1),
                $"攻 · {a:N0} 人   士气 {moraleA:0}   {sim.AttackerRealm}", $"守 · {b:N0} 人   士气 {moraleB:0}   {sim.DefenderRealm}", sim.Elapsed, note);
            RefreshFacts(sim);
            UpdatePlanBar(battle);
            var unit = battle.SelectedUnitId >= 0 ? sim.FindUnit(battle.SelectedUnitId) : null;
            if (unit != null)
            {
                Visible(battleRosterBar.Root, false);
                ShowRegiment(unit, unit.IsGunpowderUnit ? unit.WeaponLabel() : FormationName(unit), null, dt);
            }
            else
            {
                Visible(rtsConsole.Root, false);
                if (sim.Era != RtsBattleEra.Classic) UpdateSpectatorRosterBar(battle);
                else Visible(battleRosterBar.Root, false);
            }
            PlaceBattleControls();
        }

        internal void UpdateSiegeBattleHud(TownDemoView detailView, float dt, Action onExit)
        {
            var sim = detailView?.SiegeSim;
            if (sim == null) { HideBattleHud(); return; }
            EnsureBattleHud();
            ClosePlans();
            CloseFacts();
            HideReport();
            Visible(battleRosterBar.Root, false);
            if (commandView != null) ForgetRoster();
            commandView = null;
            inspectedArmy = null;
            siegeView = detailView;
            exitBattle = onExit;
            fieldPause.Show(false);
            fieldSpeed.Show(false);
            fieldControl.Show(false);
            fieldMore.Show(false);
            fieldExit.Control.text = "返回大地图";
            int a = 0, b = 0;
            RtsUnit selectedUnit = null;
            var attacker = sim.AssaultUnit;
            var defender = sim.GarrisonWallUnit;
            foreach (var unit in sim.Units)
            {
                if (unit.Side == 0) a += unit.SoldiersAlive;
                else b += unit.SoldiersAlive;
                if (unit.UnitId == detailView.SelectedSiegeUnitId) selectedUnit = unit;
            }
            var battery = sim.SiegeBattery;
            string fire = battery?.Unit.IsAlive == true ? $"敌炮{RtsUnit.ActionLabel(battery.Unit.Action, battery.Unit.ReloadProgress)} · 已射 {battery.SalvosFired} 发" : "敌炮已摧毁";
            ShowMatch("tower", "攻城战 · " + detailView.Site.Name, "守军可下令突围或鸣金回城", a, b, attacker.TeamRgb, defender.TeamRgb,
                $"攻方  {a:N0} 人   {attacker.RealmName}", $"守方  {b:N0} 人   {defender.RealmName}", sim.SiegeElapsed,
                $"{sim.TacticalBanner} · 封城断道 · {fire} · 突围 {sim.SortiesLaunched} 次");
            if (selectedUnit != null) ShowRegiment(selectedUnit, FormationName(selectedUnit), null, dt);
            else Visible(rtsConsole.Root, false);
            PlaceBattleControls();
        }

        void LeaveFieldControls()
        {
            if (commandView != null) ForgetRoster();
            commandView = null;
            siegeView = null;
            inspectedArmy = null;
            exitBattle = null;
            ClosePlans();
            Visible(battleBanner.Root, false);
            Visible(battleFacts.Root, false);
            Visible(battleRosterBar.Root, false);
            bannerBounds = planBounds = commandBounds = default;
        }

        internal void UpdateMapArmyHud(TownArmyMapLayer armyMap, float dt)
        {
            if (!battleHudInitialized && (armyMap == null || armyMap.SelectedCorpsId < 0)) return;
            EnsureBattleHud();
            LeaveFieldControls();
            HideReport();
            if (armyMap == null || !armyMap.TryGetSelectedCorpsSnapshot(out var unit, out var formation, out var task))
            {
                Visible(rtsConsole.Root, false);
                return;
            }
            inspectedArmy = armyMap;
            ShowRegiment(unit, formation, task, dt);
            PlaceBattleControls();
        }

        internal void HideBattleHud()
        {
            if (!battleHudInitialized) return;
            LeaveFieldControls();
            Visible(rtsConsole.Root, false);
            HideReport();
            Visible(hoverTip.Root, false);
        }

        internal void DisposeBattleHud()
        {
            HideBattleHud();
            portraitStage?.Dispose();
            portraitStage = null;
        }
    }
}
