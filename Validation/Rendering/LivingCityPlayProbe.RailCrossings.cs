#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetRail
    {
        // Survey the actual graph joins independently of the intersection
        // calculation used by CityStreetRail. A road split in two is one
        // join, and a pair of adjoining streets can share a protected deck.
        internal static string VerifyRoadInterlocks(int key,CityGrowth city,CityParcelIndex lots,
            bool outerArterial,bool independentStreets=false)
        {
            static void Check(bool ok,string why)
            {
                if(!ok)throw new InvalidOperationException(why);
            }
            var train=new CityStreetRail(city,lots);
            var graph=city.Graph;
            var stop=city.PassengerTerminal;
            var joins=new HashSet<int>();
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || e.Bridge || e.Class!=StreetClass.Rail)continue;
                Join(e.A);Join(e.B);
            }
            void Join(int n)
            {
                if(!graph.Nodes[n].Edges.Any(i=>graph.Edges[i].Alive && !graph.Edges[i].Bridge &&
                    graph.Edges[i].Class!=StreetClass.Rail) || !joins.Add(n))return;
                double at=CityPoint.Dot(graph.P(n)-stop.Crossing,stop.Axis);
                if(!train.Crossings.Any(g=>g.Equipped && at>=g.First-.06 && at<=g.Last+.06))
                {
                    string barriers=string.Join(" ",train.Crossings.Select(g=>
                        $"{g.At:F2}[{g.First:F2}..{g.Last:F2}] equipped={g.Equipped}"));
                    throw new InvalidOperationException($"unprotected level crossing #{key} node={n} at={at:F3} "+
                        $"active={train.Active} reason={train.InactiveReason} platform={stop.Offset:F2} "+
                        $"crossing={stop.Crossing} frontage={train.CrossingHalfWidth:F2} gates={barriers}");
                }
            }
            var gates=train.Crossings;
            Check(train.Active && gates.Count>0 && joins.Count>=gates.Count,"invalid gate survey "+key);
            var outer=gates.Where(g=>Mathf.Abs(g.At)>.25f).OrderByDescending(g=>g.HalfRoad).FirstOrDefault();
            bool paired=outerArterial || independentStreets;
            if(outerArterial)
                Check(outer!=null && outer.HalfRoad>=10,"missing outer arterial barrier #"+key);
            if(paired)
            {
                Check(train.stationGate?.Equipped==true && outer?.Equipped==true,
                    "missing equipped station or outer barrier #"+key);
                foreach(int n in joins)
                foreach(int i in graph.Nodes[n].Edges)
                {
                    var e=graph.Edges[i];
                    if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail)continue;
                    var dir=(graph.PA(e)-graph.PB(e)).Normalized;
                    Check(Math.Abs(CityPoint.Dot(dir,stop.Axis))<.965926,"railway running along a street "+i);
                }
            }
            int samples=0,openings=0,holds=0,independent=0,overlap=0;
            foreach(float dt in new[]{.08f,.16f})
            {
                train=new CityStreetRail(city,lots);
                var runs=train.Crossings;
                var blocked=outer==null?runs[0]:runs.Find(g=>g.At==outer.At);
                train.Side=blocked.At<train.Platform?-1:1;
                float nearest=runs.Select(g=>g.Gap(train.Centre,train.Side)).Where(x=>x>0).Min();
                float safe=train.ProtectedApproach(train.Side>0?train.East:train.West);
                Check(train.Side*(safe-train.Centre)<=Mathf.Max(0,nearest-.70f),"timetable skipped a barrier #"+key);
                var before=new float[runs.Count];
                var warned=new bool[runs.Count];
                var crossed=new bool[runs.Count];
                var released=new bool[runs.Count];
                int halted=0,station=runs.IndexOf(train.stationGate);
                bool releasedAtOuter=false;
                for(float time=0;time<160;time+=dt)
                {
                    for(int j=0;j<runs.Count;j++)
                    {
                        before[j]=runs[j].Closed;
                        warned[j]=runs[j].Warning;
                    }
                    if(train.AwaitBarrier)
                    {
                        if(blocked.Warning && blocked.Closed<.98f && halted<8)halted++;
                    }
                    else train.Advance(dt);
                    blocked.Obstructed=halted<8;
                    train.SignalCrossing(dt);
                    for(int j=0;j<runs.Count;j++)
                    {
                        var g=runs[j];
                        if(!warned[j] && g.Warning)Check(g.Closed==0,"no advance warning #"+key);
                        Check(Mathf.Abs(g.Closed-before[j])<=dt*.67f,"barrier snapped #"+key);
                        if(crossed[j] && before[j]>0 && g.Closed==0)
                        {released[j]=true;openings++;}
                        if(!g.OnDeck(train.Centre))continue;
                        var p=train.Point(g.At);
                        Check(g.Warning && g.Closed>=.98f &&
                            train.Crossing(p,.65f) && train.Crossing(p,3.5f),
                            $"unprotected train #{key} at={g.At:F2} centre={train.Centre:F2}");
                        if(!train.Warning)independent++;
                        // The first street must actually reopen while this
                        // train still occupies the selected second street.
                        if(paired && g==blocked && released[station] && !train.Warning && train.GateClosed<=0)
                        {
                            releasedAtOuter=true;
                            overlap++;
                        }
                        if(!crossed[j])
                        {
                            // Also check the approaches outside the body of
                            // the train, using walker and vehicle padding.
                            foreach(int side in new[]{-1,1})
                            {
                                var shoulder=train.Point(g.At,side*(g.Limit+.38f));
                                Check(train.Crossing(shoulder,.65f) && train.Crossing(shoulder,2.82f),
                                    "traffic entered past a lowered arm #"+key);
                            }
                            crossed[j]=true;
                        }
                        samples++;
                    }
                    if(released.All(r=>r))break;
                }
                Check(halted==8 && released.All(r=>r),"barrier failed to hold or release #"+key);
                if(paired)Check(releasedAtOuter,$"station did not reopen at the outer crossing #{key} dt={dt}");
                holds+=halted;
            }
            if(paired)Check(independent>0,"two independent streets shared a single warning");
            return $"GRADE #{key} joins={joins.Count} decks={gates.Count} pairs={gates.Count(g=>g.Equipped)} "+
                $"held={holds} protected={samples} released={openings} independent={independent} "+
                string.Join(" ",gates.Select(g=>$"{g.At:F2}m/{g.HalfRoad*2:F2}m"))+
                (paired?$" station-open-at-outer={overlap}":"");
        }
    }
}
#endif
