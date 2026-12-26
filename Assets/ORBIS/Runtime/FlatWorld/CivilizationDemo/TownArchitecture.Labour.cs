using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Mesh[] implements=new Mesh[LabourPose.Count/LabourPose.Frames+1];
        internal static GameObject HeldImplement(Transform parent,Mesh mesh) => Instance(parent,"工器",mesh);

        // Tool origins are the grips on the authored civilian skeleton.
        internal static Mesh LabourTool(LabourCycle work)
        {
            work=LabourPose.Stationary(work);
            if(work is LabourCycle.None or LabourCycle.Hoist or LabourCycle.Sort or LabourCycle.Converse
                or LabourCycle.SitRest or LabourCycle.SitKeys or LabourCycle.Wash or LabourCycle.Knead
                or LabourCycle.TakePulse or LabourCycle.SitPulse or LabourCycle.OpenDrawer or LabourCycle.BeatWeft
                or LabourCycle.Push or LabourCycle.Rest or LabourCycle.SetShot or LabourCycle.Rebound or LabourCycle.Survey)return null;
            int id=(int)work;
            if(implements[id])return implements[id];
            var f=new Form(false);
            const uint wood=0x935627,tie=0x603b29,oak=0x643824,reed=0xcf9851,rope=0xe8c486;
            const uint steel=0x68747b,bright=0xc7d0cc,blue=0x246879,cloth=0x518686;
            void Box(float x,float y,float z,float w,float h,float d,uint c) => f.Box(x,y,z,w,h,d,c);
            void Stem(Vector3 a,Vector3 b,float w,uint col) => f.Beam(a,b,w,w,col);
            switch(work)
            {
                case LabourCycle.Fodder:
                    for(int i=-3;i<=3;i++)
                    {
                        float x=i*.029f;
                        Stem(P(x,-.014f,-.105f),P(x*1.65f,.079f+(i&1)*.027f,.24f+i*.018f),.041f,(i&1)==0?reed:rope);
                    }
                    Box(0,.006f,.037f,.246f,.062f,.034f,tie);
                    break;
                case LabourCycle.Water:
                    f.Round(0,-.273f,0,.141f,.14f,.24f,1.17f,wood,10);
                    f.Round(0,-.048f,0,.137f,.134f,.021f,1,0x4c98a2,10);
                    for(int n=0;n<2;n++)
                        f.Round(0,-.258f+n*.166f,0,.149f+n*.011f,.149f+n*.011f,.031f,1,steel,10);
                    for(int side=-1;side<=1;side+=2) Stem(P(side*.156f,-.081f,0),P(side*.14f,.024f,0),.032f,tie);
                    Stem(P(-.142f,.024f,0),P(.142f,.024f,0),.035f,oak);
                    break;
                case LabourCycle.Till:
                    Stem(P(0,0,-.325f),P(0,0,1.019f),.049f,wood);
                    Box(0,-.142f,.98f,.224f,.161f,.055f,steel);
                    Box(0,-.167f,.98f,.23f,.035f,.065f,bright);
                    break;
                case LabourCycle.Pick:
                case LabourCycle.Sow:
                    f.Round(0,-.269f,0,.122f,.145f,.216f,1.15f,reed,10);
                    for(int i=0;i<3;i++) f.Round(0,-.272f+.095f*i,0,.128f+i*.009f,.15f+i*.01f,.025f,1,tie,10);
                    for(int i=0;i<5;i++) f.Round(.073f*Mathf.Cos(i*1.257f),-.065f,.09f*Mathf.Sin(i*1.257f),
                        .046f,.048f,.062f,.69f,work==LabourCycle.Sow?rope:(i&1)==0?0xb74626u:0xe9ab3bu,6);
                    for(int i=-1;i<=1;i+=2)Stem(P(0,.03f,0),P(0,-.07f,.137f*i),.027f,rope);
                    break;
                case LabourCycle.Reap:
                    Box(0,-.017f,.05f,.046f,.048f,.32f,wood);
                    for(int i=0;i<6;i++)
                    {
                        float t=i*.43f;
                        Stem(P(.13f*Mathf.Cos(t)-.13f,0,.211f+.18f*Mathf.Sin(t)),
                            P(.13f*Mathf.Cos(t+.43f)-.13f,0,.211f+.18f*Mathf.Sin(t+.43f)),.044f-i*.004f,bright);
                    }
                    break;
                case LabourCycle.Fell:
                    Stem(P(0,0,-.287f),P(0,0,.546f),.054f,wood);
                    Box(0,-.125f,.472f,.071f,.19f,.106f,steel);
                    Box(0,-.141f,.476f,.032f,.047f,.139f,bright);
                    Box(0,-.039f,.39f,.076f,.078f,.041f,tie);
                    break;
                case LabourCycle.Quarry:
                    Stem(P(0,0,-.302f),P(0,0,1.02f),.055f,wood);
                    for(int i=-1;i<=1;i+=2)
                    {
                        Stem(P(0,0,.911f),P(i*.19f,0,.95f),.082f,steel);
                        Stem(P(i*.19f,0,.95f),P(i*.247f,-.03f,1.016f),.047f,bright);
                    }
                    break;
                case LabourCycle.Pan:
                    f.Round(0,-.087f,0,.157f,.144f,.095f,1.433f,steel,12);
                    f.Round(0,.006f,0,.19f,.184f,.015f,1,0x433934,12);
                    for(int i=1;i<=7;i++) f.Round(.153f*Mathf.Cos(i*2.42f),.017f,.122f*Mathf.Sin(i*2.66f),
                        .025f,.021f,.017f,.42f,i%3==1?0xefbd55u:0x9a8876u,5);
                    break;
                case LabourCycle.Net:
                    Stem(P(0,0,-.31f),P(0,0,.36f),.041f,reed);
                    Stem(P(0,0,.36f),P(-.151f,0,1.145f),.041f,reed);
                    Vector3 bag=new(-.155f,-.49f,1.423f);
                    for(int i=0;i<12;i++)
                    {
                        Vector3 Rim(int n)=>new(-.158f+.368f*Mathf.Cos(n*.523599f),0,1.449f+.368f*Mathf.Sin(n*.523599f));
                        Stem(Rim(i),Rim(i+1),.023f,oak);
                        Stem(Rim(i),bag,.011f,cloth);
                        for(int j=1;j<=3;j++)
                            Stem(Vector3.Lerp(Rim(i),bag,j*.24f),Vector3.Lerp(Rim(i+1),bag,j*.24f),.009f,rope);
                    }
                    break;
                case LabourCycle.Row:
                    Stem(P(-.47f,.314f,-.019f),P(1.459f,-.974f,.058f),.057f,reed);
                    f.Beam(P(1.093f,-.785f,.04f),P(1.64f,-1.09f,.057f),.181f,.046f,wood);
                    break;
                case LabourCycle.Build:
                    Stem(P(0,0,-.115f),P(0,0,.39f),.044f,wood);
                    Box(0,-.111f,.348f,.112f,.221f,.108f,oak);
                    Box(0,-.077f,.347f,.119f,.146f,.113f,steel);
                    break;
                case LabourCycle.Inspect:
                    Box(0,-.031f,.044f,.16f,.32f,.027f,blue);
                    Box(0,-.024f,.025f,.146f,.305f,.022f,rope);
                    for(int n=0;n<3;n++)Box(0,.018f+n*.057f,.007f,.122f,.016f,.01f,tie);
                    break;
                case LabourCycle.SitMeal:
                    Stem(P(0,0,-.084f),P(0,0,.112f),.019f,wood);
                    f.Round(0,-.011f,.125f,.038f,.057f,.019f,1.13f,bright,7);
                    break;
                case LabourCycle.SitWrite:
                    Stem(P(0,-.112f,0),P(0,.132f,0),.023f,wood);
                    Stem(P(0,-.134f,0),P(0,-.103f,0),.021f,tie);
                    break;
                case LabourCycle.Plane:
                    Box(0,-.102f,.017f,.139f,.077f,.347f,oak);
                    Box(0,-.043f,.021f,.124f,.039f,.154f,wood);
                    Stem(P(-.221f,0,0),P(.221f,0,0),.036f,wood);
                    Stem(P(0,-.085f,.071f),P(0,.051f,-.043f),.064f,steel);
                    Box(0,.031f,-.039f,.103f,.029f,.043f,bright);
                    break;
                case LabourCycle.Cook:
                    Stem(P(0,0,-.102f),P(0,0,.287f),.027f,oak);
                    f.Round(0,-.029f,.308f,.083f,.1f,.061f,1.18f,steel,8);
                    break;
                case LabourCycle.Serve:
                    Box(0,.006f,.017f,.49f,.041f,.316f,wood);
                    for(int i=-1;i<=1;i+=2)
                    {
                        f.Round(i*.12f,.049f,.014f,.084f,.082f,.081f,1.14f,bright,8);
                        f.Round(i*.12f,.129f,.014f,.077f,.074f,.019f,.93f,reed,8);
                    }
                    break;
                case LabourCycle.Conduct:
                    Stem(P(0,0,-.037f),P(0,0,.111f),.031f,oak);
                    Stem(P(0,0,.111f),P(0,0,.372f),.014f,bright);break;
                case LabourCycle.Teach:
                    Stem(P(0,0,-.044f),P(0,0,.379f),.026f,reed);
                    Stem(P(0,0,.364f),P(0,0,.41f),.034f,bright);
                    break;
                case LabourCycle.Press:
                    f.Round(0,-.239f,0,.058f,.056f,.381f,.73f,oak,8);
                    f.Round(0,-.288f,0,.074f,.074f,.117f,1,wood,8);
                    break;
                case LabourCycle.Carry:
                    Box(0,-.146f,0,.45f,.329f,.343f,wood);
                    for(int i=-1;i<=1;i+=2)Box(i*.13f,-.155f,0,.035f,.347f,.36f,tie);
                    Box(0,-.13f,.177f,.175f,.11f,.016f,rope);
                    break;
                case LabourCycle.Pour:
                    f.Round(0,-.27f,0,.19f,.158f,.443f,1.02f,rope,9);
                    f.Round(0,.173f,0,.197f,.16f,.104f,.47f,reed,9);
                    f.Round(0,.261f,0,.104f,.08f,.04f,1,tie,9);
                    break;
                case LabourCycle.SitRead:
                case LabourCycle.Read:
                    Box(0,-.042f,0,.288f,.034f,.205f,blue);
                    for(int i=-1;i<=1;i+=2)
                    {
                        Box(i*.072f,-.006f,0,.131f,.028f,.188f,0xf1dfb6);
                        for(int n=0;n<4;n++) Box(i*.072f,.023f,n*.036f-.06f,.103f,.005f,.008f,tie);
                    }
                    break;
                case LabourCycle.Track:
                    Box(0,-.033f,0,.182f,.067f,.097f,tie);
                    Box(0,.034f,0,.122f,.011f,.056f,reed);
                    break;
            }
            return implements[id]=f.Finish("Tools · "+work);
        }
    }
}
