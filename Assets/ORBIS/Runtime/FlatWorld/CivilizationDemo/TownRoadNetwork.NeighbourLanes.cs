using System;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        // A nearby town must already be connected to the mother city. A
        // last-mile walk cannot be the first route into a separate region.
        bool NeighbourReady(TownSite farm,TownSite neighbour,CityStreetAccess rural,CityStreetAccess urban)
        {
            if(boundWorld==null || !farm.Village || neighbour.Village || farm.RuralStage<0 || farm.RuralStage>2 ||
                farm.City?.Realm==null || farm.City==neighbour.City || farm.City.Realm!=neighbour.City?.Realm ||
                rural.Curtains!=null || urban.Curtains!=null || rural.RoadEra<4 || urban.Era<4 ||
                rural.Pioneer || urban.Pioneer || farm.Scale<=0 || neighbour.Scale<=0)return false;
            int home=farm.City.Id;
            var project=FindLink(farm.Key,home);
            if(project?.Construction==null || !project.Construction.Completed ||
                !OpenStreet(project) || project.Road.StreetJoin?.Passable!=true)return false;
            if((project.A.Key==farm.Key?project.AccessA:project.AccessB)!=rural ||
                (project.A.Key==home?project.AccessA:project.AccessB)!=StreetMaps.Access(home))return false;
            var main=FindLink(home,neighbour.Key);
            if(main!=null && !OpenStreet(main))return false;
            var pair=Pair(home,neighbour.Key);
            if(RoadBuildingSystem.Get(pair) is RoadLink r && r.building>0 ||
                CityStyleSystem.Roadless(farm.City) || CityStyleSystem.Roadless(neighbour.City) ||
                OverlandEconomyDirector.IsCityUnderAttack(boundWorld,farm.City) ||
                OverlandEconomyDirector.IsCityUnderAttack(boundWorld,neighbour.City))return false;
            if(main!=null)return true;
            if(!junctions.TryGetValue(pair,out var local) || !local.Passable ||
                local.Left!=StreetMaps.Access(pair.Item1) || local.Right!=StreetMaps.Access(pair.Item2))return false;
            if(local.Seam?.Passable==true)return true;
            foreach(var surface in local.Surfaces)
                if(surface.StreetJoin?.Passable==true && surface.HasContinuousGround())return true;
            return false;

            static bool OpenStreet(Link link)=>link.Open && !link.Building && link.Road?.BuiltProgress>=.99999f &&
                link.RejectedA==null && link.RejectedB==null && link.Road.HasContinuousGround();
        }

        // The negative village key sorts before the urban key. A single
        // outward street end may meet the side of the ring as a T junction.
        // This is a district surface only. No link, tile, work stamp or cargo.
        void JoinNeighbourLane(TownSite farm,TownSite town,Joint joint)
        {
            var rural=joint.Left;var urban=joint.Right;
            if(!farm.Village || town.Village)return;
            const double limit=24;
            double scale=Math.Min(town.Scale,farm.Scale);
            double range=scale*limit;
            double best=double.PositiveInfinity;
            TownMapRoad winner=null;
            foreach(var tip in rural.Ends)
            {
                if(tip.Kind>=StreetClass.Expressway || tip.Point.Length<8)continue;
                var start=tip.World(farm);
                if(!urban.Join(town,start,out var into,range/town.Scale) || into.Kind>=StreetClass.Expressway)continue;
                var finish=into.World(town);
                var u=AtSite(farm,finish)-tip.Point;var v=AtSite(town,start)-into.Point;
                double length=u.Length*farm.Scale;
                if(length<2*scale || length>range || length>=best || CityPoint.Dot(u.Normalized,tip.Out)<.55 ||
                    CityPoint.Dot(v.Normalized,into.Out)<.48 ||
                    !rural.FreeMouth(tip.Point,u.Normalized) || !urban.FreeMouth(into.Point,v.Normalized) ||
                    !rural.EmptyApron(farm,tip,finish) || !urban.EmptyApron(town,into,start))continue;
                double width=Math.Min(1.94*scale,Math.Min(rural.HalfWidth(tip.Kind)*farm.Scale,urban.HalfWidth(into.Kind)*town.Scale));
                if(ConflictsWithRail(farm,tip.Point,tip.Point+u,width/farm.Scale) ||
                    ConflictsWithRail(town,into.Point+v,into.Point,width/town.Scale))continue;
                var line=FarmApproach(farm,town,tip,into,.3);
                if(!AcrossHomeGround(line,width))continue;
                var road=new TownMapRoad(root,map,line,angle,mapRenderer,Array.Empty<int>(),(float)(width/angle))
                    {NeighbourRadius=width};
                corridor.Clear();corridor.Add((farm,rural));corridor.Add((town,urban));
                StreetMaps.Surroundings(road.At(.5f),road.TotalLength*.5+angle,corridor);
                if(road.TotalLength>range || road.TotalLength>=best || !road.DryMarket(corridor))
                {road.Dispose();continue;}
                road.PrintAs(StreetClass.Street);
                road.SetSurfaceStyle(Math.Min(rural.RoadEra,urban.Era)>=5 ? TownMapRoad.SurfaceStyle.CityAsphalt :
                    TownMapRoad.SurfaceStyle.UrbanCollector);
                road.SurveyStreet(StreetMaps,farm,town,rural,urban,true,corridor);
                if(road.StreetJoin?.Passable!=true || ThirdPartyObstruction(farm,town,road.StreetJoin))
                {road.Dispose();continue;}
                winner?.Dispose();winner=road;best=road.TotalLength;
            }
            if(winner!=null)joint.Surfaces.Add(winner);

            bool AcrossHomeGround(PlanetLocation[] path,double half)
            {
                for(int i=1;i<path.Length;i++)
                {
                    var a=AtSite(farm,path[i-1]);var b=AtSite(farm,path[i]);
                    var shoulder=(b-a).Normalized.Perp*(half/farm.Scale);
                    int n=Math.Max(1,(int)Math.Ceiling((b-a).Length/1.2));
                    for(int j=0;j<=n;j++)
                    for(int side=-1;side<=1;side++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)j/n)+shoulder*side;
                        var location=WorldAt(farm,p);
                        int tile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(location)*map.Width,
                            PlanetCoordinateSystem.MapV(location)*map.Height,map.Width,map.Height);
                        if(tile<0 || map.Buildings[tile]==Structure.Bridge || map.Water[tile]!=WaterKind.Land ||
                            boundWorld.RealmAt(tile)!=farm.City.Realm ||
                            TownSettlement.SurveyTerrain(farm,map,new Vector2((float)p.X,(float)p.Y),true)!=UrbanTerrainKind.DryFlat)
                            return false;
                    }
                }
                return true;
            }
        }
    }
}
