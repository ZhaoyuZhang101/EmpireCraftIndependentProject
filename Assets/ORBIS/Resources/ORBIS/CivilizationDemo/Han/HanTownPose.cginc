#ifndef ORBIS_HAN_TOWN_POSE
#define ORBIS_HAN_TOWN_POSE
sampler2D _HanAtlas;
float4 _HanAtlas_TexelSize;
float4x4 _HanWatchUpper, _HanWatchFore, _HanWatchHand;
float4x4 _HanRainUpper, _HanRainFore, _HanRainHand;
UNITY_INSTANCING_BUFFER_START(HanPeople)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanPose)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanImpact)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanClip)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanPreviousClip)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanLook)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanFooting)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanMapNorth)
    UNITY_DEFINE_INSTANCED_PROP(float, _HanNightWatch)
UNITY_INSTANCING_BUFFER_END(HanPeople)

// Bind-pose height (metres above the soles) of the vertex most recently posed by applyPose.
static float gHanBindHeight;

struct HanVertex
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 part : TEXCOORD0;       // transform, outer pigment, lining or regional profile, pattern
    float4 fabric : TEXCOORD1;     // pattern coordinates, cuff/axle or second skin influence
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

#include "HanTailoring.cginc"

void sampleRows(float handle, float frame, out float4 x, out float4 y, out float4 z)
{
    float2 uv = (float2(handle * 3, frame) + .5) * _HanAtlas_TexelSize.xy;
    x = tex2Dlod(_HanAtlas, float4(uv, 0, 0));
    y = tex2Dlod(_HanAtlas, float4(uv + float2(_HanAtlas_TexelSize.x, 0), 0, 0));
    z = tex2Dlod(_HanAtlas, float4(uv + float2(2 * _HanAtlas_TexelSize.x, 0), 0, 0));
}
float impactHandle(float handle, float group)
{
    if (group == 0) return handle;
    float compact = handle < 35 ? handle : (handle < 245 ? handle - 207 : handle - 263);
    float slot = (group - 1) * 40 + compact;
    return 35 + slot + (slot >= 207 ? 3 : 0);
}
float3 impactChannels(float handle, float4 impact)
{
    if (impact.x == 0) return float3(handle, handle, 0);
    // Ascending pairs are the original Character.pose at -.6, +.6 and +1.2.
    // Each pair has one sample for each recSide. A zero amplitude is the base clip.
    float groupA = impact.x > .6 ? 3 + impact.y : 0;
    float groupB = (impact.x < 0 ? 1 : (impact.x <= .6 ? 3 : 5)) + impact.y;
    float t = saturate(abs(impact.x) / .6 - (impact.x > .6 ? 1 : 0));
    float b = impactHandle(handle, groupB);
    return t >= 1 ? float3(b, b, 0) : float3(impactHandle(handle, groupA), b, t);
}
void sampleImpact(float3 channels, float frame, out float4 x, out float4 y, out float4 z)
{
    sampleRows(channels.x, frame, x, y, z);
    UNITY_BRANCH if (channels.z > 0)
    {
        float4 a, b, c;
        sampleRows(channels.y, frame, a, b, c);
        x = lerp(x, a, channels.z); y = lerp(y, b, channels.z); z = lerp(z, c, channels.z);
    }
}
float sampledFrame(float4 playback, float elapsed)
{
    return playback.x + floor(frac(playback.w + elapsed * playback.z) * playback.y);
}
float4 currentPose()
{
    float4 pose = UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanPose);
    if (pose.w <= 0) return pose; // Fixed keys. -1 raises an umbrella, <= -2 adds a field stride.
    float elapsed = max(0, _Time.y - pose.x);
    float current = sampledFrame(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanClip), elapsed);
    float blend = saturate(pose.z + elapsed * pose.y);
    if (blend >= 1) return float4(current, current, 1, 0);
    float previous = sampledFrame(UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanPreviousClip), elapsed);
    return float4(previous, current, blend * blend * (3 - 2 * blend), 0);
}
// Sample one of the two influences. Both must pass through precisely
// the same watch, weather, impact, gait and cross-fade paths. In particular
// an umbrella replaces the right arm relative to the moving chest.
void residentRows(float handle,float4 pose,float4 impact,float bindHeight,bool holdingTorch,
    bool wheel,float2 axle,out float4 x,out float4 y,out float4 z)
{
    bool shelter=pose.w==-1 && handle>=28 && handle<=32;
    float rig=shelter?18:handle;
    float3 channels = impactChannels(rig, impact);
    UNITY_BRANCH if (holdingTorch && handle >= 28 && handle <= 32)
    {
        float4x4 arm = handle < 30 ? _HanWatchUpper : (handle < 32 ? _HanWatchFore : _HanWatchHand);
        x = arm[0]; y = arm[1]; z = arm[2];
    }
    else sampleImpact(channels, holdingTorch ? 0 : pose.y, x, y, z);
    UNITY_BRANCH if (!holdingTorch && pose.x != pose.y)
    {
        float4 previousX, previousY, previousZ;
        sampleImpact(channels, pose.x, previousX, previousY, previousZ);
        if (wheel)
        {
            // Opposing wheel angles cannot be blended as affine rows:
            // the rim would collapse to its axle as a walking guard stops.
            float2 a = float2(previousY.y, previousZ.y), b = float2(y.y, z.y);
            float angle = atan2(a.x * b.y - a.y * b.x, dot(a, b)) * pose.z;
            float s, c;
            sincos(angle, s, c);
            float2 turn = float2(c * a.x - s * a.y, s * a.x + c * a.y);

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
    // Only moving field workers have this channel. Follow the furrow with
    // the soles and fade back to the tool's weight shift up through the hips.
    UNITY_BRANCH if (pose.w <= -2 && handle < 18)
    {
        float key = -pose.w - 2;
        float first = floor(key), phase = frac(key) * 24.0; // LabourPose.Frames
        float lower = floor(phase);
        float4 x0, y0, z0, x1, y1, z1;
        sampleRows(handle, first + lower, x0, y0, z0);
        sampleRows(handle, first + (lower >= 23 ? 0 : lower + 1), x1, y1, z1);
        float stride = 1 - smoothstep(.55, .91, bindHeight);
        x = lerp(x, lerp(x0, x1, frac(phase)), stride);
        y = lerp(y, lerp(y0, y1, frac(phase)), stride);
        z = lerp(z, lerp(z0, z1, frac(phase)), stride);
    }
    UNITY_BRANCH if(shelter)
    {
        float4x4 raised=handle<30?_HanRainUpper:(handle<32?_HanRainFore:_HanRainHand);
        x=mul(x,raised); y=mul(y,raised); z=mul(z,raised);
    }
}
void applyPose(inout HanVertex v, float4 pose)
{
    float4 x,y,z;
    float4 impact=UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanImpact);
    float4 look=UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanLook);
    float handle=v.part.x;
    bool holdingTorch=UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanNightWatch)>.5;
    // Older military fittings store axle/cuff data in this channel.
    fitHanGarment(v,look);
    handle=v.part.x;
    uint skin=v.part.w>=24?(uint)v.fabric.w:0u;
    float bindHeight=v.vertex.y;
    if(holdingTorch && handle==302)v.part.w=-1;
    residentRows(handle,pose,impact,bindHeight,holdingTorch,v.part.w==5,v.fabric.xy,x,y,z);
    UNITY_BRANCH if(skin!=0u)
    {
        float4 otherX,otherY,otherZ;
        residentRows((float)(skin>>8),pose,impact,bindHeight,holdingTorch,false,0,otherX,otherY,otherZ);
        float weight=(float)(skin&255u)*(1.0/255.0);
        // The skirt crosses the gap between the two moving thighs.
        // Use the outward envelope of the two existing bone samples along
        // the front/back fold; damp their opposed lift across the hem.
        // Exclude seated wraps, short coat tails, and the pelvis seam.
        float lift=weight,reach=weight;
        if(v.part.w==34 && handle==0 && (skin>>8)==9u)
        {
            float front=v.fabric.z;
            float fall=1-smoothstep(.57,.727,bindHeight);
            float dz=dot(otherZ-z,v.vertex);
            float support=smoothstep(-.062,.062,dz*front);
            float panel=smoothstep(.09,.84,abs(front));
            float taut=smoothstep(.026,.167,abs(dz));
            reach=lerp(weight,support,fall*panel*taut*.82);
            lift=lerp(weight,.5,fall*taut*(.47+.36*panel));
        }
        x=lerp(x,otherX,weight); y=lerp(y,otherY,lift); z=lerp(z,otherZ,reach);
    }
    gHanBindHeight = bindHeight;
    v.vertex = float4(dot(x, v.vertex), dot(y, v.vertex), dot(z, v.vertex), 1);
    UNITY_BRANCH if (any(impact.zw != 0))
    {
        // Keep the animated boots on their original footing as the source
        // shudder shifts the upper body, shield and weapon along the impact.
        float weight = handle >= 18 ? 1 : 0;
        if (handle < 18 && fmod(handle, 9) < 7)
        {
            float leg = saturate((bindHeight - .12) / .78);
            weight = leg * leg * (3 - 2 * leg);
            float slope = 6 * leg * (1 - leg) / .78;
            x.y += slope * impact.z;
            z.y += slope * impact.w;
        }
        v.vertex.xz += weight * impact.zw;
    }
    // A cloth triangle can shear. Transform its normal with the cofactor matrix.
    float3 n = float3(dot(cross(y.xyz, z.xyz), v.normal),
                      dot(cross(z.xyz, x.xyz), v.normal), dot(cross(x.xyz, y.xyz), v.normal));
    v.normal = n * rsqrt(max(dot(n, n), 1e-12));

    // Body code packed in the tens of _HanLook.w (units keep the hat/basket flags):
    //   bits 0-1 age class (0 adult, 1 child, 2 teen, 3 small child), bit 2 running lean.
    float bodyCode = floor(max(0, UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanLook).w) / 10);
    UNITY_BRANCH if (bodyCode > 0)
    {
        float ageClass = fmod(bodyCode, 4);
        bool running = bodyCode >= 4;
        UNITY_BRANCH if (ageClass > 0)
        {
            // Child proportions: shorter limbs & torso, relatively larger head (head keeps more of its size).
            float bodyScale = ageClass == 1 ? .64 : (ageClass == 2 ? .84 : .52);
            float headScale = ageClass == 1 ? .82 : (ageClass == 2 ? .92 : .76);
            float widthBody = ageClass == 1 ? .70 : (ageClass == 2 ? .86 : .62);
            const float neck = 1.42;
            float y0 = v.vertex.y;
            float headT = smoothstep(neck - .06, neck + .06, y0);
            v.vertex.y = y0 < neck ? y0 * bodyScale : neck * bodyScale + (y0 - neck) * headScale;
            v.vertex.xz *= lerp(widthBody, headScale, headT);
        }
        if (running)
        {
            // Forward lean & slightly crouched stride for a run built on the accelerated walk cycle.
            float h = max(0, v.vertex.y);
            v.vertex.z += h * .20;
            v.vertex.y -= h * .03;
        }
    }
}
float visiblePart(float pattern, float hat)
{
    if (pattern < 0) return -1;
    hat = fmod(max(0, hat), 10); // strip the packed body code
    // The street LOD's delivery basket shares the hand rig and its own visibility bit.
    if (pattern == 19) return hat - 1.5;
    return (pattern == 4 || pattern == 32) ? (hat >= 2 ? hat - 2 : hat) - .5 : 1;
}
#endif
