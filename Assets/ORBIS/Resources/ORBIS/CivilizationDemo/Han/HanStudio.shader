Shader "ORBIS/Civilization/Han RT Studio"
{
    Properties
    {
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
        [PerRendererData] _HanLivery ("Regimental cloth dye", Vector) = (0,0,0,0)
        [PerRendererData] _StudioTint ("Optional faction/royal tunic tint (alpha=weight)", Color) = (0,0,0,0)
        _KeyDir ("Studio Key Light Dir", Vector) = (-0.36, 0.78, -0.52, 0)
        _KeyColor ("Studio Key Color", Color) = (1.15, 1.04, 0.88, 1)
        _RimColor ("Golden Rim Light Color", Color) = (1.10, 0.84, 0.48, 1)
        _SkyColor ("Ceiling Bounce", Color) = (0.46, 0.42, 0.38, 1)
        _GroundColor ("Floor Bounce", Color) = (0.28, 0.22, 0.18, 1)
        _LanternA ("Lantern A World Pos + Radius", Vector) = (-2.6, 3.2, 0.5, 7.5)
        _LanternB ("Lantern B World Pos + Radius", Vector) = (2.6, 3.2, 0.5, 7.5)
        _LanternColor ("Warm Lantern Color", Color) = (1.20, 0.80, 0.36, 1)
        _SpeakerSpot ("Focus Spotlight World Pos + Intensity", Vector) = (0, 1.4, 0.6, 0.9)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #define HAN_FIELD_DRILL 1
        #include "HanTownPose.cginc"
        #include "../GongbiPigment.cginc"

        sampler2D _HanPalette;
        float4 _HanPalette_TexelSize;
        float4 _KeyDir;
        half4 _KeyColor, _RimColor, _SkyColor, _GroundColor, _LanternColor;
        float4 _LanternA, _LanternB, _SpeakerSpot;
        half4 _StudioTint;
        half4 _HanLivery;

        struct StudioVaryings
        {
            float4 pos : SV_POSITION;
            float3 worldPos : TEXCOORD0;
            float3 worldNormal : TEXCOORD1;
            nointerpolation float4 part : TEXCOORD2;
            float4 fabric : TEXCOORD3;
            nointerpolation float4 look : TEXCOORD4;
        };

        StudioVaryings studioVert(HanVertex v, bool outline)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            StudioVaryings o;
            o.look = UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanLook);
            applyPose(v, currentPose());
            o.part = v.part;
            o.fabric = v.fabric;
            o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
            o.pos = UnityObjectToClipPos(v.vertex);

            if (outline)
            {
                float3 vn = mul((float3x3)UNITY_MATRIX_V, o.worldNormal);
                float2 dir = vn.xy * rsqrt(max(dot(vn.xy, vn.xy), 1e-5));
                float width = lerp(1.35, 2.2, _GongbiInkLine);
                o.pos.xy += dir * width * (2.0 / _ScreenParams.xy) * o.pos.w;
                o.pos.z -= 0.00018 * o.pos.w;
            }
            return o;
        }

        StudioVaryings vertBody(HanVertex v) { return studioVert(v, false); }
        StudioVaryings vertInk(HanVertex v) { return studioVert(v, true); }

        float4 palette(float row, float tone)
        {
            return tex2D(_HanPalette, (float2(tone, row) + .5) * _HanPalette_TexelSize.xy);
        }

        float remapPigment(float row, float4 look)
        {
            if (row == 2) return look.x;
            if (row == 6) return (uint)look.z & 255u;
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
            // Subtle crisp eyes right below brow arch for close-up portrait expressiveness!
            float eyeY = brow - 0.022;
            if (p.z > .115 && ax > .020 && ax < .044 && abs(p.y - eyeY) < .0075) return 5;
            if (p.z > .136 && abs(p.x) < .024 - 40 * (p.y - .0716) * (p.y - .0716)
                && p.y > .061 && p.y < .084) return 20;
            return skin;
        }

        half3 EvalPointLight(float3 wp, half3 wn, float4 lp, half3 col)
        {
            float3 d = lp.xyz - wp;
            float dist = length(d);
            float atten = saturate(1.0 - dist / max(0.5, lp.w));
            atten = atten * atten;
            half ndl = saturate(dot(wn, d / max(0.001, dist)) * 0.70 + 0.30);
            return col * (atten * ndl);
        }

        float4 fragBody(StudioVaryings i, bool front : SV_IsFrontFace) : SV_Target
        {
            clip(visiblePart(i.part.w, i.look.w));
            half3 n = normalize(i.worldNormal) * (front ? 1.0h : -1.0h);
            float rawRow = front || i.part.w>=24 ? i.part.y : i.part.z;
            float row = remapPigment(rawRow, i.look);
            float3 p = i.fabric.xyz;
            if (i.part.w == 1 && frac(p.z / .05 + atan2(p.x, p.y) * (.9 / 6.2831853)) < .3) row = 9;
            if (i.part.w == 2 && p.z > i.fabric.w) row = 7;
            if (i.part.w == 3) row = facePigment(p, i.look.x, i.look.y);

            float4 pigment = palette(row, 2);
            if(i.part.w>=24) pigment.rgb=hanResidentColour(i.part,p,i.look,pigment.rgb,palette(i.look.x,2).rgb);
            if(i.part.w>=40) pigment.a=(i.part.w==42 || i.part.w==43)?1:0;
            pigment.rgb = hanRegimentalCloth(pigment.rgb, rawRow, i.part.w, p.y, _HanLivery);
            half3 albedo = GammaToLinearSpace(GongbiPigment(pigment.rgb));

            // Optional faction/royal/school robe tint on garment tunic row (row 6) preserving shading luminance!
            if (_HanLivery.a <= 0 && (rawRow == 6 || i.part.w == 41) && _StudioTint.a > 0.01)
            {
                half lum = max(0.28h, dot(albedo, half3(0.299, 0.587, 0.114)) * 1.45h);
                half3 tinted = GammaToLinearSpace(_StudioTint.rgb) * lum;
                albedo = lerp(albedo, tinted, _StudioTint.a);
            }

            // Fine woven cloth / leather / steel micro-grain at close studio distance
            float weave = sin(p.x * 95.0) * sin(p.y * 95.0) * 0.028;
            if ((i.part.w < 24 && i.part.w != 3) || i.part.w >= 40) albedo *= (1.0 + weave);

            half3 viewDir = normalize(UnityWorldSpaceViewDir(i.worldPos));
            half3 keyDir = normalize(_KeyDir.xyz);
            half ndl = saturate(dot(n, keyDir));
            half wrapNdl = saturate(dot(n, keyDir) * 0.65 + 0.35);
            half hemi = n.y * 0.5 + 0.5;

            half3 light = lerp(_GroundColor.rgb, _SkyColor.rgb, hemi) + _KeyColor.rgb * (wrapNdl * 0.86);
            light += EvalPointLight(i.worldPos, n, _LanternA, _LanternColor.rgb * 0.52);
            light += EvalPointLight(i.worldPos, n, _LanternB, _LanternColor.rgb * 0.52);

            // Active speaker / portrait golden spotlight
            float3 sd = _SpeakerSpot.xyz - i.worldPos;
            float sAtten = saturate(1.0 - length(sd) / 3.8);
            sAtten = sAtten * sAtten * _SpeakerSpot.w;
            light += half3(1.18, 0.94, 0.56) * (sAtten * 0.58);

            half3 col = albedo * light;

            // Specular gleam on steel armor, helmets, brass fittings & glossy silk
            half3 halfVec = normalize(keyDir + viewDir);
            half specPow = pigment.a > 0.5 ? 42.0h : 16.0h;
            half specStr = pigment.a > 0.5 ? 0.38h : 0.05h;
            half spec = pow(saturate(dot(n, halfVec)), specPow) * ndl;
            col += _KeyColor.rgb * (spec * specStr);

            // Hero golden rim light separating figure cleanly from dark interior/niche backdrop
            half fresnel = pow(1.0h - saturate(dot(n, viewDir)), 3.2h);
            half rimMask = saturate(n.y * 0.45 + 0.55);
            col += _RimColor.rgb * (fresnel * rimMask * 0.24h);

            // Filmic warm highlight roll-off
            col = col / (1.0 + col * 0.16);
            return float4(col, 1.0);
        }

        float4 fragInk(StudioVaryings i) : SV_Target
        {
            clip(visiblePart(i.part.w, i.look.w));
            float3 rgb = palette(remapPigment(i.part.y, i.look), 1).rgb * 0.36;
            rgb = lerp(rgb, GongbiInkColour, .85 * _GongbiInkLine);
            return float4(GammaToLinearSpace(rgb), 1.0);
        }
        ENDCG

        Pass
        {
            Name "StudioBody"
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertBody
            #pragma fragment fragBody
            ENDCG
        }
        Pass
        {
            Name "StudioInk"
            Cull Front ZWrite Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertInk
            #pragma fragment fragInk
            ENDCG
        }
    }
}
