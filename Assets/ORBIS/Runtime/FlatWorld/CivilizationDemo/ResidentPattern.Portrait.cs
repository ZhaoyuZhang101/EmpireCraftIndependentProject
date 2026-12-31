using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        void Portrait()
        {
            // The neck is sewn to the tunic. The head, corneas, and brows
            // all rotate about the original socket, including on horseback.
            var head=ResidentHeads.Get(2*shape+(female?1:0),close,studio);
            int start=points.Count;
            foreach(var v in head.Vertices)
            {
                int i=Point(v.Position+Vector3.right*Centre,242,Face,2,v.Pigment,piece:v.Piece);
                normals[i]=v.Normal; // preserve the high resolution surface normals
            }
            foreach(int i in head.Indices)indices.Add(start+i);
            Haircut();
        }

        const int Plait=35, Chignon=36, Hairpin=37, Forelock=38;
        bool Curls=>culture is Culture.Bantu or Culture.Zulu or Culture.Swahili;
        float Parting=>shape==1?.38f:shape==2?-.255f:female?-.064f:-.37f;
        static float Bell(float x)=>Mathf.Exp(-x*x);
        static float Ramp(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));

        // All guides are in millimetres in the head socket. The same
        // section is used for the roots, overlying sweeps and temple curls.
        // Keep volume behind the ear but roll the nape in toward the neck.
        Vector3 HairSurface(float angle,float height,float depth)
        {
            float s=Mathf.Sin(angle),c=Mathf.Cos(angle);
            float neck=Ramp(1549,1460,height);
            float h=Mathf.Clamp01((height-1569)/100);
            float r=Mathf.Sqrt(1-h*h);
            float width=(female?77:78)-26*neck;
            float back=(female?96:105)-46*neck;
            float x=Ease(s,.043f)*width*r;
            float z=(c>0?Ease(c,.141f)*97:Ease(c,.037f)*back)*r-10*(1-r);
            float roll=Mathf.Max(0,-c)*neck;
            return new Vector3(Centre+(x+s*depth*r)*.001f,
                (height+depth*(h-.43f*roll))*.001f,(z+c*depth*r)*.001f);
        }

        float Hairline(float angle)
        {
            float s=Mathf.Sin(angle),c=Mathf.Cos(angle);
            bool crew=service && (modern || powder || industrial);
            bool longNape=service?(female || early || Steppe || Woodlands || Nordic):female;
            float temple=1522+77*Ramp(.36f,.83f,c);
            float ear=39*Bell((c-.018f)/.264f);
            float nape=(crew?15:longNape?32:24)*Ramp(.18f,.71f,-c)+8*Bell(s/.29f)*Mathf.Max(0,-c);
            float peak=Bell((s-.48f*Parting)/.17f);
            float arch=Bell((Mathf.Abs(s)-.395f)/.187f);
            float edge=temple+ear-nape+Mathf.Max(0,c)*(-3*peak+4*arch+s);
            return edge+1.8f*Mathf.Sin(11*angle+shape)+1.15f*Mathf.Cos(17*angle-1);
        }

        void Haircut()
        {
            int count=studio?44:service?20:close?24:12;
            int rows=studio?10:close?6:5;
            int[] last=null;
            for(int j=0;j<rows;j++)
            {
                float t=j==0?0:.04f+.96f*(j-1)/(rows-1);
                var row=new int[count];
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count;
                    float s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float back=Mathf.Max(0,-c);
                    float angle=a+.19f*s*Mathf.Sin(t*Mathf.PI)-Parting*.36f*t;
                    float h=Mathf.Lerp(Hairline(a),1669,Mathf.Sin(t*Mathf.PI*.5f));
                    float wave=Mathf.Sin(9*a+shape+2*t)+.47f*Mathf.Sin(17*a+4*t);
                    float groove=Bell((s-Parting)/.132f)*Mathf.Max(0,c);
                    float fill=service?3:Curls?9:female?6:4;
                    float lift=fill+Mathf.Sin(Mathf.PI*t)*(2+wave*(Curls?3.4f:1.1f)-2*groove);
                    float depth=j==0?-14-back*(female?26:17):j==1?.63f*lift:lift;
                    // Broad distant triangles cut a chord over the rounded
                    // occiput. Give them enough depth for the lowest crop.
                    if(!close)depth+=j==0?-6:(4+8*back)*(1-t);
                    else if(!studio && j>0)depth+=3*back*(1-t);
                    var p=HairSurface(angle,h,depth);
                    // Arc radius encodes progress up the scalp. This leaves
                    // y free for the undeformed height used when fitting hats.
                    row[i]=Point(p,Helm,Hair,5,new Vector3(s*(1+t),p.y,c*(1+t)));
                }
                if(last!=null)Join(last,row);
                last=row;
            }
            var tip=new Vector3(Centre,service?1.672f:Curls?1.679f:female?1.675f:1.673f,-.010f);
            int apex=Point(tip,Helm,Hair,5,new Vector3(0,tip.y,0));
            for(int i=0;i<count;i++)Stitch(last[i],last[(i+1)%count],apex);
            if(service)return;
            if(close && Curls)CurledHair();
            else if(close)
            {
                Sweeps(-1);
                Sweeps(1);
            }
            if(female || culture is Culture.Viking or Culture.Youmu or Culture.Ojibwe)
            {
                Braid(-1);
                Braid(1);
            }
            if(female || (int)culture<=9)
            {
                if(female || culture!=Culture.Manzhou)WoundHair();
                if(close)Ponytail();
            }
        }

        // A curved strip with both edges buried in the adjoining hair.
        // The Bezier guide runs in (arc, height), so even the lower sweeps
        // turn the corner of the temple instead of cutting across the face.
        void Sweeps(int side)
        {
            float split=Parting*91;
            float arc=side*91;
            int first=points.Count;
            void Sweep(int piece,float width,float depth,int along,
                float a0,float y0,float a1,float y1,float a2,float y2,float a3,float y3)
            {
                var p0=new Vector3(split*Mathf.Clamp01(1-a0)+arc*a0,y0,0);
                var p1=new Vector3(split*Mathf.Clamp01(1-a1)+arc*a1,y1,0);
                var p2=new Vector3(arc*a2,y2,0);
                var p3=new Vector3(arc*a3,y3,0);
                int across=studio?width>8?4:3:2;
                int[] last=null;
                for(int j=0;j<=along;j++)
                {
                    float t=(float)j/along,u=1-t;
                    var guide=p0*(u*u*u)+p1*(3*u*u*t)+p2*(3*u*t*t)+p3*(t*t*t);
                    var dir=(p1-p0)*(u*u)+(p2-p1)*(2*u*t)+(p3-p2)*(t*t);
                    var normal=new Vector3(dir.y,-dir.x,0)/dir.magnitude;
                    float bulge=Mathf.Sqrt(Mathf.Max(0,Mathf.Sin(t*Mathf.PI)));
                    float span=width*(.061f+.939f*bulge);
                    if(piece==3 || piece==10 || piece==12)span*=1-.46f*t*t;
                    float nearApex=Mathf.Clamp01((guide.y-1569)*.01f);
                    float radial=Mathf.Sqrt(1-nearApex*nearApex);
                    normal.y*=radial;
                    normal.x/=.25f+.75f*radial;
                    var row=new int[across+1];
                    for(int i=0;i<=across;i++)
                    {
                        float q=2f*i/across-1;
                        var rail=guide+normal*(q*span);
                        float rise=(depth+2)*(1-q*q)*bulge-2;
                        // Set both feet into the adjoining hair. Only the
                        // little curls beside the ear end at a free tip.
                        rise-=16*(1-Ramp(0,.25f,t));
                        if(piece==4 || piece==5)rise+=t*t*(piece==4?8:6);
                        else
                        {
                            rise-=9*Ramp(.77f,1,t);
                            rise+=bulge*(1.5f*q*side+.78f*Mathf.Sin(11*t+piece));
                        }
                        var p=HairSurface(rail.x/91,Mathf.Min(1668,rail.y),rise);
                        row[i]=Point(p,Helm,Forelock,5,new Vector3(q,t,p.y),piece:piece);
                    }
                    if(last!=null)
                        for(int i=0;i<across;i++)Panel(last[i],last[i+1],row[i+1],row[i]);
                    last=row;
                }
            }
            bool major=side*Parting<0;
            float dip=major?0:12;
            float rise=female?10:-9;
            Sweep(1,21,12,studio?11:6,-.041f,1602,.06f,1628,.51f,1656,2.23f,1663);
            Sweep(2,26,12,studio?11:6,.32f,1600,.49f,1625,1.18f,1653,2.68f,1638);
            Sweep(3,major?20:13,16,studio?11:7,-.11f,1623,.18f,1614,.72f,1588+dip,1.45f,1563+dip);
            Sweep(4,9,10,studio?9:4,.91f,1594,1.23f,1573,1.24f,1540,1.16f,female?1518:1527);
            if(studio)
            {
                Sweep(6,21,11,11,.62f,1586,.94f,1628,1.57f,1597+rise,2.71f,1624+rise);
                Sweep(7,17,10,11,.99f,1555,1.25f,1607,1.91f,1562,2.88f,1604+rise);
                Sweep(8,22,10,11,1.89f,1529,2.04f,1566,2.73f,1558,3.03f,1587+rise);
                Sweep(5,4,9,9,1.13f,1584,1.38f,1550,1.11f,1542,1.23f,female?1507:1518);
                Sweep(9,17,9,8,2.39f,1506,2.46f,1537,2.94f,1551,3.08f,1579+rise);
                if(major)Sweep(10,8,16,10,-.027f,1619,.28f,1583,.67f,1575,1.07f,1577);
                Sweep(12,3,14,8,-.068f,1614,.21f,1583+dip,.62f,1564+dip,1.08f,1578);
            }
            for(int i=first;i<points.Count;i++)
            {
                var p=points[i];
                var n=new Vector3(13*(p.x-Centre),(p.y-1.563f)*9,10*p.z);
                var normal=normals[i];
                float edge=Mathf.Abs(cloth[i].x);
                normals[i]=normal+n*(normal.magnitude*(.89f+1.41f*edge));
            }
        }

        // Stagger shallow spirals along the hairline and up to the
        // crown. The base of each coil overlaps the continuous scalp.
        void CurledHair()
        {
            int rings=studio?5:2;
            int rows=studio?3:2,sides=studio?6:4;
            for(int band=0;band<rings;band++)
            {
                int count=studio?16-3*band:10-4*band;
                for(int k=0;k<count;k++)
                {
                    float phase=2.37f*k+3.919f*band+shape;
                    float angle=Tau*k/count+band*2.39f+.048f*Mathf.Sin(phase);
                    float t=(band+.063f+.094f*Mathf.Sin(phase*3))/(rings-.24f);
                    float h=Mathf.Lerp(Hairline(angle)+17,1661,Mathf.Sin(1.57f*t));
                    var p=HairSurface(angle,h,7);
                    var normal=new Vector3(13*(p.x-Centre),9*(p.y-1.558f),10*p.z);
                    normal/=normal.magnitude;
                    var across=new Vector3(Mathf.Cos(angle),0,-Mathf.Sin(angle));
                    var along=Vector3.Cross(across,normal);
                    float w=(studio?.026f:.033f)+.004f*Mathf.Sin(phase*2);
                    float height=.015f+.004f*Mathf.Cos(phase);
                    int start=points.Count;
                    int[] last=null;
                    for(int j=0;j<rows;j++)
                    {
                        float v=(float)j/rows;
                        float r=1-v*v;
                        var row=new int[sides];
                        var centre=p+normal*(j==0?-.011f:height*v);
                        for(int i=0;i<sides;i++)
                        {
                            float a=Tau*i/sides+.75f*v+phase;
                            float x=Mathf.Sin(a)*r,z=Mathf.Cos(a)*r;
                            var q=centre+across*(x*w)+along*(z*w*1.09f);
                            row[i]=Point(q,Helm,Forelock,5,new Vector3(x,z,q.y),piece:11);
                        }
                        if(last!=null)Join(last,row);
                        last=row;
                    }
                    var top=p+normal*height+across*(w*.142f);
                    int tip=Point(top,Helm,Forelock,5,new Vector3(0,0,top.y),piece:11);
                    for(int i=0;i<sides;i++)Stitch(last[i],last[(i+1)%sides],tip);
                    for(int i=start;i<points.Count;i++)
                        normals[i]+=normal*(.55f*normals[i].magnitude);
                }
            }
        }

        // The pigment coordinates follow each elliptic cross section
        // around the guide, even through a crossing or a fold.
        int[] Tress(int[] last,int n,int kind,int piece,float t,Vector3 p,Vector3 a,Vector3 b,float twist=0)
        {
            // The top and its binding stay fixed to the head. Ease the
            // length onto the neck joint so that stooping does not drive
            // the ends through the shoulders or lift them off the back.
            float follow=(kind==Lock || kind==Plait)?.84f*Ramp(.24f,.83f,1-t):0;
            var row=new int[n];
            for(int i=0;i<n;i++)
            {
                float angle=Tau*i/n+twist,s=Mathf.Sin(angle),c=Mathf.Cos(angle);
                var q=p+a*s+b*c;
                row[i]=Point(q,Helm,kind,kind==Hairpin || kind==Ribbon?13:5,
                    new Vector3(s,t,c),18,follow,piece);
            }
            if(last==null)Close(row,false);else Join(last,row);
            return row;
        }

        void Braid(int side)
        {
            // Three locks take turns passing over the centre. Double the
            // depth frequency so they exchange front and back at each pass.
            int locks=studio?3:1;
            int rows=studio?21:close?8:4;
            int n=studio?4:close?5:3;
            for(int k=0;k<locks;k++)
            {
                int[] last=null;
                for(int j=0;j<rows;j++)
                {
                    float t=(float)j/(rows-1),free=1-t;
                    float phase=k*Tau/3+1.63f*Tau*t;
                    float weave=Ramp(.07f,.203f,t)*Ramp(1,.84f,t);
                    float spread=studio?.0024f+.0066f*weave:.0035f*weave;
                    float x=.048f+.033f*Ramp(0,.398f,free)-.012f*Ramp(.50f,.85f,free);
                    float z=-.055f-.041f*Ramp(0,.491f,free)-.047f*free*(1-.42f*free*free);
                    float width=.005f+.008f*weave+.006f*t+.002f*Bell((t-.145f)/.07f);
                    if(studio)width=.0039f+.0037f*weave+.0034f*t+.002f*Bell((t-.12f)/.07f);
                    x+=spread*Mathf.Sin(phase);
                    z+=.57f*spread*Mathf.Sin(phase*2);
                    var p=new Vector3(Centre+side*x,1.378f+.211f*t,z);
                    last=Tress(last,n,Plait,side>0?1:2,t,p,
                        Vector3.right*(width*1.11f),Vector3.forward*(width*.86f),.24f);
                }
                Close(last,true);
            }
        }

        void Ponytail()
        {
            int[] last=null;
            bool braid=!female && culture==Culture.Manzhou;
            int n=studio?9:5,rows=braid && studio?27:studio?13:7;
            void Course(float t,int lockIndex)
            {
                float free=1-t;
                float z=-.079f-.083f*Mathf.Sin(2.06f*free);
                float width=.005f+.032f*Mathf.Sin(Mathf.PI*t)+.015f*t;
                width*=1-.46f*Bell((t-.81f)/.12f);
                float x=Centre-.014f*free+.006f*Mathf.Sin(t*7);
                var p=new Vector3(x,1.407f+.202f*t,z);
                bool tie=lockIndex<0;
                if(braid)
                {
                    // Plait the queue below a common binding. The three
                    // paths come together at both the tie and the free end.
                    float phase=lockIndex*Tau/3+t*Tau*2.14f;
                    float weave=Ramp(.025f,.164f,t)*Ramp(.797f,.68f,t);
                    if(tie)width=.020f;
                    else
                    {
                        width=.006f+.004f*weave+.006f*t;
                        p.x+=(.003f+.013f*weave)*Mathf.Sin(phase);
                        p.z+=(.0015f+.0045f*weave)*Mathf.Sin(phase*2);
                    }
                }
                else if(tie)width+=.0035f;
                last=Tress(last,braid && !tie?4:n,tie?Ribbon:Lock,0,t,p,Vector3.right*width,
                    new Vector3(0,-.014f*t*t,width*.69f),.56f*free);
            }
            for(int k=0;k<(braid?3:1);k++)
            {
                last=null;
                for(int j=0;j<rows;j++)Course((float)j/(rows-1),k);
                Close(last,true);
            }
            last=null;
            Course(.768f,-1);
            if(studio)Course(.81f,-1);
            Course(.852f,-1);
            Close(last,true);
        }

        // Coil an oval bundle around a tilted axis, climbing toward the
        // centre. Its foot and its finishing tuck both disappear into hair.
        void WoundHair()
        {
            int rows=studio?30:close?11:5;
            int n=studio?7:close?5:4;
            int[] last=null;
            for(int j=0;j<rows;j++)
            {
                float t=(float)j/(rows-1);
                float angle=-1.1f+t*Tau*(studio?1.69f:close?1.23f:1.01f);
                float s=Mathf.Sin(angle),c=Mathf.Cos(angle);
                float radius=.036f-.034f*t*t+.003f*Mathf.Cos(2*angle);
                float w=.013f+.011f*Ramp(0,.18f,t)-.006f*Ramp(.79f,1,t);
                var axis=new Vector3(0,.858f,-.514f);
                var radial=new Vector3(1.07f*s,.514f*c,.858f*c);
                float lift=.045f*t-.015f*Ramp(.88f,1,t)+.004f*Mathf.Sin(angle*2+.4f);
                var p=new Vector3(Centre+.005f*t,1.664f,-.047f)+radial*radius+axis*lift;
                last=Tress(last,n,Chignon,0,t,p,radial*w,axis*(w*1.04f),.43f);
            }
            Close(last,true);
            if(!close || !female)return;
            Pin();
        }

        void Pin()
        {
            var origin=new Vector3(Centre,1.681f,-.060f);
            var shaft=new Vector3(1,.19f,.078f);
            int[] last=null;
            void Course(float x,float r)
            {
                last=Tress(last,studio?7:4,Hairpin,0,x,origin+shaft*(x*.001f),
                    Vector3.up*(r*.001f),-Vector3.forward*(r*.001f));
            }
            Course(-74,.85f);
            Course(55,2.4f);
            if(studio)
            {
                Course(61,4.3f);
                Course(65,3.3f);
            }
            Course(73,6.4f);
            Course(83,1.5f);
            Close(last,true);
            if(!studio)return;
            var bud=origin+shaft*.071f;
            for(int k=0;k<5;k++)
            {
                float a=k*Tau/5,s=Mathf.Sin(a),c=Mathf.Cos(a);
                var ray=new Vector3(s,c,.26f);
                var flank=new Vector3(c,-s,0);
                last=null;
                for(int j=0;j<3;j++)
                {
                    float w=j==1?.0061f:.0015f;
                    var p=bud+ray*(.0025f+j*.0065f);
                    last=Tress(last,4,Hairpin,1,j*.5f,p,flank*w,Vector3.forward*(w*.54f));
                }
                Close(last,true);
            }
            // A short drop hangs from the inner collar of the flower.
            last=null;
            void Drop(float y,float w)
            {
                var p=bud+new Vector3(-.006f,-y,.005f);
                last=Tress(last,5,Hairpin,2,y,p,Vector3.right*w,Vector3.forward*w);
            }
            Drop(.034f,.001f);
            Drop(.029f,.0042f);
            Drop(.023f,.002f);
            Drop(.021f,.00089f);
            Drop(.003f,.00089f);
            Close(last,true);
        }

        // Tailor a single folded sheet from the lining around the welt, then up
        // the outside to the crown. Values below are millimetres in the head
        // socket. Keep the course numbers in sync with HanHeadwear.cginc.
        void Headwear()
        {
            bool straw=culture is Culture.Huaxia or Culture.Japan or Culture.Shanhai or Culture.China;
            bool plait=culture is Culture.Bantu or Culture.Zulu or Culture.Aztec or Culture.Egypt;
            bool wrap=culture is Culture.India or Culture.Arab or Culture.Persepolis or Culture.Swahili;
            bool cold=culture is Culture.Youmu or Culture.WinterCamp or Culture.Manzhou
                or Culture.Xizang or Culture.Viking or Culture.Slavonic;
            bool coronet=culture is Culture.Emperor or Culture.ElfFancy;
            bool soft=culture is Culture.Kosher or Culture.Roma or Culture.Germanic
                or Culture.Frankish or Culture.Ojibwe;
            int dye=straw || plait?10:wrap?16:7;
            int count=studio?36:!close?8:straw || plait?14:12;
            // Compress padding without reducing the opening or narrowing the
            // turn nearest the scalp. A soft cap sits just over the hairline.
            float drop=wrap?9:cold?8:soft?7:coronet?5:plait?2:straw?4:5;
            float ease=wrap?.942f:cold?.949f:soft?.969f:1;
            int course=0;
            float hand=shape==1?1:-1;
            int[] last=null;
            // The over-fold and brooch take their seats directly from these
            // points. No extra surfaces or lookup storage on the street mesh.
            var seats=studio?new int[18][]:null;
            void Turn(float height,float width,float depth,float lean=0,float back=-3,
                float tilt=0,float pitch=0,float curl=0)
            {
                int j=course++;
                if(!studio && !(close ? j==0 || j>=3 && (j&1)==1 : j is 0 or 3 or 5 or 12 or 16))return;
                float outer=Mathf.Clamp01((j-1)*.5f);
                width*=Mathf.Lerp(1,ease,outer);
                depth*=Mathf.Lerp(1,ease,outer);
                float crownEase=wrap?.81f:cold?.92f:soft?.52f:.61f;
                height-=drop*Mathf.Lerp(1,crownEase,Mathf.Clamp01((j-7)*.125f));
                int group=j<3?0:j<5?1:j<7?2:j<10?3:j<13?4:j<16?5:6;
                var row=new int[count];
                if(studio)seats[j]=row;
                for(int i=0;i<count;i++)
                {
                    float a=Tau*i/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float h=height+tilt*s+pitch*c+curl*s*s;
                    float bulge=0;
                    // The opening is oval, highest on the brow and lowest at
                    // the nape. The hand of the maker only affects outer rows.
                    if(j<2)h+=11*c+4*c*c;
                    else if(straw || plait)
                    {
                        float rim=Mathf.Clamp01((width-115)*.011f);
                        h+=rim*(hand*4*s+2.2f*Mathf.Sin(3*a+shape));
                        bulge=rim*1.4f*Mathf.Cos(6*a);
                    }
                    else if(wrap)
                    {
                        float gather=Mathf.Clamp01((j-1)*.25f)*Mathf.Clamp01((17-j)*.37f);
                        float turn=culture==Culture.India?1:culture==Culture.Swahili?.58f:-.42f;
                        // Tuck one end towards the temple. The opposite side
                        // rises over the first winding instead of mirroring it.
                        h+=gather*(turn*12*(Mathf.Abs(s-.21f*c)-.52f)+2.1f*Mathf.Cos(3*a));
                        bulge=gather*(2.5f*Mathf.Cos(3*a+shape)+1.5f*Mathf.Sin(5*a+j*.47f));
                    }
                    else if(coronet && j>=9 && j<=14)
                    {
                        float peak=.5f+.5f*Mathf.Cos(6*a);
                        float relief=(culture==Culture.Emperor?35:48)*peak*peak;
                        h+=relief*(j==9?.12f:j==10?.52f:j==14?.35f:1);
                        bulge=peak*3;
                    }
                    else if(cold || soft)
                    {
                        float crown=Mathf.Clamp01((j-8)*.35f);
                        bulge=crown*(2.7f*Mathf.Sin(6*a+j*.23f)+1.7f*Mathf.Sin(3*a));
                        if(cold && j<8)
                        {
                            h+=Mathf.Max(0,-c)*-8;
                            bulge+=1.8f*Mathf.Cos(9*a);
                        }
                    }
                    var p=new Vector3(Centre+.001f*(lean+(width+bulge)*s),h*.001f,
                        .001f*(back+(depth+bulge)*c));
                    row[i]=Point(p,Helm,Hat,dye,new Vector3(s,j,c),piece:group);
                }
                if(last!=null)Join(last,row);
                last=row;
            }

            Turn(1586,75,87,back:-1);
            Turn(1585,96,110,back:-2);
            if(straw)
            {
                bool kasa=culture==Culture.Japan;
                float w=(kasa?193:culture==Culture.Shanhai?223:culture==Culture.China?212:207)+5*shape;
                float d=w*.95f;
                float h=kasa?1589:culture==Culture.Shanhai?1593:1599;
                float roll=kasa?2:culture==Culture.Shanhai?16:8;
                Turn(1617,113,122,pitch:5);
                Turn(h,w-3,d-3,curl:roll);
                Turn(h+3,w,d,curl:roll);
                Turn(h+7,w-1,d-1,curl:roll);
                Turn(h+10,w-5,d-5,curl:roll);
                Turn(h+12,w-10,d-10,curl:roll);
                Turn(h+18,w-19,d-19,curl:roll*.88f);
                Turn(1637,158,154,curl:roll*.6f);
                Turn(1641,155,151,curl:roll*.6f);
                Turn(1661,123,124,curl:3);
                Turn(1681,95,99);
                Turn(kasa?1703:1699,67,70);
                Turn(kasa?1723:1714,42,43);
                Turn(kasa?1738:1726,23,24);
                Turn(kasa?1744:1733,21,22);
                Turn(kasa?1751:1738,10,11);
            }
            else if(wrap)
            {
                bool indian=culture==Culture.India, arab=culture==Culture.Arab;
                float k=indian?1:arab?-.74f:culture==Culture.Persepolis?.66f:-.87f;
                float top=indian?10:arab?0:culture==Culture.Swahili?-5:6;
                float breadth=indian?4:arab?1:culture==Culture.Swahili?-4:3;
                Turn(1588,106,119,tilt:3*k,pitch:11);
                Turn(1595,115+breadth,127,tilt:5*k,pitch:11);
                Turn(1606,121+breadth,131,tilt:8*k,pitch:9);
                Turn(1615,120+breadth,130,tilt:9*k,pitch:9);
                Turn(1618,115+breadth,125,tilt:9*k,pitch:9);
                Turn(1621,122+breadth,134,-2*k,-4,8*k,9);
                Turn(1634,128+breadth,138,-3*k,-5,2*k,8);
                Turn(1647,124+breadth,134,-5*k,-6,-5*k,6);
                Turn(1650,117+breadth,128,-5*k,-6,-5*k,6);
                Turn(1654,122+breadth,134,-6*k,-6,-6*k,6);
                Turn(1668+top*.2f,119+breadth,130,-7*k,-7,-7*k,5);
                Turn(1680+top*.4f,106,117,-8*k,-8,-9*k);
                Turn(1681+top*.4f,98,111,-8*k,-8,-9*k);
                Turn(1696+top*.8f,87,96,-9*k,-9,-6*k);
                Turn(1707+top,57,70,-10*k,-10,-2*k);
                Turn(1710+top,23,33,-10*k,-12);
            }
            else if(cold)
            {
                bool steppe=culture is Culture.Youmu or Culture.Manzhou;
                bool winter=culture==Culture.WinterCamp;
                float brim=culture==Culture.Xizang?13:winter?9:0;
                float rise=steppe?45:winter?5:culture==Culture.Slavonic?17:0;
                float side=culture==Culture.Viking?hand*11:steppe?0:hand*4;
                Turn(1586,102,115,pitch:12,curl:winter?-12:-4);
                Turn(1590,112+brim,124+brim,pitch:10,curl:winter?-12:-4);
                Turn(1598,118+brim,130+brim,pitch:9,curl:winter?-12:-4);
                Turn(1618,120+brim,132+brim,pitch:6,curl:-4);
                Turn(1629,118+brim,130+brim,pitch:5);
                Turn(1636,113+brim,125+brim,pitch:5);
                Turn(1638,108,121,pitch:4);
                Turn(1644,110,123,pitch:4);
                Turn(1650,109,122,pitch:4);
                Turn(1653,105,118,pitch:4);
                Turn(1669+rise*.16f,99,111,side*.2f,-6);
                Turn(1688+rise*.38f,84,95,side*.42f,-7);
                Turn(1703+rise*.71f,65,76,side*.64f,-9);
                Turn(1712+rise*.90f,41,49,side*.79f,-11);
                Turn(1716+rise,24,28,side,-13);
                Turn(1719+rise,12,15,side,-13);
            }
            else if(coronet)
            {
                bool leaf=culture==Culture.ElfFancy;
                float flare=leaf?12:3;
                Turn(1587,102,114,pitch:10);
                Turn(1592,108,121,pitch:9);
                Turn(1599,109,122,pitch:7);
                Turn(1604,105,119,pitch:6);
                Turn(1607,107,121,pitch:5);
                Turn(1611,111,124,pitch:5);
                Turn(1624,111,124,pitch:4);
                Turn(1630,108,121,pitch:4);
                Turn(1641,111+flare*.55f,124+flare*.55f);
                Turn(1655,114+flare,127+flare);
                Turn(1659,113+flare,126+flare);
                Turn(1656,106+flare,119+flare);
                Turn(1652,98,111);
                Turn(1686,86,96);
                Turn(1710,55,63);
                Turn(1718,21,28);
            }
            else if(soft)
            {
                bool pileus=culture==Culture.Roma;
                bool closeCap=culture is Culture.Kosher or Culture.Ojibwe;
                float side=closeCap?0:pileus?-5:hand*24;
                float puff=closeCap?-5:pileus?-3:12;
                float peak=pileus?31:closeCap?-8:0;
                Turn(1587,103,115,pitch:10);
                Turn(1591,106,119,pitch:11);
                Turn(1597,107,120,pitch:10);
                Turn(1602,104,117,pitch:9);
                Turn(1607,104,117,pitch:8);
                Turn(1615,107,120,pitch:8);
                Turn(1619,107,120,pitch:8);
                Turn(1622,103,116,pitch:7);
                Turn(1629,108+puff*.44f,120+puff*.44f,side*.21f,-4,side*.19f,5);
                Turn(1640,108+puff,121+puff,side*.38f,-6,side*.32f,3);
                Turn(1654+peak*.14f,106+puff,117+puff,side*.50f,-7,side*.30f);
                Turn(1670+peak*.29f,98+puff,109+puff,side*.68f,-7,side*.12f);
                Turn(1685+peak*.53f,86+puff,97+puff,side*.84f,-7,-side*.08f);
                Turn(1696+peak*.82f,65+puff,76+puff,side,-8,-side*.16f);
                Turn(1702+peak,42,50,side,-8,-side*.17f);
                Turn(1705+peak,16,24,side,-8);
            }
            else
            {
                bool outback=culture==Culture.Aosong;
                float width=outback?196:plait?(culture==Culture.Egypt?192:culture==Culture.Zulu?168:181):161;
                float curl=outback?24:culture==Culture.Zulu?14:culture==Culture.Egypt?-7:6;
                float brim=outback?1595:plait?1587:1594;
                float shoulder=culture==Culture.Zulu?14:culture==Culture.Bantu?-10:0;
                float top=plait?0:culture==Culture.Corporate?18:8;
                Turn(1598,111,125,pitch:7);
                Turn(brim,width-2,width+2,curl:curl);
                Turn(brim+4,width+2,width+6,curl:curl);
                Turn(brim+8,width,width+4,curl:curl);
                Turn(brim+9,width-6,width-2,curl:curl);
                Turn(1615,120,132,pitch:4);
                Turn(1619,116,129,pitch:4);
                Turn(1622,117,130,pitch:4);
                Turn(1635,116,129,pitch:2);
                Turn(1641,114,127,pitch:2);
                Turn(1643,110,123);
                Turn(1667+top*.5f,108+shoulder*.52f,121+shoulder*.52f);
                Turn(1689+top,104+shoulder,117+shoulder);
                Turn(1698+top,98+shoulder,111+shoulder);
                Turn(1701+top,84,98);
                Turn(1699+top,42,54);
            }
            Close(last,true);
            if(!studio)return;
            if(wrap)
            {
                // Cross the underlying windings with the tucked end. A narrow
                // turned edge, a swollen middle and two sunken ends create
                // a genuine overlap even in an oblique silhouette.
                float handFold=culture is Culture.India or Culture.Persepolis?1:-1;
                int[] prior=null;
                for(int i=-11;i<=11;i++)
                {
                    int column=(i+count)%count;
                    float a=Tau*i/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float from=6.85f+3.25f*s*handFold+1.1f*(1-c);
                    float to=from+4.21f+.61f*c;
                    float end=Mathf.Clamp01((11-Mathf.Abs(i))*.54f);
                    var strip=new int[5];
                    for(int j=0;j<5;j++)
                    {
                        float f=j==0?0:j==1?.12f:j==2?.43f:j==3?.82f:1;
                        float at=Mathf.Lerp(from,to,f);
                        int lo=Mathf.FloorToInt(at);
                        var p=Vector3.Lerp(points[seats[lo][column]],points[seats[lo+1][column]],at-lo);
                        float thickness=(j==0 || j==4?-3:j==2?15:10)*end-(1-end)*4;
                        p+=new Vector3(s,0,c)*(.001f*thickness);
                        strip[j]=Point(p,Helm,Hat,dye,new Vector3(s,20+f,c),piece:4);
                        if(prior!=null && j>0)Panel(prior[j-1],strip[j-1],strip[j],prior[j]);
                    }
                    prior=strip;
                }
            }
            else if(cold || soft || coronet || plait)
            {
                // A setting and stone on the actual curved band. The sides
                // meet the cloth below the surface, keeping the pin attached.
                int column=coronet?0:soft?6:cold?4:3;
                float a=Tau*column/count,s=Mathf.Sin(a),c=Mathf.Cos(a);
                var centre=points[seats[coronet?8:cold?5:plait?10:7][column]];
                var across=new Vector3(c,0,-s);
                var outwards=new Vector3(s,0,c);
                int[] prior=null;
                float size=coronet?.020f:cold?.011f:.009f;
                float aspect=coronet?1.21f:cold?1.03f:.81f;
                for(int k=0;k<5;k++)
                {
                    var strip=new int[12];
                    float z=k==0?-.009f:k==1?.002f:k==2?.005f:k==3?.006f:.009f;
                    float radius=size*(k<2?1:k==2?.87f:k==3?.66f:.48f);
                    for(int j=0;j<strip.Length;j++)
                    {
                        float angle=Tau*j/strip.Length,u=Mathf.Sin(angle),v=Mathf.Cos(angle);
                        var p=centre+across*(radius*u)-Vector3.up*(radius*v*aspect)+outwards*z;
                        strip[j]=Point(p,Helm,Hat,dye,new Vector3(u,24+k,v),piece:4);
                    }
                    if(prior!=null)Join(prior,strip);
                    prior=strip;
                }
                Close(prior,true);
            }
        }
    }
}
