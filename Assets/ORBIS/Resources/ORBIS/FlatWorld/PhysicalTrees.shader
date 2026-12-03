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
        [HideInInspector] _TreeRegional("Regional crown sprite",Float)=0
        [HideInInspector] _ParchmentSceneryWeight("Visible scenery on printed ground",Float)=1
        [HideInInspector] _TreeAtlas("Regional tree pigments and coverage",2D)="white" {}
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
            #pragma instancing_options assumeuniformscaling maxcount:256
            #include "UnityCG.cginc"
            #include "FlatModelLighting.cginc"
            float _TreeClock,_TreeContact,_TreeBlendOp,_TreeRegional;
            float _ParchmentSceneryWeight;
            sampler2D _TreeAtlas;
            UNITY_INSTANCING_BUFFER_START(Forest)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeLife)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeGeo)
                UNITY_DEFINE_INSTANCED_PROP(float4,_TreeFlow)
            UNITY_INSTANCING_BUFFER_END(Forest)
            struct In {float4 vertex:POSITION;float3 normal:NORMAL;fixed4 color:COLOR;float2 part:TEXCOORD0;float3 anchor:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Out
            {
                float4 pos:SV_POSITION;float3 local:TEXCOORD0;half3 tint:COLOR;
                half4 light:TEXCOORD1;half3 season:TEXCOORD2;half3 illumination:TEXCOORD3;
            };
            Out vert(In i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 life=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeLife), geo=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeGeo);
                float4 motion=UNITY_ACCESS_INSTANCED_PROP(Forest,_TreeFlow);
                Out o=(Out)0;
                bool projecting=_TreeContact>.5;
                float3 p,normal=0;
                half leafTransmission=0;
                UNITY_BRANCH if (_TreeRegional>.5)
                {
                    p=float3(i.vertex.x*.8,lerp(.52,.07,motion.w),i.vertex.z*.8);
                    // The four atlas corners describe a broad crown; a cut stump has a level top.
                    float2 slope=i.vertex.xz*(.65*(1-motion.w));
                    normal=normalize(float3(slope.x,1,slope.y));
                    o.local=float3(.5+.5*i.vertex.xz,lerp(2*saturate(life.x),3,motion.w));
                    o.season=half3(geo.w,life.x,life.y*(1-motion.w));
                }
                else
                {
                    float2 flow=motion.xy;
                    float leaf=step(.5,i.part.x)*(1-step(1.5,i.part.x));
                    float fruit=step(1.5,i.part.x);
                    float expansion=saturate((life.x-i.part.y+.09)*3.7)*saturate(life.x*14);
                    p=lerp(i.anchor,i.vertex.xyz,lerp(1,expansion,leaf)*lerp(1,life.z,fruit));
                    float stem=max(0,p.y-.10),wave,derivative;
                    sincos(_TreeClock*1.9+geo.z*2.7+p.y*3.4,wave,derivative);
                    float flex=1+leaf*.27;
                    float2 crossFlow=float2(-flow.y,flow.x);
                    float2 bend=flow*(.66+.46*wave)+crossFlow*(.20*derivative);
                    p.xz+=bend*(stem*stem*flex);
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
                    o.light.x=lerp(.37h,.34h,_TreeRegional)*cast.w*smoothstep(0,.12,key.y);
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
                if(_TreeContact<.5 && _ParchmentSceneryWeight<1)
                    clip(_ParchmentSceneryWeight-TreeCoverageThreshold(i.pos.xy));
                UNITY_BRANCH if (_TreeRegional>.5)
                {
                    float stage = floor(i.local.z);
                    float2 scale = float2(.125,.25);
                    float2 uv = (float2(i.season.x,stage)+saturate(i.local.xy))*scale;
                    half4 crown = tex2D(_TreeAtlas,uv);
                    if (frac(i.local.z)>.001)
                        crown = lerp(crown,tex2D(_TreeAtlas,uv+float2(0,scale.y)),frac(i.local.z));
                    clip(crown.a-.36h);
                    if (_TreeContact<.5)
                    {
                        half3 pigment = crown.rgb;
                        #ifndef UNITY_COLORSPACE_GAMMA
                            pigment = LinearToGammaSpace(pigment);
                        #endif
                        half foliage = saturate((pigment.g-pigment.r)*9);
                        pigment = lerp(pigment,pigment*half3(1.38h,.94h,.69h),
                                       foliage*(1-smoothstep(.26h,.86h,i.season.y)));
                        pigment = lerp(pigment,half3(.80h,.85h,.81h),i.season.z*.76h);
                        return half4(GammaToLinearSpace(saturate(pigment))*i.illumination,1);
                    }
                }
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
                return half4(GammaToLinearSpace(saturate(color))*i.illumination,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
