using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // Each species shares one mesh, one bone-pose texture and one material. Unity instances the visible renderers.
    internal sealed partial class FlatWildlifeModel : IDisposable
    {
        static readonly int PoseId=Shader.PropertyToID("_FaunaPose"), GeoId=Shader.PropertyToID("_FaunaGeo"),
            HeadingId=Shader.PropertyToID("_FaunaHeading"), TrailId=Shader.PropertyToID("_FaunaTrail"), AtlasId=Shader.PropertyToID("_FaunaBones");
        static readonly Unity.Profiling.ProfilerMarker bakeShape=new("ORBIS.Wildlife.Bake");
        static readonly Unity.Profiling.ProfilerMarker uploadShape=new("ORBIS.Wildlife.Upload");
        static readonly Unity.Profiling.ProfilerMarker showModel=new("ORBIS.Wildlife.Show");
        static readonly Unity.Profiling.ProfilerMarker addInstance=new("ORBIS.Wildlife.Instance");
        readonly Shape[] shapes=new Shape[5];
        readonly Task<PreparedShape>[] preparing=new Task<PreparedShape>[5];
        readonly Transform root;
        readonly Shader shader;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        FlatScrollNavigator navigator;
        FlatSkyRenderer.ModelFrame lightFrame;
        internal int Count { get; private set; }
        internal bool Supported => shader && shader.isSupported;

        sealed class Instance
        {
            internal Transform Root;
            internal MeshRenderer Renderer;
            internal WildlifeActor Actor;
            internal int Clip, Previous, Current, Next;
            internal float Blend, FromPrevious, Switched;
        }

        const int Rows=Frames*(int)Motion.Count, Stride=3*Joints;

        // Species geometry and poses depend only on the authored dimensions.
        // Workers never touch actors, cameras, materials or other Unity objects.
        sealed class PreparedShape
        {
            internal readonly Art Art;
            internal readonly Matrix4x4[] Poses;
            internal readonly Vector3[] Rest;
            internal readonly int[] Bones, Triangles;
            internal readonly Color[] Pixels;

            internal PreparedShape(WildlifeSpecies species)
            {
                Art=new Art(species);
                Rest=Art.Points.ToArray(); Bones=new int[Rest.Length];
                for(int i=0;i<Bones.Length;i++) Bones[i]=(int)Art.Tags[i].x;
                Triangles=new int[Art.BodyIndices]; Art.Indices.CopyTo(0,Triangles,0,Triangles.Length);
                Poses=new Matrix4x4[Rows*Joints];
                Pixels=new Color[Rows*Stride];
                for(int row=0;row<Rows;row++)
                {
                    Art.Pose(row/Frames,(float)(row%Frames)/Frames,Poses,row*Joints);
                    for(int j=0;j<Joints;j++) for(int axis=0;axis<3;axis++)
                    {
                        var r=Poses[row*Joints+j].GetRow(axis);
                        Pixels[row*Stride+j*3+axis]=new Color(r.x,r.y,r.z,r.w);
                    }
                }
            }
        }

        sealed class Shape
        {
            internal readonly Art Art;
            internal readonly Mesh Mesh;
            internal readonly Material Material;
            internal readonly Texture2D Atlas;
            internal readonly List<Instance> Pool=new List<Instance>();
            internal readonly Matrix4x4[] Poses;
            internal readonly Vector3[] Rest, Scratch;
            internal readonly int[] Bones, Triangles;
            internal int Used;

            internal Shape(PreparedShape source, Shader shader)
            {
                using var measure=uploadShape.Auto();
                Art=source.Art; Rest=source.Rest; Bones=source.Bones; Triangles=source.Triangles; Poses=source.Poses;
                Scratch=new Vector3[Rest.Length];
                var species=Art.Species;
                Atlas=new Texture2D(Stride,Rows,TextureFormat.RGBAFloat,false,true) { name=species+" joint poses",
                    wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point,hideFlags=HideFlags.DontSave };
                Atlas.SetPixels(source.Pixels); Atlas.Apply(false,true);
                Mesh=new Mesh { name=species+" · articulated field model",hideFlags=HideFlags.DontSave };
                Mesh.SetVertices(Art.Points); Mesh.SetNormals(Art.Normals); Mesh.SetColors(Art.Colors);
                Mesh.SetUVs(0,Art.Tags); Mesh.SetTriangles(Art.Indices,0);
                // Includes airborne frames, antlers, spread wings, and the ground shadow.
                float radius=species==WildlifeSpecies.Deer?2.5f:species==WildlifeSpecies.Bird?1.17f:species==WildlifeSpecies.Rabbit?.87f:.32f;
                Mesh.bounds=new Bounds(new Vector3(0,radius*.35f,0),Vector3.one*(2*radius));
                Mesh.UploadMeshData(true);
                Material=new Material(shader) { name=species+" field pigments",enableInstancing=true,hideFlags=HideFlags.DontSave };
                Material.SetTexture(AtlasId,Atlas);
                Material.SetFloat("_FaunaSpecies",(int)species);
            }

            internal Vector3 Posed(Instance sample,int index)
            {
                int j=Bones[index]; Vector3 p=Rest[index];
                Vector3 a=Poses[sample.Current*Joints+j].MultiplyPoint3x4(p),b=Poses[sample.Next*Joints+j].MultiplyPoint3x4(p);
                Vector3 now=Vector3.LerpUnclamped(a,b,sample.Blend);
                if(sample.FromPrevious>=1) return now;
                return Vector3.LerpUnclamped(Poses[sample.Previous*Joints+j].MultiplyPoint3x4(p),now,sample.FromPrevious);
            }
        }

        internal FlatWildlifeModel(Transform parent)
        {
            shader=Resources.Load<Shader>("ORBIS/FlatWorld/WildlifeModels");
            root=new GameObject("地表野生动物").transform;
            root.SetParent(parent,false);
        }

        internal void Begin(FlatScrollNavigator navigation)
        {
            Count=0; navigator=navigation;
            for(int j=1;j<shapes.Length;j++) if(shapes[j]!=null) shapes[j].Used=0;
        }

        internal void Warm(WildlifeSpecies species)
        {
            int id=(int)species;
            if(id<=0 || id>=shapes.Length || shapes[id]!=null || preparing[id]!=null)return;
            preparing[id]=Schedule(species);
        }

        static Task<PreparedShape> Schedule(WildlifeSpecies species)
        {
            var task=Task.Run(()=>new PreparedShape(species));
            // A direct jump or world switch can release the result before the worker finishes.
            task.ContinueWith(t=>{ _=t.Exception; },TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        PreparedShape Take(WildlifeSpecies species)
        {
            int id=(int)species;
            var job=preparing[id];
            preparing[id]=null;
            // A direct jump still shows the complete articulated animal on its first frame.
            if(job!=null && job.IsCompletedSuccessfully)return job.Result;
            using var measure=bakeShape.Auto();
            return new PreparedShape(species);
        }

        static Motion ChooseMotion(WildlifeActor a,byte storm)
        {
            if(storm==FlatWildlifePresenter.StormModeSheltered) return Motion.Shelter;
            if(storm!=FlatWildlifePresenter.StormModeCalm)
                return (a.Species==WildlifeSpecies.Bird || a.Species==WildlifeSpecies.Butterfly)?Motion.Shelter:Motion.Brace;
            if(a.State==WildlifeState.Sleeping) return Motion.Sleep;
            if(a.MoveSpeed>.001f) return Motion.Move;
            return a.State==WildlifeState.Eating?Motion.Eat:Motion.Idle;
        }

        internal void Show(WildlifeActor actor,Vector3 ground,Quaternion rotation,float scale,
            Vector2 uv,Vector2 heading,byte storm,float variant,float wetness)
        {
            using var measure=showModel.Auto();
            int id=(int)actor.Species;
            if(id<=0 || id>=shapes.Length) return;
            Shape shape=shapes[id] ?? (shapes[id]=new Shape(Take(actor.Species),shader));
            int index=shape.Used++;
            if(index==0)
            {
                if(Count==0) lightFrame=new FlatSkyRenderer.ModelFrame(navigator.LocalFrame.Up,navigator.Morph,navigator.DisplaySpin);
                FlatSkyRenderer.CopySurfaceLighting(navigator.SurfaceMaterial,shape.Material);
                lightFrame.Apply(shape.Material);
            }
            if(index==shape.Pool.Count)
            {
                using var create=addInstance.Auto();
                var go=new GameObject(actor.Species+" · 地表个体");
                go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=shape.Mesh;
                var renderer=go.AddComponent<MeshRenderer>(); renderer.sharedMaterial=shape.Material;
                renderer.shadowCastingMode=ShadowCastingMode.On; renderer.receiveShadows=true;
                renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                shape.Pool.Add(new Instance { Root=go.transform,Renderer=renderer });
            }
            Instance instance=shape.Pool[index];
            if(!instance.Root.gameObject.activeSelf) instance.Root.gameObject.SetActive(true);
            instance.Root.SetPositionAndRotation(ground+rotation*(Vector3.up*(scale*.006f)),rotation);
            instance.Root.localScale=Vector3.one*scale;
            int clip=(int)ChooseMotion(actor,storm); float clock=actor.AnimationTime;
            if(instance.Actor!=actor)
            {
                instance.Clip=clip; instance.Switched=clock-1; instance.Previous=clip*Frames;
            }
            else if(instance.Clip!=clip)
            {
                instance.Previous=instance.Blend<.5f?instance.Current:instance.Next;
                instance.Switched=clock; instance.Clip=clip;
            }
            instance.Actor=actor;
            float phase=Mathf.Repeat(clock*Mathf.Lerp(.88f,1.12f,variant)/shape.Art.Cycle(clip)+variant,1)*Frames;
            int f=Mathf.Min(Frames-1,Mathf.FloorToInt(phase));
            instance.Current=clip*Frames+f; instance.Next=clip*Frames+(f+1)%Frames; instance.Blend=phase-f;
            float elapsed=clock-instance.Switched; if(elapsed<0) elapsed+=3600;
            instance.FromPrevious=Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/.19f));
            block.SetVector(PoseId,new Vector4(instance.Current,instance.Next,instance.Blend,instance.Previous));
            block.SetVector(GeoId,new Vector4(uv.x,uv.y,variant,instance.FromPrevious));
            block.SetVector(HeadingId,new Vector4(heading.x,heading.y,0,0));
            bool flying=actor.Species==WildlifeSpecies.Bird||actor.Species==WildlifeSpecies.Butterfly;
            float trailSpeed=flying&&storm!=FlatWildlifePresenter.StormModeCalm?0:actor.MoveSpeed;
            block.SetVector(TrailId,new Vector4(clock,trailSpeed,wetness,shape.Art.Length));
            instance.Renderer.SetPropertyBlock(block);
            Count++;
        }

        internal void End()
        {
            foreach(var shape in shapes)
            {
                if(shape==null) continue;
                for(int i=shape.Used;i<shape.Pool.Count;i++)
                {
                    var instance=shape.Pool[i];
                    if(instance.Actor==null) break;
                    instance.Root.gameObject.SetActive(false);
                    instance.Actor=null;
                }
            }
        }

        // Return the distance along the same world ray used for terrain, trees and map artwork.
        internal bool TryPick(Ray ray,IList<WildlifeActor> live,out WildlifeActor best,out float closest)
        {
            best=null; closest=float.PositiveInfinity;
            foreach(var shape in shapes)
            {
                if(shape==null || !FlatHarvestResources.IsHuntable(shape.Art.Species)) continue;
                for(int i=0;i<shape.Used;i++)
                {
                    var inst=shape.Pool[i];
                    if(!inst.Renderer.bounds.IntersectRay(ray) || !live.Contains(inst.Actor)) continue;
                    var inverse=inst.Root.worldToLocalMatrix;
                    Vector3 origin=inverse.MultiplyPoint3x4(ray.origin),direction=inverse.MultiplyVector(ray.direction);
                    for(int j=0;j<shape.Rest.Length;j++) if(shape.Bones[j]>=0) shape.Scratch[j]=shape.Posed(inst,j);
                    for(int j=0;j<shape.Triangles.Length;j+=3)
                    {
                        Vector3 a=shape.Scratch[shape.Triangles[j]],b=shape.Scratch[shape.Triangles[j+1]],c=shape.Scratch[shape.Triangles[j+2]];
                        if(RayTriangle(origin,direction,a,b,c,out float distance) && distance<closest)
                        { closest=distance;best=inst.Actor; }
                    }
                }
            }
            return best!=null;
        }

        internal static bool RayTriangle(Vector3 origin,Vector3 direction,Vector3 a,Vector3 b,Vector3 c,out float distance)
        {
            distance=0;
            Vector3 side=b-a, end=c-a, perp=Vector3.Cross(direction,end);
            float det=Vector3.Dot(side,perp);
            if(Mathf.Abs(det)<1e-9f) return false;
            Vector3 delta=origin-a;
            float u=Vector3.Dot(delta,perp)/det;
            if(u<0 || u>1) return false;
            var cross=Vector3.Cross(delta,side); float v=Vector3.Dot(direction,cross)/det;
            if(v<0 || u+v>1) return false;
            distance=Vector3.Dot(end,cross)/det;
            return distance>=0;
        }

        public void Dispose()
        {
            Array.Clear(preparing,0,preparing.Length);
            if(root) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); }
            foreach(var shape in shapes) if(shape!=null)
            {
                UnityEngine.Object.Destroy(shape.Mesh); UnityEngine.Object.Destroy(shape.Material); UnityEngine.Object.Destroy(shape.Atlas);
            }
        }
    }
}

