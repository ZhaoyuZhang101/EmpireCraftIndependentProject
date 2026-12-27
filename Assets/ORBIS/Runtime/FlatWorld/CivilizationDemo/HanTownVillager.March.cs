using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        bool marching,wallToMarch,walkingFile,gallopingFile;
        float marchClock,marchPhase,marchRate,marchBlend;
        int marchFirst;
        Vector4 marchKey;
        float marchFrom;

        // Army and siege views have their own pause clocks. Sample adjacent
        // rows of the original rig, not a stepped shader frame on level time.
        // A gait change keeps the foot phase, including cavalry walk/gallop.
        internal void SetMarch(float speed,float time)
        {
            if(properties==null)return;
            bool returning=HasWallPose;
            Vector4 prior=returning?lastWallSample:marchKey;
            EndLabour();
            // The last combatant owns the extended atlas until BOTH keys
            // are back in the ordinary walk clip. Dropping it earlier samples
            // unrelated rows during the transition from combat to marching.
            if(returning)
            {
                wallToMarch=true;
                IsClimbingWall=false;
                if(!lastImpact.Equals(Vector4.zero))properties.SetVector(impactId,Vector4.zero);
                lastImpact=default;
                lastWallSample=default;
            }
            float dt=marching && !returning && time>=marchClock?time-marchClock:0;
            speed=Mathf.Clamp(speed,0,2);
            bool moving=speed>(walkingFile?.066f:.145f);
            walkingFile=moving;
            gallopingFile=moving && GuardRole==TownGuardRole.Cavalry && speed>(gallopingFile?.97f:1.14f);
            var stride=assets.Clips[(int)(moving?Motion.Walk:Motion.Idle)];
            var gait=gallopingFile?assets.Clips[(int)Motion.Work]:stride;
            float rate=!moving?1:Mathf.Max(.12f,speed);
            rate/=stride.Duration;
            if(!marching) {marchPhase=walkPhase;marchBlend=1;}
            else if(moving || marchFirst==gait.First)
                marchPhase=Mathf.Repeat(marchPhase+dt*(marchRate+rate)*.5f,1);
            if(returning || marching && marchFirst!=gait.First)
            {
                marchFrom=prior.z<.5f?prior.x:prior.y;
                marchBlend=0;
            }
            marchBlend=Mathf.Min(1,marchBlend+dt*8);
            marchFirst=gait.First;
            marchClock=time;
            marchRate=rate;
            var key=TownCrowdResident.SampleClip(new Vector4(gait.First,gait.Count,0,marchPhase),true);
            if(marchBlend<1)key=new Vector4(marchFrom,key.z<.5f?key.x:key.y,Mathf.SmoothStep(0,1,marchBlend),0);
            if(wallToMarch && marchBlend>=1)ClearWallPose();
            else if(!returning && marching && key==marchKey)return;
            marching=true;
            marchKey=key;
            properties.SetVector(PoseId,key);
            body.SetPropertyBlock(properties);
        }
    }
}
