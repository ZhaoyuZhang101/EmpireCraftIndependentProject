using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class FlatWildlifeModel
    {
        internal enum Joint { Body, Head, LeftEar, RightEar, LeftFore, RightFore, LeftHind, RightHind,
            LeftShin, RightShin, LeftHock, RightHock, LeftWing, RightWing, Tail, Count }
        enum Motion { Idle, Move, Eat, Sleep, Shelter, Brace, Count }
        const int Frames = 24;
        const int Joints = (int)Joint.Count;
        // One model metre uses the same ground scale as a full-sized settlement metre.
        internal const float TilesPerMetre = .017f;

        internal readonly struct SpeciesSize
        {
            internal readonly float Length, Span, DetailPixels;
            internal SpeciesSize(float length, float span, float detailPixels)
            { Length=length; Span=span; DetailPixels=detailPixels; }

            // Orthographic projection of the two ground axes. A turn or a slope can foreshorten either.
            internal bool Resolves(Vector3 localSight, float pixelsPerMetre)
            {
                float length = Length * pixelsPerMetre, span = Span * pixelsPerMetre;
                float along = length * length * (1 - localSight.z * localSight.z);
                float across = span * span * (1 - localSight.x * localSight.x);
                return Mathf.Max(along, across) >= DetailPixels * DetailPixels;
            }
        }

        internal static SpeciesSize Dimensions(WildlifeSpecies species)
        {
            switch (species)
            {
                case WildlifeSpecies.Deer: return new SpeciesSize(2.12f, .54f, 12);
                case WildlifeSpecies.Rabbit: return new SpeciesSize(.71f, .25f, 9);
                case WildlifeSpecies.Bird: return new SpeciesSize(.93f, 1.14f, 10);
                default: return new SpeciesSize(.23f, .23f, 6);
            }
        }

        // Authored vertices, joints and the picking triangles all use metres, Y up, +Z forward.
        internal sealed class Art
        {
            internal readonly List<Vector3> Points = new List<Vector3>();
            internal readonly List<Vector3> Normals = new List<Vector3>();
            internal readonly List<Color32> Colors = new List<Color32>();
            internal readonly List<Vector3> Tags = new List<Vector3>();
            internal readonly List<int> Indices = new List<int>();
            internal readonly Vector3[] Pivots = new Vector3[Joints];
            internal readonly WildlifeSpecies Species;
            internal readonly float Length;
            internal int BodyIndices;
            readonly List<(int joint, Vector3 point)> support=new List<(int, Vector3)>();
            Joint joint;
            static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

            internal Art(WildlifeSpecies species)
            {
                Species = species;
                Length = Dimensions(species).Length;
                switch (species)
                {
                    case WildlifeSpecies.Deer: Deer(); break;
                    case WildlifeSpecies.Rabbit: Hare(); break;
                    case WildlifeSpecies.Bird: Bird(); break;
                    default: Butterfly(); break;
                }
                BodyIndices = Indices.Count;
                var unique=new HashSet<(int,Vector3)>();
                for(int p=0;p<Points.Count;p++) if(unique.Add(((int)Tags[p].x,Points[p])))
                    support.Add(((int)Tags[p].x,Points[p]));
                float sx = species == WildlifeSpecies.Deer ? .33f : species == WildlifeSpecies.Rabbit ? .17f :
                    species == WildlifeSpecies.Bird ? .18f : .08f;
                float sz = species == WildlifeSpecies.Deer ? .75f : species == WildlifeSpecies.Rabbit ? .32f :
                    species == WildlifeSpecies.Bird ? .29f : .065f;
                for(int mark=0;mark<5;mark++)
                {
                    int first = Points.Count;
                    for(int i=0;i<4;i++)
                    {
                        int x=(i&1)*2-1, z=(i>>1)*2-1;
                        float size=Length*.027f;
                        Points.Add(mark==0?V(x*sx,.005f,z*sz):V(x*size,.011f,z*size));
                        Normals.Add(Vector3.up); Colors.Add(new Color32(0,0,0,255));
                        Tags.Add(V(-1-mark,x,z));
                    }
                    Indices.Add(first); Indices.Add(first+2); Indices.Add(first+1);
                    Indices.Add(first+1); Indices.Add(first+2); Indices.Add(first+3);
                }
            }

            void At(Joint j, Vector3 pivot) { joint=j; Pivots[(int)j]=pivot; }
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, uint color)
            {
                var n=Vector3.Cross(b-a,c-a);
                if (n.sqrMagnitude < 1e-16f) return;
                if (Vector3.Dot(n,(a+b+c)/3f-inside)<0) { var swap=b; b=c; c=swap; n=-n; }
                n/=Mathf.Sqrt(n.sqrMagnitude);
                int start=Points.Count;
                int tint=(Math.Abs(start*7+(int)joint*11)%9)-4;
                var pigment=new Color32((byte)Mathf.Clamp((int)((color>>16)&255)+tint,0,255),
                    (byte)Mathf.Clamp((int)((color>>8)&255)+tint,0,255),(byte)Mathf.Clamp((int)(color&255)+tint,0,255),255);
                Points.Add(a); Points.Add(b); Points.Add(c);
                for(int i=0;i<3;i++) { Normals.Add(n); Colors.Add(pigment); Tags.Add(V((int)joint,0,0)); Indices.Add(start+i); }
            }

            void Fur(Vector3 center, Vector3 radius, uint color, int sides=8, int rings=5)
            {
                Vector3 Vertex(int ring,int i)
                {
                    float a=-Mathf.PI*.5f+Mathf.PI*ring/rings, b=i*Mathf.PI*2/sides;
                    return center+V(radius.x*Mathf.Cos(a)*Mathf.Cos(b),radius.y*Mathf.Sin(a),radius.z*Mathf.Cos(a)*Mathf.Sin(b));
                }
                for(int j=0;j<rings;j++) for(int i=0;i<sides;i++)
                {
                    Vector3 a=Vertex(j,i),b=Vertex(j,i+1),c=Vertex(j+1,i+1),d=Vertex(j+1,i);
                    Face(a,b,c,center,color); Face(a,c,d,center,color);
                }
            }

            void Stem(Vector3 from, Vector3 to, float baseRadius, float tipRadius, uint color, int sides=6)
            {
                Vector3 axis=(to-from).normalized, across=Vector3.Cross(axis,Mathf.Abs(axis.y)>.83f?Vector3.forward:Vector3.up).normalized;
                Vector3 other=Vector3.Cross(axis,across), center=(from+to)*.5f;
                Vector3 Around(int i) => across*Mathf.Cos(i*Mathf.PI*2/sides)+other*Mathf.Sin(i*Mathf.PI*2/sides);
                for(int i=0;i<sides;i++)
                {
                    Vector3 r=Around(i),s=Around(i+1),a=from+r*baseRadius,b=from+s*baseRadius;
                    Vector3 c=to+s*tipRadius,d=to+r*tipRadius;
                    Face(a,b,c,center,color); Face(a,c,d,center,color);
                    Face(from,b,a,center,color); Face(to,d,c,center,color);
                }
            }

            // Thick, tapered feather or wing scale with a raised shaft and two differently coloured faces.
            void Blade(Vector3 from, Vector3 to, float width, float depth, uint pigment, uint edge)
            {
                Vector3 axis=to-from, across=V(axis.z,0,-axis.x).normalized;
                Vector3 c=from+axis*.5f, l=from+axis*.43f+across*width, r=from+axis*.43f-across*width;
                Vector3 l2=from+axis*.78f+across*width*.63f, r2=from+axis*.78f-across*width*.63f;
                Vector3 spine=c+Vector3.up*depth, under=c-Vector3.up*depth;
                Vector3[] rim={from,l,l2,to,r2,r};
                for(int i=0;i<rim.Length;i++)
                {
                    Vector3 a=rim[i],b=rim[(i+1)%rim.Length];
                    Face(a,b,spine,c,pigment); Face(b,a,under,c,edge);
                }
            }

            static Joint Leg(int index) => (Joint)((int)Joint.LeftFore+index);
            static Joint Lower(int index) => (Joint)((int)Joint.LeftShin+index);

            void Deer()
            {
                const uint coat=0x94603e, belly=0xb68b63, russet=0xa37650, hoof=0x403830, bone=0xc4a474;
                Fur(V(0,1.03f,-.11f),V(.244f,.32f,.67f),coat,10);
                Fur(V(0,.94f,.08f),V(.213f,.247f,.53f),belly);
                Fur(V(0,1.07f,-.48f),V(.246f,.305f,.305f),coat);
                for(int s=-1;s<=1;s+=2) for(int i=0;i<7;i++)
                {
                    float z=-.51f+i*.125f, y=1.12f+.050f*(i%2);
                    float x=.242f*Mathf.Sqrt(Mathf.Max(.1f,1-Mathf.Pow((z+.11f)/.67f,2)-Mathf.Pow((y-1.03f)/.32f,2)));
                    Fur(V(s*x,y,z),V(.015f,.021f,.041f),0xc49c71,6,3);
                }
                At(Joint.Tail,V(0,1.16f,-.62f)); Stem(V(0,1.16f,-.62f),V(0,.98f,-.855f),.083f,.028f,0xd1b693);
                At(Joint.Head,V(0,1.16f,.33f));
                Stem(V(0,1.15f,.28f),V(0,1.64f,.56f),.21f,.116f,russet,8);
                Fur(V(0,1.65f,.66f),V(.132f,.156f,.227f),coat);
                Stem(V(0,1.63f,.77f),V(0,1.56f,.957f),.105f,.059f,0xb28d66);
                Fur(V(0,1.568f,.947f),V(.064f,.042f,.05f),hoof,7,4);
                for(int s=-1;s<=1;s+=2)
                {
                    Fur(V(s*.116f,1.696f,.739f),V(.025f,.026f,.032f),0x272927,6,4);
                    Vector3 a=V(s*.078f,1.756f,.635f),b=V(s*.143f,1.939f,.58f),c=V(s*.211f,2.075f,.455f);
                    Stem(a,b,.036f,.026f,bone); Stem(b,c,.026f,.018f,bone);
                    Stem(c,V(s*.24f,2.16f,.349f),.018f,.002f,bone);
                    Stem(b,V(s*.161f,2.035f,.72f),.021f,.002f,bone);
                    Stem(c,V(s*.252f,2.172f,.567f),.016f,.002f,bone);
                    At(s<0?Joint.LeftEar:Joint.RightEar,V(s*.095f,1.714f,.588f));
                    Stem(V(s*.095f,1.714f,.588f),V(s*.285f,1.829f,.526f),.067f,.014f,coat);
                    Stem(V(s*.134f,1.736f,.619f),V(s*.256f,1.81f,.557f),.035f,.009f,0xc79485);
                    joint=Joint.Head;
                }
                for(int i=0;i<4;i++)
                {
                    float x=(i%2==0?-1:1)*.15f, z=i<2?.30f:-.44f;
                    Vector3 hip=V(x,.99f,z),knee=V(x,.50f,z+(i<2?-.033f:.12f)),ankle=V(x,.11f,z+(i<2?.017f:-.03f));
                    At(Leg(i),hip); Stem(hip,knee,i<2?.073f:.106f,.041f,coat);
                    At(Lower(i),knee); Stem(knee,ankle,.043f,.026f,russet);
                    Fur(V(x,.065f,ankle.z+.028f),V(.041f,.061f,.077f),hoof,6,4);
                }
            }

            void Hare()
            {
                const uint coat=0x8d785f, dark=0x6c5948, cream=0xcfbca0;
                Fur(V(0,.214f,-.058f),V(.13f,.173f,.223f),coat);
                Fur(V(0,.15f,.055f),V(.107f,.11f,.168f),cream);
                At(Joint.Tail,V(0,.23f,-.24f)); Fur(V(0,.238f,-.303f),V(.061f,.071f,.070f),0xe0d4be);
                At(Joint.Head,V(0,.286f,.103f)); Fur(V(0,.345f,.165f),V(.101f,.107f,.12f),coat);
                Fur(V(0,.318f,.242f),V(.079f,.059f,.075f),cream);
                Fur(V(0,.329f,.307f),V(.024f,.018f,.018f),0xa16f66,6,3);
                for(int s=-1;s<=1;s+=2)
                {
                    joint=Joint.Head; Fur(V(s*.087f,.371f,.211f),V(.023f,.023f,.018f),0x222622,7,4);
                    Fur(V(s*.105f,.377f,.213f),V(.006f,.006f,.006f),0xe3d9c5,5,3);
                    At(s<0?Joint.LeftEar:Joint.RightEar,V(s*.047f,.423f,.13f));
                    Vector3 a=V(s*.045f,.416f,.132f),b=V(s*.073f,.64f,.045f);
                    Stem(a,b,.044f,.014f,dark); Stem(a+V(0,.03f,.025f),b+V(0,-.025f,.021f),.024f,.008f,0xb58177);
                }
                for(int i=0;i<4;i++)
                {
                    float x=(i%2==0?-1:1)*(i<2?.072f:.097f),z=i<2?.12f:-.139f;
                    Vector3 hip=V(x,.211f,z),knee=V(x,.082f,z+(i<2?-.019f:-.018f));
                    At(Leg(i),hip); Fur((hip+knee)*.5f,i<2?V(.035f,.086f,.035f):V(.069f,.108f,.102f),coat);
                    At(Lower(i),knee); Fur(V(x,.036f,knee.z+(i<2?.034f:.069f)),V(.035f,.032f,i<2?.072f:.117f),i<2?dark:cream);
                }
            }

            void Bird()
            {
                const uint chest=0xbfa27a, mantle=0x716e51, feather=0x485953, ochre=0xb08f5a;
                Fur(V(0,.255f,.005f),V(.101f,.114f,.228f),mantle);
                Fur(V(0,.222f,.079f),V(.092f,.097f,.139f),chest);
                At(Joint.Head,V(0,.295f,.131f));
                Stem(V(0,.275f,.11f),V(0,.403f,.196f),.084f,.056f,0x61705e);
                Fur(V(0,.410f,.208f),V(.064f,.070f,.089f),0x526e65);
                Stem(V(0,.404f,.276f),V(0,.394f,.366f),.036f,.002f,ochre,5);
                for(int s=-1;s<=1;s+=2)
                {
                    Fur(V(s*.054f,.416f,.235f),V(.015f,.025f,.032f),0xb36a51,6,4);
                    Fur(V(s*.066f,.425f,.244f),V(.011f,.011f,.012f),0x242d2d,6,3);
                }
                At(Joint.Tail,V(0,.259f,-.158f));
                for(int i=-2;i<=2;i++) Blade(V(i*.015f,.264f,-.14f),V(i*.056f,.203f,-.44f+.027f*Mathf.Abs(i)),.026f,.013f,i%2==0?feather:mantle,0x49473a);
                for(int s=-1;s<=1;s+=2)
                {
                    Vector3 hinge=V(s*.064f,.294f,.064f);
                    At(s<0?Joint.LeftWing:Joint.RightWing,hinge);
                    Blade(hinge,V(s*.328f,.275f,.006f),.129f,.033f,mantle,0xa69471);
                    for(int i=0;i<6;i++)
                    {
                        Vector3 a=V(s*(.165f+.018f*i),.277f+.002f*i,.07f-.029f*i);
                        Vector3 b=V(s*(.535f-.026f*i),.248f+.004f*i,.11f-.060f*i);
                        Blade(a,b,.039f,.011f,i%2==0?feather:0x647569,0x82785b);
                    }
                    for(int i=0;i<4;i++)
                        Blade(V(s*.102f,.309f,.088f-i*.043f),V(s*(.287f-.012f*i),.297f,.073f-.048f*i),.028f,.014f,0xbdaa80,0x6c6c54);
                    int leg=s<0?0:1;
                    At(Leg(leg),V(s*.047f,.207f,.027f));
                    Stem(V(s*.047f,.206f,.027f),V(s*.048f,.105f,-.005f),.014f,.011f,ochre,5);
                    At(Lower(leg),V(s*.048f,.105f,-.005f));
                    Stem(V(s*.048f,.105f,-.005f),V(s*.048f,.018f,.023f),.011f,.008f,ochre,5);
                    for(int j=-1;j<=1;j++) Stem(V(s*.048f,.015f,.023f),V(s*.048f+j*.021f,.009f,.071f-.009f*Mathf.Abs(j)),.006f,.002f,ochre,4);
                }
            }

            void Butterfly()
            {
                const uint dark=0x463930, copper=0xc47738, amber=0xe9aa50, cream=0xf4d9a3;
                Fur(V(0,.036f,0),V(.010f,.013f,.029f),dark,7,4);
                Stem(V(0,.034f,0),V(0,.031f,-.062f),.009f,.003f,0x735431);
                At(Joint.Head,V(0,.037f,.019f)); Fur(V(0,.038f,.031f),V(.012f,.012f,.012f),dark,6,4);
                for(int s=-1;s<=1;s+=2)
                {
                    joint=Joint.Head; Stem(V(s*.005f,.044f,.034f),V(s*.017f,.071f,.061f),.0020f,.0013f,dark,4);
                    Fur(V(s*.017f,.071f,.061f),V(.0026f,.0030f,.0027f),dark,5,3);
                    joint=Joint.Body;
                    for(int j=0;j<3;j++) Stem(V(s*.005f,.032f,.013f-j*.014f),V(s*(.017f+.003f*j),.004f,.024f-j*.022f),.0018f,.0006f,dark,4);
                    Vector3 hinge=V(s*.004f,.041f,.006f);
                    At(s<0?Joint.LeftWing:Joint.RightWing,hinge);
                    Blade(hinge,V(s*.116f,.050f,.069f),.039f,.0042f,dark,0x6b513d);
                    Blade(hinge+V(0,.0024f,0),V(s*.103f,.055f,.064f),.032f,.0039f,copper,amber);
                    Blade(hinge-V(0,.0028f,0),V(s*.103f,.046f,.064f),.030f,.003f,0x885d3e,0xc08649);
                    Blade(hinge,V(s*.095f,.043f,-.052f),.030f,.0042f,dark,0x6b513d);
                    Blade(hinge+V(0,.0032f,0),V(s*.082f,.049f,-.047f),.025f,.0035f,amber,0xb36739);
                    for(int j=0;j<3;j++)
                    {
                        float x=.065f+.012f*j;
                        Fur(V(s*x,.056f,.057f-.007f*j),V(.0055f,.0018f,.008f-j*.0012f),cream,6,3);
                    }
                    Fur(V(s*.069f,.051f,-.032f),V(.010f,.0026f,.0088f),dark,7,3);
                    Fur(V(s*.069f,.053f,-.032f),V(.0043f,.0016f,.0041f),0xebbc72,6,3);
                    Fur(V(s*.066f,.041f,-.029f),V(.008f,.0025f,.007f),0xb78b51,6,3);
                }
            }

            internal float Cycle(int motion)
            {
                var m=(Motion)motion;
                if (m==Motion.Sleep) return 3.8f;
                if (m==Motion.Idle) return Species==WildlifeSpecies.Butterfly?1.45f:2.8f;
                if (m==Motion.Eat) return Species==WildlifeSpecies.Deer?2.3f:1.35f;
                if (m==Motion.Shelter) return 1.7f;
                return Species==WildlifeSpecies.Deer?.72f:Species==WildlifeSpecies.Rabbit?.58f:Species==WildlifeSpecies.Bird?.40f:.29f;
            }

            static Matrix4x4 JointRotation(Vector3 p,float x,float y,float z) =>
                Matrix4x4.Translate(p)*Matrix4x4.Rotate(Quaternion.Euler(x,y,z))*Matrix4x4.Translate(-p);

            internal void Pose(int clip, float phase, Matrix4x4[] skin, int offset)
            {
                Motion m=(Motion)clip;
                bool moving=m==Motion.Move||m==Motion.Brace, sleep=m==Motion.Sleep, eating=m==Motion.Eat;
                bool storm=m==Motion.Shelter||m==Motion.Brace, insect=Species==WildlifeSpecies.Butterfly;
                bool winged=insect||Species==WildlifeSpecies.Bird, hare=Species==WildlifeSpecies.Rabbit;
                float t=phase*Mathf.PI*2, wave=Mathf.Sin(t), cosine=Mathf.Cos(t);
                float crouch=sleep?(Species==WildlifeSpecies.Deer?.83f:hare?.70f:.75f):m==Motion.Shelter?.74f:m==Motion.Brace?.87f:1;
                float height=winged?(moving&&!storm?(insect?.13f:.49f)*(1+.12f*wave):0):
                    moving?(hare?.115f*Mathf.Pow(Mathf.Max(0,wave),2):.026f*(.5f+.5f*Mathf.Cos(t*2))):0;
                var body=Matrix4x4.Translate(V(0,height,0))*Matrix4x4.Scale(V(1,crouch*(1+.012f*wave),1));
                for(int i=0;i<Joints;i++) skin[offset+i]=body;
                void Rotate(Joint id, Joint parent,float x,float y=0,float z=0)
                {
                    int j=(int)id;
                    skin[offset+j]=skin[offset+(int)parent]*JointRotation(Pivots[j],x,y,z);
                }
                float headPitch=sleep?(winged?37:25):eating?(winged?37:hare?32:53)+12*wave:storm?18+3*wave:3.7f*wave;
                Rotate(Joint.Head,Joint.Body,headPitch,sleep?(winged?121:37):6*cosine,storm?4:0);
                Rotate(Joint.LeftEar,Joint.Head,sleep?-56:storm?-43:-5+8*wave,-4,5);
                Rotate(Joint.RightEar,Joint.Head,sleep?-52:storm?-40:1+7*cosine,4,-5);
                Rotate(Joint.Tail,Joint.Body,winged?(moving?5*wave:2*wave):hare?4*wave:6*wave,winged?3*wave:9*cosine);
                for(int i=0;i<(winged?2:4);i++)
                {
                    float beat=hare?(i<2?wave:-wave):((i==0||i==3)?wave:-wave);
                    float upper=sleep?(Species==WildlifeSpecies.Deer?(i<2?67:-69):(i<2?-34:35)):moving?(winged?50:hare?33:24)*beat:storm?9:0;
                    float lower=sleep?(Species==WildlifeSpecies.Deer?(i<2?-145:151):(i<2?64:-55)):moving?(winged?37:hare?44:25)*Mathf.Max(0,-beat):0;
                    if(winged&&moving) { upper=-57;lower=48; }
                    Rotate(Leg(i),Joint.Body,upper); Rotate(Lower(i),Leg(i),lower);
                }
                if(winged) for(int side=-1;side<=1;side+=2)
                {
                    float fold=insect?(sleep||storm?78: moving?38+38*wave:56+21*wave):
                        (moving&&!storm?12+50*wave:sleep||storm?-15:-10+2*wave);
                    float sweep=insect?0:moving&&!storm?7+7*cosine:sleep||storm?79:71;
                    Rotate(side<0?Joint.LeftWing:Joint.RightWing,Joint.Body,0,side*sweep,side*fold);
                }
                // A folded knee or resting belly can become the contact. Preserve the authored hop/flight altitude.
                float floor=float.PositiveInfinity;
                foreach(var foot in support) floor=Mathf.Min(floor,skin[offset+foot.joint].MultiplyPoint3x4(foot.point).y);
                if(support.Count>0) for(int j=0;j<Joints;j++) skin[offset+j].m13+=height-floor;
            }
        }
    }
}

