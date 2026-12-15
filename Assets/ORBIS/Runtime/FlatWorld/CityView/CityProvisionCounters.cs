using System;
using UnityEngine;
using UnityEngine.UIElements;
using Station=Orbis.Flat.CityProvisions.Station;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        CityBuilding provisionMill,provisionOven,provisionKitchen,provisionTeahouse;
        bool provisionSurvey;
        internal bool ServingOrder {get;private set;}
        internal bool TeaKitchen=>ServingOrder && OpenRoom!=null && interiorUse==CityInteriorUse.TeaHouse;

        static readonly CityInteriorRecipe mealRecipe=CityInteriorProgram.Describe(CityInteriorUse.Restaurant);
        CityInteriorRecipe CurrentRecipe=>TeaKitchen?mealRecipe:interiorRecipe;
        bool CounterAvailable(CityBuilding shop)=>shop!=null && !ruins.ContainsKey(shop) && !IsSiteWork(shop);
        internal bool IsTeaCounter(CityBuilding shop)=>shop!=null && shop==provisionTeahouse;

        // Select one counter per order, never one full invoice per kitchen.
        // Prefer a linked pair measured by the existing pedestrian catchment.
        // A detached settlement can receive the flour at a local counter.
        internal CityBuilding ProvisionShop(Station station)
        {
            if(!provisionSurvey)
            {
                if(supplyIndex.Count==0)IndexBusinesses();
                SurveyBakeries();
                int metres=int.MaxValue;
                foreach(var b in ovens)
                {
                    if(!flourRoutes.TryGetValue(b,out var route) || route.distance>=metres)continue;
                    provisionMill=mills[route.source];
                    provisionOven=b;
                    metres=route.distance;
                }
                if(provisionMill==null && mills.Count>0)provisionMill=mills.Find(CounterAvailable);
                if(provisionOven==null && ovens.Count>0)provisionOven=ovens.Find(CounterAvailable);
                provisionSurvey=true;
            }
            var shop=station==Station.Mill?provisionMill:station==Station.Oven?provisionOven:provisionKitchen;
            // Small market towns can cook a municipal meal on the tea
            // house's hearth. Only one counter may draw against the invoice.
            if(station==Station.Kitchen && !CounterAvailable(shop))shop=provisionTeahouse;
            return CounterAvailable(shop)?shop:null;
        }

        bool ReadProvision()
        {
            ServingOrder=false;
            var bill=Town?.DailyProvisions;
            if(bill==null || OpenRoom==null || roomLevel!=1 ||
                interiorUse is not (CityInteriorUse.Bakery or CityInteriorUse.Restaurant or
                    CityInteriorUse.TeaHouse or CityInteriorUse.Mill))return false;
            var station=interiorUse==CityInteriorUse.Bakery?Station.Oven:
                interiorUse==CityInteriorUse.Mill?Station.Mill:Station.Kitchen;
            if((station==Station.Kitchen?bill.Produce:bill.Grain)==0 || OpenRoom!=ProvisionShop(station))return false;
            var batch=bill.At(station);
            InteriorFlour=default;
            if(station==Station.Oven)
            {
                bool linked=flourRoutes.TryGetValue(OpenRoom,out var route);
                var source=linked?mills[route.source]:null;
                InteriorFlour=new CityFlourReceipt(bill.At(Station.Mill).Sent,batch.Input,
                    CityProvisions.TransitMinutes,linked?route.distance:0,source==null?0:RoomKey(source));
            }
            ServingOrder=true;
            var recipe=CurrentRecipe;
            bool open=!Town.ProvisionPaused && InteriorMinute>=recipe.Open && InteriorMinute<recipe.Close;
            interiorShift=new CityInteriorShift(batch.Input,batch.Used,batch.Made,batch.Sent,open,
                open && batch.Working,batch.Phase);
            supplySource=TeaKitchen?"城仓供餐 · 茶楼后厨":"城仓供餐";
            return true;
        }

        string OrderTask()
        {
            if(Town.ProvisionPaused)return "暂停供餐";
            if(InteriorFlour.InTransit>0)return "等候面粉";
            if(interiorShift.Awaiting>0)return "备妥待领";
            return interiorShift.Left>0?"整理下一批":"本批已交";
        }
    }

    internal sealed partial class TownDemoHud
    {
        Label provisionNotice;
        readonly Button[] provisionButtons=new Button[3];
        void BuildProvisions(VisualElement parent)
        {
            provisionNotice=Text(parent,"town-secondary");
            provisionNotice.name="townProvisionReceipt";
            provisionNotice.style.whiteSpace=WhiteSpace.Normal;
            provisionNotice.style.marginTop=6;
            provisionNotice.style.flexShrink=0;
            var row=new VisualElement();
            row.style.flexDirection=FlexDirection.Row;
            row.style.flexShrink=0;
            parent.Add(row);
            for(int i=0;i<3;i++)
            {
                var station=(Station)i;
                string label=i==0?"磨坊":i==1?"面点坊":"食肆";
                var button=Action(row,"查看"+label,()=>wbOwner.VisitProvision(station));
                button.name="townVisit"+station;
                button.style.height=30;
                button.style.flexGrow=1;
                provisionButtons[i]=button;
            }
        }
        void RefreshProvisions(TownSite site,TownSettlement town)
        {
            var bill=town.DailyProvisions;
            bool show=bill!=null;
            Visible(provisionNotice,show);
            var view=show && wbOwner.InStreets && wbOwner.Streets.Site?.Key==site.Key ? wbOwner.Streets:null;
            for(int i=0;i<3;i++)
            {
                var button=provisionButtons[i];
                var place=view!=null && (i==2?bill.Produce:bill.Grain)>0 ? view.ProvisionShop((Station)i):null;
                Visible(button,place!=null);
                if(i==2)button.text=place!=null && view.IsTeaCounter(place)?"查看茶楼后厨":"查看食肆";
                button.SetEnabled(wbOwner.MayVisitCity);
            }
            if(!show)return;
            var mill=bill.At(Station.Mill); var oven=bill.At(Station.Oven);
            var kitchen=bill.At(Station.Kitchen);
            int trays=oven.Made+kitchen.Made-bill.Served;
            string state=bill.Complete?"收工":town.ProvisionPaused?"停工留料":"供餐中";
            provisionNotice.text=$"市民餐食 · {state}　今日已领 {bill.ServedToday} 份　待领 {trays} 份"+
                (bill.Grain>0?$"\n谷物 {bill.Grain} → 面粉 {mill.Made} 袋（在途 {bill.InTransit}）→ 面点 {oven.Made} 份":"")+
                (bill.Produce>0?$"\n鲜鱼 {bill.Fish}　肉 {bill.Meat}　果蔬 {bill.Fruit} → 餐食 {kitchen.Made} 份":"");
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal void VisitProvision(Station station)
        {
            if(!MayVisitCity || !InStreets || CityWindowSite?.Key!=streetView.Site.Key)return;
            var bill=streetView.Town?.DailyProvisions;
            if(bill==null || (station==Station.Kitchen ? bill.Produce:bill.Grain)==0)return;
            VisitWorkshop(streetView.ProvisionShop(station));
        }

        internal void VisitJoinery()
        {
            if(!MayVisitCity || !InStreets)return;
            VisitWorkshop(streetView.RepairJoinery);
        }

        void VisitWorkshop(CityBuilding counter)
        {
            if(counter==null)return;
            var target=streetView.Site;
            var centre=new Vector2((float)counter.Centre.X,(float)counter.Centre.Y);
            float scale=Mathf.Clamp(685f/(Mathf.Max((float)counter.Width,(float)counter.Depth)+4),16,65);
            float metres=CityViewTerrain.TownMetresPerCityMetre;
            CancelPersonVisit();
            CloseCityWindow();
            ClosePerson();
            farmVisit=null;
            nav.EndPartyTracking();
            nav.BeginTownView(target.Offset(centre*metres),tileAngle/(target.Scale*metres)*scale,host.CalendarDay);
            if(streetView.OpenRoom!=counter)streetView.ToggleRoom(counter);
            streetView.SelectInteriorFloor(1);
            streetView.SetInteriorMode(2);
            refreshIn=0;
        }
    }
}
