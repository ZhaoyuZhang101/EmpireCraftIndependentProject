using UnityEngine;
using Finish=Orbis.Flat.ResidentialStyle.Finish;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Ground finishes are a veneer on the same slab. At most one room
        // is open. Use two triangles per board rather than closed boxes.
        // All surfaces are at or below the shoe contact plane (y=0).
        void ResidentialFloor()
        {
            const float w=9.78f,d=7.76f;
            void Tile(float x,float z,float dx,float dz,int col,float y=-.002f)
            {
                var c=new Vector3(x,y,z);
                var u=Vector3.right*(dx*.5f);
                var v=Vector3.forward*(dz*.5f);
                m.Face(c-u-v,c-u+v,c+u+v,c+u-v,col);
            }
            int mortar=Dye(floorB,region.Paint.beam,.37f);
            int highlight=Dye(floorA,region.Paint.wall,.32f);
            var finish=FinishStyle;
            if(era==0){Tile(0,0,w,d,floorA,0);return;}
            Tile(0,0,w,d,mortar,-.006f);
            bool carpet=finish is Finish.Paper or Finish.Felt or Finish.Weave;
            bool stone=finish is Finish.Inlay or Finish.Stone or Finish.Court;
            if(era==1 && finish==Finish.Court)stone=false;
            if(modern && Suite==4){carpet=false;stone=true;}
            if(carpet && !(modern && Suite<2))
            {
                // Alternating fibre grain, bound edges and larger woven mats.
                int nx=finish==Finish.Paper?5:3+Suite%2, nz=finish==Finish.Felt?3:4;
                float dx=w/nx,dz=d/nz;
                int mat=finish==Finish.Paper?0xc4be8c:finish==Finish.Felt?0xb18b6f:0xb99862;
                for(int i=0;i<nx;i++)
                for(int j=0;j<nz;j++)
                {
                    float x=dx*(i+.5f)-w*.5f,z=dz*(j+.5f)-d*.5f;
                    bool across=((i+j+Partition)&1)!=0;
                    Tile(x,z,dx-.028f,dz-.028f,Dye(mat,(uint)(across?highlight:floorB),.38f));
                    for(int k=-1;k<=1;k+=2)
                    {
                        float sx=across?0:k*(dx*.5f-.058f);
                        float sz=across?k*(dz*.5f-.058f):0;
                        Tile(x+sx,z+sz,across?dx-.041f:.052f,across?.052f:dz-.041f,
                            finish==Finish.Felt?textile:mortar,0);
                    }
                    if(finish==Finish.Weave)
                        for(int k=-2;k<=2;k++)
                            Tile(x+k*dx*.139f,z,.027f,dz-.197f,highlight,0);
                }
                return;
            }
            if(stone)
            {
                int count=7+Suite%3,rows=count-1;
                float dx=w/count,dz=d/rows;
                bool inlay=finish==Finish.Inlay;
                int pale=Dye(modern?0xdcded9:0xd7bd98,region.Paint.wall,.42f);
                int dark=Dye(modern?0xb3b5b1:0xb28c70,region.Paint.baseStone,.51f);
                for(int j=0;j<rows;j++)
                for(int i=0;i<count;i++)
                {
                    float x=(i+.5f)*dx-w*.5f,z=(j+.5f)*dz-d*.5f;
                    bool check=((i+j+Partition)&1)==0;
                    bool edge=i==0||i+1==count||j==0||j+1==rows;
                    Tile(x,z,dx-.019f,dz-.019f,inlay?check?pale:highlight:
                        (finish==Finish.Court?(edge||!check&&Suite==0):check)?dark:pale);
                    if(inlay && (edge || check))
                    {
                        float r=(edge?.179f:.117f)*dz;
                        var c=new Vector3(x,0,z);
                        var u=Vector3.right*r;var v=Vector3.forward*r;
                        m.Face(c-u,c+v,c+u,c-v,edge?Dye(accent,(uint)pale,.28f):dark);
                    }
                }
                if(finish==Finish.Court || inlay)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Tile(0,k*(d*.5f-.398f),w-.737f,.064f,accent,0);
                        Tile(k*(w*.5f-.401f),0,.064f,d-.865f,accent,0);
                    }
                }
                return;
            }
            // Panelled rooms use parquet. Other timber dwellings have
            // staggered joints with the board direction set by the joists.
            if(era>1 && (finish==Finish.Panel || modern && Suite==2))
            {
                int cols=5+Suite%2;
                float dx=w/cols,dz=d/(cols-1);
                for(int j=0;j<cols-1;j++)
                for(int i=0;i<cols;i++)
                {
                    float x=(i+.5f)*dx-w*.5f,z=(j+.5f)*dz-d*.5f;
                    bool across=((i+j+Partition)&1)==0;
                    int strips=region.Divisions;
                    for(int k=0;k<strips;k++)
                    {
                        float r=(k+.5f)/strips-.5f;
                        Tile(x+(across?0:dx*r),z+(across?dz*r:0),
                            (across?dx:dx/strips)-.014f,(across?dz/strips:dz)-.014f,
                            (k+j)%3==0?floorB:across?floorA:highlight);
                    }
                }
                return;
            }
            bool alongX=((Suite+Partition)&1)==0;
            int courses=era==1?12:17+Suite;
            float length=alongX?w:d,pitch=(alongX?d:w)/courses;
            for(int j=0;j<courses;j++)
            {
                float lateral=pitch*(j+.5f-courses*.5f),start=-length*.5f;
                for(int i=0;i<4;i++)
                {
                    float end=i==3?length*.5f:length*((i+.476f+.23f*(j%3))/3f-.5f);
                    float mid=(start+end)*.5f;
                    Tile(alongX?mid:lateral,alongX?lateral:mid,(alongX?end-start:pitch)-.012f,
                        (alongX?pitch:end-start)-.012f,(3*i+j)%5<2?floorA:(2*i+j)%4==1?highlight:floorB);
                    start=end;
                }
            }
        }
    }
}
