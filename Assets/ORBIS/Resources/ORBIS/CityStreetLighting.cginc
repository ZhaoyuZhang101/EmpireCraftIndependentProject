#ifndef ORBIS_CITY_STREET_LIGHTING
#define ORBIS_CITY_STREET_LIGHTING

float4x4 _CityClip;
float3 _CityRadial;
float4 _CityShadowGrid;
float _CityShadowUnit;
float4 _CityLanterns[8];
float4 _CityLanternTint[8];
int _CityLightCount;
float _CityClock;
#if defined(CITY_SOFT_SHADOW) && defined(SHADER_API_D3D11)
Texture2D<float> _CityShadowHeights;
SamplerState sampler_CityShadowHeights;

// Texture gather visits the bottom row first. Supply row-major order
// for both the bilinear contact sample and the wider separable filter.
float4 CityHeightBlock(float2 uv)
{
    return _CityShadowHeights.GatherRed(sampler_CityShadowHeights,uv).wzxy;
}

float4 CityPenumbraWeights(float t)
{
    float s=1-t;
    float u=t*t*t,v=s*s*s;
    return (1.0/6)*float4(v,4-6*t*t+3*u,4-6*s*s+3*v,u);
}
#else
sampler2D _CityShadowHeights;
#endif

float3 CityShadowProjection(float3 city, float4 ray)
{
    float2 receiver = city.xz - city.y * ray.xz / max(.32,ray.y);
    return float3((receiver-_CityShadowGrid.xy)*_CityShadowGrid.z+.5,ray.w);
}

// The atlas holds the highest casting point along the local solar ray, in metres.
// Filter the comparisons themselves. Filtering heights across a roof edge creates
// phantom casters halfway up the facade.
half CityShadow(float3 cast, float y)
{
    if (_CityShadowGrid.z == 0 || cast.z < .005 || any(abs(cast.xy-.5) > .499)) return 0;
    float2 grid = cast.xy * _CityShadowGrid.w - .5;
    float2 q = (floor(grid)+.5) / _CityShadowGrid.w;
    float u = 1/_CityShadowGrid.w;
    float bias = .035 + _CityShadowUnit * .77;
    float2 t = frac(grid);
    #if defined(CITY_SOFT_SHADOW) && defined(SHADER_API_D3D11)
    // The distant city needs only one gather. Near the camera take
    // four non-overlapping blocks, still using a single sampler.
    [branch] if(_CityShadowUnit < .14)
    {
        float4 a=CityHeightBlock(q+float2(-.5,-.5)*u);
        float4 b=CityHeightBlock(q+float2(1.5,-.5)*u);
        float4 c=CityHeightBlock(q+float2(-.5,1.5)*u);
        float4 d=CityHeightBlock(q+float2(1.5,1.5)*u);
        float4 highest=max(max(a,b),max(c,d));
        float distance=max(max(highest.x,highest.y),max(highest.z,highest.w))-y;
        if(distance<=bias)return 0;
        float4 wx=CityPenumbraWeights(t.x),wy=CityPenumbraWeights(t.y);
        a=smoothstep(bias,bias*1.95,a-y);
        b=smoothstep(bias,bias*1.95,b-y);
        c=smoothstep(bias,bias*1.95,c-y);
        d=smoothstep(bias,bias*1.95,d-y);
        float4 rows=float4(dot(wx,float4(a.xy,b.xy)),dot(wx,float4(a.zw,b.zw)),
            dot(wx,float4(c.xy,d.xy)),dot(wx,float4(c.zw,d.zw)));
        float contact=lerp(lerp(a.w,b.z,t.x),lerp(c.y,d.x,t.x),t.y);
        float spread=smoothstep(.2,1.9,distance)*(1-smoothstep(.07,.14,_CityShadowUnit));
        return lerp(contact,dot(wy,rows),spread)*sqrt(saturate(cast.z));
    }
    float4 h=CityHeightBlock(q+.5*u);
    #else
    float4 h = float4(tex2D(_CityShadowHeights,q).r,
        tex2D(_CityShadowHeights,q+float2(u,0)).r,
        tex2D(_CityShadowHeights,q+float2(0,u)).r,
        tex2D(_CityShadowHeights,q+u).r);
    #endif
    float4 occ = smoothstep(bias, bias*1.95, h-y);
    return lerp(lerp(occ.x,occ.y,t.x),lerp(occ.z,occ.w,t.x),t.y)*sqrt(saturate(cast.z));
}

half3 CityLanternLight(float3 city, half3 normal)
{
    half3 result = 0;
    [loop] for(int l=0;l<_CityLightCount;l++)
    {
        float3 toFlame = _CityLanterns[l].xyz-city;
        float fall = saturate(1-dot(toFlame,toFlame)*_CityLanterns[l].w);
        half face = .28h+.72h*saturate(dot(normal,toFlame*rsqrt(.01+dot(toFlame,toFlame))));
        // The CPU has already sampled each source's colour and intensity.
        // Keep oil flicker out of electric lamps and the per-pixel loop.
        half4 light = _CityLanternTint[l];
        result += light.rgb*(light.w*face*fall*fall);
    }
    return result;
}
#endif
