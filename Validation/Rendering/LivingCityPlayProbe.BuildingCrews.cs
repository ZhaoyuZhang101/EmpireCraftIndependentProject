// -cityMode BuildingCrews. Follow one financed job through the same
// camera, queue and actor batches used to display the living city.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal TownCrowdResident HiddenBuilder;
        partial void OmitBuilderForProbe(TownCrowdResident resident,ref bool hidden)
            =>hidden=resident==HiddenBuilder;

        internal TownCrowdResident CrewAt(CityBuilding lot,int hand)
        {
            if(!appointments.TryGetValue((ReadOrder(lot).Job,hand),out int id))return null;
            foreach(var person in residents)
                if(person.Person.Id==id && person.AtWork==lot)return person;
            return null;
        }

        internal CityStreetPaths.WorkRoute CrewRoute(CityBuilding lot)=>
            construction.TryGetValue(lot,out var shift)?shift?.Trip:null;

        // Seek only within the visual courier loop. The world, street
        // clock, work account and residents' schedules remain untouched.
        internal void CueUnload(CityBuilding lot)
        {
            var shift=construction[lot];
            float duration=shift.Trip.Length/1.28f;
            float dwell=LabourPose.Period(LabourCycle.Hoist);
            shift.DockedAt=streetTime-(2*(duration+dwell)-Mathf.Min(1.65f,duration*.56f));
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckBuildingSections()
        {
            int meshes=0;
            foreach(var kind in new[]{CityBuildingKind.House,CityBuildingKind.Midrise,
                CityBuildingKind.Highrise,CityBuildingKind.Warehouse})
            {
                int levels=CityModernModels.WorkLevels(kind,0);
                float previous=0;
                for(int i=1;i<=9;i++)
                {
                    int phase=(i-1)/3+1;
                    float progress=(i-.5f)/9;
                    Check(LivingCitySurface.WorkSection(phase,progress,false)==i &&
                        LivingCitySurface.WorkSection(phase,progress,true)==10-i,"inverted construction order");
                    var fine=CityModernModels.WorkShell(kind,levels,i,true,true);
                    var coarse=CityModernModels.WorkShell(kind,levels,i,true,false);
                    var size=fine.bounds.size;
                    Check(fine && coarse && fine==CityModernModels.WorkShell(kind,levels,i,true,true) &&
                        size.y>=previous && Mathf.Abs(size.y-coarse.bounds.size.y)<.01f &&
                        Mathf.Abs(size.x-12)<.001f && Mathf.Abs(size.z-10)<.001f,"unsupported site "+kind+" "+i);
                    float deck=CityModernModels.SiteDeck(levels,i);
                    Check(fine.vertices.Count(p=>Mathf.Abs(p.y-deck)<.001f && p.z< -3)>=4,"missing work platform");
                    previous=size.y;meshes+=2;
                }
            }
            Report($"WORKS meshes={meshes} build and removal sections=9");
        }

        static (TownSettlement town,long job,int lot,int[] hands,int wood,float work) eveningCrew;
        static double nextNoon;

        // A noon-to-noon skip can complete this workshop and contract
        // the next house. Follow the same invoice across the closing
        // and opening shifts, with the ordinary background clock running.
        static double UntilLastShift()
        {
            double noon=app.CalendarDay;
            nextNoon=noon+1;
            double evening=TownSettlement.DaylightDays(noon,noon+.5,site.Location.Longitude,
                site.Location.Latitude);
            Report($"CREW SUN lat={site.Location.Latitude:F5} lon={site.Location.Longitude:F5} "+
                $"noon={noon:F5} sunset={noon+evening:F5} midnight={noon+.5:F5}");
            return evening-.042;
        }

        static int[] CrewIds(LivingCitySurface layer,CityBuilding lot) =>
            Enumerable.Range(0,3).Select(i=>layer.CrewAt(lot,i)?.Person.Id??-1).ToArray();

        static void CheckOvernightCrew(TownSettlement state,LivingCitySurface layer,CityBuilding lot)
        {
            var ids=CrewIds(layer,lot);
            Check(state.TryConstructionOrder(lot,out long job,out int hands,out _,out _,out _) &&
                state.PioneerLotFunded && hands==3 && ids.All(id=>id>=0) &&
                ids.Distinct().Count()==3 && state.Completed==lot.ContractIndex,"evening contract");
            eveningCrew=(state,job,lot.ContractIndex,ids,
                FlatHarvestResources.Of(app.World).CityStock(site.City.Id).Wood,state.Current.Done);
            Report($"CREW CLOSE day={app.CalendarDay:F4} lot={eveningCrew.lot} work={eveningCrew.work:F3} "+
                $"job={job} workers={string.Join(",",ids)} wood={eveningCrew.wood}");
        }

        // Observe two non-overlapping construction districts, forcing the
        // 210 m pedestrian graph to be rebuilt in both directions. Compare
        // local register numbers and job positions, never object references.
        static async Task CheckPublicCrews(TownSettlement town,CityBuilding focus,float unit)
        {
            var posted=new Dictionary<(long job,int hand),int>();
            var people=new Dictionary<int,(long job,int hand)>();
            var present=new HashSet<int>();
            var fronts=new Dictionary<long,int>();
            var initial=new HashSet<int>();
            var seenAgain=new HashSet<int>();
            int high=0,drawn=0,observations=0,sites=0;
            double work=town.UpgradeSchedule.Work;
            var local=FlatHarvestResources.Of(app.World).CityStock(site.City.Id);
            int timber=local.Wood,stone=local.Stone;
            int quota=town.PublicWorksHands;
            Check(quota>3,"no parallel workers on the municipal shift");
            var layer=demo.Streets;

            void Observe(bool first=false,bool back=false)
            {
                present.Clear();
                fronts.Clear();
                int visible=0;
                foreach(var r in layer.Residents)
                {
                    var b=r.AtWork;
                    if(b==null)continue;
                    Check(present.Add(r.Person.Id) && r.Age>=18 && r.Age<=64 && r.Record==null &&
                        !r.IsRoyal && !r.AtCourt && r.Household==town.StreetRecord(r.Person.Id),
                        "unregistered or duplicated worker "+r.Person.Id);
                    if(b.UpgradeJob==0)continue;
                    int hand=0;
                    while(hand<3 && layer.CrewAt(b,hand)!=r)hand++;
                    Check(hand<3,"unassigned labourer "+r.Person.Id);
                    var place=(b.UpgradeJob,hand);
                    Check(!posted.TryGetValue(place,out int previous) || previous==r.Person.Id,
                        $"changed worker on {place} from {previous} to {r.Person.Id}");
                    Check(!people.TryGetValue(r.Person.Id,out var old) || old==place,
                        $"worker {r.Person.Id} jumped from {old} to {place}");
                    posted[place]=r.Person.Id;
                    people[r.Person.Id]=place;
                    fronts.TryGetValue(b.UpgradeJob,out int n);
                    Check(n<3,"overstaffed scaffold "+b.UpgradeJob);
                    fronts[b.UpgradeJob]=n+1;
                    if(!r.Drawn)continue;
                    if(first)initial.Add(r.Person.Id);
                    if(back && initial.Contains(r.Person.Id))seenAgain.Add(r.Person.Id);
                    visible++;
                }
                Check(present.Count<=quota && layer.BuildersDrawn<=quota,"overdrawn public works shift");
                high=Math.Max(high,present.Count);drawn=Math.Max(drawn,visible);
                sites=Math.Max(sites,fronts.Count);
                observations++;
            }
            Observe(first:true);
            var centre=new Vector2((float)focus.Centre.X,(float)focus.Centre.Y);
            var target=focus.Centre+new CityPoint(275,0);
            var next=layer.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                .Where(b=>b.UpgradeJob!=0 && (b.Centre-focus.Centre).Length>235)
                .OrderBy(b=>(b.Centre-target).Length).First();
            var away=new Vector2((float)next.Centre.X,(float)next.Centre.Y);
            await CentreOn(site.Offset(centre),unit*5.5f);
            await Wait(()=>demo.InStreets && layer.Town==town && layer.BuildersDrawn>3,
                "separate work parties",50);
            for(int i=0;i<28;i++){await Frames(1);Observe();}
            Check(drawn>3 && sites>1,"parallel orders not staffed");
            Shot("urban-work-parties");
            int firstRoster=people.Count;
            await CentreOn(site.Offset(away),unit*5.5f);
            await Wait(()=>demo.InStreets && layer.Town==town && layer.BuildersDrawn>0,"second work district",55);
            for(int i=0;i<30;i++){await Frames(1);Observe();}
            Check(people.Count>firstRoster,"distant sites borrowed the entire first crew");
            await CentreOn(site.Offset(centre),unit*17f);
            await Wait(()=>demo.InStreets && layer.Town==town && layer.BuildersDrawn>0,"original work district",55);
            for(int i=0;i<30;i++){await Frames(1);Observe(back:true);}
            Report($"CREW SWEEP distance={(away-centre).magnitude:F1}m frames={observations} jobs={sites} "+
                $"shift={high}/{quota} drawn={drawn} people={people.Count} retained={seenAgain.Count}/{initial.Count}");
            Check(initial.Count>0 && seenAgain.SetEquals(initial),"original crew failed to return");
            Check(work==town.UpgradeSchedule.Work && timber==local.Wood && stone==local.Stone,
                "inspection consumed labour or materials");
        }

        static async Task CheckBuildingCrews()
        {
            CheckBuildingSections();
            // Includes actual payment, three selectable adult residents,
            // animation, a selectable slab and the nightly suspension.
            await CheckBuilders();
            var layer=demo.Streets;
            var town=layer.Town;
            var depot=FlatHarvestResources.Of(app.World).CityStock(site.City.Id);
            void CheckShift(string period)
            {
                Report($"CREW {period} day={app.CalendarDay:F4} night={town.IsNight} sameTown={town==eveningCrew.town} "+
                    $"lot={town.Completed} funded={town.PioneerLotFunded} work={town.Current?.Done:F3} "+
                    $"paid={layer.Plan.City.Contracts?.Active} wood={depot.Wood} drawn={layer.BuildersDrawn}");
                Check(layer.Town==town && town==eveningCrew.town && town.Completed==eveningCrew.lot &&
                    town.PioneerLotFunded && depot.Wood==eveningCrew.wood,"changed invoice at "+period);
            }
            CheckShift("NIGHT");
            float duskWork=town.Current.Done;
            app.World.Day+=.035;
            await Frames(30);
            Check(town.IsNight && layer.BuildersDrawn==0 && town.Current.Done==duskWork &&
                duskWork>eveningCrew.work,"night work or no last daylight shift");
            double sunrise=nextNoon-TownSettlement.DaylightDays(nextNoon-.5,nextNoon,
                site.Location.Longitude,site.Location.Latitude);
            app.World.Day+=sunrise+.064-app.CalendarDay;
            await Frames(30);
            CheckShift("MORNING");
            Check(town.Current.Done>duskWork,"no work after sunrise");
            await Wait(()=>!town.IsNight && layer.BuildersDrawn>0,"return of the paid crew",30);
            var lot=layer.Plan.City.Frontages.Single(b=>b.Construction>0 && b.ContractIndex==eveningCrew.lot);
            var at=new Vector2((float)lot.Centre.X,(float)lot.Centre.Y);
            float angle=Mathf.PI*2/app.World.Width;
            float scale=angle/site.Scale;
            await CentreOn(site.Offset(at),scale*31);
            await Wait(()=>layer.BuildersDrawn==3,"full paid apron",30);
            Check(town.TryConstructionOrder(lot,out var job,out var assigned,out var progress,out _,out _) &&
                assigned==3 && job==eveningCrew.job && CrewIds(layer,lot).SequenceEqual(eveningCrew.hands),
                "wrong contract or workers after sunrise");
            string Roster()
            {
                var names=Enumerable.Range(0,3).Select(i=>layer.CrewAt(lot,i)).ToArray();
                Check(names.All(r=>r!=null && r.AtWork==lot && r.Age>=18 && r.Age<=64 && !r.AtCourt &&
                    r.Record==null && !r.IsRoyal && r.RainGearPref.HandsFree) &&
                    names.Select(r=>r.Person.Id).Distinct().Count()==3,"missing or duplicate builder");
                return string.Join(" / ",names.Select(r=>r.Person.Id+" "+r.Name));
            }
            string original=Roster();
            int stock=FlatHarvestResources.Of(app.World).CityStock(site.City.Id).Wood;
            int population=site.Population;
            void Draw(float step=0)=>layer.Tick(nav,demo.CityMaps,site,angle,0,town,step);

            // Retain the stance, props, weather and lighting. Remove exactly
            // one resident's skinned draw to measure their actual body pixels.
            int Body(TownCrowdResident resident,string name)
            {
                Draw();
                Check(resident.Drawn,"offscreen "+name);
                var mid=layer.Frame.Screen((resident.Head+resident.Feet)*.5f);
                var visible=Shot(name,true);
                var control=Shot(null,true);
                Color32[] empty;
                try
                {
                    layer.HiddenBuilder=resident;
                    Draw();
                    empty=Shot(null,true);
                }
                finally { layer.HiddenBuilder=null;Draw(); }
                int Delta(Color32[] image)
                {
                    int changed=0;
                    for(int y=Math.Max(0,(int)mid.y-47);y<Math.Min(cam.pixelHeight,(int)mid.y+47);y++)
                    for(int x=Math.Max(0,(int)mid.x-29);x<Math.Min(cam.pixelWidth,(int)mid.x+29);x++)
                    {
                        int p=y*cam.pixelWidth+x;
                        var a=visible[p];var b=image[p];
                        if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>16)changed++;
                    }
                    return changed;
                }
                int change=Delta(empty),idle=Delta(control);
                Report($"CREW INK {name} person={resident.Person.Id} body={change} control={idle} feet={resident.Feet} mid={mid}");
                return change-idle;
            }
            Check(Body(layer.CrewAt(lot,0),"building-carpenter")>=60,"hidden carpenter");
            await CentreOn(site.Offset(at+new Vector2(69,18)),scale*31);
            await Frames(30);
            Check(layer.BuildersDrawn==0,"the camera borrowed a second work party");
            await CentreOn(site.Offset(at),scale*31);
            await Wait(()=>layer.BuildersDrawn==3,"return to the same paid lot",30);
            Check(Roster()==original,"different builders after a pan");
            Report($"CREW job={job} roster={original} progress={progress:F3}");
            await Wait(()=>layer.CrewRoute(lot)?.Length>.65f,"surveyed material route",25);
            var route=layer.CrewRoute(lot);
            var porter=layer.CrewAt(lot,1);
            bool outbound=false;
            for(int i=0;i<56;i++)
            {
                Draw(.125f);
                if(porter.Motion==TownStreetMotion.Walk && !porter.Carrying &&
                    (porter.Position-route.Stance).magnitude>.32f){outbound=true;break;}
            }
            Check(outbound,"porter did not leave the apron empty");
            Check(Body(porter,"building-departure")>40,"hidden departing porter");
            layer.CueUnload(lot);
            Draw();
            Check(porter.Motion==TownStreetMotion.Walk && porter.Carrying,"porter has no load on return");
            Check(Body(porter,"building-timber")>40,"hidden delivery");
            var from=porter.Position;
            for(int i=0;i<20 && porter.Motion==TownStreetMotion.Walk;i++)Draw(.1125f);
            Check(porter.Motion==TownStreetMotion.Work && porter.Assignment==LabourCycle.Hoist &&
                (porter.Position-route.Stance).magnitude<.01f && !porter.Carrying &&
                (porter.Position-from).magnitude>.28f,"unloading missed the scaffold");
            Shot("building-unload");
            Check(town.TryConstructionOrder(lot,out var after,out var hired,out var now,out _,out _) &&
                job==after && assigned==hired && now==progress && site.Population==population && Roster()==original &&
                FlatHarvestResources.Of(app.World).CityStock(site.City.Id).Wood==stock,"rendering advanced paid work");
            Report($"CREW LOAD path={route.Length:F2} points={route.Points.Length} delivered={(porter.Position-from).magnitude:F2}m unchanged={now:F3}");
        }
    }
}
#endif
