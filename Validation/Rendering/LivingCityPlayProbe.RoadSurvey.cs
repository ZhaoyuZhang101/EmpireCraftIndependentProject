// The private test tree uses the shared live A* engine. The full-radius
// reference runs after StreetEntry's camera and construction measurements.
#if UNITY_EDITOR
using System;
using System.Linq;

namespace Orbis.Flat
{
    internal sealed partial class TownAstarNavigation
    {
        internal int RoadGraphCells=>roadGraph?.nodes?.Length??0;
        internal void FullRoadSurvey(WorldData data,int start)=>BuildRoadGraph(data,start);

        internal bool CanReachRim(WorldData data,int start,int end)
        {
            BuildRoadGraph(data,start,SurveyRadius(data,start,end));
            try
            {
                if(!TryPath(roadGraph,roadNodes[start],roadNodes[end],out var path,roadTraversal))return false;
                try { return roadRadius<RoadRadius && path.path.Count==12 && roadTraversal.VisitedRim; }
                finally { path.Release(this); }
            }
            finally { ReleaseRoad(); }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckRoadSurveys()
        {
            using var nearby=new TownAstarNavigation(app.transform);
            using var reference=new TownAstarNavigation(app.transform);
            int cases=0,small=0,shortRows=0,fullRows=0,live=0;
            bool Compare(WorldData data,int a,int b,string label,bool reuse=false)
            {
                if(!reuse)nearby.ReleaseRoad();
                bool found=nearby.TryFindRoad(data,a,b,out var actual);
                int chosen=nearby.RoadGraphCells;
                reference.FullRoadSurvey(data,a);
                bool expected=reference.TryFindRoad(data,a,b,out var route);
                int original=reference.RoadGraphCells;
                reference.ReleaseRoad();
                Check(found==expected && actual.SequenceEqual(route),"A* changed the road at "+label);
                if(chosen<original)small++;
                shortRows+=chosen;fullRows+=original;
                cases++;
                return found;
            }

            var world=new WorldData(128,64,"district road survey",TerrainPreset.Continents);
            int start=world.Index(20,31),end=world.Index(23,31);
            Check(Compare(world,start,end,"plain"),"open road missing");
            int initial=nearby.RoadGraphCells;
            Check(Compare(world,start,world.Index(20,33),"same source",true),"local second destination missing");
            Check(Compare(world,start,world.Index(38,31),"different radius",true),"distant route missing");
            Check(!Compare(world,start,world.Index(41,31),"outside original reach",true),"road radius grew");

            for(int row=23;row<=39;row++)world.Water[world.Index(21,row)]=WaterKind.Lake;
            world.MarkLocalTerrainEdited();
            Check(Compare(world,start,end,"lake detour"),"larger survey did not find a detour");
            int detour=nearby.RoadGraphCells;
            for(int row=0;row<world.Height;row++)world.Water[world.Index(21,row)]=WaterKind.Lake;
            world.MarkLocalTerrainEdited();
            Check(!Compare(world,start,end,"impassable",true),"surveyor crossed the lake");
            int ford=world.Index(21,31);
            world.Water[ford]=WaterKind.River;
            world.Buildings[ford]=Structure.Bridge;
            world.Touch(ford);
            Check(Compare(world,start,end,"new bridge",true),"bridge ignored");
            Check(Compare(world,world.Index(127,40),world.Index(1,40),"date line"),"longitude seam");
            int south=world.Index(52,0),north=world.Index(46,63);
            Check(Compare(world,south,world.SphereNeighbor(south,2),"south pole"),"south pole edge");
            Check(Compare(world,north,world.SphereNeighbor(north,3),"north pole"),"north pole edge");
            world.Elevation[world.Index(70,31)]=1780;
            for(int x=68;x<74;x++)world.Buildings[world.Index(x,33)]=Structure.Road;
            world.MarkLocalTerrainEdited();
            Check(Compare(world,world.Index(68,31),world.Index(73,31),"valley"),"mountain route");
            for(int i=0;i<8;i++)
                Compare(world,world.Index(68+i,34),world.Index(68+i*2,37+i%3),"ties "+i);

            // The only connection is a U-shaped land bridge. Its turn
            // touches the outer ring even though the narrow search succeeds.
            var inlet=new WorldData(128,64,"rim",TerrainPreset.Continents);
            Array.Fill(inlet.Water,WaterKind.Lake);
            for(int y=31;y<=35;y++)
            {
                inlet.Water[inlet.Index(20,y)]=WaterKind.Land;
                inlet.Water[inlet.Index(22,y)]=WaterKind.Land;
            }
            inlet.Water[inlet.Index(21,35)]=inlet.Water[end]=WaterKind.Land;
            Check(reference.CanReachRim(inlet,start,end),"fixture never reached the rim");
            Check(Compare(inlet,start,end,"successful rim retry") && nearby.RoadGraphCells==detour,
                "accepted the provisional route after reaching the rim");

            var survey=new TownSiteCatalog(site.City.World);
            survey.Refresh();
            foreach(var village in survey.Sites)
            {
                if(!village.Village || village.City==null)continue;
                var city=survey.Sites.FirstOrDefault(s=>!s.Village && s.City==village.City);
                if(city==null || city.Tile==village.Tile)continue;
                Compare(app.World,city.Tile,village.Tile,"live "+city.Key+" to "+village.Key);
                if(++live==10)break;
            }
            nearby.ReleaseRoad();
            Report($"ENTRY ROUTES tests={cases} live={live} short={small} first={initial} detour={detour} rimRetry=true finalCells={shortRows}/{fullRows}");
            Check(initial>0 && initial<detour && small>0 && !nearby.HasRoadGraph && !reference.HasRoadGraph,
                "expected a small survey, full detour and released A* graphs");
        }
    }
}
#endif
