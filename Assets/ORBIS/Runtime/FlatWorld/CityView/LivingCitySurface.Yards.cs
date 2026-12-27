using System.Collections.Generic;
using UnityEngine;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        Dictionary<(CityYardKind,int,TownArchitecture.YardCraft,int,bool),Mesh> yardModels=>activeArt.Yards;
        TownArchitecture.YardCraft yardCraft;
        List<CityYard> yards;
        struct YardLocation
        {
            internal PlanetLocation Where;
            internal int FirstRoot;
            internal int Revision;
            internal bool Known, Blocked;
        }
        YardLocation[] yardGeo;
        readonly List<PlanetLocation> plantedRoots=new();
        internal int PlantedCourtsDrawn {get;private set;}
        internal int PlantedTreesDrawn {get;private set;}
        internal int YardsDrawn {get;private set;}
        internal int YardTreesDrawn {get;private set;}

        static readonly Unity.Profiling.ProfilerMarker drawYards=new("ORBIS.Plants.Yards");
        static readonly Unity.Profiling.ProfilerMarker testYardRoads=new("ORBIS.Plants.YardRoads");
        static readonly Unity.Profiling.ProfilerMarker plantYardTree=new("ORBIS.Plants.YardTrees");
        static readonly Unity.Profiling.ProfilerMarker placeYardItem=new("ORBIS.Plants.YardRoots");
        static readonly Unity.Profiling.ProfilerMarker drawYardPlaza=new("ORBIS.Plants.YardPlaza");
        static readonly Unity.Profiling.ProfilerMarker makeYardItem=new("ORBIS.Plants.YardModel");

        void DrawCourtyards()
        {
            using var measure=drawYards.Auto();
            YardsDrawn=YardTreesDrawn=0;
            PlantedCourtsDrawn=PlantedTreesDrawn=0;
            trees?.BeginCourtyardTrees();
            DrawYards(this);
            foreach(var district in adjoining)
                if(district.drawing) DrawYards(district);
            trees?.FinishCourtyardTrees();
        }

        void DrawYards(LivingCitySurface district)
        {
            if(district.yards==null) return;
            int era=district.plan.Era;
            float ppm=district.frame.PixelsPerMetre;
            bool close=ppm>=8;
            int version=trees?.CourtyardRoadVersion ?? -1;
            if(district.yardGeo==null)
            {
                district.plantedRoots.Clear();
                district.yardGeo=new YardLocation[district.yards.Count];
                district.yardCraft=era>=5 ? default : TownArchitecture.YardCraftOf(district.family);
            }
            for(int index=0;index<district.yards.Count;index++)
            {
                var item=district.yards[index];
                bool tree=item.Kind==CityYardKind.Tree;
                if(!tree && ppm*item.Radius<2.1f) continue;
                var pos=P(item.Centre,item.Planted?.032f:tree || era>=5 ? .085f : .012f);
                var treePoint=tree && district!=this ? district.placement.MultiplyPoint3x4(pos) : pos;
                float reach=item.Planted?(float)item.Radius+8f:3f;
                if(tree ? trees==null || !trees.CourtyardVisible(district.site.Tile,treePoint,
                    ppm/frame.PixelsPerMetre,item.Variant) : !district.frame.Visible(pos,reach))continue;
                if(OpenRoom!=null && district==this &&
                    MasksFloor(pos,tree || item.Planted?8f:2.6f,(float)item.Radius*2,(float)item.Radius*2,item.Axis))continue;
                // A new survey connection can run over formerly vacant ground.
                ref var geo=ref district.yardGeo[index];
                if(!geo.Known || geo.Revision!=version)
                {
                    using var roads=testYardRoads.Auto();
                    if(!geo.Known)geo.Where=district.site.Offset(new Vector2(pos.x,pos.z)*CityViewTerrain.TownMetresPerCityMetre);
                    geo.Blocked=trees!=null && trees.CourtyardOnRoad(geo.Where,(float)item.Radius*district.site.Scale);
                    geo.Revision=version;
                    geo.Known=true;
                }
                if(geo.Blocked)continue;
                if(item.Planted)
                {
                    // A lift, canal bank or cultivated plot can arrive after
                    // the immutable survey. Yield the whole group together.
                    float radius=(float)item.Radius;
                    if(district.WatchGround(item.Centre,radius) || district.HarvestGround(item.Centre,radius))continue;
                    DrawPlantedCourt(district,item,pos,ppm,ref geo);
                    continue;
                }
                if(tree)
                {
                    using var treeMeasure=plantYardTree.Auto();
                    if(trees!=null && trees.CourtyardTree(district.site.Tile,geo.Where,treePoint,
                        ppm/frame.PixelsPerMetre,item.Variant))
                    {
                        YardTreesDrawn++;
                        YardsDrawn++;
                    }
                    continue;
                }
                var scale=1f;
                if(era<5 && trees!=null)
                {
                    using var roots=placeYardItem.Auto();
                    var ownerPoint=district==this ? pos : district.placement.MultiplyPoint3x4(pos);
                    var shifted=ownerPoint;
                    float ratio=ppm/frame.PixelsPerMetre;
                    if(!trees.FitYardRoots(ownerPoint,(float)item.Radius*ratio,ref shifted,ref scale))continue;
                    if(scale<1)pos=district==this ? shifted : district.placement.inverse.MultiplyPoint3x4(shifted);
                }
                var key=TownArchitecture.YardKey(item.Kind,item.Variant,era,district.yardCraft,close);
                using(drawYardPlaza.Auto())
                if(DrawPlaza(district,item,key.kind,pos,scale,close))
                {
                    YardsDrawn++;
                    continue;
                }
                // Start just ahead of 8 px/m. A cold jump draws the same yard
                // with its district geometry until its fine mesh is available.
                if(ppm>=6)
                {
                    var fine=key;
                    fine.close=true;
                    if(!yardModels.ContainsKey(fine))
                    {
                        if(ClaimDetail())yardModels.Add(fine,TownArchitecture.YardModel(fine));
                        else key.close=false;
                    }
                }
                if(!yardModels.TryGetValue(key,out var mesh))
                {
                    using var construction=makeYardItem.Auto();
                    mesh=TownArchitecture.YardModel(key);
                    yardModels.Add(key,mesh);
                }
                // A narrow stall still needs headroom. Keep awnings, counters,
                // the well winch and seats at their original working height.
                district.PlaceStructure(mesh,pos,Alignment(item.Axis),new Vector3(scale,1,scale));
                YardsDrawn++;
            }
        }

        void DrawPlantedCourt(LivingCitySurface district,in CityYard item,Vector3 pos,float ppm,ref YardLocation geo)
        {
            var kind=item.Kind;
            int era=district.plan.Era,dye=CityCourtyardArt.Dye(item.Variant);
            bool close=ppm>=7;
            var key=(kind,era,default(TownArchitecture.YardCraft),dye,close);
            if(!yardModels.TryGetValue(key,out var mesh))
            {
                if(close && !ClaimDetail())key.Item5=false;
                if(!yardModels.TryGetValue(key,out mesh))
                {
                    using var construction=makeYardItem.Auto();
                    yardModels.Add(key,mesh=CityCourtyardArt.Build(kind,era,dye,key.Item5));
                }
            }
            district.PlaceStructure(mesh,pos,Alignment(item.Axis),Vector3.one*(float)item.PlantScale);
            YardsDrawn++;
            PlantedCourtsDrawn++;
            if(item.TreeCount==0 || trees==null)return;
            using var treeMeasure=plantYardTree.Auto();
            // The geographic transform is expensive. Derive it once per
            // immutable paving sheet, even when the district moves in view.
            var roots=district.plantedRoots;
            if(geo.FirstRoot==0)
            {
                geo.FirstRoot=roots.Count+1;
                for(int i=0;i<item.TreeCount;i++)
                {
                    var p=item.TreeAt(i).root;
                    roots.Add(district.site.Offset(new Vector2((float)p.X,(float)p.Y)*CityViewTerrain.TownMetresPerCityMetre));
                }
            }
            for(int i=0;i<item.TreeCount;i++)
            {
                var (p,scale,seed)=item.TreeAt(i);
                var at=P(p,.094f);
                if(district!=this)at=district.placement.MultiplyPoint3x4(at);
                float height=(float)scale*ppm/frame.PixelsPerMetre;
                if(!trees.CourtyardVisible(district.site.Tile,at,height,seed) ||
                    !trees.CourtyardTree(district.site.Tile,roots[geo.FirstRoot-1+i],at,height,seed))continue;
                PlantedTreesDrawn++;
                YardTreesDrawn++;
                YardsDrawn++;
            }
        }

        void ReleaseYardModels()
        {
            ReleaseStreetLife();
            plantedRoots.Clear();
            PlantedCourtsDrawn=PlantedTreesDrawn=0;
            YardsDrawn=YardTreesDrawn=0;
        }
    }
}
