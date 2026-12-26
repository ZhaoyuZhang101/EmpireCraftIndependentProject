using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // The tribe's own things, which the town art has only for the camp cultures (their tents are the game's
    // models): huts by culture, the great house, kiln, stock pen, store on stilts, hearth, pole, stockade and gate.
    internal static partial class CityModernModels
    {
        static readonly Color32 Thatch = C(0x967e58), ThatchDark = C(0x826d50), Mud = C(0xb99d78), Wattle = C(0x9a7f58), Timber = C(0x6b4d33),
            Clay = C(0xb5673f), Rock = C(0x8f8a80), Ember = C(0xe2702a), Soot = C(0x3a312b), Hide = C(0xcdbb9a), Ochre = C(0xb8452f);

        static readonly Dictionary<int, Mesh> tribal = new Dictionary<int, Mesh>();

        static Mesh Tribal(int key, string name, System.Action<Builder> make)
        {
            if (tribal.TryGetValue(key, out var mesh) && mesh) return mesh;
            var b = new Builder(); make(b);
            return tribal[key] = b.Build(name);
        }

        // The lower course ends at the foot of the next fringe. Merely
        // hanging a quad from an uninterrupted slope hides it inside the roof.
        static void ReedRoof(Builder b,float y,float radius,float rise,int sides,Color32 straw,int seed,int pattern=-1)
        {
            int silhouette=pattern<0?0:pattern%5-2;
            int weave=pattern<0?0:pattern/5+1;
            rise*=1+.102f*silhouette;
            Vector3 Point(int i,float t)
            {
                float angle=(i%sides)*Mathf.PI*2/sides;
                float ripple=.032f*Mathf.Sin(3*angle+seed+5*t)*Mathf.Sin(t*Mathf.PI);
                float shoulder=weave switch { 1=>-.16f,2=>.35f,3=>.77f,4=>.49f,_=>.22f };
                float r=radius*(1-t)*(1+shoulder*t+ripple);
                float hem=.083f*Mathf.Sin(3*angle+seed*2.1f+3*t)*(1-t);
                return new Vector3(Mathf.Cos(angle)*r,y+t*rise+hem,Mathf.Sin(angle)*r);
            }
            int rows=weave>0?3+weave:radius<3 ? 4 : seed+5;
            var fringe=Vector3.up*Mathf.Min(.108f,rise/rows*.19f);
            var lash=Dim(Wattle,.813f);
            for(int j=0;j<rows;j++)
            {
                float t=j/(float)rows, next=(j+1)/(float)rows;
                var under=j+1==rows ? Vector3.zero : fringe;
                for(int i=0;i<sides;i++)
                {
                    var a=Point(i,t);var c=Point(i+1,t);
                    var high=Point(i+1,next)-under;var end=Point(i,next)-under;
                    var tint=Dim(straw,.924f+((i*7+j*3+seed)%5)*.038f);
                    var normal=new Vector3(a.x,.6f,a.z);
                    b.Face(a,c,c-fringe,a-fringe,normal,Dim(tint,.739f));
                    if(j+1==rows)b.Tri(a,c,high,normal,tint,true);
                    else b.Face(a,c,high,end,normal,tint,true);
                    // Slim split-cane battens follow the pitch. Two ring
                    // ropes cross the battens, a little above the cut ends.
                    if((i+seed)%2==0 && j+1<rows)
                    {
                        var lift=Vector3.up*.025f;
                        float batten=weave==0?.019f:.017f+.009f*weave;
                        b.Face(Vector3.Lerp(a,c,.5f-batten)+lift,Vector3.Lerp(a,c,.5f+batten)+lift,
                            Vector3.Lerp(end,high,.5f+batten)+lift+fringe,
                            Vector3.Lerp(end,high,.5f-batten)+lift+fringe,normal,lash);
                    }
                    if(j==1 || j==rows-2)
                    {
                        var lift=Vector3.up*.067f;
                        float Tie(int k)=>.204f+.045f*Mathf.Sin(2.4f*(k%sides)+j+seed);
                        float l=Tie(i),r=Tie(i+1);
                        b.Face(Vector3.Lerp(a,end,l)+lift,Vector3.Lerp(c,high,r)+lift,
                            Vector3.Lerp(c,high,r+.068f)+lift,Vector3.Lerp(a,end,l+.068f)+lift,normal,lash);
                    }
                }
            }
            // Tie a sheaf, cover the smoke gap or bind a hood on top of
            // the crown. The doorway and the usable wall ring stay put.
            float peak=y+rise;
            if(weave==0)
                b.Prism(0,peak-.173f,0,.21f,.145f,8,lash,Dim(straw,1.1f));
            else
            {
                float collar=.30f+.056f*weave;
                b.Prism(0,peak-.173f,0,collar,.215f,sides,Timber,lash);
                var fresh=Dim(straw,1.24f);
                if(weave==1)
                {
                    b.Cone(0,peak+.038f,0,collar,.46f,sides,fresh);
                    b.Prism(0,peak+.22f,0,.226f,.071f,sides,Timber,Wattle);
                }
                else if(weave==2)
                {
                    b.Prism(0,peak+.041f,0,collar*.82f,.218f,sides,Soot,Soot);
                    for(int i=0;i<6;i++)
                    {
                        float a=i*Mathf.PI/3;
                        b.Box(Mathf.Cos(a)*collar*.864f,peak+.037f,Mathf.Sin(a)*collar*.864f,
                            .072f,.231f,.073f,Timber,lash);
                    }
                    b.Prism(0,peak+.252f,0,.682f,.081f,sides,lash,lash);
                    b.Cone(0,peak+.33f,0,.682f,.245f,sides,fresh);
                }
                else if(weave==3)
                {
                    b.Box(0,peak+.038f,0,.704f,.164f,.629f,Soot,lash);
                    for(int i=-1;i<=1;i++)
                        b.Box(i*.362f,peak+.195f,0,.362f,.152f+i*.038f,.969f,i==0?Timber:lash,fresh);
                }
                else
                {
                    b.Prism(0,peak+.035f,0,.732f,.102f,sides,lash,lash);
                    b.Cone(0,peak+.134f,0,.732f,.695f,sides,fresh);
                    b.Prism(0,peak+.507f,0,.344f,.072f,sides,Timber,lash);
                    b.Cone(0,peak+.557f,0,.381f,.433f,sides,straw);
                }
            }
        }

        const float DoorPanel=.06f, PorchStep=.362f, ShortStep=.123f;

        static void EntryFrame(Builder b,float z,float width,float height,float step=PorchStep)
        {
            for(int i=-1;i<=1;i+=2)
                b.Box(i*(width*.5f+.062f),0,z+.079f,.135f,height+.053f,.238f,Timber,Wattle);
            b.Box(0,height,z+.079f,width+.42f,.155f,.247f,Timber,Wattle);
            b.Box(0,0,z+(.068f-step)*.5f,width+.34f,.086f,step+.068f,Dim(Rock,.79f),Dim(Rock,1.09f));
            float sill=Mathf.Min(step,.147f);
            b.Box(0,.086f,z+(.027f-sill)*.5f,width,.075f,sill+.027f,Timber,Wattle);
            // A partly open planked shutter leaves the dark doorway visible.
            float plank=width*.109f;
            for(int i=0;i<3;i++)
                b.Panel(-width*.5f+(i+.5f)*plank,.152f,z-.028f,plank*.95f,height-.182f,true,
                    Dim(Timber,i==1?.94f:1.16f));
            b.Panel(-width*.335f,height*.645f,z-.054f,width*.316f,.064f,true,Dim(Timber,.75f));
        }


        // A dwelling of the first settlers. East: a pit house, low mud wall under a steep thatch cone with a
        // hooded door. West: a wattle roundhouse. South: a mud-brick box with a flat roof. Earth: a grass
        // beehive down to the ground.
        internal static int HutDesign(int plan,uint address)
            => plan+3*(int)((address>>12)%(plan==2?7u:8u));

        public static Mesh Hut(string family, int variant)
        {
            var style = StyleOf(family);
            int design=Mathf.Abs(variant)%23,pattern=design-3;
            variant=design%3;
            return Tribal(100 + (int)style * 32 + design, $"City hut {style} {design}", b =>
            {
                float k = 1f + variant * .08f; Color32 thatch = variant == 1 ? ThatchDark : Thatch;
                var section=HutSection(style,variant);
                switch (style)
                {
                    case ModernStyle.East:
                        // Recess the porch so the step meets the old approach
                        // without moving the building centre or stretching its lot.
                        const float recess=PorchStep-DoorPanel;
                        b.Prism(0, 0, 0, section.Width*.5f, .8f, section.Sides, Mud, Mud);
                        ReedRoof(b,.7f,3.7f*k,4.1f*k,10,thatch,variant,pattern);
                        b.RoofLine=1.5f;
                        b.Box(0, 0, -3.2f*k+recess*.5f, 1.5f, 1.5f, 1.6f*k-recess, Mud, thatch);
                        b.RoofLine=float.PositiveInfinity;
                        EntryFrame(b,-4.0f*k+recess,.8f,1.2f);
                        b.Panel(0, 0, -4.0f*k+recess, .8f, 1.2f, true, Soot);
                        break;
                    case ModernStyle.South:
                        b.RoofLine=2.5f;
                        b.Box(0, 0, 0, section.Width, 2.5f, section.Depth, Mud, Dim(Mud, 1.06f));
                        b.Box(0, 2.5f, 0, 5.9f * k, .35f, 5.1f * k, Dim(Mud, .9f), Dim(Mud, 1.06f));
                        b.Panel(0, 0, -2.4f * k, .9f, 1.7f, true, Soot);
                        EntryFrame(b,-2.4f*k,.9f,1.7f);
                        for(int s=-1;s<=1;s+=2)
                            b.Box(2.01f*k+s*.34f,0,-2.9f*k,.119f,2.9f,.25f,Timber,Timber);
                        for(int j=0;j<8;j++)
                            b.Box(2.01f*k,.251f+j*.344f,-2.9f*k,.684f,.082f,.113f,Wattle,Timber);
                        for(int i=-3;i<=3;i++)
                        {
                            b.Box(i*.78f*k,2.297f,-2.434f*k,.153f,.147f,.22f,Timber,Wattle);
                            b.Box(i*.623f*k,2.853f,.155f,.569f,.027f,3.02f,Thatch,Dim(thatch,(i&1)==0?.9f:1.05f));
                        }
                        for(int i=-1;i<=1;i+=2)
                            b.Panel(i*1.54f*k,1.42f,-2.4f*k,.52f,.413f,true,Soot);
                        if(pattern>=0)
                        {
                            // Leave the ladder landing free for access. Parallel
                            // canes rest on lintels rather than piercing the mats.
                            float h=1.21f+pattern%5*.173f;
                            for(int j=-1;j<=1;j+=2)
                            {
                                for(int s=-1;s<=1;s+=2)
                                    b.Box(-1.035f+s*1.17f,2.863f,j*1.49f,.116f,h,.122f,Timber,Wattle);
                                b.Box(-1.035f,2.86f+h,j*1.49f,2.683f,.132f,.167f,Timber,Wattle);
                            }
                            int slats=4+pattern/5*2;
                            for(int j=0;j<slats;j++)
                                b.Box(-2.235f+2.4f*j/(slats-1),2.987f+h,0,1.56f/slats,.096f,3.364f,
                                    ThatchDark,Dim(thatch,(j%2==0?1.25f:.915f)));
                        }
                        break;
                    case ModernStyle.Earth:
                        ReedRoof(b,.4f,3.3f*k,4.2f*k-.4f,9,thatch,variant,pattern);
                        // The low eave reaches the plinth, leaving only a
                        // shallow sill in front of the covered entry.
                        const float inset=ShortStep-DoorPanel;
                        b.RoofLine=1.45f;
                        b.Box(0,0,-2.6f*k+inset*.5f,1.25f,1.45f,1.3f*k-inset,Dim(Wattle,.9f),thatch);
                        b.RoofLine=float.PositiveInfinity;
                        EntryFrame(b,-3.25f*k+inset,.9f,1.4f,ShortStep);
                        b.Prism(0, 0, 0, section.Width*.5f, .5f, section.Sides, Dim(thatch, .85f), thatch);
                        b.Panel(0, 0, -3.25f*k+inset, .9f, 1.4f, true, Soot);
                        break;
                    default:
                        b.Prism(0, 0, 0, section.Width*.5f, 1.6f, section.Sides, Wattle, Wattle);
                        ReedRoof(b,1.5f,3.8f*k,3.4f*k,10,thatch,variant,pattern);
                        EntryFrame(b,-3.0f*k,.9f,1.36f);
                        b.Panel(0, 0, -3.0f * k, .9f, 1.36f, true, Soot);
                        break;
                }
            });
        }

        // The great house: a long thatched hall with carved posts at the gables, door in the long side (-Z).
        public static Mesh Longhouse(bool finest=true) => !finest ? LonghouseShell() : Tribal(1, "City great house", b =>
        {
            b.Box(0, 0, 0, 16f, 1.9f, 8f, Wattle, Wattle);
            b.Gable(0, 1.9f, 0, 16f, 8f, 5.2f, true, Thatch, Wattle, 1.1f);
            b.Panel(0, 0, -4f, 2f, 1.8f, true, Soot);
            EntryFrame(b,-4.09f,2f,1.74f);
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 Roof(float x,float t)=>new Vector3(x,1.9f+5.2f*t,side*5.1f*(1-t));
                var normal=new Vector3(0,1,side);
                for(int j=0;j<6;j++)
                {
                    float t=j/6f;
                    var a=Roof(-9.1f,t);var c=Roof(9.1f,t);
                    var up=Vector3.up*.041f;
                    b.Face(a+up,c+up,Roof(9.1f,t+.146f)+up,Roof(-9.1f,t+.146f)+up,normal,
                        Dim(Thatch,(j&1)==0?.87f:1.02f),true);
                    b.Face(a+up,c+up,c-up,a-up,normal,Dim(ThatchDark,.76f));
                }
                for(int i=-4;i<=4;i++)
                {
                    float x=i*2.065f;
                    var up=Vector3.up*.075f;
                    b.Face(Roof(x-.053f,0)+up,Roof(x+.053f,0)+up,
                        Roof(x+.053f,1)+up,Roof(x-.053f,1)+up,normal,Timber);
                    if(i!=0 && Mathf.Abs(i)<4)
                        b.Box(x,0,side*4.05f,.182f,2.63f,.18f,Timber,Wattle);
                }
            }
            foreach (int sx in new[] { -1, 1 })
            {
                b.Box(sx * 8.4f, 0, 0, .6f, 8.2f, .6f, Timber, Ochre);
                b.Box(sx * 8.4f, 7.6f, 0, .35f, .5f, 2.4f, Ochre, Ochre);                 // crossed finial
            }
            b.Box(0, 7.0f, 0, 17.6f, .3f, .3f, Timber, Timber);                             // ridge pole
        });

        // A pottery kiln: a clay dome with a fire mouth, wood stacked beside it.
        public static Mesh Kiln(bool finest=true) => !finest ? KilnShell() : Tribal(2, "City kiln", b =>
        {
            b.Prism(0, 0, 0, 1.7f, 1.1f, 8, Clay, Clay);
            b.Cone(0, 1.0f, 0, 1.75f, 1.5f, 8, Dim(Clay, .92f));
            b.Panel(0, 0, -1.6f, .8f, .8f, true, Soot);
            b.Box(0, 2.3f, 0, .5f, .25f, .5f, Soot, Soot);
            b.Box(2.3f, 0, .4f, 1.3f, .9f, 2f, Timber, Dim(Timber, 1.2f));
            for(int i=-1;i<=1;i+=2)
            {
                float x=-2.1f+i*.23f;
                b.Prism(x,0,-.6f,.22f,.39f,8,Clay,Dim(Clay,1.16f));
                b.Prism(x,.39f,-.6f,.166f,.109f,8,Clay,Soot);
            }
            for(int i=0;i<3;i++)
                b.Box(2.3f,.147f+i*.317f,.4f,1.3f,.038f,2.017f,Soot,Timber);
            b.Panel(0,.074f,-1.65f,.67f,.431f,true,Ember);
        });

        // A stock pen of posts and rails with a lean-to and a few beasts.
        public static Mesh Pen(bool finest=true) => !finest ? PenShell() : Tribal(3, "City stock pen", b =>
        {
            const float w = 17f, d = 13f;
            foreach (float y in new[] { .55f, 1.05f })
            {
                b.Box(0, y, -d / 2, w, .12f, .12f, Timber, Timber); b.Box(0, y, d / 2, w, .12f, .12f, Timber, Timber);
                b.Box(-w / 2, y, 0, .12f, .12f, d, Timber, Timber); b.Box(w / 2, y, 0, .12f, .12f, d, Timber, Timber);
            }
            for (float x = -w / 2; x <= w / 2 + .1f; x += 2.8f) { b.Box(x, 0, -d / 2, .22f, 1.35f, .22f, Timber, Timber); b.Box(x, 0, d / 2, .22f, 1.35f, .22f, Timber, Timber); }
            for (float z = -d / 2 + 2.6f; z < d / 2; z += 2.6f) { b.Box(-w / 2, 0, z, .22f, 1.35f, .22f, Timber, Timber); b.Box(w / 2, 0, z, .22f, 1.35f, .22f, Timber, Timber); }
            b.Box(w / 2 - 2.6f, 0, d / 2 - 2.2f, 4.4f, 1.9f, 3.6f, Wattle, Thatch);
            b.RoofLine=2.1f;
            b.Box(w / 2 - 2.6f, 1.9f, d / 2 - 2.2f, 5f, .3f, 4.2f, ThatchDark, Thatch);
            b.RoofLine=float.PositiveInfinity;
            foreach (var (x, z, col) in new[] { (-4f, -2f, C(0x5b4636)), (-1f, 2.5f, C(0xd8cfc0)), (2.5f, -3f, C(0x7a5c40)), (-5.5f, 3f, C(0xd8cfc0)), (.5f, -1f, C(0x5b4636)) })
            { b.Box(x, .45f, z, 1.5f, .8f, .7f, col, col); b.Box(x + .9f, .9f, z, .5f, .5f, .5f, col, col); }
        });

        // A store raised on stilts against damp and vermin.
        public static Mesh Store(bool finest=true) => !finest ? StoreShell() : Tribal(4, "City store on stilts", b =>
        {
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) b.Box(sx * 1.1f, 0, sz * 1.1f, .25f, 1.6f, .25f, Timber, Timber);
            b.Box(0, 1.6f, 0, 3.2f, .2f, 3.2f, Timber, Timber);
            b.Prism(0, 1.8f, 0, 1.6f, 1.7f, 8, Wattle, Wattle);
            ReedRoof(b,3.4f,2.1f,2.2f,8,Thatch,0);
            b.Box(0, 0, -1.9f, .2f, 1.8f, .2f, Timber, Timber);                             // notched log ladder
        });

        // The fire on the open ground: a ring of stones, logs and embers.
        public static Mesh Hearth(bool finest=true) => !finest ? HearthShell() : Tribal(5, "City hearth", b =>
        {
            for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4; b.Box(Mathf.Cos(a) * 1.5f, 0, Mathf.Sin(a) * 1.5f, .7f, .45f, .7f, Rock, Dim(Rock, 1.1f)); }
            b.Box(0, 0, 0, 1.9f, .3f, .35f, Soot, Timber); b.Box(0, .2f, 0, .35f, .3f, 1.9f, Soot, Timber);
            b.Cone(0, .3f, 0, .6f, 1.1f, 5, Ember);
            foreach (int s in new[] { -1, 1 }) b.Box(s * 3.1f, 0, 1.2f, 2.2f, .4f, .5f, Timber, Dim(Timber, 1.15f));   // log seats
        });

        // The tribe's pole: carved and banded, with a crosspiece.
        public static Mesh Totem(bool finest=true) => !finest ? TotemShell() : Tribal(6, "City pole", b =>
        {
            b.Prism(0, 0, 0, .42f, 6.4f, 6, Timber, Ochre);
            foreach (float y in new[] { 1.4f, 3.0f, 4.6f }) b.Prism(0, y, 0, .5f, .45f, 6, Ochre, Ochre);
            b.Box(0, 5.3f, 0, 2.6f, .35f, .3f, Timber, Hide);
            b.Cone(0, 6.4f, 0, .5f, .9f, 6, Hide);
            b.Prism(0, 0, 0, .9f, .3f, 6, Rock, Rock);
        });

        public const float StockadePiece = 6f;

        // Six metres of stockade: sharpened stakes of uneven height, running along X.
        public static Mesh Stockade() => Tribal(7, "City stockade", b =>
        {
            for (int i = 0; i < 12; i++)
            {
                float x = -StockadePiece / 2 + (i + .5f) * StockadePiece / 12, h = 3.0f + (i * 7 % 5) * .12f;
                Color32 col = Dim(Timber, .92f + (i * 5 % 4) * .05f);
                b.Box(x, 0, 0, .46f, h, .46f, col, col);
                b.Cone(x, h, 0, .3f, .55f, 4, Dim(col, 1.15f));
            }
            b.Box(0, 1.9f, .32f, StockadePiece, .2f, .18f, Timber, Timber);                  // binding rail on the inside
        });

        // The gate: two tall posts, a lintel with the tribe's sign, the leaves standing open.
        public static Mesh StockadeGate() => Tribal(8, "City stockade gate", b =>
        {
            foreach (int sx in new[] { -1, 1 })
            {
                b.Box(sx * 3.2f, 0, 0, .8f, 5.4f, .8f, Timber, Ochre);
                b.Box(sx * 3.9f, 0, 1.8f, .2f, 2.8f, 3.2f, Dim(Timber, 1.1f), Timber);       // open leaf
            }
            b.Box(0, 4.6f, 0, 7.8f, .5f, .6f, Timber, Timber);
            b.Box(0, 5.1f, 0, 1.6f, 1.0f, .3f, Ochre, Hide);
        });
    }
}
