Shader "ORBIS/CivilizationDemo/TownAcademyInterior"
{
    Properties
    {
        _KeyDir ("Overhead Key Light Dir", Vector) = (-0.34, 0.82, -0.46, 0)
        _KeyColor ("Overhead Key Color", Color) = (1.10, 0.99, 0.84, 1)
        _SkyColor ("Ceiling Bounce Color", Color) = (0.46, 0.41, 0.36, 1)
        _GroundColor ("Floor Bounce Color", Color) = (0.25, 0.19, 0.15, 1)
        _LanternA ("Lantern A World Pos + Radius", Vector) = (-2.6, 3.2, 0.5, 7.5)
        _LanternB ("Lantern B World Pos + Radius", Vector) = (2.6, 3.2, 0.5, 7.5)
        _LanternColor ("Warm Lantern Color", Color) = (1.28, 0.82, 0.36, 1)
        _SpeakerSpot ("Active Speaker Focus Pos + Intensity", Vector) = (0, 1.4, 0.6, 0.90)
        _StageBaseY ("Stage Floor Base Y for AO", Float) = 0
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
            float _StageBaseY;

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
                float3 localPos : TEXCOORD1;
                half3 worldNormal : TEXCOORD2;
                fixed3 albedo : COLOR0;
                fixed3 rawSrgb : TEXCOORD3;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm2(float2 p)
            {
                return Noise2D(p) * 0.65 + Noise2D(p * 2.13 + 11.7) * 0.35;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.localPos = v.vertex.xyz;
                o.worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                o.rawSrgb = v.color.rgb;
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
                half3 viewDir = normalize(UnityWorldSpaceViewDir(i.worldPos));
                float3 wp = i.worldPos;
                float3 lp = i.localPos;

                // Triplanar coordinates for seamless procedural surface craftsmanship
                float2 uvFloor = lp.xz;
                float2 uvWall = abs(n.x) > abs(n.z) ? lp.zy : lp.xy;
                float2 uv = abs(n.y) > 0.65 ? uvFloor : uvWall;

                // Classify material archetype gently from vertex sRGB color (wood / gold / flame / carpet / stone)
                half r = i.rawSrgb.r, g = i.rawSrgb.g, b = i.rawSrgb.b;
                half maxC = max(r, max(g, b));
                half minC = min(r, min(g, b));
                half sat = (maxC - minC) / max(0.001h, maxC);

                // Emissive warm lantern paper / fire brazier core detection
                half isFlame = smoothstep(0.84h, 0.94h, r) * smoothstep(0.42h, 0.72h, g) * (1.0h - smoothstep(0.36h, 0.58h, b));
                // Metallic gold / gilded trim detection
                half isGold = smoothstep(0.70h, 0.85h, r) * smoothstep(0.52h, 0.68h, g) * smoothstep(0.28h, 0.50h, sat) * (1.0h - isFlame);
                // Crimson silk / brocade carpet detection
                half isSilk = smoothstep(0.45h, 0.72h, r) * (1.0h - smoothstep(0.28h, 0.46h, g)) * smoothstep(0.32h, 0.55h, sat);

                // Procedural surface relief (stone veining, wood grain, silk brocade weave)
                float grain = Fbm2(uv * float2(3.5, 16.0));
                float marble = Fbm2(uv * 2.8 + float2(Noise2D(uv * 5.2) * 0.6, 0.0));
                float weave = (sin(uv.x * 58.0) * sin(uv.y * 58.0)) * 0.5 + 0.5;

                half3 albedo = i.albedo;
                if (isSilk > 0.35h)
                {
                    // Rich woven brocade sheen & subtle geometric damask motif
                    float damask = smoothstep(0.42, 0.72, sin(uv.x * 14.0) * sin(uv.y * 14.0) * 0.5 + 0.5);
                    albedo *= lerp(0.92h, 1.12h, (half)(weave * 0.45 + damask * 0.55));
                }
                else if (abs(n.y) > 0.65)
                {
                    // Floor marble / polished timber tile variation + crisp subtle mortar edge
                    float2 tileEdge = abs(frac(uv * 0.75) - 0.5);
                    float seam = smoothstep(0.475, 0.495, max(tileEdge.x, tileEdge.y));
                    albedo *= (0.91 + marble * 0.16) * (1.0 - seam * 0.12);
                }
                else
                {
                    // Vertical walls, columns & timber woodwork: delicate wood/stone grain + height patina
                    float streak = lerp(marble, grain, saturate(sat * 1.4));
                    albedo *= (0.90 + streak * 0.18);
                }

                // Subtle architectural floor-corner & ceiling-cove ambient occlusion
                float localH = lp.y;
                half floorAo = lerp(0.76h, 1.0h, saturate((localH - 0.02) / 0.55));
                half wallVignette = lerp(0.84h, 1.0h, saturate(1.0 - (abs(lp.x) / 9.5) * 0.35));
                half ao = abs(n.y) > 0.75 ? wallVignette : (floorAo * wallVignette);

                // Warm 3-point + Twin Lantern + Focus Spot illumination
                half3 keyDir = normalize(_KeyDir.xyz);
                half ndl = saturate(dot(n, keyDir));
                half wrapNdl = saturate(dot(n, keyDir) * 0.72 + 0.28);
                half hemi = n.y * 0.5 + 0.5;
                half3 light = (lerp(_GroundColor.rgb, _SkyColor.rgb, hemi) + _KeyColor.rgb * (wrapNdl * 0.82)) * ao;

                light += EvalPointLight(wp, n, _LanternA, _LanternColor.rgb * 0.66);
                light += EvalPointLight(wp, n, _LanternB, _LanternColor.rgb * 0.66);

                // Warm golden focus spotlight on active speaker / selected occupant / portrait bust
                float3 sd = _SpeakerSpot.xyz - wp;
                float sDist = length(sd);
                float sAtten = saturate(1.0 - sDist / 3.9);
                sAtten = sAtten * sAtten * _SpeakerSpot.w;
                light += half3(1.18, 0.92, 0.52) * (sAtten * 0.58);

                half3 col = albedo * light;

                // Specular reflections on gilded gold trims, polished marble floors & lacquered beams
                half3 halfVec = normalize(keyDir + viewDir);
                half specPower = isGold > 0.3h ? 38.0h : (abs(n.y) > 0.75 ? 26.0h : 18.0h);
                half specWeight = isGold > 0.3h ? 0.52h : (abs(n.y) > 0.75 ? 0.14h : 0.06h);
                half spec = pow(saturate(dot(n, halfVec)), specPower) * ndl;
                col += lerp(_KeyColor.rgb, half3(1.35, 1.05, 0.55), isGold) * (spec * specWeight);

                // Warm golden Fresnel edge sheen on silk, gold, and columns
                half fresnel = pow(1.0h - saturate(dot(n, viewDir)), 3.5h);
                col += half3(0.95, 0.74, 0.42) * (fresnel * (0.06h + isGold * 0.18h + isSilk * 0.08h));

                // Self-illuminated warm radiant glow for lanterns & brazier flames!
                if (isFlame > 0.05h)
                {
                    float flicker = 0.94 + 0.06 * sin(_Time.y * 7.5 + wp.x * 3.1 + wp.z * 2.3);
                    half3 glow = lerp(half3(1.25, 0.56, 0.14), half3(1.55, 1.18, 0.52), smoothstep(0.58h, 0.86h, g));
                    col = lerp(col, glow * flicker, isFlame * 0.92h);
                }

                // Smooth filmic tone mapping preserving deep mahogany shadows & glowing gold
                col = col / (1.0 + col * 0.19);
                return half4(col, 1.0);
            }
            ENDCG
        }
    }
}
