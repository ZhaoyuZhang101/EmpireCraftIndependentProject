using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Live 3D RTS Unit Portrait ("大头贴") Studio Renderer inspired by Total War & Warcraft III.
    /// Renders the ACTUAL rigged, culture-dressed HanTownVillager soldier (Infantry / Archer /
    /// mounted Cavalry warhorse / Artillery gunner + bronze cannon) shaded with HanStudio 3-point
    /// hero lighting & golden rim contour against a sculpted vaulted stone & heraldic banner niche.
    /// </summary>
    public sealed class RtsUnitPortraitStage : IDisposable
    {
        const int PortraitLayer = 29;
        static readonly Vector3 StageOrigin = new Vector3(0f, -1440f, 0f);

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;

        GameObject backdropGo;
        TownArchitecture.InteriorScholarRig unitRig;

        RtsArmType loadedArm = (RtsArmType)255;
        string loadedCulture;
        uint loadedRgb;
        float animTime;
        bool disposed;

        public RenderTexture Texture => renderTexture;

        public RtsUnitPortraitStage(int size = 256)
        {
            root = new GameObject("RTS_UnitPortraitStage")
            {
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            root.transform.position = StageOrigin;
            root.layer = PortraitLayer;

            renderTexture = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32)
            {
                name = "RTS_UnitPortraitRT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            renderTexture.Create();

            var camGo = new GameObject("PortraitCamera") { layer = PortraitLayer };
            camGo.transform.SetParent(root.transform, false);
            stageCam = camGo.AddComponent<Camera>(); camGo.AddComponent<EmpireCraft.UI.GongbiGrade>().followMapLayer = false; // 工笔设色, as the world camera
            stageCam.enabled = false;
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            stageCam.backgroundColor = new Color(0.085f, 0.066f, 0.056f, 1f);
            stageCam.cullingMask = 1 << PortraitLayer;
            stageCam.fieldOfView = 30f;
            stageCam.nearClipPlane = 0.08f;
            stageCam.farClipPlane = 18f;
            stageCam.targetTexture = renderTexture;
        }

        public void SyncAndRender(RtsArmType arm, uint teamRgb, bool inCombat, float dt, string cultureFamily = "Huaxia")
        {
            if (disposed || !stageCam || !renderTexture) return;
            string fam = string.IsNullOrEmpty(cultureFamily) ? "Huaxia" : cultureFamily;
            if (loadedArm != arm || loadedRgb != teamRgb || loadedCulture != fam || unitRig == null)
                RebuildPortrait(arm, teamRgb, fam);

            animTime += Mathf.Min(0.06f, Mathf.Max(0f, dt));

            if (unitRig?.Actor != null)
                unitRig.Actor.SetMotion(inCombat ? 0.32f : 0f, false);

            // Subtle living hero sway & breathing so the 3D portrait feels responsive and alive
            if (unitRig?.Root != null)
            {
                float baseYaw = arm == RtsArmType.Cavalry ? -48f
                    : arm == RtsArmType.Artillery ? 32f
                    : -16f;
                float sway = Mathf.Sin(animTime * (inCombat ? 2.1f : 0.95f)) * (inCombat ? 6.5f : 4.0f);
                unitRig.Root.localRotation = Quaternion.Euler(0f, baseYaw + sway, 0f);
            }

            // Warm 3-point hero portrait illumination with front-facial key & golden torch rim
            float flicker = inCombat ? (0.95f + 0.08f * Mathf.Sin(animTime * 9.5f)) : 1f;
            float spotY = arm == RtsArmType.Cavalry ? 2.10f : arm == RtsArmType.Artillery ? 1.30f : 1.55f;
            TownArchitecture.SyncStudioLighting(
                lanternA: new Vector4(StageOrigin.x - 1.35f, StageOrigin.y + 2.05f, StageOrigin.z - 1.25f, 6.6f),
                lanternB: new Vector4(StageOrigin.x + 1.45f, StageOrigin.y + 1.85f, StageOrigin.z - 1.05f, 6.2f),
                speakerSpot: new Vector4(StageOrigin.x + 0.12f, StageOrigin.y + spotY, StageOrigin.z - 0.85f, 1.28f * flicker),
                keyDir: new Vector3(-0.26f, 0.56f, -0.79f),
                keyColor: new Color(1.22f, 1.09f, 0.92f, 1f),
                rimColor: inCombat ? new Color(1.38f, 0.80f, 0.38f, 1f) : new Color(1.16f, 0.92f, 0.54f, 1f));

            stageCam.Render();
        }

        void RebuildPortrait(RtsArmType arm, uint teamRgb, string cultureFamily)
        {
            ClearContents();
            loadedArm = arm;
            loadedRgb = teamRgb;
            loadedCulture = cultureFamily;

            uint safeRgb = teamRgb != 0 ? teamRgb : 0xC94B38u;
            uint accent = arm == RtsArmType.Cavalry ? 0xE8C25Au
                : arm == RtsArmType.Artillery ? 0xD89A48u
                : arm == RtsArmType.Archer ? 0x98B874u
                : 0xD4B878u;

            // 1. Vaulted stone arch niche + pleated heraldic faction war banner + glowing sconces
            backdropGo = TownArchitecture.BuildPortraitBackdrop(root.transform, safeRgb, accent, PortraitLayer);

            // 2. Authentic rigged HanTownVillager soldier matching Realm Culture & Military Arm!
            TownGuardRole role = arm switch
            {
                RtsArmType.Archer => TownGuardRole.Archer,
                RtsArmType.Cavalry => TownGuardRole.Cavalry,
                RtsArmType.Artillery => TownGuardRole.Artillery,
                _ => TownGuardRole.Infantry
            };
            int seed = ((int)arm + 1) * 131 + (cultureFamily.GetHashCode() & 0x7fff);
            unitRig = TownArchitecture.CreateStudioCharacter(
                root.transform, $"PortraitSoldier_{cultureFamily}_{arm}",
                cultureFamily, seed,
                robeRgb: safeRgb, accentRgb: accent,
                isFemale: false, isChild: false, isMonarch: false, isGuard: true, isScholar: false,
                guardRole: role, layer: PortraitLayer);
            unitRig.Root.localPosition = Vector3.zero;

            // 3. Arm-tailored hero portrait camera framing (chest-up for foot soldiers, dramatic 3/4 for horse & cannon!)
            switch (arm)
            {
                case RtsArmType.Cavalry:
                    // Heroic 3/4 rider bust: horse neck & head sweep across the lower frame, rider's helmet & armor fill the top!
                    unitRig.Root.localPosition = new Vector3(0.10f, 0.0f, 0.10f);
                    // Lift the niche so its lintel & crest sit above the mounted rider instead of cluttering the frame
                    if (backdropGo) backdropGo.transform.localPosition = new Vector3(0f, 0.55f, 0.15f);
                    stageCam.fieldOfView = 24f;
                    stageCam.transform.position = StageOrigin + new Vector3(0.80f, 2.32f, -2.30f);
                    stageCam.transform.LookAt(StageOrigin + new Vector3(0.04f, 2.10f, 0.06f), Vector3.up);
                    break;
                case RtsArmType.Artillery:
                    // Because CreateStudioCharacter rotates HanTownVillager 180deg, the bronze cannon sits at local (-0.41, 0.84, -1.50).
                    // Yawing +32deg and framing from front-left showcases BOTH the gunner and his gleaming bronze cannon + wheel!
                    unitRig.Root.localPosition = new Vector3(0.24f, 0.0f, 0.32f);
                    stageCam.fieldOfView = 36f;
                    stageCam.transform.position = StageOrigin + new Vector3(-0.56f, 1.46f, -2.70f);
                    stageCam.transform.LookAt(StageOrigin + new Vector3(0.04f, 1.12f, -0.18f), Vector3.up);
                    break;
                case RtsArmType.Archer:
                    stageCam.fieldOfView = 29f;
                    stageCam.transform.position = StageOrigin + new Vector3(0.24f, 1.44f, -1.74f);
                    stageCam.transform.LookAt(StageOrigin + new Vector3(0.00f, 1.32f, 0.00f), Vector3.up);
                    break;
                default: // Infantry
                    stageCam.fieldOfView = 29f;
                    stageCam.transform.position = StageOrigin + new Vector3(0.22f, 1.46f, -1.68f);
                    stageCam.transform.LookAt(StageOrigin + new Vector3(0.00f, 1.34f, 0.00f), Vector3.up);
                    break;
            }
        }

        void ClearContents()
        {
            if (backdropGo) { UnityEngine.Object.Destroy(backdropGo); backdropGo = null; }
            if (unitRig?.Root) { UnityEngine.Object.Destroy(unitRig.Root.gameObject); unitRig = null; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearContents();
            if (stageCam) stageCam.targetTexture = null;
            if (renderTexture) { renderTexture.Release(); UnityEngine.Object.Destroy(renderTexture); }
            if (root) UnityEngine.Object.Destroy(root);
        }
    }
}
