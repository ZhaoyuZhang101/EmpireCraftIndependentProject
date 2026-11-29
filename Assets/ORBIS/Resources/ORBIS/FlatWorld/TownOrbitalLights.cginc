#ifndef ORBIS_TOWN_ORBITAL_LIGHTS
#define ORBIS_TOWN_ORBITAL_LIGHTS
#include "FlatVisualTexture.cginc"
UNITY_DECLARE_TEX2D_NOSAMPLER(_TownLightAtlas);
float4 _TownLightAtlas_TexelSize;
float _TownLightCatalog;

float TownLightField(float2 uv,float2 tileCentre,float pixelsPerTile)
{
    float occupancy=FlatPresentationSample(_TownLightAtlas,tileCentre,0).r;
    if(occupancy<1.0/255.0) return 0;
    float footprint=_TownLightAtlas_TexelSize.z*_MapSize.z/max(1,pixelsPerTile);
    float lod=max(0,log2(max(1,footprint))-.35);
    float amount=FlatPresentationSample(_TownLightAtlas,uv,lod).r;
    // Distant land pixels collect light from their finite footprint. The occupancy
    // fetch above still excludes every uninhabited tile and both sides of the UV seam.
    float energy=saturate((amount-2.0/255.0)*(255.0/253.0));
    return energy*lerp(1.0,0.0,smoothstep(24,96,pixelsPerTile));
}

float3 TownNightEmission(float2 uv,float2 tileCentre,float pixelsPerTile,float legacy,float night,
                         float water,float facing,float2 cloud,float cloudsEnabled)
{
    float visible=saturate(night)*smoothstep(.00,.10,facing)*(1-smoothstep(.02,.70,water));
    if(visible<=.0001) return 0;
    float emission=legacy;
    [branch] if(_TownLightCatalog>.5) emission=TownLightField(uv,tileCentre,pixelsPerTile);
    float transmission=exp2(-dot(saturate(cloud),float2(3.4,1.8))*saturate(cloudsEnabled));
    float3 warm=FlatColor(lerp(float3(.95,.54,.20),float3(1,.79,.43),saturate(emission)));
    return warm*(emission*visible*transmission);
}
#endif
