Shader "ORBIS/CivilizationDemo/TownBattleEmbers"
{
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct InVertex {float4 p : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR;};
            struct OutVertex {float4 p : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR;};
            OutVertex vert(InVertex v)
            {
                OutVertex o;
                o.p=UnityObjectToClipPos(v.p);
                o.color=v.color;
                o.uv=v.uv;
                return o;
            }
            half4 frag(OutVertex i) : SV_Target
            {
                half edge=saturate(1.0-dot(i.uv,i.uv));
                return half4(i.color.rgb,edge*edge*i.color.a);
            }
            ENDCG
        }
    }
}
