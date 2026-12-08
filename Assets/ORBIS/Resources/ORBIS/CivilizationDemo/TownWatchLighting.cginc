#ifndef ORBIS_TOWN_WATCH_LIGHTING
#define ORBIS_TOWN_WATCH_LIGHTING

#define TOWN_MAX_POINT_LIGHTS 24

float4 _TownWatchLightA, _TownWatchLightB;
float4 _TownWatchSurfaceUp;
float _TownPointLightCount;
float4 _TownPointLights[TOWN_MAX_POINT_LIGHTS];       // xyz = worldPos, w = invRadius
float4 _TownPointLightColors[TOWN_MAX_POINT_LIGHTS];  // rgb = linear radiance, w = downward hood cone

half WatchPointDiffuseLegacy(float4 source, float3 world, half3 normal)
{
    float3 ray = (source.xyz - world) * source.w;
    float d2 = dot(ray, ray);
    UNITY_BRANCH if (d2 >= 1.0) return 0;
    half falloff = 1.0h - (half)d2;
    half facing = saturate(dot(normal, (half3)ray) * (half)rsqrt(max(d2, 1e-5)));
    return falloff * falloff * (.14h + .86h * facing);
}

half3 EvalTownPointLight(float4 lightPosRad, float4 lightColCone, float3 world, half3 normal, half3 surfUp)
{
    float3 delta = lightPosRad.xyz - world;
    float3 ray = delta * lightPosRad.w;
    float d2 = dot(ray, ray);
    half inRange = step(d2, 1.0);
    half clampedD2 = saturate((half)d2);

    // Smooth windowed inverse-square falloff (zero harsh circle border, natural warm taper!)
    half w = 1.0h - clampedD2 * clampedD2;
    w *= w;
    half atten = (w / (0.28h + 3.4h * clampedD2)) * inRange;

    half3 L = (half3)(delta * rsqrt(max(dot(delta, delta), 1e-8)));
    half downCos = dot(-L, surfUp);
    half cone = lerp(1.0h, smoothstep(-0.25h, 0.45h, downCos), (half)lightColCone.w);
    half facing = saturate(dot(normal, L));
    half shade = 0.28h + 0.72h * facing;
    return (half3)lightColCone.rgb * (atten * cone * shade);
}

// Real-time 12-light physical illumination for 3D buildings, walls, stalls, roads & walking citizens!
half3 TownWatchDiffuse(float3 world, half3 normal)
{
    UNITY_BRANCH if (_TownPointLightCount <= 0.5)
    {
        UNITY_BRANCH if (_TownWatchLightA.w <= 0) return 0;
        half amount = WatchPointDiffuseLegacy(_TownWatchLightA, world, normal);
        if (_TownWatchLightB.w > 0) amount += WatchPointDiffuseLegacy(_TownWatchLightB, world, normal);
        return half3(.36h, .142h, .040h) * min(1.0h, amount);
    }

    half3 surfUp = dot(_TownWatchSurfaceUp.xyz, _TownWatchSurfaceUp.xyz) > 0.25 ? (half3)normalize(_TownWatchSurfaceUp.xyz) : half3(0, 1, 0);
    half3 sum = 0;
    int count = min((int)_TownPointLightCount, TOWN_MAX_POINT_LIGHTS);
    UNITY_LOOP
    for (int i = 0; i < count; i++)
    {
        sum += EvalTownPointLight(_TownPointLights[i], _TownPointLightColors[i], world, normal, surfUp);
    }
    half peak = max(sum.r, max(sum.g, sum.b));
    return sum / (1.0h + 0.42h * peak);
}
#endif
