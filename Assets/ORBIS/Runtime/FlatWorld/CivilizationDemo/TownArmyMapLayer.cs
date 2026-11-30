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

        public readonly List<FieldBattleEncounter> ActiveFieldBattles = new List<FieldBattleEncounter>();
        public readonly List<SiegeBattleEncounter> ActiveSieges = new List<SiegeBattleEncounter>();
        public int VisibleArmyCount { get; private set; }
        public long SelectedCorpsId { get; set; } = -1;
        public long HoveredCorpsId { get; private set; } = -1;
        public long ForcedHoverCorpsId { get; set; } = -1;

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

                // Position compact standard flag cleanly behind the phalanx
                float bannerBack = -(phalanx.Rows * phalanx.DepthSpacing * 0.5f + 0.55f);
                vis.BannerGo.transform.localPosition = new Vector3(0f, 0f, bannerBack);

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
                            $"[{RtsUnit.ArmShortGlyph(arm)}] {realm.Name} · {phalanx.DisplayName}",
                            strengthInt,
                            Math.Max(strengthInt, Mathf.RoundToInt(corps.full)),
                            hpRatio,
                            moraleRatio,
                            v.RealmRgb,
                            headScr);
                    }
                    else
                    {
                        // Ultra-compact unobtrusive emblem chip (click to inspect in Bottom-Center RTS Console; hover for HP bar!)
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
                            });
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
                        string title = $"⚔ {b.AttackerRealm.Name} {b.AttackerTotal:N0} vs {b.DefenderRealm.Name} {b.DefenderTotal:N0}";
                        string sub = "实时野战交锋 · 点击放大观战";
                        hud.PinBattleBadge(title, sub, isSiege: false, pt, () => onOpenFieldBattle?.Invoke(cap));
                    }
                }
                for (int i = 0; i < ActiveSieges.Count; i++)
                {
                    var s = ActiveSieges[i];
                    if (nav.TryProjectLocationToScreen(s.Location, out var pt) && camRect.Contains(pt))
                    {
                        var cap = s;
                        string title = $"🔥 {s.CityName}攻城战 · {s.AttackerRealm.Name} {s.AttackerTotal:N0}";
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
                    // Skip if this tile is already an active city siege seat
                    int midTile = cA.task == "attack" && dist >= 0.5f ? tB : tA;
                    int cid = empire.TileCity[midTile];
                    if (cid >= 0 && siegeCityIds.Contains(cid) && empire.Cities[cid].Tile == midTile) continue;

                    paired.Add(cA.id);
                    paired.Add(cB.id);
                    var loc = dist < 0.5f ? TileLocation(tA) : LerpLoc(TileLocation(tA), TileLocation(tB), 0.5f);
                    ActiveFieldBattles.Add(new FieldBattleEncounter
                    {
                        Key = (cA.id << 20) ^ cB.id,
                        Tile = midTile,
                        Location = loc,
                        AttackerRealm = rA,
                        DefenderRealm = rB,
                        AttackerCorps = cA,
                        DefenderCorps = cB,
                        AttackerTotal = Mathf.RoundToInt(cA.strength),
                        DefenderTotal = Mathf.RoundToInt(cB.strength)
                    });
                    break;
                }
            }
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

            const int segs = 8;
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
                pts[i] += ups[i] * (scale * 0.16f);
            }

            Color32 mainCol = task == "attack"
                ? new Color32(226, 74, 58, 255)
                : task == "retreat"
                    ? new Color32(218, 138, 62, 255)
                    : new Color32(236, 198, 96, 255);
            Color32 pulseCol = new Color32(255, 246, 206, 255);

            float halfW = scale * 0.34f;
            float headW = scale * 0.78f;
            float pulse = Mathf.Repeat(time * 0.85f, 1f);

            var verts = new List<Vector3>((segs + 1) * 2 + 3);
            var cols = new List<Color32>((segs + 1) * 2 + 3);
            var tris = new List<int>(segs * 6 + 3);

            int shaftEnd = segs - 1;
            for (int i = 0; i <= shaftEnd; i++)
            {
                Vector3 fwd = i < shaftEnd ? (pts[i + 1] - pts[i]) : (pts[segs] - pts[shaftEnd]);
                if (fwd.sqrMagnitude < 1e-12f) fwd = Vector3.forward;
                Vector3 right = Vector3.Cross(ups[i], fwd).normalized;
                float u = i / (float)shaftEnd;
                float glow = Mathf.Exp(-Mathf.Pow((u - pulse) * 4.5f, 2f));
                Color32 c = Color32.Lerp(mainCol, pulseCol, glow * 0.65f);
                verts.Add(pts[i] - right * halfW);
                verts.Add(pts[i] + right * halfW);
                cols.Add(c); cols.Add(c);
                if (i < shaftEnd)
                {
                    int b = i * 2;
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                    tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
                }
            }

            // Sharp triangular arrowhead at tip
            Vector3 tipFwd = (pts[segs] - pts[shaftEnd]).normalized;
            Vector3 tipRight = Vector3.Cross(ups[segs], tipFwd).normalized;
            int headBase = verts.Count;
            verts.Add(pts[shaftEnd] - tipRight * headW);
            verts.Add(pts[shaftEnd] + tipRight * headW);
            verts.Add(pts[segs] + tipFwd * (scale * 0.35f));
            cols.Add(mainCol); cols.Add(mainCol); cols.Add(pulseCol);
            tris.Add(headBase); tris.Add(headBase + 2); tris.Add(headBase + 1);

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
            Color32 team = new Color32((byte)((rgb >> 16) & 0xff), (byte)((rgb >> 8) & 0xff), (byte)(rgb & 0xff), 255);
            Color32 gold = new Color32(226, 186, 92, 255);
            Color32 pole = new Color32(94, 68, 46, 255);
            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            // Octagonal Heraldic Base Disc + Gold Ring under the representative soldier
            const int sides = 10;
            float rIn = 0.42f, rOut = 0.56f, y = 0.04f;
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * Mathf.PI * 2f / sides;
                float a1 = (k + 1) * Mathf.PI * 2f / sides;
                Vector3 c0 = new Vector3(0f, y, 0f);
                Vector3 i0 = new Vector3(Mathf.Cos(a0) * rIn, y, Mathf.Sin(a0) * rIn);
                Vector3 i1 = new Vector3(Mathf.Cos(a1) * rIn, y, Mathf.Sin(a1) * rIn);
                Vector3 o0 = new Vector3(Mathf.Cos(a0) * rOut, y + 0.01f, Mathf.Sin(a0) * rOut);
                Vector3 o1 = new Vector3(Mathf.Cos(a1) * rOut, y + 0.01f, Mathf.Sin(a1) * rOut);
                int idx = verts.Count;
                verts.Add(c0); verts.Add(i0); verts.Add(i1);
                cols.Add(team); cols.Add(team); cols.Add(team);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                AddQuad(i0, o0, o1, i1, gold);
            }

            // Tall Heraldic Standard Pole & Pennant beside soldier (at x = +0.52)
            float px = 0.52f;
            AddQuad(new Vector3(px - 0.03f, 0.04f, 0f), new Vector3(px + 0.03f, 0.04f, 0f),
                new Vector3(px + 0.03f, 2.35f, 0f), new Vector3(px - 0.03f, 2.35f, 0f), pole);
            // Gold finial
            AddQuad(new Vector3(px - 0.07f, 2.32f, 0f), new Vector3(px + 0.07f, 2.32f, 0f),
                new Vector3(px + 0.04f, 2.50f, 0f), new Vector3(px - 0.04f, 2.50f, 0f), gold);
            // Realm Flag Pennant
            AddQuad(new Vector3(px + 0.03f, 1.52f, 0f), new Vector3(px + 0.84f, 1.62f, 0f),
                new Vector3(px + 0.84f, 2.28f, 0f), new Vector3(px + 0.03f, 2.28f, 0f), team);
            AddQuad(new Vector3(px + 0.03f, 2.20f, 0.01f), new Vector3(px + 0.84f, 2.20f, 0.01f),
                new Vector3(px + 0.84f, 2.28f, 0.01f), new Vector3(px + 0.03f, 2.28f, 0.01f), gold);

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
