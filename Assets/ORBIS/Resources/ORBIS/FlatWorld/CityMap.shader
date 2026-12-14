Shader "ORBIS/FlatWorld/CityMap"
{
    // The flat street map of a city laid on the terrain (FlatWorld/CityView/CityMapLayer): a far and a near
    // picture, premultiplied alpha, lit by the map's day and night like the cart roads.
    Properties
    {
        [HideInInspector] _MapDepthTest ("Depth comparison", Float) = 4
        _Far ("Far picture", 2D) = "black" {}
        _Near ("Near picture", 2D) = "black" {}
        [HideInInspector] _StreetWindow ("Local streets", 2D) = "black" {}
        [HideInInspector] _StreetRect ("Town UV to window", Vector) = (0,0,0,0)
        _Blend ("Near weight", Range(0,1)) = 0
        [HideInInspector] _ParchmentSceneryWeight ("Visible scenery on printed ground", Float) = 1
        [HideInInspector] _OrbisNightParams ("Night light settings", Vector) = (0,1,1,1)
        [HideInInspector] _OrbisMoon ("Moon direction and brightness", Vector) = (0,1,0,0)
        [HideInInspector] _OrbisMoonColor ("Moon colour and illuminated fraction", Vector) = (.90,.94,1,0)
        [HideInInspector] _OrbisNightSkyColor ("Linear night sky colour", Vector) = (.040,.055,.080,0)
        [HideInInspector] _OrbisAirglowColor ("Linear airglow colour", Vector) = (.014,.020,.028,0)
        [HideInInspector] _FlatCloudShadows ("Cloud shadows enabled", Float) = 1
        [HideInInspector] _SkyReady ("Sky cache ready", Float) = 0
        [HideInInspector] _SkyClock ("Sky time", Float) = 0
        [HideInInspector] _FlatAtmosphere ("Atmosphere enabled", Float) = 0
        [HideInInspector] _FlatSun("Geographic sunlight", Vector) = (0,1,0,0)
        [HideInInspector] _FlatDayNight("Map daylight", Float) = 0
        [HideInInspector] _FlatNightAdaptation("Local dark adaptation", Float) = 0
        [HideInInspector] _SkyTex("Geographic cloud column", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry+7" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZTest [_MapDepthTest]
            ZWrite Off
            Offset -1, -1
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "FlatSurfaceField.cginc"
            #include "LocalProjection.cginc"
            #include "FlatSkyComposite.cginc"
            float4 _CitySheet;
            float3 _CityUp, _CityEast, _CityNorth;
            sampler2D _Far, _Near, _StreetWindow;
            float4 _StreetRect;
            half _Blend, _ParchmentSceneryWeight;
            struct In { float4 vertex : POSITION; float3 radial : NORMAL; float2 uv : TEXCOORD0; };
            struct Out { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 illumination : TEXCOORD1; };
            Out vert(In v)
            {
                Out o;
                if (_CitySheet.w > 0)
                {
                    // Use exactly the same vertices and perspective weights as LocalSurface.
                    // Convert the radial direction back through TownSite's exponential map.
                    float2 xy; float weight;
                    float3 p = ScrollPosition(v.uv, 0, xy, weight);
                    o.pos = UnityObjectToClipPos(float4(p,1)) * weight;
                    v.radial = LocalDirection(xy);
                    float2 tangent = float2(dot(v.radial, _CityEast), dot(v.radial, _CityNorth));
                    float s = length(tangent);
                    float c = dot(v.radial, _CityUp);
                    float scale = (s < .001 && c > 0) ? 1 : atan2(s,c) / max(s,1e-8);
                    o.uv = _CitySheet.xy + tangent * (scale * _CitySheet.z);
                    if (c < 0) o.uv = -2;
                }
                else
                {
                    o.pos = UnityObjectToClipPos(v.vertex);
                    o.uv = v.uv;
                }
                float2 sky = OrbisFastWeatherUV(v.radial);
                half daylight = FlatDayWeight(v.radial);
                o.illumination = FlatDayLight(v.radial, sky) * (1 - .52h * daylight *
                    FlatCloudShadowOpacity(sky, normalize(_FlatSun + float3(0,1e-7,0)), _SkyReady * _FlatCloudShadows));
                #ifdef UNITY_COLORSPACE_GAMMA
                    o.illumination = GammaToLinearSpace(o.illumination);
                #endif
                return o;
            }
            fixed4 frag(Out i) : SV_Target
            {
                clip(.5 - max(abs(i.uv.x-.5),abs(i.uv.y-.5)));
                half4 c = lerp(tex2D(_Far, i.uv), tex2D(_Near, i.uv), _Blend);
                if (_StreetRect.w > 0)
                {
                    float2 local = i.uv * _StreetRect.z + _StreetRect.xy;
                    float2 dist = abs(local - .5);
                    half weight = 1 - smoothstep(.425, .495, max(dist.x,dist.y));
                    c = lerp(c, tex2D(_StreetWindow, local), weight);
                }
                clip(c.a - .004);
                // premultiplied in, premultiplied out; the map camera takes linear radiance even in this gamma project
                half3 base = c.rgb / max(c.a, .004);
                half alpha = c.a * _ParchmentSceneryWeight;
                return fixed4(GammaToLinearSpace(base) * i.illumination * alpha, alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
