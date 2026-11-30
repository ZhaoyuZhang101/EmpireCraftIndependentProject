using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Isolated live 3D Academy Interior diorama renderer. Lives far off-planet at (0, -720, 0) on dedicated
    /// Layer 29, rendering on demand into a crisp MSAA RenderTexture so the main planet/town camera is never disturbed.
    /// </summary>
    public sealed class AcademyInteriorStage : IDisposable
    {
        const int InteriorLayer = 29;
        static readonly Vector3 StageOrigin = new Vector3(0f, -720f, 0f);
        static readonly int LanternAId = Shader.PropertyToID("_LanternA");
        static readonly int LanternBId = Shader.PropertyToID("_LanternB");
        static readonly int SpeakerSpotId = Shader.PropertyToID("_SpeakerSpot");

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;
        GameObject hallGo;
        TownArchitecture.InteriorScholarRig leftSpeaker, rightSpeaker;
        readonly List<(Transform root, Transform head, float baseYaw)> audience = new List<(Transform, Transform, float)>();

        Vector3 spotPos;
        float animTime;
        float orbitYaw, orbitPitch;
        int camPreset; // 0 = Full Hall, 1 = Left Speaker, 2 = Right Speaker
        Vector3 curCamPos, curLookAt;
        bool camInitialized;
        bool disposed;

        public RenderTexture Texture => renderTexture;
        public int CameraPreset => camPreset;

        public AcademyInteriorStage(int width = 1024, int height = 520)
        {
            root = new GameObject("AW3_AcademyInteriorStage")
            {
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            root.transform.position = StageOrigin;
            root.layer = InteriorLayer;

            renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "AW3_AcademyInteriorRT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            renderTexture.Create();

            var camGo = new GameObject("InteriorCamera") { layer = InteriorLayer };
            camGo.transform.SetParent(root.transform, false);
            stageCam = camGo.AddComponent<Camera>();
            stageCam.enabled = false; // Rendered cleanly on demand in Tick()
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            stageCam.backgroundColor = new Color(0.085f, 0.068f, 0.058f, 1f);
            stageCam.cullingMask = 1 << InteriorLayer;
            stageCam.fieldOfView = 40f;
            stageCam.nearClipPlane = 0.25f;
            stageCam.farClipPlane = 45f;
            stageCam.targetTexture = renderTexture;
        }

        public void Load(AW3DebateScript script)
        {
            ClearContents();
            if (script == null) return;

            var style = TownArchitecture.ResolveAcademyStyle(script.ArchitectureFamily, script.CivCircle);
            int tier = Mathf.Clamp(script.AcademyLevel, 1, TownArchitecture.AcademyTierCount);
            hallGo = TownArchitecture.AcademyInteriorHall(root.transform, style, tier, InteriorLayer);

            float daisTop = 0.04f + (tier == 1 ? 0.18f : tier == 2 ? 0.24f : 0.30f);

            // Spawn Speaker 1 (Left Podium) & Speaker 2 (Right Podium) facing diagonally toward each other and camera
            uint accent1 = 0xD9AD65u;
            uint accent2 = 0xE4D4B4u;
            leftSpeaker = TownArchitecture.CreateInteriorScholar(
                root.transform, "Speaker_Left_" + script.FirstSpeakerName,
                script.FirstSchoolRgb, accent1, isMaster: true, InteriorLayer);
            leftSpeaker.BaseLocalPos = new Vector3(-1.65f, daisTop, 0.95f);
            leftSpeaker.BaseLocalRot = Quaternion.Euler(0f, -58f, 0f);
            leftSpeaker.Root.localPosition = leftSpeaker.BaseLocalPos;
            leftSpeaker.Root.localRotation = leftSpeaker.BaseLocalRot;

            rightSpeaker = TownArchitecture.CreateInteriorScholar(
                root.transform, "Speaker_Right_" + script.SecondSpeakerName,
                script.SecondSchoolRgb, accent2, isMaster: true, InteriorLayer);
            rightSpeaker.BaseLocalPos = new Vector3(1.65f, daisTop, 0.95f);
            rightSpeaker.BaseLocalRot = Quaternion.Euler(0f, 58f, 0f);
            rightSpeaker.Root.localPosition = rightSpeaker.BaseLocalPos;
            rightSpeaker.Root.localRotation = rightSpeaker.BaseLocalRot;

            // Spawn Seated Audience Scholars (听讲诸生) along left & right benches
            uint[] audRobes = { 0x4E6474u, 0x6F5B49u, 0x456B5Eu, 0x8A4E44u, 0x6B5872u, 0x7A6D4Eu };
            int rowsPerSide = tier >= 3 ? 2 : 1;
            int seatsPerRow = tier >= 2 ? 3 : 2;
            int idx = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < rowsPerSide; row++)
                {
                    float bx = side * (2.65f + row * 1.10f);
                    for (int s = 0; s < seatsPerRow; s++)
                    {
                        float bz = Mathf.Lerp(-2.35f, -0.55f, seatsPerRow == 1 ? 0.5f : s / (float)(seatsPerRow - 1));
                        uint robe = (idx % 4 == 0) ? script.FirstSchoolRgb
                            : (idx % 4 == 1) ? script.SecondSchoolRgb
                            : audRobes[idx % audRobes.Length];
                        var (aroot, ahead) = TownArchitecture.CreateSeatedAudienceScholar(
                            root.transform, "Audience_" + idx, robe, 0xC8A460u, InteriorLayer);
                        aroot.localPosition = new Vector3(bx, 0.04f, bz);
                        // Face toward central debate dais (0, 0, 0.95); model local front is -Z
                        Vector3 toDais = new Vector3(0f - bx, 0f, 0.95f - bz);
                        float yaw = Mathf.Atan2(-toDais.x, -toDais.z) * Mathf.Rad2Deg;
                        aroot.localRotation = Quaternion.Euler(0f, yaw, 0f);
                        audience.Add((aroot, ahead, yaw));
                        idx++;
                    }
                }
            }

            // Configure interior shader lanterns in world space (matching visible lantern height)
            float wallH = tier == 1 ? 3.55f : tier == 2 ? 4.30f : 5.20f;
            float lx = tier >= 3 ? 2.75f : 2.30f;
            float ly = Mathf.Min(wallH - 1.05f, 3.32f);
            var mat = TownArchitecture.InteriorSharedMaterial;
            mat.SetVector(LanternAId, new Vector4(StageOrigin.x - lx, StageOrigin.y + ly, StageOrigin.z + 0.35f, 7.6f));
            mat.SetVector(LanternBId, new Vector4(StageOrigin.x + lx, StageOrigin.y + ly, StageOrigin.z + 0.35f, 7.6f));

            spotPos = StageOrigin + new Vector3(0f, 1.45f, 0.95f);
            orbitYaw = 0f;
            orbitPitch = 0f;
            camPreset = 0;
            camInitialized = false;
            animTime = 0f;

            Tick(0.016f, 0, AW3DebateMood.Assertive);
        }

        public void SetCameraPreset(int preset)
        {
            camPreset = Mathf.Clamp(preset, 0, 2);
            orbitYaw = 0f;
            orbitPitch = 0f;
        }

        public void Orbit(float deltaYawDeg, float deltaPitchDeg)
        {
            orbitYaw = Mathf.Clamp(orbitYaw + deltaYawDeg, -42f, 42f);
            orbitPitch = Mathf.Clamp(orbitPitch + deltaPitchDeg, -12f, 16f);
        }

        public void Tick(float dt, int activeSpeakerSlot, AW3DebateMood mood)
        {
            if (disposed || !stageCam || !renderTexture) return;
            animTime += Mathf.Min(0.08f, Mathf.Max(0f, dt));

            // 1. Animate Left & Right Speakers
            AnimateSpeaker(leftSpeaker, activeSpeakerSlot == 0, activeSpeakerSlot == 1, mood, +1f);
            AnimateSpeaker(rightSpeaker, activeSpeakerSlot == 1, activeSpeakerSlot == 0, mood, -1f);

            // 2. Animate Seated Audience turning heads toward active speaker & nodding
            float targetHeadYaw = activeSpeakerSlot == 0 ? -18f : activeSpeakerSlot == 1 ? 18f : 0f;
            float nod = mood == AW3DebateMood.Triumph || mood == AW3DebateMood.Accord
                ? Mathf.Sin(animTime * 4.5f) * 8f
                : Mathf.Sin(animTime * 1.6f) * 2.5f;
            for (int i = 0; i < audience.Count; i++)
            {
                var (_, head, _) = audience[i];
                if (!head) continue;
                float phase = i * 0.7f;
                var want = Quaternion.Euler(nod * Mathf.Cos(phase * 0.5f), targetHeadYaw, 0f);
                head.localRotation = Quaternion.Slerp(head.localRotation, want, Mathf.Clamp01(dt * 6f));
            }

            // 3. Smoothly shift active speaker warm spotlight
            Vector3 desiredSpot = activeSpeakerSlot == 0 && leftSpeaker != null
                ? leftSpeaker.Root.position + Vector3.up * 1.15f
                : activeSpeakerSlot == 1 && rightSpeaker != null
                    ? rightSpeaker.Root.position + Vector3.up * 1.15f
                    : StageOrigin + new Vector3(0f, 1.45f, 0.95f);
            spotPos = camInitialized ? Vector3.Lerp(spotPos, desiredSpot, Mathf.Clamp01(dt * 6f)) : desiredSpot;
            TownArchitecture.InteriorSharedMaterial.SetVector(SpeakerSpotId, new Vector4(spotPos.x, spotPos.y, spotPos.z, 1.0f));

            // 4. Smooth Camera Positioning (Preset + User Orbit)
            Vector3 baseOffset;
            Vector3 lookTargetLocal;
            if (camPreset == 1)
            {
                baseOffset = new Vector3(-2.15f, 2.55f, -3.55f);
                lookTargetLocal = new Vector3(-0.75f, 1.45f, 0.95f);
            }
            else if (camPreset == 2)
            {
                baseOffset = new Vector3(2.15f, 2.55f, -3.55f);
                lookTargetLocal = new Vector3(0.75f, 1.45f, 0.95f);
            }
            else
            {
                baseOffset = new Vector3(0f, 3.05f, -6.75f);
                lookTargetLocal = new Vector3(0f, 1.72f, 0.95f);
            }

            Quaternion orbitRot = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            Vector3 relCam = orbitRot * (baseOffset - lookTargetLocal) + lookTargetLocal;
            Vector3 wantPos = StageOrigin + relCam;
            Vector3 wantLook = StageOrigin + lookTargetLocal;

            if (!camInitialized)
            {
                curCamPos = wantPos;
                curLookAt = wantLook;
                camInitialized = true;
            }
            else
            {
                float k = Mathf.Clamp01(dt * 7.5f);
                curCamPos = Vector3.Lerp(curCamPos, wantPos, k);
                curLookAt = Vector3.Lerp(curLookAt, wantLook, k);
            }

            stageCam.transform.position = curCamPos;
            stageCam.transform.LookAt(curLookAt, Vector3.up);
            stageCam.Render();
        }

        void AnimateSpeaker(TownArchitecture.InteriorScholarRig rig, bool speaking, bool listening, AW3DebateMood mood, float towardCenterSign)
        {
            if (rig == null || !rig.Root) return;
            float speed = mood == AW3DebateMood.Rebuttal ? 6.2f : mood == AW3DebateMood.Assertive ? 4.8f : 3.2f;
            float stepForward = speaking ? 0.24f : (listening && mood == AW3DebateMood.Rebuttal ? -0.06f : 0f);
            Vector3 wantPos = rig.BaseLocalPos + new Vector3(towardCenterSign * stepForward, 0f, speaking ? -0.08f : 0f);
            rig.Root.localPosition = Vector3.Lerp(rig.Root.localPosition, wantPos, 0.16f);

            float gesture = speaking ? (28f + Mathf.Sin(animTime * speed) * (mood == AW3DebateMood.Rebuttal ? 28f : 18f)) : 6f;
            float lGesture = speaking ? (10f + Mathf.Cos(animTime * speed * 0.8f) * 12f) : 4f;
            rig.RightArm.localRotation = Quaternion.Euler(gesture, 0f, speaking ? -10f : 0f);
            rig.LeftArm.localRotation = Quaternion.Euler(lGesture, 0f, speaking ? 8f : 0f);

            float headPitch = speaking ? Mathf.Sin(animTime * speed * 1.15f) * 7f : (listening ? 3f : 0f);
            float headYaw = speaking ? Mathf.Sin(animTime * 1.4f) * 10f : 0f;
            rig.Head.localRotation = Quaternion.Euler(headPitch, headYaw, 0f);

            float bob = speaking ? Mathf.Abs(Mathf.Sin(animTime * speed * 0.5f)) * 0.03f : 0f;
            rig.Body.localPosition = new Vector3(0f, bob, 0f);
        }

        /// <summary>Returns normalized (0..1, 0..1) UI-space position (origin bottom-left like Unity Viewport) of speaker's head.</summary>
        public Vector2 ViewportPosOfSpeakerHead(int slot)
        {
            if (!stageCam) return new Vector2(0.5f, 0.65f);
            Vector3 worldPt;
            if (slot == 0 && leftSpeaker != null)
                worldPt = leftSpeaker.Root.position + Vector3.up * 1.68f;
            else if (slot == 1 && rightSpeaker != null)
                worldPt = rightSpeaker.Root.position + Vector3.up * 1.68f;
            else
                worldPt = StageOrigin + new Vector3(0f, 2.20f, 0.95f);

            Vector3 vp = stageCam.WorldToViewportPoint(worldPt);
            return new Vector2(Mathf.Clamp(vp.x, 0.14f, 0.86f), Mathf.Clamp(vp.y, 0.25f, 0.88f));
        }

        void ClearContents()
        {
            if (hallGo) { UnityEngine.Object.Destroy(hallGo); hallGo = null; }
            if (leftSpeaker != null && leftSpeaker.Root) UnityEngine.Object.Destroy(leftSpeaker.Root.gameObject);
            if (rightSpeaker != null && rightSpeaker.Root) UnityEngine.Object.Destroy(rightSpeaker.Root.gameObject);
            leftSpeaker = rightSpeaker = null;
            for (int i = 0; i < audience.Count; i++)
                if (audience[i].root) UnityEngine.Object.Destroy(audience[i].root.gameObject);
            audience.Clear();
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
