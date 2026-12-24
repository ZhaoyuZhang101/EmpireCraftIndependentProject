using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// Total War-inspired Live Real-Time 3D Field Battlefield rendered directly on the ORBIS planet terrain
    /// when zooming in on a field battle (or clicking a CK3 battle badge on the map):
    ///   - Multi-regiment 3D formations (Infantry lines, Archers, Cavalry wedges, Persistent Artillery batteries)
    ///   - 3D Heraldic Regiment Standards, Flying Parabolic Arrows & Cannonballs, Smoke/Flash, HanRT Clash Sparks
    ///   - Clickable RTS Unit Selection + 3D Ground Selection Ring + Overhead HP/Morale/Reload Bars
    /// </summary>
    internal sealed partial class TownBattlefieldView : IDisposable
    {
        // Preserve the field's own framing at the reference resolution.
        // Littoral fitting may shrink it further to follow a narrow inlet.
        internal static float NominalMetre(WorldData map, float tileAngle) =>
            tileAngle * (float)DistrictFootprint.ResolutionScale(map) / 62f;

        sealed class RegimentVisual
        {
            public RtsUnit Unit;
            public bool UsesVehicles;
            public HanTownVillager[] Soldiers;
            public GameObject[] Vehicles;
            public MeshFilter[] VehicleFilters;
            public bool CompactVehicles;
            public TownBuildingShadows.Caster[] Shadows;
            public GameObject[] WeaponAttachments; // Attached 3D musket/matchlock/handgonne/pike/carbine or custom cannon!
            public GameObject[] GunFlashes;        // Per-cannon or per-rank muzzle flashes!
            public GameObject FieldDefenseGo;      // Bamboo palisade / Ming Cheying war-wagon / Battery gabion!
            public GameObject BannerGo;
            public MeshFilter BannerFilter;
            public Mesh BannerMesh;
            public GameObject FlashGo, MuzzleSmokeGo;
            public float NextImpactAt;
        }

        sealed class DeserterVisual
        {
            public HanTownVillager Actor;
            public TownBuildingShadows.Caster Shadow;
        }

        readonly Transform root;
        readonly EeUnitMeshBank unitModels = new EeUnitMeshBank();
        readonly PlanetLocation center;
        readonly PlanetLocalProjection fieldProjection;
        readonly float scale; // radians per battlefield metre
        readonly Material glintMat, smokeMat, groundMat, gunpowderSmokeMat;
        readonly Mesh arrowMesh, cannonballMesh, smokeMesh, dustMesh, flashMesh, ringMesh, routBannerMesh;
        readonly Dictionary<int, RegimentVisual> regiments = new Dictionary<int, RegimentVisual>();
        readonly Dictionary<int, DeserterVisual> deserterVisuals = new Dictionary<int, DeserterVisual>();
        readonly HashSet<int> activeDeserterIds = new HashSet<int>();
        readonly List<int> staleDeserterIds = new List<int>();
        readonly List<GameObject> projectilePool = new List<GameObject>();
        readonly List<GameObject> smokePool = new List<GameObject>();
        readonly List<GameObject> dustPool = new List<GameObject>();
        readonly GameObject selectionRing;
        readonly GameObject groundGo;
        readonly Mesh groundMesh;
        readonly TownBattleWater ocean;
        readonly TownHanImpactView impacts;

        public readonly RtsFieldBattleSim Sim;
        public readonly TownArmyMapLayer.FieldBattleEncounter Encounter;
        public int SelectedUnitId { get; set; } = -1;
        public int HoveredUnitId { get; private set; } = -1;
        public int ForcedHoverUnitId { get; set; } = -1;
        public bool Paused { get; set; }
        public float SpeedMultiplier { get; set; } = 1f;
        public PlanetLocation Center => center;

        public TownBattlefieldView(Transform parent, TownArmyMapLayer.FieldBattleEncounter encounter, float metresScale)
            : this(parent, encounter, metresScale, null)
        {
        }

        public TownBattlefieldView(Transform parent, TownArmyMapLayer.FieldBattleEncounter encounter, float metresScale, RtsBattleEra? eraOverride)
        {
            Encounter = encounter ?? throw new ArgumentNullException(nameof(encounter));
            center = encounter.Location;
            fieldProjection = new PlanetLocalProjection(center);
            scale = (float)(encounter.Shore?.RadiansPerMetre ?? metresScale);
            root = TownDemoView.Child(parent, $"实时野战战场_{encounter.AttackerRealm.Name}_vs_{encounter.DefenderRealm.Name}");

            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint");
            if (!shader) shader = Shader.Find("Sprites/Default");
            glintMat = new Material(shader) { hideFlags = HideFlags.DontSave };
            var smokeShader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownBattleSmoke");
            smokeMat = smokeShader ? new Material(smokeShader) { hideFlags = HideFlags.DontSave } : glintMat;
            var groundShader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownBattlefieldGround");
            groundMat = groundShader ? new Material(groundShader) { hideFlags = HideFlags.DontSave } : glintMat;
            var gpSmokeShader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownGunpowderSmoke");
            gunpowderSmokeMat = gpSmokeShader ? new Material(gpSmokeShader) { hideFlags = HideFlags.DontSave } : smokeMat;

            arrowMesh = BuildArrowMesh();
            cannonballMesh = TownArchitecture.VolleyShot();
            smokeMesh = TownArchitecture.VolleySmoke();
            dustMesh = TownArchitecture.BattleDust();
            flashMesh = TownArchitecture.VolleyFlash();
            ringMesh = TownDemoView.BuildSelectionRingMesh(new Color32(246, 208, 92, 255));
            routBannerMesh = BuildRoutBannerMesh();
            InitGunpowderAssets();
            impacts = new TownHanImpactView(root);

            selectionRing = new GameObject("战场选中光环") { layer = root.gameObject.layer };
            selectionRing.transform.SetParent(root, false);
            selectionRing.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            var rr = selectionRing.AddComponent<MeshRenderer>();
            rr.sharedMaterial = glintMat;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            rr.receiveShadows = false;
            selectionRing.SetActive(false);

            string aFam = Names.PeopleOf(encounter.AttackerRealm);
            string dFam = Names.PeopleOf(encounter.DefenderRealm);
            uint aRgb = TownArmyMapLayer.RealmRgbOf(encounter.AttackerRealm);
            uint dRgb = TownArmyMapLayer.RealmRgbOf(encounter.DefenderRealm);
            int aInit = encounter.Ck3Sim != null ? encounter.Ck3Sim.Attacker.InitialSoldiers : encounter.AttackerTotal;
            int dInit = encounter.Ck3Sim != null ? encounter.Ck3Sim.Defender.InitialSoldiers : encounter.DefenderTotal;
            RtsBattleEra detectedEra = eraOverride ?? (encounter.Theater == EeBattleTheater.Land
                ? RtsFieldBattleSim.DetectEra(
                    encounter.AttackerRealm, encounter.DefenderRealm, encounter.AttackerCorps, encounter.DefenderCorps)
                : RtsBattleEra.Classic);
            bool useGunpowderFormationBattle = detectedEra != RtsBattleEra.Classic && encounter.Theater == EeBattleTheater.Land;
            if (useGunpowderFormationBattle && !eraOverride.HasValue)
            {
                string atkCul = encounter.AttackerRealm != null ? (TechnologySystem.GetCultureOf(encounter.AttackerRealm) ?? "") : "";
                string defCul = encounter.DefenderRealm != null ? (TechnologySystem.GetCultureOf(encounter.DefenderRealm) ?? "") : "";
                if (Math.Max(EeUnitCatalog.CultureEpochTier(atkCul), EeUnitCatalog.CultureEpochTier(defCul)) >= 8)
                    useGunpowderFormationBattle = false;
            }
            if (useGunpowderFormationBattle)
            {
                Sim = new RtsFieldBattleSim(
                    encounter.AttackerRealm.Name, aFam, aRgb, aInit, encounter.AttackerCorps?.id ?? -1, encounter.AttackerRealm.Id,
                    encounter.DefenderRealm.Name, dFam, dRgb, dInit, encounter.DefenderCorps?.id ?? -1, encounter.DefenderRealm.Id,
                    detectedEra);
            }
            else
            {
                Sim = RtsFieldBattleSim.CreateEeBattle(
                    EmpireWorld.Current, encounter.Theater,
                    encounter.AttackerRealm, aRgb, encounter.AttackerCorps, encounter.AttackerFleet, aInit,
                    encounter.DefenderRealm, dRgb, encounter.DefenderCorps, encounter.DefenderFleet, dInit, encounter.Ck3Sim);
            }
            encounter.Ck3Sim?.ApplyCk3StateToRtsSim(Sim);
            SelectedUnitId = -1; // Nothing selected until clicked (hover shows compact HP tooltip!)

            for (int i = 0; i < Sim.Units.Count; i++)
                CreateRegimentVisual(Sim.Units[i]);
            if (Sim.Theater != EeBattleTheater.Land)
                ocean = new TownBattleWater(root, Sim, center, scale, OffsetMetres);

            // Total War battlefield ground dressing spanning both deployed battle lines
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < Sim.Units.Count; i++)
            {
                var u = Sim.Units[i];
                minX = Mathf.Min(minX, u.X); maxX = Mathf.Max(maxX, u.X);
                minZ = Mathf.Min(minZ, u.Z); maxZ = Mathf.Max(maxZ, u.Z);
            }
            if (minX <= maxX && Sim.Theater == EeBattleTheater.Land)
            {
                bool gp = Sim.Era != RtsBattleEra.Classic;
                float padX = gp ? 18f : 14f, padZ = gp ? 14f : 12f;
                groundMesh = TownArchitecture.BattlefieldDressing((int)(encounter.Key & 0x7fffffff),
                    minX - padX, maxX + padX, minZ - padZ, maxZ + padZ, gunpowderField: gp);
                groundGo = new GameObject("战场地表细节") { layer = root.gameObject.layer };
                groundGo.transform.SetParent(root, false);
                groundGo.AddComponent<MeshFilter>().sharedMesh = groundMesh;
                var gr = groundGo.AddComponent<MeshRenderer>();
                gr.sharedMaterial = groundMat;
                gr.shadowCastingMode = ShadowCastingMode.Off;
                gr.receiveShadows = false;
            }
        }

        void CreateRegimentVisual(RtsUnit u)
        {
            if (EeBattlefieldModels.UsesVehicleOrShipMesh(u.EeSpec))
            {
                CreateVehicleOrShipVisual(u);
                return;
            }
            int count = u.IsGunpowderUnit
                ? Mathf.Clamp(RtsGunpowderFormationLayout.ModelCountFor(u), 2, 20)
                : Mathf.Clamp(RtsFormationSpec.ForRegiment(u.SoldiersMax, u.Arm).ModelCount, 2, 15);
            var soldiers = new HanTownVillager[count];
            var sh = new TownBuildingShadows.Caster[count];
            TownGuardRole role = u.Arm switch
            {
                RtsArmType.Archer => u.IsGunpowderUnit ? TownGuardRole.Infantry : TownGuardRole.Archer,
                RtsArmType.Cavalry => TownGuardRole.Cavalry,
                RtsArmType.Artillery => TownGuardRole.Artillery,
                _ => TownGuardRole.Infantry
            };
            for (int i = 0; i < count; i++)
            {
                soldiers[i] = HanTownVillager.Create(root, 400 + u.UnitId * 24 + i, u.CultureFamily, u.UnitId * 97 + i * 17);
                if (u.EeSpec != null)
                {
                    soldiers[i].SetEpochUniform(u.EeSpec);
                }
                else if (u.IsHeavyArtillery)
                {
                    // Multi-gun gunpowder battery: ALL soldiers are crisp infantry gunners/loaders beside our detailed 3D cannons!
                    soldiers[i].SetGuardRole(TownGuardRole.Infantry);
                }
                else
                {
                    // Classic artillery battery: slot 0 is baked cannon + gunner, slot 1+ is escort loader!
                    soldiers[i].SetGuardRole(u.Arm == RtsArmType.Artillery && i > 0 ? TownGuardRole.Infantry : role);
                }
                soldiers[i].name = $"{u.Name}_{i + 1}";
            }

            var bMesh = BuildRegimentBannerMesh(u.TeamRgb, u.Side == 0);
            var bGo = new GameObject($"{u.Name}_军旗") { layer = root.gameObject.layer };
            bGo.transform.SetParent(root, false);
            var bFilter = bGo.AddComponent<MeshFilter>();
            bFilter.sharedMesh = bMesh;
            var br = bGo.AddComponent<MeshRenderer>();
            br.sharedMaterial = glintMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;

            GameObject flashGo = null, muzzleSmokeGo = null;
            if (!u.IsHeavyArtillery && (u.Arm == RtsArmType.Artillery || (u.EeSpec != null && u.EeSpec.Trajectory is EeWeaponTrajectory.BulletVolley or EeWeaponTrajectory.Cannonball or EeWeaponTrajectory.ArtilleryShell or EeWeaponTrajectory.GuidedMissile)))
            {
                flashGo = new GameObject($"{u.Name}_炮口焰") { layer = root.gameObject.layer };
                flashGo.transform.SetParent(root, false);
                flashGo.AddComponent<MeshFilter>().sharedMesh = flashMesh;
                var fr = flashGo.AddComponent<MeshRenderer>();
                fr.sharedMaterial = glintMat;
                fr.shadowCastingMode = ShadowCastingMode.Off;
                fr.receiveShadows = false;
                flashGo.SetActive(false);

                muzzleSmokeGo = new GameObject($"{u.Name}_炮口硝烟") { layer = root.gameObject.layer };
                muzzleSmokeGo.transform.SetParent(root, false);
                muzzleSmokeGo.AddComponent<MeshFilter>().sharedMesh = smokeMesh;
                var sr = muzzleSmokeGo.AddComponent<MeshRenderer>();
                sr.sharedMaterial = smokeMat;
                sr.shadowCastingMode = ShadowCastingMode.Off;
                sr.receiveShadows = false;
                muzzleSmokeGo.SetActive(false);
            }

            var rv = new RegimentVisual
            {
                Unit = u,
                Soldiers = soldiers,
                Shadows = sh,
                BannerGo = bGo,
                BannerFilter = bFilter,
                BannerMesh = bMesh,
                FlashGo = flashGo,
                MuzzleSmokeGo = muzzleSmokeGo
            };
            SetupGunpowderRegimentVisual(rv);
            regiments[u.UnitId] = rv;
        }

        internal PlanetLocation OffsetMetres(float x, float z)
        {
            if (Encounter.Shore == null)
                return PlanetCoordinateSystem.FromWorld(fieldProjection.Exp(x * scale, z * scale), default, 1);
            var point = Encounter.Shore.PointAt(x, z);
            return new PlanetLocation(point.Longitude * Math.PI / 180, point.Latitude * Math.PI / 180);
        }

        PlanetLocation FormationLocation(RtsUnit unit, float x, float z) =>
            OffsetMetres(Encounter.Shore == null ? x : Sim.ClampDomainX(unit, x), z);

        float FieldBearing(float dx, float dz, float z) => Encounter.Shore == null
            ? Mathf.Atan2(dx, dz) * Mathf.Rad2Deg : (float)Encounter.Shore.Bearing(dx, dz, z);

        internal Vector2 FieldCoordinates(PlanetLocation location)
        {
            if (Encounter.Shore != null)
            {
                var point = new FlatSeaPoint(location.Longitude * 180 / Math.PI, location.Latitude * 180 / Math.PI);
                Encounter.Shore.FieldAt(point, out double x, out double z);
                return new Vector2((float)x, (float)z);
            }
            var offset = fieldProjection.Log(PlanetCoordinateSystem.SurfaceNormal(location));
            return new Vector2((float)(offset.X / scale), (float)(offset.Y / scale));
        }

        public void TickAndDraw(float dt, bool running, FlatScrollNavigator nav, Camera camera, TownBuildingShadows shadows, TownDemoHud hud)
        {
            if (Sim.Era == RtsBattleEra.Classic)
                HandleRtsPointerOrders(camera, nav);
            if (running && !Paused)
            {
                int cannonBefore=Sim.TotalCannonSalvos, volleysBefore=Sim.TotalArrowVolleys;
                float simDt = Mathf.Min(0.16f, dt * Mathf.Clamp(SpeedMultiplier, 0.25f, 3f));
                int sub = simDt > 0.08f ? 2 : 1;
                for (int k = 0; k < sub; k++) Sim.Tick(simDt / sub);
                bool guns=Sim.TotalCannonSalvos>cannonBefore, ranged=Sim.TotalArrowVolleys>volleysBefore;
                if(guns || ranged)
                {
                    // Counts also include torpedoes, missiles and bombs. Identify the
                    // actual projectile and coalesce salvos in the same simulation step.
                    for(int k=Sim.Projectiles.Count-1;k>=0;k--)
                    {
                        var shot=Sim.Projectiles[k];
                        if(shot.Impacted || shot.Progress*shot.Duration>simDt+.001f || shot.BounceIndex>0)continue;
                        (WorldCue cue,float level)=shot.Kind switch
                        {
                            RtsProjectileKind.Arrow when ranged=>(WorldCue.Bow,.32f),
                            RtsProjectileKind.BulletVolley or RtsProjectileKind.MusketBall or
                            RtsProjectileKind.HandgonneShot or RtsProjectileKind.PistolShot when ranged=>(WorldCue.Volley,.44f),
                            RtsProjectileKind.Cannonball or RtsProjectileKind.ExplosiveShell or
                            RtsProjectileKind.ArtilleryShell or RtsProjectileKind.CanisterShot when guns=>(WorldCue.Cannon,.68f),
                            _=>default
                        };
                        if(level==0 || !nav.TryTownSurface(OffsetMetres(shot.StartX,shot.StartZ),out var muzzle,out _) ||
                            !WorldSound.AtSurface(camera,cue,muzzle,level))continue;
                        if(cue==WorldCue.Cannon)guns=false;else ranged=false;
                        if(!guns && !ranged)break;
                    }
                }
            }
            impacts.Tick(camera, running && !Paused ? dt : 0f);
            ocean?.Draw(nav, Sim.Elapsed);
            if (groundGo) TownDemoView.Place(groundGo.transform, nav, center, scale);
            DrawGroundMarks(nav);

            // 1. Place & animate every Total War regiment formation on the live 3D planet terrain!
            for (int i = 0; i < Sim.Units.Count; i++)
            {
                var u = Sim.Units[i];
                if (!regiments.TryGetValue(u.UnitId, out var rv)) continue;
                rv.NextImpactAt = Mathf.Max(0f, rv.NextImpactAt - dt);
                if (rv.UsesVehicles)
                {
                    DrawVehicleOrShipRegiment(u, rv, nav, shadows);
                    continue;
                }

                if (!u.IsAlive)
                {
                    for (int s = 0; s < rv.Soldiers.Length; s++) rv.Soldiers[s].gameObject.SetActive(false);
                    HideGunpowderRegimentAttachments(rv);
                    rv.BannerGo.SetActive(false);
                    if (rv.FlashGo) rv.FlashGo.SetActive(false);
                    if (rv.MuzzleSmokeGo) rv.MuzzleSmokeGo.SetActive(false);
                    continue;
                }

                Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
                if (fwd.sqrMagnitude < 1e-4f) fwd = u.Side == 0 ? Vector2.right : Vector2.left;
                fwd.Normalize();
                Vector2 right = new Vector2(-fwd.y, fwd.x);
                float yaw = FieldBearing(fwd.x, fwd.y, u.Z);

                // Dynamically shrink/reshape normal-human-scale phalanx based on live surviving troop count!
                var spec = RtsFormationSpec.ForRegiment(u.SoldiersAlive, u.Arm);
                int aliveVis = u.IsGunpowderUnit
                    ? Mathf.Clamp(Math.Min(RtsGunpowderFormationLayout.ModelCountFor(u), u.SoldiersAlive), 1, rv.Soldiers.Length)
                    : Mathf.Clamp(Math.Min(spec.ModelCount, u.SoldiersAlive), 1, rv.Soldiers.Length);
                u.VisualModels = aliveVis;
                Sim.Batteries.TryGetValue(u.UnitId, out var bat);

                // Formation disruption (被冲乱) scatter + shock knockback wave!
                float disorder = u.Action == RtsUnitAction.Routing
                    ? 1.0f
                    : Mathf.Clamp01((1f - u.CohesionRatio) * 1.18f);
                float shockWave = u.RecentShockAge < 0.85f
                    ? Mathf.Sin(Mathf.Clamp01(u.RecentShockAge / 0.85f) * Mathf.PI)
                    : 0f;
                Vector2 shockVec = new Vector2(u.ShockDirX, u.ShockDirZ);
                if (shockVec.sqrMagnitude < 1e-4f) shockVec = -fwd;
                else shockVec.Normalize();

                for (int s = 0; s < rv.Soldiers.Length; s++)
                {
                    var actor = rv.Soldiers[s];
                    if (s >= aliveVis)
                    {
                        actor.gameObject.SetActive(false);
                        if (rv.WeaponAttachments != null && s < rv.WeaponAttachments.Length && rv.WeaponAttachments[s])
                            rv.WeaponAttachments[s].SetActive(false);
                        if (rv.GunFlashes != null && s < rv.GunFlashes.Length && rv.GunFlashes[s])
                            rv.GunFlashes[s].SetActive(false);
                        continue;
                    }
                    float lat, dep, extraYaw = 0f;
                    int rank = 0, platoon = 0;
                    bool isPikeSlot = false;
                    if (u.IsGunpowderUnit)
                    {
                        RtsGunpowderFormationLayout.SlotOffset(u, s, aliveVis, out lat, out dep, out rank, out platoon, out isPikeSlot, out extraYaw);
                    }
                    else
                    {
                        spec.SlotOffset(s, out lat, out dep);
                        if (u.Formation == RtsFormation.Square && u.Arm == RtsArmType.Infantry)
                        {
                            lat *= 0.82f;
                            dep *= 0.82f;
                            if (dep < -0.15f) extraYaw = lat < 0f ? -110f : (lat > 0f ? 110f : 180f);
                            else if (Mathf.Abs(lat) > 0.65f) extraYaw = lat > 0f ? 42f : -42f;
                        }
                    }

                    Vector2 pos = new Vector2(u.X, u.Z) + right * lat + fwd * dep;

                    // Disrupted or routing soldiers scatter out of rank & stagger from cavalry/artillery shock!
                    if ((disorder > 0.06f || shockWave > 0.01f) && !(u.Arm == RtsArmType.Artillery && (s == 0 || u.IsHeavyArtillery)))
                    {
                        uint h = (uint)(u.UnitId * 73856093 ^ (s + 1) * 19349663);
                        float r1 = ((h & 0x3FFu) / 1023f) * 2f - 1f;
                        float r2 = (((h >> 10) & 0x3FFu) / 1023f) * 2f - 1f;
                        float r3 = ((h >> 20) & 0x3FFu) / 1023f;
                        float weave = Mathf.Sin(Sim.Elapsed * (2.6f + r3 * 2.2f) + s * 1.9f + u.UnitId) * 0.24f;
                        float spread = u.Action == RtsUnitAction.Routing ? 1.75f : 1.28f;
                        float dAmt = disorder * disorder;
                        pos += right * ((r1 * spread + weave) * dAmt)
                             + fwd * ((r2 * spread * 0.88f - dAmt * 0.25f) * dAmt);
                        if (shockWave > 0.01f)
                            pos += shockVec * (shockWave * (0.48f + r3 * 0.68f));

                        if (u.Action == RtsUnitAction.Routing)
                        {
                            extraYaw += r1 * 24f + weave * 32f;
                        }
                        else if (disorder > 0.14f)
                        {
                            extraYaw += (r1 * 48f + weave * 36f) * disorder;
                        }
                    }

                    var loc = FormationLocation(u, pos.x, pos.y);
                    if (!TownDemoView.Place(actor.transform, nav, loc, scale)) continue;
                    var north = actor.transform.forward;
                    // Keep X/Z rotation strictly zero so HanPixel shader's 2.5D ground footing stays crisp & upright!
                    actor.transform.rotation *= Quaternion.Euler(0f, yaw + extraYaw, 0f);

                    if (u.IsHeavyArtillery && bat != null)
                    {
                        // Multi-gun gunpowder battery crew stands slightly aside the gun carriage & animates loading/aiming!
                        bool isGunner = (s & 1) == 0;
                        if (isGunner) actor.transform.position -= actor.transform.right * (0.68f * scale) + actor.transform.forward * (0.35f * scale);
                        actor.SetArtilleryCue(bat.CrewAnimationCue());
                        UpdateGunpowderAttachment(rv, u, s, rank, platoon, isPikeSlot, actor.transform, nav, loc, yaw + extraYaw, bat);
                    }
                    else if (u.Arm == RtsArmType.Artillery && s == 0 && bat != null)
                    {
                        float recoil = bat.FlashAge >= 0f && bat.FlashAge < 0.40f
                            ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(bat.FlashAge / 0.36f)) * 0.16f : 0f;
                        actor.transform.position -= actor.transform.forward * (recoil * scale);
                        actor.SetArtilleryCue(bat.CrewAnimationCue());
                        if (rv.FlashGo)
                        {
                            bool showFlash = bat.FlashAge >= 0f && bat.FlashAge < 0.16f;
                            rv.FlashGo.SetActive(showFlash);
                            var muzzle = actor.transform.TransformPoint(new Vector3(0.408f, 0.843f, 1.502f));
                            if (showFlash)
                            {
                                rv.FlashGo.transform.SetPositionAndRotation(muzzle, actor.transform.rotation);
                                rv.FlashGo.transform.localScale = Vector3.one * (scale * 1.15f);
                            }
                            if (rv.MuzzleSmokeGo)
                            {
                                bool smoke = bat.FlashAge >= 0.02f && bat.FlashAge < 1.6f;
                                rv.MuzzleSmokeGo.SetActive(smoke);
                                if (smoke)
                                {
                                    float su = Mathf.Clamp01(bat.FlashAge / 1.6f);
                                    var up = actor.transform.up;
                                    var fwdW = actor.transform.forward;
                                    rv.MuzzleSmokeGo.transform.SetPositionAndRotation(
                                        muzzle + (fwdW * (0.35f + 1.1f * su) + up * (0.10f + 0.95f * su)) * scale,
                                        actor.transform.rotation * Quaternion.Euler(0f, su * 50f, 0f));
                                    float ss = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Min(1f, su * 1.2f))), 0.6f) * 1.05f;
                                    rv.MuzzleSmokeGo.transform.localScale = Vector3.one * (scale * Mathf.Max(0.1f, ss));
                                }
                            }
                        }
                    }
                    else
                    {
                        // Kneeling front rank in Fire-by-Rank / 三段击 & Hollow Square!
                        bool kneelFront = u.IsFirearmInfantry && !isPikeSlot && rank == 0
                            && (u.FireDrill == RtsFireDrill.FireByRank || u.Formation == RtsFormation.Square)
                            && (u.Action is RtsUnitAction.VolleyFire or RtsUnitAction.Aiming or RtsUnitAction.Reloading or RtsUnitAction.Bracing);
                        if (kneelFront)
                            actor.transform.position -= actor.transform.up * (0.28f * scale);

                        float motionSpeed = u.Action switch
                        {
                            RtsUnitAction.Routing => 1.75f,
                            RtsUnitAction.Charging or RtsUnitAction.BayonetAssault or RtsUnitAction.Flanking or RtsUnitAction.Pursuing => 1.48f,
                            RtsUnitAction.CaracoleAdvance or RtsUnitAction.CaracoleWheelBack => 1.38f,
                            RtsUnitAction.Skirmishing => 1.20f,
                            RtsUnitAction.Marching or RtsUnitAction.SortieFallback => 0.95f,
                            _ => 0f
                        };
                        bool meleePose = u.Action is RtsUnitAction.Melee or RtsUnitAction.BayonetAssault;
                        if (meleePose && running && !Paused && u.Arm != RtsArmType.Cavalry)
                        {
                            // Real melee combat swings using WallEncounterPoses (fixes idle melee bug!)
                            string clip = (s % 4) switch { 0 => "atk1", 1 => "atk2", 2 => "atk3", _ => "guard" };
                            float phase = Mathf.Repeat(Sim.Elapsed * 1.45f + s * 0.27f + u.UnitId * 0.13f, 1f);
                            actor.SetHanCombatPose(clip, phase);
                        }
                        else
                        {
                            bool combat = u.Action is RtsUnitAction.Melee or RtsUnitAction.Firing or RtsUnitAction.VolleyFire or RtsUnitAction.Disrupted or RtsUnitAction.Bracing;
                            actor.SetMotion(running && !Paused ? motionSpeed : 0f, combat);
                        }
                        if (u.IsGunpowderUnit)
                            UpdateGunpowderAttachment(rv, u, s, rank, platoon, isPikeSlot, actor.transform, nav, loc, yaw + extraYaw, bat);
                    }

                    var upVec = PlanetCoordinateSystem.SurfaceNormal(loc);
                    Vector3 radial = new Vector3((float)upVec.X, (float)upVec.Y, (float)upVec.Z);
                    actor.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
                    shadows?.DrawResident(ref rv.Shadows[s], actor, radial);
                }

                // Place Ming Bamboo Palisade / Cheying War-Wagon / Artillery Gabion earthworks cleanly in front of regiment!
                UpdateFieldDefenseVisual(rv, u, nav, fwd, yaw);

                // Place 3D Heraldic Regiment Standard: hollow square puts flag in the protected hollow CENTER!
                float backDist = u.Formation == RtsFormation.Square
                    ? 0f
                    : (u.IsGunpowderUnit ? 1.85f : spec.Rows * spec.DepthSpacing * 0.5f + 0.65f);
                var flagLoc = FormationLocation(u, u.X - fwd.x * backDist, u.Z - fwd.y * backDist);
                if (rv.BannerFilter)
                {
                    var wantMesh = u.Action == RtsUnitAction.Routing ? routBannerMesh : rv.BannerMesh;
                    if (rv.BannerFilter.sharedMesh != wantMesh) rv.BannerFilter.sharedMesh = wantMesh;
                }
                if (TownDemoView.Place(rv.BannerGo.transform, nav, flagLoc, scale))
                {
                    if (u.Action == RtsUnitAction.Routing)
                    {
                        float panicSway = Mathf.Sin(Sim.Elapsed * 9.5f + u.UnitId * 2.1f) * 14f;
                        rv.BannerGo.transform.rotation *= Quaternion.Euler(18f, yaw + panicSway, 12f);
                    }
                    else if (u.IsDisrupted || u.IsWavering)
                    {
                        float tremble = Mathf.Sin(Sim.Elapsed * 11f + u.UnitId * 1.9f) * 5.5f;
                        float tilt = 12f + (1f - u.CohesionRatio) * 10f;
                        rv.BannerGo.transform.rotation *= Quaternion.Euler(tilt * 0.35f, yaw + tremble, tilt);
                    }
                    else
                    {
                        float sway = Mathf.Sin(Sim.Elapsed * 3.6f + u.UnitId * 1.37f) * (u.Action == RtsUnitAction.Bracing ? 2.8f : 6.5f);
                        rv.BannerGo.transform.rotation *= Quaternion.Euler(0f, yaw + sway, Mathf.Sin(Sim.Elapsed * 2.4f + u.UnitId) * 2.2f);
                    }
                }

                // Firearm / Musket / Rifle / ATGM Muzzle Flash & Gunsmoke for humanoid regiments!
                if (u.Arm != RtsArmType.Artillery && rv.FlashGo)
                    UpdateRegimentMuzzleVfx(u, rv);
                bool sparkNow = u.Action is RtsUnitAction.Melee or RtsUnitAction.Disrupted or RtsUnitAction.Pursuing || u.RecentShockAge < 0.28f;
                if (sparkNow && rv.NextImpactAt <= 0f && camera && rv.Soldiers[0].gameObject.activeInHierarchy)
                {
                    rv.NextImpactAt = u.RecentShockAge < 0.28f ? 0.26f : 0.52f + (u.UnitId % 3) * 0.14f;
                    var dir = rv.Soldiers[0].transform.forward;
                    impacts.Play(u.Side == 0 ? TownHanImpactKind.Swing : TownHanImpactKind.Hit, rv.Soldiers[0].transform, dir, camera, u.UnitId);
                }
            }

            // 1b. Render individual sprinting 3D Deserters peeling off disrupted/routing regiments (阵型冲乱逃兵)!
            DrawDeserters(running, nav, shadows);

            // Detect Hover over any regiment (mouse position or forced validation hover) -> show ONLY compact HP bar Tooltip!
            HoveredUnitId = ForcedHoverUnitId;
            if (HoveredUnitId < 0 && camera)
                HoveredUnitId = FindRegimentAtScreen(camera, Input.mousePosition, maxPixelRadius: 56f);

            if (hud != null && camera && HoveredUnitId >= 0 && regiments.TryGetValue(HoveredUnitId, out var hrv) &&
                hrv.Unit.IsAlive && hrv.BannerGo.activeInHierarchy)
            {
                var hu = hrv.Unit;
                var hSpec = RtsFormationSpec.ForRegiment(hu.SoldiersAlive, hu.Arm);
                Vector3 top = hrv.BannerGo.transform.TransformPoint(new Vector3(0f, 3.05f, 0f));
                Vector3 scr = camera.WorldToScreenPoint(top);
                if (scr.z > 0f && (camera.pixelRect.Contains(scr) || ForcedHoverUnitId == HoveredUnitId))
                {
                    var pr = camera.pixelRect;
                    scr.x = Mathf.Clamp(scr.x, pr.xMin + 24f, pr.xMax - 24f);
                    scr.y = Mathf.Clamp(scr.y, pr.yMin + 24f, pr.yMax - 24f);
                    string stateTag = hu.Action == RtsUnitAction.Routing
                        ? $"溃逃中! 逃兵{hu.DesertersLost}"
                        : hu.IsDisrupted
                            ? $"阵型冲乱 齐整{(int)hu.Cohesion}%"
                            : $"{hu.DrillOrAmmoTag()} · {RtsUnit.ActionLabel(hu.Action, hu.ReloadProgress)}";
                    string formName = hu.IsGunpowderUnit ? hu.WeaponLabel() : hSpec.DisplayName;
                    hud.PinHoverHealthTooltip(
                        $"{hu.Name} · {formName} [{stateTag}]",
                        (int)hu.Hp, (int)hu.MaxHp, hu.HpRatio, hu.MoraleRatio, hu.TeamRgb, scr, hu.Arm);
                }
            }

            // 2. Render 3D Selection Ring under selected RTS regiment
            RtsUnit selUnit = null;
            for (int i = 0; i < Sim.Units.Count; i++)
                if (Sim.Units[i].UnitId == SelectedUnitId && Sim.Units[i].IsAlive) { selUnit = Sim.Units[i]; break; }
            if (selUnit != null && TownDemoView.Place(selectionRing.transform, nav, OffsetMetres(selUnit.X, selUnit.Z), scale * 1.95f))
            {
                float selYaw = FieldBearing(selUnit.FacingX, selUnit.FacingZ, selUnit.Z);
                selectionRing.transform.rotation *= Quaternion.Euler(0f, selYaw, 0f);
                selectionRing.SetActive(true);
            }
            else
                selectionRing.SetActive(false);

            // 3. Render Flying 3D Projectiles (Gunpowder Volleys/Canister/Ricochet/Mortars OR EE Multi-Domain Bullets/Torpedoes/Missiles/Lasers) + Drifting Smoke Banks!
            if (Sim.Era != RtsBattleEra.Classic)
                DrawProjectiles(nav);
            else
                DrawEeProjectilesAndDust(nav);
            DrawGunpowderSmokeBanks(nav);
        }

        void DrawDeserters(bool running, FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            activeDeserterIds.Clear();
            for (int i = 0; i < Sim.Deserters.Count; i++)
            {
                var d = Sim.Deserters[i];
                if (d.Escaped) continue;
                activeDeserterIds.Add(d.Id);

                if (!deserterVisuals.TryGetValue(d.Id, out var dv))
                {
                    var actor = HanTownVillager.Create(root, 9000 + d.Id, d.CultureFamily, d.AppearanceSeed);
                    TownGuardRole role = d.Arm switch
                    {
                        RtsArmType.Archer => TownGuardRole.Archer,
                        RtsArmType.Cavalry => TownGuardRole.Cavalry,
                        _ => TownGuardRole.Infantry // Artillery deserters abandon the gun and flee on foot!
                    };
                    actor.SetGuardRole(role);
                    actor.name = $"逃兵_{d.Id}";
                    dv = new DeserterVisual { Actor = actor };
                    deserterVisuals[d.Id] = dv;
                }

                var loc = regiments.TryGetValue(d.SourceUnitId, out var source)
                    ? FormationLocation(source.Unit, d.X, d.Z) : OffsetMetres(d.X, d.Z);
                if (!TownDemoView.Place(dv.Actor.transform, nav, loc, scale)) continue;
                var north = dv.Actor.transform.forward;
                float yaw = FieldBearing(d.FacingX, d.FacingZ, d.Z);
                float weave = Mathf.Sin(Sim.Elapsed * 9.2f + d.Id * 2.13f) * 11f;
                // Keep X/Z rotation strictly zero so HanPixel shader footing keeps sprinting deserters crisp & upright!
                dv.Actor.transform.rotation *= Quaternion.Euler(0f, yaw + weave, 0f);
                dv.Actor.SetMotion(running && !Paused ? 1.85f : 0f, false);

                var upVec = PlanetCoordinateSystem.SurfaceNormal(loc);
                Vector3 radial = new Vector3((float)upVec.X, (float)upVec.Y, (float)upVec.Z);
                dv.Actor.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
                shadows?.DrawResident(ref dv.Shadow, dv.Actor, radial);
            }

            staleDeserterIds.Clear();
            foreach (var kv in deserterVisuals)
                if (!activeDeserterIds.Contains(kv.Key)) staleDeserterIds.Add(kv.Key);
            for (int i = 0; i < staleDeserterIds.Count; i++)
            {
                int id = staleDeserterIds[i];
                if (deserterVisuals.TryGetValue(id, out var dv))
                {
                    if (dv.Actor) UnityEngine.Object.Destroy(dv.Actor.gameObject);
                    deserterVisuals.Remove(id);
                }
            }
        }

        void DrawProjectiles(FlatScrollNavigator nav)
        {
            int projUsed = 0, smokeUsed = 0, dustUsed = 0;
            for (int i = 0; i < Sim.Projectiles.Count; i++)
            {
                var p = Sim.Projectiles[i];
                if (!p.Impacted)
                {
                    float t = Mathf.Clamp01(p.Progress);
                    float px = Mathf.Lerp(p.StartX, p.TargetX, t);
                    float pz = Mathf.Lerp(p.StartZ, p.TargetZ, t);
                    float arcY = 4f * t * (1f - t) * p.ArcHeight + 0.9f;
                    var loc = OffsetMetres(px, pz);
                    if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;

                    // Draw enhanced gunpowder & classic projectiles
                    if (p.Kind == RtsProjectileKind.Arrow)
                    {
                        const int spread = 5;
                        for (int k = 0; k < spread; k++)
                        {
                            var go = TakePooled(projectilePool, projUsed++, arrowMesh, "弹道弹丸", glintMat);
                            float lat = (k - (spread - 1) * 0.5f) * 0.42f;
                            float lag = ((k * 37) % 5) * 0.012f;
                            Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                            float yaw = FieldBearing(dir2.x, dir2.y, pz);
                            float tk = Mathf.Clamp01(t - lag);
                            float pitch = Mathf.Lerp(-28f, 28f, tk);
                            float arcK = 4f * tk * (1f - tk) * p.ArcHeight + 0.9f + ((k & 1) == 0 ? 0.12f : -0.08f);
                            Vector3 up = rot * Vector3.up;
                            Vector3 side = rot * Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward;
                            Vector3 back = rot * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                            go.transform.position = ground + up * (arcK * scale) + side * (lat * scale) - back * (lag * 18f * scale);
                            go.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
                            go.transform.localScale = Vector3.one * (scale * 1.15f);
                            go.SetActive(true);
                        }
                    }
            else if (p.Kind is RtsProjectileKind.MusketBall or RtsProjectileKind.HandgonneShot or RtsProjectileKind.PistolShot)
            {
                int spread = Mathf.Clamp(p.PelletCount, 4, 10);
                Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                float yaw = Mathf.Atan2(dir2.x, dir2.y) * Mathf.Rad2Deg;
                Vector3 up = rot * Vector3.up;
                Vector3 side = rot * Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward;
                Vector3 back = rot * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float fanWidth = p.Kind == RtsProjectileKind.PistolShot ? 2.4f : 4.6f;
                for (int k = 0; k < spread; k++)
                {
                    var go = TakePooled(projectilePool, projUsed++, musketTracerMesh, "火枪弹道", glintMat);
                    float uFrac = spread <= 1 ? 0f : (k / (float)(spread - 1) - 0.5f);
                    float lat = uFrac * fanWidth + (((k * 29 + p.Id) % 5) - 2) * 0.14f;
                    float lag = ((k * 17 + p.Id) % 6) * 0.032f;
                    float hJitter = 0.92f + (((k * 13) % 5) - 2) * 0.12f;
                    go.transform.position = ground + up * (hJitter * scale) + side * (lat * scale) - back * (lag * 9f * scale);
                    go.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f);
                    go.transform.localScale = Vector3.one * (scale * (p.Kind == RtsProjectileKind.HandgonneShot ? 1.45f : 1.15f));
                    go.SetActive(true);
                }
            }
            else if (p.Kind == RtsProjectileKind.CanisterShot)
            {
                // Devastating close-range expanding Canister / Grapeshot cone (霰弹铁砂暴雨)!
                int spread = Mathf.Clamp(p.PelletCount, 8, 12);
                Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                float yaw = Mathf.Atan2(dir2.x, dir2.y) * Mathf.Rad2Deg;
                Vector3 up = rot * Vector3.up;
                Vector3 side = rot * Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward;
                Vector3 back = rot * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float coneSpan = Mathf.Lerp(0.45f, 4.8f, t);
                for (int k = 0; k < spread; k++)
                {
                    var go = TakePooled(projectilePool, projUsed++, canisterPelletMesh, "霰弹弹丸", glintMat);
                    float uFrac = spread <= 1 ? 0f : (k / (float)(spread - 1) - 0.5f);
                    float lat = uFrac * coneSpan;
                    float lag = ((k * 19 + p.Id) % 5) * 0.045f;
                    float hPellet = Mathf.Lerp(0.78f, 0.45f + ((k % 3) * 0.42f), t);
                    go.transform.position = ground + up * (hPellet * scale) + side * (lat * scale) - back * (lag * 6.5f * scale);
                    go.transform.rotation = rot * Quaternion.Euler(0f, yaw + uFrac * 18f, 0f);
                    go.transform.localScale = Vector3.one * (scale * 1.25f);
                    go.SetActive(true);
                }
            }
            else if (p.Kind == RtsProjectileKind.ExplosiveShell)
            {
                // High-arcing Mortar Bomb with bright burning fuse spark trail!
                var go = TakePooled(projectilePool, projUsed++, explosiveShellMesh, "开花榴弹", glintMat);
                Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                float yaw = Mathf.Atan2(dir2.x, dir2.y) * Mathf.Rad2Deg;
                float pitch = Mathf.Lerp(-52f, 52f, t);
                go.transform.position = ground + rot * Vector3.up * (arcY * scale);
                go.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
                go.transform.localScale = Vector3.one * (scale * Mathf.Max(1.25f, p.VisualScale));
                go.SetActive(true);
            }
            else
            {
                // Cannonball (including Bouncing Roundshot!)
                var go = TakePooled(projectilePool, projUsed++, cannonballMesh, "实心炮弹", glintMat);
                Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                float yaw = Mathf.Atan2(dir2.x, dir2.y) * Mathf.Rad2Deg;
                float pitch = Mathf.Lerp(-22f, 22f, t);
                go.transform.position = ground + rot * Vector3.up * ((p.BounceIndex > 0 ? arcY - 0.52f : arcY) * scale);
                go.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
                go.transform.localScale = Vector3.one * (scale * Mathf.Max(1.35f, p.VisualScale * 1.15f));
                go.SetActive(true);
            }
                }
                else if ((p.Kind == RtsProjectileKind.Cannonball || p.Kind == RtsProjectileKind.ExplosiveShell) && p.ImpactAge < 1.10f)
                {
                    var loc = OffsetMetres(p.TargetX, p.TargetZ);
                    if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;
                    // Layered impact: fiery blast ring (Explosive Shell) + low wide earth-spray dust + rising smoke
                    if (p.Kind == RtsProjectileKind.ExplosiveShell && p.ImpactAge < 0.42f)
                    {
                        float bu = Mathf.Clamp01(p.ImpactAge / 0.42f);
                        var blast = TakePooled(projectilePool, projUsed++, explosionRingMesh, "榴弹爆环", glintMat);
                        blast.transform.position = ground + rot * Vector3.up * (0.14f * scale);
                        blast.transform.rotation = rot * Quaternion.Euler(0f, p.Id * 43f + bu * 65f, 0f);
                        float bs = Mathf.Lerp(0.7f, 3.6f, Mathf.Pow(bu, 0.55f)) * (1f - bu * 0.25f);
                        blast.transform.localScale = new Vector3(bs, Mathf.Lerp(1.6f, 0.45f, bu), bs) * scale;
                        blast.SetActive(true);
                    }
                    float u = Mathf.Clamp01(p.ImpactAge / 1.10f);
                    var puff = TakePooled(smokePool, smokeUsed++, smokeMesh, "炮击烟尘", smokeMat);
                    puff.transform.position = ground + rot * Vector3.up * ((0.35f + (p.Kind == RtsProjectileKind.ExplosiveShell ? 2.4f : 1.65f) * u) * scale);
                    puff.transform.rotation = rot * Quaternion.Euler(0f, p.Id * 37f + u * 40f, 0f);
                    float sz = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.15f))), 0.7f) * (p.Kind == RtsProjectileKind.ExplosiveShell ? 1.95f : 1.25f);
                    puff.transform.localScale = new Vector3(1f, 0.9f + u * 0.35f, 1f) * (scale * Mathf.Max(0.12f, sz));
                    puff.SetActive(true);

                    var spray = TakePooled(dustPool, dustUsed++, dustMesh, "炮击扬土", smokeMat);
                    float su = Mathf.Clamp01(p.ImpactAge / 0.70f);
                    spray.SetActive(su < 1f);
                    if (su < 1f)
                    {
                        spray.transform.position = ground + rot * Vector3.up * (0.10f * scale);
                        spray.transform.rotation = rot * Quaternion.Euler(0f, p.Id * 71f, 0f);
                        float ss = Mathf.Sin(Mathf.PI * su) * (p.Kind == RtsProjectileKind.ExplosiveShell ? 2.2f : 1.6f);
                        spray.transform.localScale = new Vector3(1.35f, 0.55f, 1.35f) * (scale * Mathf.Max(0.1f, ss));
                    }
                }
            }

            // Kicked-up battlefield dust trailing behind charging / flanking / pursuing cavalry, routing columns, and fresh shock impacts!
            float clock = Sim.Elapsed;
            for (int i = 0; i < Sim.Units.Count; i++)
            {
                var u = Sim.Units[i];
                if (!u.IsAlive) continue;

                // Fresh cavalry shock-charge / shellshock impact radial earth burst!
                if (u.RecentShockAge >= 0f && u.RecentShockAge < 0.72f)
                {
                    float su = Mathf.Clamp01(u.RecentShockAge / 0.72f);
                    float ss = Mathf.Sin(Mathf.PI * su) * 1.15f;
                    for (int k = 0; k < 4; k++)
                    {
                        float ang = k * Mathf.PI * 0.5f + u.UnitId * 0.7f;
                        float rad = 0.55f + su * 1.85f;
                        if (!nav.TryTownSurface(OffsetMetres(u.X + Mathf.Cos(ang) * rad, u.Z + Mathf.Sin(ang) * rad), out var ground, out var rot)) continue;
                        var burst = TakePooled(dustPool, dustUsed++, dustMesh, "冲阵扬尘", smokeMat);
                        burst.transform.position = ground + rot * Vector3.up * ((0.18f + su * 0.62f) * scale);
                        burst.transform.rotation = rot * Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f);
                        burst.transform.localScale = Vector3.one * (scale * Mathf.Max(0.10f, ss));
                        burst.SetActive(true);
                    }
                }

                bool gallop = u.Arm == RtsArmType.Cavalry && (u.Action is RtsUnitAction.Charging or RtsUnitAction.Flanking or RtsUnitAction.Pursuing or RtsUnitAction.Marching or RtsUnitAction.Routing);
                bool rout = u.Action == RtsUnitAction.Routing;
                if (!gallop && !rout) continue;
                Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
                if (fwd.sqrMagnitude < 1e-4f) continue;
                fwd.Normalize();
                Vector2 right = new Vector2(-fwd.y, fwd.x);
                for (int k = 0; k < 3; k++)
                {
                    float phase = Mathf.Repeat(clock * 1.25f + k * 0.333f + u.UnitId * 0.17f, 1f);
                    float lateral = (k - 1) * 1.1f;
                    float trail = 1.2f + phase * 2.6f;
                    Vector2 at = new Vector2(u.X, u.Z) - fwd * trail + right * lateral;
                    if (!nav.TryTownSurface(OffsetMetres(at.x, at.y), out var ground, out var rot)) continue;
                    var d = TakePooled(dustPool, dustUsed++, dustMesh, "骑兵扬尘", smokeMat);
                    d.transform.position = ground + rot * Vector3.up * ((0.15f + phase * 0.55f) * scale);
                    d.transform.rotation = rot * Quaternion.Euler(0f, u.UnitId * 53f + k * 120f, 0f);
                    float ds = Mathf.Sin(Mathf.PI * phase) * (gallop ? 1.05f : 0.78f);
                    d.transform.localScale = Vector3.one * (scale * Mathf.Max(0.08f, ds));
                    d.SetActive(true);
                }
            }

            // Light running foot-dust puffs trailing behind sprinting Deserters (逃兵扬尘)
            for (int i = 0; i < Sim.Deserters.Count; i++)
            {
                var des = Sim.Deserters[i];
                if (des.Escaped) continue;
                float phase = Mathf.Repeat(clock * 1.8f + des.Id * 0.41f, 1f);
                float bx = des.X - des.FacingX * (0.45f + phase * 1.15f);
                float bz = des.Z - des.FacingZ * (0.45f + phase * 1.15f);
                if (!nav.TryTownSurface(OffsetMetres(bx, bz), out var ground, out var rot)) continue;
                var dd = TakePooled(dustPool, dustUsed++, dustMesh, "逃兵扬尘", smokeMat);
                dd.transform.position = ground + rot * Vector3.up * ((0.10f + phase * 0.32f) * scale);
                dd.transform.rotation = rot * Quaternion.Euler(0f, des.Id * 67f, 0f);
                float ds = Mathf.Sin(Mathf.PI * phase) * 0.48f;
                dd.transform.localScale = Vector3.one * (scale * Mathf.Max(0.06f, ds));
                dd.SetActive(true);
            }

            for (int i = projUsed; i < projectilePool.Count; i++) projectilePool[i].SetActive(false);
            for (int i = smokeUsed; i < smokePool.Count; i++) smokePool[i].SetActive(false);
            for (int i = dustUsed; i < dustPool.Count; i++) dustPool[i].SetActive(false);
        }

        GameObject TakePooled(List<GameObject> pool, int index, Mesh mesh, string label, Material mat)
        {
            while (pool.Count <= index)
            {
                var go = new GameObject(label) { layer = root.gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                pool.Add(go);
            }
            var item = pool[index];
            var mf = item.GetComponent<MeshFilter>();
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;
            var mr = item.GetComponent<MeshRenderer>();
            if (mr.sharedMaterial != mat) mr.sharedMaterial = mat;
            return item;
        }

        int FindRegimentAtScreen(Camera camera, Vector2 screen, float maxPixelRadius)
        {
            if (!camera) return -1;
            float best = maxPixelRadius;
            int found = -1;
            foreach (var pair in regiments)
            {
                var rv = pair.Value;
                if (!TryGetRegimentPosition(rv.Unit.UnitId, out Vector3 centerWorld)) continue;
                Vector3 scr = camera.WorldToScreenPoint(centerWorld);
                if (scr.z <= 0f) continue;
                float d = Vector2.Distance(screen, new Vector2(scr.x, scr.y));
                if (d < best) { best = d; found = rv.Unit.UnitId; }
            }
            return found;
        }

        internal bool TryGetRegimentPosition(int id, out Vector3 point)
        {
            point = default;
            if (!regiments.TryGetValue(id,out var rv) || !rv.Unit.IsAlive || !rv.BannerGo.activeInHierarchy) return false;
            var vehicle = rv.UsesVehicles && rv.Vehicles?.Length > 0 ? rv.Vehicles[0] : null;
            var soldier = rv.Soldiers?.Length > 0 ? rv.Soldiers[0] : null;
            point = vehicle && vehicle.activeInHierarchy ? vehicle.transform.position :
                soldier && soldier.gameObject.activeInHierarchy ? soldier.transform.position : rv.BannerGo.transform.position;
            return true;
        }

        public bool HitRegiment(Camera camera, Vector2 screen)
        {
            int found = FindRegimentAtScreen(camera, screen, 56f);
            if (found >= 0) { SelectedUnitId = found; return true; }
            SelectedUnitId = -1; // Clicking empty battlefield clears bottom RTS selection cleanly
            return false;
        }

        static Vector2 FormationSlotOffset(RtsArmType arm, int idx, int total)
        {
            switch (arm)
            {
                case RtsArmType.Cavalry:
                    if (idx == 0) return new Vector2(0f, 0.75f);
                    return new Vector2(idx == 1 ? -1.05f : 1.05f, -0.55f);
                case RtsArmType.Artillery:
                    return idx == 0 ? Vector2.zero : new Vector2(1.15f, -0.55f);
                case RtsArmType.Archer:
                {
                    float x = (idx - (total - 1) * 0.5f) * 0.92f;
                    return new Vector2(x, -0.25f * (idx % 2));
                }
                default:
                {
                    int row = idx < 3 ? 0 : 1;
                    int colCount = row == 0 ? Math.Min(3, total) : Math.Max(1, total - 3);
                    int col = row == 0 ? idx : idx - 3;
                    return new Vector2((col - (colCount - 1) * 0.5f) * 0.88f, row == 0 ? 0.42f : -0.46f);
                }
            }
        }

        static Mesh BuildRegimentBannerMesh(uint rgb, bool side0)
        {
            byte tr = (byte)((rgb >> 16) & 0xff), tg = (byte)((rgb >> 8) & 0xff), tb = (byte)(rgb & 0xff);
            Color32 team = new Color32(tr, tg, tb, 255);
            Color32 teamHi = new Color32((byte)Mathf.Min(255, tr + 30), (byte)Mathf.Min(255, tg + 26), (byte)Mathf.Min(255, tb + 22), 255);
            Color32 teamDark = new Color32((byte)(tr * 0.58f), (byte)(tg * 0.58f), (byte)(tb * 0.58f), 255);
            Color32 gold = new Color32(238, 198, 98, 255);
            Color32 goldDark = new Color32(166, 126, 52, 255);
            Color32 pole = new Color32(86, 60, 40, 255);
            Color32 tassel = new Color32(204, 48, 38, 255);

            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();
            void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(ca); cols.Add(cb); cols.Add(cc); cols.Add(cd);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            void T(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                cols.Add(ca); cols.Add(cb); cols.Add(cc);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            float s = side0 ? 1f : -1f;
            // Solid crossed-plane timber warpole + bronze butt cap + gilded finial spearhead + crimson tassel
            Q(new Vector3(-0.04f, 0f, 0f), new Vector3(0.04f, 0f, 0f), new Vector3(0.032f, 2.92f, 0f), new Vector3(-0.032f, 2.92f, 0f), pole, pole, pole, pole);
            Q(new Vector3(0f, 0f, -0.04f), new Vector3(0f, 0f, 0.04f), new Vector3(0f, 2.92f, 0.032f), new Vector3(0f, 2.92f, -0.032f), pole, pole, pole, pole);
            Q(new Vector3(-0.08f, 2.86f, 0f), new Vector3(0.08f, 2.86f, 0f), new Vector3(0.08f, 2.94f, 0f), new Vector3(-0.08f, 2.94f, 0f), goldDark, gold, gold, goldDark);
            T(new Vector3(-0.075f, 2.94f, 0f), new Vector3(0.075f, 2.94f, 0f), new Vector3(0f, 3.26f, 0f), gold, goldDark, new Color32(255, 246, 204, 255));
            T(new Vector3(-0.09f, 2.66f, 0.01f), new Vector3(0.09f, 2.66f, 0.01f), new Vector3(0f, 2.88f, 0.01f), tassel, tassel, gold);

            // Multi-segment billowing swallowtail battle standard (燕尾战旗) with gold trim & diamond crest
            const int segs = 4;
            float flagLen = 1.32f;
            float yTop = 2.82f, yBot = 1.82f;
            for (int i = 0; i < segs; i++)
            {
                float u0 = i / (float)segs;
                float u1 = (i + 1) / (float)segs;
                float x0 = s * (0.03f + u0 * flagLen);
                float x1 = s * (0.03f + u1 * flagLen);
                float z0 = Mathf.Sin(u0 * Mathf.PI * 1.75f) * 0.11f;
                float z1 = Mathf.Sin(u1 * Mathf.PI * 1.75f) * 0.11f;
                float d0 = u0 * 0.09f, d1 = u1 * 0.09f;
                Color32 c0 = (i & 1) == 0 ? teamHi : teamDark;
                Color32 c1 = (i & 1) == 0 ? teamDark : teamHi;
                if (i < segs - 1)
                {
                    Q(new Vector3(x0, yBot + d0, z0), new Vector3(x1, yBot + d1, z1),
                        new Vector3(x1, yTop - d1, z1), new Vector3(x0, yTop - d0, z0), c0, c1, c1, c0);
                    Q(new Vector3(x0, yTop - d0 - 0.09f, z0 + 0.01f), new Vector3(x1, yTop - d1 - 0.09f, z1 + 0.01f),
                        new Vector3(x1, yTop - d1, z1 + 0.01f), new Vector3(x0, yTop - d0, z0 + 0.01f), gold, goldDark, goldDark, gold);
                    Q(new Vector3(x0, yBot + d0, z0 + 0.01f), new Vector3(x1, yBot + d1, z1 + 0.01f),
                        new Vector3(x1, yBot + d1 + 0.08f, z1 + 0.01f), new Vector3(x0, yBot + d0 + 0.08f, z0 + 0.01f), goldDark, gold, gold, goldDark);
                }
                else
                {
                    float yMid = (yTop + yBot) * 0.5f;
                    Vector3 notch = new Vector3(Mathf.Lerp(x0, x1, 0.32f), yMid, Mathf.Lerp(z0, z1, 0.32f));
                    T(new Vector3(x0, yMid, z0), notch, new Vector3(x0, yTop - d0, z0), c0, c1, c0);
                    T(notch, new Vector3(x1, yTop - d1 + 0.05f, z1), new Vector3(x0, yTop - d0, z0), c1, gold, c0);
                    T(new Vector3(x0, yBot + d0, z0), notch, new Vector3(x0, yMid, z0), c0, c1, c0);
                    T(new Vector3(x0, yBot + d0, z0), new Vector3(x1, yBot + d1 - 0.05f, z1), notch, c0, gold, c1);
                }
            }
            // Central gilded battle emblem on both faces
            float emX = s * 0.52f, emY = 2.34f, emZ = 0.095f;
            for (int side = -1; side <= 1; side += 2)
            {
                float ez = emZ + side * 0.026f;
                T(new Vector3(emX, emY + 0.24f, ez), new Vector3(emX + 0.20f, emY, ez), new Vector3(emX, emY - 0.24f, ez), gold, goldDark, gold);
                T(new Vector3(emX, emY + 0.24f, ez), new Vector3(emX, emY - 0.24f, ez), new Vector3(emX - 0.20f, emY, ez), gold, gold, goldDark);
            }

            var m = new Mesh { name = "RegimentBanner" };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildRoutBannerMesh()
        {
            // Frayed pale off-white/ash-grey panic rout pennant (溃逃白旗) on a splintered timber pole
            Color32 clothHi = new Color32(236, 232, 224, 255);
            Color32 clothShade = new Color32(182, 176, 166, 255);
            Color32 pole = new Color32(84, 62, 44, 255);
            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();
            void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(ca); cols.Add(cb); cols.Add(cc); cols.Add(cd);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            void T(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                cols.Add(ca); cols.Add(cb); cols.Add(cc);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }
            Q(new Vector3(-0.04f, 0f, 0f), new Vector3(0.04f, 0f, 0f), new Vector3(0.03f, 3.05f, 0f), new Vector3(-0.03f, 3.05f, 0f), pole, pole, pole, pole);
            Q(new Vector3(0f, 0f, -0.04f), new Vector3(0f, 0f, 0.04f), new Vector3(0f, 3.05f, 0.03f), new Vector3(0f, 3.05f, -0.03f), pole, pole, pole, pole);
            // High-visibility drooping tattered white rout pennant (溃逃白旗)
            Q(new Vector3(0.03f, 2.04f, 0f), new Vector3(0.84f, 1.84f, 0.11f), new Vector3(0.84f, 2.82f, 0.11f), new Vector3(0.03f, 2.98f, 0f), clothShade, clothHi, clothHi, clothShade);
            T(new Vector3(0.84f, 2.40f, 0.11f), new Vector3(1.42f, 2.60f, -0.05f), new Vector3(0.84f, 2.82f, 0.11f), clothHi, clothShade, clothHi);
            T(new Vector3(0.84f, 1.84f, 0.11f), new Vector3(1.34f, 1.66f, 0.03f), new Vector3(0.84f, 2.30f, 0.11f), clothShade, clothHi, clothShade);

            var m = new Mesh { name = "RoutBanner" };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildArrowMesh()
        {
            // 3D Cruciform War Arrow (crossed horizontal + vertical planes for shaft, feathered fletching, steel broadhead & subtle wind trail!)
            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();
            void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(ca); cols.Add(cb); cols.Add(cc); cols.Add(cd);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            void T(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                cols.Add(ca); cols.Add(cb); cols.Add(cc);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            Color32 wood = new Color32(216, 178, 108, 255);
            Color32 fletch = new Color32(252, 244, 224, 255);
            Color32 fletchRed = new Color32(218, 86, 62, 255);
            Color32 tip = new Color32(236, 240, 248, 255);
            Color32 tipEdge = new Color32(168, 176, 190, 255);
            Color32 trail = new Color32(246, 226, 168, 255);

            // Crossed shaft (horizontal + vertical)
            Q(new Vector3(-0.025f, 0f, -0.48f), new Vector3(0.025f, 0f, -0.48f), new Vector3(0.022f, 0f, 0.44f), new Vector3(-0.022f, 0f, 0.44f), wood, wood, wood, wood);
            Q(new Vector3(0f, -0.025f, -0.48f), new Vector3(0f, 0.025f, -0.48f), new Vector3(0f, 0.022f, 0.44f), new Vector3(0f, -0.022f, 0.44f), wood, wood, wood, wood);
            // Crossed feathered fletching
            T(new Vector3(-0.11f, 0f, -0.50f), new Vector3(0.11f, 0f, -0.50f), new Vector3(0f, 0f, -0.18f), fletch, fletch, fletchRed);
            T(new Vector3(0f, -0.11f, -0.50f), new Vector3(0f, 0.11f, -0.50f), new Vector3(0f, 0f, -0.18f), fletch, fletch, fletchRed);
            // Crossed steel broadhead
            T(new Vector3(-0.075f, 0f, 0.36f), new Vector3(0.075f, 0f, 0.36f), new Vector3(0f, 0f, 0.64f), tipEdge, tipEdge, tip);
            T(new Vector3(0f, -0.075f, 0.36f), new Vector3(0f, 0.075f, 0.36f), new Vector3(0f, 0f, 0.64f), tipEdge, tipEdge, tip);
            // Tapered golden motion-streak behind nock so volleys arc dramatically across the battlefield
            T(new Vector3(-0.032f, 0f, -0.50f), new Vector3(0.032f, 0f, -0.50f), new Vector3(0f, 0f, -1.08f), trail, trail, wood);

            var m = new Mesh { name = "RtsArrowVolley" };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Writes all live 3D RTS casualties, deserters, morale & victory state seamlessly back into the
        /// underlying CK3 numerical battle simulation and map CorpsData when the player zooms out!
        /// </summary>
        public void SyncBackToCk3AndCorps()
        {
            if (Encounter?.Ck3Sim != null)
            {
                Encounter.Ck3Sim.ImportFromRtsSim(Sim);
                TownArmyMapLayer.SyncCk3ToEncounterAndCorps(Encounter);
            }
            else if (Encounter != null)
            {
                Sim.Summary(out int aAlive, out int dAlive, out _, out _, out float aMor, out float dMor);
                Encounter.AttackerTotal = aAlive;
                Encounter.DefenderTotal = dAlive;
                if (Encounter.AttackerCorps != null) { Encounter.AttackerCorps.strength = aAlive; Encounter.AttackerCorps.org = aMor; }
                if (Encounter.DefenderCorps != null) { Encounter.DefenderCorps.strength = dAlive; Encounter.DefenderCorps.org = dMor; }
            }
        }

        public void Dispose()
        {
            impacts?.Dispose();
            unitModels.Dispose();
            foreach (var rv in regiments.Values) if (rv.BannerMesh) UnityEngine.Object.Destroy(rv.BannerMesh);
            regiments.Clear();
            deserterVisuals.Clear();
            if (routBannerMesh) UnityEngine.Object.Destroy(routBannerMesh);
            if (arrowMesh) UnityEngine.Object.Destroy(arrowMesh);
            if (cannonballMesh) UnityEngine.Object.Destroy(cannonballMesh);
            if (smokeMesh) UnityEngine.Object.Destroy(smokeMesh);
            if (dustMesh) UnityEngine.Object.Destroy(dustMesh);
            if (groundMesh) UnityEngine.Object.Destroy(groundMesh);
            DisposeGunpowderAssets();
            if (groundMat && groundMat != glintMat) UnityEngine.Object.Destroy(groundMat);
            if (gunpowderSmokeMat && gunpowderSmokeMat != smokeMat && gunpowderSmokeMat != glintMat) UnityEngine.Object.Destroy(gunpowderSmokeMat);
            ocean?.Dispose();
            if (smokeMat && smokeMat != glintMat) UnityEngine.Object.Destroy(smokeMat);
            if (flashMesh) UnityEngine.Object.Destroy(flashMesh);
            if (ringMesh) UnityEngine.Object.Destroy(ringMesh);
            if (glintMat) UnityEngine.Object.Destroy(glintMat);
            if (root) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); }
        }
    }
}
