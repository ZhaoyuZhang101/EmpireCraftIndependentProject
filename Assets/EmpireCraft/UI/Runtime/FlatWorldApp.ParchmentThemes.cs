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
        readonly System.Collections.Generic.Dictionary<EarthDivisionLevel, VisualElement> earthDivisionButtons = new();
        VisualElement earthDivisionLevelsRow;
        int hoverProvince;
        string hoverLocationName;
        EarthDivisionLevel hoverDivisionLevel = EarthDivisionLevel.Province;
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

        void SetParchmentTheme(ParchmentTheme topic)
        {
            if (topic == parchmentTheme) return;
            CloseParchmentProvinceRename();
            parchmentTheme = topic;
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
            AddDivision(EarthDivisionLevel.Location, "地段", "按最小地段（县级）着色并显示地段名");
            AddDivision(EarthDivisionLevel.Province, "省", "按省份着色，拉近自动显现内层地段名");
            AddDivision(EarthDivisionLevel.Area, "地区", "按历史地区（行省/公爵领级）合并着色");
            AddDivision(EarthDivisionLevel.Region, "区域", "按宏观地理区域合并着色");
            AddDivision(EarthDivisionLevel.Subcontinent, "次大陆", "按次大陆板块合并着色");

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

        void SetEarthDivisionLevel(EarthDivisionLevel level)
        {
            if (level == earthDivisionLevel) return;
            earthDivisionLevel = level;
            parchmentHover = 0;
            hoverProvince = 0;
            hoverLocationName = null;
            aw3HoverTip?.Hide();
            parchmentDivisionLabelPlan = null;
            SyncCoreTerritory();
            PublishParchmentFocus();
            RefreshThemeLegend();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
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
                foreach (var pair in earthDivisionButtons)
                    pair.Value.EnableInClassList("ec-sel", pair.Key == earthDivisionLevel);
            themeLegend.EnableInClassList("ec-hidden", political);
            themeLegend.Clear();
            if (political) return;
            if (parchmentTheme == ParchmentTheme.NaturalProvinces)
            {
                string desc = earthDivisions ? earthDivisionLevel switch
                {
                    EarthDivisionLevel.Location => "按地段（县级）精细着色，点选查层级",
                    EarthDivisionLevel.Area => "合并同属一地区的省份（行省/公爵领级）",
                    EarthDivisionLevel.Region => "合并同属一区域的地区（宏观地理区）",
                    EarthDivisionLevel.Subcontinent => "按次大陆板块合并着色（洲际地理区）",
                    _ => "外层为省，拉近自动显现内层地段名"
                } : "各色为独立自然省块，点选可查面积与地名";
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
            published = provinceSurface.Publish();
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
                    earthDivisionLevel != EarthDivisionLevel.Province)
                {
                    provinceSurface.EnsureEarthDivisionOverlay(earthDivisionLevel, out var divColors, out int divCount, out var divLut);
                    float subAlpha = earthDivisionLevel switch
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

        bool PickEarthSubLocation(
            Vector2? cell, WaterKind water,
            out int divisionInk, out string locationName, out string areaName, out string regionName, out string subName)
        {
            divisionInk = 0;
            locationName = areaName = regionName = subName = null;
            if (World == null || World.Preset != TerrainPreset.Earth || !cell.HasValue ||
                FlatTerrainAnalysis.AreaWater(water) ||
                provinceSurface == null || !provinceSurface.HasEarthLocations || !provinceSurface.Matches(World))
                return false;
            return provinceSurface.PickEarthHierarchy(cell.Value.x / World.Width, cell.Value.y / World.Height,
                earthDivisionLevel, out _, out divisionInk, out locationName, out areaName, out regionName, out subName);
        }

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
            hoverProvinceNameRev = -1;
            hoverProvinceTerritoryRev = -1;
            provinceTip = null;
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
            parchmentBack.AddToClassList("ec-hidden");
            parchmentWiki.AddToClassList("ec-hidden");
            parchmentDrill.AddToClassList("ec-hidden");
            parchmentRenameBtn?.AddToClassList("ec-hidden");
            parchmentContext.text = parchmentTheme switch {
                ParchmentTheme.NaturalProvinces => World?.Preset == TerrainPreset.Earth ? earthDivisionLevel switch
                {
                    EarthDivisionLevel.Location => "EU5 地段 · 20,893 个全球县级地段",
                    EarthDivisionLevel.Area => "EU5 地区 · 656 个历史地区",
                    EarthDivisionLevel.Region => "EU5 区域 · 77 个地理区域",
                    EarthDivisionLevel.Subcontinent => "EU5 次大陆 · 19 个次大陆分区",
                    _ => "EU5 省界 · 3,819 省 · 20,893 地段"
                } : "自然省界 · 山脊、河谷与海岸",
                ParchmentTheme.Terrain => "地表 · 山川与水深",
                ParchmentTheme.Religion => "宗教 · 各城信奉的宗教",
                ParchmentTheme.Culture => "文化 · 各城的主体文化",
                ParchmentTheme.Development => "发展度 · 城内已竣工的建筑",
                ParchmentTheme.Population => "人口 · 各城现有人口",
                _ => "政体 · 辖区所属国家的政体" };
            bool hasTile = World != null && (uint)parchmentTile < World.Count;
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
                        parchmentRenameBtn.tooltip = $"修改「{ownerCultureLabel}」文化下的地块名（不影响其他文化）";
                }
                // Keep the concise 1-line province header visible alongside the 改名 button on NaturalProvinces.
                parchmentName.EnableInClassList("ec-hidden", !canRename);
                if (canRename && parchmentRenameProvinceId == id)
                {
                    if (parchmentRenameHint != null)
                        parchmentRenameHint.text = $"仅修改「{ownerCultureLabel}」文化下的叫法";
                    parchmentRenameResetBtn?.EnableInClassList("ec-hidden",
                        !ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(core, id));
                }
                parchmentName.text = id > 0
                    ? (string.IsNullOrEmpty(provinceTitle) ? "自然省块 #" + id : provinceTitle + " · 自然省块 #" + id)
                    : (FlatTerrainAnalysis.AreaWater(themePickedWater) ? WaterName(themePickedWater) : "精细岸线");
                parchmentNote.text = "";
                if (id > 0)
                {
                    var cell = themePickedCell ?? new Vector2(parchmentTile % World.Width + .5f, parchmentTile / World.Width + .5f);
                    string place = DescribeNaturalAddress((cell.x / World.Width - .5) * 360,
                        (cell.y / World.Height - .5) * 180, themePickedWater).TrimEnd();
                    string seatInfo = "";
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
                        var ownerCity = core.CityAt(parchmentTile);
                        if (ownerCity != null && ownerCity.Alive)
                        {
                            int capPid = World.NaturalProvinces.ProvinceAt(ownerCity.Tile);
                            if (capPid == id)
                                seatInfo += $" · 属{ownerCity.Name}（大省首府）";
                            else
                            {
                                var county = ProvinceSettlementSystem.SettlementInProvince(core, ownerCity, id);
                                seatInfo += county != null
                                    ? $" · 属{ownerCity.Name}首府 · 治所 {RuralSettlementSystem.Label(county)}({ProvinceSettlementSystem.StageName(county)})"
                                    : $" · 属{ownerCity.Name}首府（未设县治）";
                            }
                        }
                    }
                    parchmentNote.text = World.NaturalProvinces.AreaKm2(id).ToString("N0") + " 平方公里 · " + place + seatInfo;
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
            parchmentRenameHint.text = $"仅修改「{cultureDisplay}」文化下的叫法";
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
            hoverProvinceNameRev = -1;
            hoverProvinceTerritoryRev = -1;
            provinceTip = null;
            hudInfoSource = null;
            UpdateHUD();
            UpdateHudInfo();
            RefreshParchmentCard();
            UpdateAW3MapLabels();
            bool cleared = reset || string.IsNullOrWhiteSpace(newName);
            SetStatus(cleared
                ? $"已恢复「{cultureDisplay}」文化下的默认地块名「{appliedName}」。"
                : $"已将「{cultureDisplay}」文化下的地块名改为「{appliedName}」（仅限该文化）。");
        }
    }
}
