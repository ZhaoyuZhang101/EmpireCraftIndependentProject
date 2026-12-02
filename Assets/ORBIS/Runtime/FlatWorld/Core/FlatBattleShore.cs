using System;

namespace Orbis.Flat
{
    /// <summary>A tactical chart whose x=0 follows the geographic shore. Survey once at contact.</summary>
    public sealed class FlatBattleShore
    {
        public const int HalfDepth = 30, HalfWidth = 42;
        const int RowStep = 2;
        const double Degrees = 180 / Math.PI;
        readonly double[] bank = new double[2 * HalfDepth / RowStep + 1];
        readonly FlatSeaPoint origin;
        readonly double cosine, eastX, northX;
        public double RadiansPerMetre { get; }
        public FlatSeaPoint Center => PointAt(0, 0);

        FlatBattleShore(FlatSeaPoint origin, double eastX, double northX, double scale)
        {
            this.origin = origin;
            cosine = Math.Max(.00001, Math.Cos(origin.Latitude / Degrees));
            this.eastX = eastX;
            this.northX = northX;
            RadiansPerMetre = scale;
        }

        static double Wrap(double longitude) => longitude - Math.Floor((longitude + 180) / 360) * 360;
        static FlatSeaPoint Point(double lon, double lat) => new FlatSeaPoint(Wrap(lon), Math.Clamp(lat, -90d, 90d));

        FlatSeaPoint Unwarped(double x, double z)
        {
            double step = RadiansPerMetre * Degrees;
            return Point(origin.Longitude + (eastX * x - northX * z) * step / cosine,
                origin.Latitude + (northX * x + eastX * z) * step);
        }

        double BankAt(double z)
        {
            double row = Math.Clamp((z + HalfDepth) / RowStep, 0d, bank.Length - 1d);
            int i = Math.Min((int)row, bank.Length - 2);
            return bank[i] + (bank[i + 1] - bank[i]) * (row - i);
        }

        public FlatSeaPoint PointAt(double x, double z) => Unwarped(x + BankAt(z), z);

        public void FieldAt(FlatSeaPoint point, out double x, out double z)
        {
            double step = RadiansPerMetre * Degrees;
            double east = Wrap(point.Longitude - origin.Longitude) * cosine / step;
            double north = (point.Latitude - origin.Latitude) / step;
            z = -northX * east + eastX * north;
            x = eastX * east + northX * north - BankAt(z);
        }

        public double Bearing(double dx, double dz, double z)
        {
            double across = dx + dz * (BankAt(z + .5) - BankAt(z - .5));
            return Math.Atan2(eastX * across - northX * dz, northX * across + eastX * dz) * Degrees;
        }

        static bool Anchor(WorldData world, int tile, bool wet, out FlatSeaPoint point)
        {
            point = default;
            if ((uint)tile >= (uint)world.Count) return false;
            double x = tile % world.Width + .5, y = tile / world.Width + .5, best = double.MaxValue;
            point = Point(x * 360 / world.Width - 180, y * 180 / world.Height - 90);
            if (FlatGeographicSurface.IsGroundAt(world, point) != wet) return true;
            // A surveyed coastline can run through the nominal tile centre, especially in straits.
            for (int j = -3; j <= 3; j++)
            for (int i = -3; i <= 3; i++)
            {
                double d = i*i + j*j;
                if (d == 0 || d >= best) continue;
                var p = Point((x + i * .21) * 360 / world.Width - 180, (y + j * .21) * 180 / world.Height - 90);
                if (FlatGeographicSurface.IsGroundAt(world, p) == wet) continue;
                best = d; point = p;
            }
            return best < double.MaxValue;
        }

        public static bool TryFit(WorldData world, int seaTile, int landTile, bool seaOnLeft, double scale, out FlatBattleShore shore)
        {
            shore = null;
            if (world == null || scale <= 0 || !Anchor(world, seaTile, true, out var sea) ||
                !Anchor(world, landTile, false, out var land)) return false;
            double dx = Wrap(land.Longitude - sea.Longitude), dy = land.Latitude - sea.Latitude;
            FlatSeaPoint Between(double t) => Point(sea.Longitude + dx*t, sea.Latitude + dy*t);
            double lo = 0, hi = 1;
            for (int i = 0; i < 23; i++)
            {
                double mid = (lo + hi) * .5;
                if (FlatGeographicSurface.IsGroundAt(world, Between(mid))) hi = mid; else lo = mid;
            }
            var origin = Between((lo + hi) * .5);
            double cosine = Math.Max(.00001, Math.Cos(origin.Latitude / Degrees));
            double probe = .05 * 360 / world.Width;
            double east = Depth(-probe,0) - Depth(probe,0), north = Depth(0,-probe) - Depth(0,probe);
            double length = Math.Sqrt(east * east + north * north);
            if (length < 1e-8)
            {
                east = dx * cosine; north = dy;
                length = Math.Sqrt(east * east + north * north);
            }
            if (length < 1e-12) return false;
            if (!seaOnLeft) length = -length;
            for (int fit = 0; fit < 8; fit++, scale *= .65)
            {
                var candidate = new FlatBattleShore(origin, east / length, north / length, scale);
                if (!candidate.Survey(world, seaOnLeft)) continue;
                shore = candidate; return true;
            }
            return false;

            double Depth(double e, double n)
            {
                var p = Point(origin.Longitude + e / cosine, origin.Latitude + n);
                if (world.GeographicSurface != null) { world.GeographicSurface.At(world, p, out double km, out _); return km; }
                FlatGeographicSurface.ModelAt(world, p, out double cells); return cells;
            }
        }

        bool Survey(WorldData world, bool seaOnLeft)
        {
            bool Left(double x, int z) => FlatGeographicSurface.IsGroundAt(world, Unwarped(x, z)) != seaOnLeft;
            for (int row = 0; row < bank.Length; row++)
            {
                int z = row * RowStep - HalfDepth;
                bool leftAtZero = Left(0, z);
                int step = leftAtZero ? 2 : -2;
                int x = step;
                while (Math.Abs(x) <= HalfWidth && Left(x, z) == leftAtZero) x += step;
                if (Math.Abs(x) > HalfWidth) return false;
                double lo = Math.Min(x, x-step), hi = Math.Max(x, x-step);
                for (int i = 0; i < 13; i++)
                {
                    double mid = (lo+hi)*.5;
                    if (Left(mid,z)) lo = mid; else hi = mid;
                }
                bank[row] = (lo + hi)*.5;
                for (double d = 1; d <= HalfWidth + 1; d += 3)
                    if (!Left(bank[row]-d,z) || Left(bank[row]+d,z)) return false;
            }
            for (int z = -HalfDepth + 1; z < HalfDepth; z += RowStep)
            {
                double edge = BankAt(z);
                if (!Left(edge-.3,z) || Left(edge+.3,z)) return false;
            }
            return true;
        }
    }
}
