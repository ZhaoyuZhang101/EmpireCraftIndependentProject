using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public enum RoyalCourtPhase : byte
    {
        PetitionerEntering = 0,
        PetitionerSpeaking = 1,
        LordDeliberating = 2,
        LordProclaiming = 3
    }

    /// <summary>
    /// Isolated live 3D CK3-Style Royal Court Throne Room renderer. Lives off-planet at (0, -1200, 0)
    /// on dedicated Layer 29, rendering on demand into an MSAA RenderTexture.
    /// Features the enthroned Monarch/Lord, Royal Family beside the dais, Imperial Halberd Guards,
    /// Civil & Military Courtiers flanking the colonnade, and Petitioners walking up the red carpet!
    /// </summary>
    public sealed class RoyalCourtStage : IDisposable
    {
        const int InteriorLayer = 29;
        static readonly Vector3 StageOrigin = new Vector3(0f, -1200f, 0f);
        static readonly int LanternAId = Shader.PropertyToID("_LanternA");
        static readonly int LanternBId = Shader.PropertyToID("_LanternB");
        static readonly int SpeakerSpotId = Shader.PropertyToID("_SpeakerSpot");

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;
        GameObject hallGo;

        TownArchitecture.InteriorScholarRig rulerRig;
        TownArchitecture.InteriorScholarRig petitionerRig;
        TownArchitecture.InteriorScholarRig counterRig;
        readonly List<TownArchitecture.InteriorScholarRig> royalRigs = new List<TownArchitecture.InteriorScholarRig>();
        readonly List<TownArchitecture.InteriorScholarRig> courtierRigs = new List<TownArchitecture.InteriorScholarRig>();
        readonly List<TownArchitecture.InteriorScholarRig> guardRigs = new List<TownArchitecture.InteriorScholarRig>();

        string loadedCulture = "Huaxia";
        float animTime;
        float petitionerApproach; // 0..1 walk along red carpet
        float orbitYaw, orbitPitch;
        int camPreset; // 0 = Grand Throne Panorama, 1 = Lord on Throne, 2 = Petitioner on Red Carpet
        Vector3 curCamPos, curLookAt, spotPos;
        bool camInitialized;
        bool disposed;

        public RenderTexture Texture => renderTexture;
        public int CameraPreset => camPreset;
        public int CourtierCount => courtierRigs.Count;
        public int RoyalAttendantCount => royalRigs.Count;

        public RoyalCourtStage(int width = 1024, int height = 500)
        {
            root = new GameObject("AW3_RoyalCourtStage")
            {
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            root.transform.position = StageOrigin;
            root.layer = InteriorLayer;

            renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "AW3_RoyalCourtRT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            renderTexture.Create();

            var camGo = new GameObject("RoyalCourtCam") { layer = InteriorLayer };
            camGo.transform.SetParent(root.transform, false);
            stageCam = camGo.AddComponent<Camera>(); camGo.AddComponent<EmpireCraft.UI.GongbiGrade>().followMapLayer = false; // 工笔设色, as the world camera
            stageCam.enabled = false;
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            stageCam.backgroundColor = new Color(0.078f, 0.056f, 0.050f, 1f);
            stageCam.cullingMask = 1 << InteriorLayer;
            stageCam.fieldOfView = 42f;
            stageCam.nearClipPlane = 0.25f;
            stageCam.farClipPlane = 55f;
            stageCam.targetTexture = renderTexture;
        }

        public void LoadSession(CK3CourtSession session)
        {
            ClearAll();
            if (session == null) return;

            var civ = AW3SchoolCatalog.ResolveCivCircle(session.CultureFamily) ?? AW3CivCircle.Huaxia;
            var style = TownArchitecture.ResolveAcademyStyle(session.ArchitectureFamily, civ);
            loadedCulture = string.IsNullOrEmpty(session.CultureFamily) ? "Huaxia" : session.CultureFamily;
            hallGo = TownArchitecture.RoyalCourtHall(root.transform, style, InteriorLayer);

            // 1. Real rigged HanTownVillager Monarch standing proudly before the golden Throne!
            rulerRig = TownArchitecture.CreateStudioCharacter(
                root.transform, "Monarch_" + session.RulerName,
                loadedCulture, TownArchitecture.StudioNameSeed(session.RulerName,11,0x7fff),
                robeRgb: 0xB82420u, accentRgb: 0xF0CA5Cu,
                isFemale: session.RulerFemale, isChild: false, isMonarch: true, isGuard: false, isScholar: false,
                guardRole: TownGuardRole.Civilian, layer: InteriorLayer,
                era: session.WardrobeEra, likeness: session.RulerLikeness);
            rulerRig.BaseLocalPos = new Vector3(0f, 0.76f, 2.55f);
            rulerRig.BaseLocalRot = Quaternion.Euler(0f, 0f, 0f); // Faces -Z down the red carpet!
            rulerRig.Root.localPosition = rulerRig.BaseLocalPos;
            rulerRig.Root.localRotation = rulerRig.BaseLocalRot;
            rulerRig.Root.localScale = Vector3.one * 1.12f; // Commanding royal stature

            // 2. Real rigged Royal Family standing beside the Throne on the Dais
            for (int i = 0; i < session.RoyalAttendants.Count && i < 3; i++)
            {
                var m = session.RoyalAttendants[i];
                float rx = i == 0 ? -1.68f : (i == 1 ? 1.68f : -2.55f);
                float rz = i < 2 ? 2.45f : 2.15f;
                var rig = TownArchitecture.CreateStudioCharacter(
                    root.transform, $"Royal_{i}_{m.Name}",
                    loadedCulture, 100 + i * 37 + TownArchitecture.StudioNameSeed(m.Name,i),
                    m.RobeRgb, m.AccentRgb, m.Female, m.IsChild, isMonarch: false, isGuard: false, isScholar: false,
                    guardRole: TownGuardRole.Civilian, layer: InteriorLayer,
                    era: session.WardrobeEra, likeness: m.Likeness);
                rig.BaseLocalPos = new Vector3(rx, 0.66f, rz);
                rig.BaseLocalRot = Quaternion.Euler(0f, rx < 0 ? -18f : 18f, 0f);
                rig.Root.localPosition = rig.BaseLocalPos;
                rig.Root.localRotation = rig.BaseLocalRot;
                royalRigs.Add(rig);
            }

            // Never borrow the capital's gate watch to fill the dais.
            sitting=session;
            RefreshEscort();

            // 4. Court Ministers & Nobles lined up along Left (Civil) and Right (Military) Colonnades!
            int leftSlot = 0, rightSlot = 0;
            for (int i = 0; i < session.Courtiers.Count && i < 6; i++)
            {
                var c = session.Courtiers[i];
                bool rightSide = c.IsMilitary ? (rightSlot <= leftSlot) : (leftSlot > rightSlot);
                int row = rightSide ? rightSlot++ : leftSlot++;
                float cx = (rightSide ? 1f : -1f) * 3.35f;
                float cz = 0.55f - row * 1.35f;
                var rig = TownArchitecture.CreateStudioCharacter(
                    root.transform, $"Courtier_{i}_{c.Name}",
                    loadedCulture, 500 + i * 43 + TownArchitecture.StudioNameSeed(c.Name,i),
                    c.RobeRgb, c.AccentRgb, c.Female, c.IsChild, isMonarch: false, isGuard: c.IsMilitary, isScholar: false,
                    guardRole: c.IsMilitary ? TownGuardRole.Infantry : TownGuardRole.Civilian, layer: InteriorLayer,
                    era: session.WardrobeEra, likeness: c.Likeness);
                rig.BaseLocalPos = new Vector3(cx, 0.05f, cz);
                rig.BaseLocalRot = Quaternion.Euler(0f, rightSide ? 68f : -68f, 0f);
                rig.Root.localPosition = rig.BaseLocalPos;
                rig.Root.localRotation = rig.BaseLocalRot;
                courtierRigs.Add(rig);
            }

            LoadEventPetitioners(session.ActiveEvent, instantArrive: true);
            camPreset = 0;
            orbitYaw = 0f;
            orbitPitch = 0f;
            camInitialized = false;
            animTime = 0f;
            spotPos = StageOrigin + new Vector3(0f, 1.85f, 2.5f);

            BindLighting();
            Tick(0.016f, RoyalCourtPhase.PetitionerSpeaking, harshDecree: false);
        }

        public void LoadEventPetitioners(CK3CourtEvent ev, bool instantArrive = false)
        {
            if (petitionerRig?.Root) { UnityEngine.Object.Destroy(petitionerRig.Root.gameObject); petitionerRig = null; }
            if (counterRig?.Root) { UnityEngine.Object.Destroy(counterRig.Root.gameObject); counterRig = null; }
            if (ev == null) return;

            petitionerApproach = instantArrive ? 1f : 0f;

            float px = ev.HasCounterPetitioner ? -0.68f : 0f;
            petitionerRig = TownArchitecture.CreateStudioCharacter(
                root.transform, "Petitioner_" + ev.PetitionerName,
                loadedCulture, 811 + TownArchitecture.StudioNameSeed(ev.PetitionerName,3),
                ev.PetitionerRobeRgb, 0xD4B268u,
                isFemale: ev.PetitionerFemale, isChild: false, isMonarch: false, isGuard: false, isScholar: false,
                guardRole: TownGuardRole.Civilian, layer: InteriorLayer,
                era: sitting?.WardrobeEra ?? 2, likeness: ev.PetitionerLikeness);
            petitionerRig.BaseLocalPos = new Vector3(px, 0.09f, -0.55f);
            petitionerRig.BaseLocalRot = Quaternion.Euler(0f, ev.HasCounterPetitioner ? 166f : 180f, 0f);
            petitionerRig.Root.localPosition = new Vector3(px, 0.09f, Mathf.Lerp(-3.6f, -0.55f, petitionerApproach));
            petitionerRig.Root.localRotation = petitionerRig.BaseLocalRot;

            if (ev.HasCounterPetitioner)
            {
                counterRig = TownArchitecture.CreateStudioCharacter(
                    root.transform, "Counter_" + ev.CounterName,
                loadedCulture, 887 + TownArchitecture.StudioNameSeed(ev.CounterName,5),
                    ev.CounterRobeRgb, 0xC8A866u,
                    isFemale: false, isChild: false, isMonarch: false, isGuard: false, isScholar: false,
                    guardRole: TownGuardRole.Civilian, layer: InteriorLayer,
                    era: sitting?.WardrobeEra ?? 2, likeness: ev.CounterLikeness);
                counterRig.BaseLocalPos = new Vector3(0.72f, 0.09f, -0.65f);
                counterRig.BaseLocalRot = Quaternion.Euler(0f, -166f, 0f);
                counterRig.Root.localPosition = new Vector3(0.72f, 0.09f, Mathf.Lerp(-3.8f, -0.65f, petitionerApproach));
                counterRig.Root.localRotation = counterRig.BaseLocalRot;
            }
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
            orbitPitch = Mathf.Clamp(orbitPitch + deltaPitchDeg, -10f, 16f);
        }

        public Vector2 ViewportPosOfSpeaker(bool isLord)
        {
            if (!stageCam) return new Vector2(0.5f, 0.65f);
            Vector3 worldPt;
            if (isLord && rulerRig?.Root != null)
                worldPt = rulerRig.Root.position + Vector3.up * 1.95f;
            else if (petitionerRig?.Root != null)
                worldPt = petitionerRig.Root.position + Vector3.up * 1.72f;
            else
                worldPt = StageOrigin + new Vector3(0f, 1.8f, 1.0f);
            Vector3 vp = stageCam.WorldToViewportPoint(worldPt);
            return new Vector2(Mathf.Clamp(vp.x, 0.16f, 0.84f), Mathf.Clamp(vp.y, 0.22f, 0.88f));
        }

        void BindLighting()
        {
            var mat = TownArchitecture.InteriorSharedMaterial;
            mat.SetVector(LanternAId, new Vector4(StageOrigin.x - 3.15f, StageOrigin.y + 4.10f, StageOrigin.z + 0.60f, 9.2f));
            mat.SetVector(LanternBId, new Vector4(StageOrigin.x + 3.15f, StageOrigin.y + 4.10f, StageOrigin.z + 0.60f, 9.2f));
        }

        CK3CourtSession sitting;
        readonly List<(int,long,int,int)> escort=new(2);
        internal Predicate<TownSoldier> PostedOutside;
        public int GuardCount=>guardRigs.Count;

        void ClearEscort()
        {
            foreach(var rig in guardRigs)
                if(rig?.Root)
                {
                    rig.Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(rig.Root.gameObject);
                }
            guardRigs.Clear();
            escort.Clear();
        }

        void RefreshEscort()
        {
            if(sitting==null)return;
            sitting.RefreshGuards(PostedOutside);
            bool same=escort.Count==sitting.Guards.Count;
            for(int i=0;same && i<escort.Count;i++)same=escort[i]==sitting.Guards[i].Identity;
            if(same)return;
            ClearEscort();
            for(int i=0;i<sitting.Guards.Count;i++)
            {
                var member=sitting.Guards[i];
                int side=i==0 ? -1 : 1;
                escort.Add(member.Identity);
                var g = TownArchitecture.CreateStudioCharacter(
                    root.transform, "Guard_"+member.CorpsId+"_"+member.Slot,
                    loadedCulture, member.Uniform,
                    0x8E2A22u, 0xD8B460u, isFemale: false, isChild: false, isMonarch: false, isGuard: true, isScholar: false,
                    guardRole: TownGuardRole.Infantry, layer: InteriorLayer);
                g.BaseLocalPos = new Vector3(side * 2.08f, 0.08f, 1.28f);
                g.BaseLocalRot = Quaternion.Euler(0f, side * -14f, 0f);
                g.Root.localPosition = g.BaseLocalPos;
                g.Root.localRotation = g.BaseLocalRot;
                guardRigs.Add(g);
            }
        }

        public void Tick(float dt, RoyalCourtPhase phase, bool harshDecree)
        {
            if (disposed || !stageCam || !renderTexture) return;
            RefreshEscort();
            float clampedDt = Mathf.Min(0.08f, Mathf.Max(0f, dt));
            animTime += clampedDt;
            BindLighting();

            // 1. Petitioner walks up the red carpet & presents petition with respectful bow/gestures
            if (petitionerRig?.Root != null)
            {
                if (phase == RoyalCourtPhase.PetitionerEntering)
                    petitionerApproach = Mathf.Clamp01(petitionerApproach + clampedDt * 0.72f);
                else
                    petitionerApproach = Mathf.Clamp01(petitionerApproach + clampedDt * 1.8f);

                float walkZ = Mathf.Lerp(-3.6f, petitionerRig.BaseLocalPos.z, SmoothStep(petitionerApproach));
                petitionerRig.Root.localPosition = new Vector3(petitionerRig.BaseLocalPos.x, petitionerRig.BaseLocalPos.y, walkZ);
                bool walking = petitionerApproach < 0.99f;
                bool pleading = !walking && phase == RoyalCourtPhase.PetitionerSpeaking;
                bool bowing = !walking && phase == RoyalCourtPhase.LordProclaiming;

                petitionerRig.Actor?.SetMotion(walking ? 0.85f : 0f, pleading);
                petitionerRig.Body.localRotation = Quaternion.Euler(bowing ? 16f : (pleading ? 5f : 0f), 0f, 0f);
                petitionerRig.Body.localPosition = Vector3.zero;
            }

            if (counterRig?.Root != null)
            {
                bool walking = petitionerApproach < 0.99f;
                float cz = Mathf.Lerp(-3.8f, counterRig.BaseLocalPos.z, SmoothStep(petitionerApproach));
                counterRig.Root.localPosition = new Vector3(counterRig.BaseLocalPos.x, counterRig.BaseLocalPos.y, cz);
                bool bowing = !walking && phase == RoyalCourtPhase.LordProclaiming;
                counterRig.Actor?.SetMotion(walking ? 0.85f : 0f, false);
                counterRig.Body.localRotation = Quaternion.Euler(bowing ? 14f : 0f, 0f, 0f);
            }

            // 2. Monarch / Lord animation on the Grand Throne
            if (rulerRig?.Root != null)
            {
                bool proclaiming = phase == RoyalCourtPhase.LordProclaiming;
                rulerRig.Actor?.SetMotion(0f, proclaiming);
                rulerRig.Body.localRotation = Quaternion.Euler(0f, Mathf.Sin(animTime * 0.9f) * 4f, 0f);
                rulerRig.Body.localPosition = Vector3.zero;
            }

            // 3. Courtiers & Royal Attendants subtle living turn toward active speaker
            bool lordTurn = phase == RoyalCourtPhase.LordProclaiming || phase == RoyalCourtPhase.LordDeliberating;
            for (int i = 0; i < courtierRigs.Count; i++)
            {
                var c = courtierRigs[i];
                if (c?.Body == null) continue;
                float sideSign = c.BaseLocalPos.x < 0 ? 1f : -1f;
                float yaw = lordTurn ? sideSign * 10f : sideSign * -10f;
                c.Body.localRotation = Quaternion.Slerp(c.Body.localRotation, Quaternion.Euler(0f, yaw, 0f), Mathf.Clamp01(clampedDt * 4f));
            }
            for (int i = 0; i < royalRigs.Count; i++)
            {
                var r = royalRigs[i];
                if (r?.Body == null) continue;
                r.Body.localRotation = Quaternion.Euler(0f, lordTurn ? (i == 0 ? 10f : -10f) : 0f, 0f);
            }

            // 4. Unified Warm Dynamic Studio Lighting for both Throne Hall and all HanTownVillager actors!
            Vector3 wantSpot = lordTurn && rulerRig?.Root != null
                ? rulerRig.Root.position + Vector3.up * 1.45f
                : petitionerRig?.Root != null
                    ? petitionerRig.Root.position + Vector3.up * 1.25f
                    : StageOrigin + new Vector3(0f, 1.85f, 1.5f);
            spotPos = camInitialized ? Vector3.Lerp(spotPos, wantSpot, Mathf.Clamp01(clampedDt * 6f)) : wantSpot;
            TownArchitecture.SyncStudioLighting(
                lanternA: new Vector4(StageOrigin.x - 3.15f, StageOrigin.y + 4.10f, StageOrigin.z + 0.60f, 9.5f),
                lanternB: new Vector4(StageOrigin.x + 3.15f, StageOrigin.y + 4.10f, StageOrigin.z + 0.60f, 9.5f),
                speakerSpot: new Vector4(spotPos.x, spotPos.y, spotPos.z, 1.05f),
                keyDir: new Vector3(-0.32f, 0.80f, -0.50f),
                keyColor: new Color(1.12f, 0.99f, 0.82f, 1f),
                rimColor: new Color(1.18f, 0.84f, 0.44f, 1f));

            // 5. CK3 Royal Court Camera Presets + Orbit
            Vector3 baseOffset;
            Vector3 lookLocal;
            if (camPreset == 1)
            {
                // Close-up on Enthroned Lord & Royal Canopy
                baseOffset = new Vector3(1.15f, 2.75f, -0.55f);
                lookLocal = new Vector3(0f, 1.92f, 3.05f);
            }
            else if (camPreset == 2)
            {
                // Over-the-carpet angle focusing Petitioner facing the Throne
                baseOffset = new Vector3(-2.45f, 2.35f, -3.55f);
                lookLocal = new Vector3(0f, 1.35f, 0.85f);
            }
            else
            {
                // Iconic CK3 Grand Throne Hall Wide Panoramic View!
                baseOffset = new Vector3(0f, 3.85f, -6.95f);
                lookLocal = new Vector3(0f, 1.65f, 1.55f);
            }

            Quaternion orbitRot = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            Vector3 relCam = orbitRot * (baseOffset - lookLocal) + lookLocal;
            Vector3 wantPos = StageOrigin + relCam;
            Vector3 wantLook = StageOrigin + lookLocal;

            if (!camInitialized)
            {
                curCamPos = wantPos;
                curLookAt = wantLook;
                camInitialized = true;
            }
            else
            {
                float k = Mathf.Clamp01(clampedDt * 6.5f);
                curCamPos = Vector3.Lerp(curCamPos, wantPos, k);
                curLookAt = Vector3.Lerp(curLookAt, wantLook, k);
            }

            stageCam.transform.position = curCamPos;
            stageCam.transform.LookAt(curLookAt, Vector3.up);
            stageCam.Render();
        }

        static float SmoothStep(float x) => x * x * (3f - 2f * x);

        void ClearAll()
        {
            if (hallGo) { UnityEngine.Object.Destroy(hallGo); hallGo = null; }
            if (rulerRig?.Root) { UnityEngine.Object.Destroy(rulerRig.Root.gameObject); rulerRig = null; }
            if (petitionerRig?.Root) { UnityEngine.Object.Destroy(petitionerRig.Root.gameObject); petitionerRig = null; }
            if (counterRig?.Root) { UnityEngine.Object.Destroy(counterRig.Root.gameObject); counterRig = null; }
            for (int i = 0; i < royalRigs.Count; i++) if (royalRigs[i]?.Root) UnityEngine.Object.Destroy(royalRigs[i].Root.gameObject);
            royalRigs.Clear();
            for (int i = 0; i < courtierRigs.Count; i++) if (courtierRigs[i]?.Root) UnityEngine.Object.Destroy(courtierRigs[i].Root.gameObject);
            courtierRigs.Clear();
            sitting=null;
            ClearEscort();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            if (stageCam) stageCam.targetTexture = null;
            if (renderTexture) { renderTexture.Release(); UnityEngine.Object.Destroy(renderTexture); }
            if (root) UnityEngine.Object.Destroy(root);
        }
    }
}
