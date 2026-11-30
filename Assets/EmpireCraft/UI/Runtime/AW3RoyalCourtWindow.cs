using System;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    /// <summary>
    /// Interactive CK3-Style 3D Royal Court Window ("御前朝会 / 领主宫廷"):
    ///   - Live 3D Throne Room with the Monarch/Lord on the elevated dais, Royal Family beside him,
    ///     Imperial Guards, Civil/Military Courtiers, and Petitioners walking up the red carpet!
    ///   - Real world-state-driven multi-choice court events that directly mutate EmpireWorld ledgers & stockpiles!
    ///   - Supports BOTH direct player decisions AND "观看领主自裁（自动观朝）" Watch Mode where the Lord
    ///     autonomously deliberates, proclaims decrees aloud, and summons consecutive petitioners!
    /// </summary>
    public sealed class AW3RoyalCourtWindow : IHudWindow, IDisposable
    {
        static readonly Color32 BgDark = new Color32(20, 15, 13, 255);
        static readonly Color32 CardBg = new Color32(32, 23, 20, 255);
        static readonly Color32 ChoiceBg = new Color32(42, 30, 24, 255);
        static readonly Color32 ChoiceHoverBg = new Color32(66, 46, 32, 255);
        static readonly Color32 BorderMuted = new Color32(98, 76, 60, 255);
        static readonly Color32 BorderGold = new Color32(232, 186, 86, 255);
        static readonly Color32 BorderCrimson = new Color32(198, 72, 58, 255);
        static readonly Color32 TextIvory = new Color32(248, 239, 220, 255);
        static readonly Color32 TextGold = new Color32(240, 200, 106, 255);
        static readonly Color32 TextMuted = new Color32(178, 160, 142, 255);
        static readonly Color32 TextGreen = new Color32(138, 208, 146, 255);

        public VisualElement Root { get; }
        public bool CurrentIsLive => true;
        public HudFloatingPanel Floating => floating;
        public CK3CourtSession Session => session;
        public RoyalCourtStage Stage => stage;
        public bool AutoWatchEnabled => autoWatchMode;

        HudFloatingPanel floating;
        readonly VisualElement titleBar;
        readonly Label titleLabel;
        readonly VisualElement metricsStrip;
        readonly VisualElement stageHost;
        readonly Image stageImage;
        readonly VisualElement bubbleBox;
        readonly Label bubbleHeader;
        readonly Label bubbleTag;
        readonly Label bubbleText;
        readonly Label lordBadge;
        readonly Label petitionerBadge;
        readonly VisualElement toolbarHost;
        readonly VisualElement eventCardHost;
        readonly ScrollView chronicleScroll;

        readonly Func<EmpireWorld> worldGetter;
        readonly Action<int> onOpenPerson;
        readonly Action onClose;

        readonly RoyalCourtStage stage;
        CK3CourtSession session;
        RoyalCourtPhase phase = RoyalCourtPhase.PetitionerSpeaking;
        float phaseTimer;
        bool autoWatchMode = true;
        bool lastDecreeHarsh;
        string activeLordDecreeSpeech = "";
        bool draggingOrbit;
        Vector2 lastPointer;
        bool disposed;

        const float EnteringSeconds = 1.6f;
        const float SpeakingSeconds = 4.6f;
        const float DeliberatingSeconds = 1.8f;
        const float ProclaimingSeconds = 3.8f;

        public AW3RoyalCourtWindow(Func<EmpireWorld> worldGetter, Action onClose, Action<int> onOpenPerson = null)
        {
            this.worldGetter = worldGetter;
            this.onClose = onClose;
            this.onOpenPerson = onOpenPerson;
            stage = new RoyalCourtStage(1024, 500);

            Root = new VisualElement();
            Root.AddToClassList("ec-frame");
            Root.AddToClassList("ec-win");
            Root.AddToClassList("ec-arc");
            Root.style.width = 1080;
            Root.style.height = 736;

            titleBar = new VisualElement { tooltip = "按住标题栏可拖动窗口" };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon("TabCrown"));
            titleLabel = Hud.Text("御前朝会 · 宫廷议政", "ec-win-title");
            titleBar.Add(titleLabel);
            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", () => { Dispose(); this.onClose?.Invoke(); }));
            Root.Add(titleBar);

            var body = new VisualElement();
            body.style.flexGrow = 1;
            body.style.flexDirection = FlexDirection.Column;
            body.style.paddingLeft = 10;
            body.style.paddingRight = 10;
            body.style.paddingTop = 7;
            body.style.paddingBottom = 8;

            // 1. CK3 Court Grandeur & Live Realm Metrics Strip
            metricsStrip = new VisualElement();
            metricsStrip.style.flexDirection = FlexDirection.Row;
            metricsStrip.style.justifyContent = Justify.SpaceBetween;
            metricsStrip.style.alignItems = Align.Center;
            metricsStrip.style.paddingLeft = 10;
            metricsStrip.style.paddingRight = 10;
            metricsStrip.style.paddingTop = 5;
            metricsStrip.style.paddingBottom = 5;
            metricsStrip.style.marginBottom = 6;
            metricsStrip.style.backgroundColor = (Color)CardBg;
            SetBorder(metricsStrip, 1, BorderMuted);
            body.Add(metricsStrip);

            // 2. Live 3D CK3 Throne Room Stage
            stageHost = new VisualElement();
            stageHost.style.position = Position.Relative;
            stageHost.style.height = 350;
            stageHost.style.backgroundColor = (Color)BgDark;
            SetBorder(stageHost, 2, BorderGold);
            stageHost.style.overflow = Overflow.Hidden;
            stageHost.style.marginBottom = 7;

            stageImage = new Image { image = stage.Texture, scaleMode = ScaleMode.ScaleAndCrop };
            stageImage.style.width = Length.Percent(100);
            stageImage.style.height = Length.Percent(100);
            stageHost.Add(stageImage);

            // Mouse-drag orbit
            stageHost.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                draggingOrbit = true;
                lastPointer = evt.position;
                stageHost.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!draggingOrbit) return;
                Vector2 delta = (Vector2)evt.position - lastPointer;
                lastPointer = evt.position;
                stage.Orbit(delta.x * 0.25f, -delta.y * 0.14f);
                evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!draggingOrbit) return;
                draggingOrbit = false;
                if (stageHost.HasPointerCapture(evt.pointerId))
                    stageHost.ReleasePointer(evt.pointerId);
                evt.StopPropagation();
            });

            // Floating 3D Speech Bubble (anchors over Petitioner or Enthroned Lord!)
            bubbleBox = new VisualElement { pickingMode = PickingMode.Ignore };
            bubbleBox.style.position = Position.Absolute;
            bubbleBox.style.width = 430;
            bubbleBox.style.paddingLeft = 10;
            bubbleBox.style.paddingRight = 10;
            bubbleBox.style.paddingTop = 7;
            bubbleBox.style.paddingBottom = 8;
            bubbleBox.style.backgroundColor = (Color)new Color32(26, 19, 16, 242);
            SetBorder(bubbleBox, 2, BorderGold);
            bubbleBox.style.borderLeftWidth = 4;

            var bTop = new VisualElement();
            bTop.style.flexDirection = FlexDirection.Row;
            bTop.style.justifyContent = Justify.SpaceBetween;
            bTop.style.marginBottom = 3;

            bubbleHeader = new Label("");
            bubbleHeader.style.fontSize = 12;
            bubbleHeader.style.color = (Color)TextGold;
            bTop.Add(bubbleHeader);

            bubbleTag = new Label("");
            bubbleTag.style.fontSize = 10;
            bubbleTag.style.color = (Color)TextIvory;
            bubbleTag.style.backgroundColor = (Color)new Color32(84, 44, 34, 255);
            bubbleTag.style.paddingLeft = 5;
            bubbleTag.style.paddingRight = 5;
            bTop.Add(bubbleTag);
            bubbleBox.Add(bTop);

            bubbleText = new Label("");
            bubbleText.style.fontSize = 12;
            bubbleText.style.color = (Color)TextIvory;
            bubbleText.style.whiteSpace = WhiteSpace.Normal;
            bubbleBox.Add(bubbleText);
            stageHost.Add(bubbleBox);

            // Corner Nameplates inside 3D Throne Room
            lordBadge = MakeCornerBadge(leftSide: true);
            petitionerBadge = MakeCornerBadge(leftSide: false);
            stageHost.Add(lordBadge);
            stageHost.Add(petitionerBadge);

            var orbitHint = new Label("拖拽朝堂旋转视角 · 点击下方御前裁断或开启自动观朝");
            orbitHint.pickingMode = PickingMode.Ignore;
            orbitHint.style.position = Position.Absolute;
            orbitHint.style.right = 8;
            orbitHint.style.top = 6;
            orbitHint.style.fontSize = 11;
            orbitHint.style.color = (Color)new Color32(224, 206, 172, 215);
            orbitHint.style.backgroundColor = (Color)new Color32(22, 16, 14, 185);
            orbitHint.style.paddingLeft = 6;
            orbitHint.style.paddingRight = 6;
            orbitHint.style.paddingTop = 2;
            orbitHint.style.paddingBottom = 2;
            stageHost.Add(orbitHint);

            body.Add(stageHost);

            // 3. Toolbar (Watch Mode toggle, Instant Lord Auto-Rule, Next Event, 3 Camera Presets)
            toolbarHost = new VisualElement();
            toolbarHost.style.flexDirection = FlexDirection.Row;
            toolbarHost.style.justifyContent = Justify.SpaceBetween;
            toolbarHost.style.alignItems = Align.Center;
            toolbarHost.style.marginBottom = 6;
            body.Add(toolbarHost);

            // 4. Bottom Split Deck: Left = Active CK3 Petition & 3 Choices, Right = Royal Decree Chronicle
            var deck = new VisualElement();
            deck.style.flexDirection = FlexDirection.Row;
            deck.style.flexGrow = 1;
            deck.style.minHeight = 236;

            eventCardHost = new VisualElement();
            eventCardHost.style.flexGrow = 1;
            eventCardHost.style.flexBasis = Length.Percent(62);
            eventCardHost.style.marginRight = 8;
            eventCardHost.style.paddingLeft = 10;
            eventCardHost.style.paddingRight = 10;
            eventCardHost.style.paddingTop = 8;
            eventCardHost.style.paddingBottom = 8;
            eventCardHost.style.backgroundColor = (Color)CardBg;
            SetBorder(eventCardHost, 1, BorderMuted);
            deck.Add(eventCardHost);

            var rightCol = new VisualElement();
            rightCol.style.flexBasis = Length.Percent(38);
            rightCol.style.flexDirection = FlexDirection.Column;
            rightCol.style.backgroundColor = (Color)BgDark;
            SetBorder(rightCol, 1, BorderMuted);
            rightCol.style.paddingLeft = 8;
            rightCol.style.paddingRight = 8;
            rightCol.style.paddingTop = 6;
            rightCol.style.paddingBottom = 6;

            var logHeader = new Label("御前裁断纪要 & 在殿臣僚");
            logHeader.style.fontSize = 11;
            logHeader.style.color = (Color)TextGold;
            logHeader.style.marginBottom = 4;
            rightCol.Add(logHeader);

            chronicleScroll = new ScrollView(ScrollViewMode.Vertical);
            chronicleScroll.style.flexGrow = 1;
            rightCol.Add(chronicleScroll);
            deck.Add(rightCol);

            body.Add(deck);
            Root.Add(body);
        }

        public bool IsCollapsed => floating != null && floating.IsCollapsed;

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            floating = new HudFloatingPanel(
                "aw3_royal_court",
                Root, container, titleBar,
                "TabCrown",
                session != null ? $"{session.RealmName}宫廷" : "宫廷朝会",
                rightAligned: false, bottomAligned: false,
                dragOnPanelSurface: false, persist: false,
                onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed) => floating?.SetCollapsed(collapsed, save: false);

        public void LoadSession(CK3CourtSession courtSession)
        {
            session = courtSession;
            if (session == null) return;
            titleLabel.text = $"{session.RealmName}御前朝会 · {session.CapitalName}王宫";
            phase = RoyalCourtPhase.PetitionerSpeaking;
            phaseTimer = 0f;
            activeLordDecreeSpeech = "";
            lastDecreeHarsh = false;
            stage.LoadSession(session);
            RebuildAllUi();
        }

        public void SetAutoWatch(bool enabled)
        {
            autoWatchMode = enabled;
            RebuildToolbar();
        }

        public void TriggerLordDecision(int choiceIndex, bool byAutoLord)
        {
            var world = worldGetter?.Invoke();
            if (world == null || session?.ActiveEvent == null) return;
            if (phase == RoyalCourtPhase.LordProclaiming) return;

            if (choiceIndex < 0 || choiceIndex >= session.ActiveEvent.Choices.Count)
                choiceIndex = CK3CourtEventEngine.PickLordAutoChoice(world, session);

            var chosen = session.ActiveEvent.Choices[choiceIndex];
            var rec = CK3CourtEventEngine.ResolveChoice(world, session, choiceIndex, byAutoLord);
            if (rec == null) return;

            activeLordDecreeSpeech = chosen.DecreeSpeech;
            lastDecreeHarsh = chosen.HarshTone;
            phase = RoyalCourtPhase.LordProclaiming;
            phaseTimer = 0f;
            if (stage.CameraPreset != 0) stage.SetCameraPreset(1);
            RebuildAllUi();
        }

        public void SummonNextPetition()
        {
            var world = worldGetter?.Invoke();
            if (world == null || session == null) return;
            var next = CK3CourtEventEngine.AdvanceToNextEvent(world, session);
            if (next == null) return;
            activeLordDecreeSpeech = "";
            lastDecreeHarsh = false;
            phase = RoyalCourtPhase.PetitionerEntering;
            phaseTimer = 0f;
            stage.LoadEventPetitioners(next, instantArrive: false);
            stage.SetCameraPreset(0);
            RebuildAllUi();
        }

        public void Tick(float dt)
        {
            if (disposed || session == null) return;
            float clamped = Mathf.Min(0.08f, Mathf.Max(0f, dt));
            phaseTimer += clamped;

            if (phase == RoyalCourtPhase.PetitionerEntering && phaseTimer >= EnteringSeconds)
            {
                phase = RoyalCourtPhase.PetitionerSpeaking;
                phaseTimer = 0f;
                RebuildAllUi();
            }
            else if (phase == RoyalCourtPhase.PetitionerSpeaking && autoWatchMode && phaseTimer >= SpeakingSeconds)
            {
                phase = RoyalCourtPhase.LordDeliberating;
                phaseTimer = 0f;
                RebuildAllUi();
            }
            else if (phase == RoyalCourtPhase.LordDeliberating && phaseTimer >= DeliberatingSeconds)
            {
                var world = worldGetter?.Invoke();
                int autoIdx = CK3CourtEventEngine.PickLordAutoChoice(world, session);
                TriggerLordDecision(autoIdx, byAutoLord: true);
            }
            else if (phase == RoyalCourtPhase.LordProclaiming && phaseTimer >= ProclaimingSeconds)
            {
                SummonNextPetition();
            }

            stage.Tick(clamped, phase, lastDecreeHarsh);
            UpdateBubbleAndBadges();
        }

        void RebuildAllUi()
        {
            RebuildMetrics();
            RebuildToolbar();
            RebuildEventCard();
            RebuildChronicle();
            UpdateBubbleAndBadges();
        }

        void RebuildMetrics()
        {
            metricsStrip.Clear();
            if (session == null) return;

            var left = new VisualElement();
            left.style.flexDirection = FlexDirection.Row;
            left.style.alignItems = Align.Center;

            var grandLbl = new Label($"宫廷恢宏度 {session.Grandeur}/100");
            grandLbl.style.fontSize = 12;
            grandLbl.style.color = (Color)TextGold;
            grandLbl.style.marginRight = 8;
            left.Add(grandLbl);

            var barBg = new VisualElement();
            barBg.style.width = 112;
            barBg.style.height = 8;
            barBg.style.backgroundColor = (Color)new Color32(46, 36, 30, 255);
            SetBorder(barBg, 1, BorderMuted);
            var barFill = new VisualElement();
            barFill.style.width = Length.Percent(session.Grandeur);
            barFill.style.height = Length.Percent(100);
            barFill.style.backgroundColor = (Color)BorderGold;
            barBg.Add(barFill);
            left.Add(barBg);
            metricsStrip.Add(left);

            var right = new Label(
                $"在位：{session.RulerTitle} {session.RulerName}   ·   国库 {session.Treasury}   ·   正统 {session.Legitimacy}   ·   " +
                $"都城稳定 {session.CapitalStability:0}%   ·   仓粮 {session.CapitalGrain}   ·   木材 {session.CapitalWood}   ·   已裁 {session.EventsResolved} 案");
            right.style.fontSize = 11;
            right.style.color = (Color)TextIvory;
            metricsStrip.Add(right);
        }

        void RebuildToolbar()
        {
            toolbarHost.Clear();

            var left = new VisualElement();
            left.style.flexDirection = FlexDirection.Row;
            left.Add(Arc.Chip(autoWatchMode ? "自动观朝：开（领主自主裁断）" : "自动观朝：关（玩家亲自拍板）",
                autoWatchMode, () => SetAutoWatch(!autoWatchMode)));
            left.Add(Arc.Chip("由领主当庭裁断", false, () => TriggerLordDecision(-1, byAutoLord: true)));
            left.Add(Arc.Chip("传召下一位奏事者", false, SummonNextPetition));
            toolbarHost.Add(left);

            var cams = new VisualElement();
            cams.style.flexDirection = FlexDirection.Row;
            cams.Add(Arc.Chip("全景朝堂", stage.CameraPreset == 0, () => { stage.SetCameraPreset(0); RebuildToolbar(); }));
            cams.Add(Arc.Chip("宝座君主", stage.CameraPreset == 1, () => { stage.SetCameraPreset(1); RebuildToolbar(); }));
            cams.Add(Arc.Chip("奏事视角", stage.CameraPreset == 2, () => { stage.SetCameraPreset(2); RebuildToolbar(); }));
            toolbarHost.Add(cams);
        }

        void RebuildEventCard()
        {
            eventCardHost.Clear();
            var ev = session?.ActiveEvent;
            if (ev == null) return;

            var top = new VisualElement();
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.Center;
            top.style.marginBottom = 4;

            var cat = new Label($"[{ev.CategoryBadge}]");
            cat.style.fontSize = 11;
            cat.style.color = (Color)TextGold;
            cat.style.backgroundColor = (Color)new Color32(78, 42, 30, 255);
            cat.style.paddingLeft = 5;
            cat.style.paddingRight = 5;
            cat.style.marginRight = 7;
            top.Add(cat);

            var title = new Label($"第 {ev.SequenceId} 案 · {ev.Title}");
            title.style.fontSize = 13;
            title.style.color = (Color)TextIvory;
            top.Add(title);
            eventCardHost.Add(top);

            var narr = new Label(ev.Narrative);
            narr.style.fontSize = 11;
            narr.style.color = (Color)TextMuted;
            narr.style.whiteSpace = WhiteSpace.Normal;
            narr.style.marginBottom = 7;
            eventCardHost.Add(narr);

            bool rulingLocked = phase == RoyalCourtPhase.LordProclaiming;
            for (int i = 0; i < ev.Choices.Count; i++)
            {
                int idx = i;
                var ch = ev.Choices[i];
                var btn = new VisualElement();
                btn.style.flexDirection = FlexDirection.Column;
                btn.style.paddingLeft = 9;
                btn.style.paddingRight = 9;
                btn.style.paddingTop = 5;
                btn.style.paddingBottom = 5;
                btn.style.marginBottom = 5;
                btn.style.backgroundColor = (Color)ChoiceBg;
                SetBorder(btn, 1, ch.HarshTone ? BorderCrimson : BorderMuted);
                btn.style.borderLeftWidth = 4;
                btn.style.borderLeftColor = (Color)(ch.HarshTone ? BorderCrimson : BorderGold);
                btn.style.opacity = rulingLocked ? 0.58f : 1f;

                var lbl = new Label($"{i + 1}. {ch.Label}");
                lbl.style.fontSize = 12;
                lbl.style.color = (Color)TextIvory;
                btn.Add(lbl);

                var eff = new Label(ch.EffectSummary);
                eff.style.fontSize = 10;
                eff.style.color = (Color)TextGreen;
                btn.Add(eff);

                if (!rulingLocked)
                {
                    btn.RegisterCallback<PointerEnterEvent>(_ => btn.style.backgroundColor = (Color)ChoiceHoverBg);
                    btn.RegisterCallback<PointerLeaveEvent>(_ => btn.style.backgroundColor = (Color)ChoiceBg);
                    btn.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); TriggerLordDecision(idx, byAutoLord: false); });
                }
                eventCardHost.Add(btn);
            }
        }

        void RebuildChronicle()
        {
            chronicleScroll.Clear();
            if (session == null) return;

            // Show Royal Family & Attending Ministers Roster at top of right column
            var rosterTitle = new Label($"在殿王室（{session.RoyalAttendants.Count}）与臣僚（{session.Courtiers.Count}）");
            rosterTitle.style.fontSize = 10;
            rosterTitle.style.color = (Color)TextMuted;
            rosterTitle.style.marginBottom = 3;
            chronicleScroll.Add(rosterTitle);

            var chips = new VisualElement();
            chips.style.flexDirection = FlexDirection.Row;
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.marginBottom = 6;
            foreach (var r in session.RoyalAttendants)
            {
                int pid = r.PersonId;
                var c = new Label($"{r.Title} {r.Name}");
                c.style.fontSize = 10;
                c.style.color = (Color)TextGold;
                c.style.backgroundColor = (Color)new Color32(66, 30, 26, 255);
                c.style.paddingLeft = 5; c.style.paddingRight = 5; c.style.paddingTop = 1; c.style.paddingBottom = 1;
                c.style.marginRight = 4; c.style.marginBottom = 3;
                if (pid >= 0 && onOpenPerson != null) c.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); onOpenPerson(pid); });
                chips.Add(c);
            }
            foreach (var m in session.Courtiers)
            {
                int pid = m.PersonId;
                var c = new Label($"{m.Title} {m.Name}");
                c.style.fontSize = 10;
                c.style.color = (Color)TextIvory;
                c.style.backgroundColor = (Color)new Color32(36, 32, 30, 255);
                c.style.paddingLeft = 5; c.style.paddingRight = 5; c.style.paddingTop = 1; c.style.paddingBottom = 1;
                c.style.marginRight = 4; c.style.marginBottom = 3;
                if (pid >= 0 && onOpenPerson != null) c.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); onOpenPerson(pid); });
                chips.Add(c);
            }
            chronicleScroll.Add(chips);

            if (session.DecreeLog.Count == 0)
            {
                var empty = new Label("朝会刚启，正听取首桩奏事……");
                empty.style.fontSize = 11;
                empty.style.color = (Color)TextMuted;
                chronicleScroll.Add(empty);
                return;
            }

            foreach (var rec in session.DecreeLog)
            {
                var row = new VisualElement();
                row.style.paddingLeft = 6;
                row.style.paddingRight = 6;
                row.style.paddingTop = 4;
                row.style.paddingBottom = 4;
                row.style.marginBottom = 4;
                row.style.backgroundColor = (Color)CardBg;
                row.style.borderLeftWidth = 3;
                row.style.borderLeftColor = (Color)(rec.AutoRuledByLord ? BorderGold : TextGreen);

                var head = new Label($"[{(rec.AutoRuledByLord ? "领主自裁" : "御笔亲裁")}] {rec.EventTitle}");
                head.style.fontSize = 11;
                head.style.color = (Color)TextGold;
                row.Add(head);

                var body = new Label($"裁定：{rec.ChosenLabel}（{rec.EffectSummary}）");
                body.style.fontSize = 10;
                body.style.color = (Color)TextIvory;
                body.style.whiteSpace = WhiteSpace.Normal;
                row.Add(body);

                chronicleScroll.Add(row);
            }
        }

        void UpdateBubbleAndBadges()
        {
            if (session?.ActiveEvent == null) return;
            var ev = session.ActiveEvent;
            float w = stageHost.resolvedStyle.width;
            float h = stageHost.resolvedStyle.height;
            if (float.IsNaN(w) || w < 100f) w = 1056f;
            if (float.IsNaN(h) || h < 100f) h = 350f;

            lordBadge.text = $"御座 · {session.RulerTitle} {session.RulerName}";
            petitionerBadge.text = ev.HasCounterPetitioner
                ? $"奏事 · {ev.PetitionerTitle} {ev.PetitionerName} 对簿 {ev.CounterName}"
                : $"奏事 · {ev.PetitionerTitle} {ev.PetitionerName}";

            bool isLordSpeaking = phase == RoyalCourtPhase.LordProclaiming || phase == RoyalCourtPhase.LordDeliberating;
            bubbleBox.style.borderLeftColor = (Color)(isLordSpeaking ? BorderGold : Hud.Rgb(ev.PetitionerRobeRgb));

            if (phase == RoyalCourtPhase.LordProclaiming)
            {
                bubbleHeader.text = $"{session.RulerTitle} {session.RulerName}";
                bubbleTag.text = "御前宣旨";
                bubbleText.text = $"“{activeLordDecreeSpeech}”";
            }
            else if (phase == RoyalCourtPhase.LordDeliberating)
            {
                bubbleHeader.text = $"{session.RulerTitle} {session.RulerName}";
                bubbleTag.text = "沉思权衡";
                bubbleText.text = $"“此事关乎{session.RealmName}国库与民心，且容朕权衡利弊……”";
            }
            else
            {
                bubbleHeader.text = $"{ev.PetitionerTitle} · {ev.PetitionerName}";
                bubbleTag.text = phase == RoyalCourtPhase.PetitionerEntering ? "上殿奏事" : "跪呈陈情";
                bubbleText.text = $"“{ev.PetitionerSpeech}”";
            }

            // Keep the center Throne, Enthroned Monarch & Royal Family 100% unobstructed by anchoring the
            // floating dialogue bubble cleanly in upper-left (Petitioner) or upper-right (Lord proclaiming)!
            float bw = 380f;
            bubbleBox.style.width = bw;
            bubbleBox.style.left = isLordSpeaking ? Mathf.Max(14f, w - bw - 14f) : 14f;
            bubbleBox.style.top = 34f;
        }

        static Label MakeCornerBadge(bool leftSide)
        {
            var lbl = new Label("");
            lbl.pickingMode = PickingMode.Ignore;
            lbl.style.position = Position.Absolute;
            lbl.style.bottom = 8;
            if (leftSide) lbl.style.left = 10; else lbl.style.right = 10;
            lbl.style.fontSize = 11;
            lbl.style.color = (Color)TextGold;
            lbl.style.backgroundColor = (Color)new Color32(22, 16, 14, 224);
            SetBorder(lbl, 1, BorderMuted);
            lbl.style.paddingLeft = 7;
            lbl.style.paddingRight = 7;
            lbl.style.paddingTop = 3;
            lbl.style.paddingBottom = 3;
            return lbl;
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
        public void Refresh() { RebuildAllUi(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stage?.Dispose();
        }
    }
}
