Shader "ORBIS/FlatWorld/PhysicalGrass"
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
        [HideInInspector] _SkyTex ("Geographic cloud column", 2D) = "black" {}
        [HideInInspector] _GrassClock ("Wind time in seconds", Float) = 0
        [HideInInspector] _GrassContact ("Project onto ground", Float) = 0
        [HideInInspector] _GrassZWrite ("Write depth", Float) = 1
        [PerRendererData] _GrassLife ("Growth, snow, moisture and variation", Vector) = (1,0,.5,.5)
        [PerRendererData] _GrassGeo ("Longitude, latitude, yaw and zoom visibility", Vector) = (0,0,0,1)
        [PerRendererData] _GrassFlow ("Local wind", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry+13" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Name "GRASS"
            Cull Off
            ZTest LEqual
            ZWrite [_GrassZWrite]
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling maxcount:256
            #include "UnityCG.cginc"
            #include "FlatModelLighting.cginc"

            UNITY_INSTANCING_BUFFER_START(Grass)
                UNITY_DEFINE_INSTANCED_PROP(float4, _GrassLife)
                UNITY_DEFINE_INSTANCED_PROP(float4, _GrassGeo)
                UNITY_DEFINE_INSTANCED_PROP(float4, _GrassFlow)
            UNITY_INSTANCING_BUFFER_END(Grass)
            float _GrassClock, _GrassContact;

            struct GrassVertex
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                half4 colour : COLOR;
                float4 margins : TEXCOORD0; // Left/right edge distances, inverse blade height, blade phase.
                float3 wing : TEXCOORD1;    // Offset from the folded midrib to this edge in metres.
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct GrassFragment
            {
                float4 pos : SV_POSITION;
                float2 margins : TEXCOORD0;
                half4 colour : COLOR;
            };

            // Depth precision is coarser than the millimetre contact
            // offset at some zoom levels. Bias only projected shadows by
            // a few depth-buffer steps. Solid geometry keeps its depth.
            float4 GrassContactDepth(float4 pos)
            {
                float bias = 0.00000048 * pos.w * _GrassContact;
                #if defined(UNITY_REVERSED_Z)
                    pos.z += bias;
                #else
                    pos.z -= bias;
                #endif
                return pos;
            }

            GrassFragment vert(GrassVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float4 life = UNITY_ACCESS_INSTANCED_PROP(Grass, _GrassLife);
                float4 geo = UNITY_ACCESS_INSTANCED_PROP(Grass, _GrassGeo);
                float2 flow = UNITY_ACCESS_INSTANCED_PROP(Grass, _GrassFlow).xy;
                float2 uv = geo.xy * float2(.159154943, .318309886) + .5;
                float3 radial = FlatRadial(uv);
                float2 heading;
                sincos(geo.z, heading.x, heading.y);
                float3x3 frame = FlatModelObjectFrame(radial, uv, heading);

                // Negative inverse height denotes a rigid, faceted stone.
                // Bypass all vegetation growth, wind and ribbon expansion.
                UNITY_BRANCH if (v.margins.z < 0)
                {
                    GrassFragment rock;
                    float3 q=v.vertex.xyz;
                    if (_GrassContact>.5)
                    {
                        float4 cast=FlatModelSunShadow(radial,uv);
                        float3 sun=mul(cast.xyz,frame);
                        half lit=cast.w*smoothstep(.01,.19,sun.y);
                        q.xz-=sun.xz*max(0,q.y)/max(.32,sun.y)*saturate(lit*5);
                        q.y=.012;
                        rock.colour=half4(0,0,0,geo.w*(.035h+.133h*lit));
                    }
                    else
                    {
                        FlatModelLight sun=FlatModelLighting(radial,uv);
                        half3 indirect,direct;
                        half up=dot(v.normal,frame[1]);
                        FlatModelDiffuseParts(sun,up,dot(v.normal,mul(sun.key,frame)),indirect,direct);
                        half3 pigment=lerp(half3(.39,.414,.433),half3(.67,.56,.435),life.w);
                        pigment*=v.colour.r*lerp(.90h,1.0h,smoothstep(-.02,.15,q.y));
                        pigment*=lerp(1.0h,.79h,saturate(life.z));
                        pigment=lerp(pigment,half3(.826,.847,.846),life.y*smoothstep(.25,.89,up));
                        rock.colour=half4(GammaToLinearSpace(pigment)*(indirect+direct),geo.w);
                    }
                    rock.pos=GrassContactDepth(UnityObjectToClipPos(float4(q,1)));
                    rock.margins=1;
                    return rock;
                }

                // At the coarsest admitted level, contract the tuft about its geographic
                // root as it arrives. No screen-facing card or projected grass texture is used.
                float3 p = v.vertex.xyz;
                float growth = lerp(.62, 1, geo.w);
                p *= growth;
                float t = saturate(v.vertex.y * v.margins.z);
                float standing = lerp(.65, 1, life.x) * lerp(1, .58, life.y);
                float windSq = min(dot(flow,flow), 3.43);
                float gustRate = lerp(1.55, 2.85, saturate(windSq * .44));
                float region = dot(radial, float3(11,7,13));
                float gust = sin(_GrassClock * gustRate - region + .90 * life.w);
                float flutter = sin(_GrassClock * (gustRate + 1.18) + .64 * region + v.margins.w + 1.75 * life.w);
                float2 bend = (flow * (.21 + .13 * gust + .027 * flutter) + float2(-flow.y,flow.x) * (.041 * flutter)) * standing;
                float sag = windSq * .037;
                p.xz += bend * (p.y * t);
                p.y *= standing * (1 - sag * t * t);

                GrassFragment o;
                UNITY_BRANCH if (_GrassContact > .5)
                {
                    float4 cast = FlatModelSunShadow(radial, uv);
                    float3 key = mul(cast.xyz, frame);
                    float sunlight = cast.w * smoothstep(.01, .18, key.y);
                    p.xz -= key.xz * (p.y / max(.46, key.y)) * saturate(sunlight * 5);
                    p.y = .009;
                    // Diffuse contact is confined to the foot. Only direct light casts a long shadow.
                    o.colour = half4(0, 0, 0, geo.w * (.048 * (1 - t) + .22 * sunlight));
                }
                else
                {
                    float3 normal = v.normal;
                    normal.y = (normal.y - dot(normal.xz, 2 * t * bend)) / max(.25, standing * (1 - 3 * sag * t * t));
                    normal = normalize(normal);
                    FlatModelLight light = FlatModelLighting(radial, uv);
                    half facing = dot(normal, mul(light.key, frame));
                    half up = dot(normal, frame[1]);
                    half3 indirect, direct;
                    FlatModelDiffuseParts(light, up, facing, indirect, direct);
                    half leaf = 1 - v.colour.a;
                    half3 pigment = v.colour.rgb;
                    // Flowers appear on only a fraction of adult, snow-free
                    // tussocks. The seed stalk stays green outside bloom.
                    if(abs(v.colour.a-.5h)<.04h)
                    {
                        half bloom=smoothstep(.78h,.94h,life.w)*smoothstep(.48h,.80h,life.x)*(1-life.y);
                        pigment=lerp(half3(.48h,.553h,.286h),pigment,bloom);
                    }
                    pigment += leaf * (life.z - .5h) * half3(-.048h, .016h, .024h);
                    pigment = lerp(pigment, half3(.49h,.425h,.29h) * (.84h + .22h * t), leaf * (1 - life.x) * .82h);
                    pigment *= 1 + (life.w - .5h) * half3(.13h,.073h,-.055h);
                    half snow = life.y * (.19h + .61h * saturate(up)) * lerp(.54h,1,t);
                    pigment = lerp(pigment, half3(.79h,.83h,.78h), snow);
                    half transmission = .18h * leaf * (1 - life.y) * light.direct * saturate(-facing);
                    half3 illumination = indirect + direct + light.irradiance * transmission * half3(1,.99h,.77h);
                    o.colour = half4(GammaToLinearSpace(saturate(pigment)) * illumination, geo.w);
                }

                o.pos = GrassContactDepth(UnityObjectToClipPos(float4(p,1)));
                o.margins = v.margins.xy;
                // Extend the existing two wings by up to a pixel so thin leaves still reach
                // neighbouring pixel centres at 1x MSAA. Keep the true physical edges at distance zero.
                float4 delta = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, float4(v.wing*growth,0)));
                float2 span = (delta.xy - o.pos.xy * (delta.w / max(1e-5,o.pos.w)))
                            * (.5 * _ScreenParams.xy / max(1e-5,o.pos.w - delta.w));
                float extra = min(2, .73 / max(.001, length(span)));
                o.pos.xy += span * extra * (2 * o.pos.w / _ScreenParams.xy);
                o.margins += .5 * extra * (v.margins.x - v.margins.y) * float2(1,-1);
                return o;
            }

            half4 frag(GrassFragment i) : SV_Target
            {
                float2 footprint = max(fwidth(i.margins), 1e-6);
                float2 inside = saturate(i.margins / footprint + .5);
                float coverage = saturate(inside.x + inside.y - 1);
                float widthPx = (i.margins.x + i.margins.y) / (.5 * (footprint.x + footprint.y));
                half alpha = i.colour.a * coverage * smoothstep(.20, 1.10, widthPx);
                clip(alpha - .003h);
                return half4(i.colour.rgb, alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
