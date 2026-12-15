using System;

namespace EmpireCraft.Core
{
    /// <summary>
    /// One concourse call. The boarding interval is immediately before the
    /// departure on the regional map. Alighting begins at its arrival.
    /// </summary>
    public readonly struct IntercityRailCall
    {
        public readonly IntercityRailRun Run;
        public readonly bool Alighting;
        public readonly double DoorsOpenDay,DoorsCloseDay;
        public readonly float Phase;
        public int CityId=>Alighting?Run.To:Run.From;
        public int OtherCity=>Alighting?Run.From:Run.To;
        public bool AtPlatform=>Run.Link!=null && Phase>=0 && Phase<1;
        public int DwellMinutes=>Run.Link==null?0:Run.Link.Era>=5?5:8;

        internal IntercityRailCall(IntercityRailRun train,bool arrival,double now)
        {
            Run=train;Alighting=arrival;
            int dwell=train.Link.Era>=5?5:8;
            double start=(arrival?train.ArrivalDay:train.DepartureDay)*1440-(arrival?0:dwell);
            DoorsOpenDay=start/1440;DoorsCloseDay=(start+dwell)/1440;
            double elapsed=now-Math.Round(start);
            Phase=Math.Abs(elapsed)<=IntercityRailSchedule.Tolerance?0:(float)(elapsed/dwell);
        }
    }

    public sealed partial class IntercityRailNetwork
    {
        // One rendered platform can show only one train. Prefer the earliest
        // track reservation; ties are broken by adjacent city and direction.
        // An overlapping service can still be looked up on the departure board.
        public bool CallAt(int cityId,double day,out IntercityRailCall call)
        {
            call=default;
            if(!TryStation(cityId,out var station) || !IntercityRailSchedule.Valid(day))return false;
            double now=day*1440;
            IntercityRailCall first=default;
            foreach(var line in station.services)
            {
                int dwell=line.Era>=5?5:8;
                double after=now+IntercityRailSchedule.Tolerance*2;
                Try(IntercityRailSchedule.Next(line,station,after),false);
                var other=line.Across(station);
                var incoming=IntercityRailSchedule.Next(line,other,after-line.Minutes-dwell);
                Try(new IntercityRailRun(line,other,Math.Round(incoming.DepartureDay*1440),incoming.Service,now),true);
            }
            call=first;
            return first.AtPlatform;

            void Try(IntercityRailRun run,bool arrival)
            {
                var proposed=new IntercityRailCall(run,arrival,now);
                if(!proposed.AtPlatform)return;
                if(!first.AtPlatform || proposed.DoorsOpenDay<first.DoorsOpenDay ||
                    proposed.DoorsOpenDay==first.DoorsOpenDay && proposed.OtherCity<first.OtherCity)
                    first=proposed;
            }
        }
    }
}
