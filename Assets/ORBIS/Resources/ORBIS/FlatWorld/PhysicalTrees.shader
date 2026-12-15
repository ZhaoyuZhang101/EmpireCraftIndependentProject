Shader "ORBIS/FlatWorld/PhysicalTrees"
{
    Properties
    {
        [HideInInspector] _FlatNightAdaptation ("Local dark adaptation", Float) = 0
        [HideInInspector] _OrbisNightParams ("Night light settings", Vector) = (0,1,1,1)
        [HideInInspector] _OrbisMoon ("Moon direction and brightness", Vector) = (0,1,0,0)
        [HideInInspector] _OrbisMoonColor ("Moon colour and illuminated fraction", Vector) = (.90,.94,1,0)
        [HideInInspector] _OrbisNightSkyColor ("Linear night sky colour", Vector) = (.040,.055,.080,0)
        [HideInInspector] _OrbisAirglowColor ("Linear airglow colour", Vector) = (.014,.020,.028,0)
        [HideInInspector] _FlatCloudShadows ("Cloud shadows enabled", Float) = 1
        [HideInInspector] _SkyReady ("Sky cache ready", Float) = 0
        [HideInInspector] _SkyClock ("Sky time", Float) = 0
        [HideInInspector] _FlatAtmosphere ("Atmosphere enabled", Float) = 0
        [HideInInspector] _FlatSun("Sun direction",Vector)=(0,1,0,0)
        [HideInInspector] _FlatDayNight("Planetary lighting",Float)=0
        [HideInInspector] _SkyTex("Geographic cloud column",2D)="black" {}
        [HideInInspector] _TreeClock("Wind time",Float)=0
        [HideInInspector] _TreeContact("Ground shadow mode",Float)=0
        [HideInInspector] _TreeWallA("Nearest eaves",Vector)=(0,0,0,0)
        [HideInInspector] _TreeWallB("Further eaves",Vector)=(0,0,0,0)
        [HideInInspector] _ParchmentSceneryWeight("Visible scenery on printed ground",Float)=1
        [HideInInspector] _TreeZWrite("Write depth",Float)=1
        [HideInInspector] _TreeStencilWrite("Shadow stencil write mask",Float)=0
        [HideInInspector] _TreeStencilTest("Shadow stencil comparison",Float)=8
        [HideInInspector] _TreeBlendOp("Shadow blend operation",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+12" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Name "TREE"
            Cull Off ZTest LEqual ZWrite [_TreeZWrite]
            Stencil { Ref 1 ReadMask 1 WriteMask [_TreeStencilWrite] Comp [_TreeStencilTest] Pass Replace }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            BlendOp [_TreeBlendOp]
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local __ CITY_CANOPY CITY_HEIGHT
            #pragma instancing_options assumeuniformscaling maxcount:256
            #include "UnityCG.cginc"
            #include "FlatModelLighting.cginc"
            #if defined(CITY_CANOPY) || defined(CITY_HEIGHT)
            #include "../CityStreetLighting.cginc"
            #endif
            float _TreeClock,_TreeContact,_TreeBlendOp;
            float _ParchmentSceneryWeight;
            #ifdef CITY_CANOPY
            int _FieldHands;
            float4 _FieldStances[4];
            float _FieldReach;
            #endif
            UNITY_INSTANCING_BUFFER_START(Forest)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeLife)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeGeo)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeFlow)
                #if defined(CITY_CANOPY) || defined(CITY_HEIGHT)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeWallA)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeWallB)
                #endif
            UNITY_INSTANCING_BUFFER_END(Forest)
            struct In {float4 vertex:POSITION;float3 normal:NORMAL;fixed4 color:COLOR;float2 part:TEXCOORD0;float3 anchor:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Out
            {
                float4 pos:SV_POSITION;float3 local:TEXCOORD0;half3 tint:COLOR;
                half4 light:TEXCOORD1;half3 season:TEXCOORD2;half3 illumination:TEXCOORD3;
                #ifdef CITY_CANOPY
                float4 street:TEXCOORD4; half3 direct:TEXCOORD5;
                #endif
            };
            Out vert(In i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 life=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeLife), geo=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeGeo);
                float4 motion=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeFlow);
                Out o=(Out)0;
                #ifdef CITY_HEIGHT
                const bool projecting=true;
                #else
                bool projecting=_TreeContact>.5;
                #endif
                float3 p,normal=0;
                half leafTransmission=0;
                {
                    float2 flow=motion.xy;
                    float leaf=step(.5,i.part.x)*(1-step(1.5,i.part.x));
                    float fruit=step(1.5,i.part.x);
                    float expansion=saturate((life.x-i.part.y+.09)*3.7)*saturate(life.x*14);
                    p=lerp(i.anchor,i.vertex.xyz,lerp(1,expansion,leaf)*lerp(1,life.z,fruit));
                    #if defined(CITY_CANOPY) || defined(CITY_HEIGHT)
                    // Same local flex in the visible pass, solar projection and
                    // CPU picking. New tips ripple while their anchors stay put.
                    float3 lever=p-i.anchor;
                    float tip=saturate(dot(lever,lever)*19)*leaf;
                    float ripple=sin(_TreeClock*4.18+geo.z*3.13+i.part.y*13.73+dot(p.xz,float2(4.5,6.1)));
                    float flutter=ripple*tip*min(.155,abs(flow.x)+abs(flow.y));
                    p.y+=.116*flutter;
                    p.xz+=float2(-flow.y,flow.x)*(.62*flutter);
                    #endif
                    float stem=max(0,p.y-.10),wave,derivative;
                    sincos(_TreeClock*1.9+geo.z*2.7+p.y*3.4,wave,derivative);
                    float flex=1+leaf*.27;
                    float2 crossFlow=float2(-flow.y,flow.x);
                    float2 bend=flow*(.66+.46*wave)+crossFlow*(.20*derivative);
                    p.xz+=bend*(stem*stem*flex);
                    #if defined(CITY_CANOPY) || defined(CITY_HEIGHT)
                    // Match FitStreetTip in picking. The smooth shoulder has
                    // unit slope at .78 and approaches the eave from below.
                    float4 wallB=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeWallB);
                    UNITY_BRANCH if(wallB.w>0 && p.y>.10)
                    {
                        float4 wallA=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeWallA);
                        float q=max(dot(p.xz,wallA.xy),dot(p.xz,wallA.zw));
                        q=max(q,dot(p.xz,wallB.xy));
                        if(wallB.z>0)q=max(q,wallB.z*length(p.xz));
                        if(q>.78)p.xz*=(1-.0484/(q-.56))/q;
                    }
                    #endif
                    UNITY_BRANCH if (!projecting)
                    {
                        float2 bendSlope=flow*(1.564*derivative)-crossFlow*(.68*wave);
                        normal=i.normal;
                        normal.y-=dot(normal.xz,2*stem*bend+stem*stem*bendSlope)*flex;
                        normal=normalize(normal);
                        o.local=i.vertex.xyz;
                        o.light.zw=half2(normal.y,life.w);
                        o.tint=i.color.rgb;
                        o.season=half3(leaf,life.x,life.y);
                        leafTransmission=leaf*(1-life.y);
                    }
                }
                #if defined(CITY_CANOPY) || defined(CITY_HEIGHT)
                float3 city=mul(unity_ObjectToWorld,float4(p,1)).xyz;
                #ifdef CITY_HEIGHT
                    // Same animated and seasonally expanded silhouette as the colour pass.
                    float3 sun=normalize(_FlatSun+float3(0,1e-7,0));
                    float3 ray=FlatModelSunShadowRay(FlatGeographicLight(OrbisFastWeatherUV(_CityRadial),sun).xzy,0).xyz;
                    float2 at=city.xz-city.y*ray.xz/max(.32,ray.y);
                    o.pos=float4((at-_CityShadowGrid.xy)*(_CityShadowGrid.z*2),.5,1);
                    #if UNITY_UV_STARTS_AT_TOP
                    o.pos.y=-o.pos.y;
                    #endif
                    o.local.y=city.y;
                #else
                    o.pos=mul(_CityClip,float4(city,1));
                    float4 ray;
                    FlatModelLight light=FlatModelLighting(_CityRadial,OrbisFastWeatherUV(_CityRadial),ray);
                    float3 n=UnityObjectToWorldNormal(normal);
                    half cosine=dot(n,light.key);
                    half3 indirect,direct;
                    FlatModelDiffuseParts(light,n.y,cosine,indirect,direct);
                    o.illumination=indirect;
                    o.street=float4(CityShadowProjection(city,ray),city.y);
                    o.direct=direct+light.irradiance*(.16h*leafTransmission*saturate(-cosine)*light.direct)*half3(1.08h,1,.66h);
                #endif
                #else
                float2 uv=geo.xy*float2(.159154943,.318309886)+.5;
                float3 radial=FlatRadial(uv);
                float2 heading;
                sincos(geo.z,heading.x,heading.y);
                float3x3 frame=FlatModelObjectFrame(radial,uv,heading);
                UNITY_BRANCH if (projecting)
                {
                    float4 cast=FlatModelSunShadow(radial,uv);
                    float3 key=mul(cast.xyz,frame);
                    p.xz-=key.xz*p.y/max(.46,key.y);
                    p.y=.013;
                    o.light.x=.37h*cast.w*smoothstep(0,.12,key.y);
                }
                else
                {
                    FlatModelLight light=FlatModelLighting(radial,uv);
                    half cosine=dot(normal,mul(light.key,frame));
                    half3 indirect,direct;
                    FlatModelDiffuseParts(light,dot(normal,frame[1]),cosine,indirect,direct);
                    half transmission=.16h*leafTransmission*saturate(-cosine)*light.direct;
                    o.illumination=indirect+direct+light.irradiance*transmission*half3(1.08h,1,.66h);
                }
                o.pos=UnityObjectToClipPos(float4(p,1));
                #endif
                return o;
            }
            float Hash3(float3 p)
            {
                p=frac(p*.1031);p+=dot(p,p.yxz+31.7);return frac((p.x+p.y)*p.z);
            }
            float Bayer2(float2 bit)
            {return 2*bit.x+3*bit.y-4*bit.x*bit.y;}
            float TreeCoverageThreshold(float2 position)
            {
                float2 pixel=floor(position);
                return (16*Bayer2(frac(pixel*.5)*2)+4*Bayer2(frac(floor(pixel*.5)*.5)*2)
                        +Bayer2(frac(floor(pixel*.25)*.5)*2)+.5)/64;
            }

            half4 frag(Out i):SV_Target
            {
                #ifdef CITY_HEIGHT
                return half4(max(0,i.local.y),0,0,1);
                #endif
                #ifdef CITY_CANOPY
                UNITY_BRANCH if (_FieldHands>0 && i.street.w>.75 && i.season.x>.5)
                {
                    [loop] for(int h=0;h<_FieldHands;h++)
                    {
                        float4 limb=_FieldStances[h];
                        float2 v=limb.zw-limb.xy, q=i.pos.xy-limb.xy;
                        float2 d=q-v*saturate(dot(q,v)/max(dot(v,v),.1));
                        float rr=dot(d,d)/max(1,_FieldReach*_FieldReach);
                        if(rr<1.95)clip(smoothstep(.53,1.95,rr)-TreeCoverageThreshold(i.pos.xy));
                    }
                }
                #endif
                if(_TreeContact<.5 && _ParchmentSceneryWeight<1)
                    clip(_ParchmentSceneryWeight-TreeCoverageThreshold(i.pos.xy));
                if(_TreeContact>.5)
                {
                    half opacity=i.light.x*_ParchmentSceneryWeight;
                    clip(opacity-.001h);
                    if(_TreeBlendOp>.5)
                    {
                        // Stencil-free targets use stable sample coverage and component-wise Min. Repeated coverage is idempotent.
                        clip(opacity-TreeCoverageThreshold(i.pos.xy));
                        opacity=1;
                    }
                    return half4(.002h,.003h,.005h,opacity);
                }
                float leaf=i.season.x;
                float3 coords=lerp(i.local*float3(48,22,48),i.local*48,leaf);
                float detail=1-smoothstep(.35,1.1,max(fwidth(coords.x),max(fwidth(coords.y),fwidth(coords.z))));
                float mark=Hash3(floor(coords)+floor(i.light.w*31));
                float3 color=i.tint*lerp(1,.86+.24*mark,detail);
                float fall=leaf*(1-smoothstep(.26,.86,i.season.y));
                color=lerp(color,color*float3(1.5,.92,.62)+float3(.07,.018,0),fall*.92);
                float snow=leaf*i.season.z*saturate(i.light.z*1.20+.15);
                color=lerp(color,float3(.80,.85,.81),snow*.82);
                #ifdef CITY_CANOPY
                half shade=CityShadow(i.street.xyz,i.street.w);
                i.illumination=i.illumination*(1-.28h*shade)+i.direct*(1-.95h*shade);
                #endif
                return half4(GammaToLinearSpace(saturate(color))*i.illumination,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
