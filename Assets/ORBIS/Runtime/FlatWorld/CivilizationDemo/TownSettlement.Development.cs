using System;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal double DevelopmentDay = double.NaN;
        double pendingWorkSeconds;
        const double WorkQuantum = .25;
        const float BuildingWorkPerSecond = 1.25f;

        // Game solar noon follows FlatSkyRenderer.Sun(180, day, true). Integrate the
        // daylight window analytically, taking declination at the middle of each day.
        // Batching the same calendar interval at a different zoom gives the same exposure.
        internal static double DaylightDays(double from, double until, double longitude, double latitude)
        {
            if (until <= from) return 0;
            double cycles = Math.Floor((until - from) / 360);
            // Opposite orbital seasons have complementary day lengths over a full year.
            double total = cycles * 180;
            from += cycles * 360;
            double offset = longitude / (2 * Math.PI);
            double tanLatitude = Math.Tan(latitude);
            while (from < until)
            {
                double day = Math.Floor(from), end = Math.Min(day + 1, until);
                double season = (day % 360 + .5 - 80) * Math.PI / 180;
                double declination = Math.Asin(Math.Sin(23.44 * Math.PI / 180) * Math.Sin(season));
                double cosine = -tanLatitude * Math.Tan(declination);
                if (cosine <= -1) total += end - from;
                else if (cosine < 1)
                {
                    double halfDay = Math.Acos(cosine) / (2 * Math.PI);
                    total += LitUntil(end - day + offset, halfDay) - LitUntil(from - day + offset, halfDay);
                }
                from = end;
            }
            return total;
        }

        static double LitUntil(double phase, double halfDay)
        {
            double cycle = Math.Floor(phase);
            return 2 * halfDay * cycle + Math.Max(0, Math.Min(2 * halfDay, phase - cycle - .5 + halfDay));
        }

        internal void AdvanceTo(double day, int workRate)
        {
            SampleGateMotion();
            double from = DevelopmentDay;
            DevelopmentDay = day;
            if (Site?.City?.World is EmpireCraft.Core.EmpireWorld world && watchMonth != world.Month) PublishWallWatch();
            else if (CompletedFortificationTier > 0 && frontStampAtRead != EmpireCraft.Core.FrontSystem.TerritoryStamp)
                ReadWallDamage();
            if (workRate <= 0 || double.IsNaN(from) || day <= from || Site == null) return;
            int months = (int)Math.Min(110, Math.Floor(day / EmpireCraft.Core.EmpireRunner.DaysPerMonth) -
                Math.Floor(from / EmpireCraft.Core.EmpireRunner.DaysPerMonth));
            if (months > 0) FeedHouseholds(months);
            ServeMeals(from, day);
            AdvanceBackgroundFields(from, day);
            SyncExpansionSiegeGates(UnderSiegeBlockade);
            if (navigation != null) return;
            bool modernPending = IsModernMetropolis && !Village && ModernPlannedBlockCount > 0 && ModernCompletedBlocks < ModernTargetBlocks;
            bool expansionPending = modernPending || (CanExpandUrbanRings &&
                (UrbanExpansionTier < 2 || !ExpansionRings[1].Completed || CountCompletedExpansionLots(2) < CountDryExpansionLots(2) ||
                 HasPendingWallDemolitionOrInfill));
            if (Current == null && !expansionPending && (FortificationsStarted && CompletedFortificationTier == FortificationTargetTier ||
                !FortificationsStarted && (Village || CampFortifications(Site.ArchitectureFamily)))) return;
            double lit = DaylightDays(from, day, Site.Location.Longitude, Site.Location.Latitude);
            AdvanceDevelopment(lit * FlatWorldApp.CalendarSecondsPerDay * workRate, Site.Population);
        }

        internal void AdvanceDevelopment(double daylightSeconds, int population)
        {
            if (navigation != null || daylightSeconds <= 0 || double.IsNaN(daylightSeconds) || double.IsInfinity(daylightSeconds) ||
                !Village && population <= 0) return;
            pendingWorkSeconds += daylightSeconds;
            double quanta = Math.Floor((pendingWorkSeconds + 1e-9) / WorkQuantum);
            pendingWorkSeconds = Math.Max(0, pendingWorkSeconds - quanta * WorkQuantum);
            double seconds = quanta * WorkQuantum;
            // Towns outside the street simulation use census-based labor shifts.
            // Quarter-second quanta make their catch-up independent of frame rate.
            float productivity = Village ? .5f : population < 100 ? .625f : population < 1000 ? 1f : 1.5f;
            while (seconds > 0)
            {
                var lot = Current;
                double slice = seconds;
                if (lot != null)
                    slice = Math.Min(slice, Math.Ceiling((lot.Work - lot.Done) / (productivity * WorkQuantum)) * WorkQuantum);
                float baseWallRemaining = FortificationsStarted ? Math.Max(0f, TownFortifications.TotalWork - FortificationWork) : TownFortifications.TotalWork;
                AdvanceFortifications((float)Math.Min(slice, TownFortifications.TotalWork + TownFortifications.AllUpgradeWork));
                if (lot == null)
                {
                    if (FortificationWork >= TownFortifications.TotalWork && slice > baseWallRemaining)
                        AdvanceUrbanGrowth((float)(slice - baseWallRemaining), population, liveForeground: false);
                    return;
                }
                CreditBuildingWork(lot, (float)slice * productivity);
                seconds -= slice;
            }
        }

        void CreditBuildingWork(Lot lot, float work)
        {
            lot.Done = Math.Min(lot.Work, lot.Done + work);
            if (lot.Done < lot.Work) return;
            Completed++;
            foreach (var person in People)
                if (person.Task == Activity.Deliver || person.Task == Activity.Build)
                    ChangeWork(person, Activity.Return);
        }

        internal int BuildersAtSite
        {
            get
            {
                var lot = Current;
                if (IsNight || lot == null) return 0;
                int count = 0;
                foreach (var person in People)
                    if (person.GuardRole == TownGuardRole.Civilian && person.Task == Activity.Build &&
                        person.Destination == Completed && AtBuildingDoor(person, lot)) count++;
                return count;
            }
        }

        static bool AtBuildingDoor(Resident person, Lot lot) =>
            (person.Position - Door(lot, person.Index)).sqrMagnitude < .0025f;
    }
}
