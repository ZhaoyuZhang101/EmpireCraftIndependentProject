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
        public const float Width = ShellFrame.Width, Height = ShellFrame.Height, Pad = ShellFrame.Pad, HeaderHeight = ShellFrame.HeaderHeight,
            BodyTop = ShellFrame.BodyTop, BodyHeight = ShellFrame.BodyHeight, MainLeft = ShellFrame.MainLeft, MainWidth = ShellFrame.MainWidth;

        public VisualElement Root => frame.Root;
        public bool CurrentIsLive => Live && !frame.Busy;
        // 满是滑条、下拉的页不每秒重画
        public bool Live = true;
        public bool IsCollapsed => frame.IsCollapsed;
        public HudFloatingPanel Floating => frame.Floating;
        public string Page { get; private set; }
        // Page keys in menu order, so Show(int) can address them (review captures use it).
        public readonly List<string> Pages = new List<string>();
        public Func<ArchiveWindow, ShellRail> Rail;
        // 画得了这一页就画并返回 true；返回 false 交给 Main
        public Func<ArchiveWindow, Pane, bool> Draw;
        public Action<ArchiveWindow, VisualElement> Main;
        public Func<bool> RefreshMainInPlace;

        readonly ShellFrame frame;
        readonly ScrollView main;
        readonly Stack<string> history = new Stack<string>();
        readonly Action close;
        readonly string windowTitle;
        Pane page;

        public ArchiveWindow(string title, string icon, Action close, params string[] pages)
        {
            windowTitle = title;
            this.close = close;
            Pages.AddRange(pages);
            Page = pages.Length > 0 ? pages[0] : null;
            frame = new ShellFrame("archive_" + title, title, icon, close, Back);
            main = frame.Main;
        }

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null) => frame.AttachFloating(container, onCollapsedChanged);
        public void SetCollapsed(bool collapsed) => frame.SetCollapsed(collapsed);
        public void SetTitle(string text) => frame.SetTitle(text);

        // 标题条换成哪国的旗与旗色；不给就是默认的赭红
        public void SetNation(EmpireWorld w, Realm realm) => frame.SetNation(w, realm);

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
            frame.CanGoBack = history.Count > 0;
            Guard(() =>
            {
                Pane.BeginScope(Scope);
                var drawn = page = frame.Window.Sub(MainLeft, BodyTop, MainWidth, BodyHeight);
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
            Guard(() => frame.DrawRail(Rail?.Invoke(this), Page, Go));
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
