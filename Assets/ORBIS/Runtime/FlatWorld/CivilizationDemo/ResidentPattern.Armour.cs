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
            if(!cuirass && !light)
            {
                var edging=early?Buff:modern?Olive:industrial?Hide:accent;
                var collar=Hoop(16,Chest,backing,Mid(1.377f,-.008f),.133f,.113f);
                collar=Hoop(16,Chest,backing,Mid(1.408f,-.008f),.091f,.082f,collar);
                Hoop(16,Chest,backing,Mid(1.436f,-.009f),.073f,.066f,collar);
                Cuff(Chest,edging,Mid(1.433f,-.008f),.082f,.073f,.014f,.887f,16);
            }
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
                // A continuous sloped gorget finishes the chest. Its hem
                // dips below the throat and sweeps up over the shoulders.
                // Use a single boundary between the plate and cloth so the
                // three-quarter view cannot expose competing collar layers.
                Hoop(16,Chest,finish,Mid(1.368f,-.006f),.159f,.122f,bottom);
                Gorget(finish);
                if(stepped)
                {
                    bool rome=culture==Culture.Roma;
                    int rows=rome?5:6;
                    // Shrink at the natural waist and roll the upper courses
                    // under the yoke. The old constant radius read as a drum.
                    for(int i=0;i<rows;i++)
                    {
                        float f=(float)i/rows;
                        float y=1.023f+f*.318f,d=Mathf.Sin(f*2.15f);
                        float x=.157f+.031f*d;
                        var plate=finish.Tint(.93f+.073f*d);
                        var row=Hoop(16,i==0?Waist:Chest,plate,Mid(y,-.006f),x+.009f,.131f+.026f*d,
                            null,i==0?Chest:Waist,i==0?.14f:i==1?.54f:i==2?.22f:0);
                        Hoop(16,i==0?Waist:Chest,plate,Mid(y+.312f/rows,-.006f),x,.121f+.024f*d,row,
                            i==0?Chest:Waist,i==0?.46f:i==1?.22f:0);
                    }
                    for(int side=-1;side<=1;side+=2)
                    {
                        float x=Centre+.092f*side;
                        RibbonStrip(Chest,rome?Strap:coat,new Vector3(.016f,0,-side*.006f),
                            new Vector3(x,1.236f,.139f),new Vector3(x,1.299f,.139f),
                            new Vector3(x,1.359f,.121f));
                        var tab=new Vector3(x,1.272f,.138f);
                        Rod(Chest,trim,tab,tab+Vector3.forward*.012f,.015f,.012f,8);
                        if(rome)
                        {
                            for(int k=0;k<3;k++)
                            {
                                var link=Mid(1.123f+.064f*k,.151f)+Vector3.right*(side*.032f);
                                Case(Chest,Bronze,link,new Vector3(.057f,.018f,.009f));
                            }
                        }
                    }
                }
                else
                {
                    Cuff(Waist,Strap,Mid(1.072f,-.006f),.172f,.137f,.038f,.961f);
                    if(!Nordic && !light)
                    {
                        var basePoint=Mid(1.077f,.119f);
                        for(int side=-1;side<=1;side+=2)
                            RibbonStrip(Chest,Steel,new Vector3(.007f,0,0),
                                basePoint,Mid(1.26f,.14f)+Vector3.right*side*.033f,Mid(1.359f,.115f)+Vector3.right*side*.097f);
                    }
                }
                if(!light && troop!=Unit.HeavyCrossbow)Mantle();
                if(light || mounted || Nordic)CrossBelt(-1,Hide,.021f,.024f);
                if(heavy || mounted)
                {
                    var j=Mid(1.343f,.153f);
                    Rod(Chest,trim,j,j+Vector3.forward*.01f,.034f,.029f,Eastern?4:8);
                    Rod(Chest,coat.Tint(.76f),j+Vector3.forward*.01f,j+Vector3.forward*.014f,.02f,.018f,Eastern?4:8);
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
            if(mounted&&!modern)RidingCoat();
            float w=lined?.166f:.178f;
            Cuff(Hips,coat,Mid(.968f,-.006f),w+.01f,.143f,.09f,.96f,16,Waist,.44f);
            Cuff(Hips,Strap,Mid(.982f,-.006f),w+.012f,.148f,.055f,.987f,16,Waist,.44f);
            Case(Hips,trim,Mid(.982f,.145f),new Vector3(.076f,.05f,.018f));
            Case(Hips,Strap,Mid(.982f,.157f),new Vector3(.05f,.027f,.009f));
            if(!modern)
            {
                Pouch(Hips,new Vector3(Centre+.13f,.934f,.107f),.099f,.108f,Hide,41);
                if(!mounted && (!cuirass||Eastern||Steppe))
                    Pouch(Hips,new Vector3(Centre-.119f,.947f,-.126f),.123f,.122f,Strap,-145);
            }
        }

        void Gorget(Surface plate)
        {
            const int n=20;
            void Course(Surface finish,float w,float d,float y,float dip,
                float topW,float topD,float topY,float topDip)
            {
                var edge=new int[n];
                var upper=new int[n];
                for(int j=0;j<n;j++)
                {
                    float a=j*Tau/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float v=Mathf.Max(0,c)*(1-.52f*Mathf.Abs(s));
                    Vector3 At(float x,float z,float h,float drop)=>new(
                        Centre+x*Ease(s,.159f),h-v*drop,-.006f+z*Ease(c,.16f));
                    edge[j]=KitPoint(At(w,d,y,dip),Chest,finish);
                    upper[j]=KitPoint(At(topW,topD,topY,topDip),Chest,finish);
                }
                Join(edge,upper);
            }
            Course(plate,.18f,.146f,1.342f,.032f,.185f,.156f,1.369f,.049f);
            Course(trim,.185f,.156f,1.369f,.049f,.183f,.157f,1.379f,.049f);
            Course(coat,.183f,.157f,1.379f,.049f,.131f,.119f,1.407f,.023f);
            Course(coat,.131f,.119f,1.407f,.023f,.093f,.088f,1.427f,.005f);
            Course(backing,.093f,.088f,1.427f,.005f,.076f,.071f,1.451f,.007f);
            Course(trim,.076f,.071f,1.451f,.007f,.066f,.064f,1.454f,.007f);
        }

        // A fitted shoulder mantle for the melee lines. Long, split and
        // swept panels clear both thighs. Mounted backs end above the saddle.
        void Mantle()
        {
            bool slit=Eastern||Steppe;
            bool cloak=Nordic||culture==Culture.Roma||Desert;
            float drop=mounted?.388f:slit?.336f:cloak?.647f:.521f;
            float halfWidth=slit?.149f:cloak?.198f:.169f;
            const int n=12;
            int[] last=null;
            for(int j=0;j<=6;j++)
            {
                float f=j switch{0=>0,1=>.075f,2=>.234f,3=>.436f,4=>.72f,5=>.94f,_=>1};
                var row=new int[n+1];
                for(int i=0;i<=n;i++)
                {
                    float u=2f*i/n-1;
                    float a=Mathf.Abs(u);
                    float fold=Mathf.Cos(3*Mathf.PI*u+f*.85f+shape*.36f);
                    float hem=slit?.11f*a:cloak?.009f*a:.049f*a;
                    float cut=slit?.09f*Mathf.Clamp01(1-3*a):0;
                    float w=j==0?.064f:j==1?.122f:j==2?.173f:halfWidth+f*.018f;
                    float d=j==0?.065f:j==1?.116f:.182f+.042f*f;
                    float y=1.413f-f*drop-.026f*a+(hem+cut)*f*f;
                    var at=Mid(y,-d+.067f*a*a-.013f*fold*(.52f+f))+
                        Vector3.right*(w*u-(cloak?.053f:.011f)*f*f);
                    row[i]=KitPoint(at,Chest,coat,Waist,Mathf.Clamp01((1.235f-y)*3.8f)*.89f);
                }
                if(last!=null)
                {
                    for(int i=0;i<n;i++)Panel(row[i+1],row[i],last[i],last[i+1]);
                    if(j==6)
                    {
                        for(int i=0;i<n;i++)
                        {
                            var a=points[row[i]];var b=points[row[i+1]];
                            var up=Vector3.up*.015f;
                            var back=Vector3.back*.003f;
                            float blend=Mathf.Clamp01((1.235f-a.y)*3.8f)*.89f;
                            int P(Vector3 v)=>KitPoint(v+back,Chest,accent,Waist,blend);
                            Panel(P(b),P(a),P(a+up),P(b+up));
                        }
                    }
                }
                last=row;
            }
            // Broad chevrons remain legible above the shield wall and on
            // both sides of a crease in the regimental cloth.
            for(int side=-1;side<=1;side+=2)
            {
                var at=Mid(slit?1.207f:1.263f,slit?-.23f:-.219f);
                RibbonStrip(Chest,trim,Vector3.up*.012f,at,at+new Vector3(side*.065f,.029f,.013f),
                    at+new Vector3(side*(slit?.104f:.139f),.083f,.041f));
            }
        }

        void RidingCoat()
        {
            // Trace the actual trouser sections on the outside of each
            // thigh. The skirt wraps round the leg from the seated waist.
            for(int side=-1;side<=1;side+=2)
            {
                int leg=side>0?9:0;
                Surface panel=heavy?panels.Finish(Lames):light?Hide:coat;
                const int n=7;
                Vector3 At(int k,float t)
                {
                    float a=((float)k/n-.5f)*2.35f;
                    float reach=Mathf.Cos(a),front=Mathf.Sin(a);
                    float y=.886f-.245f*t+.026f*t*Mathf.Abs(front);
                    float centreX=.019f+side*(.088f+.017f*t);
                    float centreZ=.011f+.083f*t;
                    return new Vector3(centreX+side*(.106f*reach+.013f*(1-t)),y,centreZ+.119f*front);
                }
                int[] last=null;
                for(int j=0;j<5;j++)
                {
                    float t=j==4?1:j*.306f;
                    var row=new int[n+1];
                    for(int i=0;i<=n;i++)
                        row[i]=KitPoint(At(i,t),leg,panel,Hips,Mathf.Clamp01(.711f-1.23f*t));
                    if(last!=null)for(int k=0;k<n;k++)
                        Panel(row[k],row[k+1],last[k+1],last[k]);
                    last=row;
                }
            }
        }

        void Faulds(Surface s)
        {
            bool roman=culture==Culture.Roma;
            bool split=Eastern||Steppe;
            bool skirt=heavy||troop==Unit.BronzeSpearman;
            int n=early?10:roman?18:split?12:10;
            float hem=early?.721f:powder?.644f:light?.747f:split?.661f:roman?.702f:.687f;
            for(int i=0;i<n;i++)
            {
                float t=Tau/n,a=t*(i+.5f),c=Mathf.Cos(a);
                int leg=Mathf.Sin(a)>0?9:0;
                float height=hem+(early?.047f*Mathf.Sin(11*i):roman?.012f*(i%2):
                    powder?.158f*Mathf.Max(0,c):split?.042f*Mathf.Abs(Mathf.Sin(2*a)):.061f*Mathf.Abs(Mathf.Sin(a)));
                float gap=early?.042f:roman?.031f:.019f;
                Vector3 At(float u,float f,float pad)
                {
                    float w=.17f+.047f*f+pad;
                    float d=.134f+.072f*f+pad;
                    float theta=a+u*(.5f*t-gap*f);
                    float pinch=Mathf.Abs(u);
                    float arc=(roman?.014f:early?.031f:.018f)*pinch;
                    return new Vector3(.019f+w*Ease(Mathf.Sin(theta),.223f),Mathf.Lerp(.976f,height+arc,f),
                        .005f+.034f*f+Ease(Mathf.Cos(theta),.192f)*d);
                }
                void Leaf(Surface surface,float start,float end,float pad,int strips)
                {
                    int[] last=null;
                    for(int j=0;j<=strips;j++)
                    {
                        float f=Mathf.Lerp(start,end,(float)j/strips);
                        var row=new int[3];
                        for(int k=0;k<3;k++)
                        {
                            float offset=pad+(k==1?.005f:-.003f)*f;
                            row[k]=KitPoint(At(k-1,f,offset),Hips,surface,leg,.122f+f*.765f);
                        }
                        if(last!=null)for(int k=0;k<2;k++)Panel(row[k],row[k+1],last[k+1],last[k]);
                        last=row;
                    }
                }
                var under=early?Buff:coat;
                Leaf(under,0,1,0,3);
                Leaf(early?accent:trim,.95f,1,.0024f,1);
                if(skirt)
                {
                    bool tabard=!roman&&!split&&Mathf.Abs(c)>.857f;
                    if(tabard)continue;
                    var panel=roman?Hide:split?s.Finish(Lames):Nordic?panels.Finish(Mail):s.Finish(Fluted);
                    float length=roman?.787f:split?.848f:.736f;
                    Leaf(i%3==1?panel.Tint(.884f):panel,.04f,length,.015f,3);
                    Leaf(roman?Brass:accent,length-.047f,length,.018f,1);
                }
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
