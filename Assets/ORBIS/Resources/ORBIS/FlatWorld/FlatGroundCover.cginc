#ifndef ORBIS_FLAT_GROUND_COVER
#define ORBIS_FLAT_GROUND_COVER

#ifdef ORBIS_LOCAL_SURFACE
#include "TownGroundDetail.cginc"
#endif

#ifndef ORBIS_GEOMETRY_PLANTS
#ifdef ORBIS_LOCAL_SURFACE
// Set only around the camera render that also draws the physical blades.
float _OrbisGrassMeshWeight;

// Close to a settlement, a reed shares the residents' metre scale. Keep the
// same geographic root, seasonal growth and wind as the regional map symbol.
void PDPaintTownGroundPlant(inout float3 ground, float2 metres, float pixelSize, float2 wind,
                         float height, float variation, float3 leaves, bool reed, float flowers, float detail)
{
 float aa=max(.002,pixelSize*.65);
 // The regional symbol covers several metres; most of those fragments are bare
 // ground at this LOD. Bound all three curved stalks including their seed heads.
 float2 reach=height*(float2(.24,1)+abs(wind)*float2(.16,.055))+float2(.11,.10)+aa;
 [branch] if(abs(metres.x)<=reach.x && metres.y>=-aa && metres.y<=reach.y)
 {
  float stems=0, seedHeads=0, petals=0;
  [unroll] for(int stalk=-1;stalk<=1;stalk++)
  {
   float fan=(float)stalk;
   float h=height*(1-.20*abs(fan)+.08*fan*(variation-.5));
   float t=saturate(metres.y/h);
   float2 lean=float2(fan*.18+(variation-.5)*.12,0)+wind*float2(.16,.055);
   float2 base=float2(fan*.065,0), tip=base+float2(0,h)+h*lean;
   float2 p=metres-base-h*lean*t*t;
   float width=lerp(reed?.021:.040,reed?.015:.004,t);
   float edge=max(abs(p.x)-width,max(-p.y,p.y-h));
   stems=max(stems,1-smoothstep(-aa,aa,edge));
   float2 crown=metres-tip;
   if(reed)
    seedHeads=max(seedHeads,1-smoothstep(-aa,aa,length(float2(crown.x,max(0,abs(crown.y)-.055)))-.035));
   else if(flowers>0)
    petals=max(petals,1-smoothstep(-aa,aa,length(crown)-.043));
  }
  ground=PDPaint(ground,leaves,stems*detail);
  if(reed) ground=PDPaint(ground,float3(.37,.29,.17),seedHeads*detail);
  else if(flowers>0)
  {
   float3 petal=lerp(float3(.84,.79,.59),float3(.61,.51,.66),smoothstep(.35,.75,variation));
   ground=PDPaint(ground,petal,petals*flowers*detail);
  }
 }
}
#endif

float4 PDGroundPlantLayout(float variation,float growth,float cover)
{
 bool wetland=cover>9.5&&cover<10.5;
 // Leave room for the entire bent silhouette inside an eight-pixel clump.
 float2 anchor=float2(3+(wetland?0:floor(variation*2)),1+frac(variation*7)*.25);
 return float4(anchor,1+floor((2+variation*2)*growth),2+floor((1+variation*3)*growth));
}

float3 PDGroundPlant(float3 col,PDPlantView view,float2 cell,float2 source,float2 cluster,
                     float4 ecology,float cover,float growth,float patch,float detail,float channelEdge)
{
 float2 canonical=source;
 canonical.x-=floor(canonical.x/_MapSize.x)*_MapSize.x;
 float seed=PDHash(canonical+cluster*.127+ecology.a*23);
 bool wetland=cover>9.5&&cover<10.5;
 float density=.48;
 if(cover<.5)density=.10;
 else if((cover>1.5&&cover<4.5)||cover>10.5)density=.28;
 else if(cover>=4.5&&cover<=9.5)density=.24;
 // Growth and patch support can only reduce this density. Reeds have their own lottery.
 if(seed>(wetland?.80:density))return col;
 float variation=PDHash(canonical+cluster*.213+ecology.a*41+71);
 float4 plant=PDGroundPlantLayout(variation,growth,cover);
 float scale=FlatArtworkLatitudeScale((source.y+.5)*_MapSize.w);
 float2 anchor=(cluster*8+plant.xy)/32;
 anchor.y=.5+(anchor.y-.5)*scale;
 // A partial clump at a latitude-row edge is owned by the tile containing its root.
 if(view.weight>0&&(anchor.y<0||anchor.y>=1))return col;
 float2 root=source+anchor;
 float2 offset=PDPlantPixel(view,cell,root,scale);
 float2 p=floor(offset+plant.xy)-plant.xy+.5;
 if(p.x< -4.5||p.x>5.5||p.y< -1||p.y>8)return col;
 [branch] if(channelEdge<.55 && FlatPlantRiverEdge(root,_PixelsPerTile)<=0)return col;
 if(view.weight>0)
 {
  growth=FlatVegetationSeason(root).x;
  plant=PDGroundPlantLayout(variation,growth,cover);
  patch=FlatDetailNoise(FlatDetailPosition(root)*3.7+91);
 }
 density*=lerp(.35,1,smoothstep(.25,.68,patch));
 density*=lerp(.18,1,growth);
 if(!wetland&&seed>density)return col;
 float height=plant.z;
 float wetness=saturate(ecology.b);
 float windHeight=wetland?plant.w:height+1;
 float bend=saturate(p.y/max(1,windHeight));
 float2 wind=PDVegetationWind(canonical,variation);
 float3 grass=lerp(float3(.35,.43,.20),float3(.24,.41,.23),wetness);
 if(cover<.5)grass=float3(.47,.43,.28);
 if(cover>1.5&&cover<4.5)grass=lerp(float3(.46,.43,.23),float3(.52,.51,.28),variation);
 if(cover>10.5)grass=lerp(float3(.41,.47,.31),float3(.55,.55,.38),variation);
 grass=lerp(float3(.48,.40,.24),grass,growth);
 float meadow=(1-step(.5,abs(cover-1)))+(1-step(.5,abs(cover-11)));
 float flowerChoice=PDHash(canonical+cluster*.329+ecology.a*29+101);
 float flowers=meadow*step(flowerChoice,.13)*step(seed,density)*smoothstep(.22,.60,wetness)*growth*growth;
 float3 reedColor=lerp(float3(.47,.40,.25),lerp(float3(.24,.35,.20),float3(.43,.48,.23),variation),growth);
 #ifdef ORBIS_LOCAL_SURFACE
 float closeWeight=0;
 float3 closeColor=col;
 [branch] if(_TownFootprint.w>0 && _PixelsPerTile>96)
 {
  float tileRadians=6.283185307*_MapSize.z;
  float metresPerArtPixel=tileRadians*scale*_TownFootprint.w/32;
  float metresPerPixel=lerp(tileRadians/_PixelsPerTile,view.chartPerPixel,view.weight)*_TownFootprint.w;
  closeWeight=smoothstep(4,10,metresPerArtPixel/max(1e-5,metresPerPixel))*smoothstep(96,192,_PixelsPerTile);
  if(closeWeight>0)
  {
   float h=(wetland?lerp(.48,1.22,growth):lerp(.15,.46,growth))*lerp(.82,1.12,variation);
   PDPaintTownGroundPlant(closeColor,offset*metresPerArtPixel,metresPerPixel,wind,h,variation,
                          wetland?reedColor:grass,wetland,flowers,detail);
   if(closeWeight>=1)return closeColor;
  }
 }
 #endif
 float windSq=dot(wind,wind);
 // Root (p.y<=0) stays strictly pinned (bend==0); strong storm gusts lean and flatten blade tips downwind.
 p-=float2(wind.x*1.02,wind.y*.42)*bend*bend;
 p.y+=min(1.45,windSq*.15)*bend*bend;
 float stems=PDBox(p,float2(0,0),float2(1,height));
 stems=max(stems,PDBox(p,float2(-1,height-2),float2(0,height)));
 stems=max(stems,PDBox(p,float2(1,1),float2(2,height-1)));
 col=PDPaint(col,grass*.90,stems*step(seed,density)*detail*.58);
 col=PDPaint(col,grass*1.13,PDBox(p,float2(0,height-1),float2(1,height))*step(seed,density)*detail);

 float blossom=PDBox(p,float2(-1,height),float2(2,height+1));
 blossom=max(blossom,PDBox(p,float2(0,height-1),float2(1,height+2)));
 float3 petal=lerp(float3(.84,.79,.59),float3(.81,.65,.22),step(.33,variation));
 petal=lerp(petal,float3(.61,.51,.66),step(.72,variation));
 col=PDPaint(col,petal,blossom*flowers*detail*.9);

 if(wetland)
 {
  float reedHeight=plant.w;
  float reeds=PDBox(p,float2(0,0),float2(1,reedHeight));
  reeds=max(reeds,PDBox(p,float2(2,0),float2(3,reedHeight-1)));
  reeds=max(reeds,PDBox(p,float2(-1,1),float2(0,reedHeight-2)));
  col=PDPaint(col,reedColor,reeds*step(seed,.80)*detail);
  float heads=PDBox(p,float2(0,reedHeight-1),float2(1,reedHeight+1));
  heads=max(heads,PDBox(p,float2(2,reedHeight-2),float2(3,reedHeight)));
  col=PDPaint(col,float3(.37,.29,.17),heads*step(seed,.80)*detail);
 }

 #ifdef ORBIS_LOCAL_SURFACE
 return lerp(col,closeColor,closeWeight);
 #else
 return col;
 #endif
}

#endif // isolated plant-art probes

float3 PixelGround(float3 baseColor,float2 cell,float4 field,float waterMask,float2 heightGradient,float4 ecology,float rockWeathering,PDPlantView view,float channelEdge)
{
 float2 id=floor(cell),uv=(id+.5)*_MapSize.zw;
 id.x-=floor(id.x/_MapSize.x)*_MapSize.x;
 float latitudeScale=FlatArtworkLatitudeScale(uv.y);
 float2 q=floor(float2(frac(cell.x)*32,16+(frac(cell.y)-.5)*32/latitudeScale));
 float3 artwork=FlatDetailPosition(cell);
 float grain=FlatDetailNoise(artwork*23);
 float grainFoot=max(length(ddx(artwork*23)),length(ddy(artwork*23)));
 float grainWeight=1-smoothstep(.45,1.4,grainFoot);
 float3 col=floor(baseColor*64+.5)/64*(1+(grain-.5)*.055*grainWeight);

 // Existing relief follows the actual elevation gradient and remains continuous
 // across tile edges. Ground artwork adds no elevation or simulation cells.
 float slope=length(heightGradient);
 float weathered=FlatDetailNoise(artwork*3.2+29);
 float face=smoothstep(180,650,slope)*smoothstep(.30,.70,weathered)*(1-smoothstep(.4,.85,field.a));
 face*=step(.01,field.r)*(1-waterMask)*step(.20,-field.g);
 float strata=step(.42,FlatDetailNoise(artwork*24));
 float rockTone=strata*.35+weathered*.65;
 float3 rock=lerp(float3(.36,.35,.29),float3(.53,.50,.41),rockTone);
 rock=lerp(rock,FlatWeatheredRockAlbedo(rockTone),rockWeathering);
 float weathering=lerp(.5,.15+.85*smoothstep(.22,.75,grain),grainWeight);
 col=PDPaint(col,rock,face*weathering*.30);
 if(waterMask>.99)return col;

 float cover=floor(ecology.r+.5);
 if(cover<-.5)cover=field.a>.5?6:1;
 #ifdef ORBIS_GEOMETRY_PLANTS
 if(cover>12.5)return col;
 #else
 if(cover>12.5&&view.weight<=0)return col;
 #endif
 float wetness=saturate(ecology.b);
 float2 artDx,artDy;FlatCellScreenDerivatives(cell,artDx,artDy);
 artDx*=float2(32,32/latitudeScale);artDy*=float2(32,32/latitudeScale);
 float detail=1-smoothstep(.65,1.8,max(length(artDx),length(artDy)));
 float support=(1-waterMask)*(1-face*.8)*smoothstep(.12,.45,-field.g);
 #ifdef ORBIS_GEOMETRY_PLANTS
 detail*=support;
 if(detail<.001)return col;
 #else
 float plantDetail=detail;
 float artSize=PDPlantArtSize(view,latitudeScale);
 if(view.weight>0)plantDetail=lerp(detail,1-smoothstep(.65,1.8,view.chartPerPixel/artSize),view.weight);
 detail*=support;plantDetail*=support;
 if(max(detail,plantDetail)<.001)return col;
 float growth=FlatVegetationSeason(cell).x;
 #endif

 float patch=FlatDetailNoise(artwork*3.7+91);
 float forest=step(4.5,cover)*step(cover,9.5);
 float moss=forest*smoothstep(.45,.85,wetness)*smoothstep(.38,.70,patch);
 float litter=forest*(1-moss)*smoothstep(.56,.76,grain);
 col=PDPaint(col,float3(.27,.39,.21),moss*.18*detail);
 col=PDPaint(col,lerp(float3(.37,.31,.20),float3(.49,.42,.25),grain),litter*.13*detail);

 float2 cluster=floor(q/8);
 #ifndef ORBIS_GEOMETRY_PLANTS
 float2 source=floor(cell);
 float mapPlantWeight=1;
 #ifdef ORBIS_LOCAL_SURFACE
 mapPlantWeight=1-saturate(_OrbisGrassMeshWeight);
 #endif
 [branch] if(mapPlantWeight>.0001)
 {
 #if defined(ORBIS_LOCAL_PLANTS) || defined(ORBIS_ATLAS_PLANTS)
 // Single PDGroundPlant call site serves both tilted local/atlas clumps and flat ground-view clumps
 // so D3D11 fragment compilation never duplicates the full river/wind/foliage pipeline twice.
 bool multiClump=view.weight>0;
 int firstRow=(int)source.y,lastRow=firstRow;
 float2 reach=0;
 if(multiClump)
 {
  // Search for roots under the footprint of one upright clump. Its leaves
  // can land over the next clump, tile, or longitude seam on a steep slope.
  float pixelsPerArt=artSize/view.chartPerPixel;
  float2 gridPerPixel=sqrt(artDx*artDx+artDy*artDy)*float2(1,latitudeScale)/32;
  reach=clamp(8*pixelsPerArt*gridPerPixel,float2(.12,.20*latitudeScale),float2(.75,.75*latitudeScale));
  firstRow=max(0,(int)floor(cell.y-reach.y));
  lastRow=min((int)_MapSize.y-1,(int)floor(cell.y+reach.y));
 }
 [loop] [fastopt] for(int row=firstRow;row<=lastRow;row++)
 {
  int firstX=(int)(source.x*4+cluster.x),lastX=firstX;
  int firstY=(int)cluster.y,lastY=firstY;
  if(multiClump)
  {
   float sourceScale=FlatArtworkLatitudeScale((row+.5)*_MapSize.w);
   float2 limits=clamp(cell.y+float2(-reach.y,reach.y)-row,0,1);
   // Roots lie at x=3..4 and y=1..1.25 within an eight-pixel clump.
   float2 rows=2+(limits-.5)*4/sourceScale;
   firstY=(int)ceil(rows.x-1.25/8);lastY=(int)floor(rows.y-1./8);
   firstX=(int)ceil((cell.x-reach.x)*4-.5);lastX=(int)floor((cell.x+reach.x)*4-.375);
  }
  [loop] [fastopt] for(int gx=firstX;gx<=lastX;gx++)
  {
   float2 tile=multiClump?float2(floor(gx*.25),row):source;
   float4 localEcology=ecology;float localCover=cover;
   if(multiClump&&any(tile!=source))
   {
    float2 tileUV=(tile+.5)*_MapSize.zw;
    float4 info=tex2Dlod(_InfoTex,float4(tileUV,0,0))*255;
    if(info.g>.5&&info.g<4.5)continue;
    localEcology=FlatEcologyData(tileUV,info);localCover=floor(localEcology.r+.5);
    if(localCover<-.5)localCover=FlatVisualSample(float4(tileUV,0,0)).a>.5?6:1;
   }
   if(multiClump&&localCover>12.5)continue;
   float clumpDetail=(multiClump?plantDetail:detail)*mapPlantWeight;
   [loop] [fastopt] for(int gy=firstY;gy<=lastY;gy++)
    col=PDGroundPlant(col,view,cell,tile,multiClump?float2(gx-tile.x*4,gy):cluster,localEcology,localCover,growth,patch,clumpDetail,channelEdge);
  }
 }
 #else
  col=PDGroundPlant(col,view,cell,source,cluster,ecology,cover,growth,patch,detail*mapPlantWeight,channelEdge);
 #endif
 }

 if(cover>12.5)return col;
 #endif
 float seed=PDHash(id+cluster*.127+ecology.a*23);
 float variation=PDHash(id+cluster*.213+ecology.a*41+71);
 float2 p=q-cluster*8-float2(1+floor(variation*5),1+floor(frac(variation*7)*2));
 float stone=PDBox(p,float2(-1,0),float2(2,1));
 float stoneSide=PDBox(p,float2(0,-1),float2(2,0));
 float pebbles=step(.92,seed)*(1-forest*.65)*detail;
 col=PDPaint(col,float3(.34,.33,.28),stoneSide*pebbles);
 col=PDPaint(col,lerp(float3(.51,.49,.40),float3(.60,.57,.46),variation),stone*pebbles);
 return col;
}
float3 PixelGround(float3 col,float2 cell,float4 field,float waterMask,float2 gradient,float4 ecology,float rockWeathering,PDPlantView view)
{return PixelGround(col,cell,field,waterMask,gradient,ecology,rockWeathering,view,0);}
float3 PixelGround(float3 col,float2 cell,float4 field,float waterMask,float2 gradient,float4 ecology,PDPlantView view)
{return PixelGround(col,cell,field,waterMask,gradient,ecology,0,view,0);}
float3 PixelGround(float3 col,float2 cell,float4 field,float waterMask,float2 gradient,float4 ecology)
{return PixelGround(col,cell,field,waterMask,gradient,ecology,0,PDGroundView(),0);}
#endif
