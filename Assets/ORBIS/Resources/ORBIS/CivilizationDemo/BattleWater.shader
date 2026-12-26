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
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off
            Offset -1, -1
            Cull Off
            Blend One OneMinusSrcAlpha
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
                o.light = saturate(sky.irradiance);
                o.direct = saturate(sky.direct);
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
                        float2 flow=float2(p.x*.45,p.y*1.16-_WaveTime*.35);
                        float eddies=tex2D(_VendorOceanFoam,flow).r;
                        float bow=lerp(.095,.91,p.y)+(.12*p.y+.03)*(eddies-.5);
                        float arms=1-smoothstep(.018,.12+p.y*.16,abs(side-bow));
                        float bubbles=(1-smoothstep(.03,.36,side))*(1-p.y);
                        float churn=smoothstep(.0,.055,p.y)*(1-smoothstep(.03,.99,p.y));
                        mask=(.59*arms+.41*bubbles)*churn*(.28+.62*eddies);
                    }
                    float opacity=mask*(.31+.66*smoothstep(.12,.69,pore));
                    return float4(float3(.66,.82,.85)*i.light*opacity,opacity);
                }
                // The world renderer already owns the depth-dependent colour, sun and
                // atmosphere. Modulate its water with filtered SW3 slopes, never replace
                // the ocean with a second opaque, fixed-colour sheet.
                float2 uv=p/max(_ArenaExtent.xy,1);
                float edge=1-smoothstep(.05,.98,dot(uv*uv,uv*uv));
                // At the chart scale resolve the wakes, not a bright island of
                // sub-pixel specular highlights around the deployment area.
                float footprint=max(length(ddx(p)),length(ddy(p)));
                float resolve=1-smoothstep(.018,.115,footprint);
                float2 drift=float2(.015,.007)*_WaveTime;
                float2 a=UnpackNormal(tex2D(_VendorOceanNormal,p*.062+drift)).xy;
                float2 q=float2(.8*p.x+.6*p.y,-.6*p.x+.8*p.y);
                float2 b=UnpackNormal(tex2D(_VendorLakeSmoothNormal,q*.19-drift*.81)).xy;
                float2 slope=(a*.66+float2(.8*b.x-.6*b.y,.6*b.x+.8*b.y)*.31)*_VendorWaterReady;
                float3 n=normalize(float3(slope.x,1,slope.y));
                float3 v=normalize(i.view+float3(0,.0001,0));
                float3 l=normalize(i.sun+float3(0,.0001,0));
                float coast=(p.x-_ArenaShore.x)*_ArenaShore.y;
                float swash=.32*sin(p.y*.54-_WaveTime*1.1)+.18*sin(p.y*.29+_WaveTime*.74);
                float shore=lerp(20,coast+swash,_ArenaShore.z);
                float intertidal=(1-smoothstep(.20,4.0,abs(shore)))*_ArenaShore.z;
                float caustic=tex2D(_VendorCaustics,p*.14+drift*.28+slope*.045).r;
                float3 transmission;
                float3 tint=OrbisHPScatter(float3(.25,.61,.72),float3(.29,.10,.055),
                    float3(.011,.030,.038),lerp(.4,22,smoothstep(.05,12,shore)),transmission);
                float3 water=transmission*float3(.12,.27,.21)+tint;
                float fresnel=OrbisHPSchlick(saturate(dot(n,v)));
                float3 sky=lerp(float3(.19,.35,.46),float3(.05,.16,.31),saturate(reflect(-v,n).y));
                float ripple=clamp(dot(slope,float2(.82,-.57))*2.6,-1,1);
                float halfway=saturate(dot(n,normalize(l+v+float3(0,.0001,0))));
                float specular=(.009*pow(halfway,18)+.11*pow(halfway,174))*i.direct*saturate(l.y*3);
                float pores=tex2D(_VendorOceanFoam,p*.26+drift*.57+slope*.10).r;
                float breaker=(1-smoothstep(.07,1.36,abs(shore-.32)))*_ArenaShore.z;
                float foam=breaker*(.06+.48*smoothstep(.18,.65,pores))*_VendorWaterReady;
                float detail=lerp(.035,.34,resolve);
                float cover=edge*smoothstep(-.55,.41,shore)*lerp(detail,.61,intertidal);
                float mix=.035+.09*intertidal+.095*abs(ripple);
                float3 scattered=lerp(water,sky,fresnel)*mix*(1+.64*ripple);
                scattered+=float3(.07,.09,.07)*caustic*_VendorCausticsReady*intertidal;
                float3 colour=(scattered+float3(1,.91,.77)*specular+float3(.65,.82,.84)*foam)*i.light;
                return float4(colour*cover,(mix+foam)*cover);
            }
            ENDCG
        }
    }
}
