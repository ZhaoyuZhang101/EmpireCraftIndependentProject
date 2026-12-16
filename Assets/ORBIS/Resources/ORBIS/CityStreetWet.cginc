#ifndef ORBIS_CITY_STREET_WET
#define ORBIS_CITY_STREET_WET

// All masks are fixed in street metres. They never change frequency when the
// camera moves and are filtered out before individual splashes alias.
float CityRainHash(float2 p)
{
    float3 v=frac(float3(p.xyx)*float3(.11369,.13787,.09987));
    v+=dot(v,v.yzx+19.19);
    return frac((v.x+v.y)*v.z);
}

float CityRainHits(float2 pos,float clock,float density,float px)
{
    float2 cell=pos*density;
    float2 id=floor(cell);
    float event=clock*2.85+CityRainHash(id);
    float ph=frac(event);
    float2 offset=id+fmod(floor(event),1024)*float2(.196,.131);
    float2 centre=.275+.45*float2(CityRainHash(offset+6.3),CityRainHash(offset+2.8));
    float2 d=frac(cell)-centre;
    float footprint=max(.014,px*density*.6);
    float radius=length(d);
    float pulse=(1-smoothstep(.015,.045+footprint,radius))*(1-smoothstep(.015,.21,ph));
    float rim=1-smoothstep(.008,.016+footprint,abs(radius-(.023+ph*.221)));
    return (pulse+rim*(.12+.45*saturate(.5+dot(d,float2(-4,3))))*(1-ph))*
        (1-smoothstep(.035,.123,footprint));
}

#ifdef CITY_PAVING
float CityPavementRain(inout half3 rgb,half3 light,float3 city,float3 n,float4 paint,float4 marks)
{
    float film=_CityRain.y;
    float surface=paint.z;
    float2 p=city.xz;
    float px=rcp(max(.1,_CityPixelsPerMetre));
    float flat=smoothstep(.86,.985,n.y);
    float hard=step(3.5,surface)*(1-step(13.5,surface));
    float porous=(surface<.5 || (surface>1.5 && surface<3.5))?1:0;
    float2 offset=p*float2(.41,.555);
    float basins=.68*CityPavingNoise(offset)+.25*CityPavingNoise(p*1.13+1.7)
                 +.07*CityPavingNoise(p*3.95+17.7)*(1-smoothstep(.09,.35,px));
    // Prefer the drainage edge of the road to its crown. Do not put a
    // translucent water plane over the whole block or a bridge receiver.
    float gutter=(surface>=10 && surface<14 && marks.x>.5) ?
          1-smoothstep(.09,.67,abs(abs(paint.y)-marks.x+.16)) : 0;
    float low=basins+gutter*.102;
    // Water collects beside the curb but drains through the same surveyed
    // inlets visible in CityStreetPaving. Raised deck panels have none.
    if(gutter>0 && marks.w>=.5 && marks.w<2.5 && frac(marks.w)<.1)
    {
        float2 reach=paint.w+float2(paint.x,-paint.x);
        float2 setback=lerp((surface>12.5?11.0:4.0).xx,abs(marks.yz)+2.6,step(.01,abs(marks.yz)));
        float clear=step(.0,min(reach.x-setback.x,reach.y-setback.y));
        low-=clear*.424*(1-smoothstep(.03,.54,CityInletDistance(paint.xy,marks.x)));
    }
    float threshold=.924-.272*_CityRain.z;
    float aa=.045+.14*min(1,px);
    float pool=smoothstep(threshold-aa,threshold+aa,low)*flat*_CityRain.z;
    pool*=lerp(.36,1,hard)*(1-porous*.85);
    if(surface>6.5 && surface<7.5)pool*=.55;
    float sheen=(.02+.031*hard+.026*low)*film*flat;
    half3 sky=light*half3(.49,.617,.744);
    rgb*=1-film*half3(.257,.225,.179)*(.69+.31*low);
    rgb=lerp(rgb,sky,sheen+pool*.212);
    if(_CityRain.x>.001 && flat>0 && px<.16)
    {
        float splash=CityRainHits(p,_CityRain.w,1.14,px)*_CityRain.x;
        rgb+=sky*splash*flat*(.31+.95*pool);
    }
    return pool;
}
#else
// Ground cover from FlatEcology, not the instantaneous snowfall rate.
// The same pigment goes through the existing sky, sun, occlusion, night
// and wet-film stages. No additive snow light or extra sampler is needed.
float _CityRoofSnow;
half3 CityRoofPigment(half3 albedo,float4 model,float up)
{
    bool reeds=model.w < -72.5;
    float split=0;
    [branch] if(reeds)
    {
        // Two bundle sizes, each filtered independently before it is
        // narrower than a pixel. Never use the frame clock as a seed.
        float crossSlope=model.z+.017*dot(model.xy,float2(.41,.79));
        float px=fwidth(crossSlope);
        float bundles=CityRainHash(floor(crossSlope*6.1)+float2(81.7,39.1))-.5;
        float fibres=CityRainHash(floor(crossSlope*14.5)+float2(13.1,9.2))-.5;
        split=bundles*.191*(1-smoothstep(.068,.19,px))
            +fibres*.227*(1-smoothstep(.026,.079,px));
        albedo*=1+split;
    }
    [branch] if(_CityRoofSnow>.001)
    {
        float slope=smoothstep(.32,.92,up);
        float foot=max(fwidth(model.x),fwidth(model.y));
        float drift=(CityFieldBands(model.xy*1.19+float2(11.1,17.3))-.5)*(1-smoothstep(.33,1.01,foot));
        float snow=_CityRoofSnow*(.23+.77*slope);
        // Thatch traps snow in the concavities between bundles. Leave
        // sections of straw exposed on the steep runoff face, even in winter.
        float fill=reeds ? snow+drift*.723-split*.75 : snow+drift*.44;
        float cover=smoothstep(.064,reeds?1.11:.87,fill)*smoothstep(.0,.19,_CityRoofSnow);
        // Normalised construction height excludes low plinths and steps
        // on shared civic meshes. Reeds have their own explicit roof tag.
        if(!reeds)cover*=smoothstep(.17,.355,model.z);
        half3 cap=half3(.717h,.787h,.836h)*(.97+drift*.078);
        albedo=lerp(albedo,cap,cover*(reeds?.854:.91));
    }
    return albedo;
}

void CityModelRain(inout half3 rgb,half3 light,float3 city,float3 n,float4 model,half3 albedo)
{
    float wet=_CityRain.y;
    float up=saturate(n.y);
    bool vehicle=model.w<0 && model.w>-71.5;
    float film=wet*(vehicle?.77+.23*up:.12+.69*up);
    half3 sky=light*half3(.52,.657,.804);
    rgb*=1-film*half3(.184,.155,.125);
    rgb=lerp(rgb,sky,film*(vehicle?.155:.044));
    [branch] if(vehicle && _CityRain.x>.001)
    {
        float2 local=float2(abs(n.x)>abs(n.z)?model.z:model.x,model.y);
        float px=max(.001,length(fwidth(local)));
        float glass=saturate((albedo.b-albedo.r)*7);
        float streak=local.x*8.2;
        float seed=CityRainHash(floor(streak)+float2(17.1,13.6));
        float bead=frac(local.y*.88+_CityRain.w*(.48+seed*.55)+seed*9);
        float trails=(1-smoothstep(.046,.133+min(.14,px),abs(frac(streak)-.5)))*
            (1-smoothstep(0,.27,bead))*(1-smoothstep(.05,.19,px));
        float rain=CityRainHits(city.xz,_CityRain.w,1.9,length(fwidth(city.xz)));
        rgb+=sky*_CityRain.x*(up*.88*rain+trails*(1-up)*(.167+.37*glass));
    }
}
#endif
#endif
