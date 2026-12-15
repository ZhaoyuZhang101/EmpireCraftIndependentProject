using System;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal CityProvisions Provision {get;private set;}
        long MealMinute(double day) =>
            (long)Math.Floor((day+(Site?.Location.Longitude??0)/(2*Math.PI))*1440+1e-7);
        internal int ProvisionDay=>Site==null || double.IsNaN(DevelopmentDay) ? int.MinValue :
            (int)Math.Floor(MealMinute(DevelopmentDay)/1440d);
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
            int population=Site?.Population??0;
            if(Village || population<100 || UnderSiegeBlockade || Recovery?.HasLoss==true)return 0;
            return CountWorkers(population,Math.Min(4,1+population/1200),false);
        }

        // A stoppage shifts service off the quarter-hour. Report a changed
        // receipt immediately so present and newly registered diners agree.
        internal bool ProvisionMeals(double from,double day)
        {
            if(Village || Site?.City?.World?.Map!=WorkWorld || WorkWorld==null || day<=from)return false;
            long start=MealMinute(from),finish=MealMinute(day);
            if(start>=finish)return false;
            bool opening=Math.Floor((finish-CityProvisions.Opening)/1440d)>Math.Floor((start-CityProvisions.Opening)/1440d);
            if(!opening && (Provision==null || Provision.Complete))return false;
            FlatHarvestResources.TryGetExisting(WorkWorld,out var stores);
            int hands=KitchenHands();
            bool occupied=roster.Length!=0 || streetRegister!=null;
            int prior=occupied ? (Provision?.ServedToday??0) : 0;
            Provision=CityProvisions.Settle(Provision,stores,CityId,RealmId,start,finish,hands);
            return occupied && (Provision?.ServedToday??0)!=prior;
        }

        // A serving has exactly one rolling local recipient. The population
        // sample may be created much later, without generating another meal.
        (int population,int first,int served) CurrentServings()
        {
            if(Provision==null || Site==null)return default;
            int today=ProvisionDay;
            if(today!=Provision.ServiceDay)return default;
            int served=Provision.ServedToday,population=Site.Population;
            if(served==0 || population<=0)return default;
            int first=(int)(((long)today*31+Site.Key)%population);
            return (population,first<0?first+population:first,served);
        }

        int HouseholdMeal(int id,int nutrition,double hour) =>
            HouseholdMeal(id,nutrition,hour,CurrentServings());

        static int HouseholdMeal(int id,int nutrition,double hour,(int population,int first,int served) queue)
        {
            int normal=AfterMeals(id,nutrition,hour);
            if((uint)id>=(uint)queue.population)return normal;
            int place=id-queue.first;
            if(place<0)place+=queue.population;
            return place<queue.served?Math.Min(100,normal+6):normal;
        }
    }
}
