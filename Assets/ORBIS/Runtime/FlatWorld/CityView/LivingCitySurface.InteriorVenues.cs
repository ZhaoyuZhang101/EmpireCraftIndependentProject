using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        Chore VenueTask(int i)
        {
            switch (interiorUse)
            {
                case CityInteriorUse.Concert:
                    if(i==0)return new(-.171f,1.006f,0,LabourCycle.Conduct,"乐池 · 挥拍指挥",.342f);
                    if(i==1)return new(-2.469f,1.759f,0,LabourCycle.SitKeys,"舞台 · 钢琴伴奏",.342f);
                    if(i==2)return new(2.258f,2.161f,180,LabourCycle.Converse,"舞台 · 独唱",.342f);
                    int seat=i-3;
                    return new((seat%2==0 ? -1 : 1)*(1+seat%4/2)*1.028f,-.663f-1.15f*(seat/4),0,
                        LabourCycle.SitRest,"观众席 · 聆听演出");
                case CityInteriorUse.Athletics:
                    if(i==0)return CourtPlayer(0);
                    if(i==1)return CourtPlayer(1);
                    if(i==2)return new(-2.84f,1.27f,110,LabourCycle.Converse,"场边 · 指导训练",.026f);
                    return new(3.937f,-1.414f+(i-3)*1.439f,-90,LabourCycle.SitRest,"替补席 · 等待轮换");
                default:
                    if(i==0)return new(-2.11f,-2.358f,0,LabourCycle.Teach,"沙盘 · 讲解城市方位");
                    if(i==4)return new(3.045f,-2.223f,0,LabourCycle.SitRead,"休息区 · 翻阅导览册");
                    return new((i-2)*2.581f,2.322f,0,LabourCycle.Survey,"观景窗 · 远眺天际线");
            }
        }

        static Chore CourtPlayer(int i) => i==0 ?
            new(0,-1.65f,0,LabourCycle.SetShot,"训练场 · 定点投篮",.026f) :
            new(1.388f,2.31f,-90,LabourCycle.Rebound,"训练场 · 接球回传",.026f);

        // Follow the actual interpolated Han wrist locations. The release,
        // catch and return use the same phase and offset as the rendered skin,
        // including when pausing and stepping time.
        static Vector3 CourtGrip(int index,float phase)
        {
            var role=CourtPlayer(index);
            var clip=role.Job;
            var clock=phase*LabourPose.Period(clip)+index*PerformerOffset;
            LabourPose.Grip(clip,LabourPose.Playback(clip,clock),out var hands,out _);
            return role.Target+Quaternion.Euler(0,role.Yaw,0)*hands;
        }

        internal static Vector3 CourtPass(float u)
        {
            const float release=.293f,net=.478f,bounce=.63f,catchAt=.747f,send=.812f,back=.997f;
            var ring=new Vector3(0,2.288f,2.391f);
            var floor=new Vector3(.196f,.153f,2.369f);
            if(u<release || u>=back)return CourtGrip(0,u);
            if(u<net)
            {
                float t=(u-release)/(net-release);
                return Vector3.Lerp(CourtGrip(0,release),ring,t)+Vector3.up*(2.416f*t*(1-t));
            }
            if(u<bounce)
            {
                float t=(u-net)/(bounce-net);
                return Vector3.Lerp(ring,floor,t*(.644f+.356f*t));
            }
            if(u<catchAt)
            {
                float t=(u-bounce)/(catchAt-bounce);
                return Vector3.Lerp(floor,CourtGrip(1,catchAt),t)+Vector3.up*(.839f*t*(1-t));
            }
            if(u<send)return CourtGrip(1,u);
            float a=(u-send)/(back-send);
            return Vector3.Lerp(CourtGrip(1,send),CourtGrip(0,back),a)+Vector3.up*(1.258f*a*(1-a));
        }

        void DrawVenueMotion(bool active,float t)
        {
            if(interiorUse==CityInteriorUse.Athletics)
            {
                if(active && OnTask(0,LabourCycle.SetShot) && OnTask(1,LabourCycle.Rebound))
                {
                    float phase=Mathf.Repeat(t/LabourPose.Period(LabourCycle.SetShot),1);
                    Put(Piece.CourtBall,CourtPass(phase),Quaternion.Euler(phase*1080f,0,0),Vector3.one);
                }
                else Put(Piece.CourtBall,-3.199f,.153f,-2.226f);
                return;
            }
            if(interiorUse==CityInteriorUse.Concert)
            {
                for(int j=-1;j<=1;j++)
                {
                    var at=new Vector3(j*2.642f,2.459f,3.084f);
                    float pan=active?9*Mathf.Sin(t*.964f+j):0;
                    var target=new Vector3(j*2.283f,1.362f,j==0?1:1.652f);
                    var turn=Quaternion.LookRotation(target-at)*Quaternion.Euler(0,pan,0);
                    Put(active?Piece.StageLamp:Piece.DarkLamp,at,turn,Vector3.one);
                    if(active)
                    {
                        AddLantern(bay.MultiplyPoint3x4(at+turn*Vector3.forward*1.739f),2.653f);
                        InteriorLights++;
                    }
                }
                float pulse=(t+PerformerOffset)*2*Mathf.PI/LabourPose.Period(LabourCycle.SitKeys);
                for(int i=7;i<=14;i++)
                {
                    // The pianist's left and right hands play different beats.
                    float beat=i<10?Mathf.Sin(pulse*4):Mathf.Cos(pulse*5);
                    float depth=active && staffCount>1 ? .023f*Mathf.Clamp01(.4f-beat*1.419f-.2f*Mathf.Abs(i-10)):0;
                    Put(Piece.PianoKey,-3.207f+i*.074f,1.136f-depth,2.253f);
                }
                return;
            }
            for(int j=-1;j<=1;j++)
            {
                float angle=(t+(j+2)*PerformerOffset)*2*Mathf.PI/LabourPose.Period(LabourCycle.Survey);
                bool usingScope=active && staffCount>j+2;
                float pan=usingScope ? 7.38f*Mathf.Sin(angle):0;
                Put(Piece.Binocular,new Vector3(j*2.581f,1.464f,2.687f),Quaternion.Euler(0,pan,0),Vector3.one);
            }
        }
    }
}
