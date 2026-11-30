using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        const float NightWatchStart = -.055f, NightWatchEnd = .015f;
        byte nightClosedGates, nightGateOverrides;
        bool nightWatchFilled;
        // The work payload keeps the day orders. Scheduled closures are recalculated on load.
        byte ManualGateMask => (byte)(ClosedGateMask & ~nightClosedGates);

        internal void SampleNightWatch(double day, Vector3 sun)
        {
            if (Site == null) return;
            var up = PlanetCoordinateSystem.SurfaceNormal(Site.Location);
            SampleNightWatch(day, (float)(up.X * sun.x + up.Y * sun.y + up.Z * sun.z));
        }

        void SampleNightWatch(double day, float altitude)
        {
            // Two night samples can straddle an entire local daylight window.
            if (day < GameDay || altitude <= 0 && (nightGateOverrides != 0 || nightWatchFilled) && ElapsedDaylight(day))
            {
                nightGateOverrides = 0;
                nightWatchFilled = false;
            }
            GameDay = day;
            if (altitude < NightWatchStart) IsNight = true;
            else if (altitude > NightWatchEnd) IsNight = false;

            if (IsNight)
            {
                if (!FortificationsStarted) return;
                TryFillNightWatch();
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    int bit = 1 << side;
                    if (((ClosedGateMask | nightGateOverrides) & bit) == 0 && MoveGate(side, true))
                        nightClosedGates |= (byte)bit;
                }
                return;
            }

            nightGateOverrides = 0;
            nightWatchFilled = false;
            if (nightClosedGates == 0 || WallContactActive) return;
            // Parked districts have no encounter actors, but the campaign can still
            // report an actual force at the wall.
            if (navigation == null && Site?.City is City city &&
                TownWallDefense.TryGetContact(city, Site.Key, Site.Tile, out _)) return;
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                int bit = 1 << side;
                if ((nightClosedGates & bit) != 0 && MoveGate(side, false))
                    nightClosedGates &= (byte)~bit;
            }
        }

        bool ElapsedDaylight(double day)
        {
            if (day <= GameDay) return false;
            if (Site == null) return day - GameDay >= 1;
            var site = Site.Location;
            return DaylightDays(GameDay, day, site.Longitude, site.Latitude) > 0;
        }

        void TryFillNightWatch()
        {
            if (nightWatchFilled || Village || Site?.City == null || CompletedFortificationTier == 0 || People.Length == 0) return;
            foreach (var member in roster)
            {
                if (member.GuardRole != TownGuardRole.Infantry) continue;
                nightWatchFilled = true;
                return;
            }
            // Prefer the second resident so that the first remains available for the works.
            for (int offset = 0; offset < People.Length; offset++)
            {
                var candidate = People[(offset + 1) % People.Length];
                if (candidate.GuardRole != TownGuardRole.Civilian || !candidate.Carrying.IsEmpty || candidate.AttendingWall ||
                    !FortificationLayout.IsWithinWall(candidate.Position)) continue;
                SetRole(candidate, TownGuardRole.Infantry);
                candidate.NightShift = true;
                return;
            }
        }
    }
}
