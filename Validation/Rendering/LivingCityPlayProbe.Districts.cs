#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // A separate ledger borrowing only the city's real location and
        // culture. No warehouse, crops, trade or world clock are advanced.
        internal TownSettlement DistrictFixture()
        {
            var other=new TownSettlement(Name,Origin,true,false,Site.Key);
            other.Site=Site;
            other.supplyUpgrade=(wood,stone)=>true; // time integration only, no real warehouse
            return other;
        }
        internal double DoDistrictShift(double from,double through,int rate,double booked=0)
        {
            double daylight=-1;
            return DistrictShift(from,through,rate,ref daylight,booked);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckDistricts()
        {
            app.SetFieldSaveTestPause(true);
            var atlas=new TownSiteCatalog(demo.Empire);atlas.Refresh();
            var town=atlas.Sites.Where(a=>!a.Village && a.City?.Alive==true && a.Population>=6000)
                .Select(a=>demo.DevelopmentAt(a.Key)).First(t=>t!=null && t.CanPlanDistricts);
            site=town.Site;
            var a=town.DistrictFixture();var b=town.DistrictFixture();
            var before=a.CaptureWork();
            var p=new CityPoint(18,-40);
            bool early=CityViewBuilder.EraOf(site)<4;
            if(early)Check(!a.AssignDistrict(p,220,DistrictPolicy.Finance),"ancient financial tower");
            Check(a.AssignDistrict(p,220,DistrictPolicy.Historic),"could not register historic policy");
            var initial=a.CaptureWork();
            Check(!a.AssignDistrict(p,220,DistrictPolicy.Historic) && initial.SequenceEqual(a.CaptureWork()),
                "repeated brush reset a work order");
            b.RestoreWork(initial);
            Check(initial.SequenceEqual(b.CaptureWork()) && before.Length+38==initial.Length,"DZT1 roundtrip");
            double noon=.5-site.Location.Longitude/(Math.PI*2);
            Check(a.DoDistrictShift(noon-.05,noon+.05,0)==0 && a.DoDistrictShift(noon-.05,noon+.05,1,1e6)==0,
                "paused or reserved workers advanced renewal");
            Check(a.DoDistrictShift(noon+.49,noon+.51,1)==0 &&
                initial.SequenceEqual(a.CaptureWork()),"municipal night works");
            double start=noon-.05;
            double end=start+11.15;
            a.DoDistrictShift(start,end,1);
            for(int i=0;i<313;i++)
                b.DoDistrictShift(start+(end-start)*i/313,start+(end-start)*(i+1)/313,8);
            Report($"POLICY astronomical time single={a.Districts[0].Work:F8} batched={b.Districts[0].Work:F8} stage={a.PublishedDistricts[0].Work:F6}");
            Check(a.Districts[0].Work>0 && Math.Abs(a.Districts[0].Work-b.Districts[0].Work)<1e-7 &&
                a.PublishedDistricts.Signature==b.PublishedDistricts.Signature,"calendar or zoom dependent work");
            byte[] snapshot=a.CaptureWork();
            b.RestoreWork(snapshot);
            Check(snapshot.SequenceEqual(b.CaptureWork()),"fraction lost on reload");
            foreach(var broken in new[]{initial.Take(initial.Length-2).ToArray(),initial.Concat(initial.Skip(before.Length)).ToArray(),initial.Concat(new byte[]{11,32,4}).ToArray()})
            {
                b.RestoreWork(broken);
                Check(snapshot.SequenceEqual(b.CaptureWork()),"incomplete or duplicate policy partially loaded");
            }
            b.RestoreWork(before);
            Check(b.Districts.Count==0 && before.SequenceEqual(b.CaptureWork()),"pre-policy archive changed");
            var culture=EC.TechnologySystem.GetCultureOf(site.City);
            // Era advancement also requires the configured share of earlier discoveries.
            // Use the game's research path, including the prerequisites of every era.
            EC.TechnologySystem.ForceResearchAll(culture);
            int era=CityViewBuilder.EraOf(site);
            Check(era==5,$"modern city did not enter final technology era (culture {culture}, tier {EC.TechnologySystem.GetEraTier(culture)})");
            var c=town.DistrictFixture();
            Check(c.AssignDistrict(p,430,DistrictPolicy.Finance),"finance rejected");
            c.DoDistrictShift(0,42,3);
            Check(c.Districts.Renewal && c.Districts.AutomaticWork==0,"double booked workforce");
            var order=c.CaptureWork();b.RestoreWork(order);
            Check(order.SequenceEqual(b.CaptureWork()) && b.Districts.Renewal,"DZT2 roundtrip");
            c.DoDistrictShift(42,400,1);b.DoDistrictShift(42,400,6);
            Check(c.Districts.Signature==b.Districts.Signature && !c.Districts.Pending && c.Districts.AutomaticWork==160,
                "outstanding urban permits at fixed population");
            var siteCopy=CityViewBuilder.MakeSite(site,town,atlas.Sites);
            var plan=CityViewBuilder.Plan(CityViewBuilder.History(site,era),era,era);
            var live=CityFacilitySnapshot.Capture(site,c,false);
            var paused=CityFacilitySnapshot.Capture(site,a,false);
            Check(paused.Signature!=live.Signature,"paper retained an obsolete zone");
            var sizes=CityViewStage.MeasureModels(site.ArchitectureFamily??site.Family);
            var layout=await Task.Run(()=>CityViewBuilder.Grow(siteCopy,site.Name,plan,sizes,live.Plots,planning:live.Districts));
            if(layout.Error!=null)throw layout.Error;
            Check(layout.Assessment?.Districts==live.Districts && layout.Assessment.Parcels.Any(x=>x.District.Policy==DistrictPolicy.Finance),
                "district missing from built plan");
            Report($"DISTRICTS {site.Name} era={era} population={site.Population:N0} lots={layout.Layout.Lots.Count} approved={layout.Assessment.Approved} completed={layout.Assessment.Enhanced} bytes={before.Length}/{initial.Length}/{order.Length} live signature={live.Signature}");
        }
    }
}
#endif
