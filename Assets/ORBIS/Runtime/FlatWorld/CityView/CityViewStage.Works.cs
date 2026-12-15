using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class CityViewStage
    {
        // One common mesh for an entire era, with its parts identified by
        // vertex alpha. X and Z are fractions of the surveyed lot. Y is in
        // metres on the fence and deck, and normalised on the raising sides.
        static Mesh Workyard(int era)
        {
            var b=new CityStreetCraft();
            bool modern=era>=5;
            int fence=modern?0x477882:0x906848;
            int pole=(modern?0xc09052:0x765133)|CityStreetCraft.Masonry;
            int brace=(modern?0xe9be75:0xb99765)|CityStreetCraft.Masonry;
            int plank=(modern?0xb7b6ab:0xbc9b68)|CityStreetCraft.Water;
            b.Box(0,-.06f,0,.987f,.17f,.987f,plank);
            b.Box(0,.11f,-.47f,.99f,.085f,.038f,CityStreetCraft.Water|0x896043);
            b.Box(0,.11f,.47f,.99f,.085f,.038f,CityStreetCraft.Water|0x896043);
            // Keep the delivery opening in the front fence clear. All other
            // pieces remain inside the eaves, including diagonal braces.
            for(int sign=-1;sign<=1;sign+=2)
            {
                b.Box(sign*.488f,0,0,.014f,1.62f,.986f,fence);
                b.Box(sign*.313f,0,-.488f,.35f,1.62f,.014f,fence);
                for(int j=-1;j<=1;j++)
                    b.Box(j*.482f,0,sign*.482f,.015f,1,.015f,pole);
                b.Box(0,.87f,sign*.482f,.978f,.014f,.014f,brace);
                b.Beam(new Vector3(-.482f,.04f,sign*.487f),new Vector3(0,.87f,sign*.487f),.013f,.012f,brace);
                b.Beam(new Vector3(.482f,.04f,sign*.487f),new Vector3(0,.87f,sign*.487f),.013f,.012f,brace);
            }
            b.Box(0,0,.488f,.99f,1.62f,.014f,fence);
            var mesh=b.Finish(modern?"Steel workyard":"Timber workyard");
            // Avoid CPU culling a raised deck by its unanimated ground box.
            mesh.bounds=new Bounds(new Vector3(0,225,0),new Vector3(1.09f,451,1.09f));
            return mesh;
        }

        readonly struct Lift
        {
            internal readonly Vector3 Pile;
            internal readonly Quaternion Facing;
            internal readonly Vector4 Curve;
            internal readonly float Reach;
            internal Lift(CityPoint at,Quaternion q,Vector3 size,Vector4 clock)
            {
                Pile=StageOrigin+P(at,.12f)+q*new Vector3(size.x*.408f,0,-size.z*.405f);
                Facing=q;
                Curve=clock;
                Reach=Mathf.Min(38,Mathf.Min(size.x,size.z)*.86f);
            }
        }

        // One tower per shared job yard rather than a forest of overlapping
        // jibs above every high rise. Slew and trolley work over the footprint.
        void PlanCrane(Bucket bucket,CityPoint at,Quaternion q,Vector3 size,Vector4 curve)
        {
            if(bucket.Crane.HasValue && bucket.Crane.Value.Curve.y>=size.y)return;
            bucket.Crane=new Lift(at,q,size,curve);
            if(lifts==null)BuildCranes();
        }

        sealed class LiftGroup
        {
            internal readonly Mesh Mesh;
            internal readonly Matrix4x4[] Matrices=new Matrix4x4[96];
            internal int Count;
            internal LiftGroup(Mesh mesh)=>Mesh=mesh;
            internal void Add(Matrix4x4 m)=>Matrices[Count++]=m;
        }
        LiftGroup[] lifts;
        void ClearCranes()=>lifts=null;

        void BuildCranes()
        {
            const int steel=0xdc9133,rail=0xf4bf51,safety=0xf1ebd9,ink=0x3e4850;
            lifts=new LiftGroup[4];
            void Own(int index,CityStreetCraft craft,string name)
            {
                var mesh=craft.Finish("Site / "+name);
                meshes.Add(mesh);
                lifts[index]=new LiftGroup(mesh);
            }
            var mast=new CityStreetCraft();
            for(int x=-1;x<=1;x+=2)
            for(int z=-1;z<=1;z+=2)mast.Box(x*.55f,0,z*.55f,.134f,12,.134f,steel);
            for(int i=0;i<8;i++)
            {
                float side=i%2==0?.55f:-.55f, y=i*1.5f;
                for(int j=-1;j<=1;j+=2)
                {
                    mast.Beam(new Vector3(side,y,j*.55f),new Vector3(-side,y+1.5f,j*.55f),.084f,.088f,rail);
                    mast.Beam(new Vector3(j*.55f,y,side),new Vector3(j*.55f,y+1.5f,-side),.084f,.088f,rail);
                }
            }
            Own(0,mast,"Crane tower");
            var jib=new CityStreetCraft();
            jib.Drum(0,-.36f,0,.98f,.54f,.98f,ink,10);
            jib.Box(0,.15f,5.38f,1.25f,.27f,21.2f,steel);
            jib.Box(0,1.03f,5.38f,.63f,.13f,21.1f,rail);
            jib.Box(0,.24f,-4.37f,1.37f,1.32f,1.61f,0x747376);
            jib.Box(-.83f,.16f,.86f,1.14f,1.65f,1.52f,safety);
            jib.Box(-.83f,.68f,.86f,1.17f,.97f,1.54f,0x436879);
            for(int sign=-1;sign<=1;sign+=2)
            {
                jib.Beam(new Vector3(0,.25f,sign*1.66f),Vector3.up*4,.21f,.24f,rail);
                jib.Beam(Vector3.up*4,new Vector3(0,1.06f,sign==1?14:-4.7f),.068f,.068f,ink);
                for(int j=-5;j<16;j++)
                    jib.Beam(new Vector3(.45f*sign,j%2==0?.35f:1.05f,j),
                        new Vector3(.45f*sign,j%2==0?1.05f:.35f,j+1),.1f,.1f,rail);
            }
            jib.Box(0,1.16f,15.31f,.46f,.42f,.65f,0xc6452d);
            Own(1,jib,"Counterweight and jib");
            var lines=new CityStreetCraft();
            lines.Box(0,0,0,.077f,1,.077f,ink);
            Own(2,lines,"Lift cable");
            var load=new CityStreetCraft();
            load.Box(0,-.38f,0,.53f,.41f,.51f,steel);
            for(int sign=-1;sign<=1;sign+=2)
                load.Beam(Vector3.down*.36f,new Vector3(sign*1.35f,-1.42f,0),.064f,.064f,ink);
            for(int i=0;i<3;i++)load.Box(0,-1.51f-i*.17f,0,3.42f,.15f,.96f,i==0?0xb38454:0x916044);
            Own(3,load,"Travelling load");
        }

        void DrawCrane(Lift lift,Vector3 eye)
        {
            var time=lift.Curve;
            if(ConstructionProgress<time.z-.028f || ConstructionProgress>=time.w+.024f ||
                (lift.Pile-eye).sqrMagnitude>6500*6500)return;
            float t=Mathf.InverseLerp(time.z,time.w,ConstructionProgress);
            float assemble=Mathf.Min(Mathf.InverseLerp(time.z-.028f,time.z,ConstructionProgress),
                Mathf.InverseLerp(time.w+.024f,time.w,ConstructionProgress));
            float angle=t*(Mathf.PI*2)+time.z*17;
            float y=(time.y*t+9f)*assemble;
            int sections=Mathf.Max(1,Mathf.CeilToInt(y/14f));
            if(lifts[0].Count+sections>lifts[0].Matrices.Length || lifts[1].Count>=lifts[1].Matrices.Length)FlushCranes();
            var facing=lift.Facing*Quaternion.Euler(0,-45+32*Mathf.Sin(angle),0);
            float taper=Mathf.Min(1,lift.Reach/12);
            float h=y/sections;
            for(int j=0;j<sections;j++)
                lifts[0].Add(Matrix4x4.TRS(lift.Pile+Vector3.up*(j*h),lift.Facing,new Vector3(taper,h/12,taper)));
            Vector3 swivel=lift.Pile+Vector3.up*y;
            lifts[1].Add(Matrix4x4.TRS(swivel,facing,new Vector3(taper,taper,lift.Reach/16)*assemble));
            float reach=lift.Reach*(.53f+.245f*Mathf.Sin(angle*1.94f));
            var tip=swivel+facing*Vector3.forward*(reach*assemble);
            float cable=(3.65f+1.65f*Mathf.Cos(angle*2.3f))*assemble;
            var payload=tip-Vector3.up*cable;
            lifts[2].Add(Matrix4x4.TRS(payload,facing,new Vector3(1,cable,1)));
            lifts[3].Add(Matrix4x4.TRS(payload,facing,Vector3.one*assemble));
            CranesDrawn++;
        }

        void FlushCranes()
        {
            if(lifts==null)return;
            foreach(var part in lifts)
            {
                if(part.Count==0)continue;
                Graphics.DrawMeshInstanced(part.Mesh,0,panorama,part.Matrices,part.Count,null,
                    ShadowCastingMode.Off,false,StageLayer,stageCam,LightProbeUsage.Off);
                part.Count=0;
            }
        }
    }
}
