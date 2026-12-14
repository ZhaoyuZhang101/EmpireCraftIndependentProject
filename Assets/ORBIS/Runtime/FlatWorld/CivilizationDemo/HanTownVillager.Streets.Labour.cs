using System;
using UnityEngine;

namespace Orbis.Flat
{
    // Work poses are auxiliary clips for the original Han RT civilian rig.
    // The ordinary, guard and campaign atlases keep their native frame indices.
    internal enum LabourCycle : byte
    {
        None,Till,Sow,Reap,Pick,Fell,Quarry,Pan,Net,Row,Hoist,Build,Sort,Inspect,Read,Track,Converse,Fodder,Water
    }

    internal readonly struct LabourPose
    {
        internal const int Frames=24;
        const int Channels=245;
        internal static readonly Vector3 RightBind=new(.272f,.771f,.014f);
        internal static readonly Vector3 LeftBind=new(-.211f,.771f,.012f);
        static readonly Vector3 rightShoulder=new(.203f,1.382f,-.014f);
        static readonly Vector3 rightElbow=new(.237f,1.088f,-.012f);
        static readonly Vector3 leftShoulder=new(-.155f,1.382f,-.014f);
        static readonly Vector3 leftElbow=new(-.183f,1.088f,-.012f);
        internal readonly Vector3 Left,Right,LeftElbow,RightElbow;
        internal readonly Quaternion Tool;
        internal readonly float Stroke;
        readonly Matrix4x4 trunk,neck,lower,upperL,foreL,handL,upperR,foreR,handR;

        internal static int Count => (int)LabourCycle.Water*Frames;
        internal static float Period(LabourCycle job) => job switch
        {
            LabourCycle.Till=>1.52f, LabourCycle.Sow=>2.1f, LabourCycle.Reap=>1.46f,
            LabourCycle.Pick=>2.45f, LabourCycle.Fell=>1.75f, LabourCycle.Quarry=>1.42f,
            LabourCycle.Pan=>1.24f, LabourCycle.Net=>3.5f, LabourCycle.Row=>2.04f,
            LabourCycle.Hoist=>2.08f, LabourCycle.Build=>.93f, LabourCycle.Sort=>2.2f,
            LabourCycle.Inspect=>2.56f, LabourCycle.Read=>4.2f, LabourCycle.Converse=>6.4f,
            LabourCycle.Fodder=>2.6f, LabourCycle.Water=>3.2f, _=>3.2f
        };

        internal static int Index(LabourCycle job,int frame) => ((int)job-1)*Frames+frame;
        // Keep both samples inside the same clip, including the final frame.
        // The body, props and picking pass share this fractional frame pair.
        internal static Vector4 Playback(LabourCycle job,float seconds)
        {
            float tick=Mathf.Repeat(seconds/Period(job),1f)*Frames;
            int i=Mathf.Min((int)tick,Frames-1);
            float f=tick-i;
            int first=Index(job,i);
            if (f<.0001f) return new Vector4(first,first,1,0);
            return new Vector4(first,Index(job,i+1==Frames?0:i+1),f,0);
        }
        internal static void Grip(LabourCycle job,Vector4 frames,out Vector3 point,out Quaternion rotation)
        {
            ref readonly var a=ref Atlas.keys[(int)frames.x];
            ref readonly var b=ref Atlas.keys[(int)frames.y];
            point=Vector3.LerpUnclamped(a.PropPosition(job),b.PropPosition(job),frames.z);
            rotation=Quaternion.SlerpUnclamped(a.Tool,b.Tool,frames.z);
        }
        internal static Matrix4x4 Attachment(Vector4 pair,int handle)
        {
            var a=Atlas.keys[(int)pair.x].Motor(handle);
            var b=Atlas.keys[(int)pair.y].Motor(handle);
            for(int i=0;i<3;i++)a.SetRow(i,Vector4.LerpUnclamped(a.GetRow(i),b.GetRow(i),pair.z));
            return a;
        }
        internal static LabourPose At(LabourCycle job,int frame) => Atlas.keys[Index(job,frame)];

        static class Atlas
        {
            internal static readonly LabourPose[] keys=Build();
            static LabourPose[] Build()
            {
                var table=new LabourPose[Count];
                for(int i=0;i<table.Length;i++)
                    table[i]=new LabourPose((LabourCycle)(1+i/Frames),(i%Frames)/(float)Frames);
                return table;
            }
        }

        static Matrix4x4 Pivot(Vector3 point,Quaternion turn) =>
            Matrix4x4.TRS(point,turn,Vector3.one)*Matrix4x4.Translate(-point);
        static Matrix4x4 Bone(Vector3 a,Vector3 b,Vector3 u,Vector3 v) =>
            Matrix4x4.TRS(u,Quaternion.FromToRotation(b-a,v-u),Vector3.one)*Matrix4x4.Translate(-a);

        // Two-link inverse kinematics. Targets outside the reach envelope are
        // clamped to it. Shoulders follow the trunk, and wrists carry the props.
        static void Reach(Matrix4x4 body,Vector3 target,bool right,Quaternion grip,
            out Vector3 palm,out Vector3 elbow,out Matrix4x4 upper,out Matrix4x4 fore,out Matrix4x4 hand)
        {
            var a=right?rightShoulder:leftShoulder;
            var b=right?rightElbow:leftElbow;
            var c=right?RightBind:LeftBind;
            float l=Vector3.Distance(a,b),r=Vector3.Distance(b,c);
            var origin=body.MultiplyPoint3x4(a);
            var axis=target-origin;
            float d=Mathf.Clamp(axis.magnitude,.155f,l+r-.004f);
            var unit=axis.sqrMagnitude>.00001f ? axis.normalized : Vector3.down;
            var hint=body.MultiplyVector(new Vector3(right?.8f:-.8f,-1,-.56f));
            var elbowAxis=Vector3.ProjectOnPlane(hint,unit).normalized;
            if(elbowAxis.sqrMagnitude<.5f)elbowAxis=Vector3.Cross(unit,Vector3.right).normalized;
            float x=(d*d+l*l-r*r)/(2*d);
            elbow=origin+unit*x+elbowAxis*Mathf.Sqrt(Mathf.Max(0,l*l-x*x));
            palm=origin+unit*d;
            upper=Bone(a,b,origin,elbow);
            fore=Bone(b,c,elbow,palm);
            hand=Matrix4x4.TRS(palm,grip,Vector3.one)*Matrix4x4.Translate(-c);
        }

        LabourPose(LabourCycle job,float t)
        {
            float a=2*Mathf.PI*t, swing=Mathf.Sin(a), rock=Mathf.Cos(a);
            float u=(1-rock)*.5f;
            // A slow recovery and a shorter, weighted downstroke.
            float hit=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.58f,t))*
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.66f,1f,t)));
            float bend=6, twist=0, head=0;
            var l=new Vector3(-.19f,.90f,.29f);
            var r=new Vector3(.22f,.91f,.33f);
            var grip=Quaternion.identity;
            Stroke=u;
            switch(job)
            {
                case LabourCycle.Till:
                    bend=12+19*hit; twist=6*swing;
                    r=new(.17f,1.22f-.39f*hit,.31f+.19f*hit+.09f*swing);
                    l=r+new Vector3(-.198f,-.066f,.192f);
                    grip=Quaternion.Euler(23+24*hit,-13,0); Stroke=hit; break;
                case LabourCycle.Sow:
                    bend=14+14*u; twist=-8+14*swing;
                    l=new(-.15f,.88f,.36f);
                    r=new(.072f+.297f*swing,1.01f-.262f*u,.36f+.316f*u);
                    grip=Quaternion.Euler(17-32*swing,0,-12); break;
                case LabourCycle.Reap:
                    bend=26+12*u; twist=15*swing;
                    l=new(-.15f,.85f-.146f*u,.55f+.1f*rock);
                    r=new(.105f+.24f*swing,.721f-.139f*u,.526f+.153f*rock);
                    grip=Quaternion.Euler(25,37*swing,0); break;
                case LabourCycle.Pick:
                    bend=8-12*u; twist=-12*swing; head=-8*u;
                    r=new(.169f+.095f*swing,.934f+.893f*u,.315f+.118f*swing);
                    l=new(-.178f,.913f+.147f*u,.306f); break;
                case LabourCycle.Fell:
                    bend=6+14*hit;twist=-29+45*hit;
                    r=new(.347f-.21f*hit,1.4f-.4f*hit,.18f+.46f*hit);
                    l=new(.064f-.16f*hit,1.26f-.29f*hit,.239f+.209f*hit);
                    grip=Quaternion.Euler(-22+38*hit,68-73*hit,0); Stroke=hit; break;
                case LabourCycle.Quarry:
                    bend=5+31*hit; twist=10-15*hit;
                    r=new(.205f,1.56f-.884f*hit,.305f+.37f*hit);
                    l=new(.006f,1.307f-.596f*hit,.248f+.24f*hit);
                    grip=Quaternion.Euler(-50+95*hit,-6,0); Stroke=hit; break;
                case LabourCycle.Pan:
                    bend=17; twist=4*swing;
                    r=new(.258f+.11f*swing,1+.075f*rock,.53f+.051f*swing);
                    l=r+new Vector3(-.44f,.092f*swing,0);
                    grip=Quaternion.Euler(8f*rock,0,-12f*swing); break;
                case LabourCycle.Net:
                    bend=7+22*u;twist=19*swing;
                    r=new(.203f+.085f*rock,1.323f-.483f*u,.256f+.444f*u);
                    l=new(-.177f,.99f-.194f*swing,.359f+.216f*u);
                    grip=Quaternion.Euler(12+23*u,11*swing,0);break;
                case LabourCycle.Row:
                    bend=9+15*swing;twist=10*rock;
                    r=new(.35f,1.11f+.167f*rock,.281f+.34f*swing);
                    l=r+new Vector3(-.362f,.088f,.023f);
                    grip=Quaternion.Euler(-14*swing,12*rock,-22);break;
                case LabourCycle.Hoist:
                    bend=36-32*u; twist=-19*swing;
                    r=new(.263f,.579f+.652f*u,.515f+.144f*swing);
                    l=r+new Vector3(-.462f,0,0);break;
                case LabourCycle.Build:
                    bend=11+7*hit; twist=4*rock;
                    r=new(.225f,1.296f-.346f*hit,.315f+.223f*hit);
                    l=new(-.113f,.887f,.534f); grip=Quaternion.Euler(-44+82*hit,-9,0);
                    Stroke=hit;break;
                case LabourCycle.Sort:
                    bend=16+5*rock; twist=10*swing;
                    r=new(.146f+.112f*swing,.916f+.118f*rock,.509f+.135f*swing);
                    l=new(-.152f-.055f*rock,.934f-.142f*rock,.515f-.124f*swing);break;
                case LabourCycle.Inspect:
                    bend=4-5*u; twist=18*swing;
                    r=new(.198f,1.18f+.432f*u,.32f-.12f*u);
                    l=new(-.128f,1.024f,.367f);head=-8*u;break;
                case LabourCycle.Read:
                    bend=5; head=12+4*rock;
                    l=new(-.108f,1.105f+.032f*rock,.322f);
                    r=l+new Vector3(.254f-.174f*Mathf.Pow(u,4),.088f*Mathf.Pow(u,4),.032f);
                    grip=Quaternion.Euler(-23,0,0);break;
                case LabourCycle.Fodder:
                    bend=8+21*u; twist=7*swing; head=6*rock;
                    l=new(-.09f,.99f-.14f*u,.37f+.08f*u);
                    r=new(.23f+.135f*swing,.95f-.295f*u,.31f+.33f*u);
                    grip=Quaternion.Euler(14-24*u,-8*swing,9*rock);
                    break;
                case LabourCycle.Water:
                    bend=9+19*hit; twist=7*rock; head=5*swing;
                    l=new(-.154f,1.01f-.171f*hit,.372f+.214f*hit);
                    r=l+new Vector3(.271f,.043f+.141f*hit,.014f);
                    grip=Quaternion.Euler(11+61*hit,0,7*swing);
                    break;
                case LabourCycle.Converse:
                    // The other party starts half a cycle later: speak and
                    // illustrate, then relax the hands and nod in reply.
                    float explain=Mathf.Pow(Mathf.Max(0,swing),.9f);
                    float listen=Mathf.Max(0,-swing);
                    bend=1f+3.8f*explain; twist=-8*explain+2*rock;
                    head=12*listen*listen*(.5f+.5f*Mathf.Cos(4*a)) - 3*explain;
                    r=new(.234f+explain*.102f*Mathf.Sin(2*a),.82f+explain*(.44f+.114f*Mathf.Sin(3*a)),
                        .082f+explain*(.303f+.078f*Mathf.Cos(3*a)));
                    l=new(-.205f,.828f+.097f*explain,.095f+.105f*explain);
                    grip=Quaternion.Euler(-53*explain,15*rock,17*explain);
                    break;
                case LabourCycle.Track:
                    bend=34+7*swing; twist=27*rock; head=11*swing;
                    l=new(-.148f,.709f,.343f);
                    r=new(.188f+.15f*rock,.604f+.082f*rock,.54f+.152f*swing);break;
            }
            var origin=new Vector3(.023f,.947f,.007f);
            var upper=Quaternion.Euler(bend,twist,-1.6f*swing);
            trunk=Pivot(origin,upper);
            lower=Pivot(origin,Quaternion.Slerp(Quaternion.identity,upper,.5f));
            neck=trunk*Pivot(new Vector3(.028f,1.424f,0),Quaternion.Euler(head-.49f*bend,-.17f*twist,0));
            Reach(trunk,l,false,Quaternion.identity,out Left,out LeftElbow,out upperL,out foreL,out handL);
            Reach(trunk,r,true,grip,out Right,out RightElbow,out upperR,out foreR,out handR);
            Tool=grip;
        }

        internal Vector3 PropPosition(LabourCycle job) => job switch
        {
            LabourCycle.Water or LabourCycle.Pan or LabourCycle.Hoist or LabourCycle.Read => (Left+Right)*.5f,
            LabourCycle.Sow or LabourCycle.Pick => Left, _=>Right
        };

        internal Matrix4x4 Motor(int handle)
        {
            if(handle<18)return Matrix4x4.identity;
            if(handle==18 || handle==21 || handle==33)return trunk;
            if(handle==19 || handle==22 || handle>=218 && handle<226)return lower;
            if(handle==34 || handle==35 || handle>=202 && handle<218 || handle>=226)return neck;
            return handle switch
            {
                23 or 24=>upperL, 25 or 26=>foreL, 27=>handL,
                28 or 29=>upperR, 30 or 31=>foreR, 32=>handR, _=>Matrix4x4.identity
            };
        }

        // Most of the 245 authored handles share one of ten rigid transforms.
        // Convert each distinct transform once instead of crossing the engine
        // boundary for a million scalar float→half conversions on first use.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        readonly struct Rows
        {
            readonly ushort a,b,c,d,e,f,g,h,i,j,k,l;
            public Rows(Matrix4x4 m)
            {
                a=Mathf.FloatToHalf(m.m00); b=Mathf.FloatToHalf(m.m01); c=Mathf.FloatToHalf(m.m02); d=Mathf.FloatToHalf(m.m03);
                e=Mathf.FloatToHalf(m.m10); f=Mathf.FloatToHalf(m.m11); g=Mathf.FloatToHalf(m.m12); h=Mathf.FloatToHalf(m.m13);
                i=Mathf.FloatToHalf(m.m20); j=Mathf.FloatToHalf(m.m21); k=Mathf.FloatToHalf(m.m22); l=Mathf.FloatToHalf(m.m23);
            }
        }

        internal static Texture2D Bake()
        {
            var tex=new Texture2D(3*Channels,Count,TextureFormat.RGBAHalf,false,true)
                {name="Han RT · trades",hideFlags=HideFlags.HideAndDontSave,
                 wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point,anisoLevel=0};
            var pixels=tex.GetPixelData<Rows>(0);
            int offset=0;
            var identity=new Rows(Matrix4x4.identity);
            foreach(var pose in Atlas.keys)
            {
                var chest=new Rows(pose.trunk);
                var head=new Rows(pose.neck);
                var belt=new Rows(pose.lower);
                for(int j=0;j<Channels;j++)
                    pixels[offset++]=j switch
                    {
                        18 or 21 or 33=>chest,
                        19 or 22 or >=218 and <226=>belt,
                        34 or 35 or >=202 and <218 or >=226=>head,
                        >=23 and <=32=>new Rows(pose.Motor(j)),
                        _=>identity
                    };
            }
            tex.Apply(false,true);
            return tex;
        }
    }

    public sealed partial class HanTownVillager
    {
        static readonly int WorkAtlasId=Shader.PropertyToID("_HanAtlas");
        static readonly int WorkTexelId=Shader.PropertyToID("_HanAtlas_TexelSize");
        MaterialPropertyBlock baseBlock, craftBlock;
        GameObject handTool;
        Vector4 shownWorkFrame;
        internal LabourCycle CurrentLabour {get;private set;}
        internal Vector3 HandPoint {get;private set;}

        static void BindPoseMap(MaterialPropertyBlock block,Texture atlas)
        {
            block.SetTexture(WorkAtlasId,atlas);
            block.SetVector(WorkTexelId,new Vector4(1f/atlas.width,1f/atlas.height,atlas.width,atlas.height));
        }

        private sealed partial class SharedAssets
        {
            Texture2D labourAtlas;
            public Texture Labour => labourAtlas ? labourAtlas : labourAtlas=LabourPose.Bake();
        }

        // Outdoor worker, selected pioneer and campaign model all keep the same
        // sex, proportions and livery. Restore the complete original property
        // block when returning to locomotion, including guard kit switches.
        internal void SetLabour(LabourCycle job,float clock)
        {
            if(job==LabourCycle.None || GuardRole!=TownGuardRole.Civilian || properties==null)
            { EndLabour(); return; }
            if(CurrentLabour==LabourCycle.None)
            {
                ClearWallPose();
                if(running){running=false; ApplyLifeLook();}
                baseBlock=properties;
                craftBlock??=new MaterialPropertyBlock();
                body.GetPropertyBlock(craftBlock);
                properties=craftBlock;
                BindPoseMap(properties,assets.Labour);
            }
            var sample=LabourPose.Playback(job,clock);
            if(CurrentLabour==job && shownWorkFrame==sample)return;
            shownWorkFrame=sample;
            if(CurrentLabour!=job)
            {
                CurrentLabour=job;
                var mesh=TownArchitecture.LabourTool(job);
                if(mesh)
                {
                    if(!handTool)handTool=TownArchitecture.HeldImplement(transform,mesh);
                    else
                    {
                        handTool.GetComponent<MeshFilter>().sharedMesh=mesh;
                        handTool.SetActive(true);
                    }
                }
                else if(handTool)handTool.SetActive(false);
            }
            LabourPose.Grip(job,sample,out var point,out var rotation);
            HandPoint=point;
            if(handTool && handTool.activeSelf)
                handTool.transform.SetLocalPositionAndRotation(point,rotation);
            properties.SetVector(PoseId,sample);
            body.SetPropertyBlock(properties);
        }

        void EndLabour()
        {
            if(CurrentLabour==LabourCycle.None)return;
            shownWorkFrame=default;CurrentLabour=LabourCycle.None;
            if(handTool) handTool.SetActive(false);
            properties=baseBlock; baseBlock=null;
            body.SetPropertyBlock(properties);
        }

        internal sealed partial class StreetArt
        {
            // Per-mesh work batches keep one more atlas off the main crowd
            // shader. No extra texture or branch on the ordinary civilian path.
            readonly Batch[] labour=new Batch[8];
            internal int LabourCount {get;private set;}

            Batch WorkBatch(Batch from,int sex,TownCrowdResident p)
            {
                int slot=from==batches[sex]?6+sex:sex+2*(p.Style%3);
                if(labour[slot]==null)
                {
                    var entry=new Batch{Mesh=from.Mesh,Triangles=from.Triangles};
                    BindPoseMap(entry.Properties,assets.Labour);
                    labour[slot]=entry;
                }
                return labour[slot];
            }

            void PoseWork(TownCrowdResident person,Matrix4x4 model,LabourCycle job,float time)
            {
                person.Pose=LabourPose.Playback(job,time);
                LabourCount++;
                if(GearQueue==null)return;
                var tool=TownArchitecture.LabourTool(job);
                if(!tool)return;
                LabourPose.Grip(job,person.Pose,out var grip,out var turn);
                GearQueue(tool,model*Matrix4x4.TRS(grip,turn,Vector3.one));
            }
        }
    }
}
