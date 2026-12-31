using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static Mesh contactShadowMesh;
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
            TownGuardRole guardRole, int layer, EeUnitSpec uniform = null, int era = 2,
            ResidentLikeness? likeness = null, InteriorOccupant occupant = null, int? settlementKey = null,
            bool freeHands = false)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.gameObject.layer = layer;

            var bodyPivot = new GameObject("Body").transform;
            bodyPivot.SetParent(root, false);
            bodyPivot.gameObject.layer = layer;

            // The first roster slots belong to the settlement crew. The street
            // register uses a different appearance function for all later IDs.
            bool local = settlementKey.HasValue && occupant != null && occupant.LocalResidentId >= 0;
            bool household = local && occupant.LocalResidentId >= TownSettlement.MaxCrew;
            uint streetSeed = household
                ? TownCrowdResident.LocalAppearance(settlementKey.Value,occupant.LocalResidentId) : 0;
            int variant = local ? occupant.LocalResidentId : Mathf.Abs(seed) * 2 + (isFemale ? 1 : 0);
            string fam = string.IsNullOrEmpty(cultureFamily) ? "Huaxia" : cultureFamily;
            bool civilian = !isGuard && uniform == null && guardRole == TownGuardRole.Civilian;
            HanTownVillager actor;
            if (likeness.HasValue)
                actor = HanTownVillager.CreateRecorded(bodyPivot,likeness.Value,fam,portrait: civilian);
            else if (household)
                actor = HanTownVillager.CreateStreetResident(bodyPivot,fam,streetSeed,occupant.Female,portrait: civilian);
            else
                actor = HanTownVillager.Create(bodyPivot, variant, fam, local ? settlementKey.Value : Mathf.Abs(seed) + 17,
                    portrait: civilian);
            actor.name = name + "_HanRT";
            // HanTownVillager faces +Z; flip 180 deg inside Body pivot so local front matches -Z convention of stages!
            actor.transform.localPosition = Vector3.zero;
            actor.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            if (uniform != null)
                actor.SetEpochUniform(uniform, freeHands);
            else if (guardRole != TownGuardRole.Civilian)
                actor.SetGuardRole(guardRole);
            else if (isGuard)
                actor.SetGuardRole(TownGuardRole.Infantry);

            float tintStrength = isMonarch ? 0.72f : isScholar ? 0.65f : guardRole != TownGuardRole.Civilian ? 0.45f : 0.48f;
            if (civilian)
            {
                int age = HanTownVillager.AgeClassFor(likeness?.Age ?? occupant?.Age ?? (isChild ? 10 : 25));
                var trade = isScholar || isMonarch ? TownProfession.Scholar :
                    likeness.HasValue ? TownCrowdResident.RecordedTrade(likeness.Value.Seed,likeness.Value.Roles) :
                    IndoorTrade(occupant,household ? (int)(streetSeed>>3) : variant);
                actor.SetLife(trade, age, era);
                if (era == 5)
                {
                    int outfit = isMonarch ? 1 : likeness.HasValue || household
                        ? actor.RegisteredOutfit(likeness?.PersonId)
                        : HanTownVillager.ModernOutfitFor(actor.Profession,local ? variant : seed);
                    actor.SetModernOutfit(outfit);
                }
                // Ordinary shops and houses have no ceremonial colour. A
                // household member's shirt must not change with a seat swap.
                if (occupant != null && (local || likeness.HasValue) && !isMonarch && !isScholar)
                    tintStrength = 0f;
            }
            actor.ConfigureForStudio(layer, robeRgb, tintStrength, hideStrawHat: civilian || isMonarch || isScholar,
                crown: isMonarch);
            actor.SetMotion(0f, false);

            // Grounded soft contact shadow disc beneath character feet (eliminates floating look!)
            if (!contactShadowMesh) contactShadowMesh = BuildContactShadowMesh();
            var shadowGo = InteriorInstance(root, "ContactShadow", contactShadowMesh, layer);
            shadowGo.transform.localPosition = new Vector3(0f, 0.008f, 0f);
            float shadowScale = guardRole == TownGuardRole.Cavalry ? 1.85f : guardRole == TownGuardRole.Artillery ? 1.65f : 1.0f;
            int stageAge = actor.AgeClass;
            shadowScale *= LabourPose.WidthFor(stageAge);
            shadowGo.transform.localScale = new Vector3(shadowScale, 1f, shadowScale);

            // Camera and gesture anchor. The crown itself follows the actor’s head atlas.
            var headPivot = new GameObject("Head").transform;
            headPivot.SetParent(bodyPivot, false);
            headPivot.localPosition = LabourPose.FitAge(new Vector3(0f,1.56f,0f),stageAge);
            headPivot.localScale = Vector3.one * LabourPose.HeadScaleFor(stageAge);
            headPivot.gameObject.layer = layer;

            // Right & Left gesture anchors (for optional scholar scroll / royal scepter animation)
            var rArmPivot = new GameObject("RightArm").transform;
            rArmPivot.SetParent(bodyPivot, false);
            rArmPivot.localPosition = LabourPose.FitAge(new Vector3(0.26f,1.08f,-0.14f),stageAge);
            rArmPivot.localScale = Vector3.one * LabourPose.WidthFor(stageAge);
            rArmPivot.gameObject.layer = layer;

            var lArmPivot = new GameObject("LeftArm").transform;
            lArmPivot.SetParent(bodyPivot, false);
            lArmPivot.localPosition = LabourPose.FitAge(new Vector3(-0.26f,1.08f,-0.14f),stageAge);
            lArmPivot.localScale = rArmPivot.localScale;
            lArmPivot.gameObject.layer = layer;

            if (isScholar)
            {
                if (!scholarScrollMesh) scholarScrollMesh = BuildScholarScrollMesh();
                var scrollGo = InteriorInstance(rArmPivot, "ScholarScroll", scholarScrollMesh, layer);
                scrollGo.transform.localPosition = new Vector3(0.02f, -0.16f, -0.10f);
            }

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

        internal static int StudioNameSeed(string name,int fallback,int mask=0xfff) =>
            (name == null ? fallback : unchecked((int)FMath.Seed(name))) & mask;

        static TownProfession IndoorTrade(InteriorOccupant occupant, int variant)
        {
            if (occupant == null) return TownProfession.Commoner;
            if (occupant.LocalResidentId >= 0)
                return HanTownVillager.ProfessionOf(occupant.RoleTitle, variant);
            // Visitors do not acquire a trade by sitting at a table. Only
            // assign work clothes to unrecorded staff at dedicated stations.
            if (occupant.RecordedPersonId >= 0) return TownProfession.Commoner;
            return occupant.Station switch
            {
                InteriorStationKind.CarpenterBench => TownProfession.Carpenter,
                InteriorStationKind.ForgeAnvil => TownProfession.Smith,
                InteriorStationKind.LumberInspect => TownProfession.Apprentice,
                InteriorStationKind.HearthStove => TownProfession.Cook,
                InteriorStationKind.LoomCraft => TownProfession.Weaver,
                InteriorStationKind.ShopCounter => TownProfession.Merchant,
                InteriorStationKind.GrainSacks => TownProfession.Porter,
                InteriorStationKind.GrainLedger or InteriorStationKind.ClerkDesk => TownProfession.Scholar,
                _ => TownProfession.Commoner
            };
        }

        static Mesh BuildContactShadowMesh()
        {
            var a = new Form(false);
            a.Round(0f, 0f, 0f, 0.36f, 0.32f, 0.008f, 0.96f, 0x261d17u, 14);
            return a.Finish("StudioContactShadow");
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
