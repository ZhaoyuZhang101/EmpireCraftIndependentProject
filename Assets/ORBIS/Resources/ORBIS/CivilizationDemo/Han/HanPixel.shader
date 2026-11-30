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
        [HideInInspector] _HanClip ("First frame, count, rate, phase", Vector) = (0,1,0,0)
        [HideInInspector] _HanPreviousClip ("Previous playback", Vector) = (0,1,0,0)
        _HanLook ("Skin, beard, tunic, straw hat", Vector) = (2,0,6,1)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "../TownModelLighting.cginc"
        #ifdef UNITY_PASS_FORWARDBASE
            #include "AutoLight.cginc"
        #endif

        sampler2D _HanAtlas, _HanPalette;
        float4 _HanAtlas_TexelSize, _HanPalette_TexelSize;
        UNITY_INSTANCING_BUFFER_START(HanPeople)
            UNITY_DEFINE_INSTANCED_PROP(float4, _HanPose)
            UNITY_DEFINE_INSTANCED_PROP(float4, _HanClip)
            UNITY_DEFINE_INSTANCED_PROP(float4, _HanPreviousClip)
            UNITY_DEFINE_INSTANCED_PROP(float4, _HanLook)
        UNITY_INSTANCING_BUFFER_END(HanPeople)

        struct HanVertex
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float4 part : TEXCOORD0;       // transform, outer pigment, lining pigment, pattern
            float4 fabric : TEXCOORD1;     // undeformed pattern coordinates, cuff height
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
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
            #endif
        };

        void sampleRows(float handle, float frame, out float4 x, out float4 y, out float4 z)
        {
            float2 uv = (float2(handle * 3, frame) + .5) * _HanAtlas_TexelSize.xy;
            x = tex2Dlod(_HanAtlas, float4(uv, 0, 0));
            y = tex2Dlod(_HanAtlas, float4(uv + float2(_HanAtlas_TexelSize.x, 0), 0, 0));
            z = tex2Dlod(_HanAtlas, float4(uv + float2(2 * _HanAtlas_TexelSize.x, 0), 0, 0));
        }
        float sampledFrame(float4 playback, float elapsed)
        {
            return playback.x + floor(frac(playback.w + elapsed * playback.z) * playback.y);
        }
        float4 currentPose()
        {
            float4 pose = UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanPose);
            if (pose.w == 0) return pose; // Fixed inspection frame, including prefab previews.
            float elapsed = max(0, _Time.y - pose.x);
            float current = sampledFrame(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanClip), elapsed);
            float blend = saturate(pose.z + elapsed * pose.y);
            if (blend >= 1) return float4(current, current, 1, 0);
            float previous = sampledFrame(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanPreviousClip), elapsed);
            return float4(previous, current, blend * blend * (3 - 2 * blend), 0);
        }
        void applyPose(inout HanVertex v, float4 pose)
        {
            float4 x, y, z;
            sampleRows(v.part.x, pose.y, x, y, z);
            UNITY_BRANCH if (pose.x != pose.y)
            {
                float4 previousX, previousY, previousZ;
                sampleRows(v.part.x, pose.x, previousX, previousY, previousZ);
                if (v.part.w == 5)
                {
                    // Opposing wheel angles cannot be blended as affine rows:
                    // the rim would collapse to its axle as a walking guard stops.
                    float2 a = float2(previousY.y, previousZ.y), b = float2(y.y, z.y);
                    float angle = atan2(a.x * b.y - a.y * b.x, dot(a, b)) * pose.z;
                    float s, c;
                    sincos(angle, s, c);
                    float2 turn = float2(c * a.x - s * a.y, s * a.x + c * a.y);
                    float2 axle = v.fabric.xy;
                    y = float4(0, turn.x, -turn.y, axle.x - dot(float2(turn.x,-turn.y),axle));
                    z = float4(0, turn.y, turn.x, axle.y - dot(turn.yx,axle));
                }
                else
                {
                    x = lerp(previousX, x, pose.z);
                    y = lerp(previousY, y, pose.z);
                    z = lerp(previousZ, z, pose.z);
                }
            }
            v.vertex = float4(dot(x, v.vertex), dot(y, v.vertex), dot(z, v.vertex), 1);
            // A cloth triangle can shear. Transform its normal with the cofactor matrix.
            float3 n = float3(dot(cross(y.xyz, z.xyz), v.normal),
                              dot(cross(z.xyz, x.xyz), v.normal), dot(cross(x.xyz, y.xyz), v.normal));
            v.normal = n * rsqrt(max(dot(n, n), 1e-12));
        }
        float visiblePart(float pattern, float hat)
        {
            return pattern == 4 ? hat - .5 : 1;
        }
        float pixelBlock(float eyeDepth)
        {
            float perspective = lerp(max(eyeDepth, .01), 1, unity_OrthoParams.w);
            float modelUnit = length(mul((float3x3)unity_ObjectToWorld, float3(0,1,0)));
            float pixelsPerMetre = modelUnit * abs(UNITY_MATRIX_P._m11) * _ScreenParams.y * .5 / perspective;
            return clamp(floor(pixelsPerMetre / 54 + .5), 1, 8);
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
            FlatModelLight light = TownModelLight(worldKey, worldUp);
            o.worldKey = worldKey;
            o.irradianceAndDirect = half4(light.irradiance, light.direct);
            o.localKeyAndWarmth = half4(light.key, light.warmth);
            float3 worldNormal = UnityObjectToWorldNormal(v.normal);
            o.worldNormalAndUp = float4(worldNormal, dot(worldNormal, worldUp));
            float3 worldPosition = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 view = UnityWorldToViewPos(worldPosition);
            float block = pixelBlock(-view.z);
            o.pixelAndEye = float4(block, lerp(UnityWorldSpaceViewDir(worldPosition), UNITY_MATRIX_V[2].xyz, unity_OrthoParams.w));
            o.pos = UnityObjectToClipPos(v.vertex);
            snapToCharacterGrid(o.pos, block);
            if (outline)
            {
                float3 n = mul((float3x3)UNITY_MATRIX_V, worldNormal);
                float2 direction = n.xy * rsqrt(max(dot(n.xy, n.xy), .0001));
                float width = clamp(block * .70, .44, 3.0);
                o.pos.xy += direction * width * (2.0 / _ScreenParams.xy) * o.pos.w;
                // Push the ink shell behind nearby overlapping garments.
                float modelUnit = length(mul((float3x3)unity_ObjectToWorld, float3(0,1,0)));
                float4 behind = mul(UNITY_MATRIX_P, float4(view - float3(0, 0, .035 * modelUnit), 1));
                o.pos.z = behind.z / behind.w * o.pos.w;
            }
            #ifdef UNITY_PASS_FORWARDBASE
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
            float bias = front ? 0 : -.25;
            if (i.part.w == 1 && frac(p.z / .05 + atan2(p.x, p.y) * (.9 / 6.2831853)) < .3) row = 9;
            if (i.part.w == 2 && p.z > i.fabric.w) row = 7;
            if (i.part.w == 3) row = facePigment(p, i.look.x, i.look.y);
            FlatModelLight light = pixelLight(i);
            half lightCosine = dot(n.xyz, i.worldKey);
            half shadow = SHADOW_ATTENUATION(i);
            half3 indirect, direct;
            FlatModelDiffuseParts(light, n.w, lightCosine, indirect, direct);
            // The sky-facing side retains a low pigment step even when the key is fully occluded.
            float skyTone = -.16 + .18 * n.w;
            float lighting = lerp(skyTone, lightCosine, saturate(light.direct * shadow)) + bias;
            float tone = step(-.22, lighting) + step(.18, lighting) + step(.64, lighting);
            float4 pigment = palette(row, tone);
            half3 albedo = GammaToLinearSpace(pigment.rgb);
            half3 litPigment = albedo;
            float3 halfway = i.worldKey + normalize(i.pixelAndEye.yzw);
            float gloss = dot(n.xyz, halfway) * rsqrt(max(dot(halfway, halfway), 1e-8));
            if (pigment.a > .5 && lightCosine > 0 && gloss > .93)
                litPigment = GammaToLinearSpace(saturate(pigment.rgb + 60.0 / 255.0));
            return float4(albedo * indirect + litPigment * direct * shadow, 1);
        }
        #endif
        float4 fragInk(HanVaryings i) : SV_Target
        {
            clip(visiblePart(i.part.w, i.look.w));
            float3 rgb = palette(remapPigment(i.part.y, i.look), 0).rgb * (.62 * .7);
            half3 indirect, direct;
            FlatModelDiffuseParts(pixelLight(i), 0, 0, indirect, direct);
            return float4(GammaToLinearSpace(rgb) * indirect, 1);
        }
        ENDCG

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
            Name "Ink"
            Tags { "LightMode"="Always" }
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
