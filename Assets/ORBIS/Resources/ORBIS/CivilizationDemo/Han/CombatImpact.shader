Shader "ORBIS/Han/CombatImpact"
{
    Properties { _MainTex ("Han combat frames", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _FrameRect;
            struct Input { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Input v) {
                Varyings o; o.pos=UnityObjectToClipPos(v.position); o.uv=v.uv*_FrameRect.xy+_FrameRect.zw; return o;
            }
            fixed4 frag(Varyings i) : SV_Target { return tex2D(_MainTex,i.uv); }
            ENDCG
        }
    }
}
