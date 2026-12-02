#ifndef ORBIS_TOWN_MODEL_LIGHTING
#define ORBIS_TOWN_MODEL_LIGHTING
#include "../FlatWorld/FlatModelLighting.cginc"

float3 _LocalNorth;

#include "GongbiPigment.cginc"

float3 TownFooting()
{
    float3 planetPoint = mul((float3x3)_TownWorldToPlanet, unity_ObjectToWorld._m03_m13_m23);
    float altitude = dot(planetPoint, _TownChartCenter.xyz);
    float relief = altitude - 1 - _ScrollRelief.y * _ScrollRelief.w;
    // Invert the same relief displacement and stereographic unfold as the ground.
    float3 tangent = (planetPoint - _TownChartCenter.xyz * altitude) * (1 - relief / .18)
                   - _LocalNorth * (relief * _ScrollRelief.z);
    float q = .25 * dot(tangent, tangent);
    float3 flatRadial = (_TownChartCenter.xyz * (1 - q) + tangent) / (1 + q);
    return normalize(lerp(planetPoint, flatRadial, _TownChartCenter.w));
}

float3x3 TownWorldFrame(float3 radial, float2 uv, float3 atlasNorth)
{
    float3x3 frame = float3x3(UnityObjectToWorldDir(float3(1,0,0)), UnityObjectToWorldDir(float3(0,1,0)),
                              UnityObjectToWorldDir(float3(0,0,1)));
    if (FlatModelHasChartFrame()) frame = FlatModelWorldFrame(radial, uv);
    else if (dot(atlasNorth, atlasNorth) > .5)
    {
        // The Markley chart is surveyed independently at each section. Its
        // geographic north stays fixed when a resident turns to face a visitor.
        float3 east = normalize(cross(frame[1], atlasNorth));
        frame = float3x3(east, frame[1], cross(east, frame[1]));
    }
    return frame;
}
float3x3 TownWorldFrame(float3 radial, float2 uv) { return TownWorldFrame(radial, uv, 0); }

float3 TownObjectRay(float3 worldRay)
{
    float3 ray = mul((float3x3)unity_WorldToObject, worldRay);
    return ray * rsqrt(max(dot(ray,ray), 1e-16));
}

FlatModelLight TownModelLight(float3 lotRadial, float3 atlasNorth, out float3 worldKey, out float3 worldUp)
{
    if (dot(_TownChartCenter.xyz, _TownChartCenter.xyz) < .5)
    {
        // Standalone prefab previews have no planet or world-to-chart transform.
        FlatModelLight preview;
        preview.irradiance = 1;
        preview.key = FlatTerrainLight(0, 0, 0).xzy;
        preview.direct = 1;
        preview.warmth = 0;
        worldKey = preview.key;
        worldUp = float3(0, 1, 0);
        return preview;
    }
    // Static plots already know their surveyed footing. Moving local residents recover it from their draw transform.
    float3 radial = lotRadial;
    if (dot(radial,radial) < .5) radial = _TownChartCenter.w < 0 ? _TownChartCenter.xyz : TownFooting();
    float2 uv = OrbisGeographicUV(radial);
    FlatModelLight light = FlatModelLighting(radial, uv);
    float3x3 frame = TownWorldFrame(radial, uv, atlasNorth);
    worldKey = mul(light.key, frame);
    worldUp = frame[1];
    return light;
}

FlatModelLight TownModelLight(float3 lotRadial, out float3 worldKey, out float3 worldUp)
{
    return TownModelLight(lotRadial, 0, worldKey, worldUp);
}

FlatModelLight TownModelLight(out float3 worldKey, out float3 worldUp)
{
    return TownModelLight(0, worldKey, worldUp);
}
#endif
