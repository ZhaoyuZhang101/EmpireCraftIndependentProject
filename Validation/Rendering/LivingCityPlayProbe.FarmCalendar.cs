#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        internal FarmSheet ObservedFields(int key)=>entries.TryGetValue(key,out var e)?e.ShownFields:null;
    }
    public sealed partial class FlatWorldApp
    {
        internal string FieldCheckpoint(string directory)
        {
            Directory.CreateDirectory(directory);
            var path=NewSlotPath(directory,false);
            string issue=WriteSlot("开垦验证",false,path);
            if(issue!=null)throw new InvalidOperationException(issue);
            LoadFieldSlot(path);
            return path;
        }
        internal void LoadFieldSlot(string path)
        {
            var saved=new Slot{dir=path,meta=JsonUtility.FromJson<SlotMeta>(File.ReadAllText(Path.Combine(path,"meta.json")))};
            if(!saved.meta.core)throw new InvalidDataException("no campaign data");
            LoadSlot(saved);
        }
    }
    public static partial class LivingCityPlayProbe
    {
        static async Task RestoreCampaign(string path,bool expectVillage=true)
        {
            Check(!string.IsNullOrEmpty(path) && Directory.Exists(path),"missing campaign fixture");
            var previous=app.World;
            app.SetFieldSaveTestPause(true);
            app.LoadFieldSlot(path);
            await Wait(()=>!app.Busy && app.World!=previous,"disk settlement load",200);
            await Wait(()=>(demo=app.GetComponentsInChildren<TownCivilizationDemo>()
                .FirstOrDefault(d=>d.Empire?.Map==app.World))!=null && demo.MayVisitCity && (!expectVillage || demo.FindSiteForRural(11)!=null),
                "registering rural sites",100);
            nav=app.Navigation;
            cam=Camera.main;
            app.SetFieldSaveTestPause(true);
            Report($"LOADED campaign day={app.CalendarDay:F5} width={app.World.Width} slot={Path.GetFileName(path)}");
        }

        static void CheckFarmBanks()
        {
            var town=new TownSettlement("农道桥面",Vector2.zero,true,true,41);
            var surface=new CityLayout();
            CityBridge Deck(StreetClass cls)
            {
                var graph=new CityStreetGraph{Water=(x,y)=>Math.Abs(x)<2};
                graph.InsertBridge(new CityPoint(-14,0),new CityPoint(14,0),cls,4);
                return CityBridgeSurvey.Build(graph,4).Single();
            }
            var rail=Deck(StreetClass.Rail);
            var street=Deck(StreetClass.Street);
            var a=new Vector2(-6,0);
            var b=new Vector2(6,0);
            foreach(var kind in new[]{UrbanTerrainKind.River,UrbanTerrainKind.SeaWater,UrbanTerrainKind.SteepSlope})
            {
                town.TerrainProbeOverride=point=>Math.Abs(point.x)<2?kind:UrbanTerrainKind.DryFlat;
                surface.Bridges.Clear();
                Check(!town.IsUrbanDrySegment(a,b) && !town.IsPassableUrbanSegment(a,b,surface),"unguarded farm crossing "+kind);
                surface.Bridges.Add(rail);
                Check(!town.IsPassableUrbanSegment(a,b,surface),"walking on rail deck "+kind);
                surface.Bridges.Add(street);
                Check(!town.IsUrbanDrySegment(a,b) && town.IsPassableUrbanSegment(a,b,surface)==(kind!=UrbanTerrainKind.SteepSlope) &&
                    !town.IsPassableUrbanSegment(a+Vector2.up*20,b+Vector2.up*20,surface),"farm deck limits "+kind);
            }
            Report("BANKS river, sea, cliff, no deck, rail-only, real street deck, off-axis passed");
        }

        // This pass never advances an order directly. It changes dates through
        // the production calendar and follows the real town, worker and slot.
        static async Task FarmCampaign(TownSite village)
        {
            CheckFarmBanks();
            int key=village.Key;
            var town=demo.DevelopmentAt(key);
            await Wait(()=>town.Cropland!=null && town.FieldHands>0,"village jobs",85);
            var farm=town.Cropland;
            var warehouse=demo.StockpileFor(village);
            double normal=FlatWorldApp.CalendarSecondsPerDay;
            float scale=Mathf.PI*2/app.World.Width/village.Scale;
            int before=warehouse.Wood;
            var original=app.World;
            var market=village.Rural.market_road;
            Check(market!=null && market.steps>0 && market.Matches(village.Rural.seed),"village market was never registered");
            // Start the first measured shift at 08:38 local. The new provincial
            // layout can put a long walk before the first tree, even past dusk.
            app.World.Day-=.14;
            town.DevelopmentDay=app.CalendarDay;
            void Advance(double days)
            {
                var world=app.World;
                world.Day+=days;
                world.Cyclones.AdvanceTo(world,world.Day);
            }
            Advance(0);
            await Frames(42);
            double start=app.CalendarDay;
            Check(farm.Plots.Count>=3 && farm.Plots.Any(p=>!p.Cleared),"field orders missing");
            await CentreOn(village.Location,scale*.95f);
            await Wait(()=>!demo.InStreets && demo.CityMaps.HasNear(key),"paper",45);
            Check(demo.CityMaps.ObservedFields(key)==null,"map invented a crop");
            await Frames(15);
            Shot("map-orders");
            FarmPlot clearing=null;
            for(int i=0;i<160 && clearing==null && warehouse.Wood==before;i++)
            {
                Advance(1.25/normal);
                await Wait(()=>town.DevelopmentDay>=app.CalendarDay-.00001,"offscreen",20);
                clearing=farm.Plots.FirstOrDefault(p=>p.Phase is FarmPhase.Felling or FarmPhase.Picking);
            }
            Report("OFFSCREEN "+string.Join(",",farm.Plots.Where(p=>p.Worker>=0).Select(p=>$"{p.Worker} {p.Phase} {p.Elapsed:F3}/{p.Duration:F3}")));
            Check(warehouse.Wood==before && clearing!=null && !demo.InStreets,"offscreen felling");
            demo.VisitFarm(village,true);
            await Wait(()=>demo.InStreets && demo.Streets.Frame.PixelsPerMetre>39 && demo.Streets.HandsDrawn>0,"visit active field",45);
            await Frames(16);
            Shot("visit-worker");
            var view=demo.Streets;
            int who=clearing.Worker;
            var hand=view.InspectHands[who];
            Check(hand?.Person.Drawn==true && hand.Plot==clearing,"wrong worker");
            var person=hand.Person;
            string name=person.Name;
            var identity=person.Person;
            double time=clearing.Elapsed;
            await Frames(10);
            Check(clearing.Elapsed==time,"paused village clock ran");
            await OnCityPanel(async (root,save)=>
            {
                var at=view.Frame.Screen((person.Feet+person.Head)*.5f);
                Check(demo.Pick(at) && demo.Inspected==identity,"selection missed");
                await Frames(40);
                Check(demo.TryReadPerson(out var info) && info.Name==name && info.Role=="农人","farmer card");
                save("worker-card");
                demo.ClosePerson();
            });
            int steps=0;
            double cutStart=app.CalendarDay, remaining=clearing.Duration-clearing.Elapsed
                +(clearing.Phase==FarmPhase.Picking ? 12d : 0d)+4.5d;
            bool grubbed=false;
            // Budget one winter night in wall-clock time, but no free work.
            // Keep observing the same paid order at the original 0.2 s cadence.
            while(clearing.Phase!=FarmPhase.Returning && app.CalendarDay-cutStart<1.25 &&
                TownSettlement.DaylightDays(cutStart,app.CalendarDay,village.Location.Longitude,village.Location.Latitude)*normal < remaining+2)
            {
                steps++;
                Advance(.2/normal);
                await Frames(2);
                grubbed|=clearing.Phase==FarmPhase.Grubbing && clearing.Cargo.Wood>0;
                Check(warehouse.Wood==before,"wood credited while clearing");
            }
            Report($"CUT phase={clearing.Phase} cargo={clearing.Cargo.Wood} store={before}/{warehouse.Wood} actor={clearing.Worker} elapsed={clearing.Elapsed:F2} time={app.CalendarDay:F5} night={town.IsNight} same={town.Cropland==farm} steps={steps}");
            Check(grubbed && clearing.Phase==FarmPhase.Returning && clearing.Cargo.Wood>0 && warehouse.Wood==before,"cut incomplete or credited before depot");
            int load=clearing.Cargo.Wood;
            var plotId=clearing.Key;
            await Frames(8);
            var leg=demo.Streets.InspectHands[who].Route;
            Check(leg?.Length>0,"no field route");
            var access=demo.CityMaps.Access(key);
            int blocked=0;
            for(int k=1;k<leg.Points.Length;k++)
            {
                var a=leg.Points[k-1];var b=leg.Points[k];
                bool conflict=access.Parcels.Blocked(new CityPoint(a.x,a.y),new CityPoint(b.x,b.y),.23);
                int n=Math.Max(1,Mathf.CeilToInt((b-a).magnitude/.47f));
                int coarse=0,wet=0,high=0,span=0;
                for(int step=0;step<=n;step++)
                {
                    var at=Vector2.Lerp(a,b,step/(float)n);
                    if(town.SampleUrbanTerrain(at)!=UrbanTerrainKind.DryFlat)coarse++;
                    var kind=town.SurveyTerrain(at,true);
                    if(kind==UrbanTerrainKind.DryFlat)continue;
                    if(kind==UrbanTerrainKind.SteepSlope){high++;continue;}
                    if(view.Plan.Layout.BridgeHeight(new CityPoint(at.x,at.y))>0)span++;else wet++;
                }
                Report($"HAUL {k} {a:F2}->{b:F2} parcel={conflict} coarse={coarse} wet={wet} slope={high} deck={span}");
                if(conflict || !town.IsUrbanDrySegment(a,b) || wet>0 || high>0)blocked++;
            }
            Report($"ROUTE A* length={leg.Length:F2} points={leg.Points.Length} obstructions={blocked}");
            Check(blocked==0,"hauling through building or water");
            var elapsed=clearing.Elapsed;
            string check=app.FieldCheckpoint(Path.Combine(Folder,"slot"));
            await Wait(()=>!app.Busy && app.World!=original && app.World.TownWork.ContainsKey(key),"slot reload",200);
            await Wait(()=>(demo=app.GetComponentsInChildren<TownCivilizationDemo>().FirstOrDefault(d=>d.Empire?.Map==app.World))!=null &&
                demo.FindSiteForRural(-key)!=null,"restore demo",100);
            nav=app.Navigation;cam=Camera.main;
            app.SetFieldSaveTestPause(true);
            town=demo.DevelopmentAt(key);
            site=village=town.Site;
            farm=town.Cropland;
            var recorded=site.Rural.market_road;
            Check(recorded!=null && recorded.Matches(site.Rural.seed) && recorded.first==market.first &&
                recorded.second==market.second && recorded.steps==market.steps,"market bearings changed on reload");
            Report($"MARKET route={recorded.first:F5}/{recorded.second:F5} steps={recorded.steps}");
            clearing=farm?.Find(plotId);
            warehouse=demo.StockpileFor(site);
            Report($"DISK {check} farm={farm?.Plots.Count} order={clearing?.Phase} cargo={clearing?.Cargo.Wood} elapsed={elapsed:F3}/{clearing?.Elapsed:F3} wood={before}/{warehouse.Wood} resident={town.FarmResident(who)?.Name}");
            Check(clearing?.Phase==FarmPhase.Returning && clearing.Cargo.Wood==load && Math.Abs(clearing.Elapsed-elapsed)<.002 &&
                town.FarmResident(who)?.Name==name && warehouse.Wood==before,"load changed worker or credited cargo");
            Report($"RESIDENTS {site.Population} site={site.Key} role={site.RuralStage} terrain={town.NeighborRevision}");
            Report("LOAD_ACTORS "+string.Join(", ",farm.Plots.Where(p=>p.Worker>=0).Select(p=>$"{p.Worker} {p.Phase} {p.Elapsed:F3}/{p.Duration:F3}"))+$" ready={demo.MayVisitCity} night={town.IsNight}");
            await Wait(()=>demo.MayVisitCity,"wait for street input",25);
            demo.VisitFarm(site,true);
            await Frames(90);
            Report($"LOADED streets={demo.InStreets} site={demo.Streets?.Site?.Key} ppt={nav.PixelsPerTile} worker={demo.Streets?.HandsDrawn} loc={site.LocalMetres(nav.ChartCentre)}");
            Shot("loaded-visit");
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Frame.PixelsPerMetre>39 &&
                demo.Streets.HandsDrawn>0,"loaded village",45);
            // The visit button prioritises someone actually felling a tree.
            // Find the returning worker by their saved identity on that same street.
            var route=demo.Streets.InspectHands[who]?.Route;
            Check(route?.Length>0,"loaded route");
            var feet=route.Sample(1-(float)clearing.Fraction,out _);
            await CentreOn(site.Offset(feet),scale*46);
            await Wait(()=>demo.Streets.InspectHands[who]?.Person.Drawn==true &&
                demo.Streets.InspectHands[who]?.Person.Name==name,"loaded carrier",20);
            await Frames(12);
            Shot("after-load");
            // Move forward from dusk, then test a second night slice.
            Advance(FlatSolarClock.Phase(.64-(app.CalendarDay-start)));
            await Frames(32);
            Check(town.IsNight && demo.Streets.HandsDrawn==0,"night labour");
            string State()=>string.Join(";",town.Cropland.Plots.Select(p=>$"{p.Phase}/{p.Elapsed:F5}/{p.Deliveries}"));
            string sleeping=State();
            Advance(.047);
            await Frames(36);
            Check(sleeping==State() && demo.Streets.HandsDrawn==0,"night progress");
            Report("NIGHT stopped with in-transit cargo");
            await CentreOn(site.Location,scale*.82f);
            await Wait(()=>!demo.InStreets && demo.CityMaps.HasNear(key),"back on map",50);
            Advance(.453);
            await Frames(36);
            // A long walk that began in the afternoon can span two sunrises.
            // Give only the remaining measured labour, never a free deposit.
            for(int k=0;k<22 && warehouse.Wood<before+load;k++)
            {
                Advance(.0625);
                await Wait(()=>town.DevelopmentDay>=app.CalendarDay-.00001,"next day progress",20);
            }
            Report($"DELIVERED cargo={load} store={warehouse.Wood-before} elapsed={app.CalendarDay-start:F3} days");
            Check(warehouse.Wood>=before+load,"lost field delivery");
            Advance(51+.14-FlatSolarClock.Phase(app.CalendarDay-start));
            await Wait(()=>town.DevelopmentDay>=app.CalendarDay-.00001,"calendar update",30);
            await Wait(()=>demo.CityMaps.HasNear(key) && demo.CityMaps.ObservedFields(key)!=null &&
                demo.CityMaps.ObservedFields(key)==town.Cropland.Map(town.DevelopmentDay),"stale farm map",60);
            await Frames(16);
            Shot("map-farms");
            var sheet=demo.CityMaps.ObservedFields(key);
            await CentreOn(site.Location,scale*5.2f);
            await Frames(90);
            var now=demo.Streets;
            Report($"FARMS streets={demo.InStreets} site={now?.Site?.Key} ppt={nav.PixelsPerTile} loc={site.LocalMetres(nav.ChartCentre)} pop={now?.Plan?.Population} farms={town.Cropland?.Plots.Count} planned={now?.PlannedParcels} town={town.Cropland?.ReadyCount}/{town.Cropland?.Plots.Count(p=>p.Planted)} plannedSeed={now?.PlantedParcels} hands={town.FieldHands} night={town.IsNight} stock={warehouse.Wood}/{warehouse.Fruit}/{warehouse.Grain}");
            Report("FARMS ORDER "+string.Join(", ",town.Cropland.Plots.Select(p=>$"{p.Key:X} {p.Phase} {p.Sown:F3}")));
            if(now?.Plan!=null)Report("FARMS PLAN "+string.Join(", ",now.Plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field).Select(l=>FarmPlot.KeyOf(l.Outline).ToString("X"))));
            Shot("returned-town");
            await Wait(()=>demo.InStreets && demo.Streets.PlantedParcels>0 && demo.Streets.StreetsOpaque,"return to planted farm",40);
            await Frames(36);
            view=demo.Streets;
            int same=0;
            foreach(var lot in view.Plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field))
            {
                var p=town.Cropland.Find(FarmPlot.KeyOf(lot.Outline));
                Check(p!=null && (sheet.Get(lot)>=FarmCover.Seed)==p.Planted,"map and street disagree");
                same++;
            }
            Shot("working-farms");
            Report($"CAMPAIGN same={same} planted={view.PlantedParcels} ledger={town.Cropland.Plots.Count(p=>p.Planted)} wood={warehouse.Wood-before} fruit={warehouse.Fruit} grain={warehouse.Grain}");
            Check(same==town.Cropland.Plots.Count && view.PlantedParcels==town.Cropland.Plots.Count(p=>p.Planted),"plots in camera");
        }
    }
}
#endif
