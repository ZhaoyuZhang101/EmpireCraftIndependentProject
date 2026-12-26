using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // A dense cottage ordinal deals each form once per settlement. It survives
        // rebuilding a view, renaming a city, changing LOD, and loading an old layout.
        internal static int HouseVariant(int siteKey, int cottageOrdinal)
        {
            uint seed = unchecked((uint)siteKey * 2654435761u);
            seed ^= seed >> 16;
            int first = (int)(seed % HouseForms);
            int stride = 1 + (int)(seed >> 31);
            return (first + cottageOrdinal % HouseForms * stride) % HouseForms;
        }

        static Bay Dwelling(float x, float floor, float z, float width, float depth, float height)
            => new Bay(TownBuildingKind.Cottage, x, floor, z, width, depth, height);

        static bool CampDwelling(CultureStyle s) => s == CultureStyle.Youmu || s == CultureStyle.WinterCamp ||
            s == CultureStyle.Bantu || s == CultureStyle.Zulu || s == CultureStyle.Ojibwe;

        static readonly Dictionary<(CultureStyle,int,bool),Mesh> lodges=new();
        internal static bool LodgeStyle(string family)=>CampDwelling(StyleOf(family));

        // Retain the surveyed main room and its apron, porch, cooking hut and
        // screen. Only the main roof, bindings and vents vary by address.
        internal static Mesh CampLodge(string family,int design,bool simple)
        {
            var s=StyleOf(family);
            int layout=design%3;
            if(design<3 || !CampDwelling(s))return StreetMesh(family,TownBuildingKind.Cottage,layout,simple);
            var key=(s,design,simple);
            if(lodges.TryGetValue(key,out var model) && model)return model;
            int pitch=(design-3)%5,course=(design-3)/5;
            var p=Palette(s);
            var cloth=new Pigments(p.wall,p.beam,Shade(p.roof,course*10-15),p.trim,p.baseStone);
            var form=new Form(simple);
            var main=CampMain(s,layout);
            switch(s)
            {
                case CultureStyle.Bantu: Roundhouse(form,main,cloth,.73f+.184f*pitch,.477f+course*.084f);break;
                case CultureStyle.Zulu: GrassDome(form,main,cloth,.92f+.074f*pitch,course+1);break;
                case CultureStyle.Ojibwe: BarkLodge(form,main,cloth,.92f+.062f*pitch,course);break;
                default: FeltTent(form,main,cloth,s==CultureStyle.WinterCamp,.367f+pitch*.102f,.196f+.044f*course);break;
            }
            if(layout==0)CottageApron(form,p);
            else CampHouse(form,s,p,layout,true);
            return lodges[key]=form.FinishBuilding($"{s} lodge {design} {(simple?"atlas":"street")}");
        }

        static bool TerracedDwelling(CultureStyle s) => s == CultureStyle.Xizang || s == CultureStyle.India ||
            s == CultureStyle.Arab || s == CultureStyle.Kosher || s == CultureStyle.Persepolis ||
            s == CultureStyle.Egypt || s == CultureStyle.Swahili || s == CultureStyle.Roma || s == CultureStyle.Aztec;

        static bool ModernDwelling(CultureStyle s) => s == CultureStyle.China || s == CultureStyle.Aosong ||
            s == CultureStyle.Corporate;

        static void AlternateHouse(Form a, CultureStyle s, int variant,bool yardOnly=false)
        {
            Pigments p = s == CultureStyle.Huaxia ? new Pigments(Plaster, Timber, 0x988360, 0xaa9978, Stone) : Palette(s);
            if (CampDwelling(s)) CampHouse(a, s, p, variant,yardOnly);
            else if (variant == 1) CourtHouse(a, s, p,yardOnly);
            else if (ModernDwelling(s)) WalkUpHouse(a, s, p);
            else if (TerracedDwelling(s)) TerraceHouse(a, s, p,yardOnly);
            else GalleryHouse(a, s, p,yardOnly);
        }

        static void HousePavilion(Form a, CultureStyle s, Pigments p, Bay b)
        {
            if (s != CultureStyle.Huaxia) { Pavilion(a, s, p, b); return; }
            Room(a, b.x, b.floor, b.z, b.w, b.h, b.d, p.wall, p.beam);
            Door(a, P(b.x, b.floor, b.Front), .56f, b.h*.81f, p.beam);
            Window(a, P(b.Left+b.w*.17f, b.floor+b.h*.39f, b.Front), b.w*.23f, b.h*.43f);
            Window(a, P(b.Right, b.floor+b.h*.38f, b.z), b.d*.38f, b.h*.43f, 1);
            Roof(a, new RoofShape(b.x, b.z, b.w*.5f+.22f, b.d*.5f+.23f, b.Top+.04f, .64f, .66f, .11f), p.roof, p.trim);
        }

        // A rear family room and a deep service wing enclose a yard. At the
        // street the gap between the two fence ends is centred on the normal door.
        static void CourtHouse(Form a, CultureStyle s, Pigments p,bool yardOnly)
        {
            if(!yardOnly)HousePavilion(a, s, p, Dwelling(.44f, .055f, .75f, 2.02f, 1.44f, 1.38f));
            Bay wing = Dwelling(-1.10f, .035f, -.07f, 1.02f, 2.23f, 1.01f);
            if (ModernDwelling(s))
            {
                // Utility room opening onto a covered laundry/veranda.
                Bay room = Dwelling(wing.x, wing.floor, .47f, wing.w, 1.14f, wing.h);
                Shell(a, room, p);
                a.Box(wing.x, wing.Top, wing.z, 1.25f, .14f, 2.47f, p.roof);
                GalleryPosts(a, wing, p, wing.Front, 2, wing.Top, false);
                a.Box(wing.x, .12f, wing.Front+.38f, 1.07f, .11f, .85f, p.baseStone);
                if (s == CultureStyle.Aosong)
                    a.Round(wing.x, wing.Top+.12f, .59f, .17f, .17f, .46f, .86f, p.beam, 8);
                else
                    a.Box(wing.x, wing.Top+.14f, .65f, .55f, .25f, .41f, p.wall);
            }
            else
            {
                bool stone = TerracedDwelling(s);
                Shell(a, wing, p, !stone, s == CultureStyle.Xizang || s == CultureStyle.Egypt ? .09f : 0);
                if (stone && s != CultureStyle.Roma && s != CultureStyle.India && s != CultureStyle.Aztec)
                    FlatParapet(a, wing, p.roof, p.wall, .15f);
                else
                {
                    float pitch = s == CultureStyle.Germanic || s == CultureStyle.Western ? .64f : .43f;
                    Pitched(a, wing, wing.w+.25f, wing.d+.28f, wing.Top, pitch, .82f, p.roof, p.beam, true);
                    if (s == CultureStyle.Germanic || s == CultureStyle.Slavonic || s == CultureStyle.Manzhou)
                        LogCourses(a, wing, p.beam);
                }
            }
            bool walled = ModernDwelling(s) || TerracedDwelling(s) || s == CultureStyle.Huaxia ||
                s == CultureStyle.Japan || s == CultureStyle.Shanhai || s == CultureStyle.Emperor;
            Vector3 left = P(-1.66f, 0, -1.55f), right = P(1.57f, 0, -1.55f);
            CourtEdge(a, left, P(-.16f, 0, left.z), p, walled);
            CourtEdge(a, P(1.04f, 0, right.z), right, p, walled);
            CourtEdge(a, right, P(right.x, 0, .12f), p, walled);
            a.Box(.44f, 0, -.03f, .79f, .08f, .44f, p.baseStone);
            if (!a.simple) Vessel(a, -.47f, 0, -.68f, .17f, .40f, p.beam);
        }

        static void CourtEdge(Form a, Vector3 from, Vector3 to, Pigments p, bool walled)
        {
            if (walled)
            {
                Vector3 mid = (from + to) * .5f;
                float w = Mathf.Abs(to.x-from.x)+.10f, d = Mathf.Abs(to.z-from.z)+.10f;
                a.Box(mid.x, 0, mid.z, w, .48f, d, p.wall);
                a.Box(mid.x, .47f, mid.z, w+.06f, .09f, d+.06f, p.roof);
                return;
            }
            int spans = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to)/.74f));
            for (int i=0; i<=spans; i++)
            {
                Vector3 peg = Vector3.Lerp(from, to, i/(float)spans);
                a.Box(peg.x, 0, peg.z, .095f, .55f, .095f, p.beam);
            }
            a.Beam(from+Vector3.up*.38f, to+Vector3.up*.38f, .085f, .088f, p.beam);
            if (!a.simple) a.Beam(from+Vector3.up*.18f, to+Vector3.up*.18f, .063f, .065f, p.trim);
        }

        // A raised dwelling shares its flank with a lower covered work gallery.
        // The short front flight leads directly from the door apron to the upper sill.
        static void GalleryHouse(Form a, CultureStyle s, Pigments p,bool yardOnly)
        {
            Bay upper = Dwelling(.41f, .79f, .40f, 2.02f, 1.84f, 1.23f);
            if (s == CultureStyle.ElfFancy)
            {
                for (int i=-1; i<=1; i+=2)
                    for (int j=-1; j<=1; j+=2)
                        a.Beam(P(upper.x+i*.94f, 0, upper.z+j*.76f), P(upper.x+i*.69f, .86f, upper.z+j*.64f),
                            .18f, .18f, p.beam);
                a.Round(upper.x, .68f, upper.z, 1.19f, 1.06f, .12f, 1, p.beam, 10);
            }
            else
            {
                Bay lower = Dwelling(upper.x, .03f, upper.z, 1.83f, 1.71f, .73f);
                Shell(a, lower, new Pigments(p.baseStone, p.beam, p.roof, p.trim, p.baseStone));
                a.Box(upper.x, .70f, upper.z, 2.16f, .14f, 1.99f, p.beam);
            }
            if(!yardOnly)HousePavilion(a, s, p, upper);
            const float left = -1.66f, join = -.49f, front = -1.05f, back = 1.19f, low = 1.38f, high = 1.88f;
            for (int i=0; i<=2; i++)
            {
                float z = Mathf.Lerp(front+.08f, back-.08f, i*.5f);
                a.Box(left+.08f, 0, z, .13f, low, .13f, p.beam);
            }
            a.Box((left+join)*.5f, .04f, (front+back)*.5f, join-left, .13f, back-front, p.baseStone);
            a.Box(left+.08f, .51f, .27f, .11f, .09f, 1.61f, p.beam);
            a.Box((left+join)*.5f, .15f, back-.11f, join-left, 1.19f, .15f, p.wall);
            Vector3 lf = P(left-.14f, low, front-.10f), lb = P(lf.x, low, back+.13f);
            Vector3 rf = P(join+.18f, high, lf.z), rb = P(rf.x, high, lb.z);
            a.Quad(lf, lb, rb, rf, Vector3.up, p.roof);
            a.Quad(lf, rf, rf-Vector3.up*.11f, lf-Vector3.up*.11f, Vector3.back, p.beam);
            a.Beam(lf, lb, .12f, .13f, p.beam);
            if (!a.simple)
                for (int i=1; i<=5; i++)
                    a.Beam(Vector3.Lerp(lf, lb, i/6f), Vector3.Lerp(rf, rb, i/6f), .036f, .042f, p.trim);
            a.Box(.41f, .66f, -.71f, 1.01f, .14f, .56f, p.beam);
            Steps(a, .41f, -.93f, .78f, .82f, .75f, a.simple ? 3 : 5);
        }

        // Two inhabited levels step back from the street. A side stair lands on
        // the uncovered portion of the roof, next to the smaller upper chamber.
        static void TerraceHouse(Form a, CultureStyle s, Pigments p,bool yardOnly)
        {
            Steps(a, 1.23f, -.78f, 1.13f, .70f, .97f, a.simple ? 4 : 6);
            if(yardOnly)return;
            Bay lower = Dwelling(.12f, .03f, .17f, 3.16f, 1.97f, .96f);
            Shell(a, lower, p, false, s == CultureStyle.Xizang || s == CultureStyle.Egypt ? .12f : 0);
            a.Box(lower.x, .95f, lower.z, lower.w+.12f, .18f, lower.d+.13f, p.roof);
            HousePavilion(a, s, p, Dwelling(-.60f, 1.13f, .45f, 1.53f, 1.27f, 1.01f));
            a.Box(.94f, 1.12f, 1.12f, 1.36f, .26f, .13f, p.wall);
            a.Box(1.69f, 1.12f, .17f, .12f, .26f, 1.98f, p.wall);
            for (int i=0; i<2; i++)
                a.Box(1.49f, 1.11f, -.54f+1.38f*i, .11f, .89f, .11f, p.beam);
            a.Box(1.03f, 1.96f, .17f, 1.11f, .10f, 1.63f, p.beam);
            int slats = a.simple ? 4 : 8;
            for (int i=0; i<slats; i++)
                a.Box(.54f+i*.98f/(slats-1), 2.055f, .17f, .071f, .07f, 1.72f, p.trim);
        }

        static void WalkUpHouse(Form a, CultureStyle s, Pigments p)
        {
            Bay lower = Dwelling(.04f, .025f, .13f, 3.22f, 2.12f, 1.07f);
            Shell(a, lower, p);
            a.Box(lower.x, 1.04f, .02f, 3.45f, .17f, 2.61f, p.beam);
            HousePavilion(a, s, p, Dwelling(.43f, 1.21f, .40f, 2.07f, 1.47f, 1.11f));
            a.Box(.04f, 1.22f, -1.22f, 3.17f, .42f, .10f, p.wall);
            a.Box(.04f, 1.61f, -1.22f, 3.27f, .08f, .14f, p.trim);
            for (int i=-1; i<=1; i+=2)
            {
                a.Box(.04f+i*1.55f, 1.21f, -.72f, .10f, .45f, .99f, p.wall);
                a.Box(.04f+i*1.40f, .05f, -1.17f, .14f, 1.01f, .15f, p.beam);
            }
            // The enclosed stairwell joins the upper landing on the west.
            a.Box(-1.01f, 1.21f, .54f, .90f, .72f, 1.12f, p.wall);
            a.Box(-1.01f, 1.91f, .54f, 1.04f, .12f, 1.26f, p.roof);
            a.Box(-1.01f, 1.57f, -.036f, .52f, .25f, .052f, p.beam);
            if (!a.simple)
                for (int i=0; i<7; i++)
                    a.Box(-1.36f+i*.46f, 1.30f, -1.282f, .26f, .20f, .028f, p.beam);
        }

        // Retain detached cooking lodges, courtyard wings, galleries and the
        // lower structure beneath a raised room. The main roof alone recedes.
        internal static Mesh CottageYard(string family,int variant)
        {
            var s=StyleOf(family);
            if(variant==2 && ModernDwelling(s))return null;
            var a=new Form(false);
            CottageYard(a,s,variant);
            return a.FinishBuilding("City / cottage yard");
        }

        static void CottageYard(Form a,CultureStyle s,int variant)
        {
            if(variant==2 && ModernDwelling(s))return;
            if(variant!=0)AlternateHouse(a,s,variant,true);
            else if(s==CultureStyle.Huaxia)Cottage(a,true);
            else CottageApron(a,Palette(s));
        }

        static void CottageApron(Form a,Pigments p)
        {
            a.Box(-.12f, 0, -1.03f, .81f, .09f, .37f, p.baseStone);
            Vessel(a, 1.10f, 0, -1.02f, .18f, .43f, p.beam);
        }

        static void CampHouse(Form a, CultureStyle s, Pigments p, int variant,bool yardOnly)
        {
            if (variant == 1)
            {
                // Main lodge and detached cooking or storage lodge share an open yard.
                if(!yardOnly)HousePavilion(a, s, p, CampMain(s,variant));
                HousePavilion(a, s, p, Dwelling(-1.04f, .015f, -.35f, 1.31f, 1.33f, .71f));
                CourtEdge(a, P(-1.62f,0,-1.46f), P(-.21f,0,-1.55f), p, false);
                CourtEdge(a, P(1.13f,0,-1.50f), P(1.62f,0,-.89f), p, false);
                if (!a.simple) Vessel(a, -.20f, 0, -.60f, .15f, .33f, p.baseStone);
                return;
            }
            // A single long lodge has a sheltered entrance and a curved side screen.
            // The felt dwelling keeps a round crown; its low covered passage faces south.
            bool felt = s == CultureStyle.Youmu || s == CultureStyle.WinterCamp;
            Bay main = CampMain(s,variant);
            if(!yardOnly)HousePavilion(a, s, p, main);
            float start = main.Front+.19f, end = -1.69f;
            if (felt || s == CultureStyle.Ojibwe)
            {
                BarrelPassage(a, main.x, end, start, s == CultureStyle.Ojibwe ? .85f : 1.00f, .82f, p);
            }
            else if (s == CultureStyle.Zulu)
            {
                Bay porch = Dwelling(main.x, 0, -1.12f, 1.08f, .83f, .45f);
                GrassDome(a, porch, p);
            }
            else
            {
                for (int side=-1; side<=1; side+=2)
                    a.Box(main.x+side*.52f, 0, end+.10f, .12f, .91f, .12f, p.beam);
                LeanTo(a, main.x, end, start, 1.29f, .96f, 1.35f, p.roof);
            }
            Vector3 front = P(-.72f,0,-1.21f), bend = P(-1.48f,0,-.52f), sideEnd = P(-1.49f,0,.80f), back = P(-.78f,0,1.55f);
            ShelterScreen(a, front, bend, p, felt);
            ShelterScreen(a, bend, sideEnd, p, felt);
            ShelterScreen(a, sideEnd, back, p, felt);
        }

        static void BarrelPassage(Form a, float x, float front, float back, float width, float h, Pigments p)
        {
            int hoops = a.simple ? 6 : 10;
            for (int i=0; i<hoops; i++)
            {
                float t = Mathf.PI*i/hoops, u = Mathf.PI*(i+1)/hoops;
                Vector3 l = P(x+width*.5f*Mathf.Cos(t), .08f+h*Mathf.Sin(t), front);
                Vector3 r = P(x+width*.5f*Mathf.Cos(u), .08f+h*Mathf.Sin(u), front);
                Vector3 run = Vector3.forward*(back-front);
                a.Quad(l, r, r+run, l+run, (l+r)*.5f-P(x,0,front), p.roof);
                a.Beam(l, r, .075f, .085f, p.beam);
                if (!a.simple) a.Beam(l+run*.5f, r+run*.5f, .038f, .044f, p.trim);
            }
        }

        static void ShelterScreen(Form a, Vector3 from, Vector3 to, Pigments p, bool felt)
        {
            Vector3 up = Vector3.up*.76f;
            if (felt)
            {
                Vector3 normal = Vector3.Cross(up, to-from).normalized;
                a.Quad(from, to, to+up, from+up, normal, p.wall);
                a.Quad(from, to, to+up, from+up, -normal, Shade(p.wall,-12));
            }
            else
            {
                int sticks = a.simple ? 4 : 8;
                for (int i=0; i<sticks; i++)
                {
                    Vector3 peg = Vector3.Lerp(from, to, i/(float)sticks);
                    a.Beam(peg, peg+up, .085f, .08f, (i&1)==0 ? p.wall : p.roof);
                }
            }
            a.Beam(from, from+up*1.12f, .105f, .11f, p.beam);
            a.Beam(from+up*.86f, to+up*.86f, .065f, .075f, p.beam);
        }
    }
}
