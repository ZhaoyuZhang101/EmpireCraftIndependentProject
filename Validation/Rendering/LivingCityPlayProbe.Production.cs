// Copy beside LivingCityPlayProbe in the disposable validation project.
// -cityMode Production exercises finite stocks, motion and actual staffed lots.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A seek is used only to frame each shot. Subsequent observations use
        // Tick and actual actor ownership, renderer and street-clock deltas.
        internal void SeekProduction(float clock)
        {
            streetTime=clock;
            for(int i=0;i<staffCount;i++)staff[i].Placed=false;
        }

        internal bool CrewIsUnique()
        {
            var present=new HashSet<TownCrowdResident>();
            for(int i=0;i<staffCount;i++)
            {
                var s=staff[i];
                if(!s.Present)continue;
                if(s.Person==null || !s.Person.AtCourt || !present.Add(s.Person) ||
                    s.Slot>=residents.Count || residents[s.Slot]!=s.Person || s.Person.AtWork!=null ||
                    s.Person==Keeper || walkers[s.Slot].InView)return false;
            }
            return true;
        }

        internal string TradeCrew()=>string.Join(", ",staff.Take(staffCount).Where(s=>s.Present)
            .Select(s=>$"{s.Slot}:{s.Task}/{s.Label}"));

        internal bool DeliveryDestination(CityBuilding b)
        {
            if(!assignedOvens)
            {
                IndexBusinesses();
                SurveyBakeries();
            }
            return flourRoutes.ContainsKey(b);
        }

        internal bool DrawEmptyBench(bool noWorkers)
        {
            var saved=interiorShift;
            int n=staffCount;
            try
            {
                if(noWorkers)staffCount=0;
                else interiorShift=new CityInteriorShift(0,0,0,0,true,false,0);
                DrawProcessing();
                return !InteriorWorking && InteriorEffects==0 &&
                    (noWorkers || InteriorInputPacks==0 && InteriorFinishedPacks==0);
            }
            finally {interiorShift=saved;staffCount=n;}
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckFlourTransfers()
        {
            int samples=0, delivered=0;
            foreach(int source in new[]{0,1,7,26,750})
            foreach(int distance in new[]{0,61,899})
            foreach(int outlets in new[]{1,2,5})
            {
                const uint key=61;
                var stock=new TownCargo{Grain=source};
                int last=0;
                for(int minute=0;minute<1440;minute++)
                {
                    var mill=CityInteriorProgram.Sample(CityInteriorUse.Mill,minute,key,stock,800,0,1);
                    int sent=0,received=0,used=0;
                    for(int rank=0;rank<outlets;rank++)
                    {
                        var bakery=CityInteriorDeliveries.Bakery(minute,(uint)(70+rank),800,0,
                            key,source,distance,rank,outlets,out var r);
                        Check(r.Received>=0 && r.Received<=r.Dispatched && r.Minutes>=4 &&
                            bakery.Inbound==r.Received && bakery.Used<=bakery.Inbound && bakery.Shipped<=bakery.Made &&
                            bakery.Made<=4*bakery.Used && (r.Received>0 || !bakery.Producing),"invalid bakery receipt");
                        sent+=r.Dispatched;received+=r.Received;used+=bakery.Used;samples++;
                    }
                    var loaded=CityInteriorProgram.Sample(CityInteriorUse.Mill,
                        Math.Max(0,minute-(3+Math.Max(1,(distance+59)/60))),key,stock,800,0,1);
                    Check(sent==mill.Shipped && received==loaded.Shipped && used<=received && received>=last,
                        "flour teleported or used twice");
                    last=received;
                }
                delivered+=last;
            }
            var empty=CityInteriorProgram.Sample(CityInteriorUse.Coffee,900,65,new TownCargo{Meat=80},500,0,1);
            Check(!empty.Producing && empty.Inbound==0 && empty.Made==0,"meat at coffee machine");
            Report($"DELIVERIES receipts={samples} flour={delivered} minutes=1440 outlets=1/2/5 metres=0/61/899");
        }

        static void CheckIndustrialMotion()
        {
            var last=new CityInteriorMotion.Weld(0);
            var oldLift=new CityInteriorMotion.Lift(0);
            int contacts=0,lifts=0;
            for(int i=1;i<=6000;i++)
            {
                float t=i/6000f;
                var head=new CityInteriorMotion.Weld(t);
                Check(Math.Abs(head.TipX-last.TipX)<.002f && Math.Abs(head.TipY-last.TipY)<.002f,
                    "welding head skipped a pitch");
                if(head.Contact)
                {
                    Check(Math.Abs(head.TipX-head.Workpiece)<.0001f && Math.Abs(head.TipY-1.401f)<.0001f,
                        "welder missed blank");
                    contacts++;
                }
                var lift=new CityInteriorMotion.Lift(t);
                Check(Math.Abs(lift.Cab-oldLift.Cab)<.004f && Math.Abs(lift.Fork-oldLift.Fork)<.003f,"vehicle teleported");
                if(oldLift.Visible && lift.Visible)
                    Check(Math.Abs(lift.LoadX-oldLift.LoadX)<.004f && Math.Abs(lift.LoadY-oldLift.LoadY)<.003f &&
                        Math.Abs(lift.LoadZ-oldLift.LoadZ)<.003f,"load lost at transfer");
                if(lift.OnFork)
                {
                    Check(Math.Abs(lift.Cab-lift.LoadX-CityInteriorMotion.Lift.Reach)<.0001f &&
                        Math.Abs(lift.LoadY-lift.Fork-.064f)<.0001f,"detached load");
                    lifts++;
                }
                last=head;
                oldLift=lift;
            }
            Check(contacts>2000 && lifts>2400 && Math.Abs(last.TipX-new CityInteriorMotion.Weld(0).TipX)<.0001f &&
                Math.Abs(oldLift.Cab-CityInteriorMotion.Lift.Park)<.0001f,"work cycle never closed");
            Report($"FACTORY samples=6000 contacts={contacts} load={lifts} drift<0.1mm");
        }

        static int ProductionDifference(LivingCitySurface v,Color32[] a,Color32[] b)
        {
            int w=cam.pixelWidth,h=cam.pixelHeight;
            var mid=v.Frame.Screen(v.ValidationRoomPoint(0,.847f,0));
            float r=v.Frame.PixelsPerMetre*Mathf.Abs(v.Frame.Forward.y);
            int xLimit=(int)(3.61f*v.RoomScale.x*r),yLimit=(int)(2.93f*v.RoomScale.z*r);
            int count=0;
            for(int y=Mathf.Max(0,(int)mid.y-yLimit);y<Mathf.Min(h,(int)mid.y+yLimit);y++)
            for(int x=Mathf.Max(0,(int)mid.x-xLimit);x<Mathf.Min(w,(int)mid.x+xLimit);x++)
            {
                int i=x+y*w;
                int gap=Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].b-b[i].b);
                if(gap>47)count++;
            }
            return count;
        }

        static async Task CheckProduction()
        {
            app.SetFieldSaveTestPause(true);
            CheckFlourTransfers();
            CheckIndustrialMotion();
            CheckInteriorData();
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            site=catalogue.Sites.FirstOrDefault(s=>s.Key==5) ?? site;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float angle=Mathf.PI*2/app.World.Width;
            float ppt=angle/site.Scale;
            LivingCitySurface v=null;
            int preview=CityMapLayer.PreviewEra;
            var stores=FlatHarvestResources.Of(app.World);
            int id=EC.OverlandEconomyDirector.StockIdForSite(site.Key,site.Village);
            bool hadStock=stores.Cities.TryGetValue(id,out var saved);
            var test=new HarvestStockpile {Grain=887,Iron=927,Fruit=1096,Stone=1170,
                Wood=850,Meat=810,Pelts=776,Fish=634};
            void Restore()
            {
                if(hadStock)stores.Cities[id]=saved;
                else stores.Cities.Remove(id);
            }
            void Step(float dt)
            {
                v.Tick(nav,demo.CityMaps,site,angle,dt,v.Town,dt);
                Check(v.CrewIsUnique(),"duplicate indoor worker "+v.InteriorUse);
                Check(v.InteriorInputPacks<=v.InteriorShift.Left && v.InteriorFinishedPacks<=v.InteriorShift.Awaiting,
                    "shelves exceed stock "+v.InteriorUse);
            }
            int observed=0,wet=0,closed=0,stopped=0,linked=0,changed=0;
            try
            {
                foreach(int era in new[]{5,2})
                {
                    Restore();
                    CityMapLayer.PreviewEra=era;
                    await CentreOn(site.Location,ppt*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                        demo.Streets.Plan.Era==era && demo.Streets.Paved && demo.Streets.StreetsOpaque,
                        "production plan E"+era,70);
                    v=demo.Streets;
                    var buildings=v.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                        .Where(b=>b.Width>5 && b.Depth>5 && b.Construction==0 && !(b.Facility?.Construction>0))
                        .OrderByDescending(b=>Math.Min(b.Width,b.Depth)).ToArray();
                    var list=era==5 ? new[]{CityInteriorUse.Factory,CityInteriorUse.Hospital,CityInteriorUse.Coffee,
                        CityInteriorUse.School,CityInteriorUse.Supermarket,CityInteriorUse.Restaurant,
                        CityInteriorUse.Office,CityInteriorUse.Parcel} :
                        new[]{CityInteriorUse.Mill,CityInteriorUse.Bakery,CityInteriorUse.TeaHouse,
                            CityInteriorUse.Forge,CityInteriorUse.Weave,CityInteriorUse.Apothecary,CityInteriorUse.Academy};
                    foreach(var use in list)
                    {
                        var choices=buildings.Where(b=>v.ValidationUse(b)==use).ToArray();
                        if(choices.Length==0){ Report($"ABSENT E{era} {use}");continue; }
                        var b=use==CityInteriorUse.Bakery?choices.FirstOrDefault(v.DeliveryDestination)??choices[0]:choices[0];
                        v.SetInteriorMode(1);
                        Restore();
                        int minute=use==CityInteriorUse.Factory?401:use==CityInteriorUse.Bakery?822:958;
                        v.InteriorMinuteOverride=minute;
                        await CentreOn(site.Offset(new Vector2((float)b.Centre.X,(float)b.Centre.Y)),ppt*64);
                        await Wait(()=>v.StreetsOpaque && v.ResidentCount>0 && v.InteriorReveal<.005f,"production census",35);
                        v.SetInteriorMode(2);
                        if(v.OpenRoom!=b)v.ToggleRoom(b);
                        await Wait(()=>v.OpenRoom==b && v.InteriorReveal>.998f,"production room "+use,8);
                        await Frames(5);
                        Report($"NATURAL E{era} {use} {v.InteriorActivity} {v.InteriorProcess}");
                        stores.Cities[id]=test;
                        await Frames(4);
                        int loads=v.InteriorShift.Made;
                        float phase=use switch
                        {
                            CityInteriorUse.Factory=>6.903f,CityInteriorUse.Hospital=>7.216f,
                            CityInteriorUse.Mill=>1.551f,CityInteriorUse.Bakery=>3.991f,
                            CityInteriorUse.School=>24.342f,CityInteriorUse.TeaHouse=>5.15f,
                            CityInteriorUse.Coffee=>11.31f,CityInteriorUse.Forge=>6.061f,_=>6.18f
                        };
                        v.SeekProduction(phase); Step(0);
                        Check(v.Indoors>0 && v.InteriorWorking && v.InteriorShift.Producing &&
                            v.ValidationIndoorGear==0,"missing crew or production "+use+" "+v.TradeCrew());
                        string shot=$"work-E{era}-{use}";
                        var a=Shot(shot,true);
                        int staticPixels=ProductionDifference(v,a,Shot(null,true));
                        for(int i=0;i<7;i++)Step(.13f);
                        var b2=Shot(null,true);
                        int diff=ProductionDifference(v,a,b2);
                        Check(v.InteriorShift.Made==loads,"camera advanced production");
                        Check(diff>staticPixels+32,"inert room "+use+" changed="+diff+" control="+staticPixels);
                        observed++;changed+=diff-staticPixels;
                        Report($"CONTROLLED E{era} {use} {v.InteriorProcess} staff={v.InteriorStaff} effects={v.InteriorEffects} "+
                            $"racks={v.InteriorInputPacks}/{v.InteriorFinishedPacks} changed={diff} control={staticPixels} {v.TradeCrew()}");
                        if(v.InteriorFlour.Minutes>0)
                        {
                            Check(v.InteriorFlour.Received>0 && v.InteriorFlour.Received<=v.InteriorFlour.Dispatched,
                                "mill failed to deliver");
                            linked++;
                            Report($"MILL ROUTE destinations={v.InteriorFlourStops} door={v.InteriorFlour.Metres} m "+
                                $"travel={v.InteriorFlour.Minutes} min received={v.InteriorFlour.Received}");
                        }
                        if(use==CityInteriorUse.Hospital)
                        {
                            v.SeekProduction(13.24f);Step(0);Shot(shot+"-in");
                            v.SeekProduction(23.8f);Step(0);Shot(shot+"-empty");
                        }
                        if(use==CityInteriorUse.Factory)
                        {
                            v.SeekProduction(8.91f);Step(0);Shot(shot+"-loaded");
                        }
                        if(use==CityInteriorUse.Bakery)
                        {
                            v.SeekProduction(15.91f);Step(0);Shot(shot+"-oven");
                        }
                        Check(v.DrawEmptyBench(true) && v.DrawEmptyBench(false),"isolated stop test "+use);
                        stopped++;
                        if(CityInteriorProgram.Describe(use).Close<1440)
                        {
                            v.InteriorMinuteOverride=1435;
                            await Frames(4);Step(0);
                            Check(!v.InteriorWorking && v.InteriorEffects==0 && v.InteriorStaff==0,"night shift still staffed "+use);
                            closed++;
                        }
                        if(use==CityInteriorUse.Hospital || use==CityInteriorUse.Bakery)
                        {
                            CheckIndoorRain(v,shot);wet++;
                        }
                        v.SetInteriorMode(1);
                    }
                    Check(test.Grain==887 && test.Fruit==1096 && test.Iron==927 && test.Pelts==776 &&
                        test.Meat==810 && test.Wood==850 && test.Fish==634 && test.Stone==1170,"stock changed by room visit");
                    v.SetInteriorMode(1);
                    v.InteriorMinuteOverride=-1;
                    await CentreOn(site.Location,ppt*4.3f);
                    await Frames(7);
                }
                Report($"PRODUCTION lots={observed} linked={linked} stopped={stopped} closed={closed} wet={wet} changed={changed}");
                Check(observed>=8 && linked>=1 && stopped==observed && closed>=6 && wet>=2,"incomplete trade coverage");
            }
            finally
            {
                if(v!=null){v.SetInteriorMode(1);v.InteriorMinuteOverride=-1;}
                Restore();
                CityMapLayer.PreviewEra=preview;
            }
        }
    }
}
#endif
