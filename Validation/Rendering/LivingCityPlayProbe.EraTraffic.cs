// -cityMode EraTraffic follows the same settlement through its street eras,
// including a return from electric traffic to a historic town.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal bool ValidationOnFoot(int slot)=>walkers[slot].InView && residents[slot].Drawn &&
            residents[slot].AtWork==null && !residents[slot].AtCourt && residents[slot]!=Keeper;
        internal int ValidationStripes=>crossings?.Count??0;
        internal bool ValidationLocalService=>transit!=null || laneSurvey!=null;
    }

    public static partial class LivingCityPlayProbe
    {
        // Older towns share the packed-earth or stone street with carts.
        // Check the city's real road classes and widths, including at bends.
        static bool OnSharedStreet(CityStreetGraph g,CityPoint p)
        {
            foreach(int index in g.EdgesNear(p,p,10))
            {
                var e=g.Edges[index];
                if(e.Class==StreetClass.Rail || e.Class==StreetClass.Expressway)continue;
                if(CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)<=g.PavedHalfWidth(e.Class)+.002)return true;
            }
            return false;
        }

        static async Task CheckEraTraffic()
        {
            app.SetFieldSaveTestPause(true);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float angle=2*Mathf.PI/app.World.Width;
            int issues=0,surveys=0;
            object last=null;
            foreach(int era in new[]{0,1,2,3,4,5,2})
            {
                CityMapLayer.PreviewEra=era;
                await CentreOn(site.Location,angle/site.Scale*6.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                    demo.Streets.Plan.Era==era && demo.Streets.Paved && demo.Streets.ValidationSeatsReady &&
                    demo.Streets.WalkersDrawn>0 && demo.CityMaps.Access(site.Key)?.Era==era,
                    "pedestrian survey E"+era,65);
                await Frames(50);
                var layer=demo.Streets;
                await Wait(()=>layer.ValidationSeatsReady && (era<5 || layer.Riders.Count>0),
                    "traffic ready E"+era,25);
                var graph=layer.Plan.City.Graph;
                var paths=layer.ValidationPedestrianPaths;
                var parcels=demo.CityMaps.Access(site.Key).Parcels;
                int motors=layer.Riders.Count,lights=layer.StreetSignals?.Arms.Count??0;
                int tracks=graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Rail);
                int fast=graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Expressway);
                int marks=paths.Routes.Sum(p=>Enumerable.Range(1,p.StopCount-1).Count(i=>p.Stop(i).marked));
                int wrong=paths.Routes.Count(p=>p.ModernSidewalk!=(era>=4) || p.HasPassingRoom!=(era>=4));
                if(era<4 && (tracks!=0 || layer.Railway!=null || layer.CoachesDrawn!=0))wrong++;
                if(layer.Railway!=null && layer.Railway.Modern!=(era>=5))wrong++;
                if(era<5 && (motors!=0 || lights!=0 || marks!=0 || fast!=0 || layer.ValidationLocalService ||
                    layer.ValidationStripes!=0))wrong++;
                if(era==5 && (motors==0 || lights==0 || layer.ValidationStripes==0))wrong++;
                if(ReferenceEquals(paths,last) || paths.Routes.Count==0 || paths.Routes.Count>22)wrong++;
                last=paths;
                surveys++;
                int links=0,trucks=0;
                foreach(var link in demo.Roads.Links)
                {
                    if(link.A.Key!=site.Key && link.B.Key!=site.Key || link.AccessA==null || link.AccessB==null)continue;
                    if(link.AccessA.Era!=era || link.AccessB.Era!=era)continue;
                    links++;
                    bool modern=demo.Roads.LinkUsesModernVehicles(link);
                    if(modern)trucks++;
                    if(modern!=(era>=5))wrong++;
                }
                Report($"ERA E{era} pass={surveys} walks={paths.Routes.Count} searches={paths.Searches} "+
                    $"rail={tracks}/{layer.ServingRail} fast={fast} local={motors} lights={lights} "+
                    $"stripes={layer.ValidationStripes} marked={marks} truckLinks={trucks}/{links} mismatch={wrong}");

                int samples=0,moving=0,roof=0,wet=0,wall=0,off=0,leaps=0,creep=0;
                float largest=0,minBank=float.MaxValue;
                int terrainWater=0,channel=0;
                var previous=new TownCrowdResident[TownCrowdPopulation.Capacity];
                var feet=new Vector3[previous.Length];
                int details=0;
                for(int frame=0;frame<=96;frame++)
                {
                    bool paused=frame==96;
                    layer.Tick(nav,demo.CityMaps,site,angle,0,layer.Town,paused?0:.125f);
                    for(int i=0;i<layer.ResidentCount;i++)
                    {
                        var r=layer.Residents[i];
                        if(!layer.ValidationOnFoot(i)){previous[i]=null;continue;}
                        samples++;
                        if(r.Motion==TownStreetMotion.Walk)moving++;
                        var b=new CityPoint(r.Feet.x,r.Feet.z);
                        var a=previous[i]==r ? new CityPoint(feet[i].x,feet[i].z) : b;
                        float step=previous[i]==r ? Vector3.Distance(feet[i],r.Feet) : 0;
                        largest=Mathf.Max(largest,step);
                        int before=roof+wet+wall+off+leaps+creep;
                        if(step>.55f)leaps++;
                        if(paused && step>.0001f)creep++;
                        if(parcels.Blocked(a,b,.24))roof++;
                        if(layer.ValidationClosed(a,b))wall++;
                        if(era<4 && !OnSharedStreet(graph,b))off++;
                        if(layer.Plan.Layout.BridgeHeight(b)<=0 &&
                            layer.Town.SurveyTerrain(r.Position,true) is UrbanTerrainKind.SeaWater or UrbanTerrainKind.River)
                        {
                            wet++;
                            if(layer.Plan.City.Site.Terrain.IsWater(b.X,b.Y))terrainWater++;
                            var world=app.World;
                            var loc=site.Offset(r.Position);
                            float x=(float)(PlanetCoordinateSystem.MapU(loc)*world.Width);
                            float y=(float)(PlanetCoordinateSystem.MapV(loc)*world.Height);
                            float gap=world.Facts?.RiverCurves?.SampleMapAtDay(x,y,world.Day).Distance??999;
                            minBank=Mathf.Min(gap,minBank);
                            if(gap<=0)channel++;
                        }
                        if(before!=roof+wet+wall+off+leaps+creep && details++<4)
                            Report($"SAMPLE E{era} frame={frame} step={step:F3} {layer.ValidationWalker(i)} "+
                                $"roof={roof} wall={wall} wet={wet} off={off} leap={leaps} creep={creep}");
                        previous[i]=r;
                        feet[i]=r.Feet;
                    }
                }
                Report($"FOOT E{era} samples={samples} walking={moving} roof={roof} wall={wall} wet={wet} "+
                    $"offRoad={off} leaps={leaps} creep={creep} step={largest:F3}m tiles={terrainWater} dailyWet={channel} "+
                    $"bank={(wet==0?0:minBank):F4}");
                if(wrong+roof+wall+wet+off+leaps+creep!=0 || samples<300 || moving==0)issues++;
                Shot($"traffic-{surveys}-e{era}");
            }
            Check(surveys==7 && issues==0,"wrong-era traffic, invalid street footfalls or interrupted walk");
        }
    }
}
#endif
