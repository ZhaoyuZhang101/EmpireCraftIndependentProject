using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 还没按像素重排的旧页(Arc.* 部件)穿上外壳：按类名给每块换底、换字色。
    // 写的是内联样式，所以不管 HUD 选了哪套主题，窗口里都是同一个样子
    public static class ShellSkin
    {
        static readonly ConditionalWeakTable<VisualElement, ShellPaint> paints = new ConditionalWeakTable<VisualElement, ShellPaint>();

        public static void Apply(VisualElement root)
        {
            // 自己画好的(像素横条、谱系树、疆域图)不动
            if (root.ClassListContains("ec-raw") || root.ClassListContains("ec-wmap")) return;
            Dress(root);
            foreach (var child in root.Children()) Apply(child);
        }

        public static void Frame(VisualElement e, ShellStyle style)
        {
            if (!paints.TryGetValue(e, out var paint)) paints.Add(e, paint = new ShellPaint(e));
            paint.Style = style;
            var s = e.style;
            s.backgroundImage = new StyleBackground(StyleKeyword.None);
            s.backgroundColor = Color.clear;
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 0f;
        }

        static void Fill(VisualElement e, Color32 color)
        {
            e.style.backgroundImage = new StyleBackground(StyleKeyword.None);
            e.style.backgroundColor = (Color)color;
        }

        static void Ink(VisualElement e, Color32 color) => e.style.color = (Color)color;

        static void Pad(VisualElement e, float x, float y)
        {
            e.style.paddingLeft = e.style.paddingRight = x;
            e.style.paddingTop = e.style.paddingBottom = y;
        }

        static void Dress(VisualElement e)
        {
            bool on = e.ClassListContains("ec-on") || e.ClassListContains("ec-sel") || e.ClassListContains("ec-active");
            if (e is Label label) { Letter(label); if (!e.ClassListContains("ec-badge") && !e.ClassListContains("ec-arc-tag")) return; }

            if (e.ClassListContains("ec-pbtn") || e.ClassListContains("ec-btn"))
            {
                bool off = e.ClassListContains("ec-pb-off") || e.ClassListContains("ec-off"), strong = on || e.ClassListContains("ec-pb-gold") || e.ClassListContains("ec-pb-red");
                Frame(e, off ? ShellStyle.ButtonOff : strong ? ShellStyle.Button : ShellStyle.ButtonQuiet);
            }
            else if (e.ClassListContains("ec-arc-chip") || e.ClassListContains("ec-chip") || e.ClassListContains("ec-lockchip") || e.ClassListContains("ec-itile"))
                Frame(e, on ? ShellStyle.ChipOn : ShellStyle.Chip);
            else if (e.ClassListContains("ec-arc-mi")) { if (on) Frame(e, ShellStyle.CellOn); else Frame(e, ShellStyle.None); }
            else if (e.ClassListContains("ec-kpi") || e.ClassListContains("ec-stile") || e.ClassListContains("ec-arc-stats") || e.ClassListContains("ec-arc-tile"))
                Frame(e, on ? ShellStyle.CellOn : ShellStyle.Cell);
            else if (e.ClassListContains("ec-card") || e.ClassListContains("ec-arc-card")) { Frame(e, on ? ShellStyle.CardOn : ShellStyle.Card); Pad(e, 11f, 9f); }
            else if (e.ClassListContains("ec-list")) { Frame(e, ShellStyle.Cell); Pad(e, 6f, 4f); }
            else if (e.ClassListContains("ec-li") || e.ClassListContains("ec-row") || e.ClassListContains("ec-arc-line"))
            {
                Fill(e, e.ClassListContains("ec-alt") ? ShellColors.Alpha(ShellColors.Card, .5f) : new Color32(0, 0, 0, 0));
                e.style.borderBottomWidth = 0f;
            }
            else if (e.ClassListContains("ec-ptrack") || e.ClassListContains("ec-arc-track") || e.ClassListContains("ec-share")) { Frame(e, ShellStyle.None); Fill(e, ShellColors.Trough); }
            else if (e.ClassListContains("ec-theme-card")) Frame(e, on ? ShellStyle.CellOn : ShellStyle.Cell);
            else if (e.ClassListContains("ec-medal") || e.ClassListContains("ec-arc-ava") || e.ClassListContains("ec-mappick")) Frame(e, ShellStyle.Slot);
            else if (e.ClassListContains("ec-banner") || e.ClassListContains("ec-arc-group") || e.ClassListContains("ec-wiki-era-hd")) { Frame(e, ShellStyle.CellOn); }
            else if (e.ClassListContains("ec-toast"))
            {
                Frame(e, ShellStyle.CellOn);
                e.style.unityBackgroundImageTintColor = Color.white;
            }
            else if (e.ClassListContains("ec-badge") || e.ClassListContains("ec-arc-tag"))
            {
                // 这两个自己就是字：后画的底会盖住字，所以只用底色和边
                Fill(e, ShellColors.Chip);
                var s = e.style;
                s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 1f;
                s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = (Color)ShellColors.CardRing;
            }
            else if (e.ClassListContains("ec-ch")) { e.style.borderBottomWidth = 2f; e.style.borderBottomColor = (Color)ShellColors.Rule; e.style.paddingBottom = 5f; e.style.marginBottom = 7f; }
            else if (e.ClassListContains("ec-lead")) { e.style.backgroundImage = new StyleBackground(StyleKeyword.None); Fill(e, e.parent != null && e.parent.ClassListContains("ec-ch") ? new Color32(0, 0, 0, 0) : ShellColors.Rule); e.style.height = 2f; }
            else if (e.ClassListContains("ec-savename")) e.AddToClassList("ec-shell-input");
        }

        // 字色与字号：色调类优先，其次按它是标题、数还是小注
        static void Letter(Label l)
        {
            l.style.textShadow = new TextShadow();
            l.style.unityFontStyleAndWeight = FontStyle.Normal;
            // 史馆正文与输入控件的字色字号写在 EmpireShell.uss
            if (l.ClassListContains("unity-base-field__label") || l.ClassListContains("unity-text-element--inner-input-field-component")) return;
            foreach (var c in l.GetClasses()) if (c.StartsWith("ec-wiki-", System.StringComparison.Ordinal)) return;
            foreach (char tone in "grcyom")
                if (l.ClassListContains("ec-t-" + tone)) { Ink(l, ShellColors.Tone(tone.ToString())); Size(l); return; }
            var p = l.parent;
            if (p != null && (p.ClassListContains("ec-pbtn") || p.ClassListContains("ec-btn")))
                Ink(l, p.ClassListContains("ec-pb-off") || p.ClassListContains("ec-off") ? ShellColors.Locked
                    : p.ClassListContains("ec-pb-gold") || p.ClassListContains("ec-pb-red") ? ShellColors.Hex(0xFFE9B8) : ShellColors.Hex(0xDDD6C4));
            else if (p != null && (p.ClassListContains("ec-arc-chip") || p.ClassListContains("ec-chip")))
                Ink(l, p.ClassListContains("ec-on") || p.ClassListContains("ec-sel") ? ShellColors.TabOn : ShellColors.Tab);
            else if (Any(l, "ec-ch-title", "ec-phead-t", "ec-hd-title", "ec-arc-role", "ec-arc-year", "ec-banner-t")) Ink(l, ShellColors.Gold);
            else if (Any(l, "ec-ch-note", "ec-phead-q", "ec-hint", "ec-kpi-l", "ec-stile-l", "ec-arc-pnote", "ec-arc-ev-m", "ec-row-key", "ec-arc-stat-l", "ec-opt-n", "ec-empty", "ec-hd-note", "ec-verdict", "ec-banner-n", "ec-lockrow-l"))
                Ink(l, ShellColors.Muted);
            else if (!l.ClassListContains("ec-mappick-label") && !l.ClassListContains("ec-pflag-t")) Ink(l, ShellColors.Text);
            Size(l);
        }

        static void Size(Label l)
        {
            if (l.ClassListContains("ec-mappick-label") || l.ClassListContains("ec-pflag-t")) return;
            l.style.fontSize = Any(l, "ec-kpi-n") ? 18f : Any(l, "ec-phead-t", "ec-hd-title") ? 20f : Any(l, "ec-ch-title", "ec-banner-t") ? 16f
                : Any(l, "ec-kpi-l", "ec-hint", "ec-badge", "ec-arc-tag", "ec-ch-note", "ec-arc-pnote", "ec-opt-n") ? 13f : 15f;
        }

        static bool Any(VisualElement e, params string[] classes)
        {
            foreach (var c in classes) if (e.ClassListContains(c)) return true;
            return false;
        }
    }
}
