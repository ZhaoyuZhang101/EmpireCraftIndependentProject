// Editor-only integration check. The very large plan is the same street
// survey used for LandmarkDistrict. No station, trip or rider is injected.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal MetroCall ValidationTrain=>concourse;

        internal float ValidationArrival(CityBuilding hall,bool boarding)
        {
            var stop=metro?.For(hall);
            if(stop==null)return -1;
            for(double t=0;t<stop.Route.Period*3;t+=.125)
            {
                var c=metro.At(hall,t,true);
                if(!c.Doors || ((c.Departures&1)==0)!=boarding)continue;
                float arrival=(float)t+c.Pause-CityStreetRail.StationDwell;
                if(arrival>1)return arrival;
            }
            return -1;
        }

        internal (int walking,int passing,int visible) ValidationPassengers()
        {
            int walking=0,passing=0,visible=0;
            for(int i=1;i<staffCount;i++)
            {
                ref readonly var s=ref staff[i];
                if(!s.Present)continue;
                visible++;
                if(s.Person.Motion==TownStreetMotion.Walk)walking++;
                if(s.At.z>1.53f)passing++;
            }
            return (walking,passing,visible);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckConcourse()
        {
            int previous=CityMapLayer.PreviewEra;
            app.SetFieldSaveTestPause(true);
            try
            {
                CheckStationMotion();
                CityMapLayer.PreviewEra=5;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                var task=Task.Run(MakeLandmarkSurvey);
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.Paved && demo.Streets.StreetsOpaque,"survey population",90);
                var result=await task;
                if(result.Error!=null)throw result.Error;
                await ShowLandmarkDistrict(demo.Streets,result,Array.Empty<CityBuilding>(),ppt);
            }
            finally{CityMapLayer.PreviewEra=previous;}
        }

        static async Task ObserveConcourse(LivingCitySurface v,CityViewResult layout,
            Func<CityBuilding,float,Task> aim,Func<float,Task> tick,Func<string,Color32[]> capture)
        {
            var all=layout.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            var regional=all.FirstOrDefault(x=>x.Landmark==CityLandmarkKind.RailHall);
            await aim(regional??all.First(x=>x.Landmark!=CityLandmarkKind.None),5.4f);
            var halls=all.Where(x=>v.MetroAt(x).Linked).ToArray();
            int coverage=halls.Select(x=>v.MetroAt(x).Line).Distinct().Count();
            Check(halls.Length>0 && coverage>0 && halls.All(x=>v.ValidationUse(x)==CityInteriorUse.Metro),
                "routed station lost its entrance");
            Check(!all.Any(b=>v.ValidationUse(b)==CityInteriorUse.Metro && !v.MetroAt(b).Linked),
                "an unrelated lobby became a platform");
            Report($"CONCOURSE surveyed buildings={all.Length} routes={layout.City.Chronicle.Transit.Count} "+
                $"served={coverage} halls={halls.Length} local population={site.Population}");
            var hall=halls.OrderByDescending(b=>Math.Min(b.Width,b.Depth)).First();
            async Task Open(CityBuilding b)
            {
                await aim(b,62);
                v.SetInteriorMode(2);
                if(v.OpenRoom!=b)v.ToggleRoom(b);
                for(int i=0;i<28;i++)await tick(.04f);
                Check(v.OpenRoom==b && v.InteriorReveal>.998f,"unable to approach station");
            }
            await Open(hall);
            Check(v.InteriorUse==CityInteriorUse.Metro,"opened a dwelling instead of the entrance");
            foreach(bool boarding in new[]{true,false})
            {
                string direction=boarding?"boarding":"alighting";
                float arrival=v.ValidationArrival(hall,boarding);
                Check(arrival>0,"no scheduled arrival "+direction);
                v.SeekProduction(arrival-.5f);
                await tick(0);
                int peak=0,entered=0,walkers=0;
                int baseline=v.ValidationTrain.Departures;
                Color32[] before=null;
                for(int i=0;i<82;i++)
                {
                    var view=v.ValidationTrain;
                    var expected=v.MetroAt(hall);
                    Check(expected.Linked && view.Active && expected.Line==view.Line && expected.Station==view.Station &&
                        expected.Passengers==view.Passengers && expected.Departures==view.Departures &&
                        expected.Offset==view.Offset && expected.Pause==view.Pause && view.Doors==expected.Doors &&
                        v.CrewIsUnique(),"concourse used stale clock or reused an actor at "+i);
                    var crowd=v.ValidationPassengers();
                    if(crowd.passing>0)
                        Check(view.Doors && CityInteriorMotion.Doorway(CityStreetRail.StationDwell-view.Pause)>.996f,
                            "passenger outside the open-door interval");
                    peak=Math.Max(peak,crowd.visible);
                    walkers+=crowd.walking;
                    entered+=crowd.passing;
                    if(i==6)before=capture("platform-"+direction+"-opening");
                    if(i==39)
                    {
                        var b=capture("platform-"+direction+"-moving");
                        int changed=ProductionDifference(v,before,b);
                        Report($"METRO {direction} {v.InteriorProcess} walking={crowd.walking} changed={changed} "+
                            $"effects={v.InteriorEffects} {v.TradeCrew()}");
                        Check(changed>=50 && v.InteriorEffects>0,"no platform motion");
                    }
                    await tick(.1f);
                }
                Report($"PLATFORM {direction} peak={peak} doorway samples={entered} walks={walkers} "+
                    $"departures={baseline}->{v.ValidationTrain.Departures}");
                Check(peak>=2 && walkers>=4 && entered>=1 && v.ValidationTrain.Departures==baseline+1,
                    "empty or unmoving station "+direction);
            }
            int line=v.ValidationTrain.Line;
            v.InteriorMinuteOverride=299;
            await tick(0);
            Check(!v.InteriorShift.Open && !v.ValidationTrain.Active && v.ValidationTrain.Line==line &&
                v.ValidationTrain.Linked && v.InteriorStaff==0 && v.InteriorEffects==0,"closed subway took railway passengers");
            capture("platform-before-service");
            v.InteriorMinuteOverride=300;
            await tick(0);
            Check(v.ValidationTrain.Active && v.InteriorShift.Open && v.ValidationTrain.Line==line,"missed first service");
            v.InteriorMinuteOverride=720;
            Check(regional!=null,"metro passed but no rail hall in current plan");
            await Open(regional);
            Check(v.InteriorUse==CityInteriorUse.Station && v.ServingRail,"no actual regional station");
            bool checkedDoors=false;
            for(int i=0;i<96;i++)
            {
                var train=v.Railway;
                var read=v.ValidationTrain;
                Check(read.Active && read.Line==0 && read.Passengers==train.Passengers &&
                    read.Departures==train.Departures && read.Doors==train.Doors &&
                    read.Offset==train.Centre-train.Platform && read.Pause==(train.Doors?train.Pause:0),
                    "concourse and railway out of sync");
                if(!checkedDoors && train.Doors && train.Pause<4.7f && train.Pause>1.1f)
                {
                    capture("platform-regional");
                    checkedDoors=true;
                }
                await tick(.145f);
            }
            Report($"REGIONAL {v.InteriorProcess} trains={v.Railway.Departures} travelled={v.Railway.Metres:F1}m");
            Check(v.Railway.Departures>0 && v.Railway.Metres>.5f,"offscreen track stopped during inspection");
            if(v.InteriorFloors>1)
            {
                Check(v.SelectInteriorFloor(2),"ticket gallery inaccessible");
                for(int i=0;i<15;i++)await tick(.07f);
                Check(v.InteriorUse==CityInteriorUse.Station && v.InteriorEffects==0,"second track on a gallery");
                capture("platform-gallery");
            }
            v.SetInteriorMode(1);
        }
    }
}
#endif
