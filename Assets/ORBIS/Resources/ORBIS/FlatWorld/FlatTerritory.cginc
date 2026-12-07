#ifndef ORBIS_FLAT_TERRITORY_INCLUDED
#define ORBIS_FLAT_TERRITORY_INCLUDED
#include "FlatSurfaceField.cginc"
#include "FlatParchmentSurface.cginc"
#include "FlatParchmentStatus.cginc"

// Administrative-map territory ("行政图" style):
// the owner texture holds one pixel per tile, so drawing it as-is gives square blocks. Here every
// screen pixel takes a cubic B-spline vote over the 4x4 surrounding tiles (after a gentle domain warp),
// which turns the tile staircase into curved, slightly irregular borders. The vote margin between the
// winner and the runner-up falls to zero exactly on the border, so dividing it by its own screen
// derivative gives the distance to the border in pixels: that drives antialiased ink lines and the
// inner colour band. Sea tiles do not vote (the detailed coastline already draws the shore), so a realm
// fills right up to its coast without a stray line inland. Each tile's vote also fades with the height difference
// between it and the pixel (a bilateral weight), so a border near a ridge or a valley slides onto it instead of
// cutting straight across the relief. District lines only count real cities: claimed wilderness between two
// cities gives no line, so the first rings round each city do not show as boxes.
//
// City texture (optional, one pixel per tile): R,G = city index + 1 (low, high byte), B = 255 on sea.
// Unset it reads black: no district lines and every unowned tile counts as land.

float _TerritoryCityLines; // 0 = no district lines, 1 = dashed county lines, 2 = solid district lines
float _Ck3Atlas;
float4 _ParchmentSelection; // hover ID, selected ID, subdivision visibility, ParchmentLevel
float _ParchmentBorderReady;
UNITY_DECLARE_TEX2D_NOSAMPLER(_ParchmentBorderDistance);

struct FlatTerritory
{
    float4 owner;   // winning tile's owner pixel (rgb ink, alpha polity id)
    float4 wash;    // antialiased display colour and coverage; never used as an ID
    float regionId;
    float edge;     // screen pixels to the realm border (large when there is none nearby)
    float city;     // screen pixels to a district border inside the realm
    float pixelsPerTile;
};

float FlatTerritoryHash(float2 p,float period)
{
    p.x=p.x-floor(p.x/period)*period;
    return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);
}

// Value noise that repeats around the map width, so the warp has no seam at the date line.
float FlatTerritoryNoise(float2 p,float period)
{
    float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
    float a=FlatTerritoryHash(i,period),b=FlatTerritoryHash(i+float2(1,0),period);
    float c=FlatTerritoryHash(i+float2(0,1),period),d=FlatTerritoryHash(i+1,period);
    return lerp(lerp(a,b,f.x),lerp(c,d,f.x),f.y);
}

float2 FlatTerritoryWarp(float2 cell)
{
    // Analytic 3D spherical harmonics scaled by 1/cos(lat) horizontally: isotropic at all
    // latitudes, zero date-line seam, and lightweight for D3D11 FXC shader compilation.
    float3 p=FlatDetailPosition(cell);
    float2 w1=float2(
        sin(p.x*.91+p.z*.63+sin(p.y*.57))+.5*sin(p.x*1.93-p.y*1.31+p.z*1.47),
        sin(p.z*.89-p.x*.67+sin(p.y*.61))+.5*sin(p.y*1.87+p.x*1.41-p.z*1.29));
    float2 w2=float2(
        sin(p.x*3.41-p.z*2.73+p.y*2.19),
        sin(p.z*3.17+p.x*2.59-p.y*2.83));
    float cosLat=max(.22,cos((cell.y*_MapSize.w-.5)*3.141592654));
    float2 warp=w1*.24+w2*.12;
    return float2(warp.x/cosLat,warp.y);
}

// Local signed bank plane relative to the nearest visual river centerline.
// Returns float4(normalMetric.x, normalMetric.y, signedBankMetric, clipWeight).
float4 FlatRiverBoundaryCut(float2 cell, float4 river, float2 riverBank, float2 metric, bool probeNeighbor)
{
    float radius = length(river.ba);
    float centerDist = river.r + radius;
    float2 samplePos = cell;
    float4 rSample = river;
    float seamFade = 1;

    #if !defined(ORBIS_RIVER_VECTORS) && !defined(ORBIS_PREVIEW)
    [branch] if (probeNeighbor && (radius <= 1e-5 || centerDist > .55) && FlatRiverFieldReady() && !FLAT_VECTOR_FIELD)
    {
        float2 seam = floor(cell - .5) + 1;
        float2 dSeam = abs(cell - seam);
        float bestD = 8;
        float bestSeam = 1;
        if (dSeam.x < .44)
        {
            float2 px = float2(cell.x < seam.x ? seam.x + .01 : seam.x - .01, cell.y);
            float4 rx = FlatRiverBaseSample(px);
            float rRad = length(rx.ba);
            float d = rx.r + rRad;
            if (rRad > 1e-5 && d < bestD) { bestD = d; bestSeam = dSeam.x; samplePos = px; rSample = rx; }
        }
        if (dSeam.y < .44)
        {
            float2 py = float2(cell.x, cell.y < seam.y ? seam.y + .01 : seam.y - .01);
            float4 ry = FlatRiverBaseSample(py);
            float rRad = length(ry.ba);
            float d = ry.r + rRad;
            if (rRad > 1e-5 && d < bestD) { bestD = d; bestSeam = dSeam.y; samplePos = py; rSample = ry; }
        }
        radius = length(rSample.ba);
        centerDist = rSample.r + radius;
        // Fade cleanly to 0 before dSeam reaches 0.44 so tile midlines never create horizontal/vertical jumps.
        seamFade = 1 - smoothstep(.08, .36, bestSeam);
    }
    #endif

    if (radius <= 1e-5 || centerDist > .62) return 0;

    float2 tanM = normalize(rSample.ba * metric + float2(1e-12, 0));
    float2 normM = float2(-tanM.y, tanM.x);
    float signedBank = 0;
    float bankAlign = 0;
    float insideChannel = 1 - smoothstep(max(.018, radius * .60), max(.038, radius * 1.10), centerDist);

    #if defined(ORBIS_RIVER_VECTORS)
    signedBank = riverBank.x;
    bankAlign = max(insideChannel, smoothstep(.52, .85, abs(signedBank) / max(centerDist, 1e-4)));
    #elif !defined(ORBIS_PREVIEW)
    if (FLAT_VECTOR_FIELD)
    {
        signedBank = riverBank.x;
        bankAlign = max(insideChannel, smoothstep(.52, .85, abs(signedBank) / max(centerDist, 1e-4)));
    }
    else if (FlatRiverFieldReady())
    {
        const float eps = .045;
        float2 normCell = float2(normM.x / metric.x, normM.y);
        float2 erP = FlatRiverBaseEdgeRadius(samplePos + normCell * eps);
        float2 erM = FlatRiverBaseEdgeRadius(samplePos - normCell * eps);
        bool okP = erP.y > 1e-5 && erP.x < 4;
        bool okM = erM.y > 1e-5 && erM.x < 4;
        float dP = erP.x + erP.y, dM = erM.x + erM.y;
        float diff = 0;
        if (okP && okM) diff = (dP - dM) * .5;
        else if (okP) diff = dP - centerDist;
        else if (okM) diff = centerDist - dM;
        else return 0;
        float ref = max(min(centerDist, eps), 1e-4);
        // Strict perpendicularity gate prevents river spring tips/headwaters from projecting cuts past their endpoint.
        bankAlign = max(insideChannel, smoothstep(.52, .85, abs(diff) / ref));
        signedBank = abs(diff) < eps * .92 ? diff : (diff >= 0 ? centerDist : -centerDist);
    }
    else return 0;
    #else
    return 0;
    #endif

    float2 shift = cell - samplePos;
    shift.x -= round(shift.x * _MapSize.z) * _MapSize.x;
    signedBank += dot(shift * metric, normM);
    float springFade = smoothstep(.008, .022, radius);
    float distFade = 1 - smoothstep(.26, .52, abs(signedBank));
    float clipWeight = bankAlign * seamFade * springFade * distFade;
    return float4(normM, signedBank, clipWeight);
}

float4 FlatTerritoryBSpline(float t)
{
    float t2=t*t,t3=t2*t;
    return float4((1-t)*(1-t)*(1-t),3*t3-6*t2+4,-3*t3+3*t2+3*t+1,t3)/6;
}

float FlatTerritoryPixels(float margin)
{
    return margin/max(length(float2(ddx(margin),ddy(margin))),1e-5);
}

// Up to four distinct owners (and four cities) meet in a 4x4 window in practice; votes go into four slots each,
// which keeps the unrolled shader small (an all-pairs count over 16 taps made the local surface time out in the
// D3D11 compiler).
void FlatTerritoryVote(inout float4 ids,inout float4 votes,float id,float w)
{
    float4 hit=float4(ids==id);
    float4 empty=float4(ids<-1.5);
    float4 first=empty*float4(1,1-empty.x,(1-empty.x)*(1-empty.y),(1-empty.x)*(1-empty.y)*(1-empty.z));
    float4 slot=any(hit)?hit:first;
    ids=lerp(ids,id,slot);
    votes+=slot*w;
}

void FlatTerritoryTopTwo(float4 votes,out float best,out float second,out float4 pick)
{
    best=max(max(votes.x,votes.y),max(votes.z,votes.w));
    pick=float4(votes>=best);
    pick*=float4(1,1-pick.x,(1-pick.x)*(1-pick.y),(1-pick.x)*(1-pick.y)*(1-pick.z));
    float4 rest=votes*(1-pick);
    second=max(max(rest.x,rest.y),max(rest.z,rest.w));
}

// The runner identifies the other colour for subpixel blending.
float4 FlatTerritoryRunner(float4 votes,float second,float4 winner)
{
    float4 pick=float4(votes==second)*(1-winner);
    return pick*float4(1,1-pick.x,(1-pick.x)*(1-pick.y),(1-pick.x)*(1-pick.y)*(1-pick.z));
}

float FlatParchmentEdgePixels(float margin,float winner)
{
    // For adjacent pixels with vote margins a,b, their separation in the signed
    // field is |a-b| for a shared winner and a+b across a real border. A change
    // of runner-up inside one realm must never count as a change of side.
    float2 difference=abs(float2(ddx(margin),ddy(margin)));
    float square=margin*margin;
    float2 squareStep=abs(float2(ddx(square),ddy(square)));
    // |a²-b²| / |a-b| gives a+b on both lanes. At equal margins the sum is 2a.
    float2 sum=(squareStep+2e-5*margin)/(difference+1e-5);
    float2 crossing=step(.5,abs(float2(ddx(winner),ddy(winner))));
    return margin/max(length(lerp(difference,sum,crossing)),1e-5);
}
#include "FlatParchmentThemes.cginc"

FlatTerritory FlatTerritoryAt(sampler2D owners,Texture2D cities,float2 cell,float4 river,float2 riverBank,float riverInk)
{
    FlatTerritory t=(FlatTerritory)0;
    float cosLat=max(.08,cos((cell.y*_MapSize.w-.5)*3.141592654));
    float2 cdx=ddx(cell),cdy=ddy(cell);
    cdx.x-=round(cdx.x/_MapSize.x)*_MapSize.x;cdy.x-=round(cdy.x/_MapSize.x)*_MapSize.x;
    float2 metric=float2(cosLat,1);
    float metricPixel=max(length(cdx*metric),length(cdy*metric));
    t.pixelsPerTile=1/max(1e-5,metricPixel);

    float riverRad=length(river.ba);
    float riverDist=riverRad>1e-5?river.r+riverRad:8;
    // Fade warpMask to 1.0 strictly inside FlatRiverCurves.FieldMargin (0.30) so tile boundaries never teleport!
    float warpMask=smoothstep(.04,.22,riverDist)*(1-saturate(riverInk*2.5));
    float4 riverCut=FlatRiverBoundaryCut(cell,river,riverBank,metric,false);
    float aaRiver=clamp(metricPixel*.75,.006,.08);
    float bankSide=smoothstep(-aaRiver,aaRiver,riverCut.z);

    float2 p=cell+FlatTerritoryWarp(cell)*warpMask-.5,base=floor(p),fr=p-base;
    float4 wx=FlatTerritoryBSpline(fr.x),wy=FlatTerritoryBSpline(fr.y);
    float here=FlatField(cell).r;
    float4 ids=-2,votes=0,cityIds=-2,cityVotes=0;
    float4 ink0=0,ink1=0,ink2=0,ink3=0;
    float total=0,cityTotal=0;
    [unroll] for(int j=0;j<4;j++)
    [unroll] for(int i=0;i<4;i++)
    {
        float2 tileRaw=base+float2(i-1,j-1);
        float2 tile=tileRaw;
        tile.x-=floor(tile.x/_MapSize.x)*_MapSize.x;
        tile.y=clamp(tile.y,0,_MapSize.y-1);
        float2 tileUV=(tile+.5)*_MapSize.zw;
        float4 o=tex2Dlod(owners,float4(tileUV,0,0));
        float4 c=cities.Load(int3((int2)tile,0));
        float id=round(o.a*255),cityId=round(c.r*255)+round(c.g*255)*256;
        float sea=step(.5,c.b)*step(id,.5);
        // Low byte zero is always unclaimed. District data is linear, with its sea flag in B's high bit.
        if (_Ck3Atlas > .5 && id > 0)
            id += 255 * (round(c.a*255) + 256 * (round(c.b*255) - 128*step(.5,c.b)));
        float rise=(FlatVisualSample(float4(tileUV,0,0)).r-here)/160;
        float w=wx[i]*wy[j]*(1-sea)*lerp(.12,1.0,1.0/(1.0+rise*rise));
        if(riverCut.w>.001)
        {
            float tileSigned=riverCut.z+dot((tileRaw+.5-cell)*metric,riverCut.xy);
            float tilePlus=smoothstep(-.05,.05,tileSigned-.003);
            w*=lerp(1,max(1e-5,lerp(1-tilePlus,tilePlus,bankSide)),riverCut.w);
        }
        if(w>0)
        {
            float4 before=ids;
            FlatTerritoryVote(ids,votes,id,w);
            float4 placed=float4(ids!=before);
            ink0=lerp(ink0,o,placed.x);ink1=lerp(ink1,o,placed.y);ink2=lerp(ink2,o,placed.z);ink3=lerp(ink3,o,placed.w);
            total+=w;
            if(cityId>.5){FlatTerritoryVote(cityIds,cityVotes,cityId,w);cityTotal+=w;}
        }
    }
    float bestW,second,cityW,citySecond;float4 pick,cityPick;
    FlatTerritoryTopTwo(votes,bestW,second,pick);
    FlatTerritoryTopTwo(cityVotes,cityW,citySecond,cityPick);
    bool voted=total>1e-4;
    t.owner=voted?ink0*pick.x+ink1*pick.y+ink2*pick.z+ink3*pick.w:0;
    t.regionId=voted?dot(ids,pick):0;
    float margin=voted?(bestW-second)/total:1;
    float cityMargin=cityTotal>1e-4&&citySecond>0?(cityW-citySecond)/cityTotal:1;
    [branch] if (_Ck3Atlas>.5)
    {
        float edge=FlatParchmentEdgePixels(margin,t.regionId);
        float cityEdge=FlatParchmentEdgePixels(cityMargin,dot(cityIds,cityPick));
        t.edge=voted && second>0 ? edge : 1e5;
        t.city=cityTotal>1e-4 && citySecond>0 ? cityEdge : 1e5;
        float4 rival=FlatTerritoryRunner(votes,second,pick);
        float4 other=ink0*rival.x+ink1*rival.y+ink2*rival.z+ink3*rival.w;
        float blend=second>0 ? .5*(1-smoothstep(0,.85,t.edge)) : 0;
        float a=step(.5/255,t.owner.a)*(1-blend),b=step(.5/255,other.a)*blend;
        t.wash=float4((a*t.owner.rgb+b*other.rgb)/max(a+b,1e-5),a+b);
    }
    else
    {
        t.edge=FlatTerritoryPixels(margin);
        t.city=FlatTerritoryPixels(cityMargin);
    }
    return t;
}

// Paints the territory over the lit ground: land fades to a warm paper tone that keeps the relief,
// owned land takes a light wash of its realm colour that deepens along the inside of the border,
// realm borders get a dark ink line, districts a thin line of the realm's darker shade, and the
// coast a fine slate line.
float3 FlatTerritoryTint(float3 ground,FlatTerritory t,float water,float3 light,float2 cell)
{
    const float3 lumW=float3(.2126,.7152,.0722);
    float land=saturate(1-water);
    float owned=step(.5/255,t.owner.a)*land;
    float L=max(.04,dot(light,lumW));
    float g=dot(ground,lumW);
    float3 paper=g*FlatColor(float3(1.07,1.0,.84))*1.06;
    ground=lerp(ground,paper,.48*land);

    float hill=saturate((g/(L*.55)-.62)/.66);
    float3 ink=t.owner.rgb*L*lerp(.80,1.10,hill);
    float band=exp(-max(t.edge,0)/clamp(t.pixelsPerTile*1.1,5,36));
    ground=lerp(ground,ink,(.80+.14*band)*owned);

    float apart=saturate(t.edge-2.2);
    float solid=step(1.5,_TerritoryCityLines);
    float dashCos=max(.08,cos((cell.y*_MapSize.w-.5)*3.141592654));
    float dash=lerp(step(frac((cell.x*dashCos+cell.y)*t.pixelsPerTile/9),.55),1,solid);
    float district=saturate(lerp(.95,1.15,solid)+.5-abs(t.city))*dash*apart*owned*step(.5,_TerritoryCityLines);
    ground=lerp(ground,t.owner.rgb*L*.38,district*lerp(.55,.72,solid));

    float coast=saturate(1-abs(water-.5)/max(fwidth(water)*1.6,1e-4));
    ground=lerp(ground,FlatColor(float3(.20,.24,.26))*L,coast*.55);

    float border=saturate(1.35-abs(t.edge))*(1-water*.85);
    return lerp(ground,FlatColor(float3(.18,.13,.10))*L,border);
}

// The atlas uses the terrain's geographic coordinates and the live territory vote.
// Scale is the number of viewport heights in one equatorial circumference.
float3 FlatPoliticalSurface(float3 ground, sampler2D owners, Texture2D cities, float water, float3 light, float2 cell,
                            float pixelsPerTile, float bed, float2 slope, float depth, float shoreDistance, float riverInk,
                            float3 macroAlbedo, float lake, float riverWater, float ice, float4 terrainRelief, out float paperCoverage,
                            float4 river, float2 riverBank)
{
    paperCoverage = 0;
    float scale = pixelsPerTile * _MapSize.x / max(_ScreenParams.y, 1);
    // The local surface spans the live globe-to-city path. Geometry and colour share its camera viewport.
    #ifdef ORBIS_LOCAL_PROJECTION
    if (_ParchmentProjection.x > 0) scale = _ParchmentProjection.x;
    #endif
    float mapWeight = 1 - smoothstep(34, 110, scale);
    // Once the parchment ink has faded completely, the 4x4 relief-weighted vote is invisible.
    [branch] if (_Ck3Atlas > .5 && mapWeight <= 0) return ground;

    FlatTerritory t = (FlatTerritory)0;
    [branch] if (_Ck3Atlas < .5 || _ParchmentTheme.x < .5) t = FlatTerritoryAt(owners, cities, cell, river, riverBank, riverInk);
    [branch] if (_Ck3Atlas < .5)
        return FlatTerritoryTint(ground, t, water, light, cell);

    float phase = 1 - smoothstep(6, 32, scale);
    #ifdef ORBIS_LOCAL_PROJECTION
    if (_ParchmentProjection.x > 0) phase = _ParchmentProjection.y;
    #endif
    float paper, sheetLight, hill;
    float3 result = FlatParchmentSheet(ground, phase, cell, light, macroAlbedo, bed, slope, water,
                                      depth, shoreDistance, lake, riverWater, ice, paper, sheetLight, hill);
    paperCoverage = paper * mapWeight;
    [branch] if (_ParchmentTheme.x > .5)
    {
        result = FlatParchmentThemeWash(result, cell, water, riverInk, river, riverBank, light, terrainRelief, paper, sheetLight, hill, _ParchmentSelection.xy);
        return lerp(ground, result, mapWeight);
    }

    // The vote preserves the fine shape. The geodesic field supplies a wider independent wash;
    // the detailed signed coastline joins it as the camera approaches the physical terrain.
    float owned = t.wash.a * (1 - water);
    float band = 1 - smoothstep(0, clamp(t.pixelsPerTile * .75, 2, 15), t.edge);
    [branch] if (_ParchmentBorderReady>.5)
    {
        float distance = FlatPresentationSample(_ParchmentBorderDistance,cell*_MapSize.zw,0).r;
        band = max(band, .80 * (1 - smoothstep(.06, 1, distance)));
    }
    float coastBand = (1 - smoothstep(.02, 1.4, abs(shoreDistance))) * smoothstep(5, 24, scale);
    band = max(band, .76 * coastBand);
    float3 realm = FlatParchmentRealm(t.wash.rgb, light, terrainRelief, paper, sheetLight, hill);
    float opacity = lerp(lerp(.24, .64, paper), .88, band);
    result = lerp(result, realm * lerp(1, .75, band), owned * opacity);

    // In a domain, subdivisions are the focused lord's direct vassals. An imperial legal
    // core contains kingdom titles; directly held realms and kingdom titles contain cities.
    float level = _ParchmentSelection.w;
    bool domain = level == 0, citiesLevel = level == 2, legalEmpire = level == 3;
    float outerWidth = citiesLevel ? .75 : (domain || legalEmpire ? 1.55 : 1.12);
    float outline = 1 - smoothstep(max(0,outerWidth-.75), outerWidth+.45, t.edge);
    result = lerp(result, realm * lerp(.36, .56, paper), owned * outline * .92);
    float division = 1 - smoothstep(.12, domain ? 1.35 : .90, t.city);
    // Legal subdivisions use paired fine strokes. Actual vassals keep one solid stroke,
    // while the finer individual city boundaries emerge at the next zoom interval.
    if (legalEmpire) division = 1 - smoothstep(.12, .83, abs(t.city - 1.05));
    float divisionScale = domain || legalEmpire ? smoothstep(3.5, 10, scale) : smoothstep(9, 22, scale);
    division *= smoothstep(outerWidth+.5, outerWidth+2.7, t.edge) * divisionScale * _ParchmentSelection.z;
    result = lerp(result, realm * .42, owned * division * (domain || legalEmpire ? .70 : .50));

    // Hover gives a narrow bright stroke; a selected region also receives a wider gold rim
    // and a quiet fill. On an island both can follow the detailed coast up to the water mask.
    float coastPixels = abs(shoreDistance) / max(length(float2(ddx(shoreDistance),ddy(shoreDistance))),.0001);
    float interactiveEdge = min(t.edge,coastPixels);
    result = FlatParchmentStatus(result, t.regionId, interactiveEdge, owned, sheetLight);
    float hovered = t.regionId>0 && t.regionId==_ParchmentSelection.x ? 1 : 0;
    float selected = t.regionId>0 && t.regionId==_ParchmentSelection.y ? 1 : 0;
    float hoverRim = hovered * (1-smoothstep(.30,1.85,interactiveEdge));
    float selectionRim = selected * (1-smoothstep(.85,3.30,interactiveEdge));
    result = lerp(result, FlatColor(float3(.98,.94,.80)), owned * hoverRim * .78);
    result = lerp(result, FlatColor(float3(1,.85,.49)), owned * (.14*selected + .78*selectionRim));
    float shore = saturate(1 - abs(water - .5) / max(fwidth(water), .001));
    result = lerp(result, FlatColor(float3(.19, .31, .33)) * sheetLight, shore * paper * .50);
    result = lerp(result, FlatColor(float3(.26, .45, .53)) * sheetLight, saturate(riverInk) * (1-water) * paper * .80);
    return lerp(ground, result, mapWeight);
}
#endif
