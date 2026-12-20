using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;
using Region = EmpireCraft.Core.ParchmentPoliticalMap.Region;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        ParchmentLevel parchmentLevel = ParchmentLevel.Domains;
        long parchmentFocus = -1;
        ParchmentPoliticalMap parchmentIndex;
        ParchmentPoliticalMap parchmentLabelSource;
        ParchmentPoliticalMap.LabelLayout lastFittedParchment;
        ParchmentThemeMap parchmentThemeLabelSource;
        int parchmentThemeLabelValueVersion = -1;
        ParchmentThemeMap.LabelLayout lastFittedThemeLabels;
        CancellationTokenSource parchmentThemeLabelRequest;
        AW3MapLabelPlan parchmentThemeLabels;
        ParchmentProvinceLabels.Layout parchmentProvinceLabelSource, lastFittedProvinceLabels;
        CancellationTokenSource parchmentProvinceLabelRequest;
        AW3MapLabelPlan parchmentProvinceLabels;
        AW3MapLabelPlan parchmentDivisionLabelPlan;
        readonly AW3MapLabelPlan[] cachedDivisionLabelPlans = new AW3MapLabelPlan[5];
        EmpireWorld cachedDivisionLabelWorld;
        int cachedDivisionLabelTerrRev = -1, cachedDivisionLabelNameRev = -1;
        EmpireWorld parchmentDivisionLabelWorld;
        EarthDivisionLevel parchmentDivisionLabelLevel;
        int parchmentDivisionLabelDrillRev = -1;
        int parchmentDivisionLabelTerrRev = -1, parchmentDivisionLabelNameRev = -1;
        AW3MapLabelPlan parchmentLabels;
        FlatNaturalGeographyInk parchmentInk;
        CancellationTokenSource parchmentLabelRequest;
        ParchmentPoliticalMap parchmentBorderSource;
        CancellationTokenSource parchmentBorderRequest;
        int[] parchmentBorderOwners;
        byte[] parchmentFinishedBorders;
        Texture2D parchmentBorderTexture;
        int parchmentBorderWidth, parchmentBorderHeight;
        bool parchmentBorderReady;
        float parchmentNextCheck;
        int parchmentTile = -1, parchmentHover;
        Region parchmentSelected;
        bool parchmentVisible;
        static readonly int ParchmentSelectionId = Shader.PropertyToID("_ParchmentSelection");
        static readonly int ParchmentBorderTextureId = Shader.PropertyToID("_ParchmentBorderDistance");
        static readonly int ParchmentBorderReadyId = Shader.PropertyToID("_ParchmentBorderReady");
        readonly Dictionary<ParchmentLevel, VisualElement> parchmentButtons = new();
        VisualElement parchmentLevels, parchmentCard, parchmentBack, parchmentDrill, parchmentWiki, parchmentPing;
        VisualElement parchmentRenameBtn, parchmentRenameBox, parchmentRenameResetBtn;
        TextField parchmentRenameField;
        Label parchmentContext, parchmentName, parchmentNote, parchmentRenameHint;
        int parchmentRenameProvinceId;
        int hoverProvinceNameRev = -1, hoverProvinceTerritoryRev = -1;
        ValueAnimation<float> parchmentMotion, parchmentPingMotion;

        void InitParchmentControls(VisualElement legendScroll)
        {
            parchmentLevels = new VisualElement { name = "ecParchmentLevels" };
            parchmentLevels.AddToClassList("ec-hidden");
            hudLegend.Insert(hudLegend.IndexOf(legendScroll), parchmentLevels);
            var row = new VisualElement();
            row.AddToClassList("ec-parchment-row");
            parchmentLevels.Add(row);
            politicalLevelsRow = row;
            InitThemeLegend();
            InitParchmentModeBar();
            AddLevel(ParchmentLevel.Domains, "宗主", "合并宗主与封臣，选中后可逐级展开");
            AddLevel(ParchmentLevel.Realms, "列国", "查看各国直接管辖的土地");
            AddLevel(ParchmentLevel.Cities, "城辖", "按每座城市的实际辖区着色");
            AddLevel(ParchmentLevel.EmpireTitles, "帝国法理", "各王国头衔所属的正式帝国法理");
            AddLevel(ParchmentLevel.KingdomTitles, "王国法理", "各城归属的王国头衔");

            var context = new VisualElement();
            context.AddToClassList("ec-parchment-row");
            parchmentLevels.Add(context);
            parchmentContext = Hud.Text("", "ec-parchment-context");
            context.Add(parchmentContext);
            parchmentBack = Hud.MiniButton("上一级", "返回上一级宗主", ParchmentUp);
            parchmentBack.name = "ecParchmentBack";
            context.Add(parchmentBack);

            parchmentCard = new VisualElement { name = "ecParchmentCard" };
            parchmentCard.AddToClassList("ec-parchment-card");
            parchmentLevels.Add(parchmentCard);
            var cardHead = new VisualElement();
            cardHead.AddToClassList("ec-parchment-row");
            parchmentCard.Add(cardHead);
            parchmentName = Hud.Text("", "ec-parchment-name");
            parchmentName.name = "ecParchmentName";
            cardHead.Add(parchmentName);
            parchmentDrill = Hud.MiniButton("看封臣", "展开选区内的直属封臣", ParchmentDrill);
            parchmentDrill.name = "ecParchmentDrill";
            cardHead.Add(parchmentDrill);
            parchmentWiki = Hud.MiniButton("国志", "打开该国的国家百科", () =>
            {
                var realm = parchmentSelected?.Entity as Realm ?? (parchmentSelected?.Entity as City)?.Realm;
                if (realm?.Alive == true) OpenNationWikiForRealm(realm);
            });
            cardHead.Add(parchmentWiki);
            parchmentRenameBtn = Hud.MiniButton("改名", "修改当前拥有者文化下的地块名", BeginParchmentProvinceRename);
            parchmentRenameBtn.name = "ecParchmentRename";
            parchmentRenameBtn.AddToClassList("ec-hidden");
            cardHead.Add(parchmentRenameBtn);
            parchmentRenameBox = BuildProvinceRenameEditor(
                "ecParchmentRenameBox",
                out parchmentRenameHint,
                out parchmentRenameField,
                out parchmentRenameResetBtn,
                ConfirmParchmentProvinceRename,
                ResetParchmentProvinceRename,
                CloseParchmentProvinceRename);
            parchmentCard.Add(parchmentRenameBox);
            parchmentNote = Hud.Text("", "ec-parchment-note");
            parchmentCard.Add(parchmentNote);
            InitParchmentStatusLegend();

            parchmentPing = new VisualElement { name = "ecParchmentPing", pickingMode = PickingMode.Ignore };
            parchmentPing.AddToClassList("ec-parchment-ping");
            hud.Insert(0, parchmentPing);

            void AddLevel(ParchmentLevel level, string text, string hint)
            {
                var button = Hud.MiniButton(text, hint, () => SetParchmentLevel(level));
                button.name = "ecParchment" + level;
                button.AddToClassList("ec-parchment-level");
                row.Add(button);
                parchmentButtons.Add(level, button);
            }
        }

        void SyncParchmentVisibility()
        {
            if (parchmentLevels == null) return;
            bool visible = !Busy && map && map.ShowsCk3Atlas && map.Layer == MapLayer.Ck3Atlas && CoreHere() != null;
            SyncParchmentModeBar(visible);
            if (visible == parchmentVisible) return;
            parchmentVisible = visible;
            parchmentLevels.EnableInClassList("ec-hidden", !visible);
            hudLegend.EnableInClassList("ec-parchment-open", visible);
            if (visible)
            {
                RefreshThemeLegend();
                RefreshParchmentCard();
                RevealParchment(parchmentLevels);
            }
            else
            {
                CloseParchmentProvinceRename();
                BindThemePage(Vector4.zero);
                BindEarthCk3Crop(null);
                ReleaseParchmentBorders();
                ClearParchmentSelection();
                if (parchmentMotion?.isRunning == true) parchmentMotion.Stop();
                parchmentMotion = null;
                parchmentPing.style.opacity = 0;
                aw3HoverTip.Hide();
            }
        }

        bool ParchmentPageChanged(EmpireWorld w) =>
            parchmentIndex?.World != w || parchmentIndex.Level != parchmentLevel ||
            (parchmentIndex.Hierarchy?.FocusRealmId ?? -1) != parchmentFocus;

        bool ParchmentRecordsChanged()
        {
            float now = Time.unscaledTime;
            if (now < parchmentNextCheck) return false;
            parchmentNextCheck = now + .75f;
            return parchmentIndex.RecordsChanged();
        }

        AW3MapLabelPlan GetParchmentLabels(EmpireWorld world)
        {
            if (parchmentTheme == ParchmentTheme.Terrain) return null;
            if (parchmentTheme == ParchmentTheme.NaturalProvinces) return GetParchmentProvinceLabels(world);
            if (parchmentTheme != ParchmentTheme.Political) return GetParchmentThemeLabels(world);
            var source = parchmentIndex?.World == world ? parchmentIndex : null;
            if (source == parchmentLabelSource) return parchmentLabels;
            parchmentLabelRequest?.Cancel();
            parchmentLabelRequest = null;
            if (parchmentLabelSource?.World != world) lastFittedParchment = null;
            parchmentLabelSource = source;
            if (source == null) return parchmentLabels = null;
            var layout = source.CaptureLabels(lastFittedParchment);
            parchmentLabels = layout.ReusedLabels;
            if (layout.FullyReused) lastFittedParchment = layout;
            else
            {
                parchmentLabelRequest = new CancellationTokenSource();
                _ = FitParchmentLabels(source, layout, parchmentLabelRequest);
            }
            return parchmentLabels;
        }

        AW3MapLabelPlan GetParchmentThemeLabels(EmpireWorld world)
        {
            var source = thematicMap?.World == world && thematicMap.Theme == parchmentTheme ? thematicMap : null;
            int version = source?.ValueVersion ?? -1;
            if (source == parchmentThemeLabelSource && version == parchmentThemeLabelValueVersion)
                return parchmentThemeLabels;
            parchmentThemeLabelRequest?.Cancel();
            parchmentThemeLabelRequest = null;
            if (parchmentThemeLabelSource?.World != world || parchmentThemeLabelSource?.Theme != parchmentTheme)
                lastFittedThemeLabels = null;
            parchmentThemeLabelSource = source;
            parchmentThemeLabelValueVersion = version;
            if (source == null) return parchmentThemeLabels = null;
            var layout = source.CaptureLabels(lastFittedThemeLabels);
            parchmentThemeLabels = layout.ReusedLabels;
            if (layout.FullyReused) lastFittedThemeLabels = layout;
            else
            {
                parchmentThemeLabelRequest = new CancellationTokenSource();
                _ = FitParchmentThemeLabels(source, version, layout, parchmentThemeLabelRequest);
            }
            return parchmentThemeLabels;
        }

        async Task FitParchmentThemeLabels(ParchmentThemeMap source, int version, ParchmentThemeMap.LabelLayout layout, CancellationTokenSource request)
        {
            var token = request.Token;
            try
            {
                var plan = await Task.Run(() => layout.Fit(token), token);
                if (token.IsCancellationRequested || source != thematicMap || source.ValueVersion != version || CoreHere() != source.World) return;
                lastFittedThemeLabels = layout;
                parchmentThemeLabels = plan;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) Debug.LogException(error, this); }
            finally
            {
                if (parchmentThemeLabelRequest == request) parchmentThemeLabelRequest = null;
                request.Dispose();
            }
        }

        AW3MapLabelPlan GetParchmentProvinceLabels(EmpireWorld world)
        {
            if (world?.Map?.NaturalProvinces == null) return null;
            if (world.Map.Preset == TerrainPreset.Earth &&
                (earthDivisionLevel != EarthDivisionLevel.Province || earthDrillStack.Count > 0))
            {
                if (earthDrillStack.Count == 0)
                {
                    if (cachedDivisionLabelWorld != world ||
                        cachedDivisionLabelTerrRev != world.TerritoryRevision ||
                        cachedDivisionLabelNameRev != world.ProvinceNameRevision)
                    {
                        Array.Clear(cachedDivisionLabelPlans, 0, cachedDivisionLabelPlans.Length);
                        cachedDivisionLabelWorld = world;
                        cachedDivisionLabelTerrRev = world.TerritoryRevision;
                        cachedDivisionLabelNameRev = world.ProvinceNameRevision;
                    }
                    int idx = (int)earthDivisionLevel;
                    return cachedDivisionLabelPlans[idx] ??=
                        ParchmentProvinceLabels.BuildEarthDivisionLabels(world, earthDivisionLevel);
                }
                if (parchmentDivisionLabelPlan != null &&
                    parchmentDivisionLabelWorld == world &&
                    parchmentDivisionLabelLevel == earthDivisionLevel &&
                    parchmentDivisionLabelDrillRev == earthDrillRevision &&
                    parchmentDivisionLabelTerrRev == world.TerritoryRevision &&
                    parchmentDivisionLabelNameRev == world.ProvinceNameRevision)
                    return parchmentDivisionLabelPlan;
                parchmentDivisionLabelWorld = world;
                parchmentDivisionLabelLevel = earthDivisionLevel;
                parchmentDivisionLabelDrillRev = earthDrillRevision;
                parchmentDivisionLabelTerrRev = world.TerritoryRevision;
                parchmentDivisionLabelNameRev = world.ProvinceNameRevision;
                parchmentDivisionLabelPlan = ParchmentProvinceLabels.BuildEarthDivisionLabels(world, earthDivisionLevel, earthDrillStack);
                return parchmentDivisionLabelPlan;
            }
            if (parchmentProvinceLabelSource != null && parchmentProvinceLabelSource.Matches(world))
                return parchmentProvinceLabels;
            parchmentProvinceLabelRequest?.Cancel();
            parchmentProvinceLabelRequest = null;
            var layout = ParchmentProvinceLabels.Capture(world, lastFittedProvinceLabels);
            parchmentProvinceLabelSource = layout;
            parchmentProvinceLabels = layout.ReusedLabels;
            if (layout.FullyReused) lastFittedProvinceLabels = layout;
            else
            {
                parchmentProvinceLabelRequest = new CancellationTokenSource();
                _ = FitParchmentProvinceLabels(world, layout, parchmentProvinceLabelRequest);
            }
            return parchmentProvinceLabels;
        }

        async Task FitParchmentProvinceLabels(EmpireWorld world, ParchmentProvinceLabels.Layout layout, CancellationTokenSource request)
        {
            var token = request.Token;
            try
            {
                var plan = await Task.Run(() => layout.Fit(token), token);
                if (token.IsCancellationRequested || parchmentProvinceLabelSource != layout || CoreHere() != world) return;
                lastFittedProvinceLabels = layout;
                parchmentProvinceLabels = plan;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) Debug.LogException(error, this); }
            finally
            {
                if (parchmentProvinceLabelRequest == request) parchmentProvinceLabelRequest = null;
                request.Dispose();
            }
        }

        async Task FitParchmentLabels(ParchmentPoliticalMap source, ParchmentPoliticalMap.LabelLayout layout, CancellationTokenSource request)
        {
            var token = request.Token;
            try
            {
                var plan = await Task.Run(() => layout.Fit(token), token);
                if (token.IsCancellationRequested || source != parchmentIndex || CoreHere() != source.World) return;
                lastFittedParchment = layout;
                parchmentLabels = plan;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) Debug.LogException(error, this); }
            finally
            {
                if (parchmentLabelRequest == request) parchmentLabelRequest = null;
                request.Dispose();
            }
        }

        void ResetParchmentLabels()
        {
            parchmentLabelRequest?.Cancel();
            parchmentLabelRequest = null;
            parchmentLabelSource = null;
            lastFittedParchment = null;
            parchmentLabels = null;
            parchmentThemeLabelRequest?.Cancel();
            parchmentThemeLabelRequest = null;
            parchmentThemeLabelSource = null;
            parchmentThemeLabelValueVersion = -1;
            lastFittedThemeLabels = null;
            parchmentThemeLabels = null;
            parchmentProvinceLabelRequest?.Cancel();
            parchmentProvinceLabelRequest = null;
            parchmentProvinceLabelSource = null;
            lastFittedProvinceLabels = null;
            parchmentProvinceLabels = null;
            parchmentDivisionLabelPlan = null;
            parchmentDivisionLabelWorld = null;
            Array.Clear(cachedDivisionLabelPlans, 0, cachedDivisionLabelPlans.Length);
            cachedDivisionLabelWorld = null;
            parchmentInk?.Dispose();
            parchmentInk = null;
        }

        void PaintParchment(EmpireWorld w, bool worldChanged)
        {
            if (worldChanged) { parchmentFocus = -1; parchmentTile = -1; }
            parchmentIndex = new ParchmentPoliticalMap(w, parchmentLevel, parchmentFocus);
            parchmentFocus = parchmentIndex.Hierarchy?.FocusRealmId ?? -1;
            parchmentNextCheck = Time.unscaledTime + .75f;
            var cities = w.Cities;
            for (int t = 0; t < w.TileCity.Length; t++)
            {
                int c = w.TileCity[t];
                var city = (uint)c < cities.Count && cities[c].Alive ? cities[c] : null;
                WriteParchmentTile(t, city == null ? 0 : parchmentIndex.Subdivision(t, city),
                    city == null ? null : parchmentIndex.ForCityTile(t, c), FlatTerrainAnalysis.AreaWater(w.Map.Water[t]));
            }
            if (parchmentLevel == ParchmentLevel.Realms || parchmentLevel == ParchmentLevel.Domains)
                foreach (var region in WildernessSystem.Regions)
                    foreach (int tile in region.Zones)
                        if ((uint)tile < w.TileCity.Length && w.TileCity[tile] < 0 &&
                            ClaimedWildernessAt(w, tile) is Realm holder && parchmentIndex.ForRealm(holder) is Region claim)
                            WriteParchmentTile(tile, parchmentIndex.Subdivision(tile, null, holder), claim, false);
            parchmentHover = 0;
            parchmentSelected = ParchmentAt(w, parchmentTile);
            PublishParchmentFocus();
            RefreshParchmentCard();
        }

        void WriteParchmentTile(int tile, int subdivision, Region region, bool sea)
        {
            int id = region?.Ink ?? 0;
            int high = id > 0 ? (id - 1) / 255 : 0;
            uint rgb = region?.Color ?? 0;
            coreOwnerPixels[tile] = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb,
                id == 0 ? (byte)0 : (byte)(1 + (id - 1) % 255));
            coreCityPixels[tile] = new Color32((byte)subdivision, (byte)(subdivision >> 8),
                (byte)((sea ? 128 : 0) | (high >> 8)), (byte)high);
        }

        void SyncParchmentBorders()
        {
            if (parchmentIndex == null || !isActiveAndEnabled) return;
            SyncParchmentStatus();
            // A scroll or a drag only changes how the shader reads the field. If the simulation
            // changed the paint meanwhile, queue the new field and its upload after motion ends.
            if (navigation && (navigation.IsPointerDragging || navigation.IsZoomMoving))
            {
                if (parchmentBorderSource != parchmentIndex) SetParchmentBorderReady(false);
                return;
            }
            if (parchmentBorderSource != parchmentIndex)
            {
                int sourceWidth = parchmentIndex.World.Width, sourceHeight = parchmentIndex.World.Height;
                int width = Math.Min(sourceWidth, ParchmentBorderField.MaxWidth);
                int height = Math.Min(sourceHeight, ParchmentBorderField.MaxWidth / 2);
                bool sameSize = width == parchmentBorderWidth && height == parchmentBorderHeight;
                int[] changed = sameSize && parchmentBorderOwners != null ? null : new int[width * height];
                for (int y = 0; y < height; y++)
                {
                    int row = (2 * y + 1) * sourceHeight / (2 * height) * sourceWidth;
                    for (int x = 0; x < width; x++)
                    {
                        int tile = row + (2 * x + 1) * sourceWidth / (2 * width);
                        int owner = PaintedParchmentInk(tile);
                        int i = y * width + x;
                        if (changed == null && parchmentBorderOwners[i] != owner)
                            changed = (int[])parchmentBorderOwners.Clone();
                        if (changed != null) changed[i] = owner;
                    }
                }
                parchmentBorderSource = parchmentIndex;
                if (changed != null)
                {
                    SetParchmentBorderReady(false);
                    parchmentBorderRequest?.Cancel();
                    parchmentBorderOwners = changed;
                    parchmentBorderWidth = width;
                    parchmentBorderHeight = height;
                    parchmentFinishedBorders = null;
                    parchmentBorderRequest = new CancellationTokenSource();
                    _ = CalculateParchmentBorders(changed, width, height, parchmentBorderRequest);
                }
            }
            if (parchmentFinishedBorders != null)
            {
                if (!parchmentBorderTexture || parchmentBorderTexture.width != parchmentBorderWidth ||
                    parchmentBorderTexture.height != parchmentBorderHeight)
                {
                    if (parchmentBorderTexture) Destroy(parchmentBorderTexture);
                    parchmentBorderTexture = new Texture2D(parchmentBorderWidth, parchmentBorderHeight, TextureFormat.R8, false, true)
                    {
                        name = "Parchment political border distance", filterMode = FilterMode.Bilinear,
                        wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 0
                    };
                }
                parchmentBorderTexture.SetPixelData(parchmentFinishedBorders, 0);
                parchmentBorderTexture.Apply(false, false);
                Shader.SetGlobalTexture(ParchmentBorderTextureId, parchmentBorderTexture);
                parchmentFinishedBorders = null;
            }
            SetParchmentBorderReady(parchmentBorderTexture && parchmentBorderRequest == null);
        }

        async Task CalculateParchmentBorders(int[] owners, int width, int height, CancellationTokenSource request)
        {
            var token = request.Token;
            try
            {
                var field = await Task.Run(() => ParchmentBorderField.Build(owners, width, height, token), token);
                if (!token.IsCancellationRequested && parchmentBorderRequest == request) parchmentFinishedBorders = field;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                {
                    parchmentBorderOwners = null;
                    parchmentBorderSource = null;
                    Debug.LogException(error, this);
                }
            }
            finally
            {
                if (parchmentBorderRequest == request) parchmentBorderRequest = null;
                request.Dispose();
            }
        }

        void SetParchmentBorderReady(bool ready)
        {
            if (parchmentBorderReady == ready) return;
            parchmentBorderReady = ready;
            Shader.SetGlobalFloat(ParchmentBorderReadyId, ready ? 1 : 0);
        }

        void ReleaseParchmentBorders()
        {
            ReleaseParchmentStatus();
            SetParchmentBorderReady(false);
            parchmentBorderRequest?.Cancel();
            parchmentBorderRequest = null;
            parchmentBorderSource = null;
            parchmentBorderOwners = null;
            parchmentFinishedBorders = null;
            if (parchmentBorderTexture)
            {
                Shader.SetGlobalTexture(ParchmentBorderTextureId, null);
                Destroy(parchmentBorderTexture);
                parchmentBorderTexture = null;
            }
        }

        int PaintedParchmentInk(int tile)
        {
            Color32 district = coreCityPixels[tile];
            int low = coreOwnerPixels[tile].a;
            return district.b >= 128 ? ParchmentBorderField.Water :
                low == 0 ? 0 : low + 255 * (district.a + 256 * district.b);
        }

        Region ParchmentAt(EmpireWorld w, int tile) =>
            w != null && parchmentIndex?.World == w && (uint)tile < w.TileCity.Length
                ? parchmentIndex.ForInk(PaintedParchmentInk(tile)) : null;

        void SetParchmentLevel(ParchmentLevel level)
        {
            if (level == parchmentLevel) return;
            parchmentLevel = level;
            ChangeParchmentFocus(-1);
        }

        void ChangeParchmentFocus(long focus)
        {
            parchmentFocus = focus;
            SyncCoreTerritory();
            UpdateAW3MapLabels();
            RefreshParchmentCard();
            RevealParchment(parchmentLevels);
        }

        bool CanDrillParchment => parchmentSelected?.Entity is Realm r && parchmentFocus != r.Key &&
            parchmentIndex?.Hierarchy?.CanDrill(r.Key) == true;
        void ParchmentDrill()
        {
            if (parchmentTheme == ParchmentTheme.NaturalProvinces && CanDrillEarthDivision)
            {
                ApplyEarthDrillClick(earthSelectedDivLevel, earthSelectedDivId);
                return;
            }
            if (CanDrillParchment) ChangeParchmentFocus(((Realm)parchmentSelected.Entity).Key);
        }
        void ParchmentUp()
        {
            if (parchmentTheme == ParchmentTheme.NaturalProvinces && earthDrillStack.Count > 0)
            {
                PopEarthDrill();
                return;
            }
            if (parchmentFocus >= 0 && parchmentIndex != null) ChangeParchmentFocus(parchmentIndex.ParentOf(parchmentFocus));
        }

        void SetParchmentHover(int ink)
        {
            if (parchmentHover == ink) return;
            parchmentHover = ink;
            PublishParchmentFocus();
        }

        void PublishParchmentFocus()
        {
            int selectedInk = 0;
            if (parchmentTheme == ParchmentTheme.Political) selectedInk = parchmentSelected?.Ink ?? 0;
            else if (parchmentTheme == ParchmentTheme.NaturalProvinces)
            {
                if (earthLastClickPeeled)
                    selectedInk = 0;
                else if (World?.Preset == TerrainPreset.Earth &&
                    (earthDivisionLevel != EarthDivisionLevel.Province || earthDrillStack.Count > 0) &&
                    PickEarthVisibleDivision(themePickedCell, themePickedWater, out _, out _, out _, out int divInk, out _, out _, out _, out _, out _))
                    selectedInk = divInk;
                else
                    selectedInk = provinceSurface?.Ink(PickNaturalProvince(parchmentTile, themePickedCell, themePickedWater)) ?? 0;
            }
            else selectedInk = FlatTerrainAnalysis.AreaWater(themePickedWater) ? 0 : ThemeAt(parchmentTile, themePickedCell)?.Category?.Ink ?? 0;
            Shader.SetGlobalVector(ParchmentSelectionId, new Vector4(parchmentHover, selectedInk,
                parchmentLevel == ParchmentLevel.Cities ? 0 : 1, (int)parchmentLevel));
            SyncParchmentStatus();
        }

        void UpdateParchmentHover(EmpireWorld w)
        {
            var screen = ScreenPoint(editPointer);
            if (navigation.TryGetPlanetLocation(screen, out var location))
            {
                int tile = w.Map.Index((int)(PlanetCoordinateSystem.MapU(location)*w.Width),
                    Mathf.Clamp((int)(PlanetCoordinateSystem.MapV(location)*w.Height), 0, w.Height-1));
                var water = WaterAtLocation(location);
                if (parchmentTheme == ParchmentTheme.NaturalProvinces)
                {
                    var cell = ThemeCell(location);
                    int province = PickNaturalProvince(tile, cell, water);
                    bool hasHier = PickEarthVisibleDivision(cell, water,
                        out var visLevel, out ushort visDivId, out bool visImpass,
                        out int divInk, out _, out string locName, out string areaName, out string regName, out string subName);
                    bool usesDivOverlay = hasHier && (earthDivisionLevel != EarthDivisionLevel.Province || earthDrillStack.Count > 0);
                    SetParchmentHover(usesDivOverlay ? divInk : (provinceSurface?.Ink(province) ?? 0));
                    if (province == 0) aw3HoverTip.Hide();
                    else
                    {
                        if (hoverProvince != province ||
                            hoverLocationName != locName ||
                            hoverDivisionLevel != earthDivisionLevel ||
                            hoverVisibleLevel != visLevel ||
                            hoverVisibleDivId != visDivId ||
                            hoverDrillRev != earthDrillRevision ||
                            hoverProvinceNameRev != w.ProvinceNameRevision ||
                            hoverProvinceTerritoryRev != w.TerritoryRevision)
                        {
                            hoverProvince = province;
                            hoverLocationName = locName;
                            hoverDivisionLevel = earthDivisionLevel;
                            hoverVisibleLevel = visLevel;
                            hoverVisibleDivId = visDivId;
                            hoverDrillRev = earthDrillRevision;
                            hoverProvinceNameRev = w.ProvinceNameRevision;
                            hoverProvinceTerritoryRev = w.TerritoryRevision;
                            string name = ParchmentProvinceLabels.ProvinceName(w, province);
                            bool macroOwned = hasHier && !visImpass && visLevel >= EarthDivisionLevel.Area &&
                                ParchmentProvinceLabels.IsEarthDivisionOwned(w, visLevel, visDivId);
                            string peelHint = hasHier && !visImpass && visLevel > EarthDivisionLevel.Location &&
                                (earthDivisionLevel != EarthDivisionLevel.Province || earthDrillStack.Count > 0)
                                ? " · 点击展开" + EarthDivisionChildTierName(visLevel)
                                : "";
                            if (string.IsNullOrEmpty(name) && !macroOwned)
                            {
                                provinceTip = usesDivOverlay && !visImpass
                                    ? "无主" + EarthDivisionTierName(visLevel) + peelHint
                                    : "自然省块 #" + province;
                            }
                            else if (hasHier && !visImpass)
                            {
                                provinceTip = visLevel switch
                                {
                                    EarthDivisionLevel.Location when !string.IsNullOrEmpty(locName) =>
                                        locName + (string.IsNullOrEmpty(name) ? "" : "（所属省：" + name + "）"),
                                    EarthDivisionLevel.Area when !string.IsNullOrEmpty(areaName) =>
                                        areaName + "地区" + peelHint,
                                    EarthDivisionLevel.Region when !string.IsNullOrEmpty(regName) =>
                                        regName + "区域" + peelHint,
                                    EarthDivisionLevel.Subcontinent when !string.IsNullOrEmpty(subName) =>
                                        subName + "次大陆" + peelHint,
                                    _ => !string.IsNullOrEmpty(locName) && locName != name
                                        ? name + " · " + locName + peelHint
                                        : name + " · 自然省块 #" + province + peelHint
                                };
                            }
                            else
                                provinceTip = string.IsNullOrEmpty(name) ? "自然省块 #" + province : name + " · 自然省块 #" + province;
                        }
                        aw3HoverTip.Show(provinceTip);
                        aw3HoverTip.PositionAt(editPointer);
                    }
                    return;
                }
                if (parchmentTheme != ParchmentTheme.Political)
                {
                    int cityId = FlatTerrainAnalysis.AreaWater(water) ? -1 : ThemeCityId(tile, ThemeCell(location));
                    var district = thematicMap?.ForCity(cityId);
                    SetParchmentHover(district?.Category?.Ink ?? 0);
                    string tip = parchmentTheme == ParchmentTheme.Terrain ? TerrainDetail(tile, water) :
                        district != null ? district.City.Name + " · " + district.ValueText :
                        SurveyedCity(cityId) is City city ? city.Name + " · " + MissingThemeRecord() : null;
                    if (tip == null) aw3HoverTip.Hide();
                    else { aw3HoverTip.Show(tip); aw3HoverTip.PositionAt(editPointer); }
                    return;
                }
                var area = FlatTerrainAnalysis.AreaWater(water) ? null : ParchmentAt(w, tile);
                if (area != null)
                {
                    SetParchmentHover(area.Ink);
                    ShowParchmentAreaTip(w, area, tile);
                    aw3HoverTip.PositionAt(editPointer);
                    return;
                }
            }
            SetParchmentHover(0);
            aw3HoverTip.Hide();
        }

        Region hoverArea;
        int hoverAreaCity = int.MinValue, hoverAreaMonth = int.MinValue;
        ParchmentLevel hoverAreaLevel;
        readonly List<(string, string)> hoverAreaRows = new List<(string, string)>();

        // The hover card for the political parchment: what the region is, who holds it and how
        // large it is, and for the place under the pointer which town and realm rule it.
        void ShowParchmentAreaTip(EmpireWorld w, Region area, int tile)
        {
            var city = w.CityAt(tile);
            int cityId = city?.Alive == true ? city.Id : -1;
            if (area == hoverArea && cityId == hoverAreaCity && parchmentLevel == hoverAreaLevel &&
                w.Month == hoverAreaMonth && !aw3HoverTip.ClassListContains("ec-hidden")) return;
            hoverArea = area; hoverAreaCity = cityId; hoverAreaLevel = parchmentLevel; hoverAreaMonth = w.Month;
            hoverAreaRows.Clear();
            string kindText;
            var owner = EffectiveRealmAt(w, tile);
            switch (area.Entity)
            {
                case Realm realm:
                    kindText = (parchmentLevel == ParchmentLevel.Domains ? "宗主疆域" : "国家") +
                        (realm.IsEmpire() ? " · 帝国" : "");
                    if (realm.Ruler != null && realm.Ruler.Alive) hoverAreaRows.Add(("君主", realm.Ruler.Name));
                    if (realm.Capital != null && realm.Capital.Alive) hoverAreaRows.Add(("都城", realm.Capital.Name));
                    int cities = 0;
                    foreach (var c in realm.Cities) if (c.Alive) cities++;
                    hoverAreaRows.Add(("城池", cities + " 座"));
                    hoverAreaRows.Add(("人口", Arc.Count(realm.CensusPopulation)));
                    if (owner != null && owner != realm) hoverAreaRows.Add(("此地属", owner.Name));
                    break;
                case City district:
                    kindText = district.IsCapital() ? "城市辖区 · 都城" : "城市辖区";
                    if (district.Realm != null) hoverAreaRows.Add(("所属", district.Realm.Name));
                    if (district.HasLeader()) hoverAreaRows.Add(("城主", district.Leader.Name));
                    hoverAreaRows.Add(("人口", Arc.Count(district.Population)));
                    hoverAreaRows.Add(("辖地", district.Tiles.Count.ToString("N0") + " 格"));
                    break;
                default:
                    kindText = parchmentLevel == ParchmentLevel.EmpireTitles ? "帝国法理" : "王国法理";
                    if (owner != null) hoverAreaRows.Add(("管辖国", owner.Name));
                    if (city?.Alive == true) hoverAreaRows.Add(("城辖", city.Name));
                    break;
            }
            var occupier = parchmentIndex?.Occupier(tile);
            if (occupier != null) hoverAreaRows.Add(("占领国", occupier.Name));
            if (area.Entity is Realm && city?.Alive == true) hoverAreaRows.Add(("此处城辖", city.Name));
            aw3HoverTip.ShowCard(area.Name, kindText, Hud.Rgb(area.Color), hoverAreaRows, "点击查看详情");
        }

        void PickParchment(int tile, WaterKind water, Vector2 position, PlanetLocation location)
        {
            var w = CoreHere();
            if (w == null) { ClearParchmentSelection(); return; }
            themePickedWater = water;
            themePickedCell = ThemeCell(location);
            if (parchmentTheme != ParchmentTheme.Political)
            {
                SyncCoreTerritory();
                parchmentTile = tile;
                if (parchmentTheme == ParchmentTheme.NaturalProvinces &&
                    TryHandleEarthDivisionClick(themePickedCell, themePickedWater))
                {
                    RefreshParchmentCard();
                    PingParchment(position);
                    return;
                }
                PublishParchmentFocus();
                RefreshParchmentCard();
                RevealParchment(parchmentCard);
                PingParchment(position);
                return;
            }
            if (FlatTerrainAnalysis.AreaWater(water)) { ClearParchmentSelection(); return; }
            SyncCoreTerritory();
            var area = ParchmentAt(w, tile);
            if (area == null && parchmentFocus >= 0 && EffectiveRealmAt(w, tile) != null)
            {
                ChangeParchmentFocus(-1);
                area = ParchmentAt(w, tile);
            }
            bool again = area != null && area == parchmentSelected;
            parchmentTile = tile;
            parchmentSelected = area;
            if (again && CanDrillParchment) ParchmentDrill();
            else
            {
                PublishParchmentFocus();
                RefreshParchmentCard();
                RevealParchment(parchmentCard);
            }
            PingParchment(position);
        }

        void ClearParchmentSelection()
        {
            CloseParchmentProvinceRename();
            parchmentTile = -1;
            themePickedCell = null;
            parchmentSelected = null;
            parchmentHover = 0;
            earthSelectedDivId = 0;
            earthLastClickPeeled = false;
            PublishParchmentFocus();
            if (parchmentPingMotion?.isRunning == true) parchmentPingMotion.Stop();
            parchmentPingMotion = null;
            if (parchmentPing != null) parchmentPing.style.opacity = 0;
            RefreshParchmentCard();
        }

        void RefreshParchmentCard()
        {
            if (parchmentCard == null) return;
            // The tile panel on the right already names the place, its holder and its province; the
            // left card keeps only what a thematic map adds (the city's faith, culture, numbers …).
            bool echoesTilePanel = parchmentTheme == ParchmentTheme.Political ||
                parchmentTheme == ParchmentTheme.NaturalProvinces || parchmentTheme == ParchmentTheme.Terrain;
            parchmentName.EnableInClassList("ec-hidden", echoesTilePanel);
            parchmentNote.EnableInClassList("ec-hidden", echoesTilePanel && parchmentTheme!=ParchmentTheme.NaturalProvinces);
            parchmentNote.tooltip=parchmentName.tooltip="";
            if (parchmentTheme != ParchmentTheme.Political) { RefreshThemeCard(); return; }
            CloseParchmentProvinceRename();
            parchmentRenameBtn?.AddToClassList("ec-hidden");
            foreach (var pair in parchmentButtons) pair.Value.EnableInClassList("ec-sel", pair.Key == parchmentLevel);
            var w = parchmentIndex?.World;
            var lord = w?.RealmByKey(parchmentFocus);
            parchmentBack.EnableInClassList("ec-hidden", lord == null);
            SetMiniButtonLabel(parchmentBack, "上一级", "返回上一级宗主");
            SetMiniButtonLabel(parchmentDrill, "看封臣", "展开选区内的直属封臣");
            parchmentContext.text = parchmentLevel switch {
                ParchmentLevel.Domains => lord == null ? "宗主疆域 · 点击领地查看封臣" : lord.Name + " · 直属封臣",
                ParchmentLevel.Realms => "列国直接管辖的土地",
                ParchmentLevel.Cities => "城市辖区",
                ParchmentLevel.EmpireTitles => "帝国法理 · 按正式核心着色",
                _ => "王国法理 · 按城市的主头衔着色" };
            bool hasTile = w != null && (uint)parchmentTile < w.TileCity.Length;
            parchmentCard.EnableInClassList("ec-has-region", hasTile);
            if (!hasTile) return;
            var area = parchmentSelected;
            var city = w.CityAt(parchmentTile);
            var owner = EffectiveRealmAt(w, parchmentTile);
            parchmentName.text = area?.Name ?? (parchmentLevel == ParchmentLevel.EmpireTitles ||
                parchmentLevel == ParchmentLevel.KingdomTitles ? "尚无法理归属" : "无辖属地区");
            var title = ParchmentPoliticalMap.PrimaryTitle(city);
            string legal = title?.data.name;
            if (city?.GetOrCreate(true)?.shared_titles?.Count > 0)
                foreach (var other in DeJureShareSystem.SharedTitles(city)) legal += "、" + other.data.name;
            var occupier = parchmentIndex.Occupier(parchmentTile);
            string note = "管辖国 · " + (owner?.Name ?? "无") + (city?.Alive == true ? "　城辖 · " + city.Name : "");
            if (occupier != null) note += "\n占领国 · " + occupier.Name;
            if (!string.IsNullOrEmpty(legal)) note += "\n王国法理 · " + legal;
            if (area?.Entity is EmpireCore primary && city != null)
                foreach (var other in DeJureShareSystem.CoresOf(city))
                    if (other != primary && !string.IsNullOrEmpty(other.name))
                        note += (other.false_core_against_empire_id > 0 ? "　争议核心 · " :
                            other.warlord_parent_core_id > 0 ? "　临时核心 · " : "　兼属 · ") + other.name;
            parchmentNote.text = note;
            parchmentDrill.EnableInClassList("ec-hidden", !CanDrillParchment);
            parchmentWiki.EnableInClassList("ec-hidden", !(area?.Entity is Realm) && !(area?.Entity is City));
        }

        void RevealParchment(VisualElement element)
        {
            if (element == null) return;
            if (parchmentMotion?.isRunning == true) { parchmentMotion.Stop(); }
            parchmentMotion = element.experimental.animation.Start(0f, 1f, 180, (el, value) =>
            {
                el.style.opacity = .4f + .6f * value;
                el.style.translate = new Translate(7 * (1-value), 0);
            }).Ease(Easing.OutCubic).OnCompleted(() =>
            {
                element.style.opacity = 1;
                element.style.translate = new Translate(0, 0);
                parchmentMotion = null;
            });
        }

        void PingParchment(Vector2 panelPoint)
        {
            if (parchmentPing == null) return;
            if (parchmentPingMotion?.isRunning == true) parchmentPingMotion.Stop();
            var point = hud.WorldToLocal(panelPoint);
            parchmentPing.style.left = point.x - 12;
            parchmentPing.style.top = point.y - 12;
            parchmentPingMotion = parchmentPing.experimental.animation.Start(0f, 1f, 250, (el, value) =>
            {
                el.style.scale = new Scale(Vector3.one * (.45f + value * .90f));
                el.style.opacity = 1 - value;
            }).Ease(Easing.OutQuad).OnCompleted(() => { parchmentPing.style.opacity = 0; parchmentPingMotion = null; });
        }
    }
}
