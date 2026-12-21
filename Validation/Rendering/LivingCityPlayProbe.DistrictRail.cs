// Two independent projections of the same immutable campaign. The old
// island's turnout distances and portal count remain literal regressions.
// Reprojecting it as natural districts grows much larger city footprints.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;

namespace EmpireCraft.UI
{
    internal sealed partial class CityPanoramaWindow
    {
        internal Orbis.Flat.TownRoadNetwork.ChartTraffic PrintedRailSurvey=>printedTraffic;
    }
}

namespace Orbis.Flat
{
    internal sealed partial class TownSiteCatalog
    {
        internal static bool HistoricalRailScale;
        static partial void HistoricalSurvey(ref bool projected)
        {
            if(HistoricalRailScale)projected=false;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        // Compare the finished train paths, including the real turnouts
        // after spherical rounding. A 0.009-tile tolerance used to represent
        // half a metre. At district scale it would hide two parallel rails.
        internal int JointRailMetres(int first,int second,int terminus,out double worst,ChartTraffic edition=null)
        {
            var town=railSites[terminus];
            TownMapRoad PathTo(int peer)=>edition==null?ActiveIslandRail(peer,terminus):
                edition.Lines.TryGetValue((Math.Min(peer,terminus),Math.Max(peer,terminus)),out var road)?road:null;
            var a=PathTo(first);
            var b=PathTo(second);
            if(a==null || b==null)throw new InvalidOperationException("missing junction "+terminus);
            CityPoint Point(TownMapRoad route,int peer,double metres)
            {
                float t=(float)Math.Min(1,metres*town.Scale/route.TotalLength);
                return RailLocal(town,route.At(peer<terminus?1-t:t));
            }
            int common=0;
            worst=0;
            while((common+1)*town.Scale<Math.Min(a.TotalLength,b.TotalLength))
            {
                double distance=(Point(a,first,common+1)-Point(b,second,common+1)).Length;
                if(distance>.5)break;
                worst=Math.Max(distance,worst);
                common++;
            }
            // Check the complete branches, not only the next 1.5 tiles.
            // The first samples sit one metre beyond the actual switch.
            CityPoint[] Branch(TownMapRoad route,int peer)
            {
                double length=route.TotalLength/town.Scale;
                int steps=(int)Math.Ceiling((length-common-1)/5);
                if(steps<1)throw new InvalidOperationException("unsplit branch "+terminus);
                var points=new CityPoint[steps+1];
                for(int i=0;i<=steps;i++)points[i]=Point(route,peer,common+1+5*i);
                return points;
            }
            var x=Branch(a,first);
            var y=Branch(b,second);
            for(int i=1;i<x.Length;i++)
            for(int j=1;j<y.Length;j++)
            {
                if(Math.Abs(x[i].X-y[j].X)>11 || Math.Abs(x[i].Y-y[j].Y)>11)continue;
                if(CityGeometry.Intersect(x[i-1],x[i],y[j-1],y[j],out _,out _))
                    throw new InvalidOperationException($"passenger routes {first} and {second} recross beyond #{terminus} at {x[i]}");
            }
            return common;
        }

        internal void CheckDistrictPortals()
        {
            if(RailPortals<2 || RailPortals>=PortalBudget)
                throw new InvalidOperationException("district railway portal count "+RailPortals);
            for(int i=0;i<RailPortals;i++)
            for(int j=0;j<i;j++)
            {
                var a=railPortalLocations[i];var b=railPortalLocations[j];
                if(Separation(a.point,b.point)>angle*DistrictFootprint.TilesPerMetre(map)*10)continue;
                double dot=Orbis.Planet.PlanetVector.Dot(a.axis,b.axis);
                if(dot>0 && dot*dot>.91*Orbis.Planet.PlanetVector.Dot(a.axis,a.axis)*Orbis.Planet.PlanetVector.Dot(b.axis,b.axis))
                    throw new InvalidOperationException("district railway printed a shared portal twice");
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckArchivedRailDelta()
        {
            CityMapLayer.LoadStationSurveys();
            TownSiteCatalog.HistoricalRailScale=true;
            try
            {
                Report("ARCHIVE trainDelta27 / 03f6228a pre-rail streets and surveyed station plots");
                await CheckRailDelta();
            }
            finally
            {
                TownSiteCatalog.HistoricalRailScale=false;
                CityMapLayer.ReleaseStationSurveys();
            }
        }

        static void VerifyDistrictTrunks(TownRoadNetwork roads,bool live,TownRoadNetwork.ChartTraffic edition=null)
        {
            foreach(var (town,first,second,minimum) in new[]{(53,5,28,5d),(28,5,53,1.50),(5,28,53,1.40)})
            {
                int metres=roads.JointRailMetres(first,second,town,out var drift,edition);
                var stop=demo.CityMaps.Access(town).Railway;
                Report($"DISTRICT JOINT #{town} shared={metres}m deviation={drift:F4}m termini={stop.PositiveTerminus}/{stop.NegativeTerminus} full branches clear");
                if(!live)
                    Check(metres>=minimum/SettlementGround.MetreInTiles,"joint approach shortened at "+town);
                else if(stop.PositiveTerminus!=stop.NegativeTerminus)
                    Check(metres>=Math.Min(CityRailTerminal.StraightLead-2,Math.Max(stop.PositiveReach,stop.NegativeReach)-2),
                        "branch left the live terminal platform at "+town);
            }
            if(edition!=null)return; // The atlas snapshot has no globe portal meshes.
            roads.CheckDistrictPortals();
            Report($"DISTRICT PORTALS distinct={roads.RailPortals}, guides={roads.ActiveTunnelInk().Count()}");
        }
    }
}
#endif
