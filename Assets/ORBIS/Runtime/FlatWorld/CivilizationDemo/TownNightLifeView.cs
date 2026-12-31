using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Renders era-evolving city nightlife inside close-up 3D settlements:
    ///   - Ancient Curfew (古代宵禁): 6 torch-bearing patrolling Night-Watch Soldiers marching dark empty streets
    ///     with moving warm torchlight pools while all civilians remain indoors.
    ///   - Street Lamp Era (街灯初设): Cultural 3D street lamps (Palace Lanterns / Stone Toro / Bronze Braziers /
    ///     Iron Oil Lamps -> Cast-Iron Double Electric Lamps) lining inner & outer avenues, unlit by day and
    ///     glowing with warm radial light pools by night.
    ///   - Night Market Era (解除宵禁 · 夜市): Festive 3D night-market stalls with overhead glowing red/gold paper
    ///     lantern strings, warm light pools, and live stall vendors appearing ONLY at night!
    /// </summary>
    internal sealed class TownNightLifeView : IDisposable
    {
        sealed class LampNode
        {
            public Transform Root;
            public GameObject Post, GlowCore, Corona, GroundPool;
            public Vector3 LightLocalOffset;
            public PlanetLocation Location;
            public Vector3 Radial;
            public Quaternion Yaw;
            public TownBuildingShadows.Caster PostShadow;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        sealed class StallNode
        {
            public Transform Root;
            public GameObject Body, LanternGlow, Corona, GroundPool;
            public HanTownVillager Vendor;
            public PlanetLocation Location, VendorLocation;
            public Vector3 Radial;
            public Quaternion Yaw, VendorYaw;
            public TownBuildingShadows.Caster BodyShadow, VendorShadow;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        sealed class PatrolGuard
        {
            public HanTownVillager Actor;
            public GameObject TorchCorona, TorchPool;
            public TownBuildingShadows.Caster Shadow;
            public Vector2[] Path;
            public float[] CumLen;
            public float TotalLen;
            public float Phase;
            public float Speed;
            public float LaneOffset;
        }

        readonly Transform parent;
        readonly TownSettlement town;
        TownSite site;

        Transform root, lampsRoot, stallsRoot, patrolRoot;
        readonly List<LampNode> lamps = new List<LampNode>();
        readonly List<StallNode> stalls = new List<StallNode>();
        readonly List<PatrolGuard> patrols = new List<PatrolGuard>();

        int builtLayoutRevision = -1;
        TownNightStage builtStage = (TownNightStage)255;
        string builtFamily;
        bool builtModern;
        float patrolClock;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;
        bool disposed;

        internal int StreetLampCount => town.HasStreetLamps ? lamps.Count : 0;
        internal int LitStreetLampCount => town.IsNight && town.HasStreetLamps ? lamps.Count : 0;
        internal int ActiveNightMarketStallCount => town.HasNightMarket ? stalls.Count : 0;
        internal int ActivePatrolGuardCount { get; private set; }
        internal int AssignedPatrolGuardCount { get; private set; }

        internal TownNightLifeView(Transform parent, TownSettlement town, TownSite site)
        {
            this.parent = parent;
            this.town = town;
            this.site = site;
        }

        internal void Rebind(TownSite next)
        {
            if (site.ArchitectureFamily != next.ArchitectureFamily || site.Family != next.Family) ResetAll();
            site = next;
        }

        internal void Refresh(FlatScrollNavigator nav, bool detailed, bool running, TownBuildingShadows shadows, float dt)
        {
            ActivePatrolGuardCount = AssignedPatrolGuardCount = 0;
            if (disposed || town.Village || !detailed)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }

            var stage = town.NightLifeStage;
            bool needLamps = town.HasStreetLamps;
            bool needStalls = town.HasNightMarket;
            bool needPatrols = town.IsNight;

            if (!needLamps && !needStalls && !needPatrols)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }

            if (builtLayoutRevision != town.UrbanLayoutRevision || builtStage != stage ||
                builtFamily != site.ArchitectureFamily || builtModern != town.IsModernMetropolis)
            {
                builtModern = town.IsModernMetropolis;
                RebuildProps(stage);
                if (patrols.Count > 0)
                {
                    ClearPatrols();
                    if (needPatrols) BuildPatrolGuards();
                }
                builtLayoutRevision = town.UrbanLayoutRevision;
                builtStage = stage;
                builtFamily = site.ArchitectureFamily;
            }

            if (!root)
            {
                root = TownDemoView.Child(parent, "夜城灯火与巡夜");
                lampsRoot = TownDemoView.Child(root, "街道路灯");
                stallsRoot = TownDemoView.Child(root, "夜市摊位");
                patrolRoot = TownDemoView.Child(root, "巡夜士兵");
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            var frame = parent.localToWorldMatrix;
            bool frameChanged = lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas;
            if (frameChanged)
            {
                for (int i = 0; i < lamps.Count; i++) lamps[i].SurfaceRevision = -1;
                for (int i = 0; i < stalls.Count; i++) stalls[i].SurfaceRevision = -1;
                lastChart = nav;
                lastFrame = frame;
            }

            // 1. Cultural Street Lamps (visible day & night once unlocked; glow + light pools ONLY at night!)
            if (lampsRoot) lampsRoot.gameObject.SetActive(needLamps);
            if (needLamps)
            {
                bool lit = town.IsNight;
                for (int i = 0; i < lamps.Count; i++)
                {
                    var l = lamps[i];
                    if (l.SurfaceRevision != nav.TownSurfaceRevision)
                    {
                        l.Placed = TownDemoView.Place(l.Root, nav, l.Location, site.Scale);
                        if (l.Placed) l.Root.rotation *= l.Yaw;
                        l.SurfaceRevision = nav.TownSurfaceRevision;
                    }
                    if (!l.Placed) continue;
                    if (l.GlowCore.activeSelf != lit) l.GlowCore.SetActive(lit);
                    if (l.Corona && l.Corona.activeSelf != lit) l.Corona.SetActive(lit);
                    if (l.GroundPool && l.GroundPool.activeSelf != lit) l.GroundPool.SetActive(lit);
                    shadows?.Draw(ref l.PostShadow, l.Post, l.Radial, 1f, 1f);
                }
            }

            // 2. Festive Night Market Stalls & Stall Vendors (appear ONLY at night once curfew is lifted!)
            if (stallsRoot) stallsRoot.gameObject.SetActive(needStalls);
            if (needStalls)
            {
                for (int i = 0; i < stalls.Count; i++)
                {
                    var s = stalls[i];
                    if (s.SurfaceRevision != nav.TownSurfaceRevision)
                    {
                        s.Placed = TownDemoView.Place(s.Root, nav, s.Location, site.Scale);
                        if (s.Placed) s.Root.rotation *= s.Yaw;
                        s.SurfaceRevision = nav.TownSurfaceRevision;
                    }
                    if (!s.Placed) continue;
                    shadows?.Draw(ref s.BodyShadow, s.Body, s.Radial, 1f, 1f);
                    if (s.Vendor && TownDemoView.Place(s.Vendor.transform, nav, s.VendorLocation, site.Scale))
                    {
                        var north = s.Vendor.transform.forward;
                        s.Vendor.transform.rotation *= s.VendorYaw;
                        s.Vendor.SetWardrobeEra(town.WardrobeEra);
                        s.Vendor.SetMotion(0f, running);
                        s.Vendor.SetMapFooting(nav.IsAtlas ? s.Radial : Vector3.zero, nav.IsAtlas ? north : Vector3.zero);
                        shadows?.DrawResident(ref s.VendorShadow, s.Vendor, s.Radial);
                    }
                }
            }

            // 3. Torch-Bearing Patrolling Night-Watch Soldiers (巡夜士兵队 — active at night!)
            if (patrolRoot) patrolRoot.gameObject.SetActive(needPatrols);
            if (needPatrols)
            {
                if (patrols.Count == 0) BuildPatrolGuards();
                if (running) patrolClock += Mathf.Clamp(dt, 0f, 0.25f);
                // Strict ancient curfew fields more visible torch patrols across hushed streets;
                // lamp-lit night-market eras still keep 3–4 guards patrolling the festivities!
                int wantPatrols = town.CurfewActive ? patrols.Count : Mathf.Min(patrols.Count, 3);
                if (site.City != null)
                    wantPatrols = Mathf.Min(wantPatrols, town.UnassignedInfantry - town.DrillSlots);
                // A guard outside the camera still occupies a real post.
                AssignedPatrolGuardCount = wantPatrols;
                for (int i = 0; i < patrols.Count; i++)
                {
                    var g = patrols[i];
                    bool active = i < wantPatrols;
                    if (!active)
                    {
                        if (g.Actor.gameObject.activeSelf) g.Actor.gameObject.SetActive(false);
                        if (g.TorchCorona && g.TorchCorona.activeSelf) g.TorchCorona.SetActive(false);
                        if (g.TorchPool && g.TorchPool.activeSelf) g.TorchPool.SetActive(false);
                        continue;
                    }
                    SamplePatrol(g, patrolClock, out var pos2D, out var facing2D, out bool walking);
                    var loc = site.Offset(pos2D);
                    if (!TownDemoView.Place(g.Actor.transform, nav, loc, site.Scale))
                    {
                        if (g.TorchCorona) g.TorchCorona.SetActive(false);
                        if (g.TorchPool) g.TorchPool.SetActive(false);
                        continue;
                    }
                    var north = g.Actor.transform.forward;
                    float yaw = Mathf.Atan2(facing2D.x, facing2D.y) * Mathf.Rad2Deg;
                    g.Actor.transform.rotation *= Quaternion.Euler(0f, yaw, 0f);
                    g.Actor.SetMotion(running && walking ? 0.92f : 0f, false);
                    g.Actor.SetNightWatchTorch(true);

                    var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                    Vector3 radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
                    g.Actor.SetMapFooting(nav.IsAtlas ? radial : Vector3.zero, nav.IsAtlas ? north : Vector3.zero);
                    shadows?.DrawResident(ref g.Shadow, g.Actor, radial);

                    if (g.TorchCorona && TownDemoView.Place(g.TorchCorona.transform, nav, loc, site.Scale))
                    {
                        g.TorchCorona.transform.rotation *= Quaternion.Euler(0f, yaw, 0f);
                        g.TorchCorona.SetActive(true);
                    }
                    if (g.TorchPool && TownDemoView.Place(g.TorchPool.transform, nav, loc, site.Scale))
                    {
                        g.TorchPool.SetActive(true);
                    }
                    ActivePatrolGuardCount++;
                }
            }
        }

        /// <summary>
        /// Feeds ALL active patrol torches, lit cultural/electric street lamps, and glowing night-market stalls
        /// into the 24-light physical TownWatchLighting shader system!
        /// </summary>
        internal void CollectDynamicLights(List<TownWatchLighting.PointLight> target)
        {
            if (disposed || !town.IsNight || town.Village) return;
            bool electric = town.NightLifeStage >= TownNightStage.ElectricNight;

            // 1. Patrolling night-watch torches (warm leaping amber firelight!)
            for (int i = 0; i < patrols.Count; i++)
            {
                var g = patrols[i];
                if (!g.Actor || !g.Actor.gameObject.activeInHierarchy) continue;
                if (g.Actor.TryWatchFlame(out var pt))
                {
                    float scale = g.Actor.transform.lossyScale.y;
                    target.Add(new TownWatchLighting.PointLight
                    {
                        PosInvRadius = new Vector4(pt.x, pt.y, pt.z, 1f / (5.4f * Mathf.Max(1e-5f, scale))),
                        LinearColorCone = new Vector4(0.68f, 0.25f, 0.055f, 0f),
                        FlickerAmp = 0.085f,
                        Phase = i * 2.31f,
                        PriorityBias = 0.02f
                    });
                }
            }

            // 2. Lit Street Lamps (physical hooded downward cone, calibrated color temperature!)
            if (town.HasStreetLamps)
            {
                float radiusM = electric ? 8.2f : 6.8f;
                // Electric: warm incandescent tungsten-gold (~3000K, NOT ghostly cold white!)
                // Oil/Palace: rich candle/oil golden-amber (~2200K)
                Vector4 colCone = electric
                    ? new Vector4(0.84f, 0.60f, 0.30f, 0.52f)
                    : new Vector4(0.76f, 0.34f, 0.088f, 0.44f);
                float flicker = electric ? 0f : 0.032f;

                for (int i = 0; i < lamps.Count; i++)
                {
                    var l = lamps[i];
                    if (!l.Placed || !l.GlowCore || !l.GlowCore.activeInHierarchy) continue;
                    var pos = l.Root.TransformPoint(l.LightLocalOffset);
                    float scale = l.Root.lossyScale.y;
                    target.Add(new TownWatchLighting.PointLight
                    {
                        PosInvRadius = new Vector4(pos.x, pos.y, pos.z, 1f / (radiusM * Mathf.Max(1e-5f, scale))),
                        LinearColorCone = colCone,
                        FlickerAmp = flicker,
                        Phase = i * 1.73f,
                        PriorityBias = 0.03f
                    });
                }
            }

            // 3. Festive Night Market Stalls (cozy vermilion-amber lantern glow illuminating counter, vendor & shoppers!)
            if (town.HasNightMarket)
            {
                float radiusM = electric ? 7.0f : 6.4f;
                Vector4 colCone = electric
                    ? new Vector4(0.82f, 0.38f, 0.11f, 0.18f)
                    : new Vector4(0.86f, 0.31f, 0.082f, 0.18f);
                for (int i = 0; i < stalls.Count; i++)
                {
                    var s = stalls[i];
                    if (!s.Placed || !s.Root || !s.Root.gameObject.activeInHierarchy) continue;
                    // Front eave where the 5 paper lanterns hang (local -Z faces the street)
                    var pos = s.Root.TransformPoint(new Vector3(0f, 1.85f, -0.78f));
                    float scale = s.Root.lossyScale.y;
                    target.Add(new TownWatchLighting.PointLight
                    {
                        PosInvRadius = new Vector4(pos.x, pos.y, pos.z, 1f / (radiusM * Mathf.Max(1e-5f, scale))),
                        LinearColorCone = colCone,
                        FlickerAmp = 0.025f,
                        Phase = i * 2.89f,
                        PriorityBias = 0.035f
                    });
                }
            }
        }

        void RebuildProps(TownNightStage stage)
        {
            ClearPropsOnly();
            if (!root)
            {
                root = TownDemoView.Child(parent, "夜城灯火与巡夜");
                lampsRoot = TownDemoView.Child(root, "街道路灯");
                stallsRoot = TownDemoView.Child(root, "夜市摊位");
                patrolRoot = TownDemoView.Child(root, "巡夜士兵");
            }

            var streets = town.ActiveCrowdStreets();
            bool electric = stage >= TownNightStage.ElectricNight;

            // 1. Place Cultural Street Lamps along sidewalks of main inner & outer avenues
            if (stage >= TownNightStage.OilLamps)
            {
                var postMesh = TownArchitecture.StreetLampPostMesh(site.ArchitectureFamily, stage);
                var glowMesh = TownArchitecture.StreetLampGlowMesh(site.ArchitectureFamily, stage);
                var coronaMesh = TownArchitecture.StreetLampCoronaMesh(site.ArchitectureFamily, stage);
                var lightOffset = TownArchitecture.StreetLampLightLocalOffset(site.ArchitectureFamily, stage);
                // True albedo-multiplied ground light pools (Blend DstColor One): preserves 100% cobblestone & brick texture!
                Color32 poolCol = electric
                    ? new Color32(255, 194, 112, 170)
                    : new Color32(255, 166, 66, 175);
                float poolRadius = electric ? 4.8f : 4.2f;
                float spacing = electric ? 7.2f : 6.6f;

                var placedPositions = new List<Vector2>();
                int lampCap = town.UrbanExpansionTier >= 2 ? 26 : (town.UrbanExpansionTier == 1 ? 22 : 16);

                for (int sIdx = 0; sIdx < streets.Length && placedPositions.Count < lampCap; sIdx++)
                {
                    var st = streets[sIdx];
                    if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Points.Length < 2) continue;
                    float visualHw = town.StreetVisualHalfWidth(st, sIdx);
                    float lampOffset = builtModern ? visualHw * 0.90f : (st.HalfWidth + 0.48f);
                    float buildingClear = builtModern ? 1.35f : 1.95f;
                    float segAcc = 2.4f;
                    int sideToggle = sIdx & 1;
                    for (int k = 0; k < st.Points.Length - 1 && placedPositions.Count < lampCap; k++)
                    {
                        var a = st.Points[k];
                        var b = st.Points[k + 1];
                        float segLen = Vector2.Distance(a, b);
                        if (segLen < 0.2f) continue;
                        var dir = (b - a) / segLen;
                        var right = new Vector2(dir.y, -dir.x);

                        float d = segAcc;
                        while (d <= segLen - 1.6f && placedPositions.Count < lampCap)
                        {
                            float sideSign = (sideToggle++ & 1) == 0 ? 1f : -1f;
                            var pt = a + dir * d + right * (sideSign * lampOffset);
                            if (IsClearForProp(pt, buildingClear, placedPositions, electric ? 4.4f : 3.65f)
                                && (!builtModern || !HitsAnyCarriageway(pt, streets, sIdx)))
                            {
                                placedPositions.Add(pt);
                                // Face lamp arm inward toward street center (-sideSign * right)
                                var inward = -right * sideSign;
                                float yaw = Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg;
                                AddLamp(pt, yaw, postMesh, glowMesh, coronaMesh, lightOffset, electric, poolRadius, poolCol, placedPositions.Count);
                            }
                            d += spacing;
                        }
                        segAcc = Mathf.Max(1.0f, d - segLen);
                    }
                }
            }

            // 2. Place Festive Night Market Stalls along Trade / Civic avenues & Market Plaza
            if (stage >= TownNightStage.NightMarket)
            {
                var stallPositions = new List<Vector2>();
                int stallCap = electric ? 10 : 8;
                Color32 marketPoolCol = electric
                    ? new Color32(255, 172, 82, 162)
                    : new Color32(255, 144, 56, 166);
                float marketPoolRadius = electric ? 4.0f : 3.85f;

                // Prioritize Trade & Civic streets first so the Night Market clusters naturally around the bazaar & heart of the city!
                for (int pass = 0; pass < 2 && stallPositions.Count < stallCap; pass++)
                {
                    for (int sIdx = 0; sIdx < streets.Length && stallPositions.Count < stallCap; sIdx++)
                    {
                        var st = streets[sIdx];
                        if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Points.Length < 2) continue;
                        bool prime = st.Use == TownDistrict.Trade || st.Use == TownDistrict.Civic;
                        if (pass == 0 && !prime) continue;
                        if (pass == 1 && prime) continue;

                        for (int k = 0; k < st.Points.Length - 1 && stallPositions.Count < stallCap; k++)
                        {
                            var a = st.Points[k];
                            var b = st.Points[k + 1];
                            float segLen = Vector2.Distance(a, b);
                            if (segLen < 2.4f) continue;
                            var dir = (b - a) / segLen;
                            var right = new Vector2(dir.y, -dir.x);

                            float visualHw = town.StreetVisualHalfWidth(st, sIdx);
                            float stallOffset = builtModern ? visualHw * 0.94f : (st.HalfWidth + 1.15f);
                            float stallClear = builtModern ? 2.00f : 2.55f;
                            for (float d = 1.6f; d <= segLen - 1.6f && stallPositions.Count < stallCap; d += 3.65f)
                            {
                                for (int side = -1; side <= 1 && stallPositions.Count < stallCap; side += 2)
                                {
                                    var pt = a + dir * d + right * (side * stallOffset);
                                    if (!IsClearForProp(pt, stallClear, stallPositions, 3.35f)) continue;
                                    if (builtModern && HitsAnyCarriageway(pt, streets, sIdx)) continue;
                                    // Keep night-market stalls inside the city interior!
                                    if (pt.sqrMagnitude > 26f * 26f && town.UrbanExpansionTier == 0) continue;
                                    stallPositions.Add(pt);
                                    // Stall front faces -Z in local mesh -> point local -Z toward road center (-side * right)
                                    var toRoad = -right * side;
                                    float yaw = Mathf.Atan2(-toRoad.x, -toRoad.y) * Mathf.Rad2Deg;
                                    AddStall(pt, toRoad, yaw, stallPositions.Count - 1, electric, marketPoolRadius, marketPoolCol);
                                }
                            }
                        }
                    }
                }
            }
        }

        void AddLamp(Vector2 pos2D, float yawDeg, Mesh postMesh, Mesh glowMesh, Mesh coronaMesh, Vector3 lightLocalOffset, bool electric, float poolRadius, Color32 poolCol, int idx)
        {
            var holder = TownDemoView.Child(lampsRoot, $"街灯_{idx}");
            var loc = site.Offset(pos2D);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            var radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
            var post = TownArchitecture.FortModel(holder, "灯柱", postMesh);
            TownArchitecture.SetBuildProgress(post, 1f, radial);
            var glow = TownArchitecture.NightEmissiveObject(holder, "灯芯", glowMesh);
            var corona = TownArchitecture.NightCoronaObject(holder, "光学灯晕", coronaMesh, steady: electric);
            var pool = TownArchitecture.NightGlowPoolObject(holder, "地面余晖", poolRadius, poolCol, lightLocalOffset);
            glow.SetActive(false);
            corona.SetActive(false);
            pool.SetActive(false);

            lamps.Add(new LampNode
            {
                Root = holder,
                Post = post,
                GlowCore = glow,
                Corona = corona,
                GroundPool = pool,
                LightLocalOffset = lightLocalOffset,
                Location = loc,
                Radial = radial,
                Yaw = Quaternion.Euler(0f, yawDeg, 0f)
            });
        }

        void AddStall(Vector2 pos2D, Vector2 toRoad, float yawDeg, int idx, bool electric, float poolRadius, Color32 poolCol)
        {
            int variant = idx % 3;
            var holder = TownDemoView.Child(stallsRoot, $"夜市摊_{idx + 1}");
            var loc = site.Offset(pos2D);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            var radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z);

            var bodyMesh = TownArchitecture.NightMarketStallBodyMesh(site.ArchitectureFamily, variant, electric);
            var glowMesh = TownArchitecture.NightMarketStallGlowMesh(variant, electric);
            var coronaMesh = TownArchitecture.NightMarketStallCoronaMesh(variant, electric);
            var body = TownArchitecture.FortModel(holder, "摊棚", bodyMesh);
            TownArchitecture.SetBuildProgress(body, 1f, radial);
            var lanterns = TownArchitecture.NightEmissiveObject(holder, "夜市灯笼", glowMesh);
            var corona = TownArchitecture.NightCoronaObject(holder, "夜市灯晕", coronaMesh, steady: false);
            var pool = TownArchitecture.NightGlowPoolObject(holder, "夜市暖晖", poolRadius, poolCol, new Vector3(0f, 0f, -0.55f));

            // Live stall vendor standing behind the serving counter facing the street!
            var vendorPos = pos2D - toRoad * 0.42f;
            var vendor = HanTownVillager.Create(stallsRoot, 7600 + idx, site.Family, site.Key ^ (5171 + idx * 43));
            vendor.SetLife(variant == 0 ? TownProfession.Cook : TownProfession.Merchant, 0, town.WardrobeEra);
            if (builtModern) vendor.SetModernOutfit(HanTownVillager.ModernOutfitFor(vendor.Profession, 7600 + idx));
            vendor.name = $"夜市摊主_{idx + 1}";

            stalls.Add(new StallNode
            {
                Root = holder,
                Body = body,
                LanternGlow = lanterns,
                Corona = corona,
                GroundPool = pool,
                Vendor = vendor,
                Location = loc,
                VendorLocation = site.Offset(vendorPos),
                Radial = radial,
                Yaw = Quaternion.Euler(0f, yawDeg, 0f),
                VendorYaw = Quaternion.Euler(0f, Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg, 0f)
            });
        }

        /// <summary>
        /// True when a candidate sidewalk lamp lands inside ANY street's asphalt carriageway or perpendicular intersection
        /// (guarantees 100% of streetlamps stand strictly on outer sidewalks with zero poles in car lanes!).
        /// </summary>
        bool HitsAnyCarriageway(Vector2 pt, TownStreet[] streets, int hostIdx)
        {
            for (int i = 0; i < streets.Length; i++)
            {
                var st = streets[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Points == null || st.Points.Length < 2) continue;
                float hw = town.StreetVisualHalfWidth(st, i);
                // Strictly clear of host carriageway (< 0.78*hw) AND strictly clear of any crossing street & junction (< 1.12*hw)!
                float clear = i == hostIdx ? hw * 0.78f : hw * 1.12f;
                float clearSq = clear * clear;
                for (int k = 0; k < st.Points.Length - 1; k++)
                {
                    Vector2 a = st.Points[k], b = st.Points[k + 1], ab = b - a;
                    float lenSq = ab.sqrMagnitude;
                    float t = lenSq > 1e-4f ? Mathf.Clamp01(Vector2.Dot(pt - a, ab) / lenSq) : 0f;
                    if ((pt - (a + ab * t)).sqrMagnitude < clearSq) return true;
                }
            }
            return false;
        }

        void BuildPatrolGuards()
        {
            if (!patrolRoot) return;
            var streets = town.ActiveCrowdStreets();
            var routes = new List<(TownStreet st, float visualHw)>();
            for (int i = 0; i < streets.Length; i++)
            {
                var st = streets[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Points.Length < 2) continue;
                float visualHw = town.StreetVisualHalfWidth(st, i);
                routes.Add((st, visualHw));
            }
            if (routes.Count == 0) return;

            int guardCount = Mathf.Min(8, Mathf.Max(6, town.UrbanExpansionTier >= 1 ? 8 : 6));
            var torchCoronaMesh = TownArchitecture.TorchCoronaMesh();

            for (int i = 0; i < guardCount; i++)
            {
                var (st, visualHw) = routes[i % routes.Count];
                var pts = st.Points;
                var cum = new float[pts.Length];
                for (int k = 1; k < pts.Length; k++)
                    cum[k] = cum[k - 1] + Vector2.Distance(pts[k - 1], pts[k]);
                float total = cum[cum.Length - 1];
                if (total < 1.5f) continue;

                var actor = HanTownVillager.Create(patrolRoot, 8200 + i, site.Family, site.Key ^ (7309 + i * 59));
                actor.SetGuardRole(TownGuardRole.Infantry);
                actor.SetNightWatchTorch(true);
                actor.name = $"巡夜士兵_{i + 1}";

                var corona = TownArchitecture.NightCoronaObject(patrolRoot, $"火把光晕_{i + 1}", torchCoronaMesh, steady: false);
                var torchPool = TownArchitecture.NightGlowPoolObject(patrolRoot, $"火把地光_{i + 1}", 3.35f, new Color32(255, 138, 48, 168));
                float sideSign = (i & 1) == 0 ? 1f : -1f;

                patrols.Add(new PatrolGuard
                {
                    Actor = actor,
                    TorchCorona = corona,
                    TorchPool = torchPool,
                    Path = pts,
                    CumLen = cum,
                    TotalLen = total,
                    Phase = (i * 0.37f) * total,
                    Speed = 1.05f + (i % 3) * 0.08f,
                    LaneOffset = town.IsModernMetropolis ? sideSign * visualHw * 0.85f : sideSign * 0.36f
                });
            }
        }

        static void SamplePatrol(PatrolGuard g, float clock, out Vector2 pos, out Vector2 facing, out bool walking)
        {
            float inset = Mathf.Min(1.2f, g.TotalLen * 0.16f);
            float usable = Mathf.Max(0.5f, g.TotalLen - inset * 2f);
            float legTime = usable / g.Speed;
            const float pauseTime = 1.6f;
            float cycle = (legTime + pauseTime) * 2f;
            float t = Mathf.Repeat(clock + g.Phase, cycle);

            float dist;
            bool forward;
            if (t < legTime)
            {
                dist = inset + t * g.Speed;
                forward = true;
                walking = true;
            }
            else if (t < legTime + pauseTime)
            {
                dist = inset + usable;
                forward = true;
                walking = false;
            }
            else if (t < legTime * 2f + pauseTime)
            {
                dist = inset + usable - (t - legTime - pauseTime) * g.Speed;
                forward = false;
                walking = true;
            }
            else
            {
                dist = inset;
                forward = false;
                walking = false;
            }

            int seg = 1;
            while (seg < g.CumLen.Length - 1 && dist > g.CumLen[seg]) seg++;
            float segLen = Mathf.Max(0.001f, g.CumLen[seg] - g.CumLen[seg - 1]);
            float u = Mathf.Clamp01((dist - g.CumLen[seg - 1]) / segLen);
            var a = g.Path[seg - 1];
            var b = g.Path[seg];
            var dir = (b - a) / segLen;
            var right = new Vector2(dir.y, -dir.x);
            pos = Vector2.Lerp(a, b, u) + right * g.LaneOffset;
            facing = forward ? dir : -dir;
        }

        bool IsClearForProp(Vector2 pt, float buildingClear, List<Vector2> existing, float minPeerDist)
        {
            // Avoid clustering too close to other lamps/stalls
            float minSq = minPeerDist * minPeerDist;
            for (int i = 0; i < existing.Count; i++)
                if ((existing[i] - pt).sqrMagnitude < minSq) return false;

            // Stay clear of inner Lots
            float lotSq = buildingClear * buildingClear;
            for (int i = 0; i < town.Lots.Length; i++)
                if ((town.Lots[i].Position - pt).sqrMagnitude < lotSq) return false;

            // Stay clear of Expansion Lots
            var exp = town.ExpansionLots;
            float expSq = (buildingClear - 0.35f) * (buildingClear - 0.35f);
            for (int i = 0; i < exp.Length; i++)
                if (exp[i].Ring <= town.UrbanExpansionTier && (exp[i].Position - pt).sqrMagnitude < expSq) return false;

            // Stay clear of wall sections & gate portals!
            if (town.FortificationsStarted && !town.InnerWallCleared)
            {
                var secs = town.FortificationLayout.Sections;
                for (int i = 0; i < secs.Length; i++)
                {
                    var s = secs[i];
                    var rel = pt - s.Center;
                    float along = Mathf.Abs(Vector2.Dot(rel, s.Tangent));
                    float perp = Mathf.Abs(Vector2.Dot(rel, s.Inward));
                    if (along <= s.Length * 0.5f + 0.65f && perp <= (s.Gate ? 2.15f : 1.05f)) return false;
                }
            }
            return true;
        }

        void ClearPropsOnly()
        {
            for (int i = 0; i < lamps.Count; i++)
                if (lamps[i].Root) UnityEngine.Object.Destroy(lamps[i].Root.gameObject);
            lamps.Clear();

            for (int i = 0; i < stalls.Count; i++)
            {
                if (stalls[i].Root) UnityEngine.Object.Destroy(stalls[i].Root.gameObject);
                if (stalls[i].Vendor) UnityEngine.Object.Destroy(stalls[i].Vendor.gameObject);
            }
            stalls.Clear();
        }

        void ClearPatrols()
        {
            for (int i = 0; i < patrols.Count; i++)
            {
                if (patrols[i].Actor) UnityEngine.Object.Destroy(patrols[i].Actor.gameObject);
                if (patrols[i].TorchCorona) UnityEngine.Object.Destroy(patrols[i].TorchCorona);
                if (patrols[i].TorchPool) UnityEngine.Object.Destroy(patrols[i].TorchPool);
            }
            patrols.Clear();
        }

        void ResetAll()
        {
            ClearPropsOnly();
            ClearPatrols();
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = lampsRoot = stallsRoot = patrolRoot = null;
            builtLayoutRevision = -1;
            builtStage = (TownNightStage)255;
            builtFamily = null;
            builtModern = false;
            lastChart = null;
            ActivePatrolGuardCount = AssignedPatrolGuardCount = 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ResetAll();
        }
    }
}
