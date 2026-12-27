using System.Collections.Generic;
using UnityEngine;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        // Standards stream together in the prevailing wind, with a smaller
        // deflection from marching. A turned rank no longer flips its flag.
        static float ClothBearing(float yaw)=>-21f-19f*Mathf.Sin(yaw*Mathf.Deg2Rad);

        static Mesh BuildRegimentBannerMesh(RtsUnit unit)
        {
            var p=new List<Vector3>(132);
            var pigment=new List<Color32>(132);
            var uv=new List<Vector3>(132);
            var tris=new List<int>(252);
            int Stitch(Vector3 v, Color32 c,Vector3 data=default)
            {
                p.Add(v);pigment.Add(c);uv.Add(data);
                return p.Count-1;
            }
            void Triangle(int i,int j,int k){tris.Add(i);tris.Add(j);tris.Add(k);}
            var wood=new Color32(92,60,32,255);
            var gold=new Color32(225,178,87,255);
            var brass=new Color32(153,101,46,255);
            void Staff(float y0,float r0,float y1,float r1,Color32 c,Color32 d)
            {
                const int sides=7;
                int start=p.Count;
                for(int j=0;j<sides;j++)
                {
                    float a=j*Mathf.PI*2/sides;
                    var r=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                    Stitch(Vector3.up*y0+r*r0,c);
                    Stitch(Vector3.up*y1+r*r1,d);
                    int left=start+j*2,right=start+(j+1)%sides*2;
                    Triangle(left,right,left+1);Triangle(right,right+1,left+1);
                }
            }
            Staff(0,.034f,2.94f,.024f,wood,wood);
            Staff(1.98f,.044f,2.09f,.043f,brass,gold);
            Staff(2.86f,.044f,2.97f,.045f,brass,gold);
            Staff(2.97f,.032f,3.06f,.082f,brass,gold);
            Staff(3.06f,.082f,3.27f,.003f,gold,new Color32(251,231,162,255));
            bool horse=unit.Arm==RtsArmType.Cavalry;
            bool bow=unit.Arm==RtsArmType.Archer;
            bool gun=unit.Arm==RtsArmType.Artillery;
            float length=horse?1.66f:bow?1.42f:1.17f;
            float height=horse?.64f:gun?.91f:.85f;
            float symbol=horse?2:bow?3:gun?4:1;
            // Preserve the state's heraldic colour at the hoist. The broad
            // field and the arm emblem stay readable in a civil war.
            uint ink=unit.TeamRgb;
            var realm=new Color32((byte)(ink>>16),(byte)(ink>>8),(byte)ink,255);
            var team=unit.Side==0 ? new Color32(37,92,166,255) : new Color32(171,51,32,255);
            const int steps=14;
            for(int j=0;j<=steps;j++)
            {
                float along=j/(float)steps;
                int start=p.Count;
                for(int row=-1;row<=1;row++)
                {
                    float upper=2.88f-height*.5f;
                    float x=.028f+length*along;
                    if(row==0 && !bow)x-=Mathf.Pow(along,4)*(horse?.42f:gun?.06f:.22f);
                    float reach=1-along*(bow?.74f:horse?.26f:.04f);
                    float y=upper+height*row*.5f*reach-.066f*along;
                    float z=.059f*Mathf.Sin((x-.028f)*6.25f-.23f*row);
                    var field=j<2?realm:team;
                    Stitch(new Vector3(x,y,z),field,new Vector3((x-.028f)/length,row,symbol));
                    if(j>0 && row>=0)
                    {
                        int b=start+row;
                        Triangle(b-3,b,b+1);Triangle(b-3,b+1,b-2);
                    }
                }
            }
            var mesh=new Mesh {name="Regimental colours"};
            mesh.SetVertices(p);mesh.SetUVs(0,uv);mesh.SetColors(pigment);mesh.SetTriangles(tris,0);
            mesh.RecalculateNormals();
            var bounds=mesh.bounds;
            bounds.Expand(.35f);
            mesh.bounds=bounds;
            return mesh;
        }
    }
}
