using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        internal static readonly Vector3 RightHand=new(.272f,.761f,.028f);
        internal static readonly Vector3 LeftHand=new(-.212f,.761f,.028f);
        // Keep grip spaces consistent with HanTownVillager.ReadyPose.
        internal static readonly Vector3 Draw=new(.112f,1.115f,.20f);
        internal static readonly Vector3 BowHold=new(-.136f,1.246f,.414f);
        internal static readonly Vector3 Stock=new(.118f,1.088f,.207f);
        internal static readonly Vector3 Axis=new Vector3(-.48f,.515f,.697f).normalized;
        internal static float ForeLength(Unit unit)=>unit==Unit.HeavyCrossbow?.278f:
            unit is Unit.ModernAssault or Unit.PulseLaserSquad?.244f:.311f;

        void Weapons()
        {
            switch(troop)
            {
                case Unit.Clubman:
                    StoneTools(false);
                    break;
                case Unit.CopperAxeman:
                    StoneTools(true);
                    Shield(.23f,.267f);
                    break;
                case Unit.IronSwordsman:
                    Sword(RightGrip,RightHand,new Vector3(.143f,.879f,.456f),.72f);
                    Shield(.301f,.421f);
                    break;
                case Unit.BronzeSpearman:
                case Unit.SteelPikeman:
                    Spear(RightGrip,RightHand,new Vector3(.127f,.86f,.494f),
                        troop==Unit.BronzeSpearman?1.246f:1.864f);
                    if(troop==Unit.BronzeSpearman)Shield(.262f,.336f);
                    break;
                case Unit.StoneSlinger:
                    Sling();
                    break;
                case Unit.CompositeArcher:
                case Unit.SimpleBowman:
                    Bow();
                    break;
                case Unit.HeavyCrossbow:
                    SmallArm(true);
                    break;
                case Unit.LightHorseman:
                case Unit.HeavyCataphract:
                case Unit.ScoutOutrider:
                    // Inverse of the seated wrist. Allow for the forward
                    // pitch of the rider at full gallop, clearing the ears.
                    Spear(32,RightHand,new Vector3(.303f,-.192f,.944f),early?1.19f:1.69f);
                    break;
                case Unit.CuirassierDragoon:
                    Sword(32,RightHand,new Vector3(.178f,-.13f,.984f),.82f);
                    break;
                default:SmallArm(false);break;
            }
        }

        void StoneTools(bool axe)
        {
            var u=new Vector3(.17f,.828f,.52f).normalized;
            var f=Vector3.ProjectOnPlane(Vector3.forward,u).normalized;
            var end=RightHand+u*.572f;
            Rod(RightGrip,Walnut,RightHand-u*.154f,end+u*.094f,.024f,.029f,8);
            Rod(RightGrip,Buff,RightHand-u*.109f,RightHand+u*.113f,.028f);
            for(int i=-2;i<=2;i++)
                Rod(RightGrip,Strap,RightHand+u*(i*.041f),RightHand+u*(i*.041f+.012f),.03f);
            if(axe)
            {
                var a=end-f*.048f;
                var b=end+f*.154f;
                var c=end+f*.178f;
                var w=Vector3.Cross(f,u)*.021f;
                for(int j=-1;j<=1;j+=2)
                {
                    Patch(RightGrip,Bronze,a+w*j-u*.041f,b+w*(j*.32f)-u*.109f,b+w*(j*.32f)+u*.085f,a+w*j+u*.061f);
                    Patch(RightGrip,Brass,b+w*(j*.32f)-u*.109f,c-u*.114f,c+u*.088f,b+w*(j*.32f)+u*.085f);
                }
                Patch(RightGrip,Bronze,a-w+u*.061f,b-w*.32f+u*.085f,b+w*.32f+u*.085f,a+w+u*.061f);
                Patch(RightGrip,Bronze,a-w-u*.041f,a+w-u*.041f,b+w*.32f-u*.109f,b-w*.32f-u*.109f);
                Rod(RightGrip,Brass,end-u*.067f,end+u*.078f,.041f);
            }
            else
            {
                var stone=new Surface(0x766f63);
                var a=end-f*.088f;
                var b=end+f*.048f;
                Rod(RightGrip,stone,a,b,.043f,.076f,7);
                Rod(RightGrip,stone,b,end+f*.134f,.076f,.038f,7);
                for(int j=-1;j<=1;j+=2)
                {
                    var d=Vector3.Cross(u,f)*(.056f*j);
                    Rod(RightGrip,Linen,end+d-u*.082f-f*.033f,end+d+u*.086f+f*.047f,.008f);
                    Rod(RightGrip,Buff,end+d-u*.082f+f*.047f,end+d+u*.086f-f*.033f,.008f);
                    Rod(RightGrip,Buff,end+u*(j*.068f),end+u*(j*.098f),.036f);
                }
            }
        }

        void Sling()
        {
            var palm=RightHand;
            var pouch=palm+new Vector3(.111f,.41f,.201f);
            for(int side=-1;side<=1;side+=2)
                Rod(RightGrip,Buff,palm+Vector3.up*.028f*side,pouch+Vector3.right*.026f*side,.005f);
            Case(RightGrip,Hide,pouch,new Vector3(.074f,.045f,.066f),Quaternion.Euler(11,-8,-15));
            Rod(RightGrip,Iron,pouch,pouch+Vector3.up*.041f,.032f,.018f,7);
            Pouch(Hips,new Vector3(Centre-.164f,.943f,.067f),.117f,.145f,Buff,-59);
        }

        void Sword(int joint,Vector3 hand,Vector3 axis,float length)
        {
            axis.Normalize();
            bool curved=mounted || culture is Culture.Japan or Culture.Arab or Culture.India;
            bool shortBlade=culture==Culture.Roma;
            if(shortBlade)length*=.841f;
            var v=Vector3.Cross(axis,Vector3.right).normalized;
            // Roll the blade into a three-quarter presentation. The bevel
            // remains visible even in the edge-on ready pose.
            var sideways=(v*.742f+Vector3.Cross(v,axis)*.67f).normalized;
            var ridge=Vector3.Cross(sideways,axis);
            var root=hand+axis*.106f;
            Rod(joint,Strap,hand-axis*.122f,root,.019f,0,8);
            Rod(joint,trim,hand-axis*.151f,hand-axis*.119f,.023f,.032f,8);
            Rod(joint,Bronze,hand-axis*.118f,hand-axis*.103f,.025f,.021f,8);
            float quillon=shortBlade?.067f:Eastern?.076f:.113f;
            if(culture==Culture.Japan)
                Rod(joint,Brass,root-axis*.011f,root+axis*.009f,.063f,.065f,10);
            else for(int i=-1;i<=1;i+=2)
            {
                var end=root+sideways*(i*quillon);
                var hook=end+axis*(Eastern?.024f:-.012f);
                Rod(joint,trim,root,hook,.022f,.012f,6);
                Rod(joint,Bronze,hook-sideways*(i*.008f),hook+sideways*(i*.007f),.016f,.012f,6);
            }
            Rod(joint,Brass,root,root+axis*.031f,.031f,.023f,8);
            if(curved&&mounted)
                Rod(joint,Brass,root-sideways*.095f,hand-axis*.098f-sideways*.046f,.008f);
            float width=shortBlade?.042f:curved?.028f:.034f;
            var tip=root+axis*length+sideways*(curved?.104f:0);
            for(int i=-1;i<=1;i+=2)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    var steel=j==1?Steel:Steel.Tint(.744f);
                    var r=ridge*(i*.009f);
                    var e=sideways*(j*width);
                    Vector3 Along(float f)=>root+axis*(length*f)+sideways*(curved?.104f*f*f:0);
                    var a=Along(.038f);var b=Along(.474f);var c=Along(shortBlade?.741f:.848f);
                    void Flute(Vector3 p,Vector3 q,float x,float y)
                    {
                        Patch(joint,steel,p+r*x,q+r*y,q+(e*.73f+r*.35f)*y,p+(e*.73f+r*.35f)*x);
                        Patch(joint,Edge,p+(e*.73f+r*.35f)*x,q+(e*.73f+r*.35f)*y,q+e*y,p+e*x);
                    }
                    Flute(a,b,1,.937f);Flute(b,c,.937f,.741f);
                    Stitch(KitPoint(c+r*.741f,joint,steel),KitPoint(tip,joint,steel),KitPoint(c+e*.741f,joint,steel));
                }
            }
        }

        void Spear(int joint,Vector3 hand,Vector3 direction,float length)
        {
            var u=direction.normalized;
            var basePoint=hand-u*(mounted?.41f:.574f);
            var neck=hand+u*(length-.22f);
            var steel=early?new Surface(0x9a9993):troop==Unit.BronzeSpearman?Bronze:Steel;
            Rod(joint,Ash,basePoint,neck,.019f,.016f,8);
            Rod(joint,Strap,hand-u*.128f,hand+u*.141f,.022f);
            Rod(joint,steel,basePoint-u*.061f,basePoint+u*.041f,.009f,.023f);
            Rod(joint,steel,neck-u*.084f,neck,.023f,.029f,8);
            var wing=Vector3.Cross(u,Mathf.Abs(u.z)>.9f?Vector3.up:Vector3.forward).normalized;
            var face=Vector3.Cross(wing,u);
            var point=neck+u*.23f;
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                var tang=neck+u*.056f;
                var ridge=face*(i*.016f);
                var edge=wing*(j*(heavy?.037f:.046f));
                var dye=j>0?steel:steel.Tint(.83f);
                Patch(joint,dye,neck+ridge,tang+ridge,tang+edge,neck+edge*.321f);
                Stitch(KitPoint(tang+ridge,joint,dye),KitPoint(point,joint,dye),KitPoint(tang+edge,joint,dye));
            }
            Rod(joint,early?Linen:Brass,neck-u*.074f,neck-u*.044f,.026f);
            if(heavy||Eastern||mounted)
            {
                var p=neck-u*.077f;
                var d=Vector3.ProjectOnPlane(mounted?Vector3.down:Vector3.back,u).normalized;
                for(int i=-1;i<=1;i+=2)
                {
                    var off=Vector3.right*(i*.018f);
                    RibbonStrip(joint,coat,u*.032f,p+off,p+off+d*.123f-u*.028f,p+off+d*.244f-u*(.056f+i*.027f));
                }
            }
        }
    }
}
