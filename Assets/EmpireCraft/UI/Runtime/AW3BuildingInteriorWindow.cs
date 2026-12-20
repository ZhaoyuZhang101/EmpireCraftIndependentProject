using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    /// <summary>
    /// 房屋内构：外框照外壳样式，当中是剖开的 3D 屋子。
    /// Shows inside any clicked house, residence, workshop, market, granary, watchtower, or hall —
    /// who is inside, their kinship/role/vitals, and what each 3D resident is actively doing right now!
    /// </summary>
    public sealed class AW3BuildingInteriorWindow : IHudWindow, IDisposable
    {
        static readonly Color32 BgDark = ShellColors.Cell, CardBg = ShellColors.Card, CardSelectedBg = ShellColors.CellOn, BorderMuted = ShellColors.CardRing, BorderGold = ShellColors.RingOn,
            TextIvory = ShellColors.Text, TextGold = ShellColors.Gold, TextMuted = ShellColors.Muted;

        public VisualElement Root => frame.Root;
        public bool CurrentIsLive => true;
        public HudFloatingPanel Floating => frame.Floating;
        public BuildingInteriorSnapshot Snapshot => snapshot;
        public BuildingInteriorStage Stage => stage;

        readonly ShellFrame frame;
        readonly VisualElement stageHost;
        readonly Image stageImage;
        readonly VisualElement bubbleBox;
        readonly Label bubbleHeader;
        readonly Label bubbleAct;
        readonly Label bubbleSpeech;
        readonly List<Label> miniPins = new List<Label>();
        readonly VisualElement controlsHost;
        readonly Label atmosphereLabel;
        readonly VisualElement rosterRow;
        readonly Action<int> onOpenPerson;
        readonly Action onClose;

        readonly BuildingInteriorStage stage;
        BuildingInteriorSnapshot snapshot;
        bool draggingOrbit;
        bool draggedMoved;
        Vector2 pointerDownPos;
        Vector2 lastPointer;
        bool disposed;

        public AW3BuildingInteriorWindow(Action onClose, Action<int> onOpenPerson = null)
        {
            this.onClose = onClose;
            this.onOpenPerson = onOpenPerson;
            stage = new BuildingInteriorStage(1024, 500);

            frame = new ShellFrame("aw3_building_interior", "房屋内构观察", "houses", () => { Dispose(); this.onClose?.Invoke(); }, null);
            var body = frame.Column();

            // 1. Live 3D Cutaway Room Stage
            stageHost = new VisualElement();
            stageHost.style.position = Position.Relative;
            stageHost.style.height = 434;
            stageHost.style.backgroundColor = (Color)BgDark;
            SetBorder(stageHost, 2, BorderMuted);
            stageHost.style.overflow = Overflow.Hidden;
            stageHost.style.marginBottom = 8;

            stageImage = new Image { image = stage.Texture, scaleMode = ScaleMode.ScaleAndCrop };
            stageImage.style.width = Length.Percent(100);
            stageImage.style.height = Length.Percent(100);
            stageHost.Add(stageImage);

            // Drag to orbit OR click a 3D resident directly inside the house!
            stageHost.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                draggingOrbit = true;
                draggedMoved = false;
                pointerDownPos = evt.position;
                lastPointer = evt.position;
                stageHost.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!draggingOrbit) return;
                Vector2 cur = evt.position;
                if (Vector2.Distance(cur, pointerDownPos) > 5f) draggedMoved = true;
                Vector2 delta = cur - lastPointer;
                lastPointer = cur;
                stage.Orbit(delta.x * 0.25f, -delta.y * 0.14f);
                evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!draggingOrbit) return;
                draggingOrbit = false;
                if (stageHost.HasPointerCapture(evt.pointerId))
                    stageHost.ReleasePointer(evt.pointerId);
                if (!draggedMoved)
                {
                    var local = stageHost.WorldToLocal(evt.position);
                    float w = Mathf.Max(1f, stageHost.resolvedStyle.width);
                    float h = Mathf.Max(1f, stageHost.resolvedStyle.height);
                    Vector2 uv = new Vector2(local.x / w, 1f - local.y / h);
                    int picked = stage.PickOccupantAtViewport(uv);
                    if (picked >= 0) SelectOccupant(picked, focusCam: false);
                }
                evt.StopPropagation();
            });

            // Floating Selected Occupant Activity Bubble (projected over 3D head!)
            bubbleBox = new VisualElement { pickingMode = PickingMode.Ignore };
            bubbleBox.style.position = Position.Absolute;
            bubbleBox.style.width = 440;
            bubbleBox.style.paddingLeft = 9;
            bubbleBox.style.paddingRight = 9;
            bubbleBox.style.paddingTop = 6;
            bubbleBox.style.paddingBottom = 7;
            bubbleBox.style.backgroundColor = (Color)ShellColors.Alpha(ShellColors.Slot, .95f);
            SetBorder(bubbleBox, 2, BorderGold);
            bubbleBox.style.borderLeftWidth = 4;

            var bHeadRow = new VisualElement();
            bHeadRow.style.flexDirection = FlexDirection.Row;
            bHeadRow.style.justifyContent = Justify.SpaceBetween;
            bHeadRow.style.marginBottom = 3;

            bubbleHeader = new Label("");
            bubbleHeader.style.fontSize = 15;
            bubbleHeader.style.color = (Color)TextGold;
            bubbleHeader.style.flexShrink = 1;
            bubbleHeader.style.overflow = Overflow.Hidden;
            bubbleHeader.style.textOverflow = TextOverflow.Ellipsis;
            bHeadRow.Add(bubbleHeader);

            bubbleAct = new Label("");
            bubbleAct.style.fontSize = 14;
            bubbleAct.style.color = (Color)TextIvory;
            bubbleAct.style.backgroundColor = (Color)ShellColors.CellOn;
            bubbleAct.style.paddingLeft = 5;
            bubbleAct.style.paddingRight = 5;
            bubbleAct.style.flexShrink = 0;
            bHeadRow.Add(bubbleAct);
            bubbleBox.Add(bHeadRow);

            bubbleSpeech = new Label("");
            bubbleSpeech.style.fontSize = 15;
            bubbleSpeech.style.color = (Color)TextIvory;
            bubbleSpeech.style.whiteSpace = WhiteSpace.Normal;
            bubbleBox.Add(bubbleSpeech);
            stageHost.Add(bubbleBox);

            // Mini floating pins for other residents inside the room
            for (int i = 0; i < 6; i++)
            {
                int slot = i;
                var pin = new Label("");
                pin.style.position = Position.Absolute;
                pin.style.fontSize = 14;
                pin.style.color = (Color)TextIvory;
                pin.style.backgroundColor = (Color)ShellColors.Alpha(ShellColors.Slot, .85f);
                SetBorder(pin, 1, BorderMuted);
                pin.style.paddingLeft = 5;
                pin.style.paddingRight = 5;
                pin.style.paddingTop = 2;
                pin.style.paddingBottom = 2;
                pin.style.display = DisplayStyle.None;
                pin.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); SelectOccupant(slot, false); });
                stageHost.Add(pin);
                miniPins.Add(pin);
            }

            var hint = new Label("点击室内人物查看动态 · 拖拽可旋转内构视角");
            hint.pickingMode = PickingMode.Ignore;
            hint.style.position = Position.Absolute;
            hint.style.right = 8;
            hint.style.top = 6;
            hint.style.fontSize = 14;
            hint.style.color = (Color)ShellColors.Muted;
            hint.style.backgroundColor = (Color)ShellColors.Alpha(ShellColors.Slot, .8f);
            hint.style.paddingLeft = 6;
            hint.style.paddingRight = 6;
            hint.style.paddingTop = 2;
            hint.style.paddingBottom = 2;
            stageHost.Add(hint);

            body.Add(stageHost);

            // 2. Controls & Atmosphere Bar
            controlsHost = new VisualElement();
            controlsHost.style.flexDirection = FlexDirection.Row;
            controlsHost.style.justifyContent = Justify.SpaceBetween;
            controlsHost.style.alignItems = Align.Center;
            controlsHost.style.marginBottom = 7;

            atmosphereLabel = new Label("");
            atmosphereLabel.style.fontSize = 14;
            atmosphereLabel.style.color = (Color)TextMuted;
            atmosphereLabel.style.flexShrink = 1;
            body.Add(controlsHost);

            // 3. Clickable Indoor Residents Cards Row (谁在里面、身份亲属与当前在干嘛)
            var rosterHeader = new Label("室内人物一览（点击切换聚焦）");
            rosterHeader.style.fontSize = 14;
            rosterHeader.style.color = (Color)TextGold;
            rosterHeader.style.marginBottom = 4;
            body.Add(rosterHeader);

            var scroll = new ScrollView(ScrollViewMode.Horizontal);
            scroll.style.flexGrow = 1;
            scroll.style.minHeight = 162;
            scroll.style.backgroundColor = (Color)BgDark;
            SetBorder(scroll, 1, BorderMuted);
            scroll.style.paddingLeft = 6;
            scroll.style.paddingRight = 6;
            scroll.style.paddingTop = 6;
            scroll.style.paddingBottom = 6;

            rosterRow = new VisualElement();
            rosterRow.style.flexDirection = FlexDirection.Row;
            rosterRow.style.alignItems = Align.Stretch;
            scroll.Add(rosterRow);
            body.Add(scroll);

        }

        public bool IsCollapsed => frame.IsCollapsed;

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null) => frame.AttachFloating(container, onCollapsedChanged);

        public void SetCollapsed(bool collapsed) => frame.SetCollapsed(collapsed);

        public void LoadSnapshot(BuildingInteriorSnapshot snap)
        {
            snapshot = snap;
            if (snap == null) return;
            stage.Load(snap);
            frame.SetTitle(string.IsNullOrEmpty(snap.Subtitle) ? snap.BuildingName : snap.BuildingName + " · " + snap.Subtitle);
            atmosphereLabel.text = snap.AtmosphereNote;
            RebuildControls();
            RebuildRoster();
            UpdateOverlayPositions();
        }

        public void SelectOccupant(int index, bool focusCam)
        {
            if (snapshot == null || snapshot.Occupants.Count == 0) return;
            stage.SelectOccupant(index, focusCam);
            RebuildControls();
            RebuildRoster();
            UpdateOverlayPositions();
        }

        public void Tick(float dt)
        {
            if (disposed || snapshot == null) return;
            int revision=stage.RosterRevision;
            stage.Tick(dt);
            if(revision!=stage.RosterRevision)
            {
                frame.SetTitle(snapshot.BuildingName+" · "+snapshot.Subtitle);
                atmosphereLabel.text=snapshot.AtmosphereNote;
                RebuildControls();
                RebuildRoster();
            }
            UpdateOverlayPositions();
        }

        void RebuildControls()
        {
            controlsHost.Clear();
            controlsHost.Add(atmosphereLabel);

            var btns = new VisualElement();
            btns.style.flexDirection = FlexDirection.Row;
            btns.style.flexShrink = 0;

            btns.Add(Arc.Chip("全景内构", stage.CameraMode == 0, () => { stage.SetCameraMode(0); RebuildControls(); }));
            btns.Add(Arc.Chip("聚焦人物", stage.CameraMode == 1, () => { stage.SetCameraMode(1); RebuildControls(); }));

            var sel = SelectedOccupant();
            if (sel != null && sel.RecordedPersonId >= 0 && onOpenPerson != null)
            {
                int pid = sel.RecordedPersonId;
                btns.Add(Arc.Chip("查看宗族族谱", false, () => onOpenPerson.Invoke(pid)));
            }
            ShellSkin.Apply(btns);
            controlsHost.Add(btns);
        }

        void RebuildRoster()
        {
            rosterRow.Clear();
            if (snapshot == null) return;
            for (int i = 0; i < snapshot.Occupants.Count; i++)
            {
                int idx = i;
                var occ = snapshot.Occupants[i];
                bool isSel = i == stage.SelectedIndex;

                var card = new VisualElement();
                card.style.width = 270;
                card.style.marginRight = 8;
                card.style.paddingLeft = 9;
                card.style.paddingRight = 9;
                card.style.paddingTop = 7;
                card.style.paddingBottom = 7;
                card.style.backgroundColor = (Color)(isSel ? CardSelectedBg : CardBg);
                SetBorder(card, 2, isSel ? BorderGold : BorderMuted);
                card.style.borderLeftWidth = 4;
                card.style.borderLeftColor = Hud.Rgb(occ.RobeRgb);

                var topRow = new VisualElement();
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.justifyContent = Justify.SpaceBetween;
                topRow.style.marginBottom = 3;

                var nameLbl = new Label(occ.Soldier.HasValue ? occ.Name : $"{occ.Name}（{(occ.Female ? "女" : "男")} · {occ.Age}岁）");
                nameLbl.style.fontSize = 15;
                nameLbl.style.color = (Color)(isSel ? TextGold : TextIvory);
                topRow.Add(nameLbl);
                card.Add(topRow);

                var roleLbl = new Label($"{occ.RoleTitle} · {occ.KinshipNote}");
                roleLbl.style.fontSize = 14;
                roleLbl.style.color = (Color)TextMuted;
                roleLbl.style.marginBottom = 4;
                roleLbl.style.whiteSpace = WhiteSpace.Normal;
                card.Add(roleLbl);

                var actBadge = new Label($"正在：{occ.ActivityTitle}");
                actBadge.style.fontSize = 14;
                actBadge.style.color = (Color)ShellColors.Cream;
                actBadge.style.backgroundColor = (Color)ShellColors.Cell;
                actBadge.style.paddingLeft = 5;
                actBadge.style.paddingRight = 5;
                actBadge.style.paddingTop = 2;
                actBadge.style.paddingBottom = 2;
                actBadge.style.marginBottom = 4;
                card.Add(actBadge);

                var detailLbl = new Label(occ.ActivityDetail);
                detailLbl.style.fontSize = 14;
                detailLbl.style.color = (Color)TextIvory;
                detailLbl.style.whiteSpace = WhiteSpace.Normal;
                detailLbl.style.flexGrow = 1;
                card.Add(detailLbl);

                var vitalsLbl = new Label(occ.Soldier is TownSoldier soldier ? $"所属部队实兵 {soldier.Present} 人" :
                    $"健康 {occ.Health}  ·  饱食 {occ.Satiety}");
                vitalsLbl.style.fontSize = 13;
                vitalsLbl.style.color = (Color)TextMuted;
                vitalsLbl.style.marginTop = 4;
                card.Add(vitalsLbl);

                card.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); SelectOccupant(idx, focusCam: false); });
                rosterRow.Add(card);
            }
        }

        void UpdateOverlayPositions()
        {
            if (snapshot == null) return;
            float w = stageHost.resolvedStyle.width;
            float h = stageHost.resolvedStyle.height;
            if (float.IsNaN(w) || w < 100f) w = 1156f;
            if (float.IsNaN(h) || h < 100f) h = 434f;

            var sel = SelectedOccupant();
            if (sel != null)
            {
                bubbleBox.style.display = DisplayStyle.Flex;
                bubbleHeader.text = $"{sel.Name}（{sel.RoleTitle}）";
                bubbleAct.text = sel.ActivityTitle;
                bubbleSpeech.text = $"“{sel.SpeechLine}”";
                bubbleBox.style.borderLeftColor = Hud.Rgb(sel.RobeRgb);

                Vector2 vp = stage.ViewportPosOfOccupantHead(stage.SelectedIndex);
                float sx = vp.x * w;
                float sy = (1f - vp.y) * h;
                float bw = 440f;
                float bh = 78f;
                float left = Mathf.Clamp(sx - bw * 0.5f, 10f, w - bw - 10f);
                float top = Mathf.Clamp(sy - bh - 12f, 28f, h - bh - 10f);
                bubbleBox.style.left = left;
                bubbleBox.style.top = top;
            }
            else
            {
                bubbleBox.style.display = DisplayStyle.None;
            }

            for (int i = 0; i < miniPins.Count; i++)
            {
                if (i >= snapshot.Occupants.Count || i == stage.SelectedIndex)
                {
                    miniPins[i].style.display = DisplayStyle.None;
                    continue;
                }
                var occ = snapshot.Occupants[i];
                Vector2 vp = stage.ViewportPosOfOccupantHead(i);
                float sx = vp.x * w;
                float sy = (1f - vp.y) * h;
                miniPins[i].text = $"{occ.Name} · {occ.ActivityTitle}";
                miniPins[i].style.left = Mathf.Clamp(sx - 68f, 8f, w - 150f);
                miniPins[i].style.top = Mathf.Clamp(sy - 24f, 28f, h - 28f);
                miniPins[i].style.display = DisplayStyle.Flex;
            }
        }

        InteriorOccupant SelectedOccupant()
        {
            if (snapshot == null || stage.SelectedIndex < 0 || stage.SelectedIndex >= snapshot.Occupants.Count) return null;
            return snapshot.Occupants[stage.SelectedIndex];
        }

        static void SetBorder(VisualElement el, float width, Color32 color)
        {
            el.style.borderTopWidth = width;
            el.style.borderBottomWidth = width;
            el.style.borderLeftWidth = width;
            el.style.borderRightWidth = width;
            el.style.borderTopColor = (Color)color;
            el.style.borderBottomColor = (Color)color;
            el.style.borderLeftColor = (Color)color;
            el.style.borderRightColor = (Color)color;
        }

        public void Show(int page) { }
        public void Refresh() { RebuildControls(); RebuildRoster(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stage?.Dispose();
        }
    }
}
