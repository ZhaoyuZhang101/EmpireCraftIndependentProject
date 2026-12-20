using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityModernModels
    {
        // Coarse facilities keep their surveyed ground, piers, working bays and
        // roof skyline. Do not build a detailed mesh just to decimate it.
        static void BuildFacilityShell(Builder b,CityBuildingKind kind,int tier,int period,int progress,
            string family,float width,float depth)
        {
            var style=StyleOf(family);
            var look=Looks[(int)style];
            if(progress>0)
            {
                b.Box(0,.4f,2,width*.7f,.6f,depth*.53f,Stone,Concrete);
                for(int side=-1;side<=1;side+=2)
                {
                    b.Box(side*width*.32f,.8f,2,.42f,3+progress*.8f,depth*.48f,YardTimber,CutWood);
                    if(progress>=2)b.Box(0,3.6f,2+depth*.24f*side,width*.65f,.36f,.4f,CutWood,CutWood);
                }
                if(progress>=3)b.Gable(0,5.4f,2,width*.36f,depth*.5f,2,true,look.RoofA,YardTimber);
                b.Box(-width*.27f,.4f,-depth*.35f+.74f,5.7f,1.28f,2.13f,YardTimber,CutWood);
                return;
            }

            void Hall(float x,float z,float w,float d,float height,float bottom=.4f)
            {
                float roof=look.FlatRoofs?.65f:Mathf.Min(height*.45f,3);
                b.Box(x,bottom,z,w,height-roof,d,look.Plaster[1],look.RoofB);
                if(look.FlatRoofs)b.Box(x,bottom+height-roof,z,w,roof,d,look.Brick[0],look.RoofA);
                else b.Gable(x,bottom+height-roof,z,w,d,roof,true,look.RoofA,look.Brick[0],0);
                b.Panel(x,bottom,z-d*.5f,w*.21f,Mathf.Min(2.8f,height-roof),true,Door);
            }

            void Regional(TownBuildingKind type,float x,float z,float w,float d,float bottom=.4f)
            {
                // The already-shared map prototype gives both LODs the same
                // building envelope even for regional halls with tall roofs.
                var size=CityViewStage.GameMeshOf(type,family,0).bounds.size;
                float scale=Mathf.Min(w/Mathf.Max(.1f,size.x),d/Mathf.Max(.1f,size.z));
                Hall(x,z,size.x*scale,size.z*scale,size.y*scale,bottom);
            }

            void Hoist(float x,float z,float h)
            {
                b.Box(x,.45f,z,1,h,.7f,YardTimber,CutWood);
                b.Box(x+1.6f,h+.4f,z,7,.55f,.8f,CutWood,CutWood);
            }

            switch(kind)
            {
                case CityBuildingKind.Barracks:
                    Regional(TownBuildingKind.Hall,0,6,width*.70f,10);
                    Hall(-11,-3,5,9,5.6f);Hall(11,-3,5,9,5.6f);
                    b.Box(-10,.4f,-10,.44f,6,.44f,YardTimber,CutWood);
                    b.Panel(-8.5f,4.2f,-10,3,2,true,look.Accent);
                    break;
                case CityBuildingKind.ArcheryRange:
                    Regional(TownBuildingKind.Workshop,-9,1,7,15);
                    for(int i=-1;i<=1;i++)
                    {
                        float x=3+i*4;
                        b.Box(x,.4f,6.6f,.5f,3,.65f,YardTimber,CutWood);
                        b.Panel(x,2,6.35f,3.3f,3.3f,true,Chalk);
                        b.Panel(x,3,6.02f,1.2f,1.2f,true,look.Accent);
                    }
                    break;
                case CityBuildingKind.StableFactory:
                    Regional(TownBuildingKind.Workshop,-2,6,22,8);
                    if(period>=3)
                        for(int i=-1;i<=1;i++)Hall(i*9,-5,7.6f,9,5.6f);
                    else
                    {
                        b.Box(-1,.4f,-9,24,1.5f,.35f,YardTimber,CutWood);
                        b.Box(-1,.4f,-1,24,1.5f,.35f,YardTimber,CutWood);
                    }
                    break;
                case CityBuildingKind.SiegeFoundry:
                    Regional(TownBuildingKind.Workshop,-5,4,15,9);
                    b.Prism(8,0,6,2.7f,2,5,Stone,Iron);
                    b.Prism(8,2,6,period>1?1.2f:1.7f,period>1?12:5,4,look.Brick[0],Iron);
                    Hoist(2,-5,8);
                    break;
                case CityBuildingKind.NavalDockyard:
                case CityBuildingKind.FishingDock:
                    for(int side=-1;side<=1;side+=2)
                    {
                        float x=side*width*.34f;
                        b.Box(x,.65f,0,width*.19f,.62f,depth,YardTimber,CutWood);
                        for(int j=-1;j<=1;j++)
                            b.Box(x,-.9f,j*depth*.44f,.85f,2.5f,.85f,YardTimber,CutWood);
                    }
                    b.Box(0,.7f,depth*.33f,width*.88f,.6f,depth*.25f,YardTimber,CutWood);
                    Regional(TownBuildingKind.Workshop,-width*.13f,depth*.33f,width*.42f,depth*.31f,1.28f);
                    Hoist(width*.28f,-depth*.07f,kind==CityBuildingKind.NavalDockyard?9:4);
                    break;
                case CityBuildingKind.Airbase:
                    b.Box(0,.43f,-6,width*.94f,.16f,10,Iron,Iron);
                    Hall(-12,8,21,10,5.6f);Hall(8,8,12,9,5.6f);
                    b.Box(25,.4f,7,3,7,3,Concrete,Iron);
                    b.Box(25,7.4f,7,4.7f,2,4.7f,GlassBright,Iron);
                    break;
                case CityBuildingKind.TownCentre:
                    Regional(TownBuildingKind.Hall,0,4,24,15);
                    b.Box(12,.4f,2,.44f,7,.44f,YardTimber,CutWood);
                    b.Panel(13.5f,5.2f,2,3,2,true,look.Accent);
                    b.Box(-10,.4f,-6,5,1.28f,2,YardTimber,CutWood);
                    break;
                case CityBuildingKind.FarmGranary:
                    Regional(TownBuildingKind.Granary,0,1,11,8);
                    for(int side=-1;side<=1;side+=2)
                    for(int i=-1;i<=1;i++)
                    {
                        var crop=i==1?C(0xc6a65c):C(0x96a857);
                        b.Box(side*12,.41f,i*8,8.6f,.71f,6,Furrow,crop);
                    }
                    break;
                case CityBuildingKind.TradeMarket:
                    Regional(TownBuildingKind.Market,0,4,15,8);
                    for(int i=-1;i<=1;i++)
                    {
                        b.Box(i*7,.5f,-5,4,1.3f,2,CutWood,Chalk);
                        b.Gable(i*7,3,-5,5,4,1,true,i==0?look.Accent:Chalk,CutWood);
                    }
                    break;
                case CityBuildingKind.TimberYard:
                    Regional(TownBuildingKind.Workshop,-3,3,15,8);
                    b.Box(-5,.4f,-5,5.7f,1.92f,2.13f,YardTimber,CutWood);
                    Hoist(7,-3,5);
                    break;
                case CityBuildingKind.Academy:
                    Hall(0,1,width*.8f,depth*.52f,6+Mathf.Clamp(tier,1,3)*2);
                    Hall(-width*.33f,-depth*.31f,width*.19f,depth*.25f,5);
                    Hall(width*.33f,-depth*.31f,width*.19f,depth*.25f,5);
                    break;
                case CityBuildingKind.Quarry:
                    b.Box(-2,.4f,1,16,1,14,Stone,Concrete);
                    b.Box(-5.4f,1.4f,3,10,1.8f,8,Slate,Concrete);
                    Hoist(6,-1,6);
                    break;
                case CityBuildingKind.GoldMine:
                case CityBuildingKind.IronMine:
                    b.Box(-4,.4f,2,11,5.5f,9,Stone,Slate);
                    b.Panel(-4,.55f,-2.52f,4.2f,2.9f,true,Door);
                    Hoist(0,4,8);
                    b.Box(-4,.7f,-7,2.7f,1.1f,2.1f,YardTimber,
                        kind==CityBuildingKind.GoldMine?C(0xd5a748):C(0x94624f));
                    break;
                case CityBuildingKind.FishingBoat:
                    for(int side=-1;side<=1;side+=2)
                        b.Face(new Vector3(-4.15f,.6f,0),new Vector3(-2.65f,.75f,side*1.75f),
                            new Vector3(2.65f,.75f,side*1.75f),new Vector3(4.25f,.6f,0),Vector3.up,CutWood);
                    b.Panel(.6f,.62f,0,.18f,4.6f,true,YardTimber);
                    b.Tri(new Vector3(.6f,5.16f,0),new Vector3(.6f,2,0),new Vector3(-2.8f,2.16f,0),Vector3.back,Chalk);
                    b.Tri(new Vector3(.6f,5.16f,0),new Vector3(-2.8f,2.16f,0),new Vector3(.6f,2,0),Vector3.forward,Chalk);
                    break;
            }
        }

        static Mesh LonghouseShell()=>Tribal(-1,"City great house / district",b=>
        {
            b.Box(0,0,0,16,1.9f,8,Wattle,Wattle);
            b.Gable(0,1.9f,0,16,8,5.2f,true,Thatch,Wattle,1.1f);
            b.Panel(0,0,-4,2,1.8f,true,Soot);
            for(int side=-1;side<=1;side+=2)
            {
                b.Box(side*8.4f,0,0,.6f,8.2f,.6f,Timber,Ochre);
                b.Box(side*8.4f,7.6f,0,.35f,.5f,2.4f,Ochre,Ochre);
            }
            b.Box(0,7,0,17.6f,.3f,.3f,Timber,Timber);
        });
        static Mesh KilnShell()=>Tribal(-2,"City kiln / district",b=>
        {
            b.Prism(0,0,0,1.7f,1.1f,6,Clay,Clay);
            b.Cone(0,1,0,1.75f,1.55f,6,Dim(Clay,.92f));
            b.Panel(0,0,-1.6f,.8f,.8f,true,Soot);
            b.Box(2.3f,0,.4f,1.3f,.9f,2,Timber,Dim(Timber,1.2f));
            b.Box(-2.1f,0,-.6f,.9f,.5f,.5f,Clay,Soot);
        });
        static Mesh PenShell()=>Tribal(-3,"City stock pen / district",b=>
        {
            for(int side=-1;side<=1;side+=2)
            {
                b.Box(0,.82f,side*6.5f,17,.28f,.16f,Timber,Timber);
                b.Box(side*8.5f,.82f,0,.16f,.28f,13,Timber,Timber);
                for(int end=-1;end<=1;end+=2)b.Box(side*8.5f,0,end*6.5f,.22f,1.35f,.22f,Timber,Timber);
            }
            b.Box(5.9f,0,4.3f,4.4f,1.9f,3.6f,Wattle,Thatch);
            b.RoofLine=2.1f;
            b.Box(5.9f,1.9f,4.3f,5,.3f,4.2f,ThatchDark,Thatch);
            b.Box(-4,.45f,-2,1.5f,.8f,.7f,Timber,Timber);
            b.Box(-1,.45f,2.5f,1.5f,.8f,.7f,Chalk,Chalk);
        });
        static Mesh StoreShell()=>Tribal(-4,"City store / district",b=>
        {
            for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                b.Box(x*1.1f,0,z*1.1f,.25f,1.6f,.25f,Timber,Timber);
            b.Prism(0,1.6f,0,1.6f,1.9f,6,Wattle,Wattle);
            b.Cone(0,3.4f,0,2.1f,2.2f,8,Thatch);
        });
        static Mesh HearthShell()=>Tribal(-5,"City hearth / district",b=>
        {
            b.Prism(0,0,0,1.85f,.45f,6,Rock,Soot);
            b.Cone(0,.3f,0,.6f,1.1f,4,Ember);
            for(int side=-1;side<=1;side+=2)b.Box(side*3.1f,0,1.2f,2.2f,.4f,.5f,Timber,Timber);
        });
        static Mesh TotemShell()=>Tribal(-6,"City pole / district",b=>
        {
            b.Prism(0,0,0,.42f,6.4f,4,Timber,Ochre);
            b.Box(0,5.3f,0,2.6f,.35f,.3f,Timber,Hide);
            b.Cone(0,6.4f,0,.5f,.9f,4,Hide);
            b.Prism(0,0,0,.9f,.3f,4,Rock,Rock);
        });
    }
}
