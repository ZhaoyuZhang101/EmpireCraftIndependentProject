Shader "ORBIS/CivilizationDemo/TownBattlefieldGround"
{
    Properties
    {
        _SunDir ("Sun Direction", Vector) = (0.35, 0.82, -0.45, 0)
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

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 n : TEXCOORD0;
                fixed3 col : COLOR0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = normalize(UnityObjectToWorldNormal(v.normal));
                o.col = GammaToLinearSpace(v.color.rgb);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 n = normalize(i.n);
                half3 l = normalize(_SunDir.xyz);
                half wrap = saturate(dot(n, l) * 0.5 + 0.5);
                half hemi = n.y * 0.5 + 0.5;
                half lum = lerp(0.68, 1.05, wrap) * lerp(0.88, 1.04, hemi);
                return fixed4(i.col * lum, 1.0);
            }
            ENDCG
        }
    }
}
