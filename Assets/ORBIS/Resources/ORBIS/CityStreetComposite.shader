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
            #include "CityInteriorRain.cginc"
            sampler2D _MainTex;
            float _CityOpacity,_PixelsPerTile;
            float4 _CityRain,_CityRainShift;
            // Orthographic reflection of visible street meshes. A point h
            // metres above the road reprojects twice its screen elevation.
            // Test just the pixels that carry a puddle and use the sky for
            // a clipped or occluded ray. No other camera or colour copy.
            half3 StreetReflection(float2 uv,half3 sky)
            {
                float2 span=_CityRainShift.xy;
                float2 shifted=uv;
                shifted.x+=.00038*_CityRain.x*sin(uv.y*263+_CityRain.w*5.1);
                float3 sum=0;
                float weight=0;
                [unroll] for(int j=0;j<9;j++)
                {
                    float h=.21+j*(.223+j*.084);
                    float2 pt=shifted+span*h;
                    half4 sample=tex2Dlod(_MainTex,float4(saturate(pt),0,0));
                    // Only accept opaque geometry at the expected height.
                    float a=saturate((sample.a-1.002)/.066);
                    float y=4*a/max(.025,1-a);
                    float valid=(sample.a>1.002 && sample.a<1.069 && all(pt==saturate(pt))) ? 1 : 0;
                    float match=valid*saturate(1-abs(h-y)/(.38+h*.254));
                    sum+=sample.rgb*match;
                    weight+=match;
                }
                return lerp(sky,sum/max(.001,weight),saturate(weight*1.36)*.83);
            }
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
                // The cutaway is still sheltered. Alpha identifies the
                // actual foremost mesh, including the posed Han silhouettes.
                bool sheltered=abs(city.a-CITY_DRY_PIXEL)<.003h;
                float pool=saturate((city.a-1.086)/.116);
                city.a=saturate(city.a);
                [branch] if(pool>.008 && _CityRainShift.z>2.4 && _CityRainShift.w<.5)
                {
                    // The paving pass already received sky irradiance. Keep that
                    // local value when no geometry is reflected, including night.
                    half3 reflected=StreetReflection(i.uv,city.rgb);
                    city.rgb=lerp(city.rgb,reflected,(.365*pool)*smoothstep(2.4,8,_CityRainShift.z));
                }
                // The geographic map has already drawn rain on uncovered
                // terrain. Only replace the part behind the premultiplied
                // street image. Do not turn a shadow-only texel into a drop.
                [branch] if(!sheltered && city.a>.001 && _SkyReady*_FlatRain*_FlatClouds>.001)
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
                        city.rgb=FlatRainOnSurface(city.rgb,w,pool,0,radiance);
                        city.rgb+=radiance*(w.spray*.083+w.ripple*.16*pool);
                        city.rgb=lerp(city.rgb,FlatColor(float3(.75,.84,.91))*radiance,w.streak*.63);
                        city.rgb=lerp(city.rgb,FlatColor(float3(.93,.96,1))*radiance,w.flake*.85);
                    }
                }
                return city*_CityOpacity;
            }
            ENDCG
        }
        // One asynchronous sample of liquid precipitation for the crowd.
        // Match the same spherical HP column and coverage gate as the image.
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment fragSample
            #include "UnityCG.cginc"
            #include "FlatWorld/FlatSurfaceField.cginc"
            #include "FlatWorld/FlatSkyComposite.cginc"
            float3 _LocalCenter;
            float4 fragSample(v2f_img i) : SV_Target
            {
                float4 cloud=FlatCloudColumn(OrbisGeographicUV(normalize(_LocalCenter)));
                float rain=saturate(cloud.a*smoothstep(.52,.81,cloud.r));
                return rain.xxxx;
            }
            ENDCG
        }
    }
    Fallback Off
}
