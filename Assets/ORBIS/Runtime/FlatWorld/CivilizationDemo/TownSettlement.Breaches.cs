using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal sealed partial class Resident
        {
            internal int BreachPost = -1;
            internal bool BreachFighting;
            internal Vector2 BreachStation;
            internal float BreachRetryAfter;
        }

        ulong wallDamage;
        int frontStampAtRead = -1;
        internal uint WallBreachMask { get; private set; }
        internal int ActiveBreachSection { get; private set; } = -1;
        internal int LastVolleyMonth { get; private set; } = -1;
        internal int LastVolleySection { get; private set; } = -1;
        internal string LastVolleyFamily { get; private set; }
        internal bool WallHasAssaultInfantry { get; private set; }
        TownBreachApproach breachAssault;
        Vector2[] breachStations;
        int usableStations;
        internal TownBreachApproach BreachAssault => breachAssault ??= new TownBreachApproach();

        internal int WallDamageStage(int section) => (uint)section < TownFortifications.SectionCount ?
            (int)((wallDamage >> (section * 2)) & 3) : 0;

        void ReadWallDamage()
        {
            frontStampAtRead = FrontSystem.TerritoryStamp;
            var city = Site?.City;
            ulong next = city == null ? 0 : TownWallDefense.DamageStages(city, Site.Key, Site.Tile);
            if (city != null && TownWallDefense.TryGetLastVolley(city, Site.Key, Site.Tile, out var volley))
            {
                if (LastVolleyMonth != volley.Month || LastVolleySection != volley.Section)
                {
                    LastVolleySection = volley.Section; LastVolleyMonth = volley.Month;
                    var realm = city.World.RealmByKey(volley.RealmId);
                    LastVolleyFamily = realm == null ? null : Names.PeopleOf(realm);
                }
            }
            else { LastVolleySection = LastVolleyMonth = -1; LastVolleyFamily = null; }
            if (next == wallDamage) return;
            wallDamage = next;
            uint mask = 0;
            for (int i = 0; i < TownFortifications.SectionCount; i++)
                if (WallDamageStage(i) == 3 && !FortificationLayout.Sections[i].Gate) mask |= 1u << i;
            if (mask == WallBreachMask) return;
            WallBreachMask = mask;
            wallPassages = null;
            UpdateFortificationTopology();
            foreach (var p in roster)
            {
                int order = p.OrderedWallSection;
                if (order < 0 || mask == 0) continue;
                int side = order / TownFortifications.SectionsPerSide;
                bool available = false;
                for (int slot = 0; slot < TownWallWalk.SlotsPerSide && !available; slot++)
                    if (order == TownFortifications.GateSection(side) || order == TownWallWalk.PostSection(side, slot))
                        available = Passage(side, slot) != null;
                if (!available)
                {
                    p.OrderedWallSection = -1;
                    p.WallOrderFeedback = "战位已损毁，已转入机动驻防";
                }
            }
            breachAssault?.Clear();
        }

        internal bool TryFindAssaultPath(Vector2 from, Vector2 to, out Vector2[] path)
        {
            path = null;
            return navigation != null && navigation.CanRequestResidentPath && navigation.TryFindLocal(this, from, to, out path);
        }

        internal bool ClearBreachStance(Vector2 from, Vector2 to) =>
            navigation == null || navigation.CanWorkAt(this, from, to);

        int BreachToDefend()
        {
            if (WallDrillActive || WallBreachMask == 0) return -1;
            uint candidates = WallBreachMask;
            if (WallContactActive)
            {
                if (WallContactSide < 0) return -1;
                const int perSide = TownFortifications.SectionsPerSide;
                candidates &= ((1u << perSide) - 1) << (WallContactSide * perSide);
            }
            if (candidates == 0) return -1;
            if (LastVolleySection >= 0 && (candidates & (1u << LastVolleySection)) != 0) return LastVolleySection;
            if (ActiveBreachSection >= 0 && (candidates & (1u << ActiveBreachSection)) != 0) return ActiveBreachSection;
            for (int section = 0; section < TownFortifications.SectionCount; section++)
                if ((candidates & (1u << section)) != 0) return section;
            return -1;
        }

        static void LeaveBreach(Resident p)
        {
            if (p.BreachPost < 0) return;
            p.BreachPost = -1;
            p.BreachFighting = false;
            if (!p.OnWallWalk) { p.AtPost = false; ClearRoute(p); }
        }

        void DeployAtBreach(float dt)
        {
            if (WallBreachMask == 0 && ActiveBreachSection < 0) return;
            int section = BreachToDefend();
            bool changed = section != ActiveBreachSection;
            ActiveBreachSection = section;
            if (section >= 0 && (changed || breachStations == null))
            {
                breachStations ??= new Vector2[TownBreachApproach.Slots];
                usableStations = 0;
                for (int slot = 0; slot < breachStations.Length; slot++)
                    if (TownBreachApproach.TryGuardPoint(this, section, slot, out breachStations[slot]))
                        usableStations |= 1 << slot;
            }
            int filled = 0;
            foreach (var p in People)
            {
                p.BreachRetryAfter = Mathf.Max(0, p.BreachRetryAfter - dt);
                if (changed || !OnWatch(p) || !p.Carrying.IsEmpty) LeaveBreach(p);
                if (p.BreachPost >= 0) filled |= 1 << p.BreachPost;
            }
            if (section < 0) { breachAssault?.Clear(); return; }
            for (int slot = 0; slot < TownBreachApproach.Slots; slot++)
            {
                if ((filled & (1 << slot)) != 0 || (usableStations & (1 << slot)) == 0) continue;
                Resident nearest = null;
                float best = float.PositiveInfinity;
                var opening = FortificationLayout.Sections[section].Center;
                foreach (var p in People)
                {
                    if (!OnWatch(p) || !p.Carrying.IsEmpty || p.BreachPost >= 0 || p.BreachRetryAfter > 0) continue;
                    float distance = (p.Position - opening).sqrMagnitude;
                    if (distance < best) { best = distance; nearest = p; }
                }
                if (nearest == null) break;
                if (!nearest.OnWallWalk) ReleaseWallPost(nearest);
                nearest.BreachPost = slot;
                nearest.BreachStation = breachStations[slot];
                nearest.AtPost = nearest.WallFighting = false;
            }
            if (WallHasAssaultInfantry) BreachAssault.Tick(this, dt);
            else breachAssault?.Clear();
        }

        void HoldBreach(Resident p, float dt)
        {
            if (!p.AtPost)
            {
                if (!Travel(p, p.BreachStation, dt))
                {
                    // An inaccessible station should not monopolize the closest guard.
                    if (p.Route == null && p.RouteRetry > 0)
                    {
                        LeaveBreach(p);
                        p.BreachRetryAfter = 2.5f;
                    }
                    return;
                }
                p.AtPost = true; p.Walking = false;
            }
            p.Facing = -FortificationLayout.Sections[ActiveBreachSection].Inward;
            Vector2 intruder = default;
            p.BreachFighting = breachAssault != null &&
                breachAssault.TryPose(p.BreachPost, out intruder, out _, out bool arrived) && arrived &&
                (intruder - p.Position).sqrMagnitude <= 1.32f * 1.32f;
            if (p.BreachFighting) p.Facing = (intruder - p.Position).normalized;
        }

        // A sentry on a collapsing span drops to the first usable footing on
        // its inner face. A broken stair never becomes an invisible walkway.
        void LeaveBrokenWalk(Resident p, float dt)
        {
            var section = FortificationLayout.Sections[SectionUnderFoot(p)];
            var inside = section.Center + section.Inward * 1.10f +
                section.Tangent * Vector2.Dot(p.Position - section.Center, section.Tangent);
            if (navigation != null && !navigation.CanWorkAt(this, inside, inside))
            {
                var stair = TownWallWalk.StairFoot(Village, p.WallSide, p.WallSlot);
                inside = PlanPoint(stair);
            }
            p.AtPost = p.WallFighting = false;
            bool falling = p.WallHeight > 0;
            p.WallHeight = Mathf.Max(0, p.WallHeight - dt * 4.5f);
            if (falling && p.WallHeight == 0 && !WallDrillActive) p.Health = Mathf.Max(1, p.Health - 12);
            p.Position = Vector2.MoveTowards(p.Position, inside, dt * 3.5f);
            if (p.WallHeight <= 0 && (inside - p.Position).sqrMagnitude < .0025f) ReleaseWallPost(p);
        }
    }
}
