using System;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // The battlefield and the ships use the same projected terrain. Sample its surface
    // when the chart changes; wave motion and coastal foam require no mesh rebuilds.
    internal sealed class TownBattleWater : IDisposable
    {
        const int Across = 12;
        internal const float HalfWidth = FlatBattleShore.HalfWidth, HalfDepth = FlatBattleShore.HalfDepth;
        readonly Vector3[] vertices;
        readonly Vector2[] metres;
        readonly PlanetLocation[] locations;
        readonly Transform root;
        readonly Mesh mesh;
        readonly Material surface;
        internal Material Foam { get; }
        readonly MaterialPropertyBlock foamState = new MaterialPropertyBlock();
        static readonly int FoamAge = Shader.PropertyToID("_FoamAge");
        readonly PlanetLocation center;
        readonly float scale;
        int projectionRevision = -1;
        static readonly int WaveTime = Shader.PropertyToID("_WaveTime");

        internal TownBattleWater(Transform parent, RtsFieldBattleSim sim, PlanetLocation location, float metreScale,
            Func<float, float, PlanetLocation> fieldLocation)
        {
            center = location;
            scale = metreScale;
            root = TownDemoView.Child(parent, "战场水面");
            mesh = new Mesh { name = "战区水面地形网格", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/BattleWater");
            surface = new Material(shader) { name = "战区海面 · SW3", hideFlags = HideFlags.DontSave };
            OrbisAssetVisuals.BindWater(surface);
            surface.SetVector("_ArenaShore", new Vector4(sim.ShorelineX, sim.SeaOnWestSide ? -1 : 1,
                sim.Theater == EeBattleTheater.Littoral ? 1 : 0, 0));
            surface.SetVector("_ArenaExtent", new Vector4(HalfWidth, HalfDepth, 0, 0));
            var radial = PlanetCoordinateSystem.SurfaceNormal(center);
            surface.SetVector("_WaterRadial", new Vector4((float)radial.X,(float)radial.Y,(float)radial.Z,0));
            Foam = new Material(surface) { name = "SW3 · 尾流与浪花", hideFlags = HideFlags.DontSave,
                renderQueue = surface.renderQueue + 1 };
            int along = sim.Theater == EeBattleTheater.Littoral ? FlatBattleShore.HalfDepth : 8;
            vertices = new Vector3[(Across + 1) * (along + 1)];
            metres = new Vector2[vertices.Length];
            locations = new PlanetLocation[vertices.Length];
            var tris = new int[Across * along * 6];
            for (int z=0, index=0; z<=along; z++)
            for (int x=0; x<=Across; x++,index++)
            {
                float east = HalfWidth * (2f*x/Across - 1f);
                float north = HalfDepth * (2f*z/along - 1f);
                metres[index] = new Vector2(east,north);
                locations[index] = fieldLocation(east,north);
                vertices[index] = new Vector3(east,0,north);
                if (x==Across || z==along) continue;
                int k=(z*Across+x)*6, above=index+Across+1;
                tris[k]=index; tris[k+1]=above; tris[k+2]=index+1;
                tris[k+3]=index+1; tris[k+4]=above; tris[k+5]=above+1;
            }
            mesh.vertices = vertices;
            mesh.uv = metres;
            // Unity can alias a missing TEXCOORD1 to UV0. Zero tags the whole grid as open water.
            mesh.uv2 = new Vector2[vertices.Length];
            mesh.triangles = tris;
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Draw(FlatScrollNavigator nav, float time)
        {
            if (!TownDemoView.Place(root,nav,center,scale)) return;
            if (projectionRevision != nav.TownSurfaceRevision)
            {
                var toLocal = root.worldToLocalMatrix;
                for (int i=0;i<vertices.Length;i++)
                {
                    if (nav.TryTownSurface(locations[i],out var point,out var orientation))
                        vertices[i] = toLocal.MultiplyPoint3x4(point + (orientation*Vector3.up)*(.018f*scale));
                    else vertices[i] = new Vector3(metres[i].x,0,metres[i].y);
                }
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                projectionRevision = nav.TownSurfaceRevision;
            }
            TownArchitecture.ApplyMapLighting(surface, nav.SurfaceMaterial);
            TownArchitecture.ApplyMapLighting(Foam, nav.SurfaceMaterial);
            surface.SetFloat(WaveTime,time);
            Foam.SetFloat(WaveTime,time);
        }

        internal void SetFoamAge(GameObject effect,float age)
        {
            foamState.SetFloat(FoamAge,age);
            effect.GetComponent<MeshRenderer>().SetPropertyBlock(foamState);
        }

        public void Dispose()
        {
            if (root) UnityEngine.Object.Destroy(root.gameObject);
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (surface) UnityEngine.Object.Destroy(surface);
            if (Foam) UnityEngine.Object.Destroy(Foam);
        }
    }
}
