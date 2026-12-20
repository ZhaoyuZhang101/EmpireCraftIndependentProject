using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 面板上的成套小件(坐标同 Pane)，数字照模组 Scripts/UI/Shell/PaneParts.cs 与 SceneParts.cs：
    // 输入框、翻页、开关、加减、走势图、数字格、读数行、图标格、人物行、纪事、大像卡
    public static class PaneParts
    {
        // 输入框：回车或离开时交给 commit；没填时显示 hint
        public static TextField Input(this Pane pane, float x, float y, float width, float height, string value, string hint, Action<string> commit, int limit = 24)
        {
            var box = pane.Sub(x, y, width, height).Style(ShellStyle.Slot);
            var field = new TextField { maxLength = limit };
            field.AddToClassList("ec-shell-input");
            field.SetValueWithoutNotify(value ?? "");
            Label ghost = null;
            if (!string.IsNullOrEmpty(hint))
            {
                ghost = box.Text(hint, 10f, 0f, width - 20f, height, ShellColors.Locked, 14f);
                ghost.pickingMode = PickingMode.Ignore;
                ghost.visible = string.IsNullOrEmpty(value);
            }
            box.Put(field, 6f, 2f, width - 12f, height - 4f);
            field.RegisterValueChangedCallback(e => { if (ghost != null) ghost.visible = string.IsNullOrEmpty(e.newValue); });
            string sent = value ?? "";
            void Send() { if (field.value == sent) return; sent = field.value; commit(sent); }
            field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) field.schedule.Execute(() => { field.Blur(); Send(); }); }, TrickleDown.TrickleDown);
            // 打字时的按键不能漏给地图快捷键
            field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode != KeyCode.Escape) e.StopPropagation(); });
            field.RegisterCallback<FocusOutEvent>(_ => Send());
            return field;
        }

        public static void Search(this Pane pane, float x, float y, float width, string value, string hint, Action<string> commit) =>
            pane.Input(x, y, width, 30f, value, hint, text => commit((text ?? "").Trim()));

        // 翻页「‹ 1 / 3 ›」，右缘对齐 right；返回占的宽。只有一页不画
        public static float Pager(this Pane pane, float right, float y, int page, int pages, Action<int> turn)
        {
            if (pages <= 1) return 0f;
            string text = (page + 1) + " / " + pages;
            float middle = Pane.TextWidth(text, 14f) + 12f, width = 52f + middle;
            pane.Square(right - width, y, "‹", page > 0 ? () => turn(page - 1) : (Action)null);
            pane.Text(text, right - width + 26f, y, middle, 26f, ShellColors.Muted, 14f, TextAnchor.MiddleCenter);
            pane.Square(right - 26f, y, "›", page < pages - 1 ? () => turn(page + 1) : (Action)null);
            return width;
        }

        // 26 见方的小钮；action 为空是灰的
        public static void Square(this Pane pane, float x, float y, string mark, Action action, string tip = null)
        {
            var b = pane.Sub(x, y, 26f, 26f).Style(action != null ? ShellStyle.ChipOn : ShellStyle.Chip);
            b.Text(mark, 0f, 0f, 26f, 26f, action != null ? ShellColors.TabOn : ShellColors.Locked, 16f, TextAnchor.MiddleCenter);
            b.Hit(0f, 0f, 26f, 26f, action, tip);
        }

        public static void Toggle(this Pane pane, float x, float y, bool on, Action action, string title = null, string body = null)
        {
            var box = pane.Sub(x, y, 44f, 22f).Style(ShellStyle.Cell);
            box.Fill(2f, 2f, 40f, 18f, on ? ShellColors.Hex(0x3F6335) : ShellColors.Trough);
            box.Fill(on ? 24f : 2f, 2f, 18f, 18f, on ? ShellColors.Hex(0xB9D9A6) : ShellColors.Hex(0x6B7068));
            box.Hit(0f, 0f, 44f, 22f, action, title, body);
        }

        // 「− 12% ＋」，宽 width
        public static void Stepper(this Pane pane, float x, float y, float width, string value, Action less, Action more, string tip = null)
        {
            pane.Square(x, y, "−", less, tip);
            pane.Text(value, x + 28f, y, width - 56f, 26f, ShellColors.Text, 15f, TextAnchor.MiddleCenter);
            pane.Square(x + width - 26f, y, "+", more, tip);
        }

        // 走势图：竖条拼成的面，值越高越高；至少两个点。floor 为真从 0 起，否则从最低处起
        public static void Curve(this Pane pane, float x, float y, float width, float height, IReadOnlyList<float> values, Color32 color, bool floor = true)
        {
            var area = pane.Sub(x, y, width, height);
            for (float line = 0f; line < height; line += Mathf.Max(16f, height / 4f))
                for (float at = 0f; at < width; at += 16f) area.Fill(at, line, Mathf.Min(8f, width - at), 2f, ShellColors.Alpha(ShellColors.Rule, .6f));
            area.Fill(0f, height - 2f, width, 2f, ShellColors.Rule);
            if (values == null || values.Count < 2) return;
            float low = float.MaxValue, high = float.MinValue;
            foreach (float v in values) { low = Mathf.Min(low, v); high = Mathf.Max(high, v); }
            if (floor) low = Mathf.Min(0f, low);
            float span = Mathf.Max(.0001f, high - low), step = Mathf.Max(4f, Mathf.Round(width / 220f) * 2f);
            for (float at = 0f; at < width; at += step)
            {
                float spot = Mathf.Clamp01((at + step / 2f) / width) * (values.Count - 1);
                int left = Mathf.Min((int)spot, values.Count - 2);
                float value = Mathf.Lerp(values[left], values[left + 1], spot - left);
                float tall = Mathf.Max(2f, Mathf.Round((value - low) / span * (height - 6f) / 2f) * 2f), wide = Mathf.Min(step, width - at);
                area.Fade(at, height - tall, wide, tall, color, ShellColors.Shade(color, .4f), false);
                area.Fill(at, height - tall, wide, 2f, ShellColors.Shade(color, 1.5f));
            }
        }

        // 数字格：图标、小字名目、大字数
        public static void Stat(this Pane pane, float x, float y, float width, float height, string icon, string label, string value, Color32? color = null,
            string tip = null, Action action = null)
        {
            var cell = pane.Cell(x, y, width, height);
            cell.Icon(icon, 8f, (height - 28f) / 2f);
            if (height >= 42f)
            {
                float top = (height - 40f) / 2f;
                cell.Text(label, 42f, top, width - 48f, 18f, ShellColors.Muted, 13f);
                cell.Text(value, 42f, top + 17f, width - 48f, 24f, color ?? ShellColors.Text, 18f);
            }
            else
            {
                float wide = Mathf.Min(width * .6f, Pane.TextWidth(value) + 4f);
                cell.Text(label, 42f, 0f, width - 52f - wide, height, ShellColors.Muted, 14f);
                cell.Text(value, width - wide - 8f, 0f, wide, height, color ?? ShellColors.Text, 16f, TextAnchor.MiddleRight);
            }
            if (tip != null || action != null) cell.Hit(0f, 0f, width, height, action, label, tip);
        }

        // 读数行(高 28)：图标、名目、条、数
        public static void Meter(this Pane pane, float x, float y, float width, string icon, string label, float share, Color32 color, string value,
            float labelWidth = 60f, float valueWidth = 44f, string tip = null, Action action = null)
        {
            float at = x;
            if (icon != null) { pane.Icon(icon, at, y); at += 33f; }
            pane.Text(label, at, y, labelWidth, 28f, ShellColors.Text, 15f);
            at += labelWidth + 6f;
            pane.Bar(at, y + 9f, x + width - valueWidth - 6f - at, 10f, (share, color));
            pane.Text(value, x + width - valueWidth, y, valueWidth, 28f, ShellColors.Text, 15f, TextAnchor.MiddleRight);
            if (tip != null || action != null) pane.Hit(x, y, width, 28f, action, label, tip);
        }

        // 一行「图标 名目 …… 数」(高 28)
        public static void Line(this Pane pane, float x, float y, float width, string icon, string label, string value, Color32? color = null, string tip = null, Action action = null)
        {
            float at = x;
            if (icon != null) { pane.Icon(icon, at, y); at += 33f; }
            float wide = string.IsNullOrEmpty(value) ? 0f : Mathf.Min(width * .62f, Pane.TextWidth(value, 15f) + 4f);
            pane.Text(label, at, y, x + width - at - wide - 6f, 28f, ShellColors.Text, 15f);
            if (wide > 0f) pane.Text(value, x + width - wide, y, wide, 28f, color ?? ShellColors.Text, 15f, TextAnchor.MiddleRight);
            if (tip != null || action != null) pane.Hit(x, y, width, 28f, action, label, tip);
        }

        // 图标格：图标居中、名字、一行小字；灰掉的照样能悬停看缘由
        public static void Tile(this Pane pane, float x, float y, float width, float height, string icon, string title, string line = null, Color32? lineColor = null,
            bool on = false, bool enabled = true, Action action = null, string body = null, float iconSize = 0f)
        {
            var cell = pane.Cell(x, y, width, height, on);
            bool second = !string.IsNullOrEmpty(line);
            float size = iconSize > 0f ? iconSize : height >= 96f ? 56f : 28f, text = second ? 40f : 22f;
            float top = Mathf.Max(4f, (height - size - text - 2f) / 2f);
            cell.Icon(icon, (width - size) / 2f, top, size, !enabled);
            cell.Text(title, 4f, top + size + 2f, width - 8f, 20f, !enabled ? ShellColors.Locked : on ? ShellColors.Gold : ShellColors.Text, 15f, TextAnchor.MiddleCenter);
            if (second) cell.Text(line, 4f, top + size + 22f, width - 8f, 18f, lineColor ?? ShellColors.Muted, 13f, TextAnchor.MiddleCenter);
            cell.Hit(0f, 0f, width, height, enabled ? action : null, title, body);
        }

        // 人物行：头像、名字、一两行小字(官职金、其余灰)
        public static Pane Person(this Pane pane, EmpireWorld w, float x, float y, float width, float height, Person person, string name, string post, string note = null,
            bool on = false, Action action = null, string tip = null)
        {
            var cell = pane.Cell(x, y, width, height, on);
            float size = Mathf.Min(64f, height - 12f), left = size + 18f, wide = width - left - 8f;
            cell.Avatar(w, person, 7f, (height - size) / 2f, size);
            int lines = 1 + (string.IsNullOrEmpty(post) ? 0 : 1) + (string.IsNullOrEmpty(note) ? 0 : 1);
            float top = (height - lines * 19f) / 2f;
            cell.Text(name, left, top, wide, 19f, person != null && !person.Alive ? ShellColors.Muted : ShellColors.Text);
            if (!string.IsNullOrEmpty(post)) cell.Text(post, left, top += 19f, wide, 19f, ShellColors.Gold, 14f);
            if (!string.IsNullOrEmpty(note)) cell.Text(note, left, top + 19f, wide, 19f, ShellColors.Muted, 13f);
            cell.Hit(0f, 0f, width, height, action, tip == null ? null : name, tip);
            return cell;
        }

        // 空页：正中一个灰图标一行字
        public static void Empty(this Pane pane, string icon, string text)
        {
            pane.Icon(icon, pane.W / 2f - 28f, pane.H / 2f - 46f, 56f, true);
            pane.Text(text, 0f, pane.H / 2f + 16f, pane.W, 28f, ShellColors.Muted, 16f, TextAnchor.MiddleCenter);
        }

        // 一列「图标 名目 …… 数」，超出就滚
        public static void Facts(this Pane card, IReadOnlyList<(string icon, string label, string value, Color32 color, string tip)> facts, int columns = 1)
        {
            const float row = 30f, gap = 18f;
            int lines = Mathf.CeilToInt(facts.Count / (float)columns);
            var list = card.Scroll(0f, 0f, card.W, card.H, lines * row);
            float width = (list.W - gap * (columns - 1)) / columns;
            for (int i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                float x = i / lines * (width + gap), y = i % lines * row;
                if (i % lines % 2 == 1) list.Fill(x - 4f, y, width + 8f, row, ShellColors.Alpha(ShellColors.Cell, .55f));
                list.Line(x, y + 1f, width, f.icon, f.label, f.value, f.color, f.tip);
            }
        }

        // 纪事：左边年份、右边折行的正文
        public static void Log(this Pane card, IReadOnlyList<(string when, string text, Color32 color, Action open)> lines, string none, float whenWidth = 76f)
        {
            if (lines.Count == 0) { card.Text(none, 0f, 0f, card.W, card.H, ShellColors.Muted, 15f, TextAnchor.MiddleCenter); return; }
            float width = card.W - 14f - whenWidth, total = 0f;
            var heights = new float[lines.Count];
            for (int i = 0; i < lines.Count; i++) total += heights[i] = Mathf.Max(26f, Pane.HeightOf(lines[i].text, width, 14f) + 6f);
            var list = card.Scroll(0f, 0f, card.W, card.H, total);
            float y = 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                var (when, text, color, open) = lines[i];
                if (i % 2 == 1) list.Fill(0f, y, list.W, heights[i], ShellColors.Alpha(ShellColors.Cell, .55f));
                list.Text(when, 4f, y + 2f, whenWidth - 8f, 22f, ShellColors.Muted, 13f);
                list.Paragraph(whenWidth, y + 3f, width, text, color, 14f);
                list.Hit(0f, y, list.W, heights[i], open);
                y += heights[i];
            }
        }

        // ───────── 场景小件 ─────────
        public static float Ring(this Pane pane, float x, float y, int radius, float value, string middle, Color32? color = null, float scale = 2f)
        {
            value = Mathf.Clamp01(value);
            return pane.Pie(new List<(float, Color32, string)> { (Mathf.Max(.001f, value), color ?? ShellColors.For, null), (Mathf.Max(.001f, 1f - value), ShellColors.Blank, null) },
                x, y, radius, Mathf.RoundToInt(radius * .62f), middle, scale);
        }

        public const float Banner = 144f;

        // 大像卡：方格底上是本人，下面名字与两行小字；返回整张卡与正文从哪里往下写
        public static (Pane card, float top) Hero(this Pane page, EmpireWorld w, float x, float y, float width, float height, Color32 ground, Person person,
            string name, string note, string role, string line, Action open = null, string icon = "crown")
        {
            var card = page.Sub(x, y, width, height).Style(ShellStyle.CardOn);
            float wide = width - 8f;
            var square = ShellColors.Shade(ground, .88f);
            card.Fill(4f, 4f, wide, Banner, ground);
            for (int row = 0; row * 12f < Banner; row++)
                for (float at = row % 2 * 12f; at < wide; at += 24f) card.Fill(4f + at, 4f + row * 12f, Mathf.Min(12f, wide - at), 12f, square);
            card.Fade(4f, 4f, wide, Banner, new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 160), false);
            if (person != null)
            {
                var stage = card.Sub(4f, 4f, wide, Banner);
                var head = stage.Picture(ShellArt.Portrait(w, person), wide / 2f - 68f, Banner - 136f, 136f, 136f);
                if (!person.Alive) head.style.unityBackgroundImageTintColor = new Color(.5f, .5f, .52f, 1f);
                stage.Hit(0f, 0f, wide, Banner, open);
            }
            else card.Icon(icon, width / 2f - 42f, 4f + (Banner - 84f) / 2f, 84f, true);
            float top = Banner + 10f, inner = width - 26f, noteWide = string.IsNullOrEmpty(note) ? 0f : Mathf.Min(inner * .5f, Pane.TextWidth(note, 14f) + 4f);
            card.Text(name, 13f, top, inner - noteWide - 6f, 28f, ShellColors.Text, 21f);
            if (noteWide > 0f) card.Text(note, 13f + inner - noteWide, top, noteWide, 28f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);
            top += 30f;
            if (!string.IsNullOrWhiteSpace(role)) { card.Text(role, 13f, top, inner, 22f, ShellColors.Gold); top += 23f; }
            if (!string.IsNullOrWhiteSpace(line)) { card.Text(line, 13f, top, inner, 20f, ShellColors.Muted, 14f); top += 21f; }
            return (card, top + 3f);
        }

        // 一排等宽的钮
        public static void Buttons(this Pane pane, float x, float y, float width, float height, params (string text, Action action, bool quiet, bool enabled, string tip)[] buttons)
        {
            float each = (width - 6f * (buttons.Length - 1)) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                var (text, action, quiet, enabled, tip) = buttons[i];
                pane.Button(text, x + i * (each + 6f), y, each, height, action, quiet, enabled, tip == null ? null : text, tip);
            }
        }
    }
}
