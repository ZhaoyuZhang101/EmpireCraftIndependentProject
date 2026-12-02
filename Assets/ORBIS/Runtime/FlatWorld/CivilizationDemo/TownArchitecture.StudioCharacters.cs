using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static Mesh contactShadowMesh;
        static Mesh imperialCrownMesh;
        static Mesh scholarScrollMesh;

        static readonly int StudioLanternAId = Shader.PropertyToID("_LanternA");
        static readonly int StudioLanternBId = Shader.PropertyToID("_LanternB");
        static readonly int StudioSpeakerSpotId = Shader.PropertyToID("_SpeakerSpot");
        static readonly int StudioKeyDirId = Shader.PropertyToID("_KeyDir");
        static readonly int StudioKeyColorId = Shader.PropertyToID("_KeyColor");
        static readonly int StudioRimColorId = Shader.PropertyToID("_RimColor");

        /// <summary>
        /// Synchronizes twin lantern lights & active spotlight across BOTH the indoor architecture shader
        /// and the HanStudio character shader so figures and rooms share unified warm illumination.
        /// </summary>
        public static void SyncStudioLighting(Vector4 lanternA, Vector4 lanternB, Vector4 speakerSpot,
            Vector3? keyDir = null, Color? keyColor = null, Color? rimColor = null, bool lightCharacters = true)
        {
            var roomMat = InteriorSharedMaterial;
            roomMat.SetVector(StudioLanternAId, lanternA);
            roomMat.SetVector(StudioLanternBId, lanternB);
            roomMat.SetVector(StudioSpeakerSpotId, speakerSpot);
            if (keyDir.HasValue) roomMat.SetVector(StudioKeyDirId, new Vector4(keyDir.Value.x, keyDir.Value.y, keyDir.Value.z, 0f));
            if (keyColor.HasValue) roomMat.SetColor(StudioKeyColorId, keyColor.Value);

            if (!lightCharacters) return;
            var charMat = HanTownVillager.StudioSharedMaterial;
            HanTownVillager.SyncStudioTextures();
            charMat.SetVector(StudioLanternAId, lanternA);
            charMat.SetVector(StudioLanternBId, lanternB);
            charMat.SetVector(StudioSpeakerSpotId, speakerSpot);
            if (keyDir.HasValue) charMat.SetVector(StudioKeyDirId, new Vector4(keyDir.Value.x, keyDir.Value.y, keyDir.Value.z, 0f));
            if (keyColor.HasValue) charMat.SetColor(StudioKeyColorId, keyColor.Value);
            if (rimColor.HasValue) charMat.SetColor(StudioRimColorId, rimColor.Value);
        }

        /// <summary>
        /// Creates a full rigged, animated, culture-authentic HanTownVillager wrapped inside an
        /// InteriorScholarRig (preserving -Z forward convention for all existing indoor stages!),
        /// complete with ground contact shadow disc and optional sculpted royal crown / scholar props.
        /// </summary>
        public static InteriorScholarRig CreateStudioCharacter(
            Transform parent, string name, string cultureFamily, int seed,
            uint robeRgb, uint accentRgb,
            bool isFemale, bool isChild, bool isMonarch, bool isGuard, bool isScholar,
            TownGuardRole guardRole, int layer, EeUnitSpec uniform = null)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.gameObject.layer = layer;

            var bodyPivot = new GameObject("Body").transform;
            bodyPivot.SetParent(root, false);
            bodyPivot.gameObject.layer = layer;

            // Choose deterministic variant matching requested sex (HanTownVillager: AppearanceIndex & 1 == 1 => Female)
            int variant = Mathf.Abs(seed) * 2 + (isFemale ? 1 : 0);
            string fam = string.IsNullOrEmpty(cultureFamily) ? "Huaxia" : cultureFamily;
            var actor = HanTownVillager.Create(bodyPivot, variant, fam, Mathf.Abs(seed) + 17);
            actor.name = name + "_HanRT";
            // HanTownVillager faces +Z; flip 180 deg inside Body pivot so local front matches -Z convention of stages!
            actor.transform.localPosition = Vector3.zero;
            actor.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            if (uniform != null)
                actor.SetEpochUniform(uniform);
            else if (guardRole != TownGuardRole.Civilian)
                actor.SetGuardRole(guardRole);
            else if (isGuard)
                actor.SetGuardRole(TownGuardRole.Infantry);

            float tintStrength = isMonarch ? 0.72f : isScholar ? 0.65f : guardRole != TownGuardRole.Civilian ? 0.45f : 0.48f;
            bool hideHat = isMonarch || isScholar || !isGuard && guardRole == TownGuardRole.Civilian;
            actor.ConfigureForStudio(layer, robeRgb, tintStrength, hideStrawHat: hideHat);
            actor.SetMotion(0f, false);

            // Grounded soft contact shadow disc beneath character feet (eliminates floating look!)
            if (!contactShadowMesh) contactShadowMesh = BuildContactShadowMesh();
            var shadowGo = InteriorInstance(root, "ContactShadow", contactShadowMesh, layer);
            shadowGo.transform.localPosition = new Vector3(0f, 0.008f, 0f);
            float shadowScale = guardRole == TownGuardRole.Cavalry ? 1.85f : guardRole == TownGuardRole.Artillery ? 1.65f : 1.0f;
            shadowGo.transform.localScale = new Vector3(shadowScale, 1f, shadowScale);

            // Head accessory anchor (used for camera look-at, head nod & sculpted Monarch Crown)
            var headPivot = new GameObject("Head").transform;
            headPivot.SetParent(bodyPivot, false);
            headPivot.localPosition = new Vector3(0f, 1.56f, 0f);
            headPivot.gameObject.layer = layer;

            if (isMonarch)
            {
                if (!imperialCrownMesh) imperialCrownMesh = BuildImperialCrownMesh();
                var crownGo = InteriorInstance(headPivot, "ImperialCrown", imperialCrownMesh, layer);
                crownGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            }

            // Right & Left gesture anchors (for optional scholar scroll / royal scepter animation)
            var rArmPivot = new GameObject("RightArm").transform;
            rArmPivot.SetParent(bodyPivot, false);
            rArmPivot.localPosition = new Vector3(0.26f, 1.08f, -0.14f);
            rArmPivot.gameObject.layer = layer;

            var lArmPivot = new GameObject("LeftArm").transform;
            lArmPivot.SetParent(bodyPivot, false);
            lArmPivot.localPosition = new Vector3(-0.26f, 1.08f, -0.14f);
            lArmPivot.gameObject.layer = layer;

            if (isScholar)
            {
                if (!scholarScrollMesh) scholarScrollMesh = BuildScholarScrollMesh();
                var scrollGo = InteriorInstance(rArmPivot, "ScholarScroll", scholarScrollMesh, layer);
                scrollGo.transform.localPosition = new Vector3(0.02f, -0.16f, -0.10f);
            }

            if (isChild) actor.SetLife(TownProfession.Child, 1);

            return new InteriorScholarRig
            {
                Root = root,
                Body = bodyPivot,
                Head = headPivot,
                RightArm = rArmPivot,
                LeftArm = lArmPivot,
                Actor = actor
            };
        }

        static Mesh BuildContactShadowMesh()
        {
            var a = new Form(false);
            a.Round(0f, 0f, 0f, 0.36f, 0.32f, 0.008f, 0.96f, 0x261d17u, 14);
            return a.Finish("StudioContactShadow");
        }

        static Mesh BuildImperialCrownMesh()
        {
            var a = new Form(false);
            // Ornate multi-tiered gilded diadem / imperial crown with crimson velvet cap & pearl finials
            a.Round(0f, 0f, 0f, 0.145f, 0.145f, 0.065f, 1.06f, Gold, 12);
            a.Round(0f, 0.055f, 0f, 0.135f, 0.135f, 0.085f, 0.86f, 0x9b221eu, 12);
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.PI * 0.25f;
                float cx = Mathf.Sin(ang) * 0.14f;
                float cz = Mathf.Cos(ang) * 0.14f;
                float spikeH = (k % 2 == 0) ? 0.11f : 0.075f;
                a.Round(cx, 0.055f, cz, 0.022f, 0.022f, spikeH, 0.35f, Gold, 6);
            }
            // Central imperial crest jewel & arched finial
            a.Round(0f, 0.13f, 0f, 0.042f, 0.042f, 0.055f, 0.55f, Gold, 8);
            a.Round(0f, 0.18f, 0f, 0.024f, 0.024f, 0.028f, 0.8f, 0xf6e8c4u, 8);
            return a.Finish("StudioImperialCrown");
        }

        static Mesh BuildScholarScrollMesh()
        {
            var a = new Form(false);
            // Unrolled parchment scroll with carved rosewood & gold rollers
            a.Box(0f, 0f, 0f, 0.22f, 0.16f, 0.015f, Linen);
            a.Round(-0.115f, -0.09f, 0f, 0.020f, 0.020f, 0.18f, 1f, DarkWood, 8);
            a.Round(0.115f, -0.09f, 0f, 0.020f, 0.020f, 0.18f, 1f, DarkWood, 8);
            a.Round(-0.115f, 0.09f, 0f, 0.024f, 0.024f, 0.024f, 1f, Gold, 6);
            a.Round(0.115f, 0.09f, 0f, 0.024f, 0.024f, 0.024f, 1f, Gold, 6);
            return a.Finish("StudioScholarScroll");
        }
    }
}
