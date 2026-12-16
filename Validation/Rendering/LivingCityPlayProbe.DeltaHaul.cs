// Disposable Play probe. Use -cityMode DeltaHaul with ORBIS_DELTA_SLOT.
// The saved island is restored, never written. Only the live copy is exercised.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckDeltaHaul()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT"),false);
            site=demo.FindSiteForCity(53);
            Check(site?.City?.Alive==true,"missing island capital");
            int[] seats={5,28,53};
            TechnologySystem.ForceResearchAll(TechnologySystem.GetCultureOf(site.City));
            CityMapLayer.PreviewEra=5;
            try
            {
                await CentreOn(site.Location,84);
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"island timetable",120);
                await Wait(()=>seats.All(k=>demo.CityMaps?.Access(k)?.Railway!=null),"island platforms",140);
                var towns=new TownSiteCatalog(demo.Empire);
                towns.Refresh();
                var villages=towns.Sites.Where(t=>t.Village && t.Scale>0 && t.City==site.City)
                    .OrderByDescending(t=>t.Key).ToArray();
                Check(villages.Select(v=>v.Key).SequenceEqual(new[]{-15,-16,-17}),"island villages changed");
                TownRoadNetwork.Link Market(TownSite farm)=>demo.Roads.Links.FirstOrDefault(l=>
                    l.A.Key==site.Key && l.B.Key==farm.Key || l.B.Key==site.Key && l.A.Key==farm.Key);
                await Wait(()=>villages.All(v=>Market(v)!=null),"settlements and markets",70);
                await Frames(40);
                app.SetFieldSaveTestPause(false);
                await Wait(()=>villages.All(v=>Market(v) is { Open:true, Building:false }),"village road crews",110);
                app.SetFieldSaveTestPause(true);
                // This campaign starts moving families the instant the lanes
                // open. Let their real one-way journeys finish before freezing
                // the road for the controlled warehouse and recovery orders.
                var world=demo.Empire;
                foreach(var trip in world.OverlandDispatches.Where(d=>!d.IsFinished &&
                    d.Kind==OverlandDispatchKind.SuburbanMigration && d.FromCityId==site.Key &&
                    villages.Any(v=>v.Key==d.ToSiteKey)).ToArray())
                {
                    int people=OverlandEconomyDirector.GetSuburbanMigrantsOf(world,-trip.ToSiteKey);
                    double origin=site.City.Population;
                    OverlandEconomyDirector.TickDispatch(world,trip,trip.TravelDurationSeconds+1,1);
                    int residents=OverlandEconomyDirector.GetSuburbanMigrantsOf(world,-trip.ToSiteKey)-people;
                    Report($"DELTA FAMILIES id={trip.Id} lane={site.Key}/{trip.ToSiteKey} settled={residents}/{trip.MigrantsCount}");
                    Check(trip.IsFinished && trip.DestinationSettled && site.City.Population==origin &&
                        residents==trip.MigrantsCount,"the pre-existing migrant party must arrive once before requesting relief");
                }
                double noon=.5-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                await Frames(144);
                Report(TownSettlement.ValidateMealCrew());
                Report(TownSettlement.ValidateFieldCrew());
                Shot("island-haul-markets");
                var freight=new FreightService();
                var links=villages.Select(Market).ToArray();
                int served=0,stamped=0,joined=0;
                foreach(var farm in villages)
                {
                    var link=Market(farm);
                    int steps=freight.RouteLength(demo.Empire,farm.Rural,farm.City);
                    bool legal=link.Road.StreetJoin?.Passable==true && link.Road.HasContinuousGround() &&
                        link.RejectedA==null && link.RejectedB==null;
                    if(legal)joined++;
                    if(steps>0)stamped++;
                    if(link.BayA.HasValue && link.BayB.HasValue)served++;
                    Report($"DELTA SUPPLY {site.Key}/{farm.Key} {farm.Name} census={farm.Population} "+
                        $"trade={LivelihoodSystem.Of(farm.Rural)} steps={steps} printed={link.Road.IsPrinted} "+
                        $"passable={legal} length={link.Road.TotalLength/site.Scale:F2}m half={link.Road.StreetJoin?.HalfA:F2} "+
                        $"bays={link.AccessA?.Bays.Count}/{link.AccessB?.Bays.Count} depot={link.BayA?.Kind}/{link.BayB?.Kind} "+
                        $"A*={link.DriveA?.Length}/{link.DriveB?.Length} dispatches={link.Dispatches.Count}");
                }
                Report($"DELTA SHOPS served={served} stamped={stamped} joined={joined} expected={villages.Length}");
                var route=links.Where(l=>l.Open && !l.Building && l.Road.StreetJoin?.Passable==true &&
                    l.Road.HasContinuousGround() && l.BayA.HasValue && l.BayB.HasValue &&
                    freight.RouteLength(demo.Empire,(l.A.Village?l.A:l.B).Rural,site.City)>0)
                    .OrderByDescending(l=>l.Road.TotalLength).FirstOrDefault();
                Check(route!=null,"no island route reached two surveyed loading docks");
                await CheckCarrierZoom(route,Mathf.PI*2/app.World.Width);
                Check(served==villages.Length && stamped==villages.Length && joined==villages.Length,
                    "unserved island warehouse");
            }
            finally { CityMapLayer.PreviewEra=-1; }
        }
    }
}
#endif
