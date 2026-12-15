#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Real campaign orders and models. Pause the general campaign at local
        // noon to follow a single assignment without changing unrelated towns.
        static async Task FieldFilm(TownSite village)
        {
            var town=demo.DevelopmentAt(village.Key);
            var world=app.World;
            var scale=Mathf.PI*2/world.Width/site.Scale;
            await Wait(()=>town.Cropland?.Plots.Count>0 && town.FieldHands>0,"no workers",75);
            var farm=town.Cropland;
            var view=demo.Streets;
            var store=demo.StockpileFor(village);
            int before=store.Wood,fruit=store.Fruit;
            double date=app.CalendarDay;
            var oldTime=Time.captureDeltaTime;
            const float dt=1f/24f;
            Time.captureDeltaTime=dt;
            var directory=Path.Combine(Folder,"frames");
            Directory.CreateDirectory(directory);
            var target=RenderTexture.GetTemporary(cam.pixelWidth,cam.pixelHeight,24,RenderTextureFormat.ARGB32);
            var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false,false);
            int output=0;
            void Step(double dt)
            {
                town.FieldShift(date,date,1,ref dt);
            }
            void Record()
            {
                var old=cam.targetTexture;
                var was=RenderTexture.active;
                try
                {
                    cam.targetTexture=target;
                    cam.Render();
                    RenderTexture.active=target;
                    frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    frame.Apply(false);
                    File.WriteAllBytes(Path.Combine(directory,(output++).ToString("D4")+".jpg"),frame.EncodeToJPG(96));
                }
                finally {cam.targetTexture=old;RenderTexture.active=was;}
            }
            async Task Focus(CityPoint at,float ppm)
            {
                await CentreOn(site.Offset(new Vector2((float)at.X,(float)at.Y)),scale*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==village.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque,"farm scene",45);
                view=demo.Streets;
                await Frames(15);
                view=demo.Streets;
            }
            async Task Clip(string name,FarmPlot p,int length,double seconds,bool require=true)
            {
                int id=p?.Worker??-1,active=0;
                int start=output;
                var phase=p?.Phase;
                Report($"CLIP {name} from={start} length={length} phase={phase} employee={id} cargo={p?.Cargo.Wood} stock={store.Wood-before} fruit={store.Fruit-fruit}");
                for(int i=0;i<length;i++)
                {
                    await Frames(1);
                    Step(seconds/length);
                    view.OpticClock+=dt;
                    view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/world.Width,dt,town,dt);
                    if(id>=0 && view.InspectHands[id]?.Person?.Drawn==true)active++;
                    if(i==length/2)Shot(name);
                    Record();
                }
                Report($"COVERAGE {name} active={active}/{length} elapsed={p?.Elapsed:F2} ->{p?.Phase} stock={store.Wood-before}");
                if(require)Check(active>=length*.94,"lost farmhand on "+name);
            }
            void Finish(FarmPlot plot)
            {
                var remaining=plot.Duration-plot.Elapsed;
                Check(remaining>=0 && remaining<5000,"invalid phase");
                Step(remaining+.00001);
            }
            try
            {
                Step(.01);
                var q=farm.Plots.Where(p=>p.Worker>=0 && p.Task==FarmTask.Clear).OrderBy(p=>p.Duration).First();
                await Focus(q.Centre,11);
                await Clip("plan",null,32,.08,false);
                Finish(q);
                await Focus(q.Target,68);
                if(q.Phase==FarmPhase.Picking)
                {
                    await Clip("gather",q,42,q.Duration*.84);
                    Finish(q);
                }
                Check(q.Phase==FarmPhase.Felling,"no live felling order");
                double until=q.Duration-q.Elapsed;
                await Clip("chop",q,77,until-1.49);
                await Clip("tip",q,36,1.48);
                Finish(q);
                Check(q.Phase==FarmPhase.Grubbing && q.Cargo.Wood>0,"stump");
                await Clip("roots",q,38,2.2);
                Finish(q);
                Check(q.Phase==FarmPhase.Returning,"no load");
                await Frames(3);
                var route=view.InspectHands[q.Worker]?.Route;
                Check(route?.Length>.1f,"farm road A*");
                Step(.23*q.Duration);
                var at=route.Sample(.64f,out _);
                await Focus(new CityPoint(at.x,at.y),52);
                await Clip("porter",q,59,Math.Min(q.Duration*.28,3.55));
                Step(q.Duration-q.Elapsed-2.3);
                await Focus(farm.Depot,38);
                await Clip("store",q,96,4.66);
                Finish(q);
                Check(store.Wood>before && store.Fruit>fruit,"delivery");
                for(int k=0;k<5000 && !farm.Plots.Any(p=>p.Phase==FarmPhase.Tilling);k++)Step(.2);
                var bed=farm.Plots.First(p=>p.Phase==FarmPhase.Tilling);
                Step(bed.Duration*.29);
                await Focus(farm.Pass(bed,bed.Fraction+.065,out _),52);
                await Clip("plough",bed,58,Math.Min(3.1,bed.Duration*.14));
                Finish(bed);
                Step(bed.Duration*.41);
                await Focus(farm.Pass(bed,1-bed.Fraction-.062,out _),52);
                await Clip("sow",bed,58,Math.Min(3.1,bed.Duration*.14));
                await Focus(default,5.2f);
                // Sample one local noon each day. The calendar (not the
                // rendering frequency) sets both field work and crop age.
                for(int day=0;day<66;day++)
                {
                    double last=date++;
                    double light=-1;
                    town.FieldShift(last,date,1,ref light);
                    town.DevelopmentDay=date;
                    for(int i=0;i<2;i++)
                    {
                        await Frames(1);
                        town.DevelopmentDay=date;
                        view.OpticClock+=dt;
                        view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/world.Width,dt,town,dt);
                        Record();
                    }
                    if(day==57)Shot("growing");
                }
                Report($"FILM frames={output} day={date} beds={farm.Plots.Count} planted={farm.Plots.Count(p=>p.Planted)} ready={farm.ReadyCount} wood={store.Wood-before} fruit={store.Fruit-fruit} grain={store.Grain}");
                Check(farm.ReadyCount==farm.Plots.Count && store.Grain>0,"calendar harvest");
            }
            finally
            {
                Time.captureDeltaTime=oldTime;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(frame);
            }
        }
    }
}
#endif
