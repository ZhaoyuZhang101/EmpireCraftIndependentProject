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
            internal int Revision;
            internal bool Known, Blocked;
        }
        YardLocation[] yardGeo;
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
                district.yardGeo=new YardLocation[district.yards.Count];
                district.yardCraft=era>=5 ? default : TownArchitecture.YardCraftOf(district.family);
            }
            for(int index=0;index<district.yards.Count;index++)
            {
                var item=district.yards[index];
                bool tree=item.Kind==CityYardKind.Tree;
                if(!tree && ppm*item.Radius<2.1f) continue;
                var pos=P(item.Centre,tree || era>=5 ? .085f : .012f);
                var treePoint=tree && district!=this ? district.placement.MultiplyPoint3x4(pos) : pos;
                if(tree ? trees==null || !trees.CourtyardVisible(district.site.Tile,treePoint,
                    ppm/frame.PixelsPerMetre,item.Variant) : !district.frame.Visible(pos,3))continue;
                if(OpenRoom!=null && district==this &&
                    MasksFloor(pos,tree?7f:2.6f,(float)item.Radius*2,(float)item.Radius*2,item.Axis))continue;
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

        void ReleaseYardModels()
        {
            ReleaseStreetLife();
            YardsDrawn=YardTreesDrawn=0;
        }
    }
}
