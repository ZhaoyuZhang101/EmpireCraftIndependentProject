using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal sealed class ImperialDomainView : VisualElement, IDisposable
    {
        public readonly EmpireWorld World;
        public readonly Empire Empire;
        readonly MapPicker picker;
        readonly VisualElement roster;
        readonly Label title, legend;
        readonly HashSet<int> members = new HashSet<int>();
        readonly Dictionary<int, VisualElement> rows = new Dictionary<int, VisualElement>();
        Label detail;
        int selected = -1, hovered = -1, rosterRevision;

        public ImperialDomainView(EmpireWorld world, Empire empire)
        {
            World = world;
            Empire = empire;
            name = "ecImperialDomain";
            var head = Arc.PageHead("", "帝国疆域");
            title = head.Q<Label>(className: "ec-phead-t");
            Add(head);
            var mapCard = Arc.Card();
            picker = new MapPicker(world.Map, 560, 252);
            picker.EnableDomainOverlay();
            picker.Root.AddToClassList("ec-domain-map");
            picker.HarmonizeColors = false;
            picker.KeyAt = tile => FlatWorldApp.EffectiveRealmAt(world, tile)?.Id ?? -1;
            picker.SubKeyAt = tile => world.TileCity[tile];
            picker.KeyFromSubKey = id => world.Cities[id].Realm is Realm r && r.Alive ? r.Id : -1;
            picker.IsWater = tile => !world.Claimable(tile);
            picker.LookOf = LookOf;
            picker.Hover = HoverRealm;
            picker.Pick = id => SelectRealm(id, fromMap: true);
            mapCard.Add(picker.Root);
            legend = Hud.Text("", "ec-hint");
            mapCard.Add(legend);
            Add(mapCard);
            var card = Arc.InfoCard("京师与封臣", null);
            roster = Arc.ListBlock();
            card.Add(roster);
            Add(card);
            Refresh();
        }

        public void Refresh()
        {
            var core = Empire.CoreKingdom;
            title.text = Empire.GetEmpireFullName();
            var realms = World.LiveRealms.Where(r => r.Alive && (r == core || EmpireMembershipService.MapEmpire(r) == Empire))
                .OrderByDescending(r => r == core).ThenBy(r => r.Id).ToList();

            // HUD refreshes every second. Invalidate political geometry only for changes that affect the map.
            var revision = new HashCode();
            foreach (var r in realms)
            {
                revision.Add(r.Id); revision.Add(r.Color); revision.Add(r.Name);
                revision.Add(r.Cities.Count); revision.Add(Role(r));
            }
            revision.Add(core.Id); revision.Add(core.Capital?.Tile ?? -1);
            int next = revision.ToHashCode();
            bool membershipChanged = members.Count != realms.Count || realms.Any(r => !members.Contains(r.Id));
            bool changed = membershipChanged || next != rosterRevision;
            if (changed)
            {
                rosterRevision = next;
                members.Clear(); rows.Clear(); roster.Clear(); detail = null;
                foreach (var r in realms)
                {
                    int id = r.Id;
                    members.Add(id);
                    var row = Arc.ListRow(roster, r.Name, Arc.Badge(Role(r), r == core ? "y" : "m"),
                        r.Cities.Count + " 城", dot: Hud.Rgb(r.Color), click: () => SelectRealm(id, fromMap: false));
                    row.name = "ecDomainRealm_" + id;
                    rows.Add(id, row);
                }
                if (!members.Contains(selected)) selected = -1;
                hovered = -1;
            }
            picker.DataRevision = HashCode.Combine(next, World.TerritoryRevision, WildernessSystem.Version);
            if (membershipChanged) picker.FrameDomain();
            else if (changed) picker.ForceRedraw();
            else picker.Redraw();
            UpdateDetail();
            UpdateLegend();
        }

        string Role(Realm r) => r == Empire.CoreKingdom ? "中央直辖" :
            EmpireMembershipService.BelongsTo(Empire, r) ? "成员国" : "封建附庸";

        MapPicker.Look LookOf(int id)
        {
            if (!members.Contains(id)) return new MapPicker.Look { Fill = new Color32(173, 172, 158, 255) };
            var realm = World.Realms[id];
            var capital = realm == Empire.CoreKingdom ? realm.Capital : null;
            return new MapPicker.Look
            {
                Fill = Hud.Rgb(realm.Color), InDomain = true, Clickable = true, Label = realm.Name,
                CapitalTilePlusOne = capital != null && capital.Alive ? capital.Tile + 1 : 0
            };
        }

        void HoverRealm(int id)
        {
            if (hovered == id) return;
            if (rows.TryGetValue(hovered, out var previous)) previous.RemoveFromClassList("ec-domain-hover");
            hovered = id;
            if (rows.TryGetValue(id, out var row)) row.AddToClassList("ec-domain-hover");
            UpdateLegend();
        }

        void UpdateLegend()
        {
            var capital = Empire.CoreKingdom.Capital;
            string selection = hovered >= 0 ? World.Realms[hovered].Name + " · " + Role(World.Realms[hovered]) : "点击境内国家可展开名册";
            legend.text = $"红线为帝国疆界　★ 京师 · {(capital != null && capital.Alive ? capital.Name : "未定")}　　{selection}";
        }

        void SelectRealm(int id, bool fromMap)
        {
            if (!rows.ContainsKey(id)) return;
            if (rows.TryGetValue(selected, out var previous)) previous.RemoveFromClassList("ec-domain-open");
            detail?.RemoveFromHierarchy(); detail = null;
            selected = !fromMap && selected == id ? -1 : id;
            UpdateDetail();
            if (fromMap && detail != null)
            {
                var target = detail;
                target.schedule.Execute(() => target.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(target));
            }
        }

        void UpdateDetail()
        {
            if (!rows.TryGetValue(selected, out var row)) return;
            var r = World.Realms[selected];
            if (detail == null)
            {
                row.AddToClassList("ec-domain-open");
                detail = Hud.Text("", "ec-domain-detail");
                detail.name = "ecDomainDetails_" + selected;
                roster.Insert(roster.IndexOf(row) + 1, detail);
            }
            var ruler = r.Ruler != null && r.Ruler.Alive ? World.FullName(r.Ruler) : "空位";
            detail.text = $"都城　{r.Capital?.Name ?? "未定"}　　 统治者　{ruler}　　 人口　{Arc.Count(r.PopulationCount())}";
        }

        public void Dispose() => picker.Dispose();
    }
}
