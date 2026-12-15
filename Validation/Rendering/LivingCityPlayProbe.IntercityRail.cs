#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal void VerifyPassengerSeats(FlatScrollNavigator nav)
        {
            foreach(var pair in railDrawing)
            {
                var track=pair.Value;
                if(track.Frame!=railFrame)continue;
                if(track.Left?.Station==null && nav.InPassengerWindow(track.A) ||
                    track.Right?.Station==null && nav.InPassengerWindow(track.B))
                    throw new InvalidOperationException($"visible railway ends before a station was published: {pair.Key}");
                if(track.Track.PassengerPortals.Count>=2 && track.Tunnels.Count==0)
                    throw new InvalidOperationException($"underground section has no map ink: {pair.Key}");
            }
        }

        internal IEnumerable<string> PassengerExtents(TownSite focus)
        {
            string Point(PlanetLocation point)
            {
                var p=focus.LocalMetres(point);
                return $"({p.x:F0},{p.y:F0})";
            }
            string Stop(int key)
            {
                var access=StreetMaps.Access(key);
                var town=railSites[key];
                string status=access==null?"not-loaded":access.Station.HasValue?"platform":"no-platform";
                return $"#{key} {town.Name} {status}/{access?.Structures} {Point(town.Location)}";
            }
            foreach(var pair in railDrawing)
            {
                var line=pair.Value;
                if(line.Track==null || line.Frame!=railFrame && pair.Key.Item1!=focus.Key && pair.Key.Item2!=focus.Key)continue;
                if(Math.Min(Separation(line.A,focus.Location),Separation(line.B,focus.Location))>angle*13)continue;
                string mouths=string.Join(" ",line.Track.PassengerPortals.Select(q=>Point(line.Track.At(q.position))));
                yield return $"  TRACK active={line.Frame==railFrame} dry={line.Track.PassengerLandConnected} {Stop(pair.Key.Item1)} to {Stop(pair.Key.Item2)} ends={Point(line.A)}->{Point(line.B)} cells={line.Tiles.Count} covered={line.Track.PassengerUnderpasses} tunnel-ink={line.Tunnels.Count} portals={mouths}";
            }
        }

        internal string PassengerAnchors(IntercityRailRun r, PlanetLocation p)
        {
            if(r.Link==null || !railDrawing.TryGetValue((r.Link.A,r.Link.B),out var entry))return "not projected";
            return $"tiles={r.Link.Tiles.Count} len={entry.Track.TotalLength/angle:F4} A={Separation(entry.A,railSites[r.Link.A].Location)/angle:F3} B={Separation(entry.B,railSites[r.Link.B].Location)/angle:F3} vehicle=({p.Longitude:F6},{p.Latitude:F6})";
        }

        internal bool PassengerCameraHit(Camera viewer,int a,int b,out IntercityRailRun observed,
            out Vector2 screen,out PlanetLocation location,IntercityRailRun? follow=null)
        {
            observed=default;screen=default;location=default;
            float best=float.MaxValue;
            foreach(var hit in trainHits)
            {
                // A pair of expresses or two adjacent coaches can straddle the
                // camera centre. Compare the same locomotive at both instants.
                if(hit.Run.Link.A!=a || hit.Run.Link.B!=b || hit.Stop>=0 || hit.Coach!=0)continue;
                if(follow.HasValue && (hit.Run.From!=follow.Value.From ||
                    hit.Run.DepartureDay!=follow.Value.DepartureDay))continue;
                var p=viewer.WorldToScreenPoint(hit.Centre);
                if(p.z<=0 || !viewer.pixelRect.Contains(p))continue;
                var q=new Vector2(p.x,p.y);
                float d=(q-viewer.pixelRect.center).sqrMagnitude;
                if(d>=best)continue;
                best=d;screen=q;location=hit.Location;observed=hit.Run;
            }
            return observed.Link!=null;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void VerifyPlatformWalks()
        {
            int sampled=0,threshold=0;
            foreach(bool modern in new[]{true,false})
            foreach(bool boarding in new[]{true,false})
            for(int tick=0;tick<=420;tick++)
            {
                float elapsed=tick/60f;
                for(int i=0;i<(modern?7:4);i++)
                {
                    var walk=new CityStreetRail.PlatformWalk(modern,boarding,i,elapsed);
                    if(!walk.Visible)continue;
                    sampled++;
                    if(walk.Feet.x> -1.89f)
                    {
                        threshold++;
                        Check(Mathf.Abs(Mathf.Abs(walk.Feet.z)-CityStreetRail.DoorOffset)<.001f &&
                            (modern || walk.Feet.z<0) && walk.Exposure==0 && elapsed>=1 && elapsed<=6,
                            "passenger missed the open door, boarded a locomotive or crossed with an open umbrella");
                    }
                    for(int j=0;j<i;j++)
                    {
                        var other=new CityStreetRail.PlatformWalk(modern,boarding,j,elapsed);
                        if(other.Visible)Check((walk.Feet-other.Feet).sqrMagnitude>.57f,
                            "passenger queues overlap");
                    }
                }
            }
            Check(threshold>100,"no passenger crossed the boarding threshold");
            Report($"PLATFORM WALKS steam/electric, boarding/alighting, samples={sampled}, threshold={threshold}");
        }

        static async Task CheckIntercityRail()
        {
            app.SetFieldSaveTestPause(true);
            VerifyPlatformWalks();
            var world=demo.Empire;
            var roads=demo.Roads;
            CityMapLayer.PreviewEra=5;
            bool Ready()=>RegionalPassengerService.Query(world,out _);
            await Wait(Ready,"continental passenger survey",120);
            RegionalPassengerService.Query(world,out var book);
            var border=book.Links.Where(x=>x.International).OrderByDescending(x=>x.Kilometres).ToList();
            Report($"RAIL actual-cities={world.Cities.Count} serving={book.Stations.Count} hubs={book.Stations.Count(s=>s.Hub)} sections={book.Links.Count} cross-border={border.Count} map={world.Map.Width}");
            Check(book.Links.Count>0 && border.Count>0,"no international passenger link in this campaign");
            var board=new List<IntercityRailRun>();
            void Seek(double day) => app.World.Day+=day-app.CalendarDay;
            bool captured=false;
            foreach(var line in border.Take(6))
            {
                var a=demo.FindSiteForCity(line.A);
                var b=demo.FindSiteForCity(line.B);
                if(a==null || b==null || a.Scale<=0 || b.Scale<=0)continue;
                var run=book.Journey(line.A,line.B,app.CalendarDay)?.Legs[0]??default;
                if(run.Link!=line)
                {
                    book.Departures(line.A,app.CalendarDay,board,80);
                    run=board.FirstOrDefault(s=>s.Link==line);
                }
                if(run.Link==null)continue;
                foreach(float fraction in new[]{.5f,.32f,.72f})
                {
                    Seek(run.DepartureDay+fraction*(run.ArrivalDay-run.DepartureDay));
                    int tile=line.Tiles[(int)Math.Round((line.Tiles.Count-1)*fraction)];
                    var focus=PlanetCoordinateSystem.FromMapUV((tile%world.Map.Width+.5)/world.Map.Width,
                        (tile/world.Map.Width+.5)/world.Map.Height);
                    // The 512-wide globe reaches its flat regional transport
                    // mode at ~65px/tile in the 1600x900 acceptance camera.
                    await CentreOn(focus,Mathf.Max(78,nav.ReturnPixelsPerTile*1.1f));
                    await Wait(()=>roads.PassengerNetwork!=null,"map render after survey",75);
                    await Wait(()=>roads.RegionalRailways>0,"map after timetable resurvey",105);
                    await Frames(28);
                    Report($"CORRIDOR {a.Name}#{a.Key} to {b.Name}#{b.Key}, {line.Kilometres:F1}km, {line.DailyPairs} pairs; projected={roads.RegionalRailways} trains={roads.RegionalTrains} stopped={roads.StoppedTrains} covered={roads.CoveredRailSpans} detours={roads.RailDetours} day={nav.PassengerDay:F6} regional={demo.RegionVisible} zoom={nav.PixelsPerTile:F1}/{nav.CityMetresPerTile:F1}");
                    if(!roads.PassengerCameraHit(cam,line.A,line.B,out var observed,out var pick,out var here,run))
                    {
                        if(fraction==.5f)Shot("rail-find-"+line.A+"-"+line.B);
                        continue;
                    }
                    Check(roads.TryInspectRoadEntity(cam,pick,out var text) && text.Contains("国际客运") &&
                        text.Contains(RegionalPassengerService.Number(observed)),"cannot inspect a real train");
                    Report("TRAIN "+text);
                    var samples=new double[72];
                    for(int k=0;k<samples.Length;k++){await Frames(1);samples[k]=roads.PassengerFrameMs;}
                    Array.Sort(samples);
                    Report($"Passenger CPU only warm median={samples[36]:F3}ms, P95={samples[68]:F3}ms, max={samples.Last():F3}ms");
                    if(!roads.PassengerCameraHit(cam,line.A,line.B,out observed,out pick,out here,run))
                    {
                        Report($"AFTER SURVEY day={nav.PassengerDay:F6} published={roads.PassengerNetwork!=null} routes={roads.RegionalRailways} trains={roads.RegionalTrains}, stops={roads.StoppedTrains} masked={roads.CoveredRailSpans}");
                        Shot("rail-replanning");
                        continue;
                    }
                    Report("ANCHOR " + roads.PassengerAnchors(observed,here));
                    Shot("rail-international");
                    double frozen=nav.PassengerDay;
                    await Frames(10);
                    bool same=roads.PassengerCameraHit(cam,line.A,line.B,out var paused,out _,out var held,observed);
                    Report("HELD "+roads.PassengerAnchors(paused,held));
                    Report($"PAUSED visible={same} dt={nav.PassengerDay-frozen:E3} progress={paused.Progress-observed.Progress:E3} displacement={TownRoadNetwork.Separation(here,held):E4} pos={pick.x:F1}/{pick.y:F1} framePPM={nav.PixelsPerTile/Mathf.Max(1,nav.CityMetresPerTile):F3}");
                    Check(same && paused.DepartureDay==observed.DepartureDay && Math.Abs(paused.Progress-observed.Progress)<1e-5f &&
                        TownRoadNetwork.Separation(here,held)<2e-6,"calendar pause did not hold the same train in place");
                    Seek(nav.PassengerDay+.043*(observed.ArrivalDay-observed.DepartureDay));
                    await Frames(12);
                    Check(roads.PassengerCameraHit(cam,line.A,line.B,out var later,out _,out var moved,observed) &&
                        later.Progress>observed.Progress && TownRoadNetwork.Separation(here,moved)>1e-5,
                        "regional train did not follow the calendar");
                    Shot("rail-international-later");
                    Report($"CALENDAR {observed.Progress:F4} -> {later.Progress:F4}, displacement={TownRoadNetwork.Separation(here,moved)*6371:F2}km");
                    captured=true;
                    break;
                }
                if(captured)break;
            }
            Check(captured,"could not observe a projected international train");
            await IntercityDistrictMap();
            await IntercityDirectory();
            await IntercityPlatform();
            CityMapLayer.PreviewEra=-1;
            await Frames(12);
            Check(roads.RegionalTrains==0 && roads.RegionalRailways==0 && !demo.Streets.MainlineDwell,
                "future rail leaked into the actual opening era");
            Report("LIVE early campaign has no future infrastructure");
        }

        static async Task IntercityDistrictMap()
        {
            var world=demo.Empire;
            var roads=demo.Roads;
            int Wet(int tile)
            {
                int n=0;
                int u=tile%world.Map.Width,v=tile/world.Map.Width;
                for(int y=Math.Max(0,v-7);y<=Math.Min(v+7,world.Map.Height-1);y++)
                for(int x=u-7;x<=u+7;x++)
                    if(world.Map.Water[world.Map.Index((x+world.Map.Width)%world.Map.Width,y)]!=WaterKind.Land)n++;
                return n;
            }
            await Wait(()=>RegionalPassengerService.Query(world,out _),"map of coastal stops",95);
            RegionalPassengerService.Query(world,out var network);
            int shots=0;
            foreach(var station in network.Stations.OrderByDescending(n=>Wet(n.Tile)).Take(4)
                        .Concat(network.Stations.OrderByDescending(n=>n.Degree).Take(3)))
            {
                int key=station.CityId;
                site=demo.FindSiteForCity(key);
                if(site==null || site.Scale<=0)continue;
                double target=.5-site.Location.Longitude/PlanetCoordinateSystem.Tau;
                app.World.Day+=target+Math.Ceiling(app.CalendarDay-target)-app.CalendarDay;
                float unit=Mathf.PI*2/world.Map.Width/site.Scale;
                await CentreOn(site.Location,Mathf.Max(71,unit*.93f));
                bool Pending(int id)
                {
                    var stop=demo.FindSiteForCity(id);
                    return stop!=null && nav.InPassengerWindow(stop.Location) && demo.CityMaps?.Access(id)?.Era!=5;
                }
                for(int k=0;k<450;k++)
                {
                    await Frames(1);
                    roads.VerifyPassengerSeats(nav);
                    if(demo.CityMaps?.StreetPlan(key)?.Era==5 && !station.Services.Any(s=>Pending(s.Other(key))))break;
                }
                await Frames(20);
                roads.VerifyPassengerSeats(nav);
                var layout=demo.CityMaps?.StreetPlan(key);
                var plan=layout?.City;
                var th=plan?.PassengerTerminal;
                Report($"ISLAND town={key} wet={Wet(station.Tile)} routes={roads.RegionalRailways} masks={roads.CoveredRailSpans} detours={roads.RailDetours} terminal={th!=null} buildings={demo.CityMaps?.Access(key)?.Structures}");
                foreach(string line in roads.PassengerExtents(site))Report(line);
                if(th==null)
                {
                    if(shots==0)Shot("rail-island-diagnostic");
                    continue;
                }
                double d=CityPoint.Distance(th.Stop,plan.Site.Centre);
                int local=layout.Layout.Lots.SelectMany(l=>l.Buildings).Count(b=>CityPoint.Distance(th.Stop,b.Centre)<110);
                Report($"PLOT oldRadius={plan.OldRadius:F1} station radius={d:F1} approach={th.Offset:F1} hall={th.Hall} square={th.Square} neighbours={local}");
                Report($"BUFFER positive={th.PositiveTerminus}/{th.PositiveReach:F1} negative={th.NegativeTerminus}/{th.NegativeReach:F1}");
                if(station.Degree==1)Check(th.PositiveTerminus!=th.NegativeTerminus &&
                    (th.PositiveTerminus?th.PositiveReach:th.NegativeReach)<88,"long unused terminal spur");
                Check(plan.Station.HasValue && CityPoint.Distance(plan.Station.Value,th.Stop)<.001,"station mismatch on raster");
                Check(local>0,"station placed in an uninhabited field");
                Shot("rail-island-"+key);
                if(++shots>=2)break;
            }
            Report($"REGIONAL verified occupied sites={shots}");
            Check(shots>=2,"could not observe two different coastal station districts");
        }

        static async Task IntercityDirectory()
        {
            await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"station directory",95);
            RegionalPassengerService.Query(demo.Empire,out var network);
            var world=demo.Empire;
            IntercityRailJourney itinerary=null;
            foreach(var a in network.Stations.OrderBy(s=>s.CityId==68?0:1))
            {
                foreach(var b in network.Stations)
                {
                    if(a.RealmId==b.RealmId || a.Services.Any(x=>x.Other(a.CityId)==b.CityId))continue;
                    var candidate=network.Journey(a.CityId,b.CityId,app.CalendarDay);
                    if(candidate?.Transfers<1 || candidate==null)continue;
                    itinerary=candidate;
                    break;
                }
                if(itinerary!=null)break;
            }
            Check(itinerary!=null,"no route with both a border crossing and a transfer");
            site=demo.FindSiteForCity(itinerary.Legs[0].From);
            int destination=itinerary.Legs.Last().To;
            await CentreOn(site.Location,Mathf.PI*2/world.Map.Width/site.Scale*5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                demo.Streets.Plan.Era==5,"open transport district "+site.Key,95);
            var doc=app.GetComponentInChildren<UIDocument>();
            var panel=doc.panelSettings;
            var old=panel.targetTexture;
            bool clears=panel.clearColor;
            var oldColor=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                panel.targetTexture=target;panel.clearColor=true;panel.colorClearValue=Color.clear;
                demo.OpenCityWindow(site,1);
                await Frames(32);
                var ui=doc.rootVisualElement;
                var field=ui.Q<DropdownField>("townRailDestination");
                Report($"BOARD site={site.Key}, shown={demo.CityWindowSite?.Key} visible={demo.RegionVisible} field={field!=null} choices={field?.choices.Count} title={ui.Q<Label>("townRailTitle")?.text}");
                if(field!=null && field.choices.Count==0)
                    await Wait(()=>field.choices.Count>0,"route directory resurvey",105);
                Check(field!=null && field.choices.Count>0,"missing rail destination selector");
                int choice=field.choices.FindIndex(s=>s.EndsWith($"[{destination+1:00}]"));
                Check(choice>=0,"destination not reachable in directory");
                field.index=choice;
                await Frames(18);
                var journey=ui.Q<Label>("townRailJourney");
                Check(journey.text.Contains("换乘") && journey.text.Contains(world.Cities[destination].Name),
                    "transfer board did not resolve the selected destination");
                var scroll=journey.GetFirstAncestorOfType<ScrollView>();
                scroll?.ScrollTo(journey);
                await Frames(8);
                Report("DIRECTORY "+ui.Q<Label>("townRailTitle").text+" | "+journey.text.Replace("\n"," | "));
                FlatPlayViewCapture.SavePng(Path.Combine(Folder,"rail-connections.png"),cam,target);
            }
            finally
            {
                demo.CloseCityWindow();panel.targetTexture=old;
                panel.colorClearValue=oldColor;panel.clearColor=clears;
                target.Release();UnityEngine.Object.Destroy(target);
            }
        }

        static async Task IntercityPlatform()
        {
            var world=demo.Empire;
            var next=new List<IntercityRailRun>();
            await Wait(()=>RegionalPassengerService.Query(world,out _),"station timetable",95);
            RegionalPassengerService.Query(world,out var book);
            var order=new[]{68,12,16,53};
            foreach(var key in order.Concat(book.Stations.OrderByDescending(s=>s.Degree).Select(s=>s.CityId)).Distinct().Take(12))
            {
                if(!book.TryStation(key,out var station))continue;
                site=demo.FindSiteForCity(key);
                if(site==null || site.Scale<=0)continue;
                float unit=Mathf.PI*2/world.Map.Width/site.Scale;
                await CentreOn(site.Location,unit*3.6f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.Era==5,"open railway city "+key,75);
                var layer=demo.Streets;
                if(!layer.ServingRail){Report("No dry platform "+key);continue;}
                var train=layer.Railway;
                var exact=train.Point(train.Platform);
                var platform=layer.Plan.City.PassengerTerminal;
                var graph=layer.Plan.City.Graph;
                foreach(int sign in new[]{-1,1})
                {
                    if(!((sign<0)?train.WestBuffer:train.EastBuffer))continue;
                    var end=train.Point((sign<0?train.West:train.East)+sign*(CityStreetRail.HalfTrain+1));
                    var p=new CityPoint(end.x,end.y);
                    var clearance=graph.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).
                        Min(e=>CityGeometry.SegmentDistance(p,graph.PA(e),graph.PB(e),out _)-graph.PavedHalfWidth(e.Class));
                    Report($"TERMINUS city={key} side={sign} block to sidewalk={clearance:F2}m");
                    Check(clearance>1.18,"stop block overlaps a pedestrian or traffic lane");
                }
                double error=platform==null?double.MaxValue:CityPoint.Distance(platform.Stop,new CityPoint(exact.x,exact.y));
                Report($"COHERENCE town={key} hall={train.Hall} square={train.Square} error={error:F5}m");
                Check(error<.01,"street station differs from the 2D train stop");
                var stop=site.Offset(exact);
                await CentreOn(stop,unit*19);
                await Frames(18);
                if(!demo.InStreets || !layer.ServingRail || layer.Site.Key!=key)continue;
                await Wait(()=>RegionalPassengerService.Query(world,out _),"station after zoom",90);
                RegionalPassengerService.Query(world,out book);
                book.Departures(key,app.CalendarDay,next,36);
                foreach(var service in next)
                {
                    double day=service.DepartureDay-2.5/1440;
                    double local=day+station.LocalOffset/1440d;
                    local-=Math.Floor(local);
                    if(local<.26 || local>.76 || !book.CallAt(key,day,out var call) || call.Alighting ||
                        call.Run.DepartureDay!=service.DepartureDay || call.Run.To!=service.To ||
                        book.CallAt(key,service.DepartureDay+1d/1440,out _))continue;
                    app.World.Day+=day-app.CalendarDay;
                    await Frames(30);
                    Report($"PLATFORM {site.Name}#{key} day={app.CalendarDay:F6} citizen clock={layer.Town.GameDay:F6} expected={day:F6}, passenger call={layer.MainlineDwell}, platform open={train.Doors}, pax={train.Passengers}/{service.Passengers}, travellers={layer.InteriorCommuters} cars={layer.CoachesDrawn}");
                    if(!layer.MainlineDwell || layer.InteriorCommuters<=0 || train.Passengers!=service.Passengers)continue;
                    Check(train.Doors && layer.StationVisit.Run.DepartureDay==service.DepartureDay &&
                        layer.CoachesDrawn==2 && train.Centre==train.Platform &&
                        Math.Abs(train.Pause-CityStreetRail.StationDwell*.5f)<.025f,
                        "street platform dwell differs from the city passenger board");
                    Check(train.WestBuffer==train.EastBuffer || train.Side==(train.WestBuffer?1:-1),
                        "a mainline train would depart into a buffer");
                    Shot("rail-boarding");
                    app.World.Day+=service.DepartureDay+1d/1440-app.CalendarDay;
                    await Frames(8);
                    Report($"DEPARTURE world={app.CalendarDay:F7} render={nav.PassengerDay:F7} citizen={layer.Town.GameDay:F7} due={service.DepartureDay:F7} occupied={layer.MainlineDwell} doors={train.Doors}");
                    Check(!layer.MainlineDwell && !train.Doors,"mainline train stayed at the station after departure");
                    return;
                }
            }
            Check(false,"no occupied main-line platform");
        }
    }
}
#endif
