Shader "ORBIS/CivilizationDemo/TownAcademyInterior"
{
    Properties
    {
        _KeyDir ("Overhead Key Light Dir", Vector) = (-0.32, 0.84, -0.44, 0)
        _KeyColor ("Overhead Key Color", Color) = (1.05, 0.96, 0.82, 1)
        _SkyColor ("Ceiling Bounce Color", Color) = (0.44, 0.39, 0.34, 1)
        _GroundColor ("Floor Bounce Color", Color) = (0.26, 0.21, 0.17, 1)
        _LanternA ("Lantern A World Pos + Radius", Vector) = (-2.6, 3.2, 0.5, 6.5)
        _LanternB ("Lantern B World Pos + Radius", Vector) = (2.6, 3.2, 0.5, 6.5)
        _LanternColor ("Warm Lantern Color", Color) = (1.15, 0.78, 0.36, 1)
        _SpeakerSpot ("Active Speaker Focus Pos + Intensity", Vector) = (0, 1.4, 0.6, 0.85)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _KeyDir;
            half4 _KeyColor;
            half4 _SkyColor;
            half4 _GroundColor;
            float4 _LanternA;
            float4 _LanternB;
            half4 _LanternColor;
            float4 _SpeakerSpot;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                half3 worldNormal : TEXCOORD1;
                fixed3 albedo : COLOR0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                o.albedo = GammaToLinearSpace(v.color.rgb);
                return o;
            }

            half3 EvalPointLight(float3 wp, half3 wn, float4 lp, half3 col)
            {
                float3 d = lp.xyz - wp;
                float dist = length(d);
                float atten = saturate(1.0 - dist / max(0.5, lp.w));
                atten = atten * atten;
                half ndl = saturate(dot(wn, d / max(0.001, dist)) * 0.72 + 0.28);
                return col * (atten * ndl);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 n = normalize(i.worldNormal);
                half3 keyDir = normalize(_KeyDir.xyz);
                half ndl = saturate(dot(n, keyDir));
                half hemi = n.y * 0.5 + 0.5;
                half3 light = lerp(_GroundColor.rgb, _SkyColor.rgb, hemi) + _KeyColor.rgb * (ndl * 0.78);

                light += EvalPointLight(i.worldPos, n, _LanternA, _LanternColor.rgb * 0.58);
                light += EvalPointLight(i.worldPos, n, _LanternB, _LanternColor.rgb * 0.58);

                // Warm golden highlight around whichever 3D scholar is currently speaking
                float3 sd = _SpeakerSpot.xyz - i.worldPos;
                float sDist = length(sd);
                float sAtten = saturate(1.0 - sDist / 3.4);
                sAtten = sAtten * sAtten * _SpeakerSpot.w;
                light += half3(1.12, 0.88, 0.48) * (sAtten * 0.55);

                half3 col = i.albedo * light;
                // Gentle tone roll-off to keep warm lacquer highlights rich
                col = col / (1.0 + col * 0.18);
                return half4(col, 1.0);
            }
            ENDCG
        }
    }
}
