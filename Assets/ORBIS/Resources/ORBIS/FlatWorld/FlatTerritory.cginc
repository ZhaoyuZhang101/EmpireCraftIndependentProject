#ifndef ORBIS_FLAT_TERRITORY_INCLUDED
#define ORBIS_FLAT_TERRITORY_INCLUDED

// The alpha byte identifies a polity. Even the lowest ID gets full map ink.
float3 FlatTerritoryTint(float3 ground, float4 owner, float water, float3 light, float3 relief, float border)
{
    float land = step(.5 / 255.0, owner.a) * saturate(1 - water);
    float hillshade = clamp(dot(relief, float3(.2126, .7152, .0722)), .65, 1.22);
    float mapLight = lerp(.70, 1, saturate(dot(light, float3(.2126, .7152, .0722))));
    float3 ink = owner.rgb * (mapLight * lerp(1, hillshade, .65));
    ground = lerp(ground, ink, .84 * land);
    return lerp(ground, FlatColor(float3(.91, .83, .63)) * mapLight, .76 * land * border);
}
#endif
