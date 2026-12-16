using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Mesh[] palaceCourts = new Mesh[CultureCount];

        static readonly Mesh[] nileHalls=new Mesh[2];

        // Reserve the taller, clerestory-lit profile for the royal residence.
        // Keep the civic hall (and its baked atlas address) untouched.
        internal static Mesh PalaceResidence(string family,bool simplified)
        {
            var style=StyleOf(family);
            if(style!=CultureStyle.Egypt)return BuildingMesh(style,TownBuildingKind.Hall,simplified,0);
            int k=simplified?1:0;
            if(nileHalls[k])return nileHalls[k];
            var a=new Form(simplified);
            CultureBuilding(a,style,TownBuildingKind.Hall);
            var p=Palette(style);
            const uint lapis=0x24566a, ochre=0xa4442b, gold=0xeac471, reed=0xe8d09d;
            // On the original hall the terrace is at 2.13, the back wall at
            // z=1.59 and the podium ends at 2.055. Keep every shaft on the stone.
            a.Box(0,2.11f,.29f,3.25f,.14f,1.54f,p.wall);
            a.Box(0,2.235f,.29f,2.95f,.49f,1.26f,lapis);
            a.Box(0,2.665f,.29f,3.16f,.095f,1.43f,p.trim);
            Taper(a,0,2.75f,.29f,3.16f,1.43f,.125f,3.43f,1.63f,reed);
            a.Box(0,2.872f,.29f,3.49f,.054f,1.69f,gold);
            a.Box(0,2.923f,.29f,3.29f,.026f,1.49f,p.roof);
            a.Box(0,1.72f,1.76f,5.36f,.16f,.53f,p.wall);
            a.Box(0,1.86f,1.765f,5.46f,.075f,.555f,p.trim);
            for(int i=-3;i<=3;i++)
            {
                float x=i*.78f;
                if(simplified)
                    a.Box(x,.24f,1.82f,.16f,1.5f,.16f,reed);
                else
                {
                    a.Box(x,.24f,1.82f,.27f,.14f,.27f,p.baseStone);
                    a.Round(x,.37f,1.82f,.112f,.112f,1.13f,.75f,reed,6);
                    a.Round(x,1.495f,1.82f,.09f,.09f,.15f,1.76f,p.trim,6);
                    a.Box(x,1.64f,1.82f,.31f,.09f,.31f,gold);
                }
            }
            if(!simplified)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    for(int i=-5;i<=5;i++)
                        a.Box(i*.28f,2.234f,.29f+side*.635f,.081f,.445f,.066f,reed);
                    a.Box(0,2.59f,.29f+side*.67f,2.99f,.064f,.07f,ochre);
                    for(int i=-2;i<=2;i++)
                        a.Box(side*1.48f,2.235f,.29f+i*.264f,.075f,.44f,.071f,reed);
                    a.Box(side*2.55f,1.79f,.25f,.064f,.145f,2.51f,lapis);
                    a.Box(side*2.55f,1.69f,.25f,.056f,.077f,2.52f,gold);
                }
                for(int i=-3;i<3;i++)
                {
                    float x=(i+.5f)*.78f;
                    a.Box(x,.74f,1.55f,.42f,.81f,.08f,lapis);
                    a.Box(x,.78f,1.603f,.34f,.73f,.042f,ochre);
                    a.Box(x,1.01f,1.63f,.08f,.39f,.018f,gold);
                    a.Box(x,1.78f,2.029f,.62f,.055f,.022f,ochre);
                }
            }
            return nileHalls[k]=a.FinishBuilding("王宫 · 采光高窗与莲柱回廊"+(simplified?" · 远景":""));
        }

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
