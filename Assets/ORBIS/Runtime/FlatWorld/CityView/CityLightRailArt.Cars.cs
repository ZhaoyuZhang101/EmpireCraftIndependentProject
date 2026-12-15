using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal static partial class CityLightRailArt
    {
        // One double-ended unit has two motor cars. Each cab is authored
        // facing +Z. The four door wells per car are real holes in the shell.
        static void Body(CityStreetCraft g,bool high,bool detail,int line,int number)
        {
            int paint=high?White:Bone;
            int enamel=high?line:Green;
            int glass=high?0x29455c:0x3e4f51;
            float roof=high?3.585f:3.63f;
            g.Box(0,Floor-.237f,-.268f,2.46f,.219f,8.072f,Iron);
            g.Box(0,Floor-.084f,-.272f,2.561f,.084f,8.104f,high?0x8a9395:0x9a794f);
            g.Box(0,Floor-.459f,-.185f,1.737f,.257f,2.334f,Dark);
            g.Box(0,Floor,-4.24f,2.496f,roof-Floor,.108f,enamel);
            g.Box(0,roof-.1f,-.229f,2.552f,.19f,8.252f,paint,2.339f);
            g.Box(0,roof+.061f,-.274f,2.321f,.09f,7.82f,high?Silver:0x615849,1.947f,7.769f);
            if(detail)
            {
                g.Box(0,roof+.143f,2.22f,1.569f,.296f,1.64f,high?0xb0bcbc:0x837361,1.445f,1.599f);
                for(int n=0;n<6;n++)
                    g.Box(0,roof+.431f,1.68f+n*.218f,1.246f,.041f,.09f,Steel);
                for(int side=-1;side<=1;side+=2)
                {
                    g.Box(side*.619f,Floor+.023f,-.215f,.421f,.327f,2.54f,Steel);
                    g.Box(side*.832f,Floor+.351f,-.212f,.287f,.473f,2.49f,high?0x22708f:0x945a38);
                    g.Box(side*.887f,roof-.158f,-.339f,.061f,.086f,7.131f,0xffe5b9|CityStreetCraft.Light);
                    g.Box(side*.918f,Floor-.226f,-.003f,.347f,.185f,1.527f,Steel);
                    g.Box(side*.983f,roof+.122f,-.229f,.048f,.046f,7.082f,0x656c6d);
                }
            }
            for(int side=-1;side<=1;side+=2)
            {
                g.Box(side*1.207f,roof-.384f,-.336f,.102f,.344f,7.856f,paint);
                g.Box(side*1.253f,roof-.304f,-.337f,.026f,high?.134f:.088f,7.865f,high?enamel:0xab7b41);
                g.Box(side*1.217f,Floor-.202f,-.314f,.065f,.179f,7.919f,enamel);
                void Panel(float from,float to,int panes)
                {
                    float axis=(from+to)*.5f,width=to-from;
                    g.Box(side*1.198f,Floor,axis,.112f,.946f,width,paint);
                    g.Box(side*1.251f,Floor+.092f,axis,.033f,.541f,width,enamel);
                    g.Box(side*1.197f,Floor+.94f,axis,.113f,roof-Floor-1.29f,width,glass);
                    if(!detail)return;
                    g.Box(side*1.248f,Floor+.82f,axis,.041f,.091f,width,high?Silver:0xa77a40);
                    g.Box(side*1.262f,2.913f,axis,.018f,.071f,width,high?0x4d728d:0x698180);
                    for(int i=0;i<=panes;i++)
                    {
                        float edge=from+.057f+(width-.114f)*i/panes;
                        g.Box(side*1.253f,Floor+.928f,edge,.048f,roof-Floor-1.262f,
                            i==0 || i==panes?.102f:.067f,high?Dark:Brick);
                    }
                }
                Panel(-4.238f,-2.789f,high?1:2);
                Panel(-1.491f,1.491f,high?2:4);
                Panel(2.789f,3.574f,1);
                if(!detail)continue;
                for(int pair=-1;pair<=1;pair+=2)
                {
                    g.Box(side*1.2f,Floor-.056f,pair*DoorOffset,.298f,.071f,1.313f,Amber);
                    for(int sign=-1;sign<=1;sign+=2)
                        g.Box(side*1.211f,Floor,pair*DoorOffset+sign*.643f,.098f,2.276f,.049f,Dark);
                }
            }

            // A bevel on each corner and a sloped windshield keep the cab
            // readable from an oblique street camera as well as from above.
            void Nose(float low,float top,float inset,float retreat,int shade)
            {
                float a=1.258f-inset,b=a-.312f;
                float c=1.258f-retreat,d=c-.312f;
                float depth=FrameEnd-inset,upper=FrameEnd-retreat;
                var l=new Vector3(-b,low,depth);var r=new Vector3(b,low,depth);
                var u=new Vector3(-d,top,upper);var v=new Vector3(d,top,upper);
                g.Face(l,r,v,u,shade);
                g.Face(new Vector3(-a,low,3.565f),l,u,new Vector3(-c,top,3.565f),shade);
                g.Face(r,new Vector3(a,low,3.565f),new Vector3(c,top,3.565f),v,shade);
            }
            Nose(.625f,.893f,.118f,.012f,Steel);
            Nose(.893f,1.474f,.012f,0,enamel);
            Nose(1.474f,1.849f,0,0,paint);
            Nose(1.849f,3.176f,0,high?.335f:.088f,glass);
            Nose(3.176f,roof+.004f,high?.335f:.088f,high?.416f:.167f,paint);
            var a=new Vector3(-1.208f,roof+.018f,3.501f);
            var b=new Vector3(-.91f,roof+.018f,FrameEnd-(high?.417f:.168f));
            g.Face(a,b,new Vector3(-b.x,b.y,b.z),new Vector3(-a.x,a.y,a.z),paint);
            g.Box(0,1.518f,FrameEnd,.989f,.187f,.033f,Dark);
            g.Box(0,3.081f,high?4.116f:4.365f,1.273f,.368f,.094f,Dark);
            if(!detail)return;
            Number(g,-.381f,3.264f,high?4.173f:4.423f,number,.266f,0xffc951|LED);
            for(int i=0;i<3;i++)g.Box(.089f+i*.176f,3.184f,high?4.169f:4.419f,.103f,.146f,.018f,0xffd069|LED);
            for(int sign=-1;sign<=1;sign+=2)
            {
                g.Beam(new Vector3(sign*.741f,1.893f,FrameEnd+.027f),
                    new Vector3(sign*.132f,2.25f,FrameEnd-(high?.069f:.005f)),.036f,.041f,Iron);
                g.Box(sign*.707f,1.219f,FrameEnd,.387f,.221f,.052f,Iron);
                g.Box(sign*.668f,.746f,FrameEnd-.048f,.339f,.13f,.075f,0x66717b);
                if(!high)g.Box(sign*.475f,1.864f,FrameEnd-.038f,.058f,1.28f,.082f,Brick);
            }
            g.Box(0,.519f,FrameEnd-.13f,.54f,.201f,.361f,Iron);
        }

        static void Door(CityStreetCraft g,bool high,bool detail,int line)
        {
            int enamel=high?line:Green;
            g.Box(0,Floor,0,.078f,2.263f,.628f,high?Silver:0xd9b884);
            for(int side=-1;side<=1;side+=2)
            {
                g.Box(side*.04f,Floor+.098f,0,.018f,.541f,.623f,enamel);
                g.Box(side*.042f,Floor+.889f,0,.019f,1.134f,.502f,0x30475a);
                if(!detail)continue;
                g.Box(side*.049f,Floor+1.846f,0,.016f,.088f,.495f,0x668493);
                g.Box(side*.051f,Floor+.791f,0,.023f,.068f,.371f,Dark);
            }
        }

        static void Truck(CityStreetCraft g,bool detail)
        {
            g.Box(0,.517f,0,1.487f,.255f,1.72f,Iron);
            for(int s=-1;s<=1;s+=2)
            {
                g.Box(s*.948f,.351f,0,.164f,.211f,1.72f,Steel);
                if(!detail)continue;
                g.Box(s*.948f,.497f,0,.187f,.096f,1.73f,Silver);
                g.Drum(s*.913f,.286f,0,.122f,.347f,.124f,Iron,8,0x6e7372);
                for(int end=-1;end<=1;end+=2)
                {
                    float z=end*.571f;
                    for(int n=0;n<10;n++)
                    {
                        Vector3 RimPoint(float x,int k)
                        {
                            float a=k*(2*Mathf.PI/10);
                            return new Vector3(s*x,RailTop+.283f+.283f*Mathf.Cos(a),z+.283f*Mathf.Sin(a)*s);
                        }
                        var a=RimPoint(.809f,n);
                        var b=RimPoint(.809f,n+1);
                        g.Face(a,b,new Vector3(s*.809f,RailTop+.283f,z),new Vector3(s*.809f,RailTop+.283f,z),Iron);
                        g.Face(a,RimPoint(.649f,n),RimPoint(.649f,n+1),b,0x69727a);
                    }
                    g.Box(s*1.029f,.335f,z,.109f,.191f,.233f,Iron);
                }
            }
        }

        static void Joint(CityStreetCraft g,bool detail)
        {
            g.Box(0,Floor-.126f,0,2.046f,2.583f,.834f,Dark);
            if(!detail)return;
            for(int n=-2;n<=2;n++)g.Box(0,Floor-.057f,n*.104f,2.188f,2.586f,.044f,Steel);
        }

        static void Collector(CityStreetCraft g,bool high,bool detail)
        {
            g.Box(0,3.72f,-1.12f,.827f,.137f,1.284f,Iron);
            for(int s=-1;s<=1;s+=2)
            {
                var foot=new Vector3(s*.31f,3.832f,-1.54f);
                var elbow=new Vector3(s*.354f,4.556f,-.44f);
                var collector=new Vector3(s*.249f,Power-.038f,-1.377f);
                g.Beam(foot,elbow,.067f,.076f,high?0x9d4834:Steel);
                g.Beam(elbow,collector,.046f,.051f,Steel);
                if(detail && !high)
                {
                    var other=new Vector3(s*.354f,4.555f,-2.439f);
                    g.Beam(foot,other,.049f,.048f,Steel);
                    g.Beam(other,collector,.047f,.044f,Steel);
                }
            }
            g.Box(0,Power-.069f,-1.377f,1.558f,.069f,.122f,0x394246);
        }

        // Behind the mullions and the moving doors. Emissive panes are a
        // separate instanced insert so a parked train can switch them off.
        static void Cabin(CityStreetCraft g,bool high,bool detail)
        {
            for(int s=-1;s<=1;s+=2)
            {
                void Window(float from,float to,int count)
                {
                    float pitch=(to-from)/count;
                    for(int k=0;k<count;k++)
                    {
                        float z=from+(k+.5f)*pitch;
                        bool dim=((k+s+4)%3)==1;
                        int colour=high?(dim?0x9d906c:0xf6d89a):(dim?0xa36731:0xefaa62);
                        g.Box(s*1.262f,1.976f,z,.012f,.92f,pitch-.181f,colour|LED);
                        if(!detail)continue;
                        g.Box(s*1.268f,2.708f,z,.017f,.052f,pitch-.182f,0x4c5354);
                        if(dim)continue;
                        float seat=z-.056f;
                        g.Box(s*1.275f,1.954f,seat,.015f,.332f,.356f,Dark,.014f,.224f);
                        g.Box(s*1.275f,2.267f,seat,.013f,.219f,.204f,Dark);
                    }
                }
                Window(-4.238f,-2.789f,high?1:2);
                Window(-1.491f,1.491f,high?2:4);
                Window(2.789f,3.574f,1);
            }
        }

        static void Lamps(CityStreetCraft g,bool high,bool head)
        {
            for(int s=-1;s<=1;s+=2)
            {
                int colour=head?(high?0xe1f4ff:0xffdf97):0xff3827;
                g.Box(s*.704f,1.271f,FrameEnd+.035f,.287f,.129f,.047f,colour|LED);
            }
        }
    }
}
