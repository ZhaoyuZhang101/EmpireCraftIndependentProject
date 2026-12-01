using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal enum FortPart { Curtain, Gatehouse, Leaf, ShutGate, Scaffold, GateScaffold }
        enum GateMechanism { Swing, Lift, Slide }
        static readonly Dictionary<(CultureStyle, bool, FortPart, float, bool, int, int, bool, int), Mesh> fortParts = new();
        static readonly Dictionary<(CultureStyle, bool, int, int, int, bool), Mesh> fortSides = new();
        static readonly Dictionary<(CultureStyle, bool, int, bool), Mesh> fortDoors =
            new Dictionary<(CultureStyle, bool, int, bool), Mesh>();

        internal static bool CampWallStyle(string family)
        {
            var style = StyleOf(family);
            return style == CultureStyle.Youmu || style == CultureStyle.WinterCamp || style == CultureStyle.Ojibwe
                || style == CultureStyle.Bantu || style == CultureStyle.Zulu ||
                style == CultureStyle.Neutral && !string.IsNullOrEmpty(family) &&
                EmpireCraft.Core.CityStyleSystem.Camp(EmpireCraft.Core.CityStyleSystem.Family(family));
        }

        internal static GameObject FortModel(Transform parent, string label, Mesh mesh) => Instance(parent, label, mesh);

        internal static Mesh FortMesh(string family, bool village, FortPart part, float length, bool simple, int tier = 1) =>
            FortMesh(StyleOf(family), village, part, length, simple, tier);

        internal static Mesh FortSectionMesh(string family, bool village, int side, int index, bool simple, int tier,
            byte plan = 1, int damage = 0, bool bridgeAvailable = true)
        {
            var section = TownFortifications.For(village).Sections[side*TownFortifications.SectionsPerSide+index];
            return FortMesh(StyleOf(family), village, section.Gate ? FortPart.Gatehouse : FortPart.Curtain, section.Length,
                simple, tier, index-2, section.Gate && bridgeAvailable && TownWallWalk.HasGateBridge(village,plan,side),
                section.Gate ? 0 : Mathf.Clamp(damage, 0, 3));
        }

        static Mesh FortMesh(CultureStyle style, bool village, FortPart part, float length, bool simple, int tier,
            int wing = 0, bool bridge = false, int damage = 0)
        {
            tier = Mathf.Clamp(tier, 1, TownFortifications.MaxTier);
            var key = (style, village, part, length, simple, tier, wing, bridge, damage);
            if (fortParts.TryGetValue(key, out var mesh) && mesh) return mesh;
            var art = new Form(simple);
            var palette = style == CultureStyle.Huaxia ? new Pigments(Earth, Timber, Slate, Lacquer, Stone) : Palette(style);
            bool timber = village || style is CultureStyle.Youmu or CultureStyle.WinterCamp or CultureStyle.Ojibwe
                or CultureStyle.Bantu or CultureStyle.Zulu or CultureStyle.Viking or CultureStyle.Slavonic or CultureStyle.Germanic;
            switch (part)
            {
                case FortPart.Curtain:
                    if (damage == 3) BreachRemains(art, palette, style, length, timber, village, tier);
                    else
                    {
                        Curtain(art, palette, style, length, timber, village, tier, wing, damage);
                        WallGallery(art, palette, length, timber, village, wing, damage);
                    }
                    break;
                case FortPart.Gatehouse:
                    Gatehouse(art, palette, style, timber, village, tier);
                    if (bridge) GateGallery(art,palette,village);
                    break;
                case FortPart.Leaf:
                    GateLeaf(art, palette, style, village, tier);
                    break;
                case FortPart.ShutGate:
                    art.Box(0, .04f, 0, 2 * TownFortifications.PortalHalf, GateSpring(village,tier)-.12f, .20f, palette.beam);
                    break;
                case FortPart.GateScaffold:
                    GateScaffold(art,village,tier);
                    break;
                case FortPart.Scaffold:
                    WallScaffold(art, length);
                    if (tier > 1)
                    {
                        float lift = .68f * tier;
                        art.Box(0, 1.1f + lift, .98f, length * .89f, .12f, .55f, LightWood);
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            art.Box(sign * length * .4f, 1.4f, .78f, .11f, lift + .53f, .11f, Timber);
                            art.Beam(P(sign * length * .4f, 1.84f + lift, .79f), P(0, 2.32f + lift, .79f), .09f, .09f, Timber);
                        }
                        int blocks = Mathf.Max(2, Mathf.RoundToInt(length / .91f));
                        for (int i = 0; i < blocks; i++)
                            art.Box(length * ((i + .5f) / blocks - .5f) * .79f, 1.21f + lift, .99f,
                                length * .77f / blocks, .19f + (i % 3) * .09f, .29f, StoneCap);
                    }
                    break;
            }
            return fortParts[key] = art.Finish(style + " " + part + " " + tier +
                (damage > 0 ? " · damage " + damage : "") + (simple ? " · regional" : ""));
        }

        // One cached, progressively revealed draw per regional side. All five sections reuse the actual metre layout.
        internal static Mesh FortSideMesh(string family, bool village, int side, int tier = 1,
            int rebuilt = TownFortifications.SectionsPerSide, byte plan = 1, int damage = 0, Mesh damagedMesh = null)
        {
            var style = StyleOf(family);
            if (tier <= 1) { tier = 1; rebuilt = TownFortifications.SectionsPerSide; }
            else if (rebuilt == 0) { tier--; rebuilt = TownFortifications.SectionsPerSide; }
            var key = (style, village, village ? side : side % 2, tier, rebuilt, TownWallWalk.HasGateBridge(village,plan,side));
            if (damage == 0 && fortSides.TryGetValue(key, out var intact) && intact) return intact;
            var layout = TownFortifications.For(village);
            var pieces = new CombineInstance[TownFortifications.SectionsPerSide];
            var entry = layout.Sections[TownFortifications.GateSection(side)];
            bool bridgeAvailable = ((damage >> 2) & 3) != 3 && ((damage >> 6) & 3) != 3;
            for (int j = 0; j < pieces.Length; j++)
            {
                var section = layout.Sections[side * pieces.Length + j];
                float center = Vector2.Dot(section.Center - entry.Center, entry.Tangent);
                pieces[j] = new CombineInstance {
                    mesh = FortSectionMesh(family, village, side, j, true, j < rebuilt ? tier : tier - 1, plan,
                        (damage >> (j * 2)) & 3, bridgeAvailable),
                    transform = Matrix4x4.Translate(Vector3.right * center)
                };
            }
            // Undamaged sides are shared worldwide. Each damaged side reuses one view-owned mesh as hits accumulate.
            var mesh = damage != 0 && damagedMesh ? damagedMesh : new Mesh {
                name = style + " regional curtain and gate", hideFlags = HideFlags.DontSave };
            if (mesh == damagedMesh) mesh.Clear();
            mesh.CombineMeshes(pieces, true, true, false);
            var reveal = mesh.uv;
            int vertex = 0;
            for (int j = 0; j < pieces.Length; j++)
                for (int i = 0; i < pieces[j].mesh.vertexCount; i++, vertex++)
                    reveal[vertex].x = (j + reveal[vertex].x) / pieces.Length;
            mesh.uv = reveal;
            if (damage == 0) fortSides[key] = mesh;
            return mesh;
        }

        // Two leaves are a single shared regional draw once a gate reaches either stop.
        internal static Mesh RegionalGateDoors(string family, bool village, int tier, bool open)
        {
            var style = StyleOf(family);
            var key = (style, village, tier, open);
            if (fortDoors.TryGetValue(key, out var mesh) && mesh) return mesh;
            var leaf = FortMesh(style, village, FortPart.Leaf, 0, true, tier);
            var pair = new CombineInstance[2];
            for (int i = 0; i < 2; i++)
            {
                FortLeafPose(family,tier,i==0,open?1:0,out var p,out var q);
                pair[i] = new CombineInstance { mesh = leaf, transform = Matrix4x4.TRS(p,q,Vector3.one) };
            }
            mesh = new Mesh { name = style + " gate leaves " + tier + (open ? " open" : " shut"), hideFlags = HideFlags.DontSave };
            mesh.CombineMeshes(pair, true, true, false);
            return fortDoors[key] = mesh;
        }

        static GateMechanism Mechanism(CultureStyle style, int tier)
        {
            if (tier < 2) return GateMechanism.Swing;
            if (style is CultureStyle.Corporate or CultureStyle.Aosong or CultureStyle.China) return GateMechanism.Slide;
            if (style is CultureStyle.Western or CultureStyle.Frankish or CultureStyle.Emperor ||
                tier == 3 && style is CultureStyle.Roma or CultureStyle.Persepolis) return GateMechanism.Lift;
            return GateMechanism.Swing;
        }

        internal static void FortLeafPose(string family, int tier, bool left, float opening, out Vector3 position, out Quaternion rotation)
        {
            const float half = TownFortifications.PortalHalf;
            float side = left ? -1 : 1, angle = left ? 0 : 180;
            position = Vector3.right * (side * half);
            switch (Mechanism(StyleOf(family), tier))
            {
                case GateMechanism.Slide: position.x += side * (half + .11f) * opening; break;
                case GateMechanism.Lift: position.y += (2.60f + (tier-2) * .12f) * opening; break;
                default: angle += side * 90 * opening; break;
            }
            rotation = Quaternion.Euler(0, angle, 0);
        }

        static float WallHeight(bool village, int tier) => TownWallWalk.DeckHeight(village) - .18f + .045f * (tier - 1);
        static float GateSpring(bool village, int tier) => (village ? 2.55f : 2.67f) + .16f * (tier - 1);

        static void Curtain(Form a, Pigments p, CultureStyle style, float length, bool timber, bool village, int tier, int wing, int damage)
        {
            const float skin = -.245f;
            float h = WallHeight(village, tier), d = village ? .19f : .21f;
            float entry = TownWallWalk.PostX(length, wing);
            float wound = damage == 1 ? Mathf.Min(length*.35f, Mathf.Max(.60f,length*.14f)) :
                damage == 2 ? Mathf.Min(length*.42f, Mathf.Max(.90f,length*.27f)) : 0;
            bool OverStair(float x,float halfWidth) => Mathf.Abs(wing)==1 &&
                (x-TownWallWalk.EntryX(length,wing))*wing > -halfWidth-.20f &&
                (x-TownWallWalk.LandingX(length,wing))*wing < halfWidth+.20f;
            // The outer curtain leaves an inner recess for a real stair. Its ground
            // projection stays inside the wall strip already blocked on the town grid.
            if (damage > 0)
                FracturedCurtain(a,p,length,h,d,skin,wound,entry,timber,tier,damage);
            else if (timber)
            {
                int count = Mathf.CeilToInt(length / (a.simple ? .55f : .35f));
                float step = length / count;
                for (int i = 0; i < count; i++)
                {
                    float x = -length * .5f + (i + .5f) * step, top = h + (i % 3) * .055f;
                    if (Mathf.Abs(x-entry) < step*.51f+.26f) top = h-.27f;
                    uint wood = Shade(p.beam, i % 4 * 6 - 5);
                    a.Round(x, -.12f, skin, step * .57f, d * .42f, top + .12f, 1, wood, a.simple ? 4 : 7);
                    a.Round(x, top, skin, step * .57f, d * .42f, .24f, .04f, Shade(wood, 17), a.simple ? 4 : 7);
                }
                a.Box(0, .45f, skin+.09f, length, .14f, .06f, Shade(p.beam, -12));
                a.Box(0, h - .36f, skin+.09f, length, .15f, .06f, Shade(p.beam, -12));
                if (tier >= 2) a.Box(0, -.10f, skin, length, tier == 2 ? .55f : .94f, d, p.baseStone);
            }
            else
            {
                Taper(a, 0, -.14f, skin, length, d, h + .14f, length, d * .81f, Shade(p.wall, -9));
                a.Box(0, -.12f, skin, length, .48f, d + .025f, p.baseStone);
                if (!a.simple)
                {
                    int courses = 3 + tier, blocks = Mathf.Max(2, Mathf.RoundToInt(length / 1.14f));
                    for (int j = 0; j < courses; j++)
                    {
                        float y = .46f + (h - .54f) * j / courses;
                        float front = skin-Mathf.Lerp(d * .5f, d * .405f, y / h);
                        a.Box(0, y, front, length, .026f, .03f, Shade(p.wall, -29));
                        for (int i = 0; i < blocks; i++)
                            a.Box(-length * .5f + length * (i + .22f + .43f * (j & 1)) / blocks,
                                y, front + .007f, .026f, (h - .54f) / courses, .032f, Shade(p.wall, -23));
                    }
                }
            }
            if (damage == 0) a.Box(0, h - .08f, skin, length, .16f, d + .04f, timber ? p.beam : p.baseStone);
            else ShoulderCourse(a,length,wound,h-.08f,skin,.16f,d+.04f,timber?p.beam:p.baseStone);
            int bays = Mathf.Max(2, Mathf.RoundToInt(length / (tier == 1 ? 1.40f : 1.14f)));
            float spacing = length / bays;
            for (int i = 0; i < bays; i++)
            {
                float x = -length*.5f + spacing*(i+.5f);
                if ((damage == 0 || Mathf.Abs(x) > wound + spacing*.40f) &&
                    Mathf.Abs(x-entry) > spacing*.38f+.26f && !OverStair(x,spacing*.40f))
                    Crown(a,style,p,x,h+.08f,spacing*.70f,tier,skin);
            }
            // Civilization-specific exterior curtain defenses (护城河 / 扇坡石垣 / 马面 / 双壕拒马 / 干壕斜坡 / 鹿砦土壕)
            if (damage < 3)
                AddCivCurtainDefenses(a, p, style, length, tier, h, skin, wing, village, seawall: false, isExpansion: false);

            // Short rebuilt stretches keep an outboard bastion clear of the ladder landing.
            if (tier < 3) return;
            float bastion = Mathf.Min(1.20f, length*.30f);
            float tower = entry >= 0 ? -(length-bastion)*.43f : (length-bastion)*.43f;
            if ((damage == 0 || Mathf.Abs(tower) > wound + bastion*.5f) &&
                Mathf.Abs(tower-entry) > bastion*.5f+.28f && !OverStair(tower,bastion*.5f))
            {
                Taper(a,tower,h-.48f,skin,bastion*.78f,.24f,.35f,bastion,.34f,p.baseStone);
                a.Box(tower,h-.15f,skin,bastion,.41f,.35f,timber?p.beam:p.wall);
                Crown(a,style,p,tower,h+.26f,bastion*.68f,tier,skin);
            }
        }

        static void WallGallery(Form a, Pigments p, float length, bool timber, bool village, int wing, int damage)
        {
            float height = TownWallWalk.DeckHeight(village), depth = TownWallWalk.DeckDepth, width = TownWallWalk.DeckWidth;
            uint flooring = timber ? LightWood : p.baseStone;
            a.Box(0,height-.12f,depth,length,.12f,width,flooring);
            int bays = Mathf.Max(2,Mathf.CeilToInt(length/(timber?1.23f:1.45f)));
            float bay = length/bays;
            for (int i=0;i<bays;i++)
            {
                float x = -length*.5f+(i+.5f)*bay;
                bool stairwell=Mathf.Abs(wing)==1 &&
                    (x-TownWallWalk.EntryX(length,wing))*wing>-.27f && (x-TownWallWalk.LandingX(length,wing))*wing<.27f;
                if (!stairwell)
                {
                    a.Beam(P(x,height-.58f,-.12f),P(x,height-.16f,depth+.22f),.10f,.12f,timber?p.beam:p.baseStone);
                    if (damage>0)
                        a.Box(x,-.06f,-.12f,.105f,height-.47f,.095f,timber?p.beam:p.baseStone);
                }
                if (!a.simple)
                    a.Box(x,height-.002f,depth,.018f,.004f,width*.98f,Shade(flooring,-20));
            }
            // The inside handrail has a gap at the gate end for the overhead gate passage.
            float railStart=-length*.5f, railEnd=length*.5f;
            if (wing==-1) railEnd-=.68f;
            if (wing==1) railStart+=.68f;
            float railZ=depth+width*.5f-.012f, railLength=railEnd-railStart;
            a.Box((railStart+railEnd)*.5f,height+.45f,railZ,railLength,.055f,.065f,p.beam);
            for (int i=0;i<=bays;i++)
                a.Box(Mathf.Lerp(railStart+.035f,railEnd-.035f,i/(float)bays),height,railZ,.060f,.48f,.064f,p.beam);

            // A flat fighting bay connects the outer lip to the rear gallery.
            float post=TownWallWalk.PostX(length,wing);
            a.Box(post,height-.10f,(TownWallWalk.OuterLip+depth)*.5f,.47f,.10f,depth-TownWallWalk.OuterLip,flooring);
            if (Mathf.Abs(wing)!=1) return;
            float foot=TownWallWalk.EntryX(length,wing), landing=TownWallWalk.LandingX(length,wing);
            var low=P(foot,0,TownWallWalk.StairDepth); var high=P(landing,height,TownWallWalk.StairDepth);
            GallerySpan(a,low,high,TownWallWalk.StairWidth,.08f,timber?p.beam:p.baseStone);
            // Solid stone/wood treads flank the inclined centre board. Their top
            // edges meet the real walking plane without a jump between height samples.
            int steps=Mathf.CeilToInt(height/.215f);
            float stride=Mathf.Abs(landing-foot)/steps;
            for (int i=1;i<=steps;i++)
            {
                var edge=Vector3.Lerp(low,high,i/(float)steps);
                for (int j=-1;j<=1;j+=2)
                    a.Box(edge.x-wing*stride*.5f,edge.y-.055f,edge.z+j*.13f,stride,.055f,.095f,flooring);
            }
            a.Box(landing+wing*.14f,height-.10f,(TownWallWalk.StairDepth+depth)*.5f,
                .28f,.10f,depth-TownWallWalk.StairDepth+TownWallWalk.StairWidth,flooring);
        }

        static void GallerySpan(Form a,Vector3 start,Vector3 end,float width,float thickness,uint color)
        {
            var edge=new Vector3(end.z-start.z,0,start.x-end.x).normalized*(width*.5f);
            var down=Vector3.down*thickness;
            var left=start-edge; var right=start+edge; var farLeft=end-edge; var farRight=end+edge;
            a.Quad(left,right,farRight,farLeft,Vector3.up,color);
            a.Quad(left+down,farLeft+down,farRight+down,right+down,Vector3.down,Shade(color,-18));
            a.Quad(left,farLeft,farLeft+down,left+down,-edge,color);
            a.Quad(right,right+down,farRight+down,farRight,edge,color);
            a.Quad(left,left+down,right+down,right,start-end,color);
            a.Quad(farLeft,farRight,farRight+down,farLeft+down,end-start,color);
        }

        static void GateGallery(Form a,Pigments p,bool village)
        {
            float h=TownWallWalk.DeckHeight(village), end=TownWallWalk.BridgeEnd, bend=TownWallWalk.BridgeBend, z=TownWallWalk.BridgeDepth;
            void Span(float x1,float z1,float x2,float z2) => GallerySpan(a,P(x1,h,z1),P(x2,h,z2),.48f,.11f,p.beam);
            for (int sign=-1;sign<=1;sign+=2)
            {
                Span(sign*end,TownWallWalk.DeckDepth,sign*end,1.26f);
                Span(sign*end,1.26f,sign*bend,z);
                a.Box(sign*end,h-.11f,1.26f,.48f,.11f,.48f,p.beam);
                a.Box(sign*bend,h-.11f,z,.48f,.11f,.48f,p.beam);
                // Cantilever the bridge from the existing piers above mounted headroom.
                a.Beam(P(sign*1.91f,h-.18f,.32f),P(sign*bend,h-.12f,z),.12f,.11f,p.beam);
            }
            Span(-bend,z,bend,z);
        }

        // Repeated parapets retain their relief and profile in the regional mesh.
        static void Crown(Form a, CultureStyle s, Pigments p, float x, float y, float w, int tier, float z = -.07f)
        {
            float h = .28f + tier * .085f;
            void Box(float dx, float dy, float width, float height, float depth, uint color) =>
                a.Box(x + dx, y + dy, z, width, height, depth, color);
            void Cone(float dx, float dy, float radius, float height, int sides, uint color) =>
                a.Round(x + dx, y + dy, z, radius, radius, height, .04f, color, sides);
            void Cap(float dy, float width, float height, float top, uint color) =>
                Taper(a, x, y + dy, z, width, .38f, height, top, .23f, color);
            void Horn(float sign, float rise, uint color) =>
                a.Beam(P(x + sign * w * .11f, y + h * .54f, z), P(x + sign * w * .47f, y + rise, z), .082f, .10f, color);
            switch (s)
            {
                case CultureStyle.Huaxia: Box(0, 0, w, h, .34f, p.wall); Box(0, h, w + .10f, .07f, .39f, p.baseStone); break;
                case CultureStyle.Japan: Box(0, 0, w * .75f, h, .27f, p.wall); Cap(h, w + .18f, .17f, w * .78f, p.roof); break;
                case CultureStyle.Manzhou: Box(0, 0, .14f, h + .15f, .18f, p.beam); Horn(-1, h, p.trim); Horn(1, h, p.trim); break;
                case CultureStyle.Xizang: Cap(0, w, h, w * .69f, p.wall); Box(0, h - .09f, w * .78f, .12f, .30f, p.trim); Box(0, h + .02f, .065f, .25f, .055f, p.beam); break;
                case CultureStyle.Shanhai: Cap(0, w * .70f, h * .7f, w * .32f, p.roof); Horn(-1, h + .23f, p.trim); Horn(1, h + .23f, p.trim); break;
                case CultureStyle.China: Box(-w * .31f, 0, .15f, h, .27f, p.baseStone); Box(w * .31f, 0, .15f, h, .27f, p.baseStone); Box(0, h, w, .10f, .30f, p.trim); break;
                case CultureStyle.Aosong: Box(0, h, w, .075f, .28f, p.beam); a.Beam(P(x-w*.42f,y,z),P(x+w*.42f,y+h,z),.075f,.12f,p.trim); break;
                case CultureStyle.Youmu: Cone(-w*.20f,0,.10f,h+.23f,5,p.beam); Cone(w*.20f,0,.09f,h,5,p.beam); Box(0,h*.48f,w*.64f,.07f,.14f,p.trim); break;
                case CultureStyle.WinterCamp: Box(0,0,w*.76f,h,.32f,p.beam); Cap(h,w+.13f,.22f,.04f,p.roof); break;
                case CultureStyle.India: a.Round(x,y,z,w*.23f,.16f,h,.83f,p.wall,8); a.Round(x,y+h,z,w*.32f,.21f,.15f,.49f,p.roof,8); Cone(0,h+.15f,.05f,.18f,6,p.trim); break;
                case CultureStyle.Arab: Box(0,0,w,h*.38f,.34f,p.wall); Box(0,h*.38f,w*.72f,h*.35f,.31f,p.wall); Cap(h*.72f,w*.51f,.24f,.04f,p.wall); break;
                case CultureStyle.Kosher: Box(-w*.26f,0,w*.41f,h,.34f,p.baseStone); Box(w*.26f,0,w*.41f,h,.34f,p.baseStone); Box(0,h*.71f,w,.14f,.36f,p.wall); break;
                case CultureStyle.Persepolis: Box(0,0,w*.38f,h*.62f,.32f,p.wall); Horn(-1,h+.08f,p.beam); Horn(1,h+.08f,p.beam); break;
                case CultureStyle.Egypt: Cap(0,w*.64f,h,w,p.wall); Box(0,h,w+.08f,.085f,.42f,p.trim); break;
                case CultureStyle.Swahili: a.Round(x,y,z,w*.30f,.17f,h,.65f,p.wall,8); Cone(0,h,w*.18f,.23f,8,p.wall); break;
                case CultureStyle.Bantu: for(int j=-1;j<=1;j++) a.Round(x+j*w*.24f,y,z,.09f,.12f,h+.09f*(1-j*j),.68f,p.beam,5); break;
                case CultureStyle.Zulu: a.Round(x,y,z,w*.32f,.09f,h*.55f,1.3f,p.trim,6); Cone(0,h*.55f,w*.35f,h*.58f,5,p.beam); break;
                case CultureStyle.Ojibwe: Cap(0,w*.77f,h*.50f,w*.65f,p.wall); a.Beam(P(x-w*.34f,y+h*.35f,z),P(x,y+h+.09f,z),.11f,.14f,p.beam); Horn(1,h,p.beam); break;
                case CultureStyle.Aztec: Box(0,0,w,h*.37f,.38f,p.wall); Box(-w*.14f,h*.36f,w*.7f,h*.39f,.34f,p.wall); Box(-w*.28f,h*.75f,w*.43f,h*.36f,.29f,p.trim); break;
                case CultureStyle.Roma: Cap(0,w,h*.7f,w*.88f,p.wall); a.Round(x,y+h*.69f,z,w*.44f,.18f,.13f,.76f,p.roof,8); break;
                case CultureStyle.Germanic: Box(0,0,w*.84f,h,.28f,p.wall); a.Beam(P(x-w*.4f,y,z-.15f),P(x+w*.4f,y+h,z-.15f),.087f,.062f,p.beam); break;
                case CultureStyle.Viking: Box(0,0,.13f,h*.73f,.16f,p.beam); Horn(1,h+.19f,p.trim); Cone(w*.47f,h+.11f,.082f,.17f,5,p.trim); break;
                case CultureStyle.Slavonic: a.Round(x,y,z,w*.26f,.16f,h,.87f,p.beam,6); Cap(h,w*.76f,.23f,w*.12f,p.roof); break;
                case CultureStyle.Frankish: a.Round(x,y,z,w*.23f,.19f,h,.96f,p.wall,8); Cone(0,h,w*.34f,.30f,8,p.roof); break;
                case CultureStyle.Western: Box(0,0,w*.85f,h,.34f,p.baseStone); Box(-w*.24f,h,w*.33f,.15f,.35f,p.wall); Box(w*.24f,h,w*.33f,.15f,.35f,p.wall); break;
                case CultureStyle.Emperor: Cap(0,w*.89f,h*.67f,w*.35f,p.baseStone); Cone(0,h*.67f,w*.20f,h+.17f,4,p.trim); break;
                case CultureStyle.ElfFancy: Horn(-1,h+.11f,p.roof); Horn(1,h+.28f,p.roof); Cap(0,w*.37f,h*.68f,w*.17f,p.beam); break;
                case CultureStyle.Corporate: Box(0,0,w*.89f,.10f,.28f,p.beam); Box(w*.25f,.08f,.10f,h,.27f,p.baseStone); Box(0,h,w*.94f,.13f,.32f,p.trim); break;
                default: Box(0,0,w*.74f,h,.30f,p.baseStone); break;
            }
        }

        static void Gatehouse(Form a, Pigments p, CultureStyle s, bool timber, bool village, int tier)
        {
            const float portal = TownFortifications.PortalHalf, outer = TownFortifications.GateHalf;
            float pier = (outer + portal) * .5f, width = outer - portal;
            float spring = GateSpring(village,tier);
            bool arch = !timber && s is CultureStyle.Roma or CultureStyle.Frankish or CultureStyle.Western or CultureStyle.India or
                CultureStyle.Arab or CultureStyle.Kosher or CultureStyle.Persepolis or CultureStyle.Swahili or CultureStyle.Emperor;
            float crown = spring + (arch ? .80f : .22f), deck = crown + .19f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * pier;
                Taper(a,x,-.12f,0,width,.66f,deck+.12f,width-.09f,.59f,timber?p.beam:p.wall);
                a.Box(x,-.12f,0,width,.45f,.66f,p.baseStone);
                a.Box(x,spring-.06f,0,width+.09f,.16f,.75f,p.trim);
                if (tier >= 2)
                {
                    a.Beam(P(x,spring-.44f,-.28f),P(x,spring+.04f,-.54f),.18f,.17f,p.beam);
                    a.Box(x,spring+.05f,0,width+.17f,.23f,1.04f,p.baseStone);
                }
            }
            if (arch)
            {
                int count = a.simple ? 8 : 14;
                float Arc(float x) => spring + .62f * Mathf.Sqrt(Mathf.Max(0,1-x*x/(portal*portal)));
                for (int i = 0; i < count; i++)
                {
                    float x0=-portal+i*2*portal/count,x1=-portal+(i+1)*2*portal/count,y0=Arc(x0),y1=Arc(x1);
                    uint stone=Shade(p.baseStone,(i%3)*6-5);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        float z=sign*.35f;
                        a.Quad(P(x0,y0,z),P(x1,y1,z),P(x1,crown,z),P(x0,crown,z),Vector3.forward*sign,stone);
                    }
                    a.Quad(P(x0,y0,-.35f),P(x0,y0,.35f),P(x1,y1,.35f),P(x1,y1,-.35f),Vector3.down,stone);
                }
            }
            else a.Box(0,spring,0,2*outer,.25f,.67f,p.beam);
            a.Box(0,crown-.03f,0,2*outer+.17f,.23f,1.03f,p.beam);
            float w = tier == 1 ? 2.35f : tier == 2 ? 3.95f : 2.86f;
            float d = tier == 1 ? .98f : tier == 2 ? 1.29f : 1.49f;
            var watch = new Bay(TownBuildingKind.Watchtower,0,deck,0,w,d,.53f + .31f*(tier-1));
            if (s == CultureStyle.Huaxia)
            {
                Shell(a,watch,p,true);
                Roof(a,new RoofShape(0,0,w*.58f+.12f,d*.58f+.13f,watch.Top,.58f,.75f,.17f),Slate,StoneCap);
                if (tier == 3) Roof(a,new RoofShape(0,0,w*.44f,d*.43f,watch.Top+.51f,.54f,.77f,.11f),Slate,StoneCap);
            }
            else Pavilion(a,s,p,watch);
            // Civilization-specific exterior gatehouse defenses (瓮城箭楼 / 护城河石桥 / 吊桥双圆塔 / 升形虎口 / 塔门等)
            AddCivGateDefenses(a, p, s, tier, spring, village, seawall: false, harborPier: false);

            if (tier < 2) return;
            for (int sign=-1;sign<=1;sign+=2)
            {
                float x=sign*pier;
                a.Box(x,deck,0,.87f,.43f,1.0f,p.baseStone);
                Crown(a,s,p,x,deck+.43f,.74f,tier);
                if (tier < 3) continue;
                Taper(a,x,deck+.38f,0,1.03f,1.14f,.85f,.83f,.88f,p.wall);
                a.Box(x,deck+1.20f,0,1.09f,.15f,1.16f,p.beam);
                Crown(a,s,p,x,deck+1.35f,.96f,3);
                a.Box(x,deck+.68f,-.53f,.11f,.36f,.041f,Shade(p.beam,-29));
            }
            if (Mechanism(s,tier)==GateMechanism.Lift)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    a.Box(sign*(portal+.10f),.10f,-.10f,.115f,deck+1.34f,.16f,p.beam);
                    a.Box(sign*portal*.52f,deck+.63f,-.36f,.048f,.73f,.05f,p.beam);
                    a.Box(sign*portal*.52f,deck+1.26f,-.18f,.31f,.24f,.37f,p.trim);
                }
                a.Box(0,deck+1.27f,-.10f,2*portal+.33f,.18f,.23f,p.trim);
            }
            else if (Mechanism(s,tier)==GateMechanism.Slide)
            {
                a.Box(0,spring+.07f,-.37f,2*outer+.86f,.16f,.16f,p.baseStone);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    a.Box(sign*(outer-.21f),.37f,-.31f,.32f,spring-.41f,.13f,p.beam);
                    a.Box(sign*(outer-.21f),spring-.17f,-.36f,.48f,.31f,.29f,p.trim);
                }
            }
        }

        static void GateLeaf(Form a, Pigments p, CultureStyle style, bool village, int tier)
        {
            const float width = TownFortifications.PortalHalf;
            float height = GateSpring(village, tier) - .12f;
            var mechanism = Mechanism(style, tier);
            bool rusticTimber = village || style is CultureStyle.Youmu or CultureStyle.WinterCamp or CultureStyle.Ojibwe
                or CultureStyle.Bantu or CultureStyle.Zulu or CultureStyle.Viking or CultureStyle.Slavonic or CultureStyle.Germanic;
            bool redLacquerGate = !village && style is CultureStyle.Huaxia or CultureStyle.Shanhai or CultureStyle.Manzhou;
            uint slabCol = redLacquerGate ? BlendHex(Lacquer, DarkWood, 0.28f) : Shade(p.beam, -16);
            uint bandCol = redLacquerGate ? 0x3b332d : (rusticTimber ? Shade(p.beam, -26) : Shade(p.baseStone, -24));
            uint studCol = redLacquerGate ? Gold : p.trim;

            float solid = mechanism == GateMechanism.Lift ? 1.07f : height;
            a.Box(width * .5f, .04f, 0, width, solid, .102f, slabCol);
            int planks = a.simple ? 3 : 5 + tier;
            for (int i = 0; i < planks; i++)
            {
                float plank = width / planks;
                a.Box(plank * (i + .5f), .04f, 0, mechanism == GateMechanism.Lift ? plank * .28f : plank - .008f,
                    height, .12f, Shade(slabCol, (i % 3) * 5 - 3));
            }

            // Build symmetrical structural vertical stiles, horizontal iron strap rails & cultural hardware on BOTH faces
            // so the right leaf (rotated 180 deg around Y in FortLeafPose) displays identical flush exterior studs & knockers!
            for (int face = -1; face <= 1; face += 2)
            {
                float z = face * .071f;
                // Plumb outer hinge stile + center meeting stile (makes closed double doors read dead-flat & squarely shut!)
                a.Box(.055f, .04f, z, .11f, height, .046f, bandCol);
                a.Box(width - .048f, .04f, z, .096f, height, .048f, bandCol);
                // Bottom threshold rail, mid lock bar & top lintel rail
                a.Box(width * .5f, .18f, z, width, .11f, .048f, bandCol);
                a.Box(width * .5f, height - .18f, z, width, .11f, .048f, bandCol);
                a.Box(width * .5f, height * .52f, z, width, .095f, .054f, bandCol);
                // Heavy wrought-iron hinge straps on the outer hinge edge
                a.Box(width * .20f, .44f, z, width * .36f, .085f, .054f, bandCol);
                a.Box(width * .20f, height - .48f, z, width * .36f, .085f, .054f, bandCol);
                if (tier == 3 && !a.simple)
                    for (int i = 0; i < 4; i++)
                        a.Box((i + .5f) * width / 4, height * .52f - .015f, face * .098f, .052f, .12f, .030f, studCol);

                float front = face * .092f;
                if (style is CultureStyle.Huaxia or CultureStyle.Shanhai or CultureStyle.Japan or CultureStyle.Manzhou)
                {
                    // Orderly rows of gilded bronze gate studs (门钉) + lion-head knocker ring (铺首衔环) on BOTH leaves!
                    int columns = a.simple ? 2 : 3 + tier, rows = a.simple ? 2 : 2 + tier;
                    for (int r = 0; r < rows; r++)
                    for (int c = 0; c < columns; c++)
                        a.Box(.16f + (width - .32f) * (c + .5f) / columns, .34f + (height - .68f) * (r + .5f) / rows, front,
                            style == CultureStyle.Japan ? .095f : .058f, .058f, .036f, studCol);
                    float cx = width * .76f, cy = height * .46f;
                    a.Box(cx, cy, front, .16f, .16f, .028f, bandCol);
                    for (int i = 0; i < 8; i++)
                    {
                        float ang = i * Mathf.PI * .25f, next = (i + 1) * Mathf.PI * .25f;
                        a.Beam(P(cx + .09f * Mathf.Cos(ang), cy + .10f * Mathf.Sin(ang), front + face * .016f),
                            P(cx + .09f * Mathf.Cos(next), cy + .10f * Mathf.Sin(next), front + face * .016f), .028f, .025f, Gold);
                    }
                }
                else if (style is CultureStyle.Arab or CultureStyle.Kosher or CultureStyle.India or CultureStyle.Persepolis or CultureStyle.Swahili)
                {
                    float cx = width * .52f, y = height * .52f;
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        a.Beam(P(cx + sign * width * .26f, y - .22f, front), P(cx + sign * width * .26f, y + .14f, front), .050f, .026f, p.trim);
                        a.Beam(P(cx + sign * width * .26f, y + .14f, front), P(cx, y + .42f, front), .050f, .026f, p.trim);
                    }
                }
                else if (rusticTimber)
                {
                    int ribs = a.simple ? 2 : 3 + tier;
                    for (int i = 0; i < ribs; i++)
                    {
                        float x = .18f + (width - .36f) * (i + .5f) / ribs;
                        a.Box(x, .32f, front, .058f, height - .62f, .030f, bandCol);
                    }
                }
                else if (style is CultureStyle.Corporate or CultureStyle.China or CultureStyle.Aosong)
                {
                    for (int i = 0; i < 2 + tier; i++)
                        a.Box(width * .50f, height * .42f + i * .10f, front, width * .58f, .042f, .036f, p.baseStone);
                }
                else if (tier >= 2)
                {
                    // European / Roman iron diamond boss & vertical iron straps
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        a.Beam(P(width * .50f, .62f, front), P(width * (.50f + sign * .20f), height * .54f, front), .056f, .028f, p.trim);
                        a.Beam(P(width * (.50f + sign * .20f), height * .54f, front), P(width * .50f, height - .38f, front), .056f, .028f, p.trim);
                    }
                }
            }
        }

        static void GateScaffold(Form a, bool village, int tier)
        {
            // Split the low staging across the piers. Only the high walkway spans the active road.
            const float pier = TownFortifications.PortalHalf + .56f;
            float top = GateSpring(village,tier) + .40f + (tier-1)*.27f;
            a.Box(0,top,1.02f,2*pier+.52f,.12f,.50f,LightWood);
            a.Box(0,top+.50f,1.23f,2*pier+.52f,.065f,.07f,Timber);
            for (int sign=-1; sign<=1; sign+=2)
            {
                float x = sign*pier;
                for (int edge=-1; edge<=1; edge+=2)
                {
                    float post = x+edge*.25f;
                    a.Box(post,-.05f,.79f,.09f,top+.17f,.09f,Timber);
                    a.Box(post,-.05f,1.24f,.09f,top+.63f,.09f,Timber);
                    a.Beam(P(post,.18f,.79f),P(post,top-.12f,1.23f),.075f,.075f,LightWood);
                }
                a.Box(x,top*.48f,1.02f,.64f,.10f,.54f,LightWood);
                for (int i=0;i<tier;i++) a.Box(x,i*.20f,1.79f,.47f,.20f,.36f,i%2==0?Stone:Earth);
            }
        }

        static void WallScaffold(Form a, float length)
        {
            float end = length * .40f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * end;
                a.Box(x, -.05f, .77f, .10f, 2.20f, .10f, Timber);
                a.Box(x, -.05f, 1.21f, .10f, 2.00f, .10f, Timber);
                a.Beam(P(x, .18f, .78f), P(-x, 1.60f, .78f), .075f, .075f, LightWood);
            }
            a.Box(0, 1.05f, .98f, length * .89f, .11f, .55f, LightWood);
            a.Box(0, 1.80f, 1.22f, length * .89f, .075f, .07f, Timber);
            for (int i = 0; i < 3; i++) a.Box(end - .35f * i, 0, 1.77f, .32f, .25f, .46f, i % 2 == 0 ? Stone : Earth);
        }
    }
}
