using UnityEngine;

namespace Orbis.Flat
{
    // Authored wall line in the exterior mesh's coordinates. Bounds include
    // eaves, steps and sometimes a second building. They are only the lot fit.
    internal readonly struct CityRoomSection
    {
        internal readonly Vector3 Floor;
        internal readonly float Width,Depth,Entry;
        internal readonly int Sides;
        internal CityRoomSection(float x,float y,float z,float width,float depth,int sides=0,float entry=0)
        {
            Floor=new Vector3(x,y,z);
            Width=width;Depth=depth;Sides=sides;Entry=entry;
        }
        internal Vector3 Extent(Vector3 scale)=>new(Width*scale.x/10,1,Depth*scale.z/8);
    }

    public static partial class TownArchitecture
    {
        static Bay CampMain(CultureStyle style,int variant)
        {
            if(variant==0)return Dwelling(-.12f,.03f,.22f,2.56f,2.02f,1.34f);
            if(variant==1)return Dwelling(.54f,.025f,.57f,2.05f,1.72f,1.32f);
            bool felt=style is CultureStyle.Youmu or CultureStyle.WinterCamp;
            return Dwelling(.40f,.035f,.26f,felt?2.10f:1.87f,felt?1.92f:2.46f,1.49f);
        }

        static CityRoomSection PavilionSection(CultureStyle s,Bay b)
        {
            int sides=s switch
            {
                CultureStyle.Bantu or CultureStyle.Youmu or CultureStyle.WinterCamp or CultureStyle.ElfFancy=>12,
                CultureStyle.Zulu=>16,
                _=>0
            };
            float w=b.w,d=b.d;
            if(s==CultureStyle.Zulu){w*=1.08f;d*=1.12f;}
            if(s==CultureStyle.Ojibwe){w*=1.06f;d*=1.09f;}
            return new(b.x,b.floor,b.z,w,d,sides);
        }

        internal static CityRoomSection CottageSection(string family,int variant)
        {
            var s=StyleOf(family);
            if(CampDwelling(s))return PavilionSection(s,CampMain(s,variant));
            if(variant==1)return PavilionSection(s,Dwelling(.44f,.055f,.75f,2.02f,1.44f,1.38f));
            if(variant==2)
            {
                if(ModernDwelling(s))return new(.04f,.025f,.13f,3.22f,2.12f);
                if(TerracedDwelling(s))return new(.12f,.03f,.17f,3.16f,1.97f);
                return PavilionSection(s,Dwelling(.41f,s==CultureStyle.ElfFancy?.80f:.84f,.40f,2.02f,1.84f,1.23f));
            }
            if(s==CultureStyle.Huaxia)return new(-.12f,.17f,.39f,2.67f,1.97f,0,.60f);
            return PavilionSection(s,CampMain(s,0));
        }

        static Bay CouncilBay()=>new(TownBuildingKind.Hall,0,.25f,.24f,5.15f,2.70f,1.76f);
        internal static CityRoomSection CouncilSection(string family)
        {
            var s=StyleOf(family);
            return s==CultureStyle.Huaxia ? new(0,.47f,.43f,5.52f,2.40f) : PavilionSection(s,CouncilBay());
        }
    }

    internal static partial class CityModernModels
    {
        internal static CityRoomSection HutSection(ModernStyle style,int variant)
        {
            float k=1+variant*.08f;
            return style switch
            {
                ModernStyle.East=>new(0,0,0,6.2f*k,6.2f*k,10),
                ModernStyle.Earth=>new(0,0,0,6.6f*k,6.6f*k,9),
                ModernStyle.South=>new(0,0,0,5.6f*k,4.8f*k),
                _=>new(0,0,0,6*k,6*k,10)
            };
        }
    }

    internal sealed partial class LivingCitySurface
    {
        int roomEra,roomSides;
        CityInteriorDeck roomDeck;
        float doorX;
        Vector3 floorOffset;
        Matrix4x4 foundationFit;
        Mesh foundation,forecourt;
        Matrix4x4 forecourtFit;
        bool HearthHome=>roomEra==0 && interiorUse==CityInteriorUse.Residence;

        string HomeTitle(CityBuilding b) => roomEra switch
        {
            0=>b.Kind==CityBuildingKind.Longhouse?"氏族长屋":"部落民居",
            1=>"聚落农舍",2=>"古城民宅",3=>"传统民宅",4=>"近代住宅",_=>"现代住宅"
        };

        static Mesh StreetSill(CityStreetHouses.Fittings f)
        {
            var baseArt=new CityStreetCraft();
            float z=f.FloorCentre.z,front=z-f.HalfDepth,h=f.FloorCentre.y;
            baseArt.Box(0,0,z,2*f.HalfWidth+.16f,h,2*f.HalfDepth+.16f,f.Stone);
            baseArt.Box(f.FrontDoor,0,front-.44f,f.DoorWidth+.67f,h*.5f,.65f,f.Stone);
            baseArt.Box(f.FrontDoor,h*.5f,front-.28f,f.DoorWidth+.46f,h*.5f,.49f,f.Stone);
            return baseArt.Finish("City / preserved threshold");
        }

        // For an inset hall or cottage the facility first fits the regional
        // model to its courtyard. Then the whole facility fits the street lot.
        bool FitSection(CityBuilding b)
        {
            roomSides=0;doorX=0;
            floorOffset=Vector3.up*.178f;
            if(IsSiteWork(b) || b.VillageWork!=CountryTrade.None)return false;
            if(IsSkyline(b) && (b.Landmark==CityLandmarkKind.Stadium ||
                b.Landmark==CityLandmarkKind.HelixTower && roomLevel>1 ||
                b.Landmark==CityLandmarkKind.Observatory && interiorUse==CityInteriorUse.Observation))
            {
                var spec=SkylineSpec(b,CityStreetHouses.Variant(b.Centre),2);
                roomDeck=new CityInteriorDeck(b.Landmark,lotSize.x,lotSize.z,roomLevel,b.Storeys,spec.Variant);
                roomSides=roomDeck.Sides;
                RoomScale=Vector3.one;
                return true;
            }
            bool civic=b.Kind is CityBuildingKind.Hall or CityBuildingKind.TownCentre;
            bool cottage=b.Kind==CityBuildingKind.House && !StreetHouse(b) && !IsSkyline(b);
            if(!civic && !cottage && b.Kind is not (CityBuildingKind.Hut or CityBuildingKind.Longhouse) &&
                !StreetHouse(b))return false;

            int v=CityStreetHouses.Variant(b.Centre);
            var exterior=Model(b,v,true);
            if(!exterior)return false;
            var bounds=exterior.bounds;
            var scale=new Vector3(lotSize.x/bounds.size.x,1,lotSize.z/bounds.size.z);
            if(b.Facility==null)scale.y=Mathf.Min(scale.x,scale.z);
            var centre=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            var origin=-Vector3.Scale(centre,scale);
            CityRoomSection shape;
            if(StreetHouse(b) && CityStreetHouses.TryFittings(exterior,out var info))
            {
                scale.y=Mathf.Clamp(scale.y,.90f,1.13f);
                origin=-Vector3.Scale(centre,scale);
                var p=info.FloorCentre;
                foundation=StreetSill(info);
                foundationFit=Matrix4x4.TRS(origin,Quaternion.identity,scale);
                shape=new(p.x,p.y,p.z,2*(roomLevel==1?info.HalfWidth:info.UpperWidth),
                    2*(roomLevel==1?info.HalfDepth:info.UpperDepth),0,roomLevel==1?info.FrontDoor:0);
            }
            else if(b.Kind==CityBuildingKind.Longhouse)shape=new(0,0,0,16,8);
            else if(b.Kind==CityBuildingKind.Hut && !TownArchitecture.CampWallStyle(family))
                shape=CityModernModels.HutSection(CityModernModels.StyleOf(TownArchitecture.StyleOf(family).ToString()),v%3);
            else if(civic || cottage || b.Kind==CityBuildingKind.Hut)
            {
                int court=cottage?ResidentialStyle.Interior(RoomKey(b),1):v%3;
                if(b.Facility!=null)
                {
                    forecourt=CityModernModels.FacilityYard(b.Kind,family);
                    forecourtFit=Matrix4x4.TRS(origin,Quaternion.identity,scale);
                    var inset=civic?TownArchitecture.StreetMesh(family,TownBuildingKind.Hall,0,false).bounds:
                        TownArchitecture.Homestead(family,court,false).bounds;
                    var size=CityFacility.Size(b.Kind);
                    float w=civic?24:((float)size.Item1-1)*.86f,d=civic?15:((float)size.Item2-1)*.88f;
                    float k=Mathf.Min(w/inset.size.x,d/inset.size.z);
                    origin+=Vector3.Scale(scale,new Vector3(-inset.center.x*k,.4f-inset.min.y*k,(civic?4:.25f)-inset.center.z*k));
                    scale*=k;
                }
                shape=civic?TownArchitecture.CouncilSection(family):TownArchitecture.CottageSection(family,court%3);
                if(civic)
                {
                    foundation=TownArchitecture.CouncilBase(family);
                    if((v is 0 or 1 or 3) && TownArchitecture.IsGuildHall(exterior,false))origin.x=-origin.x;
                    foundationFit=Matrix4x4.TRS(origin,Quaternion.identity,scale);
                }
                else
                {
                    foundation=cottage?TownArchitecture.HomesteadYard(family,court):TownArchitecture.CottageYard(family,court);
                    foundationFit=Matrix4x4.TRS(origin,Quaternion.identity,scale);
                }
            }
            else return false;

            RoomScale=shape.Extent(scale);
            roomSides=shape.Sides;
            doorX=shape.Entry*10/shape.Width;
            floorOffset=origin+Vector3.Scale(shape.Floor,scale);
            floorOffset.y=Mathf.Max(.178f,floorOffset.y+.018f);
            return true;
        }
    }
}
