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
        [HideInInspector] _TownDistrict("Parcel surface", Float) = 0
        [HideInInspector] _RoadStyle("Engineered surface: 0 historic, 1 asphalt, 2 expressway, 3 railway, 4 light rail", Float) = 0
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
            #include "../CivilizationDemo/TownWatchLighting.cginc"
            float4 _RoadShape;
            half _TownDistrict;
            half _RoadStyle;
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
                float3 world : TEXCOORD3;
            };
            Out vert(In v)
            {
                Out o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.road = v.road;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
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
                // TownDistrict values come from the surveyed street/parcel, shared at every zoom.
                // Civic flagstones and the staggered market setts keep distinct joint scales.
                if (_TownDistrict == 1 || _TownDistrict == 3)
                {
                    bool civic = _TownDistrict == 1;
                    float2 cell = ground * (civic ? float2(2.1,1.3) : float2(3.7,2.9));
                    cell.x += .5 * fmod(abs(floor(cell.y)),2);
                    float2 seams = abs(frac(cell+.5)-.5) / max(fwidth(cell),.025);
                    float joint = 1-smoothstep(.0,1.05,min(seams.x,seams.y));
                    half3 stone = civic ? half3(.69,.67,.60) : half3(.72,.54,.36);
                    base = stone*(.94+.09*Hash(floor(cell)))*(1-.30*joint*detail);
                }
                else if (_TownDistrict == 2) base *= half3(.91,.88,.82);
                else if (_TownDistrict == 4) base = lerp(half3(.41,.365,.32),half3(.64,.57,.47),dry*.52+ruts*.46);
                else if (_TownDistrict == 5) base = lerp(half3(.41,.40,.26),half3(.61,.54,.35),dry);
                else if (_TownDistrict == 6) base = lerp(half3(.44,.46,.43),half3(.61,.60,.53),dry+gravel*.2);
                else if (_TownDistrict == 7)
                {
                    // Three cultivated beds, with ridges running north/south as on the close soil meshes.
                    float across = (along-.5*_RoadShape.x)/_RoadShape.w;
                    float bed = abs(frac(across/1.2381+.5)-.5);
                    float foot = max(fwidth(across),.02);
                    float gap = smoothstep(.29,.39+foot*.05,bed);
                    float ridge = .5+.5*cos(across*32.99);
                    base = lerp(half3(.37,.255,.17),half3(.56,.39,.24),ridge*detail+.17*(1-detail));
                    base = lerp(base,half3(.43,.42,.28),gap);
                    alpha = (1-smoothstep(.88,1+pixel,abs(x)))*(1-smoothstep(1.66,1.81+foot,abs(across)));
                }
                // ---- Engineered modern surfaces (asphalt boulevards, expressways, railways, light rail) ----
                half opaqueRoad = 0;
                if (_RoadStyle > .5)
                {
                    float ax = abs(x);
                    float aa = max(pixel * 1.4, .01);
                    float endFade = smoothstep(0, .30, endDistance);
                    float along2 = ground.y; // along-track distance in half widths
                    float tar = Noise(ground * 9.0) - .5;
                    if (_RoadStyle < 1.5)
                    {
                        // City boulevard: Google-Earth weathered asphalt gray + granite kerbs + paved sidewalks + crisp lane markings
                        half3 asphalt = half3(.34,.35,.37) * (1 + .09 * tar * detail);
                        half3 pave = half3(.69,.68,.65);
                        float2 tile = float2(ax * 6.0, along2 * 3.0);
                        float2 tj = abs(frac(tile) - .5) / max(fwidth(tile), .02);
                        pave *= 1 - .14 * (1 - smoothstep(0, 1.2, min(tj.x, tj.y))) * detail;
                        float sidewalk = smoothstep(.78 - aa, .78 + aa, ax);
                        base = lerp(asphalt, pave, sidewalk);
                        float kerb = 1 - smoothstep(.0, aa * 1.4 + .010, abs(ax - .785));
                        base = lerp(base, half3(.82,.81,.78), kerb * detail);
                        // Subtle double yellow centre line
                        float centre = 1 - smoothstep(.009, .009 + aa, abs(ax - .028));
                        base = lerp(base, half3(.88,.73,.26), centre * detail);
                        // Crisp dashed white lane dividers
                        float dash = step(frac(along2 * .24), .46);
                        float laneLine = (1 - smoothstep(.009, .009 + aa, abs(ax - .41))) * dash;
                        base = lerp(base, half3(.88,.88,.86), laneLine * detail);
                        alpha = (1 - smoothstep(.975 - aa, .975 + aa, ax)) * endFade;
                    }
                    else if (_RoadStyle < 2.5)
                    {
                        // Expressway: weathered dark-slate asphalt, crisp white shoulders & dashed lanes, concrete median barrier
                        half3 asphalt = half3(.28,.29,.31) * (1 + .08 * tar * detail);
                        half3 verge = half3(.44,.48,.42) * (.94 + .12 * Noise(ground * 3.1));
                        base = lerp(asphalt, verge, smoothstep(.91 - aa, .91 + aa, ax));
                        float shoulder = 1 - smoothstep(.009, .009 + aa, abs(ax - .86));
                        base = lerp(base, half3(.90,.90,.88), shoulder * detail);
                        float dash = step(frac(along2 * .18), .42);
                        float lanes = max(1 - smoothstep(.009, .009 + aa, abs(ax - .33)), 1 - smoothstep(.009, .009 + aa, abs(ax - .59))) * dash;
                        base = lerp(base, half3(.88,.88,.86), lanes * detail);
                        float median = 1 - smoothstep(.050 - aa, .050 + aa, ax);
                        base = lerp(base, half3(.64,.65,.63), median);
                        float medianEdge = 1 - smoothstep(.007, .007 + aa, abs(ax - .065));
                        base = lerp(base, half3(.88,.75,.24), medianEdge * detail);
                        alpha = (1 - smoothstep(.985 - aa, .985 + aa, ax)) * endFade;
                    }
                    else if (_RoadStyle < 3.5)
                    {
                        // Double-track mainline railway: ballast bed, concrete sleepers, steel rails
                        half3 ballast = half3(.47,.45,.42) * (.86 + .28 * Noise(ground * 22.0));
                        base = ballast;
                        float trackX = abs(ax - .48);
                        float sleeper = step(frac(along2 * 1.9), .36) * (1 - smoothstep(.30 - aa, .30 + aa, trackX));
                        base = lerp(base, half3(.63,.61,.57), sleeper * detail);
                        float railCore = 1 - smoothstep(.022, .022 + aa, abs(trackX - .19));
                        float railShade = 1 - smoothstep(.04, .04 + aa, abs(trackX - .19));
                        base = lerp(base, half3(.28,.24,.21), railShade * .8);
                        base = lerp(base, half3(.80,.82,.86), railCore);
                        float edge = smoothstep(.92 - aa, .92 + aa, ax);
                        base = lerp(base, half3(.40,.47,.32), edge);
                        alpha = (1 - smoothstep(.99 - aa, .99 + aa, ax)) * endFade;
                    }
                    else
                    {
                        // Light-rail / tram: green grass trackbed in a concrete slab with embedded rails
                        half3 slab = half3(.62,.62,.60) * (.94 + .1 * tar);
                        half3 grass = half3(.36,.53,.30) * (.86 + .26 * Noise(ground * 7.0));
                        base = lerp(grass, slab, smoothstep(.68 - aa, .68 + aa, ax));
                        float sleeper = step(frac(along2 * 1.6), .30) * (1 - smoothstep(.55 - aa, .55 + aa, ax));
                        base = lerp(base, half3(.55,.55,.53), sleeper * detail * .7);
                        float railCore = 1 - smoothstep(.026, .026 + aa, abs(ax - .32));
                        base = lerp(base, half3(.30,.27,.25), (1 - smoothstep(.05, .05 + aa, abs(ax - .32))) * .8);
                        base = lerp(base, half3(.82,.84,.88), railCore);
                        float kerb = 1 - smoothstep(.012, .012 + aa, abs(ax - .70));
                        base = lerp(base, half3(.92,.86,.30), kerb * detail);
                        alpha = (1 - smoothstep(.96 - aa, .96 + aa, ax)) * endFade;
                    }
                    opaqueRoad = 1;
                }
                // The ORBIS native camera consumes linear scene radiance even in its Gamma project.
                half3 light = i.illumination;
                UNITY_BRANCH if (_TownWatchLightA.w > 0)
                {
                    float3 normal = normalize(cross(ddx(i.world), ddy(i.world)));
                    normal *= dot(normal, UnityWorldSpaceViewDir(i.world)) < 0 ? -1 : 1;
                    // Road ribbon already receives albedo-multiplied ground light pools from TownNightGlow,
                    // so keep direct vertex-normal TownWatchDiffuse gentle here to avoid double-bright road stripes!
                    light += TownWatchDiffuse(i.world, normal) * 0.20h;
                }
                half3 radiance = GammaToLinearSpace(base) * light;
                return fixed4(radiance, alpha * lerp(lerp(.83h, .89h, i.daylight), .985h, opaqueRoad));
            }
            ENDCG
        }
    }
    Fallback Off
}
