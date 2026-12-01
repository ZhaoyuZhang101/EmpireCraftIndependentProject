using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// Active Garrison Sortie (主动突围) & RTS Siege Unit Overlay inside close-up 3D walled cities:
    ///   - Coordinates Garrison Sortie Cavalry & Sortie Guard Infantry bursting out through the nearest gate
    ///     to smash besieging artillery batteries and flank assault troops (autonomous AI + player commands!)
    ///   - Renders real-time RTS HP/Morale/Reload bars & ground selection ring for all siege combatants
    /// </summary>
    internal sealed partial class TownDemoView
    {
        RtsSiegeTacticalSim siegeSim;
        Transform sortieRoot;
        readonly Dictionary<int, HanTownVillager[]> sortieActors = new Dictionary<int, HanTownVillager[]>();
        readonly Dictionary<int, TownBuildingShadows.Caster[]> sortieShadows = new Dictionary<int, TownBuildingShadows.Caster[]>();
        GameObject siegeSelectionRing;
        Mesh siegeRingMesh;
        Material siegeGlintMat;
        float sortieImpactCooldown;
        int siegeSelectedUnitId = -1; // Nothing selected until clicked (hover shows compact HP bar tooltip!)
        int siegeHoveredUnitId = -1;
        int siegeForcedHoverUnitId = -1;
        int siegeLastTickFrame = -1;

        internal RtsSiegeTacticalSim SiegeSim => siegeSim;
        internal int SelectedSiegeUnitId { get => siegeSelectedUnitId; set => siegeSelectedUnitId = value; }
        internal int HoveredSiegeUnitId => siegeHoveredUnitId;
        internal int ForcedHoverSiegeUnitId { get => siegeForcedHoverUnitId; set => siegeForcedHoverUnitId = value; }

        internal void TriggerManualSortie()
        {
            EnsureSiegeSim();
            if (siegeSim == null) return;
            siegeSim.OrderSortie();
            int sortieSide = Town.WallContactSide >= 0 ? Town.WallContactSide
                : (volley != null ? volley.Section / TownFortifications.SectionsPerSide : 0);
            EnforceSiegeGateLockdown(Mathf.Clamp(sortieSide, 0, TownFortifications.Sides - 1), siegeSim.SortieActive);
        }

        internal void TriggerManualRecall()
        {
            siegeSim?.OrderRecall();
        }

        void EnsureSiegeSim()
        {
            if (siegeSim != null) return;
            if (!Town.WallContactActive && volley == null) return;
            var layout = Town.FortificationLayout;
            int side = Town.WallContactSide >= 0 ? Town.WallContactSide
                : (volley != null ? volley.Section / TownFortifications.SectionsPerSide : 0);
            side = Mathf.Clamp(side, 0, TownFortifications.Sides - 1);
            var gate = layout.Sections[TownFortifications.GateSection(side)];
            Vector2 outDir = -gate.Inward;
            Vector2 bat = volley != null ? volley.Battery : gate.Center + outDir * 5.2f + gate.Tangent * 1.4f;
            Vector2 wallPt = volley != null ? volley.Target : gate.Center + gate.Tangent * 1.4f;

            string defRealm = Site.Realm ?? "守城军";
            string defFam = Site.Family ?? "Huaxia";
            uint defRgb = TownArmyMapLayer.RealmRgbOf(Site.City?.Realm);

            string atkRealm = "攻城军";
            string atkFam = Town.LastVolleyFamily ?? Town.WallEnemyFamily ?? "Roma";
            uint atkRgb = 0xC94B38u;
            var city = Site.City;
            if (city != null && TownWallDefense.TryGetContact(city, Site.Key, Site.Tile, out var c))
            {
                var enemyRealm = city.World.RealmByKey(c.RealmId);
                if (enemyRealm != null) { atkRealm = enemyRealm.Name; atkRgb = TownArmyMapLayer.RealmRgbOf(enemyRealm); }
            }

            siegeSim = new RtsSiegeTacticalSim(
                atkRealm, atkFam, atkRgb,
                defRealm, defFam, defRgb,
                gate.Center.x, gate.Center.y, outDir.x, outDir.y,
                bat.x, bat.y, wallPt.x, wallPt.y);

            // Seal all 4 city gates under siege blockade; only open the sortie gate briefly when a military sortie launches!
            EnforceSiegeGateLockdown(side, sortiePassing: false);
        }

        void EnforceSiegeGateLockdown(int sortieSide, bool sortiePassing)
        {
            for (int s = 0; s < TownFortifications.Sides; s++)
            {
                if (!Town.GateBuilt(s)) continue;
                bool wantClosed = !(sortiePassing && s == sortieSide);
                if (Town.GateClosed(s) != wantClosed)
                    Town.SetGateClosed(s, wantClosed);
            }
        }

        void TickSiegeSimOnce(float step, bool enemyArtilleryActive)
        {
            if (siegeSim == null || siegeLastTickFrame == Time.frameCount) return;
            siegeLastTickFrame = Time.frameCount;
            siegeSim.Tick(step, enemyArtilleryActive);
        }

        void DrawSiegeSortie(FlatScrollNavigator nav, bool running, TownBuildingShadows shadows, Camera camera)
        {
            if (Town.WallContactActive && !Town.WallDrillActive && siegeSim == null) EnsureSiegeSim();
            if (siegeSim == null) return;
            if (!Town.WallContactActive && volley == null)
            {
                ReleaseSiegeSortie();
                return;
            }
            if (running) TickSiegeSimOnce(Mathf.Min(Time.deltaTime, 0.10f), volley != null);

            // Keep all city gates locked shut under siege, opening ONLY the sortie gate while sortie troops sally out/return!
            int sortieSide = Town.WallContactSide >= 0 ? Town.WallContactSide
                : (volley != null ? volley.Section / TownFortifications.SectionsPerSide : 0);
            sortieSide = Mathf.Clamp(sortieSide, 0, TownFortifications.Sides - 1);
            EnforceSiegeGateLockdown(sortieSide, siegeSim.SortieActive);

            if (!sortieRoot)
            {
                sortieRoot = Child(Root, "城防突围部队");
                var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint");
                if (!shader) shader = Shader.Find("Sprites/Default");
                siegeGlintMat = new Material(shader) { hideFlags = HideFlags.DontSave };
            }

            sortieImpactCooldown = Mathf.Max(0f, sortieImpactCooldown - Time.deltaTime);

            // Render Sortie Cavalry (2 riders) & Sortie Guard Infantry (3 guards) bursting out of the city gate!
            DrawSortieSquad(siegeSim.SortieCavalry, TownGuardRole.Cavalry, 2, nav, running, shadows, camera);
            DrawSortieSquad(siegeSim.SortieInfantry, TownGuardRole.Infantry, 3, nav, running, shadows, camera);

            // Draw crisp 3D ground selection ring under whichever RTS siege unit is currently selected
            DrawSiegeSelectionRing(nav);
        }

        void DrawSortieSquad(RtsUnit unit, TownGuardRole role, int modelCount, FlatScrollNavigator nav, bool running, TownBuildingShadows shadows, Camera camera)
        {
            if (unit == null) return;
            if (!sortieActors.TryGetValue(unit.UnitId, out var actors))
            {
                actors = new HanTownVillager[modelCount];
                var sh = new TownBuildingShadows.Caster[modelCount];
                for (int i = 0; i < modelCount; i++)
                {
                    actors[i] = HanTownVillager.Create(sortieRoot, 200 + unit.UnitId * 8 + i, unit.CultureFamily, Site.Key ^ (9103 + i * 31));
                    actors[i].SetGuardRole(role);
                    actors[i].name = $"{unit.Name}_{i + 1}";
                }
                sortieActors[unit.UnitId] = actors;
                sortieShadows[unit.UnitId] = sh;
            }

            var casterArr = sortieShadows[unit.UnitId];
            bool visible = unit.IsAlive && (unit.Action != RtsUnitAction.Idle || siegeSim.SortieActive);
            Vector2 fwd = new Vector2(unit.FacingX, unit.FacingZ);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector2.down;
            fwd.Normalize();
            Vector2 right = new Vector2(-fwd.y, fwd.x);

            int aliveModels = Mathf.Clamp(Mathf.CeilToInt(modelCount * unit.HpRatio), 0, modelCount);
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                bool showThis = visible && i < aliveModels;
                if (!showThis) { Show(actor.gameObject, false); continue; }

                // Tight wedge/column formation offsets so riders & guards stream cleanly through the gate!
                float lat = (i - (modelCount - 1) * 0.5f) * (role == TownGuardRole.Cavalry ? 0.92f : 0.62f);
                float depth = role == TownGuardRole.Cavalry ? -Mathf.Abs(lat) * 0.45f : -((i % 2) * 0.45f);
                Vector2 chart = new Vector2(unit.X, unit.Z) + right * lat + fwd * depth;
                var loc = Site.Offset(chart);
                if (!Place(actor.transform, nav, loc, Site.Scale)) continue;

                var north = actor.transform.forward;
                actor.transform.rotation *= Quaternion.Euler(0f, Mathf.Atan2(fwd.x, fwd.y) * Mathf.Rad2Deg, 0f);
                bool moving = unit.Action is RtsUnitAction.SortieAssemble or RtsUnitAction.SortieCharge or RtsUnitAction.SortieFallback or RtsUnitAction.Routing;
                bool fighting = unit.Action == RtsUnitAction.SortieEngage;
                actor.SetMotion(running && moving ? 1f : 0f, fighting);

                var radial = GeographicUp(loc);
                actor.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
                shadows.DrawResident(ref casterArr[i], actor, radial);

                // Spark real HanRT clash impacts when sortie units hack into the besieging battery!
                if (fighting && i == 0 && sortieImpactCooldown <= 0f && volley != null && volley.Crew && camera)
                {
                    sortieImpactCooldown = 0.52f;
                    impacts ??= new TownHanImpactView(Root);
                    Vector3 dir = volley.Crew.transform.position - actor.transform.position;
                    impacts.Play(TownHanImpactKind.Hit, volley.Crew.transform, dir, camera, 12);
                    impacts.Play(TownHanImpactKind.Swing, actor.transform, dir, camera, 13);
                }
            }
        }

        void DrawSiegeSelectionRing(FlatScrollNavigator nav)
        {
            if (siegeSim == null) return;
            RtsUnit sel = null;
            for (int i = 0; i < siegeSim.Units.Count; i++)
                if (siegeSim.Units[i].UnitId == siegeSelectedUnitId && siegeSim.Units[i].IsAlive) { sel = siegeSim.Units[i]; break; }
            if (sel == null)
            {
                if (siegeSelectionRing) siegeSelectionRing.SetActive(false);
                return;
            }
            if (!siegeSelectionRing)
            {
                siegeRingMesh = BuildSelectionRingMesh(new Color32(246, 208, 92, 255));
                siegeSelectionRing = new GameObject("RTS选中光环") { layer = Root.gameObject.layer };
                siegeSelectionRing.transform.SetParent(sortieRoot, false);
                siegeSelectionRing.AddComponent<MeshFilter>().sharedMesh = siegeRingMesh;
                var r = siegeSelectionRing.AddComponent<MeshRenderer>();
                r.sharedMaterial = siegeGlintMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            var loc = Site.Offset(new Vector2(sel.X, sel.Z));
            if (Place(siegeSelectionRing.transform, nav, loc, Site.Scale * (sel.Arm == RtsArmType.Artillery ? 1.55f : 1.25f)))
            {
                float selYaw = Mathf.Atan2(sel.FacingX, sel.FacingZ) * Mathf.Rad2Deg;
                siegeSelectionRing.transform.rotation *= Quaternion.Euler(0f, selYaw, 0f);
                siegeSelectionRing.SetActive(true);
            }
            else
                siegeSelectionRing.SetActive(false);
        }

        Vector3 SiegeUnitAnchorWorld(RtsUnit u)
        {
            if (u == siegeSim.SiegeBattery?.Unit && volley != null && volley.Crew && volley.Crew.gameObject.activeInHierarchy)
                return volley.Crew.transform.TransformPoint(new Vector3(0f, 2.35f, 0f));
            if (sortieActors.TryGetValue(u.UnitId, out var arr) && arr.Length > 0 && arr[0] && arr[0].gameObject.activeInHierarchy)
                return arr[0].transform.TransformPoint(new Vector3(0f, 2.25f, 0f));
            var loc = Site.Offset(new Vector2(u.X, u.Z));
            if (lastChart && lastChart.TryTownSurface(loc, out var ground, out var rot))
                return ground + rot * (Vector3.up * (Site.Scale * 2.4f));
            return Vector3.zero;
        }

        internal bool TryHitSiegeUnit(Camera camera, Vector2 screen)
        {
            if (!InDetail || siegeSim == null || !camera) return false;
            int found = FindSiegeUnitAtScreen(camera, screen, 48f);
            if (found >= 0) { siegeSelectedUnitId = found; return true; }
            return false;
        }

        int FindSiegeUnitAtScreen(Camera camera, Vector2 screen, float maxDist)
        {
            if (siegeSim == null || !camera) return -1;
            float best = maxDist;
            int found = -1;
            for (int i = 0; i < siegeSim.Units.Count; i++)
            {
                var u = siegeSim.Units[i];
                if (!u.IsAlive) continue;
                if (u.IsSortieUnit && u.Action == RtsUnitAction.Idle && !siegeSim.SortieActive) continue;
                Vector3 worldTop = SiegeUnitAnchorWorld(u);
                if (worldTop == Vector3.zero) continue;
                Vector3 pt = camera.WorldToScreenPoint(worldTop);
                if (pt.z <= 0f) continue;
                float d = Vector2.Distance(screen, new Vector2(pt.x, pt.y));
                if (d < best) { best = d; found = u.UnitId; }
            }
            return found;
        }

        internal void PinSiegeRtsBars(Camera camera, TownDemoHud hud)
        {
            if (!InDetail || siegeSim == null || !camera || hud == null) return;

            // Hover-only Health Bar Tooltip (detailed stats open in bottom-center RTS console only after clicking!)
            siegeHoveredUnitId = siegeForcedHoverUnitId;
            if (siegeHoveredUnitId < 0)
                siegeHoveredUnitId = FindSiegeUnitAtScreen(camera, Input.mousePosition, 48f);

            if (siegeHoveredUnitId < 0) return;
            for (int i = 0; i < siegeSim.Units.Count; i++)
            {
                var u = siegeSim.Units[i];
                if (u.UnitId != siegeHoveredUnitId || !u.IsAlive) continue;
                if (u.IsSortieUnit && u.Action == RtsUnitAction.Idle && !siegeSim.SortieActive) continue;
                Vector3 worldTop = SiegeUnitAnchorWorld(u);
                if (worldTop == Vector3.zero) continue;
                Vector3 pt = camera.WorldToScreenPoint(worldTop);
                if (pt.z <= 0f || !camera.pixelRect.Contains(pt)) continue;
                var spec = RtsFormationSpec.ForRegiment(u.SoldiersAlive, u.Arm);
                hud.PinHoverHealthTooltip(
                    $"{u.Name} · {spec.DisplayName}",
                    (int)u.Hp, (int)u.MaxHp, u.HpRatio, u.MoraleRatio, u.TeamRgb, pt, u.Arm);
                break;
            }
        }

        internal static Mesh BuildSelectionRingMesh(Color32 color)
        {
            // Ornate Total War / RTS double-concentric brass tactical halo with dark contrast bevel,
            // 4 cardinal compass ticks & bold forward-facing (+Z) direction chevron!
            const int segs = 36;
            float y = 0.085f;
            Color32 darkRim = new Color32(28, 20, 14, 255);
            Color32 brass = new Color32(216, 166, 52, 255);
            Color32 bright = new Color32(244, 204, 88, 255);
            Color32 innerCol = new Color32(174, 134, 48, 255);

            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            void AddRing(float r0, float r1, float yy, Color32 c0, Color32 c1)
            {
                int baseIdx = verts.Count;
                for (int i = 0; i < segs; i++)
                {
                    float a = i * Mathf.PI * 2f / segs;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    verts.Add(new Vector3(ca * r0, yy, sa * r0));
                    verts.Add(new Vector3(ca * r1, yy, sa * r1));
                    cols.Add(c0); cols.Add(c1);
                }
                for (int i = 0; i < segs; i++)
                {
                    int next = (i + 1) % segs;
                    int i0 = baseIdx + i * 2, n0 = baseIdx + next * 2;
                    tris.Add(i0); tris.Add(n0); tris.Add(i0 + 1);
                    tris.Add(i0 + 1); tris.Add(n0); tris.Add(n0 + 1);
                }
            }
            void AddTri(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                cols.Add(ca); cols.Add(cb); cols.Add(cc);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            // Outer dark contrast border -> main gleaming antique-gold ring -> delicate inner brass ring
            AddRing(1.04f, 1.12f, y - 0.01f, darkRim, darkRim);
            AddRing(0.94f, 1.05f, y, brass, bright);
            AddRing(0.80f, 0.85f, y - 0.005f, innerCol, innerCol);

            // 4 cardinal compass notches (N/E/S/W)
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * 0.5f;
                Vector3 rad = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 tan = new Vector3(rad.z, 0f, -rad.x);
                float tickW = k == 0 ? 0.14f : 0.08f;
                float rBase = 1.05f, rTip = k == 0 ? 1.44f : 1.24f;
                // Dark outline under chevron
                AddTri(rad * (rBase - 0.02f) - tan * (tickW + 0.05f) + Vector3.up * (y - 0.008f),
                       rad * (rBase - 0.02f) + tan * (tickW + 0.05f) + Vector3.up * (y - 0.008f),
                       rad * (rTip + 0.08f) + Vector3.up * (y - 0.008f), darkRim, darkRim, darkRim);
                // Bright brass tick / forward facing chevron
                AddTri(rad * rBase - tan * tickW + Vector3.up * (y + 0.01f),
                       rad * rBase + tan * tickW + Vector3.up * (y + 0.01f),
                       rad * rTip + Vector3.up * (y + 0.01f), color, color, bright);
            }

            var mesh = new Mesh { name = "RtsSelectionRing" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        void ReleaseSiegeSortie()
        {
            if (sortieRoot)
            {
                sortieRoot.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(sortieRoot.gameObject);
                sortieRoot = null;
            }
            if (siegeRingMesh) { UnityEngine.Object.Destroy(siegeRingMesh); siegeRingMesh = null; }
            if (siegeGlintMat) { UnityEngine.Object.Destroy(siegeGlintMat); siegeGlintMat = null; }
            siegeSelectionRing = null;
            sortieActors.Clear();
            sortieShadows.Clear();
            siegeSim = null;
        }
    }
}
