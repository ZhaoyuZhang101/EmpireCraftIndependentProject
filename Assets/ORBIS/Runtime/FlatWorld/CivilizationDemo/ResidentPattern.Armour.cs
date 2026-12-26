using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        static Vector3 Mid(float y,float z=0)=>new(Centre,y,z);

        void FieldCoat()
        {
            bool cuirass=heavy || troop is Unit.BronzeSpearman or Unit.CuirassierDragoon;
            bool lined=early || light || industrial || modern;
            // The sloping upper edge follows the clavicles. Thin cloth is
            // already sewn into the body; only its standing collar is extra.
            Cuff(Chest,backing,Mid(1.418f,-.004f),.106f,.085f,.071f,.73f);
            Cuff(Chest,early?Buff:accent,Mid(1.45f,-.003f),.084f,.071f,.013f,.95f);
            if(!mounted && !modern&&!industrial)
            {
                var face=early?Buff:heavy?panels:coat;
                if(culture==Culture.Roma || Nordic || Desert || Woodlands)face=coat;
                Faulds(face);
            }
            if(modern || industrial)FieldPack();
            else if(troop==Unit.LineMusketeer || troop==Unit.MatchlockPike || troop==Unit.HandCannoneer)
            {
                // Branch-coloured facings, button rows, cross-belt and
                // ammunition box. The sash turns over the shoulder.
                foreach(int side in new[]{-1,1})
                {
                    RibbonStrip(Chest,accent,Vector3.right*.027f,
                        new Vector3(Centre+side*.043f,1.083f,.111f),new Vector3(Centre+side*.052f,1.256f,.117f),
                        new Vector3(Centre+side*.066f,1.353f,.097f),new Vector3(Centre+side*.043f,1.399f,.07f));
                    for(int j=0;j<5;j++)
                    {
                        float f=j*.25f;
                        var p=new Vector3(Centre+side*(.041f+.019f*f),1.116f+.237f*f,.119f-.015f*f*f);
                        Rod(Chest,Brass,p,p+Vector3.forward*.009f,.008f);
                    }
                }
                CrossBelt(1,Linen,.026f,0);
                if(troop==Unit.LineMusketeer)CrossBelt(-1,Linen,.024f,.009f);
                else PowderHorns();
            }
            else if(cuirass||light)
            {
                bool stepped=Eastern||Steppe||Desert||culture==Culture.Roma||Woodlands;
                var finish=stepped?(culture==Culture.Roma?panels:panels.Finish(Lames)):
                    Nordic?panels.Finish(Mail):panels;
                var bottom=Hoop(16,Waist,finish,Mid(1.008f,-.006f),.16f,.124f);
                bottom=Hoop(16,Waist,finish,Mid(1.115f,-.006f),.158f,.123f,bottom,Chest,.24f);
                bottom=Hoop(16,Chest,finish,Mid(1.266f,-.006f),.181f,.141f,bottom);
                bottom=Hoop(16,Chest,finish,Mid(1.332f,-.008f),.172f,.134f,bottom);
                bottom=Hoop(16,Chest,finish,Mid(1.383f,-.008f),.151f,.111f,bottom);
                Hoop(16,Chest,finish,Mid(1.416f,-.006f),.091f,.084f,bottom);
                if(stepped)
                {
                    int rows=culture==Culture.Roma?4:5;
                    for(int i=0;i<rows;i++)
                    {
                        float f=(i+.5f)/rows;
                        float y=1.045f+f*.283f,d=Mathf.Sin(f*2.16f);
                        float x=.161f+.024f*d;
                        var row=Hoop(16,i==0?Waist:Chest,finish,Mid(y,-.006f),x+.006f,.132f+.021f*d,
                            null,i==0?Chest:Waist,i==0?.24f:i==1?.52f:i==2?.16f:0);
                        Hoop(16,i==0?Waist:Chest,finish,Mid(y+.279f/rows,-.006f),x,.122f+.02f*d,row,
                            i==0?Chest:Waist,i==0?.48f:i==1?.19f:0);
                    }
                    for(int side=-1;side<=1;side+=2)
                    {
                        float x=Centre+.104f*side;
                        RibbonStrip(Chest,culture==Culture.Japan?accent:Strap,new Vector3(.013f,0,-side*.006f),
                            new Vector3(x,1.243f,.13f),new Vector3(x,1.323f,.127f),
                            new Vector3(x,1.396f,.078f),new Vector3(x,1.413f,0),new Vector3(x,1.385f,-.103f));
                        Rod(Chest,Brass,new Vector3(x,1.286f,.124f),new Vector3(x,1.286f,.141f),.014f);
                    }
                }
                else
                {
                    Cuff(Chest,trim,Mid(1.366f,-.006f),.17f,.13f,.019f,.964f);
                    Cuff(Waist,Strap,Mid(1.072f,-.006f),.172f,.137f,.038f,.961f);
                    if(!Nordic&&!light)
                    {
                        var ankle=Mid(1.077f,.119f);
                        for(int side=-1;side<=1;side+=2)
                            RibbonStrip(Chest,Steel,new Vector3(.007f,0,0),
                                ankle,Mid(1.26f,.14f)+Vector3.right*side*.033f,Mid(1.359f,.115f)+Vector3.right*side*.097f);
                    }
                }
                if(light || mounted || Nordic)CrossBelt(-1,Hide,.021f,.024f);
                if(heavy || mounted)
                {
                    var j=Mid(1.329f,.13f);
                    Rod(Chest,Bronze,j,j+Vector3.forward*.016f,.035f,.034f,10);
                    Rod(Chest,trim,j+Vector3.forward*.016f,j+Vector3.forward*.024f,.025f,.009f,8);
                }
            }
            else
            {
                CrossBelt(-1,Hide,.031f,0);
                // An asymmetric shoulder hide lies across the cloth, with
                // a split, stitched hem and a cord-bound stone pendant.
                var fur=new Surface(0xad774a,Felt);
                var low=Hoop(16,Chest,fur,Mid(1.325f,-.009f),.204f,.147f);
                for(int i=0;i<low.Length;i++)
                {
                    var p=points[low[i]];
                    p.y+=.043f*Mathf.Sin(Tau*i/low.Length)-.017f*(i%3);
                    points[low[i]]=p;
                }
                var upper=Hoop(16,Chest,fur,Mid(1.382f,-.01f),.177f,.13f,low);
                Hoop(16,Chest,fur,Mid(1.416f,-.009f),.083f,.085f,upper);
                for(int i=-2;i<=2;i++)
                {
                    var at=Mid(1.335f+.012f*Mathf.Abs(i),.142f)+Vector3.right*(i*.031f);
                    Rod(Chest,Linen,at,at-Vector3.up*(.055f-.011f*Mathf.Abs(i)),.011f,.002f);
                }
            }
            float w=lined?.166f:.178f;
            Cuff(Hips,coat,Mid(.968f,-.006f),w+.01f,.143f,.09f,.96f,16,Waist,.44f);
            Cuff(Hips,Strap,Mid(.982f,-.006f),w+.012f,.148f,.055f,.987f,16,Waist,.44f);
            Case(Hips,trim,Mid(.982f,.145f),new Vector3(.076f,.05f,.018f));
            Case(Hips,Strap,Mid(.982f,.157f),new Vector3(.05f,.027f,.009f));
            if(!modern)
            {
                Pouch(Hips,new Vector3(Centre+.13f,.934f,.107f),.099f,.108f,Hide,41);
                if(!mounted)Pouch(Hips,new Vector3(Centre-.119f,.947f,-.126f),.123f,.122f,Strap,-145);
            }
        }

        void Faulds(Surface s)
        {
            int n=early?10:culture==Culture.Roma?18:12;
            float hem=early?.739f:powder?.69f:light?.75f:.707f;
            for(int i=0;i<n;i++)
            {
                float t=Tau/n,a=t*(i+.5f),c=Mathf.Cos(a);
                bool right=Mathf.Sin(a)>0;
                int leg=right?9:0;
                float height=hem+(early?.048f*Mathf.Sin(11*i):.021f*Mathf.Abs(c))+
                    (powder&&c>.46f?.081f:0);
                float gap=early?.024f:culture==Culture.Roma?.017f:.011f;
                var panel=s;
                if(i%3==1 && !powder && !early)panel=panel.Tint(.89f);
                Vector3 At(float angle,float f)
                {
                    float w=.173f+.046f*f;
                    float d=.131f+.073f*f;
                    return new Vector3(.019f+w*Ease(Mathf.Sin(angle),.21f),Mathf.Lerp(.978f,height,f),
                        .004f+.027f*f+Ease(Mathf.Cos(angle),.19f)*d);
                }
                int l=-1,r=-1;
                for(int j=0;j<3;j++)
                {
                    float f=.5f*j;
                    float influence=.12f+f*.79f;
                    int u=KitPoint(At(a-.5f*t+gap*f,f),Hips,panel,leg,influence);
                    int b=KitPoint(At(a+.5f*t-gap*f,f),Hips,panel,leg,influence);
                    if(j>0)Panel(u,b,r,l);
                    l=u;r=b;
                }
                var hemline=heavy?trim:accent;
                int left=KitPoint(At(a-.5f*t+gap,1),Hips,hemline,leg,.91f);
                int opposite=KitPoint(At(a+.5f*t-gap,1),Hips,hemline,leg,.91f);
                Panel(KitPoint(points[left]-Vector3.up*.015f,Hips,hemline,leg,.91f),
                    KitPoint(points[opposite]-Vector3.up*.015f,Hips,hemline,leg,.91f),opposite,left);
            }
        }

        void CrossBelt(int side,Surface belt,float width,float pad)
        {
            var across=new Vector3(width,-side*width*.73f,0);
            RibbonStrip(Chest,belt,across,
                new Vector3(Centre-side*.119f,1.002f,.093f+pad),
                new Vector3(Centre-side*.052f,1.127f,.122f+pad),Mid(1.201f,.133f+pad),
                new Vector3(Centre+side*.068f,1.314f,.126f+pad),
                new Vector3(Centre+side*.123f,1.376f,.082f+pad),
                new Vector3(Centre+side*.129f,1.418f+pad*.36f,-.012f),
                new Vector3(Centre+side*.112f,1.381f,-.093f-pad),
                new Vector3(Centre+side*.044f,1.252f,-.152f-pad),
                new Vector3(Centre-side*.045f,1.124f,-.14f-pad),
                new Vector3(Centre-side*.122f,1.00f,-.104f-pad));
        }

        void Pouch(int bone,Vector3 p,float w,float height,Surface leather,float yaw)
        {
            var rot=Quaternion.Euler(0,yaw,0);
            Case(bone,leather,p,new Vector3(w,height,.066f),rot);
            Case(bone,leather.Tint(1.22f),p+rot*new Vector3(0,height*.29f,.032f),
                new Vector3(w+.004f,height*.42f,.022f),rot);
            var pin=p+rot*new Vector3(0,height*.2f,.043f);
            Rod(bone,modern?Black:Brass,pin,pin+rot*Vector3.forward*.005f,.007f);
        }

        void PowderHorns()
        {
            for(int i=0;i<5;i++)
            {
                var p=new Vector3(Centre-.037f+i*.033f,1.139f+.042f*i,.138f);
                Rod(Chest,Walnut,p-Vector3.up*.089f,p,.013f,.011f);
                Rod(Chest,Buff,p-Vector3.up*.018f,p,.0145f);
            }
        }
    }
}
