using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // The same dry frontage can be a full yard or only a four-metre
        // store. Both viewpoints use one mesh per culture, period and LOD.
        static readonly Dictionary<(CountryTrade,bool,int,CultureStyle,bool),Mesh> ruralWorks=new();

        internal static Mesh RuralWork(CountryTrade role,bool compact,int era,string family,bool detailed)
        {
            var culture=StyleOf(family);
            int age=era==0?0:era<4?1:2;
            var key=(role,compact,age,culture,detailed);
            if(ruralWorks.TryGetValue(key,out var cached) && cached)return cached;
            var f=new Form(!detailed);
            var palette=Palette(culture);
            bool timber=age==0,modern=age==2;
            uint beam=timber?Timber:palette.beam;
            uint roof=modern?Slate:timber?Thatch:palette.roof;
            uint wall=timber?LightWood:palette.wall;
            uint cap=timber?DarkWood:palette.trim;
            bool east=culture is CultureStyle.Huaxia or CultureStyle.Japan or CultureStyle.China or CultureStyle.Manzhou;

            // An open shed leaves room for the drying rack or loading bay.
            void Shed(float x,float z,float w,float d,float h,bool enclosed)
            {
                var bay=new Bay(TownBuildingKind.Workshop,x,.12f,z,w-.64f,d-.6f,h-.12f);
                f.Box(x,0,z,w-.36f,.17f,d-.31f,palette.baseStone);
                f.Box(x,.17f,z+d*.5f-.36f,w-.66f,h-.22f,.14f,wall);
                for(int s=-1;s<=1;s+=2)
                {
                    float xx=x+s*(w*.5f-.38f);
                    f.Box(xx,.16f,z,.15f,enclosed?h-.23f:.81f,d-.6f,wall);
                    for(int t=-1;t<=1;t+=2)
                    {
                        float zz=z+t*(d*.5f-.33f);
                        f.Box(xx,.13f,zz,.23f,h-.13f,.23f,beam);
                        if(detailed)
                        {
                            f.Box(xx,.14f,zz,.32f,.27f,.32f,palette.baseStone);
                            f.Beam(P(xx,h-.84f,zz),P(xx-s*.6f,h-.13f,zz),.13f,.12f,beam);
                        }
                    }
                }
                if(enclosed)
                {
                    f.Box(x,.17f,bay.Front,w-.69f,h-.25f,.1f,wall);
                    Opening(f,bay,palette,x,bay.Front-.04f,Mathf.Min(w*.41f,1.93f),2);
                    for(int s=-1;s<=1;s+=2)
                    {
                        float vent=x+s*w*.304f;
                        f.Box(vent,h-.89f,bay.Front-.073f,w*.165f,.49f,.061f,DarkWood);
                        if(detailed)for(int slat=0;slat<3;slat++)
                            f.Box(vent,h-.81f+slat*.16f,bay.Front-.14f,w*.17f,.062f,.075f,LightWood);
                    }
                }
                f.Box(x,h-.19f,z-d*.5f+.32f,w-.33f,.19f,.21f,beam);
                if(east && age==1)Roof(f,new RoofShape(x,z,w*.5f,d*.5f,h,.29f*d,.66f,.19f),roof,cap);
                else Pitched(f,bay,w,d,h,d*(modern?.15f:.32f),.73f,roof,cap);
            }

            void GrainBin(float x,float z,float r)
            {
                const int sides=12;
                float y=modern?.28f:.97f;
                float h=modern?4.18f:2.32f;
                var cladding=modern?0xa8b3b7u:timber?0xb1834bu:0xc3935bu;
                if(modern)f.Round(x,0,z,r*.91f,r*.91f,y,1,palette.baseStone,sides);
                else
                {
                    for(int s=-1;s<=1;s+=2)
                    for(int k=-1;k<=1;k++)
                    {
                        float xx=x+s*r*.5f,zz=z+k*r*.53f;
                        f.Box(xx,0,zz,.24f,y,.24f,beam);
                        f.Round(xx,y-.34f,zz,.31f,.31f,.12f,.95f,palette.baseStone);
                    }
                    f.Box(x,y-.21f,z,r*1.69f,.21f,r*1.74f,beam);
                }
                f.Round(x,y,z,r*.78f,r*.78f,h,1,cladding,sides);
                for(int k=0;k<3;k++)
                    f.Round(x,y+k*(h-.17f)*.5f,z,r*.802f,r*.802f,.113f,1,beam,sides);
                if(detailed)for(int k=0;k<sides;k++)
                {
                    float a=k*Mathf.PI*2/sides;
                    f.Box(x+r*.782f*Mathf.Cos(a),y,z+r*.782f*Mathf.Sin(a),.081f,h,.081f,Shade(beam,10));
                }
                float eave=y+h;
                f.Round(x,eave-.1f,z,r,r,.17f,.99f,Shade(roof,-21),sides);
                float rise=modern?.77f:1.55f;
                for(int k=0;k<4;k++)
                {
                    float rad=r*(1-.241f*k);
                    f.Round(x,eave+.06f+k*rise*.25f,z,rad,rad,rise*.25f+.035f,
                        Mathf.Max(.08f,1-.26f*r/rad),modern?Shade(roof,3*k):Shade(Thatch,k*7),sides);
                }
                f.Round(x,eave+rise,z,.215f,.215f,.30f,.73f,cap);
                float front=z-r*.782f;
                f.Box(x,y+.03f,front,.98f,1.61f,.145f,DarkWood);
                f.Box(x,y+.12f,front-.09f,.81f,1.36f,.083f,LightWood);
                for(int i=0;i<2;i++)f.Box(x,y+.27f+i*.95f,front-.15f,.8f,.1f,.066f,beam);
                if(!modern)
                {
                    for(int i=0;i<5;i++)
                        f.Box(x,i*.19f,front-.91f+i*.19f,.98f,.19f,.21f,Shade(beam,i%2*12));
                    if(detailed)for(int s=-1;s<=1;s+=2)
                        f.Beam(P(x+s*.52f,.19f,front-.94f),P(x+s*.52f,.99f,front-.1f),.09f,.09f,beam);
                }
            }

            void Rack(float x,float z,float w)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    float xx=x+s*w*.5f;
                    f.Box(xx,0,z,.13f,1.95f,.13f,beam);
                    f.Beam(P(xx,.03f,z-.42f),P(xx,.78f,z),.09f,.1f,beam);
                    f.Beam(P(xx,.03f,z+.42f),P(xx,.78f,z),.09f,.1f,beam);
                }
                f.Box(x,1.77f,z,w+.21f,.117f,.13f,LightWood);
                if(!detailed)return;
                for(int i=0;i<6;i++)
                {
                    float xx=x+(i-2.5f)*w*.145f;
                    float top=1.55f-.116f*(i%3);
                    f.Box(xx,top,z,.024f,1.80f-top,.024f,Linen);
                    f.Round(xx,top-.44f,z,.076f,.119f,.43f,.55f,i%2==0?0x9daeb0u:0xb6a393u,6);
                    f.Round(xx,top-.62f,z,.122f,.072f,.199f,.31f,Indigo,6);
                }
            }

            void Yard()
            {
                bool fish=role==CountryTrade.Fish;
                float w=compact?4.15f:10.45f,d=compact?4.2f:7.38f;
                Shed(0,d*.22f,w,d*.54f,compact?2.56f:3.26f,!fish);
                if(fish)
                {
                    Rack(0,-d*.335f,w*.80f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        float x=w*.34f*s;
                        f.Round(x,0,-.54f,.31f,.32f,.49f,1.17f,Timber);
                        f.Round(x,.44f,-.54f,.38f,.38f,.072f,1,LightWood);
                        f.Round(x,.502f,-.54f,.31f,.31f,.03f,1,Indigo);
                    }
                }
                else if(role==CountryTrade.Forest)
                {
                    float span=w*.274f,r=compact?.117f:.213f;
                    for(int k=0;k<3;k++)
                    for(int j=0;j<3-k;j++)
                    {
                        float z=-d*.35f+(j-1+k*.5f)*2.13f*r;
                        float y=(1+k*1.82f)*r;
                        float len=span*(1-.054f*((3*k+j)%4));
                        f.Beam(P(-len,y,z),P(len,y,z),2*r,2*r,Shade(beam,k*7+j*5));
                        for(int s=-1;s<=1;s+=2)f.Box(s*len,y-r*.8f,z,.035f,r*1.6f,r*1.63f,Reed);
                    }
                    if(detailed)for(int s=-1;s<=1;s+=2)
                    {
                        float x=s*w*.373f;
                        f.Round(x,0,-d*.271f,w*.057f,w*.057f,.81f,.92f,beam);
                        f.Round(x,.81f,-d*.271f,w*.052f,w*.052f,.028f,.97f,Reed);
                    }
                }
                else
                {
                    // Timber lifting frame and stone sorting bays.
                    float x=w*.265f,z=-d*.31f,h=compact?2.1f:3.97f;
                    for(int s=-1;s<=1;s+=2)
                    {
                        f.Beam(P(x+s*w*.145f,0,z),P(x+s*w*.036f,h,z),.158f,.16f,beam);
                        f.Box(x+s*w*.145f,0,z,.39f,.17f,.48f,palette.baseStone);
                    }
                    f.Box(x,h,z,w*.31f,.18f,.21f,beam);
                    f.Box(x,h*.23f,z,.053f,h*.77f,.05f,DarkWood);
                    f.Round(x,h*.128f,z,.177f,.18f,h*.11f,1.16f,LightWood);
                    for(int i=0;i<3;i++)
                    {
                        float xx=(i-2.36f)*w*.143f,span=w*.131f;
                        f.Box(xx,0,z,span,.24f,d*.29f,palette.baseStone);
                        f.Box(xx,.24f,z,span*.97f,.106f,d*.272f,DarkWood);
                        if(detailed)for(int j=0;j<5;j++)
                            f.Round(xx+span*.22f*Mathf.Cos(j*2.6f),.339f,z+(j-2)*d*.046f,
                                span*.168f,.17f,.14f+.056f*(j%3),.69f,Shade(i==1?Slate:StoneCap,6*j-12),6);
                    }
                }
            }

            void Byre()
            {
                float w=compact?4.12f:17.05f,d=compact?4.16f:13.12f;
                float gate=compact?.61f:1.46f,half=w*.5f,end=d*.5f;
                Shed(w*.231f,d*.21f,w*.44f,d*.44f,compact?2.34f:2.78f,false);
                for(int s=-1;s<=1;s+=2)
                {
                    int lanes=compact?2:6;
                    for(int i=0;i<=lanes;i++)
                    {
                        f.Box(s*half,0,d*((float)i/lanes-.5f),.162f,1.33f,.162f,beam);
                        if(i==0 || i==lanes)continue;
                        float x=s*Mathf.Lerp(gate,half,(float)i/lanes);
                        f.Box(x,0,end,.161f,1.33f,.161f,beam);
                        f.Box(x,0,-end,.161f,1.33f,.161f,beam);
                    }
                    f.Box(s*gate,0,-end,.205f,1.49f,.21f,cap);
                    for(int i=0;i<2;i++)
                    {
                        float h=.54f+.506f*i;
                        f.Box(s*half,h,0,.089f,.118f,d,LightWood);
                        f.Box(s*(half+gate)*.5f,h,-end,half-gate,.118f,.09f,LightWood);
                        if(s==1)f.Box(0,h,end,w,.118f,.09f,LightWood);
                    }
                }
                f.Box(-w*.33f,0,0,w*.119f,.59f,d*.31f,Stone);
                f.Box(-w*.33f,.59f,0,w*.091f,.027f,d*.269f,0x709697);
                if(detailed)for(int n=0;n<4;n++)
                {
                    float x=-w*(.347f-n*.072f);
                    f.Round(x,0,d*.36f,w*.032f,w*.032f,.72f,.81f,Thatch);
                    f.Round(x,.72f,d*.36f,w*.026f,w*.026f,.34f,.12f,Reed);
                }
            }

            if(role==CountryTrade.Grain)
            {
                GrainBin(compact?0:2.96f,compact?.325f:1.47f,compact?1.96f:2.02f);
                if(!compact)
                {
                    Shed(-2.29f,.82f,5.96f,5.96f,3.26f,true);
                    for(int i=0;i<4;i++)
                    {
                        float x=1.28f+i*1.09f;
                        f.Box(x,0,-3.22f,.96f,.126f,1.33f,LightWood);
                        if(!detailed)continue;
                        for(int n=0;n<5;n++)
                            f.Box(x+(n-2)*.174f,.126f,-3.22f,.128f,.049f,1.25f,Shade(Thatch,9*(n%3)));
                    }
                }
            }
            else if(role==CountryTrade.Pasture)Byre();
            else Yard();
            return ruralWorks[key]=f.FinishBuilding($"Rural {role} {culture} era {age} {(compact?"store":"yard")} {(detailed?"local":"atlas")}");
        }
    }
}
