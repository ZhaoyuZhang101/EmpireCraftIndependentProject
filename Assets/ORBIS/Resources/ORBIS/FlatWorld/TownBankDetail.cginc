#ifndef ORBIS_TOWN_BANK_DETAIL
#define ORBIS_TOWN_BANK_DETAIL

float _TownBankDetail, _TownBankMetresPerTile;

// Keep the phase in the planetary frame even across the date line, high
// latitudes and a change of active settlement. The projection is fixed
// per world, including when a cropped district has a different local size.
struct TownBank
{
    float3 metres;
    float pixel;
    float dry;
    float weight;
};
TownBank TownBankSample(float3 radial,float edge,float pixelsPerTile,float weight)
{
    TownBank b;
    float span=max(1,_TownBankMetresPerTile);
    b.metres=radial*(_MapSize.x*span/6.283185307);
    b.pixel=max(length(ddx(b.metres)),length(ddy(b.metres)));
    b.dry=edge*span;
    b.weight=weight*saturate(_TownBankDetail)*smoothstep(2.652,8.84,pixelsPerTile/span);
    return b;
}

// No change to the water or buildable-area tests. Each finer octave is
// filtered out when one patch approaches a couple of pixels in the view.
float3 TownLooseEarth(TownBank b,float3 radial,float3 albedo,float water,float moisture,float sediment)
{
    float amount=b.weight*(1-water);
    [branch] if(amount<.001)return albedo;
    float3 p=b.metres;
    float patch=FlatDetailNoise(p*.82+14)-.5;
    float grit=1-smoothstep(.065,.21,b.pixel);
    float sand=1-smoothstep(.026,.095,b.pixel);
    float4 clod=FlatDetailNoiseWithGradient(p.zxy*3.24+35);
    float grain=0;
    [branch] if(sand>.001)grain=FlatDetailNoise(p.yzx*11.4+5)-.5;
    float3 tangent=_FlatSun-radial*dot(radial,_FlatSun);
    float relief=clamp(dot(clod.zwy,tangent),-1,1);
    float shore=1-smoothstep(1.4,8.8,b.dry+patch*2);
    float moist=1-smoothstep(.04,1.8,b.dry+patch*.58+(clod.x-.5)*.18);
    float chips=smoothstep(.72,.88,clod.x+grain*.22)*grit;
    float3 mineral=lerp(float3(.67,.59,.44),float3(.47,.45,.37),saturate(sediment));
    float green=saturate((albedo.g-albedo.r)*7+(albedo.g-albedo.b)*1.8);
    float3 grass=lerp(float3(.52,.48,.27),float3(.26,.44,.20),moisture);
    float flecks=smoothstep(.06,.47,patch+(.5-clod.x)*.47);
    float3 result=lerp(albedo,FlatColor(grass),green*(.12+.26*flecks));
    result=lerp(result,FlatColor(mineral),shore*(.09+chips*.36));
    float grainRelief=patch*.19+grit*((clod.x-.5)*.24+relief*.068)+grain*sand*.36;
    result*=1+grainRelief;
    result*=lerp(float3(1,1,1),float3(.77,.81,.86),moist);
    return lerp(albedo,result,amount);
}

// The far SW3 tiling describes a coastline. At walking distance, resolve
// short ripples on the same wet pixels, driven by the existing water clock.
// Reuse the packed SW3 normal and sampler with an explicit screen-space mip.
float3 TownBankRipples(TownBank b,float3 radial,float3 water,float3 light,float3 sun,
                       float2 current,float river,float waves)
{
    float amount=b.weight*saturate(waves)*_VendorWaterReady;
    [branch] if(amount<.001)return water;
    float3 east=float3(radial.z,0,-radial.x);
    east*=rsqrt(max(1e-8,dot(east,east)));
    float3 north=cross(radial,east);
    float tick=_WaterClock;
    float3 weights=FlatDetailWeights(radial);
    float footprint=b.pixel*max(_VendorLakeNormal_TexelSize.z,_VendorLakeNormal_TexelSize.w);
    float2 drift=lerp(float2(.043,.026),current*.16,river);
    float2 n=FlatDetailNormal(_VendorLakeNormal,b.metres*.287,weights,-tick*drift,
                              log2(max(1,footprint*.287)),east,north);
    // Stretch the second train differently. Coupling the phase to the long
    // ripple breaks up tiling while keeping each facet attached to the bank.
    float2 w=FlatDetailNormal(_VendorLakeNormal,b.metres*.631,weights,n*.11-tick*(drift+.034),
                              log2(max(1,footprint*.631)),east,north);
    float face=dot(n*.58+w*.42,sun.xy)+w.y*.13;
    float daylight=smoothstep(-.1,.24,sun.z);
    float lip=(1-smoothstep(.02,.34,abs(b.dry)))*(.54+.46*sin(tick*1.32+dot(b.metres,float3(.91,1.72,-1.23))));
    float gleam=smoothstep(.26,.55,face);
    float3 highlight=FlatColor(float3(.74,.89,.92))*light;
    float3 col=water*(1+face*.28+lip*.14);
    col=lerp(col,highlight,daylight*(.074*gleam+.047*lip));
    return lerp(water,col,amount);
}

#endif
