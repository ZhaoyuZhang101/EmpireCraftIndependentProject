// -cityMode LightRail. Observe two growth stages of the same survey. No
// asset, station, resident or route is inserted into the simulated city.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal (string car,string stop) ValidationTramPick(StreetTram train,int index)
        {
            // Probe the exposed part of the coach between the two canopies.
            var cab=CoachPose(train,1).MultiplyPoint3x4(new Vector3(0,2.41f,-2.65f));
            var platform=PlatformBasis(train,train.Line.Stops[index]);
            var totem=platform.MultiplyPoint3x4(new Vector3(2.82f,4.08f,7.84f));
            LightRailAt(frame.Screen(cab),out var a);
            LightRailAt(frame.Screen(totem),out var b);
            return (a,b);
        }

        internal bool ValidationTramPriority(StreetTram train)
        {
            var pos=train.Centre;
            var axis=train.Forward;
            var kerb=new Vector2(axis.y,-axis.x)*8;
            bool occupied=TramCrossing(pos-kerb,pos+kerb);
            var clear=pos-axis*36;
            return occupied && !TramCrossing(clear-kerb,clear+kerb);
        }

        internal (int piers,int portals,int skew,int stripes,double closest,double longest,double stop) ValidationTramFeet()
            =>InspectTramFeet(streetTrams.Select(t=>t.Line),tramSupports,ownStripes,StreetSignals);

        internal static (int piers,int portals,int skew,int stripes,double closest,double longest,double stop)
            InspectTramFeet(IEnumerable<CityLightRail.Line> lines,CityLightRailPiers[] feet,
                List<(CityPoint a,CityPoint b)> crossings,CityStreetSignals signals)
        {
            int supports=0,portals=0,skew=0;
            double closest=double.PositiveInfinity,longest=0,bar=double.PositiveInfinity;
            foreach(var line in lines)
            {
                if(!line.Elevated)continue;
                var fit=feet[line.Number-1];
                double last=0;
                if(fit.Seats.Length==0 || fit.Seats[0].Metres>9 || line.Length-fit.Seats[^1].Metres>9)
                    throw new InvalidOperationException($"LRT {line.Number} unsupported terminal");
                foreach(var seat in fit.Seats)
                {
                    double d=seat.Metres;
                    var p=line.At(seat.Foot);
                    if(Math.Abs(d-seat.Foot)>CityLightRailPiers.MaxBracket)
                        throw new InvalidOperationException("LRT cap exceeds cantilever limit");
                    if(seat.Portal){portals++;if(seat.Skew!=0)skew++;}
                    else if(!fit.Medians.Any(m=>seat.Foot>=m.Start+CityLightRailPiers.FootRadius &&
                        seat.Foot<=m.End-CityLightRailPiers.FootRadius))
                        throw new InvalidOperationException("LRT footing outside a raised median");
                    for(int side=seat.Portal?-1:0;side<=(seat.Portal?1:0);side+=2)
                    {
                        var foot=p+seat.Wing(line.Along(seat.Foot))*side;
                        foreach(var stripe in crossings)
                            closest=Math.Min(closest,CityGeometry.SegmentDistance(foot,stripe.a,stripe.b,out _));
                        if(signals==null)continue;
                        foreach(var arm in signals.Arms)
                        {
                            var a=arm.StopBar;var b=a+arm.Right*arm.Drive;
                            bar=Math.Min(bar,CityGeometry.SegmentDistance(foot,
                                new CityPoint(a.x,a.y),new CityPoint(b.x,b.y),out _)-.18-CityLightRailPiers.FootRadius);
                        }
                    }
                    double stock=seat.NominalSpan;
                    if(last>0 && (d-last<.78*stock || d-last>1.28*stock))
                        throw new InvalidOperationException("LRT girder outside span limits");
                    longest=Math.Max(longest,d-last);
                    last=d;
                    supports++;
                }
            }
            return (supports,portals,skew,crossings.Count,closest,longest,bar);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static CityViewResult SurveyLightRail(int era)
        {
            CityViewResult survey;
            if(era==5)survey=MakeLandmarkSurvey();
            else
            {
                var site=new CitySite{Seed=7,Form=CityForm.Grid,Style=MetropolitanStyle.Manhattan,
                    Terrain=new LandscapeFixture(),HalfExtent=3600};
                site.AddTrunks(-Math.PI/2,Math.PI/2,Math.PI,0,Math.PI*.75);
                var jobs=new List<(int era,int population)> {(0,400),(1,1500),(2,16000),(3,60000),(4,160000)};
                survey=CityViewBuilder.Grow(site,"Fixture / industrial river bend",jobs);
            }
            if(survey.Error!=null)throw survey.Error;
            survey.Layout.LightRail(survey.City);
            return survey;
        }

        // A transfer station can pass even if a distant skew crossing
        // strands a support when another window's paint enters the survey.
        // Re-bake both terminals at the close and district sheet sizes.
        static string SurveyTramTerminals(CityViewResult survey)
        {
            var lines=survey.Layout.PublishedLightRail.Lines;
            int windows=0,piers=0,portals=0,skew=0,stable=0;
            double arm=0;
            double closest=double.PositiveInfinity,bar=double.PositiveInfinity,longest=0;
            foreach(var route in lines)
            foreach(bool district in new[]{false,true})
            {
                var stop=district?route.Stops[0]:route.Stops[^1];
                var sheet=CityStreetPaving.Bake(survey.City,survey.Layout,stop.Point,district?890:510,lowDetail:district);
                var fit=LivingCitySurface.InspectTramFeet(lines,sheet.RailFeet,sheet.Crossings,sheet.Signals);
                if(fit.piers==0 || fit.stripes==0 || fit.closest<CityLightRailPiers.Setback || fit.stop<2.5 || fit.longest>46)
                    throw new InvalidOperationException($"unsafe LRT terminal sheet {route.Number} at {stop.Point}");
                foreach(var run in sheet.RailFeet)
                foreach(var seat in run.Seats)arm=Math.Max(arm,Math.Abs(seat.Metres-seat.Foot));
                if(district)
                {
                    var near=CityStreetPaving.Bake(survey.City,survey.Layout,stop.Point,510);
                    var first=sheet.RailFeet[route.Number-1];
                    var second=near.RailFeet[route.Number-1];
                    var view=LivingCitySurface.InspectTramFeet(lines,near.RailFeet,near.Crossings,near.Signals);
                    if(view.closest<CityLightRailPiers.Setback || view.stop<2.5 || view.longest>46)
                        throw new InvalidOperationException("LRT collision on zoom");
                    foreach(var seat in first.Seats)
                    {
                        if(CityPoint.Distance(route.At(seat.Metres),stop.Point)>260)continue;
                        if(!second.Seats.Any(s=>s.Metres==seat.Metres && s.Foot==seat.Foot &&
                            s.Skew==seat.Skew && s.Half==seat.Half))
                            throw new InvalidOperationException($"LRT {route.Number} pier moved on zoom at {seat.Metres}");
                        stable++;
                    }
                }
                windows++;piers+=fit.piers;portals+=fit.portals;skew+=fit.skew;
                closest=Math.Min(closest,fit.closest);bar=Math.Min(bar,fit.stop);longest=Math.Max(longest,fit.longest);
            }
            if(stable==0)throw new InvalidOperationException("no observable LRT supports on zoom");
            return $"LRT terminal sheets={windows}, piers={piers}, portals={portals}, skew={skew}, " +
                $"stable on zoom={stable}, longest cantilever={arm:F2}m, " +
                $"nearest={closest:F3}m, stop clearance={bar:F3}m, max span={longest:F2}m";
        }

        static async Task CheckLightRail()
        {
            int previous=CityMapLayer.PreviewEra;
            double date=app.World.Day;
            var original=site;
            app.SetFieldSaveTestPause(true);
            try
            {
                CityMapLayer.PreviewEra=5;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                var task=Task.Run(()=>SurveyLightRail(5));
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.Paved && demo.Streets.StreetsOpaque,"light railway district",90);
                foreach(int era in new[]{5,4})
                {
                    var layout=await task;
                    if(era==5)task=Task.Run(()=>SurveyLightRail(4));
                    Check(layout.Era==era && layout.Layout.PublishedLightRail.Lines.Count>0,"missing light rail layout");
                    if(era==5)Report(await Task.Run(()=>SurveyTramTerminals(layout)));
                    await ShowLandmarkDistrict(demo.Streets,layout,Array.Empty<CityBuilding>(),ppt);
                }
                await CheckLightRailDirectory();
            }
            finally
            {
                CityMapLayer.PreviewEra=previous;
                app.World.Day=date;
                site=original;
            }
        }

        static async Task CheckLightRailDirectory()
        {
            var root=app.GetComponentInChildren<UIDocument>().rootVisualElement;
            var world=new TownSiteCatalog(demo.Empire);
            world.Refresh();
            // Capitals and their numbering change with province ownership.
            // Look up a genuinely served town in the current catalogue.
            foreach(var candidate in world.Sites.Where(t=>!t.Village && t.Scale>0)
                .OrderByDescending(t=>t.Population).ThenBy(t=>t.Key))
            {
                site=candidate;
                int key=site.Key;
                float ppm=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,ppm*5);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Paved &&
                    demo.Streets.Plan.Era==5 && demo.Streets.StreetsOpaque,"tram directory "+key,65);
                var plan=demo.Streets.Plan;
                var network=plan.Layout.PublishedLightRail;
                Report($"LRT live town {key} population={plan.Population}, lines={network?.Lines.Count}");
                if(!(network?.Lines.Count>0))continue;
                demo.OpenCityWindow(site,1);
                await Frames(29);
                var button=root.Q<Button>("townVisitLightRail");
                Check(button!=null && button.enabledInHierarchy,"light rail control unavailable");
                Shot("lrt-directory");
                Press(button);
                await Frames(25);
                Check(!demo.IsCityWindowOpen,"station button ignored pointer");
                var at=site.LocalMetres(nav.ChartCentre);
                double d=network.Lines.SelectMany(l=>l.Stations).Min(s=>CityPoint.Distance(
                    new CityPoint(at.x,at.y),s));
                Report($"LRT pointer town {key} label={button.text}, target error={d:F3}m");
                Check(d<1.5,"camera missed the station");
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.TramStops>0,
                    "station selected in street view",50);
                await Frames(18);
                Shot("lrt-live");
                return;
            }
            Check(false,"no live light rail survey");
        }

        static async Task ObserveLightRail(LivingCitySurface v,CityViewResult layout,
            Func<CityBuilding,float,Task> aim,Func<float,Task> tick,Func<string,Color32[]> capture)
        {
            var network=layout.Layout.PublishedLightRail;
            bool high=layout.Era>=5;
            string tag=high?"elevated":"tram";
            // Prefer a transfer with a long visible avenue. AimAt consumes
            // just Centre. The point is never registered as a city building.
            var choices=network.Lines.SelectMany(l=>l.Stops.Select((s,i)=>(l,s,i)))
                .Where(x=>((x.i+x.l.Number)&1)!=0).OrderByDescending(x=>x.s.Interchange>0)
                .ThenByDescending(x=>Math.Abs(x.s.Along.X)).ThenBy(x=>x.s.Point.Length).ToArray();
            var (line,stop,index)=choices[0];
            var target=new CityBuilding{Centre=stop.Point};
            await aim(target,4.8f);
            Report($"LRT frame lines={v.StreetTrams.Count}/{network.Lines.Count}, stops={v.TramStops}, supports={v.TramSupports}");
            Check(v.StreetTrams.Count==network.Lines.Count && v.TramStops>0 && v.TramSupports>0,
                "atlas guideway did not reach the 3D camera");
            var train=v.StreetTrams.Single(t=>t.Line==line);
            var trip=train.Trip;
            Report($"LRT {tag} lines={network.Lines.Count} at={line.Number}/{index+1} " +
                $"position={stop.Point} stops={v.TramStops} spans={v.TramSupports} portal={v.TramPortals} pieces={v.TramPieces}");
            Check(high==line.Elevated && (high?v.TramPortals==v.TramStops:v.TramPortals==0),
                "wrong generation of station");
            if(high)
            {
                var seats=v.ValidationTramFeet();
                double clear=seats.closest-1.4-CityLightRailPiers.FootRadius;
                Report($"LRT foundations={seats.piers}, portals={seats.portals}, skew={seats.skew}, live crossings={seats.stripes}, " +
                    $"nearest={seats.closest:F3}m, clear={clear:F3}m, stop clearance={seats.stop:F3}m, max span={seats.longest:F2}m");
                Check(seats.piers>0 && seats.stripes>0 && seats.closest>=CityLightRailPiers.Setback &&
                    clear>=4.8 && seats.stop>=2.5 && seats.longest<=46,"a viaduct footing blocks the live crossings");
            }
            capture(tag+"-district");
            CityPoint Focus(CityLightRail.Stop station)
            {
                var p=new Vector3((float)station.Point.X,train.Deck+1.87f,(float)station.Point.Y);
                var floor=v.Frame.Ground(v.Frame.Screen(p));
                return new CityPoint(floor.x,floor.z);
            }
            target.Centre=Focus(stop);
            await aim(target,41);
            Check(ReferenceEquals(v.StreetTrams[line.Number-1],train),"zoom replaced train");
            // Fast forward only by the real service clock, preserving its
            // trajectory through every stop, turn and exchange of fares.
            void Arrive(int n,double elapsed)
            {
                int limit=2*line.Stops.Count+2;
                do
                {
                    if(trip.Doors)trip.Advance(trip.Pause+.00001);
                    trip.Advance(trip.SecondsToPlatform+.00001);
                    Check(--limit>0,"shuttle failed to turn");
                }while(trip.Station!=n);
                trip.Advance(elapsed);
            }
            Arrive(index,.105);
            await tick(0);
            var label=v.ValidationTramPick(train,index);
            Report($"LRT {tag} station={label.stop} car={label.car} doors={trip.DoorTravel:F2}");
            Check(trip.Boarding && trip.Doors && trip.DoorTravel<.25 && v.TramCoaches==2 && v.TramLamps==2 &&
                label.car?.Contains("人")==true && label.stop?.Contains($"第 {index+1} 站")==true,
                "invalid rolling stock or picking");
            if(stop.Interchange>0)Check(label.stop.Contains("换乘地铁"),"missing metro transfer");
            if(!high)Check(v.ValidationTramPriority(train),"tram blocked an unrelated crossing");
            var first=capture(tag+"-opening");
            int passengers=trip.Passengers;
            int users=0;
            for(int i=0;i<24;i++)
            {
                await tick(.124f);
                Check(trip.Speed==0 && Math.Abs(trip.Metres-stop.Distance)<.001,"moved with open doors");
                users=Math.Max(users,v.TramCustomers);
            }
            var second=capture(tag+"-boarding");
            int changed=0;
            for(int i=0;i<first.Length;i++)if(Math.Abs(first[i].g-second[i].g)>10)changed++;
            Report($"LRT {tag} boards={users} door travel={trip.DoorTravel:F2} changed={changed} " +
                $"roster={v.ResidentCount} batches={v.Batches} pieces={v.TramPieces} characters={v.HanSubmitted}");
            Check(users>=2 && trip.DoorTravel>.999 && changed>150,"unanimated stop");
            double wait=trip.Pause;
            await tick(0);
            Check(Math.Abs(wait-trip.Pause)<1e-8,"doors ignored pause");
            for(int k=0;k<28;k++)await tick(.16f);
            Check(trip.Passengers==passengers+2 && !trip.Doors && trip.Speed>0,"departure or boarding count");
            for(int k=0;k<19;k++)await tick(.16f);
            Check(Math.Abs(trip.Metres-stop.Distance)>.68,"tram stalled immediately after the doors closed");
            capture(tag+"-departing");
            int next=trip.Station;
            target.Centre=Focus(line.Stops[next]);
            await aim(target,36);
            Arrive(next,3.389);
            Check(!trip.Boarding,"same operation on opposite call");
            int before=trip.Passengers;
            for(int i=0;i<8;i++)await tick(.124f);
            Report($"LRT {tag} alighting={v.TramCustomers} count={before}->{trip.Passengers} " +
                $"arrival={trip.Station+1} clock={v.WalkClock:F2}");
            Check(trip.Passengers==before-2 && v.TramCustomers>=2,"alighting failed");
            capture(tag+"-alighting");
            // Keep following the same two people to the pavement. Do not
            // move the train or the actors by setting a world transform.
            if(high)
            {
                target.Centre=line.Stops[next].Access;
                await aim(target,31);
            }
            else
            {
                target.Centre=line.Stops[next].Point;
                await aim(target,24);
            }
            if(!trip.Doors)Arrive(next,4.38);
            double stopClock=CityLightRail.Run.Dwell*.5-trip.Pause;
            async Task Follow(double metres)
            {
                double when=(metres-.673)/1.22;
                trip.Advance(when-stopClock);
                stopClock=when;
                await tick(0);
            }
            if(high)
            {
                var alighting=line.Stops[next];
                double liftZ=Math.Abs(CityPoint.Dot(alighting.Access-alighting.Point,alighting.Along));
                double longest=11.311+liftZ-.341+CityLightRail.CoachCentre-CityLightRailArt.DoorOffset;
                await Follow(longest-.42);
                Check(v.TramDoorsAtLift==1 && v.TramCustomers>0,"lift never opened on platform");
                capture(tag+"-concourse");
                await Follow(longest+7.84);
                Check(v.TramDoorsAtLift==1 && v.TramWalksAtStreet==2,"lift did not carry passengers to street");
            }
            else
            {
                await Follow(16.56);
                Check(v.TramWalksAtStreet==2,"tram passengers did not use the stairs");
            }
            Report($"LRT {tag} street transfers={v.TramWalksAtStreet} open lift landings={v.TramDoorsAtLift}");
            capture(tag+"-pavement");
            target.Centre=Focus(line.Stops[next]);
            await aim(target,36);
            Arrive(next,4.38);
            double day=app.World.Day;
            try
            {
                app.World.Day=day+9.0/24;
                v.InteriorMinuteOverride=21*60;
                for(int i=0;i<9;i++)await tick(.14f);
                Check(v.TramLamps>=2 && !train.Parked,"unlit evening service");
                capture(tag+"-evening");
                v.InteriorMinuteOverride=45;
                for(int i=0;i<16;i++)await tick(.16f);
                Check(train.Parked && trip.Doors && trip.DoorTravel<.001 && v.TramLamps==0,"last service did not finish at platform");
                v.InteriorMinuteOverride=345;
                for(int i=0;i<6;i++)await tick(.14f);
                Check(!train.Parked && !trip.Doors && trip.Speed>0,"first service missing at dawn");
            }
            finally
            {
                app.World.Day=day;
                v.InteriorMinuteOverride=720;
            }
            Report($"LRT {tag} PASS links={line.Stops.Count(s=>s.Interchange>0)} travel={trip.Travel:F1}m");
        }
    }
}
#endif
