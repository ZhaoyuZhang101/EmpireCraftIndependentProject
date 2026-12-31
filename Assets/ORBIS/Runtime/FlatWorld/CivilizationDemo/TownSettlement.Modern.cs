using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Technological urban age of a settlement, driving modern buildings, roads, transport & ceremonial walls.</summary>
    internal enum TownModernStage : byte
    {
        Historic = 0,     // 古典城市：城墙为实战防御工事
        Industrial = 1,   // 工业时代：城际铁路通车，蒸汽/电力列车往返
        Metropolis = 2    // 现代都市：高楼商店、柏油马路、高速环路、地铁轻轨、汽车公交；古城墙沦为文物摆设
    }

    internal sealed partial class TownSettlement
    {
        // Optional test/preview override (-1 = automatic from real civilization technology).
        internal int ModernStageOverride = -1;
        // Neighbouring cities (for midpoint merging) and nearby villages (engulfed inside metropolitan sprawl).
        internal Vector2[] NeighborOffsetsMetres = System.Array.Empty<Vector2>();
        internal (Vector2 Offset, string Name)[] NeighborVillagesMetres = System.Array.Empty<(Vector2, string)>();
        internal int NeighborRevision;
        internal readonly System.Collections.Generic.List<string> AnnexedVillageNames = new System.Collections.Generic.List<string>();
        internal readonly System.Collections.Generic.List<string> EngulfedVillageNames = new System.Collections.Generic.List<string>();
        internal readonly System.Collections.Generic.List<string> ConurbationPartnerNames = new System.Collections.Generic.List<string>();
        internal float ModernSprawlAreaSqM;
        internal int ModernSprawlBuildingCount;
        internal int ModernCbdBlocks, ModernIndustrialBlocks, ModernSuburbanFringeBlocks, ModernCivicParkBlocks;
        internal string ModernArchetypeLabel = "";
        // Live footprints of modern outer superblocks & road corridors used to cleanly demolish clipping ancient wall sections.
        internal readonly System.Collections.Generic.List<Rect> ModernBuildingFootprints = new System.Collections.Generic.List<Rect>();
        internal readonly System.Collections.Generic.List<(Vector2 A, Vector2 B, float HalfWidth)> ModernRoadCorridors =
            new System.Collections.Generic.List<(Vector2, Vector2, float)>();
        // Sampled points (in local metres) of live regional railways, expressways & branch highways near this settlement
        // so ZERO urban or village superblocks can ever overlap an intercity track, train, expressway or ramp!
        internal (Vector2 Pos, float ClearanceMetres)[] ExternalCorridorClearance = System.Array.Empty<(Vector2, float)>();
        internal int ExternalCorridorRevision;
        internal float ModernParkwayHalfEast, ModernParkwayHalfNorth;
        internal int ModernWallClearanceRevision;

        internal bool PointHitsExternalCorridor(Vector2 pos, float halfExtentMetres)
        {
            var pts = ExternalCorridorClearance;
            if (pts == null || pts.Length == 0) return false;
            for (int i = 0; i < pts.Length; i++)
            {
                float r = pts[i].ClearanceMetres + halfExtentMetres;
                if ((pos - pts[i].Pos).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        internal bool IsWaterfrontGate(int side)
        {
            if (ExpansionRings != null)
            {
                for (int r = 0; r < ExpansionRings.Length; r++)
                {
                    var ring = ExpansionRings[r];
                    if (ring != null && ring.Started && ring.GateWaterfront(side)) return true;
                }
            }
            return false;
        }
        int modernStageFrame = -1;
        TownModernStage modernStageCache;

        internal void ClearModernClearanceVolumes()
        {
            ModernBuildingFootprints.Clear();
            ModernRoadCorridors.Clear();
            ModernWallClearanceRevision++;
        }

        internal bool PointHitsModernBuilding(Vector2 p, float margin = 2.0f)
        {
            for (int i = 0; i < ModernBuildingFootprints.Count; i++)
            {
                var r = ModernBuildingFootprints[i];
                if (p.x >= r.xMin - margin && p.x <= r.xMax + margin && p.y >= r.yMin - margin && p.y <= r.yMax + margin)
                    return true;
            }
            return false;
        }

        internal bool PointHitsModernRoad(Vector2 p, Vector2 wallTangent, bool isGate, float margin = 1.15f)
        {
            for (int i = 0; i < ModernRoadCorridors.Count; i++)
            {
                var (a, b, hw) = ModernRoadCorridors[i];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                if (lenSq < 1e-4f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                float dist = Vector2.Distance(p, a + ab * t);
                if (dist > hw + margin) continue;
                // A clean perpendicular road passing straight through an open gate portal is allowed;
                // any wall curtain touching a modern road, or a gate sitting on a parallel boulevard, is demolished!
                if (!isGate) return true;
                Vector2 roadDir = ab / Mathf.Sqrt(lenSq);
                if (Mathf.Abs(Vector2.Dot(roadDir, wallTangent)) > 0.45f) return true;
            }
            return false;
        }

        /// <summary>
        /// True when an ancient wall section clips into any modern superblock building or modern urban boulevard
        /// (such sections are cleanly demolished in the modern metropolis age while non-clipping heritage walls remain).
        /// </summary>
        internal bool WallSectionClipsModern(TownFortifications.Section sec)
        {
            if (!IsModernMetropolis || (ModernBuildingFootprints.Count == 0 && ModernRoadCorridors.Count == 0)) return false;
            float halfLen = sec.Length * 0.48f;
            float[] ts = { -1f, -0.5f, 0f, 0.5f, 1f };
            float[] offs = { -1.35f, 0f, 1.35f };
            for (int ti = 0; ti < ts.Length; ti++)
            {
                Vector2 basePt = sec.Center + sec.Tangent * (ts[ti] * halfLen);
                for (int oi = 0; oi < offs.Length; oi++)
                {
                    Vector2 p = basePt + sec.Inward * offs[oi];
                    if (PointHitsModernBuilding(p, 2.35f)) return true;
                    if (PointHitsModernRoad(p, sec.Tangent, sec.Gate, 1.85f)) return true;
                }
            }
            return false;
        }

        internal bool WallCornerClipsModern(ExpansionWallRing ring, int cornerIndex)
        {
            if (!IsModernMetropolis || ring == null) return false;
            int secA = cornerIndex * TownFortifications.SectionsPerSide;
            int secB = ((cornerIndex + 3) % TownFortifications.Sides) * TownFortifications.SectionsPerSide + (TownFortifications.SectionsPerSide - 1);
            bool clipA = !ring.SectionDry(secA) || WallSectionClipsModern(ring.Layout.Sections[secA]);
            bool clipB = !ring.SectionDry(secB) || WallSectionClipsModern(ring.Layout.Sections[secB]);
            // Demolish corner bastion if it directly overlaps modern blocks/roads OR if both flanking walls were demolished!
            if (clipA && clipB) return true;
            var pos = ring.Layout.Corners[cornerIndex];
            if (PointHitsModernBuilding(pos, 2.5f)) return true;
            return PointHitsModernRoad(pos, Vector2.right, isGate: false, margin: 1.4f);
        }

        internal bool HasClippedWallSections(ExpansionWallRing ring)
        {
            if (!IsModernMetropolis || ring == null || !ring.Started) return false;
            for (int i = 0; i < TownFortifications.SectionCount; i++)
                if (ring.SectionDry(i) && WallSectionClipsModern(ring.Layout.Sections[i])) return true;
            return false;
        }

        internal int CountDemolishedClippingWallSections()
        {
            if (!IsModernMetropolis || ExpansionRings == null) return 0;
            int count = 0;
            for (int r = 0; r < ExpansionRings.Length; r++)
            {
                var ring = ExpansionRings[r];
                if (ring == null || !ring.Started) continue;
                if (ring.RingIndex == 1 && MiddleWallCleared) continue;
                for (int i = 0; i < TownFortifications.SectionCount; i++)
                    if (ring.SectionDry(i) && ring.SectionProgress(i) > 0f && WallSectionClipsModern(ring.Layout.Sections[i]))
                        count++;
            }
            return count;
        }

        /// <summary>
        /// True for curved outer expansion ring-boulevard segments that sit immediately outside the heritage moat
        /// and are superseded by the modern Ring-Wall Parkway (eliminates duplicate parallel roads & moat-bridge traffic collisions).
        /// </summary>
        internal bool IsOuterExpansionStreetSuperseded(TownStreet st)
        {
            if (!IsModernMetropolis || outerRingStreets == null || st.Use == TownDistrict.MainStreet) return false;
            for (int i = 0; i < outerRingStreets.Length; i++)
                if (ReferenceEquals(outerRingStreets[i].Points, st.Points)) return true;
            return false;
        }

        /// <summary>
        /// True when an outer-expansion radial MainStreet belongs to outerRingStreets (trimmed cleanly to the
        /// standing gate bridge exit in Modern Metropolis mode so a smooth flared boulevard joins it to the Ring-Wall Parkway).
        /// </summary>
        internal bool TryGetOuterRadialGateSide(TownStreet st, out int side)
        {
            side = -1;
            if (!IsModernMetropolis || outerRingStreets == null || st.Use != TownDistrict.MainStreet || st.Points == null || st.Points.Length < 2)
                return false;
            bool inOuter = false;
            for (int i = 0; i < outerRingStreets.Length; i++)
                if (ReferenceEquals(outerRingStreets[i].Points, st.Points)) { inOuter = true; break; }
            if (!inOuter) return false;
            var dir = st.Points[st.Points.Length - 1] - st.Points[0];
            if (Mathf.Abs(dir.y) >= Mathf.Abs(dir.x))
                side = dir.y < 0f ? 0 : 2; // 0 = South, 2 = North
            else
                side = dir.x > 0f ? 1 : 3; // 1 = East, 3 = West
            return true;
        }

        /// <summary>
        /// Clean, orthogonal Modern Metropolis street grid inside the historic Era-1 core (replacing crooked medieval
        /// service spurs, 2m warehouse stubs & dead-end farm tracks that clipped buildings when widened into asphalt!).
        /// HalfWidths stored here are ALREADY exact final visual half-widths (no blind 2.00x doubling!).
        /// </summary>
        internal TownStreet[] CoreStreetsForPresentation()
        {
            if (!IsModernMetropolis || Village) return Streets;
            var core = TownFortifications.ForRing(0);
            float e = core.HalfEast, n = core.HalfNorth; // 17.5m, 13.0m
            if (LayoutPlan == 0)
            {
                return new[]
                {
                    new TownStreet(TownDistrict.MainStreet, 1.32f, new Vector2(-e, -1.5f), new Vector2(0f, -1.5f), new Vector2(e, -1.5f)),
                    new TownStreet(TownDistrict.MainStreet, 1.32f, new Vector2(0f, -n), new Vector2(0f, -1.5f))
                };
            }
            return new[]
            {
                // 1) Central E-W Grand Boulevard (clears Hall/Watchtower/Granary/Workshop on north & Cottages/Market on south)
                new TownStreet(TownDistrict.MainStreet, 1.32f, new Vector2(-e, 0f), Vector2.zero, new Vector2(e, 0f)),
                // 2) Central N-S Grand Boulevard (clears all 8 core buildings by >= 0.88m on both sides)
                new TownStreet(TownDistrict.MainStreet, 1.32f, new Vector2(0f, -n), Vector2.zero, new Vector2(0f, n)),
                // 3) South Old-Town Pedestrian/Collector Street (straight across from West Ring to East Ring, zero dead-ends!)
                new TownStreet(TownDistrict.Trade, 0.85f, new Vector2(-e, -6.05f), new Vector2(0f, -6.05f), new Vector2(e, -6.05f))
            };
        }

        /// <summary>
        /// Single authoritative visual half-width (metres) for any street in ActiveCrowdStreets().
        /// Modern Metropolis streets carry their exact engineered widths directly; historic cities keep 1.0x; modern villages scale 1.65x.
        /// </summary>
        internal float StreetVisualHalfWidth(TownStreet st, int indexInActiveStreets)
        {
            if (!IsModernMetropolis) return st.HalfWidth;
            if (Village) return st.HalfWidth * 1.65f;
            return st.HalfWidth;
        }

        /// <summary>
        /// True when a building footprint centered at <paramref name="pos"/> with radius <paramref name="halfExtent"/>
        /// overlaps ANY active modern inner street inside the historic walls.
        /// </summary>
        internal bool PointClipsModernInnerRoad(Vector2 pos, float halfExtent, float margin = 0.20f)
        {
            if (!IsModernMetropolis || Village) return false;
            var active = ActiveCrowdStreets();
            for (int i = 0; i < active.Length; i++)
            {
                var st = active[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Points == null || st.Points.Length < 2)
                    continue;
                float clear = StreetVisualHalfWidth(st, i) + halfExtent + margin;
                float clearSq = clear * clear;
                for (int k = 1; k < st.Points.Length; k++)
                {
                    Vector2 a = st.Points[k - 1], ab = st.Points[k] - a;
                    float lenSq = ab.sqrMagnitude;
                    if (lenSq < 1e-4f) continue;
                    float t = Mathf.Clamp01(Vector2.Dot(pos - a, ab) / lenSq);
                    if ((pos - (a + ab * t)).sqrMagnitude < clearSq) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Resolves a guaranteed non-clipping position for a ReclaimedLot in Modern Metropolis mode:
        /// nudges buildings placed on top of the demolished Era-1/Era-2 Ringstraße boulevard cleanly behind the curb,
        /// verifying dry land, outer-wall containment, zero road overlap & zero building-to-building overlap!
        /// </summary>
        internal bool TryResolveCleanModernReclaimedLot(ReclaimedLot lot, System.Collections.Generic.List<Vector2> acceptedReclaimed, out Vector2 resolvedPos)
        {
            resolvedPos = lot.Position;
            if (!IsModernMetropolis || Village) return true;

            float rad = lot.Kind == TownBuildingKind.Hall ? 1.85f : lot.Kind == TownBuildingKind.Market ? 1.60f : 1.38f;
            var outerWall = lot.WallEra == 1 && ExpansionRings != null && ExpansionRings.Length >= 1
                ? ExpansionRings[0].Layout
                : (ExpansionRings != null && ExpansionRings.Length >= 2 ? ExpansionRings[1].Layout : TownFortifications.ForRing(2));

            bool SpotClean(Vector2 cand)
            {
                if (outerWall != null && !outerWall.OutlineContains(cand, 1.85f)) return false;
                if (WorkWorld != null && Site != null && Site.Scale > 0f && !IsDryExpansionBox(cand, 1.35f, 1.35f)) return false;
                if (PointClipsModernInnerRoad(cand, rad, 0.22f)) return false;
                if (PointHitsModernRoad(cand, Vector2.right, isGate: false, margin: 1.8f)) return false;
                if (PointHitsModernBuilding(cand, 1.4f)) return false;
                for (int c = 0; c < Lots.Length; c++)
                    if ((Lots[c].Position - cand).sqrMagnitude < 3.6f * 3.6f) return false;
                for (int e = 0; e < ExpansionLots.Length; e++)
                {
                    var el = ExpansionLots[e];
                    if (!el.Dry || el.Ring > UrbanExpansionTier || el.Done <= 0f || IsExpansionLotClearedByModern(el)) continue;
                    if ((el.Position - cand).sqrMagnitude < 3.45f * 3.45f) return false;
                }
                if (acceptedReclaimed != null)
                {
                    for (int r = 0; r < acceptedReclaimed.Count; r++)
                        if ((acceptedReclaimed[r] - cand).sqrMagnitude < 3.45f * 3.45f) return false;
                }
                return true;
            }

            if (SpotClean(lot.Position)) return true;

            // Push cleanly outward or inward perpendicular to the demolished wall line so the building faces the Ringstraße!
            float yawRad = lot.YawDeg * Mathf.Deg2Rad;
            Vector2 inward = new Vector2(-Mathf.Sin(yawRad), -Mathf.Cos(yawRad));
            Vector2 outward = -inward;
            if (lot.Position.sqrMagnitude > 1f && Vector2.Dot(outward, lot.Position) < 0f)
            {
                var tmp = outward; outward = inward; inward = tmp;
            }
            float[] shifts = { 3.15f, 3.75f, 4.35f, -3.05f, -3.65f };
            for (int s = 0; s < shifts.Length; s++)
            {
                Vector2 cand = lot.Position + outward * shifts[s];
                if (SpotClean(cand)) { resolvedPos = cand; return true; }
            }
            return false;
        }

        /// <summary>
        /// True when an expansion lot clips a modern boulevard/superblock or sits stranded inside the narrow
        /// Heritage Moat Greenbelt between the standing ancient moat and the modern Ring-Wall Parkway.
        /// </summary>
        internal bool IsExpansionLotClearedByModern(ExpansionLot lot)
        {
            if (!IsModernMetropolis) return false;
            float rad = lot.Kind == TownBuildingKind.Hall ? 1.85f : lot.Kind == TownBuildingKind.Market ? 1.60f : 1.38f;
            if (PointClipsModernInnerRoad(lot.Position, rad, 0.18f)) return true;
            if (PointHitsModernRoad(lot.Position, Vector2.right, isGate: false, margin: 2.3f)) return true;
            if (PointHitsModernBuilding(lot.Position, margin: 1.6f)) return true;
            if (lot.Ring >= 2)
            {
                // Keep a clean Heritage Moat Greenbelt between the standing middle-wall moat and the modern Ring-Wall Parkway
                if (ModernParkwayHalfEast > 10f && ModernParkwayHalfNorth > 10f)
                {
                    if (Mathf.Abs(Mathf.Abs(lot.Position.x) - ModernParkwayHalfEast) < 5.6f
                        && Mathf.Abs(lot.Position.y) <= ModernParkwayHalfNorth + 4f) return true;
                    if (Mathf.Abs(Mathf.Abs(lot.Position.y) - ModernParkwayHalfNorth) < 5.6f
                        && Mathf.Abs(lot.Position.x) <= ModernParkwayHalfEast + 4f) return true;
                }
                if (ExpansionRings != null && ExpansionRings.Length >= 1 && !MiddleWallCleared && ExpansionRings[0].Started)
                {
                    float th = Mathf.Atan2(lot.Position.y, lot.Position.x);
                    float r1 = ExpansionRings[0].Layout.RadiusAt(th);
                    if (lot.Position.magnitude - r1 < 7.2f) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Resolves the exact standing outermost heritage gate center & outer moat-bridge exit point on a cardinal side
        /// (0 = South, 1 = East, 2 = North, 3 = West) so old-town bridge roads seamlessly meet the flared modern approach.
        /// </summary>
        internal void GetStandingGateBridge(int side, float ringE, float ringN, out Vector2 gateCenter, out Vector2 bridgeExit, out Vector2 outward)
        {
            outward = side switch { 0 => Vector2.down, 1 => Vector2.right, 2 => Vector2.up, _ => Vector2.left };
            int gSecIdx = TownFortifications.GateSection(side);
            TownFortifications.Section chosen = TownFortifications.ForRing(0).Sections[gSecIdx];
            float bridgeLen = 3.2f;
            if (UrbanExpansionTier >= 1 && ExpansionRings != null)
            {
                // Prefer outermost non-clipped, non-cleared standing gate section
                for (int r = Mathf.Min(UrbanExpansionTier, ExpansionRings.Length) - 1; r >= 0; r--)
                {
                    var ring = ExpansionRings[r];
                    if (ring == null || !ring.Started || ring.Work <= 0f) continue;
                    if (ring.RingIndex == 1 && MiddleWallCleared) continue;
                    var sec = ring.Layout.Sections[gSecIdx];
                    if (!ring.SectionDry(gSecIdx) || WallSectionClipsModern(sec)) continue;
                    chosen = sec;
                    bridgeLen = 4.1f;
                    break;
                }
            }
            gateCenter = chosen.Center;
            Vector2 outDir = (-chosen.Inward).sqrMagnitude > 1e-4f ? (-chosen.Inward).normalized : outward;
            bridgeExit = gateCenter + outDir * bridgeLen;
            // Clamp cleanly inside the Ring-Wall Parkway so the flared approach always spans outward into the junction
            if (side == 0 || side == 2)
            {
                float maxY = Mathf.Max(6f, ringN - 3.6f);
                bridgeExit.y = side == 0 ? Mathf.Max(-maxY, bridgeExit.y) : Mathf.Min(maxY, bridgeExit.y);
            }
            else
            {
                float maxX = Mathf.Max(6f, ringE - 3.6f);
                bridgeExit.x = side == 3 ? Mathf.Max(-maxX, bridgeExit.x) : Mathf.Min(maxX, bridgeExit.x);
            }
        }

        /// <summary>
        /// Urban maturity tier inside the Modern Metropolis age (0 = Emerging Modern, 1 = Regional Metropolis,
        /// 2 = Global Megacity), scaling skyline, industrial belt & feathered suburban fringe smoothly with city growth.
        /// </summary>
        internal int ModernMaturity
        {
            get
            {
                if (Village) return 0;
                int pop = EffectiveUrbanPopulation();
                if (UrbanExpansionTier >= 2 && (pop >= 4500 || (ModernPopulationOverride < 0 && ModernStageOverride >= (int)TownModernStage.Metropolis))) return 2;
                if (UrbanExpansionTier >= 1 || pop >= 1800) return 1;
                return 0;
            }
        }

        /// <summary>
        /// Organic outer radius (metres) of the full Modern Metropolis expanse (unified-plot-scale urban & suburban grid
        /// with natural directional growth lobes toward nearby suburban villages and neighbouring cities).
        /// </summary>
        internal float ModernOuterRadiusAt(float thetaRad)
        {
            uint seed = unchecked((uint)((Site?.Key ?? 17) * 747796405 + 2891336453));
            float p1 = (seed & 0xff) * (Mathf.PI * 2f / 256f);
            float p2 = ((seed >> 8) & 0xff) * (Mathf.PI * 2f / 256f);
            float p3 = ((seed >> 16) & 0xff) * (Mathf.PI * 2f / 256f);
            if (Village)
            {
                if (!IsModernMetropolis) return 14f;
                // Modern suburban satellite villages grow into real 110-135m diameter rural townships!
                float vWave = 1f + .11f * Mathf.Sin(thetaRad * 2f + p1) + .08f * Mathf.Cos(thetaRad * 3f + p2);
                return 62f * vWave;
            }
            int mat = ModernMaturity;
            float innerFloor = UrbanExpansionTier >= 2 ? 78f : UrbanExpansionTier == 1 ? 58f : 42f;
            float baseOuter = mat >= 2 ? 256f : mat == 1 ? 188f : 128f;
            // Multi-harmonic organic urban silhouette (±13%) so the metropolis never ends in a rigid box or circle!
            float organic = 1f
                + .075f * Mathf.Sin(thetaRad * 2f + p1)
                + .055f * Mathf.Cos(thetaRad * 3f + p2)
                + .032f * Mathf.Sin(thetaRad * 5f + p3);
            float r = baseOuter * organic;
            var dir = new Vector2(Mathf.Cos(thetaRad), Mathf.Sin(thetaRad));

            // Natural Google-Earth suburban growth lobes stretching smoothly toward surrounding villages!
            var villages = NeighborVillagesMetres;
            if (villages != null && mat >= 1)
            {
                float lobeBoost = 0f;
                for (int i = 0; i < villages.Length; i++)
                {
                    var off = villages[i].Offset;
                    float d = off.magnitude;
                    if (d < 40f || d > 360f) continue;
                    float cos = Vector2.Dot(dir, off / d);
                    if (cos <= .45f) continue;
                    float w = Mathf.SmoothStep(.45f, .96f, cos);
                    lobeBoost = Mathf.Max(lobeBoost, w * (mat >= 2 ? 42f : 26f));
                }
                r += lobeBoost;
            }

            // Only neighbouring CITIES bound each other at their midpoint (so two close cities seamlessly touch & merge
            // into a twin-city conurbation!); nearby VILLAGES are organically engulfed inside the sprawling urban fabric!
            var neighbors = NeighborOffsetsMetres;
            if (neighbors != null)
            {
                for (int i = 0; i < neighbors.Length; i++)
                {
                    var off = neighbors[i];
                    float d = off.magnitude;
                    if (d < 30f || d > 680f) continue;
                    float cos = Vector2.Dot(dir, off / d);
                    if (cos <= .25f) continue;
                    float limit = Mathf.Max(innerFloor, d * .50f);
                    float blend = Mathf.SmoothStep(.25f, .88f, cos);
                    r = Mathf.Min(r, Mathf.Lerp(r, limit, blend));
                }
            }
            return r;
        }

        /// <summary>
        /// Inner urban core radius (metres) used for placing central intercity rail stations right at the edge of the
        /// dense downtown/mid-ring hub (so mainline trains cut through outer suburbs into the central city hub station!).
        /// </summary>
        internal float StationCoreRadiusToward(Vector2 localDir)
        {
            if (Village) return IsModernMetropolis ? 22f : 13f;
            if (!IsModernMetropolis) return UrbanOuterRadiusMetres;
            int mat = ModernMaturity;
            float coreR = mat >= 2 ? 116f : mat == 1 ? 92f : 74f;
            float outer = ModernOuterRadiusAt(Mathf.Atan2(localDir.y, localDir.x));
            return Mathf.Min(coreR, outer);
        }

        /// <summary>Directional outer urban radius (metres) used for placing intercity stations & highway junctions.</summary>
        internal float UrbanOuterRadiusToward(Vector2 localDir) => StationCoreRadiusToward(localDir);

        internal TownModernStage ModernStage
        {
            get
            {
                if (PioneerFounded && Completed < Lots.Length) return TownModernStage.Historic;
                if (ModernStageOverride >= 0)
                    return (TownModernStage)Mathf.Clamp(ModernStageOverride, 0, (int)TownModernStage.Metropolis);
                // Technology alone cannot replace the founders' eight-house
                // settlement with a skyline. Keep paid modern works on reload.
                if (HasPioneerMilestones && !RingDemand(1,Site?.Population ?? 0) &&
                    ModernCompletedBlocks==0 && ActiveModernSites.Count==0) return TownModernStage.Historic;
                int frame = Time.frameCount;
                if (frame == modernStageFrame) return modernStageCache;
                modernStageFrame = frame;
                return modernStageCache = EvaluateModernStage();
            }
        }

        TownModernStage EvaluateModernStage()
        {
            {
                var city = Site?.City;
                if (city == null || !TechnologySystem.IsEnabled) return TownModernStage.Historic;
                TechnologySystem.EnsureLoaded();
                string culture = TechnologySystem.GetCultureOf(city);
                if (string.IsNullOrEmpty(culture)) return TownModernStage.Historic;
                int era = TechnologySystem.GetEraTier(culture);
                bool motor = TechnologySystem.HasTech(culture, "motorization") || TechnologySystem.HasTech(culture, "computing")
                             || TechnologySystem.HasTech(culture, "aviation") || TechnologySystem.HasTech(culture, "internet");
                bool electric = TechnologySystem.HasTech(culture, "electricity");
                // Era tiers: 7 industrial, 8 electric, 9 modern (computing)
                if (era >= 9 || (electric && motor)) return TownModernStage.Metropolis;
                if (era >= 7 || electric || TechnologySystem.HasTech(culture, "industrialization")) return TownModernStage.Industrial;
                return TownModernStage.Historic;
            }
        }

        /// <summary>Modern metropolis: glass towers, asphalt boulevards, expressways, metro & cars.</summary>
        internal bool IsModernMetropolis => ModernStage >= TownModernStage.Metropolis;

        // Small settlements can keep their old buildings when the surrounding
        // city industrialises. The clothes still follow the local technology.
        internal int WardrobeEra => ModernStage switch
        {
            TownModernStage.Metropolis => 5,
            TownModernStage.Industrial => Mathf.Max(4,AcceptedEra),
            _ => AcceptedEra
        };

        /// <summary>Industrial age or later: intercity railways reach the city.</summary>
        internal bool HasRailway => ModernStage >= TownModernStage.Industrial;

        /// <summary>
        /// In a modern metropolis the historic walls are protected heritage only: gates stay open day & night,
        /// curfew closures never trigger, and the ramparts no longer serve as a defensive line.
        /// </summary>
        internal bool WallsAreCeremonial => IsModernMetropolis;

        internal string ModernStageLabel => ModernStage switch
        {
            TownModernStage.Metropolis => "现代都市 · 古城墙为文保遗址",
            TownModernStage.Industrial => "工业时代 · 铁路通达",
            _ => ""
        };
    }
}
