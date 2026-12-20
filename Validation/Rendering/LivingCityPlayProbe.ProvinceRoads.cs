#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC = EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // A county now occupies several natural provinces. Its settlements can
        // be kilometres apart, with only one close-up loaded at any given time.
        // Pick the study area before generating any roads or viewing any results.
        static TownSite[] MarketCensus()
        {
            var sites=demo.ChartSites.Where(s=>s.Scale>0 && s.City!=null && s.Rural?.fort!=true).ToArray();
            var districts=sites.Where(s=>!s.Village && !EC.CityStyleSystem.Roadless(s.City))
                .Select(c=>new {Hub=c, Villages=sites.Where(s=>s.Village && s.Rural!=null && s.City==c.City)
                    .OrderBy(t=>c.LocalMetres(t.Location).sqrMagnitude).ThenBy(t=>t.Key).ToArray()})
                .OrderByDescending(s=>s.Villages.Length).ThenBy(s=>s.Hub.Key).ToArray();
            var study=districts.First();
            var survey=new[]{study.Hub}.Concat(study.Villages).ToArray();
            Check(survey.Length>=4 && survey.Length<=EC.ProvinceSettlementSystem.DependencyLimit+1,
                "missing market district or more than five rural seats");
            var units=app.World.NaturalProvinces;
            Check(survey.Select(s=>units.ProvinceAt(s.Tile)).Distinct().Count()==survey.Length,
                "market district reuses a province");
            Report("CURRENT MARKET "+string.Join(", ",survey.Select(s=>
                $"{s.Key} {s.Name} p{units.ProvinceAt(s.Tile)} d={study.Hub.LocalMetres(s.Location).magnitude:F1}m")));
            return survey;
        }

        static async Task<CityViewResult> PublishedMarketPlan(TownSite town,int era)
        {
            int expected=Math.Max(era,CityViewBuilder.EraOf(town));
            float scale=Mathf.PI*2/app.World.Width/town.Scale;
            await CentreOn(town.Location,scale*(town.Village?1.64f:.93f));
            await Wait(()=>demo.CityMaps?.StreetPlan(town.Key)?.Era==expected &&
                demo.CityMaps.Access(town.Key)?.Era==expected,"survey "+town.Key+" period "+expected,90);
            var plan=demo.CityMaps.StreetPlan(town.Key);
            Check(plan.City.Graph.Edges.Any(e=>e.Alive),"published district has no streets");
            return plan;
        }

        static TownRoadNetwork.Link MarketLink(TownSite a,TownSite b)=>
            demo.Roads.Links.FirstOrDefault(l=>l.A.Key==a.Key && l.B.Key==b.Key || l.A.Key==b.Key && l.B.Key==a.Key);

        static async Task<TownRoadNetwork.Link[]> PublishMarket(TownSite[] places,int era,
            Dictionary<int,CityViewResult> plans)
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=era;
            var hub=places[0];
            double delta=.5-hub.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=delta-Math.Floor(delta);
            foreach(var town in places)
                plans[town.Key]=await PublishedMarketPlan(town,era);
            await CentreOn(hub.Location,61);
            await Frames(90);
            var links=new List<TownRoadNetwork.Link>();
            foreach(var village in places.Skip(1))
            {
                var link=MarketLink(hub,village);
                Check(link?.Construction!=null,$"No road surveyed for {hub.Key}/{village.Key}.");
                Report($"FRONT {hub.Key}/{village.Key} era={era} steps={link.Construction.Tiles.Length} "+
                    $"accepted={link.AccessA?.Era}/{link.AccessB?.Era} reject={link.RejectedA!=null}/{link.RejectedB!=null}");
                Check(link.AccessA?.Era==plans[link.A.Key].Era && link.AccessB?.Era==plans[link.B.Key].Era &&
                    link.RejectedA==null && link.RejectedB==null,"road lost a published endpoint");
                // Use the production crew and stamp every traversed tile. Advancing
                // its paid work alone keeps unrelated trade from reserving this link.
                for(int tick=0;tick<2400 && link.Building;tick++)
                    link.Construction.Tick(app.World,.25f,stampWorldRoad:true);
                Check(link.Open && !link.Building && link.WorkFraction==1,"market crew could not finish its walk");
                links.Add(link);
            }
            await Frames(90);
            return links.ToArray();
        }
    }
}
#endif
