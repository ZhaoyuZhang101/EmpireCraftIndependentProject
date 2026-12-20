using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Detached drafts and finished meshes have a single owner. The
        // return cache keeps only low meshes, never a chart, gate or world.
        sealed class WallEntrance
        {
            internal const int Budget=4*1024*1024;
            readonly SkylineSheet publication;
            readonly WeakReference growth;
            readonly int generation;
            internal sealed class Slot
            {
                internal int Ring,Index,Start,End,Tier;
                internal Mesh Model;
                internal CityWallSweep Draft;
            }
            internal readonly List<Slot> Saved=new();
            internal int Bytes;
            // Remember the first batches actually used, in order. A long
            // zoom out must not evict the original view with outer works.
            internal readonly List<(int ring,int index,BendBatch batch)> Drawn=new();

            // Only the unpublished approach owns an outline and cursor.
            internal List<CityStreetWallPlan> Survey;
            internal List<BendBatch> Batches;
            internal int Ring,Index,Upload,LastFrame=-1;
            internal bool Complete;
            internal bool Unbound=>Survey!=null || Saved.Count!=0;

            internal WallEntrance(TownSite town,CityViewResult next,string family)
            {
                publication=new SkylineSheet(town,next,family);
                growth=new WeakReference(next.City);
                generation=next.City.Graph.Generation;
            }

            internal bool Matches(TownSite town,CityViewResult next,string family)=>
                publication.Matches(town,next,family) && ReferenceEquals(growth.Target,next.City) &&
                generation==next.City.Graph.Generation && next.Layout.WallEdition==null && next.City.Contracts==null;

            internal bool Store(int ring,int index,BendBatch batch,CityWallSweep draft=null)
            {
                var mesh=batch.Models[0];
                if(Saved.Count>=WallReserveLimit || draft==null && !mesh)return false;
                // Positions, normals, colours and at most six 32-bit indices
                // per quad. Charge drafts for the actual list capacities.
                long bytes=34L*(draft?.VertexCapacity??mesh.vertexCount)+1024;
                if(bytes>Budget-Bytes)return false;
                Saved.Add(new Slot{Ring=ring,Index=index,Start=batch.Start,End=batch.End,
                    Tier=batch.Tier,Model=mesh,Draft=draft});
                Bytes+=(int)bytes;
                batch.Models[0]=null;
                return true;
            }

            internal void Release(LivingCitySurface owner)
            {
                foreach(var item in Saved)owner.ReleaseModel(item.Model);
                Clear();
                Drawn.Clear();
            }

            internal void Clear()
            {
                Saved.Clear();
                Bytes=0;
                Survey=null;
                Batches=null;
            }
        }

        WallEntrance wallEntrance;
        partial void TraceEntryBend(string phase,Mesh model,double started);

        void ClearWallEntrance()
        {
            wallEntrance?.Release(this);
            wallEntrance=null;
        }

        static bool CanKeepWalls(TownSite town,CityViewResult next)=>
            next.Era<4 && next.City.Walls.Count!=0 && next.City.Contracts==null &&
            next.Layout.WallEdition==null && town.City?.World!=null;

        // Houses, plaza fittings and grass have first claim on the single
        // upload. Even on a claimed frame one short numerical sweep can be
        // saved. Never wait for the drafts or delay the first visible draw.
        void PreviewBends(Approach job,TownSite focus,TownSettlement town,CityMapLayer maps,float ppm)
        {
            var art=job.Art;
            if(job.Rejected || job.WallsDone || job.ExtraBytes==0 || art==null || art.Regional ||
                ppm<2.15f || ppm>2.65f || pendingDestroy.Count!=0 || Time.unscaledDeltaTime>.010f ||
                districtOwner!=null || hiddenTwins!=0 || plan!=null || !CanKeepWalls(focus,job.Plan) ||
                town?.Recovery!=null || town?.UnderSiegeBlockade==true || maps.SiegeOf(job.Key)!=null)return;
            if(wallEntrance!=null)
            {
                if(!wallEntrance.Matches(focus,job.Plan,art.Bank.Family))ClearWallEntrance();
                return;
            }
            double started=Time.realtimeSinceStartupAsDouble;
            try
            {
                if(job.Walls==null)
                {
                    job.Walls=new WallEntrance(focus,job.Plan,art.Bank.Family)
                        {Survey=CityStreetWallPlan.Build(job.Plan.City),LastFrame=Time.frameCount};
                    TraceEntryBend("survey",null,started);
                    return;
                }
                var preview=job.Walls;
                if(preview.LastFrame==Time.frameCount)return;
                preview.LastFrame=Time.frameCount;
                if(preview.Upload<preview.Saved.Count && modelFrame!=Time.frameCount)
                {
                    var slot=preview.Saved[preview.Upload++];
                    slot.Model=UploadBend(slot.Draft);
                    slot.Draft=null;
                    TraceEntryBend("preview",slot.Model,started);
                }
                else if(!preview.Complete)
                {
                    DraftEntryBend(preview,job.Plan.Layout,art,town);
                    TraceEntryBend("draft",null,started);
                }
                job.WallsDone=preview.Complete && preview.Upload==preview.Saved.Count;
            }
            catch(Exception ex)
            {
                job.WallsDone=true;
                job.Walls?.Release(this);
                job.Walls=null;
                Debug.LogWarning("Wall preview will retry on entry. "+ex.Message);
            }
        }

        void DraftEntryBend(WallEntrance preview,CityLayout layout,EntranceArt art,TownSettlement town)
        {
            while(preview.Ring<preview.Survey.Count)
            {
                var ring=preview.Survey[preview.Ring];
                var list=preview.Batches??=IndexBends(ring);
                while(preview.Index<list.Count)
                {
                    int i=preview.Index++;
                    var batch=list[i];
                    if(!art.View.Visible(batch.Centre,batch.Radius))continue;
                    batch.Tier=Tier(ring,town);
                    var draft=new CityWallSweep(batch.Tier,CityStreetHouses.RegionOf(art.Bank.Family),false);
                    SweepBend(ring,batch,batch.Tier,null,layout,draft);
                    preview.Complete=!preview.Store(preview.Ring,i,batch,draft) || preview.Saved.Count>=WallReserveLimit;
                    return;
                }
                preview.Batches=null;
                preview.Ring++;
                preview.Index=0;
            }
            preview.Complete=true;
        }

        // A return needs a fresh collision survey. Match the measured
        // intervals and let PrepareBends recheck live tier, damage, shared
        // boundaries and construction edition before any draft is used.
        List<CityStreetWallPlan> EntryWallSurvey()
        {
            if(districtOwner!=null || !CanKeepWalls(site,plan))return CityStreetWallPlan.Build(plan.City);
            if(wallEntrance!=null && !wallEntrance.Matches(site,plan,family))ClearWallEntrance();
            var cache=wallEntrance??=new WallEntrance(site,plan,family);
            var result=cache.Survey??CityStreetWallPlan.Build(plan.City);
            foreach(var item in cache.Saved)
                if(!AttachEntryBend(result,item))ReleaseModel(item.Model);
            cache.Clear();
            return result;
        }

        bool AttachEntryBend(List<CityStreetWallPlan> result,WallEntrance.Slot item)
        {
            if((uint)item.Ring>=result.Count || pendingWallModels>=WallReserveLimit)return false;
            var ring=result[item.Ring];
            if(!wallJoins.TryGetValue(ring,out var list))wallJoins.Add(ring,list=IndexBends(ring));
            if((uint)item.Index>=list.Count)return false;
            var batch=list[item.Index];
            if(batch.Start!=item.Start || batch.End!=item.End || batch.Ready!=0 || batch.Draft!=null)return false;
            batch.Tier=item.Tier;
            if(item.Draft!=null)
            {
                if(!frame.Visible(batch.Centre,batch.Radius))return false;
                batch.Draft=item.Draft;
            }
            else
            {
                if(!item.Model)return false;
                batch.Models[0]=item.Model;
                batch.Ready=batch.Pending=1;
                pendingWallModels++;
                TraceEntryBend(wallEntrance.Survey==null?"return":"adopt",item.Model,0);
            }
            return true;
        }

        void KeepDrawnBends()
        {
            var cache=wallEntrance;
            if(cache==null)return;
            if(rings==null || cache.Unbound || marks!=null ||
                Engaged || Town?.Recovery!=null || !cache.Matches(site,plan,family))
            {
                ClearWallEntrance();
                return;
            }
            foreach(var item in cache.Drawn)
            {
                var batch=item.batch;
                if(batch.DrawnLow && (batch.Pending&1)==0 && batch.Damage==0 &&
                    batch.HiddenTwins==0 && batch.WallEdition==null)
                    cache.Store(item.ring,item.index,batch);
            }
            cache.Drawn.Clear();
            if(cache.Saved.Count==0)wallEntrance=null;
        }
    }
}
