using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        void ConcertHall()
        {
            int burgundy=Dye(textile,region.Paint.roof,.21f),oak=Dye(Oak,region.Paint.beam,.47f);
            const float dais=.308f;
            Box(0,0,2.088f,9.51f,dais,3.31f,oak);
            Box(0,dais,2.091f,9.47f,.031f,3.25f,Pine);
            Box(-.18f,0,.328f,1.73f,.154f,.26f,oak);
            // Tune the acoustic reflector spacing and profile to the hall.
            int flutes=15+2*region.Divisions+2*Partition;
            float spacing=9.114f/flutes;
            for(int j=0;j<flutes;j++)
            {
                float x=(j-(flutes-1)*.5f)*spacing;
                float u=Mathf.Abs(x)/4.56f;
                float curve=Suite switch
                {
                    0=>1-u,1=>u,2=>1-Mathf.Abs(u-.573f)*1.69f,
                    3=>.5f+.5f*Mathf.Cos(u*9.42478f),_=>1-Mathf.Floor(u*4)*.25f
                };
                float h=1.362f+.245f*region.Pitch+curve*.668f;
                Box(x,.339f,3.635f,spacing*.797f,h,.146f,(j&1)==0?Pine:oak);
                Box(x,h+.339f,3.616f,spacing*.889f,.051f,.197f,Bronze);
            }
            for(int side=-1;side<=1;side+=2)
            {
                int folds=3+Partition;
                for(int j=0;j<folds;j++)
                {
                    float w=.735f*region.Opening/folds;
                    float x=side*(4.659f-(j+.5f)*w);
                    Box(x,.339f,1.313f+.073f*j,w*1.056f,2.213f,.24f,(j&1)==0?burgundy:oak);
                    Box(x,1.303f,1.31f+j*.073f,w*1.084f,.089f,.273f,Bronze);
                }
                Box(side*4.327f,.34f,2.443f,.622f,1.309f,.49f,Coal);
                for(int j=0;j<3;j++)
                {
                    Box(side*4.327f,.463f+j*.398f,2.183f,.461f,.287f,.052f,InkBlue);
                    Box(side*4.327f,.478f+j*.398f,2.151f,.353f,.072f,.019f,Bronze);
                }
            }
            for(int j=-1;j<=1;j++)
            {
                Box(j*2.642f,2.176f,3.392f,.173f,.321f,.244f,Rail);
                Bar(j*2.642f,2.488f,3.428f,j*2.642f,2.459f,3.084f,.066f,InkBlue);
            }
            // Concert piano: raised lid, music, pedals and the original Han
            // seated hand targets. The two rows have a central access aisle.
            for(int side=-1;side<=1;side+=2)
                Box(-2.469f+side*.753f,.339f,2.716f,.113f,.659f,.143f,Coal);
            Box(-2.469f,.339f,3.372f,.122f,.697f,.121f,Coal);
            Box(-2.469f,.997f,2.927f,1.767f,.318f,1.153f,Coal);
            Box(-2.469f,1.276f,3.182f,1.704f,.658f,.486f,InkBlue);
            Box(-2.469f,1.34f,3.124f,1.824f,.067f,.617f,Coal);
            for(int j=0;j<21;j++)
            {
                float x=-3.207f+j*.074f;
                if(j<7 || j>14)Box(x,1.136f,2.253f,.067f,.033f,.249f,Porcelain);
                if(j%7 is not (2 or 6))Box(x+.034f,1.161f,2.315f,.031f,.041f,.144f,Coal);
            }
            Box(-2.469f,.341f,1.759f,.082f,.421f,.083f,Rail);
            Box(-2.469f,.757f,1.759f,.837f,.071f,.384f,burgundy);
            Box(-2.469f,1.33f,2.735f,.631f,.362f,.049f,Cream);
            for(int j=0;j<5;j++)Box(-2.469f,1.389f+j*.055f,2.707f,.531f,.013f,.012f,Rail);

            // Score stand and a second microphone for the soloist.
            Box(-.171f,.34f,1.757f,.054f,1.02f,.054f,Rail);
            Box(-.171f,1.36f,1.757f,.656f,.065f,.39f,Rail);
            Book(-.144f,1.426f,1.733f,Cream);
            m.Drum(2.358f,.34f,1.477f,.198f,.049f,.174f,Coal);
            Bar(2.358f,.384f,1.477f,2.358f,1.77f,1.477f,.041f,Steel);
            Bar(2.358f,1.74f,1.477f,2.258f,1.834f,1.769f,.067f,InkBlue);
            for(int i=0;i<3;i++)
            for(int j=-3;j<=3;j++)
            {
                if(j==0)continue;
                float x=j*1.028f,z=-.663f-i*1.15f;
                Box(x,.006f,z,.122f,.398f,.123f,Rail);
                Box(x,.398f,z,.752f,.119f,.526f,burgundy);
                float back=.439f+.053f*Partition;
                m.Box(x,.479f,z-.268f,.752f,back,.1f,burgundy,.764f-Suite*.034f,.104f);
                Box(x,back+.479f,z-.267f,.789f-Suite*.034f,.063f,.126f,oak);
                for(int side=-1;side<=1;side+=2)
                    Box(x+side*.354f,.446f,z,.056f,.207f,.492f,oak);
            }
        }

        void PracticeCourt()
        {
            Box(-.472f,.001f,0,7.446f,.009f,6.712f,Dye(0xc79354,region.Paint.wall,.23f));
            for(int i=-4;i<=3;i++)
                Box(-.478f+i*.923f,.009f,.113f,.026f,.005f,6.373f,Pine);
            for(int side=-1;side<=1;side+=2)
            {
                Box(-.477f+side*3.681f,.013f,.015f,.066f,.009f,6.518f,Cream);
                Box(-.477f,.013f,side*3.228f,7.37f,.009f,.064f,Cream);
                Box(side*1.196f,.013f,1.511f,.048f,.009f,3.437f,Cream);
            }
            Box(0,.015f,1.5f,2.332f,.003f,3.392f,textile);
            Box(0,.017f,-.175f,2.36f,.012f,.062f,Cream);
            for(int j=0;j<16;j++)
            {
                float a=j*Mathf.PI/8,b=a+Mathf.PI/8;
                float x=Mathf.Cos(a),z=Mathf.Sin(a),u=Mathf.Cos(b),v=Mathf.Sin(b);
                Bar(x*1.214f,.028f,-.179f+z*1.214f,u*1.214f,.028f,-.179f+v*1.214f,.033f,Cream);
                Bar(x*.296f,2.288f,2.391f+z*.296f,u*.296f,2.288f,2.391f+v*.296f,.036f,Terra);
                if((j&1)==0)Bar(x*.283f,2.28f,2.391f+z*.283f,u*.192f,1.976f,2.391f+v*.192f,.017f,Porcelain);
            }
            Box(0,.017f,3.431f,.154f,2.684f,.17f,Steel);
            Box(0,2.218f,2.848f,1.415f,.829f,.091f,Porcelain);
            Box(0,2.345f,2.79f,.681f,.423f,.046f,Terra);
            Box(0,2.396f,2.758f,.574f,.315f,.021f,Porcelain);
            Box(0,2.253f,2.733f,.173f,.073f,.225f,Terra);
            // Lockers, scoreboard and bench backs stay outside the lines.
            int lockers=3+Partition;
            float pitch=3.29f/lockers;
            for(int i=0;i<lockers;i++)
            {
                float x=-4.254f+(i+.5f)*pitch;
                float height=1.345f+.317f*region.Pitch+.111f*(Suite%3);
                Box(x,.015f,3.652f,pitch-.026f,height,.29f,(i&1)==0?accent:InkBlue);
                Box(x,1.102f,3.488f,pitch*.52f,.195f,.061f,Porcelain);
                Box(x+pitch*.286f,.771f,3.471f,.043f,.183f,.051f,Bronze);
                for(int j=0;j<2+Suite;j++)
                    Box(x,.218f+j*.068f,3.497f,pitch*.671f,.023f,.024f,Rail);
            }
            for(int s=-1;s<=1;s+=2)Post(2.592f+s*.88f,3.551f,2.183f,Steel,.09f);
            Box(2.592f,1.554f,3.445f,2.176f,.726f,.174f,InkBlue);
            for(int s=-1;s<=1;s+=2)
            {
                float x=2.592f+s*.511f;
                Box(x,2.107f,3.345f,.864f,.081f,.026f,s<0?textile:Canvas);
                // The board is idle between games, with two unlit digit frames.
                for(int i=-1;i<=1;i+=2)
                {
                    Box(x+i*.163f,1.644f,3.346f,.214f,.389f,.032f,Steel);
                    Box(x+i*.163f,1.687f,3.325f,.131f,.305f,.016f,InkBlue);
                }
            }
            for(int i=0;i<3;i++)
            {
                float z=-1.414f+i*1.439f;
                Box(3.937f,.009f,z,.46f,.456f,1.39f,InkBlue);
                Box(3.937f,.444f,z,.483f,.081f,1.409f,Pine);
                float top=.907f+.131f*region.Opening+.069f*Suite;
                for(int s=-1;s<=1;s+=2)Box(4.144f,.512f,z+s*.591f,.061f,top-.512f,.066f,Rail);
                Box(4.14f,top-.259f,z,.078f,.275f,1.393f,accent);
            }
            Box(-3.633f,.014f,-2.572f,.847f,.183f,.724f,Rail);
            for(int i=-1;i<=1;i++)
                m.Drum(-3.642f+i*.253f,.196f,-2.563f,.118f,.19f,.095f,Terra,8);
        }

        void SkyGallery()
        {
            // Panoramic glazing above a brass handrail. A miniature city
            // orientation table and swivelling optics face the public deck.
            for(int j=0;j<13;j++)
            {
                float x=(j-6)*.694f;
                int tone=j%4==2?0x65a1b0:0x79aeba;
                Box(x,.057f,3.593f,.681f,2.436f,.083f,tone);
                Box(x,.081f,3.514f,.043f,2.411f,.071f,Rail);
                float height=.231f+.111f*((j*19+1+Suite)%5)+.155f*region.Pitch;
                Box(x+.156f,.075f,3.524f,.261f,height,.026f,InkBlue);
                Box(x-.147f,.071f,3.522f,.297f,height*.45f,.025f,Steel);
            }
            Box(0,.934f,3.242f,8.817f,.091f,.111f,Bronze);
            for(int j=-1;j<=1;j++)
            {
                float x=j*2.581f;
                m.Drum(x,0,2.687f,.257f,.122f,.191f,Rail);
                m.Drum(x,.119f,2.687f,.103f,1.257f,.092f,Steel);
                m.Drum(x,1.364f,2.687f,.139f,.097f,.147f,Bronze);
            }
            Table(-2.162f,-1.248f,2.838f,1.544f,.823f,InkBlue);
            Box(-2.162f,.825f,-1.248f,2.723f,.045f,1.453f,0x98b48c);
            Bar(-3.426f,.878f,-1.832f,-2.429f,.878f,-1.34f,.121f,Glass);
            Bar(-2.429f,.878f,-1.34f,-1.109f,.878f,-1.345f,.123f,Glass);
            for(int j=0;j<21;j++)
            {
                float x=-3.221f+(j%7)*.354f,z=-1.872f+(j/7)*.445f;
                float rise=.065f+.023f*((j*13+homeDesign)%11);
                Box(x,.878f,z,.134f+.06f*region.Opening,rise,.123f,j%3==0?Steel:Porcelain);
                if((j+Suite)%5==0)Box(x,.878f+rise,z,.129f,.116f,.097f,accent);
            }
            Books(3.296f,.009f,-.449f,2.161f,3);
            Plant(4.378f,0,2.514f,.286f);
            Plant(-4.351f,0,2.47f,.313f);
            Stool(2.296f,-2.223f,1);
            Stool(3.045f,-2.223f,1);
        }
    }
}
