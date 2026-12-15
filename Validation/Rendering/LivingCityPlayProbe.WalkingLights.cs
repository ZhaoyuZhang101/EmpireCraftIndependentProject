// -cityMode WalkingLights. At actual painted corners, exercise both ends of
// a crossing on the same pedestrian stepping code that runs in the street.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal (int waits,int walks,int clears,int wrong) ValidationSignals()
        {
            int waits=0,walks=0,clears=0,wrong=0;
            var test=new LivingCitySurface(this) {StreetSignals=StreetSignals};
            foreach(var a in StreetSignals.Arms)
            {
                if(!a.HasCrossing)continue;
                var route=new TownCrowdRoute(new[]{a.KerbA+a.Right*7,a.KerbA,a.KerbB,a.KerbB-a.Right*7},
                    TownDistrict.Trade,0,0,null,true,new[]{false,false,true,false},
                    new[]{(0f,0f),(.28f,.28f),(.27f,.27f),(.28f,.28f)});
                var resident=new TownCrowdResident(site,0,null,route,134,false);
                var done=new HashSet<CityStreetSignals.Pedestrian>();
                for(float t=0;t<a.Cycle+.1f;t+=.08f)
                {
                    var phase=a.Walk(t);
                    if(!done.Add(phase))continue;
                    test.streetTime=t;
                    bool stop=phase!=CityStreetSignals.Pedestrian.Green;
                    if(!stop && a.Light(t)!=CityStreetSignals.Aspect.Red)wrong++;
                    foreach(bool returning in new[]{false,true})
                    foreach(float dt in new[]{.013f,.073f,.16f})
                    foreach(float lane in new[]{-1f,1f})
                    {
                        test.streetDelta=dt;
                        float sign=returning?-1:1;
                        float edge=returning?7+a.Width:7;
                        float distance=dt*resident.Stride;
                        void Run(float from,bool wait)
                        {
                            bool held=false;
                            float travel=from+distance*sign;
                            float before=travel;
                            resident.Motion=TownStreetMotion.Walk;
                            resident.TrafficWait=0;
                            route.SampleLocal(travel,lane,out resident.Position,out var dir,out var aside);
                            test.YieldToTraffic(resident,from,ref travel,lane,returning,ref dir,ref aside,ref held);
                            if(held!=wait || Mathf.Abs(travel-(wait?edge:before))>.0002f ||
                                (wait ? Mathf.Abs(resident.TrafficWait-dt*.5f)>.0003f : resident.TrafficWait!=0))wrong++;
                        }
                        Run(edge-sign*distance*.5f,stop);
                        if(stop)waits++;else walks++;
                        Run(edge+sign*.018f,false);
                        clears++;
                    }
                }
                if(done.Count!=3)wrong++;
            }
            return(waits,walks,clears,wrong);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckWalkingLights()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            foreach(int key in new[]{48,5})
            {
                var target=catalogue.Sites.Find(x=>x.Key==key);
                Check(target!=null && target.Scale>0,"missing pedestrian city "+key);
                float span=Mathf.PI*2/app.World.Width/target.Scale;
                await CentreOn(target.Location,span*7.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.ResidentCount>0,"pedestrian lights "+key,50);
                await Frames(56);
                var street=demo.Streets;
                Check(street.StreetSignals?.Arms.Count>=3,"no controlled crossings at "+key);
                float clock=street.WalkClock;
                var test=street.ValidationSignals();
                await Frames(6);
                Report($"WALK-LIGHTS city={key} arms={street.StreetSignals.Arms.Count} hold={test.waits} green={test.walks} clear={test.clears} errors={test.wrong} paused={street.WalkClock==clock}");
                Check(test.wrong==0 && test.walks>0 && test.waits==2*test.walks && test.clears==3*test.walks && street.WalkClock==clock,
                    "pedestrian ignored an entry signal, froze on the road or advanced under pause");
            }
        }
    }
}
#endif
