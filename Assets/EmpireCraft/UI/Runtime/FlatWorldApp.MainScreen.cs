using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;
using Action = System.Action;

namespace Orbis.Flat
{
    // 星球主界面的版式(用户 2026-12-15 定的参考稿 v8，小地图用木框)：
    //   顶上一条红锦栏(年月、快慢、天下几个数、史书存档设置)，左边天下大事与国家卡，
    //   下面一张翘头案：案上立四块木牌换模式、摆这一模式的工具，黑漆面写名字，红桌围写提示；
    //   右下小案上支着木框小地图，案面几个视角与锁定，桌围写当前图层、点开选图层。
    // 各主题共用一个样子，尺寸照 1440×900 的稿子，素材一格画两像素
    public sealed partial class FlatWorldApp
    {
        // 案面离案顶 18；案高 96，下沿有 4 落在屏幕外
        const float DeskSurface = 18f, DeskShown = 92f, DeskImage = 702f, DeskToolsLeft = 222f, DeskEnd = 40f, DeskGap = 14f, MiniDeskWide = 224f;
        static readonly int[] HudSpeeds = { 1, 4, 12, 20 };

        VisualElement hudTop, hudTopFacts, hudDesk, hudDeskLeft, hudDeskRight, hudFeedHost, hudNationHost;
        Label hudDeskHint, hudLayerName;
        Label[] hudFactLabels;
        ShellPaint hudInfoHeadPaint;
        readonly List<(VisualElement el, Func<bool> on)> hudTopButtons = new List<(VisualElement, Func<bool>)>();
        bool mapViewsOpen;
        float hudStatusAt = -100f;
        string hudNationKey, hudFeedKey;
        WorldData warmWorld; int warmRevision; float warmMean;

        static Texture2D DeskArt(string name) => Resources.Load<Texture2D>("EmpireCraft/Shell/Desk/" + name);

        static VisualElement DeskPic(Texture2D image, float x, float y, float width, float height, string cls = null)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            PlaceAt(e, x, y, width, height);
            if (image) e.style.backgroundImage = new StyleBackground(image);
            if (cls != null) e.AddToClassList(cls);
            return e;
        }

        static void PlaceAt(VisualElement e, float x, float y, float width, float height)
        {
            e.style.position = Position.Absolute;
            e.style.left = x; e.style.top = y; e.style.width = width; e.style.height = height;
        }

        static Label DeskWord(string text, string cls = null)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("ec-word");
            if (cls != null) l.AddToClassList(cls);
            return l;
        }

        // 行里的图标：28 原大
        static VisualElement InlineIcon(string icon)
        {
            var pic = DeskPic(ShellArt.Icon(icon), 0f, 0f, 28f, 28f);
            pic.style.position = Position.Relative;
            pic.style.flexShrink = 0f;
            return pic;
        }

        // ───────── 顶栏 ─────────
        void BuildMainTop()
        {
            hudTop = hud.Q("ecTop");
            ShellFont.Apply(hudTop);
            ShellSkin.Frame(hudTop, ShellStyle.Window);
            new ShellPaint(hud.Q("ecTopStrip"), ShellStyle.Header) { Nation = ShellColors.Hex(0x7A2C20) };

            var era = hud.Q("ecEraText");
            era.Insert(0, InlineIcon("calendar"));
            era.AddManipulator(new Clickable(OpenHudNations));
            ShellTip.Attach(era, "纪年", "点开看列国榜。");

            var pause = SpeedButton(0, "暂停 / 继续", "空格键也行。", () => paused = !paused);
            hudTopButtons.Add((pause, () => paused));
            for (int i = 0; i < HudSpeeds.Length; i++)
            {
                int rate = HudSpeeds[i];
                var b = SpeedButton(i + 1, rate + " 倍速", null, () => { paused = false; speed = rate; });
                hudTopButtons.Add((b, () => !paused && speed == rate));
            }

            hudTopFacts = hud.Q("ecTopFacts");
            hudFactLabels = new[]
            {
                TopFact("people", "天下人口", null, null), TopFact("banners", "现存列国", null, OpenHudNations),
                TopFact("swords", "进行中的战争", null, OpenHudWar), TopFact("sun", "全球年均气温", "各地按面积平均。", null)
            };
        }

        // 没有三角的是暂停，画两竖；一格 2 像素
        VisualElement SpeedButton(int triangles, string title, string body, Action act)
        {
            var b = new VisualElement();
            b.AddToClassList("ec-click"); b.AddToClassList("ec-top-btn");
            float wide = triangles == 0 ? 32f : 21f + triangles * 11f;
            b.style.width = wide;
            foreach (bool gold in new[] { false, true })
            {
                var ink = new VisualElement { pickingMode = PickingMode.Ignore };
                ink.AddToClassList(gold ? "ec-ink-on" : "ec-ink");
                PlaceAt(ink, 0f, 0f, wide, 30f);
                var paint = new ShellPaint(ink);
                var color = gold ? ShellColors.TabOn : ShellColors.Text;
                if (triangles == 0) { paint.Add(new Rect(11f, 9f, 4f, 12f), color); paint.Add(new Rect(17f, 9f, 4f, 12f), color); }
                for (int t = 0; t < triangles; t++)
                    for (int k = 0; k < 5; k++)
                        paint.Add(new Rect(11f + t * 11f + k * 2f, 9f + k, 2f, 12f - k * 2f), color);
                b.Add(ink);
            }
            b.AddManipulator(new Clickable(() => { act(); UpdateHUD(); TickEmpireHud(); }));
            ShellTip.Attach(b, title, body);
            hudClock.Add(b);
            return b;
        }

        Label TopFact(string icon, string title, string body, Action open)
        {
            var row = new VisualElement();
            row.AddToClassList("ec-top-fact");
            row.Add(InlineIcon(icon));
            var text = DeskWord("", "ec-top-num");
            row.Add(text);
            if (open != null) { row.AddToClassList("ec-click"); row.AddManipulator(new Clickable(open)); }
            ShellTip.Attach(row, title, body);
            hudTopFacts.Add(row);
            return text;
        }

        VisualElement TopButton(string icon, string text, Action click, Func<bool> on, string tip)
        {
            var b = new VisualElement();
            b.AddToClassList("ec-click"); b.AddToClassList("ec-top-btn"); b.AddToClassList("ec-top-word");
            b.Add(InlineIcon(icon));
            b.Add(DeskWord(text));
            b.AddManipulator(new Clickable(click));
            ShellTip.Attach(b, text, tip);
            hudViewsBody.Add(b);
            hudTopButtons.Add((b, on));
            return b;
        }

        // 全球年均气温，按纬度折算面积；地形重算过才再算一遍
        float WorldMeanTemperature()
        {
            if (ReferenceEquals(warmWorld, World) && warmRevision == World.TerrainRevision) return warmMean;
            warmWorld = World; warmRevision = World.TerrainRevision;
            var heat = World.Facts?.MeanTemperature;
            if (heat == null) return warmMean = 0f;
            double sum = 0, area = 0;
            for (int y = 0; y < World.Height; y++)
            {
                double part = Math.Cos(((y + .5) / World.Height - .5) * Math.PI);
                for (int x = 0; x < World.Width; x++) sum += heat[y * World.Width + x] * part;
                area += part * World.Width;
            }
            return warmMean = (float)(sum / area);
        }

        void UpdateMainTop()
        {
            if (World != null)
            {
                FlatSkyCalendar.DecomposeDate(CalendarDay, out long year, out int month, out int day, out _, out _);
                string text = $"第 {year} 年 <size=15><color=#E0CDB8>{month} 月 {day} 日</color></size>";
                if (hudDate.text != text) hudDate.text = text;
                var w = CoreHere();
                SetTopFact(0, Arc.Count(w != null ? CoreTotalPopulation(w) : (long)Simulation.TotalPopulation()));
                SetTopFact(1, (w != null ? w.LiveRealms.Count(r => r.Alive) : World.Nations.Count) + " 国");
                SetTopFact(2, w != null ? w.LiveWars.Count() + " 战" : null);
                SetTopFact(3, WorldMeanTemperature().ToString("0.0") + "℃");
            }
            else
            {
                hudDate.text = "开辟之初";
                for (int i = 0; i < hudFactLabels.Length; i++) SetTopFact(i, null);
            }
            foreach (var (el, on) in hudTopButtons)
            {
                bool lit = on != null && on();
                el.EnableInClassList("ec-lit", lit);
                ShellSkin.Frame(el, lit ? ShellStyle.ChipOn : ShellStyle.Slot);
            }
        }

        void SetTopFact(int i, string text)
        {
            hudFactLabels[i].parent.EnableInClassList("ec-hidden", text == null);
            if (text != null && hudFactLabels[i].text != text) hudFactLabels[i].text = text;
        }

        // ───────── 大案：木牌与工具 ─────────
        void BuildMainDesk()
        {
            hudDesk = hud.Q("ecDesk");
            ShellFont.Apply(hudDesk);
            // 案子分左右两半，各露半张图，中间接上：工具多少都合身
            hudDeskLeft = hud.Q("ecDeskLeft"); hudDeskRight = hud.Q("ecDeskRight");
            hudDeskLeft.Add(DeskPic(DeskArt("desk_left"), 0f, 0f, DeskImage, 96f));
            var right = DeskPic(DeskArt("desk_right"), 0f, 0f, DeskImage, 96f);
            right.style.left = StyleKeyword.Auto; right.style.right = 0f;
            hudDeskRight.Add(right);
            hudDeskHint = hud.Q<Label>("ecDeskHint");
            hudDesk.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            hud.RegisterCallback<GeometryChangedEvent>(_ => { LayoutMainDesk(); LayoutMainLeft(); });
        }

        VisualElement ModeTablet(string name, int index)
        {
            var b = new VisualElement();
            b.AddToClassList("ec-click"); b.AddToClassList("ec-tablet");
            PlaceAt(b, index * 43f, DeskSurface + 9f - 64f, 42f, 64f);
            b.Add(DeskPic(DeskArt("tablet_off"), 0f, 0f, 42f, 64f, "ec-tablet-off"));
            b.Add(DeskPic(DeskArt("tablet_on"), 0f, 0f, 42f, 64f, "ec-tablet-on"));
            b.Add(DeskWord(name, "ec-tablet-text"));
            b.AddManipulator(new Clickable(() => SelectHudMode(index)));
            return b;
        }

        VisualElement DeskTool(HudTool tool)
        {
            var b = new VisualElement();
            b.AddToClassList("ec-click"); b.AddToClassList("ec-desk-tool");
            var icon = ShellArt.Icon(tool.Art ?? tool.Icon);
            b.Add(DeskPic(null, 0f, 0f, 44f, 6f, "ec-desk-shade"));
            b.Add(DeskPic(ShellArt.Outline(icon, ShellColors.TabOn), 0f, 0f, 60f, 60f, "ec-desk-glow"));
            b.Add(DeskPic(icon, 0f, 0f, 56f, 56f, "ec-desk-icon"));
            b.Add(DeskWord(tool.Short ?? tool.Name, "ec-desk-cap"));
            // 位置随选中、悬停变，交给样式表
            foreach (var part in b.Children()) { part.style.left = StyleKeyword.Null; part.style.top = StyleKeyword.Null; }
            b.AddManipulator(new Clickable(() => RunHudTool(tool)));
            ShellTip.Attach(b, tool.Name, tool.Hint);
            return b;
        }

        // 工具在案上叫什么(空着就用原名)、用哪张图、前面空不空一格
        static readonly Dictionary<string, (string name, string art, bool gap)> DeskLooks = new Dictionary<string, (string, string, bool)>
        {
            { "定高笔刷", ("定高", "hud_level", false) }, { "隆起造山", ("隆起", "hud_raise", false) }, { "下切开海", ("下切", "hud_lower", false) },
            { "平滑地貌", ("平滑", "hud_smooth", false) }, { "重算", ("重算水系", "hud_rebuild", true) },
            { "列国榜", (null, "hud_realms", false) }, { "国务", (null, "hud_state", false) }, { "战争", (null, "hud_war", false) },
            { "宗族", (null, "hud_clan", false) }, { "名人", (null, "hud_famous", false) }, { "万国史馆", (null, "hud_history", false) },
            { "建立文明", ("建国", "hud_found", true) }, { "扩张", (null, "hud_expand", false) }, { "外交", (null, "hud_diplomacy", false) },
            { "结盟", (null, "hud_ally", false) }, { "附庸", (null, "hud_vassal", false) }, { "停战", (null, "hud_truce", false) },
            { "称帝", (null, "hud_emperor", false) }, { "立君", (null, "hud_king", false) }, { "播种文明", ("播种", "hud_seed", false) },
            { "路径", (null, "hud_path", false) },
            { "狩猎", (null, "hud_hunt", false) }, { "伐木", (null, "hud_fell", false) }, { "农田", (null, "hud_farm", false) },
            { "道路", (null, "hud_road", true) }, { "桥梁", (null, "hud_bridge", false) }, { "海上航线", ("航线", "hud_sea", false) },
            { RoadPaintName, ("铺路", "hud_paint", false) }, { RoadEraseName, ("擦路", "hud_erase", false) }, { RoadConnectName, ("修干道", "hud_trunk", false) }
        };

        void DressDeskTools(List<HudMode> modes)
        {
            foreach (var mode in modes)
            {
                if (!mode.DirectRail) continue;
                foreach (var tool in mode.Categories.SelectMany(c => c.Tools))
                {
                    // 国务从国家卡进，史书在顶栏，案上不再摆一份
                    if (CoreEnabled && (tool.Name == "国务" || tool.Name == "史书")) continue;
                    if (DeskLooks.TryGetValue(tool.Name, out var look)) { tool.Short = look.name; tool.Art = look.art; tool.Gap = look.gap; }
                    mode.Desk.Add(tool);
                }
            }

            // 观察：四类图各一件，已在这类图上时再点就是开关图层选单；羊皮纸单列；后面两件找水
            var see = modes[0];
            see.Desk.Add(MapGroupTool("自然", "hud_natural", "自然", "地貌与生态图层。", () => ChooseLayer(MapLayer.Natural)));
            see.Desk.Add(MapGroupTool("气候", "hud_climate", "气候", "气温、降水、风带与洋流。", () => ChooseLayer(MapLayer.Climate)));
            see.Desk.Add(MapGroupTool("水文", "hud_water", "水文", "江河、湖海与含水层。", () => ChooseLayer(MapLayer.Rivers)));
            see.Desk.Add(MapGroupTool("文明", "hud_politics", "政治", "各国疆域、宗主附庸与城市辖区。", () => ToggleAW3PoliticalMode(AW3PoliticalMapMode.Standard)));
            var atlas = see.RailShortcuts[0];
            atlas.Short = "羊皮纸"; atlas.Art = "hud_atlas";
            see.Desk.Add(atlas);
            foreach (var tool in see.Categories.SelectMany(c => c.Tools))
            {
                if (tool.Name != "寻河口" && tool.Name != "寻汇流") continue;
                tool.Art = tool.Name == "寻河口" ? "hud_mouth" : "hud_confluence";
                tool.Gap = see.Desk.Count == 5;
                see.Desk.Add(tool);
            }
        }

        HudTool MapGroupTool(string name, string art, string group, string hint, Action show)
        {
            int Index() => mapViewGroups.FindIndex(g => g.Name == group);
            bool On() => layerField.index != (int)MapLayer.Ck3Atlas && Index() >= 0 && ActiveMapViewGroup() == Index();
            return new HudTool
            {
                Name = name, Art = art, Hint = hint + "再点一次开关图层选单。", IsOn = On,
                Run = () =>
                {
                    bool open = !On() || !mapViewsOpen || mapViewGroup != Index();
                    if (!On()) show();
                    ShowMapViewGroup(Index());
                    OpenMapViews(open);
                }
            };
        }

        // 案宽随工具数变，放不下就把间距收窄；居中，碰到右边小案时往左让
        void LayoutMainDesk()
        {
            if (hudDesk == null || hudModeList == null) return;
            float panel = hud.layout.width;
            if (!(panel > 100f)) return;
            var tools = hudModeList[hudMode].Desk;
            float room = panel - MiniDeskWide - 12f, rest = DeskToolsLeft + DeskEnd + tools.Count(t => t.Gap) * DeskGap;
            float pitch = tools.Any(t => Pane.TextWidth(t.Short ?? t.Name, 15f) > 50f) ? 62f : 60f;
            pitch = Mathf.Clamp(Mathf.Floor((room - rest) / Mathf.Max(1, tools.Count)), 44f, pitch);
            float wide = Mathf.Min(2f * Mathf.Round((rest + pitch * tools.Count) / 2f), 2f * DeskImage);
            float x = Mathf.Max(4f, Mathf.Round(Mathf.Min((panel - wide) / 2f, 4f + room - wide)));
            hudDesk.style.left = x; hudDesk.style.width = wide;
            hudDeskLeft.style.width = hudDeskRight.style.width = wide / 2f;
            foreach (var (el, tool) in hudDirectRailTools) { el.style.width = pitch; el.style.marginLeft = tool.Gap ? DeskGap : 0f; }
            hudRailList.EnableInClassList("ec-desk-tight", pitch < 60f);
            // 笔刷条悬在案子上方，跟着案子居中
            if (hudBrushPanel != null && !hudBrushPanel.HasCustomPosition) hudBrush.style.left = x + wide / 2f;
        }

        // 红桌围上的一行字：手上的国事 > 刚发生的事 > 手上的工具 > 这一模式怎么用
        string DeskHint()
        {
            if (World == null || Busy || corePower != CorePower.None) return status;
            int tool = toolField != null ? toolField.index : 0;
            if (EmpireRoadToolActive && roadPowerFeedback != null) return roadPowerFeedback;
            if (Time.realtimeSinceStartup - hudStatusAt < 6f && !string.IsNullOrWhiteSpace(status)) return status;
            if (tool == 3)
            {
                foreach (var t in hudModeList[1].Desk) if (t.ToolIndex == 3 && ToolOn(t)) return (t.Short ?? t.Name) + "：" + t.Hint;
            }
            else if (tool != 0 && hudToolPrompts.TryGetValue(tool, out var prompt)) return prompt.name + "：" + prompt.hint;
            switch (hudMode)
            {
                case 1: return "挑一件，在地图上按住左键涂抹";
                case 2: return "点地图看一国，或挑一件国事来办";
                case 3: return "挑一件，再点地图上的地块";
                default: return ActiveLayerName() + (navigation && navigation.IsGlobe ? "：拖动转星球，滚轮拉近" : "：拖动平移，滚轮远近");
            }
        }

        // 一行放不下：先去掉括号里的补充，再从后面一句一句地省
        static string FitLine(string text, float width, float size)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            text = text.Replace('\n', ' ').Trim();
            if (Pane.TextWidth(text, size) > width)
            {
                int cut = text.IndexOf('（');
                if (cut > 0) text = text.Substring(0, cut);
            }
            while (Pane.TextWidth(text, size) > width)
            {
                int at = text.LastIndexOfAny(new[] { '，', '；', '。' }, text.Length - 2);
                if (at <= 4) break;
                text = text.Substring(0, at);
            }
            return text.TrimEnd('。', '，');
        }

        string ActiveLayerName()
        {
            foreach (var group in mapViewGroups)
                foreach (var tool in group.Maps)
                    if (!tool.StayOpen && ToolOn(tool)) return tool.Name;
            return layerField.value;
        }

        // ───────── 小案：木框小地图、视角、图层 ─────────
        void BuildMiniDesk()
        {
            if (minimap == null || minimap.Frame == null) return;
            var frame = minimap.Frame;
            ShellFont.Apply(frame);
            minimap.FixedLayout = true;
            frame.Insert(0, DeskPic(DeskArt("desk_small"), 0f, 98f, MiniDeskWide, 96f));
            PlaceAt(frame.Q("minimap"), 22f, 16f, 180f, 92f);
            frame.Add(DeskPic(DeskArt("globe_frame"), 6f, 0f, 212f, 124f));
            foreach (float x in new[] { 54f, 142f }) frame.Add(DeskPic(DeskArt("foot"), x, 114f, 28f, 10f));

            var views = new VisualElement { name = "ecCameraViews" };
            views.AddToClassList("ec-mini-views");
            PlaceAt(views, 22f, 128f, 180f, 22f);
            AddCameraView(views, "星球", Home, () => navigation && (navigation.IsGlobe || navigation.IsTransitioning), "三维星球 (Home)");
            AddCameraView(views, "展开", ToggleAtlas, () => navigation && navigation.IsAtlas, "展开的全球地图，再点一次回到之前的视图 (M)");
            AddCameraView(views, "地表", Focus, () => navigation && navigation.IsFlat && !navigation.IsAtlas, "进入局部地表细看 (F)");
            AddCameraView(views, "锁定", ToggleHudGlobeSpinLock, () => hudGlobeSpinLocked, "锁定星球视角：不再随自转转动，固定在当前地区 (L)");
            frame.Add(views);

            var layers = new VisualElement { name = "ecLayerButton" };
            layers.AddToClassList("ec-click"); layers.AddToClassList("ec-mini-layer");
            PlaceAt(layers, 30f, 151f, 164f, 24f);
            hudLayerName = DeskWord("");
            layers.Add(hudLayerName);
            layers.AddManipulator(new Clickable(() =>
            {
                int live = ActiveMapViewGroup();
                OpenMapViews(!mapViewsOpen);
                if (mapViewsOpen && live >= 0) ShowMapViewGroup(live);
            }));
            ShellTip.Attach(layers, "图层", "点开换地图上画什么。");
            frame.Add(layers);

            var scale = viewport.Q("mapScale");
            if (scale != null) ShellFont.Apply(scale);
            hudMinimapPanel = RegisterPanel(new HudFloatingPanel("minimap", frame, viewport, null, "civ_atlas", "小地图",
                rightAligned: true, bottomAligned: true, onCollapsedChanged: collapsed => minimap?.SetCollapsed(collapsed)));
            minimap.SetCollapsed(hudMinimapPanel.IsCollapsed);
            hudMinimapPanel.SetLogicalVisible(World != null);
        }

        void OpenMapViews(bool open)
        {
            mapViewsOpen = open;
            RefreshMapViewBar();
        }

        // ───────── 左列：天下大事、国家卡 ─────────
        void BuildMainLeft()
        {
            foreach (var name in new[] { "ecFeed", "ecInfo", "ecLegend", "ecBrush" })
            {
                var e = hud.Q(name);
                ShellSkin.Frame(e, ShellStyle.Window);
                ShellFont.Apply(e);
            }
            new ShellPaint(hud.Q("ecFeedCard"), ShellStyle.Card);
            hudFeedHost = hud.Q("ecFeedRows");
            hud.Q("ecFeedIcon").style.backgroundImage = new StyleBackground(ShellArt.Icon("sun"));
            hud.Q("ecLegendIcon").style.backgroundImage = new StyleBackground(ShellArt.Icon("compass"));
            hudInfoHeadPaint = new ShellPaint(hud.Q("ecInfoHead"), ShellStyle.Header) { Nation = ShellColors.Hex(0x3A3D33) };
            hudNationHost = hud.Q("ecInfoNation");
        }

        // 国家卡接在天下大事下面；被拖走或收起的不算。下面给图例或案子留出地方
        void LayoutMainLeft()
        {
            if (hudInfoPanel == null || hudFeedPanel == null) return;
            float tall = hud.layout.height;
            if (!(tall > 100f)) return;
            float top = 76f;
            var above = hudFeedPanel.IsCollapsed ? hudFeedPanel.Pill : hudFeedPanel.Panel;
            if (hudFeedPanel.IsLogicalVisible && above.layout.height > 1f && above.layout.x < 338f && above.layout.y < 120f) top = above.layout.yMax + 8f;
            if (hudInfoPanel.HasCustomPosition) top = hudInfoPanel.CustomPosition.y;
            else hudInfo.style.top = top;
            float floor = DeskShown + 8f;
            if (hudLegendPanel != null && hudLegendPanel.IsLogicalVisible && !hudLegendPanel.HasCustomPosition && !hudLegendPanel.IsCollapsed && hudLegend.layout.height > 1f)
                floor = Mathf.Max(floor, tall - hudLegend.layout.yMin + 8f);
            hudInfo.style.maxHeight = Mathf.Max(160f, tall - top - floor);
        }

        // 按说的事挑图标与字色
        static (string icon, Color32 color) NewsLook(string text)
        {
            bool Has(params string[] words) { foreach (var word in words) if (text.Contains(word)) return true; return false; }
            if (Has("停战", "议和", "罢兵", "和约")) return ("whiteflag", ShellColors.Text);
            if (Has("宣战", "交战", "开战", "攻", "叛", "陷", "灭", "亡")) return ("swords", ShellColors.Orange);
            if (Has("称帝", "即位", "登基", "驾崩", "立君", "嗣位", "皇帝")) return ("crown", ShellColors.Text);
            if (Has("同盟", "结盟", "附庸", "和亲", "遣使", "建交")) return ("envoy", ShellColors.Text);
            if (Has("旱", "涝", "瘟", "疫", "饥", "地震", "洪")) return ("fire", ShellColors.Red);
            if (Has("城", "迁都", "建立", "立国")) return ("city", ShellColors.Text);
            return ("edict", ShellColors.Text);
        }

        void DrawFeed()
        {
            var w = CoreHere();
            string year = w != null ? YearText(w, w.Month) + " 年" : null;
            string key = year + "|" + string.Join("|", hudFeed.Select(f => f.when + f.text));
            if (key == hudFeedKey) return;
            hudFeedKey = key;
            const float row = 32f, gap = 4f, wide = 282f;
            float tall = Mathf.Max(1, hudFeed.Count) * (row + gap) - gap;
            hudFeedHost.Clear();
            hudFeedHost.style.height = tall;
            var pane = Pane.Create(hudFeedHost, 0f, 0f, wide, tall);
            if (hudFeed.Count == 0) { pane.Text("天下无事", 0f, 0f, wide, row, ShellColors.Muted, 15f, TextAnchor.MiddleCenter); return; }
            for (int i = 0; i < hudFeed.Count; i++)
            {
                var (when, text) = hudFeed[i];
                // 今年的事只写月份
                if (year != null && when.StartsWith(year)) when = when.Substring(year.Length);
                var (icon, color) = NewsLook(text);
                var cell = pane.Cell(0f, i * (row + gap), wide, row);
                cell.Icon(icon, 8f, 2f);
                float lead = Pane.TextWidth(when, 15f) + 2f;
                cell.Text(when, 44f, 0f, lead, row, ShellColors.Muted, 15f);
                // 放不下的只留冒号前的题目，悬停看全文
                float room = wide - 58f - lead;
                int colon = text.IndexOf('：');
                bool brief = colon > 3 && Pane.TextWidth(text, 15f) > room;
                // 几条同题的，只写题目分不出彼此，改写冒号后面的
                string head = brief ? text.Substring(0, colon + 1) : null;
                bool shared = brief && hudFeed.Count(f => f.text.StartsWith(head)) > 1;
                cell.Text(!brief ? text : shared ? text.Substring(colon + 1) : text.Substring(0, colon), 50f + lead, 0f, room, row, color, 15f);
                if (brief) cell.Hit(0f, 0f, wide, row, null, text);
            }
        }

        // 选中的地属于哪国就画哪国；内容没变不重画
        void DrawNation(EmpireWorld w, Realm r, string place)
        {
            hudNationHost.EnableInClassList("ec-hidden", r == null);
            if (r == null)
            {
                if (hudNationKey == null) return;
                hudNationKey = null;
                hudNationHost.Clear();
                hudInfoHeadPaint.Nation = ShellColors.Hex(0x3A3D33);
                return;
            }
            var ruler = r.Ruler;
            int people = SafeValue(() => r.PopulationCount(), 0), men = MenOf(r), towns = r.Cities.Count(c => c.Alive);
            double purse = w.Ledger.Realm(r.Id).Treasury;
            var wars = w.LiveWars.Where(v => v.HasRealm(r)).OrderByDescending(v => v.StartedMonth).ToList();
            var war = wars.FirstOrDefault();
            string key = string.Join("|", r.Id, r.Name, ruler?.Key, ruler == null ? 0 : w.AgeOf(ruler), r.GetAge(), Arc.Count(people), Arc.Count(men), Arc.Count(purse), towns,
                war?.Id, war?.AgeYears(), wars.Count, place, hudInfoExpanded);
            if (key == hudNationKey) return;
            hudNationKey = key;
            hudInfoHeadPaint.Nation = ShellArt.Nation(w, r);
            hudNationHost.Clear();
            const float wide = 302f;
            float card = 175f + (war != null ? 76f : 38f) + 3f;
            hudNationHost.style.height = card + 46f;
            var page = Pane.Create(hudNationHost, 0f, 0f, wide, card + 46f);
            var body = page.WholeCard(0f, 0f, wide, card);

            body.Avatar(w, ruler, 11f, 9f, 60f);
            body.Text(ruler != null ? w.FullName(ruler) : "王位空悬", 81f, 13f, 206f, 26f, ruler != null ? ShellColors.Gold : ShellColors.Red, 17f);
            body.Text((ruler != null ? w.AgeOf(ruler) + " 岁 · " : "") + "立国 " + r.GetAge() + " 年", 81f, 41f, 206f, 22f, ShellColors.Muted, 14f);
            if (ruler != null) body.Hit(11f, 9f, 280f, 60f, () => OpenCoreClan(ruler.Clan, ruler), w.FullName(ruler), "看此人与宗族");

            void Figure(int i, string icon, string name, string value, Color32 color, string window)
            {
                var c = body.Cell(11f + i % 2 * 143f, 77f + i / 2 * 49f, 137f, 45f);
                c.Icon(icon, 8f, 8f);
                c.Text(name, 43f, 2f, 90f, 19f, ShellColors.Muted, 14f);
                c.Text(value, 43f, 20f, 90f, 23f, color, 17f);
                c.Hit(0f, 0f, c.W, c.H, () => OpenCoreState(r, window));
            }
            Figure(0, "people", "人口", Arc.Count(people), ShellColors.Text, "cities");
            Figure(1, "helmet", "兵力", Arc.Count(men), ShellColors.Text, "military");
            Figure(2, "cash_coins", "国库", Arc.Count(purse), purse < 0 ? ShellColors.Red : ShellColors.Gold, "finance");
            Figure(3, "city", "城池", towns.ToString(), ShellColors.Text, "cities");

            float y = 176f;
            void Line(string icon, string text, Color32 color, string mark, Action open, string tip)
            {
                var c = body.Cell(11f, y, 280f, 32f);
                c.Icon(icon, 8f, 2f);
                c.Text(text, 43f, 0f, 212f, 32f, color, 15f);
                c.Text(mark, 256f, 0f, 18f, 32f, ShellColors.Muted, 15f, TextAnchor.MiddleCenter);
                c.Hit(0f, 0f, c.W, c.H, open, tip);
                y += 38f;
            }
            if (war != null)
            {
                var foe = war.Attackers.Contains(r) ? war.MainDefender : war.MainAttacker;
                Line("swords", "与" + (foe?.Name ?? "敌国") + "交战，第 " + (war.AgeYears() + 1) + " 年" + (wars.Count > 1 ? "，共 " + wars.Count + " 战" : ""),
                    ShellColors.Red, "›", () => OpenCoreWar(war), "看这场战争");
            }
            Line("compass", "此地 " + place, ShellColors.Text, hudInfoExpanded ? "−" : "+",
                () => { hudInfoExpanded = !hudInfoExpanded; hudInfoSource = null; TickEmpireHud(); }, "这块地的地形、气候与物产");

            const float third = (wide - 12f) / 3f;
            void Foot(int i, string icon, string text, Action open)
            {
                var b = page.Sub(i * (third + 6f), card + 8f, third, 38f).Style(ShellStyle.ButtonQuiet);
                b.Icon(icon, 14f, 5f);
                b.Text(text, 46f, 0f, third - 48f, 38f, ShellColors.Text);
                b.Hit(0f, 0f, third, 38f, open);
            }
            Foot(0, "governance", "国务", () => { activeRealm = r; OpenHudState(); });
            Foot(1, "envoy", "外交", () => OpenCoreDiplomacy(r, null));
            Foot(2, "book", "国史", () => OpenNationWikiForRealm(r));
        }

        // 每次刷新的收尾：顶栏、桌围提示、图层名、左列
        void TickMainScreen()
        {
            UpdateMainTop();
            float room = hudDesk.layout.width - 130f;
            string hint = room > 60f ? FitLine(DeskHint(), room, 15f) : "";
            if (hudDeskHint.text != hint) hudDeskHint.text = hint;
            if (hudLayerName != null)
            {
                string layer = (World != null ? ActiveLayerName() : "图层") + (mapViewsOpen ? " ▴" : " ▾");
                if (hudLayerName.text != layer) hudLayerName.text = layer;
            }
            LayoutMainLeft();
        }
    }
}
