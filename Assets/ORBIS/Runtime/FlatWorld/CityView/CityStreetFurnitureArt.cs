using UnityEngine;

namespace Orbis.Flat
{
    // +Z faces the footway. The thin plinth rises from the earth layer to
    // pavement level. Its front edge ends at the outside of the street.
    internal static class CityStreetFurnitureArt
    {
        const int Iron=0x344646, Oak=0xa7754a, Honey=0xc7945a, Silver=0xb5c4c2;

        internal static Mesh Build(bool bench,bool modern,bool detail)
        {
            var p=new CityStreetCraft();
            p.Box(0,0,0,bench?2.19f:1.012f,.084f,.856f,modern?0xb7b8ae:0xb9a890);
            if(bench)Seat(p,modern,detail);
            else Bin(p,modern,detail);
            return p.Finish(bench?"Street / backed bench":"Street / litter bin");
        }

        static void Seat(CityStreetCraft p,bool modern,bool detail)
        {
            int leg=modern?Iron:0x52463b;
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*.757f;
                p.Box(x,.084f,.034f,.124f,.405f,.409f,leg,.128f,.287f);
                p.Beam(new Vector3(x,.417f,-.179f),new Vector3(x,1.017f,-.31f),.07f,.068f,leg);
                p.Box(x,.539f,.163f,.062f,.204f,.076f,leg);
                p.Box(x,.717f,-.018f,.077f,.058f,.481f,leg);
                if(!detail)continue;
                p.Box(x,.085f,.013f,.216f,.054f,.537f,leg);
                p.Box(x,.772f,-.013f,.103f,.029f,.439f,Honey);
                for(int j=-1;j<=1;j+=2)p.Drum(x,.137f,.012f+j*.196f,.027f,.018f,.026f,Silver,5);
            }
            if(!detail)
            {
                p.Box(0,.479f,.041f,1.974f,.068f,.48f,Oak);
                p.Box(0,.683f,-.223f,1.974f,.307f,.112f,Oak);
                return;
            }
            p.Box(0,.374f,.011f,1.726f,.089f,.099f,leg);
            for(int j=0;j<4;j++)
                p.Box(0,.479f,-.14f+.121f*j,1.974f,.068f,.109f,(j&1)==0?Oak:Honey);
            for(int j=0;j<3;j++)
                p.Box(0,.685f+j*.109f,-.207f-.024f*j,1.974f,.089f,.071f,j==1?Honey:Oak);
        }

        static void Bin(CityStreetCraft p,bool modern,bool detail)
        {
            if(!modern)
            {
                p.Drum(0,.084f,0,.235f,.091f,.226f,Iron,8);
                p.Drum(0,.158f,0,.223f,.726f,.322f,Oak,10,Honey);
                p.Drum(0,.857f,0,.334f,.058f,.333f,Iron,10);
                p.Drum(0,.913f,0,.266f,.009f,.254f,0x282a29,10);
                if(detail)for(int i=0;i<2;i++)
                    p.Drum(0,.224f+.432f*i,0,.249f+.059f*i,.062f,.252f+.059f*i,Iron,10);
                return;
            }
            // Separate deposit apertures, rain hood, liner doors and a
            // small bottle/can pictogram. No extra material or text object.
            p.Box(0,.084f,0,.699f,.105f,.462f,Iron);
            p.Box(0,.176f,0,.774f,.686f,.513f,0x495c60,.812f,.527f);
            p.Box(0,.846f,0,.819f,.196f,.406f,0x202c31);
            for(int j=-1;j<=1;j++)
                p.Box(j*.397f,.835f,0,.039f,.233f,.549f,Iron);
            p.Box(0,1.034f,0,.888f,.072f,.612f,Iron,.846f,.579f);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*.201f;
                int band=s<0?0x267d99:0x477d4e;
                p.Box(x,.222f,.265f,.361f,.626f,.049f,band);
                p.Box(x,.806f,-.266f,.367f,.053f,.041f,band);
                p.Box(x,.806f,.298f,.367f,.053f,.04f,Silver);
                if(!detail)continue;
                p.Box(x,.436f,.296f,s<0?.078f:.112f,.16f,.018f,0xf0efe1);
                p.Box(x,.589f,.297f,s<0?.038f:.118f,s<0?.068f:.024f,.018f,0xf0efe1);
                p.Box(x,.298f,.297f,.122f,.026f,.018f,Silver);
                p.Box(x,.358f,.297f,.202f,.017f,.018f,Silver);
            }
        }
    }
}
