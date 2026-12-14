using System;
using System.Collections.Generic;
using Orbis.Planet;
using Unity.Collections;
using UnityEngine;
namespace Orbis.Flat
{
    public sealed class FlatMapRenderer : MonoBehaviour
    {
        public WorldData World { get; private set; }
        public Texture2D TerrainTexture { get; private set; }
        internal int PublishedTerrainRevision => unchecked(dataRevision * 397 ^ localDataRevision);
        public Texture2D DisplayTexture { get; private set; }
        public Texture2D OwnerTexture { get; private set; }
        public Texture2D InfoTexture { get; private set; }
        public TownOrbitalLights TownLights { get; private set; }
        public Texture2D HydroTexture { get; private set; }
        public Texture2D MixingTexture { get; private set; }
        public Texture2D GeometryTexture { get; private set; }
        public Texture2D VisualTexture { get; private set; }
        internal FlatFoldHeights FoldHeights { get; private set; }
        Vector4 poleBedDepth;
        public Texture2D EcologyTexture { get; private set; }
        public Texture2D VegetationTexture { get; private set; }
        Texture2D lakeIceTexture;
        const int GlebaFlowWidth=256,GlebaFlowHeight=128;
        Texture2D glebaWindFlowTex,glebaCurrentFlowTex,glebaBandsTex;
        ushort[] glebaFlowBuffer,glebaBandsBuffer;
        int uploadedGlebaFlowMonth=-1,uploadedGlebaFlowRevision=-1,uploadedGlebaFlowMode=-1;
        double uploadedGlebaBandsDay=double.NaN;
        float circulationClock;
        public Texture2D RiverSeasonTexture { get; private set; }
        FlatRiverStageField riverSeasons;
        public FlatSkyRenderer Sky { get; private set; }
        public FlatLocalWater LocalWater { get; private set; }
        public Material Material { get; private set; }
        public MapLayer Layer { get; private set; }
        public MapLayer VisibleLayer { get; private set; }
        public int ClimateYearOffset { get; private set; }
        internal int LocalFocusTile { get; private set; } = -1;
        internal PlanetLocation? SelectedLocation { get; private set; }
        internal RectInt LocalEditFootprint { get; private set; }
        Mesh mesh;MeshRenderer meshRenderer;int dataRevision=-1,localDataRevision=-1;
        FlatTerrainFacts vegetationSource;
        bool vegetationMonthPair,riverPanelPair;
        int uploadedVegetationMonth=-1,uploadedRiverPanel=-1;
        FlatMapRenderJobs renderJobs;
        // FlatMapFragment suppresses a road's own symbol for code 5, while adjacent road and bridge tiles still connect to it.
        internal const byte ProjectedRoadCode = 5;
        readonly Dictionary<int,int> projectedRoadSpans = new Dictionary<int,int>();
        internal int RoadCoverageRevision { get; private set; }
        internal CityRoadCover StreetCover { get; private set; }
        internal bool HasProjectedRoad(int tile) => projectedRoadSpans.ContainsKey(tile);
        readonly HashSet<int> dirtyRoadSymbols = new HashSet<int>();
        FlatRiverAtlas riverAtlas;
        FlatEarthPolarRelief earthRelief;
        RenderTexture treeBanksCache;
        Material treeBankBakeMat;
        int bakedTreeBankRevision = int.MinValue;
        Texture bakedTreeBankRiverTex;
        bool bakedTreeBankRiverReady;
        public bool RiverAtlasReady {get{return riverAtlas!=null&&riverAtlas.Ready;}}
        public bool InitialSurfaceReady
        {
            get
            {
                return World!=null&&renderJobs!=null&&!renderJobs.Pending&&VisibleLayer==Layer&&
                    dataRevision==World.TerrainRevision&&localDataRevision==World.LocalTerrainRevision&&
                    (riverAtlas==null||riverAtlas.InitialFieldReady);
            }
        }
        public Texture2D RiverAtlasTexture {get{return riverAtlas==null?null:riverAtlas.Texture;}}
        public bool PreparationPending {get{return renderJobs!=null&&renderJobs.Pending||riverAtlas!=null&&riverAtlas.Pending;}}
        public int RejectedPreparationBatches {get{return renderJobs==null?0:renderJobs.RejectedBatches;}}
        public int LastPreparedTiles {get{return renderJobs==null?0:renderJobs.ScheduledTiles;}}
        public double LastSnapshotMilliseconds {get{return renderJobs==null?0:renderJobs.LastSnapshotMilliseconds;}}
        public double LastPreparationLatencyMilliseconds {get{return renderJobs==null?0:renderJobs.LastLatencyMilliseconds;}}
        public double LastUploadMilliseconds {get;private set;}
        sealed class ChunkBuffers
        {
            public readonly Color32[] Terrain,Display,Owners,Info,Ecology;
            public readonly Color[] Hydro,Mixing,Geometry,Visual;
            public ChunkBuffers(int count)
            {
                Terrain=new Color32[count];Display=new Color32[count];Owners=new Color32[count];Info=new Color32[count];
                Ecology=new Color32[count];
                Hydro=new Color[count];Mixing=new Color[count];Geometry=new Color[count];Visual=new Color[count];
            }
        }
        readonly Dictionary<int,ChunkBuffers> buffers=new Dictionary<int,ChunkBuffers>();
        ChunkBuffers GetBuffers(int count)
        {ChunkBuffers b;if(!buffers.TryGetValue(count,out b)){b=new ChunkBuffers(count);buffers.Add(count,b);}return b;}
        public int LastUploadedChunks { get; private set; }
        static Texture2D Make(int w,int h,string label,bool linear=false)
        {return new Texture2D(w,h,TextureFormat.RGBA32,false,linear){name=label,filterMode=FilterMode.Point,wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp,anisoLevel=0};}
        static Texture2D MakeData(int width,int height,string label,bool smooth)
        {
            TextureFormat format=SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf)?TextureFormat.RGBAHalf:TextureFormat.RGBAFloat;
            if(!SystemInfo.SupportsTextureFormat(format))throw new NotSupportedException("Water data requires RGBAHalf or RGBAFloat textures.");
            return new Texture2D(width,height,format,false,true){name=label,filterMode=smooth?FilterMode.Bilinear:FilterMode.Point,wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp,anisoLevel=0};
        }
        void BindWorld(WorldData world,int maximumTextureSize)
        {
            if (!ReferenceEquals(World,world)) StreetCover=new CityRoadCover(world.Width);
            World=world;
            // Keep large worlds' two interpolated months at full tile resolution.
            vegetationMonthPair=world.Width>2048||Math.Max((world.Width+2)*3,(world.Height+2)*4)>maximumTextureSize;
            riverPanelPair=world.Height*3>maximumTextureSize;
        }
        static void BindKoppenPalette()
        {
            // The simulation classifies all cells, including marine cells with
            // surveyed islands. Reuse the exact colours of the CPU climate map.
            var colours=new Vector4[FlatPalette.ClimateColors.Length+1];
            for(int i=0;i<FlatPalette.ClimateColors.Length;i++)
                colours[i]=(Color)FlatPalette.RGB(FlatPalette.ClimateColors[i]);
            colours[colours.Length-1]=(Color)FlatPalette.RGB(FlatPalette.ClimateOceanColor);
            Shader.SetGlobalVectorArray("_OrbisKoppenColours",colours);
        }
        public void Initialize(WorldData world)
        {
            if(world.Facts==null)FlatTerrainAnalysis.Build(world,System.Threading.CancellationToken.None,false);
            BindWorld(world,SystemInfo.maxTextureSize);
            if(world.Preset==TerrainPreset.Earth)BindKoppenPalette();
            TerrainTexture=Make(world.Width,world.Height,"Flat world terrain / water");DisplayTexture=Make(world.Width,world.Height,"Flat world active overlay");OwnerTexture=Make(world.Width,world.Height,"Authoritative nation colors");InfoTexture=Make(world.Width,world.Height,"Flat world semantic data",true);
            TerrainTexture.filterMode=DisplayTexture.filterMode=FilterMode.Bilinear;
            Shader shader=Resources.Load<Shader>("ORBIS/FlatWorld/FlatMap");if(!shader)throw new InvalidOperationException("Missing ORBIS/FlatWorld/FlatMap shader.");
            if(!shader.isSupported)throw new InvalidOperationException("FlatMap shader is unsupported or failed to compile. See the Unity shader Console report.");
            // The globe, local surface and river map share these display settings.
            Shader.SetGlobalFloat("_RiverWidthGain",FlatRiverCurves.DisplayWidthGain);
            Shader.SetGlobalFloat("_RiverMinPixels",2.4f);Shader.SetGlobalFloat("_RiverTint",.38f);
            // Gully-and-ridge detail on steep slopes in the close views (FlatErosionDetail.cginc;
            // its built-in scale: 12 tiles, 1200 m, from 50 m per tile). 0 turns it off.
            Shader.SetGlobalFloat("_ErosionDetail",1);
            Material=new Material(shader);Material.SetTexture("_MainTex",DisplayTexture);Material.SetTexture("_OwnerTex",OwnerTexture);Material.SetTexture("_InfoTex",InfoTexture);Material.SetVector("_MapSize",new Vector4(world.Width,world.Height,1f/world.Width,1f/world.Height));
            TownLights=new TownOrbitalLights(world);
            TownLights.Apply(Material);
            HydroTexture=MakeData(world.Width,world.Height,"Depth / downhill flow / river width",true);
            MixingTexture=MakeData(world.Width,world.Height,"River meander / sediment / freshwater / links",true);
            GeometryTexture=MakeData(world.Width,world.Height,"Metres / sediment material / soil wetness",true);
            VisualTexture=MakeData(world.Width,world.Height,"Continuous elevation / Euclidean shore / depth / canopy",true);
            earthRelief=FlatEarthPolarRelief.Create(world);
            EcologyTexture=Make(world.Width,world.Height,"Vegetation cover / biome and tree / wetness / seeded variation",true);
            Material.SetTexture("_EcologyTex",EcologyTexture);Material.SetFloat("_EcologyReady",1);
            Material.SetTexture("_VisualTex",VisualTexture);Material.SetFloat("_FieldReady",1);
            glebaWindFlowTex=MakeData(GlebaFlowWidth,GlebaFlowHeight,"Gleba two-month surface wind flow",true);
            glebaCurrentFlowTex=MakeData(GlebaFlowWidth,GlebaFlowHeight,"Gleba two-month ocean current flow",true);
            glebaBandsTex=MakeData(GlebaFlowWidth,4,"Gleba circulation front latitudes",true);
            glebaFlowBuffer=new ushort[GlebaFlowWidth*GlebaFlowHeight*4];
            glebaBandsBuffer=new ushort[GlebaFlowWidth*4*4];
            Material.SetTexture("_GlebaWindFlowTex",glebaWindFlowTex);
            Material.SetTexture("_GlebaCurrentFlowTex",glebaCurrentFlowTex);
            Material.SetTexture("_GlebaBandsTex",glebaBandsTex);
            RefreshVegetationSeasons();SetVegetationDay(world.Day);
            Material.SetFloat("_SmoothTerrain",1);Material.SetFloat("_Vegetation",1);Material.SetFloat("_Bathymetry",1);Material.SetFloat("_Relief",1);
            Material.SetTexture("_HydroA",HydroTexture);Material.SetTexture("_HydroB",MixingTexture);Material.SetTexture("_GeoTex",GeometryTexture);
            riverAtlas=new FlatRiverAtlas(Material);
            Material.SetTexture("_SWEState",Texture2D.grayTexture);Material.SetFloat("_SWEReady",0);
            Material.SetFloat("_ShowWater",1);Material.SetFloat("_ShowBanks",1);Material.SetFloat("_WaveAmount",1);
            Material.SetFloat("_ShowContours",1);Material.SetFloat("_ContourInterval",100);Material.SetFloat("_WaterView",1);Material.SetFloat("_Natural",1);
            Orbis.Planet.OrbisAssetVisuals.BindWater(Material);
            Sky=gameObject.AddComponent<FlatSkyRenderer>();Sky.Initialize(world);
            LocalWater=gameObject.AddComponent<FlatLocalWater>();LocalWater.Initialize(world,Material);
            mesh=new Mesh{name="2D authoritative rectangular map"};
            mesh.vertices=new[]{new Vector3(0,0,0),new Vector3(world.Width,0,0),new Vector3(0,world.Height,0),new Vector3(world.Width,world.Height,0)};
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;meshRenderer=gameObject.AddComponent<MeshRenderer>();meshRenderer.sharedMaterial=Material;meshRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;meshRenderer.receiveShadows=false;
            renderJobs=new FlatMapRenderJobs(world);Flush(true);renderJobs.CompleteInitialWarmup();Flush();Select(-1);
        }
        public void SetLayer(MapLayer layer)
        {
            if (Layer == layer) return;
            Layer = layer;
            if (FlatPalette.SurfaceLayer(VisibleLayer) == FlatPalette.SurfaceLayer(layer))
            {
                // The same physical texture is already on screen. Adding/removing names is immediate.
                VisibleLayer = layer;
                ConfigureLayer();
                return;
            }
            Flush(true);
        }
        public void CompleteLayerWarmup()
        {
            if(World==null||renderJobs==null)return;
            if(!renderJobs.Pending&&(VisibleLayer!=Layer||dataRevision!=World.TerrainRevision||localDataRevision!=World.LocalTerrainRevision))Flush(true);
            if(renderJobs.Pending){renderJobs.CompleteInitialWarmup();Flush();}
        }
        public void SetClimateYearOffset(int offset)
        {
            if(offset==ClimateYearOffset)return;
            ClimateYearOffset=offset;
            if(Layer==MapLayer.Temperature||Layer==MapLayer.Rain)Flush(true);
        }
        public void Select(int i) => Select(i, null);
        public void Select(int i, PlanetLocation? location)
        {
            SelectedLocation = i >= 0 ? location : null;
            var p = SelectedLocation.GetValueOrDefault();
            Material.SetVector("_SelectedPoint", SelectedLocation.HasValue ?
                new Vector4((float)PlanetCoordinateSystem.MapU(p), (float)PlanetCoordinateSystem.MapV(p), 1, 0) : Vector4.zero);
            Material.SetVector("_Selected",i<0?new Vector4(-100,-100,-100,-100):new Vector4(i%World.Width,i/World.Width,(i%World.Width)/4*4,(i/World.Width)/4*4));
            SetLocalTarget(i,default);
        }
        public void SetLocalTarget(int tile,RectInt footprint)
        {
            LocalFocusTile=tile;
            LocalEditFootprint=footprint;
        }
        public void Configure(bool grid,float pixelsPerTile,float flowClock=0f)
        {
            TownLights?.RefreshGround();
            circulationClock=flowClock;
            Material.SetFloat("_Grid",grid?1:0);Material.SetFloat("_PixelsPerTile",pixelsPerTile);
            SetVegetationDay(World.Day);
            ConfigureLayer();
        }
        static void UploadHalfData(Texture2D tex,ushort[] halfData)
        {
            if(tex.format==TextureFormat.RGBAHalf)tex.SetPixelData(halfData,0);
            else
            {
                var floats=new float[halfData.Length];
                for(int i=0;i<halfData.Length;i++)floats[i]=Mathf.HalfToFloat(halfData[i]);
                tex.SetPixelData(floats,0);
            }
            tex.Apply(false,false);
        }
        void UpdateClimateLayers(double day,int month,float monthBlend,Material target)
        {
            target.SetFloat("_KoppenMap",VisibleLayer==MapLayer.Climate && World.UsesGlobalStraits ? 1 : 0);
            bool chart=VisibleLayer==MapLayer.Climate||VisibleLayer==MapLayer.SurfaceWinds||VisibleLayer==MapLayer.OceanCurrents||
                       VisibleLayer==MapLayer.RossbyJets||VisibleLayer==MapLayer.ExoStormPotential;
            // A standalone legacy planet retains its native surface until a
            // flat world publishes valid classification and geographic fields.
            if(chart&&target.HasProperty("_FlatWorldReady"))chart=target.GetFloat("_FlatWorldReady")>.5f;
            riverAtlas?.SetDiagnosticMode(target,chart);
            UpdateGlebaCirculation(day,month,monthBlend,target);
        }
        void UpdateGlebaCirculation(double day,int month,float monthBlend,Material target)
        {
            int mode=(VisibleLayer==MapLayer.SurfaceWinds||VisibleLayer==MapLayer.ExoStormPotential)?1:VisibleLayer==MapLayer.OceanCurrents?2:VisibleLayer==MapLayer.RossbyJets?3:0;
            if(mode>0&&glebaWindFlowTex&&glebaCurrentFlowTex&&glebaBandsTex)
            {
                if(uploadedGlebaFlowMonth!=month||uploadedGlebaFlowRevision!=World.TerrainRevision||uploadedGlebaFlowMode!=mode)
                {
                    if(mode==3)
                        GlebaGeographySupplement.PackTwoMonthRossbyFlowHalf(World,month,GlebaFlowWidth,GlebaFlowHeight,glebaFlowBuffer);
                    else
                        GlebaGeographySupplement.PackTwoMonthWindFlowHalf(World,month,GlebaFlowWidth,GlebaFlowHeight,glebaFlowBuffer);
                    UploadHalfData(glebaWindFlowTex,glebaFlowBuffer);
                    if(mode==2||uploadedGlebaFlowRevision!=World.TerrainRevision||uploadedGlebaFlowMonth!=month)
                    {
                        GlebaGeographySupplement.PackTwoMonthCurrentFlowHalf(World,month,GlebaFlowWidth,GlebaFlowHeight,glebaFlowBuffer);
                        UploadHalfData(glebaCurrentFlowTex,glebaFlowBuffer);
                    }
                    uploadedGlebaFlowMonth=month;
                    uploadedGlebaFlowRevision=World.TerrainRevision;
                    uploadedGlebaFlowMode=mode;
                    uploadedGlebaBandsDay=double.NaN;
                }
                if((mode==1||mode==3)&&(double.IsNaN(uploadedGlebaBandsDay)||Math.Abs(day-uploadedGlebaBandsDay)>.05))
                {
                    GlebaGeographySupplement.PackInterpolatedBandsHalf(World,day,GlebaFlowWidth,glebaBandsBuffer);
                    UploadHalfData(glebaBandsTex,glebaBandsBuffer);
                    uploadedGlebaBandsDay=day;
                }
                target.SetTexture("_GlebaWindFlowTex",glebaWindFlowTex);
                target.SetTexture("_GlebaCurrentFlowTex",glebaCurrentFlowTex);
                target.SetTexture("_GlebaBandsTex",glebaBandsTex);
                // The storm diagnostic shares the surface wind data and fronts.
                // The extra cartographic coastline belongs to the wind/current maps.
                int displayMode=VisibleLayer==MapLayer.ExoStormPotential?4:mode;
                target.SetVector("_GlebaCirculation",new Vector4(displayMode,circulationClock,monthBlend,1f));
            }
            else
            {
                target.SetVector("_GlebaCirculation",Vector4.zero);
            }
        }
        void RefreshVegetationSeasons()
        {
            var facts=World.Facts;
            if(ReferenceEquals(vegetationSource,facts))return;
            if(!facts.VegetationSeasonsReady){vegetationSource=null;return;}
            ReleaseTexture(lakeIceTexture);
            var ice=facts.LakeIce;
            if(ice!=null)
            {
                lakeIceTexture=new Texture2D(ice.Width,ice.Height*3,TextureFormat.RGBA32,false,true)
                {name="Monthly lake surface cooling",filterMode=FilterMode.Bilinear,wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp};
                lakeIceTexture.LoadRawTextureData(ice.Packed);
                lakeIceTexture.Apply(false,true);
            }
            int atlasWidth=(World.Width+2)*3,atlasHeight=(World.Height+2)*4;
            if(!VegetationTexture)
                VegetationTexture=new Texture2D(vegetationMonthPair?World.Width:atlasWidth,vegetationMonthPair?World.Height*2:atlasHeight,TextureFormat.RGBA32,false,true)
                {name="Monthly growth, foliage, snow and soil moisture",filterMode=FilterMode.Bilinear,
                 wrapModeU=vegetationMonthPair?TextureWrapMode.Repeat:TextureWrapMode.Clamp,wrapModeV=TextureWrapMode.Clamp,anisoLevel=0};
            if(!vegetationMonthPair){VegetationTexture.LoadRawTextureData(facts.VegetationSeasons);VegetationTexture.Apply(false,false);}
            uploadedVegetationMonth=-1;
            vegetationSource=facts;
        }
        void UploadVegetationMonths(int month)
        {
            if(vegetationSource==null||!vegetationMonthPair||uploadedVegetationMonth==month)return;
            var pixels=VegetationTexture.GetPixelData<byte>(0);
            int rowBytes=World.Width*4;
            for(int offset=0;offset<2;offset++)
            {
                int panelMonth=(month+offset)%12;
                if(uploadedVegetationMonth>=0&&(panelMonth==uploadedVegetationMonth||panelMonth==(uploadedVegetationMonth+1)%12))continue;
                int destination=(panelMonth%2)*World.Height*rowBytes;
                for(int row=0;row<World.Height;row++)
                {
                    int source=FlatEcology.SeasonOffset(World,row*World.Width,panelMonth);
                    NativeArray<byte>.Copy(vegetationSource.VegetationSeasons,source,pixels,destination+row*rowBytes,rowBytes);
                }
            }
            VegetationTexture.Apply(false,false);uploadedVegetationMonth=month;
        }
        public void SetVegetationDay(double day,Material target=null)
        {
            if(!target)target=Material;
            double period=day/30,whole=Math.Floor(period);int month=(int)((whole%12+12)%12);
            var stages=World.Facts.RiverCurves?.Seasons;
            if(!ReferenceEquals(stages,riverSeasons))
            {
                if(stages!=null)
                {
                    if(!RiverSeasonTexture)
                        RiverSeasonTexture=new Texture2D(World.Width,World.Height*(riverPanelPair?2:3),TextureFormat.RGBA32,false,true)
                        {name="Monthly river discharge ratios",filterMode=FilterMode.Bilinear,wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp};
                    if(!riverPanelPair){RiverSeasonTexture.LoadRawTextureData(stages.Packed);RiverSeasonTexture.Apply(false,false);}
                    uploadedRiverPanel=-1;
                }
                riverSeasons=stages;
            }
            target.SetTexture("_RiverSeasonTex",RiverSeasonTexture?RiverSeasonTexture:Texture2D.blackTexture);
            target.SetFloat("_RiverSeasonReady",riverSeasons!=null?1:0);
            var months=new Vector4(month,(month+1)%12,(float)(period-whole),0);
            bool iceReady=vegetationSource?.LakeIce!=null&&lakeIceTexture;
            target.SetTexture("_LakeIceTex",iceReady?lakeIceTexture:Texture2D.whiteTexture);
            target.SetVector("_LakeIceSeason",new Vector4(month,months.y,FlatLakeIceField.MonthBlend(months.z),iceReady?1:0));
            if(riverPanelPair&&stages!=null&&uploadedRiverPanel!=month/4)
            {
                int panel=month/4,bytes=World.Count*4;
                var pixels=RiverSeasonTexture.GetPixelData<byte>(0);
                NativeArray<byte>.Copy(stages.Packed,panel*bytes,pixels,0,bytes);
                NativeArray<byte>.Copy(stages.Packed,((panel+1)%3)*bytes,pixels,bytes,bytes);
                RiverSeasonTexture.Apply(false,false);uploadedRiverPanel=panel;
            }
            target.SetVector("_RiverSeason",riverPanelPair?new Vector4(month%4,month%4+1,months.z,1):months);
            if(target!=Material&&riverAtlas!=null)riverAtlas.Bind(target);
            target.SetTexture("_VegetationSeasonTex",VegetationTexture?VegetationTexture:Texture2D.whiteTexture);
            target.SetFloat("_VegetationSeasonReady",vegetationSource!=null?1:0);
            UploadVegetationMonths(month);months.w=vegetationMonthPair?1:0;
            target.SetVector("_VegetationSeason",months);
            var year=FlatClimateYear.At(FMath.Seed(World.Seed),day);
            target.SetVector("_ClimateYearHeat",new Vector4(year.HeatX,year.HeatY,year.HeatZ,year.MeanHeat));
            target.SetVector("_ClimateYearRain",new Vector4(year.RainX,year.RainY,year.RainZ,0));
            UpdateClimateLayers(day,month,(float)(period-whole),target);
        }
        void ConfigureLayer()
        {
            BindTerrainPalette();
            Material.SetFloat("_DrawHeight",VisibleLayer==MapLayer.Height?1:0);
            Material.SetFloat("_RiverMap",VisibleLayer==MapLayer.Rivers?1:0);
            Material.SetFloat("_WaterView",FlatPalette.UsesNaturalScenery(VisibleLayer)||VisibleLayer==MapLayer.Water?1:0);
            double period=World.Day/30,whole=Math.Floor(period);int month=(int)((whole%12+12)%12);
            UpdateClimateLayers(World.Day,month,(float)(period-whole),Material);
        }

        internal bool InSettlementDetail { get; private set; }
        internal bool ShowsPoliticalTerrain => FlatPalette.IsPolitical(VisibleLayer) && !InSettlementDetail;
        internal bool ShowsCk3Atlas => VisibleLayer == MapLayer.Ck3Atlas && !InSettlementDetail;

        internal bool SetSettlementDetail(bool active)
        {
            if (InSettlementDetail == active) return false;
            InSettlementDetail = active;
            BindTerrainPalette();
            return true;
        }

        void BindTerrainPalette()
        {
            bool natural = FlatPalette.SurfaceLayer(VisibleLayer) == MapLayer.Natural || VisibleLayer == MapLayer.Nations && InSettlementDetail;
            Material.SetFloat("_Natural", natural ? 1 : 0);
            Material.SetFloat("_Political", ShowsPoliticalTerrain ? 1 : 0);
            Material.SetFloat("_Ck3Atlas", ShowsCk3Atlas ? 1 : 0);
        }
        public void Flush(bool force=false)
        {
            if(World==null||renderJobs==null)return;
            LastUploadedChunks=0;
            if(force)World.MarkAllDirty();
            if(renderJobs.Pending)
            {
                bool accepted;
                if(!renderJobs.TryComplete(World,Layer,out accepted,ClimateYearOffset))
                {riverAtlas.Tick(World.Facts.RiverCurves,World.TerrainRevision,dataRevision);return;}
                if(accepted)PublishCompleted();
            }
            riverAtlas.Tick(World.Facts.RiverCurves,World.TerrainRevision,dataRevision);
            bool fullRebuild=dataRevision!=World.TerrainRevision;
            bool localTerrainDirty=!fullRebuild&&localDataRevision!=World.LocalTerrainRevision;
            bool refreshData=fullRebuild||localTerrainDirty;
            if(fullRebuild)World.MarkAllDirty();
            else if(!localTerrainDirty)EnsureTreeBanksCache(false);
            renderJobs.Schedule(Layer,refreshData,ClimateYearOffset);
        }

        void EnsureTreeBanksCache(bool forceBake)
        {
            if(World==null||!Material)return;
            Texture currentRiverTex=riverAtlas!=null?riverAtlas.Texture:null;
            bool currentRiverReady=riverAtlas!=null&&(riverAtlas.Ready||riverAtlas.InitialFieldReady);
            int curRev=PublishedTerrainRevision;
            if(!treeBanksCache)
            {
                var shader=Resources.Load<Shader>("ORBIS/FlatWorld/TreeBanks");
                if(!shader||!shader.isSupported)
                {
                    Material.SetFloat("_TreeBankRiverReady",0);
                    return;
                }
                treeBankBakeMat=new Material(shader){name="ORBIS tree bank & river clearance bake"};
                var format=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                    ?RenderTextureFormat.ARGBHalf:RenderTextureFormat.ARGBFloat;
                treeBanksCache=new RenderTexture(World.Width,World.Height,0,format,RenderTextureReadWrite.Linear)
                {
                    name="ORBIS cached tree-root shore & river clearance",
                    filterMode=FilterMode.Point,
                    wrapModeU=TextureWrapMode.Repeat,
                    wrapModeV=TextureWrapMode.Clamp
                };
                forceBake=true;
            }
            if(!forceBake&&treeBanksCache.IsCreated()&&bakedTreeBankRevision==curRev&&
               bakedTreeBankRiverTex==currentRiverTex&&bakedTreeBankRiverReady==currentRiverReady)
                return;
            treeBankBakeMat.CopyPropertiesFromMaterial(Material);
            var previous=RenderTexture.active;
            try{Graphics.Blit(null,treeBanksCache,treeBankBakeMat,0);}
            finally{RenderTexture.active=previous;}
            bakedTreeBankRevision=curRev;
            bakedTreeBankRiverTex=currentRiverTex;
            bakedTreeBankRiverReady=currentRiverReady;
            Material.SetTexture("_EarthTreeBanks",treeBanksCache);
            Material.SetFloat("_TreeBankRiverReady",1);
        }

        public void FlushLocalTerrainEdit()
        {
            if(World==null||renderJobs==null)return;
            if(renderJobs.Pending)
            {
                renderJobs.CompleteInitialWarmup();
                if(renderJobs.TryComplete(World,Layer,out bool prevAccepted,ClimateYearOffset)&&prevAccepted)
                    PublishCompleted();
            }
            LastUploadedChunks=0;
            bool fullRebuild=dataRevision!=World.TerrainRevision;
            if(fullRebuild)World.MarkAllDirty();
            if(renderJobs.Schedule(Layer,true,ClimateYearOffset))
            {
                renderJobs.CompleteInitialWarmup();
                if(renderJobs.TryComplete(World,Layer,out bool accepted,ClimateYearOffset)&&accepted)
                    PublishCompleted();
            }
            LocalWater?.NotifyLocalTerrainEdited();
        }

        void UploadLocalVegetationChunks(IReadOnlyList<FlatMapRenderJobs.Chunk> chunks)
        {
            var facts=World?.Facts;
            if(facts==null||!facts.VegetationSeasonsReady||!VegetationTexture||chunks==null||chunks.Count==0)return;
            if(vegetationMonthPair)
            {
                int currentMonth=uploadedVegetationMonth;
                uploadedVegetationMonth=-1;
                if(currentMonth>=0)UploadVegetationMonths(currentMonth);
                return;
            }
            var pixels=VegetationTexture.GetPixelData<byte>(0);
            int atlasW=World.Width+2,atlasH=World.Height+2,stride=atlasW*3*4;
            for(int ci=0;ci<chunks.Count;ci++)
            {
                var c=chunks[ci];
                int rMin=Math.Max(0,c.Y),rMax=Math.Min(World.Height+1,c.Y+c.Height+1);
                for(int m=0;m<12;m++)
                {
                    int panelStart=(m/3*atlasH*atlasW*3+m%3*atlasW)*4;
                    for(int r=rMin;r<=rMax;r++)
                    {
                        int rowOffset=panelStart+r*stride;
                        NativeArray<byte>.Copy(facts.VegetationSeasons,rowOffset,pixels,rowOffset,atlasW*4);
                    }
                }
            }
            VegetationTexture.Apply(false,false);
        }

        internal void ChangeRoadCoverage(int tile, bool add)
        {
            projectedRoadSpans.TryGetValue(tile,out int count);
            if (add) projectedRoadSpans[tile] = count + 1;
            else if (count > 1) projectedRoadSpans[tile] = count - 1;
            else if (count == 1) projectedRoadSpans.Remove(tile);
            else return;
            if (add ? count == 0 : count == 1)
            {
                dirtyRoadSymbols.Add(tile);
                unchecked { RoadCoverageRevision++; }
            }
        }

        // Projection changes need just the structure byte, in the same frame as the mesh switches.
        // Simulation edits and layer rebuilds still publish through the ordinary chunk jobs below.
        internal void FlushRoadSymbols()
        {
            if (dirtyRoadSymbols.Count == 0 || !InfoTexture) return;
            var pixels = InfoTexture.GetPixelData<Color32>(0);
            bool changed = false;
            foreach (int tile in dirtyRoadSymbols)
            {
                var pixel = pixels[tile];
                if (World.Buildings[tile] != Structure.Road) continue;
                byte symbol = RoadSymbol(tile);
                if (pixel.b == symbol) continue;
                pixel.b = symbol;
                pixels[tile] = pixel;
                changed = true;
            }
            dirtyRoadSymbols.Clear();
            if (changed) InfoTexture.Apply(false,false);
        }

        byte RoadSymbol(int tile) => projectedRoadSpans.ContainsKey(tile) ? ProjectedRoadCode : (byte)Structure.Road;

        void PublishCompleted()
        {
            long start=System.Diagnostics.Stopwatch.GetTimestamp();bool refreshData=renderJobs.RefreshData;
            foreach(var c in renderJobs.Chunks)
            {
                var b=GetBuffers(c.Count);
                for(int j=0;j<c.Count;j++)
                {
                    var pixel=renderJobs.GetPixel(c.Offset+j);
                    if (pixel.Info.b == (byte)Structure.Road && projectedRoadSpans.Count > 0)
                        pixel.Info.b = RoadSymbol((c.Y + j / c.Width) * World.Width + c.X + j % c.Width);
                    b.Terrain[j]=pixel.Terrain;b.Display[j]=pixel.Display;b.Owners[j]=pixel.Owner;b.Info[j]=pixel.Info;
                    if(refreshData){b.Hydro[j]=pixel.Hydro;b.Mixing[j]=pixel.Mixing;b.Geometry[j]=pixel.Geometry;b.Visual[j]=pixel.Visual;b.Ecology[j]=pixel.Ecology;}
                }
                TerrainTexture.SetPixels32(c.X,c.Y,c.Width,c.Height,b.Terrain);DisplayTexture.SetPixels32(c.X,c.Y,c.Width,c.Height,b.Display);
                OwnerTexture.SetPixels32(c.X,c.Y,c.Width,c.Height,b.Owners);InfoTexture.SetPixels32(c.X,c.Y,c.Width,c.Height,b.Info);
                if(refreshData){HydroTexture.SetPixels(c.X,c.Y,c.Width,c.Height,b.Hydro);MixingTexture.SetPixels(c.X,c.Y,c.Width,c.Height,b.Mixing);GeometryTexture.SetPixels(c.X,c.Y,c.Width,c.Height,b.Geometry);VisualTexture.SetPixels(c.X,c.Y,c.Width,c.Height,b.Visual);EcologyTexture.SetPixels32(c.X,c.Y,c.Width,c.Height,b.Ecology);}
                LastUploadedChunks++;
            }
            if(LastUploadedChunks>0)
            {
                TerrainTexture.Apply(false,false);DisplayTexture.Apply(false,false);OwnerTexture.Apply(false,false);InfoTexture.Apply(false,false);
                if(refreshData)
                {
                    bool fullRebuild=dataRevision!=renderJobs.CapturedTerrainRevision;
                    double southBed=0,southDepth=0,northBed=0,northDepth=0;
                    for(int x=0;x<World.Width;x++)
                    {
                        int n=World.Count-World.Width+x;
                        southBed+=World.Elevation[x];northBed+=World.Elevation[n];
                        southDepth+=World.Facts.Depth[x];northDepth+=World.Facts.Depth[n];
                    }
                    poleBedDepth=new Vector4((float)(southBed/World.Width),(float)(southDepth/World.Width),
                        (float)(northBed/World.Width),(float)(northDepth/World.Width));
                    if(fullRebuild)
                    {
                        earthRelief?.UpdateCoverage(World);
                        if(World.Width>FlatFoldHeights.Columns)
                        {
                            if(FoldHeights==null)FoldHeights=new FlatFoldHeights();
                            FoldHeights.Rebuild(World);
                        }
                    }
                    else
                    {
                        earthRelief?.UpdateCoverageChunks(World,renderJobs.Chunks);
                        if(World.Width>FlatFoldHeights.Columns)
                        {
                            if(FoldHeights==null){FoldHeights=new FlatFoldHeights();FoldHeights.Rebuild(World);}
                            else FoldHeights.UpdateChunks(World,renderJobs.Chunks);
                        }
                    }
                    BindPolarTerrain(Material);
                    HydroTexture.Apply(false,false);MixingTexture.Apply(false,false);GeometryTexture.Apply(false,false);VisualTexture.Apply(false,false);EcologyTexture.Apply(false,false);
                    dataRevision=renderJobs.CapturedTerrainRevision;
                    localDataRevision=renderJobs.CapturedLocalTerrainRevision;
                    EnsureTreeBanksCache(true);
                    if(fullRebuild)RefreshVegetationSeasons();
                    else UploadLocalVegetationChunks(renderJobs.Chunks);
                    SetVegetationDay(World.Day);
                }
            }
            // New dirties belong to the next snapshot; publication never clears them.
            VisibleLayer=renderJobs.CapturedLayer;ConfigureLayer();
            LastUploadMilliseconds=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }
        internal void BindPolarTerrain(Material target)
        {
            target.SetVector("_PoleBedDepth",poleBedDepth);
            if(earthRelief!=null)earthRelief.Bind(target);
            else {target.SetFloat("_EarthPolarReady",0);target.SetFloat("_EarthLakeReady",0);target.SetFloat("_EarthStraitReady",0);}
            if(treeBanksCache&&target.HasProperty("_EarthTreeBanks"))
            {
                target.SetTexture("_EarthTreeBanks",treeBanksCache);
                if(target.HasProperty("_TreeBankRiverReady"))target.SetFloat("_TreeBankRiverReady",1);
            }
        }
        internal static void ReleaseTexture(Texture2D texture)
        {
            if(!texture)return;
            if(Application.isPlaying)Destroy(texture);
            else DestroyImmediate(texture);
        }
        // Edit-mode fixtures can initialize the renderer without receiving OnDestroy.
        public void ReleaseRenderJobs()
        {
            renderJobs?.Dispose();
            renderJobs=null;
        }
        void OnDestroy()
        {
            TownLights?.Dispose();
            FoldHeights?.Dispose();
            earthRelief?.Dispose();
            riverAtlas?.Dispose();
            ReleaseRenderJobs();
            if(treeBanksCache){treeBanksCache.Release();ReleaseTexture(null);if(Application.isPlaying)Destroy(treeBanksCache);else DestroyImmediate(treeBanksCache);}
            if(treeBankBakeMat){if(Application.isPlaying)Destroy(treeBankBakeMat);else DestroyImmediate(treeBankBakeMat);}
            if(mesh)Destroy(mesh);
            if(Material)Destroy(Material);
            foreach(var texture in new[]{TerrainTexture,DisplayTexture,OwnerTexture,InfoTexture,HydroTexture,MixingTexture,GeometryTexture,VisualTexture,EcologyTexture,VegetationTexture,RiverSeasonTexture,lakeIceTexture,glebaWindFlowTex,glebaCurrentFlowTex,glebaBandsTex})
                ReleaseTexture(texture);
        }
    }
}


