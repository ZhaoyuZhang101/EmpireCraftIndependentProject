#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal bool LinkedStreet(int a,int b, out string description)
        {
            description="missing";
            var key=Pair(a,b);
            if(!junctions.TryGetValue(key,out var j))return false;
            int passable=0;
            description="";
            foreach(var surface in j.Surfaces)
            {
                var m=surface.StreetJoin;
                if(m!=null && m.Passable && surface.HasContinuousGround())passable++;
                description+=m==null ? " loose" : $" {m.Kind}/{m.HalfA:F1}m/{m.PathA.Length}pts";
            }
            return passable>0 || j.Seam?.Passable==true || j.Paid?.HasContinuousGround()==true;
        }

        internal string SurveyOf(TownSite a,TownSite b)
        {
            var key=Pair(a.Key,b.Key);
            junctions.TryGetValue(key,out var joint);
            var access=StreetMaps.Access(a.Key);
            var right=StreetMaps.Access(b.Key);
            var r=joint?.Walk;
            var plan=EC.RoadNetwork.PlanOf(key);
            return $"sameRealm={a.City.Realm==b.City.Realm} neighbour={a.City.NeighbourCities.Contains(b.City)} " +
                $"tilePath={plan?.tiles?.Count} eligible={MarketNeighbours(a,b,access,right)} " +
                $"twin={access.TwinKeys.Contains(b.Key)}/{right.TwinKeys.Contains(a.Key)} " +
                $"joint={joint!=null} seam={joint?.Seam!=null} walk={r!=null} dry={r?.HasContinuousGround()} " +
                $"metres={r?.TotalLength/a.Scale:F1} funded={FindLink(a.Key,b.Key)!=null}";
        }
    }
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckRoadWeb()
        {
            bool legacy=Mode=="RoadWebLegacy";
            if(legacy)await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            var all=catalogue.Sites.Where(t=>t.Scale>0 && !t.Village).OrderBy(t=>t.Key).ToArray();
            var pairs=(from first in all from second in all
                    where first.Key<second.Key
                    let d=TownRoadNetwork.Separation(first.Location,second.Location)
                    let size=Math.Sqrt(CityGrowth.TargetArea(0,600)/Math.PI)
                    let gap=(d-(first.Scale+second.Scale)*size)/Math.Min(first.Scale,second.Scale)
                    orderby gap
                    select (first,second,gap)).ToArray();
            Check(pairs.Length>0,"No settlement pairs");
            Report($"CAMPAIGN old={legacy} towns={all.Length} gap={pairs[0].gap:F1} id={pairs[0].first.Key},{pairs[0].second.Key} underBelt={pairs.Count(p=>p.gap<195.44)}");
            var same=pairs.Where(p=>p.first.City?.Realm!=null && p.first.City.Realm==p.second.City?.Realm).ToArray();
            Check(same.Length>0,"no domestic links");
            CityMapLayer.PreviewEra=-1;
            foreach(var (a,b,free) in same.Take(3).Concat(same.Where(p=>p.gap>196).Take(4)).Distinct())
            {
                site=a;
                app.SetFieldSaveTestPause(true);
                double noon=.5-a.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float unit=Mathf.PI*2/app.World.Width/site.Scale;
                var middle=a.Offset(a.LocalMetres(b.Location)*.5f);
                await CentreOn(middle,unit*.94f);
                await Wait(()=>demo.CityMaps.Access(a.Key)!=null && demo.CityMaps.Access(b.Key)!=null,"regional plans",70);
                await Frames(68);
                string label=$"pair-{a.Key}-{b.Key}";
                var delta=catalogue.Sites.Where(t=>t.Scale>0 && a.LocalMetres(t.Location).magnitude<850).ToArray();
                Report($"REGION {label} width={a.LocalMetres(b.Location).magnitude:F2} gap={free:F1} neighbours={delta.Length} links={demo.Roads.Links.Count} plans={EC.RoadNetwork.Plans.Count} projects={EC.RoadBuildingSystem.All.Count} joins={demo.Roads.DistrictJoins}");
                Report($"SURVEY {a.Key}-{b.Key} {demo.Roads.SurveyOf(a,b)}");
                Shot(label);
                foreach(var t in delta.OrderBy(s=>s.Key))
                {
                    var access=demo.CityMaps.Access(t.Key);
                    if(access==null)continue;
                    Report($"  SITE {t.Key} {t.Name} {t.Realm} at={a.LocalMetres(t.Location):F1} era={access.Era} reach={access.Reach:F1} ends={access.Ends.Count} "+string.Join(" ",access.Ends.Where(e=>e.Kind==StreetClass.Trunk).Take(9).Select(e=>$"{a.LocalMetres(e.World(t)):F1}")));
                }
                foreach(var l in demo.Roads.Links.Where(l=>delta.Any(t=>t.Key==l.A.Key || t.Key==l.B.Key)))
                    Report($"  LINK {l.A.Key}-{l.B.Key} open={l.Open} works={l.Building} surveyed={l.AccessA!=null}/{l.AccessB!=null} rejected={l.RejectedA!=null || l.RejectedB!=null} length={l.Road.TotalLength/a.Scale:F1} from={a.LocalMetres(l.Road.At(0)):F1} to={a.LocalMetres(l.Road.At(1)):F1}");
                if(a==same[0].first && b==same[0].second)
                {
                    await CentreOn(middle,unit*1.65f);
                    await Frames(55);
                    Shot(label+"-detail");
                }
            }
        }
    }
}
#endif
