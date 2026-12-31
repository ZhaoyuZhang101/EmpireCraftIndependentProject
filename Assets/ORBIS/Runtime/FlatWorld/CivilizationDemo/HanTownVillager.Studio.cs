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

        MeshRenderer studioCrown;
        Mesh studioCrownMesh;

        internal float StudioHatHeight => assets.HeadwearFit(AppearanceIndex).m13;

        // Portraits have no field clock. Update the same dye vector as the
        // live regiment without attaching its simulation or changing playback.
        internal void SetStudioLivery(Color dye)
        {
            properties.SetVector(LiveryId, dye);
            body.SetPropertyBlock(properties);
        }

        // A rigid prop on the same atlas as the head. The shader now applies
        // idle/work cross-fades and the child's proportions once, in exactly
        // the same order as on the face. No per-frame transform callback.
        void FitStudioCrown(int layer)
        {
            if(studioCrown)
            {
                studioCrown.gameObject.layer=layer;
                studioCrown.SetPropertyBlock(properties);
                return;
            }
            var mesh=TownArchitecture.Wearable(StreetGear.Diadem,cultureFamily,false);
            studioCrownMesh=mesh;
            mesh.name="StudioImperialCrown";
            var points=mesh.vertices;
            var normals=mesh.normals;
            var dyes=mesh.colors32;
            var parts=new Vector4[points.Length];
            var fabric=new Vector4[points.Length];
            var fit=assets.HeadwearFit(AppearanceIndex);
            var normal=fit.inverse.transpose;
            for(int i=0;i<points.Length;i++)
            {
                var p=points[i];
                var c=dyes[i];
                int rgb=(c.r<<16)|(c.g<<8)|c.b;
                bool metal=c.r>190 && c.g>125 && c.b<150;
                parts[i]=new Vector4(242,metal?189:191,rgb,metal?43:45);
                fabric[i]=new Vector4(p.x,p.y+1.6f,p.z,0);
                points[i]=fit.MultiplyPoint3x4(p);
                normals[i]=normal.MultiplyVector(normals[i]).normalized;
            }
            mesh.vertices=points;
            mesh.normals=normals;
            mesh.SetUVs(0,parts);
            mesh.SetUVs(1,fabric);
            mesh.bounds=bodyMesh.sharedMesh.bounds;
            mesh.UploadMeshData(true);
            var crown=new GameObject("ImperialCrown"){layer=layer};
            crown.transform.SetParent(transform,false);
            crown.AddComponent<MeshFilter>().sharedMesh=mesh;
            studioCrown=crown.AddComponent<MeshRenderer>();
            studioCrown.sharedMaterial=body.sharedMaterial;
            studioCrown.shadowCastingMode=ShadowCastingMode.Off;
            studioCrown.receiveShadows=false;
            studioCrown.SetPropertyBlock(properties);
        }

        void ReleaseStudioCrown(bool ownerDestroyed=false)
        {
            if(studioCrown && !ownerDestroyed)
            {
                studioCrown.enabled=false;
                if(Application.isPlaying)Destroy(studioCrown.gameObject);
                else DestroyImmediate(studioCrown.gameObject);
            }
            studioCrown=null;
            if(studioCrownMesh)
            {
                if(Application.isPlaying)Destroy(studioCrownMesh);
                else DestroyImmediate(studioCrownMesh);
                studioCrownMesh=null;
            }
        }

        /// <summary>
        /// Switches this HanTownVillager instance onto the warm 3-point studio material (with optional
        /// tunic/robe faction color tint) and sets its render layer for isolated Layer 29 studio stages.
        /// </summary>
        internal void ConfigureForStudio(int layer, uint tintRgb = 0u, float tintWeight = 0f, bool hideStrawHat = false, bool crown = false)
        {
            gameObject.layer = layer;
            if (!body) return;
            body.sharedMaterial = StudioSharedMaterial;
            body.shadowCastingMode = ShadowCastingMode.Off;
            body.receiveShadows = false;
            if (properties == null) properties = new MaterialPropertyBlock();

            crown &= GuardRole == TownGuardRole.Civilian;
            if (!crown && studioCrownMesh)
            {
                ReleaseStudioCrown();
                ApplyLifeLook();
            }
            if (hideStrawHat || crown)
            {
                var look = properties.GetVector(LookId);
                // An indoor resident can wear loose hair again. A crown
                // still requires room under its lower band.
                look.w -= Mathf.Repeat(look.w, 10f);
                const int covered = 8192 << 8;
                look.z = crown ? (int)look.z | covered : (int)look.z & ~covered;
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
            if(crown)FitStudioCrown(layer);
        }
    }
}
