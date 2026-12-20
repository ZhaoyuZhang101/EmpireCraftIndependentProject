#ifndef ORBIS_FLAT_WATER_REFLECTION
#define ORBIS_FLAT_WATER_REFLECTION
#include "../FlatCloudCover.cginc"

float3 FlatWaterSkyReflection(float2 cell,float3 ray,float3 localSun,float3 light,float clouds)
{
    float horizon=pow(1-saturate(ray.z),3);
    float3 sky=lerp(FlatColor(float3(.30,.47,.64)),FlatColor(float3(.62,.71,.77)),horizon);
    float dusk=exp(-abs(localSun.z)*12)*horizon;
    sky=lerp(sky,FlatColor(float3(.71,.43,.29)),dusk*.45);
    if(clouds>.001&&ray.z>.02)
    {
        float2 uv=cell*_MapSize.zw;
        float longitude=(uv.x-.5)*6.283185307,latitude=(uv.y-.5)*3.141592654;
        float3 radial=FlatRadial(uv),east=float3(cos(longitude),0,-sin(longitude));
        float3 north=float3(-sin(latitude)*sin(longitude),cos(latitude),-sin(latitude)*cos(longitude));
        float3 direction=east*ray.x+north*ray.y+radial*ray.z;
        float travel=-ray.z+sqrt(ray.z*ray.z+.006*(2+.006));
        float4 column=FlatCloudColumn(OrbisGeographicUV(normalize(radial+direction*travel)));
        float cover=saturate(column.r*.85+column.g*.30)*clouds;
        sky=lerp(sky,FlatColor(float3(.88,.91,.94))*(1-column.r*.18),cover);
    }
    return sky*light;
}

#ifdef ORBIS_FLAT_PIXEL_DETAIL
float4 FlatWaterPropReflection(float2 cell,float waterHeight,float3 ray,float3 light)
{
    float4 reflected=0;float nearest=1e10;
    if(abs(ray.y)<.03||ray.z<.12)return reflected;
    float2 id=floor(cell);
    [loop] [fastopt] for(int row=0;row<=2;row++)
    [loop] [fastopt] for(int column=-2;column<=2;column++)
    {
        float2 source=id+float2(column,row*sign(ray.y));
        if(source.y<0||source.y>=_MapSize.y)continue;
        float2 uv=(source+.5)*_MapSize.zw;
        float4 info=tex2Dlod(_InfoTex,float4(uv,0,0))*255;
        if((info.g>.5&&info.g<4.5)||info.b>1.5)continue;
        bool settlement=info.b>.5;
        #ifdef ORBIS_GEOMETRY_PLANTS
        // A painted tree reflection would not track the real tree, wind or stump.
        if(!settlement)continue;
        #endif
        float scale=FlatArtworkLatitudeScale(uv.y);
        float4 placement=settlement?float4(16,16-11*scale,1,0):PDTreePlacement(source);
        if(!settlement)scale=FlatTreeLatitudeScale(source,placement.y);
        float2 ground=((cell-source)*32-placement.xy)/placement.z;
        ground.y/=scale;
        float fade=1-smoothstep(44,58,length(ground));
        if(fade<.001)continue;
        float travel=-ground.y/ray.y;
        if(travel<=0||travel*scale*placement.z>=nearest)continue;
        float2 rootUV=(source+placement.xy/32)*_MapSize.zw;
        float elevation=FlatVisualSample(float4(rootUV,0,0)).r;
        #ifdef ORBIS_SCROLL_SURFACE
        float heightScale=_ScrollHeightScale*_ScrollRelief.w;
        #else
        float heightScale=.000006;
        #endif
        heightScale*=32/((6.283185307/_MapSize.x)*scale*placement.z);
        float height=(waterHeight-elevation)*heightScale+ray.z*travel;
        #ifdef ORBIS_GEOMETRY_PLANTS
        float2 pixel=float2(ground.x+ray.x*travel,height*PDSettlementHeightProjection);
        if(abs(pixel.x)>17||pixel.y<0||pixel.y>40)continue;
        float4 art;
        #else
        float heightProjection=settlement?PDSettlementHeightProjection:PDTreeUp.z;
        float2 pixel=float2(ground.x+ray.x*travel,height*heightProjection);
        if(settlement?(abs(pixel.x)>17||pixel.y<0||pixel.y>40):!PDTreeInDrawBounds(pixel))continue;
        float4 art;
        if(settlement)
        #endif
        {
            float2 canonicalSrc=source;canonicalSrc.x-=floor(canonicalSrc.x/_MapSize.x)*_MapSize.x;
            float sSeed=PDHash(canonicalSrc+float2(17.3,53.7));
            float sStorm;
            float2 sWind=PDSettlementWind(canonicalSrc,sSeed,sStorm);
            art=PDSettlementArtwork(floor(pixel+float2(16,5)),light,sWind,sSeed);
        }
        #ifndef ORBIS_GEOMETRY_PLANTS
        else
        {
            float tree;
            float4 ecology=FlatEcologyData(uv,info,tree);placement.w=ecology.a;
            float size=PDTreeSize(source,placement,info,ecology);
            if(size<=0)continue;
            float ratio=placement.z/size;
            pixel*=ratio;
            if(!PDTreeInDrawBounds(pixel))continue;
            fade=1-smoothstep(44,58,length(ground)*ratio);
            if(fade<.001)continue;
            float shore=1-smoothstep(.2,1.2,-FlatVisualSample(float4(uv,0,0)).g);
            float species=PDTreeSpecies(ecology,info,shore,tree);
            float leaf=FlatVegetationSeason(source+.5).y;
            float3 sun=FlatGeographicLight(uv,normalize(_FlatSun+float3(0,1e-7,0)));
            art=PDTreeArtwork(floor(pixel),source,species,placement.w,leaf,light,sun);
        }
        #endif
        if(art.a<.5)continue;
        nearest=travel*scale*placement.z;
        reflected=float4(art.rgb,art.a*fade*smoothstep(.03,.12,abs(ray.y)));
    }
    return reflected;
}
#endif

float3 FlatReflectWater(float3 color,float2 cell,float4 field,float waterHeight,float3 view,float3 sun,
                       float3 light,FlatWaterSurfaceData surface,float clouds,float props)
{
    float3 reflNormal=normalize(lerp(surface.normal,surface.reflectionNormal,surface.river));
    float3 ray=reflect(-view,reflNormal);
    float nv=saturate(dot(view,reflNormal));
    float skyVisible=smoothstep(0,.12,ray.z);
    float weight=(.06+.45*pow(1-nv,3))*surface.visible*skyVisible;
    float3 sky=FlatWaterSkyReflection(cell,ray,sun,light,clouds);
    // Replace the original constant sky contribution after depth/foam blending.
    color-=light*float3(.34,.48,.58)*surface.skyWeight*skyVisible;
    float3 transmitted=max(0,color);
    // The still lake has already reserved its Fresnel share of the radiance.
    // Fill that share with the geographic sky instead of dimming the bed again.
    float reflectedLake=surface.skyWeight*skyVisible;
    float3 lakeResult=transmitted+sky*reflectedLake;
    // SW3 River-tuned reflection: steep Fresnel exponent (6.0) clears overhead
    // sky haze so the riverbed stays crisp, while ripple facets catch clean sky/clouds.
    float rippleTilt=saturate(length(reflNormal.xy)*1.85);
    float riverFresnel=(.008+.56*pow(1-nv,6)+rippleTilt*rippleTilt*.072)*surface.visible*skyVisible;
    float3 riverSky=sky*float3(.93,1.02,1.08);
    float3 riverResult=transmitted*(1-riverFresnel*.28)+riverSky*riverFresnel;
    color=lerp(lerp(transmitted,sky,weight),lakeResult,surface.lake);
    color=lerp(color,riverResult,surface.river);
    weight=lerp(lerp(weight,reflectedLake,surface.lake),riverFresnel,surface.river);
    #ifdef ORBIS_FLAT_PIXEL_DETAIL
    [branch] if(!PhysicalStreetOpaque() && props>.001&&field.g<1.6&&_FieldReady>.5)
    {
        float4 reflected=FlatWaterPropReflection(cell,waterHeight,ray,light);
        float opacity=max(lerp(.16,.30,surface.river),weight*lerp(2.5,3.4,surface.river))*surface.visible*props;
        color=lerp(color,reflected.rgb,reflected.a*opacity);
    }
    #endif
    return color;
}
#endif
