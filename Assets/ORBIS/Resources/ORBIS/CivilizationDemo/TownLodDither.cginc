#ifndef ORBIS_TOWN_LOD_DITHER
#define ORBIS_TOWN_LOD_DITHER
float TownLodThreshold(float2 pixel)
{
    return max(1.0 / 512.0, frac(52.9829189 * frac(dot(floor(pixel), float2(.06711056, .00583715)))));
}
#endif
