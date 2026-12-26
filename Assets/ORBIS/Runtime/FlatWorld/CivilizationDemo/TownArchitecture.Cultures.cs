using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // The numeric order is also the tile order in RegionalRoofs.png.
        internal enum CultureStyle
        {
            Huaxia, Japan, Manzhou, Xizang, Shanhai, China, Aosong, Youmu, WinterCamp,
            India, Arab, Kosher, Persepolis, Egypt, Swahili, Bantu, Zulu, Ojibwe, Aztec,
            Roma, Germanic, Viking, Slavonic, Frankish, Western, Emperor, ElfFancy, Corporate, Neutral
        }

        const int CultureCount = (int)CultureStyle.Neutral + 1;
        static readonly Dictionary<string, CultureStyle> styleKeys = CultureKeys();

        static Dictionary<string, CultureStyle> CultureKeys()
        {
            var keys = new Dictionary<string, CultureStyle>(StringComparer.OrdinalIgnoreCase);
            foreach (CultureStyle style in Enum.GetValues(typeof(CultureStyle)))
                keys.Add(style.ToString(), style);
            // CityStyleSystem.ManualStyles, RuralSettlementSystem.YurtStyle, and names in the culture locale files.
            void Aliases(CultureStyle style, params string[] names)
            {
                foreach (string name in names) keys[name] = style;
            }
            Aliases(CultureStyle.Huaxia, "华夏", "華夏");
            Aliases(CultureStyle.Japan, "日本");
            Aliases(CultureStyle.Manzhou, "Nvzhen", "Jurchen", "女真");
            Aliases(CultureStyle.Xizang, "青藏", "Tibet");
            Aliases(CultureStyle.Shanhai, "山海经", "山海經");
            Aliases(CultureStyle.China, "现代中国", "現代中國");
            Aliases(CultureStyle.Aosong, "澳洲人");
            Aliases(CultureStyle.Youmu, "nomad", "yurt", "游牧", "遊牧");
            Aliases(CultureStyle.WinterCamp, "nomad_winter");
            Aliases(CultureStyle.India, "印度");
            Aliases(CultureStyle.Arab, "Arabic", "阿拉伯");
            Aliases(CultureStyle.Kosher, "犹太", "猶太");
            Aliases(CultureStyle.Persepolis, "persia", "波斯");
            Aliases(CultureStyle.Egypt, "埃及");
            Aliases(CultureStyle.Swahili, "斯瓦希里");
            Aliases(CultureStyle.Bantu, "班图", "班圖");
            Aliases(CultureStyle.Zulu, "祖鲁", "祖魯");
            Aliases(CultureStyle.Ojibwe, "woodland", "奥吉布瓦", "奧吉布瓦");
            Aliases(CultureStyle.Aztec, "阿兹特克", "阿茲特克");
            Aliases(CultureStyle.Roma, "罗马", "羅馬");
            Aliases(CultureStyle.Germanic, "日耳曼");
            Aliases(CultureStyle.Viking, "维京", "維京");
            Aliases(CultureStyle.Slavonic, "斯拉夫");
            Aliases(CultureStyle.Frankish, "法兰克", "法蘭克", "France");
            Aliases(CultureStyle.Western, "剑与魔法", "劍與魔法");
            Aliases(CultureStyle.Emperor, "帝皇");
            Aliases(CultureStyle.ElfFancy, "精灵幻想", "精靈幻想");
            Aliases(CultureStyle.Corporate, "企业", "企業");
            return keys;
        }

        internal static CultureStyle StyleOf(string family)
        {
            if (string.IsNullOrWhiteSpace(family)) return CultureStyle.Neutral;
            family = family.Trim();
            if (family.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase)) family = family.Substring(8);
            return styleKeys.TryGetValue(family, out var style) ? style : CultureStyle.Neutral;
        }

        /// <summary>
        /// Historical urban form of a culture's expansion districts:
        /// 0 = planned grid (长安/平安京/罗马 castrum — rounded rectilinear, gates on the axes),
        /// 1 = organic medieval burg (irregular bulging rings that hug dry ground),
        /// 2 = radial / round city (巴格达圆城, Persian & Mesoamerican ring cities).
        /// </summary>
        internal static int UrbanFormOf(string family)
        {
            switch (StyleOf(family))
            {
                case CultureStyle.Huaxia: case CultureStyle.Japan: case CultureStyle.Manzhou: case CultureStyle.China:
                case CultureStyle.Shanhai: case CultureStyle.Aosong: case CultureStyle.Emperor: case CultureStyle.Corporate:
                case CultureStyle.Roma:
                    return 0;
                case CultureStyle.Arab: case CultureStyle.Persepolis: case CultureStyle.India: case CultureStyle.Egypt:
                case CultureStyle.Swahili: case CultureStyle.Bantu: case CultureStyle.Zulu: case CultureStyle.Ojibwe:
                case CultureStyle.Aztec: case CultureStyle.Xizang: case CultureStyle.Youmu: case CultureStyle.WinterCamp:
                    return 2;
                default:
                    return 1;
            }
        }

        internal readonly struct Pigments
        {
            public readonly uint wall, beam, roof, trim, baseStone;
            public Pigments(uint wall, uint beam, uint roof, uint trim, uint baseStone)
            {
                this.wall = wall; this.beam = beam; this.roof = roof; this.trim = trim; this.baseStone = baseStone;
            }
        }

        internal static Pigments Palette(CultureStyle s)
        {
            switch (s)
            {
                case CultureStyle.Huaxia:    return new Pigments(0xe1d6bc, 0x783d2d, 0x42535a, 0xa2382e, 0x9c9287);
                case CultureStyle.Japan:     return new Pigments(0xe4d9bc, 0x4f3c32, 0x505b69, 0xa18769, 0x95918c);
                case CultureStyle.Manzhou:   return new Pigments(0xa77d52, 0x674734, 0xab925b, 0x9e4531, 0x897969);
                case CultureStyle.Xizang:    return new Pigments(0xe6dec8, 0x543c35, 0xb69c79, 0x953e32, 0x968777);
                case CultureStyle.Shanhai:   return new Pigments(0xb79b72, 0x594c43, 0x44736c, 0xc39d5d, 0x80785e);
                case CultureStyle.China:     return new Pigments(0xdfd4c3, 0x897e75, 0x75838a, 0xa24838, 0xb1a69a);
                case CultureStyle.Aosong:    return new Pigments(0xae664b, 0x5b5751, 0x717d81, 0x46647a, 0xaca194);
                case CultureStyle.Youmu:     return new Pigments(0xded0a9, 0x775639, 0xcfc0a0, 0x94604b, 0xa38a60);
                case CultureStyle.WinterCamp:return new Pigments(0xb7a482, 0x58493f, 0x9c8b74, 0x804e3e, 0x8c826c);
                case CultureStyle.India:     return new Pigments(0xe1ad82, 0x9b674d, 0xb86e52, 0xe4bc74, 0xbc9076);
                case CultureStyle.Arab:      return new Pigments(0xd8bd8a, 0x9f7957, 0x82a296, 0x457b77, 0xba9b70);
                case CultureStyle.Kosher:    return new Pigments(0xd8cbad, 0x93846b, 0xc6b795, 0x657c97, 0xb7a48a);
                case CultureStyle.Persepolis:return new Pigments(0xc7a886, 0x8a7261, 0x945f4a, 0x527d86, 0xa89986);
                case CultureStyle.Egypt:     return new Pigments(0xe0bd85, 0xb48a58, 0xc9a26b, 0x4d8a8c, 0xbaa078);
                case CultureStyle.Swahili:   return new Pigments(0xe0d4b6, 0x745647, 0xa99875, 0x517b79, 0xb4aa90);
                case CultureStyle.Bantu:     return new Pigments(0xb86f4b, 0x754b33, 0xc39d59, 0xe1c68c, 0xad815b);
                case CultureStyle.Zulu:      return new Pigments(0xb69864, 0x6f553c, 0xa8854e, 0xd3b97c, 0xa48662);
                case CultureStyle.Ojibwe:    return new Pigments(0xcab895, 0x725d49, 0xb8a488, 0x986d48, 0x9c9078);
                case CultureStyle.Aztec:     return new Pigments(0xdaceab, 0x9c6551, 0xb59b64, 0x438d83, 0xa89b82);
                case CultureStyle.Roma:      return new Pigments(0xe2cfae, 0xb99e80, 0xb7674f, 0x954b3d, 0xb9a996);
                case CultureStyle.Germanic:  return new Pigments(0xd8c7a3, 0x664a38, 0x897457, 0xa17751, 0x9f917c);
                case CultureStyle.Viking:    return new Pigments(0xa27a4e, 0x624a35, 0x798057, 0xaf915d, 0x8d8871);
                case CultureStyle.Slavonic:  return new Pigments(0xaa8157, 0x704d38, 0x687d87, 0xb56446, 0x978b76);
                case CultureStyle.Frankish:  return new Pigments(0xd6c7aa, 0x85755f, 0xb07155, 0x506781, 0xa69781);
                case CultureStyle.Western:   return new Pigments(0xcbbda5, 0x75624f, 0x667388, 0x8a5652, 0x9d9384);
                case CultureStyle.Emperor:   return new Pigments(0xa99991, 0x554d50, 0x685766, 0xc29b64, 0x81787a);
                case CultureStyle.ElfFancy:  return new Pigments(0xdacdb0, 0x887c53, 0x4c8775, 0xcbb178, 0x9c9d80);
                case CultureStyle.Corporate: return new Pigments(0x83aab2, 0x566b75, 0x798b94, 0x69c2c1, 0xb0b1a8);
                default:                     return new Pigments(0xc5b58f, 0x79654f, 0x988b71, 0xb49d76, 0x9e9078);
            }
        }

        // Dimensions are in the same metres as the street layout and its navigation footprint.
        readonly struct Bay
        {
            public readonly float x, floor, z, w, d, h;
            public readonly TownBuildingKind kind;
            public Bay(TownBuildingKind kind, float x, float floor, float z, float w, float d, float h)
            {
                this.kind = kind; this.x = x; this.floor = floor; this.z = z; this.w = w; this.d = d; this.h = h;
            }
            public float Top => floor + h;
            public float Front => z - .5f * d;
            public float Left => x - .5f * w;
            public float Right => x + .5f * w;
            public bool Open => kind == TownBuildingKind.Market || kind == TownBuildingKind.Watchtower;
            public bool Civic => kind == TownBuildingKind.Hall || kind == TownBuildingKind.Watchtower;
        }

        static bool LightFrame(CultureStyle s) => s == CultureStyle.Bantu || s == CultureStyle.Zulu ||
            s == CultureStyle.Ojibwe || s == CultureStyle.Youmu || s == CultureStyle.WinterCamp ||
            s == CultureStyle.Viking || s == CultureStyle.ElfFancy || s == CultureStyle.Manzhou;

        static void CultureBuilding(Form a, CultureStyle s, TownBuildingKind kind)
        {
            Pigments p = Palette(s);
            switch (kind)
            {
                case TownBuildingKind.Hall:
                    CouncilBase(a,s);
                    Pavilion(a, s, p, CouncilBay());
                    break;
                case TownBuildingKind.Cottage:
                    Pavilion(a, s, p, CampMain(s,0));
                    CottageApron(a,p);
                    break;
                case TownBuildingKind.Granary:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int end = -1; end <= 1; end += 2)
                        {
                            float x = side * 1.25f, z = .16f + end * .69f;
                            a.Box(x, 0, z, .24f, .46f, .24f, p.beam);
                            a.Box(x, .40f, z, .38f, .09f, .38f, p.baseStone);
                        }
                    }
                    a.Box(0, .48f, .15f, 3.42f, .16f, 2.08f, p.beam);
                    for (int side = -1; side <= 1; side += 2)
                        Pavilion(a, s, p, new Bay(kind, side * .83f, .64f, .29f, 1.29f, 1.44f, 1.03f));
                    Ladder(a, 0, 0, -1.40f, .65f, -.87f, .43f, a.simple ? 2 : 4);
                    if (!a.simple) Vessel(a, .68f, .64f, -.68f, .17f, .34f, Clay);
                    break;
                case TownBuildingKind.Workshop:
                    Pavilion(a, s, p, new Bay(kind, -.71f, .07f, .23f, 1.99f, 1.94f, 1.46f));
                    Smithy(a, p, s == CultureStyle.China || s == CultureStyle.Corporate || s == CultureStyle.Aosong);
                    break;
                case TownBuildingKind.Market:
                    Pavilion(a, s, p, new Bay(kind, 0, .07f, .18f, 3.11f, 1.94f, 1.61f));
                    Stalls(a, p);
                    break;
                case TownBuildingKind.Watchtower:
                    if (LightFrame(s) || s == CultureStyle.Germanic || s == CultureStyle.Japan || s == CultureStyle.Slavonic)
                    {
                        for (int side = -1; side <= 1; side += 2)
                        {
                            for (int end = -1; end <= 1; end += 2)
                                a.Beam(P(side * .79f, 0, end * .69f), P(side * .65f, 2.03f, end * .58f), .22f, .22f, p.beam);
                            a.Beam(P(-.73f, .21f, side * .67f), P(.65f, 1.83f, side * .59f), .13f, .13f, p.beam);
                            a.Beam(P(side * .74f, .21f, -.67f), P(side * .65f, 1.83f, .59f), .13f, .13f, p.beam);
                        }
                    }
                    else
                    {
                        Taper(a, 0, 0, 0, 1.90f, 1.70f, 2.03f, 1.53f, 1.40f, p.wall);
                        a.Box(0, .74f, -.77f, .16f, .47f, .09f, p.beam);
                    }
                    a.Box(0, 1.98f, 0, 2.32f, .17f, 2.09f, p.beam);
                    Pavilion(a, s, p, new Bay(kind, 0, 2.15f, 0, 1.81f, 1.58f, 1.11f));
                    Ladder(a, 0, 0, -1.77f, 2.17f, -.95f, .45f, a.simple ? 5 : 8);
                    break;
            }
        }

        static void Smithy(Form a, Pigments p, bool industrial)
        {
            if (industrial)
            {
                a.Box(1.08f, 0, .15f, 1.06f, .84f, 1.18f, p.beam);
                a.Box(1.04f, .77f, .31f, .51f, .52f, .53f, p.roof);
                a.Round(1.04f, 1.28f, .31f, .16f, .16f, 1.00f, .84f, p.beam);
            }
            else
            {
                a.Round(1.03f, 0, .23f, .66f, .74f, .58f, .98f, Clay, 8);
                a.Round(1.03f, .58f, .23f, .65f, .73f, .49f, .43f, Shade(Clay, 9), 8);
                a.Round(1.03f, 1.07f, .23f, .28f, .30f, .21f, .67f, p.beam, 8);
                KilnMouth(a, 1.03f, .035f, -.503f, .245f, Ink);
            }
            a.Box(.98f, .34f, -1.03f, 1.10f, .11f, .49f, p.beam);
            for (int side = -1; side <= 1; side += 2)
                a.Box(.98f + side * .42f, 0, -1.03f, .13f, .35f, .38f, p.beam);
            if (!a.simple)
            {
                Vessel(a, .72f, .45f, -1.03f, .12f, .27f, Pot);
                a.Box(1.17f, .45f, -1.05f, .27f, .13f, .20f, Ink);
                a.Beam(P(1.22f,.61f,-1.01f), P(1.41f,.60f,-.89f), .06f,.06f, LightWood);
            }
        }

        static void Stalls(Form a, Pigments p)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * .79f;
                a.Box(x, 0, -1.01f, 1.06f, .48f, .45f, Shade(p.beam, 13));
                a.Box(x, .47f, -1.01f, 1.19f, .10f, .54f, p.trim);
                for (int j = 0; j < (a.simple ? 2 : 4); j++)
                {
                    float px = x - .38f + (a.simple ? .60f : .25f) * j;
                    a.Round(px, .57f, -1.02f, .115f, .12f, .17f, .74f,
                        (j & 1) == 0 ? 0xc69b52u : 0x8c9d5du, 6);
                }
            }
            if (!a.simple) Vessel(a, 1.43f, 0, -.89f, .18f, .43f, Clay);
        }

        // A tapered rectangular course. A zero upper depth makes a roof ridge, a zero
        // upper width and depth makes a pyramidal crown. Form drops the degenerate caps.
        static void Taper(Form a, float x, float y, float z, float w, float d, float rise,
            float upperW, float upperD, uint color)
        {
            Vector3 l = P(x-w/2,y,z-d/2), r = P(x+w/2,y,z-d/2), rear = Vector3.forward*d;
            Vector3 u = P(x-upperW/2,y+rise,z-upperD/2), v = P(x+upperW/2,y+rise,z-upperD/2), back = Vector3.forward*upperD;
            a.Quad(l,r,v,u,Vector3.back,color);
            a.Quad(r+rear,l+rear,u+back,v+back,Vector3.forward,color);
            a.Quad(l+rear,l,u,u+back,Vector3.left,color);
            a.Quad(r,r+rear,v+back,v,Vector3.right,color);
            if (upperW > 0 && upperD > 0) a.Quad(u,v,v+back,u+back,Vector3.up,color);
        }

        // Straight rafters and short courses retain the stepped, hand-built edges at close zoom.
        static void Pitched(Form a, Bay b, float w, float d, float y, float rise, float ridgeRatio,
            uint roof, uint fascia, bool transverse = false, bool guildRoof = false)
        {
            float topW = transverse ? 0 : w * ridgeRatio, topD = transverse ? d * ridgeRatio : 0;
            a.Box(b.x,y-.08f,b.z,w,.09f,d,fascia);
            Taper(a,b.x,y,b.z,w,d,rise,topW,topD,roof);
            a.Box(b.x,y+rise-.022f,b.z,Mathf.Max(.085f,topW+.065f),.075f,Mathf.Max(.085f,topD+.065f),fascia);
            if (a.simple) return;
            if(guildRoof)
            {
                // The public hall has a broad, nearly flat-pitched roof. Keep
                // the slate joints in the two sloped planes, inside the eaves.
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Vector3 Tile(float t,float run,float lift) =>
                        P(b.x+sign*(1-t)*w*.5f,y+t*rise+lift,b.z+Mathf.Lerp(d,topD,t)*run*.5f);
                    for(int i=1;i<9;i++)
                    {
                        float t=i/9f,u=t*2-1;
                        a.Quad(Tile(t,-.99f,.013f),Tile(t,.99f,.013f),
                            Tile(t+.014f,.99f,.013f),Tile(t+.014f,-.99f,.013f),Vector3.up,Shade(roof,-36));
                        a.Quad(Tile(.01f,u,.017f),Tile(.99f,u,.017f),
                            Tile(.99f,u+.016f,.017f),Tile(.01f,u+.016f,.017f),Vector3.up,Shade(roof,-22));
                    }
                }
                return;
            }
            for (int row = 1; row < 4; row++)
            {
                float t = row / 4f;
                float edgeW = Mathf.Lerp(w, topW, t), edgeD = Mathf.Lerp(d, topD, t);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 across = transverse ? Vector3.forward * edgeD : Vector3.right * edgeW;
                    Vector3 run = transverse ? Vector3.right * edgeW : Vector3.forward * edgeD;
                    Vector3 center = P(b.x,y+rise*t+.014f,b.z) + run*.5f*side;
                    a.Beam(center-across*.47f,center+across*.47f,.031f,.035f,Shade(roof, (row & 1) == 0 ? 8 : -10));
                }
            }
        }

        static void Eaves(Form a, Bay b, float extra, float thickness, uint color)
            => a.Box(b.x,b.Top-.04f,b.z,b.w+extra,thickness,b.d+extra,color);

        static void FlatParapet(Form a, Bay b, uint tile, uint coping, float h = .19f)
        {
            Eaves(a,b,.18f,.13f,tile);
            float top = b.Top+.08f;
            for (int side = -1; side <= 1; side += 2)
            {
                a.Box(b.x,top,b.z+side*b.d*.5f,b.w+.14f,h,.105f,coping);
                a.Box(b.x+side*b.w*.5f,top,b.z,.105f,h,b.d+.09f,coping);
            }
        }

        static void Opening(Form a, Bay b, Pigments p, float x, float street, float width, float height)
        {
            float y = b.floor;
            if (b.kind == TownBuildingKind.Granary)
            {
                y += b.h*.23f; height *= .64f;
            }
            a.Box(x,y,street-.032f,width+.15f,height+.09f,.08f,p.beam);
            a.Box(x,y+.01f,street-.082f,width,height-.008f,.05f,Shade(p.beam,-24));
            a.Box(x,y+height,street-.075f,width+.26f,.095f,.17f,p.trim);
            if (!a.simple)
            {
                for (int j = 1; j <= 2; j++)
                    a.Box(x+width*(j/3f-.5f),y+.03f,street-.111f,.027f,height-.06f,.028f,p.beam);
                a.Box(x+width*.27f,y+height*.48f,street-.12f,.045f,.065f,.038f,p.trim);
            }
        }

        static void Shell(Form a, Bay b, Pigments p, bool framed = false, float batter = 0)
        {
            if (b.Open)
            {
                int bays = b.w > 2.6f ? 3 : 2;
                for (int end = -1; end <= 1; end += 2)
                    for (int i = 0; i < bays; i++)
                        a.Box(b.Left+.09f+(b.w-.18f)*i/(bays-1),b.floor,b.z+end*(b.d*.5f-.06f),
                            .14f,b.h,.14f,p.beam);
                a.Box(b.x,b.floor,b.z,b.w+.08f,.09f,b.d+.07f,p.baseStone);
                if (b.kind == TownBuildingKind.Watchtower)
                {
                    a.Box(b.x,b.floor,b.z+b.d*.5f,b.w,.33f,.10f,p.wall);
                    for (int side = -1; side <= 1; side += 2)
                        a.Box(b.x+side*b.w*.5f,b.floor,b.z,.10f,.33f,b.d,p.wall);
                }
                return;
            }
            if (batter > 0)
                Taper(a,b.x,b.floor,b.z,b.w,b.d,b.h,b.w-batter,b.d-batter,p.wall);
            else a.Box(b.x,b.floor,b.z,b.w,b.h,b.d,p.wall);
            a.Box(b.x,b.floor,b.z,b.w+.08f,.12f,b.d+.08f,p.baseStone);
            Opening(a,b,p,b.x,b.Front,Mathf.Min(.73f,b.w*.35f),b.h*.78f);
            if (framed)
            {
                for (int side = -1; side <= 1; side += 2)
                    for (int end = -1; end <= 1; end += 2)
                        a.Box(b.x+side*(b.w*.5f-.03f),b.floor,b.z+end*(b.d*.5f-.03f),.13f,b.h,.13f,p.beam);
                a.Box(b.x,b.Top-.14f,b.z,b.w+.07f,.135f,b.d+.07f,p.beam);
            }
            if (b.kind == TownBuildingKind.Granary) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = b.x + side*b.w*.34f, winW = Mathf.Min(.68f,b.w*.18f);
                float front = b.Front + batter*.16f;
                a.Box(x,b.floor+b.h*.43f,front-.036f,winW,b.h*.33f,.085f,p.beam);
                a.Box(x,b.floor+b.h*.47f,front-.081f,winW*.79f,b.h*.25f,.038f,Ink);
                if (!a.simple) a.Box(x,b.floor+b.h*.45f,front-.11f,.049f,b.h*.30f,.035f,p.trim);
                if (a.simple && b.kind != TownBuildingKind.Hall) continue;
                float wallX = b.x + side*(b.w*.5f - batter*.18f);
                a.Box(wallX,b.floor+b.h*.45f,b.z,.09f,b.h*.30f,b.d*.27f,p.beam);
                a.Box(wallX+side*.048f,b.floor+b.h*.49f,b.z,.036f,b.h*.22f,b.d*.22f,Ink);
            }
        }

        static void GalleryPosts(Form a, Bay b, Pigments p, float z, int count, float top, bool round)
        {
            float r = Mathf.Min(.13f,b.w*.046f);
            for (int i = 0; i < count; i++)
            {
                float x = b.Left + b.w*(.07f+.86f*i/(count-1f));
                a.Box(x,b.floor,z,r*2.85f,.13f,r*2.85f,p.baseStone);
                if (round) a.Round(x,b.floor+.12f,z,r,r,top-b.floor-.22f,.88f,p.wall,a.simple ? 6 : 10);
                else a.Box(x,b.floor+.12f,z,r*1.68f,top-b.floor-.22f,r*1.68f,p.beam);
                a.Box(x,top-.13f,z,r*3.30f,.15f,r*2.95f,p.trim);
            }
        }

        static void Drum(Form a, Bay b, Pigments p, float wallRatio = 1)
        {
            float rx = b.w*.5f, rz = b.d*.5f, top = b.floor+b.h*wallRatio;
            int sides = a.simple ? 8 : 12;
            if (!b.Open)
            {
                a.Round(b.x,b.floor,b.z,rx,rz,top-b.floor,1,p.wall,sides);
                a.Round(b.x,b.floor+.08f,b.z,rx+.015f,rz+.015f,.095f,1,p.baseStone,sides);
                Opening(a,b,p,b.x,b.Front,Mathf.Min(.68f,b.w*.33f),b.h*wallRatio*.77f);
            }
            else
            {
                for (int i = 0; i < 8; i++)
                {
                    float t = Mathf.PI*.25f*(i+.5f);
                    a.Box(b.x+rx*.90f*Mathf.Cos(t),b.floor,b.z+rz*.90f*Mathf.Sin(t),
                        .12f,top-b.floor,.12f,p.beam);
                }
            }
        }

        static void Cupola(Form a, float x, float y, float z, float rx, float rz, float h, uint roof, uint trim, bool onion = false)
        {
            int n = a.simple ? 8 : 12;
            float shoulder = onion ? 1.15f : .90f;
            a.Round(x,y,z,rx,rz,h*.31f,shoulder,roof,n);
            a.Round(x,y+h*.31f,z,rx*shoulder,rz*shoulder,h*.36f,.66f/shoulder,roof,n);
            a.Round(x,y+h*.67f,z,rx*.66f,rz*.66f,h*.33f,.07f,Shade(roof,5),n);
            a.Round(x,y+h,z,.054f,.054f,.13f,.25f,trim,6);
        }

        static void LogCourses(Form a, Bay b, uint wood)
        {
            if (b.Open) return;
            int courses = a.simple ? 3 : 6;
            for (int i = 0; i < courses; i++)
            {
                float y = b.floor+b.h*(i+.50f)/courses;
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = b.x+side*b.w*.5f;
                    a.Box(x,y,b.z,.09f,.067f,b.d+.17f,Shade(wood,(i&1)==0?4:-8));
                    a.Box(x,y,b.Front-.035f,.17f,.10f,.13f,Shade(wood,20));
                }
            }
        }

        static void HalfTimber(Form a, Bay b, Pigments p)
        {
            if (b.Open) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float left = b.x + side*b.w*.47f, right = b.x + side*b.w*.20f;
                a.Beam(P(left,b.floor+.11f,b.Front-.065f),P(right,b.Top-.13f,b.Front-.065f),
                    .09f,.09f,p.beam);
                a.Beam(P(left,b.Top-.13f,b.Front-.065f),P(right,b.floor+.11f,b.Front-.065f),
                    .09f,.09f,p.beam);
                if (!a.simple)
                    a.Beam(P(b.x+side*b.w*.5f,b.floor+.14f,b.Front),P(b.x+side*b.w*.5f,b.Top-.13f,b.z+b.d*.45f),
                        .11f,.11f,p.beam);
            }
        }

        static void Pavilion(Form a, CultureStyle s, Pigments p, Bay b)
        {
            switch (s)
            {
                case CultureStyle.Japan: Japanese(a,b,p); break;
                case CultureStyle.Manzhou: Manchu(a,b,p); break;
                case CultureStyle.Xizang: Tibetan(a,b,p); break;
                case CultureStyle.Shanhai: MountainPalace(a,b,p); break;
                case CultureStyle.China: ModernChina(a,b,p); break;
                case CultureStyle.Aosong: TreatyWorkshop(a,b,p); break;
                case CultureStyle.Youmu: case CultureStyle.WinterCamp: FeltTent(a,b,p,s == CultureStyle.WinterCamp); break;
                case CultureStyle.India: Indian(a,b,p); break;
                case CultureStyle.Arab: Arabian(a,b,p); break;
                case CultureStyle.Kosher: HillTerrace(a,b,p); break;
                case CultureStyle.Persepolis: Persian(a,b,p); break;
                case CultureStyle.Egypt: Egyptian(a,b,p); break;
                case CultureStyle.Swahili: CoralHouse(a,b,p); break;
                case CultureStyle.Bantu: Roundhouse(a,b,p); break;
                case CultureStyle.Zulu: GrassDome(a,b,p); break;
                case CultureStyle.Ojibwe: BarkLodge(a,b,p); break;
                case CultureStyle.Aztec: HighlandPlaza(a,b,p); break;
                case CultureStyle.Roma: Roman(a,b,p); break;
                case CultureStyle.Germanic: TimberHall(a,b,p); break;
                case CultureStyle.Viking: TurfHall(a,b,p); break;
                case CultureStyle.Slavonic: LogHouse(a,b,p); break;
                case CultureStyle.Frankish: FrankishCourt(a,b,p); break;
                case CultureStyle.Western: StoneGuild(a,b,p); break;
                case CultureStyle.Emperor: ImperialHall(a,b,p); break;
                case CultureStyle.ElfFancy: LeafHall(a,b,p); break;
                case CultureStyle.Corporate: GlassOffice(a,b,p); break;
                default:
                    Shell(a,b,p,true);
                    Pitched(a,b,b.w+.29f,b.d+.28f,b.Top,.60f,.83f,p.roof,p.beam);
                    break;
            }
        }

        static void Japanese(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,true);
            a.Box(b.x,b.floor,b.Front-.18f,b.w+.24f,.12f,.49f,p.beam);
            if (!b.Open && b.kind != TownBuildingKind.Granary)
                for (int i=-1; i<=1; i+=2)
                {
                    float x = b.x+i*b.w*.33f;
                    a.Box(x,b.floor+b.h*.32f,b.Front-.098f,b.w*.20f,b.h*.48f,.045f,p.wall);
                    int slats = a.simple ? 2 : 4;
                    for (int k=0; k<=slats; k++)
                        a.Box(x+b.w*(k/(float)slats-.5f)*.20f,b.floor+b.h*.32f,b.Front-.124f,.032f,b.h*.48f,.028f,p.beam);
                    a.Box(x,b.floor+b.h*.54f,b.Front-.13f,b.w*.20f,.036f,.03f,p.beam);
                }
            float w = b.w+.57f, d = b.d+.56f;
            // Irimoya: wide lower hips meet a short vertical gable under the upper ridge.
            Taper(a,b.x,b.Top-.06f,b.z,w,d,.43f,w*.69f,d*.54f,p.roof);
            a.Box(b.x,b.Top+.36f,b.z,w*.68f,.15f,d*.54f,p.wall);
            Pitched(a,b,w*.76f,d*.66f,b.Top+.50f,.39f,.94f,p.roof,p.beam);
            for (int side=-1; side<=1; side+=2)
                a.Box(b.x+side*w*.34f,b.Top+.84f,b.z,.10f,.19f,.16f,p.trim);
        }

        static void Manchu(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,true);
            LogCourses(a,b,p.beam);
            Pitched(a,b,b.w+.38f,b.d+.40f,b.Top-.02f,.72f,.98f,p.roof,p.beam);
            // The kang exhaust leaves the wall before it rises above the side gable.
            float x = b.Right+.16f, z = b.z+b.d*.22f;
            a.Box(x,b.floor,z,.33f,.27f,.37f,p.baseStone);
            a.Box(x,b.floor+.23f,z,.23f,b.h+.55f,.26f,p.beam);
            a.Box(x,b.Top+.72f,z,.32f,.09f,.32f,p.baseStone);
            if (!a.simple) a.Box(x,b.Top+.81f,z,.14f,.012f,.15f,Ink);
        }

        static void Tibetan(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,false,.22f);
            a.Box(b.x,b.Top-.21f,b.z,b.w+.035f,.17f,b.d+.035f,p.trim);
            FlatParapet(a,b,p.beam,p.wall,.21f);
            for (int ix=-1; ix<=1; ix+=2)
                for (int iz=-1; iz<=1; iz+=2)
                {
                    float x=b.x+ix*(b.w*.5f-.15f), z=b.z+iz*(b.d*.5f-.14f);
                    a.Box(x,b.Top+.11f,z,.23f,.35f,.22f,p.wall);
                    a.Box(x,b.Top+.42f,z,.25f,.075f,.24f,p.trim);
                    if (b.Civic) a.Box(x,b.Top+.485f,z,.046f,.31f,.047f,p.beam);
                }
            if (b.kind == TownBuildingKind.Hall)
            {
                a.Box(b.x,b.Top+.11f,b.z,b.w*.47f,.53f,b.d*.50f,p.trim);
                a.Box(b.x,b.Top+.62f,b.z,b.w*.51f,.13f,b.d*.56f,p.wall);
            }
        }

        static void MountainPalace(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,true);
            Roof(a,new RoofShape(b.x,b.z,b.w*.56f+.09f,b.d*.56f+.11f,b.Top,.75f,.43f,.36f),p.roof,p.trim);
            for (int side=-1; side<=1; side+=2)
            {
                Vector3 baseTip=P(b.x+side*b.w*.28f,b.Top+.72f,b.z);
                Vector3 elbow=baseTip+P(side*.24f,.33f,0);
                a.Beam(baseTip,elbow,.13f,.14f,p.trim);
                a.Beam(elbow,elbow+P(side*.015f,.22f,-.09f),.085f,.087f,p.trim);
            }
            if (b.Civic)
            {
                a.Round(b.x,b.Top+.63f,b.z,.26f,.26f,.43f,.43f,p.beam,6);
                a.Round(b.x,b.Top+1.06f,b.z,.12f,.12f,.26f,0,p.trim,6);
            }
        }

        static void ModernChina(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            FlatParapet(a,b,p.beam,p.wall,.12f);
            float x=b.x-b.w*.20f, z=b.z+b.d*.19f;
            a.Box(x,b.Top+.10f,z,b.w*.40f,.33f,b.d*.42f,p.wall);
            a.Box(x,b.Top+.42f,z,b.w*.42f,.085f,b.d*.45f,p.roof);
            float width=b.w*.82f;
            a.Box(b.x,b.floor+b.h*.71f,b.Front-.22f,width,.12f,.55f,p.roof);
            a.Box(b.x,b.floor+b.h*.70f,b.Front-.51f,width,.095f,.056f,p.trim);
            if (!b.Open)
                for (int i=0; i<(b.Civic?5:3); i++)
                {
                    int count=b.Civic?5:3;
                    float win=b.Left+b.w*(.10f+.80f*i/(count-1f));
                    a.Box(win,b.floor+b.h*.80f,b.Front-.047f,b.w*.10f,.18f,.076f,0x6c8289);
                }
        }

        static void TreatyWorkshop(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            // North lights in the factory roof: a glazed vertical face and a long metal slope.
            int bays = b.w > 2.4f ? 3 : 2;
            float step=(b.w+.20f)/bays, z=b.z, d=b.d+.26f;
            for (int i=0; i<bays; i++)
            {
                float l=b.x-bays*step*.5f+i*step, r=l+step, y=b.Top, high=y+.50f;
                Vector3 lf=P(l,y,z-d*.5f), rf=P(r,high,z-d*.5f), rear=Vector3.forward*d;
                a.Quad(lf,rf,rf+rear,lf+rear,Vector3.up,p.roof);
                a.Quad(rf,rf+rear,P(r,y,z+d*.5f),P(r,y,z-d*.5f),Vector3.right,0x82a5a6);
                a.Tri(lf,rf,P(r,y,z-d*.5f),Vector3.back,p.wall);
                a.Tri(lf+rear,rf+rear,P(r,y,z+d*.5f),Vector3.forward,p.wall);
                a.Beam(rf,rf+rear,.065f,.063f,p.beam);
            }
            float x=b.Left+.18f, flueZ=b.z+b.d*.30f;
            a.Round(x,b.Top,flueZ,.14f,.14f,.83f,.77f,p.wall,8);
            a.Round(x,b.Top+.81f,flueZ,.13f,.13f,.11f,1,p.beam,8);
        }

        static void FeltTent(Form a, Bay b, Pigments p, bool winter,float rise=.49f,float opening=.28f)
        {
            float wallH=b.h*(winter?.66f:.75f), y=b.floor+wallH, rx=b.w*.54f, rz=b.d*.55f;
            int n=a.simple?8:16;
            Drum(a,b,p,winter?.66f:.75f);
            if (!b.Open)
                for (int i=1; i<=2; i++)
                    a.Round(b.x,b.floor+wallH*i*.35f,b.z,b.w*.507f,b.d*.509f,.05f,1,p.beam,n);
            a.Round(b.x,y-.035f,b.z,rx,rz,.13f,.96f,p.roof,n);
            float top=y+.09f+rise;
            a.Round(b.x,y+.09f,b.z,rx*.96f,rz*.96f,rise,opening/.96f,p.roof,n);
            a.Round(b.x,top,b.z,rx*opening,rz*opening,.08f,.91f,p.trim,n);
            a.Round(b.x,top+.08f,b.z,rx*opening*.732f,rz*opening*.732f,.016f,1,Ink,n);
            for (int i=0; i<(a.simple?4:8); i++)
            {
                float angle=Mathf.PI*2f*(i+.5f)/(a.simple?4:8);
                Vector3 end=P(Mathf.Cos(angle)*rx,0,Mathf.Sin(angle)*rz);
                a.Beam(P(b.x,y+.106f,b.z)+end*.96f,P(b.x,top+.013f,b.z)+end*opening,.035f,.039f,p.beam);
            }
            if (winter)
            {
                // A banked windbreak shelters the low entrance, with a stovepipe at the rear.
                for (int side=-1; side<=1; side+=2)
                    a.Box(b.x+side*b.w*.39f,b.floor,b.Front-.06f,b.w*.28f,.39f,.28f,p.baseStone);
                a.Box(b.x+b.w*.22f,y+.24f,b.z+.17f,.13f,.88f,.15f,p.beam);
            }
        }

        static void Indian(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            Eaves(a,b,.42f,.14f,p.beam);
            GalleryPosts(a,b,p,b.Front-.25f,b.Civic?4:2,b.Top,true);
            if (b.Civic || b.kind==TownBuildingKind.Market)
            {
                Taper(a,b.x,b.Top+.10f,b.z,b.w+.39f,b.d+.39f,.31f,b.w*.70f,b.d*.72f,p.roof);
                float r=Mathf.Min(b.w*.21f,.73f);
                for (int side=-1; side<=1; side+=2)
                {
                    float x=b.x+side*b.w*.28f;
                    for (int ix=-1; ix<=1; ix+=2)
                        for (int iz=-1; iz<=1; iz+=2)
                            a.Box(x+ix*r*.57f,b.Top+.36f,b.z+iz*r*.51f,.09f,.34f,.09f,p.beam);
                    a.Box(x,b.Top+.67f,b.z,r*1.54f,.08f,r*1.37f,p.trim);
                    Cupola(a,x,b.Top+.74f,b.z,r*.78f,r*.71f,.40f,p.roof,p.trim);
                }
            }
            else
            {
                Pitched(a,b,b.w+.47f,b.d+.47f,b.Top+.09f,.51f,.58f,p.roof,p.trim);
                a.Box(b.x,b.floor+b.h*.77f,b.Front-.22f,b.w*.76f,.12f,.53f,p.beam);
            }
        }

        static void Arabian(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            FlatParapet(a,b,p.wall,p.wall,.21f);
            // Raised wind scoop has shaded openings on opposing sides.
            float windX=b.x+b.w*.29f, windZ=b.z+b.d*.18f;
            a.Box(windX,b.Top+.08f,windZ,.41f,.64f,.42f,p.wall);
            a.Box(windX,b.Top+.43f,windZ-.212f,.25f,.21f,.032f,p.beam);
            a.Box(windX,b.Top+.44f,windZ+.212f,.23f,.19f,.032f,p.beam);
            a.Box(windX,b.Top+.72f,windZ,.49f,.08f,.50f,p.wall);
            if (b.Civic || b.kind==TownBuildingKind.Market)
            {
                float r=Mathf.Min(b.w*.33f,b.d*.40f);
                a.Round(b.x-b.w*.13f,b.Top+.10f,b.z,r,r,.22f,.94f,p.wall);
                Cupola(a,b.x-b.w*.13f,b.Top+.32f,b.z,r*.94f,r*.94f,r*.87f,p.roof,p.trim);
            }
            if (!b.Open) KilnMouth(a,b.x,b.floor+b.h*.50f,b.Front-.12f,Mathf.Min(.31f,b.w*.16f),Shade(p.beam,-20));
        }

        static void HillTerrace(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            FlatParapet(a,b,p.roof,p.wall,.17f);
            float x=b.x-b.w*.20f, z=b.z+b.d*.18f;
            a.Box(x,b.Top+.11f,z,b.w*.52f,.46f,b.d*.53f,p.wall);
            a.Box(x,b.Top+.55f,z,b.w*.55f,.10f,b.d*.57f,p.roof);
            for (int side=-1; side<=1; side+=2)
                a.Box(b.x+side*b.w*.32f,b.floor,b.Front-.27f,.10f,b.h*.77f,.11f,p.beam);
            LeanTo(a,b.x,b.Front-.44f,b.Front+.02f,b.w*.76f,b.floor+b.h*.73f,b.floor+b.h*.91f,p.trim);
            if (!a.simple && !b.Open)
                for (int j=0;j<3;j++)
                    a.Box(b.Right+.019f,b.floor+.19f+j*.24f,b.z+((j&1)-.5f)*b.d*.25f,
                        .055f,.057f,b.d*.26f,Shade(p.wall,-23));
        }

        static void Persian(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            // The projecting portico sits on paired, forked capitals.
            float front=b.Front-.34f;
            int cols=b.kind==TownBuildingKind.Hall?6:(b.w>2.4f?4:2);
            GalleryPosts(a,b,p,front,cols,b.Top,true);
            for (int i=0;i<cols;i++)
            {
                float x=b.Left+b.w*(.07f+.86f*i/(cols-1f));
                for (int side=-1;side<=1;side+=2)
                    a.Box(x+side*.11f,b.Top-.045f,front,.105f,.15f,.14f,p.trim);
            }
            a.Box(b.x,b.Top+.08f,b.z-.18f,b.w+.38f,.14f,b.d+.72f,p.beam);
            a.Box(b.x,b.Top+.21f,b.z-.18f,b.w+.46f,.09f,b.d+.78f,p.roof);
            if (b.Civic)
            {
                a.Box(b.x,b.Top+.30f,b.z+.08f,b.w*.61f,.32f,b.d*.54f,p.wall);
                a.Box(b.x,b.Top+.60f,b.z+.08f,b.w*.69f,.13f,b.d*.63f,p.roof);
            }
        }

        static void Egyptian(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,false,.15f);
            FlatParapet(a,b,p.roof,p.wall,.13f);
            if (b.Civic)
            {
                for (int side=-1;side<=1;side+=2)
                {
                    float x=b.x+side*b.w*.32f, z=b.Front-.09f;
                    Taper(a,x,b.floor,z,b.w*.36f,.61f,b.h+.44f,b.w*.29f,.42f,p.wall);
                    a.Box(x,b.Top+.40f,z,b.w*.32f,.15f,.48f,p.roof);
                    a.Box(x,b.Top+.29f,z-.224f,b.w*.27f,.07f,.046f,p.trim);
                }
            }
            else
            {
                LeanTo(a,b.x,b.Front-.39f,b.Front+.04f,b.w*.87f,b.floor+b.h*.70f,b.floor+b.h*.94f,Reed);
                for (int side=-1;side<=1;side+=2)
                    a.Box(b.x+side*b.w*.38f,b.floor,b.Front-.36f,.09f,b.h*.72f,.09f,p.beam);
            }
        }

        static void CoralHouse(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            FlatParapet(a,b,p.wall,p.wall,.25f);
            float front=b.Front-.38f;
            GalleryPosts(a,b,p,front,b.Civic?4:2,b.Top-.20f,false);
            a.Box(b.x,b.Top-.25f,front,b.w+.09f,.13f,.14f,p.beam);
            int rafters=a.simple?4:8;
            for (int i=0;i<rafters;i++)
                a.Box(b.Left+b.w*i/(rafters-1f),b.Top-.14f,b.Front-.19f,.08f,.10f,.70f,p.beam);
            float width=b.w*(b.Open?.90f:.64f);
            Taper(a,b.x,b.Top-.04f,b.Front-.20f,width,.72f,.32f,width*.72f,0,p.roof);
            if (!b.Open)
            {
                float w=Mathf.Min(.83f,b.w*.40f);
                for(int side=-1;side<=1;side+=2)
                    a.Box(b.x+side*w*.54f,b.floor+.02f,b.Front-.128f,.085f,b.h*.81f,.10f,p.beam);
                a.Box(b.x,b.floor+b.h*.81f,b.Front-.12f,w+.20f,.15f,.13f,p.beam);
            }
        }

        static void Roundhouse(Form a, Bay b, Pigments p,float rise=1.1f,float shoulder=.59f)
        {
            Drum(a,b,p,.79f);
            float rx=b.w*.57f, rz=b.d*.59f, y=b.floor+b.h*.79f;
            int n=a.simple?8:12;
            a.Round(b.x,y-.09f,b.z,rx,rz,.14f,.98f,Shade(p.roof,-16),n);
            a.Round(b.x,y+.05f,b.z,rx*.98f,rz*.98f,rise*.5f,shoulder/.98f,p.roof,n);
            a.Round(b.x,y+.05f+rise*.5f,b.z,rx*shoulder,rz*shoulder,rise*.5f,.053f/shoulder,Shade(p.roof,6),n);
            a.Round(b.x,y+.04f+rise,b.z,rx*.064f,rz*.065f,.15f,.55f,p.beam,n);
            if (!b.Open) a.Round(b.x,b.floor+b.h*.53f,b.z,b.w*.507f,b.d*.507f,.085f,1,p.trim,n);
            if (!a.simple)
                for(int i=0;i<n;i++)
                {
                    float t=i*Mathf.PI*2/n;
                    Vector3 ray=P(Mathf.Cos(t)*rx,0,Mathf.Sin(t)*rz);
                    a.Beam(P(b.x,y+.06f,b.z)+ray*.98f,P(b.x,y+.06f+rise*.5f,b.z)+ray*shoulder,.035f,.039f,Shade(p.roof,-12));
                }
        }

        static void GrassDome(Form a, Bay b, Pigments p,float rise=1,int bands=0)
        {
            float rx=b.w*.54f, rz=b.d*.56f, y=b.floor, h=b.h+.47f;
            int n=a.simple?8:16;
            if (b.Open) { Drum(a,b,p,.49f); y+=b.h*.49f; h-=b.h*.48f; }
            float portalH=h;
            h*=rise;
            a.Round(b.x,y,b.z,rx,rz,h*.32f,.98f,p.roof,n);
            for(int i=0;i<bands;i++)
            {
                float f=(i+1f)/(bands+1f);
                float radius=.99f-.196f*f;
                a.Round(b.x,y+h*(.32f+f*.34f),b.z,rx*radius,rz*radius,.031f,.99f,
                    i%2==0?p.trim:p.beam,n);
            }
            a.Round(b.x,y+h*.32f,b.z,rx*.98f,rz*.98f,h*.34f,.80f,p.roof,n);
            a.Round(b.x,y+h*.66f,b.z,rx*.784f,rz*.784f,h*.24f,.60f,Shade(p.roof,5),n);
            a.Round(b.x,y+h*.90f,b.z,rx*.47f,rz*.47f,h*.10f,.05f,p.roof,n);
            a.Round(b.x,y+h*.32f,b.z,rx*.99f,rz*.99f,.043f,.99f,p.beam,n);
            a.Round(b.x,y+h*.66f,b.z,rx*.80f,rz*.80f,.043f,.98f,p.beam,n);
            if(!a.simple)
            {
                // The ties follow the actual courses, including the change
                // of slope below the smoke vent. Economise on the small huts.
                bool hall=b.kind==TownBuildingKind.Hall;
                float gauge=hall?.038f:.022f;
                for(int i=0;i<n;i+=hall?1:2)
                {
                    float t=i*(2*Mathf.PI/n);
                    Vector3 At(float r,float v)=>P(b.x+rx*r*Mathf.Cos(t),y+v*h,b.z+rz*r*Mathf.Sin(t));
                    a.Beam(At(1.003f,.024f),At(.986f,.319f),gauge,gauge,p.beam);
                    a.Beam(At(.986f,.319f),At(.792f,.658f),gauge,gauge,Shade(p.roof,-32));
                    a.Beam(At(.792f,.658f),At(.476f,.9f),gauge,gauge,Shade(p.roof,-27));
                    a.Beam(At(.476f,.9f),At(.119f,.984f),gauge,gauge,Shade(p.roof,-21));
                    if(!hall)continue;
                    float u=(i+1)*(2*Mathf.PI/n);
                    var next=P(b.x+rx*.998f*Mathf.Cos(u),y+h*.224f,b.z+rz*.998f*Mathf.Sin(u));
                    var here=At(.998f,.224f);
                    var low=(next+here)*.5f-Vector3.up*(.091f*h);
                    a.Beam(here,low,.045f,.047f,p.trim);
                    a.Beam(low,next,.045f,.047f,p.trim);
                }
                a.Round(b.x,y+h*.975f,b.z,rx*.151f,rz*.151f,.069f,.82f,p.beam,n);
                a.Round(b.x,y+h*.975f+.068f,b.z,rx*.095f,rz*.095f,.021f,1,Ink,n);
                if(hall)
                {
                    a.Round(b.x,y+.028f,b.z,rx*1.008f,rz*1.008f,.089f,.999f,p.beam,n);
                    a.Round(b.x,y+h*.484f,b.z,rx*.91f,rz*.91f,.051f,.988f,p.trim,n);
                }
            }
            if (!b.Open)
            {
                float w=Mathf.Min(.71f,b.w*.37f);
                a.Round(b.x,y,b.Front-.07f,w*.62f,.29f,portalH*.31f,.85f,p.wall,8);
                if(!a.simple)
                {
                    // Back the dark arch with a solid timber portal, so it
                    // cannot float in front of a tapered entrance at an angle.
                    float z=b.Front-.285f;
                    float top=Mathf.Max(.19f+w*.35f,portalH*.297f);
                    a.Box(b.x,y,z,w*.93f,top,.153f,p.beam);
                    a.Box(b.x,y+top,z,w*1.063f,.051f,.221f,p.trim);
                    for(int sign=-1;sign<=1;sign+=2)
                        a.Box(b.x+sign*w*.416f,y,z-.076f,.056f,top,.051f,p.trim);
                }
                KilnMouth(a,b.x,y+.015f,b.Front-.363f,w*.35f,Ink);
            }
        }

        static void BarkLodge(Form a, Bay b, Pigments p,float rise=1,int extraHoops=0)
        {
            // Birch bark panels wrap a bent-pole barrel. Both ends are visible from above.
            int segments=a.simple?6:10, hoops=(a.simple?3:6)+extraHoops;
            float rx=b.w*.53f, d=b.d*1.09f, height=b.h+.39f, knee=b.floor+(b.Open?.55f:.12f);
            height-=knee-b.floor;
            height*=rise;
            Vector3 At(float t,float z) => P(b.x+rx*Mathf.Cos(t),knee+height*Mathf.Sin(t),z);
            float front=b.z-d*.5f, back=b.z+d*.5f;
            for(int j=0;j<segments;j++)
            {
                float t=Mathf.PI*j/segments, next=Mathf.PI*(j+1)/segments;
                Vector3 f=At(t,front), g=At(next,front), rear=Vector3.forward*d;
                uint bark=Shade(p.roof,j%3*5-4);
                a.Quad(f,g,g+rear,f+rear,P(Mathf.Cos((t+next)*.5f),1,0),bark);
                if (!b.Open)
                {
                    a.Tri(P(b.x,knee,front),g,f,Vector3.back,p.wall);
                    a.Tri(P(b.x,knee,back),f+rear,g+rear,Vector3.forward,p.wall);
                }
                for(int i=0;i<hoops;i++)
                {
                    float z=Mathf.Lerp(front,back,i/(hoops-1f));
                    a.Beam(At(t,z),At(next,z),.047f,.058f,p.beam);
                }
            }
            for(int side=-1;side<=1;side+=2)
                for(int end=-1;end<=1;end+=2)
                    a.Box(b.x+side*rx,b.floor,b.z+end*d*.48f,.10f,knee-b.floor+.05f,.13f,p.beam);
            if (!b.Open) Opening(a,b,p,b.x,front,Mathf.Min(.62f,b.w*.30f),b.h*.67f);
            a.Box(b.x,knee+height-.03f,b.z,.22f,.055f,d*.34f,Shade(p.beam,-14));
        }

        static void HighlandPlaza(Form a, Bay b, Pigments p)
        {
            if (b.Civic)
            {
                int steps=b.kind==TownBuildingKind.Hall?3:2;
                float h=b.h*.57f/steps;
                for(int i=0;i<steps;i++)
                {
                    float w=b.w*(1-.12f*i),d=b.d*(1-.13f*i);
                    Taper(a,b.x,b.floor+i*h,b.z,w,d,h*.74f,w*.93f,d*.92f,p.baseStone);
                    a.Box(b.x,b.floor+i*h+h*.73f,b.z,w*.96f,h*.28f,d*.97f,p.wall);
                }
                float floor=b.floor+steps*h;
                Bay chamber=new Bay(b.kind,b.x,floor,b.z,b.w*.58f,b.d*.61f,b.h*.45f);
                Shell(a,chamber,p);
                a.Box(b.x,b.Top,b.z,chamber.w+.14f,.22f,chamber.d+.15f,p.trim);
                a.Box(b.x,b.Top+.21f,b.z,chamber.w*.92f,.14f,chamber.d*.95f,p.wall);
                for(int i=0;i<4;i++)
                {
                    float z=b.Front-.12f+.13f*i;
                    a.Box(b.x,b.floor,z,b.w*.24f,h*steps*(i+1)/4,.15f,p.wall);
                }
            }
            else
            {
                Shell(a,b,p,true);
                a.Box(b.x,b.floor,b.z,b.w+.23f,.18f,b.d+.23f,p.baseStone);
                Pitched(a,b,b.w+.44f,b.d+.44f,b.Top,.81f,.46f,p.roof,p.beam);
                a.Box(b.x,b.Top-.14f,b.Front-.045f,b.w*.96f,.10f,.10f,p.trim);
            }
        }

        static void Roman(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            int count=b.kind==TownBuildingKind.Hall?6:(b.w>2.3f?4:2);
            float front=b.Front-.35f;
            GalleryPosts(a,b,p,front,count,b.Top,true);
            a.Box(b.x,b.Top-.07f,front,b.w+.25f,.15f,.25f,p.wall);
            // The portico pediment faces the street; the clay ridge runs back into the lot.
            Bay temple=new Bay(b.kind,b.x,b.floor,b.z-.10f,b.w,b.d,b.h);
            Pitched(a,temple,b.w+.37f,b.d+.73f,b.Top+.07f,.57f,1,p.roof,p.wall,true);
            float z=temple.z-(b.d+.73f)*.5f-.017f;
            a.Tri(P(b.x-b.w*.46f,b.Top+.14f,z),P(b.x+b.w*.46f,b.Top+.14f,z),P(b.x,b.Top+.55f,z),
                Vector3.back,p.wall);
            if (!a.simple)
                for(int i=0;i<count*2;i++)
                    a.Box(b.Left+b.w*i/(count*2-1f),b.Top-.07f,z,.064f,.085f,.06f,p.beam);
        }

        internal static bool IsGuildHall(Mesh mesh,bool simplified) => ReferenceEquals(mesh,
            buildings[PrototypeIndex(CultureStyle.Germanic,TownBuildingKind.Hall,0)*2+(simplified?1:0)]);

        static void TimberHall(Form a, Bay b, Pigments p)
        {
            if(b.kind==TownBuildingKind.Hall)GuildHallBays(a,b,p);
            else
            {
                Shell(a,b,p,true);
                HalfTimber(a,b,p);
            }
            Pitched(a,b,b.w+.28f,b.d+.36f,b.Top,.88f,.96f,p.roof,p.beam,true,b.kind==TownBuildingKind.Hall);
            if(b.kind==TownBuildingKind.Hall)return;
            Vector3 crest=P(b.x,b.Top+.84f,b.Front-.19f);
            for(int side=-1;side<=1;side+=2)
                a.Beam(P(b.x+side*b.w*.5f,b.Top+.025f,crest.z),crest,.105f,.11f,p.beam);
            a.Beam(P(b.x,b.Top,crest.z),crest,.10f,.10f,p.beam);
        }

        // The public hall often faces a second street across its courtyard.
        // Carry the timber frame and tall leaded glazing around all four sides.
        static void GuildHallBays(Form a,Bay b,Pigments p)
        {
            a.Box(b.x,b.floor,b.z,b.w,b.h,b.d,p.wall);
            a.Box(b.x,b.floor,b.z,b.w+.09f,.215f,b.d+.09f,p.baseStone);
            a.Box(b.x,b.Top-.144f,b.z,b.w+.082f,.144f,b.d+.082f,p.beam);
            for(int face=0;face<4;face++)
            {
                bool side=face>=2;
                int sign=(face&1)==0?-1:1;
                float span=side?b.d:b.w;
                int bays=side?3:5;
                float step=span/bays;
                var wall=side?new ShopWall(a,b.x+sign*b.w*.5f,b.z,sign,true):
                    new ShopWall(a,b.x,b.z+sign*b.d*.5f,sign);
                wall.Panel(0,b.floor+.525f,span,.075f,.027f,p.beam);
                for(int i=0;i<=bays;i++)
                    wall.Panel((i/(float)bays-.5f)*(span-.083f),b.floor+.215f,.083f,b.h-.36f,.036f,p.beam);
                for(int i=0;i<bays;i++)
                {
                    float x=(i+.5f)*step-span*.5f;
                    if(face==0 && i==2)
                    {
                        Opening(a,b,p,b.x,b.Front,.73f,b.h*.78f);
                        continue;
                    }
                    float width=step*.60f,y=b.floor+.684f;
                    wall.Panel(x,y-.051f,width+.11f,.84f,.019f,p.beam);
                    bool shutter=face==1 && i==0 || face==3 && i==2;
                    wall.Panel(x,y,width,.726f,.028f,shutter?0x76513bu:(i+face)%3==0?0x667979u:0x394f53u);
                    if(!a.simple)
                    {
                        wall.Panel(x,y+.486f,width,.036f,.034f,shutter?p.beam:0xc4ae84u);
                        if(shutter)wall.Panel(x,y+.153f,width,.036f,.034f,p.beam);
                        else wall.Panel(x,y,.037f,.726f,.038f,0xc4ae84);
                        wall.Panel(x,y-.069f,width+.155f,.068f,.051f,0xb7a48a);
                    }
                }
                // Short braces sit below the sill, leaving the glazing clear.
                for(int end=-1;end<=1;end+=2)
                {
                    Vector3 along=side?Vector3.forward:Vector3.right;
                    Vector3 outward=(side?Vector3.right:Vector3.forward)*sign;
                    var lo=P(b.x,b.floor+.202f,b.z)+outward*((side?b.w:b.d)*.5f+.023f)+along*(end*(span*.5f-.08f));
                    var hi=lo-along*(end*step*.44f)+Vector3.up*.325f;
                    var edge=Vector3.up*.075f;
                    a.Quad(lo,hi,hi+edge,lo+edge,outward,p.beam);
                }
                if(side)continue;
                float z=b.z+sign*(b.d*.5f+.188f);
                var gable=new ShopWall(a,b.x,z,sign);
                var peak=P(b.x,b.Top+.81f,z);
                a.Tri(P(b.Left+.18f,b.Top,z),P(b.Right-.18f,b.Top,z),peak,Vector3.forward*sign,0xc5ad86);
                var faceOffset=Vector3.forward*(sign*.018f);
                for(int end=-1;end<=1;end+=2)
                {
                    var foot=P(b.x+end*b.w*.477f,b.Top,z)+faceOffset;
                    var apex=peak+faceOffset;
                    var trim=Vector3.up*.064f;
                    a.Quad(foot,apex,apex+trim,foot+trim,Vector3.forward*sign,p.beam);
                }
                gable.Panel(0,b.Top+.024f,b.w-.21f,.068f,.009f,p.beam);
                for(int i=-2;i<=2;i++)
                {
                    float height=.61f-Mathf.Abs(i)*.16f;
                    gable.Panel(i*.507f,b.Top+.084f,.068f,height,.013f,p.beam);
                }
                if(a.simple)continue;
                for(int i=-1;i<=1;i+=2)
                    for(int j=0;j<3;j++)gable.Panel(i*.245f,b.Top+.19f+j*.083f,.256f,.047f,.011f,0x56483e);
            }
        }

        static void TurfHall(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,true);
            float y=b.Top-.15f,w=b.w+.52f,d=b.d+.45f;
            Taper(a,b.x,y,b.z,w,d,.45f,w*.91f,d*.62f,p.roof);
            Taper(a,b.x,y+.45f,b.z,w*.91f,d*.62f,.32f,w*.79f,.18f,Shade(p.roof,7));
            a.Box(b.x,y+.75f,b.z,w*.85f,.13f,.19f,p.beam);
            for(int side=-1;side<=1;side+=2)
            {
                float x=b.x+side*w*.39f;
                for(int end=-1;end<=1;end+=2)
                    a.Beam(P(x,y+.42f,b.z+end*d*.25f),P(x+side*.19f,y+1.07f,b.z-end*.12f),
                        .103f,.11f,p.beam);
                if (!b.Open)
                    a.Beam(P(b.x+side*b.w*.51f,b.floor,b.Front-.17f),P(b.x+side*b.w*.47f,b.Top-.09f,b.Front+.08f),
                        .15f,.15f,p.beam);
            }
        }

        static void LogHouse(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,true); LogCourses(a,b,p.beam);
            Pitched(a,b,b.w+.46f,b.d+.44f,b.Top,.64f,.84f,p.roof,p.trim);
            if (b.Civic)
            {
                float r=Mathf.Min(b.w*.20f,.49f);
                a.Round(b.x,b.Top+.53f,b.z,r*.70f,r*.70f,.25f,.95f,p.wall,8);
                Cupola(a,b.x,b.Top+.76f,b.z,r,r,.53f,p.roof,p.trim,true);
            }
            else
            {
                float x=b.x+b.w*.26f;
                a.Box(x,b.Top+.12f,b.z+b.d*.19f,.24f,.72f,.27f,p.wall);
                a.Box(x,b.Top+.80f,b.z+b.d*.19f,.31f,.08f,.35f,p.beam);
            }
        }

        static void FrankishCourt(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            Pitched(a,b,b.w+.28f,b.d+.27f,b.Top,.70f,.64f,p.roof,p.beam);
            float radius=Mathf.Min(.32f,b.w*.13f);
            if (b.Civic)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    float x=b.x+side*b.w*.43f,z=b.Front-.07f;
                    a.Round(x,b.floor,z,radius,radius,b.h+.36f,.96f,p.wall,8);
                    a.Round(x,b.Top+.35f,z,radius*1.24f,radius*1.24f,.54f,.045f,p.roof,8);
                }
            }
            else
            {
                float x=b.x-b.w*.24f,z=b.Front+.19f;
                a.Box(x,b.Top+.08f,z,b.w*.29f,.32f,.42f,p.wall);
                Taper(a,x,b.Top+.39f,z,b.w*.34f,.51f,.29f,0,.44f,p.roof);
                a.Box(x,b.Top+.14f,z-.215f,b.w*.14f,.19f,.04f,p.beam);
            }
        }

        static void StoneGuild(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p,true);
            Pitched(a,b,b.w+.42f,b.d+.40f,b.Top,.87f,.91f,p.roof,p.beam);
            // A projecting octagonal stair bay rises out of the street facade.
            float x=b.x+b.w*.30f,z=b.Front-.06f,r=Mathf.Min(.42f,b.w*.17f);
            a.Round(x,b.floor+.20f,z,r,r,b.h+.11f,.92f,p.wall,8);
            a.Round(x,b.Top+.30f,z,r*1.21f,r*1.21f,.63f,.035f,p.roof,8);
            a.Box(x,b.floor+b.h*.58f,z-r*.97f,.10f,.32f,.04f,p.beam);
            if (b.Civic) Banner(a,b.x-b.w*.27f,b.Top-.06f,b.Front-.09f,.29f,.62f,p.trim);
        }

        static void ImperialHall(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            Pitched(a,b,b.w+.13f,b.d+.20f,b.Top,.72f,.88f,p.roof,p.beam,true);
            for(int side=-1;side<=1;side+=2)
            {
                float x=b.x+side*b.w*.45f,z=b.Front-.08f;
                Taper(a,x,b.floor,z,.36f,.51f,b.h*.70f,.24f,.27f,p.beam);
                a.Box(x,b.floor+b.h*.68f,z,.24f,b.h*.49f,.26f,p.wall);
                Taper(a,x,b.Top+b.h*.16f,z,.30f,.31f,.49f,0,0,p.trim);
            }
            float centerZ=b.Front-.10f;
            a.Beam(P(b.x-.30f,b.Top-.20f,centerZ),P(b.x,b.Top+.15f,centerZ),.10f,.11f,p.trim);
            a.Beam(P(b.x,b.Top+.15f,centerZ),P(b.x+.30f,b.Top-.20f,centerZ),.10f,.11f,p.trim);
            if (b.Civic) Banner(a,b.x,b.Top-.12f,centerZ-.08f,.34f,.61f,p.roof);
        }

        static void LeafHall(Form a, Bay b, Pigments p)
        {
            Drum(a,b,p,.78f);
            float rx=b.w*.55f,rz=b.d*.58f,y=b.floor+b.h*.83f;
            // Six overlapping pointed leaves arch from the eaves into a central bud.
            for(int i=0;i<6;i++)
            {
                float t=i*Mathf.PI/3, next=t+Mathf.PI/3, m=(t+next)*.5f;
                Vector3 lo=P(b.x+rx*Mathf.Cos(t),y+.05f,b.z+rz*Mathf.Sin(t));
                Vector3 hi=P(b.x+rx*Mathf.Cos(next),y+.05f,b.z+rz*Mathf.Sin(next));
                Vector3 tip=P(b.x+rx*1.15f*Mathf.Cos(m),y-.13f,b.z+rz*1.15f*Mathf.Sin(m));
                Vector3 fold=P(b.x+rx*.48f*Mathf.Cos(m),y+.46f,b.z+rz*.48f*Mathf.Sin(m));
                Vector3 crown=P(b.x,y+1.05f,b.z);
                a.Tri(lo,tip,fold,Vector3.up,p.roof); a.Tri(tip,hi,fold,Vector3.up,Shade(p.roof,10));
                a.Tri(lo,fold,crown,Vector3.up,Shade(p.roof,-4)); a.Tri(fold,hi,crown,Vector3.up,p.roof);
                a.Beam(P(b.x+rx*.70f*Mathf.Cos(m),b.floor,b.z+rz*.70f*Mathf.Sin(m)),tip,.105f,.12f,p.beam);
                if(!a.simple) a.Beam(tip,fold,.043f,.044f,p.trim);
            }
            a.Round(b.x,y+1.00f,b.z,.09f,.09f,.26f,0,p.trim,6);
        }

        static void GlassOffice(Form a, Bay b, Pigments p)
        {
            Shell(a,b,p);
            float unit=b.w/(b.Civic?6:4);
            if (!b.Open)
            {
                for (int i=0;i<=Mathf.RoundToInt(b.w/unit);i++)
                    a.Box(b.Left+unit*i,b.floor,b.Front-.060f,.063f,b.h,.08f,p.beam);
                a.Box(b.x,b.floor+b.h*.52f,b.z,b.w+.10f,.09f,b.d+.10f,p.trim);
            }
            Eaves(a,b,.29f,.12f,p.beam);
            float x=b.x+b.w*.20f,z=b.z+.12f;
            a.Box(x,b.Top+.08f,z,b.w*.54f,.47f,b.d*.65f,p.wall);
            a.Box(x,b.Top+.53f,z,b.w*.58f,.12f,b.d*.69f,p.beam);
            a.Box(x,b.Top+.65f,z,b.w*.23f,.18f,b.d*.27f,p.roof);
            if (b.Civic) a.Box(x+.11f,b.Top+.81f,z,.046f,.38f,.046f,p.beam);
            a.Box(b.x,b.floor+b.h*.67f,b.Front-.20f,b.w*.57f,.09f,.53f,p.trim);
        }
    }
}
