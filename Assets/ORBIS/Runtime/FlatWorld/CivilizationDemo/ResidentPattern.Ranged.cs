using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        void Bow()
        {
            bool composite=troop==Unit.CompositeArcher;
            var x=Vector3.right;
            var y=Vector3.up;
            var z=Vector3.forward;
            // Bow, string and arrow are independent from the forearm.
            // Both string ends ride on the bow, the nock on the drawing hand.
            Rod(LeftGrip,Hide,BowHold-y*.115f,BowHold+y*.115f,.022f);
            for(int side=-1;side<=1;side+=2)
            {
                var u=y*side*(composite?.51f:.65f);
                var root=BowHold+u*.153f;
                var belly=BowHold+u*.353f+z*(composite?.012f:.002f);
                var arc=BowHold+u*.589f-z*.038f;
                var knee=BowHold+u*.803f-z*(composite?.116f:.123f);
                var horn=BowHold+u*.929f-z*(composite?.113f:.185f);
                var end=BowHold+u-z*(composite?.065f:.204f);
                Rod(LeftGrip,Ash,root,belly,.018f,.021f);
                Rod(LeftGrip,Ash,belly,arc,.021f,.016f);
                Rod(LeftGrip,composite?coat:Walnut,arc,knee,.016f,.012f);
                Rod(LeftGrip,composite?Linen:Ash,knee,horn,.013f,.009f);
                Rod(LeftGrip,composite?Brass:Ash,horn,end,.009f,.006f);
                Rod(LeftGrip,trim,root,root+u*.053f,.022f);
                var r=x*.0023f;
                int a=KitPoint(end-r,LeftGrip,Linen),b=KitPoint(end+r,LeftGrip,Linen);
                int c=KitPoint(Draw+r,RightGrip,Linen),d=KitPoint(Draw-r,RightGrip,Linen);
                Panel(a,b,c,d);
            }
            var shaft=(BowHold+Vector3.up*.048f-Draw).normalized;
            // Feathered nock and tip travel with the draw. A reserve sheaf
            // leans away from the ear on the opposite shoulder.
            Rod(RightGrip,Ash,Draw,Draw+shaft*.671f,.005f);
            Rod(RightGrip,Iron,Draw+shaft*.671f,Draw+shaft*.727f,.017f,.0016f);
            Rod(RightGrip,Linen,Draw+shaft*.034f,Draw+shaft*.112f,.012f,.005f);
            Quiver();
        }

        void Quiver()
        {
            var a=Mid(.955f,-.149f)-Vector3.right*.104f;
            var b=Mid(1.428f,-.178f)+Vector3.right*.157f;
            var u=(b-a).normalized;
            Rod(Chest,Hide,a,b,.049f,.078f,10);
            Rod(Chest,Strap,b-u*.064f,b,.08f,.082f,10);
            Rod(Chest,trim,b-u*.04f,b-u*.026f,.082f,0,10);
            Rod(Chest,Strap,b,b+u*.002f,.069f,0,10);
            for(int i=0;i<5;i++)
            {
                var p=b+new Vector3(.043f*Mathf.Sin(i*2.4f),0,.041f*Mathf.Cos(i*2.4f));
                var tail=p+u*(.174f+i%3*.026f)+Vector3.right*(i*.011f-.022f);
                Rod(Chest,Ash,p-u*.042f,tail,.006f,0,5);
                Rod(Chest,(i&1)==0?Linen:Vermilion,tail-u*.074f,tail,.006f,.016f,5);
            }
        }

        void SmallArm(bool crossbow)
        {
            var u=Axis;
            var p=Stock;
            var q=Quaternion.LookRotation(u,Vector3.up);
            var r=q*Vector3.right;
            var v=q*Vector3.up;
            Vector3 At(float f,float up=0,float side=0)=>p+f*u+v*up+r*side;
            void Piece(float at,float h,float width,float depth,float length,Surface paint)=>
                Case(RightGrip,paint,At(at,h),new Vector3(width,depth,length),q);
            bool heavyGun=troop==Unit.HeavyMachineGun;
            bool tube=troop==Unit.AtgmSamSquad;
            var stock=modern?Gunmetal:Walnut;
            // Follow the comb, wrist and heel of the stock. Retain the
            // original grip, support socket and sight line through recoil.
            int[] rear=null;
            void Carve(float f,float bottom,float top,float width)
            {
                var ring=new int[8];
                for(int i=0;i<8;i++)
                {
                    float a=Tau*i/8;
                    float z=Ease(Mathf.Cos(a),.31f);
                    ring[i]=KitPoint(At(f,Mathf.Lerp(bottom,top,.5f+.5f*z),
                        -width*Ease(Mathf.Sin(a),.28f)),RightGrip,stock);
                }
                if(rear==null)Close(ring,false);else Join(rear,ring);
                rear=ring;
            }
            Carve(-.326f,-.097f,.036f,.029f);
            Carve(-.215f,-.048f,.048f,.028f);
            Carve(-.147f,-.024f,.049f,.024f);
            Carve(-.104f,-.013f,.035f,.022f);
            Carve(-.023f,-.014f,.066f,.025f);
            Close(rear,true);
            Piece(-.326f,-.031f,.062f,.139f,.021f,modern?Black:Bronze);
            Piece(.12f,.041f,.069f,.076f,.342f,stock);
            if(crossbow)
            {
                Piece(.298f,.038f,.066f,.067f,.342f,Ash);
                Piece(.189f,.079f,.012f,.013f,.523f,Iron);
                Rod(RightGrip,Brass,At(.406f,.065f,-.075f),At(.406f,.065f,.075f),.034f);
                for(int i=-1;i<=1;i+=2)
                {
                    var tip=At(.273f,.088f,.402f*i);
                    Rod(RightGrip,Walnut,At(.403f,.066f),At(.37f,.08f,.275f*i),.029f,.019f);
                    Rod(RightGrip,Iron,At(.37f,.08f,.275f*i),tip,.021f,.007f);
                    Rod(RightGrip,Linen,tip,At(.03f,.088f),.004f);
                }
                Rod(RightGrip,Ash,At(.036f,.094f),At(.517f,.094f),.008f);
                Rod(RightGrip,Steel,At(.517f,.094f),At(.581f,.094f),.022f,.002f);
                Quiver();
                return;
            }
            if(tube)
            {
                Rod(RightGrip,Olive,At(-.364f,.126f),At(.676f,.126f),.077f,0,12);
                for(int i=0;i<3;i++)
                {
                    float k=i==0?-.342f:i==1?.184f:.645f;
                    Rod(RightGrip,Gunmetal,At(k-.04f,.126f),At(k+.044f,.126f),.095f,0,12);
                }
                Rod(RightGrip,Black,At(.685f,.126f),At(.696f,.126f),.077f,0,12);
                Piece(.121f,.224f,.08f,.076f,.158f,Iron);
                Piece(.335f,.038f,.041f,.156f,.055f,Black);
                return;
            }
            float length=modern?(heavyGun?.821f:.546f):industrial?.775f:troop==Unit.HandCannoneer?.66f:.987f;
            float radius=troop==Unit.HandCannoneer?.045f:heavyGun?.03f:.019f;
            Rod(RightGrip,modern?Black:Iron,At(.071f,.076f),At(length,.076f),radius,0,8);
            Rod(RightGrip,modern?Iron:Brass,At(length-.098f,.076f),At(length,.076f),radius*1.23f,0,8);
            Rod(RightGrip,Black,At(length,.076f),At(length+.008f,.076f),radius*.74f);
            Piece(.327f,.043f,.058f,.062f,modern?.25f:.38f,stock);
            Piece(length-.058f,.113f,.022f,.054f,.024f,Gunmetal);
            if(modern)
            {
                Piece(.097f,.057f,.065f,.101f,.305f,Gunmetal);
                Piece(.016f,-.028f,.046f,.138f,.049f,Black);
                if(!heavyGun)
                {
                    Piece(.138f,-.034f,.051f,.122f,.076f,Black);
                    Case(RightGrip,Gunmetal,At(.151f,-.107f),
                        new Vector3(.052f,.073f,.079f),q*Quaternion.Euler(-19f,0,0));
                }
                Piece(.123f,.12f,.036f,.038f,.201f,Black);
                Rod(RightGrip,Iron,At(.027f,.157f),At(.181f,.157f),.032f);
                Rod(RightGrip,new Surface(0x286d79,Metal),At(.182f,.157f),At(.188f,.157f),.025f);
                for(int j=0;j<6;j++)
                    Piece(.243f+.029f*j,.063f,.068f,.073f,.013f,Black);
                if(heavyGun)
                {
                    Case(RightGrip,Olive,At(.173f,-.011f,.078f),new Vector3(.108f,.156f,.171f),q);
                    Case(RightGrip,Gunmetal,At(.173f,.042f,.081f),new Vector3(.119f,.029f,.177f),q);
                    for(int i=-1;i<=1;i+=2)
                        Rod(RightGrip,Gunmetal,At(.563f,.082f),At(.613f,-.224f,.102f*i),.011f);
                }
                if(troop==Unit.PulseLaserSquad)
                    Piece(.38f,.098f,.078f,.024f,.168f,new Surface(0x65c6ca,Metal));
            }
            else
            {
                Rod(RightGrip,Brass,At(-.018f,.057f,.041f),At(.131f,.057f,.041f),.017f);
                if(industrial)
                {
                    Rod(RightGrip,Iron,At(-.019f,.074f),At(.177f,.074f),.027f);
                    Rod(RightGrip,Iron,At(.011f,.071f,.02f),At(-.018f,.031f,.081f),.011f,.016f);
                    Piece(.111f,-.009f,.051f,.097f,.106f,Gunmetal);
                }
                else
                {
                    Rod(RightGrip,Iron,At(.038f,.052f,.045f),At(.004f,.127f,.045f),.012f);
                    if(troop!=Unit.HandCannoneer)
                    {
                        Piece(length*.595f,.052f,.039f,.03f,length*.584f,Walnut);
                        Piece(length*.82f,.061f,.047f,.065f,.019f,Bronze);
                    }
                }
                for(int i=0;i<3;i++)
                {
                    float s=.238f+.097f*i;
                    Piece(s,.056f,.066f,.086f,.024f,Bronze);
                }
                if(troop==Unit.MatchlockPike||troop==Unit.LineMusketeer)
                    Rod(RightGrip,Steel,At(length-.033f,.057f),At(length+.226f,.058f),.019f,.002f);
            }
        }
    }
}
