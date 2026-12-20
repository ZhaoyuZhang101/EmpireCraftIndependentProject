using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // AncientWarfare 3.0 Phase 0 visual integration:
    //   1) Dual-layer hierarchical vassal political map (列国版图 / 宗主双层 + 下钻附庸 / 城市辖区)
    //      with wartime enemy highlight and blank-click return to top suzerain layer;
    //   2) FZbeiwei (北魏楷书) territory-adaptive calligraphy labels driven by AW3's PCA/envelope
    //      geometry engine (AW3TerritoryLabelGeometry), projecting smoothly at 60 FPS across
    //      ORBIS's 3D Globe, Strategic Atlas, and zoomed Local Surface without touching ORBIS shaders.
    public sealed partial class FlatWorldApp
    {
        AW3PoliticalMapMode selectedPoliticalMode = AW3PoliticalMapMode.Standard;
        AW3PoliticalMapMode aw3PoliticalMode => map && map.Layer == MapLayer.Ck3Atlas ? AW3PoliticalMapMode.Standard : selectedPoliticalMode;
        long aw3VassalFocusKey = -1L;
        const string Aw3LabelsPreference = "EmpireCraft.Map.TerritoryNames";
        bool aw3MapLabelsEnabled;
        MapLayer aw3ReturnLayer = MapLayer.Natural;
        IVisualElementScheduledItem aw3HoverUpdate;
        MapHoverTooltip aw3HoverTip;

        AW3MapLabelPlan aw3LabelPlan;
        EmpireWorld aw3LabelWorld;
        int aw3LabelRevision = -1, aw3LabelYear = -1;
        AW3PoliticalMapMode aw3LabelMode = AW3PoliticalMapMode.Standard;
        long aw3LabelFocusKey = -1L, aw3LabelActiveKey = -1L;
        AW3PoliticalMapMode coreOwnersMode = AW3PoliticalMapMode.Standard;
        long coreOwnersFocusKey = -1L, coreOwnersActiveKey = -1L;

        VisualElement aw3LabelLayer, aw3LegendBar;
        VisualElement aw3BtnStd, aw3BtnVassal, aw3BtnCity, aw3BtnFlags, aw3BtnLabels, aw3BtnDrill, aw3BtnUp;
        readonly List<Label> aw3CountryPool = new List<Label>();
        readonly List<Label> aw3CityPool = new List<Label>();
        readonly List<Rect> aw3PlacedBoxes = new List<Rect>(64);

        public AW3PoliticalMapMode Aw3PoliticalMode => aw3PoliticalMode;
        public long Aw3VassalFocusKey => aw3VassalFocusKey;
        public bool Aw3MapLabelsEnabled => aw3MapLabelsEnabled;
        public int Aw3VisibleCountryLabels { get; private set; }
        public int Aw3VisibleCityLabels { get; private set; }

        void InitAW3MapOverlay()
        {
            if (hud == null) return;
            aw3MapLabelsEnabled = PlayerPrefs.GetInt(Aw3LabelsPreference, 1) != 0;

            aw3LabelLayer = new VisualElement { name = "ecMapLabels", pickingMode = PickingMode.Ignore };
            aw3LabelLayer.AddToClassList("ec-aw3-labels");
            hud.Insert(0, aw3LabelLayer);
            aw3HoverTip = new MapHoverTooltip { name = "ecTerritoryHover" };
            hud.Insert(1, aw3HoverTip);

            // Compact political sub-mode controls tucked cleanly inside ecLegend (only visible on MapLayer.Nations).
            var legendScroll = hud.Q("ecLegendScroll");
            if (hudLegend != null && legendScroll != null)
            {
                aw3LegendBar = new VisualElement { name = "ecAw3LegendBar" };
                aw3LegendBar.AddToClassList("ec-aw3-lbar");
                aw3LegendBar.AddToClassList("ec-hidden");
                aw3BtnStd = Hud.MiniButton("列国", "各国疆域着色，再点一次返回先前图层", () => ToggleAW3PoliticalMode(AW3PoliticalMapMode.Standard));
                aw3BtnStd.name = "ecTerritoryStandard";
                aw3BtnVassal = Hud.MiniButton("宗主", "查看宗主与附庸，再点一次返回先前图层", () => ToggleAW3PoliticalMode(AW3PoliticalMapMode.VassalHierarchical));
                aw3BtnCity = Hud.MiniButton("城辖", "查看城市辖区，再点一次返回先前图层", () => ToggleAW3PoliticalMode(AW3PoliticalMapMode.CityDistricts));
                aw3BtnFlags = Hud.MiniButton("国旗", "各国领土涂本国国旗的底色、国旗纹样摆在领土中间，再点一次返回先前图层", () => ToggleAW3PoliticalMode(AW3PoliticalMapMode.Flags));
                aw3BtnFlags.name = "ecTerritoryFlags";
                aw3BtnLabels = Hud.MiniButton("国名", "常驻国名与城名。关闭后可悬停查看国名。", ToggleAW3MapLabels);
                aw3BtnLabels.name = "ecTerritoryNames";
                var fontsButton = Hud.MiniButton("字体", "地图国名用哪种书体：自动、游戏字体或指定字体，华夏国号用篆书", OpenTerritoryFonts);
                fontsButton.name = "ecTerritoryFonts";
                aw3BtnDrill = Hud.MiniButton("下钻", "下钻查看当前宗主国下辖诸侯/附庸", DrillActiveVassalSuzerain);
                aw3BtnUp = Hud.MiniButton("顶层", "返回宗主顶层视图（点海面/空白地亦可返回）", ExitAW3VassalDrill);
                aw3BtnDrill.AddToClassList("ec-hidden");
                aw3BtnUp.AddToClassList("ec-hidden");
                aw3LegendBar.Add(aw3BtnStd);
                aw3LegendBar.Add(aw3BtnVassal);
                aw3LegendBar.Add(aw3BtnCity);
                aw3LegendBar.Add(aw3BtnFlags);
                aw3LegendBar.Add(aw3BtnLabels);
                aw3LegendBar.Add(fontsButton);
                aw3LegendBar.Add(aw3BtnDrill);
                aw3LegendBar.Add(aw3BtnUp);
                hudLegend.Insert(hudLegend.IndexOf(legendScroll), aw3LegendBar);
                InitParchmentControls(legendScroll);
            }

            aw3HoverUpdate = hud.schedule.Execute(UpdateAW3Hover).Every(80);
            layerField.RegisterValueChangedCallback(_ => SyncAW3Visibility());
            SyncAW3Visibility();
        }

        void ToggleAW3PoliticalMode(AW3PoliticalMapMode mode)
        {
            if (layerField.index == (int)MapLayer.Nations && aw3PoliticalMode == mode)
                ChooseLayer(aw3ReturnLayer);
            else
                SetAW3PoliticalMode(mode);
        }

        public void SetAW3PoliticalMode(AW3PoliticalMapMode mode, long focusRealmKey = -1L)
        {
            selectedPoliticalMode = mode;
            aw3VassalFocusKey = mode == AW3PoliticalMapMode.VassalHierarchical ? focusRealmKey : -1L;
            if (layerField != null && layerField.index != (int)MapLayer.Nations)
                ChooseLayer(MapLayer.Nations);
            coreOwnersRevision = -1;
            aw3LabelRevision = -1;
            SyncCoreTerritory();
            SyncAW3LegendControls();
            UpdateAW3MapLabels();
            TickEmpireHud();
        }

        public void ToggleAW3MapLabels()
        {
            aw3MapLabelsEnabled = !aw3MapLabelsEnabled;
            PlayerPrefs.SetInt(Aw3LabelsPreference, aw3MapLabelsEnabled ? 1 : 0);
            SyncAW3Visibility();
            SyncAW3LegendControls();
        }

        void SyncAW3Visibility()
        {
            if (aw3LabelLayer == null) return;
            var layer = (MapLayer)layerField.index;
            bool political = FlatPalette.IsPolitical(layer);
            SyncParchmentVisibility();
            if (!political) aw3ReturnLayer = layer;
            bool visible = political && (!map || !map.InSettlementDetail);
            if (!visible || !aw3MapLabelsEnabled || layer != MapLayer.Ck3Atlas) ResetParchmentLabels();
            // Resolve pooled labels immediately, including while terrain textures are changing.
            UpdateAW3MapLabels();
            if (visible) aw3HoverUpdate.Resume();
            else { aw3HoverUpdate.Pause(); aw3HoverTip.Hide(); }
        }

        void UpdateAW3Hover()
        {
            var w = CoreHere();
            if (w != null && !Busy && pointerOnTerrain && !dragging && !screenshotMode &&
                navigation && map && map.ShowsPoliticalTerrain && toolField.index == 0 &&
                corePower == CorePower.None && root.panel?.Pick(editPointer) == viewport)
            {
                if (map.ShowsCk3Atlas)
                {
                    UpdateParchmentHover(w);
                    return;
                }
                int tile = navigation.Pick(ScreenPoint(editPointer));
                var realm = EffectiveRealmAt(w, tile);
                if (realm != null && realm.Alive)
                {
                    aw3HoverTip.Show(realm.Name);
                    aw3HoverTip.PositionAt(editPointer);
                    return;
                }
            }
            SetParchmentHover(0);
            aw3HoverTip.Hide();
        }

        public void DrillActiveVassalSuzerain()
        {
            var w = CoreHere();
            if (w == null || activeRealm == null || !activeRealm.Alive) return;
            var hierarchy = AW3VassalMapResolver.BuildHierarchy(w, -1L);
            long rep = hierarchy.ResolveRepresentative(activeRealm.Key);
            if (rep >= 0L && hierarchy.CanDrill(rep))
                SetAW3PoliticalMode(AW3PoliticalMapMode.VassalHierarchical, rep);
        }

        public void ExitAW3VassalDrill()
        {
            if (aw3VassalFocusKey < 0L) return;
            SetAW3PoliticalMode(AW3PoliticalMapMode.VassalHierarchical, -1L);
        }

        void HandleAW3MapSelection(Realm clickedRealm)
        {
            if (aw3PoliticalMode != AW3PoliticalMapMode.VassalHierarchical) return;
            if (clickedRealm == null || !clickedRealm.Alive)
            {
                if (aw3VassalFocusKey >= 0L) ExitAW3VassalDrill();
                return;
            }
            if (aw3VassalFocusKey >= 0L && aw3LabelPlan?.Hierarchy != null &&
                aw3LabelPlan.Hierarchy.ResolveRepresentative(clickedRealm.Key) < 0L)
            {
                // Clicking an unrelated outside realm returns cleanly to root suzerain layer.
                ExitAW3VassalDrill();
            }
        }

        void SyncAW3LegendControls()
        {
            if (aw3LegendBar == null) return;
            SyncParchmentVisibility();
            bool onNations = CoreHere() != null && layerField != null && layerField.index == (int)MapLayer.Nations;
            aw3LegendBar.EnableInClassList("ec-hidden", !onNations);
            if (!onNations) return;

            Hud.State(aw3BtnStd, false, aw3PoliticalMode == AW3PoliticalMapMode.Standard);
            Hud.State(aw3BtnVassal, false, aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical);
            Hud.State(aw3BtnCity, false, aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts);
            Hud.State(aw3BtnFlags, false, aw3PoliticalMode == AW3PoliticalMapMode.Flags);
            Hud.State(aw3BtnLabels, false, aw3MapLabelsEnabled);

            var w = CoreHere();
            bool inDrill = aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical && aw3VassalFocusKey >= 0L;
            bool canDrillActive = false;
            if (aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical && !inDrill && w != null && activeRealm != null && activeRealm.Alive)
            {
                var h = aw3LabelPlan?.Hierarchy ?? AW3VassalMapResolver.BuildHierarchy(w, -1L);
                long rep = h.ResolveRepresentative(activeRealm.Key);
                canDrillActive = rep >= 0L && h.CanDrill(rep);
            }
            aw3BtnDrill?.EnableInClassList("ec-hidden", !canDrillActive);
            aw3BtnUp?.EnableInClassList("ec-hidden", !inDrill);

            if (hudLegendTitle != null)
            {
                if (aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical)
                {
                    var focusRealm = inDrill && w != null ? w.RealmByKey(aw3VassalFocusKey) : null;
                    hudLegendTitle.text = focusRealm != null ? $"宗主附庸 · {focusRealm.Name}" : "宗主双层版图";
                }
                else if (aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts)
                {
                    hudLegendTitle.text = "城市辖区版图";
                }
                else if (aw3PoliticalMode == AW3PoliticalMapMode.Flags)
                {
                    hudLegendTitle.text = "国旗版图";
                }
            }
            if (hudLegendText != null && aw3PoliticalMode != AW3PoliticalMapMode.Standard)
            {
                if (aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical)
                    hudLegendText.text = inDrill
                        ? "已下钻宗主体系：显示直属核心与各附庸国界；敌国染赤，点空白或「顶层」返回。"
                        : "宗主与附庸合并为同系色块（附庸略暗）；敌国染赤，选宗主可「下钻」观诸侯。";
                else if (aw3PoliticalMode == AW3PoliticalMapMode.Flags)
                    hudLegendText.text = "各方领土涂国旗的底色，旗上的纹样缩小摆在领土中间；帝国取中央国的旗，邻国底色太近时偏向本国色。";
                else
                    hudLegendText.text = "按城池辖区明暗分区并描出城界，缩放即可查看北魏楷书城名。";
            }
        }

        // Paints ORBIS _OwnerTex pixels according to the active AW3 political sub-mode.
        void PaintCoreTerritoryPixels(EmpireWorld w, Color32[] pixels)
        {
            int size = Math.Min(pixels.Length, w.TileCity.Length);
            var tileCity = w.TileCity;
            var cities = w.Cities;

            if (aw3PoliticalMode == AW3PoliticalMapMode.Flags)
            {
                PaintFlagTerritory(w, pixels);
                return;
            }

            if (aw3PoliticalMode == AW3PoliticalMapMode.Standard || aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts)
            {
                for (int t = 0; t < size; t++)
                {
                    int c = tileCity[t];
                    var realm = c < 0 || c >= cities.Count || !cities[c].Alive ? null : cities[c].Realm;
                    pixels[t] = realm == null || !realm.Alive ? default : RealmInk(realm);
                }
                PaintClaimedWilderness(w, pixels, null);
                return;
            }

            // AW3 Dual-layer Hierarchical Vassal mode (宗主双层)
            var hierarchy = AW3VassalMapResolver.BuildHierarchy(w, aw3VassalFocusKey);
            var enemies = AW3VassalMapResolver.GetWarEnemyKeys(w, activeRealm);
            bool drillMode = !hierarchy.IsRoot;

            // Precompute per-realm display Color32 so the inner tile loop is O(1).
            var realmTints = new Dictionary<int, Color32>(w.LiveRealms.Count);
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var realm = w.LiveRealms[i];
                if (realm == null || !realm.Alive) continue;
                long repKey = hierarchy.ResolveRepresentative(realm.Key);
                Realm repRealm = repKey >= 0L ? w.RealmByKey(repKey) : null;

                uint baseCol;
                float mul;
                byte borderId;
                if (drillMode)
                {
                    if (repRealm != null)
                    {
                        baseCol = repRealm.Color;
                        mul = realm.Key == repKey ? 1.04f : 0.86f;
                        borderId = (byte)(repRealm.Id % 255 + 1);
                    }
                    else
                    {
                        // Outside the focused suzerain domain: dim calmly for visual focus.
                        baseCol = realm.Color;
                        mul = 0.42f;
                        borderId = (byte)(realm.Id % 255 + 1);
                    }
                }
                else
                {
                    var useRealm = repRealm ?? realm;
                    baseCol = useRealm.Color;
                    mul = realm.Key == useRealm.Key ? 1.0f : 0.84f;
                    borderId = (byte)(useRealm.Id % 255 + 1);
                }

                float fr = ((baseCol >> 16) & 0xFF) * mul;
                float fg = ((baseCol >> 8) & 0xFF) * mul;
                float fb = (baseCol & 0xFF) * mul;

                bool isEnemy = enemies.Contains(realm.Key) || (repKey >= 0L && enemies.Contains(repKey));
                if (isEnemy)
                {
                    fr = Mathf.Lerp(fr, 232f, 0.42f);
                    fg = Mathf.Lerp(fg, 56f, 0.42f);
                    fb = Mathf.Lerp(fb, 48f, 0.42f);
                }

                realmTints[realm.Id] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fr), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fg), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fb), 0, 255),
                    borderId);
            }

            for (int t = 0; t < size; t++)
            {
                int c = tileCity[t];
                var realm = c < 0 || c >= cities.Count || !cities[c].Alive ? null : cities[c].Realm;
                pixels[t] = realm != null && realm.Alive && realmTints.TryGetValue(realm.Id, out var tint) ? tint : default;
            }
            PaintClaimedWilderness(w, pixels, realmTints);
        }

        // City index per tile (wilderness held by a realm goes with the nearest of its cities only through the realm
        // colour, so it carries no district) and a sea flag, so the shader neither votes sea into a border nor draws
        // a district line along the coast.
        static void PaintCoreCityPixels(EmpireWorld w, Color32[] pixels)
        {
            int size = Math.Min(pixels.Length, w.TileCity.Length);
            var tileCity = w.TileCity;
            var cities = w.Cities;
            var water = w.Map.Water;
            for (int t = 0; t < size; t++)
            {
                int c = tileCity[t];
                int id = c >= 0 && c < cities.Count && cities[c].Alive ? c + 1 : 0;
                byte sea = (byte)(FlatTerrainAnalysis.AreaWater(water[t]) ? 255 : 0);
                pixels[t] = new Color32((byte)(id & 0xFF), (byte)((id >> 8) & 0xFF), sea, 255);
            }
        }

        static Color32 RealmInk(Realm realm) => new Color32((byte)(realm.Color >> 16), (byte)(realm.Color >> 8),
            (byte)realm.Color, (byte)(realm.Id % 255 + 1));

        static void PaintClaimedWilderness(EmpireWorld world, Color32[] pixels, Dictionary<int, Color32> vassalTints)
        {
            // Visit the registered wilderness only. The city-district layer shows direct city land.
            foreach (var region in WildernessSystem.Regions)
            foreach (int tile in region.Zones)
            {
                if ((uint)tile >= pixels.Length || world.TileCity[tile] >= 0) continue;
                var realm = ClaimedWildernessAt(world, tile);
                if (realm == null) continue;
                if (vassalTints == null) pixels[tile] = RealmInk(realm);
                else if (vassalTints.TryGetValue(realm.Id, out var tint)) pixels[tile] = tint;
            }
        }

        void EnsureAW3LabelPlan(EmpireWorld w)
        {
            if (map.ShowsCk3Atlas)
            {
                aw3LabelRevision = -1;
                aw3LabelPlan = GetParchmentLabels(w);
                return;
            }
            long activeKey = activeRealm != null && activeRealm.Alive ? activeRealm.Key : -1L;
            if (aw3LabelPlan != null &&
                ReferenceEquals(aw3LabelWorld, w) &&
                aw3LabelRevision == w.TerritoryRevision &&
                aw3LabelYear == w.Year &&
                aw3LabelMode == aw3PoliticalMode &&
                aw3LabelFocusKey == aw3VassalFocusKey &&
                aw3LabelActiveKey == activeKey)
                return;

            aw3LabelWorld = w;
            aw3LabelRevision = w.TerritoryRevision;
            aw3LabelYear = w.Year;
            aw3LabelMode = aw3PoliticalMode;
            aw3LabelFocusKey = aw3VassalFocusKey;
            aw3LabelActiveKey = activeKey;
            aw3LabelPlan = AW3TerritoryLabelBuilder.Build(w, aw3PoliticalMode, aw3VassalFocusKey, activeRealm);
        }

        void UpdateAW3MapLabels()
        {
            if (aw3LabelLayer == null) return;
            var w = CoreHere();
            bool visible = w != null && !Busy && !screenshotMode && aw3MapLabelsEnabled &&
                           FlatPalette.IsPolitical((MapLayer)layerField.index) &&
                           navigation != null && viewCamera != null && map != null &&
                           map.ShowsPoliticalTerrain;

            UpdateDistrictMarks(visible ? w : null);
            if (!visible)
            {
                if (parchmentInk?.Placements.Count > 0) parchmentInk.Hide();
                HideLabelPool(aw3CountryPool, 0);
                HideLabelPool(aw3CityPool, 0);
                Aw3VisibleCountryLabels = 0;
                Aw3VisibleCityLabels = 0;
                return;
            }

            EnsureAW3LabelPlan(w);
            if (aw3LabelPlan == null)
            {
                if (parchmentInk?.Placements.Count > 0) parchmentInk.Hide();
                HideLabelPool(aw3CountryPool, 0);
                HideLabelPool(aw3CityPool, 0);
                Aw3VisibleCountryLabels = Aw3VisibleCityLabels = 0;
                return;
            }

            if (map.ShowsCk3Atlas)
            {
                HideLabelPool(aw3CountryPool, 0);
                HideLabelPool(aw3CityPool, 0);
                parchmentInk ??= new FlatNaturalGeographyInk();
                Aw3VisibleCountryLabels = parchmentInk.DrawTerritories(w, aw3LabelPlan, navigation, viewCamera,
                    dragging || navigation.IsZoomMoving, SealRealm);
                Aw3VisibleCityLabels = 0;
                return;
            }
            if (parchmentInk?.Placements.Count > 0) parchmentInk.Hide();

            var camRect = viewCamera.pixelRect;
            float panelW = aw3LabelLayer.layout.width;
            float panelH = aw3LabelLayer.layout.height;
            if (panelW <= 8f || panelH <= 8f || camRect.width <= 8f || camRect.height <= 8f) return;

            // Invert ScreenPoint in the label layer's coordinates. The camera may occupy
            // only part of the HUD when the viewport is inset.
            Rect screenInLayer = root.ChangeCoordinatesTo(aw3LabelLayer, root.contentRect);
            float scaleX = screenInLayer.width / Screen.width;
            float scaleY = screenInLayer.height / Screen.height;
            var viewportInLayer = new Rect(screenInLayer.xMin + camRect.x * scaleX,
                screenInLayer.yMax - camRect.yMax * scaleY, camRect.width * scaleX, camRect.height * scaleY);
            aw3PlacedBoxes.Clear();

            // 1) Country / Suzerain calligraphy labels (Civilization observation shows ONLY country names in FZbeiwei!)
            int usedCountry = 0;
            bool showCountries = true;
            bool inVassalDrill = aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical && aw3VassalFocusKey >= 0L;
            if (showCountries)
            {
                var list = aw3LabelPlan.CountryLabels;
                int maxCountries = 36;
                for (int i = 0; i < list.Count && usedCountry < maxCountries; i++)
                {
                    var e = list[i];
                    if (string.IsNullOrWhiteSpace(e.FormattedName)) continue;
                    if (!ProjectLabelEntry(w, e, screenInLayer, viewportInLayer, scaleX, scaleY, panelW, panelH,
                            out float px, out float py, out float angleDeg, out float localPxPerTile, out float limbFade))
                        continue;

                    int glyphLen = Math.Max(1, e.DisplayName.Trim().Length);
                    float lengthShrink = 1f / Mathf.Pow(Mathf.Max(1f, glyphLen / 2.8f), 0.55f);
                    // TileSize is the fitted box's glyph height (the mod's placement), so the name fills its box.
                    float geoPx = e.TileSize * localPxPerTile;
                    // On Global Atlas & 3D Globe (low px/tile), keep substantial kingdoms & suzerains
                    // readable with prominence-weighted calligraphy scaled gently by name length.
                    float drillScale = inVassalDrill ? 0.82f : 1.0f;
                    float prominencePx = (inVassalDrill || e.AreaTiles >= 12)
                        ? Mathf.Max(inVassalDrill ? 13f : 0f,
                            Mathf.Sqrt(Mathf.Max(1f, e.AreaTiles)) * Mathf.Lerp(1.55f, 2.15f, Mathf.InverseLerp(1.0f, 6.0f, localPxPerTile)) * lengthShrink * drillScale)
                        : 0f;
                    float rawPx = localPxPerTile < 10f ? Mathf.Max(geoPx, prominencePx) : geoPx;
                    // A newly settled polity may occupy a single subpixel tile from orbit.
                    // Keep its name legible in open space; the area-sorted collision pass
                    // still gives established neighbours first use of the screen.
                    if (rawPx < 9.5f && !navigation.IsGlobe) continue;
                    float maxCountryPx = (inVassalDrill && localPxPerTile < 4f) ? 22f : 160f;
                    float fontPx = Mathf.Clamp(rawPx, 12f, maxCountryPx);
                    float boxScale = inVassalDrill ? 0.68f : 0.84f;
                    float boxW = Mathf.Max(22f, e.FormattedName.Length * fontPx * boxScale);
                    float boxH = fontPx * (inVassalDrill ? 0.92f : 1.08f);
                    var box = new Rect(px - boxW * 0.5f, py - boxH * 0.5f, boxW, boxH);
                    if (OverlapsPlaced(box))
                    {
                        if (!inVassalDrill || !TryNudgeFreeBox(ref px, ref py, boxW, boxH, panelW, panelH, out box))
                            continue;
                    }
                    aw3PlacedBoxes.Add(box);

                    var lbl = AcquireCountryLabel(usedCountry++);
                    // 铭牌字体 (TerritoryFonts): the chosen calligraphy, or the small seal for Huaxia names.
                    bool sealName = e.EntityKey >= 0 && TerritoryFonts.SealHuaxia && SealRealm(w, e.EntityKey) && TerritoryFonts.Seal.HasValue;
                    lbl.SetCaption(e, sealName);
                    lbl.style.fontSize = fontPx;
                    lbl.style.translate = new Translate(px - panelW * .5f, py - panelH * .5f);
                    lbl.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(angleDeg)));
                    lbl.EnableInClassList("ec-aw3-lbl-enemy", e.IsEnemy);
                    lbl.EnableInClassList("ec-aw3-lbl-suzerain", !e.IsEnemy && e.HasDirectVassals && aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical);
                    // Fade country calligraphy subtly when zoomed ultra-close into city level or near globe horizon
                    float zoomAlpha = localPxPerTile > 42f ? Mathf.Lerp(0.95f, 0.42f, Mathf.InverseLerp(42f, 80f, localPxPerTile)) : 0.96f;
                    lbl.style.opacity = zoomAlpha * limbFade;
                    lbl.RemoveFromClassList("ec-hidden");
                }
            }
            HideLabelPool(aw3CountryPool, usedCountry);
            Aw3VisibleCountryLabels = usedCountry;

            // 2) City calligraphy labels disabled in Civilization Observation: only country names use FZbeiwei calligraphy!
            HideLabelPool(aw3CityPool, 0);
            Aw3VisibleCityLabels = 0;
        }

        bool ProjectLabelEntry(
            EmpireWorld w,
            AW3MapLabelEntry e,
            Rect screenInLayer,
            Rect viewportInLayer,
            float scaleX,
            float scaleY,
            float panelW,
            float panelH,
            out float panelX,
            out float panelY,
            out float screenAngleDeg,
            out float localPxPerTile,
            out float limbFade)
        {
            panelX = panelY = screenAngleDeg = localPxPerTile = 0f;
            limbFade = 1f;
            double u = e.TileX / w.Width;
            double v = Math.Max(0.002, Math.Min(0.998, e.TileY / w.Height));
            var loc = PlanetCoordinateSystem.FromMapUV(u, v);
            if (!navigation.TryProjectLocationToScreen(loc, out Vector2 sp)) return false;

            panelX = screenInLayer.xMin + sp.x * scaleX;
            panelY = screenInLayer.yMax - sp.y * scaleY;
            if (panelX < -60f || panelX > panelW + 60f || panelY < 52f || panelY > panelH - 44f)
                return false;

            // On the 3D Globe, keep calligraphy gracefully inside the visible planetary disc so long
            // names never poke past the atmosphere rim into outer space.
            if (navigation.IsGlobe)
            {
                float rNorm = Vector2.Distance(new Vector2(panelX, panelY), viewportInLayer.center) / Mathf.Max(1f, viewportInLayer.height * 0.44f);
                if (rNorm > 0.95f) return false;
                limbFade = Mathf.Clamp01(Mathf.InverseLerp(0.95f, 0.78f, rNorm));
            }

            // Project a 1-tile east probe to capture exact local scale & tangent angle on Globe/Atlas/LocalSurface.
            double uEast = ((e.TileX + 1f) % w.Width) / w.Width;
            var locEast = PlanetCoordinateSystem.FromMapUV(uEast, v);
            float eastAngleDeg = 0f;
            if (navigation.TryProjectLocationToScreen(locEast, out Vector2 spEast))
            {
                float dx = (spEast.x - sp.x) * scaleX;
                float dy = -(spEast.y - sp.y) * scaleY; // invert Y for UI Toolkit downward axis
                localPxPerTile = Mathf.Sqrt(dx * dx + dy * dy);
                if (localPxPerTile > 0.25f && localPxPerTile < panelW * 0.4f)
                    eastAngleDeg = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                else
                    localPxPerTile = navigation.IsGlobe ? (panelH * 0.72f / w.Height) : navigation.PixelsPerTile;
            }
            else
            {
                localPxPerTile = navigation.IsGlobe ? (panelH * 0.72f / w.Height) : navigation.PixelsPerTile;
            }

            // Tile-space e.AngleDeg is CCW (Y-up); UI Toolkit rotation is CW (Y-down), so subtract.
            screenAngleDeg = eastAngleDeg - e.AngleDeg;
            while (screenAngleDeg > 90f) screenAngleDeg -= 180f;
            while (screenAngleDeg < -90f) screenAngleDeg += 180f;
            return localPxPerTile > 0.4f || (e.IsCountry && navigation.IsGlobe);
        }

        bool OverlapsPlaced(Rect candidate)
        {
            for (int i = 0; i < aw3PlacedBoxes.Count; i++)
                if (aw3PlacedBoxes[i].Overlaps(candidate)) return true;
            return false;
        }

        static readonly Vector2[] NudgeDirections =
        {
            Vector2.up, Vector2.down, Vector2.right, Vector2.left,
            new(1, 1), new(-1, 1), new(1, -1), new(-1, -1), new(0, 2), new(0, -2)
        };

        bool TryNudgeFreeBox(ref float px, ref float py, float boxW, float boxH, float panelW, float panelH, out Rect placed)
        {
            float stepY = boxH + 4f;
            float stepX = boxW * 0.65f + 6f;
            foreach (var direction in NudgeDirections)
            {
                float nx = px + direction.x * stepX, ny = py + direction.y * stepY;
                if (nx < 30f || nx > panelW - 30f || ny < 60f || ny > panelH - 50f) continue;
                var cand = new Rect(nx - boxW * 0.5f, ny - boxH * 0.5f, boxW, boxH);
                if (!OverlapsPlaced(cand))
                {
                    px = nx; py = ny; placed = cand;
                    return true;
                }
            }
            placed = default;
            return false;
        }

        CountryMapLabel AcquireCountryLabel(int index)
        {
            if (index < aw3CountryPool.Count) return (CountryMapLabel)aw3CountryPool[index];
            var lbl = new CountryMapLabel { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            lbl.AddToClassList("ec-aw3-lbl");
            lbl.AddToClassList("ec-aw3-lbl-country");
            aw3LabelLayer.Add(lbl);
            aw3CountryPool.Add(lbl);
            return lbl;
        }

        sealed class CountryMapLabel : Label
        {
            string nameOnMap;
            float curvature;
            bool seal;

            public void SetCaption(AW3MapLabelEntry entry, bool useSeal)
            {
                var font = useSeal ? TerritoryFonts.Seal : TerritoryFonts.Main;
                style.unityFontDefinition = font.HasValue ? new StyleFontDefinition(font.Value) : StyleKeyword.Null;
                if (nameOnMap == entry.FormattedName && curvature == entry.Curvature && seal == useSeal) return;
                nameOnMap = entry.FormattedName;
                curvature = entry.Curvature;
                seal = useSeal;
                text = ArcText(seal ? TerritoryFonts.SealText(nameOnMap) : nameOnMap, curvature);
            }
        }

        // The mod bends a name along its territory (TerritoryLabelArc): each glyph rises by curvature * halfSpan * (1 - n^2)
        // and turns with the curve. Here that is per-glyph rich text: <voffset> lifts, <rotate> tilts.
        static string ArcText(string name, float curvature)
        {
            name = name ?? "";
            int n = name.Length;
            if (n < 3 || Mathf.Abs(curvature) < 0.01f) return name;
            // Express lift in em so a zoom changes glyph size without rebuilding the rich text.
            float halfSpan = n * 0.5f;
            var sb = new System.Text.StringBuilder(n * 40);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) / n * 2f - 1f;
                float lift = curvature * halfSpan * (1f - t * t);
                float tilt = -Mathf.Atan(2f * curvature * t) * Mathf.Rad2Deg;
                sb.Append("<voffset=").Append(lift.ToString("0.000", inv)).Append("em><rotate=")
                  .Append(tilt.ToString("0.0", inv)).Append('>').Append(name[i]).Append("</rotate></voffset>");
            }
            return sb.ToString();
        }

        // Huaxia realms outside modern regimes write their names in the small seal (the mod's UseSealName).
        static bool SealRealm(EmpireWorld w, long key)
        {
            var realm = w.RealmByKey(key);
            return realm != null && realm.GetRegime()?.type != RegimeType.Modern && realm.GetEmpireCraftCulture() == "Huaxia";
        }

        static void HideLabelPool(List<Label> pool, int startIndex)
        {
            for (int i = startIndex; i < pool.Count; i++)
                pool[i].AddToClassList("ec-hidden");
        }
    }
}
