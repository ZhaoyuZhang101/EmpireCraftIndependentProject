Shader "ORBIS/CivilizationDemo/TownGunpowderSmoke"
{
    Properties
    {
        _SunDir ("Sun Direction", Vector) = (0.35, 0.82, -0.45, 0)
        _Tint ("Cloud Tint & Alpha", Color) = (0.92, 0.92, 0.90, 0.62)
        _WarmCore ("Muzzle Glow", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _SunDir;
            half4 _Tint;
            half _WarmCore;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 n : TEXCOORD0;
                float3 wp : TEXCOORD1;
                float3 lp : TEXCOORD2;
                fixed4 col : COLOR0;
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
                o.col = fixed4(GammaToLinearSpace(v.color.rgb), v.color.a);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 n = normalize(i.n);
                half3 v = normalize(UnityWorldSpaceViewDir(i.wp));
                half3 l = normalize(_SunDir.xyz);

                // Soft sunlit gunpowder smoke bank: bright warm upper lobes, cool slate-blue underbelly
                half wrap = saturate(dot(n, l) * 0.55 + 0.45);
                half hemi = n.y * 0.5 + 0.5;
                half lum = lerp(0.56, 1.12, wrap) * lerp(0.84, 1.08, hemi);

                float churn = Noise3(i.lp * 4.5 + float3(0, -_Time.y * 0.35, 0)) * 0.65
                            + Noise3(i.lp * 9.5 + 2.3) * 0.35;
                lum *= lerp(0.88, 1.12, churn);

                half3 smoke = i.col.rgb * _Tint.rgb * lum;
                smoke += half3(0.03, 0.035, 0.05) * (1.0 - wrap);
                // Muzzle fire illumination fading quickly inside fresh blast puffs
                smoke += half3(0.95, 0.44, 0.12) * (_WarmCore * (0.45 + 0.55 * churn));

                // Soft feathered edge alpha so overlapping smoke puffs blend into a real rolling battlefield haze!
                half ndotv = saturate(dot(n, v));
                half feather = pow(ndotv, 0.72) * lerp(0.72, 1.15, churn);
                half alpha = saturate(_Tint.a * i.col.a * feather);
                return fixed4(smoke, alpha);
            }
            ENDCG
        }
    }
}
