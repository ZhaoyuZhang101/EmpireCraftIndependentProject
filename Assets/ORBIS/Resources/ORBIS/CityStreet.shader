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
        [HideInInspector] _CityRoofSnow ("Seasonal roof snow", Range(0,1)) = 0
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
            #pragma multi_compile_local __ CITY_SOFT_SHADOW
            #pragma target 4.5 CITY_SOFT_SHADOW
            #pragma multi_compile_instancing
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatModelLighting.cginc"
            #include "CivilizationDemo/GongbiPigment.cginc"
            #ifdef CITY_PAVING
            #include "CityStreetPaving.cginc"
            float _CityPixelsPerMetre;
            #endif
            #include "CityStreetLighting.cginc"
            float4 _CityWindowLight;
            // Liquid, surface film, retained depressions, geographic weather time.
            float4 _CityRain;
            #include "CityInteriorRain.cginc"
            #ifndef CITY_PAVING
            #include "CityLandmarkLighting.cginc"
            #include "CityFieldSurface.cginc"
            #endif
            #include "CityStreetWet.cginc"
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 data : TEXCOORD1;
                #ifdef CITY_PAVING
                float4 marks : TEXCOORD2;
                #endif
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
                #ifdef CITY_PAVING
                float4 marks : TEXCOORD7;
                #endif
            };
            Varyings vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                #ifdef CITY_PAVING
                if(v.marks.w < -.5)
                {
                    float radius = length(v.marks.xyz);
                    float screenRadius = min(.21, .78 / max(.1,_CityPixelsPerMetre));
                    v.vertex.xyz += v.marks.xyz * max(0, screenRadius / max(.0001,radius) - 1);
                }
                #endif
                o.city = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = mul(_CityClip, float4(o.city, 1));
                float3 n = UnityObjectToWorldNormal(v.normal);
                o.normal = n;
                float4 ray;
                FlatModelLight light = FlatModelLighting(_CityRadial, OrbisFastWeatherUV(_CityRadial), ray);
                o.cast = CityShadowProjection(o.city,ray);
                half up = n.y, beam = dot(n,light.key);
                #ifndef CITY_PAVING
                if (v.uv.y == -74) FlatClothAngles(light.key.y, dot(n,light.key), up, beam);
                #endif
                FlatModelDiffuseParts(light, up, beam, o.indirect, o.direct);
                o.night = 1 - FlatDayWeight(_CityRadial);
                o.pigment = v.color;
                #ifdef CITY_PAVING
                o.paint = float4(v.uv,v.data);
                o.marks = v.marks;
                #else
                o.paint = 0;
                // A pane shares its key at all four vertices. Local building
                // coordinates remain fixed as the camera moves or crosses LODs.
                if(v.uv.y == -4) o.paint=float4(v.vertex.xyz,-1);
                else if(v.uv.y==-72 && _CityRoofSnow>.001)
                    o.paint=float4(v.vertex.xz,v.uv.x,v.uv.y);
                else if(v.uv.y==-73)
                {
                    // The fibre axis follows each face's pitch in object space.
                    // It cannot slide when the neighbouring district takes focus.
                    float across=dot(v.vertex.xz,float2(-v.normal.z,v.normal.x))*
                        rsqrt(max(.001,dot(v.normal.xz,v.normal.xz)));
                    o.paint=float4(v.vertex.xz,across,v.uv.y);
                }
                else if(v.uv.y>=-148 && v.uv.y<=-146)
                {
                    float baseSpan=min(length(unity_ObjectToWorld._m00_m10_m20),length(unity_ObjectToWorld._m02_m12_m22));
                    o.paint=float4(v.vertex.xz,baseSpan,v.uv.y+144);
                }
                else if (v.uv.y<=-192 && v.uv.y>=-226) o.paint=CityLandmarkData(v.uv);
                else if(v.uv.y <= -256)
                {
                    float2 house = mul(unity_ObjectToWorld,float4(0,0,0,1)).xz;
                    float key = frac(dot(round(house*.25),float2(.56984,.43829))-v.uv.y*.618034);
                    float awake = v.uv.y <= -512 ? _CityWindowLight.y : _CityWindowLight.x;
                    float glow = smoothstep(key-.036,key+.036,awake) * o.night * step(.001,_CityWindowLight.x);
                    glow *= lerp(1.12,.67,v.uv.x) * _CityWindowLight.w;
                    o.paint.rgb = lerp(float3(1,.419,.095),float3(1,.704,.391),_CityWindowLight.z)*glow;
                    if(abs(v.color.a-.909804)<.001)
                        o.paint.rgb+=CityFacadeSky(v.uv,n,light.irradiance,o.city.y,o.night);
                }
                #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = i.pigment.rgb;
                #ifndef CITY_PAVING
                [branch] if(i.paint.w < -71.5)
                    albedo=CityRoofPigment(albedo,i.paint,i.normal.y);
                else if(i.paint.w < -1.5)
                    albedo=CityFieldPigment(albedo,i.city.xz,i.paint);
                else if (abs(i.pigment.a - .862745h) < .015h && abs(i.normal.y)<.82h)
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
                // A cast shadow removes direct sunlight. The sky and the
                // surrounding ground still light a snowy street in shadow.
                half3 lit = i.indirect + i.direct;
                half3 blocked = shadow * (.14h*i.indirect + .92h*i.direct);
                half3 shade = lit - blocked;
                half occlusion = lerp(.69h,1.h,smoothstep(.05h,2.6h,i.city.y));
                #ifdef CITY_PAVING
                    // The bridge has a transparent water receiver below the
                    // deck, carrying only the local sun shadow into the scene.
                    if(i.pigment.a<.01h)
                    {
                        // Match the fraction of incident light removed from
                        // paving when a roof shadow crosses the curb.
                        const half3 weights=half3(.2126h,.7152h,.0722h);
                        half lost=dot(blocked,weights)/max(.001h,dot(lit,weights));
                        return half4(0,0,0,saturate(lost));
                    }
                    albedo = CityPavingAlbedo(i.paint.xy, i.paint.zw, i.marks, albedo, i.city.xz);
                    occlusion = .94h;
                #endif
                half3 pigment = GammaToLinearSpace(GongbiPigment(albedo));
                half3 result = pigment * shade * occlusion;
                result += pigment * CityLanternLight(i.city,i.normal);
                #ifndef CITY_PAVING
                [branch] if(i.paint.w>.5)result=CityLandmarkLight(i.paint,result,pigment,i.night);
                else if(i.paint.w>=0)result += i.paint.rgb;
                // Dedicated coloured diodes. Torches keep their separate amber flicker.
                if (abs(i.pigment.a-.062745h)<.005h)
                    result = GammaToLinearSpace(i.pigment.rgb)*(1.12h+.15h*i.night);
                #endif
                if (abs(i.pigment.a-.62745h)<.01h)
                    result += half3(1,.35,.05)*(.24+.77*i.night)*(.96+.04*sin(_CityClock*11));
                half coverage=1;
                #ifndef CITY_PAVING
                // Keep lanterns and the same solar exposure indoors. Mask the
                // finish before residual wetness or individual rain hits.
                [branch] if(CityUnderRoof(i.city))return half4(result,CITY_DRY_PIXEL);
                #endif
                [branch] if(_CityRain.y>0 || _CityRain.x>0)
                {
                    #ifdef CITY_PAVING
                    float pool=CityPavementRain(result,shade,i.city,i.normal,i.paint,i.marks);
                    // Streets are opaque in this floating point target. Reserve
                    // a small over-one range for the puddle response. The final
                    // composer decodes this before applying street opacity.
                    if(pool>.005)coverage=1.086+pool*.116;
                    #else
                    if(abs(i.pigment.a-.062745h)>.005h && abs(i.pigment.a-.62745h)>.01h)
                        CityModelRain(result,shade,i.city,i.normal,i.paint,i.pigment.rgb);
                    // Encode height only on opaque geometry. A wet patch sees
                    // stationary architecture, lit windows and moving cars.
                    if(i.city.y>.10 && _CityRain.z>.025)
                        coverage=1.002+i.city.y/(i.city.y+4)*.066;
                    #endif
                }
                #ifdef CITY_PAVING
                // Premultiply the packed earth rim into the snow, grass or
                // stone that already lies beneath this parcel. A damp centre
                // keeps the reflection tag used by the street compositor.
                if(i.paint.z>.5 && i.paint.z<1.5 && i.paint.w < -19.5 && i.paint.w > -20.999)
                {
                    half w=smoothstep(0.h,.97h,(half)(-20-i.paint.w));
                    return half4(result*w,w);
                }
                #endif
                return half4(result,coverage);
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
        // Vinyl only. Opaque ribs and hardware belong to the earlier pass.
        // Preserve coverage and the reflection code stored in the street alpha.
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma target 4.0
            #pragma multi_compile_instancing
            #pragma vertex vertVinyl
            #pragma fragment fragVinyl
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatModelLighting.cginc"
            float4x4 _CityClip;
            float3 _CityRadial;
            struct VinylIn
            {
                float4 vertex : POSITION;
                half4 colour : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct VinylOut
            {
                float4 pos : SV_POSITION;
                half4 tint : COLOR;
            };
            VinylOut vertVinyl(VinylIn v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                VinylOut o;
                o.pos=mul(_CityClip,mul(unity_ObjectToWorld,v.vertex));
                float4 ray;
                FlatModelLight sun=FlatModelLighting(_CityRadial,OrbisFastWeatherUV(_CityRadial),ray);
                half3 indirect,direct;
                FlatModelDiffuseParts(sun,1,sun.key.y,indirect,direct);
                o.tint=half4(v.colour.rgb*(indirect+direct),.32h+v.colour.r*.09h);
                return o;
            }
            half4 fragVinyl(VinylOut i) : SV_Target { return i.tint; }
            ENDCG
        }
    }
    Fallback Off
}
