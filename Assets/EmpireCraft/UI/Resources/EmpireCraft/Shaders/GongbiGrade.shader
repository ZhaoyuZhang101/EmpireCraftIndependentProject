// 工笔设色 (art direction chosen 2026-12-02): one grade over the whole world camera so the globe, the local
// surface, towns and battles read as one painted map. Softer saturation, colours pulled towards mineral pigments
// (石青 石绿 赭石 朱砂 藤黄 on silk), a warm silk key, ink lines where depth breaks (models, walls, ridges, the
// planet's rim) and a faint paper grain. The UI and the calligraphy draw on top and are untouched.
Shader "EmpireCraft/GongbiGrade"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_TexelSize;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float _GongbiStrength, _GongbiColour, _GongbiInk, _GongbiGrain;

            static const float3 Pigments[6] =
            {
                float3(.42, .60, .50),  // 石绿
                float3(.30, .46, .58),  // 石青
                float3(.64, .46, .30),  // 赭石
                float3(.72, .28, .20),  // 朱砂
                float3(.82, .68, .38),  // 藤黄
                float3(.86, .81, .70),  // 绢
            };

            float Lum(float3 c) { return dot(c, float3(.2126, .7152, .0722)); }

            float3 Pigmented(float3 c)
            {
                float L = Lum(c);
                float3 chroma = c - L;
                float3 target = 0; float total = 0;
                [unroll] for (int k = 0; k < 6; k++)
                {
                    float3 p = Pigments[k], pc = p - Lum(p);
                    float w = exp(-dot(chroma - pc, chroma - pc) / .05);
                    target += w * (L + pc);
                    total += w;
                }
                return total > 1e-3 ? lerp(c, target / total, saturate(total) * .6) : c;
            }

            float Depth01(float2 uv) { return Linear01Depth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv)); }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float L = Lum(c);
                // Models keep their own saturation (they are only pulled to pigments in their shaders), so this is
                // the one desaturation pass, kept light: 青绿山水 pigments are rich, and the flat "dead green" is
                // tamed by the pull onto 石绿 rather than by greying everything. Blacks are not lifted (space and
                // night stay dark) and blue is only lightly warmed so seas keep 石青.
                float3 g = lerp(L.xxx, c, .82);
                g = Pigmented(g);
                g = g * float3(1.03, 1.0, .98) + float3(.028, .022, .006) * smoothstep(.04, .35, L);
                // The political map keeps its realm colours: only part of the colour grade applies there.
                g = lerp(c, g, _GongbiColour);

                // Ink: where depth jumps relative to its own distance (silhouettes, not gentle slopes).
                // On D3D the colour source can arrive flipped relative to the depth texture (as in the atmosphere
                // pass); without this the ink rim is the planet mirrored top-to-bottom rather than its real edge.
                float2 duv = i.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) duv.y = 1 - duv.y;
                #endif
                float2 t = abs(_MainTex_TexelSize.xy);
                float d = Depth01(duv);
                float dl = Depth01(duv - float2(t.x, 0)), dr = Depth01(duv + float2(t.x, 0));
                float du = Depth01(duv + float2(0, t.y)), dd = Depth01(duv - float2(0, t.y));
                float jump = max(max(abs(dl - d), abs(dr - d)), max(abs(du - d), abs(dd - d))) / max(d, 1e-4);
                float ink = smoothstep(.004, .018, jump) * step(d, .999);
                g = lerp(g, float3(.17, .13, .11), ink * _GongbiInk);

                // Paper: fine fibre grain in screen space.
                float2 px = i.uv * _ScreenParams.xy;
                float grain = (Hash(floor(px)) - .5) * .5 + (Hash(floor(px * float2(.12, .5))) - .5);
                g *= 1 + grain * _GongbiGrain;
                return float4(lerp(c, saturate(g), _GongbiStrength), 1);
            }
            ENDCG
        }
    }
}
