using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        WorldData naturalAtlasWorld;
        int naturalAtlasRevision;
        INaturalAtlas naturalAtlas, earthNaturalAtlas;
        CancellationTokenSource naturalAtlasRequest;
        internal string NaturalAtlasError { get; private set; }

        internal INaturalAtlas GetNaturalAtlas()
        {
            var world = World;
            if (world == null) return null;
            bool earth = world.Preset == TerrainPreset.Earth;
            int revision = earth ? 0 : world.EffectiveTerrainRevision;
            if (ReferenceEquals(naturalAtlasWorld, world) && naturalAtlasRevision == revision) return naturalAtlas;
            if (!earth && paintingTerrain) return null;

            ResetNaturalAtlas();
            naturalAtlasWorld = world;
            naturalAtlasRevision = revision;
            if (earth && earthNaturalAtlas != null) return naturalAtlas = earthNaturalAtlas;
            naturalAtlasRequest = new CancellationTokenSource();
            _ = BuildNaturalAtlas(world, earth, revision, naturalAtlasRequest);
            return naturalAtlas;
        }

        async Task BuildNaturalAtlas(WorldData world, bool earth, int revision, CancellationTokenSource request)
        {
            var token = request.Token;
            try
            {
                INaturalAtlas built;
                if (earth)
                {
                    var resource = Resources.LoadAsync<TextAsset>("ORBIS/FlatWorld/EarthNaturalGeography");
                    await resource;
                    token.ThrowIfCancellationRequested();
                    var asset = resource.asset as TextAsset;
                    if (!asset) throw new InvalidDataException("找不到地球自然地名资料。");
                    var data = asset.bytes;
                    built = await Task.Run(() => EarthNaturalGeography.Read(data), token);
                }
                else
                {
                    var build = ProceduralNaturalGeography.Capture(world);
                    built = await Task.Run(() => build(token), token);
                }
                if (token.IsCancellationRequested || !ReferenceEquals(world, World)) return;
                if (!earth && world.EffectiveTerrainRevision != revision) return;
                naturalAtlas = built;
                if (earth) earthNaturalAtlas = built;
                hudInfoSource = null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                {
                    NaturalAtlasError = "自然地理资料读取失败";
                    hudInfoSource = null;
                    Debug.LogException(error, this);
                }
            }
            finally
            {
                if (ReferenceEquals(naturalAtlasRequest, request)) naturalAtlasRequest = null;
                request.Dispose();
            }
        }

        void ResetNaturalAtlas()
        {
            naturalAtlasRequest?.Cancel();
            naturalAtlasRequest = null;
            naturalAtlasWorld = null;
            naturalAtlas = null;
            NaturalAtlasError = null;
        }
    }
}
