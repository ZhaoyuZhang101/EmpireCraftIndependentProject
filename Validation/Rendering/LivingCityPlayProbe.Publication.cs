// Keep the real street camera on an active neighbourhood across successive
// public invoices. The world is paused while its settlement advances.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task<CityViewResult> CheckPublication(TownSettlement town,Action<int> advance,float unit)
        {
            var layer=demo.Streets;
            var schedule=town.UpgradeSchedule;
            var at=layer.Frame.Centre;
            await CentreOn(site.Offset(new Vector2(at.x,at.z)),unit*5.5f);
            await Wait(()=>layer.ValidationSeatsReady && layer.TransitSurveyComplete &&
                layer.Riders.Count>0 && layer.WalkersDrawn>0 && layer.BuildersDrawn>0 &&
                layer.StreetsOpaque,"settled municipal traffic",65);
            await Frames(20);
            var local=FlatHarvestResources.Of(app.World).CityStock(site.City.Id);
            for(int phase=16;phase<=17;phase++)
            {
                var old=layer.Plan;
                var oldRoutes=layer.ValidationRoutes;
                var oldService=layer.ValidationService;
                var riders=layer.Riders.Select(r=>(car:r,pos:r.At,line:r.Line)).ToArray();
                var walkers=layer.Residents.Where(r=>r.Drawn && !r.AtCourt && r.AtWork==null)
                    .Select(r=>(who:r,pos:r.Position,walk:r.Route)).ToArray();
                int priorBed=layer.ValidationStreetID;
                float clock=layer.WalkClock;
                int wood=local.Wood,stone=local.Stone;
                Check(walkers.Length>0 && riders.Length>0 && oldRoutes!=null && oldService!=null,
                    "empty street before publication");
                var foreign=new CityUpgradeSchedule(schedule.Built.EmptySite());
                foreign.Request(schedule.Target);
                Check(!old.Layout.MatchesUpgrade(foreign),"accepted a foreign bill");
                advance(phase);
                Check(schedule.Phase==phase && schedule.Funded && old.Layout.MatchesUpgrade(schedule),
                    "order changed while the next phase was printing");
                double charged=schedule.Work;
                int ended=0,active=0;
                foreach(var b in old.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.UpgradeJob!=0))
                {
                    bool current=b.UpgradeActive(phase);
                    bool read=town.TryConstructionOrder(b,out long id,out int assigned,out _,out _,out _,old.Layout);
                    Check(read==current && (current?assigned>0 && id==b.UpgradeJob:assigned==0),
                        $"phase {phase} hired against a superseded address");
                    if(current)active++;else ended++;
                }
                int frames=0,leastWalkers=int.MaxValue,leastRiders=int.MaxValue,leastBuilders=int.MaxValue;
                int maps=0;
                await Wait(()=>
                {
                    if(frames++==0)return false;
                    leastWalkers=Math.Min(leastWalkers,layer.WalkersDrawn);
                    leastRiders=Math.Min(leastRiders,layer.Riders.Count);
                    leastBuilders=Math.Min(leastBuilders,layer.BuildersDrawn);
                    Check(demo.InStreets && layer.Visible && layer.Paved && layer.StreetsOpaque &&
                        layer.Town==town && layer.WalkClock==clock && layer.ValidationService==oldService &&
                        layer.WalkersDrawn>0 && layer.Riders.Count>=riders.Length,
                        $"interrupted street {phase} frame={frames} live={demo.InStreets} opacity={layer.StreetOpacity} "+
                        $"walk={layer.WalkersDrawn} cars={layer.Riders.Count}/{riders.Length} "+
                        $"clock={layer.WalkClock}/{clock} traffic={layer.ValidationService==oldService}");
                    if(layer.ValidationRoutes!=oldRoutes)maps++;
                    return demo.CityMaps.SurveyCurrent(town) && layer.Plan!=old &&
                        layer.Plan==demo.CityMaps.StreetPlan(site.Key) && layer.ValidationSeatsReady;
                },"publishing street "+phase,100);
                int sameRiders=riders.Count(r=>layer.Riders.Contains(r.car) && r.car.Line==r.line &&
                    Vector2.Distance(r.pos,r.car.At)<.01f);
                int sameWalkers=walkers.Count(r=>layer.Residents.Contains(r.who) && r.who.Drawn &&
                    r.who.AtWork==null && r.who.Route==r.walk && Vector2.Distance(r.pos,r.who.Position)<.05f);
                Report($"PUBLICATION phase={phase} frames={frames} pavement={priorBed}->{layer.ValidationStreetID} "+
                    $"AstarChangesFrames={maps} min={leastWalkers}/{leastRiders}/{leastBuilders} "+
                    $"walkers={sameWalkers}/{walkers.Length} vehicles={sameRiders}/{riders.Length} "+
                    $"carried={active} expired={ended} timer={clock}");
                Check(LivingCitySurface.SameStreets(old,layer.Plan) && sameRiders==riders.Length &&
                    sameWalkers>0 && active>0 && ended>0 && layer.BuildersDrawn>0 &&
                    local.Wood==wood && local.Stone==stone && charged==schedule.Work,
                    "lost household, lane, receipt or labour continuity");
                Shot("urban-publication-"+phase);
            }
            // Advance the street's real animation and traffic tick only.
            // The campaign clock stays pinned so no extra labour accrues.
            var sheet=layer.Plan;
            var paths=layer.ValidationRoutes;
            var service=layer.ValidationService;
            var traffic=layer.Riders.Select(r=>(car:r,position:r.At,line:r.Line,start:r.Odometer)).ToArray();
            var walking=layer.Residents.Where(r=>r.Drawn && !r.AtCourt && r.AtWork==null)
                .Select(r=>(who:r,position:r.Position,route:r.Route)).ToArray();
            const float tick=.04f;
            float elapsed=layer.WalkClock,step=0;
            int samples=0,kept=0;
            advance(18);
            double worked=schedule.Work;
            int timber=local.Wood,rock=local.Stone;
            await Wait(()=>
            {
                layer.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,tick,town,tick);
                elapsed+=tick;samples++;
                Check(layer.Visible && layer.Paved && layer.StreetsOpaque && layer.ValidationService==service &&
                    layer.ValidationRoutes==paths && Mathf.Abs(layer.WalkClock-elapsed)<.001f &&
                    layer.WalkersDrawn>0 && layer.Riders.Count>=traffic.Length,
                    $"moving publication frame={samples} time={layer.WalkClock}/{elapsed} "+
                    $"cars={layer.Riders.Count} walkers={layer.WalkersDrawn} routes={layer.ValidationRoutes==paths}");
                for(int i=0;i<traffic.Length;i++)
                {
                    var car=traffic[i].car;
                    Check(layer.Riders.Contains(car) && car.Line==traffic[i].line,"replaced moving trip");
                    step=Mathf.Max(step,Vector2.Distance(car.At,traffic[i].position));
                    traffic[i].position=car.At;
                }
                kept=walking.Count(r=>r.who.Drawn && r.who.AtWork==null && r.who.Route==r.route &&
                    layer.Residents.Contains(r.who) && Vector2.Distance(r.who.Position,r.position)>.25f);
                return samples>=24 && demo.CityMaps.SurveyCurrent(town) && layer.Plan!=sheet &&
                    layer.Plan==demo.CityMaps.StreetPlan(site.Key) && layer.ValidationSeatsReady;
            },"moving publication",100);
            int moved=traffic.Count(r=>r.car.Odometer>r.start+.1f);
            Report($"PUBLICATION MOVING phase=18 ticks={samples} dt={tick} walk={kept}/{walking.Length} "+
                $"moving={moved}/{traffic.Length} retained={traffic.Length} maxStep={step:F4} timer={layer.WalkClock:F3}");
            Check(moved>0 && kept>0 && step<.58f && schedule.Work==worked &&
                local.Wood==timber && local.Stone==rock,"moving publication altered the invoice or jumped a lane");
            Shot("urban-publication-18");
            return layer.Plan;
        }
    }
}
#endif
