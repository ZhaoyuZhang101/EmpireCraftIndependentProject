using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed class TownDemoHud
    {
        public readonly VisualElement Root;
        readonly VisualElement status, inspector, fill, track, controls;
        readonly Label name, realmName, work, personName, personInfo, personTask, personLoads, selected;
        readonly Button pause, rate, restart;
        readonly List<Label> cities = new List<Label>(), parties = new List<Label>();
        readonly List<DebateBubbleSlot> debateBubbles = new List<DebateBubbleSlot>();
        readonly List<Rect> occupied = new List<Rect>();
        int cityCount, partyCount, bubbleCount;

        sealed class DebateBubbleSlot
        {
            public VisualElement Container;
            public VisualElement Tail;
            public Label Tag;
            public Label Title;
            public Label Sub;
            public Action OnClick;
        }

        public TownDemoHud(VisualElement viewport, TownCivilizationDemo owner)
        {
            Root = new VisualElement { name = "townMapLayer", pickingMode = PickingMode.Ignore };
            Root.AddToClassList("town-screen");
            Root.styleSheets.Add(Resources.Load<StyleSheet>("ORBIS/CivilizationDemo/TownDemo"));
            viewport.Insert(0, Root);
            status = Box(Root, "town-status");
            realmName = Text(status, "town-context");
            name = Text(status, "town-title");
            work = Text(status, "town-work");
            track = Box(status, "town-track"); fill = Box(track, "town-fill");
            controls = Box(status, "town-controls");
            Action(controls, "仓库", owner.ToggleWarehouse);
            pause = Action(controls, "暂停劳作", owner.TogglePause);
            rate = Action(controls, "1×", owner.CycleRate);
            restart = Action(controls, "从议事厅重建", owner.Restart);
            inspector = Box(Root, "town-inspector");
            var row = Box(inspector, "town-row");
            personName = Text(row, "town-actor-title");
            Action(row, "关闭", owner.ClearSelection);
            personInfo = Text(inspector, "town-summary");
            personTask = Text(inspector, "town-work");
            personLoads = Text(inspector, "town-secondary");
            selected = Text(Root, "town-person-pin");
            Visible(status, false); Visible(inspector, false); Visible(selected, false);
            // Let unadorned map pixels and all nameplates use the native map gestures.
            controls.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            row.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
        }

        static VisualElement Box(VisualElement parent, string cls)
        {
            var el = new VisualElement { pickingMode = PickingMode.Ignore }; el.AddToClassList(cls);
            parent.Add(el); return el;
        }

        static Label Text(VisualElement parent, string cls)
        {
            var el = new Label { pickingMode = PickingMode.Ignore }; el.AddToClassList(cls);
            parent.Add(el); return el;
        }

        static Button Action(VisualElement parent, string title, Action callback)
        {
            var button = new Button(callback) { text = title };
            button.AddToClassList("town-action"); parent.Add(button); return button;
        }

        static void Visible(VisualElement el, bool visible)
        {
            var value = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (el.style.display.value != value || el.style.display.keyword != StyleKeyword.Undefined) el.style.display = value;
        }

        public void BeginPins()
        {
            cityCount = partyCount = bubbleCount = 0;
            occupied.Clear();
        }

        Vector2 Local(Vector2 screen)
        {
            var point = RuntimePanelUtils.ScreenToPanel(Root.panel, new Vector2(screen.x, Screen.height - screen.y));
            return Root.WorldToLocal(point);
        }

        public void Pin(bool isCity, string caption, Vector2 screen, float lift)
        {
            if (Root.panel == null) return;
            var pos = Local(screen);
            pos.y += lift;
            float width = Mathf.Clamp(caption.IndexOf('\n') >= 0 ? 104 : caption.Length * 14 + 14, 40, 155);
            float height = isCity ? 22 : 35;
            var rect = new Rect(pos.x - width * .5f, pos.y - (isCity ? height : 0), width, height);
            if (rect.xMin < 2 || rect.xMax > Root.layout.width - 2 || rect.yMin < 1 || rect.yMax > Root.layout.height) return;
            for (int i = 0; i < occupied.Count; i++)
                if (occupied[i].Overlaps(rect)) return;
            occupied.Add(rect);
            var list = isCity ? cities : parties;
            int index = isCity ? cityCount++ : partyCount++;
            if (index == list.Count) list.Add(Text(Root, isCity ? "town-city-pin" : "town-party-pin"));
            var label = list[index];
            if (label.text != caption) label.text = caption;
            Visible(label, true);
            label.style.left = pos.x; label.style.top = pos.y;
        }

        public void PinDebateBubble(string title, string sub, bool isExchange, Vector2 screen, Action onClick)
        {
            if (Root.panel == null || onClick == null) return;
            var pos = Local(screen);
            const float width = 232f, height = 46f;
            float left = Mathf.Clamp(pos.x - width * .5f, 8f, Mathf.Max(8f, Root.layout.width - width - 8f));
            float top = Mathf.Clamp(pos.y - height - 14f, 8f, Mathf.Max(8f, Root.layout.height - height - 16f));
            var rect = new Rect(left, top, width, height);
            occupied.Add(rect);

            int idx = bubbleCount++;
            if (idx == debateBubbles.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.overflow = Overflow.Visible;
                box.style.backgroundColor = (Color)new Color32(28, 21, 17, 242);
                box.style.borderTopWidth = 2;
                box.style.borderBottomWidth = 2;
                box.style.borderLeftWidth = 4;
                box.style.borderRightWidth = 2;
                box.style.paddingLeft = 8;
                box.style.paddingRight = 8;
                box.style.paddingTop = 4;
                box.style.paddingBottom = 5;

                var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.alignItems = Align.Center;
                topRow.style.marginBottom = 2;

                var tag = new Label("") { pickingMode = PickingMode.Ignore };
                tag.style.fontSize = 10;
                tag.style.color = (Color)new Color32(246, 237, 218, 255);
                tag.style.paddingLeft = 4;
                tag.style.paddingRight = 4;
                tag.style.marginRight = 5;
                topRow.Add(tag);

                var ttl = new Label("") { pickingMode = PickingMode.Ignore };
                ttl.style.fontSize = 11;
                ttl.style.color = (Color)new Color32(244, 212, 128, 255);
                ttl.style.overflow = Overflow.Hidden;
                ttl.style.whiteSpace = WhiteSpace.NoWrap;
                ttl.style.textOverflow = TextOverflow.Ellipsis;
                ttl.style.flexShrink = 1;
                topRow.Add(ttl);
                box.Add(topRow);

                var subLbl = new Label("") { pickingMode = PickingMode.Ignore };
                subLbl.style.fontSize = 10;
                subLbl.style.color = (Color)new Color32(214, 202, 184, 255);
                subLbl.style.overflow = Overflow.Hidden;
                subLbl.style.whiteSpace = WhiteSpace.NoWrap;
                subLbl.style.textOverflow = TextOverflow.Ellipsis;
                box.Add(subLbl);

                var tail = new VisualElement { pickingMode = PickingMode.Ignore };
                tail.style.position = Position.Absolute;
                tail.style.width = 10;
                tail.style.height = 10;
                tail.style.bottom = -6;
                box.Add(tail);

                var slot = new DebateBubbleSlot { Container = box, Tail = tail, Tag = tag, Title = ttl, Sub = subLbl };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                debateBubbles.Add(slot);
            }

            var b = debateBubbles[idx];
            b.OnClick = onClick;
            Color accent = isExchange ? new Color32(94, 174, 124, 255) : new Color32(218, 172, 74, 255);
            b.Container.style.borderTopColor = accent;
            b.Container.style.borderBottomColor = accent;
            b.Container.style.borderRightColor = accent;
            b.Container.style.borderLeftColor = accent;
            b.Tail.style.backgroundColor = accent;
            b.Tail.style.left = Mathf.Round(Mathf.Clamp(pos.x - left - 5f, 18f, width - 28f));
            b.Tag.style.backgroundColor = isExchange ? (Color)new Color32(46, 108, 74, 255) : (Color)new Color32(148, 56, 44, 255);
            b.Tag.text = isExchange ? "会讲" : "辩论";
            b.Title.text = title;
            b.Sub.text = sub;
            b.Container.tooltip = "点击进入学院室内观看双方学者互相发言";
            b.Container.style.left = Mathf.Round(left);
            b.Container.style.top = Mathf.Round(top);
            Visible(b.Container, true);
        }

        public void EndPins()
        {
            for (int i = cityCount; i < cities.Count; i++) Visible(cities[i], false);
            for (int i = partyCount; i < parties.Count; i++) Visible(parties[i], false);
            for (int i = bubbleCount; i < debateBubbles.Count; i++) Visible(debateBubbles[i].Container, false);
        }

        public void Detail(TownDemoView view, int personIndex, bool paused, int speed, Camera camera, HarvestStockpile stock, bool showStore)
        {
            Visible(status, view != null);
            var person = view != null && personIndex >= 0 ? view.Town.People[personIndex] : null;
            Visible(inspector, view != null && (showStore || person != null)); Visible(selected, person != null && !person.HiddenInside);
            if (view == null) return;
            var site = view.Site;
            var town = view.Town;
            restart.text = site.Village ? "从村舍重建" : "从议事厅重建";
            realmName.text = site.Realm + (site.Village ? "  /  村落" : "  /  城邑");
            name.text = site.Name;
            var lot = town.Current;
            work.text = lot == null ? town.Completed + " 座建筑已落成" :
                "营建" + lot.Name + "  " + Mathf.FloorToInt(lot.Progress * 100) + "%   ·   已建 " + town.Completed + "/" + town.Lots.Length;
            if (town.IsNight)
            {
                int sleeping = 0;
                foreach (var resident in town.People) if (resident.Sleeping) sleeping++;
                work.text = $"夜间 · {sleeping}/{town.People.Length} 位居民已回屋";
            }
            Visible(track, lot != null && !town.IsNight);
            if (lot != null) fill.style.width = Length.Percent(lot.Progress * 100);
            pause.text = paused ? "继续劳作" : "暂停劳作";
            rate.text = speed + "×";
            if (showStore && stock != null)
            {
                personName.text = "仓库";
                personInfo.text = site.Village ? site.Name + " · 村庄交货处" : site.Name + " · 城市仓储";
                personTask.text = $"谷物 {stock.Grain}　果实 {stock.Fruit}　肉食 {stock.Meat}";
                personLoads.text = $"木材 {stock.Wood}　兽皮 {stock.Pelts}";
                return;
            }
            if (person == null) return;
            personName.text = selected.text = person.Name;
            personInfo.text = person.Trade + "  ·  " + person.Age + " 岁  ·  " + site.Name;
            personTask.text = town.Describe(person);
            var load = person.Carrying;
            personLoads.text = load.IsEmpty ? "当前空手" : "携带　" + TownSettlement.CargoLabel(load);
            if (person.HiddenInside) return;
            var actor = view.Actors[personIndex].transform;
            var point = camera.WorldToScreenPoint(actor.TransformPoint(Vector3.up * 1.85f));
            var local = Local(point);
            Visible(selected, point.z > 0 && Root.contentRect.Contains(local));
            selected.style.left = local.x; selected.style.top = local.y - 2;
        }
    }
}
