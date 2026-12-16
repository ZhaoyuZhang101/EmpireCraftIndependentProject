using System;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 宽窗口的外框：1180×802 的底、旗色标题条(返回、旗、标题、附加小钮、− ×)、左栏、右边的滚动区；
    // 画面装不下时整窗缩小。ArchiveWindow 与史馆、朝堂、学派、书院几个自带内容的窗口都套这一个。
    public sealed class ShellFrame
    {
        public const float Width = 1180f, Height = 802f, Pad = 12f, HeaderHeight = 46f, BodyTop = 66f, BodyHeight = 722f, MainLeft = 170f, MainWidth = 998f;
        public const float FlowWidth = 980f;      // 滚动区里内容的宽(让出滑条)
        const float ButtonSize = 28f;

        public readonly VisualElement Root;
        public readonly Pane Window, Header, Rail;
        public readonly ScrollView Main;
        public HudFloatingPanel Floating { get; private set; }
        public bool IsCollapsed => Floating != null && Floating.IsCollapsed;

        readonly VisualElement canvas, flag, back, mark;   // mark：没有可返回的页时，左端摆窗口自己的图标
        readonly Label title;
        readonly string key, icon;
        float buttonsLeft, pressedAt = -1f;
        VisualElement area;

        public ShellFrame(string key, string title, string icon, Action close, Action goBack)
        {
            this.key = key; this.icon = icon;
            Root = new VisualElement();
            Root.AddToClassList("ec-shell");
            Root.AddToClassList("ec-arc");
            Root.style.width = Width; Root.style.height = Height;
            ShellFont.Apply(Root);
            Window = Pane.Create(Root, 0f, 0f, Width, Height).Style(ShellStyle.Window);
            canvas = Window.Root;
            canvas.style.transformOrigin = new TransformOrigin(0f, 0f, 0f);

            Header = Window.Sub(Pad, Pad, Width - 2f * Pad, HeaderHeight).Style(ShellStyle.Header, ShellArt.DefaultNation);
            float right = Header.W - 9f, top = (HeaderHeight - ButtonSize) / 2f;
            Square(right - ButtonSize, top, "×", close, "关闭");
            Square(right - 2f * ButtonSize - 6f, top, "−", () => SetCollapsed(true), "收起");
            buttonsLeft = right - 2f * ButtonSize - 12f;
            back = Square(9f, top, "‹", goBack, "返回");
            back.visible = false;
            mark = Header.Icon(icon, 11f, 9f);
            flag = Header.Picture(null, 46f, 8f, 42f, 30f);
            this.title = Header.Text(title, 48f, 0f, buttonsLeft - 60f, HeaderHeight, ShellColors.Cream, 20f);
            this.title.name = "ecWindowTitle";

            Rail = Window.Sub(Pad, BodyTop, ShellRail.Width, BodyHeight);
            Main = new ScrollView(ScrollViewMode.Vertical);
            Main.AddToClassList("ec-win-main");
            Main.AddToClassList("ec-shell-main");
            Main.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Window.Put(Main, MainLeft, BodyTop, MainWidth, BodyHeight);

            Root.RegisterCallback<PointerDownEvent>(_ => pressedAt = Time.unscaledTime, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerUpEvent>(_ => pressedAt = -1f, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerCancelEvent>(_ => pressedAt = -1f, TrickleDown.TrickleDown);
            Root.RegisterCallback<AttachToPanelEvent>(_ => { area = Root.parent; area?.RegisterCallback<GeometryChangedEvent>(OnArea); Fit(); });
            Root.RegisterCallback<DetachFromPanelEvent>(_ => { area?.UnregisterCallback<GeometryChangedEvent>(OnArea); area = null; });
        }

        // 按着鼠标、正在打字的时候不重画，不然按下去的那一块已经不在了。松手在窗口外面时收不到抬起，过几秒就当松开了
        public bool Busy
        {
            get
            {
                if (pressedAt >= 0f && Time.unscaledTime - pressedAt < 4f) return true;
                return Root.panel?.focusController?.focusedElement is VisualElement f && Root.Contains(f) && (f is TextField || f.GetFirstAncestorOfType<TextField>() != null);
            }
        }

        VisualElement Square(float x, float y, string mark, Action action, string tip)
        {
            var b = Header.Sub(x, y, ButtonSize, ButtonSize).Style(ShellStyle.Slot);
            b.Text(mark, 0f, 0f, ButtonSize, ButtonSize, ShellColors.Hex(0xE8D9AE), 18f, TextAnchor.MiddleCenter);
            b.Hit(0f, 0f, ButtonSize, ButtonSize, action, tip);
            return b.Root;
        }

        // 标题条右边再添一个小钮，排在 − 的左边；返回钮上的字，换字用
        public Label AddButton(string text, float width, Action action, string tip = null)
        {
            buttonsLeft -= width;
            var b = Header.Sub(buttonsLeft, (HeaderHeight - ButtonSize) / 2f, width, ButtonSize).Style(ShellStyle.Slot);
            buttonsLeft -= 6f;
            var label = b.Text(text, 0f, 0f, width, ButtonSize, ShellColors.Hex(0xE8D9AE), 15f, TextAnchor.MiddleCenter);
            b.Hit(0f, 0f, width, ButtonSize, action, tip);
            title.style.width = buttonsLeft - 54f;
            return label;
        }

        void OnArea(GeometryChangedEvent _) => Fit();

        void Fit()
        {
            if (area == null || !(area.layout.width > 100f) || !(area.layout.height > 100f)) return;
            float fit = Mathf.Clamp(Mathf.Min((area.layout.width - 8f) / Width, (area.layout.height - 6f) / Height), .3f, 1f);
            Root.style.width = Width * fit; Root.style.height = Height * fit;
            canvas.style.scale = new Scale(new Vector3(fit, fit, 1f));
        }

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged)
        {
            if (Floating != null) return;
            canvas.pickingMode = PickingMode.Position;
            Floating = new HudFloatingPanel(key, Root, container, Header.Root, icon, title.text,
                rightAligned: false, bottomAligned: false, dragOnPanelSurface: false, persist: false, onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed) => Floating?.SetCollapsed(collapsed, save: false);

        public void SetTitle(string text) { if (title.text != text) title.text = text; }

        public bool CanGoBack { set { back.visible = value; mark.visible = !value; } }

        // 标题条换成哪国的旗与旗色；没有旗就只摆标题
        public void SetNation(Color32 color, Texture2D picture)
        {
            Header.Paint.Nation = color;
            flag.style.backgroundImage = picture ? new StyleBackground(picture) : new StyleBackground(StyleKeyword.None);
            flag.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            flag.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
            title.style.left = picture ? 96f : 48f;
            title.style.width = buttonsLeft - (picture ? 102f : 54f);
        }

        public void SetNation(EmpireWorld w, Realm realm) => SetNation(ShellArt.Nation(w, realm), realm == null ? null : ShellArt.Flag(w, realm));

        public void DrawRail(ShellRail rail, string current, Action<string> go)
        {
            Rail.Root.Clear();
            Pane.BeginScope(key + ":rail/");
            rail?.Draw(Rail, current, go);
        }

        // 不要左栏的窗口(室内、朝会)：整个身子是一列，从上往下排
        public VisualElement Column()
        {
            Main.style.display = DisplayStyle.None;
            Rail.Root.style.display = DisplayStyle.None;
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Column;
            Window.Put(body, Pad, BodyTop, Width - 2f * Pad, BodyHeight);
            return body;
        }

        // 往滚动区里塞一条按像素画的横条(小签、数字格……)，宽与下面的卡片齐
        public static Pane Strip(VisualElement host, float height, float gap = 8f, float width = FlowWidth)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("ec-raw");
            row.style.width = width; row.style.height = height; row.style.flexShrink = 0f; row.style.marginBottom = gap;
            host.Add(row);
            return Pane.Create(row, 0f, 0f, width, height);
        }

        // 一张按行排的卡：头上的图标用外壳那一套
        public static VisualElement Card(string title, string icon, params Label[] tags)
        {
            var card = Arc.InfoCard(title, null, tags);
            if (string.IsNullOrEmpty(icon)) return card;
            var picture = new VisualElement { pickingMode = PickingMode.Ignore };
            picture.AddToClassList("ec-icon");
            picture.style.backgroundImage = new StyleBackground(ShellArt.Icon(icon));
            card[0].Insert(0, picture);
            return card;
        }

        // 一排数字格
        public static void Stats(VisualElement host, params (string icon, string label, string value, Color32 color)[] items)
        {
            const float gap = 8f;
            var strip = Strip(host, 50f);
            float width = (strip.W - gap * (items.Length - 1)) / items.Length;
            for (int i = 0; i < items.Length; i++)
                strip.Stat(i * (width + gap), 0f, width, 50f, items[i].icon, items[i].label, items[i].value, items[i].color);
        }
    }
}
