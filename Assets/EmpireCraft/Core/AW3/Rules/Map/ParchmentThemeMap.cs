using System;
using System.Collections.Generic;
using System.Globalization;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum ParchmentTheme { Terrain, Political, Religion, Culture, Development, Population, Government, NaturalProvinces }

    // A city holding supplies the observation for its land, including detached islands. The renderer,
    // legend and inspector all use this index. TileCity is already the world's ownership grid.
    public sealed partial class ParchmentThemeMap
    {
        public sealed class Category
        {
            public readonly long Key;
            public readonly string Name;
            public readonly uint Color;
            public int Ink { get; internal set; }
            internal readonly Entity Source;
            readonly string fallbackName, localeKey;
            readonly uint fallbackColor;

            internal Category(long key, Entity source, string fallbackName, uint fallbackColor, string localeKey = null)
            {
                Key = key;
                Source = source;
                this.fallbackName = fallbackName;
                this.fallbackColor = fallbackColor;
                this.localeKey = localeKey;
                Name = CurrentName();
                Color = CurrentColor();
            }

            string CurrentName()
            {
                if (Source is Religion faith && !string.IsNullOrWhiteSpace(faith.Name)) return faith.Name;
                if (Source is Culture culture)
                {
                    string name = string.IsNullOrWhiteSpace(culture.Name) ? culture.Family : culture.Name;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        if (OnomasticsRule.ALL_CULTURE_TRANSLATE.ContainsKey(name)) return name.GetCultureTranslate();
                        return name == culture.Family ? LM.Get(name) : name;
                    }
                }
                if (localeKey != null && LM.Has(localeKey)) return LM.Get(localeKey);
                return localeKey != null && LM.Has(fallbackName) ? LM.Get(fallbackName) : fallbackName;
            }

            uint CurrentColor() => Source is Culture culture && !string.IsNullOrEmpty(culture.Family) &&
                OnomasticsRule.ALL_CULTURE_COLOR.TryGetValue(culture.Family, out var tint) ? tint.Rgb : fallbackColor;

            internal bool AppearanceChanged() => CurrentName() != Name || CurrentColor() != Color;
        }

        public sealed class District
        {
            public readonly City City;
            public readonly Category Category;
            public long? Value { get; private set; }
            readonly string unit;
            string formattedValue;

            internal District(City city, Category category, long? value, string unit)
            {
                City = city;
                Category = category;
                Value = value;
                this.unit = unit;
            }

            public string ValueText => Value.HasValue
                ? formattedValue ??= Value.Value.ToString("N0", CultureInfo.InvariantCulture) + unit
                : Category.Name;

            internal void UpdateValue(long? value)
            {
                Value = value;
                formattedValue = null;
            }
        }

        static readonly (long lower, string name, uint color)[] ConstructionBands =
        {
            (0, "0 座", 0xE7DAC1), (1, "1–4 座", 0xDDC396), (5, "5–9 座", 0xCAA575),
            (10, "10–24 座", 0xB78458), (25, "25–49 座", 0x9B6548), (50, "50 座及以上", 0x794632)
        };
        static readonly (long lower, string name, uint color)[] PopulationBands =
        {
            (0, "0 人", 0xE2DBC5), (1, "1–499 人", 0xCFD2AD), (500, "500–1,999 人", 0xB1C399),
            (2000, "2,000–9,999 人", 0x85AC88), (10000, "10,000–49,999 人", 0x588C74), (50000, "50,000 人及以上", 0x326C60)
        };

        // Realm regime ids are stored as 32-bit values. The Eight Banners use a separate saved flag.
        const long BannerRegime = (long)int.MaxValue + 1;
        static readonly HashSet<RegimeType> BuiltInRegimes = new((RegimeType[])Enum.GetValues(typeof(RegimeType)));

        public readonly EmpireWorld World;
        public readonly ParchmentTheme Theme;
        public IReadOnlyList<Category> Legend { get; }
        public IReadOnlyList<District> Districts { get; }
        readonly District[] districts;
        readonly (long lower, string name, uint color)[] bands;
        readonly Func<int, int?> completedLots;
        readonly int territoryRevision, terrainRevision;
        public int ValueVersion { get; private set; }

        // The settlement simulation owns the completed building lots. A provider reads its live
        // records by city id. Null means no settlement survey, while a founded, unbuilt site has zero.
        public ParchmentThemeMap(EmpireWorld world, ParchmentTheme theme, Func<int, int?> completedLots = null)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Theme = theme;
            this.completedLots = completedLots;
            territoryRevision = world.TerritoryRevision;
            terrainRevision = world.Map.EffectiveTerrainRevision;
            bands = theme == ParchmentTheme.Development ? ConstructionBands : theme == ParchmentTheme.Population ? PopulationBands : null;
            districts = new District[HasOverlay ? world.Cities.Count : 0];
            Districts = Array.AsReadOnly(districts);
            var categories = new Dictionary<long, Category>();
            if (bands != null)
                foreach (var band in bands)
                    categories.Add(band.lower, new Category(band.lower, null, band.name, band.color));

            string unit = theme == ParchmentTheme.Population ? " 人" : " 座";
            for (int i = 0; i < districts.Length; i++)
            {
                var city = world.Cities[i];
                var sample = Read(city);
                if (!sample.HasData) continue;
                if (!categories.TryGetValue(sample.Key, out var category))
                    categories.Add(sample.Key, category = Describe(sample));
                districts[city.Id] = new District(city, category, sample.Value, unit);
            }
            var legend = new List<Category>(categories.Values);
            legend.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < legend.Count; i++) legend[i].Ink = i + 1;
            Legend = legend.AsReadOnly();
        }

        bool HasOverlay => Theme != ParchmentTheme.Terrain && Theme != ParchmentTheme.Political && Theme != ParchmentTheme.NaturalProvinces;

        public District ForCity(int id) => (uint)id < districts.Length ? districts[id] : null;

        // Mirror the four bilinear category votes in FlatParchmentThemes.cginc. Inside the
        // winning category, use the city with the largest contribution for its exact census.
        public int PickCity(int sw, int se, int nw, int ne, float x, float y,
            FlatRiverCurves curves = null, float cellX = 0, float cellY = 0, int tileX = 0, int tileY = 0)
        {
            if (!(x >= 0 && x <= 1 && y >= 0 && y <= 1)) return -1;
            ReadOnlySpan<int> cities = stackalloc int[] { sw, se, nw, ne };
            Span<float> weights = stackalloc float[] { (1-x)*(1-y), x*(1-y), (1-x)*y, x*y };
            Span<int> inks = stackalloc int[4];
            for (int i = 0; i < inks.Length; i++) inks[i] = ForCity(cities[i])?.Category.Ink ?? 0;
            if (curves != null && (inks[0] != inks[1] || inks[0] != inks[2] || inks[0] != inks[3]))
                ApplyRiverBoundaryCut(curves, cellX, cellY, tileX, tileY, weights);
            int group = WinningArea(inks, weights);
            int held = -1;
            for (int i = 0; i < inks.Length; i++)
                if (inks[i] == group && (held < 0 || weights[i] > weights[held])) held = i;
            return cities[held];
        }

        public static int PickNaturalProvince(int sw, int se, int nw, int ne, float x, float y,
            FlatRiverCurves curves = null, float cellX = 0, float cellY = 0, int tileX = 0, int tileY = 0)
        {
            ReadOnlySpan<int> ids = stackalloc int[] { sw, se, nw, ne };
            Span<float> weights = stackalloc float[] { (1-x)*(1-y), x*(1-y), (1-x)*y, x*y };
            if (curves != null && (ids[0] != ids[1] || ids[0] != ids[2] || ids[0] != ids[3]))
                ApplyRiverBoundaryCut(curves, cellX, cellY, tileX, tileY, weights);
            return WinningArea(ids, weights);
        }

        static void ApplyRiverBoundaryCut(FlatRiverCurves curves, float cellX, float cellY, int tileX, int tileY, Span<float> weights)
        {
            if (!curves.SampleBoundaryCut(cellX, cellY, out float nx, out float ny, out float signedBank, out float clipWeight))
                return;
            float cosLat = Math.Max(.08f, (float)Math.Cos((cellY / curves.Height - .5) * Math.PI));
            float bankSide = signedBank >= 0 ? 1f : 0f;
            float bx = tileX + .5f - cellX, by = tileY + .5f - cellY;
            for (int k = 0; k < 4; k++)
            {
                float dx = bx + (k == 1 || k == 3 ? 1f : 0f);
                float dy = by + (k >= 2 ? 1f : 0f);
                float tileSigned = signedBank + dx * cosLat * nx + dy * ny;
                float t = FMath.Clamp((tileSigned - .003f + .05f) / .10f, 0f, 1f);
                float tilePlus = t * t * (3f - 2f * t);
                float match = bankSide > .5f ? tilePlus : 1f - tilePlus;
                weights[k] *= 1f + clipWeight * (Math.Max(1e-5f, match) - 1f);
            }
        }

        static int WinningArea(ReadOnlySpan<int> inks, ReadOnlySpan<float> weights)
        {
            float best = -1;
            int group = 0;
            for (int i = 0; i < inks.Length; i++)
            {
                float vote = 0;
                for (int j = 0; j < inks.Length; j++)
                    if (inks[j] == inks[i]) vote += weights[j];
                if (vote > best) { group = inks[i]; best = vote; }
            }
            return group;
        }

        public District ForTile(int tile) => (uint)tile < World.TileCity.Length && !FlatTerrainAnalysis.AreaWater(World.Map.Water[tile])
            ? ForCity(World.TileCity[tile]) : null;

        readonly struct Sample
        {
            public readonly bool HasData;
            public readonly long Key;
            public readonly long? Value;
            public readonly Entity Source;

            public Sample(long key, long? value = null, Entity source = null)
            { HasData = true; Key = key; Value = value; Source = source; }
        }

        Sample Read(City city)
        {
            if (city?.Alive != true || city.Realm?.Alive != true) return default;
            switch (Theme)
            {
                case ParchmentTheme.Religion:
                    var faith = city.Religion;
                    return faith?.Alive == true && World.Religions.Get(faith.Key) == faith ? new Sample(faith.Key, source: faith) : default;
                case ParchmentTheme.Culture:
                    var culture = city.Culture;
                    return culture?.Alive == true && World.Cultures.Get(culture.Key) == culture ? new Sample(culture.Key, source: culture) : default;
                case ParchmentTheme.Government:
                    return ReadGovernment(city.Realm);
                case ParchmentTheme.Development:
                    int? completed = completedLots?.Invoke(city.Id);
                    return completed >= 0 ? Measure(completed.Value) : default;
                case ParchmentTheme.Population:
                    double people = city.Population;
                    if (people < 0 || double.IsNaN(people) || double.IsInfinity(people)) return default;
                    return Measure(people >= long.MaxValue ? long.MaxValue : (long)people);
                default:
                    return default;
            }
        }

        Sample ReadGovernment(Realm realm)
        {
            var record = ExtensionManager<Realm, KingdomExtension.KingdomExtraData>.GetOrCreate(realm, true);
            if (record == null) return default;
            if (record.banner_regime && (World.Empires.Get(record.EmpireID)?.CoreKingdom ?? realm) == realm)
                return new Sample(BannerRegime);
            // A loaded variant's live object carries its base behavior; its own identity is saved separately.
            var type = record.regimeType;
            if (RegimeVariants.IsVariant(type)) return new Sample((long)type);
            if (record.regime != null) type = record.regime.type;
            // LvLing is also the CLR default on an unrelated, newly allocated extra record.
            else if (type == default && !record.regime_manually_selected && record.saved_regime_options == null &&
                record.saved_factions == null) return default;
            return BuiltInRegimes.Contains(type) ? new Sample((long)type) : default;
        }

        Sample Measure(long value)
        {
            int i = bands.Length - 1;
            while (value < bands[i].lower) i--;
            return new Sample(bands[i].lower, value);
        }

        Category Describe(Sample sample)
        {
            long key = sample.Key;
            if (sample.Source is Religion)
                return new Category(key, sample.Source, "未命名宗教 #" + key, Palette.Realms.ColorFor(key).Main.Rgb);
            if (sample.Source is Culture)
                return new Category(key, sample.Source, "未命名文化 #" + key, Palette.Titles.ColorFor(key).Main.Rgb);
            string name = key == BannerRegime ? "八旗多元制" : RegimeVariants.NameOf((RegimeType)key);
            string localeKey = key == BannerRegime ? "regime_type_Banner" : "regime_type_" + name;
            return new Category(key, null, name, Palette.Titles.ColorFor(key ^ 0x26BFu).Main.Rgb, localeKey);
        }

        public bool RecordsChanged() => CheckRecords(false);

        // Poll only the active page's records. Within a band, keep the painting and update the
        // inspector's exact count. A changed category, tint, or holding requires a fresh index.
        public bool RefreshValues() => CheckRecords(true);

        bool CheckRecords(bool updateValues)
        {
            if (!HasOverlay) return false;
            if (World.Cities.Count != districts.Length || territoryRevision != World.TerritoryRevision ||
                terrainRevision != World.Map.EffectiveTerrainRevision) return true;
            for (int i = 0; i < districts.Length; i++)
            {
                var city = World.Cities[i];
                var next = Read(city);
                var previous = districts[i];
                if (!next.HasData)
                {
                    if (previous != null) return true;
                    continue;
                }
                if (previous == null || previous.City != city || previous.Category.Key != next.Key ||
                    previous.Category.Source != next.Source) return true;
                if (previous.Value == next.Value) continue;
                if (!updateValues) return true;
                previous.UpdateValue(next.Value);
                labels = null; // The same color band can now have a different printed count.
                ValueVersion++;
            }
            if (bands == null)
                for (int i = 0; i < Legend.Count; i++)
                    if (Legend[i].AppearanceChanged()) return true;
            return false;
        }
    }
}
