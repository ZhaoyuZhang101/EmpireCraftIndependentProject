using UnityEngine;

namespace Orbis.Flat
{
    // Loaded walks reuse the original Han skeleton, clothing and grip clips.
    // One IK table for the legs serves every carried object, at every speed.
    internal readonly partial struct LabourPose
    {
        internal const float StepMetres=.864f;
        // Leave the arms, grip and tool on the work clock. A spare instance
        // channel carries the first loaded-walk key plus the distance phase.
        // See applyPose in HanTownPose.cginc. -1 is reserved for umbrellas.
        internal static float FurrowGait(float metres) =>
            -2f-Index(LabourCycle.CarryStep,0)-Mathf.Min(.9999f,Mathf.Repeat(metres/StepMetres,1f));
        readonly int gait, brace;
        internal static bool Travelling(LabourCycle job) => job is LabourCycle.ServeStep or LabourCycle.PushStep or LabourCycle.CarryStep;
        internal static LabourCycle Stationary(LabourCycle job) => job switch
        {
            LabourCycle.ServeStep=>LabourCycle.Serve,
            LabourCycle.PushStep=>LabourCycle.Push,
            LabourCycle.CarryStep=>LabourCycle.Carry,
            LabourCycle.ForgeHammer or LabourCycle.DressStone=>LabourCycle.Build,
            LabourCycle.PotStir=>LabourCycle.Cook,
            _=>job
        };

        // Keep attached implements on small palms. Match the bind-height
        // transition in HanTownPose.cginc, including adolescent proportions.
        internal static float HeightFor(int age)=>age switch {1=>.64f,2=>.84f,3=>.52f,_=>1};
        internal static float WidthFor(int age)=>age switch {1=>.70f,2=>.86f,3=>.62f,_=>1};
        internal static float HeadScaleFor(int age)=>age switch {1=>.82f,2=>.92f,3=>.76f,_=>1};
        internal static Vector3 FitAge(Vector3 point,int age)
        {
            if(age==0)return point;
            float head=HeadScaleFor(age);
            const float neck=1.42f;
            float span=Mathf.SmoothStep(WidthFor(age),head,Mathf.InverseLerp(neck-.06f,neck+.06f,point.y));
            point.y=Mathf.Min(point.y,neck)*HeightFor(age)+Mathf.Max(0,point.y-neck)*head;
            point.x*=span;point.z*=span;
            return point;
        }

        static class Gait
        {
            internal static readonly Matrix4x4[] legs=Build(false);
            internal static readonly Matrix4x4[] braced=Build(true);
            // Drop the hips and shift the centre of mass behind a heavy blow.
            // Unlike the walking table the braced pose keeps BOTH soles still.
            internal static Vector3 Weight(int amount) =>
                new Vector3(.019f,-.076f,-.056f)*(amount/(Frames-1f));
            internal static Vector3 Pelvis(float t)
            {
                float sway=Mathf.Sin(t*(2*Mathf.PI));
                return new Vector3(-.016f*sway,-.017f+.013f*sway*sway,0);
            }

            static Matrix4x4[] Build(bool bracing)
            {
                var table=new Matrix4x4[Frames*18];
                for(int frame=0;frame<Frames;frame++)
                {
                    float phase=frame/(float)Frames;
                    var offset=bracing?Weight(frame):Pelvis(phase);
                    void Leg(int first,Vector3 hip,Vector3 knee,Vector3 ankle)
                    {
                        // The stance sole moves back by exactly the distance
                        // travelled. Only the unloaded foot lifts and returns.
                        float u=Mathf.Repeat(phase+(first==0?0:.5f),1f);
                        float f=Mathf.Clamp01(2*u-1);
                        float lift=Mathf.Sin(Mathf.PI*f);
                        float z=StepMetres*(.25f-u+Mathf.SmoothStep(0,1,f));
                        var step=bracing?Vector3.zero:new Vector3(0,.092f*lift*lift,z);
                        var root=hip+offset;
                        var foot=ankle+step;
                        var delta=foot-root;
                        float d=delta.magnitude;
                        var unit=delta/d;
                        float upper=(knee-hip).sqrMagnitude,lower=(ankle-knee).sqrMagnitude;
                        float x=(d*d+upper-lower)/(2*d);
                        var hint=Vector3.ProjectOnPlane(Vector3.forward,unit).normalized;
                        var bend=root+unit*x+hint*Mathf.Sqrt(Mathf.Max(0,upper-x*x));
                        var thigh=Bone(hip,knee,root,bend);
                        var shin=Bone(knee,ankle,bend,foot);
                        var joint=Matrix4x4.Translate(bend-knee);
                        var sole=Matrix4x4.Translate(step);
                        for(int j=0;j<9;j++)
                            table[18*frame+first+j]=j<3?thigh:j==3?joint:j<7?shin:sole;
                    }
                    Leg(0,new(-.081f,.902f,.032f),new(-.129f,.488f,.167f),new(-.121f,.069f,.054f));
                    Leg(9,new(.116f,.89f,.027f),new(.142f,.466f,.146f),new(.111f,.069f,-.011f));
                }
                return table;
            }
        }
    }
}
