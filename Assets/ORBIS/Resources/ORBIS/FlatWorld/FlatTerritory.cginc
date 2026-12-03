#ifndef ORBIS_FLAT_TERRITORY_INCLUDED
#define ORBIS_FLAT_TERRITORY_INCLUDED
#include "FlatSurfaceField.cginc"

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
float4 _ParchmentSelection; // hover ID, selected ID, district visibility, reserved

struct FlatTerritory
{
    float4 owner;   // winning tile's owner pixel (rgb ink, alpha polity id)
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
    float wide=max(1,round(_MapSize.x*.45)),fine=max(1,round(_MapSize.x*1.7));
    float2 p=cell*wide/_MapSize.x,q=cell*fine/_MapSize.x;
    return float2(FlatTerritoryNoise(p,wide)-.5,FlatTerritoryNoise(p+float2(0,37.2),wide)-.5)*.75+
           float2(FlatTerritoryNoise(q+float2(11.7,0),fine)-.5,FlatTerritoryNoise(q+float2(0,5.3),fine)-.5)*.30;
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

FlatTerritory FlatTerritoryAt(sampler2D owners,Texture2D cities,float2 cell)
{
    FlatTerritory t=(FlatTerritory)0;
    float2 cdx=ddx(cell),cdy=ddy(cell);
    cdx.x-=round(cdx.x/_MapSize.x)*_MapSize.x;cdy.x-=round(cdy.x/_MapSize.x)*_MapSize.x;
    t.pixelsPerTile=1/max(1e-5,max(length(cdx),length(cdy)));

    float2 p=cell+FlatTerritoryWarp(cell)-.5,base=floor(p),fr=p-base;
    float4 wx=FlatTerritoryBSpline(fr.x),wy=FlatTerritoryBSpline(fr.y);
    float here=FlatField(cell).r;
    float4 ids=-2,votes=0,cityIds=-2,cityVotes=0;
    float4 ink0=0,ink1=0,ink2=0,ink3=0;
    float total=0,cityTotal=0;
    [unroll] for(int j=0;j<4;j++)
    [unroll] for(int i=0;i<4;i++)
    {
        float2 tile=base+float2(i-1,j-1);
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
        float w=wx[i]*wy[j]*(1-sea)/(1+rise*rise);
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
    t.edge=FlatTerritoryPixels(voted?(bestW-second)/total:1);
    t.city=FlatTerritoryPixels(cityTotal>1e-4&&citySecond>0?(cityW-citySecond)/cityTotal:1);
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
    float dash=lerp(step(frac((cell.x+cell.y)*t.pixelsPerTile/9),.55),1,solid);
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
                            float pixelsPerTile, float bed, float2 slope, float depth, float shoreDistance, float riverInk)
{
    float scale = pixelsPerTile * _MapSize.x / max(_ScreenParams.y, 1);
    float mapWeight = 1 - smoothstep(34, 110, scale);
    // Once the parchment ink has faded completely, the 4x4 relief-weighted vote is invisible.
    [branch] if (_Ck3Atlas > .5 && mapWeight <= 0) return ground;

    FlatTerritory t = FlatTerritoryAt(owners, cities, cell);
    [branch] if (_Ck3Atlas < .5)
        return FlatTerritoryTint(ground, t, water, light, cell);

    float paper = 1 - smoothstep(6, 32, scale);
    float3 radial = FlatRadial(cell * _MapSize.zw);
    float footprint = max(length(ddx(radial)), length(ddy(radial)));
    float grain = (FlatDetailNoise(radial * 74) - .5) * (1 - smoothstep(.25, .8, footprint * 74));
    grain += (FlatDetailNoise(radial * 260) - .5) * .5 * (1 - smoothstep(.25, .8, footprint * 260));

    // Northwest hillshade and elevation define the printed relief even on the night side.
    float3 hillNormal = normalize(float3(-slope * (_MapSize.x / 512.0), 450));
    float hill = .80 + .30 * saturate(dot(hillNormal, float3(-.50, .58, .64)));
    float day = saturate(dot(light, float3(.2126, .7152, .0722)));
    float sheetLight = lerp(.78, 1.0, day) * (1 + .045 * grain);
    float3 landInk = lerp(FlatColor(float3(.79, .80, .71)), FlatColor(float3(.69, .62, .52)),
                          smoothstep(250, 2750, bed));
    landInk = lerp(landInk, FlatColor(float3(.89, .87, .80)), smoothstep(2700, 5500, bed));
    // The signed shoreline controls the broad coastal wash. Compress the depth range so a steep
    // shelf in a coarse world does not print a second, block-shaped coastline in the open sea.
    float offshore = smoothstep(0, clamp(_MapSize.x / 192.0, 1, 4), shoreDistance);
    float depthTone = saturate(log2(1 + max(0, depth) * .01) / 6);
    float3 seaInk = lerp(FlatColor(float3(.52, .66, .69)), FlatColor(float3(.36, .51, .58)),
                         .70 * offshore + .30 * depthTone);
    float3 sheet = lerp(landInk * hill, seaInk, water) * sheetLight;
    float3 result = lerp(ground, sheet, paper);

    // CK3's inner fill and same-hue edge grow stronger towards the boundary.
    // The distance already follows ORBIS ownership, ridges and the real shore.
    float owned = step(.5 / 255, t.owner.a) * (1 - water);
    float width = clamp(t.pixelsPerTile * .85, 3, 22);
    float band = 1 - smoothstep(0, width, t.edge);
    float outline = 1 - smoothstep(.25, 1.35, t.edge);
    float3 inkLight = lerp(light, sheetLight * hill, paper);
    float3 realm = t.owner.rgb * inkLight;
    float opacity = lerp(lerp(.24, .64, paper), .88, band);
    result = lerp(result, realm * lerp(1, lerp(.30, .70, paper), outline), owned * opacity);
    float district = (1 - smoothstep(.15, 1.05, t.city)) * smoothstep(1.8, 4, t.edge);
    result = lerp(result, realm * .52, owned * district * smoothstep(5, 14, scale) * _ParchmentSelection.z * .62);
    // Both fill and rim follow the same winning territory as the printed border at every zoom.
    float hover = t.regionId == _ParchmentSelection.x ? .50 : 0;
    float selected = t.regionId == _ParchmentSelection.y ? 1 : 0;
    float emphasis = max(hover, selected) * owned;
    float rim = 1 - smoothstep(.8, 3.2, t.edge);
    result = lerp(result, lerp(result, FlatColor(float3(1,.91,.64)), .28 + .72*rim), emphasis);
    float shore = saturate(1 - abs(water - .5) / max(fwidth(water), .001));
    result = lerp(result, FlatColor(float3(.19, .31, .33)) * sheetLight, shore * paper * .50);
    result = lerp(result, FlatColor(float3(.26, .45, .53)) * sheetLight, saturate(riverInk) * (1-water) * paper * .80);
    return lerp(ground, result, mapWeight);
}
#endif
