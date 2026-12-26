Shader "ORBIS/CivilizationDemo/TownBattlefieldGround"
{
    Properties
    {
        [HideInInspector] _FieldCull ("Sidedness", Float) = 2
        [HideInInspector] _FieldCloth ("Standard fabric and wind clock", Vector) = (0,0,0,0)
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
    }
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Cull [_FieldCull]
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "TownBattleLight.cginc"
            float4 _FieldCloth;
            struct InVertex { float4 p:POSITION; float3 normal:NORMAL; half4 col:COLOR; };
            struct Varying { float4 p:SV_POSITION; half3 lit:COLOR0; };
            Varying vert(InVertex i)
            {
                Varying o;
                float3 n=FieldNormal(i.normal);
                half3 light;
                if (_FieldCloth.x>.5)
                {
                    float fold=abs(i.p.x);
                    float wave=fold*7.2-_FieldCloth.y*4.3+i.p.y*1.35;
                    // The staff stays anchored. The crest, hem and cloth
                    // bend by the same amount on both sides of the silk.
                    i.p.z+=smoothstep(.12,1.32,fold)*(.095*sin(wave)+.031*sin(wave*1.71));
                    float3 key,up;
                    FlatModelLight sky=TownModelLight(key,up);
                    half a,b;
                    FlatClothAngles(sky.key.y,dot(n,key),a,b);
                    half3 indirect,direct;
                    FlatModelDiffuseParts(sky,a,b,indirect,direct);
                    light=indirect+direct;
                }
                else
                {
                    float3 key;
                    light=FieldIrradiance(n,key);
                }
                o.p=UnityObjectToClipPos(i.p);
                o.lit=GammaToLinearSpace(GongbiPigment(i.col.rgb))*light;
                return o;
            }
            half4 frag(Varying i) : SV_Target { return half4(i.lit,1); }
            ENDCG
        }
    }
}
