#ifndef ORBIS_FLAT_GONGBI_INCLUDED
#define ORBIS_FLAT_GONGBI_INCLUDED
// 工笔设色 ground (art direction 2026-12-02): close up, one biome colour stretched over hundreds of pixels read as
// a flat green sheet. Brush washes anchored to the map (they do not swim when the view pans) break it into the
// uneven pigment of a painted map; they fade in only once a tile spans enough pixels to show them.
float FlatGongbiNoise(float2 p,float period)
{
    float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
    float2 j=i+1;i.x-=floor(i.x/period)*period;j.x-=floor(j.x/period)*period;
    float a=frac(sin(dot(i,float2(127.1,311.7)))*43758.5453),b=frac(sin(dot(float2(j.x,i.y),float2(127.1,311.7)))*43758.5453);
    float c=frac(sin(dot(float2(i.x,j.y),float2(127.1,311.7)))*43758.5453),d=frac(sin(dot(j,float2(127.1,311.7)))*43758.5453);
    return lerp(lerp(a,b,f.x),lerp(c,d,f.x),f.y);
}
float3 FlatGongbiWash(float3 col,float2 cell,float pixelsPerTile,float natural)
{
    float near=smoothstep(40,200,pixelsPerTile)*natural;
    [branch] if(near<.001)return col;
    // Octaves from a few tiles down to a few metres; each counts only while its strokes span 60-900 pixels,
    // so the wash keeps the same look at every zoom and never turns into fine noise.
    float pool=0,weight=0,f=1.7;
    [unroll] for(int o=0;o<6;o++)
    {
        float strokePx=pixelsPerTile/f;
        float w=smoothstep(40,120,strokePx)*(1-smoothstep(500,1400,strokePx));
        pool+=(FlatGongbiNoise(cell*f+o*17.3,_MapSize.x*f)-.5)*w;weight+=w;f*=3.1;
    }
    pool/=max(weight,1e-3);
    float3 tint=lerp(float3(1.05,1.0,.88),float3(.86,.93,.96),saturate(.5+pool*1.4));
    col*=lerp(1,tint*(1+pool*.35),near);
    // Short brush strokes (点苔/草笔): stretched noise turned by a slowly varying angle, only while a stroke is
    // 25-160 pixels long, so close ground reads as painted grass rather than a smooth wash.
    float sf=max(1,round(pixelsPerTile/70));
    float angle=FlatGongbiNoise(cell*.9+3.1,_MapSize.x*.9)*3.14159;
    float2 dir=float2(cos(angle),sin(angle)),q=cell*sf;
    float2 r=float2(dot(q,dir),dot(q,float2(-dir.y,dir.x))*3.5);
    float stroke=smoothstep(.66,.80,FlatGongbiNoise(r,1e6));
    float strokeSeen=smoothstep(25,60,pixelsPerTile/sf)*(1-smoothstep(160,320,pixelsPerTile/sf));
    return col*(1-stroke*.16*strokeSeen*near);
}
#endif
