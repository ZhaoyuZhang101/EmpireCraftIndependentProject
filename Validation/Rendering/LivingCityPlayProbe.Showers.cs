// -cityMode Showers. Drive only the local column on the isolated validation copy.
// The same readback, materials, wardrobe and traffic run as in a live street.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal Texture2D WeatherFixture;
        internal float OpticClock;
        internal Vector3 Moisture=>new(StreetRainAmount,streetFilm,streetPools);
        internal int RainErrors=>columnFailures;
        internal void Column(Color column)
        {
            if(!WeatherFixture)WeatherFixture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            WeatherFixture.SetPixels(new[]{column,column,column,column});
            WeatherFixture.Apply();
            nextColumn=0;
            rainVersion++;
        }
        partial void ProbeWeatherColumn(Material target)
        {
            if(!WeatherFixture)return;
            target.SetTexture("_SkyTex",WeatherFixture);
            target.SetFloat("_SkyReady",1);
            target.SetFloat("_FlatClouds",1);
            target.SetFloat("_FlatRain",1);
            target.SetFloat("_SkyClock",OpticClock);
        }
        internal void ProbeAdvanceFilm(float s)
        {
            for(float elapsed=0;elapsed<s;elapsed+=.1f)WetStreetMaterials(.1f);
        }
        internal void ProbeMirror(float n)
        {
            var shift=composite.GetVector(reflectedShift);
            shift.w=n;
            composite.SetVector(reflectedShift,shift);
        }
        internal void ProbeDryGlass(bool dry)
        {
            if(dry)
            {
                surface.SetVector(rainState,Vector4.zero);
                paving.SetVector(rainState,Vector4.zero);
                composite.SetVector(rainState,Vector4.zero);
            }
            else WetStreetMaterials(0);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static (int changed,int dark,int brighter,long difference) FilmDifference(Color32[] x,Color32[] y)
        {
            int changed=0,dark=0,brighter=0;
            long diff=0;
            for(int k=0;k<x.Length;k++)
            {
                int r=x[k].r-y[k].r,g=x[k].g-y[k].g,b=x[k].b-y[k].b;
                diff+=Math.Abs(r)+Math.Abs(g)+Math.Abs(b);
                if(Math.Max(Math.Abs(r),Math.Max(Math.Abs(g),Math.Abs(b)))>=5)changed++;
                if(g>6)brighter++;else if(g< -6)dark++;
            }
            return (changed,dark,brighter,diff);
        }

        // -cityMode WeatherReel. The weather column, local noon and 24 Hz
        // clock are fixed. Use actual queued traffic and existing foot routes.
        static async Task RecordShowers()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            const float dt=1f/24f;
            var angle=Mathf.PI*2/app.World.Width;
            var capture=Time.captureDeltaTime;
            var output=RenderTexture.GetTemporary(cam.pixelWidth,cam.pixelHeight,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(output.width,output.height,TextureFormat.RGB24,false,false);
            var directory=Path.Combine(Folder,"frames");
            Directory.CreateDirectory(directory);
            int number=0;
            var view=demo.Streets;
            Time.captureDeltaTime=dt;
            void Step(float elapsed)
            {
                view.OpticClock+=elapsed;
                view.Tick(nav,demo.CityMaps,site,angle,elapsed,view.Town,elapsed);
            }
            async Task Enter(int key,int era)
            {
                site=catalogue.Sites.First(s=>s.Key==key);
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                CityMapLayer.PreviewEra=era;
                await CentreOn(site.Location,angle/site.Scale*5);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key &&
                    demo.Streets.Plan?.Era==era && demo.Streets.Paved && demo.Streets.StreetsOpaque,"street "+key,70);
                view=demo.Streets;
                view.OpticClock=36;
                view.Column(new Color(1,.4f,0,.88f));
                await Wait(()=>view.Moisture.x>.8f,"rain at "+key,12);
                view.ProbeAdvanceFilm(5);
                await Frames(92);
                Check(view.ResidentCount>0 && view.RainErrors==0,"empty street");
            }
            async Task Clip(string label,int count,Action<int> inspect=null)
            {
                Report($"SHOT {label} from={number} frames={count} city={site.Key} era={view.Plan.Era} ppm={view.Frame.PixelsPerMetre:F2} size={output.width}x{output.height} rain={view.Moisture} gear={view.RainGearDrawn}");
                for(int i=0;i<count;i++)
                {
                    await Frames(1);
                    Step(dt);
                    inspect?.Invoke(i);
                    var old=cam.targetTexture;
                    var active=RenderTexture.active;
                    try
                    {
                        cam.targetTexture=output;
                        cam.Render();
                        RenderTexture.active=output;
                        pixels.ReadPixels(new Rect(0,0,output.width,output.height),0,0);
                        pixels.Apply(false);
                        File.WriteAllBytes(Path.Combine(directory,(number++).ToString("D4")+".jpg"),pixels.EncodeToJPG(97));
                    }
                    finally
                    {
                        cam.targetTexture=old;
                        RenderTexture.active=active;
                    }
                }
            }
            async Task Street(int key,int era,string name,bool clear)
            {
                await Enter(key,era);
                for(int i=0;i<46;i++)Step(.1f);
                await Frames(8);
                var subject=view.RainGearSubject;
                Check(subject!=null,"no observable pedestrian");
                await CentreOn(site.Offset(new Vector2(subject.Feet.x,subject.Feet.z)),angle/site.Scale*52);
                await Frames(32);
                Check(view.RainGearDrawn>0 && (era>=2?view.RainUmbrellasDrawn>0:view.RainCapesDrawn>0),"wardrobe "+name);
                await Clip(name,clear ? 300 : 120,i=>
                {
                    if(clear && i==66)view.Column(Color.clear);
                    if(clear && i==215)Check(view.RainGearDrawn>0,"early release before eight dry seconds");
                });
                if(clear)Check(view.RainGearDrawn==0 && view.Moisture.x==0 && view.Moisture.y>.6f,"clearing over a wet pavement");
            }
            try
            {
                await Street(5,5,"umbrellas",false);
                await Enter(68,5);
                var lamp=view.StreetSignals.Arms.First(a=>a.Edge==942 && a.Node==728);
                var focus=lamp.StopBar-lamp.Inbound*.2f+lamp.Right;
                await CentreOn(site.Offset(focus),angle/site.Scale*35);
                await Frames(68);
                LivingCitySurface.Commuter stopped=null;
                for(int i=0;i<2200 && stopped==null;i++)
                {
                    Step(.1f);
                    var a=view.StreetSignals.Incoming(lamp.Edge,lamp.Node);
                    if(a.Light(view.WalkClock)==CityStreetSignals.Aspect.Red)
                    foreach(var car in view.Riders)
                    {
                        if(!car.Bus || car.Wait>0 || car.Speed>.05f || Vector2.Dot(car.Dir,a.Inbound)<.6f)continue;
                        var nose=car.Line.Point(car.S+car.Half)-a.StopBar;
                        float offset=Vector2.Dot(nose,a.Right),gap=-Vector2.Dot(nose,a.Inbound);
                        if(gap<.1f || gap>.64f || offset<0 || offset>a.Drive+.1f)continue;
                        stopped=car;
                        break;
                    }
                    if(i%30==29)await Frames(1);
                }
                Check(stopped!=null,"no bus stopped behind the bar");
                var origin=stopped.Odometer;
                for(int i=0;i<360 && lamp.Light(view.WalkClock+4.1f)!=CityStreetSignals.Aspect.Green;i++)
                {
                    Step(.05f);
                    if(i%24==23)await Frames(1);
                }
                int red=0,release=-1;
                await Clip("crossing",216,i=>
                {
                    Check(view.Riders.Contains(stopped),"bus replacement on camera");
                    if(lamp.Light(view.WalkClock)==CityStreetSignals.Aspect.Red && release<0)
                    {
                        Check(stopped.Odometer-origin<.05f,"early departure");
                        red++;
                    }
                    if(release<0 && stopped.Odometer-origin>.15f)release=i;
                });
                Report($"TRAFFIC red={red} release={release} odometer={stopped.Odometer-origin:F2}m");
                Check(red>0 && release>=red && stopped.Odometer-origin>4,"signal sequence");
                await Street(4,2,"straw",false);
                await Street(48,3,"cloaks",false);
                await Street(5,5,"clearing",true);
                Check(number==696,"missing rain frames");
            }
            finally
            {
                Time.captureDeltaTime=capture;
                RenderTexture.ReleaseTemporary(output);
                UnityEngine.Object.Destroy(pixels);
                if(view?.WeatherFixture){UnityEngine.Object.Destroy(view.WeatherFixture);view.WeatherFixture=null;}
            }
        }

        // Rebuild the very same saved households on four different routes.
        // Comparing the hash function alone cannot catch a coat replacing an
        // umbrella when an A* refresh changes the district or the meeting duty.
        static void CheckRainTickets()
        {
            const int count=TownCrowdPopulation.Capacity,hz=24,frames=60*hz;
            var routes=new[]{TownDistrict.Housing,TownDistrict.Trade,TownDistrict.Production,TownDistrict.Farming}
                .Select(use=>new TownCrowdRoute(new[]{new Vector2(-16,0),Vector2.zero,new Vector2(16,0)},use,2,3,null,true)).ToArray();
            var town=new TownSettlement(site.Name,Vector2.zero,true,false,site.Key);
            var original=new TownCrowdResident[count];
            var live=new TownCrowdResident[count];
            static bool Match(CitizenRainPreference a,CitizenRainPreference b)=>
                a.HandsFree==b.HandsFree && a.Umbrella==b.Umbrella && a.Pattern==b.Pattern && a.Colour==b.Colour;
            int umbrellas=0,manual=0,replans=0,closing=0,opening=0,travel=0;
            for(int slot=0;slot<count;slot++)
            {
                int id=TownSettlement.MaxCrew+slot;
                uint seed=TownCrowdResident.Hash(unchecked((uint)site.Key*2654435761u+(uint)id*251u));
                var r=original[slot]=new TownCrowdResident(site,slot,null,routes[slot%4],seed,false,preparedName:"居民"+id);
                town.RegisterStreetResident(id,r.Name,r.Age,r.Female,r.Trade);
                if(r.RainGearPref.Umbrella)umbrellas++;
                if(r.Trade is "搬运工" or "农户" or "工匠")
                {
                    manual++;
                    Check(r.RainGearPref.HandsFree && !r.RainGearPref.Umbrella,"working hands occupied by an umbrella");
                }
            }
            town.RegisterStreetHouseholds();
            var saved=town.CaptureWork();
            var restored=new TownSettlement(site.Name,Vector2.zero,true,false,site.Key);
            restored.RestoreWork(saved);
            Check(restored.CaptureWork().SequenceEqual(saved),"street register changed in transit");
            var storm=new CityRainSession();
            storm.Advance(.25f,0);
            for(int frame=0;frame<frames;frame++)
            {
                float rain=(frame/30%4) switch {0=>.02f,1=>.13f,2=>.26f,_=>.99f};
                storm.Advance(rain,1d/hz);
                Check(storm.Active,"short drizzle ended a storm");
                // Enter a covered station, then emerge through the same gate.
                bool boarding=frame%144<72;
                var gate=new CityStreetRail.PlatformWalk(true,boarding,0,frame%72/(float)hz,true);
                for(int slot=0;slot<count;slot++)
                {
                    var expected=original[slot];
                    if(frame%60==0)
                    {
                        int pass=frame/60;
                        var row=restored.StreetRecord(expected.Person.Id);
                        Check(row!=null,"street household missing after reload");
                        var route=routes[(slot+pass+1)%4];
                        var r=live[slot]=new TownCrowdResident(site,slot,null,route,expected.Appearance,
                            (slot+pass)%3==0,registered:row);
                        Check(r.Household==row && r.AgeClass==expected.AgeClass && r.Trade==expected.Trade &&
                            r.Profession==expected.Profession && r.Female==expected.Female && r.Name==expected.Name,
                            "walk to another district replaced the registered profession");
                        replans++;
                    }
                    var person=live[slot];
                    person.ComputeScheduledState(frame/(float)hz,out _,out _,out _,out _);
                    person.RainDoor(gate.Exposure);
                    if(!Match(expected.RainGearPref,person.RainGearPref))
                        throw new InvalidOperationException($"rain outfit swapped for {person.Person.Id} at {frame}");
                    if(person.RainGearPref.Umbrella && person.Outside01>0 && person.Outside01<1)
                    {
                        if(boarding)closing++;else opening++;
                    }
                }
            }
            storm.Advance(.10f,7.999);
            Check(storm.Active,"stowed the umbrella before eight dry seconds");
            storm.Advance(.10f,.001);
            Check(!storm.Active,"did not stow the umbrella after eight dry seconds");
            // The camera may start over a settlement with no named people.
            // Take actual residents of other towns and compare their home
            // routes with the same person rendered on a visit here.
            foreach(var citizen in site.City.World.Living.Where(p=>p.City?.Alive==true &&
                p.City!=site.City && demo.FindSiteForCity(p.City.Id)!=null).Take(12))
            {
                var home=demo.FindSiteForCity(citizen.City.Id);
                var guest=new TownCrowdResident(site,citizen);
                foreach(var route in routes)
                {
                    var r=new TownCrowdResident(home,0,citizen,route,site.City.World.Lives.Appearance(citizen),false);
                    Check(guest.Profession==r.Profession && guest.Appearance==r.Appearance &&
                        Match(guest.RainGearPref,r.RainGearPref),
                        "changing trains replaced the citizen's rainwear");
                    travel++;
                }
            }
            Check(umbrellas>0 && manual>0 && closing>0 && opening>0,"incomplete rain sample");
            Report($"WARDROBE local={count} sampled={count*frames} seconds=60 replans={replans} " +
                $"umbrellas={umbrellas} manual={manual} closing={closing} opening={opening} " +
                $"travellers={travel/routes.Length} guestRoutes={travel} swaps=0 dry=8");
        }

        static async Task CheckStreetShowers()
        {
            CheckRainTickets();
            var v=demo.Streets;
            var catalogue=new TownSiteCatalog(demo.Empire); catalogue.Refresh();
            int errors=0;
            void AssertWet(bool ok,string issue)
            {
                if(ok)return;
                errors++;Report("MOISTURE DEFECT "+issue);
            }
            async Task Show(TownSite settlement,int era,string label)
            {
                site=settlement;
                float ppm=Mathf.PI*2/app.World.Width/site.Scale;
                CityMapLayer.PreviewEra=era;
                app.SetFieldSaveTestPause(true);
                double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=midday-Math.Floor(midday);
                await CentreOn(site.Location,ppm*7.2f);
                await Wait(()=>demo.InStreets && demo.Streets.Plan.Era==era && demo.Streets.Site.Key==site.Key &&
                    demo.Streets.StreetsOpaque && demo.Streets.Paved,"live precipitation site",60);
                v=demo.Streets;
                Report($"LIVE {label} site={site.Name} era={era} rain={v.Moisture} errors={v.RainErrors} family={site.Family}");
                v.OpticClock=36.3f;
                v.Column(Color.clear);
                app.SetFieldSaveTestPause(false);
                await Frames(150);
                app.SetFieldSaveTestPause(true);
                v.ProbeAdvanceFilm(34);
                await Frames(12);
                AssertWet(v.Moisture.x==0 && v.RainGearDrawn==0 && v.RainErrors==0,"clear sky in "+label);
                Shot(label+"-dry");
                if(era==5)
                {
                    v.Column(new Color(.15f,.3f,0,1));
                    await Frames(24);
                    AssertWet(v.Moisture.x==0 && v.RainGearDrawn==0,"thin cloud did not block the rain");
                    v.Column(new Color(1,0,1,0));
                    await Frames(24);
                    AssertWet(v.Moisture.x==0 && v.RainGearDrawn==0,"snow counted as liquid");
                    Shot(label+"-snow");
                }
                v.Column(new Color(1,.4f,0,.94f));
                await Wait(()=>v.Moisture.x>.90f,"HP liquid readback "+label,12);
                v.ProbeAdvanceFilm(5);
                await Frames(16);
                var rain=Shot(label+"-rain",true);
                Report($"KIT {label} {site.Key} {site.Family} {v.RainGearStyle} people={v.RainGearDrawn} umbrellas={v.RainUmbrellasDrawn} kids={v.RainChildrenDrawn} hats={v.RainHatsDrawn} capes={v.RainCapesDrawn} travellers={v.RainTravellersDrawn} walkers={v.WalkersDrawn} film={v.Moisture} batches={v.Batches} cars={v.Riders.Count}");
                AssertWet(v.RainGearDrawn>0 && v.RainErrors==0 && v.Moisture.z>.9f &&
                    (era>=2?v.RainUmbrellasDrawn>0:v.RainCapesDrawn>0),"wardrobe "+label);
                if(v.RainGearSubject!=null)
                {
                    var p=v.RainGearSubject.Feet;
                    await CentreOn(site.Offset(new Vector2(p.x,p.z)),ppm*64);
                    await Frames(15);
                    Shot(label+"-detail");
                    if(era==5 && v.RainGearSubject!=null)
                    {
                        var f=v.RainGearSubject.Feet;
                        await CentreOn(site.Offset(new Vector2(f.x,f.z)),ppm*68);
                        await Frames(16);
                        Shot(label+"-hand");
                    }
                    Report($"DETAIL {label} at={p} people={v.RainGearDrawn} umbrellas={v.RainUmbrellasDrawn} grip={v.RainGrip} top={v.RainCanopy}");
                }
                if(era==5 && v.Riders.Count>0)
                {
                    var focus=v.Riders.FirstOrDefault(r=>r.Bus)??v.Riders[0];
                    await CentreOn(site.Offset(focus.At),ppm*36);
                    await Frames(23);
                    var wet=Shot("vehicle-wet",true);
                    v.ProbeDryGlass(true);
                    var dry=Shot("vehicle-no-film",true);
                    v.ProbeDryGlass(false);
                    v.ProbeMirror(1);
                    var sky=Shot("vehicle-sky-only",true);
                    v.ProbeMirror(0);
                    var restored=Shot(null,true);
                    var a=FilmDifference(wet,dry);
                    var b=FilmDifference(wet,sky);
                    var c=FilmDifference(wet,restored);
                    int snowWhite=wet.Count(c=>c.r>176 && c.g>184 && c.b>190);
                    int onCar=0,impactCar=0;
                    var pixel=v.Frame.Screen(new Vector3(focus.At.x,focus.Bus?2.65f:1.43f,focus.At.y));
                    int cx=(int)pixel.x,cy=(int)pixel.y;
                    int At(int x,int y)=>x+y*cam.pixelWidth;
                    for(int y=cy-21;y<=cy+21;y++)
                    for(int x=cx-21;x<=cx+21;x++)
                        if(Math.Abs(wet[At(x,y)].b-dry[At(x,y)].b)>3)onCar++;
                    Report($"GLAZE centre={pixel} car={onCar}/1849 pale={snowWhite}/{wet.Length}");
                    AssertWet(onCar>200 && snowWhite<wet.Length*.075,"vehicle dry or puddles bleached the road");
                    Report($"OPTICS {focus.At} wet={a.changed} darker={a.dark} brighter={a.brighter} reflected={b.changed} delta={b.difference} paused={c.changed}");
                    AssertWet(a.changed>20000 && a.dark>2000 && a.brighter>2000 && b.changed>40 && c.changed==0,"surface response / reflection / pause");
                    v.OpticClock+=.13f;
                    await Frames(4);
                    var second=Shot("vehicle-impact",true);
                    for(int y=cy-21;y<=cy+21;y++)
                    for(int x=cx-21;x<=cx+21;x++)
                        if(Math.Abs(wet[At(x,y)].b-second[At(x,y)].b)>3)impactCar++;
                    Report($"IMPACT {FilmDifference(wet,second).changed} onCar={impactCar}/1849");
                    AssertWet(impactCar>0,"no raindrops on the vehicle");
                    v.Column(Color.clear);
                    await Wait(()=>v.Moisture.x==0,"stopping rain",10);
                    await Frames(4);
                    v.ProbeAdvanceFilm(6);
                    var wetEnd=v.Moisture;
                    Shot("vehicle-after");
                    v.ProbeAdvanceFilm(30);
                    await Frames(3);
                    Shot("vehicle-sun");
                    Report($"DRAIN at6={wetEnd} at36={v.Moisture} gear={v.RainGearDrawn}");
                    AssertWet(wetEnd.y>wetEnd.z && wetEnd.z>0 && v.Moisture.sqrMagnitude<.0001f && v.RainGearDrawn==0,"street failed to drain");
                }
                else if(era==5) AssertWet(false,"no live vehicle at the final optics test");
                v.Column(Color.clear);await Frames(12);
                v.ProbeAdvanceFilm(35);
            }
            try
            {
                await Show(catalogue.Sites.First(s=>s.Key==5),5,"city");
                await Show(catalogue.Sites.First(s=>s.Key==4),2,"reed");
                await Show(catalogue.Sites.First(s=>s.Key==5),2,"linen");
                await Show(catalogue.Sites.First(s=>s.Key==48),3,"wool");
                Check(errors==0,"failed rain measurements "+errors);
            }
            finally
            {
                if(v?.WeatherFixture){UnityEngine.Object.Destroy(v.WeatherFixture);v.WeatherFixture=null;}
            }
        }
    }
}
#endif
