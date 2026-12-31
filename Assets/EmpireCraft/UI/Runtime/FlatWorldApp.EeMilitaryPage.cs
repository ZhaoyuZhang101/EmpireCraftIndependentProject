using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using Action = System.Action;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        MapPicker militaryMap;
        EmpireWorld militaryWorld;
        object militaryAim;
        int militaryColours;
        bool militaryDefender;

        // 国务和战争打开同一页。查看旧战时不可把已亡的一方换成无关的在世国家。
        bool DrawWarMilitary(EmpireWorld world, Pane page, ArchiveWindow window)
        {
            var a = activeWar?.MainAttacker;
            var b = activeWar?.MainDefender;
            bool both = a?.Alive == true && b?.Alive == true;
            var realm = activeWar == null ? StateRealm(world)
                : both ? (militaryDefender ? b : a) : (a?.Alive == true ? a : b);
            if (realm?.Alive != true) return NoCore(page, activeWar == null ? "天下尚无国家。" : "交战双方已亡，现役编制不再保留。");
            if (both)
            {
                void Choose(bool defender) { militaryDefender = defender; window.Again(); }
                var switcher = page.Sub(page.W - 120f, 0f, 120f, 30f);
                switcher.Root.name = "military-sides";
                switcher.Chips(0f, 0f, ("攻方", realm == a, () => Choose(false)), ("守方", realm == b, () => Choose(true)));
            }
            return DrawMilitary(world, realm, page, both);
        }

        bool DrawMilitary(EmpireWorld world, Realm realm, Pane page, bool showSides = false)
        {
            var forces = EeCityMilitarySystem.BuildSummary(world, realm);
            var access = new Dictionary<int, EePortAccess>();
            var cities = realm.Cities.Where(c => c.Alive).ToList();
            int ports = 0, blocked = 0, disputed = 0, revision = 0;
            foreach (var city in cities)
            {
                var state = EeCityMilitarySystem.PortAccess(world, city);
                access[city.Id] = state;
                revision = unchecked((revision * 397 ^ city.Id) * 7 + (int)state);
                if (state != EePortAccess.Inland) ports++;
                if (state == EePortAccess.Blockaded) blocked++;
                if (state == EePortAccess.Contested) disputed++;
            }
            page.Root.name = "military-forces";
            page.IconText("helmet", "驻军与港防", 0f, 1f, ShellColors.Gold, 19f);
            float question = page.W - 228f - (showSides ? 132f : 0f);
            page.Text(realm.Name + "  ·  " + forces.EpochName, 152f, 0f, question - 164f, 30f).name = "military-realm";
            page.Text("各城驻兵多少，哪些港口告急？", question, 0f, 228f, 30f, ShellColors.Muted, 14f, TextAnchor.MiddleRight);

            const float gap = 8f, top = 110f;
            float stat = (page.W - 3 * gap) / 4f;
            page.Stat(0f, 38f, stat, 64f, "shield", "各城驻军", Arc.Count(realm.Warriors()) + " 人", ShellColors.Gold);
            page.Stat(stat + gap, 38f, stat, 64f, "military", "野战陆军", forces.TotalLandCorps + " 军 · " + Arc.Count(forces.TotalLandSoldiers) + " 人");
            page.Stat(2 * (stat + gap), 38f, stat, 64f, "sailboat", "水师", forces.TotalFleets + " 支 · " + Arc.Count(forces.TotalWarships) + " 艘");
            page.Stat(3 * (stat + gap), 38f, stat, 64f, "anchor", "遭封锁 / 港口", ports > 0 ? blocked + " / " + ports : "无海港",
                blocked > 0 ? ShellColors.Red : ports == 0 ? ShellColors.Muted : disputed > 0 ? ShellColors.Orange : ShellColors.Green);

            float wide = (page.W - gap) / 2f, tall = (page.H - top - gap) / 2f;
            var map = page.Card(0f, top, wide, tall, "城防图", "peaks", cities.Count + " 城，点城定位");
            var posts = page.Card(wide + gap, top, wide, tall, "驻军与通航", "tower", ports > 0 ? "受阻的港口在前" : "按驻军人数");
            var training = page.Card(0f, top + tall + gap, wide, tall, "军事建筑与训练", "factory", "共 " + forces.BuiltCounts.Sum() + " 座");
            var drill = page.Card(wide + gap, top + tall + gap, wide, tall, "演武场", "swords", "独立编制，不计战损");
            if (cities.Count == 0)
            {
                map.Empty("city", "暂无可驻守的城池");
                posts.Empty("shield", "尚无驻地");
            }
            else
            {
                DrawPostMap(map, world, realm, cities, access, revision);
                DrawPosts(posts, cities, access, ports, blocked, disputed);
            }
            DrawTraining(training, forces);
            DrawExercises(drill, realm, cities.Count > 0);
            return true;
        }

        static (string name, Color32 colour) PortMark(EePortAccess state) => state switch
        {
            EePortAccess.Blockaded => ("封锁", ShellColors.Red),
            EePortAccess.Contested => ("争夺", ShellColors.Orange),
            EePortAccess.Open => ("畅通", ShellColors.Green),
            _ => ("内陆", ShellColors.Cyan)
        };

        void DrawPostMap(Pane card, EmpireWorld world, Realm realm, List<City> cities, Dictionary<int, EePortAccess> access, int revision)
        {
            if (militaryMap == null || !ReferenceEquals(militaryWorld, world))
            {
                militaryWorld = world;
                militaryMap = new MapPicker(world.Map, (int)card.W - 4, (int)card.H - 56) { HarmonizeColors = false };
                militaryAim = null;
            }
            bool repaint = militaryAim == realm && revision != militaryColours;
            militaryColours = revision;
            var map = AimedMap(ref militaryMap, ref militaryWorld, ref militaryAim, world, realm, cities.SelectMany(c => c.Tiles), .35f,
                tile => access.ContainsKey(world.TileCity[tile]) ? world.TileCity[tile] : -1,
                id =>
                {
                    // During a drag, the old hit map may still reference a city that changed hands.
                    if (!access.TryGetValue(id, out var port)) return default;
                    var c = world.Cities[id];
                    if (!c.Alive || c.Realm != realm) return default;
                    return new MapPicker.Look { Fill = PortMark(port).colour, Label = c.Name, Clickable = true,
                        Edge = c.IsCapital() ? MapPicker.Edge.Gold : MapPicker.Edge.Plain, CapitalTilePlusOne = c.IsCapital() ? c.Tile + 1 : 0 };
                }, id => FocusCoreTile(world.Cities[id].Tile));
            // Fleet movements can change a blockade more than once per month.
            if (repaint) map.ForceRedraw();
            PlaceMap(card, 0f, 0f, map);
            ShellLegend(card, 0f, card.H - 48f, (ShellColors.Cyan, "内陆"), (ShellColors.Green, "畅通"),
                (ShellColors.Orange, "争夺"), (ShellColors.Red, "封锁"));
            card.Text("滚轮缩放 · 拖动平移", card.W - 160f, card.H - 48f, 160f, 20f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
            var largest = cities.OrderByDescending(c => c.Warriors()).First();
            card.Text(largest.Warriors() == 0 ? "各城均无驻军" : largest.Name + " 驻军最多，共 " + largest.Warriors().ToString("N0") + " 人",
                0f, card.H - 24f, card.W, 24f, ShellColors.Orange, 14f);
        }

        void DrawPosts(Pane card, List<City> cities, Dictionary<int, EePortAccess> access, int ports, int blocked, int disputed)
        {
            var sorted = cities.OrderByDescending(c => access[c.Id]).ThenByDescending(c => c.Warriors()).ToList();
            float most = Math.Max(1, cities.Max(c => c.Warriors()));
            card.Text("城池", 8f, 0f, 120f, 22f, ShellColors.Muted, 13f);
            card.Text("通航", 144f, 0f, 60f, 22f, ShellColors.Muted, 13f);
            card.Text("驻军人数", card.W - 108f, 0f, 100f, 22f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
            const float step = 32f;
            float height = card.H - 56f;
            card.Fill(0f, 24f, card.W, height, ShellColors.Cell);
            var list = card.Scroll(0f, 24f, card.W, height, step * sorted.Count, "posts");
            for (int i = 0; i < sorted.Count; i++)
            {
                var c = sorted[i];
                float y = step * i;
                var (label, ink) = PortMark(access[c.Id]);
                int men = c.Warriors();
                list.Text(c.Name, 8f, y, 120f, step, c.IsCapital() ? ShellColors.Gold : ShellColors.Text, 15f);
                list.Fill(130f, y + 12f, 8f, 8f, ink);
                list.Text(label, 144f, y, 54f, step, ink, 14f);
                list.Bar(208f, y + 12f, list.W - 312f, 8f, (men / most, ShellColors.Cyan));
                list.Text(men.ToString("N0"), list.W - 100f, y, 92f, step, ShellColors.Text, 15f, TextAnchor.MiddleRight);
                list.Hit(0f, y, list.W, step, () => FocusCoreTile(c.Tile), c.Name, "定位到这座城");
            }
            string verdict = ports == 0 ? "境内没有海港" : blocked + disputed == 0 ? $"全部 {ports} 处港口均可通航"
                : $"{blocked} 处遭封锁，{disputed} 处争夺中，{ports - blocked - disputed} 处畅通";
            card.Text(verdict, 0f, card.H - 24f, card.W, 24f, ShellColors.Orange, 14f);
        }

        static void DrawTraining(Pane card, EeRealmMilitarySummary forces)
        {
            card.Text("设施", 8f, 0f, 176f, 22f, ShellColors.Muted, 13f);
            card.Text("数量", 164f, 0f, 64f, 22f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
            card.Text("平均训练进度", card.W - 136f, 0f, 128f, 22f, ShellColors.Muted, 13f, TextAnchor.MiddleRight);
            card.Fill(0f, 24f, card.W, card.H - 56f, ShellColors.Cell);
            int active = 0;
            float leading = -1f;
            string closest = null;
            for (int i = 0; i < forces.BuiltCounts.Length; i++)
            {
                int count = forces.BuiltCounts[i], tier = forces.MaxLevels[i];
                string name = EeUnitCatalog.BuildingName((EeMilitaryBuildingKind)i, tier > 0 ? tier : forces.EpochTier);
                float progress = Mathf.Clamp01(forces.AvgTrainProgress[i]);
                float y = 26f + i * 32f;
                if (count > 0)
                {
                    active++;
                    if (progress > leading) { leading = progress; closest = name; }
                }
                card.Text(name, 8f, y, 156f, 28f, count > 0 ? ShellColors.Text : ShellColors.Muted, 15f);
                card.Text(count > 0 ? count + " 座" : "未建", 164f, y, 64f, 28f, count > 0 ? ShellColors.Gold : ShellColors.Muted, 14f, TextAnchor.MiddleRight);
                card.Bar(248f, y + 10f, card.W - 312f, 8f, (progress, ShellColors.For));
                card.Text(count > 0 ? Mathf.RoundToInt(100 * progress) + "%" : "—", card.W - 56f, y, 48f, 28f,
                    count > 0 ? ShellColors.Text : ShellColors.Muted, 14f, TextAnchor.MiddleRight);
            }
            card.Text(active == 0 ? "各城尚未建成军事设施" : leading <= 0 ? $"已建成 {active} 类设施，本轮训练进度均为零"
                : $"{closest} 的平均训练进度最高，已达 {leading * 100:0}%",
                0f, card.H - 24f, card.W, 24f, ShellColors.Orange, 14f);
        }

        void DrawExercises(Pane card, Realm realm, bool hasSite)
        {
            var lessons = (RtsFieldExercise[])Enum.GetValues(typeof(RtsFieldExercise));
            float wide = (card.W + 4f) / lessons.Length - 4f;
            string unavailable = !hasSite ? "该国尚无可用的驻地" : !townDemo || Busy || realm.World != townDemo.Empire ? "等待地图加载完毕"
                : townDemo.ActiveFieldBattle != null ? "请先退出当前战场" : null;
            card.Text("选择演练项目", 0f, 0f, card.W, 24f, ShellColors.Text, 15f);
            for (int i = 0; i < lessons.Length; i++)
            {
                var lesson = lessons[i];
                var (icon, focus, tip) = lesson switch
                {
                    RtsFieldExercise.Spears => ("shield", "拒止", "矛兵在前，投石手在后，阻挡游骑突击。"),
                    RtsFieldExercise.Combined => ("swords", "包抄", "步兵牵制正面，弩手压制，骑兵绕袭侧后。"),
                    RtsFieldExercise.Powder => ("rifle_shells", "齐射", "把握轮射和装填的间隙，观察方阵如何拒马。"),
                    RtsFieldExercise.Fleet => ("sailboat", "制海", "护卫舰和主力舰在远海交锋，观察舰载机进攻。"),
                    _ => ("anchor", "抢滩", "在舰炮和航空兵掩护下突破岸防，夺取滩头。")
                };
                var tile = card.Sub((wide + 4f) * i, 32f, wide, 136f);
                tile.Root.name = "field-drill-" + lesson;
                tile.Tile(0f, 0f, wide, tile.H, icon, TownCivilizationDemo.ExerciseName(lesson), focus,
                    unavailable == null ? ShellColors.Cyan : ShellColors.Locked, enabled: unavailable == null,
                    action: unavailable == null ? (Action)(() => RequestExercise(realm, lesson)) : null, body: unavailable ?? tip);
            }
            card.Text("使用演练部队，不征召居民，不消耗装备，也不改变科技。", 0f, 180f, card.W, 24f, ShellColors.Muted, 14f);
            card.Text(unavailable ?? "入场后先看阵形，按「开战」开始演练", 0f, card.H - 24f, card.W, 24f, ShellColors.Orange, 14f);
        }
    }
}
