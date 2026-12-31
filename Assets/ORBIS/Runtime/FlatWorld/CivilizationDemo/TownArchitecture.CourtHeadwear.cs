using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // One mesh per culture and office in each street batch. The studio
        // uses the same model, fitted to the wearer's head on channel 242.
        sealed class CourtHeadwear
        {
            const uint gold=0xd9a140, leaf=0xf4d37c, shadow=0x885425, velvet=0x792733,
                silk=0x263343, ink=0x141b29, lapis=0x215387, jade=0x208679, pearl=0xf4e8c7,
                silver=0xbcc8c6, bronze=0xb77339, coral=0xbf4533, moss=0x245652, ochre=0xd1792c,
                plum=0x57314f, flax=0xdfc590, iron=0x434e56, fur=0x503626, sky=0x41b8b3;

            readonly Form f;
            readonly CultureStyle style;
            readonly bool official,sovereign;
            readonly int sides;
            readonly Vector3[] inner,outer;
            Vector3[] last;

            public CourtHeadwear(Form form, StreetGear kind, CultureStyle region)
            {
                f=form;
                style=region;
                official=kind==StreetGear.Cap;
                sovereign=kind==StreetGear.Diadem;
                sides=official?20:32;
                inner=new Vector3[sides];
                outer=new Vector3[sides];
            }

            // The six head fits share a standard opening. Ring dimensions
            // use millimetres. Heights follow the brow, not the world plane.
            void Course(uint dye,float y,float w,float d,float pitch=0,float points=0,float back=0, float tilt=0,
                float roll=0, float phase=0, uint alternate=0)
            {
                var row=last==inner ? outer : inner;
                for(int i=0;i<sides;i++)
                {
                    float a=(2*Mathf.PI/sides)*i,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float h=y+pitch*c+points*(i%4==0?(i%8==0?1:.72f):i%2==0?0:.21f);
                    h+=s*tilt;
                    if(roll!=0) h+=roll*(Mathf.Cos(2*a+phase)-1);
                    row[i]=new Vector3(s*w,h,c*d+back)*.001f;
                }
                if(last!=null)
                    for(int i=0;i<sides;i++)
                    {
                        int k=(i+1)%sides;
                        f.Quad(last[i],last[k],row[k],row[i],Vector3.zero,
                            alternate!=0 && (i&1)==0 ? alternate : dye);
                    }
                last=row;
            }
            void Seal(float y,float z,uint dye)
            {
                var tip=new Vector3(0,y,z)*.001f;
                for(int i=0;i<sides;i++)f.Tri(tip,last[i],last[(i+1)%sides],Vector3.up,dye);
            }
            void Setting(float angle,float height,float size,uint stone)
            {
                var front=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                var right=new Vector3(front.z,0,-front.x);
                var root=new Vector3(front.x*.106f,height,front.z*.121f);
                Vector3 Facet(int i,float r,float lift)
                {
                    float a=i*(Mathf.PI*.25f);
                    return root+size*(front*lift+r*(right*Mathf.Sin(a)+Vector3.up*(1.27f*Mathf.Cos(a))));
                }
                for(int i=0;i<8;i++)
                {
                    var a=Facet(i,1,-.31f);var b=Facet(i+1,1,-.31f);
                    var c=Facet(i,.83f,.26f);var d=Facet(i+1,.83f,.26f);
                    var l=Facet(i,.61f,.33f);var r=Facet(i+1,.61f,.33f);
                    f.Quad(a,b,d,c,front,gold);
                    f.Quad(c,d,r,l,front,leaf);
                    f.Tri(l,r,root+front*(size*.66f),front,i==7?pearl:stone);
                }
            }

            uint BandColour() => style switch
            {
                CultureStyle.Huaxia or CultureStyle.China or CultureStyle.Japan or CultureStyle.Manzhou => 0x283540,
                CultureStyle.Shanhai or CultureStyle.ElfFancy or CultureStyle.Aztec => moss,
                CultureStyle.Germanic or CultureStyle.Aosong or CultureStyle.Corporate => ink,
                CultureStyle.Swahili or CultureStyle.Kosher or CultureStyle.WinterCamp => flax,
                CultureStyle.Viking or CultureStyle.Youmu or CultureStyle.Slavonic => fur,
                CultureStyle.Bantu or CultureStyle.Ojibwe => bronze,
                CultureStyle.Western or CultureStyle.Persepolis => plum,
                CultureStyle.Egypt => 0x195782,
                CultureStyle.Frankish or CultureStyle.Arab => lapis,
                _ => 0x943531
            };

            public void Build()
            {
                Course(ink,-18,75,86,12);
                Course(ink,-19,98,112,12);
                Course(official?silk:shadow,-15,106,121,11);
                Course(official?ink:gold,-9,108,123,10);
                Course(official && style==CultureStyle.Huaxia ? velvet : BandColour(),10,108,123,8);
                Course(gold,15,109,124,8);
                Course(official?ink:leaf,19,106,121,7);

                // Game silhouettes, shared by the street, court and portrait.
                // Officers wear the low version, heirs the open version.
                switch(style)
                {
                    case CultureStyle.Huaxia:
                        if(official){WingedCap(true);return;}
                        if(sovereign)Tablet(); else Petals();
                        break;
                    case CultureStyle.China: Mandarin(); break;
                    case CultureStyle.Japan: Lacquer(); break;
                    case CultureStyle.Manzhou: FurCap(coral); break;
                    case CultureStyle.Xizang: Fan(ochre,jade,coral); break;
                    case CultureStyle.Shanhai: Feathers(jade,leaf,velvet); break;
                    case CultureStyle.Aosong: FoldedBrim(); break;
                    case CultureStyle.Youmu: FurCap(lapis); break;
                    case CultureStyle.WinterCamp: FurCap(fur); break;
                    case CultureStyle.India: Wrapped(ochre,coral); break;
                    case CultureStyle.Arab: Wrapped(pearl,flax); break;
                    case CultureStyle.Kosher: Wrapped(flax,lapis); break;
                    case CultureStyle.Persepolis: Turret(); break;
                    case CultureStyle.Egypt:
                        if(sovereign)Nile(); else SunDisk();
                        break;
                    case CultureStyle.Swahili: Woven(pearl,bronze); break;
                    case CultureStyle.Bantu: Woven(ochre,moss); break;
                    case CultureStyle.Zulu: Woven(coral,ink); break;
                    case CultureStyle.Ojibwe: Feathers(flax,ink,coral); break;
                    case CultureStyle.Aztec: Feathers(sky,jade,ochre); break;
                    case CultureStyle.Roma: Laurel(); break;
                    case CultureStyle.Germanic: Circlet(ink,bronze); break;
                    case CultureStyle.Viking: Circlet(moss,silver); break;
                    case CultureStyle.Slavonic: FurCap(velvet); break;
                    case CultureStyle.Frankish: Lilies(); break;
                    case CultureStyle.Western: Fan(plum,silver,lapis); break;
                    case CultureStyle.Emperor:
                        if(official){WingedCap(false);return;}
                        Arches();
                        break;
                    case CultureStyle.ElfFancy: Fan(moss,pearl,sky); break;
                    case CultureStyle.Corporate: Visor(); break;
                    default: Circlet(silk,gold); break;
                }
                Emblem();
            }

            void Emblem()
            {
                // Cloth caps keep their embroidered bands. Metal crowns carry
                // the weight of stones, plaques or a pair of pendant chains.
                switch(style)
                {
                    case CultureStyle.Ojibwe:
                    case CultureStyle.Swahili:
                    case CultureStyle.Zulu:
                    case CultureStyle.Bantu:
                    case CultureStyle.Roma:
                    case CultureStyle.India:
                        return;
                    case CultureStyle.Japan:
                    case CultureStyle.WinterCamp:
                    case CultureStyle.Manzhou:
                    case CultureStyle.Youmu:
                    case CultureStyle.Slavonic:
                        if(!official)Setting(0,.029f,.013f,style==CultureStyle.Youmu?sky:coral);
                        return;
                    case CultureStyle.Xizang:
                    case CultureStyle.Aztec:
                    case CultureStyle.Shanhai:
                    case CultureStyle.ElfFancy:
                        Setting(0,.019f,sovereign?.022f:.014f,style==CultureStyle.Shanhai?coral:sky);
                        return;
                    case CultureStyle.Germanic:
                    case CultureStyle.Viking:
                        if(!official)Setting(0,.014f,.016f,style==CultureStyle.Viking?ochre:velvet);
                        return;
                    case CultureStyle.Persepolis:
                    case CultureStyle.Arab:
                    case CultureStyle.Kosher:
                        if(!official)Setting(0,.014f,.016f,style==CultureStyle.Arab?jade:lapis);
                        return;
                    case CultureStyle.Corporate:
                        Setting(0,.031f,sovereign?.018f:.013f,leaf);
                        return;
                }
                if(official) Setting(0,.013f,.012f,gold);
                else
                {
                    Setting(0,.012f,.019f,style==CultureStyle.Frankish?lapis:style==CultureStyle.Western?velvet:jade);
                    for(int s=-1;s<=1;s+=2)Setting(s*.7854f,.008f,.011f,pearl);
                }
            }

            static Vector3 Rim(float a, float y, float w=107, float d=122) =>
                new Vector3(w*Mathf.Sin(a), y, d*Mathf.Cos(a))*.001f;

            static Vector3 Radial(float a) => new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));

            // Closed, ridged leaf. Turning the ridge and sweeping the tip
            // makes a laurel, feather or chased metal petal with a real edge.
            void Leaf(Vector3 a, Vector3 b, Vector3 outward, float width, uint light, uint dark)
            {
                var across=Vector3.Cross(b-a,outward).normalized*(width*.001f);
                var middle=a+(b-a)*.44f;
                var left=middle-across;
                var right=middle+across;
                var top=middle+outward*(width*.00042f);
                var back=middle-outward*(width*.00027f);
                var shoulder=a+(b-a)*.74f;
                var l=shoulder-across*.68f;
                var r=shoulder+across*.68f;
                void Facet(Vector3 p, Vector3 q, uint front)
                {
                    f.Tri(p,q,top,outward,front);
                    f.Tri(p,q,back,-outward,dark);
                }
                Facet(a,left,dark);
                Facet(left,l,light);
                Facet(l,b,light);
                Facet(b,r,dark);
                Facet(r,right,dark);
                Facet(right,a,light);
            }

            void Bead(Vector3 p, float radius, uint dye)
            {
                float r=radius*.001f;
                var top=p+Vector3.up*r;
                var bottom=p-Vector3.up*r;
                for(int k=0;k<4;k++)
                {
                    var a=p+Radial(k*Mathf.PI*.5f)*r;
                    var b=p+Radial((k+1)*Mathf.PI*.5f)*r;
                    f.Tri(top,a,b,Vector3.up,dye);
                    f.Tri(bottom,b,a,Vector3.down,dye);
                }
            }

            // Inlaid lozenges sit astride the broadest course of the brow band.
            void Inlay(int n, uint light, uint dark, float w=108, float d=123)
            {
                for(int i=0;i<n;i++)
                {
                    float a=(i+.5f)*2*Mathf.PI/n;
                    float y=1+9*Mathf.Cos(a);
                    Leaf(Rim(a,y-10,w,d),Rim(a,y+10,w,d),Radial(a),8,
                        (i&1)==0 ? light : dark,(i&1)==0 ? dark : light);
                }
            }

            // Cord or twisted fillet. Each side follows the elliptical band.
            void Cord(uint dye, float height, int waves, float rise, float phase, float width=3)
            {
                int n=sides*2;
                Vector3 Point(int i)
                {
                    float a=i*2*Mathf.PI/n;
                    float y=height+9*Mathf.Cos(a)+rise*Mathf.Sin(waves*a+phase);
                    float w=108+1.5f*Mathf.Cos(waves*a+phase);
                    return Rim(a,y,w,w+15);
                }
                var prev=Point(0);
                for(int i=1;i<=n;i++)
                {
                    var current=Point(i);
                    var up=Vector3.up*(width*.001f);
                    var nose=Radial((i-.5f)*2*Mathf.PI/n);
                    var rim=nose*(width*.001f);
                    f.Quad(prev+up,current+up,current+rim,prev+rim,nose,dye);
                    f.Quad(prev+rim,current+rim,current-up,prev-up,nose,dye);
                    prev=current;
                }
            }

            void Fall(int count, float angle, uint gem)
            {
                var p=Rim(angle,18,110,126);
                var end=p+Vector3.down*(count*.013f)+Radial(angle)*.009f;
                f.Beam(p,end,.0035f,.0035f,gold);
                for(int i=1;i<=count;i++)
                    Bead(p+(end-p)*(i/(float)count),i==count?7:5,(i&1)==0 ? pearl : gem);
            }

            void Boss(uint material, uint gem, float y)
            {
                f.Round(0,(y-8)*.001f,0,.022f,.022f,.013f,.7f,material,12);
                Bead(Vector3.up*((y+10)*.001f),12,gem);
            }

            void Dome(uint dye, float summit, float lean=0)
            {
                Course(dye,46,106,119,3);
                Course(dye,summit*.74f,96,108,-2,0,lean*.41f);
                Course(dye,summit*.91f,69,81,0,0,lean*.85f);
                Seal(summit,lean,dye);
            }

            void Petals()
            {
                Dome(velvet,104,-5);
                for(int i=-4;i<=4;i++)
                {
                    float a=i*.26f;
                    var tip=Rim(a*1.19f,132-12*Mathf.Abs(i),128,117);
                    Leaf(Rim(a*.91f,17),tip,Radial(a),20,leaf,gold);
                    Bead(tip,6,i%2==0?pearl:sky);
                }
                for(int s=-1;s<=1;s+=2)Fall(5,s*1.23f,jade);
            }

            void Mandarin()
            {
                Course(ink,40,106,118,6);
                Course(silk,64,100,109,5);
                Course(official?bronze:gold,69,99,108,4);
                Course(ink,sovereign?118:official?89:100,72,78,-4,0,-15);
                Seal(sovereign?124:official?96:107,-15,silk);
                for(int side=-1;side<=1;side+=2)
                {
                    var p=Rim(side*1.92f,27,99,112);
                    Leaf(p,new Vector3(side*(official?.156f:.195f),.045f,-.123f),Vector3.forward,14,silk,ink);
                    f.Beam(new Vector3(side*.068f,.065f,.073f),new Vector3(0,.021f,.123f),.005f,.006f,gold);
                }
            }

            void Lacquer()
            {
                // A narrow lacquer cap folded back over the knot.
                float h=sovereign?150:official?102:126;
                Course(silk,47,102,119,-3);
                Course(ink,69,97,101,-8,0,-9);
                Course(silk,h*.87f,77,77,-10,0,-28);
                Course(ink,h,59,51,-9,0,-37);
                Seal(h+5,-39,silk);
                for(int side=-1;side<=1;side+=2)
                {
                    float x=side*.083f;
                    f.Beam(new Vector3(x,.021f,-.074f),new Vector3(0,.055f,-.126f),.009f,.008f,bronze);
                }
                if(!official)
                {
                    var stalk=new Vector3(0,.047f,-.115f);
                    var tip=new Vector3(0,sovereign?.135f:.091f,sovereign?-.221f:-.188f);
                    Leaf(stalk,tip,new Vector3(0,.8f,.6f),20,silk,ink);
                    f.Beam(stalk,tip,.003f,.003f,gold);
                }
            }

            void FoldedBrim()
            {
                float h=sovereign?116:official?92:104;
                Course(ink,27,114,125);
                Course(silk,34,151,123,roll:-28);
                Course(gold,39,152,123,roll:-28);
                Course(ink,40,145,117,roll:-27);
                Course(silk,38,108,118);
                Dome(silk,h);
                var knot=Rim(-1.24f,64,136,128);
                for(int k=0;k<9;k++)
                {
                    float a=k*Mathf.PI*2/9;
                    Leaf(knot,knot+new Vector3(0,Mathf.Sin(a),Mathf.Cos(a))*.023f,
                        Vector3.left,6,(k&1)==0?pearl:coral,velvet);
                }
            }

            void FurCap(uint cloth)
            {
                bool peak=style==CultureStyle.Youmu;
                bool winter=style==CultureStyle.WinterCamp;
                bool fringe=style==CultureStyle.Manzhou;
                bool velvetCap=style==CultureStyle.Slavonic;
                uint pelt=winter ? 0xb69772 : fringe ? 0x302c2b : fur;
                float h=(peak?150:winter?101:fringe?105:127)-(official?14:sovereign?0:7);
                Course(pelt,22,117,133,4);
                Course(pelt,winter?55:41,118,135,5,4,alternate:winter?0xc2a885u:0x604536u);
                Course(pelt,winter?61:47,109,124,5,4);
                Course(cloth,winter?63:49,106,119,5);
                Course(cloth,h*.81f,peak?58:82,peak?70:95,0,0,0,alternate:fringe?velvet:cloth);
                Course(cloth,h*.96f,peak?26:46,peak?33:55,0,0,0,alternate:fringe?velvet:cloth);
                Seal(h,0,cloth);
                if(winter)
                {
                    for(int side=-1;side<=1;side+=2)
                    {
                        float a=side*1.82f;
                        Leaf(Rim(a,48,112,123),Rim(a,-64,117,125),Radial(a),46,fur,pelt);
                    }
                }
                else if(!official)
                {
                    Boss(gold,fringe?coral:sky,h);
                    if(velvetCap || peak)
                    {
                        for(int i=0;i<8;i++)
                        {
                            float a=i*Mathf.PI*.25f;
                            var p=Rim(a,43+4*Mathf.Cos(a),109,125);
                            var q=Rim(a,h*.81f,peak?59:83,peak?71:96);
                            var r=Rim(a,h*.96f,peak?27:47,peak?34:56);
                            f.Beam(p,q,.005f,.005f,gold);
                            f.Beam(q,r,.005f,.005f,gold);
                            f.Beam(r,Vector3.up*(h*.001f),.005f,.005f,gold);
                            Bead(q,7,velvetCap?pearl:ochre);
                        }
                    }
                }
            }

            void Wrapped(uint cloth, uint stripe)
            {
                bool high=style==CultureStyle.India;
                bool lined=style==CultureStyle.Kosher;
                float rise=high?13:lined?4:9;
                float h=sovereign?126:official?98:113;
                // The top of one fold tucks underneath the next. The seam
                // changes sides as the bundle winds around the head.
                Course(stripe,24,113,127,5,0,0,-5);
                Course(cloth,38,119,131,3,0,0,rise);
                Course(cloth,46,116,128,2,0,0,rise);
                Course(stripe,49,111,126,2,0,0,rise);
                Course(cloth,55,117,130,3,0,0,rise);
                Course(cloth,70,113,124,-1,0,-3,-rise);
                Course(stripe,74,107,119,-1,0,-3,-rise);
                Course(cloth,79,108,120,-2,0,-3,-rise);
                Course(cloth,h*.92f,85,94,-2,0,-5,-rise*.6f);
                Course(cloth,h,57,62,0,0,-6);
                Seal(h+5,-6,cloth);
                if(lined || !high)Cord(lined?gold:ink,2,2,4,0);
                if(high && !official)
                {
                    var pin=Rim(.28f,54,116,131);
                    Leaf(pin,new Vector3(.062f,.18f,.084f),Vector3.forward,17,pearl,flax);
                    Leaf(pin,new Vector3(.098f,.149f,.073f),Vector3.forward,13,sky,jade);
                    Bead(pin,15,jade);
                    f.Beam(Rim(.26f,8),pin,.008f,.009f,gold);
                }
                if(sovereign && !lined)
                    for(int s=-1;s<=1;s+=2)Fall(4,s*1.14f,high?jade:lapis);
            }

            void Woven(uint yarn, uint weave)
            {
                bool wide=style==CultureStyle.Zulu, taper=style==CultureStyle.Bantu;
                float h=(wide?111:taper?128:95)+(official?-12:sovereign?8:0);
                float w=wide?151:taper?85:104,d=w+14;
                Course(yarn,29,109,124,4);
                Course(yarn,h-30,w,d);
                Course(weave,h-25,w+1,d+1);
                Course(weave,h-13,w+2,d+2,alternate:pearl);
                Course(weave,h-8,w+2,d+2);
                Course(yarn,h,w,d);
                Course(wide?ink:yarn,h+2,w-16,d-16);
                Course(yarn,h+1,w*.51f,d*.51f);
                Seal(h+6,0,yarn);
                Inlay(official?10:16,wide?pearl:yarn,wide?coral:weave);
                if(taper && !official)
                {
                    var p=Vector3.up*(h*.001f);
                    for(int i=0;i<3;i++)
                        Leaf(p,p+new Vector3((i-1)*.044f,.069f,-.067f),Vector3.forward,15,i==1?leaf:coral,velvet);
                }
            }

            void Turret()
            {
                float h=sovereign?141:official?104:116;
                Course(lapis,48,106,118,3);
                Course(lapis,h-48,104,114,alternate:0x2e6498);
                Course(gold,h-40,108,118);
                Course(leaf,h-17,109,119,1,official?0:24);
                Course(shadow,h-17,103,113,1,official?0:24);
                Course(plum,h-21,97,108);
                Course(plum,h-8,75,81);
                Seal(h+3,0,plum);
                for(int i=0;i<12;i++)
                {
                    float a=i*Mathf.PI/6;
                    Leaf(Rim(a,23+5*Mathf.Cos(a)),Rim(a,h-36,108,117),Radial(a),12,leaf,gold);
                }
            }

            void SunDisk()
            {
                Dome(lapis,official?93:109);
                Inlay(16,sky,leaf);
                if(official)return;
                var pin=Rim(0,72,97,116);
                Bead(pin,24,coral);
                f.Beam(Rim(0,17),pin,.009f,.01f,gold);
                for(int s=-1;s<=1;s+=2)
                {
                    for(int k=0;k<4;k++)
                        Leaf(pin,new Vector3(s*(.098f+.008f*k),.036f+.021f*k,.088f),
                            Vector3.forward,10,k%2==0?leaf:sky,k%2==0?gold:jade);
                    Fall(6,s*1.23f,lapis);
                }
            }

            void Feathers(uint feather, uint lower, uint tip)
            {
                bool tall=style==CultureStyle.Aztec, pair=style==CultureStyle.Ojibwe;
                Dome(pair?fur:tall?jade:plum,official?90:103);
                Inlay(16,pearl,tall?jade:coral);
                if(pair)
                {
                    var p=Rim(1.57f,18,109,124);
                    var q=new Vector3(.154f,official?.128f:sovereign?.18f:.152f,-.095f);
                    Leaf(p,q,new Vector3(.87f,0,.5f),23,feather,lower);
                    if(!official)Leaf(p,q+new Vector3(.003f,-.041f,-.069f),Vector3.right,19,tip,velvet);
                    if(sovereign)Fall(4,1.29f,sky);
                    Bead(p,9,gold);
                    return;
                }
                // A pair of broad swept temple fans, or a radiating array
                // across the brow with a short contrasting tip on each vane.
                int count=official?3:sovereign?7:5;
                for(int i=-count;i<=count;i++)
                {
                    float a=i*(tall?.165f:.201f),u=i/(float)count;
                    float h=(official?111:sovereign?176:149)-(tall?77:24)*u*u;
                    var root=Rim(a,18,104,119);
                    var end=Rim(a*1.33f,h,official?125:185,tall?83:109);
                    if(!tall)end.z-=.102f*u*u;
                    var n=Radial(a*.74f);
                    Leaf(root,end,n,19,i%2==0?feather:leaf,lower);
                    if(!official)
                    {
                        var high=end+(end-root)*.14f;
                        Leaf(end-(end-root)*.13f,high,n,10,i%2==0?tip:feather,leaf);
                    }
                }
            }

            void Laurel()
            {
                Dome(official?fur:velvet,official?87:sovereign?105:94,-9);
                // Laurel stems meet at the nape. Leaves point toward the brow.
                for(int side=-1;side<=1;side+=2)
                {
                    int n=official?8:12;
                    for(int k=0;k<n;k++)
                    {
                        float a=side*(Mathf.PI-(k+.35f)*Mathf.PI/n);
                        float y=12+9*Mathf.Cos(a);
                        var root=Rim(a,y,106,121);
                        var outward=Radial(a);
                        var end=Rim(a-side*.31f,y+(official?26:40),115,129);
                        Leaf(root,end,outward,13,official?jade:leaf,official?moss:gold);
                        if(!official)
                            Leaf(root,Rim(a-side*.28f,y-8,116,132),outward,9,leaf,bronze);
                    }
                }
                if(sovereign)Cord(gold,3,4,2,0);
                if(!official)
                {
                    var knot=Rim(Mathf.PI,0);
                    for(int s=-1;s<=1;s+=2)
                        Leaf(knot,new Vector3(s*.029f,-.048f,-.136f),Vector3.back,11,velvet,coral);
                }
            }

            void Circlet(uint cloth, uint trim)
            {
                bool braid=style==CultureStyle.Viking;
                bool plates=style==CultureStyle.Germanic;
                Dome(cloth,official?93:sovereign?116:105,braid?-19:0);
                if(braid)
                {
                    Cord(trim,1,8,7,0,3);
                    Cord(gold,1,8,7,Mathf.PI,3);
                }
                else Inlay(official?10:16,leaf,trim);
                if(!official && (braid || plates))
                    for(int i=0;i<8;i++)
                    {
                        float a=i*Mathf.PI*.25f;
                        float h=(sovereign?76:59)+17*Mathf.Cos(a);
                        Leaf(Rim(a,10),Rim(a,h,plates?113:101,plates?130:116),Radial(a),plates?31:18,
                            i%2==0?leaf:trim,plates?gold:iron);
                        Bead(Rim(a,30,109,123),7,i%2==0?ochre:pearl);
                    }
                if(sovereign)Boss(trim,gold,braid?113:116);
            }

            void Fan(uint ground, uint trim, uint gem)
            {
                bool tall=style==CultureStyle.Xizang;
                bool temple=style==CultureStyle.ElfFancy;
                Dome(ground,official?91:106,temple?-12:0);
                for(int i=-4;i<=4;i++)
                {
                    float a=i*.355f;
                    float height=(official?70:sovereign?132:108)
                        -(temple?42:68)*Mathf.Abs(i*.25f)+(i%2==0?19:0);
                    if(temple)height+=i*i*3.7f;
                    if(official)height=Mathf.Max(35,height*.67f);
                    var start=Rim(a,14,104,119);
                    var tip=Rim(a*(temple?1.57f:1.09f),height,temple?163:124,temple?119:129);
                    Leaf(start,tip,Radial(a),tall?30:17,trim,tall?gold:iron);
                    if(!official)Bead(tip,tall?10:6,gem);
                }
                if(tall && !official)
                    for(int s=-1;s<=1;s+=2)Fall(6,s*1.19f,sky);
            }

            void Lilies()
            {
                Dome(lapis,official?94:sovereign?117:103);
                if(official){Cord(leaf,1,8,7,0);return;}
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI*.25f;
                    float y=12+8*Mathf.Cos(a);
                    var p=Rim(a,y);
                    var n=Radial(a);
                    Leaf(p,Rim(a,y+((i&1)==0?70:48),113,128),n,15,leaf,gold);
                    for(int side=-1;side<=1;side+=2)
                        Leaf(p,Rim(a+side*.22f,y+29,117,133),n,10,leaf,gold);
                    Bead(Rim(a,y+17,113,128),6,pearl);
                }
                if(sovereign)Boss(gold,sky,117);
            }

            void Visor()
            {
                Course(silk,34,110,124,5);
                Course(ink,42,119,132,6);
                Course(silk,63,128,140,15);
                Course(iron,75,125,138,19);
                Course(silk,78,117,128,19);
                Seal(93,0,silk);
                Vector3 Peak(int i,int band)
                {
                    float u=i/10f;
                    return Rim(u*1.31f,6-12*u*u-(band==0?0:9),
                        band==0?99:117,band==0?110:band==1?178:183);
                }
                for(int i=-10;i<10;i++)
                    for(int t=0;t<2;t++)
                        f.Quad(Peak(i,t),Peak(i+1,t),Peak(i+1,t+1),Peak(i,t+1),
                            Vector3.up,t==0?ink:official?bronze:gold);
                if(!official)Cord(leaf,6,2,2,0);
                if(sovereign)Inlay(16,leaf,gold);
            }

            void WingedCap(bool court)
            {
                Course(silk,43,105,119,3);
                Course(silk,70,98,111,-5,0,-4);
                Course(silk,court?101:88,83,91,-13,0,-14);
                Course(ink,court?111:95,67,75,-13,0,-16);
                Seal(court?117:100,-16,silk);
                Setting(0,.013f,.013f,gold);
                if(court)
                {
                    // Each wing has a pitched ridge and narrows to a swept tip.
                    for(int side=-1;side<=1;side+=2)
                    {
                        Vector3 Wing(int station,int lane)
                        {
                            float reach=station==0?.072f:station==1?.138f:station==2?.208f:.235f;
                            float breadth=station==0?.022f:station==1?.019f:station==2?.014f:.003f;
                            float y=station==0?.031f:station==1?.033f:station==2?.049f:.062f;
                            float z=-.028f-reach*reach;
                            return new Vector3(side*reach,y+(lane==0?breadth:lane==2?-breadth:0),
                                z+(lane==1?.008f:lane==3?-.008f:0));
                        }
                        for(int i=0;i<3;i++)
                        for(int k=0;k<4;k++)
                        {
                            int next=(k+1)%4;
                            f.Quad(Wing(i,k),Wing(i,next),Wing(i+1,next),Wing(i+1,k),
                                k<2?Vector3.forward:Vector3.back,k==0?silk:ink);
                        }
                        f.Quad(Wing(3,0),Wing(3,1),Wing(3,2),Wing(3,3),side*Vector3.right,gold);
                    }
                }
            }

            void Nile()
            {
                Course(lapis,48,109,121);
                Course(gold,56,110,121);
                Course(lapis,87,97,105,0,0,-5);
                Course(lapis,112,65,79,0,0,-8);
                Seal(122,-8,lapis);
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 Fold(int j,int k)
                    {
                        float t=j/9f;
                        float x=.093f+.031f*Mathf.Sin(t*2.64f)+.01f*t;
                        float z=.071f+(t-.18f)*.036f-.045f*k;
                        return new Vector3(side*(x+(k==0?-.019f:k==1?.011f:.019f)),
                            .046f-t*.233f-.004f*k,z);
                    }
                    for(int j=0;j<9;j++)
                    for(int k=0;k<4;k++)
                        f.Quad(Fold(j,k),Fold(j,k+1),Fold(j+1,k+1),Fold(j+1,k),side*Vector3.right,
                            j==8?leaf:(j&1)==0?lapis:gold);
                }
                f.Beam(new Vector3(0,.012f,.118f),new Vector3(0,.102f,.112f),.014f,.011f,gold);
                f.Round(0,.082f,.114f,.018f,.019f,.041f,.54f,leaf,8);
            }

            void Tablet()
            {
                Course(silk,57,105,117);
                Course(silk,99,89,103,-7);
                Seal(103,0,ink);
                // A lacquer board with gilt edges, raised back and seven
                // suspended jade-and-pearl strands clear of the eyebrows.
                Vector3 Board(float x,float y,float z)=>new(x,y-z*.081f,z);
                void Panel(float bottom,float top,float w,float d,uint dye)
                {
                    var a=Board(-w,bottom,-d);var b=Board(w,bottom,-d);
                    var c=Board(w,bottom,d);var h=Board(-w,bottom,d);
                    var up=Vector3.up*(top-bottom);
                    f.Quad(a,b,c,h,Vector3.down,dye);
                    f.Quad(a+up,b+up,c+up,h+up,Vector3.up,dye);
                    f.Quad(a,b,b+up,a+up,Vector3.back,dye);
                    f.Quad(b,c,c+up,b+up,Vector3.right,dye);
                    f.Quad(c,h,h+up,c+up,Vector3.forward,dye);
                    f.Quad(h,a,a+up,h+up,Vector3.left,dye);
                }
                Panel(.093f,.104f,.121f,.156f,ink);
                Panel(.104f,.108f,.122f,.157f,gold);
                Panel(.108f,.113f,.118f,.153f,silk);
                for(int i=-3;i<=3;i++)
                {
                    float x=i*.034f;
                    float baseY=-.006f+.003f*Mathf.Abs(i);
                    f.Beam(Board(x,.098f,.151f),new Vector3(x,baseY,.151f),.003f,.003f,gold);
                    for(int j=0;j<4;j++)
                        f.Round(x,baseY+j*.021f,.151f,.0054f,.0054f,.012f,.75f,(j&1)==0?jade:pearl,5);
                }
            }

            void Arches()
            {
                float peaks=sovereign?45:33;
                Course(gold,30,108,123,6,peaks*.24f);
                Course(gold,38,113,127,4,peaks);
                Course(leaf,41,112,126,4,peaks);
                Course(shadow,37,103,117,4,peaks);
                Course(shadow,35,95,109,4);
                Course(velvet,70,90,100);
                Course(velvet,sovereign?105:88,63,72);
                Seal(sovereign?118:98,0,velvet);
                for(int k=0;k<8;k++)
                {
                    float a=k*(Mathf.PI*.25f);
                    float h=.038f+peaks*((k&1)==0?.001f:.00072f)+.004f*Mathf.Cos(a);
                    f.Round(.108f*Mathf.Sin(a),h,.122f*Mathf.Cos(a),.008f,.008f,.013f,.67f,pearl,6);
                    if(sovereign && (k&1)==0)
                        f.Beam(new Vector3(.10f*Mathf.Sin(a),h-.016f,.112f*Mathf.Cos(a)),
                            new Vector3(0,.121f,0),.011f,.009f,gold);
                }
                if(sovereign)
                {
                    f.Round(0,.108f,0,.026f,.026f,.017f,.65f,gold,12);
                    f.Round(0,.124f,0,.014f,.014f,.018f,.71f,leaf,8);
                }
            }
        }
    }
}
