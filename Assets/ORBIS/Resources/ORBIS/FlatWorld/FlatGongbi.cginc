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

// One softly tapered mark per lattice cell. Rotating about its own jittered centre
// keeps a changing brush direction from multiplying the absolute longitude/latitude.
float FlatGongbiStroke(float2 cell, float frequency, float2 direction, float2 footprint)
{
    float2 p = cell * frequency;
    float2 id = floor(p);
    float3 hash = frac(id.xyx * float3(.1031, .1030, .0973));
    hash += dot(hash, hash.yxz + 33.33);
    float3 seed = frac((hash.xxy + hash.yzz) * hash.zyx);
    float2 extent = float2(lerp(.20, .35, seed.z), lerp(.06, .11, seed.x));
    float2 normal = float2(-direction.y, direction.x);
    // Leave room for the tip while scattering the narrow side across the cell.
    float2 margin = .49 - (abs(direction) * extent.x + abs(normal) * extent.y * 1.5);
    float2 local = frac(p) - .5 - (seed.xy * 2 - 1) * margin;
    float2 brush = float2(dot(local, direction), dot(local, normal)) / extent;
    brush.y = (brush.y + .40 * (brush.x * brush.x - .30)) * (1 + .30 * clamp(brush.x, -1, 1));
    float ink = (1 - smoothstep(.16, 1, dot(brush, brush))) * lerp(.48, 1, seed.y);

    // Fade to the mean coverage once the projected width/length approaches two
    // pixels, including tilted surfaces where the camera's nominal zoom overstates it.
    float2 pixel = footprint * frequency / extent;
    return lerp(ink, .033, smoothstep(.40, 1, max(pixel.x, pixel.y)));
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
        float3 tint = lerp(float3(1.05, 1.0, .88), float3(.86, .93, .96), saturate(.5 + pool * 1.4));
        col *= lerp(1, tint * (1 + pool * .35), near);

        float paintedGrass = 1;
        #ifdef ORBIS_LOCAL_SURFACE
        // The local camera supplies real blades at street scale. Keep the broad soil washes underneath.
        paintedGrass -= saturate(_OrbisGrassMeshWeight);
        #endif
        [branch] if (paintedGrass > .0001)
        {
            float angle = FlatGongbiNoise(cell, .9, 3.1) * 3.14159265;
            float2 dir = float2(cos(angle), sin(angle)), normal = float2(-dir.y, dir.x);
            float2 footprint = abs(float2(dot(dx, dir), dot(dx, normal))) + abs(float2(dot(dy, dir), dot(dy, normal)));
            // At a power-of-two transition both sides sample exactly the same world lattice.
            float level = log2(max(1, pixelsPerTile / 64));
            float coarse = exp2(floor(level));
            float stroke = lerp(FlatGongbiStroke(cell, coarse, dir, footprint),
                                FlatGongbiStroke(cell, coarse * 2, dir, footprint), smoothstep(0, 1, frac(level)));
            col *= 1 - stroke * .16 * near * paintedGrass;
        }
    }
    return col;
}
#endif
