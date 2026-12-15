using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        static Vector3 SchoolPalm(float phase,int age,Vector3 scale)
        {
            const LabourCycle clip=LabourCycle.SetShot;
            LabourPose.Grip(clip,LabourPose.Playback(clip,phase*LabourPose.Period(clip)),out var p,out _);
            p=LabourPose.FitAge(p,age);
            return new Vector3(3.537f+p.x/scale.x,.026f+p.y,-1.845f+p.z/scale.z);
        }

        // A pupil and an adult have different reach. Sample their actual two
        // hands at release and return, allowing a non-square cadastral bay.
        internal static Vector3 SchoolShot(float u,int age,Vector3 scale)
        {
            const float release=.293f,net=.536f,bounce=.683f,receive=.976f;
            if(u<release || u>=receive)return SchoolPalm(u,age,scale);
            var hoop=new Vector3(3.537f,2.123f,2.496f);
            var floor=new Vector3(3.489f,.154f,2.388f);
            if(u<net)
            {
                float t=(u-release)/(net-release);
                return Vector3.Lerp(SchoolPalm(release,age,scale),hoop,t)+Vector3.up*(2.706f*t*(1-t));
            }
            if(u<bounce)
            {
                float t=(u-net)/(bounce-net);
                return Vector3.Lerp(hoop,floor,t*(.619f+.381f*t));
            }
            float a=(u-bounce)/(receive-bounce);
            return Vector3.Lerp(floor,SchoolPalm(receive,age,scale),a)+Vector3.up*(2.862f*a*(1-a));
        }

        void Mark(Piece material,float x,float y,float z,float width,float height,float depth)=>
            Put(material,new Vector3(x,y,z),Quaternion.identity,new Vector3(width,height,depth));

        void StudyMotion(float t)
        {
            if(interiorUse==CityInteriorUse.School)
            {
                if(OnTask(3,LabourCycle.SetShot))
                {
                    float u=Mathf.Repeat((t+3*PerformerOffset)/LabourPose.Period(LabourCycle.SetShot),1);
                    var point=SchoolShot(u,staff[3].Person.AgeClass,RoomScale);
                    Put(Piece.CourtBall,point,Quaternion.Euler(930*u,0,0),Vector3.one);
                }
                else Put(Piece.CourtBall,4.412f,.154f,2.621f);

                // Leave the chalk on the board when the teacher turns to
                // the class, then wipe the old lesson before the next one.
                for(int line=0;line<3;line++)
                {
                    float start=.025f+.15f*line;
                    float q=Ease(start,start+.133f,SchoolRun)-Ease(.961f,.999f,SchoolRun);
                    if(q<.01f)continue;
                    float w=(1.279f-.189f*line)*q;
                    Mark(Piece.Chalk,-2.278f+w*.5f,1.772f-.264f*line,3.521f,w,.031f,.021f);
                    if(q>.517f)Mark(Piece.Chalk,-1.982f,1.688f-.264f*line,3.519f,.032f,.178f,.019f);
                }
            }
            else Put(Piece.Paper,-.922f,.923f,1.566f);
            for(int i=1;i<staffCount;i++)
            {
                if(!OnTask(i,LabourCycle.SitWrite))continue;
                float progress=Mathf.Repeat(t*.179f+i*.373f,1);
                float x=staff[i].At.x+.115f,z=staff[i].At.z+.841f;
                for(int k=0;k<3;k++)
                {
                    float w=.341f*Mathf.Clamp01(progress*3-k);
                    if(w>.01f)Mark(Piece.Ink,x-.17f+w*.5f,.776f,z+.079f-.079f*k,w,.009f,.026f);
                }
            }
        }

        void OfficeMotion(float t)
        {
            for(int i=2;i<staffCount;i++)
            {
                if(!OnTask(i,LabourCycle.SitKeys))continue;
                float x=staff[i].At.x-.164f,z=staff[i].At.z+.917f;
                float run=Mathf.Repeat(t*.231f+i*.257f,1);
                for(int k=0;k<3;k++)
                {
                    float width=.437f*Mathf.Clamp01(3*run-k);
                    if(width<.01f)continue;
                    Mark(Piece.Ink,x-.217f+width*.5f,1.236f-.087f*k,z,width,.027f,.015f);
                }
                if(Mathf.Repeat(t*1.6f,1)>.5f)
                    Mark(Piece.ScreenRow,x-.217f+.437f*Mathf.Repeat(run*3,1),
                        1.223f-.087f*Mathf.Floor(3*run),z-.017f,.022f,.052f,.017f);
            }
        }

        void WardMonitors(float seconds)
        {
            for(int unit=0;unit<2;unit++)
            {
                if(!OnTask(unit+1,LabourCycle.Rest))continue;
                if(unit==1 && roomLevel==1 && staffCount>=5 &&
                    (MedicalRun<CityInteriorMotion.Emergency.Admitted || MedicalRun>=.712f))continue;
                if(unit==0)
                {
                    var feet=staff[1].At;
                    float breath=.98f+.021f*Mathf.Sin(seconds*1.38f);
                    Put(Piece.Quilt,new Vector3(feet.x,.713f,feet.z+.497f/RoomScale.z),
                        Quaternion.identity,new Vector3(.629f,breath,.789f/RoomScale.z));
                }
                float x=unit==0?-3.251f:2.766f;
                float phase=Mathf.Repeat(seconds*(unit==0?.938f:1.074f)+unit*.317f,1);
                // Sample the trace at a fixed spatial pitch. Join adjacent
                // heights so a narrow QRS spike cannot blink out while moving.
                float previous=CityInteriorMotion.Emergency.Trace(phase);
                const int samples=20;
                for(int j=1;j<=samples;j++)
                {
                    float p=(float)j/samples;
                    float next=CityInteriorMotion.Emergency.Trace(Mathf.Repeat(phase-p,1));
                    Mark(Piece.ScreenRow,x-.4935f+p*.94f,1.55f+Mathf.Min(previous,next),3.568f,
                        .048f,.033f+Mathf.Abs(next-previous),.018f);
                    previous=next;
                }
            }
        }
    }
}
