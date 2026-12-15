using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 宽窗口：外壳照模组「全部窗口换成统一的新界面」那一版(1180×802，国旗色标题条、左栏目录、右边一页)。
    // 页面两种写法：Draw 按像素直接摆(Pane)；还没重排的旧页走 Main，放进滚动区，由 ShellSkin 换上外壳的框与颜色。
    // 每次 Go / Refresh 都从头重画，选中哪国、筛什么记在外面的字段里。
    public sealed class ArchiveWindow : IHudWindow
    {
        public const float Width = 1180f, Height = 802f, Pad = 12f, HeaderHeight = 46f, BodyTop = 66f, BodyHeight = 722f, MainLeft = 170f, MainWidth = 998f;
        const float ButtonSize = 28f;

        public VisualElement Root { get; }
        // 按着鼠标、正在打字的时候不重画，不然按下去的那一块已经不在了
        public bool CurrentIsLive => !Busy;
        public bool IsCollapsed => floating != null && floating.IsCollapsed;
        public HudFloatingPanel Floating => floating;
        public string Page { get; private set; }
        // Page keys in menu order, so Show(int) can address them (review captures use it).
        public readonly List<string> Pages = new List<string>();
        public Func<ArchiveWindow, ShellRail> Rail;
        // 画得了这一页就画并返回 true；返回 false 交给 Main
        public Func<ArchiveWindow, Pane, bool> Draw;
        public Action<ArchiveWindow, VisualElement> Main;
        public Func<bool> RefreshMainInPlace;

        readonly VisualElement canvas;
        readonly Pane frame, header, railPane;
        readonly ScrollView main;
        readonly Label title;
        readonly VisualElement flag, back, mark;   // mark：没有可返回的页时，左端摆窗口自己的图标
        readonly Stack<string> history = new Stack<string>();
        readonly Action close;
        readonly string windowTitle, windowIcon;
        Pane page;
        HudFloatingPanel floating;
        VisualElement area;
        float pressedAt = -1f;

        public ArchiveWindow(string title, string icon, Action close, params string[] pages)
        {
            windowTitle = title;
            windowIcon = icon;
            this.close = close;
            Pages.AddRange(pages);
            Page = pages.Length > 0 ? pages[0] : null;
            Root = new VisualElement();
            Root.AddToClassList("ec-shell");
            Root.AddToClassList("ec-arc");
            Root.style.width = Width; Root.style.height = Height;
            ShellFont.Apply(Root);
            frame = Pane.Create(Root, 0f, 0f, Width, Height).Style(ShellStyle.Window);
            canvas = frame.Root;
            canvas.style.transformOrigin = new TransformOrigin(0f, 0f, 0f);

            header = frame.Sub(Pad, Pad, Width - 2f * Pad, HeaderHeight).Style(ShellStyle.Header, ShellArt.DefaultNation);
            float right = header.W - 9f, top = (HeaderHeight - ButtonSize) / 2f;
            Square(right - ButtonSize, top, "×", close, "关闭");
            Square(right - 2f * ButtonSize - 6f, top, "−", () => SetCollapsed(true), "收起");
            back = Square(9f, top, "‹", Back, "返回");
            mark = header.Icon(icon, 11f, 9f);
            flag = header.Picture(null, 46f, 8f, 42f, 30f);
            this.title = header.Text(title, 48f, 0f, right - 2f * ButtonSize - 20f - 96f, HeaderHeight, ShellColors.Cream, 20f);

            railPane = frame.Sub(Pad, BodyTop, ShellRail.Width, BodyHeight);
            main = new ScrollView(ScrollViewMode.Vertical);
            main.AddToClassList("ec-win-main");
            main.AddToClassList("ec-shell-main");
            main.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            frame.Put(main, MainLeft, BodyTop, MainWidth, BodyHeight);

            Root.RegisterCallback<PointerDownEvent>(_ => pressedAt = Time.unscaledTime, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerUpEvent>(_ => pressedAt = -1f, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerCancelEvent>(_ => pressedAt = -1f, TrickleDown.TrickleDown);
            Root.RegisterCallback<AttachToPanelEvent>(_ => { area = Root.parent; area?.RegisterCallback<GeometryChangedEvent>(OnArea); Fit(); });
            Root.RegisterCallback<DetachFromPanelEvent>(_ => { area?.UnregisterCallback<GeometryChangedEvent>(OnArea); area = null; });
        }

        // 松手在窗口外面时收不到抬起，过几秒就当松开了
        bool Busy
        {
            get
            {
                if (pressedAt >= 0f && Time.unscaledTime - pressedAt < 4f) return true;
                return Root.panel?.focusController?.focusedElement is VisualElement f && Root.Contains(f) && (f is TextField || f.GetFirstAncestorOfType<TextField>() != null);
            }
        }

        VisualElement Square(float x, float y, string mark, Action action, string tip)
        {
            var b = header.Sub(x, y, ButtonSize, ButtonSize).Style(ShellStyle.Slot);
            b.Text(mark, 0f, 0f, ButtonSize, ButtonSize, ShellColors.Hex(0xE8D9AE), 18f, TextAnchor.MiddleCenter);
            b.Hit(0f, 0f, ButtonSize, ButtonSize, action, tip);
            return b.Root;
        }

        void OnArea(GeometryChangedEvent _) => Fit();

        // 画面装不下时整窗缩小
        void Fit()
        {
            if (area == null || !(area.layout.width > 100f) || !(area.layout.height > 100f)) return;
            float fit = Mathf.Clamp(Mathf.Min((area.layout.width - 8f) / Width, (area.layout.height - 6f) / Height), .3f, 1f);
            Root.style.width = Width * fit; Root.style.height = Height * fit;
            canvas.style.scale = new Scale(new Vector3(fit, fit, 1f));
        }

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            canvas.pickingMode = PickingMode.Position;
            floating = new HudFloatingPanel("archive_" + windowTitle, Root, container, header.Root, windowIcon, windowTitle,
                rightAligned: false, bottomAligned: false, dragOnPanelSurface: false, persist: false, onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed) => floating?.SetCollapsed(collapsed, save: false);

        public void SetTitle(string text) { if (title.text != text) title.text = text; }

        // 标题条换成哪国的旗与旗色；不给就是默认的赭红
        public void SetNation(EmpireWorld w, Realm realm)
        {
            header.Paint.Nation = ShellArt.Nation(w, realm);
            var picture = realm == null ? null : ShellArt.Flag(w, realm);
            flag.style.backgroundImage = picture ? new StyleBackground(picture) : new StyleBackground(StyleKeyword.None);
            flag.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            flag.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
            title.style.left = picture ? 96f : 48f;
        }

        string Scope => windowTitle + "/" + Page + "/";

        public void Go(string to)
        {
            if (to != Page) { if (Page != null) history.Push(Page); Page = to; main.scrollOffset = Vector2.zero; Pane.ForgetScope(Scope); }
            Rebuild();
        }

        // 同一页换了看的东西(换一国、换一类)：滚动位置从头来
        public void Again() { Pane.ForgetScope(Scope); main.scrollOffset = Vector2.zero; Rebuild(); }

        public void Show(int index) { if (index >= 0 && index < Pages.Count) Go(Pages[index]); else Rebuild(); }

        public void Back()
        {
            if (history.Count == 0) { close(); return; }
            Page = history.Pop();
            Rebuild();
        }

        public void Refresh()
        {
            Vector2 at = main.scrollOffset;
            if (RefreshMainInPlace?.Invoke() == true) { DrawRail(); ShellSkin.Apply(main.contentContainer); }
            else Rebuild();
            main.scrollOffset = at;
        }

        void Rebuild()
        {
            DrawRail();
            page?.Root.RemoveFromHierarchy();
            page = null;
            main.Clear();
            back.visible = history.Count > 0;
            mark.visible = !back.visible;
            Guard(() =>
            {
                Pane.BeginScope(Scope);
                var drawn = page = frame.Sub(MainLeft, BodyTop, MainWidth, BodyHeight);
                main.style.display = DisplayStyle.None;
                if (Draw != null && Draw(this, drawn)) return;
                drawn.Root.RemoveFromHierarchy();
                page = null;
                main.style.display = DisplayStyle.Flex;
                Main?.Invoke(this, main.contentContainer);
                ShellSkin.Apply(main.contentContainer);
            });
        }

        void DrawRail()
        {
            railPane.Root.Clear();
            Guard(() => { Pane.BeginScope(windowTitle + ":rail/"); Rail?.Invoke(this)?.Draw(railPane, Page, Go); });
        }

        void Guard(Action build)
        {
            try { build(); }
            catch (Exception e)
            {
                page?.Root.RemoveFromHierarchy();
                page = null;
                main.style.display = DisplayStyle.Flex;
                main.Add(Hud.Text("此处暂时无法显示：" + e.Message, "ec-empty"));
                Debug.LogException(e);
            }
        }
    }
}
