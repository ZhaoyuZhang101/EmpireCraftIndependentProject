using System;
using UnityEngine;
using Orbis.Planet;
namespace Orbis.Flat
{
    /// <summary>Low-frequency visual weather shared by globe and local map.</summary>
    public sealed class FlatSkyRenderer : MonoBehaviour
    {
        static readonly int[] surfaceLightVectors=Array.ConvertAll(new[] { "_FlatSun","_OrbisNightParams","_OrbisMoon",
            "_OrbisMoonColor","_OrbisNightSkyColor","_OrbisAirglowColor" },Shader.PropertyToID);
        static readonly int[] surfaceLightFloats=Array.ConvertAll(new[] { "_FlatDayNight","_FlatNightAdaptation",
            "_FlatCloudShadows","_SkyReady","_SkyClock","_FlatAtmosphere" },Shader.PropertyToID);
        static readonly int surfaceSkyTexture=Shader.PropertyToID("_SkyTex");
        static readonly int chartCenterId=Shader.PropertyToID("_TownChartCenter");
        static readonly int worldToPlanetId=Shader.PropertyToID("_TownWorldToPlanet");

        internal readonly struct ModelFrame
        {
            readonly Vector4 center;
            internal readonly Matrix4x4 WorldToPlanet;
            internal bool IsAtlas => center.w < 0;

            internal ModelFrame(PlanetVector up, float morph, float spin)
            {
                center = new Vector4((float)up.X, (float)up.Y, (float)up.Z, morph);
                var inverseSpin = Quaternion.AngleAxis(-spin * Mathf.Rad2Deg, Vector3.up);
                WorldToPlanet = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Rotate(inverseSpin);
            }

            internal void Apply(Material target)
            {
                target.SetVector(chartCenterId, center);
                target.SetMatrix(worldToPlanetId, WorldToPlanet);
            }
        }

        // Map objects consume the camera's published sky, including the same cloud column and moon ephemeris.
        internal static void CopySurfaceLighting(Material source,Material target)
        {
            if(!source||!target)return;
            foreach(int id in surfaceLightVectors)target.SetVector(id,source.GetVector(id));
            foreach(int id in surfaceLightFloats)target.SetFloat(id,source.GetFloat(id));
            target.SetTexture(surfaceSkyTexture,source.GetTexture(surfaceSkyTexture));
        }

        public RenderTexture Texture { get; private set; }
        public RenderTexture ColumnTexture { get; private set; }
        RenderTexture weatherBack, weatherStrip, columnBack, columnStrip;
        int pendingStrip = -1;
        const int ColumnStrips = 4;
        // The radial column reads a cubic weather filter (two texels) after a
        // latitude warp of at most .00105 * .95 UV (two more rows at 1024 high).
        const int WeatherGuardRows = 4;
        static readonly int weatherRowsId = Shader.PropertyToID("_WeatherRows");
        public double Clock { get; private set; }
        public bool Ready { get { return Texture && ColumnTexture && bake && hpColumn && rendered && Texture.IsCreated() && ColumnTexture.IsCreated(); } }
        public string Status { get; private set; } = "云层缓存等待启用。";
        public int CacheWidth { get; private set; }
        const int ClimateWidth = FlatSkyForcingCache.DefaultClimateWidth, ClimateHeight = FlatSkyForcingCache.DefaultClimateHeight;
        WorldData world;
        Texture2D climate, hpHigh, wind, windBack, climateWind, bakeClimateWind, glebaForcing, glebaAux, glebaUpperWind, glebaUpperWindBack;
        Texture3D hpNoise, hpDetail;
        Material bake, hpColumn;
        readonly FlatSkyForcingScheduler forcingScheduler = new FlatSkyForcingScheduler(ClimateWidth, ClimateHeight);
        readonly float[] hiddenWindRgba = new float[ClimateWidth * ClimateHeight * 4];
        readonly Color[] windPixels = new Color[ClimateWidth * ClimateHeight], seasonalWindPixels = new Color[ClimateWidth * ClimateHeight];
        readonly Vector2[] longitudeBasis = new Vector2[ClimateWidth], latitudeBasis = new Vector2[ClimateHeight];
        float[] upperWindFallback;
        double stagingWindDay;
        int stagingWindGeneration;
        int bakeWindGeneration = -1;
        bool stagingWind, pendingForcingBake;
        bool publishedUpperWindReady, upperWindBackReady, upperWindStagingPending, stagingUpperWind;
        float debt, windBlend, stagingMonthBlend, publishedMonthBlend;
        bool rendered, failed;
        double stagedClock, stagingCalendarDay = double.NaN, stagingWeatherTime;
        Vector4 pendingNorth, pendingSouth, pendingPhase, visibleNorth, visibleSouth, visiblePhase;
        Vector4 hiddenSurfaceNorth, hiddenSurfaceSouth;
        FlatRegionalCloudField regionalClimate;
        FlatCycloneWeather rewindCycloneCache;
        int rewindCycloneRevision = -1;
        long rewindCycloneTargetStep = long.MinValue;
        long? stagingClimateStep;
        ulong stagingRegionalGeneration;
        int stagingRevision;
        FlatMoistureState stagingMoisture;
        public long? RegionalClimateStep => Ready && regionalClimate != null ? regionalClimate.GetPublishedTick(world) : null;
        public double PublishedCalendarDay { get; private set; } = double.NaN;
        public bool RegionalPrecipitationReady => Ready && regionalClimate != null && regionalClimate.HasPublishedFor(world);
        public Texture2D RegionalPrecipitationTexture =>
            Ready && regionalClimate != null && regionalClimate.TryGetPublishedPrecipitation(world, out var tex, out _) ? tex : null;
        public Vector4 RegionalPrecipitationPoles =>
            Ready && regionalClimate != null && regionalClimate.TryGetPublishedPrecipitation(world, out _, out var poles) ? poles : Vector4.zero;
        public bool TrySampleRegionalPrecipitation(double u, double v, out RegionalPrecipitationDiagnostic diagnostic)
        {
            if (Ready && regionalClimate != null && regionalClimate.TrySamplePublishedPrecipitation(world, u, v, out diagnostic))
                return true;
            diagnostic = default;
            return false;
        }
        public bool TrySampleRegionalPrecipitationForTick(
            WorldData expectedWorld, long expectedTick, double u, double v,
            out RegionalPrecipitationDiagnostic diagnostic)
        {
            if (expectedWorld != null && ReferenceEquals(world, expectedWorld) && regionalClimate != null &&
                regionalClimate.TrySamplePrecipitationForTick(expectedWorld, expectedTick, u, v, out diagnostic))
                return true;
            diagnostic = default;
            return false;
        }
#if UNITY_EDITOR
        // A locked weather phase isolates climate inputs in the editor's paired captures.
        internal double? CaptureWeatherTimeOverride { get; set; }
#endif
        bool weatherWasHidden;
        readonly Vector4[] flashes = new Vector4[4];
        FlatLightningVisuals lightning;
        public Texture2D DynamicWind { get { return wind; } }
        public Texture2D UpperWind { get { return glebaUpperWind; } }
        public bool UpperWindReady { get { return publishedUpperWindReady && glebaUpperWind; } }
        public float SeasonalBlend { get { return publishedMonthBlend; } }
        public bool DynamicReady { get { return Ready; } }
        public double RenderClock { get { return stagedClock; } }
        public Vector4[] LightningFlashes { get { return flashes; } }
        public Vector4 PublishedCycloneNorth { get { return weatherWasHidden ? hiddenSurfaceNorth : visibleNorth; } }
        public Vector4 PublishedCycloneSouth { get { return weatherWasHidden ? hiddenSurfaceSouth : visibleSouth; } }

        public void Initialize(WorldData data)
        {
            world = data;
            forcingScheduler.Bind(world);
            pendingForcingBake = false;
            publishedUpperWindReady = false;
            upperWindBackReady = false;
            upperWindStagingPending = false;
            stagingUpperWind = false;
            regionalClimate?.Dispose();
            regionalClimate = null;
            stagingClimateStep = null;
            stagingRegionalGeneration = 0;
            stagingMoisture = null;
            rewindCycloneCache = null;
            rewindCycloneRevision = -1;
            rewindCycloneTargetStep = long.MinValue;
            PublishedCalendarDay = double.NaN;
            stagingCalendarDay = double.NaN;
            lightning = new FlatLightningVisuals(data);
            wind = WeatherTexture("Visual cloud drift");
            windBack = WeatherTexture("Cloud drift staging");
            climateWind = WeatherTexture("Seasonal prevailing winds");
            bakeClimateWind = WeatherTexture("Seasonal winds for staged weather");
            bakeWindGeneration = -1;
            for (int x = 0; x < ClimateWidth; x++)
            {
                float lon = ((x + .5f) / ClimateWidth - .5f) * 2 * Mathf.PI;
                longitudeBasis[x] = new Vector2(Mathf.Sin(lon), Mathf.Cos(lon));
            }
            for (int y = 0; y < ClimateHeight; y++)
            {
                float lat = ((y + .5f) / ClimateHeight - .5f) * Mathf.PI;
                latitudeBasis[y] = new Vector2(Mathf.Sin(lat), Mathf.Cos(lat));
            }
            var season = new FlatMonthlyForcing(world.Day);
            windBlend = season.SegmentBlend;
            stagingMonthBlend = windBlend;
            publishedMonthBlend = windBlend;
            UploadWindSync(season);
            Shader shader = Resources.Load<Shader>("ORBIS/FlatWorld/FlatSkyBake");
            Shader columnShader = Resources.Load<Shader>("ORBIS/FlatWorld/HPCloudColumn");
            if (!shader || !shader.isSupported || !columnShader || !columnShader.isSupported)
            {
                failed = true;
                Status = "云层缓存 Shader 不支持：云层已降级关闭。";
                Debug.LogWarning(Status);
                return;
            }
            bake = new Material(shader) { name = "Perf3.2 shared climate cloud cache" };
            hpColumn = new Material(columnShader) { name = "HP radial cloud cache" };
            hpNoise = OrbisCloudNoise.Create();
            hpDetail = OrbisCloudNoise.CreateDetail();
            hpHigh = OrbisCloudNoise.CreateHighDetail();
            hpColumn.SetTexture("_CloudNoise", hpNoise);
            hpColumn.SetTexture("_CloudDetailNoise", hpDetail);
            hpColumn.SetTexture("_HPHighDetail", hpHigh);
            hpColumn.SetTexture("_ScrollHeightTex", Texture2D.blackTexture);
            hpColumn.SetFloat("_ScrollHeightScale", 0);
            hpColumn.SetVector("_ScrollSourceSize", new Vector4(512, 256, 0, 0));
            hpColumn.SetFloat("_CloudHeightScale", OrbisWeatherField.HeightScale);
            hpColumn.SetFloat("_Density", 1);
            hpColumn.SetFloat("_Cover", 1);
            climate = new Texture2D(ClimateWidth, ClimateHeight, TextureFormat.RGBA32, false, true)
                { name = "Monthly visual weather", filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            glebaForcing = new Texture2D(ClimateWidth, ClimateHeight, TextureFormat.RGBA32, false, true)
                { name = "Gleba synoptic cloud forcing", filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            glebaAux = new Texture2D(ClimateWidth, ClimateHeight, TextureFormat.RGBA32, false, true)
                { name = "Gleba stratocumulus and orographic cloud aux", filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            glebaUpperWind = WeatherTexture("Gleba upper-level Rossby and anvil wind");
            glebaUpperWindBack = WeatherTexture("Gleba upper-level Rossby and anvil wind staging");
            bake.SetTexture("_ClimateTex", climate);
            bake.SetTexture("_ClimateWindTex", climateWind);
            bake.SetTexture("_CloudSynopticTex", glebaForcing);
            bake.SetTexture("_CloudSynopticAuxTex", glebaAux);
            bake.SetTexture("_UpperWindTex", glebaUpperWind);
            bake.SetFloat("_GlebaCloudEnable", 1f);
            bake.SetTexture("_RegionalCloudResponse", Texture2D.blackTexture);
            bake.SetFloat("_RegionalEvapReady", 0f);
            bake.SetVector("_RegionalCloudPoles", Vector4.zero);
            bake.SetTexture("_RegionalPrecipDiagTex", Texture2D.blackTexture);
            bake.SetVector("_RegionalPrecipPoles", Vector4.zero);
            bake.SetFloat("_RegionalPrecipReady", 0f);
            hpColumn.SetTexture("_ScrollCloudWindTex", wind);
            hpColumn.SetTexture("_ScrollUpperWindTex", Texture2D.blackTexture);
            hpColumn.SetFloat("_ScrollUpperWindReady", 0f);
            hpColumn.SetFloat("_ScrollMonthBlend", publishedMonthBlend);
            hpColumn.SetTexture("_ClimateTex", climate);
            hpColumn.SetTexture("_RegionalPrecipDiagTex", Texture2D.blackTexture);
            hpColumn.SetVector("_RegionalPrecipPoles", Vector4.zero);
            hpColumn.SetFloat("_RegionalPrecipReady", 0f);
            try
            {
                Resize(512);
                forcingScheduler.Prefetch(world, world.Day);
            }
            catch (Exception ex) { failed = true; Status = "云缓存不可用，地表继续运行：" + ex.Message; Debug.LogException(ex); }
        }

        static Texture2D WeatherTexture(string label)
        {
            return new Texture2D(ClimateWidth, ClimateHeight, TextureFormat.RGBAHalf, false, true)
                { name = label, filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
        }

        static void SealPole(Color[] values, int w, int h)
        {
            for (int side = 0; side < 2; side++)
            {
                int start = side == 0 ? 0 : (h - 1) * w;
                Color mean = Color.clear;
                for (int x = 0; x < w; x++) mean += values[start + x];
                mean /= w;
                for (int x = 0; x < w; x++) values[start + x] = mean;
            }
        }

        void Resize(int width)
        {
            width = width >= 1024 ? 1024 : 512;
            if (Texture && CacheWidth == width) return;
            ReleaseCache(Texture);
            ReleaseCache(ColumnTexture);
            ReleaseCache(weatherBack);
            ReleaseCache(weatherStrip);
            ReleaseCache(columnBack);
            ReleaseCache(columnStrip);
            pendingStrip = -1;
            stagingUpperWind = false;
            CacheWidth = width;
            int height = width / 2;
            // The cheap weather pass resolves thin feeder bands at twice the
            // linear resolution of the ray-integrated shadow/precipitation map.
            Texture = new RenderTexture(width * 2, height * 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { name = "Low and high cloud cover", filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false };
            if (!Texture.Create()) throw new InvalidOperationException("Cannot allocate 2D cloud render target.");
            var columnDescriptor = Texture.descriptor;
            columnDescriptor.width = width;
            columnDescriptor.height = height;
            // Keep nearby cloud coverage for local light shafts alongside the exact radial column.
            columnDescriptor.useMipMap = true;
            columnDescriptor.autoGenerateMips = false;
            columnDescriptor.mipCount = 5;
            ColumnTexture = new RenderTexture(columnDescriptor)
                { name = "HP integrated low/high map clouds", filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            if (!ColumnTexture.Create()) throw new InvalidOperationException("Cannot allocate HP cloud column cache.");
            weatherBack = NewCache(Texture.descriptor, "Weather staging");
            var weatherStripDescriptor = Texture.descriptor;
            weatherStripDescriptor.height = Texture.height / ColumnStrips + WeatherGuardRows;
            weatherStrip = NewCache(weatherStripDescriptor, "Weather update strip");
            columnBack = NewCache(ColumnTexture.descriptor, "Cloud column staging");
            var strip = ColumnTexture.descriptor;
            strip.height = height / ColumnStrips;
            strip.useMipMap = false;
            strip.mipCount = 1;
            columnStrip = NewCache(strip, "Cloud column update strip");
            bake.SetTexture("_ClimateTex", climate);
            rendered = false;
            pendingForcingBake = forcingScheduler.HasPublished;
            debt = 1;
            regionalClimate?.ResetPublishedOnResize(bake, hpColumn);
            stagingClimateStep = null;
            stagingRegionalGeneration = 0;
            stagingMoisture = null;
            PublishedCalendarDay = double.NaN;
            stagingCalendarDay = double.NaN;
        }

        static RenderTexture NewCache(RenderTextureDescriptor descriptor, string label)
        {
            var result = new RenderTexture(descriptor)
                { name = label, filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            if (!result.Create())
            {
                Destroy(result);
                throw new InvalidOperationException("Cannot allocate " + label);
            }
            return result;
        }

        void ReleaseCache(RenderTexture target)
        {
            if (!target) return;
            if (RenderTexture.active == target) RenderTexture.active = null;
            target.Release();
            Destroy(target);
        }

        static void RenderCache(RenderTexture target, Material material)
        {
            RenderTexture previous = RenderTexture.active;
            bool previousSRGB = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = false;
                Graphics.Blit(Texture2D.blackTexture, target, material, 0);
            }
            finally { RenderTexture.active = previous; GL.sRGBWrite = previousSRGB; }
        }

        void RenderWeatherStrip()
        {
            int firstRow = pendingStrip * (weatherBack.height / ColumnStrips);
            int rows = Math.Min(weatherStrip.height, weatherBack.height - firstRow);
            bake.SetVector(weatherRowsId, new Vector4(firstRow, weatherStrip.height, 1f / weatherBack.height, 0f));
            try
            {
                RenderCache(weatherStrip, bake);
            }
            finally { bake.SetVector(weatherRowsId, Vector4.zero); }
            Graphics.CopyTexture(weatherStrip, 0, 0, 0, 0, weatherBack.width, rows, weatherBack, 0, 0, 0, firstRow);
        }

        void RenderColumnStrip()
        {
            RenderWeatherStrip();
            hpColumn.SetVector("_ColumnUVTransform", new Vector4(0, pendingStrip / (float)ColumnStrips, 1, 1f / ColumnStrips));
            RenderCache(columnStrip, hpColumn);
            Graphics.CopyTexture(columnStrip, 0, 0, 0, 0, columnStrip.width, columnStrip.height, columnBack, 0, 0, 0, pendingStrip * columnStrip.height);
            if (++pendingStrip < ColumnStrips) return;
            columnBack.GenerateMips();
            // Publish only a complete weather/optical-column pair. No visible stripes.
            var old = Texture;
            Texture = weatherBack;
            weatherBack = old;
            old = ColumnTexture;
            ColumnTexture = columnBack;
            columnBack = old;
            if (stagingWind)
            {
                var oldWind = wind;
                wind = windBack;
                windBack = oldWind;
                forcingScheduler.MarkCloudWindPublished(stagingWindDay, stagingRevision, stagingWindGeneration);
            }
            if (stagingUpperWind)
            {
                var oldUpper = glebaUpperWind;
                glebaUpperWind = glebaUpperWindBack;
                glebaUpperWindBack = oldUpper;
                bool oldUpperReady = publishedUpperWindReady;
                publishedUpperWindReady = upperWindBackReady;
                upperWindBackReady = oldUpperReady;
                upperWindStagingPending = false;
                stagingUpperWind = false;
                bake.SetTexture("_UpperWindTex", glebaUpperWind);
            }
            publishedMonthBlend = stagingMonthBlend;
            stagedClock = stagingWeatherTime;
            PublishedCalendarDay = stagingCalendarDay;
            visibleNorth = pendingNorth;
            visibleSouth = pendingSouth;
            visiblePhase = pendingPhase;
            Shader.SetGlobalVector("_OrbisCycloneNorth", visibleNorth);
            Shader.SetGlobalVector("_OrbisCycloneSouth", visibleSouth);
            Shader.SetGlobalVector("_OrbisCyclonePhase", visiblePhase);
            regionalClimate?.CommitStagedStrip();
            pendingStrip = -1;
            rendered = true;
            Status = "云层 " + Texture.width + "×" + Texture.height + " · 云影和雨雪 " + CacheWidth + "×" + (CacheWidth / 2) +
                (RegionalClimateStep.HasValue ? " · 区域气候统计" : " · 月气候");
        }

        void AbortPendingStrip()
        {
            pendingStrip = -1;
            stagingUpperWind = false;
            if (bake) bake.SetTexture("_UpperWindTex", glebaUpperWind ? glebaUpperWind : Texture2D.blackTexture);
            regionalClimate?.AbortStagedStrip(world, bake, hpColumn);
        }

        void ApplySeasonalWindPixels(float[] windRgba)
        {
            for (int i = 0, p4 = 0; i < seasonalWindPixels.Length; i++, p4 += 4)
                seasonalWindPixels[i] = new Color(windRgba[p4], windRgba[p4 + 1], windRgba[p4 + 2], windRgba[p4 + 3]);
            climateWind.SetPixels(seasonalWindPixels);
            climateWind.Apply(false, false);
        }

        void UploadWindSync(FlatMonthlyForcing season)
        {
            FlatSkyForcingCache.PackSeasonalWindRgba(world, season, ClimateWidth, ClimateHeight, hiddenWindRgba);
            ApplySeasonalWindPixels(hiddenWindRgba);
            forcingScheduler.MarkInitialWindUploaded(world, season);
        }

        /// <summary>
        /// Uploads already-computed background forcing buffers on the Unity main thread with zero
        /// heavy climate computation and zero per-refresh array allocations.
        /// </summary>
        void UploadForcingPayload(FlatSkyForcingPayload payload)
        {
            if (payload.HasSeasonalWind)
                ApplySeasonalWindPixels(payload.SeasonalWindRgba);

            if (payload.HasClimateSegment)
            {
                var cs = payload.ClimatePoleSouth;
                var cn = payload.ClimatePoleNorth;
                bake.SetVector("_ClimatePoleSouth", new Vector4(cs[0], cs[1], cs[2], cs[3]));
                bake.SetVector("_ClimatePoleNorth", new Vector4(cn[0], cn[1], cn[2], cn[3]));
                bake.SetFloat("_ClimateRows", payload.Height);
                climate.LoadRawTextureData(payload.MonthlyClimateRgba);
                climate.Apply(false, false);

                if (glebaUpperWindBack.format == TextureFormat.RGBAHalf)
                    glebaUpperWindBack.SetPixelData(payload.UpperWindHalf, 0);
                else
                {
                    if (upperWindFallback == null || upperWindFallback.Length != payload.UpperWindHalf.Length)
                        upperWindFallback = new float[payload.UpperWindHalf.Length];
                    for (int k = 0; k < upperWindFallback.Length; k++)
                        upperWindFallback[k] = Mathf.HalfToFloat(payload.UpperWindHalf[k]);
                    glebaUpperWindBack.SetPixelData(upperWindFallback, 0);
                }
                glebaUpperWindBack.Apply(false, false);
                upperWindBackReady = true;
                upperWindStagingPending = true;
            }

            if (payload.HasSynopticForcing)
            {
                glebaForcing.LoadRawTextureData(payload.ForcingRgba);
                glebaForcing.Apply(false, false);
                glebaAux.LoadRawTextureData(payload.AuxRgba);
                glebaAux.Apply(false, false);
                var fs = payload.ForcingPoleSouth;
                var fn = payload.ForcingPoleNorth;
                bake.SetVector("_GlebaForcingPoleSouth", new Vector4(fs[0], fs[1], fs[2], fs[3]));
                bake.SetVector("_GlebaForcingPoleNorth", new Vector4(fn[0], fn[1], fn[2], fn[3]));
                bake.SetVector("_GlebaCirculationParams", new Vector4(payload.HadleyRad, payload.PolarRad, payload.RossbyWaveK, payload.RegimeCode));
                bake.SetFloat("_GlebaCloudEnable", 1f);
            }
        }

        void StageCloudWind(double effectiveDay, bool forceStage)
        {
            var cache = forcingScheduler.Cache;
            stagingWindDay = effectiveDay;
            stagingWindGeneration = cache.WindUploadGeneration;
            stagingWind = forceStage ||
                double.IsNaN(cache.VisibleWindDay) ||
                Math.Abs(stagingWindDay - cache.VisibleWindDay) > 1e-7 ||
                stagingRevision != cache.VisibleWindRevision ||
                stagingWindGeneration != cache.VisibleWindGeneration;
            if (stagingWind)
            {
                float blend = Mathf.Clamp01(windBlend);
                for (int y = 0; y < ClimateHeight; y++)
                {
                    var lat = latitudeBasis[y];
                    int first = y * ClimateWidth;
                    for (int x = 0; x < ClimateWidth; x++)
                    {
                        int i = first + x;
                        ref readonly var ends = ref seasonalWindPixels[i];
                        ref readonly var lon = ref longitudeBasis[x];
                        float east = ends.r + (ends.b - ends.r) * blend;
                        float north = ends.g + (ends.a - ends.g) * blend;
                        var velocity = new Vector3(east * lon.y - north * lat.x * lon.x,
                            north * lat.y, -east * lon.x - north * lat.x * lon.y) * .014f;
                        if (velocity.sqrMagnitude > .025f * .025f)
                            velocity = Vector3.ClampMagnitude(velocity, .025f);
                        windPixels[i] = new Color(velocity.x, velocity.y, velocity.z, 0);
                    }
                }
                SealPole(windPixels, ClimateWidth, ClimateHeight);
                windBack.SetPixels(windPixels);
                windBack.Apply(false, false);
            }
            hpColumn.SetTexture("_ScrollCloudWindTex", stagingWind ? windBack : wind);
        }

        static Vector4 StormVector(FlatCycloneTrack track)
        {
            if (!track.Tracked || track.Strength <= 0) return Vector4.zero;
            var p = FlatWeatherSimulation.Direction(track.U, track.V);
            return new Vector4((float)p.X, (float)p.Y, (float)p.Z, (float)track.Strength);
        }

        void SampleCyclones(double calendarDay, out Vector4 northVec, out Vector4 southVec, out Vector4 phaseVec)
        {
            long targetStep = FlatCycloneWeather.StepAt(calendarDay);
            var state = FlatCycloneWeather.ForwardStateAtTick(world, targetStep);
            if (state != null)
            {
                if (targetStep < state.StepIndex)
                {
                    if (rewindCycloneCache == null || rewindCycloneRevision != world.TerrainRevision ||
                        targetStep < rewindCycloneTargetStep || targetStep > rewindCycloneCache.StepIndex)
                    {
                        rewindCycloneCache = FlatCycloneWeather.SpinUpAt(world, calendarDay);
                        rewindCycloneRevision = world.TerrainRevision;
                        rewindCycloneTargetStep = targetStep;
                    }
                    state = rewindCycloneCache;
                }
            }
            var north = state == null ? default : state.Sample(true, calendarDay);
            var south = state == null ? default : state.Sample(false, calendarDay);
            northVec = StormVector(north);
            southVec = StormVector(south);
            phaseVec = new Vector4((float)(north.Phase % (2 * Math.PI)), (float)(south.Phase % (2 * Math.PI)), 0, 0);
        }

        void StageCyclones(Vector4 northVec, Vector4 southVec, Vector4 phaseVec)
        {
            pendingNorth = northVec;
            pendingSouth = southVec;
            pendingPhase = phaseVec;
            bake.SetVector("_CycloneNorth", pendingNorth);
            bake.SetVector("_CycloneSouth", pendingSouth);
            bake.SetVector("_CyclonePhase", pendingPhase);
            hpColumn.SetVector("_OrbisCycloneNorth", pendingNorth);
            hpColumn.SetVector("_OrbisCycloneSouth", pendingSouth);
            hpColumn.SetVector("_OrbisCyclonePhase", pendingPhase);
        }

        public void Tick(float delta, bool needed, bool animate, bool autoSun, int width, double calendarDay, Vector2 focus = default, bool local = false)
        {
            lightning.Tick(delta, needed && animate && !failed, focus.x, focus.y, local);
            for (int i = 0; i < flashes.Length; i++)
            {
                var flash = lightning.Flashes[i];
                flashes[i] = new Vector4(flash.X, flash.Y, flash.Z, flash.Strength);
            }
            if (animate) Clock += Math.Max(0, delta);
            double effectiveDay = FlatSkyCalendar.ResolveDay(calendarDay, world.Day);
            double weatherTime = FlatSkyCalendar.ToWeatherTime(effectiveDay);
#if UNITY_EDITOR
            weatherTime = CaptureWeatherTimeOverride ?? weatherTime;
#endif
            // Vegetation uses the current seasonal endpoints even while the
            // previous complete cloud/drift snapshot is still on screen.
            var season = new FlatMonthlyForcing(effectiveDay);
            if (forcingScheduler.Cache.Evaluate(world, effectiveDay, cloudsNeeded: false).UploadWind)
                UploadWindSync(season);
            windBlend = season.SegmentBlend;
            if (!needed)
            {
                forcingScheduler.Poll(world, effectiveDay, cloudsNeeded: false, allowCommit: false, out _, out _);
                if (!weatherWasHidden || animate)
                    SampleCyclones(effectiveDay, out hiddenSurfaceNorth, out hiddenSurfaceSouth, out _);
                weatherWasHidden = true;
                Status = "云缓存休眠；晨昏/大气开关独立。";
                return;
            }
            if (failed) return;
            try
            {
                Resize(width);
                // A sleeping cache may contain half of an old storm. Resume at today's track.
                bool resumed = weatherWasHidden;
                if (resumed)
                {
                    AbortPendingStrip();
                    weatherWasHidden = false;
                    forcingScheduler.NotifyCloudsResumed();
                }
                if (pendingStrip >= 0 && (stagingRevision != world.TerrainRevision ||
                    !ReferenceEquals(stagingMoisture, world.Moisture) ||
                    double.IsNaN(stagingCalendarDay) ||
                    effectiveDay < stagingCalendarDay - 1e-7 ||
                    (effectiveDay - stagingCalendarDay) > 0.5 ||
                    (!animate && Math.Abs(effectiveDay - stagingCalendarDay) > 1e-7) ||
                    forcingScheduler.ShouldAbortPendingStrip(world, effectiveDay)))
                {
                    AbortPendingStrip();
                }
                if (pendingStrip >= 0)
                {
                    // Keep advancing/coalescing background forcing without overwriting _ClimateTex mid-strip.
                    forcingScheduler.Poll(world, effectiveDay, cloudsNeeded: true, allowCommit: false, out _, out _);
                    RenderColumnStrip();
                    return;
                }

                if (forcingScheduler.Poll(world, effectiveDay, cloudsNeeded: true, allowCommit: true, out var readyPayload, out _))
                {
                    UploadForcingPayload(readyPayload);
                    pendingForcingBake = true;
                }

                if (regionalClimate == null) regionalClimate = new FlatRegionalCloudField(world);
                double regionalDay = effectiveDay;
                bool fieldReady = regionalClimate.Prepare(regionalDay, out bool changed);

                // Never publish an incomplete or segment-mismatched cloud bake while the matching
                // background climate/forcing bundle is still building; keep the last complete pair on screen.
                if (!forcingScheduler.IsSegmentCurrent(world, effectiveDay))
                {
                    if (!rendered) Status = "云层气候强迫后台构建中…";
                    return;
                }

                // Hold when paused, rewound, or terrain-invalidated until the matching regional step finishes,
                // while allowing continuous intra-day cloud advection across forward 6-hour steps.
                if (!fieldReady && rendered && (!animate || !regionalClimate.HasValidLatestFor(world, regionalDay))) return;

                SampleCyclones(effectiveDay, out var nextNorth, out var nextSouth, out var nextPhase);
                bool cycloneChanged = nextNorth != visibleNorth || nextSouth != visibleSouth || nextPhase != visiblePhase;
                var cache = forcingScheduler.Cache;
                bool windNeedsStage = double.IsNaN(cache.VisibleWindDay) ||
                    Math.Abs(effectiveDay - cache.VisibleWindDay) > 1e-7 ||
                    world.TerrainRevision != cache.VisibleWindRevision ||
                    cache.WindUploadGeneration != cache.VisibleWindGeneration;
                bool forcingChanged = pendingForcingBake || upperWindStagingPending ||
                    world.TerrainRevision != cache.VisibleWindRevision ||
                    cache.WindUploadGeneration != cache.VisibleWindGeneration;
                bool regionalChanged = changed ||
                    (regionalClimate.HasValidLatestFor(world, regionalDay) &&
                     regionalClimate.GetPublishedGeneration(world) != regionalClimate.LatestUploadedGeneration);
                double minBakeDays = animate ? FlatSkyCalendar.MinBakeStepDays : 1e-7;
                bool calendarMoved = double.IsNaN(PublishedCalendarDay) ||
                    Math.Abs(effectiveDay - PublishedCalendarDay) >= minBakeDays;
#if UNITY_EDITOR
                calendarMoved |= CaptureWeatherTimeOverride.HasValue && Math.Abs(weatherTime - RenderClock) > 1e-7;
#endif
                if (!animate)
                {
                    if (rendered && !calendarMoved && !forcingChanged && !resumed && !regionalChanged && !cycloneChanged)
                    {
                        Status = RegionalClimateStep.HasValue ? "云缓存暂停 · 区域气候统计" : "云缓存暂停 · 月气候";
                        return;
                    }
                }
                else
                {
                    debt += Mathf.Max(0, delta);
                    if (rendered && !calendarMoved && debt < .5f && !forcingChanged && !resumed && !regionalChanged && !cycloneChanged)
                        return;
                }
                debt = 0;
                pendingForcingBake = false;
                regionalClimate.StageAndBind(world, regionalDay, bake, hpColumn, out stagingClimateStep, out stagingRegionalGeneration);
                stagingRevision = world.TerrainRevision;
                stagingMoisture = world.Moisture;
                stagingCalendarDay = effectiveDay;
                stagingWeatherTime = weatherTime;
                stagingUpperWind = upperWindStagingPending;
                stagingMonthBlend = season.SegmentBlend;
                Texture2D activeUpperWind = stagingUpperWind ? glebaUpperWindBack : glebaUpperWind;
                bool activeUpperWindReady = stagingUpperWind ? upperWindBackReady : publishedUpperWindReady;
                StageCloudWind(effectiveDay, windNeedsStage);
                StageCyclones(nextNorth, nextSouth, nextPhase);
                bake.SetTexture("_UpperWindTex", activeUpperWind ? activeUpperWind : Texture2D.blackTexture);
                bake.SetFloat("_VisualTime", (float)stagingWeatherTime);
                bake.SetFloat("_MonthBlend", stagingMonthBlend);
                hpColumn.SetFloat("_MonthBlend", stagingMonthBlend);
                hpColumn.SetTexture("_ScrollUpperWindTex", activeUpperWind ? activeUpperWind : Texture2D.blackTexture);
                hpColumn.SetFloat("_ScrollUpperWindReady", activeUpperWindReady && activeUpperWind ? 1f : 0f);
                hpColumn.SetFloat("_ScrollMonthBlend", stagingMonthBlend);
                // Vegetation can refresh climateWind during an in-flight bake.
                // All four weather strips must sample the endpoints from this tick.
                if (bakeWindGeneration != stagingWindGeneration)
                {
                    Graphics.CopyTexture(climateWind, bakeClimateWind);
                    bakeWindGeneration = stagingWindGeneration;
                }
                bake.SetTexture("_ClimateWindTex", bakeClimateWind);
                hpColumn.SetTexture("_ScrollWeatherTex", weatherBack);
                hpColumn.SetFloat("_ScrollWeatherTime", (float)stagingWeatherTime);
                pendingStrip = 0;
                RenderColumnStrip();
            }
            catch (Exception ex) { failed = true; rendered = false; Status = "云缓存已安全关闭：" + ex.Message; Debug.LogException(ex); }
        }

        public Vector3 Sun(float manualAngle, double calendarDay = double.NaN, bool automatic = false)
        {
            double day = double.IsNaN(calendarDay) ? world.Day : calendarDay;
            float season = (float)((day % 360 - 80) * Math.PI * 2 / 360);
            float declination = Mathf.Asin(Mathf.Sin(23.44f * Mathf.Deg2Rad) * Mathf.Sin(season));
            // Gameplay advances days in large increments; never use that directly as
            // solar rotation. Otherwise six days/second would cause a flashing map.
            float angle = automatic ? (float)FlatSolarClock.SolarLongitude(day, manualAngle) : manualAngle * Mathf.Deg2Rad;
            return new Vector3(-Mathf.Sin(angle) * Mathf.Cos(declination), Mathf.Sin(declination), Mathf.Cos(angle) * Mathf.Cos(declination));
        }

        public void Bind(Material target, Vector3 sun, bool clouds, bool shadows, bool atmosphere, bool dayNight, bool rain, bool lightning, bool nightLights, float opacity)
        {
            if (!target) return;
            target.SetTexture("_SkyTex", Ready ? (UnityEngine.Texture)ColumnTexture : Texture2D.blackTexture);
            target.SetFloat("_SkyReady", Ready ? 1 : 0);
            target.SetVector("_FlatSun", sun);
            target.SetFloat("_SkyClock", (float)Clock);
            target.SetFloat("_FlatClouds", clouds ? 1 : 0);
            target.SetTexture("_VegetationWindTex", climateWind ? climateWind : Texture2D.blackTexture);
            target.SetFloat("_VegetationWindReady", climateWind ? 1 : 0);
            target.SetFloat("_VegetationWindBlend", windBlend);
            target.SetVector("_CycloneNorth", PublishedCycloneNorth);
            target.SetVector("_CycloneSouth", PublishedCycloneSouth);
            Texture2D pubPrecipTex = null;
            Vector4 pubPrecipPoles = Vector4.zero;
            bool precipValid = Ready && regionalClimate != null &&
                regionalClimate.TryGetPublishedPrecipitation(world, out pubPrecipTex, out pubPrecipPoles) && pubPrecipTex;
            target.SetTexture("_RegionalPrecipDiagTex", precipValid ? pubPrecipTex : Texture2D.blackTexture);
            target.SetVector("_RegionalPrecipPoles", precipValid ? pubPrecipPoles : Vector4.zero);
            target.SetFloat("_RegionalPrecipReady", precipValid ? 1f : 0f);
            target.SetFloat("_FlatCloudShadows", shadows ? 1 : 0);
            target.SetFloat("_FlatAtmosphere", atmosphere ? 1 : 0);
            target.SetFloat("_FlatDayNight", dayNight ? 1 : 0);
            target.SetFloat("_FlatRain", rain ? 1 : 0);
            target.SetFloat("_FlatLightning", lightning ? 1 : 0);
            target.SetFloat("_FlatNightLights", nightLights ? 1 : 0);
            target.SetFloat("_CloudOpacity", Mathf.Clamp01(opacity));
            target.SetVectorArray("_OrbisLightning", flashes);
        }

        void OnDestroy()
        {
            forcingScheduler.Dispose();
            Shader.SetGlobalVector("_OrbisCycloneNorth", Vector4.zero);
            Shader.SetGlobalVector("_OrbisCycloneSouth", Vector4.zero);
            Shader.SetGlobalVector("_OrbisCyclonePhase", Vector4.zero);
            regionalClimate?.Dispose();
            ReleaseCache(weatherBack);
            ReleaseCache(weatherStrip);
            ReleaseCache(columnBack);
            ReleaseCache(columnStrip);
            ReleaseCache(Texture);
            ReleaseCache(ColumnTexture);
            if (climate) Destroy(climate);
            if (glebaForcing) Destroy(glebaForcing);
            if (glebaAux) Destroy(glebaAux);
            if (glebaUpperWind) Destroy(glebaUpperWind);
            if (glebaUpperWindBack) Destroy(glebaUpperWindBack);
            if (wind) Destroy(wind);
            if (windBack) Destroy(windBack);
            if (climateWind) Destroy(climateWind);
            if (bakeClimateWind) Destroy(bakeClimateWind);
            if (bake) Destroy(bake);
            if (hpColumn) Destroy(hpColumn);
            if (hpNoise) Destroy(hpNoise);
            if (hpDetail) Destroy(hpDetail);
            if (hpHigh) Destroy(hpHigh);
        }
    }
}
