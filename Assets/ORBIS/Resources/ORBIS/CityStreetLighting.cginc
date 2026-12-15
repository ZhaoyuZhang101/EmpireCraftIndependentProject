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
sampler2D _CityShadowHeights;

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
    float4 h = float4(tex2D(_CityShadowHeights,q).r,
        tex2D(_CityShadowHeights,q+float2(u,0)).r,
        tex2D(_CityShadowHeights,q+float2(0,u)).r,
        tex2D(_CityShadowHeights,q+u).r);
    float bias = .035 + _CityShadowUnit * .77;
    float4 occ = smoothstep(bias, bias*1.95, h-y);
    float2 t = frac(grid);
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
