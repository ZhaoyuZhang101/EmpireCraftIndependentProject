using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void ParchmentPolitics()
    {
        ParchmentThemes();
        ParchmentBorders();
        ParchmentStatus();
        var map = FlatGenerator.Generate(256, 128, "Parchment borders", TerrainPreset.Continents, default);
        var world = new EmpireWorld(map, 172);
        world.Activate();
        var sites = Enumerable.Range(0, map.Count).Where(world.Settleable).ToList();
        var realms = new List<Realm>();
        foreach (string name in new[] { "周", "晋", "韩", "燕" })
        {
            int tile = sites.First(i => world.TileCity[i] < 0 && realms.All(r => world.Distance(i, r.Capital.Tile) > 8));
            var ruler = WorldOps.Birth(world, name + "侯", Sex.Male, WorldOps.NewClan(world, name), null, null, null, 32);
            realms.Add(WorldOps.FoundRealmAt(world, name, 0x768953, tile, name + "城", ruler));
        }
        var root = realms[0]; var duke = realms[1]; var count = realms[2]; var other = realms[3];
        duke.GetOrCreate().feudal_overlord_kingdom_id = root.Key;
        count.GetOrCreate().feudal_overlord_kingdom_id = duke.Key;
        var title = world.Titles.NewObject(); title.data.name = "河东";
        duke.Capital.SetTitle(title);
        other.Capital.SetTitle(title);
        var core = new EmpireCore { id = 172, name = "晋地", titlesRecord = new() { (1d, title.Key) } };
        var rival = new EmpireCore { id = 173, name = "争正统", false_core_against_empire_id = 172, titlesRecord = new() { (2d, title.Key) } };
        var oldCores = EmpireCoreManager.EmpireCores;
        EmpireCoreManager.EmpireCores = new() { [core.id] = core, [rival.id] = rival };
        try
        {
            var top = new ParchmentPoliticalMap(world, ParchmentLevel.Domains);
            void Is(bool value, string message) => Check(value, "parchment: " + message);
            Is(top.ForCity(count.Capital.Id).Entity == root && top.ForRealm(other).Entity == other, "top domain and independent realm");
            Is(top.ParentOf(count.Key) == duke.Key && top.ParentOf(duke.Key) == root.Key, "immediate lords");
            Is(top.Subdivision(count.Capital.Tile, count.Capital) == duke.Id + 1 &&
                top.Subdivision(root.Capital.Tile, root.Capital) == root.Id + 1, "nearer zoom exposes direct vassal boundaries inside a top domain");
            var middle = new ParchmentPoliticalMap(world, ParchmentLevel.Domains, root.Key);
            Is(middle.ForRealm(count).Entity == duke && middle.ForRealm(other) == null, "focus groups the next level only");
            var bottom = new ParchmentPoliticalMap(world, ParchmentLevel.Domains, duke.Key);
            Is(bottom.ForRealm(count).Entity == count && bottom.ForRealm(root) == null, "second drill preserves the leaf");
            var held = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
            var cities = new ParchmentPoliticalMap(world, ParchmentLevel.Cities);
            var titles = new ParchmentPoliticalMap(world, ParchmentLevel.KingdomTitles);
            var imperial = new ParchmentPoliticalMap(world, ParchmentLevel.EmpireTitles);
            Is(held.ForCity(other.Capital.Id).Entity == other && cities.ForCity(other.Capital.Id).Entity == other.Capital, "direct rule and city districts");
            Is(titles.ForCity(other.Capital.Id) == titles.ForCity(duke.Capital.Id) && titles.ForCity(other.Capital.Id).Entity == title, "one title crosses two actual borders");
            Is(imperial.ForCity(other.Capital.Id).Entity == core, "lawful imperial core excludes a newer pretender");
            Is(titles.ForCity(count.Capital.Id) == null && cities.ForCity(-1) == null, "unassigned land has no fabricated title or district");
            var titleNames = titles.Labels().CountryLabels;
            var domainsWithNames = top.Labels().CountryLabels.Select(label => label.EntityKey).ToHashSet();
            Is(titleNames.Count > 0 && titleNames.All(label => label.DisplayName == title.data.name) &&
                domainsWithNames.SetEquals(new[] { root.Key, other.Key }), "labels use the same territories as paint and selection");
            Is(titles.Labels().CountryLabels.All(e => e.Baseline != null), "political names retain a geographic baseline for individual glyphs");
            ParchmentCurveChecks();
            ParchmentMetricChecks();
            var oldLand = held.CaptureLabels();
            var original = oldLand.Fit(default);
            var sameLand = new ParchmentPoliticalMap(world, ParchmentLevel.Realms).CaptureLabels(oldLand);
            Is(sameLand.FullyReused && sameLand.ReusedLabels.CountryLabels.SequenceEqual(original.CountryLabels),
                "identical claims keep all fitted labels through a fresh political index");
            Is(!top.RecordsChanged() && !titles.RecordsChanged() && !imperial.RecordsChanged(), "idle map does not require a rebuild");
            int occupiedTile = other.Capital.Tile;
            other.Capital.GetOrCreate().OccupiedStatus[count.Key] = new List<int> { occupiedTile };
            Is(held.RecordsChanged(), "occupation invalidates actual control");
            var occupied = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
            var alteredLand = occupied.CaptureLabels(oldLand);
            Is(!alteredLand.FullyReused && alteredLand.ReusedLabels.CountryLabels.All(e => e.EntityKey != count.Key && e.EntityKey != other.Key),
                "changed control evicts both affected labels immediately");
            var fresh = occupied.Labels().CountryLabels;
            var refitted = alteredLand.Fit(default).CountryLabels;
            Is(fresh.Count == refitted.Count && fresh.Zip(refitted, (a,b) => a.EntityKey == b.EntityKey &&
                a.TileX == b.TileX && a.TileY == b.TileY && a.TileSize == b.TileSize && a.AngleDeg == b.AngleDeg &&
                a.Curvature == b.Curvature && a.AreaTiles == b.AreaTiles && a.FormattedName == b.FormattedName).All(equal => equal),
                "incremental label geometry matches a fresh full fit");
            Is(ReferenceEquals(original.CountryLabels.Single(e => e.EntityKey == root.Key),
                refitted.Single(e => e.EntityKey == root.Key)), "occupation preserves an independent unchanged label");
            Is(occupied.ForCityTile(occupiedTile, other.Capital.Id).Entity == count &&
                titles.ForCityTile(occupiedTile, other.Capital.Id).Entity == title, "occupied tile changes control while keeping its title");
            count.GetOrCreate().feudal_overlord_kingdom_id = -1;
            Is(top.RecordsChanged(), "fealty edit invalidates without a calendar tick");
            other.Capital.GetOrCreate().title_id = -1;
            Is(titles.RecordsChanged(), "title edit invalidates without a tile transfer");
            var newImperial = new ParchmentPoliticalMap(world, ParchmentLevel.EmpireTitles);
            core.titlesRecord.Clear();
            Is(newImperial.RecordsChanged(), "lawful parent change invalidates independently of the city title");
            ParchmentCoastalControl(world, root.Capital);
            Console.WriteLine("PASS parchment: three generations, independent realm, titles across borders, legitimate core, labels, unassigned land and paused edits.");
        }
        finally { EmpireCoreManager.EmpireCores = oldCores; }
    }

    static void ParchmentCoastalControl(EmpireWorld world, City owner)
    {
        // Two authored 8x8 holdings with a one-tile strait between their shores.
        int start = Enumerable.Range(0, world.Map.Count).First(t =>
            t % world.Width + 19 < world.Width && t / world.Width + 10 < world.Height &&
            Enumerable.Range(0, 19 * 10).All(j => world.TileCity[t + j % 19 + j / 19 * world.Width] < 0));
        for (int y = 0; y < 8; y++) for (int x = 0; x < 17; x++)
        {
            int tile = start + x + 1 + (y + 1) * world.Width;
            world.Map.Water[tile] = x == 8 ? WaterKind.ShallowOcean : WaterKind.Land;
            if (x == 8) continue;
            owner.Tiles.Add(tile);
            world.TileCity[tile] = owner.Id;
        }
        var index = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
        var old = index.CaptureLabels();
        var joined = old.Fit(default).CountryLabels.Where(e => e.EntityKey == owner.Realm.Key).ToArray();
        Check(joined.Count(e => e.AreaTiles == 128) == 1, "parchment: the shallow strait joins the holdings without adding water to their area");
        for (int y = 0; y < 8; y++) world.Map.Water[start + 9 + (y + 1) * world.Width] = WaterKind.DeepOcean;
        world.Map.TerrainRevision++;
        Check(index.RecordsChanged(), "parchment: an edited strait invalidates the political snapshot independently of claims");
        var split = new ParchmentPoliticalMap(world, ParchmentLevel.Realms).CaptureLabels(old);
        Check(!split.FullyReused && split.Fit(default).CountryLabels.Count(e => e.EntityKey == owner.Realm.Key && e.AreaTiles == 64) == 2,
            "parchment: deep water separates two fresh inscriptions while all claimed tiles stay the same");
    }

    static void ParchmentMetricChecks()
    {
        const int width = 1440, height = 720;
        foreach (int latitude in new[] { 0, -60, 60, -75, 75, -87, 87 })
        {
            int y0 = height / 2 + latitude * height / 180;
            var land = new HashSet<AW3TileCoord>();
            for (int y = y0 - 8; y <= y0 + 8; y++)
            for (int x = -36; x < 36; x++) land.Add(new AW3TileCoord((x + width) % width, y));
            var curve = ParchmentNameCurve.Fit(land.ToList(), width, default).Single();
            var surface = new ParchmentNameCurve.SurfaceMetric(curve, width, height);
            var frame = surface.At(0);
            double em = Math.Min(surface.Length * .28, surface.Height * .68);
            Check(em > .1, "parchment: usable high-latitude lettering");
            AW3Vec2 At(double x, double y)
            {
                Check(surface.TryOffset(frame, x * em, y * em, out var p), "parchment: fitted spherical glyph within its ribbon");
                Check(land.Contains(new AW3TileCoord(((int)Math.Floor(p.X) % width + width) % width, (int)Math.Floor(p.Y))),
                    "parchment: antimeridian glyph remains on the source land in both hemispheres");
                return p;
            }
            double horizontal = Arc(At(-.4, 0), At(.4, 0)), vertical = Arc(At(0, -.5), At(0, .5));
            Check(Math.Abs(horizontal / vertical - .8) < .0015, "parchment: geographic glyph aspect independent of latitude");
            var left = surface.At(-em * .4).Tile; var right = surface.At(em * .4).Tile;
            Check(Math.Abs(Arc(left, right) / horizontal - 1) < .008, "parchment: inter-glyph advance and glyph axes use the same angular unit");
            Check(!surface.TryOffset(frame, 0, 60, out _), "parchment: a high-latitude or pole-crossing offset cannot leave the inscription ribbon");
        }
        var diagonal = new List<AW3TileCoord>();
        for (int i = 0; i < 44; i++) for (int j = -5; j <= 5; j++)
            diagonal.Add(new AW3TileCoord(i + 15, 642 + i / 2 + j));
        var oblique = new ParchmentNameCurve.SurfaceMetric(ParchmentNameCurve.Fit(diagonal, width, default).Single(), width, height);
        var f = oblique.At(0);
        bool alongFits = oblique.TryOffset(f, .45, 0, out var east);
        bool acrossFits = oblique.TryOffset(f, 0, .45, out var north);
        Check(alongFits && acrossFits,
            "parchment: true tangent and perpendicular fit the oblique high-latitude strip");
        double d = Arc(f.Tile, east);
        Check(Math.Abs(Arc(east, north) / d - Math.Sqrt(2)) < .002,
            "parchment: along-glyph and up-glyph axes stay orthogonal on an oblique high-latitude baseline");
        double Arc(AW3Vec2 a, AW3Vec2 b)
        {
            double rad = Math.PI / height;
            double latitudeA = (a.Y - height * .5) * rad, latitudeB = (b.Y - height * .5) * rad;
            double dLat = Math.Sin((latitudeB - latitudeA) * .5), dLon = Math.Sin((b.X - a.X) * Math.PI / width);
            return 2 * Math.Asin(Math.Min(1, Math.Sqrt(dLat * dLat + Math.Cos(latitudeA) * Math.Cos(latitudeB) * dLon * dLon)));
        }
        Console.WriteLine("PASS spherical glyph metric at equator and +/-60, +/-75, +/-87 degrees across the antimeridian.");
    }

    static void ParchmentCurveChecks()
    {
        var band = new List<AW3TileCoord>();
        for (int x = 0; x < 60; x++)
        {
            int row = 24 + (int)Math.Round(7 * Math.Sin(Math.PI * x / 59) + x * .08);
            for (int y = row - 6; y <= row + 6; y++) band.Add(new AW3TileCoord(x, y));
        }
        List<AW3TileCoord> Shift(int offset) => band.Select(p => new AW3TileCoord((p.X + offset) % 128, p.Y)).ToList();
        var curve = ParchmentNameCurve.Fit(band, 128, default).Single();
        var seam = ParchmentNameCurve.Fit(Shift(111), 128, default).Single();
        var left = curve.At(0, out var ta); var mid = curve.At(.5f, out _); var right = curve.At(1, out var tb);
        Check(curve.Length > 40 && curve.Height > 2 && Math.Abs(mid.Y - (left.Y + right.Y) * .5f) > 1 &&
            Math.Abs(ta.Y - tb.Y) > .05f, "parchment: an asymmetric ribbon carries genuinely rotating glyph tangents");
        var territory = new HashSet<AW3TileCoord>(band);
        for (int i = 0; i <= 180; i++)
        {
            var p = curve.At(i / 180f, out var t);
            var s = seam.At(i / 180f, out var u);
            float dx = s.X - (p.X + 111);
            Check(Math.Abs(dx - 128 * Math.Round(dx / 128)) < .002 && Math.Abs(p.Y - s.Y) < .002 &&
                Math.Abs(t.Y - u.Y) < .002, "parchment: crossing the antimeridian preserves position, orientation and curvature");
            for (int edge = -1; edge <= 1; edge++)
            {
                float h = edge * curve.Height * .45f;
                Check(territory.Contains(new AW3TileCoord((int)Math.Floor(p.X - t.Y * h), (int)Math.Floor(p.Y + t.X * h))),
                    "parchment: both edges of the inscription remain on its own land");
            }
        }
        var compound = new List<AW3TileCoord>(band);
        for (int x = 75; x < 88; x++) for (int y = 51; y < 64; y++) compound.Add(new AW3TileCoord(x, y));
        compound.Add(new AW3TileCoord(94, 8));
        var separate = ParchmentNameCurve.Fit(compound, 128, default);
        Check(separate.Count == 2 && separate[0].Area == band.Count && separate[1].Area == 169 &&
            separate[1].At(.5f, out _).X > 75, "parchment: sizeable exclaves have independent inscriptions; remote single tiles cannot pull either centre");
        var ring = new List<AW3TileCoord>();
        for (int x = 0; x < 40; x++) for (int y = 0; y < 18; y++)
            if (x < 11 || x > 27 || y < 5 || y > 12) ring.Add(new AW3TileCoord(x, y));
        var hole = ParchmentNameCurve.Fit(ring, 128, default).Single();
        var ringMask = new HashSet<AW3TileCoord>(ring);
        for (int i = 0; i <= 100; i++)
        {
            var p = hole.At(i / 100f, out _);
            Check(ringMask.Contains(new AW3TileCoord((int)Math.Floor(p.X), (int)Math.Floor(p.Y))),
                "parchment: an inland lake or foreign enclave splits the candidate line");
        }
        var single = ParchmentNameCurve.Fit(new[] { new AW3TileCoord(12, 5) }, 128, default).Single();
        Check(single.Length > .2f && single.Length < 1 && single.Height > 0, "parchment: even a one-tile realm has a valid local inscription");
        var banks = new List<AW3TileCoord>();
        var passage = new HashSet<AW3TileCoord>();
        for (int x = 0; x < 20; x++) for (int y = 0; y < 10; y++)
            if (x == 9 || x == 10) passage.Add(new AW3TileCoord(x, y)); else banks.Add(new AW3TileCoord(x, y));
        var joined = ParchmentNameCurve.Fit(banks, 128, default, passage).Single();
        Check(ParchmentNameCurve.Fit(banks, 128, default).Count == 2 && joined.Area == banks.Count && joined.Length > 14,
            "parchment: permitted water joins opposite banks for lettering without adding to political area");
        // Concave L-shape / narrow-tail peninsula (like coastal realms with thin spurs): thick-core
        // trimming must place a large, legible label inside the fat belly instead of pinching to a sliver.
        var tailed = new List<AW3TileCoord>();
        for (int x = 10; x < 20; x++) for (int y = 10; y < 18; y++) tailed.Add(new AW3TileCoord(x, y));
        for (int x = 20; x < 30; x++) tailed.Add(new AW3TileCoord(x, 10)); // thin 1-tile eastern spur
        for (int y = 18; y < 26; y++) tailed.Add(new AW3TileCoord(10, y)); // thin 1-tile northern neck
        var tailedCurve = ParchmentNameCurve.Fit(tailed, 128, default).Single();
        Check(tailedCurve.Height >= 4.0f && tailedCurve.Length >= 6.0f,
            $"parchment: concave/tailed territory keeps large belly lettering (got h={tailedCurve.Height:F2}, len={tailedCurve.Length:F2})");
        var allComps = ParchmentNameCurve.Fit(compound, 128, default, labelAllComponents: true);
        Check(allComps.Count == 3,
            $"parchment: thematic labelAllComponents keeps every independent territory (got {allComps.Count})");
        Console.WriteLine("PASS parchment curves: curved mainland, continuous glyph ribbon, antimeridian, 169-tile exclave, inland hole, coastal passage, concave belly and one-tile realm.");
    }
}
