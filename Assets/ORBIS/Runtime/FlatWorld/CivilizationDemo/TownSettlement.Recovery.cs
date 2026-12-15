using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal TownReconstruction Recovery => Site?.City==null ? null :
            TownWallDefense.RecoveryAt(Site.City,Site.Key,Site.Tile);

        // Count the same working-age households that the town simulation lends
        // to construction. At distant zoom the register is intentionally lazy,
        // so consult the same initial professions without instantiating agents.
        int RecoveryHands(int population)
        {
            int shift=ConstructionShift(population), count=CrewSize(Village,population), available=0;
            for (int i=0; i<count && available<shift; ++i)
            {
                if (i>=roster.Length)
                {
                    if (districtHealth>0 && InitialGuardRole(i)==TownGuardRole.Civilian) ++available;
                    continue;
                }
                var person=roster[i];
                if (person.GuardRole!=TownGuardRole.Civilian || person.Health<=0 || person.Age<18 || person.Age>64) continue;
                if (navigation!=null && (person.AttendingWall || person.Task==Activity.Build ||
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
