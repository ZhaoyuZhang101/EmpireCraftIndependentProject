using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    /// <summary>
    /// Interactive Lacquer & Gold 3D Cutaway Building Interior window:
    /// Shows inside any clicked house, residence, workshop, market, granary, watchtower, or hall —
    /// who is inside, their kinship/role/vitals, and what each 3D resident is actively doing right now!
    /// </summary>
    public sealed class AW3BuildingInteriorWindow : IHudWindow, IDisposable
    {
        static readonly Color32 BgDark = new Color32(22, 17, 15, 255);
        static readonly Color32 CardBg = new Color32(32, 25, 21, 255);
        static readonly Color32 CardSelectedBg = new Color32(54, 41, 30, 255);
        static readonly Color32 BorderMuted = new Color32(94, 76, 62, 255);
        static readonly Color32 BorderGold = new Color32(226, 184, 88, 255);
        static readonly Color32 TextIvory = new Color32(246, 237, 218, 255);
        static readonly Color32 TextGold = new Color32(238, 198, 108, 255);
        static readonly Color32 TextMuted = new Color32(176, 160, 142, 255);

        public VisualElement Root { get; }
        public bool CurrentIsLive => true;
        public HudFloatingPanel Floating => floating;
        public BuildingInteriorSnapshot Snapshot => snapshot;
        public BuildingInteriorStage Stage => stage;

        HudFloatingPanel floating;
        readonly VisualElement titleBar;
        readonly Label titleLabel;
        readonly Label subtitleLabel;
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

            Root = new VisualElement();
            Root.AddToClassList("ec-frame");
            Root.AddToClassList("ec-win");
            Root.AddToClassList("ec-arc");
            Root.style.width = 1040;
            Root.style.height = 694;

            titleBar = new VisualElement { tooltip = "按住标题栏可拖动窗口" };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon("TabPopulation"));
            titleLabel = Hud.Text("房屋内构观察", "ec-win-title");
            titleBar.Add(titleLabel);

            subtitleLabel = new Label("");
            subtitleLabel.style.fontSize = 11;
            subtitleLabel.style.color = (Color)TextMuted;
            subtitleLabel.style.marginLeft = 8;
            subtitleLabel.style.flexGrow = 1;
            titleBar.Add(subtitleLabel);

            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", () => { Dispose(); this.onClose?.Invoke(); }));
            Root.Add(titleBar);

            var body = new VisualElement();
            body.style.flexGrow = 1;
            body.style.flexDirection = FlexDirection.Column;
            body.style.paddingLeft = 10;
            body.style.paddingRight = 10;
            body.style.paddingTop = 8;
            body.style.paddingBottom = 8;

            // 1. Live 3D Cutaway Room Stage
            stageHost = new VisualElement();
            stageHost.style.position = Position.Relative;
            stageHost.style.height = 382;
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
            bubbleBox.style.width = 330;
            bubbleBox.style.paddingLeft = 9;
            bubbleBox.style.paddingRight = 9;
            bubbleBox.style.paddingTop = 6;
            bubbleBox.style.paddingBottom = 7;
            bubbleBox.style.backgroundColor = (Color)new Color32(26, 20, 16, 240);
            SetBorder(bubbleBox, 2, BorderGold);
            bubbleBox.style.borderLeftWidth = 4;

            var bHeadRow = new VisualElement();
            bHeadRow.style.flexDirection = FlexDirection.Row;
            bHeadRow.style.justifyContent = Justify.SpaceBetween;
            bHeadRow.style.marginBottom = 3;

            bubbleHeader = new Label("");
            bubbleHeader.style.fontSize = 12;
            bubbleHeader.style.color = (Color)TextGold;
            bHeadRow.Add(bubbleHeader);

            bubbleAct = new Label("");
            bubbleAct.style.fontSize = 11;
            bubbleAct.style.color = (Color)TextIvory;
            bubbleAct.style.backgroundColor = (Color)new Color32(72, 52, 34, 255);
            bubbleAct.style.paddingLeft = 5;
            bubbleAct.style.paddingRight = 5;
            bHeadRow.Add(bubbleAct);
            bubbleBox.Add(bHeadRow);

            bubbleSpeech = new Label("");
            bubbleSpeech.style.fontSize = 12;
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
                pin.style.fontSize = 11;
                pin.style.color = (Color)TextIvory;
                pin.style.backgroundColor = (Color)new Color32(24, 19, 16, 218);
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
            hint.style.fontSize = 11;
            hint.style.color = (Color)new Color32(215, 198, 168, 210);
            hint.style.backgroundColor = (Color)new Color32(20, 16, 14, 180);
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
            atmosphereLabel.style.fontSize = 11;
            atmosphereLabel.style.color = (Color)TextMuted;
            atmosphereLabel.style.flexShrink = 1;
            body.Add(controlsHost);

            // 3. Clickable Indoor Residents Cards Row (谁在里面、身份亲属与当前在干嘛)
            var rosterHeader = new Label("室内人物一览（点击切换聚焦）");
            rosterHeader.style.fontSize = 11;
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

            Root.Add(body);
        }

        public bool IsCollapsed => floating != null && floating.IsCollapsed;

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            floating = new HudFloatingPanel(
                "aw3_building_interior",
                Root, container, titleBar,
                "TabPopulation",
                snapshot != null ? snapshot.BuildingName : "房屋内构",
                rightAligned: false, bottomAligned: false,
                dragOnPanelSurface: false, persist: false,
                onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed) => floating?.SetCollapsed(collapsed, save: false);

        public void LoadSnapshot(BuildingInteriorSnapshot snap)
        {
            snapshot = snap;
            if (snap == null) return;
            titleLabel.text = snap.BuildingName;
            subtitleLabel.text = snap.Subtitle;
            atmosphereLabel.text = snap.AtmosphereNote;
            stage.Load(snap);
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
            stage.Tick(dt);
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
                card.style.width = 234;
                card.style.marginRight = 8;
                card.style.paddingLeft = 9;
                card.style.paddingRight = 9;
                card.style.paddingTop = 7;
                card.style.paddingBottom = 7;
                card.style.backgroundColor = (Color)(isSel ? CardSelectedBg : CardBg);
                SetBorder(card, 1, isSel ? BorderGold : BorderMuted);
                card.style.borderLeftWidth = 4;
                card.style.borderLeftColor = Hud.Rgb(occ.RobeRgb);

                var topRow = new VisualElement();
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.justifyContent = Justify.SpaceBetween;
                topRow.style.marginBottom = 3;

                var nameLbl = new Label($"{occ.Name}（{(occ.Female ? "女" : "男")} · {occ.Age}岁）");
                nameLbl.style.fontSize = 12;
                nameLbl.style.color = (Color)(isSel ? TextGold : TextIvory);
                topRow.Add(nameLbl);
                card.Add(topRow);

                var roleLbl = new Label($"{occ.RoleTitle} · {occ.KinshipNote}");
                roleLbl.style.fontSize = 11;
                roleLbl.style.color = (Color)TextMuted;
                roleLbl.style.marginBottom = 4;
                card.Add(roleLbl);

                var actBadge = new Label($"正在：{occ.ActivityTitle}");
                actBadge.style.fontSize = 11;
                actBadge.style.color = (Color)new Color32(242, 224, 174, 255);
                actBadge.style.backgroundColor = (Color)new Color32(58, 44, 30, 255);
                actBadge.style.paddingLeft = 5;
                actBadge.style.paddingRight = 5;
                actBadge.style.paddingTop = 2;
                actBadge.style.paddingBottom = 2;
                actBadge.style.marginBottom = 4;
                card.Add(actBadge);

                var detailLbl = new Label(occ.ActivityDetail);
                detailLbl.style.fontSize = 11;
                detailLbl.style.color = (Color)TextIvory;
                detailLbl.style.whiteSpace = WhiteSpace.Normal;
                detailLbl.style.flexGrow = 1;
                card.Add(detailLbl);

                var vitalsLbl = new Label($"健康 {occ.Health}  ·  饱食 {occ.Satiety}");
                vitalsLbl.style.fontSize = 10;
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
            if (float.IsNaN(w) || w < 100f) w = 1016f;
            if (float.IsNaN(h) || h < 100f) h = 382f;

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
                float bw = 330f;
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
