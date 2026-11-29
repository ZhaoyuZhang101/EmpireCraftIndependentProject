Shader "ORBIS/CivilizationDemo/TownGroundShadow"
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
        [PerRendererData] _RoofRadial ("Geographic footing", Vector) = (0,0,1,0)
        [PerRendererData] _BuildProgress ("Construction progress", Range(0,1)) = 1
        [PerRendererData] _RegionalModelFraction ("Compact mesh fraction", Float) = 1
        [HideInInspector] _ShadowStencilWrite ("Shadow stencil write mask", Float) = 1
        [HideInInspector] _ShadowStencilTest ("Shadow stencil comparison", Float) = 6
        [HideInInspector] _ShadowBlendOp ("Shadow blend operation", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+11" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Name "TOWN_GROUND_SHADOW"
            Cull Off ZTest LEqual ZWrite Off Offset -1, -1
            Stencil { Ref 1 ReadMask 1 WriteMask [_ShadowStencilWrite] Comp [_ShadowStencilTest] Pass Replace }
            Blend SrcAlpha OneMinusSrcAlpha
            BlendOp [_ShadowBlendOp]
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "../FlatWorld/FlatSurfaceField.cginc"
            #include "../FlatWorld/FlatSkyComposite.cginc"
            #include "TownLodDither.cginc"

            float _ShadowBlendOp;
            UNITY_INSTANCING_BUFFER_START(Caster)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RoofRadial)
                UNITY_DEFINE_INSTANCED_PROP(float, _BuildProgress)
                UNITY_DEFINE_INSTANCED_PROP(float, _RegionalModelFraction)
            UNITY_INSTANCING_BUFFER_END(Caster)

            struct Input { float4 vertex : POSITION; float2 buildHeight : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float reveal : TEXCOORD0;
                half opacity : TEXCOORD1;
                half meshFraction : TEXCOORD2;
            };
            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 radial = UNITY_ACCESS_INSTANCED_PROP(Caster, _RoofRadial).xyz;
                float2 uv = OrbisGeographicUV(radial);
                float3 sun = normalize(_FlatSun + float3(0, 1e-7, 0));
                float3 localSun = lerp(float3(.4, .82, .4), FlatGeographicLight(uv, sun).xzy, _FlatDayNight);
                float3 projectedVertex = v.vertex.xyz;
                // Each lot is oriented to the same surveyed terrain triangle as its building.
                projectedVertex.xz -= localSun.xz * max(0, projectedVertex.y) / max(.27, localSun.y);
                projectedVertex.y = .013;
                Varyings o;
                o.pos = UnityObjectToClipPos(float4(projectedVertex, 1));
                o.reveal = UNITY_ACCESS_INSTANCED_PROP(Caster, _BuildProgress) - v.buildHeight.x;
                o.meshFraction = UNITY_ACCESS_INSTANCED_PROP(Caster, _RegionalModelFraction);
                half cloud = FlatCloudShadowOpacity(uv, sun, _SkyReady * _FlatCloudShadows);
                o.opacity = .37h * smoothstep(.012, .23, localSun.y) * (1 - .84h * cloud);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(i.reveal);
                clip(i.opacity - .001h);
                if (i.meshFraction < 1) clip(i.meshFraction - TownLodThreshold(i.pos.xy));
                if (_ShadowBlendOp > .5)
                {
                    // With no stencil, repeated triangles must darken exactly the same samples.
                    float2 p = floor(i.pos.xy);
                    float2 a = fmod(p, 2), b = fmod(floor(p * .5), 2), c = fmod(floor(p * .25), 2);
                    float3 ranks = 2 * float3(a.x,b.x,c.x) + 3 * float3(a.y,b.y,c.y)
                                 - 4 * float3(a.x*a.y,b.x*b.y,c.x*c.y);
                    clip(i.opacity - (dot(ranks, float3(16,4,1)) + .5) / 64);
                    return half4(.002h, .003h, .005h, 1);
                }
                return half4(.002h, .003h, .005h, i.opacity);
            }
            ENDCG
        }
    }
    Fallback Off
}
