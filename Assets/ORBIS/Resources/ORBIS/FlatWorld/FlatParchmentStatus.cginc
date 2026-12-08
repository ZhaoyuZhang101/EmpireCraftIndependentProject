#ifndef ORBIS_FLAT_PARCHMENT_STATUS
#define ORBIS_FLAT_PARCHMENT_STATUS

// The elected ownership ID indexes a compact R8 table. Load uses no sampler state.
Texture2D _ParchmentStates;
float _ParchmentStateWidth;

float FlatStatusLine(float distance, float center, float radius)
{
    return 1 - smoothstep(max(0, radius - .50), radius + .50, abs(distance - center));
}

float3 FlatParchmentStatus(float3 ground, float region, float edge, float owned, float sheetLight)
{
    [branch] if (_ParchmentStateWidth < 1 || region < 1 || owned <= 0 || edge > 7.75) return ground;
    uint id = (uint)region, width = (uint)_ParchmentStateWidth;
    uint flags = (uint)round(_ParchmentStates.Load(int3(id % width, id / width, 0)).r * 255);
    float stroke = 0;
    float3 ink = 0;
    if ((flags & 4u) != 0u)
    {
        ink = FlatColor(float3(.72, .15, .09));
        stroke = FlatStatusLine(edge, 1.70, 1.22);
    }
    else if ((flags & 2u) != 0u)
    {
        ink = FlatColor(float3(.035, .45, .37));
        stroke = max(FlatStatusLine(edge, .82, .53), FlatStatusLine(edge, 2.88, .55));
    }
    else if ((flags & 1u) != 0u)
    {
        ink = FlatColor(float3(.19, .31, .61));
        stroke = FlatStatusLine(edge, 1.75, .72);
    }
    ground = lerp(ground, ink * sheetLight, stroke * owned * .94);
    bool disaster = (flags & 8u) != 0u;
    if (disaster) ground = lerp(ground, FlatColor(float3(.69, .33, .065)) * sheetLight,
                                FlatStatusLine(edge, 4.30, .77) * owned * .94);
    if ((flags & 16u) != 0u) ground = lerp(ground, FlatColor(float3(.49, .17, .56)) * sheetLight,
                                        FlatStatusLine(edge, disaster ? 6.50 : 4.30, .74) * owned * .94);
    return ground;
}
#endif
