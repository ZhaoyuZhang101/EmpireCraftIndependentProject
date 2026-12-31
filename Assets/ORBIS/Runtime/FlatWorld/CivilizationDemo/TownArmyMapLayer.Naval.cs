using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownArmyMapLayer
    {
        sealed class FleetMapVisual
        {
            public long FleetId;
            public uint RealmRgb;
            public EeUnitId Model;
            public Transform Root;
            public GameObject[] Ships;
            public MeshFilter[] Filters;
            public bool SeenThisFrame;
            public Realm LastRealm;
            public FleetData LastFleet;
            public MapMotion Motion;
            public int LastTile;
        }

        readonly List<(Realm realm, FleetData fleet, int seaTile)> activeFleets = new List<(Realm, FleetData, int)>();
        readonly Dictionary<long, FleetMapVisual> fleetVisuals = new Dictionary<long, FleetMapVisual>();
        readonly EeUnitMeshBank mapModels = new EeUnitMeshBank();
        readonly Dictionary<(int sea, int land), FlatBattleShore> shores = new Dictionary<(int,int), FlatBattleShore>();
        int shoreTerrainRevision = -1;
        FlatGeographicSurface shoreSurvey;
        FlatTerrainFacts shoreFacts;

        bool TryBattleShore(int sea, int land, out FlatBattleShore shore)
        {
            if (shoreTerrainRevision != map.EffectiveTerrainRevision || shoreSurvey != map.GeographicSurface || shoreFacts != map.Facts)
            {
                shores.Clear();
                shoreTerrainRevision = map.EffectiveTerrainRevision;
                shoreSurvey = map.GeographicSurface;
                shoreFacts = map.Facts;
            }
            if (!shores.TryGetValue((sea, land), out shore))
            {
                float metre = TownBattlefieldView.NominalMetre(map, tileAngle);
                FlatBattleShore.TryFit(map, sea, land, true, metre, out shore);
                for (int d = 0; shore == null && d < 4; d++)
                {
                    int neighbor = map.Neighbor(land, d);
                    if (neighbor != sea && EeCityMilitarySystem.SharesApproach(map, sea, neighbor))
                        FlatBattleShore.TryFit(map, neighbor, land, true, metre, out shore);
                }
                shores[(sea, land)] = shore;
            }
            return shore != null;
        }

        public int VisibleFleetCount { get; private set; }

        void CollectActiveFleets(EmpireWorld empire)
        {
            activeFleets.Clear();
            if (empire == null) return;
            foreach (var entry in EeCityMilitarySystem.AllActiveFleets(empire))
            {
                if (entry.realm == null || !entry.realm.Alive || entry.fleet == null || entry.fleet.warships <= 0) continue;
                if ((uint)entry.seaTile >= (uint)map.Count) continue;
                activeFleets.Add(entry);
            }
        }

        // Every battle here joins forces at most two cells apart, and nearly every pair on the map is further than that:
        // this settles those before their realms and shores are looked up.
        void DrawFleets(
            EmpireWorld empire,
            FlatScrollNavigator nav,
            Camera camera,
            TownDemoHud hud,
            PlanetLocation center,
            float visibleRadius,
            float time,
            float motionDt,
            bool showLabels)
        {
            VisibleFleetCount = 0;
            foreach (var fv in fleetVisuals.Values) fv.SeenThisFrame = false;
            var camRect = camera.pixelRect;
            var expandedRect = Rect.MinMaxRect(camRect.xMin - 80, camRect.yMin - 80, camRect.xMax + 80, camRect.yMax + 80);

            for (int i = 0; i < activeFleets.Count; i++)
            {
                var (realm, fleet, seaTile) = activeFleets[i];
                bool continuous = fleetVisuals.TryGetValue(fleet.id, out var prior) && prior.Motion.Ready &&
                    prior.LastFleet == fleet && prior.LastRealm == realm;
                int at = continuous ? prior.LastTile : seaTile;
                int next = seaTile;
                if (at != seaTile && (!EeCityMilitarySystem.TryMapSailedStep(fleet, at, out next) ||
                    !NearbyTiles(at, next)))
                {
                    // Do not draw a chord across a coastal headland on a new
                    // course or after a load that has no traversed water cells.
                    continuous = false;
                    at = next = seaTile;
                }
                var motion = continuous ? prior.Motion : default;
                var destination = TileLocation(next);
                float headingDeg = continuous ? motion.Heading : 90f;
                int tgtTile = EeCityMilitarySystem.GetFleetTargetTile(fleet);
                if (at != next) headingDeg = BearingDeg(TileLocation(at), destination);
                else if (tgtTile != seaTile && (uint)tgtTile < (uint)map.Count)
                    headingDeg = BearingDeg(destination, TileLocation(tgtTile));
                motion.Sample(destination, headingDeg, motionDt, tileAngle);
                var loc = motion.Position;
                headingDeg = motion.Heading;
                if (TownRoadNetwork.Separation(center, loc) > visibleRadius + tileAngle * 6f) continue;

                if (!TryPlaceOnMap(nav, loc, out Vector3 worldPos, out Quaternion surfaceRot, out Vector3 radialUp))
                    continue;
                Vector3 scr = camera.WorldToScreenPoint(worldPos);
                if (scr.z <= 0f || !expandedRect.Contains(scr)) continue;

                VisibleFleetCount++;
                var spec = EeCityMilitarySystem.PrimarySpecOfFleet(realm, fleet);
                uint rgb = RealmRgbOf(realm);
                var fv = EnsureFleetVisual(fleet, spec, rgb);
                fv.SeenThisFrame = true;
                fv.LastRealm = realm;
                fv.LastFleet = fleet;
                fv.Motion = motion;
                fv.LastTile = TownRoadNetwork.Separation(loc, destination) < tileAngle * 1e-6 ? next : at;

                float ppt = Mathf.Max(8f, nav.PixelsPerTile);
                float worldScale = nav.IsGlobe
                    ? Mathf.Clamp(0.0072f * (nav.Distance - 0.72f), 0.0036f, 0.0125f)
                    : Mathf.Clamp(tileAngle * (10.5f / ppt), tileAngle / 52f, tileAngle * 0.095f);

                float waveRoll = Mathf.Sin(time * 2.2f + fleet.id % 17 * 1.4f) * 3.5f;
                Quaternion facingRot = surfaceRot * Quaternion.Euler(0f, headingDeg, waveRoll);
                if (!fv.Root.gameObject.activeSelf) fv.Root.gameObject.SetActive(true);
                fv.Root.SetPositionAndRotation(worldPos + radialUp * (worldScale * 0.03f), facingRot);
                fv.Root.localScale = Vector3.one * (worldScale * 0.72f);

                int showShips = Mathf.Clamp((fleet.warships + 2) / 3, 1, fv.Ships.Length);
                var n = PlanetCoordinateSystem.SurfaceNormal(loc);
                var geographicUp = new Vector3((float)n.X, (float)n.Y, (float)n.Z);
                for (int s = 0; s < fv.Ships.Length; s++)
                {
                    if (s >= showShips)
                    {
                        if (fv.Ships[s].activeSelf) fv.Ships[s].SetActive(false);
                        continue;
                    }
                    if (!fv.Ships[s].activeSelf) fv.Ships[s].SetActive(true);
                    float lat = s == 0 ? 0f : (s == 1 ? -1.85f : 1.85f);
                    float dep = s == 0 ? 1.15f : -1.15f;
                    fv.Ships[s].transform.localPosition = new Vector3(lat, 0f, dep);
                    TownArchitecture.SetBuildProgress(fv.Ships[s], 1f, geographicUp);
                }

                if (showLabels && hud != null)
                {
                    Vector3 headWorld = fv.Root.TransformPoint(new Vector3(0f, 2.75f, 0f));
                    Vector3 headScr = camera.WorldToScreenPoint(headWorld);
                    if (headScr.z > 0f && camRect.Contains(headScr))
                    {
                        hud.PinArmyCompactChip(
                            -2000000L - Math.Abs(fleet.id),
                            spec.ShortTag,
                            fleet.warships * 60,
                            rgb,
                            false,
                            headScr,
                            null,
                            RtsArmType.Artillery,
                            Mathf.Clamp01(fleet.org / 100f), fleet: true);
                    }
                }
            }

            foreach (var pair in fleetVisuals)
                if (!pair.Value.SeenThisFrame && pair.Value.Root)
                {
                    pair.Value.Motion = default;
                    if (pair.Value.Root.gameObject.activeSelf) pair.Value.Root.gameObject.SetActive(false);
                }
        }

        FleetMapVisual EnsureFleetVisual(FleetData fleet, EeUnitSpec spec, uint rgb)
        {
            if (fleetVisuals.TryGetValue(fleet.id, out var existing) && existing.Root)
            {
                if (existing.Model != spec.Id || existing.RealmRgb != rgb)
                {
                    var newMesh = mapModels.Get(spec, rgb, true);
                    for (int i = 0; i < existing.Filters.Length; i++)
                        existing.Filters[i].sharedMesh = newMesh;
                    existing.Model = spec.Id;
                    existing.RealmRgb = rgb;
                }
                return existing;
            }

            var fRoot = new GameObject($"舰队_{fleet.id}") { layer = root.gameObject.layer }.transform;
            fRoot.SetParent(root, false);
            var ships = new GameObject[3];
            var filters = new MeshFilter[3];
            var mesh = mapModels.Get(spec, rgb, true);
            for (int i = 0; i < 3; i++)
            {
                var go = TownArchitecture.FortModel(fRoot, $"战舰_{i + 1}", mesh);
                filters[i] = go.GetComponent<MeshFilter>();
                ships[i] = go;
            }
            var created = new FleetMapVisual
            {
                FleetId = fleet.id,
                RealmRgb = rgb,
                Model = spec.Id,
                Root = fRoot,
                Ships = ships,
                Filters = filters
            };
            fleetVisuals[fleet.id] = created;
            return created;
        }

        void DisposeFleets()
        {
            foreach (var fv in fleetVisuals.Values)
                if (fv.Root) UnityEngine.Object.Destroy(fv.Root.gameObject);
            fleetVisuals.Clear();
            mapModels.Dispose();
        }
    }
}
