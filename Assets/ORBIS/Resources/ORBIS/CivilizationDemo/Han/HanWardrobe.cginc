#ifndef ORBIS_HAN_WARDROBE
#define ORBIS_HAN_WARDROBE

// Index by TownArchitecture.CultureStyle and DistrictFootprint.CapitalEra.
// Six 16-bit cuts per row, followed by two local dye colours (RGB444).
// The four hex digits are independent measures, from left to right:
//   neck: 0 binding, 1 cross, 2 scarf, 3 stand, 4 broad necklace, 5 cape,
//         6 fleece, 7 shoulder wrap, 8 pleated, 9 hood, A shirt, B lapel,
//         C asymmetric mantle, D rib, E zip neck, F pointed capelet.
//   front: 0 plain, 1 crossed, 2 wide cross, 3 diagonal, 4 side fastening,
//          5 open coat, 6 pendant, 7 draped, 8 placket, 9 cloak, A suit,
//          B open lapels, C zip, D scarf ends, E short placket, F cords.
//   hem: 0 tucked through F ankle length. Arm: 0 cap, 1 short, 2 elbow,
//        3 rolled, 4 three-quarter, 5 slim, 6 straight, 7 loose, 8 flare,
//        9 long, A bell, B coat, C gathered, D pile, E knit, F square.
// Keep the row order synchronized with the game, including camp and fallback.
#define HAN_CUTS(a,b,c,d,e,f,g,h) uint4((uint)(a)|((uint)(b)<<16), (uint)(c)|((uint)(d)<<16), (uint)(e)|((uint)(f)<<16), (uint)(g)|((uint)(h)<<12))
static const uint4 hanWardrobe[29] =
{
    //       tribe   early   town    capital industry modern  cloth  trim
    HAN_CUTS(0x1342, 0x1177, 0x12BA, 0x11C9, 0x3486, 0x3825, 0x397, 0x713), // Huaxia
    HAN_CUTS(0x1352, 0x1288, 0x12CF, 0x12DF, 0x1597, 0x1526, 0x356, 0xB54), // Japan
    HAN_CUTS(0x6367, 0x2486, 0x34A7, 0x34C6, 0x3495, 0x3425, 0x368, 0xB62), // Manzhou
    HAN_CUTS(0x637D, 0x6389, 0x62BA, 0x67D9, 0x23AB, 0x2D36, 0x943, 0x284), // Xizang
    HAN_CUTS(0xF354, 0xF689, 0xF2DA, 0xF9EF, 0xF587, 0xF526, 0x288, 0x734), // Shanhai
    HAN_CUTS(0x1143, 0x1176, 0x1299, 0x34B7, 0x3845, 0xEC15, 0x478, 0xA32), // China
    HAN_CUTS(0x7341, 0x0762, 0x1577, 0x3586, 0xAB46, 0xAE11, 0xA54, 0x265), // Aosong
    HAN_CUTS(0x6366, 0x2377, 0x3496, 0x64A7, 0x348B, 0x3C2B, 0x38A, 0x951), // Youmu
    HAN_CUTS(0x639D, 0x64AD, 0x62CD, 0x64DD, 0x659D, 0x6C4D, 0x764, 0x632), // WinterCamp
    HAN_CUTS(0x7351, 0x7792, 0x77B4, 0x37C7, 0x78A6, 0x3E53, 0xB62, 0x925), // India
    HAN_CUTS(0x2764, 0x27A7, 0x28E7, 0x25F8, 0x38D6, 0x38C6, 0xDCB, 0x286), // Arab
    HAN_CUTS(0x2352, 0x85A4, 0x25B6, 0x35C5, 0xBB85, 0xAB25, 0xABC, 0x246), // Kosher
    HAN_CUTS(0x7363, 0x7587, 0x35C8, 0x85D9, 0x3585, 0x3B25, 0x478, 0x824), // Persepolis
    HAN_CUTS(0x4650, 0x46A0, 0x48B4, 0x28D7, 0x88A6, 0x8E42, 0xDCA, 0x278), // Egypt
    HAN_CUTS(0x7751, 0x8791, 0x78C4, 0x38D7, 0x38B4, 0x3852, 0x39A, 0x924), // Swahili
    HAN_CUTS(0x7750, 0x47A1, 0x87C2, 0x76B8, 0x88A4, 0x8651, 0xB52, 0x284), // Bantu
    HAN_CUTS(0x4640, 0x4671, 0x4682, 0x4784, 0x8663, 0x4E21, 0x975, 0x297), // Zulu
    HAN_CUTS(0x5363, 0x5684, 0x5986, 0x8597, 0x258B, 0x9F2E, 0xB85, 0x258), // Ojibwe
    HAN_CUTS(0xC350, 0xC772, 0xC6A1, 0xF793, 0x8594, 0x8E21, 0xDA6, 0x276), // Aztec
    HAN_CUTS(0xC351, 0xC7B2, 0x5996, 0xB587, 0xBA75, 0xBB25, 0xDCB, 0x914), // Roma
    HAN_CUTS(0x5364, 0x5376, 0x5987, 0x957C, 0xBA66, 0xEC2B, 0x585, 0x642), // Germanic
    HAN_CUTS(0x6377, 0x5387, 0x59A7, 0x65A9, 0x2D7B, 0x2C2E, 0x469, 0x944), // Viking
    HAN_CUTS(0x6364, 0x8686, 0x88A8, 0x34BC, 0x259B, 0xE83E, 0xCBB, 0xA21), // Slavonic
    HAN_CUTS(0x5362, 0x5394, 0xF997, 0xBBAC, 0xBA96, 0xBA25, 0x458, 0xA34), // Frankish
    HAN_CUTS(0x5353, 0x9576, 0x9999, 0xF5B8, 0xBB76, 0x9C2E, 0x537, 0x496), // Western
    HAN_CUTS(0xF665, 0xC9A7, 0x59C8, 0xF5DA, 0x3B86, 0x3A25, 0x835, 0xCA5), // Emperor
    HAN_CUTS(0xF375, 0xF7B8, 0xF1E9, 0xF7FA, 0xF9A7, 0xF437, 0x497, 0xDA6), // ElfFancy
    HAN_CUTS(0x0341, 0x0853, 0x3575, 0xB586, 0xBA65, 0xBA15, 0x457, 0x187), // Corporate
    HAN_CUTS(0x0352, 0x0E73, 0x8586, 0x3597, 0xAB55, 0xAE13, 0x789, 0x744)  // Neutral
};
#undef HAN_CUTS

half3 hanThread(uint dye)
{
    return half3((dye>>8)&15u,(dye>>4)&15u,dye&15u)*(1.0h/15.0h);
}

uint4 hanBlock(uint style,uint era)
{
    uint4 row=hanWardrobe[min(style,28u)];
    uint code=era<2u?row.x:era<4u?row.y:row.z;
    code>>=(era&1u)*16u;
    return uint4(code>>12,code>>8,code>>4,code)&15u;
}

bool hanWork(uint job)
{
    return (job>=1u && job<=7u) || job==10u || job==13u || job==14u;
}

bool hanBib(uint uniformCut,uint job,uint era)
{
    return uniformCut==1u || uniformCut==3u ||
        (uniformCut==0u && era>=1u && era<4u && (job==7u || job==13u));
}

// A traveller's bag, knotted cord, obi bow, tie or apron pocket use the
// same little gusseted mesh. Leave uncomplicated clothes unencumbered.
uint hanAccessory(uint4 block,uint style,uint ticket,uint uniformCut)
{
    uint job=(ticket>>8)&15u,era=(ticket>>5)&7u,cut=hanSample(ticket)>>2;
    if(hanBib(uniformCut,job,era) || block.y==15u)return 5u;
    if(block.y==10u)return 4u;
    if(era>=4u || uniformCut!=0u)return 0u;
    if(style==1u && era>0u)return 3u;
    if(hanWork(job) || job==8u || style==7u || style==8u || cut==4u)return 1u;
    if((style<=5u || style==25u || style==26u) && era>0u)return 2u;
    if(block.x==6u || (block.x==5u && cut==0u))return 1u;
    return 0u;
}

// Preserve a profession's practical cut. The regional pattern is still
// used for everyday clothing, including contemporary residents.
uint4 hanOutfit(uint ticket,uint style,uint uniformCut,uint modern)
{
    uint era=(ticket>>5)&7u, job=(ticket>>8)&15u;
    uint4 block=hanBlock(style,era);
    uint cut=hanSample(ticket)>>2;
    if(uniformCut==6u)return uint4(11,10,2,5);
    if(uniformCut==2u)return uint4(3,5,5,5);
    if(uniformCut==4u || uniformCut==5u)return uint4(13,0,0,1);
    if(hanBib(uniformCut,job,era))return uint4(0,5,6,3);
    if(era==5u)
    {
        // Leave room for each culture's contemporary cut alongside the
        // resident's own street clothes and the eight occupational outfits.
        if(modern==8u)return uint4(14,12,2,6);
        if(modern==2u && cut!=2u)return uint4(9,15,2,14);
        if(modern==4u && cut!=2u)return uint4(13,0,1,1);
        if(modern==6u && cut==3u)return uint4(14,12,2,14);
        if((modern==1u || modern==5u) && cut==1u)return uint4(10,14,0,3);
        if((modern==1u || modern==5u) && cut==3u)return uint4(11,10,2,5);
        if(modern==7u && cut==4u)return uint4(10,11,3,4);
        if((modern==1u || modern==5u) && block.x==13u)return uint4(10,8,0,5);
    }
    else if(era>0u && era<4u)
    {
        if(hanWork(job))block.w=min(block.w,4u);
        if(job==9u && block.w>=5u)block.w=max(block.w,8u);
        if(job==8u && cut==3u)block.y=5u;
    }
    return block;
}
#endif
