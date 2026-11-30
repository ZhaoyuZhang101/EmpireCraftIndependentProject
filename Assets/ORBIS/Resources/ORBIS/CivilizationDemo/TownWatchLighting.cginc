#ifndef ORBIS_TOWN_WATCH_LIGHTING
#define ORBIS_TOWN_WATCH_LIGHTING
float4 _TownWatchLightA, _TownWatchLightB;

half WatchPointDiffuse(float4 source, float3 world, half3 normal)
{
    float3 ray = (source.xyz - world) * source.w;
    float d2 = dot(ray, ray);
    UNITY_BRANCH if (d2 >= 1) return 0;
    half falloff = 1 - d2;
    half facing = saturate(dot(normal, ray) * rsqrt(max(d2, .00001)));
    return falloff * falloff * (.08h + .92h * facing);
}

half3 TownWatchDiffuse(float3 world, half3 normal)
{
    UNITY_BRANCH if (_TownWatchLightA.w <= 0) return 0;
    half amount = WatchPointDiffuse(_TownWatchLightA, world, normal);
    if (_TownWatchLightB.w > 0) amount += WatchPointDiffuse(_TownWatchLightB, world, normal);
    return half3(.36h, .142h, .040h) * min(1, amount);
}
#endif
