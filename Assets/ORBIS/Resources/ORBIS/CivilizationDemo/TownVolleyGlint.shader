Shader "ORBIS/CivilizationDemo/VolleyGlint"
{
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; fixed3 color : COLOR0; };
            Varyings vert(Input v) { Varyings o; o.pos=UnityObjectToClipPos(v.vertex); o.color=GammaToLinearSpace(v.color.rgb); return o; }
            fixed4 frag(Varyings i) : SV_Target { return fixed4(i.color,1); }
            ENDCG
        }
    }
}
