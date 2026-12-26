namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // A side entrance needs a clear path from the stoop to the passage.
        internal static float DiningX(float door)=>door<0?-1.424f:door>0?-2.537f:-2.82f;
        internal static float StudyShift(float door)=>door>0?-1.314f:0;

        void PeriodBed()
        {
            const float x=2.51f,z=2.439f;
            if(era==1)
            {
                // Packed earth sleeping bench with a woven reed cover.
                m.Box(x,.007f,z,2.22f,.325f,2.47f,0x966341,2.068f,2.383f);
                for(int i=0;i<11;i++)Box(x,.33f,z+(i-5)*.21f,2.077f,.066f,.196f,i%2==0?Straw:Pine);
                for(int j=-1;j<=1;j+=2)
                {
                    Box(x+j*.731f,.395f,z,.06f,.022f,2.26f,Oak);
                    Box(x+j*.432f,.414f,z+.815f,.713f,.138f,.332f,Canvas);
                }
                Box(x,.42f,z-.281f,1.846f,.105f,1.439f,textile);
                for(int j=0;j<3;j++)Box(x,.525f,z-.88f+j*.09f,1.845f,.013f,.043f,Straw);
                return;
            }
            Mattress(x,z);
            if(era==2)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    Box(x+j*.927f,.34f,z,.065f,.104f,2.14f,accent);
                    Box(x+j*.904f,.429f,z-1.031f,.091f,.095f,.091f,Bronze);
                }
            }
            if(era==3 && (Suite is 0 or 2 || Suite==4 && FinishStyle is not (ResidentialStyle.Finish.Weave or ResidentialStyle.Finish.Felt or ResidentialStyle.Finish.Paper)))
            {
                // Drawn-back curtains leave the bed and its occupants visible.
                for(int s=-1;s<=1;s+=2)
                {
                    float u=x+s*.967f;
                    for(int t=-1;t<=1;t+=2)
                    {
                        float v=z+t*1.09f;
                        Post(u,v,2.134f,Walnut,.098f);
                        m.Drum(u,2.126f,v,.087f,.142f,.027f,Bronze);
                        m.Box(u,.562f,v-t*.161f,.15f,.651f,.445f,textile,.102f,.16f);
                        m.Box(u,1.212f,v-t*.161f,.108f,.85f,.155f,textile,.143f,.471f);
                        Box(u,1.171f,v-t*.161f,.171f,.085f,.223f,Straw);
                    }
                    Box(u,2.044f,z,.116f,.111f,2.259f,Oak);
                    Box(x,2.039f,z+s*1.09f,1.98f,.116f,.114f,Oak);
                    Box(x,1.88f,z+s*1.09f,1.96f,.168f,.057f,textile);
                    for(int j=-4;j<=4;j++)Box(x+j*.201f,1.826f,z+s*1.09f,.05f,.102f,.062f,Straw);
                }
            }
            if(era==4)
            {
                // Curved iron head rail and a ribbed cast-iron radiator.
                int bars=region.Divisions+Suite;
                for(int j=-bars;j<=bars;j++)m.Drum(x+j*.852f/bars,.966f,z+1.074f,.032f,.361f,.032f,Rail);
                Bar(x-.88f,1.319f,z+1.074f,x+.88f,1.319f,z+1.074f,.065f,Bronze);
                for(int j=0;j<6;j++)Box(-4.59f,.135f,-.893f-j*.183f,.239f,.695f,.13f,Steel);
                Box(-4.602f,.224f,-1.33f,.131f,.121f,1.285f,Rail);
            }
            if(era==5)
            {
                Box(2.49f,.874f,3.573f,1.956f,.144f,.121f,accent);
                int pictures=1+Suite%3;
                for(int i=0;i<pictures;i++)
                {
                    float u=2.49f+((i+.5f)/pictures-.5f)*1.834f;
                    float w=1.48f/pictures;
                    Box(u,1.233f,3.612f,w,.533f,.051f,trim);
                    Box(u,1.27f,3.581f,w-.071f,.455f,.018f,i==1?0xd79373:accent);
                    Box(u,1.274f,3.568f,w-.073f,.123f,.018f,Cream);
                }
            }
        }

        void PeriodKitchen()
        {
            const float x=-3.481f,z=3.161f;
            if(era==1)
            {
                m.Drum(x,0,z,.675f,.526f,.631f,0xb4734b,10,0xb97d55);
                m.Drum(x,.526f,z,.631f,.257f,.411f,0x925739,10);
                Box(x,.11f,z-.589f,.565f,.366f,.153f,Coal);
                for(int i=-1;i<=1;i++)Bar(x+i*.137f,.139f,z-.913f,x+i*.162f,.224f,z-.483f,.093f,Oak);
                m.Drum(x,.773f,z,.243f,.259f,.388f,Walnut);
                m.Drum(x,1.032f,z,.388f,.169f,.291f,0x7c4940);
                m.Drum(x,1.197f,z,.261f,.014f,.251f,Straw);
            }
            else if(era==4)
            {
                Box(x,.084f,z,1.501f,.804f,.981f,InkBlue);
                Box(x,.873f,z,1.566f,.105f,1.072f,Rail);
                Box(x,.21f,z-.507f,.856f,.465f,.055f,Coal);
                for(int i=-1;i<=1;i+=2)Box(x+i*.46f,.141f,z-.51f,.061f,.647f,.058f,Bronze);
                Box(x,.639f,z-.561f,.665f,.046f,.058f,Bronze);
                m.Drum(x,.975f,z,.362f,.237f,.294f,Steel,10);
                m.Drum(x,1.211f,z,.296f,.034f,.169f,Walnut,10);
                m.Drum(x-.554f,.971f,z+.284f,.126f,1.691f,.125f,Rail);
                for(int j=0;j<3;j++)m.Drum(x-.554f,1.092f+j*.674f,z+.284f,.154f,.078f,.154f,Coal);
            }
            else Stove(x,z);
            if(era is 2 or 3)
            {
                for(int i=0;i<5;i++)
                    Box(x-.589f+i*.294f,.715f,z-.479f,.267f,.095f,.059f,i%2==0?Terra:Pine);
                Box(x,1.788f,z+.326f,1.851f,.081f,.116f,Oak);
                for(int i=-2;i<=2;i+=2)
                {
                    float u=x+i*.322f;
                    Bar(u,1.742f,z+.296f,u,1.444f,z+.251f,.039f,Walnut);
                    m.Drum(u,1.339f,z+.251f,.115f,.119f,.146f,i==0?Bronze:Terra,8);
                }
            }
            if(era==5)
            {
                // Refrigerator, freezer seam, cabinet doors and preparation tiles.
                int enamel=Suite switch {0=>0xc8d1d3,1=>body,2=>Steel,3=>0x566976,_=>Cream};
                Box(-4.19f,0,1.559f,1.011f,1.966f,.977f,enamel);
                for(int i=0;i<2;i++)
                {
                    Box(-3.676f,.042f+i*1.139f,1.559f,.057f,i==0?1.111f:.731f,.954f,Suite==0?Porcelain:enamel);
                    Box(-3.628f,.822f+i*.458f,1.21f,.053f,.226f,.065f,Steel);
                    Box(-1.846f+i*.546f,2.298f,3.483f,.531f,.506f,.498f,accent);
                    Box(-1.846f+i*.546f,2.366f,3.217f,.211f,.032f,.042f,Rail);
                }
            }
        }

        void PeriodStudy(float offset)
        {
            float x=2.468f+offset;
            Table(x,-2.482f,1.819f,.749f,.77f,era==2?0x763528:Oak);
            Stool(x+.025f,-3.34f,era<=2?0:1);
            m.Drum(x+.615f,.774f,-2.602f,.131f,.125f,.072f,Bronze);
            if(era==1)
            {
                // Upright warp-weighted loom with a partly woven cloth.
                int threads=entry>0?8:10+Suite;
                float centre=entry>0?3.86f:3.45f,half=entry>0?.643f:.961f;
                for(int s=-1;s<=1;s+=2)Post(centre+s*half,-.49f,1.959f,Oak,.119f);
                for(int j=0;j<3;j++)Box(centre,.245f+.797f*j,-.49f,2*half+.124f,.117f,.12f,Pine);
                float pitch=(2*half-.265f)/threads;
                for(int j=0;j<threads;j++)
                {
                    float u=centre+(j+.5f-.5f*threads)*pitch;
                    Box(u,.338f,-.493f,.038f,1.548f,.049f,Canvas);
                    m.Drum(u,.158f,-.493f,.054f,.217f,.043f,Terra,5);
                    Box(u,.397f,-.541f,pitch*.989f,.583f,.037f,(j+Suite)%3==0?Straw:textile);
                }
                for(int j=-2;j<=2;j++)Bar(x-.417f,.812f,-2.43f+j*.068f,x+.257f,.812f,-2.46f+j*.068f,.049f,Straw);
                Basket(4.162f,.006f,-1.316f,.377f);
                return;
            }
            if(era==2)
            {
                // Slatted scroll pigeonholes, an unfurled scroll and inkstone.
                for(int j=0;j<4;j++)Box(3.512f,.08f+j*.359f,-.334f,2.177f,.079f,.491f,Oak);
                for(int s=-1;s<=1;s+=2)Post(3.512f+s*1.021f,-.337f,1.242f,Walnut);
                for(int row=0;row<3;row++)
                for(int col=0;col<8;col++)
                {
                    float u=2.713f+col*.226f;
                    Bar(u,.248f+row*.36f,-.13f,u,.248f+row*.36f,-.591f,.168f,(col+row)%3==0?Straw:Canvas);
                }
                Box(x-.231f,.774f,-2.424f,.926f,.013f,.424f,Porcelain);
                for(int i=-1;i<=1;i+=2)Box(x-.231f+i*.458f,.785f,-2.424f,.046f,.038f,.527f,Walnut);
                for(int j=0;j<7;j++)Box(x-.557f+j*.10f,.788f,-2.427f,.019f,.007f,.249f,InkBlue);
            }
            else if(era==3)
            {
                Books(3.733f,0,-.238f,1.933f,4);
                Book(x-.29f,.772f,-2.375f,accent);Book(x-.237f,.831f,-2.365f,Teal);
                Bar(x-.714f,.782f,-2.411f,x-.671f,1.216f,-2.291f,.041f,Oak);
            }
            else
            {
                // Veneered valve radio: fabric speaker, tuning scale and brass knobs.
                Box(3.51f,.006f,-.398f,2.019f,.669f,.634f,Walnut);
                Box(3.51f,.673f,-.409f,1.268f,.753f,.527f,Oak);
                Box(3.51f,.75f,-.682f,1.156f,.57f,.033f,Canvas);
                for(int j=0;j<7;j++)Box(3.036f+j*.112f,.76f,-.708f,.041f,.541f,.031f,Walnut);
                Box(3.916f,1.13f,-.731f,.232f,.086f,.055f,InkBlue);
                for(int j=-1;j<=1;j+=2)Box(3.921f+j*.074f,.84f,-.73f,.083f,.091f,.052f,Bronze);
                Box(x-.271f,.773f,-2.436f,.838f,.014f,.494f,Cream);
                for(int j=0;j<5;j++)Box(x-.27f,.788f,-2.27f-.07f*j,.714f,.008f,.024f,InkBlue);
            }
            Cup(x+.304f,.77f,-2.384f);
            Plant(4.369f,0,-1.337f,.248f);
        }
    }
}
