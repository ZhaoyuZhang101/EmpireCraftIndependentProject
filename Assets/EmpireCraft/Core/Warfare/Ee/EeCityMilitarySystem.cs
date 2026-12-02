using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public sealed class EeBuildingSlotState
    {
        public EeMilitaryBuildingKind Kind;
        public int Level;              // 0 = unbuilt, 1..11 = built epoch tier
        public float BuildProgress;    // 0..1 construction / upgrade progress
        public float TrainProgress;    // 0..1 AI unit batch production progress
        public int ProducedBatches;
        public EeUnitId ActiveUnit;
    }

    public sealed class EeCityMilitaryProfile
    {
        public int CityId;
        public bool IsCoastal;
        public int LastUpdatedMonth = -1;
        public readonly EeBuildingSlotState[] Slots = new EeBuildingSlotState[6];

        public EeCityMilitaryProfile(int cityId)
        {
            CityId = cityId;
            for (int i = 0; i < 6; i++)
                Slots[i] = new EeBuildingSlotState { Kind = (EeMilitaryBuildingKind)i };
        }

        public EeBuildingSlotState Slot(EeMilitaryBuildingKind kind) => Slots[(int)kind];
    }

    public sealed class EeForceRegimentEntry
    {
        public EeUnitSpec Spec;
        public int Count; // Soldiers (for land), Ships * 60 crew-equiv (for sea), or Aircraft * 20 crew-equiv (for air)
        public int RawUnits; // Exact soldier count, warship count, or aircraft count
    }

    public sealed class EeRealmMilitarySummary
    {
        public int EpochTier = 1;
        public string EpochName = "石器时代";
        public string Culture = "";
        public EeEpochRefitBonus RefitBonus;
        public readonly int[] BuiltCounts = new int[6];
        public readonly int[] MaxLevels = new int[6];
        public readonly float[] AvgTrainProgress = new float[6];
        public int TotalLandCorps;
        public int TotalLandSoldiers;
        public int TotalFleets;
        public int TotalWarships;
        public int TotalAirSquadrons;
        public int UpgradableCorpsCount;
    }

    /// <summary>
    /// Empire Earth-aligned City Military Building AI Auto-Builder, Continuous Unit Auto-Producer,
    /// Multi-Epoch Force Auto-Upgrader, and Strategic Sea-Lane Fleet AI Director.
    /// Pure C# (zero UnityEngine dependency).
    /// </summary>
    public static class EeCityMilitarySystem
    {
        static EmpireWorld _world;
        static readonly Dictionary<int, EeCityMilitaryProfile> CityProfiles = new Dictionary<int, EeCityMilitaryProfile>();
        static readonly Dictionary<long, EeUnitId> CorpsPrimaryUnit = new Dictionary<long, EeUnitId>();
        static readonly Dictionary<long, int> FleetSeaTargets = new Dictionary<long, int>();
        static readonly Dictionary<long, int> FleetSeaPositions = new Dictionary<long, int>();
        static readonly Dictionary<int, FleetData> DockyardFlotillas = new Dictionary<int, FleetData>(); // key = city.Id
        static readonly Dictionary<int, int> CityPortSeaTileCache = new Dictionary<int, int>();

        public static void ResetWorldState() => Reset();

        public static void Reset()
        {
            _world = null;
            CityProfiles.Clear();
            CorpsPrimaryUnit.Clear();
            FleetSeaTargets.Clear();
            FleetSeaPositions.Clear();
            DockyardFlotillas.Clear();
            CityPortSeaTileCache.Clear();
        }

        static void EnsureWorld(EmpireWorld w)
        {
            if (!ReferenceEquals(_world, w))
            {
                Reset();
                _world = w;
            }
        }

        public static bool IsSeaTile(WorldData map, int tile)
        {
            if (map?.Water == null || (uint)tile >= (uint)map.Count) return false;
            var wk = map.Water[tile];
            return wk == WaterKind.ShallowOcean || wk == WaterKind.MiddleOcean || wk == WaterKind.DeepOcean;
        }

        public static bool IsLandTile(WorldData map, int tile)
        {
            if (map?.Water == null || (uint)tile >= (uint)map.Count) return false;
            var wk = map.Water[tile];
            return wk == WaterKind.Land || wk == WaterKind.River;
        }

        public static int FindPortSeaTile(EmpireWorld w, City city)
        {
            if (w?.Map == null || city == null || city.Tile < 0) return -1;
            if (CityPortSeaTileCache.TryGetValue(city.Id, out int cached) && IsSeaTile(w.Map, cached))
                return cached;

            int width = w.Map.Width, height = w.Map.Height;
            int found = -1;

            // Check around city seat first (radius 1..3), then any tile owned by city
            int sx = city.Tile % width, sy = city.Tile / width;
            for (int r = 1; r <= 3 && found < 0; r++)
            {
                for (int dy = -r; dy <= r && found < 0; dy++)
                {
                    int ny = sy + dy;
                    if (ny < 1 || ny >= height - 1) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int nx = ((sx + dx) % width + width) % width;
                        int idx = ny * width + nx;
                        if (IsSeaTile(w.Map, idx)) { found = idx; break; }
                    }
                }
            }

            if (found < 0 && city.Tiles != null)
            {
                for (int t = 0; t < city.Tiles.Count && found < 0; t++)
                {
                    int ct = city.Tiles[t];
                    int cx = ct % width, cy = ct / width;
                    for (int dy = -1; dy <= 1 && found < 0; dy++)
                    {
                        int ny = cy + dy;
                        if (ny < 1 || ny >= height - 1) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = ((cx + dx) % width + width) % width;
                            int idx = ny * width + nx;
                            if (IsSeaTile(w.Map, idx)) { found = idx; break; }
                        }
                    }
                }
            }

            if (found >= 0) CityPortSeaTileCache[city.Id] = found;
            return found;
        }

        public static EeCityMilitaryProfile GetOrSyncCityProfile(EmpireWorld w, City city)
        {
            if (w == null || city == null) return null;
            EnsureWorld(w);
            if (!CityProfiles.TryGetValue(city.Id, out var profile))
            {
                profile = new EeCityMilitaryProfile(city.Id)
                {
                    IsCoastal = FindPortSeaTile(w, city) >= 0 || NavySystem.IsPort(city)
                };
                CityProfiles[city.Id] = profile;
                BootstrapCityBuildings(w, city, profile);
            }
            return profile;
        }

        static void BootstrapCityBuildings(EmpireWorld w, City city, EeCityMilitaryProfile profile)
        {
            var realm = city.Realm;
            if (realm == null || !realm.Alive) return;
            string culture = TechnologySystem.GetCultureOf(realm) ?? "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            bool isCapital = realm.Capital == city;
            double pop = city.Population;

            // Core 4-arm camps present in settled cities & capitals, upgrading with Epoch
            profile.Slot(EeMilitaryBuildingKind.Barracks).Level = era;
            if (pop >= 120 || isCapital)
                profile.Slot(EeMilitaryBuildingKind.ArcheryRange).Level = era;
            if (pop >= 200 || isCapital)
                profile.Slot(EeMilitaryBuildingKind.StableFactory).Level = era;
            if (pop >= 280 || isCapital)
                profile.Slot(EeMilitaryBuildingKind.SiegeFoundry).Level = era;
            if (profile.IsCoastal)
                profile.Slot(EeMilitaryBuildingKind.NavalDockyard).Level = Math.Max(1, era);
            if (era >= 8 && EeUnitCatalog.IsUnlocked(culture, EeUnitCatalog.Get(EeUnitId.BiplaneFighter)) && (pop >= 500 || isCapital))
                profile.Slot(EeMilitaryBuildingKind.Airbase).Level = era;

            SyncActiveUnitsForCity(culture, profile);
        }

        static void SyncActiveUnitsForCity(string culture, EeCityMilitaryProfile profile)
        {
            for (int i = 0; i < 6; i++)
            {
                var s = profile.Slots[i];
                if (s.Level <= 0) continue;
                EeUnitLine line = s.Kind switch
                {
                    EeMilitaryBuildingKind.Barracks => EeUnitLine.MeleeInfantry,
                    EeMilitaryBuildingKind.ArcheryRange => EeUnitLine.RangedAntiArmor,
                    EeMilitaryBuildingKind.StableFactory => EeUnitLine.CavalryArmor,
                    EeMilitaryBuildingKind.SiegeFoundry => EeUnitLine.SiegeArtillery,
                    EeMilitaryBuildingKind.NavalDockyard => s.Level >= 4 ? EeUnitLine.NavalCapital : EeUnitLine.NavalEscort,
                    EeMilitaryBuildingKind.Airbase => EeUnitLine.AirFighter,
                    _ => EeUnitLine.MeleeInfantry
                };
                if (EeUnitCatalog.TryResolveBestInLine(culture, line, s.Level, out var best, out _))
                    s.ActiveUnit = best.Id;
            }
        }

        /// <summary>
        /// Monthly AI pass: cities auto-construct & upgrade military buildings for their current Epoch,
        /// continuously auto-produce land/naval/air batches, auto-refit existing forces to newly unlocked tech,
        /// and direct naval fleets across sea lanes to engage enemy fleets and coastal armies.
        /// </summary>
        public static void Month(EmpireWorld w)
        {
            if (w == null) return;
            EnsureWorld(w);

            var realms = w.LiveRealms;
            for (int r = 0; r < realms.Count; r++)
            {
                var realm = realms[r];
                if (realm == null || !realm.Alive || realm.Cities == null || realm.Cities.Count == 0) continue;

                string culture = TechnologySystem.GetCultureOf(realm) ?? "";
                int era = EeUnitCatalog.CultureEpochTier(culture);
                bool atWar = w.HasWars(realm);
                int maxDockLevel = 0;
                City primaryPort = null;

                // 1. Step every city's military building AI construction, epoch upgrade & unit production
                for (int c = 0; c < realm.Cities.Count; c++)
                {
                    var city = realm.Cities[c];
                    if (city == null || !city.Alive) continue;
                    var prof = GetOrSyncCityProfile(w, city);
                    if (prof == null) continue;
                    prof.LastUpdatedMonth = w.Month;
                    if (!prof.IsCoastal && FindPortSeaTile(w, city) >= 0) prof.IsCoastal = true;

                    bool isCap = realm.Capital == city;
                    double pop = city.Population;
                    float buildRate = (isCap ? 0.38f : 0.26f) + (atWar ? 0.14f : 0f);
                    float trainRate = (isCap ? 0.34f : 0.22f) + (atWar ? 0.20f : 0f);

                    for (int k = 0; k < 6; k++)
                    {
                        var slot = prof.Slots[k];
                        bool eligible = slot.Kind switch
                        {
                            EeMilitaryBuildingKind.Barracks => true,
                            EeMilitaryBuildingKind.ArcheryRange => pop >= 100 || isCap || atWar,
                            EeMilitaryBuildingKind.StableFactory => pop >= 180 || isCap || atWar,
                            EeMilitaryBuildingKind.SiegeFoundry => pop >= 260 || isCap || atWar,
                            EeMilitaryBuildingKind.NavalDockyard => prof.IsCoastal,
                            EeMilitaryBuildingKind.Airbase => era >= 8 && EeUnitCatalog.IsUnlocked(culture, EeUnitCatalog.Get(EeUnitId.BiplaneFighter)) && (pop >= 500 || isCap),
                            _ => false
                        };
                        if (!eligible) continue;

                        if (slot.Level < era)
                        {
                            slot.BuildProgress += buildRate;
                            if (slot.BuildProgress >= 1f)
                            {
                                slot.BuildProgress = 0f;
                                slot.Level = era;
                            }
                        }

                        if (slot.Level > 0)
                        {
                            slot.TrainProgress += trainRate;
                            if (slot.TrainProgress >= 1f)
                            {
                                slot.TrainProgress -= 1f;
                                slot.ProducedBatches++;
                            }
                        }
                    }

                    SyncActiveUnitsForCity(culture, prof);
                    int dockLv = prof.Slot(EeMilitaryBuildingKind.NavalDockyard).Level;
                    if (dockLv > maxDockLevel)
                    {
                        maxDockLevel = dockLv;
                        primaryPort = city;
                    }
                }

                // 2. Auto-upgrade existing Land Corps along their EE Unit Lines as technology advances
                AutoUpgradeRealmCorps(realm, culture, era);

                // 3. Auto-produce Naval Fleets from Coastal Dockyards & run AI Sea Patrol / Naval & Littoral Seeking
                if (maxDockLevel >= 1 && primaryPort != null)
                    UpdateRealmFleetsAndSeaAi(w, realm, culture, era, maxDockLevel, primaryPort, atWar);
            }
        }

        static void AutoUpgradeRealmCorps(Realm realm, string culture, int era)
        {
            var corpsList = CorpsSystem.Of(realm);
            if (corpsList == null || corpsList.Count == 0) return;

            for (int i = 0; i < corpsList.Count; i++)
            {
                var corps = corpsList[i];
                if (corps == null || corps.strength < 1f) continue;

                EeUnitLine line = ResolveLineForCorps(corps);
                if (EeUnitCatalog.TryResolveBestInLine(culture, line, era, out var best, out _))
                    CorpsPrimaryUnit[corps.id] = best.Id;
            }
        }

        public static EeUnitLine ResolveLineForCorps(CorpsData corps)
        {
            if (corps == null) return EeUnitLine.MeleeInfantry;
            if (CorpsPrimaryUnit.TryGetValue(corps.id, out var existing))
                return EeUnitCatalog.Get(existing).Line;

            var arm = corps.arm >= 0 && Enum.IsDefined(typeof(CorpsArmSystem.Arm), corps.arm)
                ? (CorpsArmSystem.Arm)corps.arm
                : CorpsArmSystem.Arm.Infantry;

            return arm switch
            {
                CorpsArmSystem.Arm.Archer => EeUnitLine.RangedAntiArmor,
                CorpsArmSystem.Arm.Chariot or CorpsArmSystem.Arm.Cavalry or CorpsArmSystem.Arm.Mechanized or CorpsArmSystem.Arm.Tank => EeUnitLine.CavalryArmor,
                CorpsArmSystem.Arm.Artillery or CorpsArmSystem.Arm.HeavyArtillery => EeUnitLine.SiegeArtillery,
                CorpsArmSystem.Arm.Fighter => EeUnitLine.AirFighter,
                CorpsArmSystem.Arm.Bomber or CorpsArmSystem.Arm.Helicopter => EeUnitLine.AirStrike,
                _ => ((corps.serial % 5) == 2 ? EeUnitLine.RangedAntiArmor : EeUnitLine.MeleeInfantry)
            };
        }

        public static EeUnitSpec PrimarySpecOfCorps(Realm realm, CorpsData corps)
        {
            string culture = realm != null ? (TechnologySystem.GetCultureOf(realm) ?? "") : "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            if (corps != null && CorpsPrimaryUnit.TryGetValue(corps.id, out var unitId))
            {
                var cached = EeUnitCatalog.Get(unitId);
                if (EeUnitCatalog.TryResolveBestInLine(culture, cached.Line, era, out var upgraded, out _))
                    return upgraded;
                return cached;
            }
            var line = ResolveLineForCorps(corps);
            if (EeUnitCatalog.TryResolveBestInLine(culture, line, era, out var best, out _))
                return best;
            return EeUnitCatalog.Get(EeUnitId.Clubman);
        }

        public static EeUnitSpec PrimarySpecOfFleet(Realm realm, FleetData fleet)
        {
            string culture = realm != null ? (TechnologySystem.GetCultureOf(realm) ?? "") : "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            if (EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.NavalCapital, era, out var cap, out _))
                return cap;
            if (EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.NavalEscort, era, out var esc, out _))
                return esc;
            return EeUnitCatalog.Get(EeUnitId.WarRaft);
        }

        /// <summary>
        /// Builds the combined-arms Empire Earth regiment roster for a land Corps (from its realm's built City Military Buildings!).
        /// </summary>
        public static List<EeForceRegimentEntry> BuildLandForceRoster(EmpireWorld w, Realm realm, CorpsData corps, int totalSoldiers)
        {
            var result = new List<EeForceRegimentEntry>();
            string culture = realm != null ? (TechnologySystem.GetCultureOf(realm) ?? "") : "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            int total = Math.Max(60, totalSoldiers);

            bool hasRange = true, hasStable = true, hasSiege = true, hasAir = era >= 8;
            if (w != null && realm?.Cities != null && realm.Cities.Count > 0)
            {
                hasAir = false;
                for (int i = 0; i < realm.Cities.Count; i++)
                {
                    var c = realm.Cities[i];
                    if (c == null || !c.Alive) continue;
                    var p = GetOrSyncCityProfile(w, c);
                    if (p == null) continue;
                    if (p.Slot(EeMilitaryBuildingKind.ArcheryRange).Level > 0) hasRange = true;
                    if (p.Slot(EeMilitaryBuildingKind.StableFactory).Level > 0) hasStable = true;
                    if (p.Slot(EeMilitaryBuildingKind.SiegeFoundry).Level > 0) hasSiege = true;
                    if (p.Slot(EeMilitaryBuildingKind.Airbase).Level > 0) hasAir = true;
                }
                if (!hasAir && era >= 8 && EeUnitCatalog.IsUnlocked(culture, EeUnitCatalog.Get(EeUnitId.BiplaneFighter)))
                    hasAir = true;
            }

            EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.MeleeInfantry, era, out var infSpec, out _);
            infSpec ??= EeUnitCatalog.Get(EeUnitId.Clubman);

            EeUnitSpec rngSpec = null, cavSpec = null, artSpec = null, ftrSpec = null, bmbSpec = null;
            if (hasRange) EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.RangedAntiArmor, era, out rngSpec, out _);
            if (hasStable) EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.CavalryArmor, era, out cavSpec, out _);
            if (hasSiege) EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.SiegeArtillery, era, out artSpec, out _);
            if (hasAir)
            {
                EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.AirFighter, era, out ftrSpec, out _);
                EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.AirStrike, era, out bmbSpec, out _);
            }

            float wInf = 0.46f;
            float wRng = rngSpec != null ? 0.22f : 0f;
            float wCav = cavSpec != null ? 0.18f : 0f;
            float wArt = artSpec != null ? 0.08f : 0f;
            float wAir = ftrSpec != null ? 0.06f : 0f;
            float sum = wInf + wRng + wCav + wArt + wAir;

            int infMen = Math.Max(24, (int)Math.Round(total * (wInf / sum)));
            int halfInf = Math.Max(12, infMen / 2);
            result.Add(new EeForceRegimentEntry { Spec = infSpec, Count = halfInf, RawUnits = halfInf });
            result.Add(new EeForceRegimentEntry { Spec = infSpec, Count = Math.Max(12, infMen - halfInf), RawUnits = Math.Max(12, infMen - halfInf) });

            if (rngSpec != null)
            {
                int n = Math.Max(12, (int)Math.Round(total * (wRng / sum)));
                result.Add(new EeForceRegimentEntry { Spec = rngSpec, Count = n, RawUnits = n });
            }
            if (cavSpec != null)
            {
                int n = Math.Max(12, (int)Math.Round(total * (wCav / sum)));
                result.Add(new EeForceRegimentEntry { Spec = cavSpec, Count = n, RawUnits = n });
            }
            if (artSpec != null)
            {
                int n = Math.Max(8, (int)Math.Round(total * (wArt / sum)));
                result.Add(new EeForceRegimentEntry { Spec = artSpec, Count = n, RawUnits = Math.Max(2, n / 8) });
            }
            if (ftrSpec != null)
            {
                int airPool = Math.Max(12, (int)Math.Round(total * (wAir / sum)));
                int ftrEq = bmbSpec != null ? Math.Max(6, airPool / 2) : airPool;
                result.Add(new EeForceRegimentEntry { Spec = ftrSpec, Count = ftrEq, RawUnits = Math.Max(2, ftrEq / 6) });
                if (bmbSpec != null)
                {
                    int bmbEq = Math.Max(6, airPool - ftrEq);
                    result.Add(new EeForceRegimentEntry { Spec = bmbSpec, Count = bmbEq, RawUnits = Math.Max(2, bmbEq / 6) });
                }
            }

            // Reconcile rounding so total regiment soldiers match Corps strength 1:1
            int assigned = 0;
            for (int i = 0; i < result.Count; i++) assigned += result[i].Count;
            int diff = total - assigned;
            if (diff != 0 && result.Count > 0)
            {
                var first = result[0];
                int adjusted = Math.Max(12, first.Count + diff);
                result[0] = new EeForceRegimentEntry { Spec = first.Spec, Count = adjusted, RawUnits = adjusted };
            }
            return result;
        }

        /// <summary>
        /// Builds the Empire Earth Naval Fleet squadron roster (Escort + Capital + Strike + Naval Air) for a Fleet.
        /// </summary>
        public static List<EeForceRegimentEntry> BuildNavalFleetRoster(Realm realm, int totalWarships, bool includeLandingMarines = false)
        {
            var result = new List<EeForceRegimentEntry>();
            string culture = realm != null ? (TechnologySystem.GetCultureOf(realm) ?? "") : "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            int ships = Math.Max(3, totalWarships);

            EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.NavalEscort, era, out var escortSpec, out _);
            EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.NavalCapital, era, out var capSpec, out _);
            EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.NavalStrike, era, out var strikeSpec, out _);
            escortSpec ??= EeUnitCatalog.Get(EeUnitId.WarRaft);

            int escShips = Math.Max(2, (int)Math.Ceiling(ships * (capSpec != null ? 0.42f : 0.75f)));
            result.Add(new EeForceRegimentEntry { Spec = escortSpec, Count = escShips * 60, RawUnits = escShips });

            if (capSpec != null)
            {
                int capShips = Math.Max(1, (int)Math.Ceiling(ships * 0.36f));
                result.Add(new EeForceRegimentEntry { Spec = capSpec, Count = capShips * 80, RawUnits = capShips });
            }
            if (strikeSpec != null)
            {
                int strShips = Math.Max(1, ships - escShips - (capSpec != null ? Math.Max(1, (int)Math.Ceiling(ships * 0.36f)) : 0));
                result.Add(new EeForceRegimentEntry { Spec = strikeSpec, Count = strShips * 70, RawUnits = strShips });
                if (strikeSpec.Id == EeUnitId.AircraftCarrier && EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.AirFighter, era, out var carrierAir, out _))
                {
                    result.Add(new EeForceRegimentEntry { Spec = carrierAir, Count = strShips * 48, RawUnits = strShips * 4 });
                }
            }

            if (includeLandingMarines)
            {
                EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.MeleeInfantry, era, out var marineSpec, out _);
                if (marineSpec != null)
                    result.Add(new EeForceRegimentEntry { Spec = marineSpec, Count = Math.Max(45, ships * 24), RawUnits = Math.Max(45, ships * 24) });
            }
            return result;
        }

        public static IEnumerable<(Realm realm, FleetData fleet, int seaTile)> AllActiveFleets(EmpireWorld w)
        {
            if (w == null) yield break;
            EnsureWorld(w);
            var coveredPorts = new HashSet<long>();
            for (int r = 0; r < w.LiveRealms.Count; r++)
            {
                var realm = w.LiveRealms[r];
                if (realm == null || !realm.Alive) continue;
                var list = NavySystem.Of(realm);
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var f = list[i];
                        if (f == null || f.warships <= 0) continue;
                        coveredPorts.Add(f.home_city_id);
                        int sea = GetFleetSeaTile(w, realm, f);
                        if (sea >= 0) yield return (realm, f, sea);
                    }
                }
                if (realm.Cities != null)
                {
                    for (int c = 0; c < realm.Cities.Count && c < 6; c++)
                    {
                        var city = realm.Cities[c];
                        if (city == null || !city.Alive || coveredPorts.Contains(city.Key)) continue;
                        if (DockyardFlotillas.TryGetValue(city.Id, out var flot) && flot != null && flot.warships > 0)
                        {
                            flot.kingdom_id = realm.Key;
                            int sea = GetFleetSeaTile(w, realm, flot);
                            if (sea >= 0) yield return (realm, flot, sea);
                        }
                    }
                }
            }
        }

        public static int GetFleetSeaTile(EmpireWorld w, Realm realm, FleetData fleet)
        {
            if (w?.Map == null || fleet == null) return -1;
            if (FleetSeaPositions.TryGetValue(fleet.id, out int pos) && IsSeaTile(w.Map, pos))
                return pos;
            if (IsSeaTile(w.Map, fleet.zone_id))
                return fleet.zone_id;
            City home = w.CityByKey(fleet.home_city_id) ?? realm?.Capital;
            return FindPortSeaTile(w, home);
        }

        static void UpdateRealmFleetsAndSeaAi(EmpireWorld w, Realm realm, string culture, int era, int maxDockLevel, City primaryPort, bool atWar)
        {
            var navyFleets = NavySystem.Of(realm);
            var activePortIds = new HashSet<long>();
            if (navyFleets != null)
            {
                for (int i = 0; i < navyFleets.Count; i++)
                    if (navyFleets[i] != null && navyFleets[i].warships > 0)
                        activePortIds.Add(navyFleets[i].home_city_id);
            }

            int targetShipsPerFleet = Math.Clamp(3 + era + maxDockLevel / 2, 3, 18);
            int dockFlotillaCount = 0;

            // Ensure coastal dockyard cities maintain active flotillas even in early epochs (War Rafts / Galleys)
            for (int c = 0; c < realm.Cities.Count && dockFlotillaCount < 2; c++)
            {
                var city = realm.Cities[c];
                if (city == null || !city.Alive || activePortIds.Contains(city.Key)) continue;
                var p = GetOrSyncCityProfile(w, city);
                if (p == null || !p.IsCoastal || p.Slot(EeMilitaryBuildingKind.NavalDockyard).Level <= 0) continue;
                int seaTile = FindPortSeaTile(w, city);
                if (seaTile < 0) continue;
                dockFlotillaCount++;

                if (!DockyardFlotillas.TryGetValue(city.Id, out var flot))
                {
                    flot = new FleetData
                    {
                        id = -100000L - city.Id,
                        serial = dockFlotillaCount,
                        kingdom_id = realm.Key,
                        home_city_id = city.Key,
                        warships = Math.Max(3, Math.Min(targetShipsPerFleet, 3 + era)),
                        transports = Math.Max(1, era),
                        org = 100f,
                        task = atWar ? "patrol" : "port",
                        zone_id = seaTile
                    };
                    DockyardFlotillas[city.Id] = flot;
                    FleetSeaPositions[flot.id] = seaTile;
                }
                else
                {
                    flot.kingdom_id = realm.Key;
                    if (flot.warships < targetShipsPerFleet && (w.Month + c) % 2 == 0)
                        flot.warships++;
                    flot.org = Math.Min(100f, flot.org + 8f);
                }
                NavigateFleetAi(w, realm, flot, seaTile, era, atWar);
            }

            // Also navigate all formal NavySystem fleets on sea lanes
            if (navyFleets != null)
            {
                for (int i = 0; i < navyFleets.Count; i++)
                {
                    var f = navyFleets[i];
                    if (f == null || f.warships <= 0) continue;
                    City home = w.CityByKey(f.home_city_id) ?? primaryPort;
                    int homeSea = FindPortSeaTile(w, home);
                    if (homeSea < 0) continue;
                    NavigateFleetAi(w, realm, f, homeSea, era, atWar);
                }
            }
        }

        static void NavigateFleetAi(EmpireWorld w, Realm realm, FleetData f, int homeSea, int era, bool atWar)
        {
            int curSea = GetFleetSeaTile(w, realm, f);
            if (!IsSeaTile(w.Map, curSea)) curSea = homeSea;

            if (f.org < 26f || f.warships <= 0)
            {
                FleetSeaTargets[f.id] = homeSea;
                FleetSeaPositions[f.id] = StepSeaTileToward(w.Map, curSea, homeSea, 3);
                return;
            }

            if (atWar)
            {
                int targetSea = PickWartimeSeaTarget(w, realm, curSea, homeSea);
                FleetSeaTargets[f.id] = targetSea;
                FleetSeaPositions[f.id] = StepSeaTileToward(w.Map, curSea, targetSea, 3 + era / 3);
            }
            else
            {
                int patrolTile = PickCoastalPatrolTile(w.Map, homeSea, (int)(Math.Abs(f.id) + w.Month));
                FleetSeaTargets[f.id] = patrolTile;
                FleetSeaPositions[f.id] = StepSeaTileToward(w.Map, curSea, patrolTile, 1);
            }
        }

        static int PickWartimeSeaTarget(EmpireWorld w, Realm realm, int curSea, int fallbackSea)
        {
            int bestTile = fallbackSea;
            float bestDist = float.MaxValue;
            int width = w.Map.Width;
            int fx = curSea % width, fy = curSea / width;

            float DistSq(int tile)
            {
                int tx = tile % width, ty = tile / width;
                int dx = Math.Abs(tx - fx);
                if (dx > width / 2) dx = width - dx;
                int dy = ty - fy;
                return dx * dx + dy * dy;
            }

            // Priority 1: Intercept nearby hostile enemy fleets on water (Naval Battle!)
            foreach (var (otherRealm, otherFleet, otherSea) in AllActiveFleets(w))
            {
                if (otherRealm == null || otherFleet == null || otherRealm == realm || !realm.IsAtWarWith(otherRealm)) continue;
                if (otherFleet.warships <= 0 || !IsSeaTile(w.Map, otherSea)) continue;
                float d = DistSq(otherSea);
                if (d < bestDist && d <= 44f * 44f)
                {
                    bestDist = d;
                    bestTile = otherSea;
                }
            }
            if (bestTile != fallbackSea) return bestTile;

            // Priority 2: Offshore sea tile adjacent to hostile coastal Corps or coastal City (Land-vs-Sea Littoral Battle!)
            foreach (var (otherRealm, enemyCorps) in CorpsSystem.All())
            {
                if (otherRealm == null || enemyCorps == null || otherRealm == realm || !realm.IsAtWarWith(otherRealm)) continue;
                if (enemyCorps.strength < 20f || (uint)enemyCorps.zone_id >= (uint)w.Map.Count) continue;
                int offshore = FindAdjacentSeaTile(w.Map, enemyCorps.zone_id);
                if (offshore < 0) continue;
                float d = DistSq(offshore);
                if (d < bestDist && d <= 48f * 48f)
                {
                    bestDist = d;
                    bestTile = offshore;
                }
            }
            if (bestTile != fallbackSea) return bestTile;

            for (int r = 0; r < w.LiveRealms.Count; r++)
            {
                var other = w.LiveRealms[r];
                if (other == null || !other.Alive || other == realm || !realm.IsAtWarWith(other)) continue;
                for (int c = 0; c < other.Cities.Count; c++)
                {
                    var city = other.Cities[c];
                    if (city == null || !city.Alive) continue;
                    int sea = FindPortSeaTile(w, city);
                    if (sea < 0) continue;
                    float d = DistSq(sea);
                    if (d < bestDist && d <= 56f * 56f)
                    {
                        bestDist = d;
                        bestTile = sea;
                    }
                }
            }
            return bestTile;
        }

        public static int FindAdjacentSeaTile(WorldData map, int landTile)
        {
            if (map == null || (uint)landTile >= (uint)map.Count) return -1;
            int w = map.Width, h = map.Height;
            int lx = landTile % w, ly = landTile / w;
            for (int r = 1; r <= 2; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int ny = ly + dy;
                    if (ny < 1 || ny >= h - 1) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int nx = ((lx + dx) % w + w) % w;
                        int idx = ny * w + nx;
                        if (IsSeaTile(map, idx)) return idx;
                    }
                }
            }
            return -1;
        }

        static int PickCoastalPatrolTile(WorldData map, int portSeaTile, int seed)
        {
            int w = map.Width, h = map.Height;
            int px = portSeaTile % w, py = portSeaTile / w;
            int dir = Math.Abs(seed) % 8;
            int[] dxs = { 1, 1, 0, -1, -1, -1, 0, 1 };
            int[] dys = { 0, 1, 1, 1, 0, -1, -1, -1 };
            int nx = ((px + dxs[dir]) % w + w) % w;
            int ny = Math.Clamp(py + dys[dir], 1, h - 2);
            int idx = ny * w + nx;
            return IsSeaTile(map, idx) ? idx : portSeaTile;
        }

        static int StepSeaTileToward(WorldData map, int fromTile, int toTile, int maxSteps)
        {
            if (fromTile == toTile || !IsSeaTile(map, fromTile) || !IsSeaTile(map, toTile)) return fromTile;
            int w = map.Width, h = map.Height;
            int cur = fromTile;
            int tx = toTile % w, ty = toTile / w;

            for (int step = 0; step < maxSteps && cur != toTile; step++)
            {
                int cx = cur % w, cy = cur / w;
                int bestNext = cur;
                int bestDist = int.MaxValue;
                for (int dy = -1; dy <= 1; dy++)
                {
                    int ny = cy + dy;
                    if (ny < 1 || ny >= h - 1) continue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = ((cx + dx) % w + w) % w;
                        int cand = ny * w + nx;
                        if (!IsSeaTile(map, cand)) continue;
                        int ddx = Math.Abs(nx - tx);
                        if (ddx > w / 2) ddx = w - ddx;
                        int ddy = Math.Abs(ny - ty);
                        int dist = ddx * ddx + ddy * ddy;
                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            bestNext = cand;
                        }
                    }
                }
                if (bestNext == cur) break;
                cur = bestNext;
            }
            return cur;
        }

        public static int GetFleetTargetTile(FleetData fleet) =>
            fleet != null && FleetSeaTargets.TryGetValue(fleet.id, out int tgt) ? tgt : (fleet?.zone_id ?? -1);

        public static int UpgradeRealmForcesNow(EmpireWorld w, Realm realm)
        {
            if (w == null || realm == null || !realm.Alive) return 0;
            string culture = TechnologySystem.GetCultureOf(realm) ?? "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            int count = 0;

            if (realm.Cities != null)
            {
                for (int i = 0; i < realm.Cities.Count; i++)
                {
                    var c = realm.Cities[i];
                    if (c == null || !c.Alive) continue;
                    var p = GetOrSyncCityProfile(w, c);
                    if (p == null) continue;
                    for (int k = 0; k < 6; k++)
                    {
                        if (p.Slots[k].Level > 0 && p.Slots[k].Level < era)
                        {
                            p.Slots[k].Level = era;
                            count++;
                        }
                    }
                    SyncActiveUnitsForCity(culture, p);
                }
            }

            var corpsList = CorpsSystem.Of(realm);
            if (corpsList != null)
            {
                for (int i = 0; i < corpsList.Count; i++)
                {
                    var corps = corpsList[i];
                    if (corps == null || corps.strength < 1f) continue;
                    if (CorpsArmSystem.CanRefit(corps))
                        CorpsArmSystem.Refit(realm, corps);
                    var line = ResolveLineForCorps(corps);
                    if (EeUnitCatalog.TryResolveBestInLine(culture, line, era, out var best, out _))
                    {
                        if (!CorpsPrimaryUnit.TryGetValue(corps.id, out var prev) || prev != best.Id)
                        {
                            CorpsPrimaryUnit[corps.id] = best.Id;
                            count++;
                        }
                    }
                }
            }
            return count;
        }

        public static EeRealmMilitarySummary BuildSummary(EmpireWorld w, Realm realm)
        {
            var s = new EeRealmMilitarySummary();
            if (w == null || realm == null || !realm.Alive) return s;
            s.Culture = TechnologySystem.GetCultureOf(realm) ?? "";
            s.EpochTier = EeUnitCatalog.CultureEpochTier(s.Culture);
            s.EpochName = EeUnitCatalog.EpochName(s.EpochTier);
            s.RefitBonus = EeUnitCatalog.ComputeRefitBonus(s.Culture);

            if (realm.Cities != null)
            {
                var counts = new int[6];
                for (int i = 0; i < realm.Cities.Count; i++)
                {
                    var c = realm.Cities[i];
                    if (c == null || !c.Alive) continue;
                    var p = GetOrSyncCityProfile(w, c);
                    if (p == null) continue;
                    for (int k = 0; k < 6; k++)
                    {
                        var slot = p.Slots[k];
                        if (slot.Level > 0)
                        {
                            s.BuiltCounts[k]++;
                            if (slot.Level > s.MaxLevels[k]) s.MaxLevels[k] = slot.Level;
                            s.AvgTrainProgress[k] += slot.TrainProgress;
                            counts[k]++;
                        }
                    }
                }
                for (int k = 0; k < 6; k++)
                    if (counts[k] > 0) s.AvgTrainProgress[k] /= counts[k];
                s.TotalAirSquadrons = s.BuiltCounts[(int)EeMilitaryBuildingKind.Airbase] * 2;
            }

            var corpsList = CorpsSystem.Of(realm);
            if (corpsList != null)
            {
                for (int i = 0; i < corpsList.Count; i++)
                {
                    var c = corpsList[i];
                    if (c == null || c.strength < 1f) continue;
                    s.TotalLandCorps++;
                    s.TotalLandSoldiers += (int)Math.Round(c.strength);
                    if (CorpsArmSystem.CanRefit(c)) s.UpgradableCorpsCount++;
                }
            }

            foreach (var (r, f, _) in AllActiveFleets(w))
            {
                if (r != realm || f == null || f.warships <= 0) continue;
                s.TotalFleets++;
                s.TotalWarships += f.warships;
            }
            return s;
        }
    }
}
