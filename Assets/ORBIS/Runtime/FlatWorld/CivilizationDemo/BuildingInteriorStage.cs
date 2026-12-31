using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Isolated live 3D Cutaway Building Interior stage renderer. Lives off-planet at (0, -960, 0)
    /// on dedicated Layer 29, rendering on demand into an MSAA RenderTexture so any clicked house,
    /// workshop, market, granary, watchtower, or hall opens smoothly without disturbing the main camera.
    /// </summary>
    public sealed class BuildingInteriorStage : IDisposable
    {
        const int InteriorLayer = 29;
        static readonly Vector3 StageOrigin = new Vector3(0f, -960f, 0f);
        static readonly int LanternAId = Shader.PropertyToID("_LanternA");
        static readonly int LanternBId = Shader.PropertyToID("_LanternB");
        static readonly int SpeakerSpotId = Shader.PropertyToID("_SpeakerSpot");

        sealed class OccupantActor
        {
            public InteriorOccupant Data;
            public TownArchitecture.InteriorScholarRig Rig;
            public float Phase;
        }

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;
        GameObject roomGo;
        readonly List<OccupantActor> actors = new List<OccupantActor>();

        BuildingInteriorSnapshot snapshot;
        int selectedIndex;
        int camMode; // 0 = Full Room Overview, 1 = Focus Selected Occupant
        float animTime;
        float orbitYaw, orbitPitch;
        Vector3 curCamPos, curLookAt, spotPos;
        bool camInitialized;
        bool disposed;

        public RenderTexture Texture => renderTexture;
        public int SelectedIndex => selectedIndex;
        public int CameraMode => camMode;
        public int ActorCount => actors.Count;

        public BuildingInteriorStage(int width = 1024, int height = 500)
        {
            root = new GameObject("AW3_BuildingInteriorStage")
            {
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            root.transform.position = StageOrigin;
            root.layer = InteriorLayer;

            renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "AW3_BuildingInteriorRT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            renderTexture.Create();

            var camGo = new GameObject("BuildingInteriorCam") { layer = InteriorLayer };
            camGo.transform.SetParent(root.transform, false);
            stageCam = camGo.AddComponent<Camera>(); camGo.AddComponent<EmpireCraft.UI.GongbiGrade>().followMapLayer = false; // 工笔设色, as the world camera
            stageCam.enabled = false;
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            stageCam.backgroundColor = new Color(0.082f, 0.068f, 0.056f, 1f);
            stageCam.cullingMask = 1 << InteriorLayer;
            stageCam.fieldOfView = 42f;
            stageCam.nearClipPlane = 0.25f;
            stageCam.farClipPlane = 45f;
            stageCam.targetTexture = renderTexture;
        }

        public void Load(BuildingInteriorSnapshot snap)
        {
            ClearContents();
            snapshot = snap;
            if (snap == null) return;

            var civ = AW3SchoolCatalog.ResolveCivCircle(snap.CultureFamily) ?? AW3CivCircle.Huaxia;
            var style = TownArchitecture.ResolveAcademyStyle(snap.ArchitectureFamily, civ);
            roomGo = TownArchitecture.BuildingInteriorHall(root.transform, snap.Kind, style, InteriorLayer);

            BuildingInteriorBuilder.RefreshWatch(snap,PostedOutside);
            SeatOccupants(snap);
            camMode = 0;
            orbitYaw = 0f;
            orbitPitch = 0f;
            camInitialized = false;
            animTime = 0f;
            spotPos = StageOrigin + new Vector3(0f, 1.3f, 0.4f);

            BindLighting();
            Tick(0.016f);
        }

        internal Predicate<TownSoldier> PostedOutside;
        internal int RosterRevision {get;private set;}

        void SeatOccupants(BuildingInteriorSnapshot snap)
        {
            RosterRevision++;
            string cultureFam = string.IsNullOrEmpty(snap.CultureFamily) ? "Huaxia" : snap.CultureFamily;
            for (int i = 0; i < snap.Occupants.Count; i++)
            {
                var occ = snap.Occupants[i];
                var (pos, yaw, _) = TownArchitecture.BuildingStationPose(snap.Kind, occ.Station, i);
                bool isGuard = occ.Soldier.HasValue;
                var rig = TownArchitecture.CreateStudioCharacter(
                    root.transform, $"Occ_{i}_{occ.Name}",
                    cultureFam, occ.Soldier?.Uniform ?? (211 + i * 53 + TownArchitecture.StudioNameSeed(occ.Name,i)),
                    occ.RobeRgb, occ.AccentRgb,
                    isFemale: occ.Female, isChild: occ.IsChild, isMonarch: false, isGuard: isGuard, isScholar: false,
                    guardRole: isGuard ? TownGuardRole.Infantry : TownGuardRole.Civilian, layer: InteriorLayer,
                    era: snap.WardrobeEra, likeness: occ.Likeness, occupant: occ, settlementKey: snap.SettlementKey);
                rig.BaseLocalPos = pos;
                rig.BaseLocalRot = Quaternion.Euler(0f, yaw, 0f);
                rig.Root.localPosition = pos;
                rig.Root.localRotation = rig.BaseLocalRot;
                actors.Add(new OccupantActor { Data = occ, Rig = rig, Phase = i * 1.37f });
            }

            selectedIndex = actors.Count > 0 ? 0 : -1;
        }

        public void SelectOccupant(int index, bool focusCamera = false)
        {
            if (actors.Count == 0) { selectedIndex = -1; return; }
            selectedIndex = Mathf.Clamp(index, 0, actors.Count - 1);
            if (focusCamera)
            {
                camMode = 1;
                orbitYaw = 0f;
                orbitPitch = 0f;
            }
        }

        public void SetCameraMode(int mode)
        {
            camMode = Mathf.Clamp(mode, 0, 1);
            orbitYaw = 0f;
            orbitPitch = 0f;
        }

        public void Orbit(float deltaYawDeg, float deltaPitchDeg)
        {
            orbitYaw = Mathf.Clamp(orbitYaw + deltaYawDeg, -45f, 45f);
            orbitPitch = Mathf.Clamp(orbitPitch + deltaPitchDeg, -12f, 18f);
        }

        /// <summary>Hit-tests click in normalized viewport space (x: 0..1 left-to-right, y: 0..1 bottom-to-top).</summary>
        public int PickOccupantAtViewport(Vector2 viewportUv)
        {
            if (!stageCam || actors.Count == 0) return -1;
            int best = -1;
            float bestDist = 0.11f;
            for (int i = 0; i < actors.Count; i++)
            {
                var r = actors[i].Rig;
                if (r?.Root == null) continue;
                float midY = actors[i].Data.IsChild ? 0.58f : 0.90f;
                Vector3 vp = stageCam.WorldToViewportPoint(r.Root.position + Vector3.up * midY);
                if (vp.z <= 0f) continue;
                float d = Vector2.Distance(viewportUv, new Vector2(vp.x, vp.y));
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        public Vector2 ViewportPosOfOccupantHead(int index)
        {
            if (!stageCam || index < 0 || index >= actors.Count || actors[index].Rig?.Root == null)
                return new Vector2(0.5f, 0.65f);
            float h = actors[index].Data.IsChild ? 1.18f : 1.64f;
            Vector3 vp = stageCam.WorldToViewportPoint(actors[index].Rig.Root.position + Vector3.up * h);
            return new Vector2(Mathf.Clamp(vp.x, 0.08f, 0.92f), Mathf.Clamp(vp.y, 0.14f, 0.92f));
        }

        void BindLighting()
        {
            var mat = TownArchitecture.InteriorSharedMaterial;
            mat.SetVector(LanternAId, new Vector4(StageOrigin.x - 2.25f, StageOrigin.y + 2.55f, StageOrigin.z + 0.35f, 7.8f));
            mat.SetVector(LanternBId, new Vector4(StageOrigin.x + 2.25f, StageOrigin.y + 2.55f, StageOrigin.z + 0.35f, 7.8f));
        }

        public void Tick(float dt)
        {
            if (disposed || !stageCam || !renderTexture) return;
            if(BuildingInteriorBuilder.RefreshWatch(snapshot,PostedOutside))
            {
                var selected=selectedIndex>=0 && selectedIndex<actors.Count ? actors[selectedIndex].Data.Soldier : null;
                ClearOccupants();
                SeatOccupants(snapshot);
                if(selected.HasValue)
                    for(int i=0;i<actors.Count;i++)
                        if(actors[i].Data.Soldier?.Identity==selected.Value.Identity)selectedIndex=i;
            }
            animTime += Mathf.Min(0.08f, Mathf.Max(0f, dt));
            BindLighting();

            for (int i = 0; i < actors.Count; i++)
                AnimateOccupant(actors[i], i == selectedIndex);

            Vector3 wantSpot = selectedIndex >= 0 && selectedIndex < actors.Count && actors[selectedIndex].Rig?.Root != null
                ? actors[selectedIndex].Rig.Root.position + Vector3.up * 1.1f
                : StageOrigin + new Vector3(0f, 1.3f, 0.4f);
            spotPos = camInitialized ? Vector3.Lerp(spotPos, wantSpot, Mathf.Clamp01(dt * 7f)) : wantSpot;
            TownArchitecture.SyncStudioLighting(
                lanternA: new Vector4(StageOrigin.x - 2.25f, StageOrigin.y + 2.55f, StageOrigin.z + 0.35f, 8.2f),
                lanternB: new Vector4(StageOrigin.x + 2.25f, StageOrigin.y + 2.55f, StageOrigin.z + 0.35f, 8.2f),
                speakerSpot: new Vector4(spotPos.x, spotPos.y, spotPos.z, 1.0f),
                keyDir: new Vector3(-0.34f, 0.80f, -0.48f),
                keyColor: new Color(1.12f, 1.01f, 0.86f, 1f),
                rimColor: new Color(1.08f, 0.84f, 0.50f, 1f));

            Vector3 baseOffset;
            Vector3 lookLocal;
            if (camMode == 1 && selectedIndex >= 0 && selectedIndex < actors.Count && actors[selectedIndex].Rig?.Root != null)
            {
                Vector3 occLocal = actors[selectedIndex].Rig.BaseLocalPos;
                float eyeY = actors[selectedIndex].Data.IsChild ? 0.85f : 1.25f;
                lookLocal = new Vector3(occLocal.x, eyeY, occLocal.z);
                baseOffset = new Vector3(occLocal.x * 0.55f, eyeY + 1.15f, occLocal.z - 3.35f);
            }
            else
            {
                baseOffset = new Vector3(0f, 3.65f, -6.15f);
                lookLocal = new Vector3(0f, 1.10f, 0.55f);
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
                float k = Mathf.Clamp01(dt * 7.5f);
                curCamPos = Vector3.Lerp(curCamPos, wantPos, k);
                curLookAt = Vector3.Lerp(curLookAt, wantLook, k);
            }

            stageCam.transform.position = curCamPos;
            stageCam.transform.LookAt(curLookAt, Vector3.up);
            stageCam.Render();
        }

        void AnimateOccupant(OccupantActor a, bool selected)
        {
            var rig = a.Rig;
            if (rig?.Root == null) return;
            float t = animTime + a.Phase;

            bool working = a.Data.Station is InteriorStationKind.ForgeAnvil
                or InteriorStationKind.CarpenterBench
                or InteriorStationKind.HearthStove
                or InteriorStationKind.LoomCraft
                or InteriorStationKind.GrainSacks;
            rig.Actor?.SetMotion(0f, working);

            float sway = Mathf.Sin(t * 1.35f) * (selected ? 8f : 4f);
            rig.Body.localRotation = Quaternion.Euler(0f, sway, 0f);
            rig.Body.localPosition = Vector3.zero;
        }

        void ClearContents()
        {
            if (roomGo) { UnityEngine.Object.Destroy(roomGo); roomGo = null; }
            ClearOccupants();
            snapshot = null;
        }

        void ClearOccupants()
        {
            foreach(var actor in actors)
                if(actor.Rig?.Root)
                {
                    actor.Rig.Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(actor.Rig.Root.gameObject);
                }
            actors.Clear();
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
