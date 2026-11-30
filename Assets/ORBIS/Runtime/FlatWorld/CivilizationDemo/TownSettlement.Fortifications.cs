using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal sealed partial class Resident
        {
            internal int WallSection = -1, WallApproach;
            internal float WallRetry;
            internal Vector2 WallStance;
            internal bool AtWall;
            internal bool AttendingWall => WallSection >= 0 && Task == Activity.Collect;
            internal bool HammeringWall => AttendingWall && AtWall && (Position - WallStance).sqrMagnitude < .0025f;
        }

        internal TownFortifications FortificationLayout => TownFortifications.For(Village);
        internal bool FortificationsStarted { get; private set; }
        internal float FortificationWork { get; private set; }
        internal byte ClosedGateMask { get; private set; }
        internal uint FortificationBlockMask { get; private set; }
        string checkedCampFamily;
        bool camp;

        internal bool CampFortifications(string family)
        {
            if (checkedCampFamily == family) return camp;
            checkedCampFamily = family;
            return camp = TownArchitecture.CampWallStyle(family);
        }

        internal bool StartFortifications()
        {
            if (FortificationsStarted) return false;
            FortificationsStarted = true;
            return true;
        }

        internal void AdvanceFortifications(float daylightSeconds)
        {
            if (!FMath.Finite(daylightSeconds) || daylightSeconds <= 0 || FortificationWork >= TownFortifications.TotalWork) return;
            if (!FortificationsStarted)
            {
                if (Village || Completed < 3 || CampFortifications(Site?.ArchitectureFamily)) return;
                StartFortifications();
            }
            FortificationWork = Mathf.Min(TownFortifications.TotalWork, FortificationWork + daylightSeconds);
            UpdateFortificationTopology();
        }

        internal bool GateBuilt(int side) => (uint)side < TownFortifications.Sides &&
            TownFortifications.Progress(FortificationWork, TownFortifications.GateSection(side)) >= 1;
        internal bool GateClosed(int side) => (ClosedGateMask & (1 << side)) != 0;

        internal bool DoorwayOccupied(int side)
        {
            if ((uint)side >= TownFortifications.Sides) return false;
            var gate = FortificationLayout.Sections[TownFortifications.GateSection(side)];
            foreach (var person in People)
            {
                var offset = person.Position - gate.Center;
                float depth = Vector2.Dot(offset, gate.Inward);
                if (depth >= -.30f && depth <= TownFortifications.PortalHalf + .18f &&
                    Mathf.Abs(Vector2.Dot(offset, gate.Tangent)) <= TownFortifications.PortalHalf + .18f) return true;
            }
            return false;
        }

        internal bool SetGateClosed(int side, bool closed)
        {
            if (!GateBuilt(side) || GateClosed(side) == closed || closed && DoorwayOccupied(side)) return false;
            int bit = 1 << side;
            ClosedGateMask = (byte)(closed ? ClosedGateMask | bit : ClosedGateMask & ~bit);
            UpdateFortificationTopology();
            return true;
        }

        internal static bool ValidFortifications(bool started, float work, byte closed)
        {
            if (!FMath.Finite(work) || work < 0 || work > TownFortifications.TotalWork || closed >= 1 << TownFortifications.Sides) return false;
            if (!started && (work != 0 || closed != 0)) return false;
            for (int side = 0; side < TownFortifications.Sides; side++)
                if ((closed & (1 << side)) != 0 && TownFortifications.Progress(work, TownFortifications.GateSection(side)) < 1) return false;
            return true;
        }

        internal void RestoreFortifications(bool started, float work, byte closedGateMask)
        {
            if (!ValidFortifications(started, work, closedGateMask)) return;
            FortificationsStarted = started;
            FortificationWork = work;
            ClosedGateMask = closedGateMask;
            UpdateFortificationTopology();
        }

        internal void ResetFortifications() => RestoreFortifications(false, 0, 0);

        // When a town is observed its foreman actually walks to the working scaffold.
        // The crew's construction clock is shared with unobserved towns and never advances here.
        internal bool TryAttendFortification(Resident person, float dt)
        {
            if (person.Index != 0) return false;
            int sectionIndex = Mathf.FloorToInt(FortificationWork / TownFortifications.SecondsPerSection);
            if (!FortificationsStarted || sectionIndex >= TownFortifications.SectionCount || !person.Carrying.IsEmpty)
            {
                if (person.AttendingWall) ClearRoute(person);
                person.WallSection = -1;
                person.AtWall = false;
                return false;
            }
            // Finish the current delivery/harvest and begin the assignment after returning to the depot.
            if (person.Task != Activity.Collect || navigation == null) return false;
            if (person.WallSection != sectionIndex)
            {
                ClearRoute(person);
                person.WallSection = sectionIndex; person.WallApproach = 0; person.WallRetry = 0; person.AtWall = false;
            }
            if (person.HammeringWall) return true;
            var section = FortificationLayout.Sections[sectionIndex];
            if (!person.HasGoal)
            {
                person.WallRetry -= dt;
                if (person.WallRetry > 0 || !navigation.CanRequestResidentPath) return true;
                // Try both sides and both ends; some sections back onto an existing cottage.
                int attempt = person.WallApproach++ % 6, along = attempt / 2;
                float offset = along == 0 ? 0 : section.Length * (along == 1 ? .31f : -.31f);
                var stance = section.Center + section.Tangent * offset + section.Inward * (attempt % 2 == 0 ? 1.78f : -1.05f);
                if (!navigation.TryFindLocal(this, person.Position, stance, out var path))
                {
                    person.WallRetry = .32f;
                    return true;
                }
                person.WallStance = person.RouteGoal = stance;
                person.Route = path; person.Waypoint = 0; person.HasGoal = true;
            }
            if (Travel(person, person.WallStance, dt))
            {
                person.AtWall = true;
                person.Walking = false;
                person.Facing = (section.Center - person.Position).normalized;
            }
            return true;
        }

        void UpdateFortificationTopology()
        {
            uint next = TownFortifications.BlockMask(FortificationWork, ClosedGateMask);
            if (next == FortificationBlockMask) return;
            FortificationBlockMask = next;
            if (navigation == null) return;
            navigation.UpdateFortifications(this);
            foreach (var person in People) ClearRoute(person);
        }
    }
}
