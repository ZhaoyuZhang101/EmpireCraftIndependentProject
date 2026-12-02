using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Renders Cities: Skylines-style outward urban growth around the historic Era 1 core:
    ///   - Ring 2 (Middle Expansion) & Ring 3 (Grand Outer Metropolis) boulevards & radial avenues
    ///   - 64 progressively constructed zoned buildings with scaffolding & regional/compact/detailed LOD
    ///   - Era 2 & Era 3 concentric city wall rings with section-by-section construction, animated gates,
    ///     and 4 corner bastion towers per ring (both detailed close-up & fast 4-side regional LOD).
    /// </summary>
    internal sealed class TownExpansionView : IDisposable
    {
        sealed class LotNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector3 Radial;
            public Quaternion Yaw;
            public GameObject Regional, Compact, Detailed, Scaffold, Glow;
            public TownBuildingShadows.Caster BuildingShadow, ScaffoldShadow;
            public float LastProgress = -1f, LastBlend = -1f, LastScale = -1f;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        sealed class WallAnchor
        {
            public Transform Root;
            public GameObject Body, GateDoors;
            public PlanetLocation Location;
            public Vector3 Radial;
            public Quaternion Yaw;
            public FlatScrollNavigator Chart;
            public int Revision;
            public bool Placed;
            public float Progress = -1f;
            public bool LastGateClosed;
            public bool LastDoorSimple;
            public bool HasPier;
            public TownBuildingShadows.Caster BodyShadow, DoorShadow;
        }

        sealed class RingVisual
        {
            public Transform Root, LocalRoot, RegionalRoot, CornerRoot;
            public readonly WallAnchor[] Sections = new WallAnchor[TownFortifications.SectionCount];
            public readonly WallAnchor[] Sides = new WallAnchor[TownFortifications.Sides];
            public readonly WallAnchor[] Corners = new WallAnchor[TownFortifications.Sides];
            public GameObject Scaffold;
            public TownBuildingShadows.Caster ScaffoldShadow;
            public int ScaffoldSection = -1;
        }

        readonly Transform parent;
        readonly TownSettlement town;
        readonly WorldData world;
        readonly float angle, tilesPerMetre;
        readonly TownFarmsteadView farmsteads;
        TownSite site;

        Transform root, lotsRoot, wallsRoot;
        readonly List<TownMapRoad> expansionStreets = new List<TownMapRoad>();
        int builtStreetTier;
        int builtLayoutGeneration = -1;
        int builtClearanceRev = -1;
        bool builtModern;
        LotNode[] lotNodes;
        LotNode[] reclaimedNodes;
        RingVisual[] ringVisuals;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;
        bool disposed;

        internal int ActiveFarmCount => farmsteads?.ActiveFarmCount ?? 0;
        internal int VisibleFarmerCount => farmsteads?.VisibleFarmerCount ?? 0;
        internal int ModernBodiesDrawn { get; private set; }

        internal TownExpansionView(Transform parent, TownSettlement town, TownSite site, WorldData world)
        {
            this.parent = parent;
            this.town = town;
            this.site = site;
            this.world = world;
            angle = Mathf.PI * 2f / world.Width;
            tilesPerMetre = site.Scale / angle;
            farmsteads = new TownFarmsteadView(parent, town, site, world);
        }

        internal void Rebind(TownSite next)
        {
            if (site.ArchitectureFamily != next.ArchitectureFamily) ResetVisuals();
            site = next;
            farmsteads.Rebind(next);
        }

        internal void Refresh(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            ModernBodiesDrawn = 0;
            if (disposed || town.Village || town.UrbanExpansionTier <= 0)
            {
                if (builtStreetTier > 0) ResetVisuals();
                else if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                farmsteads.Refresh(nav, detailed, shadows);
                return;
            }
            if (builtStreetTier > town.UrbanExpansionTier) ResetVisuals();
            town.EnsureExpansionSurvey();
            // Organic ring outlines / parcels were re-fitted to terrain: rebuild every anchor & road from scratch.
            if (builtLayoutGeneration != town.ExpansionLayoutGeneration)
            {
                if (root) ResetVisuals();
                builtLayoutGeneration = town.ExpansionLayoutGeneration;
            }
            // Entering (or leaving) the modern metropolis age rebuilds every parcel & street surface.
            bool modernNow = town.IsModernMetropolis;
            if (modernNow != builtModern)
            {
                if (root) ResetVisuals();
                builtModern = modernNow;
            }

            if (!root)
            {
                root = TownDemoView.Child(parent, "城区扩建");
                lotsRoot = TownDemoView.Child(root, "外环街区");
                wallsRoot = TownDemoView.Child(root, "历代外城墙");
                lotNodes = new LotNode[town.ExpansionLots.Length];
                reclaimedNodes = new LotNode[town.ReclaimedLots.Length];
                ringVisuals = new RingVisual[town.ExpansionRings.Length];
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            town.EnsureExpansionSurvey();
            SyncStreets(nav);

            var frame = parent.localToWorldMatrix;
            bool frameChanged = lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas;
            if (frameChanged)
            {
                if (lotNodes != null)
                    foreach (var n in lotNodes) if (n != null) n.SurfaceRevision = -1;
                if (reclaimedNodes != null)
                    foreach (var n in reclaimedNodes) if (n != null) n.SurfaceRevision = -1;
                if (ringVisuals != null)
                {
                    foreach (var rv in ringVisuals)
                    {
                        if (rv == null) continue;
                        foreach (var a in rv.Sections) if (a != null) a.Chart = null;
                        foreach (var a in rv.Sides) if (a != null) a.Chart = null;
                        foreach (var a in rv.Corners) if (a != null) a.Chart = null;
                    }
                }
                lastChart = nav;
                lastFrame = frame;
            }

            RefreshLots(nav, detailed, shadows);
            RefreshReclaimedLots(nav, detailed, shadows);
            RefreshWallRings(nav, detailed, shadows);
            farmsteads.Refresh(nav, detailed, shadows);
        }

        void SyncStreets(FlatScrollNavigator nav)
        {
            if (builtModern && builtClearanceRev != town.ModernWallClearanceRevision)
            {
                foreach (var r in expansionStreets) r.Dispose();
                expansionStreets.Clear();
                builtStreetTier = 0;
                builtClearanceRev = town.ModernWallClearanceRevision;
            }
            var all = town.ActiveCrowdStreets();
            int coreCount = town.CoreStreetsForPresentation().Length;
            int targetCount = Math.Max(0, all.Length - coreCount);
            if (builtStreetTier < town.UrbanExpansionTier || (!builtModern && expansionStreets.Count < targetCount))
            {
                foreach (var r in expansionStreets) r.Dispose();
                expansionStreets.Clear();
                for (int i = 0; i < targetCount; i++)
                {
                    var s = all[coreCount + i];
                    if (builtModern && town.IsOuterExpansionStreetSuperseded(s)) continue;
                    Vector2[] pts = s.Points;
                    float hwMetres = town.StreetVisualHalfWidth(s, coreCount + i);
                    var road = new TownMapRoad(root, world, Array.ConvertAll(pts, site.Offset),
                        angle, hwMetres * tilesPerMetre);
                    road.SetDistrict(s.Use);
                    var style = !builtModern
                        ? TownMapRoad.SurfaceStyle.Historic
                        : (s.Use == TownDistrict.MainStreet || s.Use == TownDistrict.Civic || s.Use == TownDistrict.Trade
                            ? TownMapRoad.SurfaceStyle.CityAsphalt
                            : TownMapRoad.SurfaceStyle.UrbanCollector);
                    road.SetSurfaceStyle(style);
                    expansionStreets.Add(road);
                }
                builtStreetTier = town.UrbanExpansionTier;
            }
            for (int i = 0; i < expansionStreets.Count; i++)
                expansionStreets[i].Refresh(nav);
        }

        void RefreshLots(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            float pixelsPerMetre = nav.PixelsPerTile * tilesPerMetre;
            float compactBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.45f, 2.25f, pixelsPerMetre));
            float regionalScale = Mathf.Clamp(.70f / Mathf.Max(.001f, pixelsPerMetre), 1f, 3.2f);

            var lots = town.ExpansionLots;
            for (int i = 0; i < lots.Length; i++)
            {
                var lot = lots[i];
                var node = lotNodes[i];
                bool visible = lot.Dry && lot.Ring <= town.UrbanExpansionTier && lot.Done > 0f
                    && (!builtModern || !town.IsExpansionLotClearedByModern(lot));
                if (!visible)
                {
                    if (node != null && node.Root.gameObject.activeSelf) node.Root.gameObject.SetActive(false);
                    continue;
                }
                if (node == null)
                {
                    var holder = TownDemoView.Child(lotsRoot, lot.Name);
                    var loc = site.Offset(lot.Position);
                    var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                    node = lotNodes[i] = new LotNode
                    {
                        Root = holder,
                        Location = loc,
                        Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                        Yaw = Quaternion.Euler(0f, lot.YawDeg, 0f)
                    };
                }
                if (node.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    node.Placed = TownDemoView.Place(node.Root, nav, node.Location, site.Scale);
                    if (node.Placed) node.Root.rotation *= node.Yaw;
                    node.SurfaceRevision = nav.TownSurfaceRevision;
                }
                Show(node.Root.gameObject, node.Placed);
                if (!node.Placed) continue;

                DrawLotBody(node, lot.Kind, lot.HouseVariant, lot.Storeys, ModernVariantFor(lot.Index, lot.Ring, lot.Kind),
                    lot.Progress, !lot.Completed, detailed, compactBlend, regionalScale, shadows);
            }
        }

        /// <summary>Deterministic modern-metropolis prototype per lot (fewer towers on the outskirts, CBD spires mid-town).</summary>
        internal static int ModernVariantFor(int index, int ring, TownBuildingKind kind)
        {
            uint h = unchecked((uint)(index + 1) * 2654435761u ^ (uint)(ring + 3) * 40503u);
            int v = (int)((h >> 13) % TownArchitecture.ModernVariants);
            if (kind == TownBuildingKind.Cottage && ring >= 2 && v == 2 && (h & 1u) == 0u) v = 3;
            if (kind == TownBuildingKind.Workshop && ring == 1 && (h & 3u) == 0u) v = 2;
            if (kind == TownBuildingKind.Workshop && ring >= 2 && v == 2) v = 1;
            return v;
        }

        void DrawLotBody(LotNode node, TownBuildingKind kind, int houseVariant, float storeys, int modernVariant,
            float progress, bool underConstruction, bool detailed, float compactBlend, float regionalScale, TownBuildingShadows shadows)
        {
            bool modern = builtModern && !TownArchitecture.IsHeritageKind(kind);
            if (modern) ModernBodiesDrawn++;
            float blend = detailed || underConstruction || modern ? 1f : compactBlend;

            if (blend < 1f && !node.Regional)
            {
                node.Regional = TownArchitecture.RegionalRoof(node.Root, kind, node.Location, site.ArchitectureFamily, houseVariant);
                node.LastBlend = node.LastScale = -1f;
                if (!node.Regional) blend = 1f;
            }
            if (!detailed && blend > 0f && !node.Compact)
            {
                node.Compact = modern
                    ? TownArchitecture.ModernBuilding(node.Root, kind, true, modernVariant)
                    : TownArchitecture.Building(node.Root, kind, true, site.ArchitectureFamily, houseVariant);
                node.LastBlend = node.LastScale = node.LastProgress = -1f;
            }
            if (detailed && !node.Detailed)
            {
                node.Detailed = modern
                    ? TownArchitecture.ModernBuilding(node.Root, kind, false, modernVariant)
                    : TownArchitecture.Building(node.Root, kind, false, site.ArchitectureFamily, houseVariant);
                // Skyline: later-era frontages along the avenues rise an extra storey (modern towers carry their own height)
                if (node.Detailed && !modern) node.Detailed.transform.localScale = new Vector3(1f, storeys, 1f);
                node.LastProgress = -1f;
            }
            if (detailed && underConstruction && !node.Scaffold)
            {
                node.Scaffold = TownArchitecture.Scaffold(node.Root, kind);
                float sy = modern ? Mathf.Max(1f, TownArchitecture.ModernHeight(kind, modernVariant) / 2.2f) : storeys;
                if (node.Scaffold) node.Scaffold.transform.localScale = new Vector3(1f, sy, 1f);
            }

            // Modern towers light their windows, shopfronts & signboards after dark
            bool glowing = modern && detailed && !underConstruction && town.IsNight;
            if (glowing && !node.Glow) node.Glow = TownArchitecture.ModernGlowObject(node.Root, kind, modernVariant);
            Show(node.Glow, glowing);

            Show(node.Regional, !detailed && blend < 1f);
            Show(node.Compact, !detailed && blend > 0f);
            Show(node.Detailed, detailed);
            Show(node.Scaffold, detailed && underConstruction);

            if (node.LastBlend != blend)
            {
                TownArchitecture.SetRegionBlend(node.Regional, blend);
                TownArchitecture.SetRegionBlend(node.Compact, blend);
                node.LastBlend = blend;
            }
            if (node.LastScale != regionalScale)
            {
                Vector3 sz;
                if (modern)
                {
                    // Keep the skyline proportions readable without ballooning towers when zoomed out.
                    float rs = Mathf.Min(regionalScale, 1.6f);
                    sz = new Vector3(rs, 1f + (rs - 1f) * .3f, rs);
                }
                else sz = new Vector3(regionalScale, regionalScale * storeys, regionalScale);
                if (node.Regional) node.Regional.transform.localScale = sz;
                if (node.Compact) node.Compact.transform.localScale = sz;
                node.LastScale = regionalScale;
            }
            if (progress != node.LastProgress)
            {
                TownArchitecture.SetBuildProgress(node.Compact, progress, node.Radial);
                TownArchitecture.SetBuildProgress(node.Detailed, progress, node.Radial);
                node.LastProgress = progress;
            }

            shadows?.Draw(ref node.BuildingShadow, detailed ? node.Detailed : node.Compact, node.Radial, progress, blend);
            if (detailed && underConstruction && node.Scaffold)
                shadows?.Draw(ref node.ScaffoldShadow, node.Scaffold, node.Radial, 1f, 1f);
        }


        readonly List<Vector2> resolvedReclaimedPos = new List<Vector2>(28);

        internal int CountVisibleInnerRoadOverlaps()
        {
            if (!builtModern || town.Village) return 0;
            int hits = 0;
            var exp = town.ExpansionLots;
            if (exp != null && lotNodes != null)
            {
                for (int i = 0; i < exp.Length && i < lotNodes.Length; i++)
                {
                    var node = lotNodes[i];
                    if (node == null || !node.Root || !node.Root.gameObject.activeSelf) continue;
                    float rad = exp[i].Kind == TownBuildingKind.Hall ? 1.80f : exp[i].Kind == TownBuildingKind.Market ? 1.50f : 1.30f;
                    if (town.PointClipsModernInnerRoad(exp[i].Position, rad, 0.05f)) hits++;
                }
            }
            for (int i = 0; i < resolvedReclaimedPos.Count; i++)
                if (town.PointClipsModernInnerRoad(resolvedReclaimedPos[i], 1.30f, 0.05f)) hits++;
            return hits;
        }

        void RefreshReclaimedLots(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            resolvedReclaimedPos.Clear();
            var lots = town.ReclaimedLots;
            if (lots.Length == 0) return;
            if (reclaimedNodes == null || reclaimedNodes.Length != lots.Length)
                reclaimedNodes = new LotNode[lots.Length];

            float pixelsPerMetre = nav.PixelsPerTile * tilesPerMetre;
            float compactBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.45f, 2.25f, pixelsPerMetre));
            float regionalScale = Mathf.Clamp(.70f / Mathf.Max(.001f, pixelsPerMetre), 1f, 3.2f);

            for (int i = 0; i < lots.Length; i++)
            {
                var lot = lots[i];
                var node = reclaimedNodes[i];
                bool wallCleared = lot.WallEra == 1 ? town.InnerWallCleared : town.MiddleWallCleared;
                bool visible = lot.Dry && wallCleared && lot.Done > 0f;
                Vector2 placedPos = lot.Position;
                if (visible && builtModern)
                {
                    // Ensure zero reclaimed buildings sit on top of the demolished Ringstraße boulevard!
                    if (!town.TryResolveCleanModernReclaimedLot(lot, resolvedReclaimedPos, out placedPos))
                        visible = false;
                }
                if (!visible)
                {
                    if (node != null && node.Root && node.Root.gameObject.activeSelf) node.Root.gameObject.SetActive(false);
                    continue;
                }
                if (builtModern) resolvedReclaimedPos.Add(placedPos);
                var loc = site.Offset(placedPos);
                if (node == null)
                {
                    var holder = TownDemoView.Child(lotsRoot, lot.Name);
                    var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                    node = reclaimedNodes[i] = new LotNode
                    {
                        Root = holder,
                        Location = loc,
                        Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                        Yaw = Quaternion.Euler(0f, lot.YawDeg, 0f)
                    };
                }
                else if (node.Location.Latitude != loc.Latitude || node.Location.Longitude != loc.Longitude)
                {
                    node.Location = loc;
                    var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                    node.Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
                    node.SurfaceRevision = -1;
                }
                if (node.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    node.Placed = TownDemoView.Place(node.Root, nav, node.Location, site.Scale);
                    if (node.Placed) node.Root.rotation *= node.Yaw;
                    node.SurfaceRevision = nav.TownSurfaceRevision;
                }
                Show(node.Root.gameObject, node.Placed);
                if (!node.Placed) continue;

                DrawLotBody(node, lot.Kind, lot.HouseVariant, lot.Storeys, ModernVariantFor(lot.Index + 97, 10 + lot.WallEra, lot.Kind),
                    lot.Progress, !lot.Completed, detailed, compactBlend, regionalScale, shadows);
            }
        }


        void RefreshWallRings(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            for (int r = 0; r < town.ExpansionRings.Length; r++)
            {
                var ring = town.ExpansionRings[r];
                var rv = ringVisuals[r];
                bool cleared = ring.RingIndex == 1 && town.MiddleWallCleared;
                if (!ring.Started || ring.Work <= 0f || cleared)
                {
                    if (rv != null && rv.Root && rv.Root.gameObject.activeSelf) rv.Root.gameObject.SetActive(false);
                    continue;
                }
                if (rv == null)
                {
                    rv = ringVisuals[r] = new RingVisual
                    {
                        Root = TownDemoView.Child(wallsRoot, ring.Era == 2 ? "二期中城墙" : "三期外郭城墙")
                    };
                }
                Show(rv.Root.gameObject, true);
                // If any section of this ancient wall ring clips modern superblocks or boulevards, render per-section
                // even at regional/satellite zoom so ONLY demolished clipping sections vanish while intact heritage walls remain!
                bool useSectionMode = detailed || (builtModern && town.HasClippedWallSections(ring));
                if (rv.LocalRoot) Show(rv.LocalRoot.gameObject, useSectionMode);
                if (rv.RegionalRoot) Show(rv.RegionalRoot.gameObject, !useSectionMode);

                float remain = ring.RingIndex == 1 && town.MiddleWallDemolished
                    ? Mathf.Clamp01(1f - town.MiddleWallDemolishProgress)
                    : 1f;

                if (useSectionMode) DrawDetailedRing(rv, ring, nav, shadows, remain);
                else DrawRegionalRing(rv, ring, nav, shadows, remain);

                DrawCornerBastions(rv, ring, nav, detailed, shadows, remain);
            }
        }

        void DrawDetailedRing(RingVisual rv, TownSettlement.ExpansionWallRing ring, FlatScrollNavigator nav, TownBuildingShadows shadows, float remain)
        {
            if (!rv.LocalRoot) rv.LocalRoot = TownDemoView.Child(rv.Root, "分段城垣");
            int current = ring.BuildingSection;
            bool scaffoldVisible = false;

            bool capturedRing = town.IsWallRingCaptured(ring.Era);
            int breachSide = town.WallContactSide >= 0 ? town.WallContactSide : 0;

            for (int i = 0; i < TownFortifications.SectionCount; i++)
            {
                var anchor = rv.Sections[i];
                bool dry = ring.SectionDry(i);
                var sec = ring.Layout.Sections[i];
                if (builtModern && town.WallSectionClipsModern(sec))
                {
                    if (anchor != null) Show(anchor.Root.gameObject, false);
                    continue;
                }
                // When besiegers have breached & entered this outer ring, lower the assaulted curtain into rubble
                // and throw its gates open while the defenders fall back to the next inner wall ring!
                bool breachedOuterSpan = capturedRing && !sec.Gate && sec.Side == breachSide &&
                    (i % TownFortifications.SectionsPerSide == 1 || i % TownFortifications.SectionsPerSide == 3);
                float progress = dry ? ring.SectionProgress(i) * remain * (breachedOuterSpan ? 0.28f : 1f) : 0f;
                if (!dry || (progress <= 0f && i != current))
                {
                    if (anchor != null) Show(anchor.Root.gameObject, false);
                    continue;
                }
                bool sea = ring.SectionWaterfront(i);
                bool outerRingCovers = ring.RingIndex == 1 && town.ExpansionRings.Length >= 2 &&
                    town.ExpansionRings[1].Started && town.ExpansionRings[1].SectionDry(i);
                bool wantPier = sec.Gate && sea && !outerRingCovers && remain >= 0.85f;
                if (anchor == null)
                {
                    anchor = rv.Sections[i] = NewAnchor(rv.LocalRoot, sec.Center, sec.Yaw,
                        sec.Gate ? $"{ring.Era}期{(sea ? "水门" : TownFortifications.GateNames[sec.Side])}" : $"{ring.Era}期{(sea ? "岸墙" : "墙段")}");
                    var mesh = TownArchitecture.FortExpansionSectionMesh(ring.Layout, site.ArchitectureFamily,
                        sec.Side, i % TownFortifications.SectionsPerSide, ring.Era, simple: false, seawall: sea, harborPier: wantPier);
                    anchor.Body = TownArchitecture.FortModel(anchor.Root, sec.Gate ? "门楼" : "墙身", mesh);
                    anchor.HasPier = wantPier;
                }
                else if (sec.Gate && anchor.HasPier != wantPier && anchor.Body)
                {
                    anchor.Body.GetComponent<MeshFilter>().sharedMesh = TownArchitecture.FortExpansionSectionMesh(
                        ring.Layout, site.ArchitectureFamily, sec.Side, i % TownFortifications.SectionsPerSide,
                        ring.Era, simple: false, seawall: sea, harborPier: wantPier);
                    anchor.HasPier = wantPier;
                    anchor.BodyShadow.Source = null;
                }
                if (!PlaceAnchor(anchor, nav)) continue;
                if (anchor.Progress != progress)
                {
                    TownArchitecture.SetBuildProgress(anchor.Body, progress, anchor.Radial);
                    anchor.Progress = progress;
                }
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1f);

                if (sec.Gate) DrawRingGateDoors(anchor, ring, sec.Side, shadows, remain, simple: false);

                if (i == current && progress < 1f && remain >= 0.99f)
                {
                    scaffoldVisible = true;
                    if (!rv.Scaffold || rv.ScaffoldSection != i)
                    {
                        var part = sec.Gate ? TownArchitecture.FortPart.GateScaffold : TownArchitecture.FortPart.Scaffold;
                        var mesh = TownArchitecture.FortMesh(null, false, part, sec.Length, false, ring.Era);
                        if (!rv.Scaffold) rv.Scaffold = TownArchitecture.FortModel(anchor.Root, "外城脚手架", mesh);
                        else
                        {
                            rv.Scaffold.GetComponent<MeshFilter>().sharedMesh = mesh;
                            rv.Scaffold.transform.SetParent(anchor.Root, false);
                            rv.Scaffold.transform.localPosition = Vector3.zero;
                            rv.Scaffold.transform.localRotation = Quaternion.identity;
                        }
                        TownArchitecture.SetBuildProgress(rv.Scaffold, 1f, anchor.Radial);
                        rv.ScaffoldShadow.Source = null;
                        rv.ScaffoldSection = i;
                    }
                    Show(rv.Scaffold, true);
                    shadows?.Draw(ref rv.ScaffoldShadow, rv.Scaffold, anchor.Radial, 1f, 1f);
                }
            }
            if (rv.Scaffold && !scaffoldVisible) Show(rv.Scaffold, false);
        }

        void DrawRegionalRing(RingVisual rv, TownSettlement.ExpansionWallRing ring, FlatScrollNavigator nav, TownBuildingShadows shadows, float remain)
        {
            if (!rv.RegionalRoot) rv.RegionalRoot = TownDemoView.Child(rv.Root, "区域外城垣");
            float perSide = TownFortifications.SectionsPerSide * TownFortifications.RingSecondsPerSection(ring.RingIndex);
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                // Skip side if all 5 sections sit in water
                bool anyDry = false;
                for (int j = 0; j < TownFortifications.SectionsPerSide; j++)
                    if (ring.SectionDry(side * TownFortifications.SectionsPerSide + j)) { anyDry = true; break; }
                float progress = anyDry ? Mathf.Clamp01((ring.Work - side * perSide) / perSide) * remain : 0f;
                var anchor = rv.Sides[side];
                if (progress <= 0f)
                {
                    if (anchor != null) Show(anchor.Root.gameObject, false);
                    continue;
                }
                var gate = ring.Layout.Sections[TownFortifications.GateSection(side)];
                uint seaMask = ring.ShoreSectionMask | ring.RiverSectionMask;
                bool outerRingCovers = ring.RingIndex == 1 && town.ExpansionRings.Length >= 2 &&
                    town.ExpansionRings[1].Started && town.ExpansionRings[1].SectionDry(TownFortifications.GateSection(side));
                uint pierMask = outerRingCovers || remain < 0.85f ? 0u : seaMask;
                bool wantPier = (pierMask & (1u << TownFortifications.GateSection(side))) != 0;
                if (anchor == null)
                {
                    anchor = rv.Sides[side] = NewAnchor(rv.RegionalRoot, gate.Center, gate.Yaw,
                        $"{ring.Era}期{TownFortifications.GateNames[side]}垣");
                    var mesh = TownArchitecture.FortExpansionSideMesh(ring.Layout, site.ArchitectureFamily, side, ring.Era,
                        seaMask, pierMask);
                    anchor.Body = TownArchitecture.FortModel(anchor.Root, "外城垣", mesh);
                    anchor.HasPier = wantPier;
                }
                else if (anchor.HasPier != wantPier && anchor.Body)
                {
                    anchor.Body.GetComponent<MeshFilter>().sharedMesh = TownArchitecture.FortExpansionSideMesh(
                        ring.Layout, site.ArchitectureFamily, side, ring.Era, seaMask, pierMask);
                    anchor.HasPier = wantPier;
                    anchor.BodyShadow.Source = null;
                }
                if (!PlaceAnchor(anchor, nav)) continue;
                if (anchor.Progress != progress)
                {
                    TownArchitecture.SetBuildProgress(anchor.Body, progress, anchor.Radial);
                    anchor.Progress = progress;
                }
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1f);
                DrawRingGateDoors(anchor, ring, side, shadows, remain, simple: true);
            }
        }

        void DrawRingGateDoors(WallAnchor anchor, TownSettlement.ExpansionWallRing ring, int side, TownBuildingShadows shadows, float remain, bool simple)
        {
            bool built = ring.GateBuilt(side) && remain >= 0.85f;
            if (!built)
            {
                if (anchor.GateDoors) Show(anchor.GateDoors, false);
                return;
            }
            bool closed = ring.GateClosed(side) && !town.IsWallRingCaptured(ring.Era);
            if (!anchor.GateDoors || anchor.LastGateClosed != closed || anchor.LastDoorSimple != simple)
            {
                var mesh = TownArchitecture.ExpansionGateDoors(site.ArchitectureFamily, ring.Era, !closed, simple);
                if (!anchor.GateDoors) anchor.GateDoors = TownArchitecture.FortModel(anchor.Root, "外城门", mesh);
                else anchor.GateDoors.GetComponent<MeshFilter>().sharedMesh = mesh;
                TownArchitecture.SetBuildProgress(anchor.GateDoors, 1f, anchor.Radial);
                anchor.DoorShadow.Source = null;
                anchor.LastGateClosed = closed;
                anchor.LastDoorSimple = simple;
            }
            Show(anchor.GateDoors, true);
            shadows?.Draw(ref anchor.DoorShadow, anchor.GateDoors, anchor.Radial, 1f, 1f);
        }

        void DrawCornerBastions(RingVisual rv, TownSettlement.ExpansionWallRing ring, FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows, float remain)
        {
            if (!rv.CornerRoot) rv.CornerRoot = TownDemoView.Child(rv.Root, "角楼");
            for (int c = 0; c < TownFortifications.Sides; c++)
            {
                // Corner c joins side c section 0 and previous side section 4
                int secA = c * TownFortifications.SectionsPerSide;
                int secB = ((c + 3) % TownFortifications.Sides) * TownFortifications.SectionsPerSide + (TownFortifications.SectionsPerSide - 1);
                bool dry = ring.SectionDry(secA) || ring.SectionDry(secB);
                float progress = dry ? Mathf.Max(ring.SectionProgress(secA), ring.SectionProgress(secB)) * remain : 0f;
                var anchor = rv.Corners[c];
                if (progress <= 0.05f || (builtModern && town.WallCornerClipsModern(ring, c)))
                {
                    if (anchor != null) Show(anchor.Root.gameObject, false);
                    continue;
                }
                if (anchor == null)
                {
                    var pos = ring.Layout.Corners[c];
                    bool seaCorner = ring.SectionWaterfront(secA) || ring.SectionWaterfront(secB);
                    // Orient each corner bastion & moat basin strictly along the outward bisector of the two meeting wall sections!
                    Vector2 inBisect = ring.Layout.Sections[secA].Inward + ring.Layout.Sections[secB].Inward;
                    float cornerYaw = inBisect.sqrMagnitude > 1e-4f
                        ? Mathf.Atan2(inBisect.x, inBisect.y) * Mathf.Rad2Deg
                        : -c * 90f;
                    anchor = rv.Corners[c] = NewAnchor(rv.CornerRoot, pos, cornerYaw, $"{ring.Era}期{(seaCorner ? "海防角楼" : "角楼")}{c + 1}");
                    var mesh = TownArchitecture.FortCornerBastionMesh(site.ArchitectureFamily, ring.Era, simple: false, seawall: seaCorner);
                    anchor.Body = TownArchitecture.FortModel(anchor.Root, "角楼体", mesh);
                }
                if (!PlaceAnchor(anchor, nav)) continue;
                if (anchor.Progress != progress)
                {
                    TownArchitecture.SetBuildProgress(anchor.Body, progress, anchor.Radial);
                    anchor.Progress = progress;
                }
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1f);
            }
        }

        WallAnchor NewAnchor(Transform holder, Vector2 localMetres, float yawDeg, string label)
        {
            var loc = site.Offset(localMetres);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            return new WallAnchor
            {
                Root = TownDemoView.Child(holder, label),
                Location = loc,
                Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                Yaw = Quaternion.Euler(0f, yawDeg, 0f)
            };
        }

        bool PlaceAnchor(WallAnchor anchor, FlatScrollNavigator nav)
        {
            if (anchor.Chart != nav || nav.IsAtlas || anchor.Revision != nav.TownSurfaceRevision)
            {
                anchor.Chart = nav.IsAtlas ? null : nav;
                anchor.Revision = nav.TownSurfaceRevision;
                anchor.Placed = TownDemoView.Place(anchor.Root, nav, anchor.Location, site.Scale);
                if (anchor.Placed) anchor.Root.rotation *= anchor.Yaw;
            }
            Show(anchor.Root.gameObject, anchor.Placed);
            return anchor.Placed;
        }

        static void Show(GameObject obj, bool visible)
        {
            if (obj && obj.activeSelf != visible) obj.SetActive(visible);
        }

        void ResetVisuals()
        {
            foreach (var r in expansionStreets) r.Dispose();
            expansionStreets.Clear();
            builtStreetTier = 0;
            builtClearanceRev = -1;
            farmsteads?.ResetVisuals();
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = lotsRoot = wallsRoot = null;
            lotNodes = null;
            reclaimedNodes = null;
            ringVisuals = null;
            lastChart = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            farmsteads?.Dispose();
            ResetVisuals();
        }
    }
}
