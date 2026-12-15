using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Only the visible remains have hit volumes. In particular a lost
        // roof must not become a tall, invisible box over a courtyard.
        readonly List<(LotHit bounds,Scar scar,bool order)> debris=new();

        void RuinFootprint(CityBuilding lot,Scar scar,Vector3 at,Quaternion rotation,Vector3 scale)
        {
            if(recovery==null || districtOwner!=null || frame.PixelsPerMetre<3.2f)return;
            void Add(float x,float z,float w,float h,float d)
            {
                var corner=at+rotation*new Vector3(scar.Facing*x*scale.x,0,z*scale.z);
                var box=new LotHit(lot,corner,rotation,new Vector3(w*scale.x,h*scale.y,d*scale.z));
                debris.Add((box,scar,lot==repairTarget));
            }
            Add(0,0,9.84f,.313f,8.8f);
            Add(0,4.12f,9.4f,scar.Stage==3?1.35f:3f,.39f);
            Add(-4.59f,0,.38f,scar.Stage==3?.91f:2.28f,8.13f);
            if(scar.Stage<3)
            {
                // Only the continuous part of the roof is a pick target.
                // A narrower band follows the raised centre of a tiled ridge.
                float remaining=scar.Stage==2?1.81f:4.34f;
                float x=-4.89f+remaining*.5f;
                Add(x,0,remaining,4.39f,8.62f);
                if(plan.Era<4)Add(x,0,remaining,5.38f,2.16f);
            }
        }

        void ScaffoldFootprint(Vector3 at,Quaternion rotation,Vector3 scale)
        {
            if(districtOwner!=null || frame.PixelsPerMetre<3.2f)return;
            var centre=at+rotation*new Vector3(0,0,.54f*scale.z);
            var size=new Vector3(8.94f*scale.x,4.8f*scale.y,1.25f*scale.z);
            debris.Add((new LotHit(repairTarget,centre,rotation,size),
                new Scar(currentRepair.Ring,currentRepair.Section,currentRepair.Stage),true));
        }

        bool DebrisHit(Vector2 screen,out Scar scar,out bool order)
        {
            scar=default;
            order=false;
            if(!Visible || debris.Count==0 || recovery==null || !frame.Viewport.Contains(screen))return false;
            var ray=new Ray(frame.Ground(screen,1024),frame.Forward);
            float nearest=float.MaxValue;
            foreach(var item in debris)
            {
                if(!item.bounds.Hit(ray,out float depth) || depth>=nearest)continue;
                nearest=depth;
                scar=item.scar;
                order=item.order;
            }
            return nearest<float.MaxValue && (HouseAt(screen,out float roof)==null || nearest<roof) &&
                (!HitGate(screen,out _,out float tower) || nearest<tower);
        }

        internal bool RecoveryAt(Vector2 screen,out string tip)
        {
            tip=null;
            if(!DebrisHit(screen,out var scar,out bool order))return false;
            string area=order && !currentRepair.District?"城垣":"街区";
            string damage=scar.Stage==3?"坍塌":scar.Stage==2?"重损":"受损";
            string status;
            if(order)
            {
                var bill=recovery.Order;
                int percent=Mathf.FloorToInt((float)(100*recovery.Work/bill.Seconds));
                status=RecoveryStatus(Town,recovery)+" · "+percent+"%";
            }
            else status="等待修缮";
            if(recovery.IncidentAt(scar.Ring,scar.Section,out double age,out bool contained))
                damage+=!contained && age<EmpireCraft.Core.TownReconstruction.FireDuration?" · 起火":" · 余烟";
            tip=area+" · "+damage+" · "+status;
            return true;
        }

        internal bool HasRepairTarget(TownReconstruction ledger)
        {
            if(repairTarget==null || ledger?.HasLoss!=true || ledger!=recovery)return false;
            var order=ledger.Order;
            return currentRepair.Section==order.Section && currentRepair.Ring==order.Ring &&
                currentRepair.District==order.District;
        }
    }

    internal sealed partial class TownDemoHud
    {
        Label repairAccount;
        Button repairLocation;
        int? repairAccountSite;

        void BuildRepairAccount(VisualElement inventory)
        {
            repairAccount=Text(inventory,"town-secondary");
            repairAccount.name="townRepairAccount";
            repairAccount.style.whiteSpace=WhiteSpace.Normal;
            repairAccount.style.marginTop=6;
            repairAccount.style.flexShrink=0;
            repairLocation=Action(inventory,"查看重建工地",()=>
            {
                var target=wbOwner.CityWindowSite;
                if(wbActiveTab==2 && target!=null && target.Key==repairAccountSite)
                    wbOwner.LocateRepair(target);
            });
            repairLocation.name="townLocateRepair";
            repairLocation.style.height=32;
            repairLocation.style.marginTop=4;
            repairLocation.style.flexShrink=0;
            repairLocation.style.alignSelf=Align.Stretch;
            Visible(repairAccount,false);
            Visible(repairLocation,false);
        }

        void HideRepairAccount()
        {
            if(!repairAccountSite.HasValue)return;
            repairAccountSite=null;
            repairAccount.text="";
            Visible(repairAccount,false);
            Visible(repairLocation,false);
        }

        void RefreshRepairAccount(TownSite site,TownSettlement town)
        {
            // Use the selected settlement's simulation register at any zoom.
            // Never initialise an absent ledger or read another town's street.
            var job=town.Site?.Key==site.Key ? town.Recovery:null;
            if(job?.HasLoss!=true){HideRepairAccount();return;}
            repairAccountSite=site.Key;
            var left=job.RemainingCosts();
            string state=LivingCitySurface.RecoveryStatus(town,job);
            string text=$"战后重建 · {state}　剩余工序　街区 {left.Homes} 道　城墙 {left.Walls} 道\n"+
                $"已领　木 {job.SpentWood}　石 {job.SpentStone}　口粮 {job.SpentGrain}　已投入 {job.Labour:0.#} 人秒\n"+
                $"待领　木 {left.Timber}　石 {left.Stone}　口粮 {left.Food}　尚需 {System.Math.Ceiling(left.Seconds)} 人秒";
            var supply=OverlandEconomyDirector.SurveyRepairs(site.City);
            if(supply.Deliveries>0)
                text+=$"\n在途　木 {supply.ArrivingTimber}　石 {supply.ArrivingStone}　口粮 {supply.ArrivingFood}　{supply.Deliveries} 队 · 见货运簿";
            if(supply.Short)
                text+=$"\n{(site.Village?"母城仓":"城仓")}尚缺　木 {supply.NeedTimber}　石 {supply.NeedStone}　口粮 {supply.NeedFood}";
            if(repairAccount.text!=text)repairAccount.text=text;
            Visible(repairAccount,true);
            Visible(repairLocation,site.Scale>0 && !town.UsesPioneerCamp);
            bool ready=wbOwner.MayVisitRepair;
            repairLocation.SetEnabled(ready);
            repairLocation.tooltip=ready?"定位实地施工或待修地块，查看不会扣料或推进工期。":
                "请先回到带有城市街景的地表或版图。";
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        sealed class RepairVisit
        {
            internal TownSite Site;
            internal TownReconstruction Ledger;
            internal TownRepairOrder Order;
            internal float Zoom,Deadline;
        }
        RepairVisit repairVisit;
        internal bool MayVisitRepair=>MayVisitCity && map!=null && FlatPalette.UsesNaturalScenery(map.VisibleLayer);

        internal void LocateRepair(TownSite target)
        {
            if(!MayVisitRepair || target==null || target.Scale<=0 || CityWindowSite?.Key!=target.Key ||
                !states.TryGetValue(target.Key,out var town) || town.UsesPioneerCamp)return;
            var job=town.Recovery;
            if(job?.HasLoss!=true)return;
            CloseCityWindow();
            CancelPersonVisit();
            ClosePerson();
            farmVisit=null;
            nav.EndPartyTracking();
            if(InStreets && streetView.Site?.Key==target.Key && streetView.HasRepairTarget(job))
            {
                VisitReconstruction();
                return;
            }
            // Enter the normal streamed survey. Never build a speculative
            // second city just to locate a work site from the atlas.
            nav.BeginTownView(target.Location,tileAngle/target.Scale*6,host.CalendarDay);
            repairVisit=new RepairVisit {Site=target,Ledger=job,Order=job.Order,
                Zoom=nav.PixelsPerTile,Deadline=Time.unscaledTime+25};
            refreshIn=0;
        }

        void FinishRepairVisit()
        {
            var visit=repairVisit;
            if(visit==null)return;
            var target=visit.Site;
            if(!MayVisitRepair || !nav.IsFlat || nav.IsAtlas || IsCityWindowOpen || farmVisit!=null ||
                visitPerson!=null || nav.TrackingParty || nav.IsPointerDragging || !visit.Ledger.HasLoss ||
                target.City?.World!=empire || Mathf.Abs(nav.PixelsPerTile-visit.Zoom)>1.5f ||
                target.LocalMetres(nav.ChartCentre).sqrMagnitude>9 ||
                !states.TryGetValue(target.Key,out var town) || town.Recovery!=visit.Ledger)
            {repairVisit=null;return;}
            var order=visit.Ledger.Order;
            if(order.Section!=visit.Order.Section || order.Ring!=visit.Order.Ring ||
                order.District!=visit.Order.District || Time.unscaledTime>visit.Deadline)
            {repairVisit=null;return;}
            if(InStreets && streetView.Site?.Key==target.Key && streetView.HasRepairTarget(visit.Ledger))
                VisitReconstruction();
        }

        internal void VisitReconstruction()
        {
            repairVisit=null;
            if(!InStreets || !streetView.HasRepairTarget(streetView.Town?.Recovery))return;
            var site=streetView.Site;
            var work=streetView.RepairTarget;
            var focus=new Vector2((float)work.Centre.X,(float)work.Centre.Y);
            float metres=CityViewTerrain.TownMetresPerCityMetre;
            float scale=Mathf.Clamp(636f/(Mathf.Max((float)work.Width,(float)work.Depth)+8),12f,34f);
            CancelPersonVisit();
            ClosePerson();
            streetView.CloseRoom();
            farmVisit=null;
            nav.EndPartyTracking();
            nav.BeginTownView(site.Offset(focus*metres),tileAngle/(site.Scale*metres)*scale,host.CalendarDay);
            refreshIn=0;
        }
    }
}
