using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // The hand-work clip bends the crew over the field chest. Using the same
        // pose block keeps the outline, local lighting and posed shadow together.
        internal void SetArtilleryCue(float progress)
        {
            if (GuardRole != TownGuardRole.Artillery) return;
            float at = 68 + Mathf.Clamp01(progress) * 29;
            int a = Mathf.FloorToInt(at);
            properties.SetVector(PoseId, new Vector4(a, Mathf.Min(a + 1, 97), at - a, 0));
            body.SetPropertyBlock(properties);
        }
    }
}
