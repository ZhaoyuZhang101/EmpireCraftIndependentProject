#ifndef ORBIS_CITY_FIELD_SURFACE
#define ORBIS_CITY_FIELD_SURFACE

// Metre-space soil grain. Centre it on the settlement and attenuate detail
// above Nyquist so it survives a change of patch size without screen crawl.
float CityFieldHash(float2 cell)
{
    float3 p=frac(cell.xyx*float3(.1031,.11369,.13787));
    p+=dot(p,p.yzx+19.19);
    return frac((p.x+p.y)*p.z);
}
float CityFieldBands(float2 p)
{
    float2 cell=floor(p);
    float2 a=frac(p);
    a=a*a*(3-2*a);
    return lerp(lerp(CityFieldHash(cell),CityFieldHash(cell+float2(1,0)),a.x),
        lerp(CityFieldHash(cell+float2(0,1)),CityFieldHash(cell+1),a.x),a.y);
}
half3 CityFieldPigment(half3 colour,float2 city,float4 layer)
{
    float2 pos=city+float2(91.17,373.4);
    float2 dw=fwidth(pos);
    float dx=max(dw.x,dw.y);
    float broad=CityFieldBands(pos*.215)-.5;
    float mid=(CityFieldBands(pos*2.39)-.5)*(1-smoothstep(.11,.54,dx));
    float micro=(CityFieldHash(floor(pos*13))-.5)*(1-smoothstep(.028,.12,dx));
    float level=1+.19*broad+.21*mid+.16*micro;
    if(layer.w< -3.5)
    {
        // Mineral flecks on a narrow bank, stubble and darker furrow walls.
        level+=.1*smoothstep(.19,.48,mid+micro*.3);
        return colour*level;
    }
    if(layer.w< -2.5)
        return colour*half3(1+.07*mid,1-.02*mid,.98)*(.45+.55*level);
    float2 boundary=(.5-abs(layer.xy))*layer.z;
    float crumble=1-smoothstep(.0,.33,min(boundary.x,boundary.y)+broad*.17+mid*.13);
    return colour*level*(1-.19*crumble)*half3(1,.99+.067*broad,.95+.12*mid);
}
#endif
