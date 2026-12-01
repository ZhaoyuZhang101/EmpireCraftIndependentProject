Shader "ORBIS/CivilizationDemo/TownNightGlow"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Offset -2, -2
            Blend SrcAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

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
                fixed4 col : COLOR0;
                float phase : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.col = fixed4(GammaToLinearSpace(v.color.rgb), v.color.a);
                o.phase = dot(unity_ObjectToWorld._m03_m13_m23, float3(173.1, 91.7, 241.3));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float r = length(i.uv);
                clip(1.0 - r);
                float core = pow(saturate(1.0 - r), 2.15);
                float halo = pow(saturate(1.0 - r), 1.15) * 0.28;
                float flicker = 0.94 + 0.06 * sin(_Time.y * 5.8 + i.phase);
                float alpha = saturate((core + halo) * i.col.a * flicker);
                return fixed4(i.col.rgb * flicker, alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
