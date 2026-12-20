using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;
using Action = System.Action;

namespace Orbis.Flat
{
    // The civilization HUD on the EmpireCraft core: the political map shows the core's
    // realms (each city's tiles and claimed wilderness in its realm's colour, debounced
    // during fast simulation), clicking a tile follows its realm, and the core's big news
    // joins the chronicle strip.
    public sealed partial class FlatWorldApp
    {
        Realm activeRealm;
        int coreSelectedTile = -1;
        Texture2D coreOwners; Color32[] coreOwnerPixels;
        // One pixel per tile for the administrative map's district lines: R,G = city index + 1, B = 255 on sea.
        Texture2D coreCities; Color32[] coreCityPixels;
        EmpireWorld coreOwnersWorld; int coreOwnersRevision = -1, coreOwnersYear = -1;
        int coreWildernessVersion = -1;
        float lastCoreOwnersBuildTime = -10f;
        long coreNewsSeen; EmpireWorld coreNewsWorld;

        static EmpireWorld CoreWorld => EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;

        // The core is on for this session: ORBIS's own nation tools give way to it.
        static bool CoreEnabled => EmpireCoreDriver.Enabled;

        // The core world that belongs to the map on screen (it lags a frame behind a new world).
        EmpireWorld CoreHere()
        {
            var w = CoreWorld;
            return w != null && World != null && ReferenceEquals(w.Map, World) ? w : null;
        }

        static string Safe(Func<string> read, string fallback = "—")
        {
            try { string s = read(); return string.IsNullOrEmpty(s) ? fallback : s; }
            catch (Exception) { return fallback; }
        }

        static T SafeValue<T>(Func<T> read, T fallback)
        {
            try { return read(); } catch (Exception) { return fallback; }
        }

        static readonly string[] MonthNames = { "正月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "冬月", "腊月" };
        static int YearOf(EmpireWorld w, int month) => w.StartYear + (int)Math.Floor(month / 12.0);
        // A year for display: 前 N 年 before the first year (there is no year 0).
        static string YearText(EmpireWorld w, int month) { int y = YearOf(w, month); return y >= 1 ? y.ToString() : "前" + (1 - y); }
        static string MonthName(int month) => MonthNames[((month % 12) + 12) % 12];

        // Resolves the realm controlling a tile: direct city ownership first, then de-jure wilderness ownership.
        internal static Realm EffectiveRealmAt(EmpireWorld w, int tile)
        {
            if (w == null || tile < 0 || tile >= w.TileCity.Length) return null;
            int c = w.TileCity[tile];
            if (c >= 0 && c < w.Cities.Count)
            {
                var r = w.Cities[c].Alive ? w.Cities[c].Realm : null;
                return r != null && r.Alive ? r : null;
            }
            return ClaimedWildernessAt(w, tile);
        }

        static Realm ClaimedWildernessAt(EmpireWorld w, int tile) => ParchmentPoliticalMap.ClaimedWilderness(w, tile);

        // ---------- political map (debounced during fast simulation) ----------
        void SyncCoreTerritory()
        {
            if (!map || map.Material == null || (!FlatPalette.IsPolitical(map.Layer) && !FlatPalette.IsPolitical(map.VisibleLayer))) return;
            var w = CoreHere();
            if (w == null) return;
            if (map.Layer == MapLayer.Ck3Atlas && parchmentTheme != ParchmentTheme.Political)
            {
                SyncThemeSurface(w);
                return;
            }
            BindThemePage(Vector4.zero);
            int size = w.Width * w.Height;
            if (coreOwners == null || coreOwners.width != w.Width || coreOwners.height != w.Height)
            {
                if (coreOwners) Destroy(coreOwners);
                coreOwners = new Texture2D(w.Width, w.Height, TextureFormat.RGBA32, false, false)
                { name = "EmpireCraft realm colours", filterMode = FilterMode.Point, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 0 };
                coreOwnerPixels = new Color32[size];
                coreOwnersRevision = -1;
                if (coreCities) Destroy(coreCities);
                coreCities = new Texture2D(w.Width, w.Height, TextureFormat.RGBA32, false, true)
                { name = "EmpireCraft city districts", filterMode = FilterMode.Point, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 0 };
                coreCityPixels = new Color32[size];
            }
            bool worldChanged = !ReferenceEquals(w, coreOwnersWorld);
            bool parchment = map.Layer == MapLayer.Ck3Atlas;
            long activeKey = activeRealm != null && activeRealm.Alive ? activeRealm.Key : -1L;
            bool modeChanged = aw3PoliticalMode != coreOwnersMode || aw3VassalFocusKey != coreOwnersFocusKey ||
                               (aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical && activeKey != coreOwnersActiveKey);
            bool differentPage = parchment ? ParchmentPageChanged(w) : parchmentIndex != null;
            bool immediate = worldChanged || modeChanged || differentPage || coreOwnersRevision < 0;
            // Keep the visible ink, picking and fitted names on one published revision during a gesture.
            bool defer = parchment && navigation && (navigation.IsPointerDragging || navigation.IsZoomMoving);
            float now = Time.realtimeSinceStartup;
            // A month settled over several frames is painted once, when it is done.
            bool changed = !EmpireSimulation.InMonth(w) && (w.TerritoryRevision != coreOwnersRevision || w.Year != coreOwnersYear ||
                           coreWildernessVersion != WildernessSystem.Version);
            if (immediate || !defer && (changed && now - lastCoreOwnersBuildTime >= .45f ||
                                        parchment && ParchmentRecordsChanged()))
            {
                coreOwnersWorld = w; coreOwnersRevision = w.TerritoryRevision; coreOwnersYear = w.Year;
                coreWildernessVersion = WildernessSystem.Version;
                coreOwnersMode = aw3PoliticalMode; coreOwnersFocusKey = aw3VassalFocusKey; coreOwnersActiveKey = activeKey;
                lastCoreOwnersBuildTime = now;
                if (parchment) PaintParchment(w, worldChanged);
                else
                {
                    parchmentIndex = null;
                    PaintCoreTerritoryPixels(w, coreOwnerPixels);
                    PaintCoreCityPixels(w, coreCityPixels);
                }
                coreOwners.SetPixels32(coreOwnerPixels);
                coreOwners.Apply(false, false);
                coreCities.SetPixels32(coreCityPixels);
                coreCities.Apply(false, false);
            }
            if (map.Material.GetTexture("_OwnerTex") != coreOwners) map.Material.SetTexture("_OwnerTex", coreOwners);
            if (map.Material.GetTexture("_CityTex") != coreCities) map.Material.SetTexture("_CityTex", coreCities);
            if (parchment && map.ShowsCk3Atlas) SyncParchmentBorders();
            // Dashed county lines on the realm map, solid ones on the district map, none on the suzerain map.
            Shader.SetGlobalFloat("_TerritoryCityLines", aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts ? 2f :
                aw3PoliticalMode == AW3PoliticalMapMode.Standard ? 1f : 0f);
            var globeSurface = globe && globe.View ? globe.View.SurfaceMaterial : null;
            if (globeSurface && globeSurface.GetTexture("_FlatOwners") != coreOwners) globeSurface.SetTexture("_FlatOwners", coreOwners);
            if (globeSurface && globeSurface.GetTexture("_FlatCities") != coreCities) globeSurface.SetTexture("_FlatCities", coreCities);
        }

        // Clicking a tile on the map makes its realm the one the windows show.
        void FollowCoreSelection()
        {
            if (selected == coreSelectedTile) return;
            coreSelectedTile = selected;
            var w = CoreHere();
            if (w == null || selected < 0 || selected >= w.TileCity.Length) return;
            var realm = EffectiveRealmAt(w, selected);
            HandleAW3MapSelection(realm);
            if (realm != null && realm.Alive && realm != activeRealm) { activeRealm = realm; hudWindow?.Refresh(); }
        }

        // What the info panel says about the selected tile: its city and realm.
        string CoreTileNote(int tile)
        {
            var w = CoreHere();
            if (w == null || tile < 0 || tile >= w.TileCity.Length) return null;
            var city = w.CityAt(tile);
            if (city == null || !city.Alive)
            {
                var owner = EffectiveRealmAt(w, tile);
                return owner != null ? owner.Name + " · " + WildernessSystem.RegionOf(w.CellAt(tile)).Name : "无主之地";
            }
            string note = city.Realm != null && city.Realm.Alive ? city.Realm.Name + " · " + city.Name : city.Name;
            string siege = FrontSystem.SiegeText(CityPopulationSystem.Get(city));
            return siege == null ? note : note + " · " + siege;
        }

        static long CoreTotalPopulation(EmpireWorld w)
        {
            double total = w.PioneerPopulation;
            foreach (var city in w.Cities) if (city.Alive) total += city.Population;
            return (long)total;
        }

        // Camera to the realm's seat; the windows follow the realm.
        void FocusCoreRealm(Realm realm)
        {
            if (realm == null) return;
            activeRealm = realm;
            if (realm.Capital != null) FocusCoreTile(realm.Capital.Tile);
            hudWindow?.Refresh();
        }

        void FocusCoreTile(int tile)
        {
            if (World == null || tile < 0 || tile >= World.Count || !navigation || Busy) return;
            selected = tile; coreSelectedTile = tile; map.Select(tile);
            navigation.Focus(tile, CalendarDay);
            UpdateHUD();
        }

        // ---------- names ----------
        static string CultureOf(Realm realm) => Safe(() => realm.GetEmpireCraftCulture(true));
        static string CultureId(Realm realm) => SafeValue(() => CultureService.GetRealmCulture(realm), null);
        static string CultureName(string id) => Safe(() => id.GetCultureTranslate(), id ?? "—");
        static string RegimeOf(Realm realm)
        {
            return Safe(() =>
            {
                var regime = realm.GetRegime();
                return regime == null ? null : CompositeEmpireService.GetRegimeName(regime.type);
            });
        }

        // Big core news (the kinds that would flash on screen) joins the chronicle strip.
        // Returns whether anything was added.
        bool FeedCoreNews()
        {
            var w = CoreHere();
            if (w == null) return false;
            var items = w.News.Items;
            long posted = w.News.Posted;
            if (!ReferenceEquals(w, coreNewsWorld)) { coreNewsWorld = w; coreNewsSeen = posted; return false; }   // a new world: start from now
            long fresh = Math.Min(posted - coreNewsSeen, items.Count);
            coreNewsSeen = posted;
            bool added = false;
            for (int i = items.Count - (int)fresh; i < items.Count; i++)
            {
                var item = items[i];
                if (!item.OnScreen || string.IsNullOrWhiteSpace(item.Text)) continue;
                hudFeed.Insert(0, (YearText(w, item.Month) + " 年" + MonthName(item.Month), item.Text.Trim()));
                added = true;
            }
            while (hudFeed.Count > HudFeedRows) hudFeed.RemoveAt(hudFeed.Count - 1);
            return added;
        }
    }
}
