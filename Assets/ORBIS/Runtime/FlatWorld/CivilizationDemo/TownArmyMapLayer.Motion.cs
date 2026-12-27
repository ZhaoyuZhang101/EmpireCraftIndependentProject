using System;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class TownArmyMapLayer
    {
        // Keep continuity in geographic coordinates only. Both projections are
        // free to move their origin every frame, including across the date line.
        struct MapMotion
        {
            public PlanetLocation Position;
            public float Heading;
            public bool Ready, Moving;

            public void Sample(PlanetLocation wanted, float bearing, float dt, double tileAngle)
            {
                if (!Ready)
                {
                    Position = wanted;
                    Heading = bearing;
                    Ready = true;
                    return;
                }
                if (dt <= 0) return;

                double east = PlanetCoordinateSystem.NearestOffset(wanted.Longitude - Position.Longitude, PlanetCoordinateSystem.Tau);
                double north = wanted.Latitude - Position.Latitude;
                double distance = Math.Sqrt(east * east + north * north) / tileAngle;
                // Normal calendar samples pass through without a second clock or
                // filter. Bound discontinuities from batched updates and reorders.
                double step = 1.65 * dt;
                Moving = distance > 1e-10;
                Position = distance <= step ? wanted : LerpLoc(Position, wanted, (float)(step / distance));
                double turn = PlanetCoordinateSystem.NearestOffset(bearing - Heading, 360);
                Heading = (float)PlanetCoordinateSystem.NearestOffset(Heading + Math.Clamp(turn, -240 * dt, 240 * dt), 360);
            }
        }

        static PlanetLocation LerpLoc(PlanetLocation a, PlanetLocation b, float t)
        {
            double delta = PlanetCoordinateSystem.NearestOffset(b.Longitude - a.Longitude, PlanetCoordinateSystem.Tau);
            double longitude = PlanetCoordinateSystem.NearestOffset(a.Longitude + delta * t, PlanetCoordinateSystem.Tau);
            return new PlanetLocation(longitude, a.Latitude + (b.Latitude - a.Latitude) * t);
        }
    }
}
