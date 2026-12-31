#ifndef ORBIS_HAN_TAILORING
#define ORBIS_HAN_TAILORING

// ResidentPattern.cs assigns pattern 24 and above to the sewn character.
// All below are still available for military fittings, cargo and vehicles.
// The same packed dye determines cuts in the ink, colour, selection and
// both shadow passes. No simulated resident state lives in this shader.
uint hanTicket(float dye) { return (uint)dye >> 8; }
uint hanSample(uint ticket) { return max(1u,ticket&31u)-1u; }

// The battlefield and its portrait use identical cloth masks, braid
// and pigment values before their respective lighting passes.
half3 hanRegimentalCloth(half3 rgb, float sourceRow, float part, float height, half4 dye)
{
    if (dye.a <= 0) return rgb;
    bool cloth = sourceRow == 6 || part == 41 || part == 24 || part == 34 ||
        (part == 25 && height > .86);
    bool band = part == 32 && height > 1.61 && height < 1.67;
    if (!cloth && !band) return rgb;
    half fold = clamp(.57h + dot(rgb, half3(.35,.70,.21)), .62h, 1.28h);
    half3 facing = dye.rgb * fold;
    if (part == 24 && (abs(height - .95) < .029 || abs(height - 1.34) < .017))
        facing = lerp(facing, half3(.97,.80,.48), .82h);
    return lerp(rgb, facing, band ? 1 : dye.a);
}

// Palette assignment is shared by the studio and the street. Height is
// a bind-space garment region, never the moving elbow's screen position.
half3 modernGarment(float outfit, float height)
{
    half3 top, bottom, shoes;
    if (outfit < 1.5)      { top = half3(.93,.93,.90); bottom = half3(.17,.21,.34); shoes = half3(.10,.09,.09); } // white shirt + navy slacks
    else if (outfit < 2.5) { top = half3(.80,.21,.19); bottom = half3(.27,.40,.60); shoes = half3(.92,.92,.90); } // red hoodie + jeans
    else if (outfit < 3.5) { top = half3(.15,.15,.17); bottom = half3(.46,.47,.49); shoes = half3(.30,.20,.13); } // black jacket + grey chinos
    else if (outfit < 4.5) { top = half3(.92,.74,.26); bottom = half3(.68,.60,.44); shoes = half3(.93,.93,.92); } // mustard tee + khaki
    else if (outfit < 5.5) { top = half3(.58,.75,.90); bottom = half3(.22,.22,.25); shoes = half3(.10,.09,.09); } // sky-blue shirt + charcoal
    else if (outfit < 6.5) { top = half3(.29,.48,.33); bottom = half3(.19,.27,.43); shoes = half3(.55,.55,.56); } // green bomber + dark denim
    else if (outfit < 7.5) { top = half3(.93,.63,.69); bottom = half3(.89,.85,.75); shoes = half3(.85,.80,.74); } // pink blouse + cream trousers
    else                   { top = half3(.97,.55,.16); bottom = half3(.20,.24,.36); shoes = half3(.22,.18,.14); } // hi-vis workwear
    return height < .11 ? shoes : height < .93 ? bottom : top;
}

#include "HanWardrobe.cginc"
bool hanLongCoat(uint trade,uint era)
{
    return (era==2u || era==3u) && (trade==8u || trade==9u || trade==11u || trade==12u);
}

#include "HanDressLayers.cginc"
#include "HanHeadwear.cginc"

void fitHanGarment(inout HanVertex v,float4 look)
{
    float kind=v.part.w;
    if(kind<24 || kind>=40) return;
    uint profile=(uint)v.part.z, style=profile&31u;
    uint ticket=hanTicket(look.z);
    uint design=hanSample(ticket);
    uint cut=design>>2;
    uint finish=design&3u;
    uint era=(ticket>>5)&7u;
    bool onDuty=(profile&64u)!=0u;
    bool covered=(ticket&8192u)!=0u || onDuty;
    // A royal mantle or sash replaces the placket and shoulder pieces.
    // Keep this resident’s own cuffs, waist wraps and flowing skirt.
    bool court=look.w>=80;
    bool outer=(ticket&16384u)!=0u || onDuty;
    float3 p=v.vertex.xyz;
    float y=v.fabric.y;
    bool woman=(profile&32u)!=0u;
    uint uniformCut=(uint)look.y/100u;
    if(onDuty && kind==24)
    {
        // The original armour archive supplies the outside coat, including
        // the standing collar. Bring the new lining inside that coat. The
        // effect vanishes at the trouser hem and the two shoulder joins.
        float under=smoothstep(.68,.91,y)*(1-smoothstep(1.345,1.41,y));
        p.x=.026+(p.x-.026)*(1-.218*under);
        p.z=lerp(p.z,-.004+(p.z+.004)*.754,under);
        v.vertex.xyz=p;
        return;
    }
    uint piece=profile>>9;
    uint modern=((uint)look.y/10u)%10u;
    // Only the garments and loose hair that falls over a collar need the cut table.
    uint4 block=0;
    if(kind==24 || kind==25 || kind==34 || kind==39 ||
        (!covered && (kind==30 || kind==33 || kind==35 || (kind==29 && woman && cut==4u))))
        block=hanOutfit(ticket,style,uniformCut,modern);
    if(kind==39)
    {
        if(piece>0u)
        {
            if(court && piece!=4u && (uniformCut!=6u || piece==7u)) { v.part.w=-1;return; }
            hanLayer(v,block,ticket,profile,uniformCut);
            // The weight of the ceremonial sash flattens the lapel and tie.
            if(court && (piece==2u || piece==3u || piece==6u))
                v.vertex.z-=.009*smoothstep(.08,.12,v.vertex.z);
            return;
        }
        // The waist strip is a separate folded surface. Retain the build
        // offsets from the wardrobe, and tuck it away under coats and uniforms.
        if(outer || era>=4u || uniformCut!=0u || (ticket&32768u)!=0u)
        {
            v.part.w=-1;
            return;
        }
        float t=v.fabric.y,s=v.fabric.x,c=v.fabric.z;
        bool dress=hanLongCoat((ticket>>8)&15u,era);
        float height=era==0u?.053:style==1u?.132:dress?.101:.074;
        p.y+=1.025-.978-height*.5+(height-.086)*t+.006*s+.003*(1-c*c);
        float raised=(1-smoothstep(.08,.34,abs(s-.297)))*max(0,c);
        p.z+=.008*raised;
        v.vertex.xyz=p;
        return;
    }
    if(kind==34)
    {
        bool seated=(ticket&32768u)!=0u;
        uint trade=(ticket>>8)&15u;
        bool work=hanWork(trade),bib=hanBib(uniformCut,trade,era);
        float s=v.fabric.x,t=v.fabric.y,c=v.fabric.z;
        bool overlay=piece==1u;
        float u=s;
        float3 pattern=float3(.026+hanEase(overlay?u*.86:s,.27)*lerp(.155,.234,t),
            1.022-.543*t,lerp(-.006,.095,t)+hanEase(c,.27)*lerp(.117,.172,t));
        bool dressed=hanLongCoat(trade,era) && uniformCut==0u && !outer;
        bool skirt,jacket;
        float hem=hanHem(block,ticket,uniformCut,woman,outer,skirt,jacket);
        bool folded=block.y==1u || block.y==2u || block.y==3u || block.y==4u || block.y==7u;
        bool split=bib || (era<4u && (folded || block.x==4u || block.x==15u ||
            (block.y==9u && trade==8u) || cut==4u || trade==9u));
        if((block.z==0u && !skirt) || uniformCut==4u || uniformCut==5u ||
            (overlay && (outer || seated || jacket || !split || (uniformCut!=0u && !bib))))
        {
            v.part.w=-1;
            return;
        }
        if(overlay)
        {
            // Distinct waist seam, fluting and floating leading edge. The
            // original bind position above controls the body's shape delta.
            bool cross=block.y==1u || block.y==2u || block.y==4u;
            bool drape=block.y==7u || block.y==3u;
            float halfArc=bib?.716:style==1u?.413:cross?.597:drape?.614:block.x==4u?.297:.432;
            float bias=bib?0:style==1u?.302:cross?.313-.183*t:drape?.301-.637*t:-.044;
            s=clamp(bias+halfArc*u,-.971,.971);
            c=sqrt(max(0,1-s*s));
            float tip=.025+.065*abs(u);
            float lift=bib?.025+.016*u*u:cross?.037+.048*(1-u):drape?.095+.08*u:tip;
            hem+=lift*saturate((.96-hem)*1.86);
        }
        if(outer && !seated)hem=max(hem,.727);
        float cutaway=cut==0u?.026*s:cut==1u?-.023*c:cut==2u?.022*abs(s):cut==3u?.048*pow(abs(c),8):0;
        if(era==0u)
        {
            // Five hide silhouettes, mirrored by the direction of the tie.
            float side=finish<2u?s:-s;
            cutaway=cut==0u?.089*side:cut==1u?.067*(abs(s)-.54):
                cut==2u?-.074*side:cut==3u?.064*abs(c):.012*c;
            cutaway+=.016*sin(17*s+6*c);
        }
        if(style==8u && era<4u && !work)hem-=.047;
        if(era==1u)cutaway+=.029*(1-abs(s))-.023;
        if(uniformCut!=0u)cutaway=0;
        if(era==5u && uniformCut==0u)cutaway=skirt?.006*abs(s):.008*c*c;
        if(dressed)cutaway=cutaway*.38+.017*s*s;
        hem=clamp(hem+cutaway,seated?.284:.245,.942);
        float upper=era>=4u?.994:1.039;
        float level=lerp(upper,hem,t);
        float low=saturate((.932-level)*2.15);
        float hip=smoothstep(0,.116,upper-level);
        float seam=smoothstep(0,.08,upper-level);
        float fold=sin((cut==2u?24:16)*s+11*c+finish*.7)*(.002+(era==3u?.009:.005)*low)*seam;
        float pleat=sin(12*s+2*c+finish*.57+t*.69);
        float fullness=dressed?1:era<4u?.68:skirt?.82:.26;
        fold+=fullness*.013*pleat*seam*smoothstep(.04,.65,t);
        float seat=smoothstep(0,.087,t);
        float w=lerp(.106,(woman?.146:.154)+.037*hip+low*(.053+.006*finish),seat)+fold;
        float d=lerp(.072,.127+.038*hip+low*.065,seat)+fold;
        w+=low*(cut==0u?.025:cut==3u?.011:0);
        float advance=-.005+low*.053;
        // Alternate channels of cloth fall away from the hips. Broad
        // skirts, straight caftans and short tunics have different sections.
        float spread=block.w==15u?-.017:block.w==10u?.0:block.x==15u?.041:
            block.y==8u?-.019:style==1u?-.012:.002;
        w+=(spread+(woman?.022:0))*low*low;
        d+=low*low*(spread*.31+.002);
        d+=.022*smoothstep(.26,.75,low);
        w+=.016*smoothstep(.28,.77,low);
        // Soft pleats below the sash. Keep the rolled edge, but reduce
        // the bell shape of short work tunics and the rigid hip flare.
        if(!seated && era>=1u && era<4u)
        {
            w-=hip*(dressed?.008:.015)*(1-.54*low);
            if(dressed)
            {
                w+=.006*t*t;
                advance-=.019*smoothstep(.59,.88,t);
            }
        }
        // Fit the waist down to the hip before allowing the skirt to
        // widen. Jacket tails skim the trousers all the way to their hem.
        float ease=saturate((1.004-level)/.136);
        float smoothHip=smoothstep(.793,.982,level);
        // A cropped jacket falls nearly straight off the ribs. Its rear
        // has enough ease for the leading thigh, including on stairways.
        float beltWidth=jacket?lerp(woman?.157:.17,.184,ease):lerp(.153,.19,ease);
        float beltDepth=jacket?lerp(.118,.146,ease):lerp(.117,.139,ease);
        float fit=jacket?1:smoothHip;
        w=lerp(w,beltWidth+fold*.37,fit);
        d=lerp(d,beltDepth+fold*.41,fit);
        advance=lerp(advance,-.005,fit);
        if(jacket && block.w==14u)
        {
            float hemBand=smoothstep(.72,.952,t);
            w-=.009*hemBand;
            d-=.005*hemBand;
        }
        float tucked=1-smoothstep(0,.086,t);
        w-=.025*tucked;
        d-=.022*tucked;
        if(overlay)
        {
            float outseam=smoothstep(.74,1,abs(u));
            float facing=.018+.004*cos(9*u-1.7*t)-.006*outseam;
            float wrap=smoothstep(.025,.163,t);
            w+=facing*wrap;
            d+=(facing+.013*low+.006)*wrap;
            advance+=.003*wrap;
        }
        float sx=s*(1+.27*(1-s*s)),cz=c*(1+.27*(1-c*c));
        float broad=cz+cz*(1-abs(cz))*low*.72;
        if(seated)
        {
            // LabourPose.Chair bends the legs onto a fixed seat. Sew the
            // front of the skirt over the thighs in pelvis space. The back
            // falls to the bench and the long hems turn down over the knee.
            // A sleeping resident uses a different, unbent pose.
            float3 delta=p-pattern;
            float u=saturate((t-.088)/.912);
            float travel=u*max(.075,upper-hem-.058);
            float forward=min(.416,travel);
            float hang=max(0,travel-.416);
            // The Chair knees are at z=.468, y=.86 in the pelvis frame.
            // The centre flows over both knees while the sides drop to
            // seat level. The first visible row stays at the belt even on
            // short tunics, so its front cannot turn inside out.
            float rise=smoothstep(-.14,.72,c);
            float wrap=smoothstep(0,.088,t);
            float fall=sqrt(u);
            float width=lerp(.113,.174+.029*fall+.008*rise,wrap)+fold*.72;
            float reach=smoothstep(-.38,.76,c);
            float lap=1.010-.084*forward-.021*u-hang*.93;
            float sideDrop=(.125+.042*abs(s))*fall;
            float turn=smoothstep(.74,1,u)*(.045-.031*smoothstep(.314,.425,travel));
            float plane=lerp(.956-sideDrop,lap-turn,rise);
            float depth=-.005+cz*(.133+.012*fall)+forward*reach;
            float3 pose=float3(.026+sx*width,lerp(upper,plane,wrap),
                lerp(-.005+.082*cz,depth,wrap));
            delta.y*=1-.76*u;
            v.vertex.xyz=pose+delta;
            v.fabric.xyz=float3(s,t,c);
            v.part.x=20;
            v.fabric.w=4864+floor(255*(1-wrap)*smoothstep(.91,1.02,upper));
            float up=wrap*rise*(1-smoothstep(.339,.472,travel));
            v.normal=normalize(float3(s*(1-.54*up),.092+up,c*(1-up)));
            return;
        }
        float3 finalPoint=float3(.026+sx*w,level,advance+broad*d);
        float3 turn=piece==2u?float3(-.014*sx,.014,-.014*cz):0;
        p=lerp(finalPoint+(p-pattern),hanLayerFit(finalPoint+turn,profile),smoothstep(.672,.867,level));
        if(level<.906)
        {
            float side=smoothstep(-.91,.91,s);
            float swing=1-smoothstep(.787,.906,level);
            float h=s<0?0:9;
            v.part.x=h;
            // The lower front and rear panels span both thighs. Keep
            // the centre grain continuous when the leading foot changes.
            if(level<.819)
            {
                v.part.x=0;
                v.fabric.w=2304+floor(255*side+.5);
            }
            else v.fabric.w=5120+floor((1-swing*smoothstep(.0,.73,abs(s)))*255+.5);
        }
        else
        {
            v.part.x=20;
            v.fabric.w=4864+floor(saturate((level-.913)/.122)*255);
        }
        v.fabric.xyz=float3(overlay?u:s,t,c);
        float fluting=fullness*.29*cos(12*s+2*c+finish*.57+t*.69)*seam;
        if(overlay)fluting+=.204*sin(9*u-1.7*t)-.47*u*smoothstep(.76,1,abs(u));
        v.normal=piece==2u?normalize(float3(-.54*s,-1,-.54*c)):
            normalize(float3(s-fluting*c,.17+low*.08,c+fluting*s));
    }
    else if(kind==24)
    {
        // The seam coordinates are in the unscaled bind pose. The new
        // jacket is the torso surface itself, with an integral waistband.
        float belt=smoothstep(.91,1.015,y)*(1-smoothstep(1.026,1.092,y));
        float profileWidth=era==4u?.96:era==5u?.975:1.01;
        float ease=(float)cut*.013-.026;
        if(woman)ease-=.029*smoothstep(.88,.975,y);
        float fit=1+ease*smoothstep(.14,.83,y)*(1-smoothstep(1.12,1.33,y));
        fit+=(profileWidth-1)*smoothstep(.84,1.17,y)*(1-smoothstep(1.22,1.36,y));
        fit+=belt*(finish==2u?.043:-.019);
        fit-=outer?.068*smoothstep(.85,.98,y):0;
        if(court)fit-=.068*smoothstep(1.08,1.21,y);
        // Pleated trousers are broader at the knee, tapered towards the
        // boot. Vary the cloth, never the skeleton or sole.
        float knee=1-smoothstep(.045,.318,abs(y-.52));
        float side=sign(p.x-.026);
        p.x+=side*knee*(era<4u?.009:.001);
        p.xz=float2(.026,0)+(p.xz-float2(.026,0))*fit;
        p.z+=.002*knee;
        if(y<.932)
        {
            // Follow the actual cut. The rest pose has an offset left knee
            // and the forward knee reaches far beyond the calf on a stride.
            bool skirt,jacket;
            float hem=hanHem(block,ticket,uniformCut,woman,outer,skirt,jacket);
            // This row is on the sharpest part of the hip. Ease its
            // side seam inside the skirt when weight shifts to one leg.
            if(woman && (block.z>0u || skirt))
                p.x-=side*.013*(1-smoothstep(.02,.073,abs(y-.912)));
            if(jacket && block.z!=0u)
                p.x-=side*.014*smoothstep(.76,.838,y);
            float tuck=smoothstep(hem-.081,hem+.026,y)*(1-smoothstep(.675,.897,y));
            float turn=smoothstep(.32,.451,y)*(1-smoothstep(.51,.719,y));
            p.z-=tuck*(.029+.036*turn);
            p.x-=side*tuck*(.023+(side<0?.037:.019)*turn);
            if(era<4u && y<.52 && (era==0u || style==13u || style==15u || style==16u || style==18u || style==19u))
            {
                // Taper bare shins towards the ankle around the moving leg,
                // preserving both shoe sockets and the calf belly.
                float high=side>0?.466:.488;
                float u=saturate((y-.066)/(high-.066));
                float2 ankle=side>0?float2(.109,-.014):float2(-.122,.054);
                float2 centre=lerp(ankle,side>0?float2(.141,.146):float2(-.133,.167),u);
                float2 radial=v.fabric.xz-centre+float2(.026,0);
                float taper=.308*(1-smoothstep(.146,.416,y))+.069;
                p.xz-=radial*taper;
            }
            if(era<4u && block.w>4u)
            {
                // The existing shin row flares above the boot shaft.
                float lip=1-smoothstep(.014,.035,abs(y-.319));
                p.x+=side*.009*lip;
                p.z+=.012*lip;
            }
        }
        if(!outer && !court)
        {
            if(block.x==1u)
            {
                float neck=smoothstep(1.356,1.402,y)*(1-smoothstep(1.416,1.428,y));
                p.z-=.006*neck*smoothstep(.023,.056,v.fabric.z);
            }
            float rib=smoothstep(.924,1.087,y)*(1-smoothstep(1.177,1.363,y));
            float bulk=block.w==13u?.022:block.w==14u?.013:era<4u?.007:.003;
            float pleat=.005*sin(v.fabric.x*76+5*y)*smoothstep(.029,.083,abs(v.fabric.z));
            p.xz+=float2(v.fabric.x,v.fabric.z)*(bulk+pleat)*rib*6.1;
            if(block.w==14u || block.w==13u)p.x+=sign(p.x-.026)*.008*rib;
            if(era>=4u && block.z>0u)
            {
                bool formal=block.y==10u || block.y==11u;
                float waist=smoothstep(.922,.997,y)*(1-smoothstep(1.103,1.268,y));
                float jacket=formal?.016:block.w==14u?.021:.024;
                p.x+=v.fabric.x*waist*jacket*(woman?5.4:6.8);
            }
        }
    }
    else if(kind==25)
    {
        float side=sign(p.x-.026);
        if(onDuty)
        {
            float under=smoothstep(.822,.956,y);
            float x=.026+side*(.171+(1.38-y)*.12);
            p.x=lerp(p.x,x+(p.x-x)*.702,under);
            p.z=lerp(p.z,-.01+(p.z+.01)*.66,under);
        }
        else if(!outer)
        {
            p+=hanSleeveEase(block,ticket,y,side,v.fabric.x,v.fabric.z);
            if(block.w>=8u)
                v.normal=normalize(v.normal-float3(0,.22*(1-smoothstep(.905,1.205,y)),0));
        }
        v.fabric.xyz=float3(v.vertex.x-.026,y,v.vertex.z);
    }
    else if(kind==29 || kind==38)
    {
        bool roots=kind==29;
        bool temple=piece==4u || piece==5u;
        bool crop=!woman && (cut==4u || (era>=4u && cut==2u));
        bool curl=style==14u || style==15u || style==16u;
        bool young=fmod(floor(max(0,look.w)*.1),4)>0 && !onDuty;
        bool modernMan=!woman && era>=4u;
        bool bob=woman && !curl && cut==4u;
        bool fringe=piece==3u || piece==10u || piece==12u;
        bool bangs=!curl && (cut==1u || (cut==3u && !modernMan) || young);
        // Use a few short, low sweeps above the clippers' taper. Leave
        // the very close cut and the sections inside a hat entirely smooth.
        bool brushCut=crop && cut==4u && !curl && !covered &&
            (piece==1u || piece==2u);
        if(!roots && ((covered && !temple) || (crop && !brushCut) || (fringe && !bangs) ||
            (temple && modernMan && !young) || (piece==5u && !woman && !young) ||
            ((modernMan || bob) && (piece==8u || piece==9u))))
        {
            v.part.w=-1;
            return;
        }
        float h=roots?y:v.fabric.z;
        float2 axis=p.xz-float2(.026,0);
        if(roots)
        {
            float r=length(v.fabric.xz);
            float2 arc=v.fabric.xz/max(1,r);
            float t=r<.5?1:r-1;
            float3 unit=float3(12.5*axis.x,9.65*(h-1.566),10*axis.y);
            bool bound=woman || (era<4u && style<=9u);
            bool knot=cut==2u || (woman && cut==0u && finish==3u);
            bool high=knot && era<4u && (style<=1u || style==4u || style==5u ||
                style==25u || style==26u || curl);
            bool braids=(woman && (cut==1u || cut==3u || (era==0u && finish==1u))) ||
                (cut==3u && era<4u && (style==21u || style==7u || style==17u));
            float2 comb=arc;
            if(!covered && !crop && !bob)
            {
                float slope=high?.852:bound?knot?-.097:.103:.87;
                comb.y=unit.z*slope+unit.y*(1-abs(slope)*.61);
                comb.x=unit.x;
                if(braids)
                {
                    comb.x=.51*unit.x+sign(unit.x)*unit.z*.856;
                    comb.y=unit.y-.106*unit.z;
                }
            }
            v.fabric.xyz=float3(comb.x,t,comb.y);
        }
        if(covered)
        {
            // Roll the crown into the lining. Keep the roots in front
            // of the ears in place under both hats and duty headgear.
            float fold=smoothstep(1.558,1.664,h);
            float top=smoothstep(1.607,1.676,h);
            float2 room=float2(.089,.102)-float2(.006,.008)*fold-float2(.028,.036)*top;
            float2 ratio=axis/room;
            float scale=rsqrt(max(1,dot(ratio,ratio)));
            p.xz+=axis*(scale-1)*smoothstep(1.55,1.582,h);
            p.y-=.016*fold;
        }
        else
        {
            // Apply the cut to the underlayer and the swept locks in
            // the same coordinates so neither tears away at the part.
            float2 radial=axis*rsqrt(max(.0004,dot(axis,axis)));
            float front=smoothstep(.12,.92,radial.y);
            float crest=smoothstep(1.57,1.673,h);
            float sweep=smoothstep(1.598,1.657,h);
            if(roots && bangs && !crop)
            {
                float edge=(1-smoothstep(.019,.41,v.fabric.y))*front;
                p.y-=edge*(young?.015:.012);
                p.xz+=.004*edge*radial;
            }
            if(modernMan)
            {
                float lower=1-smoothstep(1.502,1.589,h);
                p.y+=.009*lower*saturate(-radial.y);
                p.xz-=.004*lower*radial;
            }
            float bend=smoothstep(1.564,1.618,h)*(1-smoothstep(1.632,1.68,h));
            float flow=finish==1u || finish==3u?-1:1;
            float drift=(finish==0u?.004:finish==1u?-.012:finish==2u?.015:-.004);
            float brush=crest*(1-crest)*4;
            float fullness=woman?.002:0;
            float lift=cut==2u?.002:cut==0u?.003:cut==3u?.007:.001;
            if(bob && roots)
            {
                // Open the nape into a bob using the same continuous
                // surface. The innermost row stays tucked into the scalp.
                float t=v.fabric.y;
                float fall=smoothstep(.001,.035,t)*(1-smoothstep(.16,.51,t));
                fall*=1-smoothstep(.08,.57,radial.y);
                float roll=.97+.07*smoothstep(.03,.16,t);
                float2 ends=v.fabric.xz*float2(.102,.115)*roll;
                // The two asymmetric shoulder wraps need a small extra
                // clearance when this side of the head lowers during work.
                float collar=block.x==9u?.043:
                    (block.x==5u || block.x==6u || block.x==15u)?.018:
                    (block.x==7u || block.x==12u)?.003:0;
                float bottom=1.453+collar+.173*t+.006*sin(8*radial.x)+.009*radial.x*flow;
                p.xz+=fall*(ends-axis);
                p.y+=fall*(bottom-h);
                v.normal=normalize(lerp(v.normal,float3(radial.x,-.19,radial.y),fall));
            }
            if(bob && temple)
            {
                float tip=smoothstep(.41,1,y);
                p.y-=tip*.046;
                p.xz+=tip*radial*.011;
            }
            if(crop)
            {
                drift*=.115;
                lift=cut==2u?-.028:-.021;
                fullness=cut==2u?-.007:-.005;
                p.z+=.004*crest+.003*front*bend;
                if(brushCut)
                {
                    p.xz-=.004*radial;
                    p.y-=.002*crest;
                }
                else
                {
                    float templeFade=smoothstep(.19,.88,abs(radial.x));
                    float napeFade=smoothstep(.43,.97,-radial.y);
                    float graduation=(1-smoothstep(1.49,1.597,h))*max(templeFade,napeFade);
                    p.y+=graduation*(modernMan?.009-.006*napeFade:.004);
                    // At street scale, the coarse arc between two locks
                    // must still clear the back of the head.
                    float roll=napeFade*smoothstep(1.465,1.514,h)*(1-smoothstep(1.54,1.605,h));
                    p.xz+=radial*(.003*roll+.0015*graduation*(1-2*napeFade));
                }
            }
            else if(!woman && era>=4u)
            {
                drift*=cut==1u?.23:.52;
                float quiff=cut==0u?.005:cut==3u?.017:.001;
                p.y+=quiff*bend*front*(1-.35*flow*radial.x)*(.49+.51*sweep);
                p.z+=.007*bend*front-(cut==3u?.018:.005)*crest;
                p.x+=flow*(cut==1u?.014:.009)*bend*front*sweep;
                lift-=cut==0u?.015:cut==1u?.021:.01;
                fullness-=.006;
                if(cut==3u)p.y+=.007*front*bend;
            }
            else if(cut==0u || cut==4u)
            {
                float wave=.5+.5*cos(11*radial.x+3*radial.y+finish);
                fullness+=.009*wave*(1-front);
            }
            if(curl && !crop)
            {
                float curlWave=sin(13*radial.x+5*radial.y+89*h)*cos(14*radial.y-108*h);
                fullness+=.006+.003*curlWave;
                lift+=.005+.002*curlWave;
            }
            if(young)fullness+=.004;
            p.xz+=brush*fullness*radial;
            p.x+=drift*(crest+.52*bend*front)*sweep;
            p.y+=lift*crest+drift*radial.x*brush*.52*sweep;
            if(kind==38 && fringe)
            {
                float arc=4*y*(1-y);
                p.y-=arc*(young?.009:cut==3u?.006:.004);
                p.z+=arc*.003;
                p.x+=flow*arc*.004;
            }
        }
    }
    else if(kind==32)
    {
        if(((uint)look.w&1u)!=0u)hanFittedHat(v,ticket,profile,modern);
        return;
    }
    else if(kind==30 || kind==33)
    {
        bool queue=style==2u && era>0u && era<4u && !woman;
        bool tied=cut==0u || (!woman && cut==4u) || (queue && cut==2u);
        if(covered || !tied || (woman && cut==0u && (finish==3u || (era==0u && finish==1u))) ||
            (!woman && (era>=4u || finish==3u)))
        {
            v.part.w=-1;
            return;
        }
        float tip=1-y;
        float lengthen=woman?.026:queue?.124:-.047;
        p.y-=tip*lengthen;
        p.x+=tip*(.011*float(finish)-.012);
        // Let the tied length curve out over a raised hood.
        p.z-=tip*.015+(block.x==9u?.061*smoothstep(.125,.63,tip):block.x==6u?.018*tip:0);
        if(queue)p.x=.026+.47*(p.x-.026);
    }
    else if(kind==35)
    {
        bool braided=woman?(cut==1u || cut==3u || (era==0u && finish==1u)):
            (cut==3u && era<4u && (style==21u || style==7u || style==17u));
        if(covered || !braided)
        {
            v.part.w=-1;
            return;
        }
        float tip=1-y;
        float side=piece==1u?1:-1;
        bool longBraid=style==7u || style==8u || style==17u || style==21u;
        bool young=fmod(floor(max(0,look.w)*.1),4)>0;
        // The two braids follow the turn of the skull before falling
        // across the back. Allow extra room for a folded hood or a cape.
        bool mantle=block.x==6u || block.x==7u || block.x==12u || block.x==15u;
        float room=block.x==9u?.116:mantle?.059:block.x==2u?.051:
            block.x==8u || block.x==4u || block.x==5u?.037:longBraid?.012:0;
        float swing=smoothstep(.359,.907,tip);
        p.z-=(room+(cut==1u?.008:0))*swing;
        p.y+=tip*(.006*float(finish)+(young?.037:longBraid?-.014:0));
        p.x+=side*swing*(cut==1u?-.008:.014)+tip*(.003*finish-.004);
    }
    else if(kind==36 || kind==37)
    {
        bool knot=cut==2u || (finish==3u && cut==0u && woman);
        if(woman && era==0u && finish==1u)knot=false;
        bool pin=era>1u && era<4u && (style<=1u || style==4u || style==5u || style==25u || style==26u);
        bool coil=era<4u && (style==14u || style==15u || style==16u);
        bool tied=woman || (era<4u && (style<=1u || (style>=3u && style<=9u)));
        bool young=fmod(floor(max(0,look.w)*.1),4)>0;
        if(covered || !tied || !knot || (kind==37 && (!pin || young)))
        {
            v.part.w=-1;
            return;
        }
        // Keep the coil and pin in one frame. Rotate that whole frame
        // down at the nape for a low chignon, including the lighting normals.
        uint build=(profile>>7)&3u;
        float dy=build==0u?(woman?-.048:0):build==1u?(woman?.052:.095):(woman?-.049:-.08);
        float3 centre=float3(.026,1.681+dy,-.060);
        float3 q=p-centre;
        float size=young?.73:woman?1:.74;
        if(pin || coil)
        {
            centre.x+=.004*(float(finish)-1.5);
            centre.y-=.004*finish;
            centre.z+=.018-.013*finish;
            if(era==2u)size*=.928;
            if(coil)q.x*=1.17;
        }
        else
        {
            q.yz=float2(.5*q.y+.866*q.z,.5*q.z-.866*q.y);
            v.normal.yz=float2(.5*v.normal.y+.866*v.normal.z,.5*v.normal.z-.866*v.normal.y);
            centre.y-=.106+.011*finish;
            centre.z=-.108;
            size*=style==9u || style==19u?1.13:.9;
        }
        p=centre+q*size;
    }
    else if(kind==31)
    {
        // The closed top inside the jaw pulls the upper normals upward.
        // Match the shadow under the jaw without changing the socket.
        float shade=smoothstep(1.437,1.517,y);
        v.normal=normalize(lerp(v.normal,float3(v.fabric.x*21,-.77,v.fabric.z*21+.14),shade));
    }
    else if(kind==28)
    {
        // Keep the socket, lids and the separate corneal surfaces together.
        // The fitted body may have a different height from the original rig.
        float x=p.x-.026,ax=abs(x),h=piece==2u?1.57:v.fabric.z;
        float jaw=1-smoothstep(1.461,1.535,h);
        float bridge=smoothstep(.091,.105,p.z)*smoothstep(1.498,1.519,h)*(1-smoothstep(1.524,1.557,h));
        float cheek=smoothstep(1.474,1.523,h)*(1-smoothstep(1.566,1.596,h));
        float age=fmod(floor(max(0,look.w)*.1),4);
        bool child=age>0 && !onDuty;
        float under=child?(age==2?.37:age==3?1:.79):0;
        p.x+=x*(jaw*(.025*(float(cut)-2)-under*.085)+cheek*(.016*(float(finish)-1.5)+under*.04));
        p.z+=bridge*(.0024*(float(finish)-1.5)-under*.006);
        p.y+=jaw*(.0017*(float(cut)-2)+under*.008);
        // The open lower ring of the head must stay inside the skinned
        // neck even when the jaw is wide. Keep the chin's outline intact.
        if(piece==0u && h<1.49)
        {
            float recess=(1-smoothstep(1.463,1.49,h))*(1-smoothstep(.024,.052,p.z));
            p.xz-=float2(x,p.z+.008)*float2(.186,.142)*recess;
        }
        // The lid and cornea have coincident rim samples and identical
        // heights. Move the rim once, sliding the iris below the upper lid.
        // The ticket and original build de-synchronize nearby residents.
        if(piece!=2u && ax<.065 && abs(h-1.551)<.024 && p.z>.036)
        {
            float seed=frac(.173*float(profile&511u)+.239*float(design)+.157*look.x);
            float rhythm=_Time.y/(3.13+1.67*seed)+seed;
            float pulse=1-smoothstep(.001,.024,abs(frac(rhythm)-.5));
            float socket=smoothstep(.006,.015,ax)*(1-smoothstep(.046,.064,ax))
                *(1-smoothstep(.007,.023,abs(h-1.551)))*smoothstep(.043,.068,p.z);
            float dy=(h-1.5492)*socket*pulse*.931;
            p.y-=dy;
            p.z+=.001*socket*pulse;
            if(piece==1u)
            {
                // Preserve the iris diameter even when the eye is almost shut.
                v.fabric.z=length(v.fabric.xy*float2(.48,1.29))+.65*pulse;
                v.fabric.y-=dy*160.51;
                v.fabric.x-=.067*sin(6.283*rhythm+1.1*sin(11.3*rhythm));
            }
        }
        if(piece==0u)
        {
            float2 warm=float2((ax-.047)*41,(h-1.532)*60);
            v.fabric.z=smoothstep(.052,.081,p.z)*exp2(-1.44*dot(warm,warm))
                +.42*bridge;
            float beard=woman || child?0:fmod(look.y,10);
            if(beard>.5)
            {
                float moustache=h+.010*smoothstep(.009,.032,ax);
                float lip=(1-smoothstep(.019,.036,ax))*smoothstep(1.491,1.499,moustache)
                    *(1-smoothstep(1.5,1.507,moustache))*smoothstep(.065,.084,p.z)
                    *(.51+.43*smoothstep(.0,.007,ax));
                float chin=1-smoothstep(1.47,1.486,h-ax*.417);
                if(beard<1.5)chin*=1-smoothstep(.011,.029,ax);
                float grain=.912+.048*sin(ax*462+173*h);
                float whiskers=grain*max(lip,chin)*smoothstep(.004,.052,p.z)*(1-saturate(v.fabric.x*1.9));
                v.fabric.z-=whiskers;
                p.z+=whiskers*.006;
                p.y-=whiskers*jaw*(beard<1.5?.006:.011);
                p.x+=x*whiskers*.061;
            }
        }
    }
    v.vertex.xyz=p;
}

float hanPaint(float distance,float blur)
{
    return 1-smoothstep(-blur,blur,distance);
}

// Pigment is interpolated over the reduced MakeHuman topology. Lip colour
// and occlusion are sampled from the original loops, not projected in XY.
half3 hanPortrait(float3 p,half3 skin,uint profile)
{
    uint piece=profile>>9;
    uint style=profile&31u;
    bool female=(profile&32u)!=0u;
    half3 ink=style==21u?half3(.328,.208,.118):style==26u?half3(.379,.317,.256):
        style==20u || style==23u?half3(.254,.165,.118):half3(.142,.097,.082);
    if(piece==2u)
    {
        float taper=smoothstep(.79,1,p.x)+.76*(1-smoothstep(0,.14,p.x));
        return lerp(ink,skin,(.159+.277*abs(p.y)+.38*taper));
    }
    if(piece==1u)
    {
        // Coordinates live on a convex cap stitched to the eyelids.
        float2 uv=p.xy;
        uv.y-=.091;
        float radius=length(uv);
        float blur=clamp(.39*max(fwidth(uv.x),fwidth(uv.y)),.017,.68);
        half3 sclera=lerp(half3(.923,.869,.794),skin,.308);
        half3 iris=style==21u||style==26u?half3(.223,.401,.39):half3(.329,.202,.116);
        iris*=1.036-.409*uv.y;
        float low=1-smoothstep(.031,.195,abs(radius-.743));
        iris+=low*max(0,-uv.y)*half3(.173,.112,.042);
        iris=lerp(iris,ink*.38,hanPaint(radius-.571,blur));
        iris=lerp(iris,ink*.52,smoothstep(.76,1,radius));
        half3 result=lerp(sclera,iris,hanPaint(radius-1,blur));
        result*=1-.232*smoothstep(.59,1.03,p.z)-.185*smoothstep(-.1,.9,uv.y);
        float glint=hanPaint(length(uv-float2(-.34,.31))-.193,blur);
        glint+=.491*hanPaint(length(uv-float2(.431,-.495))-.093,blur);
        result=lerp(result,half3(1,.973,.881),glint*.82*(1-smoothstep(.27,.65,blur)));
        return lerp(result,ink,.83*smoothstep(1.23,1.63,p.z));
    }
    float warmth=saturate(p.z);
    half3 base=skin*half3(1.056,1.044,1.028);
    base*=1+warmth*half3(.082,-.052,-.034);
    half3 lip=skin*(female?half3(.981,.614,.652):half3(.95,.724,.759));
    half3 colour=lerp(base,lip,saturate(p.x));
    colour=lerp(colour,ink,saturate(-p.z)*.87);
    return colour*lerp(half3(.113,.057,.031),half3(1,1,1),saturate(p.y));
}

// Field dress uses the unused lining slot for a lossless RGB24 dye. The
// pattern is sampled in the unmoving bind space, with derivative-based
// fade to the average finish as the camera leaves the formation.
half3 hanArmour(float kind,float dye,float3 p)
{
    uint k=(uint)dye;
    half3 c=half3((k>>16u)&255u,(k>>8u)&255u,k&255u)*(1.0h/255.0h);
    float span=max(length(ddx(p)),length(ddy(p)));
    float fine=1-smoothstep(.0025,.018,span);
    float broad=1-smoothstep(.012,.047,span);
    if(kind==42 || kind==46)
    {
        // Overlapping lames are curved geometry. These are the splits,
        // fasteners and interleaved links within a single course.
        float2 scale=kind==42?float2(23.0,19.0):float2(43,57);
        float2 a=float2(p.x+.58*p.z,p.y-1.023)*scale;
        a.x+=.5*fmod(abs(floor(a.y)),2.0);
        float2 q=frac(a)-.5;
        if(kind==42)
        {
            // Staggered lacing and chipped corners, with the narrow shadow
            // under each course carried into the middle distance.
            float bevel=max(abs(q.x),abs(q.x)+max(0.,q.y-.27)*.52);
            float edge=smoothstep(.386,.483,bevel);
            float rim=smoothstep(.32,.45,q.y);
            float cord=1-smoothstep(.063,.114,length(float2(abs(q.x)-.226,q.y-.129)));
            c*=1+broad*(.079-.342*edge-.255*rim+.19*q.y);
            c=lerp(c,half3(.91,.721,.472),cord*fine*.76);
        }
        else c*=1+fine*(.15-.36*smoothstep(.06,.151,abs(length(q)-.315)));
    }
    if(kind==51)
    {
        float ridge=abs(frac((p.x+.27*p.z)*13.)-.5);
        c*=1+broad*(.061-.122*smoothstep(.14,.48,ridge));
    }
    if(kind==52||kind==53||kind==41)
    {
        float v=p.y*(kind==52?84:58)+p.z*19+sin(22*p.x+7*p.y)*1.68;
        float wave=sin(v)+.31*sin(v*2.1);
        float valley=1-smoothstep(.0,.39,abs(wave+.49));
        float soft=kind==41?.255:kind==52?.353:.458;
        if(kind==41 && abs(p.x)>.278)soft=0;
        if(kind==53)soft*=.53+.47*(1-smoothstep(.04,.215,abs(p.y-.534)));
        c*=1+broad*soft*(.063*wave-.131*valley);
    }
    if(kind==54)
    {
        // Raised ribs separate the forged gores. Peened fasteners sit on
        // both sides of each rib, above the enamelled brow binding.
        float theta=atan2(p.x,p.z+.009);
        float seam=abs(frac(theta*1.27324+.5)-.5);
        float bevel=hanHatLine(seam,.036,.022);
        float lip=hanHatLine(seam-.064,.016,.012);
        float edge=hanHatLine(p.y-1.643,.0024,.001);
        float stud=length(float2((seam-.132)*.092,p.y-1.651));
        float mark=hanHatLine(stud,.004,.0017);
        float alloy=sin(289*p.y+118*p.x+1.3*sin(theta*11));
        c*=1+broad*(.077-.171*seam-.251*bevel+.169*lip-.118*edge)
            +fine*(.027*alloy-.25*hanHatLine(stud-.005,.0016,.001));
        c=lerp(c,half3(.892,.723,.408),mark*broad*.91);
    }
    if(kind==55)
    {
        float fibre=sin(360*p.x+67*p.z+82*p.y);
        c*=1+.15*fine*fibre;
    }
    if(kind==48)
    {
        float3 t=floor(p*float3(20,27,22));
        float phase=sin(1.4*t.x+.9*t.z+sin(t.y*.85))*cos(.81*t.y-.5*t.z);
        c=lerp(c,phase>.38?c*1.22:phase<-.18?c*half3(.68,.77,.69):c,broad);
    }
    if(kind==44 || kind==49)
    {
        float grain=p.x*139+p.z*188+2*sin(31*p.y+12*p.z);
        c*=1+fine*(.046*sin(grain)+.023*sin(grain*1.57));
    }
    if(kind==43 || kind==42 || kind==46)
        c*=1+.012*fine*sin(p.y*182+p.x*56+p.z*74);
    return c;
}

#include "HanTextiles.cginc"

half3 hanResidentColour(float4 part,float3 p,float4 look,half3 rgb,half3 skin)
{
    float kind=part.w;
    if(kind<24)return rgb;
    if(kind>=40)return hanArmour(kind,part.z,p);
    uint profile=(uint)part.z,style=profile&31u;
    uint ticket=hanTicket(look.z),design=hanSample(ticket);
    uint cut=design>>2,finish=design&3u;
    uint era=(ticket>>5)&7u;
    bool modern=era==5u;
    bool female=(profile&32u)!=0u;
    if(kind==28)return hanPortrait(p,skin,profile);
    if(kind==26 || kind==31)
    {
        if(kind==26 && (profile&64u)!=0u && p.y<.809)
        {
            float grooves=abs(frac((p.y-.715)*47.+.082*p.x)-.5);
            float joint=(1-smoothstep(.021,.11,grooves))*(1-smoothstep(.77,.784,p.y));
            return skin*(1.069-.192*joint);
        }
        if(kind==26 && p.y<.752)
        {
            float tip=saturate((.745-p.y)*28);
            float flutes=1-smoothstep(.016,.125,abs(frac(1.948*p.z+.5)-.5));
            return skin*(1.038-.137*flutes*tip);
        }
        return skin*1.036;
    }
    if(kind==37)
    {
        half3 gold=era==2u?half3(.844,.633,.337):half3(.929,.735,.397);
        half3 stone=finish==0u?half3(.374,.624,.565):finish==1u?half3(.792,.274,.197):
            finish==2u?half3(.853,.826,.726):half3(.247,.453,.512);
        if((profile>>9)==2u)return p.y<.023?gold:stone*(1.036+.12*p.z);
        if((profile>>9)==1u)return stone*(.91+.21*p.y+.067*p.z);
        float ring=1-smoothstep(.33,.43,abs(frac(p.y*.239)-.5));
        return gold*(.81+.149*p.z+.13*ring);
    }
    if(kind==29 || kind==30 || kind==35 || kind==36 || kind==38)
    {
        half3 hair=style==21u?half3(.508,.338,.192):style==20u || style==23u?half3(.331,.222,.174):
            style==26u?half3(.651,.609,.475):half3(.174,.133,.128);
        if((profile&64u)!=0u)
        {
            uint shade=(design+((profile>>7)&3u)*7u+style)%5u;
            hair=lerp(hair,shade==0u?half3(.265,.195,.14):shade==1u?half3(.368,.279,.18):
                shade==2u?half3(.133,.097,.076):half3(.182,.136,.12),.51);
        }
        if(era>=4u && cut==4u)hair=lerp(hair,half3(.346,.231,.193),.47);
        if(era>=4u && (style==20u || style==23u || style==24u))
        {
            half3 tone=finish==1u?half3(.445,.303,.211):finish==0u?
                half3(.25,.178,.154):finish==2u?half3(.578,.451,.300):half3(.156,.126,.123);
            hair=lerp(hair,tone,.74);
        }
        // Each sweep carries a local coordinate across the lock. Keep
        // the grain parallel to its curved edge, through braids and turns.
        bool curl=style==14u || style==15u || style==16u;
        float t=p.y;
        float angle=atan2(p.x,p.z+.00001);
        float phase=angle;
        float gloss;
        float depth=1;
        if(kind==29)
        {
            float wave=.041*sin(5*angle+6*t)+.14*sin(3*t+finish)*t;
            phase=16*(angle+wave);
            float arc=.41+.082*cos(3*angle+finish);
            gloss=1-smoothstep(.0,.163,abs(t-arc));
            float edge=1-smoothstep(.018,.124,t);
            depth=.974-.113*edge;
            if(era>=4u && !female && ((ticket&8192u)!=0u || (profile&64u)!=0u))
                hair=lerp(hair,skin,(cut==2u?.42:.22)*(1-smoothstep(.03,.24,t)));
            else if(era>=4u && !female)
            {
                // Fade grows higher above the ear than on the forehead.
                float side=1-smoothstep(.06,.84,p.z);
                float edgeVar=.015*sin(37*angle+4*finish)+.009*cos(15*angle-3*t);
                float taper=1-smoothstep(.044,.139+.241*side,t+edgeVar);
                float grade=cut==2u?.64:cut==4u?.56:.226;
                hair=lerp(hair,skin,grade*taper*(.39+.61*side));
                if(cut==2u || cut==4u)
                {
                    float brushScale=1-smoothstep(.32,.7,t);
                    phase+=.53*sin(11*angle-16*t+.62*sin(7*angle))+
                        brushScale*(1.35*sin(3*angle+3*t)+2.83*sin(2*angle)*t);
                    depth*=1-.038*brushScale*sin(25*angle+45*t);
                    gloss*=cut==2u?.4:.7;
                }
            }
            if(curl)phase+=1.54*sin(46*t+2*sin(phase));
        }
        else if(kind==38 && curl)
        {
            float r=length(p.xy);
            phase=4*atan2(p.x,p.y+.00001)+8*r;
            gloss=1-smoothstep(.019,.29,abs(r-.294));
            depth=1.066-.154*r;
        }
        else if(kind==38)
        {
            float seed=float(profile>>9);
            float path=p.x+.14*sin(5*t+seed)+.23*t;
            phase=6.64*path+seed;
            float arc=.364+.12*sin(seed+path*.53);
            gloss=1-smoothstep(.0,.205,abs(t-arc));
            depth=1.008-.094*smoothstep(.41,1,abs(p.x))-.036*smoothstep(.68,1,t);
        }
        else
        {
            phase=(kind==30?9:kind==35?4:6)*angle+1.08*sin(8*t);
            float turns=kind==35?8.82:kind==36?3.41:1.42;
            gloss=.5+.5*cos(t*turns*6.283+.69*p.x);
            depth=.97+.052*cos(phase);
            if(kind==35)
            {
                float tie=.117;
                float dist=abs(t-tie);
                float trim=.037;
                if(dist<trim)
                {
                    half3 binding=finish==0u?half3(.148,.351,.341):half3(.541,.219,.142);
                    if(dist>trim*.64 || finish==2u)binding=half3(.876,.621,.295);
                    return binding*(.931+.071*p.z+.051*sin(536*t));
                }
            }
        }
        float spread=fwidth(phase);
        float broad=1-smoothstep(1.05,3.22,spread);
        float fine=1-smoothstep(.287,.783,spread);
        float flow=phase+.23*sin(2*phase+2*t);
        float strands=.059*cos(flow)+.032*sin(flow*2-.34);
        float fibre=.057*cos(4*flow)+.034*sin(7*flow+2*t);
        float shine=gloss*(.79+.24*cos(phase)*broad+fine*.16*cos(5*flow));
        hair*=depth*(.93+.05*finish+broad*strands+fine*fibre+.143*shine);
        return hair+half3(.041,.042,.051)*shine;
    }
    if(kind==33)
    {
        half3 tie=finish==0u?half3(.164,.388,.371):half3(.531,.201,.134);
        float edge=abs(p.y-.81);
        if(edge>.032 || finish==2u)tie=half3(.837,.612,.31);
        return tie*(.949+.042*sin(392*p.y)+.068*p.z);
    }
    if(kind==32)
    {
        uint cap=hanHatCut(ticket,style,((uint)look.y/10u)%10u);
        return hanHatDye(cap,style,ticket,p);
    }
    if((profile&64u)!=0u)return rgb;
    float y=p.y;
    uint outfit=((uint)look.y/10u)%10u;
    if(outfit!=0u)
    {
        float height=kind==27?.06:kind==25 || kind==34 || kind==39?1.071:y;
        rgb=modernGarment((float)outfit,height);
    }
    if(kind==27)
    {
        if(y<.021)return modern && finish==3u?half3(.77,.74,.68):half3(.158,.124,.112);
        if(modern && p.z>.062 && p.z<.131 && abs(p.x)<.41)
        {
            bool formal=(uint)look.y/100u==6u || outfit==1u || outfit==5u;
            // Short diagonal laces taper at the instep and fade in the street.
            float span=.41-2*(p.z-.062);
            float row=abs(frac(p.z*80+.23*p.x)-.5);
            float cord=(1-smoothstep(.092,.183,row))*(1-smoothstep(.0,.07,abs(p.x)-span));
            float fine=1-smoothstep(.004,.018,fwidth(p.z));
            return lerp(rgb,formal?half3(.221,.179,.157):half3(.79,.76,.692),cord*fine);
        }
        if(style!=8u && (era<=1u || style==13u || style==19u) && era<4u && p.z>.045)
        {
            // Leather cross straps and a woven toe piece on light sandals.
            float crossed=abs(p.z-.112)-.042*abs(p.x);
            if(abs(crossed)<.011 || (p.z>.144 && finish==2u))return half3(.422,.263,.155);
            return skin*.86;
        }
        if(era==4u || (modern && outfit==0u))return lerp(half3(.164,.129,.112),half3(.319,.213,.158),.236*finish);
        return modern?rgb:lerp(half3(.258,.196,.15),half3(.408,.314,.219),(float)finish/4);
    }
    return hanTextiles(part,p,look,rgb,skin);
}
#endif
