using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        void Mattress(float x,float z,float width=1.84f,bool hospital=false)
        {
            int frame=hospital ? Steel : Oak;
            int blanket=hospital ? 0x77a6b1 : textile;
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                Post(x+i*(width*.5f-.09f),z+j, .52f,frame,.102f);
                if(hospital) m.Drum(x+i*(width*.5f-.09f),0,z+j,.088f,.084f,.088f,Rail);
            }
            Box(x,.292f,z,width,.13f,2.17f,frame);
            Box(x,.422f,z,width-.095f,.184f,2.10f,Porcelain);
            Box(x,.216f,z+1.093f,width,modern?.775f:1.07f,.119f,frame);
            Box(x,.483f,z+1.013f,width-.113f,.407f,.065f,hospital?Glass:modern?Canvas:accent);
            Box(x,.603f,z-.286f,width-.018f,.114f,1.45f,blanket);
            Box(x,.702f,z+.354f,width-.03f,.054f,.189f,hospital?Porcelain:Cream);
            if(hospital) Box(x,.602f,z+.73f,width*.73f,.145f,.41f,Porcelain);
            else for(int i=-1;i<=1;i+=2)Box(x+i*.236f*width,.601f,z+.74f,.39f*width,.149f,.407f,Cream);
            if(!hospital && !modern && timber)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    Post(x+i*(width*.5f-.034f),z+1.04f,1.92f,Walnut,.077f);
                    Box(x+i*(width*.5f-.15f),.737f,z+.95f,.165f,1.18f,.147f,accent);
                }
                Box(x,1.881f,z+1.04f,width+.1f,.12f,.125f,Walnut);
            }
        }

        void Sink(float x,float z)
        {
            Box(x,0,z,1.03f,.768f,.77f,modern?0xb1bdc2:Oak);
            Box(x,.765f,z,1.086f,.118f,.849f,modern?Porcelain:InkBlue);
            m.Drum(x,.871f,z,.291f,.106f,.363f,modern?Porcelain:Steel,11);
            m.Drum(x,.977f,z,.313f,.012f,.311f,Glass,11);
            if (modern)
            {
                Box(x,.874f,z+.292f,.065f,.42f,.071f,Rail);
                Box(x,1.251f,z+.193f,.077f,.067f,.229f,Steel);
                Box(x,1.169f,z+.081f,.072f,.138f,.071f,Rail);
                Box(x,1.47f,z+.377f,.93f,.741f,.086f,trim);
                Box(x,1.514f,z+.329f,.817f,.64f,.029f,0xa1c4cb);
            }
            else
            {
                Bar(x-.49f,.135f,z+.382f,x-.49f,1.407f,z+.382f,.076f,trim);
                Box(x,1.327f,z+.382f,1.01f,.082f,.075f,trim);
                Box(x+.235f,.924f,z+.34f,.304f,.457f,.056f,Cream);
            }
        }

        void Stove(float x,float z)
        {
            Box(x,0,z,1.4f,.847f,.92f,modern?Steel:0x96634a);
            Box(x,.816f,z,1.49f,.108f,1.01f,modern?InkBlue:0x565653);
            Box(x,.157f,z-.468f,.941f,.45f,.056f,Coal);
            if (modern)
            {
                Box(x,.648f,z-.471f,1.14f,.091f,.082f,Porcelain);
                for (int i=0;i<4;i++) Box(x-.43f+.27f*i,.661f,z-.539f,.075f,.065f,.076f,Rail);
                Box(x,1.915f,z,1.52f,.167f,.901f,Steel);
                m.Box(x,2.06f,z,1.51f,.28f,.876f,Rail,.835f,.602f);
                Box(x,2.332f,z,.771f,.331f,.599f,Steel);
            }
            else
            {
                m.Box(x,1.95f,z+.13f,1.37f,.691f,.719f,0x9a735b,.46f,.38f);
                Box(x,2.64f,z+.13f,.48f,.413f,.411f,0x775745);
                for(int i=-1;i<=1;i+=2) Box(x+i*.565f,0,z-.48f,.17f,.746f,.084f,0xaf8062);
            }
            m.Drum(x,.923f,z,.328f,.059f,.333f,Coal,10);
            m.Drum(x,.976f,z,.201f,.222f,.334f,modern?Steel:InkBlue,10);
            m.Drum(x,1.189f,z,.277f,.03f,.277f,0xdca04b,10);
            for(int i=-1;i<=1;i+=2) Box(x+i*.356f,1.122f,z,.135f,.06f,.097f,Walnut);
        }
        void Couch(float x,float z)
        {
            Box(x,.092f,z,.865f,.297f,1.98f,Walnut);
            Box(x-.367f,.313f,z,.205f,.665f,2.02f,textile);
            for(int i=-1;i<=1;i+=2)
            {
                Box(x+.071f,.366f,z+i*.406f,.698f,.19f,.799f,modern?accent:Straw);
                Box(x,.336f,z+i*.918f,.984f,.354f,.201f,textile);
                Box(x-.207f,.572f,z+i*.584f,.155f,.382f,.407f,i>0?Canvas:0xe4ae68);
            }
        }

        void Home()
        {
            if(era==0){HearthDwelling();return;}
            // A central passage connects the entrance with the bedroom, wash
            // station, kitchen and living room. The furniture leaves an aisle
            // on both sides; a resident never needs to walk across a tabletop.
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*3.609f,.006f,.068f,2.408f,.805f,.102f,body);
                Box(s*3.609f,.808f,.068f,2.408f,.066f,.149f,trim);
                if(era==1)
                {
                    for(int j=0;j<8;j++)
                        Box(s*.762f,.007f,1.43f+j*.302f,.098f,j%2==0?.947f:.833f,.278f,j%2==0?Straw:Pine);
                    Box(s*.762f,.731f,2.49f,.147f,.074f,2.438f,Oak);
                    continue;
                }
                Box(s*.762f,.006f,2.472f,.105f,1.07f,2.63f,body);
                Box(s*.762f,1.067f,2.472f,.134f,.058f,2.67f,trim);
                for(int i=0;i<5;i++) Box(s*.762f,1.12f,1.85f+i*.442f,.062f,.661f,.064f,trim);
                Box(s*.762f,1.776f,2.747f,.109f,.061f,2.03f,trim);
            }
            PeriodBed();
            Table(3.97f,2.967f,.792f,.754f,.675f,modern?Porcelain:Pine);
            if(era>1)Book(3.961f,.685f,2.788f,accent);
            else Basket(3.902f,.675f,2.794f,.173f);
            m.Drum(3.989f,.679f,3.139f,.174f,.173f,.089f,era==4?Bronze:Terra);
            m.Drum(3.989f,.85f,3.139f,modern?.213f:.086f,.221f,modern?.127f:.141f,modern?Canvas:Bronze);
            Box(4.374f,.006f,1.089f,.735f,1.468f,1.55f,modern?0xc4a584:Oak);
            for(int i=0;i<3;i++)
            {
                Box(3.999f,.106f+i*.443f,1.089f,.067f,.393f,1.393f,modern?body:Pine);
                Box(3.958f,.343f+i*.443f,1.089f,.041f,.06f,.268f,Bronze);
            }
            Plant(4.237f,1.471f,1.459f,.193f);

            PeriodKitchen();Sink(-1.592f,3.242f);
            Table(-3.341f,.549f,2.32f,.685f,.829f,modern?Cream:Pine);
            Box(-3.634f,.831f,.546f,.92f,.049f,.479f,Straw);
            Bowl(-2.594f,.834f,.544f,Apple);
            Pot(-4.421f,.006f,2.461f,.282f,Terra);
            Pot(-4.416f,.006f,1.857f,.241f,0x507879);
            float tx=DiningX(entry);
            Rug(tx,-2.094f,3.024f,2.521f,era==1?Straw:textile);
            Table(tx,-2.45f,1.94f,.918f);
            for(int j=-1;j<=1;j+=2)
            {
                Stool(tx+j*.534f,-3.296f,era<=2?0:1);
                Bowl(tx+j*.566f,.77f,-2.56f,j<0?Apple:Leaf);
                Cup(tx+.08f+j*.601f,.77f,-2.166f);
            }
            Pot(tx,.77f,-2.43f,.17f,Teal);
            if(era==1)
            {
                for(int i=0;i<3;i++)Basket(-4.30f+i*.607f,.009f,-.419f,.281f);
            }
            else Books(-3.78f,.008f,-.342f,1.681f,2);
            if(entry==0)Plant(-4.392f,0,-3.278f,.27f);
            float dx=StudyShift(entry);
            Rug(2.276f+dx,-1.848f,2.74f,2.482f,modern?0x789497:accent);
            if(modern)
            {
                Couch(1.524f+dx,-1.89f);
                Box(4.325f,.007f,-1.337f,.669f,.576f,1.968f,Oak);
                Box(4.33f,.583f,-1.337f,.163f,.152f,.435f,Coal);
                Box(4.29f,.732f,-1.337f,.142f,1.022f,1.668f,Coal);
                Box(4.207f,.79f,-1.337f,.037f,.909f,1.539f,InkBlue);
                Table(3.17f+dx,-1.788f,.655f,1.15f,.448f,Canvas);
                Book(3.142f+dx,.448f,-2.043f,accent);Cup(3.254f+dx,.448f,-1.588f);
            }
            else PeriodStudy(dx);
        }
    }
}
