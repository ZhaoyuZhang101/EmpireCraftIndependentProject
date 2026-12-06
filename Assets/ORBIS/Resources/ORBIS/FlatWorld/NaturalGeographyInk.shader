Shader "ORBIS/FlatWorld/NaturalGeographyInk"
{
    Properties
    {
        _MainTex ("Glyph atlas", 2D) = "white" {}
        _Bitmap ("Bitmap fallback", Float) = 0
    }
    SubShader
    {
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "TERRAIN_INK"
            ZTest LEqual
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Bitmap;
            struct vertexInput
            {
                float4 position : POSITION;
                float3 uv : TEXCOORD0;
                float4 geography : TEXCOORD1;
            };
            struct InkVaryings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half2 style : TEXCOORD1;
            };
            InkVaryings vert(vertexInput v)
            {
                InkVaryings o;
                float3 eye = UnityObjectToViewPos(v.position);
                o.position = UnityViewToClipPos(eye);
                // Move only the depth test toward the eye. The printed stroke stays at its original x/y.
                float4 biased = UnityViewToClipPos(eye + float3(0, 0, v.uv.z));
                o.position.z = biased.z * o.position.w / biased.w;
                o.uv = v.uv.xy;
                o.style = v.geography.zw;
                return o;
            }
            half4 frag(InkVaryings i) : SV_Target
            {
                float d = tex2D(_MainTex, i.uv).a;
                float aa = clamp(fwidth(d) * .50, .012, .24);
                bool political = i.style.x > 1.5;
                half water = political ? 0 : i.style.x;
                if (political && _Bitmap < .5)
                {
                    float2 texel = i.uv * _MainTex_TexelSize.zw;
                    float grain = sin(texel.x * 1.27 + texel.y * .73) * sin(texel.y * 1.81 - texel.x * .61);
                    d += .023 * grain * saturate(1 - max(fwidth(texel.x), fwidth(texel.y)) * .5);
                }
                half face = _Bitmap > .5 ? d : smoothstep(.465 - aa, .465 + aa, d);
                float rim = .465 - clamp(.09 + aa * .9, .10, .29);
                half halo = _Bitmap > .5 ? 0 : smoothstep(rim - aa, rim + aa, d);
                half3 ink = lerp(half3(.16, .105, .065), half3(.79, .91, .92), water);
                half3 wash = lerp(half3(.96, .90, .75), half3(.055, .145, .19), water);
                #ifndef UNITY_COLORSPACE_GAMMA
                    ink = GammaToLinearSpace(ink);
                    wash = GammaToLinearSpace(wash);
                #endif
                half outline = halo * (1 - face) * lerp(.77, .87, water);
                return half4(ink * face + wash * outline, face + outline) * i.style.y;
            }
            ENDCG
        }

        Pass
        {
            Name "PRINT_AFTER_ATMOSPHERE"
            ZTest Always
            ColorMask RGB
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 frag(v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
    Fallback Off
}
