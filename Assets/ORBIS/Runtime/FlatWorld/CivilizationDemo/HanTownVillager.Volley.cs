using UnityEngine;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        static readonly int gripId=Shader.PropertyToID("_HanGunGrip");
        static readonly int leftUpperId=Shader.PropertyToID("_HanLeftShoulder");
        static readonly int leftLowerId=Shader.PropertyToID("_HanLeftElbow");
        static readonly int rightUpperId=Shader.PropertyToID("_HanRightShoulder");
        static readonly int rightLowerId=Shader.PropertyToID("_HanRightElbow");
        static readonly int limbId=Shader.PropertyToID("_HanBowLimb");
        static readonly int mountId=Shader.PropertyToID("_HanWeaponSocket");
        Unit carried;
        bool integrated;
        Vector3 lastTrigger, lastSupport;

        void ChangeArms(Unit unit,bool empty)
        {
            appliedDrop=-1;
            FiringDrop=0;
            integrated=!empty && ResidentPattern.UsesTwoHands(unit);
            carried=unit;
            properties.SetVector(gripId,Vector4.zero);
            if(integrated)ReadyPose(0,0);
            else body.SetPropertyBlock(properties);
        }

        internal void ReadyPose(float aim,float kick)
        {
            if(!integrated)return;
            var a=ResidentPattern.Stock;
            var u=ResidentPattern.Axis;
            var draw=ResidentPattern.Draw;
            var limb=ResidentPattern.BowHold;
            Vector3 trigger,support;
            if(carried is Unit.SimpleBowman or Unit.CompositeArcher)
            {
                var release=new Vector3(.098f,1.449f,.099f);
                trigger=Vector3.Lerp(draw,release,aim);
                trigger+=Vector3.forward*(.204f*kick);
                support=Vector3.Lerp(limb,new Vector3(-.047f,1.433f,.514f),aim);
                var tangent=(support+Vector3.up*.048f-trigger).normalized;
                var rotation=Quaternion.FromToRotation(limb+Vector3.up*.048f-draw,tangent);
                properties.SetMatrix(limbId,Matrix4x4.Translate(support-limb));
                properties.SetMatrix(mountId,Matrix4x4.TRS(trigger,rotation,Vector3.one)*Matrix4x4.Translate(-draw));
            }
            else
            {
                var forward=Vector3.Slerp(u,new Vector3(-.114f,.023f,1).normalized,aim);
                trigger=Vector3.Lerp(a,new Vector3(.118f,1.332f,.217f),aim)-forward*(kick*.056f);
                support=trigger+forward*ResidentPattern.ForeLength(carried);
                var rotation=Quaternion.LookRotation(forward)*Quaternion.Inverse(Quaternion.LookRotation(u));
                properties.SetMatrix(mountId,Matrix4x4.TRS(trigger,rotation,Vector3.one)*Matrix4x4.Translate(-a));
            }
            GripFieldWeapon(trigger,support);
        }

        float appliedDrop=-1;
        internal float FiringDrop { get; private set; }

        internal void SetFiringStance(bool low,float seconds) =>
            FiringDrop=Mathf.MoveTowards(FiringDrop,low?.24f:0,Mathf.Max(0,seconds)*1.25f);

        // Solve both arms in the fitted character's bind space. The shoulder,
        // sling and trigger remain aligned through loading and recoil. Reuse
        // the last solution while a file is holding the same drill.
        internal void GripFieldWeapon(Vector3 trigger,Vector3 support)
        {
            if(lastTrigger==trigger && lastSupport==support && appliedDrop==FiringDrop)return;
            lastTrigger=trigger;lastSupport=support;appliedDrop=FiringDrop;
            properties.SetVector(gripId,new Vector4(integrated?2:1,FiringDrop,0,0));
            PlaceArm(WatchShoulder,WatchElbow,WatchPalm,trigger,1,rightUpperId,rightLowerId);
            PlaceArm(new Vector3(-.146f,1.382f,-.014f),new Vector3(-.18f,1.088f,-.012f),
                new Vector3(-.212f,.771f,.014f),support,-1,leftUpperId,leftLowerId);
            body.SetPropertyBlock(properties);

            void PlaceArm(Vector3 a,Vector3 b,Vector3 c,Vector3 end,int side,int shoulder,int elbow)
            {
                a=assets.FitSocket(a,AppearanceIndex);
                b=assets.FitSocket(b,AppearanceIndex);
                c=assets.FitSocket(c,AppearanceIndex);
                float first=(b-a).magnitude,second=(c-b).magnitude;
                Vector3 forward=(end-a).normalized;
                float reach=Mathf.Clamp((end-a).magnitude,Mathf.Abs(first-second)+.001f,first+second-.001f);
                float offset=(first*first-second*second+reach*reach)/(2*reach);
                Vector3 down=Vector3.ProjectOnPlane(new Vector3(side*.26f,-1,-.24f),forward).normalized;
                Vector3 bend=a+forward*offset+down*Mathf.Sqrt(Mathf.Max(0,first*first-offset*offset));
                properties.SetMatrix(shoulder,WatchArm(a,b,a,bend));
                properties.SetMatrix(elbow,WatchArm(b,c,bend,a+forward*reach));
            }
        }

        // The hand-work clip bends the crew over the field chest. Using the same
        // pose block keeps the outline, local lighting and posed shadow together.
        internal void SetArtilleryCue(float progress)
        {
            if (GuardRole != TownGuardRole.Artillery) return;
            float at = 68 + Mathf.Clamp01(progress) * 29;
            int a = Mathf.FloorToInt(at);
            properties.SetVector(PoseId, new Vector4(a, Mathf.Min(a + 1, 97), at - a, 0));
            body.SetPropertyBlock(properties);
        }
    }
}
