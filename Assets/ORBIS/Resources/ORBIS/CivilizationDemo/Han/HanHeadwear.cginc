#ifndef ORBIS_HAN_HEADWEAR
#define ORBIS_HAN_HEADWEAR

// The usual regional form is sewn in ResidentPattern.Headwear. Re-block it
// for a profession or a later period using the very same indexed surface.
// Nothing here changes the packed visibility, age, identity or picking IDs.
uint hanHatCut(uint ticket,uint style,uint modern)
{
    uint era=(ticket>>5)&7u,job=(ticket>>8)&15u;
    uint cut=hanSample(ticket)>>2;
    if(era<4u)
    {
        bool court=style==0u || style==1u || style==4u || style==5u;
        bool formal=job==8u || job==9u || job==11u || (job==0u && cut==4u);
        return court && era>=2u && formal?7u:0u;
    }
    if(era==5u && (modern==8u || job==2u || job==3u || job==4u || job==14u))return 6u;
    bool cold=style==8u || style==3u || style==7u || style==21u || style==22u;
    if(cold && cut!=4u)return 5u;
    if(job==1u || job==10u)return 4u;
    bool wrapped=style==9u || style==10u || style==12u || style==14u;
    if(wrapped && cut==2u)return 0u;
    if(era==4u)return (hanWork(job) || cut<2u)?2u:1u;
    if(job==8u || job==9u || cut==4u)return 1u;
    return cut==0u?4u:3u;
}

// Radius, height above the brow, depth (mm), vertical slope of the normal.
// All three resolutions use the same stations. In particular 0 seats the
// lining, 3 and 5 bound the lip. Distant hats span 12 to 16 to clear the scalp.
static const float4 hanHatBlock[126]=
{
    // 1. Pinched felt with a snap brim
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(111,-3,126,-4),
    float4(154,-3,162,-3.7), float4(157,0,165,0), float4(155,4,163,3),
    float4(150,5,158,7), float4(114,6,125,2.3), float4(111,9,123,0.52),
    float4(112,12,124,0), float4(110,30,122,0.14), float4(109,34,121,0.54),
    float4(106,35,118,0.23), float4(100,80,113,0.17), float4(97,99,109,0.73),
    float4(88,104,99,2.7), float4(69,98,86,-4), float4(36,92,54,9),
    // 2. Peaked tweed with a gathered outer crown
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(103,-14,117,-3),
    float4(108,-10,120,-2.8), float4(109,-7,121,-0.1), float4(107,-4,119,2.6),
    float4(105,-2,117,2.3), float4(105,1,116,-0.1), float4(106,6,117,0.1),
    float4(105,10,117,-0.7), float4(112,13,124,-1.1), float4(119,22,131,-0.4),
    float4(121,32,132,0.16), float4(114,53,122,0.62), float4(97,69,105,1.12),
    float4(76,82,86,1.75), float4(40,90,51,3.7), float4(13,94,18,10),
    // 3. Six-panel cotton with a curved bill
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(101,-13,115,-3),
    float4(103,-12,117,-2.2), float4(105,-9,119,-0.07), float4(104,-5,118,1.4),
    float4(103,-4,116,2.1), float4(102,-2,115,0.08), float4(103,2,116,-0.08),
    float4(103,15,116,0), float4(104,29,116,0.05), float4(103,40,115,0.19),
    float4(100,54,111,0.39), float4(89,76,98,0.81), float4(68,93,78,1.5),
    float4(42,101,52,3.1), float4(12,105,13,2.2), float4(8,110,9,3.1),
    // 4. Soft sun hat with a turned-down brim
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(113,-5,126,-3),
    float4(158,-23,167,-2.3), float4(161,-21,170,0.16), float4(160,-16,169,1.7),
    float4(154,-14,163,2.4), float4(123,0,134,2.4), float4(115,6,126,1.1),
    float4(113,8,125,0.1), float4(111,23,123,0.14), float4(110,29,122,0.35),
    float4(108,31,120,0.21), float4(105,59,117,0.07), float4(102,79,112,0.29),
    float4(97,88,109,1.8), float4(80,92,95,4.1), float4(46,94,60,10),
    // 5. Rolled rib knit
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(104,-16,117,-1.6),
    float4(111,-12,124,-0.69), float4(114,-6,126,-0.15), float4(115,2,127,-0.08),
    float4(115,20,127,0.05), float4(114,28,126,0.32), float4(110,32,123,1.9),
    float4(106,33,119,1), float4(105,36,118,0), float4(106,45,118,0.12),
    float4(104,65,115,0.28), float4(96,88,106,0.52), float4(79,106,90,1),
    float4(56,119,66,1.8), float4(33,125,41,2.7), float4(13,127,20,6.2),
    // 6. Injection-moulded shell with a lower bead
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(109,-10,120,-2.3),
    float4(123,-7,136,-2.7), float4(126,-4,139,-0.1), float4(125,1,138,2.4),
    float4(121,2,134,2.5), float4(116,5,130,0.35), float4(116,12,130,0.1),
    float4(113,15,126,0.67), float4(112,19,125,0.03), float4(112,40,125,0.12),
    float4(106,60,118,0.45), float4(95,81,106,0.77), float4(75,99,86,1.5),
    float4(54,107,64,2.3), float4(32,111,40,4.5), float4(13,113,17,9),
    // 7. Stepped lacquer and gauze cap
    float4(75,-14,87,-3), float4(96,-15,110,-1.9), float4(102,-13,115,-2.3),
    float4(107,-9,120,-0.5), float4(108,-4,121,0.1), float4(106,0,119,0.43),
    float4(106,4,119,-0.1), float4(108,8,121,0.12), float4(109,26,122,0.12),
    float4(109,31,122,0.61), float4(106,34,119,0.36), float4(105,37,118,0.12),
    float4(105,57,116,0.34), float4(100,76,110,0.66), float4(89,91,100,1.3),
    float4(83,106,90,0.56), float4(75,121,77,1.1), float4(57,127,58,3.7)
};

void hanFittedHat(inout HanVertex v,uint ticket,uint profile,uint modern)
{
    uint style=profile&31u,cap=hanHatCut(ticket,style,modern);
    uint job=(ticket>>8)&15u,era=(ticket>>5)&7u;
    uint design=hanSample(ticket),cut=design>>2,finish=design&3u;
    float s=v.fabric.x,c=v.fabric.z,j=v.fabric.y;
    if(cap==0u)
    {
        // The crest folds towards the wearer's handed side. A winding or
        // setting is anchored at its own seat and follows that same tilt.
        if(j>=24)
        {
            bool royal=style==25u || style==26u;
            bool dress=era>=2u && (job==8u || job==9u || job==11u);
            bool pin=style==2u || style==7u || style==20u || style==21u || style==23u;
            if(era==0u || (!royal && (hanWork(job) || (!dress && (!pin || finish==0u)))))
            {
                v.part.w=-1;
                return;
            }
        }
        bool straw=style==0u || style==1u || style==4u || style==5u;
        bool plait=style==13u || style==15u || style==16u || style==18u;
        float crest=smoothstep(10,17,j);
        float variation=(float)finish-1.5;
        if(straw || plait)
        {
            float edge=smoothstep(1,3,j)*(1-smoothstep(6,11,j));
            v.vertex.xz+=v.fabric.xz*(edge*variation*(straw?.009:.005));
            v.vertex.y+=edge*(.003*variation*s+.002*(2.-cut)*c);
        }
        if(j<=17)
        {
            v.vertex.y+=crest*(.004*variation+.003*((float)era-1));
            v.vertex.x+=crest*variation*(straw?.001:.004);
        }
        return;
    }
    if(j>17)
    {
        // A new blocked hat replaces the old brooch and tucked cloth.
        v.part.w=-1;
        return;
    }
    float4 b=hanHatBlock[(cap-1u)*18u+(uint)j];
    float x=s*b.x,z=c*b.z-3,h=1600+b.y;
    float3 n=float3(s,b.w,c*.91);
    float opening=11*c+4*c*c;
    float brim=smoothstep(1,3,j)*(1-smoothstep(5,7,j));
    float rise=smoothstep(7,16,j);
    float side=(float)finish-1.5;
    if(j<2)h+=opening;
    else if(cap==1u)
    {
        // Lift both sides and snap down the front. Two pinches sit either
        // side of the crease, below the raised outer rim of the top.
        float crease=smoothstep(11,15,j)*(1-smoothstep(15,17,j));
        float dimple=(1-smoothstep(.08,.42,abs(abs(s)-.48)))*max(0,c)*crease;
        x-=s*dimple*13;
        z-=c*dimple*17+6*rise;
        h+=brim*(11*s*s-7*c+side*3*s)+rise*(side*3*s-6*c-7*c*c);
        // The inner side of the turned edge faces upwards and inwards.
        if(j==16)n=-n;
        n.x-=s*dimple*.38;
        n.z+=.11*rise;
    }
    else if(cap==2u || cap==3u || cap==6u)
    {
        bool shell=cap==6u,newsboy=cap==2u;
        float bill=smoothstep(.48,.84,c)*brim;
        // Keep the peak broad at the corners and curved in section.
        x+=s*bill*(shell?5:12);
        z+=bill*(newsboy?45:shell?38:76);
        h+=opening*(1-smoothstep(5,11,j))*.84-bill*((shell?9:14)+19*s*s);
        n.x+=s*bill*.69;
        n.z+=bill*.18;
        if(newsboy)
        {
            float bag=smoothstep(8,12,j)*(1-smoothstep(12,16,j));
            z+=bag*18-rise*11;
            h+=rise*(4-8*c-side*3*s)-bag*3*c;
            n.z+=rise*.16;
        }
        else if(shell)
        {
            // A shallow reinforcing channel runs over the sagittal ridge.
            float ridge=1-smoothstep(.12,.27,abs(s));
            float top=smoothstep(8,13,j);
            h+=top*(4+ridge*8);
            z+=top*c*ridge*4;
            n.x+=top*s*ridge*1.7;
        }
        else
        {
            // Slightly box the front seam and push out the upright panels.
            float face=smoothstep(.28,.93,c)*(1-smoothstep(12,16,j));
            z+=face*4;
            h+=rise*(3*c-2*s);
        }
    }
    else if(cap==4u)
    {
        h+=brim*(4*sin(7*s+3*c)+3*side*s+4*c);
        x+=rise*side*3;
    }
    else if(cap==5u)
    {
        h+=opening*(1-smoothstep(4,11,j))-.42*rise*side*s;
        z-=rise*rise*25;
        x+=rise*side*7;
        n.z+=rise*.19;
    }
    else
    {
        // Dress gauze stands high at the back, with a separate shallow
        // fold above the forehead. A narrow, taller roll for the eboshi.
        bool tall=style==1u;
        float fold=smoothstep(11,15,j);
        x=hanEase(s,.14)*b.x*(1-fold*(tall?.27:.04));
        z=hanEase(c,.10)*b.z-3-fold*(tall?31:17);
        h+=opening*(1-smoothstep(4,11,j))+fold*((tall?32:7)-c*24);
        n.z+=fold*.28;
    }
    // Block the helmet above the temple and roll the knit over the
    // brow. Keep the soft sun brim and the low newsboy peak clear.
    float seat=cap==6u?6+3*rise:cap==5u?7:cap==7u?6:cap==1u?4:cap==3u?2:0;
    float ease=1-smoothstep(1,4,j)*(cap==6u?.039:cap==5u?.026:cap==1u?.017:0);
    h-=seat;
    x*=ease;
    z*=ease;
    v.vertex.xyz=hanLayerFit(float3(.026+.001*x,.001*h,.001*z),profile);
    v.normal=normalize(n);
}

// Dye follows the circumferential courses. Anti-alias fine stitches in
// angular space, including the -pi/+pi seam and foreshortened brims.
float hanHatLine(float d,float radius,float blur)
{
    return 1-smoothstep(max(0.,radius-blur),radius+blur,abs(d));
}

half3 hanHatBraid(half3 cloth,half3 thread,float turn,float t,float repeats,float clear)
{
    float diamond=abs(frac(turn*repeats)-.5)*2;
    float rim=hanHatLine(abs(t)-.819,.077,.039);
    float stitch=hanHatLine(diamond+abs(t)*1.55-1,.117,.081);
    float bead=1-smoothstep(.082,.176,length(float2(diamond,t*1.63)));
    return lerp(cloth,thread,max(rim*.84,max(stitch*.76,bead)*clear));
}

half3 hanHatDye(uint cap,uint style,uint ticket,float3 p)
{
    uint stock=hanWardrobe[min(style,28u)].w;
    half3 cloth=hanThread(stock),trim=hanThread(stock>>12);
    uint era=(ticket>>5)&7u,job=(ticket>>8)&15u,finish=hanSample(ticket)&3u;
    bool dress=era>1u && (job==8u || job==9u || job==11u);
    half3 brass=half3(.908,.693,.342),ink=half3(.135,.139,.177);
    half3 thread=finish==0u?trim:cloth;
    float j=p.y;
    float radial=length(p.xz);
    float angle=atan2(p.x,p.z+1e-6);
    float turn=angle*.159154943;
    float pitch=fwidth(j),arc=max(length(ddx(p.xz)),length(ddy(p.xz)));
    float footprint=arc+.083*pitch;
    float clear=1-smoothstep(.032,.165,footprint);
    float fine=1-smoothstep(.009,.056,footprint);
    float blur=clamp(pitch*.53,.022,.31);
    float shell=1-smoothstep(1.7,4.4,j);
    float lining=1-smoothstep(.5,2,j);
    float nap=sin(83*angle+4*j)*sin(94*angle-7*j);
    half3 fabric=lerp(ink,thread,.522);
    if(cap==0u)
    {
        bool straw=style==0u || style==1u || style==4u || style==5u;
        bool plait=style==13u || style==15u || style==16u || style==18u;
        bool wrap=style==9u || style==10u || style==12u || style==14u;
        bool cold=style==2u || style==3u || style==7u || style==8u || style==21u || style==22u;
        bool coronet=style==25u || style==26u;
        if(j>=24)
        {
            if(!coronet && (!dress || finish==0u))
            {
                // Bone toggle or punched copper, tied with two passes of
                // coarse thread. The stone setting belongs to formal dress.
                bool bone=style==21u || style==20u;
                half3 clasp=bone?half3(.777,.657,.482):half3(.676,.414,.229);
                float edge=hanHatLine(j-25.96,.44,.27);
                float bar=hanHatLine(abs(p.x)-.146,.063,.059)*hanHatLine(p.z,.34,.077);
                float slot=hanHatLine(length(abs(p.xz)-float2(.146,.32)),.113,.054);
                clasp*=.76+.215*edge+.13*smoothstep(27,28,j);
                fabric=lerp(clasp,lerp(ink,trim,bar*.42),max(bar,slot));
            }
            else
            {
                // Convex glass core, bevelled collar and an oxidised undercut.
                half3 stone=style==25u?half3(.56,.112,.105):style==26u?half3(.097,.51,.422):
                    finish==1u?half3(.121,.443,.461):trim;
                float glint=hanHatLine(length(p.xz+float2(.33,.38)),.21,.127);
                half3 metal=brass*(.61+.46*hanHatLine(j-25.95,.43,.30));
                fabric=lerp(metal,stone*(.742+.371*smoothstep(27,28,j))+half3(.63,.61,.56)*glint,
                    smoothstep(26.83,27.22,j));
            }
        }
        else if(straw || plait)
        {
            half3 fibre=straw?half3(.806,.622,.357):half3(.793,.619,.409);
            fibre=lerp(fibre,cloth,plait?.152:.062);
            fibre*=.946+.045*(float)finish;
            half3 cane=straw?half3(.397,.221,.109):lerp(trim,ink,.23);
            if(straw && style==1u)cane=half3(.24,.185,.155);
            if(era==0u)cane=half3(.546,.368,.217);
            // Radial split bamboo, lashings, then a double-bound rim. The
            // underside exposes its ribs through the thin woven surface.
            float rib=1-smoothstep(.021,.076,abs(frac(16*turn+.5)-.5));
            float strand=sin(76*angle+1.4*j);
            float crossgrain=sin(24*j+.88*strand);
            float warp=sin(38*angle)*sin(12*j);
            fabric=fibre*(1+fine*(.056*strand+.086*crossgrain+.061*warp)
                -clear*(.077+.213*shell)*rib);
            if(j<6.72)
            {
                float lash=hanHatLine(j-4,.926,blur);
                float twine=sin(67*angle+7*j);
                fabric=lerp(fabric,cane*(1.08+fine*.149*twine),lash);
                fabric*=1-.208*hanHatLine(j-5.76,.097,blur);
            }
            if(straw)
            {
                // Split cane lacing, or lacquered cord over the woven ribs.
                float d=j-(style==1u?8.84:style==5u?10.04:9.43);
                float tie=hanHatLine(d,style==1u?.38:.78,blur);
                float stitch=hanHatLine(abs(d)-.536,.073,blur);
                half3 tape=lerp(cane,trim,style==4u?.65:.23);
                if(era<=1u || style==1u)tape=cane;
                if(style==5u && era>=2u)tape=half3(.539,.204,.136);
                fabric=lerp(fabric,lerp(tape,fibre,stitch*.79),tie*(era==0u?.48:1));
                fabric*=1-clear*.18*hanHatLine(d-.86,.085,blur);
                if(j>15.51)fabric=lerp(cane,tape,.68)*(.97+.11*clear*cos(16*angle));
            }
            else if(j>8.2 && j<12)
            {
                float t=(j-10.1)*.57;
                // The warp of each band follows its own pattern. An early
                // undecorated basket carries a folded rope of raw fibre.
                if(era==0u)
                {
                    float rope=hanHatLine(t,.396,.127);
                    fabric*=1-rope*(.219+.10*clear*sin(50*angle-9*t));
                }
                else
                {
                    half3 tape=lerp(trim,ink,.32);
                    half3 weft=dress?brass:lerp(fibre,half3(1,.944,.823),.65);
                    float stripe=hanHatLine(abs(t)-.804,.092,.045);
                    float motif;
                    if(style==13u)
                    {
                        // Alternating rectangular lapis, linen and ochre bands.
                        tape=half3(.131,.335,.478);
                        float bar=abs(frac(turn*28)-.5)*2;
                        motif=hanHatLine(bar,.481,.094)*hanHatLine(t,.454,.062);
                        weft=lerp(half3(.219,.675,.671),weft,dress?.79:.29);
                    }
                    else if(style==15u)
                    {
                        tape=half3(.604,.237,.149);
                        float bar=abs(frac(turn*26+t*.16)-.5)*2;
                        motif=max(hanHatLine(bar,.18,.10),hanHatLine(t,.094,.061));
                    }
                    else if(style==16u)
                    {
                        tape=half3(.182,.216,.232);
                        float zig=abs(frac(turn*17)-.5)*2;
                        motif=hanHatLine(t-(zig-.5)*1.33,.169,.105);
                        if(t>(zig-.5)*1.33)tape=half3(.652,.236,.152);
                    }
                    else
                    {
                        tape=half3(.089,.396,.398);
                        float stepper=abs(frac(turn*16)-.5)*2;
                        float stair=smoothstep(.27,.33,stepper)+smoothstep(.67,.73,stepper)-1;
                        motif=hanHatLine(t-.376*stair,.163,.087);
                    }
                    fabric=lerp(tape,weft,motif*clear);
                    fabric=lerp(fabric,lerp(fibre,weft,.58),stripe);
                    if(era==1u)fabric=lerp(fabric,fibre,.254);
                }
            }
        }
        else if(wrap)
        {
            bool scarf=j>19;
            half3 silk=style==9u?half3(.885,.486,.197):style==10u?half3(.912,.856,.736):
                style==12u?half3(.50,.239,.326):half3(.173,.541,.569);
            silk=lerp(silk,thread,style==10u?.078:.216);
            half3 floss=style==10u?half3(.158,.363,.341):lerp(trim,ink,.22);
            float fold=scarf?(j-20)*4:frac((j-2)*.25)*4;
            // The finest yarn runs with the diagonal fold. Broader valleys
            // survive the transition to the five-course crowd silhouette.
            float seam=hanHatLine(min(fold,4-fold),.191,blur+.12);
            float light=hanHatLine(fold-1.19,.58,.54);
            float yarn=sin(fold*33+.7*sin(9*angle)+j);
            fabric=silk*(.949+.112*light-.221*seam+.043*fine*yarn+.028*fine*nap);
            if(scarf || (j>=2 && j<6))
            {
                float tape=hanHatLine(fold-.65,.153,blur);
                float cord=hanHatLine(fold-1.03,.065,blur);
                fabric=lerp(fabric,floss,tape*.829);
                fabric=lerp(fabric,dress?brass:silk*1.25,cord*(dress?.94:.76)*clear);
            }
            if(j>=14 && !scarf)fabric*=.978;
        }
        else if(coronet)
        {
            half3 enamel=style==25u?half3(.40,.104,.163):half3(.126,.352,.298);
            half3 gold=style==25u?brass:half3(.887,.805,.557);
            float ornament=abs(frac(turn*6+.5)-.5);
            float ribs=hanHatLine(ornament,.044,.023);
            fabric=enamel*(.914+.155*clear*cos(12*angle)+.047*nap*fine);
            if(j<14)
            {
                float edge=hanHatLine(j-4,.66,blur);
                float inlay=1-smoothstep(.238,.313,ornament+.063*abs(j-9));
                fabric=lerp(fabric,gold*(.85+.12*cos(13*angle)),max(edge,max(ribs,inlay)*clear));
                if(j>6 && j<9.52)fabric=hanHatBraid(lerp(enamel,ink,.32),gold,turn,(j-7.76)*.61,24,clear);
                if(j>=10)fabric=lerp(fabric,gold,smoothstep(10,11,j)*(1-smoothstep(12,13.74,j)));
            }
        }
        else
        {
            // Padded fur, woven fillets and the wider felt folds above them.
            bool capBand=style==11u || style==17u || style==19u || style==20u || style==23u;
            half3 wool=lerp(ink,thread,style==19u?.76:.624);
            if(style==19u)wool=lerp(wool,half3(.628,.207,.178),.61);
            if(style==2u)wool=lerp(wool,half3(.573,.151,.115),.73);
            if(style==8u)wool=half3(.512,.398,.291);
            if(style==17u)wool=lerp(wool,half3(.539,.289,.138),.57);
            float panelSeam=hanHatLine(frac(6*turn+.5)-.5,.022,.012);
            fabric=wool*(.973+.052*fine*nap-.211*clear*panelSeam+.057*cos(6*angle));
            if(cold && j<7.85)
            {
                half3 hide=style==8u || style==22u?half3(.647,.538,.412):
                    style==21u?half3(.412,.329,.262):half3(.326,.247,.188);
                float tufts=sin(21*angle+.98*j)+.52*sin(43*angle-j);
                float hair=sin(121*angle+1.94*j+tufts)*sin(66*angle+.68*j);
                fabric=hide*(1+.113*tufts*clear+.28*fine*hair-.138*hanHatLine(j-7.26,.49,.41));
            }
            float band=cold?9.5:capBand?7:10;
            float halfWidth=cold?1.37:capBand?2.19:1.92;
            float ribbon=hanHatLine(j-band,halfWidth,blur);
            float t=(j-band)/halfWidth;
            half3 linen=half3(.788,.688,.555);
            half3 leather=half3(.388,.239,.161);
            half3 tape=lerp(trim,ink,.43);
            if(era==0u)
            {
                // Undyed thong with a single twist.
                float cord=hanHatLine(t,.396,.137);
                fabric=lerp(fabric,leather*(1+clear*.091*sin(40*angle-6*t)),cord*.89);
            }
            else if(cold)
            {
                // Crossed sash for the plateau, short hide stitches on the
                // steppe and two narrow rows of coarser northern wool.
                if(style==3u)tape=half3(.607,.189,.157);
                if(style==7u || style==8u)tape=leather;
                if(style==21u)tape=lerp(leather,ink,.39);
                float pair=hanHatLine(abs(t)-.661,.115,.065);
                float link=hanHatLine(frac(turn*38+t*.144)-.5,.219,.085);
                float mark=style==3u?hanHatLine(t,.249,.09):
                    style==21u || style==22u?pair:link*hanHatLine(t,.213,.164);
                half3 cord=dress?brass:lerp(linen,tape,.327);
                tape=lerp(tape,cord,mark*clear);
                fabric=lerp(fabric,tape,ribbon);
            }
            else if(capBand)
            {
                if(style==19u || style==11u)tape=lerp(wool,ink,.349);
                if(style==20u || style==23u)tape=lerp(wool,trim,.34);
                float seam=hanHatLine(abs(t)-.70,.083,.057);
                float pick=hanHatLine(frac(turn*36)-.5,.306,.127);
                float cord=style==19u?hanHatLine(t+.129,.118,.086):seam*pick;
                if(style==17u)
                {
                    float bead=hanHatLine(frac(turn*25+t*.26)-.5,.206,.112);
                    cord=max(seam,bead*hanHatLine(t,.396,.081));
                }
                tape=lerp(tape,dress?brass:linen,cord*clear*(dress?.92:.68));
                fabric=lerp(fabric,tape,ribbon);
            }
            else
            {
                // Plain grosgrain, a leather strap or a folded bow on felt.
                float side=abs(turn-.18);
                float clasp=hanHatLine(side,.022,.005);
                float tuck=hanHatLine(side,.072,.005);
                float seam=hanHatLine(abs(t)-.73,.071,.061);
                tape=style==6u?leather:lerp(wool,ink,.63);
                tape*=1+clear*.138*seam;
                if(style==6u)
                {
                    float eye=hanHatLine(1-abs(t),.277,.12);
                    float edge=hanHatLine(side-.018,.006,.004);
                    tape=lerp(tape,brass,max(clasp*eye,edge)*clear);
                }
                else
                {
                    half3 bow=lerp(tape*1.42,tape*.77,clasp);
                    tape=lerp(tape,bow,tuck*clear);
                }
                fabric=lerp(fabric,tape,ribbon);
            }
            if((style==2u || style==7u) && j>15.48)
                fabric=dress?brass:lerp(wool,leather,.42);
        }
    }
    else if(cap==1u)
    {
        fabric=lerp(fabric,half3(.456,.304,.216),finish==3u?.33:.698);
        float side=abs(turn-.19);
        float bow=hanHatLine(side,.072,.005);
        float clasp=hanHatLine(side,.014,.006);
        half3 silk=lerp(ink,trim,.16);
        silk=lerp(silk,lerp(silk*1.43,brass,clasp*.78),bow*clear);
        fabric=lerp(fabric,silk,hanHatLine(j-10,1.64,blur));
        fabric*=1+.05*fine*nap-.16*hanHatLine(j-4,1.03,blur);
    }
    else if(cap==2u)
    {
        float join=hanHatLine(frac(8*turn+.5)-.5,.019,.014);
        float chevron=abs(frac(angle*7.63944)-.5);
        float herring=sin(chevron*12+11*j);
        fabric=lerp(fabric,half3(.564,.442,.321),.628);
        fabric*=1+fine*(.105*herring+.096*nap)-.184*clear*join;
        if(j<10)fabric*=.722+.137*hanHatLine(j-7,1.3,blur);
    }
    else if(cap==3u)
    {
        float panel=abs(frac(turn*6+.5)-.5);
        float seam=hanHatLine(panel,.021,.01);
        float twin=hanHatLine(panel-.046,.009,.008);
        float vent=length(float2((panel-.42)*1.62,j-13.22));
        if(j>=7)
        {
            fabric=lerp(fabric,lerp(fabric,thread,.534),hanHatLine(turn,.159,.012));
            fabric*=1+clear*(.157*twin-.287*seam)-.49*clear*hanHatLine(vent,.129,.063);
            fabric=lerp(fabric,ink,.75*clear*hanHatLine(j-7.65,.225,blur));
            if(j>=15.97)fabric=lerp(fabric,trim,.562);
        }
        else fabric*=.91+.067*clear*cos(12*j);
    }
    else if(cap==4u)
    {
        fabric=lerp(fabric,half3(.863,.77,.575),.753);
        float eyelet=length(float2(30*(abs(turn)-.224),j-13));
        fabric=lerp(fabric,brass,clear*hanHatLine(eyelet,.265,.065));
        fabric*=1-.71*clear*hanHatLine(eyelet,.142,.042);
        fabric=lerp(fabric,lerp(ink,thread,.42),hanHatLine(j-10,1.32,blur));
        if(j<8.5)fabric*=.934+.076*clear*cos(j*11);
    }
    else if(cap==5u)
    {
        float rib=cos(56*angle+.39*j);
        float yarn=sin(11*j+1.7*sin(56*angle));
        fabric*=.986+.178*clear*rib+.103*fine*yarn;
        if(j<8.3)
        {
            fabric*=.949+.075*clear*rib;
            float tag=hanHatLine(turn-.121,.034,.004)*hanHatLine(j-5.61,.814,blur);
            fabric=lerp(fabric,half3(.594,.357,.194),tag*clear);
        }
        fabric*=1-.21*hanHatLine(j-8.93,.892,.57);
    }
    else if(cap==6u)
    {
        fabric=finish==2u?half3(.944,.916,.854):half3(.968,.642,.146);
        float vent=hanHatLine(abs(turn)-.25,.067,.009)*hanHatLine(j-12.26,.472,blur);
        float slot=hanHatLine(frac(turn*39+.5)-.5,.247,.082);
        fabric=lerp(fabric,ink,.92*clear*vent*slot);
        fabric=lerp(fabric,ink,hanHatLine(j-7.73,.727,blur));
        fabric=lerp(fabric,half3(.94,.911,.768),hanHatLine(j-10.55,.493,blur));
        fabric*=1-.116*hanHatLine(j-9,.369,blur);
    }
    else
    {
        half3 gauze=half3(.155,.166,.214);
        fabric=lerp(gauze,cloth,.094);
        fabric*=.94+.073*nap*fine-.081*cos(8*angle);
        if(j<10.5)
        {
            half3 threadGold=lerp(brass,trim,.247);
            fabric=hanHatBraid(ink,threadGold,turn,(j-7.5)*.34,22,clear);
        }
        else fabric*=1-.228*hanHatLine(j-11,.36,blur);
    }
    return fabric*(1-.277*shell-.236*lining);
}

#endif
