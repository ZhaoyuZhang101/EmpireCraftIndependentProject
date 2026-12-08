Shader "ORBIS/CivilizationDemo/BattleWater"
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
        [HideInInspector] _VendorWaterReady ("SW3 enabled", Float) = 0
        [HideInInspector] _VendorStreamNormal ("Stream artwork", 2D) = "bump" {}
        [HideInInspector] _VendorLakeNormal ("Lake artwork", 2D) = "bump" {}
        [HideInInspector] _VendorRiverFoam ("River foam", 2D) = "black" {}
        [NoScaleOffset] _VendorOceanNormal ("SW3 ocean waves", 2D) = "bump" {}
        [NoScaleOffset] _VendorLakeSmoothNormal ("SW3 smooth waves", 2D) = "bump" {}
        [NoScaleOffset] _VendorOceanFoam ("SW3 ocean foam", 2D) = "black" {}
        [NoScaleOffset] _VendorCaustics ("SW3 caustics", 2D) = "black" {}
        [HideInInspector] _VendorCausticsReady ("Caustics enabled", Float) = 0
        [HideInInspector] _WaveTime ("Simulation seconds", Float) = 0
        [HideInInspector] _FoamAge ("Impact or wake age", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Offset -1, -1
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "TownModelLighting.cginc"
            #include "../FlatWorld/Water/HPWaterOptics.cginc"

            sampler2D _VendorOceanNormal, _VendorLakeSmoothNormal, _VendorOceanFoam, _VendorCaustics;
            float _VendorWaterReady, _VendorCausticsReady, _WaveTime, _FoamAge;
            float4 _ArenaShore, _ArenaExtent, _WaterRadial;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 metres : TEXCOORD0;
                half3 sun : TEXCOORD1;
                half3 light : TEXCOORD2;
                half direct : TEXCOORD3;
                float3 view : TEXCOORD4;
                half effect : TEXCOORD5;
            };

            Varyings vert(float4 vertex : POSITION, float2 metres : TEXCOORD0, float2 kind : TEXCOORD1)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.metres = metres;
                o.effect = kind.x;
                float3 key, up;
                FlatModelLight sky = TownModelLight(_WaterRadial.xyz, key, up);
                o.sun = TownObjectRay(key);
                o.light = sky.irradiance;
                o.direct = sky.direct;
                float3 world = mul(unity_ObjectToWorld,vertex).xyz;
                o.view = TownObjectRay(lerp(normalize(_WorldSpaceCameraPos-world), UNITY_MATRIX_V[2].xyz, unity_OrthoParams.w));
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 p=i.metres;
                // Effects share the sun, cloud shade and foam sheet of the receiving sea.
                // Their authored UVs run -1..1 across and 0..1 from the base or stern.
                UNITY_BRANCH if (i.effect > .5)
                {
                    float pore=tex2D(_VendorOceanFoam,p*1.37+float2(.033,-.13)*_WaveTime).r;
                    float side=abs(p.x), mask;
                    if (i.effect < 1.5)   // two crossed spray curtains
                    {
                        float width=lerp(.54,.22,p.y)+.23*pore;
                        mask=(1-smoothstep(width*.42,width,side))*smoothstep(0,.14,p.y)*
                              (1-smoothstep(.55+.24*pore,1,p.y))*(1-smoothstep(.35,1,_FoamAge));
                    }
                    else if (i.effect < 2.5)   // outward spreading impact ring
                    {
                        float radius=length(float2(p.x,2*p.y-1));
                        float crest=lerp(.22,.90,_FoamAge);
                        mask=(1-smoothstep(.04,.22,abs(radius-crest)))*(1-_FoamAge);
                    }
                    else   // diverging wake with a broken trail of bubbles down the centre
                    {
                        float bow=lerp(.09,.92,p.y);
                        float arms=1-smoothstep(.02,.16,abs(side-bow));
                        float bubbles=(1-smoothstep(.03,.30,side))*(1-p.y);
                        mask=max(arms,bubbles)*smoothstep(0,.09,p.y)*(1-smoothstep(.30,1,p.y));
                    }
                    float opacity=mask*(.19+.62*smoothstep(.12,.69,pore));
                    return float4(float3(.66,.82,.85)*i.light,opacity);
                }
                float2 outer=_ArenaExtent.xy-abs(p);
                float edge=smoothstep(0,5,min(outer.x,outer.y));
                float2 drift=float2(.011,.005)*_WaveTime;
                float2 a=UnpackNormal(tex2D(_VendorOceanNormal,p*.089+drift)).xy;
                float2 q=float2(.8*p.x+.6*p.y,-.6*p.x+.8*p.y);
                float2 b=UnpackNormal(tex2D(_VendorLakeSmoothNormal,q*.23-drift*.81)).xy;
                float2 slope=(a*.55+float2(.8*b.x-.6*b.y,.6*b.x+.8*b.y)*.27)*_VendorWaterReady;
                float3 n=normalize(float3(slope.x,1,slope.y));
                float3 v=normalize(i.view);
                float3 l=normalize(i.sun);
                // The tactics core defines which bank admits ships. Vary the visual swash
                // inside the neutral strip without moving a ship or a defending formation.
                float coast=(p.x-_ArenaShore.x)*_ArenaShore.y;
                float swash=.32*sin(p.y*.54-_WaveTime*1.1)+.18*sin(p.y*.29+_WaveTime*.74);
                float shore=lerp(20,coast+swash,_ArenaShore.z);
                float beach=1-smoothstep(-1.65,-.10,shore);
                float depth=lerp(.25,22,smoothstep(.05,11,shore));
                float3 transmission;
                float3 scattered=OrbisHPScatter(float3(.25,.61,.72),float3(.29,.10,.055),
                    float3(.011,.030,.038),depth,transmission);
                float caustic=tex2D(_VendorCaustics,p*.14+drift*.28+slope*.045).r;
                float3 bed=float3(.27,.21,.135)*(1+.48*caustic*_VendorCausticsReady);
                float3 sea=(bed*transmission+scattered)*i.light*(.88+.12*saturate(dot(n,l)));
                float facing=saturate(dot(n,v));
                float fresnel=OrbisHPSchlick(facing);
                float skyFacing=saturate(reflect(-v,n).y);
                sea=lerp(sea,lerp(float3(.39,.55,.66),float3(.16,.35,.53),skyFacing)*i.light,fresnel);
                float halfway=saturate(dot(n,normalize(l+v)));
                float sparkle=(.020*pow(halfway,18)+.16*pow(halfway,196))*i.direct*saturate(l.y*3);
                sea+=float3(1,.91,.77)*sparkle;
                float pores=tex2D(_VendorOceanFoam,p*.26+drift*.57+slope*.10).r;
                float wash=1-smoothstep(.08,1.65,abs(shore-.36));
                float white=wash*smoothstep(.18,.65,pores)*_ArenaShore.z*_VendorWaterReady;
                sea=lerp(sea,float3(.75,.84,.81)*i.light,white*.79);
                float3 color=lerp(sea,float3(.30,.23,.15)*i.light,beach);
                float alpha=edge*smoothstep(-2.2,-.3,shore)*lerp(.94,.76,beach);
                return float4(color,alpha);
            }
            ENDCG
        }
    }
}
