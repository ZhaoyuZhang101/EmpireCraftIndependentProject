using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 按像素坐标直接摆的面板，接口与数字照模组 Scripts/UI/Shell/Pane.cs：坐标从面板左上角量起、y 向下，
    // 单位是窗口里的像素(整窗 1180×802)。不用布局，页面里写多少就是多少。
    //   var card = pane.Card(0, 0, 418, 260, "朝堂", "diet", "6 派");   // 返回卡片里面那块(已让出边距与标题)
    //   card.Icon("wheat", 0, 0); card.Text("轻徭薄赋", 34, 0, 120, 28);
    public sealed class Pane
    {
        public const float CardPadX = 11f, CardPadY = 9f, CardHead = 34f;

        public readonly VisualElement Root;
        public readonly float W, H;
        ShellPaint paint;

        Pane(VisualElement root, float width, float height) { Root = root; W = width; H = height; }

        public static Pane Create(VisualElement parent, float x, float y, float width, float height)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(e, x, y, width, height);
            parent.Add(e);
            return new Pane(e, width, height);
        }

        static void Place(VisualElement e, float x, float y, float width, float height)
        {
            e.style.position = Position.Absolute;
            e.style.left = x; e.style.top = y; e.style.width = width; e.style.height = height;
        }

        public Pane Sub(float x, float y, float width, float height) => Create(Root, x, y, width, height);
        public ShellPaint Paint => paint ?? (paint = new ShellPaint(Root));

        // 把现成的控件(地图、树……)摆进来
        public void Put(VisualElement e, float x, float y, float width, float height) { Place(e, x, y, width, height); Root.Add(e); }

        // ───────── 底 ─────────
        public Pane Style(ShellStyle style, Color32? nation = null)
        {
            Paint.Style = style;
            if (nation.HasValue) Paint.Nation = nation.Value;
            return this;
        }

        public void Fill(float x, float y, float width, float height, Color32 color) => Paint.Add(new Rect(x, y, width, height), color);
        public void Fade(float x, float y, float width, float height, Color32 from, Color32 to, bool across = true) => Paint.Add(new Rect(x, y, width, height), from, to, across);

        public void Outline(float x, float y, float width, float height, Color32 color, float thick = 2f)
        {
            Fill(x, y, width, thick, color);
            Fill(x, y + height - thick, width, thick, color);
            Fill(x, y + thick, thick, height - 2f * thick, color);
            Fill(x + width - thick, y + thick, thick, height - 2f * thick, color);
        }

        public void Dashed(float x, float y, float width, float height, Color32 color)
        {
            for (float at = 0f; at < width; at += 12f)
            {
                Fill(x + at, y, Mathf.Min(7f, width - at), 2f, color);
                Fill(x + at, y + height - 2f, Mathf.Min(7f, width - at), 2f, color);
            }
            for (float at = 0f; at < height; at += 12f)
            {
                Fill(x, y + at, 2f, Mathf.Min(7f, height - at), color);
                Fill(x + width - 2f, y + at, 2f, Mathf.Min(7f, height - at), color);
            }
        }

        // 卡片：框、标题(图标 + 名字 + 右侧灰字)、分隔线；返回里面能用的那块
        public Pane Card(float x, float y, float width, float height, string title = null, string icon = null, string right = null, bool on = false)
        {
            bool headed = !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(icon);
            float top = CardPadY + (headed ? CardHead + 2f : 0f);
            return WholeCard(x, y, width, height, title, icon, right, on).Sub(CardPadX, top, width - 2f * CardPadX, height - top - CardPadY);
        }

        // 同上，但返回整张卡：坐标从卡的左上角量起，内容自己让开边距与标题(左右 11、有标题的从 45 起)
        public Pane WholeCard(float x, float y, float width, float height, string title = null, string icon = null, string right = null, bool on = false)
        {
            var card = Sub(x, y, width, height).Style(on ? ShellStyle.CardOn : ShellStyle.Card);
            float inner = width - 2f * CardPadX, top = CardPadY;
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(icon)) return card;
            float at = CardPadX;
            if (!string.IsNullOrEmpty(icon)) { card.Icon(icon, at, top - 3f); at += 36f; }
            float room = string.IsNullOrEmpty(right) ? 0f : Mathf.Min(inner * .5f, TextWidth(right, 14f) + 2f);
            card.Text(title, at, top - 2f, CardPadX + inner - at - room - (room > 0f ? 8f : 0f), 26f, ShellColors.Gold);
            if (room > 0f) card.Text(right, CardPadX + inner - room, top - 2f, room, 26f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
            card.Fill(CardPadX, top + 28f, inner, 2f, ShellColors.Rule);
            return card;
        }

        public Pane Cell(float x, float y, float width, float height, bool on = false) => Sub(x, y, width, height).Style(on ? ShellStyle.CellOn : ShellStyle.Cell);

        // ───────── 字与图 ─────────
        public static float TextWidth(string text, float size = 16f) => ShellFont.Measure(text, size);
        public static float HeightOf(string text, float width, float size = 15f) => string.IsNullOrEmpty(text) ? 0f : Mathf.Ceil(ShellFont.Lines(text, size, width) * size * ShellFont.LineHeight) + 2f;

        public Label Text(string text, float x, float y, float width, float height, Color32? color = null, float size = 16f,
            TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
        {
            var l = new Label(text ?? "") { pickingMode = PickingMode.Ignore };
            Place(l, x, y, width, height);
            var s = l.style;
            s.marginLeft = s.marginRight = s.marginTop = s.marginBottom = 0f;
            s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = 0f;
            s.color = (Color)(color ?? ShellColors.Text);
            s.fontSize = size;
            s.unityTextAlign = anchor;
            s.unityFontStyleAndWeight = FontStyle.Normal;
            s.whiteSpace = wrap ? WhiteSpace.Normal : WhiteSpace.NoWrap;
            if (!wrap)
            {
                s.overflow = Overflow.Hidden;
                s.textOverflow = TextOverflow.Ellipsis;
                // 放不下截断了的：悬停看全文
                if (TextWidth(text, size) > width + 1.5f) { l.pickingMode = PickingMode.Position; ShellTip.Attach(l, text, null); }
            }
            Root.Add(l);
            return l;
        }

        // 换行的整段，返回占的高
        public float Paragraph(float x, float y, float width, string text, Color32? color = null, float size = 15f)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float height = HeightOf(text, width, size);
            Text(text, x, y, width, height, color, size, TextAnchor.UpperLeft, true);
            return height;
        }

        public VisualElement Picture(Texture2D image, float x, float y, float width, float height, bool dim = false, bool keepAspect = true)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            Place(e, x, y, width, height);
            if (image)
            {
                var grey = dim ? ShellArt.Dim(image) : null;
                e.style.backgroundImage = new StyleBackground(grey ? grey : image);
                e.style.backgroundSize = keepAspect ? new BackgroundSize(BackgroundSizeType.Contain) : new BackgroundSize(Length.Percent(100), Length.Percent(100));
                e.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
                e.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
                e.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
                if (dim && !grey) e.style.unityBackgroundImageTintColor = new Color(.42f, .42f, .42f, 1f);
            }
            Root.Add(e);
            return e;
        }

        public VisualElement Icon(string name, float x, float y, float size = 28f, bool dim = false) => Picture(ShellArt.Icon(name), x, y, size, size, dim);

        // 图标 + 字，返回占的宽
        public float IconText(string icon, string text, float x, float y, Color32? color = null, float size = 16f, float maxWidth = 400f)
        {
            Icon(icon, x, y);
            float width = Mathf.Min(maxWidth, TextWidth(text, size) + 2f);
            Text(text, x + 31f, y, width, 28f, color, size);
            return 31f + width;
        }

        // 饼图：一格 scale 像素；够宽的扇区中间摆图标
        public float Pie(IReadOnlyList<(float share, Color32 color, string icon)> parts, float x, float y, int radius, int hole = 0, string middle = null, float scale = 2f)
        {
            float side = (2 * radius + 6) * scale, total = 0f, seen = 0f;
            var plain = new List<(float, Color32)>();
            foreach (var p in parts) { plain.Add((p.share, p.color)); total += Mathf.Max(0f, p.share); }
            var disc = ShellArt.Pie(plain, radius, hole);
            if (!disc) return side;
            Picture(disc, x, y, side, side);
            foreach (var p in parts)
            {
                float part = Mathf.Max(0f, p.share) / total, turn = (seen + part / 2f) * 2f * Mathf.PI;
                seen += part;
                if (p.icon == null || part < .115f || radius * part * 3.77f < 19f) continue;
                float reach = radius * .6f * scale, half = 14f;
                Icon(p.icon, x + side / 2f + Mathf.Sin(turn) * reach - half, y + side / 2f - Mathf.Cos(turn) * reach - half);
            }
            if (middle != null) Icon(middle, x + side / 2f - 14f * scale, y + side / 2f - 14f * scale, 28f * scale);
            return side;
        }

        // 分段条：各段占整条的几成
        public void Bar(float x, float y, float width, float height, params (float share, Color32 color)[] parts)
        {
            Fill(x, y, width, height, ShellColors.Trough);
            float at = 0f;
            foreach (var (share, color) in parts)
            {
                float part = float.IsNaN(share) ? 0f : Mathf.Clamp(share, 0f, 1f - at);
                if (part <= 0f) continue;
                Fill(x + at * width, y, part * width, height, color);
                at += part;
            }
        }

        // 从正中往两边走的条，value 为 -1 ~ 1
        public void Balance(float x, float y, float width, float height, float value, Color32 plus, Color32 minus)
        {
            Fill(x, y, width, height, ShellColors.Trough);
            float part = Mathf.Min(1f, Mathf.Abs(value)) * width / 2f;
            Fill(value > 0f ? x + width / 2f : x + width / 2f - part, y, part, height, value > 0f ? plus : minus);
            Fill(x + width / 2f - 1f, y, 2f, height, ShellColors.Muted);
        }

        public const float FlagRatio = 86f / 120f;

        public void Flag(EmpireWorld w, Realm realm, float x, float y, float width, Action action = null)
        {
            float height = width * FlagRatio;
            Picture(ShellArt.Flag(w, realm), x, y, width, height);
            if (realm != null) Hit(x, y, width, height, action, realm.Name);
        }

        // 头像框；没有人的画空框，已故的压暗
        public void Avatar(EmpireWorld w, Person person, float x, float y, float size)
        {
            var frame = Sub(x, y, size, size).Style(ShellStyle.Slot);
            if (person == null) { frame.Icon("crown", size * .2f, size * .2f, size * .6f, true); return; }
            var head = frame.Picture(ShellArt.Portrait(w, person), 2f, 2f, size - 4f, size - 4f);
            if (!person.Alive) head.style.unityBackgroundImageTintColor = new Color(.5f, .5f, .52f, 1f);
        }

        // ───────── 点与悬停 ─────────
        // 一块透明的可点区；action 为空时只管悬停
        public VisualElement Hit(float x, float y, float width, float height, Action action, string title = null, string body = null)
        {
            if (action == null && string.IsNullOrEmpty(title)) return null;
            var e = new VisualElement();
            Place(e, x, y, width, height);
            if (action != null)
            {
                e.AddToClassList("ec-click");
                e.AddToClassList("ec-shell-hit");
                e.AddManipulator(new Clickable(action));
            }
            ShellTip.Attach(e, title, body);
            Root.Add(e);
            return e;
        }

        public void Button(string text, float x, float y, float width, float height, Action action, bool quiet = false, bool enabled = true,
            string title = null, string body = null, float size = 16f)
        {
            var b = Sub(x, y, width, height).Style(!enabled ? ShellStyle.ButtonOff : quiet ? ShellStyle.ButtonQuiet : ShellStyle.Button);
            b.Text(text, 4f, 0f, width - 8f, height, !enabled ? ShellColors.Locked : quiet ? ShellColors.Hex(0xDDD6C4) : ShellColors.Hex(0xFFE9B8), size, TextAnchor.MiddleCenter);
            b.Hit(0f, 0f, width, height, enabled ? action : null, title ?? (body == null ? null : text), body);
        }

        // 小签一排，返回占的宽
        public float Chips(float x, float y, params (string text, bool on, Action action)[] chips)
        {
            float at = x;
            foreach (var (text, on, action) in chips)
            {
                float width = TextWidth(text, 15f) + 26f;
                var chip = Sub(at, y, width, 30f).Style(on ? ShellStyle.ChipOn : ShellStyle.Chip);
                chip.Text(text, 2f, 0f, width - 4f, 30f, on ? ShellColors.TabOn : ShellColors.Tab, 15f, TextAnchor.MiddleCenter);
                chip.Hit(0f, 0f, width, 30f, action);
                at += width + 5f;
            }
            return at - x - (chips.Length > 0 ? 5f : 0f);
        }

        // 只有图标的小签，返回占的宽
        public float IconChip(string icon, float x, float y, bool on, Action action, string tip)
        {
            const float width = 44f;
            var chip = Sub(x, y, width, 30f).Style(on ? ShellStyle.ChipOn : ShellStyle.Chip);
            chip.Icon(icon, 8f, 1f);
            chip.Hit(0f, 0f, width, 30f, action, tip);
            return width;
        }

        // 页首一行：左边小签、右边几个带图标的数；返回这一行的高(含下面的空)
        public float Head((string text, bool on, Action action)[] chips, params (string icon, string text, Color32 color, string tip)[] facts)
        {
            Chips(0f, 0f, chips ?? Array.Empty<(string, bool, Action)>());
            float right = W;
            for (int i = facts.Length - 1; i >= 0; i--)
            {
                var (icon, text, color, tip) = facts[i];
                float width = 31f + TextWidth(text) + 2f;
                right -= width;
                IconText(icon, text, right, 1f, color);
                if (!string.IsNullOrEmpty(tip)) Hit(right, 0f, width, 30f, null, tip);
                right -= 12f;
            }
            return 38f;
        }

        // ───────── 滚动 ─────────
        // 各滚动区滚到哪：窗口每秒重画，靠名字记住。没给名字的按「窗口/页/第几个」记
        static readonly Dictionary<string, float> scrolled = new Dictionary<string, float>();
        static string scope = ""; static int scopeCount;

        internal static void BeginScope(string name) { scope = name; scopeCount = 0; }
        internal static void ForgetScope(string name)
        {
            var gone = new List<string>();
            foreach (var key in scrolled.Keys) if (key.StartsWith(name, StringComparison.Ordinal)) gone.Add(key);
            foreach (var key in gone) scrolled.Remove(key);
        }

        // 滚动区：里面高 content，比框高才滚(右边让出 14 给滑条)；返回放内容的那块
        public Pane Scroll(float x, float y, float width, float height, float content, string keep = null)
        {
            string key = scope + "#" + (keep ?? (scopeCount++).ToString());
            var view = Sub(x, y, width, height);
            view.Root.style.overflow = Overflow.Hidden;
            view.Root.pickingMode = PickingMode.Position;
            bool more = content > height + 1f;
            var body = view.Sub(0f, 0f, more ? width - 14f : width, Mathf.Max(content, height));
            if (!more) return body;
            var track = view.Sub(width - 8f, 0f, 8f, height).Style(ShellStyle.Cell);
            float tall = Mathf.Max(24f, height * height / content), room = content - height, at;
            var handle = track.Sub(0f, 0f, 8f, tall).Style(ShellStyle.Slot);
            track.Root.pickingMode = PickingMode.Position;
            track.Root.AddToClassList("ec-click");
            void Go(float to)
            {
                at = Mathf.Clamp(to, 0f, room);
                scrolled[key] = at;
                body.Root.style.translate = new Translate(0f, -at);
                handle.Root.style.top = at / room * (height - tall);
            }
            at = 0f;
            Go(scrolled.TryGetValue(key, out float was) ? was : 0f);
            view.Root.RegisterCallback<WheelEvent>(e => { Go(at + e.delta.y * 18f); e.StopPropagation(); });
            int held = -1; float grab = 0f;
            track.Root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                float top = at / room * (height - tall), y0 = e.localPosition.y;
                grab = y0 >= top && y0 <= top + tall ? y0 - top : tall / 2f;
                held = e.pointerId; track.Root.CapturePointer(held);
                Go((y0 - grab) / Mathf.Max(1f, height - tall) * room);
                e.StopPropagation();
            });
            track.Root.RegisterCallback<PointerMoveEvent>(e => { if (held == e.pointerId) Go((e.localPosition.y - grab) / Mathf.Max(1f, height - tall) * room); });
            track.Root.RegisterCallback<PointerUpEvent>(e => { if (held != e.pointerId) return; held = -1; track.Root.ReleasePointer(e.pointerId); });
            track.Root.RegisterCallback<PointerCaptureOutEvent>(_ => held = -1);
            return body;
        }
    }

    // 外壳里的悬停提示：一张黑底小卡，标题金字，正文折行。UI Toolkit 在游戏里不显示 tooltip，所以自己画
    public static class ShellTip
    {
        static VisualElement card; static VisualElement owner;

        public static void Attach(VisualElement target, string title, string body)
        {
            if (target == null || string.IsNullOrEmpty(title) && string.IsNullOrEmpty(body)) return;
            target.RegisterCallback<PointerEnterEvent>(e => Show(target, title, body, e.position));
            Track(target);
        }

        // Reused map pins and live orders change without being detached. Read the
        // current text on entry instead of registering another handler every tick.
        internal static void Attach(VisualElement target, Func<(string title, string body)> read)
        {
            target.RegisterCallback<PointerEnterEvent>(e =>
            {
                var (title, body) = read();
                if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(body)) Show(target, title, body, e.position);
            });
            Track(target);
        }

        static void Track(VisualElement target)
        {
            target.RegisterCallback<PointerMoveEvent>(e => { if (owner == target) Move(e.position); });
            target.RegisterCallback<PointerLeaveEvent>(_ => Hide(target));
            // 窗口每秒重画，旧的被摘掉、指针下的新一块会马上接着显示
            target.RegisterCallback<DetachFromPanelEvent>(_ => { if (owner == target && card != null) card.schedule.Execute(() => Hide(target)).StartingIn(120); });
        }

        static void Show(VisualElement target, string title, string body, Vector2 at)
        {
            var root = target.panel?.visualTree;
            if (root == null) return;
            owner = target;
            card?.RemoveFromHierarchy();
            const float widest = 320f;
            float inner = Mathf.Min(widest, Mathf.Max(Pane.TextWidth(title, 16f), Pane.TextWidth(body, 14f)) + 2f);
            float head = string.IsNullOrEmpty(title) ? 0f : Pane.HeightOf(title, inner, 16f), rest = string.IsNullOrEmpty(body) ? 0f : Pane.HeightOf(body, inner, 14f);
            var pane = Pane.Create(root, 0f, 0f, inner + 24f, head + rest + 18f + (head > 0f && rest > 0f ? 6f : 0f)).Style(ShellStyle.CardOn);
            card = pane.Root;
            ShellFont.Apply(card);
            if (head > 0f) pane.Text(title, 12f, 9f, inner, head, ShellColors.Gold, 16f, TextAnchor.UpperLeft, true);
            if (rest > 0f) pane.Text(body, 12f, 9f + head + (head > 0f ? 6f : 0f), inner, rest, ShellColors.Text, 14f, TextAnchor.UpperLeft, true);
            size = new Vector2(pane.W, pane.H);
            Move(at);
        }

        static Vector2 size;

        static void Move(Vector2 at)
        {
            var root = card?.parent;
            if (root == null) return;
            float w = root.layout.width, h = root.layout.height;
            float x = at.x + 18f, y = at.y + 20f;
            if (x + size.x > w - 6f) x = at.x - size.x - 10f;
            if (y + size.y > h - 6f) y = at.y - size.y - 10f;
            card.style.left = Mathf.Max(4f, x); card.style.top = Mathf.Max(4f, y);
        }

        static void Hide(VisualElement target)
        {
            if (owner != target) return;
            owner = null;
            card?.RemoveFromHierarchy();
            card = null;
        }
    }
}
