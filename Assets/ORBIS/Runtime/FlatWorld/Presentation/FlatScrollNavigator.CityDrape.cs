using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatScrollNavigator
    {
        internal int CityWindowPixels => viewCamera ? Mathf.Max(viewCamera.pixelWidth,viewCamera.pixelHeight) : 1600;

        // Re-use the source triangles, UV lattice and clip-W of LocalSurface. A second,
        // independently tessellated plane cuts through relief between sample points.
        // The covered disc is conservative in both the stereographic and spherical views.
        internal void BindCityDrape(Material target, TownSite site, CityPoint centre, float half)
        {
            float radius = townSurfaceRadius > 0 ? townSurfaceRadius : Radius;
            BindLatticeProjection(target, radius, townSurfaceRadius > 0 ? townSurfaceRelief : ReliefParameters,
                new Vector4(world.Width,world.Height,1f/world.Width,1f/world.Height));
            target.SetTexture("_VisualTex", maps.VisualTexture);
            var basis = PlanetCoordinateSystem.LocalFrame(site.Location, default, 1);
            target.SetVector("_CityEast", V(basis.East));
            target.SetVector("_CityNorth", V(basis.North));
            target.SetVector("_CityUp", V(basis.Up));
            float units = site.Scale * CityViewTerrain.TownMetresPerCityMetre;
            target.SetVector("_CitySheet", new Vector4(.5f - (float)centre.X / (2 * half),
                .5f - (float)centre.Y / (2 * half), .5f / (half * units), 1));
        }

        // Mesh.Set* copies the arrays synchronously on the main thread. All towns
        // can share one scratch patch instead of retaining a growing copy per sheet.
        // Cells above the half-disc limit borrow the actual terrain mesh.
        const int PatchCells = Rings * Sectors / 2;
        Vector3[] cityLattice;
        CityPatchScratch cityPatch;

        sealed class CityPatchScratch
        {
            const int Capacity = PatchCells + Rings + Sectors + 1;
            public readonly Vector3[] Vertices = new Vector3[Capacity];
            public readonly Vector2[] UV = new Vector2[Capacity];
            public readonly int[] Faces = new int[PatchCells * 6];
        }

        internal sealed class CityDrape
        {
            RectInt window;
            bool initialized;

            // Cache a sector of the actual terrain mesh for small towns. A close city
            // covering the screen borrows the original mesh without copying it.
            internal void Project(FlatScrollNavigator nav, TownSite site, CityPoint centre, float half,
                MeshFilter filter, Mesh patch)
            {
                float radius = nav.townSurfaceRadius > 0 ? nav.townSurfaceRadius : nav.Radius;
                var location = site.Offset(new Vector2((float)centre.X, (float)centre.Y) *
                    CityViewTerrain.TownMetresPerCityMetre);
                var p = nav.LocalPoint(PlanetCoordinateSystem.SurfaceNormal(location));
                float d = p.magnitude;
                // The differential of the angular -> plane map is bounded by
                // sec^2(theta/2) on the visible cap, with a full fallback near the limb.
                float extent = half * site.Scale * CityViewTerrain.TownMetresPerCityMetre * 1.415f;
                float far = d + extent;
                extent *= far < 1.35f ? 1f / Mathf.Pow(Mathf.Cos(far * .5f), 2) : 6;
                float step = Rings / radius;
                int first = Mathf.Clamp((Mathf.FloorToInt((d - extent) * step) - 1) & ~3, 0, Rings-1);
                int last = Mathf.Clamp((Mathf.CeilToInt((d + extent) * step) + 4) & ~3, first + 1, Rings);
                int left = 0, columns = Sectors;
                if (d > extent)
                {
                    float angle = Mathf.Atan2(p.y, p.x) * Sectors / Tau;
                    float width = Mathf.Asin(Mathf.Min(1, extent / d)) * Sectors / Tau;
                    left = (Mathf.FloorToInt(angle - width) - 1) & ~3;
                    columns = Mathf.Min(Sectors, ((Mathf.CeilToInt(angle + width) + 4) & ~3) - left);
                }
                if (columns * (last - first) > PatchCells)
                {
                    if (filter.sharedMesh != nav.mesh) filter.sharedMesh = nav.mesh;
                    return;
                }
                if (filter.sharedMesh != patch) filter.sharedMesh = patch;
                var next = new RectInt(left, first, columns, last - first);
                if (initialized && window == next) return;
                window = next;
                initialized = true;
                int rows = last - first, stride = columns + 1;
                int n = (rows + 1) * stride, count = 6 * rows * columns;
                patch.Clear();
                if (columns == Sectors && left == 0)
                {
                    // Complete rings are contiguous in the original lattice. Their
                    // indices start at zero even when the first visible ring is not.
                    if (nav.cityLattice == null)
                    {
                        nav.cityLattice = new Vector3[nav.lattice.Length];
                        for (int i = 0; i < nav.lattice.Length; ++i) nav.cityLattice[i] = nav.lattice[i];
                    }
                    patch.SetVertices(nav.cityLattice, first * stride, n);
                    patch.SetUVs(0, nav.lattice, first * stride, n);
                    patch.SetTriangles(nav.triangles, 0, count, 0, false);
                }
                else
                {
                    var scratch = nav.cityPatch ??= new CityPatchScratch();
                    var faces = scratch.Faces;
                    int i = 0, k = 0;
                    for (int r = 0; r <= rows; r++)
                    for (int c = 0; c <= columns; c++, i++)
                    {
                        int sector = (left + c) & (Sectors - 1);
                        if (sector == 0 && c == columns) sector = Sectors;
                        var coord = nav.lattice[(first + r) * (Sectors + 1) + sector];
                        scratch.Vertices[i] = scratch.UV[i] = coord;
                        if (c == columns || r == rows) continue;
                        faces[k++] = i; faces[k++] = i + stride; faces[k++] = i + 1;
                        faces[k++] = i + 1; faces[k++] = i + stride; faces[k++] = i + stride + 1;
                    }
                    patch.SetVertices(scratch.Vertices, 0, n);
                    patch.SetUVs(0, scratch.UV, 0, n);
                    patch.SetTriangles(faces, 0, count, 0, false);
                }
                patch.bounds = nav.mesh.bounds;
            }
        }
    }
}
