using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region=Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal static class CityCommonArt
    {
        // One model per district and detail level. The entrance is on local
        // +Z and aligns with the walk from the seats in the central court.
        internal static Mesh Pavilion(Region region,bool detail)
        {
            var p=new CityStreetCraft();
            bool tiled=region is Region.East or Region.Japan;
            bool ochre=region is Region.Mediterranean or Region.Earth;
            int roof=tiled?0x354d59:ochre?0x994d39:0x376257;
            int lit=tiled?0x475e6a:ochre?0xb56340:0x497469;
            int post=tiled?0x963d2a:0x735041;
            const int stone=Masonry|0xbfb394,cap=Masonry|0xddcfaf,wood=0x9b6c49,trim=0xe0b260;
            p.Drum(0,0,0,3.58f,.12f,3.54f,stone,16);
            p.Drum(0,.12f,0,3.26f,.14f,3.23f,cap,16);
            p.Drum(0,.26f,0,2.98f,.11f,2.94f,wood,16);
            p.Drum(0,3.43f,0,3.61f,.17f,3.77f,post,8,wood);
            p.Drum(0,3.60f,0,3.79f,.14f,3.37f,roof,8,lit);
            p.Drum(0,3.74f,0,3.37f,1.43f,1.03f,roof,8,lit);
            p.Drum(0,5.17f,0,1.05f,.21f,.96f,wood,8);
            p.Drum(0,5.38f,0,1.19f,.72f,.18f,roof,8,lit);
            p.Drum(0,6.10f,0,.19f,.32f,.044f,trim,8);
            for(int i=0;i<8;i++)
            {
                Vector3 Dir(float k)=>Quaternion.Euler(0,k*45,0)*Vector3.forward;
                var d=Dir(i+.5f);var next=Dir(i+1.5f);
                var a=d*2.51f;var b=next*2.51f;
                p.Drum(a.x,.37f,a.z,.217f,.38f,.19f,stone,8);
                p.Drum(a.x,.75f,a.z,.137f,2.56f,.125f,post,8);
                p.Drum(a.x,3.31f,a.z,.19f,.12f,.28f,wood,8);
                p.Beam(a+Vector3.up*3.26f,b+Vector3.up*3.26f,.127f,.16f,post);
                if(i%2==0)
                {
                    p.Beam(a+Vector3.up*1.29f,b+Vector3.up*1.29f,.11f,.10f,wood);
                    p.Beam(a*.91f+Vector3.up*.79f,b*.91f+Vector3.up*.79f,.45f,.12f,wood);
                }
                if(!detail)continue;
                for(int side=-1;side<=1;side+=2)
                    p.Beam(a+Vector3.up*2.71f,Vector3.Lerp(a,Dir(i+.5f+side)*2.51f,.28f)+
                        Vector3.up*3.3f,.092f,.105f,wood);
                p.Drum(a.x,.73f,a.z,.178f,.079f,.179f,trim,8);
                p.Drum(a.x,3.16f,a.z,.157f,.073f,.157f,trim,8);
                if(i%2==0)
                {
                    for(int j=1;j<6;j++)
                    {
                        var at=Vector3.Lerp(a,b,j/6f);
                        p.Beam(at+Vector3.up*.45f,at+Vector3.up*1.28f,.048f,.048f,post);
                    }
                }
                else
                {
                    var l=d*2.02f;
                    p.Drum(l.x,3.02f,l.z,.041f,.39f,.041f,post,5);
                    p.Drum(l.x,2.64f,l.z,.112f,.38f,.159f,CityStreetCraft.Light|0xffc16c,8);
                    p.Drum(l.x,2.57f,l.z,.083f,.07f,.135f,post,8);
                    p.Drum(l.x,3.02f,l.z,.18f,.072f,.078f,post,8);
                }
                var ridge=Dir(i);
                p.Beam(ridge*3.77f+Vector3.up*3.65f,ridge*3.36f+Vector3.up*3.79f,.10f,.12f,lit);
                p.Beam(ridge*3.36f+Vector3.up*3.79f,ridge+Vector3.up*5.23f,.105f,.12f,lit);
                p.Beam(ridge*1.18f+Vector3.up*5.42f,ridge*.18f+Vector3.up*6.14f,.076f,.088f,lit);
                if(tiled)p.Beam(ridge*3.06f+Vector3.up*3.87f,ridge*3.78f+Vector3.up*4.11f,.10f,.14f,roof);
            }
            return p.Finish("Park / octagonal shelter");
        }

        internal static Mesh Flowers(bool honey,bool detail)
        {
            var p=new CityStreetCraft();
            int light=Leaves|(honey?0xf3b647:0xdf7b86),shade=Leaves|(honey?0xe47b30:0xb34751);
            const int stone=Masonry|0xb9a185;
            p.Box(0,0,0,2.06f,.18f,1.02f,stone,2.12f,1.08f);
            p.Box(0,.18f,0,2.18f,.077f,1.14f,Masonry|0xded0ae);
            p.Box(0,.257f,0,1.94f,.083f,.91f,0x674a37);
            for(int k=-1;k<=1;k++)
            {
                float x=.59f*k;
                p.Drum(x,.28f,0,.32f,.22f,.44f,Leaves|0x457044,7);
                p.Drum(x,.5f,0,.44f,.183f,.197f,Leaves|0x679343,7);
                p.Drum(x,.65f,0,.18f,.127f,.096f,light,5,shade);
                if(!detail)continue;
                for(int j=0;j<7;j++)
                {
                    float a=(j+k*.4f)*Mathf.PI*2/7;
                    float u=x+Mathf.Cos(a)*.274f,v=Mathf.Sin(a)*.284f;
                    int flower=j%4==0?Leaves|0xffefbe:j%2==0?light:shade;
                    float y=.62f+(j%3)*.055f;
                    p.Drum(u,.48f,v,.023f,y-.48f,.012f,Leaves|0x427136,4);
                    p.Drum(u,y,v,.023f,.087f,.105f,flower,5);
                    p.Drum(u,y+.087f,v,.041f,.027f,.025f,Leaves|0xfad576,4);
                }
            }
            return p.Finish("Park / flowering border");
        }
    }
}
