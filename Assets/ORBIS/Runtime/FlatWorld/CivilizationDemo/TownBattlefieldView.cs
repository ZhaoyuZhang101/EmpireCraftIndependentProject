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
    internal sealed class TownBattlefieldView : IDisposable
    {
        sealed class RegimentVisual
        {
            public RtsUnit Unit;
            public HanTownVillager[] Soldiers;
            public TownBuildingShadows.Caster[] Shadows;
            public GameObject BannerGo;
            public Mesh BannerMesh;
            public GameObject FlashGo;
            public float NextImpactAt;
        }

        readonly Transform root;
        readonly PlanetLocation center;
        readonly float scale; // radians per settlement metre (matches city detail scale!)
        readonly Material glintMat;
        readonly Mesh arrowMesh, cannonballMesh, smokeMesh, flashMesh, ringMesh;
        readonly Dictionary<int, RegimentVisual> regiments = new Dictionary<int, RegimentVisual>();
        readonly List<GameObject> projectilePool = new List<GameObject>();
        readonly List<GameObject> smokePool = new List<GameObject>();
        readonly GameObject selectionRing;
        readonly TownHanImpactView impacts;

        public readonly RtsFieldBattleSim Sim;
        public readonly TownArmyMapLayer.FieldBattleEncounter Encounter;
        public int SelectedUnitId { get; set; } = -1;
        public int HoveredUnitId { get; private set; } = -1;
        public int ForcedHoverUnitId { get; set; } = -1;
        public bool Paused { get; set; }
        public PlanetLocation Center => center;

        public TownBattlefieldView(Transform parent, TownArmyMapLayer.FieldBattleEncounter encounter, float metresScale)
        {
            Encounter = encounter ?? throw new ArgumentNullException(nameof(encounter));
            center = encounter.Location;
            scale = metresScale;
            root = TownDemoView.Child(parent, $"实时野战战场_{encounter.AttackerRealm.Name}_vs_{encounter.DefenderRealm.Name}");

            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint");
            if (!shader) shader = Shader.Find("Sprites/Default");
            glintMat = new Material(shader) { hideFlags = HideFlags.DontSave };

            arrowMesh = BuildArrowMesh();
            cannonballMesh = TownArchitecture.VolleyShot();
            smokeMesh = TownArchitecture.VolleySmoke();
            flashMesh = TownArchitecture.VolleyFlash();
            ringMesh = TownDemoView.BuildSelectionRingMesh(new Color32(246, 208, 92, 255));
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
            Sim = new RtsFieldBattleSim(
                encounter.AttackerRealm.Name, aFam, aRgb, encounter.AttackerTotal, encounter.AttackerCorps?.id ?? -1, encounter.AttackerRealm.Id,
                encounter.DefenderRealm.Name, dFam, dRgb, encounter.DefenderTotal, encounter.DefenderCorps?.id ?? -1, encounter.DefenderRealm.Id);
            SelectedUnitId = -1; // Nothing selected until clicked (hover shows compact HP tooltip!)

            for (int i = 0; i < Sim.Units.Count; i++)
                CreateRegimentVisual(Sim.Units[i]);
        }

        void CreateRegimentVisual(RtsUnit u)
        {
            int count = Mathf.Clamp(RtsFormationSpec.ForRegiment(u.SoldiersMax, u.Arm).ModelCount, 2, 15);
            var soldiers = new HanTownVillager[count];
            var sh = new TownBuildingShadows.Caster[count];
            TownGuardRole role = u.Arm switch
            {
                RtsArmType.Archer => TownGuardRole.Archer,
                RtsArmType.Cavalry => TownGuardRole.Cavalry,
                RtsArmType.Artillery => TownGuardRole.Artillery,
                _ => TownGuardRole.Infantry
            };
            for (int i = 0; i < count; i++)
            {
                soldiers[i] = HanTownVillager.Create(root, 400 + u.UnitId * 10 + i, u.CultureFamily, u.UnitId * 97 + i * 17);
                // For artillery battery: slot 0 is cannon + gunner, slot 1 is escort loader!
                soldiers[i].SetGuardRole(u.Arm == RtsArmType.Artillery && i > 0 ? TownGuardRole.Infantry : role);
                soldiers[i].name = $"{u.Name}_{i + 1}";
            }

            var bMesh = BuildRegimentBannerMesh(u.TeamRgb, u.Side == 0);
            var bGo = new GameObject($"{u.Name}_军旗") { layer = root.gameObject.layer };
            bGo.transform.SetParent(root, false);
            bGo.AddComponent<MeshFilter>().sharedMesh = bMesh;
            var br = bGo.AddComponent<MeshRenderer>();
            br.sharedMaterial = glintMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;

            GameObject flashGo = null;
            if (u.Arm == RtsArmType.Artillery)
            {
                flashGo = new GameObject($"{u.Name}_炮口焰") { layer = root.gameObject.layer };
                flashGo.transform.SetParent(root, false);
                flashGo.AddComponent<MeshFilter>().sharedMesh = flashMesh;
                var fr = flashGo.AddComponent<MeshRenderer>();
                fr.sharedMaterial = glintMat;
                fr.shadowCastingMode = ShadowCastingMode.Off;
                fr.receiveShadows = false;
                flashGo.SetActive(false);
            }

            regiments[u.UnitId] = new RegimentVisual
            {
                Unit = u,
                Soldiers = soldiers,
                Shadows = sh,
                BannerGo = bGo,
                BannerMesh = bMesh,
                FlashGo = flashGo
            };
        }

        PlanetLocation OffsetMetres(float eastMetres, float northMetres)
        {
            double cosLat = Math.Max(0.25, Math.Cos(center.Latitude));
            return new PlanetLocation(
                center.Longitude + (eastMetres * scale) / cosLat,
                Math.Max(-1.48, Math.Min(1.48, center.Latitude + northMetres * scale)));
        }

        public void TickAndDraw(float dt, bool running, FlatScrollNavigator nav, Camera camera, TownBuildingShadows shadows, TownDemoHud hud)
        {
            if (running && !Paused) Sim.Tick(Mathf.Min(0.08f, dt));
            impacts.Tick(camera, running && !Paused ? dt : 0f);

            // 1. Place & animate every Total War regiment formation on the live 3D planet terrain!
            for (int i = 0; i < Sim.Units.Count; i++)
            {
                var u = Sim.Units[i];
                if (!regiments.TryGetValue(u.UnitId, out var rv)) continue;
                rv.NextImpactAt = Mathf.Max(0f, rv.NextImpactAt - dt);

                if (!u.IsAlive)
                {
                    for (int s = 0; s < rv.Soldiers.Length; s++) rv.Soldiers[s].gameObject.SetActive(false);
                    rv.BannerGo.SetActive(false);
                    if (rv.FlashGo) rv.FlashGo.SetActive(false);
                    continue;
                }

                Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
                if (fwd.sqrMagnitude < 1e-4f) fwd = u.Side == 0 ? Vector2.right : Vector2.left;
                fwd.Normalize();
                Vector2 right = new Vector2(-fwd.y, fwd.x);
                float yaw = Mathf.Atan2(fwd.x, fwd.y) * Mathf.Rad2Deg;

                // Dynamically shrink/reshape normal-human-scale phalanx based on live surviving troop count!
                var spec = RtsFormationSpec.ForRegiment(u.SoldiersAlive, u.Arm);
                int aliveVis = Mathf.Clamp(spec.ModelCount, 1, rv.Soldiers.Length);
                u.VisualModels = aliveVis;
                Sim.Batteries.TryGetValue(u.UnitId, out var bat);

                for (int s = 0; s < rv.Soldiers.Length; s++)
                {
                    var actor = rv.Soldiers[s];
                    if (s >= aliveVis) { actor.gameObject.SetActive(false); continue; }
                    spec.SlotOffset(s, out float lat, out float dep);
                    Vector2 pos = new Vector2(u.X, u.Z) + right * lat + fwd * dep;
                    var loc = OffsetMetres(pos.x, pos.y);
                    if (!TownDemoView.Place(actor.transform, nav, loc, scale)) continue;
                    var north = actor.transform.forward;
                    actor.transform.rotation *= Quaternion.Euler(0f, yaw, 0f);

                    if (u.Arm == RtsArmType.Artillery && s == 0 && bat != null)
                    {
                        float recoil = bat.FlashAge >= 0f && bat.FlashAge < 0.40f
                            ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(bat.FlashAge / 0.36f)) * 0.16f : 0f;
                        actor.transform.position -= actor.transform.forward * (recoil * scale);
                        actor.SetArtilleryCue(bat.CrewAnimationCue());
                        if (rv.FlashGo)
                        {
                            bool showFlash = bat.FlashAge >= 0f && bat.FlashAge < 0.16f;
                            rv.FlashGo.SetActive(showFlash);
                            if (showFlash)
                            {
                                var muzzle = actor.transform.TransformPoint(new Vector3(0.408f, 0.843f, 1.502f));
                                rv.FlashGo.transform.SetPositionAndRotation(muzzle, actor.transform.rotation);
                                rv.FlashGo.transform.localScale = Vector3.one * (scale * 1.15f);
                            }
                        }
                    }
                    else
                    {
                        bool moving = u.Action is RtsUnitAction.Marching or RtsUnitAction.Charging or RtsUnitAction.Routing or RtsUnitAction.SortieFallback;
                        bool combat = u.Action is RtsUnitAction.Melee or RtsUnitAction.Firing or RtsUnitAction.Disrupted;
                        actor.SetMotion(running && !Paused && moving ? 1f : 0f, combat);
                    }

                    var upVec = PlanetCoordinateSystem.SurfaceNormal(loc);
                    Vector3 radial = new Vector3((float)upVec.X, (float)upVec.Y, (float)upVec.Z);
                    actor.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
                    shadows?.DrawResident(ref rv.Shadows[s], actor, radial);
                }

                // Place 3D Heraldic Regiment Standard cleanly behind the phalanx
                float backDist = spec.Rows * spec.DepthSpacing * 0.5f + 0.65f;
                var flagLoc = OffsetMetres(u.X - fwd.x * backDist, u.Z - fwd.y * backDist);
                if (TownDemoView.Place(rv.BannerGo.transform, nav, flagLoc, scale))
                    rv.BannerGo.transform.rotation *= Quaternion.Euler(0f, yaw, 0f);

                // Spark real HanRT clash impacts during Melee engagements!
                if (u.Action == RtsUnitAction.Melee && rv.NextImpactAt <= 0f && camera && rv.Soldiers[0].gameObject.activeInHierarchy)
                {
                    rv.NextImpactAt = 0.55f + (u.UnitId % 3) * 0.14f;
                    var dir = rv.Soldiers[0].transform.forward;
                    impacts.Play(u.Side == 0 ? TownHanImpactKind.Swing : TownHanImpactKind.Hit, rv.Soldiers[0].transform, dir, camera, u.UnitId);
                }
            }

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
                if (scr.z > 0f && camera.pixelRect.Contains(scr))
                {
                    hud.PinHoverHealthTooltip(
                        $"[{RtsUnit.ArmShortGlyph(hu.Arm)}] {hu.Name} · {hSpec.DisplayName}",
                        (int)hu.Hp, (int)hu.MaxHp, hu.HpRatio, hu.MoraleRatio, hu.TeamRgb, scr);
                }
            }

            // 2. Render 3D Selection Ring under selected RTS regiment
            RtsUnit selUnit = null;
            for (int i = 0; i < Sim.Units.Count; i++)
                if (Sim.Units[i].UnitId == SelectedUnitId && Sim.Units[i].IsAlive) { selUnit = Sim.Units[i]; break; }
            if (selUnit != null && TownDemoView.Place(selectionRing.transform, nav, OffsetMetres(selUnit.X, selUnit.Z), scale * 1.95f))
                selectionRing.SetActive(true);
            else
                selectionRing.SetActive(false);

            // 3. Render Flying 3D Arrow Volleys & Cannonballs + Impact Smoke Clouds!
            DrawProjectiles(nav);
        }

        void DrawProjectiles(FlatScrollNavigator nav)
        {
            int projUsed = 0, smokeUsed = 0;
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

                    // Draw 3 arrows per volley or 1 cannonball
                    int spread = p.Kind == RtsProjectileKind.Arrow ? 3 : 1;
                    for (int k = 0; k < spread; k++)
                    {
                        var go = TakePooled(projectilePool, projUsed++, p.Kind == RtsProjectileKind.Arrow ? arrowMesh : cannonballMesh, "弹道弹丸");
                        float lat = (k - (spread - 1) * 0.5f) * 0.55f;
                        Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                        float yaw = Mathf.Atan2(dir2.x, dir2.y) * Mathf.Rad2Deg;
                        float pitch = Mathf.Lerp(-28f, 28f, t);
                        Vector3 up = rot * Vector3.up;
                        Vector3 side = rot * Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward;
                        go.transform.position = ground + up * (arcY * scale) + side * (lat * scale);
                        go.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
                        go.transform.localScale = Vector3.one * (scale * (p.Kind == RtsProjectileKind.Cannonball ? 1.45f : 1.15f));
                        go.SetActive(true);
                    }
                }
                else if (p.Kind == RtsProjectileKind.Cannonball && p.ImpactAge < 0.82f)
                {
                    var loc = OffsetMetres(p.TargetX, p.TargetZ);
                    if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;
                    var puff = TakePooled(smokePool, smokeUsed++, smokeMesh, "炮击烟尘");
                    float u = Mathf.Clamp01(p.ImpactAge / 0.82f);
                    puff.transform.position = ground + rot * Vector3.up * ((0.35f + 1.45f * u) * scale);
                    puff.transform.rotation = rot * Quaternion.Euler(0f, p.Id * 37f, 0f);
                    float sz = Mathf.Sin(Mathf.PI * u) * 1.45f;
                    puff.transform.localScale = Vector3.one * (scale * Mathf.Max(0.15f, sz));
                    puff.SetActive(true);
                }
            }
            for (int i = projUsed; i < projectilePool.Count; i++) projectilePool[i].SetActive(false);
            for (int i = smokeUsed; i < smokePool.Count; i++) smokePool[i].SetActive(false);
        }

        GameObject TakePooled(List<GameObject> pool, int index, Mesh mesh, string label)
        {
            while (pool.Count <= index)
            {
                var go = new GameObject(label) { layer = root.gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = glintMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                pool.Add(go);
            }
            var item = pool[index];
            var mf = item.GetComponent<MeshFilter>();
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;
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
                if (!rv.Unit.IsAlive || !rv.BannerGo.activeInHierarchy) continue;
                Vector3 centerWorld = rv.Soldiers.Length > 0 && rv.Soldiers[0] && rv.Soldiers[0].gameObject.activeInHierarchy
                    ? rv.Soldiers[0].transform.position : rv.BannerGo.transform.position;
                Vector3 scr = camera.WorldToScreenPoint(centerWorld);
                if (scr.z <= 0f) continue;
                float d = Vector2.Distance(screen, new Vector2(scr.x, scr.y));
                if (d < best) { best = d; found = rv.Unit.UnitId; }
            }
            return found;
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
            Color32 team = new Color32((byte)((rgb >> 16) & 0xff), (byte)((rgb >> 8) & 0xff), (byte)(rgb & 0xff), 255);
            Color32 gold = new Color32(232, 192, 96, 255);
            Color32 pole = new Color32(98, 72, 48, 255);
            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();
            void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            float s = side0 ? 1f : -1f;
            Q(new Vector3(-0.04f, 0f, 0f), new Vector3(0.04f, 0f, 0f), new Vector3(0.04f, 2.85f, 0f), new Vector3(-0.04f, 2.85f, 0f), pole);
            Q(new Vector3(-0.09f, 2.82f, 0f), new Vector3(0.09f, 2.82f, 0f), new Vector3(0.04f, 3.05f, 0f), new Vector3(-0.04f, 3.05f, 0f), gold);
            Q(new Vector3(0f, 1.85f, 0f), new Vector3(s * 1.10f, 1.98f, 0f), new Vector3(s * 1.10f, 2.75f, 0f), new Vector3(0f, 2.75f, 0f), team);
            Q(new Vector3(0f, 2.66f, 0.01f), new Vector3(s * 1.10f, 2.66f, 0.01f), new Vector3(s * 1.10f, 2.75f, 0.01f), new Vector3(0f, 2.75f, 0.01f), gold);
            var m = new Mesh { name = "RegimentBanner" };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildArrowMesh()
        {
            var verts = new Vector3[]
            {
                new Vector3(-0.03f, 0f, -0.45f), new Vector3(0.03f, 0f, -0.45f), new Vector3(0.03f, 0f, 0.45f), new Vector3(-0.03f, 0f, 0.45f),
                new Vector3(-0.09f, 0f, -0.45f), new Vector3(0.09f, 0f, -0.45f), new Vector3(0f, 0f, -0.18f),
                new Vector3(-0.07f, 0f, 0.36f), new Vector3(0.07f, 0f, 0.36f), new Vector3(0f, 0f, 0.58f)
            };
            Color32 wood = new Color32(230, 198, 128, 255);
            Color32 fletch = new Color32(252, 246, 232, 255);
            Color32 tip = new Color32(226, 230, 238, 255);
            var cols = new Color32[] { wood, wood, wood, wood, fletch, fletch, fletch, tip, tip, tip };
            var tris = new int[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 7, 9, 8 };
            var m = new Mesh { name = "RtsArrowVolley" };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }

        public void Dispose()
        {
            impacts?.Dispose();
            foreach (var rv in regiments.Values) if (rv.BannerMesh) UnityEngine.Object.Destroy(rv.BannerMesh);
            regiments.Clear();
            if (arrowMesh) UnityEngine.Object.Destroy(arrowMesh);
            if (cannonballMesh) UnityEngine.Object.Destroy(cannonballMesh);
            if (smokeMesh) UnityEngine.Object.Destroy(smokeMesh);
            if (flashMesh) UnityEngine.Object.Destroy(flashMesh);
            if (ringMesh) UnityEngine.Object.Destroy(ringMesh);
            if (glintMat) UnityEngine.Object.Destroy(glintMat);
            if (root) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); }
        }
    }
}
