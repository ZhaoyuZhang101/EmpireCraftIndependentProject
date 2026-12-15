Shader "ORBIS/CityStreetComposite"
{
    Properties
    {
        _MainTex ("Street layer", 2D) = "black" {}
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
        [HideInInspector] _FlatRain ("Precipitation", Float) = 0
        [HideInInspector] _FlatClouds ("Weather", Float) = 0
        [HideInInspector] _LocalPhysicalArtwork ("Local", Float) = 1
        [HideInInspector] _VegetationWindTex ("Wind", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatSurfaceField.cginc"
            #include "FlatWorld/FlatSkyComposite.cginc"
            sampler2D _MainTex;
            float _CityOpacity,_PixelsPerTile;
            float3 _LocalCenter,_StormRight,_StormUp;
            struct Varyings
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                float3 tangent:TEXCOORD1;
                half3 light:TEXCOORD2;
            };
            Varyings vert(appdata_img v)
            {
                Varyings o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord;
                // CommandBuffer.Blit already maps the city RT to upright
                // image UV, including on D3D. Its y axis points screen-up.
                float2 p=o.uv-.5;
                o.tangent=p.x*_StormRight+p.y*_StormUp;
                float moon;
                o.light=FlatDayLight(_LocalCenter,OrbisGeographicUV(_LocalCenter),moon);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 city=tex2D(_MainTex,i.uv);
                // The geographic map has already drawn rain on uncovered
                // terrain. Only replace the part behind the premultiplied
                // street image. Do not turn a shadow-only texel into a drop.
                [branch] if(city.a>.001 && _SkyReady*_FlatRain*_FlatClouds>.001)
                {
                    float k=dot(i.tangent,i.tangent)*.25;
                    float3 radial=(_LocalCenter*(1-k)+i.tangent)/(1+k);
                    float2 uv=OrbisGeographicUV(radial);
                    float4 column=tex2Dlod(_SkyTex,float4(uv,0,0));
                    [branch] if(max(column.a,column.b)>.001)
                    {
                        // Same column, clocks, wind and event phases as the soil.
                        float4 cloud=FlatCloudColumn(uv);
                        FlatPrecipitation w=FlatSamplePrecipitation(uv,uv*_MapSize.xy,cloud,_PixelsPerTile,1);
                        half3 radiance=i.light*city.a;
                        city.rgb=FlatRainOnSurface(city.rgb,w,0,0,radiance);
                        city.rgb=lerp(city.rgb,FlatColor(float3(.75,.84,.91))*radiance,w.streak*.63);
                        city.rgb=lerp(city.rgb,FlatColor(float3(.93,.96,1))*radiance,w.flake*.85);
                    }
                }
                return city*_CityOpacity;
            }
            ENDCG
        }
    }
    Fallback Off
}
