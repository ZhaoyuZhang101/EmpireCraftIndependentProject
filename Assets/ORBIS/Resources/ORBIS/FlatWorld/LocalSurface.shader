Shader "ORBIS/FlatWorld/LocalSurface"
{
 Properties
 {
  [HideInInspector] _Ck3Atlas("CK3 cartographic terrain",Float)=0
  [HideInInspector] _FlatDayNight ("Planetary day and night", Float) = 0
  [HideInInspector] _FlatNightAdaptation ("Local dark adaptation", Float) = 0
  [HideInInspector] _OrbisNightParams ("Night light settings", Vector) = (0,1,1,1)
  [HideInInspector] _OrbisMoon ("Moon direction and brightness", Vector) = (0,1,0,0)
  [HideInInspector] _OrbisMoonColor ("Moon colour and illuminated fraction", Vector) = (.90,.94,1,0)
  [HideInInspector] _OrbisNightSkyColor ("Linear night sky colour", Vector) = (.040,.055,.080,0)
  [HideInInspector] _OrbisAirglowColor ("Linear airglow colour", Vector) = (.014,.020,.028,0)
  [HideInInspector] _FlatAtmosphere ("Atmosphere enabled", Float) = 0
  [HideInInspector] _TownLightAtlas("Inhabited settlement lights",2D)="black"{}
  [HideInInspector] _TownLightCatalog("Settlement catalogue ready",Float)=0
  [HideInInspector] _VegetationWindTex("Seasonal vegetation wind",2D)="black"{}
  [HideInInspector] _VegetationWindReady("Vegetation wind ready",Float)=0
  [HideInInspector] _VegetationWindBlend("Vegetation wind month blend",Float)=0
  [HideInInspector] _GlebaWindFlowTex("Gleba two-month surface wind flow",2D)="black"{}
  [HideInInspector] _GlebaCurrentFlowTex("Gleba two-month ocean current flow",2D)="black"{}
  [HideInInspector] _GlebaBandsTex("Gleba circulation front latitudes",2D)="black"{}
  [HideInInspector] _GlebaCirculation("Gleba circulation mode clock blend ready",Vector)=(0,0,0,0)
  [HideInInspector] _VegetationSeasonTex("Climate vegetation seasons",2D)="white"{}
  [HideInInspector] _LakeIceTex("Lake temperature history",2D)="white"{}
  [HideInInspector] _LakeIceSeason("Lake cooling months, blend and availability",Vector)=(0,1,0,0)
  [HideInInspector] _VegetationSeasonReady("Vegetation seasons ready",Float)=0
  [HideInInspector] _VegetationSeason("Current month next month blend",Vector)=(0,1,0,0)
  [HideInInspector] _ClimateYearHeat("Regional temperature anomaly",Vector)=(0,0,0,0)
  [HideInInspector] _ClimateYearRain("Regional rainfall anomaly",Vector)=(0,0,0,0)
  [HideInInspector] _ScrollRelief("Terrain relief view",Vector)=(0,0,.72,0)
  [HideInInspector] _FlatStreetCoverage("Physical street opacity",Range(0,1))=0
  [HideInInspector] _TownBankDetail("Near-surface earth and ripples",Range(0,1))=1
  [HideInInspector] _TownBankMetresPerTile("Metres per map tile",Float)=0
  [HideInInspector] _TownFootprint("Settlement radial and metres per radian",Vector)=(0,0,0,0)
  [HideInInspector] _TownGroundPlot("Surveyed yard and street lengths",Vector)=(0,0,0,0)
  [HideInInspector] _TownGroundEast("Town east and courtyard mask ready",Vector)=(0,0,0,0)
  [HideInInspector] _TownPaving("Surveyed courtyard materials",2D)="black"{}
  [HideInInspector] _FoldHeightTex("Geographic fold elevations",2D)="black"{}
  [HideInInspector] _FoldHeightWeight("Fold geometry filter",Float)=0
  [HideInInspector] _ParchmentProjection("Cartographic scale and relief flattening",Vector)=(0,0,0,0)
  [HideInInspector] _PlantHeightTex("Local terrain vertex heights",2D)="black"{}
  [HideInInspector] _PlantLattice("Local height lattice",Vector)=(0,0,0,0)
  [HideInInspector] _EcologyTex("Derived ecology traits",2D)="black"{}
  [HideInInspector] _EcologyReady("Ecology traits ready",Float)=0
  [HideInInspector] _MapSize("World dimensions and inverse dimensions",Vector)=(1,1,1,1)
  [HideInInspector] _SelectedPoint("Geographic selection UV",Vector)=(0,0,0,0)
  [HideInInspector] _FieldReady("Terrain and bed fields ready",Float)=0
  [HideInInspector] _PoleBedDepth("Polar bed and depth, south then north",Vector)=(0,0,0,0)
  [HideInInspector] _EarthPolarBed("Surveyed polar bed",2D)="black"{}
  [HideInInspector] _EarthLandOverview("Filtered Earth elevations",2D)="black"{}
  [HideInInspector] _EarthLandDirectory("Native Earth land directory",2D)="black"{}
  [HideInInspector] _EarthLandPages("Native Earth land elevations",2D)="black"{}
  [HideInInspector] _EarthPolarCoast("Surveyed marine shoreline",2D)="black"{}
  [HideInInspector] _EarthSurveyMask("Unedited Earth terrain",2D)="white"{}
  [HideInInspector] _EarthSurveyAtPoles("Unedited south and north poles",Vector)=(1,1,0,0)
  [HideInInspector] _EarthPolarReady("Earth polar survey ready",Float)=0
  [HideInInspector] _EarthLakeShore("Surveyed inland shorelines",2D)="black"{}
  [HideInInspector] _EarthLakeDetail("Near lake shorelines",2D)="black"{}
  [HideInInspector] _EarthLakeReady("Inland shoreline survey ready",Float)=0
  [HideInInspector] _EarthOceanDirectory("Global marine coast directory",2D)="black"{}
  [HideInInspector] _EarthOceanPages("Global marine banks",2D)="black"{}
  [HideInInspector] _EarthTreeBanks("Surveyed banks at tree roots",2D)="black"{}
  [HideInInspector] _EarthStraitShore("Regional marine shorelines",2D)="black"{}
  [HideInInspector] _EarthStraitDetail("Surveyed strait banks",2D)="black"{}
  [HideInInspector] _EarthMarineDepth("Surveyed coastal depths",2D)="black"{}
  [HideInInspector] _EarthStraitReady("Strait shoreline survey ready",Float)=0
  [HideInInspector] _RiverAtlas("Continuous river field",2D)="black"{}
  [HideInInspector] _RiverOverview("River network overview",2D)="black"{}
  [HideInInspector] _RiverOverviewReady("River overview ready",Float)=0
  [HideInInspector] _RiverSurvey("Surveyed river courses",Float)=0
  [HideInInspector] _KoppenMap("Surveyed climate map",Float)=0
  [HideInInspector] _RiverMap("River network map",Float)=0
  [HideInInspector] _RiverPreviewReady("Initial river field ready",Float)=0
  [HideInInspector] _RiverSeasonTex("Seasonal river discharge",2D)="black"{}
  [HideInInspector] _RiverSeasonReady("River seasons ready",Float)=0
  [HideInInspector] _RiverSeason("Current and next discharge month",Vector)=(0,1,0,0)
  [HideInInspector] _RiverAtlasReady("River field ready",Float)=0
  [HideInInspector] _RiverAtlasLayout("River field layout",Vector)=(0,0,0,0)

 [HideInInspector] _VendorWaterReady ("SW3 resources ready", Float) = 0
 [HideInInspector] _VendorStreamNormal ("Vendor stream waves", 2D) = "gray" {}
 [HideInInspector] _VendorOceanNormal ("Vendor ocean waves", 2D) = "gray" {}
 [HideInInspector] _VendorLakeNormal ("SW3 lake ripples", 2D) = "bump" {}
 [HideInInspector] _VendorLakeSmoothNormal ("SW3 calm lake ripples", 2D) = "bump" {}
 [HideInInspector] _VendorOceanFoam ("SW3 ocean foam", 2D) = "black" {}
 [HideInInspector] _VendorRiverFoam ("SW3 river foam", 2D) = "black" {}
 [HideInInspector] _VendorCausticsReady ("SW3 caustics ready", Float) = 0
 [HideInInspector] _VendorCaustics ("SW3 caustics", 2D) = "black" {}

 [HideInInspector] _MarkleyDirections ("Markley directions", 2D) = "white" {}

  _MainTex("Map",2D)="white"{} _OwnerTex("Ownership",2D)="black"{} [HideInInspector] _CityTex("City districts",2D)="black"{} _InfoTex("Semantic data",2D)="black"{}
  _HydroA("Depth flow channel width",2D)="black"{} _HydroB("Meander sediment freshwater links",2D)="black"{}
  _GeoTex("Height material soil water",2D)="black"{} _SWEState("Local shallow water",2D)="gray"{}
  [HideInInspector] _SWEPreviousState("Previous shallow water patch",2D)="gray"{}
  [HideInInspector] _SWEBlend("Patch transition",Float)=1
  [HideInInspector] _SWEReady("SWE patch active",Float)=0
  [HideInInspector] _SWEPreviousReady("Previous SWE patch active",Float)=0
  [HideInInspector] _SWERect("SWE world rect",Vector)=(0,0,16,16)
  [HideInInspector] _SWEPreviousRect("Previous SWE world rect",Vector)=(0,0,16,16)
  [HideInInspector] _SWEParams("SWE hazard parameters",Vector)=(0,0,120,0)
  [HideInInspector] _WaterClock("Water animation clock",Float)=0
  _VisualTex("Continuous presentation fields",2D)="black"{} _SkyTex("Climate cloud layers",2D)="black"{}
  [HideInInspector] _SkyReady("Sky cache ready",Float)=0
  [HideInInspector] _SkyClock("Sky time",Float)=0
  [HideInInspector] _FlatClouds("Clouds enabled",Float)=1
  [HideInInspector] _FlatCloudShadows("Cloud shadows enabled",Float)=1
  [HideInInspector] _CloudOpacity("Cloud opacity",Float)=0
  [HideInInspector] _FlatSun("Sun direction",Vector)=(0,1,0,0)
  [HideInInspector] _CycloneNorth("Published northern cyclone",Vector)=(0,0,0,0)
  [HideInInspector] _CycloneSouth("Published southern cyclone",Vector)=(0,0,0,0)
 }
 SubShader
 {
  Tags { "RenderType"="Opaque" "Queue"="Geometry" }
  Pass
  {
   Name "SCROLL_DEPTH"
   Tags { "LightMode"="ShadowCaster" }
   Cull Off ZWrite On ZTest LEqual
   CGPROGRAM
   #pragma vertex depthVert
   #pragma fragment depthFrag
   #pragma target 3.0
   #pragma multi_compile_shadowcaster
   #include "UnityCG.cginc"
   #include "FlatVisualTexture.cginc"
   float4 _MapSize;
   #include "LocalProjection.cginc"
   struct depthOut { V2F_SHADOW_CASTER; };
   depthOut depthVert(appdata_full v)
   {
    depthOut o;float2 geo;
    v.vertex=float4(ScrollPosition(v.texcoord.xy,0,geo),1);
    v.normal=normalize(lerp(normalize(v.vertex.xyz),_ScrollNormal,_ScrollMorph));
    TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
    return o;
   }
   float4 depthFrag(depthOut i):SV_Target { SHADOW_CASTER_FRAGMENT(i) }
   ENDCG
  }
  Pass
  {
   Name "SCROLL_SURFACE"
   Cull Off ZWrite On ZTest LEqual
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   #pragma multi_compile_local_fragment __ ORBIS_RIVER_RASTER ORBIS_RIVER_VECTORS ORBIS_PREVIEW ORBIS_DIAGNOSTIC
   #pragma multi_compile_local_fragment __ ORBIS_INSTANCE_FOREST
   #define ORBIS_GEOMETRY_PLANTS 1
   #define ORBIS_SURFACE_RIVER_VARIANTS 1
   #define ORBIS_PUBLISHED_RIVER_KEYWORDS 1
   #define ORBIS_USE_FRAG_CYCLONE_WIND 1
   #include "Water/FlatWater.cginc"
   #define ORBIS_SCROLL_SURFACE 1
   #define ORBIS_LOCAL_SURFACE 1
   #define ORBIS_LOCAL_PLANTS 1
   #include "LocalProjection.cginc"
   #include "FlatSkyComposite.cginc"
   sampler2D _MainTex,_OwnerTex,_InfoTex;
   float4 _Selected;
   float _Grid,_Natural,_Political,_WaterView,_ShowContours,_ContourInterval,_DrawHeight;
   struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
   struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 world:TEXCOORD1;};
   v2f vert(appdata v)
   {
    v2f o;float2 geo;float weight;float3 p=ScrollPosition(v.uv,0,geo,weight);
    o.pos=UnityObjectToClipPos(float4(p,1))*weight;o.uv=geo;
    o.world=float4(mul(unity_ObjectToWorld,float4(p,1)).xyz*weight,weight);return o;
   }
   #include "FlatPixelDetail.cginc"
   #include "Water/FlatWaterReflection.cginc"
   #include "FlatMapFragment.cginc"
   ENDCG
  }
 }
 Fallback Off
}
