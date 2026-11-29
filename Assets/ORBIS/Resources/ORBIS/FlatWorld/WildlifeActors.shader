Shader "ORBIS/FlatWorld/WildlifeActors"
{
 Properties
 {
  [HideInInspector] _FlatSun ("Geographic sun direction", Vector) = (0,1,0,0)
  [HideInInspector] _FlatDayNight ("Planetary day and night", Float) = 0
  [HideInInspector] _FlatNightAdaptation ("Local dark adaptation", Float) = 0
  [HideInInspector] _OrbisNightParams ("Night light settings", Vector) = (0,1,1,1)
  [HideInInspector] _OrbisMoon ("Moon direction and brightness", Vector) = (0,1,0,0)
  [HideInInspector] _OrbisMoonColor ("Moon colour and illuminated fraction", Vector) = (.90,.94,1,0)
  [HideInInspector] _OrbisNightSkyColor ("Linear night sky colour", Vector) = (.040,.055,.080,0)
  [HideInInspector] _OrbisAirglowColor ("Linear airglow colour", Vector) = (.014,.020,.028,0)
  [HideInInspector] _FlatCloudShadows ("Cloud shadows enabled", Float) = 1
  [HideInInspector] _SkyReady ("Sky cache ready", Float) = 0
  [HideInInspector] _FlatAtmosphere ("Atmosphere enabled", Float) = 0
  [HideInInspector] _VegetationWindTex("Seasonal vegetation wind",2D)="black"{}
  [HideInInspector] _VegetationWindReady("Vegetation wind ready",Float)=0
  [HideInInspector] _VegetationWindBlend("Vegetation wind month blend",Float)=0
  _SkyTex("Climate cloud shadows",2D)="black"{}
  _InfoTex("Terrain objects",2D)="black"{}
  [HideInInspector] _MapSize("World dimensions and inverse dimensions",Vector)=(1,1,1,1)
  [HideInInspector] _DetailWeight("Map artwork visibility",Float)=0
  [HideInInspector] _LocalPhysicalArtwork("Local artwork metric",Float)=0
  [HideInInspector] _SkyClock("Sky time",Float)=0
  [HideInInspector] _CycloneNorth("Published northern cyclone",Vector)=(0,0,0,0)
  [HideInInspector] _CycloneSouth("Published southern cyclone",Vector)=(0,0,0,0)
 }
 SubShader
 {
  Tags {"Queue"="Transparent-10" "RenderType"="Transparent"}
  Pass
  {
   Cull Off ZWrite Off ZTest LEqual
   Blend SrcAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   #pragma multi_compile_local_fragment __ ORBIS_PREVIEW
   #include "FlatModelLighting.cginc"
   #include "FlatTreePlacement.cginc"
   #include "FlatVegetationWind.cginc"
   #include "FlatSettlementSilhouette.cginc"
   #include "FlatWildlifeArt.cginc"
   sampler2D _InfoTex;
   float _WildlifeOcclusionReady,_DetailWeight;
   struct appdata
   {
    float4 vertex:POSITION;float2 pixel:TEXCOORD0;
    float4 actor:TEXCOORD1;float4 state:TEXCOORD2;
    float2 geographic:TEXCOORD3;float4 motion:TEXCOORD4;
    float4 cellAxes:TEXCOORD5;
   };
   struct v2f
   {
    float4 pos:SV_POSITION;float3 pixelShadow:TEXCOORD0;
    float4 actor:TEXCOORD1;float4 state:TEXCOORD2;
    float4 geographic:TEXCOORD3;float4 motion:TEXCOORD4;
    float4 cellAxes:TEXCOORD5;
    half4 irradianceDirect:TEXCOORD6;half4 keyWarmth:TEXCOORD7;
   };
   v2f vert(appdata v)
   {
    v2f o;o.pos=UnityObjectToClipPos(v.vertex);
    o.actor=v.actor;o.state=v.state;o.motion=v.motion;o.cellAxes=v.cellAxes;
    float4 cast;
    FlatModelLight light=FlatModelLighting(FlatRadial(v.geographic),v.geographic,cast);
    // Invert the artwork-to-cell axes to project geographic directions on a rolled or sheared atlas.
    float side=v.cellAxes.x*v.cellAxes.w-v.cellAxes.y*v.cellAxes.z<0?-1:1;
    float2 east=float2(v.cellAxes.w,-v.cellAxes.y),north=float2(-v.cellAxes.z,v.cellAxes.x);
    east*=side*rsqrt(max(1e-30,dot(east,east)));
    north*=side*rsqrt(max(1e-30,dot(north,north)));
    float2 projected=east*light.key.x+north*light.key.z;
    projected*=sqrt(dot(light.key.xz,light.key.xz)/max(1e-20,dot(projected,projected)));
    o.irradianceDirect=half4(light.irradiance,light.direct);
    o.keyWarmth=half4(projected.x,light.key.y,projected.y,light.warmth);
    o.pixelShadow=float3(v.pixel,.25*cast.w);
    o.geographic=float4(v.geographic,clamp(-(east*cast.x+north*cast.z)/max(.35,cast.y),-2.6,2.6));
    return o;
   }
   float4 AnimalArt(float2 pixel,float4 actor,float4 state,float2 environment,float2 wind)
   {
    return PDWildlifeActorArt(pixel,actor,state,environment,wind,_SkyClock);
   }
   float4 frag(v2f i):SV_Target
   {
    // Share the exact published cyclone wind with vegetation, settlements and rain (zero new samplers).
    float2 stormWind=FlatCycloneLocalWind(i.geographic.xy);
    float height=PDWildlifeHeight(i.actor,i.state,stormWind);
    float2 pixel=i.pixelShadow.xy;
    float4 art=AnimalArt(pixel,i.actor,i.state,i.motion.zw,stormWind);
    float shadow=0;
    [branch] if(i.pixelShadow.z>.001)
     shadow=AnimalArt(pixel-i.geographic.zw*height,i.actor,i.state,i.motion.zw,stormWind).a*i.pixelShadow.z;
    float particle=0;
    if(i.state.y>.001)
    {
     [unroll] for(int p=0;p<4;p++)
     {
      float age=frac(i.actor.z*.8+p*.25+i.actor.w);
      float2 side=float2(-i.motion.y,i.motion.x);
      float2 centre=-i.motion.xy*(4+age*10)+side*(frac(i.actor.w*17+p*1.618)*4-2);
      float2 distance=abs(floor(pixel)-floor(centre));
      float mask=1-step(.8+age*.5,max(distance.x,distance.y));
      particle=max(particle,mask*(1-age)*(i.actor.x<2.5?lerp(.35,.14,i.state.w):.20));
     }
    }
    float coverage=art.a+(1-art.a)*(particle+(1-particle)*shadow);
    float opacity=coverage*i.state.z;
    clip(opacity-.001);
    #ifndef ORBIS_PREVIEW
    if(_WildlifeOcclusionReady>.5)
    {
     float2 cell=i.geographic.xy*_MapSize.xy+i.cellAxes.xy*pixel.x+i.cellAxes.zw*pixel.y;
     float2 id=floor(cell);
     id.x-=floor(id.x/_MapSize.x)*_MapSize.x;
     float structure=round(tex2Dlod(_InfoTex,float4((id+.5)*_MapSize.zw,0,0)).b*255);
     // Only painted buildings and fences need a silhouette. The terrain and physical trees write depth.
     float cover=0;
     [branch] if(structure==1)
     {
      float seed=PDHash(id+float2(17.3,53.7)),storm;
      float2 wind=PDSettlementWind(id,seed,storm);
      cover=PDSettlementOpacity(PDSettlementEvaluate(PDStructurePixel(cell),wind,seed));
     }
     else if(structure==2)cover=PDFarmFence(PDStructurePixel(cell));
     opacity*=1-saturate(_DetailWeight)*cover;
     clip(opacity-.001);
    }
    #endif
    FlatModelLight light;
    light.irradiance=i.irradianceDirect.rgb;light.direct=i.irradianceDirect.a;
    light.key=i.keyWarmth.xyz;light.warmth=i.keyWarmth.w;
    // The broad back and flanks turn toward the geographic key while markings stay on their artwork pixels.
    half2 slope=clamp((floor(pixel)+.5)*float2(.095,.14),-.75,.75);
    half3 normal=normalize(half3(slope.x,1,slope.y));
    half3 indirect,direct;
    FlatModelDiffuseParts(light,normal.y,dot(normal,light.key),indirect,direct);
    float3 ink=GammaToLinearSpace(art.rgb)*(indirect+direct);
    float3 trailColour=lerp(float3(.65,.58,.43),float3(.37,.35,.27),i.state.w);
    if(i.actor.x>2.5)trailColour=i.actor.x>3.5?float3(.81,.73,.45):float3(.71,.74,.69);
    float3 colour=ink*art.a+GammaToLinearSpace(trailColour)*light.irradiance*particle*(1-art.a);
    return float4(max(0,colour)/max(.001,coverage),opacity);
   }
   ENDCG
  }
 }
 Fallback Off
}
