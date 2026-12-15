Shader "ORBIS/CityViewShadows"
{
    Properties { [HideInInspector] _Chapter ("Progress",Float) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend DstColor Zero
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Chapter;
            struct v2f { float4 pos:SV_POSITION; half density:COLOR; };
            v2f vert(float4 p:POSITION,float4 curve:TEXCOORD0,half4 color:COLOR)
            {
                // The stand-alone town key is (-.45,.75,.6). Ground projection
                // shares the model's clock, including dismantling and rebuilding.
                float t=saturate((_Chapter-min(curve.z,curve.w))/max(.001,abs(curve.w-curve.z)));
                float growth=curve.w==curve.z?1:curve.z>curve.w?1-t:t;
                p.xz+=float2(.60,-.80)*curve.y*growth*color.r;
                v2f o;
                o.pos=UnityObjectToClipPos(p);
                o.density=color.g*saturate(growth*7);
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                return half4(1-half3(.96,.84,.68)*i.density,1);
            }
            ENDCG
        }
    }
}
