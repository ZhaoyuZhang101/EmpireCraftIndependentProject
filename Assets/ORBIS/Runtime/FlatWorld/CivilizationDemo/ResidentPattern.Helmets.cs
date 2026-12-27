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
                var clothHat=early?coat.Tint(.83f):backing;
                var band=Hoop(16,Helm,clothHat,Mid(1.582f,-.002f),.093f,.109f);
                band=Hoop(16,Helm,clothHat,Mid(1.622f,-.002f),.098f,.115f,band);
                band=Hoop(16,Helm,clothHat,Mid(1.671f,-.007f),.072f,.081f,band);
                band=Hoop(16,Helm,clothHat,Mid(1.693f,-.016f),.038f,.047f,band);
                Close(band,true);
                Cuff(Helm,accent,Mid(1.602f,-.002f),.102f,.119f,.024f,1.019f,16);
                Cuff(Helm,coat,Mid(1.625f,-.002f),.101f,.118f,.022f,.957f,16);
                if(!Woodlands && culture!=Culture.Egypt)
                {
                    var knot=Mid(1.661f,-.051f);
                    Rod(Helm,Strap,knot,knot+new Vector3(.011f,.068f,-.031f),.037f,.046f,8);
                    Rod(Helm,accent,knot+new Vector3(.003f,.023f,-.011f),knot+new Vector3(.005f,.038f,-.019f),.043f);
                }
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
                Cuff(Helm,coat,Mid(1.622f,-.003f),.12f,.138f,.019f,1.03f,14);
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
            float brim=industrial?.146f:japan?.144f:brimmed?.162f:.112f;
            if(!modern&&!industrial&&finish.Pattern==Metal)finish=finish.Finish(Shell);
            float high=brimmed?1.607f:1.596f;
            float r=modern?.115f:.111f;
            float d=modern?.131f:.124f;
            var cap=Hoop(16,Helm,finish,Mid(high-.006f,-.003f),brim,brim+.019f);
            cap=Hoop(16,Helm,finish,Mid(high+.018f,-.006f),r,d,cap);
            cap=Hoop(16,Helm,finish,Mid(1.657f,-.008f),r*.92f,d*.91f,cap);
            cap=Hoop(16,Helm,finish,Mid(1.694f,-.012f),r*.644f,d*.645f,cap);
            cap=Hoop(16,Helm,finish,Mid(pointed?1.736f:1.714f,-.012f),.023f,.027f,cap);
            Close(cap,true);
            var rim=modern?Olive.Tint(.61f):industrial?Strap:japan?Vermilion:trim;
            Cuff(Helm,rim,Mid(high-.007f,-.003f),brim+.005f,brim+.024f,.012f,.989f,16);
            if(!modern&&!industrial&&!Woodlands)
            {
                // Lacquered brow binding and brass central escutcheon. The
                // tapered folds remain distinct in foreshortened top views.
                Cuff(Helm,coat,Mid(high+.012f,-.004f),r+.004f,d+.007f,.023f,.992f,16);
                Cuff(Helm,rim,Mid(high+.026f,-.005f),r+.002f,d+.004f,.006f,.991f,16);
                if(!japan)
                {
                    var centre=Mid(high+.015f,d+.001f);
                    Rod(Helm,trim,centre,centre+Vector3.forward*.011f,.021f,.018f,4);
                }
            }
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
                // Two dyed seams across the crown remain visible between
                // adjacent ranks in the elevated battle camera.
                for(int side=-1;side<=1;side+=2)
                    RibbonStrip(Helm,coat,Vector3.right*.012f,
                        Mid(1.616f,.121f)+Vector3.right*side*.029f,
                        Mid(1.668f,.098f)+Vector3.right*side*.027f,
                        Mid(1.708f,.042f)+Vector3.right*side*.018f,
                        Mid(1.718f,-.025f)+Vector3.right*side*.013f,
                        Mid(1.694f,-.096f)+Vector3.right*side*.023f);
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
                    var tip=Mid(pointed?1.722f:1.709f,-.013f);
                    Rod(Helm,Brass,tip,tip+Vector3.up*.035f,.029f,.019f,10);
                    Horsehair(tip+Vector3.up*.03f);
                }
            }
            else
            {
                Nape(panels.Finish(Mail),.111f,.124f,.155f,false);
                if(Nordic||culture==Culture.Frankish)
                {
                    var a=Mid(1.724f,-.012f);
                    RibbonStrip(Helm,Brass,Vector3.right*.011f,Mid(1.537f,.121f),Mid(1.593f,.133f),
                        Mid(1.655f,.113f),Mid(1.701f,.078f),pointed?Mid(1.742f,-.012f):a,
                        Mid(1.699f,-.097f),Mid(1.59f,-.134f));
                }
                if(culture==Culture.Frankish)Crest(coat,false);
            }
            if(!light)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 At(float x,float y,float z)=>Mid(y,z)+Vector3.right*(x*side);
                    // Flared lower edge, raised cheek line and a padded inner lip.
                    var plate=finish.Pattern==Shell?panels.Finish(Fluted):finish;
                    var a=At(.103f,1.592f,-.012f);var b=At(.077f,1.593f,.082f);
                    var c=At(.074f,1.532f,.077f);var d0=At(.101f,1.515f,-.009f);
                    var e=At(.056f,1.466f,.073f);var f=At(.076f,1.475f,.012f);
                    Patch(Helm,plate,a,b,c,d0);
                    Patch(Helm,plate,d0,c,e,f);
                    RibbonStrip(Helm,Strap,new Vector3(side*.003f,0,-.006f),b+Vector3.forward*.004f,
                        c+Vector3.forward*.004f,e+Vector3.forward*.004f);
                    Rod(Helm,trim,At(.092f,1.566f,.031f),At(.104f,1.566f,.031f),.013f);
                }
            }
        }

        void Horsehair(Vector3 start)
        {
            // The individual tufts share a ferrule but vary in mass, length
            // and sweep. No floating pompom or circular end cap.
            float span=troop==Unit.SteelPikeman?.82f:heavy?1.15f:1;
            for(int i=-2;i<=2;i++)
            {
                float x=i*.014f;
                var root=start+Vector3.right*(x*.47f);
                var dye=(i%2==0?Vermilion:coat).Finish(Fringe).Tint(i==0?1.14f:1);
                int a=0,b=0,c=0;
                for(int j=0;j<=5;j++)
                {
                    float f=.2f*j;
                    float length=span*(.207f-i*i*.011f+i*.009f);
                    float height=.082f-(i+2)*.009f;
                    var p=root+new Vector3(x*f+.019f*shape*f*f,
                        Mathf.Sin(f*2.84f)*height-f*f*(.061f+.012f*i),-length*f);
                    float width=j==5?.002f:.011f+.008f*Mathf.Sin(f*3.14f);
                    int l=KitPoint(p-Vector3.right*width,Helm,dye);
                    int m=KitPoint(p+Vector3.up*width,Helm,dye);
                    int r=KitPoint(p+Vector3.right*width-Vector3.up*width*.58f,Helm,dye);
                    if(j>0){Panel(a,l,m,b);Panel(b,m,r,c);Panel(c,r,l,a);}
                    a=l;b=m;c=r;
                }
                Stitch(a,b,c);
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
            // A continuous ridge with broad bristle planes gives the crest
            // its characteristic arc from the side and a narrow spine above.
            var p=Mid(1.598f,-.009f);
            bool rome=culture==Culture.Roma;
            int count=rome?16:13;
            for(int i=0;i<count;i++)
            {
                float t=(float)i/count;
                float a=-(rome?.99f:.71f)+2.44f*t;
                float b=a+2.449f/count;
                Vector3 Fan(float angle,float radius,float x)=>p+
                    new Vector3(x,Mathf.Cos(angle)*radius,-Mathf.Sin(angle)*radius);
                float length=(rome?.235f:.223f)+.013f*Mathf.Sin(3f*t)-.021f*t;
                float upper=length+((i%3)-1)*.004f;
                var bristle=ink.Finish(Fringe).Tint(i%3==2?.787f:i%3==0?1.088f:.967f);
                var trimInk=i%4==0?Bronze:Brass;
                for(int side=-1;side<=1;side+=2)
                {
                    Patch(Helm,trimInk,Fan(a,.091f,.016f*side),Fan(b,.091f,.016f*side),
                        Fan(b,.147f,.021f*side),Fan(a,.147f,.021f*side));
                    Patch(Helm,bristle,Fan(a,.143f,.02f*side),Fan(b,.143f,.02f*side),
                        Fan(b,upper,.027f*side),Fan(a,upper,.027f*side));
                }
                Patch(Helm,bristle,Fan(a,upper,-.027f),Fan(b,upper,-.027f),Fan(b,upper,.027f),Fan(a,upper,.027f));
                if(i==0 || i==count-1)
                {
                    float angle=i==0?a:b;
                    Patch(Helm,bristle,Fan(angle,.141f,-.021f),Fan(angle,upper,-.027f),
                        Fan(angle,upper,.027f),Fan(angle,.141f,.021f));
                }
            }
            if(longTail)Rod(Helm,ink,Mid(1.682f,-.192f),Mid(1.391f,-.252f),.036f,.017f,9);
        }
    }
}
