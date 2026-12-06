Shader "Hidden/ORBIS/GongbiSamplingProbe"
{
    SubShader { Cull Off ZWrite Off ZTest Always Pass {
    CGPROGRAM
    #pragma target 3.0
    #pragma vertex vert_img
    #pragma fragment frag
    #pragma multi_compile_local __ ORBIS_PROBE_LOCAL_GRASS
    #include "UnityCG.cginc"
    #include "../Resources/ORBIS/FlatWorld/FlatSurfaceField.cginc"
    #ifdef ORBIS_PROBE_LOCAL_GRASS
    #define ORBIS_LOCAL_SURFACE 1
    float _OrbisGrassMeshWeight;
    #endif
    #include "../Resources/ORBIS/FlatWorld/FlatGongbi.cginc"

    // xy = centre in map tiles, z = nominal pixels per tile, w = target side in pixels.
    float4 _ProbeFrame;
    // Map displacement per screen pixel along the two screen axes.
    float4 _ProbeBasis;
    float _ProbeCopy;
    float4 frag(v2f_img i) : SV_Target
    {
        float2 pixel = (i.uv - .5) * _ProbeFrame.w;
        float2 cell = _ProbeFrame.xy + pixel.x * _ProbeBasis.xy + pixel.y * _ProbeBasis.zw;
        cell.x -= floor(cell.x * _MapSize.z) * _MapSize.x;
        cell.x += _ProbeCopy * _MapSize.x;
        return float4(FlatGongbiWash(1, cell, _ProbeFrame.z, 1), i.uv.y);
    }
    ENDCG
    }}
}
