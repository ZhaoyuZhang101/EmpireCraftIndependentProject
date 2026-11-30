#ifndef ORBIS_HAN_TOWN_POSE
#define ORBIS_HAN_TOWN_POSE
sampler2D _HanAtlas;
float4 _HanAtlas_TexelSize;
UNITY_INSTANCING_BUFFER_START(HanPeople)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanPose)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanClip)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanPreviousClip)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanLook)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanFooting)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanMapNorth)
UNITY_INSTANCING_BUFFER_END(HanPeople)

struct HanVertex
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 part : TEXCOORD0;       // transform, outer pigment, lining pigment, pattern
    float4 fabric : TEXCOORD1;     // undeformed pattern coordinates, cuff height
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

void sampleRows(float handle, float frame, out float4 x, out float4 y, out float4 z)
{
    float2 uv = (float2(handle * 3, frame) + .5) * _HanAtlas_TexelSize.xy;
    x = tex2Dlod(_HanAtlas, float4(uv, 0, 0));
    y = tex2Dlod(_HanAtlas, float4(uv + float2(_HanAtlas_TexelSize.x, 0), 0, 0));
    z = tex2Dlod(_HanAtlas, float4(uv + float2(2 * _HanAtlas_TexelSize.x, 0), 0, 0));
}
float sampledFrame(float4 playback, float elapsed)
{
    return playback.x + floor(frac(playback.w + elapsed * playback.z) * playback.y);
}
float4 currentPose()
{
    float4 pose = UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanPose);
    if (pose.w == 0) return pose; // Fixed inspection frame, including prefab previews.
    float elapsed = max(0, _Time.y - pose.x);
    float current = sampledFrame(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanClip), elapsed);
    float blend = saturate(pose.z + elapsed * pose.y);
    if (blend >= 1) return float4(current, current, 1, 0);
    float previous = sampledFrame(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanPreviousClip), elapsed);
    return float4(previous, current, blend * blend * (3 - 2 * blend), 0);
}
void applyPose(inout HanVertex v, float4 pose)
{
    float4 x, y, z;
    sampleRows(v.part.x, pose.y, x, y, z);
    UNITY_BRANCH if (pose.x != pose.y)
    {
        float4 previousX, previousY, previousZ;
        sampleRows(v.part.x, pose.x, previousX, previousY, previousZ);
        if (v.part.w == 5)
        {
            // Opposing wheel angles cannot be blended as affine rows:
            // the rim would collapse to its axle as a walking guard stops.
            float2 a = float2(previousY.y, previousZ.y), b = float2(y.y, z.y);
            float angle = atan2(a.x * b.y - a.y * b.x, dot(a, b)) * pose.z;
            float s, c;
            sincos(angle, s, c);
            float2 turn = float2(c * a.x - s * a.y, s * a.x + c * a.y);
            float2 axle = v.fabric.xy;
            y = float4(0, turn.x, -turn.y, axle.x - dot(float2(turn.x,-turn.y),axle));
            z = float4(0, turn.y, turn.x, axle.y - dot(turn.yx,axle));
        }
        else
        {
            x = lerp(previousX, x, pose.z);
            y = lerp(previousY, y, pose.z);
            z = lerp(previousZ, z, pose.z);
        }
    }
    v.vertex = float4(dot(x, v.vertex), dot(y, v.vertex), dot(z, v.vertex), 1);
    // A cloth triangle can shear. Transform its normal with the cofactor matrix.
    float3 n = float3(dot(cross(y.xyz, z.xyz), v.normal),
                      dot(cross(z.xyz, x.xyz), v.normal), dot(cross(x.xyz, y.xyz), v.normal));
    v.normal = n * rsqrt(max(dot(n, n), 1e-12));
}
float visiblePart(float pattern, float hat)
{
    return pattern == 4 ? hat - .5 : 1;
}
#endif
