#ifndef ORBIS_FLAT_SETTLEMENT_SILHOUETTE
#define ORBIS_FLAT_SETTLEMENT_SILHOUETTE

float PDBox(float2 p,float2 lo,float2 hi)
{return step(lo.x,p.x)*step(lo.y,p.y)*(1-step(hi.x,p.x))*(1-step(hi.y,p.y));}

float2 PDStructurePixel(float2 cell)
{
 float2 q=floor(frac(cell)*32);
 float scale=FlatArtworkLatitudeScale((floor(cell.y)+.5)*_MapSize.w);
 q.y=floor(16+(frac(cell.y)-.5)*32/scale);
 return q;
}

struct PDSettlementState
{
 float wall,roof,eave,awning,pole,flag;
 float2 roofQ;
 float flagWave;
};
// Foundation & wall (y<=15) stay strictly pinned; roof eaves, side awning and gable flag flutter with published wind.
// Uses a single sincos pair per evaluation to keep D3D11 fragment compile time and ALU compact.
PDSettlementState PDSettlementEvaluate(float2 q,float2 wind,float seed)
{
 PDSettlementState s=(PDSettlementState)0;
 s.wall=PDBox(q,float2(7,5),float2(26,16));
 float windMag=length(wind);
 float breeze=smoothstep(.15,.75,windMag);
 float storm=smoothstep(.55,1.85,windMag);
 float phase=_SkyClock*(4.2+6.8*storm)+seed*6.283185307;
 float sPhase,cPhase;
 sincos(phase,sPhase,cPhase);
 float roofLift=saturate((q.y-15.5)/12.5);
 float eaveOsc=(sPhase*.30+cPhase*.20)*storm;
 float2 roofShift=float2(clamp(wind.x*.22*storm+eaveOsc,-.95,.95),0)*roofLift;
 float2 rq=q-roofShift;
 s.roofQ=rq;
 float2 roof=rq-float2(16,21);
 s.roof=step(abs(roof.x),13)*step(abs(roof.y),6.8);
 float eaveFlutter=floor(sPhase*storm*.75+.5)*storm;
 s.eave=PDBox(float2(q.x,q.y-eaveFlutter*.4),float2(4,14),float2(28,16))*(1-s.wall);
 float awningSpan=saturate((q.x-25)*.25);
 float clothWave=lerp(sPhase,cPhase,awningSpan)*(breeze*.38+storm*.72);
 float awningDrop=lerp(.55,-.45,saturate(windMag*.45))+clothWave*awningSpan;
 float2 aq=float2(q.x-clamp(wind.x*.28*awningSpan,-.6,.9),q.y-awningDrop*awningSpan);
 s.awning=PDBox(aq,float2(25,11),float2(29.2,15))*(1-s.wall);
 s.pole=PDBox(q,float2(22.0,26),float2(23.1,30.6));
 float dirX=windMag>.08?(wind.x>=0?1:-1):(seed<.5?1:-1);
 float flagLen=lerp(1.8,5.4,saturate(breeze*.45+storm*.75));
 float along=(q.x-22.5)*dirX;
 float alongNorm=saturate(along/max(1.0,flagLen));
 float flagWave=lerp(sPhase,cPhase,alongNorm)*(breeze*.35+storm*.70)*alongNorm;
 float droop=lerp(-.95,.25*clamp(wind.y,-1.1,1.1),saturate(breeze*.55+storm*.65))*alongNorm;
 float fy=q.y-(29.3+droop+flagWave);
 float halfHeight=lerp(1.15,.50,alongNorm);
 s.flag=step(.2,along)*step(along,flagLen)*step(abs(fy),halfHeight);
 s.flagWave=flagWave;
 return s;
}

float PDSettlementOpacity(PDSettlementState s)
{return max(max(s.wall,s.roof),max(max(s.eave,s.awning),max(s.pole,s.flag)));}

float PDFarmFence(float2 q)
{
 float fence=PDBox(q,float2(1,1),float2(31,2))+PDBox(q,float2(1,29),float2(31,30));
 float posts=(1-step(2,fmod(q.x,8)))*(PDBox(q,float2(0,0),float2(32,5))+PDBox(q,float2(0,27),float2(32,32)));
 return saturate(fence+posts);
}
#endif
