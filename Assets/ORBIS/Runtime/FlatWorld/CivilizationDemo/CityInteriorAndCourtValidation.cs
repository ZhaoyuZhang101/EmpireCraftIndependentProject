#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// Unity 6000 D3D11 Play-Mode visual verification for:
    ///   1) Important figures AND their whole families (spouses + children) appearing live in the city scene;
    ///   2) Clickable 3D Cutaway Building Interior window showing who is inside & what they are doing;
    ///   3) CK3-Style 3D Royal Court window showing the Lord on the Throne handling petitions & live decrees!
    /// </summary>
    [InitializeOnLoad]
    public static class CityInteriorAndCourtValidation
    {
        const string Flag = "Orbis.CityInteriorAndCourtValidation.Out";
        const int Width = 1440, Height = 900;
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int stage, waitFrames, failures, unityErrors, lastFrame = -1;
        static double playStartedAt = -1;
        static bool hookInstalled;
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static TownSite capitalSite;

        static CityInteriorAndCourtValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecCityInteriorOut") ?? Path.GetFullPath("ValidationOutput/CityInteriorAndCourt");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        static T Get<T>(object target, string field) where T : class =>
            target?.GetType().GetField(field, Private)?.GetValue(target) as T;

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add($"UNITY_{type}: {condition}");
            }
        }

        static void Check(bool ok, string msg)
        {
            if (!ok) failures++;
            string line = (ok ? "PASS " : "FAIL ") + msg;
            lines.Add(line);
            Debug.Log("[CityInteriorVal] " + line);
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }
            if (!EditorApplication.isPlaying) return;
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - playStartedAt > 360) { Finish(outDir, 3); return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var townDemo = app ? Get<TownCivilizationDemo>(app, "townDemo") : null;
            var core = townDemo ? townDemo.Empire : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !townDemo || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                switch (stage)
                {
                    case 0:
                        SetupCapitalFamilies(app, nav, townDemo, core);
                        stage = 1; waitFrames = 45;
                        break;

                    case 1:
                    {
                        var detail = townDemo.DetailView;
                        bool ready = detail != null && detail.InDetail && detail.IsCapitalSeat && detail.NotableActorCount >= 4;
                        if (!ready && --waitFrames > 0) return;
                        if (--waitFrames > 0 && waitFrames > 6) { waitFrames = 6; return; }
                        if (waitFrames > 0) return;

                        Check(detail != null && detail.InDetail && detail.IsCapitalSeat,
                            $"Focused live Capital City detailed 3D scene ('{detail?.Site.Name}')");
                        Check(detail != null && detail.NotableFamilies.Count >= 2 && detail.NotableActorCount >= 5,
                            $"VIP figures & their families appear live in city scene (families={detail?.NotableFamilies.Count}, 3D members={detail?.NotableActorCount})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_city_notable_families.png"));

                        // 2. Open 3D Cutaway Building Interior for a completed residence cottage!
                        int cottageLot = 1;
                        for (int i = 0; i < detail.Town.Completed && i < detail.Town.Lots.Length; i++)
                            if (detail.Town.Lots[i].Kind == TownBuildingKind.Cottage) { cottageLot = i; break; }
                        var snap = detail.BuildBuildingInteriorSnapshot(cottageLot);
                        app.OpenBuildingInterior(snap);
                        stage = 2; waitFrames = 14;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var bWin = app.BuildingInteriorWindow;
                        Check(bWin != null && bWin.Snapshot != null && bWin.Stage.ActorCount >= 3,
                            $"3D Cutaway Building Interior opened cleanly ('{bWin?.Snapshot?.BuildingName}', indoor 3D actors={bWin?.Stage?.ActorCount})");
                        bWin?.Tick(0.05f);
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_building_interior_cutaway.png"));

                        // 3. Open CK3-Style 3D Royal Court Window on the Capital Realm!
                        var detail = townDemo.DetailView;
                        app.OpenRoyalCourt(detail.Site.City.Realm, detail.Site.ArchitectureFamily, detail.Site.Family);
                        stage = 3; waitFrames = 14;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var cWin = app.RoyalCourtWindow;
                        Check(cWin != null && cWin.Session != null && cWin.Stage.CourtierCount >= 4 && cWin.Stage.RoyalAttendantCount >= 2,
                            $"CK3 Royal Court 3D Throne Room rendered (grandeur={cWin?.Session?.Grandeur}, royals={cWin?.Stage?.RoyalAttendantCount}, courtiers={cWin?.Stage?.CourtierCount})");

                        // Trigger an autonomous Lord ruling so DecreeLog shows a real completed ruling, then summon next petitioner for the screenshot!
                        cWin?.TriggerLordDecision(-1, byAutoLord: true);
                        Check(cWin != null && cWin.Session.EventsResolved == 1 && cWin.Session.DecreeLog.Count == 1,
                            $"Lord autonomous ruling logged to Decree Chronicle ('{cWin?.Session?.DecreeLog.FirstOrDefault()?.ChosenLabel}')");
                        cWin?.SummonNextPetition();
                        // Advance petitioner walk cleanly up the red carpet into Speaking phase
                        for (int k = 0; k < 45; k++) cWin?.Tick(0.05f);
                        stage = 4; waitFrames = 6;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var cWin = app.RoyalCourtWindow;
                        cWin?.Tick(0.03f);
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_ck3_royal_court_events.png"));
                        Check(unityErrors == 0, $"Zero Unity console errors (got {unityErrors})");
                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add("EXCEPTION: " + ex);
                Debug.LogException(ex);
                Finish(outDir, 2);
            }
        }

        static void SetupCapitalFamilies(FlatWorldApp app, FlatScrollNavigator nav, TownCivilizationDemo townDemo, EmpireWorld core)
        {
            core.Activate();
            var catalog = Get<TownSiteCatalog>(townDemo, "catalog");
            // Find a genuine Capital Seat with living Ruler
            if (catalog != null)
            {
                foreach (var s in catalog.Sites)
                {
                    if (!s.Village && s.City != null && s.City.Alive && s.City.Realm != null &&
                        ReferenceEquals(s.City.Realm.Capital, s.City) && s.City.Realm.Ruler != null && s.City.Realm.Ruler.Alive)
                    {
                        capitalSite = s;
                        break;
                    }
                }
            }
            capitalSite ??= townDemo.DemonstrationSite;

            var cap = capitalSite.City;
            var realm = cap?.Realm;
            if (cap != null && realm != null && realm.Ruler != null && realm.Ruler.Alive)
            {
                var ruler = realm.Ruler;
                var clan = ruler.Clan ?? core.Clans[0];
                var spouse = ruler.Spouse;
                if (spouse == null || !spouse.Alive)
                {
                    spouse = WorldOps.Birth(core, "昭华", ruler.Sex == Sex.Male ? Sex.Female : Sex.Male, clan, cap, ageYears: 27);
                    WorldOps.Marry(core, ruler, spouse);
                }
                if (ruler.Children.Count < 2)
                {
                    var father = ruler.Sex == Sex.Male ? ruler : spouse;
                    var mother = ruler.Sex == Sex.Female ? ruler : spouse;
                    WorldOps.Birth(core, "弘轩", Sex.Male, clan, cap, father: father, mother: mother, ageYears: 11);
                    WorldOps.Birth(core, "柔嘉", Sex.Female, clan, cap, father: father, mother: mother, ageYears: 8);
                }

                // Also seed a City Governor + Wife + Child family so 2+ visible multi-member VIP families stroll the city!
                var govClan = core.Clans.Count > 1 ? core.Clans[1] : clan;
                var gov = WorldOps.Birth(core, "谢景文", Sex.Male, govClan, cap, ageYears: 36);
                var govWife = WorldOps.Birth(core, "苏清音", Sex.Female, govClan, cap, ageYears: 31);
                WorldOps.Marry(core, gov, govWife);
                WorldOps.Birth(core, "谢小安", Sex.Male, govClan, cap, father: gov, mother: govWife, ageYears: 9);
                cap.SetLeader(gov);

                var stock = FlatHarvestResources.Of(core.Map).CityStock(cap.Id);
                stock.Grain = 32; stock.Wood = 24; stock.Meat = 14; stock.Fruit = 12;
                core.Ledger.Realm(realm.Id).Treasury = 150;
                core.Ledger.City(cap.Id).Stability = 66f;
            }

            var loc = capitalSite.Location;
            app.World.Day = Math.Ceiling(app.World.Day) + 0.48 - loc.Longitude / (2.0 * Math.PI);
            // Enter street-level detailed 3D city view centered right on the Palace Forecourt & Main Avenue!
            var streetCenter = capitalSite.Offset(new Vector2(0.5f, -1.6f));
            nav.BeginTownView(streetCenter, 1950f, app.CalendarDay);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "CityInteriorVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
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
                UnityEngine.Object.Destroy(world);
                UnityEngine.Object.Destroy(ui);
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
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply(false, false);
            RenderTexture.active = prev;
            return tex;
        }

        static void Finish(string outDir, int exitCode)
        {
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            SessionState.EraseString(Flag);
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            if (uiTarget) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(exitCode);
        }
    }
}
#endif
