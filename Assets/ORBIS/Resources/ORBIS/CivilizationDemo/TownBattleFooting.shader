Shader "ORBIS/CivilizationDemo/TownBattleFooting"
{
    SubShader
    {
        Tags { "Queue"="Transparent-45" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off Offset -1,-1
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct InData { float4 p:POSITION; float2 uv:TEXCOORD0; half4 col:COLOR; };
            struct Data { float4 p:SV_POSITION; float2 uv:TEXCOORD0; half4 col:COLOR; };
            Data vert(InData i)
            {
                Data o;
                o.p=UnityObjectToClipPos(i.p);
                o.uv=i.uv;
                o.col=i.col;
                return o;
            }
            half4 frag(Data i) : SV_Target
            {
                half w=saturate(1-dot(i.uv,i.uv));
                return half4(i.col.rgb*.06,i.col.a*w*w);
            }
            ENDCG
        }
    }
}
