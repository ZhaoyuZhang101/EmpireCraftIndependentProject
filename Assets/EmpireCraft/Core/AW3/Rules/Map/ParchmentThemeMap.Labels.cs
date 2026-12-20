using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public sealed partial class ParchmentThemeMap
    {
        AW3MapLabelPlan labels;

        public AW3MapLabelPlan Labels() => labels ??= CaptureLabels().Fit(default);

        // Capture the live thematic tiles on the simulation thread so curved label fitting runs safely off-thread.
        public LabelLayout CaptureLabels(LabelLayout previous = null) => new LabelLayout(this, previous);

        public sealed class LabelLayout
        {
            sealed class Area
            {
                public readonly List<AW3TileCoord> Tiles = new();
                public readonly HashSet<AW3TileCoord> Passages = new();
                public readonly Dictionary<AW3TileCoord, int> TileCityIds = new();
                public readonly Dictionary<int, long> CityRealmKeys = new();
                public readonly Dictionary<int, string> CityValueTexts;
                public readonly string Name;
                public List<AW3MapLabelEntry> Names;

                public Area(string name, bool trackCityValues)
                {
                    Name = name;
                    if (trackCityValues)
                        CityValueTexts = new Dictionary<int, string>();
                }
            }

            readonly Dictionary<long, Area> areas = new();
            readonly EmpireWorld world;
            readonly ParchmentTheme theme;
            readonly int width;
            readonly int reusedAreas;
            public AW3MapLabelPlan ReusedLabels { get; }
            public bool FullyReused => reusedAreas == areas.Count;

            internal LabelLayout(ParchmentThemeMap index, LabelLayout previous)
            {
                world = index.World;
                theme = index.Theme;
                width = world.Width;
                ReusedLabels = new AW3MapLabelPlan();
                if (!index.HasOverlay) return;

                bool trackCityValues = index.bands != null;
                foreach (var city in world.Cities)
                {
                    if (city == null || !city.Alive) continue;
                    var district = index.ForCity(city.Id);
                    if (district == null) continue;
                    foreach (int tile in city.Tiles)
                    {
                        if ((uint)tile < world.TileCity.Length && world.TileCity[tile] == city.Id &&
                            !FlatTerrainAnalysis.AreaWater(world.Map.Water[tile]))
                            Add(tile, city.Id, district);
                    }
                }

                void Add(int tile, int cityId, District district)
                {
                    var category = district.Category;
                    if (!areas.TryGetValue(category.Key, out var area))
                        areas.Add(category.Key, area = new Area(category.Name, trackCityValues));
                    int x = tile % width, y = tile / width;
                    var coord = new AW3TileCoord(x, y);
                    area.Tiles.Add(coord);
                    area.TileCityIds[coord] = cityId;
                    if (!area.CityRealmKeys.ContainsKey(cityId))
                        area.CityRealmKeys[cityId] = district.City?.Realm?.Key ?? -1L;
                    if (trackCityValues)
                        area.CityValueTexts[cityId] = district.ValueText;
                    FindPassage(area, category, x, y, 1, 0);
                    FindPassage(area, category, x, y, 0, 1);
                }

                void FindPassage(Area area, Category category, int x, int y, int dx, int dy)
                {
                    int limit = Math.Max(1, Math.Min(3, width / 512));
                    for (int span = 1; span <= limit + 1; span++)
                    {
                        int row = y + dy * span;
                        if (row >= world.Height) return;
                        int col = (x + dx * span) % width, other = row * width + col;
                        var water = world.Map.Water[other];
                        if (water == WaterKind.ShallowOcean || water == WaterKind.Lake) continue;
                        if (span == 1 || FlatTerrainAnalysis.AreaWater(water)) return;
                        var opposite = index.ForCity(world.TileCity[other]);
                        if (opposite != null && opposite.Category.Key == category.Key)
                            for (int j = 1; j < span; j++)
                                area.Passages.Add(new AW3TileCoord((x + dx * j) % width, y + dy * j));
                        return;
                    }
                }

                if (previous?.world != world || previous.theme != theme) return;
                foreach (var pair in areas)
                {
                    var current = pair.Value;
                    if (previous.areas.TryGetValue(pair.Key, out var old) && old.Names != null &&
                        old.Name == current.Name && old.Tiles.Count == current.Tiles.Count &&
                        old.Tiles.SequenceEqual(current.Tiles) && old.Passages.SetEquals(current.Passages) &&
                        SameCityValues(old, current))
                    {
                        current.Names = old.Names;
                        ReusedLabels.CountryLabels.AddRange(old.Names);
                        reusedAreas++;
                    }
                }
                Sort(ReusedLabels);
            }

            static bool SameCityValues(Area a, Area b)
            {
                if (a.CityValueTexts == null && b.CityValueTexts == null) return true;
                if (a.CityValueTexts == null || b.CityValueTexts == null ||
                    a.CityValueTexts.Count != b.CityValueTexts.Count) return false;
                foreach (var pair in a.CityValueTexts)
                    if (!b.CityValueTexts.TryGetValue(pair.Key, out string text) || text != pair.Value) return false;
                return true;
            }

            public AW3MapLabelPlan Fit(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (FullyReused) return ReusedLabels;
                var plan = new AW3MapLabelPlan();
                foreach (var area in areas.Values)
                {
                    token.ThrowIfCancellationRequested();
                    if (area.Names == null)
                    {
                        area.Names = new List<AW3MapLabelEntry>();
                        FitThematicArea(area, token);
                    }
                    plan.CountryLabels.AddRange(area.Names);
                }
                Sort(plan);
                return plan;
            }

            void FitThematicArea(Area area, CancellationToken token)
            {
                // Split into connected components matching the painted theme wash:
                // 1) Each connected component gets a primary sweeping label (exact city count if single-city
                //    quantitative, or the category name for religion/culture/government and multi-city bands).
                // 2) Whenever a connected component spans multiple cities/realms, also emit lower-priority
                //    per-realm (or per-city) sub-labels so zooming into one corner of a huge shared-government /
                //    shared-culture / shared-faith bloc still displays crisp labels right on screen, while
                //    zoomed-out views deduplicate overlapping sub-labels automatically via screen bounds!
                bool quantitative = area.CityValueTexts != null;
                var remaining = new HashSet<AW3TileCoord>(area.Tiles);
                remaining.UnionWith(area.Passages);
                var stack = new Stack<AW3TileCoord>();
                foreach (var start in area.Tiles)
                {
                    token.ThrowIfCancellationRequested();
                    if (!remaining.Remove(start)) continue;
                    var compTiles = new List<AW3TileCoord>();
                    var compPassages = new HashSet<AW3TileCoord>();
                    var citiesInComp = new Dictionary<int, List<AW3TileCoord>>();
                    var realmsInComp = new Dictionary<long, List<AW3TileCoord>>();
                    stack.Push(start);
                    while (stack.Count > 0)
                    {
                        var p = stack.Pop();
                        if (area.Passages.Contains(p)) compPassages.Add(p);
                        else
                        {
                            compTiles.Add(p);
                            if (area.TileCityIds.TryGetValue(p, out int cid))
                            {
                                if (!citiesInComp.TryGetValue(cid, out var cList))
                                    citiesInComp.Add(cid, cList = new List<AW3TileCoord>());
                                cList.Add(p);
                                long rKey = area.CityRealmKeys.TryGetValue(cid, out long rk) ? rk : -1L;
                                if (!realmsInComp.TryGetValue(rKey, out var rList))
                                    realmsInComp.Add(rKey, rList = new List<AW3TileCoord>());
                                rList.Add(p);
                            }
                        }
                        Visit(p.X - 1, p.Y); Visit(p.X + 1, p.Y); Visit(p.X, p.Y - 1); Visit(p.X, p.Y + 1);
                    }
                    void Visit(int x, int y)
                    {
                        int wrapped = ((x % width) + width) % width;
                        var next = new AW3TileCoord(wrapped, y);
                        if (remaining.Remove(next)) stack.Push(next);
                    }
                    if (compTiles.Count == 0) continue;
                    string primaryLabel = quantitative && citiesInComp.Count == 1 &&
                        area.CityValueTexts.TryGetValue(citiesInComp.Keys.First(), out string exact)
                        ? exact : area.Name;
                    AppendCurves(area.Names, primaryLabel, ParchmentNameCurve.Fit(compTiles, width, token, compPassages, labelAllComponents: true));

                    // Multi-city / multi-realm thematic blocs get secondary local sub-labels for zoomed-in readability.
                    if (citiesInComp.Count >= 2)
                    {
                        if (quantitative)
                        {
                            foreach (var pair in citiesInComp)
                            {
                                if (pair.Value.Count < 4) continue;
                                string cityLabel = area.CityValueTexts.TryGetValue(pair.Key, out string val) ? val : area.Name;
                                AppendCurves(area.Names, cityLabel, ParchmentNameCurve.Fit(pair.Value, width, token, labelAllComponents: false));
                            }
                        }
                        else if (realmsInComp.Count >= 2)
                        {
                            foreach (var pair in realmsInComp)
                            {
                                if (pair.Value.Count < 4) continue;
                                AppendCurves(area.Names, area.Name, ParchmentNameCurve.Fit(pair.Value, width, token, labelAllComponents: false));
                            }
                        }
                        else
                        {
                            foreach (var pair in citiesInComp)
                            {
                                if (pair.Value.Count < 6) continue;
                                AppendCurves(area.Names, area.Name, ParchmentNameCurve.Fit(pair.Value, width, token, labelAllComponents: false));
                            }
                        }
                    }
                }
            }

            void AppendCurves(List<AW3MapLabelEntry> target, string label, List<ParchmentNameCurve> curves)
            {
                foreach (var curve in curves)
                {
                    var mid = curve.At(.5f, out var tangent);
                    target.Add(new AW3MapLabelEntry
                    {
                        EntityKey = -1L,
                        DisplayName = label,
                        FormattedName = label,
                        TileX = (mid.X % width + width) % width,
                        TileY = mid.Y,
                        TileSize = curve.Height,
                        AreaTiles = curve.Area,
                        Baseline = curve,
                        AngleDeg = (float)(Math.Atan2(tangent.Y, tangent.X) * 180 / Math.PI),
                        IsFocusMember = true
                    });
                }
            }

            static void Sort(AW3MapLabelPlan plan) => plan.CountryLabels.Sort((a, b) =>
            {
                int size = b.AreaTiles.CompareTo(a.AreaTiles);
                if (size != 0) return size;
                int y = a.TileY.CompareTo(b.TileY);
                return y != 0 ? y : a.TileX.CompareTo(b.TileX);
            });
        }
    }

    // Curved province names drawn directly onto the Natural Provinces parchment map.
    // Province names are dynamically localized per sovereign country/culture (and indigenous
    // regional culture on unclaimed land), so different countries and cultures call the exact
    // same natural province by different names.
    public static class ParchmentProvinceLabels
    {
        static int StableStringHash(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < text.Length; i++)
                    h = (h ^ text[i]) * 16777619u;
                return (int)h;
            }
        }

        static int ProvinceAnchorTile(EmpireWorld world, int provinceId)
        {
            var tiles = world?.Map?.NaturalProvinces?.TilesOf(provinceId);
            if (tiles == null || tiles.Count == 0) return -1;
            int minTile = int.MaxValue;
            for (int i = 0; i < tiles.Count; i++)
                if (tiles[i] < minTile) minTile = tiles[i];
            return minTile;
        }

        static int CultureSalt(string cultureFamily, long cultureKey, long realmKey)
        {
            unchecked
            {
                int salt = StableStringHash(cultureFamily);
                if (cultureKey != 0L) salt ^= (int)((cultureKey * 2654435761L) ^ (cultureKey >> 16));
                if (string.IsNullOrWhiteSpace(cultureFamily) && cultureKey == 0L && realmKey != 0L)
                    salt ^= (int)((realmKey * 2246822519L) ^ (realmKey >> 13));
                return salt;
            }
        }

        public const int MaxCustomNameLength = 32;

        static string NormalizeCultureScope(string cultureScope) =>
            string.IsNullOrWhiteSpace(cultureScope) ? null : cultureScope.Trim();

        static string SanitizeCustomName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new System.Text.StringBuilder(raw.Length);
            bool lastSpace = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (char.IsControl(ch)) continue;
                if (char.IsWhiteSpace(ch))
                {
                    if (sb.Length > 0 && !lastSpace) { sb.Append(' '); lastSpace = true; }
                    continue;
                }
                sb.Append(ch);
                lastSpace = false;
            }
            string cleaned = sb.ToString().Trim();
            return cleaned.Length > MaxCustomNameLength ? cleaned.Substring(0, MaxCustomNameLength).TrimEnd() : cleaned;
        }

        static string RealmCultureFamily(Realm realm)
        {
            if (realm == null) return null;
            string family = Names.PeopleOf(realm);
            if (!string.IsNullOrWhiteSpace(family)) return family;
            string extra = realm.GetOrCreate(false)?.realm_culture;
            return string.IsNullOrWhiteSpace(extra) ? null : extra;
        }

        public static string CultureScopeForRealm(EmpireWorld world, Realm realm, int provinceId = 0)
        {
            if (realm == null || !realm.Alive) return null;
            string family = RealmCultureFamily(realm);
            if (!string.IsNullOrWhiteSpace(family)) return NormalizeCultureScope(family);
            if (realm.Culture != null && realm.Culture.Alive) return "#c:" + realm.Culture.Key;
            if (world != null && provinceId > 0)
            {
                int anchor = ProvinceAnchorTile(world, provinceId);
                if (anchor >= 0)
                {
                    string siteFamily = CultureGeography.FamilyForSite(world, anchor);
                    if (!string.IsNullOrWhiteSpace(siteFamily)) return NormalizeCultureScope(siteFamily);
                }
            }
            return "#r:" + realm.Key;
        }

        static string CultureScopeForLookup(EmpireWorld world, int provinceId, string cultureFamily, long cultureKey, long realmKey)
        {
            if (!string.IsNullOrWhiteSpace(cultureFamily)) return NormalizeCultureScope(cultureFamily);
            if (cultureKey > 0L) return "#c:" + cultureKey;
            if (world != null && provinceId > 0)
            {
                int anchor = ProvinceAnchorTile(world, provinceId);
                if (anchor >= 0)
                {
                    string siteFamily = CultureGeography.FamilyForSite(world, anchor);
                    if (!string.IsNullOrWhiteSpace(siteFamily)) return NormalizeCultureScope(siteFamily);
                }
            }
            return realmKey > 0L ? "#r:" + realmKey : null;
        }

        public static string CultureDisplayName(Realm ownerRealm)
        {
            if (ownerRealm == null) return "";
            var culture = ownerRealm.Culture ?? ownerRealm.Capital?.Culture;
            if (culture != null)
            {
                string name = string.IsNullOrWhiteSpace(culture.Name) ? culture.Family : culture.Name;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    if (OnomasticsRule.ALL_CULTURE_TRANSLATE.ContainsKey(name)) return name.GetCultureTranslate();
                    return name == culture.Family && LM.Has(name) ? LM.Get(name) : name;
                }
            }
            string family = RealmCultureFamily(ownerRealm);
            if (!string.IsNullOrWhiteSpace(family))
            {
                if (OnomasticsRule.ALL_CULTURE_TRANSLATE.ContainsKey(family)) return family.GetCultureTranslate();
                return LM.Has(family) ? LM.Get(family) : family;
            }
            return ownerRealm.Name ?? "";
        }

        static void ResolveProvinceOwnership(EmpireWorld world, int provinceId, out Realm ownerRealm, out City seatCity)
        {
            ownerRealm = null;
            seatCity = null;
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || provinceId <= 0) return;

            var tiles = provinces.TilesOf(provinceId);
            if (tiles.Count == 0) return;

            int ownerCityId = -1;
            Realm wildernessOwner = null;
            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i];
                int cid = (uint)tile < (uint)world.TileCity.Length ? world.TileCity[tile] : -1;
                if (cid >= 0 && cid < world.Cities.Count)
                {
                    var city = world.Cities[cid];
                    if (city?.Alive == true)
                    {
                        if (ownerCityId < 0) ownerCityId = cid;
                        if (city.Tile == tile && (seatCity == null || city.Id < seatCity.Id)) seatCity = city;
                    }
                }
                else if (wildernessOwner == null)
                {
                    var holder = ParchmentPoliticalMap.ClaimedWilderness(world, tile);
                    if (holder != null && holder.Alive) wildernessOwner = holder;
                }
            }

            City ownerCity = ownerCityId >= 0 ? world.Cities[ownerCityId] : null;
            ownerRealm = ownerCity?.Realm;
            if (ownerRealm == null || !ownerRealm.Alive) ownerRealm = wildernessOwner;
        }

        public static Realm ProvinceOwner(EmpireWorld world, int provinceId)
        {
            ResolveProvinceOwnership(world, provinceId, out var ownerRealm, out _);
            return ownerRealm;
        }

        /// <summary>
        /// Resolves the sovereign owner and culture scope of an owned province.
        /// Returns false for invalid or unclaimed (无主) provinces.
        /// </summary>
        public static bool TryGetOwnerCultureInfo(
            EmpireWorld world, int provinceId,
            out Realm ownerRealm, out string cultureScope, out string cultureDisplayName)
        {
            ownerRealm = null;
            cultureScope = null;
            cultureDisplayName = "";
            if (world?.Map?.NaturalProvinces == null || provinceId <= 0) return false;
            ResolveProvinceOwnership(world, provinceId, out ownerRealm, out _);
            if (ownerRealm == null || !ownerRealm.Alive) return false;
            cultureScope = CultureScopeForRealm(world, ownerRealm, provinceId);
            if (string.IsNullOrWhiteSpace(cultureScope)) return false;
            cultureDisplayName = CultureDisplayName(ownerRealm);
            if (string.IsNullOrWhiteSpace(cultureDisplayName)) cultureDisplayName = ownerRealm.Name ?? cultureScope;
            return true;
        }

        public static bool HasCustomProvinceNameForCurrentOwner(EmpireWorld world, int provinceId) =>
            TryGetOwnerCultureInfo(world, provinceId, out _, out string cultureScope, out _) &&
            world.TryGetCustomProvinceName(provinceId, cultureScope, out _);

        /// <summary>
        /// Renames <paramref name="provinceId"/> strictly within the current sovereign owner's culture.
        /// Other cultures keep their own names; unclaimed provinces cannot be renamed.
        /// Passing an empty or whitespace name resets the custom override for the current owner's culture.
        /// </summary>
        public static bool TryRenameProvinceForCurrentOwner(
            EmpireWorld world, int provinceId, string newName,
            out string cultureDisplayName, out string appliedName, out string error)
        {
            cultureDisplayName = "";
            appliedName = "";
            error = null;
            if (!TryGetOwnerCultureInfo(world, provinceId, out var ownerRealm, out string cultureScope, out cultureDisplayName))
            {
                error = "无主地块无法改名。";
                return false;
            }

            string cleaned = SanitizeCustomName(newName);
            var seat=DistrictTitles.Owner(world,provinceId);
            if (seat!=null && seat.Realm==ownerRealm && ReferenceEquals(world,EmpireWorld.Current))
            {
                appliedName=DistrictTitles.Rename(seat,cleaned);
                return true;
            }
            if (cleaned.Length == 0)
            {
                world.ClearCustomProvinceName(provinceId, cultureScope);
                appliedName = ProvinceNameForRealm(world, provinceId, ownerRealm);
                return true;
            }

            // Avoid storing a redundant override when the player confirms the already-active default name.
            if (!world.TryGetCustomProvinceName(provinceId, cultureScope, out _))
            {
                string currentDefault = ProvinceNameForRealm(world, provinceId, ownerRealm);
                if (string.Equals(cleaned, currentDefault, StringComparison.Ordinal))
                {
                    appliedName = currentDefault;
                    return true;
                }
            }
            else
            {
                string defaultName = DefaultProvinceNameForRealm(world, provinceId, ownerRealm);
                if (string.Equals(cleaned, defaultName, StringComparison.Ordinal))
                {
                    world.ClearCustomProvinceName(provinceId, cultureScope);
                    appliedName = defaultName;
                    return true;
                }
            }

            world.SetCustomProvinceName(provinceId, cultureScope, cleaned);
            appliedName = cleaned;
            return true;
        }

        public static bool TryResetProvinceNameForCurrentOwner(
            EmpireWorld world, int provinceId,
            out string cultureDisplayName, out string restoredName, out string error) =>
            TryRenameProvinceForCurrentOwner(world, provinceId, "", out cultureDisplayName, out restoredName, out error);

        sealed class EarthProvinceTemplateCache
        {
            public readonly int Revision;
            public readonly int Width;
            public readonly int Height;
            public readonly EarthProvinceTemplate Template;
            public readonly Dictionary<int, ushort> ProvinceToTemplate = new();
            public readonly HashSet<int> Impassable = new();

            public EarthProvinceTemplateCache(int revision, int width, int height, EarthProvinceTemplate template)
            {
                Revision = revision;
                Width = width;
                Height = height;
                Template = template;
            }
        }

        static readonly ConditionalWeakTable<NaturalProvinceMap, EarthProvinceTemplateCache> EarthCaches = new();
        static readonly object EarthCacheLock = new();

        /// <summary>
        /// Resolves the localized Simplified Chinese CK3 historical county/duchy name (honoring CK3
        /// cultural_names exonyms for <paramref name="cultureFamily"/>) on the pre-made Earth preset.
        /// Returns false for non-Earth worlds, provinces outside CK3 Eurasia, or impassable ranges.
        /// </summary>
        public static bool TryGetEarthProvinceTemplateId(
            EmpireWorld world, int provinceId, out ushort tplId, out bool isImpassable)
        {
            tplId = 0;
            isImpassable = false;
            var map = world?.Map;
            var provinces = map?.NaturalProvinces;
            if (map == null || provinces == null || map.Preset != TerrainPreset.Earth || provinceId <= 0)
                return false;

            var tpl = EarthProvinceTemplate.TryGetDefault();
            if (tpl == null) return false;

            lock (EarthCacheLock)
            {
                if (!EarthCaches.TryGetValue(provinces, out var cache) ||
                    cache.Revision != provinces.Revision ||
                    cache.Width != map.Width ||
                    cache.Height != map.Height ||
                    !ReferenceEquals(cache.Template, tpl))
                {
                    cache = new EarthProvinceTemplateCache(provinces.Revision, map.Width, map.Height, tpl);
                    EarthCaches.Remove(provinces);
                    EarthCaches.Add(provinces, cache);
                }
                if (!cache.ProvinceToTemplate.TryGetValue(provinceId, out tplId))
                {
                    tplId = tpl.ResolveForProvince(provinces, map.Width, map.Height, provinceId, out isImpassable);
                    cache.ProvinceToTemplate[provinceId] = tplId;
                    if (isImpassable) cache.Impassable.Add(provinceId);
                }
                else
                {
                    isImpassable = cache.Impassable.Contains(provinceId);
                }
            }

            return tplId > 0;
        }

        public static bool TryGetEarthCk3ProvinceName(
            EmpireWorld world, int provinceId, string cultureFamily, out string ck3Name)
        {
            ck3Name = null;
            if (!TryGetEarthProvinceTemplateId(world, provinceId, out ushort tplId, out bool isImpassable) || isImpassable)
                return false;
            var tpl = EarthProvinceTemplate.TryGetDefault();
            if (tpl == null) return false;
            string resolved = tpl.GetName(tplId, tpl.UseDuchiesForWidth(world.Map.Width), cultureFamily);
            if (string.IsNullOrWhiteSpace(resolved)) return false;
            ck3Name = resolved;
            return true;
        }

        static AW3MapLabelEntry MakeAnchorEntry(
            string name, EarthProvinceTemplate.LabelAnchor anchor, EarthProvinceTemplate tpl,
            int worldW, int worldH, EarthDivisionLevel level, bool focused = true)
        {
            float sx = (float)worldW / tpl.FullWidth;
            float sy = (float)worldH / tpl.FullHeight;
            float cx = anchor.Cx * sx;
            float cy = anchor.Cy * sy;
            float scale = level switch
            {
                EarthDivisionLevel.Location => 1.00f,
                EarthDivisionLevel.Province => 0.94f,
                EarthDivisionLevel.Area => 0.90f,
                EarthDivisionLevel.Region => 0.72f,
                EarthDivisionLevel.Subcontinent => 0.56f,
                _ => 0.92f
            };
            float minW = level == EarthDivisionLevel.Location ? 0.45f : (level == EarthDivisionLevel.Province ? 0.75f : 1.0f);
            float minH = level == EarthDivisionLevel.Location ? 0.30f : (level == EarthDivisionLevel.Province ? 0.50f : 0.70f);
            float spanW = Math.Max(minW, anchor.SpanX * sx * scale);
            float spanH = Math.Max(minH, anchor.SpanY * sy * scale);
            if (level == EarthDivisionLevel.Region) spanH = Math.Min(spanH, spanW * 0.38f);
            else if (level == EarthDivisionLevel.Subcontinent) spanH = Math.Min(spanH, spanW * 0.30f);
            int area = Math.Max(1, (int)(spanW * spanH));
            var curve = ParchmentNameCurve.FromSegment(cx, cy, spanW, spanH, area);
            return new AW3MapLabelEntry
            {
                EntityKey = -1L,
                DisplayName = name,
                FormattedName = name,
                TileX = (cx % worldW + worldW) % worldW,
                TileY = cy,
                TileSize = curve.Height,
                AreaTiles = area,
                Baseline = curve,
                AngleDeg = 0f,
                IsFocusMember = focused
            };
        }

        /// <summary>
        /// Returns true if any natural province inside the given Earth EU5 division (Location/Province/Area/Region/Subcontinent)
        /// is owned by a live realm, keeping unclaimed regions strictly unnamed ("无主的地块没有名字").
        /// </summary>
        public static bool IsEarthDivisionOwned(EmpireWorld world, EarthDivisionLevel level, ushort divId)
        {
            var map = world?.Map;
            var provinces = map?.NaturalProvinces;
            var tpl = EarthProvinceTemplate.TryGetDefault();
            if (map == null || provinces == null || map.Preset != TerrainPreset.Earth || tpl == null || !tpl.HasLocations || divId == 0)
                return false;
            bool useDuchies = tpl.UseDuchiesForWidth(map.Width);
            if (level == EarthDivisionLevel.Location)
                divId = tpl.LocationToProvince(divId, useDuchies);
            else if (level == EarthDivisionLevel.Province && useDuchies)
                divId = tpl.ProvinceToDivision(divId, EarthDivisionLevel.Area, false);
            var visited = new HashSet<int>();
            for (int t = 0; t < map.Count; t++)
            {
                int pid = provinces.ProvinceAt(t);
                if (pid <= 0 || !visited.Add(pid)) continue;
                if (string.IsNullOrWhiteSpace(ProvinceName(world, pid))) continue;
                if (!TryGetEarthProvinceTemplateId(world, pid, out ushort tplId, out bool impass) || impass) continue;
                if (level == EarthDivisionLevel.Location || level == EarthDivisionLevel.Province)
                {
                    if (tplId == divId) return true;
                }
                else if (tpl.ProvinceToDivision(tplId, level, useDuchies) == divId)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Builds instant pre-baked calligraphy labels for any of the 5 EU5 Earth division tiers
        /// (Location / Province / Area / Region / Subcontinent) AND mixed progressive drill-down stacks,
        /// strictly honoring unclaimed-unnamed.
        /// </summary>
        public static AW3MapLabelPlan BuildEarthDivisionLabels(
            EmpireWorld world, EarthDivisionLevel baseLevel,
            IReadOnlyList<EarthDivisionScope> drillStack = null, Realm viewerRealm = null)
        {
            var plan = new AW3MapLabelPlan();
            var map = world?.Map;
            var provinces = map?.NaturalProvinces;
            var tpl = EarthProvinceTemplate.TryGetDefault();
            if (map == null || provinces == null || map.Preset != TerrainPreset.Earth || tpl == null || !tpl.HasLocations)
                return plan;

            bool useDuchies = tpl.UseDuchiesForWidth(map.Width);
            bool hasDrill = drillStack != null && drillStack.Count > 0;
            var ownedTplToName = new Dictionary<ushort, string>();
            var visitedPids = new HashSet<int>();
            for (int t = 0; t < map.Count; t++)
            {
                int pid = provinces.ProvinceAt(t);
                if (pid <= 0 || !visitedPids.Add(pid)) continue;
                // Strictly respect 无主的地块没有名字: only owned provinces contribute labels!
                string provLabel = ProvinceName(world, pid, viewerRealm);
                if (string.IsNullOrWhiteSpace(provLabel)) continue;
                if (TryGetEarthProvinceTemplateId(world, pid, out ushort tplId, out bool impass) && !impass)
                    ownedTplToName[tplId] = provLabel;
            }

            if (!hasDrill)
            {
                if (baseLevel == EarthDivisionLevel.Location)
                {
                    var emitted = new HashSet<ushort>();
                    foreach (ushort pOrA in ownedTplToName.Keys)
                    {
                        if (!useDuchies) EmitLocationsForProvince(pOrA, emitted, plan.CountryLabels, focused: true);
                        else
                        {
                            for (ushort p = 1; p <= tpl.CountyCount; p++)
                                if (tpl.ProvinceToDivision(p, EarthDivisionLevel.Area, false) == pOrA)
                                    EmitLocationsForProvince(p, emitted, plan.CountryLabels, focused: true);
                        }
                    }
                }
                else if (baseLevel == EarthDivisionLevel.Area || baseLevel == EarthDivisionLevel.Region || baseLevel == EarthDivisionLevel.Subcontinent)
                {
                    var divIds = new HashSet<ushort>();
                    foreach (ushort pOrA in ownedTplToName.Keys)
                    {
                        ushort did = tpl.ProvinceToDivision(pOrA, baseLevel, useDuchies);
                        if (did > 0 && !tpl.IsDivisionImpassable(baseLevel, did, useDuchies))
                            divIds.Add(did);
                    }
                    foreach (ushort did in divIds)
                    {
                        string name = tpl.GetDivisionName(baseLevel, did);
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        var anchor = tpl.GetDivisionAnchor(baseLevel, did);
                        if (!anchor.Valid) continue;
                        plan.CountryLabels.Add(MakeAnchorEntry(name, anchor, tpl, map.Width, map.Height, baseLevel, focused: true));
                    }
                }
                plan.CountryLabels.Sort((a, b) => b.AreaTiles.CompareTo(a.AreaTiles));
                return plan;
            }

            // Mixed multi-tier progressive peel-open (drillStack non-empty):
            // Resolve each owned province's visible division tier and prioritize freshly peeled children first!
            var emittedLocs = new HashSet<ushort>();
            var emittedSubLocs = new HashSet<ushort>();
            var emittedProvs = new HashSet<ushort>();
            var emittedMacros = new HashSet<int>();
            var priorityEntries = new List<(int tierRank, bool focused, AW3MapLabelEntry entry)>();

            foreach (var pair in ownedTplToName)
            {
                ushort pOrA = pair.Key;
                string liveName = pair.Value;
                if (!useDuchies)
                {
                    ProcessOwnedProvince(pOrA, liveName);
                }
                else
                {
                    for (ushort p = 1; p <= tpl.CountyCount; p++)
                        if (tpl.ProvinceToDivision(p, EarthDivisionLevel.Area, false) == pOrA)
                            ProcessOwnedProvince(p, tpl.GetDivisionName(EarthDivisionLevel.Province, p));
                }
            }

            priorityEntries.Sort((a, b) =>
            {
                int foc = b.focused.CompareTo(a.focused);
                if (foc != 0) return foc;
                int tier = a.tierRank.CompareTo(b.tierRank);
                if (tier != 0) return tier;
                return b.entry.AreaTiles.CompareTo(a.entry.AreaTiles);
            });
            for (int i = 0; i < priorityEntries.Count; i++)
                plan.CountryLabels.Add(priorityEntries[i].entry);
            plan.CityLabels.Sort((a, b) => b.AreaTiles.CompareTo(a.AreaTiles));
            return plan;

            void ProcessOwnedProvince(ushort provId, string liveProvName)
            {
                if (!tpl.GetProvinceLocations(provId, out int start, out int count, out ushort[] list) || count <= 0)
                    return;
                ushort sampleLoc = list[start];
                if (!tpl.ResolveVisibleDivision(sampleLoc, baseLevel, drillStack,
                        out var visLevel, out ushort visId, out bool isFocused, out bool isImpass) || isImpass)
                    return;

                if (visLevel == EarthDivisionLevel.Location)
                {
                    for (int i = 0; i < count; i++)
                    {
                        ushort lid = list[start + i];
                        if (!emittedLocs.Add(lid)) continue;
                        string locName = tpl.GetLocationName(lid);
                        if (string.IsNullOrWhiteSpace(locName)) continue;
                        var anchor = tpl.GetDivisionAnchor(EarthDivisionLevel.Location, lid);
                        if (!anchor.Valid) continue;
                        priorityEntries.Add((0, isFocused, MakeAnchorEntry(locName, anchor, tpl, map.Width, map.Height, EarthDivisionLevel.Location, isFocused)));
                    }
                }
                else if (visLevel == EarthDivisionLevel.Province)
                {
                    if (!emittedProvs.Add(provId)) return;
                    string pName = !string.IsNullOrWhiteSpace(liveProvName) ? liveProvName : tpl.GetDivisionName(EarthDivisionLevel.Province, provId);
                    if (!string.IsNullOrWhiteSpace(pName))
                    {
                        var anchor = tpl.GetDivisionAnchor(EarthDivisionLevel.Province, provId);
                        if (anchor.Valid)
                            priorityEntries.Add((1, isFocused, MakeAnchorEntry(pName, anchor, tpl, map.Width, map.Height, EarthDivisionLevel.Province, isFocused)));
                    }
                    // Keep zoom-in nested Location labels working inside peeled Provinces too!
                    EmitLocationsForProvince(provId, emittedSubLocs, plan.CityLabels, focused: isFocused);
                }
                else
                {
                    int key = ((int)visLevel << 16) | visId;
                    if (!emittedMacros.Add(key)) return;
                    string mName = tpl.GetDivisionName(visLevel, visId);
                    if (string.IsNullOrWhiteSpace(mName)) return;
                    var anchor = tpl.GetDivisionAnchor(visLevel, visId);
                    if (!anchor.Valid) return;
                    priorityEntries.Add(((int)visLevel, isFocused, MakeAnchorEntry(mName, anchor, tpl, map.Width, map.Height, visLevel, isFocused)));
                }
            }

            void EmitLocationsForProvince(ushort provId, HashSet<ushort> seen, List<AW3MapLabelEntry> dst, bool focused)
            {
                if (!tpl.GetProvinceLocations(provId, out int start, out int count, out ushort[] list)) return;
                for (int i = 0; i < count; i++)
                {
                    ushort lid = list[start + i];
                    if (!seen.Add(lid)) continue;
                    string locName = tpl.GetLocationName(lid);
                    if (string.IsNullOrWhiteSpace(locName)) continue;
                    var anchor = tpl.GetDivisionAnchor(EarthDivisionLevel.Location, lid);
                    if (!anchor.Valid) continue;
                    dst.Add(MakeAnchorEntry(locName, anchor, tpl, map.Width, map.Height, EarthDivisionLevel.Location, focused));
                }
            }
        }

        static string DefaultProvinceNameForCulture(
            EmpireWorld world, int provinceId, string cultureFamily, long cultureKey, long realmKey)
        {
            int anchor = ProvinceAnchorTile(world, provinceId);
            if (anchor < 0) return "";

            string family = !string.IsNullOrWhiteSpace(cultureFamily)
                ? cultureFamily
                : CultureGeography.FamilyForSite(world, anchor);
            if (TryGetEarthCk3ProvinceName(world, provinceId, family, out string ck3Name))
                return ck3Name;
            int salt = CultureSalt(family, cultureKey, realmKey);
            int subject = unchecked(provinceId * 131 + anchor ^ salt);
            string generated = Names.Place(world, subject, family);
            return string.IsNullOrWhiteSpace(generated) ? "省 #" + provinceId : generated;
        }

        static string DefaultProvinceNameForRealm(EmpireWorld world, int provinceId, Realm realm)
        {
            string realmFamily = RealmCultureFamily(realm);
            // On the pre-made Earth map, authentic CK3 historical county/duchy names (and CK3 cultural_names)
            // take precedence over procedurally generated city names.
            if (TryGetEarthCk3ProvinceName(world, provinceId, realmFamily, out string ck3Name))
                return ck3Name;

            // If this realm owns the province and holds a same-culture capital seat here, keep that capital's name.
            var tiles = world.Map.NaturalProvinces.TilesOf(provinceId);
            City seatCity = null;
            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i];
                int cid = (uint)tile < (uint)world.TileCity.Length ? world.TileCity[tile] : -1;
                if (cid >= 0 && cid < world.Cities.Count)
                {
                    var city = world.Cities[cid];
                    if (city?.Alive == true && city.Realm == realm && city.Tile == tile &&
                        (seatCity == null || city.Id < seatCity.Id))
                        seatCity = city;
                }
            }
            if (seatCity != null && !string.IsNullOrWhiteSpace(seatCity.Name))
            {
                string seatFamily = seatCity.Culture?.Family;
                bool sameCulture = string.IsNullOrEmpty(seatFamily) || string.IsNullOrEmpty(realmFamily) ||
                                   string.Equals(seatFamily, realmFamily, StringComparison.OrdinalIgnoreCase);
                if (sameCulture) return seatCity.Name;
            }
            long cKey = realm.Culture?.Key ?? 0L;
            return DefaultProvinceNameForCulture(world, provinceId, realmFamily, cKey, realm.Key);
        }

        /// <summary>
        /// Resolves the deterministic name of <paramref name="provinceId"/> in the language/naming rules
        /// of a specific culture family (and optional culture/realm identity), honoring any player-set
        /// custom name stored specifically for that culture.
        /// Different cultures/realms produce distinct, stable names for the exact same province.
        /// </summary>
        public static string ProvinceNameForCulture(
            EmpireWorld world, int provinceId, string cultureFamily, long cultureKey = 0L, long realmKey = 0L)
        {
            if (world?.Map?.NaturalProvinces == null || provinceId <= 0) return "";
            int anchor = ProvinceAnchorTile(world, provinceId);
            if (anchor < 0) return "";

            string cultureScope = CultureScopeForLookup(world, provinceId, cultureFamily, cultureKey, realmKey);
            if (world.TryGetCustomProvinceName(provinceId, cultureScope, out string customName))
                return customName;

            return DefaultProvinceNameForCulture(world, provinceId, cultureFamily, cultureKey, realmKey);
        }

        public static string ProvinceNameForCulture(EmpireWorld world, int provinceId, Culture culture) =>
            ProvinceNameForCulture(world, provinceId, culture?.Family, culture?.Key ?? 0L, 0L);

        public static string ProvinceNameForRealm(EmpireWorld world, int provinceId, Realm realm)
        {
            if (world?.Map?.NaturalProvinces == null || provinceId <= 0) return "";
            if (realm == null || !realm.Alive) return ProvinceName(world, provinceId);
            var capital=DistrictTitles.Owner(world,provinceId);
            if (capital?.Realm==realm && !string.IsNullOrWhiteSpace(capital.Name)) return capital.Name;

            string cultureScope = CultureScopeForRealm(world, realm, provinceId);
            if (world.TryGetCustomProvinceName(provinceId, cultureScope, out string customName))
                return customName;

            return DefaultProvinceNameForRealm(world, provinceId, realm);
        }

        public static string ProvinceName(EmpireWorld world, int provinceId, Realm viewerRealm = null)
        {
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || provinceId <= 0) return "";

            ResolveProvinceOwnership(world, provinceId, out var ownerRealm, out var seatCity);

            // Unclaimed provinces (无主的地块) have no name on the map or inspector.
            if (ownerRealm == null || !ownerRealm.Alive)
                return seatCity != null && !string.IsNullOrWhiteSpace(seatCity.Name) ? seatCity.Name : "";

            if (viewerRealm != null && viewerRealm.Alive)
                return ProvinceNameForRealm(world, provinceId, viewerRealm);
            return ProvinceNameForRealm(world, provinceId, ownerRealm);
        }

        static int ComputeCultureStamp(EmpireWorld world)
        {
            if (world == null) return 0;
            unchecked
            {
                int stamp = world.LiveRealms.Count * 7919;
                for (int i = 0; i < world.LiveRealms.Count; i++)
                {
                    var r = world.LiveRealms[i];
                    if (r == null) continue;
                    stamp = stamp * 31 + r.Id;
                    if (r.Culture != null)
                        stamp = stamp * 31 + (int)r.Culture.Key + StableStringHash(r.Culture.Family);
                }
                return stamp;
            }
        }

        public static Layout Capture(EmpireWorld world, Layout previous = null, Realm viewerRealm = null) =>
            new Layout(world, previous, viewerRealm);

        public sealed class Layout
        {
            sealed class ProvinceArea
            {
                public readonly int Id;
                public readonly string Name;
                public readonly List<AW3TileCoord> Tiles;
                public List<AW3MapLabelEntry> Names;

                public ProvinceArea(int id, string name, List<AW3TileCoord> tiles)
                {
                    Id = id;
                    Name = name;
                    Tiles = tiles;
                }
            }

            readonly Dictionary<int, ProvinceArea> areas = new();
            readonly List<int> earthParts = new();
            readonly EmpireWorld world;
            readonly int width;
            readonly int provinceRevision;
            readonly int territoryRevision;
            readonly int provinceNameRevision;
            readonly int wildernessVersion;
            readonly int cultureStamp;
            readonly long viewerRealmKey;
            readonly int reusedAreas;

            public AW3MapLabelPlan ReusedLabels { get; }
            public bool FullyReused => reusedAreas == areas.Count;
            public bool Matches(EmpireWorld candidate, Realm viewerRealm = null) =>
                candidate != null && candidate == world &&
                candidate.Map?.NaturalProvinces?.Revision == provinceRevision &&
                candidate.TerritoryRevision == territoryRevision &&
                candidate.ProvinceNameRevision == provinceNameRevision &&
                WildernessSystem.Version == wildernessVersion &&
                ComputeCultureStamp(candidate) == cultureStamp &&
                (viewerRealm?.Alive == true ? viewerRealm.Key : -1L) == viewerRealmKey;

            internal Layout(EmpireWorld world, Layout previous, Realm viewerRealm = null)
            {
                this.world = world;
                width = world?.Width ?? 0;
                var provinces = world?.Map?.NaturalProvinces;
                provinceRevision = provinces?.Revision ?? -1;
                territoryRevision = world?.TerritoryRevision ?? -1;
                provinceNameRevision = world?.ProvinceNameRevision ?? -1;
                wildernessVersion = WildernessSystem.Version;
                cultureStamp = ComputeCultureStamp(world);
                viewerRealmKey = viewerRealm?.Alive == true ? viewerRealm.Key : -1L;
                ReusedLabels = new AW3MapLabelPlan();
                if (provinces == null || width <= 0) return;

                var components=DistrictTitles.Components(world,viewerRealm);
                var byId = new Dictionary<int, List<AW3TileCoord>>();
                for (int tile = 0; tile < world.Map.Count; tile++)
                {
                    int id = provinces.ProvinceAt(tile);
                    if (id <= 0) continue;
                    if (components.TryGetValue(id,out int parent)) id=parent;
                    if (!byId.TryGetValue(id, out var list)) byId.Add(id, list = new List<AW3TileCoord>());
                    list.Add(new AW3TileCoord(tile % width, tile / width));
                }

                bool canReuse = previous?.world == world;
                foreach (var pair in byId)
                {
                    int id = pair.Key;
                    string name = ProvinceName(world, id, viewerRealm);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var area = new ProvinceArea(id, name, pair.Value);
                    areas.Add(id, area);
                    if (canReuse && previous.areas.TryGetValue(id, out var old) && old.Names != null &&
                        old.Tiles.Count == area.Tiles.Count && old.Tiles.SequenceEqual(area.Tiles))
                    {
                        if (old.Name == name)
                        {
                            area.Names = old.Names;
                        }
                        else
                        {
                            // Geometry is identical; clone baseline curves with the updated name synchronously
                            // so player province renames appear immediately on the map with zero flicker.
                            var renamed = new List<AW3MapLabelEntry>(old.Names.Count);
                            for (int i = 0; i < old.Names.Count; i++)
                            {
                                var src = old.Names[i];
                                renamed.Add(new AW3MapLabelEntry
                                {
                                    EntityKey = src.EntityKey,
                                    DisplayName = name,
                                    FormattedName = name,
                                    TileX = src.TileX,
                                    TileY = src.TileY,
                                    TileSize = src.TileSize,
                                    AreaTiles = src.AreaTiles,
                                    Baseline = src.Baseline,
                                    AngleDeg = src.AngleDeg,
                                    IsFocusMember = src.IsFocusMember
                                });
                            }
                            area.Names = renamed;
                        }
                        ReusedLabels.CountryLabels.AddRange(area.Names);
                        reusedAreas++;
                    }
                }
                if (world.Map.Preset == TerrainPreset.Earth)
                {
                    earthParts.AddRange(areas.Keys);
                    foreach(var link in components)
                        if (areas.ContainsKey(link.Value)) earthParts.Add(link.Key);
                    PopulateEarthSubLocations(ReusedLabels);
                }
                Sort(ReusedLabels);
            }

            void PopulateEarthSubLocations(AW3MapLabelPlan target)
            {
                target.CityLabels.Clear();
                var tpl = EarthProvinceTemplate.TryGetDefault();
                if (tpl == null || !tpl.HasLocations || world?.Map == null) return;
                bool useDuchies = tpl.UseDuchiesForWidth(world.Width);
                var seen = new HashSet<ushort>();
                foreach (int part in earthParts)
                {
                    if (!TryGetEarthProvinceTemplateId(world, part, out ushort tplId, out bool impass) || impass)
                        continue;
                    if (!useDuchies)
                    {
                        EmitForProv(tplId);
                    }
                    else
                    {
                        for (ushort p = 1; p <= tpl.CountyCount; p++)
                            if (tpl.ProvinceToDivision(p, EarthDivisionLevel.Area, false) == tplId)
                                EmitForProv(p);
                    }
                }
                target.CityLabels.Sort((a, b) => b.AreaTiles.CompareTo(a.AreaTiles));

                void EmitForProv(ushort provId)
                {
                    if (!tpl.GetProvinceLocations(provId, out int start, out int count, out ushort[] list)) return;
                    for (int i = 0; i < count; i++)
                    {
                        ushort lid = list[start + i];
                        if (!seen.Add(lid)) continue;
                        string locName = tpl.GetLocationName(lid);
                        if (string.IsNullOrWhiteSpace(locName)) continue;
                        var anchor = tpl.GetDivisionAnchor(EarthDivisionLevel.Location, lid);
                        if (!anchor.Valid) continue;
                        target.CityLabels.Add(MakeAnchorEntry(locName, anchor, tpl, world.Width, world.Height, EarthDivisionLevel.Location));
                    }
                }
            }

            public AW3MapLabelPlan Fit(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (FullyReused) return ReusedLabels;
                var plan = new AW3MapLabelPlan();
                foreach (var area in areas.Values)
                {
                    token.ThrowIfCancellationRequested();
                    if (area.Names == null)
                    {
                        area.Names = new List<AW3MapLabelEntry>();
                        foreach (var curve in ParchmentNameCurve.FitProvince(area.Tiles, width, token))
                        {
                            var mid = curve.At(.5f, out var tangent);
                            area.Names.Add(new AW3MapLabelEntry
                            {
                                EntityKey = -1L,
                                DisplayName = area.Name,
                                FormattedName = area.Name,
                                TileX = (mid.X % width + width) % width,
                                TileY = mid.Y,
                                TileSize = curve.Height,
                                AreaTiles = curve.Area,
                                Baseline = curve,
                                AngleDeg = (float)(Math.Atan2(tangent.Y, tangent.X) * 180 / Math.PI),
                                IsFocusMember = true
                            });
                        }
                    }
                    plan.CountryLabels.AddRange(area.Names);
                }
                if (world.Map.Preset == TerrainPreset.Earth)
                    PopulateEarthSubLocations(plan);
                Sort(plan);
                return plan;
            }

            static void Sort(AW3MapLabelPlan plan) => plan.CountryLabels.Sort((a, b) =>
            {
                int size = b.AreaTiles.CompareTo(a.AreaTiles);
                if (size != 0) return size;
                int y = a.TileY.CompareTo(b.TileY);
                return y != 0 ? y : a.TileX.CompareTo(b.TileX);
            });
        }
    }
}
