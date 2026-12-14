using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Material paving;
        Mesh streetBed, bridgeCasters;
        System.Collections.Generic.List<(CityPoint a, CityPoint b)> footways, crossings;
        Vector3 bedOrigin, bakingAt;
        float bedCoverage, bakingCoverage;
        Task<CityStreetPaving> baking;
        bool pavingFailed;
        internal int DeckCount {get;private set;}
        internal bool Paved => streetBed && streetBed.vertexCount > 0;

        // Only detached layout data reaches the worker. The old mesh stays in the command
        // stream until its successor is uploaded, including while panning across a district.
        void PrepareStreets()
        {
            if (baking != null && baking.IsCompleted)
            {
                if (baking.IsCompletedSuccessfully)
                {
                    var replacement = baking.Result.CreateMesh();
                    if (bridgeCasters) UnityEngine.Object.Destroy(bridgeCasters);
                    bridgeCasters=baking.Result.BridgeCasters();
                    DeckCount=baking.Result.BuiltBridges;
                    yards=baking.Result.Yards;
                    yardGeo=null;
                    footways = baking.Result.Footways;
                    crossings = baking.Result.Crossings;
                    replacement.hideFlags = HideFlags.DontSave;
                    replacement.UploadMeshData(true);
                    if (streetBed) UnityEngine.Object.Destroy(streetBed);
                    streetBed = replacement;
                    bedOrigin = bakingAt;
                    bedCoverage = bakingCoverage;
                }
                else
                {
                    pavingFailed = true;
                    Debug.LogWarning("City street surface unavailable: " + baking.Exception?.GetBaseException().Message);
                }
                baking = null;
            }
            if (baking != null || pavingFailed) return;
            var offset = frame.Centre - bedOrigin;
            float reach = Mathf.Min(frame.Radius,plan.Era < 4 ? 1600f : 1120f);
            float required = Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.z)) + reach;
            if (streetBed && required <= bedCoverage-64f) return;
            bakingAt = frame.Centre;
            bakingCoverage = Mathf.Max(510, reach + 240);
            var centre = new CityPoint(bakingAt.x,bakingAt.z);
            float extent = bakingCoverage;
            var snapshot = plan;
            baking = Task.Run(()=>CityStreetPaving.Bake(snapshot.City,snapshot.Layout,centre,extent));
        }

        void DrawStreets(FlatScrollNavigator nav)
        {
            if (!streetBed || !paving) return;
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial,paving);
            paving.SetMatrix(ClipId,frame.Clip);
            paving.SetFloat("_CityPixelsPerMetre",frame.PixelsPerMetre);
            paving.SetVector(RadialId,frame.Radial);
            foreach(var n in adjoining)
            {
                if (!n.drawing || !n.streetBed) continue;
                commands.DrawMesh(n.streetBed,n.placement,paving,0,0);
                Batches++;
            }
            commands.DrawMesh(streetBed,Matrix4x4.identity,paving,0,0);
            Batches++;
        }

        void ReleaseStreets()
        {
            if (streetBed) UnityEngine.Object.Destroy(streetBed);
            if (bridgeCasters) UnityEngine.Object.Destroy(bridgeCasters);
            streetBed = bridgeCasters = null;
            DeckCount=0;
            yardGeo=null;
            yards=null;
            footways = crossings = null;
            baking = null;
            pavingFailed = false;
        }
    }
}
