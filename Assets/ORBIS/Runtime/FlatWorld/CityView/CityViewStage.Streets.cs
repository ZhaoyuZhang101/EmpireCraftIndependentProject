using System;
using UnityEngine;
using UnityEngine.Rendering;
using Art=Orbis.Flat.LivingCitySurface.HeritageModel;

namespace Orbis.Flat
{
    public sealed partial class CityViewStage
    {
        Mesh Skyline(CityGrowth city,CityBuilding b,int variant,uint key,bool entrance)
        {
            bool major=b.Landmark!=CityLandmarkKind.None;
            int corner=CityLandmarkSpec.NeedsCorner(b)?CityLandmarkSpec.CornerIndex(b,city.Graph):0;
            int look=CityLandmarkSpec.Design(variant,key);
            int line=entrance?metro?.For(b)?.Route.Number??0:0;
            var spec=new CityLandmarkSpec(b,look,corner,major || entrance || b.Storeys>=22?1:0,
                CityModernModels.StyleOf(family),city.Era==4,entrance,line,TownArchitecture.StyleOf(family));
            if(!skylineKit.TryGetValue(spec.Key,out var model))
            {
                model=new CityLandmarkGeometry(spec).Build();
                meshes.Add(model);
                skylineKit.Add(spec.Key,model);
            }
            if(major)LandmarkCount++;
            if(entrance)MetroCount++;
            return model;
        }

        Mesh PlotMesh(CityGrowth city,CityBuilding b,int variant,uint key,bool entrance)
        {
            if(CityAmenities.Is(b.Kind))
            {
                int style=CityAmenityArt.Style(city.Era),v=CityAmenities.Variant(b);
                var code=(b.Kind,style,v);
                if(!cottages.TryGetValue(code,out var item))
                {
                    cottages[code]=item=CityAmenityArt.Build(b,v,style,false);
                    meshes.Add(item);
                }
                return item;
            }
            if(b.VillageWork!=CountryTrade.None)
                return TownArchitecture.RuralWork(b.VillageWork,b.Kind==CityBuildingKind.Store,
                    Math.Max(city.Era,b.RuralEra),family,false);
            if(CityLandmarkSpec.Fits(b,city.Era))return Skyline(city,b,variant,key,entrance);
            if((city.Era>=1 || b.RuralEra>=1) && b.ContractIndex<0 &&
                b.Kind is CityBuildingKind.House or CityBuildingKind.Rowhouse or CityBuildingKind.Villa)
            {
                int era=b.RuralEra>0 ? b.RuralEra :
                    city.IsHistoric(b.Centre)?Math.Min(3,city.Era):city.Era;
                variant=CityStreetHouses.Design(variant,key);
                var code=(b.Kind,era,variant);
                if(!cottages.TryGetValue(code,out var house))
                {
                    cottages[code]=house=CityStreetHouses.Build(family,era,b.Kind,variant,false);
                    meshes.Add(house);
                }
                return house;
            }
            switch(b.Kind)
            {
                case CityBuildingKind.House:return TownArchitecture.Homestead(family,ResidentialStyle.Interior(key,1),true);
                case CityBuildingKind.Hall:return GameMesh(TownBuildingKind.Hall,0);
                case CityBuildingKind.Palace:return TownArchitecture.PalaceResidence(family,true);
                case CityBuildingKind.Market:return GameMesh(TownBuildingKind.Market,0);
                case CityBuildingKind.Workshop:return GameMesh(TownBuildingKind.Workshop,0);
                case CityBuildingKind.Watchtower:return GameMesh(TownBuildingKind.Watchtower,0);
                case CityBuildingKind.Granary:return GameMesh(TownBuildingKind.Granary,0);
                case CityBuildingKind.Hut:
                    int hut=CityModernModels.HutDesign(variant%3,key);
                    return TownArchitecture.CampWallStyle(family)?
                        TownArchitecture.CampLodge(family,hut,true):CityModernModels.Hut(family,hut);
                case CityBuildingKind.Longhouse:return CityModernModels.Longhouse(family,key,false);
                case CityBuildingKind.Kiln:return CityModernModels.Kiln();
                case CityBuildingKind.Pen:return CityModernModels.Pen();
                case CityBuildingKind.Store:return CityModernModels.Store();
                case CityBuildingKind.Hearth:return CityModernModels.Hearth();
                case CityBuildingKind.Totem:return CityModernModels.Totem();
                case CityBuildingKind.Warehouse:
                case CityBuildingKind.Factory:
                    return CityModernModels.Get(b.Kind,(float)b.Width,(float)b.Depth,b.Storeys,CityStreetHouses.Design(variant,key),family);
                default:return CityModernModels.Get(b.Kind,(float)b.Width,(float)b.Depth,b.Storeys,variant,family);
            }
        }

        static Vector3 Foot(Bounds bounds)=>new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);

        void FurnishPlot(CityGrowth city,Bucket bucket,CityBuilding b,Quaternion rotation)
        {
            // The same door and facade hash as the street camera. Traversal
            // indices change every time an adjacent block acquires a building.
            uint seed=CityLandmarkPlanner.DoorKey(city.Site.Seed,b.Centre);
            int variant=CityStreetHouses.Variant(b.Centre);
            bool entrance=metro?.Serves(b)==true;
            Mesh mesh=PlotMesh(city,b,variant,seed,entrance);
            if(!mesh)return;
            var bounds=mesh.bounds;
            float width=(float)b.Width,depth=(float)b.Depth;
            float x=width/Mathf.Max(.001f,bounds.size.x),z=depth/Mathf.Max(.001f,bounds.size.z);
            bool house=b.Kind is CityBuildingKind.House or CityBuildingKind.Villa or CityBuildingKind.Rowhouse;
            bool large=CityLandmarkSpec.Fits(b,city.Era) || b.Kind is CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Highrise
                or CityBuildingKind.Factory or CityBuildingKind.Warehouse || b.Landmark!=CityLandmarkKind.None ||
                CityLandmarkPlanner.AdaptedShop(b);
            bool streetHouse=house && b.ContractIndex<0 && (city.Era>=1 || b.RuralEra>=1);
            float y=large || CityAmenities.Is(b.Kind)?1:streetHouse?Mathf.Clamp(Mathf.Min(x,z),.90f,1.13f):Mathf.Min(x,z);
            var scale=new Vector3(x,y,z);
            var foot=P(b.Centre,.12f);
            var position=foot;
            bool palace=b.Kind==CityBuildingKind.Palace;
            if(palace)
            {
                // The gate court, two banner courts and residence fit the
                // very same protected footprint as in LivingCitySurface.
                scale.x*=.815f;scale.z*=.595f;
                scale.y=Mathf.Clamp(Mathf.Min(scale.x,scale.z),1.65f,3.35f);
                position+=rotation*Vector3.forward*(depth*.157f);
            }
            var (wall,roof)=ColoursOf(mesh);
            if(!mesh.isReadable && large)
                (wall,roof)=CityLandmarkGeometry.Silhouette(b,variant,seed,city.Era==4);
            bool gable=house && !large || b.Kind is CityBuildingKind.Hall or CityBuildingKind.Market or
                CityBuildingKind.Workshop or CityBuildingKind.Watchtower or CityBuildingKind.Granary or
                CityBuildingKind.Longhouse or CityBuildingKind.Warehouse or CityBuildingKind.Palace;
            var now=new Standing(b,Mathf.Max(.25f,bounds.size.y*scale.y),wall,roof,gable,entrance);
            var curve=Programme(b,bucket,seed,now);
            AddModel(bucket,mesh,position-rotation*Vector3.Scale(Foot(bounds),scale),rotation,scale,curve);
            shade.Plot(foot,rotation,now.Size,curve);
            if(palace)
            {
                var court=TownArchitecture.PalaceCourtMesh(family);
                var box=court.bounds;
                var garden=new Vector3(width/box.size.x,1,depth/box.size.z);
                garden.y=Mathf.Clamp(Mathf.Min(garden.x,garden.z)*.82f,1.6f,2.85f);
                AddModel(bucket,court,foot-rotation*Vector3.Scale(Foot(box),garden),rotation,garden,curve);
                prominent.Add(court);
            }
            // The silhouette of a landmark or a preserved civic hall should
            // not turn into an anonymous cuboid at the district LOD switch.
            if(palace || CityAmenities.Is(b.Kind) || b.VillageWork!=CountryTrade.None || b.Kind==CityBuildingKind.Hall ||
                b.Landmark!=CityLandmarkKind.None || entrance)
            {
                prominent.Add(mesh);
                return;
            }
            var batch=bucket.ProxyBatch;
            int start=batch.V.Count;
            var size=now.Size;
            size.x*=.94f;size.z*=.94f;
            var proxy=Matrix4x4.TRS(StageOrigin+position,rotation,Vector3.one);
            if(large && b.Kind is CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Highrise)
                SkylineOutline(batch,proxy,b,size,wall,roof,CityLandmarkSpec.Design(variant,seed));
            else batch.Block(proxy,Vector3.zero,size,gable,wall,roof);
            batch.Stamp(start,curve);
        }

        static void SkylineOutline(LitBatch batch,Matrix4x4 proxy,CityBuilding building,Vector3 size,
            Color32 wall,Color32 roof,int variant)
        {
            if(building.Kind==CityBuildingKind.Highrise && building.Storeys>=8)
            {
                float baseHeight=Mathf.Min(12,size.y*.28f);
                batch.Block(proxy,Vector3.zero,new Vector3(size.x,baseHeight,size.z),false,wall,roof);
                float crown=building.Storeys>=10?Mathf.Min(size.y*.22f,5.7f+3.64f*(variant%4)):2;
                batch.Block(proxy*Matrix4x4.Translate(Vector3.up*baseHeight),Vector3.zero,
                    new Vector3(size.x*.82f,size.y-baseHeight-crown,size.z*.76f),false,wall,roof);
                batch.Block(proxy*Matrix4x4.Translate(Vector3.up*(size.y-crown)),Vector3.zero,
                    new Vector3(size.x*.64f,crown,size.z*.58f),false,roof,roof);
            }
            else
            {
                var body=new Vector3(size.x-.62f,size.y-1.27f,size.z-.98f);
                batch.Block(proxy,Vector3.zero,body,false,wall,roof);
                batch.Block(proxy*Matrix4x4.Translate(Vector3.up*body.y),Vector3.zero,
                    new Vector3(size.x*.34f,1.27f,size.z*.42f),false,Shade(wall,.74f),roof);
            }
        }

        void FurnishHeritage(CityGrowth city,CityLayout layout)
        {
            if(layout.Courtyards.Count>0)
            {
                var yards=new Mesh[2*((int)CityYardKind.Meadow+1)];
                foreach(var yard in layout.Courtyards)
                {
                    int dye=CityCourtyardArt.Dye(yard.Variant),id=2*(int)yard.Kind+dye;
                    var bucket=BucketAt(yard.Centre);
                    if(!yards[id])
                    {
                        yards[id]=CityCourtyardArt.Build(yard.Kind,city.Era,dye,false);
                        meshes.Add(yards[id]);
                    }
                    AddModel(bucket,yards[id],P(yard.Centre,.21f),Along(yard.Axis),(float)yard.PlantScale);
                    for(int i=0;i<yard.TreeCount;i++)
                    {
                        var (root,size,seed)=yard.TreeAt(i);
                        var tree=CityModernModels.Tree((int)(seed%3));
                        var at=P(root,.26f);
                        var scale=(float)size;
                        AddModel(bucket,tree,at,Quaternion.Euler(0,seed%360,0),scale);
                        shade.Plot(at,Quaternion.identity,new Vector3(3.4f,tree.bounds.size.y,3.4f)*scale,default);
                        bucket.ProxyBatch.Cone(StageOrigin+at,2.6f*scale,tree.bounds.size.y*scale,ColoursOf(tree).roof);
                    }
                }
            }
            if(layout.PreservedGates.Count==0 && layout.GardenParts.Count==0)return;
            var art=new Mesh[(int)Art.Count];
            var region=LivingCitySurface.HeritageRegion(city.Site.Style,CityStreetHouses.RegionOf(family));
            Mesh Get(Art type)
            {
                if(art[(int)type])return art[(int)type];
                var mesh=LivingCitySurface.BuildHeritage(type,false,region);
                art[(int)type]=mesh;
                meshes.Add(mesh);
                if(type is Art.Court or Art.Arch or Art.Pier or Art.Font or Art.Pavilion)prominent.Add(mesh);
                return mesh;
            }
            Mesh pole=null;
            foreach(var gate in layout.PreservedGates)
            {
                var bucket=BucketAt(gate.Position);
                var p=P(gate.Position,.13f);
                var q=Along(gate.Along);
                var scale=gate.Compact?new Vector3(.54f,.79f,.74f):Vector3.one;
                AddModel(bucket,Get(Art.Court),p,q,scale);
                shade.Plot(p,q,Vector3.Scale(scale,new Vector3(18.5f,12.8f,6.2f)),default);
                AddModel(bucket,Get(Art.Arch),p,q,scale);
                if(gateNation?.City!=null)
                {
                    if(!pole)
                    {
                        pole=CityStreetRampartArt.Make(WallPart.Standard,2,region,true);
                        meshes.Add(pole);
                    }
                    AddGateStandard(bucket,pole,p,q,2,region,scale.y);
                }
                for(int sign=-1;sign<=1;sign+=2)
                    AddModel(bucket,Get(Art.Pier),p+q*Vector3.right*(sign*6.64f*scale.x),q,scale);
                HeritageCount++;
            }
            foreach(var part in layout.GardenParts)
            {
                var bucket=BucketAt(part.Position);
                var kind=LivingCitySurface.GardenArt(part);
                bool tree=kind is Art.Grove or Art.Linden or Art.Elm;
                var q=tree?Quaternion.Euler(0,part.Variant%360,0):Along(part.Along);
                var p=P(part.Position,.21f);
                float height=tree?.88f+.01f*(part.Variant%24):1;
                AddModel(bucket,Get(kind),p,q,new Vector3(1,height,1));
                if(kind==Art.Pavilion)shade.Plot(p,q,new Vector3(6.8f,5.2f,6.8f),default);
                if(tree || kind==Art.Garden)shade.Plot(p,q,new Vector3(3.6f,7*height,3.6f),default);
                if(tree || kind==Art.Garden)
                    bucket.ProxyBatch.Cone(StageOrigin+p,2.23f,height*7.38f,
                        CityStreetCraft.Ink(kind==Art.Grove?0x558149:0x739852));
            }
        }

        void FurnishRail()
        {
            if(railway?.Active!=true)return;
            var line=railway;
            var at=line.Point(line.Platform);
            var bucket=BucketAt(new CityPoint(at.x,at.y));
            var p=new Vector3(at.x,.79f,at.y);
            var facing=Quaternion.LookRotation(new Vector3(line.Axis.x,0,line.Axis.y));
            void Part(RailPart part,float x,float z,Quaternion rot)
            {
                var mesh=TownArchitecture.RailVehicle(part);
                AddModel(bucket,mesh,p+facing*new Vector3(x,0,z),facing*rot,1f);
                prominent.Add(mesh);
            }
            for(int n=-1;n<=1;n++)Part(RailPart.Board,-3.09f,n*10,Quaternion.identity);
            Part(RailPart.Stairs,-3.09f,-15,Quaternion.AngleAxis(180,Vector3.up));
            Part(RailPart.Stairs,-3.09f,15,Quaternion.identity);
            if(line.Hall)
            {
                var hall=CityModernModels.Station();
                AddModel(bucket,hall,p+facing*new Vector3(-10.35f,.069f,0),facing*Quaternion.Euler(0,90,0),
                    new Vector3(.175f,.484f,.264f));
                prominent.Add(hall);
                Part(RailPart.HallFront,-10.35f,0,Quaternion.identity);
            }
            else Part(RailPart.Shelter,-3.09f,7.1f,Quaternion.identity);
        }

        void PanoramaTrain()
        {
            if(railway?.Active!=true)return;
            var line=railway;
            var at=line.Point(line.Centre);
            var centre=StageOrigin+new Vector3(at.x,.82f,at.y);
            if(!GeometryUtility.TestPlanesAABB(planes,new Bounds(centre,new Vector3(26,12,26))))return;
            var facing=Quaternion.LookRotation(new Vector3(line.Axis.x,0,line.Axis.y));
            void Part(RailPart part,float x,float y,float z,Quaternion rotation)
            {
                var transform=Matrix4x4.TRS(centre+facing*new Vector3(x,y,z),facing*rotation,Vector3.one);
                Graphics.DrawMesh(TownArchitecture.RailVehicle(part),transform,panorama,
                    StageLayer,stageCam,0,null,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                float z=sign*5.604f;
                if(!line.Modern && sign>0)
                {
                    Part(RailPart.Boiler,0,.135f,z,Quaternion.identity);
                    Part(RailPart.Tank,0,2.384f,z-1.197f,Quaternion.AngleAxis(90,Vector3.right));
                    for(int i=-1;i<=1;i++)
                    for(int side=-1;side<=1;side+=2)
                        Part(RailPart.Wheel,.79f*side,.81f,z+.713f+i*1.49f,
                            Quaternion.AngleAxis(line.Centre/.692f*Mathf.Rad2Deg,Vector3.right)*
                            Quaternion.AngleAxis(90,Vector3.forward));
                }
                else
                {
                    Part(line.Modern?RailPart.Motor:RailPart.Coach,0,.117f,z,
                        sign>0?Quaternion.identity:Quaternion.Euler(0,180,0));
                    float slide=line.Doors?Mathf.SmoothStep(0,1,Mathf.Min(line.Pause,
                        CityStreetRail.StationDwell-line.Pause)):0;
                    for(int i=-1;i<=1;i+=2)
                    for(int side=-1;side<=1;side+=2)
                        Part(RailPart.Doors,side*1.398f,.117f,z-3.596f*sign+
                            i*(.313f+(side<0?.57f*slide:0)),Quaternion.identity);
                }
            }
        }
    }
}
