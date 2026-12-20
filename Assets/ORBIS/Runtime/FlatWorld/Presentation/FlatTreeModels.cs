using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    // Each species uses its own branching habit. Shared meshes are built once per silhouette/LOD.
    internal static class FlatTreeModels
    {
        internal sealed class Shape
        {
            public Vector3[] Vertices, Normals, Anchors;
            public Vector2[] Parts;
            public Color32[] Colors;
            public int[] Triangles;
            public float RootRadius;
            public Mesh Upload(string name)
            {
                var m = new Mesh { name=name, hideFlags=HideFlags.DontSave };
                m.vertices=Vertices; m.normals=Normals; m.colors32=Colors; m.uv=Parts;
                m.SetUVs(1,new List<Vector3>(Anchors));m.triangles=Triangles;
                m.bounds=new Bounds(new Vector3(0,.50f,0),new Vector3(1.70f,1.28f,1.70f));
                return m;
            }
        }

        internal static Shape Build(TreeSpecies species,int variant,bool detailed,bool stump,bool street=false)
        { return new Builder(species,variant,detailed,street).Build(stump); }

        internal static Shape BuildRegional(TreeSpecies species,bool stump)
        { return new Builder(species,0,false).Build(stump,true); }

        // These base forms are identical in every district, regardless
        // of terrain, climate or season. Only their numeric streams travel
        // between threads. Wind, fruit, picking and upload stay per view.
        internal sealed class FirstForms
        {
            const int Species=(int)TreeSpecies.Tropical+1;
            const int Variants=3;
            readonly Shape[] shapes=new Shape[Species*(Variants+1)];
            FlatGrassModels.Shape meadow,bank;
            volatile bool stopped;

            internal FirstForms()
            {
                // A failed or interrupted bake leaves the normal synchronous
                // builder in charge of every unpublished form.
                Task.Run(Prepare).ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
            }

            void Prepare()
            {
                for(int i=0;i<shapes.Length;i++)
                {
                    if(stopped)return;
                    var species=(TreeSpecies)(i/(Variants+1));
                    int variant=i%(Variants+1);
                    var form=variant==Variants ? BuildRegional(species,false) :
                        Build(species,variant,false,false,true);
                    Volatile.Write(ref shapes[i],form);
                }
                // At district zoom the first simple grass form depends
                // only on whether the active map includes bank cover.
                if(!stopped)Volatile.Write(ref meadow,FlatGrassModels.Prepare(false,0,true,false));
                if(!stopped)Volatile.Write(ref bank,FlatGrassModels.Prepare(false,0,true,true));
            }

            internal FlatGrassModels.Shape FirstMeadow(int key)
            {
                if(stopped)return null;
                if(key==FlatGrassModels.SimpleMeadow)return Volatile.Read(ref meadow);
                return key==FlatGrassModels.SimpleBank ? Volatile.Read(ref bank) : null;
            }

            internal Shape Find(TreeSpecies species,int variant,bool detailed,bool stump,bool street,bool regional)
            {
                if(stopped || detailed || stump || !street && !regional ||
                    (int)species>=Species || (uint)variant>=Variants)return null;
                int index=(int)species*(Variants+1)+(regional?Variants:variant);
                return Volatile.Read(ref shapes[index]);
            }

            internal void Stop()=>stopped=true;
        }

        sealed class Builder
        {
            readonly List<Vector3> positions=new List<Vector3>(),normals=new List<Vector3>(),anchors=new List<Vector3>();
            readonly List<Color32> colors=new List<Color32>();
            readonly List<Vector2> parts=new List<Vector2>();
            readonly List<int> indices=new List<int>();
            readonly TreeSpecies species;
            readonly bool detailed,street;
            readonly Color bark,leaves;
            readonly float twist;
            uint random;

            public Builder(TreeSpecies species,int variant,bool detailed,bool street=false)
            {
                this.street=street;
                this.species=species;this.detailed=detailed;
                random=unchecked(114007u+(uint)species*98167u+(uint)variant*17123u);
                twist=Next()*6.28f;
                Color[] barkColors={C(109,78,53),C(94,68,49),C(213,203,175),C(143,116,74),C(112,82,46),C(110,86,64),C(118,84,50),C(117,84,62)};
                Color[] leafColors={C(94,142,64),C(49,105,74),C(149,172,68),C(88,153,82),C(126,148,69),C(111,152,87),C(109,144,68),C(52,128,77)};
                bark=barkColors[(int)species];leaves=leafColors[(int)species];
                if(street)
                {
                    if(species==TreeSpecies.Pine)leaves=C(49,92,65);
                    if(species==TreeSpecies.Birch)leaves=C(117,148,72);
                    if(species==TreeSpecies.Broadleaf)leaves=C(79,124,63);
                }
            }
            static Color C(byte r,byte g,byte b)=>new Color32(r,g,b,255);
            static Vector3 P(float a,float r,float y)=>new Vector3(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r);
            float Next(){random=FMath.Hash(random+0x9e3779b9u);return (random&65535)/65535f;}
            float Between(float a,float b)=>Mathf.Lerp(a,b,Next());
            static Vector3 Snap(Vector3 p)=>new Vector3(Mathf.Round(p.x*128),Mathf.Round(p.y*128),Mathf.Round(p.z*128))/128f;

            void Face(Vector3 a,Vector3 b,Vector3 c,Color color,int kind,float group,Vector3 anchor,Vector3 inside,
                bool foliage=false)
            {
                a=Snap(a);b=Snap(b);c=Snap(c);
                var n=Vector3.Cross(b-a,c-a);
                if(n.sqrMagnitude<1e-10f)return;
                if(Vector3.Dot(n,(a+b+c)/3-inside)<0){var old=b;b=c;c=old;n=-n;}
                n.Normalize();int offset=positions.Count;
                positions.Add(a);positions.Add(b);positions.Add(c);
                Color32 col=color;var part=new Vector2(kind,group);
                float curve=species==TreeSpecies.Pine ? 1.16f : 3.6f;
                for(int j=0;j<3;j++)
                {
                    if(foliage)
                    {
                        // Soften the large leaf planes out from each twig.
                        // The sun still lights the ridge and its folded sides.
                        var p=j==0 ? a : j==1 ? b : c;
                        float x=n.x+(p.x-anchor.x)*curve;
                        float y=n.y+(p.y-anchor.y)*curve+.16f;
                        float z=n.z+(p.z-anchor.z)*curve;
                        float square=x*x+y*y+z*z;
                        normals.Add(square>.02f ? new Vector3(x,y,z)/Mathf.Sqrt(square) : n);
                    }
                    else normals.Add(n);
                    colors.Add(col);parts.Add(part);anchors.Add(anchor);indices.Add(offset+j);
                }
            }
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color,int kind,float group,Vector3 anchor,Vector3 inside)
            { Face(a,b,c,color,kind,group,anchor,inside);Face(a,c,d,color,kind,group,anchor,inside); }

            void Stem(Vector3 a,Vector3 b,float ra,float rb,Color? tint=null,int sides=5)
            {
                // Regional silhouettes use exaggerated trunks for legibility.
                // In street metres taper the wood, keeping branch tips and leaf
                // attachment points unchanged. Leave fine twigs thick enough to read.
                if(street)
                {
                    float taper=species==TreeSpecies.Shrub ? .71f : species==TreeSpecies.Palm ? .40f : .47f;
                    ra=Mathf.Min(ra,Mathf.Max(.008f,ra*taper));
                    rb=Mathf.Min(rb,Mathf.Max(.006f,rb*taper));
                }
                Vector3 axis=(b-a).normalized;
                if(axis.sqrMagnitude<.01f)return;
                Vector3 right=Vector3.Cross(axis,Mathf.Abs(axis.y)<.84f?Vector3.up:Vector3.forward).normalized;
                Vector3 forward=Vector3.Cross(axis,right),mid=(a+b)*.5f;
                Color col=tint??bark;
                for(int i=0;i<sides;i++)
                {
                    float t=6.2831853f*i/sides+.19f,u=6.2831853f*(i+1)/sides+.19f;
                    Vector3 d=right*Mathf.Cos(t)+forward*Mathf.Sin(t),e=right*Mathf.Cos(u)+forward*Mathf.Sin(u);
                    Quad(a+d*ra,b+d*rb,b+e*rb,a+e*ra,col*(.86f+.18f*(i%3)/2),0,0,mid,mid);
                    Face(b,b+d*rb,b+e*rb,col*1.13f,0,0,mid,mid);
                }
            }

            void CrownFace(Vector3 a,Vector3 b,Vector3 c,Color color,float group,Vector3 centre) =>
                Face(a,b,c,color,1,group,centre,centre,true);

            // A whorl of drooping boughs. Neighbouring sprays share the
            // saddle at their roots, then split into separate tapered tips.
            void PineWhorl(Vector3 centre,Vector3 size,int n,float phase,float group,Color tint)
            {
                Span<Vector3> saddles=stackalloc Vector3[n];
                Span<Vector3> tips=stackalloc Vector3[n];
                Span<Vector3> ridges=stackalloc Vector3[n];
                var up=Vector3.up;
                float turn=6.2831853f/n;
                // The three far whorls overlap at the same height as the five near ones.
                if(!detailed && centre.y>.5f)
                {
                    size.x+=.025f;
                    centre-=up*size.y*.50f;
                    size.y*=1.50f;
                }
                var apex=centre+up*size.y;
                var keel=centre-up*size.y;
                var lit=Color.Lerp(tint,C(100,143,76),.18f+.22f*centre.y);
                for(int i=0;i<n;i++)
                {
                    float a=phase+i*turn;
                    float span=Between(.76f,1.08f),drop=Between(.18f,.67f),sweep=Between(.34f,.67f);
                    float collar=detailed?.47f+.17f*drop:.71f+.09f*drop;
                    saddles[i]=centre+P(a,size.x*collar,size.y*(.24f-.44f*drop));
                    tips[i]=centre+P(a+turn*sweep,size.x*span,-size.y*drop);
                    ridges[i]=centre+P(a+turn*.5f,size.x*span*.59f,size.y*(.53f-drop*.47f));
                }
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    var collar=saddles[i];
                    var next=saddles[j];
                    var ridge=ridges[i];
                    var tip=tips[i];
                    CrownFace(keel,next,collar,tint*.68f,group,centre);
                    CrownFace(apex,collar,ridge,tint*.92f,group,centre);
                    CrownFace(apex,ridge,next,tint*1.09f,group,centre);
                    CrownFace(collar,tip,ridge,lit*.91f,group,centre);
                    CrownFace(ridge,tip,next,lit*1.08f,group,centre);
                    if(detailed && centre.y<.65f)CrownFace(collar,next,tip,tint*.73f,group,centre);
                }
            }

            // Each leafy lobe has its own high point and outer skirt.
            // The valleys connect the upper and lower halves of the canopy.
            void LeafCrown(Vector3 centre,Vector3 size,int n,float phase,float group,Color tint)
            {
                Span<Vector3> valleys=stackalloc Vector3[n];
                Span<Vector3> buds=stackalloc Vector3[n];
                Span<Vector3> tips=stackalloc Vector3[n];
                var up=Vector3.up;
                var peak=centre+up*size.y;
                var heel=centre-up*size.y;
                var fresh=species==TreeSpecies.Birch ? C(147,169,77) : C(111,144,69);
                float turn=6.2831853f/n;
                for(int i=0;i<n;i++)
                {
                    float t=phase+i*turn;
                    float reach=Between(.84f,1.085f),rise=Between(.57f,.93f),drop=Between(-.51f,.17f);
                    valleys[i]=centre+Vector3.Scale(size,P(t,.69f+.14f*rise,.40f+drop*.41f));
                    buds[i]=centre+Vector3.Scale(size,P(t+turn*.33f,.50f-drop*.27f,rise));
                    tips[i]=centre+Vector3.Scale(size,P(t+turn*.56f,reach,drop));
                }
                for(int i=0;i<n;i++)
                {
                    var left=valleys[i];var right=valleys[(i+1)%n];
                    var bud=buds[i];var tip=tips[i];
                    var sun=Color.Lerp(tint,fresh,.10f+.11f*(i%3));
                    CrownFace(peak,left,bud,sun*1.015f,group,centre);
                    CrownFace(peak,bud,right,sun*1.1f,group,centre);
                    CrownFace(left,tip,bud,tint*.89f,group,centre);
                    CrownFace(bud,tip,right,tint*.98f,group,centre);
                    CrownFace(heel,tip,left,tint*.77f,group,centre);
                    CrownFace(heel,right,tip,tint*.82f,group,centre);
                }
            }

            // Staggered polygon rings produce stepped leaf masses with distinct light-facing planes.
            void Crown(Vector3 centre,Vector3 size,float top=.42f,float baseRadius=.58f,int count=0)
            {
                int n=count>0?count:(detailed?7:5);
                float phase=Next()*2.4f,group=Between(.02f,.63f);
                Color tint=leaves*Between(.87f,1.13f);
                if(street && species==TreeSpecies.Pine)
                {
                    PineWhorl(centre,size,n,phase,group,tint);
                    return;
                }
                if(street && (species==TreeSpecies.Birch || species==TreeSpecies.Broadleaf))
                {
                    LeafCrown(centre,size,n,phase,group,tint);
                    return;
                }
                var bottom=new Vector3[n];var rim=new Vector3[n];var upper=new Vector3[n];
                for(int i=0;i<n;i++)
                {
                    float t=phase+i*6.2831853f/n,rough=Between(.86f,1.1f);
                    var d=new Vector3(Mathf.Cos(t)*size.x,0,Mathf.Sin(t)*size.z)*rough;
                    bottom[i]=centre+d*baseRadius-Vector3.up*size.y*.66f;
                    rim[i]=centre+d+Vector3.up*size.y*Between(-.15f,.12f);
                    upper[i]=centre+d*top+Vector3.up*size.y*Between(.54f,.84f);
                }
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    Face(centre-Vector3.up*size.y,bottom[j],bottom[i],tint*.69f,1,group,centre,centre);
                    Quad(bottom[i],rim[i],rim[j],bottom[j],tint*.85f,1,group,centre,centre);
                    Quad(rim[i],upper[i],upper[j],rim[j],tint*(.95f+.06f*(i%3)),1,group,centre,centre);
                    Face(centre+Vector3.up*size.y,upper[i],upper[j],tint*1.1f,1,group,centre,centre);
                }
            }

            void Fruit(Vector3 at,float radius)
            {
                Vector3 top=at+Vector3.up*radius,bottom=at-Vector3.up*radius;
                Color col=species==TreeSpecies.Palm?C(151,107,58):species==TreeSpecies.Shrub?C(131,59,81):
                    species==TreeSpecies.Tropical?C(223,155,56):C(193,95,60);
                for(int i=0;i<4;i++)
                {
                    var p=at+P(i*1.5708f,radius,0);var q=at+P((i+1)*1.5708f,radius,0);
                    Face(p,q,top,col,2,0,at,at);Face(q,p,bottom,col*.85f,2,0,at,at);
                }
            }

            void Bough(Vector3 from,Vector3 to,float r,float reach,float height,bool hanging=false)
            {
                var mid=Vector3.Lerp(from,to,.58f)+Vector3.up*.045f;
                Stem(from,mid,r,r*.63f);Stem(mid,to,r*.63f,r*.23f);
                Crown(to,new Vector3(reach,height,reach*Between(.76f,1.06f)));
                if(detailed)
                {
                    var tip=to+(to-from).normalized*reach*.50f+Vector3.up*height*.31f;
                    Crown(tip,new Vector3(reach*.63f,height*.68f,reach*.60f));
                    if(street)
                    {
                        // Folded leaf clusters break a regular polygon outline.
                        // Keep their roots within the supporting crown.
                        var up=Vector3.up;
                        bool deciduous=species==TreeSpecies.Birch || species==TreeSpecies.Broadleaf;
                        for(int k=0;k<8;k++)
                        {
                            float angle=twist+k*2.399963f+tip.z*5;
                            var axis=P(angle,1,0);
                            var side=P(angle+1.5708f,1,0);
                            float layer=deciduous ? ((k*5)%8-3.25f)*.203f : (k%3-1)*.31f;
                            bool young=deciduous && layer>.21f;
                            float skirt=young ? .46f-.11f*layer : deciduous ? .76f-.31f*layer*layer : .77f;
                            var centre=(young ? Vector3.Lerp(to,tip,.76f) : to)+axis*(reach*skirt)+up*(layer*height*(young?.62f:1));
                            float scale=Mathf.Min(.076f,reach*(young?.25f:.36f));
                            var cluster=leaves*Between(.80f,1.17f);
                            if(deciduous)cluster=Color.Lerp(cluster,species==TreeSpecies.Birch ? C(161,180,89) : C(130,162,76),.25f+layer*.34f);
                            float joint=Between(.12f,.49f);
                            for(int v=-1;v<=1;v++)
                            {
                                var outwards=axis*(1.38f-Mathf.Abs(v)*.24f)+side*(v*.87f);
                                float slope=deciduous ? layer*.84f-(species==TreeSpecies.Birch?.68f:.34f)-.33f*v : layer-.26f-.39f*v;
                                var end=centre+(outwards+up*slope)*scale;
                                var ridge=Vector3.Lerp(centre,end,.42f)+up*scale*(deciduous?.35f:.46f);
                                var bladeCentre=(centre+end)*.5f;
                                Vector3 half=side*(scale*.522f);
                                Quad(centre,bladeCentre-half,end,ridge,cluster*.93f,1,joint,centre,bladeCentre-up);
                                Quad(centre,ridge,end,bladeCentre+half,cluster*1.075f,1,joint,centre,bladeCentre-up);
                            }
                        }
                    }
                    if(hanging)for(int j=0;j<3;j++)
                    {
                        var tiplet=to+P(twist+j*2.1f,reach*.72f,0);
                        var baseLeaf=tiplet-Vector3.up*Between(.15f,.27f);
                        Stem(tiplet,baseLeaf,.009f,.004f,bark*.80f,4);
                        Crown((tiplet+baseLeaf)*.5f,new Vector3(.048f,(tiplet.y-baseLeaf.y)*.62f,.045f),.38f,.43f,4);
                    }
                }
                if(species!=TreeSpecies.Birch&&species!=TreeSpecies.Willow)Fruit(to-Vector3.up*height*.82f,Between(.028f,.045f));
            }

            void Branching()
            {
                bool shrub=species==TreeSpecies.Shrub,flat=species==TreeSpecies.Acacia,willow=species==TreeSpecies.Willow,
                    tropical=species==TreeSpecies.Tropical,birch=species==TreeSpecies.Birch;
                var knee=P(twist,Between(.015f,.05f),shrub?.18f:.32f);
                var fork=knee+P(twist+1.4f,.06f,shrub?.15f:tropical?.31f:.19f);
                float girth=shrub?.108f:birch?.045f:tropical?.105f:.073f;
                Stem(Vector3.zero,knee,girth,girth*.70f);Stem(knee,fork,girth*.70f,girth*.50f);
                if(tropical&&detailed)for(int j=0;j<4;j++)Stem(P(twist+j*1.57f,street?.098f:.19f,.016f),knee,.045f,.065f);
                if(birch&&detailed)for(int j=0;j<4;j++)
                {
                    var p=Vector3.Lerp(Vector3.zero,knee,.20f+j*.19f);
                    Stem(p,p+Vector3.up*.018f,girth*(.96f-j*.06f),girth*(.94f-j*.06f),C(79,72,62),5);
                }
                int branches=detailed?(shrub?5:6):(shrub?3:4);
                for(int j=0;j<branches;j++)
                {
                    float t=twist+6.2831853f*j/branches+Between(-.22f,.22f);
                    float radial=flat?Between(.27f,.41f):shrub?Between(.23f,.36f):birch?Between(.12f,.21f):Between(.21f,.30f);
                    float y=flat?Between(.72f,.80f):shrub?Between(.54f,.77f):birch?Between(.63f,.87f):Between(.65f,.86f);
                    float reach=flat?.25f:shrub?.27f:birch?.16f:tropical?.24f:.205f;
                    float height=flat?.132f:shrub?.215f:birch?.235f:.202f;
                    Bough(Vector3.Lerp(knee,fork,.12f+.75f*(j%4)/3f),P(t,radial,y),girth*.52f,reach,height,willow);
                }
                var apex=P(twist+.6f,.045f,flat?.83f:.87f);
                Stem(fork,apex,girth*.48f,.013f);
                Crown(apex,new Vector3(flat?.31f:birch?.16f:.22f,flat?.13f:.16f,flat?.30f:.19f));
            }

            void Cone()
            {
                var top=P(twist,.018f,.98f);
                Stem(Vector3.zero,top,.063f,.011f);
                int tiers=detailed?5:3;
                for(int j=0;j<tiers;j++)
                {
                    float f=j/(float)(tiers-1),r=Mathf.Lerp(.34f,.10f,f),y=Mathf.Lerp(.32f,.86f,f);
                    Crown(new Vector3(top.x*f,y,top.z*f),new Vector3(r,.21f-f*.075f,r),.09f,.91f,detailed?8:street?6:5);
                    if(street && detailed)
                    {
                        var centre=new Vector3(top.x*f,y,top.z*f);
                        var up=Vector3.up;
                        var needles=Color.Lerp(leaves,C(105,146,85),.18f+.33f*f);
                        float lift=Mathf.Lerp(.082f,.052f,f);
                        for(int k=0;k<11;k++)
                        {
                            float angle=twist+k*(2*Mathf.PI/11)+j*.897f;
                            // Align three of the sprays with their supporting wood below.
                            int branch=j<3 ? k switch {0=>0,4=>1,7=>2,_=>-1} : -1;
                            if(branch>=0)angle=twist+branch*2.1f+j;
                            var dir=P(angle,1,0);
                            var side=P(angle+1.5708f,1,0);
                            float span=Between(.89f,1.19f),drop=Between(.17f,.66f);
                            var baseAt=centre+dir*r*.24f+up*lift;
                            var tip=centre+dir*r*span-up*(.23f-f*.12f)*drop+side*r*(drop-.42f)*.33f;
                            if(branch>=0)tip=centre+dir*r*Mathf.Max(1.02f,span)-up*.128f;
                            var brow=Vector3.Lerp(baseAt,tip,.54f)+up*r*.086f;
                            var shoulder=Vector3.Lerp(baseAt,tip,.61f)-up*r*.117f;
                            var left=shoulder-side*(r*.257f);
                            var right=shoulder+side*(r*.22f);
                            var tint=needles*Between(.84f,1.13f);
                            float joint=Between(.12f,.41f);
                            Quad(baseAt,left,tip,brow,tint*.94f,1,joint,baseAt,centre-up);
                            Quad(baseAt,brow,tip,right,tint*1.08f,1,joint,baseAt,centre-up);
                        }
                    }
                    if(detailed&&j<3)for(int i=0;i<3;i++)
                        Stem(new Vector3(0,y+.05f,0),P(twist+i*2.1f+j,r*.92f,y-.12f),.019f,.006f);
                }
            }

            // A continuous keel, paired folded pinnae and older drooping
            // fronds below a shorter upright crown. Do not build a palm out
            // of diamonds that only touch their neighbours at one vertex.
            void Palm()
            {
                bool close=detailed&&street;
                var knee=P(twist,.037f,.217f);
                var bend=P(twist,.064f,.526f);
                var head=P(twist,.052f,.782f);
                Stem(Vector3.zero,knee,.064f,.048f);
                Stem(knee,bend,.048f,.039f);
                Stem(bend,head,.039f,.044f);
                if(detailed)
                {
                    for(int i=0;i<11;i++)
                    {
                        var start=i<3 ? Vector3.Lerp(Vector3.zero,knee,(i+.52f)/3) :
                            i<7?Vector3.Lerp(knee,bend,(i-2.68f)/4):Vector3.Lerp(bend,head,(i-6.73f)/4);
                        float r=i<3?.061f-i*.003f:i<7?.053f-i*.001f:.048f;
                        Stem(start,start+Vector3.up*.013f,r,r*.831f,bark*.786f,5);
                    }
                    Stem(head-Vector3.up*.055f,head+Vector3.up*.033f,.098f,.082f,C(116,115,54),6);
                }
                int count=close?13:detailed?10:8;
                int segments=close?8:detailed?6:4;
                for(int i=0;i<count;i++)
                {
                    float age=i/(float)(count-1);
                    float ang=twist+i*2.399963f+Between(-.074f,.074f);
                    float span=(.408f-.221f*age*age)*Between(.955f,1.155f);
                    float dive=Mathf.Lerp(-.234f,.241f,age)+Between(-.023f,.023f);
                    var dir=P(ang,1,0);
                    var side=P(ang+1.5708f,1,0);
                    float group=Between(.052f,.412f);
                    float arch=Between(.088f,.139f);
                    Color frond=Color.Lerp(C(57,115,60),C(125,164,64),age)*Between(.91f,1.05f);
                    if(i==0)frond=Color.Lerp(frond,C(151,119,50),.42f);
                    Vector3 Mid(float t)=>head+dir*(span*t)+Vector3.up*(arch*Mathf.Sin(2.91f*t)+dive*t*t)
                        +side*(.027f*t*t*Mathf.Sin(ang*4));
                    Vector3 prev=head;
                    for(int k=0;k<segments;k++)
                    {
                        float t=(k+.5f)/segments;
                        float size=Mathf.Sin(t*Mathf.PI);
                        Vector3 next=Mid((k+1f)/segments);
                        Vector3 joint=(prev+next)*.5f;
                        float width=(close?.016f:.036f)*size+.006f;
                        float spanLeaf=(.051f+size*.063f)*(1-.33f*age)*Between(.89f,1.09f);
                        var rib=side*width;
                        Quad(prev-rib,next-rib,next+rib,prev+rib,frond*1.09f,1,group,head,joint-Vector3.up);
                        if(k>0 || !close)for(int sign=-1;sign<=1;sign+=2)
                        {
                            float length=spanLeaf*(sign>0?1:.928f);
                            var outSide=side*(sign*length);
                            var drop=Vector3.down*(length*(.43f+.34f*(1-age)));
                            var tip=joint+outSide+dir*(length*(.78f+t*.294f))+drop;
                            var fold=Vector3.Lerp(joint,tip,.46f)+Vector3.up*(.018f+age*.017f);
                            var tint=frond*Between(.912f,1.073f);
                            if(close)
                            {
                                Face(prev,fold,next,tint*1.032f,1,group,joint,joint-Vector3.up);
                                Face(prev,tip,fold,tint*.812f,1,group,joint,joint-Vector3.up);
                                Face(fold,tip,next,tint,1,group,joint,joint-Vector3.up);
                            }
                            else Face(prev,tip,next,tint,1,group,joint,joint-Vector3.up);
                        }
                        prev=next;
                    }
                }
                for(int j=0;j<6;j++)Fruit(head+P(twist+j*1.0472f,.046f,-.042f-(j%2)*.031f),.026f);
            }

            // Only a few pixels high on the regional map. Use a solid tapered trunk and
            // closed, faceted masses. The leaf anchor and part data use the ordinary wind,
            // seasonal growth and picking code, including the deciduous winter silhouette.
            void Regional(bool stump)
            {
                if(stump)
                {
                    Stem(Vector3.zero,Vector3.up*.15f,.11f,.08f,bark,4);
                    return;
                }
                bool pine=species==TreeSpecies.Pine, shrub=species==TreeSpecies.Shrub;
                bool flat=species==TreeSpecies.Acacia, palm=species==TreeSpecies.Palm;
                float height=palm?.79f:shrub?.48f:.72f;
                Vector3 fork=P(twist,palm?.07f:.025f,height);
                Stem(Vector3.zero,fork,shrub?.105f:.072f,.034f,bark,3);
                if(palm)
                {
                    for(int i=0;i<6;i++)
                    {
                        float a=twist+i*Mathf.PI/3;
                        Vector3 ridge=fork+P(a,.21f,.15f), tip=fork+P(a,.42f,-.085f);
                        Vector3 side=P(a+Mathf.PI*.5f,.104f,0);
                        Face(fork,ridge+side,tip,leaves*.91f,1,.08f,fork,fork-Vector3.up);
                        Face(fork,tip,ridge-side,leaves*1.08f,1,.08f,fork,fork-Vector3.up);
                    }
                    return;
                }

                void Tier(float bottom,float rim,float top,float radius,int sides,float phase)
                {
                    Vector3 pivot=Vector3.up*rim;
                    for(int i=0;i<sides;i++)
                    {
                        float a=phase+i*(2*Mathf.PI/sides), b=phase+(i+1)*(2*Mathf.PI/sides);
                        Vector3 p=P(a,radius,rim), q=P(b,radius,rim);
                        Face(Vector3.up*bottom,p,q,leaves*.71f,1,.08f,pivot,pivot);
                        Face(fork*.04f+Vector3.up*(top-.04f*height),p,q,leaves*(.93f+(i%3)*.08f),1,.08f,pivot,pivot);
                    }
                }
                if(pine)
                {
                    Tier(.17f,.33f,.83f,.33f,4,twist);
                    Tier(.49f,.65f,1,.24f,4,twist+.75f);
                }
                else
                {
                    float radius=flat?.62f:species==TreeSpecies.Birch?.32f:shrub?.55f:.49f;
                    Tier(shrub?.085f:flat?.55f:.29f,shrub?.49f:flat?.78f:.67f,1,radius,6,twist);
                }
            }

            public Shape Build(bool stump,bool regional=false)
            {
                if(street && !stump && (species==TreeSpecies.Pine || species==TreeSpecies.Broadleaf || species==TreeSpecies.Birch))
                {
                    // One temporary buffer per stream. Dense crowns can just
                    // exceed 4096 vertices and otherwise double all six lists.
                    int faces=species==TreeSpecies.Pine ? (detailed?600:108) : (detailed?1440:350);
                    positions.Capacity=normals.Capacity=anchors.Capacity=3*faces;
                    colors.Capacity=parts.Capacity=indices.Capacity=3*faces;
                }
                if(regional)Regional(stump);
                else if(stump)
                {
                    var at=new Vector3(.012f,.139f,.005f);
                    Stem(Vector3.zero,at,.10f,.078f,bark,7);Stem(at,at+Vector3.up*.008f,.071f,.065f,C(177,146,99),7);
                    for(int j=0;j<5;j++)Stem(P(twist+j*1.26f,.14f,.015f),at*.58f,.022f,.052f);
                }
                else if(species==TreeSpecies.Pine)Cone();
                else if(species==TreeSpecies.Palm)Palm();
                else Branching();
                float radius=0;
                if(street)
                    for(int i=0;i<positions.Count;i++)
                    {
                        var p=positions[i];
                        if(parts[i].x<.5f && p.y<=.10f) radius=Mathf.Max(radius,Mathf.Sqrt(p.x*p.x+p.z*p.z));
                    }
                return new Shape{RootRadius=radius,Vertices=positions.ToArray(),Normals=normals.ToArray(),Colors=colors.ToArray(),Parts=parts.ToArray(),
                    Anchors=anchors.ToArray(),Triangles=indices.ToArray()};
            }
        }
    }
}
