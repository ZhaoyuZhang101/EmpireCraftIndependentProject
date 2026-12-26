using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // Camera-facing tapered streaks. One draw per battlefield, irrespective of the number of contacts.
    // Local metres are transformed with the same surface frame as the fighters every frame.
    internal sealed class TownBattleEmbers : IDisposable
    {
        const int MaxBursts=28;
        const int MaxQuads=MaxBursts*18;
        readonly Mesh mesh;
        readonly Material material;
        readonly GameObject go;
        readonly MeshRenderer renderer;
        readonly List<Vector3> pos=new List<Vector3>(MaxQuads*4);
        readonly List<Color32> colors=new List<Color32>(MaxQuads*4);
        readonly List<Vector2> uv=new List<Vector2>(MaxQuads*4);
        readonly List<int> index=new List<int>(MaxQuads*6);
        struct Burst
        {
            internal float At,X,Z,Height,Force;
            internal int Seed;
            internal bool Wet,Steel;
        }
        readonly Burst[] bursts=new Burst[MaxBursts];
        int next;
        public int VisibleBursts { get; private set; }

        public TownBattleEmbers(Transform parent)
        {
            var shader=Resources.Load<Shader>("ORBIS/CivilizationDemo/TownBattleEmbers");
            if (!shader) return;
            material=new Material(shader) { hideFlags=HideFlags.DontSave };
            mesh=new Mesh { name="兵刃锋芒与飞火", hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic();
            go=TownDemoView.Child(parent,"受击火星").gameObject;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.sharedMaterial=material;
            renderer.enabled=false;
        }

        public void Add(float x,float z,float height,float time,float force,bool wet,bool steel)
        {
            if (!renderer) return;
            int seed=++next;
            bursts[seed%MaxBursts]=new Burst { At=time, X=x, Z=z, Height=height,
                Force=force, Wet=wet, Steel=steel, Seed=seed };
        }

        void Strip(Vector3 start,Vector3 end,Vector3 axis,Color32 color)
        {
            int v=pos.Count;
            pos.Add(start+axis);pos.Add(start-axis);pos.Add(end-axis);pos.Add(end+axis);
            colors.Add(color);colors.Add(color);colors.Add(color);colors.Add(color);
            uv.Add(new Vector2(-1,1));uv.Add(new Vector2(-1,-1));uv.Add(new Vector2(1,-1));uv.Add(new Vector2(1,1));
            index.Add(v);index.Add(v+2);index.Add(v+1);
            index.Add(v);index.Add(v+3);index.Add(v+2);
        }

        public delegate bool Surface(float x,float z,out Vector3 position,out Quaternion rotation);

        public void Render(float now,float scale,Camera camera,Surface surface)
        {
            if (!renderer || !camera) return;
            pos.Clear(); colors.Clear(); uv.Clear(); index.Clear();
            VisibleBursts=0;
            var view=camera.transform.forward;
            var right=camera.transform.right;
            var up=camera.transform.up;
            var local=go.transform.worldToLocalMatrix;
            foreach (var b in bursts)
            {
                float age=now-b.At;
                float life=b.Steel ? .26f : .55f;
                if (b.Seed==0 || age<0 || age>=life || !surface(b.X,b.Z,out var foot,out var frame)) continue;
                Vector3 origin=foot+frame*Vector3.up*(scale*b.Height);
                float fade=1-age/life;
                var flash=b.Wet ? new Color32(141,211,255,130) : b.Steel ?
                    new Color32(255,239,162,225) : new Color32(255,126,38,245);
                float size=scale*b.Force;
                VisibleBursts++;
                if (age<.13f)
                {
                    float d=size*(1-age/.13f)*(b.Steel?.58f:1.1f);
                    Strip(local.MultiplyPoint3x4(origin-right*d),local.MultiplyPoint3x4(origin+right*d),
                        local.MultiplyVector(up*d),flash);
                }
                int n=b.Steel ? 7 : 16;
                for (int k=0;k<n;k++)
                {
                    float phi=k*2.399963f+b.Seed*3.16f;
                    float t=age+.016f;
                    float radius=(.66f+.34f*Mathf.Sin(phi*4f))*(b.Steel ? 4.5f : 5.5f);
                    float vy=(b.Steel ? 1.25f : 3.1f)+Mathf.Cos(phi*.7f)*1.65f;
                    Vector3 velocity=new Vector3(Mathf.Cos(phi)*radius,vy,Mathf.Sin(phi)*radius);
                    Vector3 shift=velocity*t-Vector3.up*(5.5f*t*t);
                    if (shift.y*b.Force+b.Height<.02f) continue;
                    Vector3 head=origin+frame*shift*size;
                    Vector3 delta=frame*(velocity-Vector3.up*(11*t));
                    Vector3 tail=head-delta*((b.Steel?.066f:.081f)*size*fade);
                    var width=Vector3.Cross(view,delta).normalized*(size*(b.Steel?.046f:.062f));
                    flash.a=(byte)(fade*202);
                    Strip(local.MultiplyPoint3x4(tail),local.MultiplyPoint3x4(head),local.MultiplyVector(width),flash);
                }
            }
            renderer.enabled=pos.Count>0;
            if (!renderer.enabled) return;
            mesh.Clear();
            mesh.SetVertices(pos); mesh.SetColors(colors); mesh.SetUVs(0,uv);
            mesh.SetTriangles(index,0,true);
        }

        public void Dispose()
        {
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (material) UnityEngine.Object.Destroy(material);
            if (go) UnityEngine.Object.Destroy(go);
        }
    }
}
