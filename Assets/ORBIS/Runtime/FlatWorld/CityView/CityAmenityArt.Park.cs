using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal static partial class CityAmenityArt
    {
        const float ParkCentre=.4f;
        const int Gravel=0xe8d4ad,WalkEdge=0xae9068;

        // Join the offset lines at each turn. With butt-ended beams the
        // inside of every turn would overlap and the outside would tear.
        static void GardenPath(CityStreetCraft p,Vector3[] points,bool loop,float width)
        {
            int n=points.Length;
            for(int pass=0;pass<2;pass++)
            {
                float half=.5f*width+(pass==0?.096f:0);
                float y=pass==0?.071f:.082f;
                if(!loop)y-=.003f;
                Vector3 left=default,right=default;
                for(int i=0;i<(loop?n+1:n);i++)
                {
                    int k=i%n;
                    var at=points[k];
                    var u=(at-points[(k+n-1)%n]).normalized;
                    var v=(points[(k+1)%n]-at).normalized;
                    if(!loop && k==0)u=v;
                    if(!loop && k==n-1)v=u;
                    var offset=Vector3.Cross(Vector3.up,u+v)*(half/Mathf.Max(.8f,1+Vector3.Dot(u,v)));
                    at.y=y;
                    if(i>0)p.Face(right,left,at-offset,at+offset,pass==0?WalkEdge:Gravel);
                    left=at-offset;right=at+offset;
                }
            }
        }

        static void Park(CityStreetCraft p,int variant,int era,bool detail)
        {
            const float z=ParkCentre;
            Tile(p,0,.056f,0,16.44f,14.44f,Grass|0x8da664);
            var loop=new Vector3[24];
            for(int i=0;i<loop.Length;i++)
            {
                float angle=Tau*i/loop.Length;
                loop[i]=V(4.05f*Mathf.Cos(angle),0,z+3.45f*Mathf.Sin(angle));
            }
            GardenPath(p,loop,true,1.78f);
            // Join at the four cardinal stations. The ends of the spurs
            // tuck below the loop so no coplanar end cap can flicker.
            GardenPath(p,new[]{V(0,0,-7.99f),V(0,0,-6.93f),V(-.68f,0,-5.30f),V(0,0,-3.89f)},false,1.57f);
            GardenPath(p,new[]{V(0,0,7.99f),V(0,0,6.96f),V(.71f,0,5.78f),V(0,0,4.68f)},false,1.42f);
            for(int s=-1;s<=1;s+=2)
            {
                GardenPath(p,new[]{V(8.99f*s,0,z),V(7.88f*s,0,z),V(6.58f*s,0,z+.438f*s),
                    V(4.88f*s,0,z)},false,1.37f);
                for(int end=-1;end<=1;end+=2)
                {
                    int seed=(s+1)+(end+1)/2;
                    float bx=s*5.23f,bz=z+end*1.84f;
                    Tile(p,bx,.067f,bz,1.73f,2.25f,Gravel);
                    Bench(p,bx,bz,1.96f,-s,detail,true);
                    float t=seed==0?.87f:seed==1?1.04f:seed==2?.96f:1.12f;
                    Tree(p,s*6.45f,end*4.92f,t,seed,detail);
                    for(int j=0;j<3;j++)
                    {
                        var root=V(s*(7.37f-.27f*j),.445f,end*(2.01f+.567f*j));
                        Crown(p,root,.512f,.484f,Moss,j==1?Leaves|0x9aaf56:Sage,detail?7:4,j);
                    }
                }
                Tree(p,s*3.41f,5.986f,.788f,s+5,detail);
                Planter(p,s*3.65f,-5.55f,2.66f,.89f,s>0?0xe49a3f:0xdc6259,detail);
                Lamp(p,s*1.87f,-6.41f,era,detail);
                if(detail)
                {
                    for(int i=0;i<6;i++)
                    {
                        float t=(i+.5f)*Mathf.PI/6;
                        var pos=V(s*(4.93f+1.26f*Mathf.Cos(t)),.276f,5.48f+.82f*Mathf.Sin(t));
                        Crown(p,pos,.337f,.273f,Moss,Sage,5,i);
                        Crown(p,pos+Vector3.up*.227f,.15f,.114f,0xe8a84e,i%2==0?Ivory:0xf1825c,5);
                    }
                }
            }
            // The inner paving joins the walk continuously even where the
            // ellipse is at its widest. It is level with the entry bays.
            p.Drum(0,.057f,z,3.23f,.009f,3.23f,era==2?0xd6b989:0xd9cfb8,24);
            Arc(p,V(0,.074f,z),2.478f,.096f,0xab7953,24);
            if(variant==0)Basin(p,era,detail);
            else Pavilion(p,era,detail);
        }

        // Shared jets, wake and winter ice can be placed at (0,.52,.4).
        // Their moving surfaces are not baked into the permanent mesh.
        static void Basin(CityStreetCraft p,int era,bool detail)
        {
            const float z=ParkCentre;
            int n=detail?24:12;
            int coping=era==5?0xd5ddcf:era==4?0xd3b78c:0xd0a776;
            int trim=era==5?0x426468:era==4?0x607665:0x875937;
            p.Drum(0,.065f,z,2.029f,.108f,2.012f,trim,n);
            p.Drum(0,.171f,z,1.952f,.272f,1.903f,coping,n);
            p.Drum(0,.432f,z,1.9f,.082f,1.902f,trim,n);
            p.Drum(0,.501f,z,1.78f,.019f,1.78f,Water|0x4ba5ab,n);
            p.Rim(0,.537f,z,1.836f,.28f,.152f,coping,n);
            p.Drum(0,.517f,z,.203f,.092f,.166f,trim,8);
            p.Drum(0,.609f,z,.142f,.067f,.062f,Brass,8);
            if(!detail)return;
            Arc(p,V(0,.527f,z),.526f,.021f,Water|0x97cfd1,18);
            for(int i=0;i<12;i++)
            {
                var pos=V(0,.617f,z)+Radial(Tau*i/12,1.83f);
                p.Drum(pos.x,.613f,pos.z,.062f,.017f,.064f,(i%3==0)?Lantern:Brass,6);
                var t=Tau*i/12;
                Arc(p,V(0,.531f,z),1.412f+.117f*Mathf.Sin(t*7),.035f,Water|0x86c9cb,3,t,.307f);
            }
        }

        // Eight posts straddle the walk axes. Each roof facet carries
        // two pitches and a raised ridge over its pair of corner brackets.
        static void Pavilion(CityStreetCraft p,int era,bool detail)
        {
            const float z=ParkCentre;
            int frame=era==5?Steel:era==4?0x395449:0x96442c;
            int roof=era==5?0x477a74:era==4?0x356b62:0x3c5556;
            p.Drum(0,.065f,z,2.241f,.078f,2.237f,Flagstone,16);
            p.Drum(0,.141f,z,2.078f,.069f,2.048f,era==5?0xc9c6b8:Honey,16);
            var c=V(0,0,z);
            for(int i=0;i<8;i++)
            {
                float t=(i+.5f)*Tau/8;
                var a=Radial(t,1);var b=Radial(t+Tau/8,1);
                var post=c+a*1.77f;
                p.Box(post.x,.203f,post.z,.176f,2.47f,.176f,frame);
                p.Box(post.x,.214f,post.z,.284f,.257f,.284f,Flagstone,.244f,.244f);
                Vector3 R(Vector3 dir,float r,float y)=>c+dir*r+Vector3.up*y;
                var u=R(a,2.558f,2.721f);var v=R(b,2.558f,2.721f);
                var r=R(a,1.488f,3.006f);var s=R(b,1.488f,3.006f);
                var tip=R(a,0,era==5?3.608f:4.07f);
                p.Face(u,r,s,v,roof);
                p.Face(r,tip,s,s,(i&1)==0?roof:0x477974);
                p.Beam(u,v,.115f,.142f,frame);
                p.Beam(R(a,1.77f,2.621f),R(b,1.77f,2.621f),.159f,.181f,frame);
                if(i%2==0)
                {
                    p.Beam(R(a,1.58f,.603f),R(b,1.58f,.603f),.086f,.406f,Oak);
                    p.Beam(R(a,1.742f,1.021f),R(b,1.742f,1.021f),.13f,.076f,frame);
                }
                if(!detail)continue;
                p.Beam(u,r,.083f,.096f,era==2?0x253f43:Brass);
                p.Beam(r,tip,.07f,.082f,era==2?0x253f43:Brass);
                p.Beam(R(a,1.77f,2.207f),R(a,2.29f,2.714f),.1f,.105f,Oak);
                p.Box(post.x,2.421f,post.z,.341f,.124f,.341f,Honey);
            }
            float peak=era==5?3.602f:4.067f;
            p.Drum(0,peak-.087f,z,.314f,.169f,.116f,frame,8);
            p.Drum(0,peak+.08f,z,.106f,.33f,.017f,Brass,8);
            p.Drum(0,2.355f,z,.17f,.307f,.181f,Lantern,8);
            p.Box(0,2.652f,z,.061f,peak-2.669f,.061f,frame);
        }
    }
}
