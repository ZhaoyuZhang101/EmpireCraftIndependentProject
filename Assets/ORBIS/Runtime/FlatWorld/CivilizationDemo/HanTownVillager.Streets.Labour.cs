using System;
using UnityEngine;

namespace Orbis.Flat
{
    // Work poses are auxiliary clips for the original Han RT civilian rig.
    // The ordinary, guard and campaign atlases keep their native frame indices.
    internal enum LabourCycle : byte
    {
        None,Till,Sow,Reap,Pick,Fell,Quarry,Pan,Net,Row,Hoist,Build,Sort,Inspect,Read,Track,Converse,Fodder,Water,
        // Append only. Saved field and construction cycles retain their indices.
        SitMeal,SitWrite,SitKeys,SitRest,SitRead,Wash,Cook,Knead,Serve,Teach,Press,Carry,Push,Pour,Rest,
        Conduct, SetShot, Rebound, Survey, ServeStep, PushStep, CarryStep, Plane, TakePulse, SitPulse, OpenDrawer, BeatWeft,
        ForgeHammer, DressStone, PotStir
    }

    internal readonly partial struct LabourPose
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

        internal static int Count => (int)LabourCycle.PotStir*Frames;
        internal static bool Seated(LabourCycle job) => job>=LabourCycle.SitMeal && job<=LabourCycle.SitRead ||
            job==LabourCycle.SitPulse;
        internal static readonly Vector3 SeatOffset=new(0,-.373f,-.386f);
        readonly bool seated;
        internal static float Period(LabourCycle job) => job switch
        {
            LabourCycle.Till=>1.52f, LabourCycle.Sow=>2.1f, LabourCycle.Reap=>1.46f,
            LabourCycle.Pick=>2.45f, LabourCycle.Fell=>1.75f, LabourCycle.Quarry=>1.42f,
            LabourCycle.Pan=>1.24f, LabourCycle.Net=>3.5f, LabourCycle.Row=>2.04f,
            LabourCycle.Hoist=>2.08f, LabourCycle.Build or LabourCycle.ForgeHammer or LabourCycle.DressStone=>.93f, LabourCycle.Sort=>2.2f,
            LabourCycle.Inspect=>2.56f, LabourCycle.Read=>4.2f, LabourCycle.Converse=>6.4f,
            LabourCycle.Fodder=>2.6f, LabourCycle.Water=>3.2f, LabourCycle.SitMeal=>3.65f,
            LabourCycle.SitWrite=>2.2f, LabourCycle.SitKeys=>1.61f, LabourCycle.SitRest=>5.3f,
            LabourCycle.SitRead=>4.6f, LabourCycle.Wash=>2.8f, LabourCycle.Cook or LabourCycle.PotStir=>1.71f,
            LabourCycle.Knead=>1.8f, LabourCycle.Serve=>3.6f, LabourCycle.Teach=>3.64f,
            LabourCycle.Press=>1.6f, LabourCycle.Carry=>2.8f, LabourCycle.Push=>2.1f,
            LabourCycle.Pour=>3.23f, LabourCycle.Rest=>5.56f, LabourCycle.Plane=>1.612f, LabourCycle.Conduct=>2.18f,
            LabourCycle.ServeStep or LabourCycle.PushStep or LabourCycle.CarryStep=>1,
            LabourCycle.TakePulse=>3.29f,LabourCycle.SitPulse=>4.42f,LabourCycle.OpenDrawer=>2.88f,
            LabourCycle.BeatWeft=>CityInteriorMotion.Loom.Period,
            LabourCycle.SetShot or LabourCycle.Rebound=>4.26f, LabourCycle.Survey=>6.8f, _=>3.2f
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
            var keys=Atlas.Keys;
            ref readonly var a=ref keys[(int)frames.x];
            ref readonly var b=ref keys[(int)frames.y];
            point=Vector3.LerpUnclamped(a.PropPosition(job),b.PropPosition(job),frames.z);
            rotation=Quaternion.SlerpUnclamped(a.Tool,b.Tool,frames.z);
        }
        internal static Matrix4x4 Attachment(Vector4 pair,int handle)
        {
            var keys=Atlas.Keys;
            var a=keys[(int)pair.x].Motor(handle);
            var b=keys[(int)pair.y].Motor(handle);
            for(int i=0;i<3;i++)a.SetRow(i,Vector4.LerpUnclamped(a.GetRow(i),b.GetRow(i),pair.z));
            return a;
        }
        internal static LabourPose At(LabourCycle job,int frame) => Atlas.Keys[Index(job,frame)];

        static class Atlas
        {
            // Publish only a complete table. The foreground never waits
            // on the background job's static constructor.
            static LabourPose[] table;
            internal static LabourPose[] Keys
            {
                get
                {
                    var ready=System.Threading.Volatile.Read(ref table);
                    if(ready!=null)return ready;
                    var own=Build();
                    return System.Threading.Interlocked.CompareExchange(ref table,own,null)??own;
                }
            }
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

        // Solve once for a chair. Pelvis travels back from the planted
        // soles. A two-bone knee bend retains each authored leg's lengths
        // and ankle position, including the asymmetric Han RT bind stance.
        static class Chair
        {
            internal static readonly Matrix4x4[] legs=Build();
            static Matrix4x4[] Build()
            {
                var transforms=new Matrix4x4[18];
                void Bend(int first,Vector3 hip,Vector3 knee,Vector3 ankle)
                {
                    var seat=hip+SeatOffset;
                    var axis=ankle-seat;
                    float d=axis.magnitude, upper=(hip-knee).magnitude, lower=(knee-ankle).magnitude;
                    var unit=axis/d;
                    float x=(d*d+upper*upper-lower*lower)/(2*d);
                    var hint=Vector3.ProjectOnPlane(Vector3.forward,unit).normalized;
                    var at=seat+unit*x+hint*Mathf.Sqrt(Mathf.Max(0,upper*upper-x*x));
                    var thigh=Bone(hip,knee,seat,at);
                    var shin=Bone(knee,ankle,at,ankle);
                    for(int j=0;j<9;j++)transforms[first+j]=j<3 ? thigh :
                        j==3 ? Matrix4x4.Translate(at-knee) : j<7 ? shin : Matrix4x4.identity;
                }
                Bend(0,new(-.081f,.902f,.032f),new(-.129f,.488f,.167f),new(-.121f,.069f,.054f));
                Bend(9,new(.116f,.89f,.027f),new(.142f,.466f,.146f),new(.111f,.069f,-.011f));
                return transforms;
            }
        }

        LabourPose(LabourCycle job,float t)
        {
            float a=2*Mathf.PI*t, swing=Mathf.Sin(a), rock=Mathf.Cos(a);
            float u=(1-rock)*.5f;
            // Wind up, accelerate into the impact frame used by audio/VFX,
            // then recoil and draw the tool back. No held pause at the bottom.
            float contact=job is LabourCycle.Till or LabourCycle.Fell?.50f:
                job==LabourCycle.DressStone?14f/Frames:13f/Frames;
            float hit=t<contact?Mathf.SmoothStep(0,1,Mathf.InverseLerp(contact-.32f,contact,t)):
                1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(contact,1,t));
            float load=0;
            float bend=6, twist=0, head=0;
            var l=new Vector3(-.19f,.90f,.29f);
            var r=new Vector3(.22f,.91f,.33f);
            var grip=Quaternion.identity;
            Stroke=u;
            gait=Travelling(job)?Mathf.RoundToInt(t*Frames):-1;
            switch(Stationary(job))
            {
                case LabourCycle.Till:
                    bend=12+19*hit; twist=6*swing;load=hit;
                    r=new(.112f-.05f*hit,1.22f-.384f*hit,.424f+.071f*hit+.042f*swing);
                    grip=Quaternion.Euler(5+39*hit,18-10*hit,0);
                    l=r-grip*Vector3.forward*.225f; Stroke=hit; break;
                case LabourCycle.Sow:
                    bend=14+14*u; twist=-8+14*swing; load=.49f*u;
                    l=new(-.15f,.88f,.36f);
                    r=new(.072f+.297f*swing,1.01f-.262f*u,.36f+.316f*u);
                    grip=Quaternion.Euler(17-32*swing,0,-12); break;
                case LabourCycle.Reap:
                    bend=26+12*u; twist=15*swing;load=.44f+.56f*u;
                    l=new(-.214f,.85f-.098f*u,.53f+.076f*rock);
                    r=new(.135f+.199f*swing,.721f-.139f*u,.526f+.153f*rock);
                    grip=Quaternion.Euler(25,37*swing,0); break;
                case LabourCycle.Pick:
                    bend=8-12*u; twist=-12*swing; head=-8*u;load=.43f*(1-u);
                    r=new(.169f+.095f*swing,.934f+.893f*u,.315f+.118f*swing);
                    l=new(-.178f,.913f+.147f*u,.306f); break;
                case LabourCycle.Fell:
                    bend=6+14*hit;twist=-22+33*hit;load=.71f*hit;
                    r=new(.313f-.254f*hit,1.40f-.412f*hit,.355f+.154f*hit);
                    grip=Quaternion.Euler(-22+38*hit,68-75*hit,0);
                    l=r-grip*Vector3.forward*.218f; Stroke=hit; break;
                case LabourCycle.Quarry:
                    bend=5+31*hit; twist=10-15*hit;load=hit;
                    r=new(.145f-.061f*hit,1.56f-.772f*hit,.376f+.137f*hit);
                    grip=Quaternion.Euler(-50+96*hit,14-20*hit,0);
                    l=r-grip*Vector3.forward*.214f; Stroke=hit; break;
                case LabourCycle.Pan:
                    bend=17; twist=4*swing;
                    grip=Quaternion.Euler(8f*rock,0,-12f*swing);
                    r=new(.215f+.11f*swing,1+.075f*rock,.482f+.051f*swing);
                    l=r-grip*Vector3.right*.384f;break;
                case LabourCycle.Net:
                    bend=7+22*u;twist=12*swing;load=.8f*u;
                    r=new(.117f+.044f*rock,1.323f-.43f*u,.435f+.131f*u);
                    grip=Quaternion.Euler(12+23*u,12+11*swing,0);
                    l=r-grip*Vector3.forward*.211f;break;
                case LabourCycle.Row:
                    bend=9+15*swing;twist=10*rock;
                    r=new(.227f,1.095f+.134f*rock,.392f+.169f*swing);
                    grip=Quaternion.Euler(-10*swing,9*rock,5+7*rock);
                    l=r+grip*new Vector3(-.364f,.243f,-.0145f);break;
                case LabourCycle.Hoist:
                    bend=36-32*u; twist=-19*swing;load=1-u;
                    r=new(.263f,.579f+.652f*u,.515f+.144f*swing);
                    l=r+new Vector3(-.462f,0,0);break;
                case LabourCycle.Build:
                    // The hammer's face is 111 mm below its grip. The mason
                    // uses a lower strike than a smith at the anvil.
                    bool low=job==LabourCycle.DressStone;
                    float landing=low?.767f:job==LabourCycle.ForgeHammer?1.207f:1.144f;
                    bend=9+(low?23:7)*hit; twist=4*rock;load=(low?.81f:.32f)*hit;
                    r=new(.213f-.029f*hit,Mathf.Lerp(1.412f,landing,hit),.268f+(low?.165f:.085f)*hit);
                    l=new(-.152f,low?.961f-.14f*hit:landing+.025f,.423f);
                    grip=Quaternion.Euler(-54+54*hit,-4+4*hit,0);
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
                case LabourCycle.SitMeal:
                    bend=7+5*rock; head=8*rock;
                    l=new(-.174f,1.221f+.011f*swing,.399f);
                    r=new(.147f-.088f*u,1.314f+.154f*u,.421f-.221f*u);
                    grip=Quaternion.Euler(15-37*u,-14,0);break;
                case LabourCycle.SitWrite:
                    bend=14+2*rock; head=12;twist=4*swing;
                    l=new(-.152f,1.205f,.455f);
                    r=new(.102f+.076f*swing,1.287f+.018f*Mathf.Max(0,Mathf.Sin(a*3)),.499f+.05f*rock);
                    grip=Quaternion.Euler(13,-7,-9);break;
                case LabourCycle.SitKeys:
                    bend=5+2*rock; head=2+6*u;
                    l=new(-.131f+.039f*rock,1.222f+.017f*Mathf.Sin(a*4),.424f+.025f*swing);
                    r=new(.119f+.027f*swing,1.224f+.018f*Mathf.Cos(a*5),.42f-.033f*rock);break;
                case LabourCycle.SitRest:
                    bend=-4+3*rock;head=2*swing;twist=6*rock;
                    l=new(-.17f,.972f,.268f+.024f*rock);
                    r=new(.176f,.962f+.061f*u,.258f+.073f*u);break;
                // The two people breathe independently. Their hands share
                // one wrist rest in metres, even on a stretched floor plan.
                case LabourCycle.SitPulse:
                    bend=13+2*rock;head=4+5*swing;twist=-3;
                    l=new(-.163f,1.246f,.592f);
                    r=new(.184f,.952f+.041f*u,.266f+.031f*swing);break;
                case LabourCycle.TakePulse:
                    bend=29+4*u;head=10+7*rock;twist=3*swing;
                    r=new(.163f+.008f*swing,.961f+.008f*rock,.635f);
                    l=new(-.124f,.895f+.036f*u,.449f+.02f*swing);
                    grip=Quaternion.Euler(18,0,-12);break;
                case LabourCycle.OpenDrawer:
                    bend=8+3*rock;head=6+7*u;twist=-2*swing;
                    r=new(.116f,1.109f,.557f-.176f*hit);
                    l=new(-.114f,.958f+.044f*hit,.329f+.071f*u);
                    grip=Quaternion.Euler(-12,0,-9);break;
                case LabourCycle.BeatWeft:
                    var loom=new CityInteriorMotion.Loom(t);
                    bend=12-11*loom.Beat;head=7;twist=4*loom.Shuttle;
                    l=new(-.193f,1.235f-.103f*loom.Beat,CityInteriorMotion.Loom.Reach-.183f*loom.Beat);
                    r=l+new Vector3(.386f,0,0);
                    grip=Quaternion.Euler(-21+14*loom.Beat,0,0);break;
                case LabourCycle.SitRead:
                    bend=5;head=15+3*rock;
                    l=new(-.137f,1.269f+.017f*swing,.394f);
                    r=new(.121f-.077f*Mathf.Pow(u,4),1.274f+.063f*Mathf.Pow(u,4),.393f);
                    grip=Quaternion.Euler(-31,0,0);break;
                case LabourCycle.Wash:
                    bend=21+9*rock;head=9+6*swing;
                    l=new(-.079f+.025f*swing,.964f+.396f*u,.472f-.146f*u);
                    r=new(.111f+.022f*rock,.964f+.418f*u,.454f-.141f*u);break;
                case LabourCycle.Cook:
                    bool pot=job==LabourCycle.PotStir;
                    bend=(pot?21:10)+3*rock;twist=6*swing;load=pot?.49f:0;
                    l=new(-.241f,(pot?.941f:1.185f)+.024f*rock,.417f);
                    r=new(.042f+.076f*swing,(pot?1.073f:1.338f)+.036f*rock,.46f+.052f*rock);
                    grip=Quaternion.Euler(30+5*rock,8*swing,0);break;
                case LabourCycle.Plane:
                    // Push on the cutting stroke, lift the sole on the return.
                    // Both hands share the same transverse wooden handle.
                    bend=19+19*u;twist=2*rock;head=4;load=.37f*u;
                    l=new(-.153f,1.009f+.054f*Mathf.Max(0,-swing),.247f+.372f*u);
                    r=l+new Vector3(.319f,0,0);
                    break;
                case LabourCycle.Knead:
                    bend=18+8*swing;load=.41f*u;
                    l=new(-.116f,.984f+.066f*rock,.496f+.117f*swing);
                    r=new(.134f,.984f+.066f*rock,.487f+.117f*swing);break;
                case LabourCycle.Serve:
                    bend=1+3*rock;twist=3*swing;
                    l=new(-.204f,1.11f+.032f*rock,.355f);
                    r=l+new Vector3(.432f,.008f*swing,0);break;
                case LabourCycle.Teach:
                    bend=3;head=5*swing;twist=7*rock;
                    l=new(-.158f,1.056f,.309f);
                    r=new(.169f+.188f*swing,1.412f+.196f*Mathf.Sin(2*a),.453f+.045f*rock);
                    grip=Quaternion.Euler(-19+8*swing,-9+19*swing,0);break;
                case LabourCycle.Press:
                    bend=8+8*hit;twist=7*swing;
                    l=new(-.193f,.998f,.476f);r=new(.038f+.096f*swing,1.343f-.231f*hit,.425f+.1f*rock);
                    grip=Quaternion.Euler(-8+14*rock,0,-12*swing);break;
                case LabourCycle.Carry:
                    bend=5+4*rock;twist=3*swing;
                    l=new(-.21f,.992f+.044f*rock,.361f);
                    r=l+new Vector3(.468f,.01f*swing,.021f*rock);break;
                case LabourCycle.Push:
                    bend=12+2*rock;
                    l=new(-.213f,.979f+.016f*swing,.543f);
                    r=l+new Vector3(.446f,.007f*rock,.013f*swing);break;
                case LabourCycle.Pour:
                    bend=9+11*u;twist=6*rock;
                    l=new(-.167f,1.064f+.523f*u,.349f+.103f*u);
                    r=l+new Vector3(.374f,.182f*u,.036f*swing);
                    grip=Quaternion.Euler(8+71*u,0,11*u);break;
                case LabourCycle.Conduct:
                    bend=4+5*Mathf.Sin(a*2);twist=9*swing;
                    l=new(-.301f+.116f*rock,1.266f+.184f*Mathf.Sin(a+.68f),.405f);
                    r=new(.239f+.227f*swing,1.479f+.239f*Mathf.Cos(2*a),.441f+.047f*rock);
                    grip=Quaternion.Euler(-17-31*Mathf.Cos(a*2),22*swing,0);break;
                case LabourCycle.SetShot:
                {
                    // The ball detaches on release and comes back on a
                    // chest pass. Both hands share the same moving centre.
                    float set=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.128f,.293f,t))*
                        (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.372f,.593f,t)));
                    bend=7-10*set; head=-14*set;
                    l=new(-.104f,1.132f+.602f*set,.409f+.044f*set);
                    r=l+new Vector3(.242f,.036f*set,.011f);
                    break;
                }
                case LabourCycle.Survey:
                    bend=11.16f+.88f*rock;
                    head=-7.5f-.731f*rock;twist=3*swing;
                    l=new(-.117f+.016f*swing,1.531f,.346f+.026f*swing);
                    r=new(.151f+.017f*swing,1.529f,.344f-.018f*swing);
                    break;
                case LabourCycle.Rebound:
                {
                    float recover=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.488f,.644f,t))*
                        (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.765f,.925f,t)));
                    bend=5+12*recover;head=7*recover;
                    l=new(-.109f,1.272f-.284f*recover,.388f+.178f*recover);
                    r=l+new Vector3(.234f,.008f*rock,0);break;
                }
                case LabourCycle.Rest:
                    bend=1.8f+.95f*swing;head=-2+1.7f*rock;
                    l=new(-.063f,1.035f,.177f+.016f*rock);r=new(.048f,.924f,.155f+.014f*rock);break;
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
                    bend=34+7*swing; twist=27*rock; head=11*swing;load=.78f+.19f*swing;
                    l=new(-.148f,.709f,.343f);
                    r=new(.188f+.15f*rock,.604f+.082f*rock,.54f+.152f*swing);break;
            }
            var origin=new Vector3(.023f,.947f,.007f);
            var upper=Quaternion.Euler(bend,twist,-1.6f*swing);
            seated=Seated(job);
            brace=Mathf.RoundToInt(load*(Frames-1));
            var displacement=seated ? SeatOffset : gait>=0?Gait.Pelvis(t):Vector3.zero;
            l+=displacement; r+=displacement;
            if(brace>0)displacement+=Gait.Weight(brace);
            var shift=Matrix4x4.Translate(displacement);
            trunk=shift*Pivot(origin,upper);
            lower=shift*Pivot(origin,Quaternion.Slerp(Quaternion.identity,upper,.5f));
            neck=trunk*Pivot(new Vector3(.028f,1.424f,0),Quaternion.Euler(head-.49f*bend,-.17f*twist,0));
            bool twoHands=job is LabourCycle.Till or LabourCycle.Fell or LabourCycle.Quarry or LabourCycle.Row or LabourCycle.Net or LabourCycle.Pan;
            Reach(trunk,l,false,twoHands?grip:Quaternion.identity,out Left,out LeftElbow,out upperL,out foreL,out handL);
            Reach(trunk,r,true,grip,out Right,out RightElbow,out upperR,out foreR,out handR);
            Tool=grip;
        }

        internal Vector3 PropPosition(LabourCycle job) => Stationary(job) switch
        {
            LabourCycle.Water or LabourCycle.Pan or LabourCycle.Hoist or LabourCycle.Read or
            LabourCycle.SitRead or LabourCycle.Serve or LabourCycle.Carry or LabourCycle.Pour or
            LabourCycle.Push or LabourCycle.Plane or LabourCycle.SetShot or LabourCycle.Rebound or
            LabourCycle.BeatWeft => (Left+Right)*.5f,
            LabourCycle.Sow or LabourCycle.Pick => Left, _=>Right
        };

        internal Matrix4x4 Motor(int handle)
        {
            if(handle<18)return seated ? Chair.legs[handle] : gait>=0?Gait.legs[gait*18+handle]:
                brace>0?Gait.braced[brace*18+handle]:Matrix4x4.identity;
            if(handle==20 && brace>0)return Matrix4x4.Translate(Gait.Weight(brace));
            if(handle==20 && gait>=0)return Matrix4x4.Translate(Gait.Pelvis(gait/(float)Frames));
            if(handle==20 && seated)return Matrix4x4.Translate(SeatOffset);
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

        // Prepare one immutable pose table. This worker only packs
        // thread-safe rig maths, never a texture, actor or simulation clock.
        // A direct jump is allowed to win the race and fill the texture
        // itself. A discarded result has no route back into a later world.
        sealed class Preparation
        {
            internal volatile bool Discarded;
            internal volatile Rows[] Ready;
            internal void Run()
            {
                if(Discarded)return;
                var rows=new Rows[Channels*Count];
                Pack(rows,this);
                if(!Discarded)Ready=rows;
            }
        }
        static Preparation preparation;
        internal static bool Prepared=>preparation?.Ready!=null;

        internal static void Stage()
        {
            if(preparation!=null || SystemInfo.processorCount<6 || SystemInfo.systemMemorySize<8192)return;
            var job=preparation=new Preparation();
            _=System.Threading.Tasks.Task.Run(job.Run);
        }

        internal static void DropStage()
        {
            if(preparation==null)return;
            preparation.Discarded=true;
            preparation=null;
        }

        internal static Texture2D Bake()
        {
            var tex=new Texture2D(3*Channels,Count,TextureFormat.RGBAHalf,false,true)
                {name="Han RT · trades",hideFlags=HideFlags.HideAndDontSave,
                 wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point,anisoLevel=0};
            var pixels=tex.GetPixelData<Rows>(0);
            var ready=preparation?.Ready;
            DropStage();
            if(ready!=null)pixels.CopyFrom(ready);
            else Pack(pixels.AsSpan(),null);
            tex.Apply(false,true);
            return tex;
        }

        static void Pack(Span<Rows> pixels,Preparation job)
        {
            int offset=0;
            var identity=new Rows(Matrix4x4.identity);
            foreach(var pose in Atlas.Keys)
            {
                if(job!=null && job.Discarded)return;
                var chest=new Rows(pose.trunk);
                var head=new Rows(pose.neck);
                var belt=new Rows(pose.lower);
                for(int j=0;j<Channels;j++)
                    pixels[offset++]=j switch
                    {
                        <18 when pose.seated || pose.gait>=0 || pose.brace>0=>new Rows(pose.Motor(j)),
                        20 when pose.seated || pose.gait>=0 || pose.brace>0=>new Rows(pose.Motor(20)),
                        18 or 21 or 33=>chest,
                        19 or 22 or >=218 and <226=>belt,
                        34 or 35 or >=202 and <218 or >=226=>head,
                        >=23 and <=32=>new Rows(pose.Motor(j)),
                        _=>identity
                    };
            }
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
                using(prepareMotion.Auto())BindPoseMap(properties,assets.Labour);
            }
            var sample=LabourPose.Playback(job,clock);
            if(CurrentLabour==job && shownWorkFrame==sample)return;
            shownWorkFrame=sample;
            if(CurrentLabour!=job)
            {
                CurrentLabour=job;
                using var timing=equipTool.Auto();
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
            if(studioCrown)studioCrown.SetPropertyBlock(properties);
        }

        void EndLabour()
        {
            if(CurrentLabour==LabourCycle.None)return;
            shownWorkFrame=default;CurrentLabour=LabourCycle.None;
            if(handTool) handTool.SetActive(false);
            properties=baseBlock; baseBlock=null;
            body.SetPropertyBlock(properties);
            if(studioCrown)studioCrown.SetPropertyBlock(properties);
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

            internal Matrix4x4 UniformSocket(TownCrowdResident person,LabourCycle job,bool head=false)
            {
                var pose=assets.SocketPose(head?Socket.Head:Socket.Chest,person.Pose,job!=LabourCycle.None);
                if(!head)return pose;
                // Match the batch actually submitted, including the first
                // distant frame while a detailed outfit is being prepared.
                int sex=person.Female?1:0;
                int look=sex+2*(person.Style%3);
                int fit=detailed && near[look]!=null?near[look].Shape:batches[sex].Shape;
                return pose*assets.HeadwearFit(fit);
            }

            void PoseWork(TownCrowdResident person,Matrix4x4 model,LabourCycle job,float time)
            {
                person.Pose=LabourPose.Playback(job,time);
                LabourCount++;
                if(GearQueue==null)return;
                var tool=TownArchitecture.LabourTool(job);
                if(!tool)return;
                LabourPose.Grip(job,person.Pose,out var grip,out var turn);
                var palm=LabourPose.FitAge(grip,person.AgeClass);
                GearQueue(tool,model*Matrix4x4.TRS(palm,turn,Vector3.one*LabourPose.WidthFor(person.AgeClass)));
            }
        }
    }
}
