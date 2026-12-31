#ifndef ORBIS_HAN_TEXTILES
#define ORBIS_HAN_TEXTILES

// Only the surface finish is painted. Collars, bibs, facings, cuff rims,
// clasps and satchels each have their own triangles and curved normals.
struct HanCloth
{
    half3 body,edge,lining,metal;
};

HanCloth hanDyes(half3 pigment,uint style,uint era,uint design,uint job,uint uniformCut,uint4 block,uint modern)
{
    HanCloth cloth;
    uint vat=hanWardrobe[min(style,28u)].w;
    half3 warp=hanThread(vat),border=hanThread(vat>>12);
    uint finish=design&3u;
    half3 flax=half3(.924,.838,.677);
    half3 charcoal=half3(.137,.144,.18);
    half3 brass=half3(.945,.709,.34);
    half3 dye=finish==0u?border:finish==1u?warp:finish==2u?lerp(warp,flax,.51):lerp(border,charcoal,.29);
    cloth.body=lerp(pigment,dye,hanWork(job)?.27:.56);
    cloth.edge=lerp(finish==0u?warp:border,charcoal,.18);
    cloth.lining=lerp(flax,warp,.118);
    cloth.metal=lerp(brass,flax,.24);
    if(era==0u)
    {
        half3 hide=finish<2u?half3(.54,.334,.192):half3(.699,.523,.312);
        cloth.body=lerp(hide,dye,.186);
        cloth.edge=lerp(half3(.304,.169,.108),border,.227);
        cloth.metal=flax*.83;
    }
    else if(era>=4u)
    {
        half3 navy=half3(.146,.203,.279);
        bool jacket=block.y==10u || block.y==11u;
        // Leave local everyday jackets visibly distinct while keeping
        // prescribed work colours such as high-visibility orange intact.
        float local=modern==3u && uniformCut==0u?.514:.165;
        cloth.body=lerp(pigment,warp,era==4u?.383:local);
        if(era==4u)cloth.body=lerp(cloth.body,half3(.351,.319,.277),.295);
        if(jacket)
            cloth.body=lerp(finish==0u?charcoal:finish==1u?navy:finish==2u?
                half3(.413,.351,.314):half3(.232,.298,.292),cloth.body,.227);
        cloth.edge=lerp(cloth.body*.578,border,jacket?.117:.306);
        cloth.lining=lerp(half3(.935,.937,.911),warp,.079);
        cloth.metal=lerp(half3(.815,.829,.794),cloth.metal,.198);
    }
    else if(hanLongCoat(job,era))
    {
        half3 trade=job==8u?half3(.126,.261,.388):job==9u?half3(.687,.796,.748):
            job==11u?half3(.24,.469,.409):half3(.737,.292,.246);
        cloth.body=lerp(cloth.body,trade,.626);
        cloth.edge=lerp(cloth.edge,job==8u?half3(.525,.167,.133):half3(.113,.256,.308),.641);
        cloth.lining=job==8u?half3(.961,.792,.414):half3(.94,.85,.72);
    }
    if(era==1u)
    {
        // Unbleached flax, plant dye and a darker leather binding.
        cloth.body=lerp(cloth.body,flax,finish==2u?.324:.497);
        cloth.edge=lerp(cloth.edge,half3(.294,.181,.121),.42);
        cloth.lining=lerp(flax,cloth.body,.281);
        cloth.metal=half3(.614,.455,.244);
    }
    else if(era==2u)
    {
        // A deeper field of indigo or madder on the town overgarment.
        cloth.body=lerp(cloth.body,finish==0u || finish==3u?border:warp,.361)*.861;
        cloth.edge=lerp(cloth.edge,charcoal,.242);
        cloth.lining=lerp(cloth.lining,dye,.215);
    }
    else if(era==3u)
    {
        cloth.metal=lerp(brass,flax,.138);
        cloth.lining=lerp(cloth.lining,half3(.992,.894,.736),.571);
    }
    if(style==8u && era<4u)
    {
        cloth.body=lerp(cloth.body,half3(.441,.284,.196),.661);
        cloth.lining=half3(.899,.798,.649);
    }
    if(uniformCut==2u)
    {
        cloth.body=half3(.897,.936,.911);
        cloth.edge=half3(.172,.479,.454);
        cloth.lining=cloth.body*.966;
    }
    if(uniformCut==4u || uniformCut==5u)
    {
        cloth.body=uniformCut==4u?half3(.112,.372,.655):half3(.794,.206,.147);
        cloth.edge=half3(.96,.934,.846);
    }
    if(uniformCut==6u)
    {
        cloth.body=half3(.127,.151,.187);
        cloth.edge=half3(.201,.236,.275);
        cloth.lining=half3(.955,.932,.871);
    }
    return cloth;
}

// Filtered woven border, in the fabric's own coordinates. The embroidery
// fades to the ground colour before its repeats become subpixel.
half3 hanBraid(HanCloth d,float u,float v,uint style,float detail)
{
    float a=abs(frac(u)-.5);
    float zig=abs(a+abs(v-.5)-.436);
    float wave=1-smoothstep(.051,.12,zig);
    float square=1-smoothstep(.041,.126,abs(max(a,abs(v-.5))-.292));
    float dotting=1-smoothstep(.09,.222,length(float2(a,v-.5)));
    float thread=style%3u==0u?wave:style%3u==1u?square:wave+.85*dotting;
    return lerp(d.edge,d.lining,saturate(thread)*detail*.83);
}

half3 hanTextiles(float4 part,float3 p,float4 look,half3 rgb,half3 skin)
{
    uint profile=(uint)part.z,piece=profile>>9,style=profile&31u;
    uint ticket=hanTicket(look.z),design=hanSample(ticket);
    uint era=(ticket>>5)&7u,job=(ticket>>8)&15u;
    uint uniformCut=(uint)look.y/100u,modern=((uint)look.y/10u)%10u;
    uint4 block=hanOutfit(ticket,style,uniformCut,modern);
    bool bib=hanBib(uniformCut,job,era);
    bool formal=block.y==10u || block.y==11u;
    bool fur=block.x==6u;
    bool work=job==7u || uniformCut==3u;
    bool plain=era>=4u || uniformCut!=0u;
    HanCloth d=hanDyes(rgb,style,era,design,job,uniformCut,block,modern);
    float kind=part.w;
    float x=p.x,t=p.y,c=p.z,ax=abs(x);
    float2 uv=kind==34?float2(x*.211,t*.482):kind==39?float2(x*.109,t*.18):p.xy;
    float pixel=max(fwidth(uv.x),fwidth(uv.y));
    float fine=1-smoothstep(.0014,.007,pixel);
    float detail=1-smoothstep(.008,.024,pixel);
    if(era==0u)detail*=.144;
    if(era==1u)detail*=.541;
    float warp=sin(uv.x*611+uv.y*124)*sin(uv.y*704-uv.x*114);
    float light=.989+.039*warp*fine+.022*sin(85*uv.x+14*uv.y)*detail;
    half3 leather=lerp(half3(.349,.195,.117),d.edge,.17);
    half3 apron=work?(era>=4u?half3(.194,.297,.393):half3(.492,.281,.164)):half3(.924,.833,.678);
    half3 straps=work?(era>=4u?half3(.964,.592,.141):leather*.71):half3(.133,.369,.348);
    // One initialized result across all material paths. Nested early
    // exits in this shader trigger uninitialized colour warnings on FXC.
    half3 surface=d.body;
    if(kind==39)
    {
        if(piece==0u)
        {
            float band=abs(t-.5);
            half3 base=hanWork(job)?leather:d.edge*.805;
            if(era<=1u)surface=leather*(.862+.136*cos(12*t+.44*x));
            else if(style==1u)
            {
                base=lerp(d.edge,half3(.832,.569,.233),.617);
                float fibre=.038*detail*cos(63*x+18*c+38*t);
                surface=band>.355?d.edge:band<.039?d.lining:base*(.951+fibre);
            }
            else
            {
                float cord=1-smoothstep(.024,.091,abs(t-.49+.106*x));
                float seam=1-smoothstep(.018,.064,abs(band-.329));
                base=lerp(base,d.lining,.664*seam+.534*cord);
                surface=base*(.947+.101*cos(14*t+1.6*x)-.24*smoothstep(.37,.50,band));
            }
        }
        else if(piece==1u)
        {
            half3 base=lerp(d.body,d.edge,.369);
            if(block.x==4u)
            {
                float row=frac(t*6.0);
                base=row<.242?d.metal:t>.493 && t<.69?d.lining:d.edge;
                base*=.847+.153*cos(row*6.283);
            }
            else if(fur)
            {
                float strand=sin(75*x+36*c+4*sin(61*t));
                base=d.lining*(.894+.12*strand*detail+.025*sin(151*x+7*t)*fine);
            }
            else if(block.x==10u || block.x==11u)
                base=lerp(d.lining,d.body,t<.2?.03:.174);
            else if(block.x==3u || block.x==9u || block.x==14u)
                base=t<.26?d.edge:d.body*1.08;
            else if(block.x==1u)
                // The inside of a cross collar shows above the narrow facing.
                base=lerp(d.edge,d.lining,1-smoothstep(.0,.045,
                    min(t-.227,c>0?ax-(.537-.29*t):1)));
            else if(block.x==13u || block.x==0u)base=lerp(d.edge,d.body,plain?.527:.126);
            else
            {
                if(t>.706)base=t<.752 || t>.858?d.lining:plain?d.edge:
                    hanBraid(d,atan2(x,c)*5.093,(t-.752)*9.43,style,detail);
                else if(t<.207)base=d.edge;
                else base*=.981+.068*cos(15*x+4*c);
            }
            surface=base*light*(.914+.144*sin(3.142*t)-.346*smoothstep(.885,1,t));
        }
        else if(piece==2u)
        {
            half3 base=d.edge;
            if(bib)base=ax>.7?straps:apron;
            else if(formal)base=lerp(d.edge,d.body,.424);
            else if(block.y==15u)base=t>.871?d.metal:d.lining;
            else if(block.y==7u || block.y==13u || block.y==3u)
            {
                base=lerp(d.edge,d.body,c>0?.18:.442);
                if(ax>.615 && ax<.859)base=d.lining;
            }
            else if(block.y==9u)base=lerp(d.body,d.edge,.417);
            else if(fur)base=d.lining;
            else if(block.y==1u || block.y==2u)
            {
                // Sew the braid just inside the finished, free edge.
                float edge=c<0?-x:x;
                if(edge>.354 && edge<.629)base=era==3u?lerp(d.lining,d.metal,.39):d.lining;
            }
            else if(ax>.589 && ax<.819)base=d.lining;
            if(formal && ax>.826)base*=.72;
            surface=base*light*(1.102-.194*x*x-.272*smoothstep(.799,1,ax));
        }
        else if(piece==3u)
        {
            half3 base=d.lining;
            if(bib)base=ax>.887 || t<.044?straps:apron;
            else if(block.y==6u)
            {
                base=t>.833 || ax>.769?d.metal:hanBraid(d,x*1.72,t,style,detail);
            }
            else if(block.y==5u)
            {
                base=uniformCut==2u?d.edge:lerp(d.body,d.edge,.425);
                if(block.x==1u && t<.399-.143*ax)base=d.lining;
            }
            else if(block.y==8u || block.y==12u || block.y==14u || block.y==4u)
            {
                float stitch=1-smoothstep(.664,.819,ax);
                base=block.y==12u?d.edge:lerp(d.edge,d.body,.855*stitch);
            }
            surface=base*light*(1.036-.209*ax*ax);
        }
        else if(piece==4u)
        {
            half3 base=d.edge;
            if(block.w==13u)base=d.lining;
            else if(plain && !bib)base=formal?d.lining:lerp(d.body,d.edge,.485);
            else if(t<.214 || t>.787)base=d.lining;
            else if(block.w>=7u)base=hanBraid(d,atan2(x,c)*2.544,(t-.214)*1.743,style,detail);
            surface=base*light*(.786+.255*sin(3.142*t))*(.64+.36*smoothstep(.0,.094,t));
        }
        else if(piece==5u)
        {
            half3 gem=job==9u?half3(.168,.534,.444):d.edge;
            surface=block.y==10u?lerp(d.edge,half3(.433,.129,.151),.667)*(1.15-.379*ax):
                (t<.692?d.metal:gem)*(.876+.194*t+.084*c);
        }
        else if(piece==7u)
        {
            half3 colour=formal?lerp(d.body,half3(.186,.132,.098),.472):d.metal;
            surface=colour*(.795+.417*frac(c)+.211*t-.171*x);
        }
        else if(piece==6u)
        {
            uint accessory=hanAccessory(block,style,ticket,uniformCut);
            if(accessory==5u)surface=(bib?(t>.786?straps:apron*.847):d.body*.916)*light;
            else if(accessory==4u)surface=lerp(d.edge,half3(.427,.113,.154),.6)*light;
            else if(accessory==3u)surface=ax<.28?d.edge:lerp(d.edge,d.metal,.65)*light*(.921+.139*cos(11*t+5*x));
            else if(accessory==2u)surface=t>.66 || t<.13?d.metal:d.edge*(.967+.161*cos(x*13));
            else
            {
                half3 base=t>.65?leather*1.146:leather;
                if(t>.589 && t<.673)base=leather*.665;
                if(c>.6 && length(float2(x,(t-.721)*2.45))<.172)base=d.metal;
                surface=base*(light-.137*(1-c));
            }
        }
    }
    else if(kind==25)
    {
        float cuff=hanCuff(block,ticket);
        float pinch=1-smoothstep(.03,.119,abs(t-1.07));
        if(t<cuff)surface=skin*1.036;
        else if(modern==8u && abs(t-1.17)<.019)surface=d.lining;
        else surface=d.body*light*(.991-.088*pinch+.048*cos(t*91+24*x)*pinch);
    }
    else if(kind==34)
    {
        float pleat=.954+.095*cos(12*x+2*c+float(design&3u)*.57+t*.69);
        float belt=.236*(1-smoothstep(.031,.197,t));
        float fall=light*(pleat-belt);
        if(piece==2u)surface=d.edge*.54;
        else if(piece==1u)
        {
            half3 base=lerp(d.body,d.edge,block.y==7u?.66:.174);
            if(bib)base=t>.938 || ax>.914?straps:apron;
            else if(ax>.898 || t>.924)base=d.edge;
            else if(!plain && (ax>.823 || t>.879))base=era==3u?lerp(d.lining,d.metal,.391):d.lining;
            else if(block.x==4u && t>.57)
                base=hanBraid(d,3.34*x,frac(t*4.291),style,detail);
            surface=base*fall*(1.048-.234*smoothstep(.88,1,ax));
        }
        else if(bib)surface=d.body*fall;
        else if(plain)
        {
            bool skirt=hanSkirt(block,ticket,uniformCut,(profile&32u)!=0u);
            half3 cloth=skirt?lerp(d.edge,d.body,.309):d.body;
            if(!skirt && block.w==14u && t>.756)
                cloth*=.829+.071*cos(x*149)*detail;
            if(formal && c>.14 && ax<.026+.16*smoothstep(.79,1,t))cloth*=.617;
            surface=skirt && t<.114?d.edge:cloth*(t>.955?.805:1)*lerp(light,fall,skirt?.973:.368);
        }
        else if(t>.953)surface=d.edge*.78;
        else if(t>.836)
        {
            if(fur)surface=d.lining*fall;
            else if(era<=1u)surface=(t>.908?d.edge:lerp(d.edge,d.body,.617))*fall;
            else if(t<.855 || t>.938)surface=(era==3u?d.metal:d.lining)*fall;
            else surface=hanBraid(d,atan2(x,c)*5.729,(t-.855)*12.04,style,detail)*fall;
        }
        else surface=d.body*fall*(1-.158*smoothstep(.45,.835,c));
    }
    else if(t<.898)
    {
        bool bare=era<4u && (style==13u || style==15u || style==16u || style==18u || style==19u);
        if((era==0u || bare) && t<.523)surface=skin*.944;
        else if(era<=3u && t<.336 && block.w>4u)surface=t>.306?leather*1.38:leather*.833;
        else if(modern!=0u)
        {
            float seam=1-smoothstep(.008,.167,abs(x));
            float fold=sin(71*t+4*c)*exp2(-22*abs(t-.461));
            bool skirt=hanSkirt(block,ticket,uniformCut,(profile&32u)!=0u);
            half3 trouser=skirt?lerp(half3(.126,.121,.155),d.edge,.199):formal?lerp(rgb,d.body,.608):rgb;
            surface=trouser*light*(1+.074*seam+.063*fold);
        }
        else if(uniformCut==4u || uniformCut==5u)surface=half3(.141,.162,.198);
        else surface=lerp(d.body,half3(.131,.156,.217),.693)*light;
    }
    else if(modern==8u && (abs(t-1.179)<.021 || abs(t-1.086)<.021))
        surface=d.lining*light;
    else if(uniformCut==2u && c>.054 && ((abs(x-.088)<.009 && abs(t-1.215)<.033) ||
        (abs(x-.088)<.033 && abs(t-1.215)<.009)))surface=d.edge;
    else if(formal && c>.064 && t<1.17)
    {
        float welt=1-smoothstep(.006,.033,abs(x-.025));
        surface=d.body*light*(.948-.335*welt);
    }
    else if(era>=4u && block.z==0u && abs(t-.932)<.023)surface=leather;
    else
    {
        float waist=1-smoothstep(.0,.131,abs(t-1.016));
        float under=1-smoothstep(1.23,1.414,t);
        float shade=1-.155*waist-.125*(1-under);
        surface=d.body*light*shade;
    }
    return surface;
}
#endif
