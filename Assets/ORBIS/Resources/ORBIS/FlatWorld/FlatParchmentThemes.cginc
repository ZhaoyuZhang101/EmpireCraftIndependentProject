#ifndef ORBIS_FLAT_PARCHMENT_THEMES
#define ORBIS_FLAT_PARCHMENT_THEMES

// x: political / ground / thematic, y: palette row width, z: number of city slots.
float4 _ParchmentTheme;
Texture2D _ParchmentDistricts;
Texture2D _ParchmentThemeColors;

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

float3 FlatParchmentThemeWash(float3 sheet, float2 cell, float water, float riverInk, float3 light, float4 relief,
                              float paper, float sheetLight, float hill, float2 selection)
{
    float2 cdx, cdy;
    FlatCellScreenDerivatives(cell, cdx, cdy);
    float cosLat = max(.08, cos((cell.y * _MapSize.w - .5) * 3.141592654));
    float2 metricStep = max(abs(cdx), abs(cdy)) * float2(cosLat, 1);
    float edge = clamp(max(metricStep.x, metricStep.y) * .85, .014, .44);
    [branch] if (_ParchmentTheme.x < 1.5 || _ParchmentTheme.y < 1 || water >= 1) return sheet;
    // Gentle spherical organic undulation breaks straight grid edges inland while staying
    // pinned cleanly along river channels and well inside every tile centre for accurate picking.
    float2 warpedCell = cell + FlatTerritoryWarp(cell) * (.30 * (1 - saturate(riverInk * 2.5)));
    float2 p = warpedCell - .5, f = frac(p);
    int2 tile = (int2)floor(p);
    float4 a = FlatParchmentDistrictColor(tile);
    float4 b = FlatParchmentDistrictColor(tile + int2(1,0));
    float4 c = FlatParchmentDistrictColor(tile + int2(0,1));
    float4 d = FlatParchmentDistrictColor(tile + 1);
    // Four city samples define a continuous region boundary. Accumulating by category
    // rounds three-against-one corners while preserving the middle of every held tile.
    float4 weights = float4((1-f.x)*(1-f.y), f.x*(1-f.y), (1-f.x)*f.y, f.x*f.y);
    float4 categories = float4(a.a,b.a,c.a,d.a);
    float4 votes = float4(dot(weights, 1-step(.5, abs(categories-a.a))),
                          dot(weights, 1-step(.5, abs(categories-b.a))),
                          dot(weights, 1-step(.5, abs(categories-c.a))),
                          dot(weights, 1-step(.5, abs(categories-d.a))));
    float best = max(max(votes.x,votes.y), max(votes.z,votes.w));
    float category = votes.x == best ? a.a : votes.y == best ? b.a : votes.z == best ? c.a : d.a;
    float4 others = votes * step(.5, abs(categories-category));
    float second = max(max(others.x,others.y), max(others.z,others.w));
    // Exact analytical screen-space gradient of the bilinear vote margin keeps border widths
    // uniform in screen pixels across latitudes and orientations with zero extra ddx/ddy barriers.
    float4 winMask = 1-step(.5, abs(categories-category));
    float2 cellGrad = 2 * float2((winMask.y - winMask.x) * (1 - f.y) + (winMask.w - winMask.z) * f.y,
                                 (winMask.z - winMask.x) * (1 - f.x) + (winMask.w - winMask.y) * f.x);
    float marginStep = max(length(float2(dot(cellGrad, cdx), dot(cellGrad, cdy))), 1e-5);
    float aaMargin = second > 0 ? clamp(marginStep * .95, .014, .44) : edge;
    float4 visible = weights * (1-smoothstep(0, aaMargin, best-votes));
    float total = dot(visible, 1);
    float painted = dot(visible, step(.5, categories));
    float coverage = painted / max(total, .0001);
    float3 rgb = (a.rgb*visible.x + b.rgb*visible.y + c.rgb*visible.z + d.rgb*visible.w) / max(painted, .0001);
    float borderPixels = second > 0 ? (best - second) / marginStep : 1e5;
    float border = 1-smoothstep(.35, 1.55, borderPixels);
    float3 ink = FlatParchmentRealm(FlatColor(rgb), light, relief, paper, sheetLight, hill);
    ink *= 1 - .21 * border;
    float highlight = category > 0 && (category == selection.x || category == selection.y) ? 1 : 0;
    ink = lerp(ink, FlatColor(float3(.98,.83,.53)) * sheetLight, highlight * (.07 + .43 * border));
    return lerp(sheet, ink, coverage * (1-water) * lerp(.68,.86,paper));
}
#endif
