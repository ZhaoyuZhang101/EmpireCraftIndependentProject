using System;
using Ink = System.ValueTuple<byte, byte, byte>;

namespace Orbis.Flat
{
    public static partial class CityMapRaster
    {
        // Sample in the same local frame as the street models. The front is -Z.
        // The centre of a texel must be on the deed, even when a line or tree
        // would otherwise round out past a rotated corner on a coarse atlas.
        static void PaintAmenity(CityBuilding b, int era, byte[] image, int size, double ox, double oy, double mpp)
        {
            if (b.Footprint == null || b.Footprint.Length < 3 || b.Width <= 0 || b.Depth <= 0) return;
            double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
            foreach (var p in b.Footprint)
            {
                x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X);
                z0 = Math.Min(z0, p.Y); z1 = Math.Max(z1, p.Y);
            }
            int left = Math.Max(0, (int)Math.Floor((x0 - ox) / mpp));
            int right = Math.Min(size - 1, (int)Math.Floor((x1 - ox) / mpp));
            int bottom = Math.Max(0, (int)Math.Floor((z0 - oy) / mpp));
            int top = Math.Min(size - 1, (int)Math.Floor((z1 - oy) / mpp));
            if (left > right || bottom > top) return;

            var swatch = BuildingColour(b.Kind);
            int variant = CityAmenities.Variant(b);
            bool small = Math.Min(b.Width, b.Depth) < 4.1 * mpp;
            var u = b.Axis * (1 / b.Width);
            var v = b.Axis.Perp * (1 / b.Depth);
            // Two samples on each axis keep fine court markings visible at
            // street-map scale. A close inspection already resolves the trim.
            int steps = mpp > .14 && !small ? 2 : 1;
            for (int j = bottom; j <= top; j++)
            for (int i = left; i <= right; i++)
            {
                var p = new CityPoint(ox + (i + .5) * mpp, oy + (j + .5) * mpp);
                if (!CityGeometry.Contains(b.Footprint, p)) continue;
                int k = (j * size + i) * 4;
                int r = 0, g = 0, blue = 0;
                for (int row = 0; row < steps; row++)
                for (int col = 0; col < steps; col++)
                {
                    var d = p - b.Centre;
                    if (steps > 1) d += new CityPoint(col - .5, row - .5) * (.5 * mpp);
                    double x = CityPoint.Dot(d, u), z = CityPoint.Dot(d, v);
                    Ink ink = small ? swatch : b.Kind switch
                    {
                        CityBuildingKind.PocketPark => Garden(x * 18, z * 16, variant),
                        CityBuildingKind.PublicToilet => Washhouse(x * 8, z * 6, variant),
                        CityBuildingKind.Recreation => Playground(x * 20, z * 16, variant, era),
                        _ => Restaurant(x * 12, z * 10, variant, era)
                    };
                    r += ink.Item1; g += ink.Item2; blue += ink.Item3;
                }
                image[k] = (byte)(r / (steps * steps));
                image[k + 1] = (byte)(g / (steps * steps));
                image[k + 2] = (byte)(blue / (steps * steps));
                image[k + 3] = 255;
            }
        }

        static double Radius2(double x, double z) => x * x + z * z;

        static Ink Garden(double x, double z, int variant)
        {
            // Paired crowns, a shaded edge and a sunlit top on each tree.
            double u = Math.Abs(x) - 6.15, v = Math.Abs(z) - 5.08;
            if (Radius2(u, v) < 4.4)
            {
                if (Radius2(u + .42, v - .47) < 1.52) return (123, 165, 87);
                return Radius2(u, v) < 3.4 ? new Ink(71, 126, 75) : new Ink(49, 95, 71);
            }
            double r = Radius2(x, z - .4);
            if (variant == 0)
            {
                if (r < 3.24) return r < 2.48 ? new Ink(75, 165, 171) : new Ink(50, 125, 135);
                if (r < 4.75) return (244, 231, 194);
            }
            else
            {
                double a = Math.Abs(x), b = Math.Abs(z - .4);
                if (Math.Max(a, b) < 2.35 && a + b < 3.33)
                {
                    if (r < .17) return (240, 193, 117);
                    return Math.Abs(a - b) < .18 || Math.Min(a, b) < .14 ? new Ink(93, 145, 120) : new Ink(53, 107, 98);
                }
            }
            if (r > 8.5 && r < 17 || Math.Abs(x - .58 * Math.Sin(z * .48)) < .75 ||
                Math.Abs(z - .4 + .65 * Math.Sin(x * .5)) < .7) return (232, 212, 173);
            return Math.Abs(x) > 8.57 || Math.Abs(z) > 7.54 ? new Ink(94, 137, 80) : new Ink(155, 188, 113);
        }

        static Ink Washhouse(double x, double z, int variant)
        {
            double a = Math.Abs(x);
            if (a > 3.62 || z > 2.76) return (117, 149, 103);
            if (a < 3.2 && z >= -1 && z <= 2.5)
            {
                if (a > 3 || z < -.75 || z > 2.28) return (49, 90, 105);
                if (Math.Abs(z - .75) < .16) return (156, 204, 211);
                return z > .75 ? new Ink(90, 156, 178) : new Ink(71, 126, 146);
            }
            if (a < 3.24 && z < -1 && z > -1.47)
                return variant == 0 ? new Ink(205, 167, 109) : new Ink(173, 87, 61);
            if (z < -1.47 && z > -2.02 && (a < .57 || Math.Abs(a - 2) < .57)) return (56, 78, 87);
            return (216, 208, 186);
        }

        static Ink Playground(double x, double z, int variant, int era)
        {
            double a = Math.Abs(x), b = Math.Abs(z);
            if (a > 9.57 || b > 7.58) return (96, 135, 99);
            if (variant == 0)
            {
                if (a > 8.85 || b > 6.56) return (170, 107, 78);
                if (a > 8.52 || b > 6.25 || a < .15 || Math.Abs(Radius2(x, z) - 5.1) < .72 ||
                    a >= 5 && Math.Abs(b - 2.28) < .16 || b < 2.42 && Math.Abs(a - 5) < .16) return (250, 237, 205);
                if (a > 5 && b < 2.28)
                {
                    if (a > 7.65 && a < 8.12 && b < 1.18) return (246, 225, 186);
                    return (201, 109, 75);
                }
                return era >= 4 ? new Ink(50, 130, 123) : new Ink(130, 159, 96);
            }
            if (variant == 1)
            {
                if (Math.Abs(x + 4) < 3.1 && b < 4.9)
                {
                    if (z > 2.14) return z > 2.61 ? new Ink(111, 99, 77) : new Ink(243, 220, 166);
                    if (Math.Abs(x + 5.48) < 1.06) return (220, 104, 62);
                    if (Math.Abs(x + 2.5) < 1.06) return (242, 184, 59);
                }
                if (Math.Abs(x - 4.2) < 3.18 && Math.Abs(z - 1) < 3)
                {
                    if (Math.Abs(x - 4.2) > 2.74 || Math.Abs(z - 1) < .24) return (78, 106, 103);
                    if (Math.Abs(z - .28) < .61 && Math.Abs(Math.Abs(x - 4.2) - 1.36) < .85) return (176, 92, 63);
                }
                return (226, 200, 147);
            }
            if (a < 6.85 && z > 1.15 && z < 6.85)
            {
                if (a > 6.37 || z < 1.62 || z > 6.45) return (114, 75, 55);
                return z < 3.32 ? new Ink(221, 165, 104) : new Ink(177, 70, 53);
            }
            if (a > .72 && a < 6.2 && z < -.6 && z > -6.14 && (-z - .6) % 2.28 < .78) return (152, 99, 59);
            return (216, 199, 163);
        }

        static Ink Restaurant(double x, double z, int variant, int era)
        {
            double a = Math.Abs(x);
            Ink tile = variant == 0 ? new Ink(173, 73, 54) : new Ink(35, 108, 101);
            if (a < 4.55 && z > -.12 && z < 3.96)
            {
                if (Math.Abs(z - 1.92) < .15) return (235, 192, 140);
                return z > 1.92 || 4.55 - a < 2 - Math.Abs(z - 1.92) ? Mix(tile, new Ink(248, 211, 148), .23) : tile;
            }
            if (a < 4.16 && z <= -.12 && z > -1.06)
                return era >= 4 && (int)((x + 4.16) * 1.57) % 2 == 1 ? new Ink(252, 225, 165) : tile;
            double u = a - 2.88, v = z + 2.95;
            if (Radius2(u, v) < 1.98)
            {
                if (Radius2(u, v) < .07) return tile;
                if (Math.Abs(u) > Math.Abs(v)) return (249, 227, 180);
                return x < 0 ? new Ink(210, 108, 68) : new Ink(231, 168, 71);
            }
            if (a > 5.25 || z > 4.48) return (109, 145, 94);
            return (226, 201, 162);
        }
    }
}
