using System;
using System.Threading;

namespace EmpireCraft.Core
{
    // This field supplies only the broad ink wash. The full-resolution ownership vote still
    // determines colour, picking and the narrow stroke, including single-tile enclaves.
    public static class ParchmentBorderField
    {
        public const int MaxWidth = 512;
        public const int Water = -1;
        public static float Reach(int height) => Math.Max(3.5f, height / 48f);

        // Units are meridional cells. Longitude steps shrink with latitude. A step through a
        // pole reaches the opposite meridian on the same terminal ring, never the other pole.
        public static byte[] Build(int[] owners, int width, int height, CancellationToken token)
        {
            if (width < 1 || height < 1 || owners == null || owners.Length != (long)width * height)
                throw new ArgumentException("Invalid parchment ownership grid.");
            token.ThrowIfCancellationRequested();
            var field = new Flood(width, height, token);
            var offshore = (int[])owners.Clone();
            float reach = Reach(height);
            // Distance to a foreign offshore bisector can only affect the printed shore within
            // 'reach'. Stop in the open ocean. Its untouched water never seeds a false border.
            field.Reset(reach + 2);
            field.SeedEdges(owners, offshore);
            field.Spread(owners, offshore);
            field.Reset(reach);
            field.SeedEdges(offshore, null);
            field.Spread(null, null);
            var ink = new byte[owners.Length];
            for (int i = 0; i < ink.Length; i++)
                ink[i] = (byte)Math.Round(255 * Math.Min(1f, field.Distance[i] / reach));
            return ink;
        }

        sealed class Flood
        {
            readonly int width, height;
            readonly CancellationToken token;
            readonly MinHeap<int> queue = new();
            readonly float[] east, diagonal;
            public readonly float[] Distance;

            public Flood(int width, int height, CancellationToken token)
            {
                this.width = width;
                this.height = height;
                this.token = token;
                Distance = new float[width * height];
                east = new float[height];
                diagonal = new float[height];
                for (int y = 0; y < height; y++)
                {
                    east[y] = (float)(Math.Sin(Math.PI * (y + .5) / height) * 2 * height / width);
                    float dx = (float)(Math.Sin(Math.PI * (y + 1) / height) * 2 * height / width);
                    diagonal[y] = (float)Math.Sqrt(1 + dx * dx);
                }
            }

            public void Reset(float radius)
            {
                Array.Fill(Distance, radius);
                queue.Clear();
            }

            public void SeedEdges(int[] ids, int[] offshore)
            {
                for (int y = 0; y < height; y++)
                {
                    token.ThrowIfCancellationRequested();
                    for (int x = 0, i = y * width; x < width; x++, i++)
                    {
                        Edge(i, x + 1 == width ? i + 1 - width : i + 1, east[y] * .5f);
                        if (y + 1 < height) Edge(i, i + width, .5f);
                    }
                }

                void Edge(int a, int b, float halfStep)
                {
                    if (ids[a] == ids[b]) return;
                    if (offshore == null)
                    {
                        if (ids[a] == Water || ids[b] == Water) return;
                        Offer(a, halfStep, 0, null);
                        Offer(b, halfStep, 0, null);
                    }
                    else if (ids[a] == Water) Offer(a, halfStep, ids[b], offshore);
                    else if (ids[b] == Water) Offer(b, halfStep, ids[a], offshore);
                }
            }

            public void Spread(int[] landMask, int[] offshore)
            {
                int count = 0;
                while (queue.Count > 0)
                {
                    if ((count++ & 1023) == 0) token.ThrowIfCancellationRequested();
                    var (distance, i) = queue.Pop();
                    if (distance > Distance[i]) continue;
                    int x = i % width, y = i / width;
                    int west = x == 0 ? i + width - 1 : i - 1;
                    int next = x + 1 == width ? i + 1 - width : i + 1;
                    int owner = offshore == null ? 0 : offshore[i];
                    Visit(west, east[y]);
                    Visit(next, east[y]);
                    if (y > 0)
                    {
                        Visit(i - width, 1);
                        Visit(west - width, diagonal[y - 1]);
                        Visit(next - width, diagonal[y - 1]);
                    }
                    if (y + 1 < height)
                    {
                        Visit(i + width, 1);
                        Visit(west + width, diagonal[y]);
                        Visit(next + width, diagonal[y]);
                    }
                    if (y == 0 || y + 1 == height) Visit(i - x + (x + width / 2) % width, 1);

                    void Visit(int neighbour, float step)
                    {
                        if (landMask == null || landMask[neighbour] == Water)
                            Offer(neighbour, distance + step, owner, offshore);
                    }
                }
            }

            void Offer(int i, float distance, int owner, int[] offshore)
            {
                if (distance >= Distance[i]) return;
                Distance[i] = distance;
                if (offshore != null) offshore[i] = owner;
                queue.Push(distance, i);
            }
        }
    }
}
