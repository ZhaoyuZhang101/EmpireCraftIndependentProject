using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        // Cross sections along the spine, with a deep girth, narrow flank,
        // sloped croup, tapering muzzle and continuous leg profiles. The
        // nineteen original guard rig tracks still drive the horse and tack.
        const int Horse=285,FrontLeg=286,Withers=298,Muzzle=299,Tail=300;
        void Destrier()
        {
            var hide=new Surface((shape,(int)culture%3) switch
            {
                (0,0) or (1,1)=>0xad6339,(0,1) or (2,2)=>0x624232,
                (1,2)=>0xab9376,(1,0)=>0x86513a,(2,0)=>0xc2b39f,_=>0x50403a
            },Felt);
            var mane=DarkBoot;
            int[] Spine(int[] prev,float z,float y,float w,float d)
            {
                int[] row=new int[16];
                for(int i=0;i<16;i++)
                {
                    float a=Tau*i/16f;
                    row[i]=KitPoint(new Vector3(w*Ease(Mathf.Sin(a),.08f),
                        y-d*Ease(Mathf.Cos(a),.14f),z),Horse,hide);
                }
                if(prev!=null)Join(prev,row);
                return row;
            }
            var ring=Spine(null,-.794f,1.241f,.122f,.137f);
            Close(ring,false);
            ring=Spine(ring,-.72f,1.189f,.237f,.231f);
            ring=Spine(ring,-.547f,1.144f,.287f,.314f);
            ring=Spine(ring,-.325f,1.134f,.264f,.287f);
            ring=Spine(ring,-.092f,1.109f,.254f,.294f);
            ring=Spine(ring,.184f,1.108f,.278f,.343f);
            ring=Spine(ring,.354f,1.156f,.256f,.329f);
            ring=Spine(ring,.501f,1.178f,.206f,.259f);
            ring=Spine(ring,.567f,1.223f,.134f,.168f);
            Close(ring,true);

            var neck=Hoop(14,Withers,hide,new Vector3(0,1.149f,.37f),.217f,.205f,null,Horse,.78f);
            neck=Hoop(14,Withers,hide,new Vector3(0,1.318f,.371f),.211f,.241f,neck,Horse,.34f);
            neck=Hoop(14,Withers,hide,new Vector3(0,1.483f,.428f),.152f,.215f,neck);
            neck=Hoop(14,Withers,hide,new Vector3(0,1.625f,.522f),.118f,.161f,neck);
            neck=Hoop(14,Withers,hide,new Vector3(0,1.746f,.568f),.087f,.114f,neck,Muzzle,.37f);
            Close(neck,true);
            var head=Hoop(12,Muzzle,hide,new Vector3(0,1.416f,.869f),.074f,.116f);
            Close(head,false);
            head=Hoop(12,Muzzle,hide,new Vector3(0,1.458f,.857f),.088f,.142f,head);
            head=Hoop(12,Muzzle,hide,new Vector3(0,1.51f,.777f),.086f,.178f,head);
            head=Hoop(12,Muzzle,hide,new Vector3(0,1.588f,.686f),.132f,.186f,head);
            head=Hoop(12,Muzzle,hide,new Vector3(0,1.669f,.652f),.129f,.159f,head);
            head=Hoop(12,Muzzle,hide,new Vector3(0,1.753f,.627f),.104f,.118f,head);
            head=Hoop(12,Muzzle,hide,new Vector3(0,1.786f,.605f),.061f,.072f,head);
            Close(head,true);
            Cuff(Muzzle,mane,new Vector3(0,1.44f,.878f),.092f,.131f,.043f,1,12);
            for(int i=-1;i<=1;i+=2)
            {
                Vector3 Face(float x,float y,float z)=>new(i*x,y,z);
                Rod(Muzzle,hide,Face(.062f,1.735f,.587f),Face(.096f,1.893f,.619f),.046f,.005f,7);
                Rod(Muzzle,mane,Face(.064f,1.776f,.621f),Face(.094f,1.877f,.627f),.021f,.003f);
                Rod(Muzzle,Black,Face(.102f,1.657f,.735f),Face(.132f,1.661f,.751f),.023f,.013f,9);
                Rod(Muzzle,Linen,Face(.126f,1.665f,.748f),Face(.134f,1.669f,.752f),.005f);
                Rod(Muzzle,mane,Face(.061f,1.48f,.949f),Face(.068f,1.483f,.965f),.015f);
                RibbonStrip(Muzzle,Strap,Vector3.forward*.016f,
                    Face(.074f,1.764f,.597f),Face(.141f,1.653f,.658f),Face(.14f,1.59f,.704f),
                    Face(.102f,1.503f,.865f),Face(.086f,1.457f,.909f));
                var bit=Face(.094f,1.481f,.88f);
                Rod(Muzzle,Brass,bit,bit+Vector3.right*(i*.027f),.026f,.025f,9);
                var guide=Face(.215f,1.392f,.599f);
                Rod(Horse,Strap,bit,guide,.009f);
                Rod(Horse,Strap,guide,Face(.156f,1.598f,.172f),.009f);
                if(heavy)
                {
                    RibbonStrip(Muzzle,panels,Vector3.right*(.046f*i),
                        Face(.038f,1.758f,.743f),Face(.037f,1.676f,.83f),
                        Face(.029f,1.568f,.907f),Face(.013f,1.496f,.998f));
                    RibbonStrip(Withers,panels.Finish(Lames),Vector3.forward*.136f,
                        Face(.086f,1.714f,.535f),Face(.174f,1.516f,.44f),
                        Face(.229f,1.314f,.399f),Face(.243f,1.203f,.393f));
                }
            }
            for(int k=0;k<8;k++)
            {
                float t=k/7f;
                var p=new Vector3(0,1.386f+.377f*t,.204f+.31f*t);
                Rod(Withers,mane,p,p+new Vector3(.023f,.064f,-.112f),.061f,.014f,7);
            }
            var tail=Hoop(9,Tail,mane,new Vector3(0,.516f,-.948f),.039f,.039f);
            Close(tail,false);
            tail=Hoop(9,Tail,mane,new Vector3(0,.737f,-.906f),.075f,.078f,tail);
            tail=Hoop(9,Tail,mane,new Vector3(0,1.079f,-.84f),.089f,.08f,tail);
            Hoop(9,Tail,mane,new Vector3(0,1.33f,-.703f),.05f,.058f,tail);
            for(int leg=0;leg<4;leg++)HorseLeg(leg,hide);
            HorseTack();
        }

        void HorseLeg(int leg,Surface hide)
        {
            int control=FrontLeg+leg*3;
            bool fore=leg<2;
            float x=(leg%2==0?-1:1)*(fore?.185f:.198f);
            int[] section=null;
            void Ring(float y,float z,float w,float d,int segment,float mix=0)
            {
                var colour=y<.145f?DarkBoot:y<.26f && shape==1?Linen:hide;
                section=Hoop(10,control+segment,colour,new Vector3(x,y,z),w,d,section,
                    control+Mathf.Max(0,segment-1),mix,.085f);
            }
            Ring(.013f,fore?.417f:-.395f,.069f,.099f,2);
            Close(section,false);
            Ring(.058f,fore?.408f:-.404f,.069f,.094f,2);
            Ring(.11f,fore?.391f:-.433f,.054f,.068f,2);
            if(fore)
            {
                Ring(.19f,.324f,.046f,.054f,2,.31f);Ring(.24f,.328f,.043f,.046f,1);
                Ring(.452f,.322f,.041f,.044f,1);Ring(.597f,.338f,.05f,.056f,1,.22f);
                Ring(.669f,.332f,.061f,.073f,1,.64f);Ring(.793f,.346f,.064f,.078f,0);
                Ring(.997f,.359f,.096f,.121f,0);Ring(1.154f,.325f,.087f,.156f,0);
            }
            else
            {
                Ring(.196f,-.461f,.046f,.053f,2);
                Ring(.359f,-.507f,.047f,.054f,2,.12f);Ring(.439f,-.528f,.064f,.072f,2,.6f);
                Ring(.531f,-.454f,.059f,.077f,1);Ring(.697f,-.308f,.071f,.091f,1,.18f);
                Ring(.775f,-.267f,.087f,.136f,1,.58f);Ring(.938f,-.419f,.111f,.18f,0);
                Ring(1.144f,-.523f,.115f,.207f,0);
            }
            Close(section,true);
        }
        void HorseTack()
        {
            Case(Horse,Hide,new Vector3(0,1.399f,-.119f),new Vector3(.395f,.128f,.53f));
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 At(float x,float y,float z)=>new(side*x,y,z);
                var clothColour=early?Buff:coat;
                for(int i=0;i<8;i++)
                {
                    float a=-.618f+i*.113f,b=a+.113f;
                    float hem=1.05f-.056f*(i%2);
                    float Width(float at)=>Mathf.Lerp(.333f,.266f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.251f,-.073f,at)));
                    var low=At(Width(a),hem,a);var far=At(Width(b),hem,b);
                    float w= i<4?.289f:.231f;
                    Patch(Horse,clothColour,At(w,1.362f,a),At(w,1.362f,b),far,low);
                    Patch(Horse,clothColour,At(.151f,1.43f,a),At(.151f,1.43f,b),At(w,1.362f,b),At(w,1.362f,a));
                    Patch(Horse,trim,low,far,far-Vector3.up*.026f,low-Vector3.up*.026f);
                    if(heavy)
                        Patch(Horse,panels.Finish(Lames),At(Width(a)-.02f,1.34f,a),At(Width(b)-.02f,1.34f,b),
                            far+new Vector3(.014f*side,.056f,0),low+new Vector3(.014f*side,.056f,0));
                }
                RibbonStrip(Horse,Buff,Vector3.up*.018f,At(.313f,1.285f,-.603f),
                    At(.313f,1.285f,-.312f),At(.257f,1.285f,-.035f),At(.257f,1.285f,.201f));
                if(!early)
                {
                    Pouch(Horse,At(.333f,1.232f,-.392f),.238f,.182f,Hide,90*side);
                    Rod(Horse,backing,At(.314f,1.349f,-.562f),At(.314f,1.349f,-.272f),.062f,0,10);
                    for(int k=0;k<2;k++)
                        Rod(Horse,Strap,At(.314f,1.349f,-.509f+.152f*k),At(.314f,1.349f,-.481f+.152f*k),.067f);
                }
                RibbonStrip(Horse,Strap,Vector3.forward*.032f,At(.209f,1.418f,-.016f),
                    At(.334f,1.164f,.035f),At(.389f,.815f,.014f));
                Rod(Horse,Brass,At(.275f,.803f,.021f),At(.407f,.803f,.021f),.014f);
                Rod(Horse,Brass,At(.382f,.824f,.021f),At(.332f,.94f,.021f),.011f);
            }
        }
    }
}
