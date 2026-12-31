using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Shared ceremonial attachments for the chest socket. Dimensions are
        // in millimetres about the shoulder line, with +Z towards the wearer's front.
        sealed class CourtDress
        {
            const uint gold=0xd19a43, leaf=0xf4d585, bronze=0x885125, garnet=0xa53738,
                navy=0x25354a, turquoise=0x238e83, blue=0x205b8c, ivory=0xf3e4c7,
                wine=0x772637, violet=0x503052, green=0x1b534f, amber=0xe18d32;

            readonly Form f;
            readonly uint cloth,border,jewel;
            readonly bool fur,fan;
            readonly int petals;

            public CourtDress(Form form,CultureStyle style)
            {
                f=form;
                fur=style is CultureStyle.Manzhou or CultureStyle.Youmu or CultureStyle.Viking
                    or CultureStyle.Slavonic or CultureStyle.WinterCamp;
                fan=style is CultureStyle.Egypt or CultureStyle.Swahili or CultureStyle.Bantu
                    or CultureStyle.Zulu or CultureStyle.Aztec or CultureStyle.Ojibwe;
                petals=fan ? 8 : fur ? 5 : 6;
                (cloth,border,jewel)=style switch
                {
                    CultureStyle.Huaxia or CultureStyle.China => (navy,garnet,turquoise),
                    CultureStyle.Japan or CultureStyle.Roma => (wine,ivory,garnet),
                    CultureStyle.Manzhou or CultureStyle.Slavonic => (garnet,ivory,turquoise),
                    CultureStyle.Egypt => (blue,turquoise,garnet),
                    CultureStyle.India or CultureStyle.Xizang => (garnet,amber,turquoise),
                    CultureStyle.Arab or CultureStyle.Kosher => (blue,ivory,turquoise),
                    CultureStyle.Swahili or CultureStyle.Bantu or CultureStyle.Ojibwe => (wine,amber,blue),
                    CultureStyle.Zulu => (navy,ivory,garnet),
                    CultureStyle.ElfFancy or CultureStyle.Shanhai or CultureStyle.Aztec => (green,turquoise,amber),
                    CultureStyle.Viking or CultureStyle.Youmu or CultureStyle.WinterCamp => (green,ivory,amber),
                    CultureStyle.Frankish or CultureStyle.Aosong or CultureStyle.Corporate => (navy,blue,garnet),
                    CultureStyle.Persepolis or CultureStyle.Western => (violet,blue,turquoise),
                    _ => (wine,navy,blue)
                };
            }

            public void Build(StreetGear kind)
            {
                if(kind==StreetGear.Collar) Mantle();
                else if(kind==StreetGear.Sash) Sash();
                else Medal();
            }

            // Radial metal facets step up from the pin back to an inset stone.
            void Clasp(Vector3 centre,Vector3 normal,float radius)
            {
                var up=Vector3.up;
                var side=Vector3.Cross(up,normal).normalized;
                normal=Vector3.Cross(side,up);
                int sides=petals*2;
                Vector3 Point(int i,float r,float rise)
                {
                    float a=i*(2*Mathf.PI/sides);
                    return centre+radius*(r*(side*Mathf.Sin(a)+up*Mathf.Cos(a))+normal*rise);
                }
                for(int i=0;i<sides;i++)
                {
                    int j=(i+1)%sides;
                    var a=Point(i,i%2==0 ? 1 : .78f,0);
                    var b=Point(j,j%2==0 ? 1 : .78f,0);
                    var c=Point(i,.63f,.23f);
                    var d=Point(j,.63f,.23f);
                    var e=Point(i,.42f,.19f);
                    var g=Point(j,.42f,.19f);
                    f.Tri(a,b,centre-normal*(radius*.44f),-normal,bronze);
                    f.Quad(a,b,d,c,normal,i%2==0 ? gold : leaf);
                    f.Quad(c,d,g,e,normal,i==0 ? ivory : gold);
                    f.Tri(e,g,centre+normal*(radius*.46f),normal,i==sides-1 ? ivory : jewel);
                }
            }

            void Mantle()
            {
                const int sides=40;
                var a=new Vector3[sides];
                var b=new Vector3[sides];
                Vector3[] previous=null;

                // The opening sits inside the neck seam. Each row curves over
                // the shoulders and falls lower at the sternum and spine.
                void Course(uint dye,float width,float front,float back,float y,float drop,float notch=0)
                {
                    var row=previous==a ? b : a;
                    for(int i=0;i<sides;i++)
                    {
                        float angle=i*(2*Mathf.PI/sides),c=Mathf.Cos(angle),s=Mathf.Sin(angle);
                        float dip=drop*c*c+(c>0 ? notch*c*c*c*c : 0);
                        float breadth=1+.36f*s*s*Mathf.InverseLerp(95,194,width);
                        row[i]=new Vector3(s*width,y-dip,c*breadth*(c>0 ? front : back))*.001f;
                    }
                    if(previous!=null)
                        for(int i=0;i<sides;i++)
                        {
                            int j=(i+1)%sides;
                            var outward=new Vector3(row[i].x,.135f,row[i].z);
                            uint colour=fan && dye==cloth && (i&3)==1 ? border : dye;
                            f.Quad(previous[i],row[i],row[j],previous[j],outward,colour);
                        }
                    previous=row;
                }

                float point=fan ? 0 : fur ? 12 : 26;
                Course(bronze,53,48,66,93,1);
                Course(cloth,79,72,87,107,17);
                Course(gold,85,76,92,106,21);
                Course(leaf,89,79,96,104,26);
                Course(border,122,94,111,93,48);
                Course(gold,131,98,114,90,53);
                Course(cloth,178,119,133,91,97,point*.65f);
                Course(cloth,218,131,146,83,129,point);
                Course(gold,226,132,148,81,135,point);
                Course(border,242,135,151,76,153,point);
                Course(leaf,247,136,153,73,159,point);
                Course(gold,248,133,151,68,159,point);

                // Turn the lower edge back towards the tunic. The brocade
                // lining is visible beneath the shoulder as the arm swings.
                Vector3 Facing(Vector3 p) => new Vector3(p.x*.72f,p.y-.026f,p.z*.71f);
                for(int i=0;i<sides;i++)
                {
                    int j=(i+1)%sides;
                    var l=previous[i];
                    var r=previous[j];
                    f.Quad(l,r,Facing(r),Facing(l),Vector3.down,cloth);
                }
                Clasp(new Vector3(0,-.051f-point*.00065f,.132f),Vector3.forward,fan ? .048f : .039f);

                // Sew the pleated back to actual points on the yoke. The hem
                // spreads towards the hips, retaining a matching reverse lining.
                const int half=7;
                float length=fan ? 282 : fur ? 442 : 405;
                void Drape(float t,uint dye,int diamond=0)
                {
                    var row=previous==a ? b : a;
                    for(int i=-half;i<=half;i++)
                    {
                        float u=(float)i/half;
                        float fold=Mathf.Cos(i*Mathf.PI);
                        float y=-97-length*t+u*u*(92-54*t)+fold*6*t;
                        // Leave the hips room to swing below the waistline.
                        float hip=Mathf.Max(0,-y-292);
                        float depth=147+10*t+.48f*hip-(52-48*t*t)*u*u+fold*(9+6*t);
                        float span=218-39*Mathf.Sin(Mathf.PI*t);
                        row[sides/2+i]=new Vector3(span*Mathf.Sin(u*1.17f),y,-depth)*.001f;
                    }
                    for(int i=sides/2-half;i<sides/2+half;i++)
                    {
                        bool edge=i==sides/2-half || i==sides/2+half-1;
                        uint colour=edge && dye==cloth ? border : dye;
                        var l=previous[i];
                        var r=previous[i+1];
                        var h=row[i];
                        var k=row[i+1];
                        if(diamond!=0 && (i==sides/2-1 || i==sides/2))
                        {
                            // Inlay a diamond into the two central pleats.
                            bool left=i<sides/2;
                            if(left==(diamond>0)) (l,r,h,k)=(r,l,k,h);
                            uint stitch=left ? gold : leaf;
                            f.Tri(l,r,k,Vector3.back,diamond>0 ? cloth : stitch);
                            f.Tri(l,k,h,Vector3.back,diamond>0 ? stitch : cloth);
                        }
                        else f.Quad(l,r,k,h,Vector3.back,colour);
                        f.Quad(l,h,k,r,Vector3.forward,edge ? gold : border);
                    }
                    previous=row;
                }
                Drape(.085f,cloth);
                Drape(.25f,cloth,1);
                Drape(.415f,cloth,-1);
                Drape(.88f,cloth);
                Drape(.904f,gold);
                Drape(.974f,border);
                Drape(1,leaf);
            }

            // Lay the sash along the front and back of the coat. The cross
            // section rotates through the shoulder and turns into the waist seam.
            void Sash()
            {
                var a=new Vector3[6];
                var b=new Vector3[6];
                Vector3[] previous=null;
                void Ribbon(float x,float y,float z,float dx,float dy,float dz)
                {
                    var row=previous==a ? b : a;
                    for(int i=0;i<6;i++)
                    {
                        float side=i switch { 0 => -1, 1 => -.89f, 2 => -.72f, 3 => .72f, 4 => .89f, _ => 1 };
                        row[i]=new Vector3(x+dx*side,y+dy*side,z+dz*side)*.001f;
                    }
                    if(previous!=null)
                        for(int i=0;i<5;i++)
                        {
                            uint face=cloth==navy && border==garnet ? border : cloth;
                            uint dye=i==2 ? face : i==1 || i==3 ? leaf : bronze;
                            f.Quad(previous[i],row[i],row[i+1],previous[i+1],Vector3.zero,dye);
                            f.Quad(previous[i],previous[i+1],row[i+1],row[i],Vector3.zero,dye);
                        }
                    previous=row;
                }
                Ribbon(90,-244,105,15,18,-9);
                Ribbon(122,-243,88,10,21,-9);
                Ribbon(145,-241,59,5,24,-7);
                Ribbon(155,-239,26,3,26,-4);
                Ribbon(155,-238,0,2,26,0);
                Ribbon(153,-239,-26,3,26,4);
                Ribbon(144,-241,-55,5,24,8);
                Ribbon(122,-243,-86,10,21,9);
                Ribbon(90,-244,-115,15,18,10);
                Ribbon(54,-216,-122,24,20,8);
                Ribbon(8,-163,-122,29,22,2);
                Ribbon(-39,-100,-119,29,20,-7);
                Ribbon(-83,-33,-113,30,18,-10);
                Ribbon(-121,16,-99,30,17,-8);
                Ribbon(-142,52,-71,34,12,-6);
                Ribbon(-145,80,-36,35,9,-4);
                Ribbon(-145,86,-5,35,8,0);
                Ribbon(-145,78,29,35,9,3);
                Ribbon(-142,49,56,34,12,5);
                Ribbon(-121,16,91,30,17,20);
                Ribbon(-107,-2,108,30,18,22);
                Ribbon(-83,-33,119,30,18,22);
                Ribbon(-39,-100,132,29,20,12);
                Ribbon(-15,-130,144,30,21,5);
                Ribbon(8,-163,135,29,22,-1);
                Ribbon(54,-216,119,24,20,-10);
                Ribbon(90,-244,105,15,18,-9);
                for(int i=-1;i<=1;i+=2)
                {
                    previous=null;
                    Ribbon(90,-244,105,13,0,-8);
                    Ribbon(88+i*18,-296,120-i*8,21,i*5,-12);
                    Ribbon(95+i*26,-351+i*12,149-i*10,23,i*11,-12);
                    Ribbon(96+i*27,-358+i*12,151-i*10,23,i*11,-12);
                }
                Clasp(new Vector3(.092f,-.243f,.11f),new Vector3(.45f,0,.894f),.043f);
            }

            void Medal()
            {
                var top=new Vector3(.099f,-.092f,.110f);
                var foot=new Vector3(.101f,-.141f,.119f);
                var across=new Vector3(.023f,0,-.014f);
                var pin=top-new Vector3(.01f,0,.015f);
                f.Beam(pin-across,pin+across,.012f,.044f,bronze);
                f.Beam(top-across,top+across,.009f,.012f,leaf);
                for(int i=-2;i<2;i++)
                {
                    var a=across*(i*.5f);
                    var b=across*((i+1)*.5f);
                    f.Quad(top+a,top+b,foot+b*.62f,foot+a*.62f,Vector3.forward,i is -2 or 1 ? cloth : border);
                    f.Quad(top+a,foot+a*.62f,foot+b*.62f,top+b,Vector3.back,cloth);
                }
                Clasp(foot,new Vector3(.43f,0,.90f),.032f);
            }
        }
    }
}
