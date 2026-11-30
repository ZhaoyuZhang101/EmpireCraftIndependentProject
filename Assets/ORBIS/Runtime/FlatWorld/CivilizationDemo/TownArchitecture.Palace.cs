using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Mesh[] palaceCourts = new Mesh[CultureCount];

        // The seat's own cultural hall remains the central residence. Twin entrance
        // pavilions, a ceremonial gate, royal standards and a walled court mark its rank.
        internal static GameObject PalaceCourt(Transform parent, string family)
        {
            var style = StyleOf(family);
            if (!palaceCourts[(int)style])
            {
                var a = new Form(false);
                var p = Palette(style);
                const float gateZ = -3.02f;
                const uint gilding = 0xe5bd68, banner = 0xa83529;
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * 3.95f;
                    a.Box(x, 0, .43f, .25f, .84f, 5.20f, p.wall);
                    a.Box(x, .84f, .43f, .34f, .15f, 5.25f, p.trim);
                    a.Box(side * 2.37f, 0, gateZ, 1.88f, .35f, 1.47f, p.baseStone);
                    Room(a, side * 2.73f, .34f, gateZ, 1.30f, 1.49f, 1.20f, p.wall, p.beam);
                    Roof(a, new RoofShape(side * 2.73f, gateZ, 1.03f, .90f, 1.83f, .65f, .48f, .11f), p.roof, gilding);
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
                Roof(a, new RoofShape(0, gateZ, 1.90f, .71f, 2.60f, .55f, .52f, .14f), p.roof, gilding);
                palaceCourts[(int)style] = a.Finish(style + " · 王宫宫苑");
            }
            return Instance(parent, "王宫 · 宫门与仪庭", palaceCourts[(int)style]);
        }
    }
}
