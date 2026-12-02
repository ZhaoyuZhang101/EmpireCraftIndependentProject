Shader "ORBIS/CityViewResolve"
{
 // Converts the city view's linear picture for display (the project runs in gamma colour space).
 Properties { _MainTex ("Scene", 2D) = "white" {} }
 SubShader
 {
  Cull Off ZWrite Off ZTest Always
  Pass
  {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   fixed4 frag(v2f_img i):SV_Target { float3 c = tex2D(_MainTex, i.uv).rgb; return fixed4(LinearToGammaSpace(saturate(c)), 1); }
   ENDCG
  }
 }
}
