using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace EmpireCraft.Core
{
    public enum ParchmentLevel { Domains, Realms, Cities, EmpireTitles, KingdomTitles }

    // A read-only view of one political level. The renderer and picker share the same regions.
    public sealed class ParchmentPoliticalMap
    {
        public sealed class Region
        {
            public readonly int Ink;
            public readonly object Entity;
            public readonly string Name;
            public readonly uint Color;
            internal Region(int ink, object entity, string name, uint color)
            { Ink = ink; Entity = entity; Name = name; Color = color; }
        }

        public readonly EmpireWorld World;
        public readonly ParchmentLevel Level;
        public readonly AW3VassalHierarchyIndex Hierarchy;
        readonly Dictionary<long, long> parents, currentParents = new();
        readonly Dictionary<object, Region> regions = new();
        readonly Dictionary<KingdomTitle, EmpireCore> lawfulCores = new();
        readonly Dictionary<int, Realm> occupiers = new(), currentOccupiers = new();
        readonly Region[] realms, districts;
        readonly int[] domainDivisions, legalDivisions;
        readonly KingdomTitle[] titles;
        AW3MapLabelPlan labels;

        public ParchmentPoliticalMap(EmpireWorld world, ParchmentLevel level, long focus = -1)
        {
            World = world; Level = level;
            realms = new Region[world.Realms.Count];
            districts = new Region[world.Cities.Count];
            ReadOccupiers(occupiers);
            if (level == ParchmentLevel.Domains)
            {
                parents = AW3VassalMapResolver.BuildSuzerainMap(world);
                Hierarchy = AW3VassalHierarchyIndex.Build(parents, focus);
                domainDivisions = new int[realms.Length];
            }
            if (level == ParchmentLevel.Domains || level == ParchmentLevel.Realms)
                foreach (var realm in world.LiveRealms)
                {
                    if (realm == null || !realm.Alive) continue;
                    var rep = Hierarchy == null ? realm : world.RealmByKey(Hierarchy.ResolveRepresentative(realm.Key));
                    if (rep == null) continue;
                    realms[realm.Id] = Find(rep) ?? Register(rep, rep.Name, RealmColor(rep));
                    if (domainDivisions != null)
                    {
                        // The live, cycle-checked representative is either this realm or its ancestor.
                        long branch = realm.Key;
                        while (branch != rep.Key && ParentOf(branch) >= 0 && ParentOf(branch) != rep.Key)
                            branch = ParentOf(branch);
                        domainDivisions[realm.Id] = (int)branch + 1;
                    }
                }
            if (level == ParchmentLevel.EmpireTitles || level == ParchmentLevel.KingdomTitles)
                titles = new KingdomTitle[districts.Length];
            Dictionary<KingdomTitle, int> titleInks = null;
            if (level == ParchmentLevel.EmpireTitles)
            {
                titleInks = new Dictionary<KingdomTitle, int>();
                legalDivisions = new int[districts.Length];
            }
            foreach (var city in world.Cities)
            {
                if (city == null || !city.Alive) continue;
                Region region;
                if (titles != null)
                {
                    var title = titles[city.Id] = PrimaryTitle(city);
                    if (title == null) continue;
                    if (level == ParchmentLevel.EmpireTitles)
                    {
                        if (!lawfulCores.TryGetValue(title, out var core))
                            lawfulCores[title] = core = EmpireCoreManager.LawfulCoreOf(title);
                        if (core == null) continue;
                        region = Find(core) ?? Register(core, core.name, Palette.Realms.ColorFor(core.id).Main.Rgb);
                        if (!titleInks.TryGetValue(title, out int ink)) titleInks.Add(title, ink = titleInks.Count + 1);
                        legalDivisions[city.Id] = ink;
                    }
                    else region = Find(title) ?? Register(title, title.data.name, Palette.Titles.ColorFor(title.Key).Main.Rgb);
                }
                else if (level == ParchmentLevel.Cities)
                {
                    uint local = Palette.Titles.ColorFor(city.Key).Main.Rgb;
                    region = Register(city, city.Name, Mix(city.Realm?.Color ?? local, local));
                }
                else region = ForRealm(city.Realm);
                districts[city.Id] = region;
            }
        }

        public static KingdomTitle PrimaryTitle(City city)
        {
            long key = city?.GetOrCreate(true)?.title_id ?? -1L;
            var title = key < 0 ? null : city.World?.Titles.Get(key);
            return title?.data != null && !title.IsGone() ? title : null;
        }

        Region Register(object entity, string name, uint color)
        {
            if (!regions.TryGetValue(entity, out var r))
                regions.Add(entity, r = new Region(regions.Count + 1, entity,
                    string.IsNullOrWhiteSpace(name) ? "未命名" : name, color));
            return r;
        }

        // Keep the owner's hue visible while distinguishing adjoining cities of the same realm.
        static uint Mix(uint a, uint b) =>
            ((((a & 0xff00ff) + (b & 0xff00ff)) >> 1) & 0xff00ff) |
            ((((a & 0x00ff00) + (b & 0x00ff00)) >> 1) & 0x00ff00);

        Region Find(object entity) => entity != null && regions.TryGetValue(entity, out var region) ? region : null;
        public Region ForCity(int id) => (uint)id < districts.Length ? districts[id] : null;
        public Region ForRealm(Realm realm) => realm != null && (uint)realm.Id < realms.Length ? realms[realm.Id] : null;
        public long ParentOf(long id) => parents != null && parents.TryGetValue(id, out long parent) ? parent : -1;
        public Realm Occupier(int tile) => occupiers.TryGetValue(tile, out var realm) ? realm : null;
        public Region ForCityTile(int tile, int cityId) =>
            (Level == ParchmentLevel.Domains || Level == ParchmentLevel.Realms) && Occupier(tile) is Realm realm
                ? ForRealm(realm) : ForCity(cityId);
        public int Subdivision(int tile, City city, Realm wilderness = null)
        {
            if (domainDivisions != null)
            {
                var holder = Occupier(tile) ?? city?.Realm ?? wilderness;
                return holder == null ? 0 : domainDivisions[holder.Id];
            }
            if (city == null || Level == ParchmentLevel.Cities) return 0;
            return legalDivisions == null ? city.Id + 1 : legalDivisions[city.Id];
        }

        uint RealmColor(Realm realm)
        {
            if (Hierarchy == null || Hierarchy.IsRoot || realm.Key == Hierarchy.FocusRealmId) return realm.Color;
            var record = ExtensionManager<Realm, KingdomExtension.KingdomExtraData>.GetOrCreate(realm, true);
            if (record?.feudal_independent_color_id >= 0) return (uint)record.feudal_independent_color_id;
            return Mix(realm.Color, Palette.Titles.ColorFor(realm.Key).Main.Rgb);
        }

        void ReadOccupiers(Dictionary<int, Realm> result)
        {
            result.Clear();
            foreach (var city in World.Cities)
            {
                var data = city?.GetOrCreate(true);
                if (data == null || !city.Alive) continue;
                // Same precedence as GetTileZoneOccupier, including saves predating the reverse index.
                if (data.OccupiedZoneOwners?.Count > 0)
                {
                    foreach (var entry in data.OccupiedZoneOwners)
                        Put(entry.Key, World.RealmByKey(entry.Value));
                }
                else if (data.OccupiedStatus != null)
                    foreach (var group in data.OccupiedStatus)
                    {
                        if (group.Value == null) continue;
                        var holder = World.RealmByKey(group.Key);
                        foreach (int tile in group.Value)
                            if (!result.ContainsKey(tile)) Put(tile, holder);
                    }

                void Put(int tile, Realm holder)
                {
                    if (holder != null && holder != city.Realm && (uint)tile < World.TileCity.Length && World.TileCity[tile] == city.Id)
                        result[tile] = holder;
                }
            }
        }

        // Title and fealty edits can happen while the simulation is paused. Check only administrative
        // records, never the tile grid. The caller also observes the world's territory revision.
        public bool RecordsChanged()
        {
            if (World.Cities.Count != districts.Length || World.Realms.Count != realms.Length) return true;
            ReadOccupiers(currentOccupiers);
            if (occupiers.Count != currentOccupiers.Count) return true;
            foreach (var pair in currentOccupiers)
                if (Occupier(pair.Key) != pair.Value) return true;
            if (parents != null)
            {
                AW3VassalMapResolver.ReadSuzerains(World, currentParents);
                if (parents.Count != currentParents.Count) return true;
                foreach (var pair in currentParents)
                    if (!parents.TryGetValue(pair.Key, out long parent) || parent != pair.Value) return true;
            }
            if (titles != null)
            {
                foreach (var city in World.Cities)
                    if (city != null && city.Alive && PrimaryTitle(city) != titles[city.Id]) return true;
                foreach (var pair in lawfulCores)
                    if (EmpireCoreManager.LawfulCoreOf(pair.Key) != pair.Value) return true;
            }
            foreach (var region in regions.Values)
            {
                string name = region.Entity switch { Realm r => r.Name, City c => c.Name,
                    KingdomTitle t => t.data.name, EmpireCore core => core.name, _ => null };
                if ((!string.IsNullOrWhiteSpace(name) ? name : "未命名") != region.Name ||
                    region.Entity is Realm realm && RealmColor(realm) != region.Color) return true;
            }
            return false;
        }

        public AW3MapLabelPlan Labels() => labels ??= CaptureLabels().Fit(default);

        // Capture the live city and occupation records on the simulation thread. Only a completed
        // layout may be passed back for reuse. Fitting uses the isolated coordinates and names.
        public LabelLayout CaptureLabels(LabelLayout previous = null) => new LabelLayout(this, previous);

        public sealed class LabelLayout
        {
            sealed class Area
            {
                public readonly List<AW3TileCoord> Tiles = new();
                public readonly string Name;
                public readonly long RealmKey;
                public AW3MapLabelEntry Label;

                public Area(Region region)
                {
                    Name = region.Name;
                    RealmKey = (region.Entity as Realm)?.Key ?? -1;
                }
            }

            readonly Dictionary<object, Area> areas = new();
            readonly EmpireWorld world;
            readonly int width;
            public AW3MapLabelPlan ReusedLabels { get; }
            public bool FullyReused => ReusedLabels.CountryLabels.Count == areas.Count;

            internal LabelLayout(ParchmentPoliticalMap index, LabelLayout previous)
            {
                world = index.World;
                width = world.Width;
                ReusedLabels = new AW3MapLabelPlan { Hierarchy = index.Hierarchy };
                foreach (var city in world.Cities)
                {
                    if (city == null || !city.Alive) continue;
                    foreach (int tile in city.Tiles)
                    {
                        var region = index.ForCityTile(tile, city.Id);
                        if (region == null) continue;
                        if (!areas.TryGetValue(region.Entity, out var area))
                            areas.Add(region.Entity, area = new Area(region));
                        area.Tiles.Add(new AW3TileCoord(tile % width, tile / width));
                    }
                }
                if (previous?.world != world) return;
                foreach (var pair in areas)
                {
                    var current = pair.Value;
                    if (previous.areas.TryGetValue(pair.Key, out var old) && old.Label != null &&
                        old.Name == current.Name && old.Tiles.Count == current.Tiles.Count && old.Tiles.SequenceEqual(current.Tiles))
                    {
                        current.Label = old.Label;
                        ReusedLabels.CountryLabels.Add(old.Label);
                    }
                }
                Sort(ReusedLabels);
            }

            public AW3MapLabelPlan Fit(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (FullyReused) return ReusedLabels;
                var plan = new AW3MapLabelPlan { Hierarchy = ReusedLabels.Hierarchy };
                foreach (var area in areas.Values)
                {
                    token.ThrowIfCancellationRequested();
                    if (area.Label == null)
                    {
                        var p = AW3TerritoryLabelGeometry.CalculateLabelPlacement(area.Tiles, area.Name, width, token);
                        area.Label = new AW3MapLabelEntry { EntityKey = area.RealmKey, DisplayName = area.Name,
                            FormattedName = AW3TerritoryLabelGeometry.FormatNameWithGap(area.Name, p.GapLevel),
                            TileX = p.Centroid.X + .5f, TileY = p.Centroid.Y + .5f, TileSize = p.Size,
                            AreaTiles = area.Tiles.Count, AngleDeg = p.Angle, Curvature = p.Curvature, IsFocusMember = true };
                    }
                    plan.CountryLabels.Add(area.Label);
                }
                Sort(plan);
                return plan;
            }

            static void Sort(AW3MapLabelPlan plan) => plan.CountryLabels.Sort((a, b) => b.AreaTiles.CompareTo(a.AreaTiles));
        }
    }
}
