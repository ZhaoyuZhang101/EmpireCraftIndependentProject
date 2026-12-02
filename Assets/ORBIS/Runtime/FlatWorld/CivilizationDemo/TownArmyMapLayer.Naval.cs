using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownArmyMapLayer
    {
        sealed class FleetMapVisual
        {
            public long FleetId;
            public uint RealmRgb;
            public EeVisualArchetype Archetype;
            public Transform Root;
            public GameObject[] Ships;
            public MeshFilter[] Filters;
            public bool SeenThisFrame;
            public Realm LastRealm;
            public FleetData LastFleet;
        }

        readonly List<(Realm realm, FleetData fleet, int seaTile)> activeFleets = new List<(Realm, FleetData, int)>();
        readonly Dictionary<long, FleetMapVisual> fleetVisuals = new Dictionary<long, FleetMapVisual>();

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
                    if (rA == rB || engagedFleets.Contains(fB.id) || fB.task == "retreat" || !rA.IsAtWarWith(rB)) continue;
                    if (TileSeparation(tA, tB) > 2.25f) continue;

                    engagedFleets.Add(fA.id);
                    engagedFleets.Add(fB.id);
                    long key = MakeNavalBattleKey(fA.id, fB.id, isLittoral: false);
                    var loc = tA == tB ? TileLocation(tA) : LerpLoc(TileLocation(tA), TileLocation(tB), 0.5f);
                    if (!ck3Battles.TryGetValue(key, out var sim))
                    {
                        sim = Ck3BattleSimulation.CreateEeTheaterBattle(
                            empire, key, tA, Ck3TerrainType.OpenSea, false, EeBattleTheater.Naval,
                            rA, RealmRgbOf(rA), null, fA, $"{rA.Name}水师提督", 14,
                            rB, RealmRgbOf(rB), null, fB, $"{rB.Name}水师提督", 14);
                        ck3Battles[key] = sim;
                    }
                    if (sim.IsFinished) continue;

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
                    if (rSea == rLand || engagedCorps.Contains(cLand.id) || cLand.task == "retreat" || !rSea.IsAtWarWith(rLand))
                        continue;
                    if (TileSeparation(tSea, tLand) > 2.35f) continue;

                    engagedFleets.Add(fSea.id);
                    engagedCorps.Add(cLand.id);
                    long key = MakeNavalBattleKey(fSea.id, cLand.id, isLittoral: true);
                    var loc = LerpLoc(TileLocation(tSea), TileLocation(tLand), 0.5f);
                    if (!ck3Battles.TryGetValue(key, out var sim))
                    {
                        ResolveCommander(empire, rLand, cLand, out string landCmd, out int landMartial);
                        sim = Ck3BattleSimulation.CreateEeTheaterBattle(
                            empire, key, tLand, Ck3TerrainType.CoastLittoral, false, EeBattleTheater.Littoral,
                            rSea, RealmRgbOf(rSea), null, fSea, $"{rSea.Name}远征舰队司令", 15,
                            rLand, RealmRgbOf(rLand), cLand, null, landCmd, landMartial);
                        ck3Battles[key] = sim;
                    }
                    if (sim.IsFinished) continue;

                    var enc = new FieldBattleEncounter
                    {
                        Key = key,
                        Tile = tLand,
                        Theater = EeBattleTheater.Littoral,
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
                var fv = EnsureFleetVisual(fleet, spec.Archetype, rgb);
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

        FleetMapVisual EnsureFleetVisual(FleetData fleet, EeVisualArchetype arch, uint rgb)
        {
            if (fleetVisuals.TryGetValue(fleet.id, out var existing) && existing.Root)
            {
                if (existing.Archetype != arch || existing.RealmRgb != rgb)
                {
                    var newMesh = EeBattlefieldModels.GetArchetypeMesh(arch, rgb);
                    for (int i = 0; i < existing.Filters.Length; i++)
                        existing.Filters[i].sharedMesh = newMesh;
                    existing.Archetype = arch;
                    existing.RealmRgb = rgb;
                }
                return existing;
            }

            var fRoot = new GameObject($"舰队_{fleet.id}") { layer = root.gameObject.layer }.transform;
            fRoot.SetParent(root, false);
            var ships = new GameObject[3];
            var filters = new MeshFilter[3];
            var mesh = EeBattlefieldModels.GetArchetypeMesh(arch, rgb);
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject($"战舰_{i + 1}") { layer = root.gameObject.layer };
                go.transform.SetParent(fRoot, false);
                filters[i] = go.AddComponent<MeshFilter>();
                filters[i].sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = glintMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ships[i] = go;
            }
            var created = new FleetMapVisual
            {
                FleetId = fleet.id,
                RealmRgb = rgb,
                Archetype = arch,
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
        }
    }
}
