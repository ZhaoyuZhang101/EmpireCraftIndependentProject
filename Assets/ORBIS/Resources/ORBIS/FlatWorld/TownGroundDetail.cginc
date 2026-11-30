#ifndef ORBIS_TOWN_GROUND_DETAIL
#define ORBIS_TOWN_GROUND_DETAIL

// Unit geographic radial, settlement metres per radian, and the street lengths
// used by TownDemoView's existing road meshes. No district albedo or lighting.
float4 _TownFootprint, _TownGroundPlot;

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

float3 TownStreetVerge(float3 nativeAlbedo, float3 radial, float pixelsPerTile, float water)
{
    // Zoned streets draw their own shoulders at their actual surveyed positions.
    if (_TownFootprint.w <= 0 || _TownGroundPlot.z <= 0 || pixelsPerTile <= 96) return nativeAlbedo;
    float3 up = _TownFootprint.xyz;
    float3 east = float3(up.z, 0, -up.x) * rsqrt(max(1e-12, dot(up.xz, up.xz)));
    float3 delta = (radial - up) * _TownFootprint.w;
    float2 metres = float2(dot(delta, east), dot(delta, cross(up, east)));
    float metresPerPixel = max(length(ddx(metres)), length(ddy(metres)));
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
    float weight = shoulder * smoothstep(96, 250, pixelsPerTile) * (1 - smoothstep(.001, .12, water));
    return nativeAlbedo * (1 + weight * ((wear - .5) * .12 + grit * .17 - .025));
}
#endif
