Shader "ORBIS/CivilizationDemo/WatchFlame"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half3 radiance : COLOR0;
            };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                float tip = saturate(v.vertex.y * 4.2);
                float phase = _Time.y * 11 + dot(unity_ObjectToWorld._m03_m13_m23, float3(197, 127, 307));
                v.vertex.x += tip * tip * (.022 * sin(phase) + .012 * cos(phase * 1.8));
                v.vertex.z += tip * tip * .016 * cos(phase * 1.37);
                v.vertex.y *= 1 + .075 * sin(phase * 1.73);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.radiance = GammaToLinearSpace(v.color.rgb) * (1.04 + .07 * cos(phase));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(i.radiance, 1); }
            ENDCG
        }
    }
    Fallback Off
}
