using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        const float TilesPerTownMetre = (float)EmpireCraft.Core.SettlementGround.MetreInTiles;
        static readonly int GrassWeightId = Shader.PropertyToID("_OrbisGrassMeshWeight"),
            GrassClockId = Shader.PropertyToID("_GrassClock"), GrassGeoId = Shader.PropertyToID("_GrassGeo"),
            GrassLifeId = Shader.PropertyToID("_GrassLife"), GrassFlowId = Shader.PropertyToID("_GrassFlow");
        readonly Group[] grassGroups = new Group[6];
        readonly List<FlatGrassSite> grassSites = new List<FlatGrassSite>();
        readonly Dictionary<int,Vector3> grassSeason = new Dictionary<int,Vector3>();
        Material grassMaterial, grassShadow;
        PlanetLocation grassCentre;
        double grassRadius;
        float grassWeight, previousGrassWeight, cachedRank;
        int grassCount;
        bool triedGrassMaterial;

#if UNITY_EDITOR
        bool suppressGrass, hideGrass;
        float? validationGrassClock;
        Vector2? validationGrassWind;
        internal int GrassTuftsInView => grassCount;
        internal int GrassBatchesInView
        {
            get
            {
                int count = 0;
                if (grassCount > 0)
                    foreach (var group in grassGroups)
                        if (group != null) count += (group.Count + BatchSize - 1) / BatchSize;
                return count;
            }
        }
        internal bool SuppressGrassForValidation
        {
            get => suppressGrass;
            set { if (suppressGrass != value) { suppressGrass = value; hasView = false; } }
        }
        internal bool HideGrassGeometryForValidation
        {
            get => hideGrass;
            set { if (hideGrass != value) { hideGrass = value; hasView = false; } }
        }
        internal float? GrassClockForValidation
        {
            get => validationGrassClock;
            set { validationGrassClock = value; if (grassMaterial) SetGrassClock(timeDrawn); }
        }
        internal Vector2? GrassWindForValidation
        {
            get => validationGrassWind;
            set { if (validationGrassWind != value) { validationGrassWind = value; hasView = false; } }
        }
#endif

        float GrassVisibility(float pixels)
        {
            float pixelsPerMetre = pixels * TilesPerTownMetre;
            if (!IsDrawingModels || pixelsPerMetre <= 8 || (camera.cullingMask & (1 << layer)) == 0 || !SystemInfo.supportsInstancing)
                return 0;
#if UNITY_EDITOR
            if (suppressGrass) return 0;
#endif
            if (!triedGrassMaterial)
            {
                triedGrassMaterial = true;
                var template = Resources.Load<Material>("ORBIS/FlatWorld/PhysicalGrassMaterial");
                if (template && template.shader && template.shader.isSupported)
                {
                    grassMaterial = new Material(template) { hideFlags = HideFlags.DontSave, enableInstancing = true };
                    grassShadow = new Material(grassMaterial) { hideFlags = HideFlags.DontSave };
                    grassShadow.SetFloat("_GrassContact",1);
                    grassShadow.SetFloat("_GrassZWrite",0);
                }
            }
            // Retain the regional cover until individual folded blades resolve.
            return grassMaterial ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(8,19,pixelsPerMetre)) : 0;
        }

        // Camera motion never changes which site wins the density lottery. At lower
        // magnification a stable subset hands off to the painted regional cover.
        void RebuildGrass(PlanetLocation centre,float pixels,bool changedState)
        {
            var rect = camera.pixelRect;
            float area = Mathf.Max(1,rect.width * rect.height);
            // Keep the projected population bounded as the viewport grows or zoom recedes.
            float admitted = Mathf.Min(1.08f,pixels*pixels/(1500f*1500f) * Mathf.Min(1,1440f*900f/area));
            float tier = Mathf.Min(1,Mathf.Ceil((admitted+.08f)*8)*.125f);
            double viewRadius = tileAngle*(.10+.53*rect.size.magnitude/pixels);
            var footprint = nav.MinimapProjection();
            for (int y=-1;y<=1;y+=2)
                for (int x=-1;x<=1;x+=2)
                {
                    var uv = footprint.Sample(new Vector2(x,y));
                    var edge = PlanetCoordinateSystem.FromMapUV(uv.x,uv.y);
                    viewRadius = Math.Max(viewRadius,Distance(centre,edge)+tileAngle*.04);
                }
            if (changedState || tier > cachedRank || tier+.25f < cachedRank ||
                Distance(centre,grassCentre)+viewRadius >= grassRadius || viewRadius < grassRadius*.50)
            {
                grassCentre = centre;
                grassRadius = Math.Min(Math.PI,viewRadius*1.23 + tileAngle*.05);
                cachedRank = tier;
                FlatGrassSites.Collect(world,centre.Longitude,centre.Latitude,grassRadius,grassSites,cachedRank);
                grassSeason.Clear();
            }

            grassCount = 0;
            foreach (var group in grassGroups)
                if (group != null)
                {
                    group.Count = 0;
                    foreach (var batch in group.Batches) batch.Count = 0;
                }
            float metre = tileAngle * TilesPerTownMetre;
            // Include the longest projected sedge shadow at the largest instance scale.
            float margin = 3 + 2.56f*TilesPerTownMetre*pixels;
            for (int i=0;i<grassSites.Count;i++)
            {
                var site = grassSites[i];
                float weight = grassWeight * Mathf.SmoothStep(0,1,Mathf.InverseLerp(site.LodRank-.08f,site.LodRank+.08f,admitted));
                if (weight < .01f) continue;
                var loc = new PlanetLocation(site.Longitude,site.Latitude);
                if (!nav.TryTownSurface(loc,camera,rect,margin,out var at,out var frame)) continue;
                bool marsh = world.Facts.Vegetation[site.Tile] == VegetationCover.Marsh;
                int variant = Math.Min(2,(int)(site.Variation*3));
                int key = (marsh ? 3 : 0)+variant;
                var group = grassGroups[key];
                if (group == null)
                    grassGroups[key] = group = new Group { Mesh = FlatGrassModels.Build(marsh,variant) };
                int block = group.Count / BatchSize, index = group.Count % BatchSize;
                if (block == group.Batches.Count) group.Batches.Add(new Batch());
                var batch = group.Batches[block];
                float yaw = Mathf.Repeat(site.Variation*7.17f+site.LodRank,1)*2*Mathf.PI;
                float scale = metre*Mathf.Lerp(.80f,1.15f,site.Variation);
                batch.Matrices[index] = Matrix4x4.TRS(at,frame*Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0),Vector3.one*scale);
                if (!grassSeason.TryGetValue(site.Tile,out var season))
                {
                    FlatEcology.SampleSurfaceSeason(world,site.Tile,world.Day,out float growth,out _,out float snow,out float wetness);
                    grassSeason[site.Tile] = season = new Vector3(growth,snow,wetness);
                }
                var flow = GrassWind(site.Tile,yaw);
                batch.Life[index] = new Vector4(season.x,season.y,season.z,site.Variation);
                batch.Geo[index] = new Vector4((float)site.Longitude,(float)site.Latitude,yaw,weight);
                batch.Flow[index] = new Vector4(flow.x,flow.y,i,0);
                batch.Count++; group.Count++; grassCount++;
            }
            foreach (var group in grassGroups)
                if (group != null) foreach (var batch in group.Batches)
                    if (batch.Count > 0)
                    {
                        batch.Properties.SetVectorArray(GrassLifeId,batch.Life);
                        batch.Properties.SetVectorArray(GrassGeoId,batch.Geo);
                        batch.Properties.SetVectorArray(GrassFlowId,batch.Flow);
                    }
        }

        static Vector2 RotateWind(Vector2 eastNorth,float yaw)
        {
            float s=Mathf.Sin(yaw), c=Mathf.Cos(yaw);
            return new Vector2(c*eastNorth.x-s*eastNorth.y,s*eastNorth.x+c*eastNorth.y);
        }

        Vector2 GrassWind(int tile,float yaw)
        {
#if UNITY_EDITOR
            if (validationGrassWind.HasValue) return RotateWind(validationGrassWind.Value,yaw);
#endif
            return LocalWind(tile,yaw);
        }

        void RefreshGrassWind()
        {
            foreach (var group in grassGroups)
                if (group != null) foreach (var batch in group.Batches)
                {
                    if (batch.Count == 0) continue;
                    for (int i=0;i<batch.Count;i++)
                    {
                        var site = grassSites[(int)batch.Flow[i].z];
                        var flow = GrassWind(site.Tile,batch.Geo[i].z);
                        batch.Flow[i].x = flow.x; batch.Flow[i].y = flow.y;
                    }
                    batch.Properties.SetVectorArray(GrassFlowId,batch.Flow);
                }
        }

        void SetGrassClock(float clock)
        {
#if UNITY_EDITOR
            clock = validationGrassClock ?? clock;
#endif
            grassMaterial.SetFloat(GrassClockId,clock);
            grassShadow.SetFloat(GrassClockId,clock);
        }

        void RecordGrass(Material drawMaterial)
        {
            if (grassWeight <= 0 || grassCount == 0) return;
#if UNITY_EDITOR
            if (hideGrass) return;
#endif
            foreach (var group in grassGroups)
                if (group != null) foreach (var batch in group.Batches)
                    if (batch.Count > 0) forest.DrawMeshInstanced(group.Mesh,0,drawMaterial,0,batch.Matrices,batch.Count,batch.Properties);
        }

        void DisposeGrass()
        {
            foreach (var group in grassGroups) if (group != null) Release(group.Mesh);
            Release(grassShadow);
            Release(grassMaterial);
        }
    }
}
