using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Pure C# deterministic visual tree layout engine for AW3 / EmpireCraft political structures:
    //   1) Central Court Organization Tree (中枢官制树: 君主 -> 三公宰执 -> 诸卿/边镇/民州)
    //   2) Local Administration Tree       (地方官署树: 中央朝廷 -> 民州/军府 -> 三槽属官)
    //   3) Imperial/Royal Harem Tree       (后宫世系树: 君主 -> 皇后/固定妃席 -> 嫡出/庶出子嗣)
    //   4) Suzerain & Vassal Tree          (帝国藩属树: 宗主帝国 -> 封国/藩镇/朝贡/属城)
    // Zero UnityEngine dependencies, cycle-safe, guaranteed zero-overlap 2D pixel geometry.
    public enum AW3OrgTreeKind : byte
    {
        CentralCourt = 0,
        LocalBureaus = 1,
        ImperialHarem = 2,
        VassalHierarchy = 3
    }

    public sealed class AW3OrgTreeNode
    {
        public string NodeId = "";
        public string ParentId = "";
        public string TopLabel = "";     // Compact top-left label (e.g. "三公 · 正一品", "民州", "中宫主位")
        public string BadgeText = "";    // Compact top-right badge (e.g. "丞相", "军府", "嫡出", "虚席")
        public string BadgeTone = "c";   // y / g / c / o / r / m
        public string Title = "";        // Main line (e.g. holder name or bureau/realm name)
        public string SubLeft = "";      // Bottom-left meta (e.g. "光禄大夫", "署效 88%", "蒙氏")
        public string SubRight = "";     // Bottom-right aligned meta (e.g. "政绩 9", "3/3 席", "宠82")
        public uint AccentRgb = 0xD6AC4Eu;
        public bool IsPrimarySpine;
        public bool IsVacant;
        public bool IsDeceased;
        public int PersonId = -1;
        public int CityId = -1;
        public int RealmId = -1;
        public string OfficeId = "";

        public int Depth;
        public float X;
        public float Y;
        public float Width;
        public float Height;
        public List<string> Children = new List<string>();
    }

    public sealed class AW3OrgTreeEdge
    {
        public string ParentId = "";
        public string ChildId = "";
        public float FromX;
        public float FromY;
        public float MidY;
        public float ToX;
        public float ToY;
        public bool IsPrimarySpine;
    }

    public sealed class AW3OrgTreeModel
    {
        public AW3OrgTreeKind Kind;
        public string Title = "";
        public float CanvasWidth;
        public float CanvasHeight;
        public int MaxDepth;
        public List<AW3OrgTreeNode> Nodes = new List<AW3OrgTreeNode>();
        public List<AW3OrgTreeEdge> Edges = new List<AW3OrgTreeEdge>();
        public Dictionary<string, AW3OrgTreeNode> ById = new Dictionary<string, AW3OrgTreeNode>(StringComparer.Ordinal);
    }

    public static class AW3OrgTreeLayout
    {
        public const float DefaultNodeWidth = 128f;
        public const float DefaultNodeHeight = 64f;
        public const float DefaultGapX = 12f;
        public const float DefaultGapY = 28f;
        public const float DefaultPadX = 14f;
        public const float DefaultPadY = 12f;

        const uint ColorGold = 0xD6AC4Eu;
        const uint ColorCivil = 0x5BA8C4u;
        const uint ColorMilitary = 0xC85A46u;
        const uint ColorCensor = 0xB8874Au;
        const uint ColorHarem = 0xC46A84u;
        const uint ColorMuted = 0x6B5F58u;

        // ---------- 1. Central Court Organization Tree (中枢官制树) ----------

        public static AW3OrgTreeModel BuildCentralCourtTree(
            EmpireWorld w, Realm realm,
            float nodeWidth = DefaultNodeWidth, float nodeHeight = DefaultNodeHeight,
            float gapX = DefaultGapX, float gapY = DefaultGapY)
        {
            var nodes = new List<AW3OrgTreeNode>();
            if (w == null || realm == null || !realm.Alive)
                return Layout(AW3OrgTreeKind.CentralCourt, "中枢官制树", nodes, nodeWidth, nodeHeight, gapX, gapY);

            var snap = AW3CourtAdapter.GetRealmSnapshot(w, realm.Id);
            var officials = AW3CourtAdapter.GetRealmOfficials(w, realm.Id, activeOnly: true);
            var byOffice = new Dictionary<string, AW3OfficialCareerRecord>(StringComparer.Ordinal);
            for (int i = 0; i < officials.Count; i++)
            {
                var o = officials[i];
                if (!string.IsNullOrEmpty(o.CurrentOfficeId) && !byOffice.ContainsKey(o.CurrentOfficeId))
                    byOffice[o.CurrentOfficeId] = o;
            }

            string headTitle = snap != null && snap.Tier == AW3RealmCourtTier.Empire ? "皇帝"
                : snap != null && snap.Tier == AW3RealmCourtTier.Kingdom ? "国王" : "国君";
            var ruler = realm.Ruler;
            string rulerName = ruler != null && ruler.Alive ? AW3SchoolAdapter.ScholarDisplayName(w, ruler.Id) : "摄政";

            nodes.Add(new AW3OrgTreeNode
            {
                NodeId = "ruler",
                ParentId = "",
                TopLabel = realm.Name + "中枢",
                BadgeText = headTitle,
                BadgeTone = "y",
                Title = rulerName,
                SubLeft = snap != null && snap.Tier == AW3RealmCourtTier.Empire ? "帝国朝廷" : "诸侯朝廷",
                SubRight = snap != null ? $"中枢{snap.CentralFilled}/{snap.CentralSlots}" : "",
                AccentRgb = ColorGold,
                IsPrimarySpine = true,
                PersonId = ruler != null ? ruler.Id : -1,
                RealmId = realm.Id
            });

            AW3OrgTreeNode MakeCentralOfficeNode(string officeId, string parentId, bool spine, uint fallbackAccent)
            {
                var def = AW3CourtCatalog.FindOffice(officeId);
                string title = def != null ? def.Title : officeId;
                byOffice.TryGetValue(officeId, out var holder);
                bool occupied = holder != null && holder.Active;
                uint accent = fallbackAccent;
                if (occupied && !string.IsNullOrEmpty(holder.SchoolId))
                {
                    var sDef = AW3SchoolCatalog.FindSchool(holder.SchoolId);
                    if (sDef != null) accent = sDef.ColorRgb;
                }
                else if (!occupied) accent = ColorMuted;

                return new AW3OrgTreeNode
                {
                    NodeId = "off_" + officeId,
                    ParentId = parentId,
                    TopLabel = occupied ? AW3CourtRules.FormatRankGrade(holder.Rank) : "待补缺",
                    BadgeText = title,
                    BadgeTone = !occupied ? "m" : (def != null && def.Track == AW3CareerTrack.Military ? "o" : (spine ? "y" : "c")),
                    Title = occupied ? holder.PersonName : "虚席以待",
                    SubLeft = occupied ? AW3CourtRules.FormatNamedRank(holder.Track, holder.Rank) : (def != null && !string.IsNullOrEmpty(def.PreferredSchoolId) ? "宜" + AW3SchoolCatalog.SchoolShortName(def.PreferredSchoolId) : "中枢席"),
                    SubRight = occupied ? (holder.Track == AW3CareerTrack.Military ? $"勋{holder.MilitaryMerit}" : $"绩{holder.CivilMerit:0}") : "空缺",
                    AccentRgb = accent,
                    IsPrimarySpine = spine && occupied,
                    IsVacant = !occupied,
                    PersonId = occupied ? holder.PersonId : -1,
                    RealmId = realm.Id,
                    OfficeId = officeId
                };
            }

            // Tier 1: Three Ducal Core Pillars (三公宰执)
            nodes.Add(MakeCentralOfficeNode("chancellor", "ruler", true, ColorGold));
            nodes.Add(MakeCentralOfficeNode("marshal", "ruler", false, ColorMilitary));
            nodes.Add(MakeCentralOfficeNode("censor", "ruler", false, ColorCensor));

            // Tier 2 under 丞相: Three Ministerial Chiefs (大司农 / 太常卿 / 将作大匠)
            nodes.Add(MakeCentralOfficeNode("hubu", "off_chancellor", false, ColorCivil));
            nodes.Add(MakeCentralOfficeNode("libu", "off_chancellor", false, ColorGold));
            nodes.Add(MakeCentralOfficeNode("gongbu", "off_chancellor", false, ColorCivil));

            // Tier 2 under 大司马: Top frontier Military Commanderies (边镇军府都督)
            var bureaus = AW3CourtAdapter.GetRealmBureaus(w, realm.Id);
            var milBureaus = bureaus.Where(b => b.Kind == AW3BureauKind.MilitaryCommandery).Take(2).ToList();
            for (int i = 0; i < milBureaus.Count; i++)
            {
                var b = milBureaus[i];
                var lead = b.Slots.Count > 0 ? b.Slots[0] : null;
                bool occ = lead != null && lead.HolderPersonId >= 0;
                nodes.Add(new AW3OrgTreeNode
                {
                    NodeId = "mil_b_" + b.CityId,
                    ParentId = "off_marshal",
                    TopLabel = "边镇军府",
                    BadgeText = "都督",
                    BadgeTone = occ ? "o" : "m",
                    Title = occ ? lead.HolderName : "虚席",
                    SubLeft = b.CityName,
                    SubRight = $"效{b.Efficiency:0}%",
                    AccentRgb = occ ? ColorMilitary : ColorMuted,
                    IsVacant = !occ,
                    PersonId = occ ? lead.HolderPersonId : -1,
                    CityId = b.CityId,
                    RealmId = realm.Id
                });
            }

            // Tier 2 under 御史大夫: Top Civil Prefecture Governors (民州太守)
            var civBureaus = bureaus.Where(b => b.Kind == AW3BureauKind.CivilPrefecture).Take(2).ToList();
            for (int i = 0; i < civBureaus.Count; i++)
            {
                var b = civBureaus[i];
                var lead = b.Slots.Count > 0 ? b.Slots[0] : null;
                bool occ = lead != null && lead.HolderPersonId >= 0;
                nodes.Add(new AW3OrgTreeNode
                {
                    NodeId = "civ_b_" + b.CityId,
                    ParentId = "off_censor",
                    TopLabel = "内地民州",
                    BadgeText = "太守",
                    BadgeTone = occ ? "c" : "m",
                    Title = occ ? lead.HolderName : "虚席",
                    SubLeft = b.CityName,
                    SubRight = $"效{b.Efficiency:0}%",
                    AccentRgb = occ ? ColorCivil : ColorMuted,
                    IsVacant = !occ,
                    PersonId = occ ? lead.HolderPersonId : -1,
                    CityId = b.CityId,
                    RealmId = realm.Id
                });
            }

            return Layout(AW3OrgTreeKind.CentralCourt, realm.Name + " · 中枢官制树", nodes, nodeWidth, nodeHeight, gapX, gapY);
        }

        // ---------- 2. Local Administration Tree (中央 -> 民州/军府 -> 三槽属官树) ----------

        public static AW3OrgTreeModel BuildLocalBureausTree(
            EmpireWorld w, Realm realm, int bureauFilter = 0, int selectedCityId = -1,
            float nodeWidth = DefaultNodeWidth, float nodeHeight = DefaultNodeHeight,
            float gapX = DefaultGapX, float gapY = DefaultGapY)
        {
            var nodes = new List<AW3OrgTreeNode>();
            if (w == null || realm == null || !realm.Alive)
                return Layout(AW3OrgTreeKind.LocalBureaus, "地方官署树", nodes, nodeWidth, nodeHeight, gapX, gapY);

            var allBureaus = AW3CourtAdapter.GetRealmBureaus(w, realm.Id);
            var filtered = bureauFilter == 1
                ? allBureaus.Where(b => b.Kind == AW3BureauKind.CivilPrefecture).ToList()
                : bureauFilter == 2
                    ? allBureaus.Where(b => b.Kind == AW3BureauKind.MilitaryCommandery).ToList()
                    : allBureaus;

            string capName = realm.Capital != null && realm.Capital.Alive ? realm.Capital.Name : realm.Name;
            nodes.Add(new AW3OrgTreeNode
            {
                NodeId = "central_hub",
                ParentId = "",
                TopLabel = "中央统辖",
                BadgeText = allBureaus.Count + "署",
                BadgeTone = "y",
                Title = realm.Name + "朝廷",
                SubLeft = "都城 " + capName,
                SubRight = $"均效{(allBureaus.Count > 0 ? allBureaus.Average(x => x.Efficiency) : 0f):0}%",
                AccentRgb = ColorGold,
                IsPrimarySpine = true,
                RealmId = realm.Id
            });

            if (filtered.Count == 0)
                return Layout(AW3OrgTreeKind.LocalBureaus, realm.Name + " · 地方官署树", nodes, nodeWidth, nodeHeight, gapX, gapY);

            // Pick up to 4 bureaus (selected expanded with 3 slots + 3 sibling bureaus = <= 6 columns fitting viewport cleanly)
            var shown = new List<AW3CityBureauRecord>();
            var selected = filtered.FirstOrDefault(b => b.CityId == selectedCityId) ?? filtered[0];
            shown.Add(selected);
            for (int i = 0; i < filtered.Count && shown.Count < 4; i++)
                if (filtered[i].CityId != selected.CityId) shown.Add(filtered[i]);
            shown.Sort((a, b) =>
            {
                bool aSel = a.CityId == selected.CityId;
                bool bSel = b.CityId == selected.CityId;
                int c = bSel.CompareTo(aSel);
                if (c != 0) return c;
                c = b.Kind.CompareTo(a.Kind);
                return c != 0 ? c : a.CityId.CompareTo(b.CityId);
            });

            for (int i = 0; i < shown.Count; i++)
            {
                var b = shown[i];
                bool isSel = b.CityId == selected.CityId;
                bool isMil = b.Kind == AW3BureauKind.MilitaryCommandery;
                int staffed = b.Slots.Count(s => s.HolderPersonId >= 0);
                string bNodeId = "bureau_" + b.CityId;
                nodes.Add(new AW3OrgTreeNode
                {
                    NodeId = bNodeId,
                    ParentId = "central_hub",
                    TopLabel = isSel ? "展开中" : "点展开",
                    BadgeText = isMil ? "军府" : "民州",
                    BadgeTone = isMil ? "o" : "c",
                    Title = b.CityName,
                    SubLeft = $"效{b.Efficiency:0}%",
                    SubRight = $"{staffed}/{b.Slots.Count}席",
                    AccentRgb = isMil ? ColorMilitary : ColorCivil,
                    IsPrimarySpine = isSel,
                    CityId = b.CityId,
                    RealmId = realm.Id
                });

                // Expand the 3-slot official nodes directly under the selected bureau!
                if (isSel)
                {
                    for (int sIdx = 0; sIdx < b.Slots.Count; sIdx++)
                    {
                        var sl = b.Slots[sIdx];
                        bool occ = sl.HolderPersonId >= 0;
                        bool matched = occ && !string.IsNullOrEmpty(sl.PreferredSchoolId) &&
                                       string.Equals(sl.HolderSchoolId, sl.PreferredSchoolId, StringComparison.Ordinal);
                        uint slotAccent = ColorMuted;
                        if (occ)
                        {
                            var sDef = AW3SchoolCatalog.FindSchool(sl.HolderSchoolId);
                            slotAccent = sDef != null ? sDef.ColorRgb : (isMil ? ColorMilitary : ColorCivil);
                        }
                        string prefLabel = !string.IsNullOrEmpty(sl.PreferredSchoolId)
                            ? "宜" + AW3SchoolCatalog.SchoolShortName(sl.PreferredSchoolId) : "属官";
                        nodes.Add(new AW3OrgTreeNode
                        {
                            NodeId = $"slot_{b.CityId}_{sIdx}",
                            ParentId = bNodeId,
                            TopLabel = sl.OfficeTitle,
                            BadgeText = matched ? "契合" : (occ ? "在任" : "缺员"),
                            BadgeTone = matched ? "g" : (occ ? "c" : "r"),
                            Title = occ ? sl.HolderName : "虚席待补",
                            SubLeft = prefLabel,
                            SubRight = occ && !string.IsNullOrEmpty(sl.HolderSchoolId) ? AW3SchoolCatalog.SchoolShortName(sl.HolderSchoolId) : "—",
                            AccentRgb = slotAccent,
                            IsPrimarySpine = sIdx == 0 && occ,
                            IsVacant = !occ,
                            PersonId = occ ? sl.HolderPersonId : -1,
                            CityId = b.CityId,
                            RealmId = realm.Id,
                            OfficeId = sl.OfficeId
                        });
                    }
                }
            }

            return Layout(AW3OrgTreeKind.LocalBureaus, realm.Name + " · 地方州府管辖树", nodes, nodeWidth, nodeHeight, gapX, gapY);
        }

        // ---------- 3. Imperial/Royal Harem & Royal Offspring Tree (后宫位份与嫡庶树) ----------

        public static AW3OrgTreeModel BuildHaremTree(
            EmpireWorld w, Realm realm,
            float nodeWidth = DefaultNodeWidth, float nodeHeight = DefaultNodeHeight,
            float gapX = DefaultGapX, float gapY = DefaultGapY)
        {
            var nodes = new List<AW3OrgTreeNode>();
            if (w == null || realm == null || !realm.Alive)
                return Layout(AW3OrgTreeKind.ImperialHarem, "中宫后宫世系树", nodes, nodeWidth, nodeHeight, gapX, gapY);

            var snap = AW3CourtAdapter.GetRealmSnapshot(w, realm.Id);
            var activeSeats = AW3CourtAdapter.GetHaremSeats(w, realm.Id, activeOnly: true);
            var ruler = realm.Ruler;
            string headTitle = snap != null && snap.Tier == AW3RealmCourtTier.Empire ? "皇帝"
                : snap != null && snap.Tier == AW3RealmCourtTier.Kingdom ? "国王" : "国君";
            string rulerName = ruler != null && ruler.Alive ? AW3SchoolAdapter.ScholarDisplayName(w, ruler.Id) : "虚位";

            nodes.Add(new AW3OrgTreeNode
            {
                NodeId = "harem_ruler",
                ParentId = "",
                TopLabel = realm.Name + "内廷",
                BadgeText = headTitle,
                BadgeTone = "y",
                Title = rulerName,
                SubLeft = $"在位{activeSeats.Count}妃",
                SubRight = snap != null ? $"限{snap.ConsortCapacity}席" : "",
                AccentRgb = ColorGold,
                IsPrimarySpine = true,
                PersonId = ruler != null ? ruler.Id : -1,
                RealmId = realm.Id
            });

            var principal = activeSeats.FirstOrDefault(s => s.Kind == AW3HaremKind.PrincipalWife);
            var consorts = activeSeats.Where(s => s.Kind == AW3HaremKind.Consort).Take(3).ToList();

            // Place Principal Wife on Gold Spine + top fixed consort seats
            var seatNodeByPerson = new Dictionary<int, string>();
            if (principal != null)
            {
                string nid = "seat_" + principal.ConsortPersonId;
                seatNodeByPerson[principal.ConsortPersonId] = nid;
                nodes.Add(new AW3OrgTreeNode
                {
                    NodeId = nid,
                    ParentId = "harem_ruler",
                    TopLabel = "中宫主位",
                    BadgeText = principal.Title,
                    BadgeTone = "y",
                    Title = principal.ConsortName,
                    SubLeft = principal.OriginClanName,
                    SubRight = $"宠{principal.Favor}·{principal.ChildrenBorn}子",
                    AccentRgb = ColorGold,
                    IsPrimarySpine = true,
                    PersonId = principal.ConsortPersonId,
                    RealmId = realm.Id
                });
            }
            else
            {
                nodes.Add(new AW3OrgTreeNode
                {
                    NodeId = "seat_empress_vacant",
                    ParentId = "harem_ruler",
                    TopLabel = "中宫主位",
                    BadgeText = "虚悬",
                    BadgeTone = "m",
                    Title = "待册立中宫",
                    SubLeft = "正室席",
                    SubRight = "空缺",
                    AccentRgb = ColorMuted,
                    IsVacant = true,
                    RealmId = realm.Id
                });
            }

            for (int i = 0; i < consorts.Count; i++)
            {
                var c = consorts[i];
                string nid = "seat_" + c.ConsortPersonId;
                seatNodeByPerson[c.ConsortPersonId] = nid;
                nodes.Add(new AW3OrgTreeNode
                {
                    NodeId = nid,
                    ParentId = "harem_ruler",
                    TopLabel = "固定妃席",
                    BadgeText = c.Title,
                    BadgeTone = "c",
                    Title = c.ConsortName,
                    SubLeft = c.OriginClanName,
                    SubRight = $"宠{c.Favor}·{c.ChildrenBorn}子",
                    AccentRgb = ColorHarem,
                    PersonId = c.ConsortPersonId,
                    RealmId = realm.Id
                });
            }

            // Attach living royal children under their mother (Principal Wife -> 嫡出 Gold, Consorts -> 庶出 Cyan)!
            if (ruler != null && ruler.Alive)
            {
                int kidsPerParentCap = 2;
                var kidCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                var livingKids = ruler.Children.Where(ch => ch != null && ch.Alive)
                    .OrderBy(ch => ch.BirthMonth).ThenBy(ch => ch.Id).Take(6).ToList();
                for (int i = 0; i < livingKids.Count; i++)
                {
                    var ch = livingKids[i];
                    int motherId = ch.Mother != null && ch.Mother != ruler ? ch.Mother.Id
                        : (ch.Father != null && ch.Father != ruler ? ch.Father.Id : -1);
                    bool isLegit = (principal != null && motherId == principal.ConsortPersonId) ||
                                   (ruler.Spouse != null && (ch.Mother == ruler.Spouse || ch.Father == ruler.Spouse));

                    string parentNodeId;
                    if (motherId >= 0 && seatNodeByPerson.TryGetValue(motherId, out var matchedSeat))
                        parentNodeId = matchedSeat;
                    else if (isLegit && principal != null)
                        parentNodeId = "seat_" + principal.ConsortPersonId;
                    else if (consorts.Count > 0)
                        parentNodeId = "seat_" + consorts[i % consorts.Count].ConsortPersonId;
                    else
                        parentNodeId = "harem_ruler";

                    kidCounts.TryGetValue(parentNodeId, out int kc);
                    if (kc >= kidsPerParentCap) continue;
                    kidCounts[parentNodeId] = kc + 1;

                    string sexLabel = ch.Sex == Sex.Male ? "皇子" : "公主";
                    nodes.Add(new AW3OrgTreeNode
                    {
                        NodeId = "kid_" + ch.Id,
                        ParentId = parentNodeId,
                        TopLabel = sexLabel,
                        BadgeText = isLegit ? "嫡出" : "庶出",
                        BadgeTone = isLegit ? "y" : "c",
                        Title = AW3SchoolAdapter.ScholarDisplayName(w, ch.Id),
                        SubLeft = $"{w.AgeOf(ch)}岁",
                        SubRight = isLegit ? "正统嗣" : "庶枝",
                        AccentRgb = isLegit ? ColorGold : ColorCivil,
                        IsPrimarySpine = isLegit && kc == 0,
                        PersonId = ch.Id,
                        RealmId = realm.Id
                    });
                }
            }

            return Layout(AW3OrgTreeKind.ImperialHarem, realm.Name + " · 中宫后宫与嫡庶树", nodes, nodeWidth, nodeHeight, gapX, gapY);
        }

        // ---------- 4. Suzerain & Vassal / Political Hierarchy Tree (帝国法统与藩属树) ----------

        public static AW3OrgTreeModel BuildVassalHierarchyTree(
            EmpireWorld w, Realm realm,
            float nodeWidth = DefaultNodeWidth, float nodeHeight = DefaultNodeHeight,
            float gapX = DefaultGapX, float gapY = DefaultGapY)
        {
            var nodes = new List<AW3OrgTreeNode>();
            if (w == null || realm == null || !realm.Alive)
                return Layout(AW3OrgTreeKind.VassalHierarchy, "帝国法统与藩属树", nodes, nodeWidth, nodeHeight, gapX, gapY);

            // Resolve top suzerain & direct vassals cleanly via Empire / AW3VassalHierarchyIndex!
            var suzerainMap = new Dictionary<long, long>();
            var realmByKey = new Dictionary<long, Realm>();
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r == null || !r.Alive) continue;
                realmByKey[r.Key] = r;
                long parentKey = -1L;
                try
                {
                    var emp = r.GetEmpire();
                    if (emp != null && emp.Alive && emp.CoreKingdom != null && emp.CoreKingdom.Alive && emp.CoreKingdom != r)
                        parentKey = emp.CoreKingdom.Key;
                }
                catch { }
                suzerainMap[r.Key] = parentKey;
            }

            var idx = AW3VassalHierarchyIndex.Build(suzerainMap, -1L);
            long topKey = idx.ResolveRepresentative(realm.Key);
            if (!realmByKey.TryGetValue(topKey, out var topRealm)) topRealm = realm;

            string topBadge = topRealm.IsEmpire() ? "宗主帝国" : "独立王国";
            string topRuler = topRealm.Ruler != null && topRealm.Ruler.Alive ? AW3SchoolAdapter.ScholarDisplayName(w, topRealm.Ruler.Id) : "虚位";
            nodes.Add(new AW3OrgTreeNode
            {
                NodeId = "realm_" + topRealm.Id,
                ParentId = "",
                TopLabel = topRealm.Id == realm.Id ? "本国宗主" : "上国宗主",
                BadgeText = topBadge,
                BadgeTone = "y",
                Title = topRealm.Name,
                SubLeft = topRuler,
                SubRight = topRealm.Cities.Count + "城",
                AccentRgb = topRealm.Color,
                IsPrimarySpine = true,
                PersonId = topRealm.Ruler != null ? topRealm.Ruler.Id : -1,
                RealmId = topRealm.Id
            });

            var directVassals = idx.GetDirectChildren(topRealm.Key);
            if (directVassals.Count > 0)
            {
                int addedV = 0;
                for (int i = 0; i < directVassals.Count && addedV < 5; i++)
                {
                    if (!realmByKey.TryGetValue(directVassals[i], out var vr)) continue;
                    string vrId = "realm_" + vr.Id;
                    string vRuler = vr.Ruler != null && vr.Ruler.Alive ? AW3SchoolAdapter.ScholarDisplayName(w, vr.Ruler.Id) : "摄政";
                    bool isFocus = vr.Id == realm.Id;
                    nodes.Add(new AW3OrgTreeNode
                    {
                        NodeId = vrId,
                        ParentId = "realm_" + topRealm.Id,
                        TopLabel = isFocus ? "本国封藩" : "直属附庸",
                        BadgeText = isFocus ? "本国" : "封国",
                        BadgeTone = isFocus ? "y" : "c",
                        Title = vr.Name,
                        SubLeft = vRuler,
                        SubRight = vr.Cities.Count + "城",
                        AccentRgb = vr.Color,
                        IsPrimarySpine = isFocus,
                        PersonId = vr.Ruler != null ? vr.Ruler.Id : -1,
                        RealmId = vr.Id
                    });
                    addedV++;

                    var subV = idx.GetDirectChildren(vr.Key);
                    for (int j = 0; j < subV.Count && j < 2; j++)
                    {
                        if (!realmByKey.TryGetValue(subV[j], out var sr)) continue;
                        nodes.Add(new AW3OrgTreeNode
                        {
                            NodeId = "realm_" + sr.Id,
                            ParentId = vrId,
                            TopLabel = "再附庸",
                            BadgeText = "属藩",
                            BadgeTone = "m",
                            Title = sr.Name,
                            SubLeft = sr.Capital != null ? sr.Capital.Name : "",
                            SubRight = sr.Cities.Count + "城",
                            AccentRgb = sr.Color,
                            RealmId = sr.Id
                        });
                    }
                }
            }
            else
            {
                // Independent realm: display Alliance peers + direct provincial cities under the central crown!
                var alliance = realm.GetAlliance();
                var allies = alliance != null
                    ? alliance.Members.Where(m => m != null && m.Alive && m != realm).Take(2).ToList()
                    : new List<Realm>();
                for (int i = 0; i < allies.Count; i++)
                {
                    var al = allies[i];
                    nodes.Add(new AW3OrgTreeNode
                    {
                        NodeId = "ally_" + al.Id,
                        ParentId = "realm_" + topRealm.Id,
                        TopLabel = "会盟诸侯",
                        BadgeText = "盟邦",
                        BadgeTone = "g",
                        Title = al.Name,
                        SubLeft = al.Capital != null ? al.Capital.Name : "",
                        SubRight = al.Cities.Count + "城",
                        AccentRgb = al.Color,
                        RealmId = al.Id
                    });
                }

                var cities = realm.Cities.Where(c => c != null && c.Alive)
                    .OrderByDescending(c => c.IsCapital()).ThenByDescending(c => c.Population).Take(4).ToList();
                for (int i = 0; i < cities.Count; i++)
                {
                    var c = cities[i];
                    bool cap = c.IsCapital();
                    nodes.Add(new AW3OrgTreeNode
                    {
                        NodeId = "prov_" + c.Id,
                        ParentId = "realm_" + topRealm.Id,
                        TopLabel = cap ? "京畿直辖" : "直辖郡县",
                        BadgeText = cap ? "都城" : "州城",
                        BadgeTone = cap ? "y" : "c",
                        Title = c.Name,
                        SubLeft = $"口{c.PopulationCount()}",
                        SubRight = c.Leader != null && c.Leader.Alive ? AW3SchoolAdapter.ScholarDisplayName(w, c.Leader.Id) : "虚席",
                        AccentRgb = cap ? ColorGold : ColorCivil,
                        IsPrimarySpine = cap,
                        CityId = c.Id,
                        RealmId = realm.Id
                    });
                }
            }

            return Layout(AW3OrgTreeKind.VassalHierarchy, topRealm.Name + " · 政统与藩属树", nodes, nodeWidth, nodeHeight, gapX, gapY);
        }

        // ---------- Deterministic Zero-Overlap Tree Layout Kernel ----------

        static AW3OrgTreeModel Layout(
            AW3OrgTreeKind kind, string title, List<AW3OrgTreeNode> input,
            float nodeWidth, float nodeHeight, float gapX, float gapY)
        {
            var model = new AW3OrgTreeModel { Kind = kind, Title = title ?? "" };
            if (input == null || input.Count == 0) return model;

            var byId = new Dictionary<string, AW3OrgTreeNode>(StringComparer.Ordinal);
            var order = new List<string>(input.Count);
            for (int i = 0; i < input.Count; i++)
            {
                var n = input[i];
                if (n == null || string.IsNullOrEmpty(n.NodeId) || byId.ContainsKey(n.NodeId)) continue;
                n.Width = nodeWidth;
                n.Height = nodeHeight;
                n.Children.Clear();
                byId[n.NodeId] = n;
                order.Add(n.NodeId);
            }

            // Cycle breaker + parent attachment
            var roots = new List<string>();
            for (int i = 0; i < order.Count; i++)
            {
                var n = byId[order[i]];
                if (!string.IsNullOrEmpty(n.ParentId))
                {
                    if (!byId.ContainsKey(n.ParentId) || string.Equals(n.ParentId, n.NodeId, StringComparison.Ordinal))
                        n.ParentId = "";
                    else
                    {
                        var seen = new HashSet<string>(StringComparer.Ordinal) { n.NodeId };
                        string cur = n.ParentId;
                        while (!string.IsNullOrEmpty(cur) && byId.TryGetValue(cur, out var p))
                        {
                            if (!seen.Add(cur)) { n.ParentId = ""; break; }
                            cur = p.ParentId;
                        }
                    }
                }
                if (string.IsNullOrEmpty(n.ParentId)) roots.Add(n.NodeId);
                else byId[n.ParentId].Children.Add(n.NodeId);
            }

            // Bottom-up subtree widths
            var subW = new Dictionary<string, float>(byId.Count, StringComparer.Ordinal);
            float ComputeWidth(string id, int depth)
            {
                var n = byId[id];
                n.Depth = depth;
                if (depth > model.MaxDepth) model.MaxDepth = depth;
                if (n.Children.Count == 0)
                {
                    subW[id] = nodeWidth;
                    return nodeWidth;
                }
                float sum = 0f;
                for (int i = 0; i < n.Children.Count; i++)
                {
                    if (i > 0) sum += gapX;
                    sum += ComputeWidth(n.Children[i], depth + 1);
                }
                float wVal = Math.Max(nodeWidth, sum);
                subW[id] = wVal;
                return wVal;
            }

            for (int i = 0; i < roots.Count; i++) ComputeWidth(roots[i], 0);

            // Top-down centered placement
            void Place(string id, float leftX, int depth)
            {
                var n = byId[id];
                float myW = subW[id];
                n.Y = DefaultPadY + depth * (nodeHeight + gapY);
                if (n.Children.Count == 0)
                {
                    n.X = (float)Math.Round(leftX + (myW - nodeWidth) * 0.5f);
                    return;
                }
                float kidsW = 0f;
                for (int i = 0; i < n.Children.Count; i++)
                {
                    if (i > 0) kidsW += gapX;
                    kidsW += subW[n.Children[i]];
                }
                float curX = leftX + (myW - kidsW) * 0.5f;
                for (int i = 0; i < n.Children.Count; i++)
                {
                    Place(n.Children[i], curX, depth + 1);
                    curX += subW[n.Children[i]] + gapX;
                }
                var first = byId[n.Children[0]];
                var last = byId[n.Children[n.Children.Count - 1]];
                float center = (first.X + first.Width * 0.5f + last.X + last.Width * 0.5f) * 0.5f;
                n.X = (float)Math.Round(center - nodeWidth * 0.5f);
            }

            float rootX = DefaultPadX;
            for (int i = 0; i < roots.Count; i++)
            {
                if (i > 0) rootX += gapX * 1.5f;
                Place(roots[i], rootX, 0);
                rootX += subW[roots[i]];
            }

            // Emit finalized nodes & crisp orthogonal connector edges
            float maxR = DefaultPadX * 2f + nodeWidth;
            float maxB = DefaultPadY * 2f + nodeHeight;
            void Collect(string id)
            {
                var n = byId[id];
                model.Nodes.Add(n);
                model.ById[n.NodeId] = n;
                if (n.X + n.Width + DefaultPadX > maxR) maxR = n.X + n.Width + DefaultPadX;
                if (n.Y + n.Height + DefaultPadY > maxB) maxB = n.Y + n.Height + DefaultPadY;

                float fx = (float)Math.Round(n.X + n.Width * 0.5f);
                float fy = (float)Math.Round(n.Y + n.Height);
                float my = (float)Math.Round(fy + gapY * 0.5f);
                for (int i = 0; i < n.Children.Count; i++)
                {
                    var c = byId[n.Children[i]];
                    float tx = (float)Math.Round(c.X + c.Width * 0.5f);
                    float ty = (float)Math.Round(c.Y);
                    model.Edges.Add(new AW3OrgTreeEdge
                    {
                        ParentId = n.NodeId,
                        ChildId = c.NodeId,
                        FromX = fx,
                        FromY = fy,
                        MidY = my,
                        ToX = tx,
                        ToY = ty,
                        IsPrimarySpine = n.IsPrimarySpine && c.IsPrimarySpine
                    });
                    Collect(c.NodeId);
                }
            }
            for (int i = 0; i < roots.Count; i++) Collect(roots[i]);

            model.CanvasWidth = (float)Math.Ceiling(maxR);
            model.CanvasHeight = (float)Math.Ceiling(maxB);
            return model;
        }
    }
}
