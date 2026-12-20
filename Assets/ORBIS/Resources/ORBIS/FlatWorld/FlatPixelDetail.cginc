#ifndef ORBIS_FLAT_PIXEL_DETAIL
#define ORBIS_FLAT_PIXEL_DETAIL
// Presentation only: 32 artwork pixels per authoritative Tile. No new simulation cells.
float _DetailWeight;
// Camera-scoped forestry: 1 uses aggregate ground colour, 2 uses geographic meshes, 3 hides vegetation.
float _OrbisPhysicalTreeMode;
#if defined(ORBIS_GEOMETRY_PLANTS) && defined(ORBIS_LOCAL_SURFACE)
float _FlatStreetCoverage;
bool PhysicalStreetOpaque() { return _FlatStreetCoverage>=.999; }
#else
bool PhysicalStreetOpaque() { return false; }
#endif
#include "FlatSettlementSilhouette.cginc"
#include "FlatTreePlacement.cginc"
UNITY_DECLARE_TEX2D_NOSAMPLER(_EarthTreeBanks);
float _TreeBankRiverReady;
float4 FlatCachedTreeBankAndRiver(float2 id,float gridShore)
{
 if(_TreeBankRiverReady<.5 && _EarthStraitReady+_EarthLakeReady<.5)return float4(gridShore,0,8,0);
#ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
 id.x-=floor(id.x/_MapSize.x)*_MapSize.x;
 float4 bank=_EarthTreeBanks.Load(int3(id,0));
#else
 float4 bank=FlatPresentationSample(_EarthTreeBanks,(id+.5)*_MapSize.zw,0);
#endif
 float2 coast=bank.y>0?bank.xy:float2(gridShore,0);
 return float4(coast,bank.zw);
}
float2 FlatCachedTreeBank(float2 id,float gridShore)
{return FlatCachedTreeBankAndRiver(id,gridShore).xy;}
float3 PDPaint(float3 col,float3 ink,float mask){return lerp(col,FlatColor(ink),saturate(mask));}
#include "FlatEcologyDetail.cginc"
#include "FlatVegetationWind.cginc"
#ifndef ORBIS_GEOMETRY_PLANTS
// Analytic artwork is retained only for the isolated editor probes.
#include "FlatVegetationArt.cginc"
#endif
#include "FlatPlantProjection.cginc"
float3 FlatVegetation(float3 col,float2 cell,float canopy,float pixelsPerTile,PDPlantView view,float channelEdge)
{
 if(_Vegetation<.5||_OrbisPhysicalTreeMode>1.5)return col;
 #ifdef ORBIS_GEOMETRY_PLANTS
 // Keep a continuous forest/soil tint when the camera is too far out for individual trees.
 return FlatVegetationCover(col,canopy);
 #else
 float4 plant=FlatCanopyPlacement(cell);
 float scale=lerp(1,FlatArtworkLatitudeScale(plant.y*_MapSize.w),_LocalPhysicalArtwork);
 float2 offset=PDPlantPixel(view,cell,plant.xy,scale)/16;
 float edge=channelEdge>.70?8:FlatPlantRiverEdge(plant.xy,pixelsPerTile);
 return FlatCanopyColor(col,cell,canopy,pixelsPerTile,plant.zw,offset,edge);
 #endif
}
float3 FlatVegetation(float3 col,float2 cell,float canopy,float pixelsPerTile,PDPlantView view)
{return FlatVegetation(col,cell,canopy,pixelsPerTile,view,0);}
#include "FlatAmbientLife.cginc"
#ifndef ORBIS_GEOMETRY_PLANTS
float PDTreeSizeAt(float2 id,float4 placement,float4 info,float4 ecology,bool directProbe)
{
 if((!directProbe&&_OrbisPhysicalTreeMode>.5)||info.b>.5||(info.g>.5&&info.g<4.5))return 0;
 float2 root=placement.xy/32,uv=(id+root)*_MapSize.zw;
 float4 field=FlatVisualSample(float4(uv,0,0));
 float density=saturate((field.a-.20)*1.25)*FlatTreeDensity(ecology.r);
 float2 canonical=id;canonical.x-=floor(canonical.x/_MapSize.x)*_MapSize.x;
 float occupancy=ecology.r<-.5?placement.w:PDHash(canonical+float2(39.17+ecology.a*17,87.23));
 if(occupancy>density||density<=0||field.g>-.18)return 0;
 // A root is a geographic point. Its surveyed bank and river clearance stay fixed
 // while a crown, shadow or reflection crosses pixels with different screen footprints.
 float4 cached=FlatCachedTreeBankAndRiver(id,field.g);
 float2 bankSurvey=cached.xy;
#ifdef ORBIS_DIRECT_TREE_BANK_TEST
 // Synthetic editor controls can put a root at an arbitrary point within the cell.
 if(directProbe)bankSurvey=FlatEarthTreeBank(uv,info.g,field.g);
#endif
 float shore=bankSurvey.x;
 if(shore>=0)return 0;
 float size=placement.z;
 float surveyed=bankSurvey.y;
 if(surveyed>0)
 {
  // The 32-pixel tree is a map symbol. Allow 1.5 km of coastal overhang,
  // then scale its full 21 x 40-pixel outer extent about the geographic foot.
  float cellKm=40030.2*_MapSize.z;
  float pixelKm=cellKm*FlatTreeLatitudeScale(id,placement.y)/32;
  float coastalSize=(1.5-shore*cellKm)/(length(float2(21,40))*pixelKm);
  size=lerp(size,min(size,coastalSize),surveyed);
 }
 float bank;
#ifdef ORBIS_DIRECT_TREE_BANK_TEST
 if(directProbe||_TreeBankRiverReady<.5)bank=FlatPlantRiverEdge(id+root,_PixelsPerTile);
 else
#else
 [branch] if(_TreeBankRiverReady<.5)bank=FlatPlantRiverEdge(id+root,_PixelsPerTile);
 else
#endif
 {
  float2 edgeRadius=cached.zw;
  float stage=edgeRadius.y>.00001?FlatRiverStage(id+root):1;
  bank=edgeRadius.x+edgeRadius.y-FlatRiverDisplayRadius(FlatRiverActiveRadius(edgeRadius.y,stage),_PixelsPerTile);
 }
 if(bank<.15)return 0;
 // Cap the whole map symbol at the geographic bank. The same sized tree
 // supplies its upright artwork, cast shadow and reflection.
 float extent=length(float2(21,40))*FlatTreeLatitudeScale(id,placement.y)/32;
 return min(size,bank/max(.0001,extent));
}
float PDTreeSize(float2 id,float4 placement,float4 info,float4 ecology)
{return PDTreeSizeAt(id,placement,info,ecology,false);}
bool PDTreeAvailable(float2 id,float4 placement,float4 info,float4 ecology)
{return PDTreeSize(id,placement,info,ecology)>0;}
#endif
static const float PDSettlementHeightProjection=.46947156;
struct PDSettlementShadowWind
{
 float2 roofShift;
 float2 awningShift;
 float dirX,flagLen,flagTipOffset;
};
// Precompute per-settlement shadow wind once outside the 6-slice shadow loop (zero trig inside shadow taps).
PDSettlementShadowWind PDSettlementPrecomputeShadowWind(float2 wind,float seed)
{
 PDSettlementShadowWind p=(PDSettlementShadowWind)0;
 float windMag=length(wind);
 float breeze=smoothstep(.15,.75,windMag);
 float storm=smoothstep(.55,1.85,windMag);
 float phase=_SkyClock*(4.2+6.8*storm)+seed*6.283185307;
 float sPhase,cPhase;
 sincos(phase,sPhase,cPhase);
 p.roofShift=float2(clamp(wind.x*.22*storm+(sPhase*.30+cPhase*.20)*storm,-.95,.95),clamp(wind.y*.10*storm,-.35,.35));
 p.awningShift=float2(clamp(wind.x*.22,-.5,.8),lerp(.45,-.35,saturate(windMag*.45))+sPhase*(breeze*.38+storm*.72)*.75);
 p.dirX=windMag>.08?(wind.x>=0?1:-1):(seed<.5?1:-1);
 p.flagLen=lerp(1.8,5.4,saturate(breeze*.45+storm*.75));
 p.flagTipOffset=lerp(-1.3,.30*clamp(wind.y,-1.1,1.1),saturate(breeze*.55+storm*.65))-cPhase*(breeze*.38+storm*.95);
 return p;
}
float PDBoxAA(float2 p,float2 lo,float2 hi)
{
 float2 a=saturate((p-lo+.35)/.70)*saturate((hi-p+.35)/.70);
 return a.x*a.y;
}
float2 PDSettlementShadowBox(float2 q,float2 roofShift)
{
 float wall=PDBoxAA(q,float2(7,5),float2(26,16));
 float2 rq=q-roofShift*saturate((q.y-15.5)/12.5);
 float roof=PDBoxAA(rq,float2(3,14),float2(29,28));
 return float2(wall,roof);
}
float PDSettlementShadowExtras(float2 q,PDSettlementShadowWind p)
{
 float awning=PDBox(q-p.awningShift*saturate((q.x-25)*.25),float2(25,11),float2(29.2,15));
 float pole=PDBox(q,float2(22.0,26),float2(23.1,30.6));
 float along=(q.x-22.5)*p.dirX;
 float alongNorm=saturate(along/max(1.0,p.flagLen));
 float flag=step(.2,along)*step(along,p.flagLen)*step(abs(q.y-(28.8+p.flagTipOffset*alongNorm)),lerp(1.15,.50,alongNorm));
 return max(awning,max(pole,flag));
}
float2 PDSettlementGeometry(float2 q,float2 wind,float seed)
{
 PDSettlementState s=PDSettlementEvaluate(q,wind,seed);
 return float2(s.wall,max(max(s.roof,s.eave),max(s.awning,max(s.pole,s.flag))));
}
float2 PDSettlementGeometry(float2 q)
{return PDSettlementGeometry(q,0,0);}
float PDSettlementCastShadow(float2 ground,float2 direction,float2 wind,float seed)
{
 PDSettlementShadowWind wp=PDSettlementPrecomputeShadowWind(wind,seed);
 float coverage=0;
 [loop] [fastopt] for(int slice=0;slice<6;slice++)
 {
  float height=slice*1.5;
  float2 samplePoint=ground-direction*height;
  float2 geometry=PDSettlementShadowBox(samplePoint,wp.roofShift);
  float extras=PDSettlementShadowExtras(samplePoint,wp);
  coverage=max(coverage,max(geometry.x*step(height,4.5),max(geometry.y,extras)));
 }
 return coverage;
}
float PDSettlementCastShadow(float2 ground,float2 direction)
{return PDSettlementCastShadow(ground,direction,0,0);}
#include "FlatGroundCover.cginc"
// Evaluate neighbouring casters before painting ANY artwork. The receiver cell
// never clips a silhouette; the source cell owns occupancy, shape and sunlight.
float PixelPropShadow(float2 cell)
{
 float coverage=0;float2 id=floor(cell);
 float3 sun=normalize(_FlatSun+float3(0,1e-7,0));
 float2 nearEdge=abs(frac(cell)-.5);
 if(max(nearEdge.x,nearEdge.y)>.36)
 {
  // Only low-angle shadows can arrive from two tiles away. Shift the same
  // nine-source window towards the sun at a receiving tile's outer edge.
  float2 uv=(id+.5)*_MapSize.zw;
  float3 receiverSun=FlatGeographicLight(uv,sun);
  id=floor(cell+.14*receiverSun.xy*float2(1,FlatArtworkLatitudeScale(uv.y)));
 }
 [loop] [fastopt] for(int row=1;row>=-1;row--)
 [loop] [fastopt] for(int column=-1;column<=1;column++)
 {
  float2 root=id+float2(column,row);
  if(root.y<0||root.y>=_MapSize.y)continue;
  float2 uv=(root+.5)*_MapSize.zw;
  float4 info=tex2Dlod(_InfoTex,float4(uv,0,0))*255;
  #if defined(ORBIS_INSTANCE_FOREST) || defined(ORBIS_GEOMETRY_PLANTS)
  // Tree instances cast their own shadows. A settlement is the only remaining caster here.
  [branch] if(info.b<=.5||info.b>=1.5)continue;
  #endif
  float scale=FlatArtworkLatitudeScale(uv.y);
  float2 q=(cell-root)*32;
  float3 localSun=FlatGeographicLight(uv,sun);
  float height=localSun.z;
  float daylight=smoothstep(-.04,.18,height);
  if(daylight<.001)continue;
  float2 direction=-localSun.xy/max(.25,height);
  float mask=0;
  if(info.b>.5&&info.b<1.5)
  {
   q.y=16+(q.y-16)/scale;
   float2 canonicalRoot=root;canonicalRoot.x-=floor(canonicalRoot.x/_MapSize.x)*_MapSize.x;
   float sSeed=PDHash(canonicalRoot+float2(17.3,53.7));
   float sStorm;
   float2 sWind=PDSettlementWind(canonicalRoot,sSeed,sStorm);
   mask=PDSettlementCastShadow(q,direction,sWind,sSeed)*.27;
  }
  #if !defined(ORBIS_INSTANCE_FOREST) && !defined(ORBIS_GEOMETRY_PLANTS)
  else if(info.b<.5&&!(info.g>.5&&info.g<4.5))
  {
   float4 placement=PDTreePlacement(root);
   scale=FlatTreeLatitudeScale(root,placement.y);
   float tree;
   float4 ecology=FlatEcologyData(uv,info,tree);placement.w=ecology.a;
   q.y=placement.y+(q.y-placement.y)/scale;
   float2 offset=q-placement.xy;
   if(any(abs(offset)>42*placement.z))continue;
   float size=PDTreeSize(root,placement,info,ecology);
   if(size<=0)continue;
   float2 ground=offset/size;
   if(any(abs(ground)>42))continue;
   float shore=1-smoothstep(.2,1.2,-FlatVisualSample(float4(uv,0,0)).g);
   float species=PDTreeSpecies(ecology,info,shore,tree);
   float foliage=FlatVegetationSeason(root+.5).y;
   float2 wind=PDVegetationWind(root,placement.w);
   mask=PDTreeCastShadow(ground,localSun,species,placement.w,foliage,wind)*.30;
  }
  #endif
  coverage=max(coverage,mask*daylight);
 }
 return coverage;
}
#ifndef ORBIS_GEOMETRY_PLANTS
float4 PDTreeArtwork(float2 pixel,float2 id,float species,float seed,float leaf,float3 light,float3 localSun)
{
 id.x-=floor(id.x/_MapSize.x)*_MapSize.x;
 float2 wind=PDVegetationWind(id,seed);
 float2 edge;float3 surface;
 float4 crown=PDTreeCrown(pixel,species,seed,leaf,wind,edge,surface);
 float trunk=PDTreeTrunk(pixel,species,seed,wind);
 float3 foliage=PDTreeFoliage(crown.xyz,surface,species,seed,localSun,edge);
 foliage=lerp(foliage*float3(1.30,.78,.45),foliage,leaf);
 float3 col=PDPaint(0,PDTreeBark(pixel,species,seed,wind)*light,trunk);
 col=PDPaint(col,foliage*light,crown.a);
 return float4(col,saturate(crown.a+trunk));
}
#endif
float4 PDSettlementArtwork(float2 q,float3 light,float2 wind,float seed)
{
 float3 col=0;
 PDSettlementState s=PDSettlementEvaluate(q,wind,seed);
 float wall=s.wall;
 float board=step(1,fmod(q.y,4));col=PDPaint(col,lerp(float3(.30,.20,.12),float3(.59,.43,.25),board)*light,wall);
 float awningStripe=step(1,fmod(floor(q.x+q.y*.25),2));
 col=PDPaint(col,lerp(float3(.70,.24,.18),float3(.90,.82,.66),awningStripe)*light,s.awning);
 col=PDPaint(col,float3(.26,.19,.12)*light,s.eave);
 float roofMask=s.roof;
 float2 rq=s.roofQ;
 col=PDPaint(col,float3(.19,.16,.10)*light,roofMask);
 float interior=PDBox(rq,float2(4,16),float2(28,27));
 float shingle=step(1,fmod(rq.y,3))*step(1,fmod(rq.x+floor(rq.y/3)*3,6));
 col=PDPaint(col,lerp(float3(.42,.28,.12),float3(.69,.48,.21),shingle)*light,interior);
 col=PDPaint(col,float3(.82,.65,.32)*light,PDBox(rq,float2(4,26),float2(28,28)));
 col=PDPaint(col,float3(.13,.12,.10)*light,PDBox(q,float2(14,5),float2(19,13)));
 col=PDPaint(col,float3(.92,.73,.33)*light,PDBox(q,float2(9,9),float2(12,12))+PDBox(q,float2(22,9),float2(25,12)));
 col=PDPaint(col,float3(.38,.31,.22)*light,s.pole);
 float3 flagCol=lerp(float3(.78,.20,.17),float3(.92,.72,.26),step(.5,frac(seed*5.3)))*(.88+.18*saturate(s.flagWave+.5));
 col=PDPaint(col,flagCol*light,s.flag);
 return float4(col,PDSettlementOpacity(s));
}
float4 PDSettlementArtwork(float2 q,float3 light)
{return PDSettlementArtwork(q,light,0,0);}
#if !defined(ORBIS_INSTANCE_FOREST) && !defined(ORBIS_GEOMETRY_PLANTS)
float3 PDPaintGeographicTrees(float3 col,float2 cell,float3 light,PDPlantView plantView)
{
 float2 id=floor(cell);
 float artworkScale=FlatArtworkLatitudeScale((id.y+.5)*_MapSize.w);
 float nearestRoot=1e10;
 float2 first=id-1,last=id+1;
 if(plantView.weight>0)
 {
  float2 dx,dy;FlatCellScreenDerivatives(cell,dx,dy);
  float extent=48*PDPlantArtSize(plantView,artworkScale)/plantView.chartPerPixel;
  float2 reach=min(1.65,sqrt(dx*dx+dy*dy)*extent);
  // PDTreePlacement keeps the foot between these fractions of its owning tile.
  first=min(first,ceil(cell-reach-float2(.75,.64)));
  last=max(last,floor(cell+reach-float2(.25,.18)));
 }
 [loop] [fastopt] for(int row=(int)last.y;row>=(int)first.y;row--)
 [loop] [fastopt] for(int column=(int)first.x;column<=(int)last.x;column++)
 {
  float2 treeId=float2(column,row);
  if(treeId.y<0||treeId.y>=_MapSize.y)continue;
  float4 placement=PDTreePlacement(treeId);
  float localScale=FlatTreeLatitudeScale(treeId,placement.y);
  float2 offset=floor(PDPlantPixel(plantView,cell,treeId+placement.xy/32,localScale));
  if(!PDTreeInDrawBounds(offset/placement.z))continue;
  float2 centreUV=(treeId+.5)*_MapSize.zw;
  float4 rootInfo=tex2Dlod(_InfoTex,float4(centreUV,0,0))*255;
  float tree;
  float4 ecology=FlatEcologyData(centreUV,rootInfo,tree);placement.w=ecology.a;
  float size=PDTreeSize(treeId,placement,rootInfo,ecology);
  if(size<=0)continue;
  float2 treePoint=offset/size;
  if(!PDTreeInDrawBounds(treePoint))continue;
  float shore=1-smoothstep(.2,1.2,-FlatVisualSample(float4(centreUV,0,0)).g);
  float species=PDTreeSpecies(ecology,rootInfo,shore,tree);
  float leaf=FlatVegetationSeason(treeId+.5).y;
  float rootDepth=treeId.y*32+placement.y;
  if(rootDepth>nearestRoot)continue;
  float3 localSun=FlatGeographicLight(centreUV,normalize(_FlatSun+float3(0,1e-7,0)));
  float4 art=PDTreeArtwork(treePoint,treeId,species,placement.w,leaf,light,localSun);
  if(art.a<.5)continue;
  nearestRoot=rootDepth;col=lerp(col,art.rgb,art.a);
 }
 return col;
}
#endif
float PDRoadConnection(float2 tile)
{
 if(tile.y<0||tile.y>=_MapSize.y)return 0;
 // Projected road cells keep their connection to the adjoining terrain marks.
 return step(2.5,tex2Dlod(_InfoTex,float4((tile+.5)*_MapSize.zw,0,0)).b*255);
}

float3 PDRoad(float3 col,float2 cell,float2 cellPerPixel,float waterMask,bool bridge,float3 light)
{
 float2 tile=floor(cell);
 float west=PDRoadConnection(tile+float2(-1,0)),east=PDRoadConnection(tile+float2(1,0));
 float south=PDRoadConnection(tile+float2(0,-1)),north=PDRoadConnection(tile+float2(0,1));
 // Use the same angular ground metric as the surveyed mesh.
 float2 metric=float2(max(.001,cos(((tile.y+.5)*_MapSize.w-.5)*UNITY_PI)),.5*_MapSize.x*_MapSize.w);
 float2 p=(cell-tile-.5)*metric;
 float horizontal=west+east,vertical=south+north;
 float across;
 if(horizontal==1&&vertical==1)
 {
  float r=.32*min(metric.x,metric.y);
  float2 turn=p*float2(east-west,north-south);
  if(turn.x>=r)across=turn.y>=r?min(abs(p.x),abs(p.y)):abs(p.y);
  else if(turn.y>=r)across=abs(p.x);
  else across=abs(length(turn-r)-r);
 }
 else
 {
  float2 offset=p-clamp(p,-.5*metric*float2(west,south),.5*metric*float2(east,north));
  across=min(length(float2(offset.x,p.y)),length(float2(p.x,offset.y)));
 }
 // A distant, unprojected road is the same map symbol as a surveyed
 // street. Never resurrect the old paired wheel tracks between LODs.
 float footprint=max(.0001,max(cellPerPixel.x*metric.x,cellPerPixel.y*metric.y));
 float aa=min(.5*footprint,.11*min(metric.x,metric.y));
 float halfWidth=bridge?.046:.034;
 float width=max(halfWidth,min(.64*footprint,.20*min(metric.x,metric.y)));
 float coverage=1-smoothstep(max(0,width-aa),width+aa,across);
 float casing=smoothstep(max(0,width*.78-aa),width*.78+aa,across);
 // Same face and casing as CityStreetInk. Retain land masking and the
 // continuous bridge deck, including on either side of a wrapped tile.
 float3 face=bridge?float3(255,236,169):float3(252,250,244);
 float3 edge=bridge?float3(221,185,109):float3(194,190,179);
 float3 ink=lerp(face,edge,casing)/255;
 return lerp(col,FlatColor(ink)*light,saturate(coverage*smoothstep(2,7,_PixelsPerTile)*(bridge?1:1-waterMask)));
}

float3 PixelProps(float3 col,float2 cell,float4 field,float waterMask,float structure,float3 light,PDPlantView plantView)
{
 if(_OrbisPhysicalTreeMode>.5&&_OrbisPhysicalTreeMode<1.5)
  col=FlatVegetation(col,cell,field.a,_PixelsPerTile,plantView);
 col*=1-PixelPropShadow(cell);
 // Only editor art probes exercise the earlier silhouette pipeline.
 #if !defined(ORBIS_INSTANCE_FOREST) && !defined(ORBIS_GEOMETRY_PLANTS)
 col=PDPaintGeographicTrees(col,cell,light,plantView);
 #endif
 float2 id=floor(cell),q=PDStructurePixel(cell);
 if(structure>.5 && structure<1.5)
 {
  float2 canonicalId=id;canonicalId.x-=floor(canonicalId.x/_MapSize.x)*_MapSize.x;
  float sSeed=PDHash(canonicalId+float2(17.3,53.7));
  float sStorm;
  float2 sWind=PDSettlementWind(canonicalId,sSeed,sStorm);
  float4 art=PDSettlementArtwork(q,light,sWind,sSeed);col=lerp(col,art.rgb,art.a);
 }
 else if(structure>1.5 && structure<2.5)
 {
  float plot=PDBox(q,float2(2,2),float2(30,30));
  col=PDPaint(col,lerp(float3(.28,.19,.105),float3(.43,.30,.16),step(1,fmod(q.y,5)))*light,plot);
  float crop=step(1,fmod(q.x,6))*(1-step(4,fmod(q.x,6)))*step(2,fmod(q.y,5))*(1-step(4,fmod(q.y,5)));
  col=PDPaint(col,float3(.36,.50,.16)*light,crop*plot);
  col=PDPaint(col,float3(.65,.50,.27)*light,PDFarmFence(q));
 }
 return col;
}
float3 PixelProps(float3 col,float2 cell,float4 field,float waterMask,float structure,float3 light)
{return PixelProps(col,cell,field,waterMask,structure,light,PDGroundView());}
#endif
