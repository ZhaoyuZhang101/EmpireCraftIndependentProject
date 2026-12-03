#ifndef ORBIS_FLAT_PARCHMENT_SURFACE
#define ORBIS_FLAT_PARCHMENT_SURFACE

// Ink and paper use the globe's unit direction. They meet at the longitude seam and
// the poles, and keep their position when the camera pans or the local chart rotates.
float FlatParchmentNoise(float3 radial, float frequency, float footprint)
{
    float resolved = 1 - smoothstep(.25, .80, footprint * frequency);
    return (FlatDetailNoise(radial * frequency) - .5) * resolved;
}

float FlatParchmentCoverage(float phase, float tear)
{
    float threshold = clamp(.50 + tear, .16, .84);
    float edge = smoothstep(threshold - .15, threshold + .15, phase);
    return lerp(phase, edge, .68);
}

float3 FlatParchmentLand(float3 macroAlbedo, float bed)
{
    // Regional soil, forest and desert pigment survives the print without duplicating a biome map.
    float luminance = max(.06, dot(macroAlbedo, float3(.2126, .7152, .0722)));
    float3 pigment = clamp(macroAlbedo / luminance - 1, -.66, .66);
    float3 plain = FlatColor(float3(.82, .80, .70)) * (1 + pigment * .38);
    float3 upland = FlatColor(float3(.70, .64, .54)) * (1 + pigment * .17);
    float3 land = lerp(plain, upland, smoothstep(250, 2750, bed));
    return lerp(land, FlatColor(float3(.88, .85, .77)), smoothstep(2700, 5500, bed));
}

float3 FlatParchmentWater(float depth, float shore, float lake, float riverWater)
{
    float offshore = smoothstep(0, clamp(_MapSize.x / 192, 1, 4), shore);
    float depthTone = saturate(log2(1 + max(0, depth) * .01) / 6);
    float3 sea = lerp(FlatColor(float3(.55, .69, .70)), FlatColor(float3(.36, .51, .58)),
                      offshore * .70 + depthTone * .30);
    float3 basin = lerp(FlatColor(float3(.60, .72, .67)), FlatColor(float3(.39, .59, .62)),
                        smoothstep(2, 150, depth));
    return lerp(lerp(sea, basin, lake), FlatColor(float3(.29, .48, .54)), riverWater);
}

float3 FlatParchmentRealm(float3 pigment, float3 light, float4 terrainRelief, float paper, float sheetLight, float hill)
{
    // This pigment enters the same diffuse, wet sheen and daylight calculation as the raw land albedo.
    // A second wash restores the heraldic hue through shadow, then takes the fixed paper light as the chart unfolds.
    float3 lit = lerp(pigment * terrainRelief.rgb, FlatColor(float3(.84, .87, .90)), terrainRelief.a) * light;
    float3 post = pigment * lerp(light, sheetLight * hill, paper);
    return lerp(lit, post, lerp(.18, 1, paper));
}

float3 FlatParchmentSheet(float3 ground, float phase, float2 cell, float3 light, float3 macroAlbedo,
                          float bed, float2 slope, float water, float depth, float shore,
                          float lake, float riverWater, float ice,
                          out float coverage, out float sheetLight, out float hill)
{
    coverage = 0;
    sheetLight = hill = 1;
    [branch] if (phase <= 0) return ground;

    float3 radial = FlatRadial(cell * _MapSize.zw);
    float footprint = max(length(ddx(radial)), length(ddy(radial)));
    float broad = FlatParchmentNoise(radial, 12, footprint);
    float grain = FlatParchmentNoise(radial, 74, footprint);
    float fibre = FlatParchmentNoise(radial, 260, footprint);
    coverage = FlatParchmentCoverage(phase, broad * .70 + grain * .31 + fibre * .13);

    float3 normal = FlatLandformNormal(slope, footprint * 6371.01);
    // A level sheet takes no directional ink. Both flanks keep their contrast
    // under the realm wash, which uses the same hill factor as unclaimed land.
    hill = clamp(1 + .50 * (dot(normal, float3(-.50, .58, .64)) - .64), .70, 1.16);
    float day = saturate(dot(light, float3(.2126, .7152, .0722)));
    sheetLight = lerp(.78, 1, day) * (1 + .055 * grain + .030 * fibre);
    float3 ink = lerp(FlatParchmentLand(macroAlbedo, bed), FlatParchmentWater(depth, shore, lake, riverWater), water);
    float3 snow = lerp(FlatColor(float3(.91, .90, .82)), FlatColor(float3(.80, .87, .85)), water);
    ink = lerp(ink, snow, saturate(ice) * .87);
    return lerp(ground, ink * lerp(hill, 1, water) * sheetLight, coverage);
}
#endif
