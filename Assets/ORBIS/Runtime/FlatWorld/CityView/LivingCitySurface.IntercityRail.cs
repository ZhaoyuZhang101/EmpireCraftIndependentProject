using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A main-line visit temporarily occupies the existing local platform.
        // The local shuttle resumes on departure; no second train is drawn.
        IntercityRailCall mainline;
        IntercityRailNetwork stationBook;
        readonly List<IntercityRailRun> stationDepartures=new(2);
        double visitStart=-1,stationDay;
        float approachFrom;
        int lastCall=-1;
        internal bool MainlineDwell=>ServingRail && mainline.AtPlatform;
        internal IntercityRailCall StationVisit=>mainline;
        bool StationBoarding=>MainlineDwell?!mainline.Alighting:(rail.Departures&1)==0;

        void ReleaseMainline()
        {
            mainline=default;stationBook=null;visitStart=-1;lastCall=-1;
            stationDepartures.Clear();
        }

        void AdvanceMainline(double calendar)
        {
            bool wasStopped=mainline.AtPlatform;
            var lastLine=mainline.Run.Link;
            mainline=default;
            stationBook=null;
            if(Town!=null && !site.Village && site.City?.World is EmpireWorld world &&
                RegionalPassengerService.Query(world,out var network) && network.TryStation(site.Key,out _))
            {
                stationBook=network;
                stationDay=calendar;
                if(network.CallAt(site.Key,stationDay,out var stopped))
                {
                    mainline=stopped;
                    // A single-ended station must depart towards its one exit,
                    // even if the local shuttle was last reversing into a siding.
                    if(!wasStopped || stopped.Run.Link!=lastLine)
                    {
                        var at=RegionalPassengerService.Approach(site,world.Map,stopped.Run.Link);
                        if(plan.City.PassengerTerminal is CityRailTerminal terminal)
                            rail.Side=RegionalPassengerService.Departure(site,world.Map,terminal,at);
                    }
                    visitStart=-1;
                    rail.Target=rail.Centre=rail.Platform;
                    rail.Pause=CityStreetRail.StationDwell*(1-stopped.Phase);
                    rail.Speed=0;
                    rail.Passengers=stopped.Run.Passengers;
                    return;
                }
                // Reserve the last three local minutes for the incoming train.
                // Ease from the existing position and bring it to zero speed at
                // the stop. A clock seek lands directly in the correct dwell.
                const double lead=3d/1440;
                if(network.CallAt(site.Key,stationDay+lead,out var next) && next.DoorsOpenDay>stationDay)
                {
                    if(visitStart!=next.DoorsOpenDay)
                    {
                        visitStart=next.DoorsOpenDay;
                        approachFrom=rail.Centre;
                        rail.Side=approachFrom==rail.Platform?rail.Side:approachFrom<rail.Platform?1:-1;
                    }
                    if(!HoldTrain())
                    {
                        float before=rail.Centre;
                        float t=Mathf.Clamp01((float)(1-(visitStart-stationDay)/lead));
                        rail.Centre=rail.ProtectedApproach(Mathf.SmoothStep(approachFrom,rail.Platform,t));
                        rail.Metres+=Mathf.Abs(rail.Centre-before);
                        rail.Pause=0;rail.Target=rail.Platform;
                        rail.Speed=streetDelta>0?Mathf.Min(16,Mathf.Abs(before-rail.Centre)/streetDelta):0;
                        rail.Passengers=next.Alighting?next.Run.Passengers:0;
                    }
                    return;
                }
            }
            visitStart=-1;
            if(rail.Covered)
            {
                if(wasStopped)rail.Departures++;
                rail.Pause=0;rail.Passengers=0;
                return;
            }
            if(wasStopped && rail.Doors)
            {
                rail.Departures++;
                rail.Pause=0;
                rail.Target=rail.Side>0?rail.East:rail.West;
            }
            if(!HoldTrain())rail.Advance(streetDelta);
        }

        string MainlineSummary()
        {
            var run=mainline.Run;
            var cities=site.City.World.Cities;
            string a=cities[run.From].Name,b=cities[run.To].Name;
            string action=mainline.Alighting?"到站换乘":"检票上车";
            return $"{RegionalPassengerService.Number(run)}  {a} → {b}  ·  {action}  ·  {run.Passengers}/{run.Link.Capacity} 人";
        }

        bool TimetableAt(Vector3 at,out string text)
        {
            text=null;
            if(stationBook==null || !rail.InStation(new Vector2(at.x,at.z),1.1f))return false;
            if(MainlineDwell){text=MainlineSummary();return true;}
            stationBook.Departures(site.Key,stationDay,stationDepartures,2);
            if(stationDepartures.Count==0)return false;
            var run=stationDepartures[0];
            string time=RegionalPassengerService.Clock(stationBook,site.Key,run.DepartureDay,stationDay);
            text=$"{site.Name}站   下一班 {time}   {RegionalPassengerService.Number(run)} 开往{site.City.World.Cities[run.To].Name}   ·   城市交通页可查换乘";
            return true;
        }
    }
}
