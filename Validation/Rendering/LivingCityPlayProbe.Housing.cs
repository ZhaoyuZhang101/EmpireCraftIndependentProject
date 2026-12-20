// -cityMode Housing. Track the real municipal register while the game is
// paused and the camera is elsewhere. Never run a survey from this observer.
#if UNITY_EDITOR
using System;
using System.Diagnostics;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        internal sealed class HousingWatch
        {
            readonly Stopwatch clock=Stopwatch.StartNew();
            readonly TownSettlement target;
            HousingSurvey last;
            int frames,queue,other,fields,busy,first=-1,land,restarts,worker,month,overlap;
            int gap,longest,farmland,rail,competing;
            long selected,dispatched;

            internal HousingWatch(TownSettlement town) => target=town;

            internal void Observe(TownCivilizationDemo demo)
            {
                frames++;
                if(EmpireSimulation.InMonth(demo.empire)){month++;return;}
                int count=demo.fieldQueue.Count+demo.villageQueue.Count;
                queue=Math.Max(queue,count);
                bool farm=demo.measuring!=null || count!=0;
                bool drawing=demo.measuring?.Layout?.IsCompleted==false;
                var current=demo.checkingHomes;
                if(current==null)
                {
                    if(farm)fields++;
                    if(drawing)busy++;
                    return;
                }
                if(current.Town!=target){other++;return;}
                if(first<0){first=frames;selected=clock.ElapsedMilliseconds;last=current;return;}
                if(last!=null && last!=current)restarts++;
                last=current;
                if(current.Job==null)
                {
                    if(demo.fieldSurveyUsed)
                    {
                        if(demo.measuring?.Layout!=null || demo.measuring==null){busy++;return;}
                        farmland++;gap++;
                        if(gap>longest)longest=gap;
                        return;
                    }
                    gap=0;
                    if(farm)competing++;
                    if(current.Land==null || current.Sampled)rail++;else land++;
                    return;
                }
                if(worker++==0)dispatched=clock.ElapsedMilliseconds;
                if((drawing || demo.fieldSurveyUsed) && !current.Job.IsCompleted)overlap++;
            }

            internal string Timing =>
                $"HOUSING timing ms={clock.ElapsedMilliseconds} selected={selected} dispatched={dispatched} "+
                $"frames={frames} first={first} land={land} checks={rail} worker={worker} restarts={restarts} "+
                $"other={other} month={month} maxQueue={queue} fields={fields} fieldWorker={busy} overlap={overlap} "+
                $"farmSlices={farmland} shared={competing} longestFarmRun={longest}";

            // A second catalogue pass should never be needed solely because
            // of the field backlog. Account separately for other cities.
            internal bool Timely(int count) =>
                first>0 && first-other-month<=(count+2)/3+2 && overlap==0 && restarts==0 &&
                longest<=2 && (competing==0 || farmland>0);

            internal bool Resampling(TownCivilizationDemo demo) =>
                demo.checkingHomes?.Town==target && demo.checkingHomes.Land!=null;
        }
    }
}
#endif
