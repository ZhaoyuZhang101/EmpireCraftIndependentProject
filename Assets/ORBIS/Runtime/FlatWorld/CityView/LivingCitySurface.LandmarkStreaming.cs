using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Both adjacent districts and the centre use this one owner. This
        // limits geometry production to two workers for the entire view.
        sealed class SkylineModel
        {
            internal ulong Key;
            internal Mesh Shape;
            internal int Bytes,Seen;
            internal bool Focused;
        }

        // The map can replace a survey under the same town key, or rebuild
        // its TownSite wrapper just to move the chart origin. Identify the
        // publication and simulation, without keeping either alive on exit.
        sealed class SkylineSheet
        {
            readonly System.WeakReference city,world,survey,layout;
            readonly int key,era;
            readonly ulong seed;
            readonly string culture;

            internal SkylineSheet(TownSite town,CityViewResult sheet,string family)
            {
                city=new(town.City);world=new(town.City.World);
                survey=new(sheet);layout=new(sheet.Layout);
                key=town.Key;era=sheet.Era;seed=sheet.City.Site.Seed;culture=family;
            }

            internal bool Matches(TownSite town,CityViewResult sheet,string family)=>
                town.City?.World!=null && town.Key==key && sheet.Era==era && family==culture &&
                ReferenceEquals(city.Target,town.City) && ReferenceEquals(world.Target,town.City.World) &&
                ReferenceEquals(survey.Target,sheet) && ReferenceEquals(layout.Target,sheet.Layout) &&
                sheet.City.Site.Seed==seed;
        }

        sealed class SkylineJob
        {
            internal readonly CityLandmarkGeometry.Job Data=new();
            internal Task Pending;
            internal int Seen;
            internal float ZoomOutFrom;
            internal void Start(CityLandmarkSpec spec,float zoomOutFrom)
            {
                Data.Set(spec);
                Seen=Time.frameCount;
                ZoomOutFrom=zoomOutFrom;
                Pending=Task.Run(Data.Generate);
            }
        }

        const int SkylineBudget=64*1024*1024;
        const int SkylineReturnBudget=16*1024*1024,SkylineReturnCount=256;
        SkylineSheet skylineSheet;
        readonly Dictionary<ulong,SkylineModel> skylineModels=new();
        readonly List<SkylineModel> skylineResidents=new();
        readonly SkylineJob[] skylineJobs=new SkylineJob[2];
        int skylineClock,skylineBytes,skylineFrame=-1,skylineUploads;
        internal int SkylineMemory=>skylineBytes;
        internal int SkylineUploads=>skylineUploads;
        internal int SkylineWaits { get; private set; }

        void BindSkylineCache()
        {
            if(districtOwner!=null || skylineSheet?.Matches(site,plan,family)==true)return;
            ClearSkylineCache();
            if(plan.Era>=4 && site.City?.World!=null)skylineSheet=new SkylineSheet(site,plan,family);
        }

        bool CachedModel(ulong key,bool focused,out Mesh mesh)
        {
            if(skylineModels.TryGetValue(key,out var item))
            {
                item.Seen=Time.frameCount;
                item.Focused|=focused;
                mesh=item.Shape;
                return true;
            }
            mesh=null;return false;
        }

        void RecordSkyline(ulong key,Mesh mesh,bool focused)
        {
            int indexBytes=mesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt32?4:2;
            var item=new SkylineModel{Key=key,Shape=mesh,Seen=Time.frameCount,Focused=focused,
                Bytes=mesh.vertexCount*36+(int)mesh.GetIndexCount(0)*indexBytes};
            skylineBytes+=item.Bytes;
            skylineModels.Add(key,item);
            skylineResidents.Add(item);
        }

        Mesh StoreModel(ulong key,Mesh mesh,bool focused=false)
        {
            RecordSkyline(key,mesh,focused);
            skylineUploads++;
            BuiltModel();
            return mesh;
        }

        void RefineModel(CityLandmarkSpec spec,float zoomOutFrom=0)
        {
            int free=-1;
            for(int i=0;i<skylineJobs.Length;i++)
            {
                var job=skylineJobs[i];
                if(job?.Pending==null)
                {
                    if(free<0)free=i;
                    continue;
                }
                if(job.Data.Request.Key==spec.Key)
                {
                    job.Seen=Time.frameCount;
                    return;
                }
            }
            if(free>=0)(skylineJobs[free]??=new SkylineJob()).Start(spec,zoomOutFrom);
        }

        IEnumerator<CityBuilding> skylineEntrance;
        bool skylineEntranceDone;

        void FinishSkylineEntrance()
        {
            skylineEntrance?.Dispose();
            skylineEntrance=null;
            skylineEntranceDone=true;
        }

        // Hand off the next lot before uploading the previous one, so a
        // costly upload cannot stall the pipeline for another frame. Use
        // only the two existing slots and at most one start and one upload.
        void PrepareSkylineEntrance()
        {
            if(skylineRise<=0 || drewLots || districtOwner!=null)return;
            skylineUploads=0;
            if(frame.PixelsPerMetre<2.15f ||
                skylineBytes>=SkylineReturnBudget || skylineResidents.Count>=SkylineReturnCount)return;
            bool free=false;
            SkylineJob ready=null;
            foreach(var job in skylineJobs)
            {
                if(job?.Pending==null)free=true;
                else if(job.Pending.IsCompleted && (ready==null || job.Seen<ready.Seen))ready=job;
            }
            if(free && !skylineEntranceDone)QueueSkylineEntrance();
            // A house can use this frame's one upload while a tower is
            // meshed on the worker. Wait only for a spare upload slot.
            if(ready==null || modelFrame==Time.frameCount)return;
            var completed=ready.Pending;
            ready.Pending=null;
            if(!completed.IsCompletedSuccessfully)
            {
                _=completed.Exception;
                FinishSkylineEntrance();
                return;
            }
            ulong key=ready.Data.Request.Key;
            if(!skylineModels.ContainsKey(key))StoreModel(key,ready.Data.Upload());
        }

        void QueueSkylineEntrance()
        {
            double start=Time.realtimeSinceStartupAsDouble;
            skylineEntrance??=EntranceBlocks().GetEnumerator();
            for(int k=0;k<96;k++)
            {
                if(k>0 && (k&7)==0 && Time.realtimeSinceStartupAsDouble-start>.00025)return;
                if(!skylineEntrance.MoveNext()){FinishSkylineEntrance();return;}
                var b=skylineEntrance.Current;
                if(!IsSkyline(b) || IsSiteWork(b) || b.VillageWork!=CountryTrade.None || CityAmenities.Is(b.Kind))continue;
                var pos=P(b.Centre,.10f);
                float h=SkylineHeight(b);
                if(!frame.Visible(pos+Vector3.up*(.5f*h),((float)b.Width+(float)b.Depth+h)*.6f))continue;
                // Use the initial (no hysteresis) level, including level zero
                // for the off-screen caster that protects the first fade.
                int level=frame.PixelsPerMetre>2.65f && SkylineInView(frame,b,pos,h)
                    ? frame.PixelsPerMetre>SkylineNearEnter?2:1 : 0;
                var spec=SkylineSpec(b,CityStreetHouses.Variant(b.Centre),level);
                if(skylineModels.ContainsKey(spec.Key))continue;
                RefineModel(spec);
                return;
            }
        }

        void StreamSkyline()
        {
            int now=Time.frameCount;
            if(now==skylineFrame)return;
            skylineFrame=now;
            skylineUploads=SkylineWaits=0;
            if(skylineEntrance!=null)FinishSkylineEntrance();
            UpdateLandmarkView();

            // Never wait for a job during a camera frame. Until the full
            // detail arrives we keep the same lot, floors, orientation and roof.
            foreach(var job in skylineJobs)
            {
                if(job?.Pending==null || !job.Pending.IsCompleted)continue;
                job.Pending.GetAwaiter().GetResult();
                job.Pending=null;
                if(job.ZoomOutFrom>0 && (frame.PixelsPerMetre>=job.ZoomOutFrom || skylineBytes>=SkylineBudget))continue;
                ulong key=job.Data.Request.Key;
                if(now-job.Seen<4 && !skylineModels.ContainsKey(key))StoreModel(key,job.Data.Upload());
            }

            // Old blocks are evicted incrementally. A long drag need not keep
            // every high-detail shop or tower ever visited. Retain a guard
            // window for the recorded command buffer and rapid reverse zooms.
            for(int k=0;k<24 && skylineBytes>SkylineBudget && skylineResidents.Count>0;k++)
            {
                if(skylineClock>=skylineResidents.Count)skylineClock=0;
                var old=skylineResidents[skylineClock];
                if(now-old.Seen<150){skylineClock++;continue;}
                RetireSkylineModel(skylineClock);
            }
        }

        Mesh RequestModel(CityLandmarkSpec spec,bool focused)
        {
            StreamSkyline();
            if(CachedModel(spec.Key,focused,out var mesh))return mesh;
            if(spec.Level>0 && attached)
            {
                SkylineWaits++;
                RefineModel(spec);
                if(spec.Level==2 && CachedModel(spec.Lower(1).Key,focused,out mesh))return mesh;
                spec=spec.Lower(0);
                if(CachedModel(spec.Key,focused,out mesh))return mesh;
            }
            return StoreModel(spec.Key,new CityLandmarkGeometry(spec).Build(),focused);
        }

        void RetireSkylineModel(int index)
        {
            var item=skylineResidents[index];
            int last=skylineResidents.Count-1;
            skylineResidents[index]=skylineResidents[last];
            skylineResidents.RemoveAt(last);
            skylineModels.Remove(item.Key);
            skylineBytes-=item.Bytes;
            ReleaseModel(item.Shape);
        }

        void ParkSkylineCache()
        {
            FinishSkylineEntrance();
            skylineEntranceDone=false;
            skylineClock=skylineUploads=SkylineWaits=0;
            skylineFrame=-1;
            // Detached jobs own managed lists only. No completion callback
            // can publish their result on a different city's surface.
            System.Array.Clear(skylineJobs,0,skylineJobs.Length);
            // Commands and batches were already detached by ResetPlan. Keep
            // only meshes actually used by the focus, never speculative or
            // neighbour-only entries. Compact the same bank in a single pass.
            int count=0,bytes=0;
            for(int i=skylineResidents.Count-1;i>=0;i--)
            {
                var item=skylineResidents[i];
                if(skylineSheet==null || !item.Focused || count>=SkylineReturnCount ||
                    bytes+item.Bytes>SkylineReturnBudget)RetireSkylineModel(i);
                else {count++;bytes+=item.Bytes;}
            }
            if(count==0)skylineSheet=null;
        }

        void ClearSkylineCache()
        {
            skylineSheet=null;
            ParkSkylineCache();
        }
    }
}
