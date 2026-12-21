using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Material paving;
        Mesh streetBed, bridgeCasters, openGround;
        Mesh alternateBed,alternateCasters;
        Mesh arrivingBed;
        bool arrivingUploaded;
        bool bedLow,bakingLow,bakingLodOnly;
        const float FinePavingPpm=4.5f;
        int warmPavingAt;

        // Position + normal + colour + metre, pavement and marking UVs.
        // Bound the actual payload including the worst-case 32-bit indices,
        // not a vertex proxy that rejects medium districts with full bevels.
        static long SpareBytes(Mesh bed,Mesh cast) =>
            60L*bed.vertexCount+4L*bed.GetIndexCount(0)+
            (cast ? 12L*cast.vertexCount+4L*cast.GetIndexCount(0) : 0);
        // A 25,000-footway capital needs about 23.6 MiB including the
        // bridge caster. Keep just one opposite LOD on the focused sheet.
        // Otherwise the warmed mesh is thrown away and baked again at 4.5.
        static long SpareBudget => (SystemInfo.graphicsMemorySize>=4096 ? 24L : 20L)*1024*1024;
        static bool FitsSpare(Mesh bed,Mesh cast) => bed && SpareBytes(bed,cast)<=SpareBudget;

        void ReleaseAlternateBed()
        {
            if(alternateBed)ReleaseModel(alternateBed);
            if(alternateCasters)ReleaseModel(alternateCasters);
            alternateBed=alternateCasters=null;
        }
#if UNITY_EDITOR
        internal bool SkipOpenGround;
#endif
        List<(CityPoint a, CityPoint b, float room)> footways;
        List<(CityPoint a, CityPoint b)> crossings;
        CityStreetPaving.FurnitureClearance furnitureClearance;
        Vector3 bedOrigin, bakingAt;
        float bedCoverage, bakingCoverage;
        Task<CityStreetPaving> baking,fineAhead;
        CityParcelIndex bakingParcels;
        DistrictSheet retainedSheet;
#if UNITY_EDITOR
        internal int RestoredSheets {get;private set;}
        internal string SheetLookup {get;private set;}="empty";
        internal long SheetBytes {get;private set;}
#endif

        // Keep CPU streams only. Never keep the city, parcel map or a
        // neighbouring street plan alive just to accelerate a return visit.
        sealed class DistrictSheet
        {
            internal readonly CityStreetPaving Data;
            internal readonly Vector3 At;
            internal readonly float Radius;
            readonly int key;
            readonly WeakReference<CityViewResult> layout;
            readonly WeakReference<CityParcelIndex> parcels;
            readonly WeakReference<CityStreetJoin>[] links;
            internal DistrictSheet(LivingCitySurface view,CityStreetPaving data)
            {
                Data=data;
                At=view.bakingAt;
                Radius=view.bakingCoverage;
                key=view.site.Key;
                layout=new(view.plan);
                if(view.bakingParcels!=null)parcels=new(view.bakingParcels);
                links=new WeakReference<CityStreetJoin>[view.inFlight.Length];
                for(int i=0;i<links.Length;i++)links[i]=new(view.inFlight[i]);
            }

            internal string Miss(int site,CityViewResult snapshot,IReadOnlyList<CityStreetJoin> joins,
                CityParcelIndex index,Vector3 centre,float reach)
            {
                if(key!=site)return "site";
                if(!layout.TryGetTarget(out var old) || old!=snapshot)return "layout";
                if(links.Length!=joins.Count)return "join-count";
                if(parcels==null ? index!=null :
                    !parcels.TryGetTarget(out var original) || original!=index)return "parcels";
                for(int i=0;i<links.Length;i++)
                    if(!links[i].TryGetTarget(out var link) || link!=joins[i])return "join";
                var offset=centre-At;
                return Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.z))+reach<=Radius-64f ? null : "bounds";
            }
        }
        CityStreetPaving.StagingPool streetBuffers;
        readonly List<CityStreetJoin> connected=new();
        CityStreetJoin[] surveyed=Array.Empty<CityStreetJoin>(), inFlight;
        internal int JoinedSpans {get; private set;}
        bool pavingFailed,wholePlan,earlyDistrictBed;
        int accessWait;
        static readonly ProfilerMarker createStreetMesh=new("ORBIS.Paving.CreateMesh");
        static readonly ProfilerMarker createBridgeCasters=new("ORBIS.Paving.BridgeCasters");
        static readonly ProfilerMarker uploadStreetMesh=new("ORBIS.Paving.UploadMeshData");

        // Joined streets arrive as the map survey publishes each frontage.
        // Wait at most two displayed frames, and only where the old complete
        // pavement is usable. Closing a link or replacing it is urgent.
        bool OnlyAddedAccess()
        {
            if(connected.Count<=surveyed.Length)return false;
            foreach(var link in surveyed)
                if(!connected.Contains(link))return false;
            return true;
        }

        bool Matches(CityStreetJoin[] links)
        {
            if(links==null || connected.Count!=links.Length)return false;
            for(int i=0;i<links.Length;i++)
                if(links[i]!=connected[i])return false;
            return true;
        }
        internal int DeckCount {get;private set;}
        internal bool Paved => streetBed && streetBed.vertexCount > 0;

        // A owns the actual strip. Both sheets can have the same join in
        // their survey, but B only cuts a recess. Keep the regional stroke
        // until A's mesh has been uploaded and the paper has faded out.
        internal bool CoversConnection(CityStreetJoin join)
        {
            if(!Visible || !StreetsOpaque || join==null)return false;
            LivingCitySurface owner=site.Key==join.A ? this : null;
            if(owner==null)foreach(var peer in adjoining)
                if(peer.drawing && peer.site.Key==join.A){owner=peer;break;}
            if(owner==null || !owner.Paved || Array.IndexOf(owner.surveyed,join)<0)return false;
            if(owner.wholePlan)return true;
            var centre=owner.bedOrigin;
            foreach(var p in join.PathA)
                if(Math.Max(Math.Abs(p.X-centre.x),Math.Abs(p.Y-centre.z))>owner.bedCoverage-join.HalfA)return false;
            return true;
        }

        // Reuse the walls already drawn on this sheet. A retained paper
        // plan alone must never trigger a 3D survey as the camera zooms out.
        internal IReadOnlyList<CityStreetWallPlan> StreetWalls(int key,CityViewResult published)
        {
            if(!Visible || published==null)return null;
            if(site.Key==key && ReferenceEquals(plan,published))return rings;
            foreach(var peer in adjoining)
                if(peer.site.Key==key && ReferenceEquals(peer.plan,published))return peer.rings;
            return null;
        }

        // Only detached layout data reaches the worker. The old mesh stays in the command
        // stream until its successor is uploaded, including while panning across a district.
        void PrepareStreets(float promised=0)
        {
            connected.Clear();
            (districtOwner??this).Roads?.StreetConnections(site.Key,connected);
            PrepareStreetBed(promised);
        }

        bool BedContains(float reach)
        {
            var offset=frame.Centre-bedOrigin;
            return Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.z))+reach<=bedCoverage-64f;
        }

        float ExitRadius(float ppm,float limit)=>Mathf.Min(limit,frame.Radius*ppm/StartPpm);

        void PrepareStreetBed(float promised=0)
        {
            float limit=plan.Era<4?1600f:1120f;
            float reach=Mathf.Min(frame.Radius,limit);
            bool low=frame.PixelsPerMetre<FinePavingPpm;
            if (baking != null && baking.IsCompleted)
            {
                // A reversed wheel can make an early extension obsolete. The
                // valid bed stays installed; never drop a required expansion.
                bool cancelled=earlyDistrictBed && promised<=bedCoverage-64f &&
                    streetBed && BedContains(reach) && Matches(surveyed);
                if(bakingLodOnly && (low!=bakingLow && districtOwner!=null || !wholePlan && !BedContains(reach)))
                    cancelled=true;
                bool publish=baking.IsCompletedSuccessfully && !cancelled && Matches(inFlight) &&
                    (bakingPublication==null || pendingPublication!=null);
                if (publish)
                {
                    Mesh replacement=arrivingBed;
                    bool uploaded=arrivingUploaded && replacement;
                    ProfileStreetPhase("detail");
                    if(!replacement)
                        using (createStreetMesh.Auto()) replacement=baking.Result.CreateMesh();
                    ProfileStreetPhase("make-paving");
                    Mesh casters;
                    ProfileStreetPhase("detail");
                    using (createBridgeCasters.Auto()) casters=baking.Result.BridgeCasters();
                    ProfileStreetPhase("bridge-casters");
                    // A pure LOD change is invisible to the traffic, yard and
                    // walking simulations. Keep the published objects and IDs.
                    if(!bakingLodOnly)
                    {
                        if(bakingPublication!=null)InstallPublication(bakingPublication,true);
                        warmPavingAt=Time.frameCount+4;
                        JoinedSpans=baking.Result.JoinedSpans;
                        if(districtOwner==null && plan.Era>=4)
                            waitForPeer=routes!=null && OnlyAddedAccess() ? 2 : 0;
                        surveyed=inFlight;
                        DeckCount=baking.Result.BuiltBridges;
                        yards=baking.Result.Yards;
                        yardGeo=null;
                        ownWalks=baking.Result.Footways;
                        ownStripes=baking.Result.Crossings;
                        tramSupports=baking.Result.RailFeet;
                        furnitureClearance=baking.Result.Clearances;
                        StreetSignals=baking.Result.Signals;
                        if(districtOwner!=null || plan.Era<4)
                        {
                            footways=ownWalks;
                            crossings=ownStripes;
                        }
                        else
                        {
                            localWalksChanged=true;
                            if(transit!=null && !transit.UpdateFootways(ownWalks))ClearTransit();
                        }
                    }
                    replacement.hideFlags = HideFlags.DontSave;
                    ProfileStreetPhase("detail");
                    if(!uploaded)
                        using (uploadStreetMesh.Auto()) replacement.UploadMeshData(true);
                    ProfileStreetPhase("upload-paving");
                    ReleaseAlternateBed();
                    if(bakingLodOnly && low!=bakingLow)
                    {
                        // A prewarmed or reversed request is still useful for
                        // this exact survey. Never expose it at the wrong zoom.
                        if(FitsSpare(replacement,casters))
                        {
                            alternateBed=replacement;
                            alternateCasters=casters;
                        }
                        else
                        {
                            ReleaseModel(replacement);
                            ReleaseModel(casters);
                        }
                    }
                    else
                    {
                        // Retain at most one opposite LOD for the focused sheet.
                        // A change of survey, district or extent evicts it immediately.
                        if(bakingLodOnly && districtOwner==null && FitsSpare(streetBed,bridgeCasters))
                        {
                            alternateBed=streetBed;
                            alternateCasters=bridgeCasters;
                        }
                        else
                        {
                            if(streetBed)ReleaseModel(streetBed);
                            if(bridgeCasters)ReleaseModel(bridgeCasters);
                        }
                        streetBed = replacement;
                        bridgeCasters=casters;
                        bedLow=bakingLow;
                        (districtOwner??this).shadowCurrent=false;
                        bedOrigin = bakingAt;
                        bedCoverage = bakingCoverage;
                        wholePlan = baking.Result.WholePlan;
                    }
                }
                else if(!baking.IsCompletedSuccessfully)
                {
                    pavingFailed = true;
                    Debug.LogWarning("City street surface unavailable: " + baking.Exception?.GetBaseException().Message);
                }
                if(!publish)ReleaseModel(arrivingBed);
                arrivingBed=null;
                arrivingUploaded=false;
                // The next visit to a walled town rebuilds its ramparts too.
                // Avoid another simultaneous bake of that same district.
                // Keep the single shared 32 MiB limit and the full identity,
                // extent and access checks on reuse. Paid works stay live.
                bool retain=publish && !bakingLodOnly && bakingLow && districtOwner==null &&
                    retainedSheet==null && SystemInfo.systemMemorySize>=12288 &&
                    (plan.Era>=4 ? streetBed.vertexCount>=65536 :
                        plan.City.Contracts==null && plan.City.Walls.Count>0 && streetBed.vertexCount>=16384);
                if(retain && baking.Result.HoldStaging())
                {
                    retainedSheet=new DistrictSheet(this,baking.Result);
#if UNITY_EDITOR
                    SheetBytes=baking.Result.StagingBytes;
#endif
                }
                else if(baking.IsCompletedSuccessfully)baking.Result.ReturnStaging();
                bakingParcels=null;
                bakingPublication=null;
                publishingParcels=null;
                if(fineAhead!=null)
                {
                    // This companion is valid only for the exact coarse job
                    // which just published. Keep all subsequent joins, pans
                    // and reversals on the regular cancellation path.
                    if(publish && FitsSpare(streetBed,bridgeCasters))
                    {
                        baking=fineAhead;
                        fineAhead=null;
                        bakingLodOnly=true;
                        bakingLow=earlyDistrictBed=false;
                        warmPavingAt=0;
                        return;
                    }
                    RecycleBake(fineAhead);
                    fineAhead=null;
                }
                baking = null;
                inFlight = null;
                earlyDistrictBed=bakingLodOnly=false;
            }
            if (baking != null || pavingFailed) return;
            bool same=Matches(surveyed);
            if (pendingPublication==null && streetBed && (wholePlan || BedContains(reach)))
            {
                if(same)
                {
                    accessWait=0;
                    // Expand a neighbouring survey before exchanging detail.
                    earlyDistrictBed=!wholePlan && promised>bedCoverage-64f && Mathf.Min(limit,reach+120f)>bedCoverage-64f &&
                        districtOwner!=null && ExitRadius(districtOwner.frame.PixelsPerMetre,limit)<=
                        ExitRadius(frame.PixelsPerMetre,limit)+96f-64f;
                    if(!earlyDistrictBed)
                    {
                        if(low==bedLow)
                        {
                            // Use the first settled district frames for the
                            // worker's allocation-heavy bevel and bridge pass,
                            // away from street-path and transit activation.
                            if(!low || alternateBed || districtOwner!=null || warmPavingAt==0 ||
                               Time.frameCount<warmPavingAt || frame.PixelsPerMetre<2.25f ||
                               frame.PixelsPerMetre>=3.2f || !FitsSpare(streetBed,bridgeCasters))return;
                            low=false;
                            warmPavingAt=0;
                        }
                        if(alternateBed)
                        {
                            (streetBed,alternateBed)=(alternateBed,streetBed);
                            (bridgeCasters,alternateCasters)=(alternateCasters,bridgeCasters);
                            if(!FitsSpare(alternateBed,alternateCasters))ReleaseAlternateBed();
                            bedLow=low;
                            (districtOwner??this).shadowCurrent=false;
                            return;
                        }
                        bakingLodOnly=true;
                    }
                }
                else if(accessWait<2 && OnlyAddedAccess()){accessWait++;return;}
            }
            accessWait=0;
            bakingAt = frame.Centre;
            bakingCoverage = Mathf.Max(510, reach + 240);
            // A wheel-out crosses the rest of street LOD in just a few frames.
            // Cover it with one survey. Do not enlarge a normal close pan.
            if(streetBed && (earlyDistrictBed || reach>bedCoverage-64f))
                bakingCoverage=Mathf.Max(bakingCoverage,ExitRadius(frame.PixelsPerMetre,limit)+96f);
            if(bakingLodOnly)
            {
                bakingAt=bedOrigin;
                bakingCoverage=bedCoverage;
            }
            bakingLow=low;
            bakingPublication=pendingPublication;
            var snapshot = bakingPublication??plan;
            int key=site.Key;
            var joins=inFlight=same?surveyed:connected.ToArray();
            var storage=(districtOwner??this).streetBuffers??=new CityStreetPaving.StagingPool();
            var parcels=bakingParcels=snapshot.Era>=5 ? (districtOwner??this).Roads?.StreetMaps?.Access(key)?.Parcels : null;
            if(bakingPublication!=null)publishingParcels=parcels??Roads?.StreetMaps?.Access(key)?.Parcels;
            CityStreetPaving restored=null;
            // Zooming out often starts a wider survey which outlives
            // the screen. Keep the initial, smaller sheet reserved until
            // the next entry actually needs to consume it or disprove it.
#if UNITY_EDITOR
            if(!streetBed && !bakingLodOnly && retainedSheet==null)
            {
                SheetLookup="empty";
                SheetBytes=0;
            }
#endif
            if(!streetBed && !bakingLodOnly && retainedSheet!=null)
            {
                storage.Unhold();
                var miss=low ? retainedSheet.Miss(key,snapshot,inFlight,parcels,frame.Centre,reach) : "detail";
#if UNITY_EDITOR
                SheetLookup=miss??"hit";
#endif
                if(miss==null)
                {
                    restored=retainedSheet.Data;
                    ProfileStreetPhase("detail");
                    ReserveRestoredPavement(restored);
                    ProfileStreetPhase("reserve-walk");
                    bakingAt=retainedSheet.At;
                    bakingCoverage=retainedSheet.Radius;
                    // The retained CPU survey is immutable and has passed the
                    // layout, join, parcel and coverage checks. Copy its streams
                    // on this request frame. The normal arrival path rechecks
                    // joins before upload, or releases the shell on cancellation.
                    if(plan.Era>=4 && districtOwner==null && !arrivingBed)
                    {
                        ProfileStreetPhase("detail");
                        using(createStreetMesh.Auto())arrivingBed=restored.CreateMesh();
                        ProfileStreetPhase("make-paving");
                    }
#if UNITY_EDITOR
                    RestoredSheets++;
#endif
                }
                else retainedSheet.Data.ReturnStaging();
                retainedSheet=null;
            }
            if(!streetBed && districtOwner==null && districtAhead!=null)
            {
                if(restored==null && bakingPublication==null)
                {
                    baking=TakeApproach(snapshot,low,reach);
                    if(baking!=null)return;
                }
                else DropApproach();
            }
            var centre = new CityPoint(bakingAt.x,bakingAt.z);
            float extent = bakingCoverage;
            // This LOD covers the same immutable extent. Use its measured
            // coarse size instead of the road-count estimate alone. Doubling
            // all the streams at once could exceed the 32 MiB staging pool.
            // Read the Unity mesh only on the main thread.
            int reserve=bakingLodOnly && !low && streetBed
                ? (int)Math.Min(480000L,streetBed.vertexCount*3L/2) : 0;
            // A dense city's bevels can take as long as its first sheet.
            // On roomy machines build both from the same immutable snapshot
            // on separate workers. Never queue this for neighbours, moving
            // sheets or low-memory devices. Only one mesh uploads per tick.
            int streets=snapshot.City.Graph.Edges.Count;
            // The retained bed is ready for upload on the next tick.
            // Leave the fine job on its normal four-frame warm-up path in
            // that case, away from both the upload and the survey arrays.
            bool paired=restored==null && !streetBed && districtOwner==null && low && snapshot.Era>=4 &&
                frame.PixelsPerMetre>=2.25f && frame.PixelsPerMetre<3.2f &&
                streets>=1024 && streets<=8192 && SystemInfo.processorCount>=8 &&
                SystemInfo.graphicsMemorySize>=4096 && SystemInfo.systemMemorySize>=12288;
            if(paired)reserve=Math.Min(335000,streets*110);
            baking = restored!=null ? Task.FromResult(restored) :
                Task.Run(()=>CityStreetPaving.Bake(snapshot.City,snapshot.Layout,centre,extent,joins,key,storage,parcels,low,reserve));
            if(paired)
            {
                if(walkScratch==null)
                    waitingWalkScratch=baking.ContinueWith(NewWalkScratch,TaskScheduler.Default);
                int estimate=Math.Min(394000,streets*150);
                fineAhead=Task.Run(()=>CityStreetPaving.Bake(snapshot.City,snapshot.Layout,centre,extent,
                    joins,key,storage,parcels,false,estimate));
            }
        }

        void DrawStreets(FlatScrollNavigator nav)
        {
            if (!streetBed || !paving) return;
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial,paving);
            paving.SetMatrix(ClipId,frame.Clip);
            paving.SetFloat("_CityPixelsPerMetre",frame.PixelsPerMetre);
            paving.SetVector(RadialId,frame.Radial);
            foreach(var n in adjoining)
            {
                if (!n.drawing || !n.streetBed) continue;
                commands.DrawMesh(n.streetBed,n.placement,paving,0,0);
                Batches++;
            }
            commands.DrawMesh(streetBed,Matrix4x4.identity,paving,0,0);
            Batches++;
        }

        // Roads already receive shadows. The uncovered terrain belongs to
        // another depth target, so use the bridge receiver's transparent
        // material only where the street pass left depth untouched. It does
        // not paint a base colour and is never submitted as a caster.
        internal bool ReceivesStreetShadows => attached && useStreetShadows && paving && streetBed
#if UNITY_EDITOR
            && !SkipOpenGround
#endif
            ;

        void ReceiveOnTerrain()
        {
            if(!ReceivesStreetShadows)return;
            if(!openGround)
            {
                openGround=new Mesh{name="Street / open ground light",hideFlags=HideFlags.DontSave};
                openGround.vertices=new[]{new Vector3(-1,0,-1),new Vector3(1,0,-1),new Vector3(1,0,1),new Vector3(-1,0,1)};
                openGround.normals=new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up};
                openGround.colors32=new Color32[4];
                openGround.triangles=new[]{0,2,1,0,3,2};
                openGround.UploadMeshData(true);
            }
            float half=frame.Radius+4;
            var at=new Vector3(frame.Centre.x,-.014f,frame.Centre.z);
            commands.DrawMesh(openGround,Matrix4x4.TRS(at,Quaternion.identity,new Vector3(half,1,half)),paving,0,0);
            Batches++;
        }

        void ReleaseStreets()
        {
            ReleaseModel(arrivingBed);
            arrivingBed=null;
            arrivingUploaded=false;
            if (streetBed) ReleaseModel(streetBed);
            if (bridgeCasters) ReleaseModel(bridgeCasters);
            streetBed = bridgeCasters = null;
            ReleaseAlternateBed();
            bedLow=bakingLow=bakingLodOnly=false;
            warmPavingAt=0;
            DeckCount=JoinedSpans=accessWait=0;
            surveyed=Array.Empty<CityStreetJoin>();
            inFlight=null;
            connected.Clear();
            yardGeo=null;
            yards=null;
            furnitureClearance=null;
            ReleaseSignals();
            ResetWalkSheets();
            footways = null;
            crossings = null;
            // Never block the camera or recycle a live job's streams.
            RecycleBake(baking);
            RecycleBake(fineAhead);
            baking=fineAhead=null;
            waitingWalkScratch=null;
            bakingParcels=null;
            pavingFailed = wholePlan = earlyDistrictBed = false;
        }

        static void RecycleBake(Task<CityStreetPaving> pending)
        {
            if(pending?.IsCompletedSuccessfully==true)pending.Result.ReturnStaging();
            else if(pending!=null)
                _=pending.ContinueWith(job=>
                {
                    if(job.IsCompletedSuccessfully)job.Result.ReturnStaging();
                    else _=job.Exception;
                },TaskScheduler.Default);
        }
    }
}
