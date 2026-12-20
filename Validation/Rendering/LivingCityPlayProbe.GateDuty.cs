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
            var gates=view.Rings.SelectMany(r=>r.Portals).Where(g=>!g.WaterGate).ToArray();
            Check(gates.Length>0,"no dry gate");
            var city=site.City;
            var units=EC.CorpsSystem.Of(city.Realm);
            // All changes stay within this isolated, paused campaign probe.
            // Retain object identities as well as the assignment order.
            var old=units.ToArray();
            var data=city.GetOrCreate();
            var state=data.stability;
            float guard=state?.virtual_garrison??0;
            var unit=new EC.CorpsData{id=city.World.TakeRecordId(),serial=57,kingdom_id=city.Realm.Id,
                home_city_id=city.Id,zone_id=site.Tile,arm=(int)EC.CorpsArmSystem.Arm.Infantry,
                task="reserve",strength=80,full=80,phantom=.25f};
            var gate=gates[0];
            var point=site.Offset(new Vector2((float)gate.Centre.X,(float)gate.Centre.Y)*CityViewTerrain.TownMetresPerCityMetre);
            try
            {
                units.Clear();
                if(state!=null)state.virtual_garrison=0;
                await CentreOn(point,ppt*12);
                await Frames(4);
                Check(view.CheckDuty(unit.id)==(0,0,0,0) && view.WatchDrawn==0,"unpaid guard at empty gate");
                units.Add(unit);
                await Frames(3);
                var supplied=view.CheckDuty(unit.id);
                Check(supplied.active==60 && supplied.visible>0 && supplied.picked>0,"real guard unavailable at wall");
                unit.task="march";
                await Frames(2);
                Check(view.CheckDuty(unit.id)==(0,0,0,0),"marching formation left a copy at the gate");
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
