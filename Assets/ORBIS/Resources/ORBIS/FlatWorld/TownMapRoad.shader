Shader "ORBIS/FlatWorld/TownMapRoad"
{
    Properties
    {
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
        [HideInInspector] _RoadShape("Length and half widths in tiles", Vector) = (1,.019,.019,.019)
    }
    SubShader
    {
        Tags { "Queue"="Geometry+8" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZTest LEqual
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "FlatSurfaceField.cginc"
            #include "FlatSkyComposite.cginc"
            float4 _RoadShape;
            struct In
            {
                float4 vertex : POSITION;
                float3 radial : NORMAL;
                float2 road : TEXCOORD0;
            };
            struct Out
            {
                float4 pos : SV_POSITION;
                float2 road : TEXCOORD0;
                half daylight : TEXCOORD1;
                half3 illumination : TEXCOORD2;
            };
            Out vert(In v)
            {
                Out o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.road = v.road;
                float2 uv = OrbisFastWeatherUV(v.radial);
                o.daylight = FlatDayWeight(v.radial);
                o.illumination = FlatDayLight(v.radial,uv) * (1-.52h*o.daylight*
                    FlatCloudShadowOpacity(uv,normalize(_FlatSun+float3(0,1e-7,0)),_SkyReady*_FlatCloudShadows));
                #ifdef UNITY_COLORSPACE_GAMMA
                    o.illumination = GammaToLinearSpace(o.illumination);
                #endif
                return o;
            }
            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * .1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float Noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f*f*(3.0-2.0*f);
                return lerp(lerp(Hash(cell), Hash(cell+float2(1,0)), f.x),
                            lerp(Hash(cell+float2(0,1)), Hash(cell+1.0), f.x), f.y);
            }
            fixed4 frag(Out i) : SV_Target
            {
                float x = i.road.x, along = i.road.y;
                float pixel = max(fwidth(x), .002);
                float detail = 1 - smoothstep(.12, .82, pixel);
                // Both axes are in road half widths. This keeps pebbles round when zoomed
                // into a narrow village path as well as on a longer cart road.
                float2 ground = float2(x, along / max(.0001, _RoadShape.w));
                float endDistance = min(along / _RoadShape.y, (_RoadShape.x - along) / _RoadShape.z);
                float cap = 1 - saturate(endDistance / 1.45);
                float radial = length(float2(x, cap));
                float shoulderNoise = (Noise(ground*2.4) - .5) * .17 * detail;
                float alpha = 1 - smoothstep(.43 + shoulderNoise - pixel*.18, .99 + shoulderNoise + pixel*.20, radial);
                alpha *= smoothstep(0, .70, endDistance);
                float drift = (Noise(float2(ground.y*.56, x > 0 ? 1.3 : 6.1)) - .5) * .10;
                float lane = abs(abs(x) - .39 - drift);
                float ruts = (1 - smoothstep(.055, .22 + pixel*.18, lane)) * smoothstep(.32, 2.4, endDistance);
                float dry = Noise(ground * .85 + float2(6.2, .5));
                half3 soil = lerp(half3(.53,.445,.325), half3(.65,.545,.395), dry);
                half3 base = lerp(soil, half3(.72,.625,.465), ruts * lerp(.30,.76,detail));
                float grain = Noise(ground * 11.6) - .5;
                float gravel = smoothstep(.76,.94,Noise(ground * 18.3 + 2.1));
                base = base * (1 + .16 * grain * detail) + half3(.077,.069,.051) * gravel * detail;
                // The ORBIS native camera consumes linear scene radiance even in its Gamma project.
                half3 radiance = GammaToLinearSpace(base) * i.illumination;
                return fixed4(radiance, alpha * lerp(.83h, .89h, i.daylight));
            }
            ENDCG
        }
    }
    Fallback Off
}
