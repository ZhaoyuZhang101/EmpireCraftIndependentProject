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
            // Anchor both hips at the same place on all five frames. The
            // angle and quilting of the back and the arm profiles can change.
            bool split=Suite is 1 or 4;
            bool timberSeat=FinishStyle is ResidentialStyle.Finish.Joinery or ResidentialStyle.Finish.Paper;
            int wood=timberSeat?Oak:Suite==4?Steel:trim;
            int cloth=Suite==3?Cream:accent;
            float height=Suite switch {0=>.95f,1=>1.08f,2=>.826f,3=>.881f,_=>1.164f};
            if(Suite==3)Box(x,0,z,.819f,.247f,1.934f,wood);
            else for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                m.Box(x+i*.349f,.006f,z+j*.881f,.085f,.239f,.086f,wood,.127f,.118f);
            Box(x,.238f,z,.889f,.146f,1.977f,wood);
            if(!split)Box(x-.369f,.326f,z,.18f,height-.326f,1.97f,textile);
            for(int i=-1;i<=1;i+=2)
            {
                float u=z+i*.406f,arm=z+i*.918f;
                m.Box(x+.071f,.379f,u,.728f,.177f,.804f,cloth,.691f,.786f);
                if(split)m.Box(x-.368f,.341f,z+i*.458f,.204f,height-.341f,.906f,textile,.13f,.878f);
                if(timberSeat || Suite==2)
                {
                    for(int s=-1;s<=1;s+=2)Box(x+s*.36f,.354f,arm,.085f,.338f,.093f,wood);
                    Box(x,.665f,arm,.903f,.075f,.126f,wood);
                }
                else m.Box(x,.336f,arm,.941f,.344f+Suite*.019f,.201f,textile,.881f,.159f);
                if(Suite==1 || Suite==3)
                    m.Box(x-.239f,.566f,z+i*.609f,.113f,.31f,.348f,i>0?textile:Canvas,.081f,.341f);
                if(Suite==4)
                    for(int j=0;j<3;j++)
                        Box(x-.265f,.58f,u+(j-1)*.219f,.057f,.512f,.183f,accent);
            }
        }

        void Home()
        {
            if(era==0){HearthDwelling();return;}
            // A central passage connects the entrance with the bedroom, wash
            // station, kitchen and living room. The furniture leaves an aisle
            // on both sides; a resident never needs to walk across a tabletop.
            ScreenWall(-1);ScreenWall(1);
            int back=m.IndexCount;
            PeriodBed();RegionalBed();
            Table(3.97f,2.967f,.792f,.754f,.675f,modern?Porcelain:Pine);
            if(era>1)Book(3.961f,.685f,2.788f,accent);
            else Basket(3.902f,.675f,2.794f,.173f);
            m.Drum(3.989f,.679f,3.139f,.174f,.173f,.089f,era==4?Bronze:Terra);
            m.Drum(3.989f,.85f,3.139f,modern?.213f:.086f,.221f,modern?.127f:.141f,modern?Canvas:Bronze);
            Armoire();

            PeriodKitchen();Sink(-1.592f,3.242f);
            Table(-3.341f,.549f,2.32f,.685f,.829f,modern?Cream:Pine);
            Box(-3.634f,.831f,.546f,.92f,.049f,.479f,Straw);
            Bowl(-2.594f,.834f,.544f,Apple);
            if(modern)KitchenJoinery();
            else
            {
                Pot(-4.421f,.006f,2.426f,.249f,Terra);
                if(Suite%2==0)Basket(-4.416f,.006f,1.729f,.253f);
                else Pot(-4.416f,.006f,1.857f,.241f,0x507879);
            }
            if(plan.FlipRear!=plan.FlipFront)m.MirrorLocalX(back);
            float tx=DiningX(entry);
            HomeMat(tx,-2.094f,entry<0?2.412f:entry>0?2.304f:2.432f,2.521f,era==1?Straw:textile);
            DiningTable(tx,-2.45f);
            for(int j=-1;j<=1;j+=2)
            {
                DiningSeat(tx+j*.534f,-3.296f);
                Bowl(tx+j*.566f,.77f,-2.56f,j<0?Apple:Leaf);
                Cup(tx+.08f+j*.601f,.77f,-2.166f);
            }
            Pot(tx,.77f,-2.43f,.17f,Teal);
            DryLarder();
            if(entry==0)Plant(-4.331f,0,-3.278f,.216f);
            float dx=StudyShift(entry);
            HomeMat(2.276f+dx,-1.848f,entry>0?2.294f:2.74f,2.482f,modern?Dye(0x789497,region.Paint.trim,.45f):accent,true);
            if(modern)
            {
                Couch(1.524f+dx,-1.89f);
                MediaCabinet();
                CoffeeTable(3.17f+dx,-1.788f);
            }
            else PeriodStudy(dx);
        }
    }
}
