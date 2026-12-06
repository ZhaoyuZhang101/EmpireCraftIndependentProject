Shader "ORBIS/CivilizationDemo/RegionalRoof"
{
    Properties
    {
        [HideInInspector] _FlatSun ("Geographic sun direction", Vector) = (0,1,0,0)
        [HideInInspector] _FlatDayNight ("Planetary day and night", Float) = 0
        [HideInInspector] _FlatNightAdaptation ("Local dark adaptation", Float) = 0
        [HideInInspector] _OrbisNightParams ("Night light settings", Vector) = (0,1,1,1)
        [HideInInspector] _OrbisMoon ("Moon direction and brightness", Vector) = (0,1,0,0)
        [HideInInspector] _OrbisMoonColor ("Moon colour and illuminated fraction", Vector) = (.90,.94,1,0)
        [HideInInspector] _OrbisNightSkyColor ("Linear night sky colour", Vector) = (.040,.055,.080,0)
        [HideInInspector] _OrbisAirglowColor ("Linear airglow colour", Vector) = (.014,.020,.028,0)
        [HideInInspector] _FlatCloudShadows ("Cloud shadows enabled", Float) = 1
        [HideInInspector] _SkyReady ("Sky cache ready", Float) = 0
        [HideInInspector] _SkyClock ("Sky time", Float) = 0
        [HideInInspector] _FlatAtmosphere ("Atmosphere enabled", Float) = 0
        [HideInInspector] _RoofAtlas ("Roof colours, normals and heights", 2D) = "white" {}
        [HideInInspector] _SkyTex ("Geographic cloud column", 2D) = "black" {}
        [PerRendererData] _RoofRadial ("Geographic footing and maximum height (m)", Vector) = (0,0,1,5)
        [PerRendererData] _RegionalModelFraction ("Compact mesh fraction", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+19" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZTest LEqual ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "TownModelLighting.cginc"
            #include "TownLodDither.cginc"

            sampler2D _RoofAtlas;
            float4 _RoofAtlas_TexelSize;
            UNITY_INSTANCING_BUFFER_START(Roof)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RoofRadial)
                UNITY_DEFINE_INSTANCED_PROP(float, _RegionalModelFraction)
            UNITY_INSTANCING_BUFFER_END(Roof)

            // Each atlas tile spans nine local metres. The normal bank's alpha is height
            // divided by five metres, premultiplied by the coverage from the colour bank.
            static const float TileMetres = 9;
            static const float HeightMetres = 5;
            static const float2 TileSpan = float2(1.0/16.0, 1.0/32.0);

            struct In { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out
            {
                float4 pos : SV_POSITION;
                float2 plan : TEXCOORD0;
                half3 irradiance : TEXCOORD1;
                half4 keyDirect : TEXCOORD2;
                float4 tileShadeFraction : TEXCOORD3;
                half4 upElevation : TEXCOORD5;
                half warmth : TEXCOORD6;
                float3 sunRay : TEXCOORD4; // XY is in tile units, Z is in encoded height units.
            };
            Out vert(In v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Out o;
                float4 footing = UNITY_ACCESS_INSTANCED_PROP(Roof, _RoofRadial);
                float3 radial = footing.xyz;
                float2 geo = OrbisGeographicUV(radial);
                float4 sunShadow;
                FlatModelLight light = FlatModelLighting(radial, geo, sunShadow);
                float3x3 frame = TownWorldFrame(radial, geo);
                o.keyDirect = half4(TownObjectRay(mul(light.key, frame)), light.direct);
                o.upElevation = half4(TownObjectRay(frame[1]), light.key.y);
                o.irradiance = light.irradiance;
                o.warmth = light.warmth;

                float3 ray = TownObjectRay(mul(sunShadow.xyz, frame));
                half shade = .37h * sunShadow.w * smoothstep(0, .12, ray.y);
                float maxHeight = footing.w;
                o.sunRay.xy = shade > 0 ? ray.xz * (maxHeight / TileMetres) / max(.27, ray.y) : 0;
                o.sunRay.z = maxHeight / HeightMetres;
                float2 corner = v.vertex.xz / TileMetres + .5;
                o.tileShadeFraction = float4(v.uv - TileSpan * corner, shade, UNITY_ACCESS_INSTANCED_PROP(Roof, _RegionalModelFraction));
                // Extend just the downsun edges, while keeping UVs in the original lot coordinate system.
                float2 downSun = -o.sunRay.xy;
                float2 extension = lerp(min(0, downSun), max(0, downSun), corner);
                o.plan = corner + extension;
                v.vertex.xz += extension * TileMetres;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            float2 AtlasUV(float2 plan, float2 tile, float2 inset)
            {
                return tile + clamp(TileSpan * plan, inset, TileSpan - inset);
            }

            half ShadowCoverage(float2 plan, float3 sunRay, float2 tile, float2 inset, float lod)
            {
                // Only trace the part of the ground-to-sun ray inside this building's tile.
                float2 invRay = (2 * step(0, sunRay.xy) - 1) / max(abs(sunRay.xy), 1e-6);
                float2 t0 = -plan * invRay, t1 = (1 - plan) * invRay;
                float2 entering = min(t0, t1), leaving = max(t0, t1);
                float lo = max(0, max(entering.x, entering.y));
                float hi = min(1, min(leaving.x, leaving.y));
                if (hi <= lo) return 0;

                const int Steps = 8;
                float stride = (hi - lo) / Steps;
                float feather = .04 + .5 * stride * sunRay.z;
                half occlusion = 0;
                [unroll] for (int s = 0; s < Steps; s++)
                {
                    float height = lo + (s + .5) * stride;
                    float2 source = plan + sunRay.xy * height;
                    float rayHeight = height * sunRay.z;
                    float2 uv = AtlasUV(source, tile, inset);
                    half cover = tex2Dlod(_RoofAtlas, float4(uv, 0, lod)).a;
                    float heightSum = tex2Dlod(_RoofAtlas, float4(uv + float2(0, .5), 0, lod)).a;
                    float surface = heightSum / max(cover, 1.0 / 255.0);
                    occlusion = max(occlusion, cover * smoothstep(rayHeight - feather, rayHeight + feather, surface));
                }
                return occlusion;
            }

            half4 frag(Out i) : SV_Target
            {
                if (i.tileShadeFraction.w > 0) clip(TownLodThreshold(i.pos.xy) - i.tileShadeFraction.w);
                // A sixteen-texel mip footprint always fits inside a single 64-texel tile.
                float2 tilePixels = TileSpan * _RoofAtlas_TexelSize.zw;
                float width = max(length(ddx(i.plan) * tilePixels), length(ddy(i.plan) * tilePixels));
                float lod = min(4.0, log2(max(1.0, width)));
                float2 inset = .5 * exp2(ceil(lod)) * _RoofAtlas_TexelSize.xy;
                float2 tile = i.tileShadeFraction.xy;
                half4 roof = 0;
                if (all(i.plan >= 0) && all(i.plan <= 1))
                {
                    float2 uv = AtlasUV(i.plan, tile, inset);
                    roof = tex2Dlod(_RoofAtlas, float4(uv, 0, lod));
                    half3 normal = normalize(tex2Dlod(_RoofAtlas, float4(uv + float2(0, .5), 0, lod)).rgb * 2 - 1);
                    FlatModelLight light;
                    light.irradiance = i.irradiance;
                    light.key = half3(0, i.upElevation.w, 0);
                    light.direct = i.keyDirect.w;
                    light.warmth = i.warmth;
                    half3 indirect, direct;
                    FlatModelDiffuseParts(light, dot(normal, i.upElevation.xyz), dot(normal, i.keyDirect.xyz), indirect, direct);
                    roof.rgb = GammaToLinearSpace(GongbiPigment(roof.rgb)) * (indirect + direct);
                }
                half shadow = 0;
                if (i.tileShadeFraction.z > 0 && roof.a < 1)
                {
                    // Keep thin eaves and towers from shrinking under the height-field filter.
                    float shadowLod = max(0, lod - 1);
                    float2 shadowInset = .5 * exp2(ceil(shadowLod)) * _RoofAtlas_TexelSize.xy;
                    shadow = i.tileShadeFraction.z * ShadowCoverage(i.plan, i.sunRay, tile, shadowInset, shadowLod);
                }
                // Compose the opaque or antialiased roof edge over its own translucent ground shadow.
                shadow *= 1 - roof.a;
                half opacity = roof.a + shadow;
                clip(opacity - 1e-5h);
                return half4((roof.rgb * roof.a + half3(.002h, .003h, .005h) * shadow) / max(opacity, 1e-5h), opacity);
            }
            ENDCG
        }
    }
}
