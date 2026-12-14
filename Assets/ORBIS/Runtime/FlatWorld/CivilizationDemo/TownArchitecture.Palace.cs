using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Mesh[] palaceCourts = new Mesh[CultureCount];

        // The seat's own cultural hall remains the central residence. Twin entrance
        // pavilions, a ceremonial gate, royal standards and a walled court mark its rank.
        internal static GameObject PalaceCourt(Transform parent, string family) =>
            Instance(parent, "王宫 · 宫门与仪庭", PalaceCourtMesh(family));

        internal static Mesh PalaceCourtMesh(string family)
        {
            var style = StyleOf(family);
            if (!palaceCourts[(int)style])
            {
                var a = new Form(false);
                var p = Palette(style);
                bool terrace=style is CultureStyle.Egypt or CultureStyle.Aztec or CultureStyle.Arab or
                    CultureStyle.Persepolis or CultureStyle.Kosher or CultureStyle.Xizang or CultureStyle.Swahili;
                bool vaulted=style is CultureStyle.India or CultureStyle.Arab or CultureStyle.Persepolis or CultureStyle.Swahili;
                bool tiled=style is CultureStyle.Huaxia or CultureStyle.Japan or CultureStyle.Manzhou or CultureStyle.Shanhai;
                const float gateZ = -3.02f;
                const uint gilding = 0xe5bd68, banner = 0xa83529;
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * 3.95f;
                    a.Box(x, 0, .43f, .25f, .84f, 5.20f, p.wall);
                    a.Box(x, .84f, .43f, .34f, .15f, 5.25f, p.trim);
                    a.Box(side * 2.37f, 0, gateZ, 1.88f, .35f, 1.47f, p.baseStone);
                    Room(a, side * 2.73f, .34f, gateZ, 1.30f, 1.49f, 1.20f, p.wall, p.beam);
                    if (terrace || vaulted)
                    {
                        float px=side*2.73f;
                        a.Box(px,1.80f,gateZ,1.66f,.12f,1.45f,p.trim);
                        a.Box(px,1.92f,gateZ,1.80f,.10f,1.59f,gilding);
                        if(vaulted)
                        {
                            a.Round(px,2,gateZ,.68f,.61f,.40f,.70f,p.roof,12);
                            a.Round(px,2.4f,gateZ,.47f,.43f,.28f,.15f,p.roof,12);
                            a.Round(px,2.67f,gateZ,.07f,.07f,.26f,.15f,gilding,6);
                        }
                        else
                        {
                            a.Box(px,2.02f,gateZ,1.59f,.13f,1.4f,p.wall);
                            for(int k=-2;k<=2;k++)
                                a.Box(px+k*.29f,2.15f,gateZ-.6f,.17f,.14f,.18f,p.wall);
                        }
                    }
                    else Roof(a, new RoofShape(side * 2.73f, gateZ, 1.03f, .90f, 1.83f, tiled?.65f:.84f, .48f, tiled?.11f:0), p.roof, tiled?gilding:p.trim);
                    Steps(a, side * 2.35f, gateZ - .72f, .35f, .96f, .44f, 3);
                    float post = side * 1.40f;
                    Pillar(a, post, 0, gateZ, .13f, 2.53f, p.trim);
                    a.Box(post, .14f, gateZ - .80f, .22f, .19f, .25f, p.baseStone);
                    a.Box(post, .31f, gateZ - .80f, .075f, 3.10f, .075f, p.beam);
                    Banner(a, post + side * .34f, 3.12f, gateZ - .80f, .65f, 1.17f, banner);
                    a.Box(post + side * .30f, 3.12f, gateZ - .80f, .76f, .06f, .07f, gilding);
                }
                a.Box(0, 2.27f, gateZ, 3.22f, .29f, .24f, p.trim);
                a.Box(0, 2.08f, gateZ - .14f, 1.14f, .37f, .065f, gilding);
                a.Box(0, 2.12f, gateZ - .19f, .97f, .28f, .04f, p.beam);
                if(terrace || vaulted)
                {
                    a.Box(0,2.56f,gateZ,3.32f,.17f,.52f,p.wall);
                    a.Box(0,2.72f,gateZ,3.58f,.12f,.62f,p.trim);
                    for(int i=-6;i<=6;i++)a.Box(i*.24f,2.55f,gateZ-.28f,.09f,.16f,.05f,gilding);
                }
                else Roof(a, new RoofShape(0, gateZ, 1.90f, .71f, 2.60f, .55f, .52f, tiled?.14f:0), p.roof, tiled?gilding:p.trim);
                palaceCourts[(int)style] = a.Finish(style + " · 王宫宫苑");
            }
            return palaceCourts[(int)style];
        }
    }
}
