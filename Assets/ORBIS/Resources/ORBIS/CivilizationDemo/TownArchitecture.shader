Shader "ORBIS/CivilizationDemo/TownArchitecture"
{
    Properties
    {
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
        [PerRendererData] _BuildProgress ("Construction progress", Range(0, 1)) = 1
        [PerRendererData] _RegionalModelFraction ("Compact mesh fraction", Float) = 1
        [PerRendererData] _RoofRadial ("Surveyed lot footing", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "TownLodDither.cginc"
            #include "AutoLight.cginc"
            #include "TownModelLighting.cginc"
            #include "TownWatchLighting.cginc"

            UNITY_INSTANCING_BUFFER_START(Town)
                UNITY_DEFINE_INSTANCED_PROP(float, _BuildProgress)
                UNITY_DEFINE_INSTANCED_PROP(float, _RegionalModelFraction)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RoofRadial)
            UNITY_INSTANCING_BUFFER_END(Town)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
                float2 buildHeight : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed3 albedo : COLOR0;
                half3 indirect : TEXCOORD0;
                half3 direct : TEXCOORD1;
                float reveal : TEXCOORD2;
                SHADOW_COORDS(3)
                half modelFraction : TEXCOORD4;
                float3 world : TEXCOORD5;
                half3 normal : TEXCOORD6;
                half building : TEXCOORD7;
                float3 local : TEXCOORD8;
            };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 worldKey, worldUp;
                FlatModelLight light = TownModelLight(UNITY_ACCESS_INSTANCED_PROP(Town,_RoofRadial).xyz, worldKey, worldUp);
                half3 n = UnityObjectToWorldNormal(v.normal);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = n;
                o.albedo = GammaToLinearSpace(GongbiPigment(v.color.rgb));
                FlatModelDiffuseParts(light, dot(n,worldUp), dot(n,worldKey), o.indirect, o.direct);
                o.reveal = UNITY_ACCESS_INSTANCED_PROP(Town, _BuildProgress) - v.buildHeight.x;
                o.modelFraction = UNITY_ACCESS_INSTANCED_PROP(Town, _RegionalModelFraction);
                o.building = UNITY_ACCESS_INSTANCED_PROP(Town, _BuildProgress) < .999 ? 1 : 0;
                o.local = v.vertex.xyz;
                TRANSFER_SHADOW(o);
                return o;
            }
            float BuildHash(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 19.19);
                return frac(p.x * p.y);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                // Construction: masonry rises course by course with a ragged, freshly laid top edge
                float jag = i.building > 0 ? (BuildHash(floor(i.local.xz * 3.2)) - .5) * .045 : 0;
                float edge = i.reveal + jag;
                clip(edge);
                if (i.modelFraction < 1) clip(i.modelFraction - TownLodThreshold(i.pos.xy));
                half3 light = i.indirect + i.direct * SHADOW_ATTENUATION(i) + TownWatchDiffuse(i.world, normalize(i.normal));
                half3 albedo = i.albedo;
                if (i.building > 0)
                {
                    // Warm fresh-cut timber / damp new mortar band just below the working edge,
                    // a pale mortar bead on the very top course and faint course lines underneath.
                    half band = 1 - saturate(edge / .07);
                    albedo = lerp(albedo, albedo * 1.22 + half3(.07, .045, .02), band * .65);
                    half bead = 1 - saturate(edge / .012);
                    albedo = lerp(albedo, half3(.86, .80, .68), bead * .7);
                    half course = step(.93, frac(i.local.y * 3.0)) * (1 - band) * .10;
                    albedo *= 1 - course;
                }
                return half4(albedo * light, 1);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "TownLodDither.cginc"

            UNITY_INSTANCING_BUFFER_START(Town)
                UNITY_DEFINE_INSTANCED_PROP(float, _BuildProgress)
                UNITY_DEFINE_INSTANCED_PROP(float, _RegionalModelFraction)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RoofRadial)
            UNITY_INSTANCING_BUFFER_END(Town)

            struct v2f
            {
                V2F_SHADOW_CASTER;
                float reveal : TEXCOORD1;
                half modelFraction : TEXCOORD2;
            };
            v2f vert(appdata_base v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.reveal = UNITY_ACCESS_INSTANCED_PROP(Town, _BuildProgress) - v.texcoord.x;
                o.modelFraction = UNITY_ACCESS_INSTANCED_PROP(Town, _RegionalModelFraction);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                clip(i.reveal);
                if (i.modelFraction < 1) clip(i.modelFraction - TownLodThreshold(i.pos.xy));
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
