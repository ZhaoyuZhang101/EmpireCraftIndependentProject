using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    // One reusable ground-and-furniture mesh per design. The live crowns
    // use the physical tree presenter, so this mesh contains no baked trees.
    internal static class CityCourtyardArt
    {
        const int Sand=Masonry|0xd2bd91, Stone=Masonry|0xab9e80, Cream=Masonry|0xe3d2ad;
        const int Post=0x70472c, Oak=0xb47a45, Iron=0x344e4e, Brass=0xda9c4e;
        const int Shade=Leaves|0x326442, Leaf=Leaves|0x5d903d, Tip=Leaves|0x85ab47;
        const int Rose=Leaves|0xce4a56, Gold=Leaves|0xf6b533, White=Leaves|0xffecc0;

        internal static int Dye(uint variant)=>(int)((variant>>18)&1);

        internal static Mesh Build(CityYardKind kind,int era,int dye,bool fine)
        {
            var b=new CityStreetCraft();
            bool modern=era>=4;
            int flower=dye==0?Gold:Rose;
            int green=Grass|(dye==0?0x80a855:0x69a064);
            int rim=Grass|(dye==0?0xa6b76b:0x94b970);
            bool small=kind==CityYardKind.Wildflowers;
            bool shade=kind==CityYardKind.ShadeTree;
            bool orchard=kind==CityYardKind.Orchard;
            bool bower=kind==CityYardKind.Bower;
            bool meadow=kind==CityYardKind.Meadow;
            float size=small?1.68f:shade?3.35f:bower?5.9f:meadow?15.23f:9.48f;
            // Rounded, lobed ground follows the outline of the beds.
            // Flat triangle fans and a narrow sloping verge keep soil
            // visible between adjacent lawns, without alpha cards.
            int sides=small?10:shade?13:meadow?36:22;
            var root=new Vector3(0,.073f,0);
            Vector3 Edge(int j)
            {
                float a=(j%sides)*(Mathf.PI*2/sides);
                float r=size*(.876f+.065f*Mathf.Sin(3*a+dye*3)+.052f*Mathf.Cos(5*a+1));
                float stretch=shade?(dye==0?.62f:.86f):meadow?.98f:.92f;
                return new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r*stretch);
            }
            var prev=Edge(0);
            for(int i=1;i<=sides;i++)
            {
                var next=Edge(i);
                var left=root+prev*.92f;var right=root+next*.92f;
                b.Face(root,right,left,left,green);
                b.Face(left,right,next-Vector3.up*.022f,prev-Vector3.up*.022f,rim);
                prev=next;
            }

            void Shrub(float x,float z,float r,int bloom=0)
            {
                int n=fine?8:5;
                float level=.06f+r*.58f;
                b.Drum(x,.06f,z,r*.74f,r*.58f,r,Shade,n,Leaf);
                b.Drum(x,level,z,r,r*.45f,r*.51f,Leaf,n,Tip);
                int petals=bloom==0?0:fine?9:3;
                for(int k=0;k<petals;k++)
                {
                    float a=k*2.39996f+x;
                    float d=r*(.12f+.61f*(k%3)*.5f);
                    float px=x+Mathf.Cos(a)*d,pz=z+Mathf.Sin(a)*d;
                    float y=level+r*.4f-d*.25f;
                    float scale=r*(fine?.16f:.212f);
                    b.Drum(px,y,pz,.04f,scale*1.4f,scale,k%5==2?White:bloom,5);
                    if(fine)b.Drum(px,y+scale*1.4f,pz,scale*.38f,.045f,scale*.24f,Gold,4);
                }
            }
            void Seat(float x,float z)
            {
                int frame=modern?Iron:Post;
                for(int i=-1;i<=1;i+=2)
                {
                    b.Box(x+i*.91f,.073f,z,.18f,.4f,.61f,frame);
                    b.Box(x+i*.91f,.4f,z+.263f,.107f,.66f,.115f,frame);
                }
                if(!fine)b.Box(x,.47f,z,2.53f,.125f,.67f,Oak);
                else for(int k=-1;k<=1;k++)b.Box(x,.47f,z+k*.225f,2.53f,.12f,.208f,Oak);
                b.Box(x,.82f,z+.211f,2.51f,.23f,.095f,Oak);
            }
            void LightPost(float x,float z)
            {
                int frame=modern?Iron:Post;
                b.Drum(x,.073f,z,.245f,.29f,.2f,Stone,6);
                b.Drum(x,.36f,z,.101f,2.41f,.083f,frame,6);
                b.Drum(x,2.77f,z,.334f,.072f,.272f,frame,6);
                b.Drum(x,2.842f,z,.195f,.51f,.269f,CityStreetCraft.Light|0xffcf78,6);
                b.Drum(x,3.352f,z,.42f,.235f,.073f,frame,6);
                if(fine)
                {
                    b.Drum(x,3.58f,z,.075f,.116f,.015f,Brass,6);
                    for(int i=0;i<4;i++)
                    {
                        var s=Quaternion.Euler(0,i*90+45,0)*Vector3.right*.24f;
                        b.Drum(x+s.x,2.84f,z+s.z,.026f,.514f,.026f,frame,4);
                    }
                }
            }
            if(small || shade)
            {
                Shrub(-size*.47f,.07f,size*.285f,flower);
                Shrub(size*.34f,size*.24f,size*.33f,dye==0?White:Gold);
                Shrub(size*.56f,-size*.125f,size*.193f);
                if(fine)
                {
                    Shrub(-size*.27f,-size*.326f,size*.17f,flower);
                    for(int i=0;i<5;i++)
                        b.Drum(size*(.16f*i-.22f),.066f,-size*(.405f+.07f*Mathf.Sin(i)),.13f,.128f,.072f,Stone,5);
                }
            }
            else if(meadow)
            {
                // A dry stream garden in the first villages, a reed pond
                // in mature neighbourhoods. Keep an opening on local -Z.
                bool wet=era>=2 && dye==0;
                const int walk=24;
                Vector3 WindingEdge(int k,float offset)
                {
                    float a=(k%walk)*Mathf.PI*2/walk;
                    float r=5.69f+offset+1.18f*Mathf.Sin(2*a+dye)+.66f*Mathf.Cos(3*a-dye);
                    return new Vector3(Mathf.Cos(a)*r,.112f,Mathf.Sin(a)*r*.886f);
                }
                for(int k=0;k<walk;k++)
                {
                    var a=WindingEdge(k,-.7f);var c=WindingEdge(k+1,-.7f);
                    b.Face(a,c,WindingEdge(k+1,.7f),WindingEdge(k,.7f),Sand);
                    if(fine)b.Face(WindingEdge(k,.7f),WindingEdge(k+1,.7f),WindingEdge(k+1,.89f),
                        WindingEdge(k,.89f),Stone);
                }
                b.Box(0,.075f,-8.17f,1.48f,.051f,6.64f,Sand);
                // Uneven overlapping beds follow the path in small drifts.
                for(int j=0;j<4;j++)
                {
                    var a=WindingEdge(3+j*6,3.17f);
                    Shrub(a.x,a.z,1.56f,j%2==1?flower:0);
                    Shrub(a.x+.96f,a.z-1.26f,1.23f,j%2==0?White:0);
                    Shrub(a.x-1.33f,a.z+.27f,.93f,flower);
                }
                Seat(-.22f,6.43f);
                Seat(2.55f,6.43f);
                if(wet)
                {
                    // One continuous, shallow bean-shaped pool. The stone
                    // coping follows the same shore as the water itself.
                    var middle=Vector3.up*.131f;
                    Vector3 Shore(int i,float width)
                    {
                        float a=(i%20)*Mathf.PI/10;
                        float d=2.98f+.51f*Mathf.Sin(a*2)+.33f*Mathf.Cos(a*3)+width;
                        return middle+new Vector3(Mathf.Cos(a)*d,0,Mathf.Sin(a)*d*.81f);
                    }
                    for(int i=0;i<20;i++)
                    {
                        var a=Shore(i,0);var c=Shore(i+1,0);
                        b.Face(middle,c,a,a,Water|0x418e98);
                        b.Face(a,c,Shore(i+1,.31f),Shore(i,.31f),Stone);
                        if(i%3==1)b.Drum(a.x,.13f,a.z,.34f,.24f,.21f,Stone,6);
                    }
                    for(int i=0;i<8;i++)
                    {
                        var a=Shore(i+3,-.42f);
                        b.Drum(a.x,.132f,a.z,.265f,.024f,.265f,Leaf,6);
                        if(i%3==0)b.Drum(a.x,.16f,a.z,.052f,.14f,.127f,White,5);
                    }
                }
                else
                {
                    // Terraced perennial borders around a low stone cairn.
                    b.Drum(0,.075f,0,2.79f,.218f,2.65f,Stone,13,Sand);
                    b.Drum(0,.29f,0,2.39f,.19f,2.34f,Shade,13,Leaf);
                    for(int i=0;i<8;i++)
                    {
                        float a=i*Mathf.PI*.25f;
                        Shrub(Mathf.Cos(a)*1.84f,Mathf.Sin(a)*1.84f,.76f,i%2==0?flower:White);
                    }
                    b.Drum(-.41f,.41f,.12f,.92f,1.82f,.32f,Stone,6,Sand);
                    b.Drum(.65f,.4f,-.26f,.57f,1.02f,.24f,Cream,5,Stone);
                }
                if(era>=2)
                {
                    LightPost(-2.18f,6.41f);
                    LightPost(1.39f,-8.69f);
                }
            }
            else if(orchard)
            {
                // A meandering dirt walk and a low timber rail give the
                // grove a recognisable edge without boxing in the trees.
                for(int j=-3;j<=4;j++)
                {
                    float x=Mathf.Sin(j*.71f)*1.29f;
                    b.Drum(x,.075f,-1+j*1.37f,.85f,.046f,.824f,Sand,7);
                }
                Shrub(-5.41f,.31f,1.55f);
                Shrub(-4.1f,-.85f,1.1f,flower);
                Shrub(2.7f,3.72f,1.22f,White);
                Shrub(4.03f,2.86f,1.06f);
                Shrub(4.92f,-2.27f,1.36f,flower);
                Shrub(-2.52f,4.83f,1.02f,flower);
                if(era>0)Seat(-2.9f,1.88f);
                for(int i=0;i<4;i++)
                    b.Drum(1.4f+i*1.39f,.07f,-4.17f,.105f,1.03f,.081f,Post,5);
                b.Box(3.47f,.77f,-4.17f,4.46f,.141f,.131f,Oak);
                if(fine)b.Box(3.47f,.43f,-4.17f,4.46f,.116f,.116f,Oak);
            }
            else if(bower)
            {
                b.Drum(0,.074f,-.5f,2.73f,.068f,2.69f,Sand,12);
                Seat(0,1.05f);
                Shrub(-2.63f,-1.47f,1.03f,flower);
                Shrub(2.53f,-1.09f,.96f,flower);
                Shrub(-.5f,3.07f,1.08f,White);
                Shrub(.86f,2.94f,.78f);
                // An open grape trellis over the seat. The two flanking
                // shade trees stand beyond the outer uprights.
                int timber=modern?Iron:Post;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float x=sign*1.48f;
                    for(int k=0;k<2;k++)
                    {
                        float z=-.617f+2.226f*k;
                        b.Box(x,.14f,z,.289f,.34f,.289f,Stone);
                        b.Box(x,.48f,z,.152f,2.33f,.152f,timber);
                    }
                    b.Box(x,2.81f,.49f,.179f,.236f,2.86f,timber);
                }
                for(int j=0;j<7;j++)b.Box(0,3.047f,-.769f+.417f*j,3.77f,.145f,.17f,Oak);
                for(int j=0;j<6;j++)
                {
                    float x=-1.43f+.545f*j;
                    b.Drum(x,3.14f,.62f+Mathf.Cos(j*1.72f)*.76f,.65f,.32f,.46f,Leaf,6,Tip);
                    if(fine)
                        b.Drum(x,2.67f,.62f+Mathf.Cos(j*1.72f)*.76f,.069f,.38f,.149f,
                            Leaves|(dye==0?0x8373ad:0xc56772),5);
                }
                if(era>=2)LightPost(-1.78f,-2.25f);
            }
            else
            {
                b.Drum(0,.074f,0,4.16f,.07f,4.12f,Stone,16);
                b.Drum(0,.144f,0,3.87f,.033f,3.87f,Sand,16);
                for(int j=0;j<4;j++)
                    b.Box(0,.074f,-4.11f-j*.81f,1.65f,.086f,.646f,Cream);
                Seat(0,3.2f);
                Shrub(-4.97f,1.59f,1.28f,flower);
                Shrub(-4.55f,2.8f,.91f);
                Shrub(4.72f,-1.25f,1.29f,flower);
                Shrub(4.87f,.29f,.94f);
                Shrub(-1.99f,-4.36f,.92f,White);
                Shrub(1.91f,-4.33f,.87f,flower);
                if(era>=2)LightPost(3.22f,-2.2f);
                if(modern)
                {
                    b.Drum(0,.18f,0,2.23f,.37f,2.16f,Stone,16);
                    b.Rim(0,.59f,0,2.04f,.35f,.21f,Cream,16);
                    b.Drum(0,.55f,0,1.93f,.08f,1.93f,Water|0x45a5ae,16);
                    b.Drum(0,.63f,0,.41f,1.12f,.16f,Iron);
                    b.Drum(0,1.75f,0,.16f,.28f,.97f,Cream,12);
                    b.Drum(0,2.03f,0,.84f,.053f,.84f,Water|0x69bdc3,12);
                    b.Drum(0,2.08f,0,.124f,.84f,.03f,Water|0xd6f6f1,6);
                    if(fine)for(int k=0;k<6;k++)
                    {
                        var d=Quaternion.Euler(0,60*k,0)*Vector3.right;
                        var a=Vector3.up*2.09f+d*.83f;
                        for(int j=1;j<=5;j++)
                        {
                            float t=j*.2f;
                            var tip=Vector3.up*(2.09f+.28f*t-1.74f*t*t)+d*(.83f+.61f*t);
                            b.Beam(a,tip,.056f,.056f,Water|0xb9e5e4);
                            a=tip;
                        }
                    }
                }
                else
                {
                    b.Drum(0,.18f,0,1.47f,.81f,1.32f,Stone,12,Sand);
                    b.Rim(0,1.07f,0,1.18f,.42f,.23f,Cream);
                    b.Drum(0,.99f,0,1.03f,.017f,1.03f,Water|0x366969,12);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        b.Box(1.55f*sign,.18f,0,.22f,2.91f,.22f,Post);
                        b.Beam(new Vector3(0,2.91f,sign*1.5f),new Vector3(0,3.79f,0),
                            4.1f,.168f,dye==0?0xb75c35:0x4e7770);
                    }
                    b.Box(0,2.43f,0,3.78f,.181f,.182f,Oak);
                    b.Box(0,3.77f,0,4.31f,.197f,.192f,Post);
                    b.Drum(.18f,1.51f,0,.039f,.927f,.039f,Oak,5);
                    b.Drum(.18f,1.22f,0,.14f,.31f,.23f,Oak,7);
                    if(fine)for(int i=0;i<3;i++)
                        b.Drum(-1.96f+i*.45f,.18f,-1.61f,.143f,.44f,.246f,0xba6540,8);
                }
            }
            return b.Finish("City / Courtyard "+kind);
        }
    }
}
