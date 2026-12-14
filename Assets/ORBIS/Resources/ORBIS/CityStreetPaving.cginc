#ifndef ORBIS_CITY_STREET_PAVING_INCLUDED
#define ORBIS_CITY_STREET_PAVING_INCLUDED

// All coordinates are metres in a fixed street or parcel frame. Input and output are sRGB.
float CityPavingHash(float2 p)
{
    float3 h = frac(float3(p.xyx) * float3(.1031, .1030, .0973));
    h += dot(h, h.yzx + 33.33);
    return frac((h.x + h.y) * h.z);
}

float CityPavingNoise(float2 p)
{
    float2 base = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(CityPavingHash(base), CityPavingHash(base + float2(1, 0)), f.x),
                lerp(CityPavingHash(base + float2(0, 1)), CityPavingHash(base + 1), f.x), f.y);
}

// Coverage of a stripe under a box filter. Thin paint and mortar lose energy gradually.
float CityPavingStripe(float d, float radius, float footprint)
{
    float halfPixel = .5 * footprint;
    return saturate((min(radius, d + halfPixel) - max(-radius, d - halfPixel)) / footprint);
}

float CityPavingBlocks(float2 uv, float2 pixel, float2 size, float joint, float uneven, float wear)
{
    float row = floor(uv.y / size.y);
    float stagger = CityPavingHash(float2(row, 19.4)) - .5;
    size.x *= 1 + uneven * .32 * stagger;
    float2 grid = uv / size;
    grid.x += frac(row * .5) + stagger * uneven;
    float tone = CityPavingHash(floor(grid)) - .5;

    // Slightly chipped corners, a dark joint and a worn bevel, with the bond fading
    // before there are fewer than two pixels per course.
    float2 edge = (.5 - abs(frac(grid) - .5)) * size;
    float d = min(min(edge.x, edge.y), edge.x + edge.y - .038 * uneven);
    float aa = max(pixel.x, pixel.y);
    float lod = 1 - smoothstep(.21, .62, max(pixel.x / size.x, pixel.y / size.y));
    float seam = CityPavingStripe(d, joint * (1 + .58 * wear), aa);
    float bevel = CityPavingStripe(d - joint - .016, .013, aa);
    return 1 + lod * (tone * (.077 + .104 * uneven) + bevel * .066 - seam * .235);
}

half3 CityPavingAlbedo(float2 uv, float2 data, half3 srgb)
{
    float2 pixel = max(fwidth(uv), .001);
    float edgeAA = max(fwidth(data.y), .002);
    float footprint = max(pixel.x, pixel.y);
    float surface = data.x;
    if (surface < .5) return srgb;

    float coarse = (CityPavingNoise(uv * .137) - .5) * (1 - smoothstep(2, 7, footprint));
    float fine = (CityPavingNoise(uv * .94) - .5) * (1 - smoothstep(.34, 1.18, footprint));
    float flecks = (CityPavingHash(floor(uv * 8.1)) - .5) * (1 - smoothstep(.038, .155, footprint));
    float wear = .65 * coarse + .35 * fine;
    float tone = 1 + .114 * coarse + .088 * fine + .075 * flecks;

    if (surface < 3.5) // packed soil, park, cultivated plots
    {
        tone += .105 * wear;
        if (surface > 2.5)
        {
            float furrow = (frac((uv.y + .08 * fine) / .82) - .5) * .82;
            tone -= .17 * CityPavingStripe(furrow, .113, pixel.y) * (1 - smoothstep(.22, .65, pixel.y));
        }
        return saturate(srgb * tone + half3(.033, .012, -.017) * coarse);
    }

    if (surface < 7.5) // setts, dressed flags, clay bricks and concrete slabs
    {
        float2 size = surface < 4.5 ? float2(.56, .35) : surface < 5.5 ? float2(.98, .61)
                    : surface < 6.5 ? float2(.46, .236) : float2(1.48, 1.19);
        float rough = surface < 4.5 ? 1.0 : surface < 5.5 ? .67 : surface < 6.5 ? .24 : .04;
        float joint = surface < 5.5 ? .016 : .009;
        uv += rough * float2(.049 * wear, .041 * fine);
        tone *= CityPavingBlocks(uv, pixel, size, joint, rough, wear);
        // Signed kerb distance, shared through mitres and curved end caps. On a walk,
        // the first course is a pale coping stone. On the road, a rain-darkened runnel.
        if (data.y > -3)
        {
            float channel = CityPavingStripe(data.y + .129, .128, edgeAA);
            float coping = CityPavingStripe(data.y - .157, .136, edgeAA);
            tone += .072 * coping - .172 * channel - .135 * CityPavingStripe(data.y - .30, .021, edgeAA);
        }
        return saturate(srgb * tone + half3(.016, .003, -.015) * fine);
    }

    if (surface < 8.5) // rutted track
    {
        float rut = abs(uv.y + .086 * wear) - .76;
        tone -= .107 * CityPavingStripe(rut, .153, pixel.y);
        tone -= .132 * smoothstep(-.70 - edgeAA, .02 + edgeAA, data.y + .28 * wear);
        return saturate(srgb * (tone + .13 * wear));
    }
    if (surface < 9.5) // transverse timber bridge decking
    {
        tone *= CityPavingBlocks(uv.yx, pixel.yx, float2(3.85, .39), .015, .4, wear);
        return saturate(srgb * tone);
    }
    if (surface < 13.5) // macadam, residential asphalt, avenues and expressways
    {
        float3 base = srgb * (tone + .055 * flecks);
        if (surface < 11.5) return saturate(base);
        float lateral = abs(uv.y);
        float highway = step(12.5, surface);
        float approach = data.y - abs(uv.x);
        float clear = smoothstep(6 + 5 * highway, 9 + 5 * highway, approach);
        float centre = CityPavingStripe(lateral - .156, .072, pixel.y);
        float dash = CityPavingStripe((frac(uv.x / 7.4) - .5) * 7.4, 1.77, pixel.x);
        dash *= 1 - smoothstep(1.45, 3.7, pixel.x);
        float lane = CityPavingStripe(lateral - 3.48, .084, pixel.y)
                   + highway * CityPavingStripe(lateral - 6.96, .084, pixel.y);
        base = lerp(base, float3(.87, .73, .43), centre * clear * .84);
        return saturate(lerp(base, float3(.87, .86, .79), lane * dash * clear * .85));
    }

    // The raised steel rails are geometry. Sleepers sit in the gravel below road level.
    float sleeper = CityPavingStripe((frac(uv.x / .731) - .5) * .731, .119, pixel.x);
    sleeper *= CityPavingStripe(uv.y, 1.42, pixel.y) * (1 - smoothstep(.215, .61, pixel.x));
    return saturate(lerp(srgb * (tone + .238 * flecks), half3(.32, .25, .19) * tone, sleeper));
}
#endif
