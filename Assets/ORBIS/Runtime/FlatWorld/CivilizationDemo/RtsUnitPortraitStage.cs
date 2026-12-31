using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Studio view of the selected regiment's uniform, mount, machine or hull.
    /// </summary>
    public sealed class RtsUnitPortraitStage : IDisposable
    {
        const int PortraitLayer = 29;
        static readonly Vector3 StageOrigin = new Vector3(0f, -1440f, 0f);

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;
        readonly EeUnitMeshBank models = new EeUnitMeshBank();

        GameObject backdropGo;
        TownArchitecture.InteriorScholarRig unitRig;
        Transform miniature;
        float miniatureYaw;

        RtsArmType loadedArm = (RtsArmType)255;
        EeUnitId? loadedOrder;
        string loadedCulture;
        uint loadedRgb;
        float animTime;
        bool disposed;
        bool framedClose;
        Color appliedLivery;

        internal Color Livery { get; set; }

        // Galleries keep their full silhouettes. Only the small command desk
        // requests a close-up, and only a human uniform has a helmet to inspect.
        internal bool CloseUp { get; set; }
        internal bool CanInspectUniform => unitRig != null && loadedOrder.HasValue;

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

        public void SyncAndRender(RtsArmType arm, uint teamRgb, bool inCombat, float dt, string cultureFamily = "Huaxia", EeUnitSpec spec = null)
        {
            if (disposed || !stageCam || !renderTexture) return;
            string fam = string.IsNullOrEmpty(cultureFamily) ? "Huaxia" : cultureFamily;
            if (loadedArm != arm || loadedRgb != teamRgb || loadedCulture != fam || loadedOrder != spec?.Id)
                RebuildPortrait(arm, teamRgb, fam, spec);
            else if (CanInspectUniform && framedClose != CloseUp)
            {
                unitRig.Actor.SetEpochUniform(spec, freeHands: CloseUp);
                FrameUniform();
            }

            animTime += Mathf.Min(0.06f, Mathf.Max(0f, dt));

            if (unitRig?.Actor != null)
            {
                // Adjacent regiments can have identical standards and uniforms
                // but different facings. Retain the actor when only its dye changes.
                if (Livery != appliedLivery)
                {
                    unitRig.Actor.SetStudioLivery(Livery);
                    appliedLivery = Livery;
                }
                unitRig.Actor.SetMotion(inCombat ? 0.32f : 0f, false);
            }

            // Subtle living hero sway & breathing so the 3D portrait feels responsive and alive
            if (unitRig?.Root != null)
            {
                float baseYaw = arm == RtsArmType.Cavalry ? -48f
                    : arm == RtsArmType.Artillery ? 32f
                    // Swing the raised barrel clear of the face. This
                    // changes the portrait only, never the hand socket.
                    : loadedOrder is EeUnitId.MatchlockPike or EeUnitId.LineMusketeer ? 19f
                    : loadedOrder.HasValue ? -32f : -16f;
                float sway = Mathf.Sin(animTime * (inCombat ? 2.1f : 0.95f)) * (inCombat ? 6.5f : 4.0f);
                unitRig.Root.localRotation = Quaternion.Euler(0f, baseYaw + sway, 0f);
            }
            if (miniature)
                miniature.localRotation = Quaternion.Euler(0f, miniatureYaw + 2f * Mathf.Sin(animTime), 0f);

            // Warm 3-point hero portrait illumination with front-facial key & golden torch rim
            float flicker = inCombat ? (0.95f + 0.08f * Mathf.Sin(animTime * 9.5f)) : 1f;
            float spotY = arm == RtsArmType.Cavalry ? 2.10f : arm == RtsArmType.Artillery ? 1.30f : 1.55f;
            TownArchitecture.SyncStudioLighting(
                lanternA: new Vector4(StageOrigin.x - 1.35f, StageOrigin.y + 2.05f, StageOrigin.z - 1.25f, 6.6f),
                lanternB: new Vector4(StageOrigin.x + 1.45f, StageOrigin.y + 1.85f, StageOrigin.z - 1.05f, 6.2f),
                speakerSpot: new Vector4(StageOrigin.x + 0.12f, StageOrigin.y + spotY, StageOrigin.z - 0.85f, 1.28f * flicker),
                keyDir: new Vector3(-0.26f, 0.56f, -0.79f),
                keyColor: new Color(1.22f, 1.09f, 0.92f, 1f),
                rimColor: inCombat ? new Color(1.38f, 0.80f, 0.38f, 1f) : new Color(1.16f, 0.92f, 0.54f, 1f),
                lightCharacters: unitRig != null);

            stageCam.Render();
        }

        void RebuildPortrait(RtsArmType arm, uint teamRgb, string cultureFamily, EeUnitSpec spec)
        {
            ClearContents();
            appliedLivery = Color.clear;
            loadedArm = arm;
            loadedRgb = teamRgb;
            loadedCulture = cultureFamily;
            loadedOrder = spec?.Id;
            stageCam.orthographic = false;

            uint safeRgb = teamRgb != 0 ? teamRgb : 0xC94B38u;
            uint accent = arm == RtsArmType.Cavalry ? 0xE8C25Au
                : arm == RtsArmType.Artillery ? 0xD89A48u
                : arm == RtsArmType.Archer ? 0x98B874u
                : 0xD4B878u;

            // 1. Vaulted stone arch niche + pleated heraldic faction war banner + glowing sconces
            backdropGo = TownArchitecture.BuildPortraitBackdrop(root.transform, safeRgb, accent, PortraitLayer);
            if (EeBattlefieldModels.UsesVehicleOrShipMesh(spec))
            {
                FrameMiniature(spec, safeRgb);
                return;
            }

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
                guardRole: role, layer: PortraitLayer, uniform: spec, freeHands: CloseUp);
            unitRig.Root.localPosition = Vector3.zero;
            if (spec != null)
            {
                FrameUniform();
                return;
            }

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

        void FrameUniform()
        {
            framedClose = CloseUp;
            var actor = unitRig.Actor;
            bool mounted = actor.GuardRole == TownGuardRole.Cavalry;
            float top = actor.PoseMesh.bounds.max.y;
            // A polearm can be taller than its bearer. Use the fitted brow
            // and the saddle lift for the bust, the entire bounds for the kit.
            float height = CloseUp ? actor.StudioHatHeight + (mounted ? .558f : .008f) : top * .5f;
            var focus = StageOrigin + Vector3.up * height;
            stageCam.orthographic = true;
            stageCam.orthographicSize = CloseUp ? (mounted ? .475f : .433f) : top * .548f + .025f;
            stageCam.transform.position = focus + new Vector3(0f, .36f, -3.2f);
            stageCam.transform.LookAt(focus, Vector3.up);
            // Keep the niche crest clear of the helmet in both directions.
            float ceiling = height + stageCam.orthographicSize + .08f;
            if (backdropGo) backdropGo.transform.localScale = new Vector3(1f, Mathf.Max(1f, ceiling / 2.36f), 1f);
        }

        void FrameMiniature(EeUnitSpec spec, uint team)
        {
            var mesh = models.Get(spec, team, false);
            var bounds = mesh.bounds;
            float scale = 1.85f / Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            miniature = new GameObject(spec.Name) { layer = PortraitLayer }.transform;
            miniature.SetParent(root.transform, false);
            miniature.localScale = Vector3.one * scale;
            miniature.localPosition = new Vector3(0f, bounds.extents.y * scale + (spec.Domain == EeDomain.Air ? .26f : .035f), -.16f);
            miniatureYaw = spec.Domain == EeDomain.Air ? 145f : 122f;
            miniature.localRotation = Quaternion.Euler(0f, miniatureYaw, 0f);
            var model = new GameObject(spec.Id.ToString()) { layer = PortraitLayer };
            model.transform.SetParent(miniature, false);
            model.transform.localPosition = -bounds.center;
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = TownArchitecture.InteriorSharedMaterial;

            stageCam.orthographic = true;
            stageCam.transform.position = miniature.position + new Vector3(0f, spec.Domain == EeDomain.Air ? 2.4f : 1.45f, -3.2f);
            stageCam.transform.LookAt(miniature.position, Vector3.up);
            float largest = 0;
            for (int corner = 0; corner < 8; corner++)
            {
                var e = bounds.extents;
                var point = miniature.TransformVector(new Vector3((corner & 1) == 0 ? e.x : -e.x,
                    (corner & 2) == 0 ? e.y : -e.y, (corner & 4) == 0 ? e.z : -e.z));
                largest = Mathf.Max(largest, Mathf.Abs(Vector3.Dot(point, stageCam.transform.right)));
                largest = Mathf.Max(largest, Mathf.Abs(Vector3.Dot(point, stageCam.transform.up)));
            }
            stageCam.orthographicSize = largest * 1.09f + .025f;
        }

        static void Free(UnityEngine.Object item)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(item);
            else UnityEngine.Object.DestroyImmediate(item);
        }

        void ClearContents()
        {
            if (backdropGo)
            {
                backdropGo.SetActive(false);
                Free(backdropGo.GetComponent<MeshFilter>().sharedMesh);
                Free(backdropGo);
                backdropGo = null;
            }
            if (unitRig?.Root)
            {
                unitRig.Root.gameObject.SetActive(false);
                Free(unitRig.Root.gameObject);
                unitRig = null;
            }
            if (miniature)
            {
                miniature.gameObject.SetActive(false);
                Free(miniature.gameObject);
                miniature = null;
                models.Dispose();
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearContents();
            models.Dispose();
            if (stageCam) stageCam.targetTexture = null;
            if (renderTexture) { renderTexture.Release(); Free(renderTexture); }
            if (root) Free(root);
        }
    }
}
