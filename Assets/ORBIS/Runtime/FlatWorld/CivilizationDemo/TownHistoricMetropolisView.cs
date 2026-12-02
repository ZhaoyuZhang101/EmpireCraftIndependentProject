using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// AI Terrain-Adaptive Ancient &amp; Medieval Great City Procedural Generator &amp; Renderer
    /// (古代/中世纪大型城市 · 史料原型复刻 + 因地制宜随机拓扑生成器):
    ///
    /// Renders 5 historically grounded urban morphologies outside the standing Era 2/3 inner core:
    ///   1. TangChanganFangShi   — Tang Chang'an checkerboard walled wards (108坊), grand Zhuque Ave, East/West Markets, Pagoda &amp; Qujiang Pond
    ///   2. SongLinanCanalMarket — Song Lin'an/Bianjing open Imperial Street shophouses, stone-embanked Urban Canal, Rainbow Arch Bridges &amp; Wazi theaters
    ///   3. ConstantinopleMese   — Byzantine Mese colonnaded spine + Y-fork, Circular Fora + Porphyry Column, Domed Basilica, Hippodrome, Harbor Quays &amp; Double Theodosian Walls
    ///   4. BaghdadRoundCity     — Abbasid Round City concentric circular rings, 4 cardinal vaulted bazaar axes, Great Mosque &amp; 4 Golden-Dome Gates
    ///   5. MedievalEuroBurg     — Medieval European radio-concentric cobblestone lanes, Gothic Cathedral, Market Square, Stone Keep &amp; Half-Timbered Quarters
    ///
    /// Every block, road, canal, bridge, harbor quay, and outer rampart is validated against real 360° terrain dryness,
    /// inner wall/moat clearance, external regional corridors, neighboring settlements, and exact 2D SAT zero-overlap rules.
    /// </summary>
    internal sealed class TownHistoricMetropolisView : IDisposable
    {
        sealed class BlockNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector2 LocalPos;
            public Vector3 Radial;
            public float YawDeg;
            public float HalfX, HalfZ;
            public Vector3 ScaleMul;
            public HistoricBlockKind Kind;
            public GameObject Compact, Detailed, Glow;
            public TownBuildingShadows.Caster Shadow;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        sealed class WallNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector2 A, B, Mid;
            public Vector3 Radial;
            public float YawDeg;
            public float Length;
            public bool IsGate;
            public GameObject Compact, Detailed;
            public TownBuildingShadows.Caster Shadow;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        sealed class CanalNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector2 A, B;
            public float YawDeg;
            public float Width, Length;
            public GameObject Body;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        struct Segment2D
        {
            public Vector2 A, B;
            public float HalfWidth;
        }

        const int OuterRingSamples = 72;
        const float UnitHalf = TownArchitecture.HistoricUnitSize * 0.485f; // ~6.79m

        readonly Transform parent;
        readonly TownSettlement town;
        readonly WorldData world;
        readonly float angle, tilesPerMetre;
        TownSite site;

        Transform root, roadsRoot, canalsRoot, blocksRoot, wallsRoot;
        readonly List<TownMapRoad> roads = new List<TownMapRoad>();
        readonly List<BlockNode> blocks = new List<BlockNode>();
        readonly List<WallNode> walls = new List<WallNode>();
        readonly List<CanalNode> canals = new List<CanalNode>();
        readonly List<Segment2D> roadSegs = new List<Segment2D>();
        readonly List<Segment2D> canalSegs = new List<Segment2D>();
        readonly List<Segment2D> wallSegs = new List<Segment2D>();
        readonly List<(Vector2 Pos, float Rad)> protectedFarms = new List<(Vector2, float)>();
        readonly float[] outerWallRadii = new float[OuterRingSamples];

        int builtRevision = -1;
        int builtNeighborRev = -1;
        int builtCorridorRev = -1;
        int builtArchetypeOverride = int.MinValue;
        int builtTier = -1;
        string builtFamily;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;
        uint rng = 0x51a7b3d1u;
        bool disposed;

        internal int BlockCount => blocks.Count;
        internal int WallSegmentCount => walls.Count;
        internal int CanalSegmentCount => canals.Count;

        internal TownHistoricMetropolisView(Transform parent, TownSettlement town, TownSite site, WorldData world)
        {
            this.parent = parent;
            this.town = town;
            this.site = site;
            this.world = world;
            angle = Mathf.PI * 2f / world.Width;
            tilesPerMetre = site.Scale / angle;
        }

        internal void Rebind(TownSite next)
        {
            site = next;
        }

        float Rand()
        {
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return (rng & 0xffffffu) / 16777216f;
        }

        internal void Refresh(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            if (disposed || !town.HasHistoricGreatCityFabric)
            {
                Hide();
                return;
            }
            bool showFabric = detailed || (nav != null && nav.PixelsPerTile >= 18f);
            if (!showFabric)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }

            string fam = site.ArchitectureFamily ?? "Huaxia";
            if (!root || builtRevision != town.UrbanLayoutRevision || builtNeighborRev != town.NeighborRevision
                || builtCorridorRev != town.ExternalCorridorRevision
                || builtArchetypeOverride != town.HistoricArchetypeOverride
                || builtTier != town.UrbanExpansionTier
                || builtFamily != fam)
            {
                Rebuild();
            }

            if (!root) return;
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            for (int i = 0; i < roads.Count; i++) roads[i].Refresh(nav);

            var frame = parent.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
            {
                for (int i = 0; i < blocks.Count; i++) blocks[i].SurfaceRevision = -1;
                for (int i = 0; i < walls.Count; i++) walls[i].SurfaceRevision = -1;
                for (int i = 0; i < canals.Count; i++) canals[i].SurfaceRevision = -1;
                lastChart = nav;
                lastFrame = frame;
            }

            // 1) Urban Canals
            for (int i = 0; i < canals.Count; i++)
            {
                var c = canals[i];
                if (c.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    c.Placed = TownDemoView.Place(c.Root, nav, c.Location, site.Scale);
                    if (c.Placed)
                    {
                        c.Root.rotation *= Quaternion.Euler(0f, c.YawDeg, 0f);
                        c.Root.localScale = new Vector3(c.Width * site.Scale, site.Scale, c.Length * site.Scale);
                    }
                    c.SurfaceRevision = nav.TownSurfaceRevision;
                }
                Show(c.Root.gameObject, c.Placed);
                if (!c.Placed) continue;
                if (!c.Body)
                {
                    c.Body = TownArchitecture.HistoricCanalUnitObject(c.Root);
                    TownArchitecture.SetRegionBlend(c.Body, 1f);
                }
            }

            // 2) Historic Wards, Markets, Temples, Bridges & Harbors
            bool night = town.IsNight;
            bool highDetail = detailed || (nav != null && nav.PixelsPerTile >= 75f);
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    b.Placed = TownDemoView.Place(b.Root, nav, b.Location, site.Scale);
                    if (b.Placed)
                    {
                        b.Root.rotation *= Quaternion.Euler(0f, b.YawDeg, 0f);
                        b.Root.localScale = b.ScaleMul * site.Scale;
                    }
                    b.SurfaceRevision = nav.TownSurfaceRevision;
                }
                Show(b.Root.gameObject, b.Placed);
                if (!b.Placed) continue;

                if (!highDetail && !b.Compact)
                {
                    b.Compact = TownArchitecture.HistoricBlockObject(b.Root, b.Kind, fam, simplified: true);
                    TownArchitecture.SetRegionBlend(b.Compact, 1f);
                }
                if (highDetail && !b.Detailed)
                    b.Detailed = TownArchitecture.HistoricBlockObject(b.Root, b.Kind, fam, simplified: false);

                Show(b.Compact, !highDetail);
                Show(b.Detailed, highDetail);

                bool glowing = highDetail && night && b.Kind != HistoricBlockKind.TangImperialGardenPond && b.Kind != HistoricBlockKind.HistoricSuburbanHamlet;
                if (glowing && !b.Glow) b.Glow = TownArchitecture.HistoricBlockGlowObject(b.Root, b.Kind, fam);
                Show(b.Glow, glowing);

                shadows?.Draw(ref b.Shadow, highDetail ? b.Detailed : b.Compact, b.Radial, 1f, 1f);
            }

            // 3) Grand Outer Historic Ramparts & Monumental Gates
            var arch = town.HistoricArchetype;
            for (int i = 0; i < walls.Count; i++)
            {
                var w = walls[i];
                if (w.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    w.Placed = TownDemoView.Place(w.Root, nav, w.Location, site.Scale);
                    if (w.Placed)
                    {
                        w.Root.rotation *= Quaternion.Euler(0f, w.YawDeg, 0f);
                        w.Root.localScale = new Vector3((w.Length / 12.0f) * site.Scale, site.Scale, site.Scale);
                    }
                    w.SurfaceRevision = nav.TownSurfaceRevision;
                }
                Show(w.Root.gameObject, w.Placed);
                if (!w.Placed) continue;

                if (!highDetail && !w.Compact)
                {
                    w.Compact = w.IsGate
                        ? TownArchitecture.HistoricOuterGateObject(w.Root, arch, fam, simplified: true)
                        : TownArchitecture.HistoricOuterWallSectionObject(w.Root, arch, fam, simplified: true);
                    TownArchitecture.SetRegionBlend(w.Compact, 1f);
                }
                if (highDetail && !w.Detailed)
                {
                    w.Detailed = w.IsGate
                        ? TownArchitecture.HistoricOuterGateObject(w.Root, arch, fam, simplified: false)
                        : TownArchitecture.HistoricOuterWallSectionObject(w.Root, arch, fam, simplified: false);
                }
                Show(w.Compact, !highDetail);
                Show(w.Detailed, highDetail);
                shadows?.Draw(ref w.Shadow, highDetail ? w.Detailed : w.Compact, w.Radial, 1f, 1f);
            }
        }

        // ================================================================ ZERO-CLIPPING AUDIT

        internal int CountOverlaps()
        {
            int hits = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                var a = blocks[i];
                if (!a.Root || !a.Root.gameObject.activeSelf) continue;

                // 1) Block vs Block
                for (int j = i + 1; j < blocks.Count; j++)
                {
                    var b = blocks[j];
                    if (!b.Root || !b.Root.gameObject.activeSelf) continue;
                    if (ObbOverlapsObb(a.LocalPos, a.HalfX, a.HalfZ, a.YawDeg, b.LocalPos, b.HalfX, b.HalfZ, b.YawDeg, -0.05f))
                        hits++;
                }

                // 2) Block vs Road Segments
                for (int r = 0; r < roadSegs.Count; r++)
                {
                    var s = roadSegs[r];
                    if (ObbOverlapsSeg(a.LocalPos, a.HalfX, a.HalfZ, a.YawDeg, s.A, s.B, s.HalfWidth, -0.05f))
                    {
                        hits++;
                        break;
                    }
                }

                // 3) Block vs Canal Segments
                for (int c = 0; c < canalSegs.Count; c++)
                {
                    var s = canalSegs[c];
                    if (ObbOverlapsSeg(a.LocalPos, a.HalfX, a.HalfZ, a.YawDeg, s.A, s.B, s.HalfWidth, -0.05f))
                    {
                        hits++;
                        break;
                    }
                }

                // 4) Block vs Outer Wall Segments
                for (int w = 0; w < wallSegs.Count; w++)
                {
                    var s = wallSegs[w];
                    if (ObbOverlapsSeg(a.LocalPos, a.HalfX, a.HalfZ, a.YawDeg, s.A, s.B, s.HalfWidth, -0.05f))
                    {
                        hits++;
                        break;
                    }
                }

                // 5) Block vs Inner Walled Core + Moat
                if (HitsInnerCore(a.LocalPos, a.HalfX, a.HalfZ, a.YawDeg, extraBuffer: 0f))
                    hits++;
            }

            // 6) Active Suburban Farmsteads vs Historic Blocks, Outer Walls & Urban Canals
            var farms = town.Farmsteads;
            if (farms != null && blocks.Count > 0)
            {
                for (int i = 0; i < farms.Length; i++)
                {
                    var f = farms[i];
                    if (!f.Dry || town.FarmsteadProgress(f) <= 0f) continue;
                    if (FarmOverlapsHistoricCity(f.Field, f.House, f.FieldWidth, f.FieldDepth, margin: -0.15f))
                        hits++;
                }
            }
            return hits;
        }

        bool FarmOverlapsHistoricCity(Vector2 field, Vector2 house, float fw, float fd, float margin)
        {
            float fRad = Mathf.Max(fw, fd) * 0.48f;
            float hRad = 2.0f;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.Root && !b.Root.gameObject.activeSelf) continue;
                if (ObbOverlapsObb(field, fRad, fRad, 0f, b.LocalPos, b.HalfX, b.HalfZ, b.YawDeg, margin)
                    || ObbOverlapsObb(house, hRad, hRad, 0f, b.LocalPos, b.HalfX, b.HalfZ, b.YawDeg, margin))
                    return true;
            }
            for (int w = 0; w < wallSegs.Count; w++)
            {
                var s = wallSegs[w];
                // Include outer moat skirt (~2.6m) when checking walls
                if (ObbOverlapsSeg(field, fRad, fRad, 0f, s.A, s.B, s.HalfWidth + 1.4f, margin)
                    || ObbOverlapsSeg(house, hRad, hRad, 0f, s.A, s.B, s.HalfWidth + 1.4f, margin))
                    return true;
            }
            for (int c = 0; c < canalSegs.Count; c++)
            {
                var s = canalSegs[c];
                if (ObbOverlapsSeg(field, fRad, fRad, 0f, s.A, s.B, s.HalfWidth, margin)
                    || ObbOverlapsSeg(house, hRad, hRad, 0f, s.A, s.B, s.HalfWidth, margin))
                    return true;
            }
            return false;
        }

        internal int CountBlocksOfKind(HistoricBlockKind kind)
        {
            int n = 0;
            for (int i = 0; i < blocks.Count; i++)
                if (blocks[i].Kind == kind) n++;
            return n;
        }

        // ================================================================ REBUILD DISPATCH

        void Rebuild()
        {
            ClearVisuals();
            town.EnsureHistoricCityPlan(force: true);

            builtRevision = town.UrbanLayoutRevision;
            builtNeighborRev = town.NeighborRevision;
            builtCorridorRev = town.ExternalCorridorRevision;
            builtArchetypeOverride = town.HistoricArchetypeOverride;
            builtTier = town.UrbanExpansionTier;
            builtFamily = site.ArchitectureFamily ?? "Huaxia";
            rng = unchecked((uint)(site.Key * 2654435761u ^ ((int)town.HistoricArchetype * 7919 + 0x9e3779b9u)));
            if (rng == 0u) rng = 0x51a7b3d1u;

            root = TownDemoView.Child(parent, $"古代历史大城_{town.HistoricArchetype}");
            roadsRoot = TownDemoView.Child(root, "历史干道");
            canalsRoot = TownDemoView.Child(root, "城内漕河网");
            blocksRoot = TownDemoView.Child(root, "历史里坊与地标");
            wallsRoot = TownDemoView.Child(root, "外郭城垣");

            // Check if there is enough dry land around the inner walled core (islands have almost none -> stay pure island fortress!)
            int dryOuterRays = CountDryOuterRays(InnerClearRadiusAt(0f) + 22f);
            if (dryOuterRays < 4)
            {
                town.ClearHistoricTelemetry();
                return;
            }

            // Prepare farmstead protection for tight coastal sectors where farms can't be pushed outward
            PrepareFarmsteadClearance();

            bool fullTier = town.UrbanExpansionTier >= 2;
            switch (town.HistoricArchetype)
            {
                case HistoricCityArchetype.TangChanganFangShi:
                    BuildTangChangan(fullTier);
                    break;
                case HistoricCityArchetype.SongLinanCanalMarket:
                    BuildSongLinan(fullTier);
                    break;
                case HistoricCityArchetype.ConstantinopleMese:
                    BuildConstantinople(fullTier);
                    break;
                case HistoricCityArchetype.BaghdadRoundCity:
                    BuildBaghdadRoundCity(fullTier);
                    break;
                case HistoricCityArchetype.ParadisTripleWall:
                    BuildParadisTripleWall(fullTier);
                    break;
                default:
                    BuildMedievalEuroBurg(fullTier);
                    break;
            }

            // Universal coastal harbor quays on ANY archetype that touches an open sea/bay shoreline!
            if (town.HistoricHasHarborFront)
                PlaceCoastalHarborQuays(maxQuays: fullTier ? 4 : 2);

            // Publish telemetry & gently relocate inner farmsteads outside the grand historic outer wall
            PublishTelemetryAndHarmonizeFarms();
        }

        // ================================================================ 1) TANG CHANG'AN (唐代长安里坊大城)

        void BuildTangChangan(bool fullTier)
        {
            float maxX = fullTier ? 105f : 74f;
            float maxY = fullTier ? 95f : 65f;
            float innerE = InnerClearRadiusAt(0f);
            float innerN = InnerClearRadiusAt(Mathf.PI * 0.5f);
            float innerW = InnerClearRadiusAt(Mathf.PI);
            float innerS = InnerClearRadiusAt(-Mathf.PI * 0.5f);

            // Tight, historically dense 19.5m Fang-Shi checkerboard around wide Zhuque Avenue (朱雀大街)!
            float[] xs = fullTier
                ? new[] { -97.5f, -78.0f, -58.5f, -39.0f, -19.5f, 0f, 19.5f, 39.0f, 58.5f, 78.0f, 97.5f }
                : new[] { -58.5f, -39.0f, -19.5f, 0f, 19.5f, 39.0f, 58.5f };
            float[] ys = fullTier
                ? new[] { -87.0f, -67.5f, -48.0f, -28.5f, 0f, 28.5f, 48.0f, 67.5f, 87.0f }
                : new[] { -58.0f, -38.5f, -19.5f, 0f, 19.5f, 38.5f, 58.0f };

            // 1) Grand Zhuque Avenue (朱雀大街, x = 0, hw = 3.2m) + Imperial East-West Cross-Avenue (y = 0, hw = 2.4m)
            AddDryRoadRun(new Vector2(0f, -innerS + 4f), new Vector2(0f, -maxY - 12f), 3.2f, checkInnerCore: false);
            AddDryRoadRun(new Vector2(0f, innerN - 4f), new Vector2(0f, maxY + 10f), 2.6f, checkInnerCore: false);
            AddDryRoadRun(new Vector2(-innerW + 4f, 0f), new Vector2(-maxX - 10f, 0f), 2.4f, checkInnerCore: false);
            AddDryRoadRun(new Vector2(innerE - 4f, 0f), new Vector2(maxX + 10f, 0f), 2.4f, checkInnerCore: false);

            // 2) Orthogonal Fang-Shi checkerboard streets (strictly outside inner core)
            for (int i = 0; i < xs.Length; i++)
            {
                float x = xs[i];
                if (Mathf.Abs(x) < 1f) continue;
                float hw = Mathf.Abs(x) == 39.0f ? 1.65f : 1.35f;
                AddClippedGridRoad(new Vector2(x, -maxY + 4f), new Vector2(x, maxY - 4f), hw);
            }
            for (int j = 0; j < ys.Length; j++)
            {
                float y = ys[j];
                if (Mathf.Abs(y) < 1f) continue;
                float hw = Mathf.Abs(y) == 48.0f ? 1.65f : 1.35f;
                AddClippedGridRoad(new Vector2(-maxX + 4f, y), new Vector2(maxX - 4f, y), hw);
            }

            // 3) Enumerate dense rectilinear Fang cells sitting cleanly inside every street rectangle!
            float[] cellX = fullTier
                ? new[] { -87.75f, -68.25f, -48.75f, -29.25f, -10.8f, 10.8f, 29.25f, 48.75f, 68.25f, 87.75f }
                : new[] { -48.75f, -29.25f, -10.8f, 10.8f, 29.25f, 48.75f };
            float[] cellY = fullTier
                ? new[] { -77.25f, -57.75f, -38.25f, -14.25f, 14.25f, 38.25f, 57.75f, 77.25f }
                : new[] { -48.25f, -29.0f, -10.5f, 10.5f, 29.0f, 48.25f };

            var validCells = new List<Vector2>();
            for (int ix = 0; ix < cellX.Length; ix++)
            for (int iy = 0; iy < cellY.Length; iy++)
            {
                var p = new Vector2(cellX[ix], cellY[iy]);
                if (CanPlaceBlock(p, UnitHalf * 1.02f, UnitHalf * 1.02f, 0f))
                    validCells.Add(p);
            }

            // 4) Iconic Tang Chang'an Landmarks:
            //    - West Market (西市) & East Market (东市) symmetrically flanking Zhuque Ave!
            //    - Giant Wild Goose Pagoda (大雁塔慈恩寺坊) in Southeast!
            //    - Qujiang Imperial Lake Garden (曲江池) in Far Southeast (+ secondary garden in West)!
            var used = new HashSet<int>();
            int westMkt = PickNearestCell(validCells, used, new Vector2(-29.25f, -57.75f));
            if (westMkt >= 0) { TryPlaceBlock(validCells[westMkt], HistoricBlockKind.TangGrandMarket, 0f, 1.03f); used.Add(westMkt); }

            int eastMkt = PickNearestCell(validCells, used, new Vector2(29.25f, -57.75f));
            if (eastMkt >= 0) { TryPlaceBlock(validCells[eastMkt], HistoricBlockKind.TangGrandMarket, 0f, 1.03f); used.Add(eastMkt); }

            int pagoda = PickNearestCell(validCells, used, new Vector2(10.8f, -77.25f));
            if (pagoda >= 0) { TryPlaceBlock(validCells[pagoda], HistoricBlockKind.TangBuddhistPagodaWard, 0f, 1.04f); used.Add(pagoda); }

            int qujiang = PickNearestCell(validCells, used, new Vector2(48.75f, -77.25f));
            if (qujiang >= 0) { TryPlaceBlock(validCells[qujiang], HistoricBlockKind.TangImperialGardenPond, 0f, 1.02f); used.Add(qujiang); }

            if (fullTier)
            {
                int westPond = PickNearestCell(validCells, used, new Vector2(-48.75f, -77.25f));
                if (westPond >= 0 && Vector2.Distance(validCells[westPond], new Vector2(-48.75f, -77.25f)) < 36f)
                {
                    TryPlaceBlock(validCells[westPond], HistoricBlockKind.TangImperialGardenPond, 0f, 1.00f);
                    used.Add(westPond);
                }
                int northPagoda = PickNearestCell(validCells, used, new Vector2(-29.25f, 57.75f));
                if (northPagoda >= 0 && Vector2.Distance(validCells[northPagoda], new Vector2(-29.25f, 57.75f)) < 36f)
                {
                    TryPlaceBlock(validCells[northPagoda], HistoricBlockKind.TangBuddhistPagodaWard, 0f, 1.00f);
                    used.Add(northPagoda);
                }
            }

            // Fill remaining rectilinear grid cells with authentic walled Tang Fang Wards (里坊)!
            for (int i = 0; i < validCells.Count; i++)
            {
                if (used.Contains(i)) continue;
                float yaw = ((i & 1) == 0) ? 0f : 180f;
                TryPlaceBlock(validCells[i], HistoricBlockKind.TangWalledWard, yaw, 1.02f);
            }

            // 5) Grand Rectilinear Tang Outer Rampart + 4 Monumental Vermilion City Gates + Feathered Suburban Hamlets
            BuildRectilinearOuterWall(maxX + 1.5f, maxY - 1.5f, gateAxisX: 0f, gateAxisY: 0f);
            PlaceSuburbanHamletsOutsideGates(new[]
            {
                (new Vector2(0f, -maxY - 13f), new Vector2(1f, 0f)),
                (new Vector2(0f, maxY + 13f), new Vector2(1f, 0f)),
                (new Vector2(maxX + 15f, 0f), new Vector2(0f, 1f)),
                (new Vector2(-maxX - 15f, 0f), new Vector2(0f, 1f))
            });
        }

        // ================================================================ 2) SONG LIN'AN / BIANJING (宋代临安水巷御街)

        void BuildSongLinan(bool fullTier)
        {
            float maxX = fullTier ? 102f : 74f;
            float maxY = fullTier ? 105f : 74f;
            float innerE = InnerClearRadiusAt(0f);
            float innerN = InnerClearRadiusAt(Mathf.PI * 0.5f);
            float innerW = InnerClearRadiusAt(Mathf.PI);
            float innerS = InnerClearRadiusAt(-Mathf.PI * 0.5f);

            // Grand Song Urban Canal (汴河 / 中河漕运河道) runs East-West at y = -67.5m, flush 6.4m width!
            float canalY = -67.5f;
            float canalWidth = 6.4f;
            float[] bridgeXs = fullTier ? new[] { -41f, 0f, 41f } : new[] { 0f };

            // 1) Place Iconic Song Rainbow Arch Bridges (清明上河图式虹桥) across the canal FIRST
            //    Bridges intentionally carry Imperial Street & regional roads across the canal!
            float songWallR = fullTier ? 116f : 83f;
            float canalHalfSpan = Mathf.Sqrt(Mathf.Max(400f, songWallR * songWallR - canalY * canalY)) - 7.5f;
            var placedBridgeXs = new List<float>();
            for (int i = 0; i < bridgeXs.Length; i++)
            {
                if (Mathf.Abs(bridgeXs[i]) > canalHalfSpan - 8f) continue;
                var bp = new Vector2(bridgeXs[i], canalY);
                if (IsCellDry(bp, 6.6f, 6.0f) && !HitsInnerCore(bp, 6.6f, 6.0f, 0f, 1.0f)
                    && ClearOfNeighbors(bp, 34f))
                {
                    // Bridge road approach ramps reach ±5.55m; keep OBB halfZ = 5.15m so Imperial Street joins flush!
                    if (PlaceBlockUnchecked(bp, HistoricBlockKind.SongRainbowArchBridge, 0f, 1.00f, 6.6f, 5.15f))
                        placedBridgeXs.Add(bridgeXs[i]);
                }
            }

            // 2) Thread the continuous Stone-Embanked Urban Canal along y = canalY, cleanly inside the outer wall & split around bridges!
            BuildSegmentedCanal(canalY, -canalHalfSpan, canalHalfSpan, canalWidth, placedBridgeXs);

            // 3) Grand Imperial Street (十里御街, x = 0, hw = 2.9m) joining flush with the central Rainbow Bridge ramps!
            bool hasCenterBridge = placedBridgeXs.Contains(0f);
            if (hasCenterBridge)
            {
                AddDryRoadRun(new Vector2(0f, -innerS + 4f), new Vector2(0f, canalY + 5.30f), 2.9f, checkInnerCore: false);
                AddDryRoadRun(new Vector2(0f, canalY - 5.30f), new Vector2(0f, -maxY - 12f), 2.9f, checkInnerCore: false);
            }
            else
            {
                AddDryRoadRun(new Vector2(0f, -innerS + 4f), new Vector2(0f, -maxY - 12f), 2.9f, checkInnerCore: false);
            }
            AddDryRoadRun(new Vector2(0f, innerN - 4f), new Vector2(0f, maxY + 8f), 2.4f, checkInnerCore: false);
            AddDryRoadRun(new Vector2(-innerW + 4f, 0f), new Vector2(-maxX - 8f, 0f), 2.3f, checkInnerCore: false);
            AddDryRoadRun(new Vector2(innerE - 4f, 0f), new Vector2(maxX + 8f, 0f), 2.3f, checkInnerCore: false);

            // 4) Flanking N-S merchant streets (tight 20.5m pitch, joining flush at bridged crossings!)
            float[] sideXs = fullTier ? new[] { -82f, -61.5f, -41f, -20.5f, 20.5f, 41f, 61.5f, 82f } : new[] { -41f, -20.5f, 20.5f, 41f };
            for (int i = 0; i < sideXs.Length; i++)
            {
                float x = sideXs[i];
                float hw = Mathf.Abs(x) == 41f ? 1.75f : 1.35f;
                float northEnd = canalY + (placedBridgeXs.Contains(x) ? 5.30f : canalWidth * 0.5f + 1.0f);
                float southStart = canalY - (placedBridgeXs.Contains(x) ? 5.30f : canalWidth * 0.5f + 1.0f);
                AddClippedGridRoad(new Vector2(x, northEnd), new Vector2(x, maxY - 4f), hw);
                AddClippedGridRoad(new Vector2(x, -maxY + 4f), new Vector2(x, southStart), hw);
            }

            // 5) E-W commercial cross-lanes framing the North & South canal banks!
            float[] crossYs = fullTier
                ? new[] { -91f, -44f, -24f, 22f, 43f, 64f, 85f }
                : new[] { -44f, -24f, 22f, 43f, 64f };
            for (int j = 0; j < crossYs.Length; j++)
                AddClippedGridRoad(new Vector2(-maxX + 2f, crossYs[j]), new Vector2(maxX - 2f, crossYs[j]), 1.40f);

            // 6) Place vibrant Song Shophouses, Wazi-Goulan Theaters & White-Wall Waterside Canal Wards!
            //    Keep every block strictly inside the organic Song outer wall envelope so ZERO corner blocks pierce the wall!
            float maxBlockR = songWallR - 12.5f;
            float[] cols = fullTier
                ? new[] { -92f, -71.75f, -51.25f, -30.75f, -11.2f, 11.2f, 30.75f, 51.25f, 71.75f, 92f }
                : new[] { -51.25f, -30.75f, -11.2f, 11.2f, 30.75f, 51.25f };
            // Row -55.2m hugs the North Canal Bank (clears innerS <= 47.5m AND canalY+3.2 = -64.3m!)
            // Row -80.2m hugs the South Canal Bank (clears canalY-3.2 = -70.7m AND crossY = -91m!)
            float[] rows = fullTier
                ? new[] { -100.5f, -80.2f, -55.2f, -34f, -12.5f, 11f, 32.5f, 53.5f, 74.5f }
                : new[] { -80.2f, -55.2f, -34f, -12.5f, 11f, 32.5f, 53.5f };

            var songCells = new List<(Vector2 Pos, int Ix, int Iy)>();
            for (int iy = 0; iy < rows.Length; iy++)
            for (int ix = 0; ix < cols.Length; ix++)
            {
                var p = new Vector2(cols[ix], rows[iy]);
                if (p.magnitude > maxBlockR) continue;
                if (CanPlaceBlock(p, UnitHalf, UnitHalf, 0f))
                    songCells.Add((p, ix, iy));
            }

            // Guarantee 2 prominent Song Wazi-Goulan Theaters (瓦子勾栏) right along Imperial Street near the Grand Canal!
            var songUsed = new HashSet<int>();
            var rawPts = new List<Vector2>(songCells.Count);
            for (int i = 0; i < songCells.Count; i++) rawPts.Add(songCells[i].Pos);
            Vector2[] waziTargets = { new Vector2(-11.2f, -55.2f), new Vector2(11.2f, -80.2f), new Vector2(11.2f, -55.2f), new Vector2(-11.2f, -80.2f) };
            int waziPlaced = 0;
            for (int t = 0; t < waziTargets.Length && waziPlaced < 2; t++)
            {
                int idx = PickNearestCell(rawPts, songUsed, waziTargets[t]);
                if (idx >= 0 && TryPlaceBlock(songCells[idx].Pos, HistoricBlockKind.SongWaziTheaterQuarter, songCells[idx].Pos.x < 0f ? 90f : -90f, 0.98f))
                {
                    songUsed.Add(idx);
                    waziPlaced++;
                }
            }
            int garden = PickNearestCell(rawPts, songUsed, new Vector2(51.25f, 53.5f));
            if (garden >= 0 && TryPlaceBlock(songCells[garden].Pos, HistoricBlockKind.TangImperialGardenPond, 0f, 0.98f)) songUsed.Add(garden);

            for (int i = 0; i < songCells.Count; i++)
            {
                if (songUsed.Contains(i)) continue;
                var (p, ix, iy) = songCells[i];
                bool onImperialStreet = Mathf.Abs(p.x) < 15f;
                bool onCanalBank = Mathf.Abs(p.y - (-55.2f)) < 2.5f || Mathf.Abs(p.y - (-80.2f)) < 2.5f;

                HistoricBlockKind kind;
                float yaw;
                if (onImperialStreet)
                {
                    kind = HistoricBlockKind.SongImperialShophouses;
                    yaw = p.x < 0f ? 90f : -90f;
                }
                else if (onCanalBank)
                {
                    kind = HistoricBlockKind.SongCanalWatersideWard;
                    yaw = p.y > canalY ? 0f : 180f;
                }
                else
                {
                    kind = ((ix + iy) & 1) == 0 ? HistoricBlockKind.SongCanalWatersideWard : HistoricBlockKind.SongImperialShophouses;
                    yaw = ((ix + iy) % 4) * 90f;
                }
                TryPlaceBlock(p, kind, yaw, 0.98f);
            }

            // 7) Organic terrain-hugging Song Outer Brick Wall (asymmetric like real Hangzhou/Lin'an!)
            BuildOrganicOuterWall(baseRadius: songWallR, radialModAmp: 0.045f, gateAnglesDeg: new[] { -90f, 90f, 0f, 180f });
            PlaceSuburbanHamletsOutsideGates(new[]
            {
                (new Vector2(0f, -songWallR - 14f), new Vector2(1f, 0f)),
                (new Vector2(0f, songWallR + 14f), new Vector2(1f, 0f)),
                (new Vector2(songWallR + 14f, 0f), new Vector2(0f, 1f)),
                (new Vector2(-songWallR - 14f, 0f), new Vector2(0f, 1f))
            });
        }

        // ================================================================ 3) BYZANTINE CONSTANTINOPLE (拜占庭君士坦丁堡)

        void BuildConstantinople(bool fullTier)
        {
            // Orient the monumental Mese colonnaded spine along the dominant open inland axis!
            float axisRad = town.HistoricHasHarborFront
                ? town.HistoricPrimaryAxisRad
                : (-155f * Mathf.Deg2Rad);
            Vector2 axis = new Vector2(Mathf.Cos(axisRad), Mathf.Sin(axisRad));
            Vector2 perp = new Vector2(-axis.y, axis.x);
            float axisYawDeg = Mathf.Atan2(axis.x, axis.y) * Mathf.Rad2Deg;

            float r0 = InnerClearRadiusAt(axisRad) + 2.0f;
            float rForum1 = r0 + 25.5f;
            float rForum2 = r0 + 50.0f;
            float wallTargetR = fullTier ? 122f : 84f;

            // Step A: Lay ALL roads FIRST so every subsequent landmark & quarter passes exact 2D SAT -> 0 overlaps guaranteed!
            var gateAnglesDeg = new List<float>();
            float startR = Mathf.Max(InnerClearRadiusAt(axisRad) - 5.5f, 34f);
            Vector2 f1Pos = axis * rForum1;
            Vector2 f2Pos = axis * rForum2;
            bool planF1 = IsObbDry(f1Pos, 6.2f, 6.2f, axisYawDeg) && !HitsInnerCore(f1Pos, 6.2f, 6.2f, axisYawDeg, 1f);
            bool planF2 = fullTier && IsObbDry(f2Pos, 6.2f, 6.2f, axisYawDeg) && !HitsInnerCore(f2Pos, 6.2f, 6.2f, axisYawDeg, 1f);

            // 1) Mese Colonnaded Processional Spine stopping cleanly at each circular Forum's marble portals
            if (planF1)
            {
                AddDryRoadRun(axis * startR, axis * (rForum1 - 6.85f), 3.0f, checkInnerCore: false);
                if (planF2)
                    AddDryRoadRun(axis * (rForum1 + 6.85f), axis * (rForum2 - 6.85f), 2.8f, checkInnerCore: false);
                else
                    AddDryRoadRun(axis * (rForum1 + 6.85f), axis * (wallTargetR + 10f), 2.8f, checkInnerCore: false);
            }
            else
            {
                AddDryRoadRun(axis * startR, axis * (wallTargetR + 10f), 3.0f, checkInnerCore: false);
            }

            // 2) Iconic Y-Fork at the Philadelphion / Forum of Theodosius toward the Golden Gate & Adrianople Gate!
            float forkOriginR = planF2 ? rForum2 : (planF1 ? rForum1 : r0 + 28f);
            Vector2 forkOrigin = axis * forkOriginR;
            float[] forkOffsets = { 34f * Mathf.Deg2Rad, -34f * Mathf.Deg2Rad };
            for (int k = 0; k < forkOffsets.Length; k++)
            {
                float branchRad = axisRad + forkOffsets[k];
                Vector2 bDir = new Vector2(Mathf.Cos(branchRad), Mathf.Sin(branchRad));
                Vector2 bStart = forkOrigin + bDir * 9.5f;
                Vector2 bEnd = forkOrigin + bDir * (fullTier ? 64f : 40f);
                AddDryRoadRun(bStart, bEnd, 2.25f, checkInnerCore: true);
                gateAnglesDeg.Add(Mathf.Atan2(bEnd.y, bEnd.x) * Mathf.Rad2Deg);
            }

            // 3) Secondary cross-avenues radiating around the other dry flanks of the imperial core
            float[] secAngles = { axisRad + Mathf.PI * 0.5f, axisRad - Mathf.PI * 0.5f, axisRad + Mathf.PI };
            for (int s = 0; s < secAngles.Length; s++)
            {
                float a = secAngles[s];
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float rIn = InnerClearRadiusAt(a) - 4.5f;
                float rOut = fullTier ? 116f : 80f;
                if (IsDry(d * (rIn + 18f)))
                {
                    AddDryRoadRun(d * rIn, d * rOut, 2.15f, checkInnerCore: false);
                    gateAnglesDeg.Add(a * Mathf.Rad2Deg);
                }
            }

            // Step B: Place Monumental Byzantine Imperial Landmarks (100% SAT-checked against all roads!)
            Vector2 basilicaPos = axis * (r0 + 9.5f) + perp * 13.5f;
            Vector2 hippoPos = axis * (r0 + 9.5f) - perp * 13.5f;
            TryPlaceBlock(basilicaPos, HistoricBlockKind.ByzantineDomedBasilica, axisYawDeg + 180f, 1.04f);
            TryPlaceBlock(hippoPos, HistoricBlockKind.ByzantineHippodrome, axisYawDeg, 1.04f);

            if (planF1 && CanPlaceBlock(f1Pos, 6.20f, 6.20f, axisYawDeg))
                PlaceBlockUnchecked(f1Pos, HistoricBlockKind.ByzantineImperialForum, axisYawDeg, 1.02f, 6.20f, 6.20f);
            if (planF2 && CanPlaceBlock(f2Pos, 6.20f, 6.20f, axisYawDeg))
                PlaceBlockUnchecked(f2Pos, HistoricBlockKind.ByzantineImperialForum, axisYawDeg, 1.00f, 6.20f, 6.20f);

            // Step C: Line Y-fork branches, Mese flanks & concentric peninsula sectors with Byzantine Colonnaded Quarters!
            for (int k = 0; k < forkOffsets.Length; k++)
            {
                float branchRad = axisRad + forkOffsets[k];
                Vector2 bDir = new Vector2(Mathf.Cos(branchRad), Mathf.Sin(branchRad));
                Vector2 bPerp = new Vector2(-bDir.y, bDir.x);
                float bYaw = Mathf.Atan2(bDir.x, bDir.y) * Mathf.Rad2Deg;
                for (float d = 15.5f; d <= (fullTier ? 48f : 28f); d += 16.5f)
                {
                    TryPlaceBlock(forkOrigin + bDir * d + bPerp * 11.4f, HistoricBlockKind.ByzantineColonnadedQuarter, bYaw - 90f, 0.98f);
                    TryPlaceBlock(forkOrigin + bDir * d - bPerp * 11.4f, HistoricBlockKind.ByzantineColonnadedQuarter, bYaw + 90f, 0.98f);
                }
            }

            for (float along = r0 + 25.5f; along <= (fullTier ? r0 + 56f : r0 + 30f); along += 16.5f)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    TryPlaceBlock(axis * along + perp * (side * 13.8f), HistoricBlockKind.ByzantineColonnadedQuarter, axisYawDeg + (side > 0 ? 90f : -90f), 0.98f);
                    if (fullTier)
                        TryPlaceBlock(axis * along + perp * (side * 30.5f), HistoricBlockKind.ByzantineColonnadedQuarter, axisYawDeg + (side > 0 ? 90f : -90f), 0.97f);
                }
            }

            float[] ringRadii = fullTier ? new[] { 62f, 80f, 97f } : new[] { 60f, 75f };
            for (int ri = 0; ri < ringRadii.Length; ri++)
            {
                float r = ringRadii[ri];
                int slots = Mathf.RoundToInt((2f * Mathf.PI * r) / 16.2f);
                for (int k = 0; k < slots; k++)
                {
                    float th = axisRad + (k + 0.5f) * (Mathf.PI * 2f / slots);
                    Vector2 pos = new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * r;
                    float yaw = Mathf.Atan2(-pos.x, -pos.y) * Mathf.Rad2Deg;
                    TryPlaceBlock(pos, HistoricBlockKind.ByzantineColonnadedQuarter, yaw, 0.98f);
                }
            }

            // Step D: Iconic DOUBLE THEODOSIAN LAND WALL + Golden Gate wrapping unbroken around the metropolis!
            BuildOrganicOuterWall(baseRadius: wallTargetR, radialModAmp: 0.035f, gateAnglesDeg: gateAnglesDeg.ToArray());
        }

        // ================================================================ 4) ABBASID ROUND CITY OF BAGHDAD (巴格达同心圆城)

        void BuildBaghdadRoundCity(bool fullTier)
        {
            float rRingRoad1 = 58.0f;
            float rRingRoad2 = 80.5f;
            float rOuterWall = fullTier ? 105.0f : 81.0f;

            // 1) 4 Cardinal Vaulted Bazaar Axes (N/S/E/W, hw = 2.60m) piercing from inner palace to the 4 Golden-Dome Gates!
            float[] cardAngles = { 0f, Mathf.PI * 0.5f, Mathf.PI, -Mathf.PI * 0.5f };
            for (int c = 0; c < 4; c++)
            {
                float th = cardAngles[c];
                Vector2 dir = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                float rIn = InnerClearRadiusAt(th) - 5.0f;
                AddDryRoadRun(dir * rIn, dir * (rOuterWall + 14f), 2.60f, checkInnerCore: false);
            }

            // 2) True Unbroken Concentric Circular Ring Streets (clipped cleanly at water/steep terrain!)
            AddCircularRingRoad(rRingRoad1, 1.85f, 56);
            if (fullTier) AddCircularRingRoad(rRingRoad2, 1.80f, 68);

            // 3) Inner Concentric Ring (r = 69.2m): Great Mosque + Vaulted Bazaars flanking all 4 axes + dense Courtyard Quarters!
            PlaceBaghdadRing(radius: 69.2f, blocksPerQuadrant: 5, placeMosque: true);

            // 4) Outer Concentric Ring (r = 91.5m): Vaulted Bazaars flanking cardinal gates + dense radial Courtyard Quarters!
            if (fullTier)
                PlaceBaghdadRing(radius: 91.5f, blocksPerQuadrant: 7, placeMosque: false);

            // 5) Iconic Circular Double Sandstone Outer Wall + 4 Golden-Dome Cardinal Gates!
            BuildCircularOuterWall(rOuterWall, segments: fullTier ? 52 : 36, gateAnglesDeg: new[] { 0f, 90f, 180f, -90f });
            PlaceSuburbanHamletsOutsideGates(new[]
            {
                (new Vector2(0f, -rOuterWall - 14f), new Vector2(1f, 0f)),
                (new Vector2(0f, rOuterWall + 14f), new Vector2(1f, 0f)),
                (new Vector2(rOuterWall + 14f, 0f), new Vector2(0f, 1f)),
                (new Vector2(-rOuterWall - 14f, 0f), new Vector2(0f, 1f))
            });
        }

        void PlaceBaghdadRing(float radius, int blocksPerQuadrant, bool placeMosque)
        {
            bool mosquePlaced = !placeMosque;
            float axisClearRad = Mathf.Asin(Mathf.Clamp((2.60f + UnitHalf + 1.5f) / radius, 0.13f, 0.42f));
            float usableArc = Mathf.PI * 0.5f - axisClearRad * 2f;

            for (int q = 0; q < 4; q++)
            {
                int quad = (q + 3) % 4;
                float qStart = quad * Mathf.PI * 0.5f + axisClearRad;
                for (int k = 0; k < blocksPerQuadrant; k++)
                {
                    float u = blocksPerQuadrant == 1 ? 0.5f : k / (float)(blocksPerQuadrant - 1);
                    float th = qStart + u * usableArc;
                    Vector2 pos = new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * radius;
                    float yaw = Mathf.Atan2(-pos.x, -pos.y) * Mathf.Rad2Deg;

                    HistoricBlockKind kind;
                    if (!mosquePlaced && k == 0)
                    {
                        kind = HistoricBlockKind.AbbasidGreatMosque;
                    }
                    else if (k == 0 || k == blocksPerQuadrant - 1)
                    {
                        kind = HistoricBlockKind.AbbasidVaultedBazaar;
                    }
                    else
                    {
                        kind = HistoricBlockKind.AbbasidCourtyardQuarter;
                    }

                    if (TryPlaceBlock(pos, kind, yaw, 0.98f) && kind == HistoricBlockKind.AbbasidGreatMosque)
                        mosquePlaced = true;
                }
            }
        }

        // ================================================================ 5) MEDIEVAL EUROPEAN WALLED BURG (中世纪欧陆城邦)

        void BuildMedievalEuroBurg(bool fullTier)
        {
            float rRing1 = 57.5f;
            float rRing2 = fullTier ? 82.0f : 77.0f;
            float rWallBase = fullTier ? 113.5f : 83.5f;

            // Deterministic per-city organic radial spokes (6–7 medieval roads radiating outward from the inner core!)
            int spokeCount = fullTier ? 7 : 5;
            var spokeAngles = new float[spokeCount];
            var gateAnglesDeg = new float[spokeCount];
            float phase = (Rand() - 0.5f) * 0.35f;
            for (int i = 0; i < spokeCount; i++)
            {
                float a = -Mathf.PI * 0.5f + phase + i * (Mathf.PI * 2f / spokeCount) + (Rand() - 0.5f) * 0.12f;
                spokeAngles[i] = a;
                gateAnglesDeg[i] = a * Mathf.Rad2Deg;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float rIn = InnerClearRadiusAt(a) - 4.5f;
                AddDryRoadRun(dir * rIn, dir * (rWallBase + 16f), i == 0 ? 2.35f : 1.70f, checkInnerCore: false);
            }

            // Shared organic harmonic wave so BOTH cobblestone ring lanes and BOTH block belts maintain a spacious constant radial gap!
            float wave = Rand() * Mathf.PI * 2f;
            const float waveAmp = 0.045f;
            float WaveScale(float th) => 1f + waveAmp * Mathf.Sin(th * 2f + wave) + waveAmp * 0.5f * Mathf.Cos(th * 3f - wave);

            AddOrganicRingRoad(rRing1, waveAmp, wave, 1.55f, 52);
            if (fullTier) AddOrganicRingRoad(rRing2, waveAmp, wave, 1.50f, 64);

            float MidAngle(int idxA, int idxB)
            {
                float a = spokeAngles[(idxA + spokeCount) % spokeCount];
                float b = spokeAngles[(idxB + spokeCount) % spokeCount];
                float diff = Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                return a + diff * 0.5f;
            }

            // Guarantee all 3 signature Medieval European Landmarks in the midpoints of organic wedges:
            //   1) Gothic Cathedral  2) Guild Market Square  3) Stone Keep Citadel!
            bool PlaceEuroLandmark(HistoricBlockKind kind, int startWedge, float prefR, float altR)
            {
                for (int tries = 0; tries < spokeCount; tries++)
                {
                    float ang = MidAngle(startWedge + tries, startWedge + tries + 1);
                    float ws = WaveScale(ang);
                    if (TryPlaceBlock(Dir(ang) * (prefR * ws), kind, YawInward(ang), 1.01f)) return true;
                    if (altR > 0f && TryPlaceBlock(Dir(ang) * (altR * ws), kind, YawInward(ang), 1.01f)) return true;
                }
                return false;
            }

            PlaceEuroLandmark(HistoricBlockKind.EuroGothicCathedral, 0, 69.8f, fullTier ? 94.5f : 0f);
            PlaceEuroLandmark(HistoricBlockKind.EuroMarketSquare, spokeCount - 1, 69.8f, fullTier ? 94.5f : 0f);
            PlaceEuroLandmark(HistoricBlockKind.EuroStoneKeepCitadel, spokeCount / 2, fullTier ? 94.5f : 69.8f, 69.8f);

            // Fill inner & outer organic wedges with dense half-timbered medieval town quarters!
            float[] bandRadii = fullTier ? new[] { 69.8f, 94.5f } : new[] { 69.8f };
            for (int bi = 0; bi < bandRadii.Length; bi++)
            {
                float r = bandRadii[bi];
                int slots = Mathf.RoundToInt((2f * Mathf.PI * r) / 15.2f);
                for (int k = 0; k < slots; k++)
                {
                    float th = spokeAngles[0] + (k + 0.5f) * (Mathf.PI * 2f / slots);
                    Vector2 pos = Dir(th) * (r * WaveScale(th));
                    TryPlaceBlock(pos, HistoricBlockKind.EuroTimberTownQuarter, YawInward(th), 0.98f);
                }
            }

            // Organic terrain-hugging Medieval Stone Curtain Wall sharing the EXACT same harmonic wave so ZERO gaps appear!
            BuildOrganicOuterWall(baseRadius: rWallBase, radialModAmp: waveAmp, gateAnglesDeg: gateAnglesDeg, explicitPhase: wave);

            var hamletHints = new List<(Vector2, Vector2)>();
            for (int i = 0; i < Mathf.Min(4, spokeCount); i++)
            {
                var d = Dir(spokeAngles[i]);
                float wr = rWallBase * WaveScale(spokeAngles[i]);
                hamletHints.Add((d * (wr + 14f), new Vector2(-d.y, d.x)));
            }
            PlaceSuburbanHamletsOutsideGates(hamletHints.ToArray());
        }

        // ================================================================ 6) ATTACK ON TITAN: PARADIS TRIPLE-WALL REPLICA (帕拉迪城)

        void BuildParadisTripleWall(bool fullTier)
        {
            // Canonical 3 Concentric 50m-class Cyclopean Circular Walls + 12 Protruding Semicircular Outlying Districts:
            //   Ring 1: Wall Sina  (希娜之墙, r = 60m)  — encloses Mitras Royal Capital + Stohess / Ehrmich / Orvud / Yarckel
            //   Ring 2: Wall Rose  (罗塞之墙, r = 106m) — encloses inner green pastures + Trost / Karanes / Utopia / Chlorba
            //   Ring 3: Wall Maria (玛利亚之墙, r = 154m) — encloses windmill farmlands + Shiganshina / Quinta / East & North Maria
            float rSina = 60.0f;
            float rRose = fullTier ? 106.0f : 96.0f;
            float rMaria = fullTier ? 154.0f : 0f;
            float bSina = 24.5f, bRose = 26.5f, bMaria = 28.5f;
            float maxExtent = fullTier ? (rMaria + bMaria) : (rRose + bRose);

            // Step A: Record outer perimeter envelope for farmstead harmonization
            for (int i = 0; i < OuterRingSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OuterRingSamples;
                float deg = th * Mathf.Rad2Deg;
                float baseR = fullTier ? rMaria : rRose;
                float bulge = fullTier ? bMaria : bRose;
                float minCard = Mathf.Min(
                    Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(deg, 0f)), Mathf.Abs(Mathf.DeltaAngle(deg, 90f))),
                    Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(deg, 180f)), Mathf.Abs(Mathf.DeltaAngle(deg, -90f))));
                outerWallRadii[i] = minCard < 16f ? baseR + bulge * Mathf.Cos(minCard / 16f * Mathf.PI * 0.5f) : baseR;
            }

            // Step B: Lay the 4 Cardinal Garrison Supply Avenues (N/S/E/W) piercing cleanly through all 3 rings & 12 gates!
            float[] cardAngles = { -Mathf.PI * 0.5f, 0f, Mathf.PI * 0.5f, Mathf.PI }; // S (Shiganshina/Trost), E (Stohess/Karanes), N (Orvud/Utopia), W (Yarckel/Chlorba/Quinta)
            for (int c = 0; c < 4; c++)
            {
                float th = cardAngles[c];
                Vector2 dir = Dir(th);
                float rIn = InnerClearRadiusAt(th) - 4.5f;
                AddDryRoadRun(dir * rIn, dir * (maxExtent + 16f), 2.05f, checkInnerCore: false);
            }

            // Step C: Build the Iconic North-South Paradis Evacuation Canal (希干希纳—托罗斯特运河) cleanly split at Wall Rose & Wall Maria!
            float canalX = -36.5f;
            if (fullTier)
            {
                float ySina = -Mathf.Sqrt(Mathf.Max(100f, rSina * rSina - canalX * canalX)) - 4.0f;
                float yRose = -Mathf.Sqrt(Mathf.Max(100f, rRose * rRose - canalX * canalX));
                float yMaria = -Mathf.Sqrt(Mathf.Max(100f, rMaria * rMaria - canalX * canalX));
                AddDryCanalRun(new Vector2(canalX, ySina), new Vector2(canalX, yRose + 3.8f), 4.8f);
                AddDryCanalRun(new Vector2(canalX, yRose - 3.8f), new Vector2(canalX, yMaria + 3.8f), 4.8f);
                AddDryCanalRun(new Vector2(canalX, yMaria - 3.8f), new Vector2(canalX, yMaria - 24.0f), 4.8f);
            }

            // Step D: Erect ALL 3 Colossal Concentric Titan Walls + ALL 12 Semicircular Protruding District Walls FIRST!
            void BuildTitanRingAndBulges(float R, float bulgeR, int mainSegs, int bulgeSegs)
            {
                float dTh = Mathf.PI * 2f / mainSegs;
                var usedGates = new HashSet<int>();
                float[] gateDegs = { -90f, 0f, 90f, 180f };
                for (int i = 0; i < mainSegs; i++)
                {
                    float th0 = i * dTh;
                    float th1 = (i + 1) * dTh;
                    float thMid = (th0 + th1) * 0.5f;
                    Vector2 p0 = Dir(th0) * R;
                    Vector2 p1 = Dir(th1) * R;
                    Vector2 outward = ((p0 + p1) * 0.5f).normalized;
                    bool isGate = false;
                    float midDeg = thMid * Mathf.Rad2Deg;
                    for (int g = 0; g < gateDegs.Length; g++)
                    {
                        if (usedGates.Contains(g)) continue;
                        if (Mathf.Abs(Mathf.DeltaAngle(midDeg, gateDegs[g])) <= dTh * Mathf.Rad2Deg * 0.58f)
                        {
                            isGate = true;
                            usedGates.Add(g);
                            break;
                        }
                    }
                    TryAddParadisWallSegment(p0, p1, outward, isGate);
                }

                float alphaMax = Mathf.Acos(Mathf.Clamp(-bulgeR / (2f * R), -0.95f, 0f));
                for (int c = 0; c < 4; c++)
                {
                    float card = cardAngles[c];
                    Vector2 dir = Dir(card);
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    Vector2 center = dir * R;
                    int gateIdx = bulgeSegs / 2;
                    for (int s = 0; s < bulgeSegs; s++)
                    {
                        float a0 = Mathf.Lerp(-alphaMax, alphaMax, s / (float)bulgeSegs);
                        float a1 = Mathf.Lerp(-alphaMax, alphaMax, (s + 1) / (float)bulgeSegs);
                        float aMid = (a0 + a1) * 0.5f;
                        Vector2 p0 = center + (dir * Mathf.Cos(a0) + perp * Mathf.Sin(a0)) * bulgeR;
                        Vector2 p1 = center + (dir * Mathf.Cos(a1) + perp * Mathf.Sin(a1)) * bulgeR;
                        Vector2 outward = (dir * Mathf.Cos(aMid) + perp * Mathf.Sin(aMid)).normalized;
                        TryAddParadisWallSegment(p0, p1, outward, isGate: s == gateIdx);
                    }
                }
            }

            BuildTitanRingAndBulges(rSina, bSina, mainSegs: 36, bulgeSegs: 7);
            BuildTitanRingAndBulges(rRose, bRose, mainSegs: 56, bulgeSegs: 7);
            if (fullTier)
                BuildTitanRingAndBulges(rMaria, bMaria, mainSegs: 80, bulgeSegs: 7);

            // Step E: Pack ALL 12 Protruding Outlying Districts densely with Bavarian orange-red roofs, Clocktower HQs & Canal Streets!
            //         (Inside each walled bulge, the central cardinal avenue is already SAT-checked in roadSegs, so ignoreExternalCorridor=true!)
            void PopulateBulgeDistricts(float R, float bulgeR, float blockScale, int ringTier)
            {
                for (int c = 0; c < 4; c++)
                {
                    float card = cardAngles[c];
                    Vector2 dir = Dir(card);
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    float yawIn = YawInward(card);
                    Vector2 basePt = dir * (R + bulgeR * 0.42f);
                    float sideOff = 2.05f + UnitHalf * blockScale + 1.05f;

                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 pos = basePt + perp * (side * sideOff);
                        HistoricBlockKind kind;
                        if (ringTier == 1)
                        {
                            // Wall Sina districts (Ehrmich South, Stohess East, Orvud North, Yarckel West): Royal Baroque & Noble quarters!
                            kind = (c <= 1 && side < 0) ? HistoricBlockKind.ParadisMitrasPalacePlaza : HistoricBlockKind.ParadisBavarianTownQuarter;
                        }
                        else if (ringTier == 2)
                        {
                            // Wall Rose districts (Trost South with Canal + Garrison Clocktower HQ, Karanes East, Utopia North, Chlorba West!)
                            if (c == 0) kind = side < 0 ? HistoricBlockKind.ParadisCanalDistrict : HistoricBlockKind.ParadisGarrisonBarracks;
                            else if (c == 1 && side > 0) kind = HistoricBlockKind.ParadisGarrisonBarracks;
                            else kind = HistoricBlockKind.ParadisBavarianTownQuarter;
                        }
                        else
                        {
                            // Wall Maria outer spearheads (SHIGANSHINA South with Canal + Garrison Clocktower HQ + dense Bavarian roofs!)
                            if (c == 0) kind = side < 0 ? HistoricBlockKind.ParadisCanalDistrict : HistoricBlockKind.ParadisGarrisonBarracks;
                            else if (c == 2 && side < 0) kind = HistoricBlockKind.ParadisGarrisonBarracks;
                            else kind = HistoricBlockKind.ParadisBavarianTownQuarter;
                        }
                        if (!TryPlaceBlock(pos, kind, yawIn, blockScale, ignoreExternalCorridor: true))
                            TryPlaceBlock(dir * (R + bulgeR * 0.36f) + perp * (side * (sideOff - 0.35f)), kind, yawIn, blockScale * 0.90f, ignoreExternalCorridor: true);

                        // Inner-shoulder dense orange-red Bavarian houses tucked cleanly inside the curved cheeks of every bulge!
                        float shoulderScale = ringTier == 1 ? 0.56f : (ringTier == 2 ? 0.62f : 0.68f);
                        float shoulderSide = sideOff + UnitHalf * blockScale + UnitHalf * shoulderScale + 1.05f;
                        Vector2 shoulder = dir * (R + bulgeR * 0.23f) + perp * (side * shoulderSide);
                        TryPlaceBlock(shoulder, HistoricBlockKind.ParadisBavarianTownQuarter, yawIn, shoulderScale, ignoreExternalCorridor: true);
                    }
                }
            }

            PopulateBulgeDistricts(rSina, bSina, blockScale: 0.74f, ringTier: 1);
            PopulateBulgeDistricts(rRose, bRose, blockScale: 0.80f, ringTier: 2);
            if (fullTier)
                PopulateBulgeDistricts(rMaria, bMaria, blockScale: 0.86f, ringTier: 3);

            // Step F: Mitras Royal Capital Baroque Plazas right inside Wall Sina (North & South royal crescents!)
            TryPlaceBlock(new Vector2(-13.5f,  48.5f), HistoricBlockKind.ParadisMitrasPalacePlaza, 180f, 0.78f, ignoreExternalCorridor: true);
            TryPlaceBlock(new Vector2( 13.5f,  48.5f), HistoricBlockKind.ParadisMitrasPalacePlaza, 180f, 0.78f, ignoreExternalCorridor: true);
            TryPlaceBlock(new Vector2(-13.5f, -48.5f), HistoricBlockKind.ParadisBavarianTownQuarter, 0f, 0.78f, ignoreExternalCorridor: true);
            TryPlaceBlock(new Vector2( 13.5f, -48.5f), HistoricBlockKind.ParadisBavarianTownQuarter, 0f, 0.78f, ignoreExternalCorridor: true);

            // Step G: Pastoral Green Belt 1 (Between Wall Sina & Wall Rose — Noble Estates, Bavarian Towns & Windmills!)
            float rBelt1 = (rSina + rRose) * 0.5f + 3.0f; // ~86m
            for (int q = 0; q < 4; q++)
            {
                float qBase = q * Mathf.PI * 0.5f;
                float[] fracs = { 0.28f, 0.43f, 0.57f, 0.72f };
                for (int k = 0; k < fracs.Length; k++)
                {
                    float th = qBase + fracs[k] * Mathf.PI * 0.5f;
                    HistoricBlockKind kind = (k == 1 || k == 2)
                        ? (k == 1 ? HistoricBlockKind.ParadisWindmillPasture : HistoricBlockKind.ParadisBavarianTownQuarter)
                        : ((q + k) % 3 == 0 ? HistoricBlockKind.ParadisMitrasPalacePlaza : HistoricBlockKind.ParadisBavarianTownQuarter);
                    TryPlaceBlock(Dir(th) * rBelt1, kind, YawInward(th), 0.95f);
                }
            }

            // Step H: Vast Wall Maria Pastoral Green Belt 2 (Between Wall Rose & Wall Maria — Windmill Farmlands, Villages & Garrison Outposts!)
            if (fullTier)
            {
                float rBelt2 = (rRose + rMaria) * 0.5f + 2.5f; // ~132.5m
                for (int q = 0; q < 4; q++)
                {
                    float qBase = q * Mathf.PI * 0.5f;
                    float[] fracs = { 0.22f, 0.36f, 0.50f, 0.64f, 0.78f };
                    for (int k = 0; k < fracs.Length; k++)
                    {
                        float th = qBase + fracs[k] * Mathf.PI * 0.5f;
                        HistoricBlockKind kind = (k == 1 || k == 3)
                            ? HistoricBlockKind.ParadisWindmillPasture
                            : (k == 2 ? HistoricBlockKind.ParadisBavarianTownQuarter
                                : ((q == 3 && k == 0) ? HistoricBlockKind.ParadisGarrisonBarracks : HistoricBlockKind.ParadisWindmillPasture));
                        TryPlaceBlock(Dir(th) * rBelt2, kind, YawInward(th), 0.98f);
                    }
                }
            }
        }

        void TryAddParadisWallSegment(Vector2 p0, Vector2 p1, Vector2 outward, bool isGate)
        {
            Vector2 mid = (p0 + p1) * 0.5f;
            float len = Vector2.Distance(p0, p1);
            if (len < 3.0f) return;
            if (!IsDry(mid) && !IsDry(p0) && !IsDry(p1)) return;
            if (HitsInnerCore(mid, len * 0.42f, 1.5f, 0f, 0.5f)) return;
            if (!ClearOfNeighbors(mid, 28f)) return;
            if (!isGate && town.PointHitsExternalCorridor(mid, 4.2f)) isGate = true;

            float yaw = Mathf.Atan2(-outward.x, -outward.y) * Mathf.Rad2Deg;
            var loc = site.Offset(mid);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            var holder = TownDemoView.Child(wallsRoot, isGate ? $"巨墙铁门_{walls.Count + 1}" : $"帕拉迪巨墙_{walls.Count + 1}");
            walls.Add(new WallNode
            {
                Root = holder,
                Location = loc,
                A = p0,
                B = p1,
                Mid = mid,
                Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                YawDeg = yaw,
                Length = len,
                IsGate = isGate
            });
            wallSegs.Add(new Segment2D { A = p0, B = p1, HalfWidth = 1.45f });
        }

        // ================================================================ SHARED HISTORIC INFRASTRUCTURE HELPERS

        void BuildSegmentedCanal(float y, float xMin, float xMax, float width, List<float> bridgeXs)
        {
            bridgeXs.Sort();
            float cursor = xMin;
            for (int i = 0; i <= bridgeXs.Count; i++)
            {
                float segEnd = i < bridgeXs.Count ? bridgeXs[i] - 6.65f : xMax;
                if (segEnd - cursor >= 4.0f)
                    AddDryCanalRun(new Vector2(cursor, y), new Vector2(segEnd, y), width);
                if (i < bridgeXs.Count)
                    cursor = bridgeXs[i] + 6.65f;
            }
        }

        void AddDryCanalRun(Vector2 a, Vector2 b, float width)
        {
            float total = Vector2.Distance(a, b);
            int steps = Mathf.Max(2, Mathf.CeilToInt(total / 6.0f));
            bool active = false;
            Vector2 runStart = a;
            Vector2 lastDry = a;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                bool ok = IsDry(p) && !HitsInnerCore(p, width * 0.5f, 1.5f, 0f, 1.5f)
                    && ClearOfNeighbors(p, 32f);
                if (ok)
                {
                    if (!active) { runStart = p; active = true; }
                    lastDry = p;
                }
                else if (active)
                {
                    EmitCanalSegment(runStart, lastDry, width);
                    active = false;
                }
            }
            if (active) EmitCanalSegment(runStart, lastDry, width);
        }

        void EmitCanalSegment(Vector2 a, Vector2 b, float width)
        {
            float len = Vector2.Distance(a, b);
            if (len < 3.5f) return;
            Vector2 mid = (a + b) * 0.5f;
            Vector2 dir = (b - a) / len;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

            var holder = TownDemoView.Child(canalsRoot, $"漕河段_{canals.Count + 1}");
            canals.Add(new CanalNode
            {
                Root = holder,
                Location = site.Offset(mid),
                A = a,
                B = b,
                YawDeg = yaw,
                Width = width,
                Length = len
            });
            canalSegs.Add(new Segment2D { A = a, B = b, HalfWidth = width * 0.5f });
        }

        void PlaceCoastalHarborQuays(int maxQuays)
        {
            int placed = 0;
            const int rays = 48;
            for (int i = 0; i < rays && placed < maxQuays; i++)
            {
                float th = i * Mathf.PI * 2f / rays;
                Vector2 dir = Dir(th);
                float rIn = InnerClearRadiusAt(th) + 4f;
                // Walk outward along dry shoreline flanks to find land-to-sea transitions (checking both outward and flank sea)!
                for (float r = rIn; r <= 108f; r += 5f)
                {
                    Vector2 landPt = dir * r;
                    if (!IsDry(landPt)) break;
                    Vector2 seaDir = Vector2.zero;
                    if (town.SampleUrbanTerrain(landPt + dir * 10.5f) == UrbanTerrainKind.SeaWater)
                        seaDir = dir;
                    else
                    {
                        Vector2 perp = new Vector2(-dir.y, dir.x);
                        if (town.SampleUrbanTerrain(landPt + perp * 11.5f) == UrbanTerrainKind.SeaWater) seaDir = perp;
                        else if (town.SampleUrbanTerrain(landPt - perp * 11.5f) == UrbanTerrainKind.SeaWater) seaDir = -perp;
                    }
                    if (seaDir.sqrMagnitude > 0.5f)
                    {
                        float yaw = Mathf.Atan2(seaDir.x, seaDir.y) * Mathf.Rad2Deg;
                        if (TryPlaceBlock(landPt, HistoricBlockKind.HistoricHarborQuay, yaw, 0.98f, requireAllCornersDry: false))
                        {
                            placed++;
                            i += 4;
                            break;
                        }
                    }
                }
            }
        }

        void PlaceSuburbanHamletsOutsideGates((Vector2 GateOut, Vector2 SideDir)[] gates)
        {
            for (int i = 0; i < gates.Length; i++)
            {
                var (pt, side) = gates[i];
                for (int s = -1; s <= 1; s += 2)
                {
                    var pos = pt + side * (s * 12.5f);
                    TryPlaceBlock(pos, HistoricBlockKind.HistoricSuburbanHamlet, (i * 90f) + (s > 0 ? 0f : 180f), 0.94f);
                }
            }
        }

        // ================================================================ OUTER RAMPART BUILDERS

        void BuildRectilinearOuterWall(float halfX, float halfY, float gateAxisX, float gateAxisY)
        {
            // Expand/clamp rectangle cleanly to dry land and build 4 rectilinear curtain edges!
            var corners = new[]
            {
                new Vector2(-halfX, -halfY),
                new Vector2( halfX, -halfY),
                new Vector2( halfX,  halfY),
                new Vector2(-halfX,  halfY)
            };
            var gatePts = new[]
            {
                new Vector2(gateAxisX, -halfY),
                new Vector2(halfX, gateAxisY),
                new Vector2(gateAxisX, halfY),
                new Vector2(-halfX, gateAxisY)
            };
            // Store outer envelope radii for farmstead harmonization
            for (int i = 0; i < OuterRingSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OuterRingSamples;
                float cx = Mathf.Abs(Mathf.Cos(th)), sy = Mathf.Abs(Mathf.Sin(th));
                float rRect = Mathf.Min(cx > 1e-3f ? halfX / cx : 999f, sy > 1e-3f ? halfY / sy : 999f);
                outerWallRadii[i] = rRect;
            }

            for (int edge = 0; edge < 4; edge++)
            {
                Vector2 a = corners[edge];
                Vector2 b = corners[(edge + 1) % 4];
                Vector2 diff = b - a;
                float edgeLen = diff.magnitude;
                Vector2 dir = diff / edgeLen;
                // Outward normal for CCW loop: (dir.y, -dir.x)
                Vector2 outward = new Vector2(dir.y, -dir.x);
                int segs = Mathf.Max(4, Mathf.RoundToInt(edgeLen / 12.0f));
                float segLen = edgeLen / segs;

                for (int s = 0; s < segs; s++)
                {
                    Vector2 p0 = a + dir * (s * segLen);
                    Vector2 p1 = a + dir * ((s + 1) * segLen);
                    Vector2 mid = (p0 + p1) * 0.5f;
                    bool isGate = Vector2.Distance(mid, gatePts[edge]) < segLen * 0.65f;
                    TryAddOuterWallSegment(p0, p1, outward, isGate);
                }
            }
            PruneOrphanWallStubs();
        }

        void BuildCircularOuterWall(float radius, int segments, float[] gateAnglesDeg)
        {
            for (int i = 0; i < OuterRingSamples; i++) outerWallRadii[i] = radius;
            EmitPolygonOuterWall(segments, th => radius, gateAnglesDeg);
        }

        void BuildOrganicOuterWall(float baseRadius, float radialModAmp, float[] gateAnglesDeg, float? explicitPhase = null)
        {
            float p1 = explicitPhase ?? (Rand() * Mathf.PI * 2f);
            float p2 = explicitPhase.HasValue ? -explicitPhase.Value : (Rand() * Mathf.PI * 2f);
            // Sample dry terrain limit around 360° so the wall hugs coastlines, rivers & cliffs naturally!
            for (int i = 0; i < OuterRingSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OuterRingSamples;
                float organic = baseRadius * (1f + radialModAmp * Mathf.Sin(th * 2f + p1) + radialModAmp * 0.50f * Mathf.Cos(th * 3f + p2));
                float dryLimit = SampleDryReach(th, InnerClearRadiusAt(th) + 12f, organic + 4f);
                outerWallRadii[i] = Mathf.Clamp(dryLimit - 6.5f, InnerClearRadiusAt(th) + 10f, organic);
            }
            // Smooth outer wall radii twice for graceful historical curves
            var tmp = new float[OuterRingSamples];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < OuterRingSamples; i++)
                {
                    float prev = outerWallRadii[(i + OuterRingSamples - 1) % OuterRingSamples];
                    float next = outerWallRadii[(i + 1) % OuterRingSamples];
                    tmp[i] = prev * 0.25f + outerWallRadii[i] * 0.5f + next * 0.25f;
                }
                Array.Copy(tmp, outerWallRadii, OuterRingSamples);
            }

            int segs = Mathf.Clamp(Mathf.RoundToInt((2f * Mathf.PI * baseRadius) / 12.2f), 28, 56);
            EmitPolygonOuterWall(segs, th => SampleOuterWallRadius(th), gateAnglesDeg);
        }

        void EmitPolygonOuterWall(int segments, Func<float, float> radiusAt, float[] gateAnglesDeg)
        {
            float dTh = Mathf.PI * 2f / segments;
            var usedGates = new HashSet<int>();
            for (int i = 0; i < segments; i++)
            {
                float th0 = i * dTh;
                float th1 = (i + 1) * dTh;
                float thMid = (th0 + th1) * 0.5f;
                Vector2 p0 = Dir(th0) * radiusAt(th0);
                Vector2 p1 = Dir(th1) * radiusAt(th1);
                Vector2 mid = (p0 + p1) * 0.5f;
                Vector2 outward = mid.normalized;

                bool isGate = false;
                if (gateAnglesDeg != null)
                {
                    float midDeg = thMid * Mathf.Rad2Deg;
                    for (int g = 0; g < gateAnglesDeg.Length; g++)
                    {
                        if (usedGates.Contains(g)) continue;
                        if (Mathf.Abs(Mathf.DeltaAngle(midDeg, gateAnglesDeg[g])) <= dTh * Mathf.Rad2Deg * 0.58f)
                        {
                            isGate = true;
                            usedGates.Add(g);
                            break;
                        }
                    }
                }
                TryAddOuterWallSegment(p0, p1, outward, isGate);
            }
            PruneOrphanWallStubs();
        }

        bool HasBlockInsideWallSector(Vector2 wallMid, Vector2 outward)
        {
            // Prevent floating coastal/beach wall fragments across empty terrain sectors that contain zero outer historic blocks!
            float wallR = wallMid.magnitude;
            float wallAng = Mathf.Atan2(wallMid.y, wallMid.x) * Mathf.Rad2Deg;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.Kind == HistoricBlockKind.HistoricSuburbanHamlet || b.Kind == HistoricBlockKind.HistoricHarborQuay) continue;
                float br = b.LocalPos.magnitude;
                if (br > wallR + 6f) continue;
                float bAng = Mathf.Atan2(b.LocalPos.y, b.LocalPos.x) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(wallAng, bAng)) <= 22f && Vector2.Distance(b.LocalPos, wallMid) <= 46f)
                    return true;
            }
            return false;
        }

        void PruneOrphanWallStubs()
        {
            // Eliminate isolated 1-2 segment floating outer wall stubs (e.g. narrow sandy beach slivers)
            if (walls.Count < 3) return;
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = walls.Count - 1; i >= 0; i--)
                {
                    var w = walls[i];
                    int deg = 0;
                    for (int j = 0; j < walls.Count; j++)
                    {
                        if (i == j) continue;
                        var o = walls[j];
                        if ((w.A - o.B).sqrMagnitude < 4.5f * 4.5f || (w.B - o.A).sqrMagnitude < 4.5f * 4.5f
                            || (w.A - o.A).sqrMagnitude < 4.5f * 4.5f || (w.B - o.B).sqrMagnitude < 4.5f * 4.5f)
                            deg++;
                    }
                    // Delete completely isolated single segments (0 neighbors)
                    if (deg == 0)
                    {
                        if (w.Root) { w.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(w.Root.gameObject); }
                        walls.RemoveAt(i);
                        if (i < wallSegs.Count) wallSegs.RemoveAt(i);
                        changed = true;
                    }
                }
            }
        }

        void TryAddOuterWallSegment(Vector2 p0, Vector2 p1, Vector2 outward, bool isGate)
        {
            Vector2 mid = (p0 + p1) * 0.5f;
            float len = Vector2.Distance(p0, p1);
            if (len < 4f) return;
            if (!IsDry(mid) || !IsDry(p0) || !IsDry(p1)) return;
            // Never place a land rampart + water moat on an ocean beach directly facing sea water!
            if (town.SampleUrbanTerrain(mid + outward * 7.5f) == UrbanTerrainKind.SeaWater
                || town.SampleUrbanTerrain(mid + outward * 4.0f) == UrbanTerrainKind.SeaWater)
                return;
            if (!HasBlockInsideWallSector(mid, outward)) return;
            if (HitsInnerCore(mid, len * 0.45f, 2.2f, 0f, 2.2f)) return;
            if (!ClearOfNeighbors(mid, 30f)) return;
            // Never place an outer wall on top of a protected coastal farmstead!
            for (int f = 0; f < protectedFarms.Count; f++)
            {
                float pr = protectedFarms[f].Rad;
                if (ObbOverlapsSeg(protectedFarms[f].Pos, pr, pr, 0f, p0, p1, 3.2f, 0.35f))
                    return;
            }
            // Never block an already-placed block or canal with a wall!
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (ObbOverlapsSeg(b.LocalPos, b.HalfX, b.HalfZ, b.YawDeg, p0, p1, 2.2f, 0.35f))
                    return;
            }
            for (int c = 0; c < canalSegs.Count; c++)
            {
                if (ObbOverlapsSeg(mid, len * 0.5f, 1.5f, Mathf.Atan2(-outward.x, -outward.y) * Mathf.Rad2Deg,
                    canalSegs[c].A, canalSegs[c].B, canalSegs[c].HalfWidth, 0.3f))
                    return;
            }

            // Whenever a regional post road crosses this outer wall segment, automatically cut a monumental City Gate!
            if (!isGate && town.PointHitsExternalCorridor(mid, 4.4f))
                isGate = true;

            // Wall mesh spans X in [-6..+6], faces outward toward -Z -> +Z points INWARD (-outward)
            float yaw = Mathf.Atan2(-outward.x, -outward.y) * Mathf.Rad2Deg;
            var loc = site.Offset(mid);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            var holder = TownDemoView.Child(wallsRoot, isGate ? $"外郭城门_{walls.Count + 1}" : $"外郭城垣_{walls.Count + 1}");
            walls.Add(new WallNode
            {
                Root = holder,
                Location = loc,
                A = p0,
                B = p1,
                Mid = mid,
                Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                YawDeg = yaw,
                Length = len,
                IsGate = isGate
            });
            wallSegs.Add(new Segment2D { A = p0, B = p1, HalfWidth = 1.65f });
        }

        // ================================================================ ROAD HELPERS

        void AddDryRoadRun(Vector2 a, Vector2 b, float halfWidth, bool checkInnerCore)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(2, Mathf.CeilToInt(dist / 6.0f));
            var run = new List<Vector2>();
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                bool ok = IsDry(p) && ClearOfNeighbors(p, 30f)
                    && (!checkInnerCore || !HitsInnerCore(p, halfWidth, halfWidth, 0f, 0.5f));
                if (ok)
                {
                    run.Add(p);
                }
                else
                {
                    EmitRoadPolyline(run, halfWidth);
                    run.Clear();
                }
            }
            EmitRoadPolyline(run, halfWidth);
        }

        void AddClippedGridRoad(Vector2 a, Vector2 b, float halfWidth)
        {
            AddDryRoadRun(a, b, halfWidth, checkInnerCore: true);
        }

        void AddCircularRingRoad(float radius, float halfWidth, int segments)
        {
            AddOrganicRingRoad(radius, 0f, 0f, halfWidth, segments);
        }

        void AddOrganicRingRoad(float baseRadius, float amp, float phase, float halfWidth, int segments)
        {
            var run = new List<Vector2>();
            for (int i = 0; i <= segments; i++)
            {
                float th = i * Mathf.PI * 2f / segments;
                float r = baseRadius * (1f + amp * Mathf.Sin(th * 2f + phase) + amp * 0.5f * Mathf.Cos(th * 3f - phase));
                Vector2 p = Dir(th) * r;
                bool ok = IsDry(p) && ClearOfNeighbors(p, 30f) && !HitsInnerCore(p, halfWidth, halfWidth, 0f, 1.5f);
                if (ok) run.Add(p);
                else { EmitRoadPolyline(run, halfWidth); run.Clear(); }
            }
            EmitRoadPolyline(run, halfWidth);
        }

        void EmitRoadPolyline(List<Vector2> pts, float halfWidth)
        {
            if (pts.Count < 2) return;
            var arr = pts.ToArray();
            var road = new TownMapRoad(roadsRoot, world, Array.ConvertAll(arr, site.Offset), angle, halfWidth * tilesPerMetre);
            road.SetDistrict(TownDistrict.MainStreet);
            road.SetSurfaceStyle(TownMapRoad.SurfaceStyle.Historic);
            roads.Add(road);
            for (int i = 1; i < arr.Length; i++)
                roadSegs.Add(new Segment2D { A = arr[i - 1], B = arr[i], HalfWidth = halfWidth });
        }

        // ================================================================ BLOCK PLACEMENT & EXACT 2D SAT

        bool TryPlaceBlock(Vector2 pos, HistoricBlockKind kind, float yawDeg, float scale, bool requireAllCornersDry = true, bool ignoreExternalCorridor = false)
        {
            float hx = UnitHalf * scale;
            float hz = UnitHalf * scale;
            if (!CanPlaceBlock(pos, hx, hz, yawDeg, requireAllCornersDry, ignoreExternalCorridor)) return false;
            return PlaceBlockUnchecked(pos, kind, yawDeg, scale, hx, hz);
        }

        bool PlaceBlockUnchecked(Vector2 pos, HistoricBlockKind kind, float yawDeg, float scale, float hx, float hz)
        {
            var loc = site.Offset(pos);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            var holder = TownDemoView.Child(blocksRoot, $"{kind}_{blocks.Count + 1}");
            blocks.Add(new BlockNode
            {
                Root = holder,
                Location = loc,
                LocalPos = pos,
                Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                YawDeg = yawDeg,
                HalfX = hx,
                HalfZ = hz,
                ScaleMul = Vector3.one * scale,
                Kind = kind
            });
            return true;
        }

        bool CanPlaceBlock(Vector2 pos, float hx, float hz, float yawDeg, bool requireAllCornersDry = true, bool ignoreExternalCorridor = false)
        {
            if (requireAllCornersDry)
            {
                if (!IsObbDry(pos, hx, hz, yawDeg)) return false;
            }
            else if (!IsDry(pos))
            {
                return false;
            }
            if (HitsInnerCore(pos, hx, hz, yawDeg, extraBuffer: 1.0f)) return false;
            if (!ClearOfNeighbors(pos, 34f)) return false;
            if (!ignoreExternalCorridor && town.PointHitsExternalCorridor(pos, Mathf.Max(hx, hz) + 1.8f)) return false;

            // Clear of unmovable coastal farmsteads
            float rad = Mathf.Max(hx, hz);
            for (int i = 0; i < protectedFarms.Count; i++)
            {
                float d = rad + protectedFarms[i].Rad;
                if ((pos - protectedFarms[i].Pos).sqrMagnitude < d * d) return false;
            }

            // Exact 2D SAT against all placed blocks, roads, canals & outer walls!
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (ObbOverlapsObb(pos, hx, hz, yawDeg, b.LocalPos, b.HalfX, b.HalfZ, b.YawDeg, 0.70f))
                    return false;
            }
            for (int i = 0; i < roadSegs.Count; i++)
            {
                var s = roadSegs[i];
                if (ObbOverlapsSeg(pos, hx, hz, yawDeg, s.A, s.B, s.HalfWidth, 0.55f))
                    return false;
            }
            for (int i = 0; i < canalSegs.Count; i++)
            {
                var s = canalSegs[i];
                if (ObbOverlapsSeg(pos, hx, hz, yawDeg, s.A, s.B, s.HalfWidth, 0.65f))
                    return false;
            }
            for (int i = 0; i < wallSegs.Count; i++)
            {
                var s = wallSegs[i];
                if (ObbOverlapsSeg(pos, hx, hz, yawDeg, s.A, s.B, s.HalfWidth, 0.75f))
                    return false;
            }
            return true;
        }

        static void ObbAxes(float yawDeg, out Vector2 axX, out Vector2 axZ)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            float s = Mathf.Sin(rad), c = Mathf.Cos(rad);
            // Exact match to Unity Quaternion.Euler(0, yawDeg, 0) where +X = East, +Z = North
            axX = new Vector2(c, -s);
            axZ = new Vector2(s, c);
        }

        static bool ObbOverlapsObb(Vector2 pA, float hxA, float hzA, float yawA,
            Vector2 pB, float hxB, float hzB, float yawB, float margin)
        {
            float maxR = Mathf.Sqrt(hxA * hxA + hzA * hzA) + Mathf.Sqrt(hxB * hxB + hzB * hzB) + Mathf.Max(0f, margin);
            Vector2 d = pB - pA;
            if (d.sqrMagnitude > maxR * maxR) return false;

            float ax = hxA + margin * 0.5f, az = hzA + margin * 0.5f;
            float bx = hxB + margin * 0.5f, bz = hzB + margin * 0.5f;
            if (ax <= 0f || az <= 0f || bx <= 0f || bz <= 0f) return false;

            ObbAxes(yawA, out var aX, out var aZ);
            ObbAxes(yawB, out var bX, out var bZ);

            return !Separated(d, aX, aX, aZ, ax, az, bX, bZ, bx, bz)
                && !Separated(d, aZ, aX, aZ, ax, az, bX, bZ, bx, bz)
                && !Separated(d, bX, aX, aZ, ax, az, bX, bZ, bx, bz)
                && !Separated(d, bZ, aX, aZ, ax, az, bX, bZ, bx, bz);
        }

        static bool Separated(Vector2 d, Vector2 axis,
            Vector2 aX, Vector2 aZ, float hxA, float hzA,
            Vector2 bX, Vector2 bZ, float hxB, float hzB)
        {
            float dist = Mathf.Abs(Vector2.Dot(d, axis));
            float rA = hxA * Mathf.Abs(Vector2.Dot(aX, axis)) + hzA * Mathf.Abs(Vector2.Dot(aZ, axis));
            float rB = hxB * Mathf.Abs(Vector2.Dot(bX, axis)) + hzB * Mathf.Abs(Vector2.Dot(bZ, axis));
            return dist >= rA + rB;
        }

        static bool ObbOverlapsSeg(Vector2 p, float hx, float hz, float yawDeg,
            Vector2 segA, Vector2 segB, float segHalfW, float margin)
        {
            Vector2 diff = segB - segA;
            float len = diff.magnitude;
            if (len < 1e-3f) return false;
            Vector2 mid = (segA + segB) * 0.5f;
            float segYaw = Mathf.Atan2(diff.x, diff.y) * Mathf.Rad2Deg;
            return ObbOverlapsObb(p, hx, hz, yawDeg, mid, segHalfW, len * 0.5f, segYaw, margin);
        }

        // ================================================================ TERRAIN & INNER CORE CLEARANCE

        float InnerClearRadiusAt(float th)
        {
            TownFortifications active = town.FortificationLayout;
            if (town.UrbanExpansionTier >= 2 && town.ExpansionRings != null && town.ExpansionRings.Length >= 2)
                active = town.ExpansionRings[1].Layout;
            else if (town.UrbanExpansionTier >= 1 && town.ExpansionRings != null && town.ExpansionRings.Length >= 1)
                active = town.ExpansionRings[0].Layout;
            return (active != null ? active.RadiusAt(th) : 34f) + 7.6f;
        }

        bool HitsInnerCore(Vector2 pos, float hx, float hz, float yawDeg, float extraBuffer)
        {
            ObbAxes(yawDeg, out var axX, out var axZ);
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector2 c = pos + axX * (sx * hx) + axZ * (sz * hz);
                float r = c.magnitude;
                if (r < InnerClearRadiusAt(Mathf.Atan2(c.y, c.x)) + extraBuffer) return true;
            }
            float rc = pos.magnitude;
            return rc < InnerClearRadiusAt(Mathf.Atan2(pos.y, pos.x)) + extraBuffer;
        }

        bool IsDry(Vector2 local)
        {
            if (town.TerrainProbeOverride != null)
                return town.TerrainProbeOverride(local) == UrbanTerrainKind.DryFlat;
            var p = site.Offset(local);
            var pt = new FlatSeaPoint(PlanetCoordinateSystem.NearestOffset(p.Longitude, PlanetCoordinateSystem.Tau) * (180.0 / Math.PI),
                Math.Max(-90.0, Math.Min(90.0, p.Latitude * (180.0 / Math.PI))));
            if (FlatGeographicSurface.WaterAt(world, pt) != WaterKind.Land) return false;
            return town.SampleUrbanTerrain(local) == UrbanTerrainKind.DryFlat;
        }

        bool IsCellDry(Vector2 center, float hw, float hh) =>
            IsDry(center)
            && IsDry(center + new Vector2(hw, hh)) && IsDry(center + new Vector2(-hw, hh))
            && IsDry(center + new Vector2(hw, -hh)) && IsDry(center + new Vector2(-hw, -hh));

        bool IsObbDry(Vector2 center, float hx, float hz, float yawDeg)
        {
            if (!IsDry(center)) return false;
            ObbAxes(yawDeg, out var axX, out var axZ);
            return IsDry(center + axX * hx + axZ * hz)
                && IsDry(center - axX * hx + axZ * hz)
                && IsDry(center + axX * hx - axZ * hz)
                && IsDry(center - axX * hx - axZ * hz);
        }

        float SampleDryReach(float th, float rMin, float rMax)
        {
            Vector2 d = Dir(th);
            float last = rMin;
            for (float r = rMin; r <= rMax; r += 6f)
            {
                if (!IsDry(d * r)) return last;
                last = r;
            }
            return rMax;
        }

        float SampleOuterWallRadius(float th)
        {
            float u = Mathf.Repeat(th, Mathf.PI * 2f) / (Mathf.PI * 2f) * OuterRingSamples;
            int i0 = Mathf.FloorToInt(u) % OuterRingSamples;
            int i1 = (i0 + 1) % OuterRingSamples;
            return Mathf.Lerp(outerWallRadii[i0], outerWallRadii[i1], u - Mathf.Floor(u));
        }

        int CountDryOuterRays(float probeR)
        {
            int hits = 0;
            for (int i = 0; i < 16; i++)
                if (IsDry(Dir(i * Mathf.PI * 2f / 16f) * probeR)) hits++;
            return hits;
        }

        bool ClearOfNeighbors(Vector2 pos, float minClearance)
        {
            var neighbors = town.NeighborOffsetsMetres;
            if (neighbors != null)
            {
                float sq = minClearance * minClearance;
                for (int i = 0; i < neighbors.Length; i++)
                    if ((pos - neighbors[i]).sqrMagnitude < sq) return false;
            }
            var villages = town.NeighborVillagesMetres;
            if (villages != null)
            {
                float sq = 32f * 32f;
                for (int i = 0; i < villages.Length; i++)
                    if ((pos - villages[i].Offset).sqrMagnitude < sq) return false;
            }
            return true;
        }

        // ================================================================ FARMSTEAD HARMONIZATION & TELEMETRY

        void PrepareFarmsteadClearance()
        {
            protectedFarms.Clear();
            var farms = town.Farmsteads;
            if (farms == null || farms.Length == 0) return;

            float approxOuter = town.UrbanExpansionTier >= 2 ? 124f : 86f;
            for (int i = 0; i < farms.Length; i++)
            {
                var f = farms[i];
                if (!f.Dry) continue;
                Vector2 dir = f.Field.sqrMagnitude > 1f ? f.Field.normalized : Vector2.right;
                float rShift = approxOuter + 12.5f;
                // If this farmstead CANNOT relocate outside the historic outer wall (e.g. narrow coastal peninsula),
                // keep it protected in place so no historic ward ever clips onto it!
                if (!IsCellDry(dir * rShift, 5.5f, 5.5f))
                {
                    float rad = Mathf.Max(f.FieldWidth, f.FieldDepth) * 0.55f + 2.5f;
                    protectedFarms.Add((f.Field, rad));
                    protectedFarms.Add((f.House, 4.2f));
                }
            }
        }

        void PublishTelemetryAndHarmonizeFarms()
        {
            int landmarks = 0, bridges = 0, harbors = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                switch (blocks[i].Kind)
                {
                    case HistoricBlockKind.TangGrandMarket:
                    case HistoricBlockKind.TangBuddhistPagodaWard:
                    case HistoricBlockKind.TangImperialGardenPond:
                    case HistoricBlockKind.SongWaziTheaterQuarter:
                    case HistoricBlockKind.ByzantineDomedBasilica:
                    case HistoricBlockKind.ByzantineHippodrome:
                    case HistoricBlockKind.ByzantineImperialForum:
                    case HistoricBlockKind.AbbasidGreatMosque:
                    case HistoricBlockKind.EuroGothicCathedral:
                    case HistoricBlockKind.EuroMarketSquare:
                    case HistoricBlockKind.EuroStoneKeepCitadel:
                    case HistoricBlockKind.ParadisMitrasPalacePlaza:
                    case HistoricBlockKind.ParadisGarrisonBarracks:
                        landmarks++;
                        break;
                    case HistoricBlockKind.SongRainbowArchBridge:
                        bridges++;
                        landmarks++;
                        break;
                    case HistoricBlockKind.HistoricHarborQuay:
                        harbors++;
                        break;
                }
            }

            town.HistoricWardCount = blocks.Count;
            town.HistoricLandmarkCount = landmarks;
            town.HistoricCanalBridgeCount = bridges;
            town.HistoricHarborQuayCount = harbors;
            town.HistoricOuterWallCount = walls.Count;
            town.HistoricOuterCityAreaSqM = blocks.Count * (TownArchitecture.HistoricUnitSize * TownArchitecture.HistoricUnitSize) * 1.45f;

            var copy = new float[OuterRingSamples];
            Array.Copy(outerWallRadii, copy, OuterRingSamples);
            town.HistoricOuterWallRadii = copy;

            // Gently move ANY active farmstead lying inside or overlapping the newly built historic city/walls/canals
            // cleanly outside the outer rampart with exact zero-overlap verification!
            var farms = town.Farmsteads;
            if (farms != null && farms.Length > 0 && blocks.Count > 0)
            {
                bool shiftedAny = false;
                var placedFarms = new List<(Vector2 Pos, float Rad)>(farms.Length);
                for (int i = 0; i < farms.Length; i++)
                {
                    var f = farms[i];
                    if (!f.Dry || f.Field.sqrMagnitude < 1f) continue;
                    float th = Mathf.Atan2(f.Field.y, f.Field.x);
                    float outerR = SampleOuterWallRadius(th);
                    float fRad = Mathf.Max(f.FieldWidth, f.FieldDepth) * 0.52f;
                    bool overlapsCity = FarmOverlapsHistoricCity(f.Field, f.House, f.FieldWidth, f.FieldDepth, margin: 0.60f);
                    bool insideCity = outerR > 45f && f.Field.magnitude < outerR + 7.5f;

                    if (overlapsCity || insideCity)
                    {
                        // Find the true maximum radial reach of ALL blocks & walls in this angular sector (±18°)
                        float sectorMaxR = Mathf.Max(outerR, 45f);
                        float thDeg = th * Mathf.Rad2Deg;
                        for (int b = 0; b < blocks.Count; b++)
                        {
                            float bAng = Mathf.Atan2(blocks[b].LocalPos.y, blocks[b].LocalPos.x) * Mathf.Rad2Deg;
                            if (Mathf.Abs(Mathf.DeltaAngle(thDeg, bAng)) <= 18f)
                            {
                                float br = blocks[b].LocalPos.magnitude + Mathf.Max(blocks[b].HalfX, blocks[b].HalfZ) * 1.42f;
                                if (br > sectorMaxR) sectorMaxR = br;
                            }
                        }

                        bool relocated = false;
                        float[] extraRs = { 10.5f, 18.0f, 26.0f, 34.0f, 44.0f };
                        float[] angShifts = { 0f, 8f, -8f, 16f, -16f, 24f, -24f };
                        Vector2 houseOffset = f.House - f.Field;
                        for (int ai = 0; ai < angShifts.Length && !relocated; ai++)
                        {
                            float candTh = th + angShifts[ai] * Mathf.Deg2Rad;
                            Vector2 dir = Dir(candTh);
                            for (int ri = 0; ri < extraRs.Length && !relocated; ri++)
                            {
                                float targetHouseR = sectorMaxR + extraRs[ri];
                                float targetFieldR = targetHouseR + 2.2f + f.FieldDepth * 0.5f;
                                Vector2 newField = dir * targetFieldR;
                                Vector2 newHouse = dir * targetHouseR + (houseOffset - dir * Vector2.Dot(houseOffset, dir)) * 0.5f;
                                if (!IsCellDry(newField, f.FieldWidth * 0.45f, f.FieldDepth * 0.45f) || !IsDry(newHouse)) continue;
                                if (!ClearOfNeighbors(newField, 28f)) continue;
                                if (town.PointHitsExternalCorridor(newField, fRad + 1.5f)) continue;
                                if (FarmOverlapsHistoricCity(newField, newHouse, f.FieldWidth, f.FieldDepth, margin: 0.85f)) continue;
                                bool hitOtherFarm = false;
                                for (int pf = 0; pf < placedFarms.Count; pf++)
                                {
                                    float minD = fRad + placedFarms[pf].Rad + 1.5f;
                                    if ((newField - placedFarms[pf].Pos).sqrMagnitude < minD * minD) { hitOtherFarm = true; break; }
                                }
                                if (hitOtherFarm) continue;

                                f.Field = newField;
                                f.House = newHouse;
                                f.LaneJoin = dir * (sectorMaxR + 6.0f);
                                f.SpurPoints = new[] { f.LaneJoin, f.House };
                                shiftedAny = true;
                                relocated = true;
                            }
                        }
                    }
                    placedFarms.Add((f.Field, fRad));
                }
                if (shiftedAny) town.HistoricFarmShiftRevision++;
            }
        }

        // ================================================================ SMALL UTILITIES

        static int PickNearestCell(List<Vector2> cells, HashSet<int> used, Vector2 target)
        {
            int best = -1;
            float bestSq = float.MaxValue;
            for (int i = 0; i < cells.Count; i++)
            {
                if (used.Contains(i)) continue;
                float sq = (cells[i] - target).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        static Vector2 Dir(float rad) => new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        static float YawInward(float th) => Mathf.Atan2(-Mathf.Cos(th), -Mathf.Sin(th)) * Mathf.Rad2Deg;

        static void Show(GameObject obj, bool visible)
        {
            if (obj && obj.activeSelf != visible) obj.SetActive(visible);
        }

        void Hide()
        {
            if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        void ClearVisuals()
        {
            for (int i = 0; i < roads.Count; i++) roads[i]?.Dispose();
            roads.Clear();
            blocks.Clear();
            walls.Clear();
            canals.Clear();
            roadSegs.Clear();
            canalSegs.Clear();
            wallSegs.Clear();
            protectedFarms.Clear();
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
                root = roadsRoot = canalsRoot = blocksRoot = wallsRoot = null;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearVisuals();
            town.ClearHistoricTelemetry();
        }
    }
}
