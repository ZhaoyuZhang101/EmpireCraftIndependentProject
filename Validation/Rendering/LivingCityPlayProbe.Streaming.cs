// -cityMode Stream. Use the real growth ticks, map-worker publication and wheel levels.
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
        // Force three consecutive access publications on an isolated copy of
        // the live street plan. No changes to traffic rights or the real graph.
        internal (int starts,int waits,int retained,int closures) ValidationAccessBurst()
        {
            if(surveyed.Length<3)throw new InvalidOperationException("need three open approaches");
            var sheet=new LivingCitySurface(this){site=site,plan=plan,frame=frame};
            int started=0,waited=0,retained=0,closures=0;
            void Ready()
            {
                if(sheet.baking==null || !sheet.baking.Wait(TimeSpan.FromSeconds(8)))
                    throw new InvalidOperationException("missing street bake");
                sheet.PrepareStreetBed();
                if(sheet.baking!=null || !sheet.Paved || !sheet.Matches(sheet.surveyed))
                    throw new InvalidOperationException("failed to publish the current survey");
            }
            try
            {
                sheet.PrepareStreetBed();
                Ready();
                var initial=sheet.streetBed;
                for(int i=0;i<3;i++)
                {
                    sheet.connected.Add(surveyed[i]);
                    sheet.PrepareStreetBed();
                    if(sheet.baking!=null){started++;Ready();}
                    else if(sheet.streetBed==initial)retained++;
                }
                while(!sheet.Matches(sheet.surveyed) && waited<5)
                {
                    waited++;
                    sheet.PrepareStreetBed();
                    if(sheet.baking!=null){started++;Ready();}
                }
                if(!sheet.Matches(sheet.surveyed))throw new InvalidOperationException("street publication starved");
                for(int i=2;i>=0;i--)
                {
                    sheet.connected.RemoveAt(i);
                    sheet.PrepareStreetBed();
                    if(sheet.baking!=null){closures++;Ready();}
                }
                return (started,waited,retained,closures);
            }
            finally { sheet.ReleaseStreets(); }
        }

        internal int ValidationStreetID=>streetBed ? streetBed.GetInstanceID() : 0;
        internal int ValidationShared=>walkSheets.Count;
        internal int ValidationOpen=>surveyed.Length;
        internal object ValidationRoutes=>routes;
        internal int ValidationRetained=>continuingWalks.Count;
        // A* can finish between DrawPeople and the editor's next frame
        // continuation. Census publishes the new seats on the next draw.
        internal bool ValidationSeatsReady=>routes?.Ready==true && censusMonth>=0 && continuingWalks.Count==0;
        internal void ValidationApproved(HashSet<TownCrowdRoute> result)
        {
            result.Clear();
            result.UnionWith(continuingWalks);
            if(ValidationSeatsReady)result.UnionWith(routes.Routes);
        }
        internal object ValidationService=>transit;
        internal object ValidationPlan=>plan;
        internal int ValidationVertexCount=>streetBed ? streetBed.vertexCount : 0;
        internal IEnumerable<LivingCitySurface> ValidationVisible()
        {
            if(Paved)yield return this;
            foreach(var n in adjoining)
                if(n.drawing && n.Paved)yield return n;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Capture identity and actual sample values, not just references to a
        // live resident array. Compare the last frame of each replacement
        // with its immediate predecessor, including the second publication.
        sealed class WalkHandover
        {
            readonly Dictionary<TownPersonRef,(TownCrowdResident who,Vector2 at,float wait)> before=new();
            readonly HashSet<TownCrowdRoute> approved=new();
            int expected,changes,jumps,reset,cycles,unlisted,stale;
            float biggest;
            bool waiting;

            internal void Tick(LivingCitySurface layer,bool graph,int frame)
            {
                var paths=layer.ValidationPedestrianPaths;
                if(graph && before.Count>0)
                {
                    layer.ValidationApproved(approved);
                    waiting=true;
                }
                if(waiting && !layer.ValidationSeatsReady)
                    foreach(var r in layer.Residents)
                        if(r.Drawn && r.AtWork==null && !r.AtCourt && !r.AtNight &&
                            r.Companion==null && !approved.Contains(r.Route))stale++;
                if(waiting && layer.ValidationSeatsReady)
                {
                    int eligible=0,kept=0,drawn=0,shift=0,forgot=0,missing=0;
                    float farthest=0;
                    foreach(var r in layer.Residents)
                    {
                        if(!before.TryGetValue(r.Person,out var old) || !approved.Contains(old.who.Route) ||
                            !old.who.Continues(layer.Site,r.Record,r.Companion,old.who.Route,r.Appearance) ||
                            r.AtWork!=null || r.AtCourt || r.AtNight)continue;
                        eligible++;
                        if(old.who==r)kept++;
                        if(!paths.Routes.Contains(old.who.Route))missing++;
                        if(r.TrafficWait+.0001f<old.wait)forgot++;
                        if(!r.Drawn)continue;
                        drawn++;
                        float d=Vector2.Distance(old.at,r.Position);
                        if(d>1.35f)shift++;
                        farthest=Mathf.Max(farthest,d);
                    }
                    Report($"HANDOVER {frame} approved={approved.Count} eligible={eligible} same={kept} drawn={drawn} "+
                        $"droppedPath={missing} waitLoss={forgot} jumps={shift} maxStep={farthest:F3}m new={layer.RouteSearches}");
                    Check(layer.RouteSearches>0 && paths.Routes.Count<=CityStreetPaths.MaxRoutes,"no new departure or overflow");
                    cycles++;
                    expected+=eligible;
                    changes+=eligible-kept;
                    unlisted+=missing;
                    jumps+=shift;
                    reset+=forgot;
                    biggest=Mathf.Max(biggest,farthest);
                    waiting=false;
                }
                before.Clear();
                foreach(var r in layer.Residents)
                    if(r.Drawn && r.AtWork==null && !r.AtCourt && !r.AtNight && r.Companion==null)
                        before.Add(r.Person,(r,r.Position,r.TrafficWait));
            }

            internal void Verify()
            {
                Report($"HANDOVERS completed={cycles} eligible={expected} changed={changes} lostRoute={unlisted} "+
                    $"jumps={jumps} waitLoss={reset} stale={stale} maxStep={biggest:F3}m");
                Check(!waiting && cycles>0 && expected>0 && changes==0 && unlisted==0 && jumps==0 && reset==0 && stale==0,
                    "visible traveller changed a valid walk, lost a kerb wait or jumped on graph publication");
            }
        }

        static async Task CheckStreetStreaming()
        {
            CityMapLayer.PreviewEra=5;
            app.SetFieldSaveTestPause(true);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float ppm=2*Mathf.PI/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppm*4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                demo.Streets.Plan.Era==5 && demo.Streets.Paved,"stream startup",60);
            var layer=demo.Streets;
            app.SetFieldSaveTestPause(false);
            var plans=new HashSet<object>();
            var paths=new HashSet<object>();
            var services=new HashSet<object>();
            var uploaded=new Dictionary<int,int>();
            int maxShared=0,maxOpen=0,loss=0,moved=0,started=0;
            LivingCitySurface.Commuter original=null;
            int repeated=0,originalCount=0,previousGraph=-100,rapid=0;
            var handover=new WalkHandover();
            TownCrowdResident[] walkers=null;
            int absent=0,empty=0,first=-1,active=0,updates=0,retained=int.MaxValue;
            for(int i=0;i<340;i++)
            {
                await Frames(1);
                Check(layer.Site?.Key==site.Key && layer.Visible,"lost focus while surveying");
                plans.Add(layer.ValidationPlan);
                var path=layer.ValidationRoutes;
                var service=layer.ValidationService;
                bool graph=path!=null && paths.Add(path);
                bool route=service!=null && services.Add(service);
                if(graph)
                {
                    if(i-previousGraph<=2)rapid++;
                    previousGraph=i;
                }
                if(walkers==null && layer.ResidentCount>0 && layer.WalkersDrawn>0)
                {
                    first=i;
                    walkers=layer.Residents.ToArray();
                }
                if(walkers!=null)
                {
                    if(layer.ResidentCount==0)absent++;
                    if(layer.WalkersDrawn==0)empty++;
                    if(!layer.ValidationPedestrianPaths.Ready && layer.WalkersDrawn>0)active++;
                    if(graph || (layer.ValidationSeatsReady && layer.RouteSearches>0 && updates<paths.Count))
                    {
                        int kept=0;
                        for(int j=0;j<Math.Min(walkers.Length,layer.ResidentCount);j++)
                            if(walkers[j]==layer.Residents[j])kept++;
                        if(i>first)retained=Math.Min(kept,retained);
                        if(layer.ValidationSeatsReady)updates=paths.Count;
                        int reused=layer.ValidationPedestrianPaths.Routes.Count(t=>walkers.Any(w=>w.Route==t));
                        Report($"WALK {i} graph={paths.Count} ready={layer.ValidationPedestrianPaths.Ready} census={layer.ValidationSeatsReady} valid={layer.ValidationRetained} reused={reused} kept={kept}/{walkers.Length} residents={layer.ResidentCount} drawn={layer.WalkersDrawn} routes={layer.RoutedPaths} searches={layer.RouteSearches}");
                    }
                }
                handover.Tick(layer,graph,i);
                if(graph || route || maxShared<layer.ValidationShared || maxOpen<layer.ValidationOpen)
                    Report($"PUBLICATION {i} street={layer.Site.Key} opened={layer.ValidationOpen} neighbours={layer.ValidationShared} walks={paths.Count} traffic={services.Count} cars={layer.Riders.Count}");
                maxShared=Math.Max(maxShared,layer.ValidationShared);
                maxOpen=Math.Max(maxOpen,layer.ValidationOpen);
                if(original==null && layer.Riders.Count>0)
                {
                    original=layer.Riders[0];
                    originalCount=layer.Riders.Count;
                    started=i;
                }
                if(original!=null && !layer.Riders.Contains(original))loss++;
                if(original!=null && original.Odometer>.25f)moved++;
            }
            app.SetFieldSaveTestPause(true);
            int before=layer.ValidationStreetID,vertex=layer.ValidationVertexCount;
            foreach(var n in layer.ValidationVisible())uploaded[n.Site.Key]=n.ValidationStreetID;
            Report($"STABLE root={site.Key} sheets={uploaded.Count} shared={maxShared} links={maxOpen} plans={plans.Count} graph={paths.Count} rapid={rapid} service={services.Count} first={started}/{originalCount} staleFrames={loss} moved={moved} dist={original?.Odometer:F2}");
            Report($"FOOT first={first} newGraphs={updates} residentGap={absent} blankFrames={empty} visibleDuringResurvey={active} fewestOriginals={retained}");
            var burst=layer.ValidationAccessBurst();
            Report($"BURST starts={burst.starts} extra={burst.waits} retained={burst.retained} closures={burst.closures}");
            Check(burst.starts==1 && burst.waits<=2 && burst.retained==2 && burst.closures==3,
                "rebuilt intermediate street surfaces, postponed a closure or dropped the old paving");
            Shot("before-zoom-out");
            foreach(float scale in new[]{2.35f,1.9f,1.52f,1.37f,2.35f,5f})
            {
                await CentreOn(site.Location,ppm*scale);
                await Frames(30);
                Check(demo.InStreets && layer.Site?.Key==site.Key,"zoom changed the active city");
                foreach(var n in layer.ValidationVisible())
                {
                    int id=n.ValidationStreetID;
                    if(uploaded.TryGetValue(n.Site.Key,out var prev) && prev!=id)
                    {
                        repeated++;
                        Report($"UPLOAD site={n.Site.Key} scale={scale:F2} verts={n.ValidationVertexCount} spans={n.JoinedSpans}");
                    }
                    uploaded[n.Site.Key]=id;
                }
            }
            Shot("after-zoom-in");
            Report($"ZOOM root mesh retained={before==layer.ValidationStreetID} vertices={vertex}/{layer.ValidationVertexCount} replacementSheets={repeated}");
            Check(plans.Count==1 && maxShared>=1 && maxOpen>=2,"fixture did not publish the adjacent municipality");
            Check(originalCount>0 && moved>0 && loss==0 && services.Count==1,"valid local service lost during link publication");
            Check(first>=0 && updates>1 && absent==0 && empty==0 && active>0 && retained>0,
                "a neighbouring pavement publication cleared the occupied street");
            Check(before==layer.ValidationStreetID && vertex==layer.ValidationVertexCount,"complete main paving uploaded repeatedly");
            handover.Verify();
        }
    }
}
#endif
