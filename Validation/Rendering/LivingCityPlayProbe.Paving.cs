// Part of -cityMode Junctions. Exercise real neighbouring districts in a
// shared staging pool, including reuse after the camera switches ownership.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System.Threading.Tasks;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal Staging ValidationBuffers=>buffers;

        internal bool ValidationSameSurvey(CityStreetPaving b)=>
            BuiltBridges==b.BuiltBridges && WholePlan==b.WholePlan && JoinedSpans==b.JoinedSpans &&
            Footways.SequenceEqual(b.Footways) && Crossings.SequenceEqual(b.Crossings) &&
            Yards.SequenceEqual(b.Yards);

        // Round-trip the native mesh before discarding its CPU copy. Read all
        // six channels independently to catch a bad stride, stream or format.
        internal int VerifyUploadedChannels()
        {
            var mesh=CreateMesh();
            try
            {
                if(mesh.vertexCount==0 || !mesh.vertices.SequenceEqual(vertices) ||
                    !mesh.normals.SequenceEqual(normals) || !mesh.triangles.SequenceEqual(triangles))
                    throw new InvalidOperationException("paving position, normal or index changed on upload");
                var colour=mesh.colors32;
                var tex=mesh.uv;
                var detail=mesh.uv2;
                for(int i=0;i<ink.Count;i++)
                    if(!colour[i].Equals(ink[i].Colour) || !tex[i].Equals(ink[i].UV) || !detail[i].Equals(ink[i].Data))
                        throw new InvalidOperationException("paving colour or UV changed at "+i);
                var stripe=new List<Vector4>();
                mesh.GetUVs(2,stripe);
                if(markings==null?stripe.Count!=0:!markings.SequenceEqual(stripe))
                    throw new InvalidOperationException("markings changed on upload");
                return mesh.vertexCount;
            }
            finally { UnityEngine.Object.Destroy(mesh); }
        }

        internal bool ValidationSameMesh(CityStreetPaving b)=>
            vertices.SequenceEqual(b.vertices) && normals.SequenceEqual(b.normals) &&
            ink.SequenceEqual(b.ink) &&
            triangles.SequenceEqual(b.triangles) && bridgeStart==b.bridgeStart && bridgeIndex==b.bridgeIndex &&
            (markings==null ? b.markings==null : b.markings!=null && markings.SequenceEqual(b.markings));
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckPavingBuffers(LivingCitySurface view, CityStreetJoin join)
        {
            var left=view.ValidationSheet(join.A).Plan;
            var right=view.ValidationSheet(join.B).Plan;
            var spans=new[]{join};
            var pool=new CityStreetPaving.StagingPool();
            CityStreetPaving Build(bool a,bool pooled)
            {
                var plan=a?left:right;
                var pos=a?join.PathA[0]:join.PathB[join.PathB.Length-1];
                return CityStreetPaving.Bake(plan.City,plan.Layout,pos,510,spans,a?join.A:join.B,pooled?pool:null);
            }
            var a=await Task.Run(()=>Build(true,false));
            var b=await Task.Run(()=>Build(false,false));
            for(int i=0;i<3;i++)
            {
                var pair=await Task.WhenAll(Task.Run(()=>Build(true,true)),Task.Run(()=>Build(false,true)));
                Check(a.ValidationSameMesh(pair[0]) && b.ValidationSameMesh(pair[1]) &&
                    a.ValidationSameSurvey(pair[0]) && b.ValidationSameSurvey(pair[1]),
                    "simultaneous district jobs aliased a stream or changed a kerb");
                var first=pair[i&1]; var last=pair[1-(i&1)];
                first.ReturnStaging();
                var next=await Task.Run(()=>Build((i&1)!=0,true));
                var expected=(i&1)!=0?a:b;
                Check(expected.ValidationSameMesh(next) && expected.ValidationSameMesh(last) &&
                    a.ValidationSameSurvey(pair[0]) && b.ValidationSameSurvey(pair[1]),
                    "returning the old sheet modified live traffic, yards or the neighbouring mesh");
                last.ReturnStaging();
                next.ReturnStaging();
            }
            // Mono can return zero for both worker allocation counters. Check
            // the actual stream objects and capacities in the two live jobs.
            var warmA=await Task.Run(()=>Build(true,true));
            var warmB=await Task.Run(()=>Build(false,true));
            var sa=warmA.ValidationBuffers;
            var sb=warmB.ValidationBuffers;
            Check(sa!=sb,"two in-flight sheets share a writable stream");
            long bytes=sa.Bytes+sb.Bytes;
            warmA.ReturnStaging();warmB.ReturnStaging();
            for(int i=0;i<4;i++)
            {
                var next=await Task.Run(()=>Build(i%2==0,true));
                var active=next.ValidationBuffers;
                Check((sa==active || sb==active) && sa.Bytes+sb.Bytes==bytes &&
                    (i%2==0?a:b).ValidationSameMesh(next),"a warm repaint allocated new vertex streams");
                next.ReturnStaging();
            }
            Check(bytes>0,"empty street workload");
            Report($"PAVING paired=3 repaints=4 reusedBuffers=4 retained={bytes} routes={a.Footways.Count}+{b.Footways.Count}");
        }
    }
}
#endif
