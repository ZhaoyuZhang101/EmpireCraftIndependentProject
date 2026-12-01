Shader "ORBIS/CivilizationDemo/TownBattleSmoke"
{
    Properties
    {
        _SunDir ("Sun Direction", Vector) = (0.35, 0.82, -0.45, 0)
        _Tint ("Global Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Opaque" }
        Pass
        {
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _SunDir;
            half4 _Tint;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 n : TEXCOORD0;
                float3 wp : TEXCOORD1;
                float3 lp : TEXCOORD2;
                fixed3 col : COLOR0;
            };

            float Hash31(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1,0,0)), f.x),
                                 lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x),
                                 lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y), f.z);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = normalize(UnityObjectToWorldNormal(v.normal));
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.lp = v.vertex.xyz;
                o.col = GammaToLinearSpace(v.color.rgb);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 n = normalize(i.n);
                half3 v = normalize(UnityWorldSpaceViewDir(i.wp));
                half3 l = normalize(_SunDir.xyz);

                // Billowing volumetric look: sun-wrapped lobes, cool shaded undersides, soft bright silhouettes
                half wrap = saturate(dot(n, l) * 0.55 + 0.45);
                half hemi = n.y * 0.5 + 0.5;
                half lum = lerp(0.58, 1.10, wrap) * lerp(0.82, 1.06, hemi);

                // Lumpy churning micro-detail in object space (stable as puffs scale up)
                float churn = Noise3(i.lp * 7.5) * 0.65 + Noise3(i.lp * 15.0 + 3.1) * 0.35;
                lum *= lerp(0.86, 1.10, churn);

                half fres = pow(1.0 - saturate(dot(n, v)), 2.2);
                half3 col = i.col * lum * _Tint.rgb;
                col = lerp(col, col * 1.18 + 0.05, fres * 0.55);
                // Cool sky bounce in shadow side for depth
                col += half3(0.03, 0.04, 0.06) * (1.0 - wrap);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
