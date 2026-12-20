using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Only the district under the cursor may prepare detached buffers
        // and one unbound prototype per frame. Actors, draw submissions,
        // navigation and simulation still require an active street.
        internal const float ApproachPpm=.50f;
        sealed class ApproachMesh
        {
            internal Mesh Model;
            internal bool Done;
#if UNITY_EDITOR
            internal double MakeMs,UploadMs;
#endif
        }
        sealed class Approach
        {
            internal CityViewResult Plan;
            internal int Key;
            internal Vector3 Centre;
            internal float Radius,DetailRadius;
            internal CityStreetJoin[] Joins;
            internal CityParcelIndex Parcels;
            internal Task<CityStreetPaving> Bed,Detail;
            internal readonly ApproachMesh CoarseMesh=new(),DetailMesh=new();
            internal bool Reserved,Rejected;
            internal PavementSurvey Footpaths;
            internal EntranceArt Art;
            internal PlazaSurvey Plaza;
            internal WallEntrance Walls;
            internal bool WallsDone;
            internal int ExtraBytes,MeadowSteps;
            internal bool Complete=>(Bed?.IsCompleted??true) && (Detail?.IsCompleted??true);
            internal static long Size(Task<CityStreetPaving> job)=>job?.IsCompletedSuccessfully==true ? job.Result.StagingBytes : 0;
        }
        Approach districtAhead;
        Task retiringApproach;
        float nextApproach;
#if UNITY_EDITOR
        internal int ApproachHits {get;private set;}
        internal int ApproachRequests {get;private set;}
#endif

        void DropApproach()
        {
            var old=districtAhead;
            if(old==null)return;
            districtAhead=null;
            old.Footpaths=null;
            ReleaseModel(old.CoarseMesh.Model);
            ReleaseModel(old.DetailMesh.Model);
            old.Art?.ReleaseSkyline(this);
            old.Walls?.Release(this);
            if(old.Art?.Work!=null)
            {
                retiringModel=old.Art.Release();
                TraceEntrance(old.Key,"cancelled",null,0);
            }
            if(old.Reserved)streetBuffers.Unhold();
            // A fast pan can abandon a running job. Drain the buffers on
            // completion and do not fill the worker queue with more previews.
            if(!old.Complete)
                retiringApproach=Task.WhenAll((Task)old.Bed??Task.CompletedTask,(Task)old.Detail??Task.CompletedTask);
            RecycleBake(old.Bed);
            RecycleBake(old.Detail);
        }

        void ReserveApproach(Approach job)
        {
            if(job.Reserved || job.Rejected || !job.Complete)return;
            long bed=Approach.Size(job.Bed),detail=Approach.Size(job.Detail);
            if(!streetBuffers.Hold(bed+detail,job.ExtraBytes))
            {
                // On a very large map keep just the first wheel step.
                RecycleBake(job.Detail);
                job.Detail=null;
                if(!streetBuffers.Hold(bed,job.ExtraBytes))
                {
                    // Retain the identity, not the oversized streams. A
                    // stationary camera must not repeat a rejected job.
                    RecycleBake(job.Bed);
                    job.Bed=null;
                    job.Rejected=true;
                    job.Walls?.Release(this);
                    job.Walls=null;
                    return;
                }
            }
            job.Reserved=true;
        }

        // The street ruler already identifies a direct visit. Use at most
        // two spare pending-map frames, leaving the one-model slot to the
        // houses first. An immediate entry still draws on demand.
        void PreviewMeadow(Approach job,float ppm)
        {
            if(job.MeadowSteps>=2 || job.Art?.Regional!=false || job.Rejected || trees==null || ppm<2.15f ||
                ppm>=5.3f || modelFrame==Time.frameCount || pendingDestroy.Count!=0 ||
                Time.unscaledDeltaTime>.010f)return;
            try
            {
                if(trees.PrimeEntryGrass(job.MeadowSteps++==0))BuiltModel();
                else job.MeadowSteps=2;
            }
            catch(Exception ex)
            {
                job.MeadowSteps=2;
                Debug.LogWarning("Meadow preview will retry on entry. "+ex.Message);
            }
        }

        // The immutable survey is already charged to the camera's 64 MiB
        // high-memory pool. Bound the additional unbound GPU payload by
        // the same list capacities (excluding driver overhead).
        // Keep the original lists for live bridges and for a missed hand-off.
        // Use different idle frames for native copies and the driver upload.
        void PreviewPaving(Approach job)
        {
            if(!job.Reserved || job.ExtraBytes==0 || job.Plan.Era<4 || plan!=null ||
               modelFrame==Time.frameCount || pendingDestroy.Count!=0 || Time.unscaledDeltaTime>.010f)return;
            bool low=!job.CoarseMesh.Done && job.Bed?.IsCompletedSuccessfully==true;
            if(!low && (job.DetailMesh.Done || job.Detail?.IsCompletedSuccessfully!=true))return;
            var slot=low?job.CoarseMesh:job.DetailMesh;
            BuiltModel();
#if UNITY_EDITOR
            double started=Time.realtimeSinceStartupAsDouble;
#endif
            try
            {
                if(!slot.Model)
                {
                    slot.Model=new Mesh{hideFlags=HideFlags.DontSave};
                    var sheet=low?job.Bed:job.Detail;
                    using(createStreetMesh.Auto()) sheet.Result.CreateMesh(slot.Model);
#if UNITY_EDITOR
                    slot.MakeMs=(Time.realtimeSinceStartupAsDouble-started)*1000d;
#endif
                    return;
                }
                using(uploadStreetMesh.Auto()) slot.Model.UploadMeshData(true);
#if UNITY_EDITOR
                slot.UploadMs=(Time.realtimeSinceStartupAsDouble-started)*1000d;
#endif
            }
            catch(Exception ex)
            {
                ReleaseModel(slot.Model);
                slot.Model=null;
                Debug.LogWarning("Pavement preview will retry on entry. "+ex.Message);
            }
            slot.Done=true;
        }

        void ApproachCity(FlatScrollNavigator nav,CityMapLayer maps,TownSite focus,TownSettlement town,
            CityViewResult next,float ppm)
        {
            if(ppm<ApproachPpm || !nav.IsFlat || nav.IsAtlas || !surface || !composite ||
               districtOwner!=null || nav.ParchmentSceneryWeight<=0)
            {
                DropApproach();
                return;
            }
            int key=focus.Key;
            CityParcelIndex parcels=null;
            if(next==null)next=maps.PendingStreets(key,out parcels);
            else if(next.Era>=5)parcels=maps.Access(key)?.Parcels;
            if(next==null || next.City.Contracts!=null || next.City.Graph.Edges.Count<180)
            {
                DropApproach();
                return;
            }
            if(districtAhead is Approach job)
            {
                if(job.Key!=key || job.Plan!=next || job.Parcels!=parcels)DropApproach();
                else
                {
                    ReserveApproach(job);
                    if(!nav.IsPointerDragging && !nav.IsZoomMoving)
                    {
                        double started=Time.realtimeSinceStartupAsDouble;
                        PreviewEntrance(job);
                        PreviewMeadow(job,ppm);
                        if(Time.realtimeSinceStartupAsDouble-started<.001)
                        {
                            if(next.Era<4)PreviewBends(job,focus,town,maps,ppm);
                            else PreviewPaving(job);
                        }
                    }
                    // Sample only the close-up's detached value data. The
                    // current shore, actual bridges and both lists must still
                    // match on activation. A* nodes belong to the live view.
                    if(job.Reserved && job.Detail?.IsCompletedSuccessfully==true && town!=null &&
                       next.Era>=4 && town.TerrainProbeOverride==null && job.Detail.Result.Footways.Count>=512)
                    {
                        job.Footpaths??=new PavementSurvey(this,job.Detail.Result,next,town,job.Centre);
                        job.Footpaths.Advance(this,false,town);
                        if(job.ExtraBytes>0 && !nav.IsPointerDragging && !nav.IsZoomMoving)
                            job.Footpaths.ReserveRegionalWalks();
                    }
                }
            }
            if(Time.unscaledTime<nextApproach || retiringApproach?.IsCompleted==false)return;
            if(retiringApproach!=null){_=retiringApproach.Exception;retiringApproach=null;}
            nextApproach=Time.unscaledTime+.16f;
            if(SystemInfo.processorCount<6 || SystemInfo.systemMemorySize<8192)return;
            var view=new CityStreetFrame(nav,camera,focus,ppm);
            connected.Clear();
            Roads?.StreetConnections(key,connected);
            if(districtAhead!=null)
            {
                var delta=districtAhead.Centre-view.Centre;
                if(Matches(districtAhead.Joins) && Mathf.Max(Mathf.Abs(delta.x),Mathf.Abs(delta.z))<144f)return;
                DropApproach();
                if(retiringApproach!=null)return;
            }

            float across=view.Radius*ppm;
            float limit=next.Era<4?1600f:1120f;
            bool direct=ppm>=StartPpm;
            float reach=Mathf.Min(direct?view.Radius:across/2.35f,limit);
            if(retainedSheet!=null)
            {
                // A recently exited city already has an immediately usable
                // sheet. Never evict it just because the wheel reversed.
                if(retainedSheet.Miss(key,next,connected,parcels,view.Centre,reach)==null)return;
                streetBuffers.Unhold();
                retainedSheet.Data.ReturnStaging();
                retainedSheet=null;
            }

            var joins=connected.ToArray();
            var at=new CityPoint(view.Centre.x,view.Centre.z);
            var storage=streetBuffers??=new CityStreetPaving.StagingPool();
            // On a direct jump the target is already known. On a regional
            // approach cover the first wheel notch and a compact close-up.
            float radius=direct?Mathf.Max(510,reach+240):Mathf.Min(limit,across/StartPpm)+96;
            float detail=direct?radius:Mathf.Max(510,Mathf.Min(limit,across/FinePavingPpm)+240);
            bool roomy=SystemInfo.processorCount>=10 && SystemInfo.systemMemorySize>=16384 &&
                       SystemInfo.graphicsMemorySize>=4096;
            var proposal=new Approach { Key=key,Plan=next,Centre=view.Centre,Radius=radius,
                DetailRadius=detail,Joins=joins,Parcels=parcels,ExtraBytes=roomy?32*1024*1024:0 };
            Action<System.Collections.Generic.IReadOnlyList<CityYard>> survey=null;
            if(next.Era>=1 && next.Era<=5 && pendingDestroy.Count<=ReleasesPerFrame)
            {
                var culture=focus.ArchitectureFamily??focus.Family??"";
                proposal.Art=new EntranceArt(view,PreviewBank(culture,next.Era),
                    skylineSheet?.Matches(focus,next,culture)==true?null:focus,next);
                if(direct && ppm>=2.15f && ppm<5.3f)
                {
                    proposal.Plaza=new PlazaSurvey(view,next.Era);
                    survey=proposal.Plaza.Capture;
                }
                TraceEntrance(key,"begin",null,0);
            }
            if(ppm<FinePavingPpm)
                proposal.Bed=Task.Run(()=>CityStreetPaving.Bake(next.City,next.Layout,at,radius,joins,key,storage,parcels,true,
                    surveyedYards:survey));
            if(ppm>=FinePavingPpm || !direct && roomy && next.Era>=4)
                proposal.Detail=Task.Run(()=>CityStreetPaving.Bake(next.City,next.Layout,at,detail,joins,key,storage,parcels,false,
                    surveyedYards:survey));
            districtAhead=proposal;
#if UNITY_EDITOR
            ApproachRequests++;
#endif
        }

        bool ApproachFits(CityViewResult snapshot,int key,CityParcelIndex index,Vector3 centre,float radius,float reach)
        {
            var old=districtAhead;
            if(old==null || old.Plan!=snapshot || old.Key!=key || old.Parcels!=index || !Matches(old.Joins))return false;
            var delta=centre-old.Centre;
            return Mathf.Max(Mathf.Abs(delta.x),Mathf.Abs(delta.z))+reach<=radius-64f;
        }

        Task<CityStreetPaving> TakeApproach(CityViewResult snapshot,bool low,float reach)
        {
            var old=districtAhead;
            if(old==null)return null;
            var task=low?old.Bed:old.Detail;
            float radius=low?old.Radius:old.DetailRadius;
            if(task==null || task.IsFaulted || task.IsCanceled ||
                !ApproachFits(snapshot,site.Key,bakingParcels,frame.Centre,radius,reach))
            {
                DropApproach();
                return null;
            }
            if(low && old.Walls?.Matches(site,snapshot,family)==true && wallEntrance==null)
            {
                wallEntrance=old.Walls;
                old.Walls=null;
            }
            // The selected mesh belongs to this exact task, checked above.
            // An interrupted preview can still finish uploading on demand.
            var mesh=low?old.CoarseMesh:old.DetailMesh;
            arrivingBed=mesh.Model;
            arrivingUploaded=mesh.Done && arrivingBed;
            mesh.Model=null;
            if(low)old.Bed=null;
            else
            {
                upcomingPavement=old.Footpaths;
                old.Detail=null;
            }
            DropApproach();
            bakingAt=old.Centre;
            bakingCoverage=radius;
#if UNITY_EDITOR
            ApproachHits++;
#endif
            return task;
        }
    }
}
