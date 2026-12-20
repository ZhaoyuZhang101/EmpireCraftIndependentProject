using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class FlatScrollNavigator
    {
        // The CPU lattice stays in ring-major order. The GPU may reorder its copy
        // of the same triangles without invalidating pick, plant or drape indices.
        sealed class TerrainDisc
        {
            internal readonly int Rows,Columns;
            internal readonly Vector2[] Coordinates;
            internal readonly Vector3[] Vertices;
            internal readonly int[] Indices;
            internal readonly Mesh Geometry;
            internal readonly FlatPlantHeightCache Heights=new();

            internal TerrainDisc(int rows,int columns)
            {
                Rows=rows;
                Columns=columns;
                Coordinates=new Vector2[(rows+1)*(columns+1)];
                Vertices=new Vector3[Coordinates.Length];
                for(int ring=0;ring<=rows;ring++)
                for(int sector=0;sector<=columns;sector++)
                {
                    int i=ring*(columns+1)+sector;
                    float angle=Tau*sector/columns;
                    Vertices[i]=Coordinates[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*ring/rows;
                }
                Indices=new int[rows*columns*6];
                int k=0;
                for(int ring=0;ring<rows;ring++)
                for(int sector=0;sector<columns;sector++)
                {
                    int a=ring*(columns+1)+sector,b=a+columns+1;
                    Indices[k++]=a;Indices[k++]=b;Indices[k++]=a+1;
                    Indices[k++]=a+1;Indices[k++]=b;Indices[k++]=b+1;
                }
                Geometry=new Mesh { name=$"Geodesic local patch {rows}x{columns}",
                    indexFormat=Coordinates.Length<=ushort.MaxValue?IndexFormat.UInt16:IndexFormat.UInt32,
                    vertices=Vertices,uv=Coordinates,triangles=Indices };
                Geometry.OptimizeIndexBuffers();
                Geometry.OptimizeReorderVertexBuffer();
                Geometry.bounds=new Bounds(Vector3.zero,Vector3.one*20);
            }

            internal void Dispose()
            {
                Heights.Dispose();
                if(Geometry)Object.Destroy(Geometry);
            }
        }

        float streetCoverage;
        static readonly int streetCoverageId=Shader.PropertyToID("_FlatStreetCoverage");

        internal void SetStreetCoverage(float opacity)
        {
            streetCoverage=opacity;
            if(surface)surface.SetFloat(streetCoverageId,opacity);
        }

        void SetDisc(TerrainDisc next)
        {
            if(disc==next)return;
            disc=next;
            mesh=disc.Geometry;
            terrainFilter.sharedMesh=mesh;
            // The next BindTownSurface must invalidate all sampled positions
            // even when only the tessellation changed (e.g. opening the brush).
            townSurfaceRadius=0;
        }

        void SelectTerrainDisc()
        {
            bool street=InStreetPlane;
            bool rough=false;
            if(!street && pixels>=160 && !EditingTerrain)
            {
                // Bounds include the bilinear support and the polar cap. On a
                // very broad footprint leave the dense disc in place.
                rough=!FlatGlobeGeometry.TryLocalHeightRange(world,projection.Center,Radius,poles,out var span)
                    || span.y-span.x>1200;
            }
            SetDisc(NearSurfaceLod.LightDisc(IsFlat,atlasMode,pixels,street,EditingTerrain,rough)
                ? lightDisc : fullDisc);
        }

        internal void SyncDepth()
        {
            if(!viewCamera)return;
            // Preserve independent camera effects' flags. Only the bit requested
            // by the atmosphere composite belongs to the local navigator.
            bool required=NearSurfaceLod.NeedsDepth(IsFlat,atlasMode);
            var current=viewCamera.depthTextureMode;
            var wanted=required ? current|DepthTextureMode.Depth : current&~DepthTextureMode.Depth;
            if(current!=wanted)viewCamera.depthTextureMode=wanted;
            var casting=required ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if(terrain && terrain.shadowCastingMode!=casting)terrain.shadowCastingMode=casting;
        }
    }
}
