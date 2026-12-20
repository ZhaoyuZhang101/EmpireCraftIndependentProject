using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The restored gate has no leaves or collision portal. The ring road
        // beside it remains open all night. Reuse the old wall's stonework,
        // scale, instancing, wind tags, sun and neighbourhood shadow pass.
        internal enum HeritageModel { Arch, Pier, Court, Tablet, Font, Linden, Elm, Grove, Garden, Seat, Roses, Marigolds, Pavilion, Count }
        Mesh[] heritageModels;
        internal int HeritageDrawn { get; private set; }
        internal int GardenDrawn { get; private set; }

        void ReleaseHeritage()
        {
            if(heritageModels==null)return;
            foreach(var mesh in heritageModels)ReleaseModel(mesh);
            heritageModels=null;
            HeritageDrawn=GardenDrawn=0;
        }

        void DrawHeritage()
        {
            HeritageDrawn=GardenDrawn=0;
            var layout=plan.Layout;
            if(layout.PreservedGates.Count==0 && layout.GardenParts.Count==0)return;
            bool close=frame.PixelsPerMetre>5;
            for(int i=0;i<layout.PreservedGates.Count;i++)
            {
                var gate=layout.PreservedGates[i];
                var at=P(gate.Position,.081f);
                if(!frame.Visible(at+Vector3.up*6,16))continue;
                var rotation=Alignment(gate.Along);
                var scale=gate.Compact?new Vector3(.54f,.79f,.74f):Vector3.one;
                var matrix=Matrix4x4.TRS(at,rotation,scale);
                Enqueue(HeritageMesh(HeritageModel.Court,close),matrix);
                Enqueue(HeritageMesh(HeritageModel.Arch,close),matrix);
                RaiseStandard(at,rotation,2,HeritageRegion(plan.City.Site.Style,region),scale.y);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var pier=matrix*Matrix4x4.Translate(Vector3.right*(sign*6.64f));
                    Enqueue(HeritageMesh(HeritageModel.Pier,close),pier);
                }
                HeritageDrawn++;
            }
            for(int i=0;i<layout.GardenParts.Count;i++)
            {
                var part=layout.GardenParts[i];
                var at=P(part.Position,.062f);
                if(!frame.Visible(at+Vector3.up*3,7))continue;
                var kind=GardenArt(part);
                if(!close && kind==HeritageModel.Tablet && frame.PixelsPerMetre<2)continue;
                bool tree=kind is HeritageModel.Linden or HeritageModel.Elm or HeritageModel.Grove;
                float height=tree?.88f+.01f*(part.Variant%24):1;
                var rotation=tree?Quaternion.Euler(0,part.Variant%360,0):Alignment(part.Along);
                Enqueue(HeritageMesh(kind,close),Matrix4x4.TRS(at,rotation,new Vector3(1,height,1)));
                GardenDrawn++;
            }
        }

        Mesh HeritageMesh(HeritageModel kind,bool close)
        {
            heritageModels??=new Mesh[(int)HeritageModel.Count*2];
            int id=(int)kind*2+(close?1:0);
            if(heritageModels[id])return heritageModels[id];
            BuiltModel();
            return heritageModels[id]=BuildHeritage(kind,close,HeritageRegion(plan.City.Site.Style,region));
        }

        internal static HeritageModel GardenArt(CityGardenPart part)=>part.Kind switch
        {
            CityGardenKind.ParkSeat=>HeritageModel.Seat,
            CityGardenKind.FlowerBed=>part.Variant%2==0?HeritageModel.Marigolds:HeritageModel.Roses,
            CityGardenKind.Pavilion=>HeritageModel.Pavilion,
            CityGardenKind.Tablet=>HeritageModel.Tablet,
            CityGardenKind.Fountain=>HeritageModel.Font,
            CityGardenKind.Plaza=>HeritageModel.Garden,
            CityGardenKind.Grove=>HeritageModel.Grove,
            _=>part.Variant%5==0?HeritageModel.Elm:HeritageModel.Linden
        };

        internal static Region HeritageRegion(MetropolitanStyle style,Region region)=>style switch
        {
            MetropolitanStyle.Imperial=>Region.East,
            MetropolitanStyle.CastleRail=>Region.Japan,
            MetropolitanStyle.Manhattan=>Region.North,
            MetropolitanStyle.Boulevards=>Region.Mediterranean,
            _=>region
        };

        internal static Mesh BuildHeritage(HeritageModel kind,bool close,Region culture)
        {
            if(kind==HeritageModel.Arch || kind==HeritageModel.Pier)
                return CityStreetRampartArt.Make(
                    kind==HeritageModel.Arch?WallPart.Gate:WallPart.GateTower,2,culture,close);
            if(kind==HeritageModel.Pavilion)return CityCommonArt.Pavilion(culture,close);
            if(kind==HeritageModel.Seat)return CityStreetFurnitureArt.Build(true,false,close);
            if(kind is HeritageModel.Roses or HeritageModel.Marigolds)
                return CityCommonArt.Flowers(kind==HeritageModel.Marigolds,close);
            var b=new CityStreetCraft();
            const int stone=Masonry|0xb9b3a0,trim=Masonry|0xd2cbb3,bronze=0x466456;
            switch(kind)
            {
                case HeritageModel.Court:
                    b.Box(0,0,0,19.85f,.085f,9.03f,stone);
                    // A ceremonial path under the open arch, with a pair of
                    // lower stone treads and surviving foundation courses.
                    b.Box(0,.085f,0,7.8f,.045f,9.04f,trim);
                    foreach(int sign in new[]{-1,1})
                    {
                        b.Box(0,.08f,4.23f*sign,8.3f,.14f,.46f,stone);
                        b.Box(9.19f*sign,.07f,0,1.31f,.66f,4.3f,Masonry|0x756658);
                        b.Box(9.19f*sign,.73f,0,1.34f,.21f,4.34f,trim);
                        if(!close)continue;
                        for(int j=0;j<4;j++)
                            b.Box(3.6f*sign,.14f,(j-1.5f)*2.26f,.17f,.055f,2.19f,bronze);
                        for(int j=-3;j<=3;j++)
                            b.Box(9.22f*sign,.94f,j*.56f,1.14f,.23f+(j*j%3)*.119f,.545f,stone);
                    }
                    break;
                case HeritageModel.Tablet:
                    b.Box(0,0,0,1.45f,.2f,.95f,stone);
                    b.Box(0,.2f,0,1.2f,.98f,.6f,trim,1.08f,.44f);
                    b.Box(0,1.18f,0,1.25f,.13f,.66f,stone);
                    b.Box(0,.45f,-.26f,.91f,.56f,.109f,bronze);
                    if(close)for(int j=0;j<4;j++)
                        b.Box(0,.55f+j*.117f,-.318f,j==3?.34f:.73f,.032f,.017f,0xd0b774);
                    break;
                case HeritageModel.Font:
                    b.Drum(0,0,0,5.07f,.19f,4.77f,stone,20,trim);
                    b.Drum(0,.19f,0,3.93f,.41f,4.01f,stone,20);
                    b.Rim(0,.59f,0,3.85f,.43f,.14f,trim,20);
                    b.Drum(0,.60f,0,3.69f,.023f,3.69f,Water|0x60a7b7,20);
                    b.Drum(0,.62f,0,.79f,1.23f,.31f,bronze);
                    b.Drum(0,1.85f,0,.33f,.37f,1.51f,bronze,14);
                    b.Rim(0,2.22f,0,1.5f,.16f,.15f,0x6d8771,14);
                    b.Drum(0,2.2f,0,.29f,1.2f,.13f,bronze);
                    b.Drum(0,3.4f,0,.21f,.34f,.03f,0xb69658);
                    if(close)for(int i=0;i<8;i++)
                    {
                        var d=Quaternion.Euler(0,i*45,0)*Vector3.forward;
                        var last=d*1.42f+Vector3.up*2.22f;
                        for(int j=1;j<=6;j++)
                        {
                            float t=j/6f;
                            var next=d*(1.42f+.68f*t)+Vector3.up*(2.22f+.3f*t-1.9f*t*t);
                            b.Beam(last,next,.063f,.063f,Water|0x98d1d9);
                            last=next;
                        }
                    }
                    break;
                case HeritageModel.Garden:
                    b.Drum(0,0,0,2.3f,.2f,2.27f,stone,12);
                    b.Drum(0,.19f,0,1.99f,.35f,1.86f,Leaves|0x617b3d,10,Leaves|0x66834a);
                    b.Rim(0,.28f,0,2.15f,.32f,.22f,trim);
                    Tree(b,close,1.61f,0x879948,0x588252);
                    break;
                default:
                    if(kind==HeritageModel.Elm)Tree(b,close,2.1f,0x76954f,0x476d43);
                    else if(kind==HeritageModel.Grove)Tree(b,close,2.49f,0x648953,0x355f41);
                    else Tree(b,close,2.08f,0x809d55,0x567f43);
                    break;
            }
            return b.Finish("City / Heritage "+kind);
        }

        static void Tree(CityStreetCraft b,bool close,float r,int sun,int shade)
        {
            b.Drum(0,0,0,.24f,4.43f,.115f,0x66513b,close?8:5);
            int sides=close?9:6;
            b.Drum(0,3.03f,0,r*.55f,1.18f,r,Leaves|shade,sides);
            b.Drum(0,4.21f,0,r,1.85f,r*.78f,Leaves|sun,sides,Leaves|shade);
            b.Drum(0,6.06f,0,r*.78f,1.3f,r*.18f,Leaves|sun,sides);
            if(!close)return;
            for(int i=0;i<5;i++)
            {
                var dir=Quaternion.Euler(0,i*72+35,0)*Vector3.forward;
                var tip=dir*(r*.68f)+Vector3.up*(3.57f+.16f*i);
                b.Beam(Vector3.up*(2.04f+.18f*i),tip,.141f,.167f,0x6e5337);
                float y=4.39f+(i%3)*.58f;
                b.Drum(tip.x,y-.86f,tip.z,r*.18f,.86f,r*.375f,Leaves|shade,6);
                b.Drum(tip.x,y,tip.z,r*.375f,.91f,r*.16f,Leaves|sun,6);
            }
        }
    }
}
