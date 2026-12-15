using System;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal CityProvisions Provision {get;private set;}
        internal int ProvisionDay=>Site==null || double.IsNaN(DevelopmentDay) ? int.MinValue :
            (int)Math.Floor(DevelopmentDay+Site.Location.Longitude/(2*Math.PI));
        // Through keeps advancing after an order finishes, even when the next
        // morning has no surplus. Leave yesterday's audit record in the save
        // without claiming the counters still work on the same ingredients.
        internal CityProvisions DailyProvisions
        {
            get
            {
                var order=Provision;
                if(order==null || order.ServiceDay!=ProvisionDay)return null;
                if(order.Complete && order.ServiceDay!=order.IssueDay && order.ServedToday==0)return null;
                return order;
            }
        }
        internal bool ProvisionPaused=>KitchenCrew()==0;

        int KitchenHands()
        {
            bool store=false,market=false,workshop=false;
            for(int i=0;i<Completed;i++)
                switch(Lots[i].Kind)
                {
                    case TownBuildingKind.Granary:store=true;break;
                    case TownBuildingKind.Market:market=true;break;
                    case TownBuildingKind.Workshop:workshop=true;break;
                }
            return store && market && workshop ? KitchenCrew():0;
        }

        int KitchenCrew()
        {
            if(Site==null || Site.Population<100 || UnderSiegeBlockade || Recovery?.HasLoss==true)return 0;
            // Use the same working-age civilian pool off and on camera. A
            // registered guard or a child cannot take a kitchen placement.
            int limit=Math.Min(4,1+Site.Population/1200);
            int staff=0;
            for(int i=0;i<CrewSize(false,Site.Population) && staff<limit;i++)
            {
                if(i>=roster.Length)
                {
                    if(districtHealth>0 && InitialGuardRole(i)==TownGuardRole.Civilian)staff++;
                    continue;
                }
                var p=roster[i];
                if(p.Health>0 && p.GuardRole==TownGuardRole.Civilian && p.Age>=18 && p.Age<=64)staff++;
            }
            return staff;
        }

        internal void ProvisionMeals(double from,double day)
        {
            if(Village || Site?.City?.World?.Map!=WorkWorld || WorkWorld==null || day<=from)return;
            double offset=Site.Location.Longitude/(2*Math.PI);
            long Minute(double d)=>(long)Math.Floor((d+offset)*1440+1e-7);
            long start=Minute(from),finish=Minute(day);
            if(start>=finish)return;
            bool opening=Math.Floor((finish-CityProvisions.Opening)/1440d)>Math.Floor((start-CityProvisions.Opening)/1440d);
            if(!opening && (Provision==null || Provision.Complete))return;
            FlatHarvestResources.TryGetExisting(WorkWorld,out var stores);
            int hands=KitchenHands();
            Provision=CityProvisions.Settle(Provision,stores,CityId,RealmId,start,finish,hands);
        }

        // A serving has exactly one rolling local recipient. The population
        // sample may be created much later, without generating another meal.
        int HouseholdMeal(int id,int nutrition,double hour)
        {
            int normal=AfterMeals(id,nutrition,hour);
            if(Provision==null || Site==null || Site.Population<=0 || double.IsNaN(DevelopmentDay))return normal;
            int today=ProvisionDay;
            if(today!=Provision.ServiceDay || id>=Site.Population)return normal;
            long first=((long)today*31+Site.Key)%Site.Population;
            long queue=((long)id-first+Site.Population)%Site.Population;
            return queue<Provision.ServedToday?Math.Min(100,normal+6):normal;
        }
    }
}
