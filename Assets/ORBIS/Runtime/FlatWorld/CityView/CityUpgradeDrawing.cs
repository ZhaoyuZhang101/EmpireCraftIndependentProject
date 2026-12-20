using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A publication owns two immutable surveys. Each one is replayed at most
    // once while the camera stays on the project. Only these small inputs are
    // sampled on the main thread, never the mutable ledger on the worker.
    internal sealed class CityUpgradeDrawing
    {
        readonly UrbanSurvey from,to;
        readonly long works;
        readonly int outlets;
        readonly Lazy<CityViewResult> before,after;
        readonly CountryMarket market;
        readonly CityFacilitySnapshot snapshot;
        internal readonly CitySite Prior,Next;

        internal bool Matches(CityUpgradeSchedule order,CityFacilitySnapshot facilities,int stamp) =>
            from.SamePlan(order.Built) && to.SamePlan(order.Target) &&
            works==(facilities?.Signature??0) && outlets==stamp;

        internal static UrbanSurvey PublicStreets(CityUpgradeSchedule order) =>
            order.Phase<CityLayout.OpenUpgradeRoads?order.Built:order.Target;

        internal static List<(int era,int population)> Plan(int[] history,UrbanSurvey frame)
        {
            if(frame.Rural)return new List<(int,int)>{(frame.Era,frame.Population)};
            var steps=(int[])history.Clone();
            for(int e=1;e<=5;e++)steps[e]=Math.Min(steps[e],frame.Step);
            steps[6]=frame.Step;
            return CityViewBuilder.Plan(steps,frame.Era,frame.Era);
        }

        internal static CityUpgradeDrawing Capture(TownSite site,TownSettlement town,IReadOnlyList<TownSite> all,
            CityViewTerrain terrain,int[] history,CitySizes sizes,CityFacilitySnapshot facilities,int stamp,bool assess)
        {
            var bill=town.UpgradeSchedule;
            var old=bill.Built;
            var target=bill.Target;
            var prior=CityViewBuilder.MakeSite(site,town,all,terrain,old.Era,old);
            var next=CityViewBuilder.MakeSite(site,town,all,terrain,target.Era,target);
            if(!old.Vacant && old.Era>=4 && !RegionalPassengerService.BindCorridors(prior,site) ||
                target.Era>=4 && !RegionalPassengerService.BindCorridors(next,site))return null;
            if(old.Vacant)prior.Trunks.Clear();
            return new CityUpgradeDrawing(prior,next,old,target,site.Name,history,sizes,facilities,stamp,assess);
        }

        CityUpgradeDrawing(CitySite prior,CitySite next,UrbanSurvey old,UrbanSurvey target,string name,int[] history,
            CitySizes sizes,CityFacilitySnapshot facilities,int stamp,bool assess)
        {
            Prior=prior;Next=next;
            snapshot=facilities;
            from=old;to=target;
            works=facilities?.Signature??0;outlets=stamp;
            market=facilities?.Market??default;
            var zoning=assess?facilities?.Districts??CityDistrictPlan.Empty:
                facilities?.Districts?.HasOrders==true?facilities.Districts:null;
            var start=Plan(history,old);
            var finish=Plan(history,target);
            before=new Lazy<CityViewResult>(()=>old.Vacant?
                new CityViewResult{Era=old.Era,Name=name,City=new CityGrowth(prior){Era=old.Era},Layout=new CityLayout()}:
                CityViewBuilder.Grow(prior,name,start,sizes,facilities?.Plots,planning:zoning,market:facilities?.Market??default));
            after=new Lazy<CityViewResult>(()=>CityViewBuilder.Grow(next,name,finish,sizes,facilities?.Plots,
                planning:zoning,market:facilities?.Market??default));
        }

        internal CityViewResult Paint(int phase)=>CityFacilitySnapshot.Publish(PaintStage(phase),snapshot);

        CityViewResult PaintStage(int phase)
        {
            var first=before.Value;
            if(first.Error!=null || phase==0)return first;
            var last=after.Value;
            if(last.Error!=null || phase>=CityUpgradeSchedule.Steps)return last;
            var current=CityLayout.StageUpgrade(first.City,first.Layout,last.City,last.Layout,phase,CityUpgradeSchedule.Steps,from,to);
            var use=current.city==first.City?first:last;
            // A work sheet can contain parcels from both surveys. Parcel
            // indices, zoning and map picking must address this exact sheet.
            // Both originals already received their redevelopment orders.
            var audit=use.Assessment==null?null:ZoningAndLandValueEngine.Survey(
                current.city,current.layout,use.Assessment.Districts,false,market);
            return new CityViewResult{City=current.city,Layout=current.layout,Assessment=audit,
                Era=use.Era,Population=use.Population,Name=use.Name};
        }
    }
}
