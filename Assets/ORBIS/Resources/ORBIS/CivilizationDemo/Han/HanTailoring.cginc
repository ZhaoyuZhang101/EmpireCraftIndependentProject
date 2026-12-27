#ifndef ORBIS_HAN_TAILORING
#define ORBIS_HAN_TAILORING

// ResidentPattern.cs assigns pattern 24 and above to the sewn character.
// All below are still available for military fittings, cargo and vehicles.
// The same packed dye determines cuts in the ink, colour, selection and
// both shadow passes. No simulated resident state lives in this shader.
uint hanTicket(float dye) { return (uint)dye >> 8; }
uint hanSample(uint ticket) { return max(1u,ticket&31u)-1u; }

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

float cuffLevel(uint ticket,uint style)
{
    uint design=hanSample(ticket),era=(ticket>>5)&7u,job=(ticket>>8)&15u;
    bool work=(job>=1u && job<=7u) || job==10u || job==13u || job==14u;
    bool light=style==13u || style==15u || style==16u || style==18u || style==19u;
    if(style==8u && era<4u)return work?.923:.843+.018*(float)(design&3u);
    float start=era==5u?(.84+.104*(float)(design&3u)):
        era==4u?.851+.070*(float)(design&3u):
        era==0u?1.145+.041*(float)(design&3u):
        era==1u||light?1.024+.047*(float)(design&3u):
        era==3u?.83+.022*(float)(design&3u):.851+.030*(float)(design&3u);
    return work?max(start,1.002):start;
}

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
    if(kind==34)
    {
        bool female=(profile&32u)!=0u;
        bool seated=(ticket&32768u)!=0u;
        uint trade=(ticket>>8)&15u;
        bool work=trade>=1u && trade<=7u || trade==10u || trade==13u || trade==14u;
        float s=v.fabric.x,t=v.fabric.y,c=v.fabric.z;
        bool robes=style==10u || style==12u || style==14u || style==25u;
        bool formal=trade==8u || trade==9u || trade==11u;
        float hem=era==0u?.704:era==1u?.644:robes?.46:style<=4u?.585:.674;
        if(era==3u && !work)hem-=.064;
        hem+=.056*(float)cut-.011*(float)finish;
        hem-=female?.132:formal?.075:0;
        if(work)hem=max(.678,hem);
        if(era==4u)hem=female?.517+.047*(float)cut:.735+.033*(float)cut;
        bool skirt=era==5u && female && cut==2u && !work;
        bool jacket=era==5u && !work && (cut==0u || cut==3u);
        if(era==5u)hem=skirt?.581+.012*finish:cut==0u?.801:.856;
        if(uniformCut==1u || uniformCut==2u || uniformCut==3u)
            hem=uniformCut==1u?.671:uniformCut==2u?.709:.805;
        if((era==5u && !skirt && !jacket && uniformCut==0u)
            || uniformCut==4u || uniformCut==5u)v.part.w=-1;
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
        if(style==8u && era<4u && !work)hem-=.085;
        if(era==1u)cutaway+=.029*(1-abs(s))-.023;
        if(uniformCut!=0u)cutaway=0;
        if(era==5u && uniformCut==0u)cutaway=skirt?.006*abs(s):.008*c*c;
        hem=clamp(hem+cutaway,.381,.946);
        float upper=era==5u?.989:era==4u?1.003:1.035;
        float level=lerp(upper,hem,t);
        float low=saturate((.932-level)*2.15);
        float hip=smoothstep(0,.116,upper-level);
        float seam=smoothstep(0,.08,upper-level);
        float fold=sin((cut==2u?24:16)*s+11*c+finish*.7)*(.002+(era==3u?.009:.005)*low)*seam;
        float seat=smoothstep(0,.087,t);
        float w=lerp(.106,(female?.146:.154)+.037*hip+low*(.053+.006*finish),seat)+fold;
        float d=lerp(.072,.127+.038*hip+low*.065,seat)+fold;
        w+=low*(cut==0u?.025:cut==3u?.011:0);
        float advance=-.005+low*.112;
        // Straight modern jackets sit against the hip. The wider, flared
        // historical block would leave a short coat standing away like a tutu.
        if(jacket && uniformCut==0u && !seated)
        {
            w=lerp(.114,(female?.182:.188)+.004*finish,seat)+fold*.34;
            d=lerp(.076,.134+.008*hip,seat)+fold*.38;
            advance=.003*hip;
        }
        float sx=s*(1+.27*(1-s*s)),cz=c*(1+.27*(1-c*c));
        float broad=cz+cz*(1-abs(cz))*low*.72;
        // Preserve the six source fits by measuring their offsets from
        // the original pattern. The tie and upper edge never slide down.
        float3 pattern=float3(.026+sx*lerp(.155,.234,t),1.022-.543*t,
            lerp(-.006,.095,t)+cz*lerp(.117,.172,t));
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
        p=float3(.026+sx*w,level,advance+broad*d)+(p-pattern);
        if(level<.893)
        {
            float side=smoothstep(-.91,.91,s);
            float swing=1-smoothstep(.685,.905,level);
            float h=s<0?0:9;
            v.part.x=h;
            // The lower front and rear panels span both thighs. Keep
            // the centre grain continuous when the leading foot changes.
            if(level<.71)
            {
                v.part.x=0;
                v.fabric.w=2304+floor(255*side+.5);
            }
            else v.fabric.w=5120+floor((1-swing)*255+.5);
        }
        else
        {
            v.part.x=20;
            v.fabric.w=4864+floor(saturate((level-.913)/.122)*255);
        }
        v.fabric.xyz=float3(s,t,c);
        v.normal=normalize(float3(s,.17+low*.08,c));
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
        // Pleated trousers are broader at the knee, tapered towards the
        // boot. Vary the cloth, never the skeleton or sole.
        float knee=1-smoothstep(.045,.318,abs(y-.52));
        float side=sign(p.x-.026);
        p.x+=side*knee*(era<4u?.009:.001);
        p.xz=float2(.026,0)+(p.xz-float2(.026,0))*fit;
        p.z+=.002*knee;
        if(era<4u && !onDuty)
        {
            // Fold the covered upper trouser leg inward. Leave the
            // uncovered calf, animated knee joint and boot untouched.
            float tuck=smoothstep(.435,.611,y)*(1-smoothstep(.743,.902,y));
            p.z-=tuck*.032;
            p.x-=side*tuck*.018;
        }
        float collar=smoothstep(1.389,1.418,y);
        float height=era==0u?-.018:era==1u?-.009:
            cut==3u?.018:cut==1u?-.012:era==4u?.011:0;
        if(style==8u && era<4u && !outer)height=.014;
        float notch=1-smoothstep(.008,.047,abs(v.fabric.x));
        float overlap=notch*smoothstep(.009,.042,v.fabric.z);
        float turnUp=collar*(1-smoothstep(1.419,1.428,y));
        p.xz+=float2(v.fabric.x,v.fabric.z)*turnUp*(era<2u?.054:era==4u?.291:.176);
        p.y+=collar*(height-(cut==3u?.008:.029)*overlap);
        float placket=smoothstep(.03,.087,p.z)*(1-smoothstep(.071,.16,abs(p.x-.026)));
        if(cut==3u || uniformCut==6u)
            p.z+=.008*placket*smoothstep(1.13,1.27,y)*(1-smoothstep(1.35,1.422,y));
    }
    else if(kind==25)
    {
        float cuff=onDuty?.829:cuffLevel(ticket,style);
        float roll=1-smoothstep(.004,.047,abs(y-(cuff+.022)));
        float volume=era>=4u?.004:era<=1u?.006:style==1u?.019:style==0u||style==3u?.014:.008;
        if(style==8u && era<4u)volume=.02;
        if(era==3u && uniformCut==0u && !outer)volume+=.009;
        volume+=(float)cut*.0017;
        if(cut==0u || cut==1u)volume+=era<4u?(woman?.016:.011):0;
        float sleeve=smoothstep(cuff-.020,cuff+.023,y);
        float drape=(sleeve*volume+roll*.009)*(1-smoothstep(1.19,1.314,y));
        if(onDuty)
        {
            float under=smoothstep(.822,.956,y);
            float x=.026+sign(p.x-.026)*(.171+(1.38-y)*.12);
            p.x=lerp(p.x,x+(p.x-x)*.702,under);
            p.z=lerp(p.z,-.01+(p.z+.01)*.66,under);
        }
        else
        {
            p.xz+=v.fabric.xz*drape;
            if(era<4u && cut==0u && !outer)
                p.y-=.054*sleeve*(1-smoothstep(.88,1.15,y))*saturate(-v.fabric.z);
        }
        // Preserve a common position domain across the raglan seam.
        v.fabric.xyz=float3(v.vertex.x-.026,y,v.vertex.z);
    }
    else if(kind==29 || kind==38)
    {
        float t=smoothstep(1.56,1.68,y);
        if(covered)
        {
            p.xz-=v.fabric.xz*t*.007;
            p.y-=.017*t;
        }
        else
        {
            bool cropped=(!woman && (era>=4u || cut==4u)) || cut==2u;
            float side=finish==1u?.008:finish==3u?-.011:0;
            float crown=t*(1-t)*4;
            float rise=cut==1u?.011:cut==3u?.014:cut==0u?.006:0;
            p.x+=t*t*side+crown*v.fabric.x*(cropped?-.001:cut==1u?.010:.003);
            p.z+=.005*t*t*(float(finish)-1.5)+crown*v.fabric.z*(cropped?-.002:.002);
            p.y+=t*(cropped?-.005:rise)+crown*(v.fabric.x*side-.004);
            // The part, brushed crown and nape each follow a different
            // section of the skull. Keep the actual root and temples fixed.
            float brow=smoothstep(.12,.92,v.fabric.z);
            float ridge=smoothstep(1.595,1.661,y);
            float ridgeX=v.fabric.x*(finish==1u || finish==3u?-1:1);
            float lift=sin(3.14159*saturate((y-1.561)*7.86));
            if(era>=4u && !woman)
            {
                if(cut==0u) // combed over, with lift to the side of the part
                {
                    p.y+=ridge*.010+brow*lift*(.018-.009*ridgeX);
                    p.x-=ridge*(finish==1u || finish==3u?-.012:.012);
                    p.z+=.010*lift*brow-.012*ridge;
                }
                else if(cut==1u) // swept fringe
                {
                    p.y+=.010*ridge+.013*lift*brow*(1-ridgeX);
                    p.x+=.016*lift*brow;
                    p.z+=.017*lift*brow;
                }
                else if(cut==2u) // a low brush cut; flatten the top profile
                {
                    p.y-=.29*max(0,p.y-1.649);
                    p.x+=.006*lift*v.fabric.x;
                }
                else if(cut==3u) // lifted and combed towards the back
                {
                    p.z-=ridge*.012;
                    p.y+=.012*ridge+.022*lift*brow;
                    p.x+=lift*.007*v.fabric.x;
                }
                else p.z-=ridge*.006;
            }
            else if(woman && (cut==0u || cut==4u))
            {
                float wave=.5+.5*cos(13*v.fabric.x+4*v.fabric.z+finish);
                float volume=(.008+.007*wave)*(1-brow)*lift;
                p.x+=volume*v.fabric.x;
                p.z+=volume*v.fabric.z;
                p.y+=.006*ridge;
            }
            // Cut the fringe separately from the hairline, without
            // uncovering a hole at the crown. Sweep locks away from brows.
            if(kind==38)
            {
                if((cropped && cut!=1u && cut!=3u) || cut==0u && finish==3u)v.part.w=-1;
                float tip=saturate((1.633-y)*20)*max(0,v.fabric.z);
                p.x+=tip*side;
                if(era>=4u && !woman)
                {
                    p.z+=.008*tip*brow;
                    p.x+=.013*tip*brow;
                    if(cut==1u)p.y-=.010*tip*brow;
                }
                p.y-=tip*(cut==1u?.012:cut==3u?.006:0);
            }
        }
    }
    else if(kind==32)
    {
        // Curl the brim independently of the head socket. Cloth wraps
        // remain close fitting, field straw shades the worker's face.
        float brim=1-smoothstep(1.616,1.64,y);
        float tipLift=smoothstep(1.649,1.712,y);
        float brimShift=style<=6u || style==17u?.018:.006;
        p.xz+=brim*v.fabric.xz*(brimShift*((float)finish-1));
        p.y+=brim*(cut==0u?.016*v.fabric.x:cut==1u?-.018*v.fabric.z:
            cut==3u?.011*abs(v.fabric.x):0)+tipLift*(.008*float(cut)-.013);
    }
    else if(kind==30 || kind==33)
    {
        bool gathered=cut==1u || cut==2u || cut==3u || (woman && finish==3u && cut==0u) ||
            (woman && era==0u && finish==1u);
        if(covered || gathered || (!woman && (era>=4u || finish==3u)))v.part.w=-1;
        float tip=saturate((1.594-y)*6);
        p.x+=tip*(.014*(float)finish-.021);
        p.y+=tip*(finish==2u?.037:finish==0u?-.022:0);
        p.z-=tip*.016;
    }
    else if(kind==35)
    {
        bool braided=woman?(cut==1u || cut==3u || era==0u && finish==1u):
            (cut==3u && era<4u && (style==21u || style==7u || style==17u));
        if(covered || !braided)v.part.w=-1;
        float t=1-y;
        // Follow the cheek curves outside of the ears. Ends hang nearly
        // vertically, stopping clear of the collar on moving shoulders.
        p.x+=(cut==1u?.003:.007)*t*v.fabric.x;
        p.z+=t*(cut==1u?-.049:-.003);
        p.y+=t*(.038+.009*finish);
    }
    else if(kind==36 || kind==37)
    {
        bool knot=cut==2u || (finish==3u && cut==0u && woman);
        if(covered || !knot || (!woman && (era>=4u || style>9u)) ||
            (kind==37 && (!woman || era==0u)))v.part.w=-1;
        p.z-=.016*(float)finish;
        p.x+=.006*(float(finish)-1.5);
        p.y-=.009*(float)finish;
    }
    else if(kind==28)
    {
        // Independent jaw and cheek variation keeps the sculpted UV landmarks.
        float jaw=1-smoothstep(1.445,1.537,y);
        float bridge=smoothstep(.093,.11,v.fabric.z)*smoothstep(1.498,1.519,y)*(1-smoothstep(1.524,1.566,y));
        float cheek=smoothstep(1.47,1.519,y)*(1-smoothstep(1.535,1.582,y));
        float smile=smoothstep(.052,.081,v.fabric.z);
        p.x=.026+(p.x-.026)*(1+jaw*(.045*(float(cut)-2))+
            cheek*(.021*(float(finish)-1.5)));
        p.z+=bridge*(.004*(float(finish)-1.5))+smile*jaw*(.002*(float(cut)-2));
        p.y+=jaw*(.003*(float(cut)-2));
    }
    v.vertex.xyz=p;
}

// Analytic pigment strokes on the sculpted surface. All distances are in
// bind-space metres, filtered at the projected width of the stroke. No
// protruding eyeballs, intersecting brows, discontinuous lip or eye holes.
float hanPaint(float distance,float blur)
{
    return 1-smoothstep(-blur,blur,distance);
}
half3 hanPortrait(float3 p,half3 skin,float4 look,uint profile)
{
    bool female=(profile&32u)!=0u;
    uint sampleIndex=hanSample(hanTicket(look.z));
    bool duty=(profile&64u)!=0u;
    uint build=(profile>>7)&3u;
    if(duty)sampleIndex=(sampleIndex+build*7u+(profile&31u)*3u+(uint)look.x*5u)%20u;
    float seed=(float)(sampleIndex&3u)-1.5;
    float group=(float)(sampleIndex>>2)-2.0;
    float expression=(float)((sampleIndex*7u)%5u)-2.0;
    float ax=abs(p.x),y=p.y;
    float blur=clamp(.54*max(fwidth(p.x),fwidth(y)),.00045,.015);
    float front=smoothstep(.043,.073,p.z);
    half3 ink=half3(.145,.095,.083);
    half3 colour=skin*half3(1.084,1.062,1.052);
    // Slightly compressed lids, a pronounced brow plane and a wider jaw
    // survive the three-quarter view. Identity comes from the existing
    // renderer look, so a formation still shares its cached body meshes.
    if(duty)
    {
        float visor=1-smoothstep(1.537,1.593,y);
        float cheek=saturate(1-abs(y-1.531)*29)*saturate((ax-.019)*24);
        colour=lerp(colour,half3(.94,.68,.47),.091+.027*seed);
        colour*=.87+.185*visor+.083*cheek;
        ink=lerp(ink,half3(.285,.176,.102),.125*(group+2));
    }
    float dx=ax-(.032+.00121*seed+.00035*group);
    float eyeWidth=(female?.0171:.0157)+seed*.00046+group*.00045;
    if(duty)eyeWidth+=.0025;
    float t=dx/eyeWidth;
    float arc=max(0,1-t*t);
    float centre=1.551+dx*(.066+.039*seed+.025*group)+.00085*seed;
    if(duty)centre+=.0019*clamp(t,-1.,1.);
    float eyeY=y-centre;
    float upper=((female?.0073:.0059)+expression*.00049)*arc;
    float lower=(female?-.0051:-.0042)*arc;
    if(duty){upper*=.83;lower-=arc*.0009;}
    float outside=abs(dx)-eyeWidth;
    float eye=hanPaint(max(outside,max(eyeY-upper,lower-eyeY)),blur);
    float lid=hanPaint(max(outside-.0015,abs(eyeY-upper)-(duty?.0024:.00142)),blur);
    float socket=1-smoothstep(.52,1.6,length(float2(dx/.020,eyeY/.013)));
    colour*=1-(duty?.192:.052)*socket;
    float flush=1-smoothstep(.004,.023,length(float2((ax-.046)*.84,(y-1.527)*1.48)));
    colour=lerp(colour,colour*half3(1.10,.875,.895),flush*(female?.38:.22));
    float r=length(float2(dx+.0018,eyeY-.0009));
    half3 iris=lerp(half3(.21,.132,.085),half3(.39,.243,.147),1-smoothstep(-.004,0,eyeY));
    iris=lerp(iris,ink*.52,hanPaint(r-.0038,blur));
    half3 white=lerp(half3(.925,.86,.782),iris,hanPaint(r-.0064,blur));
    colour=lerp(colour,white,eye);
    float glint=hanPaint(length(float2(dx+.0034,eyeY-.002))-.00145,blur);
    colour=lerp(colour,half3(1,.976,.90),eye*glint);
    colour=lerp(colour,ink,lid*.96);
    float brow=1.571+(.0046+.00082*group)*(1-pow(min(1.0,abs((dx-.002)*49)),2))+.001*seed+
        clamp(t,-1.0,1.0)*.00164*expression;
    float browWidth=((female?.00215:.00287)-group*.00028)*saturate(1-.47*t);
    if(duty)
    {
        brow-=.0052-(.0038+.00062*group)*clamp(t,-1.,1.);
        browWidth+=.00112;
    }
    float hair=hanPaint(max(abs(dx)-(duty?.024:.0195),abs(y-brow+.004*max(0,t-.57))-browWidth),blur);
    colour=lerp(colour,ink,hair*(duty?.966:.79));
    float nose=length(float2((ax-.007)*.63,y-1.512));
    colour=lerp(colour,ink,hanPaint(nose-.0018,blur)*.64);
    float lipWidth=.0222+seed*.00126+group*.00064;
    float lipT=ax/lipWidth;
    float lipShape=saturate(1-lipT*lipT);
    float lipY=1.487+(.0026+.00156*expression)*min(1.0,lipT*lipT)-.0006*seed;
    if(duty)lipY-=.0045*min(1.,lipT*lipT)+.001*seed;
    float lip=hanPaint(max(ax-lipWidth,abs(y-lipY)-lipShape*(female?.0053:.0038)),blur);
    colour=lerp(colour,skin*half3(1.015,.642,.71),lip*(female?.9:.68));
    float smile=hanPaint(max(ax-lipWidth,abs(y-lipY)-.00104),blur);
    colour=lerp(colour,half3(.328,.153,.125),smile*.85);
    float beard=fmod(look.y,10);
    if(duty && !female)
    {
        uint cut=(sampleIndex+build*3u)%6u;
        float chin=1.458+.063*smoothstep(.014,.075,ax);
        float jaw=hanPaint(y-chin,blur+.004);
        float salt=1-smoothstep(.0025,.009,blur);
        float grain=sin(624*p.x+152*y)*cos(372*y-132*p.x);
        float shade=cut==1u?.63:cut==3u?.42:cut==4u?.25:.089;
        colour=lerp(colour,ink,jaw*shade*(1+.109*salt*grain));
        if(cut==1u||cut==2u||beard>.5)
        {
            float curl=y-1.500+.32*max(0.,ax-.006);
            float upperLip=max(abs(ax-.016)-.014,abs(curl)-.0041+.00074*seed);
            float tuft=max(ax-.011-(1.469-y)*.29,y-1.47+.21*ax);
            float beardLine=cut==2u?min(tuft,upperLip):upperLip;
            colour=lerp(colour,ink,hanPaint(beardLine,blur+.0008)*.87);
        }
    }
    else if(!female && beard>.5)
    {
        float jawline=1.463+.052*smoothstep(.023,.078,ax);
        float edge=beard<1.5?max(ax-.014-(y-1.448)*.32,y-1.466+ax*.29):y-jawline;
        float moustache=max(abs(ax-.011)-.011,abs(y-1.498+.20*ax)-.0022);
        float mask=hanPaint(min(edge,moustache),blur+.001);
        colour=lerp(colour,ink,mask*(beard>1.5?.69:.86));
    }
    return lerp(skin*1.036,colour,front);
}

// Baked into the same surface as the moving chest, forearms and coat
// panels. No rigid rectangle is attached to a bending spine.
half3 hanUniform(uint garment,float kind,float3 p,half3 baseColour,uint era)
{
    bool lap=kind==34;
    float x=lap?p.x*.189:p.x,ax=abs(x);
    float h=lap?1.016-p.y*.336:p.y;
    bool sleeve=kind==25;
    bool front=p.z>.012;
    // Keep the surface colour defined on both sides of every seam. FXC
    // cannot prove that the nested early exits cover the whole apron.
    half3 finish=baseColour;
    if(garment==1u || garment==3u)
    {
        bool work=garment==3u;
        half3 cloth=work?(era>=4u?half3(.182,.281,.378):half3(.386,.245,.163)):
            half3(.91,.844,.714);
        half3 tie=work?(era>=4u?half3(.942,.573,.126):half3(.226,.144,.107)):half3(.154,.401,.396);
        if(!sleeve && (lap || h>=.965))
        {
            if(abs(h-.996)<.022)finish=tie;
            else if(!front || h>1.295)
            {
                float centre=h>1.295?.052:.042+max(0,1.34-h)*.23;
                if(h>1 && abs(ax-centre)<.012)finish=cloth;
            }
            else
            {
                float edge=h>1.016?.127-(h-1.016)*.183:.17;
                if(ax<=edge)
                {
                    if(ax>edge-.006 || abs(h-1.291)<.007)finish=tie;
                    else if(h>1.107 && h<1.174 && ax<.062 && work)
                        finish=h>1.162?tie:cloth*.86;
                    else if(h>.813 && h<.962 && ax<.113)
                        finish=h>.953 || ax<.004?tie:cloth*.929;
                    else finish=lap && p.y>.948?tie:cloth;
                }
            }
        }
    }
    else if(garment==2u && (lap || sleeve || h>=.986))
    {
        half3 teal=half3(.175,.469,.46);
        half3 linen=half3(.907,.923,.894);
        float placket=ax-.062+.46*(1.401-h);
        if(sleeve)finish=linen;
        else if(lap)finish=p.y>.913?teal:linen;
        else if(front && placket<.013)finish=placket<0?teal:linen*.87;
        else if(front && (abs(x-.079)<.01 && abs(h-1.208)<.041 ||
            abs(x-.079)<.038 && abs(h-1.208)<.01))finish=teal;
        else if(front && ax<.006 && h<1.237)finish=frac(h*17)<.16?teal:linen*.8;
        else finish=linen;
    }
    else if(garment==4u || garment==5u)
    {
        half3 team=garment==4u?half3(.131,.369,.631):half3(.764,.226,.178);
        if(!sleeve && h<.962)finish=half3(.124,.16,.21);
        else if(abs(h-1.394)<.026 || abs(h-1.083)<.009 || abs(h-1.115)<.008 ||
            (!sleeve && h>1.132 && h<1.274 && abs(x+.026)<.013))finish=half3(.96,.93,.83);
        else finish=team;
    }
    else if(garment==6u)
    {
        half3 black=half3(.131,.153,.184);
        if(!sleeve && front && h>1.163 && ax<.393*(h-1.16))
        {
            bool knot=abs(h-1.34)<.011+ax*.228 && ax<.036;
            finish=knot?black:half3(.963,.941,.883);
        }
        else finish=!sleeve && front && ax<.009 && frac(h*14)<.18 && h>.993?
            half3(.673,.538,.329):black;
    }
    return finish;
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
        // The crown is forged in gores. Their broad two-tone planes remain
        // legible from above after the narrow edge highlights fade away.
        float seam=abs(frac(atan2(p.x,p.z+.009)*1.27324+.5)-.5);
        float band=1-smoothstep(.036,.073,seam);
        float glint=1-smoothstep(.021,.048,abs(seam-.088));
        c*=1+broad*(.07-.149*seam-.24*band+.146*glint);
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

half3 hanResidentColour(float4 part,float3 p,float4 look,half3 rgb,half3 skin)
{
    float kind=part.w;
    if(kind<24)return rgb;
    if(kind>=40)return hanArmour(kind,part.z,p);
    uint profile=(uint)part.z,style=profile&31u;
    uint ticket=hanTicket(look.z),design=hanSample(ticket);
    uint cut=design>>2,finish=design&3u;
    uint era=(ticket>>5)&7u, job=(ticket>>8)&15u;
    bool modern=era==5u,industrial=era==4u;
    bool female=(profile&32u)!=0u;
    if(kind==28)return hanPortrait(p,skin,look,profile);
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
    if(kind==37)return p.x>.061?half3(.801,.347,.217):half3(.911,.72,.374);
    if(kind==29 || kind==30 || kind==35 || kind==36 || kind==38)
    {
        half3 hair=style==21u?half3(.53,.355,.20):style==20u||style==23u?half3(.345,.228,.161):
            style==26u?half3(.69,.65,.52):half3(.184,.139,.133);
        if((profile&64u)!=0u)
        {
            uint shade=(design+((profile>>7)&3u)*7u+style)%5u;
            hair=lerp(hair,shade==0u?half3(.265,.195,.14):shade==1u?half3(.368,.279,.18):
                shade==2u?half3(.133,.097,.076):half3(.182,.136,.12),.51);
            return hair*(.95+.113*cos(32*p.x+42*p.z+16*p.y));
        }
        if(kind==35 && p.y<.175 && p.y>.087)return half3(.854,.558,.209);
        if(kind==36 && p.y<.185)return half3(.396,.176,.151);
        if(era>=4u && cut==4u)hair=lerp(hair,half3(.346,.231,.193),.47);
        if(era>=4u && (style==20u || style==23u || style==24u))
        {
            half3 tone=finish==1u?half3(.445,.303,.211):finish==0u?
                half3(.25,.178,.154):finish==2u?half3(.578,.451,.300):half3(.156,.126,.123);
            hair=lerp(hair,tone,.74);
        }
        if(era>=4u && !female && cut==2u && kind==29)
            hair=lerp(hair,skin,.42*(1-smoothstep(1.536,1.613,p.y)));
        float strand=kind==35?sin(p.y*49+p.z*2.4):sin(p.x*43+p.y*34+p.z*17);
        return hair*(.89+.092*(float)finish+.057*strand)*(kind==38?1.102:1);
    }
    if(kind==33)return half3(.55,.236,.136);
    if(kind==32)
    {
        if(style==8u && era<4u)return p.y<1.654?half3(.346,.255,.194):half3(.612,.491,.376);
        float band=abs(p.y-1.648);
        return band<.008?rgb*.63:rgb*(.961+.037*sin((p.z+.31*p.x)*71));
    }
    if((profile&64u)!=0u)return rgb;
    float y=p.y,x=p.x,ax=abs(x);
    uint outfit=((uint)look.y/10u)%10u,uniformCut=(uint)look.y/100u;
    if(outfit!=0u)
    {
        float height=kind==27?.06:kind==25 || kind==34?1.071:y;
        rgb=modernGarment((float)outfit,height);
    }
    if(kind==27)
    {
        if(y<.021)return modern && finish==3u?half3(.77,.74,.68):half3(.158,.124,.112);
        if(modern && p.z>.06 && abs(p.x)<.35 && frac(y*140)<.24)return half3(.76,.74,.72);
        if(style!=8u && (era<=1u || style==13u || style==19u) && era<4u && p.z>.045)
        {
            // Leather cross straps and a woven toe piece on light sandals.
            float crossed=abs(p.z-.112)-.042*abs(p.x);
            if(abs(crossed)<.011 || (p.z>.144 && finish==2u))return half3(.422,.263,.155);
            return skin*.86;
        }
        return era>=4u?rgb:lerp(half3(.258,.196,.15),half3(.408,.314,.219),(float)finish/4);
    }
    bool wrap=style<=4u || style==7u || style==8u || style==9u || style==26u;
    bool woven=style>=13u && style<=19u;
    bool robe=style==10u || style==11u || style==12u || style==14u || style==25u;
    bool field=job==1u || job==2u || job==3u || job==4u || job==5u || job==7u || job==14u;
    half3 edge=finish==0u?half3(.624,.261,.182):finish==1u?half3(.168,.343,.366):
        finish==2u?half3(.717,.501,.221):half3(.26,.29,.42);
    half3 piping=era==0u?half3(.712,.556,.384):era==1u?half3(.82,.688,.46):
        era==2u?half3(.835,.755,.622):era==3u?half3(.804,.629,.373):half3(.845,.849,.821);
    if(modern || industrial)
    {
        edge=lerp(rgb*.54,edge,.32);
        if(modern && !field && uniformCut==0u && (cut==0u || cut==3u) &&
            (kind==25 || kind==34 || y>.96))
        {
            half3 suiting=finish==0u?half3(.19,.231,.281):finish==1u?half3(.318,.315,.30):
                finish==2u?half3(.461,.383,.32):half3(.134,.197,.272);
            rgb=lerp(suiting,rgb,female?.39:.19);
        }
        if(industrial)rgb=lerp(rgb,half3(.349,.322,.268),.31);
    }
    else
    {
        // Dye the cloth separately from the trim. Each warp has a
        // light/dark companion, preserving the local fibre and trade tint.
        uint vat=(cut*3u+finish*5u+style*3u+era*4u)%9u;
        half3 thread=vat==0u?half3(.73,.30,.202):vat==1u?half3(.297,.499,.54):
            vat==2u?half3(.902,.754,.561):vat==3u?half3(.514,.285,.417):
            vat==4u?half3(.203,.31,.48):vat==5u?half3(.686,.528,.253):
            vat==6u?half3(.476,.572,.372):vat==7u?half3(.886,.866,.754):half3(.248,.159,.112);
        float dyeLoad=era==0u?.20:field?.27:job==8u||job==9u?.59:.442;
        if(kind==34)dyeLoad*=.75;
        rgb=lerp(rgb,thread,dyeLoad)*(.975+.021*(float)cut);
        if(cut==4u || cut==1u)edge=lerp(edge,thread,.33);
        if(woven)piping=lerp(piping,half3(.927,.754,.34),.5);
    }
    if(kind==25 && y<cuffLevel(ticket,style))return skin*1.036;
    if(uniformCut!=0u)return hanUniform(uniformCut,kind,p,rgb,era);
    if(style==8u && era<4u)
    {
        half3 felt=lerp(rgb,half3(.422,.292,.221),.54);
        half3 fleece=lerp(half3(.905,.813,.67),felt,.19*(float)finish);
        if(kind==25)return y<cuffLevel(ticket,style)+.078?fleece:felt;
        if(kind==34)return y>.861?fleece:y<.16?edge:
            p.z>.12 && abs(x-.258)<.073?edge:felt;
        if(y<.677)return y>.57?fleece*.79:felt*.62;
        if(y<.983)return felt*.86;
        if(y<1.07)return ax<.032 && p.z>.056?piping:edge;
        float band=abs(x-clamp((1.22-y)*.759,-.085,.082));
        if(cut==1u)band=abs(ax-.071);
        if(cut==2u)band=abs(x+.041);
        if(cut==3u)band=abs(ax-max(0,(y-1.245)*.63));
        if(cut==4u)band=abs(x+.572*(1.298-y));
        if(y>1.373-.009*float(cut) || (p.z>.02 && band<.024+.003*float(finish)))return fleece;
        if(cut==2u && p.z>.068 && band<.089 && abs(frac(y*12)-.5)<.08)return piping;
        if(p.z>.066 && band<.046)return edge;
        return felt;
    }
    if(era==0u)
    {
        // Hide wraps stitched on one shoulder. Keep the back covered,
        // vary the lacing and shoulder according to the resident's cut.
        half3 hide=lerp(rgb,finish<2u?half3(.517,.35,.211):half3(.69,.548,.354),.69);
        half3 leather=hide*.655;
        if(kind==34)
        {
            float grain=.967+.044*sin(p.x*22+p.z*13+p.y*6);
            float angle=abs(p.x-.226+p.y*.317);
            if(p.y<.132)return leather;
            if(p.y>.91)return finish==0u?leather:hide*1.149;
            if(cut==1u && p.y>.68)return p.y>.786?leather:hide*1.15;
            if(cut==2u && abs(p.x)<.35 && p.z>.4)return abs(p.x)>.28?leather:hide*.76;
            if(cut==3u && p.z>.34 && abs(abs(x)-.58)<.06)return piping;
            if(cut==4u && p.y>.23)return hide*(.947+.063*cos(21*x-3*p.y));
            if(p.z>.45 && angle<.093)return frac(11*p.y)<.29?piping:leather;
            return hide*grain;
        }
        if(kind==25)return y<cuffLevel(ticket,style)+.029?leather:cut==3u?hide*.83:hide;
        if(y<.479)return skin*.946;
        if(y<.904)return leather;
        if(y<1.036+.006*(float)cut)
        {
            if(cut==4u && p.z>.048 && ax<.046)return piping;
            return y<1.023?leather:hide*1.18;
        }
        float diagonal=y-1.199+(finish<2u?x:-x)*.76;
        if(cut==1u)
        {
            // V notch, rawhide ties below the throat.
            float neck=1.241+ax*1.58;
            if(p.z>.02 && y>neck-.019)return y>neck?skin:leather;
            if(ax<.031 && p.z>.052 && y>1.132)return frac(y*26)<.24?piping:leather;
            return hide;
        }
        if(cut==2u)diagonal=abs(1.203-y)-.73*ax;
        if(cut==3u)
        {
            float shoulder=1.291+.018*cos(x*24);
            if(y>shoulder)return y<shoulder+.018?piping:hide*.812;
            return hide;
        }
        if(cut==4u)
        {
            if(p.z>.031 && ax<.046 && y>1.205)return y>1.33?skin:leather;
            return y>1.32?leather:hide*(.954+.035*cos(x*86+y*6));
        }
        if(abs(diagonal)<.026)
            return abs(diagonal)<.021 && frac(abs(x)*36)<.266?piping:leather;
        if(y>1.348 && ax<.107 && abs(p.z)>.027)return skin;
        return diagonal>0?hide*1.12:hide;
    }
    if(kind==34)
    {
        float t=p.y;
        float stripe=.5+.5*cos(24*x+4*p.z+finish*.8);
        float seam=abs(x-(cut==0u?-.23:cut==1u?.34:0));
        if(modern && uniformCut==0u && (cut==0u || cut==3u))
        {
            // Centre vent, topstitched lower edge and two pocket flaps.
            float opening=abs(x-.016);
            if(p.z>.41 && abs(ax-.382)<.179 && t>.21 && t<.38)
                return t>.334?rgb*.69:rgb*1.105;
            if(p.z>0 && opening<.021+.09*smoothstep(.68,1,t))return rgb*.66;
            if(t>.964)return rgb*.76;
            return rgb*(.995+.018*stripe);
        }
        half3 skirt=lerp(rgb,edge,female?.24:.09);
        skirt*=.939+.081*stripe;
        if(era<4u && t>.12 && t<.94)
        {
            if(cut==1u && ax<.315 && p.z>.35)skirt=lerp(skirt,piping,.4);
            if(cut==2u && t>.785)skirt=t>.839 && t<.868?piping:lerp(edge,skirt,.33);
            if(cut==3u && x>.13 && x<.36 && p.z>.4)skirt=lerp(edge,piping,x>.304?.75:.13);
            if(cut==4u && t>.188 && ax>.722)skirt*=.816;
            if(woven && t>.67 && t<.79)
                skirt=abs(frac(x*5)-.5)*.126<abs(t-.727)?piping:edge;
        }
        if(t<.115)
        {
            if(ax<.15 && p.z>.75)return lerp(piping,edge,.22);
            return t>.094?piping:edge*.74;
        }
        if(era==3u && t>.865 && t<.933 && !field)
        {
            float zig=abs(frac((x+1)*8)-.5);
            return abs(t-.899)<.012+zig*.028?piping:edge;
        }
        if(t>.94 && !modern)return t>.978?piping*.89:edge;
        if(p.z>0 && seam<.041 && cut!=2u)return edge*.85;
        if(part.y==6 && (era>=4u && (cut!=2u || !female)))return rgb*.98;
        if(part.y==6 && cut==2u)return lerp(skirt,edge,.20)*(.9+.10*stripe);
        return skirt;
    }
    if(kind==25)
    {
        float cuff=cuffLevel(ticket,style);
        if(y<cuff+.048)return y<cuff+.007 || y>cuff+.041?piping:edge;
        if(era==3u && y<cuff+.081 && !field)return y<cuff+.067?edge:piping;
        if(cut==1u && y<cuff+.124)return rgb*.716;
        if(!modern && cut==2u && abs(y-1.172)<.018)return edge;
        if(cut==4u && y<1.111)return lerp(rgb,edge,.51);
        return rgb;
    }
    float waist=modern?.96:industrial?.982:1.012+.008*(float)cut;
    float width=modern?.019:industrial?.027:style==1u?.062:.031+.004*(float)finish;
    float belt=abs(y-waist);
    float blur=clamp(.46*max(fwidth(y),fwidth(x)),.00075,.018);
    if(modern && uniformCut==0u && !field && (cut==0u || cut==3u) && y>.936 && y<1.034)
        return ax<.005 && p.z>.066?rgb*.65:rgb;
    if(belt<width)
    {
        if(p.z>.075 && ax<.026 && belt<width*.71)return lerp(piping,edge,.27);
        return belt>width-.005?piping*.88:modern||industrial?half3(.245,.183,.147):edge*.79;
    }
    if(y<waist)
    {
        if(modern||industrial)return rgb;
        // Legs only carry trousers and boots. There is a single hem on the
        // separately skinned coat, including during lunges and high steps.
        if(y<.31 && !woven)return y>.288?edge:half3(.294,.214,.187);
        if(y<.917)return lerp(rgb,half3(.196,.19,.213),.67);
        return rgb*(.926+.045*cos(x*76+y*4));
    }
    float drop=1.409-y;
    float seam=0,inside=0;
    if(era==1u)
    {
        float neck=abs(length(float2(x,drop*.827))-.088);
        if(neck<.021)return neck<.008?piping:edge;
        if(drop>.075 && drop<.192 && ax<.02 && p.z>.045)
            return frac(y*30)<.188?piping:edge;
        if(cut==2u && ax>.084 && ax<.108 && p.z>.033)return edge;
        return rgb;
    }
    if(modern||industrial)
    {
        if(p.z>.042 && modern && cut==1u)
        {
            // Crewneck, a contrast yoke and the pouch of a hooded top.
            float radius=length(float2(x,drop*1.29));
            if(radius<.076)return radius>.062?edge:piping;
            if(finish==1u && abs(ax-.037)<.004 && drop<.174)return piping;
            if(finish==2u && drop>.103 && drop<.147)return edge;
            if(finish==3u && drop>.224 && drop<.333 && ax<.091+(drop-.224)*.18)
                return drop<.234?edge:rgb*.894;
            return rgb;
        }
        if(p.z>.042 && cut==4u)
        {
            if(ax<.049)return ax<.039?piping:edge;
            if(y>1.22 && y<1.29 && ax>.061 && ax<.114)return y>1.28?edge:rgb*.842;
        }
        float lapel=ax-(.096-.56*drop);
        inside=hanPaint(lapel,blur);
        seam=abs(lapel);
        if(p.z>.049)
        {
            if(cut==0u || cut==3u || industrial)
            {
                if(drop>-.013 && inside>.5)
                {
                    if(!female && ax<.012 && drop<.185)return edge;
                    return piping;
                }
                if(seam<.013 && drop<.185)return edge;
            }
            if(cut==2u && abs(ax-.075)<.041 && y>1.19 && y<1.259)
                return y>1.247?edge:rgb*.90;
            if(ax<.005 && cut!=1u)return frac(y*14)<.156?piping:edge;
        }
        if(modern && field && abs(y-1.14)<.016)return piping;
        return rgb;
    }
    if(p.z>0)
    {
        if(wrap)
        {
            // Upright frog closures, paired open fronts and crossed
            // collars belong to different patterns, not just colourways.
            if(cut==3u || cut==4u)
            {
                float opening=abs(x-(cut==3u?.03:0));
                if(cut==4u && ax<.048)return ax<.034?piping:edge;
                if(cut==3u)
                {
                    if(y>1.372)return y>1.393?piping:edge;
                    if(opening<.047 && abs(frac(y*13.25)-.5)<.078)return piping;
                    if(opening<.008)return edge;
                }
                if(cut==4u && ax>.063 && ax<.105 && abs(y-1.119)<.033)return rgb*.86;
                return rgb;
            }
            if(cut==1u)
            {
                float round=length(float2(x,drop*1.07));
                if(round<.085)return round<.061?lerp(piping,skin,.25):edge;
                float angle=x+.059-.34*drop;
                if(drop>.046 && abs(angle)<.018 && round>.076)return abs(angle)<.011?edge:piping;
                return rgb;
            }
            float fold=-.082+drop*(.538+.083*(float)cut);
            seam=min(abs(x-fold),fold<=0?abs(x+fold):1);
            inside=hanPaint(ax+fold,blur);
            if(inside>.5)return cut==2u?lerp(piping,edge,.41):piping;
        }
        else if(woven)
        {
            seam=abs(length(float2(x,.78*drop))-.112);
            if(seam<.045)return frac(seam*78)<.47?edge:piping;
        }
        else
        {
            if(cut==3u && y>1.122)
            {
                float sash=x-.122+.848*drop;
                if(abs(sash)<.041)return abs(sash)<.034?edge:piping;
            }
            if(cut==4u && (ax<.027 || robe && ax<.044))return ax<.019?piping:edge;
            float opening=.073-drop*(cut==2u?.86:.52);
            seam=abs(ax-max(0,opening));
            if(ax<opening)return piping;
            if(y<1.24 && cut!=1u && !robe)
                seam=abs(length(float2(x,1.24-y)));
            if(seam<.009 && frac(y*14)<.21)return piping;
        }
        if(seam<.024)return seam<.006 || seam>.019?piping:edge;
    }
    if(job==7u || job==13u)
    {
        if(y<1.272 && ax<.129 && p.z>.036)
            return job==7u?half3(.417,.277,.189):piping;
    }
    return rgb;
}
#endif
