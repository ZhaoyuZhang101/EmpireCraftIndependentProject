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
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "../FlatWorld/FlatSurfaceField.cginc"
            #include "../FlatWorld/FlatSkyComposite.cginc"

            float4x4 _TownWorldToPlanet;
            float4 _TownChartCenter;
            float3 _LocalNorth;

            half3 TownMapIrradiance(out half day)
            {
                day = 1;
                if (dot(_TownChartCenter.xyz, _TownChartCenter.xyz) < .5) return 1;
                float3 planetPoint = mul((float3x3)_TownWorldToPlanet, unity_ObjectToWorld._m03_m13_m23);
                float altitude = dot(planetPoint, _TownChartCenter.xyz);
                float relief = altitude - 1 - _ScrollRelief.y * _ScrollRelief.w;
                // Undo FlatReliefPosition and the local stereographic chart at the object's footing.
                float3 tangent = (planetPoint - _TownChartCenter.xyz * altitude) * (1 - relief / .18)
                               - _LocalNorth * (relief * _ScrollRelief.z);
                float q = .25 * dot(tangent, tangent);
                float3 chartRadial = (_TownChartCenter.xyz * (1 - q) + tangent) / (1 + q);
                float3 radial = normalize(lerp(planetPoint, chartRadial, _TownChartCenter.w));
                float2 uv = OrbisGeographicUV(radial);
                radial = FlatRadial(uv);
                day = FlatDayWeight(radial);
                half3 irradiance = FlatDayLight(radial, uv);
                irradiance *= 1 - .52h * day * FlatCloudShadowOpacity(uv, normalize(_FlatSun + float3(0, 1e-7, 0)), _FlatCloudShadows * _SkyReady);
                #ifdef UNITY_COLORSPACE_GAMMA
                    irradiance = GammaToLinearSpace(irradiance);
                #endif
                return irradiance;
            }

            UNITY_INSTANCING_BUFFER_START(Town)
                UNITY_DEFINE_INSTANCED_PROP(float, _BuildProgress)
                UNITY_DEFINE_INSTANCED_PROP(float, _RegionalModelFraction)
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
                half ambient : TEXCOORD0;
                half sunlight : TEXCOORD1;
                float reveal : TEXCOORD2;
                SHADOW_COORDS(3)
                half modelFraction : TEXCOORD4;
            };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                half day;
                half3 irradiance = TownMapIrradiance(day);
                // Mesh swatches are sRGB bytes. ORBIS presents a linear HDR scene even in Gamma.
                o.albedo = GammaToLinearSpace(v.color.rgb) * irradiance;
                half3 n = UnityObjectToWorldNormal(v.normal);
                half up = saturate(.5h + .5h * dot(n, UnityObjectToWorldDir(float3(0, 1, 0))));
                o.ambient = lerp(.55h + .29h * up, .27h + .15h * up, day);
                o.sunlight = .61h * day * saturate(dot(n, _WorldSpaceLightPos0.xyz));
                o.reveal = UNITY_ACCESS_INSTANCED_PROP(Town, _BuildProgress) - v.buildHeight.x;
                o.modelFraction = UNITY_ACCESS_INSTANCED_PROP(Town, _RegionalModelFraction);
                TRANSFER_SHADOW(o);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                clip(i.reveal);
                if (i.modelFraction < 1) clip(i.modelFraction - TownLodThreshold(i.pos.xy));
                half3 light = i.ambient + min(_LightColor0.rgb, 1) * i.sunlight * SHADOW_ATTENUATION(i);
                return half4(i.albedo * light, 1);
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
