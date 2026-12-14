using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Orbis.Flat
{
    // The atlas and the panorama use the same town-metre plots as the close map.
    // Keep mesh references and a small picture per observed town, never a second construction clock.
    internal sealed class PioneerCityFootprint
    {
        internal enum Kind { Street, Field, Wall, Building, Block, Camp }
        internal struct Part : IEquatable<Part>
        {
            public Kind Use;
            public Mesh Mesh, Scaffold;
            public Vector2 At, Size, BoundsOffset;
            public Vector3 Scale;
            public float Yaw, Progress;
            public int Damage, BuildingUnits;

            public int MapProgress => Mathf.FloorToInt(Progress * 8);
            public bool SameOnMap(Part p) => Use == p.Use && At == p.At && Size == p.Size &&
                BoundsOffset == p.BoundsOffset && Yaw == p.Yaw && MapProgress == p.MapProgress && Damage == p.Damage &&
                BuildingUnits == p.BuildingUnits;

            public bool Equals(Part p) => Use == p.Use && Mesh == p.Mesh && Scaffold == p.Scaffold && At == p.At &&
                Size == p.Size && BoundsOffset == p.BoundsOffset && Scale == p.Scale && Yaw == p.Yaw &&
                Progress == p.Progress && Damage == p.Damage && BuildingUnits == p.BuildingUnits;
        }

        static readonly ConditionalWeakTable<TownSettlement, PioneerCityFootprint> observed = new();
        static readonly Dictionary<(string, TownBuildingKind, int, bool), Mesh> buildings = new();
        static readonly Dictionary<TownBuildingKind, Mesh> scaffolds = new();
        static readonly Dictionary<TownArchitecture.ModernBlockKind, Mesh> blocks = new();
        static Mesh bedSoil;
        readonly List<Part> next = new();
        readonly List<Vector2> reclaimed = new();
        internal readonly List<Part> Parts = new();
        internal int Revision { get; private set; }
        internal int MapRevision { get; private set; }
        internal int Buildings { get; private set; }
        internal int Construction { get; private set; }
        internal float HalfExtent { get; private set; }
        float refreshAt;
        int lastFrame = -1, completed = -1, materialized = -1, work = -1;
        string family;

        internal static PioneerCityFootprint For(TownSettlement town)
        {
            var footprint = observed.GetValue(town, _ => new PioneerCityFootprint());
            int progress = Mathf.RoundToInt((town.Current?.Progress ?? 0f) * 100);
            if (footprint.lastFrame == Time.frameCount || footprint.completed == town.Completed &&
                footprint.materialized == town.MaterializedLotCount && footprint.work == progress && Time.unscaledTime < footprint.refreshAt)
                return footprint;
            footprint.lastFrame = Time.frameCount;
            footprint.refreshAt = Time.unscaledTime + .5f;
            footprint.completed = town.Completed;
            footprint.materialized = town.MaterializedLotCount;
            footprint.work = progress;
            footprint.Sample(town);
            return footprint;
        }

        static Mesh TakeMesh(GameObject instance)
        {
            var mesh = instance.GetComponent<MeshFilter>().sharedMesh;
            instance.SetActive(false);
            CityViewStage.Free(instance);
            return mesh;
        }

        void Sample(TownSettlement town)
        {
            next.Clear();
            family = town.Site?.ArchitectureFamily ?? town.Site?.Family ?? "Huaxia";
            bool modern = town.IsModernMetropolis;
            // Temporary shelter occupies the future hall site without changing
            // completed buildings, construction counts or timber accounting.
            if (town.HasTentCamp)
                AddModel(Kind.Camp,TownArchitecture.WorkMesh(TownWorkArt.Camp),null,
                    town.Lots[town.HallLotIndex].Position,0,Vector3.one,1,buildingUnits:0);
            if (materialized > 0)
                foreach (var street in town.ActiveCrowdStreets())
                    if (town.PioneerStreetVisible(street) && street.Use != TownDistrict.CropSoil)
                        for (int i = 1; i < street.Points.Length; i++)
                            Strip(street.Points[i - 1], street.Points[i], street.HalfWidth);
            int cottage = 0;
            for (int i = 0; i < Math.Min(materialized, town.Lots.Length); i++)
            {
                var lot = town.Lots[i];
                int variant = lot.Kind == TownBuildingKind.Cottage ? TownArchitecture.HouseVariant(town.Site.Key, cottage++) : 0;
                House(lot.Kind, lot.Position, 0, 1, lot.Progress, variant, modern,
                    TownExpansionView.ModernVariantFor(i + 211, 0, lot.Kind));
            }
            foreach (var lot in town.ExpansionLots)
                if (lot.Dry && lot.Ring <= town.UrbanExpansionTier && lot.Progress > 0 &&
                    (!modern || !town.IsExpansionLotClearedByModern(lot)))
                    House(lot.Kind, lot.Position, lot.YawDeg, lot.Storeys, lot.Progress, lot.HouseVariant, modern,
                        TownExpansionView.ModernVariantFor(lot.Index, lot.Ring, lot.Kind));
            reclaimed.Clear();
            foreach (var lot in town.ReclaimedLots)
            {
                if (!lot.Dry || lot.Progress <= 0 || !(lot.WallEra == 1 ? town.InnerWallCleared : town.MiddleWallCleared)) continue;
                var at = lot.Position;
                if (modern && !town.TryResolveCleanModernReclaimedLot(lot, reclaimed, out at)) continue;
                if (modern) reclaimed.Add(at);
                House(lot.Kind, at, lot.YawDeg, lot.Storeys, lot.Progress, lot.HouseVariant, modern,
                    TownExpansionView.ModernVariantFor(lot.Index + 97, 10 + lot.WallEra, lot.Kind));
            }
            if (town.ShowsPioneerFarmAndStore)
            {
                if (!bedSoil) bedSoil = TakeMesh(TownArchitecture.WorkArt(null, TownWorkArt.Soil));
                foreach (var bed in town.Beds) AddModel(Kind.Field, bedSoil, null, bed.Position, 0, Vector3.one, 1);
            }
            if (!modern) Farms(town);
            if (town.FortificationsStarted && !town.InnerWallCleared)
                Walls(town, town.FortificationLayout, null, 1 - town.InnerWallDemolishProgress);
            foreach (var ring in town.ExpansionRings)
                if (ring.Started && (ring.RingIndex != 1 || !town.MiddleWallCleared))
                    Walls(town, ring.Layout, ring, ring.RingIndex == 1 ? 1 - town.MiddleWallDemolishProgress : 1);
            if (modern) ModernBlocks(town);

            bool changed = Revision == 0 || next.Count != Parts.Count;
            bool mapChanged = changed;
            for (int i = 0; !mapChanged && i < next.Count; i++)
            {
                changed |= !Parts[i].Equals(next[i]);
                mapChanged |= !Parts[i].SameOnMap(next[i]);
            }
            if (!changed) return;
            Parts.Clear(); Parts.AddRange(next);
            Buildings = Construction = 0;
            float radius = 3;
            foreach (var part in Parts)
            {
                if (part.Use == Kind.Building || part.Use == Kind.Block)
                {
                    if (part.Progress >= 1) Buildings += part.BuildingUnits; else Construction++;
                }
                radius = Mathf.Max(radius, Mathf.Max(Mathf.Abs(part.At.x), Mathf.Abs(part.At.y)) +
                    part.BoundsOffset.magnitude + .5f * part.Size.magnitude);
            }
            HalfExtent = Mathf.Ceil(radius + 1);
            Revision++;
            if (mapChanged) MapRevision++;
        }

        void Farms(TownSettlement town)
        {
            bool active = false;
            foreach (var farm in town.Farmsteads)
            {
                float built = town.FarmsteadProgress(farm);
                if (built <= 0) continue;
                active = true;
                House(TownBuildingKind.Cottage, farm.House, farm.YawDeg, 1, Mathf.Clamp01(built / .6f),
                    farm.HouseVariant, false, 0, scaffolding: false);
                if (built <= .35f) continue;
                var soil = TownArchitecture.FarmFieldMesh(farm.Crop, farm.FieldWidth, farm.FieldDepth, 0);
                AddModel(Kind.Field, soil, null, farm.Field, farm.YawDeg, Vector3.one, Mathf.Clamp01((built - .35f) / .65f));
                if (farm.SpurPoints != null)
                    for (int i = 1; i < farm.SpurPoints.Length; i++) Strip(farm.SpurPoints[i - 1], farm.SpurPoints[i], .30f);
            }
            if (active && !(town.HasHistoricGreatCityFabric && town.HistoricWardCount > 0))
                foreach (var lane in town.FarmRingLanes)
                    for (int i = 1; i < lane.Points.Length; i++) Strip(lane.Points[i - 1], lane.Points[i], lane.HalfWidth);
        }

        void Strip(Vector2 a, Vector2 b, float halfWidth)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            next.Add(new Part { Use = Kind.Street, At = (a + b) * .5f, Size = new Vector2(2 * halfWidth, d.magnitude),
                Progress = 1, Yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg });
        }

        void House(TownBuildingKind kind, Vector2 at, float yaw, float height, float progress, int variant,
            bool modern, int modernVariant, bool scaffolding = true)
        {
            modern &= !TownArchitecture.IsHeritageKind(kind);
            var key = (family, kind, modern ? modernVariant : variant, modern);
            if (!buildings.TryGetValue(key, out var mesh) || !mesh)
                buildings[key] = mesh = TakeMesh(modern ? TownArchitecture.ModernBuilding(null, kind, false, modernVariant)
                    : TownArchitecture.Building(null, kind, false, family, variant));
            Mesh scaffold = null;
            if (scaffolding && progress < 1 && (!scaffolds.TryGetValue(kind, out scaffold) || !scaffold))
                scaffolds[kind] = scaffold = TakeMesh(TownArchitecture.Scaffold(null, kind));
            AddModel(Kind.Building, mesh, scaffold, at, yaw, new Vector3(1, modern ? 1 : height, 1), progress);
        }

        void Walls(TownSettlement town, TownFortifications layout, TownSettlement.ExpansionWallRing ring, float remaining)
        {
            for (int i = 0; i < layout.Sections.Length; i++)
            {
                var section = layout.Sections[i];
                if (ring != null && (!ring.SectionDry(i) || town.IsModernMetropolis && town.WallSectionClipsModern(section))) continue;
                float built = (ring == null ? TownFortifications.Progress(town.FortificationWork, i) : ring.SectionProgress(i)) * remaining;
                if (built <= 0) continue;
                int stretch = i % TownFortifications.SectionsPerSide, damage = ring == null ? town.WallDamageStage(i) : 0;
                if (ring != null && town.IsWallRingCaptured(ring.Era) && !section.Gate &&
                    section.Side == Mathf.Max(0, town.WallContactSide) && (stretch == 1 || stretch == 3)) built *= .28f;
                var mesh = ring == null ? TownArchitecture.FortSectionMesh(family, false, section.Side, stretch, true,
                    Mathf.Max(1, town.FortificationSectionTier(i)), town.LayoutPlan, damage) :
                    TownArchitecture.FortExpansionSectionMesh(layout, family, section.Side, stretch, ring.Era, true,
                        ring.SectionWaterfront(i), false);
                AddModel(Kind.Wall, mesh, null, section.Center, section.Yaw, Vector3.one, built, damage);
            }
        }

        void ModernBlocks(TownSettlement town)
        {
            var positions = town.ModernPlanPositions;
            var models = town.ModernBlockModels;
            for (int i = 0; i < Math.Min(positions.Count, models.Length); i++)
            {
                if (!town.GetModernBlockState(i, out var progress, out _, out _) || progress <= 0) continue;
                var model = models[i];
                if (!blocks.TryGetValue(model.Kind, out var mesh) || !mesh)
                    blocks[model.Kind] = mesh = TakeMesh(TownArchitecture.ModernBlockObject(null, model.Kind, true));
                AddModel(Kind.Block, mesh, null, positions[i], model.Yaw.eulerAngles.y, model.Scale, progress,
                    buildingUnits: TownArchitecture.ModernBlockBuildingCount(model.Kind));
            }
        }

        void AddModel(Kind use, Mesh mesh, Mesh scaffold, Vector2 at, float yaw, Vector3 scale, float progress,
            int damage = 0, int buildingUnits = 1)
        {
            var bounds = mesh.bounds;
            next.Add(new Part { Use = use, Mesh = mesh, Scaffold = scaffold, At = at, Yaw = yaw, Scale = scale,
                BoundsOffset = new Vector2(bounds.center.x * scale.x, bounds.center.z * scale.z),
                Size = new Vector2(bounds.size.x * scale.x, bounds.size.z * scale.z),
                Progress = Mathf.Clamp01(progress), Damage = damage, BuildingUnits = buildingUnits });
        }

        // Paint each surveyed footprint into a transparent image. The rest of the tile is the map's own terrain.
        internal byte[] Paint(int size)
        {
            var rgba = new byte[size * size * 4];
            float pixels = size / (2 * HalfExtent);
            // Paint farm soil, all road rims, all road centres, then the
            // completed roofs. A crossing never has a hairline through its heart.
            var edge = CityStreetInk.Colour(StreetClass.Street,true);
            var face = CityStreetInk.Colour(StreetClass.Street,false);
            for (int pass = 0; pass < 4; pass++)
            foreach (var p in Parts)
            {
                bool street = p.Use == Kind.Street;
                if (street ? pass!=1 && pass!=2 : pass!=(p.Use==Kind.Field ? 0 : 3)) continue;
                float sin = Mathf.Sin(p.Yaw * Mathf.Deg2Rad), cos = Mathf.Cos(p.Yaw * Mathf.Deg2Rad);
                var centre = p.At + new Vector2(cos * p.BoundsOffset.x + sin * p.BoundsOffset.y,
                    -sin * p.BoundsOffset.x + cos * p.BoundsOffset.y);
                float hx = p.Size.x * .5f, hy = p.Size.y * .5f;
                if (street) hx = Mathf.Max(1.05f/pixels,hx*.82f);
                float reach = street ? hy+hx : hy;
                float rx = Mathf.Abs(cos) * hx + Mathf.Abs(sin) * reach, ry = Mathf.Abs(sin) * hx + Mathf.Abs(cos) * reach;
                int left = Mathf.Max(0, Mathf.FloorToInt((centre.x - rx + HalfExtent) * pixels));
                int right = Mathf.Min(size - 1, Mathf.FloorToInt((centre.x + rx + HalfExtent) * pixels));
                int bottom = Mathf.Max(0, Mathf.FloorToInt((centre.y - ry + HalfExtent) * pixels));
                int top = Mathf.Min(size - 1, Mathf.FloorToInt((centre.y + ry + HalfExtent) * pixels));
                for (int y = bottom; y <= top; y++)
                for (int x = left; x <= right; x++)
                {
                    float dx = (x + .5f) / pixels - HalfExtent - centre.x, dy = (y + .5f) / pixels - HalfExtent - centre.y;
                    float u = dx * cos - dy * sin, v = dx * sin + dy * cos;
                    if (street)
                    {
                        float dv = Mathf.Max(0,Mathf.Abs(v)-hy);
                        float radius = pass==1 ? hx : Mathf.Max(.6f*hx,hx-.68f/pixels);
                        if (u*u+dv*dv > radius*radius) continue;
                    }
                    else if (Mathf.Abs(u) > hx || Mathf.Abs(v) > hy) continue;
                    bool outline = (hx - Mathf.Abs(u)) * pixels < 1 || (hy - Mathf.Abs(v)) * pixels < 1;
                    int color;
                    if (street)
                    {
                        var ink=pass==1 ? edge : face;
                        color=(ink.r<<16)|(ink.g<<8)|ink.b;
                    }
                    else if (p.Use == Kind.Camp)
                    {
                        float cx=u+p.BoundsOffset.x, cz=v+p.BoundsOffset.y;
                        bool small=cx>.26f;
                        float front=Mathf.Abs(cx-(small ? 1.30f : -.84f))/(small ? .70f : 1f);
                        float length=Mathf.Abs(cz-(small ? .39f : .26f))/(small ? .70f : 1f);
                        if (front>1 || length>1.44f) continue;
                        color=front<.10f || length>1.3f ? (small ? 0x536e79 : 0x99472d)
                            : cx<(small ? 1.30f : -.84f) ? 0xb2986b : 0xf3dfab;
                    }
                    else if (p.Use == Kind.Field || p.Use == Kind.Wall)
                    {
                        if (v + hy > 2 * hy * (p.MapProgress + 1) / 8f) continue;
                        color = p.Use == Kind.Field ? 0xaab77a : p.Damage > 1 ? 0x846854 : 0x987b67;
                    }
                    else if (p.Progress < 1)
                    {
                        bool brace = Mathf.Abs(Mathf.Abs(u) * hy - Mathf.Abs(v) * hx) * pixels < .7f * Mathf.Max(hx, hy);
                        if (!outline && !brace && v + hy >= 2 * hy * p.MapProgress / 8f) continue;
                        color = outline || brace ? 0x805738 : 0xc3a17a;
                    }
                    else color = outline ? 0x5b4e42 : p.Use == Kind.Block ? 0xaaaeb8 : v < 0 ? 0xab8063 : 0xd1ad84;
                    int k = (y * size + x) * 4;
                    rgba[k] = (byte)(color >> 16); rgba[k + 1] = (byte)(color >> 8); rgba[k + 2] = (byte)color; rgba[k + 3] = 255;
                }
            }
            return rgba;
        }
    }
}
