using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        void ArmAndLegGuards()
        {
            bool mailed=heavy||troop is Unit.BronzeSpearman or Unit.CuirassierDragoon;
            for(int side=-1;side<=1;side+=2)
            {
                bool right=side>0;
                int arm=right?28:23,fore=arm+2;
                float grip=right?.272f:-.211f,elbow=right?.237f:-.183f,shoulder=right?.203f:-.155f;
                if(mailed||light)ShoulderDefence(arm,side,shoulder,mailed);
                else if(powder||modern||industrial)
                {
                    Case(arm,modern?Olive.Tint(.72f):accent,new Vector3(shoulder,1.378f,-.011f),
                        new Vector3(.129f,.035f,.115f),Quaternion.Euler(0,0,-side*16f));
                    if(!modern && !industrial)
                    {
                        for(int k=0;k<4;k++)
                        {
                            var a=new Vector3(shoulder+side*.059f,1.367f,-.048f+.024f*k);
                            Rod(arm,Brass,a,a+new Vector3(side*.011f,-.055f,0),.011f);
                        }
                    }
                    else
                    {
                        var a=new Vector3(shoulder+side*.071f,1.26f,-.009f);
                        Case(arm,coat,a,new Vector3(.012f,.077f,.089f),Quaternion.Euler(0,0,-side*8));
                        Case(arm,accent,a+new Vector3(side*.008f,0,0),new Vector3(.01f,.016f,.082f));
                    }
                }
                // A tapered vambrace follows both forearm influences.
                Vector3 Wrist(float t)=>new(Mathf.Lerp(grip,elbow,t),.771f+.317f*t,.014f-.026f*t);
                var wrist=mailed?panels.Finish(Fluted):modern?Olive.Tint(.83f):powder?coat.Tint(.83f):Hide;
                float length=powder?.46f:modern?.42f:.77f;
                var sleeve=Hoop(10,fore+1,wrist,Wrist(.168f),.043f,.048f);
                sleeve=Hoop(10,fore+1,wrist,Wrist(.327f),.049f,.055f,sleeve,fore,.18f);
                Hoop(10,fore+1,wrist,Wrist(length),.062f,.067f,sleeve,fore,length);
                Cuff(fore+1,modern?Strap:trim,Wrist(.181f),.046f,.051f,.014f,1.042f,10);
                Cuff(fore+1,modern?Black:powder?accent:Strap,Wrist(length),.064f,.069f,.024f,1.01f,10,fore,length);
                if(mailed)
                    Cuff(fore+1,coat,Wrist(.681f),.062f,.066f,.029f,1.045f,10,fore,.67f);

                int leg=right?9:0,shin=leg+4;
                float x0=right?.109f:-.122f,x1=right?.141f:-.133f;
                float z0=right?-.014f:.054f,z1=right?.146f:.167f;
                float knee=right?.466f:.488f;
                Vector3 Leg(float t)=>new(Mathf.Lerp(x0,x1,t),Mathf.Lerp(.066f,knee,t),Mathf.Lerp(z0,z1,t));
                bool greave=mailed&&!mounted;
                var guard=modern||powder||mounted?DarkBoot.Tint(1.39f).Finish(Russet):
                    greave?panels.Finish(Fluted):Hide;
                var boot=Hoop(10,shin+2,guard,Leg(.066f),.056f,.061f,null,leg+7,.29f);
                boot=Hoop(10,shin+2,guard,Leg(.23f),.057f,.064f,boot);
                boot=Hoop(10,shin+1,guard,Leg(.546f),.073f,.083f,boot);
                boot=Hoop(10,shin+1,guard,Leg(.701f),.074f,.08f,boot,shin,.31f);
                Hoop(10,shin,guard,Leg(.84f),.071f,.078f,boot);
                Cuff(shin+2,early?Linen:Strap,Leg(.22f),.061f,.068f,.032f,1.016f,10);
                Cuff(shin,mailed?coat:early?Linen:Strap,Leg(.818f),.076f,.086f,.035f,.987f,10);
                if(greave)
                {
                    Cuff(shin,trim,Leg(.86f),.074f,.085f,.012f,.984f,10);
                    Cuff(shin+1,Strap,Leg(.578f),.076f,.087f,.022f,1.01f,10);
                    // Turned ridge running along the tibia, tapering to the ankle.
                    RibbonStrip(shin+1,panels.Tint(1.28f),Vector3.right*.009f,
                        Leg(.272f)+Vector3.forward*.069f,Leg(.551f)+Vector3.forward*.086f,
                        Leg(.771f)+Vector3.forward*.084f);
                }
                if(early||light||industrial)
                {
                    for(int i=0;i<3;i++)
                        Cuff(shin+1,early?Buff:industrial?Linen.Tint(.72f):Strap,Leg(.345f+.125f*i),
                            .072f,.084f,.018f,1,8,i==0?shin+2:shin,i==0?.59f:i==1?.1f:.06f);
                }
                if(modern||mailed)
                {
                    var cap=Leg(.989f)+Vector3.forward*.046f;
                    var kneeDye=modern?Olive.Tint(.92f):panels.Finish(Fluted);
                    // A dished poleyn wraps around the joint; the two flanges
                    // sit inside the trouser folds under flexion.
                    var cup=Hoop(8,shin,kneeDye,cap+new Vector3(0,-.063f,-.012f),.053f,.028f,null,leg+2,.15f);
                    cup=Hoop(8,shin,kneeDye,cap-Vector3.up*.011f,.078f,.05f,cup,leg+2,.45f,.34f);
                    cup=Hoop(8,shin,kneeDye,cap+Vector3.up*.021f,.075f,.048f,cup,leg+2,.59f,.34f);
                    cup=Hoop(8,shin,kneeDye,cap+new Vector3(0,.053f,-.013f),.052f,.026f,cup,leg+2,.75f);
                    Close(cup,true);
                }
            }
        }

        // Cut each lame on an arc from the breast to the shoulder blade.
        // A raised armpit leaves space for a drawn bow. Only the outer wing
        // hangs over the upper arm, with the shoulder seam tied to the ribs.
        void ShoulderDefence(int arm,int side,float shoulder,bool mailed)
        {
            bool roman=culture==Culture.Roma;
            bool laced=Eastern||Steppe;
            bool wing=culture==Culture.Japan;
            int courses=!mailed?2:roman?4:laced?3:2;
            var finish=!mailed?Hide:laced?panels.Finish(Lames):
                Nordic?coat.Tint(.93f):panels.Finish(Fluted);
            const int n=12;
            for(int i=0;i<courses;i++)
            {
                float height=1.319f-i*(roman?.035f:laced?.056f:.059f);
                float w=(mailed?.087f:.079f)+i*.003f;
                float z=(mailed?.109f:.097f)-i*.002f;
                float root=shoulder+side*(.006f+i*(wing?.021f:.012f));
                int[] Curve(Surface dye,float lift,float span,float thickness,int[] last=null,bool crown=false)
                {
                    var row=new int[n];
                    for(int j=0;j<n;j++)
                    {
                        float a=Tau*j/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                        float outwards=s*side;
                        float rise=-(wing?.029f:.048f)*outwards;
                        float scallop=(wing?.003f:.012f)*Mathf.Abs(c);
                        float fold=crown?-.045f:-lift*.18f;
                        var p=new Vector3(root+side*fold+Ease(s,wing?.34f:.115f)*w*span,
                            height+lift+rise*(crown?.52f:1)-scallop,-.012f+Ease(c,.15f)*z*thickness);
                        float blend=crown?.63f-.24f*outwards:
                            Mathf.Clamp01(.21f-.29f*outwards-.073f*i+lift);
                        row[j]=KitPoint(p,arm,dye,Chest,blend);
                    }
                    if(last!=null)Join(last,row);
                    return row;
                }
                var shell=Curve(i==0?finish:finish.Tint(1-.065f*i),0,1,1);
                var upper=Curve(finish,i==0?.049f:.061f,.924f,.928f,shell);
                if(i==0)
                {
                    upper=Curve(finish,.089f,.63f,.617f,upper,true);
                    Close(upper,true);
                }
                var binding=i==0||i==courses-1?coat:wing?accent:Strap;
                var edge=Curve(binding,-.01f,1.014f,1.015f);
                Curve(binding,.008f,1.021f,1.019f,edge);
                if(i==courses-1||i==0)
                {
                    var lip=Curve(trim,.008f,1.022f,1.021f);
                    Curve(trim,.016f,1.012f,1.01f,lip);
                }
            }
        }

        void FieldPack()
        {
            var web=industrial?Hide:Olive.Tint(.76f);
            if(modern)
            {
                // Carrier, padded shoulder yoke and webbing. Leave enough
                // underarm clearance to shoulder the support weapon.
                Case(Chest,web,Mid(1.218f,-.004f),new Vector3(.312f,.311f,.29f));
                Case(Chest,Olive.Tint(.9f),Mid(1.265f,.143f),new Vector3(.233f,.14f,.038f));
                for(int i=0;i<3;i++)
                    Case(Chest,web.Tint(1.16f),Mid(1.245f+.031f*i,.165f),new Vector3(.223f,.014f,.009f));
                Case(Chest,Black,Mid(1.311f,.172f),new Vector3(.127f,.038f,.009f));
                Case(Chest,accent,Mid(1.311f,.179f),new Vector3(.068f,.009f,.006f));
                for(int i=-1;i<=1;i++)
                    Pouch(Chest,Mid(1.145f,.164f)+Vector3.right*(.091f*i),.081f,.127f,web.Tint(1.18f),i*4);
            }
            for(int side=-1;side<=1;side+=2)
            {
                float x=Centre+side*.106f;
                RibbonStrip(Chest,web,new Vector3(.025f,0,0),new Vector3(x,1.093f,.13f),
                    new Vector3(x,1.304f,.148f),new Vector3(x,1.375f,.122f),
                    new Vector3(x,1.417f,.037f),new Vector3(x,1.411f,-.06f),new Vector3(x,1.32f,-.189f));
                Case(Chest,Black,new Vector3(x,1.366f,.133f),new Vector3(.057f,.044f,.017f));
                Pouch(Hips,new Vector3(Centre+.156f*side,.963f,.093f),.112f,.123f,web,side*49);
            }
            Case(Chest,web.Tint(1.18f),Mid(1.224f,-.191f),new Vector3(.293f,.324f,.185f));
            Case(Chest,web,Mid(1.214f,-.275f),new Vector3(.248f,.216f,.094f));
            Case(Chest,web.Tint(1.34f),Mid(1.286f,-.32f),new Vector3(.244f,.071f,.03f));
            if(industrial)
            {
                Rod(Chest,Linen.Tint(.69f),new Vector3(-.151f,1.366f,-.21f),new Vector3(.205f,1.366f,-.21f),.071f,0,10);
                for(int side=-1;side<=1;side+=2)
                {
                    var roll=Mid(1.366f,-.21f)+Vector3.right*(side*.117f);
                    Rod(Chest,Hide,roll,roll+Vector3.right*(side*.018f),.075f,0,10);
                }
            }
            else if(troop==Unit.AtgmSamSquad||troop==Unit.PulseLaserSquad)
            {
                Rod(Chest,Gunmetal,new Vector3(-.08f,1.306f,-.22f),new Vector3(-.095f,1.777f,-.24f),.005f,.002f);
                Case(Chest,Black,new Vector3(-.081f,1.383f,-.219f),new Vector3(.075f,.121f,.084f));
            }
            else
                Pouch(Chest,Mid(1.067f,-.246f),.243f,.09f,web,180);
            // Identification panel and webbing on the outside flap stay
            // visible to the elevated camera when the front is occluded.
            Case(Chest,industrial?Hide:Black,Mid(1.286f,-.337f),new Vector3(.123f,.055f,.008f));
            Case(Chest,coat,Mid(1.286f,-.343f),new Vector3(.11f,.038f,.007f));
            Case(Chest,accent,Mid(1.296f,-.349f),new Vector3(.108f,.011f,.004f));
            if(modern)for(int j=0;j<3;j++)
                Case(Chest,Olive.Tint(1.22f),Mid(1.143f+j*.032f,-.324f),new Vector3(.182f,.014f,.01f));
            for(int side=-1;side<=1;side+=2)
            {
                var shift=Vector3.right*side*.081f;
                RibbonStrip(Chest,Strap,Vector3.right*.012f,Mid(1.379f,-.147f)+shift,
                    Mid(1.431f,-.222f)+shift,Mid(1.367f,-.301f)+shift,Mid(1.307f,-.343f)+shift,
                    Mid(1.184f,-.333f)+shift,Mid(1.107f,-.321f)+shift);
            }
        }
    }
}
