#ifndef TOWN_BATTLE_LIGHT
#define TOWN_BATTLE_LIGHT
#include "UnityCG.cginc"
#include "TownModelLighting.cginc"

float3 FieldDirection(float3 v)
{
    return v * rsqrt(max(dot(v,v),1e-18));
}
float3 FieldNormal(float3 v)
{
    // Orthogonal transform with arbitrary nonuniform scale. Avoid relying on
    // a tiny determinant or converting the inverse scale to a half.
    float3 x = unity_ObjectToWorld._m00_m10_m20;
    float3 y = unity_ObjectToWorld._m01_m11_m21;
    float3 z = unity_ObjectToWorld._m02_m12_m22;
    float3 scaled = v / max(float3(dot(x,x),dot(y,y),dot(z,z)),1e-20);
    return FieldDirection(x*scaled.x + y*scaled.y + z*scaled.z);
}
half3 FieldIrradiance(float3 n, out float3 key)
{
    float3 up;
    FlatModelLight sky=TownModelLight(key,up);
    half3 direct,indirect;
    FlatModelDiffuseParts(sky,dot(n,up),dot(n,key),indirect,direct);
    return indirect+direct;
}
#endif
