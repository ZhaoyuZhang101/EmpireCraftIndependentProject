   // Map readability (globals, 0 = off): minimum on-screen width of main
   // channels when zoomed out, and a clear-water tint for river channels.
   float _RiverTint;
   float _SmoothOwnerReady;
   float4 _SelectedPoint;
   #include "TownOrbitalLights.cginc"
   UNITY_DECLARE_TEX2D_NOSAMPLER(_CityTex);
   #include "FlatTerritory.cginc"
   #include "FlatGongbi.cginc"
   // Invert the local UV-to-screen differential so the marker stays the same
   // screen size on the globe, on oblique atlas copies and across the date line.
   float FlatPointInk(float2 uv)
   {
    if (_SelectedPoint.z < .5) return 0;
    float2 offset=uv-_SelectedPoint.xy, dx=ddx(uv), dy=ddy(uv);
    offset.x-=round(offset.x); dx.x-=round(dx.x); dy.x-=round(dy.x);
    float det=dx.x*dy.y-dx.y*dy.x;
    if (abs(det)<1e-14) return 0;
    float2 pixel=abs(float2(offset.x*dy.y-offset.y*dy.x,dx.x*offset.y-dx.y*offset.x)/det);
    return saturate(1.45-abs(max(pixel.x,pixel.y)-7))*saturate(min(pixel.x,pixel.y)-3);
   }
   #ifdef ORBIS_DIAGNOSTIC
   #include "FlatCirculationOverlay.cginc"
   #endif
   #include "FlatErosionDetail.cginc"
#ifdef ORBIS_LOCAL_SURFACE
   #include "TownGroundDetail.cginc"
   #include "TownBankDetail.cginc"
   float4 _LocalFocus,_LocalEditFootprint;
   float FlatFocusCorners(float2 pixels,float radius)
   {
    float2 p=abs(pixels);
    float arm=clamp(radius*.5,3,9);
    float end=saturate(min(p.x,p.y)-(radius-arm)+.5);
    return end*saturate(1.4-abs(max(p.x,p.y)-radius));
   }
   float FlatGridLine(float2 cell,float2 cellPerPixel,float spacing)
   {
    float2 distance=abs(frac(cell/spacing+.5)-.5)*spacing/cellPerPixel;
    float2 ink=saturate(1-distance)*smoothstep(3,7,spacing/cellPerPixel);
    return max(ink.x,ink.y);
   }
   float FlatFootprintInk(float2 cell,float2 cellPerPixel,float4 area)
   {
    float2 offset=cell-(area.xy+.5*area.zw);
    offset.x-=round(offset.x/_MapSize.x)*_MapSize.x;
    float2 inside=.5*area.zw-abs(offset);
    if(min(area.z,area.w)<=0||min(inside.x,inside.y)<0)return 0;
    float2 ink=saturate(1.35-inside/cellPerPixel)*smoothstep(.6,3,area.zw/cellPerPixel);
    return .12+.60*max(ink.x,ink.y);
   }
#endif
#if defined(ORBIS_PREVIEW)
   float4 frag(v2f i):SV_Target
   {
    #ifdef ORBIS_LOCAL_SURFACE
    float2 uv=LocalGeoUV(i.uv);
    #else
    float2 uv=MarkleyGeoUV(i.uv);
    #endif
    float naturalView=max(_Natural,_Political);
    float2 cell=float2(frac(uv.x),clamp(uv.y,0,1-_MapSize.w*.0001))*_MapSize.xy;
    float2 colorUV=lerp((floor(cell)+.5)*_MapSize.zw,FlatBlendUV(cell),_SmoothTerrain*naturalView);
    float3 colour=tex2D(_MainTex,colorUV).rgb;
    float3 macroAlbedo=colour;
    float townPreviewWater=1, atlasBed=0, atlasDepth=0, atlasShore=0, atlasRiver=0;
    float atlasLake=0, paperCoverage=0;
    float4 previewRelief=float4(1,1,1,0);
    float2 atlasSlope=0;
    if(naturalView>.5 && _FieldReady>.5)
    {
     // Reconstruct smooth shorelines, continuous bathymetry and lightweight relief so
     // temporary editor shader compilation never shows discrete ocean-kind squares.
     float kind=round(255*tex2Dlod(_InfoTex,float4((floor(cell)+.5)*_MapSize.zw,0,0)).g);
     float4 field=FlatField(cell);
     float2 coast=0;
     float rectifyMask=_EarthPolarReady>.5?(1-FlatPresentationSample(_EarthSurveyMask,uv,0).r):1;
     float2 gradient=FlatFieldGradientAndRectify(uv,rectifyMask,field);
     FlatEarthRelief(uv,field.r,gradient,coast);
     float chart=FlatSurveyBasinShore(uv,cell,_InfoTex,kind,field.g,coast);
     float lake=FlatEarthLake(uv,kind,chart,field.g);
     float aa=FlatEarthShoreAA(uv,clamp(.65/max(1,_PixelsPerTile),.008,.28),chart);
     float wet=smoothstep(-aa,aa,field.g);
     townPreviewWater=wet;
     float wetSupport;
     float4 areaOptics=FlatAreaWaterOptics(cell,_InfoTex,float4(max(.15,field.b),0,0,kind),wetSupport);
     float polarRectify=smoothstep(.5235988,1.0471976,abs(uv.y-.5)*3.141592654)*rectifyMask;
     if(polarRectify>.001&&wetSupport<.999&&field.g>-.65)
     {
      float inferredSupport=polarRectify*smoothstep(-.65,.02,field.g);
      float inferredKind=(field.r>60.0&&field.g>-.05)?4.0:3.0;
      float fill=max(0,inferredSupport-wetSupport);
      float nextSupport=wetSupport+fill;
      if(nextSupport>1e-6)
      {
       float mixW=fill/nextSupport;
       areaOptics.r=lerp(areaOptics.r,max(.15,field.b),mixW);
       areaOptics.gb=lerp(areaOptics.gb,float2(0,step(3.5,inferredKind)),mixW);
       areaOptics.a=lerp(areaOptics.a,inferredKind,mixW);
       wetSupport=nextSupport;
      }
     }
     if(polarRectify>.001&&field.g>-.45&&areaOptics.a>3.01)
      areaOptics.a=lerp(areaOptics.a,3.0,polarRectify*(1-smoothstep(10,45,field.r)));
     float depth=max(0,lerp(max(0,field.b),areaOptics.r,saturate(wetSupport)));
     atlasBed=field.r;atlasSlope=gradient*FlatGridRiseScale();atlasDepth=depth;atlasShore=field.g;
     atlasLake=max(lake,step(1e-6,wetSupport)*saturate(areaOptics.a-3));
     float inland=max(lake,saturate(areaOptics.a-3));
     float shallow=1-smoothstep(0,180,depth);
     float mid=smoothstep(120,1400,depth);
     float deep=smoothstep(1000,4200,depth);
     float3 sea=lerp(float3(.22,.53,.59),float3(.11,.34,.47),1-shallow);
     sea=lerp(sea,float3(.06,.19,.30),mid);
     sea=lerp(sea,float3(.035,.10,.18),deep);
     float shelfGlow=(1-smoothstep(0,.65,field.g))*(1-inland);
     sea=lerp(sea,float3(.29,.62,.64),shelfGlow*.35);
     float3 lakeColor=lerp(float3(.28,.58,.64),float3(.14,.40,.52),smoothstep(4,140,depth));
     float3 localSun=FlatGeographicLight(uv,normalize(_FlatSun+float3(0,1e-7,0)));
     float3 reliefLight=lerp(normalize(float3(-.45,.60,.75)),localSun,_FlatDayNight*smoothstep(0,.16,localSun.z));
     #ifdef ORBIS_LOCAL_SURFACE
     colour=TownGroundAlbedo(colour,LocalDirection(i.uv),_PixelsPerTile,wet);
     #endif
     float3 previewNormal=FlatLandformNormal(atlasSlope,40030.2*FlatEarthGroundFootprint(uv));
     float face=saturate(dot(previewNormal,reliefLight))-saturate(reliefLight.z);
     previewRelief.rgb=1+saturate(_Relief)*clamp(.62*face,-.35,.18);
     colour*=lerp(previewRelief.rgb,1,wet);
     colour=lerp(colour,FlatColor(lerp(sea,lakeColor,inland)),wet);
    }
    if(_RiverOverviewReady>.5 && (_RiverMap>.5 || _WaterView>.5))
    {
     float2 dx=ddx(uv),dy=ddy(uv);dx.x-=round(dx.x);dy.x-=round(dy.x);
     float lod=log2(max(1,max(length(dx*_RiverOverview_TexelSize.zw),length(dy*_RiverOverview_TexelSize.zw))));
     float ink=FlatPresentationSample(_RiverOverview,uv,lod).r;
     atlasRiver=ink;
     colour=lerp(colour,FlatColor(float3(.15,.40,.56)),ink);
    }
    if(naturalView>.5)
    {
     float3 radial=FlatRadial(uv);
     float3 light=FlatDayLight(radial,uv);
     colour*=light;
     if(_Political>.5)
      colour=FlatPoliticalSurface(colour,_OwnerTex,_CityTex,townPreviewWater,light,
          cell,_PixelsPerTile,atlasBed,atlasSlope,atlasDepth,atlasShore,atlasRiver,
          macroAlbedo,atlasLake,0,0,previewRelief,paperCoverage,float4(8,0,0,0),0);
     if(_TownLightCatalog>.5 && _FlatNightLights>.001 && paperCoverage<1)
     {
      float facing=1;
      #ifdef ORBIS_SCROLL_SURFACE
      float3 ray=normalize(_WorldSpaceCameraPos-i.world.xyz/max(1e-6,i.world.w));
      float s=sin(_ScrollSpin),c=cos(_ScrollSpin);
      facing=lerp(dot(radial,float3(c*ray.x-s*ray.z,ray.y,-s*ray.x-c*ray.z)),1,_ScrollMorph);
      #endif
      colour+=TownNightEmission(uv,(floor(cell)+.5)*_MapSize.zw,_PixelsPerTile,0,
          (1-FlatDayWeight(radial))*_FlatNightLights*(1-paperCoverage),townPreviewWater,facing,FlatCloudColumn(uv).rg,_FlatClouds*_SkyReady);
     }
    }
    colour=lerp(colour,FlatColor(float3(1,.91,.61)),FlatPointInk(uv));
    #ifdef UNITY_COLORSPACE_GAMMA
    colour=GammaToLinearSpace(max(0,colour));
    #endif
    return float4(colour,1);
   }
#else
   #include "FlatLakeIce.cginc"
#if defined(ORBIS_LOCAL_SURFACE) && defined(SHADER_API_D3D11) && !defined(ORBIS_DIAGNOSTIC)
   // Resolved premultiplied street texture. Its alpha also carries
   // building heights and rain data; the compositor clamps it to one.
   // Only fully covered 2x2 quads can bypass terrain material shading.
   // Keep depth and helper derivatives for exposed slopes and riverbanks.
   Texture2D<float4> _LivingCityScene;
   float4 _OrbisStreetCoverage;
   bool CityCoversQuad(float2 screen)
   {
    uint2 q=((uint2)screen)&~1u;
    float2 aa=float2(_LivingCityScene.Load(int3(q,0)).a,_LivingCityScene.Load(int3(q+uint2(1,0),0)).a);
    float2 bb=float2(_LivingCityScene.Load(int3(q+uint2(0,1),0)).a,_LivingCityScene.Load(int3(q+1,0)).a);
    return all(min(aa,bb)>=1.0);
   }
#endif
   float4 frag(v2f i):SV_Target
   {
#ifdef ORBIS_SCROLL_SURFACE
#if defined(ORBIS_LOCAL_SURFACE) && defined(SHADER_API_D3D11) && !defined(ORBIS_DIAGNOSTIC)
    [branch] if(all(_OrbisStreetCoverage.xy==_ScreenParams.xy))
    {
     [branch] if(CityCoversQuad(i.pos.xy))return float4(0,0,0,1);
    }
#endif
    float2 chartCoordinate=i.uv;
#endif
#ifdef ORBIS_LOCAL_SURFACE
    i.uv=LocalGeoUV(i.uv);
#elif defined(ORBIS_SCROLL_SURFACE)
    i.uv=MarkleyGeoUV(i.uv);
#endif
#if defined(ORBIS_SCROLL_SURFACE) && !defined(ORBIS_DIAGNOSTIC)
    float2 chartRightGeographic,chartUpGeographic;
    FlatChartGeographicBasis(i.uv,chartCoordinate,chartRightGeographic,chartUpGeographic);
#endif
#ifdef ORBIS_USE_FRAG_CYCLONE_WIND
    gFragCycloneWind=FlatCycloneLocalWind(i.uv);
#endif
    float2 cell=float2(frac(i.uv.x),clamp(i.uv.y,0,1-_MapSize.w*.0001))*_MapSize.xy,id=floor(cell),f=frac(cell),uv=(id+.5)*_MapSize.zw;
    float2 cellDx,cellDy;FlatCellScreenDerivatives(cell,cellDx,cellDy);
    float2 cellPerPixel=max(1e-5,sqrt(cellDx*cellDx+cellDy*cellDy));
#ifdef ORBIS_DIAGNOSTIC
    // Class colours use exact tile centres. The flow layer uses a smooth
    // pressure/SST map below its independently sampled vector field.
    float2 displayUV=lerp(uv,FlatBlendUV(cell),step(.5,_GlebaCirculation.x));
    float4 display=tex2Dlod(_MainTex,float4(displayUV,0,0));
    float waterMask;
    float3 col=FlatDiagnosticSurface(display,i.uv,cell,_InfoTex,_PixelsPerTile,waterMask);
    #ifdef ORBIS_LOCAL_SURFACE
    float3 world=i.world.xyz/max(1e-6,i.world.w);
    float2 projected=float2(dot(world-_ScrollNormal,_ScrollRight),dot(world-_ScrollNormal,_ScrollUp));
    #endif
#else
    float naturalView=max(_Natural,_Political);
    float terrainView=max(naturalView,_DrawHeight);
    float2 colorUV=lerp(uv,FlatBlendUV(cell),_SmoothTerrain*terrainView);
    float3 col=tex2D(_MainTex,colorUV).rgb;
    float3 macroAlbedo=col;
    float4 own=tex2D(_OwnerTex,uv),info=tex2D(_InfoTex,uv)*255;
    float4 hydro=tex2Dlod(_HydroA,float4(uv,0,0)),mixing=tex2Dlod(_HydroB,float4(uv,0,0)),geo=tex2Dlod(_GeoTex,float4(uv,0,0));
    float4 field=FlatField(cell);
    float gridBed=field.r;
    float2 terrainGradient=0,surveyCoast=0;
    float surveyWeight=0,surveyLake=0,surveyStrait=0,rectifyMask=1;
    if(terrainView>.5||_WaterView>.5||_RiverMap>.5)
    {
     rectifyMask=_EarthPolarReady>.5?(1-FlatPresentationSample(_EarthSurveyMask,i.uv,0).r):1;
     if(terrainView>.5)terrainGradient=FlatFieldGradientAndRectify(i.uv,rectifyMask,field);
     else if(_WaterView>.5 && _EarthPolarReady<.5)terrainGradient=FlatFieldGradient(cell,0);
     surveyWeight=FlatEarthRelief(i.uv,field.r,terrainGradient,surveyCoast);
     surveyStrait=FlatSurveyBasinShore(i.uv,cell,_InfoTex,info.g,field.g,surveyCoast);
     surveyLake=FlatEarthLake(i.uv,info.g,surveyStrait,field.g);
    }
    float2 coastGrade=terrainGradient;
    float edgeDistance;
    float aa=FlatEarthShoreAA(i.uv,clamp(.65/max(1,_PixelsPerTile),.008,.28),surveyStrait);
    float2 riverBank;
    float4 river=FlatRiverReceiver(cell,uv,hydro,mixing,field,riverBank);
    float overviewInk=0,closeRiver=0;
    if(_WaterView>.5||_RiverMap>.5)overviewInk=FlatRiverMapInk(cell,river,closeRiver);
    float riverRadius=length(river.ba);
    river=FlatRiverDisplaySample(river,_PixelsPerTile);
    float baseWaterMask=FlatDisplayedWaterMask(river.r,field.g,aa,_PixelsPerTile,edgeDistance);
    float waterMask=baseWaterMask;
    FlatSWEField swe=(FlatSWEField)0;
    #ifndef ORBIS_FLAT_NO_SWE
    if(_WaterView>.5&&_SWEReady>.5)
    {
     swe=FlatSampleSWE(cell);
     if(swe.weight>.001)
     {
      float floodAA=clamp(.06*(24.0/max(8.0,_PixelsPerTile)),.02,.10);
      float floodMask=smoothstep(.035,.035+floodAA,swe.deltaEta)*swe.weight;
      waterMask=max(waterMask,floodMask);
      if(swe.deltaEta<-.05&&field.g>0&&closeRiver<.5)
      {
       float drawbackDry=smoothstep(.08,-.02,field.b+swe.deltaEta)*swe.weight;
       waterMask*=(1-drawbackDry);
      }
     }
    }
    #endif
    float inundatedWeight=saturate(waterMask-baseWaterMask);
    float landBed=field.r,landSurvey=0;
    float2 landformRise=0;
    if(terrainView>.5)
    {
     landSurvey=FlatEarthLandRelief(i.uv,1-baseWaterMask,landBed,terrainGradient,landformRise);
    }
    // Close views: gullies and ridges in the lighting slope (off unless _ErosionDetail > 0).
    // _WaterView is also set for the natural layer. Preserve the dedicated
    // height, water and river diagnostics and the atlas at all magnifications.
    float macroWeight=1;
    #ifdef ORBIS_LOCAL_SURFACE
    if(naturalView>.5 && _DrawHeight<.5 && _RiverMap<.5)
     macroWeight=1-smoothstep(240,420,_PixelsPerTile);
    #endif
    [branch] if(terrainView>.5&&_ErosionDetail>0&&macroWeight>0)
    {
     float2 eroded=FlatErosionGradient(cell,landBed,terrainGradient,_PixelsPerTile,(1-waterMask)*smoothstep(.1,1.2,-field.g));
     eroded=lerp(terrainGradient,eroded,macroWeight);
     landformRise+=(eroded-terrainGradient)*lerp(FlatGridRiseScale(),1,landSurvey);
     terrainGradient=eroded;
    }
    float polarIce=FlatPolarIceMask(i.uv,waterMask,0)*naturalView;
    float landSnow=FlatLandSnow(cell,_InfoTex)*(1-waterMask)*naturalView;
    float4 season=float4(1,1,0,.5);
    if(naturalView>.5)season=FlatSurfaceSeason(cell,FlatRadial(i.uv));
    float snowCover=max(landSnow,season.b*(1-waterMask));
    float snowSurface=snowCover;
    float3 localSun=FlatGeographicLight(i.uv,normalize(_FlatSun+float3(0,1e-7,0)));
    float3 surfaceView=float3(0,0,1);
    float townSurfaceFacing=1;
    #ifdef ORBIS_SCROLL_SURFACE
    // Transport the eye through the same sphere/plane rotation as the terrain.
    float3 world=i.world.xyz/max(1e-6,i.world.w);
    float3 cameraRay=normalize(_WorldSpaceCameraPos-world);
    float s=sin(_ScrollSpin),c=cos(_ScrollSpin);
    float3 planetRay=float3(c*cameraRay.x-s*cameraRay.z,cameraRay.y,-s*cameraRay.x-c*cameraRay.z);
    float3 sphereView=FlatGeographicLight(i.uv,planetRay);
    float3 planeView=float3(dot(cameraRay,_ScrollRight),dot(cameraRay,_ScrollUp),dot(cameraRay,_ScrollNormal));
    float2 projected=float2(dot(world-_ScrollNormal,_ScrollRight),dot(world-_ScrollNormal,_ScrollUp));
    float3 reliefView=normalize(float3(-projected/.18-float2(0,_ScrollRelief.z),1));
    planeView=normalize(lerp(planeView,reliefView,_ScrollRelief.x));
    planeView.xy=chartRightGeographic*planeView.x+chartUpGeographic*planeView.y;
    surfaceView=lerp(sphereView,planeView,_ScrollMorph);
    townSurfaceFacing=surfaceView.z;
    surfaceView=normalize(float3(surfaceView.xy,max(.02,surfaceView.z)));
    #endif
    float4 substrate=float4(0,0,0,geo.b);
    PDPlantView plantView=PDGroundView();
    #ifdef ORBIS_LOCAL_PLANTS
    if(naturalView>.5&&_DetailWeight>0)plantView=PDLocalPlantView(projected,chartCoordinate);
    #elif defined(ORBIS_ATLAS_PLANTS)
    if(naturalView>.5&&_DetailWeight>0)plantView=PDAtlasPlantView(projected,chartCoordinate);
    #endif
    if(naturalView>.5)substrate=FlatNaturalGround(_GeoTex,cell,geo,_PixelsPerTile,baseWaterMask);
    float surfaceWetness=lerp(substrate.a,season.a,saturate(_VegetationSeasonReady));
    float4 terrainLight=0,terrainRelief=float4(1,1,1,0);
    float groundPixelKm=40030.2*FlatEarthGroundFootprint(i.uv);
    float3 illumination=lerp(float3(1,1,1),FlatDayLight(FlatRadial(i.uv),i.uv),naturalView);
    if(terrainView>.5)
    {
     float4 localMoon=float4(FlatGeographicLight(i.uv,_OrbisMoon.xyz),_OrbisMoon.w*_OrbisNightParams.x);
     terrainLight=FlatTerrainLight(localSun,localMoon,_FlatDayNight*naturalView);
     if(baseWaterMask<.999||_DrawHeight>.5)
      terrainRelief=FlatTerrainRelief(cell,landBed,landformRise,terrainLight,surfaceView,FlatWetMineral(substrate.z,surfaceWetness,field.a),max(surveyWeight,landSurvey),groundPixelKm);
     snowSurface=FlatTerrainSnow(snowCover,cell,terrainGradient,_PixelsPerTile);
    }
    float lakeIce=0,waterIce=polarIce;
    float atlasLake=surveyLake, paperCoverage=0;
    float frozen=max(waterIce,snowSurface);
    if(naturalView>.5)
    {
     col=FlatEcotoneAlbedo(_MainTex,cell,field.g,1);
     macroAlbedo=col;
     float rockWeathering=FlatRockWeathering(col,substrate.a,season.b);
     col=FlatEcotoneColor(col,cell,field.a,substrate.a);
     col=lerp(col,FlatSeasonGround(col,field.a,season),1-baseWaterMask);
     if(_DetailWeight<1)col=lerp(FlatVegetation(col,cell,field.a,_PixelsPerTile,plantView,river.r),col,_DetailWeight);
     float4 landField=field;landField.r=landBed;
     col=FlatTerrainFine(col,cell,_PixelsPerTile*(1-step(.999,baseWaterMask)),terrainGradient,landField,substrate.xy,surfaceWetness,rockWeathering,terrainLight);
     if(_DetailWeight>0)col=lerp(col,PixelGround(col,cell,landField,baseWaterMask,terrainGradient,FlatEcologyData(uv,info),rockWeathering,plantView,river.r),_DetailWeight);
     #ifdef ORBIS_LOCAL_SURFACE
     col=TownGroundAlbedo(col,LocalDirection(chartCoordinate),_PixelsPerTile,waterMask);
     #endif
    }
    if(_DrawHeight>.5)
    {
     col=FlatElevationColor(landBed);
     terrainRelief.rgb=dot(terrainRelief.rgb,float3(.2126,.7152,.0722));
    }
    col=lerp(col*terrainRelief.rgb,FlatColor(float3(.84,.87,.90)),terrainRelief.a);
    if(_WaterView>.5)
    {
     float wetSupport;
     float opticalOffset;
     float4 areaOptics=FlatAreaWaterOptics(cell,_InfoTex,float4(field.b,mixing.g,mixing.b,floor(info.g+.5)),wetSupport,opticalOffset);
     // Keep coastal optics, beaches and surf synchronized when high-latitude geodesic
     // rectification smooths the shoreline across narrow longitude cell boundaries.
     float polarRectify=smoothstep(.5235988,1.0471976,abs(i.uv.y-.5)*3.141592654)*rectifyMask*(1-saturate(surveyWeight));
     if(polarRectify>.001&&wetSupport<.999&&field.g>-.65)
     {
      float inferredSupport=polarRectify*smoothstep(-.65,.02,field.g);
      float inferredKind=(field.r>60.0&&field.g>-.05)?4.0:3.0;
      float fill=max(0,inferredSupport-wetSupport);
      float nextSupport=wetSupport+fill;
      if(nextSupport>1e-6)
      {
       float mixW=fill/nextSupport;
       areaOptics.r=lerp(areaOptics.r,max(.15,field.b),mixW);
       areaOptics.gb=lerp(areaOptics.gb,float2(0,step(3.5,inferredKind)),mixW);
       areaOptics.a=lerp(areaOptics.a,inferredKind,mixW);
       wetSupport=nextSupport;
      }
     }
     if(polarRectify>.001&&field.g>-.45&&areaOptics.a>3.01)
      areaOptics.a=lerp(areaOptics.a,3.0,polarRectify*(1-smoothstep(10,45,field.r)));
     if(surveyWeight>0&&wetSupport>0)areaOptics.r=max(.15,areaOptics.r+(gridBed-field.r));
     float surveyDepth=FlatEarthMarineOptics(i.uv,surveyCoast,field.r,surveyStrait,areaOptics,wetSupport);
     float lakeReceiver=naturalView*FlatLakeIceReceiver(areaOptics.a,wetSupport,surveyLake,field.g,aa);
     atlasLake=max(surveyLake,step(1e-6,wetSupport)*saturate(areaOptics.a-3));
     FlatEarthLakeOptics(surveyLake,field.g,areaOptics,wetSupport);
     [branch] if(lakeReceiver>.0001)
     {
      polarIce*=1-lakeReceiver;
      lakeIce=lakeReceiver*FlatLakeIceCover(i.uv,FlatRadial(i.uv),areaOptics.r,field.g,groundPixelKm);
      waterIce=max(polarIce,lakeIce);frozen=max(waterIce,snowSurface);
     }
     float marineSupport=wetSupport*saturate(4-areaOptics.a);
     float beachScale=FlatEarthBeachScale(surveyStrait*(1-surveyLake));
     FlatCoastalSediment coast=FlatCoastAt(cell,field,areaOptics,wetSupport,edgeDistance,frozen,_WaterClock,beachScale,coastGrade);
     coast.surveyDepthWeight=surveyDepth*(1-surveyLake);
     coast.opticalOffset=opticalOffset;
     FlatRiverSection channel=FlatRiverSectionAt(cell,river,field,riverBank);
     float sediment=FlatReachSediment(cell,channel,field.g,mixing.g);
     field.b=areaOptics.r;mixing.gb=areaOptics.gb;
     mixing.g=lerp(mixing.g,sediment,channel.influence);
     // The Water overlay has a solid dry legend colour. Restore it where a
     // surveyed bank lies inside a blue simulation cell, before shading water.
     col=lerp(col,FlatColor(float3(118,123,113)/255),surveyStrait*(1-naturalView)*(1-waterMask));
     col=FlatWaterBanks(cell,col,terrainRelief.rgb,channel,sediment,field.g,(1-waterMask)*_ShowBanks,aa,1/max(1,_PixelsPerTile),beachScale);
     col=lerp(col,coast.albedo*terrainRelief.rgb,coast.coverage*_ShowBanks*naturalView*(1-inundatedWeight));
     #ifdef ORBIS_LOCAL_SURFACE
     float3 bankRadial=LocalDirection(chartCoordinate);
     TownBank bank=TownBankSample(bankRadial,edgeDistance,_PixelsPerTile,naturalView*(1-inundatedWeight)*(1-frozen));
     col=TownLooseEarth(bank,bankRadial,col,waterMask,surfaceWetness,sediment);
     #endif
     // SWE wet-shore capillary darkening & sheen band on dry lowlands bordering floodwater (zero effect outside active SWE).
     float sweWetShore=0;
     #ifndef ORBIS_FLAT_NO_SWE
     if(swe.weight>.001&&baseWaterMask<.99)
     {
      float dampRim=saturate(smoothstep(.003,.055,swe.deltaEta)+smoothstep(.02,.18,swe.foam)*.45)*(1-inundatedWeight*.72);
      sweWetShore=dampRim*swe.weight*(1-baseWaterMask)*naturalView;
      col=lerp(col,col*float3(.58,.60,.62),sweWetShore*.68);
     }
     #endif
     float3 prelitGround=col;
     col*=illumination;
     if(sweWetShore>.001)
     {
      float wetSheen=pow(saturate(dot(normalize(localSun+surfaceView),float3(0,0,1))),16)*saturate(localSun.z);
      col+=illumination*FlatColor(float3(.55,.65,.70))*wetSheen*sweWetShore*.22;
     }
     float3 riverBedBase=FlatMaterialColor(floor(geo.g+.5))*lerp(.72,.88,channel.influence)*lerp(float3(1,1,1),terrainRelief.rgb,channel.influence*naturalView*.82);
     float3 bottom=lerp(riverBedBase,prelitGround,inundatedWeight*naturalView);
     float3 waterColor=FlatColor(float3(.20,.43,.55))*illumination;
     // The uniform switch skips optics without exposing padded land under water.
     float3 waterLight=localSun,waterView=surfaceView;
     if(_ShowWater>.5)
     {
      FlatWaterSurfaceData waterSurface;
      float basinKindForWater=lerp(areaOptics.a,swe.hazardKind<1.5?4.0:3.0,inundatedWeight*step(.5,1-step(.01,wetSupport)));
      waterColor=FlatWaterShadeCore(cell,mixing,field,bottom,illumination,waterView,waterLight,_WaveAmount*(1-waterIce),basinKindForWater,coast,channel,swe,inundatedWeight,waterMask,waterSurface);
      // Emphasize channels only while their physical width is unresolved.
      // The optical weight also fades across the submerged bank at a mouth.
      float riverPixels=2*riverRadius*_PixelsPerTile;
      float exposedReach=max(1-smoothstep(-max(.04,aa),0,field.g),marineSupport);
      float tint=saturate(_RiverTint)*channel.influence*(1-inundatedWeight)*exposedReach*(1-smoothstep(1.5,5,riverPixels));
      waterColor=lerp(waterColor,FlatColor(float3(.17,.43,.62))*illumination,tint);
      [branch] if(waterMask>.001&&lakeIce<.999)
      {
       // An optical bed below the coarse terrain still reflects at sea level.
       float waterHeight=lerp(field.r+field.b,0,coast.surveyDepthWeight);
       #ifdef ORBIS_SCROLL_SURFACE
       if(_ScrollMorph>.999&&_ScrollRelief.x>.05)
        waterHeight=dot(world-_ScrollNormal,_ScrollNormal)/max(1e-9,_ScrollHeightScale*_ScrollRelief.w);
       #endif
       waterHeight+=swe.deltaEta;
       float reflectionDetail=_DetailWeight*naturalView*(1-waterIce)*waterMask;
       waterColor=FlatReflectWater(waterColor,cell,field,waterHeight,waterView,waterLight,illumination,waterSurface,_FlatClouds*_SkyReady,reflectionDetail);
       #ifdef ORBIS_LOCAL_SURFACE
       waterColor=TownBankRipples(bank,bankRadial,waterColor,illumination,waterLight,channel.flow,channel.influence,_WaveAmount);
       #endif
      }
     }
     col=FlatGongbiWash(col,cell,_PixelsPerTile,naturalView);
     col=lerp(col,waterColor,waterMask);
     // Keep unresolved channels visible through the same daylight and cloud pass.
     float exposed=max(1-smoothstep(-.04,.08,field.g),channel.influence*marineSupport)*(1-waterIce);
     col=lerp(col,FlatColor(float3(.15,.40,.56))*illumination,overviewInk*(1-closeRiver)*exposed*.79);
    }
    else col*=illumination;
    if(_RiverMap>.5)col=FlatRiverMapColor(cell,_InfoTex,info.g,field,aa,overviewInk,surveyLake);
    float snowAndCap=max(polarIce,snowSurface);
    if(snowAndCap>.001)col=lerp(col,FlatPolarIceColor(i.uv,waterMask)*illumination*lerp(terrainRelief.rgb,1,waterMask),snowAndCap);
    if(lakeIce>.001)col=lerp(col,FlatLakeIceColor(FlatRadial(i.uv),groundPixelKm)*illumination,lakeIce);
    // An explicitly requested contour or bathymetry overlay remains readable.
    float contourStrength=max(_ShowContours,_DrawHeight)*smoothstep(3,5,_PixelsPerTile)*terrainView;
    [branch] if(contourStrength>0)
    {
     float major;float contour=FlatContour(landBed,_ContourInterval,_PixelsPerTile,major);
     float gentleSlope=FlatGentleContourWeight(terrainGradient);
     float landContour=contour*lerp(1-waterMask,1,_DrawHeight);
     landContour*=lerp(gentleSlope*lerp(1,.72,_DetailWeight),1,_DrawHeight);
     col=lerp(col,FlatColor(float3(.31,.30,.24))*illumination,landContour*contourStrength*lerp(.23,.42,major));
     float depthMajor;float depthContour=FlatContour(-field.b,_ContourInterval,_PixelsPerTile,depthMajor);
     float depthContourStrength=waterMask*step(.01,field.g)*(1-waterIce)*_Bathymetry*(1-_DrawHeight)*gentleSlope;
     col=lerp(col,FlatColor(float3(.075,.27,.36))*illumination,depthContour*depthContourStrength*contourStrength*lerp(.12,.23,depthMajor));
    }
    if(_Political>.5)
    {
     col=FlatPoliticalSurface(col,_OwnerTex,_CityTex,waterMask,illumination,
         cell,_PixelsPerTile,landBed,landformRise,field.b,field.g,overviewInk*(1-closeRiver),
         macroAlbedo,atlasLake,1-smoothstep(-aa,aa,field.g),max(snowSurface,waterIce),terrainRelief,paperCoverage,river,riverBank);
    }

    if(naturalView>.5 && paperCoverage<1)
    {
     float3 printedGround=col;
     float skyWeight=1;
     #ifdef ORBIS_SCROLL_SURFACE
     skyWeight=smoothstep(.08,.50,_ScrollMorph);
     #endif
     float4 cloud=FlatCloudColumn(i.uv);
     FlatPrecipitation weather=(FlatPrecipitation)0;
     // The globe uses volumetric weather. The surface overlay contributes only once unfolding starts.
     [branch] if(skyWeight>0)
     {
      weather=FlatSamplePrecipitation(i.uv,cell,cloud,_PixelsPerTile,skyWeight);
      col=lerp(col,FlatRainOnSurface(col,weather,waterMask,frozen,illumination),skyWeight);
      // Keep the same liquid/snow distinction on uncovered earth beyond the
      // street sheet. A broad, cool sky lobe is strongest at grazing angles.
      [branch] if(weather.rain>.001)
      {
       float moisture=weather.rain*skyWeight*(1-waterMask)*(1-saturate(frozen+snowSurface));
       float grazing=1-saturate(surfaceView.z);
       float drainage=1-smoothstep(.025,.24,length(terrainGradient));
       float broad=.026+.054*grazing+.021*drainage;
       float3 wetSky=FlatColor(float3(.55,.645,.71))*illumination;
       col=lerp(col*(1-.062*moisture),wetSky,moisture*broad);
       col+=wetSky*(weather.ripple*.17+weather.spray*.085)*moisture*drainage;
      }
     }
     float structure=floor(info.b+.5);
     // A visible road mesh replaces its own symbol. Adjacent roads still read 5 as a connected road.
     if(structure==5)structure=0;
     float2 structureOffset=f-.5;
     #ifdef ORBIS_LOCAL_SURFACE
     if(structure>.5&&structure<2.5)
      structureOffset.y/=lerp(1,FlatArtworkLatitudeScale(uv.y),_LocalPhysicalArtwork);
     #endif
     if(structure>.5&&structure<2.5&&_PixelsPerTile>=4)
     {
      float2 q=abs(structureOffset);float mark=0;
      if(structure<1.5)mark=(1-step(.22,q.x))*(1-step(.22,q.y));
      else mark=(1-step(.34,q.x))*(1-step(.30,q.y))*step(.45,frac((structureOffset.y+.5)*5));
      col=lerp(col,FlatColor(structure<1.5?float3(.96,.83,.53):float3(.73,.66,.46))*illumination,mark*.9*(1-_DetailWeight));
     }
     [branch] if(structure>2.5&&_PixelsPerTile>2)
      col=PDRoad(col,cell,cellPerPixel,waterMask,structure>3.5,illumination);
     // Each prop quantizes in its latitude-corrected art frame. Quantizing the
     // geographic receiver first discards most crown rows near the poles.
     // Keep physical weather, ground, roads and water optics on the uncovered
     // banks. The replacement street already owns props, life and shadows.
     [branch] if(_DetailWeight>0 && !PhysicalStreetOpaque())
     {
      // Snow lies under branches and buildings. Frozen water hides aquatic life.
      float permanentIce=max(polarIce,landSnow*snowSurface/max(.00001,snowCover));
      col=lerp(col,PixelAmbientLife(col,cell,field,waterMask,info,illumination),_DetailWeight*(1-max(permanentIce,lakeIce)));
      float propWeight=_DetailWeight*(1-permanentIce);
      if(propWeight>.0001)col=lerp(col,PixelProps(col,cell,field,waterMask,structure,illumination,plantView),propWeight);
     }
     float night=1-FlatDayWeight(FlatRadial(i.uv));
     float town=1-step(.5,abs(structure-1));
     col+=TownNightEmission(i.uv,uv,_PixelsPerTile,town*exp(-dot(structureOffset,structureOffset)*14)*.75,
         night*_FlatNightLights,waterMask,townSurfaceFacing,cloud.rg,_FlatClouds*_SkyReady);
     [branch] if(skyWeight>0)
      col=lerp(col,FlatSkyComposite(col,i.uv,cloud,_PixelsPerTile,weather,illumination),skyWeight);
     // Ink is printed on top of atmospheric effects, lights and near-field symbols.
     if(paperCoverage>0)col=lerp(col,printedGround,paperCoverage);
    }
#endif
#ifdef ORBIS_LOCAL_SURFACE
    if(_ScrollMorph>=1)
    {
     if(_Grid>.5)
     {
      col=lerp(col,FlatColor(float3(.20,.24,.21)),FlatGridLine(cell,cellPerPixel,4)*.24*(1-waterMask));
      col*=1-FlatGridLine(cell,cellPerPixel,1)*.10*(1-waterMask);
     }
     col=lerp(col,FlatColor(float3(.94,.84,.53)),FlatFootprintInk(cell,cellPerPixel,_LocalEditFootprint));
     if(_LocalFocus.w>0)
     {
      // Projected world coordinates are affine in screen pixels at the local endpoint,
      // even on a raised triangle or across a date-line/pole UV discontinuity.
      float2 delta=(projected-_LocalFocus.xy)*_LocalFocus.z;
      float corners=FlatFocusCorners(delta,_LocalFocus.w);
      col=lerp(col,FlatColor(float3(1,.91,.61)),corners*.98);
     }
    }
    else
#endif
    {
    if(_Grid>.5&&_PixelsPerTile>=4)
    {
     float2 z=frac(cell/4);float zoneWidth=min(.035,1/max(4,_PixelsPerTile*4));
     float zoneMask=max(1-step(zoneWidth,z.x),1-step(zoneWidth,z.y));
     col=lerp(col,FlatColor(float3(.20,.24,.21)),zoneMask*.24*(1-waterMask));
     if(_PixelsPerTile>=16){float tileMask=max(1-step(.5/_PixelsPerTile,f.x),1-step(.5/_PixelsPerTile,f.y));col*=1-tileMask*.10*(1-waterMask);}
    }
    if (_SelectedPoint.z>.5)
     col=lerp(col,FlatColor(float3(1,.91,.61)),FlatPointInk(i.uv));
    else
    {
    float selected=1-step(.5,max(abs(id.x-_Selected.x),abs(id.y-_Selected.y)));
    float selectionWidth=min(.20,1.5/max(1,_PixelsPerTile));
    float rim=1-step(selectionWidth,min(min(f.x,f.y),min(1-f.x,1-f.y)));
    col=lerp(col,FlatColor(float3(1,.91,.61)),selected*rim*.95);
    float2 selectedZone=cell-_Selected.zw;
    float inZone=step(0,selectedZone.x)*step(0,selectedZone.y)*step(selectedZone.x,4)*step(selectedZone.y,4);
    float zoneRim=1-step(selectionWidth,min(min(selectedZone.x,selectedZone.y),min(4-selectedZone.x,4-selectedZone.y)));
    col=lerp(col,FlatColor(float3(.94,.84,.53)),inZone*zoneRim*.7);
    }
    }
    #if defined(ORBIS_SCROLL_SURFACE) && defined(UNITY_COLORSPACE_GAMMA)
    // Native volume/display always consumes linear scene radiance, including its flat endpoint.
    col=GammaToLinearSpace(max(0,col));
    #endif
    return float4(max(0,col),1);
   }
#endif
