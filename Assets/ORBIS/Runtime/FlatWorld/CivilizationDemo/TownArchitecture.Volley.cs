using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal static Mesh VolleySmoke()
        {
            var art = new Form(false);
            Cloud(0, 0, 0, .59f, 0x8b8580);
            Cloud(-.33f, .16f, .10f, .39f, 0xb6afa0);
            Cloud(.30f, .20f, -.13f, .42f, 0xa39b90);
            return art.Finish("Siege smoke");
            void Cloud(float x, float y, float z, float r, uint shade)
            {
                art.Round(x, y-r*.52f, z, .32f*r, .37f*r, r*.58f, 2.5f, Shade(shade,-8), 7);
                art.Round(x, y+r*.06f, z, .80f*r, .925f*r, r*.62f, .34f, shade, 7);
            }
        }

        internal static Mesh VolleyShot()
        {
            var art = new Form(false);
            art.Round(0, -.10f, 0, .065f,.065f,.10f,1.9f,0x4d4c52,7);
            art.Round(0, 0, 0, .124f,.124f,.104f,.32f,0x858381,7);
            return art.Finish("Siege shot");
        }

        internal static Mesh VolleyDebris(bool timber)
        {
            var art = new Form(false);
            if (timber)
            {
                art.Beam(P(-.095f,-.14f,0),P(.12f,.21f,.018f),.076f,.069f,Timber);
                art.Beam(P(.095f,.17f,.015f),P(.18f,.27f,.02f),.032f,.044f,LightWood);
            }
            else
            {
                art.Round(0,-.10f,0,.078f,.064f,.11f,1.7f,Stone,5);
                art.Round(0,.01f,0,.133f,.109f,.13f,.65f,StoneCap,5);
            }
            return art.Finish("Wall fragments");
        }

        internal static Mesh VolleyFlash()
        {
            var art = new Form(false);
            for (int i = 0; i < 7; i++)
            {
                float angle = 2 * Mathf.PI * i / 7;
                float next = 2 * Mathf.PI * (i+1) / 7;
                var a = P(Mathf.Cos(angle)*.27f, Mathf.Sin(angle)*.27f, .26f);
                var b = P(Mathf.Cos(next)*.27f, Mathf.Sin(next)*.27f, .26f);
                art.Tri(Vector3.zero, b, a, a + b - Vector3.forward*.7f, 0xffaa36);
                art.Tri(a,b,P(.02f,.02f,1.07f),a+b+Vector3.forward*.2f, i%2==0 ? 0xffefadu : 0xffc75du);
                var tip = (a+b)*.77f + Vector3.forward*(i%2==0 ? .08f:.24f);
                art.Tri(a,tip,b,tip,0xffb247);
            }
            return art.Finish("Volley flash");
        }
    }
}
