Shader "ORBIS/Civilization/Han RT Pixel"
{
    Properties
    {
        [HideInInspector] _TownChartCenter ("Surface chart centre and unfolding", Vector) = (0,0,0,0)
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
        [HideInInspector] _SkyTex ("Geographic cloud column", 2D) = "black" {}
        [NoScaleOffset] _HanAtlas ("Han RT pose atlas", 2D) = "black" {}
        [NoScaleOffset] _HanPalette ("Han RT palette", 2D) = "white" {}
        _HanPose ("Pose override or transition clock", Vector) = (0,0,1,0)
        [PerRendererData] _HanImpact ("Source recoil and local shudder", Vector) = (0,0,0,0)
        [HideInInspector] _HanClip ("First frame, count, rate, phase", Vector) = (0,1,0,0)
        [HideInInspector] _HanPreviousClip ("Previous playback", Vector) = (0,1,0,0)
        _HanLook ("Skin, beard, tunic, straw hat", Vector) = (2,0,6,1)
        [PerRendererData] _HanFooting ("Geographic footing", Vector) = (0,0,0,0)
        [PerRendererData] _HanMapNorth ("Atlas north at the footing", Vector) = (0,0,0,0)
        [PerRendererData] _HanNightWatch ("Raised watch torch", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "../TownModelLighting.cginc"
        #include "../TownWatchLighting.cginc"
        #ifdef UNITY_PASS_FORWARDBASE
            #include "AutoLight.cginc"
        #endif

        #include "HanTownPose.cginc"
        sampler2D _HanPalette;
        float4 _HanPalette_TexelSize;
        struct HanVaryings
        {
            float4 pos : SV_POSITION;
            float4 worldNormalAndUp : TEXCOORD0;
            nointerpolation float4 part : TEXCOORD1;
            float4 fabric : TEXCOORD2;
            nointerpolation float4 look : TEXCOORD3;
            float4 pixelAndEye : TEXCOORD4;
            nointerpolation half4 irradianceAndDirect : TEXCOORD5;
            nointerpolation half4 localKeyAndWarmth : TEXCOORD6;
            nointerpolation half3 worldKey : TEXCOORD7;
            #ifdef UNITY_PASS_FORWARDBASE
                SHADOW_COORDS(8)
                float3 worldPosition : TEXCOORD9;
            #endif
        };

        float screenPixelsPerMetre(float eyeDepth)
        {
            float perspective = lerp(max(eyeDepth, .01), 1, unity_OrthoParams.w);
            float modelUnit = length(mul((float3x3)unity_ObjectToWorld, float3(0,1,0)));
            return modelUnit * abs(UNITY_MATRIX_P._m11) * _ScreenParams.y * .5 / perspective;
        }
        void snapToCharacterGrid(inout float4 clipPos, float block)
        {
            if (block <= 1) return;
            float4 origin = UnityObjectToClipPos(float3(0, 0, 0));
            float2 delta = (clipPos.xy / clipPos.w - origin.xy / max(origin.w, .0001)) * .5 * _ScreenParams.xy;
            float2 snapped = floor(delta / block + .5) * block;
            clipPos.xy += (snapped - delta) * (1.65 / _ScreenParams.xy) * clipPos.w;
        }
        HanVaryings hanVertex(HanVertex v, bool outline)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            HanVaryings o;
            o.look = UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanLook);
            applyPose(v, currentPose());
            o.part = v.part;
            o.fabric = v.fabric;
            float3 worldKey, worldUp;
            FlatModelLight light = TownModelLight(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanFooting).xyz,
                UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanMapNorth).xyz, worldKey, worldUp);
            o.worldKey = worldKey;
            o.irradianceAndDirect = half4(light.irradiance, light.direct);
            o.localKeyAndWarmth = half4(light.key, light.warmth);
            float3 worldNormal = UnityObjectToWorldNormal(v.normal);
            o.worldNormalAndUp = float4(worldNormal, dot(worldNormal, worldUp));
            float3 worldPosition = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 view = UnityWorldToViewPos(worldPosition);
            float pixelsPerMetre = screenPixelsPerMetre(-view.z);
            float block = clamp(floor(pixelsPerMetre / 54 + .5), 1, 8);
            o.pixelAndEye = float4(block, lerp(UnityWorldSpaceViewDir(worldPosition), UNITY_MATRIX_V[2].xyz, unity_OrthoParams.w));
            o.pos = UnityObjectToClipPos(v.vertex);
            snapToCharacterGrid(o.pos, block);
            if (outline)
            {
                float3 n = mul((float3x3)UNITY_MATRIX_V, worldNormal);
                float2 direction = n.xy * rsqrt(max(dot(n.xy, n.xy), .0001));
                float width = min(block * .46, 2.0) * smoothstep(7, 27, pixelsPerMetre);
                // 工笔 铁线描: one character pixel wide (at least a screen pixel) from the distance a figure has a
                // readable shape, so the line reads as part of the pixel figure rather than as speckle.
                float inked = clamp(block, 1.5, 4.0) * smoothstep(2.5, 6, pixelsPerMetre);
                width = lerp(width, inked, _GongbiInkLine);
                // The figures are faceted (hard normals), so a shell pushed only along normals covers one side of
                // the silhouette. Adding the screen direction away from the figure's middle closes the ring.
                float4 middle = UnityObjectToClipPos(float3(0, .9, 0));
                float2 radial = (o.pos.xy / o.pos.w - middle.xy / max(middle.w, .0001)) * _ScreenParams.xy;
                radial *= rsqrt(max(dot(radial, radial), .0001));
                float2 ring = direction + radial * 1.5;
                direction = lerp(direction, ring * rsqrt(max(dot(ring, ring), .0001)), _GongbiInkLine);
                o.pos.xy += direction * width * (2.0 / _ScreenParams.xy) * o.pos.w;
                // Push the ink shell behind nearby overlapping garments.
                float modelUnit = length(mul((float3x3)unity_ObjectToWorld, float3(0,1,0)));
                // With 工笔 ink the shell is drawn before the body and pulled towards the camera instead, so the
                // ground beside the legs cannot hide it; the body then paints over everything inside the outline.
                float push = lerp(-.035, .3, _GongbiInkLine) * modelUnit;
                float4 behind = mul(UNITY_MATRIX_P, float4(view + float3(0, 0, push), 1));
                o.pos.z = behind.z / behind.w * o.pos.w;
            }
            #ifdef UNITY_PASS_FORWARDBASE
                o.worldPosition = worldPosition;
                TRANSFER_SHADOW(o);
            #endif
            return o;
        }
        HanVaryings vertBody(HanVertex v) { return hanVertex(v, false); }
        HanVaryings vertInk(HanVertex v) { return hanVertex(v, true); }

        float4 palette(float row, float tone)
        {
            return tex2D(_HanPalette, (float2(tone, row) + .5) * _HanPalette_TexelSize.xy);
        }
        float remapPigment(float row, float4 look)
        {
            if (row == 2) return look.x;
            if (row == 6) return look.z;
            return row;
        }
        float facePigment(float3 p, float skin, float beard)
        {
            float th = atan2(p.x, p.z - .04);
            float t = (abs(th) - 1.25) / .18;
            float hairline = .148 + .059 * cos(th) - .018 * exp(-t * t);
            bool ear = abs(p.x) > .064 && p.y > .095 && p.y < .165 && p.z > -.002 && p.z < .066;
            if (p.y > hairline && !ear) return 5;
            bool goatee = p.y < .060 && p.y > .030 && abs(p.x) < .021 && p.z > .11;
            bool moustache = p.y > .0868 && p.y < .0935 && abs(p.x) < .020 + .3 * (.093 - p.y) && p.z > .132;
            bool lips = abs(p.x) < .027 && p.y > .057 && p.y < .088 && p.z > .126;
            bool jaw = p.y < .090 - .24 * max(abs(p.x) - .02, 0) && p.y > (p.z > .095 ? .03 : .052)
                       && p.z > .02 && !lips && !(abs(p.x) > .056 && p.z < .04);
            if (beard == 1 && (goatee || moustache)) return 5;
            if (beard == 2 && (jaw || moustache)) return 5;
            float ax = abs(p.x);
            float brow = -8.2606 * ax * ax + .49052 * ax + .159174;
            if (p.z > .1 && ax > .016 && ax < .052 && abs(p.y - brow + .0004) < .0023) return 5;
            if (p.z > .136 && abs(p.x) < .024 - 40 * (p.y - .0716) * (p.y - .0716)
                && p.y > .061 && p.y < .084) return 20;
            return skin;
        }
        FlatModelLight pixelLight(HanVaryings i)
        {
            FlatModelLight light;
            light.irradiance = i.irradianceAndDirect.rgb;
            light.direct = i.irradianceAndDirect.w;
            light.key = i.localKeyAndWarmth.xyz;
            light.warmth = i.localKeyAndWarmth.w;
            return light;
        }
        #ifdef UNITY_PASS_FORWARDBASE
        float4 fragBody(HanVaryings i, bool front : SV_IsFrontFace) : SV_Target
        {
            clip(visiblePart(i.part.w, i.look.w));
            float block = i.pixelAndEye.x;
            float2 delta = (floor(i.pos.xy / block) + .5) * block - i.pos.xy;
            // Resample the posed normal and its up projection at the same character pixel.
            float4 n = i.worldNormalAndUp + ddx(i.worldNormalAndUp) * delta.x + ddy(i.worldNormalAndUp) * delta.y;
            n *= (front ? 1 : -1) * rsqrt(max(dot(n.xyz, n.xyz), 1e-8));
            float3 p = i.fabric.xyz + ddx(i.fabric.xyz) * delta.x + ddy(i.fabric.xyz) * delta.y;
            float row = remapPigment(front ? i.part.y : i.part.z, i.look);
            if (i.part.w == 1 && frac(p.z / .05 + atan2(p.x, p.y) * (.9 / 6.2831853)) < .3) row = 9;
            if (i.part.w == 2 && p.z > i.fabric.w) row = 7;
            if (i.part.w == 3) row = facePigment(p, i.look.x, i.look.y);
            FlatModelLight light = pixelLight(i);
            half lightCosine = dot(n.xyz, i.worldKey);
            half shadow = SHADOW_ATTENUATION(i);
            half3 indirect, direct;
            FlatModelDiffuseParts(light, n.w, lightCosine, indirect, direct);
            // Column 2 is the authored base pigment. The other columns already
            // contain painted lighting and would count the sun and shadows twice.
            float4 pigment = palette(row, 2);
            half3 albedo = GammaToLinearSpace(GongbiPigment(pigment.rgb));
            half3 colour = albedo * (indirect + direct * shadow + TownWatchDiffuse(i.worldPosition, n.xyz));
            if (pigment.a > .5 && lightCosine > 0)
            {
                float3 halfway = i.worldKey + normalize(i.pixelAndEye.yzw);
                float gloss = dot(n.xyz, halfway) * rsqrt(max(dot(halfway, halfway), 1e-8));
                colour += .12h * smoothstep(.90, .99, gloss) * direct * shadow;
            }
            return float4(colour, 1);
        }
        #endif
        float4 fragInk(HanVaryings i) : SV_Target
        {
            clip(visiblePart(i.part.w, i.look.w));
            float3 rgb = palette(remapPigment(i.part.y, i.look), 1).rgb * .81;
            rgb = lerp(rgb, GongbiInkColour, .85 * _GongbiInkLine);
            half3 indirect, direct;
            FlatModelDiffuseParts(pixelLight(i), 0, 0, indirect, direct);
            return float4(GammaToLinearSpace(rgb) * indirect, 1);
        }
        ENDCG

        Pass
        {
            Name "Ink"
            Tags { "LightMode"="Always" }
            // First pass (TownCrowdArt draws pass 0 then 1): the body, drawn next, covers the shell's inside and
            // leaves only the rim. No depth write, so the body is never rejected by its own outline.
            Cull Front ZWrite Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertInk
            #pragma fragment fragInk
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Name "HanPalette"
            Tags { "LightMode"="ForwardBase" }
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertBody
            #pragma fragment fragBody
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            struct HanShadow { V2F_SHADOW_CASTER; float visibility : TEXCOORD1; };
            HanShadow vertShadow(HanVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                applyPose(v, currentPose());
                HanShadow o;
                o.visibility = visiblePart(v.part.w, UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanLook).w);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 fragShadow(HanShadow i) : SV_Target
            {
                clip(i.visibility);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
