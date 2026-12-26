// -cityMode CityYears -earthWidth 256 -years 500. Watch a single city without
// chapter presets, hand-picked population targets, grants or technology edits.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EmpireCraft.Core;
using EmpireCraft.Presentation;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        internal void OpenCampaignProbeSlot(string directory)
        {
            var meta=JsonUtility.FromJson<SlotMeta>(File.ReadAllText(Path.Combine(directory,"meta.json")));
            if(!meta.core || !File.Exists(Path.Combine(directory,"core.ecs")))
                throw new InvalidDataException("Campaign probe needs both halves of a save");
            LoadSlot(new Slot{dir=directory,meta=meta});
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal TownSettlement SurveyTown(int id)=>states.TryGetValue(id,out var town)?town:null;
        internal bool SeeingPaidPlan(int id)=>cityMaps!=null && streetView!=null &&
            cityMaps.SurveyOnScreen(id,SurveyTown(id).UpgradeRevision,streetView.Plan);

        internal void SettleSurveyMonth()
        {
            if(catalog.Refresh())PublishCatalog();
            FlushDevelopment();
        }
    }

    internal sealed partial class CityMapLayer
    {
        internal bool SurveyOnScreen(int id,int revision,CityViewResult live)=>
            entries.TryGetValue(id,out var item) && item.UpgradeRevision==revision &&
            item.KeptStep==item.Step && live!=null && item.Kept==live && item.ShownEra==live.Era;
    }

    public static partial class LivingCityPlayProbe
    {
        static int FilmOption(string key,int fallback)
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,key);
            return i>=0 && i+1<args.Length && int.TryParse(args[i+1],out int n)?n:fallback;
        }

        static async Task CheckCityYears()
        {
            app.SetFieldSaveTestPause(true);
            FlatWorldApp.ProbeSaveDirectory=Path.Combine(Folder,"autosaves");
            int resume=FilmOption("-resumeMonth",0);
            if(resume>0)
            {
                var previous=app.World;
                var slot=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
                Check(Directory.Exists(slot),"missing campaign probe slot");
                app.OpenCampaignProbeSlot(slot);
                await Wait(()=>!app.Busy && app.World!=previous,"loading saved campaign",1200);
                await Wait(()=>(demo=app.GetComponentsInChildren<TownCivilizationDemo>()
                    .FirstOrDefault(d=>d.Empire?.Map==app.World))!=null && demo.MayVisitCity,"restoring city",1200);
                Check(EmpireCoreDriver.Instance.Restored,"save opened as a fresh world");
                app.SetFieldSaveTestPause(true);
                nav=app.Navigation;
                Report($"LOADED {Path.GetFileName(slot)} month={demo.Empire.Month} live={demo.Empire.Living.Count}");
            }
            var core=demo.Empire;
            var driver=EmpireCoreDriver.Instance;
            var runner=driver.Runner;
            Check(ReferenceEquals(runner.World,core) && CityMapLayer.PreviewEra<0 && core.Month==resume,
                "unexpected start month "+core.Month);
            int years=FilmOption("-years",500), id=FilmOption("-seat",site.Key);
            int start=core.Month;
            bool film=FilmOption("-film",0)>0;
            site=demo.FindSiteForCity(id);
            Check(site?.City!=null && site.Scale>0,"missing seat "+id);
            var seat=site.City;
            if(film && resume==0)
            {
                // Start on the next local noon. Subsequent samples are separated
                // by whole months; the season and sun still follow the calendar.
                double next=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.Simulation.Step((float)(next-Math.Floor(next)+1e-5));
                runner.Frame(app.World.Day);
            }
            double day=app.World.Day;
            Report($"seed={app.World.Seed} start={day:F3} tech={TechnologySystem.IsEnabled} premodern={TechnologySystem.PremodernLocked} months={12*years} id={id}");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            using var csv=new StreamWriter(Path.Combine(Folder,"cities.tsv"));
            using var shots=new StreamWriter(Path.Combine(Folder,"timeline.tsv"));
            using var tech=new StreamWriter(Path.Combine(Folder,"technology.tsv"));
            using var projects=new StreamWriter(Path.Combine(Folder,"research.tsv"));
            using var memory=new StreamWriter(Path.Combine(Folder,"footprint.tsv"));
            projects.WriteLine("month\tculture\tproject\ttier\tprogress\tcost\tsizeFactor\tdiffusionDiscount\tunfundedPoints");
            memory.WriteLine("month\tseconds\tmanagedBytes\tunityAllocatedBytes\tunityReservedBytes");
            tech.WriteLine("month\tculture\tlevel\ttierCap\tcalendarCap\teraLock\ttier\tknown\tbank\tunfunded\tiron\tactive");
            shots.WriteLine("month\tid\tpeople\ttier\tknown\tplan\tbuilt\ttarget\tprogress\torders\tbuildings\tworks\tstreets\tclashes\troadHits\tmaxHeight");
            int lastTier=-1,lastBuilt=-1,lastTarget=-1,lastPhase=-1;
            csv.WriteLine("month\tid\tname\tpeople\tculture\ttier\tknown\tyield\tdemand\tbuilt\tstep\torders\tprogress\twooddue\tstonedue\twood\tstone");
            for(int m=0;m<=12*years;m++)
            {
                if(m>0)
                {
                    // Use the normal world step and the actual player runner. Never
                    // advance to another month while this one is still in progress.
                    app.Simulation.Step(15);app.Simulation.Step(15);
                    for(int k=0;core.Month<start+m || EmpireSimulation.InMonth(core);k++)
                    {
                        Check(k<200,"runner did not settle "+m);
                        FrameClock.Advance(1f/60);
                        runner.Frame(app.World.Day);
                    }
                    Check(core.Month==start+m,"skipped calendar month");
                    demo.SettleSurveyMonth();
                }
                if(film)
                {
                    site=demo.FindSiteForCity(id);
                    Check(site?.City==seat && seat.Alive && CityMapLayer.PreviewEra<0,"lost original seat at "+m);
                    var bill=demo.SurveyTown(id).UpgradeSchedule;
                    var culture=TechnologySystem.GetCultureOf(seat);
                    int tier=TechnologySystem.GetEraTier(culture);
                    bool change=tier!=lastTier || lastBuilt!=bill.Built.Era || lastTarget!=bill.Target.Era;
                    bool building=bill.Built.Era!=bill.Target.Era && bill.Phase!=lastPhase;
                    if(change || building || m<=240 && m%6==0 || m%60==0 || m==years*12)
                    {
                        await FilmStreets(core.Month,bill,tier,TechnologySystem.GetState(culture).researched_techs.Count,
                            shots,change || m==years*12 || m==240);
                        lastTier=tier;lastBuilt=bill.Built.Era;lastTarget=bill.Target.Era;lastPhase=bill.Phase;
                    }
                }
                if(m==0 || m%12==0)
                {
                    var seen=new System.Collections.Generic.HashSet<string>();
                    foreach(var s in demo.ChartSites)
                    {
                        if(s.Village || s.City==null || !s.City.Alive)continue;
                        var u=demo.SurveyTown(s.Key)?.UpgradeSchedule;
                        var culture=TechnologySystem.GetCultureOf(s.City);
                        var research=TechnologySystem.GetState(culture);
                        var a=TechnologySystem.GetEraTier(culture);
                        // Read existing targets only. GetResearchTargets runs the
                        // AI and would alter the state that we want to observe.
                        if(seen.Add(culture))
                        {
                            tech.WriteLine(FormattableString.Invariant($"{core.Month}\t{culture}\t{TechnologySystem.GetCultureLevel(culture)}\t{TechnologySystem.GetMaxTierForCulture(culture)}\t{TechnologySystem.CalendarMaxTier()}\t{TechnologySystem.EraLockTier}\t{a}\t{research.researched_techs.Count}\t{research.research_bank:F2}\t{research.last_unfunded:F2}\t{TechnologySystem.HasMaterial(culture,"iron")}\t{string.Join(",",research.current_techs)}"));
                            foreach(var project in research.current_techs)
                                if(TechnologySystem.TryGetTech(project,out var node))
                                    projects.WriteLine(FormattableString.Invariant($"{core.Month}\t{culture}\t{project}\t{node.tier}\t{TechnologySystem.GetProgress(culture,project):F2}\t{TechnologySystem.GetCost(culture,node):F2}\t{TechnologySystem.GetSizeCostFactor(culture):F3}\t{TechnologySystem.GetDiffusionDiscount(culture,project):F3}\t{research.last_unfunded:F2}"));
                        }
                        var stock=demo.StockpileFor(s);
                        csv.WriteLine(FormattableString.Invariant($"{core.Month}\t{s.Key}\t{s.Name}\t{s.Population}\t{culture}\t{a}\t{research.researched_techs.Count}\t{research.last_yearly_points:F2}\t{CityViewBuilder.EraOf(s)}\t{u?.Built.Era}\t{u?.Built.Step}\t{u?.Completed}\t{u?.Progress:F3}\t{u?.Timber}\t{u?.Stone}\t{stock.Wood}\t{stock.Stone}"));
                    }
                    csv.Flush();
                    tech.Flush();
                    projects.Flush();
                    // Do not force a collection during the timed simulation.
                    memory.WriteLine(FormattableString.Invariant($"{core.Month}\t{watch.Elapsed.TotalSeconds:F3}\t{GC.GetTotalMemory(false)}\t{UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()}\t{UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong()}"));
                    memory.Flush();
                    if(m%120==0 || m<37)
                    {
                        var target=demo.FindSiteForCity(id);
                        var top=demo.ChartSites.Where(s=>!s.Village).OrderByDescending(s=>s.Population).FirstOrDefault();
                        Report($"m={m} seat={target?.Name} population={target?.Population} built={demo.SurveyTown(id)?.UpgradeSchedule?.Built.Era} largest={top?.Name}/{top?.Population} cities={core.Cities.Count} seconds={watch.Elapsed.TotalSeconds:F2}");
                    }
                    await Frames(1);
                }
            }
            Check(ReferenceEquals(driver.Runner,runner) && core.Month==start+years*12,"incomplete monthly series");
            if(FilmOption("-requireAutosave",0)!=0)
            {
                await Frames(4);
                string[] saves=Directory.GetDirectories(FlatWorldApp.ProbeSaveDirectory,"auto_*");
                Check(saves.Length==Math.Min(3,years/10),"wrong autosave count "+saves.Length);
                foreach(string dir in saves)
                {
                    var file=new FileInfo(Path.Combine(dir,"core.ecs"));
                    Check(file.Exists && file.Length>0 && File.Exists(Path.Combine(dir,"world.orbis")),"incomplete save "+dir);
                    Report($"AUTOSAVE {Path.GetFileName(dir)} size={file.Length}");
                }
            }
        }

        static async Task FilmStreets(int month,CityUpgradeSchedule bill,int tier,int known,StreamWriter shots,bool detail)
        {
            float scale=(float)(2*Math.PI/app.World.Width/site.Scale);
            int key=site.Key;
            Report($"FILM m={month} pop={site.Population} tier={tier} work={bill.Built.Era}->{bill.Target.Era} phase={bill.Phase}");
            await CentreOn(site.Location,scale*2.4f);
            bool Ready()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Paved &&
                demo.Streets.StreetsOpaque && demo.Streets.HousesDrawn>0 && demo.SeeingPaidPlan(key);
            await Wait(Ready,"published streets at "+month,90);
            await Frames(16);
            await Wait(Ready,"stable survey at "+month,90);
            var plan=demo.Streets.Plan;
            var g=plan.City.Graph;
            var buildings=plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Footprint?.Length>=3)
                .OrderBy(b=>b.Footprint.Min(p=>p.X)).ToArray();
            int clashes=0,roadHits=0;
            for(int i=0;i<buildings.Length;i++)
            {
                var b=buildings[i];var fp=b.Footprint;
                if(CityLayout.OnRoad(g,fp,-.02))roadHits++;
                double edge=fp.Max(p=>p.X);
                for(int j=i+1;j<buildings.Length;j++)
                {
                    var other=buildings[j];
                    if(other.Footprint.Min(p=>p.X)>edge)break;
                    if(Math.Abs(b.Centre.Y-other.Centre.Y)>b.Depth+b.Width+other.Depth+other.Width)continue;
                    if(CityGeometry.ConvexOverlap(fp,other.Footprint,.02))clashes++;
                }
            }
            Shot($"month-{month:D5}");
            int roads=g.Edges.Count(e=>e.Alive);
            int works=buildings.Count(b=>b.Construction>0);
            shots.WriteLine(FormattableString.Invariant($"{month}\t{key}\t{site.Population}\t{tier}\t{known}\t{plan.Era}\t{bill.Built.Era}\t{bill.Target.Era}\t{bill.Progress:F3}\t{bill.Completed}\t{buildings.Length}\t{works}\t{roads}\t{clashes}\t{roadHits}\t{buildings.Max(b=>b.Storeys)}"));
            shots.Flush();
            if(detail)
            {
                await CentreOn(site.Location,scale*6.5f);
                await Wait(Ready,"street detail",90);
                await Frames(30);
                Shot($"detail-{month:D5}");
                await CentreOn(site.Location,scale*(plan.Era<=1?.98f:.45f));
                await Frames(32);
                Shot($"map-{month:D5}");
            }
        }
    }
}
#endif
