using System;
using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    // Local metres, +X across the frontage and -Z towards the street. The
    // flush edge of the apron fixes the bounds at both viewing distances.
    // The caller owns the mesh and caches it by kind, style, variant and LOD.
    internal static partial class CityAmenityArt
    {
        const int Slate=0x394c50, Steel=0x35454b, Timber=0x714633, Oak=0xaa7144,
            Honey=0xd39c5f, Brass=0xd4a357, Ivory=0xffefd0, Chalk=0xfaf3df,
            Flagstone=Masonry|0xc6b89c, Sandstone=Masonry|0xdbc6a0, Kerb=0xaba58e,
            Clay=0xb75937, Red=0xac4634, Jade=0x236d65, Glass=0x55838c,
            Lantern=CityStreetCraft.Light|0xffcf75, Sage=Leaves|0x738d48, Moss=Leaves|0x446744;
        const float Tau=2*Mathf.PI;

        internal static (float width,float depth) Size(CityBuildingKind kind)=>kind switch
        {
            CityBuildingKind.PocketPark=>(18,16),
            CityBuildingKind.PublicToilet=>(8,6),
            CityBuildingKind.Recreation=>(20,16),
            CityBuildingKind.Eatery=>(12,10),
            _=>throw new ArgumentOutOfRangeException(nameof(kind))
        };

        internal static int Style(int era)=>era>=5?5:era>=4?4:2;
        internal static int Variant(CityBuildingKind kind,int variant)
        {
            int n=kind==CityBuildingKind.Recreation?3:2;
            int i=variant%n;
            return i<0?i+n:i;
        }

        internal static Mesh Build(CityBuilding b,int variant,int era,bool detail)
        {
            variant=Variant(b.Kind,variant);
            era=Style(era);
            var draft=Prepare(b.Kind,variant,era,detail);
            return Upload(draft,b.Kind,variant,era,detail);
        }

        // The plan has already resolved the era and variant. Geometry can
        // be calculated off the main thread, independently of the city.
        internal static CityStreetCraft Prepare(CityBuildingKind kind,int variant,int era,bool detail)
        {
            var (width,depth)=Size(kind);
            var p=new CityStreetCraft();
            p.Box(0,0,0,width,.042f,depth,era==2?Sandstone:era==4?Flagstone:Masonry|0xc4c2b6);
            switch(kind)
            {
                case CityBuildingKind.PocketPark: Park(p,variant,era,detail); break;
                case CityBuildingKind.PublicToilet: Lavatory(p,variant,era,detail); break;
                case CityBuildingKind.Recreation: Recreation(p,variant,era,detail); break;
                case CityBuildingKind.Eatery: Eatery(p,variant,era,detail); break;
            }
            return p;
        }

        internal static Mesh Upload(CityStreetCraft p,CityBuildingKind kind,int variant,int era,bool detail)=>
            p.Finish($"City / {kind} {era}.{variant} "+(detail?"near":"far"));

        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static Vector3 Radial(float t,float r)=>V(Mathf.Cos(t)*r,0,Mathf.Sin(t)*r);

        // Flat inlays use one face per segment, including all the court paint.
        static void Tile(CityStreetCraft p,float x,float y,float z,float width,float depth,int colour)
        {
            float w=width*.5f,d=depth*.5f;
            p.Face(V(x-w,y,z-d),V(x-w,y,z+d),V(x+w,y,z+d),V(x+w,y,z-d),colour);
        }
        static void Line(CityStreetCraft p,Vector3 a,Vector3 b,float width,int colour)
        {
            var offset=Vector3.Cross(Vector3.up,b-a).normalized*(width*.5f);
            p.Face(a+offset,a-offset,b-offset,b+offset,colour);
        }
        static void Arc(CityStreetCraft p,Vector3 c,float r,float width,int colour,int count,
            float start=0,float sweep=Tau)
        {
            var last=Radial(start,1);
            for(int i=1;i<=count;i++)
            {
                var next=Radial(start+sweep*i/count,1);
                p.Face(c+last*(r-width*.5f),c+next*(r-width*.5f),c+next*(r+width*.5f),
                    c+last*(r+width*.5f),colour);
                last=next;
            }
        }

        // Cut-metal silhouettes on the front face, in the XY plane. These
        // remain part of the mesh at all zooms, independent of font atlases.
        static void Stroke(CityStreetCraft p,Vector3 a,Vector3 b,float width,int colour)
        {
            var offset=Vector3.Cross(Vector3.forward,b-a).normalized*(width*.5f);
            p.Face(a-offset,a+offset,b+offset,b-offset,colour);
        }
        static void Medallion(CityStreetCraft p,Vector3 c,float radius,int colour,int sides=10)
        {
            var a=c+Vector3.right*radius;
            for(int j=1;j<=sides;j++)
            {
                float t=Tau*j/sides;
                var b=c+V(radius*Mathf.Cos(t),radius*Mathf.Sin(t),0);
                p.Face(c,b,a,a,colour);
                a=b;
            }
        }

        // Seats are 46 cm above the paving. A side bench faces the centre
        // of the square, a transverse bench faces the back or the street.
        static void Bench(CityStreetCraft p,float x,float z,float length,int facing,bool detail,
            bool side=false,int timber=Oak)
        {
            Vector3 At(float u,float y,float v)=>side?V(x+v*facing,y,z+u):V(x+u,y,z+v*facing);
            void Slat(float u,float y,float v,float w,float h,float d,int colour)
            {
                var a=At(u,y,v);
                p.Box(a.x,y,a.z,side?d:w,h,side?w:d,colour);
            }
            for(int s=-1;s<=1;s+=2)
            {
                float u=s*(length*.5f-.23f);
                Slat(u,.045f,0,.105f,.408f,.408f,Steel);
                p.Beam(At(u,.407f,-.191f),At(u,.939f,-.288f),.075f,.075f,Steel);
                if(detail)
                {
                    Slat(u,.476f,.112f,.066f,.207f,.064f,Steel);
                    Slat(u,.675f,-.041f,.083f,.055f,.40f,timber);
                }
            }
            if(detail)
            {
                for(int j=-1;j<=1;j++)Slat(0,.445f,j*.162f,length,.067f,.147f,j==0?Honey:timber);
                for(int j=0;j<2;j++)Slat(0,.647f+.154f*j,-.182f-.03f*j,length,.136f,.066f,timber);
            }
            else
            {
                Slat(0,.445f,0,length,.067f,.47f,timber);
                Slat(0,.647f,-.196f,length,.29f,.066f,timber);
            }
        }

        static void Lamp(CityStreetCraft p,float x,float z,int era,bool detail)
        {
            int frame=era==2?Timber:Steel;
            float h=era==2?2.04f:era==4?2.48f:2.72f;
            p.Box(x,.04f,z,.265f,.36f,.265f,frame,.18f,.18f);
            p.Box(x,.394f,z,.106f,h-.36f,.106f,frame);
            p.Box(x,h,z,.364f,.088f,.364f,frame);
            p.Box(x,h+.084f,z,.297f,.406f,.297f,Lantern,era==4?.395f:.297f,era==4?.395f:.297f);
            p.Box(x,h+.486f,z,.534f,era==5?.093f:.218f,.534f,frame,era==5?.48f:.136f,era==5?.48f:.136f);
            if(era<5)p.Drum(x,h+.702f,z,.063f,.134f,.019f,Brass,6);
            if(!detail)return;
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
                p.Beam(V(x+i*.147f,h+.08f,z+j*.147f),
                    V(x+i*(era==4?.2f:.147f),h+.49f,z+j*(era==4?.2f:.147f)),.029f,.029f,frame);
        }

        // The crown is a pair of staggered rings, not a billboard. Bands
        // are closed from below for a pedestrian looking up through the tree.
        static void Crown(CityStreetCraft p,Vector3 c,float r,float h,int shade,int sun,
            int sides,float phase=0)
        {
            var last=Radial(phase,r);
            var a=c+last*.88f-Vector3.up*(h*.25f);
            var b=c+last*.67f+Vector3.up*(h*.55f);
            var high=c+V(.105f*r,h,-.062f*r);
            var low=c-V(.071f*r,.8f*h,.052f*r);
            for(int i=1;i<=sides;i++)
            {
                int j=i%sides;
                var next=Radial(phase+Tau*j/sides,r);
                var d=c+next*(.88f+.046f*(j%3))-Vector3.up*(h*(.25f+.08f*(j%2)));
                var e=c+next*(.67f+.053f*(j%2))+Vector3.up*(h*(.55f-.11f*(j%3)));
                p.Face(low,a,d,d,shade);
                p.Face(a,b,e,e,(j&1)==0?shade:sun);
                p.Face(a,e,d,d,shade);
                p.Face(b,high,e,e,sun);
                a=d; b=e;
            }
        }

        static void Tree(CityStreetCraft p,float x,float z,float s,int seed,bool detail)
        {
            int shade=seed%3==1?Leaves|0x537344:seed%3==0?Leaves|0x3c664c:Leaves|0x687e36;
            int light=seed%3==1?Leaves|0x94ac56:seed%3==0?Leaves|0x70954c:Leaves|0xa8b94d;
            var root=V(x,.061f,z);
            p.Drum(x,.06f,z,.226f*s,3.044f*s,.086f*s,0x654830,detail?7:5);
            for(int i=0;i<3;i++)
            {
                float angle=seed*1.4f+i*Tau/3;
                var at=root+(Radial(angle,.73f)+Vector3.up*(2.91f+.29f*i))*s;
                if(detail)p.Beam(root+Vector3.up*(1.55f+.25f*i)*s,at,.123f*s,.118f*s,Timber);
                Crown(p,at,1.06f*s,1.08f*s,shade,light,detail?7:4,angle);
            }
            Crown(p,root+Vector3.up*4.047f*s,1.344f*s,1.261f*s,shade,light,detail?8:5,.32f*seed);
            if(!detail)return;
            for(int i=0;i<3;i++)
            {
                var dir=Radial(seed+i*Tau/3,1);
                p.Beam(root+Vector3.up*.056f+dir*.391f*s,root+Vector3.up*.315f*s,.15f*s,.116f*s,Timber);
                Crown(p,root+(dir*.769f+Vector3.up*(4.014f+.13f*i))*s,.594f*s,.61f*s,light,
                    seed%3==1?Leaves|0xafbd64:Leaves|0x90ad61,5,seed);
            }
        }

        static void Planter(CityStreetCraft p,float x,float z,float w,float d,int flowers,bool detail)
        {
            p.Box(x,.044f,z,w*.935f,.309f,d*.935f,Clay,w,d);
            p.Box(x,.344f,z,w+.049f,.079f,d+.049f,0xce8351);
            Tile(p,x,.425f,z,w-.126f,d-.126f,0x534631);
            int n=Mathf.Max(2,Mathf.RoundToInt(Mathf.Max(w,d)*1.72f));
            for(int j=0;j<n;j++)
            {
                float t=(j+.5f)/n-.5f;
                var c=V(x+(w>=d?w*t:0),.532f,z+(w>=d?0:d*t));
                Crown(p,c,.34f,.287f,Moss,Sage,detail?6:4,j);
                if(detail)
                {
                    for(int k=0;k<3;k++)
                    {
                        var bud=c+Radial(j+Tau*k/3,.158f)+Vector3.up*(.209f+.042f*(k%2));
                        Crown(p,bud,.095f,.102f,flowers,k==1?Ivory:flowers,4,j);
                    }
                }
                else p.Drum(c.x,.727f,c.z,.114f,.088f,.092f,flowers,4);
            }
        }
    }
}
