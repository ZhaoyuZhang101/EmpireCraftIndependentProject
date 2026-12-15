using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityPlazaArt
    {
        static void Bird(CityStreetCraft p,CityPlazaPart part,int dye,bool detail)
        {
            int sideSign=dye>=2?-1:1;
            dye&=1;
            int back=dye==0?0x8795a8:0xeee8d9;
            int breast=dye==0?0x9aa5b2:0xfffaec, head=dye==0?0x435360:0xe5dfcf;
            int feather=dye==0?0x4f6176:0xc2c5c1;
            if(part==CityPlazaPart.Wing)
            {
                // Upper coverts, the dark bars of the secondaries and
                // individually splayed primary tips. One mesh for both wings.
                Vector3 At(float x,float y,float z)=>new Vector3(x*sideSign,y,z);
                var shoulder=new Vector3(0,0,0);
                for(int i=0;i<6;i++)
                {
                    var root=At(.064f,.014f,(i-2)*.018f);
                    var tip=At(.227f+.021f*i,-.046f+.006f*i,-.137f+.028f*i);
                    p.Beam(root,tip,.013f,.04f,i<4 ? feather : head);
                }
                p.Beam(shoulder,At(.146f,.027f,-.013f),.034f,.149f,back);
                p.Beam(At(.121f,.027f,-.019f),At(.185f,.022f,-.044f),.017f,.166f,head);
                p.Beam(At(.138f,.029f,-.027f),At(.171f,.028f,-.038f),.02f,.167f,breast);
                return;
            }
            bool soaring=part==CityPlazaPart.Flight;
            int count=detail?8:5;
            // Local +Z faces the beak. Origin is at the perch.
            p.Box(0,.061f,-.017f,.072f,.048f,.124f,breast,.126f,.196f);
            p.Box(0,.105f,-.017f,.126f,.058f,.195f,back,.091f,.149f);
            p.Beam(new Vector3(0,.121f,.045f),new Vector3(0,.208f,.084f),.084f,.082f,head);
            p.Drum(0,.169f,.067f,.052f,.026f,.041f,dye==0?0x346b68:0xeae2d1,count);
            p.Drum(0,.193f,.087f,.046f,.051f,.041f,head,count);
            p.Drum(0,.243f,.087f,.041f,.021f,.019f,head,count);
            p.Beam(new Vector3(0,.224f,.114f),new Vector3(0,.214f,.171f),.018f,.026f,0xd09967);
            for(int side=-1;side<=1;side+=2)
            {
                p.Beam(new Vector3(.015f*side,.117f,-.059f),new Vector3(side*.026f,.136f,-.204f),.052f,.026f,feather);
                if(detail)
                {
                    p.Box(side*.039f,.222f,.104f,.009f,.016f,.017f,Gold);
                    p.Box(side*.044f,.224f,.107f,.008f,.012f,.011f,0x201d1b);
                }
                if(soaring)continue;
                p.Beam(new Vector3(side*.061f,.135f,.042f),new Vector3(side*.056f,.146f,-.147f),.039f,.066f,feather);
                p.Beam(new Vector3(side*.061f,.146f,.042f),new Vector3(side*.057f,.155f,-.072f),.042f,.067f,back);
                p.Beam(new Vector3(side*.029f,.084f,.021f),new Vector3(side*.031f,.009f,0),.016f,.014f,0xb66248);
                p.Box(side*.03f,.003f,.022f,.027f,.014f,.051f,0xc0684e);
            }
        }
    }
}
