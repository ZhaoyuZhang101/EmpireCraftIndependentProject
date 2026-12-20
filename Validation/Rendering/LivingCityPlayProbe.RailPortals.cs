#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        // Invalidate only the survey cache. The worker really rebuilds and
        // publishes a new immutable access object from the same census.
        internal bool ReissueStationSurvey(int key)
        {
            if(!entries.TryGetValue(key,out var e) || !e.Far || e.Failed ||
                e.Task!=null || e.Access?.Railway==null || e.TaskStep!=e.Step)return false;
            e.TaskStep=e.KeptStep=~e.Step;
            return true;
        }
    }

    public sealed partial class TownMapRoad
    {
        internal MeshRenderer RailInkRenderer=>renderer;

        internal IEnumerable<(Vector2 point,float step)> RailCentreSamples(Camera view)
        {
            Vector2 Screen(int row) => view.WorldToScreenPoint(root.transform.TransformPoint(vertices[3*row+1]));
            for(int i=1;i<rows.Length;i++)
            {
                if(stripMask[i]==0)continue;
                var a=Screen(i-1);
                var b=Screen(i);
                float pixels=(b-a).magnitude;
                int n=Mathf.CeilToInt(pixels);
                for(int j=0;j<n;j++)yield return (Vector2.Lerp(a,b,(j+.5f)/n),pixels/n);
            }
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal IEnumerable<TownMapRoad> ActiveTunnelInk() => passengerPrint
            .SelectMany(p=>p.path.Tunnels).Where(t=>t.RailInkRenderer.enabled);

        internal bool AtStationSymbol(Vector2 p)
        {
            foreach(var pin in passengerPins)
                if((p-pin.screen).sqrMagnitude<(pin.radius+2)*(pin.radius+2))return true;
            return false;
        }

        internal int[] DisplayedStationKeys()=>passengerPins.Select(p=>p.key).ToArray();

        internal float? StationSymbolClearance()
        {
            if(passengerPins.Count<2)return null;
            float min=float.PositiveInfinity;
            for(int i=0;i<passengerPins.Count;i++)
                for(int j=0;j<i;j++)
                {
                    var a=passengerPins[i];
                    var b=passengerPins[j];
                    min=Math.Min(min,Vector2.Distance(a.screen,b.screen)-a.radius-b.radius);
                }
            return min;
        }

        internal int VisibleCoaches(IntercityRailRun run) => trainHits.Count(t=>t.Stop<0 &&
            t.Run.From==run.From && t.Run.To==run.To && t.Run.DepartureDay==run.DepartureDay);

        internal TownMapRoad ActiveIslandRail(int from,int to) =>
            railDrawing.TryGetValue((Math.Min(from,to),Math.Max(from,to)),out var line) &&
                line.Frame==railFrame ? line.Track : null;

        internal string IslandFrameStatus() =>
            $"frame={Time.frameCount} survey={StreetMaps.StreetRevision} lines={RegionalRailways} "+
            $"book={published?.Links.Count} near={railArea.Count} rails="+
            string.Join(" ",railDrawing.Select(p=>$"{p.Key} age={railFrame-p.Value.Frame} "+
                $"rev={p.Value.PlanRevision} redraw={p.Value.Realign} "+
                $"access={p.Value.Left==StreetMaps.Access(p.Key.Item1)}/{p.Value.Right==StreetMaps.Access(p.Key.Item2)}"));

        // The print mask alone does not say which carriages are visible.
        // Compare the independent vehicle mask to the actual occupied lots,
        // including unprinted platform leads and shared switch approaches.
        internal (int covered,int underTown,int visible,int occupied) SurveyTrainRoofs(int from,int to)
        {
            var route=railDrawing[(Math.Min(from,to),Math.Max(from,to))].Track;
            var owner=railSites[from];var peer=railSites[to];
            var home=StreetMaps.Access(from).Parcels;
            var away=StreetMaps.Access(to).Parcels;
            int covered=0,underTown=0,visible=0,occupied=0;
            int samples=(int)Math.Ceiling(route.TotalLength/(angle*.012));
            for(int i=0;i<samples;i++)
            {
                float t=(i+.5f)/samples;
                var at=route.At(t);
                var a=owner.LocalMetres(at);var b=peer.LocalMetres(at);
                var p=new CityPoint(a.x,a.y);var q=new CityPoint(b.x,b.y);
                bool roof=home.Blocked(p,p,.18) || away.Blocked(q,q,.18);
                if(route.PassengerAboveGround(t,0))
                {
                    visible++;
                    if(roof)occupied++;
                }
                else
                {
                    covered++;
                    if(home.Blocked(p,p,.18))underTown++;
                }
            }
            return (covered,underTown,visible,occupied);
        }

        internal int VisibleRoofHits(IntercityRailRun run)
        {
            int hits=0;
            foreach(var hit in trainHits)
            {
                if(hit.Stop>=0 || hit.Run.From!=run.From || hit.Run.To!=run.To ||
                    hit.Run.DepartureDay!=run.DepartureDay)continue;
                if(Blocked(run.From) || Blocked(run.To))hits++;
                bool Blocked(int key)
                {
                    var local=railSites[key].LocalMetres(hit.Location);
                    var p=new CityPoint(local.x,local.y);
                    return StreetMaps.Access(key).Parcels.Blocked(p,p,.18);
                }
            }
            return hits;
        }

        internal int StationInk(Color32[] pixels,int width,int height)
        {
            // A pickable but effectively invisible pin is still a failed
            // hand-off. Measure blue ink inside each hit circle after the
            // street camera has been composited, not in the source atlas.
            int min=int.MaxValue;
            foreach(var pin in passengerPins)
            {
                int blue=0;
                for(int y=(int)(pin.screen.y-pin.radius);y<pin.screen.y+pin.radius;y++)
                for(int x=(int)(pin.screen.x-pin.radius);x<pin.screen.x+pin.radius;x++)
                {
                    if((uint)x>=(uint)width || (uint)y>=(uint)height ||
                        (new Vector2(x+.5f,y+.5f)-pin.screen).sqrMagnitude>pin.radius*pin.radius)continue;
                    var px=pixels[y*width+x];
                    if(px.b-px.r>35)blue++;
                }
                min=Math.Min(min,blue);
            }
            return passengerPins.Count==0?0:min;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task VerifyStationReprint(TownRoadNetwork roads)
        {
            // Both branches of a terminal must survive an identical redraw.
            // A print budget can defer a *new* curve, not a train under way.
            foreach(int key in new[]{28,5,53})
            {
                var maps=demo.CityMaps;
                await Wait(()=>maps.ReissueStationSurvey(key),"repeat station survey "+key,60);
                var access=maps.Access(key);
                var routes=new[]{(5,28),(5,53),(28,53)};
                var old=routes.Select(t=>roads.ActiveIslandRail(t.Item1,t.Item2)).ToArray();
                Check(old.All(x=>x!=null),"missing track before a second print "+roads.IslandFrameStatus());
                int gaps=0,replaced=0,frames=0,settled=0;
                string issue=null;
                double end=UnityEditor.EditorApplication.timeSinceStartup+65;
                while(settled<8)
                {
                    await Frames(1);frames++;
                    if(maps.Access(key)!=access)settled++;
                    for(int i=0;i<routes.Length;i++)
                    {
                        var t=routes[i];
                        var track=roads.ActiveIslandRail(t.Item1,t.Item2);
                        if(track==null)gaps++;
                        else if(track!=old[i])replaced++;
                        if(track!=old[i])issue??=roads.IslandFrameStatus();
                    }
                    Check(UnityEditor.EditorApplication.timeSinceStartup<end,"reprint stalled "+key);
                }
                var before=access.Railway;var after=maps.Access(key).Railway;
                Report($"REPRINT #{key} frames={frames} gaps={gaps} replaced={replaced} new-object={after!=before} "+
                    $"stop-shift={(before.Stop-after.Stop).Length:F5} axis-shift={(before.Axis-after.Axis).Length:F5} {issue}");
                Check(after!=before && (before.Stop-after.Stop).Length<.00001 && (before.Axis-after.Axis).Length<.00001,
                    "station moved on identical census "+key);
                Check(gaps==0 && replaced==0,"station redraw made a hole or rebuilt an unchanged line "+key);
            }
        }

        static async Task VerifyLiveUnderpass(TownRoadNetwork roads)
        {
            const int a=5,b=28;
            var mask=roads.SurveyTrainRoofs(a,b);
            Report($"LIVE UNDERPASS {a}-{b} covered={mask.covered} under-north={mask.underTown} surface={mask.visible} exposed={mask.occupied}");
            Check(mask.covered>0 && mask.visible>0 && mask.occupied==0,"live passenger path exposed inside a building");
            var board=new List<IntercityRailRun>();
            double start=app.CalendarDay;
            int cars=0,hidden=0,reappeared=0,roofs=0;
            roads.PassengerNetwork.Departures(a,start,board,24);
            var run=board.First(r=>r.To==b);
            try
            {
                for(int i=0;i<=44;i++)
                {
                    double now=run.DepartureDay+(.004+.992*i/44)*(run.ArrivalDay-run.DepartureDay);
                    app.World.Day+=now-app.CalendarDay;
                    await Frames(3);
                    if(roads.RegionalRailways!=3 || Math.Abs(nav.PassengerDay-now)>=.00001)
                        Check(false,$"live service disappeared sample={i}, due={now:R} nav={nav.PassengerDay:R} "+
                            $"world={app.CalendarDay:R} "+roads.IslandFrameStatus());
                    int n=roads.VisibleCoaches(run);
                    roofs+=roads.VisibleRoofHits(run);
                    if(n>0)
                    {
                        if(cars==0)Shot("rail-north-outbound");
                        if(hidden>0 && reappeared++==0)Shot("rail-north-emerged");
                        cars+=n;
                    }
                    else if(cars>0 && hidden++==0)Shot("rail-north-inside");
                }
            }
            finally {app.World.Day+=start-app.CalendarDay;await Frames(4);}
            Report($"LIVE SERVICE {a}-{b} coach-observations={cars} hidden={hidden} emerged={reappeared} rooftop-hits={roofs}");
            Check(cars>0 && hidden>0 && reappeared>0 && roofs==0,"train lost the northern portal or appeared on a rooftop");
        }

        static void VerifyTunnelInk(TownRoadNetwork roads,string shot=null,int? entry=null)
        {
            // Same frozen camera and frame, toggle just the buried ribbons.
            // A full-width translucent rail would paint every centre sample.
            var guides=roads.ActiveTunnelInk().ToArray();
            if(site.District==null)
                Check(guides.Length==1 && roads.RailPortals==2,"two services need one guide with two portals");
            else
            {
                Check(guides.Length>0,"missing district underpass ink");
                if(!entry.HasValue)roads.CheckDistrictPortals();
            }
            var with=Shot(shot,true);
            Color32[] bare;
            try
            {
                foreach(var guide in guides)guide.RailInkRenderer.enabled=false;
                bare=Shot(null,true);
            }
            finally { foreach(var guide in guides)guide.RailInkRenderer.enabled=true; }
            int count=0,visible=0,steel=0,readable=0;
            float worstGap=0;
            foreach(var guide in guides)
            {
                float gap=0,longest=0,span=0;
                int sampled=0,marked=0;
                foreach(var (p,step) in guide.RailCentreSamples(cam))
                {
                    if(!cam.pixelRect.Contains(p)){gap=0;continue;}
                    int at=(int)p.y*cam.pixelWidth+(int)p.x;
                    var a=with[at];
                    var b=bare[at];
                    int delta=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
                    count++;
                    if(delta>34)visible++;
                    // Count pin pixels in the original full-screen test. Only
                    // the new gap test exempts the opaque station symbols.
                    if(roads.AtStationSymbol(p)){gap=0;continue;}
                    sampled++;span+=step;
                    if(delta>34)
                    {
                        marked++;gap=0;
                        if(delta>75 && a.b-a.r>24 && a.b>a.g+5)steel++;
                    }
                    else {gap+=step;longest=Math.Max(longest,gap);}
                }
                if(span<42)continue;
                readable++;
                worstGap=Math.Max(worstGap,longest);
                Report($"GUIDE length={span:F1}px marked={marked}/{sampled} max-gap={longest:F1}px");
                if(site.District!=null)
                    Check(marked>.18*sampled && longest<=24,"broken or faint approach to a station");
            }
            var pins=roads.DisplayedStationKeys();
            var clearance=roads.StationSymbolClearance();
            string gapText=clearance.HasValue?$"{clearance.Value:F1}px":"N/A";
            int blue=roads.StationInk(with,cam.pixelWidth,cam.pixelHeight);
            Report($"TUNNEL ppt={nav.PixelsPerTile:F0} marked={visible}/{count} steel={steel} long-guides={readable} max-gap={worstGap:F1}px pins={string.Join(",",pins)} station-gap={gapText} pin-ink={blue}px");
            if(entry.HasValue)Check(pins.Contains(entry.Value),"station pin missing at tunnel entrance "+entry.Value);
            else Check(clearance.HasValue,"station pair disappeared at regional scale");
            if(clearance.HasValue)Check(clearance.Value>=1 && !float.IsInfinity(clearance.Value),"station pins overlap");
            Check(blue>35,"station pin washed out during street transition");
            Check(count>100 && visible>count*.065 && visible<count*.6,"tunnel vanished or drew continuous surface ink");
            if(site.District!=null)
                Check(readable>0 && visible>count*.18 && steel>count*.08,"no distinct steel-blue underground railway");
        }

        // Keep the live research history and rail masks fixed. Change only
        // the clock and weather for an equal-scale daylight comparison, then
        // follow the same buried approaches into each of the larger towns.
        static async Task VerifyLivePortalViews(TownRoadNetwork roads,PlanetLocation centre)
        {
            double previous=app.CalendarDay;
            var clouds=app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<Toggle>("clouds");
            bool old=clouds.value;
            void Capture(string name,int? entry=null)
            {
                var material=nav.SurfaceMaterial;
                float rain=material.GetFloat("_FlatRain");
                try
                {
                    material.SetFloat("_FlatRain",0);
                    VerifyTunnelInk(roads,name,entry);
                }
                finally {material.SetFloat("_FlatRain",rain);}
            }
            try
            {
                clouds.SetValueWithoutNotify(false);
                double noon=.5-centre.Longitude/(Math.PI*2)-previous;
                app.World.Day+=noon-Math.Floor(noon);
                await CentreOn(centre,84);
                await Frames(20);
                Capture("rail-delta-live-day");
                var guides=roads.ActiveTunnelInk().ToArray();
                var views=new List<(int key,PlanetLocation target)>();
                foreach(int key in new[]{53,28})
                {
                    var station=demo.FindSiteForCity(key);
                    double Distance(PlanetLocation p)=>TownRoadNetwork.Separation(station.Location,p)/station.Scale;
                    var guide=guides.Where(t=>Math.Min(Distance(t.At(0)),Distance(t.At(1)))<1000)
                        .OrderByDescending(t=>t.TotalLength).First();
                    bool startOutside=Distance(guide.At(0))>Distance(guide.At(1));
                    var mouth=guide.At(startOutside?0:1);
                    Report($"ENTRY #{key} outer={Distance(mouth):F1}m buried={guide.TotalLength/station.Scale:F1}m");
                    views.Add((key,guide.At(startOutside?.23f:.77f)));
                }
                foreach(var (key,target) in views)
                {
                    await CentreOn(target,480);
                    await Frames(24);
                    Capture("rail-delta-live-entry-"+key,key);
                }
                await CheckPaidDockAccess();
            }
            finally
            {
                clouds.SetValueWithoutNotify(old);
                app.World.Day+=previous-app.CalendarDay;
                await CentreOn(centre,84);
            }
        }

        static async Task VerifyEasternTrains(TownRoadNetwork roads,Action<string> capture)
        {
            var network=roads.PassengerNetwork;
            var board=new List<IntercityRailRun>();
            double start=app.CalendarDay;
            foreach(int origin in new[]{5,28})
            {
                network.Departures(origin,start,board,24);
                var run=board.First(r=>r.To==53);
                bool visible=false,hidden=false,emerged=false;
                Vector2 last=default;
                float moved=0;
                int maxCars=0;
                for(int k=0;k<=32;k++)
                {
                    double now=run.DepartureDay+(.005+.99*k/32)*(run.ArrivalDay-run.DepartureDay);
                    app.World.Day+=now-app.CalendarDay;
                    await Frames(4);
                    Check(Math.Abs(nav.PassengerDay-now)<.00001 && roads.RegionalRailways==3,"regional calendar or geometry lost");
                    int cars=roads.VisibleCoaches(run);
                    maxCars=Math.Max(cars,maxCars);
                    if(visible && cars==0)hidden=true;
                    if(!roads.PassengerCameraHit(cam,origin,53,out _,out var at,out _,run))continue;
                    if(!visible)capture($"rail-delta-{origin}-outbound");
                    else if(hidden && !emerged)
                    {
                        capture($"rail-delta-{origin}-arriving");
                        emerged=true;
                    }
                    else if(!hidden)moved+=Vector2.Distance(last,at);
                    visible=true;
                    last=at;
                }
                Report($"EASTBOUND {origin}-53 coaches={maxCars} approach={moved:F1}px hidden={hidden} emerged={emerged}");
                Check(maxCars>=2 && moved>16 && hidden && emerged,"shared tunnel lost a moving train or exposed it through a roof");
            }
            app.World.Day+=start-app.CalendarDay;
            await Frames(6);
        }
    }
}
#endif
