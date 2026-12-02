using System;

namespace EmpireCraft.Core
{
    public static partial class EeCityMilitarySystem
    {
        public static EeUnitSpec IssuedSpec(CorpsData corps, string culture, EeUnitLine line, int buildingTier)
        {
            if ((uint)line > (uint)EeUnitLine.AirStrike) return null;
            if (corps == null) return Available(culture, line, buildingTier);
            bool firstIssue = corps.ee_equipment == null || (int)line >= corps.ee_equipment.Length || corps.ee_equipment[(int)line] == 0;
            var issued = ReadOrIssue(ref corps.ee_equipment, culture, line, buildingTier);
            // Older saves recorded an arm even when their design and home building were not recorded.
            // Preserve that bought equipment if the building is missing or the local era has since changed.
            if (firstIssue && corps.arm >= 0 && ResolveLineForCorps(corps) == line)
            {
                var arm = (CorpsArmSystem.Arm)corps.arm;
                if (arm != CorpsArmSystem.Arm.Infantry && arm != CorpsArmSystem.Arm.Militia &&
                    (issued == null || EeUnitCatalog.ToLegacyCorpsArm(issued) != arm))
                    foreach (var design in EeUnitCatalog.LineSpecs(line))
                        if (EeUnitCatalog.ToLegacyCorpsArm(design) == arm)
                        {
                            corps.ee_equipment[(int)line] = (int)design.Id + 1;
                            return design;
                        }
            }
            return issued;
        }

        static EeUnitSpec FleetEquipment(FleetData fleet, string culture, EeUnitLine line)
        {
            int tier = EeUnitCatalog.CultureEpochTier(culture);
            if (fleet == null) return Available(culture, line, tier);
            if (fleet.ee_equipment == null)
            {
                // Capture the whole design at commissioning, even if the first caller only draws the flagship.
                foreach (var type in FleetLines)
                    ReadOrIssue(ref fleet.ee_equipment, culture, type, tier);
            }
            return ReadOrIssue(ref fleet.ee_equipment, culture, line, tier);
        }

        public static void RegisterCommissionedHull(FleetData fleet, EeUnitSpec hull, Realm realm)
        {
            if (fleet == null || hull?.Domain != EeDomain.Sea) return;
            string culture = TechnologySystem.GetCultureOf(realm);
            SyncManifest(fleet, culture);
            fleet.ee_hulls[(int)hull.Id]++;
            fleet.warships++;
        }

        internal static void RecordFleetDesigns(FleetData fleet, Realm owner) =>
            SyncManifest(fleet, TechnologySystem.GetCultureOf(owner));

        internal static void MergeFleet(FleetData destination, Realm owner, FleetData incoming, Realm formerOwner)
        {
            // Resolve old count-only saves under each fleet's own culture before combining the manifests.
            RecordFleetDesigns(destination, owner);
            RecordFleetDesigns(incoming, formerOwner);
            for (int i = 0; i < EeUnitCatalog.All.Count; i++)
                destination.ee_hulls[i] += incoming.ee_hulls[i];
            destination.warships += incoming.warships;
            destination.transports += incoming.transports;
        }

        static void SyncManifest(FleetData fleet, string culture)
        {
            int length = EeUnitCatalog.All.Count;
            if (fleet.ee_hulls == null || fleet.ee_hulls.Length < length)
                Array.Resize(ref fleet.ee_hulls, length);
            long recorded = 0;
            for (int i = 0; i < length; i++)
            {
                if (fleet.ee_hulls[i] < 0 || EeUnitCatalog.All[i].Domain != EeDomain.Sea) fleet.ee_hulls[i] = 0;
                recorded += fleet.ee_hulls[i];
            }
            int actual = Math.Max(0, fleet.warships);
            if (actual == recorded) return;
            if (recorded > actual)
            {
                // Cumulative integer apportionment conserves every surviving hull after a campaign loss.
                long prefix = 0, previous = 0;
                for (int i = 0; i < length; i++)
                {
                    prefix += fleet.ee_hulls[i];
                    long kept = (long)Math.Round((double)prefix / recorded * actual);
                    fleet.ee_hulls[i] = (int)(kept - previous);
                    previous = kept;
                }
                return;
            }
            // Old rosters and vessels commissioned through the legacy navy only recorded a hull count.
            int extra = actual - (int)recorded;
            var capital = FleetEquipment(fleet, culture, EeUnitLine.NavalCapital);
            var strike = FleetEquipment(fleet, culture, EeUnitLine.NavalStrike);
            int capitals = capital == null || extra < 2 ? 0 : Math.Max(1, (int)Math.Round(extra * .36));
            int strikers = strike == null || extra - capitals < 2 ? 0 : Math.Max(1, (int)Math.Round(extra * .22));
            var escort = FleetEquipment(fleet, culture, EeUnitLine.NavalEscort) ?? EeUnitCatalog.Get(EeUnitId.WarRaft);
            fleet.ee_hulls[(int)escort.Id] += extra - capitals - strikers;
            if (capitals > 0) fleet.ee_hulls[(int)capital.Id] += capitals;
            if (strikers > 0) fleet.ee_hulls[(int)strike.Id] += strikers;
        }

        static readonly EeUnitLine[] FleetLines =
        {
            EeUnitLine.NavalEscort, EeUnitLine.NavalCapital, EeUnitLine.NavalStrike,
            EeUnitLine.AirFighter, EeUnitLine.MeleeInfantry
        };

        static EeUnitSpec ReadOrIssue(ref int[] kit, string culture, EeUnitLine line, int tier)
        {
            const int lines = (int)EeUnitLine.AirStrike + 1;
            int slot = (int)line;
            if ((uint)slot >= lines) return null;
            if (kit == null || kit.Length < lines) Array.Resize(ref kit, lines);
            int encoded = kit[slot];
            if (encoded < 0) return null;
            if (encoded > 0 && encoded <= EeUnitCatalog.All.Count)
            {
                var stored = EeUnitCatalog.Get((EeUnitId)(encoded - 1));
                if (stored.Line == line) return stored;
            }
            var issued = Available(culture, line, tier);
            kit[slot] = issued == null ? -1 : (int)issued.Id + 1;
            return issued;
        }

        static EeUnitSpec Available(string culture, EeUnitLine line, int tier)
        {
            EeUnitCatalog.TryResolveBestInLine(culture, line, tier, out var spec, out _);
            return spec;
        }
    }
}
