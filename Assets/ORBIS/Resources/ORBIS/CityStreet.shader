Shader "ORBIS/CityStreet"
{
    Properties
    {
        [HideInInspector] _FlatSun ("Sun", Vector) = (0,1,0,0)
        [HideInInspector] _FlatDayNight ("Sky", Float) = 0
        [HideInInspector] _FlatNightAdaptation ("Adaptation", Float) = 0
        [HideInInspector] _OrbisNightParams ("Night", Vector) = (0,1,1,1)
        [HideInInspector] _OrbisMoon ("Moon", Vector) = (0,1,0,0)
        [HideInInspector] _OrbisMoonColor ("Moon colour", Vector) = (.90,.94,1,0)
        [HideInInspector] _OrbisNightSkyColor ("Night colour", Vector) = (.04,.055,.08,0)
        [HideInInspector] _OrbisAirglowColor ("Airglow", Vector) = (.014,.020,.028,0)
        [HideInInspector] _FlatCloudShadows ("Clouds", Float) = 1
        [HideInInspector] _SkyReady ("Cache", Float) = 0
        [HideInInspector] _SkyClock ("Clock", Float) = 0
        [HideInInspector] _FlatAtmosphere ("Air", Float) = 0
        [HideInInspector] _SkyTex ("Sky", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            ZTest LEqual
            ZWrite On
            CGPROGRAM
            #pragma target 4.0
            #pragma multi_compile_local __ CITY_PAVING
            #pragma multi_compile_instancing
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatModelLighting.cginc"
            #include "CivilizationDemo/GongbiPigment.cginc"
            #ifdef CITY_PAVING
            #include "CityStreetPaving.cginc"
            #endif
            float4x4 _CityClip;
            float3 _CityRadial;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 data : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half4 pigment : COLOR;
                half3 indirect : TEXCOORD0;
                half3 direct : TEXCOORD1;
                float3 city : TEXCOORD2;
                half night : TEXCOORD3;
                float4 paint : TEXCOORD4;
            };
            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.city = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = mul(_CityClip, float4(o.city, 1));
                float3 n = UnityObjectToWorldNormal(v.normal);
                FlatModelLight light = FlatModelLighting(_CityRadial, OrbisFastWeatherUV(_CityRadial));
                FlatModelDiffuseParts(light, n.y, dot(n,light.key), o.indirect, o.direct);
                o.night = 1 - FlatDayWeight(_CityRadial);
                o.pigment = v.color;
                o.paint = float4(v.uv,v.data);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = i.pigment.rgb;
                half3 shade = i.indirect + i.direct;
                half occlusion = lerp(.69h,1.h,smoothstep(.05h,2.6h,i.city.y));
                #ifdef CITY_PAVING
                    albedo = CityPavingAlbedo(i.paint.xy, i.paint.zw, albedo);
                    occlusion = .94h;
                #endif
                return half4(GammaToLinearSpace(GongbiPigment(albedo)) * shade * occlusion, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
