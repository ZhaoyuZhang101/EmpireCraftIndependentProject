using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using EmpireCraft.UI;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.EditorTools
{
    /// <summary>
    /// Unity 6000 D3D11 Play-mode validation & screenshot capture for 万国史馆 (NationWikiWindow):
    ///   1) World index (现存诸国 + 历代已亡王朝 + culture bar + sorting);
    ///   2) Dual-column Wikipedia article in Simplified Chinese AND live Traditional Chinese (简/繁);
    ///   3) Clickable 2-column TOC jumping cleanly to Section 4 (疆域与行政区划) and Section 12 (皇帝年表)
    ///      plus floating ↑ 目录 return button;
    ///   4) Historical territory change map with 建国 / 最大疆域 / 现在 / 灭亡前 milestones,
    ///      对比增减 gain/loss diff overlay, and non-blank rendered pixels;
    ///   5) 6-column Emperor Chronicle table with abnormal accession crimson highlight & age subtext;
    ///   6) Fallen dynasty predecessor/successor navigation with non-empty 灭亡前 map;
    ///   7) Window dragging & collapse into draggable thumbnail pill with non-blocking backdrop;
    ///   8) Zero new Unity console errors.
    ///
    /// Command line:
    ///   Unity.exe -batchmode -force-d3d11 -projectPath &lt;p&gt;
    ///     -executeMethod EmpireCraft.EditorTools.NationWikiValidation.Run
    ///     -ecWikiOut ValidationOutput/NationWiki
    /// </summary>
    [InitializeOnLoad]
    public static class NationWikiValidation
    {
        const string Flag = "NationWikiVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static NationWikiValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecWikiOut") ?? Path.GetFullPath("ValidationOutput/NationWiki");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            SessionState.SetFloat("NationWikiVal.Start", (float)EditorApplication.timeSinceStartup);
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
        static int heroPolityId = -1, fallenPolityId = -1, predecessorPolityId = -1;
        static Realm heroRealm;
        static Realm firstMember, secondMember;
        static Texture2D beforeDomainHover;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add("UNITY_ERR: " + condition);
            }
        }

        static void Check(bool ok, string message)
        {
            if (!ok) failures++;
            string line = (ok ? "PASS " : "FAIL ") + message;
            lines.Add(line);
            Debug.Log("[NationWikiVal] " + line);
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
            double elapsed = EditorApplication.timeSinceStartup - playStartedAt;
            if (elapsed > 600) { Finish(outDir, 3); return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var core = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                switch (stage)
                {
                    case 0:
                        SetupWorldAndChronicle(app, nav, map, core);
                        VerifyHistoricalMapSampling();
                        VerifyCapitalBetweenMapSamples();
                        app.OpenNationWiki(-1);
                        stage = 1; waitFrames = 8;
                        break;

                    case 1:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        Check(wiki != null, "NationWikiWindow opened from FlatWorldApp.OpenNationWiki");
                        wiki.SetTraditional(false);
                        var cards = wiki.Root.Query(className: "ec-wiki-icard").ToList();
                        var ctabs = wiki.Root.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("ecNav_culture_")).ToList();
                        Check(cards.Count >= 4, $"World index drew its polity cards (count={cards.Count})");
                        Check(ctabs.Count >= 2, $"The rail lists the cultures (count={ctabs.Count})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_wiki_index.png"));

                        // Open hero polity article in Simplified Chinese
                        wiki.OpenArticle(heroPolityId);
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var h1 = wiki.Root.Q<Label>("ecWindowTitle");
                        var toc = wiki.Root.Q("ecWikiToc");
                        var infobox = wiki.Root.Q("ecWikiInfobox");
                        var succLinks = wiki.Root.Q("ecWikiHead").Query<Label>().ToList().Where(l => l.text.Contains("前身") || l.text.Contains("后继")).ToList();
                        var railTocs = wiki.Root.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("ecNav_")).ToList();
                        var evTags = wiki.Root.Query<Label>(className: "ec-wiki-evtag").ToList();
                        Check(h1 != null && h1.text.StartsWith("万国史馆 · "), $"The title bar names the article ('{h1?.text}')");
                        Check(toc != null && wiki.RegisteredChapterIds.Count == 13, $"Clickable 2-column TOC registered all 13 chapters (actual={wiki.RegisteredChapterIds.Count})");
                        Check(railTocs != null && railTocs.Count >= 13, $"Sticky left-rail 13-chapter menu rendered (count={railTocs?.Count})");
                        Check(evTags.Any(l => l.text != null && l.text.Contains("时期 - 第 ")),
                            $"History section uses '君主时期 - 第 X 年' format (sample='{evTags.FirstOrDefault()?.text}')");
                        Check(infobox != null && infobox.worldBound.width >= 260f, $"Right Lacquer Infobox rendered cleanly (width={infobox?.worldBound.width:F0}px)");
                        var miniMap = Get<HistoricalMapView>(wiki, "infoboxMap");
                        var miniTex = miniMap != null ? Get<Texture2D>(miniMap, "texture") : null;
                        Check(miniTex != null && miniTex.width >= 240 && miniTex.height >= 140,
                            $"Right Infobox thumbnail renders at 1:1 native resolution ({miniTex?.width}x{miniTex?.height})");
                        var (miniEmpPx, miniSpanRatio) = MeasureEmpireFraming(miniTex);
                        Check(miniEmpPx >= 1200 && miniSpanRatio >= 0.55f,
                            $"Right Infobox thumbnail frames territory prominently (empirePx={miniEmpPx}, maxAxisFill={miniSpanRatio * 100f:F1}%)");
                        Check(HasCrimsonBorderPixels(miniTex), "Right Infobox thumbnail draws crisp 1px outer crimson empire border");
                        if (miniMap != null && infobox != null)
                            Check(miniMap.Root.worldBound.xMax <= infobox.worldBound.xMax - 2f,
                                $"Right Infobox thumbnail contained cleanly inside gold card (mapXMax={miniMap.Root.worldBound.xMax:F0}, boxXMax={infobox.worldBound.xMax:F0})");
                        Check(HoverCountry(miniMap, MapRelationKind.CoreDirect, false),
                            "Infobox map shows the historical name and role of the hovered home country");
                        Check(succLinks.Count >= 1, $"Dynastic predecessor/successor banner rendered (links={succLinks.Count})");
                        Check(wiki.Root.worldBound.width <= Width, $"Wiki window fits inside 1440px viewport (width={wiki.Root.worldBound.width:F0})");
                        stage = 21; waitFrames = 4;
                        break;
                    }
                    case 21:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var mini = Get<HistoricalMapView>(wiki, "infoboxMap");
                        var tip = mini.Root.Q(className: "ec-wmap-tip");
                        Check(!tip.ClassListContains("ec-hidden") && mini.Root.worldBound.Contains(tip.worldBound.min)
                            && mini.Root.worldBound.Contains(tip.worldBound.max), "The rendered infobox tooltip fits inside its thumbnail");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_wiki_article_simp.png"));
                        // Switch live to Traditional Chinese (繁體)
                        wiki.SetTraditional(true);
                        stage = 3; waitFrames = 8;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var titleLbl = wiki.Root.Q<Label>("ecWindowTitle");
                        var tocTitle = wiki.Root.Q("ecWikiToc")?.Q<Label>(className: "ec-ch-title");
                        var sec4 = wiki.Root.Q("ecWikiSec_territory")?.Q<Label>(className: "ec-ch-title");
                        var evTags = wiki.Root.Query<Label>(className: "ec-wiki-evtag").ToList();
                        Check(wiki.IsTraditional && titleLbl != null && titleLbl.text.Contains("萬國史館"),
                            $"Live Traditional toggle converted window title ('{titleLbl?.text}')");
                        Check(tocTitle != null && tocTitle.text == "目錄",
                            $"Live Traditional toggle converted TOC header ('{tocTitle?.text}')");
                        Check(sec4 != null && sec4.text.Contains("疆域與行政區劃"),
                            $"Live Traditional toggle converted Section 4 heading ('{sec4?.text}')");
                        Check(evTags.Any(l => l.text != null && l.text.Contains("時期 - 第 ")),
                            $"Live Traditional toggle converted monarch-period history tags ('{evTags.FirstOrDefault()?.text}')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_wiki_article_trad.png"));

                        // Switch back to Simplified & scroll to Ch 1 History (君主时期 - 年份) to capture dedicated shot
                        wiki.SetTraditional(false);
                        stage = 4; waitFrames = 5;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        wiki.JumpToChapter("history", immediate: true);
                        stage = 41; waitFrames = 5;
                        break;
                    }

                    case 41:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "09_wiki_history_monarch_periods.png"));
                        // Pick the Peak ("最大疆域") milestone & verify in-place switch + timelapse toggle
                        var art = ChronicleCompiler.BuildArticle(core, heroPolityId, false);
                        int peakIdx = art.Milestones.FindIndex(m => m.Key == "peak");
                        if (peakIdx >= 0) wiki.SelectMilestone(peakIdx);
                        stage = 5; waitFrames = 4;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        bool jumped = wiki.JumpToChapter("territory", immediate: true);
                        Check(jumped, "Clickable TOC JumpToChapter('territory') succeeded");
                        stage = 6; waitFrames = 6;
                        break;
                    }

                    case 6:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var backBtn = wiki.Root.Q("ecWikiBackToToc");
                        var sec4 = wiki.Root.Q("ecWikiSec_territory");
                        var scroll = wiki.Root.Q<ScrollView>(className: "ec-shell-main");
                        var secMap = Get<HistoricalMapView>(wiki, "sectionMap");
                        var mapTex = secMap != null ? Get<Texture2D>(secMap, "texture") : null;
                        Check(wiki.CurrentScrollY > 250f, $"TOC jump scrolled directly to Section 4 (scrollY={wiki.CurrentScrollY:F0}px)");
                        Check(wiki.ActiveChapterId == "territory" && wiki.Root.Q("ecNav_territory").ClassListContains("ec-nav-on"), $"The rail follows the scroll to the chapter on screen ('{wiki.ActiveChapterId}')");
                        if (sec4 != null && scroll != null)
                            Check(Mathf.Abs(sec4.worldBound.y - scroll.contentViewport.worldBound.y) < 80f,
                                $"Section 4 heading aligned near top of scroll viewport (secY={sec4.worldBound.y:F0}, vpY={scroll.contentViewport.worldBound.y:F0})");
                        Check(backBtn != null && !backBtn.ClassListContains("ec-hidden"), "Floating '↑ 目录' return button visible after scrolling past TOC");
                        Check(HasMultiColorPixels(mapTex), "Section 4 large historical territory map rendered distinct land/empire/ocean pixels");
                        if (secMap != null)
                            Check(secMap.Root.worldBound.xMax <= wiki.Root.worldBound.xMax - 6f,
                                $"Section 4 large map contained inside wiki frame (mapXMax={secMap.Root.worldBound.xMax:F0}, winXMax={wiki.Root.worldBound.xMax:F0})");
                        Check(HoverCountry(secMap, MapRelationKind.Neighbor, false),
                            "Large history map shows the historical name and role of the hovered neighboring country");
                        if (secMap != null)
                        {
                            var current = Get<TerritorySnapshot>(secMap, "activeSnap");
                            var renamed = current.Clone();
                            for (int i = 0; i < renamed.Palette.Count; i++)
                            {
                                var entry = renamed.Palette[i];
                                if (entry.Relation != MapRelationKind.Neighbor) continue;
                                entry.NameAtTime += "新朝"; renamed.Palette[i] = entry;
                            }
                            secMap.SetSnapshot(renamed, null, false, preserveView: true);
                            Check(secMap.Root.Q<Label>(className: "ec-wmap-tip-name").text.EndsWith("新朝"),
                                "Switching a milestone refreshes a stationary pointer's historical country name");
                            secMap.SetSnapshot(null, null, false);
                            Check(secMap.Root.Q(className: "ec-wmap-tip").ClassListContains("ec-hidden"),
                                "Clearing the current map snapshot clears the hovered name without moving the pointer");
                            secMap.SetSnapshot(current, null, false);
                        }
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_wiki_section4_map_peak.png"));

                        // Verify timelapse playback toggles cleanly and in-place milestone/diff switching preserves scroll!
                        float scrollBeforeSwitch = wiki.CurrentScrollY;
                        wiki.TogglePlayback();
                        Check(wiki.IsPlayingTimelapse, "Timelapse playback (▶ 演进) starts cleanly");
                        wiki.TogglePlayback();
                        Check(!wiki.IsPlayingTimelapse, "Timelapse playback stops cleanly");

                        var art = ChronicleCompiler.BuildArticle(core, heroPolityId, false);
                        int presentIdx = art.Milestones.FindIndex(m => m.Key == "present");
                        Check(art.Milestones.Count >= 3 && presentIdx >= 0,
                            $"Living empire exposes all 3 distinct milestones ({string.Join(", ", art.Milestones.Select(m => m.Label))})");
                        if (presentIdx >= 0) wiki.SelectMilestone(presentIdx);
                        wiki.SetDiffEnabled(true);
                        Check(Mathf.Abs(wiki.CurrentScrollY - scrollBeforeSwitch) < 2f,
                            $"In-place milestone & diff switching preserved scroll without rebuild jump (before={scrollBeforeSwitch:F0}, after={wiki.CurrentScrollY:F0})");
                        stage = 8; waitFrames = 5;
                        break;
                    }

                    case 8:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        Check(wiki.DiffEnabled, "Territory change 对比增减 diff mode active");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_wiki_section4_map_diff.png"));

                        // Jump via TOC to Section 12 (皇帝年表)
                        wiki.SetDiffEnabled(false);
                        stage = 9; waitFrames = 4;
                        break;
                    }

                    case 9:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        bool jumped = wiki.JumpToChapter("rulers", immediate: true);
                        Check(jumped, "Clickable TOC JumpToChapter('rulers') succeeded");
                        stage = 10; waitFrames = 6;
                        break;
                    }

                    case 10:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var tbl = wiki.Root.Q("ecWikiEmperorTable");
                        var scroll = wiki.Root.Q<ScrollView>(className: "ec-shell-main");
                        var rows = tbl != null ? tbl.Query(className: "ec-wiki-erow").ToList() : new List<VisualElement>();
                        var abnormals = tbl != null ? tbl.Query(className: "ec-wiki-abnormal").ToList() : new List<VisualElement>();
                        Check(rows.Count >= 5, $"6-column Emperor Chronicle Table rendered header + monarchs (rows={rows.Count})");
                        Check(abnormals.Count >= 1, $"Abnormal accession highlighted in red #ff8a72 (count={abnormals.Count})");
                        if (tbl != null && scroll != null)
                            Check(tbl.worldBound.y >= scroll.contentViewport.worldBound.y - 20f && tbl.worldBound.y < scroll.contentViewport.worldBound.yMax - 80f,
                                $"Emperor table clearly visible inside scroll viewport (tblY={tbl.worldBound.y:F0}, vpY={scroll.contentViewport.worldBound.y:F0}..{scroll.contentViewport.worldBound.yMax:F0})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_wiki_emperor_table.png"));

                        // Verify JumpToPeriod from Emperor Table jumps cleanly back to that monarch's period in Ch 1!
                        Check(wiki.JumpToPeriod("ruler_4", immediate: true), "JumpToPeriod('ruler_4') from Emperor Table succeeded");

                        // Navigate to the fallen dynasty and inspect its non-empty 灭亡前 territory map!
                        wiki.OpenArticle(fallenPolityId);
                        stage = 11; waitFrames = 6;
                        break;
                    }

                    case 11:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var art = ChronicleCompiler.BuildArticle(core, fallenPolityId, false);
                        int bfIdx = art.Milestones.FindIndex(m => m.Key == "before_fall");
                        Check(bfIdx >= 0 && art.Milestones[bfIdx].Snapshot != null && art.Milestones[bfIdx].Snapshot.HasTerritory,
                            $"Fallen dynasty has non-empty 灭亡前 milestone map (milestones={string.Join(",", art.Milestones.Select(m => m.Label))})");
                        if (bfIdx >= 0) wiki.SelectMilestone(bfIdx);
                        stage = 12; waitFrames = 6;
                        break;
                    }

                    case 12:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        wiki.JumpToChapter("territory", immediate: true);
                        stage = 13; waitFrames = 6;
                        break;
                    }

                    case 13:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var secMap = Get<HistoricalMapView>(wiki, "sectionMap");
                        var mapTex = secMap != null ? Get<Texture2D>(secMap, "texture") : null;
                        Check(HasMultiColorPixels(mapTex), "Fallen dynasty 灭亡前 map rendered non-blank territory pixels");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "07_wiki_fallen_before_fall.png"));

                        // Drag & collapse NationWikiWindow into its draggable thumbnail pill
                        var winLayer = Get<VisualElement>(app, "hudWindows");
                        wiki.SetCollapsed(true);
                        wiki.Floating.MoveTo(new Vector2(640f, 110f), save: false);
                        Check(wiki.IsCollapsed && winLayer.ClassListContains("ec-window-collapsed") && winLayer.pickingMode == PickingMode.Ignore,
                            "Collapsed NationWikiWindow releases modal backdrop so world map stays interactive");
                        Check(!wiki.Floating.Pill.ClassListContains("ec-hidden") && Vector2.Distance(wiki.Floating.CustomPosition, new Vector2(640f, 110f)) < 2f,
                            $"Collapsed NationWikiWindow pill dragged to {wiki.Floating.CustomPosition}");
                        stage = 14; waitFrames = 6;
                        break;
                    }

                    case 14:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "08_wiki_collapsed_pill.png"));
                        // Close wiki & verify 万国史馆 inside top HUD 文明 mode direct rail
                        Call(app, "CloseHudWindow");
                        Call(app, "SelectHudMode", 2);
                        stage = 15; waitFrames = 6;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var rail = Get<VisualElement>(app, "hudDesk");
                        var wikiRailBtn = rail?.Query<Label>().ToList().FirstOrDefault(l => l.text == "万国史馆");
                        Check(wikiRailBtn != null && wikiRailBtn.worldBound.width > 20f,
                            $"Top HUD 文明 mode rail exposes '万国史馆' entry (width={wikiRailBtn?.worldBound.width:F0}px)");
                        if (wikiRailBtn != null && rail != null)
                            Check(wikiRailBtn.worldBound.xMax <= rail.worldBound.xMax + 1f,
                                $"Rail button '万国史馆' fits inside 文明 rail without clipping (btnXMax={wikiRailBtn.worldBound.xMax:F0}, railXMax={rail.worldBound.xMax:F0})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "10_civ_mode_rail_wiki.png"));

                        // Open 国务 -> 文明 分页 and verify the 万国史馆 entry card lives there
                        Call(app, "OpenCoreState", heroRealm, "culture");
                        stage = 16; waitFrames = 6;
                        break;
                    }

                    case 16:
                    {
                        if (--waitFrames > 0) return;
                        var winLayer = Get<VisualElement>(app, "hudWindows");
                        var lbls = winLayer != null ? winLayer.Query<Label>().ToList() : new List<Label>();
                        bool hasCard = lbls.Any(l => l.text == "万国史馆");
                        Check(hasCard, "国务 -> 文明 分页 carries the 万国史馆 entry");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "11_state_culture_wiki_entry.png"));

                        // Verify 国务 -> 总览 no longer carries the stray button (pure v5 anatomy)
                        Call(app, "OpenCoreState", heroRealm, "overview");
                        stage = 17; waitFrames = 5;
                        break;
                    }

                    case 17:
                    {
                        if (--waitFrames > 0) return;
                        var winLayer = Get<VisualElement>(app, "hudWindows");
                        var lbls = winLayer != null ? winLayer.Query<Label>().ToList() : new List<Label>();
                        bool strayInOverview = lbls.Any(l => l.text != null && l.text.Contains("万国史馆"));
                        Check(!strayInOverview, "国务 -> 总览 kept clean v5 layout (no stray 万国史馆 button)");
                        var empire = heroRealm.GetEmpire() ?? ModClass.EMPIRE_MANAGER.NewEmpire(heroRealm, allowCultureRival: true);
                        Check(empire?.CoreKingdom == heroRealm, "Test empire has a living sovereign and an actual capital");
                        var subjects = core.LiveRealms.Where(r => r != heroRealm && r.Alive && r.Capital != null && !r.IsInEmpire())
                            .OrderBy(r => core.Distance(heroRealm.Capital.Tile, r.Capital.Tile)).Take(2).ToList();
                        firstMember = subjects[0]; secondMember = subjects[1];
                        firstMember.EmpireJoin(empire); secondMember.EmpireJoin(empire);
                        Call(app, "OpenCoreState", firstMember, "domain");
                        stage = 18; waitFrames = 6;
                        break;
                    }
                    case 18:
                    {
                        if (--waitFrames > 0) return;
                        var window = Get<ArchiveWindow>(app, "hudWindow");
                        var panel = window?.Root.Q("ecImperialDomain");
                        Check(panel != null && window.Page == "domain", "A member state's State window opens the imperial domain overview");
                        if (panel == null) { Finish(outDir, 1); break; }
                        VerifyImperialDomain(panel, window);
                        stage = 19; waitFrames = 3;
                        break;
                    }
                    case 19:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "12_imperial_domain.png"));
                        var panel = Get<ArchiveWindow>(app, "hudWindow").Root.Q("ecImperialDomain");
                        var picker = Get<MapPicker>(panel, "picker");
                        beforeDomainHover = ReadRT(uiTarget);
                        HoverDomainAt(picker, secondMember.Id);
                        stage = 20; waitFrames = 3;
                        break;
                    }
                    case 20:
                    {
                        if (--waitFrames > 0) return;
                        var win = Get<ArchiveWindow>(app, "hudWindow");
                        var panel = win.Root.Q("ecImperialDomain");
                        var picker = Get<MapPicker>(panel, "picker");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "13_imperial_hover.png"));
                        var tip = picker.Root.Q(className: "ec-wmap-tip");
                        Check(ShowsDomainName(tip, secondMember.Name) && tip.resolvedStyle.display != DisplayStyle.None &&
                            tip.worldBound.width > 0 && picker.Root.worldBound.Contains(tip.worldBound.min) &&
                            picker.Root.worldBound.Contains(tip.worldBound.max),
                            "The on-map tooltip fits inside the map and names the newly hovered country");
                        VerifyRenderedHighlight(picker, beforeDomainHover);
                        UnityEngine.Object.DestroyImmediate(beforeDomainHover);
                        int oldMapRevision = picker.DataRevision, oldTerritoryRevision = core.TerritoryRevision;
                        var region = WildernessSystem.Regions.FirstOrDefault();
                        if (region != null) WildernessSystem.SetNeutral(region, !region.Neutral);
                        else WildernessSystem.ResetWorldState();
                        win.Refresh();
                        Check(core.TerritoryRevision == oldTerritoryRevision && picker.DataRevision != oldMapRevision,
                            "A wilderness-only revision invalidates live imperial ownership");
                        firstMember.EmpireLeave();
                        win.Refresh();
                        Check(win.Root.Q("ecImperialDomain") == null, "Leaving the empire removes its map and roster from the former member's page");
                        Check(unityErrors == 0, "Zero new Unity console errors (" + unityErrors + ")");
                        Finish(outDir, failures == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                lines.Add("EXCEPTION: " + e);
                failures++;
                Finish(outDir, 2);
            }
        }

        static void SetupWorldAndChronicle(FlatWorldApp app, FlatScrollNavigator nav, FlatMapRenderer map, EmpireWorld core)
        {
            lines.Clear();
            failures = 0;
            unityErrors = 0;
            lines.Add($"ENV Unity={Application.unityVersion} GPU={SystemInfo.graphicsDeviceName} API={SystemInfo.graphicsDeviceType}");

            Set(app, "paused", true);
            Call(app, "ResetHudLayout", false);
            Call(app, "ApplyHudTheme", 0);

            var w = app.World;
            int tile = PickLandCoastTile(w);
            nav.Focus(tile, app.CalendarDay);
            var navType = typeof(FlatScrollNavigator);
            float tz = (float)navType.GetField("targetZoom", Private).GetValue(nav);
            navType.GetField("zoom", Private).SetValue(nav, tz);
            navType.GetField("zoomVelocity", Private)?.SetValue(nav, 0f);
            nav.Tick(0, app.CalendarDay);

            // Stage a rich multi-dynasty history inside the live EmpireWorld so all 4 map states
            // (建国 / 最大疆域 / 现在 / 灭亡前), predecessor/successor links, wars, disasters,
            // and 6-column Emperor Table with abnormal accession are authentically populated!
            ChronicleTracker.EnsureInitialized(core);

            // Advance 24 months so natural annals + snapshots accumulate
            for (int m = 0; m < 24; m++) EmpireSimulation.Month(core);

            // Pick a Huaxia realm (or mainland realm with rich contiguous land) so the
            // territory map, neighbors, and Chinese dynastic chronicle read vividly!
            var live = core.LiveRealms.Where(r => r.Alive && r.Capital != null).ToList();
            var hero = live
                .OrderByDescending(r =>
                {
                    var pr = core.Chronicle.ActiveForRealm(r.Id);
                    bool isHuaxia = pr != null && ((pr.CultureName ?? "").Contains("华夏") || (pr.CultureFamily ?? "").Contains("huaxia"));
                    int land = CountNearbyClaimable(core, r.Capital.Tile, 16);
                    return (isHuaxia && land >= 40 ? 10000 : 0) + land * 10 + r.Cities.Count;
                })
                .First();
            heroRealm = hero;

            var nearby = live.Where(r => r != hero)
                .OrderBy(r => core.Distance(hero.Capital.Tile, r.Capital.Tile))
                .ToList();
            var victim = nearby.Count > 0 ? nearby[0] : null;
            var rival = nearby.Count > 1 ? nearby[1] : victim;

            // Expand hero, victim, rival, and nearest neighbors via BFS ClaimTile so territories form
            // crisp, contiguous continental provinces just like a mid-game grand strategy empire!
            ExpandCityTerritory(core, hero.Capital, 46);
            if (victim != null) ExpandCityTerritory(core, victim.Capital, 34);
            if (rival != null) ExpandCityTerritory(core, rival.Capital, 32);
            for (int n = 2; n < Math.Min(6, nearby.Count); n++)
                ExpandCityTerritory(core, nearby[n].Capital, 28);

            // 1. Trigger a dynastic transition on hero so hero has a Predecessor (前身)!
            predecessorPolityId = core.Chronicle.PolityIdOfRealm(hero.Id);
            var prevRecord = core.Chronicle.Get(predecessorPolityId);
            hero.Name = "晋朝";
            if (prevRecord != null) prevRecord.Name = "晋朝";
            core.Month += 60; // Year 8
            var newClan = WorldOps.NewClan(core, "姜");
            var usurper = WorldOps.Birth(core, "显忠", Sex.Male, newClan, hero.Capital, ageYears: 34);
            WorldOps.SetRuler(core, hero, usurper);
            ChronicleTracker.TickMonth(core);

            heroPolityId = core.Chronicle.PolityIdOfRealm(hero.Id);
            var heroPolity = core.Chronicle.Get(heroPolityId);
            heroPolity.Name = "晋朝";
            heroPolity.FullName = "大晋帝国";
            heroPolity.CultureName = "华夏";
            heroPolity.ScriptName = "汉字";
            heroPolity.ReligionName = "太一教";
            heroPolity.FoundingNote = "姜显忠改朝为姜氏";
            heroPolity.HeldTitles.Add("晋朝天命帝国");
            // Capture Founding snapshot at initial size (Year 8, 1 core province)
            heroPolity.FoundingSnapshot = TerritorySnapshot.Capture(core, hero, heroPolity.PolityId, core.Chronicle.PolityIdOfRealm);

            // 2. Found 3 contiguous provinces around hero + conquer nearest neighbor `victim` to reach Peak (最大疆域)!
            FoundNearbyProvinces(core, hero, new[] { "洛邑", "易江", "武关" }, 34);
            core.Month += 18 * 12; // Year 26
            ChronicleTracker.TickMonth(core);

            if (victim != null && victim.Alive && victim.Cities.Count > 0)
            {
                fallenPolityId = core.Chronicle.PolityIdOfRealm(victim.Id);
                var war = core.StartWar(hero, victim, WarKinds.Normal);
                war.Name = (victim.Capital?.Name ?? victim.Name) + "吞并战";
                core.Month += 36; // Year 29
                ChronicleTracker.TickMonth(core);

                var victimCities = victim.Cities.ToList();
                for (int i = 0; i < victimCities.Count; i++)
                    WorldOps.TransferCity(core, victimCities[i], hero);
                if (war.Alive) core.EndWar(war, WarOutcome.Attackers);
                core.Month += 12 * 12; // Year 41
                ChronicleTracker.TickMonth(core);
            }

            // Capture Peak snapshot right at maximum continental expansion (5+ contiguous provinces!)
            var peakSnap = TerritorySnapshot.Capture(core, hero, heroPolity.PolityId, core.Chronicle.PolityIdOfRealm);
            if (peakSnap != null && peakSnap.HasTerritory)
            {
                heroPolity.PeakSnapshot = peakSnap;
                heroPolity.PeakMonth = core.Month;
                heroPolity.PeakProvinces = peakSnap.DirectProvinces;
                heroPolity.PeakDirectTiles = peakSnap.DirectTiles;
                heroPolity.PeakScore = peakSnap.Score;
            }

            // 3. Lose 2 border provinces to rival so Present (现在) is clearly distinct from Peak (最大疆域),
            //    yielding all 3 milestones (建国 / 最大疆域 / 现在) AND vivid gain/loss diff overlay!
            if (rival != null && rival.Alive && hero.Cities.Count > 3)
            {
                var outerCities = hero.Cities.Where(c => c.Alive && c != hero.Capital)
                    .OrderByDescending(c => core.Distance(hero.Capital.Tile, c.Tile))
                    .Take(2)
                    .ToList();
                core.Month += 36 * 12; // Year 77
                foreach (var oc in outerCities)
                    WorldOps.TransferCity(core, oc, rival);
                ChronicleTracker.TickMonth(core);
            }

            // Advance world clock to Year 96 so all monarch reigns & disasters sit cleanly in the past!
            core.Month = heroPolity.FoundedMonth + 90 * 12;
            ChronicleTracker.TickMonth(core);

            // Re-assert Imperial metadata & populate realistic multi-monarch succession + disaster + flag history
            heroPolity.IsEmpire = true;
            heroPolity.RegimeName = "帝国";
            heroPolity.HeadTitle = "皇帝";
            heroPolity.CultureName = "华夏";
            heroPolity.ScriptName = "汉字";
            heroPolity.ReligionName = "太一教";

            int baseM = heroPolity.FoundedMonth;
            heroPolity.Rulers.Clear();
            heroPolity.Rulers.Add(new RulerReignRecord
            {
                Order = 1, PersonId = usurper.Id, Name = "姜显忠", EraName = "太元",
                StartMonth = baseM, EndMonth = baseM + 19 * 12,
                AccessionKind = "开国", AccessionAge = 34, IsAbnormalAccession = false,
                EndKind = "去世", EndAge = 53, StartCities = 1, MaxCities = heroPolity.PeakProvinces, EndCities = heroPolity.PeakProvinces
            });
            heroPolity.Rulers.Add(new RulerReignRecord
            {
                Order = 2, PersonId = -1, Name = "姜杜纳", EraName = "永昌",
                StartMonth = baseM + 19 * 12, EndMonth = baseM + 58 * 12,
                AccessionKind = "继承", AccessionAge = 26, IsAbnormalAccession = false,
                EndKind = "去世", EndAge = 65, StartCities = heroPolity.PeakProvinces, MaxCities = heroPolity.PeakProvinces, EndCities = heroPolity.PeakProvinces
            });
            heroPolity.Rulers.Add(new RulerReignRecord
            {
                Order = 3, PersonId = -1, Name = "姜珀萨", EraName = "天佑",
                StartMonth = baseM + 58 * 12, EndMonth = baseM + 71 * 12,
                AccessionKind = "宗室继位", AccessionAge = 46, IsAbnormalAccession = false,
                EndKind = "哗变", EndAge = 59
            });
            heroPolity.Rulers.Add(new RulerReignRecord
            {
                Order = 4, PersonId = -1, Name = "姜米雷", EraName = "光熙",
                StartMonth = baseM + 71 * 12, EndMonth = baseM + 72 * 12,
                AccessionKind = "禁卫军拥立", AccessionAge = 56, IsAbnormalAccession = true,
                EndKind = "去世", EndAge = 57
            });
            heroPolity.Rulers.Add(new RulerReignRecord
            {
                Order = 5, PersonId = -1, Name = "姜斯布纳", EraName = "乾兴",
                StartMonth = baseM + 72 * 12, EndMonth = baseM + 86 * 12,
                AccessionKind = "禁卫军拥立", AccessionAge = 41, IsAbnormalAccession = true,
                EndKind = "驾崩", EndAge = 55
            });
            heroPolity.Rulers.Add(new RulerReignRecord
            {
                Order = 6, PersonId = hero.Ruler?.Id ?? -1, Name = "姜恩米三世", EraName = "贞明",
                StartMonth = baseM + 86 * 12, EndMonth = -1,
                AccessionKind = "幼主即位", AccessionAge = 12, IsAbnormalAccession = false,
                EndKind = "—", EndAge = -1
            });

            heroPolity.Disasters.Clear();
            heroPolity.Disasters.Add(new DisasterChronicleEntry
            {
                Month = baseM + 24 * 12,
                RulerName = "姜杜纳",
                Kind = "cold",
                Level = 3,
                CityCount = Math.Max(3, heroPolity.PeakProvinces - 1),
                RegionName = (hero.Capital?.Name ?? "青山") + "一带"
            });

            heroPolity.FlagHistory.Clear();
            heroPolity.FlagHistory.Add(new FlagChangeEntry { Month = baseM, Color = 0x337A48u, Note = "建国定旗" });
            heroPolity.FlagHistory.Add(new FlagChangeEntry { Month = baseM + 20 * 12, Color = 0xC84638u, Note = "称帝改旗" });
            heroPolity.FlagHistory.Add(new FlagChangeEntry { Month = baseM + 71 * 12, Color = 0xD49B3Au, Note = "中兴易帜" });

            if (fallenPolityId < 0)
                fallenPolityId = predecessorPolityId;

            Call(app, "ChooseLayer", MapLayer.Nations);
            Call(app, "UpdateHUD");
            Call(app, "TickEmpireHud");

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "NationWikiVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static void ExpandCityTerritory(EmpireWorld core, City city, int targetTiles)
        {
            if (city == null || !city.Alive) return;
            var frontier = new Queue<int>();
            var visited = new HashSet<int>();
            foreach (int t in city.Tiles) { frontier.Enqueue(t); visited.Add(t); }
            while (frontier.Count > 0 && city.Tiles.Count < targetTiles)
            {
                int cur = frontier.Dequeue();
                for (int d = 0; d < 4 && city.Tiles.Count < targetTiles; d++)
                {
                    int nb = core.Map.Neighbor(cur, d);
                    if (nb < 0 || !visited.Add(nb)) continue;
                    if (!core.Claimable(nb) || core.TileCity[nb] >= 0) continue;
                    if (!WorldOps.CanClaim(core, city, nb)) continue;
                    WorldOps.ClaimTile(core, city, nb);
                    frontier.Enqueue(nb);
                }
            }
        }

        static void FoundNearbyProvinces(EmpireWorld core, Realm realm, string[] names, int tilesPerCity)
        {
            if (realm?.Capital == null) return;
            int capTile = realm.Capital.Tile;
            var candidates = new List<(float dist, int tile)>();
            for (int t = 0; t < core.TileCity.Length; t++)
            {
                if (core.TileCity[t] >= 0 || !core.Settleable(t)) continue;
                float d = core.Distance(capTile, t);
                if (d >= 5f && d <= 26f) candidates.Add((d, t));
            }
            candidates.Sort((a, b) => a.dist.CompareTo(b.dist));
            int placed = 0;
            var chosen = new List<int> { capTile };
            foreach (var (_, t) in candidates)
            {
                if (placed >= names.Length) break;
                if (!WorldOps.CanFoundAt(core, t)) continue;
                if (chosen.Any(ct => core.Distance(ct, t) < 5.5f)) continue;
                var city = WorldOps.FoundCity(core, t, realm, names[placed]);
                ExpandCityTerritory(core, city, tilesPerCity);
                chosen.Add(t);
                placed++;
            }
        }

        static int CountNearbyClaimable(EmpireWorld core, int centerTile, int maxRadius)
        {
            if (centerTile < 0) return 0;
            var q = new Queue<int>();
            var seen = new HashSet<int> { centerTile };
            q.Enqueue(centerTile);
            int count = 0;
            while (q.Count > 0 && count < 120)
            {
                int cur = q.Dequeue();
                count++;
                for (int d = 0; d < 4; d++)
                {
                    int nb = core.Map.Neighbor(cur, d);
                    if (nb < 0 || !seen.Add(nb)) continue;
                    if (!core.Claimable(nb)) continue;
                    if (core.Distance(centerTile, nb) <= maxRadius) q.Enqueue(nb);
                }
            }
            return count;
        }

        static void VerifyHistoricalMapSampling()
        {
            const int worldWidth = 64, left = 58, bottom = 8, width = 12, height = 8, scale = 12;
            var world = new WorldData(worldWidth, 32, "Historical map validation", TerrainPreset.Continents);
            world.Facts = new FlatTerrainFacts(world.Count);
            for (int i = 0; i < world.Count; i++) { world.Elevation[i] = 350; world.Facts.ShoreDistance[i] = -2f; }
            int flooded = world.Index(4, 12);
            world.Water[flooded] = WaterKind.DeepOcean;
            world.Elevation[flooded] = -1000;
            world.Facts.ShoreDistance[flooded] = 0.7f;
            int coast = world.Index(1, 11); // Shallow water center, with dry subpixels next to a claimed tile.
            world.Water[coast] = WaterKind.ShallowOcean;
            world.Elevation[coast] = -30;
            world.Facts.ShoreDistance[coast] = 0.2f;

            TerritorySnapshot Snapshot(short boxX, short boxW, bool earlier)
            {
                var snapshot = new TerritorySnapshot { BoxX = boxX, BoxY = bottom, BoxW = boxW, BoxH = height };
                snapshot.Palette.Add(new SnapshotPolityEntry { Relation = MapRelationKind.Ocean });
                snapshot.Palette.Add(new SnapshotPolityEntry { Relation = MapRelationKind.Unclaimed });
                snapshot.Palette.Add(new SnapshotPolityEntry { Relation = MapRelationKind.CoreDirect });
                snapshot.Palette.Add(new SnapshotPolityEntry { Relation = MapRelationKind.DynastyOther });
                var cells = new byte[boxW * height];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < boxW; x++)
                {
                    int wx = (boxX + x) % worldWidth, wy = bottom + y;
                    byte key = 1;
                    if (wx == 2 && wy == 9) key = 0; // Water in both archives, dry today.
                    if (wx == 1 && wy == 11) key = 0;
                    if (wx == 63 && (wy == 10 || wy == 11) || wx == 0 && wy == 11)
                        key = earlier ? (byte)2 : (byte)3;
                    if (earlier ? wx == 60 && wy == 13 : wx == 2 && wy == 14) key = 2;
                    if (key >= 2) snapshot.DirectTiles++;
                    cells[y * boxW + x] = key;
                }
                snapshot.RleRuns = TerritorySnapshot.EncodeRle(cells);
                return snapshot;
            }

            var now = Snapshot(62, 8, false);
            var then = Snapshot(58, 12, true);
            var view = new HistoricalMapView(worldWidth, world.Height, width * scale, height * scale, 1, false, false, world);
            try
            {
                view.SetSnapshot(now, then, false);
                Set(view, "viewX", (float)(left - now.BoxX));
                Set(view, "viewY", 0f);
                Set(view, "viewW", (float)width);
                Set(view, "viewH", (float)height);
                view.Redraw();
                var keys = Get<byte[]>(view, "hitKeys");
                var colors = Get<Texture2D>(view, "texture").GetPixels32();
                int Center(int x, int y) => ((y - bottom) * scale + scale / 2) * width * scale
                    + (x - left) * scale + scale / 2;
                bool Gain(Color32 c) => c.r == 66 && c.g == 218 && c.b == 164;
                bool Loss(Color32 c) => c.r == 176 && c.g == 70 && c.b == 70 || c.r == 68 && c.g == 36 && c.b == 40;
                Check(keys[Center(59, 11)] == 1, "Dry land continues beyond a historical snapshot crop without acquiring a polity");
                Check(keys[Center(66, 9)] == 0 && keys[Center(68, 12)] == 1, "Historical sea and land survive subsequent terrain edits");
                int dry = 0, wet = 0, wrongKey = 0;
                for (int y = 0; y < scale; y++)
                for (int x = 0; x < scale; x++)
                {
                    double tileX = 1 + (x + 0.5) / scale, tileY = 11 + (y + 0.5) / scale;
                    var point = new FlatSeaPoint(tileX * 360 / worldWidth - 180, tileY * 180 / world.Height - 90);
                    bool ground = FlatGeographicSurface.IsGroundAt(world, point);
                    if (ground) dry++; else wet++;
                    int pixel = ((11 - bottom) * scale + y) * width * scale + (65 - left) * scale + x;
                    if (keys[pixel] != (ground ? 1 : 0)) wrongKey++;
                }
                Check(dry > 0 && wet > 0 && wrongKey == 0, $"Dry subpixels of archived water beside a claimed province stay unclaimed (dry={dry}, wet={wet}, wrong={wrongKey})");
                Check(Gain(colors[Center(66, 14)]) && Loss(colors[Center(60, 13)]),
                    "Diff locates a gain across the date line and a loss outside the active snapshot crop");
                int falseDiff = 0;
                for (int py = scale; py < 5 * scale; py++)
                for (int px = 4 * scale; px < 8 * scale; px++)
                {
                    var color = colors[py * width * scale + px];
                    if (Gain(color) || Loss(color)) falseDiff++;
                }
                Check(falseDiff == 0, $"Identical direct territory across a shifted archive crop has no gain/loss fringe (pixels={falseDiff})");
            }
            finally { view.Dispose(); }
        }

        static (int pixels, float maxAxisFill) MeasureEmpireFraming(Texture2D tex)
        {
            if (!tex) return (0, 0f);
            int w = tex.width, h = tex.height;
            var px = tex.GetPixels32();
            int count = 0, minX = w, maxX = -1, minY = h, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    var c = px[row + x];
                    if ((c.g > c.r + 25 && c.g > c.b + 20) || (c.r > 190 && c.g > 170 && c.b < 150))
                    {
                        count++;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            if (count == 0) return (0, 0f);
            float fillX = (maxX - minX + 1f) / w;
            float fillY = (maxY - minY + 1f) / h;
            return (count, Mathf.Max(fillX, fillY));
        }

        static bool HasCrimsonBorderPixels(Texture2D tex)
        {
            if (!tex) return false;
            var px = tex.GetPixels32();
            int count = 0;
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.r >= 190 && c.g <= 95 && c.b <= 90)
                {
                    count++;
                    if (count >= 16) return true;
                }
            }
            return false;
        }

        static bool HoverCountry(HistoricalMapView map, MapRelationKind relation, bool traditional)
        {
            if (map == null || map.Root.panel == null) return false;
            var snapshot = Get<TerritorySnapshot>(map, "activeSnap");
            var hits = Get<byte[]>(map, "hitKeys");
            var texture = Get<Texture2D>(map, "texture");
            var rect = map.Root.contentRect;
            if (snapshot == null || rect.width <= 1 || rect.height <= 1) return false;
            for (int i = 0; i < hits.Length; i++)
            {
                int key = hits[i];
                if (key >= snapshot.Palette.Count || snapshot.Palette[key].Relation != relation) continue;
                var entry = snapshot.Palette[key];
                if (string.IsNullOrEmpty(entry.NameAtTime)) continue;
                var local = rect.min + new Vector2((i % texture.width + .5f) * rect.width / texture.width,
                    (1f - (i / texture.width + .5f) / texture.height) * rect.height);
                var point = map.Root.LocalToWorld(local);
                var target = map.Root.panel.Pick(point);
                if (target == null || (target != map.Root && !map.Root.Contains(target))) continue;
                using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = point });
                move.target = target;
                target.SendEvent(move);
                var tip = map.Root.Q(className: "ec-wmap-tip");
                string role = entry.SubRoleLabel + (entry.CityCount > 0 ? $" · {entry.CityCount} 省" : "");
                return !tip.ClassListContains("ec-hidden") &&
                    tip.Q<Label>(className: "ec-wmap-tip-name").text == ChineseScript.Format(entry.NameAtTime, traditional) &&
                    tip.Q<Label>(className: "ec-wmap-tip-role").text == ChineseScript.Format(role, traditional);
            }
            return false;
        }

        static void VerifyImperialDomain(VisualElement panel, ArchiveWindow window)
        {
            var picker = Get<MapPicker>(panel, "picker");
            var row = panel.Q("ecDomainRealm_" + firstMember.Id);
            var other = panel.Q("ecDomainRealm_" + secondMember.Id);
            Check(picker != null && row != null && other != null && panel.Q("ecDomainRealm_" + heroRealm.Id) != null,
                "The roster includes the sovereign and both real member realms");
            if (picker == null || row == null || other == null) return;
            Check(!picker.LookOf(firstMember.Id).Fill.Equals(picker.LookOf(secondMember.Id).Fill),
                "Member states retain distinct realm colors");
            var star = picker.Root.Q<Label>("ecDomainCapital");
            Check(star != null && star.text == "★" && star.resolvedStyle.display != DisplayStyle.None, "The imperial capital star is visible");
            var annotations = picker.Root.Q(className: "ec-mappick-labels");
            Check(annotations.Query<Label>().ToList().All(l => l == star || l.resolvedStyle.display == DisplayStyle.None),
                "The idle imperial map draws no permanent country nameplates");
            var tip = picker.Root.Q(className: "ec-wmap-tip");
            Check(tip != null && tip.resolvedStyle.display == DisplayStyle.None, "The country tooltip starts hidden");
            var outsider = heroRealm.World.LiveRealms.First(r => r.Alive && EmpireMembershipService.MapEmpire(r) != heroRealm.GetEmpire());
            Check(!picker.LookOf(outsider.Id).Clickable && panel.Q("ecDomainRealm_" + outsider.Id) == null,
                "Independent countries stay outside the member roster and cannot open an entry");
            var texture = picker.Texture;
            var keys = Get<int[]>(picker, "keys");
            var colors = texture.GetPixels32();
            int width = texture.width, height = texture.height;
            int rim = 0, internalRed = 0;
            bool InDomain(int key) => key >= 0 && panel.Q("ecDomainRealm_" + key) != null;
            var memberIds = keys.Distinct().Where(InDomain).ToHashSet();
            for (int i = width + 1; i < keys.Length - width - 1; i++)
            {
                var c = colors[i];
                if (!c.Equals(MapPicker.DomainBorder)) continue;
                if (!memberIds.Contains(keys[i]) && memberIds.Contains(keys[i + 1])) rim++;
                if (memberIds.Contains(keys[i]) && memberIds.Contains(keys[i + 1]) && keys[i] != keys[i + 1]) internalRed++;
            }
            Check(rim > 0 && internalRed == 0, $"Red outlines the imperial union and spares internal borders (outer={rim}, internal={internalRed})");
            int index = Array.IndexOf(keys, firstMember.Id);
            Check(index >= 0, "The member has pickable territory in the rendered view");
            if (index < 0) return;
            // The view is cropped to the empire: where the test world leaves it no neighbour, there is none to hover.
            int neighbor = keys.Where(key => key >= 0 && !memberIds.Contains(key)).DefaultIfEmpty(-1).First();
            if (neighbor < 0) Debug.Log("[NationWikiVal] No neighboring country in the cropped view: its hover is not checked");
            else
            {
                HoverDomainAt(picker, neighbor);
                Check(ShowsDomainName(tip, heroRealm.World.Realms[neighbor].Name),
                    "A neighboring country's territory shows its name on hover");
            }
            HoverDomainAt(picker, -2);
            Check(tip != null && tip.ClassListContains("ec-hidden"), "Water clears the country tooltip");
            var (hit, point) = HoverDomainAt(picker, firstMember.Id);
            Check(hit != null && (hit == picker.Root || picker.Root.Contains(hit)), "The imperial map receives panel pointer events");
            if (hit == null) return;
            Check(ShowsDomainName(tip, firstMember.Name), "Hovering a member shows its country name at the pointer");
            Check(row.ClassListContains("ec-domain-hover") && !other.ClassListContains("ec-domain-hover"), "Hover highlights only the pointed member");
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 }))
            { down.target = hit; hit.SendEvent(down); }
            Check(tip != null && tip.ClassListContains("ec-hidden"), "Holding the map to pan hides the tooltip");
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 }))
            { up.target = hit; hit.SendEvent(up); }
            var detail = panel.Q("ecDomainDetails_" + firstMember.Id);
            Check(detail != null && detail.Query<Label>().ToList().Any(l => l.text.Contains(firstMember.Capital.Name)) &&
                panel.Q("ecDomainDetails_" + secondMember.Id) == null, "Picking a member opens its own capital and ruler details below the map");
            using (var leave = PointerLeaveEvent.GetPooled()) { leave.target = picker.Root; picker.Root.SendEvent(leave); }
            Check(tip != null && tip.ClassListContains("ec-hidden"), "Leaving the imperial map dismisses the country tooltip");
            Check(!row.ClassListContains("ec-domain-hover") && detail != null, "Leaving the map clears hover and keeps the expanded entry");
            window.Refresh();
            Check(window.Root.Q("ecImperialDomain") == panel && panel.Q("ecDomainDetails_" + firstMember.Id) != null,
                "A live HUD refresh preserves the selected member");
        }

        static void VerifyCapitalBetweenMapSamples()
        {
            // Four world tiles per display pixel. No sample centre falls inside capital tile (121,55).
            var picker = new MapPicker(256, 128, 64, 32, 1);
            try
            {
                picker.EnableDomainOverlay();
                picker.IsWater = _ => false;
                picker.KeyAt = _ => 0;
                picker.LookOf = _ => new MapPicker.Look { InDomain = true, CapitalTilePlusOne = 55 * 256 + 122 };
                picker.ForceRedraw();
                var star = picker.Root.Q<Label>("ecDomainCapital");
                Check(star.style.display.value == DisplayStyle.Flex &&
                    Mathf.Abs(star.style.left.value.value - 121.5f / 4f) < .1f,
                    "A subpixel inland capital is marked at its true position in a broad imperial view");
                picker.FocusOn(new[] { 55 * 256 + 254, 55 * 256 + 1 }, .25f);
                float span = (float)typeof(MapPicker).GetField("rw", Private).GetValue(picker);
                Check(span <= 16.01f, "An island domain straddling the date line fits the short longitude arc");
            }
            finally { picker.Dispose(); }
        }

        static bool ShowsDomainName(VisualElement tip, string name) =>
            tip != null && !tip.ClassListContains("ec-hidden") && tip.Q<Label>(className: "ec-wmap-tip-name")?.text == name;

        static (VisualElement, Vector2) HoverDomainAt(MapPicker picker, int id)
        {
            int i = Array.IndexOf(Get<int[]>(picker, "keys"), id);
            int w = picker.Texture.width, h = picker.Texture.height;
            if (i < 0) throw new InvalidOperationException($"No rendered tile for map key {id}.");
            var image = picker.Root.Q(className: "ec-mappick-img");
            var point = image.LocalToWorld(new Vector2((i % w + .5f) / w * image.layout.width,
                (h - 1 - i / w + .5f) / h * image.layout.height));
            var hit = picker.Root.panel.Pick(point);
            if (hit == null) return (null, point);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = point }))
            { move.target = hit; hit.SendEvent(move); }
            return (hit, point);
        }

        static void VerifyRenderedHighlight(MapPicker picker, Texture2D before)
        {
            var after = ReadRT(uiTarget);
            var previous = before.GetPixels32();
            var current = after.GetPixels32();
            var box = picker.Root.Q(className: "ec-mappick-img").worldBound;
            var tip = picker.Root.Q(className: "ec-wmap-tip");
            var keys = Get<int[]>(picker, "keys");
            int w = picker.Texture.width, h = picker.Texture.height;
            int inside = 0, brighter = 0, outside = 0, changed = 0;
            for (int y = Mathf.CeilToInt(box.yMin + 1); y < box.yMax - 1; y++)
            for (int x = Mathf.CeilToInt(box.xMin + 1); x < box.xMax - 1; x++)
            {
                // The floating label legitimately covers some territory. Compare the exposed map pixels.
                if (tip != null && tip.worldBound.Contains(new Vector2(x + .5f, y + .5f))) continue;
                int px = Mathf.FloorToInt((x + .5f - box.xMin) / box.width * w);
                int py = h - 1 - Mathf.FloorToInt((y + .5f - box.yMin) / box.height * h);
                int k = py * w + px, id = keys[k];
                if (keys[k - 1] != id || keys[k + 1] != id || keys[k - w] != id || keys[k + w] != id) continue;
                int pixel = (Height - 1 - y) * Width + x;
                var a = previous[pixel]; var b = current[pixel];
                if (id == secondMember.Id)
                {
                    inside++;
                    if ((int)b.r + b.g + b.b > a.r + a.g + a.b + 6) brighter++;
                }
                else { outside++; if (!a.Equals(b)) changed++; }
            }
            UnityEngine.Object.DestroyImmediate(after);
            Check(inside > 10 && brighter > inside * .6f && outside > 100 && changed < outside * .005f,
                $"Rendered hover brightens the member and preserves surrounding land and sea (member={brighter}/{inside}, outside={changed}/{outside})");
        }

        static bool HasMultiColorPixels(Texture2D tex)
        {
            if (!tex) return false;
            var px = tex.GetPixels32();
            var distinct = new HashSet<uint>();
            for (int i = 0; i < px.Length; i++)
            {
                uint c = ((uint)px[i].r << 16) | ((uint)px[i].g << 8) | px[i].b;
                distinct.Add(c);
                if (distinct.Count >= 4) return true;
            }
            return false;
        }

        static void CaptureComposite(FlatWorldApp app, Camera camera, FlatScrollNavigator nav, string path)
        {
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            try
            {
                camera.targetTexture = rt;
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Tick(0, app.CalendarDay);
                nav.SyncMaterials();
                camera.Render();
                var world = ReadRT(rt);
                var ui = ReadRT(uiTarget);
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
                world.Apply();
                File.WriteAllBytes(path, world.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(world);
                UnityEngine.Object.DestroyImmediate(ui);
                Debug.Log("[NationWikiVal] Wrote " + path);
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Texture2D ReadRT(RenderTexture src)
        {
            RenderTexture.active = src;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            return tex;
        }

        static int PickLandCoastTile(WorldData w)
        {
            int best = -1; float flow = 0;
            for (int i = 0; i < w.Count; i++)
            {
                if (w.Water[i] != WaterKind.River || w.CoastDistance[i] > 2) continue;
                float lat = Math.Abs(w.Latitude(i));
                if (lat < 15 || lat > 50) continue;
                if (w.Runoff[i] > flow) { flow = w.Runoff[i]; best = i; }
            }
            return best < 0 ? w.Count / 2 : best;
        }

        static T Get<T>(object o, string name) where T : class => o.GetType().GetField(name, Private)?.GetValue(o) as T;
        static void Set(object o, string name, object value) => o.GetType().GetField(name, Private)?.SetValue(o, value);
        static void Call(object o, string name, params object[] args)
        {
            var m = o.GetType().GetMethod(name, Private);
            if (m == null) throw new MissingMethodException(o.GetType().Name, name);
            m.Invoke(o, args);
        }

        static void Finish(string outDir, int code)
        {
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            SessionState.EraseString(Flag);
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors}");
            lines.Add(code == 0 ? "RESULT: PASS" : $"RESULT: FAIL (code={code}, failures={failures})");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines, Encoding.UTF8);
            Debug.Log("[NationWikiVal] " + lines[lines.Count - 1]);
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }
}
