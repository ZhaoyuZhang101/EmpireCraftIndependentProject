#include "TownBattleLight.cginc"

half4 _Tint;
half _WarmCore;
float _SmokeAge;
struct InVertex { float4 p:POSITION; float3 normal:NORMAL; half4 col:COLOR; };
struct Varying
{
    float4 p:SV_POSITION;
    float3 local:TEXCOORD0;
    float3 normal:TEXCOORD1;
    float3 eye:TEXCOORD2;
    half3 illumination:TEXCOORD3;
    half4 tint:COLOR0;
};
float Hash31(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float Noise3(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1,0,0)), f.x),
                     lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
                lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x),
                     lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y), f.z);
}


Varying vert(InVertex i)
{
    Varying o;
    o.p=UnityObjectToClipPos(i.p);
    o.local=i.p.xyz;
    o.eye=FieldDirection(UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,i.p).xyz));
    float3 key;
    float3 n=FieldNormal(i.normal);
    o.normal=n;
    o.illumination=FieldIrradiance(n,key);
    o.tint=half4(GammaToLinearSpace(i.col.rgb),i.col.a);
    return o;
}
half4 frag(Varying i) : SV_Target
{
    float3 p=i.local*4.1+float3(0,-_SmokeAge*.46,0);
    float f=Noise3(p)*.65+Noise3(p*2.2+2.3)*.35;
    half feather=saturate(dot(FieldDirection(i.normal),FieldDirection(i.eye)));
    half density=smoothstep(.12,.96,feather*feather+.83*(f-.5));
    half3 colour=i.tint.rgb*_Tint.rgb*i.illumination*lerp(.78h,1.12h,f);
    colour+=half3(1.1,.43,.07)*_WarmCore*(.38+.62*f);
    return half4(colour,saturate(density*_Tint.a*i.tint.a*lerp(.63h,1.3h,f)));
}
