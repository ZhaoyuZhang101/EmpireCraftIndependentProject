using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal static Mesh CutawayFoundation()
        {
            var f=new Form(true);
            f.Box(0,0,0,1,.4f,1,0xa19683);
            f.Box(0,.4f,0,.95f,.05f,.95f,0x776457);
            for(int s=-1;s<=1;s+=2)
            {
                f.Box(s*.48f,.4f,0,.04f,.6f,1,0xd0b78f);
                f.Box(0,.4f,s*.48f,.92f,.6f,.04f,0xd0b78f);
            }
            return f.Finish("Neighbouring ground floor");
        }

        // Each craft is shared by neighbouring towns that use the same
        // materials. Never build a unique mesh for an individual household.
        internal enum YardCraft : byte { Stone, Timber, Reed, Linen, Felt, Lacquer }

        internal static YardCraft YardCraftOf(string family) => StyleOf(family) switch
        {
            CultureStyle.Huaxia or CultureStyle.Japan or CultureStyle.Manzhou or
                CultureStyle.China or CultureStyle.Shanhai => YardCraft.Lacquer,
            CultureStyle.Arab or CultureStyle.Egypt or CultureStyle.Kosher or
                CultureStyle.India or CultureStyle.Persepolis => YardCraft.Linen,
            CultureStyle.Youmu or CultureStyle.WinterCamp or CultureStyle.Xizang => YardCraft.Felt,
            CultureStyle.Bantu or CultureStyle.Zulu or CultureStyle.Ojibwe or
                CultureStyle.Swahili or CultureStyle.Aztec => YardCraft.Reed,
            CultureStyle.Germanic or CultureStyle.Viking or CultureStyle.Slavonic or
                CultureStyle.Frankish or CultureStyle.ElfFancy => YardCraft.Timber,
            _ => YardCraft.Stone
        };

        // Reuse the land survey, including its occupied doorway and road
        // margins. A substitute must fit the smaller of the two clearances.
        internal static (CityYardKind kind, int era, YardCraft craft, int dye, bool close) YardKey(
            CityYardKind kind, uint variant, int era, YardCraft craft, bool close)
        {
            int dye = (int)(variant >> 7) & 1;
            if (era >= 5)
                return (kind, 5, default, kind == CityYardKind.Bench || kind == CityYardKind.Well ? 0 : dye, close);
            if (era == 0 && kind == CityYardKind.Stall) kind = CityYardKind.Garden;
            if (era < 2 && kind == CityYardKind.Well) kind = CityYardKind.Bench;
            if (era == 2 && kind == CityYardKind.Bench && ((variant >> 13) & 3) == 0)
                kind = CityYardKind.Well;
            if (era == 3 && kind == CityYardKind.Garden && ((variant >> 13) & 3) == 0)
                kind = CityYardKind.Stall;
            if (kind == CityYardKind.Well || kind == CityYardKind.Bench && era == 4) dye = 0;
            return (kind, era, craft, dye, close);
        }

        internal static Mesh YardModel((CityYardKind kind, int era, YardCraft craft, int dye, bool close) key)
        {
            var (kind, era, craft, dye, close) = key;
            if (era >= 5) return ModernYard(kind, dye, close);
            var f = new Form(!close);
            var p = craft switch
            {
                YardCraft.Timber => Palette(CultureStyle.Viking),
                YardCraft.Linen => Palette(CultureStyle.Egypt),
                YardCraft.Felt => Palette(CultureStyle.Youmu),
                YardCraft.Reed => Palette(CultureStyle.Bantu),
                YardCraft.Lacquer => new Pigments(0xead5a1, 0x6e3e2c, 0x45665c, 0xb3452d, 0x877f72),
                _ => Palette(CultureStyle.Roma)
            };
            uint cloth = dye == 0 ? p.trim : craft == YardCraft.Linen ? 0xc55b32u : 0x39687bu;
            uint beam = craft == YardCraft.Linen || craft == YardCraft.Stone ? Timber : p.beam;
            string name;
            switch (kind)
            {
                case CityYardKind.Pots:
                    if (era == 4 && dye == 0)
                    {
                        FreightCases(f, beam, p.trim);
                        name = "Packing cases";
                    }
                    else
                    {
                        YardVessels(f, era, craft, cloth, dye);
                        name = era == 3 && dye == 0 ? "Cooper's barrel" : "Storage jars";
                    }
                    break;
                case CityYardKind.Well when era >= 2:
                    StoneWell(f, craft, p.baseStone, beam);
                    name = "Windlass well";
                    break;
                case CityYardKind.Stall when era >= 1:
                    MarketShelter(f, era, craft, beam, cloth, dye);
                    name = era == 3 ? "Market pushcart" : era == 1 ? "Reed shelter" : "Canvas market";
                    break;
                case CityYardKind.Garden when era >= 1:
                    KitchenGarden(f, era, craft, beam, dye);
                    name = "Kitchen garden";
                    break;
                case CityYardKind.Bench when era == 4:
                    IronSeat(f, p.trim);
                    name = "Iron garden seat";
                    break;
                case CityYardKind.Bench when era == 0 || dye == 0:
                    GrindingStone(f, p.baseStone, beam, era, dye);
                    name = "Grinding stone";
                    break;
                case CityYardKind.Bench:
                    YardLoom(f, beam, cloth, craft, era);
                    name = "Upright loom";
                    break;
                default:
                    DryingFrame(f, beam, cloth, craft, dye);
                    name = "Drying frame";
                    break;
            }
            return f.Finish("Courtyard " + name + " E" + era + " " + craft);
        }


        static void YardVessels(Form f, int era, YardCraft craft, uint cloth, int dye)
        {
            bool barrel = era == 3 && dye == 0;
            bool tall = craft == YardCraft.Linen || craft == YardCraft.Stone;
            bool woven = craft == YardCraft.Reed || craft == YardCraft.Felt;
            int n = f.simple ? 6 : 10;
            uint body = barrel ? LightWood : era < 2 ? Clay : dye == 0 ? 0xb95735u : Shade(cloth, -12);
            float h = barrel ? .76f : tall ? .96f : .8f;
            const float x = -.21f, z = .015f;
            float baseR = barrel ? .247f : tall ? .14f : .19f;
            float neck = barrel ? .247f : tall ? .112f : .167f;
            float widest = barrel ? .27f : .286f;
            f.Round(x, 0, z, baseR, baseR, h * .55f, widest / baseR, body, n);
            f.Round(x, h * .55f, z, widest, widest, h * .34f, neck / widest, body, n);
            f.Round(x, h * .89f, z, neck, neck, h * .11f, 1.06f, barrel ? Timber : Shade(body, 24), n);
            if (!f.simple)
            {
                f.Round(x, h, z, neck * .78f, neck * .78f, .009f, 1, barrel ? LightWood : 0x493426u, n);
                f.Round(x, h * .5f, z, widest + .004f, widest + .004f, .046f, 1,
                    barrel ? Ink : era < 2 ? Reed : Linen, n);
                if (barrel) f.Round(x, .104f, z, .26f, .26f, .046f, 1, Ink, n);
                else if (era >= 2 && !woven)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var grip = P(x, h * .84f, z + s * .249f);
                        f.Beam(P(x, h * .91f, z + s * neck), grip, .044f, .046f, body);
                        f.Beam(grip, P(x, h * .62f, z + s * .221f), .044f, .046f, body);
                    }
            }
            f.Round(.269f, 0, -.14f, .153f, .153f, .375f, 1.3f, woven ? Thatch : 0xb76c42u, n);
            f.Round(.269f, .375f, -.14f, .18f, .18f, .081f, .35f, dye == 0 ? 0xd6a341u : 0x9e5232u, n);
            if (!f.simple)
            {
                f.Round(.223f, 0, .25f, .14f, .14f, .198f, 1.13f, Thatch, 7);
                f.Round(.223f, .198f, .25f, .16f, .16f, .033f, .95f, Reed, 7);
                f.Round(.223f, .231f, .25f, .123f, .123f, .01f, 1, DarkWood, 7);
            }
        }

        static void FreightCases(Form f, uint beam, uint mark)
        {
            for (int i = 0; i < 2; ++i)
            {
                float x = i == 0 ? 0 : -.098f, y = i * .466f;
                float w = i == 0 ? .81f : .561f, d = i == 0 ? .64f : .491f;
                f.Box(x, y, 0, w, .451f, d, i == 0 ? LightWood : 0xb99161u);
                for (int s = -1; s <= 1; s += 2)
                {
                    float side = s * (d * .5f + .014f);
                    f.Box(x + s * w * .375f, y, 0, .055f, .466f, d + .044f, beam);
                    if (f.simple) continue;
                    f.Beam(P(x - .39f * w, y + .04f, side), P(x + .39f * w, y + .405f, side), .052f, .032f, beam);
                    f.Box(x - w * .17f, y + .302f, side, w * .165f, .087f, .046f, mark);
                    f.Box(x + s * w * .5f, y + .31f, 0, .032f, .061f, .177f, DarkWood);
                }
            }
        }

        static void DryingFrame(Form f, uint beam, uint cloth, YardCraft craft, int dye)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                f.Beam(P(.672f*s, 0, -.45f), P(.672f*s, 1.51f, .08f), .081f, .085f, beam);
                f.Beam(P(.672f*s, 0, .45f), P(.672f*s, 1.51f, -.08f), .081f, .085f, beam);
                if (!f.simple) f.Box(.672f*s, 1.295f, 0, .116f, .071f, .156f, Reed);
            }
            f.Box(0, 1.314f, 0, 1.75f, .092f, .097f, LightWood);
            f.Box(0, .512f, .251f, 1.537f, .079f, .087f, beam);
            // Bundles of cut stalks or hides hang between the two trestles.
            bool stalks = craft == YardCraft.Reed || craft == YardCraft.Linen || dye == 1;
            int count = stalks ? 5 : 3;
            for (int i = 0; i < count; ++i)
            {
                float x = ((i + .5f) / count - .5f) * 1.25f;
                float bottom = .43f + .087f * ((3 * i + dye) % 4);
                uint tint = Shade(stalks ? 0xd9a642u : 0xbd7646u, (i % 3 - 1) * 14);
                if (stalks)
                {
                    f.Round(x, bottom, .127f, .107f, .134f, 1.34f - bottom, .43f, tint, f.simple ? 4 : 7);
                    if (!f.simple) f.Box(x, 1.27f, .098f, .041f, .102f, .167f, beam);
                }
                else f.Beam(P(x, 1.4f, .02f), P(x, bottom, .35f), .372f, .045f, tint);
                if (!f.simple) f.Box(x, 1.357f, 0, .037f, .031f, .19f, dye == 0 ? Linen : cloth);
            }
        }

        static void GrindingStone(Form f, uint stone, uint beam, int era, int dye)
        {
            // A saddle quern with a separate handstone and a basket of grain.
            float w = era == 0 ? .326f : .369f;
            f.Round(-.219f, 0, .012f, w, .544f, .22f, .875f, stone, f.simple ? 6 : 10);
            f.Round(-.219f, .216f, .021f, w*.616f, .309f, .023f, 1, 0xc69d53, 7);
            f.Beam(P(-.466f, .289f, -.065f), P(.033f, .289f, .063f), .104f, .137f, Shade(stone, -46));
            f.Round(.469f, 0, -.098f, .201f, .201f, .36f, 1.39f, Thatch, 8);
            f.Round(.469f, .36f, -.098f, .245f, .245f, .094f, .32f, dye == 0 ? Gold : Linen, 8);
            if (f.simple) return;
            f.Round(.469f, .316f, -.098f, .287f, .287f, .045f, 1, beam, 8);
            f.Round(.39f, 0, .387f, .106f, .106f, .164f, 1.443f, Clay, 8);
            f.Round(.39f, .164f, .387f, .111f, .111f, .008f, 1, DarkWood, 8);
        }

        static void YardLoom(Form f, uint beam, uint cloth, YardCraft craft, int era)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                f.Beam(P(.64f*s, 0, .316f), P(.64f*s, 1.68f, -.23f), .094f, .095f, beam);
                f.Beam(P(.64f*s, 0, -.504f), P(.64f*s, 1.19f, -.071f), .076f, .083f, beam);
                f.Box(0, .901f + .633f*s, .014f - .207f*s, 1.538f, .095f, .093f, LightWood);
            }
            int bands = f.simple ? 3 : 7;
            Vector3 low = P(0, .259f, .244f), high = P(0, 1.191f, -.056f);
            for (int i = 0; i < bands; ++i)
            {
                bool stripe = i == 1 || i == bands - 2 || !f.simple && i == 3 && craft == YardCraft.Felt;
                f.Beam(Vector3.Lerp(low, high, (float)i / bands), Vector3.Lerp(low, high, (i+1f) / bands),
                    1.091f, .032f, stripe ? Linen : era == 1 ? Thatch : cloth);
            }
            int threads = f.simple ? 4 : 12;
            for (int i = 0; i < threads; ++i)
            {
                float x = ((i + .5f) / threads - .5f) * 1.095f;
                f.Beam(P(x, 1.18f, -.052f), P(x, 1.526f, -.168f), .022f, .023f, Linen);
            }
            f.Box(0, 1.134f, -.01f, 1.293f, .05f, .068f, beam);
        }

        static void KitchenGarden(Form f, int era, YardCraft craft, uint beam, int dye)
        {
            f.Box(0, 0, 0, 2.036f, .178f, 1.596f, 0x65432e);
            for (int s = -1; s <= 1; s += 2)
            {
                f.Box(0, .06f, .809f*s, 2.121f, .196f, .098f, LightWood);
                f.Box(1.028f*s, .06f, 0, .11f, .196f, 1.596f, LightWood);
                if (era >= 2) f.Box(.864f*s, .178f, -.616f, .069f, 1.22f, .064f, beam);
            }
            if (era >= 2)
            {
                f.Box(0, 1.246f, -.616f, 2.03f, .075f, .084f, beam);
                if (!f.simple) for (int i = -2; i <= 2; ++i)
                {
                    float x = i * .361f;
                    f.Beam(P(x - .14f, .254f, -.45f), P(x + .151f, 1.295f, -.631f), .034f, .047f, Reed);
                    f.Round(x + .061f, .74f, -.53f, .175f, .13f, .395f, .516f, 0x528445, 5);
                }
            }
            uint fruit = craft == YardCraft.Linen || dye == 1 ? 0xf0ae39u : 0xca583bu;
            for (int i = 0; i < 3; ++i)
            {
                float z = (i - 1) * .47f;
                uint leaf = (dye + i) % 2 == 0 ? 0x517c3au : 0x849f48u;
                if (f.simple) f.Box(0, .168f, z, 1.826f, .31f, .368f, leaf);
                else for (int j = 0; j < 4; ++j)
                {
                    float x = (j - 1.5f) * .466f;
                    float h = .223f + .058f * ((j + 3 * i + dye) % 4);
                    f.Round(x, .166f, z, .211f, .202f, h, .613f, leaf, 5);
                    if ((i + j) % 3 == 0) f.Round(x, .157f + h, z, .087f, .092f, .098f, .733f, fruit, 5);
                }
            }
        }

        static void StoneWell(Form f, YardCraft craft, uint stone, uint beam)
        {
            // Open coping stones around a recessed water surface. The two
            // posts carry a windlass and a suspended wooden bucket.
            bool squared = craft == YardCraft.Lacquer || craft == YardCraft.Timber;
            int n = squared ? 8 : f.simple ? 8 : 12;
            f.Round(0, 0, 0, .85f, .85f, .163f, .98f, Shade(stone, -22), n);
            f.Round(0, .15f, 0, .693f, .693f, .46f, 1, stone, n);
            f.Round(0, .607f, 0, .57f, .57f, .017f, 1, 0x28555a, n);
            for (int i = 0; i < n; ++i)
            {
                Vector3 Ring(int tick, float r)
                {
                    float t = (tick % n) * (Mathf.PI * 2 / n);
                    return P(Mathf.Cos(t) * r, .603f, Mathf.Sin(t) * r);
                }
                var a = Ring(i, .731f); var b = Ring(i+1, .731f);
                var c = Ring(i+1, .491f); var d = Ring(i, .491f);
                var up = Vector3.up * .207f;
                var outwards = (a + b) * .5f - P(0, .603f, 0);
                uint face = Shade(stone, i % 2 == 0 ? 26 : 6);
                f.Quad(a, b, b+up, a+up, outwards, face);
                f.Quad(a+up, b+up, c+up, d+up, Vector3.up, Shade(face, 10));
                f.Quad(d, d+up, c+up, c, -outwards, Shade(face, -34));
            }
            for (int s = -1; s <= 1; s += 2)
            {
                f.Box(.773f*s, .12f, 0, .123f, 1.969f, .155f, beam);
                if (!f.simple) f.Box(.773f*s, .132f, 0, .196f, .236f, .216f, stone);
                if (squared)
                    f.Beam(P(.618f*s, 2.108f, 0), P(.94f*s, 2.205f, 0), .132f, .17f, beam);
            }
            f.Box(0, 2.017f, 0, 1.815f, .151f, .178f, beam);
            f.Box(0, 1.728f, 0, 1.803f, .094f, .095f, LightWood);
            f.Box(.046f, 1.132f, .072f, .028f, .612f, .03f, Thatch);
            f.Round(.046f, .897f, .072f, .143f, .143f, .254f, 1.22f, LightWood, 7);
            if (f.simple) return;
            f.Round(.046f, 1.151f, .072f, .144f, .144f, .014f, 1, DarkWood, 7);
            f.Box(.07f, 1.645f, 0, .257f, .161f, .161f, Thatch);
            f.Box(.89f, 1.484f, 0, .064f, .286f, .066f, beam);
            f.Box(.926f, 1.48f, 0, .129f, .071f, .071f, LightWood);
            for (int s = -1; s <= 1; s += 2)
                f.Beam(P(.046f+.149f*s, 1.145f, .072f), P(.046f, 1.313f, .072f), .028f, .03f, DarkWood);
        }

        static void CartWheel(Form f, int side)
        {
            float x = .561f * side;
            if (!f.simple) { Wheel(f, x, -.102f); return; }
            var centre = P(x, .46f, -.102f);
            var forward = Vector3.right * side;
            var rim = centre + Vector3.up * .46f;
            for (int j = 1; j <= 8; ++j)
            {
                float t = j * Mathf.PI * .25f;
                var next = centre + P(0, Mathf.Cos(t), Mathf.Sin(t)) * .46f;
                f.Tri(centre, rim, next, forward, j % 2 == 0 ? DarkWood : Timber);
                rim = next;
            }
        }

        static void MarketShelter(Form f, int era, YardCraft craft, uint beam, uint cloth, int dye)
        {
            bool cart = era == 3;
            float post = cart ? .438f : .929f;
            float top = cart ? .763f : .846f;
            if (cart)
            {
                f.Box(0, .416f, -.102f, 1.226f, .1f, .1f, DarkWood);
                for (int s = -1; s <= 1; s += 2)
                {
                    CartWheel(f, s);
                    f.Beam(P(.408f*s, .507f, -.706f), P(.239f*s, .679f, 1.284f), .08f, .074f, beam);
                    f.Box(.416f*s, 0, .54f, .077f, .574f, .078f, beam);
                }
                f.Box(0, .496f, 0, .974f, .267f, 1.37f, LightWood);
            }
            else
            {
                f.Box(0, 0, .195f, 1.769f, .764f, .673f, beam);
                f.Box(0, .75f, .195f, 1.951f, .096f, .787f, LightWood);
            }

            float half = cart ? .729f : 1.136f;
            bool pitched = craft == YardCraft.Timber || craft == YardCraft.Lacquer;
            float edge = era == 1 ? 1.729f : cart ? 1.925f : 2.097f;
            float rise = pitched ? .313f : era == 1 ? .14f : .193f;
            for (int s = -1; s <= 1; s += 2)
            {
                float start = cart ? .714f : 0;
                f.Box(post*s, start, -.612f, .073f, edge + .088f - start, .079f, beam);
                f.Box(post*s, start, .612f, .073f, edge + .088f - start, .079f, beam);
                f.Box(0, edge + .023f, .612f*s, half * 1.967f, .078f, .081f, LightWood);
            }
            // The street material already draws both sides of this fabric.
            // The ridged and turned profiles follow the surrounding roofs.
            int panels = f.simple ? 3 : 7;
            bool mat = era == 1 || craft == YardCraft.Reed;
            bool turned = craft == YardCraft.Lacquer && era > 1;
            Vector3 Edge(int j, int side)
            {
                float t = j * 2f / panels - 1;
                float y = edge + (side == 0 ? rise : 0) + (turned ? .088f * t * t : .042f * t * t);
                return P(t * half, y, side * .776f);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                float x = post * s;
                var ridge = P(x, edge + rise - .018f, 0);
                f.Beam(P(x, edge + .059f, -.614f), ridge, .05f, .059f, beam);
                f.Beam(P(x, edge + .059f, .614f), ridge, .05f, .059f, beam);
            }
            for (int i = 0; i < panels; ++i)
            {
                uint fabric = mat ? Shade(Thatch, 12 * (i & 1)) : (i & 1) == 0 ? cloth : Linen;
                var a = Edge(i, 0); var b = Edge(i+1, 0);
                for (int s = -1; s <= 1; s += 2)
                {
                    var c = Edge(i+1, s); var d = Edge(i, s);
                    f.Quad(a, b, c, d, Vector3.up, fabric);
                    if (!f.simple || s == 1)
                    {
                        var fall = Vector3.down * (mat ? .105f : .144f + .039f * (i & 1));
                        f.Quad(d, c, c+fall, d+fall, Vector3.forward*s, Shade(fabric, -8));
                    }
                }
            }
            if (!f.simple && pitched)
                f.Box(0, edge + rise - .021f, 0, half * 2.057f, .079f, .078f, beam);

            int count = cart ? 2 : 3;
            for (int i = 0; i < count; ++i)
            {
                float x = cart ? 0 : (i-1) * .567f, z = cart ? (i-.5f) * .526f : .203f;
                f.Round(x, top, z, .183f, .186f, .17f, 1.245f, Thatch, f.simple ? 5 : 8);
                uint fill = (i + dye) % 3 == 0 ? 0xb3502bu : i == 1 ? 0x719540u : 0xe2ab47u;
                f.Round(x, top+.17f, z, .196f, .197f, .105f, .62f, fill, f.simple ? 5 : 7);
                if (!f.simple) for (int j = -1; j <= 1; ++j)
                    f.Round(x + .097f*j, top+.239f, z, .068f, .074f, .086f, .634f, Shade(fill, 15*j), 5);
            }
        }

        static void IronSeat(Form f, uint trim)
        {
            const uint iron = 0x374343;
            for (int s = -1; s <= 1; s += 2)
            {
                float x = .696f*s;
                f.Beam(P(x, 0, -.244f), P(x, .483f, -.154f), .077f, .086f, iron);
                f.Beam(P(x, 0, .238f), P(x, .483f, .155f), .077f, .086f, iron);
                f.Box(x, .389f, 0, .099f, .088f, .547f, iron);
                f.Beam(P(x, .413f, -.179f), P(x, .98f, -.331f), .081f, .069f, iron);
                f.Box(x, .469f, .176f, .061f, .202f, .065f, iron);
                f.Box(x, .658f, -.021f, .081f, .062f, .456f, iron);
                if (f.simple) continue;
                f.Beam(P(x, .205f, -.189f), P(x, .397f, .108f), .052f, .045f, iron);
                f.Beam(P(x, .205f, .189f), P(x, .397f, -.108f), .052f, .045f, iron);
                f.Round(x, .948f, -.326f, .061f, .062f, .068f, .525f, trim, 6);
            }
            int planks = f.simple ? 1 : 4;
            for (int i = 0; i < planks; ++i)
            {
                float t = (i+.5f) / planks;
                f.Box(0, .461f, -.23f + .482f*t, 1.772f, .061f, .43f/planks, LightWood);
                f.Box(0, .627f + .282f*i/planks, -.207f - .081f*t, 1.772f, .252f/planks, .059f, LightWood);
            }
        }

        // One shared mesh for each small street prop. Coordinates use the same
        // metres and sun/shadow pass as the surrounding houses and walkers.
        static Mesh ModernYard(CityYardKind kind,int variant,bool close)
        {
            var f=new Form(!close);
            const uint beam=0x454e52u;
            const uint timber=0xa77c55u;
            uint cloth=variant==1 ? 0x258384u : 0xb9472eu;
            const uint stone=0xc1af8d,cream=0xf4dfb4;
            void Box(float x,float y,float z,float width,float height,float depth,uint colour) =>
                f.Box(x,y,z,width,height,depth,colour);
            void Clay(float x,float z,float h,uint tint)
            {
                f.Round(x,0,z,h*.29f,h*.29f,h*.59f,1.42f,tint,7);
                f.Round(x,h*.57f,z,h*.42f,h*.42f,h*.33f,.54f,tint,7);
                f.Round(x,h*.88f,z,h*.255f,h*.255f,h*.1f,1.02f,0xe1a269,7);
                if(close) f.Round(x,h*.98f,z,h*.18f,h*.18f,.014f,1,0x4e3527,7);
            }
            switch(kind)
            {
                case CityYardKind.Pots:
                    Clay(-.2f,.07f,.85f,variant==0?0xaf5636u:0xb88765u);
                    Clay(.3f,-.2f,.54f,0xce7544);
                    if(close) Clay(.25f,.27f,.44f,0x8c5437);
                    break;
                case CityYardKind.Garden:
                    Box(0,0,0,2.51f,.16f,2.22f,0x69462f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(0,.04f,1.12f*s,2.64f,.25f,.13f,timber);
                        Box(1.25f*s,.04f,0,.13f,.25f,2.22f,timber);
                    }
                    for(int row=0;row<4;row++)
                    {
                        float z=-.81f+.53f*row;
                        uint leaf=(row+variant)%2==0 ? 0x508544u : 0x84a548u;
                        if (close)
                        {
                            for(int j=0;j<5;j++)
                            {
                                float x=-.97f+.49f*j;
                                float height=.22f+.055f*((j*5+row+variant)%4);
                                f.Round(x,.15f,z,.24f,.195f,height,.65f,leaf,6);
                                if((row+j)%4==0)
                                    Box(x-.07f,.14f+height,z,.12f,.105f,.14f,variant==1 ? 0xd9572cu : 0xffc33fu);
                            }
                        }
                        else Box(0,.16f,z,2.28f,.26f,.35f,leaf);
                    }
                    break;
                case CityYardKind.Stall:
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*1.12f,0,-.62f,.1f,2.53f,.1f,beam);
                        Box(s*1.12f,0,.68f,.1f,2.1f,.1f,beam);
                    }
                    Box(0,0,.32f,2.31f,.72f,.66f,beam);
                    Box(0,.72f,.32f,2.5f,.11f,.92f,timber);
                    for(int i=0;i<7;i++)
                    {
                        float x=(i-3)*.385f;
                        uint dye=i%2==0 ? cloth : cream;
                        f.Beam(new Vector3(x,2.56f,-.83f),new Vector3(x,2.04f,.99f),.389f,.062f,dye);
                        Box(x,1.91f,.97f,.385f,.155f,.05f,dye);
                    }
                    for(int j=0;j<3;j++)
                    {
                        float x=(j-1)*.77f;
                        Box(x,.83f,.3f,.7f,.15f,.63f,0xd0a071);
                        if(close) for(int k=0;k<6;k++)
                            f.Round(x+(k%3-1)*.195f,.964f,.16f+.245f*(k/3),.112f,.109f,.154f,.56f,
                                j==0?0xd95431u:j==1?0xffc353u:0x74a347u,5);
                    }
                    break;
                case CityYardKind.Well:
                    f.Round(0,0,0,1.05f,1.05f,.17f,1,0x9b8d78,10);
                    f.Round(0,.15f,0,.8f,.8f,.56f,1,stone,10);
                    f.Round(0,.68f,0,.88f,.88f,.17f,1,cream,10);
                    f.Round(0,.85f,0,.66f,.66f,.01f,1,0x30454a,10);
                    for(int s=-1;s<=1;s+=2) Box(.8f*s,.68f,0,.13f,1.68f,.15f,beam);
                    Box(0,2.26f,0,1.99f,.18f,.26f,timber);
                    Box(.04f,.85f,.02f,.035f,1.42f,.035f,0x59482a);
                    if(close) f.Round(.05f,1.08f,.02f,.16f,.16f,.31f,1.2f,0x906445,7);
                    break;
                case CityYardKind.Bench:
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(.68f*s,0,0,.105f,.46f,.46f,beam);
                        Box(.68f*s,.34f,-.24f,.09f,.61f,.08f,beam);
                    }
                    Box(0,.435f,0,1.84f,.086f,.47f,timber);
                    Box(0,.65f,-.23f,1.84f,.23f,.087f,timber);
                    break;
            }
            return f.Finish("Courtyard "+kind);
        }
    }
}
