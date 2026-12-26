using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
namespace Orbis.Flat
{
    [DefaultExecutionOrder(-100)]
    public sealed partial class FlatWorldApp : MonoBehaviour
    {
        public string initialSeed="ORBIS-2D-2026";
        public int initialWidth=512;
        public WorldData World { get; private set; }
        public FlatSimulation Simulation { get; private set; }
        FlatScrollNavigator navigation;
        readonly FlatSolarClock solarClock = new FlatSolarClock();
        Action<float> simulationStep;
        bool screenshotMode; double visualClock,circulationClock;
        public double CalendarDay { get { return World==null?0:solarClock.RenderDay(World.Day); } }
        Camera viewCamera;FlatMapRenderer map;FlatGlobePresenter globe;UIDocument document;PanelSettings panel;Font font;
        FlatWildlifePresenter wildlife;
        FlatTreePresenter trees;
        internal FlatTreePresenter TerrainTrees => trees;
        FlatWorldMinimap minimap;
        FlatNaturalGeographyLabels naturalLabels;
        internal FlatClimateStatisticsPanel ClimateStatisticsPanel { get; private set; }
        VisualElement root,viewport,loadingCover,loadingProgressFill;Label info,stats,notice,nations,loadingTitle,loadingDetail,loadingProgressMeta;Button modeButton,pauseButton,speedButton,returnOriginalButton;
        sealed class StagedWorldInstall
        {
            public WorldData World;
            public GameObject MapObject;
            public FlatMapRenderer Map;
            public int SkyWarmupTicks;
            public bool SkyReady,ShaderReady;
            public MapLayer TargetLayer;
            public bool SeedOnInstall,WasFlat;
            public Vector2 PreviousCenter;
            public int PreviousWidth,PreviousHeight;
        }
        StagedWorldInstall stagedInstall;
        readonly ConditionalWeakTable<WorldData, WorldData> rebuildSources = new ConditionalWeakTable<WorldData, WorldData>();

        WorldData CopyTerrainForRebuild()
        {
            var copy = World.CloneForTerrainRebuild();
            rebuildSources.Add(copy, World);
            return copy;
        }
#if UNITY_EDITOR
        Material surfaceProbe;
        int surfacePass,depthPass;
        Material GetSurfaceProbe()
        {
            var shader=FlatScrollNavigator.LoadSurfaceShader();
            if(!shader)throw new InvalidOperationException("Missing LocalSurface shader.");
            if(!surfaceProbe || surfaceProbe.shader!=shader)
            {
                if(!surfaceProbe)surfaceProbe=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                else surfaceProbe.shader=shader;
                surfacePass=surfaceProbe.FindPass("SCROLL_SURFACE");
                depthPass=surfaceProbe.FindPass("SCROLL_DEPTH");
                if(surfacePass<0||depthPass<0)throw new InvalidOperationException("Missing LocalSurface shader pass.");
            }
            return surfaceProbe;
        }
#endif
        sealed class SavedSessionSnapshot
        {
            public WorldData World;
            public int Selected,ActiveNation;
            public bool WasFlat,WasPaused,WasClouds;
            public Vector2 CenterTile;
            public float Speed;
            public MapLayer Layer;
        }
        SavedSessionSnapshot savedSession;
        string activeDemoLabel,pendingDemoLabel;
        WorldData pendingDemoWorld;
        int pendingDemoFocusTile=-1;
        FlatHazardKind pendingDemoHazard=FlatHazardKind.None;
        bool pendingDemoLiveWeather;
        FlatStormScenarioPlan? pendingDemoPlan;
        public FlatStormScenarioPlan? ActiveDemoScenarioPlan { get; private set; }
        public bool IsDemoWorldActive => savedSession!=null&&!ReferenceEquals(World,savedSession.World);
        TextField seedField,pathField;DropdownField sizeField,presetField,layerField,toolField,heightField,brushField;
        int[] playerWidths;
        Toggle gridToggle,cloudToggle,contourToggle,hazardLiveWeatherToggle,volumetricToggle;
        DropdownField cloudQuality,climateYearField,planetPresetField;Label legend,waterStatus,skyStatus,planetSummaryLabel;
        SliderInt planetCo2Slider;Slider planetObliqSlider;
        ExoPlaSimPlanetConfig activePlanetConfig=ExoPlaSimPlanetConfig.CreatePreset(ExoPlaSimPreset.EarthModern);
        readonly string[] tabNames={"World","Terrain","Civs","Files"};
        readonly SemaphoreSlim worldWorker=new SemaphoreSlim(1,1);
        Task<WorldData> pending;CancellationTokenSource cancellation;bool seedOnInstall,paused,globeMode,dragging,moved;
        int selected=-1,activeNation=-1,pointer=-1,lastClimatePeriod=-1;float pixelsPerTile=2,speed=1,hudAge;
        Vector2 pan,lastPointer,downPointer,pendingDragDelta;string status="准备世界数据…";int[] route=new int[0];
        Vector2 editPointer,lastEditScreen;
        Matrix4x4 lastEditView;
        Rect lastEditViewport;
        bool pointerOnTerrain,editPickValid;
        bool mapKeyHeld;
        int editHit,editRevision;
        FlatBrushMode activeBrushMode=FlatBrushMode.SetHeight;
        bool paintingTerrain;
        int lastBrushTile=-1,strokeEditedTiles;
        public FlatBrushMode ActiveBrushMode
        {
            get { return activeBrushMode; }
            set { activeBrushMode=value; editPickValid=false; UpdateHUD(); }
        }
        public bool Busy { get { return pending!=null||stagedInstall!=null; } }
        public FlatScrollNavigator Navigation { get { return navigation; } }
        public bool GlobeMode { get { return globeMode; } }
        public string SavePath { get { return Path.Combine(Application.persistentDataPath,"orbis-flat-world-v1.orbis"); } }
        string HeightPath { get { return string.IsNullOrWhiteSpace(pathField.value)?Path.Combine(Application.persistentDataPath,"orbis-height16.png"):pathField.value.Trim(); } }
        void Awake()
        {
            // Pipeline detection first. This branch preserves the baseline's Built-in shaders.
            if(GraphicsSettings.currentRenderPipeline!=null)
            {Debug.LogError("ORBIS 2D-first full package uses the Built-in Render Pipeline. Open its own project; do not merge into URP/HDRP without shader migration.");enabled=false;return;}
            Application.targetFrameRate=60;
            var cameraObject=new GameObject("RTS / globe presentation camera",typeof(Camera),typeof(AudioListener));cameraObject.transform.SetParent(transform,false);
            viewCamera=cameraObject.GetComponent<Camera>();viewCamera.tag="MainCamera";viewCamera.clearFlags=CameraClearFlags.SolidColor;viewCamera.backgroundColor=new Color(.045f,.075f,.09f);
            viewCamera.allowMSAA=false;viewCamera.allowDynamicResolution=false; // The navigator and volume own depth texture requests.
            QualitySettings.antiAliasing=0;
            var ui=new GameObject("2D World HUD",typeof(UIDocument));ui.transform.SetParent(transform,false);document=ui.GetComponent<UIDocument>();
            panel=Instantiate(Resources.Load<PanelSettings>("ORBIS/OrbisPanel"));panel.scaleMode=PanelScaleMode.ScaleWithScreenSize;panel.referenceResolution=new Vector2Int(1440,900);panel.match=.5f;
            panel.themeStyleSheet=Resources.Load<ThemeStyleSheet>("ORBIS/OrbisTheme");document.panelSettings=panel;
            var tree=Resources.Load<VisualTreeAsset>("ORBIS/FlatWorld/FlatWorld");if(!tree)throw new InvalidOperationException("FlatWorld.uxml is missing.");
            root=document.rootVisualElement;tree.CloneTree(root);
            font=OrbisSystemFont.Create();if(font)root.style.unityFontDefinition=FontDefinition.FromFont(font);
            Sounds=cameraObject.AddComponent<WorldSound>();
            root.RegisterCallback<PointerDownEvent>(SoundOnPress,TrickleDown.TrickleDown);
            BindUI();
            if (startInTownDemo) presetField.index=(int)TerrainPreset.Earth;
            Generate();
        }
        void Bind(string id,Action action)
        {
            var b=root.Q<Button>(id);if(b==null)throw new InvalidOperationException("Missing UI button: "+id);
            b.clicked+=()=>{try{action();}catch(Exception e){SetStatus(e.Message);Debug.LogException(e);}};
        }
        void BindUI()
        {
            viewport=root.Q("viewport");loadingCover=root.Q("loadingCover");loadingTitle=root.Q<Label>("loadingTitle");loadingDetail=root.Q<Label>("loadingDetail");loadingProgressFill=root.Q("loadingProgressFill");loadingProgressMeta=root.Q<Label>("loadingProgressMeta");info=root.Q<Label>("tileInfo");stats=root.Q<Label>("stats");notice=root.Q<Label>("notice");nations=root.Q<Label>("nations");
            seedField=root.Q<TextField>("seed");seedField.value=initialSeed;seedField.maxLength=128;
            var sizes=Resources.Load<TextAsset>("ORBIS/FlatWorld/PlayerWidths");
            playerWidths=Array.ConvertAll(sizes.text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries),int.Parse);
            sizeField=root.Q<DropdownField>("size");
            sizeField.choices=new List<string>(Array.ConvertAll(playerWidths,width=>$"{width} × {width/2}"));
            sizeField.index=Math.Max(0,Array.FindLastIndex(playerWidths,width=>width<=initialWidth));
            presetField=root.Q<DropdownField>("preset");presetField.choices=new List<string>{"大陆与群山","群岛","超级大陆","内海世界","地球（真实地形）"};presetField.index=0;
            layerField=root.Q<DropdownField>("layer");layerField.choices=new List<string>{"自然地表","文明版图","20 档高度","Köppen 柯本气候","本月温度","本月降水","海水与淡水","土地肥力","地貌 / 丘陵高原","地表材料 / 沙泥砾岩","土壤桶湿度","河流 / 河口悬沙","生态植被 / 14 类","河网","风带与气压","洋流与海温","高空急流与罗斯贝波","地形雨影与大陆度","月均相对湿度","生态群系","乔灌草植被结构 RGB","土壤质地砂粉黏 RGB","土壤厚度与矿质养分","基岩岩性 37 类","板块边界、造山与火山","含水层、冰期峡湾与珊瑚礁","起源作物与承载力","对流雨与层状雨（ExoPlaSim）","辐射收支与 OLR（ExoPlaSim）","昼夜温差与感潜热（ExoPlaSim）","风暴潜势 MPI / CAPE（ExoPlaSim）","Pasta 生物气候 19 类（ExoPlaSim）","自然地理",ParchmentMapTitle};layerField.index=0;
            climateYearField=root.Q<DropdownField>("climateYear");climateYearField.choices=new List<string>{"今年","明年","后年"};climateYearField.index=0;
            climateYearField.RegisterValueChangedCallback(e=>{if(map){map.SetClimateYearOffset(climateYearField.index);UpdateHUD();}});
            layerField.RegisterValueChangedCallback(e=>{
                var layer=(MapLayer)layerField.index;
                if (layer != MapLayer.Ck3Atlas) layerBeforeParchment = layer;
                RefreshHudToolStates();
                climateYearField.EnableInClassList("is-hidden",layer!=MapLayer.Temperature&&layer!=MapLayer.Rain);
                if(map){map.SetLayer(layer);SyncMapGrade();UpdateNaturalGeographyLabels();UpdateHUD();}
            });
            toolField=root.Q<DropdownField>("tool");toolField.choices=new List<string>{"选择 Tile / Zone","建立文明","相邻自然省块扩张","预设高度笔刷","修建农田","修建道路","修建桥梁","路径查看（首都出发）",SeaRouteToolName,HuntToolName,LumberToolName};
            if(CoreEnabled)toolField.choices.AddRange(new[]{RoadPaintName,RoadEraseName,RoadConnectName});
            toolField.index=0;
            toolField.RegisterValueChangedCallback(e=>
            {
                RoadToolChanged(e.previousValue);
                if(e.previousValue==SeaRouteToolName||e.newValue==SeaRouteToolName)ResetSeaRoute();
                if(e.newValue==SeaRouteToolName)SetStatus("点击出发海面，再点击目的海面查看航线。");
            });
            heightField=root.Q<DropdownField>("height");heightField.choices=new List<string>{"深海床 −2200 m","中海床 −600 m","浅海床 −80 m"};
            for(int i=1;i<=20;i++)heightField.choices.Add("L"+i.ToString("00")+" · "+HeightBands.Preset(i)+" m");heightField.index=3;
            brushField=root.Q<DropdownField>("brush");brushField.choices=new List<string>{"1 Tile","1 Zone · 4×4","3×3 Tiles","9×9 Tiles"};brushField.index=0;
            pathField=root.Q<TextField>("path");pathField.value=Path.Combine(Application.persistentDataPath,"orbis-height16.png");
            StreetViewEnabled=PlayerPrefs.GetInt(StreetViewPreference,1)!=0;
            gridToggle=root.Q<Toggle>("grid");gridToggle.value=false;cloudToggle=root.Q<Toggle>("clouds");cloudToggle.value=true;
            modeButton=root.Q<Button>("mode");pauseButton=root.Q<Button>("pause");speedButton=root.Q<Button>("speed");
            Bind("generate",Generate);Bind("seedCivs",()=>{if(Ready()){int n=Simulation.SeedNations(4);map.Flush();SetStatus("新增 "+n+" 个文明。领地沿相邻自然省块扩展。");}});
            Bind("pause",()=>{paused=!paused;UpdateHUD();});Bind("speed",()=>{speed=speed==1?4:speed==4?12:speed==12?20:1;UpdateHUD();});
            Bind("townDemo",OpenTownDemo);
            Bind("climateStatistics",()=>ShowClimateStatistics());
            Bind("confluence",()=>FocusRiver(true));Bind("mouth",()=>FocusRiver(false));
            Bind("home",Home);Bind("focus",Focus);Bind("save",Save);Bind("load",Load);
            Bind("export",()=>{if(Ready()){FlatRasterIO.Export(World,HeightPath);SetStatus("已导出高度、水体预览和透明河网图："+Path.ChangeExtension(HeightPath,"rivers.png"));}});
            Bind("import",Import);Bind("rebuild",()=>{if(Ready())RebuildFromHud();});
            Bind("shot",()=>{if(World!=null&&!Busy)StartCoroutine(Capture());});
            Bind("folder",()=>Application.OpenURL(new Uri(Application.persistentDataPath+Path.DirectorySeparatorChar).AbsoluteUri));
            BindGroupedUI();
            naturalLabels=new FlatNaturalGeographyLabels(viewport);
            minimap=new FlatWorldMinimap(viewport,location=>{
                if(navigation&&!Busy)navigation.Recenter(location,CalendarDay);
            });
            viewport.focusable=true;
            // Trickle-down sees the minimap and other overlays before they consume pointer events.
            root.RegisterCallback<PointerMoveEvent>(e=>{editPointer=e.position;pointerOnTerrain=e.target==viewport;},TrickleDown.TrickleDown);
            viewport.RegisterCallback<PointerOutEvent>(e=>{if(e.target==viewport)pointerOnTerrain=false;});
            viewport.RegisterCallback<PointerDownEvent>(e=>
            {
                if(Busy||dragging||EmpireRoadToolActive&&e.target!=viewport)return;
                dragging=true;moved=false;pointer=e.pointerId;lastPointer=downPointer=e.position;
                paintingTerrain=e.button==0&&(e.modifiers&EventModifiers.Alt)==0&&World!=null&&navigation&&navigation.IsFlat&&toolField!=null&&toolField.index==3;
                paintingRoad=e.button==0&&(e.modifiers&EventModifiers.Alt)==0&&navigation&&EmpireRoadToolActive&&IsEmpireRoadBrush(toolField.index);
                lastRoadTile=-1;roadCellsChanged=0;
                lastBrushTile=-1;strokeEditedTiles=0;
                viewport.CapturePointer(pointer);viewport.Focus();e.StopPropagation();
                if(paintingTerrain)PaintAtScreen(e.position,true);
                if(paintingRoad)SampleRoadStroke(e.position);
            });
            viewport.RegisterCallback<PointerMoveEvent>(e=>
            {
                if(!dragging||Busy||e.pointerId!=pointer)return;Vector2 now=e.position;
                if(paintingRoad){SampleRoadStroke(now);lastPointer=now;return;}
                if(paintingTerrain)
                {
                    editPointer=now;pointerOnTerrain=true;
                    if(Vector2.Distance(now,downPointer)>2)moved=true;
                    PaintAtScreen(now,false);
                    lastPointer=now;
                    return;
                }
                if(Vector2.Distance(now,downPointer)>4)moved=true;
                if(moved){Vector2 delta=now-lastPointer;pendingDragDelta+=new Vector2(delta.x,-delta.y)*(Screen.height/Mathf.Max(1,root.resolvedStyle.height));}
                lastPointer=now;
            });
            viewport.RegisterCallback<PointerUpEvent>(e=>
            {
                if(!dragging||e.pointerId!=pointer)return;
                bool wasPainting=paintingTerrain;
                bool wasRoad=paintingRoad;
                if(wasRoad&&!Busy)SampleRoadStroke(e.position);
                dragging=false;paintingTerrain=false;paintingRoad=false;lastBrushTile=-1;lastRoadTile=-1;
                if(navigation)navigation.IsPointerDragging=false;
                viewport.ReleasePointer(pointer);pointer=-1;
                if(Busy)return;
                if(wasRoad){FinishRoadStroke();return;}
                if(wasPainting){FinishTerrainStrokeStatus();return;}
                if(!moved&&e.button==0&&(!EmpireRoadToolActive||(e.modifiers&EventModifiers.Alt)==0))Pick(e.position);else if(!moved&&e.button==1)
                {
                    if(toolField.value==SeaRouteToolName){ResetSeaRoute();SetStatus("点击海面选择新的出发点。");}
                    else ShowRoute();
                }
            });
            viewport.RegisterCallback<PointerCaptureOutEvent>(e=>{if(e.target!=viewport||e.pointerId!=pointer)return;dragging=false;paintingTerrain=false;paintingRoad=false;lastBrushTile=lastRoadTile=-1;pendingDragDelta=Vector2.zero;if(navigation)navigation.IsPointerDragging=false;pointer=-1;});
            viewport.RegisterCallback<WheelEvent>(e=>{if(Busy)return;Zoom(e.delta.y,e.mousePosition);e.StopPropagation();});
            root.RegisterCallback<KeyDownEvent>(MapShortcut,TrickleDown.TrickleDown);
            root.RegisterCallback<KeyUpEvent>(e=>{if(e.keyCode==KeyCode.M)mapKeyHeld=false;},TrickleDown.TrickleDown);
            viewport.RegisterCallback<KeyDownEvent>(e=>
            {
                if(e.keyCode==KeyCode.Space){paused=!paused;UpdateHUD();}
                if(e.keyCode==KeyCode.F)Focus();
                float move=48/pixelsPerTile;
                if(navigation&&(navigation.IsFlat||navigation.IsTransitioning))
                {
                    Vector2 delta=Vector2.zero;
                    if(e.keyCode==KeyCode.A||e.keyCode==KeyCode.LeftArrow)delta.x-=move;
                    if(e.keyCode==KeyCode.D||e.keyCode==KeyCode.RightArrow)delta.x+=move;
                    if(e.keyCode==KeyCode.W||e.keyCode==KeyCode.UpArrow)delta.y+=move;
                    if(e.keyCode==KeyCode.S||e.keyCode==KeyCode.DownArrow)delta.y-=move;
                    if(delta!=Vector2.zero)navigation.PanBy(delta);
                }
                if(e.keyCode==KeyCode.C)contourToggle.value=!contourToggle.value;
                if(e.keyCode==KeyCode.G)gridToggle.value=!gridToggle.value;
            });
            InstallEmpireHud();
        }
        void MapShortcut(KeyDownEvent e)
        {
            if((e.keyCode!=KeyCode.M&&e.keyCode!=KeyCode.Home&&e.keyCode!=KeyCode.L)||e.ctrlKey||e.commandKey||e.altKey)return;
            var target=e.target as VisualElement;
            if(target is TextField||target?.GetFirstAncestorOfType<TextField>()!=null||ClimateStatisticsPanel?.IsOpen==true)return;
            if(e.keyCode==KeyCode.Home)Home();
            else if(e.keyCode==KeyCode.L){ToggleHudGlobeSpinLock();}
            else if(!mapKeyHeld){mapKeyHeld=true;ToggleAtlas();}
            e.StopPropagation();
        }
        void OnApplicationFocus(bool focused) { if (!focused) { mapKeyHeld=false;pointerOnTerrain=false;if(EmpireRoadToolActive)ClearRoadGesture(); } }
        void BindGroupedUI()
        {
            legend=root.Q<Label>("legend");waterStatus=root.Q<Label>("waterStatus");skyStatus=root.Q<Label>("skyStatus");
            contourToggle=root.Q<Toggle>("contours");contourToggle.value=true;
            contourToggle.RegisterValueChangedCallback(e=>
            {
                if(map)map.Material.SetFloat("_ShowContours",e.newValue?1f:0f);
            });
            cloudQuality=root.Q<DropdownField>("cloudQuality");cloudQuality.choices=new List<string>{"性能","均衡","精细"};cloudQuality.index=1;
            planetPresetField=root.Q<DropdownField>("planetPreset");
            planetCo2Slider=root.Q<SliderInt>("planetCo2");
            planetObliqSlider=root.Q<Slider>("planetObliq");
            planetSummaryLabel=root.Q<Label>("planetSummary");
            if(planetPresetField!=null)
            {
                var presets=(ExoPlaSimPreset[])Enum.GetValues(typeof(ExoPlaSimPreset));
                var pChoices=new List<string>(presets.Length);
                foreach(var preset in presets)pChoices.Add(ExoPlaSimPlanetConfig.GetPresetLabel(preset));
                planetPresetField.choices=pChoices;planetPresetField.index=0;
                planetPresetField.RegisterValueChangedCallback(_=>{
                    activePlanetConfig=ExoPlaSimPlanetConfig.CreatePreset(presets[Mathf.Clamp(planetPresetField.index,0,presets.Length-1)]);
                    if(planetCo2Slider!=null)planetCo2Slider.SetValueWithoutNotify(Mathf.RoundToInt(activePlanetConfig.Co2Ppm));
                    if(planetObliqSlider!=null)planetObliqSlider.SetValueWithoutNotify(activePlanetConfig.ObliquityDeg);
                    RefreshPlanetSummary();
                });
            }
            if(planetCo2Slider!=null)planetCo2Slider.RegisterValueChangedCallback(e=>{activePlanetConfig.Co2Ppm=e.newValue;RefreshPlanetSummary();});
            if(planetObliqSlider!=null)planetObliqSlider.RegisterValueChangedCallback(e=>{activePlanetConfig.ObliquityDeg=e.newValue;RefreshPlanetSummary();});
            var applyPlanetBtn=root.Q<Button>("applyPlanet");
            if(applyPlanetBtn!=null)applyPlanetBtn.clicked+=ApplyPlanetClimate;
            hazardLiveWeatherToggle=root.Q<Toggle>("hazardLiveWeather");
            if(hazardLiveWeatherToggle!=null)
                hazardLiveWeatherToggle.RegisterValueChangedCallback(e=>{if(map&&map.LocalWater)map.LocalWater.AutoWeatherEvents=e.newValue;});
            Bind("hazardRainFlood",()=>TriggerHazard(FlatHazardKind.RainFlood));
            Bind("hazardTyphoon",()=>TriggerHazard(FlatHazardKind.TyphoonSurge));
            Bind("hazardTsunami",()=>TriggerHazard(FlatHazardKind.Tsunami));
            Bind("hazardFocus",FocusActiveHazard);
            Bind("hazardDemoEastChinaSea",()=>StartEarthStormScenario(FlatStormScenario.EastChinaSeaLandfall));
            Bind("hazardDemoNorthAtlantic",()=>StartEarthStormScenario(FlatStormScenario.NorthAtlanticLandfall));
            Bind("hazardClear",()=>{if(map&&map.LocalWater){map.LocalWater.ClearHazard();navigation?.SyncMaterials();UpdateHUD();SetStatus("已清理局部水灾并恢复基准河湖海材质。");}});
            returnOriginalButton=root.Q<Button>("hazardReturnOriginal");
            if(returnOriginalButton!=null)
            {
                returnOriginalButton.clicked+=()=>{try{ExitIsolatedDemoWorld();}catch(Exception e){SetStatus(e.Message);Debug.LogException(e);}};
                returnOriginalButton.EnableInClassList("is-hidden",!IsDemoWorldActive);
            }
            RefreshPlanetSummary();
            foreach(string name in tabNames){string tab=name;Bind("tab"+name,()=>ShowTab(tab));}
            ShowTab("World");
        }
        public int TriggerHazard(FlatHazardKind kind,int preferredTile=-2,bool focusCamera=true)
        {
            if(World==null||Busy||!map||!map.LocalWater||!navigation){SetStatus("世界就绪后可触发局部水灾情景。");return -1;}
            int seedTile=preferredTile==-2?selected:preferredTile;
            int focusTile=map.LocalWater.StartHazard(kind,seedTile,liveWeather:false);
            if(focusTile>=0)
            {
                selected=focusTile;map.Select(focusTile);
                ChooseLayer(MapLayer.Natural);
                if(focusCamera){if(navigation.IsAtlas)navigation.GoGlobe(CalendarDay);navigation.Focus(focusTile,CalendarDay);}
                navigation.SyncMaterials();
                UpdateHUD();
                SetStatus("已启动"+FlatHazardMetrics.KindLabel(kind)+"（锚定局部 16×16 区域，拖动平移不会重置灾害；海啸与台风独立触发）。");
            }
            return focusTile;
        }
        void FocusActiveHazard()
        {
            if(World==null||Busy||!map||!map.LocalWater||!navigation)return;
            int focusTile=map.LocalWater.ActiveFocusTile;
            if(focusTile<0){SetStatus("当前无进行中的局部水灾；请先触发洪水、风暴潮或海啸。");return;}
            selected=focusTile;map.Select(focusTile);ChooseLayer(MapLayer.Natural);
            if(navigation.IsAtlas)navigation.GoGlobe(CalendarDay);
            navigation.Focus(focusTile,CalendarDay);UpdateHUD();
            SetStatus("已定位至当前锚定灾区（Tile "+focusTile+"）。");
        }
        /// <summary>
        /// Launches one of the reproducible Earth meteorological disaster scenarios (East China Sea typhoon or
        /// North Atlantic hurricane landfall) via <see cref="FlatStormScenarios.TryCreateScenarioWorld"/> inside an
        /// isolated demo session driven by the shared simulation calendar and live-weather 64x64 SWE.
        /// </summary>
        public bool StartEarthStormScenario(FlatStormScenario scenario)
        {
            if(World==null||Busy){SetStatus("世界就绪后可启动地球气象灾害演示。");return false;}
            string label=scenario==FlatStormScenario.EastChinaSeaLandfall?"东海台风登陆":"北大西洋飓风登陆";
            WorldData earthSource=(IsDemoWorldActive&&savedSession?.World!=null&&savedSession.World.Preset==TerrainPreset.Earth&&savedSession.World.Moisture!=null)
                ?savedSession.World
                :(World.Preset==TerrainPreset.Earth&&World.Moisture!=null?World:null);
            if(earthSource!=null)
            {
                if(!FlatStormScenarios.TryCreateScenarioWorld(earthSource,scenario,out var scenarioWorld,out int coastalTile,out var plan))
                {
                    SetStatus("无法在当前地球数据上初始化「"+label+"」情景。");
                    return false;
                }
                EnterIsolatedDemoWorld(scenarioWorld,coastalTile,label,FlatHazardKind.TyphoonSurge,liveWeather:true,scenarioPlan:plan);
                return true;
            }

            // Active world is a random non-Earth campaign: generate an isolated Earth512 base asynchronously
            // without mutating the player's campaign world, calendar, or save file.
            const int demoWidth=512;
            var demAsset=Resources.Load<TextAsset>("ORBIS/FlatWorld/Earth"+demoWidth);
            var waterAsset=Resources.Load<TextAsset>("ORBIS/FlatWorld/EarthWater"+demoWidth);
            var riversAsset=Resources.Load<TextAsset>("ORBIS/FlatWorld/EarthRivers");
            if(!demAsset||!waterAsset||!riversAsset)
            {
                SetStatus("无法加载内置 512×256 地球资料以启动「"+label+"」。");
                return false;
            }
            byte[] heights=demAsset.bytes,basins=waterAsset.bytes,lines=riversAsset.bytes;
            CaptureSavedSessionIfNeeded();
            pendingDemoWorld=null;
            pendingDemoLabel=label;
            pendingDemoFocusTile=-1;
            pendingDemoHazard=FlatHazardKind.TyphoonSurge;
            pendingDemoLiveWeather=true;
            pendingDemoPlan=null;
            Queue(c=>{
                var earthBase=FlatGenerator.Generate(demoWidth,demoWidth/2,FlatStormScenarios.CanonicalEarthSeed,TerrainPreset.Earth,c,heights,basins,lines);
                c.ThrowIfCancellationRequested();
                if(!FlatStormScenarios.TryCreateScenarioWorld(earthBase,scenario,out var scenarioWorld,out int coastalTile,out var plan))
                    throw new InvalidOperationException("无法初始化地球气象灾害情景："+label);
                pendingDemoWorld=scenarioWorld;
                pendingDemoFocusTile=coastalTile;
                pendingDemoPlan=plan;
                return scenarioWorld;
            },"正在创建隔离地球情景「"+label+"」（不改动原局与存档）…",false);
            return true;
        }
        void CaptureSavedSessionIfNeeded()
        {
            if(savedSession!=null||World==null)return;
            solarClock.Flush(simulationStep);
            savedSession=new SavedSessionSnapshot
            {
                World=World,
                Selected=selected,
                ActiveNation=activeNation,
                WasFlat=navigation&&navigation.IsFlat,
                WasPaused=paused,
                WasClouds=cloudToggle==null||cloudToggle.value,
                CenterTile=navigation?navigation.CenterTile:Vector2.zero,
                Speed=speed,
                Layer=map?map.Layer:MapLayer.Natural
            };
        }
        /// <summary>
        /// Switches to an isolated demo WorldData (clone or standalone Earth scenario) without mutating the player's
        /// live world, calendar day, or save file. Call <see cref="ExitIsolatedDemoWorld"/> to restore the original session.
        /// </summary>
        public void EnterIsolatedDemoWorld(WorldData demoWorld,int focusTile=-1,string demoLabel="地球气象灾害演示",FlatHazardKind autoHazard=FlatHazardKind.None,bool liveWeather=false,FlatStormScenarioPlan? scenarioPlan=null)
        {
            if(demoWorld==null||Busy||ReferenceEquals(demoWorld,World))return;
            var priorSnapshot=savedSession;
            string priorLabel=activeDemoLabel;
            CaptureSavedSessionIfNeeded();
            pendingDemoWorld=demoWorld;
            pendingDemoLabel=string.IsNullOrWhiteSpace(demoLabel)?"地球气象灾害演示":demoLabel;
            pendingDemoFocusTile=focusTile;
            pendingDemoHazard=autoHazard;
            pendingDemoLiveWeather=liveWeather;
            pendingDemoPlan=scenarioPlan;
            seedOnInstall=false;
            try
            {
                FlatGenerationProgress.Begin("正在准备演示地表…",FlatWorkerPolicy.GenerationWorkers);
                Install(demoWorld);
            }
            catch
            {
                pendingDemoWorld=null;pendingDemoLabel=null;pendingDemoFocusTile=-1;pendingDemoHazard=FlatHazardKind.None;pendingDemoLiveWeather=false;pendingDemoPlan=null;
                if(priorSnapshot==null&&savedSession!=null&&ReferenceEquals(World,savedSession.World))
                {
                    savedSession=null;activeDemoLabel=priorLabel;
                }
                if(returnOriginalButton!=null)returnOriginalButton.EnableInClassList("is-hidden",!IsDemoWorldActive);
                throw;
            }
        }
        public bool ExitIsolatedDemoWorld()
        {
            if(savedSession==null||Busy)return false;
            // Preserve savedSession and return button until Install(original) succeeds!
            pendingDemoWorld=null;pendingDemoLabel=null;pendingDemoFocusTile=-1;pendingDemoHazard=FlatHazardKind.None;pendingDemoLiveWeather=false;pendingDemoPlan=null;
            seedOnInstall=false;
            FlatGenerationProgress.Begin("正在恢复原世界地表…",FlatWorkerPolicy.GenerationWorkers);
            Install(savedSession.World);
            return savedSession==null||(stagedInstall!=null&&ReferenceEquals(stagedInstall.World,savedSession.World));
        }
        void CompleteIsolatedDemoInstall(WorldData installed)
        {
            if(pendingDemoWorld!=null&&ReferenceEquals(installed,pendingDemoWorld))
            {
                int focusTile=pendingDemoFocusTile;
                var autoHazard=pendingDemoHazard;
                bool liveWeather=pendingDemoLiveWeather;
                var plan=pendingDemoPlan;
                activeDemoLabel=string.IsNullOrWhiteSpace(pendingDemoLabel)?"地球气象灾害演示":pendingDemoLabel;
                ActiveDemoScenarioPlan=plan;
                pendingDemoWorld=null;pendingDemoLabel=null;pendingDemoFocusTile=-1;pendingDemoHazard=FlatHazardKind.None;pendingDemoLiveWeather=false;pendingDemoPlan=null;
                if(liveWeather)
                {
                    paused=false;
                    if(cloudToggle!=null)cloudToggle.SetValueWithoutNotify(true);
                }
                if(autoHazard!=FlatHazardKind.None&&map&&map.LocalWater)
                {
                    int hzTile=liveWeather
                        ?map.LocalWater.StartLiveStormHazard(focusTile,CalendarDay)
                        :map.LocalWater.StartHazard(autoHazard,focusTile,liveWeather:false);
                    if(hzTile>=0)focusTile=hzTile;
                }
                if(focusTile>=0&&focusTile<World.Count&&navigation&&map)
                {
                    selected=focusTile;map.Select(focusTile);
                    ChooseLayer(MapLayer.Natural);
                    if(navigation.IsAtlas)navigation.GoGlobe(CalendarDay);
                    navigation.Focus(focusTile,CalendarDay);
                    navigation.SyncMaterials();
                }
                if(returnOriginalButton!=null)returnOriginalButton.EnableInClassList("is-hidden",!IsDemoWorldActive);
                UpdateHUD();
                string summary=plan.HasValue?(" · "+plan.Value.FormatSummary()):string.Empty;
                SetStatus("已进入隔离演示「"+activeDemoLabel+"」（同一日历自然演进，原局时间与存档均受保护，点击「返回原局」可随时恢复）"+summary);
                return;
            }
            if(savedSession!=null&&ReferenceEquals(installed,savedSession.World))
            {
                var snap=savedSession;
                savedSession=null;activeDemoLabel=null;ActiveDemoScenarioPlan=null;
                pendingDemoWorld=null;pendingDemoLabel=null;pendingDemoFocusTile=-1;pendingDemoHazard=FlatHazardKind.None;pendingDemoLiveWeather=false;pendingDemoPlan=null;
                paused=snap.WasPaused;
                speed=snap.Speed;
                selected=snap.Selected;
                activeNation=snap.ActiveNation;
                if(cloudToggle!=null)cloudToggle.SetValueWithoutNotify(snap.WasClouds);
                ChooseLayer(snap.Layer);
                if(map&&selected>=0)map.Select(selected);
                if(navigation)
                {
                    if(snap.WasFlat)
                    {
                        int x=Mathf.Clamp((int)snap.CenterTile.x,0,World.Width-1);
                        int y=Mathf.Clamp((int)snap.CenterTile.y,0,World.Height-1);
                        navigation.Focus(y*World.Width+x,CalendarDay);
                    }
                    else navigation.Home(CalendarDay);
                    navigation.Tick(0,CalendarDay);
                    navigation.SyncMaterials();
                }
                if(returnOriginalButton!=null)returnOriginalButton.EnableInClassList("is-hidden",true);
                UpdateHUD();
                SetStatus("已返回原局，原日历时间与世界状态保持完整。");
            }
        }
        void RecoverDemoIsolationOnAsyncAbort()
        {
            bool abortedInitialEntry=savedSession!=null&&ReferenceEquals(World,savedSession.World);
            pendingDemoWorld=null;pendingDemoLabel=null;pendingDemoFocusTile=-1;pendingDemoHazard=FlatHazardKind.None;pendingDemoLiveWeather=false;pendingDemoPlan=null;
            if(abortedInitialEntry){savedSession=null;activeDemoLabel=null;ActiveDemoScenarioPlan=null;}
            // When still on a demo world (!ReferenceEquals(World, savedSession.World)), preserve savedSession & return button!
            if(returnOriginalButton!=null)returnOriginalButton.EnableInClassList("is-hidden",!IsDemoWorldActive);
        }
        void ShowTab(string selectedTab)
        {
            foreach(string name in tabNames)
            {
                root.Q("panel"+name).EnableInClassList("is-hidden",name!=selectedTab);
                root.Q<Button>("tab"+name).EnableInClassList("active-tab",name==selectedTab);
            }
        }
        void ChooseLayer(MapLayer layer) { layerField.index=(int)layer; }
        static bool MapWeatherVisible(FlatMapRenderer surface) => surface.VisibleLayer != MapLayer.Nations && !surface.ShowsCk3Atlas;
        bool ShowMapWeather => MapWeatherVisible(map);
        bool WeatherCloudsVisible(FlatMapRenderer surface) => cloudToggle != null && cloudToggle.value && MapWeatherVisible(surface);
        bool ShowWeatherClouds => WeatherCloudsVisible(map);
        void BindSky(Material target,Vector3 sun)
        {
            // At the local-map endpoint the HP radial cache represents overhead
            // clouds while the globe endpoint keeps the full 3D HP ray marcher.
            // The map is below the cloud shell: show its projected translucent
            // shadow, not a gray overhead cloud sprite pasted onto the ground.
            map.Sky.Bind(target,sun,ShowWeatherClouds,ShowWeatherClouds,!map.ShowsCk3Atlas,true,ShowMapWeather,ShowMapWeather,true,0);
            if(globe&&globe.Snapshot!=null)OrbisNightLighting.Bind(target,globe.Snapshot.settings,sun,CalendarDay);
            target.SetFloat("_FlatNightAdaptation",navigation?Mathf.SmoothStep(0,1,navigation.Morph):1);
        }
        void FocusRiver(bool confluence)
        {
            if(World==null||Busy||!navigation)return;
            for(int offset=1;offset<=World.Count;offset++)
            {
                int i=(Math.Max(-1,selected)+offset)%World.Count,parent=World.Downstream[i];
                if(World.Water[i]!=WaterKind.River)continue;
                int inlets=0;
                if(confluence)
                {
                    int x=i%World.Width,y=i/World.Width;
                    for(int row=Math.Max(0,y-1);row<=Math.Min(World.Height-1,y+1);row++)
                    for(int dx=-1;dx<=1;dx++)
                    {
                        int n=World.Index(x+dx,row);
                        if(World.Downstream[n]==i&&World.Water[n]==WaterKind.River)inlets++;
                    }
                    if(y==0||y==World.Height-1)
                    {
                        int n=World.Index(x+World.Width/2,y);
                        if(World.Downstream[n]==i&&World.Water[n]==WaterKind.River)inlets++;
                    }
                    if(inlets<2)continue;
                }
                else if(parent<0||!FlatTerrainAnalysis.Ocean(World.Water[parent]))continue;
                selected=i;toolField.index=0;map.Select(i);ChooseLayer(MapLayer.Natural);Focus();UpdateHUD();
                SetStatus(confluence?inlets+" 条河道在此汇合。":"河水在此入海。全图共有 "+World.Facts.MouthCount+" 处入海口。");return;
            }
            SetStatus(confluence?"当前世界没有两条河道相汇的地点。":"当前世界没有河流入海口。");
        }
        bool Ready()
        {if(World==null||Busy){SetStatus("世界数据正在生成或重建；完成后才能修改。 ");return false;}if(!navigation||!navigation.IsFlat){SetStatus("请展开到二维地图后操作文明和地形。 ");return false;}return true;}
        void SetStatus(string text) { status=text;if(notice!=null)notice.text=text;UpdateLoadingCover(); }
        void UpdateLoadingCover()
        {
            if(loadingCover==null)return;
            bool show=!screenshotMode&&(World==null||pending!=null||stagedInstall!=null);
            loadingCover.EnableInClassList("is-hidden",!show);
            if(!show)return;
            FlatGenerationProgress.Snapshot(out float progress,out string stageText,out double elapsedSec,out int workers);
            float pct;
            string titleText;
            string detailText;
            if(stagedInstall!=null)
            {
                titleText="正在预热完整地表…";
                bool surfaceReady=stagedInstall.Map.InitialSurfaceReady;
                pct=90f+(surfaceReady?5f:0f)+(stagedInstall.SkyReady?4f:0f);
                detailText=!surfaceReady?"正在上传地形纹理和河网…":
                    !stagedInstall.SkyReady?"正在准备首帧云层…":"正在编译完整地表着色器…";
            }
            else
            {
                titleText="正在生成世界…";
                pct=Mathf.Clamp(progress*100f,2f,89f);
                detailText=!string.IsNullOrWhiteSpace(stageText)?stageText:(string.IsNullOrWhiteSpace(status)?"正在并行生成地形、水系与气候…":status);
            }
            if(loadingTitle!=null)loadingTitle.text=titleText;
            if(loadingDetail!=null)loadingDetail.text=detailText;
            if(loadingProgressFill!=null)loadingProgressFill.style.width=Length.Percent(pct);
            if(loadingProgressMeta!=null)
                loadingProgressMeta.text=stagedInstall!=null
                    ? $"{Mathf.RoundToInt(pct)}% · 已用时 {elapsedSec:F1}s"
                    : $"{Mathf.RoundToInt(pct)}% · {Math.Max(1,workers)} 线程并行 · 已用时 {elapsedSec:F1}s";
        }
        void DisposeStagedInstall()
        {
            if(stagedInstall==null)return;
            var s=stagedInstall;stagedInstall=null;
            if(s.MapObject){s.MapObject.SetActive(false);Destroy(s.MapObject);}
            UpdateLoadingCover();
        }
        void CancelPending()
        {
            DisposeStagedInstall();
            var task=pending;var old=cancellation;pending=null;cancellation=null;
            FlatGenerationProgress.End();
            if(old==null)return;old.Cancel();
            if(task==null){old.Dispose();return;}
            task.ContinueWith(t=>{if(t.IsFaulted){var observed=t.Exception;}old.Dispose();},TaskScheduler.Default);
        }
        void Queue(Func<CancellationToken,WorldData> operation,string text,bool seed=false,bool continueLoading=false)
        {
            if(toolField?.value==SeaRouteToolName)ResetSeaRoute();
            continueLoading &= FlatGenerationProgress.IsActive;
            CancelPending();cancellation=new CancellationTokenSource();var token=cancellation.Token;seedOnInstall=seed;
            FlatGenerationProgress.Begin(text,FlatWorkerPolicy.GenerationWorkers,continueLoading);
            pending=Task.Run(async ()=>
            {
                // A cancelled large build may still be unwinding a terrain or I/O pass.
                await worldWorker.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    token.ThrowIfCancellationRequested();
                    WorldData w=operation(token);
                    token.ThrowIfCancellationRequested();
                    FlatGenerationProgress.Report(0.89f,"正在校验世界数据完整性与地形统计…");
                    FlatSave.Validate(w);
                    if(w.Facts==null)FlatTerrainAnalysis.Build(w,token,false);
                    return w;
                }
                finally{worldWorker.Release();}
            },token);
            SetStatus(text);
        }
        void Generate() => GenerateWorld((TerrainPreset)presetField.index, null);
        void GenerateWorld(TerrainPreset preset, EmpireCraft.Core.WorldMapEra roadScenario)
        {
            if(IsDemoWorldActive){SetStatus("演示模式已与原局隔离，请先点击「返回原局」再生成新世界。");return;}
            int width=playerWidths[sizeField.index];
            string seed=seedField.value.Trim();
            byte[] earthHeights=null, geographicWater=null, geographicRivers=null;
            string statusText="生成板块地形、火山、侵蚀河谷、湖泊、河网和气候…";
            if(preset==TerrainPreset.Earth)
            {
                // Access Unity resources here. The worker receives only immutable sample bytes.
                var asset=Resources.Load<TextAsset>("ORBIS/FlatWorld/Earth"+width);
                var water=Resources.Load<TextAsset>("ORBIS/FlatWorld/EarthWater"+width);
                var rivers=Resources.Load<TextAsset>("ORBIS/FlatWorld/EarthRivers");
                if(!asset || !water || !rivers){SetStatus("无法加载 "+width+" × "+width/2+" 的内置地球高程、海湖和河道资料。");return;}
                earthHeights=asset.bytes;
                geographicWater=water.bytes;
                geographicRivers=rivers.bytes;
                var earthProvinces=Resources.Load<TextAsset>(EarthProvinceTemplate.ResourcePath);
                if(earthProvinces)EarthProvinceTemplate.EnsureLoaded(earthProvinces.bytes);
                statusText="载入地球陆地和海床高程，生成河湖、气候与初始文明…";
            }
            var climate=activePlanetConfig!=null&&!activePlanetConfig.IsStandardModernEarth?activePlanetConfig.Clone():null;
            Queue(c=>{
                var world=FlatGenerator.Generate(width,width/2,seed,preset,c,earthHeights,geographicWater,geographicRivers,climate);
                if(roadScenario!=null)roadScenarios.Add(world,roadScenario);
                return world;
            },statusText,true);
#if UNITY_EDITOR
            // On a cache miss let Unity compile the usual river variant alongside world generation.
            if(UnityEditor.EditorSettings.asyncShaderCompilation && layerField.index==(int)MapLayer.Natural)
            {
                var probe=GetSurfaceProbe();
                probe.shaderKeywords=new[]{"ORBIS_INSTANCE_FOREST",preset==TerrainPreset.Earth?"ORBIS_RIVER_VECTORS":"ORBIS_RIVER_RASTER"};
                FlatShaderPreview.WarmPassAsync(probe,surfacePass,depthPass);
            }
#endif
        }
        void Install(WorldData world)
        {
            // Save files own their terrain and monthly normals. Attach the survey for
            // subsequent edits/rebuilds, including for Earth worlds saved by older players.
            if(world.Preset==TerrainPreset.Earth && world.WaterReference==null)
            {
                var dem=Resources.Load<TextAsset>("ORBIS/FlatWorld/Earth"+world.Width);
                var water=Resources.Load<TextAsset>("ORBIS/FlatWorld/EarthWater"+world.Width);
                var rivers=Resources.Load<TextAsset>("ORBIS/FlatWorld/EarthRivers");
                if(dem && water && rivers)
                {
                    byte[] heights=dem.bytes,basins=water.bytes,lines=rivers.bytes;
                    Queue(c=>{FlatEarthRiverReference.Restore(world,heights,basins,lines,c);return world;},
                        "恢复地球存档的河道与海湖资料…",seedOnInstall,continueLoading:true);
                    return;
                }
                if(dem && water)world.WaterReference=FlatWaterReference.Read(world.Width,dem.bytes,water.bytes,world.UsesSurveyedLakeBeds,world.UsesSurveyedStraits,world.UsesGlobalStraits);
            }
            if(PrepareGeographicSurface(world))return;
            DisposeStagedInstall();
            MapLayer targetLayer=(MapLayer)Mathf.Clamp(layerField.index,0,layerField.choices.Count-1);
            if(pendingDemoWorld!=null&&ReferenceEquals(world,pendingDemoWorld))targetLayer=MapLayer.Natural;
            else if(savedSession!=null&&ReferenceEquals(world,savedSession.World))targetLayer=savedSession.Layer;
            var nextObject=new GameObject("Authoritative 2D map / render-data provider");nextObject.transform.SetParent(transform,false);
            var next=nextObject.AddComponent<FlatMapRenderer>();
            try
            {
                next.Initialize(world);next.GetComponent<MeshRenderer>().enabled=false;
                next.Material.EnableKeyword("ORBIS_INSTANCE_FOREST");
                next.SetLayer(targetLayer);
                next.SetClimateYearOffset(climateYearField.index);
                next.CompleteLayerWarmup();
                next.Configure(gridToggle.value,16f,(float)circulationClock);
                next.SetVegetationDay(world.Day);
            }
            catch
            {
                Destroy(nextObject);
                throw;
            }
            var staged=new StagedWorldInstall
            {
                World=world,MapObject=nextObject,Map=next,
                TargetLayer=targetLayer,SeedOnInstall=seedOnInstall,
                WasFlat=navigation&&navigation.IsFlat,
                PreviousCenter=navigation?navigation.CenterTile:Vector2.zero,
                PreviousWidth=World==null?world.Width:World.Width,
                PreviousHeight=World==null?world.Height:World.Height
            };
            // Keep the loading cover over the viewport until initial textures, river field,
            // sky cache and target surface shader pass are warm so Frame 0 never flashes ORBIS_PREVIEW.
            if(TryAdvanceStagedInstall(staged))
            {
                CommitStagedInstall(staged);
                return;
            }
            stagedInstall=staged;
            SetStatus("正在预热地表着色器与河网数据，就绪后自动显示完整地形…");
        }
        bool TryAdvanceStagedInstall(StagedWorldInstall staged)
        {
            staged.Map.Flush();
            staged.Map.CompleteLayerWarmup();
            staged.Map.Configure(gridToggle.value,16f,(float)circulationClock);
            staged.Map.SetVegetationDay(staged.World.Day);
            bool natural=FlatPalette.UsesNaturalScenery(staged.TargetLayer);
            bool skyNeeded=natural&&WeatherCloudsVisible(staged.Map);
            bool skyReady=!skyNeeded||staged.Map.Sky.Ready||staged.SkyWarmupTicks>=8;
            if(skyNeeded&&!staged.Map.Sky.Ready&&staged.SkyWarmupTicks<8)
            {
                staged.SkyWarmupTicks++;
                staged.Map.Sky.Tick(0,true,false,false,cloudQuality.index==0?512:1024,staged.World.Day,
                    new Vector2(staged.World.Width*.5f,staged.World.Height*.5f),false);
                skyReady=staged.Map.Sky.Ready||staged.SkyWarmupTicks>=8;
            }
            staged.SkyReady=skyReady;
            bool surfaceReady=staged.Map.InitialSurfaceReady;
#if UNITY_EDITOR
            // A new atlas briefly has no river keyword. Only compile the variant the first draw uses.
            if(surfaceReady)
            {
                var probe=GetSurfaceProbe();
                probe.CopyPropertiesFromMaterial(staged.Map.Material);
                staged.ShaderReady=FlatShaderPreview.WarmPassAsync(probe,surfacePass,depthPass);
            }
#else
            staged.ShaderReady=true;
#endif
            return surfaceReady&&skyReady&&staged.ShaderReady;
        }
        void TickStagedInstall()
        {
            if(stagedInstall==null)return;
            try
            {
                if(TryAdvanceStagedInstall(stagedInstall))
                {
                    var ready=stagedInstall;stagedInstall=null;
                    CommitStagedInstall(ready);
                }
                else UpdateLoadingCover();
            }
            catch(Exception e)
            {
                DisposeStagedInstall();
                FlatGenerationProgress.End();
                RecoverDemoIsolationOnAsyncAbort();
                SetStatus("地表预热失败，保留原世界："+e.Message);
                Debug.LogException(e);
            }
        }
        void CommitStagedInstall(StagedWorldInstall staged)
        {
            var world=staged.World;var nextObject=staged.MapObject;var next=staged.Map;
            var simulation=new FlatSimulation(world);
            if(CoreEnabled)
            {
                for(int i=0;i<world.Count;i++)
                    if(world.Buildings[i]==Structure.Settlement)world.Buildings[i]=Structure.None;
            }
            else if(staged.SeedOnInstall)simulation.SeedNations(4);
            var navObject=new GameObject("Shared globe-to-scroll presentation");navObject.SetActive(false);navObject.transform.SetParent(transform,false);
            var nextNav=navObject.AddComponent<FlatScrollNavigator>();
            var nextWildlife=navObject.AddComponent<FlatWildlifePresenter>();
            var globeObject=new GameObject("Native atmosphere from the same 2D world");globeObject.SetActive(false);globeObject.transform.SetParent(transform,false);
            var nextGlobe=globeObject.AddComponent<FlatGlobePresenter>();
            try
            {
                nextNav.Initialize(world,viewCamera,next);
                nextGlobe.Initialize(world,viewCamera,next,true);nextGlobe.PrepareScroll();
                nextWildlife.Initialize(world,nextNav,next,viewCamera);
                var lens=viewCamera.GetComponent<OrbisCelestialLens>();if(!lens)lens=viewCamera.gameObject.AddComponent<OrbisCelestialLens>();
                if (rebuildSources.TryGetValue(world, out var source))
                {
                    var driver = EmpireCraft.Presentation.EmpireCoreDriver.Instance;
                    bool accepted = ReferenceEquals(World, source);
                    string reason = "重算期间地图已切换，已保留当前世界。";
                    if (accepted && CoreEnabled && driver) accepted = driver.TryInstallRebuiltTerrain(source, world, out reason);
                    rebuildSources.Remove(world);
                    if (!accepted)
                    {
                        DiscardPreparedView();
                        FlatGenerationProgress.End();
                        SetStatus(reason);
                        return;
                    }
                }
                lens.view=nextGlobe.View;lens.navigation=nextNav;
            }
            catch
            {
                DiscardPreparedView();
                throw;
            }

            void DiscardPreparedView()
            {
                foreach(var volume in viewCamera.GetComponents<OrbisAtmosphereRenderer>())
                    if(volume.view==nextGlobe.View){volume.enabled=false;Destroy(volume);}
                nextObject.SetActive(false);Destroy(nextObject);Destroy(navObject);Destroy(globeObject);
                if(navigation)SyncInitialPresentation();
            }
            DisposeTownLayer();
            trees?.Dispose(); trees=null;
            DestroyGlobe();if(navigation){navigation.gameObject.SetActive(false);Destroy(navigation.gameObject);}
            if(map){if(map.LocalWater)map.LocalWater.ClearHazard();map.gameObject.SetActive(false);Destroy(map.gameObject);}route=new int[0];
            if(next.LocalWater&&hazardLiveWeatherToggle!=null)next.LocalWater.AutoWeatherEvents=hazardLiveWeatherToggle.value;
            naturalLabels?.Reset();
            ResetNaturalAtlas();
            if (districtWorld != null && !ReferenceEquals(World, world)) ReleaseThemeSurface();
            DeselectEmpireRoadTool();
            World=world;Simulation=simulation;simulationStep=simulation.Step;map=next;navigation=nextNav;globe=nextGlobe;wildlife=nextWildlife;solarClock.Reset();
            // Keep the provider active so Unity releases its native/GPU caches on destruction.
            // The shared lattice owns the visible terrain, and the provider's quad stays hidden.
            navObject.SetActive(true);globeObject.SetActive(true);
            trees=new FlatTreePresenter(navObject.transform,world,nextNav,viewCamera);
            if(hudGlobeSpinLocked)navigation.SetGlobeSpinLocked(true,CalendarDay);
            FlatGenerationProgress.End();
            selected=-1;editPickValid=false;activeNation=world.Nations.Count>0?0:-1;globeMode=true;lastClimatePeriod=(int)Math.Floor(world.Day/30);
            seedField.SetValueWithoutNotify(world.Seed);presetField.SetValueWithoutNotify(presetField.choices[(int)world.Preset]);
            int sizeIndex=Array.IndexOf(playerWidths,world.Width);
            if(sizeIndex>=0)sizeField.SetValueWithoutNotify(sizeField.choices[sizeIndex]);
            if(staged.WasFlat)
            {
                int x=Mathf.Clamp((int)(staged.PreviousCenter.x/staged.PreviousWidth*world.Width),0,world.Width-1);
                int y=Mathf.Clamp((int)(staged.PreviousCenter.y/staged.PreviousHeight*world.Height),0,world.Height-1);
                navigation.Focus(y*world.Width+x,CalendarDay);
            }
            if(root.focusController?.focusedElement==null)viewport.Focus();
            SetStatus("世界就绪。滚轮放大进入局部地表，在「观察 → 人文 → 文明版图」查看各国疆域。");
            CompleteIsolatedDemoInstall(world);
            SyncInitialPresentation();
        }
        void SyncInitialPresentation()
        {
            if(World==null||!map||!navigation)return;
            map.Material.SetFloat("_ShowContours",contourToggle.value?1f:0f);
            map.CompleteLayerWarmup();
            UpdateViewportRect();
            navigation.Tick(0,CalendarDay);
            globeMode=!navigation.IsFlat;pixelsPerTile=navigation.PixelsPerTile;pan=navigation.CenterTile;
            map.Configure(gridToggle.value,pixelsPerTile,(float)circulationClock);
            map.SetVegetationDay(CalendarDay);
            bool natural=FlatPalette.UsesNaturalScenery(map.VisibleLayer);
            bool skyNeeded=natural&&ShowWeatherClouds;
            for(int s=0;s<5&&skyNeeded&&!map.Sky.Ready;s++)
                map.Sky.Tick(0,true,false,false,cloudQuality.index==0?512:1024,CalendarDay,pan,navigation.Morph>.5f);
            Vector3 sun=map.Sky.Sun(180f,CalendarDay,true);
            bool waterView=natural||map.VisibleLayer==MapLayer.Water;
            if(hazardLiveWeatherToggle!=null)map.LocalWater.AutoWeatherEvents=hazardLiveWeatherToggle.value;
            bool flatWaterVisible=navigation.IsFlat&&waterView&&(pixelsPerTile>=6f||map.LocalWater.HasActiveHazard);
            map.LocalWater.Tick(0,pan.x,pan.y,flatWaterVisible,false,CalendarDay);
            BindSky(map.Material,sun);navigation.SyncMaterials();
            if(wildlife)wildlife.Tick(0,CalendarDay,sun,natural,0);
            if(globe)
            {
                globe.Snapshot.settings.cloudQuality=Mathf.Clamp(cloudQuality.index,0,2);
                globe.TickScroll(0,visualClock,CalendarDay,navigation.DisplaySpin,navigation.Morph,
                    ShowWeatherClouds,true,true,ShowWeatherClouds,sun,natural);
            }
            minimap.Bind(navigation,map);
            if(!screenshotMode)minimap.Tick(viewCamera,townDemo ? townDemo.Streets : null);
            UpdateNaturalGeographyLabels();
            UpdateLoadingCover();
            UpdateHUD();
        }
        static readonly Unity.Profiling.ProfilerMarker measureWorld=new("ORBIS.World.Update");
        static readonly Unity.Profiling.ProfilerMarker measureClock=new("ORBIS.World.Clock");
        static readonly Unity.Profiling.ProfilerMarker measureMap=new("ORBIS.World.Map");
        static readonly Unity.Profiling.ProfilerMarker measureMini=new("ORBIS.World.Mini");
        static readonly Unity.Profiling.ProfilerMarker measureSky=new("ORBIS.World.Sky");
        static readonly Unity.Profiling.ProfilerMarker measureWater=new("ORBIS.World.Water");
        static readonly Unity.Profiling.ProfilerMarker measureMaterial=new("ORBIS.World.Material");
        static readonly Unity.Profiling.ProfilerMarker measureWildlife=new("ORBIS.World.Wildlife");
        static readonly Unity.Profiling.ProfilerMarker measureGlobe=new("ORBIS.World.Globe");
        static readonly Unity.Profiling.ProfilerMarker measureBorders=new("ORBIS.World.Borders");
        static readonly Unity.Profiling.ProfilerMarker measureHud=new("ORBIS.World.Hud");

        void Update()
        {
            using var zone=measureWorld.Auto();
            if(pending!=null&&!pending.IsCompleted)UpdateLoadingCover();
            if(pending!=null&&pending.IsCompleted)
            {
                var completed=pending;pending=null;var source=cancellation;cancellation=null;
                try{Install(completed.GetAwaiter().GetResult());}catch(OperationCanceledException){FlatGenerationProgress.End();RecoverDemoIsolationOnAsyncAbort();SetStatus("已取消，保留原世界。");}catch(Exception e){FlatGenerationProgress.End();RecoverDemoIsolationOnAsyncAbort();SetStatus("操作失败，保留原世界："+e.Message);Debug.LogException(e);}finally{source?.Dispose();}
            }
            TickStagedInstall();
            if(World==null||!navigation)return;
            PublishSeaRoute();
            if(ClimateStatisticsPanel!=null && ClimateStatisticsPanel.IsOpen) ClimateStatisticsPanel.Tick(World,World.Day);
            float realDt=Mathf.Max(0,Time.unscaledDeltaTime),dt=Mathf.Min(realDt,.10f);bool animate=!paused&&!Busy;
            using (measureClock.Auto())
                solarClock.Advance(realDt,speed,CalendarSecondsPerDay,!animate,simulationStep);
            int period=(int)Math.Floor(World.Day/30);
            if(period!=lastClimatePeriod)
            {
                lastClimatePeriod=period;
                var layer=map.Layer;
                if(layer==MapLayer.Temperature||layer==MapLayer.Rain||
                    (layer>=MapLayer.SurfaceWinds&&layer<=MapLayer.RelativeHumidity)||
                    (layer>=MapLayer.ExoConvectiveRain&&layer<=MapLayer.ExoStormPotential))
                    World.MarkAllDirty();
            }
            using (measureMap.Auto())
            {
                map.Flush();if(animate)visualClock+=dt;if(!Busy)circulationClock+=dt;
            }
            UpdateViewportRect();
            navigation.EditingTerrain=paintingTerrain || toolField!=null && toolField.index==3;
            navigation.FineStreetQuality=cloudQuality.index==2;
            navigation.IsPointerDragging=dragging&&!paintingTerrain&&!paintingRoad;
            if(pendingDragDelta.sqrMagnitude>0f)
            {
                navigation.Drag(pendingDragDelta);
                pendingDragDelta=Vector2.zero;
            }
            navigation.Tick(dt,CalendarDay);
            UpdateLocalEditTarget();
            using (measureMini.Auto())
            {
                if(!screenshotMode)minimap.Tick(viewCamera,townDemo ? townDemo.Streets : null);
                UpdateNaturalGeographyLabels();
            }
            globeMode=!navigation.IsFlat;pixelsPerTile=navigation.PixelsPerTile;pan=navigation.CenterTile;
            map.Configure(gridToggle.value,pixelsPerTile,(float)circulationClock);
            map.SetVegetationDay(CalendarDay);
            bool natural=FlatPalette.UsesNaturalScenery(map.VisibleLayer);
            bool skyNeeded=natural&&ShowWeatherClouds;
            using (measureSky.Auto())
                map.Sky.Tick(dt,skyNeeded,animate,false,cloudQuality.index==0?512:1024,CalendarDay,pan,navigation.Morph>.5f);
            Vector3 sun=map.Sky.Sun(180f,CalendarDay,true);
            bool waterView=natural||map.VisibleLayer==MapLayer.Water;
            if(hazardLiveWeatherToggle!=null)map.LocalWater.AutoWeatherEvents=hazardLiveWeatherToggle.value;
            bool flatWaterVisible=navigation.IsFlat&&waterView&&(pixelsPerTile>=6f||map.LocalWater.HasActiveHazard);
            using (measureWater.Auto())
                map.LocalWater.Tick(dt,pan.x,pan.y,flatWaterVisible,animate,CalendarDay);
            using (measureMaterial.Auto())
            {
                BindSky(map.Material,sun);navigation.SyncMaterials();
            }
            using (measureWildlife.Auto())
                wildlife.Tick(animate?dt*speed:0,CalendarDay,sun,natural,animate?realDt:0);
            using (measureGlobe.Auto())
            {
                if(globe)globe.Snapshot.settings.cloudQuality=Mathf.Clamp(cloudQuality.index,0,2);
                if(globe)globe.TickScroll(animate?dt:0,visualClock,CalendarDay,navigation.DisplaySpin,navigation.Morph,
                    ShowWeatherClouds,true,true,ShowWeatherClouds,sun,natural);
            }
            bool listen=(animate || townDemo && townDemo.InExercise) && natural &&
                !navigation.IsAtlas && navigation.Morph>.025f &&
                navigation.ParchmentSceneryWeight>.02f && (!townDemo || !townDemo.SoundPaused);
            Sounds.BeginWorld(World,listen,townDemo ? townDemo.ActiveFieldBattle : null);
            TickTownLayer(dt, animate, natural, sun);
            Sounds.Landscape(navigation,map,sun,townDemo && townDemo.InStreets ? townDemo.Streets : null,
                ShowWeatherClouds,dt);
            if (map.SetSettlementDetail(townDemo && (townDemo.DetailView != null || townDemo.InStreets)))
            {
                navigation.SyncMaterials();
                SyncAW3Visibility();
            }
            // Project territory names with the camera pose used to draw this frame.
            SyncEarthAutoZoomDivision();
            if (Aw3VisibleCountryLabels > 0 || (aw3MapLabelsEnabled && map.ShowsPoliticalTerrain)) UpdateAW3MapLabels();
            // These pins are selection feedback. Keep them independent of the country title toggle.
            if (districtSelection != null || districtMarks?.Count > 0)
                UpdateDistrictMarks(!Busy && !screenshotMode && parchmentVisible ? CoreHere() : null);
            using (measureBorders.Auto())
            {
                SyncMapGrade();
                UpdateEmpireRoadMap();
            }
            // The street pass has already projected forest geometry and grass
            // during this tick. The ordinary terrain pass owns them elsewhere.
            if (!townDemo || !townDemo.InStreets) trees?.Tick(natural);
            using (measureHud.Auto())
            {
                hudAge+=dt;if(hudAge>.25f){hudAge=0;UpdateHUD();}
            }
        }

        void UpdateNaturalGeographyLabels()
        {
            if (naturalLabels == null) return;
            bool onNaturalAtlas = map.Layer == MapLayer.NaturalGeography && map.VisibleLayer == MapLayer.NaturalGeography;
            bool onParchmentTerrain = map.ShowsCk3Atlas && map.Layer == MapLayer.Ck3Atlas &&
                                      parchmentTheme == EmpireCraft.Core.ParchmentTheme.Terrain && aw3MapLabelsEnabled && !screenshotMode;
            bool active = !Busy && map && navigation && viewCamera && (onNaturalAtlas || onParchmentTerrain);
            if (active && GetNaturalAtlas() is INaturalAtlas atlas)
                naturalLabels.Update(atlas, World, navigation, viewCamera);
            else
                naturalLabels.Hide();
        }

        void UpdateMapCamera()
        {
            if(World==null||!map||!navigation)return;
            UpdateViewportRect();navigation.Tick(0,CalendarDay);pixelsPerTile=navigation.PixelsPerTile;pan=navigation.CenterTile;
            map.Configure(gridToggle.value,pixelsPerTile,(float)circulationClock);
        }
        void UpdateViewportRect()
        {
            if(screenshotMode){navigation.SetViewport(new Rect(0,0,Screen.width,Screen.height));return;}
            Rect r=viewport.worldBound;
            if(!FMath.Finite(r.xMin)||!FMath.Finite(r.yMin)||!FMath.Finite(r.width)||!FMath.Finite(r.height)||r.width<=1||r.height<=1)return;
            Vector3 lower=ScreenPoint(new Vector2(r.xMin,r.yMax)),upper=ScreenPoint(new Vector2(r.xMax,r.yMin));
            float xMin=Mathf.Clamp(lower.x,0,Screen.width),xMax=Mathf.Clamp(upper.x,0,Screen.width);
            float yMin=Mathf.Clamp(lower.y,0,Screen.height),yMax=Mathf.Clamp(upper.y,0,Screen.height);
            navigation.SetViewport(Rect.MinMaxRect(xMin,yMin,xMax,yMax));
        }
        void OpenAtlas()
        {
            if(World==null||Busy||!navigation)return;
            navigation.OpenAtlas(CalendarDay);viewport.Focus();UpdateHUD();SetStatus("已展开全球地图：滚轮放大进入局部地表，M 返回之前的视图。");
        }
        // The unfolded world map: opens it, or returns to the globe or surface view it was opened from.
        void ToggleAtlas()
        {
            if(World==null||Busy||!navigation)return;
            navigation.ToggleStrategic(CalendarDay);viewport.Focus();UpdateHUD();
            SetStatus(navigation.IsAtlas?"已展开全球地图：滚轮放大进入局部地表，M 返回之前的视图。":"已返回展开前的视图。");
        }
        public void ShowClimateStatistics(FlatBiomeStatistics biomeReferences=null)
        {
            if(World==null||Busy){SetStatus("世界就绪后可以打开气候统计图集。");return;}
            DeselectEmpireRoadTool();
            if(ClimateStatisticsPanel==null)ClimateStatisticsPanel=new FlatClimateStatisticsPanel(root);
            ClimateStatisticsPanel.Open(World,World.Day,selected,biomeReferences);
        }
        Vector3 ScreenPoint(Vector2 panelPoint)
        {
            float rootWidth=root.resolvedStyle.width,rootHeight=root.resolvedStyle.height;
            if(!FMath.Finite(rootWidth)||rootWidth<1)rootWidth=Mathf.Max(1,Screen.width);
            if(!FMath.Finite(rootHeight)||rootHeight<1)rootHeight=Mathf.Max(1,Screen.height);
            Vector2 p=root.WorldToLocal(panelPoint);
            return new Vector3(p.x/rootWidth*Screen.width,(1-p.y/rootHeight)*Screen.height,10);
        }
        void Zoom(float wheel,Vector2 position)
        {
            if(World==null||!navigation)return;
            Vector2 screen=ScreenPoint(position);
            if(townDemo)townDemo.BeforeWheel(screen,wheel);
            navigation.Wheel(wheel,screen,CalendarDay);
        }
        void UpdateLocalEditTarget()
        {
            int tool=toolField.index;
            bool hasFootprint=(tool>=1&&tool<=6)||IsEmpireRoadBrush(tool);
            if(!hasFootprint||!navigation.IsFlat||navigation.IsAtlas)
            {
                map.SetLocalTarget(selected,default);editPickValid=false;return;
            }
            if(!pointerOnTerrain||(dragging&&!paintingTerrain&&!paintingRoad)||Busy||screenshotMode||ClimateStatisticsPanel!=null&&ClimateStatisticsPanel.IsOpen||
               (!paintingTerrain&&root.panel.Pick(editPointer)!=viewport))
            {
                map.SetLocalTarget(-1,default);editPickValid=false;return;
            }
            Vector2 screen=ScreenPoint(editPointer);
            var view=viewCamera.projectionMatrix*viewCamera.worldToCameraMatrix;
            var rect=viewCamera.pixelRect;
            if(!editPickValid||screen!=lastEditScreen||!view.Equals(lastEditView)||rect!=lastEditViewport||World.EffectiveTerrainRevision!=editRevision)
            {
                editHit=navigation.Pick(screen);lastEditScreen=screen;lastEditView=view;lastEditViewport=rect;
                editRevision=World.EffectiveTerrainRevision;editPickValid=true;
            }
            var footprint=tool==3&&activeBrushMode!=FlatBrushMode.SetHeight
                ?SculptPreviewFootprint(World,editHit,brushField.index)
                :EditFootprint(World,editHit,tool,brushField.index);
            map.SetLocalTarget(editHit,footprint);
        }
        static RectInt SculptPreviewFootprint(WorldData world,int tile,int brush)
        {
            if(tile<0||tile>=world.Count)return default;
            int x=tile%world.Width,y=tile/world.Width;
            int radius=brush==0?1:brush==1?2:brush==2?2:5;
            int low=Math.Max(0,y-radius),high=Math.Min(world.Height,y+radius+1);
            return new RectInt(x-radius,low,2*radius+1,high-low);
        }
        public static RectInt EditFootprint(WorldData world,int tile,int tool,int brush)
        {
            bool sizedBrush=tool==3||IsEmpireRoadBrush(tool);
            if(tile<0||tile>=world.Count||!sizedBrush&&(tool<1||tool>6))return default;
            int x=tile%world.Width,y=tile/world.Width;
            if(sizedBrush&&brush==1)
            {
                int first=world.ZoneTile(world.ZoneOf(tile),0);
                return new RectInt(first%world.Width,first/world.Width,4,4);
            }
            int radius=sizedBrush?(brush==2?1:brush==3?4:0):0;
            int low=Math.Max(0,y-radius),high=Math.Min(world.Height,y+radius+1);
            // X stays unwrapped for a continuous footprint across the date line. World.Index wraps on write.
            return new RectInt(x-radius,low,2*radius+1,high-low);
        }
        void Pick(Vector2 position)
        {
            if(World==null||Busy||!navigation)return;
            if(townDemo && !map.ShowsCk3Atlas && toolField.index==0 && corePower==CorePower.None && townDemo.Pick(ScreenPoint(position)))
            {
                Sounds.Play(WorldCue.Confirm,.25f);
                return;
            }
            if(!navigation.TryGetPlanetLocation(ScreenPoint(position),out var location))
            {
                if(map.ShowsCk3Atlas && toolField.index==0 && corePower==CorePower.None) ClearParchmentSelection();
                return;
            }
            if(toolField.value==SeaRouteToolName)
            {
                PickSeaPoint(location);
                return;
            }
            int hit=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(location)*World.Width,
                Math.Min(World.Height-.0001,PlanetCoordinateSystem.MapV(location)*World.Height),World.Width,World.Height);
            if(hit<0)return;
            selected=hit;map.Select(hit,location);
            if(toolField.index==0 && corePower==CorePower.None)Sounds.Play(WorldCue.Select,.18f);
            if(EmpireRoadToolActive)
            {
                if(toolField.index==RoadConnectTool)PickRoadCity(hit);
                return;
            }
            // EmpireCraft god powers (外交、停战、称帝、立君) take the click while one is chosen.
            if(CorePowerPick(hit)){UpdateHUD();return;}
            if(toolField.value==HuntToolName)
            {
                HuntOrGather(ScreenPoint(position),location,hit);
                return;
            }
            if(toolField.value==LumberToolName)
            {
                if(trees!=null && trees.TryPick(ScreenPoint(position),out var tree)) HarvestPickedTree(tree,false);
                else if(trees==null || !trees.CanPickIndividuals) TryChopWoodAtTile(hit);
                else SetStatus("点击要采伐的树木。");
                return;
            }
            var water=WaterAtLocation(location);
            if(map.ShowsCk3Atlas && toolField.index==0 && corePower==CorePower.None)
                PickParchment(hit,water,position,location);
            bool matches=SameSurface(water,World.Water[hit]);
            if(matches&&World.Owner[hit]>=0)activeNation=World.Owner[hit];
            if(!navigation.IsFlat){UpdateHUD();return;}
            if(!matches&&toolField.index!=0&&toolField.index!=3)
            {
                if(toolField.index==7)navigation.SetRoute(Array.Empty<int>());
                SetStatus("这里的精细岸线与所属模拟格的地表不同。建设和陆路终点需要相符的模拟格。");
                UpdateHUD();return;
            }
            try
            {
                switch(toolField.index)
                {
                    case 1:int id=Simulation.Found(selected);if(id>=0){activeNation=id;SetStatus("已建立文明，首都人口 500 人。");}else SetStatus("此地无法立国，请选择无主省块中的宜居陆地。");break;
                    case 2:SetStatus(Simulation.Annex(selected,activeNation)?"已将相邻自然省块纳入领土，并迁移部分人口。":"扩张需要陆路接壤的无主自然省块和 60 粮食。先点击本国地块选择文明。");break;
                    case 3:Paint();break;
                    case 4:SetStatus(Simulation.Build(selected,Structure.Farm)?"农田已建立，将影响月度粮食产出。":"农田需要本国可居住地块和 15 粮食，不能覆盖聚落。");break;
                    case 5:SetStatus(Simulation.Build(selected,Structure.Road)?"道路已修建，将降低路径成本。":"道路需要本国地块和 15 粮食，不能覆盖聚落。");break;
                    case 6:SetStatus(Simulation.Build(selected,Structure.Bridge)?"桥梁已修建。":"桥梁仅允许本国河流/浅湖（深度≤100m），费用 40 粮食。");break;
                    case 7:ShowRoute();break;
                }
            }
            catch(Exception e){SetStatus(e.Message);Debug.LogException(e);}
            map.Flush();UpdateHUD();
        }
        void Paint()
        {
            if(!Ready()||selected<0)return;
            strokeEditedTiles=0;
            var res=ApplyTerrainBrushStroke(selected,selected,true);
            strokeEditedTiles+=res.ChangedTiles;
            FinishTerrainStrokeStatus();
        }
        void PaintAtScreen(Vector2 panelPosition,bool initialPress)
        {
            if(World==null||Busy||!navigation)return;
            if(!navigation.TryGetPlanetLocation(ScreenPoint(panelPosition),out var location))return;
            int hit=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(location)*World.Width,
                Math.Min(World.Height-.0001,PlanetCoordinateSystem.MapV(location)*World.Height),World.Width,World.Height);
            if(hit<0)return;
            if(!initialPress&&hit==lastBrushTile)return;
            int fromTile=initialPress||lastBrushTile<0?hit:lastBrushTile;
            lastBrushTile=hit;
            selected=hit;
            map?.Select(hit,location);
            var res=ApplyTerrainBrushStroke(fromTile,hit,initialPress);
            strokeEditedTiles+=res.ChangedTiles;
        }
        public FlatBrushStrokeResult ApplyTerrainBrushAtTile(int tile,FlatBrushMode? modeOverride=null)
        {
            if(World==null||Busy||tile<0||tile>=World.Count)return default;
            var prev=activeBrushMode;
            if(modeOverride.HasValue)activeBrushMode=modeOverride.Value;
            try
            {
                selected=tile;
                strokeEditedTiles=0;
                var res=ApplyTerrainBrushStroke(tile,tile,true);
                strokeEditedTiles=res.ChangedTiles;
                FinishTerrainStrokeStatus();
                return res;
            }
            finally { activeBrushMode=prev; }
        }
        Func<int, bool> protectCityCenter;
        bool IsOccupiedCityCenter(int tile)
        {
            if (EmpireCraft.Core.ProvinceSettlementSystem.OccupiedSite(CoreHere(),tile)) return true;
            int owner = World.Owner[tile];
            return owner >= 0 && World.Nations[owner].Capital == tile;
        }

        FlatBrushStrokeResult ApplyTerrainBrushStroke(int fromTile,int toTile,bool initialPress)
        {
            short meters=FlatLocalTerrainBrush.PresetMeters(heightField!=null?heightField.index:3);
            int brushIdx=brushField!=null?brushField.index:0;
            float strength=initialPress?1f:0.65f;
            var res=FlatLocalTerrainBrush.ApplyStroke(World,fromTile,toTile,brushIdx,activeBrushMode,meters,strength,protectCityCenter ??= IsOccupiedCityCenter);
            if (res.AnyChanged && World.NaturalProvinces != null)
            {
                var changed = World.NaturalProvinces.LastChangedTiles;
                var empire = CoreHere();
                if (empire != null) EmpireCraft.Core.WorldOps.ReconcileNaturalProvinceChanges(empire, changed, World.NaturalProvinces.LastLandMaskChanged);
                Simulation?.ReconcileProvinceEdit(changed);
                provinceSurface?.RecordEdit();
                if (parchmentVisible && parchmentTheme == EmpireCraft.Core.ParchmentTheme.NaturalProvinces) SyncCoreTerritory();
            }
            if(res.AnyChanged&&map!=null)
            {
                if(initialPress && Sounds)Sounds.Play(WorldCue.Hoe,.19f);
                map.FlushLocalTerrainEdit();
                editPickValid=false;
                if(navigation)
                {
                    navigation.Tick(0,CalendarDay);
                    UpdateLocalEditTarget();
                    navigation.SyncMaterials();
                }
                hudInfoSource=null;
                UpdateHUD();
            }
            return res;
        }
        void FinishTerrainStrokeStatus()
        {
            if(World==null||selected<0||selected>=World.Count)return;
            string modeLabel=FlatLocalTerrainBrush.ModeName(activeBrushMode);
            if(strokeEditedTiles>0)
            {
                short cur=World.Elevation[selected];
                SetStatus($"{modeLabel}已局部即时生效：更新 {strokeEditedTiles} 格（当前地块海拔 {cur} m，海岸/地貌/群系已实时刷新；如需重算全球长河与大气环流可点「重算」）。");
            }
            UpdateHUD();
            TickEmpireHud();
        }
        void ShowRoute()
        {
            if(!Ready()||selected<0||activeNation<0||!navigation)return;
            int capital=World.Nations[activeNation].Capital;
            var pathfinder=navigation.GetComponent<FlatPlanetPathfinder>();
            if(!pathfinder)pathfinder=navigation.gameObject.AddComponent<FlatPlanetPathfinder>();
            route=pathfinder.Find(World,capital,selected);
            navigation.SetRoute(route);
            SetStatus(route.Length==0?"未找到陆路；水域、地形或搜索预算阻断了路径。":"陆路路径："+route.Length+" 个 Tile。跨经线段按最短环绕方向显示；这仍是寻路预览。");
        }
        void ToggleMode()
        {
            if(World==null||!navigation)return;
            navigation.Toggle(CalendarDay);viewport.Focus();UpdateHUD();
            SetStatus(navigation.IsFlat?"已进入局部地表视图，Home 返回三维星球。":"已返回三维星球视图。");
        }
        void DestroyGlobe()
        {
            if(!globe)return;
            var oldView=globe.View;
            if(viewCamera)foreach(var volume in viewCamera.GetComponents<OrbisAtmosphereRenderer>())if(volume.view==oldView){volume.enabled=false;Destroy(volume);}
            globe.gameObject.SetActive(false);Destroy(globe.gameObject);globe=null;
        }
        void Home()
        {if(World!=null&&navigation)navigation.Home(CalendarDay);}
        void Focus()
        {
            if(World==null||!navigation)return;
            if(selected>=0&&map.SelectedLocation.HasValue)navigation.Focus(map.SelectedLocation.Value,CalendarDay);
            else if(selected>=0)navigation.Focus(selected,CalendarDay);
            else if(navigation.TryGetPlanetLocation(viewCamera.pixelRect.center,out var location))navigation.Focus(location,CalendarDay);
            else return;
            viewport.Focus();
        }
        void Save()
        {
            if(World==null||Busy)return;
            if(IsDemoWorldActive){SetStatus("演示模式已与原局隔离，禁止覆盖原局存档；请先点击「返回原局」。");return;}
            if(OpenSlotsForCoreWorld())return;
            solarClock.Flush(simulationStep);townDemo?.CaptureWork();FlatSave.WriteAtomic(SavePath,World);
            SetStatus("已保存世界与连续日历相位；前一份存档保留 .bak："+SavePath);
        }
        void Load()
        {
            if(IsDemoWorldActive){SetStatus("演示模式已与原局隔离，请先点击「返回原局」再读取原局存档。");return;}
            if(OpenSlotsForCoreWorld())return;
            string path=SavePath;
            Queue(c=>{c.ThrowIfCancellationRequested();return FlatSave.Read(path);},"校验并载入 2D 世界存档…");
        }
        void Import()
        {
            if(Busy)return;
            if(IsDemoWorldActive){SetStatus("演示模式已与原局隔离，请先点击「返回原局」再导入高度图。");return;}
            string path=HeightPath,seed=seedField.value.Trim();
            bool preserveMetres=root.Q<Toggle>("preserveElevation").value;
            Queue(c=>FlatRasterIO.Import(path,seed,c,preserveMetres),"从灰度高度图导入新世界（黑 −4000m / 白 4000m）…",true);
        }
        IEnumerator Capture()
        {
            string path=Path.Combine(Application.persistentDataPath,"ORBIS_"+(globeMode?"globe":"2D")+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".png");
            screenshotMode=true;root.style.visibility=Visibility.Hidden;yield return null;yield return new WaitForEndOfFrame();
            string failure=null;try{ScreenCapture.CaptureScreenshot(path,1);}catch(Exception e){failure=e.Message;}
            yield return null;screenshotMode=false;root.style.visibility=Visibility.Visible;UpdateMapCamera();SetStatus(failure==null?"截图请求已提交："+path:"截图失败："+failure);
        }
        readonly StringBuilder nationText=new StringBuilder(512);
        WaterKind WaterAtLocation(PlanetLocation p) => FlatGeographicSurface.WaterAt(World,
            new FlatSeaPoint(p.Longitude*(180/Math.PI), p.Latitude*(180/Math.PI)));
        static bool SameSurface(WaterKind a, WaterKind b) => a==b ||
            FlatTerrainAnalysis.Ocean(a)&&FlatTerrainAnalysis.Ocean(b);

        void UpdateHUD()
        {
            if(World==null)return;
            FlatSkyCalendar.DecomposeDate(CalendarDay,out long hudYear,out int hudMonth,out int hudDay,out int hudHour,out int hudMinute);
            stats.text="第 "+hudYear+" 年 / "+hudMonth+" 月 "+hudDay+" 日 · "+hudHour.ToString("00")+":"+hudMinute.ToString("00")+"    "+World.Width+" × "+World.Height+" Tiles    "+World.ZoneCount.ToString("N0")+" Zones    人口 "+Simulation.TotalPopulation().ToString("N0")+("    "+navigation.ModeName+(paused?" · 已暂停":" · 同一世界时钟"))+(IsDemoWorldActive?"    [隔离演示："+activeDemoLabel+"]":"");
            if(returnOriginalButton!=null)returnOriginalButton.EnableInClassList("is-hidden",!IsDemoWorldActive);
            if(modeButton!=null)modeButton.text=navigation.IsFlat?"返回星球":"进入地表";pauseButton.text=paused?"继续":"暂停";speedButton.text=speed+"×";
            var text=nationText;text.Clear();for(int c=0;c<World.Nations.Count;c++){var n=World.Nations[c];int tiles=Simulation.OwnedTileCount(c);text.Append(c==activeNation?"● ":"○ ").Append(n.Name).Append(" · ").Append(tiles).Append(" 格陆地 · 粮 ").Append(n.Food.ToString("N0")).Append('\n');}nations.text=text.ToString();
            skyStatus.text=map.Sky.Status+(globeMode&&globe.View.UsingSurfaceFallback?"\n警告：球体当前为简化 fallback，需检查 Shader。":"")+(navigation&&navigation.UsingShaderPreview?"\n地表高精度着色器编译中（当前为平滑预览，就绪后自动切换）。":"");
            legend.text=EmpireRoadLegend(map.Layer==MapLayer.NaturalGeography && GetNaturalAtlas()==null
                ? NaturalAtlasError ?? "正在准备自然地名…" : FlatPalette.Legend(map.Layer));
            waterStatus.text=globeMode&&!map.LocalWater.HasActiveHazard?"摄影模式不运行局部 SWE。":map.LocalWater.Status;
            if(selected<0){info.text="点击地表查看位置与自然省界，按 F 聚焦。";return;}
            int i=selected,zone=World.ZoneOf(i),level=HeightBands.Level(World.Elevation[i]);
            var civicWorld = CoreHere();
            string owner = civicWorld != null ? EffectiveRealmAt(civicWorld, i)?.Name ?? "无主" :
                World.Owner[i]<0 ? "无主" : World.Nations[World.Owner[i]].Name;
            int forecast=map.Layer==MapLayer.Temperature||map.Layer==MapLayer.Rain?map.ClimateYearOffset:0;
            double monthStart=Math.Floor(World.Day/30)*30+360*forecast;
            var climate=FlatClimateYear.At(FMath.Seed(World.Seed),monthStart);
            string climateDate=forecast==0?"本月":("第 "+((int)(monthStart/360)+1)+" 年同月");
            string positionText=string.Empty;
            if(map.SelectedLocation.HasValue)
            {
                var p=map.SelectedLocation.Value;
                double lat=p.Latitude*180/Math.PI,lon=p.Longitude*180/Math.PI;
                var water=WaterAtLocation(p);
                string surface=FlatTerrainAnalysis.Ocean(water)?"海面":WaterName(water);
                positionText=$"选中位置　{Math.Abs(lat):F4}°{(lat<0?"S":"N")}　{Math.Abs(lon):F4}°{(lon<0?"W":"E")}\n地表判定　{surface}\n";
                positionText+=DescribeNaturalAddress(lon,lat,water)+NaturalProvinceLine(i,water,ThemeCell(p));
                if(!SameSurface(water,World.Water[i]))
                {
                    info.text = water == WaterKind.Land
                        ? positionText + DescribeLocalLand(p, i, climate, climateDate)
                        : positionText + $"\n所属模拟格 {i} · {WaterName(World.Water[i])}\n此处的海岸细于模拟格。";
                    return;
                }
            }
            else
            {
                var center=PlanetCoordinateSystem.FromMapUV((i%World.Width+.5)/World.Width,(i/World.Width+.5)/World.Height);
                positionText=DescribeNaturalAddress(center.Longitude*180/Math.PI,center.Latitude*180/Math.PI,World.Water[i])+NaturalProvinceLine(i,World.Water[i]);
            }
            climate.AtTile(i,World.Width,World.Height,out float temperatureOffset,out float rainOffset);
            float currentTemperature=World.Temperature[i*12+World.Month]+temperatureOffset;
            float currentRain=World.Precipitation[i*12+World.Month]*(1+rainOffset);
            info.text=positionText+"TILE "+i+"   ["+(i%World.Width)+", "+(i/World.Width)+"]\nZONE "+zone+" · 内部格 "+(i%World.Width%4)+","+(i/World.Width%4)+"\n\n"+World.Elevation[i]+" m · "+(level>0?"L"+level.ToString("00"):"海平面以下")+"\n水体："+WaterName(World.Water[i])+"\n地表："+BiomeName(World.Biomes[i])+"\n柯本："+FlatPalette.ClimateName(World.Climates[i])+FormatTileHarvestHud(i)+"\n"+climateDate+"温度："+currentTemperature.ToString("F1")+" °C\n"+climateDate+"降水："+currentRain.ToString("F0")+" mm\n较常年同月："+temperatureOffset.ToString("+0.0;-0.0;0.0")+" °C · 降水 "+(100*rainOffset).ToString("+0;-0;0")+"%\n肥力："+(World.Fertility[i]*100).ToString("F0")+"%\n归属："+owner+"\n人口："+World.Population[i].ToString("F0")+(World.Buildings[i]==Structure.None||World.Buildings[i]==Structure.Settlement?"":"\n设施："+StructureName(World.Buildings[i]))+"\n下游 Tile："+World.Downstream[i];
            var facts=World.Facts;
            FlatEcology.SampleSurfaceSeason(World,i,CalendarDay,out float vegetationGrowth,out float foliage,out float seasonalSnow,out float soilMoisture);
            info.text+="\n当前生长活性："+(vegetationGrowth*100).ToString("F0")+"% · 叶量："+(foliage*100).ToString("F0")+"%";
            if(!FlatTerrainAnalysis.AreaWater(World.Water[i]))
                info.text+="\n当前土壤水分："+soilMoisture.ToString("P0")+" · 季节积雪："+seasonalSnow.ToString("P0");
            if(facts.Canopy[i]>.20f&&facts.Vegetation[i]!=VegetationCover.Bare&&!FlatTerrainAnalysis.AreaWater(World.Water[i]))
                info.text+="\n当地适生木本："+FlatPalette.TreeNames[(int)facts.Trees[i]];
            info.text+="\n植被："+FlatPalette.VegetationNames[(int)facts.Vegetation[i]]+"\n\n地貌："+FlatPalette.LandformNames[(int)facts.Forms[i]]+"\n材料："+FlatPalette.MaterialNames[(int)facts.Materials[i]]+
                "\n5×5 起伏："+facts.Relief[i].ToString("F0")+" m\n相邻最大高差："+facts.Gradient[i].ToString("F0")+" m/Tile"+
                "\n排水高差："+facts.Hand[i].ToString("F0")+" m\n湿润月份："+facts.SaturatedMonths[i]+" / 12"+
                "\n年降水："+facts.AnnualRain[i].ToString("F0")+" mm\n年均温："+facts.MeanTemperature[i].ToString("F1")+" °C"+
                "\n年均汇流量（相对）："+World.Runoff[i].ToString("F1")+
                (World.Water[i]==WaterKind.Land?"\n无地表水":"\n水面高程："+World.WaterLevel[i]+" m")+
                "\n悬沙 / 淡水比例："+facts.Sediment[i].ToString("F2")+" / "+facts.Freshness[i].ToString("F2");
            if(World.Water[i]==WaterKind.River&&facts.RiverDischarge!=null)
            {
                var discharge=facts.RiverDischarge;int peak=0,low=0;
                for(int month=1;month<12;month++)
                {
                    if(discharge.Monthly(i,month)>discharge.Monthly(i,peak))peak=month;
                    if(discharge.Monthly(i,month)<discharge.Monthly(i,low))low=month;
                }
                float stage=discharge.StageRatio(i,CalendarDay);
                float width=2*Math.Min(.24f,facts.HalfWidth[i]*FlatRiverStageField.WidthScale(stage));
                float depth=facts.Depth[i]*FlatRiverStageField.DepthScale(stage);
                info.text+="\n当前流量（相对）："+discharge.Sample(i,CalendarDay).ToString("F1")+" · 常年的 "+stage.ToString("P0")+
                    "\n河段估计宽 "+width.ToString("F2")+" 格 · 槽深 "+depth.ToString("F1")+" m";
                if(discharge.Monthly(i,peak)>discharge.Monthly(i,low)*1.01f)
                    info.text+="\n常年丰水峰值 "+(peak+1)+" 月 · 枯水低值 "+(low+1)+" 月";
            }
            else if(FlatTerrainAnalysis.AreaWater(World.Water[i]))info.text+="\n水深："+facts.Depth[i].ToString("F1")+" m";
            info.text+=FormatGlebaTileHud(i)+FormatExoPlaSimTileHud(i)+wildlife.DescribeTile(i);
        }
        string NaturalProvinceLine(int tile, WaterKind surface, Vector2? cell = null)
        {
            int id = PickNaturalProvince(tile, cell, surface);
            if (id <= 0) return string.Empty;
            string name = EmpireCraft.Core.ParchmentProvinceLabels.ProvinceName(CoreHere(), id);
            string head = string.IsNullOrEmpty(name) ? $"自然省块 #{id}" : $"{name} · 自然省块 #{id}";
            return $"省块：{head} · {World.NaturalProvinces.AreaKm2(id):N0} 平方公里\n";
        }

        string DescribeNaturalAddress(double longitude, double latitude, WaterKind surface)
        {
            var atlas = GetNaturalAtlas();
            if (atlas == null) return "自然地理：" + (NaturalAtlasError ?? "正在准备自然地名…") + "\n";
            var address = atlas.Lookup(longitude, latitude, surface);
            string name = address.Major?.Name;
            if (address.Region != null && address.Region.Name != name)
                name = string.IsNullOrEmpty(name) ? address.Region.Name : name + " › " + address.Region.Name;
            return "自然地理：" + (name ?? "此处暂无地名") + "\n";
        }

        string DescribeLocalLand(PlanetLocation point, int tile, FlatClimateYear year, string climateDate)
        {
            double u = PlanetCoordinateSystem.MapU(point), v = PlanetCoordinateSystem.MapV(point);
            float? elevation = World.GeographicSurface == null ? null : FlatEarthPolarRelief.SurveyedLandHeight((float)u, (float)v);
            Span<float> temperature = stackalloc float[12];
            Span<float> precipitation = stackalloc float[12];
            FlatClimateSamples.SampleNormals(World, u, v, elevation, temperature, precipitation);

            var normal = PlanetCoordinateSystem.SurfaceNormal(point);
            year.Offsets((float)normal.X, (float)normal.Y, (float)normal.Z, out float heat, out float rain);
            float meanTemperature = 0, annualRain = 0;
            for (int m = 0; m < 12; m++)
            {
                meanTemperature += temperature[m];
                annualRain += precipitation[m];
            }
            var koppen = KoppenClassifier.Classify(temperature, precipitation);
            string altitude = elevation.HasValue ? $"地形高程约 {elevation.Value:F0} m\n" : string.Empty;
            return $"\n局地气候估算\n{altitude}柯本：{FlatPalette.ClimateName(koppen)}\n" +
                $"{climateDate}温度：{temperature[World.Month] + heat:F1} °C\n{climateDate}降水：{precipitation[World.Month] * (1 + rain):F1} mm\n" +
                $"年均温：{meanTemperature / 12:F1} °C\n年降水：{annualRain:F0} mm\n\n" +
                $"所属模拟格 {tile} · 人口与建设按模拟格计算";
        }

        static readonly string[] RealmNames={"古北界","新北界","新热带界","非洲热带界","大洋洲界","印马来界","澳新/华莱士界","南极界"};
        string FormatGlebaTileHud(int tile)
        {
            var gd=GlebaClimateSupplement.SampleTileDiagnostic(World,tile,World.Month);
            if(!gd.Available&&World.Facts?.GlebaGeography==null)return "";
            var sb=new StringBuilder(512);
            bool areaWater=FlatTerrainAnalysis.AreaWater(World.Water[tile]);

            sb.Append("\n\n[环流 · 急流 · 洋流]");
            if(gd.Available)
            {
                sb.Append("\n海平面气压：").Append(gd.PressureHpa.ToString("F1")).Append(" hPa · 相对湿度：").Append(gd.RelativeHumidity.ToString("P0")).Append(" · 抑增雨：").Append(gd.RainfallImpact.ToString("+0.00;-0.00;0.00"));
                sb.Append("\n近地风矢量：(").Append(gd.WindEast.ToString("+0.00;-0.00;0.00")).Append(", ").Append(gd.WindNorth.ToString("+0.00;-0.00;0.00")).Append(") · 雨影度：").Append(gd.RainShadowiness.ToString("P0")).Append(" · 风程大陆度：").Append(gd.WindContinentality.ToString("F2"));
                sb.Append("\n高空罗斯贝急流：(").Append((gd.RossbyJetEast*100f).ToString("+0.00;-0.00;0.00")).Append(", ").Append((gd.RossbyJetNorth*100f).ToString("+0.00;-0.00;0.00")).Append(") · ITCZ ").Append(gd.ItczLatitudeDeg.ToString("+0.0;-0.0;0.0")).Append("° · 副高 ").Append(gd.SthzNorthDeg.ToString("F0")).Append("°/").Append(gd.SthzSouthDeg.ToString("F0")).Append("°");
            }
            if(FlatTerrainAnalysis.Ocean(World.Water[tile]))
            {
                float spd=Mathf.Sqrt(gd.SeasonalCurrentEastMs*gd.SeasonalCurrentEastMs+gd.SeasonalCurrentNorthMs*gd.SeasonalCurrentNorthMs);
                sb.Append("\n表层洋流：").Append(spd.ToString("F3")).Append(" m/s (").Append(gd.SeasonalCurrentEastMs.ToString("+0.00;-0.00;0.00")).Append(", ").Append(gd.SeasonalCurrentNorthMs.ToString("+0.00;-0.00;0.00")).Append(") · 海温异常：").Append(gd.SstAnomalyC.ToString("+0.00;-0.00;0.00")).Append(" °C");
                if(gd.IceMeters>0.01f)sb.Append("\n极地海冰厚度：").Append(gd.IceMeters.ToString("F1")).Append(" m");
                if((gd.GeoFlags&GlebaGeoFlags.CoralReef)!=0)sb.Append((gd.GeoFlags&GlebaGeoFlags.CoralCay)!=0?" · 热带珊瑚环礁沙洲":" · 热带浅海珊瑚礁坪");
                if((gd.GeoFlags&GlebaGeoFlags.FjordCoast)!=0)sb.Append(" · 冰蚀峡湾水道");
            }
            else if(World.Water[tile]==WaterKind.Lake)
            {
                sb.Append("\n湖盆属性：").Append(gd.WaterbodyType==GlebaWaterbodyType.SaltwaterLake?"内流咸水湖":"外流淡水湖").Append(" · 成因：").Append(gd.LakeOrigin);
            }

            sb.Append("\n\n[生态 · 冰川 · 土壤 · 地质]");
            sb.Append("\n群系：").Append(GlebaEcologySupplement.GetGlebaBiomeLabel(gd.GlebaBiome)).Append(" · 生物温度 B：").Append(gd.BiotemperatureC.ToString("F1")).Append(" °C");
            if(!areaWater)
            {
                sb.Append("\n植被结构：覆被 ").Append(gd.Flora.TotalPlants.ToString("P0")).Append("（乔 ").Append(gd.Flora.Trees.ToString("P0")).Append(" [针 ").Append(gd.Flora.ConiferFraction.ToString("P0")).Append("] · 灌 ").Append(gd.Flora.Shrubs.ToString("P0")).Append(" · 草 ").Append(gd.Flora.Grass.ToString("P0")).Append(" · 裸地 ").Append(gd.Flora.DeadLand.ToString("P0")).Append('）');
                if(gd.IceMeters>0.01f||gd.LgmIceMeters>0.5f)
                    sb.Append("\n现代冰川：").Append(gd.IceMeters.ToString("F0")).Append(" m · 末次盛冰期 LGM 冰盖：").Append(gd.LgmIceMeters.ToString("F0")).Append(" m");
                sb.Append("\n六遍土壤：厚 ").Append(gd.Soil.Depth.ToString("F2")).Append(" m · 砂 ").Append(gd.Soil.Sand.ToString("P0")).Append(" / 粉 ").Append(gd.Soil.Silt.ToString("P0")).Append(" / 黏 ").Append(gd.Soil.Clay.ToString("P0")).Append(" · 矿质 ").Append(gd.Soil.MineralRichness.ToString("P0")).Append(" · 渗透 ").Append(gd.Soil.GetPermeability().ToString("P0"));
                sb.Append("\n农业与承载力：").Append(GlebaEcologySupplement.GetFounderCropLabel(gd.DominantCrop)).Append(" (适生 ").Append(gd.CropSuitability.ToString("P0")).Append(") · 聚落承载力 ").Append(gd.CarryingCapacity.ToString("P0"));
            }
            sb.Append("\n基岩：").Append(gd.RockKind).Append(" · 板块 #").Append(gd.PlateId).Append(" (地体 #").Append(gd.MicroplateId).Append(") · 构造：").Append(gd.BoundarySetting).Append(" (造山 ").Append(gd.OrogenyStrength.ToString("P0")).Append(')');
            if((gd.GeoFlags&(GlebaGeoFlags.LargeIgneousProvince|GlebaGeoFlags.PaleoOrogen|GlebaGeoFlags.MantleSuperswell))!=0)
            {
                sb.Append("\n深部构造特征：");
                if((gd.GeoFlags&GlebaGeoFlags.LargeIgneousProvince)!=0)sb.Append("大火成岩省溢流玄武岩台地 (LIP) ");
                if((gd.GeoFlags&GlebaGeoFlags.PaleoOrogen)!=0)sb.Append("古造山剥蚀缝合带 ");
                if((gd.GeoFlags&GlebaGeoFlags.MantleSuperswell)!=0)sb.Append("地幔超级隆起高原 ");
            }
            if(gd.HasVolcano)
                sb.Append("\n火山活动：").Append(gd.VolcanoKind).Append(gd.VolcanoDormant?" (休眠)":" (活火山)").Append(" · 爆发指数 ").Append(gd.VolcanoVei.ToString("F1")).Append(" VEI");
            if(!areaWater&&gd.AquiferId>=0)
                sb.Append("\n深层含水层：#").Append(gd.AquiferId).Append((gd.GeoFlags&GlebaGeoFlags.ArtesianAquifer)!=0?" (自流盆地)":"").Append(" · 埋深 ").Append(gd.AquiferDepthMeters.ToString("F0")).Append(" m · 饱水厚 ").Append(gd.AquiferThicknessMeters.ToString("F1")).Append(" m");
            if((gd.GeoFlags&GlebaGeoFlags.FjordCoast)!=0&&!areaWater)
                sb.Append("\n海岸地貌：LGM 冰川峡湾陡岸");
            string realm=gd.BiogeographicRealm<RealmNames.Length?RealmNames[gd.BiogeographicRealm]:("界#"+gd.BiogeographicRealm);
            sb.Append("\n地理区划：").Append(realm).Append(" · 次大陆 #").Append(gd.SubcontinentId).Append(" / 大区 #").Append(gd.SuperRegionId).Append(" / 区域 #").Append(gd.RegionId).Append(" · 距主大洋 ").Append(gd.InaccessibilityKm.ToString("F0")).Append(" km");
            return sb.ToString();
        }
        void RefreshPlanetSummary()
        {
            if(planetSummaryLabel==null||activePlanetConfig==null)return;
            planetSummaryLabel.text=$"{activePlanetConfig.TotalPressureBar:F2} bar · {activePlanetConfig.Co2Ppm:F0} ppm CO2 · 倾角 {activePlanetConfig.ObliquityDeg:F1}° · 均衡温偏 {activePlanetConfig.GlobalEquilibriumTempDeltaC:+0.0;-0.0;0.0} °C";
        }
        void ApplyPlanetClimate()
        {
            if(World==null||Busy){SetStatus("世界数据正在生成或重建；完成后才能应用行星气候。");return;}
            solarClock.Flush(simulationStep);
            townDemo?.CaptureWork();
            var copy=CopyTerrainForRebuild();
            copy.PlanetClimate=activePlanetConfig.Clone();
            Queue(c=>{FlatGenerator.Rebuild(copy,c);return copy;},"按 ExoPlaSim 行星轨道与温室气体配置重算全球大气、洋流与生物群系…");
        }
        string FormatExoPlaSimTileHud(int tile)
        {
            var ed=ExoPlaSimSupplement.SampleTileDiagnostic(World,tile,World.Month);
            if(!ed.Available)return "";
            var sb=new StringBuilder(384);
            var exo=World.Moisture.ExoPlaSim;
            sb.Append("\n\n[ExoPlaSim 辐射 · 水循环 · 风暴潜势]");
            sb.Append("\nPasta 生物气候：").Append(ExoPlaSimSupplement.GetPastaLabel(ed.PastaClimate));
            sb.Append("\n降水模态：对流 ").Append(ed.ConvectiveRainMm.ToString("F0")).Append(" mm · 层状 ").Append(ed.StratiformRainMm.ToString("F0")).Append(" mm · 降雪 ").Append(ed.SnowfallMm.ToString("F0")).Append(" mm · 云下蒸发 ").Append(ed.VirgaReevapMm.ToString("F0")).Append(" mm");
            if(!FlatTerrainAnalysis.AreaWater(World.Water[tile]))
                sb.Append("\n双层水库：表皮 ").Append(ed.ShallowSoilMoisture.ToString("P0")).Append(" · 深根 ").Append(ed.DeepRootMoisture.ToString("P0")).Append(" · 海风辐合护栏 ").Append(ed.MaritimeSeaBreeze.ToString("P0"));
            sb.Append("\n地表能量：反照率 ").Append(ed.SurfaceAlbedo.ToString("F2")).Append(" · 净短波 ").Append(ed.NetShortwaveWm2.ToString("F0")).Append(" W/m² · OLR ").Append(ed.OutgoingLongwaveWm2.ToString("F0")).Append(" W/m²");
            sb.Append("\n感潜热与温差：感热 ").Append(ed.SensibleHeatWm2.ToString("F0")).Append(" W/m² · 潜热 ").Append(ed.LatentHeatWm2.ToString("F0")).Append(" W/m² · 昼夜温差 DTR ").Append(ed.DiurnalTempRangeC.ToString("F1")).Append(" °C");
            sb.Append("\n风暴气候学：CAPE ").Append(ed.CapeJkg.ToString("F0")).Append(" J/kg · MPI ").Append(ed.MaxPotentialIntensityMs.ToString("F0")).Append(" m/s · 风切变 ").Append(ed.VerticalWindShearMs.ToString("F1")).Append(" m/s · 生成 GPI ").Append(ed.GenesisPotentialIndex.ToString("P0"));
            sb.Append("\n全球辐射收支：短波吸收 ").Append(exo.GlobalMeanToaNetSolarWm2.ToString("F1")).Append(" W/m² · OLR ").Append(exo.GlobalMeanOlrWm2.ToString("F1")).Append(" W/m² · 大气 ").Append(exo.Config.TotalPressureBar.ToString("F2")).Append(" bar (").Append(exo.Config.Co2Ppm.ToString("F0")).Append(" ppm CO2)");
            return sb.ToString();
        }
        static string BiomeName(Biome b)
        {return FlatPalette.BiomeNames[(int)b];}
        static string StructureName(Structure s)
        {return new[]{"无","聚落","农田","道路","桥梁"}[(int)s];}
        static string WaterName(WaterKind w)
        {switch(w){case WaterKind.DeepOcean:return "深海";case WaterKind.MiddleOcean:return "中海";case WaterKind.ShallowOcean:return "浅海";case WaterKind.Lake:return "淡水湖";case WaterKind.River:return "淡水河流";default:return "陆地";}}
        void OnDisable() { if(Sounds)Sounds.Silence(); naturalLabels?.Hide(); empireRoadOverlay?.Hide(); ResetParchmentLabels(); ReleaseParchmentBorders(); ReleaseThemeSurface(); }
        void OnDestroy()
        {
            empireRoadOverlay?.Dispose();
            naturalLabels?.Dispose();
            ResetNaturalAtlas();
#if UNITY_EDITOR
            if(surfaceProbe)Destroy(surfaceProbe);
#endif
            DisposeTownLayer();trees?.Dispose();trees=null;
            CancelSeaRequest();CancelPending();ClimateStatisticsPanel?.Dispose();minimap?.Dispose();if(font)Destroy(font);if(panel)Destroy(panel);
        }
    }
}
