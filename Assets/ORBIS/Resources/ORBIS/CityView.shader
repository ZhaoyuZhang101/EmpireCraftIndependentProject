Shader "ORBIS/CityView"
{
 // Unlit vertex colours for the real-scale city view (FlatWorld/CityView): ground, water, blocks, streets and
 // the far stand-ins of buildings, with a light haze towards the horizon. Colours are authored in sRGB and
 // written in linear values like the town shaders; ORBIS/CityViewResolve converts the finished picture.
 Properties { _Haze ("Haze colour", Color) = (.80,.87,.93,1) _HazeStart ("Haze start (m)", Float) = 3000 _HazeEnd ("Haze end (m)", Float) = 26000 }
 SubShader
 {
  Tags { "Queue"="Geometry" "RenderType"="Opaque" }
  Pass
  {
   Cull Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   fixed4 _Haze; float _HazeStart, _HazeEnd;
   struct appdata { float4 vertex:POSITION; fixed4 color:COLOR; };
   struct v2f { float4 pos:SV_POSITION; float3 color:COLOR; float fog:TEXCOORD0; };
   v2f vert(appdata v)
   {
    v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = GammaToLinearSpace(v.color.rgb);
    float d = length(UnityObjectToViewPos(v.vertex));
    o.fog = saturate((d - _HazeStart) / max(1, _HazeEnd - _HazeStart)) * .55;
    return o;
   }
   fixed4 frag(v2f i):SV_Target { return fixed4(lerp(i.color, GammaToLinearSpace(_Haze.rgb), i.fog), 1); }
   ENDCG
  }
 }
}
