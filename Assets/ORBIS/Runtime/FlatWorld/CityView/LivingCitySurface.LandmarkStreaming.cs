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
        readonly Dictionary<ulong,SkylineModel> skylineModels=new();
        readonly List<SkylineModel> skylineResidents=new();
        readonly SkylineJob[] skylineJobs=new SkylineJob[2];
        int skylineClock,skylineBytes,skylineFrame=-1,skylineUploads;
        internal int SkylineMemory=>skylineBytes;
        internal int SkylineUploads=>skylineUploads;
        internal int SkylineWaits { get; private set; }

        bool CachedModel(ulong key,out Mesh mesh)
        {
            if(skylineModels.TryGetValue(key,out var item))
            {
                item.Seen=Time.frameCount;
                mesh=item.Shape;
                return true;
            }
            mesh=null;return false;
        }

        Mesh StoreModel(ulong key,Mesh mesh)
        {
            int indexBytes=mesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt32?4:2;
            var item=new SkylineModel{Key=key,Shape=mesh,Seen=Time.frameCount,
                Bytes=mesh.vertexCount*36+(int)mesh.GetIndexCount(0)*indexBytes};
            skylineBytes+=item.Bytes;
            skylineModels.Add(key,item);
            skylineResidents.Add(item);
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

        void StreamSkyline()
        {
            int now=Time.frameCount;
            if(now==skylineFrame)return;
            skylineFrame=now;
            skylineUploads=SkylineWaits=0;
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
                int last=skylineResidents.Count-1;
                skylineResidents[skylineClock]=skylineResidents[last];
                skylineResidents.RemoveAt(last);
                skylineModels.Remove(old.Key);
                skylineBytes-=old.Bytes;
                groups.Remove(old.Shape);
                ReleaseModel(old.Shape);
            }
        }

        Mesh RequestModel(CityLandmarkSpec spec)
        {
            StreamSkyline();
            if(CachedModel(spec.Key,out var mesh))return mesh;
            if(spec.Level>0 && attached)
            {
                SkylineWaits++;
                RefineModel(spec);
                if(spec.Level==2 && CachedModel(spec.Lower(1).Key,out mesh))return mesh;
                spec=spec.Lower(0);
                if(CachedModel(spec.Key,out mesh))return mesh;
            }
            return StoreModel(spec.Key,new CityLandmarkGeometry(spec).Build());
        }

        void ClearSkylineCache()
        {
            foreach(var item in skylineResidents)
            {
                groups.Remove(item.Shape);
                ReleaseModel(item.Shape);
            }
            skylineResidents.Clear();skylineModels.Clear();
            skylineClock=skylineBytes=skylineUploads=SkylineWaits=0;
            skylineFrame=-1;
            // Detached jobs own managed lists only. No completion callback
            // can publish their result on a different city's surface.
            System.Array.Clear(skylineJobs,0,skylineJobs.Length);
        }
    }
}
