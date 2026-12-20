#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EmpireCraft.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation for:
    ///   1) Coastal / Island terrain-adaptive cities (因地制宜 · 沿岸拍墙):
    ///      - Real ocean-edge city hugging the true shoreline with battered stone seawalls,
    ///        seaward timber harbor piers + lanterns + moored coastal boats, and asymmetric inland growth.
    ///   2) Suburban farmsteads (城郊农庄):
    ///      - Era 3 metropolis surrounded by fenced wheat/rice paddy/vegetable/orchard farmsteads,
    ///        dry-land ring lanes & spur lanes, farmhouses, haystacks, and animated farmers & farm children.
    /// </summary>
    [InitializeOnLoad]
    public static class CoastalAndFarmsteadValidation
    {
        const string Flag = "CoastalFarmVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static CoastalAndFarmsteadValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        [MenuItem("ORBIS/Validation/Coastal Seawalls & Farmsteads")]
        public static void Run()
        {
            string outDir = Arg("-ecCoastalOut") ?? Path.GetFullPath("ValidationOutput/CoastalAndFarmsteads");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        static int stage, waitFrames, lastFrame = -1, failures, unityErrors;
        static double playStartedAt = -1;
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static TownSite islandSite, bayPortSite, inlandSite;
        static TownSettlement islandTown, bayPortTown, inlandTown;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add($"UNITY_{type}: {condition}");
            }
        }

        static void Check(bool cond, string label)
        {
            if (cond) lines.Add("PASS: " + label);
            else { failures++; lines.Add("FAIL: " + label); }
        }

        static T Get<T>(object obj, string name) =>
            (T)obj.GetType().GetField(name, Private).GetValue(obj);

        static int CountBits(uint m)
        {
            int c = 0;
            while (m != 0) { c += (int)(m & 1u); m >>= 1; }
            return c;
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!EditorApplication.isPlaying) return;
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - playStartedAt > 180.0)
            {
                failures++;
                lines.Add($"TIMEOUT at stage={stage}");
                Finish(outDir, 1);
                return;
            }
            if (waitFrames > 0) { waitFrames--; return; }

            try
            {
                var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
                if (!app) return;
                var nav = app.Navigation;
                var cam = Get<Camera>(app, "viewCamera");
                var demo = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>();

                switch (stage)
                {
                    case 0:
                    {
                        var core = EmpireWorld.Current;
                        if (core == null || core.Cities.Count < 2 || demo == null || demo.DemonstrationSite == null || !nav || !cam)
                            return;

                        SetupTargets(app, nav, demo, core);
                        stage = 1;
                        waitFrames = 16;
                        break;
                    }
                    case 1:
                    {
                        // Shot 1: Real Island Fortress overview showing shoreline-hugging seawalls (海岛城·环岸筑垣)
                        if (demo.DetailView == null || demo.DetailView.Site.Key != islandSite.Key)
                        {
                            FocusTownSunlit(app, nav, islandSite, islandTown, 760f);
                            waitFrames = 8;
                            return;
                        }
                        var r2 = islandTown.ExpansionRings[0];
                        var r3 = islandTown.ExpansionRings[1];
                        int shore3 = CountBits(r3.ShoreSectionMask);
                        int water3 = CountBits(r3.ShoreSectionMask | r3.RiverSectionMask);
                        int islandReclaimed = islandTown.CountCompletedReclaimedLots();
                        lines.Add($"ISLAND: name={islandSite.Name} archetype={islandTown.TerrainArchetype}({islandTown.TerrainArchetypeLabel}) standingWalls={islandTown.ActiveWallEraCount} demolishedMask={islandTown.DemolishedWallMask} reclaimed={islandReclaimed} area={islandTown.InternalAreaSqM:F0}m2 shore3={shore3} water3={water3} dry3={r3.DryFraction:P0}");
                        Check(islandTown.InnerWallCleared && islandTown.ActiveWallEraCount <= 2,
                            $"Land-scarce island automatically demolished inner wall to reclaim space (standingWalls={islandTown.ActiveWallEraCount}, demolishedMask={islandTown.DemolishedWallMask})");
                        Check(islandTown.FortificationBlockMask == 0u, "Demolished Era 1 inner wall cleared A* collision barriers");
                        Check(islandReclaimed >= 4, $"Island built reclaimed infill buildings along cleared inner wall ({islandReclaimed} reclaimed)");
                        Check(water3 >= 10, $"Island city marked perimeter seawall sections ({water3} waterfront sections)");
                        Check(r3.DryFraction >= 0.85f, $"Shoreline hugging preserved continuous island seawalls ({r3.DryFraction:P0} sections rendered)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_island_fortress_overview.png"));

                        // Aim close-up directly at a seaward gate/harbor pier!
                        Vector2 focusOffset = FindWaterfrontFocus(r3, r2);
                        nav.BeginTownView(islandSite.Offset(focusOffset), 1380f, app.CalendarDay);
                        stage = 2;
                        waitFrames = 14;
                        break;
                    }
                    case 2:
                    {
                        // Shot 2: Close-up on Coastal Seawall & Sea-Gate Harbor Pier (防浪岸墙 + 水门木栈桥码头 + 泊岸艚船)
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_island_seawall_pier_closeup.png"));

                        // Switch to Real Coastal Bay Port City (seawalls on the sea side + inland sprawl & farms on land!)
                        FocusTownSunlit(app, nav, bayPortSite, bayPortTown, 520f);
                        stage = 3;
                        waitFrames = 16;
                        break;
                    }
                    case 3:
                    {
                        var br3 = bayPortTown.ExpansionRings[1];
                        int bShore = CountBits(br3.ShoreSectionMask);
                        lines.Add($"COASTAL_PORT: name={bayPortSite.Name} archetype={bayPortTown.TerrainArchetype}({bayPortTown.TerrainArchetypeLabel}) shore3={bShore} dry3={br3.DryFraction:P0} farms={bayPortTown.ActiveFarmsteadCount}/{bayPortTown.Farmsteads.Length}");
                        Check(bayPortTown.TerrainArchetype == TownTerrainArchetype.Coastal && bShore >= 2 && bayPortTown.ActiveFarmsteadCount >= 4,
                            $"Coastal port city combined shoreline seawalls ({bShore} shore sections) with inland farmsteads ({bayPortTown.ActiveFarmsteadCount} farms)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_coastal_port_seawall_and_farms.png"));

                        // Switch to Inland Metropolis for Era 3 Suburban Farmsteads validation (wide enough to frame full farm ring!)
                        FocusTownSunlit(app, nav, inlandSite, inlandTown, 450f);
                        stage = 4;
                        waitFrames = 16;
                        break;
                    }
                    case 4:
                    {
                        // Shot 4: Wide overview of Era 3 Inland Metropolis surrounded by all 20 suburban farmsteads!
                        lines.Add($"INLAND_OVERVIEW: name={inlandSite.Name} archetype={inlandTown.TerrainArchetype} wallEras={inlandTown.CompletedWallEraCount} activeFarms={inlandTown.ActiveFarmsteadCount}/{inlandTown.Farmsteads.Length}");
                        Check(inlandTown.ActiveFarmsteadCount >= 14, $"Era 3 metropolis spawned full suburban farmstead ring ({inlandTown.ActiveFarmsteadCount} active farms)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_farmstead_belt_overview.png"));

                        // Zoom right into a pair of suburban farmsteads to inspect crops, fences, haystacks & animated farmers!
                        Vector2 farmFocus = inlandTown.Farmsteads.Length > 0 ? inlandTown.Farmsteads[0].Field : new Vector2(30f, -38f);
                        nav.BeginTownView(inlandSite.Offset(farmFocus), 1480f, app.CalendarDay);
                        stage = 5;
                        waitFrames = 16;
                        break;
                    }
                    case 5:
                    {
                        var view = demo.DetailView;
                        int farmers = view != null ? view.VisibleFarmerCount : 0;
                        lines.Add($"INLAND_CLOSEUP: activeFarms={view?.ActiveFarmCount ?? 0} visibleFarmers={farmers}");
                        Check(farmers >= 10, $"Suburban farmsteads animated working farmers & children ({farmers} visible)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_farmstead_closeup_workers.png"));

                        // Now test player-triggered inner wall demolition (拆一期古垣拓地) on the plains metropolis + v8 Save/Restore!
                        float areaBefore = inlandTown.InternalAreaSqM;
                        int wallsBefore = inlandTown.ActiveWallEraCount;
                        bool startedDemo = inlandTown.TryDemolishInnerWall(1);
                        inlandTown.AdvanceUrbanGrowth(260f, 5000, liveForeground: false);
                        float areaAfter = inlandTown.InternalAreaSqM;
                        int reclaimed = inlandTown.CountCompletedReclaimedLots(1);
                        lines.Add($"MANUAL_DEMOLISH: started={startedDemo} walls={wallsBefore}->{inlandTown.ActiveWallEraCount} area={areaBefore:F0}->{areaAfter:F0}m2 reclaimed={reclaimed} blockMask={inlandTown.FortificationBlockMask}");
                        Check(startedDemo && inlandTown.InnerWallCleared && inlandTown.ActiveWallEraCount == 2,
                            $"Manual Era 1 demolition turned 3-wall city into 2-wall Ringstraße city ({wallsBefore} -> {inlandTown.ActiveWallEraCount} walls)");
                        Check(areaAfter > areaBefore + 140f && reclaimed >= 4,
                            $"Demolishing Era 1 inner wall expanded usable urban area ({areaBefore:F0} -> {areaAfter:F0} m2) & built {reclaimed} infill blocks");

                        // Verify v8 Save/Restore preserves DemolishedWallMask & ReclaimedLots!
                        byte[] v8 = inlandTown.CaptureWork();
                        var restored = new TownSettlement("拆墙读档测", Vector2.zero, false, false, inlandSite.Key);
                        restored.RestoreWork(v8);
                        Check(restored.InnerWallCleared && !restored.MiddleWallDemolished && restored.CountCompletedReclaimedLots(1) == reclaimed,
                            $"v8 Save/Restore preserved demolished Era 1 wall & {reclaimed} reclaimed infill lots");

                        FocusTownSunlit(app, nav, inlandSite, inlandTown, 760f);
                        stage = 6;
                        waitFrames = 16;
                        break;
                    }
                    case 6:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_demolished_inner_wall_infill.png"));

                        // --- Progressive Multi-Ring Siege Capture Verification (逐重攻克 · 逐一进入方能全部占领) ---
                        var core = EmpireWorld.Current;
                        var defender = inlandSite.City.Realm;
                        Realm enemy = null;
                        foreach (var r in core.LiveRealms)
                            if (r != null && r.Alive && r != defender) { enemy = r; break; }
                        Check(enemy != null, "Found hostile realm for multi-ring progressive siege validation");
                        if (enemy != null)
                        {
                            core.StartWar(enemy, defender);
                            var city = inlandSite.City;
                            var seat = city.SeatCell()?.Zone;

                            // Test A: 2-wall city (Era 1 demolished -> standing = Era 3 + Era 2 = mask 6)
                            inlandTown.PublishWallWatch();
                            Check(inlandTown.StandingWallRingsMask == 6, $"2-wall city published standing rings mask=6 (actual={inlandTown.StandingWallRingsMask})");
                            bool a1 = city.AddOccupiedTileZone(enemy, seat, landing: true);
                            Check(!a1 && city.Realm == defender && inlandTown.CapturedWallRingsMask == 4 && inlandTown.ActiveDefenseWallEra == 2,
                                $"2-wall city Assault 1 breached Era 3 only (owner still {city.Realm?.GetKingdomName()}, capturedMask={inlandTown.CapturedWallRingsMask}, nextEra={inlandTown.ActiveDefenseWallEra})");

                            // Capture live 3D screenshot showing Era 3 outer wall breached + open gate while Era 2 wall holds + HUD multi-ring war status!
                            inlandTown.SyncExpansionSiegeGates(true);
                            FocusTownSunlit(app, nav, inlandSite, inlandTown, 720f);
                            stage = 7;
                            waitFrames = 14;
                            break;
                        }
                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                    case 7:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "07_multiring_siege_outer_breached.png"));

                        var core = EmpireWorld.Current;
                        var city = inlandSite.City;
                        var defender = city.Realm;
                        var seat = city.SeatCell()?.Zone;
                        long besiegerId = TownWallDefense.ActiveBesiegerRealm(city, inlandSite.Key, inlandSite.Tile);
                        var enemy = core.RealmByKey(besiegerId);

                        // Complete 2-wall city Assault 2 -> final inner ring breached -> full occupation/surrender!
                        bool a2 = city.AddOccupiedTileZone(enemy, seat, landing: true);
                        bool fullCaptured2 = a2 && !TownWallDefense.LastInterceptedRingCapture &&
                            (city.Realm == enemy || city.GetTileZoneOccupier(seat) == enemy || !enemy.IsAtWarWith(city.Realm));
                        Check(fullCaptured2 && inlandTown.CapturedWallRingsMask == 0,
                            $"2-wall city Assault 2 breached final Era 2 ring and completed full occupation (a2={a2}, owner={city.Realm?.GetKingdomName()}, occupier={city.GetTileZoneOccupier(seat)?.GetKingdomName()})");

                        // Test B: Full 3-wall city (Era 3 + Era 2 + Era 1 = mask 7) must require 3 sequential entries!
                        // Cleanly restore war state & rebuild all 3 intact standing walls on inlandTown (no demolition).
                        city.ClearOccupiedStatus();
                        if (city.Realm != defender) city.JoinRealm(defender, pCaptured: false);
                        inlandTown.RestartFromHall();
                        inlandTown.AdvanceUrbanGrowth(0f, 5000, liveForeground: false);
                        foreach (var l in inlandTown.Lots) l.Done = l.Work;
                        inlandTown.AdvanceDevelopment(1f, 5000); // ensures Completed if unbound
                        if (!inlandTown.FortificationsStarted) inlandTown.StartFortifications();
                        inlandTown.AdvanceFortifications(TownFortifications.TotalWork);
                        // Pick a fresh neutral enemy realm (not yet at war) so AdvanceUrbanGrowth is not blocked by siege!
                        Realm enemy3 = null;
                        foreach (var r in core.LiveRealms)
                            if (r != null && r.Alive && r != defender && r != enemy && !r.IsAtWarWith(defender)) { enemy3 = r; break; }
                        // End any lingering war on defender before growing 3 walls cleanly
                        foreach (var w in new List<War>(defender.GetWars()))
                            if (w != null && w.Alive) WorldOps.EndWar(core, w, WarOutcome.Defenders);
                        // Complete core lots cleanly so AdvanceUrbanGrowth runs through all 3 wall eras
                        typeof(TownSettlement).GetProperty("Completed").SetValue(inlandTown, inlandTown.Lots.Length);
                        inlandTown.AdvanceUrbanGrowth(2400f, 5000, liveForeground: false);
                        inlandTown.PublishWallWatch();
                        Check(inlandTown.StandingWallRingsMask == 7, $"3-wall city published standing rings mask=7 (actual={inlandTown.StandingWallRingsMask})");

                        if (enemy3 != null)
                        {
                            core.StartWar(enemy3, defender);
                            bool s1 = city.AddOccupiedTileZone(enemy3, seat, landing: true);
                            Check(!s1 && TownWallDefense.LastInterceptedRingCapture && inlandTown.CapturedWallRingsMask == 4 &&
                                  inlandTown.ActiveDefenseWallEra == 2 && inlandTown.RemainingWallRingCount == 2,
                                $"3-wall Assault 1 entered Era 3 only (remain={inlandTown.RemainingWallRingCount}, nextEra={inlandTown.ActiveDefenseWallEra})");
                            bool s2 = city.AddOccupiedTileZone(enemy3, seat, landing: true);
                            Check(!s2 && TownWallDefense.LastInterceptedRingCapture && inlandTown.CapturedWallRingsMask == 6 &&
                                  inlandTown.ActiveDefenseWallEra == 1 && inlandTown.RemainingWallRingCount == 1,
                                $"3-wall Assault 2 entered Era 2 only (remain={inlandTown.RemainingWallRingCount}, nextEra={inlandTown.ActiveDefenseWallEra})");
                            bool s3 = city.AddOccupiedTileZone(enemy3, seat, landing: true);
                            bool fullCaptured3 = s3 && !TownWallDefense.LastInterceptedRingCapture &&
                                (city.Realm == enemy3 || city.GetTileZoneOccupier(seat) == enemy3 || !enemy3.IsAtWarWith(city.Realm));
                            Check(fullCaptured3 && inlandTown.CapturedWallRingsMask == 0,
                                $"3-wall Assault 3 entered final Era 1 citadel and completed full occupation (s3={s3}, owner={city.Realm?.GetKingdomName()})");
                        }

                        // Test C: 1-wall Island city (Era 1 & Era 2 demolished -> standing = Era 3 seawall only = mask 4) -> 1 assault captures!
                        var islCity = islandSite.City;
                        var islDef = islCity.Realm;
                        var islSeat = islCity.SeatCell()?.Zone;
                        Realm islEnemy = enemy != islDef ? enemy : defender;
                        if (islEnemy != null && islEnemy != islDef)
                        {
                            if (!islEnemy.IsAtWarWith(islDef)) core.StartWar(islEnemy, islDef);
                            islandTown.PublishWallWatch();
                            Check(islandTown.StandingWallRingsMask == 4, $"1-wall island published standing rings mask=4 (actual={islandTown.StandingWallRingsMask})");
                            bool isCap = islCity.AddOccupiedTileZone(islEnemy, islSeat, landing: true);
                            bool islFull = isCap && !TownWallDefense.LastInterceptedRingCapture &&
                                (islCity.Realm == islEnemy || islCity.GetTileZoneOccupier(islSeat) == islEnemy || !islEnemy.IsAtWarWith(islCity.Realm));
                            Check(islFull,
                                $"1-wall island captured cleanly in 1 assault without ghost demolished walls (isCap={isCap}, owner={islCity.Realm?.GetKingdomName()})");
                        }

                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add("EXCEPTION: " + ex);
                Finish(outDir, 1);
            }
        }

        static Vector2 FindWaterfrontFocus(TownSettlement.ExpansionWallRing r3, TownSettlement.ExpansionWallRing r2)
        {
            foreach (var ring in new[] { r3, r2 })
            {
                if (ring == null) continue;
                // Prefer a waterfront gatehouse (harbor pier + moored boat!)
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    int gs = TownFortifications.GateSection(side);
                    if (ring.SectionDry(gs) && ring.SectionWaterfront(gs))
                        return ring.Layout.Sections[gs].Center - ring.Layout.Sections[gs].Inward * 2.0f;
                }
                for (int s = 0; s < TownFortifications.SectionCount; s++)
                    if (ring.SectionDry(s) && ring.SectionWaterfront(s))
                        return ring.Layout.Sections[s].Center;
            }
            return new Vector2(0f, -26f);
        }

        static void SetupTargets(FlatWorldApp app, FlatScrollNavigator nav, TownCivilizationDemo demo, EmpireWorld core)
        {
            var catalog = new TownSiteCatalog(core);
            catalog.Refresh();

            TownSite bestIsland = null, bestBayPort = null, bestInland = null;
            int bestIslandScore = -1, bestBayScore = -1, bestInlandScore = -1;
            int countIsland = 0, countCoastal = 0, countRiver = 0, countMountain = 0, countPlains = 0;

            foreach (var site in catalog.Sites)
            {
                if (site.Village || site.City == null || TownArchitecture.CampWallStyle(site.ArchitectureFamily)) continue;
                var st = demo.DevelopmentAt(site.Key);
                st.EnsureExpansionSurvey(force: true);
                switch (st.TerrainArchetype)
                {
                    case TownTerrainArchetype.Island: countIsland++; break;
                    case TownTerrainArchetype.Coastal: countCoastal++; break;
                    case TownTerrainArchetype.Riverfront: countRiver++; break;
                    case TownTerrainArchetype.Mountain: countMountain++; break;
                    default: countPlains++; break;
                }
                var r3 = st.ExpansionRings[1];
                int shoreBits = CountBits(r3.ShoreSectionMask);
                int gateWater = 0;
                for (int side = 0; side < TownFortifications.Sides; side++)
                    if (r3.GateWaterfront(side)) gateWater++;

                // 1) Pure Island fortress showcase
                int isScore = (st.TerrainArchetype == TownTerrainArchetype.Island ? 120 : 0) + shoreBits * 5 + gateWater * 15;
                if (isScore > bestIslandScore) { bestIslandScore = isScore; bestIsland = site; }

                // 2) Coastal Bay Port showcase: BOTH coastal seawalls (6..14 shore sections) AND rich inland farms (>=6)!
                if (st.TerrainArchetype == TownTerrainArchetype.Coastal)
                {
                    int bScore = Math.Min(shoreBits, 12) * 8 + gateWater * 22 + Math.Min(st.Farmsteads.Length, 14) * 8;
                    if (bScore > bestBayScore) { bestBayScore = bScore; bestBayPort = site; }
                }

                // 3) Inland farmstead showcase: maximum suburban farmsteads + dry expansion lots
                int iScore = st.Farmsteads.Length * 10 + st.CountDryExpansionLots(1) + st.CountDryExpansionLots(2)
                           + (st.TerrainArchetype == TownTerrainArchetype.Plains ? 20 : 0);
                if (iScore > bestInlandScore) { bestInlandScore = iScore; bestInland = site; }
            }

            lines.Add($"WORLD_ARCHETYPES: island={countIsland} coastal={countCoastal} riverfront={countRiver} mountain={countMountain} plains={countPlains}");

            islandSite = bestIsland ?? demo.DemonstrationSite;
            bayPortSite = bestBayPort ?? islandSite;
            inlandSite = bestInland ?? demo.DemonstrationSite;
            islandTown = demo.DevelopmentAt(islandSite.Key);
            bayPortTown = demo.DevelopmentAt(bayPortSite.Key);
            inlandTown = demo.DevelopmentAt(inlandSite.Key);

            // Grow all three showcase cities cleanly to Era 3 with flourishing farmsteads!
            GrowToEra3(islandSite, islandTown);
            if (bayPortTown != islandTown) GrowToEra3(bayPortSite, bayPortTown);
            if (inlandTown != islandTown && inlandTown != bayPortTown) GrowToEra3(inlandSite, inlandTown);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "CoastalFarmVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);

            app.SetFieldSaveTestPause(true);
            FocusTownSunlit(app, nav, islandSite, islandTown, 760f);
        }

        static void GrowToEra3(TownSite site, TownSettlement town)
        {
            if (site.City != null) site.City.Population = 5000;
            town.RestartFromHall();
            town.AdvanceDevelopment(240f, 5000);
            if (!town.FortificationsStarted) town.StartFortifications();
            town.AdvanceFortifications(TownFortifications.TotalWork);
            town.AdvanceDevelopment(2400f, 5000);
        }

        static void FocusTownSunlit(FlatWorldApp app, FlatScrollNavigator nav, TownSite site, TownSettlement town, float pixelsPerTile)
        {
            // Local solar noon + mid-summer day offset so wheat/rice/orchards display rich golden ripening!
            app.World.Day = Math.Ceiling(app.World.Day) + 64.50 - site.Location.Longitude / (Math.PI * 2.0);
            if (town != null) town.DevelopmentDay = app.CalendarDay;
            nav.BeginTownView(site.Location, pixelsPerTile, app.CalendarDay);
        }

        static void CaptureComposite(FlatWorldApp app, Camera cam, FlatScrollNavigator nav, string path)
        {
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = cam.targetTexture;
            var active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Tick(0, app.CalendarDay);
                nav.SyncMaterials();
                cam.Render();
                var world = ReadBack(rt);
                var ui = ReadBack(uiTarget);
                var a = world.GetPixels32();
                var b = ui.GetPixels32();
                for (int i = 0; i < a.Length; i++)
                {
                    int k = 255 - b[i].a;
                    a[i] = new Color32(
                        (byte)Math.Min(255, b[i].r + a[i].r * k / 255),
                        (byte)Math.Min(255, b[i].g + a[i].g * k / 255),
                        (byte)Math.Min(255, b[i].b + a[i].b * k / 255), 255);
                }
                world.SetPixels32(a);
                world.Apply(false, false);
                File.WriteAllBytes(path, world.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(world);
                UnityEngine.Object.DestroyImmediate(ui);
                lines.Add("SHOT " + Path.GetFileName(path));
            }
            finally
            {
                cam.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Texture2D ReadBack(RenderTexture rt)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply(false, false);
            return tex;
        }

        static void Finish(string outDir, int exitCode)
        {
            SessionState.EraseString(Flag);
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            if (uiTarget) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }
            EditorApplication.Exit(exitCode);
        }
    }
}
#endif
