Shader "ORBIS/CivilizationDemo/TownNightGlow"
{
    Properties
    {
        _Billboard ("Camera-facing aerial lamp corona", Float) = 0
        _Flicker ("Flicker amplitude", Range(0, 0.15)) = 0.035
        _Boost ("Ground multiplicative light boost", Range(0.5, 16)) = 1.95
        _Sheen ("Subtle wet-stone specular sheen", Range(0, 0.35)) = 0.045
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }

        // Pass 1: True Albedo-Multiplied Ground Light Pool (Blend DstColor One -> Dst * (1 + LampLight))
        // Preserves 100% of cobblestone seams, brick tiles & grass detail with ZERO milky fog washout!
        // Skipped automatically for aerial billboard coronas (_Billboard > 0.5).
        Pass
        {
            Name "GROUND_ALBEDO_LIGHT"
            Cull Off
            ZWrite Off
            Offset -2, -2
            Blend DstColor One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Billboard;
            float _Flicker;
            float _Boost;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 col : COLOR0;
                float phase : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                if (_Billboard > 0.5)
                {
                    o.pos = float4(0, 0, -10, 1);
                    o.uv = 0;
                    o.col = 0;
                    o.phase = 0;
                    return o;
                }
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                // Keep linear chromatic ratios rich & warm; Boost scales total ground illumination!
                o.col = half4(GammaToLinearSpace(v.color.rgb), v.color.a);
                o.phase = dot(unity_ObjectToWorld._m03_m13_m23, float3(173.1, 91.7, 241.3));
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                if (_Billboard > 0.5) discard;
                float r2 = dot(i.uv, i.uv);
                clip(1.0 - r2);
                // Smooth physically windowed inverse-square falloff (capped center prevents multiplicative blowout when lamps overlap!)
                half w = saturate(1.0h - (half)(r2 * r2));
                w *= w;
                half invSq = w / (0.45h + 3.8h * (half)r2);
                half flicker = 1.0h - (half)_Flicker * 0.5h + (half)_Flicker * sin(_Time.y * 5.8 + i.phase);
                half3 lightBoost = i.col.rgb * (invSq * i.col.a * (half)_Boost * flicker);
                return half4(lightBoost, 1.0h);
            }
            ENDCG
        }

        // Pass 2: Either (a) Camera-facing jewel optical corona around the lamp head (_Billboard > 0.5),
        //         or (b) Whisper-subtle warm micro-sheen directly beneath the lantern core (_Billboard <= 0.5)!
        Pass
        {
            Name "CORONA_AND_SHEEN"
            Cull Off
            ZWrite Off
            Offset -2, -2
            Blend SrcAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Billboard;
            float _Flicker;
            float _Sheen;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 col : COLOR0;
                float phase : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                if (_Billboard > 0.5)
                {
                    float3 centerWorld = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                    float worldScale = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                    float radWorld = max(0.05, v.uv2.x) * worldScale;
                    float3 camRight = UNITY_MATRIX_V[0].xyz;
                    float3 camUp = UNITY_MATRIX_V[1].xyz;
                    float3 camFwd = -UNITY_MATRIX_V[2].xyz;
                    float3 worldPos = centerWorld + (camRight * v.uv.x + camUp * v.uv.y) * radWorld - camFwd * (radWorld * 0.24);
                    o.pos = UnityWorldToClipPos(worldPos);
                    o.phase = dot(centerWorld, float3(173.1, 91.7, 241.3));
                }
                else
                {
                    o.pos = UnityObjectToClipPos(v.vertex);
                    o.phase = dot(unity_ObjectToWorld._m03_m13_m23, float3(173.1, 91.7, 241.3));
                }
                o.uv = v.uv;
                o.col = half4(GammaToLinearSpace(v.color.rgb), v.color.a);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv);
                clip(1.0 - r2);
                half edge = smoothstep(1.0h, 0.52h, (half)r2);
                half flicker = 1.0h - (half)_Flicker * 0.5h + (half)_Flicker * sin(_Time.y * 6.2 + i.phase);
                if (_Billboard > 0.5)
                {
                    // Delicate jewel-like optical star-bloom right around the glass/paper lantern!
                    half glint = exp(-(half)r2 * 22.0h) * 0.65h;
                    half bloom = exp(-(half)r2 * 5.6h) * 0.30h;
                    half alpha = saturate((glint + bloom) * edge * i.col.a * flicker);
                    return half4(i.col.rgb * (1.0h + glint * 0.55h) * flicker, alpha);
                }
                else
                {
                    // Whisper-subtle warm grazing sheen directly under lantern core (prevents dead black cracks while ZERO milkiness!)
                    half core = exp(-(half)r2 * 6.5h) * edge;
                    half alpha = saturate(core * i.col.a * (half)_Sheen * flicker);
                    return half4(i.col.rgb * flicker, alpha);
                }
            }
            ENDCG
        }
    }
    Fallback Off
}
