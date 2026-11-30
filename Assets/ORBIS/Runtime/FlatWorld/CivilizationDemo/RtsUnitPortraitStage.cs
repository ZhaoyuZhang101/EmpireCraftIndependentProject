using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Live 3D RTS Unit Portrait ("大头贴") renderer inspired by Warcraft III / StarCraft II / Total War.
    /// Renders an animated 3D shoulder-up portrait bust matched to the selected unit's arm (Infantry /
    /// Archer / Cavalry / Artillery) and faction TeamRgb onto a crisp MSAA RenderTexture on Layer 29.
    /// </summary>
    public sealed class RtsUnitPortraitStage : IDisposable
    {
        const int PortraitLayer = 29;
        static readonly Vector3 StageOrigin = new Vector3(0f, -1440f, 0f);
        static readonly int LanternAId = Shader.PropertyToID("_LanternA");
        static readonly int LanternBId = Shader.PropertyToID("_LanternB");
        static readonly int SpeakerSpotId = Shader.PropertyToID("_SpeakerSpot");

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;

        GameObject backdropGo;
        TownArchitecture.InteriorScholarRig bustRig;
        GameObject propGo;

        RtsArmType loadedArm = (RtsArmType)255;
        uint loadedRgb;
        float animTime;
        bool disposed;

        public RenderTexture Texture => renderTexture;

        public RtsUnitPortraitStage(int size = 200)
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
            stageCam = camGo.AddComponent<Camera>();
            stageCam.enabled = false;
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            stageCam.backgroundColor = new Color(0.11f, 0.085f, 0.072f, 1f);
            stageCam.cullingMask = 1 << PortraitLayer;
            stageCam.fieldOfView = 32f;
            stageCam.nearClipPlane = 0.1f;
            stageCam.farClipPlane = 15f;
            stageCam.targetTexture = renderTexture;
            stageCam.transform.position = StageOrigin + new Vector3(0.14f, 1.18f, -2.35f);
            stageCam.transform.LookAt(StageOrigin + new Vector3(0f, 1.04f, 0f), Vector3.up);
        }

        public void SyncAndRender(RtsArmType arm, uint teamRgb, bool inCombat, float dt)
        {
            if (disposed || !stageCam || !renderTexture) return;
            if (loadedArm != arm || loadedRgb != teamRgb || bustRig == null)
            {
                RebuildPortrait(arm, teamRgb);
            }

            animTime += Mathf.Min(0.06f, Mathf.Max(0f, dt));
            float pace = inCombat ? 3.2f : 1.35f;
            if (bustRig?.Head != null)
            {
                float yaw = Mathf.Sin(animTime * pace) * (inCombat ? 14f : 8f);
                float pitch = Mathf.Sin(animTime * pace * 0.7f) * 4f - 2f;
                bustRig.Head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            if (bustRig?.Body != null)
            {
                float breathe = Mathf.Sin(animTime * 2.2f) * 0.014f;
                bustRig.Body.localPosition = new Vector3(0f, breathe, 0f);
            }
            if (bustRig?.RightArm != null)
            {
                float armSwing = inCombat ? (22f + Mathf.Sin(animTime * 4.5f) * 12f) : 10f;
                bustRig.RightArm.localRotation = Quaternion.Euler(armSwing, 0f, -6f);
            }

            var mat = TownArchitecture.InteriorSharedMaterial;
            mat.SetVector(LanternAId, new Vector4(StageOrigin.x - 1.4f, StageOrigin.y + 2.2f, StageOrigin.z - 1.4f, 6.5f));
            mat.SetVector(LanternBId, new Vector4(StageOrigin.x + 1.5f, StageOrigin.y + 1.8f, StageOrigin.z - 1.0f, 6.0f));
            mat.SetVector(SpeakerSpotId, new Vector4(StageOrigin.x, StageOrigin.y + 1.35f, StageOrigin.z - 0.35f, 1.0f));

            stageCam.Render();
        }

        void RebuildPortrait(RtsArmType arm, uint teamRgb)
        {
            ClearContents();
            loadedArm = arm;
            loadedRgb = teamRgb;

            uint safeRgb = teamRgb != 0 ? teamRgb : 0xC94B38u;
            uint accent = arm == RtsArmType.Cavalry ? 0xE8C25Au
                : arm == RtsArmType.Artillery ? 0xD89A48u
                : arm == RtsArmType.Archer ? 0x98B874u
                : 0xC8B278u;

            // 1. Heraldic Faction Backdrop Shield + Banner Panel behind soldier bust
            backdropGo = TownArchitecture.BuildPortraitBackdrop(root.transform, safeRgb, accent, PortraitLayer);

            // 2. Articulated 3D Soldier Bust tailored per RtsArmType!
            bool armored = arm == RtsArmType.Infantry || arm == RtsArmType.Cavalry;
            bustRig = TownArchitecture.CreateInteriorCharacter(
                root.transform, $"PortraitBust_{arm}",
                robeRgb: safeRgb, accentRgb: accent,
                isFemale: false, isChild: false,
                isMonarch: arm == RtsArmType.Cavalry, // Plumed/crested helm & broad pauldrons for Cavalry!
                isGuard: armored && arm != RtsArmType.Cavalry,
                layer: PortraitLayer);
            bustRig.Root.localPosition = Vector3.zero;
            bustRig.Root.localRotation = Quaternion.Euler(0f, -10f, 0f);

            // 3. Signature Arm Prop peeking into portrait frame (Shield / Bow & Quiver / Cannon Barrel / Lance)
            propGo = TownArchitecture.BuildPortraitArmProp(root.transform, arm, safeRgb, PortraitLayer);
        }

        void ClearContents()
        {
            if (backdropGo) { UnityEngine.Object.Destroy(backdropGo); backdropGo = null; }
            if (propGo) { UnityEngine.Object.Destroy(propGo); propGo = null; }
            if (bustRig?.Root) { UnityEngine.Object.Destroy(bustRig.Root.gameObject); bustRig = null; }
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
