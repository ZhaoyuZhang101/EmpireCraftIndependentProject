// A repeatable park block on the smallest real Earth map.
// The editor also samples the actual triangles of both pavement LODs.
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int ParkRoutes(CityCommon lawn)=>routes?.ParkRoutes(lawn)??-1;
    }

    internal sealed partial class CityStreetPaths
    {
        // Read the graph registered with A*, not the survey or the visible path.
        internal int ParkRoutes(CityCommon lawn)
        {
            PointNode Node(CityPoint p)
            {
                var key=PavementKey(p);
                foreach(var v in points)if(v.position==key)return v;
                return null;
            }
            var centre=Node(lawn.Centre);
            if(centre==null)return 0;
            foreach(var p in lawn.Circuit)
                if(Node(p)?.Area!=centre.Area)return 0;
            int connected=0;
            foreach(var e in lawn.Entrances)
            {
                var street=Node(e[0]);
                var park=Node(e[1]);
                if(street==null || park==null || street.Area!=centre.Area ||
                    street.connections.Length<2 || !street.connections.Any(c=>c.node==park))continue;
                var trip=ABPath.Construct((Vector3)street.position,(Vector3)centre.position);
                trip.Claim(this);
                try
                {
                    trip.nnConstraint.graphMask=GraphMask.FromGraph(graph);
                    AstarPath.StartPath(trip);
                    trip.BlockUntilCalculated();
                    if(!trip.error && trip.path.Count>=3 && trip.path[0]==street &&
                        trip.path[trip.path.Count-1]==centre && trip.path.Contains(park))connected++;
                }
                finally { trip.Release(this); }
            }
            return connected;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Four adjacent lawns at the southern edge of the original Earth
        // district. Keep this anchored to the same site and street entrances.
        static async Task CheckParkBlock(float unit)
        {
            var plan=demo.Streets.Plan;
            var layout=plan.Layout;
            var sites=new[]{new CityPoint(-6.5,-65),new CityPoint(-58.5,-91),
                new CityPoint(-39,-130),new CityPoint(-110.5,-91)};
            var parks=layout.Commons.Where(g=>sites.Any(p=>CityGeometry.Contains(g.Bound,p))).ToArray();
            Report($"PARK block={parks.Length} district={layout.Commons.Count} "+
                $"area={parks.Sum(g=>CityGeometry.SignedArea(g.Bound)):F1}");
            var focus=new Vector2(-58,-99)*CityViewTerrain.TownMetresPerCityMetre;
            await CentreOn(site.Offset(focus),unit*5.75f);
            await Wait(()=>demo.Streets.WalkersDrawn>0,"park foot traffic",20);
            await Frames(18);
            Shot("earth-park");
            Check(parks.Length==1 && sites.All(p=>CityGeometry.Contains(parks[0].Bound,p)),
                "adjoining commons still have separate enclosures");
            var park=parks[0];
            var paths=layout.Greenways.Where(path=>layout.IsCommonWalk(path) &&
                path.Length>1 && park.Circuit.Contains(path[1])).ToArray();
            var parts=layout.GardenParts.Where(part=>CityGeometry.Contains(park.Bound,part.Position)).ToArray();
            int shelters=parts.Count(part=>part.Kind==CityGardenKind.Pavilion);
            Report($"PARK entrances={paths.Length} pavilions={shelters} loop={park.Circuit.Length-1}");
            Check(paths.Length==sites.Length && shelters==1,"lost park entrance or repeated pavilions");
            Check(!CityLayout.OnRoad(plan.City.Graph,park.Bound) && !CityLayout.OnWall(plan.City,park.Bound) &&
                CityLayout.GroundOnBank(plan.City,park.Bound),"merged park left its block");
            int doors=demo.Streets.ParkRoutes(park);
            Report($"PARK A* street links={doors}/{paths.Length} rim={park.LawnInset?.Length}");
            Check(doors==paths.Length,"a shared-street visitor cannot reach the new park on foot");
            Check(park.LawnInset?.Length==park.Bound.Length,"missing grass edging around the shared park");
            SaveParkAtlas(plan,park);
            var crossing=park.Circuit[0];
            var step=new Vector2((float)crossing.X,(float)crossing.Y)*CityViewTerrain.TownMetresPerCityMetre;
            await CentreOn(site.Offset(step),unit*16);
            await Frames(24);
            Shot("earth-park-walk");
#if UNITY_EDITOR
            foreach(bool coarse in new[]{true,false})
            {
                var paving=CityStreetPaving.Bake(plan.City,layout,park.Centre,170,lowDetail:coarse);
                int missing=0;
                foreach(var path in paths)
                {
                    var p=path[0];var u=(path[1]-p).Normalized;
                    double half=0;
                    foreach(int id in plan.City.Graph.EdgesNear(p,p,1))
                    {
                        var road=plan.City.Graph.Edges[id];
                        if(CityGeometry.SegmentDistance(p,plan.City.Graph.PA(road),plan.City.Graph.PB(road),out _)>.01)continue;
                        half=Math.Max(half,plan.City.Graph.PavedHalfWidth(road.Class));
                    }
                    Check(half>0,"no street at the park entrance");
                    int misses=paving.CheckParkLip(p+u*half,u);
                    if(misses>0)Report($"PARK GAP {p} missing={misses}");
                    missing+=misses;
                }
                Report($"PARK coarse={coarse} missing={missing}/{paths.Length*527}");
                Check(missing==0,"paving missing at a park entrance");
            }
#endif
            var roofs=new CityParcelIndex();
            foreach(var lot in layout.Lots)
            {
                if(lot.Zone==CityZone.Field)roofs.Add(lot.Outline.ToArray());
                foreach(var b in lot.Buildings)roofs.Add(b.Footprint);
            }
            roofs.VisitFootprints(roof=>Check(!CityGeometry.Contains(park.Bound,roof[0]),"landscaped over an occupied lot"));
            for(int i=0;i<park.Bound.Length;i++)
                Check(!roofs.Blocked(park.Bound[i],park.Bound[(i+1)%park.Bound.Length],.01),
                    "garden crosses an existing farm or building");
        }

        static void SaveParkAtlas(CityViewResult plan,CityCommon park)
        {
            var map=new GoogleMaps2DRenderer(plan.City,plan.Layout,plan.Assessment);
            var view=new CityMapViewport(CityGeometry.Centroid(park.Bound),1440,810,5.65);
            var sheet=map.Draw(view,CityTheme.Streets);
            var paper=new Texture2D(view.Width,view.Height,TextureFormat.RGBA32,false);
            try
            {
                paper.LoadRawTextureData(sheet.Pixels);
                paper.Apply(false,false);
                File.WriteAllBytes(System.IO.Path.Combine(Folder,"earth-park-atlas.png"),paper.EncodeToPNG());
            }
            finally { UnityEngine.Object.Destroy(paper); }
        }
    }
}
#endif
