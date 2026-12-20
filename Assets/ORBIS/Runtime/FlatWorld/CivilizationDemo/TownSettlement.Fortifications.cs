using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        const float WallWorkPerSecond = 2.5f;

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
        internal int FortificationTargetTier { get; private set; }
        internal float FortificationUpgradeWork { get; private set; }
        internal int CompletedFortificationTier => FortificationWork < TownFortifications.TotalWork ? 0 :
            FortificationUpgradeWork < TownFortifications.TierTwoWork ? 1 :
            FortificationUpgradeWork < TownFortifications.AllUpgradeWork ? 2 : 3;
        internal float FortificationSectionWork => FortificationTargetTier switch
        {
            1 => FortificationWork / TownFortifications.SecondsPerSection,
            2 => FortificationUpgradeWork / (TownFortifications.TierTwoWork / TownFortifications.SectionCount),
            3 => (FortificationUpgradeWork - TownFortifications.TierTwoWork) / (TownFortifications.TierThreeWork / TownFortifications.SectionCount),
            _ => 0
        };
        internal float FortificationTierProgress => FortificationSectionWork / TownFortifications.SectionCount;
        internal int FortificationSectionTier(int i)
        {
            if (TownFortifications.Progress(FortificationWork, i) < 1) return 0;
            if (FortificationUpgradeWork < (i + 1) * (TownFortifications.TierTwoWork / TownFortifications.SectionCount)) return 1;
            return FortificationUpgradeWork < TownFortifications.TierTwoWork + (i + 1) * (TownFortifications.TierThreeWork / TownFortifications.SectionCount) ? 2 : 3;
        }
        internal int FortificationBuildingSection => !FortificationsStarted || InnerWallDemolished || CompletedFortificationTier >= FortificationTargetTier ?
            -1 : Mathf.Clamp(Mathf.FloorToInt(FortificationSectionWork), 0, TownFortifications.SectionCount - 1);
        float[] gatePositions;
        byte[] movingTiers;
        byte movingGates;
        double gateSampleTime;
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
            if (FortificationsStarted || PioneerFounded && !HasCompletedTownHall || !IssueWallTimber()) return false;
            FortificationsStarted = true;
            FortificationTargetTier = 1;
            UpgradeRevision++;
            return true;
        }

        internal bool TryUpgradeFortifications()
        {
            if (!FortificationsStarted || CompletedFortificationTier != FortificationTargetTier || FortificationTargetTier >= TownFortifications.MaxTier) return false;
            if (!IssueWallTimber()) return false;
            FortificationTargetTier++;
            UpgradeRevision++;
            return true;
        }

        internal void AdvanceFortifications(float daylightSeconds)
        {
            if (!FMath.Finite(daylightSeconds) || daylightSeconds <= 0 || !WallShiftAvailable()) return;
            int previousTier = CompletedFortificationTier;
            if (!FortificationsStarted)
            {
                if (!TryStartAutomaticFortifications()) return;
            }
            int previousSection=FortificationBuildingSection;
            if (FortificationWork < TownFortifications.TotalWork)
            {
                FortificationWork = Mathf.Min(TownFortifications.TotalWork, FortificationWork + daylightSeconds);
                UpdateFortificationTopology();
            }
            else if (FortificationTargetTier >= 2)
            {
                float limit = FortificationTargetTier == 2 ? TownFortifications.TierTwoWork : TownFortifications.AllUpgradeWork;
                FortificationUpgradeWork = Mathf.Min(limit, FortificationUpgradeWork + daylightSeconds);
            }
            if(previousSection!=FortificationBuildingSection)UpgradeRevision++;
            if (CompletedFortificationTier != previousTier) PublishWallWatch();
        }

        bool TryStartAutomaticFortifications() => !FortificationsStarted && !Village &&
            Completed >= 3 && (!HasWallAccount || Current==null) &&
            !CampFortifications(Site?.ArchitectureFamily) && StartFortifications();

        Resident FindWallBuilder(bool hasBuilding)
        {
            if(!WallShiftAvailable())return null;
            Resident first = null;
            foreach (var person in People)
            {
                if (!FitWorker(person)) continue;
                if (first != null) return first;
                first = person;
            }
            return hasBuilding && !HasWallAccount ? null : first;
        }

        void CreditWallSection(int section, float work)
        {
            int tier = FortificationTargetTier;
            float perSection = tier switch
            {
                1 => TownFortifications.SecondsPerSection,
                2 => TownFortifications.TierTwoWork / TownFortifications.SectionCount,
                _ => TownFortifications.TierThreeWork / TownFortifications.SectionCount
            };
            float limit = (section + 1) * perSection + (tier == 3 ? TownFortifications.TierTwoWork : 0);
            float current = tier == 1 ? FortificationWork : FortificationUpgradeWork;
            AdvanceFortifications(Mathf.Min(work, limit - current));
        }

        internal bool GateBuilt(int side) => (uint)side < TownFortifications.Sides &&
            TownFortifications.Progress(FortificationWork, TownFortifications.GateSection(side)) >= 1;
        internal bool GateClosed(int side) => (ClosedGateMask & (1 << side)) != 0;
        internal bool GatePassable(int side) => (uint)side < TownFortifications.Sides && ((ClosedGateMask | movingGates) & (1 << side)) == 0;
        internal int GatePresentationTier(int side) => (movingGates & (1 << side)) != 0 ? movingTiers[side] :
            Mathf.Max(1,FortificationSectionTier(TownFortifications.GateSection(side)));
        internal float GateOpening(int side)
        {
            float t = gatePositions == null ? GateClosed(side) ? 0 : 1 : gatePositions[side];
            return t * t * (3 - 2 * t);
        }

        internal void SampleGateMotion()
        {
            if (movingGates == 0) return;
            double now = Time.realtimeSinceStartupAsDouble;
            AdvanceGateMotion((float)(now - gateSampleTime));
            gateSampleTime = now;
        }

        internal void AdvanceGateMotion(float seconds)
        {
            if (movingGates == 0 || !(seconds > 0)) return;
            byte before = movingGates;
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                int bit = 1 << side;
                if ((movingGates & bit) == 0) continue;
                float target = GateClosed(side) ? 0 : 1;
                if (target == 0 && DoorwayOccupied(side)) continue;
                gatePositions[side] = Mathf.MoveTowards(gatePositions[side], target, seconds / TownFortifications.GateTravelSeconds);
                if (gatePositions[side] == target) movingGates &= (byte)~bit;
            }
            if (before != movingGates) UpdateFortificationTopology();
        }

        internal bool DoorwayOccupied(int side)
        {
            if ((uint)side >= TownFortifications.Sides) return false;
            var gate = FortificationLayout.Sections[TownFortifications.GateSection(side)];
            foreach (var person in People)
            {
                if (person.OnWallWalk) continue;
                var offset = person.Position - gate.Center;
                if (person.GuardRole is TownGuardRole.Cavalry or TownGuardRole.Artillery)
                {
                    if (EquipmentInDoorway(person,offset,gate)) return true;
                    continue;
                }
                float depth = Vector2.Dot(offset, gate.Inward);
                if (depth >= -.30f && depth <= TownFortifications.PortalHalf + .18f &&
                    Mathf.Abs(Vector2.Dot(offset, gate.Tangent)) <= TownFortifications.PortalHalf + .18f) return true;
            }
            return false;
        }

        static bool EquipmentInDoorway(Resident person, Vector2 offset, TownFortifications.Section gate)
        {
            // Authored metre envelopes over every animation, relative to the same pivot and yaw as the resident renderer.
            var footprint = MilitaryFootprint(person.GuardRole);
            var forward = person.Facing.sqrMagnitude > .0001f ? person.Facing.normalized : Vector2.up;
            var right = new Vector2(forward.y,-forward.x);
            var body = footprint.size*.5f;
            var center = offset + right*footprint.center.x + forward*footprint.center.y;
            const float half = TownFortifications.PortalHalf, fittings = .13f;
            var sweep = new Vector2(half+fittings,half*.5f+fittings);
            var difference = center - gate.Inward*(half*.5f);
            bool Overlap(Vector2 axis)
            {
                float equipment = body.x*Mathf.Abs(Vector2.Dot(right,axis)) + body.y*Mathf.Abs(Vector2.Dot(forward,axis));
                float doors = sweep.x*Mathf.Abs(Vector2.Dot(gate.Tangent,axis)) + sweep.y*Mathf.Abs(Vector2.Dot(gate.Inward,axis));
                return Mathf.Abs(Vector2.Dot(difference,axis)) <= equipment+doors;
            }
            return Overlap(gate.Tangent) && Overlap(gate.Inward) && Overlap(right) && Overlap(forward);
        }

        internal bool SetGateClosed(int side, bool closed)
        {
            // Heritage gates of a modern metropolis are permanently open monuments.
            if (closed && WallsAreCeremonial) return false;
            if (!MoveGate(side, closed)) return false;
            int bit = 1 << side;
            nightClosedGates &= (byte)~bit;
            nightGateOverrides = (byte)(IsNight && !closed ? nightGateOverrides | bit : nightGateOverrides & ~bit);
            return true;
        }

        /// <summary>Throws open every heritage gate and clears any scheduled night closures.</summary>
        internal void ReleaseCeremonialGates()
        {
            nightClosedGates = 0;
            nightGateOverrides = 0;
            if (ClosedGateMask != 0)
                for (int side = 0; side < TownFortifications.Sides; side++)
                    if ((ClosedGateMask & (1 << side)) != 0) MoveGate(side, false);
            for (int r = 0; r < ExpansionRings.Length; r++)
                if (ExpansionRings[r].ClosedGateMask != 0) ExpansionRings[r].ClosedGateMask = 0;
        }

        bool MoveGate(int side, bool closed)
        {
            if (!GateBuilt(side) || GateClosed(side) == closed || closed && DoorwayOccupied(side)) return false;
            int bit = 1 << side;
            if (navigation != null)
            {
                SampleGateMotion();
                if (gatePositions == null)
                {
                    gatePositions = new float[TownFortifications.Sides];
                    movingTiers = new byte[TownFortifications.Sides];
                    for (int i = 0; i < gatePositions.Length; i++) gatePositions[i] = GateClosed(i) ? 0 : 1;
                }
                if ((movingGates & bit) == 0) movingTiers[side] = (byte)GatePresentationTier(side);
                movingGates |= (byte)bit;
                gateSampleTime = Time.realtimeSinceStartupAsDouble;
            }
            else if (gatePositions != null) gatePositions[side] = closed ? 0 : 1;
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
            nightClosedGates = nightGateOverrides = 0;
            nightWatchFilled = false;
            FortificationTargetTier = started ? 1 : 0;
            WallOrderNotice=null;
            FortificationUpgradeWork = 0;
            movingGates = 0; gatePositions = null; movingTiers = null;
            UpdateFortificationTopology();
        }

        internal static bool ValidFortificationTiers(bool started, float baseWork, int target, float upgradeWork)
        {
            if (!FMath.Finite(baseWork) || baseWork < 0 || baseWork > TownFortifications.TotalWork ||
                !FMath.Finite(upgradeWork) || upgradeWork < 0) return false;
            if (!started) return target == 0 && baseWork == 0 && upgradeWork == 0;
            if (target == 1) return upgradeWork == 0;
            if (baseWork != TownFortifications.TotalWork) return false;
            return target == 2 ? upgradeWork <= TownFortifications.TierTwoWork :
                target == 3 && upgradeWork >= TownFortifications.TierTwoWork && upgradeWork <= TownFortifications.AllUpgradeWork;
        }

        internal void RestoreFortificationTiers(int target, float upgradeWork)
        {
            if (!ValidFortificationTiers(FortificationsStarted, FortificationWork, target, upgradeWork)) return;
            FortificationTargetTier = target;
            FortificationUpgradeWork = upgradeWork;
        }

        internal void ResetFortifications()
        {
            RestoreFortifications(false, 0, 0);
            PublishWallWatch();
        }

        static void LeaveWallWork(Resident person)
        {
            if (person.WallSection < 0) return;
            if (person.AttendingWall) ClearRoute(person);
            person.WallSection = -1;
            person.AtWall = false;
        }

        bool TryAttendFortification(Resident person, float dt)
        {
            int sectionIndex = FortificationBuildingSection;
            if (sectionIndex < 0 || !person.Carrying.IsEmpty)
            {
                LeaveWallWork(person);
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
                float depth = attempt % 2 == 0 ? 1.78f : -1.05f;
                if (section.Gate)
                {
                    offset = (attempt < 3 ? 1 : -1)*(TownFortifications.PortalHalf+.56f);
                    depth = attempt%3 == 0 ? 1.78f : attempt%3 == 1 ? -1.05f : 2.20f;
                }
                var stance = section.Center + section.Tangent * offset + section.Inward * depth;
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
            uint next = InnerWallDemolished ? 0u : TownFortifications.BlockMask(FortificationWork, ClosedGateMask, movingGates, WallBreachMask);
            if (next == FortificationBlockMask) return;
            FortificationBlockMask = next;
            if (navigation == null) return;
            navigation.UpdateFortifications(this);
            foreach (var person in People) ClearRoute(person);
        }
    }
}
