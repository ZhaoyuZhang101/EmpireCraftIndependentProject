using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatScrollNavigator
    {
        // The same calendar instant as the lighting and the map. In particular,
        // the UI speed setting must never be applied again to a train's progress.
        internal double PassengerDay=>currentDay;

        // Use the marker's actual draped position for its hit test. Generic
        // labels have an additional lift that can exceed a pin's entire radius.
        internal bool TryPassengerPin(PlanetLocation location,out Vector3 at,out Vector2 screen)
        {
            screen=default;
            at=default;
            if(!viewCamera || IsGlobe && !TryProjectLocationToScreen(location,out _) ||
                !TryDrapeCityVertex(PlanetCoordinateSystem.SurfaceNormal(location),.0016f*TownReferenceTileAngle,out at))
                return false;
            var point=viewCamera.WorldToScreenPoint(at);
            screen=point;
            return point.z>0 && viewCamera.pixelRect.Contains(screen);
        }

        internal bool InPassengerWindow(PlanetLocation at) => InPassengerWindow(at,out _);
        internal bool InPassengerWindow(PlanetLocation at,out Vector2 screen) =>
            TryProjectLocationToScreen(at,out screen) && viewCamera.pixelRect.Contains(screen);
    }

    internal static class RegionalPassengerService
    {
        // A province uses one projection from street to regional map.
        // Preserve the legacy ribbon dimensions on unprojected scenarios.
        internal const float LegacyRailHalfTiles=.038f;
        internal static float RailScale(WorldData map)=>!TownSiteCatalog.DistrictScale(map)?1:
            (float)(CityStreetGraph.RailHalfWidth*DistrictFootprint.TilesPerMetre(map)/LegacyRailHalfTiles);

        sealed class Entry
        {
            internal int Frame=-1,Era;
            internal bool Ready;
            internal IntercityRailNetwork Book;
        }
        static readonly ConditionalWeakTable<EmpireWorld,Entry> boards=new();

        // A scheduling hint only. Never start a survey, consume the rail
        // budget or attach an old timetable when a city map asks for it.
        internal static IntercityRailStation RecentStop(TownSite focus)
        {
            if(focus==null || focus.Village || focus.City?.World is not EmpireWorld world ||
                world!=EmpireWorld.Current || !boards.TryGetValue(world,out var cache) ||
                cache.Frame<Time.frameCount-1 || cache.Era!=CityMapLayer.PreviewEra ||
                !cache.Ready || cache.Book==null)return null;
            return cache.Book.TryStation(focus.Key,out var stop)?stop:null;
        }

        // One bounded survey slice shared by the atlas, the station building
        // and its open departure board. All live in the main thread.
        const double BoardSliceMs=.78;
        internal static bool Query(EmpireWorld world,out IntercityRailNetwork book) =>
            QueryBoard(world,out book,BoardSliceMs);

        static bool QueryBoard(EmpireWorld world,out IntercityRailNetwork book,double sliceMs)
        {
            book=null;
            if(world==null || world!=EmpireWorld.Current)return false;
            if(!boards.TryGetValue(world,out var cache))boards.Add(world,cache=new Entry());
            int frame=Time.frameCount,era=CityMapLayer.PreviewEra;
            if(cache.Frame!=frame || cache.Era!=era)
            {
                cache.Frame=frame;cache.Era=era;
                cache.Ready=IntercityRail.Poll(world,era,out cache.Book,sliceMs);
            }
            book=cache.Book;
            return cache.Ready;
        }

        static EmpireWorld RailwayWorld(TownSite site) =>
            !site.Village && site.City?.World is EmpireWorld world && world==EmpireWorld.Current ? world : null;

        // Wait before creating a CitySite. The same frame's binding and
        // atlas must see the exact same complete board, including no station.
        // Only a stationary direct entry may spend spare terrain survey time.
        internal static bool CorridorsReady(TownSite site,long surveyDeadline)
        {
            var world=RailwayWorld(site);
            if(world==null)return true;
            double slice=BoardSliceMs;
            if(surveyDeadline!=0)
            {
                double left=(surveyDeadline-System.Diagnostics.Stopwatch.GetTimestamp())*
                    (1000.0/System.Diagnostics.Stopwatch.Frequency);
                // Keep room for the last indivisible rail step. If sampling
                // spent the budget, leave the normal poll to the atlas.
                if(left<BoardSliceMs)return false;
                slice=Math.Max(BoardSliceMs,Math.Min(1.5,left-.35));
            }
            return QueryBoard(world,out _,slice);
        }

        internal static bool BindCorridors(CitySite city,TownSite site,bool actual=false)
        {
            var world=RailwayWorld(site);
            if(world==null)return true;
            // The detached layout task must not mistake a pending network for
            // a standalone scenario and build a speculative island station.
            // The housing office and live map consult the same railway. A
            // preview must not award a station or displace a delivered home.
            IntercityRailNetwork network;
            if(actual && CityMapLayer.PreviewEra>=4)
            {
                if(!IntercityRail.Poll(world,-1,out network))return false;
            }
            else if(!Query(world,out network))return false;
            if(!network.TryStation(site.Key,out var station))
            {
                city.PassengerCorridors=Array.Empty<CityPoint>();
                return true;
            }
            var approaches=new List<CityPoint>(station.Degree);
            foreach(var link in station.Services)
                approaches.Add(Approach(site,world.Map,link));
            city.PassengerCorridors=approaches.ToArray();
            return true;
        }

        internal static CityPoint Approach(TownSite site,WorldData map,IntercityRailLink link)
        {
            int last=link.Tiles.Count-1;
            int j=Math.Min(6,last);
            int tile=link.Tiles[link.A==site.Key?j:last-j];
            var p=PlanetCoordinateSystem.FromMapUV((tile%map.Width+.5)/map.Width,(tile/map.Width+.5)/map.Height);
            var v=site.LocalMetres(p);
            return new CityPoint(v.x,v.y);
        }

        // The direction of the old town-centre route is only a hint. At a
        // riverside through station its preferred end may face an unbridged
        // cell a few metres beyond the stop. In that case both the map and
        // the physical train take the open end and diverge past the platform.
        internal static int Departure(TownSite site,WorldData map,CityRailTerminal stop,CityPoint aim)
        {
            int direction=stop.ExitDirection(aim);
            if(stop.Covered || stop.PositiveTerminus || stop.NegativeTerminus ||
                Math.Min(stop.PositiveReach,stop.NegativeReach)<19.5)return direction;
            return Open(direction) || !Open(-direction)?direction:-direction;

            bool Open(int sign)
            {
                for(int i=1;i<=6;i++)
                {
                    var point=stop.Stop+stop.Axis*(sign*i*3.25);
                    var loc=site.Offset(new Vector2((float)point.X,(float)point.Y));
                    double x=PlanetCoordinateSystem.MapU(loc)*map.Width;
                    double y=PlanetCoordinateSystem.MapV(loc)*map.Height;
                    int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                    if(!SettlementGround.DryWorkPoint(map,tile,x,y))return false;
                }
                return true;
            }
        }

        internal static string Number(IntercityRailRun run)
        {
            string kind=run.Link.International?"K":run.Link.Era>=5?"D":"P";
            return $"{kind}{run.From+1:D2}-{run.To+1:D2}/{run.Service+1:00}";
        }

        internal static string Category(IntercityRailRun run)=>
            run.Link.International?"国际客运":run.Link.Era>=5?"城际动车":"城际普客";

        internal static string Clock(IntercityRailNetwork book,int city,double day,double reference)
        {
            if(!book.TryStation(city,out var station))return "—";
            double at=day*1440+station.LocalOffset;
            int date=(int)Math.Floor((at+.00001)/1440);
            int now=(int)Math.Floor((reference*1440+station.LocalOffset)/1440);
            int minutes=(int)Math.Floor(at-date*1440+.00001);
            string next=date==now?"":date==now+1?"明日 ":date>now?$"+{date-now}日 ":$"{date-now}日 ";
            return $"{next}{minutes/60:00}:{minutes%60:00}";
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        const int PassengerPathBudget=18;
        const int PassengerCarBudget=112;
        float PassengerScale=>RegionalPassengerService.RailScale(map);
        float PassengerRailWidth=>RegionalPassengerService.LegacyRailHalfTiles*PassengerScale;

        sealed class PassengerPath : IDisposable
        {
            internal TownMapRoad Track;
            internal IReadOnlyList<int> Tiles;
            internal CityStreetAccess Left,Right;
            internal int Frame,Requested,PlanRevision=-1,MaskRevision,Bypasses;
            internal bool Realign;
            internal PlanetLocation A,B;
            internal readonly List<TownMapRoad> Tunnels=new();
            internal bool SameTrace(PlanetLocation a,PlanetLocation b,IReadOnlyList<int> tiles)
            {
                if(Track==null || Tiles.Count!=tiles.Count ||
                    Separation(A,a)>1e-10 || Separation(B,b)>1e-10)return false;
                if(Tiles!=tiles)for(int i=0;i<tiles.Count;i++)if(tiles[i]!=Tiles[i])return false;
                return true;
            }
            internal void Refresh(FlatScrollNavigator nav)
            {
                Track?.Refresh(nav);
                bool paper=nav && (nav.CityMetresPerTile<=0 || nav.PixelsPerTile/nav.CityMetresPerTile<2.15f);
                foreach(var tunnel in Tunnels)tunnel.Refresh(paper?nav:null);
            }
            public void Dispose()
            {
                foreach(var tunnel in Tunnels)tunnel.Dispose();
                Tunnels.Clear();Track?.Dispose();Track=null;
            }
        }

        readonly struct NearbyLine
        {
            internal readonly double Distance;
            internal readonly IntercityRailLink Line;
            internal NearbyLine(IntercityRailLink line,double d){Line=line;Distance=d;}
        }

        readonly struct TrainHit
        {
            internal readonly IntercityRailRun Run;
            internal readonly Vector3 Centre;
            internal readonly PlanetLocation Location;
            internal readonly int Stop,Coach;
            internal TrainHit(IntercityRailRun run,Vector3 centre,PlanetLocation location,int stop,int coach)
            {Run=run;Centre=centre;Location=location;Stop=stop;Coach=coach;}
        }

        readonly List<NearbyLine> railArea=new();
        readonly List<(int a,int b,PassengerPath path)> passengerPrint=new();
        readonly PassengerInk passengerSpans=new();
        readonly Dictionary<(int,int),PassengerPath> railDrawing=new();
        readonly List<IntercityRailRun> rolling=new();
        readonly List<TrainHit> trainHits=new();
        readonly List<GameObject>[] trainModels={new(),new(),new(),new()};
        readonly int[] usedCar=new int[4];
        readonly List<(int,int)> retiredRail=new();
        readonly HashSet<int> railStops=new();
        readonly List<(TownSite site,CityStreetAccess access)> railTowns=new();
        IReadOnlyDictionary<int,TownSite> railSites;
        IntercityRailNetwork published;
        int railFrame,submittedCars;
        double railDay;
#if UNITY_EDITOR
        internal double PassengerFrameMs { get; private set; }
#endif
        internal int RegionalTrains { get; private set; }
        internal int RegionalRailways { get; private set; }
        internal int StoppedTrains { get; private set; }
        internal int CoveredRailSpans { get; private set; }
        internal int RailDetours {get;private set;}
        internal IntercityRailNetwork PassengerNetwork=>published;

        static readonly Unity.Profiling.ProfilerMarker measureRail=new("ORBIS.Transport.Passengers");
        static readonly Unity.Profiling.ProfilerMarker measureRailArea=new("ORBIS.Transport.FindLines");
        static readonly Unity.Profiling.ProfilerMarker measureRailDrape=new("ORBIS.Transport.Railways");
        static readonly Unity.Profiling.ProfilerMarker measureRailCars=new("ORBIS.Transport.Trains");
        static readonly Unity.Profiling.ProfilerMarker measureRailSigns=new("ORBIS.Transport.Stations");

        void ReadyPassengerMap(FlatScrollNavigator nav,PlanetLocation centre,float radius,bool show,
            EmpireWorld world)
        {
            using var zone=measureRail.Auto();
#if UNITY_EDITOR
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            railFrame++;railArea.Clear();railStops.Clear();trainHits.Clear();RailPortals=0;
            Array.Clear(usedCar,0,usedCar.Length);
            submittedCars=RegionalTrains=RegionalRailways=StoppedTrains=CoveredRailSpans=RailDetours=0;
            if(StreetMaps!=null && railSites!=null && nav && nav.ParchmentSceneryWeight>0 &&
                RegionalPassengerService.Query(world,out var book) && book.Links.Count>0)
            {
                published=book;
                railDay=nav.PassengerDay;
                using(measureRailArea.Auto())FindPassengerArea(centre,radius);
                using(measureRailDrape.Auto())DrapePassengerRails(nav,centre,radius);
                // Street-scale trains are drawn by LivingCitySurface. Never
                // superimpose the regional-size train on the local platform.
                float ppm=nav.CityMetresPerTile>0?nav.PixelsPerTile/nav.CityMetresPerTile:0;
                if(show && ppm<2.14f)
                    using(measureRailCars.Auto())DispatchPassengerTrains(nav,centre,radius);
            }
            else published=null;
            using(measureRailSigns.Auto())RefreshPassengerPins(nav);
            for(int i=0;i<trainModels.Length;i++)
                for(int j=usedCar[i];j<trainModels[i].Count;j++)
                    if(trainModels[i][j].activeSelf)trainModels[i][j].SetActive(false);
            ReleaseRailMouths(false);
            retiredRail.Clear();
            foreach(var pair in railDrawing)
            {
                var e=pair.Value;
                if(e.Frame==railFrame)continue;
                if(e.Frame==railFrame-1)e.Refresh(null);
                // A wet or unfinished approach still owns this request.
                // Evicting it prematurely consumes next frame's sole path
                // budget again and starves every neighbouring connection.
                if(e.Requested!=railFrame && (railFrame-e.Requested>100 ||
                    railDrawing.Count-retiredRail.Count>PassengerPathBudget*2))
                {
                    e.Dispose();retiredRail.Add(pair.Key);
                }
            }
            foreach(var key in retiredRail)railDrawing.Remove(key);
#if UNITY_EDITOR
            PassengerFrameMs=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000d/System.Diagnostics.Stopwatch.Frequency;
            TraceStationPublication(nav,centre,radius);
#endif
        }

        void FindPassengerArea(PlanetLocation center,float radius)
        {
            double reach=radius+angle*1.5;
            var lines=published.Links;
            for(int i=0;i<lines.Count;i++)
            {
                var line=lines[i];
                if(!railSites.TryGetValue(line.A,out var a) || !railSites.TryGetValue(line.B,out var b) ||
                    a.Scale<=0 || b.Scale<=0 || a.Village || b.Village)continue;
                double length=line.Kilometres/6371.0088;
                double entry=Separation(a.Location,center);
                if(entry>length+reach+angle)continue;
                // Endpoints alone would miss the middle of a long line.
                double stop=Math.Min(entry,Separation(b.Location,center));
                double distance=stop;
                for(int p=1;p<line.Tiles.Count-1;p+=2)
                    distance=Math.Min(distance,Separation(TrainLocation(line.Tiles[p]),center));
                if(distance>reach)continue;
                // Give the station under the camera all its branches before
                // distant services that merely pass through this district.
                // Negative scores are reserved for these local departures.
                if(stop<angle*1.4)distance=stop-angle*1.4;
                int at=railArea.Count;
                while(at>0 && railArea[at-1].Distance>distance)--at;
                if(at>=PassengerPathBudget)continue;
                if(railArea.Count>=PassengerPathBudget)railArea.RemoveAt(PassengerPathBudget-1);
                railArea.Insert(at,new NearbyLine(line,distance));
            }
        }

        PlanetLocation TrainLocation(int tile)=>PlanetCoordinateSystem.FromMapUV(
            (tile%map.Width+.5)/map.Width,(tile/map.Width+.5)/map.Height);

        static PlanetLocation Terminus(TownSite site,CityStreetAccess ways)
        {
            if(ways?.Station is not CityPoint at)return site.Location;
            return site.Offset(new Vector2((float)at.X,(float)at.Y)*CityViewTerrain.TownMetresPerCityMetre);
        }

#if UNITY_EDITOR
        // No callbacks are emitted without the optional validation partial.
        enum RailWork { Begin, Approach, Geometry, Mask }
        partial void TraceRail(int a,int b,RailWork point);
        partial void TraceStationPublication(FlatScrollNavigator nav,PlanetLocation centre,float radius);
#endif

        void DrapePassengerRails(FlatScrollNavigator nav,PlanetLocation centre,float radius)
        {
            int made=0;
            long budget=0;
            int previous=passengerPrint.Count;
            passengerPrint.Clear();
            bool revised=false;
            foreach(var near in railArea)
            {
                var line=near.Line;
                var key=(line.A,line.B);
                var left=StreetMaps.Access(line.A);var right=StreetMaps.Access(line.B);
                // Far from a station the trunk can still be projected without
                // loading two cities. Never show a placeholder to a town centre
                // on screen while its real station is still being surveyed.
                if(!EndpointReady(line.A,left,nav,centre,radius) || !EndpointReady(line.B,right,nav,centre,radius))continue;
                if(!railDrawing.TryGetValue(key,out var entry))railDrawing.Add(key,entry=new PassengerPath());
                entry.Requested=railFrame;
                var a=Terminus(railSites[line.A],left);
                var b=Terminus(railSites[line.B],right);
                // A second print of a station used to consume the survey
                // budget and blank its other branch for a frame. Keep a
                // physically identical alignment, but always update the
                // access references and recheck new lots and portals below.
                if(!entry.SameTrace(a,b,line.Tiles) ||
                    !CityRailTerminal.SameApproach(left?.Railway,entry.Left?.Railway) ||
                    !CityRailTerminal.SameApproach(right?.Railway,entry.Right?.Railway) ||
                    entry.Realign && made==0)
                {
                    // Only batch cheap approaches at a centred station.
                    // A slow survey still consumes the whole frame allowance.
                    if(made!=0 && (near.Distance>=0 || made>=3 ||
                        System.Diagnostics.Stopwatch.GetTimestamp()>=budget))continue;
                    if(made==0)budget=System.Diagnostics.Stopwatch.GetTimestamp()+
                        System.Diagnostics.Stopwatch.Frequency/700;
                    made++;
                    entry.Dispose();
                    entry.A=a; entry.B=b;
                    entry.PlanRevision=-1;
                    entry.Realign=false;
#if UNITY_EDITOR
                    TraceRail(line.A,line.B,RailWork.Begin);
#endif
                    var path=SurveyPassengerApproach(line,entry,left?.Railway,right?.Railway);
#if UNITY_EDITOR
                    TraceRail(line.A,line.B,RailWork.Approach);
#endif
                    // Register the surveyed strip with the vegetation presenter.
                    // No construction cells: preserve roads, taxes and ferry symbols.
                    var rail=entry.Track=new TownMapRoad(root,map,path,angle,mapRenderer,
                        Array.Empty<int>(),PassengerRailWidth,alignment:TownMapRoad.Alignment.Passenger);
                    rail.MarkPassengerKilometres(line);
                    rail.SetSurfaceStyle(TownMapRoad.SurfaceStyle.Railway);
                    rail.SetRenderQueueOffset(2);rail.PrintAs(StreetClass.Rail);
#if UNITY_EDITOR
                    TraceRail(line.A,line.B,RailWork.Geometry);
#endif
                }
                if(entry.Tiles!=line.Tiles || left!=entry.Left || right!=entry.Right)entry.PlanRevision=-1;
                entry.Tiles=line.Tiles;entry.Left=left;entry.Right=right;
                var track=entry.Track;
                if(track==null || !track.HasPath)continue;
                if(entry.PlanRevision!=StreetMaps.StreetRevision)
                {
                    railTowns.Clear();
                    StreetMaps.Surroundings(track.At(.5f),track.TotalLength*.5+angle,railTowns);
                    int mask=map.EffectiveTerrainRevision*397^map.TileRevision;
                    foreach(var town in railTowns)
                        mask=unchecked(mask*16777619^RuntimeHelpers.GetHashCode(town.access));
                    if(entry.PlanRevision<0 || entry.MaskRevision!=mask)
                    {
                        int old=track.PassengerConflicts;
#if UNITY_EDITOR
                        TraceRail(line.A,line.B,RailWork.Begin);
#endif
                        track.BuryUrbanRail(railTowns,line.A,line.B,entry.Tunnels);
#if UNITY_EDITOR
                        TraceRail(line.A,line.B,RailWork.Mask);
#endif
                        revised=true;
                        if(entry.PlanRevision>=0 && track.PassengerConflicts!=0 &&
                            track.PassengerConflicts!=old)entry.Realign=true;
                        entry.MaskRevision=mask;
                    }
                    entry.PlanRevision=StreetMaps.StreetRevision;
                }
                // Never leave disconnected segments on an unbridged island.
                if(!track.PassengerLandConnected)
                {
                    entry.Refresh(null);
                    continue;
                }
                revised|=entry.Frame!=railFrame-1;
                entry.Frame=railFrame;
                passengerPrint.Add((line.A,line.B,entry));
            }
            if(revised || previous!=passengerPrint.Count)
            {
                // The lower route key always owns a shared segment. Camera
                // order changes must never reverse the dashes on a junction.
                passengerPrint.Sort((l,r)=>l.a!=r.a?l.a.CompareTo(r.a):l.b.CompareTo(r.b));
                passengerSpans.Clear(PassengerScale);
                // Surface track always wins over a covered guide, including
                // where a curved throat and a straight route differ in pitch.
                for(int i=0;i<passengerPrint.Count;i++)
                {
                    var item=passengerPrint[i];
                    item.path.Track.PublishRailRows(passengerSpans,item.a,item.b,i);
                }
                for(int i=0;i<passengerPrint.Count;i++)
                {
                    var item=passengerPrint[i];
                    foreach(var tunnel in item.path.Tunnels)
                        tunnel.PublishRailRows(passengerSpans,item.a,item.b,i);
                }
            }
            foreach(var item in passengerPrint)
            {
                var entry=item.path;
                var track=entry.Track;
                entry.Refresh(nav);
                DrawPassengerPortals(track,nav,centre,radius);
                CoveredRailSpans+=track.PassengerUnderpasses;
                RailDetours+=entry.Bypasses;
                RegionalRailways++;RailwayCount++;
            }
        }

        bool EndpointReady(int key,CityStreetAccess access,FlatScrollNavigator nav,PlanetLocation centre,float radius)
        {
            if(access!=null)return access.Station.HasValue;
            var at=railSites[key].Location;
            return Separation(at,centre)>radius+angle || !nav.InPassengerWindow(at);
        }

        void DispatchPassengerTrains(FlatScrollNavigator nav,PlanetLocation centre,float radius)
        {
            published.Runs(railDay,rolling);
            foreach(var service in rolling)
            {
                if(submittedCars>=PassengerCarBudget)break;
                DrawService(nav,service,centre,radius,-1);
            }
            foreach(var candidate in railArea)
            {
                AtStation(candidate.Line.A);
                AtStation(candidate.Line.B);
            }
            void AtStation(int city)
            {
                if(submittedCars>=PassengerCarBudget || !railStops.Add(city) ||
                    !published.CallAt(city,railDay,out var visit))return;
                DrawService(nav,visit.Run,centre,radius,city);
            }
        }

        void DrawService(FlatScrollNavigator nav,IntercityRailRun train,PlanetLocation centre,float radius,int stop)
        {
            var line=train.Link;
            if(!railDrawing.TryGetValue((line.A,line.B),out var entry) || entry.Frame!=railFrame)return;
            var rail=entry.Track;
            int count=Math.Min(5,2+Math.Min(3,train.Passengers/32));
            if(count+submittedCars>PassengerCarBudget)return;
            float ppm=nav.CityMetresPerTile>0?nav.PixelsPerTile/nav.CityMetresPerTile:0;
            float fade=Mathf.SmoothStep(1,0,Mathf.InverseLerp(LivingCitySurface.StartPpm,2.15f,ppm));
            float size=angle*Mathf.Clamp(6.95f/Mathf.Max(12,nav.PixelsPerTile),.018f*PassengerScale,.080f)*fade;
            // size is angular, not measured in map tiles. At 512 columns
            // omitting this conversion would cull even a four-pixel coach.
            if(size*nav.PixelsPerTile<.6f*angle)return;
            size=Mathf.Min(size,Mathf.Min(rail.PassengerCoachLimit,(float)(.72*rail.TotalLength/(count*2.72))));
            float span=(float)(2.72*size/rail.TotalLength);
            float dir=train.Reverse?-1:1;
            float margin=(count*.5f+.12f)*span;
            float middle=rail.PassengerChainage(train,margin);
            if(Separation(centre,rail.At(middle))>radius+angle) return;
            bool drawn=false;
            for(int car=0;car<count;car++)
            {
                float t=middle+dir*((count-1)*.5f-car)*span;
                if(!rail.PassengerAboveGround(t,span*.49f))continue;
                int model=(line.Era>=5?0:2)+(car==0?0:1);
                int slot=usedCar[model];
                var fleet=trainModels[model];
                if(slot==fleet.Count)fleet.Add(TownArchitecture.MapPassengerCar(root,model));
                var item=fleet[slot].transform;
                // A distant train is a legible map symbol. Keep the wheels
                // over the surveyed ribbon even when the icon is wider.
                float lane=!TownSiteCatalog.DistrictScale(map)?Mathf.Max(PassengerRailWidth*angle*.45f,size*.4f):
                    Mathf.Min(PassengerRailWidth*angle*.45f,size*.4f);
                if(!PosePassenger(item,nav,rail,t,dir,size,lane))continue;
                usedCar[model]++;submittedCars++;
                if(!drawn)
                {
                    drawn=true;
                    if(stop>=0)StoppedTrains++;
                    ActiveTrainCount++;RegionalTrains++;
                }
                trainHits.Add(new TrainHit(train,item.position,rail.At(t),stop,car));
            }
        }

        bool InspectPassenger(Camera camera,Vector2 screen,out string text)
        {
            text=null;
            if(published==null || !root || !root.gameObject.activeInHierarchy)return false;
            if(InspectStation(screen,out text))return true;
            float distance=19*19;
            TrainHit found=default;
            foreach(var pick in trainHits)
            {
                var p=camera.WorldToScreenPoint(pick.Centre);
                if(p.z<=0)continue;
                float d=(new Vector2(p.x,p.y)-screen).sqrMagnitude;
                if(d>=distance)continue;
                distance=d;found=pick;
            }
            var run=found.Run;
            if(run.Link==null)return false;
            var a=railSites[run.From];var b=railSites[run.To];
            string due=RegionalPassengerService.Clock(published,run.To,run.ArrivalDay,railDay);
            string position=found.Stop>=0?(found.Stop==run.From?"检票上车":"到站下车"):$"已行 {run.Progress:P0}";
            text=$"{RegionalPassengerService.Category(run)} {RegionalPassengerService.Number(run)}  ·  {a.Name} → {b.Name}  ·  "+
                $"{run.Passengers}/{run.Link.Capacity} 人  ·  {position}  ·  {due} 抵达（当地）";
            return true;
        }

        void ClearPassengerMap()
        {
            published=null;
            foreach(var entry in railDrawing.Values)entry.Dispose();
            railDrawing.Clear();
            passengerPrint.Clear();passengerSpans.Clear();
            ReleasePassengerPins();
            ReleaseRailMouths(true);
            foreach(var fleet in trainModels)
            {
                foreach(var go in fleet)if(go)UnityEngine.Object.Destroy(go);
                fleet.Clear();
            }
            railArea.Clear();trainHits.Clear();rolling.Clear();
        }
    }
}
