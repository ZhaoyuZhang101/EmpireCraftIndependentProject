#ifndef ORBIS_FLAT_GONGBI_INCLUDED
#define ORBIS_FLAT_GONGBI_INCLUDED

// The longitude lattice must fit a whole number of knots around the map;
// otherwise the last interpolated interval has a different colour at the date line.
float FlatGongbiNoise(float2 cell, float frequency, float offset)
{
    float period = max(1, round(_MapSize.x * frequency));
    float2 p = float2(cell.x * _MapSize.z * period, cell.y * frequency) + offset;
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float2 j = i + 1;
    i.x -= floor(i.x / period) * period;
    j.x -= floor(j.x / period) * period;
    float4 knots = float4(i.x, j.x, i.x, j.x) * 127.1 + float4(i.yy, j.yy) * 311.7;
    float4 pigment = frac(sin(knots) * 43758.5453);
    return lerp(lerp(pigment.x, pigment.y, f.x), lerp(pigment.z, pigment.w, f.x), f.y);
}

float3 FlatGongbiWash(float3 col, float2 cell, float pixelsPerTile, float natural)
{
    float near = smoothstep(40, 200, pixelsPerTile) * natural;
    [branch] if (near >= .001)
    {
        float2 dx, dy;
        FlatCellScreenDerivatives(cell, dx, dy);
        float cellFootprint = max(length(dx), length(dy));
        cell.x -= floor(cell.x * _MapSize.z) * _MapSize.x;

        // The still-finer washes all have zero weight once their span falls below 40 px.
        float pool = 0, weight = 0, frequency = 1.7;
        [loop] for (int o = 0; o < 6 && pixelsPerTile > 40 * frequency; o++)
        {
            float strokePx = pixelsPerTile / frequency;
            float w = smoothstep(40, 120, strokePx) * (1 - smoothstep(500, 1400, strokePx));
            [branch] if (w > 0)
            {
                w *= 1 - smoothstep(.12, .60, cellFootprint * frequency);
                pool += (FlatGongbiNoise(cell, frequency, o * 17.3) - .5) * w;
                weight += w;
            }
            frequency *= 3.1;
        }
        pool /= max(weight, 1e-3);
        // Ground washes remain continuous beneath the instanced grass.
        float3 tint = lerp(float3(1.05, 1.0, .88), float3(.86, .93, .96), saturate(.5 + pool * 1.4));
        col *= lerp(1, tint * (1 + pool * .35), near);
    }
    return col;
}
#endif
