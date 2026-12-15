#ifndef ORBIS_FLAT_PRECIPITATION
#define ORBIS_FLAT_PRECIPITATION

#include "FlatVegetationWind.cginc"
#include "FlatCycloneWind.cginc"

struct FlatPrecipitation
{
    float rain, streak, spray, ripple, flake;
};

// The regional pair is preserved at low zoom. In streets, draw a blend
// of two fixed geographic lattices, never a lattice that moves with the wheel.
// A fine lattice becomes the next coarse one with the same salt and clock.
float2 FlatDropGrid(float2 cell,float spacing,float salt,inout float latitudeScale,out float countX)
{
    float2 count=max(1,floor(_MapSize.xy*spacing+.5));
    float2 q=cell*_MapSize.zw*count+salt;
    [branch] if(spacing>=3)
    {
        // All points in a row need the *same* wrap count. Sampling the
        // latitude of each fragment here would shear the seeded impacts.
        float row=(floor(q.y)-salt+.5)/count.y;
        count.x=max(1,floor(count.x*FlatArtworkLatitudeScale(saturate(row))+.5));
        q.x=cell.x*_MapSize.z*count.x+salt;
        latitudeScale=1;
    }
    countX=count.x;
    return q;
}

// Each event owns a geographic footprint. The drop approaches its own impact
// point, then the same event opens a ring or throws spray at that point.
float3 FlatRainEvent(float2 cell,float spacing,float salt,float speed,float2 wind,float2 rimLight,
                     float latitudeScale,float pixelsPerTile,float rain)
{
    float countX;
    float2 q=FlatDropGrid(cell,spacing,salt,latitudeScale,countX);
    q.x+=frac(floor(q.y)*.618034)*.85;
    float2 id=floor(q);
    id.x-=floor(id.x/countX)*countX;
    float cycle=_SkyClock*speed+FlatDetailHash(float3(id,salt));
    float phase=frac(cycle);
    float3 eventID=float3(id,fmod(floor(cycle),1024.0)+salt);
    float lottery=FlatDetailHash(eventID+41.9);
    float active=smoothstep(.98-rain*.90,1.02-rain*.90,lottery);
    float2 landing=float2(.27+.46*FlatDetailHash(eventID+13.4),.21+.19*FlatDetailHash(eventID+28.7));
    float2 p=frac(q)-landing;
    p.y/=latitudeScale;

    // East/north wind displaces the drop downwind during descent. Projected
    // vertical height shortens as the drop reaches the surface.
    float2 lift=float2(0,.40)-wind*.135;
    float fall=saturate(phase/.57);
    float2 head=lift*(1-fall*fall);
    float2 tail=lift*min(fall*fall,.18+.46*rain);
    float detail=smoothstep(54,112,pixelsPerTile);
    float pixel=spacing/max(1,pixelsPerTile);
    // Keep the head, impact and ring at their original world positions.
    // Bound only the exposure trail and its optical width on screen.
    tail*=lerp(1,min(1,(8+10*rain)*pixel/max(.0001,length(tail))),detail);
    float2 delta=p-head;
    float along=saturate(dot(delta,tail)/max(.00001,dot(tail,tail)));
    float aa=clamp(.62*pixel,.006,.095);
    float lineScale=lerp(1,min(1,31*pixel),detail);
    float distanceToDrop=length(delta-tail*along);
    float streak=(1-smoothstep(.010*lineScale,.016*lineScale+aa,distanceToDrop))*(1-along*.76);
    streak*=smoothstep(.01,.14,fall)*(1-smoothstep(.55,.575,phase));

    float age=saturate((phase-.57)/.43);
    float impact=smoothstep(.56,.59,phase)*(1-smoothstep(.35,1,age));
    float radius=lerp(.016,.16,age*(1.50-.50*age));
    float2 ringPoint=p*float2(1,1.12);
    float radialDistance=length(ringPoint);
    float litArc=smoothstep(-.65,.75,dot(ringPoint,rimLight)/max(.012,radialDistance));
    float ring=1-smoothstep(.009*lineScale,.012*lineScale+aa,abs(radialDistance-radius));
    float echo=1-smoothstep(.006*lineScale,.009*lineScale+aa,abs(radialDistance-radius*.57));
    ring=(ring+echo*.23*smoothstep(.3,.6,age))*(.18+.82*litArc);
    float2 ejecta=float2(radius*.65,age*(1-age)*.27);
    float spray=1-smoothstep(.014*lineScale,.022*lineScale+aa,length(float2(abs(p.x),p.y)-ejecta));
    return float3(streak,spray*impact*(1-age),ring*impact)*active;
}

float FlatSnowEvent(float2 cell,float spacing,float salt,float2 wind,float latitudeScale,float pixelsPerTile,float snow)
{
    float countX;
    float2 q=FlatDropGrid(cell,spacing,salt,latitudeScale,countX);
    q.x+=frac(floor(q.y)*.414214)*.8;
    float2 id=floor(q);
    id.x-=floor(id.x/countX)*countX;
    float cycle=_SkyClock*.78+FlatDetailHash(float3(id,salt));
    float phase=frac(cycle);
    float3 eventID=float3(id,fmod(floor(cycle),1024.0)+salt);
    float seed=FlatDetailHash(eventID+6.2);
    float2 centre=float2(.32+.36*seed,.22+.20*FlatDetailHash(eventID+17.3));
    float2 drift=float2(sin(phase*5.7+seed*6.28)*.075,.35*(1-phase))+wind*(phase-.6)*.13;
    float2 p=frac(q)-centre;
    p.y/=latitudeScale;
    p-=drift;
    float pixel=spacing/max(1,pixelsPerTile);
    float aa=clamp(.5*pixel,.006,.09);
    float width=lerp(1,min(1,42*pixel),smoothstep(54,112,pixelsPerTile));
    float flake=1-smoothstep(.018*width,.043*width+aa,abs(p.x)+abs(p.y)*.84);
    return flake*smoothstep(.96-snow*.86,1-snow*.86,FlatDetailHash(eventID+32.4))
                *smoothstep(0,.14,phase)*(1-smoothstep(.73,.99,phase));
}

FlatPrecipitation FlatSamplePrecipitation(float2 uv,float2 cell,float4 cloud,float pixelsPerTile,float visible)
{
    FlatPrecipitation result=(FlatPrecipitation)0;
    float enabled=_FlatRain*_FlatClouds*_SkyReady*smoothstep(4,16,pixelsPerTile);
    // The HP column stores snow in B and liquid precipitation in A, after
    // testing temperature and integrating optical thickness. Reject clear edges.
    float rain=saturate(cloud.a*smoothstep(.52,.81,cloud.r)*enabled);
    float snow=saturate(cloud.b*smoothstep(.30,.68,max(cloud.r,cloud.g))*enabled);
    [branch] if(visible>.0001 && max(rain,snow)>.001)
    {
        float2 wind=FlatSeasonalWind(uv)+FlatCurrentCycloneWind(uv);
        wind*=min(1,2.2/max(.001,length(wind)));
        float latitudeScale=FlatArtworkLatitudeScale(uv.y);
        float close=smoothstep(9,27,pixelsPerTile);
        float level=clamp(log2(max(1,pixelsPerTile/112)),0,14);
        float octave=floor(level);
        float spacing=exp2(octave);
        float next=smoothstep(0,1,level-octave);
        float odd=2*frac(octave*.5);
        if(rain>.001)
        {
            float strength=sqrt(rain);
            float2 rimLight=FlatGeographicLight(uv,_FlatSun).xy*.60+float2(-.42,.63);
            rimLight*=rsqrt(max(.001,dot(rimLight,rimLight)));
            bool regional=pixelsPerTile<112;
            float fade=smoothstep(54,112,pixelsPerTile);
            float a=regional?1.25:2*spacing;
            float b=regional?2:4*spacing;
            bool swapSeeds=regional || odd>.5;
            float2 seed=swapSeeds?float2(7.3,2.5):float2(23.7,3.4);
            float2 other=swapSeeds?float2(23.7,3.4):float2(7.3,2.5);
            float3 drops=FlatRainEvent(cell,a,seed.x,seed.y,wind,rimLight,latitudeScale,pixelsPerTile,strength)
                        *(1-(regional?fade:next));
            drops+=FlatRainEvent(cell,b,other.x,other.y,wind,rimLight,latitudeScale,pixelsPerTile,strength)
                        *(regional?lerp(.72,1,fade):next);
            drops=saturate(drops)*strength*close;
            result.rain=rain;result.streak=drops.x;result.spray=drops.y;result.ripple=drops.z;
        }
        if(snow>.001)
        {
            float strength=sqrt(snow);
            float flakes=FlatSnowEvent(cell,1.5*spacing,odd>.5?19.7:11.7,wind,latitudeScale,pixelsPerTile,strength);
            [branch] if(next>0)
                flakes=lerp(flakes,FlatSnowEvent(cell,3*spacing,odd>.5?11.7:19.7,wind,latitudeScale,pixelsPerTile,strength),next);
            result.flake=flakes*strength*close;
        }
    }
    return result;
}

float3 FlatRainOnSurface(float3 col,FlatPrecipitation weather,float water,float frozen,float3 light)
{
    float liquid=water*(1-frozen);
    float soil=(1-water)*(1-frozen);
    col*=1-soil*weather.rain*float3(.13,.10,.075);
    col=lerp(col,FlatColor(float3(.68,.75,.76))*light,soil*weather.spray*.42);
    return lerp(col,FlatColor(float3(.70,.84,.88))*light,liquid*weather.ripple*.58);
}

#endif
