using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Pure C# deterministic visual tree layout engine for school master & disciple lineages (传承谱系树).
    // Preserves ALL historical master lineage nodes (founders, deceased ancestors, sitting master)
    // alongside their top direct/later-generation disciples, guarantees cycle safety and zero overlap,
    // and emits pixel-aligned coordinates + orthogonal connector segments for Lacquer UI rendering.
    public sealed class AW3LineageTreeNode
    {
        public int PersonId;
        public int ParentPersonId = -1;
        public string DisplayName = "";
        public string RoleBadge = "";
        public string RoleTone = "m"; // y / g / c / m
        public string YearSpan = "";
        public string CityName = "";
        public int Generation = 1;
        public int Depth;
        public bool Alive;
        public bool IsFounder;
        public bool IsCurrentMaster;
        public bool IsCanonical;
        public bool IsSuccessionSpine;
        public AW3SchoolStanding Standing = AW3SchoolStanding.Member;
        public float Reputation;
        public int DirectDisciples;
        public int DebateWins;
        public List<string> Works = new List<string>();
        public List<int> Children = new List<int>();

        // Pixel layout geometry on tree canvas
        public float X;
        public float Y;
        public float Width;
        public float Height;
    }

    public sealed class AW3LineageTreeEdge
    {
        public int ParentPersonId;
        public int ChildPersonId;
        public float FromX;
        public float FromY;
        public float MidY;
        public float ToX;
        public float ToY;
        public bool IsSuccessionSpine;
    }

    public sealed class AW3LineageTreeModel
    {
        public string SchoolId = "";
        public float CanvasWidth;
        public float CanvasHeight;
        public int MaxDepth;
        public int LivingCount;
        public int DeceasedMasterCount;
        public List<AW3LineageTreeNode> Nodes = new List<AW3LineageTreeNode>();
        public List<AW3LineageTreeEdge> Edges = new List<AW3LineageTreeEdge>();
        public Dictionary<int, AW3LineageTreeNode> ByPersonId = new Dictionary<int, AW3LineageTreeNode>();
    }

    public static class AW3LineageTreeLayout
    {
        public const float DefaultNodeWidth = 140f;
        public const float DefaultNodeHeight = 68f;
        public const float DefaultGapX = 16f;
        public const float DefaultGapY = 34f;
        public const float DefaultPadX = 16f;
        public const float DefaultPadY = 14f;
        public const int DefaultMaxExtraDisciples = 12;
        public const int DefaultMaxChildrenPerNode = 4;

        public static AW3LineageTreeModel Build(
            EmpireWorld w,
            string schoolId,
            int maxExtraDisciples = DefaultMaxExtraDisciples,
            float nodeWidth = DefaultNodeWidth,
            float nodeHeight = DefaultNodeHeight,
            float gapX = DefaultGapX,
            float gapY = DefaultGapY,
            int maxChildrenPerNode = DefaultMaxChildrenPerNode)
        {
            var model = new AW3LineageTreeModel { SchoolId = schoolId ?? "" };
            if (w?.AW3?.Schools == null || string.IsNullOrEmpty(schoolId)) return model;
            if (!w.AW3.Schools.Schools.TryGetValue(schoolId, out var rec) || rec == null) return model;

            var st = w.AW3.Schools;
            var nodesById = new Dictionary<int, AW3LineageTreeNode>();
            var masterOrder = new List<int>();
            int prevSpineId = -1;

            // 1) Add EVERY historical & living master node on the Succession Spine (never omitted!).
            for (int i = 0; i < rec.MasterLineage.Count; i++)
            {
                var mn = rec.MasterLineage[i];
                if (mn == null || mn.PersonId < 0) continue;
                if (nodesById.ContainsKey(mn.PersonId)) continue;

                var p = mn.PersonId < w.People.Count ? w.People[mn.PersonId] : null;
                bool alive = p != null ? p.Alive : mn.Alive;
                string disp = AW3SchoolAdapter.ScholarDisplayName(w, mn.PersonId);
                if (string.IsNullOrEmpty(disp)) disp = mn.DisplayName;

                int sy = YearOf(w, mn.TookOfficeMonth);
                string span = alive
                    ? $"第{sy}年–今"
                    : $"第{sy}–{YearOf(w, mn.EndedMonth >= 0 ? mn.EndedMonth : (p != null && p.DeathMonth >= 0 ? p.DeathMonth : w.Month))}年";

                bool isFounder = i == 0 || mn.PersonId == rec.FounderPersonId;
                string badge = mn.IsCurrentMaster ? "现任掌门"
                    : isFounder && !alive ? "故开派祖师"
                    : isFounder ? "开派祖师"
                    : !alive ? "故掌门"
                    : mn.IsCanonical ? "先贤宗师" : "掌门长老";
                string tone = mn.IsCurrentMaster ? "g"
                    : !alive ? "m"
                    : (isFounder || mn.IsCanonical) ? "y" : "c";

                float rep = st.Memberships.TryGetValue(mn.PersonId, out var mm) ? mm.Reputation : 75f;
                int wins = mm != null ? mm.DebateWins : mn.DebateWins;
                var standing = mm != null ? mm.Standing
                    : (mn.IsCanonical ? AW3SchoolStanding.CanonicalMaster : AW3SchoolStanding.Leader);

                int parentId = mn.MentorPersonId;
                if (parentId == mn.PersonId) parentId = -1;
                if (parentId < 0 && prevSpineId >= 0) parentId = prevSpineId;

                var node = new AW3LineageTreeNode
                {
                    PersonId = mn.PersonId,
                    ParentPersonId = parentId,
                    DisplayName = disp,
                    RoleBadge = badge,
                    RoleTone = tone,
                    YearSpan = span,
                    CityName = mn.OriginCityName ?? "",
                    Generation = Math.Max(1, mn.Generation),
                    Alive = alive,
                    IsFounder = isFounder,
                    IsCurrentMaster = mn.IsCurrentMaster,
                    IsCanonical = mn.IsCanonical,
                    IsSuccessionSpine = true,
                    Standing = standing,
                    Reputation = rep,
                    DirectDisciples = mn.DirectDisciples,
                    DebateWins = wins,
                    Works = mn.Works != null ? new List<string>(mn.Works) : new List<string>(),
                    Width = nodeWidth,
                    Height = nodeHeight
                };
                nodesById[node.PersonId] = node;
                masterOrder.Add(node.PersonId);
                prevSpineId = node.PersonId;
            }

            // 2) Add top living & notable historical disciples/teachers attached to their mentors!
            //    Use breadth-aware per-parent caps so multi-generation branches (Gen 2 -> Gen 3 -> Gen 4)
            //    are always represented cleanly instead of 15 siblings flattening into one wide pancake!
            var memberPool = new List<AW3ScholarMembership>();
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !string.Equals(m.SchoolId, schoolId, StringComparison.Ordinal)) continue;
                if (nodesById.ContainsKey(m.PersonId)) continue;
                memberPool.Add(m);
            }

            // Count already-placed spine children per parent so spine always gets priority!
            var childCountByParent = new Dictionary<int, int>();
            foreach (var kv in nodesById)
            {
                int pId = kv.Value.ParentPersonId;
                if (pId >= 0)
                {
                    childCountByParent.TryGetValue(pId, out int cc);
                    childCountByParent[pId] = cc + 1;
                }
            }

            // Prefer living members whose mentor is already in the tree, preferring deeper generations
            // (so 3rd/4th-gen disciples of the sitting master appear alongside 2nd-gen peers!), then standing & reputation.
            memberPool.Sort((a, b) =>
            {
                var pa = a.PersonId >= 0 && a.PersonId < w.People.Count ? w.People[a.PersonId] : null;
                var pb = b.PersonId >= 0 && b.PersonId < w.People.Count ? w.People[b.PersonId] : null;
                bool la = pa != null && pa.Alive;
                bool lb = pb != null && pb.Alive;
                int c = lb.CompareTo(la);
                if (c != 0) return c;
                bool aHasMentor = nodesById.ContainsKey(a.MentorPersonId);
                bool bHasMentor = nodesById.ContainsKey(b.MentorPersonId);
                c = bHasMentor.CompareTo(aHasMentor);
                if (c != 0) return c;
                // Prefer disciples of non-founder / later masters so deep generational branches show up first!
                bool aUnderCur = a.MentorPersonId == rec.CurrentMasterPersonId && rec.CurrentMasterPersonId != rec.FounderPersonId;
                bool bUnderCur = b.MentorPersonId == rec.CurrentMasterPersonId && rec.CurrentMasterPersonId != rec.FounderPersonId;
                c = bUnderCur.CompareTo(aUnderCur);
                if (c != 0) return c;
                c = b.Standing.CompareTo(a.Standing);
                if (c != 0) return c;
                c = b.Reputation.CompareTo(a.Reputation);
                return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
            });

            int defaultRootForCap = masterOrder.Count > 0 ? masterOrder[0] : -1;
            int perParentCap = Math.Max(2, maxChildrenPerNode);
            int addedExtra = 0;
            // Two passes: pass 0 attaches direct children of existing nodes (respecting per-parent cap),
            // pass 1 attaches grandchildren whose mentor joined in pass 0!
            for (int pass = 0; pass < 2 && addedExtra < Math.Max(0, maxExtraDisciples); pass++)
            {
                for (int i = 0; i < memberPool.Count && addedExtra < Math.Max(0, maxExtraDisciples); i++)
                {
                    var m = memberPool[i];
                    if (nodesById.ContainsKey(m.PersonId)) continue;
                    int effectiveParent = (m.MentorPersonId >= 0 && m.MentorPersonId != m.PersonId && nodesById.ContainsKey(m.MentorPersonId))
                        ? m.MentorPersonId
                        : (pass == 1 ? defaultRootForCap : -1);
                    if (effectiveParent < 0) continue;

                    childCountByParent.TryGetValue(effectiveParent, out int existingKids);
                    if (existingKids >= perParentCap) continue;

                    var p = m.PersonId >= 0 && m.PersonId < w.People.Count ? w.People[m.PersonId] : null;
                    bool alive = p != null && p.Alive;
                    string disp = AW3SchoolAdapter.ScholarDisplayName(w, m.PersonId);
                    if (string.IsNullOrEmpty(disp)) continue;

                    int sy = YearOf(w, m.JoinedMonth);
                    string span = alive
                        ? $"第{sy}年入门"
                        : $"第{sy}–{YearOf(w, p != null && p.DeathMonth >= 0 ? p.DeathMonth : w.Month)}年";
                    string badge = !alive ? "故门人"
                        : m.Standing == AW3SchoolStanding.CanonicalMaster ? "先贤宗师"
                        : m.Standing == AW3SchoolStanding.Leader ? "大长老"
                        : m.Standing == AW3SchoolStanding.Teacher ? "讲师"
                        : m.Source == AW3MembershipSource.DirectDiscipleship ? "直传弟子" : "门人";
                    string tone = !alive ? "m"
                        : m.Standing >= AW3SchoolStanding.Leader ? "y"
                        : m.Standing == AW3SchoolStanding.Teacher ? "c" : "m";

                    var city = m.ResidenceCityId >= 0 && m.ResidenceCityId < w.Cities.Count ? w.Cities[m.ResidenceCityId] : null;

                    var node = new AW3LineageTreeNode
                    {
                        PersonId = m.PersonId,
                        ParentPersonId = effectiveParent,
                        DisplayName = disp,
                        RoleBadge = badge,
                        RoleTone = tone,
                        YearSpan = span,
                        CityName = city != null ? city.Name : "",
                        Generation = Math.Max(1, m.Generation),
                        Alive = alive,
                        IsCanonical = !string.IsNullOrEmpty(m.CanonicalMasterId),
                        IsSuccessionSpine = false,
                        Standing = m.Standing,
                        Reputation = m.Reputation,
                        DebateWins = m.DebateWins,
                        Width = nodeWidth,
                        Height = nodeHeight
                    };
                    nodesById[node.PersonId] = node;
                    childCountByParent[effectiveParent] = existingKids + 1;
                    addedExtra++;
                }
            }

            if (nodesById.Count == 0) return model;

            // 3) Resolve parent links cleanly & enforce strict cycle safety (DAG -> rooted forest).
            int defaultRootId = masterOrder.Count > 0 ? masterOrder[0] : -1;
            if (defaultRootId < 0)
            {
                foreach (var kv in nodesById) { defaultRootId = kv.Key; break; }
            }

            var roots = new List<int>();
            foreach (var kv in nodesById)
            {
                var node = kv.Value;
                if (node.ParentPersonId >= 0 && !nodesById.ContainsKey(node.ParentPersonId))
                {
                    // Attach orphan non-root disciples to the closest earlier master (or school founder).
                    node.ParentPersonId = node.PersonId == defaultRootId ? -1 : defaultRootId;
                }
            }

            // Cycle breaker: walk ancestor chain from each node; if a cycle is detected, sever back-edge.
            var sortedIds = new List<int>(nodesById.Keys);
            sortedIds.Sort();
            for (int i = 0; i < sortedIds.Count; i++)
            {
                int id = sortedIds[i];
                var seen = new HashSet<int> { id };
                int cur = nodesById[id].ParentPersonId;
                while (cur >= 0 && nodesById.TryGetValue(cur, out var pNode))
                {
                    if (!seen.Add(cur))
                    {
                        nodesById[id].ParentPersonId = -1;
                        break;
                    }
                    cur = pNode.ParentPersonId;
                }
            }

            // Build children adjacency lists.
            for (int i = 0; i < sortedIds.Count; i++)
            {
                var node = nodesById[sortedIds[i]];
                if (node.ParentPersonId >= 0 && nodesById.TryGetValue(node.ParentPersonId, out var parent))
                    parent.Children.Add(node.PersonId);
                else
                    roots.Add(node.PersonId);
            }

            // Deterministic ordering of roots & children: Succession spine first, then canonical, standing, reputation, PersonId.
            Comparison<int> childCmp = (a, b) =>
            {
                var na = nodesById[a];
                var nb = nodesById[b];
                int c = nb.IsSuccessionSpine.CompareTo(na.IsSuccessionSpine);
                if (c != 0) return c;
                c = nb.IsCurrentMaster.CompareTo(na.IsCurrentMaster);
                if (c != 0) return c;
                c = nb.IsCanonical.CompareTo(na.IsCanonical);
                if (c != 0) return c;
                c = nb.Standing.CompareTo(na.Standing);
                if (c != 0) return c;
                c = nb.Reputation.CompareTo(na.Reputation);
                return c != 0 ? c : a.CompareTo(b);
            };
            roots.Sort(childCmp);
            foreach (var kv in nodesById)
            {
                kv.Value.Children.Sort(childCmp);
                kv.Value.DirectDisciples = Math.Max(kv.Value.DirectDisciples, kv.Value.Children.Count);
            }

            // 4) Compute depth and subtree widths bottom-up (guarantees zero horizontal overlap at every depth!).
            var subtreeWidth = new Dictionary<int, float>(nodesById.Count);
            float ComputeSubtreeWidth(int nodeId, int depth)
            {
                var node = nodesById[nodeId];
                node.Depth = depth;
                if (depth > model.MaxDepth) model.MaxDepth = depth;
                if (node.Children.Count == 0)
                {
                    subtreeWidth[nodeId] = nodeWidth;
                    return nodeWidth;
                }
                float sum = 0f;
                for (int i = 0; i < node.Children.Count; i++)
                {
                    if (i > 0) sum += gapX;
                    sum += ComputeSubtreeWidth(node.Children[i], depth + 1);
                }
                float wVal = Math.Max(nodeWidth, sum);
                subtreeWidth[nodeId] = wVal;
                return wVal;
            }

            float totalWidth = 0f;
            for (int i = 0; i < roots.Count; i++)
            {
                if (i > 0) totalWidth += gapX * 1.5f;
                totalWidth += ComputeSubtreeWidth(roots[i], 0);
            }

            // 5) Assign top-down pixel coordinates, centering every parent cleanly over its children!
            void PlaceSubtree(int nodeId, float leftX, int depth)
            {
                var node = nodesById[nodeId];
                float myW = subtreeWidth[nodeId];
                node.Y = DefaultPadY + depth * (nodeHeight + gapY);

                if (node.Children.Count == 0)
                {
                    node.X = leftX + (myW - nodeWidth) * 0.5f;
                    return;
                }

                float childrenTotal = 0f;
                for (int i = 0; i < node.Children.Count; i++)
                {
                    if (i > 0) childrenTotal += gapX;
                    childrenTotal += subtreeWidth[node.Children[i]];
                }
                float cursorX = leftX + (myW - childrenTotal) * 0.5f;
                for (int i = 0; i < node.Children.Count; i++)
                {
                    int cid = node.Children[i];
                    PlaceSubtree(cid, cursorX, depth + 1);
                    cursorX += subtreeWidth[cid] + gapX;
                }

                var firstChild = nodesById[node.Children[0]];
                var lastChild = nodesById[node.Children[node.Children.Count - 1]];
                float centerSpan = (firstChild.X + firstChild.Width * 0.5f + lastChild.X + lastChild.Width * 0.5f) * 0.5f;
                node.X = (float)Math.Round(centerSpan - nodeWidth * 0.5f);
            }

            float rootCursor = DefaultPadX;
            for (int i = 0; i < roots.Count; i++)
            {
                if (i > 0) rootCursor += gapX * 1.5f;
                PlaceSubtree(roots[i], rootCursor, 0);
                rootCursor += subtreeWidth[roots[i]];
            }

            // 6) Collect finalized nodes & crisp orthogonal connector edges!
            float maxRight = DefaultPadX * 2f + nodeWidth;
            float maxBottom = DefaultPadY * 2f + nodeHeight;
            void CollectOrdered(int nodeId)
            {
                var node = nodesById[nodeId];
                model.Nodes.Add(node);
                model.ByPersonId[node.PersonId] = node;
                if (node.Alive) model.LivingCount++;
                else if (node.IsSuccessionSpine) model.DeceasedMasterCount++;

                if (node.X + node.Width + DefaultPadX > maxRight) maxRight = node.X + node.Width + DefaultPadX;
                if (node.Y + node.Height + DefaultPadY > maxBottom) maxBottom = node.Y + node.Height + DefaultPadY;

                float fromX = (float)Math.Round(node.X + node.Width * 0.5f);
                float fromY = (float)Math.Round(node.Y + node.Height);
                float midY = (float)Math.Round(fromY + gapY * 0.5f);
                for (int i = 0; i < node.Children.Count; i++)
                {
                    var child = nodesById[node.Children[i]];
                    float toX = (float)Math.Round(child.X + child.Width * 0.5f);
                    float toY = (float)Math.Round(child.Y);
                    model.Edges.Add(new AW3LineageTreeEdge
                    {
                        ParentPersonId = node.PersonId,
                        ChildPersonId = child.PersonId,
                        FromX = fromX,
                        FromY = fromY,
                        MidY = midY,
                        ToX = toX,
                        ToY = toY,
                        IsSuccessionSpine = node.IsSuccessionSpine && child.IsSuccessionSpine
                    });
                    CollectOrdered(child.PersonId);
                }
            }

            for (int i = 0; i < roots.Count; i++) CollectOrdered(roots[i]);
            model.CanvasWidth = (float)Math.Ceiling(maxRight);
            model.CanvasHeight = (float)Math.Ceiling(maxBottom);
            return model;
        }

        static int YearOf(EmpireWorld w, int month) => w.StartYear + Math.Max(0, month) / 12;
    }
}
