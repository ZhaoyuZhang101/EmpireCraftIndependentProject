using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        static readonly int StudioTintId = Shader.PropertyToID("_StudioTint");
        static Material studioMaterial;

        /// <summary>
        /// Shared studio-lit Han RT material for Layer 29 close-up portraits and 3D interior scenes.
        /// Automatically stays synchronized with the live _HanAtlas and _HanPalette textures even
        /// after military guard kits load lazily.
        /// </summary>
        internal static Material StudioSharedMaterial
        {
            get
            {
                if (assets == null) assets = new SharedAssets();
                if (!studioMaterial)
                {
                    var shader = Resources.Load<Shader>(ResourcePath + "HanStudio");
                    if (!shader) shader = assets.Material.shader;
                    studioMaterial = new Material(shader)
                    {
                        name = "Han RT Studio Portrait & Interior",
                        hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
                    };
                }
                SyncStudioTextures();
                return studioMaterial;
            }
        }

        internal static void SyncStudioTextures()
        {
            if (!studioMaterial || assets?.Material == null) return;
            var atlas = assets.Material.GetTexture("_HanAtlas");
            var palette = assets.Material.GetTexture("_HanPalette");
            if (atlas && studioMaterial.GetTexture("_HanAtlas") != atlas)
                studioMaterial.SetTexture("_HanAtlas", atlas);
            if (palette && studioMaterial.GetTexture("_HanPalette") != palette)
                studioMaterial.SetTexture("_HanPalette", palette);
        }

        /// <summary>
        /// Switches this HanTownVillager instance onto the warm 3-point studio material (with optional
        /// tunic/robe faction color tint) and sets its render layer for isolated Layer 29 studio stages.
        /// </summary>
        internal void ConfigureForStudio(int layer, uint tintRgb = 0u, float tintWeight = 0f, bool hideStrawHat = false)
        {
            gameObject.layer = layer;
            if (!body) return;
            body.sharedMaterial = StudioSharedMaterial;
            body.shadowCastingMode = ShadowCastingMode.Off;
            body.receiveShadows = false;
            if (properties == null) properties = new MaterialPropertyBlock();

            if (hideStrawHat)
            {
                var look = properties.GetVector(LookId);
                look.w = 0f; // Remove peasant straw hat for nobles/monarchs/indoor scholars!
                properties.SetVector(LookId, look);
            }

            if (tintWeight > 0.001f && tintRgb != 0u)
            {
                Color c = new Color(
                    ((tintRgb >> 16) & 255) / 255f,
                    ((tintRgb >> 8) & 255) / 255f,
                    (tintRgb & 255) / 255f,
                    Mathf.Clamp01(tintWeight));
                properties.SetColor(StudioTintId, c);
            }
            else
            {
                properties.SetColor(StudioTintId, Color.clear);
            }
            body.SetPropertyBlock(properties);
        }
    }
}
