using System;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        Pane rtsConsole, orderStrip;
        RtsUnitPortraitStage portraitStage;
        Image portraitImage;
        BattleKey portraitView;
        enum Framing { Unset, Classic, Helmet, Kit, Vehicle }
        Framing framing;
        VisualElement armMark, regimentFlag;
        Label armTag, rtsName, rtsFormation, rtsNumbers, rtsState, rtsTask, rtsDetail, orderNote, readOnlySummary;
        RegimentGauge health, morale, readiness;
        enum Orders { Unset, None, Regiment, Garrison }
        Orders shownOrders;
        BattleKey hold, charge, withdraw, rejoin, sortie, recall;

        internal bool IsBottomRtsConsoleVisible => Showing(rtsConsole);
        internal string BottomRtsConsoleName => rtsName?.text ?? "";

        sealed class RegimentGauge
        {
            readonly Label label, number;
            readonly VisualElement fill;
            public RegimentGauge(Pane parent, float y)
            {
                label = parent.Text("", 0f, y, 40f, 24f, ShellColors.Muted, 14f);
                fill = Gauge(parent, 44f, y + 8f, parent.W - 184f, 8f);
                number = parent.Text("", parent.W - 136f, y, 136f, 24f, ShellColors.Text, 14f, TextAnchor.MiddleRight);
            }

            public void Set(string tag, float ratio, Color32 colour, string value)
            {
                label.text = tag;
                Level(fill, ratio, colour);
                number.text = value;
                number.style.color = (Color)(ratio <= .28f && colour.Equals(ShellColors.Red) ? ShellColors.Red : ShellColors.Text);
            }
        }

        void BuildRegimentDesk()
        {
            rtsConsole = BattlePane("rtsBottomCenterConsole", 824f, 168f, ShellStyle.Window);
            var portrait = rtsConsole.Sub(12f, 12f, 144f, 144f).Style(ShellStyle.Slot);
            portrait.Root.name = "rtsUnitPortraitFrame";
            portraitImage = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            portrait.Put(portraitImage, 2f, 2f, 140f, 140f);
            var tag = portrait.Sub(2f, 118f, 140f, 24f).Style(ShellStyle.Chip);
            armTag = tag.Text("", 4f, 0f, 132f, 24f, ShellColors.Gold, 13f, TextAnchor.MiddleCenter);
            // The mounted crest sweeps left. Keep the taller badge opposite it.
            armMark = portrait.Sub(108f, 4f, 32f, 32f).Style(ShellStyle.Cell).Picture(null, 2f, 2f, 28f, 28f);
            portraitView = new BattleKey(portrait, 4f, 4f, 40f, 24f, "field-portrait-view", "全身", () =>
            {
                if (portraitStage?.CanInspectUniform == true) portraitStage.CloseUp = !portraitStage.CloseUp;
            });
            portraitView.Show(false);

            var unit = rtsConsole.Sub(168f, 12f, 324f, 144f);
            regimentFlag = Swatch(unit, 0f, 8f, 14f, 10f, ShellColors.Neutral);
            regimentFlag.name = "field-unit-flag";
            rtsName = unit.Text("", 22f, 0f, 302f, 24f, ShellColors.Gold, 17f);
            rtsName.pickingMode = PickingMode.Position;
            ShellTip.Attach(rtsName, () => (rtsName.text, armTag.text + " · " + rtsFormation.text));
            rtsFormation = unit.Text("", 0f, 24f, unit.W, 20f, ShellColors.Cyan, 14f);
            unit.Fill(0f, 46f, unit.W, 2f, ShellColors.Rule);
            health = new RegimentGauge(unit, 50f);
            morale = new RegimentGauge(unit, 74f);
            readiness = new RegimentGauge(unit, 98f);
            rtsNumbers = unit.Text("", 0f, 122f, unit.W, 22f, ShellColors.Text, 13f);
            rtsNumbers.pickingMode = PickingMode.Position;
            ShellTip.Attach(rtsNumbers, () => ("兵种属性", rtsNumbers.text));

            rtsConsole.Fill(504f, 12f, 2f, 144f, ShellColors.Rule);
            var desk = rtsConsole.Sub(518f, 12f, 294f, 144f);
            rtsState = desk.Text("", 0f, 0f, 236f, 28f, ShellColors.Cyan, 16f);
            new BattleKey(desk, 266f, 0f, 28f, 28f, "field-deselect", "×", DeselectUnit, "取消选中。");
            rtsTask = desk.Text("", 0f, 28f, desk.W, 26f, ShellColors.Text, 14f);
            rtsTask.pickingMode = PickingMode.Position;
            ShellTip.Attach(rtsTask, () => (rtsState.text, rtsTask.text));
            rtsDetail = desk.Text("", 0f, 54f, desk.W, 24f, ShellColors.Muted, 14f);
            rtsDetail.pickingMode = PickingMode.Position;
            ShellTip.Attach(rtsDetail, () => (rtsTask.text, rtsDetail.text));
            orderNote = desk.Text("", 0f, 80f, desk.W, 26f, ShellColors.Orange, 14f);
            orderNote.name = "field-order-note";
            orderStrip = desk.Sub(0f, 112f, desk.W, 32f);
            BuildRoster();
        }

        void DeselectUnit()
        {
            if (commandView != null) commandView.SelectedUnitId = -1;
            else if (siegeView != null) siegeView.SelectedSiegeUnitId = -1;
            else if (inspectedArmy != null) inspectedArmy.SelectedCorpsId = -1;
        }

        static string FormationName(RtsUnit u) => RtsFormationSpec.ForRegiment(u.SoldiersAlive, u.Arm).DisplayName;

        void FramePortrait(bool epoch)
        {
            var next = !epoch ? Framing.Classic : !portraitStage.CanInspectUniform ? Framing.Vehicle
                : portraitStage.CloseUp ? Framing.Helmet : Framing.Kit;
            if (framing == next) return;
            framing = next;
            bool full = next is Framing.Kit or Framing.Vehicle;
            // A full figure or hull needs the space above the caption to itself.
            portraitImage.style.height = full ? 116f : 140f;
            portraitImage.scaleMode = full ? ScaleMode.ScaleToFit : ScaleMode.ScaleAndCrop;
            portraitView.Show(portraitStage.CanInspectUniform);
            portraitView.Control.text = full ? "近看" : "全身";
            portraitView.Control.tooltip = full ? "近看头盔与肩甲，收起手持武器。" : "查看全身、武器与坐骑。";
        }

        void ShowRegiment(RtsUnit u, string formation, string status, float dt)
        {
            // A passing token should never allocate a render target or create a camera.
            if (portraitStage == null)
            {
                portraitStage = new RtsUnitPortraitStage(256) { CloseUp = true };
                framing = Framing.Unset;
                portraitImage.image = portraitStage.Texture;
            }
            bool combat = u.Action is RtsUnitAction.Melee or RtsUnitAction.Charging or RtsUnitAction.BayonetAssault
                or RtsUnitAction.Flanking or RtsUnitAction.Pursuing or RtsUnitAction.Firing or RtsUnitAction.VolleyFire
                or RtsUnitAction.CaracoleAdvance or RtsUnitAction.Disrupted or RtsUnitAction.Bracing
                or RtsUnitAction.SortieEngage or RtsUnitAction.SortieCharge;
            uint banner = commandView != null ? BattleArtAtlas.Standard(u.Side) : u.TeamRgb;
            var model = u.EeSpec ?? (u.IsFirearmInfantry || u.IsFirearmCavalry ? BattleArtAtlas.FirearmUniform(u) : null);
            portraitStage.Livery = commandView != null ? BattleArtAtlas.RegimentalColour(u) : Color.clear;
            portraitStage.SyncAndRender(u.Arm, banner, combat, dt, u.CultureFamily, model);
            FramePortrait(model != null);
            armMark.style.backgroundImage = new StyleBackground(BattleArtAtlas.ArmIcon(u.Arm, u.Domain));
            regimentFlag.style.backgroundColor = (Color)Team(banner);
            string domain = u.Domain == EeDomain.Sea ? "海军" : u.Domain == EeDomain.Air ? "空军" : "陆军";
            armTag.text = u.EeSpec != null ? $"{EeUnitCatalog.EpochName(u.EpochTier)} · {domain}"
                : u.IsGunpowderUnit ? u.WeaponShortTag() : RtsUnit.ArmLabel(u.Arm);
            rtsName.text = u.Name;
            bool map = inspectedArmy != null;
            bool routing = u.Action == RtsUnitAction.Routing;
            string disorder = routing ? " · 溃退" : u.IsDisrupted ? " · 阵乱" : "";
            string drill = u.IsGunpowderUnit ? u.DrillOrAmmoTag() : RtsUnit.FormationLabel(u.Formation);
            rtsFormation.text = map ? u.RealmName + " · " + formation : $"{drill} · 齐整 {u.CohesionRatio * 100:0}%{disorder}";
            rtsFormation.style.color = (Color)(routing || u.IsDisrupted ? ShellColors.Red : ShellColors.Cyan);
            health.Set("生命", u.HpRatio, ReadinessInk(u.HpRatio), $"{(int)u.Hp:N0}/{(int)u.MaxHp:N0}");
            morale.Set("士气", u.MoraleRatio, routing || u.IsWavering ? ShellColors.Red : ShellColors.Cyan,
                $"{(int)u.Morale}/{(int)u.MaxMorale}");
            if (u.Arm is RtsArmType.Archer or RtsArmType.Artillery || u.HasFirearms)
            {
                bool empty = u.MaxAmmo > 0 && u.Ammo <= 0;
                readiness.Set("装填", empty ? 0f : u.ReloadProgress, empty ? ShellColors.Red : ShellColors.Gold,
                    empty ? "弹药耗尽" : u.ReloadProgress >= 1f ? "就绪" : $"{u.ReloadProgress * 100:0}%");
            }
            else readiness.Set("体力", u.Endurance, ReadinessInk(u.Endurance), $"{u.Stamina:0}/{u.MaxStamina:0}");
            rtsNumbers.text = $"攻 {u.Attack:0}   防 {u.Defense:0}   甲 {u.Armor:0}   射程 {u.Range:0.#}   击退 {u.Kills}";

            string side = map || commandView != null ? "" : u.Side == 0 ? "攻方 · " : "守方 · ";
            rtsState.text = side + (string.IsNullOrEmpty(status) ? RtsUnit.ActionLabel(u.Action, u.ReloadProgress) : status);
            rtsState.style.color = (Color)(!u.IsCombatCapable || u.IsDisrupted ? ShellColors.Red : combat ? ShellColors.Gold : ShellColors.Cyan);
            string task = commandView != null ? u.DutyLabel : map ? RtsUnit.ArmLabel(u.Arm) : u.RealmName;
            string stores = u.MaxAmmo > 0 ? $"   弹药 {u.Ammo}/{u.MaxAmmo}" : "";
            rtsTask.text = $"{u.SoldiersAlive:N0} 人   {task}{stores}";
            string discipline = u.DesertersLost > 0 ? $"逃兵 {u.DesertersLost} 人" : u.IsDisrupted ? "阵脚动摇" : "军纪严整";
            rtsDetail.text = u.EeSpec?.CounterSummary ?? (map ? discipline : formation + " · " + discipline);
            SetOrders(u);
            Visible(rtsConsole.Root, true);
        }

        // Remove unavailable controls from the picking tree, including when
        // switching directly from a player formation to an opposing formation.
        void SetOrders(RtsUnit unit)
        {
            bool ended = commandView?.Sim.WinnerSide >= 0;
            bool canDirect = commandView != null && unit.Side == 0 && unit.IsCombatCapable && !ended;
            var mode = siegeView != null ? Orders.Garrison : canDirect ? Orders.Regiment : Orders.None;
            if (shownOrders != mode)
            {
                orderStrip.Root.Clear();
                shownOrders = mode;
                BattleKey Order(int i, string title, string tip, RtsTacticalOrder? order) =>
                    new BattleKey(orderStrip, 74f * i, 0f, 70f, 32f, "field-order-" + title, title,
                        () => commandView?.Sim.IssueRegimentOrder(commandView.SelectedUnitId, order), tip);
                if (mode == Orders.Regiment)
                {
                    hold = Order(0, "坚守", "守在当前位置，保持阵线。", RtsTacticalOrder.Hold);
                    charge = Order(1, "出击", "该队主动出击，其他部队照旧行动。", RtsTacticalOrder.Charge);
                    withdraw = Order(2, "回撤", "退回该队的初始阵地。", RtsTacticalOrder.Recall);
                    rejoin = Order(3, "归队", "取消该队独立命令，恢复全军指挥。", null);
                }
                else if (mode == Orders.Garrison)
                {
                    sortie = new BattleKey(orderStrip, 0f, 0f, 144f, 32f, "field-order-主动突围", "主动突围",
                        () => siegeView?.TriggerManualSortie(), "命令守军出城反击。");
                    recall = new BattleKey(orderStrip, 150f, 0f, 144f, 32f, "field-order-鸣金回城", "鸣金回城",
                        () => siegeView?.TriggerManualRecall(), "召回出城的守军，停止主动突围。");
                }
                else
                {
                    var band = orderStrip.Sub(0f, 0f, orderStrip.W, orderStrip.H);
                    band.Fill(0f, 0f, band.W, band.H, ShellColors.Cell);
                    readOnlySummary = band.Text("", 8f, 0f, band.W - 16f, band.H, ShellColors.Text, 14f, TextAnchor.MiddleCenter);
                }
            }
            if (mode == Orders.Regiment)
            {
                hold.State(unit.OrderOverride == RtsTacticalOrder.Hold);
                charge.State(unit.OrderOverride == RtsTacticalOrder.Charge);
                withdraw.State(unit.OrderOverride == RtsTacticalOrder.Recall);
                rejoin.State(!unit.OrderOverride.HasValue && !unit.HasManualMoveOrder && unit.ManualTargetUnitId < 0);
                orderNote.text = "右键地面机动，右键敌军集火";
            }
            else if (mode == Orders.Garrison)
            {
                var sim = siegeView.SiegeSim;
                bool ready = sim.SortieCavalry.IsCombatCapable || sim.SortieInfantry.IsCombatCapable;
                sortie.State(sim.SortieActive, ready);
                recall.State(sim.ManualRecallForced);
                orderNote.text = ready ? "城防指令作用于守军突围部队" : "没有可出城的守军";
            }
            else
            {
                orderNote.text = inspectedArmy != null ? "军团编制" : ended ? "战斗已结束"
                    : unit.Side != 0 ? "仅可查看对方部队" : RoutingReason(unit);
                readOnlySummary.text = $"满编 {unit.SoldiersMax:N0} 人    移速 {unit.Speed:0.#}    逃兵 {unit.DesertersLost:N0} 人";
            }

            static string RoutingReason(RtsUnit u) => u.IsAlive ? "该队正在溃退，无法受令" : "该队已无可战之兵";
        }

        // A fixed number of reusable slots avoids shrinking two armies down to
        // illegible text or allocating a new callback for every unit every frame.
        const int RosterSize = 12;
        sealed class RosterSlot
        {
            public RtsUnit Unit;
            public Pane Box;
            public VisualElement Flag, Health, Morale;
            public Label Tag, Count;
        }
        readonly RosterSlot[] regimentSlots = new RosterSlot[RosterSize];
        Pane battleRosterBar;
        BattleKey regimentPrev, regimentNext;
        int regimentPage;

        void BuildRoster()
        {
            var strip = battleRosterBar = BattlePane("battleSpectatorRosterBar", CommandWidth, 80f);
            regimentPrev = new BattleKey(strip, 12f, 24f, 28f, 32f, "field-roster-prev", "‹", () => regimentPage--, "上一组部队");
            regimentNext = new BattleKey(strip, strip.W - 40f, 24f, 28f, 32f, "field-roster-next", "›", () => regimentPage++, "下一组部队");
            for (int i = 0; i < RosterSize; i++)
            {
                var slot = regimentSlots[i] = new RosterSlot();
                var cell = slot.Box = strip.Cell(44f + 54f * i, 8f, 50f, 64f);
                slot.Flag = Swatch(cell, 6f, 8f, 8f, 8f, ShellColors.Neutral);
                slot.Tag = cell.Text("", 14f, 2f, 36f, 20f, ShellColors.Gold, 12f, TextAnchor.MiddleCenter);
                slot.Count = cell.Text("", 2f, 20f, 46f, 20f, ShellColors.Text, 14f, TextAnchor.MiddleCenter);
                slot.Health = Gauge(cell, 6f, 42f, 38f, 5f);
                slot.Morale = Gauge(cell, 6f, 50f, 38f, 5f);
                var hit = cell.Hit(0f, 0f, cell.W, cell.H, () =>
                {
                    if (commandView != null && slot.Unit != null) commandView.SelectedUnitId = slot.Unit.UnitId;
                });
                hit.name = "field-roster-slot-" + i;
                ShellTip.Attach(hit, () => (slot.Unit?.Name, slot.Unit?.RealmName + " · " + slot.Unit?.WeaponLabel()));
            }
        }

        void ForgetRoster()
        {
            foreach (var slot in regimentSlots) slot.Unit = null;
        }

        void UpdateSpectatorRosterBar(TownBattlefieldView battle)
        {
            var units = battle.Sim.Units;
            int lastPage = Mathf.Max(0, (units.Count - 1) / RosterSize);
            regimentPage = Mathf.Clamp(regimentPage, 0, lastPage);
            regimentPrev.Show(lastPage > 0);
            regimentNext.Show(lastPage > 0);
            regimentPrev.State(enabled: regimentPage > 0);
            regimentNext.State(enabled: regimentPage < lastPage);
            int first = regimentPage * RosterSize;
            int shown = Math.Min(units.Count - first, RosterSize);
            for (int i = 0; i < RosterSize; i++)
            {
                var slot = regimentSlots[i];
                Visible(slot.Box.Root, i < shown);
                if (i >= shown) { slot.Unit = null; continue; }
                var u = slot.Unit = units[first + i];
                slot.Box.Root.style.left = 46f + (RosterSize - shown) * 27f + i * 54f;
                slot.Flag.style.backgroundColor = (Color)BattleArtAtlas.StandardInk(u.Side);
                slot.Tag.text = u.WeaponShortTag();
                slot.Count.text = u.IsAlive ? u.SoldiersAlive.ToString() : "溃灭";
                Level(slot.Health, u.HpRatio, ReadinessInk(u.HpRatio));
                Level(slot.Morale, u.MoraleRatio, u.Action == RtsUnitAction.Routing || u.IsWavering ? ShellColors.Red : ShellColors.Cyan);
                slot.Box.Root.style.opacity = !u.IsAlive ? .5f : u.Action == RtsUnitAction.Routing ? .75f : 1f;
            }
            Visible(battleRosterBar.Root, true);
        }
    }
}
