#ifndef ORBIS_CITY_INTERIOR_RAIN
#define ORBIS_CITY_INTERIOR_RAIN

// Street targets are ARGBHalf. This exactly representable tag lies in the
// unused interval between reflector height (<1.069) and puddles (>1.086).
// No extra attachment or screen-space footprint is needed.
#define CITY_DRY_PIXEL 1.078125h
float4 _CityRoofCentre; // xyz centre of the selected storey, w half-height
float4 _CityRoofAxes;   // xy street tangent, zw half-extent along/across
float _CityRoofRound;
bool CityUnderRoof(float3 position)
{
    bool covered=false;
    [branch] if(_CityRoofCentre.w>0)
    {
        float3 p=position-_CityRoofCentre.xyz;
        float2 local=float2(dot(p.xz,_CityRoofAxes.xy),dot(p.xz,float2(-_CityRoofAxes.y,_CityRoofAxes.x)));
        covered=abs(p.y)<=_CityRoofCentre.w && all(abs(local)<=_CityRoofAxes.zw);
        if(_CityRoofRound>.5)
        {
            float2 uv=local/max(_CityRoofAxes.zw,1e-5);
            covered=covered && dot(uv,uv)<=1;
        }
    }
    return covered;
}
#endif
