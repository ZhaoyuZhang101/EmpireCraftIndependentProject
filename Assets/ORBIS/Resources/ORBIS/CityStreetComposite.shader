Shader "ORBIS/CityStreetComposite"
{
    Properties { _MainTex ("Street layer", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _CityOpacity;
            half4 frag(v2f_img i) : SV_Target
            {
                return tex2D(_MainTex, i.uv) * _CityOpacity;
            }
            ENDCG
        }
    }
    Fallback Off
}
