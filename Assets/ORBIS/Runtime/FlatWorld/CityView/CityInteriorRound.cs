using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        internal const float RoundSill=.645f;
        const float Portal=.774f;
        Vector3 Corner(int i)
        {
            float a=(i%sides)*(2*Mathf.PI/sides);
            return new Vector3(5*Mathf.Cos(a),0,4*Mathf.Sin(a));
        }

        // Same phase as Builder.Prism and Form.Round. Split a panel where
        // it meets either jamb, even if the south pole is itself a corner.
        void RoundPanels(CityStreetCraft wall,int group)
        {
            bool upper=group>=0;
            float h=upper?(era==0?1.28f:2.17f):RoundSill;
            int fill=era==0?0xc59861:body;
            for(int part=0;part<sides*2;part++)
            {
                int i=part/2;
                var a=Corner(i);var b=Corner(i+1);
                var mid=(a+b)*.5f;
                int arc=Mathf.Abs(mid.x)/5>Mathf.Abs(mid.z)/4 ? mid.x>0?1:3 : mid.z>0?2:0;
                if(upper && arc!=group)continue;
                bool jamb=false;
                if(mid.z<-2.4f && b.x>-Portal && a.x<Portal)
                {
                    if(a.x>=-Portal-.001f && b.x<=Portal+.001f)continue;
                    if((part&1)==0 && a.x<-Portal)b=Vector3.Lerp(a,b,(-Portal-a.x)/(b.x-a.x));
                    else if((part&1)!=0 && b.x>Portal)a=Vector3.Lerp(a,b,(Portal-a.x)/(b.x-a.x));
                    else continue;
                    jamb=true;
                }
                else if((part&1)!=0)continue;
                var normal=Vector3.Cross(Vector3.up,b-a).normalized;
                var outwards=normal*.086f;
                void Panel(float y,float top,int c)
                {
                    var u=Vector3.up*y;var v=Vector3.up*top;
                    wall.Face(a+outwards+u,a+outwards+v,b+outwards+v,b+outwards+u,c);
                    wall.Face(a-outwards+u,b-outwards+u,b-outwards+v,a-outwards+v,c);
                    wall.Face(a-outwards+v,b-outwards+v,b+outwards+v,a+outwards+v,trim);
                }
                void Band(float y,float size,int colour)
                {
                    var t=Vector3.up*y;
                    wall.Beam(a+t,b+t,size,size,colour);
                }
                if(upper && !jamb && i%3==1)
                {
                    Panel(0,h*.225f,fill);
                    Panel(h*.748f,h,fill);
                    Band(h*.226f,.12f,Oak);
                    Band(h*.744f,.11f,Oak);
                    for(int k=1;k<=5;k++)
                    {
                        var p=Vector3.Lerp(a,b,k/6f);
                        wall.Box(p.x,h*.22f,p.z,.052f,h*.53f,.052f,trim);
                    }
                }
                else
                {
                    Panel(0,h,fill);
                    if(era<=1)
                    {
                        for(int j=0;j<3;j++)
                        {
                            var v=Vector3.up*(h*(.14f+j*.29f))-outwards;
                            wall.Beam(a+v,b+v,.043f,.043f,j==1?Oak:Straw);
                        }
                        if(i%2==0 && !jamb)
                        {
                            var v=outwards*1.25f;
                            wall.Beam(a-v,b-v+Vector3.up*h,.076f,.079f,Pine);
                            wall.Beam(b-v,a-v+Vector3.up*h,.076f,.079f,Pine);
                        }
                    }
                }
                Band(h-.04f,.138f,trim);
                if(!upper)Band(.087f,.154f,Oak);
                wall.Drum(a.x,0,a.z,.128f,h,.107f,trim);
                if(jamb)wall.Drum(b.x,0,b.z,.128f,h,.107f,trim);
            }
            if(!upper)Box(0,-.018f,-3.84f,1.62f,.066f,.269f,Oak);
            if(group==0)
            {
                for(int s=-1;s<=1;s+=2)
                    wall.Box(s*Portal,0,-3.836f,.113f,h,.249f,Oak);
                wall.Box(0,h-.073f,-3.829f,1.935f,.124f,.253f,trim);
            }
        }

        void RoundFloor()
        {
            for(int i=0;i<sides;i++)
            {
                var a=Corner(i);var b=Corner(i+1);
                var drop=Vector3.down*.176f;
                m.Face(Vector3.zero,b,a,a,(i&1)==0?floorA:floorB);
                m.Face(a+drop,a,b,b+drop,Oak);
                var up=Vector3.up*.006f;
                m.Face(a*.83f+up,b*.83f+up,b*.89f+up,a*.89f+up,i%2==0?Straw:textile);
            }
            RoundPanels(m,-1);
        }

        Mesh RoundWall(int group)
        {
            var wall=new CityStreetCraft();
            RoundPanels(wall,group);
            if(group==2)CouncilDisplay(wall);
            return wall.Finish("City / "+sides+" sided house · arc "+group);
        }
    }
}
