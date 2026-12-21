// Stand-alone first-visit measurements. Drive measures the subsequent
// gesture, not the seconds a player waits for the first visible houses.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        internal string CheckStreetModels(int key,bool requireFlag)
        {
            var entry=entries[key];
            string family=entry.Site.ArchitectureFamily??entry.Site.Family??"";
            var current=sizes[family];
            var exact=CityViewStage.MeasureModels(family);
            if(!current.Width.SequenceEqual(exact.Width) || !current.Depth.SequenceEqual(exact.Depth))
                throw new InvalidOperationException("Incomplete building footprints for "+family);
            var p=entry.Last;
            string label=$"ENTRY MODELS #{key} {family} batches={p?.ModelBatches} cpu={p?.ModelCpu:F3}ms peak={p?.ModelPeak:F3}ms";
            if(p is { ModelStart:true, ModelBatches:<9 })
                throw new InvalidOperationException("A single model survey blocked publication "+label);
            if(p?.Flag!=null)
            {
                var city=entry.Site.City;
                var owner=city.World.Chronicle.ActiveForRealm(city.Realm.Id);
                if(owner?.Alive!=true || owner.RealmId!=city.Realm.Id ||
                    !ReferenceEquals(p.Flag,EmpireCraft.Core.PolityFlags.FlagOf(city.World,owner.PolityId)))
                    throw new InvalidOperationException("The map prepared a different standard for "+key);
                label+=$" flagWorker={p.FlagMs:F3}ms";
            }
            else if(requireFlag)throw new InvalidOperationException("A first gate would load the flag kit on the rendering thread");
            return label;
        }

        internal bool CheckStreetUploadRecovery(int key)
        {
            // A detached entry borrows the real published picture. Failure
            // may recycle the strips, never invalidate or overwrite the map.
            var original=entries[key];
            var test=new Entry{Site=original.Site,Far=original.Far,Access=original.Access,Kept=original.Kept,
                Initial=new FirstSheet(),PublishedFirstFar=true,WantNear=true,TaskNearSize=NearSize};
            PrintFailed(test);
            return test.Far && test.Far==original.Far && test.Kept==original.Kept && test.Access==original.Access &&
                !test.PublishedFirstFar && test.Initial==null &&
                !NeedsPrint(test,true,NearSize,false,test.RetryAfter-.1f) &&
                NeedsPrint(test,true,NearSize,false,test.RetryAfter) &&
                NeedsPrint(test,true,NearSize,true,test.RetryAfter-1);
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal string ApproachInfo=>districtAhead is Approach a ?
            $"site={a.Key} coarse={Approach.Size(a.Bed)} radius={a.Radius:F0} detail={Approach.Size(a.Detail)} fineRadius={a.DetailRadius:F0} reserved={a.Reserved} "+
            $"coarseReady={a.CoarseMesh.Done && a.CoarseMesh.Model} coarseMakeMs={a.CoarseMesh.MakeMs:F3} coarseUploadMs={a.CoarseMesh.UploadMs:F3} "+
            $"detailReady={a.DetailMesh.Done && a.DetailMesh.Model} detailMakeMs={a.DetailMesh.MakeMs:F3} detailUploadMs={a.DetailMesh.UploadMs:F3}":"empty";
        internal bool HasApproach=>districtAhead!=null;
        internal bool StagedFor(CityViewResult expected)=>districtAhead?.Plan==expected && districtAhead!=null;
        internal bool CheckApproachIdentity(CityViewResult snapshot,int key)
        {
            var old=districtAhead;
            if(old==null || old.Rejected || !old.Reserved || !old.Complete || old.Bed==null)return false;
            var at=old.Centre;
            bool Match(CityViewResult plan,int town,CityParcelIndex index,Vector3 centre)=>
                ApproachFits(plan,town,index,centre,old.Radius,100);
            if(!Match(snapshot,key,old.Parcels,at) || Match(new CityViewResult(),key,old.Parcels,at) ||
               Match(snapshot,key+1,old.Parcels,at) || Match(snapshot,key,new CityParcelIndex(),at) ||
               Match(snapshot,key,old.Parcels,at+Vector3.right*old.Radius))return false;
            connected.Add(default);
            try { if(Match(snapshot,key,old.Parcels,at))return false; }
            finally { connected.RemoveAt(connected.Count-1); }
            foreach(var slot in new[]{old.CoarseMesh,old.DetailMesh})
                if(slot.Model && (slot.Done==slot.Model.isReadable || slot.Model==streetBed || slot.Model==alternateBed))return false;
            return Approach.Size(old.Bed)+Approach.Size(old.Detail)<=32L*1024*1024+old.ExtraBytes;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Compare the direct-jump survey to the uncombined water and terrain
        // rules after the shot. This never runs inside timed entry frames.
        static void CheckStreetGround(CityGrowth city,int key)
        {
            if(city.Era<4)return;
            Check((city.Site.Terrain as ICityRoadSurvey)?.StreetGround is ICityStreetGround,
                "modern road survey missing for "+key);
            var ground=(ICityStreetGround)((ICityRoadSurvey)city.Site.Terrain).StreetGround;
            int samples=0,open=0,water=0,blocked=0;
            void Sample(double x,double y)
            {
                var p=new CityPoint(x,y);
                bool wet=ground.IsWater(x,y);
                bool stop=ground.StopRoad(x,y);
                Check(ground.BlocksStreet(x,y)==(wet || stop) &&
                    city.Graph.Blocked(x,y)==(!city.Field.Inside(p) || wet || stop),
                    "combined street ground disagreed with the full survey");
                samples++;
                if(wet)water++;
                else if(stop)blocked++;
                else open++;
            }
            // Include the three panel scales and both sides of a grid seam.
            foreach(double x in new[]{-8192d,-2048,-512,-8,0,8,512,2048,8192})
            foreach(double e in new[]{-1e-8,0,1e-8})
            {
                Sample(x+e,-32);
                Sample(32,x+e);
            }
            for(int i=-28;i<=28;i++)
            for(int j=-28;j<=28;j++)Sample(i*57.3,j*45.1);
            foreach(var edge in city.Graph.Edges)
            {
                if(!edge.Alive || !edge.Bridge)continue;
                var p=CityPoint.Lerp(city.Graph.PA(edge),city.Graph.PB(edge),.5);
                Sample(p.X,p.Y);
            }
            Check(open>0 && water+blocked>0,"missing boundary samples");
            Report($"ENTRY GROUND #{key} samples={samples} clear={open} water={water} other={blocked}");
        }

        static async Task CheckStreetEntry()
        {
            int sync=QualitySettings.vSyncCount,cap=Application.targetFrameRate;
            bool publish=CityMapLayer.MeasurePublications;
            var original=site;
            try
            {
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                app.SetFieldSaveTestPause(true);
                CityMapLayer.MeasurePublications=true;
                float angle=Mathf.PI*2/app.World.Width;
                var catalogue=new TownSiteCatalog(original.City.World);
                catalogue.Refresh();
                var cities=catalogue.Sites.Where(s=>!s.Village && s.Scale>0 && s.Key!=original.Key)
                    .OrderByDescending(s=>s.Population).ToList();
                var stations=new[]{original}.Concat(cities.Take(3)).ToArray();
                Check(stations.Length==4,"not enough cities");
                Report($"ENTRY {cam.pixelWidth}x{cam.pixelHeight} {SystemInfo.processorType}");
                bool large=SystemInfo.processorCount>=10 && SystemInfo.systemMemorySize>=16384 &&
                    SystemInfo.graphicsMemorySize>=4096 && cam.pixelWidth==1600 && cam.pixelHeight==900;
                for(int i=0;i<stations.Length;i++)
                {
                    site=stations[i];
                    int era=CityMapLayer.PreviewEra=i==1?2:5;
                    float unit=angle/(site.Scale*CityViewTerrain.TownMetresPerCityMetre);
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    bool local=i>=2;
                    int key=site.Key;
                    if(local)
                    {
                        await CentreOn(site.Location,unit*.72f);
                        await Wait(()=>demo.CityMaps?.HasNear(key)==true && demo.CityMaps.StreetPlan(key)?.Era==era,
                            "completed paper map "+key,120);
                        // A regular approach from the regional camera. No
                        // street actors may appear behind the regional map.
                        double hold=Time.realtimeSinceStartupAsDouble;
                        while(Time.realtimeSinceStartupAsDouble-hold<.85)
                        {
                            Check(!demo.InStreets && demo.Streets?.ValidationFootpaths!=true &&
                                demo.Streets?.ValidationTransit==null && !(demo.Streets?.ResidentCount>0),
                                "3D actors or routes took over the regional view");
                            await Awaitable.NextFrameAsync();
                        }
                    }
                    if(local)
                    {
                        Report($"STAGED {key} {demo.Streets.ApproachInfo}");
                        if(large)Check(demo.Streets.CheckApproachIdentity(demo.CityMaps.StreetPlan(key),key),
                            "stale layout, site, parcel index, link or camera accepted for "+key);
                    }
                    int hits=demo.Streets?.ApproachHits??0;
                    var frames=new List<double>(2048);
                    var timings=new List<LivingCitySurface.StreetTiming>(2048);
                    // Diagnostic pass only. Retain the ordinary timing run
                    // without per-frame recorder reads for the full drive.
                    using var counters=Mode=="TraceEntry" ? new FrameCounters(local?128:1024,key,local?"approach":"direct") : null;
                    using var firstMeasures=new FirstMeasures();
                    using var meter=new LivingCitySurface.StreetMeter(demo.Streets,nav,cam);
                    double start=Time.realtimeSinceStartupAsDouble,previous=start;
                    double map=-1,plan=-1,paved=-1,houses=-1,full=-1;
                    float desired=i==3?5f:2.35f;
                    nav.BeginTownView(site.Location,unit*desired,app.CalendarDay);
                    float firstMetres=nav.CityMetresPerTile,firstPixels=nav.PixelsPerTile;
                    var firstForward=cam.transform.forward;
                    int count=0;
                    while(full<0)
                    {
                        await Awaitable.NextFrameAsync();
                        double now=Time.realtimeSinceStartupAsDouble,ms=(now-start)*1000;
                        frames.Add((now-previous)*1000);
                        timings.Add(meter.Take());
                        firstMeasures.Record(timings[timings.Count-1]);
                        counters?.Record(frames.Count-1);
                        previous=now;
                        Check(ms<120000,"entry timeout "+key);
                        if(map<0 && demo.CityMaps?.Ready(key)==true)map=ms;
                        if(plan<0 && demo.CityMaps?.StreetPlan(key)?.Era==era)plan=ms;
                        var street=demo.Streets;
                        if(street?.Site?.Key!=key || street.Plan?.Era!=era)continue;
                        if(street.Paved && paved<0)paved=ms;
                        if(!demo.InStreets || street.HousesDrawn==0)continue;
                        if(houses<0)houses=ms;
                        count=street.HousesDrawn;
                        if(street.StreetOpacity>=.999f)full=ms;
                    }
                    counters?.Save(frames.ToArray());
                    firstMeasures.Publish(key);
                    CheckFirstRuler(key,unit,desired,firstMetres,firstPixels,firstForward);
                    Check(plan>=0 && paved>=plan && houses>=paved && count>0,
                        "housing was displayed without the published survey and pavement");
                    Check(ReferenceEquals(demo.CityMaps.StreetPlan(key),demo.Streets.Plan),"street and map used different plans");
                    Transition(key,local?"approach":"direct",frames.ToArray(),timings.ToArray());
                    frames.Sort();
                    Report($"ENTRY #{key} {site.Name} E{era} pop={site.Population} from={(local?"region":"direct")} ppm={desired:F2} "+
                        $"map={map:F1} plan={plan:F1} paved={paved:F1} houses={houses:F1} opaque={full:F1} ms roofs={count} "+
                        $"frames={frames.Count} p95={frames[(int)((frames.Count-1)*.95)]:F2} worst={frames.Last():F2}");
                    if(desired>=4.5f)
                    {
                        int rows=timings.Sum(t=>t.walkRows);
                        Report($"WALKS #{key} rows={rows} slices={timings.Sum(t=>t.walkSlices)} nodes={timings.Sum(t=>t.walkNodes)}");
                        if(local && large)Check(rows>0 && timings.Sum(t=>t.walkSlices)>0,
                            "close-up discarded the prepared pedestrian survey");
                    }
                    if(local && large)Check(demo.Streets.ApproachHits==hits+1,
                        "completed approach was baked again on street entry "+key);
                    Check(!demo.Streets.HasApproach,"entry retained an unused speculative sheet "+key);
                    await Wait(()=>demo.CityMaps.HasNear(key),"full resolution "+key,90);
                    Check(demo.CityMaps.CheckStreetUploadRecovery(key),"a failed near upload stranded the town");
                    await Frames(30);
                    Report($"TIMING #{key} {demo.CityMaps.MapTiming(key)} approach={demo.Streets.ApproachHits}/{demo.Streets.ApproachRequests} retained={demo.Streets.SheetBytes}");
                    Check(demo.Streets.HousesDrawn>0 && demo.Streets.Site?.Key==key &&
                        ReferenceEquals(demo.CityMaps.StreetPlan(key),demo.Streets.Plan),"lost published plan during texture handover");
                    Report(demo.CityMaps.CheckStreetModels(key,i==0 && large));
                    Report(demo.Streets.CheckEntranceArt(key,large && i==0));
                    Report(demo.Streets.CheckLotArrival());
                    Shot("entry-"+key);
                    if(Mode=="Amenities")CheckStreetGround(demo.Streets.Plan.City,key);
                    if(Mode=="Amenities" && local)await InspectNeighbourhood(unit,angle,i==3);
                    await CentreOn(site.Location,unit*.68f);
                    await Wait(()=>!demo.InStreets && demo.Streets.Plan==null,"release after entry "+key,10);
                }
                if(large)
                {
                    // Depart in the middle of an unobserved bake. Switch era
                    // on the same ground without loading any street actors.
                    int key=site.Key;
                    float unit=angle/(site.Scale*CityViewTerrain.TownMetresPerCityMetre);
                    var latest=demo.CityMaps.StreetPlan(key);
                    await Wait(()=>demo.Streets.StagedFor(latest),"new visit after detail exit",6);
                    demo.Streets.Hide();
                    Check(!demo.Streets.HasApproach,"hide kept an active preview");
                    await CentreOn(site.Location,unit*.34f);
                    await Frames(6);
                    Check(!demo.InStreets && !demo.Streets.HasApproach,"left the district with a stale approach");
                    await CentreOn(site.Location,unit*.72f);
                    await Wait(()=>demo.Streets.StagedFor(latest),"approach after hide",8);
                    CityMapLayer.PreviewEra=2;
                    await Wait(()=>demo.CityMaps.HasNear(key) && demo.CityMaps.StreetPlan(key)?.Era==2,"changed map",90);
                    await Wait(()=>demo.Streets.StagedFor(demo.CityMaps.StreetPlan(key)),"new survey in place",10);
                    Check(!demo.Streets.StagedFor(latest) && !demo.InStreets,"preview survived an era change");
                    await CentreOn(original.Location,unit*.34f);
                    await Wait(()=>!demo.Streets.HasApproach,"district release",8);
                    Report("REJECT previous site, council plan, parcel index, road joins and bounds. Hide, pan, era, upload retry PASS");
                    CheckFirstRulerCancellation(original);
                }
            }
            finally
            {
                site=original;
                QualitySettings.vSyncCount=sync;
                Application.targetFrameRate=cap;
                CityMapLayer.MeasurePublications=publish;
                CityMapLayer.PreviewEra=-1;
            }
        }
    }
}
#endif
