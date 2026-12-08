// Ported from monpai-lover/AncientWarfare3.0: Code/core/policy/HierarchicalVassalHierarchyIndex.cs @ 7084d80d
// Pure-C# adaptation for EmpireCraft.Core (see Port/aw3-manifest.json).
using System;
using System.Collections.Generic;
using System.Threading;

namespace EmpireCraft.Core
{
    public enum AW3PoliticalMapMode : byte
    {
        Standard = 0,           // 列国版图（各国原色）
        VassalHierarchical = 1, // 双层附庸图（宗主层 / 下钻附庸层）
        CityDistricts = 2,      // 城市辖区层
        Flags = 3               // 国旗图层：各方领土涂旗的底色，主纹缩小摆在中间(照模组 SmoothBorders.Flags)
    }

    // Cycle-safe suzerain/vassal hierarchy index supporting root view (vassals fold into
    // top-level suzerains) and drill-down focus view (inspecting one suzerain's direct vassals).
    public sealed class AW3VassalHierarchyIndex
    {
        readonly Dictionary<long, long> _representatives;
        readonly Dictionary<long, IReadOnlyList<long>> _directChildren;
        readonly Dictionary<long, IReadOnlyList<long>> _representativeMembers;

        AW3VassalHierarchyIndex(
            long focusRealmId,
            Dictionary<long, long> representatives,
            Dictionary<long, IReadOnlyList<long>> directChildren,
            Dictionary<long, IReadOnlyList<long>> representativeMembers)
        {
            FocusRealmId = focusRealmId;
            _representatives = representatives;
            _directChildren = directChildren;
            _representativeMembers = representativeMembers;
        }

        public long FocusRealmId { get; }
        public bool IsRoot => FocusRealmId < 0L;
        public int RealmCount => _representatives.Count;

        public long ResolveRepresentative(long realmKey) =>
            _representatives.TryGetValue(realmKey, out long rep) ? rep : -1L;

        public IReadOnlyList<long> GetDirectChildren(long realmKey) =>
            _directChildren.TryGetValue(realmKey, out var children) ? children : Array.Empty<long>();

        public bool CanDrill(long realmKey) => GetDirectChildren(realmKey).Count > 0;

        public IReadOnlyList<long> GetRepresentativeMembers(long representativeKey) =>
            _representativeMembers.TryGetValue(representativeKey, out var members) ? members : Array.Empty<long>();

        public IEnumerable<long> Representatives => _representativeMembers.Keys;

        public static AW3VassalHierarchyIndex Build(
            IReadOnlyDictionary<long, long> rawSuzerainIds,
            long focusRealmId = -1L,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var raw = new Dictionary<long, long>();
            if (rawSuzerainIds != null)
            {
                foreach (var pair in rawSuzerainIds)
                {
                    ct.ThrowIfCancellationRequested();
                    raw[pair.Key] = pair.Value;
                }
            }

            var roots = new Dictionary<long, long>();
            var states = new Dictionary<long, byte>();
            var invalid = new HashSet<long>();
            var stack = new List<long>();
            var stackPositions = new Dictionary<long, int>();
            foreach (long id in raw.Keys)
            {
                ct.ThrowIfCancellationRequested();
                ResolveRoot(id, raw, roots, states, invalid, stack, stackPositions, ct);
            }

            var directMutable = new Dictionary<long, List<long>>();
            foreach (var pair in raw)
            {
                ct.ThrowIfCancellationRequested();
                long childId = pair.Key;
                long suzerainId = pair.Value;
                if (invalid.Contains(childId) || !raw.ContainsKey(suzerainId) || invalid.Contains(suzerainId))
                    continue;
                if (!directMutable.TryGetValue(suzerainId, out var children))
                {
                    children = new List<long>();
                    directMutable[suzerainId] = children;
                }
                children.Add(childId);
            }

            var direct = new Dictionary<long, IReadOnlyList<long>>();
            foreach (var pair in directMutable)
            {
                ct.ThrowIfCancellationRequested();
                pair.Value.Sort();
                direct[pair.Key] = pair.Value.AsReadOnly();
            }

            var representatives = new Dictionary<long, long>();
            if (focusRealmId < 0L || !raw.ContainsKey(focusRealmId))
            {
                foreach (long id in raw.Keys)
                {
                    ct.ThrowIfCancellationRequested();
                    representatives[id] = roots[id];
                }
                return new AW3VassalHierarchyIndex(-1L, representatives, direct, BuildRepresentativeMembers(representatives, ct));
            }

            var focusedMemo = new Dictionary<long, long>();
            foreach (long id in raw.Keys)
            {
                ct.ThrowIfCancellationRequested();
                representatives[id] = ResolveFocusedRepresentative(
                    id, focusRealmId, raw, invalid, focusedMemo, new HashSet<long>(), ct);
            }
            return new AW3VassalHierarchyIndex(focusRealmId, representatives, direct, BuildRepresentativeMembers(representatives, ct));
        }

        static Dictionary<long, IReadOnlyList<long>> BuildRepresentativeMembers(
            IReadOnlyDictionary<long, long> representatives,
            CancellationToken ct)
        {
            var mutable = new Dictionary<long, List<long>>();
            foreach (var pair in representatives)
            {
                ct.ThrowIfCancellationRequested();
                if (pair.Value < 0L) continue;
                if (!mutable.TryGetValue(pair.Value, out var members))
                {
                    members = new List<long>();
                    mutable[pair.Value] = members;
                }
                members.Add(pair.Key);
            }
            var result = new Dictionary<long, IReadOnlyList<long>>();
            foreach (var pair in mutable)
            {
                ct.ThrowIfCancellationRequested();
                pair.Value.Sort();
                result[pair.Key] = pair.Value.AsReadOnly();
            }
            return result;
        }

        static long ResolveRoot(
            long realmId,
            IReadOnlyDictionary<long, long> raw,
            IDictionary<long, long> roots,
            IDictionary<long, byte> states,
            ISet<long> invalid,
            IList<long> stack,
            IDictionary<long, int> stackPositions,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (roots.TryGetValue(realmId, out long knownRoot)) return knownRoot;
            if (states.TryGetValue(realmId, out byte state) && state == 1)
            {
                int cycleStart = stackPositions.TryGetValue(realmId, out int pos) ? pos : 0;
                for (int i = cycleStart; i < stack.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    invalid.Add(stack[i]);
                }
                return realmId;
            }

            states[realmId] = 1;
            stackPositions[realmId] = stack.Count;
            stack.Add(realmId);

            long root = realmId;
            long suzerainId = raw.TryGetValue(realmId, out long rawSuz) ? rawSuz : -1L;
            if (suzerainId >= 0L && raw.ContainsKey(suzerainId))
            {
                long parentRoot = ResolveRoot(suzerainId, raw, roots, states, invalid, stack, stackPositions, ct);
                if (invalid.Contains(suzerainId)) invalid.Add(realmId);
                else root = parentRoot;
            }

            if (invalid.Contains(realmId)) root = realmId;
            roots[realmId] = root;
            stack.RemoveAt(stack.Count - 1);
            stackPositions.Remove(realmId);
            states[realmId] = 2;
            return root;
        }

        static long ResolveFocusedRepresentative(
            long realmId,
            long focusRealmId,
            IReadOnlyDictionary<long, long> raw,
            ISet<long> invalid,
            IDictionary<long, long> memo,
            ISet<long> visiting,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (realmId == focusRealmId) return focusRealmId;
            if (memo.TryGetValue(realmId, out long known)) return known;
            if (invalid.Contains(realmId) || !visiting.Add(realmId))
                return memo[realmId] = -1L;

            long representative = -1L;
            long suzerainId = raw.TryGetValue(realmId, out long rawSuz) ? rawSuz : -1L;
            if (suzerainId == focusRealmId)
                representative = realmId;
            else if (suzerainId >= 0L && raw.ContainsKey(suzerainId) && !invalid.Contains(suzerainId))
                representative = ResolveFocusedRepresentative(suzerainId, focusRealmId, raw, invalid, memo, visiting, ct);

            visiting.Remove(realmId);
            memo[realmId] = representative;
            return representative;
        }
    }

    // Resolves live EmpireWorld suzerain/vassal and wartime enemy relationships for the AW3
    // hierarchical vassal map mode without mutating any PortTool-generated files.
    public static class AW3VassalMapResolver
    {
        public static Dictionary<long, long> BuildSuzerainMap(EmpireWorld w)
        {
            var map = new Dictionary<long, long>();
            ReadSuzerains(w, map);
            return map;
        }

        internal static void ReadSuzerains(EmpireWorld w, Dictionary<long, long> map)
        {
            map.Clear();
            if (w == null) return;
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r != null && r.Alive) map[r.Key] = -1L;
            }

            // Empire membership: empire core kingdom is suzerain over all member fiefs/vassals.
            if (w.Empires != null && w.Empires.list != null)
            {
                for (int i = 0; i < w.Empires.list.Count; i++)
                {
                    var emp = w.Empires.list[i];
                    if (emp == null || !emp.Alive || emp.CoreKingdom == null || !emp.CoreKingdom.Alive) continue;
                    long coreKey = emp.CoreKingdom.Key;
                    if (!map.ContainsKey(coreKey)) continue;
                    var members = emp.kingdoms_list;
                    if (members == null) continue;
                    for (int m = 0; m < members.Count; m++)
                    {
                        var member = members[m];
                        if (member == null || !member.Alive || member.Key == coreKey) continue;
                        if (map.ContainsKey(member.Key)) map[member.Key] = coreKey;
                    }
                }
            }

            // Direct fealty may cross imperial borders or have several generations.
            // Read the existing record without creating one merely by opening the map.
            foreach (var realm in w.LiveRealms)
            {
                if (realm == null || !realm.Alive) continue;
                long lord = ExtensionManager<Realm, KingdomExtension.KingdomExtraData>.GetOrCreate(realm, true)?.feudal_overlord_kingdom_id ?? -1L;
                if (lord != realm.Key && map.ContainsKey(lord)) map[realm.Key] = lord;
            }
        }

        public static AW3VassalHierarchyIndex BuildHierarchy(EmpireWorld w, long focusRealmId = -1L) =>
            AW3VassalHierarchyIndex.Build(BuildSuzerainMap(w), focusRealmId);

        public static HashSet<long> GetWarEnemyKeys(EmpireWorld w, Realm activeRealm)
        {
            var enemies = new HashSet<long>();
            if (w == null || activeRealm == null || !activeRealm.Alive) return enemies;
            var list = activeRealm.GetEnemies();
            if (list == null) return enemies;
            for (int i = 0; i < list.Count; i++)
            {
                var foe = list[i];
                if (foe != null && foe.Alive) enemies.Add(foe.Key);
            }
            return enemies;
        }
    }
}
