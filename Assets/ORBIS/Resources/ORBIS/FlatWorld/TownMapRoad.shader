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
        [HideInInspector] _RoadHasCrossings("Surveyed bridge spans", Float) = 0
        [HideInInspector] _RoadShape("Length and half widths in tiles", Vector) = (1,.019,.019,.019)
        [HideInInspector] _SurveyInk("Roadworks front, map opacity, pixels per cell, enabled", Vector) = (0,0,0,0)
        [HideInInspector] _MapHalfPixel("Minimum regional road half-width in pixels", Float) = 0
        [HideInInspector] _StreetDepthBias("Street depth separation in view space", Float) = 0
        [HideInInspector] _CityStreetBlend ("Street surface", Range(0,1)) = 0
        [HideInInspector] _CityStreetEnds ("Street weights at both ends and transition in tiles", Vector) = (0,0,0,0)
        [HideInInspector] _CityRoadInk ("Printed road", Float) = 0
        [HideInInspector] _MarketInk ("Market widths and taper", Vector) = (0,0,0,0)
        [HideInInspector] _MarketClass ("Market grading", Vector) = (0,0,0,0)
        [HideInInspector] _MarketFill ("Market arterial fill", Vector) = (0,0,0,0)
        [HideInInspector] _MarketRim ("Market arterial rim", Vector) = (0,0,0,0)
        [HideInInspector] _PassengerTunnel ("Subsurface alignment repeats", Float) = 0
        [HideInInspector] _CityRoadBody ("Street fill", Vector) = (1,1,1,1)
        [HideInInspector] _CityRoadRim ("Street rim", Vector) = (.76,.75,.71,1)
        [HideInInspector] _TownDistrict("Parcel surface", Float) = 0
        [HideInInspector] _RoadStyle("Engineered surface: 0 historic, 1 asphalt, 2 expressway, 3 railway, 4 light rail, 5 urban collector", Float) = 0
        [HideInInspector] _EmpireRoadGrades("Open grade, target grade, work front in tiles, enabled", Vector) = (0,0,0,0)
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
            float4 _RoadShape, _CityStreetEnds, _SurveyInk;
            float _RoadHasCrossings;
            float _MapHalfPixel, _StreetDepthBias;
            half _CityRoadInk, _CityStreetBlend, _PassengerTunnel;
            half4 _CityRoadBody, _CityRoadRim;
            float4 _MarketInk;
            half4 _MarketClass, _MarketFill, _MarketRim;
            half _TownDistrict;
            half _RoadStyle;
            float4 _EmpireRoadGrades;
            struct In
            {
                float4 vertex : POSITION;
                float3 radial : NORMAL;
                float2 road : TEXCOORD0;
                float3 centre : TEXCOORD1;
                float2 deck : TEXCOORD2;
            };
            struct Out
            {
                float4 pos : SV_POSITION;
                float4 road : TEXCOORD0;
                half daylight : TEXCOORD1;
                half3 illumination : TEXCOORD2;
                float3 world : TEXCOORD3;
                float2 deck : TEXCOORD4;
            };
            Out vert(In v)
            {
                Out o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // Street paving and terrain use different triangles. Pull only
                // the orthographic depth toward the camera, never the silhouette.
                // The projection coefficient includes the platform's Z direction.
                o.pos.z += UNITY_MATRIX_P._m22 * _StreetDepthBias;
                // A paid farm branch is one surveyed strip. Only its ink
                // contracts on the atlas. Return to the full dry shoulders
                // as the camera enters the street. Both ends use real metres.
                float widthScale=1;
                float minHalfPixel=_MapHalfPixel;
                float2 distanceToEnds=float2(v.road.y,_RoadShape.x-v.road.y);
                float streetBlend=_CityStreetBlend;
                // Local street beds can arrive on different frames. A negative
                // end has no matching sheet and follows the regional scale.
                // For short aprons the two smooth ramps meet without overlap
                // beyond unity. Keep the bridge deck and rail treatment intact.
                UNITY_BRANCH if (_CityStreetEnds.z>0 && _RoadHasCrossings<.5 && _CityRoadInk>.5h)
                {
                    float2 intoSheet=(1-smoothstep(0,_CityStreetEnds.z,distanceToEnds))*step(0,_CityStreetEnds.xy);
                    streetBlend=saturate(streetBlend+dot(intoSheet,_CityStreetEnds.xy-streetBlend));
                }
                o.road=float4(v.road,0,streetBlend);
                UNITY_BRANCH if (_MarketInk.w>0 && _CityRoadInk>.5h)
                {
                    // The collector's minimum chart stroke otherwise masks
                    // the whole taper to a one-pixel village lane. Let the
                    // same transition govern its width, colour and casing.
                    float2 laneEnds=saturate(float2(-_MarketClass.w,_MarketClass.w));
                    float2 taper=min(.48*_RoadShape.x,_MarketInk.w*(1+laneEnds));
                    float2 proximity=1-smoothstep(0,taper,distanceToEnds);
                    minHalfPixel=lerp(_MapHalfPixel,min(.67,_MapHalfPixel),dot(laneEnds,proximity));
                    float2 section=1-smoothstep(0,max(.0001,min(.38,_RoadShape.x*.45)),distanceToEnds);
                    float paved=_RoadShape.w+dot(section,_RoadShape.yz-_RoadShape.ww);
                    float ink=_MarketInk.z+dot(proximity,_MarketInk.xy-_MarketInk.zz);
                    widthScale=lerp(saturate(ink/max(.0001,paved)),1,streetBlend);
                    o.road.z=_MarketClass.z+dot(proximity,_MarketClass.xy-_MarketClass.zz);
                }
                // Preserve the surveyed centreline when the two wheel tracks merge into a
                // single distant stroke. Urban paving and rail meshes retain their own width.
                if (_MapHalfPixel > 0 && v.road.x != 0 && o.pos.w > 0)
                {
                    float4 centre = UnityObjectToClipPos(float4(v.centre, 1));
                    if (centre.w > 0)
                    {
                        float2 offset = o.pos.xy / o.pos.w - centre.xy / centre.w;
                        float halfPixels = length(offset * _ScreenParams.xy * .5);
                        // The underground guide is a paper symbol, even
                        // where the surveyed bed is less than a pixel wide.
                        float ratio = minHalfPixel / max(.001, halfPixels);
                        float extra = (_PassengerTunnel > .5h ? min(ratio,48) : clamp(ratio,widthScale,4)) - 1;
                        o.pos.xy += offset * (extra * o.pos.w);
                    }
                }
                o.deck = _RoadHasCrossings > .5 ? v.deck : float2(0,0);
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
                // Signed distances (in local road half-widths). On a dry road
                // the channel is unset and the two distances sum to zero.
                float2 banks = i.deck / max(.0001, _RoadShape.w);
                float nearSeat = min(banks.x,banks.y);
                float span = banks.x+banks.y;
                float alongPixel = clamp(fwidth(along)/max(.0001,_RoadShape.w),.015,1.6);
                float deckMask = step(.002,span)*smoothstep(-.55*alongPixel,.55*alongPixel,nearSeat);
                // Same ink and daylight as CityMap. No cart ruts, end fade or
                // secondary line across the centre of an adjoining city street.
                UNITY_BRANCH if (_CityRoadInk > .5h)
                {
                    float edge = abs(x);
                    float aa = clamp(.52 * pixel, .006, .46);
                    // Only a funded and surveyed project may show the ink
                    // beyond the crew. A chart stroke, never a finished deck.
                    // Keep both pitches anchored to geographic chainage.
                    UNITY_BRANCH if (_SurveyInk.w>.5 && along>_SurveyInk.x)
                    {
                        float pf=max(.00001,fwidth(along));
                        float2 phase=along*float2(16,48);
                        float2 fade=clamp(pf*float2(9,26),.01,.23);
                        float2 marks=1-smoothstep(.26-fade,.26+fade,abs(frac(phase)-.5));
                        float mark=lerp(marks.x,marks.y,smoothstep(240,520,_SurveyInk.z));
                        mark=lerp(mark,.55,smoothstep(.016,.038,pf));
                        float opacity=(1-smoothstep(.66-aa,.71+aa,edge))*mark*.71*_SurveyInk.y;
                        return fixed4(GammaToLinearSpace(half3(.99,.846,.598))*i.illumination,opacity);
                    }
                    float rim = smoothstep(.81 - aa, .81 + aa, edge);
                    half3 colour = lerp(_CityRoadBody.rgb, _CityRoadRim.rgb, rim);
                    colour=lerp(colour,lerp(_MarketFill.rgb,_MarketRim.rgb,rim),i.road.z);
                    // Main-line railway ink. Keep the dash anchored in surveyed
                    // distance so panning and zooming cannot crawl along a track.
                    UNITY_BRANCH if (_RoadStyle == 3)
                    {
                        UNITY_BRANCH if (_PassengerTunnel > .5h)
                        {
                            // Use a whole number of marks per covered run.
                            // Only the antialiasing and round caps use local
                            // screen derivatives; the phase follows chainage.
                            float u = along * _PassengerTunnel / max(.00001,_RoadShape.x);
                            float pitch = rcp(max(.01,length(float2(ddx(u),ddy(u)))));
                            float phase = abs(frac(u+.5)-.5);
                            // Allow for both antialiased caps, especially
                            // on a dark background at the tightest spacing.
                            float end = max(0,(phase-.19)*pitch+1.16);
                            float d = length(float2(x*_MapHalfPixel,end));
                            // A wider half-mark at each portal meets the
                            // open rail. Leave real gaps right through the rim.
                            float mouth = 1-smoothstep(.65,1.85,min(u,_PassengerTunnel-u)*pitch);
                            d -= .55*mouth;
                            float core = 1-smoothstep(.39,1.41,d);
                            float rimInk = 1-smoothstep(1.06,2.06,d);
                            half3 steel = lerp(half3(.34,.59,.78),half3(.105,.265,.425),i.daylight);
                            half3 ink = lerp(half3(.9,.95,.99),steel,core);
                            float coverage = .97*core + .68*(rimInk-core);
                            coverage *= 1-smoothstep(.82,.995,_CityStreetBlend);
                            return fixed4(GammaToLinearSpace(ink)*max(i.illumination,.81h),coverage);
                        }
                        float dash = along / max(.001, _RoadShape.w * 6.2);
                        float filter = clamp(.54 * fwidth(dash), .004, .24);
                        float paper = 1-smoothstep(.236-filter, .236+filter, abs(frac(dash)-.5));
                        paper = lerp(paper, .47, smoothstep(.28,.72,fwidth(dash)));
                        float fill = 1-smoothstep(.62-aa,.62+aa,edge);
                        colour = lerp(half3(.32,.355,.393),half3(.946,.943,.924),paper*fill);
                    }
                    // The short connector sits outside both paved sheets. Fade
                    // from ink into their stone/asphalt palette at street scale.
                    UNITY_BRANCH if (_CityStreetBlend > 0 || _CityStreetEnds.x > 0 || _CityStreetEnds.y > 0)
                    {
                        half3 paving = _RoadStyle < .5h ? half3(.68,.59,.48) :
                            _RoadStyle > 4.5h ? half3(.56,.51,.46) : half3(.43,.43,.41);
                        if (_RoadStyle == 3)
                        {
                            float sleeper = along / max(.0001,_RoadShape.w*.398);
                            float footprint = max(.002,fwidth(sleeper));
                            float fil = min(.23,footprint*.53);
                            float timber = 1-smoothstep(.181-fil,.181+fil,abs(frac(sleeper)-.5));
                            timber = lerp(timber,.36,smoothstep(.28,.64,footprint));
                            float sleeperEnd = 1-smoothstep(.78-aa,.78+aa,edge);
                            paving = lerp(half3(.53,.51,.478),half3(.321,.273,.227),timber*sleeperEnd);
                            float gauge = abs(edge-.429);
                            float shadow = 1-smoothstep(.041,.056+pixel,gauge);
                            float steel = (1-smoothstep(.017,.033+pixel*.58,gauge))*
                                (1-smoothstep(.13,.48,pixel));
                            paving = lerp(lerp(paving,half3(.18,.194,.21),shadow*.87),half3(.813,.833,.85),steel);
                        }
                        else if (_RoadStyle == 4)
                            paving = lerp(half3(.46,.44,.40),half3(.76,.76,.75),
                                1-smoothstep(.025,.025+pixel,abs(edge-.32)));
                        float grain = Noise(float2(x,along/max(.0001,_RoadShape.w))*4) - .5;
                        paving *= 1 + .08h*grain*(1-smoothstep(.09,.35,pixel));
                        paving = lerp(paving,half3(.73,.70,.65),rim);
                        colour = lerp(colour,paving,i.road.w);
                    }
                    // Keep the route colour through the crossing. Two dark
                    // parapets, pale kerbs, splayed wing walls and discreet
                    // joints distinguish the bridge across map and street zoom.
                    float flare = 1-smoothstep(0,1.05,nearSeat);
                    float outside = smoothstep(.78-.13*flare-aa,.78-.13*flare+aa,edge);
                    float inside = smoothstep(.65-.13*flare-aa,.65-.13*flare+aa,edge);
                    float joint = (1-smoothstep(.055,.075+alongPixel,abs(nearSeat-.23)))
                        * (1-smoothstep(.21,.86,alongPixel));
                    half3 deck = lerp(colour,half3(.92,.92,.88),inside);
                    deck = lerp(deck,half3(.265,.31,.345),outside);
                    deck *= 1-.17*joint;
                    colour = lerp(colour,deck,deckMask);
                    return fixed4(GammaToLinearSpace(colour) * i.illumination, 1 - smoothstep(.98 - aa, 1.0 + aa, edge));
                }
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
                float ruts = (1 - smoothstep(.055, .22 + pixel*.18, lane)) * smoothstep(.32, 2.4, endDistance) * detail;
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
                // ---- Engineered modern surfaces (Google-Earth-accurate 4-tier hierarchy + wide sidewalks & crosswalks) ----
                half opaqueRoad = 0;
                half roadStyle = _RoadStyle;
                if (_EmpireRoadGrades.w > .5)
                {
                    // One strip stays open during upgrades. The new paving follows the
                    // same work front as the workers and only replaces the finished prefix.
                    float grade = _EmpireRoadGrades.y > 0 && along < _EmpireRoadGrades.z ? _EmpireRoadGrades.y : _EmpireRoadGrades.x;
                    roadStyle = grade > 4.5 ? 1 : 0;
                    if (grade > 1.5 && grade < 3.5)
                    {
                        bool trunk = grade > 2.5;
                        float2 slab = ground * (trunk ? float2(3.2,1.35) : float2(2.1,1.8));
                        slab.x += .5 * fmod(abs(floor(slab.y)), 2);
                        float2 seam = abs(frac(slab + .5) - .5) / max(fwidth(slab), .025);
                        float joint = 1 - smoothstep(0, 1.05, min(seam.x, seam.y));
                        half3 stone = trunk ? half3(.64,.62,.56) : half3(.57,.53,.46);
                        base = stone * (.94 + .10 * Hash(floor(slab))) * (1 - .28 * joint * detail);
                        opaqueRoad = .8;
                    }
                    else if (grade > 3.5 && grade < 4.5)
                    {
                        base = half3(.48,.46,.42) * (.91 + .22 * dry + .20 * grain * detail);
                        opaqueRoad = .9;
                    }
                }
                if (roadStyle > .5)
                {
                    float ax = abs(x);
                    float aa = max(pixel * 1.4, .01);
                    float endFade = smoothstep(0, .28, endDistance);
                    float along2 = ground.y; // along-track distance in half widths
                    float tar = Noise(ground * 9.0) - .5;
                    // Real Google Earth satellite optics: painted lane stripes & crosswalks resolve ONLY at close-up
                    // street zoom (< ~1 km), NEVER glowing yellow from 15-45 km satellite altitude!
                    float laneDetail = 1 - smoothstep(.022, .078, pixel);
                    if (roadStyle < 1.5)
                    {
                        // Primary Urban Boulevard (主干道): weathered charcoal asphalt + wide pale concrete sidewalks (|x| >= 0.72)
                        half3 asphalt = half3(.35,.36,.38) * (1 + .08 * tar * detail);
                        half3 pave = half3(.72,.71,.68) * (.96 + .06 * Noise(ground * 4.5));
                        float2 tile = float2(ax * 6.5, along2 * 3.2);
                        float2 tj = abs(frac(tile) - .5) / max(fwidth(tile), .02);
                        pave *= 1 - .13 * (1 - smoothstep(0, 1.2, min(tj.x, tj.y))) * detail;
                        float sidewalk = smoothstep(.72 - aa, .72 + aa, ax);
                        float gutter = (1 - smoothstep(.0, .030 + aa, abs(ax - .702))) * (1 - sidewalk);
                        asphalt *= 1 - .18 * gutter * detail;
                        base = lerp(asphalt, pave, sidewalk);
                        float kerb = 1 - smoothstep(.0, aa * 1.3 + .011, abs(ax - .724));
                        base = lerp(base, half3(.83,.82,.79), kerb * max(detail, .35));
                        // Hold lane paint back from intersections so dedicated Intersection Decks stay crisp & clean
                        float clearMark = smoothstep(.85, 1.25, endDistance);
                        float centre = (1 - smoothstep(.008, .008 + aa, abs(ax - .024))) * clearMark;
                        base = lerp(base, half3(.82,.68,.28), centre * laneDetail * .88);
                        float dash = step(frac(along2 * .24), .44);
                        float laneLine = (1 - smoothstep(.008, .008 + aa, abs(ax - .37))) * dash * clearMark;
                        base = lerp(base, half3(.86,.86,.84), laneLine * laneDetail * .85);
                        alpha = (1 - smoothstep(.982 - aa, .982 + aa, ax)) * endFade;
                    }
                    else if (roadStyle < 2.5)
                    {
                        // Urban Ring & Intercity Expressway (高速路): weathered dark-slate asphalt + pale concrete median
                        half3 asphalt = half3(.30,.31,.33) * (1 + .07 * tar * detail);
                        half3 shoulderPad = half3(.58,.58,.55);
                        base = lerp(asphalt, shoulderPad, smoothstep(.89 - aa, .89 + aa, ax));
                        float shoulder = 1 - smoothstep(.008, .008 + aa, abs(ax - .855));
                        base = lerp(base, half3(.86,.86,.84), shoulder * laneDetail * .82);
                        float dash = step(frac(along2 * .18), .40);
                        float lanes = max(1 - smoothstep(.008, .008 + aa, abs(ax - .32)), 1 - smoothstep(.008, .008 + aa, abs(ax - .58))) * dash;
                        base = lerp(base, half3(.85,.85,.83), lanes * laneDetail * .82);
                        float median = 1 - smoothstep(.056 - aa, .056 + aa, ax);
                        base = lerp(base, half3(.64,.63,.60), median);
                        float medianEdge = 1 - smoothstep(.007, .007 + aa, abs(ax - .070));
                        base = lerp(base, half3(.80,.68,.28), medianEdge * laneDetail * .78);
                        alpha = (1 - smoothstep(.985 - aa, .985 + aa, ax)) * endFade;
                    }
                    else if (roadStyle < 3.5)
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
                    else if (roadStyle < 4.5)
                    {
                        // Light-rail / tramway: green turf trackbed inside clean concrete curbs with embedded steel rails
                        half3 slab = half3(.63,.63,.61) * (.94 + .1 * tar);
                        half3 grass = half3(.35,.50,.31) * (.88 + .22 * Noise(ground * 7.0));
                        base = lerp(grass, slab, smoothstep(.68 - aa, .68 + aa, ax));
                        float sleeper = step(frac(along2 * 1.6), .30) * (1 - smoothstep(.55 - aa, .55 + aa, ax));
                        base = lerp(base, half3(.56,.56,.54), sleeper * detail * .7);
                        float railCore = 1 - smoothstep(.026, .026 + aa, abs(ax - .32));
                        base = lerp(base, half3(.30,.27,.25), (1 - smoothstep(.05, .05 + aa, abs(ax - .32))) * .8);
                        base = lerp(base, half3(.80,.82,.86), railCore);
                        float kerb = 1 - smoothstep(.012, .012 + aa, abs(ax - .70));
                        base = lerp(base, half3(.76,.76,.74), kerb * detail);
                        alpha = (1 - smoothstep(.96 - aa, .96 + aa, ax)) * endFade;
                    }
                    else
                    {
                        // Secondary Urban Collector & Suburban Street (次干道 / 社区支路): calm mid-gray asphalt + pale concrete sidewalks (|x| >= 0.70), NO yellow stripes
                        half3 asphalt = half3(.41,.42,.44) * (1 + .07 * tar * detail);
                        half3 pave = half3(.71,.70,.67) * (.96 + .06 * Noise(ground * 5.0));
                        float2 tile = float2(ax * 6.0, along2 * 3.0);
                        float2 tj = abs(frac(tile) - .5) / max(fwidth(tile), .02);
                        pave *= 1 - .11 * (1 - smoothstep(0, 1.2, min(tj.x, tj.y))) * detail;
                        float sidewalk = smoothstep(.70 - aa, .70 + aa, ax);
                        base = lerp(asphalt, pave, sidewalk);
                        float kerb = 1 - smoothstep(.0, aa * 1.3 + .011, abs(ax - .704));
                        base = lerp(base, half3(.81,.80,.77), kerb * max(detail, .30));
                        float clearMark = smoothstep(.80, 1.18, endDistance);
                        float dash = step(frac(along2 * .26), .40);
                        float centreDash = (1 - smoothstep(.009, .009 + aa, ax)) * dash * clearMark;
                        base = lerp(base, half3(.82,.82,.80), centreDash * laneDetail * .68);
                        alpha = (1 - smoothstep(.980 - aa, .980 + aa, ax)) * endFade;
                    }
                    opaqueRoad = 1;
                }
                if (deckMask>0)
                {
                    float plank = 1 - smoothstep(.015, max(.045,alongPixel * 3.2), abs(frac(ground.y * 3.2) - .5));
                    half3 paving = _RoadStyle < .5 ? half3(.47,.39,.30) *
                        (1 - .22 * plank * detail*(1-smoothstep(.06,.18,alongPixel))) : base;
                    half3 deck = lerp(paving,half3(.73,.72,.67),smoothstep(.72,.8,abs(x)));
                    deck = lerp(deck,half3(.32,.34,.35),smoothstep(.83,.94,abs(x)));
                    base = lerp(base,deck,deckMask);
                    alpha = lerp(alpha,1 - smoothstep(.88 - pixel*.3, .99 + pixel*.25, abs(x)),deckMask);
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
