#ifndef ORBIS_FLAT_MODEL_LIGHTING
#define ORBIS_FLAT_MODEL_LIGHTING
#include "FlatSurfaceField.cginc"
#include "FlatSkyComposite.cginc"

// key is east, up, north at the footing. Irradiance is the linear radiance
// multiplier for a horizontal, unoccluded surface in the map camera.
struct FlatModelLight
{
    half3 irradiance;
    half3 key;
    half direct;
    half warmth;
};

float4 FlatModelSunShadowRay(float3 localSun, half cloud)
{
    // Use the same cartographic direction as relief when the clock is hidden.
    float3 mapKey = FlatTerrainLight(0, 0, 0).xzy;
    float3 ray = normalize(lerp(mapKey, localSun, _FlatDayNight));
    return float4(ray, smoothstep(.012, .23, ray.y) * (1 - .84h * cloud));
}

float4 FlatModelSunShadow(float3 radial, float2 uv)
{
    float3 sun = normalize(_FlatSun + float3(0, 1e-7, 0));
    float3 localSun = FlatGeographicLight(uv, sun).xzy;
    half cloud = FlatCloudShadowOpacity(uv, sun, _FlatCloudShadows * _SkyReady);
    return FlatModelSunShadowRay(localSun, cloud);
}

FlatModelLight FlatModelLighting(float3 radial, float2 uv, out float4 sunShadow)
{
    float3 sun = normalize(_FlatSun + float3(0, 1e-7, 0));
    float3 localSun = FlatGeographicLight(uv, sun);
    float3 localMoon = FlatGeographicLight(uv, _OrbisMoon.xyz);
    float4 key = FlatTerrainLight(localSun, float4(localMoon, _OrbisMoon.w * _OrbisNightParams.x), _FlatDayNight);
    half cloud = FlatCloudShadowOpacity(uv, sun, _FlatCloudShadows * _SkyReady);
    sunShadow = FlatModelSunShadowRay(localSun.xzy, cloud);
    half day = FlatDayWeight(radial);
    float moonTransmission;
    half3 sky = FlatDayLight(radial, uv, moonTransmission) * (1 - .52h * day * cloud);
    #ifdef UNITY_COLORSPACE_GAMMA
        sky = GammaToLinearSpace(sky);
    #endif

    FlatModelLight light;
    light.irradiance = sky;
    light.key = key.xzy;
    // A cloud shadow removes the collimated beam faster than the surrounding skylight.
    half clear = 1 - cloud;
    light.direct = key.w * clear * clear;
    if (day < 1 && localMoon.z > 0)
        light.direct *= lerp(moonTransmission, 1, smoothstep(0, .16, localSun.z));
    light.warmth = _FlatAtmosphere * _FlatDayNight * smoothstep(0, .10, localSun.z)
                 * (1 - smoothstep(.10, .55, localSun.z)) * clear;
    return light;
}

FlatModelLight FlatModelLighting(float3 radial, float2 uv)
{
    float4 unused;
    return FlatModelLighting(radial, uv, unused);
}

void FlatModelDiffuseParts(FlatModelLight light, half upCosine, half lightCosine,
                           out half3 indirect, out half3 direct)
{
    // Hemispheric sky and ground bounce keep the underside distinct even under
    // cloud. Normalize against the ground's response so upward faces in both
    // detailed and regional models receive the same exposure as the map.
    half3 sky = lerp(1, half3(.48h, .52h, .57h), light.direct);
    half hemisphere = lerp(.40h, 1, saturate(.5h + .5h * upCosine));
    half3 beam = .72h * light.direct * lerp(half3(1,1,1), half3(1.24h,.93h,.70h), light.warmth);
    half3 exposure = light.irradiance / (sky + beam * saturate(light.key.y));
    indirect = exposure * sky * hemisphere;
    direct = exposure * beam * saturate(lightCosine);
}

// Thin woven cloth transmits light from its back face. Folds scatter
// overhead light even when the mean panel stands vertically at noon.
// Retain the model's sky exposure, weather, shadow split and moon phase.
void FlatClothAngles(half beamUp, half normalDotKey, out half up, out half beam)
{
    up = .60h;
    beam = saturate(.72h * max(0.h, beamUp) + .53h * abs(normalDotKey));
}

float4x4 _TownWorldToPlanet;
float4 _TownChartCenter;

bool FlatModelHasChartFrame()
{
    return _TownChartCenter.w >= 0 && dot(_TownChartCenter.xyz, _TownChartCenter.xyz) > .5;
}

// Geographic east, up and north in Unity world space, independent of the tilted terrain triangle.
float3x3 FlatModelWorldFrame(float3 radial, float2 uv)
{
    float longitude = (uv.x - .5) * 6.283185307;
    float3 east = float3(cos(longitude), 0, -sin(longitude));
    float3 up = normalize(lerp(radial, _TownChartCenter.xyz, _TownChartCenter.w));
    // Parallel transport into the same stereographic chart as the ground.
    east -= (radial + up) * (dot(east, up) / max(1e-4, 1 + dot(radial, up)));
    return mul(float3x3(east, up, cross(up, east)), (float3x3)_TownWorldToPlanet);
}

// Tree and animal instance matrices have uniform scale and include both yaw and the lot's slope.
float3x3 FlatModelObjectFrame(float3 radial, float2 uv, float2 heading)
{
    float3x3 frame = float3x3(heading.y,0,heading.x, 0,1,0, -heading.x,0,heading.y);
    if (FlatModelHasChartFrame())
    {
        frame = mul(FlatModelWorldFrame(radial,uv), transpose((float3x3)unity_WorldToObject));
        frame *= rsqrt(max(dot(frame[1], frame[1]), 1e-16));
    }
    return frame;
}
#endif
