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
        AW3MapLabelPlan parchmentLabels;
        CancellationTokenSource parchmentLabelRequest;
        float parchmentNextCheck;
        int parchmentTile = -1, parchmentHover;
        Region parchmentSelected;
        bool parchmentVisible;
        static readonly int ParchmentSelectionId = Shader.PropertyToID("_ParchmentSelection");
        readonly Dictionary<ParchmentLevel, VisualElement> parchmentButtons = new();
        VisualElement parchmentLevels, parchmentCard, parchmentBack, parchmentDrill, parchmentWiki, parchmentPing;
        Label parchmentContext, parchmentName, parchmentNote;
        ValueAnimation<float> parchmentMotion, parchmentPingMotion;

        void InitParchmentControls(VisualElement legendScroll)
        {
            parchmentLevels = new VisualElement { name = "ecParchmentLevels" };
            parchmentLevels.AddToClassList("ec-hidden");
            hudLegend.Insert(hudLegend.IndexOf(legendScroll), parchmentLevels);
            var row = new VisualElement();
            row.AddToClassList("ec-parchment-row");
            parchmentLevels.Add(row);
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
            parchmentNote = Hud.Text("", "ec-parchment-note");
            parchmentCard.Add(parchmentNote);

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
            if (visible == parchmentVisible) return;
            parchmentVisible = visible;
            parchmentLevels.EnableInClassList("ec-hidden", !visible);
            hudLegend.EnableInClassList("ec-parchment-open", visible);
            if (visible)
            {
                RefreshParchmentCard();
                RevealParchment(parchmentLevels);
            }
            else
            {
                ClearParchmentSelection();
                if (parchmentMotion?.isRunning == true) parchmentMotion.Stop();
                parchmentMotion = null;
                parchmentPing.style.opacity = 0;
                aw3HoverTip.Hide();
            }
        }

        bool ParchmentNeedsRebuild(EmpireWorld w)
        {
            if (parchmentIndex?.World != w || parchmentIndex.Level != parchmentLevel ||
                (parchmentIndex.Hierarchy?.FocusRealmId ?? -1) != parchmentFocus) return true;
            float now = Time.unscaledTime;
            if (now < parchmentNextCheck) return false;
            parchmentNextCheck = now + .75f;
            return parchmentIndex.RecordsChanged();
        }

        AW3MapLabelPlan GetParchmentLabels(EmpireWorld world)
        {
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

        Region ParchmentAt(EmpireWorld w, int tile)
        {
            if (w == null || parchmentIndex?.World != w || (uint)tile >= w.TileCity.Length) return null;
            int city = w.TileCity[tile];
            return city >= 0 ? parchmentIndex.ForCityTile(tile, city) :
                (parchmentLevel == ParchmentLevel.Domains || parchmentLevel == ParchmentLevel.Realms)
                    ? parchmentIndex.ForRealm(ClaimedWildernessAt(w, tile)) : null;
        }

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
            if (CanDrillParchment) ChangeParchmentFocus(((Realm)parchmentSelected.Entity).Key);
        }
        void ParchmentUp()
        {
            if (parchmentFocus >= 0 && parchmentIndex != null) ChangeParchmentFocus(parchmentIndex.ParentOf(parchmentFocus));
        }

        void SetParchmentHover(int ink)
        {
            if (parchmentHover == ink) return;
            parchmentHover = ink;
            PublishParchmentFocus();
        }

        void PublishParchmentFocus() => Shader.SetGlobalVector(ParchmentSelectionId, new Vector4(
            parchmentHover, parchmentSelected?.Ink ?? 0, parchmentLevel == ParchmentLevel.Cities ? 0 : 1, 0));

        void UpdateParchmentHover(EmpireWorld w)
        {
            var screen = ScreenPoint(editPointer);
            if (navigation.TryGetPlanetLocation(screen, out var location) && !FlatTerrainAnalysis.AreaWater(WaterAtLocation(location)))
            {
                int tile = w.Map.Index((int)(PlanetCoordinateSystem.MapU(location)*w.Width),
                    Mathf.Clamp((int)(PlanetCoordinateSystem.MapV(location)*w.Height), 0, w.Height-1));
                var area = ParchmentAt(w, tile);
                if (area != null)
                {
                    SetParchmentHover(area.Ink);
                    aw3HoverTip.Show(area.Name);
                    aw3HoverTip.PositionAt(editPointer);
                    return;
                }
            }
            SetParchmentHover(0);
            aw3HoverTip.Hide();
        }

        void PickParchment(int tile, WaterKind water, Vector2 position)
        {
            var w = CoreHere();
            if (w == null || FlatTerrainAnalysis.AreaWater(water)) { ClearParchmentSelection(); return; }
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
            parchmentTile = -1;
            parchmentSelected = null;
            parchmentHover = 0;
            PublishParchmentFocus();
            if (parchmentPingMotion?.isRunning == true) parchmentPingMotion.Stop();
            parchmentPingMotion = null;
            if (parchmentPing != null) parchmentPing.style.opacity = 0;
            RefreshParchmentCard();
        }

        void RefreshParchmentCard()
        {
            if (parchmentCard == null) return;
            foreach (var pair in parchmentButtons) pair.Value.EnableInClassList("ec-sel", pair.Key == parchmentLevel);
            var w = parchmentIndex?.World;
            var lord = w?.RealmByKey(parchmentFocus);
            parchmentBack.EnableInClassList("ec-hidden", lord == null);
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
