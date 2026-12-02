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

struct FlatTerritory
{
    float4 owner;   // winning tile's owner pixel (rgb ink, alpha polity id)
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
#endif
