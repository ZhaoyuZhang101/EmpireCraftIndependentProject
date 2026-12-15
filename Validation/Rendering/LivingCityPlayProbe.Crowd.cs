// Run with the Junctions and base probes under -cityMode Crowd.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckJunctionCrowd()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var dam=catalogue.Sites.First(s=>s.Key==55);
            double noon=.5-dam.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float angle=Mathf.PI*2/app.World.Width;
            var centre=site.Offset(new Vector2(98,-126));
            CityMapLayer.PreviewEra=4;
            await CentreOn(centre,61);
            await Wait(()=>catalogue.Sites.Count(s=>s.Scale>0 && site.LocalMetres(s.Location).magnitude<500 &&
                demo.CityMaps?.ShownEra(s.Key)==Math.Max(CityViewBuilder.EraOf(s),4))>=4,"neighbourhood",50);
            await Frames(142);
            await CentreOn(centre,61);
            await CentreOn(dam.Location,72);
            await Frames(110);
            var link=demo.Roads.Links.First(l=>(l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));
            await CentreOn(link.Road.At(.5f),694.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==55 && demo.Streets.AdjacentSites>0 &&
                demo.Streets.ResidentCount>0,"junction pedestrians",45);
            await Frames(85);
            site=demo.Streets.Site;
            Shot("crowd-approach");
            bool junction=SampleFootTraffic("approach",demo.Streets,angle);
            Shot("crowd-after");

            CityMapLayer.PreviewEra=5;
            await CentreOn(site.Location,angle/site.Scale*8.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==55 && demo.Streets.Plan.Era==5 &&
                demo.Streets.ResidentCount>0,"urban pedestrians",50);
            await Frames(90);
            bool urban=SampleFootTraffic("urban",demo.Streets,angle);
            Shot("crowd-urban");
            Check(junction && urban,"overlapping, stalled or missing pedestrians, step discontinuity or allocation");
        }

        // Sample shared sidewalks once. Count distinct routes in each 4 m cell,
        // without counting a bend in the same route twice.
        static void CountSharedPavement(LivingCitySurface view)
        {
            var uses=new Dictionary<(int,int),int>();
            var cells=new HashSet<(int,int)>();
            int sum=0;
            foreach(var path in view.Residents.Select(r=>r.Route).Distinct())
            {
                cells.Clear();
                for(float s=0;s<path.Length;s+=.5f)
                {
                    path.SampleLocal(s,0,out var at,out _,out _);
                    cells.Add((Mathf.FloorToInt(at.x/4),Mathf.FloorToInt(at.y/4)));
                }
                foreach(var cell in cells)
                {
                    uses.TryGetValue(cell,out int n);
                    uses[cell]=n+1;
                    sum++;
                }
            }
            Report($"ROUTES site={view.Site.Key} E{view.Plan.Era} A*={view.RouteSearches}/{view.RoutedPaths} " +
                $"residents={view.ResidentCount} 4m cells={uses.Count} references={sum} busiest={uses.Values.Max()}");
        }

        static bool SampleFootTraffic(string id,LivingCitySurface view,float angle)
        {
            CountSharedPavement(view);
            const int samples=300;
            const float dt=.10f;
            int n=view.ResidentCount;
            var last=new Vector3[n];
            var velocity=new Vector3[n];
            var onScreen=new bool[n];
            var moving=new bool[n];
            var stuck=new int[n];
            var groups=new int[n];
            var together=new int[n*n];
            var times=new double[samples];
            int seen=0,walk=0,hits=0,overlap=0,atRest=0,longest=0,longestStop=0,reverse=0;
            int crossed=0,waiting=0,maxGroup=0;
            float jump=0;
            long bytes=0;
            for(int tick=-30;tick<samples;tick++)
            {
                long mem=GC.GetAllocatedBytesForCurrentThread();
                long start=System.Diagnostics.Stopwatch.GetTimestamp();
                view.Tick(nav,demo.CityMaps,view.Site,angle,dt,view.Town,dt);
                long end=System.Diagnostics.Stopwatch.GetTimestamp();
                if(tick<0)continue;
                bytes+=GC.GetAllocatedBytesForCurrentThread()-mem;
                times[tick]=(end-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                Check(view.ResidentCount==n,"census changed during crowd sample");
                for(int i=0;i<n;i++)
                {
                    var r=view.Residents[i];
                    bool visible=r.Drawn && r.AtWork==null && !r.AtCourt && r!=view.Keeper &&
                        view.Frame.Viewport.Contains(view.Frame.Screen(r.Feet+Vector3.up*.8f));
                    bool walking=r.Motion==TownStreetMotion.Walk;
                    var delta=r.Feet-last[i];
                    bool step=visible && onScreen[i];
                    if(step)
                    {
                        jump=Mathf.Max(jump,delta.magnitude);
                        if(walking && moving[i] && Vector3.Dot(delta,velocity[i])<-.0036f)reverse++;
                    }
                    stuck[i]=step && walking && delta.sqrMagnitude<.0001f ? stuck[i]+1 : 0;
                    longestStop=Math.Max(longestStop,stuck[i]);
                    last[i]=r.Feet;
                    velocity[i]=step && walking && moving[i] ? delta : default;
                    onScreen[i]=visible;
                    moving[i]=walking;
                    if(!visible)
                    {
                        Array.Clear(together,i*n,i);
                        continue;
                    }
                    seen++;
                    if(walking)walk++;
                    if(r.Feet.y<.103f)
                    {
                        crossed++;
                        if(!walking)waiting++;
                    }
                    groups[i]=1;
                    bool close=false;
                    for(int j=0;j<i;j++)
                    {
                        int key=i*n+j;
                        float d=onScreen[j] ? (r.Feet-last[j]).sqrMagnitude : float.MaxValue;
                        if(d<4f){groups[i]++;maxGroup=Math.Max(maxGroup,++groups[j]);}
                        if(d>=.38f*.38f){together[key]=0;continue;}
                        longest=Math.Max(longest,++together[key]);
                        if(d<.23f*.23f)overlap++;
                        if(!moving[j] || !walking)atRest++;
                        close=true;
                    }
                    if(close)hits++;
                    maxGroup=Math.Max(maxGroup,groups[i]);
                }
            }
            Array.Sort(times);
            Report($"CROWD {id} seen={seen} average={seen/(float)samples:F1} walk={walk} close={hits} " +
                $"({100.0*hits/Math.Max(1,seen):F2}%) overlapPairs={overlap} stationaryPairs={atRest} " +
                $"maxClose={longest*dt:F1}s maxStillWalk={longestStop*dt:F1}s reverse={reverse} " +
                $"group2m={maxGroup} crossing={crossed} stoppedOnRoad={waiting} maxStep={jump:F3}m/{dt}s " +
                $"tick={times[150]:F3}/{times[285]:F3}ms alloc={bytes}B");
            return view.RoutedPaths<=22 && n<=240 && seen>10*samples && walk>.55f*seen && hits<.04f*seen &&
                jump<.40f && waiting==0 && bytes==0;
        }
    }
}
#endif
