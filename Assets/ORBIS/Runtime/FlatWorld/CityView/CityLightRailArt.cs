using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal enum LightRailPart
    {
        Way, Support, Portal, Column, Lintel, Terminal, Platform, Walkway, Lift, Rail,
        Body, Truck, Door, Collector, Joint, Head, Tail, Cabin, LiftDoor, MedianColumn, Cantilever
    }

    // Metre-authored kit. +Z follows the rail, +X points from the track to
    // the boarding side. The car floor, bridge, lift and tactile lip share Y.
    internal static partial class CityLightRailArt
    {
        internal const float Floor=.96f, Power=5.19f, RailTop=.148f, WaySpan=8;
        internal const float DoorOffset=2.14f, TruckOffset=2.74f, FrameEnd=4.42f;
        const int Steel=0x435460, Iron=0x27383f, Silver=0xabc0c3, Glass=0x5d8a99;
        const int Bone=0xffedd0, Green=0x215045, Brick=0x965e43, Amber=0xf7bf45;
        const int Marble=0xcdd0cb, Stone=0x929b9a, Dark=0x202d38, White=0xf4f5ee;

        internal static Mesh Build(LightRailPart part,bool high,bool detail,int number)
        {
            var g=new CityStreetCraft();
            var colour=CityTransitPalette.LineColour(6+number);
            int line=colour.r<<16|colour.g<<8|colour.b;
            switch(part)
            {
                case LightRailPart.Way: Way(g,high,detail);break;
                case LightRailPart.Support: Support(g,high,detail);break;
                case LightRailPart.Portal: Support(g,true,detail,true);break;
                case LightRailPart.Column: Column(g,detail,true);break;
                case LightRailPart.MedianColumn: Column(g,detail,false);break;
                case LightRailPart.Cantilever:
                    // Unit length in +Z from the cap centre to the bearing.
                    // Leave >5 m from the lowest soffit to the road surface.
                    g.Box(0,-1.72f,.5f,1.28f,.52f,1.04f,Stone,1.58f);
                    g.Beam(new Vector3(0,-2.10f,0),new Vector3(0,-1.62f,.92f),.52f,1.06f,Marble);
                    g.Box(0,-1.24f,.97f,1.41f,.138f,.13f,Steel);
                    if(detail)g.Box(0,-1.41f,.5f,1.56f,.065f,1.048f,Steel);
                    break;
                case LightRailPart.Lintel:
                    g.Box(0,-2.06f,0,2.075f,.82f,1.18f,Stone);
                    g.Box(0,-1.26f,0,2.085f,.17f,1.32f,Marble);
                    if(detail)g.Box(0,-1.89f,0,2.07f,.13f,1.215f,Steel);
                    break;
                case LightRailPart.Terminal: Terminal(g,high,detail);break;
                case LightRailPart.Platform: Platform(g,high,detail,line,number);break;
                case LightRailPart.Walkway: Walkway(g,detail);break;
                case LightRailPart.Lift: Lift(g,detail,line,number);break;
                case LightRailPart.Rail: Railing(g,detail);break;
                case LightRailPart.Body: Body(g,high,detail,line,number);break;
                case LightRailPart.Truck: Truck(g,detail);break;
                case LightRailPart.Door: Door(g,high,detail,line);break;
                case LightRailPart.Collector: Collector(g,high,detail);break;
                case LightRailPart.Joint: Joint(g,detail);break;
                case LightRailPart.Head: Lamps(g,high,true);break;
                case LightRailPart.Tail: Lamps(g,high,false);break;
                case LightRailPart.Cabin: Cabin(g,high,detail);break;
                case LightRailPart.LiftDoor: LiftDoor(g,detail);break;
            }
            return g.Finish($"City / {(high?"viaduct":"tram")} {part} {number} {(detail?"close":"district")}");
        }

        // The local guideway is repeated with a small overlap on the eased
        // arcs. Street rails are flush with stone infill at the crossings.
        static void Way(CityStreetCraft g,bool high,bool detail)
        {
            float length=WaySpan+.08f;
            if(high)
            {
                g.Box(0,-1.13f,0,1.55f,.79f,length,Stone,3.26f);
                g.Box(0,-.36f,0,3.86f,.36f,length,Marble,4.05f);
                g.Box(0,-.024f,0,2.6f,.06f,length,0x6b7273|Masonry);
                if(detail)
                {
                    for(int i=0;i<12;i++)
                        g.Box(0,.029f,(i-5.5f)*WaySpan/12,2.1f,.047f,.224f,0xa1a59e);
                    for(int side=-1;side<=1;side+=2)
                    {
                        g.Box(side*1.96f,-.35f,0,.18f,.39f,length,0xbec8c9);
                        g.Box(side*2.06f,-.32f,0,.055f,.116f,length,Steel);
                        g.Box(side*1.42f,0,0,.33f,.09f,length,0x9ca6a3);
                    }
                }
            }
            else
            {
                // Curb and stop bars outside the 2 m inset remain visible.
                g.Box(0,0,0,2.02f,RailTop-.022f,length,0x8a8980|Masonry);
                if(detail)
                    for(int i=0;i<14;i++)g.Box(0,RailTop-.024f,(i-6.5f)*WaySpan/14,2.02f,.008f,.018f,0x665f54);
            }
            for(int s=-1;s<=1;s+=2)
            {
                if(detail)
                {
                    g.Box(s*.718f,.061f,0,.124f,.064f,length,Iron);
                    g.Box(s*.665f,.12f,0,.058f,.012f,length,0x423c36);
                }
                g.Box(s*.718f,.104f,0,detail?.077f:.136f,RailTop-.104f,length,0xd5d6cd);
            }
            if(detail)
            {
                g.Box(0,Power,0,.027f,.026f,length,0x635347);
                g.Box(0,Power+.39f,0,.021f,.023f,length,Iron);
                g.Box(0,Power+.021f,0,.014f,.376f,.014f,0x725c48);
            }
        }

        static void Column(CityStreetCraft g,bool detail,bool portal)
        {
            float bottom=-(float)CityLightRail.Deck+.034f;
            int sides=detail?12:8;
            g.Drum(0,bottom,0,(float)CityLightRailPiers.FootRadius,.46f,.518f,Stone,sides);
            g.Drum(0,bottom+.41f,0,.49f,-bottom-2.31f,.43f,0xb5b9b4|Masonry,sides);
            if(portal)g.Box(0,-2.59f,0,.82f,.55f,.82f,Marble,1.48f,1.15f);
            else
            {
                g.Box(0,-2.22f,0,.82f,.96f,.82f,Marble,2.61f,1.57f);
                g.Box(0,-1.34f,0,1.8f,.24f,1.55f,Steel);
            }
            if(!detail)return;
            g.Drum(0,bottom+.62f,0,.497f,.18f,.497f,Amber,sides);
            g.Drum(0,bottom+.85f,0,.496f,.083f,.496f,Iron,sides);
        }

        static void Support(CityStreetCraft g,bool high,bool detail,bool portal=false)
        {
            if(high && !portal)Column(g,detail,false);
            int metal=high?Steel:Green;
            if(!detail)
            {
                g.Box(-1.82f,0,0,.144f,5.784f,.144f,metal);
                g.Box(-.75f,5.67f,0,2.23f,.12f,.11f,metal);
                return;
            }
            g.Drum(-1.82f,0,0,.153f,.44f,.113f,metal);
            g.Drum(-1.82f,.39f,0,.092f,5.45f,.061f,metal);
            g.Beam(new Vector3(-1.82f,4.17f,0),new Vector3(-.28f,5.68f,0),.055f,.064f,metal);
            g.Box(-.75f,5.67f,0,2.23f,.088f,.067f,metal);
            g.Box(-.75f,Power+.061f,0,1.57f,.045f,.055f,metal);
            g.Drum(0,Power+.028f,0,.049f,.45f,.038f,0x775543);
            if(!high)
            {
                g.Drum(-1.82f,.415f,0,.133f,.061f,.136f,0xbc9253);
                g.Drum(-1.82f,5.84f,0,.13f,.26f,.016f,0xcaa25c);
            }
        }

        static void Terminal(CityStreetCraft g,bool high,bool detail)
        {
            for(int s=-1;s<=1;s+=2)
            {
                g.Box(s*.707f,RailTop,0,.18f,.79f,.21f,Iron);
                g.Beam(new Vector3(s*.707f,RailTop,.84f),new Vector3(s*.707f,.91f,0),.126f,.125f,Steel);
            }
            g.Box(0,.765f,0,2.07f,.252f,.19f,high?0xa44032:Brick);
            if(detail)
                for(int i=-2;i<=2;i++)
                    g.Box(i*.434f,.785f,-.103f,.212f,.212f,.024f,0xfff3de);
        }

        // Black field and line number also remain legible to players who
        // cannot distinguish the three route hues. The face reads from +Z.
        static void Number(CityStreetCraft g,float x,float y,float z,int id,float size,int colour,bool reverse=false)
        {
            int mask=id==2?0x5b:id==3?0x4f:0x06;
            for(int i=0;i<7;i++)
            {
                if((mask&(1<<i))==0)continue;
                bool bar=i==0 || i==3 || i==6;
                float along=bar?0:(i<=2?.245f:-.245f);
                float up=i switch {0=>.46f,1 or 5=>.23f,2 or 4=>-.23f,3=>-.46f,_=>0};
                // From +Z, viewer-right is local -X. Keep the back panel
                // legible too when looking back along the opposite track.
                g.Box(x+(reverse?along:-along)*size,y+(up-(bar?.049f:.217f))*size,z,
                    (bar?.496f:.091f)*size,(bar?.098f:.434f)*size,.023f,colour);
            }
        }

        static void Platform(CityStreetCraft g,bool high,bool detail,int line,int number)
        {
            int metal=high?0x4e6673:Green;
            int trim=high?line:0xbd954b;
            float length=2*(float)CityLightRail.PlatformHalf;
            if(high)
            {
                g.Box(2.735f,Floor-.44f,0,2.47f,.38f,length,Stone,2.68f);
                for(int n=-2;n<=2;n++)
                {
                    g.Beam(new Vector3(.9f,-.79f,n*5.25f),new Vector3(3.815f,Floor-.401f,n*5.25f),.23f,.274f,Steel);
                    g.Box(2.71f,.369f,n*5.25f,2.62f,.195f,.302f,metal);
                }
            }
            else
            {
                g.Box(2.71f,0,0,2.62f,Floor-.091f,length,Brick|Masonry);
                for(int side=-1;side<=1;side+=2)
                {
                    for(int step=0;step<5;step++)
                        g.Box(2.71f,0,side*(length*.5f+.161f+step*.307f),2.32f,.12f+(5-step)*(Floor-.12f)/6,.311f,Stone);
                    // Flush setts from the stair foot to the pedestrian kerb.
                    // Industrial streets predate painted zebra crossings.
                    float apron=side*14.061f;
                    g.Box(5.291f,.117f,apron,7.546f,.021f,1.362f,0xb7b3a4|Masonry);
                    for(int end=-1;end<=1;end+=2)
                        g.Box(5.291f,.129f,apron+end*.669f,7.55f,.014f,.059f,0x6f6e65);
                    if(detail)
                        for(int k=0;k<18;k++)g.Box(1.794f+k*.412f,.137f,apron,.014f,.006f,1.271f,0x918f83);
                }
            }
            g.Box(2.733f,Floor-.115f,0,2.667f,.115f,length,high?0xc7ccca:0xcabfac);
            g.Box(1.652f,Floor,0,.288f,.022f,length-.22f,Amber);
            g.Box(4.026f,Floor-.29f,0,.098f,.24f,length,trim);
            if(detail)
            {
                g.Box(1.425f,Floor,0,.049f,.017f,length-.17f,White);
                for(int n=-10;n<=10;n++)g.Box(2.91f,Floor,n*1.082f,2.2f,.009f,.014f,0x7d898a);
            }
            for(int s=-1;s<=1;s+=2)
            {
                if(high)
                {
                    g.Box(2.74f,Floor+.99f,s*11.769f,2.64f,.096f,.095f,metal);
                    for(int k=0;k<4;k++)g.Box(1.53f+k*.819f,Floor,s*11.769f,.063f,1.014f,.061f,metal);
                }
                // Twin canopies flank an open boarding court. Each arm
                // lands beyond the yellow strip and away from the lift.
                float roof=s*7.85f;
                for(int end=-1;end<=1;end+=2)
                {
                    float z=roof+end*3.296f;
                    g.Box(3.72f,Floor,z,.16f,3.12f,.16f,metal);
                    if(!detail)continue;
                    g.Beam(new Vector3(3.72f,3.22f,z),new Vector3(1.68f,4.045f,z),.082f,.084f,metal);
                    g.Box(3.72f,Floor,z,.265f,.292f,.272f,metal);
                }
                g.Box(2.796f,4.01f,roof,2.658f,.115f,6.692f,high?0x9bbdc6:0x436257,high?2.628f:1.83f);
                g.Box(1.501f,3.863f,roof,.122f,.209f,6.757f,trim);
                g.Box(4.059f,3.865f,roof,.117f,.209f,6.757f,trim);
                if(detail)
                {
                    for(int r=-2;r<=2;r++)g.Box(2.797f,4.109f,roof+r*1.228f,2.61f,.054f,.065f,metal);
                    g.Box(2.74f,3.954f,roof,.119f,.063f,4.963f,(high?0xfff6de:0xffbd65)|CityStreetCraft.Light);
                }
            }
            // A central seat and the station totem leave both sets of doors
            // on each car unobstructed even when wheelchair boarding is used.
            g.Box(3.39f,Floor+.397f,0,.529f,.094f,2.72f,high?0x9e654a:0xa86d37);
            g.Box(3.65f,Floor+.531f,0,.066f,.467f,2.72f,high?0x945d42:0x955e33);
            for(int s=-1;s<=1;s+=2)g.Box(3.351f,Floor,s*1.143f,.38f,.401f,.091f,metal);
            g.Box(3.64f,Floor,0,.127f,3.64f,.128f,metal);
            g.Box(3.64f,3.482f,0,1.194f,1.236f,.167f,line);
            if(detail)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    g.Box(3.64f,3.566f,sign*.086f,.91f,1.041f,.04f,Dark);
                    Number(g,3.64f,4.079f,sign*.117f,number,.734f,0xfff7de|LED,sign<0);
                }
                g.Box(3.64f,3.421f,0,1.213f,.062f,.204f,Silver);
            }
        }

        static void Railing(CityStreetCraft g,bool detail)
        {
            g.Box(0,Floor+.955f,0,.088f,.086f,1,Steel);
            g.Box(0,Floor+.071f,0,.076f,.222f,1,Silver);
            if(detail)g.Box(0,Floor+.547f,0,.058f,.056f,1,Silver);
            for(int i=-1;i<=1;i++)g.Box(0,Floor,i*.475f,.069f,.995f,.031f,Steel);
        }

        // +X leads from the platform to the street lift. The through width
        // is 2.37 m, smaller than the access corridor surveyed by the planner.
        static void Walkway(CityStreetCraft g,bool detail)
        {
            g.Box(0,Floor-.396f,0,8,.396f,2.551f,Marble);
            for(int sign=-1;sign<=1;sign+=2)
            {
                float z=sign*1.222f;
                g.Box(0,Floor-.452f,z,8,.657f,.139f,Steel);
                g.Box(0,Floor+1.059f,z,8,.098f,.082f,Silver);
                if(detail)
                {
                    g.Box(0,Floor+.55f,z,8,.056f,.062f,Steel);
                    g.Box(0,Floor+.223f,z,8,.028f,.063f,0xbbdce3|CityStreetCraft.Light);
                }
                for(int n=0;n<=5;n++)g.Box(n*1.56f-3.9f,Floor,z,.072f,1.069f,.088f,Steel);
            }
            if(detail)g.Box(0,Floor,0,8,.014f,.27f,Amber);
        }

        static void Lift(CityStreetCraft g,bool detail,int line,int number)
        {
            float bottom=-(float)CityLightRail.Deck+.053f;
            float height=Floor+3.13f-bottom;
            g.Box(0,bottom,0,2.46f,height,2.913f,Glass);
            g.Box(0,bottom,0,2.51f,.325f,2.954f,Stone);
            g.Box(0,bottom+height,0,2.706f,.268f,3.104f,line);
            for(int side=-1;side<=1;side+=2)
            {
                for(int end=-1;end<=1;end+=2)g.Box(side*1.223f,bottom,end*1.415f,.137f,height,.131f,Steel);
                g.Box(side*1.26f,bottom,0,.107f,height,.086f,Steel);
            }
            for(int i=1;i<=5;i++)g.Box(0,bottom+height*i/6,0,2.524f,.097f,2.964f,Silver);
            for(int floor=0;floor<2;floor++)
            {
                float y=floor==0?bottom:Floor;
                g.Box(-1.294f,y,0,.097f,2.462f,1.889f,Dark);
                g.Box(-1.372f,y+2.299f,0,.106f,.138f,1.729f,0xffefd6|CityStreetCraft.Light);
            }
            if(!detail)return;
            for(int i=0;i<8;i++)g.Box(0,bottom+height+.266f,-1.083f+i*.314f,1.83f,.065f,.089f,Steel);
            g.Box(0,bottom+2.79f,1.511f,1.599f,1.454f,.08f,line);
            Number(g,0,bottom+3.51f,1.562f,number,.928f,0xfff4db|LED);
            g.Box(0,Floor+.14f,1.517f,1.372f,1.428f,.079f,Dark);
            Number(g,0,Floor+.85f,1.568f,number,.892f,0xfff4db|LED);
        }

        static void LiftDoor(CityStreetCraft g,bool detail)
        {
            g.Box(0,0,0,.068f,2.146f,.746f,0x829398);
            if(!detail)return;
            g.Box(-.031f,1.043f,0,.022f,.859f,.462f,0x304d60);
            g.Box(-.046f,1.8f,0,.011f,.069f,.46f,0x96bbc5);
            g.Box(-.039f,.672f,0,.013f,.073f,.602f,Silver);
        }
    }
}
