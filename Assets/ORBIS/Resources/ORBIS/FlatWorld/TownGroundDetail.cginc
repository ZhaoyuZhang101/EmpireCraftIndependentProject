#ifndef ORBIS_TOWN_GROUND_DETAIL
#define ORBIS_TOWN_GROUND_DETAIL

#include "FlatVisualTexture.cginc"
float4 _TownFootprint, _TownGroundPlot, _TownGroundEast;
UNITY_DECLARE_TEX2D_NOSAMPLER(_TownPaving);

float TownVergeHash(float2 p)
{
    float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float TownVergeNoise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(TownVergeHash(cell), TownVergeHash(cell + float2(1, 0)), f.x),
                lerp(TownVergeHash(cell + float2(0, 1)), TownVergeHash(cell + 1), f.x), f.y);
}

float TownStreetDistance(float2 metres)
{
    float2 arm = float2(_TownGroundPlot.z, .5);
    float2 fromJunction = float2(abs(metres.x), metres.y + 1.5);
    float crossStreet = length(fromJunction - arm * saturate(dot(fromJunction, arm) / dot(arm, arm)));
    float northStreet = length(float2(metres.x, metres.y - clamp(metres.y, -_TownGroundPlot.w, 1.8)));
    return min(crossStreet, northStreet);
}

float TownMasonry(float2 metres, float2 unit, float pixel, float mortar)
{
    float2 cell = metres / unit;
    cell.x += .5 * fmod(abs(floor(cell.y)), 2);
    float2 edge = (.5 - abs(frac(cell) - .5)) * unit;
    float aa = max(.006, pixel * .65);
    float seam = 1 - smoothstep(mortar - aa, mortar + aa, min(edge.x, edge.y));
    float resolved = 1 - smoothstep(unit.y * .20, unit.y * .85, pixel);
    float block = TownVergeHash(floor(cell));
    return 1 + resolved * ((block - .5) * .14 - seam * .25);
}

float3 TownCourtyardFinish(float4 material, float2 metres, float metresPerPixel)
{
    // Keep mortar widths, cobbles and gravel at pedestrian scale throughout the zoom.
    float stain = TownVergeNoise(metres * .52);
    float grain = (TownVergeNoise(metres * 8.2) - .5) * (1 - smoothstep(.035, .14, metresPerPixel));
    float3 earth = lerp(float3(.59,.49,.34), float3(.70,.60,.42), stain) * (1 + grain * .12);
    float3 stone = float3(.66,.65,.58) * TownMasonry(metres, float2(.86,.54), metresPerPixel, .024);
    float3 brick = float3(.66,.49,.36) * TownMasonry(metres.yx, float2(.43,.24), metresPerPixel, .016);
    float gravel = TownVergeNoise(metres * 5.4);
    float3 yard = lerp(float3(.52,.49,.42), float3(.67,.62,.51), stain)
                * (1 + grain * .20 + (gravel - .5) * .16 * (1 - smoothstep(.06,.21,metresPerPixel)));
    float3 paving = earth * max(0, material.a - dot(material.rgb,1)) +
                    stone * material.r + brick * material.g + yard * material.b;
    paving /= max(.004, material.a);
    float verge = (1 - material.a) * (.50 + .24 * stain);
    return FlatColor(lerp(paving, float3(.53,.54,.35), verge));
}

float3 TownGroundAlbedo(float3 nativeAlbedo, float3 radial, float pixelsPerTile, float water)
{
    if (_TownFootprint.w <= 0 || pixelsPerTile <= 96 || water >= .12) return nativeAlbedo;
    float3 up = _TownFootprint.xyz;
    float3 east = _TownGroundEast.xyz;
    float3 delta = (radial - up) * _TownFootprint.w;
    float2 metres = float2(dot(delta, east), dot(delta, cross(up, east)));
    float metresPerPixel = max(length(ddx(metres)), length(ddy(metres)));
    [branch] if (dot(radial,up) <= 0 || any(abs(metres) >= _TownGroundPlot.xy)) return nativeAlbedo;
    float visibility = smoothstep(96, 210, pixelsPerTile) * (1 - smoothstep(.001, .12, water));
    [branch] if (_TownGroundEast.w > .5)
    {
        float2 uv = .5 + .5 * metres / _TownGroundPlot.xy;
        float4 material = FlatPresentationSample(_TownPaving, uv, 0);
        float3 colour = nativeAlbedo;
        [branch] if (material.a >= .004)
            colour = lerp(colour, TownCourtyardFinish(material, metres, metresPerPixel), material.a * visibility);
        return colour;
    }
    if (_TownGroundPlot.z <= 0) return nativeAlbedo;
    float distanceToRoad = TownStreetDistance(metres);
    // The real street is .63 metres from centre to edge. Only its narrow
    // shoulder receives microcontrast, including the rounded path endpoints.
    [branch] if (dot(radial, up) <= 0 || water >= .12 || distanceToRoad >= 1.14 || distanceToRoad <= .40)
        return nativeAlbedo;
    float2 seed = frac(up.xz * 193 + up.y * float2(71, 89)) * 57;
    float2 samplePoint = metres + seed;
    float wear = TownVergeNoise(samplePoint * 2.45);
    float edge = distanceToRoad + (wear - .5) * .14;
    float shoulder = smoothstep(.40, .61, distanceToRoad) * (1 - smoothstep(.73, 1.07, edge));
    float resolved = 1 - smoothstep(.035, .14, metresPerPixel);
    float grit = (TownVergeNoise(samplePoint * 13.7) - .5) * resolved;
    float weight = shoulder * visibility;
    return nativeAlbedo * (1 + weight * ((wear - .5) * .12 + grit * .17 - .025));
}
#endif
