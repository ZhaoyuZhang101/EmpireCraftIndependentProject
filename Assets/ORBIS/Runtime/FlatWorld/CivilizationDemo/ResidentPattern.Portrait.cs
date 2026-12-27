using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        // From chin to crown: height, half breadth, anterior, posterior,
        // projection of the nasal ridge and its half width, in millimetres.
        // The bridge, nostrils and lips are part of one continuous surface.
        readonly struct Section
        {
            public readonly float Y,W,Front,Back,Nose,NasalWidth;
            public Section(int y,int w,int front,int back,int nose=0,int width=10)
            {Y=y;W=w;Front=front;Back=back;Nose=nose;NasalWidth=width;}
        }
        static readonly Section[] Head={
            new(1438,22,70,26), new(1445,39,87,-1), new(1457,55,91,-23),
            new(1471,64,91,-40), new(1482,69,93,-53), new(1487,71,93,-58),
            new(1492,72,94,-63), new(1502,74,94,-73), new(1509,75,94,-79,7,13),
            new(1515,76,94,-82,16,14),new(1520,77,94,-85,20,11),new(1526,78,94,-87,18,10),
            new(1538,79,95,-90,11,9),new(1551,79,93,-93,9,10),new(1563,78,96,-94,6,13),
            new(1574,78,99,-95,2,16),new(1592,80,96,-94),
            new(1615,78,90,-88),new(1637,68,74,-78),new(1655,50,52,-61),
            new(1665,32,30,-40),new(1670,12,10,-16)
        };
        // Denser sampling across the centre of the face, particularly the
        // nose, without paying that cost on the back of every head.
        static readonly float[] Profile={0,.058f,.114f,.183f,.27f,.369f,.48f,.61f,.77f,.96f,1.17f,
            1.57f,1.95f,2.38f,2.78f,Mathf.PI};

        static float Bell(float x)=>Mathf.Exp(-x*x);

        Vector3 HeadPoint(float height,float s,float c,bool sculpt)
        {
            int upper=1;
            while(upper<Head.Length-1 && Head[upper].Y<height)upper++;
            var a=Head[upper-1];var b=Head[upper];
            float t=Mathf.InverseLerp(a.Y,b.Y,height);
            float jaw=Mathf.Clamp01((1530-height)/85);
            float breadth=Mathf.Lerp(a.W,b.W,t)*(female?1.003f:1.052f);
            float chin=shape==1?-.052f:shape==2?.053f:0;
            breadth*=1+(chin-(female?.054f:0))*jaw;
            if(service)
            {
                // Stronger masseter and a slightly wider zygomatic arch.
                // Keep the painted eye and lip landmarks in bind coordinates.
                breadth*=1.028f+jaw*(female?.034f:shape==2?.125f:.087f);
            }
            float front=Mathf.Lerp(a.Front,b.Front,t),back=Mathf.Lerp(a.Back,b.Back,t);
            float x=Ease(s,.055f)*breadth;
            float z=(front+back+(front-back)*Ease(c,c>0?.224f:.03f))*.5f;
            float y=height+Mathf.Max(0,1-c)*10*jaw;
            if(c>0 && sculpt)
            {
                float nose=Mathf.Lerp(a.Nose,b.Nose,t);
                float bridge=Mathf.Lerp(a.NasalWidth,b.NasalWidth,t);
                float cheek=Mathf.Abs(x);
                if(service)
                {
                    float brow=Bell((height-1565)/8)*Bell((cheek-31)/22);
                    z+=brow*(female?2:3.5f);
                    z+=Bell((height-1457)/11)*Bell(cheek/20)*(shape==0?4:2);
                    z-=Bell((height-1494)/19)*Bell((cheek-36)/9)*(shape==1?3:1.2f);
                    z+=Bell((height-1530)/9)*Bell((cheek-48)/15)*2.2f;
                    bridge*=shape==2?1.24f:1.065f;
                }
                z+=nose*(female?.84f:shape==1?1.07f:1)*Bell(x/bridge);
                z+=2.4f*Bell((cheek-42)/16)*Bell((height-1534)/13);
                z-=3.3f*Bell((cheek-32)/18)*Bell((height-1551)/11);
                z-=2*Bell((cheek-52)/18)*Bell((height-1486)/23);
                z+=3*Bell((cheek-12)/5)*Bell((height-1514)/4);
                z-=jaw*Mathf.Max(0,cheek-12)*.12f;
                z+=Bell(x/21)*(2*Bell((height-1483)/3)+2*Bell((height-1492)/3));
            }
            return new Vector3(Centre+x*.001f,y*.001f,z*.001f);
        }

        // The vertex shader shears an asymmetric part to either side.
        // Reserve that clearance above the temples, leave the brow alone,
        // and sink only the hairline root into the same fitted scalp.
        static Vector3 Scalp(Vector3 p,float front)
        {
            float start=1.562f+.034f*Mathf.Clamp01((front-.27f)*1.76f);
            float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((p.y-start)*20));
            float crown=Mathf.Clamp01((p.y-1.596f)*19);
            p.x=Centre+(p.x-Centre)*(1-.238f*t);
            p.z*=1-.181f*t;
            // The lowest brush cut can compress the crown another 11 mm.
            // Leave clearance across the whole cap, including the top fan.
            p.y-=.029f*crown;
            return p;
        }

        void Portrait()
        {
            int count=close?(Profile.Length-1)*2:10;
            int[] previous=null;
            for(int k=0;k<Head.Length;k++)
            {
                if(close && k==Head.Length-2)continue; // Covered by the crown.
                if(service && k>17)continue; // The duty headdress covers the scalp.
                if(!close && k!=1 && k!=7 && k!=14 && k!=17 && k!=20)continue;
                var row=new int[count];
                for(int j=0;j<count;j++)
                {
                    int i=j<=count/2?j:count-j;
                    float a=close?Profile[i]:Tau*i/count;
                    var p=HeadPoint(Head[k].Y,Mathf.Sin(a)*(j>count/2?-1:1),Mathf.Cos(a),close);
                    p=Scalp(p,Mathf.Cos(a));
                    var uv=p-Vector3.right*Centre;
                    row[j]=Point(p,242,Face,2,uv);
                }
                if(previous!=null)Join(previous,row);else Close(row,false);
                previous=row;
            }
            Close(previous,true);
            if(close)for(int side=-1;side<=1;side+=2)
            {
                // Shallow helix, antihelix and lobe, attached behind the jaw.
                int[] rim=null;
                for(int k=0;k<4;k++)
                {
                    int[] r=new int[8];
                    for(int i=0;i<r.Length;i++)
                    {
                        float angle=Tau*i/r.Length,s=Mathf.Sin(angle),c=Mathf.Cos(angle);
                        float w=k==0?.68f:k==1?1:k==2?.79f:.51f;
                        float y=1.533f+s*.027f*w;
                        var p=new Vector3(Centre+side*((k==0?.064f:k==1?.082f:k==2?.087f:.082f)+s*.004f),
                            y,.010f-side*c*.015f*w-s*.007f);
                        r[i]=Point(p,242,Skin,2,new Vector3(c,y,s));
                    }
                    if(k==0)Close(r,false);else Join(rim,r);
                    rim=r;
                }
                Close(rim,true);
            }
            if(service)FieldHair();
            else Haircut();
        }

        // Hair is visible only below the duty headdress. The nape follows
        // the skull, with shorter military cuts and swept-back temple locks.
        void FieldHair()
        {
            bool shortCut=modern||industrial||powder;
            bool longCut=!shortCut&&(female||Nordic||Woodlands||Steppe||early);
            int n=22;
            int[] last=null;
            for(int j=0;j<4;j++)
            {
                float t=j/3f;
                int[] row=new int[n];
                for(int i=0;i<n;i++)
                {
                    float a=Tau*i/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float sideburn=Bell((c-.439f)/.154f);
                    float back=Mathf.Max(0,-c);
                    float edge=1525+75*Mathf.Clamp01((c-.36f)*2.72f)
                        -(longCut?67:shortCut?13:34)*back-31*sideburn
                        +4*Mathf.Cos(9*a+shape);
                    float height=Mathf.Lerp(edge,1623,t);
                    var p=HeadPoint(height,s,c,false);
                    float d=(j==0?-.002f:j==3?.002f:.009f)+back*(longCut?.027f:shortCut?.002f:.01f);
                    p+=new Vector3(s*d,0,c*d);
                    if(back>0 && j<3)p.z=Mathf.Min(p.z,-(.059f+d)*back);
                    row[i]=Point(p,Helm,Hair,5,new Vector3(s,p.y,c));
                }
                if(last!=null)Join(last,row);
                last=row;
            }
            Close(last,true);
        }

        void Haircut()
        {
            int count=close?26:10;
            int part=shape==1?-1:1;
            bool coil=culture==Culture.Bantu||culture==Culture.Zulu||culture==Culture.Swahili;
            bool drape=female && shape!=2;
            int[] last=null;
            int steps=close?7:3;
            for(int j=0;j<=steps;j++)
            {
                float t=(float)j/steps;
                var row=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float wave=Mathf.Cos(a*(coil?12:7)+t*3);
                    float parting=Bell((s*part+.34f)/.17f)*Mathf.Max(c,0);
                    float edge=1524+78*Mathf.Clamp01((c-.37f)*2.6f)+Mathf.Min(0,c)*(drape?47:22);
                    edge+=5*wave+parting*10-21*Bell((c-.45f)/.097f);
                    if(shape==1 && c>.67f)edge-=12*Mathf.Max(0,part*s+.4f);
                    float lift=1-(1-t)*(1-t);
                    float h=Mathf.Lerp(edge,1670,lift);
                    var p=HeadPoint(h,s,c,false);
                    if(j==0)p=Scalp(p,c);
                    float volume=(coil?15:9)+wave*(coil?3:1.45f);
                    float zOffset=drape?.013f:.004f;
                    float billow=Mathf.Sin(Mathf.PI*t);
                    float rad=(j==0?-2:volume+(shape==2?1:6)*billow)*.001f;
                    if(j==0)p.y+=.003f;
                    p.x+=s*rad*(1-t*.78f)+part*.007f*lift;
                    p.z+=c*rad*(1-t*.72f)-zOffset*Mathf.Max(0,-c)*(1-t);
                    p.y+=lift*(service?.005f:coil?.026f:shape==2?.011f:.018f)+s*part*.008f*billow-parting*.006f*billow;
                    row[i]=Point(p,242,Hair,5,new Vector3(s,p.y,c));
                }
                if(last!=null)Join(last,row);
                last=row;
            }
            Close(last,true);
            if(!service)DressHair();
            if(!close || service)return;
            // Tapered temple and fringe ribbons emerge along a side part,
            // each changing both width and twist from the root to the tip.
            for(int side=-1;side<=1;side+=2)
            {
                int locks=coil?3:4;
                for(int k=0;k<locks;k++)
                {
                    float angle=.28f+k*.34f;
                    int[] prev=null;
                    for(int l=0;l<5;l++)
                    {
                        float t=l*.25f;
                        float angleAt=side*(angle+.38f*t)-.18f*part*(1-t);
                        float low=1593-(shape==1?9:0)+4*k-Mathf.Max(0,k-1)*31;
                        if(k==3)low=female?1491:1516;
                        if(coil)low+=12;
                        float ht=Mathf.Lerp(1642,low,t);
                        var piece=new int[4];
                        for(int j=0;j<piece.Length;j++)
                        {
                            float theta=j*Tau/piece.Length;
                            float w=.21f*(1-t*t*.95f);
                            float offset=angleAt+Mathf.Sin(theta)*w;
                            float u=Mathf.Sin(offset),v=Mathf.Cos(offset);
                            var p=HeadPoint(ht,u,v,false);
                            float distance=.007f+.004f*Mathf.Sin(Mathf.PI*t)+.005f*Mathf.Cos(theta)*(1.08f-t)-.007f*(1-t);
                            p.x+=u*distance;p.z+=v*distance;
                            piece[j]=Point(p,242,38,5,new Vector3(u,p.y,v));
                        }
                        if(l==0)Close(piece,true);else Join(piece,prev);
                        prev=piece;
                    }
                    Close(prev,false);
                }
            }
            // Tied hair flows down the back from the nape. A short style has
            // no tail. Headwear and the uniform hide the tie in all passes.
            if(female || (int)culture<=8)
            {
                float length=female?(shape==0?.183f:shape==1?.241f:.125f):.099f;
                int[] row=null;
                for(int j=0;j<=6;j++)
                {
                    float t=j/6f,w=j==6?.027f:j==5?.021f:.045f-.035f*(1-t)*(1-t);
                    float y=1.617f-length*(1-t),z=-.080f-.059f*Mathf.Sin(2.65f*(1-t));
                    float x=Centre+part*(1-t)*.027f;
                    int kind=j==4?Ribbon:Lock;
                    row=Band(8,242,kind,j==4?13:5,x,y,z,w,w*.69f,previous:row);
                    if(j==0)Close(row,false);
                }
                Close(row,true);
            }
        }

        // The hair comes off the temples in two tapered, twisting plaits.
        // A second arrangement sweeps a single folded lock over a hairpin.
        // These share the head joint and an identity selects the arrangement
        // in every camera/ink/shadow pass without building more mesh batches.
        void DressHair()
        {
            int rings=close?8:4, strands=close?6:4;
            for(int side=-1;side<=1;side+=2)
            {
                int[] last=null;
                for(int j=0;j<=rings;j++)
                {
                    float t=(float)j/rings;
                    float layer=Mathf.Sin(t*Mathf.PI);
                    float edge=female?.106f:.091f;
                    float dx=Mathf.Lerp(edge,.066f,t*t)+.007f*Mathf.Sin(12*t);
                    float z=-.016f+.072f*(1-t)-.019f*layer;
                    float y=1.376f+.224f*t;
                    float w=.007f+.015f*layer+.012f*t;
                    var row=new int[strands];
                    for(int i=0;i<strands;i++)
                    {
                        float a=Tau*i/strands+side*.54f*j;
                        var q=new Vector3(Centre+side*dx+w*Mathf.Sin(a),y,z+w*.91f*Mathf.Cos(a));
                        row[i]=Point(q,242,35,5,new Vector3(side,t,Mathf.Cos(a)));
                    }
                    if(last==null)Close(row,false);else Join(last,row);
                    last=row;
                }
                Close(last,true);
            }
            // A continuous reverse fold with both feet gathered at the
            // crown. No separate spherical bun or balls threaded onto a tail.
            int bends=close?10:6;
            int[] previous=null;
            for(int j=0;j<=bends;j++)
            {
                float t=j/(float)bends, a=(t-.5f)*Mathf.PI*1.49f;
                float s=Mathf.Sin(a),c=Mathf.Cos(a);
                var centre=new Vector3(Centre+.041f*s,1.676f+c*.046f,-.041f+.018f*s);
                var row=new int[strands];
                for(int i=0;i<strands;i++)
                {
                    float theta=i*Tau/strands;
                    float width=.018f+.009f*Mathf.Max(0,c);
                    var q=centre+new Vector3(s,c,0)*(.019f*Mathf.Sin(theta))+
                        Vector3.forward*(width*Mathf.Cos(theta));
                    row[i]=Point(q,242,36,5,new Vector3(s,t,Mathf.Cos(theta)));
                }
                if(previous==null)Close(row,false);else Join(previous,row);
                previous=row;
            }
            Close(previous,true);
            // Slender carved pin with a flattened, flared finial.
            if(!close)return;
            previous=null;
            for(int k=0;k<4;k++)
            {
                float u=k==0?-.079f:k==1?.055f:k==2?.079f:.094f;
                float r=k<2?.004f:k==2?.012f:.006f;
                var row=new int[5];
                for(int j=0;j<row.Length;j++)
                {
                    float a=j*Tau/row.Length;
                    var q=new Vector3(Centre+u,1.682f+.199f*u+r*Mathf.Cos(a),-.042f+r*Mathf.Sin(a));
                    row[j]=Point(q,242,37,13,new Vector3(u,q.y,q.z));
                }
                if(previous==null)Close(row,false);else Join(previous,row);
                previous=row;
            }
            Close(previous,true);
        }

        // Tailor a single folded sheet from its underside to its crown.
        // Both LODs follow the same head socket, brim and outer profile.
        // The last two channels control hand-made tilt and brim deflection.
        void Headwear()
        {
            bool wrap=culture is Culture.India or Culture.Arab or Culture.Persepolis or Culture.Swahili;
            bool wool=culture is Culture.Youmu or Culture.WinterCamp or Culture.Manzhou
                or Culture.Xizang or Culture.Viking or Culture.Slavonic;
            bool straw=culture is Culture.Huaxia or Culture.Japan or Culture.Shanhai or
                Culture.China or Culture.Aosong or Culture.Ojibwe;
            bool woven=culture is Culture.Bantu or Culture.Zulu or Culture.Aztec or Culture.Egypt;
            bool cap=culture is Culture.Kosher or Culture.Roma or Culture.Germanic
                or Culture.Frankish or Culture.Emperor;
            int count=close?12:8;
            int tint=straw || woven?10:wrap?16:7;
            int[] row=null;
            void Course(float y,float w,float d,float slope=0,float wave=0,float brim=0,float lean=0)
            {
                var strip=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count, s=Mathf.Sin(a), c=Mathf.Cos(a);
                    float hem=slope*s+wave*(2*c*c-1);
                    var vertex=new Vector3(Centre+w*Ease(s,.068f)+lean,y+hem,d*Ease(c,.063f)-.004f);
                    strip[i]=Point(vertex,242,Hat,tint,new Vector3(s*brim,y+hem,c*brim));
                }
                if(row!=null)Join(row,strip);
                row=strip;
            }
            int dialect=(int)culture%4;
            float side=shape==1?1:-1;
            Course(1.614f,.091f,.101f);
            if(straw)
            {
                float width=culture==Culture.Japan?.196f:culture==Culture.Ojibwe?.171f:.221f;
                width+=.008f*shape;
                Course(1.596f,width,width*.94f,0,.006f,1);
                Course(1.607f,width+.003f,width*.944f,0,.006f,1);
                if(close)Course(1.624f,width-.016f,width*.94f-.016f,0,.004f,.81f);
                Course(1.686f,.115f,.126f);
                if(close)Course(1.735f,.057f,.061f);
                Course(1.764f-.009f*dialect,.031f,.032f);
            }
            else if(wrap)
            {
                float tilt=side*(.018f+.002f*dialect);
                Course(1.613f,.128f,.139f,tilt*.44f,-.006f);
                Course(1.647f,.139f,.148f,tilt);
                if(close)Course(1.655f,.133f,.142f,tilt);
                Course(1.686f,.14f,.153f,-tilt*.32f,.006f);
                if(close)Course(1.724f,.108f,.127f,-tilt*.47f);
                Course(1.757f+.008f*dialect,.046f,.074f,0,0,0,-.023f*side);
            }
            else if(wool)
            {
                float rise=culture==Culture.Youmu || culture==Culture.Manzhou?.054f:.008f;
                Course(1.585f,.121f,.137f,0,.011f);
                if(close)Course(1.602f,.136f,.146f,0,.009f);
                Course(1.649f,.132f,.144f,0,.007f);
                if(close)Course(1.657f,.112f,.126f);
                Course(1.711f,.097f,.114f,side*.006f);
                Course(1.746f+rise,.042f,.06f,0,0,0,side*.008f);
            }
            else if(woven)
            {
                float w=.193f+.012f*dialect;
                Course(1.59f,w,w*.914f,side*.008f,.008f,1);
                if(close)Course(1.603f,w+.005f,w*.928f,side*.008f,.008f,1);
                Course(1.639f,.137f,.149f,0,0,.2f);
                if(close)Course(1.65f,.122f,.137f);
                Course(1.706f,.116f,.129f);
                Course(1.724f,.099f,.113f);
            }
            else if(cap)
            {
                float lean=side*(.016f+.009f*dialect);
                Course(1.597f,.111f,.13f,0,.007f);
                if(close)Course(1.627f,.12f,.138f,side*.004f);
                Course(1.649f,.117f,.129f,side*.007f);
                Course(1.692f,.134f,.141f,side*.009f,0,0,lean*.32f);
                if(close)Course(1.726f,.111f,.118f,-.012f*side,0,0,lean*.67f);
                Course(1.741f,.054f,.086f,0,0,0,lean);
            }
            else
            {
                Course(1.605f,.172f,.175f,0,-.008f,1);
                Course(1.617f,.177f,.179f,0,-.009f,1);
                if(close)Course(1.633f,.12f,.137f);
                Course(1.659f,.114f,.132f);
                if(close)Course(1.718f,.107f,.123f,side*.007f);
                Course(1.735f,.082f,.092f);
            }
            Close(row,true);
        }
    }
}
