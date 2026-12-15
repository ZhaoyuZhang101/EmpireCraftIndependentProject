using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 外壳配色，照模组 Scripts/UI/Shell/ShellPaint.cs 一字不差
    public static class ShellColors
    {
        public static readonly Color32 Text = Hex(0xE6E0D0), Muted = Hex(0x8D9690), Gold = Hex(0xE8BC55), Green = Hex(0x7DB86A), Red = Hex(0xD0604C),
            Orange = Hex(0xD9934A), Purple = Hex(0xB79AC9), Cyan = Hex(0x8FB8BC), Cream = Hex(0xFFEFC4), Tab = Hex(0xA9AFA2), TabOn = Hex(0xF0CC70),
            Locked = Hex(0x626860);

        public static readonly Color32 Body = Hex(0x262921), Edge = Hex(0x0F0D0A), Trim = Hex(0x7A6132), Brass = Hex(0xB99A58), Card = Hex(0x2F332A),
            CardEdge = Hex(0x121310), CardRing = Hex(0x4D5243), RingOn = Hex(0xB08A3E), Rule = Hex(0x454A3B), Cell = Hex(0x1D1F19), CellEdge = Hex(0x151612),
            CellOn = Hex(0x2A2516), Trough = Hex(0x12130F), Chip = Hex(0x1B1D17), Slot = Hex(0x17140F);

        // 赞成、中立、反对、空格
        public static readonly Color32 For = Hex(0x5F8F50), Neutral = Hex(0x5C6157), Against = Hex(0xA5432F), Blank = Hex(0x3A3D33);

        public static Color32 Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public static Color32 Shade(Color32 c, float scale) => new Color32((byte)Mathf.Clamp(c.r * scale, 0f, 255f),
            (byte)Mathf.Clamp(c.g * scale, 0f, 255f), (byte)Mathf.Clamp(c.b * scale, 0f, 255f), c.a);

        public static Color32 Alpha(Color32 c, float alpha) => new Color32(c.r, c.g, c.b, (byte)(alpha * 255f));

        // 旧部件的色调字母(g 绿 r 红 c 青 y 金 o 橙 m 灰)换成外壳的颜色
        public static Color32 Tone(string tone)
        {
            switch (tone)
            {
                case "g": return Green;
                case "r": return Red;
                case "c": return Cyan;
                case "y": return Gold;
                case "o": return Orange;
                case "m": return Muted;
                default: return Text;
            }
        }
    }

    public enum ShellStyle
    {
        None, Window, Header, Card, CardOn, Cell, CellOn, Button, ButtonQuiet, ButtonOff, Chip, ChipOn, Slot, NavOn
    }

    // 一块面板的底：先画铺满的底(Style)，再按次序画登记的矩形。不用贴图，边线永远是整像素
    public sealed class ShellPaint
    {
        struct Piece
        {
            public Rect Area;
            public Color32 From, To;
            public bool Across;     // 渐变从左往右，否则从上往下
        }

        // 一道边线的粗细
        const float Line = 2f;

        readonly VisualElement target;
        readonly List<Piece> pieces = new List<Piece>();
        static readonly List<Vertex> verts = new List<Vertex>();
        static readonly List<ushort> indices = new List<ushort>();
        ShellStyle style;
        Color32 nation = ShellArt.DefaultNation;

        public ShellPaint(VisualElement target, ShellStyle style = ShellStyle.None)
        {
            this.target = target;
            this.style = style;
            target.generateVisualContent += Draw;
        }

        public ShellStyle Style { get => style; set { if (style == value) return; style = value; target.MarkDirtyRepaint(); } }
        public Color32 Nation { set { nation = value; target.MarkDirtyRepaint(); } }

        public void Add(Rect area, Color32 color) => Add(area, color, color, false);

        public void Add(Rect area, Color32 from, Color32 to, bool across)
        {
            if (area.width <= 0f || area.height <= 0f) return;
            pieces.Add(new Piece { Area = area, From = from, To = to, Across = across });
            target.MarkDirtyRepaint();
        }

        public void Clear() { pieces.Clear(); target.MarkDirtyRepaint(); }

        void Draw(MeshGenerationContext ctx)
        {
            // 底铺满边框盒；带内边距、边框的旧部件也从外缘画起
            var content = target.contentRect;
            var rect = new Rect(0f, 0f, target.layout.width, target.layout.height);
            if (float.IsNaN(content.width) || rect.width <= 0f || rect.height <= 0f) return;
            verts.Clear(); indices.Clear();
            Back(rect);
            foreach (var p in pieces)
            {
                // 一次最多六万多个顶点
                if (verts.Count > 60000) Flush(ctx);
                Quad(p.Area, p.From, p.To, p.Across);
            }
            Flush(ctx);
        }

        static void Flush(MeshGenerationContext ctx)
        {
            if (verts.Count == 0) return;
            var mesh = ctx.Allocate(verts.Count, indices.Count);
            foreach (var v in verts) mesh.SetNextVertex(v);
            foreach (var i in indices) mesh.SetNextIndex(i);
            verts.Clear(); indices.Clear();
        }

        void Back(Rect rect)
        {
            switch (style)
            {
                case ShellStyle.Window: Nest(rect, (ShellColors.Edge, 2f), (ShellColors.Trim, 1f), (ShellColors.Body, 0f)); break;
                case ShellStyle.Header:
                    Nest(rect, (ShellColors.Edge, 1f), (ShellColors.Brass, 1f), (nation, 0f));
                    Lattice(Inset(rect, 2f * Line));
                    break;
                case ShellStyle.Card: Nest(rect, (ShellColors.CardEdge, 1f), (ShellColors.CardRing, 1f), (ShellColors.Card, 0f)); break;
                case ShellStyle.CardOn: Nest(rect, (ShellColors.CardEdge, 1f), (ShellColors.RingOn, 1f), (ShellColors.Card, 0f)); break;
                case ShellStyle.Cell: Nest(rect, (ShellColors.CellEdge, 1f), (ShellColors.Cell, 0f)); break;
                case ShellStyle.CellOn: Nest(rect, (ShellColors.RingOn, 1f), (ShellColors.CellOn, 0f)); break;
                case ShellStyle.Chip: Nest(rect, (ShellColors.CardRing, 1f), (ShellColors.Chip, 0f)); break;
                case ShellStyle.ChipOn: Nest(rect, (ShellColors.RingOn, 1f), (ShellColors.Chip, 0f)); break;
                case ShellStyle.Slot: Nest(rect, (ShellColors.Trim, 1f), (ShellColors.Slot, 0f)); break;
                case ShellStyle.NavOn: Nest(rect, (ShellColors.Brass, 1f), (nation, 0f)); break;
                case ShellStyle.Button: Raised(rect, ShellColors.Hex(0x7A2C20), ShellColors.Hex(0xA04A38), ShellColors.Hex(0x521A11)); break;
                case ShellStyle.ButtonQuiet: Raised(rect, ShellColors.Hex(0x45433A), ShellColors.Hex(0x605D50), ShellColors.Hex(0x2D2B25)); break;
                case ShellStyle.ButtonOff: Raised(rect, ShellColors.Hex(0x2B2C26), ShellColors.Hex(0x383A32), ShellColors.Hex(0x20211C)); break;
            }
        }

        static Rect Inset(Rect r, float by) => new Rect(r.x + by, r.y + by, Mathf.Max(0f, r.width - 2f * by), Mathf.Max(0f, r.height - 2f * by));

        static void Nest(Rect rect, params (Color32 color, float lines)[] layers)
        {
            foreach (var (color, lines) in layers) { Quad(rect, color, color, false); rect = Inset(rect, lines * Line); }
        }

        static void Raised(Rect rect, Color32 fill, Color32 light, Color32 dark)
        {
            Nest(rect, (ShellColors.Hex(0x120C08), 1f), (fill, 0f));
            var inner = Inset(rect, Line);
            Quad(new Rect(inner.x, inner.y, inner.width, Line), light, light, false);
            Quad(new Rect(inner.x, inner.yMax - Line, inner.width, Line), dark, dark, false);
        }

        // 国旗色标题条上的菱格暗纹：两组斜线，裁在条内
        static void Lattice(Rect rect)
        {
            var dark = new Color32(0, 0, 0, 43);
            const float step = 12f * 1.4142f, thick = 2f * 1.4142f;
            for (float x = rect.xMin - rect.height; x < rect.xMax; x += step) { Slant(rect, x, thick, dark, false); Slant(rect, x, thick, dark, true); }
        }

        static void Slant(Rect rect, float x, float thick, Color32 color, bool mirrored)
        {
            float from = Mathf.Max(rect.xMin, x), to = Mathf.Min(rect.xMax - thick, x + rect.height);
            if (to <= from) return;
            float y0 = rect.yMin + from - x, y1 = rect.yMin + to - x;
            if (mirrored) { y0 = rect.yMax - (from - x); y1 = rect.yMax - (to - x); }
            if (mirrored) Four(from, y0, to, y1, to + thick, y1, from + thick, y0, color, color, color, color);
            else Four(from, y0, from + thick, y0, to + thick, y1, to, y1, color, color, color, color);
        }

        static void Quad(Rect r, Color32 from, Color32 to, bool across)
        {
            if (r.width <= 0f || r.height <= 0f) return;
            Four(r.xMin, r.yMin, r.xMax, r.yMin, r.xMax, r.yMax, r.xMin, r.yMax, from, across ? to : from, to, across ? from : to);
        }

        // 顺时针四点(y 向下)
        static void Four(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy, Color32 a, Color32 b, Color32 c, Color32 d)
        {
            int at = verts.Count;
            Point(ax, ay, a); Point(bx, by, b); Point(cx, cy, c); Point(dx, dy, d);
            indices.Add((ushort)at); indices.Add((ushort)(at + 1)); indices.Add((ushort)(at + 2));
            indices.Add((ushort)at); indices.Add((ushort)(at + 2)); indices.Add((ushort)(at + 3));
        }

        static void Point(float x, float y, Color32 color) => verts.Add(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = color });
    }
}
