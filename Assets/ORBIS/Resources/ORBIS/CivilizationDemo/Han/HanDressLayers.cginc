#ifndef ORBIS_HAN_DRESS_LAYERS
#define ORBIS_HAN_DRESS_LAYERS
#include "HanBodyFit.cginc"

// Match ShapeVertex at the *destination* of a sliding cuff or a turned
// collar. An offset measured at the wrist is wrong on the upper arm.
float3 hanLayerFit(float3 p,uint profile)
{
    uint fit=((profile>>7)&3u)*2u+((profile>>5)&1u);
    float h=p.y;
    uint knot=h<1.02?0u:h<1.25?1u:h<1.38?2u:3u;
    float t=h<1.02?(h-.84)/.18:h<1.25?(h-1.02)/.23:
        h<1.38?(h-1.25)/.13:(h-1.38)/.085;
    uint k=5u*min(5u,fit)+knot;
    float3 band=lerp(hanBodyFit[k],hanBodyFit[k+1u],saturate(t));
    return float3(.026+(p.x-.026)*band.x,h+band.z,p.z*band.y);
}

float hanEase(float s,float corner) { return s*(1+corner*(1-s*s)); }

float hanCuff(uint4 block,uint ticket)
{
    uint arm=block.w,job=(ticket>>8)&15u,era=(ticket>>5)&7u;
    uint design=hanSample(ticket);
    float level=arm==0u?1.213:arm==1u?1.155:arm==2u?1.10:arm==3u?1.015:
        arm==4u?.948:arm==5u?.847:arm==6u?.869:arm==7u?.91:.843;
    if(era==0u && arm<5u)level+=.026;
    if(hanWork(job) && era<4u && arm<8u)level=max(level,1.008);
    if(era==3u && job==9u)level=.84;
    return min(1.212,level+.006*(float)(design&3u));
}

bool hanSkirt(uint4 block,uint ticket,uint uniformCut,bool female)
{
    uint design=hanSample(ticket);
    bool tailoring=block.y==10u || block.y==11u;
    return ((ticket>>5)&7u)==5u && female && (design>>2)==2u &&
        !hanWork((ticket>>8)&15u) && uniformCut==0u &&
        block.w!=14u && ((design&3u)!=3u || tailoring);
}

float hanHem(uint4 block,uint ticket,uint uniformCut,bool female,bool outer,out bool skirt,out bool jacket)
{
    uint era=(ticket>>5)&7u,trade=(ticket>>8)&15u,design=hanSample(ticket);
    uint cut=design>>2,finish=design&3u;
    bool work=hanWork(trade),bib=hanBib(uniformCut,trade,era);
    bool dressed=hanLongCoat(trade,era) && uniformCut==0u && !outer;
    bool tailoring=block.y==10u || block.y==11u;
    skirt=hanSkirt(block,ticket,uniformCut,female);
    jacket=era>=4u && !skirt && (block.z<=3u || (!female && tailoring));
    float hem=.898-.0385*float(block.z);
    if(female && !jacket)hem-=era==4u?.116:era==5u?.043:.077;
    if(dressed)
    {
        float length=trade==9u?.266:trade==8u?.368:trade==11u?.449:.419;
        hem=lerp(length,hem,.347)-(female?.036:0);
    }
    hem+=(float(cut)-2)*(jacket?.009:.021)-.009*(float(finish)-1);
    if(work && !bib && era<4u)hem=max(hem,.638+.014*cut);
    if(skirt)hem=min(hem,.597+.029*finish);
    if(jacket)hem=max(hem,.756+.01*cut);
    if(bib)hem=.579+.032*cut;
    if(uniformCut==2u)hem=.682;
    if(outer)hem=max(hem,.727);
    return hem;
}

// The under-sleeve and its independent cuff follow one section of cloth.
// Side and back receive extra fabric on wide and square styles.
float3 hanSleeveEase(uint4 block,uint ticket,float h,float side,float s,float c)
{
    uint arm=block.w;
    float cuff=hanCuff(block,ticket);
    float sleeve=smoothstep(cuff-.017,cuff+.018,h);
    float drop=1-smoothstep(.87,1.276,h);
    float volume=arm<=3u?.009:arm<=6u?.012:arm==7u?.022:arm==8u?.031:
        arm==9u?.034:arm==10u?.039:arm==13u?.032:arm==15u?.041:.018;
    float flare=arm==15u?.065:arm==10u?.058:arm==9u?.04:arm==8u?.028:.0;
    if((ticket&32768u)!=0u)
    {
        // Gather the hanging sleeve above the wrist for a seated task.
        // The hand is raised to the face when drinking or eating.
        flare*=.29;
        volume*=.63;
    }
    float bell=flare*drop*sleeve;
    float gathers=(arm==12u || arm==14u)?.026:.006;
    float puff=gathers*smoothstep(cuff+.02,cuff+.107,h)*(1-smoothstep(1.004,1.209,h));
    float elbow=1-smoothstep(.015,.103,abs(h-1.08));
    float roll=1-smoothstep(.008,.062,abs(h-cuff-.036));
    float folds=elbow*(.007*sin(h*65+3*c)-.002)-.004*roll;
    if(((ticket>>5)&7u)>=4u && arm!=13u)
    {
        volume*=.73;puff*=.45;folds*=.57;
    }
    float radius=(sleeve*(volume+folds+puff)+.006*roll)*(1-smoothstep(1.19,1.31,h));
    float back=saturate(.52-.59*c);
    return float3(s*(radius+bell*.65)+side*(bell*.58+elbow*sleeve*.006),
        -bell*back*(arm==15u?2.61:1.66), c*(radius+bell*1.14));
}

void hanTurnback(inout HanVertex v,uint4 block,uint ticket,uint profile)
{
    float s=v.fabric.x,t=v.fabric.y,c=v.fabric.z;
    float side=v.part.x<28?-1:1;
    float arm=side<0?23:28;
    bool woman=(profile&32u)!=0u;
    float cuff=hanCuff(block,ticket);
    bool modern=((ticket>>5)&7u)>=4u;
    float width=block.y==10u?.038:block.w==13u?.092:block.w==0u?.032:block.w==3u?.076:
        block.w<=2u?.031:block.w>=8u?.07:modern?.041:.052;
    float h=cuff-.006+t*width;
    float f=saturate((h-.771)/.317),g=saturate((h-1.088)/.294);
    float elbow=side<0?-.183:.237;
    float x=lerp(side<0?-.211:.272,elbow,f)+((side<0?-.155:.203)-elbow)*g;
    float z=.014-.026*f;
    float radius=h<1.008?lerp(.032,.054,saturate((h-.828)/.18)):
        h<1.088?lerp(.054,.044,(h-1.008)/.08):lerp(.044,.061,saturate((h-1.088)/.113));
    float r=radius*(woman?.785:.934);
    float3 p=hanLayerFit(float3(x+r*hanEase(s,.08),h,z+(r+.005)*hanEase(c,.08)),profile);
    float3 ease=hanSleeveEase(block,ticket,max(h,cuff+.023),side,s,c);
    float hem=min(t,1-t);
    float bevel=smoothstep(0,.103,hem);
    float lip=lerp(-.016,modern?.005:.009,bevel)+.003*cos(t*12.566);
    if(t<.05)
    {
        // Return the inside of a bell sleeve around the forearm.
        ease*=.158;
        lip=-.009;
    }
    p+=ease+float3(s*lip,0,c*lip);
    v.vertex.xyz=p;
    v.normal=normalize(float3(s,(1-bevel)*sign(t-.5)*1.78+.13,c));
    v.part.x=h<1.008?arm+3:arm+2;
    float secondary=h<1.008?arm+2:arm+1;
    float weight=h<1.008?saturate((h-.914)/.094):saturate((h-1.008)/.159);
    // Forearm twists and hand poses use the same two-joint interpolation.
    if(h>1.201)
    {
        v.part.x=arm+1;secondary=arm;
        weight=saturate((h-1.201)/.043);
    }
    v.fabric.w=256*secondary+floor(255*weight+.5);
}

void hanYoke(inout HanVertex v,uint4 block,uint profile)
{
    float s=v.fabric.x,t=v.fabric.y,c=v.fabric.z;
    uint shape=block.x;
    float front=max(0,c),back=max(0,-c),side=abs(s);
    float peak=1-smoothstep(.0,.48,side);
    float f=saturate((t-.14)/.77);
    float bow=4*f*(1-f);
    float left=saturate(.5-.5*s);
    float rib=cos(s*15+c*4);
    float neck=1.436, breadth=.107, depth=.098, drop=.068;
    float high=.0,roll=.008;
    if(shape==0u || shape==13u)
    {
        // A bound neck opening follows the shirt, unlike a folded stand.
        breadth=.077;depth=.075;drop=.026+.015*front;
        neck=1.43;roll=.002;
    }
    else if(shape==1u)
    {
        breadth=.091;depth=.085;drop=.046+.047*front*peak;
        high=.008*back+.005*front;roll=.004;
    }
    else if(shape==2u || shape==6u)
    {
        bool fur=shape==6u;
        breadth=fur?.232:.165;depth=fur?.15:.142;
        drop=.116+front*(fur?.037:.064)+.022*s+.008*rib;
        high=(fur?.017:.012)*back-.013*front;
        roll=fur?.029:.019;
    }
    else if(shape==3u || shape==14u)
    {
        breadth=shape==3u?.081:.093;depth=.079;
        drop=.048+.017*front*peak;
        high=.011*back-.003*front;
        roll=.002;
    }
    else if(shape==4u || shape==8u)
    {
        breadth=shape==4u?.177:.143;depth=.138;
        drop=.06+front*(shape==4u?.104:.065)+.02*back;
        roll=.004;
    }
    else if(shape==5u || shape==15u || shape==9u)
    {
        bool hood=shape==9u,pointed=shape==15u;
        breadth=hood?.157:pointed?.236:.268;
        depth=hood?.158:.185;
        high=hood?.035*back:.007;
        drop=(hood?.125:.182)+back*(hood?.144:.249)+.016*rib;
        if(pointed)drop+=.119*peak-.037*side;
        drop-=front*(hood?.043:.069);
        roll=hood?.023:.012;
        if(hood)
        {
            // Fold the hood down the back with an open, lighter front edge.
            breadth=.096+.079*back;
            depth=.084+.117*back;
            drop=.055+.226*back+.017*peak;
            high=.012+.031*back;
            roll=.008+.037*back;
        }
    }
    else if(shape==7u || shape==12u)
    {
        // One side sits on the clavicle; the other folds over the upper arm.
        breadth=.131+left*(shape==12u?.171:.162);
        depth=.157+.033*left;
        drop=.079+.172*left+.13*back+.032*front;
        high=.008*s;
        roll=.013;
    }
    else
    {
        // Separate points and a low notch at the front of a turned shirt.
        float collarTip=1-smoothstep(0,.354,abs(side-.397));
        breadth=shape==10u?.086:.081;depth=.095;
        drop=.043+front*(.013+.061*collarTip-.016*peak);
        high=.008*back+.003*front;
        depth+=front*(.024*collarTip-.012*peak);
        roll=.002;
    }
    float turn=t>.95?1:0;
    float tuck=t<.09?1:0;
    float pleat=.009*rib*f*f*smoothstep(.15,.26,breadth);
    float push=bow*roll-.017*turn-.021*tuck+pleat;
    float w=lerp(.060,breadth,f)+push;
    float d=lerp(.061,depth,f)+push;
    d-=back*f*(breadth<.145?.023:.009);
    // Lift the belly of a shawl away from the chest. Keep the folded
    // rim and neck opening in place on both sides of the shoulder.
    if(shape==2u || shape==4u || shape==6u || shape==7u || shape==8u || shape==12u)
        d+=front*(.016*bow+.011*f);
    w-=.018*side*side*turn;
    if(shape==1u)
    {
        // The tops of the lapels must sit above the turned collar.
        d-=.008*front*f;
        high-=.018*front*f*peak;
    }
    if(shape==10u || shape==11u)
    {
        w-=.006*(1-f);
        d-=.008*(1-f);
    }
    float y=neck+high-drop*f-.025*tuck+.006*turn;
    if(breadth<.142)y-=.019*turn;
    // Keep the top of a broad piece over the shoulder before it falls.
    y+=bow*min(.077,drop*.43)*side*side;
    float3 p=float3(.026+hanEase(s,.164)*w,y,-.007+hanEase(c,.21)*d);
    // Bridge the shoulder blades before gravity takes the long back
    // panel down to the waist. The back of the hood folds down as well.
    bool wrap=shape==7u || shape==12u;
    bool cape=shape==5u || shape==15u || wrap || shape==9u;
    if(cape)
    {
        float clearance=.034*bow+.009*f;
        if(shape==15u)clearance+=.023*bow;
        if(!wrap)clearance+=.028*side*side*f;
        if(wrap)
        {
            clearance+=.021*f*side*side;
            // The long corner wraps over the deltoid, clear of the sleeve.
            p.y+=(.105*f-.019)*bow*smoothstep(.54,.975,-s);
        }
        p.z-=clearance*smoothstep(.058,.438,back);
    }
    if(shape==2u || shape==8u)
    {
        float space=shape==2u?.022:.004;
        p.z+=clamp(c*2.4,-1,1)*space*side*(bow+.4*f);
        if(shape==2u)p.z+=.037*side*side*f*smoothstep(.04,.411,c);
    }
    p=hanLayerFit(p,profile);
    v.vertex.xyz=p;
    float slope=(lerp(depth,breadth,side)-.063+roll*4*(1-2*f))/max(.036,drop);
    slope+=.43*side*side*(1-2*f);
    v.normal=normalize(float3(s-.11*pleat*35*c,slope-1.77*turn+.63*tuck,c+.22*pleat*27*s));
    float arm=smoothstep(.131,.244,abs(p.x-.026))*smoothstep(.144,.231,breadth);
    if(arm>.0)
    {
        v.fabric.w=(s<0?5888:7168)+floor(255*arm*.72);
    }
    else v.fabric.w=61952+floor(36*(1-f)); // head joint 242
}

void hanRibs(inout HanVertex v,float y)
{
    // Match the weights on the underlying shoulder, rib and waist courses.
    v.part.x=19;
    float chest=y<1.104?.17*saturate((y-1.057)/.047):
        y<1.192?.17+.36*(y-1.104)/.088:.53+.47*saturate((y-1.192)/.071);
    v.fabric.w=4608+floor(chest*255+.5);
    if(y<1.057)
        v.fabric.w=5120+floor(255*.31*saturate((1.057-y)/.043));
}

float3 hanChestPoint(float x,float y,uint profile)
{
    float ax=abs(x);
    bool woman=(profile&32u)!=0u;
    // Follow the same seven courses as the fitted torso, including the
    // shallow slope towards the shoulder seam and the swell over the belt.
    float shoulder=saturate((y-1.321)/.069);
    float breast=saturate(1-abs(y-1.263)/.071);
    float centre=y<1.057?lerp(.096,.112,saturate((y-1.011)/.046)):
        y<1.192?lerp(.112,.101,(y-1.057)/.135):
        .101+.011*breast-.044*shoulder;
    if(woman)centre+=.008*saturate((y-1.192)/.07)*(1-shoulder)-.004*saturate((1.23-y)*6);
    float roll=.137*ax+max(0,ax-(woman?.069:.078))*.565;
    roll+=.019*shoulder*smoothstep(.036,.095,ax);
    float z=max(.014,centre-roll);
    return hanLayerFit(float3(.026+x,y,z),profile);
}

// Front piece coordinates are longitudinal t and distance u across the
// fabric. A turned edge, a convex fold and the gap under it cast real
// silhouettes when the resident turns away from the camera.
void hanFront(inout HanVertex v,uint4 block,uint profile,bool bib,bool insert)
{
    uint face=block.y;
    float u=v.fabric.x,t=v.fabric.y,side=v.fabric.z;
    float start=1.414, length=.393, width=.022, x=0;
    float extra=0, ridge=0;
    bool visible=true;
    bool upper=side<0;
    if(insert)
    {
        if(bib)
        {
            start=1.283;length=.301;width=.086+.054*t;
        }
        else if(face==10u || face==11u || face==1u || face==2u || face==5u)
        {
            width=face==5u?.074:.073*(1-t)+.008;
            if(block.x==1u && face==5u)width-=.033*(1-smoothstep(0,.236,t));
            length=face==5u?.389:face==10u?.228:face==11u?.268:.176;
        }
        else if(face==6u)
        {
            start=1.338;length=.212;width=.033+.038*sin(3.14159*t);
            start+=.026*t*abs(u);extra=.012;
        }
        else if(face==8u || face==4u || face==14u || face==12u)
        {
            x=face==4u?.06*smoothstep(0,.41,t):0;
            length=face==14u?.164:.377;width=face==12u?.014:.022;
        }
        else visible=false;
    }
    else if(bib)
    {
        x=side*lerp(.054,.069,t);width=.012;length=.147;extra=.004;
    }
    else if(face==1u || face==2u || face==3u)
    {
        // Crossed right- and left-hand fronts. Only one extends to the belt.
        width=face==2u?.031:face==3u?.032:.021;
        length=upper?.403:.157;
        x=upper?lerp(-.061,.095,t):lerp(.061,-.012,t);
        x+=.009*sin(t*3.14159);
        if(face==3u)x=lerp(-.092,.096,t);
        if(face==3u && !upper)visible=false;
        if(!upper)width*=1-.38*t*t;
        extra=upper?.007:.002;
        extra-=smoothstep(.81,1,t)*(upper?.016:.021);
    }
    else if(face==5u || face==9u)
    {
        x=side*(.06+.007*(1-t)*(1-t)+.008*t);
        width=face==9u?.048:.032;
        extra=.008;
    }
    else if(face==7u)
    {
        float shoulder=block.x==3u?smoothstep(0,.42,t):1;
        x=lerp(-.049-.033*shoulder,.072,t)+side*(.02+.009*shoulder);
        width=.024+.013*shoulder; extra=upper?.008:.014;
        ridge=.009;
    }
    else if(face==10u || face==11u)
    {
        // A lapel rolls over the lining. Two successive rows turn the
        // notch outward below the collar, then meet on the breast.
        float collarTip=1-smoothstep(.0,.161,abs(t-.333));
        float notch=1-smoothstep(.0,.119,abs(t-.192));
        x=side*(.081-.079*t+.017*collarTip-.009*notch);
        width=.022+.011*collarTip-.009*notch-.019*t*t;
        length=face==10u?.272:.293;
        extra=.011+.008*collarTip;
        ridge=.004;
    }
    else if(face==13u)
    {
        length=upper?.333:.251;
        width=upper?.045:.036;
        x=side*(.064-.024*t)+.024*sin(3.14159*t);
        extra=.012;ridge=.012;
    }
    else if(face==15u)
    {
        width=.0038;
        x=side*(.043-.013*t)+.006*sin(t*5);
        length=upper?.189:.152;
        extra=.022;
    }
    else visible=false;
    if(!visible) { v.part.w=-1; return; }
    float y=start-length*t;
    if(block.x==1u && face==5u && !insert)
    {
        float turn=1-smoothstep(.03,.248,t);
        x-=side*.018*turn;
        width-=.011*turn;
    }
    x+=u*width;
    if(face==7u || face==9u)
        x*=.53+.47*smoothstep(0,.23,t);
    float3 p=hanChestPoint(x,y,profile);
    float shoulder=saturate((y-1.321)/.069);
    float edge=smoothstep(.61,1,abs(u));
    float lip=insert?.006:.009;
    float wave=sin(3.14159*t);
    float lift=.01+extra+ridge*wave+.002*wave+.002*(1-u*u)-edge*lip;
    if(bib && insert)lift+=.023*t*t+.017*smoothstep(.8,1,t);
    // Return the top into the neck opening and the bottom under the belt.
    if(start>1.38)lift-=.023*(1-smoothstep(0,.173,t));
    if(!bib && y<1.071)lift-=.008*smoothstep(0,.053,1.071-y);
    if(!bib && insert && (face==1u || face==2u || face==10u || face==11u))
        lift-=.013*smoothstep(.78,1,t);
    // The top edge lies inside the stand. The facing turns back under
    // itself at each long edge and overlaps the underlap above the waist.
    if(!bib && (face==1u || face==2u))
    {
        if(insert)
        {
            lift+=.005*smoothstep(.052,.18,t)*(1-smoothstep(.25,.5,t));
            lift-=.007*smoothstep(.37,.64,t);
        }
        else
        {
            float cross=smoothstep(1.233,1.269,y)*(1-smoothstep(1.332,1.363,y));
            lift+=(upper?.006:.0015)*cross;
            float turn=smoothstep(1.329,1.376,y);
            lift+=(upper?.017:.016)*turn;
            lift-=.014*(1-smoothstep(.0,.041,t));
            float outside=upper?-u:u;
            lift+=.004*smoothstep(.16,.56,outside)*(1-edge)*turn;
            lift+=.004*smoothstep(.1,.45,t)*(1-smoothstep(.7,.9,t));
        }
    }
    if(!bib && (face==1u || face==2u || face==3u || face==5u || face==9u ||
        face==10u || face==11u || face==7u || face==13u))
        lift-=edge*(insert?.009:.011);
    if(!insert && (face==10u || face==11u))lift+=.009*(1-smoothstep(.08,.4,t));
    // Bury the ends of the facings in the shoulder seam under a wrap.
    // The slanted edge emerges lower on the covered side. Coarse LODs
    // need clearance along the chord of the collar, not just its rim.
    uint neck=block.x;
    if(neck==1u && (face==1u || face==2u || face==5u))
    {
        // The pale lining disappears under the turned outer band. Draw
        // both free ends up to meet the front of the curved neck.
        float top=smoothstep(1.329,1.406,y);
        if(insert && face==5u)lift+=.009*smoothstep(.029,.15,t)*(1-smoothstep(.26,.48,t));
        else lift+=top*(insert?-.017:.013);
        if(!insert)lift-=.017*edge*top;
        else lift-=.012*edge*top;
    }
    if(neck==3u && face==7u)
        lift-=.024*smoothstep(1.34,1.404,y);
    if(neck==9u)lift-=.013*smoothstep(1.316,1.357,y);
    if(neck==2u || neck==4u || neck==6u || neck==7u || neck==8u || neck==12u || neck==15u)
    {
        float rim=neck==2u?1.241:neck==4u?1.274:neck==6u?1.266:neck==8u?1.308:
            neck==15u?1.21+min(.114,abs(x)*1.36):1.236+.389*x;
        lift-=.043*smoothstep(rim-.042,rim+.031,y);
    }
    p.z+=lift;
    v.vertex.xyz=p;
    v.normal=normalize(float3(4.4*x+u*(.174+.38*edge),.62*shoulder-.124*wave,1));
    hanRibs(v,y);
}

void hanLayer(inout HanVertex v,uint4 block,uint ticket,uint profile,uint uniformCut)
{
    uint piece=profile>>9,era=(ticket>>5)&7u,job=(ticket>>8)&15u;
    bool bib=hanBib(uniformCut,job,era);
    bool seated=(ticket&32768u)!=0u;
    if((ticket&16384u)!=0u) { v.part.w=-1;return; }
    if(piece==1u)hanYoke(v,block,profile);
    else if(piece==2u || piece==3u)hanFront(v,block,profile,bib,piece==3u);
    else if(piece==4u)hanTurnback(v,block,ticket,profile);
    else if(piece==5u)
    {
        // A waist clasp for a wrapped robe, a pin on a cape, and the knot
        // on a formal tie all have distinct attachment points.
        float s=v.fabric.x,t=v.fabric.y,c=v.fabric.z;
        bool tie=block.y==10u;
        bool brooch=block.x==5u || block.x==15u || block.x==12u;
        if(bib || (seated && !tie && !brooch) || (!tie && (era>=4u || uniformCut!=0u))) { v.part.w=-1;return; }
        uint style=profile&31u;
        float r=(tie?.015:brooch?.032:style==1u?.019:era==0u?.017:.026)*(1-.44*smoothstep(.51,1,t));
        float3 at=float3(style==1u?0:.049,1.026,.103+.048*t);
        if(tie || brooch)
        {
            at=tie?float3(0,1.355,.082+.039*t):float3(-.095,1.328,.091+.069*t);
            v.part.x=18;v.fabric.w=0;
        }
        float3 p=float3(.026+at.x+r*s,at.y+r*c,at.z);
        if(tie)
        {
            // A tapered knot with a pinched lower edge under the two points.
            p.x=.026+.016*s*(.825+.352*c)*(1-.151*t);
            p.y=1.366+.015*hanEase(c,.47);
            p.z=.084+.036*t-.012*c;
        }
        if(!tie && (style==1u || hanWork(job)))p.x+=r*s*.401;
        if(brooch)p.z+=.014*s;
        v.vertex.xyz=hanLayerFit(p,profile);
        v.normal=normalize(float3(s,c,(t-.25)*2.8));
    }
    else if(piece==7u)
    {
        // Real fasteners project above the shirt fold. The lowest coat
        // button sits above the bent hip on a seated figure.
        uint face=block.y;
        float s=v.fabric.x,c=v.fabric.y,index=floor(v.fabric.z),bevel=frac(v.fabric.z)*2;
        bool coat=face==10u || face==11u;
        bool shortFront=face==14u;
        bool placket=face==8u || face==4u || shortFront;
        if((!coat && !placket) || (coat && index>1) || (shortFront && index>2))
        {
            v.part.w=-1;
            return;
        }
        float t=shortFront?.301+.287*index:.178+.228*index;
        float y=coat?1.128-.071*index:1.414-t*(shortFront?.164:.377);
        float x=coat?.007:face==4u?.06*smoothstep(0,.41,t):0;
        float r=(coat?.0095:.0068)*(1-.24*bevel);
        if((block.x==2u || block.x==4u || block.x==6u || block.x==7u || block.x==8u || block.x==12u) &&
            y>(block.x==4u || block.x==8u?1.286:1.235))
        {
            v.part.w=-1;
            return;
        }
        float3 p=hanChestPoint(x,y,profile);
        p+=float3(s*r,c*r,(coat?.003:.014)+.005*bevel);
        v.vertex.xyz=p;
        v.normal=normalize(float3(.78*s,.78*c,.29+.92*bevel));
        hanRibs(v,y);
    }
    else
    {
        uint accessory=hanAccessory(block,profile&31u,ticket,uniformCut);
        float s=v.fabric.x,t=v.fabric.y,c=v.fabric.z;
        if(accessory==0u || (seated && accessory<=3u)){v.part.w=-1;return;}
        if(accessory==5u)
        {
            // A pocket with a projecting top lip. Narrow the top opening
            // on pullovers and stitch both sides back into the jumper.
            float x=s*(bib?.084:.123-.052*t);
            float y=1.044+t*(bib?.096:.134);
            float z=(bib?.123:.11)+.019*c-.035*s*s+.009*step(.7,t);
            v.vertex.xyz=hanLayerFit(float3(.026+x,y,z),profile);
            v.normal=normalize(float3(.65*s,.167,c));
            hanRibs(v,y);
            return;
        }
        if(accessory==4u)
        {
            float y=1.17+t*.197-.017*(1-abs(s))*(1-smoothstep(0,.11,t));
            float x=(.019-.012*t)*hanEase(s,.42);
            float z=.127+.005*c+.018*sin(t*3.14159)-.021*t*t;
            v.vertex.xyz=hanLayerFit(float3(.026+x,y,z),profile);
            v.normal=normalize(float3(.69*s,.22,c));
            hanRibs(v,y);
            return;
        }
        if(accessory==3u)
        {
            // Pinch the rear bow at the knot, with a small ridge at the fold.
            float x=.134*hanEase(s,.42);
            float y=1.025+(t-.5)*(.066+.104*abs(s));
            float z=-.146+c*(.028+.024*abs(s))-.014*sin(t*5.7);
            v.vertex.xyz=hanLayerFit(float3(.026+x,y,z),profile);
            v.normal=normalize(float3(.43*s,t-.5,c));
            v.fabric.w=4864+floor(255*saturate(.34+.8*t));
            return;
        }
        if(accessory==2u)
        {
            float y=.884+.141*t;
            float r=t<.65?.021-.018*t:.008;
            float z=.191-.048*t+r*c;
            v.vertex.xyz=hanLayerFit(float3(.075+.034*(1-t)+r*s,y,z),profile);
            v.normal=normalize(float3(s,.146,c));
            return;
        }
        float3 p=v.vertex.xyz;
        p.z-=.018;
        p.x+=.009;
        p.z+=.018*smoothstep(.58,.8,v.fabric.z)*sin(v.fabric.y*3.14159);
        v.vertex.xyz=p;
    }
}
#endif
