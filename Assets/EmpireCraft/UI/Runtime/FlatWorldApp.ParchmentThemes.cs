using System;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        ParchmentTheme parchmentTheme = ParchmentTheme.Political;
        ParchmentThemeMap thematicMap;
        EmpireWorld districtWorld;
        int districtRevision = -1, themeCityCount;
        Vector4 publishedThemePage;
        float nextThemePoll;
        Texture2D themeDistricts, themeColors, earthThemeColors, boundDistricts, boundColors, boundEarthCk3Crop, boundEarthLocToSlot;
        Vector4 publishedEarthCk3Bounds, publishedEarthCk3Size, publishedEarthLocMeta;
        ParchmentProvinceSurface provinceSurface;
        EarthDivisionLevel earthDivisionLevel = EarthDivisionLevel.Province;
        bool earthDivisionAutoZoom = true;
        readonly System.Collections.Generic.List<EarthDivisionScope> earthDrillStack = new();
        int earthDrillRevision;
        EarthDivisionLevel earthSelectedDivLevel = EarthDivisionLevel.Province;
        ushort earthSelectedDivId;
        bool earthLastClickPeeled;
        readonly System.Collections.Generic.Dictionary<EarthDivisionLevel, VisualElement> earthDivisionButtons = new();
        VisualElement earthDivisionLevelsRow, earthDivisionAutoBtn;
        int hoverProvince;
        string hoverLocationName;
        EarthDivisionLevel hoverDivisionLevel = EarthDivisionLevel.Province;
        EarthDivisionLevel hoverVisibleLevel = EarthDivisionLevel.Province;
        ushort hoverVisibleDivId;
        int hoverDrillRev = -1;
        string provinceTip;
        VisualElement politicalLevelsRow;
        ScrollView themeLegend;
        WaterKind themePickedWater;
        Vector2? themePickedCell;
        static readonly int ThemeId = Shader.PropertyToID("_ParchmentTheme");
        static readonly int DistrictsId = Shader.PropertyToID("_ParchmentDistricts");
        static readonly int ThemeColorsId = Shader.PropertyToID("_ParchmentThemeColors");
        static readonly int EarthCk3CropId = Shader.PropertyToID("_EarthCk3Crop");
        static readonly int EarthLocToSlotId = Shader.PropertyToID("_EarthLocToSlot");
        static readonly int EarthCk3BoundsId = Shader.PropertyToID("_EarthCk3Bounds");
        static readonly int EarthCk3SizeId = Shader.PropertyToID("_EarthCk3Size");
        static readonly int EarthLocMetaId = Shader.PropertyToID("_EarthLocMeta");

        EmpireWorld titlePreferencesWorld;
        static string TitlePreferenceKey(EmpireWorld world) => world.Map.Preset==TerrainPreset.Earth
            ? "orbis.atlas.syncEarthTitles" : "orbis.atlas.syncWorldTitles";

        void ReadTitlePreferences(EmpireWorld core)
        {
            if (core==null || titlePreferencesWorld==core) return;
            titlePreferencesWorld=core;
            core.SyncProvinceNames=PlayerPrefs.GetInt(TitlePreferenceKey(core),
                core.Map.Preset==TerrainPreset.Earth ? 0 : 1)!=0;
        }

        static string ProvinceRenameHint(EmpireWorld core,int id,string culture)
        {
            var owner=DistrictTitles.Owner(core,id);
            return owner==null ? $"仅修改「{culture}」文化下的叫法" :
                $"同时更名首府「{owner.Name}」及所辖 {CityExpansionPatch.ProvinceCount(owner)} 个自然省";
        }

        void ChangeTitleMode()
        {
            var core=CoreHere();
            if (core==null) return;
            ReadTitlePreferences(core);
            core.SyncProvinceNames=!core.SyncProvinceNames;
            PlayerPrefs.SetInt(TitlePreferenceKey(core),core.SyncProvinceNames ? 1 : 0);
            PlayerPrefs.Save();
            CloseParchmentProvinceRename();
            CloseHudInfoProvinceRename();
            if (core.Map.Preset==TerrainPreset.Earth)
            {
                ClearEarthDrill();
                earthDivisionAutoZoom=false;
                earthDivisionLevel=EarthDivisionLevel.Province;
            }
            hoverProvinceNameRev=-1;
            hoverProvince=0;
            provinceTip=null;
            hudInfoSource=null;
            SyncCoreTerritory();
            RefreshThemeLegend();
            RefreshParchmentCard();
            PublishParchmentFocus();
            UpdateAW3MapLabels();
            UpdateHudInfo();
        }

        void SetParchmentTheme(ParchmentTheme topic)
        {
            if (topic == parchmentTheme) return;
            CloseParchmentProvinceRename();
            if (parchmentTheme == ParchmentTheme.NaturalProvinces) ClearEarthDrill();
            parchmentTheme = topic;
            if (topic == ParchmentTheme.NaturalProvinces) SyncEarthAutoZoomDivision(applyNow: false);
            parchmentHover = 0;
            parchmentSelected = null;
            aw3HoverTip.Hide();
            SyncCoreTerritory();
            if (topic == ParchmentTheme.Political)
                parchmentSelected = FlatTerrainAnalysis.AreaWater(themePickedWater) ? null : ParchmentAt(CoreHere(), parchmentTile);
            PublishParchmentFocus();
            UpdateNaturalGeographyLabels();
            UpdateAW3MapLabels();
            SyncParchmentModeBar(parchmentVisible);
            RefreshThemeLegend();
            RefreshParchmentCard();
        }

        void InitThemeLegend()
        {
            earthDivisionLevelsRow = new VisualElement { name = "ecEarthDivisionLevels" };
            earthDivisionLevelsRow.AddToClassList("ec-parchment-row");
            earthDivisionLevelsRow.AddToClassList("ec-hidden");
            parchmentLevels.Insert(1, earthDivisionLevelsRow);
            earthDivisionAutoBtn = Hud.MiniButton("自动", "随镜头缩放自动逐层展开（次大陆→区域→地区→省→省内小地名），点击区块亦可手动剥开", SetEarthDivisionAutoZoom);
            earthDivisionAutoBtn.name = "ecEarthDivisionAuto";
            earthDivisionAutoBtn.AddToClassList("ec-parchment-level");
            earthDivisionLevelsRow.Add(earthDivisionAutoBtn);
            AddDivision(EarthDivisionLevel.Location, "地段", "固定按最小地段（县级）着色并显示地段名");
            AddDivision(EarthDivisionLevel.Province, "省", "固定按省份着色，拉近自动显现内层地段名");
            AddDivision(EarthDivisionLevel.Area, "地区", "固定按历史地区着色，点击可逐层剥开");
            AddDivision(EarthDivisionLevel.Region, "区域", "固定按宏观地理区域着色，点击可逐层剥开");
            AddDivision(EarthDivisionLevel.Subcontinent, "次大陆", "固定按次大陆板块着色，点击可逐层剥开");

            themeLegend = new ScrollView(ScrollViewMode.Vertical) { name = "ecParchmentThemeLegend" };
            themeLegend.style.maxHeight = 74;
            themeLegend.contentContainer.style.flexDirection = FlexDirection.Row;
            themeLegend.contentContainer.style.flexWrap = Wrap.Wrap;
            themeLegend.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            themeLegend.AddToClassList("ec-hidden");
            parchmentLevels.Insert(2, themeLegend);

            void AddDivision(EarthDivisionLevel level, string text, string hint)
            {
                var button = Hud.MiniButton(text, hint, () => SetEarthDivisionLevel(level));
                button.name = "ecEarthDivision" + level;
                button.AddToClassList("ec-parchment-level");
                earthDivisionLevelsRow.Add(button);
                earthDivisionButtons.Add(level, button);
            }
        }

        static string EarthDivisionTierName(EarthDivisionLevel level) => level switch
        {
            EarthDivisionLevel.Location => "地段",
            EarthDivisionLevel.Province => "省",
            EarthDivisionLevel.Area => "地区",
            EarthDivisionLevel.Region => "区域",
            EarthDivisionLevel.Subcontinent => "次大陆",
            _ => "省"
        };

        static string EarthDivisionChildTierName(EarthDivisionLevel level) => level switch
        {
            EarthDivisionLevel.Subcontinent => "区域",
            EarthDivisionLevel.Region => "地区",
            EarthDivisionLevel.Area => "省",
            EarthDivisionLevel.Province => "地段",
            _ => ""
        };

        static void SetMiniButtonLabel(VisualElement button, string text, string tooltip)
        {
            if (button == null) return;
            var lbl = button.Q<Label>();
            if (lbl != null) lbl.text = text;
            button.tooltip = tooltip;
        }

        bool CanDrillEarthDivision =>
            parchmentTheme == ParchmentTheme.NaturalProvinces &&
            World?.Preset == TerrainPreset.Earth &&
            provinceSurface?.HasEarthDivisions == true &&
            earthSelectedDivId > 0 &&
            earthSelectedDivLevel > EarthDivisionLevel.Location &&
            EarthProvinceTemplate.TryGetDefault()?.IsDivisionImpassable(earthSelectedDivLevel, earthSelectedDivId, false) == false;

        void ClearEarthDrill()
        {
            bool changed = earthDrillStack.Count > 0 || earthSelectedDivId != 0 || earthLastClickPeeled;
            earthDrillStack.Clear();
            earthSelectedDivId = 0;
            earthSelectedDivLevel = earthDivisionLevel;
            earthLastClickPeeled = false;
            if (changed)
            {
                earthDrillRevision++;
                parchmentDivisionLabelPlan = null;
            }
        }

        void SetEarthDivisionAutoZoom()
        {
            bool wasAuto = earthDivisionAutoZoom && earthDrillStack.Count == 0;
            earthDivisionAutoZoom = true;
            earthDrillStack.Clear();
            earthSelectedDivId = 0;
            earthLastClickPeeled = false;
            var autoLevel = ComputeEarthAutoZoomLevel(earthDivisionLevel);
            if (wasAuto && autoLevel == earthDivisionLevel) return;
            earthDivisionLevel = autoLevel;
            earthSelectedDivLevel = autoLevel;
            earthDrillRevision++;
            parchmentHover = 0;
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            aw3HoverTip?.Hide();
            parchmentDivisionLabelPlan = null;
            SyncCoreTerritory();
            PublishParchmentFocus();
            RefreshThemeLegend();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
        }

        EarthDivisionLevel ComputeEarthAutoZoomLevel(EarthDivisionLevel current)
        {
            if (World == null || navigation == null || viewCamera == null) return EarthDivisionLevel.Province;
            float normHrPx = (8192f / Mathf.Max(1f, World.Width * Mathf.Max(0.01f, navigation.PixelsPerTile))) *
                (Mathf.Max(480f, viewCamera.pixelRect.height) / 900f);
            return EarthProvinceTemplate.ResolveAutoZoomLevel(normHrPx, current);
        }

        void SyncEarthAutoZoomDivision(bool applyNow = true)
        {
            if (Busy || !earthDivisionAutoZoom || parchmentTheme != ParchmentTheme.NaturalProvinces ||
                World?.Preset != TerrainPreset.Earth || navigation == null || viewCamera == null)
                return;
            if (applyNow && !parchmentVisible) return;
            if (provinceSurface?.HasEarthDivisions != true && EarthProvinceTemplate.TryGetDefault()?.HasDivisions != true)
                return;

            var next = ComputeEarthAutoZoomLevel(earthDivisionLevel);
            if (next == earthDivisionLevel) return;

            var prev = earthDivisionLevel;
            earthDivisionLevel = next;
            if (earthDrillStack.Count > 0)
            {
                if (next < prev)
                {
                    // Zooming in: fold away coarser outer peel frames so ALL regions unfold together to `next`,
                    // while keeping any even-deeper local peel intact!
                    int keepFrom = 0;
                    while (keepFrom < earthDrillStack.Count && earthDrillStack[keepFrom].Level >= next)
                        keepFrom++;
                    if (keepFrom > 0) earthDrillStack.RemoveRange(0, keepFrom);
                }
                else
                {
                    // Zooming out: fold back up cleanly together.
                    earthDrillStack.Clear();
                }
            }
            earthSelectedDivLevel = next;
            earthSelectedDivId = 0;
            earthLastClickPeeled = earthDrillStack.Count > 0;
            earthDrillRevision++;
            parchmentDivisionLabelPlan = null;
            parchmentHover = 0;
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            aw3HoverTip?.Hide();
            if (applyNow)
            {
                SyncCoreTerritory();
                PublishParchmentFocus();
                RefreshThemeLegend();
                RefreshParchmentCard();
            }
        }

        void SetEarthDivisionLevel(EarthDivisionLevel level)
        {
            if (!earthDivisionAutoZoom && level == earthDivisionLevel && earthDrillStack.Count == 0) return;
            earthDivisionAutoZoom = false;
            earthDivisionLevel = level;
            earthDrillStack.Clear();
            earthSelectedDivLevel = level;
            earthSelectedDivId = 0;
            earthLastClickPeeled = false;
            earthDrillRevision++;
            parchmentHover = 0;
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            aw3HoverTip?.Hide();
            parchmentDivisionLabelPlan = null;
            SyncCoreTerritory();
            PublishParchmentFocus();
            RefreshThemeLegend();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
        }

        bool TryHandleEarthDivisionClick(Vector2? cell, WaterKind water)
        {
            if (World?.Preset != TerrainPreset.Earth || provinceSurface?.HasEarthDivisions != true)
                return false;
            if (!PickEarthVisibleDivision(cell, water,
                    out var visLevel, out ushort visDivId, out bool visImpass,
                    out _, out _, out _, out _, out _, out _) ||
                visImpass || visDivId == 0)
            {
                earthSelectedDivId = 0;
                earthLastClickPeeled = false;
                return false;
            }

            // In default unpeeled 省 mode, 1st click selects (preserving 改名 & inspection) and 2nd click peels into 地段.
            if (earthDivisionLevel == EarthDivisionLevel.Province && earthDrillStack.Count == 0)
            {
                bool again = earthSelectedDivLevel == EarthDivisionLevel.Province && earthSelectedDivId == visDivId;
                if (again)
                    return ApplyEarthDrillClick(visLevel, visDivId);
                earthSelectedDivLevel = EarthDivisionLevel.Province;
                earthSelectedDivId = visDivId;
                earthLastClickPeeled = false;
                return false;
            }

            // In macro division tiers (次大陆/区域/地区) or once already peeling, every click peels open one layer immediately!
            if (visLevel > EarthDivisionLevel.Location)
                return ApplyEarthDrillClick(visLevel, visDivId);

            earthSelectedDivLevel = EarthDivisionLevel.Location;
            earthSelectedDivId = visDivId;
            earthLastClickPeeled = false;
            return false;
        }

        bool ApplyEarthDrillClick(EarthDivisionLevel clickedLevel, ushort clickedId)
        {
            var tpl = EarthProvinceTemplate.TryGetDefault();
            if (tpl == null || !tpl.ApplyDrillClick(earthDrillStack, earthDivisionLevel, clickedLevel, clickedId))
                return false;
            earthSelectedDivLevel = clickedLevel;
            earthSelectedDivId = clickedId;
            earthLastClickPeeled = true;
            earthDrillRevision++;
            parchmentDivisionLabelPlan = null;
            parchmentHover = 0;
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            aw3HoverTip?.Hide();
            SyncCoreTerritory();
            PublishParchmentFocus();
            RefreshThemeLegend();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
            RevealParchment(parchmentLevels);
            return true;
        }

        void PopEarthDrill()
        {
            if (earthDrillStack.Count == 0) return;
            earthDrillStack.RemoveAt(earthDrillStack.Count - 1);
            earthSelectedDivId = 0;
            earthSelectedDivLevel = earthDivisionLevel;
            earthLastClickPeeled = earthDrillStack.Count > 0;
            earthDrillRevision++;
            parchmentDivisionLabelPlan = null;
            parchmentHover = 0;
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            aw3HoverTip?.Hide();
            SyncCoreTerritory();
            PublishParchmentFocus();
            RefreshThemeLegend();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
            RevealParchment(parchmentLevels);
        }

        string BuildEarthDrillBreadcrumb(EmpireWorld core)
        {
            if (earthDrillStack.Count == 0) return "";
            var tpl = EarthProvinceTemplate.TryGetDefault();
            var sb = new System.Text.StringBuilder("已展开：");
            for (int i = 0; i < earthDrillStack.Count; i++)
            {
                if (i > 0) sb.Append(" › ");
                var scope = earthDrillStack[i];
                bool owned = core != null && ParchmentProvinceLabels.IsEarthDivisionOwned(core, scope.Level, scope.Id);
                string nm = owned ? tpl?.GetDivisionName(scope.Level, scope.Id) : null;
                sb.Append(!string.IsNullOrEmpty(nm) ? nm : "无主" + EarthDivisionTierName(scope.Level));
            }
            string childTier = EarthDivisionChildTierName(earthDrillStack[earthDrillStack.Count - 1].Level);
            if (!string.IsNullOrEmpty(childTier)) sb.Append("（").Append(childTier).Append("）");
            return sb.ToString();
        }

        void RefreshThemeLegend()
        {
            if (themeLegend == null) return;
            bool political = parchmentTheme == ParchmentTheme.Political;
            bool earthDivisions = parchmentTheme == ParchmentTheme.NaturalProvinces &&
                World?.Preset == TerrainPreset.Earth &&
                (provinceSurface?.HasEarthDivisions == true || EarthProvinceTemplate.TryGetDefault()?.HasDivisions == true);
            politicalLevelsRow.EnableInClassList("ec-hidden", !political);
            earthDivisionLevelsRow?.EnableInClassList("ec-hidden", !earthDivisions);
            if (earthDivisions)
            {
                earthDivisionAutoBtn?.EnableInClassList("ec-sel", earthDivisionAutoZoom);
                foreach (var pair in earthDivisionButtons)
                    pair.Value.EnableInClassList("ec-sel", !earthDivisionAutoZoom && pair.Key == earthDivisionLevel);
            }
            themeLegend.EnableInClassList("ec-hidden", political);
            themeLegend.Clear();
            if (political) return;
            if (parchmentTheme == ParchmentTheme.NaturalProvinces)
            {
                var core=CoreHere();
                ReadTitlePreferences(core);
                bool synced=core?.SyncProvinceNames==true;
                if (core!=null)
                {
                    var names=Hud.MiniButton(synced ? "省名随城" : "独立省名",
                        "切换首府辖区与自然省界。省名随城时，改名同时修改首府与辖下各省。",ChangeTitleMode);
                    names.name="ecSyncProvinceNames";
                    names.EnableInClassList("ec-sel",synced);
                    themeLegend.Add(names);
                }
                string desc = earthDivisions
                    ? (earthDrillStack.Count > 0
                        ? "点击区块继续逐层剥开，点「上一级」收起"
                        : earthDivisionAutoZoom
                            ? "缩放自动逐层展开至省并显内层地段名，点击可剥开"
                            : earthDivisionLevel switch
                            {
                                EarthDivisionLevel.Location => "按地段（县级）精细着色，点选查层级",
                                EarthDivisionLevel.Area => "按地区着色 · 点击任意地区剥开省界",
                                EarthDivisionLevel.Region => "按区域着色 · 点击任意区域逐层剥开",
                                EarthDivisionLevel.Subcontinent => "按次大陆着色 · 点击任意板块逐层剥开",
                                _ => "外层为省，拉近显地段名，再点可剥开"
                            })
                : synced ? "同色同府，点选后星标首府、圆点标村镇" : "各色为独立自然省，点选可查面积与地名";
                var note = Hud.Text(desc, "ec-parchment-note");
                note.style.flexShrink = 1;
                themeLegend.Add(note);
            }
            else if (parchmentTheme == ParchmentTheme.Terrain)
            {
                Chip("低地", 0xd1ccb3); Chip("高地", 0xb3a38a); Chip("冰雪", 0xe8e6d1);
                Chip("浅海", 0x8cb0b3); Chip("深海", 0x5c8294);
            }
            else
            {
                if (thematicMap?.Theme == parchmentTheme)
                    foreach (var item in thematicMap.Legend) Chip(item.Name, item.Color);
                Chip("无资料", 0xcac4b0);
            }

            void Chip(string name, uint color)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginRight = 8;
                var swatch = new VisualElement();
                swatch.style.width = 9; swatch.style.height = 9; swatch.style.marginRight = 3;
                swatch.style.backgroundColor = (Color)new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
                row.Add(swatch); row.Add(Hud.Text(name, "ec-parchment-note"));
                themeLegend.Add(row);
            }
        }

        bool EnsureProvinceSurface(WorldData mapData, out bool published)
        {
            published = false;
            if (mapData?.NaturalProvinces == null) return false;
            if (provinceSurface == null || !provinceSurface.Matches(mapData))
            {
                provinceSurface?.Dispose();
                provinceSurface = new ParchmentProvinceSurface(mapData);
            }
            var core=CoreHere();
            ReadTitlePreferences(core);
            published = provinceSurface.Publish(core);
            return true;
        }

        void BindEarthCk3Crop(ParchmentProvinceSurface surface, float subBorderAlpha = 0f, Texture2D locLutOverride = null)
        {
            var crop = surface != null && surface.HasEarthShape ? surface.EarthCk3Crop : null;
            var locLut = crop && surface.HasEarthLocations ? (locLutOverride ? locLutOverride : surface.EarthLocToSlot) : null;
            var bounds = crop ? surface.EarthCk3Bounds : Vector4.zero;
            var size = crop ? surface.EarthCk3Size : Vector4.zero;
            var locMeta = locLut ? surface.EarthLocMeta(subBorderAlpha) : Vector4.zero;
            if (!ReferenceEquals(crop, boundEarthCk3Crop))
            {
                Shader.SetGlobalTexture(EarthCk3CropId, crop ? crop : Texture2D.blackTexture);
                boundEarthCk3Crop = crop;
            }
            if (!ReferenceEquals(locLut, boundEarthLocToSlot))
            {
                Shader.SetGlobalTexture(EarthLocToSlotId, locLut ? locLut : Texture2D.blackTexture);
                boundEarthLocToSlot = locLut;
            }
            if (bounds != publishedEarthCk3Bounds)
            {
                Shader.SetGlobalVector(EarthCk3BoundsId, bounds);
                publishedEarthCk3Bounds = bounds;
            }
            if (size != publishedEarthCk3Size)
            {
                Shader.SetGlobalVector(EarthCk3SizeId, size);
                publishedEarthCk3Size = size;
            }
            if (locMeta != publishedEarthLocMeta)
            {
                Shader.SetGlobalVector(EarthLocMetaId, locMeta);
                publishedEarthLocMeta = locMeta;
            }
        }

        bool TryPublishEarthThemeColors(EmpireWorld world)
        {
            if (world?.Map == null || world.Map.Preset != TerrainPreset.Earth ||
                !EnsureProvinceSurface(world.Map, out _) || !provinceSurface.HasEarthShape)
                return false;

            int count = provinceSurface.ColorCount;
            const int stride = 256;
            int rows = Math.Max(1, (count + stride - 1) / stride);
            int texH = Mathf.NextPowerOfTwo(rows);
            if (!earthThemeColors || earthThemeColors.width != stride || earthThemeColors.height != texH)
            {
                if (earthThemeColors) Destroy(earthThemeColors);
                earthThemeColors = new Texture2D(stride, texH, TextureFormat.RGBAFloat, false, true)
                { name = "Atlas Earth province theme colors", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };
            }

            var provinces = world.Map.NaturalProvinces;
            var pixels = earthThemeColors.GetPixelData<Color>(0);
            pixels[0] = default;
            for (int slot = 1; slot < count; slot++)
            {
                int pid = provinceSurface.ProvinceIdOfSlot(slot);
                var tiles = pid > 0 ? provinces.TilesOf(pid) : null;
                if (tiles == null || tiles.Count == 0) { pixels[slot] = default; continue; }
                int cityId = -1;
                bool mixed = false;
                for (int i = 0; i < tiles.Count; i++)
                {
                    int t = tiles[i];
                    if ((uint)t >= (uint)world.TileCity.Length) continue;
                    int cid = world.TileCity[t];
                    if (cid < 0) continue;
                    if (cityId < 0) cityId = cid;
                    else if (cityId != cid) { mixed = true; break; }
                }
                if (mixed) return false;
                var group = cityId >= 0 ? thematicMap?.ForCity(cityId)?.Category : null;
                uint rgb = group?.Color ?? 0;
                pixels[slot] = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f,
                    (rgb & 255) / 255f, group?.Ink ?? 0);
            }
            earthThemeColors.Apply(false, false);
            return true;
        }

        // A province-index field and a separate color table let all topics reuse district geography.
        // The CPU picker reads this texture's retained CPU data, including while a camera gesture defers publication.
        void SyncThemeSurface(EmpireWorld world)
        {
            bool newWorld = districtWorld != world;
            if (newWorld)
            {
                ReleaseThemeSurface();
                districtWorld = world;
                if (coreOwnersWorld != world) parchmentTile = -1;
                parchmentSelected = null;
                parchmentHover = 0;
            }
            if (parchmentTheme == ParchmentTheme.Terrain)
            {
                BindEarthCk3Crop(null);
                BindThemePage(new Vector4(1, 0, 0, 0));
                return;
            }
            if (parchmentTheme == ParchmentTheme.NaturalProvinces)
            {
                if (!EnsureProvinceSurface(world.Map, out bool published))
                {
                    BindEarthCk3Crop(null);
                    BindThemePage(new Vector4(1, 0, 0, 0));
                    return;
                }
                if (published) { PublishParchmentFocus(); RefreshThemeLegend(); RefreshParchmentCard(); }
                if (world.Map.Preset == TerrainPreset.Earth && provinceSurface.HasEarthDivisions &&
                    (earthDivisionLevel != EarthDivisionLevel.Province || earthDrillStack.Count > 0))
                {
                    provinceSurface.EnsureEarthDivisionOverlay(earthDivisionLevel, earthDrillStack, earthDrillRevision,
                        out var divColors, out int divCount, out var divLut);
                    var activeChildTier = earthDrillStack.Count > 0
                        ? (EarthDivisionLevel)Math.Max(0, (int)earthDrillStack[earthDrillStack.Count - 1].Level - 1)
                        : earthDivisionLevel;
                    float subAlpha = activeChildTier switch
                    {
                        EarthDivisionLevel.Location => 0f,
                        EarthDivisionLevel.Area => 0.15f,
                        EarthDivisionLevel.Region => 0.10f,
                        EarthDivisionLevel.Subcontinent => 0.08f,
                        _ => 0.22f
                    };
                    SetAtlasTextures(provinceSurface.Districts, divColors);
                    BindEarthCk3Crop(provinceSurface, subAlpha, divLut);
                    BindThemePage(new Vector4(2, divColors.width, divCount, 0));
                    return;
                }
                SetAtlasTextures(provinceSurface.Districts, provinceSurface.Colors);
                BindEarthCk3Crop(provinceSurface, 0.22f);
                BindThemePage(new Vector4(2, provinceSurface.Colors.width, provinceSurface.ColorCount, 0));
                return;
            }
            bool newPage = thematicMap?.Theme != parchmentTheme;
            bool moving = navigation && (navigation.IsZoomMoving || navigation.IsPointerDragging);
            bool districtChange = districtRevision != world.TerritoryRevision;
            bool publishDistrict = !themeDistricts || (districtChange && (!moving || newPage));
            if (publishDistrict)
            {
                if (!themeDistricts)
                {
                    themeDistricts = new Texture2D(world.Width, world.Height, TextureFormat.RGBA32, false, true)
                    { name = "Atlas city districts", filterMode = FilterMode.Point, anisoLevel = 0 };
                }
                if (BitConverter.IsLittleEndian) themeDistricts.SetPixelData(world.TileCity, 0);
                else
                {
                    var pixels = themeDistricts.GetPixelData<Color32>(0);
                    for (int i = 0; i < world.TileCity.Length; i++)
                    {
                        int id = world.TileCity[i];
                        pixels[i] = new Color32((byte)id, (byte)(id >> 8), (byte)(id >> 16), (byte)(id >> 24));
                    }
                }
                themeDistricts.Apply(false, false);
                districtRevision = world.TerritoryRevision;
            }

            bool poll = !moving && Time.unscaledTime >= nextThemePoll;
            if (poll || newPage || publishDistrict) nextThemePoll = Time.unscaledTime + .75f;
            bool refreshed = newPage || publishDistrict || (poll && thematicMap.RefreshValues());
            if (refreshed)
            {
                thematicMap = new ParchmentThemeMap(world, parchmentTheme, CompletedLotsForParchment);
                int count = world.Cities.Count;
                int width = Mathf.NextPowerOfTwo(Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count))));
                int height = Mathf.Max(1, (count + width - 1) / width);
                if (!themeColors || themeColors.width != width || themeColors.height != height)
                {
                    if (themeColors) Destroy(themeColors);
                    themeColors = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true)
                    { name = "Atlas city colors", filterMode = FilterMode.Point, anisoLevel = 0 };
                }
                var pixels = themeColors.GetPixelData<Color>(0);
                for (int i = 0; i < count; i++)
                {
                    var group = thematicMap.ForCity(i)?.Category;
                    uint rgb = group?.Color ?? 0;
                    pixels[i] = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f,
                        (rgb & 255) / 255f, group?.Ink ?? 0);
                }
                themeColors.Apply(false, false);
                themeCityCount = count;
                parchmentHover = 0;
                PublishParchmentFocus();
                RefreshThemeLegend();
            }
            if (poll || newPage || publishDistrict) RefreshParchmentCard();

            // On Earth, reuse the exact 8192x4096 2-tier EU5 map for Religion/Culture/Government/Population/Development too.
            if (world.Map.Preset == TerrainPreset.Earth &&
                ((!earthThemeColors || refreshed) ? TryPublishEarthThemeColors(world) : (provinceSurface != null && provinceSurface.HasEarthShape && earthThemeColors)))
            {
                SetAtlasTextures(provinceSurface.Districts, earthThemeColors);
                BindEarthCk3Crop(provinceSurface, 0.13f);
                BindThemePage(new Vector4(2, earthThemeColors.width, provinceSurface.ColorCount, 0));
                return;
            }

            SetAtlasTextures(themeDistricts, themeColors);
            BindEarthCk3Crop(null);
            BindThemePage(new Vector4(2, themeColors.width, themeCityCount, 0));
        }

        void SetAtlasTextures(Texture2D districts, Texture2D colors)
        {
            if (!ReferenceEquals(districts, boundDistricts)) Shader.SetGlobalTexture(DistrictsId, districts);
            if (!ReferenceEquals(colors, boundColors)) Shader.SetGlobalTexture(ThemeColorsId, colors);
            boundDistricts = districts;
            boundColors = colors;
        }

        void BindThemePage(Vector4 page)
        {
            if (page == publishedThemePage) return;
            publishedThemePage = page;
            Shader.SetGlobalVector(ThemeId, page);
        }

        int? CompletedLotsForParchment(int cityId) =>
            townDemo ? townDemo.ParchmentCompletedLots(districtWorld, cityId) : null;

        Vector2 ThemeCell(PlanetLocation where) => new Vector2(
            (float)(PlanetCoordinateSystem.MapU(where) * World.Width), (float)(PlanetCoordinateSystem.MapV(where) * World.Height));

        int ThemeCityId(int tile, Vector2? cell)
        {
            if (thematicMap?.Theme != parchmentTheme || !themeDistricts || districtWorld == null ||
                (uint)tile >= districtWorld.TileCity.Length) return -1;
            var pixels = themeDistricts.GetPixelData<Color32>(0);
            int Id(int index)
            {
                var rgba = pixels[index];
                return rgba.r | (rgba.g << 8) | (rgba.b << 16) | (rgba.a << 24);
            }
            if (!cell.HasValue) return Id(tile);
            int width = districtWorld.Width, height = districtWorld.Height;
            var p = cell.Value - new Vector2(.5f,.5f);
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            int left = FMath.Wrap(x, width), right = (left + 1) % width;
            int bottom = Mathf.Clamp(y, 0, height-1) * width, top = Mathf.Clamp(y+1, 0, height-1) * width;
            return thematicMap.PickCity(Id(bottom+left), Id(bottom+right), Id(top+left), Id(top+right), p.x-x, p.y-y,
                World?.Facts?.RiverCurves, cell.Value.x, cell.Value.y, x, y);
        }

        ParchmentThemeMap.District ThemeAt(int tile, Vector2? cell) => thematicMap?.ForCity(ThemeCityId(tile, cell));

        bool PickEarthVisibleDivision(
            Vector2? cell, WaterKind water,
            out EarthDivisionLevel visLevel, out ushort visDivId, out bool visImpassable,
            out int divisionInk, out int provinceId,
            out string locationName, out string areaName, out string regionName, out string subName)
        {
            visLevel = earthDivisionLevel; visDivId = 0; visImpassable = false;
            divisionInk = 0; provinceId = 0;
            locationName = areaName = regionName = subName = null;
            if (World == null || World.Preset != TerrainPreset.Earth || !cell.HasValue ||
                FlatTerrainAnalysis.AreaWater(water) ||
                provinceSurface == null || !provinceSurface.HasEarthLocations || !provinceSurface.Matches(World))
                return false;
            return provinceSurface.PickEarthVisibleDivision(cell.Value.x / World.Width, cell.Value.y / World.Height,
                earthDivisionLevel, earthDrillStack,
                out visLevel, out visDivId, out visImpassable,
                out provinceId, out divisionInk,
                out locationName, out areaName, out regionName, out subName);
        }

        bool PickEarthSubLocation(
            Vector2? cell, WaterKind water,
            out int divisionInk, out string locationName, out string areaName, out string regionName, out string subName) =>
            PickEarthVisibleDivision(cell, water, out _, out _, out _, out divisionInk, out _,
                out locationName, out areaName, out regionName, out subName);

        int PickNaturalProvince(int tile, Vector2? cell, WaterKind water)
        {
            var provinces = World?.NaturalProvinces;
            if (provinces == null || (uint)tile >= World.Count || FlatTerrainAnalysis.AreaWater(water)) return 0;
            if (!cell.HasValue) return provinces.ProvinceAt(tile);
            if (World.Preset == TerrainPreset.Earth &&
                provinceSurface != null && provinceSurface.HasEarthShape && provinceSurface.Matches(World))
            {
                int earthPid = provinceSurface.PickEarthProvince(cell.Value.x / World.Width, cell.Value.y / World.Height);
                if (earthPid > 0) return earthPid;
            }
            var p = cell.Value - new Vector2(.5f,.5f);
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            int south = Mathf.Clamp(y, 0, World.Height - 1), north = Mathf.Clamp(y + 1, 0, World.Height - 1);
            return ParchmentThemeMap.PickNaturalProvince(provinces.ProvinceAt(World.Index(x, south)),
                provinces.ProvinceAt(World.Index(x + 1, south)), provinces.ProvinceAt(World.Index(x, north)),
                provinces.ProvinceAt(World.Index(x + 1, north)), p.x - x, p.y - y,
                World.Facts?.RiverCurves, cell.Value.x, cell.Value.y, x, y);
        }

        City SurveyedCity(int id)
        {
            if (districtWorld == null || (uint)id >= districtWorld.Cities.Count) return null;
            var city = districtWorld.Cities[id];
            return city?.Alive == true && city.Realm?.Alive == true ? city : null;
        }

        string MissingThemeRecord() => parchmentTheme switch {
            ParchmentTheme.Religion => "尚无当地宗教记录",
            ParchmentTheme.Culture => "尚无当地文化记录",
            ParchmentTheme.Development => "尚无竣工建筑记录",
            _ => "尚无该主题记录" };

        void ReleaseThemeSurface()
        {
            BindThemePage(Vector4.zero);
            BindEarthCk3Crop(null);
            SetAtlasTextures(null, null);
            provinceSurface?.Dispose();
            provinceSurface = null;
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            hoverDrillRev = -1;
            hoverProvinceNameRev = -1;
            hoverProvinceTerritoryRev = -1;
            provinceTip = null;
            ClearEarthDrill();
            CloseParchmentProvinceRename();
            if (themeDistricts) Destroy(themeDistricts);
            if (themeColors) Destroy(themeColors);
            if (earthThemeColors) Destroy(earthThemeColors);
            themeDistricts = themeColors = earthThemeColors = null;
            thematicMap = null;
            districtWorld = null;
            districtRevision = -1;
        }

        string TerrainDetail(int tile, WaterKind water)
        {
            int height = World.Elevation[tile];
            if (!SameSurface(water, World.Water[tile])) return WaterName(water) + " · 精细岸线";
            if (FlatTerrainAnalysis.AreaWater(water)) return WaterName(water) + " · 水深 " + Math.Max(0, World.WaterLevel[tile] - height) + " 米";
            return BiomeName(World.Biomes[tile]) + " · 海拔 " + height + " 米";
        }

        void RefreshThemeCard()
        {
            bool earthDrilled = parchmentTheme == ParchmentTheme.NaturalProvinces &&
                World?.Preset == TerrainPreset.Earth && earthDrillStack.Count > 0;
            parchmentBack.EnableInClassList("ec-hidden", !earthDrilled);
            if (earthDrilled) SetMiniButtonLabel(parchmentBack, "上一级", "收起一层，返回上一级地理划分");
            parchmentWiki.AddToClassList("ec-hidden");
            parchmentDrill.AddToClassList("ec-hidden");
            parchmentRenameBtn?.AddToClassList("ec-hidden");
            parchmentContext.text = parchmentTheme switch {
                ParchmentTheme.NaturalProvinces => World?.Preset == TerrainPreset.Earth
                    ? (earthDrilled ? BuildEarthDrillBreadcrumb(CoreHere())
                        : earthDivisionAutoZoom
                            ? earthDivisionLevel switch
                            {
                                EarthDivisionLevel.Subcontinent => "自动逐层 · 当前：次大陆（缩放展开至省）",
                                EarthDivisionLevel.Region => "自动逐层 · 当前：区域（缩放展开至省）",
                                EarthDivisionLevel.Area => "自动逐层 · 当前：地区（缩放展开至省）",
                                _ => "自动逐层 · 当前：省（再拉近显地段名）"
                            }
                            : earthDivisionLevel switch
                            {
                                EarthDivisionLevel.Location => "EU5 地段 · 20,893 个全球县级地段",
                                EarthDivisionLevel.Area => "EU5 地区 · 656 个历史地区",
                                EarthDivisionLevel.Region => "EU5 区域 · 77 个地理区域",
                                EarthDivisionLevel.Subcontinent => "EU5 次大陆 · 19 个次大陆分区",
                                _ => "EU5 省界 · 3,819 省 · 20,893 地段"
                            }) : "自然省界 · 山脊、河谷与海岸",
                ParchmentTheme.Terrain => "地表 · 山川与水深",
                ParchmentTheme.Religion => "宗教 · 各城信奉的宗教",
                ParchmentTheme.Culture => "文化 · 各城的主体文化",
                ParchmentTheme.Development => "发展度 · 城内已竣工的建筑",
                ParchmentTheme.Population => "人口 · 各城现有人口",
                _ => "政体 · 辖区所属国家的政体" };
            bool hasTile = World != null && (uint)parchmentTile < World.Count;
            districtSelection=null;
            parchmentCard.EnableInClassList("ec-has-region", hasTile);
            if (!hasTile)
            {
                CloseParchmentProvinceRename();
                return;
            }
            if (parchmentTheme == ParchmentTheme.NaturalProvinces)
            {
                int id = PickNaturalProvince(parchmentTile, themePickedCell, themePickedWater);
                var core = CoreHere();
                string provinceTitle = id > 0 ? ParchmentProvinceLabels.ProvinceName(core, id) : null;
                string ownerCultureLabel = "";
                bool canRename = core != null && id > 0 &&
                    ParchmentProvinceLabels.TryGetOwnerCultureInfo(core, id, out _, out _, out ownerCultureLabel);
                if (!canRename || (parchmentRenameProvinceId > 0 && parchmentRenameProvinceId != id))
                    CloseParchmentProvinceRename();
                if (parchmentRenameBtn != null)
                {
                    parchmentRenameBtn.EnableInClassList("ec-hidden", !canRename);
                    if (canRename)
                        parchmentRenameBtn.tooltip = ProvinceRenameHint(core,id,ownerCultureLabel);
                }
                bool showPeelBtn = earthDivisionLevel == EarthDivisionLevel.Province && earthDrillStack.Count == 0 && CanDrillEarthDivision;
                if (parchmentDrill != null)
                {
                    parchmentDrill.EnableInClassList("ec-hidden", !showPeelBtn);
                    if (showPeelBtn) SetMiniButtonLabel(parchmentDrill, "展开地段", "剥开该省，逐块查看内部地段");
                }
                // Keep the concise 1-line province header visible alongside the 改名 / 展开地段 buttons on NaturalProvinces.
                parchmentName.EnableInClassList("ec-hidden", id<=0 && !showPeelBtn);
                parchmentNote.EnableInClassList("ec-hidden", id<=0);
                parchmentName.tooltip = id>0 ? "自然省块 #" + id : "";
                if (canRename && parchmentRenameProvinceId == id)
                {
                    if (parchmentRenameHint != null)
                        parchmentRenameHint.text = ProvinceRenameHint(core,id,ownerCultureLabel);
                    parchmentRenameResetBtn?.EnableInClassList("ec-hidden",
                        !ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(core, id));
                }
                parchmentName.text = id > 0
                    ? (string.IsNullOrEmpty(provinceTitle) ? "自然省块 #" + id : provinceTitle)
                    : (FlatTerrainAnalysis.AreaWater(themePickedWater) ? WaterName(themePickedWater) : "精细岸线");
                parchmentNote.text = "";
                if (id > 0)
                {
                    var cell = themePickedCell ?? new Vector2(parchmentTile % World.Width + .5f, parchmentTile / World.Width + .5f);
                    string place = DescribeNaturalAddress((cell.x / World.Width - .5) * 360,
                        (cell.y / World.Height - .5) * 180, themePickedWater).TrimEnd();
                    string seatInfo = "";
                    string holding = null;
                    if (!string.IsNullOrEmpty(provinceTitle) &&
                        PickEarthSubLocation(cell, themePickedWater, out _, out string locName, out string areaName, out string regionName, out string subName))
                    {
                        if (!string.IsNullOrEmpty(locName))
                            seatInfo += " · 地段 " + locName;
                        if (!string.IsNullOrEmpty(areaName) && areaName != provinceTitle)
                            seatInfo += " · 地区 " + areaName;
                        if (!string.IsNullOrEmpty(regionName))
                            seatInfo += " · 区域 " + regionName;
                        if (!string.IsNullOrEmpty(subName))
                            seatInfo += " · 次大陆 " + subName;
                    }
                    if (core != null)
                    {
                        if (canRename && ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(core, id))
                            seatInfo += $" · 「{ownerCultureLabel}」自定名";
                        if (!string.IsNullOrEmpty(provinceTitle) && activeRealm != null && activeRealm.Alive)
                        {
                            string exonym = ParchmentProvinceLabels.ProvinceNameForRealm(core, id, activeRealm);
                            if (!string.IsNullOrWhiteSpace(exonym) && exonym != provinceTitle)
                                seatInfo += $" · {activeRealm.Name}称「{exonym}」";
                        }
                        var ownerCity = ProvinceSettlementSystem.OwningAdminProvince(core,id) ?? core.CityAt(parchmentTile);
                        if (ownerCity != null && ownerCity.Alive)
                        {
                            districtSelection=ownerCity;
                            districtPickedId=id;
                            int capPid = World.NaturalProvinces.ProvinceAt(ownerCity.Tile);
                            holding=ProvinceSettlementSystem.DistrictSummary(ownerCity);
                            if (capPid == id)
                                parchmentName.text+=" · 首府驻地";
                            else
                            {
                                var county = ProvinceSettlementSystem.SettlementInProvince(core, ownerCity, id);
                                if(county!=null)
                                {
                                    string community=RuralSettlementSystem.Label(county)+" · "+ProvinceSettlementSystem.StageName(county);
                                    if(core.SyncProvinceNames)parchmentName.text=community;
                                    else holding+="\n"+community;
                                    string progress=ProvinceSettlementSystem.DistrictProgress(ownerCity,county);
                                    if(!string.IsNullOrEmpty(progress))holding+=(core.SyncProvinceNames?"\n":" · ")+progress;
                                }
                                else parchmentName.text+=ProvinceSettlementSystem.Incorporated(ownerCity,id) ?
                                    " · 已并入市区" : " · 暂无聚落";
                            }
                        }
                    }
                    string area=World.NaturalProvinces.AreaKm2(id).ToString("N0")+" 平方公里";
                    parchmentNote.text=holding ?? area;
                    parchmentNote.tooltip=(provinceTitle??"自然省块 #"+id)+" · "+area+" · "+place+seatInfo;
                    parchmentName.tooltip+="\n"+parchmentNote.tooltip;
                }
                return;
            }
            CloseParchmentProvinceRename();
            if (parchmentTheme == ParchmentTheme.Terrain)
            {
                parchmentName.text = TerrainDetail(parchmentTile, themePickedWater);
                parchmentNote.text = "";
                return;
            }
            bool water = FlatTerrainAnalysis.AreaWater(themePickedWater);
            int cityId = water ? -1 : ThemeCityId(parchmentTile, themePickedCell);
            var value = thematicMap?.ForCity(cityId);
            var city = value?.City ?? SurveyedCity(cityId);
            parchmentName.text = city?.Name ?? (water ? WaterName(themePickedWater) : "无城辖资料");
            parchmentNote.text = value?.ValueText ?? (city != null ? MissingThemeRecord() : "");
        }

        VisualElement BuildProvinceRenameEditor(
            string boxName,
            out Label hint,
            out TextField field,
            out VisualElement resetBtn,
            Action onConfirm,
            Action onReset,
            Action onCancel)
        {
            var box = new VisualElement { name = boxName };
            box.AddToClassList("ec-parchment-rename-box");
            box.AddToClassList("ec-hidden");
            box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            hint = Hud.Text("", "ec-parchment-rename-hint");
            box.Add(hint);

            var row = new VisualElement();
            row.AddToClassList("ec-parchment-rename-row");
            field = new TextField { maxLength = ParchmentProvinceLabels.MaxCustomNameLength };
            field.AddToClassList("ec-parchment-rename-input");
            field.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    onConfirm();
                    e.StopPropagation();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    onCancel();
                    e.StopPropagation();
                }
                else
                {
                    e.StopPropagation();
                }
            });
            row.Add(field);

            var okBtn = Hud.MiniButton("确定", "保存该文化下的地块名 (Enter)", onConfirm);
            okBtn.name = boxName + "Confirm";
            row.Add(okBtn);

            resetBtn = Hud.MiniButton("恢复", "恢复该文化下的默认地块名", onReset);
            resetBtn.name = boxName + "Reset";
            resetBtn.AddToClassList("ec-hidden");
            row.Add(resetBtn);

            var cancelBtn = Hud.MiniButton("取消", "取消改名 (Esc)", onCancel);
            cancelBtn.name = boxName + "Cancel";
            row.Add(cancelBtn);

            box.Add(row);
            return box;
        }

        void BeginParchmentProvinceRename()
        {
            if (parchmentTheme != ParchmentTheme.NaturalProvinces || World == null || (uint)parchmentTile >= World.Count)
                return;
            int id = PickNaturalProvince(parchmentTile, themePickedCell, themePickedWater);
            var core = CoreHere();
            if (core == null || id <= 0 ||
                !ParchmentProvinceLabels.TryGetOwnerCultureInfo(core, id, out _, out _, out string cultureDisplay))
            {
                SetStatus("无主地块无法改名。");
                return;
            }
            if (parchmentRenameProvinceId == id)
            {
                CloseParchmentProvinceRename();
                return;
            }
            CloseHudInfoProvinceRename();
            parchmentRenameProvinceId = id;
            parchmentRenameHint.text = ProvinceRenameHint(core,id,cultureDisplay);
            string current = ParchmentProvinceLabels.ProvinceName(core, id);
            parchmentRenameField.SetValueWithoutNotify(current ?? "");
            parchmentRenameResetBtn?.EnableInClassList("ec-hidden",
                !ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(core, id));
            parchmentRenameBox?.RemoveFromClassList("ec-hidden");
            parchmentCard?.AddToClassList("ec-parchment-renaming");
            hudLegend?.AddToClassList("ec-parchment-renaming");
            parchmentRenameField?.Focus();
            parchmentRenameField?.SelectAll();
        }

        void ConfirmParchmentProvinceRename()
        {
            if (parchmentRenameProvinceId <= 0 || parchmentRenameField == null) return;
            ApplyProvinceRename(parchmentRenameProvinceId, parchmentRenameField.value, reset: false);
        }

        void ResetParchmentProvinceRename()
        {
            if (parchmentRenameProvinceId <= 0) return;
            ApplyProvinceRename(parchmentRenameProvinceId, "", reset: true);
        }

        void CloseParchmentProvinceRename()
        {
            parchmentRenameProvinceId = 0;
            parchmentRenameField?.Blur();
            parchmentRenameBox?.AddToClassList("ec-hidden");
            parchmentCard?.RemoveFromClassList("ec-parchment-renaming");
            hudLegend?.RemoveFromClassList("ec-parchment-renaming");
        }

        void ApplyProvinceRename(int provinceId, string newName, bool reset)
        {
            var core = CoreHere();
            if (core == null || provinceId <= 0)
            {
                CloseParchmentProvinceRename();
                CloseHudInfoProvinceRename();
                return;
            }
            bool ok = reset
                ? ParchmentProvinceLabels.TryResetProvinceNameForCurrentOwner(core, provinceId, out string cultureDisplay, out string appliedName, out string error)
                : ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(core, provinceId, newName, out cultureDisplay, out appliedName, out error);
            if (!ok)
            {
                SetStatus(error ?? "改名失败。");
                return;
            }
            CloseParchmentProvinceRename();
            CloseHudInfoProvinceRename();
            hoverProvince = 0;
            hoverLocationName = null;
            hoverVisibleDivId = 0;
            hoverDrillRev = -1;
            hoverProvinceNameRev = -1;
            hoverProvinceTerritoryRev = -1;
            provinceTip = null;
            ClearEarthDrill();
            hudInfoSource = null;
            UpdateHUD();
            UpdateHudInfo();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
            bool cleared = reset || string.IsNullOrWhiteSpace(newName);
            if (DistrictTitles.Owner(core,provinceId)!=null)
            {
                SetStatus($"已同步首府与辖区名称「{appliedName}」。");
                return;
            }
            SetStatus(cleared
                ? $"已恢复「{cultureDisplay}」文化下的默认地块名「{appliedName}」。"
                : $"已将「{cultureDisplay}」文化下的地块名改为「{appliedName}」（仅限该文化）。");
        }
    }
}
