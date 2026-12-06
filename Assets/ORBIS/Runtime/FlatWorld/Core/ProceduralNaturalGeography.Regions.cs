using System;

namespace Orbis.Flat
{
    public static partial class ProceduralNaturalGeography
    {
        sealed partial class Builder
        {
            void Subregions()
            {
                var coastForms = new byte[grid.Count];
                int smallRadius = Math.Max(450, cellLength * 3 / 2);
                CoastalForms(coastForms, smallRadius);
                CoastalForms(coastForms, Math.Max(950, cellLength * 11 / 4));
                var kinds = new byte[grid.Count];
                var terrainRing = Ring(Math.Max(700, cellLength * 2));
                for (int i = 0; i < grid.Count; i++)
                {
                    if ((i & 2047) == 0) cancel.ThrowIfCancellationRequested();
                    Part mass = masses.Parts[masses.Id[i]];
                    if (marine[i]) kinds[i] = coastForms[i];
                    else if (!mass.Mainland) kinds[i] = mass.SolitaryIsland ? (byte)0 : (byte)Feature.Island;
                    else if (grid.Water[i] != WaterKind.Lake)
                        kinds[i] = coastForms[i] != 0 ? coastForms[i] : (byte)LandType(i, terrainRing);
                }
                var groups = Group(kinds);
                foreach (Feature kind in new[] { Feature.Island, Feature.Peninsula, Feature.Bay, Feature.Plain,
                    Feature.Hills, Feature.Plateau, Feature.Mountains, Feature.Basin, Feature.Valley })
                    Publish(groups, kind, regions);
                var lakeKind = new byte[grid.Count];
                var riverKind = new byte[grid.Count];
                for (int i = 0; i < grid.Count; i++)
                {
                    if (grid.LakeSample[i] >= 0) lakeKind[i] = (byte)Feature.Lake;
                    if (grid.RiverSample[i] >= 0) riverKind[i] = (byte)Feature.River;
                }
                Publish(Group(lakeKind), Feature.Lake, lakes);
                Publish(Group(riverKind, true), Feature.River, rivers);
            }

            // A peninsula is a coastal protrusion connected back to the thick interior
            // through one mouth. The inverse shape in seawater is a bay. Requiring a
            // genuine tip and one connected attachment excludes straits, isthmuses,
            // isolated islands and long straight stretches of coast.
            void CoastalForms(byte[] forms, int radius)
            {
                var interiorDistance = new int[grid.Count];
                int cores = 0;
                for (int i = 0; i < grid.Count; i++)
                {
                    if (coast[i] != Infinity && coast[i] >= radius) cores++;
                    else interiorDistance[i] = Infinity;
                }
                if (cores == 0) return;
                Spread(interiorDistance, null);
                var fringe = new byte[grid.Count];
                for (int i = 0; i < grid.Count; i++)
                    if (coast[i] < radius && interiorDistance[i] != Infinity && interiorDistance[i] > radius * 1.32 &&
                        (marine[i] || masses.Parts[masses.Id[i]].Mainland))
                        fringe[i] = (byte)(marine[i] ? Feature.Bay : Feature.Peninsula);
                Groups lobes = Group(fringe);
                if (lobes.Parts.Count == 1) return;
                var ring = Ring(radius * 5 / 2);
                var hasTip = new bool[lobes.Parts.Count];
                var contact = new int[grid.Count];
                var mouths = new int[lobes.Parts.Count];
                for (int i = 0; i < grid.Count; i++)
                {
                    int id = lobes.Id[i];
                    if (id == 0) continue;
                    if (!hasTip[id] && interiorDistance[i] >= radius * 1.85 && OneLandwardSector(i, ring))
                        hasTip[id] = true;
                    for (int d = 0; d < 4; d++)
                    {
                        int next = neighbours[i * 8 + d];
                        if (marine[next] == marine[i] && interiorDistance[next] <= radius * 1.32) contact[next] = id;
                    }
                }
                var queue = new int[grid.Count];
                for (int i = 0; i < grid.Count; i++)
                {
                    int id = contact[i];
                    if (id <= 0) continue;
                    mouths[id]++;
                    int start = 0, end = 0;
                    queue[end++] = i; contact[i] = 0;
                    while (start < end)
                    {
                        int curr = queue[start++];
                        for (int d = 0; d < 8; d++)
                        {
                            int next = neighbours[curr * 8 + d];
                            if (contact[next] != id) continue;
                            queue[end++] = next; contact[next] = 0;
                        }
                    }
                }
                for (int i = 0; i < grid.Count; i++)
                {
                    int id = lobes.Id[i];
                    if (id > 0 && hasTip[id] && mouths[id] == 1 && lobes.Parts[id].Count >= 2) forms[i] = fringe[i];
                }
            }

            // Sample equal angular distances along 16 great-circle bearings. Longitude
            // offsets are reusable around a latitude ring, including across the dateline.
            int[] Ring(int hundredths)
            {
                var ring = new int[grid.Height * 16];
                double angle = hundredths * .01 * Rad, sa = Math.Sin(angle), ca = Math.Cos(angle);
                for (int y = 0; y < grid.Height; y++)
                {
                    double lat = ((y + .5) / grid.Height - .5) * Math.PI;
                    double sl = Math.Sin(lat), cl = Math.Cos(lat);
                    for (int k = 0; k < 16; k++)
                    {
                        double bearing = k * Math.PI / 8;
                        double sinDest = sl * ca + cl * sa * Math.Cos(bearing);
                        double dest = Math.Asin(Math.Max(-1, Math.Min(1, sinDest)));
                        double dx = Math.Atan2(Math.Sin(bearing) * sa * cl, ca - sl * sinDest);
                        int dy = FMath.Clamp((int)Math.Floor((dest / Math.PI + .5) * grid.Height), 0, grid.Height - 1);
                        ring[y * 16 + k] = dy * grid.Width + FMath.Wrap((int)Math.Round(dx * grid.Width / (2 * Math.PI)), grid.Width);
                    }
                }
                return ring;
            }

            int OnRing(int cell, int[] ring, int k)
            {
                int offset = ring[cell / grid.Width * 16 + k], w = grid.Width;
                return offset / w * w + (cell % w + offset % w) % w;
            }

            bool OneLandwardSector(int i, int[] ring)
            {
                int mass = masses.Id[i], same = 0, runs = 0;
                bool prev = masses.Id[OnRing(i, ring, 15)] == mass;
                for (int k = 0; k < 16; k++)
                {
                    bool solid = masses.Id[OnRing(i, ring, k)] == mass;
                    if (solid) { same++; if (!prev) runs++; }
                    prev = solid;
                }
                return same <= 7 && runs <= 1;
            }

            Feature LandType(int i, int[] ring)
            {
                Landform form = grid.Form[i];
                switch (form)
                {
                    case Landform.Depression: return Feature.Basin;
                    case Landform.Valley: return Feature.Valley;
                    case Landform.Mountains: return Feature.Mountains;
                    case Landform.Plateau: return Feature.Plateau;
                    case Landform.Hills: return Feature.Hills;
                }
                int bed = grid.Bed[i], above = 0, land = 0;
                for (int k = 0; k < 16; k++)
                {
                    int next = OnRing(i, ring, k);
                    if (marine[next] || grid.Water[next] == WaterKind.Lake) continue;
                    land++;
                    if (grid.Bed[next] >= bed + 300) above++;
                }
                if (above >= 11 && land >= 13) return Feature.Basin;
                if (form == Landform.Plain || form == Landform.Floodplain) return Feature.Plain;
                // Older or painted worlds may have no derived forms. Measure the land
                // neighbours only, so an offshore trench cannot manufacture a mountain.
                int min = bed, max = bed;
                for (int d = 0; d < 8; d++)
                {
                    int next = neighbours[i * 8 + d];
                    if (marine[next] || grid.Water[next] == WaterKind.Lake) continue;
                    min = Math.Min(min, grid.Bed[next]); max = Math.Max(max, grid.Bed[next]);
                }
                int relief = Math.Max(max - min, grid.Relief[i]);
                if (bed >= 1000 && relief <= 400) return Feature.Plateau;
                if (relief >= 800) return Feature.Mountains;
                return relief >= 300 ? Feature.Hills : Feature.Plain;
            }

            void Publish(Groups groups, Feature kind, int[] target)
            {
                // A fragmented mask can contain many single-pixel islands or ponds.
                // Keep the largest physically weighted instances of each feature class.
                int limit = kind == Feature.Plain || kind == Feature.Island ? 36 : 24;
                int count = 0;
                foreach (Part part in ByArea(groups, kind))
                {
                    if (count >= limit) break;
                    bool fresh = kind == Feature.Lake || kind == Feature.River;
                    int anchor = fresh || kind == Feature.Bay ? part.Anchor : part.DryAnchor;
                    if (anchor < 0) continue;
                    int source = kind == Feature.Lake ? grid.LakeSample[anchor] :
                        kind == Feature.River ? grid.RiverSample[anchor] : -1;
                    Feature type = kind == Feature.Mountains && Elongated(part, groups) ? Feature.Range : kind;
                    int rank = part.Area > globeArea * .012 ? 3 : part.Area > globeArea * .003 ? 4 :
                        part.Area > globeArea * .0008 ? 5 : part.Count >= 4 ? 6 : 7;
                    part.Place = Name(type, anchor, rank, source: source);
                    count++;
                }
                for (int i = 0; i < target.Length; i++)
                    if (groups.Id[i] != 0 && groups.Parts[groups.Id[i]].Kind == (byte)kind)
                        target[i] = groups.Parts[groups.Id[i]].Place;
            }

            bool Elongated(Part p, Groups groups)
            {
                if (p.Count < 5) return false;
                double horizontal = Math.Sqrt(p.X * p.X + p.Z * p.Z);
                double length = Math.Sqrt(horizontal * horizontal + p.Y * p.Y);
                if (horizontal < 1e-8 || length < 1e-8) return false;
                double cosLon = p.X / horizontal, sinLon = p.Z / horizontal;
                double sinLat = p.Y / length, cosLat = horizontal / length;
                double xx = 0, yy = 0, xy = 0;
                int id = groups.Id[p.Anchor];
                for (int i = 0; i < grid.Count; i++)
                {
                    if (groups.Id[i] != id) continue;
                    double east = -sinLon * ux[i] + cosLon * uz[i];
                    double north = -sinLat * (cosLon * ux[i] + sinLon * uz[i]) + cosLat * uy[i];
                    double w = rowArea[i / grid.Width];
                    xx += east * east * w; yy += north * north * w; xy += east * north * w;
                }
                double sum = xx + yy, difference = Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy);
                return sum + difference > 4 * (sum - difference);
            }
        }
    }
}
