using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // Only value-type streams copied by Mesh.Set* are recyclable.
        // Footways, crossings, yard surveys and bridge metadata outlive upload.
        internal sealed class Staging
        {
            internal readonly List<Vector3> Vertices=new(),Normals=new();
            internal readonly List<PavingInk> Ink=new();
            internal readonly List<int> Triangles=new();
            internal List<Vector4> Paint;
            internal long Bytes=>12L*(Vertices.Capacity+Normals.Capacity)+20L*Ink.Capacity
                +4L*Triangles.Capacity+16L*(Paint?.Capacity??0);

            // Reset on the baking thread. Mono can zero every byte of a
            // large List<T> during Clear, even for a blittable T.
            internal void Begin(int count)
            {
                void Reset<T>(List<T> list,int needed)
                {
                    list.Clear();
                    // A single new approach should not invalidate every
                    // stream every time the neighbouring city grows.
                    if(list.Capacity<needed)list.Capacity=(needed+1023)&~1023;
                }
                Reset(Vertices,count);Reset(Normals,count);Reset(Ink,count);
                Reset(Triangles,count+count/2);
                if(Paint!=null)Reset(Paint,count);
            }
        }

        // Per camera. Multiple neighbouring sheets may be baking at once.
        // Never hold the lock while clearing lists, growing arrays or uploading.
        internal sealed class StagingPool
        {
            const int MaxEntries=5, MaxBytes=32*1024*1024;
            readonly List<Staging> idle=new(MaxEntries);
            long bytes,held;

            // At most one read-only district can be retained by the camera.
            // Charge its streams against this pool, including its paint.
            internal bool Hold(long cost,int extraBytes=0)
            {
                lock(idle)
                {
                    if(held!=0 || cost<=0 || cost>MaxBytes+extraBytes)return false;
                    // A high-memory preview may use an additional bounded
                    // working set, never an additional idle buffer pool.
                    while(idle.Count>=MaxEntries || idle.Count>0 && bytes+cost>MaxBytes)
                    {
                        bytes-=idle[0].Bytes;
                        idle.RemoveAt(0);
                    }
                    held=cost;
                    return true;
                }
            }
            internal void Unhold(){lock(idle)held=0;}

            internal Staging Take(int count)
            {
                lock(idle)
                {
                    int best=-1,size=0;
                    for(int i=0;i<idle.Count;i++)
                    {
                        int n=idle[i].Vertices.Capacity;
                        if(best<0 || (size<count ? n>size : n>=count && n<size)){best=i;size=n;}
                    }
                    if(best>=0)
                    {
                        var item=idle[best];
                        idle.RemoveAt(best);
                        bytes-=item.Bytes;
                        return item;
                    }
                }
                return new Staging();
            }

            internal void Return(Staging item)
            {
                long cost=item.Bytes;
                if(cost==0 || cost>MaxBytes)return;
                lock(idle)
                {
                    if(cost+held>MaxBytes)return;
                    while(idle.Count+(held>0?1:0)>=MaxEntries || bytes+held+cost>MaxBytes)
                    {
                        bytes-=idle[0].Bytes;
                        idle.RemoveAt(0);
                    }
                    idle.Add(item);
                    bytes+=cost;
                }
            }
        }

        StagingPool owner;
        readonly Staging buffers;

        internal long StagingBytes=>buffers.Bytes+16L*Math.Max(0,(markings?.Capacity??0)-(buffers.Paint?.Capacity??0));
        internal bool HoldStaging()
        {
            buffers.Paint=markings??buffers.Paint;
            return owner?.Hold(buffers.Bytes)==true;
        }

        // A completed result has one consumer. The final reader is the
        // bridge caster upload. A discarded result may also be returned.
        internal void ReturnStaging()
        {
            if(owner==null)return;
            buffers.Paint=markings??buffers.Paint;
            owner.Return(buffers);
            owner=null;
        }

        List<Vector4> PaintStream()=>buffers.Paint??new List<Vector4>(vertices.Capacity);
    }
}
