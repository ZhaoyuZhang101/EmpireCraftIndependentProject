using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace EmpireCraft.UI
{
    // 左栏要画的东西：顶上一张身份卡(旗与君主，或名字居中的大头像 / 图标 / 两面旗)、目录、最底下的去处。
    // 数字照模组 Scripts/UI/Shell/RealmShell.cs
    public sealed class ShellRail
    {
        public sealed class Item
        {
            public string Id, Icon, Label, Count, Tip;
            public bool Alarm;
            public Action Open;     // 空的就翻到 Id 那一页
            public bool? On;        // 空的就看窗口停在哪一页
        }

        public const float Width = 150f, Height = 722f;
        const float FootHeight = 38f;

        public EmpireWorld World;
        public Color32 Nation = ShellArt.DefaultNation;
        public Texture2D Flag, Rival;
        public Person Person;
        public string Name, Line, Title, Facts, Icon;
        public bool Centered, Portrait, Vacant;
        public Action Open;
        public readonly List<Item> Items = new List<Item>();
        public readonly List<(string icon, string text, Action action, string tip)> Foot = new List<(string, string, Action, string)>();

        // 一国的左栏：旗、君主、在位
        public static ShellRail Of(EmpireWorld w, Realm r, string line, string facts, Action ruler = null)
        {
            var k = r.Ruler != null && r.Ruler.Alive ? r.Ruler : null;
            return new ShellRail
            {
                World = w, Nation = ShellArt.Nation(w, r), Flag = ShellArt.Flag(w, r), Person = k, Vacant = k == null,
                Name = k != null ? w.FullName(k) : "君位空悬", Line = line, Title = r.Name, Facts = facts, Open = ruler
            };
        }

        // 名字居中、一个大图标的左栏
        public static ShellRail Of(string icon, string name, string line) => new ShellRail { Centered = true, Icon = icon, Name = name, Line = line };

        public ShellRail Nav(string id, string icon, string label, string count = null, bool alarm = false, Action open = null, bool? on = null, string tip = null)
        {
            Items.Add(new Item { Id = id, Icon = icon, Label = label, Count = count, Alarm = alarm, Open = open, On = on, Tip = tip });
            return this;
        }

        internal void Draw(Pane rail, string current, Action<string> go)
        {
            float identity = Centered ? DrawCentered(rail) : DrawRuler(rail);
            float foot = Foot.Count * (FootHeight + 6f), top = identity + 8f, height = Height - top - foot - (foot > 0f ? 2f : 0f), room = height - 18f;
            if (foot > 0f) DrawFoot(rail, Height - foot + 6f);
            if (Items.Count == 0) return;
            var card = rail.Sub(0f, top, Width, height).Style(ShellStyle.Card);
            float step = Mathf.Max(30f, Mathf.Min(38f, room / Items.Count));
            var list = card.Scroll(9f, 9f, Width - 18f, room, step * Items.Count, "nav");
            for (int i = 0; i < Items.Count; i++)
            {
                var item = Items[i];
                bool on = item.On ?? item.Open == null && item.Id == current;
                var line = list.Sub(0f, i * step, list.W, Mathf.Min(34f, step));
                line.Root.name = "ecNav_" + item.Id;
                if (on) { line.Style(ShellStyle.NavOn, Nation); line.Root.AddToClassList("ec-nav-on"); }
                line.Icon(item.Icon, 4f, (line.H - 28f) / 2f);
                float count = string.IsNullOrEmpty(item.Count) ? 0f : Pane.TextWidth(item.Count, 13f) + (item.Alarm ? 10f : 4f);
                line.Text(item.Label, 39f, 0f, line.W - 42f - count, line.H, on ? ShellColors.Cream : ShellColors.Text);
                if (count > 0f && item.Alarm)
                {
                    var alarm = line.Sub(line.W - count - 4f, (line.H - 20f) / 2f, count, 20f);
                    alarm.Fill(0f, 0f, count, 20f, ShellColors.Hex(0x96281E));
                    alarm.Text(item.Count, 0f, 0f, count, 20f, ShellColors.Cream, 13f, TextAnchor.MiddleCenter);
                }
                else if (count > 0f) line.Text(item.Count, line.W - count - 2f, 0f, count, line.H, on ? ShellColors.Cream : ShellColors.Muted, 13f, TextAnchor.MiddleRight);
                line.Hit(0f, 0f, line.W, line.H, item.Open ?? (() => go(item.Id)), string.IsNullOrEmpty(item.Tip) ? null : item.Label, item.Tip);
            }
        }

        float DrawRuler(Pane rail)
        {
            const float flagWidth = 118f, flagHeight = flagWidth * Pane.FlagRatio, tall = 9f + flagHeight + 8f + 44f + 9f;
            var card = rail.Sub(0f, 0f, Width, tall).Style(ShellStyle.Card);
            card.Picture(Flag, (Width - flagWidth) / 2f, 9f, flagWidth, flagHeight);
            card.Hit(8f, 8f, Width - 16f, flagHeight + 4f, null, Title, Facts);
            float row = 9f + flagHeight + 8f;
            card.Avatar(World, Person, 11f, row, 44f);
            card.Text(Name, 62f, row + 1f, Width - 70f, 21f, Vacant ? ShellColors.Orange : ShellColors.Gold, 14f);
            card.Text(Line, 62f, row + 22f, Width - 70f, 21f, ShellColors.Muted, 14f);
            if (Open != null) card.Hit(8f, row, Width - 16f, 44f, Open, Name, Line);
            return tall;
        }

        // 名字居中的抬头
        float DrawCentered(Pane rail)
        {
            float picture = Rival ? 46f : Portrait ? 92f : Icon != null ? 76f : 86f;
            float lineHeight = Pane.TextWidth(Line ?? "", 14f) > Width - 16f ? 38f : 20f, tall = 10f + picture + 8f + 24f + lineHeight + 8f;
            var card = rail.Sub(0f, 0f, Width, tall).Style(ShellStyle.Card);
            if (Rival)
            {
                card.Picture(Flag, 8f, 14f, 54f, 39f);
                card.Icon("swords", Width / 2f - 14f, 19f);
                card.Picture(Rival, Width - 62f, 14f, 54f, 39f);
            }
            else if (Portrait) card.Avatar(World, Person, (Width - picture) / 2f, 10f, picture);
            else if (Icon != null) card.Icon(Icon, (Width - picture) / 2f, 10f, picture);
            else card.Picture(Flag, 15f, 10f, 120f, picture);
            float top = 10f + picture + 8f;
            card.Text(Name, 6f, top, Width - 12f, 24f, Vacant ? ShellColors.Orange : ShellColors.Gold, 18f, TextAnchor.MiddleCenter);
            card.Text(Line, 6f, top + 24f, Width - 12f, lineHeight, ShellColors.Muted, 14f, TextAnchor.UpperCenter, lineHeight > 20f);
            card.Hit(6f, 6f, Width - 12f, tall - 12f, Open, Title ?? (Facts == null ? null : Name), Facts);
            return tall;
        }

        void DrawFoot(Pane rail, float top)
        {
            foreach (var (icon, text, action, tip) in Foot)
            {
                var row = rail.Sub(0f, top, Width, FootHeight).Style(ShellStyle.Card);
                float at = 10f;
                if (icon != null) { row.Icon(icon, at + 2f, 5f); at += 38f; }
                row.Text(text, at, 0f, Width - at - 8f, FootHeight, ShellColors.Text, 15f, icon == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
                row.Hit(0f, 0f, Width, FootHeight, action, tip == null ? null : text, tip);
                top += FootHeight + 6f;
            }
        }
    }
}
