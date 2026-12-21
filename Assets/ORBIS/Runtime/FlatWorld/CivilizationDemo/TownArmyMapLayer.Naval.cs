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
        bool FarApart(int tileA, int tileB)
        {
            int dx = Math.Abs(tileA % map.Width - tileB % map.Width);
            return Math.Abs(tileA / map.Width - tileB / map.Width) > 2 || Math.Min(dx, map.Width - dx) > 2;
        }

        float TileSeparation(int tileA, int tileB)
        {
            int w = map.Width;
            int ax = tileA % w, ay = tileA / w;
            int bx = tileB % w, by = tileB / w;
            int dx = Math.Abs(ax - bx);
            if (dx > w / 2) dx = w - dx;
            int dy = Math.Abs(ay - by);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        void DetectNavalAndLittoralBattles(EmpireWorld empire)
        {
            if (empire == null || activeFleets.Count == 0) return;

            var engagedFleets = new HashSet<long>();
            var engagedCorps = new HashSet<long>();
            for (int i = 0; i < ActiveFieldBattles.Count; i++)
            {
                var eb = ActiveFieldBattles[i];
                if (eb.AttackerFleet != null) engagedFleets.Add(eb.AttackerFleet.id);
                if (eb.DefenderFleet != null) engagedFleets.Add(eb.DefenderFleet.id);
                if (eb.AttackerCorps != null) engagedCorps.Add(eb.AttackerCorps.id);
                if (eb.DefenderCorps != null) engagedCorps.Add(eb.DefenderCorps.id);
            }

            // 1. Naval Battles (Sea Fleet vs Sea Fleet on open/coastal ocean!)
            for (int i = 0; i < activeFleets.Count; i++)
            {
                var (rA, fA, tA) = activeFleets[i];
                if (engagedFleets.Contains(fA.id) || fA.task == "retreat") continue;

                for (int j = i + 1; j < activeFleets.Count; j++)
                {
                    var (rB, fB, tB) = activeFleets[j];
                    if (FarApart(tA, tB)) continue;
                    if (rA == rB || engagedFleets.Contains(fB.id) || fB.task == "retreat" || !rA.IsAtWarWith(rB)) continue;
                    if (!EeCityMilitarySystem.SharesApproach(map, tA, tB)) continue;

                    long key = MakeNavalBattleKey(fA.id, fB.id, isLittoral: false);
                    var loc = tA == tB ? TileLocation(tA) : LerpLoc(TileLocation(tA), TileLocation(tB), 0.5f);
                    var sim = Ck3BattleSimulation.CreateEeTheaterBattle(
                        empire, key, tA, Ck3TerrainType.OpenSea, false, EeBattleTheater.Naval,
                        rA, RealmRgbOf(rA), null, fA, $"{rA.Name}水师提督", 14,
                        rB, RealmRgbOf(rB), null, fB, $"{rB.Name}水师提督", 14);
                    if (!sim.TryClaimFleets(fA, fB)) continue;
                    engagedFleets.Add(fA.id);
                    engagedFleets.Add(fB.id);

                    var enc = new FieldBattleEncounter
                    {
                        Key = key,
                        Tile = tA,
                        Theater = EeBattleTheater.Naval,
                        Location = loc,
                        AttackerRealm = rA,
                        DefenderRealm = rB,
                        AttackerFleet = fA,
                        DefenderFleet = fB,
                        AttackerTotal = sim.Attacker.AliveSoldiers,
                        DefenderTotal = sim.Defender.AliveSoldiers,
                        Ck3Sim = sim
                    };
                    encountersByKey[key] = enc;
                    ActiveFieldBattles.Add(enc);
                    break;
                }
            }

            // 2. Littoral Battles (Land vs Sea: Offshore Sea Fleet vs Hostile Coastal Land Corps!)
            for (int i = 0; i < activeFleets.Count; i++)
            {
                var (rSea, fSea, tSea) = activeFleets[i];
                if (engagedFleets.Contains(fSea.id) || fSea.task == "retreat") continue;

                for (int j = 0; j < activeCorps.Count; j++)
                {
                    var (rLand, cLand, tLand) = activeCorps[j];
                    if (FarApart(tSea, tLand)) continue;
                    if (rSea == rLand || engagedCorps.Contains(cLand.id) || cLand.task == "retreat" || !rSea.IsAtWarWith(rLand))
                        continue;
                    if (TileSeparation(tSea, tLand) > 2.35f || !EeCityMilitarySystem.CanEngageShore(map, tSea, tLand)) continue;

                    long key = MakeNavalBattleKey(fSea.id, cLand.id, isLittoral: true);
                    var loc = TileLocation(tLand);
                    if (TryBattleShore(tSea, tLand, out var shore))
                    {
                        var coast = shore.Center;
                        loc = new PlanetLocation(coast.Longitude * Math.PI / 180, coast.Latitude * Math.PI / 180);
                    }
                    ResolveCommander(empire, rLand, cLand, out string landCmd, out int landMartial);
                    var sim = Ck3BattleSimulation.CreateEeTheaterBattle(
                        empire, key, tLand, Ck3TerrainType.CoastLittoral, false, EeBattleTheater.Littoral,
                        rSea, RealmRgbOf(rSea), null, fSea, $"{rSea.Name}远征舰队司令", 15,
                        rLand, RealmRgbOf(rLand), cLand, null, landCmd, landMartial);
                    if (!sim.TryClaimFleets(fSea, null)) continue;
                    engagedFleets.Add(fSea.id);
                    engagedCorps.Add(cLand.id);

                    var enc = new FieldBattleEncounter
                    {
                        Key = key,
                        Tile = tLand,
                        Theater = EeBattleTheater.Littoral,
                        Shore = shore,
                        Location = loc,
                        AttackerRealm = rSea,
                        DefenderRealm = rLand,
                        AttackerFleet = fSea,
                        DefenderCorps = cLand,
                        AttackerTotal = sim.Attacker.AliveSoldiers,
                        DefenderTotal = sim.Defender.AliveSoldiers,
                        Ck3Sim = sim
                    };
                    encountersByKey[key] = enc;
                    ActiveFieldBattles.Add(enc);
                    break;
                }
            }
        }

        static long MakeNavalBattleKey(long a, long b, bool isLittoral)
        {
            if (!isLittoral && a > b) (a, b) = (b, a);
            long mix = ((Math.Abs(a) * 1315423911L) ^ (Math.Abs(b) * 2654435761L)) & 0x0FFFFFFFFFFFFFFFL;
            return mix | (isLittoral ? 0x2000000000000000L : 0x1000000000000000L);
        }

        void DrawFleets(
            EmpireWorld empire,
            FlatScrollNavigator nav,
            Camera camera,
            TownDemoHud hud,
            PlanetLocation center,
            float visibleRadius,
            float time,
            bool showLabels)
        {
            VisibleFleetCount = 0;
            foreach (var fv in fleetVisuals.Values) fv.SeenThisFrame = false;
            var camRect = camera.pixelRect;
            var expandedRect = Rect.MinMaxRect(camRect.xMin - 80, camRect.yMin - 80, camRect.xMax + 80, camRect.yMax + 80);

            for (int i = 0; i < activeFleets.Count; i++)
            {
                var (realm, fleet, seaTile) = activeFleets[i];
                var loc = TileLocation(seaTile);
                if (TownRoadNetwork.Separation(center, loc) > visibleRadius + tileAngle * 6f) continue;

                int tgtTile = EeCityMilitarySystem.GetFleetTargetTile(fleet);
                float headingDeg = 90f;
                if (tgtTile >= 0 && tgtTile != seaTile && (uint)tgtTile < (uint)map.Count)
                    headingDeg = BearingDeg(loc, TileLocation(tgtTile));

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

                float ppt = Mathf.Max(8f, nav.PixelsPerTile);
                float worldScale = nav.IsGlobe
                    ? Mathf.Clamp(0.0072f * (nav.Distance - 0.72f), 0.0036f, 0.0125f)
                    : Mathf.Clamp(tileAngle * (10.5f / ppt), tileAngle / 52f, tileAngle * 0.095f);

                float waveRoll = Mathf.Sin(time * 2.2f + i * 1.4f) * 3.5f;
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
                            Mathf.Clamp01(fleet.org / 100f));
                    }
                }
            }

            foreach (var pair in fleetVisuals)
                if (!pair.Value.SeenThisFrame && pair.Value.Root)
                    pair.Value.Root.gameObject.SetActive(false);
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
