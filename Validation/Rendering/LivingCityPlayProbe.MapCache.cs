// -cityMode MapCache. Drive the live scheduler with a fixed rank order and
// a separate, hidden map. The real application keeps its own district covers.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        internal async Task ValidateMapCache(TownSite site, FlatScrollNavigator nav, float angle, Action<string> report)
        {
            var town=new TownSettlement(site.Name,Vector2.zero,true,false,site.Key)
                { TerrainProbeOverride = p=>UrbanTerrainKind.DryFlat };
            var padding=new TownSite(int.MinValue,0,"","",false,0,default);
            var near=new[]{site};
            var edge=Enumerable.Repeat(padding,MaxNear).Append(site).ToArray();
            void Draw(TownSite[] order,float now=1) =>
                this.Draw(nav,order,_=>town,near,_=>true,null,angle,now);
            void Require(bool ok,string reason)
            {
                if (!ok)throw new InvalidOperationException(reason);
            }
            async Task<Painted> Scheduled(TownSite[] order,float now=1)
            {
                float deadline=Time.realtimeSinceStartup+25;
                do
                {
                    Draw(order,now);
                    var entry=entries[site.Key];
                    if(entry.Task!=null)
                    {
                        var job=await entry.Task;
                        if(job.Error!=null)throw job.Error;
                        return job;
                    }
                    Require(!entry.Failed && Time.realtimeSinceStartup<deadline,"city sheet not requested");
                    await Awaitable.NextFrameAsync();
                }while(true);
            }
            async Task Publish(TownSite[] order,float now=1)
            {
                var entry=entries[site.Key];
                for(int i=0;i<32 && entry.Task!=null;i++)
                {
                    Draw(order,now);
                    await Awaitable.NextFrameAsync();
                }
                Require(!entry.Failed && entry.Task==null && entry.Far,"unfinished sheet");
            }

            var first=await Scheduled(edge);
            await Publish(edge);
            var e=entries[site.Key];
            Require(!e.Near && e.Kept==null && first.Near==null,"far-only town leaked into the near view");
            var far=e.Far;
            var revision=StreetRevision;
            var updates=far.updateCount;
            var originalAccess=e.Access;
            var originalPaving=e.Paving;
            var originalPlan=edgePlan?.Result;
            var detail=await Scheduled(near);
            bool samePlan=originalPlan!=null && originalPlan==detail.Result;
            bool skippedFar=detail.Far==null;
            var plan=detail.Result;
            var expected=await Task.Run(()=>Premultiply(CityMapRaster.Render(plan.City,plan.Layout,NearSize,
                CityMapRaster.Extent(plan.City),true)));
            Require(detail.Near.SequenceEqual(expected),"promotion changed near pixels");
            await Publish(near);
            bool stable=StreetRevision==revision && originalAccess==e.Access && originalPaving==e.Paving &&
                e.Far==far && far.updateCount==updates && e.Kept==plan && e.Near && e.NearSize==NearSize;
            report($"EDGE samePlan={samePlan} skippedFar={skippedFar} stable={stable} pixels={expected.Length}");

            // This whole wheel sweep rounds to a single half-octave key.
            e.Mat=new Material(shader);
            float ppm=nav.CityWindowPixels*.68f/64;
            void Focus(float p)
            {
                bool uploaded=false;
                FocusWindow(nav,e,p,ref uploaded);
            }
            for(int i=0;i<8;i++)Focus(ppm*(1+i*.01f));
            bool deferred=windowTask==null;
            for(int i=0;i<5;i++)Focus(ppm*1.07f);
            Require(windowTask!=null && pending.Half==64,"settled detail window not requested");
            await windowTask;
            for(int i=0;i<20 && windowTask!=null;i++)
            {
                Focus(ppm*1.07f);
                await Awaitable.NextFrameAsync();
            }
            report($"WINDOW deferred={deferred} displayed={WindowTown} half={WindowHalf:F1}");
            Require(WindowTown==site.Key && WindowHalf==64 && !windowFailed,"stationary window never published");
            Require(samePlan && skippedFar && stable,"rank promotion rebuilt the plan or the published street sheet");
            Require(deferred,"moving zoom painted a transient window");

            // Returning an intact near texture needs neither a repaint nor a new graph.
            Draw(edge,5);
            Require(e.Kept==null && edgeTown==e && edgePlan.Result==plan,"demoted plan leaked or disappeared");
            Draw(near,5);
            Require(e.Kept==plan && e.Task==null && edgeTown==null && StreetRevision==revision,
                "restoring both warm sheets scheduled a repaint");

            // Lose the old near texture. Change the terrain during an actual strip upload.
            Draw(edge,9);
            UnityEngine.Object.Destroy(e.Near);
            e.Near=null;
            e.WantNear=false;
            var replacement=await Scheduled(near,9);
            Require(replacement.Result==plan && replacement.Far==null,"lost texture invalidated the street graph");
            if(CityMapTextureUpload.Supported)
            {
                Draw(near,9);
                Require(e.Upload!=null && e.Near==null,"a partial texture became visible");
            }
            town.TerrainProbeOverride=p=>p.x>200?UrbanTerrainKind.River:UrbanTerrainKind.DryFlat;
            var refreshed=await Scheduled(near,9);
            Require(refreshed.Far!=null && refreshed.Result!=plan && e.Upload==null && e.Far==far &&
                e.Access==originalAccess && e.Near==null,"terrain change adopted an obsolete upload");
            await Publish(near,9);
            Require(e.Access!=originalAccess && e.Kept==refreshed.Result,"new terrain did not replace the district");

            async Task Redraw(string cause,Action change,bool sameGraph=false)
            {
                var old=e.Kept;
                var access=e.Access;var paving=e.Paving;
                var published=StreetRevision;
                var sheet=e.Far;var version=sheet.updateCount;
                change();
                var job=await Scheduled(near,9);
                Require(job.Far!=null && job.Near!=null && (old==job.Result)==sameGraph,
                    cause+" did not invalidate the right sheets");
                await Publish(near,9);
                Require(e.Kept==job.Result && e.NearSize==NearSize && e.ShownSiege==job.Siege &&
                    (sheet!=e.Far || e.Far.updateCount>version),cause+" did not publish both replacement sheets");
                // Siege damage changes the paint but not the surveyed pavement.
                // A colour-only replacement must preserve every route and access
                // reference, while physical changes have to invalidate all three.
                Require((e.Access==access)==sameGraph && (e.Paving==paving)==sameGraph &&
                    (StreetRevision==published)==sameGraph,cause+" invalidated the wrong road geometry");
            }
            await Redraw("street revision",()=>town.NeighborRevision++);
            // Previous far and near pictures came from the other capital state.
            // The phase and population stay identical throughout this transition.
            e.TaskCapital=!e.Capital;
            e.NextCheck=0;
            var capital=await Scheduled(edge,9);
            Require(capital.Far!=null && capital.Near==null,"capital change skipped its far repaint");
            await Publish(edge,9);
            Require(!e.Near && !e.WantNear && e.Kept==null && edgeTown==e,
                "the near texture survived a capital-only change");
            var promoted=await Scheduled(near,9);
            Require(promoted.Far==null,"new capital sheet redrawn on promotion");
            await Publish(near,9);
            await Redraw("population",()=>e.Step=++e.History[6]);
            await Redraw("era",()=>e.Era--);
            await Redraw("works",()=>e.Facilities=CityFacilitySnapshot.Capture(null,null,false));
            await Redraw("siege",()=>{
                e.Marks=new CitySiegeMarks { UnderAttack=true, Damage=3 };
                e.Siege=e.Marks.Signature;
            },true);
            report($"INVALIDATED terrain=1 streets=1 capital=1 population=1 era=1 works=1 siege=1 strips={CityMapTextureUpload.Supported}");

            await Scheduled(edge,13);
            await Publish(edge,13);
            Require(edgeTown==e && edgePlan.Result!=null,"edge cache empty before departure");
            var empty=Array.Empty<TownSite>();
            Draw(empty,13.6f);
            Require(edgeTown==null && edgePlan==null && e.Far && entries.Count==1,
                "hidden entry retained its edge plan or lost its far map too soon");
            Draw(empty,34);
            Require(entries.Count==0,"far map outlived the normal cache interval");
            report("EXPIRED edge=.6s sheet=21s");
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckMapCache()
        {
            app.SetFieldSaveTestPause(true);
            var era=CityMapLayer.PreviewEra;
            try
            {
                CityMapLayer.PreviewEra=3;
                float angle=Mathf.PI*2/app.World.Width;
                await CentreOn(site.Location,angle/site.Scale*2.35f);
                using var maps=new CityMapLayer(demo.transform);
                await maps.ValidateMapCache(site,nav,angle,Report);
            }
            finally { CityMapLayer.PreviewEra=era; }
        }
    }
}
#endif
