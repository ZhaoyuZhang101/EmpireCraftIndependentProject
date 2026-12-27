using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        // The kit is part of the soldier mesh. It uses the same skin weights,
        // outline, sun, shadow and hit reactions, including in the city batches.
        // Material numbers match hanArmour in HanTailoring.cginc.
        internal Bounds Envelope;
        internal bool FixedWeapon=>UsesTwoHands(troop);
        internal static bool UsesTwoHands(Unit id)=>id is Unit.SimpleBowman or Unit.CompositeArcher or Unit.HeavyCrossbow or
            Unit.MatchlockPike or Unit.LineMusketeer or Unit.BoltRifleman or Unit.ModernAssault or Unit.HandCannoneer or
            Unit.HeavyMachineGun or Unit.AtgmSamSquad or Unit.PulseLaserSquad;
        const int Woven=40, Facing=41, Lames=42, Metal=43, Leather=44, Enamel=45,
            Mail=46, Felt=47, Camo=48, Timber=49,
            Fluted=51, Russet=52, Kersey=53, Shell=54, Fringe=55;
        const int Helm=242, Chest=18, Waist=19, Hips=20, LeftGrip=301, RightGrip=302;
        readonly struct Surface
        {
            public readonly int Rgb,Pattern;
            public Surface(int rgb,int pattern=Woven) { Rgb=rgb;Pattern=pattern; }
            public Surface Finish(int finish)=>new(Rgb,finish);
            public Surface Tint(float value)
            {
                int rgb=Rgb;
                int C(int n)=>Mathf.Clamp(Mathf.RoundToInt(((rgb>>n)&255)*value),0,255)<<n;
                return new Surface(C(16)|C(8)|C(0),Pattern);
            }
        }

        static readonly Surface Brass=new(0xe2b966,Metal), Bronze=new(0xb27a47,Metal),
            Steel=new(0xafc0cd,Metal), Edge=new(0xe2e9eb,Metal), Iron=new(0x536372,Metal),
            Gunmetal=new(0x303c48,Metal), Buff=new(0xbd8752,Leather), Hide=new(0x7b4930,Leather),
            Strap=new(0x4b3328,Leather), DarkBoot=new(0x34282a,Leather), Ash=new(0xb4804c,Timber),
            Walnut=new(0x68402a,Timber), Linen=new(0xeeddbc), Black=new(0x232733,Felt),
            Vermilion=new(0xc4432c,Felt), Olive=new(0x6e765c,Camo);
        Surface coat,accent,panels,trim,backing;
        Unit troop;
        bool early,light,powder,industrial,modern,heavy;
        bool Eastern=>culture is Culture.Huaxia or Culture.Manzhou or Culture.Japan or Culture.China or
            Culture.Aosong or Culture.Shanhai or Culture.Emperor;
        bool Steppe=>culture is Culture.Youmu or Culture.Xizang or Culture.WinterCamp;
        bool Desert=>culture is Culture.Arab or Culture.Kosher or Culture.Swahili or Culture.Persepolis or Culture.India;
        bool Woodlands=>culture is Culture.Aztec or Culture.Bantu or Culture.Zulu or Culture.Ojibwe;
        bool Nordic=>culture is Culture.Viking or Culture.Germanic or Culture.Slavonic;

        void Commission(Unit unit)
        {
            troop=unit;
            early=unit is Unit.Clubman or Unit.StoneSlinger or Unit.ScoutOutrider;
            light=unit is Unit.SimpleBowman or Unit.CompositeArcher or Unit.LightHorseman or Unit.CopperAxeman;
            powder=unit is Unit.MatchlockPike or Unit.LineMusketeer or Unit.HandCannoneer or Unit.CuirassierDragoon;
            industrial=unit==Unit.BoltRifleman;
            modern=unit is Unit.ModernAssault or Unit.HeavyMachineGun or Unit.AtgmSamSquad or Unit.PulseLaserSquad;
            heavy=unit is Unit.HeavyCataphract or Unit.SteelPikeman or Unit.IronSwordsman or Unit.HeavyCrossbow;
            ChooseLivery();
        }

        // A closed curved fist around the original palm socket. The tips,
        // knuckle ridge and the thumb use the same handle as the weapon hand.
        int[] FieldHand(int side,int hand,int fore,float x,int count)
        {
            int[] row=null;
            void Fold(float y,float offset,float z,float width,float depth,float blend=0)
            {
                row=Band(count,hand,Skin,2,x+side*offset,y,z,width,depth,fore,blend,.32f,row);
            }
            Fold(.704f,-.006f,.018f,.021f,.026f);
            Close(row,false);
            Fold(.715f,.002f,.02f,.032f,.042f);
            Fold(.728f,.003f,.023f,.035f,.046f);
            Fold(.766f,.003f,.023f,.037f,.047f);
            Fold(.783f,.002f,.021f,.036f,.043f,.035f);
            Fold(.809f,0,.012f,.031f,.035f,.48f);
            var thumb=Band(7,hand,Skin,2,x-side*.031f,.741f,.046f,.011f,.009f);
            Close(thumb,false);
            thumb=Band(7,hand,Skin,2,x-side*.036f,.754f,.055f,.013f,.013f,previous:thumb);
            thumb=Band(7,hand,Skin,2,x-side*.029f,.775f,.056f,.017f,.016f,previous:thumb);
            thumb=Band(7,hand,Skin,2,x-side*.016f,.791f,.032f,.019f,.02f,previous:thumb);
            Close(thumb,true);
            return row;
        }

        void FieldDress(bool freeHands)
        {
            Envelope=new Bounds(new Vector3(0,.93f,0),new Vector3(1.55f,2.02f,1.92f));
            var boots=(early?Hide:DarkBoot.Tint(1.3f)).Finish(Russet);
            var pants=modern?Olive.Tint(.87f):industrial?new Surface(0x77694f):
                powder&&!Eastern?Linen.Tint(.86f):early?new Surface(0x805b43):
                Eastern?new Surface(culture==Culture.Japan?0x344157:0x68413b):
                coat.Tint(.81f);
            if(!modern)pants=pants.Finish(Kersey);
            // Reuse the one-piece sleeve/torso seams and folded knees. No
            // second shirt under the base layer and no rigid skirt plane.
            for(int i=0;i<parts.Count;i++)
            {
                var part=parts[i];
                int kind=(int)part.w;
                if(kind!=Suit&&kind!=Sleeve&&kind!=Shoe)continue;
                var p=points[i];
                var surface=kind==Shoe?boots:kind==Suit && p.y<.97f?pants:
                    modern?Olive:industrial?new Surface(0x897752):coat;
                if(kind==Shoe&&p.y<.022f)surface=new Surface(0x261e22,Felt);
                if(kind==Suit && p.y>1.15f && p.y<1.41f && heavy)
                    points[i]=new Vector3(Centre+(p.x-Centre)*.979f,p.y,p.z*.97f);
                Dye(i,surface,p);
            }

            FieldCoat();
            ArmAndLegGuards();
            Headpiece();
            if(!freeHands)Weapons();
            if(mounted)Destrier();
        }

        void ChooseLivery()
        {
            (int main,int border)=culture switch
            {
                Culture.Huaxia=>(0x9a3331,0xe1ad57),Culture.Japan=>(0x233e63,0xe44535),
                Culture.Manzhou=>(0xcb782b,0x294567),Culture.Xizang=>(0x8e3635,0xe4a33c),
                Culture.Shanhai=>(0x1b6a73,0xd68d37),Culture.China=>(0x345b69,0xc43825),
                Culture.Aosong=>(0x2c4867,0xe7bc78),Culture.Youmu=>(0x416080,0xd9b476),
                Culture.India=>(0x9e3b26,0xf4bf4e),Culture.Arab=>(0x20635d,0xe7d7a9),
                Culture.Kosher=>(0x41669c,0xede1bd),Culture.Persepolis=>(0x6a3d6b,0xd39542),
                Culture.Egypt=>(0xe3cea1,0x168591),Culture.Swahili=>(0x36717d,0xe6b24b),
                Culture.Bantu=>(0x8c412f,0xf2b95c),Culture.Zulu=>(0x81382d,0xe6d4b3),
                Culture.Ojibwe=>(0x966337,0x41968b),Culture.Aztec=>(0xb66e28,0x26908d),
                Culture.Roma=>(0xb12c22,0xefbd62),Culture.Germanic=>(0x574c6b,0xd0a268),
                Culture.Viking=>(0x2a6278,0xdcb466),Culture.Slavonic=>(0x973331,0xe8d6b4),
                Culture.Frankish=>(0x294b90,0xdcbc56),Culture.Western=>(0x264a64,0xbf3b32),
                Culture.Emperor=>(0x733049,0xe2a53b),Culture.ElfFancy=>(0x327365,0xdadba9),
                Culture.Corporate=>(0x364f70,0xe69e36),_=>(0x287076,0xe3c987)
            };
            coat=new Surface(main,Facing).Tint(shape==1?1:shape==2?1.16f:1.085f);
            accent=new Surface(border,Enamel);
            backing=early?Buff:modern?Olive:industrial?new Surface(0x7a6c50):coat.Tint(.66f).Finish(Felt);
            panels=early?Hide:troop==Unit.BronzeSpearman?Bronze:troop==Unit.CopperAxeman?Buff:
                light?Hide:modern?new Surface(0x555b48):industrial?new Surface(0x767558):
                culture==Culture.Japan?new Surface(0x424d65,Metal):Eastern?new Surface(0x526973,Metal):
                Woodlands?new Surface(0x985d37,Leather):Nordic?Iron.Tint(1.23f):
                culture==Culture.Roma?new Surface(0xb3b6b2,Metal):Steel.Tint(.86f);
            trim=early?Linen:modern?new Surface(0x938760):industrial?Buff:Woodlands?accent:Brass;
        }

        // Exact RGB24 fits in a single float. The matte and polished pigment
        // rows carry the pre-existing surface response for the shared passes.
        void Dye(int i,Surface s,Vector3 p)
        {
            var a=parts[i];a.y=s.Pattern is Metal or Lames or Fluted?189:191;
            a.z=s.Rgb;a.w=s.Pattern;parts[i]=a;
            var f=cloth[i];cloth[i]=new Vector4(p.x-Centre,p.y,p.z,f.w);
        }
        int KitPoint(Vector3 p,int joint,Surface s,int other=0,float mix=0)
        {
            int i=Point(p,joint,s.Pattern,0,default,other,mix);
            Dye(i,s,p);
            return i;
        }
        int[] Hoop(int n,int joint,Surface s,Vector3 p,float w,float d,int[] last=null,
            int other=0,float mix=0,float corner=.16f)
        {
            var row=new int[n];
            for(int i=0;i<n;i++)
            {
                float a=Tau*i/n;
                row[i]=KitPoint(p+new Vector3(Ease(Mathf.Sin(a),corner)*w,0,
                    Ease(Mathf.Cos(a),corner)*d),joint,s,other,mix);
            }
            if(last!=null)Join(last,row);
            return row;
        }
        void Cuff(int joint,Surface s,Vector3 p,float w,float d,float height,
            float taper=1,int n=12,int other=0,float mix=0)
        {
            var row=Hoop(n,joint,s,p-Vector3.up*(height*.5f),w,d,null,other,mix);
            Hoop(n,joint,s,p+Vector3.up*(height*.5f),w*taper,d*taper,row,other,mix);
        }
        void Rod(int joint,Surface s,Vector3 a,Vector3 b,float width,float end=0,int sides=6)
        {
            var axis=(b-a).normalized;
            if(axis==Vector3.zero)return;
            var side=Vector3.Cross(axis,Mathf.Abs(axis.z)>.86f?Vector3.up:Vector3.forward).normalized;
            var top=Vector3.Cross(side,axis);
            var lower=new int[sides];var upper=new int[sides];
            for(int j=0;j<sides;j++)
            {
                float t=j*Tau/sides;
                var d=Mathf.Sin(t)*side+Mathf.Cos(t)*top;
                lower[j]=KitPoint(a+d*width,joint,s);
                upper[j]=KitPoint(b+d*(end>0?end:width),joint,s);
            }
            Close(lower,false);Join(lower,upper);Close(upper,true);
        }

        // A bevelled leather or metal piece aligned to the local forward/up
        // directions. Keep opposite edges separate for a crisp highlight.
        void Case(int joint,Surface s,Vector3 p,Vector3 dims,Quaternion turn=default)
        {
            if(turn.Equals(default(Quaternion)))turn=Quaternion.identity;
            var a=new int[8];var b=new int[8];
            for(int i=0;i<8;i++)
            {
                float x=i is 0 or 3?-.74f:i is 1 or 2?.74f:i is 4 or 7?-1:1;
                float z=i is 0 or 1?1:i is 2 or 3?-1:i is 4 or 5?.68f:-.68f;
                int k=i switch { 0=>0,1=>1,2=>4,3=>5,4=>7,5=>2,6=>3,_=>6 };
                var d=new Vector3(x*dims.x,0,z*dims.z)*.5f;
                var h=Vector3.up*(dims.y*.5f);
                a[k]=KitPoint(p+turn*(d-h),joint,s);
                b[k]=KitPoint(p+turn*(d+h),joint,s);
            }
            Close(a,false);Join(a,b);Close(b,true);
        }
        void Patch(int joint,Surface s,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            Panel(KitPoint(a,joint,s),KitPoint(b,joint,s),KitPoint(c,joint,s),KitPoint(d,joint,s));
        }
        void RibbonStrip(int joint,Surface s,Vector3 radius,params Vector3[] spine)
        {
            int low=-1,high=-1;
            foreach(var c in spine)
            {
                int a=KitPoint(c-radius,joint,s),b=KitPoint(c+radius,joint,s);
                if(low>=0)Panel(low,high,b,a);
                low=a;high=b;
            }
        }
    }
}
