using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        void Headpiece()
        {
            if(early || troop==Unit.SimpleBowman)
            {
                // Head cloth is a closed silhouette over the scalp rather
                // than the old floating torus. Two loose ends fall behind.
                var clothHat=early?coat:backing;
                var band=Hoop(16,Helm,clothHat,Mid(1.582f,-.002f),.093f,.109f);
                band=Hoop(16,Helm,clothHat,Mid(1.622f,-.002f),.098f,.115f,band);
                band=Hoop(16,Helm,clothHat,Mid(1.671f,-.007f),.072f,.081f,band);
                band=Hoop(16,Helm,clothHat,Mid(1.693f,-.016f),.038f,.047f,band);
                Close(band,true);
                Cuff(Helm,accent,Mid(1.602f,-.002f),.098f,.115f,.019f,1.015f,16);
                for(int side=-1;side<=1;side+=2)
                {
                    var origin=Mid(1.605f,-.117f)+Vector3.right*.046f;
                    RibbonStrip(Helm,side<0?accent:clothHat,Vector3.right*.019f,origin,
                        origin+new Vector3(.035f*side,-.079f,-.029f),
                        origin+new Vector3(.046f*side,-.131f-side*.033f,-.041f));
                }
                if(Woodlands || culture==Culture.Egypt)Feathers(3);
                return;
            }
            bool line=troop==Unit.LineMusketeer || troop==Unit.CuirassierDragoon;
            bool shako=line && !Eastern && !Desert && troop!=Unit.CuirassierDragoon;
            if(shako)
            {
                Visor(Black,.091f,.066f);
                var band=Hoop(14,Helm,Black,Mid(1.58f,-.002f),.096f,.116f);
                band=Hoop(14,Helm,Black,Mid(1.744f,-.005f),.112f,.124f,band);
                Close(band,true);
                Cuff(Helm,Strap,Mid(1.6f),.101f,.118f,.035f,1.022f,14);
                Cuff(Helm,trim,Mid(1.735f,-.005f),.115f,.128f,.016f,1,14);
                Rod(Helm,Brass,Mid(1.659f,.117f),Mid(1.659f,.128f),.033f,.029f,6);
                Rod(Helm,Vermilion,Mid(1.738f,.101f),Mid(1.821f,.09f),.023f,.036f,10);
                for(int side=-1;side<=1;side+=2)
                    RibbonStrip(Helm,Linen,new Vector3(0,.006f,0),Mid(1.679f,.118f),
                        Mid(1.649f,.094f)+Vector3.right*side*.07f,Mid(1.681f,.047f)+Vector3.right*side*.105f);
                return;
            }
            if(Desert && !modern && !industrial && !heavy || Steppe && light)
            {
                var clothHat=Steppe?Hide:culture==Culture.India?coat:Linen;
                var band=Hoop(14,Helm,clothHat,Mid(1.575f,-.003f),.097f,.116f);
                band=Hoop(14,Helm,clothHat,Mid(1.64f,-.002f),.121f,.133f,band);
                band=Hoop(14,Helm,clothHat,Mid(Steppe?1.737f:1.699f,-.014f),.061f,.078f,band);
                Close(band,true);
                for(int i=0;i<3;i++)
                    Cuff(Helm,i==1?clothHat.Tint(.83f):clothHat,Mid(1.593f+.028f*i,-.003f),
                        .111f+i*.005f,.126f+i*.005f,.026f,i==2?.9f:1.07f,14);
                Nape(clothHat,.114f,.13f,.178f,false);
                return;
            }
            bool eastern=Eastern||Steppe;
            bool japan=culture==Culture.Japan;
            bool ancient=culture==Culture.Roma;
            bool sabre=troop==Unit.CuirassierDragoon;
            bool brimmed=industrial || japan || eastern && powder;
            bool pointed=!modern && !industrial && !ancient && !sabre && !japan &&
                (eastern||culture is Culture.Slavonic or Culture.Frankish or Culture.ElfFancy or Culture.Arab);
            var finish=modern?Olive:industrial?new Surface(0x787862,Metal):light?Hide:
                ancient||sabre?Steel:mailedFinish();
            Surface mailedFinish()=>troop==Unit.BronzeSpearman?Bronze:
                Woodlands?Buff:culture==Culture.Japan?Gunmetal:panels.Pattern==Leather?Iron:panels;
            float brim=industrial?.146f:japan?.144f:brimmed?.162f:.106f;
            float high=brimmed?1.605f:1.587f;
            float r=modern?.114f:.105f;
            float d=modern?.129f:.122f;
            var cap=Hoop(16,Helm,finish,Mid(high-.006f,-.003f),brim,brim+.019f);
            cap=Hoop(16,Helm,finish,Mid(high+.018f,-.006f),r,d,cap);
            cap=Hoop(16,Helm,finish,Mid(1.657f,-.008f),r*.92f,d*.91f,cap);
            cap=Hoop(16,Helm,finish,Mid(1.694f,-.012f),r*.644f,d*.645f,cap);
            cap=Hoop(16,Helm,finish,Mid(pointed?1.774f:1.714f,-.012f),.023f,.027f,cap);
            Close(cap,true);
            var rim=modern?Olive.Tint(.61f):industrial?Strap:japan?Vermilion:trim;
            Cuff(Helm,rim,Mid(high-.007f,-.003f),brim+.005f,brim+.024f,.012f,.989f,16);
            if(modern || industrial)
            {
                Nape(finish,.113f,.135f,.064f,false);
                if(modern)
                {
                    Cuff(Helm,Strap,Mid(1.63f,-.006f),.115f,.131f,.031f,.987f,16);
                    Case(Helm,Black,Mid(1.627f,.125f),new Vector3(.057f,.051f,.028f));
                    Case(Helm,Gunmetal,Mid(1.631f,.139f),new Vector3(.033f,.031f,.009f));
                    for(int side=-1;side<=1;side+=2)
                    {
                        var p=Mid(1.542f,-.004f)+Vector3.right*(side*.103f);
                        Case(Helm,Black,p,new Vector3(.039f,.092f,.07f));
                        Case(Helm,Olive.Tint(.79f),p+Vector3.right*(side*.019f),new Vector3(.029f,.077f,.053f));
                    }
                    if(troop==Unit.PulseLaserSquad)
                        Case(Helm,new Surface(0x3f94a4,Metal),Mid(1.553f,.104f),new Vector3(.165f,.044f,.022f));
                }
                ChinStrap();
                return;
            }
            if(Woodlands)
            {
                Feathers(culture==Culture.Aztec?9:5);
                return;
            }
            if(ancient || sabre)
            {
                Visor(Brass,.093f,.037f);
                Nape(finish,.108f,.13f,.082f,false);
                Crest(sabre?Black:Vermilion,sabre);
            }
            else if(eastern)
            {
                Nape(finish,.117f,.135f,japan?.159f:.132f,true);
                if(japan)
                {
                    // Forked gilt ornament above the brow.
                    for(int side=-1;side<=1;side+=2)
                    {
                        var a=Mid(1.646f,.125f);
                        var b=a+new Vector3(.091f*side,.039f,.002f);
                        var c=a+new Vector3(.139f*side,.124f,-.016f);
                        Patch(Helm,Brass,a-Vector3.up*.018f,b-Vector3.up*.015f,b+Vector3.up*.021f,a+Vector3.up*.013f);
                        Stitch(KitPoint(b-Vector3.up*.016f,Helm,Brass),KitPoint(c,Helm,Brass),KitPoint(b+Vector3.up*.021f,Helm,Brass));
                    }
                }
                else
                {
                    var tip=Mid(pointed?1.76f:1.709f,-.013f);
                    Rod(Helm,Brass,tip,tip+Vector3.up*.035f,.029f,.019f,10);
                    Rod(Helm,Vermilion,tip+Vector3.up*.027f,tip+new Vector3(0,.045f,-.093f),.026f,.036f,9);
                    Rod(Helm,Vermilion,tip+new Vector3(0,.045f,-.09f),tip+new Vector3(.008f,.004f,-.164f),.036f,.006f,9);
                }
            }
            else
            {
                Nape(panels.Finish(Mail),.111f,.124f,.155f,false);
                if(Nordic||culture==Culture.Frankish)
                {
                    var a=Mid(1.724f,-.012f);
                    RibbonStrip(Helm,Brass,Vector3.right*.011f,Mid(1.484f,.122f),Mid(1.58f,.133f),
                        Mid(1.655f,.113f),Mid(1.701f,.078f),pointed?Mid(1.778f,-.012f):a,
                        Mid(1.699f,-.097f),Mid(1.59f,-.134f));
                }
                if(culture==Culture.Frankish)Crest(coat,false);
            }
            if(!light)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 At(float x,float y,float z)=>Mid(y,z)+Vector3.right*(x*side);
                    RibbonStrip(Helm,finish,new Vector3(side*.011f,0,-.032f),At(.086f,1.595f,.045f),
                        At(.085f,1.518f,.046f),At(.065f,1.462f,.065f));
                    Rod(Helm,trim,At(.093f,1.566f,.031f),At(.103f,1.566f,.031f),.013f);
                }
            }
        }

        void Visor(Surface ink,float w,float length)
        {
            var a=Mid(1.584f,.073f);
            Patch(Helm,ink,a-Vector3.right*w,a+Vector3.right*w,
                a+new Vector3(w*.79f,-.012f,length+.044f),a+new Vector3(-w*.79f,-.012f,length+.044f));
        }
        void ChinStrap()
        {
            for(int side=-1;side<=1;side+=2)
                RibbonStrip(Helm,Strap,Vector3.forward*.01f,Mid(1.588f,.039f)+Vector3.right*side*.095f,
                    Mid(1.49f,.069f)+Vector3.right*side*.066f,Mid(1.435f,.052f)+Vector3.right*side*.031f,Mid(1.434f,.052f));
        }
        void Nape(Surface ink,float w,float d,float length,bool plates)
        {
            int rows=plates?3:1;
            for(int j=0;j<rows;j++)
            {
                int lo=0,hi=0;
                for(int i=0;i<=12;i++)
                {
                    float a=1.39f+(Tau-2.78f)*i/12;
                    Vector3 At(float t)=>Mid(1.61f-length*t,-.007f)+
                        new Vector3(Mathf.Sin(a)*(w+t*.021f),0,Mathf.Cos(a)*(d+t*.026f));
                    int n=KitPoint(At((j+1f)/rows),Helm,ink);
                    int m=KitPoint(At(j/(float)rows)-new Vector3(.006f*Mathf.Sin(a),0,.006f*Mathf.Cos(a)),Helm,ink);
                    if(i>0)Panel(lo,n,m,hi);
                    if(plates && i>0)
                    {
                        var end=points[n];var last=points[lo];
                        Patch(Helm,j==rows-1?accent:trim,last-Vector3.up*.009f,end-Vector3.up*.009f,end,last);
                    }
                    lo=n;hi=m;
                }
            }
        }
        void Feathers(int n)
        {
            for(int i=0;i<n;i++)
            {
                float f=2f*i/(n-1)-1;
                var root=Mid(1.619f,-.08f)+Vector3.right*(.078f*f);
                var mid=root+new Vector3(f*.059f,.136f-.035f*Mathf.Abs(f),-.035f);
                var ink=i%2==1?accent:coat;
                Rod(Helm,ink,root,mid,.007f,.022f,5);
                Rod(Helm,i%3==2?Vermilion:Linen,mid,mid+(mid-root)*.48f,.021f,.002f,5);
            }
        }
        void Crest(Surface ink,bool longTail)
        {
            // A curved brush seated along the helmet ridge.
            for(int i=0;i<11;i++)
            {
                float a=(i-4)*.223f;
                var p=Mid(1.594f,-.015f);
                Vector3 Fan(float radius)=>p+new Vector3(0,Mathf.Cos(a)*radius,-Mathf.Sin(a)*radius);
                Rod(Helm,Brass,Fan(.111f),Fan(.158f),.018f,.021f);
                Rod(Helm,i%4==0?ink.Tint(.81f):ink,Fan(.148f),Fan(.246f),.02f,.033f);
            }
            if(longTail)Rod(Helm,ink,Mid(1.696f,-.204f),Mid(1.422f,-.264f),.042f,.014f,9);
        }
    }
}
