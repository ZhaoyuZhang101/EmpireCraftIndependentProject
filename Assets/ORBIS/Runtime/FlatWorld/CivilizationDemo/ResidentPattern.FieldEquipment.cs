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
                var pauldron=mailed?panels:powder?accent:light?Hide:coat;
                if(mailed||light)
                {
                    bool plates=Eastern || Steppe || culture==Culture.Roma;
                    for(int i=0;i<(plates?3:2);i++)
                    {
                        float x=shoulder+side*(.011f+i*.012f);
                        float y=1.31f-i*(plates?.052f:.062f);
                        var low=Hoop(10,arm,pauldron,new Vector3(x,y,-.012f),.079f,.101f);
                        var high=Hoop(10,arm,pauldron,new Vector3(x-side*.007f,y+.043f,-.012f),.077f,.095f,low);
                        if(i==0)
                        {
                            var crown=Hoop(10,arm,pauldron,new Vector3(x-side*.028f,1.407f,-.012f),.056f,.063f,high,Chest,.32f);
                            Close(crown,true);
                        }
                        Cuff(arm,i==0||!plates?trim:accent,new Vector3(x,y,-.012f),.082f,.103f,.011f,.98f,10);
                    }
                }
                else if(powder||modern||industrial)
                {
                    Case(arm,modern?Olive.Tint(.72f):accent,new Vector3(shoulder,1.378f,-.011f),
                        new Vector3(.125f,.037f,.115f),Quaternion.Euler(0,0,-side*16f));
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
                        var a=new Vector3(shoulder+side*.067f,1.26f,-.009f);
                        Case(arm,coat,a,new Vector3(.012f,.054f,.068f),Quaternion.Euler(0,0,-side*8));
                        Case(arm,accent,a+new Vector3(side*.008f,0,0),new Vector3(.01f,.009f,.064f));
                    }
                }
                // A tapered vambrace follows both forearm influences.
                Vector3 Wrist(float t)=>new(Mathf.Lerp(grip,elbow,t),.771f+.317f*t,.014f-.026f*t);
                var wrist=mailed?panels:modern?Olive.Tint(.83f):powder?coat.Tint(.73f):Hide;
                float length=powder?.43f:modern?.4f:.77f;
                var sleeve=Hoop(9,fore+1,wrist,Wrist(.2f),.041f,.046f);
                Hoop(9,fore+1,wrist,Wrist(length),.058f,.063f,sleeve,fore,length);
                Cuff(fore+1,modern?Strap:trim,Wrist(.211f),.044f,.049f,.015f,1.05f,9);
                Cuff(fore+1,modern?Black:powder?accent:Strap,Wrist(length),.059f,.065f,.021f,1.01f,9,fore,length);

                int leg=right?9:0,shin=leg+4;
                float x0=right?.109f:-.122f,x1=right?.141f:-.133f;
                float z0=right?-.014f:.054f,z1=right?.146f:.167f;
                float knee=right?.466f:.488f;
                Vector3 Leg(float t)=>new(Mathf.Lerp(x0,x1,t),Mathf.Lerp(.066f,knee,t),Mathf.Lerp(z0,z1,t));
                var guard=modern||powder||mounted?DarkBoot:mailed?panels:Hide;
                var boot=Hoop(10,shin+2,guard,Leg(.074f),.056f,.061f,null,leg+7,.25f);
                boot=Hoop(10,shin+2,guard,Leg(.23f),.06f,.066f,boot);
                boot=Hoop(10,shin+1,guard,Leg(.61f),.07f,.079f,boot);
                Hoop(10,shin,guard,Leg(.82f),.066f,.075f,boot);
                Cuff(shin+2,early?Linen:Strap,Leg(.21f),.062f,.069f,.025f,1,10);
                Cuff(shin,mailed?trim:early?Linen:Strap,Leg(.802f),.069f,.081f,.027f,.987f,10);
                if(early||light||industrial)
                {
                    for(int i=0;i<3;i++)
                        Cuff(shin+1,early?Buff:industrial?Linen.Tint(.72f):Strap,Leg(.345f+.125f*i),
                            .072f,.084f,.018f,1,8,i==0?shin+2:shin,i==0?.59f:i==1?.1f:.06f);
                }
                if(modern||mailed)
                {
                    var cap=Leg(.98f)+Vector3.forward*.059f;
                    Case(shin,modern?Black:Steel.Tint(.67f),cap,new Vector3(.104f,.093f,.054f));
                    Case(shin,modern?Olive:panels,cap+Vector3.forward*.018f,new Vector3(.087f,.061f,.044f));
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
                Rod(Chest,Linen.Tint(.69f),new Vector3(-.151f,1.366f,-.21f),new Vector3(.205f,1.366f,-.21f),.071f,0,10);
            else if(troop==Unit.AtgmSamSquad||troop==Unit.PulseLaserSquad)
            {
                Rod(Chest,Gunmetal,new Vector3(-.08f,1.306f,-.22f),new Vector3(-.095f,1.777f,-.24f),.005f,.002f);
                Case(Chest,Black,new Vector3(-.081f,1.383f,-.219f),new Vector3(.075f,.121f,.084f));
            }
            else
                Pouch(Chest,Mid(1.067f,-.246f),.243f,.09f,web,180);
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
