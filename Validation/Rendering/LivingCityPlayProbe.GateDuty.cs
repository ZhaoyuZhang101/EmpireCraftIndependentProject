#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EmpireCraft.Core;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal object GateRoutes=>routes;
        internal object GateService=>transit;
        internal bool SameGateParty(TownCrowdResident[] people,Commuter[] cars)=>
            people.SequenceEqual(residents) && cars.SequenceEqual(Riders);

        internal bool DutyGate(CityStreetWallPlan ring,CityStreetWallPlan.Portal gate) =>
            !Fallen(ring) && !ring.GateLost(gate,Damage(ring)) && !gate.WaterGate && !SharedElsewhere(ring,gate.Centre)
            && (!surveyedGates.TryGetValue(gate.Centre,out var works) || !works.Water);
        internal (int,long,int,int)[] SentryNumbers()=>militaryFigures.Select(m=>m.soldier.Identity).ToArray();

        internal (int active,int posted,int visible,int picked) CheckDuty(long unit)
        {
            int picked=0;
            var seen=new HashSet<(int,long,int,int)>();
            foreach(var mark in militaryFigures)
            {
                var who=mark.soldier;
                if(who.CorpsId!=unit || who.Slot>=who.Present || !seen.Add(who.Identity))
                    throw new InvalidOperationException("unbacked or duplicate soldier");
                if(SoldierAt(frame.Screen(mark.feet+Vector3.up*.95f),out var text) && text.Contains("#"+unit))picked++;
            }
            return (effectiveGuard,assignedGateSlots,seen.Count,picked);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckGateDuty()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=2;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==2 &&
                demo.Streets.Paved && demo.Streets.Rings?.Count>0,"historic walls",55);
            var view=demo.Streets;
            var gates=view.Rings.SelectMany(r=>r.Portals.Where(g=>view.DutyGate(r,g))).ToArray();
            Check(gates.Length>0,"no dry gate");
            var city=site.City;
            var units=EC.CorpsSystem.Of(city.Realm);
            // All changes stay within this isolated, paused campaign probe.
            // Retain object identities as well as the assignment order.
            var old=units.ToArray();
            var data=city.GetOrCreate();
            var state=data.stability;
            float guard=state?.virtual_garrison??0;
            var unit=new EC.CorpsData{id=city.World.NextRecordId,serial=57,kingdom_id=city.Realm.Id,
                home_city_id=city.Id,zone_id=site.Tile,arm=(int)EC.CorpsArmSystem.Arm.Infantry,
                task="reserve",strength=80,full=80,phantom=.25f};
            var gate=gates[0];
            var point=site.Offset(new Vector2((float)gate.Centre.X,(float)gate.Centre.Y)*CityViewTerrain.TownMetresPerCityMetre);
            try
            {
                units.Clear();
                if(state!=null)state.virtual_garrison=0;
                await CentreOn(point,ppt*12);
                await Wait(()=>view.ResidentCount>0,"pedestrian roster",35);
                await Frames(8);
                var people=view.Residents.ToArray();
                var cars=view.Riders.ToArray();
                var routes=view.GateRoutes;
                var service=view.GateService;
                Check(view.CheckDuty(unit.id)==(0,0,0,0) && view.WatchDrawn==0,"unpaid guard at empty gate");
                Shot("gate-duty-empty");
                units.Add(unit);
                await Frames(3);
                var supplied=view.CheckDuty(unit.id);
                Report($"GATE face={gate.Face} site={site.Key} era={view.Plan.Era} corps={EC.CorpsSystem.Enabled} " +
                    $"armed={supplied} portals={view.PortalsDrawn} watch={view.WatchDrawn}");
                Check(supplied.active==60 && supplied.visible>0 && supplied.picked>0,"real guard unavailable at wall");
                Shot("gate-duty-real");
                var numbers=view.SentryNumbers();
                for(int action=0;action<4;action++)
                {
                    Check(view.ToggleGate(gate.Face),"reversible gate order");
                    for(int n=0;n<8;n++)
                    {
                        view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,.1f,view.Town,.1f);
                        Check(numbers.SequenceEqual(view.SentryNumbers()),"a shutter order replaced a posted soldier");
                        Check(routes==view.GateRoutes && service==view.GateService && view.SameGateParty(people,cars),
                            "a shutter order replaced an agent during movement");
                    }
                    await Frames(2);
                    Report($"GATE order={action+1} opening={view.Opening(gate.Face):F3} mask={view.BlockMask}");
                    if(action<2)Shot(action==0?"gate-duty-closed":"gate-duty-reopened");
                    Check(routes==view.GateRoutes && service==view.GateService && view.SameGateParty(people,cars),
                        "a shutter order replaced a route, a rider, or a resident");
                }
                Report($"GATE continuity orders=4 pedestrians={people.Length} cars={cars.Length} sameObjects=True");
                unit.task="march";
                await Frames(2);
                Check(view.CheckDuty(unit.id)==(0,0,0,0),"marching formation left a copy at the gate");
                Shot("gate-duty-deployed");
                unit.task="defend";unit.sector_city_id=city.Id;unit.target_zone_id=site.Tile;
                await Frames(2);
                EC.CorpsSystem.Casualties(unit,76);
                await Frames(2);
                var hurt=view.CheckDuty(unit.id);
                Check(hurt.active==3 && hurt.posted<=3 && hurt.visible<=3,"stale slots after battle losses");
                EC.CorpsSystem.Casualties(unit,4);
                await Frames(2);
                Check(view.CheckDuty(unit.id)==(0,0,0,0),"guard remained after annihilation");
                Report($"DUTY #{unit.id} empty=0 supplied={supplied} marching=0 afterLoss={hurt} annihilated=0");
            }
            finally
            {
                units.Clear();
                units.AddRange(old);
                if(state!=null)state.virtual_garrison=guard;
            }
        }
    }
}
#endif
