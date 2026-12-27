Shader "ORBIS/CivilizationDemo/TownBattlefieldGround"
{
    Properties
    {
        [HideInInspector] _FieldCull ("Sidedness", Float) = 2
        [HideInInspector] _FieldCloth ("Standard fabric and wind clock", Vector) = (0,0,0,0)
        [HideInInspector] _FlatSun ("Geographic sun direction", Vector) = (0,1,0,0)
        [HideInInspector] _FlatDayNight ("Planetary day and night", Float) = 0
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
        [HideInInspector] _SkyTex ("Geographic cloud column", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Cull [_FieldCull]
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "TownBattleLight.cginc"
            float4 _FieldCloth;
            struct InVertex { float4 p:POSITION; float3 normal:NORMAL; half4 col:COLOR; float3 badge:TEXCOORD0; };
            struct Varying { float4 p:SV_POSITION; half3 lit:COLOR0; float3 badge:TEXCOORD0; half3 light:TEXCOORD1; };
            Varying vert(InVertex i)
            {
                Varying o;
                float3 n=FieldNormal(i.normal);
                half3 light;
                if (_FieldCloth.x>.5)
                {
                    float fold=abs(i.p.x);
                    float wave=fold*7.2-_FieldCloth.y*4.3+i.p.y*1.35;
                    // The staff stays anchored. The crest, hem and cloth
                    // bend by the same amount on both sides of the silk.
                    i.p.z+=smoothstep(.12,1.32,fold)*(.095*sin(wave)+.031*sin(wave*1.71));
                    float3 key,up;
                    FlatModelLight sky=TownModelLight(key,up);
                    half a,b;
                    FlatClothAngles(sky.key.y,dot(n,key),a,b);
                    half3 indirect,direct;
                    FlatModelDiffuseParts(sky,a,b,indirect,direct);
                    light=indirect+direct;
                }
                else
                {
                    float3 key;
                    light=FieldIrradiance(n,key);
                }
                o.badge=_FieldCloth.x>.5 ? i.badge : 0;
                o.light=light;
                o.p=UnityObjectToClipPos(i.p);
                o.lit=GammaToLinearSpace(GongbiPigment(i.col.rgb))*light;
                return o;
            }
            half4 frag(Varying i) : SV_Target
            {
                if(i.badge.z<.5)return half4(i.lit,1);
                float2 uv=i.badge.xy;
                float2 q=float2((uv.x-.435)*2.63,uv.y);
                float2 aa=clamp(fwidth(q),.005,.24);
                float mark;
                if(i.badge.z<1.5)
                {
                    // Infantry. A pointed shield with a metal boss.
                    float shield=max(abs(q.x)-.42+max(-q.y-.11,0)*.77,max(q.y-.54,-q.y-.64));
                    mark=min(abs(shield+.069)-.064,length(q)-.115);
                }
                else if(i.badge.z<2.5)
                {
                    // Fast troops fly two nested chevrons.
                    mark=max(abs(q.y)-.53,min(abs(q.x+.10+abs(q.y)*.58),
                        abs(q.x-.32+abs(q.y)*.58))-.102);
                }
                else if(i.badge.z<3.5)
                {
                    float shaft=max(abs(q.x)-.46,abs(q.y)-.077);
                    float bow=max(abs(q.y)-.53,abs(q.x-.094+q.y*q.y*1.22)-.065);
                    mark=min(min(shaft,bow),max(abs(q.y)+q.x-.61,.295-q.x));
                }
                else
                {
                    // Guns and siege trains carry a spoked wheel.
                    float r=length(q);
                    float spoke=min(min(abs(q.x),abs(q.y)),abs(abs(q.x)-abs(q.y))*.707);
                    mark=min(abs(r-.447)-.072,max(r-.45,spoke-.045));
                }
                float edge=max(abs(uv.y)-.89,.035-abs(uv.x-.153));
                half cord=smoothstep(-aa.y*.56,aa.y*.56,edge);
                half motif=1-smoothstep(-aa.x*.46,aa.x*.46,mark);
                half3 gold=GammaToLinearSpace(half3(.96,.78,.37));
                half3 silk=GammaToLinearSpace(half3(1,.91,.68));
                return half4(lerp(i.lit,lerp(silk,gold,cord)*i.light,max(cord,motif)),1);
            }
            ENDCG
        }
    }
}
