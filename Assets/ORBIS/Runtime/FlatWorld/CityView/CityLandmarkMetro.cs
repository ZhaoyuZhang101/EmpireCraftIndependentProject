using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        // The station entrance replaces the normal front porch. All steps,
        // glass, supports and wayfinding fit inside its 1.434 m projection.
        // Signals and waiting pedestrians keep the entire public sidewalk.
        void MetroExit(float x,float y,float face,float width)
        {
            const int Line=0x196581,Aqua=0x87b2be;
            float half=width*.5f,z=face-.042f;
            Box(x,y,z-.038f,width*.918f,2.611f,.132f,Slate);
            float jamb=half*.894f;
            for(int side=-1;side<=1;side+=2)
            {
                Box(x+side*jamb,y,z-.162f,.119f,2.842f,.237f,SteelLight);
                Box(x+side*half*.421f,y+.069f,z-.123f,width*.399f,2.429f,.067f,DeepGlass,0,Pane(side<0?7:8,true));
                if(!medium)continue;
                Box(x+side*half*.421f,y+.985f,z-.169f,width*.381f,.085f,.037f,Ice);
                Box(x+side*half*.421f,y+.715f,z-.169f,width*.381f,.061f,.037f,Line);
                Box(x+side*.117f,y+.79f,z-.182f,.039f,.607f,.074f,SteelLight);
                Beam(new Vector3(x+side*jamb,y+2.125f,z-.212f),
                     new Vector3(x+side*jamb,y+2.666f,z-1.207f),.089f,Steel);
            }
            Box(x,y+.001f,z-.57f,width,.076f,1.126f,Granite);
            Box(x,y+.079f,z-.957f,width*.876f,.012f,.235f,Gold);
            Box(x,y+2.625f,z-.626f,width,.098f,1.271f,Line);
            if(medium)
            {
                Box(x,y+2.569f,z-.797f,width*.895f,.049f,.167f,Ice,0,NightAccent);
                int sheets=near?7:3;
                for(int i=0;i<sheets;i++)
                {
                    float gx=x-half+(i+.5f)*width/sheets;
                    Box(gx,y+2.719f,z-.594f,width/sheets-.029f,.058f,1.104f,i%2==0?Glass:Aqua);
                }
            }
            Box(x,y+2.58f,z-1.238f,width,.381f,.117f,Line);
            Box(x,y+2.592f,z-1.312f,width*.989f,.049f,.023f,Gold);
            // A compact, illuminated M and directional arrows. The symbol
            // faces the street even when the block is mirrored at a corner.
            float front=z-1.328f;
            Box(x,y+2.682f,z-1.266f,.889f,.626f,.117f,Line);
            for(int s=-1;s<=1;s+=2)
            {
                Box(x+s*.248f,y+2.772f,front,.078f,.439f,.041f,Ice,0,NightAccent);
                Beam(new Vector3(x+s*.243f,y+3.178f,front),
                     new Vector3(x,y+2.898f,front),.072f,Ice,NightAccent);
                if(!near)continue;
                float sx=x+s*(half-.336f);
                Box(sx,y+2.765f,front,.284f,.042f,.027f,Ice,0,NightAccent);
                for(int i=-1;i<=1;i+=2)
                    Beam(new Vector3(sx+s*.048f,y+2.797f+i*.092f,front),
                         new Vector3(sx-s*.133f,y+2.786f,front),.045f,Ice,NightAccent);
            }
        }
    }
}
