#ifndef ORBIS_TOWN_MODEL_LIGHTING
#define ORBIS_TOWN_MODEL_LIGHTING
#include "../FlatWorld/FlatModelLighting.cginc"

float3 _LocalNorth;

// 工笔设色 (EmpireCraft GongbiGrade): authored model colours (people, buildings, roofs) pulled onto the mineral
// pigments the world is painted in, so pure primaries read as 朱砂, 石青, 石绿, 赭石, 藤黄. Gamma-space colour in and
// out; strength from the 工笔设色 setting (0 when off).
float _GongbiModels;
half3 GongbiPigment(half3 c)
{
    [branch] if (_GongbiModels <= 0) return c;
    const half3 pig[6] = { half3(.42h,.60h,.50h), half3(.30h,.46h,.58h), half3(.64h,.46h,.30h), half3(.72h,.28h,.20h), half3(.82h,.68h,.38h), half3(.86h,.81h,.70h) };
    half L = dot(c, half3(.2126h, .7152h, .0722h));
    half3 chroma = c - L, target = 0; half total = 0;
    [unroll] for (int k = 0; k < 6; k++)
    {
        half3 pc = pig[k] - dot(pig[k], half3(.2126h, .7152h, .0722h));
        half w = exp(-dot(chroma - pc, chroma - pc) / .06h);
        target += w * (L + pc); total += w;
    }
    // Pull towards pigments only; the screen grade does the one desaturation, so team colours and banners stay legible.
    half3 g = total > 1e-3h ? lerp(c, target / total, saturate(total) * .7h) : c;
    return lerp(c, g, _GongbiModels);
}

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
