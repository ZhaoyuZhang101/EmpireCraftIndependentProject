using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// CK3-inspired Strategic & Regional Map Army Layer:
    ///   - 3D Representative Soldier Model (HanTownVillager matched to realm culture & corps arm)
    ///   - 3D Heraldic Pedestal & Tall Standard Banner Flagpole
    ///   - 3D Terrain-Hugging Directional Movement Arrow + Animated Chevron Ribbon toward target tile
    ///   - CK3 Unit Banner Token (兵牌) with troop strength, arm badge, task tag & dual RTS HP/Morale bars
    ///   - Interactive Field Battle & Siege Battle map badges that zoom seamlessly into live Total War 3D battles
    /// </summary>
    internal sealed class TownArmyMapLayer : IDisposable
    {
        internal sealed class FieldBattleEncounter
        {
            public long Key;
            public int Tile;
            public PlanetLocation Location;
            public Realm AttackerRealm, DefenderRealm;
            public CorpsData AttackerCorps, DefenderCorps;
            public int AttackerTotal, DefenderTotal;
            public Ck3BattleSimulation Ck3Sim;
        }

        internal sealed class SiegeBattleEncounter
        {
            public int CityId;
            public int Tile;
            public string CityName;
            public PlanetLocation Location;
            public Realm AttackerRealm, DefenderRealm;
            public int AttackerTotal, DefenderTotal;
        }

        sealed class ArmyVisual
        {
            public long CorpsId;
            public string CultureFamily;
            public TownGuardRole Role;
            public uint RealmRgb;
            public Transform Root;
            public HanTownVillager[] Soldiers;
            public TownBuildingShadows.Caster[] Shadows;
            public int ActivePhalanxCount;
            public RtsFormationTier LastTier;
            public GameObject BannerGo;
            public Mesh BannerMesh;
            public GameObject ArrowGo;
            public Mesh ArrowMesh;
            public bool SeenThisFrame;
            public Vector3 LastScreenPos;
            public bool OnScreen;
            public Realm LastRealm;
            public CorpsData LastCorps;
        }

        const int MaxPhalanxModels = 15;

        readonly Transform root;
        readonly WorldData map;
        readonly float tileAngle;
        readonly Material glintMaterial;
        readonly Dictionary<long, ArmyVisual> visuals = new Dictionary<long, ArmyVisual>();
        readonly List<long> staleIds = new List<long>();
        readonly List<(Realm realm, CorpsData corps, int tile)> activeCorps = new List<(Realm, CorpsData, int)>();
        readonly Dictionary<int, int> tileSlotCounts = new Dictionary<int, int>();
        readonly Dictionary<int, int> tileSlotCursor = new Dictionary<int, int>();
        readonly Dictionary<long, Ck3BattleSimulation> ck3Battles = new Dictionary<long, Ck3BattleSimulation>();
        readonly Dictionary<long, FieldBattleEncounter> encountersByKey = new Dictionary<long, FieldBattleEncounter>();

        public readonly List<FieldBattleEncounter> ActiveFieldBattles = new List<FieldBattleEncounter>();
        public readonly List<SiegeBattleEncounter> ActiveSieges = new List<SiegeBattleEncounter>();
        public int VisibleArmyCount { get; private set; }
        public long SelectedCorpsId { get; set; } = -1;
        public long HoveredCorpsId { get; private set; } = -1;
        public long ForcedHoverCorpsId { get; set; } = -1;
        public long InspectedFieldBattleKey { get; set; } = -1;

        public bool TryGetInspectedFieldBattle(out FieldBattleEncounter encounter)
        {
            encounter = null;
            if (InspectedFieldBattleKey < 0) return false;
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
                if (ActiveFieldBattles[i].Key == InspectedFieldBattleKey) { encounter = ActiveFieldBattles[i]; return true; }
            return encountersByKey.TryGetValue(InspectedFieldBattleKey, out encounter) && encounter?.Ck3Sim != null;
        }

        /// <summary>
        /// Advances all NON-observed field battles via the Crusader Kings III numerical phase engine
        /// and continuously syncs surviving soldiers & morale straight back to live CorpsData on the map!
        /// </summary>
        public void TickBackgroundCk3Battles(float dt, bool advancing)
        {
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
            {
                var b = ActiveFieldBattles[i];
                var sim = b.Ck3Sim;
                if (sim == null || sim.ObservedInRts || sim.IsFinished) continue;
                if (advancing && dt > 0f) sim.Tick(dt);
                SyncCk3ToEncounterAndCorps(b);
            }
        }

        public static void SyncCk3ToEncounterAndCorps(FieldBattleEncounter b)
        {
            if (b?.Ck3Sim == null) return;
            var sim = b.Ck3Sim;
            b.AttackerTotal = sim.Attacker.AliveSoldiers;
            b.DefenderTotal = sim.Defender.AliveSoldiers;
            if (b.AttackerCorps != null)
            {
                b.AttackerCorps.strength = Math.Max(0f, sim.Attacker.AliveSoldiers);
                b.AttackerCorps.org = Mathf.Clamp(sim.Attacker.Morale, 0f, 100f);
                if (sim.IsFinished && sim.WinnerSide == 1) b.AttackerCorps.task = "retreat";
            }
            if (b.DefenderCorps != null)
            {
                b.DefenderCorps.strength = Math.Max(0f, sim.Defender.AliveSoldiers);
                b.DefenderCorps.org = Mathf.Clamp(sim.Defender.Morale, 0f, 100f);
                if (sim.IsFinished && sim.WinnerSide == 0) b.DefenderCorps.task = "retreat";
            }
        }

        public bool TryGetSelectedCorpsSnapshot(out RtsUnit unit, out string formationName, out string taskLabel)
        {
            unit = null;
            formationName = "";
            taskLabel = "";
            if (SelectedCorpsId < 0 || !visuals.TryGetValue(SelectedCorpsId, out var vis) || vis.LastCorps == null || vis.LastRealm == null || !vis.LastRealm.Alive)
                return false;
            var corps = vis.LastCorps;
            var realm = vis.LastRealm;
            RtsArmType arm = RtsUnit.FromCorpsArm(corps.arm);
            int strength = Math.Max(1, Mathf.RoundToInt(corps.strength));
            int full = Math.Max(strength, Mathf.RoundToInt(corps.full));
            var spec = RtsFormationSpec.ForArmyStrength(strength, arm);
            formationName = spec.DisplayName;
            bool inBattle = IsInFieldBattle(corps.id);
            taskLabel = inBattle ? "野战激战中"
                : corps.task == "attack" ? "进攻敌阵"
                : corps.task == "march" ? "全军行军"
                : corps.task == "retreat" ? "溃退撤离"
                : corps.task == "defend" ? "布防警戒" : "原地驻防";
            unit = RtsUnit.Create((int)(corps.id & 0x7fffffff), 0, arm, $"{realm.Name} 第{Math.Max(1, corps.serial)}军",
                realm.Name, vis.CultureFamily, vis.RealmRgb, full, 0f, 0f, corps.id, realm.Id);
            unit.Hp = unit.MaxHp * (full > 0 ? Mathf.Clamp01(strength / (float)full) : 1f);
            unit.Morale = Mathf.Clamp(corps.org, 0f, 100f);
            unit.Action = inBattle ? RtsUnitAction.Melee
                : corps.task == "attack" ? RtsUnitAction.Charging
                : corps.task == "march" ? RtsUnitAction.Marching
                : corps.task == "retreat" ? RtsUnitAction.Routing : RtsUnitAction.Idle;
            unit.VisualModels = spec.ModelCount;
            return true;
        }

        public int ActivePhalanxModelsFor(long corpsId) =>
            visuals.TryGetValue(corpsId, out var v) ? v.ActivePhalanxCount : 0;

        public bool TryPickArmy(Camera camera, Vector2 screen, out Realm pickedRealm, out CorpsData pickedCorps)
        {
            pickedRealm = null;
            pickedCorps = null;
            if (!camera) return false;
            float best = 44f;
            foreach (var v in visuals.Values)
            {
                if (!v.SeenThisFrame || !v.OnScreen || v.LastCorps == null || v.LastRealm == null) continue;
                float d = Vector2.Distance(screen, new Vector2(v.LastScreenPos.x, v.LastScreenPos.y));
                if (d < best) { best = d; pickedRealm = v.LastRealm; pickedCorps = v.LastCorps; }
            }
            if (pickedCorps != null) { SelectedCorpsId = pickedCorps.id; return true; }
            return false;
        }

        public TownArmyMapLayer(Transform parent, WorldData world)
        {
            map = world;
            tileAngle = (float)PlanetCoordinateSystem.Tau / Math.Max(1, world.Width);
            root = TownDemoView.Child(parent, "大地图军团与兵牌");
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint");
            if (!shader) shader = Shader.Find("Sprites/Default");
            glintMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
        }

        public PlanetLocation TileLocation(int tile) => PlanetCoordinateSystem.FromMapUV(
            (tile % map.Width + 0.5) / map.Width, (tile / map.Width + 0.5) / map.Height);

        public bool TryFindBattleNear(PlanetLocation center, float maxRadians, out FieldBattleEncounter found)
        {
            found = null;
            double best = maxRadians;
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
            {
                var b = ActiveFieldBattles[i];
                double d = TownRoadNetwork.Separation(center, b.Location);
                if (d < best) { best = d; found = b; }
            }
            return found != null;
        }

        public void Draw(
            EmpireWorld empire,
            FlatScrollNavigator nav,
            Camera camera,
            TownDemoHud hud,
            TownBuildingShadows shadows,
            PlanetLocation center,
            float visibleRadius,
            float time,
            bool suppressForCloseView,
            bool showLabels,
            Action<FieldBattleEncounter> onOpenFieldBattle,
            Action<SiegeBattleEncounter> onOpenSiegeBattle,
            Action<Realm, CorpsData> onSelectCorps)
        {
            ActiveFieldBattles.Clear();
            ActiveSieges.Clear();
            VisibleArmyCount = 0;

            if (empire == null || !nav || !camera || suppressForCloseView)
            {
                HideAll();
                return;
            }

            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            // 1. Collect all live land corps
            activeCorps.Clear();
            tileSlotCounts.Clear();
            tileSlotCursor.Clear();
            foreach (var entry in CorpsSystem.All())
            {
                var c = entry.corps;
                var r = entry.kingdom;
                if (c == null || r == null || !r.Alive || c.strength < 1f || c.embarked) continue;
                if ((uint)c.zone_id >= (uint)map.Count) continue;
                activeCorps.Add((r, c, c.zone_id));
                tileSlotCounts.TryGetValue(c.zone_id, out int cnt);
                tileSlotCounts[c.zone_id] = cnt + 1;
            }

            // 2. Detect active Siege Battles & Field Battles from live Corps state
            DetectBattles(empire);

            // 3. Draw 3D Representative Soldier + Directional Movement Arrow + CK3 Unit Token for every visible corps
            foreach (var v in visuals.Values) v.SeenThisFrame = false;
            var camRect = camera.pixelRect;
            var expandedRect = Rect.MinMaxRect(camRect.xMin - 80, camRect.yMin - 80, camRect.xMax + 80, camRect.yMax + 80);

            for (int i = 0; i < activeCorps.Count; i++)
            {
                var (realm, corps, tile) = activeCorps[i];
                var baseLoc = TileLocation(tile);
                bool hasTarget = corps.target_zone_id >= 0 && corps.target_zone_id != tile && (uint)corps.target_zone_id < (uint)map.Count;
                var targetLoc = hasTarget ? TileLocation(corps.target_zone_id) : baseLoc;

                // Interpolate slight progress toward target tile while marching
                var loc = baseLoc;
                if (hasTarget && corps.march_progress > 0.02f && (corps.task == "march" || corps.task == "attack" || corps.task == "retreat"))
                {
                    float frac = Mathf.Clamp(corps.march_progress * 0.42f, 0f, 0.42f);
                    loc = LerpLoc(baseLoc, targetLoc, frac);
                }

                // Separate stacked/clashing armies slightly on the same tile so both soldiers & banners read cleanly!
                int totalOnTile = tileSlotCounts[tile];
                tileSlotCursor.TryGetValue(tile, out int slotIdx);
                tileSlotCursor[tile] = slotIdx + 1;
                if (totalOnTile > 1)
                {
                    float angleOff = (slotIdx / (float)totalOnTile) * Mathf.PI * 2f + 0.35f;
                    double radOff = tileAngle * 0.24;
                    loc = new PlanetLocation(
                        loc.Longitude + Math.Cos(angleOff) * radOff / Math.Max(0.25, Math.Cos(loc.Latitude)),
                        Math.Max(-1.45, Math.Min(1.45, loc.Latitude + Math.Sin(angleOff) * radOff)));
                }

                if (TownRoadNetwork.Separation(center, loc) > visibleRadius + tileAngle * 6f) continue;

                // Position on planet surface (supports both Local Surface & Globe!)
                if (!TryPlaceOnMap(nav, loc, out Vector3 worldPos, out Quaternion surfaceRot, out Vector3 radialUp))
                    continue;
                Vector3 scr = camera.WorldToScreenPoint(worldPos);
                if (scr.z <= 0f || !expandedRect.Contains(scr)) continue;

                VisibleArmyCount++;
                var vis = EnsureVisual(realm, corps);
                vis.SeenThisFrame = true;
                vis.LastRealm = realm;
                vis.LastCorps = corps;

                // Normal human scale matching real town residents (tileAngle / 65f), with a subtle readability floor when far out!
                float ppt = Mathf.Max(8f, nav.PixelsPerTile);
                float humanScale = tileAngle / 65f;
                float worldScale = nav.IsGlobe
                    ? Mathf.Clamp(0.0065f * (nav.Distance - 0.72f), 0.0032f, 0.0115f)
                    : Mathf.Clamp(tileAngle * (9.5f / ppt), humanScale, tileAngle * 0.088f);

                // Compute heading toward target tile (or east-west default)
                float headingDeg = 0f;
                if (hasTarget)
                {
                    var lf = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                    var dir = lf.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(targetLoc));
                    if (dir.X * dir.X + dir.Y * dir.Y > 1e-10)
                        headingDeg = (float)Math.Atan2(dir.X, dir.Y) * Mathf.Rad2Deg;
                }
                else if (corps.previous_zone_id >= 0 && corps.previous_zone_id != tile && (uint)corps.previous_zone_id < (uint)map.Count)
                {
                    var prevLoc = TileLocation(corps.previous_zone_id);
                    var lf = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                    var dir = lf.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(prevLoc));
                    if (dir.X * dir.X + dir.Y * dir.Y > 1e-10)
                        headingDeg = (float)Math.Atan2(-dir.X, -dir.Y) * Mathf.Rad2Deg;
                }

                Quaternion facingRot = surfaceRot * Quaternion.Euler(0f, headingDeg, 0f);
                if (!vis.Root.gameObject.activeSelf) vis.Root.gameObject.SetActive(true);
                vis.Root.SetPositionAndRotation(worldPos + radialUp * (worldScale * 0.025f), facingRot);
                vis.Root.localScale = Vector3.one * worldScale;

                // Dynamic condensed phalanx layout scaled by real corps troop strength!
                RtsArmType arm = RtsUnit.FromCorpsArm(corps.arm);
                int strengthInt = Math.Max(1, Mathf.RoundToInt(corps.strength));
                var phalanx = RtsFormationSpec.ForArmyStrength(strengthInt, arm);
                int showModels = Mathf.Clamp(phalanx.ModelCount, 1, vis.Soldiers.Length);
                vis.ActivePhalanxCount = showModels;
                vis.LastTier = phalanx.Tier;

                bool inFieldBattle = IsInFieldBattle(corps.id);
                bool marching = hasTarget && (corps.task == "march" || corps.task == "attack" || corps.task == "retreat");
                for (int s = 0; s < vis.Soldiers.Length; s++)
                {
                    var soldier = vis.Soldiers[s];
                    if (s >= showModels)
                    {
                        if (soldier.gameObject.activeSelf) soldier.gameObject.SetActive(false);
                        continue;
                    }
                    if (!soldier.gameObject.activeSelf) soldier.gameObject.SetActive(true);
                    phalanx.SlotOffset(s, out float lat, out float dep);
                    soldier.transform.localPosition = new Vector3(lat, 0f, dep);
                    soldier.transform.localRotation = Quaternion.identity;
                    soldier.transform.localScale = Vector3.one;
                    soldier.SetMapFooting(radialUp, nav.IsAtlas ? surfaceRot * Vector3.forward : Vector3.zero);
                    soldier.SetMotion(marching ? 1f : 0f, inFieldBattle);
                    if (shadows != null && !nav.IsGlobe)
                        shadows.DrawResident(ref vis.Shadows[s], soldier, radialUp);
                }

                // Position compact standard flag cleanly behind the phalanx with live breeze sway
                float bannerBack = -(phalanx.Rows * phalanx.DepthSpacing * 0.5f + 0.55f);
                vis.BannerGo.transform.localPosition = new Vector3(0f, 0f, bannerBack);
                vis.BannerGo.transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * 3.2f + (corps.id % 17) * 1.1f) * 6f, 0f);

                Vector3 centerScr = camera.WorldToScreenPoint(vis.Root.position);
                vis.LastScreenPos = centerScr;
                vis.OnScreen = centerScr.z > 0f && camRect.Contains(centerScr);

                // 4. Draw CK3 3D Directional Movement Arrow when army has a movement target!
                if (hasTarget && (corps.task == "march" || corps.task == "attack" || corps.task == "retreat" || corps.task == "defend"))
                {
                    UpdateDirectionArrow(vis, nav, loc, targetLoc, corps.task, worldScale * 2.2f, time);
                }
                else if (vis.ArrowGo && vis.ArrowGo.activeSelf)
                {
                    vis.ArrowGo.SetActive(false);
                }
            }

            // Detect mouse hover over any visible marching army phalanx (for Hover Health Bar Tooltip!)
            HoveredCorpsId = ForcedHoverCorpsId;
            if (HoveredCorpsId < 0)
            {
                Vector2 mouse = Input.mousePosition;
                float bestHover = 42f;
                foreach (var v in visuals.Values)
                {
                    if (!v.SeenThisFrame || !v.OnScreen) continue;
                    float d = Vector2.Distance(mouse, new Vector2(v.LastScreenPos.x, v.LastScreenPos.y));
                    if (d < bestHover) { bestHover = d; HoveredCorpsId = v.CorpsId; }
                }
            }

            // Pin ONLY compact Hover Health Bar Tooltip (for hovered army) + ultra-slim clickable emblem pill
            if (showLabels && hud != null)
            {
                foreach (var v in visuals.Values)
                {
                    if (!v.SeenThisFrame || !v.OnScreen || v.LastCorps == null || v.LastRealm == null) continue;
                    var corps = v.LastCorps;
                    var realm = v.LastRealm;
                    RtsArmType arm = RtsUnit.FromCorpsArm(corps.arm);
                    int strengthInt = Math.Max(1, Mathf.RoundToInt(corps.strength));
                    var phalanx = RtsFormationSpec.ForArmyStrength(strengthInt, arm);
                    float hpRatio = corps.full > 1f ? Mathf.Clamp01(corps.strength / corps.full) : 1f;
                    float moraleRatio = Mathf.Clamp01(corps.org / 100f);
                    bool hovered = HoveredCorpsId == corps.id;
                    bool selected = SelectedCorpsId == corps.id;

                    Vector3 headWorld = v.Root.TransformPoint(new Vector3(0f, 2.55f, 0f));
                    Vector3 headScr = camera.WorldToScreenPoint(headWorld);
                    if (headScr.z <= 0f || !camRect.Contains(headScr)) continue;

                    if (hovered)
                    {
                        hud.PinHoverHealthTooltip(
                            $"{realm.Name} · {phalanx.DisplayName}",
                            strengthInt,
                            Math.Max(strengthInt, Mathf.RoundToInt(corps.full)),
                            hpRatio,
                            moraleRatio,
                            v.RealmRgb,
                            headScr,
                            arm);
                    }
                    else
                    {
                        // CK3 Heraldic Army Token (shield crest + arm icon + troop strength + micro-HP gauge)
                        var capturedRealm = realm;
                        var capturedCorps = corps;
                        hud.PinArmyCompactChip(
                            corps.id,
                            RtsUnit.ArmShortGlyph(arm),
                            strengthInt,
                            v.RealmRgb,
                            selected,
                            headScr,
                            () =>
                            {
                                SelectedCorpsId = capturedCorps.id;
                                onSelectCorps?.Invoke(capturedRealm, capturedCorps);
                            },
                            arm,
                            hpRatio);
                    }
                }
            }

            // Retire unseen visuals
            staleIds.Clear();
            foreach (var pair in visuals)
                if (!pair.Value.SeenThisFrame)
                    pair.Value.Root.gameObject.SetActive(false);

            // 6. Pin clickable CK3 Battle & Siege Map Badges (clicking zooms straight into live Total War 3D battle!)
            if (showLabels && hud != null)
            {
                for (int i = 0; i < ActiveFieldBattles.Count; i++)
                {
                    var b = ActiveFieldBattles[i];
                    if (nav.TryProjectLocationToScreen(b.Location, out var pt) && camRect.Contains(pt))
                    {
                        var cap = b;
                        string title = $"{b.AttackerRealm.Name} {b.AttackerTotal:N0} vs {b.DefenderRealm.Name} {b.DefenderTotal:N0}";
                        var sim = b.Ck3Sim;
                        string sub;
                        if (sim != null)
                        {
                            string advShort = sim.NetAdvantage > 0 ? $"攻优+{sim.NetAdvantage}"
                                : sim.NetAdvantage < 0 ? $"守优+{-sim.NetAdvantage}" : "均势";
                            sub = $"第{sim.BattleDay}日·{Ck3BattleSimulation.PhaseLabel(sim.Phase)} · {advShort} · 点击观战";
                        }
                        else
                        {
                            sub = "CK3数值会战中 · 点击查看数值/观战";
                        }
                        hud.PinBattleBadge(title, sub, isSiege: false, pt, () =>
                        {
                            if (InspectedFieldBattleKey == cap.Key)
                            {
                                InspectedFieldBattleKey = -1;
                                onOpenFieldBattle?.Invoke(cap);
                            }
                            else
                            {
                                SelectedCorpsId = -1;
                                InspectedFieldBattleKey = cap.Key;
                            }
                        });
                    }
                }
                for (int i = 0; i < ActiveSieges.Count; i++)
                {
                    var s = ActiveSieges[i];
                    if (nav.TryProjectLocationToScreen(s.Location, out var pt) && camRect.Contains(pt))
                    {
                        var cap = s;
                        string title = $"{s.CityName}攻城 · {s.AttackerRealm.Name} {s.AttackerTotal:N0}";
                        string sub = "进攻方 vs 城内守军 · 点击入城观战";
                        hud.PinBattleBadge(title, sub, isSiege: true, pt, () => onOpenSiegeBattle?.Invoke(cap));
                    }
                }
            }
        }

        void DetectBattles(EmpireWorld empire)
        {
            // A. Siege battles: hostile corps attacking a city seat tile
            var siegeCityIds = new HashSet<int>();
            for (int i = 0; i < activeCorps.Count; i++)
            {
                var (realm, corps, tile) = activeCorps[i];
                if (corps.task != "attack") continue;
                int tgtTile = corps.target_zone_id >= 0 ? corps.target_zone_id : tile;
                if ((uint)tgtTile >= (uint)map.Count) continue;
                int cid = empire.TileCity[tgtTile];
                if (cid < 0 || cid >= empire.Cities.Count) continue;
                var city = empire.Cities[cid];
                if (city == null || !city.Alive || city.Tile != tgtTile || city.Realm == null || city.Realm == realm) continue;
                if (!realm.IsAtWarWith(city.Realm)) continue;
                var cellA = empire.CellAt(tile);
                var cellB = empire.CellAt(tgtTile);
                if (cellA == null || cellB == null || CorpsSystem.ZoneDistance(cellA, cellB) > 1) continue;
                if (!siegeCityIds.Add(city.Id)) continue;

                ActiveSieges.Add(new SiegeBattleEncounter
                {
                    CityId = city.Id,
                    Tile = city.Tile,
                    CityName = city.Name,
                    Location = TileLocation(city.Tile),
                    AttackerRealm = realm,
                    DefenderRealm = city.Realm,
                    AttackerTotal = Mathf.RoundToInt(corps.strength),
                    DefenderTotal = Math.Max(120, city.Warriors() * 45)
                });
            }

            // B. Field battles: hostile corps clashing on same tile or adjacent tiles
            var paired = new HashSet<long>();
            for (int i = 0; i < activeCorps.Count; i++)
            {
                var (rA, cA, tA) = activeCorps[i];
                if (paired.Contains(cA.id)) continue;
                var cellA = empire.CellAt(tA);
                if (cellA == null) continue;
                for (int j = i + 1; j < activeCorps.Count; j++)
                {
                    var (rB, cB, tB) = activeCorps[j];
                    if (rA == rB || paired.Contains(cB.id) || !rA.IsAtWarWith(rB)) continue;
                    var cellB = empire.CellAt(tB);
                    if (cellB == null) continue;
                    float dist = CorpsSystem.ZoneDistance(cellA, cellB);
                    bool engaging = dist < 0.5f || (dist <= 1.5f && (cA.task == "attack" || cB.task == "attack"));
                    if (!engaging) continue;
                    if (cA.task == "retreat" || cB.task == "retreat") continue;
                    // Skip if this tile is already an active city siege seat
                    int midTile = cA.task == "attack" && dist >= 0.5f ? tB : tA;
                    int cid = empire.TileCity[midTile];
                    if (cid >= 0 && siegeCityIds.Contains(cid) && empire.Cities[cid].Tile == midTile) continue;

                    paired.Add(cA.id);
                    paired.Add(cB.id);
                    var loc = dist < 0.5f ? TileLocation(tA) : LerpLoc(TileLocation(tA), TileLocation(tB), 0.5f);
                    long key = MakeBattleKey(cA.id, cB.id);
                    if (!ck3Battles.TryGetValue(key, out var sim))
                    {
                        var terrain = ClassifyTerrain(map, midTile, tA, tB, out bool riverCrossing);
                        ResolveCommander(empire, rA, cA, out string atkCmd, out int atkMartial);
                        ResolveCommander(empire, rB, cB, out string defCmd, out int defMartial);
                        sim = new Ck3BattleSimulation(
                            key, midTile, terrain, riverCrossing,
                            rA.Name, Names.PeopleOf(rA), RealmRgbOf(rA), Mathf.RoundToInt(cA.strength), RtsUnit.FromCorpsArm(cA.arm), cA.id, rA.Id, atkCmd, atkMartial,
                            rB.Name, Names.PeopleOf(rB), RealmRgbOf(rB), Mathf.RoundToInt(cB.strength), RtsUnit.FromCorpsArm(cB.arm), cB.id, rB.Id, defCmd, defMartial);
                        ck3Battles[key] = sim;
                    }
                    if (sim.IsFinished) continue;
                    var enc = new FieldBattleEncounter
                    {
                        Key = key,
                        Tile = midTile,
                        Location = loc,
                        AttackerRealm = rA,
                        DefenderRealm = rB,
                        AttackerCorps = cA,
                        DefenderCorps = cB,
                        AttackerTotal = sim.Attacker.AliveSoldiers,
                        DefenderTotal = sim.Defender.AliveSoldiers,
                        Ck3Sim = sim
                    };
                    encountersByKey[key] = enc;
                    ActiveFieldBattles.Add(enc);
                    break;
                }
            }
        }

        static long MakeBattleKey(long idA, long idB) =>
            idA <= idB ? ((idA << 20) ^ idB) : ((idB << 20) ^ idA);

        static Ck3TerrainType ClassifyTerrain(WorldData w, int midTile, int tileA, int tileB, out bool riverCrossing)
        {
            riverCrossing = false;
            if (w == null || (uint)midTile >= (uint)w.Count) return Ck3TerrainType.Plains;
            if (w.Water != null)
            {
                if (w.Water[midTile] == WaterKind.River
                    || ((uint)tileA < (uint)w.Count && w.Water[tileA] == WaterKind.River)
                    || ((uint)tileB < (uint)w.Count && w.Water[tileB] == WaterKind.River))
                    riverCrossing = true;
            }
            short elev = w.Elevation != null ? w.Elevation[midTile] : (short)200;
            if (elev >= 1800) return Ck3TerrainType.Mountains;
            if (elev >= 900) return Ck3TerrainType.Hills;
            Biome b = w.Biomes != null ? w.Biomes[midTile] : Biome.Grassland;
            return b switch
            {
                Biome.Woodland => Ck3TerrainType.Forest,
                Biome.Taiga => Ck3TerrainType.Forest,
                Biome.Rainforest => Ck3TerrainType.Jungle,
                Biome.Desert => Ck3TerrainType.Desert,
                Biome.Wetland => Ck3TerrainType.Wetlands,
                Biome.Alpine => Ck3TerrainType.Mountains,
                Biome.Snow => Ck3TerrainType.Mountains,
                _ => Ck3TerrainType.Plains
            };
        }

        static void ResolveCommander(EmpireWorld empire, Realm realm, CorpsData corps, out string name, out int martial)
        {
            Person general = corps != null && corps.general_id >= 0 ? empire?.PersonByKey(corps.general_id) : null;
            Person leader = general ?? realm?.Ruler;
            name = leader != null && !string.IsNullOrEmpty(leader.FullName())
                ? leader.FullName()
                : $"{realm?.Name ?? "军团"}第{Math.Max(1, corps?.serial ?? 1)}军统帅";
            long seed = Math.Abs((leader != null ? leader.Id * 37L : 0L) + (corps != null ? corps.id * 17L : 0L) + (realm != null ? realm.Id * 13L : 0L));
            int entrenchBonus = corps != null ? Mathf.RoundToInt(corps.entrench * 10f) : 0;
            martial = Math.Clamp(10 + (int)(seed % 13L) + entrenchBonus, 8, 26);
        }

        bool IsInFieldBattle(long corpsId)
        {
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
                if (ActiveFieldBattles[i].AttackerCorps.id == corpsId || ActiveFieldBattles[i].DefenderCorps.id == corpsId)
                    return true;
            return false;
        }

        ArmyVisual EnsureVisual(Realm realm, CorpsData corps)
        {
            RtsArmType arm = RtsUnit.FromCorpsArm(corps.arm);
            TownGuardRole role = arm switch
            {
                RtsArmType.Archer => TownGuardRole.Archer,
                RtsArmType.Cavalry => TownGuardRole.Cavalry,
                RtsArmType.Artillery => TownGuardRole.Artillery,
                _ => TownGuardRole.Infantry
            };
            string family = Names.PeopleOf(realm);
            uint rgb = RealmRgbOf(realm);

            if (visuals.TryGetValue(corps.id, out var v))
            {
                if (v.Role != role)
                {
                    v.Role = role;
                    for (int s = 0; s < v.Soldiers.Length; s++)
                        v.Soldiers[s].SetGuardRole(arm == RtsArmType.Artillery && s > 0 ? TownGuardRole.Infantry : role);
                }
                return v;
            }

            var holder = TownDemoView.Child(root, $"军团方阵_{realm.Name}_{corps.id}");
            var soldiers = new HanTownVillager[MaxPhalanxModels];
            var shadowsArr = new TownBuildingShadows.Caster[MaxPhalanxModels];
            for (int s = 0; s < MaxPhalanxModels; s++)
            {
                soldiers[s] = HanTownVillager.Create(holder, (int)((corps.id * 17 + s) & 0x7fff), family, (int)(corps.id ^ (0x51a7 + s * 37)));
                soldiers[s].SetGuardRole(arm == RtsArmType.Artillery && s > 0 ? TownGuardRole.Infantry : role);
                soldiers[s].name = $"{realm.Name}·{RtsUnit.ArmLabel(arm)}_{s + 1}";
                soldiers[s].gameObject.SetActive(false);
            }

            // Compact Heraldic Standard Flagpole behind the phalanx
            var bannerMesh = BuildBannerAndPedestalMesh(rgb);
            var bannerGo = new GameObject("军旗") { layer = root.gameObject.layer };
            bannerGo.transform.SetParent(holder, false);
            bannerGo.AddComponent<MeshFilter>().sharedMesh = bannerMesh;
            var br = bannerGo.AddComponent<MeshRenderer>();
            br.sharedMaterial = glintMaterial;
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;

            // 3D Ground Directional Arrow (updated in world space)
            var arrowMesh = new Mesh { name = "ArmyMoveArrow" };
            arrowMesh.MarkDynamic();
            var arrowGo = new GameObject("行军方向箭头") { layer = root.gameObject.layer };
            arrowGo.transform.SetParent(root, false);
            arrowGo.AddComponent<MeshFilter>().sharedMesh = arrowMesh;
            var ar = arrowGo.AddComponent<MeshRenderer>();
            ar.sharedMaterial = glintMaterial;
            ar.shadowCastingMode = ShadowCastingMode.Off;
            ar.receiveShadows = false;
            arrowGo.SetActive(false);

            v = new ArmyVisual
            {
                CorpsId = corps.id,
                CultureFamily = family,
                Role = role,
                RealmRgb = rgb,
                Root = holder,
                Soldiers = soldiers,
                Shadows = shadowsArr,
                BannerGo = bannerGo,
                BannerMesh = bannerMesh,
                ArrowGo = arrowGo,
                ArrowMesh = arrowMesh
            };
            visuals[corps.id] = v;
            return v;
        }

        void UpdateDirectionArrow(ArmyVisual vis, FlatScrollNavigator nav, PlanetLocation from, PlanetLocation to, string task, float scale, float time)
        {
            double sep = TownRoadNetwork.Separation(from, to);
            if (sep < tileAngle * 0.12)
            {
                if (vis.ArrowGo.activeSelf) vis.ArrowGo.SetActive(false);
                return;
            }
            // Cap visual arrow length to ~3.2 tiles so long-range routes always point crisply on screen
            double cap = tileAngle * 3.2;
            PlanetLocation endLoc = sep > cap ? LerpLoc(from, to, (float)(cap / sep)) : to;

            const int segs = 12;
            var pts = new Vector3[segs + 1];
            var ups = new Vector3[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                var sample = LerpLoc(from, endLoc, Mathf.Lerp(0.08f, 0.94f, t));
                if (!TryPlaceOnMap(nav, sample, out pts[i], out _, out ups[i]))
                {
                    if (vis.ArrowGo.activeSelf) vis.ArrowGo.SetActive(false);
                    return;
                }
            }

            Color32 outlineCol = new Color32(22, 15, 10, 255);
            Color32 edgeCol = task == "attack"
                ? new Color32(132, 22, 18, 255)
                : task == "retreat"
                    ? new Color32(132, 70, 20, 255)
                    : new Color32(150, 98, 24, 255);
            Color32 mainCol = task == "attack"
                ? new Color32(222, 52, 36, 255)
                : task == "retreat"
                    ? new Color32(226, 128, 40, 255)
                    : new Color32(236, 172, 44, 255);
            Color32 pulseCol = task == "attack" ? new Color32(255, 196, 150, 255) : new Color32(255, 236, 168, 255);

            float halfW = scale * 0.30f;
            float outlineW = scale * 0.50f;
            float headW = scale * 0.90f;
            float headOutW = scale * 1.12f;
            float pulse = Mathf.Repeat(time * 0.92f, 1f);

            var verts = new List<Vector3>(segs * 8 + 20);
            var cols = new List<Color32>(segs * 8 + 20);
            var tris = new List<int>(segs * 24 + 24);

            int shaftEnd = segs - 2;
            float yOut = scale * 0.14f;
            float yIn = scale * 0.19f;

            // Layer 1: High-contrast dark bronze-obsidian outline ribbon beneath the tactical arrow
            int outStart = verts.Count;
            for (int i = 0; i <= shaftEnd; i++)
            {
                Vector3 fwd = i < shaftEnd ? (pts[i + 1] - pts[i]) : (pts[segs] - pts[shaftEnd]);
                if (fwd.sqrMagnitude < 1e-12f) fwd = Vector3.forward;
                Vector3 right = Vector3.Cross(ups[i], fwd).normalized;
                float taper = Mathf.Lerp(0.72f, 1.0f, i / (float)shaftEnd);
                Vector3 p = pts[i] + ups[i] * yOut;
                verts.Add(p - right * (outlineW * taper));
                verts.Add(p + right * (outlineW * taper));
                cols.Add(outlineCol); cols.Add(outlineCol);
                if (i < shaftEnd)
                {
                    int b = outStart + i * 2;
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                    tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
                }
            }

            // Layer 2: Rich beveled inner ribbon (3-vertex width with center ridge & animated marching pulses!)
            int inStart = verts.Count;
            for (int i = 0; i <= shaftEnd; i++)
            {
                Vector3 fwd = i < shaftEnd ? (pts[i + 1] - pts[i]) : (pts[segs] - pts[shaftEnd]);
                if (fwd.sqrMagnitude < 1e-12f) fwd = Vector3.forward;
                Vector3 right = Vector3.Cross(ups[i], fwd).normalized;
                float u = i / (float)shaftEnd;
                float taper = Mathf.Lerp(0.70f, 1.0f, u);
                // Dual marching tactical pulse waves streaming toward destination
                float g1 = Mathf.Exp(-Mathf.Pow((u - pulse) * 5.2f, 2f));
                float g2 = Mathf.Exp(-Mathf.Pow((u - Mathf.Repeat(pulse + 0.5f, 1f)) * 5.2f, 2f));
                float glow = Mathf.Clamp01(g1 + g2 * 0.72f);
                Color32 cEdge = Color32.Lerp(edgeCol, mainCol, glow * 0.55f);
                Color32 cMid = Color32.Lerp(mainCol, pulseCol, 0.06f + glow * 0.70f);
                Vector3 p = pts[i] + ups[i] * yIn;
                verts.Add(p - right * (halfW * taper));
                verts.Add(p + ups[i] * (scale * 0.03f));
                verts.Add(p + right * (halfW * taper));
                cols.Add(cEdge); cols.Add(cMid); cols.Add(cEdge);
                if (i < shaftEnd)
                {
                    int b = inStart + i * 3;
                    tris.Add(b); tris.Add(b + 3); tris.Add(b + 1);
                    tris.Add(b + 1); tris.Add(b + 3); tris.Add(b + 4);
                    tris.Add(b + 1); tris.Add(b + 4); tris.Add(b + 2);
                    tris.Add(b + 2); tris.Add(b + 4); tris.Add(b + 5);
                }
            }

            // Layer 3: Sculpted Barbed CK3 Arrowhead (outer bronze-obsidian silhouette + inner swept chevron)
            Vector3 tipFwd = (pts[segs] - pts[shaftEnd]).normalized;
            Vector3 tipRight = Vector3.Cross(ups[segs], tipFwd).normalized;
            Vector3 baseOut = pts[shaftEnd] + ups[shaftEnd] * yOut;
            Vector3 notchOut = baseOut + tipFwd * (scale * 0.24f);
            Vector3 tipOut = pts[segs] + ups[segs] * yOut + tipFwd * (scale * 0.52f);
            Vector3 barbLOut = baseOut - tipFwd * (scale * 0.18f) - tipRight * headOutW;
            Vector3 barbROut = baseOut - tipFwd * (scale * 0.18f) + tipRight * headOutW;

            int ho = verts.Count;
            verts.Add(barbLOut); verts.Add(notchOut); verts.Add(tipOut); verts.Add(barbROut);
            cols.Add(outlineCol); cols.Add(outlineCol); cols.Add(outlineCol); cols.Add(outlineCol);
            tris.Add(ho); tris.Add(ho + 2); tris.Add(ho + 1);
            tris.Add(ho + 1); tris.Add(ho + 2); tris.Add(ho + 3);

            Vector3 baseIn = pts[shaftEnd] + ups[shaftEnd] * (yIn + scale * 0.02f);
            Vector3 notchIn = baseIn + tipFwd * (scale * 0.26f);
            Vector3 tipIn = pts[segs] + ups[segs] * (yIn + scale * 0.04f) + tipFwd * (scale * 0.36f);
            Vector3 barbLIn = baseIn - tipFwd * (scale * 0.08f) - tipRight * headW;
            Vector3 barbRIn = baseIn - tipFwd * (scale * 0.08f) + tipRight * headW;

            int hi = verts.Count;
            verts.Add(barbLIn); verts.Add(notchIn); verts.Add(tipIn); verts.Add(barbRIn);
            cols.Add(edgeCol); cols.Add(mainCol); cols.Add(pulseCol); cols.Add(edgeCol);
            tris.Add(hi); tris.Add(hi + 2); tris.Add(hi + 1);
            tris.Add(hi + 1); tris.Add(hi + 2); tris.Add(hi + 3);

            // Layer 4: CK3 destination waypoint — pulsing dark-rimmed double ring + centre pip just beyond the arrowhead
            {
                Vector3 up = ups[segs];
                Vector3 fwdT = tipFwd;
                Vector3 rgtT = tipRight;
                Vector3 c = pts[segs] + up * (yIn + scale * 0.01f) + fwdT * (scale * 1.25f);
                float beat = 0.88f + 0.12f * Mathf.Sin(time * 4.2f);
                void Ring(float r0, float r1, float lift, Color32 col)
                {
                    const int n = 20;
                    int start = verts.Count;
                    for (int k = 0; k < n; k++)
                    {
                        float ang = k * Mathf.PI * 2f / n;
                        Vector3 dir = rgtT * Mathf.Cos(ang) + fwdT * Mathf.Sin(ang);
                        verts.Add(c + up * lift + dir * r0);
                        verts.Add(c + up * lift + dir * r1);
                        cols.Add(col); cols.Add(col);
                    }
                    for (int k = 0; k < n; k++)
                    {
                        int k1 = (k + 1) % n;
                        int a0 = start + k * 2, b0 = start + k1 * 2;
                        tris.Add(a0); tris.Add(b0); tris.Add(a0 + 1);
                        tris.Add(a0 + 1); tris.Add(b0); tris.Add(b0 + 1);
                        // double-sided so it reads from any camera tilt
                        tris.Add(a0); tris.Add(a0 + 1); tris.Add(b0);
                        tris.Add(a0 + 1); tris.Add(b0 + 1); tris.Add(b0);
                    }
                }
                Ring(scale * 0.46f * beat, scale * 0.70f * beat, 0f, outlineCol);
                Ring(scale * 0.52f * beat, scale * 0.64f * beat, scale * 0.01f, mainCol);
                Ring(scale * 0.0f, scale * 0.17f, scale * 0.012f, pulseCol);
            }

            var m = vis.ArrowMesh;
            m.Clear();
            m.SetVertices(verts);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            if (!vis.ArrowGo.activeSelf) vis.ArrowGo.SetActive(true);
        }

        static Mesh BuildBannerAndPedestalMesh(uint rgb)
        {
            byte tr = (byte)((rgb >> 16) & 0xff), tg = (byte)((rgb >> 8) & 0xff), tb = (byte)(rgb & 0xff);
            Color32 team = new Color32(tr, tg, tb, 255);
            Color32 teamHi = new Color32((byte)Mathf.Min(255, tr + 28), (byte)Mathf.Min(255, tg + 26), (byte)Mathf.Min(255, tb + 22), 255);
            Color32 teamDark = new Color32((byte)(tr * 0.62f), (byte)(tg * 0.62f), (byte)(tb * 0.62f), 255);
            Color32 gold = new Color32(236, 198, 98, 255);
            Color32 goldDark = new Color32(164, 126, 54, 255);
            Color32 pole = new Color32(84, 58, 38, 255);
            Color32 bronze = new Color32(46, 36, 28, 255);
            Color32 tassel = new Color32(198, 46, 38, 255);

            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(ca); cols.Add(cb); cols.Add(cc); cols.Add(cd);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            void AddTri(Vector3 a, Vector3 b, Vector3 c, Color32 ca, Color32 cb, Color32 cc)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                cols.Add(ca); cols.Add(cb); cols.Add(cc);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            // Double-beveled Heraldic Base Pedestal (inner faction disc + dark moat + gleaming gold rim)
            const int sides = 14;
            float rCore = 0.34f, rMoat = 0.44f, rGold = 0.56f, rEdge = 0.62f, y = 0.04f;
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * Mathf.PI * 2f / sides;
                float a1 = (k + 1) * Mathf.PI * 2f / sides;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                Vector3 ctr = new Vector3(0f, y + 0.015f, 0f);
                Vector3 p0 = new Vector3(c0 * rCore, y + 0.01f, s0 * rCore);
                Vector3 p1 = new Vector3(c1 * rCore, y + 0.01f, s1 * rCore);
                Vector3 m0 = new Vector3(c0 * rMoat, y, s0 * rMoat);
                Vector3 m1 = new Vector3(c1 * rMoat, y, s1 * rMoat);
                Vector3 g0 = new Vector3(c0 * rGold, y + 0.018f, s0 * rGold);
                Vector3 g1 = new Vector3(c1 * rGold, y + 0.018f, s1 * rGold);
                Vector3 e0 = new Vector3(c0 * rEdge, y - 0.01f, s0 * rEdge);
                Vector3 e1 = new Vector3(c1 * rEdge, y - 0.01f, s1 * rEdge);
                AddTri(ctr, p0, p1, teamHi, team, team);
                AddQuad(p0, m0, m1, p1, teamDark, bronze, bronze, teamDark);
                AddQuad(m0, g0, g1, m1, goldDark, gold, gold, goldDark);
                AddQuad(g0, e0, e1, g1, gold, bronze, bronze, gold);
            }

            // Tall Carved War Standard Pole (crossed planes so solid from any angle) + Gilded Spearhead Finial + Crimson Tassel!
            float px = 0.48f;
            AddQuad(new Vector3(px - 0.032f, 0.04f, 0f), new Vector3(px + 0.032f, 0.04f, 0f),
                new Vector3(px + 0.028f, 2.52f, 0f), new Vector3(px - 0.028f, 2.52f, 0f), pole, pole, pole, pole);
            AddQuad(new Vector3(px, 0.04f, -0.032f), new Vector3(px, 0.04f, 0.032f),
                new Vector3(px, 2.52f, 0.028f), new Vector3(px, 2.52f, -0.028f), pole, pole, pole, pole);
            // Gold collar + sculpted spearhead finial
            AddQuad(new Vector3(px - 0.07f, 2.46f, 0f), new Vector3(px + 0.07f, 2.46f, 0f),
                new Vector3(px + 0.07f, 2.54f, 0f), new Vector3(px - 0.07f, 2.54f, 0f), goldDark, gold, gold, goldDark);
            AddTri(new Vector3(px - 0.065f, 2.54f, 0f), new Vector3(px + 0.065f, 2.54f, 0f),
                new Vector3(px, 2.84f, 0f), gold, goldDark, new Color32(255, 244, 200, 255));
            // Crimson horsehair tassel beneath finial
            AddTri(new Vector3(px - 0.08f, 2.26f, 0.01f), new Vector3(px + 0.08f, 2.26f, 0.01f),
                new Vector3(px, 2.48f, 0.01f), tassel, tassel, gold);

            // Multi-segment Waving Swallowtail War Pennant (燕尾军旗) with curved cloth folds, gold hem & heraldic diamond crest!
            const int segs = 4;
            float flagLen = 1.12f;
            float yTop = 2.42f, yBot = 1.56f;
            for (int i = 0; i < segs; i++)
            {
                float u0 = i / (float)segs;
                float u1 = (i + 1) / (float)segs;
                float x0 = px + 0.03f + u0 * flagLen;
                float x1 = px + 0.03f + u1 * flagLen;
                float z0 = Mathf.Sin(u0 * Mathf.PI * 1.6f) * 0.08f;
                float z1 = Mathf.Sin(u1 * Mathf.PI * 1.6f) * 0.08f;
                float drop0 = u0 * 0.08f;
                float drop1 = u1 * 0.08f;
                Color32 c0 = (i & 1) == 0 ? teamHi : teamDark;
                Color32 c1 = (i & 1) == 0 ? teamDark : teamHi;

                if (i < segs - 1)
                {
                    // Full cloth segment + top & bottom gold heraldic trim
                    AddQuad(new Vector3(x0, yBot + drop0, z0), new Vector3(x1, yBot + drop1, z1),
                        new Vector3(x1, yTop - drop1, z1), new Vector3(x0, yTop - drop0, z0), c0, c1, c1, c0);
                    AddQuad(new Vector3(x0, yTop - drop0 - 0.08f, z0 + 0.008f), new Vector3(x1, yTop - drop1 - 0.08f, z1 + 0.008f),
                        new Vector3(x1, yTop - drop1, z1 + 0.008f), new Vector3(x0, yTop - drop0, z0 + 0.008f), gold, goldDark, goldDark, gold);
                    AddQuad(new Vector3(x0, yBot + drop0, z0 + 0.008f), new Vector3(x1, yBot + drop1, z1 + 0.008f),
                        new Vector3(x1, yBot + drop1 + 0.07f, z1 + 0.008f), new Vector3(x0, yBot + drop0 + 0.07f, z0 + 0.008f), goldDark, gold, gold, goldDark);
                }
                else
                {
                    // Swallowtail V-cut notch at outer tail (upper & lower fluttering tips!)
                    float yMid = (yTop + yBot) * 0.5f;
                    Vector3 notch = new Vector3(Mathf.Lerp(x0, x1, 0.35f), yMid, Mathf.Lerp(z0, z1, 0.35f));
                    AddTri(new Vector3(x0, yMid, z0), notch, new Vector3(x0, yTop - drop0, z0), c0, c1, c0);
                    AddTri(notch, new Vector3(x1, yTop - drop1 + 0.04f, z1), new Vector3(x0, yTop - drop0, z0), c1, gold, c0);
                    AddTri(new Vector3(x0, yBot + drop0, z0), notch, new Vector3(x0, yMid, z0), c0, c1, c0);
                    AddTri(new Vector3(x0, yBot + drop0, z0), new Vector3(x1, yBot + drop1 - 0.04f, z1), notch, c0, gold, c1);
                }
            }
            // Central gilded diamond heraldic emblem on both faces of the banner
            float emX = px + 0.44f, emY = 2.00f, emZ = 0.085f;
            for (int side = -1; side <= 1; side += 2)
            {
                float ez = emZ + side * 0.022f;
                Vector3 top = new Vector3(emX, emY + 0.22f, ez);
                Vector3 bot = new Vector3(emX, emY - 0.22f, ez);
                Vector3 lft = new Vector3(emX - 0.18f, emY, ez);
                Vector3 rgt = new Vector3(emX + 0.18f, emY, ez);
                AddTri(top, rgt, bot, gold, goldDark, gold);
                AddTri(top, bot, lft, gold, gold, goldDark);
            }

            var mesh = new Mesh { name = "CK3ArmyBanner" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static bool TryPlaceOnMap(FlatScrollNavigator nav, PlanetLocation loc, out Vector3 position, out Quaternion rotation, out Vector3 radialUp)
        {
            var n = PlanetCoordinateSystem.SurfaceNormal(loc);
            radialUp = new Vector3((float)n.X, (float)n.Y, (float)n.Z);
            if (!nav.IsGlobe && nav.TryTownSurface(loc, out position, out rotation))
                return true;
            // Globe fallback: place right on the visible side of the sphere!
            if (nav.IsGlobe && nav.TryProjectLocationToScreen(loc, out _))
            {
                var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                var spin = nav.DisplaySpin;
                Vector3 up = (spin * new Vector3((float)frame.Up.X, (float)frame.Up.Y, (float)frame.Up.Z)).normalized;
                Vector3 north = (spin * new Vector3((float)frame.North.X, (float)frame.North.Y, (float)frame.North.Z)).normalized;
                position = up * 1.008f;
                rotation = Quaternion.LookRotation(north, up);
                radialUp = up;
                return true;
            }
            position = default;
            rotation = Quaternion.identity;
            return false;
        }

        static PlanetLocation LerpLoc(PlanetLocation a, PlanetLocation b, float t)
        {
            double dLon = b.Longitude - a.Longitude;
            if (dLon > Math.PI) dLon -= Math.PI * 2.0;
            if (dLon < -Math.PI) dLon += Math.PI * 2.0;
            return new PlanetLocation(a.Longitude + dLon * t, a.Latitude + (b.Latitude - a.Latitude) * t);
        }

        internal static uint RealmRgbOf(Realm realm)
        {
            if (realm == null) return 0xC94B38u;
            uint c = realm.Color;
            return c != 0 ? (c & 0xffffffu) : 0xC94B38u;
        }

        public void HideAll()
        {
            if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            foreach (var v in visuals.Values)
            {
                if (v.BannerMesh) UnityEngine.Object.Destroy(v.BannerMesh);
                if (v.ArrowMesh) UnityEngine.Object.Destroy(v.ArrowMesh);
                if (v.ArrowGo) UnityEngine.Object.Destroy(v.ArrowGo);
                if (v.Root) UnityEngine.Object.Destroy(v.Root.gameObject);
            }
            visuals.Clear();
            if (glintMaterial) UnityEngine.Object.Destroy(glintMaterial);
            if (root) UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
