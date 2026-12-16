using System;
using System.Collections.Generic;
using System.Text;
using EmpireCraft.Core;
using EmpireCraft.Core.Flags;
using UnityEngine;

namespace EmpireCraft.UI
{
    // 外壳的图：模组导出的一套图标、灰掉的图标、像素饼图与表盘、国旗与国旗色、人像
    public static class ShellArt
    {
        public static readonly Color32 DefaultNation = new Color32(0x6B, 0x2A, 0x20, 255);

        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Texture2D> dimmed = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Texture2D> discs = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Texture2D> people = new Dictionary<string, Texture2D>();

        // 先找外壳那一套，没有的用界面原有的图标
        public static Texture2D Icon(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (icons.TryGetValue(name, out var hit) && hit) return hit;
            var made = Resources.Load<Texture2D>("EmpireCraft/Shell/Icons/" + name);
            if (!made) made = Hud.IconTexture(name);
            icons[name] = made;
            return made;
        }

        static Color32 Tone(Color32 color)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            return Color.HSVToRGB(h, Mathf.Min(s, .78f), Mathf.Clamp(v, .28f, .5f));
        }

        static Color32 Rgb(uint rgb) => ShellColors.Hex((int)(rgb & 0xFFFFFF));

        static int PolityOf(EmpireWorld w, Realm r)
        {
            try { return w?.Chronicle?.ActiveForRealm(r.Id)?.PolityId ?? -1; }
            catch (Exception) { return -1; }
        }

        // 国旗底色：挂生成旗的取旗面底色，别的取国色；太亮太暗的收一收，字才压得住
        public static Color32 Nation(EmpireWorld w, Realm r)
        {
            return w == null || r == null ? DefaultNation : NationOf(w, PolityOf(w, r), r.Color);
        }

        // 同上，照史册里的政权取，亡了的也有
        public static Color32 NationOf(EmpireWorld w, int polity, uint color)
        {
            if (polity >= 0)
            {
                try { var mark = PolityFlags.MapMarkOf(w, polity); if (mark != null) return Tone(ShellColors.Hex(mark.Ground)); }
                catch (Exception) { }
            }
            return Tone(Rgb(color));
        }

        public static Texture2D Flag(EmpireWorld w, Realm r)
        {
            if (w == null || r == null) return null;
            int polity = PolityOf(w, r);
            var flag = polity < 0 ? null : NationWikiWindow.FlagOfPolity(w, polity);
            return flag ? flag : Plain(r.Color);
        }

        // 还没有旗的国：国色一面素旗
        static Texture2D Plain(uint color) => Disc("f" + color, 24, 17, (x, y) =>
            x == 0 || y == 0 || x == 23 || y == 16 ? new Color32(16, 14, 11, 255) : ShellColors.Shade(Rgb(color), y < 3 ? 1.15f : y > 13 ? .8f : 1f));

        // ───────── 人像 ─────────
        // 文化 → 模组网页端那套立绘的朝代
        static string Wardrobe(string culture)
        {
            switch (culture)
            {
                case "Huaxia": case "China": case "Shanhai": case "Aosong": return "han";
                case "Youmu": case "Xizang": case "Ojibwe": return "mongol";
                case "Manzhou": return "qing";
                case "Japan": return "tang";
                case "Arab": case "Persepolis": case "Egypt": case "India": return "abbasid";
                case "Swahili": case "Bantu": case "Zulu": case "Aztec": return "asante";
                case "Viking": case "Germanic": case "Slavonic": case "Frankish": case "Western": case "Kosher": case "Corporate": case "ElfFancy": return "viking";
                case "Roma": case "Emperor": return "rome";
                default: return "han";
            }
        }

        static bool Has(string key) => Person(key, true) != null;

        static Texture2D Person(string key, bool head)
        {
            string path = key + (head ? "-head" : "-full");
            if (people.TryGetValue(path, out var hit)) return hit;
            return people[path] = Resources.Load<Texture2D>("EmpireCraft/Shell/People/" + path);
        }

        public static Texture2D Portrait(EmpireWorld w, Person p, bool head = true)
        {
            if (p == null) return null;
            string culture = null;
            try { culture = p.Realm != null ? CultureService.GetRealmCulture(p.Realm) : Cultures.FamilyOf(p.Culture); } catch (Exception) { }
            string set = Wardrobe(culture ?? "");
            bool woman = p.IsFemale(), emperor = !woman && p.IsRuler() && set == "han" && SafeEmpire(p.Throne);
            string key = emperor ? "ming-emperor" : set + (woman ? "-f" : "-m");
            // 有的朝代只画了男装：女子借最近的一套
            if (woman && !Has(key)) key = set == "mongol" ? "qing-f" : set == "viking" || set == "abbasid" || set == "asante" ? "rome-f" : "han-f";
            return Person(key, head);
        }

        static bool SafeEmpire(Realm r) { try { return r?.GetEmpire()?.CoreKingdom == r && r != null; } catch (Exception) { return false; } }

        // ───────── 像素图 ─────────
        // 灰掉的图标：去色八成半、亮度减半；读不出像素的返回 null，调用方自己压暗
        public static Texture2D Dim(Texture2D source)
        {
            if (!source || !source.isReadable) return null;
            string key = source.name + source.GetInstanceID();
            if (dimmed.TryGetValue(key, out var made) && made) return made;
            var px = source.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i]; float grey = p.r * .3f + p.g * .59f + p.b * .11f;
                px[i] = new Color32((byte)(Mathf.Lerp(p.r, grey, .85f) * .5f), (byte)(Mathf.Lerp(p.g, grey, .85f) * .5f), (byte)(Mathf.Lerp(p.b, grey, .85f) * .5f), p.a);
            }
            return dimmed[key] = Texture(px, source.width, source.height);
        }

        // 图标外面再描一圈(四边各多 1 格)：案上选中的那件用
        public static Texture2D Outline(Texture2D source, Color32 color)
        {
            if (!source || !source.isReadable) return null;
            string key = "o" + source.name + source.GetInstanceID();
            if (dimmed.TryGetValue(key, out var made) && made) return made;
            int w = source.width, h = source.height;
            var from = source.GetPixels32(); var px = new Color32[(w + 2) * (h + 2)];
            bool Solid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && from[y * w + x].a > 127;
            for (int y = -1; y <= h; y++)
                for (int x = -1; x <= w; x++)
                    if (!Solid(x, y) && (Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1))) px[(y + 1) * (w + 2) + x + 1] = color;
            return dimmed[key] = Texture(px, w + 2, h + 2);
        }

        static Texture2D Texture(Color32[] px, int width, int height)
        {
            var t = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px); t.Apply(false, false);
            return t;
        }

        // 像素饼图(hole > 0 是环)：逐格判角度，外圈深描边，上沿提亮、下沿压暗，扇区之间压一道暗线。边长 2r+6 格
        public static Texture2D Pie(IReadOnlyList<(float share, Color32 color)> parts, int radius, int hole = 0)
        {
            float total = 0f;
            var key = new StringBuilder("p").Append(radius).Append('|').Append(hole);
            foreach (var part in parts) total += Mathf.Max(0f, part.share);
            if (total <= 0f) return null;
            var edges = new float[parts.Count + 1];
            for (int i = 0; i < parts.Count; i++)
            {
                edges[i + 1] = edges[i] + Mathf.Max(0f, parts[i].share) / total;
                // 键里的份额取整，图也按取整后的画：同一张图才真的同一张
                edges[i + 1] = Mathf.Round(edges[i + 1] * 720f) / 720f;
                key.Append('|').Append(Mathf.RoundToInt(edges[i + 1] * 720f)).Append(ColorUtility.ToHtmlStringRGB(parts[i].color));
            }
            edges[parts.Count] = 1f;
            int size = 2 * radius + 6;
            var ink = new Color32(16, 14, 11, 255);
            return Disc(key.ToString(), size, size, (x, y) =>
            {
                float centre = (size - 1) / 2f, distance = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                if (distance > radius + 1.5f || hole > 0 && distance < hole - 1.5f) return default;
                if (distance > radius || hole > 0 && distance < hole) return ink;
                float turn = Mathf.Repeat(Mathf.Atan2(x - centre, centre - y) / (2f * Mathf.PI), 1f);
                int at = 0;
                while (at < parts.Count - 1 && turn >= edges[at + 1]) at++;
                float seam = Mathf.Min(turn - edges[at], edges[at + 1] - turn) * 2f * Mathf.PI * distance;
                float scale = parts.Count > 1 && seam < .75f ? .45f : distance > radius - 2f ? y < centre ? 1.16f : .8f : 1f;
                return ShellColors.Shade(parts[at].color, scale);
            });
        }

        // 半圆表盘：五段从绿到红，指针指 value(0 ~ 1)
        public static Texture2D Gauge(float value)
        {
            int step = Mathf.RoundToInt(Mathf.Clamp01(value) * 60f);
            Color32[] scale = { ShellColors.Hex(0x5F8F50), ShellColors.Hex(0x8C9A4C), ShellColors.Hex(0xB08A3E), ShellColors.Hex(0xB96A35), ShellColors.Hex(0xA5432F) };
            float angle = Mathf.PI * (1f - step / 60f);
            var ink = new Color32(16, 14, 11, 255);
            return Disc("g" + step, 92, 92, (x, y) =>
            {
                float dx = x - 45.5f, dy = 47f - y, distance = Mathf.Sqrt(dx * dx + dy * dy);
                if (y >= 52) return default;
                if (distance < 4.5f) return distance > 3.5f ? ink : ShellColors.RingOn;
                float along = dx * Mathf.Cos(angle) + dy * Mathf.Sin(angle), off = Mathf.Abs(dx * Mathf.Sin(angle) - dy * Mathf.Cos(angle));
                if (along > 0f && along < 36f && off < 1f) return ShellColors.Text;
                if (distance < 28f || distance > 44f || dy < 0f) return default;
                float share = 1f - Mathf.Atan2(dy, dx) / Mathf.PI;
                float seam = Mathf.Abs(share * 5f - Mathf.Round(share * 5f)) * distance * Mathf.PI / 5f;
                if (distance > 43f || distance < 29f || seam < .7f && share > .05f && share < .95f) return ink;
                return scale[Mathf.Clamp((int)(share * 5f), 0, 4)];
            });
        }

        // 逐格画一张图(y 向下)，按键缓存
        static Texture2D Disc(string key, int width, int height, Func<int, int, Color32> paint)
        {
            if (discs.TryGetValue(key, out var made) && made) return made;
            if (discs.Count > 240)
            {
                foreach (var old in discs.Values) if (old) UnityEngine.Object.Destroy(old);
                discs.Clear();
            }
            var px = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) px[(height - 1 - y) * width + x] = paint(x, y);
            return discs[key] = Texture(px, width, height);
        }
    }
}
