using UnityEngine;

namespace Orbis.Flat
{
    // A cantilever over the outer lane, with a pedestrian repeater on
    // each pavement. Local +Z is the direction of approaching traffic.
    internal static class SignalArt
    {
        internal enum Part { Mast, Post, Red, Amber, Green, Stand, Walk, MotorOnly, Count }
        internal const float Height=5.25f, Reach=3.42f, Spacing=.48f;
        const int Steel=0x859296, Trim=0xB5BEB7, Black=0x182126, Band=0xE5B348;
        const int Red=CityStreetCraft.LED|0xFF2034, Amber=CityStreetCraft.LED|0xFFBA0A, Green=CityStreetCraft.LED|0x05F474;

        internal static Mesh Make(Part part,bool detail)
        {
            var b=new CityStreetCraft();
            if(part==Part.Mast || part==Part.Post || part==Part.MotorOnly)Post(b,part,detail);
            else if(part==Part.Stand || part==Part.Walk)Figure(b,part==Part.Walk,detail);
            else
            {
                int i=(int)part-(int)Part.Red;
                float x=-Reach+(i-1)*Spacing;
                int lit=i==0?Red:i==1?Amber:Green;
                Lens(b,x,Height,-.277f,.168f,lit,detail);
                // A louvred LED inset on the visor stays visible from above.
                // Drivers still see a separate, vertical traffic face.
                b.Drum(x,Height+.300f,-.282f,.137f,.018f,.131f,lit,detail?12:8);
            }
            return b.Finish("Street signal / "+part+(detail?"":" distant"));
        }

        static void Post(CityStreetCraft b,Part part,bool detail)
        {
            bool mast=part!=Part.Post;
            float top=mast?5.81f:2.75f;
            if(detail)
            {
                b.Drum(0,-.02f,0,.174f,.17f,.161f,0x797876);
                b.Drum(0,.15f,0,.143f,.43f,.111f,Black);
                b.Drum(0,.48f,0,.12f,.072f,.12f,Band);
                b.Drum(0,.58f,0,.089f,top-.58f,.066f,Steel,8,Trim);
                b.Drum(0,top,0,.083f,.067f,.074f,Black);
            }
            else b.Box(0,0,0,.16f,top,.16f,Steel);
            if(part!=Part.MotorOnly)
            {
                // The crosswalk box points inwards, perpendicular to the motor face.
                b.Box(-.154f,1.89f,0,.18f,.83f,.422f,Black);
                if(detail)
                {
                    b.Box(-.25f,1.922f,0,.023f,.765f,.376f,0x080F12);
                    b.Box(-.225f,2.69f,0,.204f,.034f,.447f,Trim);
                    b.Box(-.247f,2.286f,0,.068f,.023f,.392f,Steel);
                    b.Box(-.136f,1.12f,0,.123f,.225f,.164f,Band);
                    b.Box(-.207f,1.174f,0,.024f,.112f,.098f,Black);
                }
            }
            if(!mast)return;
            b.Box(-2.04f,5.645f,0,4.24f,.134f,.126f,Steel);
            if(detail)
            {
                b.Beam(new Vector3(0,4.74f,0),new Vector3(-1.52f,5.715f,0),.084f,.096f,Steel);
                b.Drum(0,5.591f,0,.106f,.223f,.106f,Black);
                for(int i=-1;i<=1;i+=2)
                    b.Box(-Reach+i*.51f,5.436f,-.01f,.065f,.239f,.105f,Black);
            }
            b.Box(-Reach,Height-.288f,-.102f,1.586f,.576f,.264f,Black);
            b.Box(-Reach,Height-.268f,-.24f,1.547f,.536f,.027f,Band);
            b.Box(-Reach,Height-.239f,-.26f,1.488f,.478f,.024f,0x101619);
            b.Box(-Reach,Height+.245f,-.269f,1.506f,.055f,.362f,Black);
            if(!detail)return;
            for(int i=0;i<3;i++)
            {
                float x=-Reach+(i-1)*Spacing;
                Lens(b,x,Height,-.273f,.18f,i==0?0x4D2529:i==1?0x51462C:0x1F403D,true);
                b.Drum(x,Height+.300f,-.282f,.148f,.008f,.145f,0x414C53,12);
                for(int k=-1;k<=1;k+=2)
                    b.Box(x+k*.203f,Height+.041f,-.288f,.021f,.214f,.158f,Black);
            }
        }

        static void Lens(CityStreetCraft b,float x,float y,float z,float radius,int colour,bool detail)
        {
            var o=new Vector3(x,y,z);
            int n=detail?12:6;
            var last=o+Vector3.right*radius;
            for(int i=1;i<=n;i++)
            {
                float t=2*Mathf.PI*i/n;
                var next=o+new Vector3(Mathf.Cos(t)*radius,Mathf.Sin(t)*radius,0);
                b.Face(o,next,last,last,colour);
                last=next;
            }
        }

        static void Figure(CityStreetCraft b,bool walk,bool detail)
        {
            int colour=walk?Green:Red;
            float y=walk?2.096f:2.50f;
            if(!detail){b.Box(-.269f,y-.113f,0,.032f,.226f,.177f,colour);return;}
            // Stand upright above the walking figure. Keep each limb in model space
            // so oblique views retain the shape of the pedestrian symbol.
            const float x=-.274f;
            void Stroke(float u,float v,float a,float c,float width=.036f)=>
                b.Beam(new Vector3(x,y+v,u),new Vector3(x,y+c,a),width,width,colour);
            b.Box(x,y+.09f,walk?.022f:0,.034f,.06f,.055f,colour);
            Stroke(walk?.018f:0,.075f,0,-.026f,.057f);
            if(walk)
            {
                Stroke(.017f,.054f,.086f,.008f);
                Stroke(.086f,.008f,.125f,.039f);
                Stroke(0,.063f,-.088f,.026f);
                Stroke(-.088f,.026f,-.105f,-.021f);
                Stroke(0,-.016f,.078f,-.078f);
                Stroke(.078f,-.078f,.091f,-.147f);
                Stroke(0,-.025f,-.092f,-.147f);
            }
            else for(int s=-1;s<=1;s+=2)
            {
                Stroke(0,.063f,s*.065f,.046f);
                Stroke(s*.065f,.046f,s*.065f,-.035f);
                Stroke(s*.018f,-.025f,s*.036f,-.143f);
            }
        }
    }
}
