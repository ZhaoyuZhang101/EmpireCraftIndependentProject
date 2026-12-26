#ifndef ORBIS_HAN_TAILORING
#define ORBIS_HAN_TAILORING

// Same bit layout as HanTownVillager.TailoringTicket. Keep this in the
// shared pose include: bodies, outlines, picking and both kinds of shadow
// must see exactly the same silhouette and headwear.
uint hanTicket(float dye) { return (uint)dye >> 8; }

void fitHanGarment(inout HanVertex v, inout float handle, uint ticket)
{
    float kind=v.part.w;
    if (ticket==0u)
    {
        // Guard, studio, old character and campaign renders share the atlas.
        if (kind>=20 && kind<=23) v.part.w=-1;
        return;
    }
    uint sampleIndex=(ticket&31u)-1u;
    uint cut=sampleIndex>>2;
    uint finish=sampleIndex&3u;
    uint era=(ticket>>5)&7u;
    uint trade=(ticket>>8)&15u;
    bool female=(ticket&4096u)!=0u;
    bool covered=(ticket&8192u)!=0u;
    bool outer=(ticket&16384u)!=0u;
    bool seated=(ticket&32768u)!=0u;
    float3 p=v.vertex.xyz;

    // The original Huaxia garment includes individual fabric triangles
    // animated only by the walking atlas. On the auxiliary work atlas the
    // unmapped triangles otherwise float in the standing bind pose at a desk.
    if (handle>=36 && handle<=225 && _HanAtlas_TexelSize.z==735 && _HanAtlas_TexelSize.w>98)
    {
        if (handle<=201 || handle>=224)
        {
            handle=20; // seated or moving pelvis
            if (seated)
            {
                float lap=saturate((.94-p.y)*3.0);
                p.y+=.245*lap;
                p.z+=.19*lap*saturate(p.z*9);
            }
        }
        else if (handle>=219) handle=18; // lapels belong to the upper chest
    }
    else if (seated && handle==20 && p.y<.83)
        p.y=.83-(.83-p.y)*.18; // tuck long rigid apron panels above the seat

    // Outer hair ornaments vary in size by culture. Flatten only these
    // against a fitted hood, crown or work cap; never squash the face.
    if ((handle==242 && kind==0) || handle==35)
    {
        float2 offset=p.xz-float2(.029,-.005);
        // Only the fitted mesh carries the original, unwarped hair height.
        // Shorten high ornaments without lowering a tall person's hairline.
        float h=v.fabric.w;
        if (covered || era>=4u)
        {
            float limit=covered?.100:(female && finish==2u?.128:.105);
            float r2=dot(offset,offset);
            float fit=min(1,limit*rsqrt(max(1e-6,r2)));
            p.xz+=offset*(fit-1);
            p.y-=max(0,h-(covered?1.643:1.651))*(covered?.91:.81);
            if (!covered && female && finish==2u)
                p.z-=.052*saturate((h-1.603)*12);
        }
        else
        {
            float crown=saturate((h-1.49)*5);
            p.x+=offset.x*crown*(finish==0u?-.06:finish==1u?.12:.05);
            p.z-=crown*(finish==2u?.017:0);
        }
    }
    // Taper historical bell sleeves along the forearm. Leave the bare
    // arm and the wrist anchors untouched, even in rolled-up work shirts.
    if (era>=4u && kind==0 && v.part.y!=2 &&
        ((handle>=24 && handle<=26) || (handle>=29 && handle<=31)))
    {
        float side=handle>=29?1:-1;
        float forearm=saturate((1.253-p.y)*3);
        float2 seam=float2(.026+side*(.201+.025*forearm),-.006);
        float2 delta=p.xz-seam;
        float squeeze=saturate((length(delta)-.053)*9);
        p.xz-=delta*(squeeze*forearm);
    }
    // The trim is a single set of rings fitted through the same six body
    // curves as the authored clothes. No separate attachments or draw calls.
    UNITY_BRANCH if (kind>=20 && kind<=23)
    {
        float side=v.fabric.x, front=v.fabric.y, t=v.fabric.z;
        float rim=1-t;
        float band=(float)finish;
        if (kind==20)
        {
            if (outer) v.part.w=-1;
            // Rounded shawl, open V, asymmetric overlap, rolled collar and
            // square work bib. Drop at the front but clear the shoulder hinges.
            float frontFold=max(front,0);
            float drop=cut==0u?.048*frontFold:
                cut==1u?.154*saturate(frontFold-abs(side)*.72):
                cut==2u?.146*saturate(frontFold+side*.74):
                cut==3u?-.047+.096*max(-front,0):
                .123*saturate(frontFold*2.2);
            if (era<2u) drop+=.038*abs(side);
            if (era==4u) drop*=.68;
            if (era==5u && cut!=3u) drop*=.45;
            p.y-=rim*(drop+band*.008);
            float flare=era==0u?.018:era==3u?.012:era==5u?-.017:0;
            if (cut==3u) flare-=.021;
            p.x+=side*rim*flare;
            p.z+=front*rim*(cut==3u?.011:0)+.014*frontFold;
            v.normal.y+=.5*frontFold*drop;
        }
        else if (kind==21)
        {
            if (outer || seated) v.part.w=-1;
            float width=era>=4u?.50:cut==4u?1.68:cut==1u?.73:1;
            p.y+=(t-.5)*(width-1)*.063+side*(band-1.5)*.013;
            p.z+=front*(trade==5u || trade==7u?.011:0);
        }
        else if (kind==22)
        {
            // Cuffs end before the wrist so the hammer, umbrella and basket
            // all use the original bare hand. Four visible sleeve lengths.
            float lift=.032*band;
            p.y+=lift;
            p.x-=v.fabric.w*.11*lift;
            p.z-=.09*lift;
            float roll=.003*(float)cut+(era<2u?.002:0);
            p.xz+=float2(side,front)*roll;
        }
        else
        {
            if (covered) v.part.w=-1;
            // Coiled knot, side-swept fringe, low tied roll or close crop.
            // Root stays below the existing crown for every fitted head.
            float high=era<4u?1:.34;
            if (finish==0u)
            {
                p.xz-=float2(side,front)*.035*t;
                p.y+=t*(female?.075:.046)*high;
                p.z-=t*.025;
            }
            else if (finish==1u)
            {
                p.x+=t*(female?-.038:.031);
                p.z+=t*.035;
                p.y+=side*.026;
            }
            else if (finish==2u)
            {
                p.y-=t*(female?.076:.041);
                p.z-=t*(female?.145:.102);
                p.x-=side*.031*t;
                v.normal.z-=t;
            }
            else
            {
                p.y-=.024*t;
                p.x+=side*(female?.018:.004);
                p.z-=front*.011;
            }
        }
    }
    v.vertex.xyz=p;
}

// Seam colours are part of the authored albedo, before the street's
// daylight, watch lanterns, wet-surface mask and nighttime attenuation.
half3 hanDyedTrim(float4 part, float4 fabric, float height, float dye, half3 rgb)
{
    uint ticket=hanTicket(dye);
    if (ticket==0u) return rgb;
    uint sampleIndex=(ticket&31u)-1u;
    uint cut=sampleIndex>>2;
    uint finish=sampleIndex&3u;
    uint era=(ticket>>5)&7u;
    uint trade=(ticket>>8)&15u;
    bool work=trade>=2u && trade<=7u || trade==14u;
    bool learned=trade==9u || trade==11u;
    half3 accent=finish==0u?half3(.69,.29,.20):finish==1u?half3(.20,.44,.45):
        finish==2u?half3(.77,.58,.24):half3(.28,.35,.52);
    half3 edge=era==0u?half3(.66,.47,.29):era==1u?half3(.83,.70,.51):
        era==2u?half3(.88,.78,.63):era==3u?half3(.84,.63,.33):
        era==4u?half3(.76,.71,.62):half3(.87,.90,.92);
    if (era<=1u) accent=lerp(accent,edge,.42);
    if (work) accent=lerp(accent,era==5u?half3(.89,.46,.13):half3(.35,.23,.16),.46);
    if (learned) accent=lerp(accent,half3(.20,.30,.38),.48);
    if (trade==12u || trade==13u) accent=lerp(accent,edge,.32);
    if (trade==15u) accent=lerp(accent,edge,.25);
    if (era>=4u && !work) edge=lerp(rgb,accent,.42);
    float t=fabric.z;
    if (part.w==20)
    {
        bool stripe=t<.14 || t>.80 || cut==2u && abs(fabric.x-.37)<.085 && fabric.y>0;
        return stripe ? edge : lerp(accent,rgb,era>=4u?.78:.26);
    }
    if (part.w==21)
    {
        bool buckle=fabric.y>.85 && abs(fabric.x)<.18;
        if (buckle) return era<2u?accent:edge;
        return t<.17 || t>.82 ? edge*.74 : lerp(half3(.24,.16,.13),accent,era<4u?.68:.22);
    }
    if (part.w==22) return t<.25 || t>.7 ? edge : lerp(accent,rgb,era>=4u?.63:0);
    if (part.w==23 || part.w==0 && part.x==242 && part.y==5)
    {
        if (part.w==23 && finish==0u && t>.51 && t<.71 && era<4u) return accent;
        return rgb*(finish==1u?half3(1.32,1.15,1.04):finish==2u?half3(.72,.77,.91):half3(.93,.90,.87));
    }
    if (part.w==19) return era<4u?rgb:lerp(rgb,accent,.6);
    if (part.y!=6 || part.w==3) return rgb;
    // The garment retains each culture's pigment. Restrained variations in
    // shade and a hem repeat stay visible on the inexpensive distant rig too.
    float stripe=abs(height-(.934+.02*(float)cut));
    if ((era<4u && stripe<.014) || work && era==5u && abs(height-1.214)<.022)
        return edge;
    return lerp(rgb,accent,era==4u?.12:.17)*(half)(.89+.045*(float)cut);
}
#endif
