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
        public int BuildTarget, Workers;
        public int ProducedBatches;
        public EeUnitId ActiveUnit;
    }

    public sealed class EeCityMilitaryProfile
    {
        public int CityId;
        public bool IsCoastal;
        public int LastUpdatedMonth = -1;
        public EeBuildingSlotState[] Slots = new EeBuildingSlotState[6];

        public EeCityMilitaryProfile() : this(0) { }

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
        public readonly int[] BuiltCounts = new int[6];
        public readonly int[] MaxLevels = new int[6];
        public readonly float[] AvgTrainProgress = new float[6];
        public int TotalLandCorps;
        public int TotalLandSoldiers;
        public int TotalFleets;
        public int TotalWarships;
        public int TotalAirSquadrons;
    }

    /// <summary>
    /// Empire Earth-aligned City Military Building AI Auto-Builder, Continuous Unit Auto-Producer,
    /// Period Unit Muster and Strategic Sea-Lane Fleet AI Director.
    /// Pure C# (zero UnityEngine dependency).
    /// </summary>
    public static partial class EeCityMilitarySystem
    {
        static EmpireWorld _world;
        static readonly Dictionary<int, (int seat, int tileCount, int water)> CityPortSeaTileCache = new();

        public static void ResetWorldState() => Reset();

        public static void Reset()
        {
            _world = null;
            FleetCourses.Clear();
            passageMap = null;
            passageSurvey = null;
            passageFacts = null;
            WaterPassages.Clear();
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
            EnsureWorld(w);
            if (CityGatheringSites.HasDock(city) && CityGatheringSites.TryFind(city, GatheringKind.Fish, out var berth) &&
                IsSeaTile(w.Map, berth.WaterTile)) return berth.WaterTile;
            if (CityPortSeaTileCache.TryGetValue(city.Id, out var cached) &&
                cached.seat == city.Tile && cached.tileCount == city.Tiles.Count && IsSeaTile(w.Map, cached.water))
                return cached.water;
            int water = FindAdjacentSeaTile(w.Map, city.Tile);
            for (int i = 0; water < 0 && i < city.Tiles.Count; i++)
                water = FindAdjacentSeaTile(w.Map, city.Tiles[i]);
            if (water >= 0) CityPortSeaTileCache[city.Id] = (city.Tile, city.Tiles.Count, water);
            return water;
        }

        public static EeCityMilitaryProfile GetOrSyncCityProfile(EmpireWorld w, City city)
        {
            if (w == null || city == null) return null;
            EnsureWorld(w);
            var data = city.GetOrCreate();
            return data.ee_facilities ??= new EeCityMilitaryProfile(city.Id)
            {
                IsCoastal = FindPortSeaTile(w, city) >= 0
            };
        }

        /// <summary>
        /// Monthly AI pass: cities auto-construct & upgrade military buildings for their current Epoch,
        /// train replacement batches with the equipment available to new recruits,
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
                    EeCityWorks.Month(w, city, prof, culture, era, atWar);
                    int dockLv = prof.Slot(EeMilitaryBuildingKind.NavalDockyard).Level;
                    if (dockLv > maxDockLevel)
                    {
                        maxDockLevel = dockLv;
                        primaryPort = city;
                    }
                }

                // Record the equipment a newly raised (or legacy) corps actually enters service with.
                foreach (var corps in CorpsSystem.Of(realm))
                    if (corps != null && corps.strength >= 1f && corps.ee_equipment == null)
                        BuildLandForceRoster(w, realm, corps, (int)Math.Round(corps.strength));

                // 3. Auto-produce Naval Fleets from Coastal Dockyards & run AI Sea Patrol / Naval & Littoral Seeking
                if (maxDockLevel >= 1 && primaryPort != null)
                    UpdateRealmFleetsAndSeaAi(w, realm, culture, era, maxDockLevel, primaryPort, atWar);
            }
        }

        public static EeUnitLine ResolveLineForCorps(CorpsData corps)
        {
            if (corps == null) return EeUnitLine.MeleeInfantry;

            var arm = corps.arm >= 0 && Enum.IsDefined(typeof(CorpsArmSystem.Arm), corps.arm)
                ? (CorpsArmSystem.Arm)corps.arm
                : CorpsArmSystem.Arm.Infantry;

            return arm switch
            {
                CorpsArmSystem.Arm.Archer => EeUnitLine.RangedAntiArmor,
                CorpsArmSystem.Arm.Chariot or CorpsArmSystem.Arm.Cavalry or CorpsArmSystem.Arm.Mechanized or CorpsArmSystem.Arm.Tank => EeUnitLine.CavalryArmor,
                CorpsArmSystem.Arm.Musket or CorpsArmSystem.Arm.Rifle => EeUnitLine.MeleeInfantry,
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
            var line = ResolveLineForCorps(corps);
            return IssuedSpec(corps, culture, line, era) ?? IssuedSpec(corps, culture, EeUnitLine.MeleeInfantry, era);
        }

        public static EeUnitSpec PrimarySpecOfFleet(Realm realm, FleetData fleet)
        {
            string culture = TechnologySystem.GetCultureOf(realm) ?? "";
            if (fleet == null) return FleetEquipment(null, culture, EeUnitLine.NavalEscort);
            SyncManifest(fleet, culture);
            EeUnitSpec largest = null;
            for (int i = 0; i < EeUnitCatalog.All.Count; i++)
                if (fleet.ee_hulls[i] > 0 && (largest == null || EeUnitCatalog.All[i].BaseHp > largest.BaseHp))
                    largest = EeUnitCatalog.All[i];
            return largest ?? EeUnitCatalog.Get(EeUnitId.WarRaft);
        }

        /// <summary>
        /// Builds the combined-arms Empire Earth regiment roster for a land Corps (from its realm's built City Military Buildings!).
        /// </summary>
        public static List<EeForceRegimentEntry> BuildLandForceRoster(EmpireWorld w, Realm realm, CorpsData corps, int totalSoldiers)
        {
            var result = new List<EeForceRegimentEntry>();
            string culture = realm != null ? (TechnologySystem.GetCultureOf(realm) ?? "") : "";
            var home = corps == null ? realm?.Capital : w?.CityByKey(corps.home_city_id);
            var profile = home != null && home.Alive && home.Realm == realm ? GetOrSyncCityProfile(w, home) : null;
            int Tier(EeMilitaryBuildingKind kind) => profile?.Slot(kind).Level ?? 0;
            var lines = new[]
            {
                IssuedSpec(corps, culture, EeUnitLine.MeleeInfantry, Tier(EeMilitaryBuildingKind.Barracks)),
                IssuedSpec(corps, culture, EeUnitLine.RangedAntiArmor, Tier(EeMilitaryBuildingKind.ArcheryRange)),
                IssuedSpec(corps, culture, EeUnitLine.CavalryArmor, Tier(EeMilitaryBuildingKind.StableFactory)),
                IssuedSpec(corps, culture, EeUnitLine.SiegeArtillery, Tier(EeMilitaryBuildingKind.SiegeFoundry)),
                IssuedSpec(corps, culture, EeUnitLine.AirFighter, Tier(EeMilitaryBuildingKind.Airbase)),
                IssuedSpec(corps, culture, EeUnitLine.AirStrike, Tier(EeMilitaryBuildingKind.Airbase))
            };
            if (corps != null) totalSoldiers = Math.Min(totalSoldiers, (int)Math.Round(corps.strength));
            if (totalSoldiers <= 0) return result;
            // Existing levy members can fight with simple clubs even when their town has no military works.
            bool any = false;
            foreach (var line in lines) if (line != null) any = true;
            if (!any) lines[0] = EeUnitCatalog.Get(EeUnitId.Clubman);
            int[] weights = { 46, 22, 18, 8, 4, 2 };
            int totalWeight = 0;
            for (int i = 0; i < lines.Length; i++) if (lines[i] != null) totalWeight += weights[i];
            int cumulative = 0, assigned = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == null) continue;
                cumulative += weights[i];
                int through = (int)Math.Round((double)totalSoldiers * cumulative / totalWeight);
                int count = through - assigned;
                assigned = through;
                if (count <= 0) continue;
                result.Add(new EeForceRegimentEntry { Spec = lines[i], Count = count,
                    RawUnits = i < 3 ? count : Math.Max(1, count / (i == 3 ? 8 : 6)) });
            }
            return result;
        }

        /// <summary>
        /// Builds the Empire Earth Naval Fleet squadron roster (Escort + Capital + Strike + Naval Air) for a Fleet.
        /// </summary>
        public static List<EeForceRegimentEntry> BuildNavalFleetRoster(Realm realm, int totalWarships,
            bool includeLandingMarines = false, FleetData fleet = null)
        {
            var result = new List<EeForceRegimentEntry>();
            int ships = Math.Max(0, fleet?.warships ?? totalWarships);
            if (ships == 0) return result;
            string culture = realm == null ? "" : TechnologySystem.GetCultureOf(realm) ?? "";
            fleet ??= new FleetData { warships = ships, transports = includeLandingMarines ? ships : 0 };
            SyncManifest(fleet, culture);
            for (int i = 0; i < EeUnitCatalog.All.Count; i++)
            {
                int hulls = fleet.ee_hulls[i];
                if (hulls == 0) continue;
                var hull = EeUnitCatalog.All[i];
                int crew = hull.Line == EeUnitLine.NavalCapital ? 80 : hull.Line == EeUnitLine.NavalStrike ? 70 : 60;
                Add(hull, hulls, crew);
                if (hull.Id == EeUnitId.AircraftCarrier)
                    Add(FleetEquipment(fleet, culture, EeUnitLine.AirFighter), hulls * 4, 12);
            }
            if (includeLandingMarines && fleet.transports > 0)
                Add(FleetEquipment(fleet, culture, EeUnitLine.MeleeInfantry),
                    Math.Min(ships, fleet.transports) * 24, 1);
            return result;

            void Add(EeUnitSpec spec, int count, int crew)
            {
                if (spec != null && count > 0)
                    result.Add(new EeForceRegimentEntry { Spec = spec, RawUnits = count, Count = count * crew });
            }
        }

        public static IEnumerable<(Realm realm, FleetData fleet, int seaTile)> AllActiveFleets(EmpireWorld w)
        {
            if (w == null) yield break;
            EnsureWorld(w);
            foreach (var realm in w.LiveRealms)
            {
                if (realm == null || !realm.Alive) continue;
                foreach (var fleet in NavySystem.Of(realm))
                {
                    if (fleet == null || fleet.warships <= 0) continue;
                    int sea = GetFleetSeaTile(w, realm, fleet);
                    if (sea >= 0) yield return (realm, fleet, sea);
                }
            }
        }

        public static int GetFleetSeaTile(EmpireWorld w, Realm realm, FleetData fleet)
        {
            if (w?.Map == null || fleet == null) return -1;
            if (IsSeaTile(w.Map, fleet.zone_id))
                return fleet.zone_id;
            City home = w.CityByKey(fleet.home_city_id) ?? realm?.Capital;
            return FindPortSeaTile(w, home);
        }

        static void UpdateRealmFleetsAndSeaAi(EmpireWorld w, Realm realm, string culture, int era, int maxDockLevel, City primaryPort, bool atWar)
        {
            var navyFleets = NavySystem.Of(realm);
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
            if (f.localBattle != null) return;
            int position = GetFleetSeaTile(w, realm, f);
            if (!IsSeaTile(w.Map, position)) return;
            int target;
            bool retiring = f.org < 26f || f.warships <= 0 ||
                (f.task == "retreat" && (position != homeSea || f.org < 55f));
            if (retiring)
            {
                target = homeSea;
                f.task = "retreat";
            }
            else if (atWar && f.task == "escort" && SeaRegionSystem.Get(f.target_region_id)?.Center is Cell escort)
                target = escort.Index;
            else if (atWar)
            {
                target = PickWartimeSeaTarget(w, realm, position, homeSea);
                f.task = target == homeSea ? "patrol" : "blockade";
            }
            else
            {
                target = PickCoastalPatrolTile(w.Map, homeSea, unchecked((int)f.id + w.Month));
                f.task = "patrol";
            }
            f.ee_course_tile = target;
            f.zone_id = AdvanceSeaCourse(w.Map, f, position, target, atWar ? 3 + era / 3 : 1);
            var region = SeaRegionSystem.Of(w.CellAt(f.zone_id));
            f.region_id = region?.Id ?? -1;
            f.target_region_id = SeaRegionSystem.Of(w.CellAt(target))?.Id ?? f.region_id;
            FleetEquipment(f, culture: TechnologySystem.GetCultureOf(realm), EeUnitLine.NavalEscort);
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
            if (!IsLandTile(map, landTile)) return -1;
            for (int d = 0; d < 4; d++)
            {
                int sea = map.Neighbor(landTile, d);
                if (IsSeaTile(map, sea)) return sea;
            }
            return -1;
        }

        static int PickCoastalPatrolTile(WorldData map, int home, int seed)
        {
            for (int i = 0; i < 4; i++)
            {
                int next = map.Neighbor(home, (seed + i) & 3);
                if (IsSeaTile(map, next)) return next;
            }
            return home;
        }

        public static int GetFleetTargetTile(FleetData fleet) =>
            fleet == null ? -1 : fleet.ee_course_tile >= 0 ? fleet.ee_course_tile : fleet.zone_id;

        public static EeRealmMilitarySummary BuildSummary(EmpireWorld w, Realm realm)
        {
            var s = new EeRealmMilitarySummary();
            if (w == null || realm == null || !realm.Alive) return s;
            s.Culture = TechnologySystem.GetCultureOf(realm) ?? "";
            s.EpochTier = EeUnitCatalog.CultureEpochTier(s.Culture);
            s.EpochName = EeUnitCatalog.EpochName(s.EpochTier);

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
