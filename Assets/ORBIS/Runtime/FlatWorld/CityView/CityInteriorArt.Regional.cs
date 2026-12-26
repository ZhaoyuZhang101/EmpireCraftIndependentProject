using UnityEngine;
using Finish=Orbis.Flat.ResidentialStyle.Finish;

namespace Orbis.Flat
{
    // The entrance and the kitchen/bedroom pair can be handed independently.
    // Never reflect an offset door. All props, poses, paths and lights use the
    // same transformation as the statically batched fittings.
    internal readonly struct ResidentialPlan
    {
        internal readonly bool FlipFront,FlipRear;
        internal ResidentialPlan(int design,int era,float entry)
        {
            int plan=design/5;
            FlipFront=entry==0 && (plan&1)!=0;
            FlipRear=era==0?FlipFront:(plan&2)!=0;
        }

        internal bool Mirrors(float z,bool bedding=false)=>bedding || z>0?FlipRear:FlipFront;
        internal Vector3 Point(Vector3 at)
        {
            if(Mirrors(at.z))at.x=-at.x;
            return at;
        }
    }

    internal sealed partial class CityInteriorArt
    {
        readonly ResidentialStyle region;
        readonly ResidentialPlan plan;
        readonly int homeDesign;
        internal ResidentialPlan Plan=>plan;
        int Suite=>homeDesign%5;
        int Partition=>homeDesign/5;
        Finish FinishStyle=>region.Rooms;
        static int Dye(int a,uint b,float t)
        {
            var c=Color32.Lerp(CityStreetCraft.Ink(a),CityStreetCraft.Ink((int)b),t);
            return (c.r<<16)|(c.g<<8)|c.b;
        }

        // Screens leave the full opening at the end of the central aisle.
        // The low wall is continuous so the surveyed path cannot cross
        // between verticals, even when the upper half is very open.
        void ScreenWall(int sign)
        {
            float x=sign*.762f;
            int count=region.Divisions+(Partition&1);
            float pitch=2.47f/count;
            float ledge=.69f+Partition*.084f;
            float top=(era==1?1.03f:1.34f)+.39f*region.Pitch+.109f*Partition;
            int wood=modern?trim:(int)region.Paint.beam;
            int cloth=era==1?Straw:body;
            Box(sign*3.609f,.006f,.068f,2.408f,ledge,.102f,cloth);
            Box(sign*3.609f,ledge,.068f,2.408f,.066f,.149f,wood);
            Box(x,.006f,2.476f,.098f,ledge,2.613f,cloth);
            Box(x,ledge,2.476f,.137f,.071f,2.642f,wood);
            float cap=top-.081f;
            float lo=ledge+.068f, span=cap-lo;
            for(int i=0;i<=count;i++)
            {
                float z=1.236f+i*pitch;
                Box(x,i==0?0:lo,z,.104f,i==0?cap:span,.074f,wood);
                if(i==count)break;
                float centre=z+pitch*.5f, opening=pitch-.068f;
                if(era==1)
                {
                    m.Box(x,lo,centre,.072f,span,opening,i%2==0?Straw:Pine,.058f,opening*.9f);
                    continue;
                }
                switch(FinishStyle)
                {
                    case Finish.Paper: case Finish.Panel:
                        Box(x,lo,centre,.03f,span,opening,FinishStyle==Finish.Paper?Cream:modern?Glass:Canvas);
                        Box(x,lo+span*.365f,centre,.067f,.039f,opening,wood);
                        if(FinishStyle==Finish.Paper)Box(x,lo,centre,.068f,span,.029f,wood);
                        break;
                    case Finish.Inlay: case Finish.Stone:
                        // A projecting pair of corbels supporting an arched lattice.
                        for(int j=-1;j<=1;j+=2)
                        {
                            m.Box(x,cap-span*.38f,centre+j*opening*.412f,.111f,span*.38f,
                                opening*.061f,cloth,.114f,opening*.4f);
                            Bar(x,cap-span*.29f,centre+j*opening*.436f,x,cap-.019f,centre,.053f,accent);
                        }
                        Box(x,lo,centre,.116f,.086f,opening,accent);
                        break;
                    case Finish.Weave: case Finish.Felt:
                        Box(x,lo,centre,.036f,span,opening,i%2==0?textile:accent);
                        for(int j=-1;j<=1;j+=2)
                        {
                            Bar(x,lo+span*.17f,centre,x,lo+span*.5f,centre+j*opening*.412f,.065f,Straw);
                            Bar(x,lo+span*.5f,centre+j*opening*.412f,x,lo+span*.83f,centre,.065f,Straw);
                        }
                        break;
                    case Finish.Garden:
                        if(i%2==0)Plant(x,lo,centre,.137f);
                        Bar(x,lo,z,x,cap,z+pitch,.047f,wood);
                        break;
                    case Finish.Joinery:
                        Bar(x,lo,z,x,cap,z+pitch,.068f,wood);
                        Bar(x,cap,z,x,lo,z+pitch,.052f,Pine);
                        break;
                    case Finish.Painted: case Finish.Court:
                        Box(x,lo+span*.72f,centre,.081f,.059f,opening,wood);
                        Box(x,lo+span*.18f,centre,.081f,.049f,opening,wood);
                        Box(x,lo,centre,.064f,span,.038f,accent);
                        break;
                }
            }
            Box(x,cap,2.477f,.145f,.087f,2.654f,wood);
            if(Partition==1 || Partition==2)
            {
                // Open interior transom with a lintel. The height of the
                // working surface and all stove/sink anchors stay unchanged.
                for(int j=-1;j<=1;j+=2)
                    Box(sign*(3.605f+j*1.129f),ledge,.067f,.113f,top-ledge,.114f,wood);
                Box(sign*3.605f,top,.067f,2.386f,.089f,.136f,wood);
                int n=Partition==2?3:region.Divisions;
                for(int i=1;i<n;i++)
                    Box(sign*(2.476f+2.258f*i/n),Partition==2?ledge:top-.278f,.067f,
                        .052f,Partition==2?top-ledge:.278f,.074f,wood);
                if(Partition==1)Box(sign*3.605f,top-.313f,.067f,2.345f,.058f,.088f,accent);
            }
        }

        // Bed head and cover are built around the unchanged sleeping plane.
        // Use a different full-height silhouette for each regional tradition.
        void RegionalBed()
        {
            const float x=2.51f,z=2.439f;
            var style=FinishStyle;
            int n=region.Divisions;
            float y=era==1?.538f:.718f;
            float width=era==1?1.856f:1.801f;
            float band=.131f+.061f*Suite;
            Box(x,y,z-.819f,width,.017f,band,accent);
            for(int i=0;i<n;i++)
            {
                float u=x+((i+.5f)/n-.5f)*width;
                Box(u,y+.017f,z-.82f,width/n*.473f,.009f,band*.62f,i%2==0?Cream:Straw);
            }
            float head=.454f+region.Pitch*.443f+.09f*Suite;
            if(era==1)
            {
                Box(x,.29f,z+1.204f,1.992f,head-.29f,.077f,trim);
                for(int i=0;i<n;i++)
                    Box(x+((i+.5f)/n-.5f)*1.89f,.579f,z+1.159f,1.8f/n,head-.614f,.032f,
                        i%2==0?Straw:accent);
                return;
            }
            if(era==4 || era==5)return;
            if(style is Finish.Felt or Finish.Weave or Finish.Paper)
            {
                float crest=head+.525f;
                Box(x,crest,3.624f,2.087f,.095f,.099f,Oak);
                for(int i=-1;i<=1;i+=2)Box(x+i*.954f,.367f,3.624f,.091f,crest-.363f,.085f,trim);
                for(int i=0;i<n;i++)
                {
                    float u=x+((i+.5f)/n-.5f)*1.82f;
                    Box(u,1.006f,3.611f,1.766f/n,crest-1,.043f,
                        style==Finish.Paper?Cream:(i&1)==0?textile:accent);
                }
                return;
            }
            if(style==Finish.Inlay || style==Finish.Stone)
            {
                for(int j=-1;j<=1;j+=2)
                    Box(x+j*.91f,.465f,3.636f,.152f,head+.164f,.148f,body);
                for(int i=0;i<n;i++)
                {
                    float u=((i+.5f)/n-.5f)*1.754f;
                    float rise=(head+.549f-.34f*u*u);
                    Box(x+u,.864f,3.643f,1.752f/n,rise-.864f,.132f,body);
                    Box(x+u,rise,3.643f,1.76f/n,.074f,.16f,accent);
                    Box(x+u,rise-.251f,3.56f,1.32f/n,.133f,.042f,textile);
                }
                return;
            }
            float baseY=1.04f+Suite*.051f;
            for(int i=0;i<=n;i++)Box(x+(i/(float)n-.5f)*1.814f,.88f,3.615f,.056f,baseY-.49f,.062f,trim);
            Box(x,baseY+.331f,3.615f,1.955f,.086f,.122f,accent);
            if(style==Finish.Court || style==Finish.Garden)
                Box(x,baseY+.091f,3.615f,1.88f,.072f,.072f,trim);
            else for(int j=-1;j<=1;j+=2)
                Bar(x+j*.915f,baseY+.416f,3.615f,x,baseY+.661f,3.615f,.084f,Oak);
        }

        void Armoire()
        {
            float h=1.185f+.157f*Suite;
            const float x=4.374f,z=1.089f;
            int col=modern?Dye(Canvas,region.Paint.beam,.33f):Oak;
            int panels=2+Partition%2;
            if(Suite==1 || Suite==3)
            {
                Box(x,.007f,z,.643f,h,1.506f,col);
                for(int i=0;i<panels;i++)
                {
                    float centre=z+((i+.5f)/panels-.5f)*1.447f;
                    Box(x-.359f,.102f,centre,.085f,h-.173f,1.395f/panels,modern?body:trim);
                    Box(x-.407f,.182f,centre,.032f,h-.341f,1.094f/panels,modern?Glass:Pine);
                    Box(x-.441f,h*.48f,centre+.356f/panels,.051f,.177f,.047f,Bronze);
                }
                Box(x,h,z,.79f,.067f,1.611f,trim);
                Basket(x,h+.067f,z+.236f,.206f);
                return;
            }
            Box(x,.006f,z,.734f,h,1.546f,col);
            int drawers=Suite==0?2:Suite==2?3:4;
            for(int i=0;i<drawers;i++)
            {
                float step=(h-.159f)/drawers;
                Box(3.985f,.113f+i*step,z,.067f,step-.04f,1.399f,modern?body:Pine);
                Box(3.936f,.09f+(i+.5f)*step,z,.051f,.053f,.269f,Bronze);
            }
            Plant(4.248f,h+.007f,1.40f,.18f);
            if(Suite==2)Pot(x,h+.007f,.78f,.187f,accent);
        }

        void HearthTextiles()
        {
            // Keep the clay pot, worktop and both sleeping pads in the ellipse.
            float z=HearthPlan.BedZ+1.274f;
            float h=.893f+Partition*.179f;
            int n=region.Divisions;
            float width=1.71f+.171f*region.Overhang;
            for(int j=-1;j<=1;j+=2)Post(HearthPlan.BedX+j*width*.5f,z,h,Oak,.071f);
            Box(HearthPlan.BedX,h-.044f,z,width+.136f,.066f,.071f,Oak);
            for(int i=0;i<n;i++)
            {
                float x=HearthPlan.BedX+((i+.5f)/n-.5f)*width;
                float hem=.39f+(i%2)*.081f+.024f*Suite;
                Box(x,hem,z,.96f*width/n,h-hem-.038f,.037f,i%2==0?textile:accent);
                Box(x,hem+.038f,z-.027f,.88f*width/n,.046f,.024f,Straw);
            }
            float span=1.814f;
            for(int i=0;i<=Suite;i++)
                Box(HearthPlan.BedX,.276f,.259f+i*.058f,span,.009f,.034f,i%2==0?textile:accent);
            if(Partition==1 || Partition==2)
                for(int j=0;j<2;j++)
                    m.Drum(-1.29f+j*.383f,.792f,HearthPlan.RackZ,.146f,.202f,.169f,Terra,7,Straw);
        }
    }
}
