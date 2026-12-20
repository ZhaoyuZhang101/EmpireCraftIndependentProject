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
            bool served = ProvisionMeals(from,day);
            ServeMeals(from, day, served || months>0);
            AdvanceBackgroundFields(from, day);
            SyncExpansionSiegeGates(UnderSiegeBlockade);
            double daylight=-1;
            FieldShift(from,day,workRate,ref daylight);
            double diverted=RecoveryShift(from,day,workRate,ref daylight);
            diverted+=DistrictShift(from,day,workRate,ref daylight,diverted);
            diverted+=UpgradeShift(from,day,workRate,ref daylight,diverted);
            diverted+=FacilityShift(from,day,workRate,ref daylight,diverted);
            if (navigation != null) return;
            bool modernPending = IsModernMetropolis && !Village &&
                (ActiveModernSites.Count>0 || ModernCompletedBlocks<ModernTargetBlocks ||
                 PioneerFounded && (ModernPlannedBlockCount==0 || ModernCompletedBlocks<ModernPlannedBlockCount &&
                     ModernCompletedBlocks<ComputeModernBlockDemand(ModernPlannedBlockCount,Site.Population)));
            bool expansionPending = modernPending || (CanExpandUrbanRings &&
                (UrbanExpansionTier < 2 || !ExpansionRings[1].Completed || CountCompletedExpansionLots(2) < CountDryExpansionLots(2) ||
                 HasPendingPioneerFarm || HasPendingWallDemolitionOrInfill));
            if (Current == null && !expansionPending && (FortificationsStarted && CompletedFortificationTier == FortificationTargetTier ||
                !FortificationsStarted && (Village || CampFortifications(Site.ArchitectureFamily)))) return;
            if (daylight<0) daylight=DaylightDays(from,day,Site.Location.Longitude,Site.Location.Latitude)
                * FlatWorldApp.CalendarSecondsPerDay * workRate;
            // The civic ledger is measured in calendar days. An accelerated
            // clock already advances the date faster than a normal frame.
            AdvanceDevelopment((daylight-diverted)/(HasLocalContracts || PioneerFounded ||
                HasWallAccount && FortificationBuildingSection>=0 ? workRate : 1), Site.Population);
        }

        // Off-camera the same shift is represented by one headcount. Entering
        // street view lends it existing adult residents, never extra production.
        internal int ConstructionShift(int population) => AvailableCrew(population,false);

        internal void AdvanceDevelopment(double daylightSeconds, int population)
        {
            if (navigation != null || daylightSeconds <= 0 || double.IsNaN(daylightSeconds) || double.IsInfinity(daylightSeconds)) return;
            int hands=ConstructionShift(population);
            // Don't accrue a shift, spend timber or discard the last worked
            // fraction of a second while a project has no available builders.
            if (hands==0 || WallHasBuildingShift && !WallShiftAvailable()) return;
            pendingWorkSeconds += daylightSeconds;
            double quanta = Math.Floor((pendingWorkSeconds + 1e-9) / WorkQuantum);
            pendingWorkSeconds = Math.Max(0, pendingWorkSeconds - quanta * WorkQuantum);
            double seconds = quanta * WorkQuantum;
            // Towns outside the street simulation use census-based labor shifts.
            // Quarter-second quanta make their catch-up independent of frame rate.
            float productivity = HasLocalContracts ? hands*.05f : Village ? .5f : hands<=1 ? .625f : hands*.5f;
            while (seconds > 0)
            {
                if(HasWallAccount)
                {
                    seconds-=WallShift(seconds);
                    if(seconds<=0)return;
                }
                var lot = Current;
                if (lot != null && !IssueBuildingTimber()) return;
                double slice = seconds;
                if (lot != null)
                    slice = Math.Min(slice, Math.Ceiling((lot.Work - lot.Done) / (productivity * WorkQuantum)) * WorkQuantum);
                float baseWallRemaining = FortificationsStarted ? Math.Max(0f, TownFortifications.TotalWork - FortificationWork) : TownFortifications.TotalWork;
                if(!HasWallAccount)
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
            if (PioneerFounded && !PioneerLotFunded) return;
            bool local=HasLocalContracts;
            if(local && (lot!=Current || !LocalLotPaid || UnderSiegeBlockade))return;
            int before=local?LocalStage(lot):0;
            lot.Done = Math.Min(lot.Work, lot.Done + work);
            if(local && LocalStage(lot)!=before)UpgradeRevision++;
            if (lot.Done < lot.Work) return;
            bool packedCamp = HasTentCamp;
            Completed++;
            // A promoted town can have finished civic lots beyond this
            // household. Do not invoice or staff them a second time.
            if(local)while(Current!=null && Current.Done>=Current.Work)Completed++;
            paidLocalLot=-1;
            if (packedCamp) navigation?.UpdatePioneerParcels(this);
            PioneerLotFunded = false;
            PublishTimberReserve();
            if (PioneerFounded && lot.Kind == TownBuildingKind.Granary)
            {
                RegisterGatheringGround();
                navigation?.UpdatePioneerParcels(this);
            }
            foreach (var person in People)
                if (person.Task == Activity.Deliver || person.Task == Activity.Build)
                    ChangeWork(person, Activity.Return);
        }

        internal int CurrentTimberCost => Current==null || !PioneerFounded && !HasLocalContracts ? 0 :
            pioneerLayout && Completed == 0 ? EmpireCraft.Core.PioneerSettlementSystem.FoundingTimber : BuildingTimber(Current.Kind);

        static int BuildingTimber(TownBuildingKind kind) => kind switch
        {
            TownBuildingKind.Cottage => 6,
            TownBuildingKind.Granary => 8,
            TownBuildingKind.Market => 8,
            TownBuildingKind.Workshop => 10,
            TownBuildingKind.Watchtower => 12,
            TownBuildingKind.Hall => 16,
            _ => 8
        };

        bool IssueBuildingTimber()
        {
            if(HasLocalContracts)return SupplyLocalLot();
            if (!PioneerFounded || PioneerLotFunded) return true;
            if (Current == null) return false;
            PioneerLotFunded = pioneerLayout && Completed == 0 ?
                EmpireCraft.Core.PioneerSettlementSystem.TryIssueFoundingTimber(Site?.City) :
                EmpireCraft.Core.EeCityWorks.TrySpendPioneerBuilding(Site?.City, CurrentTimberCost);
            if (PioneerLotFunded)
            {
                PublishTimberReserve();
                navigation?.UpdatePioneerParcels(this);
            }
            return PioneerLotFunded;
        }

        void PublishTimberReserve()
        {
            if (!PioneerFounded || Site?.City == null) return;
            int next = Completed;
            if (PioneerLotFunded || pioneerLayout && next == 0) next++;
            Site.City.PioneerTimberReserve = next < Lots.Length ? BuildingTimber(Lots[next].Kind) : 0;
        }

        bool SpendLocalTimber(TownBuildingKind kind) => !PioneerFounded ||
            EmpireCraft.Core.EeCityWorks.TrySpend(Site?.City, BuildingTimber(kind), 0, 0, 0);

        internal int BuildersAtSite
        {
            get
            {
                var lot = Current;
                if (IsNight || lot == null) return 0;
                int count = 0;
                foreach (var person in People)
                    if (FitWorker(person) && person.Task == Activity.Build &&
                        person.Destination == Completed && AtBuildingDoor(person, lot)) count++;
                return count;
            }
        }

        static bool AtBuildingDoor(Resident person, Lot lot) =>
            (person.Position - Door(lot, person.Index)).sqrMagnitude < .0025f;
    }
}
