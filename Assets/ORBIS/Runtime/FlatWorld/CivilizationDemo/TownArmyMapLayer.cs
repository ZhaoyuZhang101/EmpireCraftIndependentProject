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
    internal sealed partial class TownArmyMapLayer : IDisposable
    {
        internal sealed class FieldBattleEncounter
        {
            public long Key;
            public int Tile;
            public EeBattleTheater Theater = EeBattleTheater.Land;
            public PlanetLocation Location;
            public FlatBattleShore Shore;
            public bool CanObserve => Theater != EeBattleTheater.Littoral || Shore != null;
            public Realm AttackerRealm, DefenderRealm;
            public CorpsData AttackerCorps, DefenderCorps;
            public FleetData AttackerFleet, DefenderFleet;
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

        internal sealed class MapRoutState
        {
            public long CorpsId;
            public long BattleKey;
            public Ck3BattleSimulation Battle;
            public Realm LoserRealm;
            public CorpsData LoserCorps;
            public PlanetLocation StartLoc;
            public PlanetLocation TargetLoc;
            public int StartTile;
            public int TargetTile;
            public City TargetCity;
            public float Progress;
            public float Duration;
            public bool EnteredCity;
            public bool Completed;
        }

        sealed class ArmyVisual
        {
            public long CorpsId;
            public string CultureFamily;
            public EeUnitSpec Order;
            public uint RealmRgb;
            public Transform Root;
            public HanTownVillager[] Soldiers;
            public GameObject[] Figures;
            public TownBuildingShadows.Caster[] Shadows;
            public int ActivePhalanxCount;
            public RtsFormationTier LastTier;
            public GameObject BannerGo;
            public MeshFilter BannerFilter;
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
        readonly Material smokeMaterial;
        readonly Mesh routBannerMesh;
        readonly Mesh clashDustMesh;
        readonly Mesh clashFlashMesh;
        readonly List<GameObject> clashVfxPool = new List<GameObject>();
        int clashVfxCursor;
        readonly Dictionary<long, ArmyVisual> visuals = new Dictionary<long, ArmyVisual>();
        readonly List<long> staleIds = new List<long>();
        readonly List<(Realm realm, CorpsData corps, int tile)> activeCorps = new List<(Realm, CorpsData, int)>();
        readonly Dictionary<int, int> tileSlotCounts = new Dictionary<int, int>();
        readonly Dictionary<int, int> tileSlotCursor = new Dictionary<int, int>();
        readonly Dictionary<long, FieldBattleEncounter> encountersByKey = new Dictionary<long, FieldBattleEncounter>();
        readonly Dictionary<long, MapRoutState> activeRouts = new Dictionary<long, MapRoutState>();

        public readonly List<FieldBattleEncounter> ActiveFieldBattles = new List<FieldBattleEncounter>();
        public readonly List<SiegeBattleEncounter> ActiveSieges = new List<SiegeBattleEncounter>();
        public int VisibleArmyCount { get; private set; }
        public int ActiveMapClashCount { get; private set; }
        public long SelectedCorpsId { get; set; } = -1;
        public long HoveredCorpsId { get; private set; } = -1;
        public long ForcedHoverCorpsId { get; set; } = -1;
        public long InspectedFieldBattleKey { get; set; } = -1;

        public bool TryGetRoutState(long corpsId, out MapRoutState state) =>
            activeRouts.TryGetValue(corpsId, out state);

        public bool TryGetInspectedFieldBattle(out FieldBattleEncounter encounter)
        {
            encounter = null;
            if (InspectedFieldBattleKey < 0) return false;
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
                if (ActiveFieldBattles[i].Key == InspectedFieldBattleKey) { encounter = ActiveFieldBattles[i]; return true; }
            return encountersByKey.TryGetValue(InspectedFieldBattleKey, out encounter) && encounter?.Ck3Sim != null;
        }

        /// <summary>
        /// Advances all NON-observed field battles via the numerical phase engine, triggers defeated-army routs
        /// (retreating away from battle and into nearby friendly cities), and syncs live CorpsData on the map!
        /// </summary>
        public void TickBackgroundCk3Battles(EmpireWorld empire, float dt, bool advancing)
        {
            for (int i = ActiveFieldBattles.Count - 1; i >= 0; i--)
            {
                var b = ActiveFieldBattles[i];
                var sim = b.Ck3Sim;
                if (sim == null || sim.ObservedInRts) continue;
                if (!sim.IsFinished && (!b.AttackerRealm.Alive || !b.DefenderRealm.Alive || !b.AttackerRealm.IsAtWarWith(b.DefenderRealm)))
                {
                    sim.ReleaseFleets(b.AttackerFleet, b.DefenderFleet);
                    encountersByKey.Remove(b.Key);
                    ActiveFieldBattles.RemoveAt(i);
                    continue;
                }
                if (!sim.IsFinished && advancing && dt > 0f) sim.Tick(dt);
                if (sim.IsFinished)
                {
                    EnsureDefeatedRoutStarted(empire, b);
                    ActiveFieldBattles.RemoveAt(i);
                }
                else SyncCk3ToEncounterAndCorps(b);
            }
            TickActiveRouts(dt, advancing);
        }

        public void EnsureDefeatedRoutStarted(EmpireWorld empire, FieldBattleEncounter b)
        {
            if (b?.Ck3Sim == null || !b.Ck3Sim.IsFinished || b.Ck3Sim.AftermathApplied) return;
            var sim = b.Ck3Sim;
            SyncCk3ToEncounterAndCorps(b);
            if (!sim.ApplyCampaignOutcome(b.AttackerCorps, b.AttackerFleet, b.DefenderCorps, b.DefenderFleet)) return;
            bool atkWon = sim.WinnerSide == 0;
            var winnerRealm = atkWon ? b.AttackerRealm : b.DefenderRealm;
            var loserRealm = atkWon ? b.DefenderRealm : b.AttackerRealm;
            var winnerCorps = atkWon ? b.AttackerCorps : b.DefenderCorps;
            var loserCorps = atkWon ? b.DefenderCorps : b.AttackerCorps;
            if (loserCorps == null || loserRealm == null) return;
            int winnerTile = winnerCorps != null && winnerCorps.zone_id >= 0 ? winnerCorps.zone_id : b.Tile;
            FindRetreatTarget(empire, loserRealm, loserCorps, b.Tile, winnerTile, out int retreatTile, out City retreatCity);

            loserCorps.target_zone_id = retreatTile;
            loserCorps.march_progress = 0.05f;
            if (winnerCorps != null && winnerCorps.task == "attack")
            {
                winnerCorps.task = "defend";
                winnerCorps.target_zone_id = -1;
                winnerCorps.march_progress = 0f;
            }

            var startLoc = b.Location;
            var targetLoc = TileLocation(retreatTile);
            float sepTiles = (float)(TownRoadNetwork.Separation(startLoc, targetLoc) / Math.Max(1e-5, tileAngle));
            float duration = Mathf.Clamp(2.8f + sepTiles * 0.42f, 3.6f, 6.4f);

            activeRouts[loserCorps.id] = new MapRoutState
            {
                CorpsId = loserCorps.id,
                BattleKey = b.Key,
                Battle = sim,
                LoserRealm = loserRealm,
                LoserCorps = loserCorps,
                StartLoc = startLoc,
                TargetLoc = targetLoc,
                StartTile = b.Tile,
                TargetTile = retreatTile,
                TargetCity = retreatCity,
                Progress = 0f,
                Duration = duration,
                EnteredCity = false,
                Completed = false
            };

            int aLoss = Math.Max(0, sim.Attacker.InitialSoldiers - sim.Attacker.AliveSoldiers);
            int dLoss = Math.Max(0, sim.Defender.InitialSoldiers - sim.Defender.AliveSoldiers);
            string destText = retreatCity != null ? $"溃逃撤向{retreatCity.Name}城内" : "溃逃撤离战区";
            sim.SetAftermathNote($"会战落幕：{winnerRealm.Name}大获全胜！{loserRealm.Name}残部{destText}（攻损{aLoss} / 守损{dLoss}）");
        }

        void TickActiveRouts(float dt, bool advancing)
        {
            if (activeRouts.Count == 0) return;
            foreach (var rout in activeRouts.Values)
            {
                if (rout.Completed || rout.LoserCorps == null) continue;
                if (advancing && dt > 0f)
                    rout.Progress = Mathf.Min(1f, rout.Progress + dt / Math.Max(0.5f, rout.Duration));

                rout.LoserCorps.task = "retreat";
                rout.LoserCorps.target_zone_id = rout.TargetTile;
                rout.LoserCorps.march_progress = rout.Progress;

                if (rout.Progress >= 1f)
                {
                    rout.Completed = true;
                    rout.LoserCorps.zone_id = rout.TargetTile;
                    rout.LoserCorps.target_zone_id = -1;
                    rout.LoserCorps.march_progress = 0f;
                    rout.LoserCorps.task = "reserve";
                    if (rout.TargetCity != null && rout.TargetCity.Alive)
                    {
                        rout.LoserCorps.home_city_id = rout.TargetCity.Id;
                        rout.EnteredCity = true;
                        if (rout.Battle != null)
                        {
                            var sim = rout.Battle;
                            var winName = sim.WinnerSide == 0 ? sim.Attacker.RealmName : sim.Defender.RealmName;
                            int aLoss = Math.Max(0, sim.Attacker.InitialSoldiers - sim.Attacker.AliveSoldiers);
                            int dLoss = Math.Max(0, sim.Defender.InitialSoldiers - sim.Defender.AliveSoldiers);
                            sim.SetAftermathNote($"会战落幕：{winName}大获全胜！{rout.LoserRealm.Name}残部已逃入{rout.TargetCity.Name}城内固守（攻损{aLoss} / 守损{dLoss}）");
                        }
                    }
                }
            }
        }

        void FindRetreatTarget(EmpireWorld empire, Realm loser, CorpsData corps, int battleTile, int winnerTile, out int targetTile, out City targetCity)
        {
            targetCity = null;
            targetTile = battleTile;
            int w = map.Width, h = map.Height;
            int bx = battleTile % w, by = battleTile / w;

            // Priority 1: Nearest living friendly city to flee into for shelter!
            if (empire != null && loser != null && loser.Cities != null)
            {
                float bestDist = float.MaxValue;
                City best = null;
                for (int i = 0; i < loser.Cities.Count; i++)
                {
                    var c = loser.Cities[i];
                    if (c == null || !c.Alive || c.Tile < 0 || c.Tile >= map.Count || c.Tile == battleTile) continue;
                    int cx = c.Tile % w, cy = c.Tile / w;
                    int dx = Math.Abs(cx - bx);
                    if (dx > w / 2) dx = w - dx;
                    int dy = Math.Abs(cy - by);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < bestDist && d <= 26f)
                    {
                        bestDist = d;
                        best = c;
                    }
                }
                if (best != null)
                {
                    targetCity = best;
                    targetTile = best.Tile;
                    return;
                }
            }

            // Priority 2: Walkable land tile 3..5 tiles away from the battle in the direction opposite the winner!
            int wx = winnerTile % w, wy = winnerTile / w;
            float ax = bx - wx, ay = by - wy;
            if (Mathf.Abs(ax) > w * 0.5f) ax = ax > 0 ? ax - w : ax + w;
            if (ax * ax + ay * ay < 0.01f) { ax = -1f; ay = -0.35f; }
            float len = Mathf.Sqrt(ax * ax + ay * ay);
            ax /= len; ay /= len;

            float bestScore = -1f;
            int bestTile = battleTile;
            for (int r = 5; r >= 2; r--)
            {
                for (int step = 0; step < 12; step++)
                {
                    float ang = (step == 0 ? 0f : ((step & 1) == 1 ? 1f : -1f) * ((step + 1) / 2) * 0.45f);
                    float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    float dx = ax * ca - ay * sa;
                    float dy = ax * sa + ay * ca;
                    int tx = ((bx + Mathf.RoundToInt(dx * r)) % w + w) % w;
                    int ty = Mathf.Clamp(by + Mathf.RoundToInt(dy * r), 1, h - 2);
                    int idx = ty * w + tx;
                    if (idx == battleTile || !map.Walkable(idx)) continue;
                    float align = dx * ax + dy * ay;
                    float score = r * 1.4f + align * 2.2f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestTile = idx;
                    }
                }
            }
            targetTile = bestTile;
        }

        public static void SyncCk3ToEncounterAndCorps(FieldBattleEncounter b)
        {
            if (b?.Ck3Sim == null || b.Ck3Sim.AftermathApplied) return;
            var sim = b.Ck3Sim;
            b.AttackerTotal = sim.Attacker.AliveSoldiers;
            b.DefenderTotal = sim.Defender.AliveSoldiers;
            if (b.AttackerCorps != null)
            {
                b.AttackerCorps.strength = Math.Max(0f, sim.Attacker.AliveSoldiers);
                b.AttackerCorps.org = Mathf.Clamp(sim.Attacker.Morale, 0f, 100f);
            }
            if (b.DefenderCorps != null)
            {
                b.DefenderCorps.strength = Math.Max(0f, sim.Defender.AliveSoldiers);
                b.DefenderCorps.org = Mathf.Clamp(sim.Defender.Morale, 0f, 100f);
            }
            sim.Attacker.SynchronizeFleet(b.AttackerFleet);
            sim.Defender.SynchronizeFleet(b.DefenderFleet);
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
            RtsArmType arm = EeBattlefieldModels.ArmFor(vis.Order);
            int strength = Math.Max(1, Mathf.RoundToInt(corps.strength));
            int full = Math.Max(strength, Mathf.RoundToInt(corps.full));
            var spec = RtsFormationSpec.ForArmyStrength(strength, arm);
            formationName = spec.DisplayName;
            bool inBattle = IsInFieldBattle(corps.id);
            bool routingNow = activeRouts.TryGetValue(corps.id, out var rt) && !rt.Completed;
            bool inCityShelter = rt != null && rt.Completed && rt.EnteredCity && corps.zone_id == rt.TargetTile;
            taskLabel = routingNow ? (rt.TargetCity != null ? $"溃逃入{rt.TargetCity.Name}" : "溃逃撤离")
                : inCityShelter ? $"逃入{rt.TargetCity.Name}固守"
                : inBattle ? "野战激战中"
                : corps.task == "attack" ? "进攻敌阵"
                : corps.task == "march" ? "全军行军"
                : corps.task == "retreat" ? "溃退撤离"
                : corps.task == "defend" ? "布防警戒" : "原地驻防";
            unit = RtsUnit.Create((int)(corps.id & 0x7fffffff), 0, arm, $"{realm.Name} 第{Math.Max(1, corps.serial)}军",
                realm.Name, vis.CultureFamily, vis.RealmRgb, full, 0f, 0f, corps.id, realm.Id);
            unit.EeSpec = vis.Order;
            unit.Domain = vis.Order.Domain;
            unit.EpochTier = vis.Order.EpochTier;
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
            var smokeShader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownBattleSmoke");
            smokeMaterial = smokeShader ? new Material(smokeShader) { hideFlags = HideFlags.DontSave } : glintMaterial;
            routBannerMesh = BuildMapRoutBannerMesh();
            clashDustMesh = TownArchitecture.BattleDust();
            clashFlashMesh = TownArchitecture.VolleyFlash();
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
                if (!b.CanObserve) continue;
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
            ActiveSieges.Clear();
            VisibleArmyCount = 0;
            ActiveMapClashCount = 0;
            clashVfxCursor = 0;

            if (empire == null || !nav || !camera || suppressForCloseView)
            {
                HideAll();
                return;
            }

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
            CollectActiveFleets(empire);

            // 2. Detect active Siege Battles, Land Field Battles, Naval Battles & Land-vs-Sea Littoral Battles
            DetectBattles(empire);
            DetectNavalAndLittoralBattles(empire);

            // Never render army tokens, 3D soldiers, fleets or battle badges on the 3D Globe view.
            if (!nav.IsFlat)
            {
                HideAll();
                return;
            }

            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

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

                // Determine battle clash or active post-battle rout state!
                bool inFieldBattle = TryGetFieldBattleForCorps(corps.id, out var clashEnc, out bool isClashAttacker);
                bool isRouting = activeRouts.TryGetValue(corps.id, out var rout) && !rout.Completed;
                bool shelteredInCity = rout != null && rout.Completed && rout.EnteredCity && corps.zone_id == rout.TargetTile;

                // Normal human scale matching real town residents, with readability floor when far out
                float ppt = Mathf.Max(8f, nav.PixelsPerTile);
                float humanScale = tileAngle / 65f;
                float worldScale = nav.IsGlobe
                    ? Mathf.Clamp(0.0065f * (nav.Distance - 0.72f), 0.0032f, 0.0115f)
                    : Mathf.Clamp(tileAngle * (9.5f / ppt), humanScale, tileAngle * 0.088f);

                var order = MapCorpsOrder(corps);
                RtsArmType arm = EeBattlefieldModels.ArmFor(order);
                int strengthInt = Math.Max(1, Mathf.RoundToInt(corps.strength));
                var phalanx = RtsFormationSpec.ForArmyStrength(strengthInt, arm);

                var loc = baseLoc;
                float headingDeg = 0f;
                bool activeClashMelee = false;

                if (isRouting)
                {
                    // Dramatic post-battle rout sprint: break away from battle seam toward friendly city / safe tile!
                    float u = rout.Progress;
                    float eased = 1f - Mathf.Pow(1f - u, 1.55f); // frantic burst right after breaking!
                    loc = LerpLoc(rout.StartLoc, rout.TargetLoc, eased);
                    targetLoc = rout.TargetLoc;
                    hasTarget = true;
                    headingDeg = BearingDeg(loc, rout.TargetLoc);
                }
                else if (inFieldBattle)
                {
                    // Pull BOTH clashing armies/fleets nose-to-nose at the battle center facing each other to fight!
                    int atkTile = clashEnc.AttackerCorps != null ? clashEnc.AttackerCorps.zone_id
                        : (clashEnc.AttackerFleet != null ? EeCityMilitarySystem.GetFleetSeaTile(empire, clashEnc.AttackerRealm, clashEnc.AttackerFleet) : clashEnc.Tile);
                    int defTile = clashEnc.DefenderCorps != null ? clashEnc.DefenderCorps.zone_id
                        : (clashEnc.DefenderFleet != null ? EeCityMilitarySystem.GetFleetSeaTile(empire, clashEnc.DefenderRealm, clashEnc.DefenderFleet) : clashEnc.Tile);
                    var atkBase = TileLocation((uint)atkTile < (uint)map.Count ? atkTile : clashEnc.Tile);
                    var defBase = TileLocation((uint)defTile < (uint)map.Count ? defTile : clashEnc.Tile);
                    float clashBearing = BearingDeg(atkBase, defBase);
                    if (TownRoadNetwork.Separation(atkBase, defBase) < tileAngle * 0.05) clashBearing = 90f;

                    var phase = clashEnc.Ck3Sim?.Phase ?? Ck3BattlePhase.EarlyBattle;
                    activeClashMelee = phase != Ck3BattlePhase.Maneuver;
                    float halfDepthRad = worldScale * (phalanx.Rows * phalanx.DepthSpacing * 0.5f + 0.75f);
                    float baseStandoff = phase == Ck3BattlePhase.Maneuver
                        ? Mathf.Max(halfDepthRad * 1.45f, tileAngle * 0.22f)
                        : Mathf.Max(halfDepthRad * 1.02f, tileAngle * 0.095f);
                    // Rhythmic push-and-lunge press right across the battle line during active clash!
                    float surge = activeClashMelee
                        ? Mathf.Sin(time * 5.6f + (isClashAttacker ? 0f : 2.25f)) * worldScale * 0.42f
                        : Mathf.Sin(time * 2.2f) * worldScale * 0.14f;
                    float distFromCenter = Math.Max(halfDepthRad * 0.72f, baseStandoff - surge);

                    float offsetBearing = isClashAttacker ? clashBearing + 180f : clashBearing;
                    loc = OffsetByBearing(clashEnc.Location, offsetBearing, distFromCenter);
                    headingDeg = isClashAttacker ? clashBearing : clashBearing + 180f;
                    ActiveMapClashCount++;
                }
                else
                {
                    // Interpolate slight progress toward target tile while marching
                    if (hasTarget && corps.march_progress > 0.02f && (corps.task == "march" || corps.task == "attack" || corps.task == "retreat"))
                    {
                        float frac = Mathf.Clamp(corps.march_progress * 0.42f, 0f, 0.42f);
                        loc = LerpLoc(baseLoc, targetLoc, frac);
                    }

                    // Separate stacked armies slightly on the same tile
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

                    if (hasTarget)
                        headingDeg = BearingDeg(loc, targetLoc);
                    else if (corps.previous_zone_id >= 0 && corps.previous_zone_id != tile && (uint)corps.previous_zone_id < (uint)map.Count)
                        headingDeg = BearingDeg(TileLocation(corps.previous_zone_id), loc);
                }

                if (TownRoadNetwork.Separation(center, loc) > visibleRadius + tileAngle * 6f) continue;

                // Position on planet surface (supports both Local Surface & Globe!)
                if (!TryPlaceOnMap(nav, loc, out Vector3 worldPos, out Quaternion surfaceRot, out Vector3 radialUp))
                    continue;
                Vector3 scr = camera.WorldToScreenPoint(worldPos);
                if (scr.z <= 0f || !expandedRect.Contains(scr)) continue;

                VisibleArmyCount++;
                var vis = EnsureVisual(realm, corps, order);
                vis.SeenThisFrame = true;
                vis.LastRealm = realm;
                vis.LastCorps = corps;

                Quaternion facingRot = surfaceRot * Quaternion.Euler(0f, headingDeg, 0f);
                if (!vis.Root.gameObject.activeSelf) vis.Root.gameObject.SetActive(true);
                float cityShrink = shelteredInCity ? 0.84f : 1f;
                vis.Root.SetPositionAndRotation(worldPos + radialUp * (worldScale * 0.025f), facingRot);
                vis.Root.localScale = Vector3.one * (worldScale * cityShrink);

                int showModels = Mathf.Clamp(phalanx.ModelCount, 1, vis.Figures.Length);
                vis.ActivePhalanxCount = showModels;
                vis.LastTier = phalanx.Tier;

                bool marching = !inFieldBattle && (isRouting || (hasTarget && (corps.task == "march" || corps.task == "attack" || corps.task == "retreat")));
                var geographic = PlanetCoordinateSystem.SurfaceNormal(loc);
                var geoUp = new Vector3((float)geographic.X, (float)geographic.Y, (float)geographic.Z);
                for (int s = 0; s < vis.Figures.Length; s++)
                {
                    var figure = vis.Figures[s];
                    if (s >= showModels)
                    {
                        if (figure.activeSelf) figure.SetActive(false);
                        continue;
                    }
                    if (!figure.activeSelf) figure.SetActive(true);
                    int slot = showModels < phalanx.ModelCount && showModels > 1
                        ? Mathf.RoundToInt(s * (phalanx.ModelCount - 1f) / (showModels - 1)) : s;
                    phalanx.SlotOffset(slot, out float lat, out float dep);
                    float extraYaw = 0f;

                    if (isRouting)
                    {
                        // Panicked scattered fleeing formation: weave sideways & trail stragglers backward!
                        uint h = (uint)(corps.id * 73856093L ^ (s + 1) * 19349663L);
                        float r1 = ((h & 0x3FFu) / 1023f) * 2f - 1f;
                        float r2 = (((h >> 10) & 0x3FFu) / 1023f);
                        float weave = Mathf.Sin(time * (6.2f + r2 * 2.5f) + s * 1.9f) * 0.34f;
                        lat += r1 * 0.92f + weave;
                        dep -= r2 * 1.25f;
                        extraYaw = r1 * 26f + weave * 38f;
                    }
                    else if (inFieldBattle)
                    {
                        // Live nose-to-nose combat: front ranks lunge & swing weapons against the opposing army!
                        float strikeCycle = Mathf.Sin(time * 7.2f + s * 1.37f + (isClashAttacker ? 0f : 1.9f));
                        float lungeFwd = activeClashMelee ? strikeCycle * 0.28f : strikeCycle * 0.08f;
                        float sidestep = activeClashMelee ? Mathf.Cos(time * 4.8f + s * 2.1f) * 0.12f : 0f;
                        extraYaw = activeClashMelee ? strikeCycle * 16f : 0f;
                        lat += sidestep;
                        dep += lungeFwd;
                    }
                    float flightHeight = vis.Order.Domain == EeDomain.Air ? 1.42f : 0f;
                    figure.transform.SetLocalPositionAndRotation(new Vector3(lat, flightHeight, dep), Quaternion.Euler(0f, extraYaw, 0f));
                    if (vis.Soldiers == null)
                    {
                        TownArchitecture.SetBuildProgress(figure, 1f, geoUp);
                        if (shadows != null && !nav.IsGlobe && vis.Order.Domain == EeDomain.Land)
                            shadows.Draw(ref vis.Shadows[s], figure, geoUp, 1f, 1f);
                        continue;
                    }
                    var soldier = vis.Soldiers[s];
                    soldier.SetMapFooting(geoUp, nav.IsAtlas ? surfaceRot * Vector3.forward : Vector3.zero);
                    if (!isRouting && inFieldBattle && activeClashMelee && soldier.GuardRole == TownGuardRole.Infantry &&
                        vis.Order.Trajectory == EeWeaponTrajectory.Melee)
                        soldier.SetWallPose(false, Mathf.Repeat(time * 1.25f + s * 0.27f, 1f));
                    else
                        soldier.SetMotion(isRouting ? 1.85f : inFieldBattle ? (activeClashMelee ? 1.38f : .95f) : marching ? 1f : 0f,
                            !isRouting && inFieldBattle && activeClashMelee);
                    if (shadows != null && !nav.IsGlobe)
                        shadows.DrawResident(ref vis.Shadows[s], soldier, geoUp);
                }

                // Swap standard banner to tattered drooping white rout flag when fleeing!
                float bannerBack = -(phalanx.Rows * phalanx.DepthSpacing * 0.5f + 0.55f);
                vis.BannerGo.transform.localPosition = new Vector3(0f, 0f, bannerBack);
                if (vis.BannerFilter)
                {
                    var wantMesh = isRouting ? routBannerMesh : vis.BannerMesh;
                    if (vis.BannerFilter.sharedMesh != wantMesh) vis.BannerFilter.sharedMesh = wantMesh;
                }
                if (isRouting)
                {
                    float panicSway = Mathf.Sin(time * 10.5f + (corps.id % 13) * 1.3f) * 16f;
                    vis.BannerGo.transform.localRotation = Quaternion.Euler(18f, panicSway, 11f);
                }
                else
                {
                    float battleSway = inFieldBattle ? 12f : 6f;
                    vis.BannerGo.transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * (inFieldBattle ? 6.4f : 3.2f) + (corps.id % 17) * 1.1f) * battleSway, 0f);
                }

                // Trailing dust cloud kicked up behind a sprinting routing column!
                if (isRouting && !nav.IsGlobe)
                {
                    Vector3 backDir = -(facingRot * Vector3.forward);
                    for (int d = 0; d < 2; d++)
                    {
                        float phase = Mathf.Repeat(time * 1.4f + d * 0.5f + (corps.id % 7) * 0.13f, 1f);
                        Vector3 dPos = worldPos + backDir * (worldScale * (1.2f + phase * 2.8f)) + radialUp * (worldScale * (0.35f + phase * 0.7f));
                        EmitClashVfx(clashDustMesh, smokeMaterial, dPos, facingRot * Quaternion.Euler(0f, phase * 90f, 0f),
                            worldScale * Mathf.Sin(phase * Mathf.PI) * 1.15f);
                    }
                }

                Vector3 centerScr = camera.WorldToScreenPoint(vis.Root.position);
                vis.LastScreenPos = centerScr;
                vis.OnScreen = centerScr.z > 0f && camRect.Contains(centerScr);

                // 4. Draw Directional Arrow (retreat arrow into friendly city when routing, march arrow when advancing; hidden during locked melee clash!)
                if (!inFieldBattle && (isRouting || (hasTarget && (corps.task == "march" || corps.task == "attack" || corps.task == "retreat" || corps.task == "defend"))))
                {
                    UpdateDirectionArrow(vis, nav, loc, targetLoc, isRouting ? "retreat" : corps.task, worldScale * 2.2f, time);
                }
                else if (vis.ArrowGo && vis.ArrowGo.activeSelf)
                {
                    vis.ArrowGo.SetActive(false);
                }
            }

            // 5. Draw live 3D weapon-clash sparks & kicked-up battle dust right at the seam between clashing map armies!
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
            {
                var b = ActiveFieldBattles[i];
                if (TownRoadNetwork.Separation(center, b.Location) > visibleRadius + tileAngle * 4f) continue;
                if (!TryPlaceOnMap(nav, b.Location, out Vector3 cPos, out Quaternion cRot, out Vector3 cUp)) continue;
                float ppt = Mathf.Max(8f, nav.PixelsPerTile);
                float wScale = nav.IsGlobe
                    ? Mathf.Clamp(0.0065f * (nav.Distance - 0.72f), 0.0032f, 0.0115f)
                    : Mathf.Clamp(tileAngle * (9.5f / ppt), tileAngle / 65f, tileAngle * 0.088f);
                bool meleeNow = b.Ck3Sim == null || b.Ck3Sim.Phase != Ck3BattlePhase.Maneuver;
                if (!meleeNow) continue;

                Vector3 rightW = cRot * Vector3.right;
                Vector3 fwdW = cRot * Vector3.forward;
                // 3 rhythmic golden clash-spark glints + 2 rising dust puffs across the melee line
                for (int k = 0; k < 3; k++)
                {
                    float p = Mathf.Repeat(time * 2.9f + k * 0.33f + (b.Key % 11) * 0.17f, 1f);
                    if (p > 0.42f) continue;
                    float sideOff = (k - 1) * 1.15f;
                    float flashS = Mathf.Sin((p / 0.42f) * Mathf.PI) * wScale * 0.95f;
                    Vector3 fPos = cPos + fwdW * (sideOff * wScale) + cUp * (wScale * (0.95f + p * 0.6f));
                    EmitClashVfx(clashFlashMesh, glintMaterial, fPos, cRot * Quaternion.Euler(0f, time * 120f + k * 60f, 0f), flashS);
                }
                for (int d = 0; d < 2; d++)
                {
                    float p = Mathf.Repeat(time * 1.15f + d * 0.5f, 1f);
                    float sideOff = (d == 0 ? -0.8f : 0.8f);
                    Vector3 dPos = cPos + fwdW * (sideOff * wScale) + rightW * (Mathf.Sin(time + d) * 0.4f * wScale) + cUp * (wScale * (0.25f + p * 1.35f));
                    EmitClashVfx(clashDustMesh, smokeMaterial, dPos, cRot * Quaternion.Euler(0f, p * 85f + d * 45f, 0f),
                        wScale * Mathf.Sin(p * Mathf.PI) * 1.45f);
                }
            }
            for (int i = clashVfxCursor; i < clashVfxPool.Count; i++)
                if (clashVfxPool[i].activeSelf) clashVfxPool[i].SetActive(false);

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

            // Draw 3D Naval Fleets on Ocean Tiles + Fleet Shields
            DrawFleets(empire, nav, camera, hud, center, visibleRadius, time, showLabels);

            // 6. Pin clickable CK3 Battle & Siege Map Badges (clicking zooms straight into live Total War 3D battle!)
            if (showLabels && hud != null)
            {
                for (int i = 0; i < ActiveFieldBattles.Count; i++)
                {
                    var b = ActiveFieldBattles[i];
                    if (nav.TryProjectLocationToScreen(b.Location, out var pt) && camRect.Contains(pt))
                    {
                        var cap = b;
                        string theaterPrefix = b.Theater == EeBattleTheater.Naval ? "[海战] "
                            : b.Theater == EeBattleTheater.Littoral ? "[陆海战] "
                            : "";
                        string title = $"{theaterPrefix}{b.AttackerRealm.Name} {b.AttackerTotal:N0} vs {b.DefenderRealm.Name} {b.DefenderTotal:N0}";
                        var sim = b.Ck3Sim;
                        string sub;
                        if (sim != null)
                        {
                            string advShort = sim.NetAdvantage > 0 ? $"攻优+{sim.NetAdvantage}"
                                : sim.NetAdvantage < 0 ? $"守优+{-sim.NetAdvantage}" : "均势";
                            sub = $"第{sim.BattleDay}日·{Ck3BattleSimulation.PhaseLabel(sim.Phase)} · {advShort} · 点击进入大战场";
                        }
                        else
                        {
                            sub = "交锋中 · 点击查看态势/进入3D大战场";
                        }
                        hud.PinBattleBadge(title, sub, isSiege: false, pt, () =>
                        {
                            if (InspectedFieldBattleKey == cap.Key && cap.CanObserve)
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
            foreach (var encounter in ActiveFieldBattles)
            {
                if (encounter.AttackerCorps != null) paired.Add(encounter.AttackerCorps.id);
                if (encounter.DefenderCorps != null) paired.Add(encounter.DefenderCorps.id);
            }
            for (int i = 0; i < activeCorps.Count; i++)
            {
                var (rA, cA, tA) = activeCorps[i];
                if (paired.Contains(cA.id)) continue;
                var cellA = empire.CellAt(tA);
                if (cellA == null) continue;
                for (int j = i + 1; j < activeCorps.Count; j++)
                {
                    var (rB, cB, tB) = activeCorps[j];
                    if (FarApart(tA, tB)) continue;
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
                    var terrain = ClassifyTerrain(map, midTile, tA, tB, out bool riverCrossing);
                    ResolveCommander(empire, rA, cA, out string atkCmd, out int atkMartial);
                    ResolveCommander(empire, rB, cB, out string defCmd, out int defMartial);
                    var sim = Ck3BattleSimulation.CreateEeTheaterBattle(
                        empire, key, midTile, terrain, riverCrossing, EeBattleTheater.Land,
                        rA, RealmRgbOf(rA), cA, null, atkCmd, atkMartial,
                        rB, RealmRgbOf(rB), cB, null, defCmd, defMartial);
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

        bool IsInFieldBattle(long corpsId) => TryGetFieldBattleForCorps(corpsId, out _, out _);

        bool TryGetFieldBattleForCorps(long corpsId, out FieldBattleEncounter battle, out bool isAttacker)
        {
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
            {
                var b = ActiveFieldBattles[i];
                if (b.AttackerCorps != null && b.AttackerCorps.id == corpsId) { battle = b; isAttacker = true; return true; }
                if (b.DefenderCorps != null && b.DefenderCorps.id == corpsId) { battle = b; isAttacker = false; return true; }
            }
            battle = null;
            isAttacker = false;
            return false;
        }

        static float BearingDeg(PlanetLocation from, PlanetLocation to)
        {
            var lf = PlanetCoordinateSystem.LocalFrame(from, default, 1);
            var dir = lf.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(to));
            if (dir.X * dir.X + dir.Y * dir.Y <= 1e-10) return 90f;
            return (float)Math.Atan2(dir.X, dir.Y) * Mathf.Rad2Deg;
        }

        static PlanetLocation OffsetByBearing(PlanetLocation origin, float bearingDeg, double radians)
        {
            double rad = bearingDeg * Math.PI / 180.0;
            double dEast = Math.Sin(rad) * radians;
            double dNorth = Math.Cos(rad) * radians;
            double cosLat = Math.Max(0.25, Math.Cos(origin.Latitude));
            return new PlanetLocation(
                origin.Longitude + dEast / cosLat,
                Math.Max(-1.45, Math.Min(1.45, origin.Latitude + dNorth)));
        }

        void EmitClashVfx(Mesh mesh, Material mat, Vector3 pos, Quaternion rot, float scale)
        {
            if (!mesh || !mat || scale <= 1e-6f) return;
            GameObject go;
            if (clashVfxCursor < clashVfxPool.Count)
            {
                go = clashVfxPool[clashVfxCursor++];
            }
            else
            {
                go = new GameObject($"地图交战特效_{clashVfxPool.Count}") { layer = root.gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                clashVfxPool.Add(go);
                clashVfxCursor++;
            }
            var mf = go.GetComponent<MeshFilter>();
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            if (r.sharedMaterial != mat) r.sharedMaterial = mat;
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * scale;
            if (!go.activeSelf) go.SetActive(true);
        }

        ArmyVisual EnsureVisual(Realm realm, CorpsData corps, EeUnitSpec order)
        {
            string family = Names.PeopleOf(realm);
            uint rgb = RealmRgbOf(realm);

            if (visuals.TryGetValue(corps.id, out var v))
            {
                if (v.Order != order || v.CultureFamily != family || v.RealmRgb != rgb)
                    EquipMapFigures(v, order, family, rgb);
                return v;
            }

            var holder = TownDemoView.Child(root, $"军团方阵_{realm.Name}_{corps.id}");

            // Compact Heraldic Standard Flagpole behind the phalanx
            var bannerMesh = BuildBannerAndPedestalMesh(rgb);
            var bannerGo = new GameObject("军旗") { layer = root.gameObject.layer };
            bannerGo.transform.SetParent(holder, false);
            var bannerFilter = bannerGo.AddComponent<MeshFilter>();
            bannerFilter.sharedMesh = bannerMesh;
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
                RealmRgb = rgb,
                Root = holder,
                BannerGo = bannerGo,
                BannerFilter = bannerFilter,
                BannerMesh = bannerMesh,
                ArrowGo = arrowGo,
                ArrowMesh = arrowMesh
            };
            EquipMapFigures(v, order, family, rgb);
            visuals[corps.id] = v;
            return v;
        }

        // Drawing a strategic marker must never commission a design. Older corps may
        // have only their legacy arm until the simulation issues their first equipment.
        internal static EeUnitSpec MapCorpsOrder(CorpsData corps)
        {
            var line = EeCityMilitarySystem.ResolveLineForCorps(corps);
            var kit = corps.ee_equipment;
            EeUnitSpec Read(int index)
            {
                int encoded = kit != null && index < kit.Length ? kit[index] : 0;
                if (encoded <= 0 || encoded > EeUnitCatalog.All.Count) return null;
                var design = EeUnitCatalog.Get((EeUnitId)(encoded - 1));
                return (int)design.Line == index ? design : null;
            }
            var primary = Read((int)line);
            if (primary != null) return primary;
            if (kit != null)
                for (int n = 0; n < kit.Length; n++)
                {
                    var issued = Read(n);
                    if (issued != null) return issued;
                }
            if (corps.arm >= 0)
                foreach (var candidate in EeUnitCatalog.LineSpecs(line))
                    if ((int)EeUnitCatalog.ToLegacyCorpsArm(candidate) == corps.arm) return candidate;
            return EeUnitCatalog.Get(EeUnitId.Clubman);
        }

        void EquipMapFigures(ArmyVisual v, EeUnitSpec order, string family, uint rgb)
        {
            if (v.RealmRgb != rgb)
            {
                var oldBanner = v.BannerMesh;
                v.BannerMesh = BuildBannerAndPedestalMesh(rgb);
                v.BannerFilter.sharedMesh = v.BannerMesh;
                UnityEngine.Object.Destroy(oldBanner);
            }
            bool machine = EeBattlefieldModels.UsesVehicleOrShipMesh(order);
            bool reuse = v.Figures != null && (v.Soldiers == null) == machine && (machine || family == v.CultureFamily);
            if (!reuse)
            {
                if (v.Figures != null)
                    foreach (var fig in v.Figures) { fig.SetActive(false); UnityEngine.Object.Destroy(fig); }
                int count = machine ? 4 : MaxPhalanxModels;
                v.Figures = new GameObject[count];
                v.Soldiers = machine ? null : new HanTownVillager[count];
                v.Shadows = new TownBuildingShadows.Caster[count];
            }
            var mesh = machine ? mapModels.Get(order, rgb, true) : null;
            for (int i = 0; i < v.Figures.Length; i++)
            {
                if (machine)
                {
                    if (reuse) v.Figures[i].GetComponent<MeshFilter>().sharedMesh = mesh;
                    else v.Figures[i] = TownArchitecture.FortModel(v.Root, order.Name, mesh);
                    v.Shadows[i].Source = null;
                }
                else
                {
                    if (!reuse)
                    {
                        v.Soldiers[i] = HanTownVillager.Create(v.Root, (int)((v.CorpsId * 17 + i) & 0x7fff),
                            family, (int)(v.CorpsId ^ (0x51a7 + i * 37)));
                        v.Figures[i] = v.Soldiers[i].gameObject;
                    }
                    v.Soldiers[i].SetEpochUniform(order);
                }
                v.Figures[i].name = $"{order.Name}_{i + 1}";
                if (!reuse) v.Figures[i].SetActive(false);
            }
            v.Order = order;
            v.CultureFamily = family;
            v.RealmRgb = rgb;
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

            var mesh = new Mesh { name = "MapArmyBanner" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BuildMapRoutBannerMesh()
        {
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
            Color32 pole = new Color32(102, 74, 52, 255);
            Color32 clothHi = new Color32(252, 248, 240, 255);
            Color32 clothShade = new Color32(204, 196, 184, 255);
            float px = 0.42f;
            Q(new Vector3(px - 0.03f, 0.04f, 0f), new Vector3(px + 0.03f, 0.04f, 0f), new Vector3(px + 0.025f, 2.55f, 0f), new Vector3(px - 0.025f, 2.55f, 0f), pole, pole, pole, pole);
            Q(new Vector3(px, 0.04f, -0.03f), new Vector3(px, 0.04f, 0.03f), new Vector3(px, 2.55f, 0.025f), new Vector3(px, 2.55f, -0.025f), pole, pole, pole, pole);
            // Drooping tattered white rout pennant (溃逃白旗)
            Q(new Vector3(px + 0.03f, 1.72f, 0f), new Vector3(px + 0.78f, 1.54f, 0.10f), new Vector3(px + 0.78f, 2.40f, 0.10f), new Vector3(px + 0.03f, 2.52f, 0f), clothShade, clothHi, clothHi, clothShade);
            T(new Vector3(px + 0.78f, 2.04f, 0.10f), new Vector3(px + 1.28f, 2.22f, -0.04f), new Vector3(px + 0.78f, 2.40f, 0.10f), clothHi, clothShade, clothHi);
            T(new Vector3(px + 0.78f, 1.54f, 0.10f), new Vector3(px + 1.20f, 1.38f, 0.03f), new Vector3(px + 0.78f, 1.94f, 0.10f), clothShade, clothHi, clothShade);

            var m = new Mesh { name = "MapRoutBanner" };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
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
            foreach (var v in visuals.Values) { v.SeenThisFrame = false; v.OnScreen = false; }
            foreach (var fv in fleetVisuals.Values) fv.SeenThisFrame = false;
            VisibleArmyCount = 0;
            VisibleFleetCount = 0;
            HoveredCorpsId = -1;
        }

        public void Dispose()
        {
            foreach (var encounter in ActiveFieldBattles)
                encounter.Ck3Sim?.ReleaseFleets(encounter.AttackerFleet, encounter.DefenderFleet);
            ActiveFieldBattles.Clear();
            foreach (var v in visuals.Values)
            {
                if (v.BannerMesh) UnityEngine.Object.Destroy(v.BannerMesh);
                if (v.ArrowMesh) UnityEngine.Object.Destroy(v.ArrowMesh);
                if (v.ArrowGo) UnityEngine.Object.Destroy(v.ArrowGo);
                if (v.Root) UnityEngine.Object.Destroy(v.Root.gameObject);
            }
            visuals.Clear();
            DisposeFleets();
            foreach (var g in clashVfxPool) if (g) UnityEngine.Object.Destroy(g);
            clashVfxPool.Clear();
            if (routBannerMesh) UnityEngine.Object.Destroy(routBannerMesh);
            if (smokeMaterial && smokeMaterial != glintMaterial) UnityEngine.Object.Destroy(smokeMaterial);
            if (glintMaterial) UnityEngine.Object.Destroy(glintMaterial);
            if (root) UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
