using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // The street grid ends at the foot of the stair. Above it the resident
        // follows the same centreline that the stair and wall-walk meshes use.
        internal sealed partial class Resident
        {
            internal int OrderedWallSection = -1, WallSide = -1, WallSlot = -1, WallGuardSection = -1;
            internal int WallOrder = -1, WallSearch;
            internal string WallOrderFeedback;
            internal bool OnWallWalk, WallFighting;
            internal float WallProgress, WallHeight, WallStrikePhase, WallSearchDelay;
            internal float WallArrivalOffset;
            internal TownGuardRole DisplayGuardRole => OnWallWalk && IsFieldTroop(GuardRole) ? TownGuardRole.Infantry : GuardRole;
        }

        sealed class WallPassage
        {
            internal readonly Vector3[] Points;
            readonly float[] distances;
            internal float Length => distances[distances.Length - 1];
            internal WallPassage(Vector3[] points)
            {
                Points = points;
                distances = new float[points.Length];
                for (int i = 1; i < points.Length; i++)
                    distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            }
            internal Vector3 Sample(float progress)
            {
                float at = progress * Length;
                int i = 1;
                while (i < distances.Length - 1 && at > distances[i]) i++;
                return Vector3.Lerp(Points[i - 1], Points[i], Mathf.InverseLerp(distances[i - 1], distances[i], at));
            }
        }

        WallPassage[] wallPassages;
        internal bool WallContactActive => WallDrillActive || contactCorps >= 0;
        // Reserve the roll in order: resident guards, exercise partners,
        // torch patrols, then any remaining places in a tower or the court.
        internal int UnassignedInfantry => Site?.City == null ? MaxCrew :
            Math.Max(0, Recruited(TownGuardRole.Infantry) - Represented(TownGuardRole.Infantry));
        internal int DrillSlots => WallDrillActive ?
            Math.Min(Math.Min(TownWallWalk.SlotsPerSide, Represented(TownGuardRole.Infantry)), UnassignedInfantry) : 0;
        internal int AvailableWallOpponents => WallDrillActive ? DrillSlots :
            Site?.City==null ? 0 : TownWallDefense.AssaultRoll(Site.City,Site.Key,Site.Tile,(int)contactRealm,WallContactSide,null);
        internal int WallContactSide { get; private set; } = -1;
        internal float WallContactSeconds { get; private set; }
        internal bool WallDrillActive { get; private set; }
        internal string WallEnemyFamily { get; private set; }
        long contactCorps = -1, contactRealm = -1;
        int contactMonth = -1, watchMonth = -1;
        float contactPoll;
        static Vector2 PlanPoint(Vector3 position) => new Vector2(position.x, position.z);

        bool BuiltPost(int side, int slot) => FortificationSectionTier(TownWallWalk.StairSection(side, slot)) > 0 &&
            FortificationSectionTier(TownWallWalk.PostSection(side, slot)) > 0 &&
            (WallBreachMask & (1u << TownWallWalk.StairSection(side, slot) | 1u << TownWallWalk.PostSection(side, slot))) == 0;

        WallPassage Passage(int side, int slot)
        {
            if (!BuiltPost(side, slot)) return null;
            wallPassages ??= new WallPassage[TownFortifications.Sides * TownWallWalk.SlotsPerSide];
            int index = side * TownWallWalk.SlotsPerSide + slot;
            if (wallPassages[index] == null && TownWallWalk.TryRoute(this, side, slot, out var points))
                wallPassages[index] = new WallPassage(points);
            return wallPassages[index];
        }

        internal int StandingWallRingsMask
        {
            get
            {
                if (Village) return CompletedFortificationTier > 0 ? 1 : 0;
                // Heritage walls of a modern metropolis no longer form a defensive line.
                if (WallsAreCeremonial) return 0;
                int mask = 0;
                if (CompletedFortificationTier > 0 && !InnerWallCleared) mask |= 1;
                if (ExpansionRings.Length >= 1 && ExpansionRings[0].Completed && !MiddleWallCleared) mask |= 2;
                if (ExpansionRings.Length >= 2 && ExpansionRings[1].Completed) mask |= 4;
                return mask;
            }
        }

        internal int CapturedWallRingsMask =>
            Site?.City != null ? TownWallDefense.CapturedRingsMask(Site.City, Site.Key, Site.Tile) : 0;

        internal int ActiveDefenseWallEra =>
            Site?.City != null ? TownWallDefense.ActiveDefenseRingEra(Site.City, Site.Key, Site.Tile) : 0;

        internal int RemainingWallRingCount =>
            Site?.City != null ? TownWallDefense.RemainingRingCount(Site.City, Site.Key, Site.Tile) : ActiveWallEraCount;

        internal bool IsWallRingCaptured(int era) =>
            era >= 1 && era <= 3 && (CapturedWallRingsMask & (1 << (era - 1))) != 0;

        internal string ActiveBesiegerName
        {
            get
            {
                var city = Site?.City;
                if (city?.World == null) return null;
                long rid = TownWallDefense.ActiveBesiegerRealm(city, Site.Key, Site.Tile);
                if (rid < 0) return null;
                var realm = city.World.RealmByKey(rid);
                return realm?.GetKingdomName();
            }
        }

        internal void PublishWallWatch()
        {
            var city = Site?.City;
            if (city?.World == null || !city.Alive || city.World != EmpireWorld.Current || city.World.PendingPortedState != null) return;
            int standingMask = StandingWallRingsMask;
            int tier = WallsAreCeremonial ? 0 : Math.Max(CompletedFortificationTier, standingMask != 0 ? 1 : 0);
            int count = tier > 0 ? CrewSize(Village, Site.Population) : 0, watches = 0;
            // Visiting a town materializes the very same default watches.
            for (int i = 0; i < count; i++)
                if ((i < roster.Length ? roster[i].GuardRole : InitialGuardRole(i)) == TownGuardRole.Infantry) watches++;
            TownWallDefense.Sync(city, Site.Key, Site.Tile, tier, Math.Min(watches,Recruited(TownGuardRole.Infantry)), standingMask);
            watchMonth = city.World.Month;
            ReadWallDamage();
        }

        void UpdateWallContact(float dt)
        {
            if (navigation == null) return;
            var city = Site?.City;
            contactPoll -= dt;
            if (contactPoll <= 0 || contactMonth != (city?.World?.Month ?? -1))
            {
                contactMonth = city?.World?.Month ?? -1;
                contactPoll = .4f;
                ReadWallDamage();
                if (city != null && TownWallDefense.TryGetContact(city, Site.Key, Site.Tile, out var contact))
                {
                    WallHasAssaultInfantry = contact.HasAssaultInfantry;
                    bool newForce = WallDrillActive || contactCorps != contact.CorpsId || contactRealm != contact.RealmId;
                    int side = contact.Side >= 0 || newForce ? contact.Side : WallContactSide;
                    bool changed = newForce || WallContactSide != side;
                    WallDrillActive = false;
                    if (changed)
                    {
                        contactCorps = contact.CorpsId;
                        contactRealm = contact.RealmId;
                        WallContactSide = side;
                        WallEnemyFamily = Names.PeopleOf(city.World.RealmByKey(contact.RealmId));
                        StartEncounterClock();
                    }
                }
                else if (WallContactActive && (!WallDrillActive || DrillSlots == 0)) EndWallContact();
            }
            if (WallContactActive) WallContactSeconds += dt;
        }

        void EndWallContact()
        {
            WallContactSide = -1;
            WallContactSeconds = 0;
            contactCorps = contactRealm = -1;
            WallEnemyFamily = null;
            WallDrillActive = false;
            WallHasAssaultInfantry = false;
            breachAssault?.Clear();
        }

        void StartEncounterClock()
        {
            WallContactSeconds = 0;
            foreach (var guard in People) guard.WallArrivalOffset = 0;
        }

        internal float WallEncounterSeconds(Resident guard) => WallContactSeconds - guard.WallArrivalOffset;

        internal bool ToggleWallDrill()
        {
            if (WallDrillActive) { EndWallContact(); return true; }
            contactPoll = 0;
            UpdateWallContact(0);
            if (navigation == null || WallContactActive || UnassignedInfantry == 0) return false;
            foreach (var person in People)
            {
                if (person.GuardRole != TownGuardRole.Infantry) continue;
                int first = person.WallSide >= 0 ? person.WallSide : DesiredSide(person);
                for (int i = 0; i < TownFortifications.Sides; i++)
                {
                    int side = (first + i) % TownFortifications.Sides;
                    if (Passage(side, 0) == null && Passage(side, 1) == null) continue;
                    WallContactSide = side;
                    WallDrillActive = true;
                    WallHasAssaultInfantry = true;
                    StartEncounterClock();
                    WallEnemyFamily = Site?.Family;
                    return true;
                }
            }
            return false;
        }

        internal bool OrderWallPost(int index, int section)
        {
            if ((uint)index >= People.Length || section < -1 || section >= TownFortifications.SectionCount) return false;
            var p = People[index];
            if (p.GuardRole != TownGuardRole.Infantry || (section >= 0 && FortificationSectionTier(section) == 0)) return false;
            if (section >= 0)
            {
                int side = section / TownFortifications.SectionsPerSide;
                bool usable = false;
                for (int slot = 0; slot < TownWallWalk.SlotsPerSide; slot++)
                    if (Passage(side, slot) != null && (section == TownFortifications.GateSection(side) ||
                        TownWallWalk.PostSection(side, slot) == section) && !ClaimedWallSlot(p, side, slot))
                        usable = true;
                if (!usable) { p.WallOrderFeedback = "这段墙暂时没有可用战位"; return false; }
            }
            p.WallOrderFeedback = null;
            p.OrderedWallSection = section;
            p.WallSearch = 0;
            p.WallSearchDelay = 0;
            return true;
        }

        int DesiredSide(Resident person)
        {
            if (person.OrderedWallSection >= 0) return person.OrderedWallSection / TownFortifications.SectionsPerSide;
            int home = person.Index % TownFortifications.Sides;
            if (WallContactSide < 0) return home;
            int rank = 0;
            foreach (var other in People)
            {
                if (other == person) break;
                if (other.GuardRole == TownGuardRole.Infantry && other.OrderedWallSection < 0) rank++;
            }
            if (rank < TownWallWalk.SlotsPerSide) return WallContactSide;
            return home == WallContactSide ? (home + 1 + rank % 3) % TownFortifications.Sides : home;
        }

        int WallOrderFor(Resident p) => p.OrderedWallSection >= 0 ? TownFortifications.Sides + p.OrderedWallSection : DesiredSide(p);
        bool WantsWall(Resident p) => OnWatch(p) && p.Carrying.IsEmpty && p.BreachPost < 0;

        bool ClaimedWallSlot(Resident person, int side, int slot)
        {
            foreach (var other in People)
                if (other != person && other.WallSide == side && other.WallSlot == slot) return true;
            return false;
        }

        static void ReleaseWallPost(Resident p)
        {
            p.WallSide = p.WallSlot = p.WallGuardSection = p.WallOrder = -1;
            p.WallHeight = p.WallStrikePhase = p.WallProgress = p.WallArrivalOffset = 0;
            p.OnWallWalk = p.WallFighting = p.AtPost = false;
            ClearRoute(p);
        }

        bool TryWallWatch(Resident p, float dt)
        {
            if (!FortificationsStarted) return false;
            int order = WallOrderFor(p);
            if (p.WallSide >= 0 && p.WallOrder != order) ReleaseWallPost(p);
            if (p.WallSide < 0)
            {
                p.WallSearchDelay -= dt;
                if (p.WallSearchDelay > 0 || !navigation.CanRequestResidentPath) return p.OrderedWallSection >= 0;
                int slots = TownWallWalk.SlotsPerSide, side = DesiredSide(p);
                int choices = p.OrderedWallSection >= 0 ? slots : slots * TownFortifications.Sides;
                for (int i = 0; i < choices; i++)
                {
                    int candidate = (p.WallSearch + i) % choices;
                    int candidateSide = (side + candidate / slots) % TownFortifications.Sides;
                    int slot = (p.Index / TownFortifications.Sides + candidate % slots) % slots;
                    if (p.OrderedWallSection >= 0 && p.OrderedWallSection != TownFortifications.GateSection(side)
                        && p.OrderedWallSection != TownWallWalk.PostSection(side, slot)) continue;
                    if (!BuiltPost(candidateSide, slot)) continue;
                    if (ClaimedWallSlot(p, candidateSide, slot)) continue;
                    var passage = Passage(candidateSide, slot);
                    if (passage == null) continue;
                    Vector2 foot = PlanPoint(passage.Points[0]);
                    if (!navigation.TryFindLocal(this, p.Position, foot, out var path))
                    {
                        p.WallSearch = (candidate + 1) % choices;
                        p.WallSearchDelay = .18f;
                        return true;
                    }
                    ClearRoute(p);
                    p.WallSide = candidateSide; p.WallSlot = slot; p.WallOrder = order;
                    p.WallArrivalOffset = WallContactSide == candidateSide ? Mathf.Max(0, TownWallEncounter.LocalSeconds(WallContactSeconds, slot)) : 0;
                    p.GuardPost = PlanPoint(passage.Points[passage.Points.Length - 1]);
                    p.RouteGoal = foot; p.HasGoal = true; p.Route = path; p.AtPost = false;
                    break;
                }
                if (p.WallSide < 0) { p.WallSearchDelay = 1f; return p.OrderedWallSection >= 0; }
            }
            var selected = Passage(p.WallSide, p.WallSlot);
            if (selected == null) { ReleaseWallPost(p); return false; }
            Vector2 entry = PlanPoint(selected.Points[0]);
            if (!p.HasGoal || p.Route == null)
            {
                if (!navigation.CanRequestResidentPath) return true;
                if (!navigation.TryFindLocal(this, p.Position, entry, out var path))
                {
                    ReleaseWallPost(p); p.WallSearch++; p.WallSearchDelay = .25f; return true;
                }
                ClearRoute(p); p.RouteGoal = entry; p.Route = path; p.HasGoal = true;
            }
            if (Travel(p, entry, dt))
            {
                p.OnWallWalk = true;
                p.WallProgress = 0;
                p.WallGuardSection = SectionUnderFoot(p);
            }
            return true;
        }

        void WalkRampart(Resident p, float dt)
        {
            var passage = Passage(p.WallSide, p.WallSlot);
            if (passage == null)
            {
                LeaveBrokenWalk(p, dt);
                return;
            }
            bool up = WantsWall(p) && p.WallOrder == WallOrderFor(p);
            float next = Mathf.MoveTowards(p.WallProgress, up ? 1 : 0, dt * 1.65f / passage.Length);
            var point = passage.Sample(next);
            Vector2 offset = PlanPoint(point) - p.Position;
            p.Walking = next != p.WallProgress;
            if (offset.sqrMagnitude > .0000001f) p.Facing = offset.normalized;
            p.Position = PlanPoint(point); p.WallHeight = point.y; p.WallProgress = next;
            p.WallGuardSection = SectionUnderFoot(p);
            p.AtPost = up && next == 1;
            float encounter = WallEncounterSeconds(p);
            p.WallFighting = p.AtPost && WallHasAssaultInfantry && ActiveBreachSection < 0 &&
                WallContactSide == p.WallSide && TownWallEncounter.AtParapet(encounter, p.WallSlot);
            p.WallStrikePhase = p.WallFighting ? TownWallEncounter.StrikePhase(encounter, p.WallSlot) : 0;
            if (p.AtPost) p.Facing = -FortificationLayout.Sections[p.WallGuardSection].Inward;
            if (!up && next == 0) ReleaseWallPost(p);
        }

        void RestoreWallFooting(Resident p)
        {
            if (p.WallSide < 0) return;
            var passage = Passage(p.WallSide, p.WallSlot);
            if (passage == null)
            {
                if (p.OnWallWalk) LeaveBrokenWalk(p, 60);
                else ReleaseWallPost(p);
                return;
            }
            p.GuardPost = PlanPoint(passage.Points[passage.Points.Length - 1]);
            if (!p.OnWallWalk) return;
            var point = passage.Sample(p.WallProgress);
            p.Position = PlanPoint(point); p.WallHeight = point.y;
            p.WallGuardSection = SectionUnderFoot(p);
            p.AtPost = p.WallProgress == 1 && WantsWall(p);
        }

        int SectionUnderFoot(Resident p)
        {
            int first = p.WallSide * TownFortifications.SectionsPerSide;
            for (int i = first; i < first + TownFortifications.SectionsPerSide - 1; i++)
            {
                var section = FortificationLayout.Sections[i];
                if (Vector2.Dot(p.Position - section.Center, section.Tangent) <= section.Length * .5f) return i;
            }
            return first + TownFortifications.SectionsPerSide - 1;
        }

        void ParkWallPost(Resident p)
        {
            if (p.WallSide < 0) return;
            if (p.OnWallWalk)
            {
                var route = Passage(p.WallSide, p.WallSlot);
                p.Position = route == null ? Depot(p.Index) : PlanPoint(route.Points[0]);
            }
            ReleaseWallPost(p);
        }
    }
}
