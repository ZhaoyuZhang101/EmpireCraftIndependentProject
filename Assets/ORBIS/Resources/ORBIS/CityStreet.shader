Shader "ORBIS/CityStreet"
{
    Properties
    {
        [HideInInspector] _FlatSun ("Sun", Vector) = (0,1,0,0)
        [HideInInspector] _FlatDayNight ("Sky", Float) = 0
        [HideInInspector] _FlatNightAdaptation ("Adaptation", Float) = 0
        [HideInInspector] _OrbisNightParams ("Night", Vector) = (0,1,1,1)
        [HideInInspector] _OrbisMoon ("Moon", Vector) = (0,1,0,0)
        [HideInInspector] _OrbisMoonColor ("Moon colour", Vector) = (.90,.94,1,0)
        [HideInInspector] _OrbisNightSkyColor ("Night colour", Vector) = (.04,.055,.08,0)
        [HideInInspector] _OrbisAirglowColor ("Airglow", Vector) = (.014,.020,.028,0)
        [HideInInspector] _FlatCloudShadows ("Clouds", Float) = 1
        [HideInInspector] _SkyReady ("Cache", Float) = 0
        [HideInInspector] _SkyClock ("Clock", Float) = 0
        [HideInInspector] _FlatAtmosphere ("Air", Float) = 0
        [HideInInspector] _SkyTex ("Sky", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            ZTest LEqual
            ZWrite On
            CGPROGRAM
            #pragma target 4.0
            #pragma multi_compile_local __ CITY_PAVING
            #pragma multi_compile_instancing
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatModelLighting.cginc"
            #include "CivilizationDemo/GongbiPigment.cginc"
            #ifdef CITY_PAVING
            #include "CityStreetPaving.cginc"
            #endif
            float4x4 _CityClip;
            float3 _CityRadial;
            float4 _CityShadowGrid;
            float _CityShadowUnit;
            float4 _CityLanterns[8];
            int _CityLightCount;
            float _CityClock;
            sampler2D _CityShadowHeights;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 data : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half4 pigment : COLOR;
                half3 indirect : TEXCOORD0;
                half3 direct : TEXCOORD1;
                float3 city : TEXCOORD2;
                half night : TEXCOORD3;
                float4 paint : TEXCOORD4;
                float3 cast : TEXCOORD5;
                half3 normal : TEXCOORD6;
            };
            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.city = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = mul(_CityClip, float4(o.city, 1));
                float3 n = UnityObjectToWorldNormal(v.normal);
                o.normal = n;
                float4 ray;
                FlatModelLight light = FlatModelLighting(_CityRadial, OrbisFastWeatherUV(_CityRadial), ray);
                float2 receiver = o.city.xz - o.city.y * ray.xz / max(.32,ray.y);
                o.cast = float3((receiver-_CityShadowGrid.xy)*_CityShadowGrid.z+.5,ray.w);
                FlatModelDiffuseParts(light, n.y, dot(n,light.key), o.indirect, o.direct);
                o.night = 1 - FlatDayWeight(_CityRadial);
                o.pigment = v.color;
                o.paint = float4(v.uv,v.data);
                return o;
            }
            // The atlas holds the highest casting point along the local solar ray, in metres.
            // Filter the comparisons themselves. Filtering heights across a roof edge creates
            // phantom casters halfway up the facade.
            half CityShadow(float3 cast, float y)
            {
                if (_CityShadowGrid.z == 0 || cast.z < .005 || any(abs(cast.xy-.5) > .499)) return 0;
                float2 grid = cast.xy * _CityShadowGrid.w - .5;
                float2 q = (floor(grid)+.5) / _CityShadowGrid.w;
                float u = 1/_CityShadowGrid.w;
                float4 h = float4(tex2D(_CityShadowHeights,q).r,
                    tex2D(_CityShadowHeights,q+float2(u,0)).r,
                    tex2D(_CityShadowHeights,q+float2(0,u)).r,
                    tex2D(_CityShadowHeights,q+u).r);
                float bias = .035 + _CityShadowUnit * .77;
                float4 occ = smoothstep(bias, bias*1.95, h-y);
                float2 t = frac(grid);
                return lerp(lerp(occ.x,occ.y,t.x),lerp(occ.z,occ.w,t.x),t.y)*sqrt(saturate(cast.z));
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = i.pigment.rgb;
                #ifndef CITY_PAVING
                if (abs(i.pigment.a - .862745h) < .015h && abs(i.normal.y)<.82h)
                {
                    float along = abs(i.normal.x)>abs(i.normal.z) ? i.city.z : i.city.x;
                    float2 st = float2(along*.86,i.city.y*2.32);
                    float2 width = max(fwidth(st),.001);
                    st.x += .5 * frac(.5*floor(st.y))*2;
                    float2 edge = .5 - abs(frac(st)-.5);
                    float2 mortar = saturate((.044-edge)/width+.5);
                    float variation = frac(dot(floor(st),float2(.383,.678)));
                    albedo *= 1+(1-smoothstep(.46,1.36,max(width.x,width.y)))*
                        ((variation-.5)*.14-max(mortar.x,mortar.y)*.18);
                }
                #endif
                half shadow = CityShadow(i.cast,i.city.y);
                half3 shade = i.indirect * (1 - .28h*shadow) + i.direct * (1 - .95h*shadow);
                half occlusion = lerp(.69h,1.h,smoothstep(.05h,2.6h,i.city.y));
                #ifdef CITY_PAVING
                    albedo = CityPavingAlbedo(i.paint.xy, i.paint.zw, albedo);
                    occlusion = .94h;
                #endif
                half3 pigment = GammaToLinearSpace(GongbiPigment(albedo));
                half3 result = pigment * shade * occlusion;
                [loop] for(int l=0;l<_CityLightCount;l++)
                {
                    float3 toFlame = _CityLanterns[l].xyz-i.city;
                    float fall = saturate(1-dot(toFlame,toFlame)*_CityLanterns[l].w);
                    half face = .28h+.72h*saturate(dot(i.normal,toFlame*rsqrt(.01+dot(toFlame,toFlame))));
                    float flame = .93+.07*sin(_CityClock*9+l*2)+.03*sin(_CityClock*17+l);
                    result += half3(1,.39,.11)*pigment*face*fall*fall*flame*1.56;
                }
                if (abs(i.pigment.a-.62745h)<.01h)
                    result += half3(1,.35,.05)*(.24+.77*i.night)*(.96+.04*sin(_CityClock*11));
                return half4(result,1);
            }
            ENDCG
        }
        // Off-screen orthographic height writer. One channel, no depth target and no
        // per-object colliders or Unity lights. Wind, gates and residents can move every frame.
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            Blend One One
            BlendOp Max
            ColorMask R
            CGPROGRAM
            #pragma target 4.0
            #pragma multi_compile_instancing
            #pragma vertex vertCast
            #pragma fragment fragCast
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatModelLighting.cginc"
            float4 _CityShadowGrid;
            float3 _CityRadial;
            struct CastInput
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct CastPixel { float4 pos : SV_POSITION; float height : TEXCOORD0; };
            CastPixel vertCast(CastInput v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                CastPixel o;
                float3 city = mul(unity_ObjectToWorld,v.vertex).xyz;
                float3 sun = normalize(_FlatSun + float3(0,1e-7,0));
                float3 ray = FlatModelSunShadowRay(FlatGeographicLight(OrbisFastWeatherUV(_CityRadial),sun).xzy,0).xyz;
                float2 at = city.xz - city.y * ray.xz / max(.32,ray.y);
                o.pos = float4((at-_CityShadowGrid.xy)*(_CityShadowGrid.z*2),.5,1);
                #if UNITY_UV_STARTS_AT_TOP
                    o.pos.y = -o.pos.y;
                #endif
                o.height = city.y;
                return o;
            }
            float4 fragCast(CastPixel i) : SV_Target { return max(0,i.height); }
            ENDCG
        }
    }
    Fallback Off
}
