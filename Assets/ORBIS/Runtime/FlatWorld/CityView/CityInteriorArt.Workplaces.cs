using UnityEngine;
using Screen=Orbis.Flat.ResidentialStyle.Screen;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Leave the surveyed production line, cargo docks, emergency bay,
        // floor zero and the pathfinder's walkable elevations unchanged.
        // Set tile courses on the slab. Hidden box bottoms and sides are
        // unnecessary in this view, especially on large public floors.
        void WorkplaceFloor()
        {
            bool service=use is CityInteriorUse.Hospital or CityInteriorUse.Station or CityInteriorUse.Metro
                or CityInteriorUse.Factory or CityInteriorUse.Supermarket or CityInteriorUse.Depot
                or CityInteriorUse.FishShop or CityInteriorUse.Parcel;
            bool ceremonial=use is CityInteriorUse.Civic or CityInteriorUse.Academy or CityInteriorUse.TeaHouse;
            bool hot=use is CityInteriorUse.Forge or CityInteriorUse.Pottery or CityInteriorUse.StoneYard;
            bool masonry=service || hot || ceremonial && era>=2 || region.Rooms is ResidentialStyle.Finish.Stone
                or ResidentialStyle.Finish.Inlay;
            const float width=9.78f,depth=7.76f;
            void Lay(float x,float z,float w,float d,int color,float height)
            {
                var c=new Vector3(x,height,z);
                var a=new Vector3(.5f*w,0,0);
                var b=new Vector3(0,0,.5f*d);
                m.Face(c-a-b,c-a+b,c+a+b,c+a-b,color);
            }
            int joint=Dye(floorB,region.Paint.beam,.318f);
            int inset=service?Dye(floorA,region.Paint.trim,.267f):
                hot?Dye(floorB,region.Paint.baseStone,.723f):Dye(floorA,region.Paint.trim,.48f);
            int timber=Dye(floorB,region.Paint.beam,.18f);
            Lay(0,0,width,depth,joint,-.008f);
            bool cross=Partition==1 || Partition==3;
            float length=cross?depth:width,span=cross?width:depth;
            int rows=masonry?5+Suite+Partition:era<=1?10+Suite:16+Suite;
            int count=masonry?5+region.Divisions+(Suite==3?1:0):2+region.Divisions%3;
            float step=length/count,pitch=span/rows;
            float gap=service?.008f:.014f;
            float overlap=Mathf.Clamp(.37f*region.Pitch+.28f*(1-region.Opening),.178f,.596f);
            for(int i=0;i<rows;i++)
            {
                float v=(i+.5f)*pitch-.5f*span;
                // Alternating half-bond or a three-course running bond.
                // Turn the courses across the room on the adjoining plan.
                float offset=Partition<2?(i%2)*overlap*step:(i%3)*(.234f+.234f*overlap)*step;
                for(int j=0;j<=count;j++)
                {
                    float l=Mathf.Max(0,j*step-offset),r=Mathf.Min(length,(j+1)*step-offset);
                    if(r-l<=gap)continue;
                    float u=.5f*(r+l-length);
                    int tone=(j+3*i+Suite)%7==0?timber:((i+2*j+Partition)%3==0?floorB:floorA);
                    if((j==1 || j==count-1) && ceremonial && Partition<2)tone=inset;
                    float dx=r-l-gap,dz=pitch-gap;
                    if(cross)Lay(v,u,dz,dx,tone,-.004f);
                    else Lay(u,v,dx,dz,tone,-.004f);
                }
            }
            // Scribed borders around the vestibule. No step or runner
            // across a vehicle lane, service door or the corner stair.
            float band=.063f+.086f*region.Overhang;
            float xEdge=4.726f-.14f*region.Opening;
            float zEdge=3.532f-.028f*region.Divisions;
            for(int side=-1;side<=1;side+=2)
            {
                if(ServiceSide!=side)Lay(side*xEdge,0,band,zEdge*2,inset,0);
                Lay(0,side*zEdge,xEdge*2+band,band,joint,0);
                if(ceremonial || !service && Suite==2)
                {
                    float aisle=1.046f+.074f*Suite;
                    Lay(side*aisle,0,band*.72f,zEdge*2-band,accent,0);
                    for(int i=0;i<region.Divisions;i++)
                        Lay(side*(aisle+.204f),((i+.5f)/region.Divisions-.5f)*zEdge*2,
                            .213f,.258f,inset,0);
                }
            }
        }

        // Furniture varies inside its original working envelope. Tabletops
        // retain the same height as the actor's grasp and crafting effects.
        void WorkTableBase(float x,float z,float w,float d,float h)
        {
            int wood=modern?Rail:trim;
            int brace=modern?Steel:accent;
            int count=2+region.Divisions%3;
            float along=w*.5f-.107f;
            float end=d*.5f-.109f;
            if(Suite==1 || Suite==3)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    float at=x+s*along*.857f;
                    if(Suite==1)
                    {
                        Box(at,0,z,.098f,h-.077f,d-.196f,wood);
                        Box(at,.018f,z,.162f,.077f,d-.083f,brace);
                    }
                    else
                    {
                        Bar(at,.059f,z-end,at,h-.107f,z+end,.085f,wood);
                        Bar(at,.059f,z+end,at,h-.107f,z-end,.085f,wood);
                        Box(at,0,z,.122f,.087f,d-.092f,brace);
                    }
                }
                Box(x,h*.52f,z,w-.225f,.063f,.074f,wood);
            }
            else
            {
                for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                {
                    float at=x+i*along,edge=z+j*end;
                    Post(at,edge,h-.06f,wood,.088f);
                    if(Suite==4)Box(at,.01f,edge,.127f,.14f,.128f,brace);
                }
                if(Suite==2)
                    for(int i=0;i<count;i++)
                        Box(x,.118f,z+((i+.5f)/count-.5f)*(d-.229f),w-.13f,.054f,(d-.267f)/count,brace);
            }
            Box(x,h-.164f,z,w-.16f,.09f,d-.16f,brace);
        }

        void WindowReturn(CityStreetCraft w,float x,float span)
        {
            // Inside the moving wall assembly. It follows the cut plane
            // rather than leaving fixed blinds suspended over the room.
            int n=Mathf.Clamp(region.Divisions+Partition,3,8);
            int wood=modern?Rail:(int)region.Paint.beam;
            if(region.Windows is Screen.Shutter or Screen.Slat or Screen.Mat)
            {
                for(int j=0;j<2+Suite;j++)
                    w.Box(x,1.274f-.096f*j,.116f,span,.061f,.091f,j%2==0?wood:accent);
                for(int s=-1;s<=1;s+=2)
                    w.Box(x+s*.311f*span,.815f,.176f,.026f,.522f,.034f,Canvas);
            }
            else if(region.Windows==Screen.Arch)
            {
                var start=new Vector3(x-span*.5f,.89f,.101f);
                for(int j=1;j<=n;j++)
                {
                    float t=j*Mathf.PI/n;
                    var end=new Vector3(x-span*.50f*Mathf.Cos(t),.89f+.414f*Mathf.Sin(t),.101f);
                    w.Beam(start,end,.083f,.087f,accent);
                    start=end;
                }
            }
            else if(region.Windows==Screen.Beam || region.Windows==Screen.Carved)
            {
                for(int i=0;i<n;i++)
                {
                    float l=x+span*((float)i/n-.5f),r=l+span/n;
                    w.Beam(new Vector3(l,i%2==0?.967f:1.287f,.11f),
                        new Vector3(r,i%2==0?1.287f:.967f,.11f),.061f,.063f,wood);
                }
            }
            else if(region.Windows!=Screen.Glazing)
            {
                for(int i=0;i<=n;i++)
                    w.Box(x+span*((float)i/n-.5f),.965f,.101f,.047f,.381f,.056f,wood);
                w.Box(x,1.148f,.114f,span,.053f,.047f,accent);
            }
        }
    }
}
