#ifndef ORBIS_FLAT_PARCHMENT_THEMES
#define ORBIS_FLAT_PARCHMENT_THEMES

// x: political / ground / thematic, y: palette row width, z: number of slots.
float4 _ParchmentTheme;
Texture2D _ParchmentDistricts;
Texture2D _ParchmentThemeColors;

// High-resolution pre-baked Earth global province map (8192x4096: CK3 Eurasia + EU5 Rest-of-World + Polar).
// Stored in TextureFormat.RG16 (2 bytes/px = 16-bit slot index) with Chamfer-8 coastal/lake dilation so every
// land pixel, coast, island and antimeridian crossing satisfies all-4-corners valid with zero procedural warp.
Texture2D _EarthCk3Crop;
float4 _EarthCk3Bounds; // xy = (u0, v0), zw = (uSpan, vSpan)
float4 _EarthCk3Size;   // xy = (cropW, cropH), zw = (1/cropW, 1/cropH)

float4 FlatParchmentDistrictColor(int2 tile)
{
    int width = (int)_MapSize.x;
    tile.x = (tile.x % width + width) % width;
    tile.y = clamp(tile.y, 0, (int)_MapSize.y - 1);
    uint4 bytes = (uint4)round(_ParchmentDistricts.Load(int3(tile, 0)) * 255);
    uint city = bytes.x | (bytes.y << 8) | (bytes.z << 16) | (bytes.w << 24);
    // The native district raster stores -1 on unheld land and water.
    if (city >= (uint)_ParchmentTheme.z) return 0;
    uint stride = (uint)_ParchmentTheme.y;
    return _ParchmentThemeColors.Load(int3(city % stride, city / stride, 0));
}

uint FlatEarthCk3Slot(int2 hrTile)
{
    int cw = (int)_EarthCk3Size.x;
    int ch = (int)_EarthCk3Size.y;
    if (_EarthCk3Bounds.z >= .999) hrTile.x = (hrTile.x % cw + cw) % cw;
    else hrTile.x = clamp(hrTile.x, 0, cw - 1);
    hrTile.y = clamp(hrTile.y, 0, ch - 1);
    uint2 bytes = (uint2)round(_EarthCk3Crop.Load(int3(hrTile, 0)).xy * 255);
    return bytes.x | (bytes.y << 8);
}

float4 FlatParchmentPaletteColor(uint slot)
{
    if (slot == 0 || slot >= (uint)_ParchmentTheme.z) return 0;
    uint stride = (uint)_ParchmentTheme.y;
    return _ParchmentThemeColors.Load(int3(slot % stride, slot / stride, 0));
}

float4 FlatParchmentTileVisual(int2 tile)
{
    float2 t = (float2)tile;
    t.x -= floor(t.x * _MapSize.z) * _MapSize.x;
    t.y = clamp(t.y, 0, _MapSize.y - 1);
    return FlatVisualSample(float4((t + .5) * _MapSize.zw, 0, 0));
}

float3 FlatParchmentThemeWash(float3 sheet, float2 cell, float water, float riverInk, float4 river, float2 riverBank,
                              float3 light, float4 relief, float paper, float sheetLight, float hill, float2 selection)
{
    float2 cdx, cdy;
    FlatCellScreenDerivatives(cell, cdx, cdy);
    float cosLat = max(.08, cos((cell.y * _MapSize.w - .5) * 3.141592654));
    float2 metric = float2(cosLat, 1);
    float2 metricStep = max(abs(cdx), abs(cdy)) * metric;
    float metricPixel = max(metricStep.x, metricStep.y);
    float edge = clamp(metricPixel * .85, .014, .44);
    [branch] if (_ParchmentTheme.x < 1.5 || _ParchmentTheme.y < 1 || water >= 1) return sheet;

    float4 a = 0, b = 0, c = 0, d = 0;
    float2 f = 0, vdx = cdx, vdy = cdy;
    float4 riverMatch = 1, finalMatch = 1, riverCut = 0;
    bool useEarth = false;

    [branch] if (_EarthCk3Size.x > .5)
    {
        float2 uv = float2(frac(cell.x * _MapSize.z), saturate(cell.y * _MapSize.w));
        float2 hrCell = (uv - _EarthCk3Bounds.xy) / max(_EarthCk3Bounds.zw, 1e-6) * _EarthCk3Size.xy;
        bool fullLon = _EarthCk3Bounds.z >= .999;
        if ((fullLon || (hrCell.x >= 0.5 && hrCell.x <= _EarthCk3Size.x - 0.5)) &&
            hrCell.y >= 0.5 && hrCell.y <= _EarthCk3Size.y - 0.5)
        {
            float2 hp = hrCell - .5;
            int2 hBase = (int2)floor(hp);
            uint sA = FlatEarthCk3Slot(hBase);
            uint sB = FlatEarthCk3Slot(hBase + int2(1, 0));
            uint sC = FlatEarthCk3Slot(hBase + int2(0, 1));
            uint sD = FlatEarthCk3Slot(hBase + int2(1, 1));
            if (sA > 0 && sB > 0 && sC > 0 && sD > 0)
            {
                a = FlatParchmentPaletteColor(sA);
                b = FlatParchmentPaletteColor(sB);
                c = FlatParchmentPaletteColor(sC);
                d = FlatParchmentPaletteColor(sD);
                f = frac(hp);
                float2 hrScale = (_MapSize.zw / max(_EarthCk3Bounds.zw, 1e-6)) * _EarthCk3Size.xy;
                vdx = cdx * hrScale;
                vdy = cdy * hrScale;
                useEarth = true;
            }
        }
    }

    [branch] if (!useEarth)
    {
        // WarpMask fades cleanly to 1.0 strictly inside FlatRiverCurves.FieldMargin (0.30) so crossing
        // river-atlas tile boundaries never teleports warpedCell or produces horizontal/vertical shears.
        float riverRad = length(river.ba);
        float riverDist = riverRad > 1e-5 ? river.r + riverRad : 8;
        float warpMask = smoothstep(.04, .22, riverDist) * (1 - saturate(riverInk * 2.5));
        float2 warpedCell = cell + FlatTerritoryWarp(cell) * (.52 * warpMask);
        float2 p = warpedCell - .5;
        f = frac(p);
        int2 tile = (int2)floor(p);

        a = FlatParchmentDistrictColor(tile);
        b = FlatParchmentDistrictColor(tile + int2(1, 0));
        c = FlatParchmentDistrictColor(tile + int2(0, 1));
        d = FlatParchmentDistrictColor(tile + 1);
        float4 procCats = float4(a.a, b.a, c.a, d.a);

        [branch] if (any(abs(procCats - a.a) > .5))
        {
            float here = FlatField(lerp(cell, warpedCell, .5)).r;
            float4 va = FlatParchmentTileVisual(tile);
            float4 vb = FlatParchmentTileVisual(tile + int2(1, 0));
            float4 vc = FlatParchmentTileVisual(tile + int2(0, 1));
            float4 vd = FlatParchmentTileVisual(tile + 1);
            float4 isWater = step(.01, float4(va.g, vb.g, vc.g, vd.g)) * step(procCats, .5);
            float4 rise = (float4(va.r, vb.r, vc.r, vd.r) - here) / 260.0;
            // Bounded bilateral elevation weight smoothly hugs ridges/foothills without tile-seam stair teeth.
            float4 reliefW = (1 - isWater) * lerp(.35, 1.0, 1.0 / (1.0 + rise * rise));

            riverCut = FlatRiverBoundaryCut(cell, river, riverBank, metric, true);
            if (riverCut.w > .001)
            {
                float2 baseCenter = (float2)tile + .5 - cell;
                float4 tileSigned = float4(
                    riverCut.z + dot((baseCenter + float2(0, 0)) * metric, riverCut.xy),
                    riverCut.z + dot((baseCenter + float2(1, 0)) * metric, riverCut.xy),
                    riverCut.z + dot((baseCenter + float2(0, 1)) * metric, riverCut.xy),
                    riverCut.z + dot((baseCenter + float2(1, 1)) * metric, riverCut.xy));
                float aaRiver = clamp(metricPixel * .75, .006, .08);
                float bankSide = smoothstep(-aaRiver, aaRiver, riverCut.z);
                float4 tilePlus = smoothstep(-.05, .05, tileSigned - .003);
                float4 match = lerp(1 - tilePlus, tilePlus, bankSide);
                riverMatch = lerp(1, max(1e-5, match), riverCut.w);
            }
            finalMatch = riverMatch * max(1e-4, reliefW);
        }
    }

    float4 categories = float4(a.a, b.a, c.a, d.a);
    float4 weights = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y);
    float4 weighted = weights * finalMatch;
    float wSum = max(dot(weighted, 1), 1e-5);
    float4 nw = weighted / wSum;
    float4 votes = float4(dot(nw, 1 - step(.5, abs(categories - a.a))),
                          dot(nw, 1 - step(.5, abs(categories - b.a))),
                          dot(nw, 1 - step(.5, abs(categories - c.a))),
                          dot(nw, 1 - step(.5, abs(categories - d.a))));
    float best = max(max(votes.x, votes.y), max(votes.z, votes.w));
    float category = votes.x == best ? a.a : votes.y == best ? b.a : votes.z == best ? c.a : d.a;
    float4 others = votes * step(.5, abs(categories - category));
    float second = max(max(others.x, others.y), max(others.z, others.w));

    // Exact analytical screen-space gradient of the renormalized vote margin (quotient rule):
    // immune to ddx/ddy quad spikes near river atlas seams, headwater springs and steep cliffs!
    float4 winMask = 1 - step(.5, abs(categories - category));
    float4 dWdx = float4(-(1 - f.y), (1 - f.y), -f.y, f.y) * finalMatch;
    float4 dWdy = float4(-(1 - f.x), -f.x, (1 - f.x), f.x) * finalMatch;
    float winRatio = dot(nw, winMask);
    float2 cellGrad = 2 * float2(
        (dot(dWdx, winMask) - winRatio * dot(dWdx, 1)) / wSum,
        (dot(dWdy, winMask) - winRatio * dot(dWdy, 1)) / wSum);
    float marginStep = max(length(float2(dot(cellGrad, vdx), dot(cellGrad, vdy))), 1e-5);
    float aaMargin = second > 0 ? clamp(marginStep * .92, .012, .44) : edge;
    float4 visible = nw * (1 - smoothstep(0, aaMargin, best - votes));
    float total = dot(visible, 1);
    float painted = dot(visible, step(.5, categories));
    float coverage = painted / max(total, .0001);
    float3 rgb = (a.rgb * visible.x + b.rgb * visible.y + c.rgb * visible.z + d.rgb * visible.w) / max(painted, .0001);
    float borderPixels = second > 0 ? (best - second) / marginStep : 1e5;
    if (!useEarth && riverCut.w > .5 && second > 0)
    {
        float oppDiff = dot(1 - riverMatch, 1 - winMask);
        if (oppDiff > .25)
            borderPixels = min(borderPixels, abs(riverCut.z) / max(metricPixel, 1e-5));
    }
    float ck3Crisp = (1 - smoothstep(.18, 1.15, borderPixels)) * lerp(.48, 1.0, smoothstep(3.2, 0.45, max(length(vdx), length(vdy))));
    float border = useEarth ? ck3Crisp : (1 - smoothstep(.35, 1.55, borderPixels));
    float3 ink = FlatParchmentRealm(FlatColor(rgb), light, relief, paper, sheetLight, hill);
    ink *= 1 - (useEarth ? .30 : .23) * border;
    float highlight = category > 0 && (category == selection.x || category == selection.y) ? 1 : 0;
    ink = lerp(ink, FlatColor(float3(.98, .83, .53)) * sheetLight, highlight * (.07 + .43 * border));
    return lerp(sheet, ink, coverage * (1 - water) * lerp(.68, .86, paper));
}
#endif
