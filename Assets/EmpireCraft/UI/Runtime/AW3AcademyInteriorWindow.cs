using System;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    /// <summary>
    /// Interactive Lacquer ("漆器朱") 3D Academy Interior Theater window:
    ///   - Renders the live 3D civilization-styled Academy Hall & animated speakers via AcademyInteriorStage
    ///   - Projects live floating speech bubbles directly over whichever 3D scholar is speaking
    ///   - Provides round-by-round dialogue playback (auto-play, pause, next/prev, replay, camera orbit & presets)
    ///   - Updates live momentum Tug-of-War bar & scrollable hall transcript
    /// </summary>
    public sealed class AW3AcademyInteriorWindow : IHudWindow, IDisposable
    {
        static readonly Color32 BubbleBg = new Color32(28, 22, 18, 242);
        static readonly Color32 BubbleBorderGold = new Color32(224, 180, 82, 255);
        static readonly Color32 BubbleBorderGreen = new Color32(106, 178, 126, 255);
        static readonly Color32 BubbleBorderRed = new Color32(204, 88, 72, 255);
        static readonly Color32 TextIvory = new Color32(246, 237, 218, 255);
        static readonly Color32 TextMuted = new Color32(174, 158, 142, 255);
        static readonly Color32 TextGold = new Color32(236, 198, 108, 255);
        static readonly Color32 StageFrameBg = new Color32(18, 14, 12, 255);
        static readonly Color32 StageFrameBorder = new Color32(94, 76, 62, 255);

        public VisualElement Root { get; }
        public bool CurrentIsLive => true;
        public HudFloatingPanel Floating => floating;
        HudFloatingPanel floating;
        readonly VisualElement titleBar;
        readonly Label titleLabel;
        readonly VisualElement tradBtn;
        readonly VisualElement stageHost;
        readonly Image stageImage;
        readonly VisualElement bubbleBox;
        readonly VisualElement bubbleTail;
        readonly Label bubbleHeader;
        readonly Label bubblePhase;
        readonly Label bubbleText;
        readonly VisualElement nameplateLeft;
        readonly VisualElement nameplateRight;
        readonly VisualElement tugHost;
        readonly VisualElement controlsHost;
        readonly ScrollView transcriptScroll;
        readonly Action<int> onOpenPerson;
        readonly Action onClose;

        readonly AcademyInteriorStage stage;
        AW3DebateScript script;
        int currentLineIndex;
        float lineElapsed;
        bool revealInstant;
        bool autoPlay = true;
        bool traditional;
        bool draggingOrbit;
        Vector2 lastPointer;
        bool disposed;

        const float SecondsPerLine = 4.2f;
        const float TypewriterCharsPerSec = 42f;

        public AW3DebateScript Script => script;
        public int CurrentLineIndex => currentLineIndex;
        public bool IsTraditional => traditional;
        public AcademyInteriorStage Stage => stage;

        public AW3AcademyInteriorWindow(Action onClose, Action<int> onOpenPerson = null)
        {
            this.onClose = onClose;
            this.onOpenPerson = onOpenPerson;
            stage = new AcademyInteriorStage(1024, 520);

            Root = new VisualElement();
            Root.AddToClassList("ec-frame");
            Root.AddToClassList("ec-win");
            Root.AddToClassList("ec-arc");
            Root.style.width = 1020;
            Root.style.height = 708;

            // Header bar (Lacquer Crimson + Gold matching AW3SchoolsWindow)
            titleBar = new VisualElement { tooltip = T("按住标题栏可拖动窗口") };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon("TabInstitutions"));
            titleLabel = Hud.Text("学院讲堂观辩", "ec-win-title");
            titleBar.Add(titleLabel);

            tradBtn = Hud.Button("ec-win-script", null, "简体", () => SetTraditional(!traditional));
            tradBtn.tooltip = "切换简体中文 / 繁體中文";
            titleBar.Add(tradBtn);
            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", () => { Dispose(); this.onClose?.Invoke(); }));
            Root.Add(titleBar);

            // Body column (Live 3D Stage + Momentum Bar & Controls + Scrollable Transcript)
            var body = new VisualElement();
            body.style.flexGrow = 1;
            body.style.flexDirection = FlexDirection.Column;
            body.style.paddingLeft = 10;
            body.style.paddingRight = 10;
            body.style.paddingTop = 8;
            body.style.paddingBottom = 8;

            // 1. Live 3D Interior Stage Viewport + Floating 3D-Projected Speech Bubble Overlay
            stageHost = new VisualElement();
            stageHost.style.position = Position.Relative;
            stageHost.style.height = 388;
            stageHost.style.backgroundColor = (Color)StageFrameBg;
            stageHost.style.borderTopWidth = 2;
            stageHost.style.borderBottomWidth = 2;
            stageHost.style.borderLeftWidth = 2;
            stageHost.style.borderRightWidth = 2;
            stageHost.style.borderTopColor = (Color)StageFrameBorder;
            stageHost.style.borderBottomColor = (Color)StageFrameBorder;
            stageHost.style.borderLeftColor = (Color)StageFrameBorder;
            stageHost.style.borderRightColor = (Color)StageFrameBorder;
            stageHost.style.overflow = Overflow.Hidden;
            stageHost.style.marginBottom = 8;

            stageImage = new Image { image = stage.Texture, scaleMode = ScaleMode.ScaleAndCrop };
            stageImage.style.width = Length.Percent(100);
            stageImage.style.height = Length.Percent(100);
            stageHost.Add(stageImage);

            // Mouse-drag horizontal/vertical orbit on the live 3D hall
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

            // Floating Speech Bubble Overlay (projected right over the speaking 3D scholar's head!)
            bubbleBox = new VisualElement { pickingMode = PickingMode.Ignore };
            bubbleBox.style.position = Position.Absolute;
            bubbleBox.style.width = 418;
            bubbleBox.style.paddingLeft = 10;
            bubbleBox.style.paddingRight = 10;
            bubbleBox.style.paddingTop = 7;
            bubbleBox.style.paddingBottom = 8;
            bubbleBox.style.backgroundColor = (Color)BubbleBg;
            bubbleBox.style.borderTopWidth = 2;
            bubbleBox.style.borderBottomWidth = 2;
            bubbleBox.style.borderRightWidth = 2;
            bubbleBox.style.borderLeftWidth = 4;
            bubbleBox.style.borderTopColor = (Color)BubbleBorderGold;
            bubbleBox.style.borderBottomColor = (Color)BubbleBorderGold;
            bubbleBox.style.borderRightColor = (Color)BubbleBorderGold;
            bubbleBox.style.borderLeftColor = (Color)BubbleBorderGold;

            var bTop = new VisualElement();
            bTop.style.flexDirection = FlexDirection.Row;
            bTop.style.justifyContent = Justify.SpaceBetween;
            bTop.style.alignItems = Align.Center;
            bTop.style.marginBottom = 4;

            bubbleHeader = new Label("");
            bubbleHeader.style.fontSize = 12;
            bubbleHeader.style.color = (Color)TextGold;
            bubbleHeader.style.whiteSpace = WhiteSpace.NoWrap;
            bTop.Add(bubbleHeader);

            bubblePhase = new Label("");
            bubblePhase.style.fontSize = 11;
            bubblePhase.style.color = (Color)TextIvory;
            bubblePhase.style.backgroundColor = (Color)new Color32(72, 52, 34, 255);
            bubblePhase.style.paddingLeft = 5;
            bubblePhase.style.paddingRight = 5;
            bubblePhase.style.paddingTop = 1;
            bubblePhase.style.paddingBottom = 1;
            bTop.Add(bubblePhase);
            bubbleBox.Add(bTop);

            bubbleText = new Label("");
            bubbleText.style.fontSize = 13;
            bubbleText.style.color = (Color)TextIvory;
            bubbleText.style.whiteSpace = WhiteSpace.Normal;
            bubbleBox.Add(bubbleText);

            bubbleTail = new VisualElement { pickingMode = PickingMode.Ignore };
            bubbleTail.style.position = Position.Absolute;
            bubbleTail.style.width = 10;
            bubbleTail.style.height = 10;
            bubbleTail.style.bottom = -6;
            bubbleTail.style.backgroundColor = (Color)BubbleBorderGold;
            bubbleBox.style.overflow = Overflow.Visible;
            bubbleBox.Add(bubbleTail);

            stageHost.Add(bubbleBox);

            // Corner Nameplates for Left & Right Speakers + Orbit Hint
            nameplateLeft = MakeNameplate(leftSide: true);
            nameplateRight = MakeNameplate(leftSide: false);
            stageHost.Add(nameplateLeft);
            stageHost.Add(nameplateRight);

            var orbitHint = new Label("拖拽殿堂可旋转视角");
            orbitHint.pickingMode = PickingMode.Ignore;
            orbitHint.style.position = Position.Absolute;
            orbitHint.style.right = 8;
            orbitHint.style.top = 6;
            orbitHint.style.fontSize = 10;
            orbitHint.style.color = (Color)TextMuted;
            orbitHint.style.backgroundColor = (Color)new Color32(18, 14, 12, 180);
            orbitHint.style.paddingLeft = 5;
            orbitHint.style.paddingRight = 5;
            orbitHint.style.paddingTop = 2;
            orbitHint.style.paddingBottom = 2;
            stageHost.Add(orbitHint);

            body.Add(stageHost);

            // 2. Live Momentum Tug-of-War & Playback Controls Bar
            tugHost = new VisualElement();
            tugHost.style.marginBottom = 6;
            body.Add(tugHost);

            controlsHost = new VisualElement();
            controlsHost.style.flexDirection = FlexDirection.Row;
            controlsHost.style.justifyContent = Justify.SpaceBetween;
            controlsHost.style.alignItems = Align.Center;
            controlsHost.style.marginBottom = 6;
            body.Add(controlsHost);

            // 3. Scrollable Hall Transcript Strip (讲堂发言实录)
            transcriptScroll = new ScrollView(ScrollViewMode.Vertical);
            transcriptScroll.style.flexGrow = 1;
            transcriptScroll.style.minHeight = 115;
            transcriptScroll.style.backgroundColor = (Color)new Color32(22, 17, 15, 255);
            transcriptScroll.style.borderTopWidth = 1;
            transcriptScroll.style.borderBottomWidth = 1;
            transcriptScroll.style.borderLeftWidth = 1;
            transcriptScroll.style.borderRightWidth = 1;
            transcriptScroll.style.borderTopColor = (Color)StageFrameBorder;
            transcriptScroll.style.borderBottomColor = (Color)StageFrameBorder;
            transcriptScroll.style.borderLeftColor = (Color)StageFrameBorder;
            transcriptScroll.style.borderRightColor = (Color)StageFrameBorder;
            transcriptScroll.style.paddingLeft = 8;
            transcriptScroll.style.paddingRight = 8;
            transcriptScroll.style.paddingTop = 6;
            transcriptScroll.style.paddingBottom = 6;
            body.Add(transcriptScroll);

            Root.Add(body);
        }

        public bool IsCollapsed => floating != null && floating.IsCollapsed;

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            floating = new HudFloatingPanel(
                "aw3_academy_interior",
                Root,
                container,
                titleBar,
                "TabInstitutions",
                T(script != null ? script.AcademyName : "学院讲堂"),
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

        static VisualElement MakeNameplate(bool leftSide)
        {
            var el = new VisualElement();
            el.style.position = Position.Absolute;
            el.style.bottom = 8;
            if (leftSide) el.style.left = 10; else el.style.right = 10;
            el.style.backgroundColor = (Color)new Color32(22, 17, 15, 224);
            el.style.borderTopWidth = 1;
            el.style.borderBottomWidth = 1;
            el.style.borderLeftWidth = 3;
            el.style.borderRightWidth = 1;
            el.style.borderTopColor = (Color)new Color32(94, 76, 62, 255);
            el.style.borderBottomColor = (Color)new Color32(94, 76, 62, 255);
            el.style.borderRightColor = (Color)new Color32(94, 76, 62, 255);
            el.style.paddingLeft = 7;
            el.style.paddingRight = 8;
            el.style.paddingTop = 3;
            el.style.paddingBottom = 3;
            return el;
        }

        public void LoadScript(AW3DebateScript debateScript)
        {
            script = debateScript;
            currentLineIndex = 0;
            lineElapsed = 0f;
            revealInstant = false;
            autoPlay = true;
            stage.Load(script);
            RebuildChrome();
            UpdateBubbleAndScene(0.016f, instantText: false);
        }

        public void SetTraditional(bool trad)
        {
            if (traditional == trad) return;
            traditional = trad;
            Hud.SetText(tradBtn, traditional ? "繁體" : "简体");
            RebuildChrome();
            UpdateBubbleAndScene(0f, instantText: true);
        }

        public void JumpToLine(int index, bool instantText = false)
        {
            if (script == null || script.Lines.Count == 0) return;
            currentLineIndex = Mathf.Clamp(index, 0, script.Lines.Count - 1);
            lineElapsed = 0f;
            revealInstant = instantText;
            RebuildTugAndControls();
            RebuildTranscript();
            UpdateBubbleAndScene(0.016f, instantText: instantText);
        }

        public void NextLine(bool instantText = false)
        {
            if (script == null || script.Lines.Count == 0) return;
            JumpToLine(Mathf.Min(script.Lines.Count - 1, currentLineIndex + 1), instantText);
        }

        public void PrevLine(bool instantText = true)
        {
            if (script == null || script.Lines.Count == 0) return;
            JumpToLine(Mathf.Max(0, currentLineIndex - 1), instantText);
        }

        public void SetCameraPreset(int preset)
        {
            stage.SetCameraPreset(preset);
            RebuildTugAndControls();
            UpdateBubbleAndScene(0.016f, instantText: true);
        }

        public void Tick(float dt)
        {
            if (disposed || script == null || script.Lines.Count == 0) return;
            if (floating != null && floating.IsCollapsed) return;

            lineElapsed += dt;
            if (autoPlay && lineElapsed >= SecondsPerLine && currentLineIndex < script.Lines.Count - 1)
            {
                currentLineIndex++;
                lineElapsed = 0f;
                revealInstant = false;
                RebuildTugAndControls();
                RebuildTranscript();
            }
            UpdateBubbleAndScene(dt, instantText: revealInstant);
        }

        void UpdateBubbleAndScene(float dt, bool instantText)
        {
            if (script == null || script.Lines.Count == 0) return;
            var line = script.Lines[Mathf.Clamp(currentLineIndex, 0, script.Lines.Count - 1)];

            stage.Tick(dt, line.SpeakerSlot, line.Mood);

            // Update floating speech bubble content & typewriter reveal
            string prefix = line.SpeakerSlot == 0 ? "正方 · " : line.SpeakerSlot == 1 ? "反方 · " : "";
            string hdr = line.SpeakerSlot >= 0
                ? T($"{prefix}{line.CivShortName}·{line.SchoolName} · {line.SpeakerName}")
                : T(line.SpeakerName);
            bubbleHeader.text = hdr;
            bubblePhase.text = T($"第 {line.Round}/{script.Lines.Count} 轮 · {line.PhaseTag}");

            string full = T(line.SpeechText);
            if (instantText || revealInstant || lineElapsed >= 8f)
                bubbleText.text = full;
            else
            {
                int chars = Mathf.Clamp(Mathf.FloorToInt(lineElapsed * TypewriterCharsPerSec) + 4, 1, full.Length);
                bubbleText.text = full.Substring(0, chars);
            }

            Color borderCol = line.Mood == AW3DebateMood.Rebuttal ? (Color)BubbleBorderRed
                : line.Mood == AW3DebateMood.Accord ? (Color)BubbleBorderGreen
                : (Color)BubbleBorderGold;
            Color accentCol = line.SpeakerSlot == 0 ? Hud.Rgb(script.FirstSchoolRgb)
                : line.SpeakerSlot == 1 ? Hud.Rgb(script.SecondSchoolRgb)
                : (Color)BubbleBorderGold;
            bubbleBox.style.borderTopColor = borderCol;
            bubbleBox.style.borderBottomColor = borderCol;
            bubbleBox.style.borderRightColor = borderCol;
            bubbleBox.style.borderLeftColor = accentCol;
            bubbleTail.style.backgroundColor = borderCol;

            // Project bubble cleanly above the active 3D speaker's head (never covering the face!)
            float viewW = stageHost.resolvedStyle.width;
            float viewH = stageHost.resolvedStyle.height;
            if (float.IsNaN(viewW) || viewW < 200f) viewW = 996f;
            if (float.IsNaN(viewH) || viewH < 150f) viewH = 388f;

            Vector2 vp = stage.ViewportPosOfSpeakerHead(line.SpeakerSlot);
            float headPx = vp.x * viewW;
            float headPy = (1f - vp.y) * viewH; // UI Toolkit top-left origin

            float bw = 428f;
            float bh = !float.IsNaN(bubbleBox.resolvedStyle.height) && bubbleBox.resolvedStyle.height > 40f
                ? bubbleBox.resolvedStyle.height : 96f;
            float bx = Mathf.Clamp(headPx - bw * 0.5f, 14f, viewW - bw - 14f);
            float by = Mathf.Clamp(headPy - bh - 16f, 8f, Mathf.Max(8f, headPy - bh - 10f));

            bubbleBox.style.width = bw;
            bubbleBox.style.left = Mathf.Round(bx);
            bubbleBox.style.top = Mathf.Round(by);
            bubbleTail.style.left = Mathf.Round(Mathf.Clamp(headPx - bx - 5f, 22f, bw - 32f));
        }

        void RebuildChrome()
        {
            if (script == null) return;
            string kind = script.IsGrandExchange ? "学院大交流" : "学院大辩论";
            string tier = AW3SchoolCatalog.AcademyTierRankName(script.AcademyLevel);
            titleLabel.text = T($"{script.AcademyName}（{tier}）· {kind}：{script.TopicName}");

            FillNameplate(nameplateLeft, "正方", script.FirstSpeakerName, script.FirstSchoolId, script.FirstSchoolRgb, script.FirstSpeakerId);
            FillNameplate(nameplateRight, "反方", script.SecondSpeakerName, script.SecondSchoolId, script.SecondSchoolRgb, script.SecondSpeakerId);
            RebuildTugAndControls();
            RebuildTranscript();
        }

        void FillNameplate(VisualElement host, string sideTag, string speakerName, string schoolId, uint rgb, int personId)
        {
            host.Clear();
            host.style.borderLeftColor = Hud.Rgb(rgb);
            var def = AW3SchoolCatalog.FindSchool(schoolId);
            string civShort = def != null ? AW3SchoolCatalog.CivCircleShortName(def.OriginCivCircle) : "";
            string sName = def != null ? def.Name : schoolId;
            var lbl = new Label(T($"{sideTag} · {speakerName}（{civShort}·{sName}）"));
            lbl.style.fontSize = 11;
            lbl.style.color = (Color)TextIvory;
            host.Add(lbl);
            if (personId >= 0 && onOpenPerson != null)
            {
                int pid = personId;
                host.RegisterCallback<ClickEvent>(evt => { evt.StopPropagation(); onOpenPerson(pid); });
            }
        }

        void RebuildTugAndControls()
        {
            tugHost.Clear();
            controlsHost.Clear();
            if (script == null || script.Lines.Count == 0) return;

            var line = script.Lines[Mathf.Clamp(currentLineIndex, 0, script.Lines.Count - 1)];
            Color c1 = Hud.Rgb(script.FirstSchoolRgb);
            Color c2 = Hud.Rgb(script.SecondSchoolRgb);
            var tug = Arc.Tug("iconHistory", line.FirstScoreAfter, line.SecondScoreAfter,
                T($"{script.FirstSpeakerName} {line.FirstScoreAfter:0.0}"),
                T($"{line.SecondScoreAfter:0.0} {script.SecondSpeakerName}"),
                c1, c2);
            var tugA = tug.Q<Label>(className: "ec-tug-a");
            var tugB = tug.Q<Label>(className: "ec-tug-b");
            if (tugA != null) { tugA.style.width = StyleKeyword.Auto; tugA.style.minWidth = 108; }
            if (tugB != null) { tugB.style.width = StyleKeyword.Auto; tugB.style.minWidth = 108; }
            tugHost.Add(tug);

            var leftBtns = new VisualElement();
            leftBtns.style.flexDirection = FlexDirection.Row;
            leftBtns.style.alignItems = Align.Center;
            var prev = Arc.Chip(T("◀ 上一句"), false, () => { autoPlay = false; PrevLine(true); });
            prev.style.marginRight = 4;
            var play = Arc.Chip(T(autoPlay ? "暂停演播" : "自动演播"), autoPlay, () => { autoPlay = !autoPlay; RebuildTugAndControls(); });
            play.style.marginRight = 4;
            var next = Arc.Chip(T("下一句 ▶"), false, () => { autoPlay = false; NextLine(true); });
            next.style.marginRight = 4;
            var replay = Arc.Chip(T("重播"), false, () => { autoPlay = true; JumpToLine(0, false); });
            leftBtns.Add(prev);
            leftBtns.Add(play);
            leftBtns.Add(next);
            leftBtns.Add(replay);
            controlsHost.Add(leftBtns);

            var camBtns = new VisualElement();
            camBtns.style.flexDirection = FlexDirection.Row;
            camBtns.style.alignItems = Align.Center;
            var cam0 = Arc.Chip(T("全景殿堂"), stage.CameraPreset == 0, () => SetCameraPreset(0));
            cam0.style.marginRight = 4;
            var cam1 = Arc.Chip(T("正方特写"), stage.CameraPreset == 1, () => SetCameraPreset(1));
            cam1.style.marginRight = 4;
            var cam2 = Arc.Chip(T("反方特写"), stage.CameraPreset == 2, () => SetCameraPreset(2));
            camBtns.Add(cam0);
            camBtns.Add(cam1);
            camBtns.Add(cam2);
            controlsHost.Add(camBtns);
        }

        void RebuildTranscript()
        {
            transcriptScroll.Clear();
            if (script == null) return;
            for (int i = 0; i <= currentLineIndex && i < script.Lines.Count; i++)
            {
                int idx = i;
                var l = script.Lines[i];
                bool isCur = i == currentLineIndex;
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.FlexStart;
                row.style.paddingTop = 3;
                row.style.paddingBottom = 3;
                row.style.paddingLeft = 6;
                row.style.paddingRight = 6;
                row.style.marginBottom = 2;
                row.style.backgroundColor = isCur ? (Color)new Color32(48, 36, 26, 255) : (Color)new Color32(28, 22, 18, 255);
                row.style.borderLeftWidth = 3;
                row.style.borderLeftColor = l.SpeakerSlot == 0 ? Hud.Rgb(script.FirstSchoolRgb)
                    : l.SpeakerSlot == 1 ? Hud.Rgb(script.SecondSchoolRgb)
                    : (Color)BubbleBorderGold;

                var who = new Label(T($"[{l.PhaseTag}] {l.SpeakerName}："));
                who.style.fontSize = 11;
                who.style.color = isCur ? (Color)TextGold : (Color)TextMuted;
                who.style.flexShrink = 0;
                who.style.marginRight = 4;
                row.Add(who);

                var msg = new Label(T(l.SpeechText));
                msg.style.fontSize = 11;
                msg.style.color = isCur ? (Color)TextIvory : (Color)TextMuted;
                msg.style.whiteSpace = WhiteSpace.Normal;
                msg.style.flexShrink = 1;
                row.Add(msg);

                row.RegisterCallback<ClickEvent>(evt => { evt.StopPropagation(); autoPlay = false; JumpToLine(idx, true); });
                transcriptScroll.Add(row);
            }
            transcriptScroll.schedule.Execute(() =>
            {
                transcriptScroll.scrollOffset = new Vector2(0f, 9999f);
            });
        }

        public void Show(int page) { }
        public void Refresh() { RebuildChrome(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stage?.Dispose();
        }

        string T(string s) => ChineseScript.Format(s ?? "", traditional);
    }
}
