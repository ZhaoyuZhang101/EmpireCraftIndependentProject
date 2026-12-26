using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityModernModels
    {
        static readonly Dictionary<(CityBuildingKind, int, int, string, bool, int), Mesh> facilityModels = new();
        static readonly Color32 YardTimber = C(0x805937), CutWood = C(0xc79562), Chalk = C(0xf1e3bd),
            YardClay = C(0xc49b78), Turf = C(0x858958), Furrow = C(0x735d39), Iron = C(0x515e65);

        internal static Mesh Facility(CityBuildingKind kind, int tier, int progress, string family, bool finest=true,int design=0)
        {
            family ??= "Huaxia";
            int period = tier >= 8 ? 3 : tier >= 6 ? 2 : tier >= 3 ? 1 : 0;
            bool occupied=kind==CityBuildingKind.House && progress==0;
            var key = (kind, occupied?0:kind == CityBuildingKind.Academy ? Mathf.Clamp(tier, 1, 3) : period,
                progress, family, finest,occupied?design:0);
            if (facilityModels.TryGetValue(key, out var mesh) && mesh) return mesh;
            var b = new Builder { RoofLine=kind==CityBuildingKind.FishingBoat ? float.PositiveInfinity : 3 };
            var style = StyleOf(family);
            var look = Looks[(int)style];
            var (span, length) = CityFacility.Size(kind);
            if(progress>0 && (QuayWorks(kind) || MineralWorks(kind)))
            {
                // The panorama uses the midpoint of each published phase.
                // Its origin is water level, while the street model starts
                // at the foot of the driven piles.
                var shell=WorkShell(kind,1,progress*3-1,false,finest);
                var scale=new Vector3((float)span/12,1,(float)length/10);
                var origin=Vector3.up*(QuayWorks(kind)?-.9f:0);
                mesh=new Mesh{name=CityFacility.Label(kind,tier)+" "+progress,hideFlags=HideFlags.DontSave};
                mesh.CombineMeshes(new[]{new CombineInstance{mesh=shell,
                    transform=Matrix4x4.TRS(origin,Quaternion.identity,scale)}},true,true);
                return facilityModels[key]=mesh;
            }
            float width = (float)span - 1, depth = (float)length - 1;
            var fittings = new List<CombineInstance>();
            bool port = kind == CityBuildingKind.FishingDock || kind == CityBuildingKind.NavalDockyard;
            if (!port && kind != CityBuildingKind.FishingBoat)
                b.Box(0, .13f, 0, width, .28f, depth, Stone, kind == CityBuildingKind.FarmGranary ? Turf : YardClay);
            if (kind==CityBuildingKind.Academy && progress==0)
                Fit(TownArchitecture.AcademyPrototype(TownArchitecture.ResolveAcademyStyle(family),tier,!finest),
                    0,1,width*.88f,depth*.86f,.4f);
            else if(occupied)
                Fit(TownArchitecture.Homestead(family,design,!finest),0,.25f,width*.86f,depth*.88f,.4f);
            else if (!finest)
                BuildFacilityShell(b,kind,period,progress,family,width,depth);
            else if (progress > 0)
            {
                b.Box(0, .4f, 2, width * .7f, .6f, depth * .53f, Stone, Concrete);
                for (int i = -2; i <= 2; i++)
                {
                    float x = width * i * .16f;
                    foreach (int side in new[] { -1, 1 })
                        b.Box(x, .8f, 2 + depth * .24f * side, .42f, 3 + progress * .8f, .42f, YardTimber, CutWood);
                    if (progress >= 2) b.Box(x, 3.6f, 2, .4f, .36f, depth * .51f, CutWood, CutWood);
                }
                if (progress >= 3) b.Gable(0, 5.4f, 2, width * .36f, depth * .5f, 2, true, look.RoofA, YardTimber);
                Stack(-width * .27f, -depth * .35f, 6);
            }
            else
            {
                switch (kind)
                {
                    case CityBuildingKind.Barracks:
                        Regional(TownBuildingKind.Hall, 0, 6, width * .70f, 10);
                        Wing(-11, -3, 5, 9); Wing(11, -3, 5, 9);
                        for (int i = -2; i <= 2; i++) b.Box(i * 2.4f, .43f, -4, .33f, .08f, 8, Chalk, Chalk);
                        Flag(-10, -10, 6); break;
                    case CityBuildingKind.ArcheryRange:
                        Regional(TownBuildingKind.Workshop, -9, 1, 7, 15);
                        for (int i = -1; i <= 1; i++)
                        {
                            float x = 3 + i * 4;
                            b.Box(x, .41f, -.6f, .33f, .1f, 13, Chalk, Chalk);
                            b.Box(x, .4f, 6.6f, .5f, 3, .65f, YardTimber, CutWood);
                            b.Box(x, 2, 6.35f, 3.3f, 3.3f, .45f, CutWood, CutWood);
                            b.Panel(x, 2.4f, 6.06f, 2.5f, 2.5f, true, Chalk);
                            b.Panel(x, 3, 6.02f, 1.2f, 1.2f, true, look.Accent);
                        }
                        break;
                    case CityBuildingKind.StableFactory:
                        Regional(TownBuildingKind.Workshop, -2, 6, 22, 8);
                        if (period >= 3)
                        {
                            for (int i = -1; i <= 1; i++) { Wing(i * 9, -5, 7.6f, 9); b.Panel(i * 9, .55f, -9.55f, 5, 3, true, Iron); }
                        }
                        else { Fence(-1, -5, 24, 8); b.Box(0, .5f, -2, 10, .7f, .9f, YardTimber, CutWood); }
                        break;
                    case CityBuildingKind.SiegeFoundry:
                        Regional(TownBuildingKind.Workshop, -5, 4, 15, 9);
                        b.Prism(8, 0, 6, 2.7f, 2, 8, Stone, Iron);
                        b.Prism(8, 2, 6, period > 1 ? 1.2f : 1.7f, period > 1 ? 12 : 5, 8, look.Brick[0], Iron);
                        FrameHoist(2, -5, 8); Stack(-7, -7, 4); break;
                    case CityBuildingKind.NavalDockyard:
                    case CityBuildingKind.FishingDock:
                        float w = width, d = depth;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float x = side * w * .34f;
                            b.Box(x, .65f, 0, w * .19f, .62f, d, YardTimber, CutWood);
                            for (int j = -2; j <= 2; j++)
                            {
                                b.Prism(x, -.9f, j * d * .22f, .48f, 2.5f, 7, YardTimber, CutWood);
                                b.Box(x, 1.28f, j * d * .18f, w * .19f, .09f, .24f, YardTimber, YardTimber);
                            }
                        }
                        b.Box(0, .7f, d * .33f, w * .88f, .6f, d * .25f, YardTimber, CutWood);
                        Regional(TownBuildingKind.Workshop, -w * .13f, d * .33f, w * .42f, d * .31f, 1.28f);
                        FrameHoist(w * .28f, -d * .07f, port && kind == CityBuildingKind.NavalDockyard ? 9 : 4);
                        if (kind == CityBuildingKind.NavalDockyard)
                            for (int i = -2; i <= 2; i++) b.Box(0, .8f, i * 2.8f, 7, .46f, .5f, YardTimber, CutWood);
                        break;
                    case CityBuildingKind.Airbase:
                        b.Box(0, .43f, -6, width * .94f, .16f, 10, Iron, Iron);
                        for (int i = -4; i <= 4; i++) b.Box(i * 6, .6f, -6, 3.2f, .05f, .45f, Chalk, Chalk);
                        Wing(-12, 8, 21, 10); Wing(8, 8, 12, 9);
                        b.Box(25, .4f, 7, 3, 7, 3, Concrete, Iron); b.Box(25, 7.4f, 7, 4.7f, 2, 4.7f, GlassBright, Iron);
                        break;
                    case CityBuildingKind.Watchtower:
                        Regional(TownBuildingKind.Watchtower,0,0,width*.82f,depth*.82f);
                        break;
                    case CityBuildingKind.TownCentre:
                        Fit(TownArchitecture.StreetMesh(family,TownBuildingKind.Hall,0,false),0,4,24,15,.4f);
                        CouncilSquare(b,family,width,depth);
                        break;
                    case CityBuildingKind.FarmGranary:
                        Regional(TownBuildingKind.Granary, 0, 1, 11, 8);
                        for (int i = -1; i <= 1; i++)
                            foreach (int side in new[] { -1, 1 })
                            {
                                float x = side * 12, z = i * 8;
                                b.Box(x, .41f, z, 8.6f, .2f, 6, Furrow, Furrow);
                                for (int row = -2; row <= 2; row++)
                                    b.Box(x, .6f, z + row * 1.03f, 7.8f, .52f, .6f, C(0x7b8940), i == 1 ? C(0xc6a65c) : C(0x96a857));
                            }
                        break;
                    case CityBuildingKind.TradeMarket:
                        Regional(TownBuildingKind.Market, 0, 4, 15, 8);
                        for (int i = -1; i <= 1; i++) { float x = i * 7; b.Box(x, .5f, -5, 4, 1.3f, 2, CutWood, Chalk); b.Gable(x, 3, -5, 5, 4, 1, true, i == 0 ? look.Accent : Chalk, CutWood); }
                        break;
                    case CityBuildingKind.TimberYard:
                        Regional(TownBuildingKind.Workshop, -3, 3, 15, 8); Stack(-5, -6, 8); FrameHoist(7, -3, 5); break;
                    case CityBuildingKind.Quarry:
                        for (int i = 0; i < 3; i++)
                            b.Box(-2 - i * 1.7f, i * .9f + .4f, 1 + i, 16 - i * 3, 1, 14 - i * 3, i == 1 ? Slate : Stone, Concrete);
                        FrameHoist(6, -1, 6); Cart(5, -7, Stone); break;
                    case CityBuildingKind.GoldMine:
                    case CityBuildingKind.IronMine:
                        Color32 ore = kind == CityBuildingKind.GoldMine ? C(0xd5a748) : C(0x94624f);
                        b.Box(-4, .4f, 2, 11, 3.4f, 9, Stone, Slate);
                        b.Panel(-4, .55f, -2.52f, 4.2f, 2.9f, true, Door);
                        b.Box(-4, 3.8f, 2, 8, 2.1f, 6, Slate, Stone); FrameHoist(0, 4, 8);
                        for (int side = -1; side <= 1; side += 2) b.Box(-4 + side, .46f, -5, .26f, .18f, 9, Steel, Steel);
                        Cart(-4, -7, ore); Stack(8, -5, 4); break;
                    case CityBuildingKind.FishingBoat:
                        // Pointed bow and stern, open gunwales, sail and fish baskets.
                        var bow = new Vector3(4.25f, .6f, 0); var stern = new Vector3(-4.15f, .6f, 0);
                        foreach (int side in new[] { -1, 1 })
                        {
                            var a = new Vector3(-2.65f, .75f, side * 1.75f); var z = new Vector3(2.65f, .75f, side * 1.75f);
                            b.Face(stern, a, z, bow, Vector3.up, CutWood);
                            b.Face(a, a + Vector3.up * .55f, z + Vector3.up * .55f, z, Vector3.forward * side, YardTimber);
                        }
                        b.Box(.6f, .62f, 0, .18f, 4.6f, .18f, YardTimber, CutWood);
                        b.Tri(new Vector3(.6f, 5.16f, 0), new Vector3(.6f, 2, 0), new Vector3(-2.8f, 2.16f, 0), Vector3.back, Chalk);
                        b.Tri(new Vector3(.6f, 5.16f, 0), new Vector3(-2.8f, 2.16f, 0), new Vector3(.6f, 2, 0), Vector3.forward, Chalk);
                        b.Prism(2, .75f, 0, .75f, .68f, 8, YardTimber, C(0x7199a0)); break;
                }
            }
            var baseMesh = b.Build(CityFacility.Label(kind, tier));
            if (fittings.Count == 0) return facilityModels[key] = baseMesh;
            fittings.Insert(0, new CombineInstance { mesh = baseMesh, transform = Matrix4x4.identity });
            mesh = new Mesh { name = family + " " + CityFacility.Label(kind, tier), hideFlags = HideFlags.DontSave };
            mesh.CombineMeshes(fittings.ToArray(), true, true);
            CityViewStage.Free(baseMesh);
            return facilityModels[key] = mesh;

            void Regional(TownBuildingKind type, float x, float z, float w, float d, float bottom = .4f)
                => Fit(CityViewStage.GameMeshOf(type, family, 0), x, z, w, d, bottom);
            void Fit(Mesh source, float x, float z, float w, float d, float bottom)
            {
                var bounds = source.bounds; float k = Mathf.Min(w / Mathf.Max(.1f, bounds.size.x), d / Mathf.Max(.1f, bounds.size.z));
                var pos = new Vector3(x - bounds.center.x * k, bottom - bounds.min.y * k, z - bounds.center.z * k);
                fittings.Add(new CombineInstance { mesh = source, transform = Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one * k) });
            }
            void Wing(float x, float z, float w, float d)
            {
                b.Box(x, .4f, z, w, 3.4f, d, look.Plaster[1], look.RoofB);
                if (look.FlatRoofs) b.Box(x, 3.8f, z, w + .5f, .65f, d + .5f, look.Brick[0], look.RoofA);
                else b.Gable(x, 3.8f, z, w, d, style == ModernStyle.East ? 2.2f : 2.8f, true, look.RoofA, look.Brick[0], look.Eave);
            }
            void Flag(float x, float z, float h)
            {
                b.Prism(x, .4f, z, .22f, h, 6, CutWood, CutWood);
                b.Box(x + 1.5f, h - 1.8f, z, 3, 2, .14f, look.Accent, look.Accent);
            }
            void Stack(float x, float z, int n)
            {
                for (int i = 0; i < n; i++)
                    b.Box(x, .4f + (i / 3) * .64f, z + (i % 3) * .74f, 5.7f, .64f, .65f, YardTimber, CutWood);
            }
            void Fence(float x, float z, float w, float d)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    for (int i = -2; i <= 2; i++) b.Box(x + w * i * .24f, .4f, z + side * d / 2, .4f, 2.2f, .4f, YardTimber, CutWood);
                    b.Box(x, 1.45f, z + side * d / 2, w, .3f, .3f, CutWood, CutWood);
                    b.Box(x + side * w / 2, 1.45f, z, .3f, .3f, d, CutWood, CutWood);
                }
            }
            void FrameHoist(float x, float z, float h)
            {
                for (int i = -1; i <= 1; i += 2) b.Box(x + i * 1.35f, .45f, z, .6f, h, .7f, YardTimber, CutWood);
                b.Box(x + 1.6f, h + .4f, z, 7, .55f, .8f, CutWood, CutWood);
                b.Box(x + 4.5f, h * .53f, z, .15f, h * .47f, .14f, Iron, Iron);
            }
            void Cart(float x, float z, Color32 cargo)
            {
                b.Box(x, .7f, z, 2.7f, 1.1f, 2.1f, YardTimber, cargo);
                b.Cone(x, 1.8f, z, 1.3f, 1f, 6, cargo);
            }
        }

        internal static Mesh FacilityYard(CityBuildingKind kind,string family)
        {
            var (w,d)=CityFacility.Size(kind);
            var b=new Builder();
            b.Box(0,.13f,0,(float)w-1,.28f,(float)d-1,Stone,YardClay);
            if(kind==CityBuildingKind.TownCentre)CouncilSquare(b,family,(float)w-1,(float)d-1);
            return b.Build("City / "+kind+" forecourt");
        }

        static void CouncilSquare(Builder b,string family,float width,float depth)
        {
            var look=Looks[(int)StyleOf(family)];
            float edge=depth*.5f;
            var curb=C(0xc1b299);var paving=C(0xcabca7);var alternate=C(0xbeb29f);
            // Lay an uninterrupted processional path to the foot of the hall.
            for(int i=-2;i<=2;i++)
            for(int row=0;row<9;row++)
                b.Box(i*1.19f,.407f,-edge+.63f+row*1.247f,1.17f,.045f,1.229f,Stone,
                    (row+i+2)%4==0?alternate:paving);
            for(int s=-1;s<=1;s+=2)
            {
                b.Box(s*3.11f,.409f,-edge+5.605f,.193f,.064f,11.21f,Slate,Stone);
                b.Box(s*(width*.5f-.21f),.397f,0,.42f,.17f,depth,Stone,curb);
                b.Box(0,.397f,s*(edge-.17f),width-.86f,.126f,.34f,Stone,curb);
                for(int i=0;i<6;i++)
                {
                    float z=-edge+1.4f+i*1.74f;
                    b.Box(s*9.78f,.41f,z,12.95f,.026f,1.711f,Stone,i%2==0?paving:alternate);
                }
                // Framed planting beds with a bench facing the public walk.
                for(int j=0;j<2;j++)
                {
                    float x=s*(6.31f+j*7.01f),z=-8.07f;
                    b.Box(x,.43f,z,3.48f,.29f,6.45f,Stone,curb);
                    b.Box(x,.71f,z,3.64f,.129f,6.58f,curb,paving);
                    b.Box(x,.83f,z,3.21f,.06f,6.14f,Stone,Turf);
                    for(int k=-1;k<=1;k++)
                    {
                        float at=z+k*1.89f;
                        b.Prism(x,.885f,at,.18f,1.46f,7,YardTimber,CutWood);
                        b.Prism(x,1.69f,at,1.09f,.786f,9,C(0x46643c),C(0x648049));
                        b.Prism(x,2.43f,at,.83f,.57f,9,C(0x617b49),C(0x849451));
                    }
                    float u=x-s*2.21f;
                    for(int k=-1;k<=1;k+=2)b.Box(u,.43f,z+k*1.46f,.424f,.401f,.336f,Stone,Stone);
                    for(int k=-1;k<=1;k++)b.Box(u+k*.182f,.831f,z,.168f,.082f,3.41f,YardTimber,CutWood);
                }
                // Stone lanterns and a pair of public notice boards.
                float post=s*3.63f;
                b.Prism(post,.43f,-11.27f,.418f,.29f,8,Stone,curb);
                b.Prism(post,.71f,-11.27f,.175f,1.79f,8,Slate,Stone);
                b.Prism(post,2.48f,-11.27f,.48f,.116f,8,Stone,curb);
                b.Prism(post,2.59f,-11.27f,.328f,.57f,8,Chalk,Chalk);
                b.Prism(post,3.16f,-11.27f,.519f,.167f,8,Slate,look.RoofA);
                for(int i=-1;i<=1;i+=2)b.Box(s*9.86f+i*1.08f,.428f,-5.51f,.14f,2.62f,.157f,YardTimber,CutWood);
                b.Box(s*9.86f,1.341f,-5.51f,2.11f,1.31f,.112f,YardTimber,CutWood);
                for(int i=-1;i<=1;i++)b.Panel(s*9.86f+i*.602f,1.62f,-5.577f,.514f,.831f,true,Chalk);
                b.Gable(s*9.86f,3.029f,-5.51f,2.73f,.954f,.43f,true,look.RoofA,CutWood);
            }
            b.Prism(12,.41f,2,.22f,7,6,CutWood,CutWood);
            b.Box(13.5f,5.2f,2,3,2,.14f,look.Accent,look.Accent);
        }
    }
}
