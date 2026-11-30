using System;
using System.Threading.Tasks;
using Orbis.Flat;

namespace EmpireCraft.UI
{
    // One visible chart at a time. The coastline is the same one used for globe picking
    // and navigation; political ownership is layered over it by each map.
    internal sealed class PoliticalMapTerrain
    {
        readonly WorldData world;
        bool[] land = Array.Empty<bool>();
        sbyte[] tone = Array.Empty<sbyte>();
        Column[] columns = Array.Empty<Column>();
        float lastX, lastY, lastWidth, lastHeight;
        int lastRows, lastRevision;
        FlatTerrainFacts lastFacts;
        FlatGeographicSurface lastSurvey;

        struct Column
        {
            public double Longitude;
            public int West, Left, Right, East;
            public float Fraction;
        }

        public PoliticalMapTerrain(WorldData world) { this.world = world; }

        public bool IsLand(int pixel) => land[pixel];
        public float Relief(int pixel) => land[pixel] ? tone[pixel] * (1f / 127f) : 0f;
        public float Shallowness(int pixel) => land[pixel] ? 0f : tone[pixel] * (1f / 127f);

        public void Prepare(float x, float y, float width, float height, int columnCount, int rowCount)
        {
            int revision = world.EffectiveTerrainRevision;
            if (lastRows == rowCount && columns.Length == columnCount && lastRevision == revision &&
                lastX == x && lastY == y && lastWidth == width && lastHeight == height &&
                lastFacts == world.Facts && lastSurvey == world.GeographicSurface) return;

            int count = checked(columnCount * rowCount);
            if (land.Length != count) { land = new bool[count]; tone = new sbyte[count]; }
            if (columns.Length != columnCount) columns = new Column[columnCount];
            for (int px = 0; px < columnCount; px++)
            {
                double tileX = x + (px + .5) * width / columnCount;
                tileX -= world.Width * Math.Floor(tileX / world.Width);
                int basis = (int)Math.Floor(tileX - .5);
                columns[px] = new Column {
                    Longitude = tileX * 360 / world.Width - 180,
                    West = FMath.Wrap(basis - 1, world.Width), Left = FMath.Wrap(basis, world.Width),
                    Right = FMath.Wrap(basis + 1, world.Width), East = FMath.Wrap(basis + 2, world.Width),
                    Fraction = (float)(tileX - .5 - basis)
                };
            }

            // Central differences in metres, with modest cartographic vertical exaggeration.
            // A north-west light is fixed on the chart; neighbouring pixels interpolate the
            // slopes at DEM centres so a political boundary cannot introduce a lighting seam.
            const double circumference = 40030200.0;
            const double exaggeration = 70.0;
            float northScale = (float)(exaggeration * world.Height / circumference);
            Parallel.For(0, rowCount, FlatWorkerPolicy.Options(default), py =>
            {
                int start = py * columnCount;
                double tileY = y + (py + .5) * height / rowCount;
                if (tileY < 0 || tileY >= world.Height)
                {
                    Array.Clear(land, start, columnCount);
                    Array.Clear(tone, start, columnCount);
                    return;
                }
                double latitude = tileY * 180 / world.Height - 90;
                var groundRow = FlatGeographicSurface.PrepareGroundRow(world, latitude);
                float eastScale = (float)(exaggeration * world.Width / (2 * circumference *
                    Math.Max(.08, Math.Cos(latitude * Math.PI / 180))));
                int basis = (int)Math.Floor(tileY - .5);
                float fy = (float)(tileY - .5 - basis);
                int south = Row(basis - 1), lower = Row(basis), upper = Row(basis + 1), north = Row(basis + 2);
                int lastSlopeColumn = -1, lastDepthColumn = -1;
                float lowerLeft = 0, lowerRight = 0, upperLeft = 0, upperRight = 0;
                int depthSW = 0, depthSE = 0, depthNW = 0, depthNE = 0;
                for (int px = 0; px < columnCount; px++)
                {
                    var c = columns[px];
                    int i = start + px;
                    land[i] = groundRow.IsGroundAt(c.Longitude);
                    if (!land[i])
                    {
                        if (lastDepthColumn != c.Left)
                        {
                            depthSW = Depth(lower + c.Left); depthSE = Depth(lower + c.Right);
                            depthNW = Depth(upper + c.Left); depthNE = Depth(upper + c.Right);
                            lastDepthColumn = c.Left;
                        }
                        float depth = FMath.Lerp(FMath.Lerp(depthSW, depthSE, c.Fraction), FMath.Lerp(depthNW, depthNE, c.Fraction), fy);
                        tone[i] = (sbyte)Math.Round(127f / (1f + depth / 450f));
                        continue;
                    }
                    // Every texel between the same four DEM centres shares their gradients.
                    if (lastSlopeColumn != c.Left)
                    {
                        lowerLeft = SlopeTowardLight(south, lower, upper, c.West, c.Left, c.Right, eastScale, northScale);
                        lowerRight = SlopeTowardLight(south, lower, upper, c.Left, c.Right, c.East, eastScale, northScale);
                        upperLeft = SlopeTowardLight(lower, upper, north, c.West, c.Left, c.Right, eastScale, northScale);
                        upperRight = SlopeTowardLight(lower, upper, north, c.Left, c.Right, c.East, eastScale, northScale);
                        lastSlopeColumn = c.Left;
                    }
                    float tilt = FMath.Lerp(FMath.Lerp(lowerLeft, lowerRight, c.Fraction), FMath.Lerp(upperLeft, upperRight, c.Fraction), fy);
                    tone[i] = (sbyte)Math.Round(127 * tilt / (1 + Math.Abs(tilt)));
                }
            });
            lastRows = rowCount; lastRevision = revision; lastFacts = world.Facts; lastSurvey = world.GeographicSurface;
            lastX = x; lastY = y; lastWidth = width; lastHeight = height;
        }

        int Row(int y) => FMath.Clamp(y, 0, world.Height - 1) * world.Width;
        int Depth(int i) => Math.Max(0, world.WaterLevel[i] - world.Elevation[i]);

        float SlopeTowardLight(int south, int row, int north, int west, int x, int east, float eastScale, float northScale)
        {
            var bed = world.Elevation;
            // Keep offshore bathymetry from cutting a dark rim into low coastal plains.
            float dx = Math.Max(0, (int)bed[row + east]) - Math.Max(0, (int)bed[row + west]);
            float dy = Math.Max(0, (int)bed[north + x]) - Math.Max(0, (int)bed[south + x]);
            return dx * eastScale - dy * northScale;
        }
    }
}
