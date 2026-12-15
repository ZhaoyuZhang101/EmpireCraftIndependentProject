using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal TownReconstruction Recovery => Site?.City==null ? null :
            TownWallDefense.RecoveryAt(Site.City,Site.Key,Site.Tile);

        int RecoveryHands(int population) => AvailableCrew(population,true);

        static bool FitWorker(Resident person) =>
            person.GuardRole==TownGuardRole.Civilian && person.Health>0 && person.Age>=18 && person.Age<=64;

        // The census caps the active part of a saved roster, including after
        // emigration. Don't spawn agents to count still-unvisited households.
        int AvailableCrew(int population,bool avoidBusy) =>
            CountWorkers(population,Village || population<100?1:population<1000?2:3,avoidBusy);

        int CountWorkers(int population,int limit,bool avoidBusy)
        {
            int count=CrewSize(Village,population), available=0;
            for (int i=0; i<count && available<limit; ++i)
            {
                if (i>=roster.Length)
                {
                    if (districtHealth>0 && InitialGuardRole(i)==TownGuardRole.Civilian) ++available;
                    continue;
                }
                var person=roster[i];
                if (!FitWorker(person)) continue;
                if (avoidBusy && navigation!=null && (person.AttendingWall || person.Task==Activity.Build ||
                    person.Task==Activity.Deliver || !person.Carrying.IsEmpty || IsProduction(person.Task))) continue;
                ++available;
            }
            return available;
        }

        // Only the calendar consumes work. Moving to another city or looking
        // at the same frame twice cannot pay or advance another invoice.
        double RecoveryShift(double from,double day,int rate,ref double daylight)
        {
            if (Site?.City==null || !TownWallDefense.NeedsRecovery(Site.City,Site.Key,Site.Tile)) return 0;
            if(daylight<0)daylight=DaylightDays(from,day,Site.Location.Longitude,Site.Location.Latitude)
                *FlatWorldApp.CalendarSecondsPerDay*rate;
            bool contested=UnderSiegeBlockade || TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _);
            double seconds=TownWallDefense.AdvanceRecovery(Site.City,Site.Key,Site.Tile,daylight,
                contested ? 0 : RecoveryHands(Site.Population),contested,(day-from)*FlatWorldApp.CalendarSecondsPerDay);
            if (seconds>0 && frontStampAtRead!=FrontSystem.TerritoryStamp) ReadWallDamage();
            return seconds;
        }
    }
}
