using System;
using System.Collections.Generic;
using UnityEngine;
using EmpireCraft.Core;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;

namespace Orbis.Flat
{
    // A sewn surface in the authored motion atlas's bind space (metres).
    // No Unity objects here. The two low-detail outfits are built off-thread.
    // See HanTailoring.cginc for the matching vertex and pigment conventions.
    internal sealed partial class ResidentPattern
    {
        const int Suit=24, Sleeve=25, Skin=26, Shoe=27, Face=28, Hair=29, Lock=30, Neck=31, Hat=32, Ribbon=33;
        const float Centre=.026f;
        const float Tau=2*Mathf.PI;
        readonly List<Vector3> points;
        readonly List<Vector3> normals;
        readonly List<Vector4> parts, cloth;
        readonly List<int> indices;
        readonly bool close, female, service, mounted;
        readonly int profile, shape;
        readonly Culture culture;

        internal readonly Vector3[] Points, Normals;
        internal readonly Vector4[] Parts, Fabrics;
        internal readonly int[] Faces;

        internal ResidentPattern(string family,int look,bool detailed,bool uniform=false,bool riding=false,
            EeUnitId regiment=EeUnitId.IronSwordsman,bool freeHands=false)
        {
            close=detailed;
            shape=look/2;
            female=(look&1)!=0;
            service=uniform;
            mounted=riding;
            culture=TownArchitecture.StyleOf(family);
            profile=(int)culture+(female?32:0)+(uniform?64+128*shape:0);
            if(service)Commission(regiment);
            int reserve=uniform?(riding?8400:regiment is EeUnitId.IronSwordsman or EeUnitId.BronzeSpearman?6100:5250):
                close?2100:440;
            points=new List<Vector3>(reserve); normals=new List<Vector3>(reserve);
            parts=new List<Vector4>(reserve); cloth=new List<Vector4>(reserve);
            indices=new List<int>(reserve*6);

            Torso(Trousers());
            Portrait();
            if(!service){Coattails();Headwear();Basket();}
            else FieldDress(freeHands);

            Points=points.ToArray();
            Normals=normals.ToArray();
            Parts=parts.ToArray();
            Fabrics=cloth.ToArray();
            Faces=indices.ToArray();
            for(int i=0;i<Normals.Length;i++)
            {
                var n=Normals[i];
                if(uniform)Envelope.Encapsulate(Points[i]);
                float d=n.sqrMagnitude;
                if(d<1e-22f)throw new InvalidOperationException("Unsewn resident vertex "+i+" "+Parts[i]);
                Normals[i]=n/Mathf.Sqrt(d);
            }
        }

        // The last coordinate is an exact integer. Low 8 bits are the mix,
        // upper bits the neighbouring transform, including mounted offsets.
        int Bone(int handle)=>!mounted||handle>=283?handle:handle>=242?280+handle-242:245+handle;
        int Point(Vector3 p,int joint,int kind,int dye,Vector3 uv,int other=0,float mix=0)
        {
            int index=points.Count;
            points.Add(p); normals.Add(Vector3.zero);
            parts.Add(new Vector4(Bone(joint),dye,kind<24?dye:profile,kind));
            int secondary=mix>0 ? (Bone(other)<<8)+Mathf.Clamp(Mathf.RoundToInt(mix*255),1,255) : 0;
            cloth.Add(new Vector4(uv.x,uv.y,uv.z,secondary));
            return index;
        }

        void Stitch(int a,int b,int c)
        {
            var n=Vector3.Cross(points[b]-points[a],points[c]-points[a]);
            indices.Add(a); indices.Add(b); indices.Add(c);
            // Square-root area weighting keeps narrowly spaced collar and
            // eyelid rows from vanishing beside broad cheek or lapel panels.
            n*=1/Mathf.Sqrt(Mathf.Max(1e-12f,n.magnitude));
            normals[a]+=n; normals[b]+=n; normals[c]+=n;
        }
        void Panel(int a,int b,int c,int d)
        {
            if((points[a]-points[c]).sqrMagnitude<(points[b]-points[d]).sqrMagnitude)
            { Stitch(a,b,c);Stitch(a,c,d); }
            else { Stitch(a,b,d);Stitch(b,c,d); }
        }
        void Join(int[] bottom,int[] top)
        {
            for(int i=0;i<bottom.Length;i++)
            {
                int j=(i+1)%bottom.Length;
                Panel(bottom[i],bottom[j],top[j],top[i]);
            }
        }
        void Close(int[] row,bool top)
        {
            // A boundary fan without an extra pole avoids zero-radius faces.
            for(int i=1;i<row.Length-1;i++)
                if(top)Stitch(row[0],row[i],row[i+1]);
                else Stitch(row[0],row[i+1],row[i]);
        }

        // Coordinates run from centre front towards the right seam. A
        // positive corner factor produces broad flat panels and eased edges.
        static float Ease(float x,float corner)=>x*(1+corner*(1-x*x));
        int[] Band(int count,int joint,int kind,int dye,float x,float y,float z,float w,float d,
            int other=0,float mix=0,float corner=.12f,int[] previous=null)
        {
            var row=new int[count];
            for(int i=0;i<count;i++)
            {
                float angle=Tau*i/count,s=Mathf.Sin(angle),c=Mathf.Cos(angle);
                var p=new Vector3(x+w*Ease(s,corner),y,z+d*Ease(c,corner));
                row[i]=Point(p,joint,kind,dye,kind==Suit||kind==Neck?p-Vector3.right*Centre:new Vector3(s,y,c),other,mix);
            }
            if(previous!=null)Join(previous,row);
            return row;
        }

        // The inseam has one shared saddle curve. Both legs, the waistband,
        // torso and arms form a single manifold, even during a seated pose.
        int[] Trousers()
        {
            int outer=close?8:4,inner=close?4:2;
            int count=outer+inner;
            var waist=new int[outer*2];
            var saddle=new int[inner+1];
            for(int j=0;j<=inner;j++)
            {
                float a=Mathf.PI*j/inner;
                var p=new Vector3(.019f,.846f-.092f*Mathf.Sin(a),.01f+Mathf.Cos(a)*.119f);
                saddle[j]=Point(p,20,Suit,6,p-Vector3.right*Centre);
            }
            for(int side=-1;side<=1;side+=2)
            {
                bool right=side>0;
                int thigh=right?9:0,shin=thigh+4,foot=thigh+7;
                float ankleX=right?.109f:-.122f,ankleZ=right?-.014f:.054f;
                float kneeX=right?.141f:-.133f,kneeZ=right?.146f:.167f;
                float ky=right?.466f:.488f;
                float width=female?.96f:1f;
                // Fuller breeches gather above the boot. Keep the original
                // knee, ankle and seated inner seam in the atlas bind space.
                float fullness=!service?0:modern?.23f:early?.094f:light?.126f:.185f;
                Shoes(close?10:6,side,foot,ankleX,ankleZ);
                int[] leg=null;
                void Row(float t,float w,float d,int joint,int other=0,float weight=0)
                {
                    float height=t<1?Mathf.Lerp(.066f,ky,t):Mathf.Lerp(ky,.902f,t-1);
                    float x=t<1?Mathf.Lerp(ankleX,kneeX,t):Mathf.Lerp(kneeX,.018f+.083f*side,t-1);
                    float z=t<1?Mathf.Lerp(ankleZ,kneeZ,t):Mathf.Lerp(kneeZ,.018f,t-1);
                    float fold=1+fullness*Mathf.Clamp01((t-.72f)*5f)*Mathf.Clamp01((1.85f-t)*3.4f);
                    leg=Band(count,joint,Suit,6,x,height,z,w*width*fold,d*fold,other,weight,.14f,leg);
                }
                Row(0,.039f,.046f,shin+2,foot,.72f);
                Close(leg,false);
                Row(.12f,.048f,.051f,shin+2,foot,.11f);
                if(close)
                {
                    Row(.17f,.055f,.057f,shin+2);
                    Row(.24f,.052f,.058f,shin+2);
                }
                Row(.61f,.061f,.069f,shin+1);
                if(close)Row(.87f,.057f,.059f,shin,thigh+2,.09f);
                Row(1,.061f,.069f,shin,thigh+2,.52f);
                if(service)
                {
                    Row(1.072f,.063f,.069f,thigh+2,shin,.23f);
                    Row(1.129f,.072f,.077f,thigh+2,shin,.08f);
                    Row(1.164f,.068f,.076f,thigh+2);
                }
                else if(close)Row(1.12f,.065f,.070f,thigh+2,shin,.08f);
                Row(1.46f,.076f,.085f,thigh+1);
                if(close)Row(1.63f,.079f,.093f,thigh,20,.09f);
                var join=new int[count];
                int offset=close?1:0;
                for(int j=0;j<=inner;j++)join[(count-side*(offset+j))%count]=saddle[j];
                for(int j=0;j<=outer;j++)
                {
                    int at=(count+side*(j-offset))%count;
                    if(j>0&&j<outer)
                    {
                        float a=Mathf.PI*j/outer;
                        float s=Mathf.Sin(a);
                        var p=new Vector3(.019f+side*Ease(s,.17f)*(female?.161f:.169f),
                            .846f-.026f*s,.013f+Ease(Mathf.Cos(a),.18f)*.119f);
                        join[at]=Point(p,20,Suit,6,p-Vector3.right*Centre,thigh,.56f*s);
                    }
                    waist[(side*j+outer*2)%(outer*2)]=join[at];
                }
                Join(leg,join);
            }
            return waist;
        }

        void Shoes(int n,int side,int bone,float x,float z)
        {
            int[] previous=null;
            void Sole(float y,float heel,float toe,float w,float turn)
            {
                var row=new int[n];
                for(int i=0;i<n;i++)
                {
                    float a=Tau*i/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float forward=Mathf.Lerp(heel,toe,.5f+.5f*Ease(c,.26f));
                    if(service)forward*=forward>0?1.105f:1.024f;
                    float across=Ease(s,service?.356f:.28f)*w*(1+.073f*c)*(service?1.11f:1);
                    var p=new Vector3(x+across+side*forward*.135f,y+turn*Mathf.Max(0,c),
                        z+forward-side*.135f*across);
                    row[i]=Point(p,bone,Shoe,11,new Vector3(s,p.y,forward));
                }
                if(previous==null)Close(row,false);else Join(previous,row);
                previous=row;
            }
            Sole(.002f,-.069f,.175f,.050f,.004f);
            if(close)Sole(.019f,-.071f,.180f,.055f,.004f);
            if(service)Sole(.028f,-.068f,.175f,.052f,.004f);
            Sole(.047f,-.065f,.172f,.051f,.004f);
            if(close)Sole(.076f,-.059f,.087f,.046f,-.013f);
            Sole(.104f,-.053f,.048f,.043f,0);
            Close(previous,true);
        }

        void Torso(int[] row)
        {
            int n=row.Length;
            float build=service?(female?.991f:1.055f):female?.905f:.974f;
            void Level(float y,float w,float depth,float centre,int joint,int other=0,float mix=0)
            {
                row=Band(n,joint,Suit,6,Centre,y,centre,w,depth,other,mix,.12f,row);
            }
            Level(.912f,female?.169f:.161f,.121f,-.004f,20);
            if(close)Level(.977f,.151f*build,.111f,-.007f,20,19,.32f);
            Level(1.014f,.145f*build,.108f,-.005f,20,19,.69f);
            if(close)
            {
                Level(1.027f,.147f*build,.111f,-.005f,19);
                Level(1.057f,.141f*build,.106f,-.006f,19);
            }
            Level(1.104f,.142f*build,.107f,-.005f,19,18,.17f);

            // Open an armhole on either side. Each edge is reused by the
            // sleeve cap; the underarm bends with the ribs, not a shoulder pad.
            int steps=close?4:2;
            int[][] rows=new int[steps+1][];
            for(int j=0;j<=steps;j++)
            {
                float f=(float)j/steps;
                float y=1.192f+.214f*f;
                float w=build*(.149f+.015f*Mathf.Sin(f*Mathf.PI))-.024f*Mathf.Pow(f,3);
                float d=.109f+.011f*Mathf.Sin(f*Mathf.PI)-.040f*Mathf.Pow(f,3);
                int[] top=new int[n];
                for(int i=0;i<n;i++)
                {
                    int relative=i%(n/2)-n/4;
                    if(j>0 && j<steps && relative==0)continue;
                    float a=Tau*i/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float front=Mathf.Max(0,c),ridge=female?.014f:.004f;
                    var p=new Vector3(Centre+w*Ease(s,.16f),
                        y-.017f*Mathf.Abs(s)*f-.018f*front*Mathf.Pow(f,4),
                        -.012f+d*Ease(c,.18f)+ridge*front*Mathf.Sin(f*Mathf.PI));
                    top[i]=Point(p,18,Suit,6,p-Vector3.right*Centre,19,.47f*Mathf.Max(0,1-4*f));
                }
                if(j==0)Join(row,top);
                else for(int i=0;i<n;i++)
                {
                    int k=(i+1)%n;
                    if(i%(n/2)==n/4-1||i%(n/2)==n/4)continue;
                    Panel(row[i],row[k],top[k],top[i]);
                }
                row=rows[j]=top;
            }
            for(int side=-1;side<=1;side+=2)
            {
                int mid=side>0?n/4:3*n/4;
                int[] armhole=new int[2*steps+4];
                int a=0;
                for(int j=0;j<=steps;j++)armhole[a++]=rows[j][mid-1];
                armhole[a++]=rows[steps][mid];
                for(int j=steps;j>=0;j--)armhole[a++]=rows[j][mid+1];
                armhole[a]=rows[0][mid];
                Arm(side,armhole);
            }
            Level(1.414f,.079f*build,.064f,-.007f,18,242,.12f);
            if(close)
            {
                // Two narrow rows form an actual turned collar. Its point
                // or standing band is cut after the resident is dressed.
                Level(1.420f,.071f*build,.064f,-.006f,18,242,.16f);
                Level(1.428f,.062f*build,.057f,-.006f,18,242,.20f);
            }
            // A folded standing collar meets the neck at the same animated row.
            row=Band(n,18,Neck,2,Centre,1.430f,-.006f,.051f*build,.050f,242,.24f,.03f,row);
            row=Band(n,242,Neck,2,Centre,1.470f,-.006f,.049f*build,.049f,18,.23f,.03f,row);
            row=Band(n,242,Neck,2,Centre,1.518f,-.003f,.056f,.059f,previous:row);
            Close(row,true);
        }

        void Arm(int side,int[] opening)
        {
            int n=opening.Length,arm=side>0?28:23,fore=arm+2,hand=arm+4;
            var hole=new int[n];
            for(int i=0;i<n;i++)
                hole[(i+n-(n-4)/4+(side<0?n/2:0))%n]=opening[i];
            float grip=side>0?.272f:-.211f,elbow=side>0?.237f:-.183f;
            float shoulder=side>0?.203f:-.155f;
            float scale=service?(female?1.003f:1.084f):female?.785f:.934f;
            int[] row;
            if(service)row=FieldHand(side,hand,fore+1,grip,n);
            else
            {
                row=Band(n,hand,Skin,2,grip-side*.010f,.701f,.006f,.017f,.029f);
                Close(row,false);
                if(close)
                {
                    row=Band(n,hand,Skin,2,grip-side*.003f,.718f,.010f,.025f,.037f,corner:.25f,previous:row);
                    row=Band(n,hand,Skin,2,grip-side*.002f,.734f,.011f,.027f,.040f,corner:.38f,previous:row);
                    row=Band(n,hand,Skin,2,grip,.750f,.014f,.028f,.042f,corner:.34f,previous:row);
                    // Palm, curled knuckles and an opposed thumb. The handle of
                    // a mallet or umbrella stays at the original palm socket.
                    var thumb=Band(6,hand,Skin,2,grip-side*.034f,.742f,.033f,.009f,.008f);
                    Close(thumb,false);
                    thumb=Band(6,hand,Skin,2,grip-side*.030f,.766f,.047f,.012f,.014f,previous:thumb);
                    thumb=Band(6,hand,Skin,2,grip-side*.009f,.791f,.037f,.017f,.014f,previous:thumb);
                    Close(thumb,true);
                }
                row=Band(n,hand,Skin,2,grip,.780f,.014f,.027f,.041f,fore+1,.04f,.24f,row);
                row=Band(n,hand,Skin,2,grip-side*.003f,.808f,.012f,.025f,.033f,fore+1,.49f,.14f,row);
            }
            void SleeveRow(float y,float rx,float rz,int joint,int other=0,float t=0)
            {
                float f=Mathf.Clamp01((y-.771f)/.317f);
                float g=Mathf.Clamp01((y-1.088f)/.294f);
                float x=Mathf.Lerp(grip,elbow,f)+(shoulder-elbow)*g;
                row=Band(n,joint,Sleeve,6,x,y,.014f-.026f*f,rx*scale,rz*scale,other,t,.08f,row);
            }
            SleeveRow(.828f,.028f,.034f,fore+1,hand,.10f);
            if(close)
            {
                SleeveRow(.858f,.034f,.036f,fore+1);
                SleeveRow(.914f,.040f,.043f,fore+1);
            }
            SleeveRow(1.008f,.051f,.056f,fore);
            if(close)SleeveRow(1.055f,.045f,.048f,fore,arm+1,.18f);
            SleeveRow(1.088f,.046f,.049f,fore,arm+1,.52f);
            if(close)SleeveRow(1.135f,.050f,.054f,arm+1,fore,.08f);
            if(service)
            {
                SleeveRow(1.156f,.055f,.061f,arm+1);
                SleeveRow(1.18f,.053f,.058f,arm+1);
            }
            SleeveRow(1.201f,.055f,.059f,arm+1);
            if(close)SleeveRow(1.244f,.057f,.062f,arm);
            var cap=new int[n];
            for(int i=0;i<n;i++)
            {
                float a=Tau*i/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                float edge=side*s;
                float x=shoulder+side*((.014f+.043f*edge)*scale-(female?.014f:.006f));
                var p=new Vector3(x,1.286f+edge*.026f,-.012f+c*.066f*scale);
                cap[i]=Point(p,arm,Sleeve,6,new Vector3(s,p.y,c),18,.27f-.19f*edge);
            }
            Join(row,cap);
            if(close)
            {
                // Raglan cap: round the deltoid towards the neck instead
                // of drawing a straight line across the shoulder hinge.
                int[] round=new int[n];
                for(int i=0;i<n;i++)
                {
                    float a=Tau*i/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float edge=side*s;
                    Vector3 p=Vector3.Lerp(points[cap[i]],points[hole[i]],.48f);
                    p.y+=.007f*edge;
                    p.x+=side*(.016f+.012f*edge);
                    p.z+=c*.006f;
                    round[i]=Point(p,arm,Sleeve,6,new Vector3(s,p.y,c),18,.51f-.11f*edge);
                }
                Join(cap,round);cap=round;
            }
            Join(cap,hole);
        }

        // A lined, fluted overskirt goes over the trousers. The vertex
        // program cuts its length for a wrap, field tunic or short jacket
        // and chooses thigh vs pelvis influence after that final fitting.
        void Coattails()
        {
            int n=close?20:10,steps=close?6:4;
            int[] prev=null;
            for(int j=0;j<=steps;j++)
            {
                float t=j==0?0:.088f+.912f*(j-1)/(steps-1);
                var row=new int[n];
                for(int i=0;i<n;i++)
                {
                    float a=Tau*i/n,s=Mathf.Sin(a),c=Mathf.Cos(a);
                    float w=Mathf.Lerp(.155f,.234f,t),d=Mathf.Lerp(.117f,.172f,t);
                    var p=new Vector3(Centre+w*Ease(s,.27f),1.022f-t*.543f,
                        Mathf.Lerp(-.006f,.095f,t)+d*Ease(c,.27f));
                    row[i]=Point(p,20,34,6,new Vector3(s,t,c));
                }
                if(prev!=null)Join(row,prev);
                prev=row;
            }
        }

        void Basket()
        {
            // Visibility bit 1, independent of the hat, pose and occupation.
            int n=close?10:6;
            var row=Band(n,32,19,10,.335f,.470f,.018f,.082f,.076f);
            Close(row,false);
            row=Band(n,32,19,10,.335f,.625f,.018f,.121f,.101f,previous:row);
            row=Band(n,32,19,13,.335f,.646f,.018f,.122f,.103f,previous:row);
            if(close)
            {
                row=Band(n,32,19,13,.335f,.646f,.018f,.111f,.093f,previous:row);
                row=Band(n,32,19,10,.335f,.492f,.018f,.071f,.064f,previous:row);
                Close(row,false);
            }
            for(int s=-1;s<=1;s+=2)
            {
                var handle=Band(5,32,19,13,.326f,.635f,.014f+s*.097f,.009f,.010f);
                if(close)handle=Band(5,32,19,13,.306f,.751f,.014f+s*.067f,.010f,.011f,previous:handle);
                Band(5,32,19,13,.272f,.770f,.014f,.010f,.011f,previous:handle);
            }
        }
    }
}
