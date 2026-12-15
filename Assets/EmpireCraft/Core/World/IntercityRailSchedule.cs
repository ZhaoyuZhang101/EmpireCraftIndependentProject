using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    internal static class IntercityRailSchedule
    {
        internal const double Tolerance=1e-7;

        internal static bool Valid(double day)=>Math.Abs(day)<1e9;

        static uint ServiceKey(IntercityRailLink edge,int from)=>unchecked(
            ((uint)edge.A*2654435761u^(uint)edge.B*2246822519u)+(uint)from*31337u);

        // Clock-face departures at the origin's solar time. A reverse trip has
        // its own platform slot, including across the international date line.
        internal static int Minute(IntercityRailLink link,IntercityRailStation source,int slot)
        {
            uint seed=ServiceKey(link,source.CityId);
            if(link.DailyPairs==1)return 409+(int)(seed%219);
            int first=329+(int)(seed%76),span=link.Era>=5?913:795;
            return first+span*slot/(link.DailyPairs-1);
        }

        internal static IntercityRailRun Entry(IntercityRailLink link,IntercityRailStation origin,
            int date,int slot,double now)
        {
            double depart=date*1440d+Minute(link,origin,slot)-origin.LocalOffset;
            return new IntercityRailRun(link,origin,depart,slot,now);
        }

        internal static IntercityRailRun Next(IntercityRailLink link,IntercityRailStation origin,double now)
        {
            int day=(int)Math.Floor((now+origin.LocalOffset)/1440);
            double local=now+origin.LocalOffset-day*1440d;
            for(int slot=0;slot<link.DailyPairs;slot++)
                if(Minute(link,origin,slot)+Tolerance>=local)return Entry(link,origin,day,slot,now);
            return Entry(link,origin,day+1,0,now);
        }

        internal static int Load(IntercityRailLink link,IntercityRailStation from,double minute)
        {
            var to=link.Across(from);
            int date=(int)Math.Floor((minute+from.LocalOffset)/1440);
            int time=(int)(minute+from.LocalOffset-date*1440d);
            uint seed=unchecked(ServiceKey(link,from.CityId)+((uint)date*1664525u)+((uint)time*374761393u));
            seed^=seed>>13; seed=unchecked(seed*1274126177u); seed^=seed>>16;
            bool commuting=(time>=365 && time<=556 && (to.Hub || to.Population>from.Population)) ||
                (time>=978 && time<=1215 && (from.Hub || from.Population>to.Population));
            double pull=Math.Min(1.24,Math.Sqrt((double)to.Population/from.Population));
            double share=.29+pull*.18+(to.Hub?.084:0)+(commuting?.19:0)+(seed%1000)*.000176;
            if(link.International)share*=.89;
            // The origin population is shared by its departures. This is a
            // per-service estimate; nobody disappears from the campaign.
            int ceiling=Math.Min(link.Capacity,Math.Max(1,from.Population/Math.Max(1,from.Degree*link.DailyPairs)));
            return Math.Clamp((int)Math.Round(link.Capacity*share),1,ceiling);
        }
    }

    public sealed partial class IntercityRailNetwork
    {
        // Caller-owned buffers let the map reuse its draw list every frame.
        // A journey may span midnight or even more than a local calendar day.
        public void Runs(double day,List<IntercityRailRun> output)
        {
            if(output==null)throw new ArgumentNullException(nameof(output));
            output.Clear();
            if(!IntercityRailSchedule.Valid(day))return;
            double now=day*1440;
            for(int i=0;i<Links.Count;i++)
            {
                var link=Links[i];
                Append(link,link.First);Append(link,link.Last);
            }

            void Append(IntercityRailLink link,IntercityRailStation source)
            {
                double local=now+source.LocalOffset;
                int first=(int)Math.Floor((local-link.Minutes)/1440);
                int last=(int)Math.Floor(local/1440);
                for(int date=first;date<=last;date++)
                {
                    double passed=local-date*1440d;
                    for(int seat=0;seat<link.DailyPairs;seat++)
                    {
                        double elapsed=passed-IntercityRailSchedule.Minute(link,source,seat);
                        if(elapsed< -IntercityRailSchedule.Tolerance)break;
                        if(elapsed+IntercityRailSchedule.Tolerance>=link.Minutes)continue;
                        output.Add(IntercityRailSchedule.Entry(link,source,date,seat,now));
                    }
                }
            }
        }

        public void Departures(int fromCity,double day,List<IntercityRailRun> output,int limit=6)
        {
            if(output==null)throw new ArgumentNullException(nameof(output));
            output.Clear();
            if(limit<=0 || !IntercityRailSchedule.Valid(day) || !TryStation(fromCity,out var from))return;
            double start=day*1440;
            foreach(var link in from.services)
            {
                double seek=start;
                for(int k=0;k<limit;k++)
                {
                    var run=IntercityRailSchedule.Next(link,from,seek);
                    int at=output.Count;
                    while(at>0)
                    {
                        var prior=output[at-1];
                        if(prior.DepartureDay<run.DepartureDay ||
                            prior.DepartureDay==run.DepartureDay && prior.To<=run.To)break;
                        --at;
                    }
                    if(at>=limit)break;
                    if(output.Count==limit)output.RemoveAt(limit-1);
                    output.Insert(at,run);
                    seek=run.DepartureDay*1440+1;
                }
            }
        }

        // FIFO earliest-arrival search. A slightly longer rail route can be
        // faster when its transfer reaches the departing train that morning.
        public IntercityRailJourney Journey(int fromCity,int toCity,double day)
        {
            if(fromCity==toCity || !IntercityRailSchedule.Valid(day) ||
                !TryStation(fromCity,out var start) || !TryStation(toCity,out var end) ||
                !Permits(start,end))return null;
            var arrive=new double[size];
            var changes=new int[size];
            var via=new IntercityRailRun[size];
            var seen=new bool[size];
            for(int i=0;i<size;i++)arrive[i]=double.PositiveInfinity;
            arrive[start.Index]=day*1440;
            var open=new RailHeap();
            open.Add(start.CityId,arrive[start.Index]);
            while(open.Take(out int city,out _))
            {
                var here=byCity[city];
                int at=here.Index;
                if(seen[at])continue;
                if(here==end)
                {
                    var legs=new List<IntercityRailRun>(changes[at]);
                    while(here!=start)
                    {
                        var s=via[here.Index];
                        legs.Add(s);
                        here=byCity[s.From];
                    }
                    return new IntercityRailJourney(legs);
                }
                seen[at]=true;
                double board=arrive[at]+(here==start?0:here.TransferMinutes);
                foreach(var line in here.services)
                {
                    var next=line.Across(here);
                    int target=next.Index;
                    if(seen[target] || !Permits(start,next) || !Permits(next,end))continue;
                    var trip=IntercityRailSchedule.Next(line,here,board);
                    double minute=Math.Round(trip.ArrivalDay*1440);
                    if(minute>arrive[target] || minute==arrive[target] && changes[at]+1>=changes[target])continue;
                    arrive[target]=minute;
                    changes[target]=changes[at]+1;
                    via[target]=trip;
                    open.Add(next.CityId,minute);
                }
            }
            return null;
        }
    }
}
