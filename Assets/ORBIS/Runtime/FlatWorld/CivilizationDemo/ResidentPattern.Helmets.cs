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
            bool shako=troop==Unit.LineMusketeer && !Eastern && !Desert;
            int count=early || shako || light || modern || industrial || Desert && !heavy ||
                culture==Culture.Roma || troop==Unit.CuirassierDragoon?16:18;
            int[] last=null;
            Surface previous=default;

            // Turn the lining over the brow before rising to the crown.
            // A change of dye splits the normal at an actual material seam.
            // Duplicate only that boundary so every triangle has one pigment.
            void Turn(Surface dye,float y,float w,float d,float back=-4,
                float pitch=0,float curl=0,float tilt=0)
            {
                if(last!=null && (dye.Rgb!=previous.Rgb || dye.Pattern!=previous.Pattern))
                    for(int i=0;i<count;i++)last[i]=KitPoint(points[last[i]],Helm,dye);
                var strip=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=i*Tau/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float h=y+pitch*c+curl*s*s+tilt*s;
                    var p=Mid(.001f*h,.001f*(back+d*Ease(c,.069f)))+
                        Vector3.right*(.001f*w*Ease(s,.069f));
                    strip[i]=KitPoint(p,Helm,dye);
                }
                if(last!=null)Join(last,strip);
                previous=dye;
                last=strip;
            }

            Turn(Strap,1584,75,88,-2,11,-3);
            Turn(Strap,1586,101,116,-2,11,-3);
            if(early || troop==Unit.SimpleBowman)
            {
                var clothHat=early?coat.Tint(.83f):backing;
                Turn(clothHat,1590,105,119,-2,10,0,3);
                Turn(accent,1601,109,122,-3,9,0,6);
                Turn(coat,1621,108,122,-3,6,0,8);
                Turn(clothHat,1634,104,117,-3,5,0,5);
                Turn(clothHat,1658,94,105,-6,4,0,-5);
                Turn(clothHat,1680,71,80,-9,3,0,-3);
                Turn(clothHat,1697,34,43,-16);
                Close(last,true);
                // Tie the two tails to the back of the band.
                var knot=Mid(1.609f,-.115f)+Vector3.right*.032f;
                Rod(Helm,coat,knot,knot+Vector3.back*.023f,.025f,.018f,7);
                // Both tails lift clear of the nape. On horseback they
                // stream further back, above the moving shoulder guard.
                float breeze=mounted?.018f:0;
                for(int side=-1;side<=1;side+=2)
                {
                    var seam=new Vector3(.016f,side*.005f,.002f);
                    HelmFold(side<0?accent:clothHat,seam,Vector3.back*.006f,
                        knot+Vector3.back*.013f,
                        knot+new Vector3(.022f*side,-.036f,-.028f-breeze*.18f),
                        knot+new Vector3(.037f*side,-.068f,-.036f-breeze*.51f),
                        knot+new Vector3(.052f*side,-.119f-side*.021f+breeze,-.047f-breeze));
                }
                if(Woodlands || culture==Culture.Egypt)Feathers(3);
                return;
            }
            if(shako)
            {
                Turn(Black,1593,105,119,-3,8);
                Turn(Strap,1611,106,120,-3,6);
                Turn(trim,1616,107,121,-3,6);
                Turn(Black,1724,114,129,-6);
                Turn(trim,1735,116,131,-6);
                Turn(Black,1742,112,127,-6);
                Close(last,true);
                Visor(Black,.092f,.057f);
                var boss=Mid(1.666f,.117f);
                Rod(Helm,Brass,boss,boss+Vector3.forward*.014f,.032f,.026f,8);
                Rod(Helm,coat,boss+Vector3.forward*.012f,boss+Vector3.forward*.018f,.017f,.011f,6);
                Rod(Helm,Vermilion.Finish(Fringe),Mid(1.72f,.107f),Mid(1.807f,.089f),.014f,.027f,8);
                // Cords sag along the surface of the shako. A straight chord
                // cuts through the body of the cap between its two fasteners.
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 Cord(float t)
                    {
                        float a=t*1.24f;
                        float y=1.666f+.014f*t-.032f*Mathf.Sin(t*Mathf.PI);
                        float contact=1-.083f*t*t*t;
                        return Mid(y,.132f*contact*Ease(Mathf.Cos(a),.075f)-.004f)+
                            Vector3.right*(side*.118f*contact*Ease(Mathf.Sin(a),.075f));
                    }
                    HelmFold(Linen,Vector3.up*.004f,Vector3.forward*.003f,
                        Cord(0),Cord(.25f),Cord(.5f),Cord(.75f),Cord(1));
                }
                return;
            }
            if(Desert && !modern && !industrial && !heavy || Steppe && light)
            {
                var clothHat=Steppe?Hide:culture==Culture.India?coat:Linen;
                float side=culture==Culture.India?1:-1;
                Turn(clothHat,1593,112,125,-3,11,0,6*side);
                Turn(clothHat,1612,120,134,-3,7,0,12*side);
                Turn(clothHat.Tint(.85f),1617,114,129,-4,7,0,12*side);
                Turn(coat,1629,126,138,-4,6,0,7*side);
                Turn(accent,1635,124,136,-4,5,0,6*side);
                Turn(clothHat,1651,119,132,-6,4,0,-6*side);
                Turn(clothHat.Tint(.82f),1656,115,128,-6,4,0,-6*side);
                Turn(clothHat,1665,118,132,-7,2,0,-9*side);
                Turn(clothHat,Steppe?1706:1694,90,102,-9,0,0,-5*side);
                Turn(clothHat,Steppe?1741:1709,43,59,-13);
                Close(last,true);
                Nape(clothHat,.114f,.13f,.171f,false);
                return;
            }

            bool eastern=Eastern||Steppe;
            bool japan=culture==Culture.Japan;
            bool ancient=culture==Culture.Roma;
            bool sabre=troop==Unit.CuirassierDragoon;
            bool brimmed=industrial || !modern && (japan || eastern && powder);
            bool pointed=!modern && !industrial && !ancient && !sabre && !japan &&
                (eastern||culture is Culture.Slavonic or Culture.Frankish or Culture.ElfFancy or Culture.Arab);
            var finish=modern?Olive:industrial?new Surface(0x787862,Metal):light?Hide:
                ancient||sabre?Steel:mailedFinish();
            Surface mailedFinish()=>troop==Unit.BronzeSpearman?Bronze:
                Woodlands?Buff:culture==Culture.Japan?Gunmetal:panels.Pattern==Leather?Iron:panels;
            if(!modern && !industrial && finish.Pattern==Metal)finish=finish.Finish(Shell);
            var rim=modern?Olive.Tint(.55f):industrial?Strap:japan?Vermilion:trim;
            float brim=industrial?145:japan && !modern?142:brimmed?153:117;
            float lift=brimmed?6:0;
            float rise=modern?11:6;
            float arc=japan && !modern?5:modern?-7:0;
            Turn(finish.Tint(.71f),1586+lift,brim,brim+15,-4,rise,arc);
            Turn(rim,1594+lift,brim+1,brim+16,-4,rise,arc);
            Turn(finish,1601+lift,116,130,-4,6);
            Turn(modern?Strap:industrial || Woodlands?finish:coat,1621+lift,115,129,-5,5);
            Turn(modern || industrial?finish:rim,1627+lift,113,127,-5,5);
            Turn(finish,1654,104,117,-7,3);
            Turn(finish,pointed?1694:1688,78,89,-9);
            Turn(finish,pointed?1722:1706,46,54,-11);
            Turn(finish,pointed?1737:1713,19,23,-12);
            Close(last,true);
            if(!modern && !industrial && !Woodlands && !japan)
            {
                var centre=Mid(1.617f+lift*.001f,.119f);
                Rod(Helm,trim,centre,centre+Vector3.forward*.014f,.019f,.015f,6);
                Rod(Helm,accent,centre+Vector3.forward*.012f,centre+Vector3.forward*.018f,.011f,.007f,6);
            }
            if(modern || industrial)
            {
                Nape(finish,.113f,.132f,.064f,false);
                if(modern)
                {
                    Case(Helm,Black,Mid(1.628f,.125f),new Vector3(.051f,.044f,.021f));
                    Case(Helm,Gunmetal,Mid(1.632f,.136f),new Vector3(.032f,.029f,.008f));
                    for(int side=-1;side<=1;side+=2)
                    {
                        var p=Mid(1.548f,-.002f)+Vector3.right*(side*.095f);
                        var pivot=Mid(1.602f,-.012f)+Vector3.right*(side*.109f);
                        Rod(Helm,Gunmetal,pivot,p+Vector3.right*(.014f*side),.012f,.014f);
                        Case(Helm,Black,p,new Vector3(.037f,.082f,.067f));
                        Case(Helm,Olive.Tint(.79f),p+Vector3.right*(side*.019f),new Vector3(.024f,.065f,.052f));
                        Rod(Helm,Strap,p+Vector3.right*(.029f*side),p+Vector3.right*(.034f*side),.015f,.011f);
                    }
                    if(troop==Unit.PulseLaserSquad)
                    {
                        // The optics mount to the brow rail above the eyes.
                        Case(Helm,Gunmetal,Mid(1.594f,.126f),new Vector3(.134f,.03f,.021f));
                        Case(Helm,new Surface(0x3f94a4,Metal),Mid(1.594f,.139f),new Vector3(.116f,.018f,.011f));
                    }
                }
                ChinStrap();
                return;
            }
            if(Woodlands)
            {
                for(int side=-1;side<=1;side+=2)
                    HelmFold(coat,Vector3.right*.01f,Vector3.up*.008f,
                        Mid(1.616f,.123f)+Vector3.right*side*.029f,
                        Mid(1.66f,.109f)+Vector3.right*side*.027f,
                        Mid(1.705f,.042f)+Vector3.right*side*.018f,
                        Mid(1.714f,-.025f)+Vector3.right*side*.013f,
                        Mid(1.691f,-.098f)+Vector3.right*side*.023f);
                Feathers(culture==Culture.Aztec?9:5);
                return;
            }
            if(ancient || sabre)
            {
                Visor(Brass,.093f,.031f);
                Nape(finish,.108f,.13f,.082f,false);
                Crest(sabre?Black:Vermilion,sabre);
            }
            else if(eastern)
            {
                Nape(finish,.117f,.135f,japan?.159f:.132f,true);
                if(japan)Forecrest();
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
                    HelmFold(Brass,Vector3.right*.009f,Vector3.forward*.006f,
                        Mid(1.528f,.124f),Mid(1.601f,.133f),Mid(1.657f,.113f),
                        Mid(1.69f,.085f),Mid(pointed?1.728f:1.709f,.042f),
                        Mid(pointed?1.74f:1.717f,-.012f),Mid(1.697f,-.093f),Mid(1.59f,-.132f));
                }
                if(culture==Culture.Frankish)Crest(coat,false);
            }
            if(!light)CheekGuards(finish);
        }

        // A folded or rolled strip with a triangular section. The ridge keeps
        // a silhouette when seen along the original plane of the fabric.
        void HelmFold(Surface dye,Vector3 width,Vector3 ridge,params Vector3[] path)
        {
            int a=0,b=0,c=0;
            for(int i=0;i<path.Length;i++)
            {
                var p=path[i];
                int l=KitPoint(p-width,Helm,dye);
                int m=KitPoint(p+ridge,Helm,dye);
                int r=KitPoint(p+width,Helm,dye);
                if(i==0)Stitch(l,m,r);
                else {Panel(a,l,m,b);Panel(b,m,r,c);Panel(c,r,l,a);}
                a=l;b=m;c=r;
            }
            Stitch(c,b,a);
        }

        void Forecrest()
        {
            var boss=Mid(1.646f,.115f);
            Rod(Helm,Brass,boss,boss+Vector3.forward*.019f,.029f,.024f,8);
            Rod(Helm,Vermilion,boss+Vector3.forward*.017f,boss+Vector3.forward*.024f,.017f,.011f,6);
            for(int side=-1;side<=1;side+=2)
            {
                int[] last=null;
                void Edge(float x,float y,float z,float width,float depth)
                {
                    var centre=boss+new Vector3(side*x,y,z);
                    var blade=new int[4];
                    var normal=new Vector3(-side*y,x,0).normalized;
                    for(int i=0;i<4;i++)
                    {
                        var p=centre+(i==0?normal*width:i==1?Vector3.forward*depth:
                            i==2?-normal*width:Vector3.back*depth);
                        blade[i]=KitPoint(p,Helm,Brass);
                    }
                    if(last==null)Close(blade,false);else Join(last,blade);
                    last=blade;
                }
                Edge(.012f,.004f,.009f,.014f,.008f);
                Edge(.064f,.025f,.014f,.021f,.009f);
                Edge(.098f,.052f,.010f,.017f,.007f);
                Edge(.126f,.093f,.001f,.010f,.005f);
                Edge(.142f,.128f,-.013f,.002f,.002f);
                Close(last,true);
            }
        }

        void CheekGuards(Surface finish)
        {
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 At(float x,float y,float z)=>Mid(y,z)+Vector3.right*(x*side);
                var plate=finish.Pattern==Shell?panels.Finish(Fluted):finish;
                var a=At(.108f,1.599f,-.012f);var b=At(.079f,1.600f,.084f);
                var c=At(.075f,1.529f,.078f);var d=At(.103f,1.516f,-.009f);
                var e=At(.056f,1.466f,.071f);var f=At(.076f,1.475f,.012f);
                var g=At(.102f,1.600f,.041f);var h=At(.099f,1.523f,.037f);
                var k=At(.076f,1.465f,.043f);
                Patch(Helm,plate,a,g,h,d);Patch(Helm,plate,g,b,c,h);
                Patch(Helm,plate,d,h,k,f);Patch(Helm,plate,h,c,e,k);
                var offset=Vector3.right*(side*.006f);
                Patch(Helm,Strap,b,b-offset,c-offset,c);
                Patch(Helm,Strap,c,c-offset,e-offset,e);
                Patch(Helm,trim.Tint(.74f),e,e-offset,k-offset,k);
                Patch(Helm,trim.Tint(.74f),k,k-offset,f-offset,f);
                Rod(Helm,trim,At(.094f,1.566f,.034f),At(.108f,1.566f,.034f),.011f,.008f);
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
            // A convex, leather-lined peak with an eased leading edge.
            Vector3 lastA=default,lastB=default;
            var under=Vector3.down*.006f;
            for(int i=0;i<=8;i++)
            {
                float f=i*.25f-1,bow=1-f*f;
                var a=Mid(1.588f+bow*.012f,.056f+bow*.056f)+Vector3.right*(w*f);
                var b=Mid(1.581f+bow*.009f,.082f+bow*(length+.043f))+Vector3.right*(w*.91f*f);
                if(i>0)
                {
                    Patch(Helm,ink,lastA,lastB,b,a);
                    Patch(Helm,Strap,lastA+under,a+under,b+under,lastB+under);
                    Patch(Helm,ink.Tint(.76f),lastB,lastB+under,b+under,b);
                }
                if(i==0 || i==8)Patch(Helm,ink,a,b,b+under,a+under);
                lastA=a;lastB=b;
            }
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
            int segments=plates?10:14;
            for(int j=0;j<rows;j++)
            {
                int lo=0,hi=0;
                for(int i=0;i<=segments;i++)
                {
                    float a=1.39f+(Tau-2.78f)*i/segments;
                    float s=Mathf.Sin(a),c=Mathf.Cos(a);
                    Vector3 At(float t,float inset)
                    {
                        float flare=t*(.017f+.009f*t)-inset;
                        float scallop=.016f*s*s-.006f*c;
                        return Mid(1.61f-t*(length-scallop),-.007f)+
                            new Vector3(s*(w+flare),0,c*(d+flare));
                    }
                    int n=KitPoint(At((j+1f)/rows,0),Helm,ink);
                    int m=KitPoint(At(j/(float)rows-.043f,.006f),Helm,ink);
                    if(i>0)Panel(lo,n,m,hi);
                    if((plates || !Steppe && Desert && !heavy && !industrial && !modern) && i>0)
                    {
                        var end=points[n];var last=points[lo];
                        var edge=Vector3.down*.007f;
                        Patch(Helm,j==rows-1?accent:trim,last+edge,end+edge,end,last);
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
                var root=Mid(1.619f,-.077f)+Vector3.right*(.078f*f);
                var height=new Vector3(.093f*f,.205f-.051f*Mathf.Abs(f),-.073f);
                var spread=new Vector3(1,-.43f*f,.21f*f);
                var ink=i%2==1?accent:coat;
                int[] last=null;
                for(int j=0;j<5;j++)
                {
                    float t=j*.25f;
                    var centre=root+height*t+Vector3.forward*(.059f*t*(1-t));
                    float w=j==0?.006f:j==4?.0015f:j==3?.017f:.021f;
                    var vane=new int[4];
                    var shade=j<3?ink:i%3==2?Vermilion:Linen;
                    for(int k=0;k<4;k++)
                    {
                        var dir=k==0?spread:k==1?Vector3.forward*.4f:k==2?-spread:Vector3.back*.24f;
                        vane[k]=KitPoint(centre+dir*w,Helm,shade.Finish(Fringe));
                    }
                    if(last!=null)Join(last,vane);
                    last=vane;
                }
                Close(last,true);
            }
        }

        void Crest(Surface ink,bool longTail)
        {
            var p=Mid(1.598f,-.009f);
            bool rome=culture==Culture.Roma;
            int count=rome?16:13;
            // Consecutive tufts share the entire edge. The central ridge is
            // taller than both cheeks of the plume and tapers at the ends.
            Vector3 Fan(float t,int lane)
            {
                float angle=-(rome?.99f:.71f)+2.44f*t;
                float sweep=Mathf.Sin(Mathf.PI*t);
                int level=lane<=3?lane:6-lane;
                float length=(rome?.220f:.208f)+.028f*sweep-.024f*t;
                float r=level==0?.094f:level==1?.144f:level==2?length-.016f:length;
                float x=(lane<3?-1:lane>3?1:0)*(level==0?.013f:level==1?.016f:.016f+.009f*sweep);
                return p+new Vector3(x,Mathf.Cos(angle)*r,-Mathf.Sin(angle)*r);
            }
            for(int i=0;i<count;i++)
            {
                float a=(float)i/count,b=(i+1f)/count;
                var bristle=ink.Finish(Fringe).Tint(i%3==2?.907f:i%3==0?1.051f:.981f);
                for(int k=0;k<6;k++)
                {
                    var dye=k==0 || k==5?Brass:bristle;
                    Patch(Helm,dye,Fan(a,k),Fan(b,k),Fan(b,k+1),Fan(a,k+1));
                }
            }
            for(int t=0;t<=1;t++)
            {
                Patch(Helm,Brass,Fan(t,0),Fan(t,1),Fan(t,5),Fan(t,6));
                Patch(Helm,ink,Fan(t,1),Fan(t,2),Fan(t,4),Fan(t,5));
                Stitch(KitPoint(Fan(t,2),Helm,ink),KitPoint(Fan(t,3),Helm,ink),KitPoint(Fan(t,4),Helm,ink));
            }
            if(longTail)
                HelmFold(ink.Finish(Fringe),Vector3.right*.024f,Vector3.back*.029f,
                    Mid(1.637f,-.171f),Mid(1.583f,-.212f),Mid(1.48f,-.233f),Mid(1.386f,-.214f));
        }
    }
}
