#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal FieldHand[] InspectHands=>fieldHands;
    }
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckClearing(TownSite village)
        {
            var town=demo.DevelopmentAt(village.Key);
            var world=app.World;
            var angle=Mathf.PI*2/world.Width/site.Scale;
            var view=demo.Streets;
            Report($"Farmer {village.Key} live={village.City?.Id} workforce={town.FieldHands} pending={town.FieldPending} stage={town.FieldSurveyKey} night={town.IsNight}");
            await Wait(()=>town.Cropland?.Plots.Count>0,"no survey in campaign",65);
            var farm=town.Cropland;
            var warehouse=demo.StockpileFor(village);
            int before=warehouse.Wood;
            int fruit=warehouse.Fruit;
            int mismatches=view.Plan.Layout.Lots.Count(l=>l.Zone==CityZone.Field&&farm.Find(FarmPlot.KeyOf(l.Outline))==null);
            var seen=new List<FlatTreeInstance>();
            FlatPhysicalTrees.CollectNear(world,village.Location.Longitude,village.Location.Latitude,300*site.Scale,seen);
            var inside=seen.Where(t=>farm.Plots.Any(p=>p.Contains(farm.Chart.Local(t.Longitude,t.Latitude)))).ToArray();
            var outside=seen.Except(inside).ToArray();
            Report($"FARM planned={farm.Plots.Count} onMap={view.PlannedParcels} ready={farm.ReadyCount} depot={farm.Depot} trees={inside.Length} outside={outside.Length} mismatches={mismatches}");
            Check(inside.Length>=1 && mismatches==0 && farm.ReadyCount==0 && view.PlantedParcels==0,"survey mismatch or instant crops");
            double date=app.CalendarDay;
            void Step(double dt)
            {
                // Feed whole and fractional shifts through the production
                // clock. The world remains paused for reproducible captures.
                double shift=dt;
                town.FieldShift(date,date,1,ref shift);
            }
            bool chop=false,pack=false,till=false,sow=false,loaded=false;
            int visible=0,shown=0;
            string previous="";
            double worked=0;
            for(int i=0;i<12000;i++)
            {
                double shift=chop&&pack&&till&&sow?4:.5;
                Step(shift);
                worked+=shift;
                var current=farm.Plots.Where(p=>p.Worker>=0).ToList();
                if(current.Count==0)break;
                string seq=string.Join(",",current.Select(p=>p.Phase.ToString()));
                if(seq!=previous && shown<26)
                {
                    previous=seq;
                    Report($"SHIFT {worked:F1} {seq} hands={view.HandsDrawn} trips={view.FieldJourneys} A*={view.FieldAstar} delivered={warehouse.Wood-before}");
                    shown++;
                }
                var target=current.FirstOrDefault(p=>p.Phase==FarmPhase.Felling&&!chop && p.Fraction>.4 ||
                    p.Phase==FarmPhase.Returning&&p.Cargo.Wood>0&&!pack&&p.Fraction>.30 ||
                    p.Phase==FarmPhase.Tilling&&!till&&p.Fraction>.51 ||
                    p.Phase==FarmPhase.Sowing&&!sow&&p.Fraction>.35);
                if(target!=null)
                {
                    bool hauling=target.Phase==FarmPhase.Returning;
                    var goal=hauling?CityPoint.Lerp(target.Target,farm.Depot,target.Fraction):target.Target;
                    if(hauling)
                    {
                        var path=view.InspectHands[target.Worker]?.Route;
                        if(path?.Length>0)
                        {
                            var at=path.Sample(1-(float)target.Fraction,out _);
                            goal=new CityPoint(at.x,at.y);
                        }
                    }
                    else if(target.Phase is FarmPhase.Tilling or FarmPhase.Sowing)
                        goal=farm.Pass(target,target.Phase==FarmPhase.Sowing?1-target.Fraction:target.Fraction,out _);
                    var location=site.Offset(new Vector2((float)goal.X,(float)goal.Y));
                    await CentreOn(location,angle*43);
                    await Frames(21);
                    view=demo.Streets;
                    var hand=view.InspectHands.FirstOrDefault(h=>h!=null&&h.Plot==target);
                    Report($"HAND {target.Phase} @{target.Target} phase={target.Fraction:F2} focus={view.Site?.Key} id={target.Worker} workers={view.HandsDrawn} route={hand?.Route?.Length} direct={hand?.Direct} drawn={hand?.Person.Drawn} night={view.Town?.IsNight} cargo={target.Cargo.Wood}");
                    Shot("farm-"+target.Phase);
                    if(target.Phase==FarmPhase.Felling)
                    {
                        var first=Shot(null,true);
                        for(int j=0;j<5;j++)view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/world.Width,.1f,town,.11f);
                        var second=Shot("stroke",true);
                        int diff=0;
                        if(hand?.Person?.Drawn==true)
                        {
                            var h=view.Frame.Screen(hand.Person.Feet+Vector3.up);
                            for(int y=Mathf.Max(0,(int)h.y-49);y<Mathf.Min(900,(int)h.y+49);y++)
                            for(int x=Mathf.Max(0,(int)h.x-40);x<Mathf.Min(1600,(int)h.x+40);x++)
                            {
                                int k=x+y*1600;
                                var a=first[k];var b=second[k];
                                if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>23)diff++;
                            }
                        }
                        Report($"STROKE changed={diff}");
                        Check(diff>=35,"no worker motion next to the standing trunk");
                    }
                    bool shownHand=hand?.Person.Drawn==true;
                    if(shownHand)
                    {
                        var pointer=view.Frame.Screen((hand.Person.Feet+hand.Person.Head)*.5f);
                        Check(view.FieldWorkerAt(pointer,out string tip),"field hover missing");
                        Report("HOVER "+tip);visible++;
                        Check(demo.Pick(pointer) && demo.Inspected==hand.Person.Person,"field pick missed real resident");
                        Check(demo.TryReadPerson(out var profile) && profile.Name==hand.Person.Name &&
                            tip.Contains(profile.Activity) && profile.Health>0,"farmer card mismatch");
                        Report($"PERSON {profile.Name} {profile.Role} hp={profile.Health} food={profile.Satiety} {profile.Activity}");
                        demo.ClosePerson();
                    }
                    switch(target.Phase)
                    {
                        case FarmPhase.Felling:chop=true;break;
                        case FarmPhase.Returning:
                            pack=true;
                            if(!loaded)
                            {
                                var save=town.CaptureWork();
                                var hash=target.Key;
                                int logs=target.Cargo.Wood;
                                town.RestoreWork(save);
                                Check(farm!=town.Cropland && town.Cropland.Find(hash)?.Cargo.Wood==logs,
                                    "real town load discarded in-transit cargo");
                                farm=town.Cropland;
                                loaded=true;
                                Report($"SAVE restored on road bytes={save.Length} logs={logs}");
                            }
                            break;
                        case FarmPhase.Tilling:till=true;break;
                        case FarmPhase.Sowing:sow=true;break;
                    }
                }
                if(farm.Plots.All(p=>p.Planted))break;
                if(i%48==0)await Frames(1);
            }
            Report($"LABOUR elapsed={worked:F1} workers={town.FieldHands} paths={view.FieldAstar}");
            foreach(var q in farm.Plots.Where(p=>!p.Planted))
                Report($"WAITING plot={q.Key} state={q.Phase} elapsed={q.Elapsed}/{q.Duration} id={q.Worker} timber={q.Cargo.Wood}");
            Check(ReferenceEquals(town.Cropland,farm),"farm reset unexpectedly");
            await CentreOn(site.Location,angle*5.2f);
            await Frames(54);
            view=demo.Streets;
            Shot("cleared");
            int remaining=inside.Count(t=>FlatPhysicalTrees.TryGet(world,t.Tile,t.Slot,out _));
            int survived=outside.Count(t=>FlatPhysicalTrees.TryGet(world,t.Tile,t.Slot,out _));
            Report($"CLEARED ready={farm.ReadyCount}/{farm.Plots.Count} planted={farm.Plots.Count(p=>p.Planted)} rendered={view.PlantedParcels} standing={remaining} outside={survived}/{outside.Length} wood={warehouse.Wood-before} fruit={warehouse.Fruit-fruit} visible={visible}/4");
            Check(survived==outside.Length&&remaining==0&&warehouse.Wood>before&&farm.ReadyCount==farm.Plots.Count&&
                farm.Plots.All(p=>p.Planted) && view.PlantedParcels>0,"cultivation/stock mismatch");
            town.DevelopmentDay=date+17;
            view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/world.Width,.1f,town,.1f);
            Shot("cultivated");
            Check(chop && pack && till && sow && visible==4 && loaded,"working farmhands not shown in every phase");
        }
    }
}
#endif
