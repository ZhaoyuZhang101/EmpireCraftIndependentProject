#ifndef ORBIS_HAN_TOWN_POSE
#define ORBIS_HAN_TOWN_POSE
sampler2D _HanAtlas;
float4 _HanAtlas_TexelSize;
float4x4 _HanWatchUpper, _HanWatchFore, _HanWatchHand;
float4x4 _HanRainUpper, _HanRainFore, _HanRainHand;
#ifdef HAN_FIELD_DRILL
    float _HanBattleClock;
    float4x4 _HanLeftShoulder, _HanLeftElbow, _HanRightShoulder, _HanRightElbow;
    float4x4 _HanBowLimb, _HanWeaponSocket;
#endif
UNITY_INSTANCING_BUFFER_START(HanPeople)
    #ifdef HAN_FIELD_DRILL
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanGunGrip)
    #endif
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanPose)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanImpact)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanClip)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanPreviousClip)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanLook)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanFooting)
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanMapNorth)
    UNITY_DEFINE_INSTANCED_PROP(float, _HanNightWatch)
    #ifdef HAN_FIELD_COLOURS
    UNITY_DEFINE_INSTANCED_PROP(float4, _HanLivery)
    #endif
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
    float clock=_Time.y;
    #ifdef HAN_FIELD_DRILL
        // Packed playback 2 is local to the single observed battlefield.
        // Infantry and their ground shadows stop on exactly the same key.
        if(pose.w==2) clock=_HanBattleClock;
    #endif
    float elapsed = max(0, clock - pose.x);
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
    x=0;y=0;z=0;
    #ifdef HAN_FIELD_DRILL
        UNITY_BRANCH if (handle>=301 && UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanGunGrip).x>1.5)
        {
            float4x4 prop=handle==301?_HanBowLimb:_HanWeaponSocket;
            x=prop[0];y=prop[1];z=prop[2];
            return;
        }
        UNITY_BRANCH if (handle>=23 && handle<=32 && UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanGunGrip).x>.5)
        {
            float4x4 joint=handle<25?_HanLeftShoulder:(handle<28?_HanLeftElbow:
                (handle<30?_HanRightShoulder:_HanRightElbow));
            x=joint[0];y=joint[1];z=joint[2];
            return;
        }
    #endif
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
// The common gait lets an empty arm hang down. For the regular soldier
// carry, flex only the forearm about its authored elbow. The held props
// translate by the same wrist displacement without pitching the shield.
// Ranged IK, guard/recoil, stowed gear, mounts and torch arms bypass this.
void militaryCarry(float handle,bool torch,inout float4 x,inout float4 y,inout float4 z)
{
    bool prop=handle==301 || handle==302;
    bool left=(handle>=25 && handle<=27) || handle==301;
    if(!left && (torch || (handle!=302 && (handle<30 || handle>32))))return;
    float c=left?.68199836:.90630779, s=left?.73135370:.42261826;
    float2 elbow=float2(1.088,-.012);
    float2 v=prop?float2(.761,.028)-elbow:-elbow;
    float2 shift=(c-1)*v+s*float2(v.y,-v.x);
    x.w+=dot(x.yz,shift);y.w+=dot(y.yz,shift);z.w+=dot(z.yz,shift);
    if(!prop)
    {
        x.yz=x.yz*c+float2(-x.z,x.y)*s;
        y.yz=y.yz*c+float2(-y.z,y.y)*s;
        z.yz=z.yz*c+float2(-z.z,z.y)*s;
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
    bool down=pose.w<-1 && pose.w>-2;
    bool horse=false;
    bool rider=false;
    float fall=saturate((-pose.w-1.125)/.75);
    UNITY_BRANCH if(down)
    {
        // The encounter pose bank contains the on-foot body. Mounted
        // channels 245..282 alias that body while a rider is thrown.
        horse=handle>=285 && handle<=300;
        rider=handle>=245 && handle<=282;
        if(horse)
        {
            pose.xy=0;
        }
        else if(rider)
        {
            if(handle==277 && v.part.w>=40)v.part.w=-1;
            handle=handle>=280?handle-38:handle-245;
            if(skin!=0u)
            {
                uint other=skin>>8;
                other=other>=280u?other-38u:other-245u;
                skin=(other<<8)|(skin&255u);
            }
        }
        else if(handle==283 || handle==284)v.part.w=-1;
    }
    float bindHeight=v.vertex.y;
    if(holdingTorch && handle==302)v.part.w=-1;
    bool carry=pose.y<98 && (v.part.w>=40 || (v.part.w==26 && ((uint)v.part.z & 64u)!=0));
    #ifdef HAN_FIELD_DRILL
        carry=carry && UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanGunGrip).x<.5;
    #endif
    residentRows(handle,pose,impact,bindHeight,holdingTorch,v.part.w==5,v.fabric.xy,x,y,z);
    if(carry)militaryCarry(handle,holdingTorch,x,y,z);
    UNITY_BRANCH if(skin!=0u)
    {
        float4 otherX,otherY,otherZ;
        residentRows((float)(skin>>8),pose,impact,bindHeight,holdingTorch,false,0,otherX,otherY,otherZ);
        if(carry)militaryCarry((float)(skin>>8),holdingTorch,otherX,otherY,otherZ);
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
    #ifdef HAN_FIELD_DRILL
        // The front rank bends knees toward the firing line. Boots stay on
        // the same surface and grip points follow the descending shoulders.
        float lower=UNITY_ACCESS_INSTANCED_PROP(HanPeople,_HanGunGrip).y;
        UNITY_BRANCH if(lower>0)
        {
            float leg=saturate((bindHeight-.11)/.75);
            v.vertex.y-=lower*smoothstep(0,1,leg);
            v.vertex.z+=lower*3.45*leg*(1-leg);
        }
    #endif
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
    UNITY_BRANCH if(down)
    {
        float settle=smoothstep(.21,.88,fall);
        if(horse)
        {
            // Roll from the withers onto the side, keeping the harness
            // together and clear of the dismounted figure.
            float c,s;
            sincos(1.53*settle,s,c);
            float2 h=v.vertex.xy-float2(0,1.105);
            v.vertex.xy=float2(c*h.x-s*h.y,s*h.x+c*h.y)+float2(-.72*settle,1.105-.781*settle);
            float4 ox=x;
            x=ox*c-y*s;y=ox*s+y*c;
        }
        else if(rider)
        {
            v.vertex.x+=.46*settle;
            v.vertex.y+=.51*(1-smoothstep(0,.56,fall));
        }
        else if(handle>=301)
        {
            // Do not leave a rigid pike sticking upright from a fallen
            // model. The hand loosens and equipment settles to ground.
            v.vertex.y=lerp(v.vertex.y,.045+.031*saturate(v.vertex.y),settle);
            v.vertex.x+=(handle==301?-.27:.18)*settle;
        }
    }
    // A cloth triangle can shear. Transform its normal with the cofactor matrix.
    float3 n = float3(dot(cross(y.xyz, z.xyz), v.normal),
                      dot(cross(z.xyz, x.xyz), v.normal), dot(cross(x.xyz, y.xyz), v.normal));
    v.normal = n * rsqrt(max(dot(n, n), 1e-12));

    // Body code packed in the tens of _HanLook.w (units keep the hat/basket flags):
    //   bits 0-1 age class (0 adult, 1 child, 2 teen, 3 small child),
    //   bit 2 running lean, bit 3 fitted court mantle or sash (handled by tailoring).
    float bodyCode = floor(max(0, UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanLook).w) / 10);
    bodyCode=fmod(bodyCode,8);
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
